using System;
using System.Collections.Generic;
using Rally.Core;
using Rally.Geo;
using Rally.World;
using Unity.Mathematics;

namespace Rally.Roads
{
    public struct RoadSample
    {
        public double2 P;      // EPSG:25833
        public float RoadY;    // graded carriageway height (no lift)
        public float S;        // metres along the run
        /// <summary>On another road's carriageway (a junction): that road's ribbon is drawn there, this one's is not.</summary>
        public bool Covered;
        /// <summary>On a bridge span (its two end samples are the abutments on the banks); <see cref="Pier"/>: a pier stands under it.</summary>
        public bool Bridge, Pier;
        /// <summary>Under a deck with piers: a road, railway or path is there (<see cref="NetPiece.NoPier"/>).</summary>
        public bool NoPier;
        /// <summary>A pier's wall direction (Bridges.PierAxis); zero: across the deck.</summary>
        public float2 PierAxis;
        /// <summary>In a road tunnel (<see cref="Tunnels"/>), under an avalanche gallery's roof; <see cref="Portal"/>: an end of either (a way end, not a tile cut).</summary>
        public bool Tunnel, Gallery, Portal;
        /// <summary>A way's first or last node (not a tile cut, not a closed way's joint): past it the road goes on as another way, or not at all.</summary>
        public bool WayEnd;
        /// <summary>In a tube: metres along the tube network to its nearest portal (<see cref="Tunnels.InsideWeight"/>, the daylight fade).</summary>
        public float Depth;
        /// <summary>The sight along the road from here is under N302's L_ko for its limit (a curve, a crest): the centre line is a
        /// warning line (9/3), not a lane line (3/9). Only worked out for two-lane roads at ≥ 70 km/h (<see cref="RoadGraph.SightFlags"/>).</summary>
        public bool ShortSight;
        /// <summary>Cross slope: rise per metre to the left of the direction along S (a banked bend; <see cref="Banking"/>). The surface at a
        /// lateral offset gains <see cref="RoadConstants.BankHeight"/>.</summary>
        public float Bank;
    }

    /// <summary>A prepared run of one OSM way inside a tile: what the carve, the ribbon and the index consume (roads.js finishRun).</summary>
    public sealed class RoadPolyline
    {
        public long Id;
        public string Name, Kind;
        public LaneSpec Lanes;
        public bool Paved;
        public Surface Surface => Paved ? Surface.Asphalt : Surface.Gravel;
        public List<RoadSample> Samples;
        /// <summary>Per sample: a tube's walls to the left and the right where another tube runs beside it (<see cref="TubeWalls"/>); null: its own width.</summary>
        public float2[] Walls;
        public float Length;
        /// <summary>Length of the whole OSM way (a run is the piece inside one tile; RoadSample.S counts from the way's start).</summary>
        public float WayLength;
        /// <summary>The OSM nodes on the run that another way of the tile's data shares (or this one again): node key
        /// (<see cref="RoadGraph.NodeKey"/>) and S of the node on the graded line. The ribbon's junction table (<see cref="RoadJunctions"/>).</summary>
        public List<(long Key, float S)> Nodes;
        /// <summary>The speed limit (OSM <c>maxspeed</c>, else 0: the ribbon then asks the NVDB zone, then the class default,
        /// <see cref="RoadMarkings.DefaultKmh"/>).</summary>
        public int Kmh;
        /// <summary>One-way: +1 along S, −1 against it (OSM <c>oneway=-1</c>), 0 two-way. A roundabout ring is one-way along S.</summary>
        public int Oneway;
        /// <summary>A roundabout ring (<c>junction=roundabout|circular</c>, or a closed way under 400 m): no centre line, its entries give way.</summary>
        public bool Roundabout;
        /// <summary>How the surface is drawn (<see cref="RoadMarkings.StyleOf"/>): <see cref="RoadMarkings.PlainBit"/> no lines or wheel tracks (a
        /// pedestrian street), <see cref="RoadMarkings.SettsBit"/> setts / paving stones; ORed into the marking code Rally/Road reads.</summary>
        public int Style;
        /// <summary>The OSM way's tags (paired carriageways and their central barrier: <see cref="MedianBarrier"/>).</summary>
        public Dictionary<string, string> Tags;
    }

    /// <summary>A junction polygon as the car's ground and the carve need it (from <see cref="RibbonMesh.LastJunctionSurfaces"/>, the tile
    /// that owns the node): its drawn triangles but the skirts (<see cref="Tri"/>: three corners each into <see cref="TriP"/> / <see cref="TriY"/>,
    /// the points and heights, lift included, each corner once), its material, and its kerb lines with their surface heights.</summary>
    public sealed class JunctionPatch
    {
        public double2 At; public bool Paved;
        /// <summary>No polygon: a road's own drawn surface where it lies over another's (RibbonMesh.Overlaps; <see cref="IRoadOverlaps"/>).</summary>
        public bool Road;
        /// <summary>A car park, square, path or railway bed (RibbonMesh.AreaTag), not a junction piece.</summary>
        public bool Area;
        /// <summary>Closed to cars (learner mode, IDrivableRoads): a path, a railway bed or a pedestrian square; car parks and junction pieces are not.</summary>
        public bool NoCars;
        /// <summary>Its kerb lines' flat half width in the carve (a path or railway bed: its own half width + apron); 0: RoadProfile.FilletFlat.</summary>
        public float KerbFlat;
        /// <summary>Indexed since 2026-12-12: three points and heights per triangle took ~60 bytes a triangle, and a car park's 3 m mesh shares
        /// each corner among ~6 triangles (Oslo centre: 1.7–2.3 M triangles, ~0.1 GB of the heap; tasks/road_types_20261211.md).</summary>
        public NearPoints TriP; public float[] TriY; public Corners Tri;
        double2 lo, hi; bool boxed;
        /// <summary>Its triangles' box, worked out when first asked for.</summary>
        public void Box(out double2 l, out double2 h)
        {
            if (!boxed)
            {
                lo = new double2(double.MaxValue); hi = new double2(double.MinValue); boxed = true;
                for (int i = 0; i < TriP.Length; i++) { var p = TriP[i]; lo = math.min(lo, p); hi = math.max(hi, p); }
            }
            l = lo; h = hi;
        }
        double2[][] outline;
        /// <summary>Its outline, counter-clockwise, and its holes, clockwise: the triangles' edges no other triangle shares. Kept until <see cref="DropOutline"/>. (A path was cut at every triangle
        /// of a piece: 12 s in one step on a tile at Fetsund, 2026-12-27.)</summary>
        public double2[][] Outline()
        {
            if (outline != null) return outline;
            var open = new HashSet<long>(LongKeys.Comparer);
            void Edge(int a, int b) { if (!open.Remove(((long)b << 32) | (uint)a)) open.Add(((long)a << 32) | (uint)b); }
            for (int t = 0; t + 2 < Tri.Length; t += 3)
            {
                int a = Tri[t], b = Tri[t + 1], c = Tri[t + 2]; double2 pa = TriP[a], u = TriP[b] - pa, v = TriP[c] - pa; double cross = u.x * v.y - u.y * v.x;
                if (math.abs(cross) < 1e-9) continue;
                if (cross < 0) (b, c) = (c, b);
                Edge(a, b); Edge(b, c); Edge(c, a);
            }
            var next = new Dictionary<int, List<int>>();
            foreach (long e in open) { int a = (int)(e >> 32); if (!next.TryGetValue(a, out var l)) next[a] = l = new List<int>(1); l.Add((int)(e & 0xffffffff)); }
            var rings = new List<double2[]>(); var ring = new List<double2>();
            foreach (int first in new List<int>(next.Keys))
                while (next[first].Count > 0)
                {
                    ring.Clear(); int at = first;
                    do { ring.Add(TriP[at]); if (!next.TryGetValue(at, out var l) || l.Count == 0) break; int to = l[l.Count - 1]; l.RemoveAt(l.Count - 1); at = to; } while (at != first);
                    if (ring.Count >= 3) rings.Add(ring.ToArray());
                }
            return outline = rings.ToArray();
        }
        public void DropOutline() => outline = null;
        public double2[][] KerbP; public float[][] KerbY;
        /// <summary>
        /// A mouth or a crossing: its first <see cref="Rim"/> kerb lines, one after the other, are its whole outline, their surface heights here (0: none). Where it has a shape of its own (RibbonMesh.JunctionShape) the kerb lines after
        /// them run along its roads, and all have the height the ground may reach at most (<see cref="KerbY"/>): the roads' own lines are not carved inside it, they lay up to 1.4 m over its asphalt (60.46168, 5.27534).
        /// </summary>
        public int Rim; public float[][] RimY;
    }

    /// <summary>Points round one place kept as floats from it, half the bytes of <c>double2[]</c> (2026-12-27: a town's paved triangles were some 25 MB of a phone's heap). On a
    /// 1/8192 m grid, so a corner two pieces share stays one point and no seam opens between them (exact to 1 km from the place).</summary>
    public struct NearPoints
    {
        const double Grid = 8192;
        readonly double2 at; readonly float2[] p;
        public NearPoints(double2 at, int count) { this.at = math.round(at * Grid) / Grid; p = new float2[count]; }
        public static NearPoints Of(double2 at, params double2[] points) { var r = new NearPoints(at, points.Length); for (int i = 0; i < points.Length; i++) r[i] = points[i]; return r; }
        public int Length => p == null ? 0 : p.Length;
        public double2 this[int i] { get => at + p[i]; set => p[i] = (float2)(math.round(value * Grid) / Grid - at); }
    }

    /// <summary>Corner numbers in 16 bits; in 32 only for a piece of more than 65,536 corners.</summary>
    public struct Corners
    {
        readonly ushort[] few; readonly int[] many;
        public Corners(int count, int corners) { few = corners <= 65536 ? new ushort[count] : null; many = few == null ? new int[count] : null; }
        public static Corners Of(params int[] c) { var r = new Corners(c.Length, 0); for (int i = 0; i < c.Length; i++) r[i] = c[i]; return r; }
        public int Length => few != null ? few.Length : many == null ? 0 : many.Length;
        public int this[int i] { get => few != null ? few[i] : many[i]; set { if (few != null) few[i] = (ushort)value; else many[i] = value; } }
    }

    /// <summary>
    /// One stretch of a way between two junction nodes (or a way end), both directions stored, for the
    /// endless-stage generator (Rally.Track.RoadWalk reads it through Rally.Track.RoadGraphEdges).
    /// <see cref="Points"/> are the graded 5 m samples from <see cref="From"/> to <see cref="To"/>, so a
    /// stage built from links follows the real bends, not the straight line between junctions.
    /// </summary>
    public sealed class RoadLink
    {
        public long Id;                 // OSM way
        public long From, To;           // node keys (RoadGraph.NodeKey)
        public float Length;            // m
        public float Curvature;         // mean |Δheading| per 100 m, radians
        public float Climb;             // |Δelevation| / Length
        public bool Paved, Barred;
        /// <summary>A road tunnel: stages may use it, the walk prefers open roads (RoadWalk.Score).</summary>
        public bool Tunnel;
        public byte RoadClass;          // 0 motorway/trunk, 1 primary, 2 secondary, 3 tertiary, 4 minor, 5 track
        public List<double2> Points;
        public float[] Heights;
        /// <summary>One-way of this copy (plan_20261212_traffic P0): +1 runs with the way's one-way direction, −1 against it (no vehicle may
        /// drive it), 0 a two-way road. Roundabout rings and motorways (implied <c>oneway=yes</c>) are one-way.</summary>
        public sbyte Oneway;
        /// <summary>A roundabout ring (<see cref="RoadGraph.IsRoundabout"/> or a ring found by shape).</summary>
        public bool Roundabout;
        /// <summary>OSM <c>maxspeed</c> in km/h, 0 when untagged (then NVDB's zone, then <see cref="RoadMarkings.DefaultKmh"/>).</summary>
        public short Kmh;
        /// <summary>The carriageway half width the ribbon draws (NVDB width, else OSM, else the norm: <see cref="LaneSpec.Half"/>), mean over the link.</summary>
        public float Half;
        /// <summary>OSM <c>lanes</c> (all directions), 0 when untagged.</summary>
        public byte Lanes;
        /// <summary>Who may drive the link (<see cref="RoadGraph.AccessOf"/>); <see cref="Barred"/> stays the stage walk's rule.</summary>
        public RoadAccess Access;
    }

    /// <summary>Who may drive a road (plan_20261212_traffic §2.1): traffic uses Public and Motorway, buses also PsvOnly, nobody Private or Closed.</summary>
    public enum RoadAccess : byte { Public, Motorway, PsvOnly, Private, Closed }

    /// <summary>Road metres of one tile (padded, as the ribbon) by material and by where the material came from.</summary>
    public struct SurfaceStats
    {
        public float AsphaltM, GravelM;
        public float NvdbM, OsmTagM, DefaultM;
        public int NvdbLines;                   // NVDB Vegdekke polylines passed to SetTile
        /// <summary>Road metres by where the drawn width came from (RoadWidths), and the NVDB Vegbredde lines passed.</summary>
        public float WidthNvdbM, WidthTagM, WidthNormM;
        public int WidthLines;
        public override string ToString() => FormattableString.Invariant(
            $"surface {AsphaltM / 1000:0.0} km asphalt, {GravelM / 1000:0.0} km gravel; from NVDB {NvdbM / 1000:0.0} km ({NvdbLines} lines), OSM tag {OsmTagM / 1000:0.0} km, default {DefaultM / 1000:0.0} km; ") + FormattableString.Invariant(
            $"width from NVDB {WidthNvdbM / 1000:0.0} km ({WidthLines} lines), OSM tag {WidthTagM / 1000:0.0} km, norm {WidthNormM / 1000:0.0} km");
    }

    /// <summary>A pose for the car: position in EPSG:25833, yaw = atan2(tangent.E, tangent.N) like stage.js.</summary>
    public readonly struct RoadPose
    {
        public readonly Utm33 Position;
        public readonly float Yaw;
        public RoadPose(Utm33 p, float yaw) { Position = p; Yaw = yaw; }
    }

    /// <summary>
    /// The real roads of the streamed world (port of roads.js prepareChunkRoads + RoadNetwork). The centre lines, heights and
    /// stations come from the road network of each OSM road region (<see cref="RoadNetwork"/>: built once per region from the
    /// region's whole answer, heights fitted over the region's network together), so nothing depends on which tiles are
    /// loaded or in which order; a tile only cuts its runs (surface and width from NVDB per tile) and segments from the
    /// networks of the regions it touches. The segments go in 48 m buckets that the car, the trees, the houses and the signs
    /// query for "how far is the nearest road". In free drive the network *is* the
    /// route: <see cref="Nearest"/>, <see cref="RoadWidth"/>, <see cref="StartPose"/> and the HUD fields are what
    /// car.js / stage.js read from a StageRoute.
    /// </summary>
    public sealed class RoadGraph : IRoadQuery, IJunctionSurfaces, IDrivableRoads, IWayOneway, ICarRoads, ITubeLevels, IDeckLevels, IRoadOverlaps, ILowerRoads, ISunkenRoads
    {
        public const double Cell = 48;          // roads.js RoadNetwork cell
        /// <summary>A segment is bucketed by its middle and is at most 1.25 sample steps long (ResampleEven): its points lie within this of it.</summary>
        const double SegReach = ProfileGrader.SampleStep * 1.25 / 2 + 0.5;
        public const double TilePad = 60;       // roads.js prepareChunkRoads pad
        /// <summary>Chaikin rounds for the plan line (roads.js uses 2, and kept junction nodes as corners): each round halves the
        /// turn at every vertex, so four leave a 90° OSM corner as sixteen ~6° steps instead of four ~22° kinks the car and
        /// the ribbon felt (ProfileGrader.SmoothThrough).</summary>
        public const int SmoothRounds = 4;
        /// <summary>Metres beyond another road's flat band within which a joining road's samples are checked for being covered by it
        /// (RoadNetwork.Cover).</summary>
        public const double JunctionFlat = 6;
        public const double SurfaceMaxDist = RoadSurfaceIndex.DefaultMaxDist;   // roads.js assignSurfaces maxDist
        /// <summary>Samples (50 m, owner 2026-12-16 "asphalt continuous"): a stretch of the other material shorter than this takes its neighbour's.</summary>
        public const int MinSurfaceRun = 10;
        /// <summary>The shortest real material change in metres (<see cref="MinSurfaceRun"/> 5 m samples).</summary>
        public const float MinSurfaceRunM = MinSurfaceRun * 5f;
        /// <summary>Samples (40 m): a stretch of another width shorter than this takes its neighbour's (no 20 m notch in the ribbon).</summary>
        public const int MinWidthRun = 8;
        /// <summary>A bridge deck or tunnel this far above or below another road's grade passes over / under it: it does not cover it.</summary>
        public const double PassOver = RoadConstants.PassOver;
        /// <summary>
        /// No road is graded from ground under this (the sea plane + 0.5 m): quay and shore roads over the DTM's sea cells (height 0)
        /// used to be graded to ~0.3 m and drawn under the 0.45 m sea plane (183 of 4143 live road points at Sand); a road that
        /// crosses the sea with water on both sides is a bridge instead (<see cref="Bridges"/>).
        /// </summary>
        public const double MinGradeGround = Water.SeaLevel + 0.5;
        enum SurfaceSource : byte { Nvdb, OsmTag, Default }

        [Flags] enum SegBits : ushort { Paved = 1, Bridge = 2, Tunnel = 4, PortalA = 8, PortalB = 16, EndA = 32, EndB = 64, RunA = 128, RunB = 256 }

        /// <summary>
        /// One 5 m segment of a run: a value in <see cref="segChunks"/> (a handle: chunk and slot), its flags in one ushort. Was a class: an
        /// object header and a reference in each bucket and tile list per segment (phone memory, 2026-12-17).
        /// </summary>
        struct Seg
        {
            public long Id; public double2 A, B; public float Ya, Yb; public LaneSpec Lanes;
            SegBits bits;
            bool Get(SegBits b) => (bits & b) != 0;
            void Set(SegBits b, bool on) { if (on) bits |= b; else bits &= ~b; }
            public bool Paved { get => Get(SegBits.Paved); set => Set(SegBits.Paved, value); }
            /// <summary>Cross slope at A and B (<see cref="RoadSample.Bank"/>).</summary>
            public float Ba, Bb;
            /// <summary>Both ends on a bridge span.</summary>
            public bool Bridge { get => Get(SegBits.Bridge); set => Set(SegBits.Bridge, value); }
            /// <summary>In a road tunnel; <see cref="PortalA"/> / <see cref="PortalB"/>: that end is a portal.</summary>
            public bool Tunnel { get => Get(SegBits.Tunnel); set => Set(SegBits.Tunnel, value); }
            public bool PortalA { get => Get(SegBits.PortalA); set => Set(SegBits.PortalA, value); }
            public bool PortalB { get => Get(SegBits.PortalB); set => Set(SegBits.PortalB, value); }
            /// <summary>A / B is a way's end (<see cref="RoadSample.WayEnd"/>): a point past it is not on this road's surface (<see cref="Nearest(Utm33, double, RoadLayer, long, out RoadHit)"/>).</summary>
            public bool EndA { get => Get(SegBits.EndA); set => Set(SegBits.EndA, value); }
            public bool EndB { get => Get(SegBits.EndB); set => Set(SegBits.EndB, value); }
            /// <summary>A / B ends its run but not the way (the way goes on in another run: a width or surface change, a tile's edge). A point past
            /// it is the next run's, not this one's: no flat-band head start for the end there either (owner 2026-12-14, "bumps in the middle of
            /// roads": past a width change the wider run's end won over the narrower run's carriageway at the outer wheel track and held the car
            /// at the end's height for 3 m, then dropped it by the grade times that, 34 cm on a 9 % hill).</summary>
            public bool RunA { get => Get(SegBits.RunA); set => Set(SegBits.RunA, value); }
            public bool RunB { get => Get(SegBits.RunB); set => Set(SegBits.RunB, value); }
            /// <summary>"Past" a run's end means more than this beyond it (m): on the joint itself (within float rounding of world positions)
            /// both runs keep the head start, or the segment before the joint, 5 m back, won there by its own.</summary>
            public const double RunPast = 0.05;
            /// <summary>In a tube: metres to its nearest portal at A and B (<see cref="RoadSample.Depth"/>).</summary>
            public float Da, Db;
            /// <summary>The road body it is carved with (Core/RoadBody): <see cref="RoadBody.Body"/> and the sides that may have a ditch (a rural
            /// road, not the inside of a roundabout); 0 on decks and in tunnels. <see cref="BodyFlags"/> adds the switch, bridges and portals.</summary>
            public uint Body;
            /// <summary><see cref="BodyFlags"/> as last worked out, and the graph <see cref="Version"/> / ditch switch it was worked out for
            /// (-1: not yet, set when the segment is made).</summary>
            public uint BodyNow; public int BodyAt;
        }

        // The segments: chunks of SegChunk values (no array as large as all of them, no doubling slack), slots of removed tiles reused.
        const int SegChunkBits = 12, SegChunk = 1 << SegChunkBits;
        readonly List<Seg[]> segChunks = new List<Seg[]>();
        readonly Stack<int> freeSegs = new Stack<int>();
        int segSlots;
        ref Seg SegAt(int h) => ref segChunks[h >> SegChunkBits][h & (SegChunk - 1)];
        int NewSeg(in Seg seg)
        {
            int h;
            if (freeSegs.Count > 0) h = freeSegs.Pop();
            else { h = segSlots++; if ((h >> SegChunkBits) >= segChunks.Count) segChunks.Add(new Seg[SegChunk]); }
            SegAt(h) = seg;
            return h;
        }
        /// <summary>A way's graded line as the surveys read it (by reflection): its pieces of the networks held, end to end.</summary>
        sealed class GradedWay
        {
            public List<double2> Points; public double[] Heights; public bool[] Covered, Bridge, Pier;
            public TunnelKind Tunnel;
            /// <summary>The OSM nodes of the way (node key, sample) as registered in <see cref="nodeWays"/>.</summary>
            public List<(long node, int sample)> Nodes;
        }
        /// <summary>Every graded way's OSM nodes: node key → (way, sample of <see cref="graded"/>). A view for the surveys.</summary>
        readonly Dictionary<long, List<(long way, int sample)>> nodeWays = new Dictionary<long, List<(long, int)>>(LongKeys.Comparer);
        readonly Dictionary<long, GradedWay> graded = new Dictionary<long, GradedWay>(LongKeys.Comparer);

        /// <summary>What the graph holds, for <c>&amp;memlog</c> (GameController.MemLog.cs; iPhone memory 2026-12-16).</summary>
        public string MemStats()
        {
            long gs = 0; foreach (var g in graded.Values) gs += g.Points?.Count ?? 0;
            long segs = 0; foreach (var l in buckets.Values) segs += l.Count;
            long tileSegs = 0; foreach (var l in byTile.Values) tileSegs += l.Count;
            long inWays = 0, inNodes = 0; foreach (var i in inputs.Values) if (i.data != null) { inWays += i.data.Ways.Count; foreach (var w in i.data.Ways) inNodes += w.Nodes.Count; }
            long pieces = 0, samples = 0; foreach (var n in networks.Values) { pieces += n.Pieces.Count; foreach (var p in n.Pieces) samples += p.Points?.Count ?? 0; }
            long nodeRefs = 0; foreach (var l in nodeWays.Values) nodeRefs += l.Count;
            return $"graded {graded.Count}/{gs} segs {segs} byTile {tileSegs} inputs {inputs.Count} ({inWays} ways {inNodes} nodes) nets {networks.Count} ({pieces} pieces {samples} samples) nodeWays {nodeRefs} links {links.Count} pieceWays {piecesByWay.Count} patches {patchesByTile.Count}";
        }

        /// <summary>Segment handles (<see cref="SegAt"/>) by the 48 m bucket of their middle.</summary>
        readonly Dictionary<long, List<int>> buckets = new Dictionary<long, List<int>>(LongKeys.Comparer);
        /// <summary>
        /// The bridge and the tunnel segments again, in the same buckets: every ground height (TileWorld.HeightAt) asks for the deck
        /// and the tunnel nearby, and those scans walked every road segment of the buckets for the few that are one (~3 of its 5
        /// bucket scans; HeightAt was ~24 µs in a town in the editor, ~90 calls a frame).
        /// </summary>
        readonly Dictionary<long, List<int>> deckBuckets = new Dictionary<long, List<int>>(LongKeys.Comparer), tunnelBuckets = new Dictionary<long, List<int>>(LongKeys.Comparer), lowBuckets = new Dictionary<long, List<int>>(LongKeys.Comparer);
        /// <summary>Each tile's segment handles (their bucket is worked out again from the ends).</summary>
        readonly Dictionary<TileKey, List<int>> byTile = new Dictionary<TileKey, List<int>>();
        /// <summary>What each tile was set with (the surveys read its data).</summary>
        readonly Dictionary<TileKey, (RoadGraphData data, Func<Utm33, float> ground, IReadOnlyList<RoadSurfaceLine> surfaces, Func<double2, bool> wet)> inputs
            = new Dictionary<TileKey, (RoadGraphData, Func<Utm33, float>, IReadOnlyList<RoadSurfaceLine>, Func<double2, bool>)>();

        // Region networks: built once per region, used by the tiles that touch it, a few kept after the last one goes.
        readonly Dictionary<RegionKey, RoadNetwork> networks = new Dictionary<RegionKey, RoadNetwork>();
        readonly Dictionary<RegionKey, System.Collections.IEnumerator> pendingNetworks = new Dictionary<RegionKey, System.Collections.IEnumerator>();
        readonly Dictionary<RegionKey, int> networkUse = new Dictionary<RegionKey, int>();
        readonly List<RegionKey> idleNetworks = new List<RegionKey>();
        readonly Dictionary<TileKey, List<RegionKey>> regionsByTile = new Dictionary<TileKey, List<RegionKey>>();
        readonly Dictionary<long, List<NetPiece>> piecesByWay = new Dictionary<long, List<NetPiece>>(LongKeys.Comparer);
        /// <summary>Networks no tile uses that are kept (rebuilding one gives the same network: they are a cache).</summary>
        public const int KeepNetworks = 6;
        /// <summary>Idle networks kept: <see cref="KeepNetworks"/>, 0 under the phone memory budget (GameController.PhoneBudget.cs).</summary>
        public int KeepIdle = KeepNetworks;
        /// <summary>False on phones (2026-12-27): a built tile holds no network, <see cref="KeepIdle"/> in all are kept and the farthest from <see cref="Focus"/> go
        /// first. Held by every live tile there were 23 in central Oslo, some of them behind the car, and one just left behind was built again on turning round.</summary>
        public bool HoldBuilt = true;
        /// <summary>A little ahead of the car: the next tiles are built there.</summary>
        public Utm33 Focus;
        /// <summary>The ways a tile was set with (their tags), and how many tiles have each: what is asked about a way whose network is gone.</summary>
        readonly Dictionary<long, (RoadWay way, int tiles)> wayOf = new Dictionary<long, (RoadWay, int)>(LongKeys.Comparer);
        readonly Dictionary<TileKey, List<long>> waysByTile = new Dictionary<TileKey, List<long>>();
        RoadWay WayOf(long way) => piecesByWay.TryGetValue(way, out var l) && l.Count > 0 ? l[0].Raw : wayOf.TryGetValue(way, out var w) ? w.way : null;

        /// <summary>The regions whose networks a tile's runs come from: those its padded box touches (1, 2 or 4).</summary>
        public static List<RegionKey> RegionsFor(TileKey key)
        {
            var b = key.Bounds;
            return RegionKey.Touching(b.MinE - TilePad, b.MinN - TilePad, b.MaxE + TilePad, b.MaxN + TilePad);
        }

        public bool HasNetwork(RegionKey r) => networks.ContainsKey(r);

        /// <summary>
        /// Hold the networks of the tile's regions (built or not) from now until <see cref="RemoveTile"/>: the caller is about to
        /// build them from the regions' answers and set the tile. Unheld networks are a cache that the next build may trim.
        /// </summary>
        public void HoldRegions(TileKey key)
        {
            if (regionsByTile.ContainsKey(key)) return;
            var regions = RegionsFor(key);
            Hold(regions);
            regionsByTile[key] = regions;
        }

        void Hold(List<RegionKey> regions)
        {
            foreach (var r in regions)
            {
                networkUse[r] = networkUse.TryGetValue(r, out var u) ? u + 1 : 1;
                idleNetworks.Remove(r);
            }
        }
        // ---- Strips (phones, 2026-12-28) ----
        // A tile's runs reach 60 m past it, into eight neighbour regions of 2 km. Each was worked out whole for that: nine networks for one tile, 4 s of the start in Oslo. A neighbour nobody has
        // built yet gives only a strip now (RoadNetwork.StripM: the same heights for a sixth of the work), held until the tile's runs are cut; its whole network is built when its own tile is.

        /// <summary>On with road regions of one tile (GameController.PhoneBudget.cs); <c>&amp;strips=0</c> in a link compares.</summary>
        public static bool Strips = false;
        readonly Dictionary<(TileKey t, RegionKey r), RoadNetwork> strips = new Dictionary<(TileKey, RegionKey), RoadNetwork>();
        readonly Dictionary<(TileKey t, RegionKey r), System.Collections.IEnumerator> pendingStrips = new Dictionary<(TileKey, RegionKey), System.Collections.IEnumerator>();
        /// <summary>Only a strip of the region is needed for the tile: it is a neighbour's, and its network is not there.</summary>
        public bool StripFor(TileKey t, RegionKey r) => Strips && RoadNetwork.RegionTiles == 1 && !(r.I == t.I && r.J == t.J) && !networks.ContainsKey(r);
        public bool HasStrip(TileKey t, RegionKey r) => strips.ContainsKey((t, r));
        public RoadNetwork StripOf(TileKey t, RegionKey r) => strips.TryGetValue((t, r), out var n) ? n : null;

        /// <summary>As <see cref="EnsureNetworkSteps"/>, the strip of region <paramref name="r"/> along tile <paramref name="t"/>.</summary>
        public System.Collections.IEnumerator EnsureStripSteps(TileKey t, RegionKey r, Func<RoadGraphData> data, Func<Utm33, float> ground, Func<double2, bool> wet, IReadOnlyList<RoadWay> tubeContext = null, SharedTubes shared = null)
        {
            var b = t.Bounds; const double m = TilePad + RoadNetwork.StripM; var near = new Bounds25833(b.MinE - m, b.MinN - m, b.MaxE + m, b.MaxN + m);
            while (!strips.ContainsKey((t, r)) && !networks.ContainsKey(r))
            {
                if (!pendingStrips.TryGetValue((t, r), out var s))
                    pendingStrips[(t, r)] = s = RoadNetwork.BuildSteps(r, data(), ground, wet, n => { n.NodeCount = null; strips[(t, r)] = n; }, tubeContext: tubeContext, shared: shared, near: near);
                if (!s.MoveNext()) { pendingStrips.Remove((t, r)); yield break; }
                if (!strips.ContainsKey((t, r))) yield return null;
            }
            pendingStrips.Remove((t, r));
        }

        void DropStrips(TileKey t)
        {
            if (strips.Count + pendingStrips.Count > 0) foreach (var r in RegionsFor(t)) { strips.Remove((t, r)); pendingStrips.Remove((t, r)); }
        }

        public RoadNetwork NetworkOf(RegionKey r) => networks.TryGetValue(r, out var n) ? n : null;

        /// <summary>
        /// The coarse tiles whose natural ground a region's network reads: the region's 3 × 3, the ring around it (border pins look
        /// <see cref="RoadNetwork.PinWindow"/> m across, tube portals and decks a little further) and every tile a tube or a tagged
        /// bridge of the region passes (their profiles are worked out over the whole way).
        /// </summary>
        public static List<TileKey> GroundTilesFor(RegionKey r, RoadGraphData data, IReadOnlyList<RoadWay> tubeContext = null)
        {
            var set = new HashSet<TileKey>();
            int t = RoadNetwork.RegionTiles;
            for (int j = r.J * t - 1; j <= r.J * t + t; j++) for (int i = r.I * t - 1; i <= r.I * t + t; i++) set.Add(new TileKey(TileKind.Coarse, i, j));
            var ways = new List<(RoadWay w, bool context)>();
            if (data?.Ways != null) foreach (var w in data.Ways) ways.Add((w, false));
            if (tubeContext != null) foreach (var w in tubeContext) if (Tunnels.KindOf(w.Tags) == TunnelKind.Tube) ways.Add((w, true));   // tubes this region's tubes go on into
            {
                var rb = r.Bounds;
                foreach (var (w, context) in ways)
                {
                    if (w.Nodes == null || w.Nodes.Count < 2 || ProfileGrader.LaneSpecFor(w.Tags) == null) continue;
                    if (Tunnels.KindOf(w.Tags) != TunnelKind.Tube && !Bridges.IsBridgeTag(w.Tags)) continue;
                    bool inside = context;
                    for (int i = 0; !inside && i + 1 < w.Nodes.Count; i++)
                        inside = Crosses(new double2(w.Nodes[i].E, w.Nodes[i].N), new double2(w.Nodes[i + 1].E, w.Nodes[i + 1].N), rb.MinE, rb.MinN, rb.MaxE, rb.MaxN);
                    if (!inside) continue;
                    TilesAlong(w, set);
                }
            }
            var list = new List<TileKey>(set);
            list.Sort((a, b) => a.J != b.J ? a.J.CompareTo(b.J) : a.I.CompareTo(b.I));
            return list;
        }

        /// <summary>The coarse tiles a way passes, 40 m to either side.</summary>
        internal static void TilesAlong(RoadWay w, HashSet<TileKey> set)
        {
            for (int i = 0; i + 1 < w.Nodes.Count; i++)
            {
                var a = new double2(w.Nodes[i].E, w.Nodes[i].N); var b = new double2(w.Nodes[i + 1].E, w.Nodes[i + 1].N);
                int steps = (int)math.ceil(math.distance(a, b) / 250) + 1;
                for (int k = 0; k <= steps; k++)
                {
                    var p = math.lerp(a, b, k / (double)steps);
                    for (int dj = -1; dj <= 1; dj++) for (int di = -1; di <= 1; di++) set.Add(TileKey.At(TileKind.Coarse, new Utm33(p.x + di * 40, p.y + dj * 40)));
                }
            }
        }

        /// <summary>
        /// Build the region's network (<see cref="RoadNetwork.BuildSteps"/>) unless it is there; steps until it is. Several callers
        /// may step the same build (one per region); a build left half-way is picked up by the next caller.
        /// <paramref name="data"/> is asked for only when the build starts: the region's whole answer.
        /// </summary>
        public System.Collections.IEnumerator EnsureNetworkSteps(RegionKey r, Func<RoadGraphData> data, Func<Utm33, float> ground, Func<double2, bool> wet, IReadOnlyList<RoadWay> tubeContext = null, SharedTubes shared = null)
        {
            while (!networks.ContainsKey(r))
            {
                if (!pendingNetworks.TryGetValue(r, out var b)) pendingNetworks[r] = b = RoadNetwork.BuildSteps(r, data(), ground, wet, AddNetwork, tubeContext: tubeContext, shared: shared);
                if (!b.MoveNext()) { pendingNetworks.Remove(r); yield break; }
                if (!networks.ContainsKey(r)) yield return null;
            }
        }

        void AddNetwork(RoadNetwork net)
        {
            pendingNetworks.Remove(net.Key);
            networks[net.Key] = net;
            if (!networkUse.ContainsKey(net.Key)) { networkUse[net.Key] = 0; idleNetworks.Add(net.Key); }
            var ids = new HashSet<long>(LongKeys.Comparer);
            foreach (var pc in net.Pieces)
            {
                if (!piecesByWay.TryGetValue(pc.Way, out var l)) piecesByWay[pc.Way] = l = new List<NetPiece>(1);
                l.Add(pc); ids.Add(pc.Way);
            }
            foreach (var id in ids) RefreshView(id);
            TrimNetworks();
        }

        void RemoveNetwork(RegionKey r)
        {
            if (!networks.TryGetValue(r, out var net)) return;
            networks.Remove(r); networkUse.Remove(r); idleNetworks.Remove(r);
            var ids = new HashSet<long>(LongKeys.Comparer);
            foreach (var pc in net.Pieces)
                if (piecesByWay.TryGetValue(pc.Way, out var l)) { l.Remove(pc); if (l.Count == 0) piecesByWay.Remove(pc.Way); ids.Add(pc.Way); }
            foreach (var id in ids) RefreshView(id);
        }

        /// <summary>Forget the oldest networks no tile uses beyond <see cref="KeepNetworks"/> (phones: the farthest, <see cref="HoldBuilt"/>).</summary>
        void TrimNetworks()
        {
            while (!HoldBuilt && networks.Count > KeepIdle && idleNetworks.Count > 0)
            {
                int far = 0; double most = -1;
                for (int i = 0; i < idleNetworks.Count; i++)
                {
                    var b = idleNetworks[i].Bounds; double e = (b.MinE + b.MaxE) / 2 - Focus.E, n = (b.MinN + b.MaxN) / 2 - Focus.N, d = e * e + n * n;
                    if (d > most) { most = d; far = i; }
                }
                RemoveNetwork(idleNetworks[far]);
            }
            if (!HoldBuilt) return;
            while (idleNetworks.Count > KeepIdle) RemoveNetwork(idleNetworks[0]);
        }

        /// <summary>The way's <see cref="graded"/> view and <see cref="nodeWays"/> entries from its pieces in the networks held.</summary>
        void RefreshView(long id)
        {
            if (graded.TryGetValue(id, out var old) && old.Nodes != null)
                foreach (var (node, _) in old.Nodes)
                    if (nodeWays.TryGetValue(node, out var nl)) { nl.RemoveAll(e => e.way == id); if (nl.Count == 0) nodeWays.Remove(node); }
            graded.Remove(id);
            if (!piecesByWay.TryGetValue(id, out var pieces) || pieces.Count == 0) return;
            pieces.Sort((a, b) => a.Part.CompareTo(b.Part));
            // Only the editor's surveys and tests read this view (by reflection): the player keeps no second copy of every graded
            // way and its node index (~60 MB at the Oslo start; iPhone 2026-12-17).
            if (!UnityEngine.Application.isEditor) return;
            var g = new GradedWay { Points = new List<double2>(), Nodes = new List<(long, int)>(), Tunnel = pieces[0].Tunnel };
            var h = new List<double>(); var cov = new List<bool>(); var br = new List<bool>(); var pr = new List<bool>();
            foreach (var pc in pieces)
            {
                int skip = g.Points.Count > 0 && math.distancesq(g.Points[g.Points.Count - 1], pc.Points[0]) < 1e-6 ? 1 : 0;
                int offset = g.Points.Count - skip;
                for (int i = skip; i < pc.Points.Count; i++) { g.Points.Add(pc.Points[i]); h.Add(pc.Heights[i]); cov.Add(pc.Covered[i]); br.Add(pc.Bridge[i]); pr.Add(pc.Pier[i]); }
                foreach (var (node, smp) in pc.Nodes) if (smp >= skip || offset + smp >= 0) g.Nodes.Add((node, offset + smp));
            }
            g.Heights = h.ToArray(); g.Covered = cov.ToArray(); g.Bridge = br.ToArray(); g.Pier = pr.ToArray();
            graded[id] = g;
            foreach (var (node, smp) in g.Nodes)
            {
                if (!nodeWays.TryGetValue(node, out var list)) nodeWays[node] = list = new List<(long, int)>(2);
                list.Add((id, smp));
            }
        }

        // Junction graph (RoadLink): node key → outgoing links; links shared by overlapping tiles are ref-counted.
        readonly Dictionary<long, List<RoadLink>> links = new Dictionary<long, List<RoadLink>>(LongKeys.Comparer);
        readonly Dictionary<long, Utm33> nodes = new Dictionary<long, Utm33>(LongKeys.Comparer);
        readonly Dictionary<long, (RoadLink fwd, RoadLink back, int refs)> linkRefs = new Dictionary<long, (RoadLink, RoadLink, int)>(LongKeys.Comparer);
        readonly Dictionary<TileKey, List<long>> linksByTile = new Dictionary<TileKey, List<long>>();
        readonly Dictionary<TileKey, SurfaceStats> surfaceByTile = new Dictionary<TileKey, SurfaceStats>();

        // StageRoute-compatible fields (roads.js RoadNetwork constructor).
        public string Name = "Free drive";
        public bool Free = true;
        public string Source = "osm";
        public float RoadWidth = 3.0f;          // default half width when no road is near
        public float Length = 0;
        public Utm33 Spawn;
        public float SpawnYaw;
        public int SegmentCount { get; private set; }
        /// <summary>Changes whenever segments are added or removed (<see cref="PointsNear"/>'s answer may have changed).</summary>
        public int Version { get; private set; }
        public double CellSize => Cell;
        /// <summary>The widest carriageway half width registered so far (the reach of "is another road's surface here" searches).</summary>
        float maxHalf = 5.25f;
        public int BridgeSegmentCount { get; private set; }
        public int TunnelSegmentCount { get; private set; }
        /// <summary>ISunkenRoads: on the ground and under <see cref="DryTubes.LowRoad"/>.</summary>
        public int LowSegmentCount { get; private set; }
        static bool Sunken(in Seg s) => !s.Bridge && !s.Tunnel && math.min(s.Ya, s.Yb) < DryTubes.LowRoad;

        static long Key(int bx, int bz) => ((long)bx << 32) ^ (uint)bz;

        static void AddTo(Dictionary<long, List<int>> index, long bk, int seg)
        {
            if (!index.TryGetValue(bk, out var list)) index[bk] = list = new List<int>();
            list.Add(seg);
        }

        static void RemoveFrom(Dictionary<long, List<int>> index, long bk, int seg)
        {
            if (!index.TryGetValue(bk, out var list)) return;
            list.Remove(seg);
            if (list.Count == 0) index.Remove(bk);
        }
        static long BucketOf(double2 p) => Key((int)math.floor(p.x / Cell), (int)math.floor(p.y / Cell));
        /// <summary>Node identity: the coordinate to the centimetre, so ways that share an OSM node share the key.</summary>
        public static long NodeKey(Utm33 p) => ((long)math.round(p.E * 100) << 32) ^ (uint)(long)math.round(p.N * 100);
        static long LinkKey(long from, long to) => unchecked((long)((ulong)from * 0x9E3779B97F4A7C15UL)) ^ to;

        /// <summary>RoadWalk's road class: 0 motorway/trunk … 4 minor roads, 5 tracks; a <c>*_link</c> is its road's class. A pedestrian street
        /// ranks with the tracks: under every street it meets (the street runs through the junction, the pedestrian street is its side arm).</summary>
        public static byte ClassOf(string kind)
        {
            switch (kind)
            {
                case "motorway": case "trunk": case "motorway_link": case "trunk_link": return 0;
                case "primary": case "primary_link": return 1;
                case "secondary": case "secondary_link": return 2;
                case "tertiary": case "tertiary_link": return 3;
                case "track": case "pedestrian": return 5;
                default: return 4;
            }
        }

        /// <summary>Never part of a stage: motorways and their ramps, private roads (RoadWalk skips Barred links), and the streets closed to cars:
        /// pedestrian streets, busways, race tracks and roads where motor vehicles may not go (<c>motor_vehicle|motorcar|vehicle = no|private</c>: bus and
        /// taxi streets). All are drawn and can be driven in free drive (tasks/road_types_20261211.md). Tunnels are drawn and driven now: allowed.</summary>
        public static bool IsBarred(Dictionary<string, string> tags)
        {
            if (tags == null) return false;
            if (tags.TryGetValue("access", out var a) && (a == "private" || a == "no")) return true;
            if (tags.TryGetValue("motorroad", out var m) && m == "yes") return true;
            foreach (var key in ClosedToCarsKeys)
                if (tags.TryGetValue(key, out var v) && (v == "no" || v == "private")) return true;
            return tags.TryGetValue("highway", out var k) && (k == "motorway" || k == "trunk" || k == "motorway_link" || k == "trunk_link" || k == "pedestrian" || k == "busway" || k == "raceway");
        }

        static readonly string[] ClosedToCarsKeys = { "motor_vehicle", "motorcar", "vehicle" };

        /// <summary>Who may drive a way (<see cref="RoadAccess"/>), beside <see cref="IsBarred"/>: closed to cars with buses allowed is PsvOnly (a
        /// busway, a bus street), private is Private, pedestrian streets, race tracks and other roads closed to cars are Closed, motorways, trunks,
        /// their ramps and motor roads are Motorway.</summary>
        public static RoadAccess AccessOf(Dictionary<string, string> tags)
        {
            if (tags == null) return RoadAccess.Public;
            tags.TryGetValue("highway", out var k);
            bool Yes(string key) => tags.TryGetValue(key, out var v) && (v == "yes" || v == "designated" || v == "permissive");
            bool bus = Yes("bus") || Yes("psv");
            if (k == "busway") return RoadAccess.PsvOnly;
            if (k == "pedestrian" || k == "raceway") return RoadAccess.Closed;
            bool priv = false, no = false;
            if (tags.TryGetValue("access", out var a)) { priv |= a == "private"; no |= a == "no"; }
            foreach (var key in ClosedToCarsKeys)
                if (tags.TryGetValue(key, out var v)) { priv |= v == "private"; no |= v == "no"; }
            if (no || priv) return bus ? RoadAccess.PsvOnly : priv ? RoadAccess.Private : RoadAccess.Closed;
            if (k == "motorway" || k == "trunk" || k == "motorway_link" || k == "trunk_link" || tags.TryGetValue("motorroad", out var m) && m == "yes") return RoadAccess.Motorway;
            return RoadAccess.Public;
        }

        /// <summary>A lane of its own for buses and trams: <c>highway=busway</c>, or as OSM also has it a service way closed to cars but not to buses
        /// (Henrik Ibsens gate, 682896323: retagged so in 2026; at the street's 18 m it lay a metre high over both carriageways, the car sunk under it).</summary>
        public static bool BusLane(Dictionary<string, string> tags)
            => tags != null && tags.TryGetValue("highway", out var k) && (k == "busway" || k == "service" && AccessOf(tags) == RoadAccess.PsvOnly);

        /// <summary>A way's one-way for traffic: <see cref="OnewayOf"/>, a ring along the way, and a motorway one-way unless tagged <c>oneway=no</c>.</summary>
        public static int TrafficOnewayOf(RoadWay way, bool ring)
        {
            if (ring) return 1;
            int o = OnewayOf(way);
            return o == 0 && way.Kind == "motorway" && way.Tag("oneway") != "no" ? 1 : o;
        }

        /// <summary>The box to ask NVDB for a tile's surfaces: the padded tile plus the match distance, so every ribbon sample sees its polyline.</summary>
        public static Bounds25833 SurfaceQueryBounds(TileKey key)
        {
            var b = key.Bounds; double pad = TilePad + SurfaceMaxDist;
            return new Bounds25833(b.MinE - pad, b.MinN - pad, b.MaxE + pad, b.MaxN + pad);
        }

        /// <summary>The material split and its sources for a registered tile (default when unknown), for the overlay log.</summary>
        public SurfaceStats SurfaceStatsFor(TileKey key) => surfaceByTile.TryGetValue(key, out var st) ? st : default;

        /// <summary>
        /// Register a tile's roads: its runs inside the padded tile (for the ribbon mesh) cut from the networks of the regions the
        /// padded tile touches (<see cref="RegionsFor"/>), so overlapping copies agree exactly whatever the load order.
        /// <paramref name="surfaces"/> (NVDB Vegdekke and Vegbredde, optional) sets the material and the width per 5 m sample: the
        /// nearest polyline within <see cref="SurfaceMaxDist"/> wins, else the OSM tag / road class (<see cref="ProfileGrader.IsPaved"/>); a small road without a tag may be marked as gravel (<see cref="DeadEnds"/>).
        /// A run is cut where the material or the width changes (the pieces share the boundary sample), so each RoadPolyline, its
        /// segments and its links have one material. A region without a network yet gets one built from <paramref name="data"/>,
        /// <paramref name="ground"/> and <paramref name="wet"/> (tests, and the game when a region's answer is missing): the data must
        /// then hold every way of that region, as a region answer does.
        /// </summary>
        /// <summary>The NVDB surface answer a tile was graded with (null: none).</summary>
        public IReadOnlyList<RoadSurfaceLine> SurfacesFor(TileKey key) => inputs.TryGetValue(key, out var i) ? i.surfaces : null;

        /// <summary>Lets go of them: the tile's roads and barriers are drawn.</summary>
        public void ForgetSurfaces(TileKey key) { if (inputs.TryGetValue(key, out var i)) inputs[key] = (i.data, i.ground, null, i.wet); }

        public List<RoadPolyline> SetTile(TileKey key, RoadGraphData data, Func<Utm33, float> ground, IReadOnlyList<RoadSurfaceLine> surfaces = null, Func<double2, bool> wet = null)
        {
            var lines = new List<RoadPolyline>();
            var steps = SetTileSteps(lines, key, data, ground, surfaces, wet);
            while (steps.MoveNext()) { }
            return lines;
        }

        /// <summary>
        /// <see cref="SetTile"/> in steps: it pauses between pieces whenever the frame's streaming budget is spent
        /// (<see cref="WorkBudget"/>). The tile is registered from the start, so <see cref="RemoveTile"/> in between removes what is
        /// in; the caller then stops stepping. Runs go into <paramref name="lines"/>.
        /// </summary>
        public System.Collections.IEnumerator SetTileSteps(List<RoadPolyline> lines, TileKey key, RoadGraphData data, Func<Utm33, float> ground, IReadOnlyList<RoadSurfaceLine> surfaces = null, Func<double2, bool> wet = null)
        {
            // Hold the tile's regions before letting go of its previous set-up: a network nobody holds may be trimmed by the next
            // build, and a network rebuilt from one tile's ways misses the rest of its region (roads cut off at the border).
            var regions = RegionsFor(key);
            Hold(regions);
            Dictionary<RegionKey, RoadNetwork> only = null; foreach (var r in regions) if (strips.TryGetValue((key, r), out var strip)) (only ??= new Dictionary<RegionKey, RoadNetwork>())[r] = strip;
            RemoveTile(key);
            regionsByTile[key] = regions;
            inputs[key] = (data, ground, surfaces, wet);
            if (data == null || data.Ways == null) { complete.Add(key); yield break; }
            foreach (var r in regions)
                for (var ens = only != null && only.ContainsKey(r) ? new object[0].GetEnumerator() : EnsureNetworkSteps(r, () => data, ground, wet); ens.MoveNext();)
                {
                    yield return null;
                    if (!inputs.ContainsKey(key)) yield break;   // removed meanwhile
                }
            if (!inputs.ContainsKey(key)) yield break;
            var surfaceIndex = surfaces != null && surfaces.Count > 0 ? new RoadSurfaceIndex(surfaces) : null;
            var widthIndex = surfaces != null && surfaces.Count > 0 ? new RoadWidthIndex(surfaces) : null;
            if (widthIndex != null && widthIndex.Count == 0) widthIndex = null;
            var stats = new SurfaceStats { NvdbLines = (surfaces?.Count ?? 0) - (widthIndex?.Count ?? 0), WidthLines = widthIndex?.Count ?? 0 };
            var b = key.Bounds;
            double minE = b.MinE - TilePad, maxE = b.MaxE + TilePad, minN = b.MinN - TilePad, maxN = b.MaxN + TilePad;
            bool Inside(double2 p) => p.x >= minE && p.x <= maxE && p.y >= minN && p.y <= maxN;
            var owned = new List<int>();
            var tileLinks = new List<long>();
            byTile[key] = owned;
            linksByTile[key] = tileLinks;
            surfaceByTile[key] = stats;
            // The pieces in the padded tile; a way's pieces that meet at a region border are drawn as one line (one run, as before).
            var byWay = new Dictionary<long, List<NetPiece>>(LongKeys.Comparer);
            var wayOrder = new List<long>();
            foreach (var r in regions)
            {
                if (!networks.TryGetValue(r, out var net) && (only == null || !only.TryGetValue(r, out net))) continue;
                foreach (var pc in net.Pieces)
                {
                    if (pc.Max.x < minE || pc.Min.x > maxE || pc.Max.y < minN || pc.Min.y > maxN) continue;
                    bool any = false;
                    foreach (var p in pc.Points) if (Inside(p)) { any = true; break; }
                    if (!any) continue;
                    if (!byWay.TryGetValue(pc.Way, out var wl)) { byWay[pc.Way] = wl = new List<NetPiece>(1); wayOrder.Add(pc.Way); }
                    wl.Add(pc);
                }
            }
            if (!HoldBuilt)
            {
                waysByTile[key] = wayOrder;
                foreach (var id in wayOrder) wayOf[id] = wayOf.TryGetValue(id, out var wt) ? (wt.way, wt.tiles + 1) : (byWay[id][0].Raw, 1);
            }
            var groups = new List<List<NetPiece>>();
            foreach (var id in wayOrder)
            {
                var wl = byWay[id];
                wl.Sort((a, c) => a.Part.CompareTo(c.Part));
                for (int i = 0; i < wl.Count; i++)
                {
                    bool joins = i > 0 && wl[i].Part == wl[i - 1].Part + 1 && math.distancesq(wl[i - 1].Points[wl[i - 1].Points.Count - 1], wl[i].Points[0]) < 1e-6;
                    if (joins) groups[groups.Count - 1].Add(wl[i]); else groups.Add(new List<NetPiece> { wl[i] });
                }
            }
            // Both-ways NVDB width lines with one-way ways running both ways along them: each of those ways is one half (RoadWidths.SplitLines);
            // a roundabout's ring is no half of the road it meets (Østensjøveien's ring at Jernbaneveien, Oslo, halved in the 2026-12-19 A/B).
            var onewayPts = new List<(long, IReadOnlyList<double2>)>();
            if (widthIndex != null)
                foreach (var group in groups) foreach (var pc in group) if (RoadWidths.IsOneway(pc.Raw.Tags) && !IsRoundabout(pc.Raw)) onewayPts.Add((pc.Way, pc.Points));
            var splitLines = RoadWidths.SplitLines(onewayPts, widthIndex);
            RoadWidths.StreetPoints streets = null;
            bool Street(double2 p, double2 dir)
            {
                if (streets == null)
                {
                    streets = new RoadWidths.StreetPoints();
                    foreach (var group in groups) foreach (var pc in group) if (pc.Raw.Kind != "service" && pc.Raw.Kind != "track" && pc.Raw.Kind != "busway" && pc.Raw.Kind != "pedestrian") streets.Add(pc.Points);
                }
                return streets.Beside(p, dir);
            }
            var beside = new TubeWalls.Pieces();
            foreach (var group in groups)
                foreach (var pc in group)
                    for (int i = 0; pc.Tunnel == TunnelKind.Tube && pc.Heights != null && i + 1 < pc.Points.Count; i++) beside.Add(pc.Way, pc.Points[i], pc.Heights[i], pc.Points[i + 1], pc.Heights[i + 1]);
            // The open roads, with their own class's width: a registered width may not reach over or under the lanes of one on another level (LeaveLevels).
            var open = new TubeWalls.Pieces();
            if (widthIndex != null && RoomForLevels)
                foreach (var group in groups)
                    foreach (var pc in group)
                    {
                        if (pc.Tunnel == TunnelKind.Tube || pc.Heights == null) continue; float half = LaneSpec.OfWidth(RoadWidths.Quantize(RoadWidths.OfTags(pc.Raw.Tags, out _))).Half;
                        for (int i = 0; i + 1 < pc.Points.Count; i++) open.Add(pc.Way, pc.Points[i], pc.Heights[i], pc.Points[i + 1], pc.Heights[i + 1], half);
                    }
            // How wide each may be at its ends for that, so that the way it goes on as narrows towards it.
            var levelEnds = new Dictionary<long, List<(long way, string kind, double2 dir, double width)>>(LongKeys.Comparer);
            if (open.Count > 0)
                foreach (var group in groups)
                    for (int e = 0; e < 2; e++)
                    {
                        var pc = e == 0 ? group[0] : group[group.Count - 1]; if (pc.Tunnel == TunnelKind.Tube || pc.Heights == null || !(e == 0 ? pc.StartsWayEnd : pc.EndsWayEnd)) continue;
                        var room = LevelRoom(pc, RoadWidths.Quantize(RoadWidths.OfTags(pc.Raw.Tags, out _)), open); double most = double.PositiveInfinity; float s0 = pc.S[e == 0 ? 0 : pc.Points.Count - 1];
                        for (int i = 0; i < room.Length; i++) most = math.min(most, room[i] + 2 * LevelTaper * math.abs(pc.S[i] - s0));
                        if (most > 2 * RoadConstants.MaxHalf) continue;
                        long node = NodeKey(pc.Raw.Nodes[e == 0 ? 0 : pc.Raw.Nodes.Count - 1]); if (!levelEnds.TryGetValue(node, out var l)) levelEnds[node] = l = new List<(long, string, double2, double)>(2);
                        l.Add((pc.Way, pc.Raw.Kind, IntoWay(pc, e == 0), most));
                    }
            // The tubes' mouths: a road outside that is wider than the tube narrows to it before the portal (Mouth).
            var mouths = new Dictionary<long, (float paved, TubeShape tube)>(LongKeys.Comparer);
            // Where tube ways meet in the rock: each one's wall there, and which way it goes on (Onward).
            var tubeEnds = new Dictionary<long, List<(long way, double2 dir, float wall)>>(LongKeys.Comparer);
            foreach (var group in groups)
                for (int e = 0; e < 2; e++)
                {
                    var pc = e == 0 ? group[0] : group[group.Count - 1];
                    if (pc.Tunnel != TunnelKind.Tube || !TubeTags.Shapes || !(e == 0 ? pc.StartsWayEnd && pc.OpenStart == 0 : pc.EndsWayEnd && pc.OpenEnd == 0)) continue;
                    long node = NodeKey(e == 0 ? pc.Raw.Nodes[0] : pc.Raw.Nodes[pc.Raw.Nodes.Count - 1]);
                    var mouth = MouthOf(pc, e == 0 ? 0 : pc.Points.Count - 1, widthIndex, splitLines, beside);
                    if (e == 0 ? pc.JointStart : pc.JointEnd)
                    {
                        if (!tubeEnds.TryGetValue(node, out var l)) tubeEnds[node] = l = new List<(long, double2, float)>(2);
                        l.Add((pc.Way, IntoWay(pc, e == 0), mouth.tube.Half));
                    }
                    else if (!mouths.ContainsKey(node)) mouths[node] = mouth;
                }
            {
                foreach (var group in groups)
                {
                    long tr = FrameProbe.Start();
                    var pc = group.Count == 1 ? group[0] : Joined(group);
                    var way = pc.Raw;
                    var spec = pc.Spec;
                    int n = pc.Points.Count;
                    bool closed = NodeKey(way.Nodes[0]) == NodeKey(way.Nodes[way.Nodes.Count - 1]);
                    bool osmPaved = ProfileGrader.IsPaved(way.Tags);
                    var gravelMark = osmPaved ? DeadEnds.Of(way) : null;   // baked: a small road without a surface tag that is gravel
                    var fallback = way.Tags != null && way.Tags.TryGetValue("surface", out var st) && !string.IsNullOrEmpty(st) ? SurfaceSource.OsmTag : SurfaceSource.Default;
                    // A main road the map calls asphalt stays so where NVDB still has the gravel of before (some 36 km).
                    bool mainPaved = osmPaved && fallback == SurfaceSource.OsmTag && way.Tags.TryGetValue("highway", out var hw) && (hw.StartsWith("trunk") || hw.StartsWith("primary") || hw.StartsWith("secondary"));
                    var paved = new bool[n];
                    var source = new SurfaceSource[n];
                    for (int i = 0; i < n; i++)
                    {
                        var tangent = math.normalizesafe(pc.Points[math.min(i + 1, n - 1)] - pc.Points[math.max(i - 1, 0)]);
                        var measured = surfaceIndex?.Nearest(pc.Points[i], tangent, SurfaceMaxDist);
                        if (mainPaved && measured == Surface.Gravel) measured = null;
                        paved[i] = measured.HasValue ? measured.Value == Surface.Asphalt : osmPaved && !DeadEnds.At(gravelMark, pc.S[i]);
                        source[i] = measured.HasValue ? SurfaceSource.Nvdb : fallback;
                    }
                    AbsorbShortRuns(paved, MinSurfaceRun);
                    // The asphalt of the road it leaves runs on a little into a gravel road's mouth (drawn without kerb and lines of its own).
                    bool[] apron = null;
                    if (gravelMark != null) for (int i = 0; i < n; i++) if (!paved[i] && DeadEnds.InApron(gravelMark, pc.S[i])) { (apron ??= new bool[n])[i] = true; paved[i] = true; }
                    // The drawn width per sample (RoadWidths): NVDB where it registers one, else the way's OSM tag or norm width.
                    float ownWidth = RoadWidths.Quantize(RoadWidths.OfTags(way.Tags, out var ownWidthSource));
                    var widthSource = new WidthSource[n];
                    // A busway (bus and tram lanes) keeps its own width: NVDB registers the whole street's cross section on its line (Henrik Ibsens
                    // gate, Oslo: 18 m on the tram and bus lanes between the two carriageways, drawn over both; owner 2026-12-17).
                    var width = RoadWidths.PerSample(pc.Points, BuswayOwnWidth && way.Tag("highway") == "busway" ? null : widthIndex, ownWidth, ownWidthSource, RoadWidths.IsOneway(way.Tags), widthSource, most: BuswayOwnWidth ? RoadWidths.MostOf(way.Tags, ownWidth) : float.PositiveInfinity, street: Street, split: IsRoundabout(way) ? null : splitLines, reach: pc.Tunnel == TunnelKind.Tube ? RoadWidths.TubeReach : RoadWidthIndex.MaxDist);
                    LeaveRoom(pc, width, ownWidth, beside, 0);
                    AbsorbShortRuns(width, MinWidthRun);
                    LeaveLevels(pc, width, ownWidth, open, levelEnds);
                    // In a registered tube the road gives way to the walls (TubeShape.Round), and before its mouth it narrows to it.
                    var tubeAt = new TubeShape[n];
                    bool InTube(int i) => pc.Tunnel == TunnelKind.Tube && i >= pc.OpenStart && i <= n - 1 - pc.OpenEnd;
                    if (pc.Tunnel == TunnelKind.Tube && TubeTags.Shapes)
                    {
                        for (int i = 0; i < n; i++) if (InTube(i)) tubeAt[i] = TubeTags.ShapeOf(way.Tags, ref width[i]);
                        FillIn(width, tubeAt, InTube);
                        // Where the tube follows a wider road (a lay-by, a third lane) its walls open and close gently: no wall's end in the lane.
                        for (int i = 1; i < n; i++) Widen(pc.S, width, tubeAt, i - 1, i);
                        for (int i = n - 2; i >= 0; i--) Widen(pc.S, width, tubeAt, i + 1, i);
                        OpenOut(pc, width, tubeAt, InTube, tubeEnds);
                        if (pc.OpenStart > 0) Mouth(pc.S, width, tubeAt, pc.OpenStart, -1, (width[pc.OpenStart], tubeAt[pc.OpenStart]));
                        if (pc.OpenEnd > 0) Mouth(pc.S, width, tubeAt, n - 1 - pc.OpenEnd, 1, (width[n - 1 - pc.OpenEnd], tubeAt[n - 1 - pc.OpenEnd]));
                    }
                    else if (pc.Tunnel == TunnelKind.None && mouths.Count > 0)
                    {
                        if (pc.StartsWayEnd && mouths.TryGetValue(NodeKey(way.Nodes[0]), out var m0)) Mouth(pc.S, width, tubeAt, 0, 1, m0);
                        if (pc.EndsWayEnd && mouths.TryGetValue(NodeKey(way.Nodes[way.Nodes.Count - 1]), out var m1)) Mouth(pc.S, width, tubeAt, n - 1, -1, m1);
                    }
                    bool anyTwoLane = false;
                    foreach (var wv in width) anyTwoLane |= RoadConstants.IsTwoLane(LaneSpec.OfWidth(wv).Half);
                    FrameProbe.Next(".grade.surface", ref tr);
                    string name = way.Tags != null && way.Tags.TryGetValue("name", out var nm) ? nm : null;
                    string kind = way.Tags["highway"];
                    // Links per piece (the same links in every tile), the material from this tile's samples.
                    for (int k = 0, off = 0; k < group.Count; off += group[k].Points.Count - 1, k++) AddLinks(group[k], paved, width, off, tileLinks);
                    FrameProbe.Next(".grade.links", ref tr);
                    float wayLength = pc.WayLength;
                    List<(long, float)> shared = null;
                    foreach (var (nk, smp) in pc.Shared) (shared ??= new List<(long, float)>()).Add((nk, pc.S[smp]));
                    int kmh = way.Maxspeed;
                    bool ring = pc.Ring;
                    uint wayBody = WayBody(way, pc);
                    int oneway = ring ? 1 : OnewayOf(way);
                    var sight = anyTwoLane ? pc.Sight : null;
                    // Split into runs inside the padded tile and at material changes. A run of two samples is drawn too: ways under ~6 m
                    // (connectors at tunnel mouths and junctions) were dropped as "noise" and left holes where the map joins roads.
                    var run = new List<RoadSample>();
                    var runSource = new List<SurfaceSource>();
                    var runWidthSource = new List<WidthSource>();
                    bool runPaved = false, runApron = false;
                    LaneSpec runLanes = spec;
                    void Flush()
                    {
                        if (run.Count >= 2)
                        {
                            List<(long, float)> runNodes = null;
                            if (shared != null)
                                foreach (var (nk, ns) in shared)
                                    if (ns >= run[0].S - 0.01f && ns <= run[run.Count - 1].S + 0.01f) (runNodes ??= new List<(long, float)>(2)).Add((nk, ns));
                            var line = new RoadPolyline { Id = way.Id, Name = name, Kind = kind, Lanes = runLanes, Paved = runPaved, Samples = run, Length = run[run.Count - 1].S - run[0].S, WayLength = wayLength, Nodes = runNodes, Kmh = kmh, Oneway = oneway, Roundabout = ring, Style = runApron ? RoadMarkings.StyleOf(way.Tags, true) & ~RoadMarkings.KerbBit | RoadMarkings.UnmarkedBit : RoadMarkings.StyleOf(way.Tags, runPaved), Tags = way.Tags };
                            lines.Add(line);
                            for (int k = 0; k + 1 < run.Count; k++)
                            {
                                var seg = new Seg { BodyAt = -1, Id = way.Id, A = run[k].P, B = run[k + 1].P, Ya = run[k].RoadY, Yb = run[k + 1].RoadY, Ba = run[k].Bank, Bb = run[k + 1].Bank, Lanes = runLanes, Paved = runPaved, Bridge = run[k].Bridge && run[k + 1].Bridge, Tunnel = run[k].Tunnel && run[k + 1].Tunnel, PortalA = run[k].Portal, PortalB = run[k + 1].Portal, EndA = run[k].WayEnd, EndB = run[k + 1].WayEnd, RunA = k == 0 && !run[k].WayEnd, RunB = k + 2 == run.Count && !run[k + 1].WayEnd, Da = run[k].Depth, Db = run[k + 1].Depth };
                                if (!seg.Bridge && !seg.Tunnel) seg.Body = wayBody;
                                if (seg.Bridge) BridgeSegmentCount++;
                                if (seg.Tunnel) TunnelSegmentCount++;
                                if (Sunken(seg)) LowSegmentCount++;
                                long bk = BucketOf((seg.A + seg.B) / 2);
                                int h = NewSeg(seg);
                                AddTo(buckets, bk, h);
                                if (seg.Bridge) AddTo(deckBuckets, bk, h);
                                if (seg.Tunnel) AddTo(tunnelBuckets, bk, h);
                                if (Sunken(seg)) AddTo(lowBuckets, bk, h);
                                Version++;
                                owned.Add(h);
                                SegmentCount++;
                                maxHalf = math.max(maxHalf, runLanes.Half);
                                float m = run[k + 1].S - run[k].S;
                                if (runPaved) stats.AsphaltM += m; else stats.GravelM += m;
                                switch (runSource[k + 1])
                                {
                                    case SurfaceSource.Nvdb: stats.NvdbM += m; break;
                                    case SurfaceSource.OsmTag: stats.OsmTagM += m; break;
                                    default: stats.DefaultM += m; break;
                                }
                                switch (runWidthSource[k + 1])
                                {
                                    case WidthSource.Nvdb: stats.WidthNvdbM += m; break;
                                    case WidthSource.OsmTag: stats.WidthTagM += m; break;
                                    default: stats.WidthNormM += m; break;
                                }
                            }
                        }
                        run = new List<RoadSample>();
                        runSource.Clear();
                        runWidthSource.Clear();
                    }
                    for (int i = 0; i < n; i++)
                    {
                        var p = pc.Points[i];
                        if (!Inside(p)) { Flush(); continue; }
                        var lanesHere = LaneSpec.OfWidth(width[i], tubeAt[i]);
                        if (run.Count == 0) { runPaved = paved[i]; runLanes = lanesHere; runApron = apron != null; }
                        else if (paved[i] != runPaved || lanesHere.Half != runLanes.Half || lanesHere.Tube != runLanes.Tube)
                        {
                            // Material or width change: close the run and start the next one at its last sample (S keeps counting, so the UVs
                            // run on; the two runs are mitred end to end, RibbonMesh).
                            var last = run[run.Count - 1]; var lastSource = runSource[runSource.Count - 1]; var lastWidthSource = runWidthSource[runWidthSource.Count - 1];
                            Flush();
                            run.Add(last); runSource.Add(lastSource); runWidthSource.Add(lastWidthSource);
                            runPaved = paved[i]; runLanes = lanesHere; runApron = apron != null;
                        }
                        runApron &= apron != null && apron[i];
                        run.Add(new RoadSample
                        {
                            // S is the station along the whole way (raw OSM arc length), so the runs two tiles cut from it carry the same V (RibbonMesh).
                            P = p, RoadY = (float)pc.Heights[i], S = pc.S[i], Covered = pc.Covered[i], Bridge = pc.Bridge[i], Pier = pc.Pier[i], NoPier = pc.NoPier != null && pc.NoPier[i],
                            Tunnel = pc.Tunnel == TunnelKind.Tube && i >= pc.OpenStart && i <= n - 1 - pc.OpenEnd, Gallery = pc.Tunnel == TunnelKind.Gallery,
                            Portal = pc.Tunnel != TunnelKind.None && (i == 0 && pc.StartsWayEnd && !pc.JointStart && pc.OpenStart == 0 || i == n - 1 && pc.EndsWayEnd && !pc.JointEnd && pc.OpenEnd == 0
                                || pc.OpenStart > 0 && i == pc.OpenStart || pc.OpenEnd > 0 && i == n - 1 - pc.OpenEnd),
                            WayEnd = !closed && (i == 0 && pc.StartsWayEnd || i == n - 1 && pc.EndsWayEnd),
                            ShortSight = sight != null && sight[i], Bank = pc.Bank != null ? pc.Bank[i] : 0f, Depth = pc.Depth != null ? pc.Depth[i] : 0f,
                            PierAxis = pc.PierAxis != null ? (float2)pc.PierAxis[i] : float2.zero,
                        });
                        runSource.Add(source[i]);
                        runWidthSource.Add(widthSource[i]);
                    }
                    Flush();
                    FrameProbe.Stop(".grade.runs", tr);
                    if (byTile.TryGetValue(key, out var still) && still == owned) surfaceByTile[key] = stats;
                    if (!WorkBudget.Left) { yield return null; if (!byTile.TryGetValue(key, out var now) || now != owned) yield break; }
                }
            }
            TubeWalls.Set(lines);
            if (byTile.TryGetValue(key, out var mine) && mine == owned) { complete.Add(key); if (!HoldBuilt) LetGo(key); }
        }

        /// <summary>The shoulder ends at the wall of the tube from this far (m) before its portal (the collar and the face stand there); before that the road is
        /// at most <see cref="MouthFlare"/> m wider per metre than the tube lets it be.</summary>
        public const float MouthNear = 5f, MouthFlare = 0.2f;

        /// <summary>The direction into a piece from its first (<paramref name="start"/>) or last sample.</summary>
        static double2 IntoWay(NetPiece pc, bool start)
        {
            int n = pc.Points.Count, k = math.min(2, n - 1);
            return math.normalizesafe(start ? pc.Points[k] - pc.Points[0] : pc.Points[n - 1 - k] - pc.Points[n - 1]);
        }

        /// <summary>The wall (m from the centre line) of the tube a tube way goes on as past its end at <paramref name="node"/>: the widest that leaves
        /// it roughly straight on; 0: none.</summary>
        static float Onward(Dictionary<long, List<(long way, double2 dir, float wall)>> ends, long node, long way, double2 into)
        {
            float wall = 0f;
            if (ends.TryGetValue(node, out var l)) foreach (var (w, dir, half) in l) if (w != way && math.dot(dir, into) < -0.7) wall = math.max(wall, half);
            return wall;
        }

        /// <summary>A tube's walls move apart at most this much (m) per metre along it: under <see cref="TubeShape.Edge"/> from one 5 m sample to the next.</summary>
        public const float WallFlare = 0.05f;

        /// <summary>
        /// Beside another tube a road is no wider than leaves room for the wall between the two (<see cref="TubeWalls.NoseGap"/>), but never narrower than its own class and
        /// lanes ask for (OSM): after a split NVDB's width is still both roads' (owner 2026-12-24; Bjørvikatunnelen, two of 12.5 m with 11 m between their middles).
        /// </summary>
        static void LeaveRoom(NetPiece pc, float[] width, float own, TubeWalls.Pieces beside, int from, int each = 1)
        {
            if (!TubeWalls.On || pc.Tunnel != TunnelKind.Tube || pc.Heights == null || beside.Count <= pc.Points.Count) return;
            for (int i = 0; i < width.Length; i++)
            {
                if (width[i] <= own) continue;
                int k = from + i * each; var t = math.normalizesafe(pc.Points[math.min(k + 1, pc.Points.Count - 1)] - pc.Points[math.max(k - 1, 0)]);
                double most = beside.Apart(pc.Way, pc.Points[k], t, pc.Heights[k]) - TubeWalls.NoseGap - 0.01;
                if (most < width[i]) width[i] = math.max(own, math.floor((float)math.max(0, most) / RoadWidths.Quantum) * RoadWidths.Quantum);
            }
        }

        /// <summary>A/B: false lets a registered width reach over the lanes of a road on another level, as before 2027-01-01.</summary>
        public static bool RoomForLevels = true;
        /// <summary>Two roads on the ground that differ by more than this (m) lie on two levels, and the lanes of each end this far from the other's.</summary>
        const double LevelBy = 1, LevelGap = 1;
        /// <summary>It narrows and widens by this much (m a side) per metre (N100's tapers are about 1 in 20), and stays narrow between two narrow places this near (m).</summary>
        const double LevelTaper = 0.05, LevelKeep = 50;

        /// <summary>
        /// Beside an open road on another level a road is no wider than leaves that one's lanes free, but never narrower than its own class and lanes ask for: where a ramp goes down beside it NVDB's width on both is still both roads'. The edge
        /// of the trunk road at Bjørvika (59.90597, 10.74419) hung 6 m up over the middle of the ramp to Bjørvikatunnelen.
        /// </summary>
        static void LeaveLevels(NetPiece pc, float[] width, float own, TubeWalls.Pieces open, Dictionary<long, List<(long way, string kind, double2 dir, double width)>> ends)
        {
            if (open.Count == 0 || pc.Tunnel == TunnelKind.Tube || pc.Heights == null || width.Length != pc.Points.Count) return;
            int n = width.Length; var room = LevelRoom(pc, own, open); bool any = false;
            // The road goes on past its ends in another way that is narrower there.
            for (int e = 0; e < 2; e++)
            {
                int at = e == 0 ? 0 : n - 1; if (!(e == 0 ? pc.StartsWayEnd : pc.EndsWayEnd) || !ends.TryGetValue(NodeKey(pc.Raw.Nodes[e == 0 ? 0 : pc.Raw.Nodes.Count - 1]), out var l)) continue;
                var into = IntoWay(pc, e == 0); foreach (var (way, kind, dir, w) in l) if (way != pc.Way && kind == pc.Raw.Kind && math.dot(dir, into) < -0.9) room[at] = math.min(room[at], math.max(own, w));
            }
            for (int i = 0; i < n; i++) any |= room[i] < width[i];
            if (!any) return;
            // Narrow twice close together is narrow in between; and no step: it narrows and widens by LevelTaper.
            for (int a = -1, b = 0; b < n; b++)
            {
                if (room[b] >= width[b]) continue;
                if (a >= 0 && b > a + 1 && pc.S[b] - pc.S[a] <= LevelKeep) for (int k = a + 1; k < b; k++) room[k] = math.min(room[k], math.lerp(room[a], room[b], (pc.S[k] - pc.S[a]) / (pc.S[b] - pc.S[a])));
                a = b;
            }
            for (int i = 1; i < n; i++) room[i] = math.min(room[i], room[i - 1] + 2 * LevelTaper * (pc.S[i] - pc.S[i - 1]));
            for (int i = n - 2; i >= 0; i--) room[i] = math.min(room[i], room[i + 1] + 2 * LevelTaper * (pc.S[i + 1] - pc.S[i]));
            for (int i = 0; i < n; i++) if (room[i] < width[i]) width[i] = math.min(width[i], math.max(own, math.floor((float)room[i] / RoadWidths.Quantum) * RoadWidths.Quantum));
        }

        /// <summary>Per sample the widest the road may be beside a road on another level; +∞: none beside it.</summary>
        static double[] LevelRoom(NetPiece pc, float own, TubeWalls.Pieces open)
        {
            int n = pc.Points.Count; var room = new double[n];
            for (int i = 0; i < n; i++)
            {
                room[i] = double.PositiveInfinity; if (pc.Bridge != null && pc.Bridge[i]) continue;
                var t = math.normalizesafe(pc.Points[math.min(i + 1, n - 1)] - pc.Points[math.max(i - 1, 0)]);
                room[i] = own + math.max(0, open.Room(pc.Way, pc.Points[i], t, pc.Heights[i], LevelBy) - own / 2 - LevelGap);   // what is free between the two classes' widths is shared
            }
            return room;
        }

        /// <summary>
        /// A registered width is the tube's along most of its way or a hall's round several roads (<see cref="TubeShape.Hall"/>), not one here and the other there, and
        /// a wide tube's road does not become one lane for a stretch: NVDB's width there is another road's (Festningstunnelen, 80 m of 4 m in a T12, where the walls closed
        /// in to it and opened again). Such a stretch has the walls and the road of the tube on either side of it.
        /// </summary>
        static void FillIn(float[] width, TubeShape[] tubeAt, Func<int, bool> inTube)
        {
            int round = 0, all = 0;
            bool Odd(int i) => tubeAt[i].Half <= 0f || !tubeAt[i].Box && width[i] < 1.1f * tubeAt[i].Half;   // (paved half as wide as the tube)
            for (int i = 0; i < width.Length; i++) if (inTube(i)) { all++; if (!Odd(i)) round++; }
            if (round == all || round * 2 < all) return;
            for (int i = 0; i < width.Length; i++)
            {
                if (!inTube(i) || !Odd(i)) continue;
                int a = i - 1, b = i; while (b < width.Length && inTube(b) && Odd(b)) b++;
                bool before = a >= 0 && inTube(a), after = b < width.Length && inTube(b);
                var tube = before && (!after || tubeAt[a].Half <= tubeAt[b].Half) ? tubeAt[a] : tubeAt[b]; float paved = math.min(before ? width[a] : float.MaxValue, after ? width[b] : float.MaxValue);
                for (; i < b; i++) { tubeAt[i] = tube; width[i] = paved; }
            }
        }

        /// <summary>NVDB registers this tube way's width round a road <paramref name="paved"/> m wide (<see cref="TubeTags.ShapeOf"/>).</summary>
        static bool Registered(RoadWay way, float paved) => TubeTags.ShapeOf(way.Tags, ref paved).Half > 0f;

        /// <summary>
        /// Where a tube goes on as a wider one, or its road's width changes in one with no registered width, the narrower part opens out to the wider one's walls at
        /// <see cref="WallFlare"/> (owner 2026-12-24: smooth and tubelike): no step in the wall, and none in a lane. (Until then the wider one closed in to the
        /// narrower, with its road.)
        /// </summary>
        static void OpenOut(NetPiece pc, float[] width, TubeShape[] tubeAt, Func<int, bool> inTube, Dictionary<long, List<(long way, double2 dir, float wall)>> ends)
        {
            int n = width.Length; var wall = new float[n]; var own = new float[n];
            for (int i = 0; i < n; i++) wall[i] = own[i] = inTube(i) ? RoadConstants.TunnelHalf(LaneSpec.OfWidth(width[i]).Half, tubeAt[i]) : 0f;
            for (int e = 0; e < 2; e++)
            {
                int at = e == 0 ? 0 : n - 1;
                if ((e == 0 ? pc.JointStart : pc.JointEnd) && own[at] > 0f) wall[at] = math.max(wall[at], Onward(ends, NodeKey(pc.Raw.Nodes[e == 0 ? 0 : pc.Raw.Nodes.Count - 1]), pc.Way, IntoWay(pc, e == 0)));
            }
            for (int i = 1; i < n; i++) if (own[i] > 0f && own[i - 1] > 0f) wall[i] = math.max(wall[i], wall[i - 1] - WallFlare * math.abs(pc.S[i] - pc.S[i - 1]));
            for (int i = n - 2; i >= 0; i--) if (own[i] > 0f && own[i + 1] > 0f) wall[i] = math.max(wall[i], wall[i + 1] - WallFlare * math.abs(pc.S[i] - pc.S[i + 1]));
            for (int i = 0; i < n; i++) if (own[i] > 0f && wall[i] > own[i] + 0.01f) tubeAt[i] = new TubeShape(wall[i], tubeAt[i].Roof);
        }

        /// <summary>A tube at sample <paramref name="i"/> wider than <see cref="WallFlare"/> from its neighbour <paramref name="from"/> allows: narrower, and its road with it.</summary>
        static void Widen(float[] s, float[] width, TubeShape[] tubeAt, int from, int i)
        {
            float a = tubeAt[from].Half, most = a + WallFlare * math.abs(s[i] - s[from]);
            if (a <= 0f || tubeAt[i].Half <= most + 0.01f) return;
            tubeAt[i] = new TubeShape(most, tubeAt[i].Roof);
            width[i] = math.min(width[i], math.floor(2f * (most - TubeShape.WideEdge) / RoadWidths.Quantum) * RoadWidths.Quantum);
        }

        /// <summary>The widest a road may be drawn at a tube's portal (sample <paramref name="at"/> of its piece), and the tube's inside there.</summary>
        static (float paved, TubeShape tube) MouthOf(NetPiece pc, int at, RoadWidthIndex index, HashSet<RoadSurfaceLine> split, TubeWalls.Pieces beside)
        {
            // As the run is drawn there, from its first samples in.
            int k = math.min(4 * MinWidthRun, pc.Points.Count);
            var pts = pc.Points.GetRange(at == 0 ? 0 : pc.Points.Count - k, k);
            float own = RoadWidths.Quantize(RoadWidths.OfTags(pc.Raw.Tags, out var src));
            var w = RoadWidths.PerSample(pts, index, own, src, RoadWidths.IsOneway(pc.Raw.Tags), new WidthSource[k], split: split, reach: RoadWidths.TubeReach);
            LeaveRoom(pc, w, own, beside, at == 0 ? 0 : pc.Points.Count - k);
            AbsorbShortRuns(w, MinWidthRun);
            float paved = w[at == 0 ? 0 : k - 1];
            var tube = TubeTags.ShapeOf(pc.Raw.Tags, ref paved);
            if (tube.Half > 0f) return (paved, tube);
            if (Registered(pc.Raw, 99f) && pc.Points.Count > k)
            {
                // One lane just here: the tube is what it is along most of the way (FillIn).
                var some = new List<double2>(); int each = math.max(1, pc.Points.Count / 16);
                for (int i = 0; i < pc.Points.Count; i += each) some.Add(pc.Points[at == 0 ? i : pc.Points.Count - 1 - i]);
                w = RoadWidths.PerSample(some, index, own, src, RoadWidths.IsOneway(pc.Raw.Tags), new WidthSource[some.Count], split: split, reach: RoadWidths.TubeReach);
                LeaveRoom(pc, w, own, beside, at == 0 ? 0 : pc.Points.Count - 1, at == 0 ? each : -each);
                int round = 0; (float paved, TubeShape tube) first = default;
                for (int i = 0; i < w.Length; i++) { float pv = w[i]; var sh = TubeTags.ShapeOf(pc.Raw.Tags, ref pv); if (sh.Half <= 0f) continue; if (round++ == 0) first = (pv, sh); }
                if (round * 2 >= w.Length) return first;
            }
            float wall = RoadConstants.TunnelHalf(LaneSpec.OfWidth(paved).Half);   // not registered: the room the tube's own road asks for
            return (2f * (wall - TubeShape.Edge), new TubeShape(wall, tube.Roof));
        }

        /// <summary>
        /// The road from a tube's portal at sample <paramref name="at"/> outwards (<paramref name="step"/> ±1): as wide as in the mouth, with
        /// the shoulder up to the wall, for <see cref="MouthNear"/> m, then flaring to its own width. Without it a road wider than its tube ran
        /// into the portal's face (Nibetunnelen's east side: 8.3 m of road before two halves of 4.1 m).
        /// </summary>
        static void Mouth(float[] s, float[] width, TubeShape[] tubeAt, int at, int step, (float paved, TubeShape tube) mouth)
        {
            if (mouth.tube.Half <= 0f) return;
            for (int i = at; i >= 0 && i < width.Length; i += step)
            {
                float d = math.abs(s[i] - s[at]), most = mouth.paved + MouthFlare * math.max(0f, d - MouthNear);
                if (d > MouthNear && most >= RoadConstants.MaxHalf * 2f) break;
                if (width[i] > most) width[i] = math.floor(most / RoadWidths.Quantum) * RoadWidths.Quantum;
                if (d <= MouthNear + 0.01f && tubeAt[i] == default) tubeAt[i] = mouth.tube;
            }
        }

        /// <summary>A roundabout ring: tagged so, or a closed way under 400 m (cached answers from before <c>junction</c> was kept have no tag).</summary>
        public static bool IsRoundabout(RoadWay way)
        {
            var j = way.Tag("junction");
            if (j == "roundabout" || j == "circular") return true;
            var n = way.Nodes;
            return n != null && n.Count >= 4 && n[0].E == n[n.Count - 1].E && n[0].N == n[n.Count - 1].N && RawLength(way) < 400;
        }

        /// <summary>Nodes where a public road meets another (not a joint of two ways end to end, not a driveway's mouth).</summary>
        internal static System.Collections.IEnumerator PublicJunctionsSteps(List<RoadWay> ways, HashSet<long> set, Func<bool> over)
        {
            var count = new Dictionary<long, (int ways, bool through)>(LongKeys.Comparer);
            for (int wi = 0; wi < ways.Count; wi++)
            {
                var w = ways[wi];
                if ((wi & 255) == 255 && over()) yield return null;
                if (w.Nodes == null || w.Nodes.Count < 2 || RoadMarkings.IsAccess(w.Kind) || ProfileGrader.LaneSpecFor(w.Tags) == null) continue;
                for (int i = 0; i < w.Nodes.Count; i++)
                {
                    long k = NodeKey(w.Nodes[i]);
                    count.TryGetValue(k, out var c);
                    count[k] = (c.ways + 1, c.through || (i > 0 && i < w.Nodes.Count - 1));
                }
            }
            foreach (var kv in count) if (kv.Value.ways >= 3 || kv.Value.ways == 2 && kv.Value.through) set.Add(kv.Key);
        }

        /// <summary>The stopping sight L_s (N302 Table 4.1) by limit: the warning line before a junction runs at least this far.</summary>
        public static float StoppingSight(int kmh) => kmh >= 100 ? 255 : kmh >= 90 ? 175 : kmh >= 80 ? 115 : kmh >= 70 ? 90 : kmh >= 60 ? 70 : 55;

        /// <summary>N302 §7.3: before a junction (both ways), the priority road's centre line is a warning line over L_s.</summary>
        internal static void BeforeJunctions(bool[] shortSight, List<double2> pts, List<(long node, int sample)> nodes, HashSet<long> junctions, int kmh)
        {
            float ls = StoppingSight(kmh);
            var along = new double[pts.Count];
            for (int i = 1; i < pts.Count; i++) along[i] = along[i - 1] + math.distance(pts[i], pts[i - 1]);
            foreach (var (node, sample) in nodes)
            {
                if (!junctions.Contains(node) || sample < 0 || sample >= pts.Count) continue;
                for (int i = 0; i < pts.Count; i++) if (math.abs(along[i] - along[sample]) <= ls) shortSight[i] = true;
            }
        }

        /// <summary>The longest ring found from its shape (m) and the most ways in it.</summary>
        public const double RingMaxLength = 300; const int RingMaxWays = 8;
        /// <summary>A ring's nodes lie this close to its fitted circle (RMS, m), radius within these bounds.</summary>
        public const double RingFitRms = 1.5, RingMinR = 6, RingMaxR = 80;

        /// <summary>
        /// Roundabout rings by their shape (plan_20261122_smooth_crossings P5): a closed way, or ways chained end to start (as a ring is drawn,
        /// in the direction of traffic) back to where they began, under 300 m and 8 ways, whose nodes fit a circle (Kåsa least squares, RMS
        /// ≤ 1.5 m, radius 6–80 m). Cached answers from before <c>junction</c> was kept have no tag on rings made of several ways; a ring is
        /// usually one-way but not always tagged so. Per way: the circle (centre, radius).
        /// </summary>
        public static Dictionary<long, (double2 c, double r)> FindRings(List<RoadWay> ways, Dictionary<long, List<(RoadWay way, bool start)>> wayEnds)
        {
            var result = new Dictionary<long, (double2 c, double r)>(LongKeys.Comparer);
            for (var steps = FindRingsSteps(ways, wayEnds, result, null); steps.MoveNext();) { }
            return result;
        }

        /// <summary><see cref="FindRings"/> in steps: pauses whenever <paramref name="over"/> says the step's time is spent (RoadNetwork).</summary>
        internal static System.Collections.IEnumerator FindRingsSteps(List<RoadWay> ways, Dictionary<long, List<(RoadWay way, bool start)>> wayEnds, Dictionary<long, (double2 c, double r)> result, Func<bool> over)
        {
            var path = new List<RoadWay>(RingMaxWays);
            bool Fit(List<RoadWay> cycle, out double2 c, out double r)
            {
                c = default; r = 0;
                var pts = new List<double2>();
                foreach (var w in cycle) for (int i = 0; i + 1 < w.Nodes.Count; i++) pts.Add(new double2(w.Nodes[i].E, w.Nodes[i].N));
                if (pts.Count < 5) return false;
                double2 m = default; foreach (var p in pts) m += p; m /= pts.Count;
                double suu = 0, svv = 0, suv = 0, suuu = 0, svvv = 0, suvv = 0, svuu = 0;
                foreach (var p in pts)
                {
                    double u = p.x - m.x, v = p.y - m.y;
                    suu += u * u; svv += v * v; suv += u * v; suuu += u * u * u; svvv += v * v * v; suvv += u * v * v; svuu += v * u * u;
                }
                double det = suu * svv - suv * suv;
                if (math.abs(det) < 1e-9) return false;
                double b1 = 0.5 * (suuu + suvv), b2 = 0.5 * (svvv + svuu);
                double uc = (b1 * svv - b2 * suv) / det, vc = (b2 * suu - b1 * suv) / det;
                c = m + new double2(uc, vc);
                r = math.sqrt(uc * uc + vc * vc + (suu + svv) / pts.Count);
                double rms = 0; foreach (var p in pts) { double e = math.distance(p, c) - r; rms += e * e; }
                rms = math.sqrt(rms / pts.Count);
                return rms <= RingFitRms && r >= RingMinR && r <= RingMaxR;
            }
            bool Walk(RoadWay first, long goal, double length)
            {
                var cur = path[path.Count - 1];
                long end = NodeKey(cur.Nodes[cur.Nodes.Count - 1]);
                if (end == goal) return Fit(path, out _, out _);
                if (path.Count == RingMaxWays || !wayEnds.TryGetValue(end, out var l)) return false;
                foreach (var (w, start) in l)
                {
                    if (!start || path.Contains(w) || w.Nodes.Count < 2) continue;
                    double len = length + RawLength(w);
                    if (len > RingMaxLength) continue;
                    path.Add(w);
                    if (Walk(first, goal, len)) return true;
                    path.RemoveAt(path.Count - 1);
                }
                return false;
            }
            for (int wi = 0; wi < ways.Count; wi++)
            {
                var w = ways[wi];
                if (over != null && (wi & 127) == 127 && over()) yield return null;
                if (result.ContainsKey(w.Id) || w.Nodes == null || w.Nodes.Count < 2 || ProfileGrader.LaneSpecFor(w.Tags) == null) continue;
                double len = RawLength(w);
                if (len > RingMaxLength) continue;
                path.Clear(); path.Add(w);
                if (!Walk(w, NodeKey(w.Nodes[0]), len)) continue;
                if (!Fit(path, out var c, out var r)) continue;
                foreach (var pw in path) result[pw.Id] = (c, r);
            }
        }

        /// <summary>A ring way's plan line onto its circle (radially): the 12-gon of a small roundabout's OSM nodes becomes round, and the
        /// ways of one ring meet exactly (the same node goes to the same point).</summary>
        internal static void OntoCircle(List<double2> samples, double2 c, double r, bool keepFirst = false, bool keepLast = false)
        {
            for (int i = 0; i < samples.Count; i++)
                if (!(keepFirst && i == 0) && !(keepLast && i == samples.Count - 1)) samples[i] = c + math.normalizesafe(samples[i] - c, new double2(1, 0)) * r;
        }

        /// <summary>OSM <c>oneway</c>: +1 along the way, −1 against it, 0 two-way.</summary>
        public static int OnewayOf(RoadWay way)
        {
            switch (way.Tag("oneway"))
            {
                case "yes": case "true": case "1": return 1;
                case "-1": case "reverse": return -1;
                case "no": return 0;
                default: return way.Kind == "raceway" ? 1 : 0;   // a race track is driven one way: no centre line
            }
        }

        /// <summary>
        /// N302 §5.3 for a road at ≥ 70 km/h, along the whole graded way (so every tile that draws a piece of it agrees): a sample whose
        /// sight forward or back is under L_ko (<see cref="RoadMarkings.Lko"/>) gets the warning line. The sight ends where the straight line
        /// from the sample leaves a band of <see cref="RoadMarkings.SightBand"/> m around the road (a bend: L ≈ √(8 R B), so 9/3 below
        /// R ≈ 1 300–2 700 m) or passes under the graded road (a crest: eye 1.1 m, target 0.6 m), tested at a quarter, half and three
        /// quarters of the way. A way end counts as open sight (the next way goes on). Lane-line stretches under 50 m are dropped.
        /// </summary>
        public static bool[] SightFlags(List<double2> pts, double[] heights, int kmh)
        {
            int n = pts.Count;
            var shortSight = new bool[n];
            if (n < 3) return shortSight;
            float need = RoadMarkings.Lko(kmh);
            var along = new double[n];
            for (int i = 1; i < n; i++) along[i] = along[i - 1] + math.distance(pts[i], pts[i - 1]);
            bool Blocked(int eye, int target)
            {
                int i = math.min(eye, target), j = math.max(eye, target);
                double2 a = pts[i], ab = pts[j] - a; double l2 = math.lengthsq(ab);
                if (l2 < 1e-6) return false;
                double ya = heights[i] + (i == eye ? 1.1 : 0.6), yb = heights[j] + (j == eye ? 1.1 : 0.6);
                for (int q = 1; q <= 3; q++)
                {
                    int k = i + (j - i) * q / 4;
                    if (k == i || k == j) continue;
                    double t = math.dot(pts[k] - a, ab) / l2;
                    if (math.distance(pts[k], a + ab * t) > RoadMarkings.SightBand) return true;
                    if (heights[k] > ya + (yb - ya) * math.saturate(t)) return true;
                }
                return false;
            }
            for (int i = 0; i < n; i++)
                for (int dir = -1; dir <= 1 && !shortSight[i]; dir += 2)
                    for (int j = i + dir; j >= 0 && j < n; j += dir)
                    {
                        if (math.abs(along[j] - along[i]) >= need) break;
                        if (math.abs(j - i) >= 2 && Blocked(i, j)) { shortSight[i] = true; break; }
                    }
            // Lane-line stretches shorter than MinLaneLine between warning lines (not at a way end) become warning line too.
            for (int i = 0; i < n;)
            {
                if (shortSight[i]) { i++; continue; }
                int j = i; while (j + 1 < n && !shortSight[j + 1]) j++;
                if (i > 0 && j < n - 1 && along[j] - along[i] < RoadMarkings.MinLaneLine) for (int k = i; k <= j; k++) shortSight[k] = true;
                i = j + 1;
            }
            return shortSight;
        }

        /// <summary>
        /// The way's nodes that another way of the tile's data shares (<paramref name="nodeCount"/> &gt; 1), at their S along the graded
        /// line: the node projected onto the segments next to its nearest sample (an interior node is generally not a sample). S counts
        /// as the runs do (float sums of the sample distances), so it matches <see cref="RoadSample.S"/>.
        /// </summary>
        static List<(long, float)> SharedNodes(RoadWay way, GradedWay g, Dictionary<long, int> nodeCount)
        {
            if (g.Nodes == null) return null;
            List<(long, float)> list = null;
            var pts = g.Points; float[] sAt = null;
            for (int i = 0; i < g.Nodes.Count && i < way.Nodes.Count; i++)
            {
                var (key, k) = g.Nodes[i];
                if (!nodeCount.TryGetValue(key, out var c) || c < 2 || NodeKey(way.Nodes[i]) != key) continue;
                if (sAt == null) { sAt = new float[pts.Count]; for (int j = 1; j < pts.Count; j++) sAt[j] = sAt[j - 1] + (float)math.distance(pts[j], pts[j - 1]); }
                var p = new double2(way.Nodes[i].E, way.Nodes[i].N);
                float best = sAt[k]; double bd = math.distancesq(pts[k], p);
                for (int j = math.max(0, k - 1); j <= k && j + 1 < pts.Count; j++)
                {
                    double2 ab = pts[j + 1] - pts[j]; double l2 = math.lengthsq(ab);
                    if (l2 < 1e-12) continue;
                    double t = math.saturate(math.dot(p - pts[j], ab) / l2), d = math.distancesq(p, pts[j] + ab * t);
                    if (d < bd) { bd = d; best = math.lerp(sAt[j], sAt[j + 1], (float)t); }
                }
                (list ??= new List<(long, float)>()).Add((key, best));
            }
            return list;
        }

        /// <summary>Metres of the way that goes on from an end (<see cref="SmoothPlan"/>): beyond the reach of the pinned nodes' fade (40 m).</summary>
        public const double ChainContextM = 50;
        /// <summary>Two ways end to end turning more than this at their node meet at a corner (two roads), not in a bend of one.</summary>
        public const double ChainMaxTurnDeg = 60;

        /// <summary>
        /// The way's plan line (<see cref="ProfileGrader.SmoothThrough"/>), smoothed together with up to <see cref="ChainContextM"/>
        /// of the way that goes on from each end where exactly two ways end at a node, nothing else passes it and both are one road
        /// (same class and width, turning less than <see cref="ChainMaxTurnDeg"/>): a road split into OSM ways, a roundabout's
        /// pieces. Then cut back to its own nodes. Each way used to be smoothed alone with its ends kept, so its end segment ran
        /// along its last OSM edge: two ways joined in a bend met at the full OSM corner, and a roundabout drawn from six ways was
        /// a hexagon (2026-11-22). An edge at the joint longer than 40 m gets a node 20 m from it, so the corner is rounded near
        /// the joint and a long straight edge stays straight. Both ways see the same nodes around the joint, so both curves pass
        /// through it the same way whichever tile grades them.
        /// </summary>
        internal static List<double2> SmoothPlan(RoadWay way, List<double2> raw, Dictionary<long, List<(RoadWay way, bool start)>> wayEnds, Dictionary<long, int> nodeCount, List<(int raw, int plan)> anchors = null)
        {
            int n = way.Nodes.Count;
            long k0 = NodeKey(way.Nodes[0]), k1 = NodeKey(way.Nodes[n - 1]);
            List<double2> Context(long k, bool atStart)
            {
                // By id: a region network smooths a piece of the way (RoadNetwork), a stand-in RoadWay with the way's id.
                if (k0 == k1 || !nodeCount.TryGetValue(k, out var kc) || kc != 2 || !wayEnds.TryGetValue(k, out var l) || l.Count != 2) return null;
                var (other, start) = l[0].way.Id == way.Id ? l[1] : l[0];
                if (other.Id == way.Id || other.Nodes.Count < 2 || !OneRoad(way, other)) return null;
                var ctx = new List<double2>();
                var joint = atStart ? raw[0] : raw[n - 1];
                double len = 0; var prev = joint;
                for (int i = 1; i < other.Nodes.Count && len < ChainContextM; i++)
                {
                    var q = other.Nodes[start ? i : other.Nodes.Count - 1 - i];
                    var p = new double2(q.E, q.N);
                    len += math.distance(p, prev); prev = p;
                    ctx.Add(p);
                }
                // A bend of one road, not a corner between two.
                var inner = atStart ? raw[1] : raw[n - 2];
                double2 a = math.normalizesafe(joint - inner), b = math.normalizesafe(ctx[0] - joint);
                return math.degrees(math.acos(math.clamp(math.dot(a, b), -1, 1))) < ChainMaxTurnDeg ? ctx : null;
            }
            List<double2> Alone()
            {
                var pin = Pinned(way, nodeCount);
                var atA = anchors != null ? new Dictionary<int, int>() : null;
                var plain = ProfileGrader.SmoothThrough(raw, pin, SmoothRounds, 40, atA);
                if (anchors != null)
                {
                    anchors.Clear();
                    anchors.Add((0, 0));
                    for (int i = 1; i < n - 1; i++) if (atA.TryGetValue(i, out var pi)) anchors.Add((i, pi));
                    anchors.Add((n - 1, plain.Count - 1));
                }
                return plain;
            }
            var before = Context(k0, true); var after = Context(k1, false);
            if (before == null && after == null) return Alone();
            var pts = new List<double2>(raw.Count + 16);
            var keys = new List<long>(raw.Count + 16);
            var rawAt = new List<int>(raw.Count + 16);   // the raw index of each point (-1: context or inserted)
            if (before != null) for (int i = before.Count - 1; i >= 0; i--) { pts.Add(before[i]); keys.Add(NodeKey(new Utm33(before[i].x, before[i].y))); rawAt.Add(-1); }
            int j0 = before != null ? pts.Count : -1;
            for (int i = 0; i < n; i++) { pts.Add(raw[i]); keys.Add(NodeKey(way.Nodes[i])); rawAt.Add(i); }
            int j1 = after != null ? pts.Count - 1 : -1;
            if (after != null) foreach (var p in after) { pts.Add(p); keys.Add(NodeKey(new Utm33(p.x, p.y))); rawAt.Add(-1); }
            // Long edges at a joint: a node 20 m from it (inserted after the joint first, then before it, the later joint first).
            void Densify(ref int j, ref int jLater)
            {
                if (j < 0) return;
                if (j + 1 < pts.Count && math.distance(pts[j], pts[j + 1]) > 40) { pts.Insert(j + 1, pts[j] + math.normalize(pts[j + 1] - pts[j]) * 20); keys.Insert(j + 1, 0); rawAt.Insert(j + 1, -1); if (jLater > j) jLater++; }
                if (j > 0 && math.distance(pts[j], pts[j - 1]) > 40) { pts.Insert(j, pts[j] + math.normalize(pts[j - 1] - pts[j]) * 20); keys.Insert(j, 0); rawAt.Insert(j, -1); j++; if (jLater >= j - 1) jLater++; }
            }
            int none = -1;
            Densify(ref j1, ref none);
            Densify(ref j0, ref j1);
            // Junction nodes stay put (a node in more than one way), the joints too: both ways must end exactly there.
            var pinned = new HashSet<int>();
            for (int i = 0; i < pts.Count; i++) if (keys[i] != 0 && nodeCount.TryGetValue(keys[i], out var c) && c > 1) pinned.Add(i);
            var at = new Dictionary<int, int>();
            var smooth = ProfileGrader.SmoothThrough(pts, pinned, SmoothRounds, 40, at);
            int i0 = j0 >= 0 && at.TryGetValue(j0, out var a0) ? a0 : 0;
            int i1 = j1 >= 0 && at.TryGetValue(j1, out var a1) ? a1 : smooth.Count - 1;
            if (j0 >= 0 && !at.ContainsKey(j0) || j1 >= 0 && !at.ContainsKey(j1) || i1 <= i0) return Alone();
            if (anchors != null)
            {
                anchors.Clear();
                anchors.Add((0, 0));
                for (int j = 0; j < pts.Count; j++)
                    if (rawAt[j] > 0 && rawAt[j] < n - 1 && at.TryGetValue(j, out var pj) && pj > i0 && pj < i1) anchors.Add((rawAt[j], pj - i0));
                anchors.Add((n - 1, i1 - i0));
            }
            return smooth.GetRange(i0, i1 - i0 + 1);
        }

        /// <summary>Two ways of one road for <see cref="SmoothPlan"/>: the same road class and about the same width (their own, before NVDB).</summary>
        static bool OneRoad(RoadWay a, RoadWay b)
        {
            var la = ProfileGrader.LaneSpecFor(a.Tags); var lb = ProfileGrader.LaneSpecFor(b.Tags);
            if (la == null || lb == null || !RoadConstants.SameRoad(la.Value.Half, lb.Value.Half)) return false;
            a.Tags.TryGetValue("highway", out var ha); b.Tags.TryGetValue("highway", out var hb);
            return ClassOf(ha) == ClassOf(hb) && (ha == "track") == (hb == "track");
        }

        static HashSet<int> Pinned(RoadWay way, Dictionary<long, int> nodeCount)
        {
            var pinned = new HashSet<int>();
            for (int i = 0; i < way.Nodes.Count; i++) if (nodeCount.TryGetValue(NodeKey(way.Nodes[i]), out var c) && c > 1) pinned.Add(i);
            return pinned;
        }

        /// <summary>Does the segment a–b cross the box (Liang–Barsky clip)?</summary>
        internal static bool Crosses(double2 a, double2 b, double minE, double minN, double maxE, double maxN)
        {
            double t0 = 0, t1 = 1, dx = b.x - a.x, dy = b.y - a.y;
            bool Clip(double p, double q)
            {
                if (p == 0) return q >= 0;
                double r = q / p;
                if (p < 0) { if (r > t1) return false; if (r > t0) t0 = r; }
                else { if (r < t0) return false; if (r < t1) t1 = r; }
                return true;
            }
            return Clip(-dx, a.x - minE) && Clip(dx, maxE - a.x) && Clip(-dy, a.y - minN) && Clip(dy, maxN - a.y);
        }

        /// <summary>
        /// The graded sample nearest to each OSM node of the way, in order (a node's sample is at or after the previous one's).
        /// The scan from the previous node's sample stops once the line has moved 30 m further away than the best so far.
        /// </summary>
        internal static List<(long node, int sample)> NodeSamples(RoadWay way, List<double2> samples)
        {
            var list = new List<(long, int)>(way.Nodes.Count);
            int from = 0;
            foreach (var node in way.Nodes)
            {
                var p = new double2(node.E, node.N);
                int best = from; double bestD = double.PositiveInfinity;
                for (int k = from; k < samples.Count; k++)
                {
                    double d = math.distance(samples[k], p);
                    if (d < bestD) { bestD = d; best = k; }
                    else if (d > bestD + 30) break;
                }
                list.Add((NodeKey(node), best));
                from = best;
            }
            return list;
        }

        internal static double RawLength(RoadWay w)
        {
            double l = 0;
            if (w.Nodes != null) for (int i = 1; i < w.Nodes.Count; i++) l += math.length(w.Nodes[i].Minus(w.Nodes[i - 1]));
            return l;
        }

        /// <summary>Distances from a way's end over which <see cref="EndGround"/> fits the ground it pins the end to.</summary>
        const double EndFitFrom = 10, EndFitTo = 30;

        /// <summary>A line through (x, y) pairs, read at x = 0 (NaN with fewer than three pairs).</summary>
        static double FitAtZero(List<double2> xy)
        {
            if (xy.Count < 3) return double.NaN;
            double sx = 0, sy = 0, sxx = 0, sxy = 0;
            foreach (var p in xy) { sx += p.x; sy += p.y; sxx += p.x * p.x; sxy += p.x * p.y; }
            double m = xy.Count, den = m * sxx - sx * sx;
            if (math.abs(den) < 1e-9) return sy / m;
            double b = (m * sxy - sx * sy) / den;
            return (sy - b * sx) / m;
        }

        /// <summary>
        /// The ground a way's ends are pinned to (ProfileGrader.SmoothRoadHeights pinEnds): a line through the ground 10–30 m in
        /// from each end, read at the end, instead of the one DTM sample there. A way often ends at a tunnel portal, where the
        /// DTM sample runs up the rock face over the mouth, or on a bridge abutment's slope; the fitted ground keeps the trend.
        /// Ways shorter than 40 m keep their raw ends.
        /// </summary>
        internal static void EndGround(double[] ground, double[] along)
        {
            int n = ground.Length;
            if (n < 2 || along[n - 1] < 2 * EndFitTo) return;
            var xy = new List<double2>(8);
            for (int i = 0; i < n && along[i] <= EndFitTo; i++) if (along[i] >= EndFitFrom) xy.Add(new double2(along[i], ground[i]));
            double a = FitAtZero(xy);
            xy.Clear();
            double L = along[n - 1];
            for (int i = n - 1; i >= 0 && L - along[i] <= EndFitTo; i--) if (L - along[i] >= EndFitFrom) xy.Add(new double2(L - along[i], ground[i]));
            double b = FitAtZero(xy);
            if (!double.IsNaN(a)) ground[0] = math.max(MinGradeGround, a);
            if (!double.IsNaN(b)) ground[n - 1] = math.max(MinGradeGround, b);
        }

        /// <summary>
        /// A short way (under 60 m, too short for <see cref="EndGround"/>) that ends at a tunnel portal takes its other end's ground
        /// all along: the portal's DTM sample is on the rock face (a 9 m connector between a gorge bridge and a portal at Trolljuvet
        /// climbed 10 m, and the tunnel followed it).
        /// </summary>
        internal static void PortalEnds(RoadWay way, double[] ground, double[] along, HashSet<long> portalNodes)
        {
            int n = ground.Length;
            if (n < 2 || portalNodes.Count == 0 || along[n - 1] >= 2 * EndFitTo) return;
            bool p0 = portalNodes.Contains(NodeKey(way.Nodes[0])), p1 = portalNodes.Contains(NodeKey(way.Nodes[way.Nodes.Count - 1]));
            if (p0 == p1) return;
            double other = p0 ? ground[n - 1] : ground[0];
            for (int i = 0; i < n; i++) ground[i] = other;   // flat: the samples next to the portal are on the rock face too
        }

        /// <summary>
        /// The ground outside a tube's portal: a line through the ground 10–30 m out along the tube's end direction (where the road
        /// comes in), read at the portal; +∞ when the tube is too short to have a direction. Never under the lowest of those samples:
        /// where the ground rises away from the portal (the road out crosses another road and climbs a hillside) the line read at 0 m
        /// fell under any ground there (Ål, Hallingdal 2026-12-15: 194.4 m read at a portal on 198.8 m of ground).
        /// </summary>
        internal static double OutsideGround(List<double2> samples, bool start, Func<Utm33, float> ground)
        {
            int n = samples.Count;
            if (n < 2) return double.PositiveInfinity;
            double2 end = start ? samples[0] : samples[n - 1], inner = start ? samples[1] : samples[n - 2];
            double2 dir = math.normalizesafe(end - inner);
            var xy = new List<double2>(5);
            for (double d = EndFitFrom; d <= EndFitTo + 1e-6; d += 5)
            {
                var q = end + dir * d;
                var u = new Utm33(q.x, q.y);
                xy.Add(new double2(d, ground(u)));
            }
            double v = FitAtZero(xy), low = double.PositiveInfinity;
            foreach (var p in xy) low = math.min(low, p.y);
            return double.IsNaN(v) ? double.PositiveInfinity : math.max(v, low);
        }

        /// <summary>Runs of one material shorter than <paramref name="min"/> samples take the material before them (or after, at the start).</summary>
        static void AbsorbShortRuns(float[] v, int min)
        {
            for (int i = 0; i < v.Length;)
            {
                int j = i;
                while (j < v.Length && v[j] == v[i]) j++;
                if (j - i < min && (i > 0 || j < v.Length))
                {
                    // The nearer width of the two neighbours (a step back to where it was, not a notch).
                    float fill = i > 0 && j < v.Length ? (math.abs(v[i - 1] - v[i]) <= math.abs(v[j] - v[i]) ? v[i - 1] : v[j]) : i > 0 ? v[i - 1] : v[j];
                    for (int k = i; k < j; k++) v[k] = fill;
                }
                i = j;
            }
        }

        static void AbsorbShortRuns(bool[] v, int min)
        {
            for (int i = 0; i < v.Length;)
            {
                int j = i;
                while (j < v.Length && v[j] == v[i]) j++;
                if (j - i < min && (i > 0 || j < v.Length))
                {
                    bool fill = i > 0 ? v[i - 1] : v[j];
                    for (int k = i; k < j; k++) v[k] = fill;
                }
                i = j;
            }
        }

        /// <summary>
        /// The bridge spans of a way (bridges.js, roads.js prepareChunkRoads): a tagged way end to end, else wherever it
        /// crosses water (a ford never). Fills the per-sample flags; <paramref name="along"/> is the distance along the
        /// samples, <paramref name="wetAt"/> which samples are over water (for the deck clearance).
        /// </summary>
        internal static List<BridgeSpan> FindBridges(RoadWay way, LaneSpec spec, List<double2> samples, Func<Utm33, float> ground, Func<double2, bool> wet,
            bool[] bridge, bool[] pier, out double[] along, out bool[] wetAt, Func<double[], bool[]> dryCore = null, Func<int, bool> blocked = null)
        {
            int n = samples.Count;
            along = new double[n];
            for (int i = 1; i < n; i++) along[i] = along[i - 1] + math.distance(samples[i], samples[i - 1]);
            wetAt = new bool[n];
            bool[] core;
            if (Bridges.IsBridgeTag(way.Tags))
            {
                core = new bool[n];
                for (int i = 0; i < n; i++) { core[i] = true; if (wet != null) wetAt[i] = wet(samples[i]); }
            }
            else
            {
                core = wet != null && !Bridges.IsFord(way.Tags) ? Bridges.WetCore(samples, along, wet, spec.Cut + 4, p => ground(new Utm33(p.x, p.y)), wetAt) : new bool[n];
                // Over another road with no bridge tag, where the ground says the road passes over it (RoadNetwork.DryCore).
                var dry = dryCore?.Invoke(along);
                if (dry != null) for (int i = 0; i < n; i++) core[i] |= dry[i];
            }
            return Bridges.MarkSpans(along, core, bridge, pier, blocked);
        }

        /// <summary>
        /// Two regions gave a way two heights where it crosses their border (they take the same pin, but a deck's heights hang on the roads and decks around it, and neither region knows all of them: Drammensbrua on a phone, 0.8 m): the
        /// car fell or jumped there. Each side comes a part of the way (half, where both have room), fading over <see cref="BorderRun"/> m or at <see cref="BorderGrade"/>, not past the first node shared with another road. Both tiles at the border see both sides, so they agree.
        /// </summary>
        public static void MeetAtBorder(double[] h, List<float> s, List<(long key, int sample)> shared, int at, double up)
        {
            if (!(math.abs(up) < 20)) return; double run = math.min(TilePad, math.max(BorderRun, math.abs(up) / 2 / BorderGrade)); int lo = 0, hi = h.Length - 1;
            foreach (var (_, smp) in shared) { if (smp < at) lo = math.max(lo, smp); if (smp > at) hi = math.min(hi, smp); }
            double before = math.min(run, s[at] - s[lo]), after = math.min(run, s[hi] - s[at]);
            if (before + after < 1) return; if (math.abs(up) < 1e-3) up = 0; double mine = up * before / (before + after), theirs = up - mine;   // a side with a node close by has less room
            if (before > 0) for (int i = at; i >= lo && s[at] - s[i] < before; i--) { double f = 1 - (s[at] - s[i]) / before; h[i] += mine * f * f * (3 - 2 * f); }
            for (int i = at + 1; i <= hi && s[i] - s[at] < after; i++) { double f = 1 - (s[i] - s[at]) / after; h[i] -= theirs * f * f * (3 - 2 * f); }
            // Where it is steep right there (a tunnel's mouth 12 m before the border, whose height the pin on the border does not know: 4 m down in 10 m, 63.46307, 9.44045) the road goes evenly over the shortest stretch that is not (<see cref="BorderSteep"/>), or the least steep there is, at most <see cref="BorderOff"/> m off its height. Only from <see cref="BorderJump"/> on: steep roads there are.
            double Steepest(int from, int to) { double g = 0; for (int i = from; i < to; i++) if (s[i + 1] - s[i] > 0.5f) g = math.max(g, math.abs(h[i + 1] - h[i]) / (s[i + 1] - s[i])); return g; }
            int a0 = at, b0 = at; while (a0 > lo && s[at] - s[a0 - 1] <= BorderReach) a0--; while (b0 < hi && s[b0 + 1] - s[at] <= BorderReach) b0++;
            int near0 = at, near1 = at; while (near0 > a0 && s[at] - s[near0] < 15) near0--; while (near1 < b0 && s[near1] - s[at] < 15) near1++;
            if (Steepest(near0, near1) <= BorderJump) return; double best = double.MaxValue; int ba = a0, bb = b0;
            for (int i = at; i >= a0; i--)
                for (int k = at; k <= b0; k++)
                {
                    double len = s[k] - s[i]; if (len < 5) continue; double off = 0; for (int m = i + 1; m < k; m++) off = math.max(off, math.abs(math.lerp(h[i], h[k], (s[m] - s[i]) / len) - h[m])); if (off > BorderOff) continue; double line = math.abs(h[k] - h[i]) / len, g = math.max(line, math.max(Steepest(a0, i), Steepest(k, b0))), cost = g <= BorderSteep ? len * 1e-6 : g; if (cost < best) { best = cost; ba = i; bb = k; }
                }
            double from0 = h[ba], to0 = h[bb]; for (int i = ba + 1; i < bb; i++) h[i] = math.lerp(from0, to0, (s[i] - s[ba]) / (s[bb] - s[ba]));
        }
        const double BorderRun = 30, BorderGrade = 0.03, BorderReach = 90, BorderJump = 0.25, BorderSteep = 0.15, BorderOff = 4;

        /// <summary>A way's consecutive pieces (meeting where it crosses a region border) as one piece: one line through the border.</summary>
        static NetPiece Joined(List<NetPiece> parts)
        {
            var first = parts[0]; var last = parts[parts.Count - 1];
            var j = new NetPiece
            {
                Way = first.Way, Raw = first.Raw, Part = first.Part, Tunnel = first.Tunnel, Class = first.Class, RawLength = first.RawLength, WayLength = first.WayLength,
                Spec = first.Spec, Ring = first.Ring, StartsWayEnd = first.StartsWayEnd, EndsWayEnd = last.EndsWayEnd, SightKmh = first.SightKmh,
                Points = new List<double2>(), Nodes = new List<(long, int)>(), Shared = new List<(long, int)>(), Min = first.Min, Max = first.Max,
            };
            var h = new List<double>(); var s = new List<float>(); var cov = new List<bool>(); var br = new List<bool>(); var no = new List<bool>(); bool anyNo = false; var pr = new List<bool>(); var sight = new List<bool>(); var bank = new List<float>(); var axis = new List<double2>(); bool anyAxis = false;
            bool allSight = true; List<(int at, double step)> steps = null;
            foreach (var pc in parts)
            {
                int skip = j.Points.Count > 0 ? 1 : 0, off = j.Points.Count - skip;
                if (skip > 0) (steps ??= new List<(int, double)>(1)).Add((off, pc.Heights[0] - h[h.Count - 1]));
                for (int i = skip; i < pc.Points.Count; i++)
                {
                    j.Points.Add(pc.Points[i]); h.Add(pc.Heights[i]); s.Add(pc.S[i]); cov.Add(pc.Covered[i]); br.Add(pc.Bridge[i]); pr.Add(pc.Pier[i]);
                    sight.Add(pc.Sight != null && pc.Sight[i]);
                    bank.Add(pc.Bank != null ? pc.Bank[i] : 0f);
                    axis.Add(pc.PierAxis != null ? pc.PierAxis[i] : double2.zero); anyAxis |= pc.PierAxis != null;
                    no.Add(pc.NoPier != null && pc.NoPier[i]); anyNo |= pc.NoPier != null;
                }
                allSight &= pc.Sight != null;
                if (pc.Nodes != null) foreach (var (node, smp) in pc.Nodes) if (smp >= skip) j.Nodes.Add((node, off + smp));
                foreach (var (node, smp) in pc.Shared) if (smp >= skip) j.Shared.Add((node, off + smp));
                j.Min = math.min(j.Min, pc.Min); j.Max = math.max(j.Max, pc.Max);
            }
            j.Heights = h.ToArray(); if (steps != null) foreach (var (at, up) in steps) MeetAtBorder(j.Heights, s, j.Shared, at, up);
            j.S = s.ToArray(); j.Covered = cov.ToArray(); j.Bridge = br.ToArray(); j.Pier = pr.ToArray();
            j.Sight = allSight ? sight.ToArray() : null;
            j.Bank = bank.ToArray();
            j.PierAxis = anyAxis ? axis.ToArray() : null; j.NoPier = anyNo ? no.ToArray() : null;
            // A tube across a region border: its depth (the daylight) and its joints, or a joint in the rock was drawn as a portal in the border's tile.
            j.JointStart = first.JointStart; j.JointEnd = last.JointEnd;
            if (first.Depth != null)
            {
                var depth = new List<float>();
                foreach (var pc in parts) for (int i = depth.Count > 0 ? 1 : 0; i < pc.Points.Count; i++) depth.Add(pc.Depth != null ? pc.Depth[i] : 0f);
                j.Depth = depth.ToArray();
            }
            j.OpenStart = first.OpenStart; j.OpenEnd = last.OpenEnd;   // counted from the joined piece's own ends
            return j;
        }

        /// <summary>
        /// Split a network piece into junction-to-junction links (both directions). Junctions are the OSM nodes shared with another
        /// way (exactly on their samples) and the piece's ends: the way's ends, or where it crosses into the next region (a node
        /// of the link graph there too, so a walk goes on into the next region's piece).
        /// </summary>
        void AddLinks(NetPiece g, bool[] pavedAt, float[] widthAt, int pavedOffset, List<long> tileLinks)
        {
            var way = g.Raw;
            string kind = way.Tags["highway"];
            var cuts = new List<(long node, int index)>();
            int last = g.Points.Count - 1;
            void Cut(long key, int index, Utm33 at) { if (cuts.Count > 0 && cuts[cuts.Count - 1].index == index) return; cuts.Add((key, index)); nodes[key] = at; }
            var p0 = new Utm33(g.Points[0].x, g.Points[0].y);
            Cut(g.StartsWayEnd ? NodeKey(way.Nodes[0]) : NodeKey(p0), 0, g.StartsWayEnd ? way.Nodes[0] : p0);
            foreach (var (node, smp) in g.Shared)
                if (smp > 0 && smp < last) Cut(node, smp, new Utm33(g.Points[smp].x, g.Points[smp].y));
            var pn = new Utm33(g.Points[last].x, g.Points[last].y);
            Cut(g.EndsWayEnd ? NodeKey(way.Nodes[way.Nodes.Count - 1]) : NodeKey(pn), last, g.EndsWayEnd ? way.Nodes[way.Nodes.Count - 1] : pn);
            bool barred = IsBarred(way.Tags), tunnel = g.Tunnel == TunnelKind.Tube;
            byte cls = ClassOf(kind);
            bool ring = g.Ring;
            sbyte oneway = (sbyte)TrafficOnewayOf(way, ring);
            short kmh = (short)math.clamp(way.Maxspeed, 0, 200);
            byte lanes = (byte)(way.Tags.TryGetValue("lanes", out var lt) && int.TryParse(lt, out var ln) ? math.clamp(ln, 0, 16) : 0);
            var access = AccessOf(way.Tags);
            for (int c = 0; c + 1 < cuts.Count; c++)
            {
                var (a, ia) = cuts[c]; var (b, ib) = cuts[c + 1];
                if (ib <= ia || a == b) continue;
                // The cut's sample index tells apart links of one way between the same two nodes (the two halves of a roundabout ring with
                // one arm node besides its start: one key dropped the second half, 2026-12-20 traffic P0); 0 for the first cut, as before.
                long lk = LinkKey(math.min(a, b), math.max(a, b)) ^ way.Id ^ (ia * unchecked((long)0x9E3779B97F4A7C15UL));
                if (linkRefs.TryGetValue(lk, out var existing)) { linkRefs[lk] = (existing.fwd, existing.back, existing.refs + 1); tileLinks.Add(lk); continue; }
                var pts = g.Points.GetRange(ia, ib - ia + 1);
                var hs = new float[pts.Count];
                for (int i = 0; i < hs.Length; i++) hs[i] = (float)g.Heights[ia + i];
                float length = 0, turn = 0;
                for (int i = 1; i < pts.Count; i++)
                {
                    length += (float)math.distance(pts[i], pts[i - 1]);
                    if (i + 1 < pts.Count)
                    {
                        var u = pts[i] - pts[i - 1]; var v = pts[i + 1] - pts[i];
                        turn += (float)math.abs(math.atan2(u.x * v.y - u.y * v.x, math.dot(u, v)));
                    }
                }
                if (length < 1f) continue;
                int pavedCount = 0;
                for (int i = ia; i <= ib; i++) if (pavedAt[pavedOffset + i]) pavedCount++;
                bool paved = pavedCount * 2 >= ib - ia + 1;   // a link carries its majority material
                float half = 0;
                for (int i = ia; i <= ib; i++) half += LaneSpec.OfWidth(widthAt[pavedOffset + i]).Half;
                half /= ib - ia + 1;
                var fwd = new RoadLink { Id = way.Id, From = a, To = b, Length = length, Curvature = turn / (length / 100f), Climb = math.abs(hs[hs.Length - 1] - hs[0]) / length, Paved = paved, Barred = barred, Tunnel = tunnel, RoadClass = cls, Points = pts, Heights = hs,
                    Oneway = oneway, Roundabout = ring, Kmh = kmh, Half = half, Lanes = lanes, Access = access };
                var backPts = new List<double2>(pts); backPts.Reverse();
                var backHs = (float[])hs.Clone(); System.Array.Reverse(backHs);
                var back = new RoadLink { Id = way.Id, From = b, To = a, Length = length, Curvature = fwd.Curvature, Climb = fwd.Climb, Paved = paved, Barred = barred, Tunnel = tunnel, RoadClass = cls, Points = backPts, Heights = backHs,
                    Oneway = (sbyte)-oneway, Roundabout = ring, Kmh = kmh, Half = half, Lanes = lanes, Access = access };
                Outgoing(a).Add(fwd); Outgoing(b).Add(back);
                linkRefs[lk] = (fwd, back, 1);
                tileLinks.Add(lk);
            }
        }

        List<RoadLink> Outgoing(long node) { if (!links.TryGetValue(node, out var l)) links[node] = l = new List<RoadLink>(4); return l; }

        /// <summary>Links leaving a node (both directions of every way through it), or null for an unknown node.</summary>
        public IReadOnlyList<RoadLink> LinksFrom(long node) => links.TryGetValue(node, out var l) ? l : null;

        /// <summary>From this much road on (m, every branch counted) a side of a start leads somewhere (<see cref="WayOut"/>).</summary>
        public const float LeadsOn = 1000f;

        /// <summary>
        /// The way out of a blind alley (owner 2026-12-27: a free start stood at the end of a cul-de-sac facing its end): the direction (east, north) along the road
        /// <paramref name="way"/> at <paramref name="p"/> whose side leads on, when the other one ends within <see cref="LeadsOn"/> m of road, all its branches counted; where
        /// both end, the side with clearly more road. Zero: both lead on, a one-way road, or the road is not in the network.
        /// </summary>
        public double2 WayOut(Utm33 p, long way)
        {
            RoadLink on = null; int at = 0; double best = 30 * 30;
            foreach (var r in linkRefs.Values)
            {
                var l = r.fwd;
                if (l == null || l.Id != way || l.Points == null) continue;
                for (int i = 0; i + 1 < l.Points.Count; i++)
                {
                    double2 a = l.Points[i], ab = l.Points[i + 1] - a, ap = new double2(p.E, p.N) - a;
                    double d2 = math.lengthsq(ap - ab * math.saturate(math.dot(ap, ab) / math.max(math.lengthsq(ab), 1e-9)));
                    if (d2 < best) { best = d2; on = l; at = i; }
                }
            }
            if (on == null || on.Oneway != 0) return default;
            float ahead = 0; for (int i = at; i + 1 < on.Points.Count; i++) ahead += (float)math.distance(on.Points[i], on.Points[i + 1]);
            float to = Beyond(on, on.To, ahead), from = Beyond(on, on.From, on.Length - ahead);
            if (to >= LeadsOn && from >= LeadsOn || math.max(to, from) < 1.5f * math.min(to, from)) return default;
            return math.normalizesafe(on.Points[at + 1] - on.Points[at]) * (to > from ? 1 : -1);
        }

        /// <summary>Metres of road beyond <paramref name="node"/> without going back over <paramref name="from"/>, every branch once, <paramref name="sofar"/> counted in; stops at <see cref="LeadsOn"/>.</summary>
        float Beyond(RoadLink from, long node, float sofar)
        {
            var seen = new HashSet<(long way, long a, long b)>(); var todo = new Queue<long>();
            static (long, long, long) KeyOf(RoadLink l) => (l.Id, math.min(l.From, l.To), math.max(l.From, l.To));
            seen.Add(KeyOf(from)); todo.Enqueue(node);
            while (todo.Count > 0 && sofar < LeadsOn)
                if (LinksFrom(todo.Dequeue()) is IReadOnlyList<RoadLink> next)
                    foreach (var l in next)
                        if (l.Oneway >= 0 && seen.Add(KeyOf(l))) { sofar += l.Length; todo.Enqueue(l.To); }
            return sofar;
        }
        /// <summary>Every node with links leaving it (the loaded link graph; Rally.Traffic.TrafficNet snapshots it).</summary>
        public IReadOnlyCollection<long> LinkNodes => links.Keys;
        public bool TryNodePosition(long node, out Utm33 p) => nodes.TryGetValue(node, out p);

        /// <summary>The junction node nearest to a point within <paramref name="limit"/> m, or 0 when none (a walk's start).</summary>
        public long NearestNode(Utm33 p, double limit = 400)
        {
            long best = 0; double bestD = limit * limit;
            foreach (var kv in nodes)
            {
                var d = kv.Value.Minus(p); double d2 = math.lengthsq(d);
                if (d2 < bestD && links.ContainsKey(kv.Key)) { bestD = d2; best = kv.Key; }
            }
            return best;
        }

        /// <summary>True once a tile's road answer has been registered (even an empty one): the endless start waits for these.</summary>
        /// <summary>The tile's roads are all in (graded to the end: <see cref="SetTileSteps"/> registers a tile when it starts).</summary>
        public bool HasTile(TileKey key) => complete.Contains(key);
        readonly HashSet<TileKey> complete = new HashSet<TileKey>();

        /// <summary>
        /// The junction-to-junction link nearest to a point within <paramref name="limit"/> m (barred links skipped unless
        /// <paramref name="withBarred"/>: free drive's animals plan trunk roads like the E6 too),
        /// with the index of its closest graded sample. An endless stage starts here rather than at the nearest
        /// junction node: on a long rural road the junctions can be kilometres apart while the road is metres away.
        /// One pass over every link, so call it once per stage, not per frame.
        /// </summary>
        public RoadLink NearestLink(Utm33 p, double limit, out int sample, bool withBarred = false)
        {
            RoadLink best = null; sample = 0;
            double bestD = limit * limit;
            var q = new double2(p.E, p.N);
            foreach (var r in linkRefs.Values)
            {
                var l = r.fwd;
                if (l.Barred && !withBarred) continue;
                for (int i = 0; i < l.Points.Count; i++)
                {
                    double d = math.distancesq(l.Points[i], q);
                    if (d < bestD) { bestD = d; best = l; sample = i; }
                }
            }
            return best;
        }

        /// <summary>
        /// Every link (its forward copy) that comes within <paramref name="limit"/> m of a point: the GPS matcher's candidates (Rally.Track.GpsMatcher),
        /// asked once per fix. A link too far off is told from its first point and its length alone.
        /// </summary>
        public void LinksNear(double2 p, double limit, List<RoadLink> output)
        {
            output.Clear();
            foreach (var r in linkRefs.Values)
            {
                var l = r.fwd;
                if (math.distance(l.Points[0], p) > l.Length + limit) continue;
                for (int i = 1; i < l.Points.Count; i++)
                {
                    double2 a = l.Points[i - 1], ab = l.Points[i] - a;
                    double t = math.saturate(math.dot(p - a, ab) / math.max(math.lengthsq(ab), 1e-9));
                    if (math.distancesq(a + ab * t, p) <= limit * limit) { output.Add(l); break; }
                }
            }
        }

        /// <summary>The tile holds its regions' networks no more (<see cref="HoldRegions"/>).</summary>
        void LetGo(TileKey key)
        {
            if (!regionsByTile.TryGetValue(key, out var regions)) return;
            regionsByTile.Remove(key);
            foreach (var r in regions)
                if (networkUse.TryGetValue(r, out var u))
                {
                    networkUse[r] = u - 1;
                    if (u - 1 > 0) continue;
                    if (!networks.ContainsKey(r)) networkUse.Remove(r);   // held but never built
                    else if (!idleNetworks.Contains(r)) idleNetworks.Add(r);
                }
            TrimNetworks();
        }

        public void RemoveTile(TileKey key)
        {
            complete.Remove(key);
            inputs.Remove(key);
            LetGo(key); DropStrips(key);
            if (waysByTile.TryGetValue(key, out var ways))
            {
                waysByTile.Remove(key);
                foreach (var id in ways) if (wayOf[id].tiles > 1) wayOf[id] = (wayOf[id].way, wayOf[id].tiles - 1); else wayOf.Remove(id);
            }
            if (!byTile.TryGetValue(key, out var owned)) return;
            foreach (int h in owned)
            {
                ref var seg = ref SegAt(h);
                long bk = BucketOf((seg.A + seg.B) / 2);
                if (seg.Bridge) { BridgeSegmentCount--; RemoveFrom(deckBuckets, bk, h); }
                if (seg.Tunnel) { TunnelSegmentCount--; RemoveFrom(tunnelBuckets, bk, h); }
                if (Sunken(seg)) { LowSegmentCount--; RemoveFrom(lowBuckets, bk, h); }
                Version++;
                seg = default; freeSegs.Push(h);
                if (!buckets.TryGetValue(bk, out var list)) continue;
                list.Remove(h);
                if (list.Count == 0) buckets.Remove(bk);
            }
            SegmentCount -= owned.Count;
            byTile.Remove(key);
            surfaceByTile.Remove(key);
            foreach (var lk in linksByTile[key])
            {
                if (!linkRefs.TryGetValue(lk, out var r)) continue;
                if (r.refs > 1) { linkRefs[lk] = (r.fwd, r.back, r.refs - 1); continue; }
                linkRefs.Remove(lk);
                if (links.TryGetValue(r.fwd.From, out var la)) { la.Remove(r.fwd); if (la.Count == 0) links.Remove(r.fwd.From); }
                if (links.TryGetValue(r.back.From, out var lb)) { lb.Remove(r.back); if (lb.Count == 0) links.Remove(r.back.From); }
            }
            linksByTile.Remove(key);
        }

        /// <summary>roads.js RoadNetwork.nearest: the closest segment in the buckets within `limit`; side from the left normal (−tz, tx).</summary>
        public bool Nearest(Utm33 p, double limit, out RoadHit hit) => Nearest(p, limit, RoadLayer.Any, out hit);

        /// <summary>
        /// Any segment within <paramref name="limit"/> (the buckets <see cref="Nearest(Utm33, double, out RoadHit)"/> scans, stopping at
        /// the first): the splat's tree budget asks it for 1 024 squares a tile with a 260 m limit, ~12 × 12 buckets each.
        /// </summary>
        public bool AnyNear(Utm33 p, double limit)
        {
            var q = new double2(p.E, p.N);
            int bx0 = (int)math.floor((q.x - limit - SegReach) / Cell), bx1 = (int)math.floor((q.x + limit + SegReach) / Cell);
            int bz0 = (int)math.floor((q.y - limit - SegReach) / Cell), bz1 = (int)math.floor((q.y + limit + SegReach) / Cell);
            for (int bz = bz0; bz <= bz1; bz++)
                for (int bx = bx0; bx <= bx1; bx++)
                {
                    if (!buckets.TryGetValue(Key(bx, bz), out var list)) continue;
                    for (int i = 0; i < list.Count; i++)
                    {
                        ref var seg = ref SegAt(list[i]);
                        double2 ab = seg.B - seg.A;
                        double l2 = math.lengthsq(ab); if (l2 == 0) l2 = 1;
                        double t = math.clamp(math.dot(q - seg.A, ab) / l2, 0, 1);
                        if (math.distance(q, seg.A + ab * t) <= limit) return true;
                    }
                }
            return false;
        }

        /// <summary><see cref="Nearest(Utm33, double, out RoadHit)"/> over the roads on the ground or the bridge decks only.</summary>
        public bool Nearest(Utm33 p, double limit, RoadLayer layer, out RoadHit hit) => Nearest(p, limit, layer, 0, out hit);

        /// <summary>The OSM highway class of a way whose region network is loaded (its <c>highway</c> tag), or null (GameController.RoadsideWinter: the winter class under the car).</summary>
        public string KindOf(long way) => WayOf(way)?.Kind;

        /// <summary>A paved town street: a kerb at its side, not a gravel shoulder.</summary>
        public bool Kerbed(long way) => IsStreet(WayOf(way));

        /// <summary>A loaded way is a roundabout's ring (driven along the way: anticlockwise in Norway).</summary>
        public bool Ring(long way) => WayOf(way) is RoadWay w && IsRoundabout(w);

        /// <summary>A loaded way's one-way sense (OSM <c>oneway</c>: +1 along the way, −1 against it), 0 two-way or unknown (SignalPlacement: exit-only arms).</summary>
        public int WayOneway(long way)
        {
            if (WayOf(way) is RoadWay known) return OnewayOf(known);
            foreach (var input in inputs.Values) foreach (var w in input.data.Ways) if (w.Id == way) return OnewayOf(w);   // tiles drawn without a region network (tests)
            return 0;
        }

        /// <summary>
        /// <see cref="Nearest(Utm33, double, RoadLayer, out RoadHit)"/> ignoring way <paramref name="exclude"/> (0: none): the roads near a
        /// way's own samples (the continuity survey's notes on its gaps).
        /// </summary>
        public bool Nearest(Utm33 p, double limit, RoadLayer layer, long exclude, out RoadHit hit) => Nearest(p, limit, layer, exclude, null, out hit);

        /// <summary>
        /// <see cref="Nearest(Utm33, double, RoadLayer, out RoadHit)"/> over the ways a car may use (<see cref="CarWay"/>: not a pedestrian
        /// street or a busway; paths and footways are area polygons, never segments): where a free-drive or <c>&amp;at=</c> start goes
        /// (Gameplay StartSnap, plan_20261214_start_here). Called once per start, so a wide <paramref name="limit"/> is fine.
        /// </summary>
        public bool NearestCarRoad(Utm33 p, double limit, RoadLayer layer, out RoadHit hit) => Nearest(p, limit, layer, 0, CarWay, out hit);

        /// <summary><see cref="ILowerRoads"/>: as CarveJob, over the same segments.</summary>
        public float LowestBand(Utm33 p)
        {
            if (!LowerRoads.KeepDown) return float.PositiveInfinity;
            var q = new double2(p.E, p.N); float low = float.PositiveInfinity; const double most = RoadConstants.MaxHalf + 6;
            void Ask(double2 a, double2 b, float ya, float yb, float ba, float bb, double keeps, float cross)
            {
                double2 ab = b - a, w = q - a; double len = math.length(ab); if (len < 1e-3) return; double along = (w.x * ab.x + w.y * ab.y) / len; if (along < -CarveSegment.KeepPast || along > len + CarveSegment.KeepPast) return;
                double t = math.saturate(along / len); double2 c = a + ab * t; if (math.distancesq(q, c) > keeps * keeps) return; float u = (float)((ab.x * (q.y - c.y) - ab.y * (q.x - c.x)) / len);
                low = math.min(low, math.lerp(ya, yb, (float)t) + (cross > 0 ? RoadConstants.BankHeight(math.lerp(ba, bb, (float)t), u, cross) : 0));
            }
            int bx0 = (int)math.floor((q.x - most - SegReach) / Cell), bx1 = (int)math.floor((q.x + most + SegReach) / Cell), bz0 = (int)math.floor((q.y - most - SegReach) / Cell), bz1 = (int)math.floor((q.y + most + SegReach) / Cell);
            for (int bz = bz0; bz <= bz1; bz++)
                for (int bx = bx0; bx <= bx1; bx++)
                {
                    long key = Key(bx, bz);
                    if (buckets.TryGetValue(key, out var list))
                        for (int i = 0; i < list.Count; i++)
                        {
                            ref var seg = ref SegAt(list[i]); if (seg.Bridge || seg.Tunnel || math.abs(seg.A.x - q.x) > 24 || math.abs(seg.A.y - q.y) > 24) continue;
                            float flat = RoadConstants.FlatHalf(seg.Lanes.Half) + RoadConstants.CarveApron; Ask(seg.A, seg.B, seg.Ya + RoadConstants.RoadLift + RoadConstants.CarveLift, seg.Yb + RoadConstants.RoadLift + RoadConstants.CarveLift, seg.Ba, seg.Bb, flat, flat);
                        }
                    if (kerbSegments == 0) continue;
                    foreach (var pt in patchTiles)
                    {
                        if (!pt.KerbIn(bx, bz)) continue; int ci = Array.BinarySearch(pt.KerbCells, key); if (ci < 0) continue;
                        for (int e = pt.KerbStart[ci]; e < pt.KerbStart[ci + 1]; e++)
                        {
                            var jp = pt.Patches[pt.KerbPatch[e]]; int c = pt.KerbChain[e], k = pt.KerbK[e];
                            Ask(jp.KerbP[c][k], jp.KerbP[c][k + 1], KerbTerrace(jp.KerbY[c][k]), KerbTerrace(jp.KerbY[c][k + 1]), 0, 0, jp.KerbFlat > 0 ? jp.KerbFlat : CarveSegment.KerbKeep, 0);
                        }
                    }
                }
            return low;
        }

        /// <summary><see cref="ILowerRoads"/>: as CarveJob, over the same segments.</summary>
        public float MouthCut(Utm33 p, float ground)
        {
            var q = new double2(p.E, p.N); float low = float.PositiveInfinity; const double most = RoadConstants.MaxHalf + 6 + RoadConstants.MaxEarthwork;
            int bx0 = (int)math.floor((q.x - most - SegReach) / Cell), bx1 = (int)math.floor((q.x + most + SegReach) / Cell), bz0 = (int)math.floor((q.y - most - SegReach) / Cell), bz1 = (int)math.floor((q.y + most + SegReach) / Cell);
            for (int bz = bz0; bz <= bz1; bz++)
                for (int bx = bx0; bx <= bx1; bx++)
                {
                    if (!buckets.TryGetValue(Key(bx, bz), out var list)) continue;
                    for (int i = 0; i < list.Count; i++)
                    {
                        ref var seg = ref SegAt(list[i]); if (seg.Bridge || seg.Tunnel || math.abs(seg.A.x - q.x) > 40 || math.abs(seg.A.y - q.y) > 40) continue;
                        uint body = BodyFlags(list[i]); if ((body & RoadBody.Mouth) == 0) continue;
                        double2 ab = seg.B - seg.A, w = q - seg.A; double len = math.length(ab); if (len < 1e-3) continue; double t = math.saturate(math.dot(w, ab) / (len * len)); double2 c = seg.A + ab * t;
                        float band = RoadConstants.FlatHalf(seg.Lanes.Half) + RoadConstants.CarveApron, x = (float)math.distance(q, c) - band, u = (float)((ab.x * (q.y - c.y) - ab.y * (q.x - c.x)) / len); if (x <= 0 || x >= RoadConstants.MaxEarthwork) continue;
                        float top = math.lerp(seg.Ya, seg.Yb, (float)t) + RoadConstants.RoadLift + RoadConstants.CarveLift + RoadConstants.BankHeight(math.lerp(seg.Ba, seg.Bb, (float)t), u, band);
                        if (top < ground && RoadBody.Claims(top, ground, x, body, u, RoadConstants.MaxEarthwork)) low = math.min(low, RoadBody.Height(top, ground, x, body, u, RoadConstants.MaxEarthwork));
                    }
                }
            return low;
        }

        /// <summary>A tile's tube pieces with their distance from the mouths, for the signs a tunnel must have (Rally.World.TubeEquipment).</summary>
        public void TubesIn(TileKey key, List<TubeStretch> output)
        {
            if (!byTile.TryGetValue(key, out var list)) return;
            foreach (int i in list)
            {
                ref var s = ref SegAt(i); if (!s.Tunnel) continue;
                var way = WayOf(s.Id); if (way == null) continue;
                string one = way.Tag("oneway"), kind = way.Kind ?? "";
                bool all = !(kind == "service" || kind == "track" || kind == "pedestrian" || kind == "busway" || kind == "residential" || kind == "living_street");
                output.Add(new TubeStretch { A = s.A, B = s.B, Ya = s.Ya, Yb = s.Yb, Da = s.Da, Db = s.Db, Oneway = one == "yes" || one == "1" || one == "true" ? 1 : one == "-1" ? -1 : 0, NoStation = all && way.Tag(TubeTags.StationTag) == "none" });
            }
        }

        /// <summary><see cref="ITubeLevels"/>: the nearest tunnel road that is not way <paramref name="exclude"/> (TileWorld.TubeAtLevel).</summary>
        public bool NearestTubeExcept(Utm33 p, double limit, long exclude, out RoadHit hit) => Nearest(p, limit, RoadLayer.Tunnel, exclude, out hit);
        public bool NearestAtLevel(Utm33 p, double limit, RoadLayer layer, float level, out RoadHit hit) => Nearest(p, limit, layer, 0, null, out hit, (float)(level - RoadConstants.PassOver), (float)(level + RoadConstants.PassOver));

        /// <summary><see cref="IDeckLevels"/>. Where no deck covers the point it costs one look through the deck segments near it, as the nearest deck did.</summary>
        public bool HighestDeck(Utm33 p, double limit, float most, float same, out RoadHit hit)
        {
            var q = new double2(p.E, p.N); float top = float.NegativeInfinity;
            int bx0 = (int)math.floor((q.x - limit - SegReach) / Cell), bx1 = (int)math.floor((q.x + limit + SegReach) / Cell);
            int bz0 = (int)math.floor((q.y - limit - SegReach) / Cell), bz1 = (int)math.floor((q.y + limit + SegReach) / Cell);
            for (int bz = bz0; bz <= bz1; bz++)
                for (int bx = bx0; bx <= bx1; bx++)
                {
                    if (!deckBuckets.TryGetValue(Key(bx, bz), out var list)) continue;
                    for (int i = 0; i < list.Count; i++)
                    {
                        ref var seg = ref SegAt(list[i]);
                        double2 ab = seg.B - seg.A; double l2 = math.lengthsq(ab);
                        double tRaw = l2 == 0 ? 0 : math.dot(q - seg.A, ab) / l2, t = math.clamp(tRaw, 0, 1); float y = (float)math.lerp(seg.Ya, seg.Yb, t);
                        // Past its end a deck reaches as far as in Nearest, at a bend a little further; its next segment, 5 m in, is not over the point (EndsAnswer).
                        if (EndsAnswer && math.max(-tRaw, tRaw - 1) * math.sqrt(l2) > ((tRaw < 0 ? seg.EndA : seg.EndB) ? EndReach : BendReach)) continue;
                        if (y > top && y <= most && math.distance(q, seg.A + ab * t) <= RoadConstants.DeckHalf(seg.Lanes.Half)) top = y;
                    }
                }
            hit = default;
            return top > float.NegativeInfinity && Nearest(p, limit, RoadLayer.Deck, 0, null, out hit, top - same, most);
        }

        /// <summary>How far (m) past its end a way still answers for a point no other road's band covers (27 Dec 2026).</summary>
        const double EndReach = 0.75;
        /// <summary>Between two pieces of one way in a bend the point lies past the ends of both by up to this (m): 6 m to the side at 19 degrees.</summary>
        const double BendReach = 2;
        /// <summary>A/B switch for previews, the drive simulator and tests: false as before 2026-12-31.</summary>
        public static bool EndsAnswer = true;

        internal bool Nearest(Utm33 p, double limit, RoadLayer layer, long exclude, Func<long, bool> accept, out RoadHit hit, float lowest = float.NegativeInfinity, float highest = float.PositiveInfinity)
        {
            var q = new double2(p.E, p.N);
            // Only the buckets a segment within the limit can be in (by its middle: SegReach past the limit). It scanned ±1 bucket
            // whatever the limit (3 × 3 × 48 m for a 4 m question).
            int bx0 = (int)math.floor((q.x - limit - SegReach) / Cell), bx1 = (int)math.floor((q.x + limit + SegReach) / Cell);
            int bz0 = (int)math.floor((q.y - limit - SegReach) / Cell), bz1 = (int)math.floor((q.y + limit + SegReach) / Cell);
            // Ranked by the distance past the road's flat band, not to its centre line: where two roads overlap (a
            // junction) the point belongs to the road whose flat surface it is on, so a wide road's shoulder is not
            // handed to a narrow side road's falling verge. Away from junctions this is the nearest road as before.
            long gone0 = 0, gone1 = 0; double goneY = double.NaN;   // ways whose end the point lies past (below), and the height there
            for (int again = 0; ; again++)
            {
            int best = -1, bestEnd = -1, past0 = -1, past1 = -1, past2 = -1; double bestD = double.PositiveInfinity, bestT = 0, bestScore = double.PositiveInfinity, bestEndD = double.PositiveInfinity, bestEndT = 0;
            var index = layer == RoadLayer.Deck ? deckBuckets : layer == RoadLayer.Tunnel ? tunnelBuckets : buckets;
            for (int bz = bz0; bz <= bz1; bz++)
                for (int bx = bx0; bx <= bx1; bx++)
                {
                    if (!index.TryGetValue(Key(bx, bz), out var list)) continue;
                    for (int i = 0; i < list.Count; i++)
                    {
                        ref var seg = ref SegAt(list[i]);
                        if (exclude != 0 && seg.Id == exclude || gone0 != 0 && (seg.Id == gone0 || seg.Id == gone1)) continue;
                        if (accept != null && !accept(seg.Id)) continue;
                        if ((layer == RoadLayer.Ground && (seg.Bridge || seg.Tunnel)) || (layer == RoadLayer.Deck && !seg.Bridge) || (layer == RoadLayer.Tunnel && !seg.Tunnel)) continue;
                        double2 ab = seg.B - seg.A;
                        double l2 = math.lengthsq(ab); if (l2 == 0) l2 = 1;
                        double tRaw = math.dot(q - seg.A, ab) / l2, t = math.clamp(tRaw, 0, 1);
                        double d = math.distance(q, seg.A + ab * t);
                        if (d > limit) continue;
                        float y = (float)math.lerp(seg.Ya, seg.Yb, t); if (y < lowest || y > highest || math.abs(y - goneY) > 1) continue;   // (none left out: never)
                        // Past a way's end the road is not under the point (the next way's is, or none): no flat-band head start. A wide
                        // road's end cap won 2 m along a narrower way going on from it, at its end's height (Vallaviktunnelen, Granvin:
                        // the car 17 cm over the drawn carriageway, 2026-12-10). Nor strictly past a run's end where the way goes on in another run (RunA / RunB;
                        // on the joint itself both runs keep it, or the segment before the joint won there by its head start).
                        double score = t <= 0 && seg.EndA || t >= 1 && seg.EndB || tRaw < -Seg.RunPast / math.sqrt(l2) && seg.RunA || tRaw > 1 + Seg.RunPast / math.sqrt(l2) && seg.RunB ? d : d - RoadConstants.FlatHalf(seg.Lanes.Half);
                        if (score < bestScore) { bestScore = score; bestD = d; best = list[i]; bestT = t; }
                        if (t <= 0 && seg.EndA || t >= 1 && seg.EndB) { if (past0 < 0) past0 = list[i]; else if (past1 < 0) past1 = list[i]; else past2 = list[i]; }
                        // At a joint of two ways that are asked for apart (ground and deck, ground and tube) or that meet at a small angle the point may lie a hand's breadth past the end of both. No road is under it
                        // then by the rank above (a farther segment wins by its head start and is too far off): a slot across the outer part of the lane, metres deep at Hardangerbrua. The end reaches so far.
                        if (d < bestEndD && d <= RoadConstants.FlatHalf(seg.Lanes.Half) && math.max(-tRaw, tRaw - 1) * math.sqrt(l2) < EndReach) { bestEndD = d; bestEnd = list[i]; bestEndT = t; }
                    }
                }
            if (best < 0 || bestD > limit) { hit = default; return false; }
            // Past a deck's or a tube's end its next segment won by its head start, clamped to the joint 5 m further in: for up to a metre of road a car had the height there (after Tåsentunnelen, 59.95332, 10.76276:
            // a pit of 0.3 m). The end itself answers as far as it reaches; past that this way is not under the point, the next one is.
            if (EndsAnswer && (layer == RoadLayer.Deck || layer == RoadLayer.Tunnel) && (bestT <= 0 || bestT >= 1) && best != past0 && best != past1 && best != past2)
            {
                long id = SegAt(best).Id;
                if (past0 >= 0 && SegAt(past0).Id == id || past1 >= 0 && SegAt(past1).Id == id || past2 >= 0 && SegAt(past2).Id == id)
                {
                    if (bestEnd >= 0) return Hit(bestEnd, q, bestEndD, bestEndT, out hit);
                    if (again < 2) { if (again == 0) { gone0 = id; goneY = math.lerp(SegAt(best).Ya, SegAt(best).Yb, bestT); } else gone1 = id; continue; }
                }
            }
            if (bestEnd >= 0 && bestD > RoadConstants.FlatHalf(SegAt(best).Lanes.Half)) return Hit(bestEnd, q, bestEndD, bestEndT, out hit);
            return Hit(best, q, bestD, bestT, out hit);
            }
        }

        bool Hit(int h, double2 q, double bestD, double bestT, out RoadHit hit)
        {
            ref var best = ref SegAt(h);
            double2 dir = best.B - best.A;
            double len = math.length(dir); if (len == 0) len = 1;
            dir /= len;
            double2 point = best.A + (best.B - best.A) * bestT;
            double side = (q.x - point.x) * -dir.y + (q.y - point.y) * dir.x;
            hit = new RoadHit
            {
                Id = best.Id, Distance = bestD, Point = point, Tangent = dir, RoadY = (float)math.lerp(best.Ya, best.Yb, bestT),
                Half = best.Lanes.Half, Cut = best.Lanes.Cut, Tube = best.Lanes.Tube, Surface = best.Paved ? Surface.Asphalt : Surface.Gravel, Side = side >= 0 ? 1 : -1, Bridge = best.Bridge, Tunnel = best.Tunnel,
                Bank = math.lerp(best.Ba, best.Bb, (float)bestT), Depth = best.Tunnel ? math.lerp(best.Da, best.Db, (float)bestT) : 0f,
                Body = best.Bridge || best.Tunnel ? 0u : BodyFlags(h),
            };
            return true;
        }

        // ---- The road body's flags (plan_20261212_embankment) -----------------------------------------------------------------------

        /// <summary>The link's <c>&amp;ditch=off|shallow|deep</c> (A/B looks of the road body's ditches; the browser only, the editor answers "").</summary>
        static RoadGraph() { var d = RoadBody.DitchFromQuery(BrowserDom.UrlParams()); if (d.HasValue) RoadBody.Ditch = d.Value; }

        /// <summary>No ditch this far (m) from a bridge deck at the road's height: the approach's last metres meet the abutment.</summary>
        public const double DitchDeckClear = 10;
        /// <summary>A rock cut (steep back slope) this far (m) from a road tunnel at the road's height: the portal's forskjæring.</summary>
        public const double RockPortalReach = 30;
        /// <summary>So much further (m) a piece's cut is joined with the rock cut's (<see cref="RoadBody.Mouth"/>): as far as an earthwork reaches, and a piece more.</summary>
        public const double MouthMore = 20;
        /// <summary>A/B switch (PreviewShots -previewSplitCuts turns it off): the cuts by a tunnel's mouth joined.</summary>
        public static bool JoinCuts = true;

        /// <summary>
        /// What a way's road body may have (<see cref="Seg.Body"/>): <see cref="RoadBody.Body"/> always, ditches on a rural road
        /// (<see cref="RoadBody.Rural"/>: it has a mound; none on town streets), and on a roundabout ring none on its inside (the side its
        /// line turns to).
        /// </summary>
        static uint WayBody(RoadWay way, NetPiece pc)
        {
            uint body = RoadBody.Body;
            if (!RoadBody.Rural(way.Kind, way.Maxspeed, way.Tag("service"), way.Surface)) return body;
            body |= RoadBody.Ditches;
            if (pc.Ring && pc.Points.Count >= 3)
            {
                double turn = 0;
                for (int i = 0; i + 2 < pc.Points.Count; i++)
                {
                    double2 a = pc.Points[i + 1] - pc.Points[i], b = pc.Points[i + 2] - pc.Points[i + 1];
                    turn += a.x * b.y - a.y * b.x;
                }
                body &= ~(turn > 0 ? RoadBody.DitchLeft : RoadBody.DitchRight);
            }
            return body;
        }

        /// <summary>
        /// The flags a ground segment is carved with and the car's ground reads (RoadHit.Body): its <see cref="Seg.Body"/> under the ditch
        /// switch (<see cref="RoadBody.WithSwitch"/>), no ditch within <see cref="DitchDeckClear"/> of a bridge deck, and a rock back slope
        /// within <see cref="RockPortalReach"/> of a road tunnel (both only at about the road's own height: <see cref="RoadConstants.PassOver"/>).
        /// Worked out again whenever the graph changed (a deck or a tube may have come in since).
        /// </summary>
        uint BodyFlags(int h)
        {
            ref var seg = ref SegAt(h);
            if (seg.Body == 0) return 0;
            int at = Version * 3 + (int)RoadBody.Ditch;
            if (seg.BodyAt == at) return seg.BodyNow;
            uint f = RoadBody.WithSwitch(seg.Body);
            var mid = (seg.A + seg.B) * 0.5;
            double halfLen = 0.5 * math.distance(seg.A, seg.B);
            float y = 0.5f * (seg.Ya + seg.Yb);
            if ((f & RoadBody.Ditches) != 0 && BridgeSegmentCount > 0 && Nearest(new Utm33(mid.x, mid.y), halfLen + DitchDeckClear, RoadLayer.Deck, out var b)
                && math.abs(b.RoadY - y) < RoadConstants.PassOver)
                f &= ~(RoadBody.Ditches | RoadBody.Deep);
            if (TunnelSegmentCount > 0 && Nearest(new Utm33(mid.x, mid.y), halfLen + RockPortalReach + MouthMore, RoadLayer.Tunnel, out var t) && math.abs(t.RoadY - y) < RoadConstants.PassOver)
                f |= (t.Distance <= halfLen + RockPortalReach ? RoadBody.Rock : 0u) | (JoinCuts ? RoadBody.Mouth : 0u);
            seg.BodyNow = f; seg.BodyAt = at;
            return f;
        }

        /// <summary>
        /// Carve input for a tile: every segment whose reach touches the bounds, tile-local, ROAD_LIFT + CarveLift added (roads.js
        /// carvePolylines; the lift puts the terrain at the ribbon edge). A bridge span is a CarveSegment.DeckOnly out to the
        /// deck's half width: it carves nothing, wins the cells nearer to it than to the approach roads and marks its footprint.
        /// A tunnel segment is a CarveSegment.TunnelOnly out to the tube's outer wall: the mountain over it stays.
        /// </summary>
        /// <summary>
        /// Which coarse tiles' roads are on screen (null: all). A segment is carved only when the tile that draws it (the one
        /// holding its middle, as RibbonMesh) is: a road graded but not drawn yet showed as a bare carved patch, the car
        /// standing on it with no ribbon (2026-11-22).
        /// </summary>
        public Func<TileKey, bool> Shown;

        public void CollectCarveSegments(Bounds25833 bounds, Utm33 origin, List<CarveSegment> output)
        {
            uint keep = LowerRoads.KeepDown ? 0u : CarveSegment.Yields;
            RailTracks.Claims(bounds, origin, output);
            int bx0 = (int)math.floor((bounds.MinE - 32) / Cell), bx1 = (int)math.floor((bounds.MaxE + 32) / Cell);
            int bz0 = (int)math.floor((bounds.MinN - 32) / Cell), bz1 = (int)math.floor((bounds.MaxN + 32) / Cell);
            // Junction kerb lines (fillets): flat like a road's band either side, at the junction's height (P3: the fillets are carved, so
            // the corner radius is not limited by the roads' own bands any more).
            if (kerbSegments > 0)
                for (int bz = bz0; bz <= bz1; bz++)
                    for (int bx = bx0; bx <= bx1; bx++)
                        foreach (var pt in patchTiles)
                        {
                            if (!pt.KerbIn(bx, bz)) continue;
                            int ci = Array.BinarySearch(pt.KerbCells, Key(bx, bz));
                            if (ci < 0) continue;
                            for (int e = pt.KerbStart[ci]; e < pt.KerbStart[ci + 1]; e++)
                            {
                                var jp = pt.Patches[pt.KerbPatch[e]]; int c = pt.KerbChain[e], k = pt.KerbK[e];
                                if (Shown != null && !Shown(TileKey.At(TileKind.Coarse, new Utm33(jp.At.x, jp.At.y)))) continue;
                                double2 a = jp.KerbP[c][k], b = jp.KerbP[c][k + 1];
                                if (math.distancesq(a, b) < 1e-6) continue;
                                output.Add(new CarveSegment
                                {
                                    A = (float2)(a - new double2(origin.E, origin.N)), B = (float2)(b - new double2(origin.E, origin.N)),
                                    Ha = KerbTerrace(jp.KerbY[c][k]), Hb = KerbTerrace(jp.KerbY[c][k + 1]),
                                    HalfWidth = jp.KerbFlat > 0 ? jp.KerbFlat : RoadProfile.FilletFlat, Shoulder = RoadProfile.FilletShoulder, Flags = (jp.KerbFlat > 0 ? CarveSegment.Path : CarveSegment.Kerb) | keep,
                                });
                            }
                        }
            for (int bz = bz0; bz <= bz1; bz++)
                for (int bx = bx0; bx <= bx1; bx++)
                {
                    if (!buckets.TryGetValue(Key(bx, bz), out var list)) continue;
                    foreach (int h in list)
                    {
                        ref var seg = ref SegAt(h);
                        float flat = RoadConstants.FlatHalf(seg.Lanes.Half) + RoadConstants.CarveApron, shoulder = RoadProfile.ShoulderFor(seg.Lanes.Half, seg.Lanes.Cut), reach = flat + math.max(shoulder, RoadConstants.MaxEarthwork);
                        double2 lo = math.min(seg.A, seg.B) - reach, hi = math.max(seg.A, seg.B) + reach;
                        if (hi.x < bounds.MinE || lo.x > bounds.MaxE || hi.y < bounds.MinN || lo.y > bounds.MaxN) continue;
                        if (Shown != null)
                        {
                            var mid = (seg.A + seg.B) * 0.5;
                            if (!Shown(TileKey.At(TileKind.Coarse, new Utm33(mid.x, mid.y)))) continue;
                        }
                        // Not where it runs through a junction with lines of its own (JunctionPatch.Rim): only what lies outside, from GroundPast past its cut on.
                        double from = 0, to = 1;
                        if (kerbSegments > 0 && !seg.Bridge && !seg.Tunnel)
                        {
                            var d = seg.B - seg.A; var s0 = seg.A; float over = math.max(seg.Ya, seg.Yb) + 1.5f; bool In(double t) => TopPatchAt(new Utm33(s0.x + d.x * t, s0.y + d.y * t), false, over, out _) is { Rim: > 0 } jp && jp.KerbP.Length > jp.Rim;
                            double Edge(double inside, double outside) { for (int z = 0; z < 6; z++) { double m = (inside + outside) / 2; if (In(m)) inside = m; else outside = m; } return inside; }
                            double past = RibbonMesh.GroundPast / math.max(0.1, math.length(d)); bool a0 = In(0), b0 = In(1), mid = In(0.5);
                            if (a0 && b0 && mid) continue; if (a0) from = math.min(1, Edge(0, mid ? 1 : 0.5) + past); if (b0) to = math.max(0, Edge(1, mid ? 0 : 0.5) - past); if (to - from < 0.01) continue;
                        }
                        double2 pa = math.lerp(seg.A, seg.B, from), pb = math.lerp(seg.A, seg.B, to); float ya = math.lerp(seg.Ya, seg.Yb, (float)from), yb = math.lerp(seg.Ya, seg.Yb, (float)to);
                        output.Add(new CarveSegment
                        {
                            A = (float2)(pa - new double2(origin.E, origin.N)), B = (float2)(pb - new double2(origin.E, origin.N)),
                            Ha = ya + RoadConstants.RoadLift + RoadConstants.CarveLift, Hb = yb + RoadConstants.RoadLift + RoadConstants.CarveLift,
                            HalfWidth = seg.Bridge ? RoadConstants.DeckHalf(seg.Lanes.Half) : seg.Tunnel ? RoadConstants.TunnelHalf(seg.Lanes.Half, seg.Lanes.Tube) + RoadConstants.TunnelWallThick : flat,
                            Shoulder = seg.Bridge || seg.Tunnel ? RoadConstants.MaxEarthwork : shoulder,
                            Flags = seg.Bridge ? CarveSegment.DeckOnly : seg.Tunnel ? CarveSegment.TunnelOnly : BodyFlags(h) | keep,
                            BankA = math.lerp(seg.Ba, seg.Bb, (float)from), BankB = math.lerp(seg.Ba, seg.Bb, (float)to), CrossHalf = seg.Bridge || seg.Tunnel ? 0f : flat,
                        });
                    }
                }
        }

        // ---- Junction polygons (IJunctionSurfaces) ---------------------------------------------------------------------------

        readonly Dictionary<TileKey, List<JunctionPatch>> patchesByTile = new Dictionary<TileKey, List<JunctionPatch>>();
        /// <summary>
        /// Junction triangles by the <see cref="TriCell"/> cells their boxes overlap. Every ground height asks it (HeightAt); in 48 m
        /// buckets a merged junction surface put hundreds of triangles in one, ~10 µs a question in a town in the editor (2026-11-30).
        /// One compact index per tile (sorted cells, offsets, and (patch, triangle) / (patch, chain, point) entries as int arrays) in
        /// the order the tiles were set: the per-cell lists of (patch, index) tuples held ~2–4 × as much (phone memory, 2026-12-17).
        /// </summary>
        readonly List<PatchTile> patchTiles = new List<PatchTile>();
        const double TriCell = 8;
        /// <summary>Kerb segments indexed (0: <see cref="CollectCarveSegments"/> and <see cref="NearestJunctionKerb"/> skip the scan).</summary>
        int kerbSegments;

        /// <summary>A tile's junction polygons and their triangle (<see cref="TriCell"/> cells) and kerb (48 m buckets) indexes.</summary>
        sealed class PatchTile
        {
            public TileKey Key;
            public JunctionPatch[] Patches;
            /// <summary>The box of every indexed triangle (a question outside it skips the tile).</summary>
            public double2 Lo, Hi;
            public long[] TriCells; public int[] TriStart;
            /// <summary>An entry's triangle (corner / 3) above its patch's number, which takes the lowest <see cref="PatchBits"/> bits.</summary>
            public BlockArray<uint> TriAt; public int PatchBits;
            public long[] KerbCells; public int[] KerbStart, KerbPatch, KerbChain, KerbK;
            /// <summary>The 48 m buckets the kerb entries are in, as a box (a bucket outside it skips the tile).</summary>
            public int KerbX0 = int.MaxValue, KerbX1 = int.MinValue, KerbZ0 = int.MaxValue, KerbZ1 = int.MinValue;
            public bool KerbIn(int bx, int bz) => bx >= KerbX0 && bx <= KerbX1 && bz >= KerbZ0 && bz <= KerbZ1;
        }

        /// <summary>A junction kerb's surface height → its carve height (the terrace a road's band is carved to: ROAD_LIFT + CarveLift).</summary>
        static float KerbTerrace(float y) => y - RoadConstants.SurfaceLift(0, 1) + RoadConstants.CarveLift;

        /// <summary>The junction polygons a tile's ribbon drew (null: none, the tile's ribbon is gone): replaces the tile's earlier ones.</summary>
        public void SetJunctionSurfaces(TileKey key, List<JunctionPatch> list)
        {
            if (patchesByTile.Remove(key))
                for (int i = 0; i < patchTiles.Count; i++)
                    if (patchTiles[i].Key.Equals(key)) { kerbSegments -= patchTiles[i].KerbPatch.Length; patchTiles.RemoveAt(i); break; }
            if (list == null || list.Count == 0) return;
            patchesByTile[key] = list;
            var pt = new PatchTile { Key = key, Patches = list.ToArray(), Lo = new double2(double.MaxValue), Hi = new double2(double.MinValue) };
            // Twice over the triangles, then the kerbs: how many entries a cell has, then each into its place, in the order they come (patch, then triangle /
            // chain and point), so ties go as before. Lists of every entry in between were 3 to 6 MB for a dense town tile, kept for the next (2026-12-27).
            csrAt.Clear();
            for (int pass = 0; pass < 2; pass++)
            {
                if (pass == 1)
                {
                    pt.TriAt = new BlockArray<uint>(Csr(out pt.TriCells, out pt.TriStart));
                    pt.PatchBits = 32 - math.lzcnt((uint)pt.Patches.Length);
                }
                for (int pi = 0; pi < pt.Patches.Length; pi++)
                {
                    var jp = pt.Patches[pi];
                    for (int t = 0; t + 2 < jp.Tri.Length; t += 3)
                    {
                        double2 p0 = jp.TriP[jp.Tri[t]], p1 = jp.TriP[jp.Tri[t + 1]], p2 = jp.TriP[jp.Tri[t + 2]];
                        double2 lo = math.min(p0, math.min(p1, p2)), hi = math.max(p0, math.max(p1, p2));
                        if (pass == 0) { pt.Lo = math.min(pt.Lo, lo); pt.Hi = math.max(pt.Hi, hi); }
                        for (int bx = (int)math.floor(lo.x / TriCell); bx <= (int)math.floor(hi.x / TriCell); bx++)
                            for (int bz = (int)math.floor(lo.y / TriCell); bz <= (int)math.floor(hi.y / TriCell); bz++)
                            {
                                int e = CsrNext(Key(bx, bz));
                                if (pass == 1) pt.TriAt[e] = (uint)(t / 3) << pt.PatchBits | (uint)pi;
                            }
                    }
                }
            }
            pt.Lo -= 0.01; pt.Hi += 0.01;   // a point on an edge within the tests' tolerance is still inside
            csrAt.Clear();
            for (int pass = 0; pass < 2; pass++)
            {
                if (pass == 1) { int n = Csr(out pt.KerbCells, out pt.KerbStart); pt.KerbPatch = new int[n]; pt.KerbChain = new int[n]; pt.KerbK = new int[n]; }
                for (int pi = 0; pi < pt.Patches.Length; pi++)
                {
                    var jp = pt.Patches[pi];
                    if (jp.KerbP == null) continue;
                    for (int c = 0; c < jp.KerbP.Length; c++)
                        for (int k = 0; k + 1 < jp.KerbP[c].Length; k++)
                        {
                            var mid = (jp.KerbP[c][k] + jp.KerbP[c][k + 1]) * 0.5;
                            int bx = (int)math.floor(mid.x / Cell), bz = (int)math.floor(mid.y / Cell), e = CsrNext(Key(bx, bz));
                            if (pass == 1) { pt.KerbPatch[e] = pi; pt.KerbChain[e] = c; pt.KerbK[e] = k; continue; }
                            pt.KerbX0 = math.min(pt.KerbX0, bx); pt.KerbX1 = math.max(pt.KerbX1, bx); pt.KerbZ0 = math.min(pt.KerbZ0, bz); pt.KerbZ1 = math.max(pt.KerbZ1, bz);
                        }
                }
            }
            kerbSegments += pt.KerbPatch.Length;
            patchTiles.Add(pt);
        }

        /// <summary>Work of <see cref="SetJunctionSurfaces"/>: a cell's number of entries, after <see cref="Csr"/> its next free place.</summary>
        static readonly Dictionary<long, int> csrAt = new Dictionary<long, int>(LongKeys.Comparer);
        static int CsrNext(long cell) { csrAt.TryGetValue(cell, out int at); csrAt[cell] = at + 1; return at; }

        /// <summary>
        /// Compressed rows from the counted cells (<see cref="CsrNext"/>): the distinct cells sorted and each one's first entry in <paramref name="start"/> (one more
        /// at the end). Then <see cref="CsrNext"/> gives an entry's place, in its order within its cell. The number of entries.
        /// </summary>
        static int Csr(out long[] cells, out int[] start)
        {
            cells = new long[csrAt.Count];
            csrAt.Keys.CopyTo(cells, 0);
            Array.Sort(cells);
            start = new int[cells.Length + 1];
            for (int i = 0; i < cells.Length; i++) { start[i + 1] = start[i] + csrAt[cells[i]]; csrAt[cells[i]] = start[i]; }
            return start[cells.Length];
        }

        public bool JunctionSurfaceAt(Utm33 p, out float y, out Surface surface) => JunctionSurfaceAt(p, out y, out surface, out _);

        public bool JunctionSurfaceAt(Utm33 p, out float y, out Surface surface, out bool area) => JunctionSurfaceAt(p, float.PositiveInfinity, out y, out surface, out area, out _);

        public bool JunctionSurfaceAt(Utm33 p, float below, out float y, out Surface surface, out bool area, out bool closed)
        {
            var top = TopPatchAt(p, false, below, out y);
            surface = top == null ? Surface.Offroad : top.Paved ? Surface.Asphalt : Surface.Gravel;
            area = top != null && top.Area; closed = top != null && top.NoCars;
            return top != null;
        }

        /// <summary>IDrivableRoads: the polygon drawn on top at <paramref name="p"/> and whether it is closed to cars.</summary>
        public bool PatchAt(Utm33 p, out bool closedToCars)
        {
            var top = TopPatchAt(p, out _);
            closedToCars = top != null && top.NoCars;
            return top != null;
        }

        /// <summary>A/B (PreviewShots -previewTramsOff): false gives busways the NVDB width of the street they run in, as before 2026-12-17.</summary>
        public static bool BuswayOwnWidth = true;

        /// <summary>IDrivableRoads: not a pedestrian street or a busway (<see cref="KindOf"/>; a way not loaded counts as drivable).</summary>
        public bool CarWay(long way)
        {
            var kind = KindOf(way);
            return kind != "pedestrian" && kind != "busway" && !(kind == "service" && BusLane(WayOf(way)?.Tags));
        }

        /// <summary>A loaded way's tag; null without it.</summary>
        public string TagOf(long way, string key) => WayOf(way)?.Tag(key);

        /// <summary>IDrivableRoads: a town street (<see cref="IsStreet"/>; a way not loaded is not).</summary>
        public bool StreetWay(long way) => IsStreet(WayOf(way));

        /// <summary>A town street by its tags (<see cref="RoadMarkings.IsTownStreet"/>).</summary>
        public static bool IsStreet(RoadWay w) => w != null && RoadMarkings.IsTownStreet(w.Tags);

        /// <summary>The junction or area polygon drawn on top at a point (the higher where two lie on each other), with its height; null outside every one.</summary>
        JunctionPatch TopPatchAt(Utm33 p, out float y) => TopPatchAt(p, false, float.PositiveInfinity, out y);

        /// <summary>IRoadOverlaps.</summary>
        public bool OverlapTop(Utm33 p, float below, out float y) => TopPatchAt(p, true, below, out y) != null;
        public bool OverlapTop(Utm33 p, out float y) => OverlapTop(p, float.PositiveInfinity, out y);

        JunctionPatch TopPatchAt(Utm33 p, bool road, float below, out float y)
        {
            y = 0;
            if (patchTiles.Count == 0) return null;
            long cell = Key((int)math.floor(p.E / TriCell), (int)math.floor(p.N / TriCell));
            var q = new double2(p.E, p.N);
            JunctionPatch found = null;
            foreach (var pt in patchTiles)
            {
                if (q.x < pt.Lo.x || q.y < pt.Lo.y || q.x > pt.Hi.x || q.y > pt.Hi.y) continue;
                int ci = Array.BinarySearch(pt.TriCells, cell);
                if (ci < 0) continue;
                for (int e = pt.TriStart[ci]; e < pt.TriStart[ci + 1]; e++)
                {
                    uint at = pt.TriAt[e]; var jp = pt.Patches[at & (1u << pt.PatchBits) - 1]; int t = (int)(at >> pt.PatchBits) * 3;
                    if (jp.Road != road) continue;
                    int c0 = jp.Tri[t], c1 = jp.Tri[t + 1], c2 = jp.Tri[t + 2];
                    double2 a = jp.TriP[c0], v0 = jp.TriP[c1] - a, v1 = jp.TriP[c2] - a, v2 = q - a;
                    double den = v0.x * v1.y - v1.x * v0.y;
                    if (math.abs(den) < 1e-12) continue;
                    double w1 = (v2.x * v1.y - v1.x * v2.y) / den, w2 = (v0.x * v2.y - v2.x * v0.y) / den, w0 = 1 - w1 - w2;
                    if (w0 < -1e-9 || w1 < -1e-9 || w2 < -1e-9) continue;
                    // Where two polygons lie on each other (a car park over a junction piece's shoulder ring), the higher one is the one drawn
                    // (tasks/road_types_20261211.md): the car takes that one. Before the paved areas the first hit was returned.
                    float yt = (float)(w0 * jp.TriY[c0] + w1 * jp.TriY[c1] + w2 * jp.TriY[c2]);
                    if (yt > below) continue;
                    // A polygon open to cars wins over one closed to them (a pedestrian square, a path or a bed lying on a junction piece or car
                    // park: owner 2026-12-17, tracks never block a car), whatever their heights; else the higher.
                    if (found != null && (RibbonMesh.RoadWinsOverBeds && found.NoCars != jp.NoCars ? jp.NoCars : yt <= y)) continue;
                    y = yt; found = jp;
                }
            }
            return found;
        }

        public bool NearestJunctionKerb(Utm33 p, double limit, out double distance, out float terraceY) => NearestJunctionKerb(p, limit, out distance, out terraceY, out _);

        public bool NearestJunctionKerb(Utm33 p, double limit, out double distance, out float terraceY, out float flat)
        {
            distance = limit; terraceY = 0; flat = RoadProfile.FilletFlat;
            if (kerbSegments == 0) return false;
            var q = new double2(p.E, p.N);
            int bx = (int)math.floor(p.E / Cell), bz = (int)math.floor(p.N / Cell);
            bool found = false;
            for (int dz = -1; dz <= 1; dz++)
                for (int dx = -1; dx <= 1; dx++)
                {
                    foreach (var pt in patchTiles)
                    {
                        if (!pt.KerbIn(bx + dx, bz + dz)) continue;
                        int ci = Array.BinarySearch(pt.KerbCells, Key(bx + dx, bz + dz));
                        if (ci < 0) continue;
                        for (int e = pt.KerbStart[ci]; e < pt.KerbStart[ci + 1]; e++)
                        {
                            var jp = pt.Patches[pt.KerbPatch[e]]; int c = pt.KerbChain[e], k = pt.KerbK[e];
                            double2 a = jp.KerbP[c][k], ab = jp.KerbP[c][k + 1] - a; double l2 = math.lengthsq(ab);
                            double t = l2 > 1e-12 ? math.saturate(math.dot(q - a, ab) / l2) : 0, d = math.distance(q, a + ab * t);
                            if (d >= distance) continue;
                            distance = d; terraceY = KerbTerrace(math.lerp(jp.KerbY[c][k], jp.KerbY[c][k + 1], (float)t)); flat = jp.KerbFlat > 0 ? jp.KerbFlat : RoadProfile.FilletFlat; found = true;
                        }
                    }
                }
            return found;
        }

        /// <summary>Every tunnel segment in the buckets within <paramref name="radius"/> of a point (TileWorld: the terrain's portal holes).</summary>
        public void TunnelSegmentsNear(Utm33 p, double radius, List<TunnelPiece> output)
        {
            if (TunnelSegmentCount == 0) return;
            int r = (int)math.ceil(radius / Cell), bx = (int)math.floor(p.E / Cell), bz = (int)math.floor(p.N / Cell);
            for (int dj = -r; dj <= r; dj++)
                for (int di = -r; di <= r; di++)
                {
                    if (!tunnelBuckets.TryGetValue(Key(bx + di, bz + dj), out var list)) continue;
                    foreach (int h in list)
                        if (SegAt(h) is var seg && seg.Tunnel) output.Add(new TunnelPiece { A = seg.A, B = seg.B, Ya = seg.Ya, Yb = seg.Yb, Half = seg.Lanes.Half, Tube = seg.Lanes.Tube, PortalA = seg.PortalA, PortalB = seg.PortalB });
                }
        }

        public void LowSegmentsNear(Utm33 p, double radius, List<TunnelPiece> output)
        {
            if (LowSegmentCount == 0) return;
            int r = (int)math.ceil(radius / Cell), bx = (int)math.floor(p.E / Cell), bz = (int)math.floor(p.N / Cell);
            for (int dj = -r; dj <= r; dj++)
                for (int di = -r; di <= r; di++)
                    if (lowBuckets.TryGetValue(Key(bx + di, bz + dj), out var list))
                        foreach (int h in list) { ref var seg = ref SegAt(h); output.Add(new TunnelPiece { A = seg.A, B = seg.B, Ya = seg.Ya, Yb = seg.Yb, Half = seg.Lanes.Half }); }
        }

        /// <summary>roads.js segmentsNear: the start point of every segment in the buckets within `radius`.</summary>
        public void PointsNear(Utm33 p, double radius, List<Utm33> output)
        {
            int r = (int)math.ceil(radius / Cell), bx = (int)math.floor(p.E / Cell), bz = (int)math.floor(p.N / Cell);
            for (int dj = -r; dj <= r; dj++)
                for (int di = -r; di <= r; di++)
                {
                    if (!buckets.TryGetValue(Key(bx + di, bz + dj), out var list)) continue;
                    foreach (int h in list) { ref var seg = ref SegAt(h); output.Add(new Utm33(seg.A.x, seg.A.y)); }
                }
        }

        /// <summary>roads.js poseNear: a pose on the nearest road within `limit`, facing along the way.</summary>
        public RoadPose? PoseNear(Utm33 p, double limit = 400)
        {
            if (!Nearest(p, limit, out var q)) return null;
            return new RoadPose(new Utm33(q.Point.x, q.Point.y), (float)math.atan2(q.Tangent.x, q.Tangent.y));
        }

        /// <summary>stage.js / roads.js startPose: the spawn the free drive was started with.</summary>
        public RoadPose StartPose() => new RoadPose(Spawn, SpawnYaw);
    }
}
