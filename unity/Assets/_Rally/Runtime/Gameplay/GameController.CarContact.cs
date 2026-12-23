using System;
using Rally.Core;
using Rally.Net;
using Rally.Vehicle;
using Rally.World;
using Unity.Mathematics;
using UnityEngine;

namespace Rally.Gameplay
{
    /// <summary>
    /// Friends' cars on one road (owner 2026-12-15, tasks/plan_20261215_car_contact.md): the starting grid (Net/StartGrid, the host's
    /// join order) for every start in a room, RECOVER never onto another car, and car-to-car contact (Net/CarContact): the other car
    /// is solid where it is drawn (GhostTrack: where it is now), our car is pushed out by its mass share, a new contact gives both cars an impulse and damage
    /// (learner mode: the push, no damage), and the other car's owner gets a <c>bump</c> so it takes the equal and opposite share.
    /// </summary>
    public sealed partial class GameController
    {
        readonly ContactBook carContacts = new ContactBook();

        /// <summary>A peer's car is solid only while its newest packet is this fresh, counted from when it was sent: a car guessed further ahead, or a frozen one of a lost player, is not a wall.</summary>
        const double ContactFreshMs = 300;
        /// <summary>RECOVER keeps off a friend's car heard from this recently.</summary>
        const double SpotFreshMs = 1000;

        /// <summary>ResetToStart and OnSlot in a room: the car from the start pose (or the link's at=) to its grid slot, following the road back.</summary>
        void PlaceOnGrid()
        {
            if (car == null || session == null || session.Closed || mySlot < 0) return;
            ref var s = ref car.State;
            float yaw = s.Yaw;
            var fwd = (double2)CarSim.Forward(yaw);
            var u0 = FloatingOrigin.ToUtm(s.Pos.xz);
            double2 c = new double2(u0.E, u0.N), dir = fwd;
            float half = route != null ? route.RoadWidth : RoadConstants.TwoLaneMin;
            RoadHit hit = default;
            bool onRoad = roads != null && roads.Nearest(u0, 15, out hit);
            if (onRoad) { c = hit.Point; dir = Along(hit.Tangent, fwd); half = hit.Half; }
            var (back, side) = StartGrid.Offset(mySlot, half);
            for (float d = 0f; d < back; )   // back along the road, re-read every 2 m so the grid bends with it
            {
                float step = math.min(2f, back - d);
                c -= dir * step;
                d += step;
                if (onRoad && roads.Nearest(new Utm33(c.x, c.y), 6, out var h)) { c = h.Point; dir = Along(h.Tangent, dir); }
            }
            var right = new double2(dir.y, -dir.x);
            var p = c + right * side;
            car.ResetTo(FloatingOrigin.ToWorldXZ(new Utm33(p.x, p.y)), Recovery.Yaw(dir));
            InterruptQuality();
            RallyLog.Info(FormattableString.Invariant($"grid: slot {mySlot}, {back:0} m back, {side:+0.0;-0.0;0} m from the centre line{(onRoad ? "" : " (no road graph: straight back)")}"));
        }

        static double2 Along(double2 tangent, double2 guide)
        {
            double l = math.length(tangent);
            var t = l > 1e-9 ? tangent / l : guide;
            return math.dot(t, guide) < 0 ? -t : t;
        }

        /// <summary>A peer's car as a box at its drawn pose, its velocity and mass; false when it is not drawn or its newest packet is older than <paramref name="freshMs"/>.</summary>
        bool PeerBox(PeerInfo peer, double nowMs, double freshMs, out CarBox box, out float2 vel, out float mass)
        {
            box = default; vel = default; mass = 0f;
            if (peer.Track.AgeMs(nowMs) > freshMs || !peer.Track.TrySample(nowMs, out var pose)) return false;
            var spec = CarSpec.For(Garage.Parse(peer.Kind));
            var (pos, _) = WireToWorld(pose);
            float yaw = (float)(math.PI - pose.Yaw);
            var fwd = CarSim.Forward(yaw);
            box = new CarBox(new float2(pos.x, pos.z) + fwd * spec.BodyZ, yaw, spec.BodySize.x, spec.BodySize.z);
            vel = new float2((float)pose.Vx, (float)-pose.Vz);   // the wire frame is x east, z south
            mass = spec.Mass;
            return true;
        }

        CarBox MyBox(float2 xz, float yaw) => new CarBox(xz + CarSim.Forward(yaw) * car.Spec.BodyZ, yaw, car.Spec.BodySize.x, car.Spec.BodySize.z);

        /// <summary>True when a friend's car stands where our car would at (<paramref name="xz"/>, <paramref name="yaw"/>).</summary>
        bool PeerCarAt(float2 xz, float yaw)
        {
            if (session == null || session.Closed || car == null) return false;
            double now = Time.realtimeSinceStartupAsDouble * 1000;
            var me = MyBox(xz, yaw);
            me.HalfLength += 0.5f; me.HalfWidth += 0.3f;
            foreach (var kv in session.Peers)
                if (PeerBox(kv.Value, now, SpotFreshMs, out var b, out _, out _) && CarContact.Overlap(me, b, out _, out _)) return true;
            return false;
        }

        static double RoundTripS(PeerInfo peer) => peer == null ? 0 : 2 * peer.Track.TravelMs / 1000;

        /// <summary>Update, after the car moved: push out of friends' cars; a new contact is an impact for both (the bump tells the other).</summary>
        void UpdateCarContact()
        {
            if (session == null || session.Closed || car == null || Ghosts == null) return;
            if (flow.Phase == Phase.Loading) return;
            double now = Time.realtimeSinceStartupAsDouble * 1000;
            float myMass = car.Spec.Mass;
            foreach (var kv in session.Peers)
            {
                ref var s = ref car.State;
                if (!PeerBox(kv.Value, now, ContactFreshMs, out var other, out var vOther, out float mOther)) continue;
                if (!CarContact.Overlap(MyBox(s.Pos.xz, s.Yaw), other, out var n, out float depth)) continue;
                float share = CarContact.PushShare(myMass, mOther);
                car.PushOut(n * math.min(depth * share, CarContact.MaxPushPerFrame));
                var j = CarContact.Impulse(n, s.Vel, vOther, myMass, mOther, out float closing);
                float jl = math.length(j);
                if (carContacts.Touch(kv.Key, now / 1000, RoundTripS(kv.Value)))
                {
                    if (jl <= 0f) continue;
                    car.ApplyCarHit(j / myMass, new float3(n.x, 0f, n.y), closing, CarContact.DamageMass(myMass, mOther));
                    // The other car takes −j along −n; the wire frame is x east, z south.
                    session.SendBump(kv.Key, new Bump { Nx = -n.x, Nz = n.y, V = closing, J = jl, M = myMass });
                    RallyLog.Info(FormattableString.Invariant($"contact: hit {kv.Value.Name} at {closing * 3.6f:0} km/h closing, dv {jl / myMass:0.0} m/s{(car.Learner != null ? " (learner: no damage)" : "")}, car {100f - car.Damage * 100f:0}%"));
                }
                else if (closing > 0f) car.ApplyCarHit(n * closing * share, float3.zero, 0f, 0f);   // still touching: our share of the closing speed goes, so a car pushes the other
            }
        }

        /// <summary>A friend's car hit ours (their client saw it first): the equal and opposite impulse and our damage, once per contact.</summary>
        void OnBump(string from, Bump b)
        {
            if (car == null || flow.Phase == Phase.Loading) return;
            PeerInfo peer = null;
            session?.Peers.TryGetValue(from, out peer);
            if (!carContacts.Touch(from, Time.realtimeSinceStartupAsDouble, RoundTripS(peer), b.AtMs / 1000)) return;   // we already took this contact ourselves
            var n = new float2((float)b.Nx, (float)-b.Nz);
            float myMass = car.Spec.Mass;
            float dv = math.min((float)b.J / myMass, CarContact.MaxDeltaV);
            car.ApplyCarHit(n * dv, new float3(n.x, 0f, n.y), (float)b.V, CarContact.DamageMass(myMass, (float)b.M));
            string name = peer?.Name ?? from;
            RallyLog.Info(FormattableString.Invariant($"contact: {name} hit us at {b.V * 3.6:0} km/h closing, dv {dv:0.0} m/s{(car.Learner != null ? " (learner: no damage)" : "")}, car {100f - car.Damage * 100f:0}%"));
        }
    }
}
