using System;
using Unity.Mathematics;

namespace Rally.Core
{
    /// <summary>
    /// When a lake carries ice a car can drive on (tasks/plan_20261211_lake_ice.md): a climate guess from the date, the
    /// latitude, the lake's height and the oceanic coast, like <see cref="WinterRoads"/> and <see cref="SnowCover"/> (no
    /// weather: the forecast's air temperature says nothing about weeks of frost). Safe ice from <see cref="FreezeDay"/> to
    /// <see cref="BreakDay"/>: 13 December to 10 April at 59° N and sea level inland, each end 3 days further out per degree
    /// north and 4.5 days per 100 m up, 59 / 45 days shorter at the ends on the oceanic coast (bioclimatic sections O2/O3), never
    /// before 13 September or after 29 June. That gives small lakes round Oslo early December to mid-April, mountain lakes at
    /// 1000 m from late October to late May, inner Finnmark early November to mid-May, and the west coast a few weeks in
    /// February at most (NVE ice observations: freeze-up November–December in the lowlands, ice-out April in the south-east,
    /// June in the high mountains). Both ends grow with height, so for one date, latitude and coast flag a lake is frozen
    /// exactly when its level is at or above <see cref="MinFrozenHeight"/>: one number for the world and the water shader.
    /// The first month the ice is bare; then the snow settles on it (<see cref="SnowShare"/>; owner 2026-12-23: "lakes should be ice covered
    /// in the first frost month, but later in winter the snow should lie on the ice"; the freeze moved 14 days forward with it).
    /// The sea, fjords, rivers and flowing water never freeze here (that is the caller's: <c>Water</c> marks lakes).
    /// </summary>
    public static class LakeIce
    {
        public const float FreezeBase = -19f, BreakBase = 100f;          // days from 1 January at 59° N, 0 m, inland
        public const float DaysPerDegree = 3f, DaysPer100m = 4.5f, CoastFreezeDays = 59f, CoastDays = 45f;
        public const float EarliestFreeze = -110f, LatestBreak = 179f;  // 13 September, 29 June

        /// <summary>Days from 1 January (Norwegian calendar day), in −182..182: autumn negative.</summary>
        public static int DaysFromNewYear(DateTime date) => ((date.DayOfYear - 1 + 182) % 365 + 365) % 365 - 182;

        static float Shift(double lat, float height) => DaysPerDegree * (float)(lat - 59.0) + DaysPer100m * 0.01f * math.max(0f, height);

        /// <summary>The day (from 1 January, negative in autumn) the ice is safe to drive on.</summary>
        public static float FreezeDay(double lat, float height, bool coastal)
            => math.max(EarliestFreeze, FreezeBase - Shift(lat, height) + (coastal ? CoastFreezeDays : 0f));

        /// <summary>The last day (from 1 January) of safe ice.</summary>
        public static float BreakDay(double lat, float height, bool coastal)
            => math.min(LatestBreak, BreakBase + Shift(lat, height) - (coastal ? CoastDays : 0f));

        /// <summary>A lake at <paramref name="level"/> m above sea level carries ice on that date.</summary>
        public static bool Frozen(DateTime date, double lat, float level, bool coastal) => level >= MinFrozenHeight(date, lat, coastal);

        /// <summary>
        /// The lowest lake level (m above sea level) frozen on that date at that latitude and coast: +∞ when no lake is,
        /// −∞ when every lake is (a frozen sea-level lake: the height then does not matter).
        /// </summary>
        public static float MinFrozenHeight(DateTime date, double lat, bool coastal)
        {
            int d = DaysFromNewYear(date);
            if (d < EarliestFreeze || d > LatestBreak) return float.PositiveInfinity;
            float k = DaysPer100m * 0.01f, lat0 = DaysPerDegree * (float)(lat - 59.0), coast = coastal ? CoastDays : 0f;
            // Frozen when FreezeBase − lat0 − k·h + coastFreeze ≤ d and d ≤ BreakBase + lat0 + k·h − coast (the caps checked above).
            float fromFreeze = (FreezeBase - lat0 + (coastal ? CoastFreezeDays : 0f) - d) / k;
            float fromBreak = (d - BreakBase - lat0 + coast) / k;
            float h = math.max(fromFreeze, fromBreak);
            return h <= 0f ? float.NegativeInfinity : h;
        }

        /// <summary>The ice is bare this many days, and under snow (where the season has snow at that height) from the second.</summary>
        public const float BareDays = 26f, SnowDays = 46f;

        /// <summary>
        /// The ice's age for the water shader (<c>_LakeIce.zw</c>) and the world: x = days since a lake at sea level froze (negative: not yet), to
        /// which <see cref="DaysPer100m"/> is added by height; y = the most any lake can have.
        /// </summary>
        public static float2 AgeParams(DateTime date, double lat, bool coastal)
        {
            int d = DaysFromNewYear(date);
            return new float2(d - (FreezeBase - DaysPerDegree * (float)(lat - 59.0) + (coastal ? CoastFreezeDays : 0f)), d - EarliestFreeze);
        }

        public static float AgeFromParams(float2 p, float level) => math.min(p.y, p.x + DaysPer100m * 0.01f * math.max(0f, level));

        /// <summary>How much of the season's snow lies on ice of that age (days): none the first weeks, all from <see cref="SnowDays"/>.</summary>
        public static float SnowShare(float age) => math.smoothstep(BareDays, SnowDays, age);

        /// <summary>The surface name for the HUD and the debug window.</summary>
        public static string Name(bool snow) => snow ? "SNOW ON LAKE ICE" : "LAKE ICE";
    }
}
