using System;

namespace Rally.Core
{
    /// <summary>
    /// Norwegian wall-clock time (Europe/Oslo: CET, CEST in summer) by the EU rule, without TimeZoneInfo (not reliable in
    /// WebGL builds): summer time from the last Sunday of March to the last Sunday of October, both at 01:00 UTC.
    /// </summary>
    public static class OsloTime
    {
        public static bool IsSummer(DateTime utc)
        {
            int y = utc.Year;
            return utc >= LastSunday(y, 3).AddHours(1) && utc < LastSunday(y, 10).AddHours(1);
        }

        /// <summary>Hours ahead of UTC at that moment: 1 or 2.</summary>
        public static int OffsetHours(DateTime utc) => IsSummer(utc) ? 2 : 1;

        public static DateTime ToLocal(DateTime utc) => DateTime.SpecifyKind(utc.AddHours(OffsetHours(utc)), DateTimeKind.Unspecified);

        /// <summary>The UTC moment of an Oslo wall-clock time (in the autumn's repeated hour the summer one; the skipped spring hour counts as winter time).</summary>
        public static DateTime ToUtc(DateTime local)
        {
            var summer = DateTime.SpecifyKind(local.AddHours(-2), DateTimeKind.Utc);
            if (IsSummer(summer)) return summer;
            return DateTime.SpecifyKind(local.AddHours(-1), DateTimeKind.Utc);
        }

        static DateTime LastSunday(int year, int month)
        {
            var d = new DateTime(year, month, DateTime.DaysInMonth(year, month), 0, 0, 0, DateTimeKind.Utc);
            return d.AddDays(-(int)d.DayOfWeek);
        }
    }
}
