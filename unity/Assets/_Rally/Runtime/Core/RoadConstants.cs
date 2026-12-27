using Unity.Mathematics;

namespace Rally.Core
{
    /// <summary>
    /// The road cross-section every layer must agree on to the centimetre: the World carves the
    /// terrace into the height grid and draws the ribbon, Track answers "how far from the road am I",
    /// and the car rides on the result. One copy of the numbers (ports of legacy-js/src/corridor.js and
    /// the ribbon constants at the top of legacy-js/src/stage.js), so the tyres sit on the drawn road.
    /// </summary>
    public static class RoadConstants
    {
        /// <summary>
        /// The flat gravel shoulder beyond the carriageway (corridor.js:24 SHOULDER was 1.5 m on every road); the ribbon covers it too
        /// (corridor.js:25 RIBBON_SHOULDER). Since the roads are drawn as wide as they are (2026-11-25, NVDB Vegbredde) it scales with
        /// the carriageway: 0.75 m on a 3 m track or lane, 1 m on a 6 m road, 1.5 m from 10 m up. Rally/Road computes the same
        /// (RALLY_SHOULDER), so keep the two in step.
        /// </summary>
        public static float ShoulderOf(float half) => math.clamp(0.25f + 0.25f * half, 0.75f, 1.5f);
        /// <summary>
        /// A town street's kerb (owner 2026-12-17: town and city roads get kerbs, not a gravel shoulder; Rally.Roads.KerbMesh): a stone this wide
        /// at the carriageway edge, its top this high over the road (N100 §D.4: 10 cm at ≤ 40 km/h, 12 cm at 50). Drawn only: the car's ground
        /// stays flush across it (no jolt). The shoulder band beyond it is drawn as pavement (Rally/Road, RoadMarkings.KerbBit); the band is
        /// not narrowed, so the carve and the car's ground are the same as on any road.
        /// </summary>
        public const float KerbWidth = 0.15f, KerbRise = 0.12f;
        /// <summary>A town street's band that nothing may stand on (houses: World/Buildings.OnRoadBand; the solids survey): the carriageway and
        /// the kerb, not the pavement beyond.</summary>
        public static float StreetHalf(float half) => half + KerbWidth;
        /// <summary>Metres beyond the cut-through edge to meet the untouched ground (corridor.js:26 FEATHER).</summary>
        public const float Feather = 1.5f;
        /// <summary>Coarse heights sit this far under the fine terrace (corridor.js:27 CARVE_MARGIN).</summary>
        public const float CarveMargin = 0.3f;
        /// <summary>The carriageway sits a hair above the carved ground (corridor.js:28 ROAD_LIFT).</summary>
        public const float RoadLift = 0.12f;
        /// <summary>How far the gravel ribbon floats above the carved ground; the car rides on the ribbon (stage.js:9).</summary>
        public const float RoadRibbonLift = 0.16f;
        /// <summary>The ribbon's crown on the carriageway (stage.js:10 ROAD_CROWN).</summary>
        public const float RoadCrown = 0.06f;

        /// <summary>
        /// Carriageway half widths (2026-11-25): every road way is drawn as wide as it is paved (NVDB Vegbredde, else the OSM
        /// <c>width</c> tag, else the Statens vegvesen norm for its class and lanes: Rally.Roads.RoadWidths). The carriageway
        /// (u 0..1 of the ribbon) is the paved width; it is clamped to <see cref="MinHalf"/>..<see cref="MaxHalf"/>. It replaces the
        /// two fixed classes of corridor.js:32 LANES (10.5 m two-lane, 4.5 m one-lane).
        /// </summary>
        public const float MinHalf = 1.25f, MaxHalf = 12f;
        /// <summary>
        /// From this half width (paved width 6 m) a road is two-lane (N302 §5.3): a centre line and solid edge lines, wheel tracks
        /// either side of the centre, give-way lines over the approach lane only. Narrower roads are one-lane (Rally/Road: halfW ≥ 3).
        /// </summary>
        public const float TwoLaneMin = 3f;
        /// <summary>Two-lane by width (<see cref="TwoLaneMin"/>).</summary>
        public static bool IsTwoLane(float half) => half >= TwoLaneMin - 0.001f;
        /// <summary>
        /// Two carriageways whose half widths differ by at most this, both one-lane or both two-lane (<see cref="IsTwoLane"/>), are one
        /// road's two sides: a through pair at a junction, two runs mitred end to end (a joint), two ways of one road for the plan line.
        /// NVDB's widths step along a road; the ribbon then steps at the joint. (With the two fixed classes this was "the same width".)
        /// </summary>
        public const float SameRoadStep = 1f;
        public static bool SameRoad(float halfA, float halfB) => math.abs(halfA - halfB) <= SameRoadStep + 0.001f && IsTwoLane(halfA) == IsTwoLane(halfB);
        /// <summary>
        /// The cut-through half width for a carriageway half width: the flat band (carriageway and shoulder), then a terrace of up to
        /// 2.25 m growing with the width (none at 4.5 m and under: a lane's cut-through is its flat band, as corridor.js LANES.one;
        /// 2.25 m from 10.5 m, as LANES.two).
        /// </summary>
        public static float CutOf(float half) => FlatHalf(half) + math.clamp(0.75f * (half - 2.25f), 0f, 2.25f);
        /// <summary>
        /// Edge line centre inside the carriageway (asphalt) edge, by the paved width as N302 Table 5.3 lays out existing roads:
        /// 0.3 m at 6–6.5 m paved, 0.5 at 7, 0.75 from 8 m (the table goes to 1 m; a junction polygon's inner ring lies 1 m inside its
        /// kerb with UV0.x = 1 all over its inside, so a line at 1 m painted the whole inside). Rally/Road computes the same (EdgeInsetOf).
        /// </summary>
        public static float EdgeInset(float half) => math.clamp(0.5f * half - 1.25f, 0.3f, 0.75f);

        /// <summary>
        /// Flat carved ground beyond the ribbon's shoulder, at the carriageway height: the terrain mesh near the camera
        /// has 2 m triangles (Clipmap level 0), and one that straddled the ribbon edge with a vertex up the cut slope
        /// rose through the shoulder. With every vertex within this apron at road height the drawn terrain stays under
        /// the ribbon. Used by the carve (RoadGraph.CollectCarveSegments) and the car's off-ribbon ground (TileWorld.HeightAt).
        /// </summary>
        public const float CarveApron = 2f;

        /// <summary>
        /// The ribbon edge sits RoadRibbonLift above the carriageway's carve; the carve's flat band is raised by
        /// <see cref="CarveLift"/> so the terrain meets the ribbon edge just <see cref="EdgeTuck"/> under it (it used to
        /// stay 16 cm under, which with the vertical skirt read as a road floating on a dark line). The tuck keeps the
        /// terrain from poking through the shoulder; Rally/Road draws with a depth offset so far away they do not fight.
        /// </summary>
        public const float EdgeTuck = 0.04f;
        public const float CarveLift = RoadRibbonLift - EdgeTuck;

        /// <summary>
        /// Earthworks beyond the flat band: an embankment (road above the natural ground) runs out <see cref="FillRun"/>
        /// metres per metre of height, a cutting <see cref="CutRun"/>, at most <see cref="MaxEarthwork"/> m wide; never
        /// narrower than the road class's shoulder blend. A 3 m fill used to drop over 1.5–2.25 m (a near-vertical wall).
        /// </summary>
        public const float FillRun = 2f, CutRun = 1.25f, MaxEarthwork = 10f;

        /// <summary>
        /// Bridge decks (legacy-js/src/bridges.js): the slab reaches <see cref="BridgeRailOut"/> beyond the ribbon's shoulder
        /// edge (the JS uses 0.35 m; wider here so the ribbon's skirts end inside the slab), <see cref="DeckThickness"/> deep,
        /// its top where the terrain meets the ribbon edge on a road. A car more than <see cref="DeckCatch"/> under the deck top
        /// is under the bridge, not on it.
        /// </summary>
        public const float BridgeRailOut = 0.6f, DeckThickness = 0.9f, DeckCatch = 1.0f;
        /// <summary>Half width of a bridge deck (carriageway + shoulder + rail) for a carriageway half width.</summary>
        public static float DeckHalf(float half) => half + ShoulderOf(half) + BridgeRailOut;
        /// <summary>Deck top for a graded road height (no lift): the carved road's terrace height, EdgeTuck under the ribbon edge.</summary>
        public static float DeckTop(float roadY) => roadY + RoadLift + CarveLift;

        /// <summary>
        /// A road on another level (a bridge deck, a tunnel) more than this above or below a road on the ground passes over or
        /// under it: they do not meet (no junction easing) and neither takes the other's ground in the carve or for the car.
        /// </summary>
        public const float PassOver = 2.5f;
        /// <summary>
        /// Headroom (fri høyde) under a bridge over a road: N100 asks 4.9 m from the carriageway to the underside of the structure
        /// on public roads (verify against the current edition). A tagged bridge crossing a road without a shared node keeps it
        /// (<see cref="Rally.Roads.Bridges.UnderPasses"/>): its deck top at least this + <see cref="DeckThickness"/> over the road.
        /// </summary>
        public const float OverpassClearance = 4.9f;
        /// <summary>
        /// Road tunnels (<c>tunnel=yes</c>): the tube's inside reaches <see cref="TunnelSideRoom"/> beyond the shoulder, the
        /// wall stands <see cref="TunnelWall"/> m up from the road and the roof arches <see cref="TunnelArch"/> × the half width
        /// above that; the walls are <see cref="TunnelWallThick"/> thick. A 7 m road: 10 m wide inside, crown 6.5 m.
        /// </summary>
        public const float TunnelSideRoom = 0.5f, TunnelWall = 4.2f, TunnelArch = 0.45f, TunnelWallThick = 0.6f;
        /// <summary>Daylight reaches this far into a road tunnel from its nearest portal (m, along the tube); beyond, only its lamps light it.</summary>
        public const float TunnelDaylightReach = 40f;
        /// <summary>
        /// How much of the sun and the sky reaches a point <paramref name="depth"/> m along a tube from its nearest portal: 1 at a
        /// portal and outside (a negative or NaN depth: not in a tube), falling linearly to 0 at <see cref="TunnelDaylightReach"/>.
        /// </summary>
        public static float TunnelDaylight(float depth) => float.IsNaN(depth) ? 1f : 1f - math.saturate(depth / TunnelDaylightReach);
        /// <summary>Half width of a tunnel's inside (to the wall face): the registered one (<see cref="TubeShape"/>), else from the carriageway half width.</summary>
        public static float TunnelHalf(float half, TubeShape tube = default) => tube.Half > 0f ? tube.Half : FlatHalf(half) + TunnelSideRoom;
        /// <summary>Height of the tunnel roof's crown (a box's flat roof) above the graded road (no lift).</summary>
        public static float TunnelCrown(float half, TubeShape tube = default) => tube.Box ? tube.Roof : TunnelWall + TunnelArch * TunnelHalf(half, tube);
        /// <summary>How thick the roof is drawn over its inside: a box's slab lies under the road it carries (Tunnels.UnderpassRoof 0.6 m over the inside).</summary>
        public static float TunnelRoofThick(TubeShape tube) => tube.Box ? 0.4f : TunnelWallThick;
        /// <summary>
        /// A road's drivable half width: carriageway and shoulder, up to the wall where a registered tube (<paramref name="tube"/>) is narrower.
        /// </summary>
        public static float FlatHalf(float half, TubeShape tube) => tube.Half > 0f ? math.min(FlatHalf(half), tube.Half) : FlatHalf(half);
        /// <summary>
        /// The wall that stands between two tubes side by side: its face from the centre line of a road <paramref name="half"/> wide whose carriageway edge is <paramref name="gap"/> m from
        /// the other's (Rally.Roads.TubeWalls); NaN nearer than <see cref="TubeNose"/>, where the two are one room.
        /// </summary>
        public static float WallBetween(float half, float gap) => gap < TubeNose ? float.NaN : half + gap / 2 - math.min(TubeHalfWall, gap / 2 - TubeWallClear);
        /// <summary>That wall begins where the carriageways are this far apart, its face stands this far from the middle between them, and at least this far from either.</summary>
        public const float TubeNose = 0.9f, TubeHalfWall = 0.2f, TubeWallClear = 0.3f;
        /// <summary>The band a tunnel's fittings (signs, cameras) are set back from: <see cref="TunnelSideRoom"/> inside the wall, so they hang on the wall as wide as the tube is.</summary>
        public static float FittingBand(float half, TubeShape tube) => TunnelHalf(half, tube) - TunnelSideRoom;
        /// <summary>
        /// The roof's inside height above the graded road at <paramref name="d"/> m from the centre line: the wall up to
        /// <see cref="TunnelWall"/>, then an elliptic arch to the crown; a box's flat roof.
        /// </summary>
        public static float TunnelRoofAt(float d, float half, TubeShape tube = default)
        {
            if (tube.Box) return tube.Roof;
            float w = TunnelHalf(half, tube), t = math.saturate(math.abs(d) / w);
            return TunnelWall + TunnelArch * w * math.sqrt(math.max(0f, 1f - t * t));
        }
        /// <summary>Half width of the flat part: carriageway plus shoulder (corridor.js:38 flatHalf).</summary>
        public static float FlatHalf(float half) => half + ShoulderOf(half);

        /// <summary>How far from the centre line the profile can differ from the ground (corridor.js:43 corridorReach).</summary>
        public static float CorridorReach(float half, float cut) => math.max(cut, FlatHalf(half)) + Feather;

        static float Smoothstep(float t) => t * t * (3f - 2f * t); // geo.js:133

        /// <summary>
        /// Height of the terrace at lateral distance <paramref name="d"/> from the centre line
        /// (corridor.js:53 profileHeight). <paramref name="roadY"/> is the carriageway height,
        /// <paramref name="ground"/> the natural ground at the point and <paramref name="edge"/> the
        /// (along-road smoothed) natural ground at the cut-through edge on this side; pass
        /// <paramref name="hasEdge"/> = false to blend to the ground instead.
        /// </summary>
        public static float ProfileHeight(float roadY, float ground, float d, float half, float cut, float edge, bool hasEdge)
        {
            float flat = FlatHalf(half);
            if (d <= flat) return roadY;
            float cutHalf = math.max(cut, flat);
            float rim = hasEdge ? edge : ground;
            if (d < cutHalf) return math.lerp(roadY, rim, Smoothstep((d - flat) / math.max(1e-6f, cutHalf - flat)));
            if (d < cutHalf + Feather) return math.lerp(rim, ground, (d - cutHalf) / Feather);
            return ground;
        }

        // ---- Banked bends (owner 2026-12-09: "add banking, so that roads are smooth, sloping turns allowing higher speed") ----

        /// <summary>Superelevation cap (rise per metre across): rural roads (over 50 km/h) and town streets (N100 style).</summary>
        public const float BankMaxRural = 0.08f, BankMaxTown = 0.06f;
        /// <summary>Share of the lateral demand V² / (127 R) the superelevation takes; side friction takes the rest (e + f = V² / 127 R).</summary>
        public const float BankShare = 0.6f;
        /// <summary>Below this a bend is left flat (very wide bends: the cross section would tilt by a few millimetres).</summary>
        public const float BankMin = 0.01f;
        /// <summary>Run-off: the cross slope changes by at most this per metre along the road (0 → 8 % over 32 m), so it never steps.</summary>
        public const float BankRate = 0.0025f;
        /// <summary>A banked road is flat this far (metres along it) either side of a public junction node, then runs off.</summary>
        public const float BankJunctionFlat = 30f;
        /// <summary>The same where only a track or a service road meets it (a driveway's mouth): a short flat, so the bend keeps its bank.</summary>
        public const float BankAccessFlat = 12f;

        /// <summary>
        /// The superelevation (≥ 0) for a bend of <paramref name="radius"/> metres on a road with design speed <paramref name="kmh"/>:
        /// <see cref="BankShare"/> of V² / (127 R), at most <see cref="BankMaxTown"/> at 50 km/h and under, else <see cref="BankMaxRural"/>,
        /// 0 under <see cref="BankMin"/>.
        /// </summary>
        public static float Superelevation(float radius, int kmh)
        {
            if (!(radius > 0f) || kmh <= 0) return 0f;
            float e = BankShare * kmh * kmh / (127f * radius);
            if (e < BankMin) return 0f;
            return math.min(e, kmh <= 50 ? BankMaxTown : BankMaxRural);
        }

        /// <summary>
        /// The one banked cross section every layer uses (ribbon, carve, junction rows, the car's ground): the height the road gains at
        /// lateral offset <paramref name="u"/> (metres, + to the left of the direction of travel along S) for a cross slope
        /// <paramref name="bank"/> (rise per metre to the left: a left-hand bend has a negative bank, its inside lower), the offset held at
        /// ±<paramref name="edge"/> beyond it (the shoulder edge; skirts and the carve's apron continue level from there).
        /// </summary>
        public static float BankHeight(float bank, float u, float edge) => bank * math.clamp(u, -edge, edge);

        /// <summary>
        /// The ribbon floats a few centimetres above the carved ground. On the road the car rides on the
        /// ribbon, and the lift fades out across the shoulder so leaving the road is a kerb, not a cliff
        /// (car.js:793 surfaceLift). IGround.HeightAt includes this on the road.
        /// </summary>
        public static float SurfaceLift(float distance, float half)
        {
            const float top = RoadRibbonLift + RoadCrown;
            if (distance <= half) return top;
            float sh = ShoulderOf(half);
            if (distance <= half + sh) return math.lerp(top, RoadRibbonLift, (distance - half) / sh);
            return math.lerp(RoadRibbonLift, 0f, math.clamp((distance - half - sh) / 0.6f, 0f, 1f));
        }

        /// <summary>
        /// <see cref="SurfaceLift"/> in a road tube, <paramref name="depth"/> m from its nearest portal: flat from wall to wall within a few metres of it (owner 2026-12-24,
        /// "asphalt must go all the way to walls"). With the shoulder's slope a wide road behind a narrow one began with an edge across the tube (Vålerenga, 59.90130, 10.78329).
        /// </summary>
        public static float TubeLift(float distance, float half, float depth) => math.lerp(SurfaceLift(distance, half), SurfaceLift(0f, half), math.saturate(depth / 5f));
    }
}
