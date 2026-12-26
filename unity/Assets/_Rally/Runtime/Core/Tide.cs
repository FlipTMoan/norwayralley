using System;
using Unity.Mathematics;

namespace Rally.Core
{
    /// <summary>
    /// The tide at Bodø and the current of Saltstraumen from the moon's rhythm alone: the half-day lunar tide (12 h 25 min) and its spring and neap
    /// over the half moon (14.77 days, strongest at new and full moon). High water there stands about 12 hours after the moon's passage. No tide
    /// table is read: the hours may be off by about one.
    /// </summary>
    public static class Tide
    {
        public const double HalfDayH = 12.4206, HalfMonthH = 14.7653 * 24;
        /// <summary>A new moon (2000-01-06 18:14 UTC) and the high water at Bodø that followed it.</summary>
        static readonly DateTime NewMoon = new DateTime(2000, 1, 6, 18, 14, 0, DateTimeKind.Utc), HighWater = new DateTime(2000, 1, 6, 23, 4, 0, DateTimeKind.Utc);

        /// <summary>1 at a spring tide (new or full moon), 0.55 at neap.</summary>
        public static float Spring(DateTime utc) => (float)(0.775 + 0.225 * math.cos(2 * math.PI_DBL * (utc - NewMoon).TotalHours / HalfMonthH));

        /// <summary>The water's height against the mean, −1 … 1 of a spring tide.</summary>
        public static float Height(DateTime utc) => (float)math.cos(2 * math.PI_DBL * (utc - HighWater).TotalHours / HalfDayH) * Spring(utc);

        /// <summary>The current through a strait to a closed fjord: + in (rising water), − out, 0 when it turns; 1 at a spring tide's strongest.</summary>
        public static float Current(DateTime utc) => -(float)math.sin(2 * math.PI_DBL * (utc - HighWater).TotalHours / HalfDayH) * Spring(utc);
    }
}
