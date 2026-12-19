using System;
using System.Globalization;

namespace Rally.Core
{
    /// <summary>The four seasons as the TIME picker shows them (Norwegian meteorological seasons).</summary>
    public enum Season : byte { Winter, Spring, Summer, Autumn }

    /// <summary>What the sun does on a day: rises and sets, stays up (midnight sun) or stays down (polar night).</summary>
    public enum SunKind : byte { RisesAndSets, MidnightSun, PolarNight }

    /// <summary>
    /// The sun over one Oslo calendar day at a place, for the TIME picker's 24-hour strip: the geometric elevation every
    /// <see cref="StepMinutes"/> of wall-clock time (0:00 to 24:00, both ends), sunrise and sunset (the centre at −0.833°,
    /// as MET Norway and almanacs count it) in minutes after local midnight, and the day's highest and lowest elevation.
    /// </summary>
    public readonly struct SunDay
    {
        public readonly float[] Elevation;
        public readonly int StepMinutes;
        /// <summary>Minutes after local midnight; -1 if the sun does not rise / set that day. A sunset after midnight (a
        /// late-July night in the north) is counted on from this day's midnight (e.g. 1450 = 00:10 the next day).</summary>
        public readonly int SunriseMinute, SunsetMinute;
        public readonly SunKind Kind;
        public readonly double Highest, Lowest;
        public SunDay(float[] elevation, int step, int rise, int set, SunKind kind, double highest, double lowest)
        { Elevation = elevation; StepMinutes = step; SunriseMinute = rise; SunsetMinute = set; Kind = kind; Highest = highest; Lowest = lowest; }
    }

    /// <summary>
    /// The pure part of the graphical TIME picker (UI/TimePickerView, plan_20261211_time_picker): seasons of the months,
    /// month names, composing the chosen Oslo date and time into a <see cref="TimeChoice"/>, the quick picks on a chosen
    /// date, the sun's day for the strip and the one-line summary.
    /// </summary>
    public static class TimePicker
    {
        /// <summary>Sunrise and sunset: the sun's geometric centre this far under the horizon (refraction + half the disc).</summary>
        public const double HorizonDeg = -0.833;

        static readonly string[] MonthNames =
            { "JANUARY", "FEBRUARY", "MARCH", "APRIL", "MAY", "JUNE", "JULY", "AUGUST", "SEPTEMBER", "OCTOBER", "NOVEMBER", "DECEMBER" };

        /// <summary>Winter December–February, spring March–May, summer June–August, autumn September–November.</summary>
        public static Season SeasonOf(int month) => month == 12 || month <= 2 ? Season.Winter : month <= 5 ? Season.Spring : month <= 8 ? Season.Summer : Season.Autumn;

        /// <summary>The months of a season in calendar order through it (winter: 12, 1, 2).</summary>
        public static int[] MonthsOf(Season s) => s switch
        {
            Season.Winter => new[] { 12, 1, 2 },
            Season.Spring => new[] { 3, 4, 5 },
            Season.Summer => new[] { 6, 7, 8 },
            _ => new[] { 9, 10, 11 },
        };

        public static string Name(Season s) => s.ToString().ToUpperInvariant();
        public static string MonthName(int month) => MonthNames[(month - 1 + 120) % 12];
        public static string MonthShort(int month) => MonthName(month).Substring(0, 3);

        /// <summary>An Oslo wall-clock date and time from the picker: the day clamped to the month (31 → 28 in February), the minute to the day.</summary>
        public static DateTime Compose(int year, int month, int day, int minuteOfDay)
        {
            year = Math.Max(1900, Math.Min(2100, year));
            month = Math.Max(1, Math.Min(12, month));
            day = Math.Max(1, Math.Min(DateTime.DaysInMonth(year, month), day));
            minuteOfDay = Math.Max(0, Math.Min(1439, minuteOfDay));
            return new DateTime(year, month, day, 0, 0, 0, DateTimeKind.Unspecified).AddMinutes(minuteOfDay);
        }

        /// <summary>
        /// A month picked in the season band, as the nearest such month to <paramref name="current"/> (same day, clamped, and
        /// hour): from February 2027, DECEMBER is December 2026 (the same winter), not December 2027; a tie keeps the year.
        /// </summary>
        public static DateTime NearestMonth(DateTime current, int month)
        {
            int best = current.Year, bestGap = int.MaxValue;
            for (int y = current.Year - 1; y <= current.Year + 1; y++)
            {
                int gap = Math.Abs((y - current.Year) * 12 + month - current.Month);
                if (gap < bestGap || (gap == bestGap && y == current.Year)) { best = y; bestGap = gap; }
            }
            return Compose(best, month, current.Day, current.Hour * 60 + current.Minute);
        }

        /// <summary>One month on or back (LEFT / RIGHT on the season band), across the year's end, the day clamped.</summary>
        public static DateTime StepMonth(DateTime current, int step)
        {
            var first = new DateTime(current.Year, current.Month, 1).AddMonths(step);
            return Compose(first.Year, first.Month, current.Day, current.Hour * 60 + current.Minute);
        }

        /// <summary>The quick picks of the HUD's TIME bar and the U key, in their order (no MIDDAY, like the picker).</summary>
        public static readonly TimeMode[] QuickModes = { TimeMode.Now, TimeMode.Dawn, TimeMode.Noon, TimeMode.Dusk, TimeMode.Night };

        /// <summary>
        /// The next quick pick after <paramref name="current"/> (<paramref name="dir"/> +1 forward, -1 back, wrapping). A mode outside
        /// the list (a chosen time, MIDDAY) counts as before the first, so forward gives NOW and back gives NIGHT.
        /// </summary>
        public static TimeMode NextQuick(TimeMode current, int dir = 1)
        {
            int n = QuickModes.Length, i = Array.IndexOf(QuickModes, current);
            if (i < 0) return dir > 0 ? QuickModes[0] : QuickModes[n - 1];
            return QuickModes[((i + dir) % n + n) % n];
        }

        /// <summary>The choice for an Oslo wall-clock moment (share link <c>t=YYYY-MM-DDTHH:MM</c>).</summary>
        public static TimeChoice Choose(DateTime osloLocal) => new TimeChoice(TimeMode.Chosen, OsloTime.ToUtc(osloLocal));

        /// <summary>
        /// A quick pick (DAWN, NOON, DUSK, NIGHT, MIDDAY, NOW) with a date picked: on today's Oslo date the preset itself (the
        /// short link <c>t=dusk</c>, "today at the start"); on another date the preset's moment on that date, as a chosen time.
        /// NOW is always the real clock; MIDDAY is midsummer noon of the picked year.
        /// </summary>
        public static TimeChoice Quick(TimeMode mode, DateTime osloDate, DateTime todayOslo, double lat, double lon)
        {
            if (mode == TimeMode.Now || mode == TimeMode.Chosen) return new TimeChoice(TimeMode.Now);
            if (osloDate.Date == todayOslo.Date) return new TimeChoice(mode);
            return new TimeChoice(TimeMode.Chosen, Minute(SceneTime.Preset(mode, lat, lon, osloDate.Date)));
        }

        static DateTime Minute(DateTime utc) => new DateTime(utc.Year, utc.Month, utc.Day, utc.Hour, utc.Minute, 0, DateTimeKind.Utc);

        /// <summary>The sun over the Oslo day <paramref name="osloDate"/> at (lat, lon): searched minute by minute, sampled every <paramref name="step"/> minutes.</summary>
        public static SunDay Day(double lat, double lon, DateTime osloDate, int step = 10)
        {
            var date = osloDate.Date;
            double El(int m) => SunPosition.At(lat, lon, OsloTime.ToUtc(date.AddMinutes(m))).Elevation;
            var samples = new float[1440 / step + 1];
            int rise = -1, set = -1, firstDown = -1;
            double hi = double.MinValue, lo = double.MaxValue, prev = El(0);
            for (int m = 0; m <= 1440; m++)
            {
                double e = m == 0 ? prev : El(m);
                if (m % step == 0) samples[m / step] = (float)e;
                hi = Math.Max(hi, e); lo = Math.Min(lo, e);
                if (m > 0)
                {
                    if (prev < HorizonDeg && e >= HorizonDeg && rise < 0) rise = m;
                    if (prev >= HorizonDeg && e < HorizonDeg)
                    {
                        if (firstDown < 0) firstDown = m;
                        if (rise >= 0 && set < 0) set = m;
                    }
                }
                prev = e;
            }
            // The sun rose but sets after midnight (a late-summer night in the north): look on into the next day.
            for (int m = 1441; rise >= 0 && set < 0 && m < 2880; m++)
            {
                double e = El(m);
                if (prev >= HorizonDeg && e < HorizonDeg) set = m;
                prev = e;
            }
            // Up at midnight and down for good later that day (the first sunset after the midnight sun): that sunset.
            if (rise < 0) set = firstDown;
            var kind = rise >= 0 || set >= 0 ? SunKind.RisesAndSets : lo >= HorizonDeg ? SunKind.MidnightSun : SunKind.PolarNight;
            return new SunDay(samples, step, rise, set, kind, hi, lo);
        }

        /// <summary>Minutes after midnight as a 24-hour clock: 75 → "01:15", 1450 → "00:10".</summary>
        public static string Clock(int minute)
        {
            minute = ((minute % 1440) + 1440) % 1440;
            return (minute / 60).ToString("00", CultureInfo.InvariantCulture) + ":" + (minute % 60).ToString("00", CultureInfo.InvariantCulture);
        }

        /// <summary>The caption under the strip: SUNRISE 09:18 · SUNSET 15:12, MIDNIGHT SUN (lowest 3°), POLAR NIGHT (highest -2°).</summary>
        public static string SunCaption(in SunDay d) => d.Kind switch
        {
            SunKind.MidnightSun => "MIDNIGHT SUN: the sun does not set" + (d.Lowest >= 0.5 ? FormattableString.Invariant($" (lowest {d.Lowest:0}°)") : " (it touches the horizon at night)"),
            SunKind.PolarNight => "POLAR NIGHT: the sun does not rise" + (d.Highest <= -1.5 ? FormattableString.Invariant($" (highest {d.Highest:0}°)") : " (it nearly reaches the horizon at noon)"),
            _ => (d.SunriseMinute >= 0 ? "SUNRISE " + Clock(d.SunriseMinute) : "SUN UP AT MIDNIGHT")
                 + " · " + (d.SunsetMinute >= 0 ? "SUNSET " + Clock(d.SunsetMinute) + (d.SunsetMinute >= 1440 ? " (AFTER MIDNIGHT)" : "") : "NO SUNSET"),
        };

        /// <summary>The ground's snow in one or two words from the cover 0..1 (Core/SnowCover.Ground).</summary>
        public static string GroundWord(float cover) => cover >= 0.6f ? "SNOW" : cover >= 0.15f ? "PATCHY SNOW" : "NO SNOW";

        /// <summary>"15 FEBRUARY 2027 · 12:00 · WINTER · SUN 14° · SNOW": the picked state in one line.</summary>
        public static string Summary(DateTime osloLocal, double sunDeg, float snowCover)
            => FormattableString.Invariant($"{osloLocal.Day} {MonthName(osloLocal.Month)} {osloLocal.Year} · {osloLocal:HH:mm} · {Name(SeasonOf(osloLocal.Month))} · SUN {Math.Round(sunDeg):0}° · {GroundWord(snowCover)}");
    }
}
