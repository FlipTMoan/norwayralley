using System;
using Rally.Core;
using Rally.World;
using Unity.Mathematics;

namespace Rally.Roads
{
    /// <summary>
    /// Roadworks (owner 2026-12-25: "odd roadworks crews blocking one lane"): when and in which map tile a site stands. Pure, no road data:
    /// every device asks the same questions of (tile, week), so friends in a room meet the same sites whatever they have loaded. The week
    /// (Monday to Sunday) is the date in the seed: a site stands for days, and a visit over midnight changes nothing.
    /// </summary>
    public static class RoadworksRules
    {
        /// <summary>Of the tiles that may have a site (one in nine: <see cref="TileHasSite"/>) the share that has one, by month: the season for
        /// asphalt and digging is May to September; in winter only the odd urgent repair.</summary>
        static readonly float[] MonthShare = { 0.1f, 0.1f, 0.15f, 0.5f, 0.9f, 1f, 1f, 1f, 0.9f, 0.6f, 0.25f, 0.1f };
        public static float Share(DateTime day) => MonthShare[day.Month - 1];

        /// <summary>Weeks since Monday 2000-01-03.</summary>
        public static int Week(DateTime local) => (int)Math.Floor((local.Date - new DateTime(2000, 1, 3)).TotalDays / 7);
        public static DateTime MondayOf(int week) => new DateTime(2000, 1, 3).AddDays(7 * week);

        /// <summary>The crew works on workdays from 07 to 16; outside those hours the site stands alone and its lights go on.</summary>
        public const int WorkFrom = 7, WorkTo = 16;
        public static bool CrewAtWork(DateTime local) => local.Hour >= WorkFrom && local.Hour < WorkTo && Workday(local);

        /// <summary>Monday to Friday, not one of the public holidays (Easter week from Thursday, Ascension, Whit Monday, Christmas Eve too).</summary>
        public static bool Workday(DateTime d)
        {
            if (d.DayOfWeek == DayOfWeek.Saturday || d.DayOfWeek == DayOfWeek.Sunday) return false;
            if (d.Month == 1 && d.Day == 1 || d.Month == 5 && (d.Day == 1 || d.Day == 17) || d.Month == 12 && d.Day >= 24 && d.Day <= 26) return false;
            double easter = (d.Date - FlagDays.EasterSunday(d.Year)).TotalDays;
            return !(easter == -3 || easter == -2 || easter == 1 || easter == 39 || easter == 50);
        }

        public static ulong Hash(long a, long b, long c)
        {
            ulong h = (ulong)a * 0x9E3779B97F4A7C15UL ^ (ulong)b * 0xC2B2AE3D27D4EB4FUL ^ (ulong)c * 0x165667B19E3779F9UL;
            h ^= h >> 29; h *= 0xBF58476D1CE4E5B9UL; h ^= h >> 32; h *= 0x94D049BB133111EBUL; h ^= h >> 29;
            return h;
        }
        public static float Unit(ulong h) => (h >> 40) * (1f / 16777216f);

        static ulong Mark(int i, int j, int week) => Hash(i, j, week);
        public static ulong Seed(TileKey k, int week) => Hash(k.I * 7919L + 13, k.J, week);

        /// <summary>A coarse tile has the week's site when its mark is the lowest of the 3 × 3 tiles round it (so two sites are a whole tile, 2 km,
        /// apart or more) and the season's <paramref name="share"/> takes it.</summary>
        public static bool TileHasSite(TileKey k, int week, float share)
        {
            ulong me = Mark(k.I, k.J, week);
            for (int dj = -1; dj <= 1; dj++) for (int di = -1; di <= 1; di++) if ((di != 0 || dj != 0) && Mark(k.I + di, k.J + dj, week) <= me) return false;
            return Unit(Seed(k, week)) < share;
        }

        /// <summary>The site's lowered limit for a road's posted one (N301 3.2.3: 50 or 30 at roadworks; at most 60 towards temporary lights).</summary>
        public static int LimitFor(int posted) => posted > 50 ? 50 : 30;
        /// <summary>What traffic keeps past a site, and the mean speed the clearing time is reckoned with (km/h).</summary>
        public static float TrafficKmh(int limit) => limit >= 50 ? 36f : 27f;
        public static float ClearingKmh(int limit) => limit >= 50 ? 35f : 25f;

        /// <summary>Green each way (s): N301 fig. 3.4.3's timed lights for 400–500 vehicles an hour at 20 s of clearing have 10–14 s.</summary>
        public const float Green = 12f;
        /// <summary>N301 fig. 3.4.2: the time to clear the lane is the length between the lights at the expected mean speed + 5 s.</summary>
        public static float Clearing(float metres, int limit) => metres / (ClearingKmh(limit) / 3.6f) + 5f;
    }
}
