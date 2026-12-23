using Rally.Core;
using Unity.Mathematics;

namespace Rally.Actors
{
    /// <summary>
    /// Where reindeer, bears and wolves live, as simplified polygons in WGS84 (lat, lon degrees). No area data was local
    /// (2026-12-11: nothing in ~/rally-bake/raw or the bundle; NVDB 291 has only eight "Rein" wildlife stretches, 83 km), so
    /// these are hand-drawn from public knowledge, a few to a dozen corners each, accurate to roughly 10–30 km:
    /// <list type="bullet">
    /// <item>Reindeer herding (semi-domestic, reinbeiteområder): Landbruksdirektoratet's map of the reindeer herding areas
    /// (Øst-Finnmark, Vest-Finnmark, Troms, Nordland, Nord-Trøndelag, Sør-Trøndelag/Hedmark incl. Trollheimen and the southern
    /// Sámi districts round Femunden/Engerdal) — about 40 % of mainland Norway, everything north of a line from the Swedish
    /// border south of Femunden over Rendalen, Tolga, Holtålen, Oppdal–Trollheimen to the coast north of Kristiansund.
    /// Coast, islands and towns are not cut out: animals stray where they are distributed, whatever the road.</item>
    /// <item>Finnmark core: Finnmark county (east of the Troms border), where the herds are biggest and most often on the road.</item>
    /// <item>Wild reindeer (villreinområder, Miljødirektoratet/Villreinnemnda): Hardangervidda, Setesdal Ryfylke (Vesthei),
    /// Setesdal Austhei, Nordfjella (zone 2 only: the zone 1 herd was culled in 2017–18 for CWD), Ottadalen, Snøhetta
    /// (Dovrefjell), Rondane, Knutshø and Forollhogna. WildlifeRules thins them below the tree line.</item>
    /// <item>Bears (brunbjørn, the regions with regular bear presence in Rovbase / the management regions): Pasvik and
    /// Sør-Varanger, inner Finnmark (Karasjok, Anárjohka, Tana inland), inner Troms and Nordland along the Swedish border,
    /// Nord-Trøndelag east (Lierne, Røyrvik, Namsskogan), and Hedmark east (Trysil, Engerdal, Åmot, Stor-Elvdal, Rendalen).</item>
    /// <item>Wolves: the wolf zone (ulvesonen, Stortinget 2004/2016) — eastern Østfold and Akershus, and Hedmark along the Swedish
    /// border north to Elverum, Åmot, Trysil and the south of Rendalen/Stor-Elvdal. Wolves wander far outside it, rarely.</item>
    /// </list>
    /// The polygons reach generously over the Swedish, Finnish and Russian borders (no Norwegian roads there); what matters is
    /// their edges inside Norway.
    /// <para>Since 2026-12-11 the bundle carries the official areas (<see cref="Data"/>, bake/bake_wildlife.py: Landbruksdirektoratet's
    /// reindeer herding areas and seasonal pastures, Miljødirektoratet's wild reindeer areas, bear management areas and wolf zone);
    /// the game loads them before a stage is planned. These hand-drawn polygons answer only without them (an older bundle, no
    /// bundle, the editor without a data folder).</para>
    /// </summary>
    public static class WildlifeAreas
    {
        static double2 L(double lat, double lon) => new double2(lat, lon);

        public static readonly double2[] ReindeerHerding =
        {
            L(61.85, 13.5), L(61.88, 11.6), L(62.25, 11.05), L(62.5, 10.6), L(62.6, 9.9), L(62.55, 9.0), L(62.85, 8.4),
            L(63.25, 8.4), L(63.6, 7.5), L(64.5, 5.0), L(72.0, 5.0), L(72.0, 33.0), L(68.5, 33.0),
        };

        public static readonly double2[] FinnmarkCore =
        {
            L(71.5, 21.0), L(70.35, 21.3), L(69.9, 22.3), L(69.35, 21.9), L(69.0, 21.2), L(68.3, 21.2), L(68.3, 33.0), L(71.5, 33.0),
        };

        public static readonly double2[][] WildReindeer =
        {
            new[] { L(60.55, 7.3), L(60.52, 7.95), L(60.3, 8.35), L(59.95, 8.45), L(59.62, 7.95), L(59.62, 7.15), L(59.95, 6.8), L(60.3, 6.85) },   // Hardangervidda
            new[] { L(59.75, 6.6), L(59.75, 7.3), L(59.45, 7.35), L(59.0, 7.25), L(58.9, 6.75), L(59.2, 6.5) },                                     // Setesdal Ryfylke
            new[] { L(59.6, 7.5), L(59.55, 7.95), L(59.1, 8.05), L(58.95, 7.65), L(59.25, 7.45) },                                                  // Setesdal Austhei
            new[] { L(60.85, 7.3), L(60.75, 7.9), L(60.6, 8.0), L(60.6, 7.4) },                                                                       // Nordfjella zone 2
            new[] { L(62.2, 7.6), L(62.25, 8.7), L(61.95, 8.85), L(61.75, 8.4), L(61.8, 7.55) },                                                     // Ottadalen
            new[] { L(62.55, 8.9), L(62.55, 9.6), L(62.3, 9.95), L(62.15, 9.7), L(62.2, 9.0) },                                                      // Snøhetta (Dovrefjell)
            new[] { L(62.15, 9.65), L(62.15, 10.3), L(61.85, 10.4), L(61.65, 10.0), L(61.7, 9.55), L(61.95, 9.45) },                                // Rondane
            new[] { L(62.6, 9.75), L(62.6, 10.5), L(62.35, 10.5), L(62.3, 9.95) },                                                                    // Knutshø
            new[] { L(62.85, 10.35), L(62.85, 10.95), L(62.55, 10.95), L(62.55, 10.35) },                                                            // Forollhogna
        };

        public static readonly double2[][] Bear =
        {
            new[] { L(70.0, 28.5), L(70.0, 31.5), L(68.9, 31.5), L(68.9, 28.5) },                                                                    // Pasvik, Sør-Varanger
            new[] { L(69.95, 24.0), L(69.95, 27.0), L(69.3, 27.5), L(68.9, 25.8), L(68.9, 24.0) },                                                  // inner Finnmark
            new[] { L(69.15, 18.3), L(68.6, 17.8), L(68.0, 16.6), L(67.2, 15.2), L(66.4, 14.0), L(65.5, 13.6), L(65.2, 13.9),
                    L(65.2, 16.0), L(66.5, 17.0), L(68.0, 19.0), L(68.6, 21.0), L(69.15, 21.0) },                                                   // inner Troms and Nordland
            new[] { L(65.2, 12.7), L(65.2, 15.0), L(63.8, 15.0), L(63.8, 12.5) },                                                                    // Nord-Trøndelag east, Lierne
            new[] { L(62.0, 11.3), L(62.0, 12.5), L(61.3, 13.0), L(60.85, 12.7), L(60.95, 11.2), L(61.45, 10.75), L(61.85, 10.95) },                // Hedmark east
        };

        public static readonly double2[] WolfZone =
        {
            L(61.7, 11.0), L(61.7, 11.9), L(61.25, 12.5), L(60.9, 12.8), L(60.0, 12.6), L(59.5, 11.95), L(59.05, 11.8), L(59.05, 11.25),
            L(59.4, 11.05), L(59.8, 11.05), L(60.1, 11.1), L(60.45, 11.05), L(60.8, 11.2), L(61.1, 10.95),
        };

        /// <summary>
        /// Red deer heartland (owner 2026-12-21: "seeing very few red deer"): Western Norway's fjords and coast, where most of the
        /// ~40 000 red deer shot a year are taken — Ryfylke north of Stavanger, Hardanger, Sunnhordland, Sogn og Fjordane, Sunnmøre,
        /// Romsdal, Nordmøre and the Trøndelag coast to Namdalen. Hand-drawn (~20 km) from the well-known range, not from a dataset
        /// (Hjorteviltregisteret's harvest by municipality would refine it); inland edges at the heads of the fjords.
        /// </summary>
        public static readonly double2[] RedDeerWest =
        {
            L(58.85, 5.45), L(59.3, 4.9), L(60.0, 4.6), L(61.0, 4.5), L(62.0, 4.7), L(62.6, 5.6), L(63.2, 7.0), L(63.7, 8.3), L(64.3, 9.8),
            L(64.7, 11.0), L(64.2, 11.6), L(63.5, 10.3), L(63.2, 9.6), L(62.7, 8.6), L(62.3, 7.9), L(61.8, 7.5), L(61.1, 7.7), L(60.6, 7.25),
            L(60.0, 6.9), L(59.5, 6.7), L(59.0, 6.3),
        };

        /// <summary>
        /// Red deer share of the heartland rate by place: 1 in <see cref="RedDeerWest"/>, 0.15 elsewhere in southern Norway below 64° N
        /// (the stock spreading east: Agder, Telemark, Buskerud, Valdres, Trøndelag inland), 0.02 elsewhere in Norway.
        /// </summary>
        public static float RedDeerShare(double lat, double lon)
        {
            if (!InNorway(lat, lon)) return 0f;
            if (Inside(RedDeerWest, lat, lon)) return 1f;
            return lat < 64.0 ? 0.15f : 0.02f;
        }

        /// <summary>
        /// Roe deer share by place: 1 in the south and east lowland (south of 61.5° N, east of 7.5° E: Østlandet, Agder's valleys,
        /// Telemark), 0.6 in Trøndelag and the inner valleys (to 64.5° N), 0.25 on the western coast (red deer country), 0.03 north
        /// of 66.5° N (a few up the Swedish border), 0.3 between.
        /// </summary>
        public static float RoeDeerShare(double lat, double lon)
        {
            if (!InNorway(lat, lon)) return 0f;
            if (lat > 66.5) return 0.03f;
            if (lat < 61.5 && lon > 7.5) return 1f;
            if (Inside(RedDeerWest, lat, lon)) return 0.25f;
            if (lat < 64.5) return 0.6f;
            return 0.3f;
        }

        /// <summary>
        /// The bundle's official areas (<see cref="WildlifeMap"/>), set by the game before a stage is planned; null: the hand-drawn
        /// polygons of this class answer. Every client of a friends room reads the same bundle, so the plans stay the same.
        /// </summary>
        public static WildlifeMap Data;

        /// <summary>"bundle" or "built-in": where the areas come from (for the log).</summary>
        public static string Source => Data != null ? "bundle" : "built-in";

        /// <summary>Share of the bear rate in the bundle's roaming fringe (<c>bearroam</c>: 30 km round the management areas).</summary>
        public const float BearRoamShare = 0.35f;

        /// <summary>Mainland Norway's rough box (wandering wolves: anywhere in it).</summary>
        public static bool InNorway(double lat, double lon) => lat >= 57.9 && lat <= 71.3 && lon >= 4.5 && lon <= 31.5;

        public static bool InReindeerHerding(double lat, double lon) => Data != null ? Data.Contains("herding", lat, lon) : Inside(ReindeerHerding, lat, lon);

        /// <summary>Finnmark: the bundle's Vest- and Øst-Finnmark herding areas (Y, Z), or the hand-drawn county.</summary>
        public static bool InFinnmark(double lat, double lon)
        {
            if (Data == null) return Inside(FinnmarkCore, lat, lon);
            return Data.Contains("herding", lat, lon, out byte tag) && (tag == (byte)'Y' || tag == (byte)'Z');
        }

        public static bool InWildReindeer(double lat, double lon) => Data != null ? Data.Contains("wild", lat, lon) : AnyInside(WildReindeer, lat, lon);

        /// <summary>Bears can be met here: a management area or its roaming fringe (bundle), or a hand-drawn bear region.</summary>
        public static bool InBearRegion(double lat, double lon) => BearShare(lat, lon) > 0f;

        /// <summary>
        /// The share of the full bear rate: 1 in a bear management area (where bears have priority and breed), <see cref="BearRoamShare"/>
        /// within 30 km of one (bears, the young males above all, roam out of them), 0 elsewhere. Without the bundle: 1 in the
        /// hand-drawn regions.
        /// </summary>
        public static float BearShare(double lat, double lon)
        {
            if (Data == null) return AnyInside(Bear, lat, lon) ? 1f : 0f;
            return Data.Contains("bear", lat, lon) ? 1f : Data.Contains("bearroam", lat, lon) ? BearRoamShare : 0f;
        }

        public static bool InWolfZone(double lat, double lon) => Data != null ? Data.Contains("wolf", lat, lon) : Inside(WolfZone, lat, lon);

        /// <summary>True when the bundle has the seasonal pastures of the reindeer herding (then they steer the reindeer by season).</summary>
        public static bool HasPastures => Data != null && Data.Has("winter") && Data.Has("summer");

        /// <summary>
        /// The bundle layer of the reindeer's pasture in a month: winter January–March, spring (calving) April–May, summer June–August,
        /// autumn (rut) September–October, autumn-winter November–December. The data has no dates (the use shifts from year to year
        /// with snow and weather); these months are the game's reading of the five seasons of the reindeer year.
        /// </summary>
        public static string PastureOf(int month) => month switch
        {
            1 or 2 or 3 => "winter", 4 or 5 => "spring", 6 or 7 or 8 => "summer", 9 or 10 => "autumn", _ => "autumnwinter",
        };

        /// <summary>The protected area's status-line name at (lat, lon) ("FOKSTUMYRA NATURRESERVAT"), null outside or without the bundle.</summary>
        public static string ReserveName(double lat, double lon) => Data?.NameAt("protected", lat, lon);

        /// <summary>
        /// The place's name at (lat, lon) for the status line (owner 2026-12-21: "place names of major places (suburbs in cities)"):
        /// the town, city or village ("LILLEHAMMER"), and the city district or suburb ("GRÜNERLØKKA"); null outside one or without the
        /// bundle's places / districts layers (OpenStreetMap place nodes and areas, bake/bake_wildlife.py).
        /// </summary>
        public static string PlaceName(double lat, double lon) => Data?.NameAt("places", lat, lon);
        public static string DistrictName(double lat, double lon) => Data?.NameAt("districts", lat, lon);

        /// <summary>In a town, village or city district of the bundle's layers (false without them).</summary>
        public static bool InTown(double lat, double lon) => Data != null && (Data.Contains("places", lat, lon) || Data.Contains("districts", lat, lon));

        /// <summary>
        /// The protected area at (lat, lon): the bundle's <c>protected</c> layer (Miljødirektoratet's Naturvernområder by class,
        /// bake/bake_wildlife.py); <see cref="ReserveKind.None"/> outside one or without the layer (an older bundle: no boost).
        /// </summary>
        public static ReserveKind Reserve(double lat, double lon)
            => Data != null && Data.Contains("protected", lat, lon, out byte tag) ? NatureReserve.FromTag(tag) : ReserveKind.None;

        /// <summary>True when (lat, lon) lies in the bundle's pasture of that month's season (false without the bundle).</summary>
        public static bool InSeasonPasture(double lat, double lon, int month) => Data != null && Data.Contains(PastureOf(month), lat, lon);

        static bool AnyInside(double2[][] polys, double lat, double lon)
        {
            foreach (var p in polys) if (Inside(p, lat, lon)) return true;
            return false;
        }

        /// <summary>Even-odd point in polygon in (lat, lon); fine at these sizes away from the poles.</summary>
        public static bool Inside(double2[] poly, double lat, double lon)
        {
            bool inside = false;
            for (int i = 0, j = poly.Length - 1; i < poly.Length; j = i++)
            {
                double2 a = poly[i], b = poly[j];
                if ((a.x > lat) != (b.x > lat) && lon < (b.y - a.y) * (lat - a.x) / (b.x - a.x) + a.y) inside = !inside;
            }
            return inside;
        }
    }
}
