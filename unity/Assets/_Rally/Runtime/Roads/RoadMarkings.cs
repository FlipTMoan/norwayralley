using Unity.Mathematics;

namespace Rally.Roads
{
    /// <summary>The centre line of a two-lane road (Statens vegvesen N302 Vegoppmerking 2015, Table 3.1 and §5.3), as line / gap in metres.</summary>
    public enum CentreLine : byte
    {
        /// <summary>No centre line: a one-way carriageway, a roundabout ring, a road under 6 m paved (our one-lane roads).</summary>
        None = 0,
        /// <summary>Varsellinje at ≤ 50 km/h ("T"): 3 m line, 1 m gap.</summary>
        Urban = 1,
        /// <summary>Varsellinje at 60 km/h, and at ≥ 70 km/h where the sight ahead is under L_ko (curves, crests): 9 m line, 3 m gap.</summary>
        Warning = 2,
        /// <summary>Kjørefeltlinje at ≥ 70 km/h with sight ≥ L_ko: 3 m line, 9 m gap.</summary>
        Lane = 3,
    }

    /// <summary>What a side arm of a give-way junction gets painted across its end (N302 §7.1, §7.3: vikelinje 1022, stopplinje 1020).</summary>
    public enum JunctionControl : byte
    {
        /// <summary>The rules decide (<see cref="RoadMarkings.Control"/>).</summary>
        Auto = 0,
        None = 1,
        GiveWay = 2,
        Stop = 3,
        /// <summary>Traffic signals: no give-way or stop line (the stop line at signals belongs to the signal layer).</summary>
        Signal = 4,
    }

    /// <summary>
    /// Road markings and corner radii from the Norwegian norms (tasks/norms_20261123_vegvesen_roads.md: N302 2015, V121 2014, N100 2019),
    /// applied to the game's drawn roads, which are wider than the norm (10.5 m two-lane; the owner keeps that width for playability):
    /// only what is seen changes, never the driven width.
    /// </summary>
    public static class RoadMarkings
    {
        /// <summary>Line width 0.10 m; 0.15 m at ≥ 60 km/h with lanes ≥ 3.25 m and ≥ 7.5 m paved (N302 §3.1, <see cref="Wide"/>). The edge
        /// line's inset by the paved width: RoadConstants.EdgeInset.</summary>
        public const float NarrowLine = 0.10f, WideLine = 0.15f;
        /// <summary>Give-way line (vikelinje): white triangles 0.50 m at the base, 0.50 m apart, 0.60 m long, tips toward the driver, the base
        /// <see cref="LineBefore"/> m before the priority road's edge line and parallel to it (N302 Table 3.2, §7.3).</summary>
        public const float TriangleBase = 0.5f, TriangleGap = 0.5f, TriangleLength = 0.6f, LineBefore = 1.0f;
        /// <summary>Stop line 0.50 m wide, as far before the edge line (N302 §3.3).</summary>
        public const float StopWidth = 0.5f;
        /// <summary>The side road's centre line ends this far before the give-way or stop line (N302: "at" the line; a gap reads better).</summary>
        public const float CentreGap = 0.6f;
        /// <summary>The priority road's edge line across a give-way mouth: 2 m line, 2 m gap (N302 §7.1 rule 2).</summary>
        public const float MouthDash = 2f;

        /// <summary>Default limit when neither OSM nor NVDB gives one (Norway: 80 outside towns; the classes that carry markings).</summary>
        public static int DefaultKmh(string kind)
        {
            switch (kind)
            {
                case "motorway": return 100;
                case "trunk": case "primary": case "secondary": return 80;
                case "tertiary": return 60;
                case "motorway_link": case "trunk_link": case "primary_link": case "secondary_link": case "tertiary_link": return 60;
                case "living_street": return 30;
                default: return 50;
            }
        }

        /// <summary>The sight a kjørefeltlinje (3/9) needs, L_ko (N302 §5.3): 230 / 280 / 330 m at 70 / 80 / ≥ 90 km/h.</summary>
        public static float Lko(int kmh) => kmh >= 90 ? 330f : kmh >= 80 ? 280f : 230f;

        /// <summary>Within this of the road on either side the line of sight is open (a forest edge 2–3 m past the shoulder; norms §A6).</summary>
        public const float SightBand = 5f;
        /// <summary>A kjørefeltlinje stretch shorter than this between warning lines is dropped (N302 §5.3).</summary>
        public const float MinLaneLine = 50f;

        /// <summary>The centre line of a two-lane paved road at this limit (N302 Table 5.2): 3/1 at ≤ 50, 9/3 at 60, at ≥ 70 3/9 where the sight
        /// is long enough and 9/3 where it is short (<paramref name="shortSight"/>); none on one-way roads and roundabout rings.</summary>
        public static CentreLine Centre(int kmh, bool shortSight, bool oneway)
        {
            if (oneway) return CentreLine.None;
            if (kmh <= 50) return CentreLine.Urban;
            if (kmh < 70) return CentreLine.Warning;
            return shortSight ? CentreLine.Warning : CentreLine.Lane;
        }

        /// <summary>The 0.15 m lines (N302 §3.1): from 60 km/h on roads paved 7.5 m or wider (carriageway half width ≥ 3.75 m).</summary>
        public static bool Wide(int kmh, float half) => kmh >= 60 && half >= WideMinHalf - 0.001f;
        public const float WideMinHalf = 3.75f;

        /// <summary>The per-vertex marking code of a ribbon station (Rally/Road decodes it from UV1.x = half width + 16 × code): bits 0–1 the
        /// <see cref="CentreLine"/>, bit 2 the 0.15 m lines.</summary>
        public static int RibbonCode(CentreLine c, bool wide) => (int)c | (wide ? 4 : 0);

        /// <summary>Marking-code bit (ribbons and junction polygons): a plain surface — no lines, no wheel tracks, oil line or patches (a
        /// pedestrian street, a car park; tasks/road_types_20261211.md). Above every other bit, so Rally/Road takes the code modulo 16 first.</summary>
        public const int PlainBit = 16;
        /// <summary>Marking-code bit: setts / paving stones (Rally/Road draws a paver pattern instead of asphalt).</summary>
        public const int SettsBit = 32;
        static readonly System.Collections.Generic.HashSet<string> SettSurfaces = new System.Collections.Generic.HashSet<string> { "sett", "paving_stones", "cobblestone", "unhewn_cobblestone", "bricks", "cobblestone:flattened" };

        /// <summary>Marking-code bit: no centre or edge lines, the asphalt as it is (wheel tracks, patches); a give-way or stop line from the signs stays.
        /// Residential streets, living streets and service roads (tasks/plan_20261212_roadlook.md: N302 leaves municipal streets to their
        /// owner, and Norway's OSM has 4 856 residential ways tagged <c>lane_markings=no</c> against 22 <c>yes</c>).</summary>
        public const int UnmarkedBit = 64;

        /// <summary>Marking-code bits for the winter maintenance class (Core/WinterRoads.ClassFor, R610 §9.3) Rally/Road draws in winter: 128 alone a
        /// DkA road (motorway, trunk: salted bare), 256 alone DkB (primary: bare wheel tracks), both DkC (secondary: by the weather); none DkD
        /// (every smaller and every gravel road: packed snow). Up north and in the mountains the shader takes DkA and DkB as DkC, as ClassFor does.</summary>
        public const int WinterBitA = 128, WinterBitB = 256;

        /// <summary>Marking-code bit: a paved town street (<see cref="IsTownStreet"/>, owner 2026-12-17): a kerb at the carriageway edge
        /// (KerbMesh) and pavement instead of a gravel shoulder beyond it (Rally/Road).</summary>
        public const int KerbBit = 512;

        /// <summary>Marking-code bit, set per station: on a bridge deck (<see cref="RoadSample.Bridge"/>). The surface is asphalt from railing to railing: no
        /// gravel shoulder and no ragged edge that shows the slab (Rally/Road; owner 2026-12-26, Ring 3 over Gjerdrums vei).</summary>
        public const int DeckBit = 1024;

        /// <summary>
        /// A town street (owner 2026-12-17): residential, service, living street or unclassified; a limit (<c>maxspeed</c>) of 50 km/h or less;
        /// or a <c>sidewalk</c> tag other than no / none (not in the data bundle yet: tasks/plan_20261214_sidewalks.md Phase 4). It has kerbs,
        /// not a rural shoulder.
        /// </summary>
        public static bool IsTownStreet(System.Collections.Generic.Dictionary<string, string> tags)
        {
            if (tags == null || !tags.TryGetValue("highway", out var k)) return false;
            if (k == "residential" || k == "service" || k == "living_street" || k == "unclassified") return true;
            if (IsPlain(k) || k == "track" || k == "busway" || k == "raceway") return false;
            if (tags.TryGetValue("maxspeed", out var ms) && int.TryParse(ms, out var v) && v > 0 && v <= 50) return true;
            foreach (var key in new[] { "sidewalk", "sidewalk:both", "sidewalk:left", "sidewalk:right" })
                if (tags.TryGetValue(key, out var sw) && !string.IsNullOrEmpty(sw) && sw != "no" && sw != "none") return true;
            return false;
        }

        /// <summary>The winter bits of a paved way's class (none on gravel: DkD).</summary>
        public static int WinterBits(string kind, bool paved)
        {
            if (!paved) return 0;
            switch (kind)
            {
                case "motorway": case "motorway_link": case "trunk": case "trunk_link": return WinterBitA;
                case "primary": case "primary_link": return WinterBitB;
                case "secondary": case "secondary_link": return WinterBitA | WinterBitB;
                default: return 0;
            }
        }

        /// <summary>A street class that is not painted whatever its width (<see cref="UnmarkedBit"/>).</summary>
        public static bool IsUnmarked(string kind) => kind == "residential" || kind == "living_street" || kind == "service";

        /// <summary>A pedestrian street is drawn plain (no lines, no wheel tracks).</summary>
        public static bool IsPlain(string kind) => kind == "pedestrian";

        /// <summary>The style bits of a way's surface (<see cref="PlainBit"/>, <see cref="UnmarkedBit"/>, <see cref="SettsBit"/> where it is paved with setts or stones,
        /// <see cref="KerbBit"/> on a paved town street).</summary>
        public static int StyleOf(System.Collections.Generic.Dictionary<string, string> tags, bool paved)
        {
            if (tags == null) return 0;
            int s = tags.TryGetValue("highway", out var k) && IsPlain(k) ? PlainBit : IsUnmarked(k) ? UnmarkedBit : 0;
            s |= WinterBits(k, paved);
            if (paved && tags.TryGetValue("surface", out var surf) && surf != null && SettSurfaces.Contains(surf)) s |= SettsBit;
            if (paved && (s & PlainBit) == 0 && IsTownStreet(tags)) s |= KerbBit;
            return s;
        }

        /// <summary>Junction polygon code (UV1.x = half width + 16 × code, UV1.y &lt; 0): bits 0–1 the line across the side arm (0 none, 1
        /// give-way, 2 stop), bit 2 the 0.15 m lines, bit 3 the line spans the whole carriageway (a one-way entry: no centre line).</summary>
        public static int JunctionCode(JunctionControl c, bool wide, bool fullWidth)
            => (c == JunctionControl.GiveWay ? 1 : c == JunctionControl.Stop ? 2 : 0) | (wide ? 4 : 0) | (fullWidth ? 8 : 0);

        /// <summary>A side road of this kind is a private access (avkjørsel): the priority road's edge line runs on unbroken past it
        /// (N302 §7.1 rule 5), its corner radius is the driveway's 4 m, and no give-way line is painted.</summary>
        public static bool IsAccess(string kind) => kind == "service" || kind == "track";

        /// <summary>
        /// The control of a side arm at a give-way junction when nothing says otherwise: a give-way line on a paved two-lane side road (the
        /// ones that carry markings), and on every paved public entry of a roundabout (N302 §7.4); none on accesses, gravel and one-lane
        /// side roads (optional in N302, left out).
        /// </summary>
        public static JunctionControl Control(string sideKind, bool sidePaved, bool sideTwoLane, bool mainRing)
        {
            if (!sidePaved || IsAccess(sideKind) || IsPlain(sideKind)) return JunctionControl.None;   // a pedestrian street: no give-way line
            return sideTwoLane || mainRing ? JunctionControl.GiveWay : JunctionControl.None;
        }

        /// <summary>
        /// The kerb radius of a corner (V121 §1.3, §3.4, §3.11, §3.13; N100 §D.1.4.1), by the side road and the setting: an access 4 m;
        /// in town (≤ 50 km/h) a residential or local street 5 m (4–6), a collector, bus or main road 9 m; in the country a residential road
        /// 9 m, every other junction the 2R-R-3R compound curve with R = 12 m as the single arc that comes as close to the corner
        /// (<see cref="CompoundEquivalent"/>). The fillets are carved (<see cref="RoadGraph.SetJunctionSurfaces"/>), so the norm's radius is drawn as it is, unless it does not fit.
        /// </summary>
        public static float KerbRadius(string sideKind, byte sideClass, byte mainClass, int kmh)
        {
            if (IsAccess(sideKind)) return 4f;
            if (kmh <= 50) return sideClass <= 3 || mainClass <= 1 ? 9f : 5f;
            if (sideKind == "residential" || sideKind == "living_street") return 9f;
            return CompoundEquivalent;
        }

        /// <summary>The single-arc radius whose arc comes as close to a 90° corner as V121's 2R-R-3R curve with R = 12 m (arcs 24 m over 17.5°,
        /// 12 m over 50°, 36 m over 22.5°: 6.7 m from the corner; computed).</summary>
        public const float CompoundEquivalent = 16f;

        /// <summary>A roundabout entry's kerb radius (N100/V121 give no number, "check with swept paths"; common practice 10–20 m on big rings):
        /// 8 m fits the small rings of Norwegian towns (outer Ø 30–40 m) without the fillet running round the ring.</summary>
        public const float RingEntryRadius = 12f;
    }
}
