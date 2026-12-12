using System;

namespace Rally.Core
{
    /// <summary>
    /// The Norwegian Christmas season (owner 2026-12-11: "In december, add some christmas lights in some windows, as well as light
    /// decorated spruce trees in a few gardens"): how much of the decoration is up on a local date, 0 … 1. The adventsstake and
    /// the adventsstjerne go up on the first Sunday of Advent (the fourth Sunday before Christmas, 27 Nov – 3 Dec), more lights
    /// and garden trees through December (half on Advent Sunday, all by Lucia, 13 Dec), everything stays to Epiphany
    /// (helligtrekongersdag, 6 Jan) and is gone by the end of tjugendedagen (13 Jan, "Knut kjører julen ut"). Each house, window
    /// and garden tree shows when its own fixed hash is under the amount, so the street fills and empties gradually.
    /// The lights only burn after dark: <see cref="WindowLights.Darkness"/>. Shader global <c>_Xmas</c> = (amount, darkness).
    /// </summary>
    public static class ChristmasSeason
    {
        /// <summary>The share up on the first Sunday of Advent; all are up on <see cref="FullDay"/> December.</summary>
        public const float AdventShare = 0.5f;
        public const int FullDay = 13, EpiphanyDay = 6, EndDay = 13;

        /// <summary>The link's switch (a debug and test aid): <c>&amp;xmas=1</c> the season at its full amount whatever the date,
        /// <c>&amp;xmas=0</c> none (the A/B for frame time); null: by the date.</summary>
        public static float? Override;

        /// <summary>The switch from a link's query (<c>xmas=1</c> / <c>xmas=0</c>), null without one.</summary>
        public static float? FromQuery(string query)
            => query == null ? (float?)null : query.Contains("xmas=1") ? 1f : query.Contains("xmas=0") ? 0f : (float?)null;

        /// <summary>The first Sunday of Advent of a year: the Sunday 27 Nov … 3 Dec (four Sundays before 25 Dec).</summary>
        public static DateTime AdventSunday(int year)
        {
            var christmas = new DateTime(year, 12, 25);
            int back = (int)christmas.DayOfWeek;   // days back to the Sunday on or before Christmas Day
            if (back == 0) back = 7;               // Christmas on a Sunday: that Sunday is not an Advent Sunday
            return christmas.AddDays(-back - 21);
        }

        /// <summary>How much of the decoration is up at a local (Norwegian) moment, 0 … 1 (<see cref="Override"/> wins).</summary>
        public static float Amount(DateTime local) => Override ?? AmountOn(local);

        /// <summary>As <see cref="Amount"/>, by the date alone.</summary>
        public static float AmountOn(DateTime local)
        {
            var day = local.Date;
            double hours = local.TimeOfDay.TotalHours;
            if (day.Month == 1)
            {
                if (day.Day <= EpiphanyDay) return 1f;
                if (day.Day > EndDay) return 0f;
                // 7 Jan 00:00 → 13 Jan 24:00: 1 → 0
                double t = ((day.Day - EpiphanyDay - 1) * 24.0 + hours) / ((EndDay - EpiphanyDay) * 24.0);
                return (float)Math.Clamp(1.0 - t, 0.0, 1.0);
            }
            var advent = AdventSunday(day.Year);
            if (day < advent) return 0f;
            var full = new DateTime(day.Year, 12, FullDay);
            if (day >= full) return 1f;
            double u = ((day - advent).TotalDays * 24.0 + hours) / ((full - advent).TotalDays * 24.0);
            return (float)(AdventShare + (1.0 - AdventShare) * Math.Clamp(u, 0.0, 1.0));
        }
    }
}
