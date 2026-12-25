using System;
using System.Collections.Generic;
using Unity.Mathematics;

namespace Rally.Actors
{
    /// <summary>
    /// The way one person goes: points on the edge of the road he keeps to (EPSG:25833), with the direction out from the road, the road's graded
    /// height, how far out he can step aside (<see cref="Room"/>) and where the road's flat ground ends (<see cref="Verge"/>). Built once per person
    /// (Gameplay/PeopleRoads); he starts at <see cref="Start"/> m and stops at its end.
    /// </summary>
    public sealed class RoadPath
    {
        public double2[] P, Out;
        public float[] S, Y, Room, Verge;
        public float Start;
        public float Length => S[S.Length - 1];
        int at;   // the segment of the last question: he moves a little a frame

        public void At(float s, out double2 p, out double2 tangent, out double2 outward, out float y, out float room, out float verge)
        {
            s = math.clamp(s, 0f, Length);
            while (at + 2 < S.Length && S[at + 1] < s) at++;
            while (at > 0 && S[at] > s) at--;
            float f = math.saturate((s - S[at]) / math.max(1e-3f, S[at + 1] - S[at]));
            p = math.lerp(P[at], P[at + 1], f);
            tangent = math.normalizesafe(P[at + 1] - P[at], new double2(0, 1));
            outward = math.normalizesafe(math.lerp(Out[at], Out[at + 1], f), new double2(1, 0));
            y = math.lerp(Y[at], Y[at + 1], f); room = math.lerp(Room[at], Room[at + 1], f); verge = math.lerp(Verge[at], Verge[at + 1], f);
        }
    }

    /// <summary>A car as the people see it: a box on the ground plane (EPSG:25833).</summary>
    public struct RoadUser
    {
        public double2 Position, Velocity, Forward;
        public float HalfLength, HalfWidth, Y;
        /// <summary>The car of this client: the only one that can hit anybody.</summary>
        public bool Player;
    }

    public enum PersonState : byte { Go, Wait, Tumble, Down, Sit, Stand }

    /// <summary>What somebody of a roadworks crew does where he stands: nothing (walks, waits), digs with a shovel, points the way for the digger, watches.</summary>
    public enum PersonWork : byte { None, Dig, Direct, Watch }

    /// <summary>
    /// A cyclist riding along the right edge with the traffic, or a walker on the left shoulder facing it (the Norwegian rules of the road): pure C#,
    /// positions in EPSG:25833 (no floating origin to follow). He looks round and steps or steers to the edge when a car comes fast, wobbles when it
    /// passes close, stops behind a car standing in his way, and a cyclist with a car behind him for <see cref="FollowS"/> s pulls onto the shoulder to let
    /// it by. The player's car touching him at <see cref="HitSpeed"/> or more is a hit, once for ever: he tumbles onto the verge clear of the road, lies a
    /// moment, sits up and stands. Nobody is ever shown hurt: no blood, no link to the animals' <see cref="AnimalBlood"/>.
    /// </summary>
    public sealed class RoadPerson
    {
        public const float WalkMs = 1.4f, CycleMs = 5f;
        /// <summary>m/s between the car and him: from here on it is a hit; slower the car only nudges him aside.</summary>
        public const float HitSpeed = 1.5f;
        /// <summary>A car this many seconds away, faster than <see cref="FastMs"/> towards him: he looks round and keeps to the edge.</summary>
        public const float AlarmS = 3f, FastMs = 6f;
        public const float FollowS = 3f, GiveWayS = 6f;
        public const float TumbleS = 1.1f, DownS = 1.6f, SitS = 3f;
        /// <summary>He lands this far past the road's flat ground (m), or as near to it as there is room.</summary>
        public const float LandOut = 0.9f;

        public readonly PersonKind Kind;
        public readonly PersonPlan Plan;
        public readonly RoadPath Path;
        public PersonState State;
        public PersonWork Work;
        /// <summary>Seconds in this state, and the clock of the legs' movement (m gone).</summary>
        public float T, Gone;
        public float S, Speed;
        /// <summary>m further out than his path.</summary>
        public float Aside;
        public double2 Pos;
        /// <summary>rad, car yaw sense; the road's graded height; m above the ground (tumbling).</summary>
        public float Heading, Level, Height;
        /// <summary>Where he looks (rad from his heading), −/+; 0 ahead.</summary>
        public float Look;
        /// <summary>0..1 a cyclist's wobble after a close pass.</summary>
        public float Wobble;
        /// <summary>Struck: never again.</summary>
        public bool WasHit { get; private set; }
        /// <summary>His bicycle once he is off it.</summary>
        public double2 BikePos;
        public float BikeHeading;
        /// <summary>m/s between the car and him at the hit.</summary>
        public float StruckAt { get; private set; }

        public float HalfLength => Kind == PersonKind.Cyclist ? 0.9f : 0.25f;
        public const float HalfWidth = 0.3f;
        public static float MassOf(PersonKind k) => k == PersonKind.Cyclist ? 90f : 75f;

        readonly Func<double2, bool> free;
        readonly float cruise;
        double2 from, to, bikeTo;
        float followed, givingWay;

        /// <param name="back">starts this many metres behind the path's start (the second of a pair)</param>
        /// <param name="free">whether somebody may lie at a point (no house, no water); null: anywhere</param>
        public RoadPerson(in PersonPlan plan, RoadPath path, float back = 0f, Func<double2, bool> free = null)
        {
            Plan = plan; Path = path; Kind = plan.Kind; this.free = free;
            cruise = (Kind == PersonKind.Cyclist ? CycleMs : WalkMs) * plan.SpeedFactor;
            Speed = cruise;
            S = math.max(0f, path.Start - back);
            path.At(S, out Pos, out var t, out _, out Level, out _, out _);
            Heading = (float)math.atan2(t.x, t.y);
        }

        public double2 Velocity => State == PersonState.Go ? new double2(math.sin(Heading), math.cos(Heading)) * Speed : 0;
        public bool OnFeet => State == PersonState.Go || State == PersonState.Wait;

        /// <summary>Advance by dt among the cars near him; true on the hit.</summary>
        public bool Step(float dt, List<RoadUser> cars)
        {
            T += dt;
            if (!OnFeet) { StepFall(dt); return false; }
            Path.At(S, out var onPath, out var t, out var o, out Level, out float room, out float verge);
            float want = S >= Path.Length - 0.5f ? 0f : cruise, aside = 0f, look = 0f, nearest = float.PositiveInfinity;
            bool behind = false;
            for (int k = 0; k < cars.Count; k++)
            {
                var c = cars[k];
                var d = c.Position - Pos;
                float dist = (float)math.length(d);
                if (dist > 70f || math.abs(c.Y - Level) > 3f) continue;
                float rel = (float)math.length(c.Velocity - Velocity);
                if (c.Player && Touches(c))
                {
                    if (rel >= HitSpeed && math.length(c.Velocity) > 1.0) { Fall(c, rel, t, o, verge); return true; }
                    want = 0f; aside = room;
                }
                float along = (float)math.dot(d, t), side = (float)math.dot(d, o), gap = math.abs(side) - c.HalfWidth - HalfWidth;
                float closing = dist > 0.1f ? -(float)math.dot(c.Velocity - Velocity, d) / dist : 0f, going = (float)math.dot(c.Velocity, t);
                if (closing > FastMs && dist < closing * AlarmS && math.abs(side) < 6f && dist < nearest)
                {
                    nearest = dist;
                    look = math.atan2((float)(d.x * t.y - d.y * t.x), along);   // + to his right
                    if (closing > 11f || gap < 1f) aside = room;
                }
                if (along > 0f && along - c.HalfLength - HalfLength < 1f + 1.2f * Speed && gap < 0.1f && going < Speed) want = math.min(want, math.max(0f, going));
                if (along < 0f && along > -20f && going > 1f && going < Speed + 3f && math.abs(side) < 4f) behind = true;
                if (Kind == PersonKind.Cyclist && math.abs(along) < c.HalfLength + 1f && gap < 1.2f && rel > 7f) Wobble = 1f;
            }
            followed = behind ? followed + dt : 0f;
            if (followed > FollowS) givingWay = GiveWayS;
            givingWay -= dt;
            if (Kind == PersonKind.Cyclist && givingWay > 0f) { aside = room; want = math.min(want, 2.5f); }

            Speed += math.clamp(want - Speed, -3f * dt, 1.2f * dt);
            State = Speed < 0.05f && want == 0f ? PersonState.Wait : PersonState.Go;
            S += Speed * dt; Gone += Speed * dt;
            Aside += math.clamp(math.min(aside, room) - Aside, -0.5f * dt, 1.2f * dt);
            Wobble = math.max(0f, Wobble - dt / 1.6f);
            Look += math.clamp(math.clamp(look, -2.2f, 2.2f) - Look, -5f * dt, 5f * dt);
            Path.At(S, out onPath, out t, out o, out Level, out _, out _);
            Pos = onPath + o * (Aside + 0.1f * Wobble * math.sin(T * 9f));
            float turn = (float)math.atan2(t.x, t.y) + 0.1f * Wobble * math.cos(T * 9f) - Heading;
            Heading += math.atan2(math.sin(turn), math.cos(turn)) * math.saturate(6f * dt);
            BikePos = Pos; BikeHeading = Heading;
            return false;
        }

        /// <summary>The car's box over him: a disc for a walker, one over each wheel for a cyclist.</summary>
        bool Touches(in RoadUser c)
        {
            var f = new double2(math.sin(Heading), math.cos(Heading));
            for (int i = Kind == PersonKind.Cyclist ? -1 : 0; i <= (Kind == PersonKind.Cyclist ? 1 : 0); i++)
            {
                var d = Pos + f * (0.6 * i) - c.Position;
                double ahead = math.abs(math.dot(d, c.Forward)) - c.HalfLength, across = math.abs(d.x * c.Forward.y - d.y * c.Forward.x) - c.HalfWidth;
                if (math.length(math.max(new double2(ahead, across), 0)) < HalfWidth) return true;
            }
            return false;
        }

        void Fall(in RoadUser c, float rel, double2 t, double2 o, float verge)
        {
            WasHit = true; StruckAt = rel;
            State = PersonState.Tumble; T = 0f; Speed = 0f; Wobble = 0f; Look = 0f;
            float along = (float)math.dot(c.Velocity, t), carried = math.sign(along) * math.min(8f, 0.35f * math.abs(along));
            from = Pos;
            // Out over the edge, where there is ground to land on: past the flat, else on it.
            Path.At(S + carried, out var p, out _, out var o2, out Level, out _, out float v2);
            to = p + o2 * v2;
            for (float d = LandOut; d > 0f; d -= 0.4f) if (free == null || free(p + o2 * (v2 + d))) { to = p + o2 * (v2 + d); break; }
            bikeTo = to - t * (carried >= 0f ? 2.2 : -2.2);   // clear of him lying there
            if (free != null && !free(bikeTo)) bikeTo = to;
        }

        void StepFall(float dt)
        {
            if (State == PersonState.Tumble)
            {
                float u = math.saturate(T / TumbleS), k = 1f - (1f - u) * (1f - u) * (1f - u);   // out of the way at once, then rolling out
                Pos = math.lerp(from, to, k); BikePos = math.lerp(from, bikeTo, k);
                Height = 0.5f * 4f * u * (1f - u) * (1f - u);
                if (u < 1f) return;
                Height = 0f; Next(PersonState.Down);
            }
            else if (State == PersonState.Down && T > DownS) Next(PersonState.Sit);
            else if (State == PersonState.Sit && T > SitS) Next(PersonState.Stand);
        }

        void Next(PersonState s) { State = s; T = 0f; }
    }
}
