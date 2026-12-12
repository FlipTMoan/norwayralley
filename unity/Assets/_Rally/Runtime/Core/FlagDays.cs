using System;

namespace Rally.Core
{
    /// <summary>
    /// Norway's official flag days and flag hours (owner 2026-12-12: "a Norwegian flag should be flown on Norwegian flag-days";
    /// plan_20261212_flagpoles). Source: regjeringen.no "Norges flagg" (UD; forskrift om bruk av statsflagget, § 4 flag days, flag
    /// hours), checked 2026-12-12.
    /// <list type="bullet">
    /// <item>Fixed days: 1 Jan, 21 Jan, 6 Feb (Samefolkets dag), 21 Feb, 1 May, 8 May, 17 May (Grunnlovsdagen), 7 Jun, 4 Jul, 20 Jul,
    /// 29 Jul (Olsok), 19 Aug, 25 Dec. Movable: 1. påskedag, 1. pinsedag and the day of a Storting election. A hearing of 19 Oct 2026
    /// proposes dropping 21 Feb (King Harald V's birthday) after the change of monarch; it is kept until that is decided
    /// (<see cref="KingHaraldDay"/>).</item>
    /// <item>The election day is set by the government each time (a Monday in September), so it cannot be derived: only the known
    /// dates (<see cref="ElectionDays"/>) count.</item>
    /// <item>Hours: up at 08:00 (March–October) or 09:00 (November–February), down at sunset but at the latest 21:00. In Nordland,
    /// Troms and Finnmark in November–February 10:00–15:00 (that also covers the polar night). The counties are taken as latitude ≥
    /// <see cref="NorthLat"/>. Midnight sun: no sunset, so down at 21:00. A day whose sun stays down through the whole window (only
    /// possible north of that line, which has its own rule then) has no flag.</item>
    /// </list>
    /// </summary>
    public static class FlagDays
    {
        /// <summary>Nordland's southern edge, roughly (HouseStyles.RegionAt's Nord-Norge line).</summary>
        public const double NorthLat = 64.95;
        /// <summary>The sun's centre at sunset (refraction and the disc's radius): −0.833°.</summary>
        public const double SunsetElevation = -0.833;
        /// <summary>21 Feb (King Harald V's birthday) is a flag day: proposed dropped (hearing 2026-10-19), still in the regulation.</summary>
        public const bool KingHaraldDay = true;

        /// <summary>Storting election days known (set by the government each time; add the next when it is set).</summary>
        public static readonly DateTime[] ElectionDays =
        {
            new DateTime(2013, 9, 9), new DateTime(2017, 9, 11), new DateTime(2021, 9, 13), new DateTime(2025, 9, 8),
        };

        static readonly (int month, int day)[] Fixed =
        {
            (1, 1), (1, 21), (2, 6), (2, 21), (5, 1), (5, 8), (5, 17), (6, 7), (7, 4), (7, 20), (7, 29), (8, 19), (12, 25),
        };

        /// <summary>The link's switch (a debug and test aid): <c>&amp;flag=1</c> flags up whatever the date and hour, <c>&amp;flag=0</c>
        /// never; null: by the rules.</summary>
        public static bool? Override;

        /// <summary>The switch from a link's query (<c>flag=1</c> / <c>flag=0</c>), null without one.</summary>
        public static bool? FromQuery(string query)
            => query == null ? (bool?)null : query.Contains("flag=1") ? true : query.Contains("flag=0") ? false : (bool?)null;

        /// <summary>Easter Sunday (1. påskedag) of a Gregorian year (the anonymous Gregorian computus, Meeus/Butcher).</summary>
        public static DateTime EasterSunday(int year)
        {
            int a = year % 19, b = year / 100, c = year % 100, d = b / 4, e = b % 4, f = (b + 8) / 25, g = (b - f + 1) / 3;
            int h = (19 * a + b - d - g + 15) % 30, i = c / 4, k = c % 4, l = (32 + 2 * e + 2 * i - h - k) % 7, m = (a + 11 * h + 22 * l) / 451;
            int month = (h + l - 7 * m + 114) / 31, day = (h + l - 7 * m + 114) % 31 + 1;
            return new DateTime(year, month, day);
        }

        /// <summary>Whether a (Norwegian) date is an official flag day.</summary>
        public static bool IsFlagDay(DateTime date)
        {
            date = date.Date;
            foreach (var (month, day) in Fixed)
                if (date.Month == month && date.Day == day && (KingHaraldDay || month != 2 || day != 21)) return true;
            var easter = EasterSunday(date.Year);
            if (date == easter || date == easter.AddDays(49)) return true;   // 1. påskedag, 1. pinsedag
            return Array.IndexOf(ElectionDays, date) >= 0;
        }

        /// <summary>
        /// The flag's local hours on a date at a place: false when it is no flag day or the sun stays down through the window.
        /// <paramref name="up"/> and <paramref name="down"/> are local (Norwegian) times on that date.
        /// </summary>
        public static bool FlagHours(DateTime date, double lat, double lon, out DateTime up, out DateTime down)
        {
            date = date.Date;
            up = down = date;
            if (!IsFlagDay(date)) return false;
            bool winter = date.Month >= 11 || date.Month <= 2;
            if (winter && lat >= NorthLat) { up = date.AddHours(10); down = date.AddHours(15); return true; }
            up = date.AddHours(winter ? 9 : 8);
            var latest = date.AddHours(21);
            // The first sunset after the flag goes up: scan in 5-minute steps, then halve the step to the minute.
            bool upAtStart = Elevation(up, lat, lon) > SunsetElevation, wasUp = upAtStart;
            down = latest;
            var t = up;
            while (t < latest)
            {
                var next = t.AddMinutes(5) < latest ? t.AddMinutes(5) : latest;
                bool isUp = Elevation(next, lat, lon) > SunsetElevation;
                if (wasUp && !isUp)
                {
                    var a = t; var b = next;
                    while ((b - a).TotalSeconds > 30) { var mid = a.AddTicks((b - a).Ticks / 2); if (Elevation(mid, lat, lon) > SunsetElevation) a = mid; else b = mid; }
                    down = b;
                    return true;
                }
                wasUp |= isUp;
                t = next;
            }
            return wasUp;   // the sun never rose in the window: no flag
        }

        static double Elevation(DateTime local, double lat, double lon) => SunPosition.At(lat, lon, OsloTime.ToUtc(local)).Elevation;

        // The last answer (the hours change only with the date and the place).
        static DateTime cDate = DateTime.MinValue; static double cLat = double.NaN, cLon = double.NaN;
        static bool cOk; static DateTime cUp, cDown;

        /// <summary>Whether the flags fly at a local (Norwegian) moment at a place (<see cref="Override"/> wins). Cached per date and
        /// 0.05° of place, so it is cheap every frame.</summary>
        public static bool FlagUp(DateTime local, double lat, double lon)
        {
            if (Override.HasValue) return Override.Value;
            double qLat = Math.Round(lat * 20) / 20, qLon = Math.Round(lon * 20) / 20;
            if (local.Date != cDate || qLat != cLat || qLon != cLon)
            {
                cOk = FlagHours(local.Date, qLat, qLon, out cUp, out cDown);
                cDate = local.Date; cLat = qLat; cLon = qLon;
            }
            return cOk && local >= cUp && local < cDown;
        }
    }
}
