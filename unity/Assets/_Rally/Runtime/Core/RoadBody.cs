using Unity.Mathematics;

namespace Rally.Core
{
    /// <summary>Ditches beside rural roads (plan_20261212_embankment; owner 2026-12-12: shallow). <c>&amp;ditch=off|shallow|deep</c> for A/B looks.</summary>
    public enum DitchKind : byte { Off, Shallow, Deep }

    /// <summary>
    /// The road body (vegkropp) a road stands on (plan_20261212_embankment §3.1; owner 2026-12-12: "make sure they are on a mound,
    /// filling in uneven ground and making the top surface smooth"): one cross section the CPU carve (World/CarveJob), the GPU carve
    /// (World/Carve.compute through World/Shaders/RoadBody.hlsl, the same numbers: RoadBodyHlslParityTests) and the car's ground beside
    /// the ribbon (World/TileWorld.HeightAt) evaluate, so they agree.
    /// <para>At <c>x</c> metres past the carve's flat band (the shoulder edge plus <see cref="RoadConstants.CarveApron"/>) the terrain is
    /// the natural ground clamped between two faces hung from the band's height <c>top</c>:</para>
    /// <list type="bullet">
    /// <item>the <b>fill face</b> <see cref="Lower"/> falls at 1:3 for the first <see cref="FillKnee"/> m of height (N101: a slope a car can
    /// leave the road on), then at 1:1.5 (N200: the steepest gravel fill);</item>
    /// <item>the <b>cut face</b> <see cref="Upper"/>: without a ditch the back slope rises at 1:2 (N200 soil cut) from the band's edge; with
    /// one, an inner slope 1:3 down to the ditch bottom <see cref="ShallowDepth"/> (or <see cref="DeepDepth"/>) under the band, flat for
    /// the bottom width, then the back slope; near a tunnel portal the back slope is rock, 5:1.</item>
    /// </list>
    /// Height = min(max(ground, fill), cut): an embankment where the ground is lower, a cut (with its ditch) where it is higher, both from
    /// the one formula, continuous in the offset and in the ground (no fill/cut decision, no width chosen per cell). The fill face is never
    /// above the cut face (the ditch's inner slope is the fill's first slope and no ditch is deeper than the knee), so the clamp is always
    /// defined. Beyond the toe or the top of the cut the natural ground is untouched; within the last metre of the reach
    /// (<see cref="RoadConstants.MaxEarthwork"/>) a face that has not met the ground yet turns into a 5:1 wall (<see cref="WallRun"/>), so the
    /// carve ends without a step.
    /// </summary>
    public static class RoadBody
    {
        // ---- CarveSegment.Flags bits (1 and 2 are the bridge-deck and tunnel layer bits) ----
        /// <summary>The segment is a road on the ground carved with this body (the others — house pads, junction kerbs — keep the old
        /// smoothstep profile, RoadProfile.Height, until phase 2 of the plan).</summary>
        public const uint Body = 4;
        /// <summary>A ditch on the left / right of the segment's direction A → B (left: the side of the normal (−y, x)).</summary>
        public const uint DitchLeft = 8, DitchRight = 16, Ditches = DitchLeft | DitchRight;
        /// <summary>The ditches are the deep kind (<see cref="DeepDepth"/>), else shallow.</summary>
        public const uint Deep = 32;
        /// <summary>A rock cut: the back slope is <see cref="RockRun"/> (near a tunnel portal: the portal's forskjæring).</summary>
        public const uint Rock = 64;
        /// <summary>Not a road: a drawn stream (World/Water rivers). It claims no cell; a road body's face or blend (not its flat band) is kept
        /// down to the natural ground over its width, so no embankment buries a stream drawn on the natural ground.</summary>
        public const uint Stream = 128;
        /// <summary>
        /// Near a tunnel's mouth, where the rock cut ends and the soil's begins (RoadGraph.BodyFlags): beside a rock cut the cuts of all such pieces are joined, the lowest of them, but never lower than the rock piece's own
        /// cut would be in soil (<see cref="Joined"/>). By the nearest piece alone a fin of rock stood between the two cuts, up to 10 m high (Fløyfjelltunnelen, 60.41472, 5.32285; 1 January 2027).
        /// </summary>
        public const uint Mouth = 8192;
        /// <summary>A rock piece's ground <paramref name="h"/> where another piece's cut by the same mouth goes down to <paramref name="cut"/>; <paramref name="soil"/>: the piece's own cut in soil.</summary>
        public static float Joined(float h, float cut, float soil) => math.max(soil, math.min(h, cut));

        // ---- the faces (run: metres across per metre of height) ----
        /// <summary>Fill face: 1:3 for the first <see cref="FillKnee"/> m of height, then 1:1.5.</summary>
        public const float FillRun = 3f, FillKnee = 1.5f, FillRunLow = 1.5f;
        /// <summary>Ditch inner slope 1:3, soil back slope 1:2, rock back slope 5:1, and the wall a face turns into at the end of the reach (5:1).</summary>
        public const float DitchRun = 3f, BackRun = 2f, RockRun = 0.2f, WallRun = 0.2f;
        /// <summary>Shallow ditch (N200 Tab 406.2, closed drainage): 0.5 m under the band, 0.8 m bottom; deep (open drainage): 1.0 m, 0.5 m bottom.</summary>
        public const float ShallowDepth = 0.5f, ShallowBottom = 0.8f, DeepDepth = 1.0f, DeepBottom = 0.5f;

        /// <summary>Ditches on rural roads: off, shallow (the owner's choice, default) or deep. Read when the carve input is made
        /// (Rally.Roads.RoadGraph.CollectCarveSegments) and when the car's ground asks a road (RoadHit.Body); a change needs a re-carve.</summary>
        public static DitchKind Ditch = DitchKind.Shallow;

        /// <summary>The ditch kind of a link's query (<c>ditch=off|shallow|deep</c>), or null.</summary>
        public static DitchKind? DitchFromQuery(string query)
        {
            if (string.IsNullOrEmpty(query)) return null;
            foreach (var part in query.TrimStart('?').Split('&'))
            {
                if (!part.StartsWith("ditch=", System.StringComparison.Ordinal)) continue;
                switch (part.Substring(6).ToLowerInvariant())
                {
                    case "off": case "0": case "none": return DitchKind.Off;
                    case "shallow": case "1": return DitchKind.Shallow;
                    case "deep": case "2": return DitchKind.Deep;
                }
            }
            return null;
        }

        /// <summary>
        /// The flags a road segment is carved with, from what the road is (<paramref name="body"/>: <see cref="Body"/> and the sides that may
        /// have a ditch) and the switch <see cref="Ditch"/>: no ditch bits when it is off, <see cref="Deep"/> added when deep.
        /// </summary>
        public static uint WithSwitch(uint body)
        {
            if ((body & Body) == 0) return body;
            if (Ditch == DitchKind.Off) return body & ~(Ditches | Deep);
            return Ditch == DitchKind.Deep && (body & Ditches) != 0 ? body | Deep : body & ~Deep;
        }

        /// <summary>A ditch on the side of the signed offset <paramref name="u"/> (+ left of A → B).</summary>
        public static bool HasDitch(uint flags, float u) => (flags & (u >= 0f ? DitchLeft : DitchRight)) != 0;

        /// <summary>The fill face <paramref name="x"/> m past the band's edge (x ≥ 0).</summary>
        public static float Lower(float top, float x)
        {
            const float knee = FillKnee * FillRun;
            return x <= knee ? top - x / FillRun : top - FillKnee - (x - knee) / FillRunLow;
        }

        /// <summary>Where the fill face meets ground <paramref name="rise"/> m under the band (rise ≥ 0): its toe, metres past the band.</summary>
        public static float ToeX(float rise) => rise <= FillKnee ? rise * FillRun : FillKnee * FillRun + (rise - FillKnee) * FillRunLow;

        /// <summary>How far a ditch is under the ground it is cut into, <paramref name="s"/> m past its upper edge: the inner slope 1:3 to the
        /// depth, the bottom, the back slope (1:2 soil, 5:1 rock) up to the ground again.</summary>
        public static float DitchDip(float s, uint flags)
        {
            bool deep = (flags & Deep) != 0;
            float depth = deep ? DeepDepth : ShallowDepth, bottom = deep ? DeepBottom : ShallowBottom, inner = depth * DitchRun;
            float run = (flags & Rock) != 0 ? RockRun : BackRun;
            if (s <= 0f) return 0f;
            if (s <= inner) return s / DitchRun;
            if (s <= inner + bottom) return depth;
            return math.max(0f, depth - (s - inner - bottom) / run);
        }

        /// <summary>The cut face <paramref name="x"/> m past the band's edge: the back slope (1:2, rock 5:1) from the band, or on a side with
        /// a ditch the N200 cut: the ditch first (its bottom the ditch depth under the band), then the back slope.</summary>
        public static float Upper(float top, float x, uint flags, float u)
        {
            float run = (flags & Rock) != 0 ? RockRun : BackRun;
            if (!HasDitch(flags, u)) return top + x / run;
            bool deep = (flags & Deep) != 0;
            float depth = deep ? DeepDepth : ShallowDepth, bottom = deep ? DeepBottom : ShallowBottom, inner = depth * DitchRun;
            if (x <= inner) return top - x / DitchRun;
            if (x <= inner + bottom) return top - depth;
            return top - depth + (x - inner - bottom) / run;
        }

        /// <summary>
        /// The carved height <paramref name="x"/> m past the band's edge for a band at <paramref name="top"/> over natural ground
        /// <paramref name="ground"/>; <paramref name="reach"/>: metres past the band the segment carves (the 5:1 end wall meets the ground
        /// there). x ≤ 0: on the band, exactly <paramref name="top"/>.
        /// <para>Ditch (owner 2026-12-14: its depth is measured from the natural ground): where the ground is under the band (a fill, or
        /// the road on its mound over flat land) the fill face runs down to its toe and the ditch is cut there, its bottom the ditch depth
        /// under the ground; where the ground is above the band (a cut) the ditch is the N200 one at the foot of the band, its bottom the
        /// depth under the band. The two meet where the ground is level with the band, so the height stays continuous in the ground.</para>
        /// </summary>
        public static float Height(float top, float ground, float x, uint flags, float u, float reach)
        {
            if (x <= 0f) return top;
            float h;
            float rise = top - ground;
            if (HasDitch(flags, u) && rise > 0f)
            {
                float toe = ToeX(rise);
                h = x <= toe ? Lower(top, x) : ground - DitchDip(x - toe, flags);
            }
            else h = math.min(math.max(ground, Lower(top, x)), Upper(top, x, flags, u));
            float wall = math.max(0f, reach - x) / WallRun;   // past the reach: the ground
            return math.clamp(h, ground - wall, ground + wall);
        }

        /// <summary>
        /// Whether the body changes the ground there: on the band, or wherever its height is not the natural ground (a fill, a cut, a
        /// ditch). A segment claims only such cells in the carve's "nearest wins": where its body is the natural ground a farther road
        /// may still need the cell.
        /// </summary>
        public static bool Claims(float top, float ground, float x, uint flags, float u, float reach)
        {
            // The same answer as Height(...) != ground, without working the height out (the carve asks every segment in reach of a cell).
            if (x <= 0f) return true;
            if (x >= reach) return false;
            float rise = top - ground;
            if (HasDitch(flags, u) && rise > 0f)
            {
                bool deep = (flags & Deep) != 0;
                float depth = deep ? DeepDepth : ShallowDepth, bottom = deep ? DeepBottom : ShallowBottom;
                float run = (flags & Rock) != 0 ? RockRun : BackRun;
                return x < ToeX(rise) + depth * DitchRun + bottom + depth * run;
            }
            return ground < Lower(top, x) || ground > Upper(top, x, flags, u);
        }

        // ---- the mound (plan §3.2, owner 2026-12-12: "roads should stand on a 0.3–0.5 m mound even on flat land") ----

        /// <summary>Mound on main roads (motorway, trunk, primary, secondary and their links), minor roads (tertiary, unclassified), and
        /// tracks / gravel / rural service roads; 0 for town streets.</summary>
        public const float MoundMain = 0.5f, MoundMinor = 0.4f, MoundTrack = 0.3f;

        /// <summary>
        /// How far the fitted road stands above the natural ground it is fitted to (added to the network fit's ground target, so the
        /// ribbon, the carve, the car and everything placed on the road follow): <see cref="MoundMain"/> / <see cref="MoundMinor"/> /
        /// <see cref="MoundTrack"/> by class (unpaved minor roads take the track's), and 0 for town streets — a signed limit of 50 km/h or
        /// less, residential and living streets, pedestrian and other non-road ways, driveways and parking aisles, and paved service roads.
        /// The map data has no kerb, sidewalk or lighting tags (OverpassQuery.RoadTags), so "town" is read from the class and the limit.
        /// Shared nodes are one height in the fit, so a mounded road meeting a town street fades over the fit's wavelength.
        /// </summary>
        public static float Mound(string highway, int maxspeed, string service, string surface)
        {
            if (string.IsNullOrEmpty(highway)) return 0f;
            if (maxspeed > 0 && maxspeed <= 50) return 0f;
            bool unpaved = Unpaved(surface);
            switch (highway)
            {
                case "motorway": case "motorway_link": case "trunk": case "trunk_link": case "primary": case "primary_link":
                case "secondary": case "secondary_link":
                    return MoundMain;
                case "tertiary": case "tertiary_link": case "unclassified":
                    return unpaved ? MoundTrack : MoundMinor;
                case "track": case "road":
                    return MoundTrack;
                case "service":
                    if (service == "driveway" || service == "parking_aisle" || service == "drive-through") return 0f;
                    return unpaved ? MoundTrack : 0f;
                default:
                    return 0f;   // residential, living_street, pedestrian, busway, paths
            }
        }

        /// <summary>A rural road: it has a mound (<see cref="Mound"/> &gt; 0), and so ditches.</summary>
        public static bool Rural(string highway, int maxspeed, string service, string surface) => Mound(highway, maxspeed, service, surface) > 0f;

        /// <summary>An OSM <c>surface</c> value that is not paved.</summary>
        public static bool Unpaved(string surface)
        {
            switch (surface)
            {
                case "unpaved": case "gravel": case "fine_gravel": case "compacted": case "dirt": case "earth": case "ground": case "grass":
                case "sand": case "mud": case "pebblestone": case "rock": case "woodchips": case "grass_paver":
                    return true;
                default:
                    return false;
            }
        }
    }
}
