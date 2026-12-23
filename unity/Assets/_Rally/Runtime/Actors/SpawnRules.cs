using System;
using System.Collections.Generic;
using Rally.Core;
using Unity.Mathematics;

namespace Rally.Actors
{
    /// <summary>What a planned animal does when the car comes.</summary>
    public enum ActorMove : byte
    {
        Walk,           // walks calmly across (flees when the car gets close)
        Bound,          // a moose bounds across in leaps; a muskox gallops across
        LeapAndStand,   // a moose trots to the edge, leaps into the road and stands there
        WalkAndStand,   // walks into the road and stands there (a muskox bull: in the middle, facing the car)
        Graze,          // a muskox herd grazing by the road: bunches up and faces the car
        Rest,           // lies on the road or the verge (sheep) and gets up as the car comes: on the road it stands, then walks off
    }

    /// <summary>One planned animal: where along the stage it waits, on which side, how far off, and what it will do.</summary>
    public struct SpawnPlan
    {
        public ActorKind Kind;
        public float S;            // route distance of the encounter
        public float Side;         // +1 = on the left of the road, −1 right
        public float Offset;       // m from the road edge where it waits
        public float Along;        // m along the road from S (herd members spread out)
        public float Herd;         // m from the road edge to its herd's centre (grazing herds)
        public int Member;         // index in its herd (0 for a lone animal)
        public float SpeedFactor;  // 0.85..1.15 variation of the spec speeds
        public ActorMove Move;
        public float Trigger;      // m between the car and the animal when it sets off: the "random time" it comes out
        public float Delay;        // s after the trigger before it moves (a herd crosses one after another)
        public float StandTime;    // s it stands in the road (the stand moves) before it walks on, unless the car crawls up first
        public float Facing;       // rad, its heading while it waits (grazing herds)
        public bool Bull;
        public float Lane;         // where across the road it stands (WalkAndStand, ground runners): +1 its own edge .. −1 the far edge
        public bool RedNose;       // a reindeer with Rudolph's glowing red nose (WildlifeRules.Rudolph: December, 5 %)
    }

    /// <summary>
    /// Plans the animals of a stage sector. Moose: only on the road authority's wildlife danger stretches (NVDB 291
    /// Viltfare, any species), at random gaps along each stretch, each with its own way onto the road. Muskox: only inside
    /// the Dovrefjell range (<see cref="InMuskoxArea"/>), independent of the stretches: herds of 3-10 grazing on the fjell
    /// within sight of the road, now and then a herd crossing it one by one or a lone bull standing in it. Deterministic
    /// from the stage seed and sector index (and the stretches), so every player in a room and every replay meets the same
    /// animals at the same place doing the same thing (CONVENTIONS: seeded RallyRandom).
    /// </summary>
    public static class SpawnRules
    {
        public const float SampleStep = 25f;   // m along the route between samples
        public const float MinGap = 150f;      // m between two moose
        /// <summary>
        /// Moose per km of wildlife stretch per unit of density (GameController.ActorDensity 2: one per ~20 km of stretch). Owner
        /// 2026-12-17: "A typical 2 hour ride would show 1-2" on Dovrefjell, where 21 % of the E6 lies on a stretch: ~1.2 per 100 km
        /// there, fewer where the road has fewer stretches (tasks/plan_20261217_animal_rates.md).
        /// </summary>
        public const float ZoneDensity = 0.025f;
        /// <summary>
        /// Muskox herds per km inside the Dovrefjell range per unit of density (density 2: one per ~500 km inside it, so about one
        /// E6 crossing in ten meets a herd). Owner 2026-12-17: muskox are "even more rare than moose".
        /// </summary>
        public const float MuskoxDensity = 0.001f;
        public const float MuskoxMinGap = 500f;

        /// <summary>
        /// The Dovrefjell muskox range (EPSG:25833): Dovrefjell–Sunndalsfjella national park and its surroundings, where the
        /// herd introduced from Greenland in 1932-53 lives (~300 animals): Hjerkinn, Kongsvoll, Snøhetta, Grisungdalen,
        /// Grimsdalen, the E6 over the fjell from Dombås side to Drivdalen and Rv29 east of Hjerkinn towards Folldal.
        /// Corners (lat, lon): 62.17 9.25 · 62.17 9.75 · 62.25 9.95 · 62.40 9.95 · 62.50 9.75 · 62.50 9.30 · 62.35 9.15 · 62.22 9.15.
        /// </summary>
        public static readonly double2[] MuskoxArea =
        {
            new double2(200794, 6906412), new double2(226769, 6904200), new double2(237857, 6912264), new double2(239162, 6928938),
            new double2(229754, 6940876), new double2(206632, 6942842), new double2(197414, 6926872), new double2(196104, 6912432),
        };

        /// <summary>True inside the Dovrefjell muskox range (UTM 33 easting / northing).</summary>
        public static bool InMuskoxArea(double e, double n)
        {
            bool inside = false;
            for (int i = 0, j = MuskoxArea.Length - 1; i < MuskoxArea.Length; j = i++)
            {
                double2 a = MuskoxArea[i], b = MuskoxArea[j];
                if ((a.y > n) != (b.y > n) && e < (b.x - a.x) * (n - a.y) / (b.y - a.y) + a.x) inside = !inside;
            }
            return inside;
        }

        /// <param name="sectorStart">route s where the sector starts</param>
        /// <param name="sectorEnd">route s where it ends</param>
        /// <param name="inZone">true where route s lies on a wildlife danger stretch; null (no data) plans nothing</param>
        /// <param name="density">encounter density at difficulty 1 (0 = none)</param>
        public static List<SpawnPlan> Plan(ulong seed, int sector, float sectorStart, float sectorEnd, Func<float, bool> inZone, float density)
        {
            var plans = new List<SpawnPlan>();
            if (inZone == null || density <= 0 || sectorEnd <= sectorStart) return plans;
            var rng = new RallyRandom(seed).Fork((ulong)(sector + 1));
            float meanGap = math.max(MinGap * 1.2f, 1000f / (density * ZoneDensity));
            foreach (var (runStart, runEnd) in Runs(sectorStart, sectorEnd, inZone))
            {
                // Random gaps along the run: the first moose somewhere in the first mean gap, then MinGap .. 2·mean − MinGap apart.
                float prev = plans.Count > 0 ? plans[plans.Count - 1].S : float.NegativeInfinity;
                for (float at = runStart + rng.Range(0f, meanGap); at <= runEnd; at += rng.Range(MinGap, 2f * meanGap - MinGap))
                {
                    if (at - prev < MinGap) continue;
                    plans.Add(Moose(at, ref rng));
                    prev = at;
                }
            }
            return plans;
        }

        /// <summary>The muskox herds of a sector: inside the Dovrefjell range only (<paramref name="inArea"/> per route s).</summary>
        public static List<SpawnPlan> PlanMuskox(ulong seed, int sector, float sectorStart, float sectorEnd, Func<float, bool> inArea, float density)
        {
            var plans = new List<SpawnPlan>();
            if (inArea == null || density <= 0 || sectorEnd <= sectorStart) return plans;
            var rng = new RallyRandom(seed ^ 0x6D75736B6F78UL).Fork((ulong)(sector + 1));
            float meanGap = math.max(MuskoxMinGap * 1.2f, 1000f / (density * MuskoxDensity));
            float prev = float.NegativeInfinity;
            foreach (var (runStart, runEnd) in Runs(sectorStart, sectorEnd, inArea))
                for (float at = runStart + rng.Range(0f, meanGap); at <= runEnd; at += rng.Range(MuskoxMinGap, 2f * meanGap - MuskoxMinGap))
                {
                    if (at - prev < MuskoxMinGap) continue;
                    AddHerd(plans, at, ref rng);
                    prev = at;
                }
            return plans;
        }

        /// <summary>The runs of [start + 100, end − 50] where <paramref name="inside"/> holds, sampled every <see cref="SampleStep"/> m.</summary>
        static IEnumerable<(float, float)> Runs(float sectorStart, float sectorEnd, Func<float, bool> inside)
        {
            float first = sectorStart + 100f, last = sectorEnd - 50f;
            float runStart = float.NaN;
            for (float s = first; s <= last + SampleStep; s += SampleStep)
            {
                bool zone = s <= last && inside(s);
                if (zone && float.IsNaN(runStart)) runStart = s;
                if (zone || float.IsNaN(runStart)) continue;
                yield return (runStart, math.min(s - SampleStep, last));
                runStart = float.NaN;
            }
        }

        internal static SpawnPlan Moose(float s, ref RallyRandom rng)
        {
            float r = rng.NextFloat();
            var move = r < 0.3f ? ActorMove.Walk : r < 0.6f ? ActorMove.Bound : r < 0.8f ? ActorMove.LeapAndStand : ActorMove.WalkAndStand;
            return new SpawnPlan
            {
                Kind = ActorKind.Moose, S = s,
                Side = rng.NextFloat() < 0.5f ? 1f : -1f,
                Offset = rng.Range(5f, 12f),
                SpeedFactor = rng.Range(0.85f, 1.15f),
                Move = move,
                Trigger = rng.Range(45f, 160f),
                StandTime = rng.Range(3f, 9f),
                Bull = rng.NextFloat() < 0.5f,
            };
        }

        /// <summary>
        /// One muskox encounter: 70 % a herd of 3-10 grazing 20-110 m from the road (alerted at 130-220 m: bunches up and
        /// faces the car), 18 % a herd of 3-8 crossing the road one by one, 12 % a lone bull walking into the road and
        /// standing there 8-20 s.
        /// </summary>
        static void AddHerd(List<SpawnPlan> plans, float s, ref RallyRandom rng)
        {
            float r = rng.NextFloat();
            var move = r < 0.7f ? ActorMove.Graze : r < 0.88f ? ActorMove.Walk : ActorMove.WalkAndStand;
            int n = move == ActorMove.Graze ? rng.Range(3, 11) : move == ActorMove.Walk ? rng.Range(3, 9) : 1;
            float side = rng.NextFloat() < 0.5f ? 1f : -1f;
            float herd = move == ActorMove.Graze ? rng.Range(20f, 110f) : move == ActorMove.Walk ? rng.Range(12f, 30f) : rng.Range(6f, 12f);
            float trigger = move == ActorMove.Graze ? rng.Range(130f, 220f) : rng.Range(70f, 150f);
            for (int m = 0; m < n; m++)
            {
                plans.Add(new SpawnPlan
                {
                    Kind = ActorKind.Muskox, S = s, Side = side, Herd = herd, Member = m,
                    Offset = n == 1 ? herd : math.max(4f, herd + rng.Range(-8f, 8f)),
                    Along = m == 0 ? 0f : rng.Range(-14f, 14f),
                    SpeedFactor = rng.Range(0.85f, 1.15f),
                    Move = move,
                    Trigger = trigger,
                    Delay = move == ActorMove.Walk ? m * rng.Range(0.6f, 1.4f) : 0f,
                    StandTime = n == 1 ? rng.Range(8f, 20f) : rng.Range(3f, 9f),
                    Facing = rng.Range(0f, 2f * math.PI),
                    Bull = n == 1 || rng.NextFloat() < 0.35f,
                });
            }
        }
    }
}
