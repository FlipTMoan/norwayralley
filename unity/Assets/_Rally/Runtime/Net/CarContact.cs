using System;
using System.Collections.Generic;
using Rally.Geo;
using Unity.Mathematics;

namespace Rally.Net
{
    /// <summary>A car's footprint on the ground: centre (x, z), yaw (CarSim: forward = (sin, cos)), half width and half length.</summary>
    public struct CarBox
    {
        public float2 Centre;
        public float Yaw;
        public float HalfWidth, HalfLength;

        public CarBox(float2 centre, float yaw, float width, float length) { Centre = centre; Yaw = yaw; HalfWidth = width * 0.5f; HalfLength = length * 0.5f; }

        public float2 Forward => new float2(math.sin(Yaw), math.cos(Yaw));
        public float2 Right => new float2(math.cos(Yaw), -math.sin(Yaw));
    }

    /// <summary>
    /// Car-to-car contact in a friends room (owner 2026-12-15: no driving through other cars, crash and push them about; damage
    /// accumulates, learner mode none). Pure math, no Unity objects: the other car is an oriented box at its drawn ghost pose
    /// (what you see is what you hit) with the ghost's velocity. Each client owns its own car: it pushes its own car out by its mass
    /// share every frame, and at the start of a contact (<see cref="ContactBook"/>) takes the impulse (<see cref="Impulse"/>) and the
    /// damage, and tells the other car's owner (<see cref="Bump"/>) to take the equal and opposite one.
    /// </summary>
    public static class CarContact
    {
        public const float Restitution = 0.3f;
        /// <summary>The largest speed change one contact gives a car (m/s): no explosive impulses from a lagged pose.</summary>
        public const float MaxDeltaV = 12f;
        /// <summary>Seconds after a contact starts in which the same pair gives no second impact (push-out only).</summary>
        public const float Cooldown = 0.3f;
        /// <summary>The deepest push-out per frame (m): a ghost that jumps onto the car (a lost packet) slides it, never teleports it.</summary>
        public const float MaxPushPerFrame = 0.5f;

        /// <summary>
        /// Separating-axis test of two boxes. True when they overlap; <paramref name="normal"/> (unit) points from <paramref name="b"/>
        /// to <paramref name="a"/> (the way to push a out), <paramref name="depth"/> the overlap along it.
        /// </summary>
        public static bool Overlap(in CarBox a, in CarBox b, out float2 normal, out float depth)
        {
            normal = default; depth = float.MaxValue;
            var d = a.Centre - b.Centre;
            Span<float2> axes = stackalloc float2[4] { a.Forward, a.Right, b.Forward, b.Right };
            for (int i = 0; i < 4; i++)
            {
                var ax = axes[i];
                float ra = Extent(a, ax), rb = Extent(b, ax);
                float dist = math.dot(d, ax);
                float o = ra + rb - math.abs(dist);
                if (o <= 0f) { depth = 0f; return false; }
                if (o < depth) { depth = o; normal = dist >= 0f ? ax : -ax; }
            }
            return true;
        }

        static float Extent(in CarBox c, float2 axis)
            => c.HalfWidth * math.abs(math.dot(c.Right, axis)) + c.HalfLength * math.abs(math.dot(c.Forward, axis));

        /// <summary>
        /// The impulse (N·s, along <paramref name="normal"/>, the way that pushes car a away from b) of a contact between a (mass
        /// <paramref name="ma"/>, velocity <paramref name="va"/>) and b; zero when they already part. Car b takes −impulse. Clamped
        /// so neither car's speed changes by more than <see cref="MaxDeltaV"/>. <paramref name="closing"/> is the closing speed.
        /// </summary>
        public static float2 Impulse(float2 normal, float2 va, float2 vb, float ma, float mb, out float closing)
        {
            float vn = math.dot(va - vb, normal);
            closing = math.max(0f, -vn);
            if (vn >= 0f || ma <= 0f || mb <= 0f) return float2.zero;
            float j = -(1f + Restitution) * vn / (1f / ma + 1f / mb);
            j = math.min(j, MaxDeltaV * math.min(ma, mb));
            return normal * j;
        }

        /// <summary>Car a's share of the push-out (b takes the rest): the lighter car moves more.</summary>
        public static float PushShare(float ma, float mb) => ma + mb > 0f ? mb / (ma + mb) : 0.5f;

        /// <summary>The mass the damage model gets for a car-to-car hit at the closing speed: the reduced mass (equal cars: half of one).</summary>
        public static float DamageMass(float ma, float mb) => ma + mb > 0f ? ma * mb / (ma + mb) : 0f;
    }

    /// <summary>
    /// One impact per contact per car: a contact with a peer starts when it was not in contact for <see cref="CarContact.Cooldown"/>
    /// s; either the own overlap test or the peer's bump starts it, whichever comes first, and the other is then ignored (both
    /// sides detecting at once each take their own share once, so the pair stays symmetric). A bump says when its contact was, so one
    /// that is on the way for longer than the cooldown is still known as the contact already taken; and until the other car's answer to a
    /// crash can be here (a round trip) its packets still show it on collision course, which is that crash and not another.
    /// </summary>
    public sealed class ContactBook
    {
        readonly Dictionary<string, double> last = new Dictionary<string, double>();

        /// <summary>A contact with <paramref name="peer"/> is seen at <paramref name="nowS"/>; true when it is a new one (impact).</summary>
        /// <param name="roundTripS">twice the time the peer's packets are on the way</param>
        /// <param name="atS">a bump: when the other side saw the contact (at or before <paramref name="nowS"/>)</param>
        public bool Touch(string peer, double nowS, double roundTripS = 0, double? atS = null)
        {
            double at = Math.Min(atS ?? nowS, nowS);
            bool known = last.TryGetValue(peer, out var t), fresh = !known || at - t > CarContact.Cooldown + roundTripS;
            last[peer] = fresh ? nowS : Math.Max(t, at);
            return fresh;
        }

        public void Forget(string peer) => last.Remove(peer);
        public void Clear() => last.Clear();
    }

    /// <summary>
    /// The <c>bump</c> message: <c>{t:'bump', to, nx, nz, v, j, m}</c> — the impulse <c>j</c> (N·s) the receiver takes along the unit
    /// normal (nx, nz) in the room's wire frame (x east, z south), the closing speed <c>v</c> (m/s) and the sender's mass <c>m</c>
    /// (kg) for the damage, <c>at</c> when it happened (ms on the host's clock, left out while a guest does not know that clock). The host
    /// fills <c>from</c> when relaying to <c>to</c>. Old clients ignore the type.
    /// </summary>
    public struct Bump
    {
        public const string MessageType = "bump";
        public const double MaxImpulse = 30000, MaxSpeed = 60, MinMass = 300, MaxMass = 4000;
        /// <summary>Seconds between two bumps accepted from one peer.</summary>
        public const double MinIntervalS = 0.2;

        public string To, From;
        public double Nx, Nz, V, J, M;
        /// <summary>When the contact was: on the wire ms on the host's clock, in <see cref="Session.BumpReceived"/> on our own; null when unknown.</summary>
        public double? AtMs;

        public Dictionary<string, object> Encode()
        {
            var m = new Dictionary<string, object>
            {
                { "t", MessageType }, { "to", To },
                { "nx", Math.Round(Nx, 3) }, { "nz", Math.Round(Nz, 3) }, { "v", Math.Round(V, 2) }, { "j", Math.Round(J, 0) }, { "m", Math.Round(M, 0) },
            };
            if (From != null) m["from"] = From;
            if (AtMs.HasValue) m["at"] = Math.Round(AtMs.Value);
            return m;
        }

        /// <summary>Null for anything malformed or out of bounds (non-numbers, NaN, a zero normal, a huge impulse, an odd mass).</summary>
        public static Bump? Decode(Dictionary<string, object> m)
        {
            if (m == null || m.Str("t") != MessageType) return null;
            double nx = m.Num("nx"), nz = m.Num("nz"), v = m.Num("v"), j = m.Num("j"), mass = m.Num("m");
            if (!Finite(nx) || !Finite(nz) || !Finite(v) || !Finite(j) || !Finite(mass)) return null;
            double l = Math.Sqrt(nx * nx + nz * nz);
            if (l < 0.5 || l > 1.5) return null;
            if (v < 0 || v > MaxSpeed || j < 0 || j > MaxImpulse || mass < MinMass || mass > MaxMass) return null;
            string to = m.Str("to"), from = m.Str("from");
            if (to == null || to.Length > 64 || (from != null && from.Length > 64)) return null;
            return new Bump { To = to, From = from, Nx = nx / l, Nz = nz / l, V = v, J = j, M = mass, AtMs = m.Get("at") is double at && Finite(at) ? at : (double?)null };
        }

        static bool Finite(double d) => !double.IsNaN(d) && !double.IsInfinity(d);
    }
}
