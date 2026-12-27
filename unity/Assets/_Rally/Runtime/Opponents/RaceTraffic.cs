using System;
using Rally.Vehicle;
using Unity.Mathematics;

namespace Rally.Opponents
{
    /// <summary>One car in the race as the others see it: metres along the stage line, metres right of its centre line, speed, size.</summary>
    public struct RaceCar
    {
        public float S, Lat, Speed, HalfLength, HalfWidth;

        /// <summary>A car at <paramref name="xz"/> seen on <paramref name="path"/> (S from the guess, Lat right of the centre line).</summary>
        public static RaceCar On(PathBuffer path, float2 xz, float sGuess, float speed, float length, float width)
        {
            float s = path.NearestS(xz, sGuess, out _);
            var p = path.At(s);
            return new RaceCar { S = s, Lat = math.dot(xz - p.Centre, new float2(p.Tangent.y, -p.Tangent.x)), Speed = speed, HalfLength = length * 0.5f, HalfWidth = width * 0.5f };
        }

        public static RaceCar Of(OpponentCar car)
        {
            var c = car.Spec.BodySize;
            var p = car.Path.At(car.S);
            var xz = car.State.Pos.xz;
            return new RaceCar { S = car.S, Lat = math.dot(xz - p.Centre, new float2(p.Tangent.y, -p.Tangent.x)), Speed = car.Speed, HalfLength = c.z * 0.5f, HalfWidth = c.x * 0.5f };
        }
    }

    /// <summary>
    /// Cars among cars (plan §3.4): each AI car looks at the cars within <see cref="Ahead"/> m ahead along the stage line and beside it.
    /// <b>Following</b>: behind a car in its way it keeps a time headway (0.8 s careful … 0.4 s aggressive, the IDM gap term with racing
    /// numbers) by a speed cap. <b>Passing</b>: when its profile is faster than that car by more than 3 km/h, the road is wide enough
    /// (half ≥ <see cref="NarrowHalf"/>), the side has room for the car plus <see cref="PassMargin"/> and no bend ahead within the pass
    /// asks it to slow, it aims beside the car (a lateral target the driver blends to) and holds that until it is clear ahead, then
    /// back to the racing line. It never moves onto a car already beside it. Pure: tests drive it in bare CarSims.
    /// </summary>
    public static class RaceTraffic
    {
        public const float Ahead = 80f;
        /// <summary>No pass on a road narrower than this half width (m): one lane, wait for a wider bit (§3.4).</summary>
        public const float NarrowHalf = 2.6f;
        /// <summary>Clear sideways room beside the other car (m) besides the car's own width.</summary>
        public const float PassMargin = 0.6f;
        /// <summary>Faster than the car ahead by this (m/s, 3 km/h) before a pass starts.</summary>
        public const float PassFaster = 3f / 3.6f;
        /// <summary>Standstill gap (m) of the following rule.</summary>
        public const float MinGap = 1.5f;
        /// <summary>Braking for a car ahead uses this share of the tyres' grip, and looks at most this far (m).</summary>
        public const float StopShare = 0.5f, MaxAhead = 250f;

        /// <summary>Time headway (s) for an aggression 0..1.</summary>
        public static float Headway(float aggression) => math.lerp(0.8f, 0.4f, math.saturate(aggression));

        /// <summary>Blocking: an attacker within this gap behind (m, bumper to bumper) on a straight.</summary>
        public const float BlockGap = 10f;
        /// <summary>Courtesy: the player within this gap behind (m) for <see cref="CourtesySeconds"/> on a straight; then the right half and 10 % less for <see cref="YieldSeconds"/>.</summary>
        public const float CourtesyGap = 12f, CourtesySeconds = 6f, YieldSeconds = 4f;

        /// <summary>What the race allows (§2.3, §5.7): the skill, which car index is the player (−1 none), learner mode, the frame step.</summary>
        public struct Rules
        {
            public Skill Skill;
            public int Player;
            public bool Learner;
            public float Dt;
        }

        /// <summary>A straight here: no bend within the next 60 m asks this car to slow, and the road is not bending.</summary>
        static bool Straight(OpponentCar me, in RaceCar a, in PathPoint here)
            => math.abs(here.Kappa) < 0.006f && me.Path.SpeedAt(a.S + 60f) >= 0.95f * math.max(a.Speed, 1f);

        /// <summary>Set <paramref name="me"/>'s driver speed cap and lateral target from the other cars (<paramref name="cars"/>[<paramref name="self"/>] is this one).</summary>
        public static void Decide(OpponentCar me, ReadOnlySpan<RaceCar> cars, int self, float aggression, in Rules rules = default)
        {
            var d = me.Driver;
            var a = cars[self];
            var here = me.Path.At(a.S);
            float lim = math.max(0f, here.Half - me.Path.CarHalf - me.Path.Margin);
            d.SpeedCap = float.PositiveInfinity;
            Defend(me, cars, self, aggression, rules, a, here, lim);

            // A pass under way: hold the side until the passed car is a few metres behind.
            if (d.PassOf >= 0 && d.PassOf < cars.Length)
            {
                var o = cars[d.PassOf];
                if (o.S - a.S < -(a.HalfLength + o.HalfLength + 4f) || o.S - a.S > Ahead) { d.PassOf = -1; d.LatTarget = float.NaN; }
            }
            else d.PassOf = -1;

            // The nearest car in the way ahead (overlapping sideways with where this car is, or where it aims).
            // Seen as far as this car needs to stop, so a car standing after a bend or a sudden stop ahead is braked for in time.
            float decel = StopShare * SpeedProfile.Grip(me.Spec, here.Surface, me.Path.Winter, me.Path.Tyres, me.Path.Grit).mu * CarSim.Gravity;
            int j = -1; float best = math.clamp(a.Speed * a.Speed / (2f * decel) + 20f, Ahead, MaxAhead);
            float aimLat = float.IsNaN(d.LatTarget) ? here.Offset : d.LatTarget;
            for (int k = 0; k < cars.Length; k++)
            {
                if (k == self) continue;
                var o = cars[k];
                float ds = o.S - a.S;
                if (ds <= 0f || ds >= best) continue;
                float w = a.HalfWidth + o.HalfWidth + 0.3f;
                if (math.abs(o.Lat - a.Lat) < w || math.abs(o.Lat - aimLat) < w) { best = ds; j = k; }
            }
            if (j < 0) return;
            var ahead = cars[j];
            float gap = best - a.HalfLength - ahead.HalfLength;

            // Start a pass?
            if (d.PassOf != j && me.Path.SpeedAt(a.S + 30f) > ahead.Speed + PassFaster && here.Half >= NarrowHalf && gap < 40f)
            {
                float need = 2f * a.HalfWidth + PassMargin;
                float roomR = lim + a.HalfWidth - (ahead.Lat + ahead.HalfWidth);
                float roomL = (ahead.Lat - ahead.HalfWidth) + lim + a.HalfWidth;
                float span = 40f + 3f * math.max(a.Speed, 10f);
                bool bendFree = true;
                for (float s = a.S; s < a.S + span; s += 10f)
                    if (me.Path.SpeedAt(s) < 0.85f * math.max(a.Speed, ahead.Speed)) { bendFree = false; break; }
                int side = 0;
                if (bendFree && math.max(roomR, roomL) >= need) side = roomR >= roomL ? 1 : -1;
                if (side != 0)
                {
                    float target = math.clamp(ahead.Lat + side * (ahead.HalfWidth + a.HalfWidth + PassMargin), -lim, lim);
                    if (!Occupied(cars, self, a, target)) { d.PassOf = j; d.LatTarget = target; d.Blocking = false; d.Yield = 0f; }
                }
            }

            // Following: while still behind it sideways, keep the headway.
            bool clear = d.PassOf == j && math.abs(ahead.Lat - a.Lat) >= a.HalfWidth + ahead.HalfWidth + 0.2f;
            if (!clear)
            {
                float want = MinGap + Headway(aggression) * a.Speed;
                d.SpeedCap = math.min(d.SpeedCap, math.max(0f, ahead.Speed + 0.8f * (gap - want)));
                float can = math.max(0f, ahead.Speed);   // never faster than it can brake down to the car ahead's speed within the gap
                d.SpeedCap = math.min(d.SpeedCap, math.sqrt(can * can + 2f * decel * math.max(0f, gap - MinGap)));
            }
        }

        /// <summary>
        /// Before a closed level crossing (<paramref name="at"/>: the stage's metre of its stop line): stands <see cref="MinGap"/> before it, as the player must. While its lamps have only begun to
        /// flash (not <paramref name="down"/>) a car too near to stop drives on, as LEARNER does.
        /// </summary>
        public static void StopAt(OpponentCar me, float at, bool down)
        {
            float gap = at - me.S - 0.5f * me.Spec.BodySize.z, v = me.Speed; if (gap < 0f || gap > MaxAhead * 2f) return;
            float decel = StopShare * SpeedProfile.Grip(me.Spec, me.Path.At(me.S).Surface, me.Path.Winter, me.Path.Tyres).mu * CarSim.Gravity;
            if (!down && v * v > 2f * decel * gap + 1f) return;
            float free = gap - MinGap; me.Driver.SpeedCap = math.min(me.Driver.SpeedCap, free < 0.4f ? 0f : math.sqrt(2f * decel * free));
        }

        /// <summary>
        /// Blocking (§3.4: aggression &gt; 0.5, never on EASY, never against a learner): one move toward an attacker within
        /// <see cref="BlockGap"/> m behind on a straight, held until the straight ends; no second move until the next straight.
        /// Courtesy (§3.4: aggression &lt; 0.3 on EASY / NORMAL): the player right behind for <see cref="CourtesySeconds"/> on a
        /// straight gets the left half: this car keeps right and lifts by 10 % for <see cref="YieldSeconds"/>.
        /// </summary>
        static void Defend(OpponentCar me, ReadOnlySpan<RaceCar> cars, int self, float aggression, in Rules rules, in RaceCar a, in PathPoint here, float lim)
        {
            var d = me.Driver;
            bool straight = Straight(me, a, here);
            int back = -1; float gap = float.MaxValue;
            for (int k = 0; k < cars.Length; k++)
            {
                if (k == self) continue;
                float ds = a.S - cars[k].S - a.HalfLength - cars[k].HalfLength;
                if (ds > -0.5f && ds < gap && math.abs(cars[k].Lat - a.Lat) < 4f) { gap = ds; back = k; }
            }
            // Courtesy.
            if (d.Yield > 0f)
            {
                d.Yield -= rules.Dt;
                d.LatTarget = d.Yield > 0f ? lim : float.NaN;
                if (d.Yield > 0f) d.SpeedCap = math.min(d.SpeedCap, d.YieldSpeed);
                return;
            }
            bool polite = aggression < 0.3f && rules.Skill != Skill.Hard;
            if (polite && straight && back >= 0 && back == rules.Player && gap < CourtesyGap && d.PassOf < 0) d.Courtesy += rules.Dt;
            else d.Courtesy = 0f;
            if (d.Courtesy >= CourtesySeconds) { d.Courtesy = 0f; d.Yield = YieldSeconds; d.YieldSpeed = 0.9f * math.max(a.Speed, 5f); d.LatTarget = lim; d.SpeedCap = d.YieldSpeed; return; }
            // Blocking.
            if (!straight)
            {
                if (d.Blocking) { d.Blocking = false; d.LatTarget = float.NaN; }
                d.BlockUsed = false;
                return;
            }
            bool may = aggression > 0.5f && rules.Skill != Skill.Easy && !(rules.Learner && back == rules.Player);
            if (may && !d.BlockUsed && d.PassOf < 0 && back >= 0 && gap < BlockGap && cars[back].Speed >= a.Speed - 1f)
            {
                d.Blocking = true; d.BlockUsed = true;
                d.LatTarget = math.clamp(cars[back].Lat, -lim, lim);
            }
        }

        /// <summary>A car beside this one (within a car length either way) already where it would move to.</summary>
        static bool Occupied(ReadOnlySpan<RaceCar> cars, int self, in RaceCar a, float lat)
        {
            for (int k = 0; k < cars.Length; k++)
            {
                if (k == self) continue;
                var o = cars[k];
                if (math.abs(o.S - a.S) < a.HalfLength + o.HalfLength + 2f && math.abs(o.Lat - lat) < a.HalfWidth + o.HalfWidth + 0.3f
                    && math.abs(o.Lat - a.Lat) >= a.HalfWidth + o.HalfWidth) return true;
            }
            return false;
        }
    }
}
