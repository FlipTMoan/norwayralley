using System;
using System.Text.RegularExpressions;

namespace Rally.Geo
{
    /// <summary>
    /// The common part of OSM <c>opening_hours</c> (24/7; rules like <c>Mo-Fr 07:00-23:00; Sa,Su 09:00-21:00; PH off</c>, times past
    /// midnight); anything else is not understood (null: unknown). A later rule replaces the earlier ones on the days it names.
    /// </summary>
    public static class OpeningHours
    {
        static readonly string[] Days = { "Mo", "Tu", "We", "Th", "Fr", "Sa", "Su" };
        static readonly Regex RuleComma = new Regex(@"(?<=\d),\s*(?=(Mo|Tu|We|Th|Fr|Sa|Su|PH|SH)\b)");   // "08:00-20:00, Sa …" (not "Sa,Su")

        /// <summary>Open at the local (Norwegian) time <paramref name="local"/>: true / false, null when the hours are missing or not understood.</summary>
        public static bool? Open(string hours, DateTime local)
        {
            if (string.IsNullOrWhiteSpace(hours)) return null;
            var h = hours.Trim();
            if (h == "24/7") return true;
            int day = ((int)local.DayOfWeek + 6) % 7, prev = (day + 6) % 7;   // Monday 0
            int min = local.Hour * 60 + local.Minute;
            bool result = false, any = false;
            foreach (var raw in RuleComma.Replace(h, ";").Split(';'))
            {
                var r = raw.Trim();
                if (r.Length == 0 || r.StartsWith("PH") || r.StartsWith("SH")) continue;
                string dayPart = "Mo-Su", timePart = r;
                if (!char.IsDigit(r[0]))
                {
                    int sp = r.IndexOf(' ');
                    if (sp < 0) return null;
                    dayPart = r.Substring(0, sp); timePart = r.Substring(sp + 1).Trim();
                }
                var days = DaySet(dayPart);
                if (days == null) return null;
                bool openToday = false, spill = false;
                if (timePart != "off" && timePart != "closed")
                    foreach (var span in timePart.Split(','))
                    {
                        var t = span.Trim().TrimEnd('+');
                        int dash = t.IndexOf('-');
                        if (dash < 0 || !Minutes(t.Substring(0, dash), out int a) || !Minutes(t.Substring(dash + 1), out int b)) return null;
                        if (b <= a) { if (days[day] && min >= a) openToday = true; if (days[prev] && min < b) spill = true; }   // past midnight
                        else if (days[day] && min >= a && min < b) openToday = true;
                    }
                if (days[day]) result = openToday;
                if (spill) result = true;
                any = true;
            }
            return any ? result : (bool?)null;
        }

        static bool[] DaySet(string s)
        {
            var set = new bool[7];
            foreach (var part in s.Split(','))
            {
                var p = part.Trim();
                int dash = p.IndexOf('-');
                int a = Array.IndexOf(Days, dash < 0 ? p : p.Substring(0, dash)), b = dash < 0 ? a : Array.IndexOf(Days, p.Substring(dash + 1));
                if (a < 0 || b < 0) return null;
                for (int i = a; ; i = (i + 1) % 7) { set[i] = true; if (i == b) break; }
            }
            return set;
        }

        static bool Minutes(string s, out int m)
        {
            m = 0;
            var p = s.Trim().Split(':');
            if (p.Length > 2 || !int.TryParse(p[0], out int hh) || hh < 0 || hh > 48) return false;
            int mm = 0;
            if (p.Length == 2 && (!int.TryParse(p[1], out mm) || mm < 0 || mm > 59)) return false;
            m = hh * 60 + mm;
            return true;
        }
    }
}
