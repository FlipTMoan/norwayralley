using System;
using System.Collections.Generic;
using System.Globalization;
using Rally.Core;

namespace Rally.Gameplay
{
    /// <summary>
    /// Pure text and layout for the debug window (F10 / F3; GameController.DebugText): the clock line, the nearest road, the
    /// last warnings of the log, a short browser name, the copied snapshot (COPY / F9) and where the panel stands so the
    /// position map (K, a page element over the canvas) does not hide it.
    /// </summary>
    public static class DebugReport
    {
        /// <summary>The panel's box in UI Toolkit pixels (Hud.uss <c>.debugPanel</c>): width, default top and the side margin.</summary>
        public const float PanelWidth = 340f, PanelTop = 120f, Margin = 12f;
        /// <summary>Room kept free under the panel for the speedometer row and the status line.</summary>
        public const float BottomReserve = 90f, MinHeight = 120f;

        /// <summary>"2026-12-11 10:15:03 UTC · 11:15:03 Oslo".</summary>
        public static string Clock(DateTime utc) =>
            string.Format(CultureInfo.InvariantCulture, "{0:yyyy-MM-dd HH:mm:ss} UTC · {1:HH:mm:ss} Oslo", utc, OsloTime.ToLocal(utc));

        /// <summary>The page's address with a query: <paramref name="page"/> is origin + path (empty outside the browser).</summary>
        public static string PageUrl(string page, string query)
        {
            query = (query ?? "").TrimStart('?');
            return (page ?? "") + (query.Length > 0 ? "?" + query : "");
        }

        /// <summary>
        /// The "here" query: a free drive at <paramref name="drive"/> ("?drive=LAT,LON") with every other setting of the page's
        /// query (time, weather, car, tyres …) kept and its stage (route, drive, seed) dropped.
        /// </summary>
        public static string HereQuery(string pageQuery, string drive)
        {
            var sb = new System.Text.StringBuilder((drive ?? "").TrimStart('?'));
            foreach (var part in (pageQuery ?? "").TrimStart('?').Split('&'))
                if (part.Length > 0 && !part.StartsWith("route=", StringComparison.Ordinal) && !part.StartsWith("drive=", StringComparison.Ordinal)
                    && !part.StartsWith("seed=", StringComparison.Ordinal))
                    sb.Append('&').Append(part);
            return sb.ToString();
        }

        /// <summary>
        /// The text COPY puts on the clipboard: a UTC stamp, the page as it is now (its query holds the stage, time and weather)
        /// and a link that starts a free drive where the car is, then the panel's lines.
        /// </summary>
        public static string Snapshot(string panel, DateTime utc, string pageUrl, string hereUrl) =>
            string.Format(CultureInfo.InvariantCulture, "Grand Tour Norway debug snapshot {0:yyyy-MM-ddTHH:mm:ssZ}\npage {1}\nhere {2}\n\n{3}\n",
                utc, string.IsNullOrEmpty(pageUrl) ? "-" : pageUrl, string.IsNullOrEmpty(hereUrl) ? "-" : hereUrl, panel);

        /// <summary>
        /// The nearest road in one line: "road Rv 13 Vossevegen · primary · OSM way 4045 · 7.5 m wide · limit 60 km/h (sign 60) ·
        /// 1.2 m from the centre line · bridge". Unknown parts are left out (a limit of 0 is unknown).
        /// </summary>
        public static string Road(string name, string reference, string kind, long wayId, float widthM, int osmKmh, int signKmh,
                                  double distanceM, bool bridge, bool tunnel)
        {
            var parts = new List<string>(8);
            string label = string.IsNullOrEmpty(reference) ? name : string.IsNullOrEmpty(name) || name == reference ? reference : reference + " " + name;
            parts.Add("road " + (string.IsNullOrEmpty(label) ? "(no name)" : label));
            if (!string.IsNullOrEmpty(kind)) parts.Add(kind);
            if (wayId != 0) parts.Add(string.Format(CultureInfo.InvariantCulture, "OSM way {0}", wayId));
            if (widthM > 0f) parts.Add(string.Format(CultureInfo.InvariantCulture, "{0:0.0} m wide", widthM));
            if (osmKmh > 0 || signKmh > 0)
                parts.Add(osmKmh > 0 && signKmh > 0 ? string.Format(CultureInfo.InvariantCulture, "limit {0} km/h (sign {1})", osmKmh, signKmh)
                        : string.Format(CultureInfo.InvariantCulture, "limit {0} km/h{1}", osmKmh > 0 ? osmKmh : signKmh, osmKmh > 0 ? " (OSM)" : " (sign)"));
            parts.Add(string.Format(CultureInfo.InvariantCulture, "{0:0.0} m from the centre line", distanceM));
            if (bridge) parts.Add("bridge");
            if (tunnel) parts.Add("tunnel");
            return string.Join(" · ", parts);
        }

        /// <summary>
        /// The last <paramref name="max"/> warnings and errors of the log (RallyLog lines "HH:mm:ss.fff WARN …"), oldest first,
        /// each cut to <paramref name="width"/> characters; "" when there are none.
        /// </summary>
        public static string RecentProblems(int count, Func<int, string> line, int max = 3, int width = 160)
        {
            var found = new List<string>(max);
            for (int i = count - 1; i >= 0 && found.Count < max; i--)
            {
                string l = line(i);
                if (l == null || l.Length < 15 || (l[13] != 'W' && l[13] != 'E')) continue;
                found.Add(l.Length > width ? l.Substring(0, width - 3) + "..." : l);
            }
            found.Reverse();
            return string.Join("\n", found);
        }

        /// <summary>"Chrome 131 · Linux" from a user agent (Edge, Opera, Firefox, Chrome, Safari; "headless" for HeadlessChrome).</summary>
        public static string ShortAgent(string ua)
        {
            if (string.IsNullOrEmpty(ua)) return "-";
            string browser = Major(ua, "Edg/", "Edge") ?? Major(ua, "OPR/", "Opera") ?? Major(ua, "Firefox/", "Firefox")
                ?? Major(ua, "CriOS/", "Chrome") ?? Major(ua, "Chrome/", "Chrome")
                ?? (ua.Contains("Safari/") ? Major(ua, "Version/", "Safari") : null) ?? "browser";
            if (ua.Contains("HeadlessChrome")) browser += " headless";
            string os = ua.Contains("Android") ? "Android" : ua.Contains("iPhone") || ua.Contains("iPad") ? "iOS"
                : ua.Contains("Windows") ? "Windows" : ua.Contains("CrOS") ? "ChromeOS" : ua.Contains("Mac OS X") ? "macOS"
                : ua.Contains("Linux") ? "Linux" : "";
            return os.Length > 0 ? browser + " · " + os : browser;
        }

        static string Major(string ua, string token, string name)
        {
            int i = ua.IndexOf(token, StringComparison.Ordinal);
            if (i < 0) return null;
            i += token.Length;
            int j = i;
            while (j < ua.Length && char.IsDigit(ua[j])) j++;
            return j > i ? name + " " + ua.Substring(i, j - i) : name;
        }

        /// <summary>"l,t,r,b" fractions of the canvas (dom.jslib RallyMiniRect) → the rectangle; false when empty or malformed.</summary>
        public static bool ParseRect(string text, out float left, out float top, out float right, out float bottom)
        {
            left = top = right = bottom = 0f;
            if (string.IsNullOrEmpty(text)) return false;
            var p = text.Split(',');
            return p.Length == 4
                && float.TryParse(p[0], NumberStyles.Float, CultureInfo.InvariantCulture, out left)
                && float.TryParse(p[1], NumberStyles.Float, CultureInfo.InvariantCulture, out top)
                && float.TryParse(p[2], NumberStyles.Float, CultureInfo.InvariantCulture, out right)
                && float.TryParse(p[3], NumberStyles.Float, CultureInfo.InvariantCulture, out bottom)
                && right > left && bottom > top;
        }

        /// <summary>Where the panel stands, in the HUD's pixels from the top and the right edge, and how tall it may grow.</summary>
        public struct Place { public float Top, Right, MaxHeight; }

        /// <summary>
        /// The panel on the right under the pace-note box; with the position map open (its rectangle as fractions of the view)
        /// to the map's left when the panel fits there, else under the map. It never runs into the speedometer row.
        /// </summary>
        public static Place Placement(float width, float height, bool mapOpen, float mapL, float mapT, float mapR, float mapB)
        {
            var p = new Place { Top = PanelTop, Right = Margin };
            if (mapOpen)
            {
                float left = mapL * width, top = mapT * height, bottom = mapB * height;
                bool overlaps = top < height - BottomReserve && mapR * width > width - Margin - PanelWidth;
                if (overlaps)
                {
                    if (left - Margin - PanelWidth >= Margin) p.Right = width - left + Margin;
                    else p.Top = bottom + 8f;
                }
            }
            p.MaxHeight = Math.Max(MinHeight, height - p.Top - BottomReserve);
            return p;
        }
    }
}
