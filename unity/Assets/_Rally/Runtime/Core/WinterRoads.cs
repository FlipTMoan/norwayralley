using System;
using Unity.Mathematics;

namespace Rally.Core
{
    /// <summary>What the road is like in winter: bare (dry or wet asphalt/gravel, the summer physics), packed snow, or ice.</summary>
    public enum WinterRoad : byte { Bare, PackedSnow, Ice }

    /// <summary>Winter maintenance class (R610 §9.3, <see cref="WinterRoads.ClassFor"/>): DkA bare, DkB bare in the tracks, DkC bare or hard snow by the weather, DkD hard snow/ice.</summary>
    public enum WinterClass : byte { DkA, DkB, DkC, DkD }

    /// <summary>The car's tyres (SETTINGS, share link <c>tyres=</c>): summer, winter friction tyres (piggfrie), studded (piggdekk).</summary>
    public enum Tyres : byte { Summer, Winter, Studded }

    /// <summary>
    /// The winter road state from the scene date and the place (plan_20261209_seasons_daylight_weather §3.1, used for the
    /// grip only; the snow is not drawn yet, that is phase 3). A climate guess, not the real weather: a snow season window
    /// centred on 15 February whose half-length grows with latitude (+3.2 days/°) and height (+9 days/100 m) and shrinks on
    /// the oceanic coast (−35 days, bioclimatic sections O2/O3), capped at 115 days so mountain roads are bare in summer,
    /// then shortened to 80 % for the road (ploughed, gritted and sunned roads go bare before the fields, and the window
    /// alone was too early: NVE's snow model showed ~0 cm at Lillehammer on 1–8 Dec 2026).
    /// Cover ≥ 0.5 makes the road wintry: icy on the oceanic coast (thaw and frost by turns) and at the season's ends,
    /// packed snow in the cold middle of it.
    /// </summary>
    public static class WinterRoads
    {
        /// <summary>Day of year of the season's centre (15 February).</summary>
        public const int CentreDay = 46;
        public const float MaxHalfDays = 115f, RoadShare = 0.8f, EdgeDays = 15f;

        /// <summary>Days from the season's centre, negative before it (autumn and early winter), in −182..182.</summary>
        public static int DaysFromCentre(DateTime date) => ((date.DayOfYear - CentreDay + 182) % 365 + 365) % 365 - 182;

        /// <summary>
        /// The spring melt comes earlier than the window's mirror of the autumn (2026-12-12, owner: lowland snow in southern Norway
        /// gone by early-mid May): from mid-February the half-length is this many days shorter, 14 at 59° N falling to 0 at
        /// ~68° N (the north keeps its long spring). Ground (Core/SnowCover) and road alike; the ground's mountain cap is not shortened.
        /// </summary>
        public static float SpringDays(double lat) => math.max(0f, 14f - 1.5f * (float)(lat - 59.0));

        /// <summary>
        /// The window's half-length grows so much a metre up (days, before <see cref="RoadShare"/>): 9 days a hundred metres in autumn, 5.6 in spring (26 Dec 2026). With the autumn's
        /// number the melt came 7 days later every 100 m: 7 May at 450 m on Toten and 10 June at Fokstumyra (950 m), two to three weeks after the real one, and nobody ploughed in April.
        /// </summary>
        public static float HeightDays(bool spring) => spring ? 0.056f : 0.09f;

        /// <summary>Snow cover of the road 0..1 at a date (Norwegian calendar day), latitude (°), height (m above sea level) and coast flag.</summary>
        public static float SnowCover(DateTime date, double lat, float height, bool coastal)
        {
            int d = DaysFromCentre(date);
            float half = 70f + 3.2f * (float)(lat - 59.0) + HeightDays(d > 0) * math.max(0f, height) - (coastal ? 35f : 0f);
            half = math.min(half, MaxHalfDays) * RoadShare - (d > 0 ? SpringDays(lat) : 0f);
            return 1f - math.smoothstep(half - EdgeDays, half + EdgeDays, math.abs(d));
        }

        /// <summary>The road at that date and place: Bare under half cover; Ice on the coast and where the cover is thin; else PackedSnow.</summary>
        public static WinterRoad At(DateTime date, double lat, float height, bool coastal)
        {
            float cover = SnowCover(date, lat, height, coastal);
            if (cover < 0.5f) return WinterRoad.Bare;
            return coastal || cover < 0.9f ? WinterRoad.Ice : WinterRoad.PackedSnow;
        }

        /// <summary>
        /// The winter maintenance class of a road (Statens vegvesen håndbok R610, 2014, §9.3 "Vinterdriftsklasser": DkA bare road, dry or
        /// wet; DkB bare, hard snow/ice allowed outside the wheel tracks for a while; DkC bare in mild spells, hard snow/ice in cold ones;
        /// DkD/DkE hard snow/ice), chosen by R610 from the road's traffic (ÅDT) and climate. The game has no ÅDT, so it goes by class:
        /// motorways and trunk roads DkA, primary roads DkB (both only south of 65° N and below 700 m; up north and in the mountains
        /// DkC), secondary roads DkC, every smaller road and every gravel road DkD.
        /// </summary>
        public static WinterClass ClassFor(string kind, bool paved, double lat, float height)
        {
            if (!paved) return WinterClass.DkD;
            bool harsh = lat >= 65.0 || height >= 700f;
            switch (kind)
            {
                case "motorway": case "motorway_link": case "trunk": case "trunk_link": return harsh ? WinterClass.DkC : WinterClass.DkA;
                case "primary": case "primary_link": return harsh ? WinterClass.DkC : WinterClass.DkB;
                case "secondary": case "secondary_link": return WinterClass.DkC;
                default: return WinterClass.DkD;
            }
        }

        /// <summary>
        /// The road at that date and place for its maintenance class: DkA and DkB salted bare (wet) whatever lies around them (DkB's snow
        /// outside the wheel tracks does not change the grip in the tracks); DkC as <see cref="At(DateTime, double, float, bool)"/> (ice at the
        /// season's ends and on the coast, packed snow in the cold middle); DkD packed snow whenever snow lies on the road (ice on the
        /// oceanic coast), bare otherwise.
        /// </summary>
        public static WinterRoad At(DateTime date, double lat, float height, bool coastal, WinterClass cls)
        {
            switch (cls)
            {
                case WinterClass.DkA: case WinterClass.DkB: return WinterRoad.Bare;
                case WinterClass.DkC: return At(date, lat, height, coastal);
                default:
                    if (SnowCover(date, lat, height, coastal) < 0.5f) return WinterRoad.Bare;
                    return coastal ? WinterRoad.Ice : WinterRoad.PackedSnow;
            }
        }

        public static string Name(WinterRoad r) => r == WinterRoad.Ice ? "ICE" : r == WinterRoad.PackedSnow ? "PACKED SNOW" : "BARE";

        public static string Name(Tyres t) => t == Tyres.Studded ? "STUDDED" : t == Tyres.Winter ? "WINTER" : "SUMMER";

        /// <summary>The share-link value: summer, winter, studded.</summary>
        public static string ToQuery(Tyres t) => t.ToString().ToLowerInvariant();

        /// <summary>A share-link / stored value (summer, winter, studded; also "piggdekk", "piggfrie"), or null.</summary>
        public static Tyres? ParseTyres(string text)
        {
            switch (text?.Trim().ToLowerInvariant())
            {
                case "summer": return Tyres.Summer;
                case "winter": case "piggfrie": case "friction": return Tyres.Winter;
                case "studded": case "piggdekk": case "studs": return Tyres.Studded;
                default: return null;
            }
        }

        /// <summary>The share link's <c>tyres</c> parameter, or null.</summary>
        public static Tyres? FromQuery(string query)
        {
            if (string.IsNullOrEmpty(query)) return null;
            foreach (var part in query.TrimStart('?').Split('&'))
                if (part.StartsWith("tyres=", StringComparison.Ordinal)) return ParseTyres(Uri.UnescapeDataString(part.Substring(6)));
            return null;
        }

        /// <summary>The query with its <c>tyres</c> parameter set (removed for summer tyres, the default).</summary>
        public static string ApplyTyres(string query, Tyres t)
        {
            query ??= "";
            var parts = new System.Collections.Generic.List<string>();
            foreach (var part in query.TrimStart('?').Split('&'))
                if (part.Length > 0 && !part.StartsWith("tyres=", StringComparison.Ordinal)) parts.Add(part);
            if (t != Tyres.Summer) parts.Add("tyres=" + ToQuery(t));
            return parts.Count == 0 ? "" : "?" + string.Join("&", parts);
        }

        /// <summary>
        /// Norway's stud season (Statens vegvesen, read 2026-12-09): 1 November to the first Sunday after Easter Monday (inclusive);
        /// in Nordland, Troms and Finnmark 16 October to 30 April. Outside it studs are still allowed when the road needs them.
        /// The three counties are taken as north of 65.0° N (Nordland starts at ~65.1° on the coast): the game has no county map.
        /// </summary>
        public static bool StudSeason(DateTime date, double lat)
        {
            var d = date.Date;
            if (lat >= 65.0)
                return d >= new DateTime(d.Year, 10, 16) || d <= new DateTime(d.Year, 4, 30);
            return d >= new DateTime(d.Year, 11, 1) || d <= Easter(d.Year).AddDays(1 + 6);
        }

        /// <summary>Easter Sunday (Gregorian, the anonymous algorithm).</summary>
        public static DateTime Easter(int y)
        {
            int a = y % 19, b = y / 100, c = y % 100, d = b / 4, e = b % 4, f = (b + 8) / 25, g = (b - f + 1) / 3;
            int h = (19 * a + b - d - g + 15) % 30, i = c / 4, k = c % 4, l = (32 + 2 * e + 2 * i - h - k) % 7, m = (a + 11 * h + 22 * l) / 451;
            int month = (h + l - 7 * m + 114) / 31, day = (h + l - 7 * m + 114) % 31 + 1;
            return new DateTime(y, month, day);
        }

        /// <summary>The info note on studs for that day and place (never a block): "", or that they are outside their season.</summary>
        public static string StudNote(Tyres t, DateTime date, double lat)
            => t == Tyres.Studded && !StudSeason(date, lat)
                ? (lat >= 65.0 ? "STUDS OUT OF SEASON (16 OCT - 30 APR UP NORTH) - ONLY WHEN THE ROAD NEEDS THEM" : "STUDS OUT OF SEASON (1 NOV - SUNDAY AFTER EASTER MONDAY) - ONLY WHEN THE ROAD NEEDS THEM")
                : "";
    }
}
