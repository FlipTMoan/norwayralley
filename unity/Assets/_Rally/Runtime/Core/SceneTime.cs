using System;
using System.Globalization;

namespace Rally.Core
{
    /// <summary>The TIME menu: real time now, a moment of today at the start point, MIDDAY (bright summer sun at the start point) or a chosen date and hour.</summary>
    public enum TimeMode : byte { Now, Dawn, Noon, Midday, Dusk, Night, Chosen }

    /// <summary>
    /// The player's time choice (TIME menu, share link <c>&amp;t=</c>) and the UTC moment it means at a place. "Now" is the
    /// real time; the presets are moments of today (Oslo date) at the start point found from the sun itself, so they work in
    /// the polar night and under the midnight sun: Noon the sun's highest, Night its lowest, Dawn / Dusk the morning and
    /// evening passage through mid civil twilight (−3°, or half a degree inside the day's range where the sun never gets there).
    /// </summary>
    public readonly struct TimeChoice
    {
        public readonly TimeMode Mode;
        /// <summary>The chosen moment (UTC) when <see cref="Mode"/> is Chosen.</summary>
        public readonly DateTime ChosenUtc;
        public TimeChoice(TimeMode mode, DateTime chosenUtc = default) { Mode = mode; ChosenUtc = chosenUtc; }
        public static TimeChoice Now => new TimeChoice(TimeMode.Now);

        /// <summary>The next choice on the TIME button: Now → Dawn → Noon → Midday → Dusk → Night → Now (a chosen time goes back to Now).</summary>
        public TimeChoice Next() => new TimeChoice(Mode >= TimeMode.Night ? TimeMode.Now : Mode + 1);

        /// <summary>The UTC moment this choice means at (lat, lon), given the real time now.</summary>
        public DateTime Resolve(double lat, double lon, DateTime nowUtc)
        {
            switch (Mode)
            {
                case TimeMode.Chosen: return ChosenUtc;
                case TimeMode.Now: return nowUtc;
                default: return SceneTime.Preset(Mode, lat, lon, OsloTime.ToLocal(nowUtc).Date);
            }
        }

        /// <summary>The share-link value: dawn, noon, midday, dusk, night, or the Oslo time 2026-12-24T15:00; null for Now (no parameter).</summary>
        public string ToQuery()
        {
            if (Mode == TimeMode.Now) return null;
            if (Mode == TimeMode.Chosen) return OsloTime.ToLocal(ChosenUtc).ToString("yyyy-MM-dd'T'HH:mm", CultureInfo.InvariantCulture);
            return Mode.ToString().ToLowerInvariant();
        }

        /// <summary>A share-link value or a typed time ("2026-12-24 15:00", "2026-12-24T15:00", Oslo time; "now", "dusk" …); null if not understood.</summary>
        public static TimeChoice? Parse(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return null;
            text = text.Trim();
            foreach (TimeMode m in Enum.GetValues(typeof(TimeMode)))
                if (m != TimeMode.Chosen && string.Equals(text, m.ToString(), StringComparison.OrdinalIgnoreCase)) return new TimeChoice(m);
            string[] formats = { "yyyy-MM-dd'T'HH:mm", "yyyy-MM-dd HH:mm", "yyyy-MM-dd'T'HH", "yyyy-MM-dd HH", "yyyy-MM-dd" };
            if (DateTime.TryParseExact(text, formats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var local)
                && local.Year >= 1900 && local.Year <= 2100)
                return new TimeChoice(TimeMode.Chosen, OsloTime.ToUtc(local));
            return null;
        }

        /// <summary>The share-link <c>t</c> parameter of a query string, or null.</summary>
        public static TimeChoice? FromQuery(string query)
        {
            if (string.IsNullOrEmpty(query)) return null;
            foreach (var part in query.TrimStart('?').Split('&'))
                if (part.StartsWith("t=", StringComparison.Ordinal)) return Parse(Uri.UnescapeDataString(part.Substring(2)));
            return null;
        }

        /// <summary>The query with its <c>t</c> parameter set to this choice (removed for Now).</summary>
        public string Apply(string query)
        {
            query ??= "";
            var parts = new System.Collections.Generic.List<string>();
            foreach (var part in query.TrimStart('?').Split('&'))
                if (part.Length > 0 && !part.StartsWith("t=", StringComparison.Ordinal)) parts.Add(part);
            var t = ToQuery();
            if (t != null) parts.Add("t=" + t);
            return parts.Count == 0 ? "" : "?" + string.Join("&", parts);
        }
    }

    public static class SceneTime
    {
        /// <summary>Dawn and dusk: the sun this far under the horizon (mid civil twilight: dim, the headlights on).</summary>
        public const double TwilightDeg = -3;

        /// <summary>The UTC moment of a preset on an Oslo calendar day at (lat, lon), searched minute by minute.</summary>
        public static DateTime Preset(TimeMode mode, double lat, double lon, DateTime osloDate)
        {
            // MIDDAY (owner 2026-12-09: "mid day, bright sunlight"): today's noon is dim half the year up here, so it is the
            // sun's highest on midsummer day (21 June of this year) at the start point - a bright summer day, summer roads.
            if (mode == TimeMode.Midday) return Preset(TimeMode.Noon, lat, lon, new DateTime(osloDate.Year, 6, 21));
            var start = OsloTime.ToUtc(osloDate.Date);
            const int N = 1440;
            var el = new double[N];
            int hi = 0, lo = 0;
            for (int i = 0; i < N; i++)
            {
                el[i] = SunPosition.At(lat, lon, start.AddMinutes(i)).Apparent;
                if (el[i] > el[hi]) hi = i;
                if (el[i] < el[lo]) lo = i;
            }
            if (mode == TimeMode.Noon) return start.AddMinutes(hi);
            if (mode == TimeMode.Night) return start.AddMinutes(lo);
            double target = Math.Max(el[lo] + 0.5, Math.Min(el[hi] - 0.5, TwilightDeg));
            // Walk from the sun's highest point back (dawn) or on (dusk, past midnight if need be) to where it drops under the target.
            int dir = mode == TimeMode.Dawn ? -1 : 1;
            for (int k = 1; k < N; k++)
            {
                int i = hi + dir * k;
                double e = SunPosition.At(lat, lon, start.AddMinutes(i)).Apparent;
                if (e < target) return start.AddMinutes(i - dir);
            }
            return start.AddMinutes(hi);
        }

        /// <summary>The word for the light: DAY, GOLDEN HOUR, CIVIL TWILIGHT …</summary>
        public static string PhaseName(DayPhase p) => p switch
        {
            DayPhase.Day => "DAYLIGHT",
            DayPhase.Golden => "GOLDEN HOUR",
            DayPhase.Civil => "CIVIL TWILIGHT",
            DayPhase.Nautical => "NAUTICAL TWILIGHT",
            DayPhase.Astronomical => "ASTRONOMICAL TWILIGHT",
            _ => "NIGHT",
        };
    }
}
