using System.Runtime.InteropServices;
using Rally.Core;
using Unity.Mathematics;

namespace Rally.World
{
    /// <summary>
    /// One carve input, shared by Carve.compute and <see cref="CarveJob"/> (48 bytes, StructuredBuffer-ready).
    /// A road segment pulls every height within <see cref="HalfWidth"/> of the line to the road height
    /// interpolated between <see cref="Ha"/> and <see cref="Hb"/>, then blends back to the natural ground
    /// over <see cref="Shoulder"/> (corridor.js profileHeight with the rim equal to the ground). A building
    /// pad (terrain.js flattenPad) is the same thing with A == B, HalfWidth = radius and Shoulder = blend.
    /// <see cref="Flags"/> <see cref="DeckOnly"/>: a bridge span. It takes part in "nearest wins" like a road (out to its
    /// <see cref="Reach"/>), but a cell it wins keeps the natural ground (<see cref="RoadProfile.UnderDeck"/>: only cut where
    /// it would stand above the deck, never filled): nothing under a bridge is carved up, and an approach road's carve ends
    /// where the deck is nearer (the abutment), instead of filling the river with its end cap. The deck's footprint
    /// (<see cref="HalfWidth"/>) is marked 128 on the mask so no tree grows through it.
    /// <see cref="TunnelOnly"/>: a road tunnel, the same claim (the mountain over a tunnel stays as it is and the approach's
    /// cutting ends at the portal); its footprint is masked only where the rock over it is thin (no trees on a portal).
    /// A layer segment (either flag) only takes a cell from a road on the ground whose height there is within
    /// <see cref="RoadConstants.PassOver"/> of its own: a road under a bridge or over a tunnel is carved as usual.
    /// A road on the ground carries <see cref="RoadBody.Body"/> (and its ditch / deep / rock bits): beyond <see cref="HalfWidth"/> (the
    /// shoulder edge plus the apron) it is carved as the road body (Core/RoadBody, plan_20261212_embankment) out to
    /// <see cref="Reach"/>; a segment without it (a house pad, a junction kerb line) keeps the smoothstep blend over <see cref="Shoulder"/>.
    /// </summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct CarveSegment
    {
        public float2 A, B;       // tile-local metres from the tile's south-west corner (x east, y north)
        public float Ha, Hb;      // road height at A and B, metres a.s.l., ROAD_LIFT already added
        public float HalfWidth;   // flat band: carriageway half width + shoulder (corridor.js flatHalf)
        public float Shoulder;    // metres beyond the flat band to meet the untouched ground
        public uint Flags;        // DeckOnly, TunnelOnly; a road: RoadBody.Body and its ditch / rock bits
        /// <summary>Cross slope at A and B (rise per metre towards the left normal of A→B, a banked bend: RoadConstants.BankHeight).</summary>
        public float BankA, BankB;
        /// <summary>The lateral offset the bank is held at beyond (the flat band's edge, shoulder + apron: the tilted plane runs on under the
        /// ribbon's edge with no kink a terrain triangle could cut above it); the earthwork starts from there. 0 (pads, kerbs): no bank.</summary>
        public float CrossHalf;

        public const uint DeckOnly = 1, TunnelOnly = 2, Layer = DeckOnly | TunnelOnly;
        /// <summary>A junction's or car park's kerb line: it is carved flat <see cref="HalfWidth"/> to either side where nothing is nearer, but keeps the ground down (<see cref="Keeps"/>) only <see cref="KerbKeep"/> m from it.</summary>
        public const uint Kerb = 256;
        /// <summary>A path's line (a pavement, a cycle way, a railway bed): its band is its own width and the apron.</summary>
        public const uint Path = 512;
        /// <summary>The nearest line alone decides, as before 2026-12-27 (<see cref="LowerRoads.KeepDown"/> off; comparing only, the processor's carve).</summary>
        public const uint Yields = 1024;
        /// <summary>
        /// On the coarse grid: every height as high (in a cutting) or low (on a bank) as it may be without lifting or baring the ground on the line's own band (<see cref="FitHeight"/>), instead of a band
        /// <see cref="CoarseWiden"/> m wider with the slope past it: that dug a railway's cutting 24 m wide to either side where 12 would do, and the houses beside it stood on walls of 8 m (59.94851, 10.91904; 1 Jan 2027).
        /// </summary>
        public const uint Fit = 16384;
        /// <summary>What one texel may lift or lower the band by (m), and the pull on the band from which a texel counts as the band's.</summary>
        /// <summary>From this pull on a lower road beside the bed or path still lowers the texel, as on a road's own band (<see cref="WideOf"/>); it is not marked as the band's.</summary>
        public const float FitFringe = 0.12f;
        public const float FitLift = 0.12f, FitBand = FitLift / RoadConstants.CarveMargin;   // (a texel marked as the band's is drawn as it is over triangles of any size: with its lift no higher than the band is sunk, it stays under the bed. At 0.12 it stood up to 0.7 m over it, seen from 250 m on; 1 Jan 2027)
        /// <summary>The bilinear weight a texel <paramref name="off"/> (x, y; m) from the nearest point of a band has there on a grid of <paramref name="cellM"/>: 1 on the band, 0 from a cell on.</summary>
        public static float Pull(float2 off, float cellM) { var w = math.saturate(1f - math.abs(off) / cellM); return w.x * w.y; }
        /// <summary>The height a texel may have without lifting the ground on a path or bed whose edge lies at <paramref name="y"/>, by its <paramref name="pull"/> there; +∞ where it has none.</summary>
        public static float Limit(float y, float pull) => pull > 0f ? y + FitLift / pull : float.PositiveInfinity;
        /// <summary>A <see cref="Fit"/> line's ground: the slope from its own band's edge (<see cref="RoadProfile.Height"/>), held to <see cref="FitLift"/> / the texel's pull over or under it.</summary>
        public static float FitHeight(float y, float ground, float d, float half, float shoulder, float pull)
        {
            if (d <= half) return y;
            float h = RoadProfile.Height(y, ground, d, half, shoulder), most = FitLift / math.max(pull, 1e-4f);
            return math.clamp(h, y - most, y + most);
        }
        /// <summary>A kerb line's shoulder and the apron past it (m).</summary>
        public const float KerbKeep = 3.5f;
        /// <summary>
        /// How far from its line a road on the ground keeps the ground down to its own height, whichever line is nearer (owner 2026-12-27, "part of a sloping hill w grass or rock that goes into the road"): its flat band. The nearest line
        /// alone gave a slip road's lane to the higher road or junction it had just left (59.90262, 10.75935: 2.4 m of ground on it). 0: a deck, a tube, a pad, a stream.
        /// </summary>
        public float Keeps => (Flags & (Layer | RoadBody.Stream | Yields)) != 0 ? 0f : (Flags & (RoadBody.Body | Path)) != 0 ? HalfWidth - ((Flags & Widened) != 0 ? CoarseWiden : 0f) : (Flags & Kerb) != 0 ? KerbKeep : 0f;
        /// <summary>
        /// An ordinary house's level ground: at most <see cref="HouseMost"/> m under or over the natural ground, the rest of the slope runs along its walls. Schools and blocks of 60 to 90 m on a hillside
        /// lay in pits of 7 to 14 m (Svendstuen skole, 59.95904, 10.68849; 31 December 2026).
        /// </summary>
        public const uint House = 2048;
        /// <summary>
        /// A coarse tile's segment, its flat band <see cref="CoarseWiden"/> m wider than the road's (TileWorld.CollectSegments): what it claims as the nearest line, not what it keeps down. The wider band kept the ground down 16 m to either
        /// side of a lower road from 27 Dec 2026 on, also under a higher road there, whose edge then hung in the sky (the roundabout at Økern, 59.92715, 10.80000; 1 Jan 2027).
        /// </summary>
        public const uint Widened = 4096;
        public const float CoarseWiden = 12f;
        public const float HouseMost = 2.5f;
        /// <summary>A building's level ground, no line of a road, junction or path.</summary>
        public bool IsPad => (Flags & (Layer | RoadBody.Stream | RoadBody.Body | Path | Kerb | Yields)) == 0;
        /// <summary>… and only beside it, this far (m) past its ends: an end's round cap reached into the hill over a portal and off a bridge's abutment.</summary>
        public const float KeepPast = 0.5f;
        /// <summary>… and a cell farther out than <see cref="Keeps"/> this much more per metre: outside a bend or a sharp corner it lies past the ends of both pieces. Straight past an end never.</summary>
        public const float WidePast = 1f;
        /// <summary>Less than this (m) under the nearest line's ground it changes nothing: a road's own next segment on a grade or a bend is a little lower too, and the ground would leave the ribbon's edge (RoadEdgeFitTests). The ground lies as much under the edge.</summary>
        public const float KeepFrom = RoadConstants.EdgeTuck;
        /// <summary><paramref name="h"/>, or the lowest road's height that covers the cell.</summary>
        public static float Lowered(float h, float low) => low < h - KeepFrom ? low : h;
        /// <summary>
        /// A coarse tile's cells are 8 m: with a cell on a higher road's band beside a lower road the ground slopes from there over the lower road's edge (Lienvegen, 60.66797, 10.36868, on the phone: 57 cm of grass on the gravel). So
        /// there a lower road reaches this much further (m) than <see cref="Keeps"/>, but only for cells on another road's own band, whose ribbon hides them, and only from <see cref="WideFrom"/> under it: no shelf is cut into a hillside.
        /// And only by what such a cell lifts the drawn ground at the lower road's edge (<see cref="WideCap"/>). 0 on fine cells.
        /// </summary>
        public static float WideOf(float cellM) => cellM > 2.5f ? 1.42f * cellM - RoadConstants.CarveApron : 0f;
        /// <summary>How high a cell may lie at <paramref name="off"/> from the line of a lower road at height <paramref name="y"/> that keeps <paramref name="keeps"/> m down: the cells' heights are drawn with bilinear weights, and with this one's the
        /// ground at the road's edge stays <see cref="CoarseClear"/> under what the coarse tile's sunk band leaves free. At the edge: the road's own height; a cell away: any.</summary>
        public static float WideCap(float y, float2 off, float keeps, float cellM)
        {
            float2 past = math.abs(off) * math.max(0f, 1f - math.max(0f, keeps - RoadConstants.CarveApron) / math.max(1e-3f, math.length(off)));
            float weight = 1f - math.cmax(past) / cellM;
            return weight <= 0f ? float.PositiveInfinity : y + CoarseClear * (1f / weight - 1f);
        }
        public const float CoarseClear = RoadConstants.CarveMargin;
        /// <summary>
        /// A road's cutting on the coarse grid, <paramref name="d"/> m from its line, past its own band (<paramref name="own"/> m): the face the 1 m ground has there (RoadBody), held down only as far as the cell lifts the drawn ground at the
        /// road's edge (<see cref="WideCap"/>). The band 12 m wider dug a shelf of 16 m into the slope above a small road, 4 to 8 m deep, and a closed pit where a road above holds the ground (59.97443, 10.64687; 1 Jan 2027).
        /// <paramref name="h"/>: the wide band's ground; never lower than that. Not at a tunnel's mouth (<see cref="RoadBody.Rock"/>), whose cuts are joined.
        /// </summary>
        public static float CoarseCut(float h, float y, float ground, float d, float own, float2 off, uint flags, float u, float cellM)
            => math.max(h, math.min(RoadBody.Height(y, ground, d - own, flags, u, RoadConstants.MaxEarthwork), WideCap(y, off, own, cellM)));
        public static bool HasCoarseCut(uint flags) => (flags & (RoadBody.Body | Widened | RoadBody.Rock)) == (RoadBody.Body | Widened);
        /// <summary>Less than this (m) and the higher road's skirt does not follow (RibbonMesh.SkirtLevel): a side road climbing from a main road keeps its ground.</summary>
        public const float WideFrom = 0.3f;
        /// <summary>… <paramref name="wide"/>: the lowest road that reaches the cell by <see cref="WideOf"/> only; it counts for a cell on a road's own band, also one that another road has lowered (of two roads up there the lower one).</summary>
        public static float Lowered(float h, float low, float wide, bool band) { bool lowered = low < h - KeepFrom; if (lowered) h = low; return (band || lowered) && wide < h - WideFrom ? wide : h; }
        /// <summary>A tunnel footprint is masked where the natural ground is less than this above its road (portals, thin cover).</summary>
        public const float TunnelMaskCover = 10f;
        /// <summary>
        /// A tunnel's masked footprint reaches this far (m) past its outer wall: no tree trunk or crown stands in the tube where its
        /// cover is thin (Mosoddentunnelen 2026-12-16: trees beside a tube in the open grew through its walls). One coarse cell (8 m):
        /// the scatter reads the mask interpolated between cells, and 4 m left trees 3 m off the wall.
        /// </summary>
        public const float TunnelTreeMargin = 8f;
        public const int Stride = 48;
        /// <summary>How far from the line the segment can change the ground (flat band + the widest earthwork).</summary>
        public float Reach => (Flags & RoadBody.Stream) != 0 ? HalfWidth : HalfWidth + math.max(Shoulder, (Flags & Fit) != 0 ? CoarseWiden : RoadConstants.MaxEarthwork);
    }

    /// <summary>
    /// The carve's road profile: the lane specs and the one height rule that Carve.compute, <see cref="CarveJob"/>
    /// and <see cref="TileWorld.HeightAt"/> evaluate so they agree to the centimetre. The numbers themselves
    /// (SHOULDER, FEATHER, ROAD_LIFT, LANES, the ribbon lift and crown) live in <see cref="RoadConstants"/>
    /// (Core) because Track and the car read the same ones; this class only adds what the carve needs.
    /// </summary>
    public static class RoadProfile
    {
        /// <summary>The carriageway half width a junction kerb line is carved for: a 10.5 m road, wider than nearly every road it borders
        /// (the roads are drawn as wide as they are since 2026-11-25).</summary>
        public const float FilletHalf = 5.25f;
        /// <summary>A junction kerb line is carved flat this far either side, as wide as a 10.5 m road's band (carriageway, shoulder, apron):
        /// the carve takes the nearest segment's profile, and a point on a road nearer to a kerb than to the road's centre line must still
        /// be on the flat (with only the shoulder and apron the kerb's slope raised the ground through the road next to a fillet).</summary>
        public static float FilletFlat => RoadConstants.FlatHalf(FilletHalf) + RoadConstants.CarveApron;
        /// <summary>The blend from a junction kerb's flat band to the natural ground (a 10.5 m road's).</summary>
        public static float FilletShoulder => ShoulderFor(FilletHalf, RoadConstants.CutOf(FilletHalf));

        /// <summary>
        /// Blend width of a <see cref="CarveSegment"/> for a lane spec: the terrace from the flat band to the
        /// cut-through edge. corridor.js then feathers a smoothed rim over FEATHER; we have no rim heights
        /// (the rim is the natural ground), so a single-lane road, whose cut-through is its flat band, gets
        /// the feather as its blend instead of a step.
        /// </summary>
        public static float ShoulderFor(float half, float cut) => math.max(cut - RoadConstants.FlatHalf(half), RoadConstants.Feather);

        public static float Smoothstep(float t) { t = math.saturate(t); return t * t * (3f - 2f * t); }

        /// <summary>
        /// Width of the earthwork from the flat band to the natural ground: <see cref="RoadConstants.FillRun"/> per metre
        /// of fill, <see cref="RoadConstants.CutRun"/> per metre of cut, between <paramref name="shoulder"/> and the cap.
        /// </summary>
        public static float EarthworkWidth(float roadY, float ground, float shoulder)
        {
            float rise = roadY - ground;
            float w = rise > 0 ? rise * RoadConstants.FillRun : -rise * RoadConstants.CutRun;
            return math.clamp(w, shoulder, math.max(shoulder, RoadConstants.MaxEarthwork));
        }

        /// <summary>
        /// corridor.js profileHeight with edge == ground: flat to halfWidth, then a smoothstep down (embankment) or up
        /// (cutting) to the natural ground over <see cref="EarthworkWidth"/>, evaluated with the ground at the point.
        /// </summary>
        /// <summary>
        /// The banked road height a carve segment gives at <paramref name="p"/> (<paramref name="t"/> along it): the centre height plus
        /// RoadConstants.BankHeight for the signed offset (+ left of A→B), held at the segment's CrossHalf. CarveJob and Carve.compute.
        /// </summary>
        /// <summary>The signed lateral offset of <paramref name="p"/> from the segment at <paramref name="t"/> (+ to the left of A → B; 0 for a pad).</summary>
        public static float Lateral(in CarveSegment seg, float2 p, float t)
        {
            float2 ab = seg.B - seg.A, c = seg.A + ab * t;
            float len = math.length(ab);
            return len < 1e-6f ? 0f : (ab.x * (p.y - c.y) - ab.y * (p.x - c.x)) / len;
        }

        public static float BankedY(in CarveSegment seg, float2 p, float t, float centreY)
        {
            if (seg.CrossHalf <= 0f) return centreY;
            float2 ab = seg.B - seg.A, c = seg.A + ab * t;
            float len = math.length(ab);
            if (len < 1e-6f) return centreY;
            float u = (ab.x * (p.y - c.y) - ab.y * (p.x - c.x)) / len;
            return centreY + RoadConstants.BankHeight(math.lerp(seg.BankA, seg.BankB, t), u, seg.CrossHalf);
        }

        public static float Height(float roadY, float ground, float d, float halfWidth, float shoulder)
        {
            if (d <= halfWidth) return roadY;
            float w = EarthworkWidth(roadY, ground, shoulder);
            if (d < halfWidth + w) return math.lerp(roadY, ground, Smoothstep((d - halfWidth) / w));
            return ground;
        }

        /// <summary>
        /// The ground a bridge deck leaves in a cell it wins (CarveJob, Carve.compute): the natural ground, but never above the deck —
        /// on the slab (<paramref name="d"/> within <paramref name="halfWidth"/>) at most its underside, beyond it a cutting (<see cref="Height"/>)
        /// from the deck top back up to the natural ground, as an abutment set into a bank. Never filled: the river or the valley under
        /// a span stays as it is. The networks are fitted on the 20 m DTM while the fine tiles draw the 1 m one, so a bank can stand
        /// higher than the deck was graded (Eidfjordelv bru, 2026-12-12: 1.3 m over the deck at its abutment).
        /// </summary>
        public static float UnderDeck(float deckTop, float ground, float d, float halfWidth)
            => math.min(ground, d <= halfWidth ? deckTop - RoadConstants.DeckThickness : Height(deckTop, ground, d, halfWidth, RoadConstants.Feather));
    }

    /// <summary>Carriageway half width and cut-through half width (metres) of a road way (or of a stretch of it: the width changes along a
    /// way where NVDB measured it so, Rally.Roads.RoadGraph cuts its runs there).</summary>
    public readonly struct LaneSpec
    {
        public readonly float Half, Cut;
        /// <summary>The tube round it where NVDB registers one; on the last metres before its portal too, so the shoulder ends at the mouth's wall.</summary>
        public readonly TubeShape Tube;
        public LaneSpec(float half, float cut, TubeShape tube = default) { Half = half; Cut = cut; Tube = tube; }
        /// <summary>The spec of a paved width in metres: half of it (clamped to RoadConstants.MinHalf..MaxHalf) and its cut-through
        /// (<see cref="RoadConstants.CutOf"/>).</summary>
        public static LaneSpec OfWidth(float paved, TubeShape tube = default)
        {
            float half = math.clamp(paved * 0.5f, RoadConstants.MinHalf, RoadConstants.MaxHalf);
            return new LaneSpec(half, RoadConstants.CutOf(half), tube);
        }
        /// <summary>The paved width (twice <see cref="Half"/>).</summary>
        public float Width => 2f * Half;
    }

    /// <summary>What the ground needs to know about the nearest road (the RoadNetwork.nearest answer in roads.js).</summary>
    public struct RoadHit
    {
        public long Id;
        public double Distance;     // metres from the query point to the segment
        public double2 Point;       // closest point on the centre line (EPSG:25833)
        public double2 Tangent;     // unit, along the way
        public float RoadY;         // graded carriageway height, without ROAD_LIFT
        public float Half, Cut;     // lane spec
        public TubeShape Tube;      // and its tube (LaneSpec.Tube)
        public Surface Surface;
        /// <summary>+1 on the side of the left normal (−tz, tx), −1 on the other: the carve's side rule.</summary>
        public int Side;
        /// <summary>On a bridge span: <see cref="RoadY"/> is the deck's road height and nothing under it is carved.</summary>
        public bool Bridge;
        /// <summary>In a road tunnel: <see cref="RoadY"/> is the tunnel floor's road height and the mountain over it is not carved.</summary>
        public bool Tunnel;
        /// <summary>In a road tunnel: metres along the tube to its nearest portal (<see cref="RoadConstants.TunnelDaylight"/>); 0 elsewhere.</summary>
        public float Depth;
        /// <summary>Cross slope at the closest point: rise per metre towards the left normal (a banked bend; RoadConstants.BankHeight).</summary>
        public float Bank;
        /// <summary>The road body the segment is carved with (CarveSegment.Flags of a road: Core/RoadBody's bits); 0: none (the old profile).</summary>
        public uint Body;
        /// <summary>The drivable half width: carriageway and shoulder, up to a registered tube's wall.</summary>
        public float Flat => RoadConstants.FlatHalf(Half, Tube);
        /// <summary>In a tube, or by its portal: the wall face from the centre line.</summary>
        public float TubeHalf => RoadConstants.TunnelHalf(Half, Tube);
        /// <summary>The band signs and cameras are set back from: the flat band, in a tube its wall (RoadConstants.FittingBand).</summary>
        public float FittingBand => Tunnel ? RoadConstants.FittingBand(Half, Tube) : RoadConstants.FlatHalf(Half);
    }

    /// <summary>
    /// A road on the ground running over a shallow road tube (owner 2026-12-20, Tåsentunnelen, Ring 3, Oslo: Bergrådveien and Kaj Munks
    /// vei over the tube): what stands at a point over the tube's plan by that road — the car started on it, its street lights, traffic
    /// signals and speed cameras — belongs to the street's level, not the tube floor that the ground answers there (TileWorld.HeightAt
    /// with no ReferenceY). Sign posts do the same through SignPlacement.RoadOf.
    /// </summary>
    public static class TubeCover
    {
        /// <summary>Beyond a road's flat band, how far its lights, signal poles and cameras stand (setbacks, arms, foundations).</summary>
        public const double PropReach = 10;
        /// <summary>How far a street's prop's foot may be from the street's graded height and still be on the street's ground (GameController.PropInTunnel).</summary>
        public const float StreetGround = 1.5f;

        /// <summary>
        /// The height of <paramref name="ground"/> (a road on the ground near <paramref name="p"/>) where <paramref name="p"/> lies over a
        /// tube's plan (out to its wall) and the road is within <paramref name="beyondFlat"/> m of its flat band and more than
        /// <see cref="RoadConstants.PassOver"/> over the tube's road; NaN otherwise (no tube there, or at a mouth where the two are one road).
        /// </summary>
        public static float Level(IRoadQuery roads, Utm33 p, in RoadHit ground, double beyondFlat)
        {
            if (roads == null || roads.TunnelSegmentCount == 0 || ground.Tunnel || ground.Bridge) return float.NaN;
            if (ground.Distance > RoadConstants.FlatHalf(ground.Half) + beyondFlat) return float.NaN;
            if (!roads.Nearest(p, 16, RoadLayer.Tunnel, out var t) || t.Distance > t.TubeHalf + RoadConstants.TunnelWallThick) return float.NaN;
            return ground.RoadY > t.RoadY + RoadConstants.PassOver ? ground.RoadY : float.NaN;
        }

        /// <summary><see cref="Level(IRoadQuery, Utm33, in RoadHit, double)"/> for a roadside prop: the nearest road on the ground, <see cref="PropReach"/>.</summary>
        public static float PropLevel(IRoadQuery roads, Utm33 p)
            => roads != null && roads.TunnelSegmentCount > 0 && roads.Nearest(p, 30, RoadLayer.Ground, out var g) ? Level(roads, p, g, PropReach) : float.NaN;
    }

    /// <summary>Which roads a nearest-road query looks at: all, only those on the ground (not decks, not tunnels), only bridge decks, only tunnels.</summary>
    public enum RoadLayer : byte { Any, Ground, Deck, Tunnel }

    /// <summary>One 5 m piece of a road tunnel (<see cref="IRoadQuery.TunnelSegmentsNear"/>).</summary>
    public struct TunnelPiece
    {
        public double2 A, B;
        public float Ya, Yb;     // graded road heights, no lift
        public float Half;       // carriageway half width
        public TubeShape Tube;   // its registered inside (LaneSpec.Tube)
        public bool PortalA, PortalB;   // that end is a portal (a way end), not the middle of a tube
    }

    public static class LowerRoads
    {
        /// <summary>A/B switch (PreviewShots -previewNearestLine): false carves by the nearest line alone (<see cref="CarveSegment.Keeps"/>). Always true in the game.</summary>
        public static bool KeepDown = true;
    }

    /// <summary>The open roads that lie so low that the sea's plane could stand over them (<see cref="DryTubes"/>).</summary>
    public interface ISunkenRoads
    {
        /// <summary>Low pieces loaded, neither bridge nor tunnel (the query is skipped while there are none).</summary>
        int LowSegmentCount { get; }
        /// <summary>The low pieces within <paramref name="radius"/>.</summary>
        void LowSegmentsNear(Utm33 p, double radius, System.Collections.Generic.List<TunnelPiece> output);
    }

    /// <summary>What keeps the ground down beside the nearest road (<see cref="CarveSegment.Keeps"/>), for the car's ground: <see cref="TileWorld.HeightAt"/>.</summary>
    public interface ILowerRoads
    {
        /// <summary>The lowest road on the ground or junction kerb whose own band covers the point: its terrace height (as the carve's), +∞: none.</summary>
        float LowestBand(Utm33 p);
        /// <summary>The lowest cut of a road piece by a tunnel's mouth there (<see cref="RoadBody.Mouth"/>), +∞: none.</summary>
        float MouthCut(Utm33 p, float ground);
    }

    /// <summary>
    /// Junction polygons (the fillets and mouths the ribbon draws between roads, plan_20261122_smooth_crossings P3), as the car's ground
    /// and the carve need them: <see cref="TileWorld.HeightAt"/> answers their drawn surface inside them, and their kerb lines are carved
    /// flat like a road's band (<see cref="RoadProfile.FilletFlat"/>), so the car drives on the drawn fillet and no terrain shows through.
    /// </summary>
    public interface IJunctionSurfaces
    {
        /// <summary>Inside a junction polygon (its carriageway or shoulder): its drawn height (lift included) and surface.</summary>
        bool JunctionSurfaceAt(Utm33 p, out float y, out Surface surface);
        /// <summary>As above; <paramref name="area"/>: the polygon is a car park, square, path or railway bed, not a junction piece.</summary>
        bool JunctionSurfaceAt(Utm33 p, out float y, out Surface surface, out bool area);
        /// <summary>As above, the topmost no higher than <paramref name="below"/> (m): a junction up on a bridge is not the ground of the road under it; <paramref name="closed"/>: closed to cars.</summary>
        bool JunctionSurfaceAt(Utm33 p, float below, out float y, out Surface surface, out bool area, out bool closed);
        /// <summary>The nearest junction kerb line nearer than <paramref name="limit"/>: its distance and its carve height (terrace, ROAD_LIFT and CarveLift included).</summary>
        bool NearestJunctionKerb(Utm33 p, double limit, out double distance, out float terraceY);
        /// <summary>As above, with the kerb line's flat half width in the carve (a path's own, else <see cref="RoadProfile.FilletFlat"/>).</summary>
        bool NearestJunctionKerb(Utm33 p, double limit, out double distance, out float terraceY, out float flat);
    }

    /// <summary>
    /// Which road surfaces a car may use (learner mode, Core/LearnerGuide, through <see cref="TileWorld.CarMayDrive"/>), as the road graph
    /// knows them: kept apart from <see cref="IRoadQuery"/> so the test fakes of that interface need nothing new.
    /// </summary>
    /// <summary>The nearest road a car may use (RoadGraph.NearestCarRoad: not a pedestrian street or a busway): TileWorld lets a car road win on
    /// its own carriageway over a bus / tram or pedestrian street whose band overlaps it (owner 2026-12-17, Henrik Ibsens gate).</summary>
    public interface ICarRoads
    {
        bool NearestCarRoad(Utm33 p, double limit, RoadLayer layer, out RoadHit hit);
    }

    /// <summary>
    /// Where two drawn roads lie on each other (a slip road along its road, a street's two halves, a side road's shoulder on a junction piece) at heights a few
    /// centimetres to half a metre apart: the topmost of them, as drawn. The car stood on the nearest road's height and sank into the other
    /// (Henrik Ibsens gate and 1 % of central Oslo's road, 2026-12-27).
    /// </summary>
    public interface IRoadOverlaps
    {
        /// <summary>The topmost no higher than <paramref name="below"/> (m).</summary>
        bool OverlapTop(Utm33 p, float below, out float y);
    }

    /// <summary>
    /// The second-best tube at a point (RoadGraph): at a split inside the mountain the wider tube ranks first by the distance past its flat
    /// band, and TileWorld asks for the other one to pick the tube at the asker's level (<see cref="TileWorld.TubeAtLevel"/>). Kept apart from
    /// <see cref="IRoadQuery"/> so the test fakes of that interface need nothing new.
    /// </summary>
    public interface ITubeLevels
    {
        /// <summary>The nearest tunnel road within <paramref name="limit"/> m that is not way <paramref name="exclude"/>.</summary>
        bool NearestTubeExcept(Utm33 p, double limit, long exclude, out RoadHit hit);
        /// <summary>The nearest road of a layer within <paramref name="limit"/> m whose height is within <see cref="RoadConstants.PassOver"/> of <paramref name="level"/>.</summary>
        bool NearestAtLevel(Utm33 p, double limit, RoadLayer layer, float level, out RoadHit hit);
    }

    /// <summary>Bridge decks over each other (<see cref="TileWorld.HeightAt"/>). Apart from <see cref="IRoadQuery"/> as <see cref="ITubeLevels"/> is.</summary>
    public interface IDeckLevels
    {
        /// <summary>Of the decks covering a point with their road not above <paramref name="most"/>: the highest, or the nearest of those within <paramref name="same"/> m under it. False: none.</summary>
        bool HighestDeck(Utm33 p, double limit, float most, float same, out RoadHit hit);
    }

    public interface IDrivableRoads
    {
        /// <summary>A way a car may drive: every drawn road class but a pedestrian street and a busway (unknown ways count as drivable).</summary>
        bool CarWay(long way);
        /// <summary>A town street (owner 2026-12-17): a minor street class (residential, service, living street, unclassified), a limit of
        /// 50 km/h or less, or a sidewalk tag. It has kerbs or walls at its edge, no rural shoulder: a house may stand up to its carriageway
        /// (Buildings.OnRoadBand).</summary>
        bool StreetWay(long way);
        /// <summary>Inside a junction or area polygon (as <see cref="IJunctionSurfaces.JunctionSurfaceAt(Utm33, out float, out Surface)"/>):
        /// whether the one drawn on top there is closed to cars (a path, a railway bed, a pedestrian square).</summary>
        bool PatchAt(Utm33 p, out bool closedToCars);
    }

    /// <summary>The road graph as seen from below it: TileWorld (World) cannot reference Rally.Roads.</summary>
    public interface IRoadQuery
    {
        /// <summary>Nearest segment within <paramref name="limit"/> metres; false when none is that close.</summary>
        bool Nearest(Utm33 p, double limit, out RoadHit hit);
        /// <summary>Whether any segment lies within <paramref name="limit"/> metres (<see cref="Nearest(Utm33, double, out RoadHit)"/> finding one, without looking for the nearest).</summary>
        bool AnyNear(Utm33 p, double limit);
        /// <summary>As <see cref="Nearest(Utm33, double, out RoadHit)"/>, restricted to the roads on the ground or to bridge decks.</summary>
        bool Nearest(Utm33 p, double limit, RoadLayer layer, out RoadHit hit);
        /// <summary>Bridge segments loaded (the deck queries are skipped while there are none).</summary>
        int BridgeSegmentCount { get; }
        /// <summary>Tunnel segments loaded (the tunnel queries are skipped while there are none).</summary>
        int TunnelSegmentCount { get; }
        /// <summary>Tunnel segments within <paramref name="radius"/> of a point: ends (EPSG:25833), graded road heights, carriageway half width.</summary>
        void TunnelSegmentsNear(Utm33 p, double radius, System.Collections.Generic.List<TunnelPiece> output);
        /// <summary>Every segment that can reach into <paramref name="bounds"/>, as carve input local to <paramref name="origin"/>, ROAD_LIFT added.</summary>
        void CollectCarveSegments(Bounds25833 bounds, Utm33 origin, System.Collections.Generic.List<CarveSegment> output);
        /// <summary>
        /// Road sample points within <paramref name="radius"/> (the scheduler's fine-tile band follows them). The answer is the
        /// same for every point of one <see cref="CellSize"/> cell (floor(E / size), floor(N / size)) while <see cref="Version"/> is.
        /// </summary>
        void PointsNear(Utm33 p, double radius, System.Collections.Generic.List<Utm33> output);
        /// <summary>The spatial index's cell (m), see <see cref="PointsNear"/>.</summary>
        double CellSize { get; }
        /// <summary>Changes whenever segments are added or removed.</summary>
        int Version { get; }
    }
}
