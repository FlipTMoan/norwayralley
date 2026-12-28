using System.Collections;
using System.Collections.Generic;
using Rally.Core;
using Rally.Geo;
using Unity.Mathematics;
using UnityEngine;

namespace Rally.World
{
    /// <summary>One edge of a lake outline near a scenery cell, in metres from the cell's anchor (the coarse tile's corner).</summary>
    public struct ShoreEdge
    {
        public float2 A, B;
        /// <summary>The drawn lake surface (m a.s.l.).</summary>
        public float Level;
        /// <summary>Still water (a lake, not a river or stream area): reeds may grow.</summary>
        public bool Calm;
    }

    /// <summary>What <see cref="SceneryBuilder"/> reads from the world: the verges' view (roads, carved ground, land cover, trunks, houses) plus the lakes and the map features.</summary>
    public interface ISceneryWorld : IVergeWorld
    {
        /// <summary>The lake outline edges reaching into <paramref name="bounds"/>, local to <paramref name="anchor"/>; edges where a wide lake is cut at a tile border are not shores and are left out.</summary>
        void Shores(Bounds25833 bounds, Utm33 anchor, List<ShoreEdge> output);
        /// <summary>The map features of the coarse tile under a point (null until its overlay is in).</summary>
        Features FeaturesAt(Utm33 p);
        /// <summary>The sea, a mapped lake or a mapped river at a point (false where its tile is not in).</summary>
        bool InWater(Utm33 p) => false;
    }

    /// <summary>The mapped paths (RoadGraphData.Paths) of the coarse tile under a point, for a world that knows them (the cemeteries' stones keep off them).</summary>
    public interface IPathWorld
    {
        List<RoadWay> PathsAt(Utm33 p);
    }

    /// <summary>Worked fields and pastures (World/Farm), for a world that knows them: no boulders there.</summary>
    public interface IFarmedLand { bool Farmed(Utm33 p); }

    public struct Boulder { public float2 Pos; public float Radius, Yaw, Squash, Stretch, Rank; public uint Seed; public Color32 Tint; public bool Moss; }
    public struct FencePost { public float2 Pos; public float Height, Lean; public uint Seed; }
    /// <summary>A wire between two attachment points (cell- or tile-local xz, height over the ground at each end's root).</summary>
    public struct WireSpan { public float2 A, B, RootA, RootB; public float Ha, Hb, Sag, Radius; public int Segments; public Color32 Colour; }
    /// <summary>A vertex of the shore patch: cell-local xz; weights wet, rim, rockiness, sea (0..255).</summary>
    public struct ShoreVertex { public float2 Pos; public Color32 W; }

    /// <summary>One cell's scenery (<see cref="SceneryBuilder.Build"/>), positions local to the cell's south-west corner.</summary>
    public sealed class SceneryCellData
    {
        public readonly List<Boulder> Boulders = new List<Boulder>();
        public readonly List<FencePost> Posts = new List<FencePost>();
        public readonly List<WireSpan> Wires = new List<WireSpan>();
        public readonly List<VergePlant> Reeds = new List<VergePlant>();
        public readonly List<ShoreVertex> ShoreVerts = new List<ShoreVertex>();
        public readonly List<int> ShoreIdx = new List<int>();
        /// <summary>Cemetery headstones (Cemeteries.Stones; positions EPSG:25833), drawn instanced by SceneryLayer.</summary>
        public readonly List<Cemeteries.Stone> Stones = new List<Cemeteries.Stone>();
        public float MinY = float.PositiveInfinity, MaxY = float.NegativeInfinity;
        public void Clear() { Boulders.Clear(); Posts.Clear(); Wires.Clear(); Reeds.Clear(); ShoreVerts.Clear(); ShoreIdx.Clear(); Stones.Clear(); MinY = float.PositiveInfinity; MaxY = float.NegativeInfinity; }
        public bool Empty => Boulders.Count == 0 && Posts.Count == 0 && Wires.Count == 0 && Reeds.Count == 0 && ShoreIdx.Count == 0 && Stones.Count == 0;
    }

    /// <summary>
    /// The near scenery of one cell (tasks/plan_20261212_shores.md): the shore patch (a 2 m grid over the band where water meets
    /// land, weighted by <see cref="SceneryRules.LakeShore"/> / <see cref="SceneryRules.SeaShore"/>), boulders on a
    /// <see cref="SceneryRules.BoulderStep"/> m lattice, reeds at calm shallow lake edges and the fences of fields near roads
    /// (and mapped <c>barrier=fence</c>). Everything stays off the roads (beyond the drawn shoulder edge, as the verges), off decks
    /// and tunnel footprints, out of houses and off tree trunks. Lattice points are anchored to UTM and hashed by their global
    /// index, fence posts by their edge, so the result does not depend on which cell or when a cell is built. Heights are only read
    /// here for the rules: the shaders put everything on the drawn ground.
    /// </summary>
    public static class SceneryBuilder
    {
        const double AnchorM = 2048;   // the coarse tile (VergeBuilder: one frame for every cell of a tile)
        const float BucketM = 16f;
        const float HeightStep = 4f, ShoreGrid = 2f, ReedStep = 1.6f;

        public sealed class Scratch
        {
            public readonly List<CarveSegment> Segs = new List<CarveSegment>();
            public readonly List<ShoreEdge> Shores = new List<ShoreEdge>();
            public readonly List<double3> Obstacles = new List<double3>();
            public readonly List<FootprintBox> Houses = new List<FootprintBox>();
            public readonly List<int>[] RoadBuckets, ShoreBuckets, ObstacleBuckets;
            public float[] Heights;
            public int[] GridIndex;
            public Color32[] Weights;
            public readonly HashSet<long> PostKeys = new HashSet<long>();
            public readonly HashSet<(long, long, long, long)> EdgeKeys = new HashSet<(long, long, long, long)>();
            public readonly List<Cemeteries.Plot> Plots = new List<Cemeteries.Plot>();
            public readonly List<Cemeteries.PathSeg> Paths = new List<Cemeteries.PathSeg>();
            public readonly List<Cemeteries.Tree> Trees = new List<Cemeteries.Tree>();
            public int BucketN;
            public Scratch(float size = SceneryLayer.CellM)
            {
                BucketN = (int)math.ceil((size + 2 * BucketPad) / BucketM);
                RoadBuckets = New(BucketN); ShoreBuckets = New(BucketN); ObstacleBuckets = New(BucketN);
            }
            static List<int>[] New(int n) { var a = new List<int>[n * n]; for (int i = 0; i < a.Length; i++) a[i] = new List<int>(); return a; }
        }

        /// <summary>The bucket grids reach this far beyond the cell (a fence's next post, a boulder's clearance).</summary>
        const float BucketPad = 8f;

        /// <summary>The whole cell at once (tests, previews): <see cref="Steps"/> run to the end.</summary>
        public static void Build(ISceneryWorld w, Utm33 origin, float size, SceneryCellData o, Scratch s)
        {
            var e = Steps(w, origin, size, o, s);
            while (e.MoveNext()) { }
        }

        /// <summary>
        /// The cell in small steps (2026-12-12: one Mjøsa shore cell was 11.8 ms in one frame): each MoveNext does a few rows of a
        /// lattice or grid, a batch of fence edges or one gathering step, well under a millisecond in the web build, so
        /// <see cref="SceneryLayer"/> can stop after ~1.5 ms a frame. The result is the same as <see cref="Build"/>'s.
        /// </summary>
        /// <summary>What the last step did (SceneryLayer's slow-step log line).</summary>
        public static string Phase = "";

        public static IEnumerator Steps(ISceneryWorld w, Utm33 origin, float size, SceneryCellData o, Scratch s)
        {
            o.Clear();
            Phase = "roads";
            var anchor = new Utm33(math.floor(origin.E / AnchorM) * AnchorM, math.floor(origin.N / AnchorM) * AnchorM);
            var off = new float2((float)(origin.E - anchor.E), (float)(origin.N - anchor.N));   // cell corner in anchor metres
            var ctx = new Ctx { W = w, S = s, Off = off, Size = size, Origin = origin, Anchor = anchor };

            // Roads (on the ground, and the decks / tubes) within the fence reach, bucketed.
            float reach = SceneryRules.FenceRoadReach + 2f;
            float margin = RoadConstants.FlatHalf(RoadConstants.MaxHalf) + reach + BucketPad;
            s.Segs.Clear();
            w.Segments(new Bounds25833(origin.E - margin, origin.N - margin, origin.E + size + margin, origin.N + size + margin), anchor, s.Segs);
            ClearBuckets(s.RoadBuckets);
            for (int i = 0; i < s.Segs.Count; i++)
            {
                var g = s.Segs[i];
                float r = ((g.Flags & CarveSegment.Layer) != 0 ? g.HalfWidth + 0.5f : g.HalfWidth - RoadConstants.CarveApron + reach);
                AddToBuckets(s, s.RoadBuckets, math.min(g.A, g.B) - r - off, math.max(g.A, g.B) + r - off, i);
            }
            yield return null;
            Phase = "heights";
            // Carved ground every HeightStep m (one more row and column).
            int hn = (int)math.round(size / HeightStep) + 1;
            if (s.Heights == null || s.Heights.Length < hn * hn) s.Heights = new float[hn * hn];
            for (int j = 0; j < hn; j++)
            {
                for (int i = 0; i < hn; i++)
                {
                    float h = w.Ground(new Utm33(origin.E + i * HeightStep, origin.N + j * HeightStep));
                    s.Heights[j * hn + i] = h;
                    o.MinY = math.min(o.MinY, h); o.MaxY = math.max(o.MaxY, h);
                }
                yield return null;   // a row of carved-ground reads a step (TileWorld.CarvedHeightAt blends fine and coarse tiles)
            }
            ctx.Hn = hn;
            yield return null;
            // Lake shores near the cell, bucketed.
            s.Shores.Clear();
            float sm = SceneryRules.ShoreSearch + BucketPad;
            Phase = "lake outlines";
            w.Shores(new Bounds25833(origin.E - sm, origin.N - sm, origin.E + size + sm, origin.N + size + sm), anchor, s.Shores);
            yield return null;
            Phase = "shore buckets";
            ClearBuckets(s.ShoreBuckets);
            for (int i = 0; i < s.Shores.Count; i++)
            {
                if ((i & 1023) == 1023) yield return null;
                var e = s.Shores[i];
                AddToBuckets(s, s.ShoreBuckets, math.min(e.A, e.B) - SceneryRules.ShoreSearch - off, math.max(e.A, e.B) + SceneryRules.ShoreSearch - off, i);
            }
            ctx.Sea = o.MinY < 0.2f;   // sea ground (the DTM's 0) in the cell: its shore by height over the sea plane
            yield return null;
            Phase = "trunks and houses";
            // Trunks, posts and houses.
            s.Obstacles.Clear(); s.Houses.Clear();
            w.Obstacles(new Bounds25833(origin.E - 4, origin.N - 4, origin.E + size + 4, origin.N + size + 4), s.Obstacles);
            ClearBuckets(s.ObstacleBuckets);
            yield return null;
            for (int i = 0; i < s.Obstacles.Count; i++)
            {
                if ((i & 1023) == 1023) yield return null;
                var p = new float2((float)(s.Obstacles[i].x - origin.E), (float)(s.Obstacles[i].y - origin.N));
                AddToBuckets(s, s.ObstacleBuckets, p - 3f, p + 3f, i);
            }
            yield return null;
            w.Houses(new Bounds25833(origin.E - 60, origin.N - 60, origin.E + size + 60, origin.N + size + 60), s.Houses);
            var centre = new Utm33(origin.E + size / 2, origin.N + size / 2);
            ctx.TreeLine = HeathLine.Line(w.TreeLine(centre), HeathLine.Share(centre));
            // The cemeteries reaching into the cell (their stones, and no boulders there) and the mapped paths near them.
            s.Plots.Clear(); s.Paths.Clear();
            var cellLo = new double2(origin.E, origin.N);
            Cemeteries.Near(w.FeaturesAt(centre)?.Areas, cellLo, cellLo + size, s.Plots);
            if (s.Plots.Count > 0) ChapelsToo(w, origin, size, s.Houses);
            if (s.Plots.Count > 0 && w is IPathWorld pw) Cemeteries.PathSegs(pw.PathsAt(centre), cellLo - 8, cellLo + size + 8, s.Paths);

            yield return null;
            Phase = "shore"; if (s.Shores.Count > 0 || ctx.Sea) { var e = BuildShore(ctx, o); while (e.MoveNext()) yield return null; }
            Phase = "boulders"; { var e = BuildBoulders(ctx, o); while (e.MoveNext()) yield return null; }
            if (s.Shores.Count > 0) { var e = BuildReeds(ctx, o); while (e.MoveNext()) yield return null; }
            Phase = "fences"; { var e = BuildFences(ctx, o, w.FeaturesAt(centre)); while (e.MoveNext()) yield return null; }
            Phase = "headstones"; if (s.Plots.Count > 0) { var e = BuildStones(ctx, o); while (e.MoveNext()) yield return null; }
        }

        static readonly List<FootprintBox> tileHouses = new List<FootprintBox>();

        /// <summary>
        /// For a cemetery's cell: every house whose box reaches the cell, from all the coarse tiles the cell's surroundings touch. The plain
        /// list has the centres within 60 m in the cell's own tile: stones stood in the new chapel of Vestre gravlund, whose centre lies
        /// in the next tile (2026-12-23).
        /// </summary>
        static void ChapelsToo(ISceneryWorld w, Utm33 origin, float size, List<FootprintBox> output)
        {
            const double Reach = 60, T = TileScheduler.CoarseSize;
            output.Clear();
            for (double n = math.floor((origin.N - Reach) / T) * T; n < origin.N + size + Reach; n += T)
                for (double e = math.floor((origin.E - Reach) / T) * T; e < origin.E + size + Reach; e += T)
                {
                    tileHouses.Clear();
                    w.Houses(new Bounds25833(e, n, e + T, n + T), tileHouses);
                    foreach (var b in tileHouses)
                    {
                        double r = b.HalfLength + b.HalfWidth + 5;
                        if (b.Centre.x > origin.E - r && b.Centre.x < origin.E + size + r && b.Centre.y > origin.N - r && b.Centre.y < origin.N + size + r) output.Add(b);
                    }
                }
        }

        /// <summary>Whether a cell-local point lies in one of the cell's cemeteries (no boulders there: a mown lawn).</summary>
        static bool InCemetery(Ctx c, float2 p)
        {
            var q = new double2(c.Origin.E + p.x, c.Origin.N + p.y);
            foreach (var pl in c.S.Plots) if (Cemeteries.Inside(pl, q)) return true;
            return false;
        }

        /// <summary>
        /// The headstones of the cell's cemeteries (Cemeteries.Stones), in strips of <see cref="StoneStrip"/> m a step: off the drawn road
        /// and shoulder by <see cref="Cemeteries.StoneRoadClearM"/>, mapped paths by <see cref="Cemeteries.StonePathClearM"/>, houses,
        /// trunks and posts by <see cref="Cemeteries.StoneHouseClearM"/>, never in water or on a slope over 0.4; at most
        /// <see cref="Cemeteries.MaxStonesPerCell"/> a cell.
        /// </summary>
        static IEnumerator BuildStones(Ctx c, SceneryCellData o)
        {
            var s = c.S;
            for (float y0 = 0; y0 < c.Size; y0 += StoneStrip)
            {
                foreach (var pl in s.Plots)
                {
                    var lo = new double2(c.Origin.E, c.Origin.N + y0);
                    var hi = new double2(c.Origin.E + c.Size, c.Origin.N + math.min(c.Size, y0 + StoneStrip));
                    Cemeteries.Stones(pl, lo, hi, q =>
                    {
                        var p = new float2((float)(q.x - c.Origin.E), (float)(q.y - c.Origin.N));
                        if (RoadEdge(c, p) < Cemeteries.StoneRoadClearM || Cemeteries.PathEdge(s.Paths, q) < Cemeteries.StonePathClearM) return true;
                        if (Obstructed(c, p, Cemeteries.StoneHouseClearM)) return true;
                        Height(c, p, out float slope);
                        if (slope > 0.4f) return true;
                        var (_, _, cls) = LandcoverSplat.Decode(c.W.Cover(new Utm33(q.x, q.y)));
                        return cls == LandcoverSplat.Water;
                    }, o.Stones, Cemeteries.MaxStonesPerCell - o.Stones.Count, s.Trees);
                }
                yield return null;
            }
        }

        const float StoneStrip = 16f;

        sealed class Ctx
        {
            public ISceneryWorld W; public Scratch S; public float2 Off; public float Size; public Utm33 Origin, Anchor;
            public int Hn; public bool Sea; public float TreeLine;
        }

        static void ClearBuckets(List<int>[] b) { foreach (var l in b) l.Clear(); }

        static void AddToBuckets(Scratch s, List<int>[] b, float2 lo, float2 hi, int index)
        {
            int n = s.BucketN;
            int ia = math.max(0, (int)math.floor((lo.x + BucketPad) / BucketM)), ib = math.min(n - 1, (int)math.floor((hi.x + BucketPad) / BucketM));
            int ja = math.max(0, (int)math.floor((lo.y + BucketPad) / BucketM)), jb = math.min(n - 1, (int)math.floor((hi.y + BucketPad) / BucketM));
            for (int j = ja; j <= jb; j++) for (int i = ia; i <= ib; i++) b[j * n + i].Add(index);
        }

        static List<int> Bucket(Ctx c, List<int>[] b, float2 p)
        {
            int n = c.S.BucketN;
            int i = math.clamp((int)math.floor((p.x + BucketPad) / BucketM), 0, n - 1), j = math.clamp((int)math.floor((p.y + BucketPad) / BucketM), 0, n - 1);
            return b[j * n + i];
        }

        /// <summary>Metres beyond the nearest drawn shoulder edge (negative: on a road; −100: on a deck or over a tunnel), +∞ beyond the fence reach. <paramref name="p"/> cell-local.</summary>
        static float RoadEdge(Ctx c, float2 p)
        {
            float best = float.PositiveInfinity;
            var q = p + c.Off;
            foreach (int i in Bucket(c, c.S.RoadBuckets, p))
            {
                var g = c.S.Segs[i];
                float2 ab = g.B - g.A;
                float t = math.saturate(math.dot(q - g.A, ab) / math.max(1e-9f, math.lengthsq(ab)));
                float d = math.distance(q, g.A + ab * t);
                if ((g.Flags & CarveSegment.Layer) != 0) { if (d < g.HalfWidth + 0.5f) return -100f; continue; }
                best = math.min(best, d - (g.HalfWidth - RoadConstants.CarveApron));
            }
            return best;
        }

        /// <summary>The nearest lake edge within <see cref="SceneryRules.ShoreSearch"/>: its distance, level and calmness; false when none.</summary>
        static bool NearestShore(Ctx c, float2 p, out float d, out float level, out bool calm)
        {
            d = float.PositiveInfinity; level = 0; calm = false;
            var q = p + c.Off;
            bool any = false;
            foreach (int i in Bucket(c, c.S.ShoreBuckets, p))
            {
                var e = c.S.Shores[i];
                float2 ab = e.B - e.A;
                float t = math.saturate(math.dot(q - e.A, ab) / math.max(1e-9f, math.lengthsq(ab)));
                float dd = math.distance(q, e.A + ab * t);
                if (dd < d) { d = dd; level = e.Level; calm = e.Calm; any = true; }
            }
            return any && d <= SceneryRules.ShoreSearch;
        }

        static float Height(Ctx c, float2 p, out float slope)
        {
            int hn = c.Hn;
            float fx = math.clamp(p.x / HeightStep, 0, hn - 1.001f), fy = math.clamp(p.y / HeightStep, 0, hn - 1.001f);
            int cx = (int)fx, cy = (int)fy; float tx = fx - cx, ty = fy - cy;
            var h = c.S.Heights;
            float h00 = h[cy * hn + cx], h10 = h[cy * hn + cx + 1], h01 = h[(cy + 1) * hn + cx], h11 = h[(cy + 1) * hn + cx + 1];
            float gx = math.lerp(h10 - h00, h11 - h01, ty) / HeightStep, gy = math.lerp(h01 - h00, h11 - h10, tx) / HeightStep;
            slope = math.length(new float2(gx, gy));
            return math.lerp(math.lerp(h00, h10, tx), math.lerp(h01, h11, tx), ty);
        }

        /// <summary>Wet and rim weights at a cell-local point (lake by its nearest edge, else the sea), and the lake's height over its level (NaN: no lake near).</summary>
        static float2 ShoreAt(Ctx c, float2 p, float h, float slope, out bool sea, out float hRel, out bool calm)
        {
            sea = false; hRel = float.NaN; calm = false;
            float2 w = 0;
            if (NearestShore(c, p, out float d, out float level, out calm)) { hRel = h - level; w = SceneryRules.LakeShore(d, hRel); }
            if (c.Sea)
            {
                var ws = SceneryRules.SeaShore(h - Water.SeaLevel, slope);
                if (math.cmax(ws) > math.cmax(w)) { w = ws; sea = true; }
            }
            return w;
        }

        static bool Obstructed(Ctx c, float2 p, float clear)
        {
            double e = c.Origin.E + p.x, n = c.Origin.N + p.y;
            if (RailLines.OnBed(new double2(e, n), clear + 1.2)) return true;   // not on a railway, nor where a train's side sweeps
            foreach (int i in Bucket(c, c.S.ObstacleBuckets, p))
            {
                var o = c.S.Obstacles[i];
                double dx = o.x - e, dy = o.y - n, r = o.z + clear;
                if (dx * dx + dy * dy < r * r) return true;
            }
            foreach (var b in c.S.Houses)
            {
                var rel = new float2((float)(e - b.Centre.x), (float)(n - b.Centre.y));
                var ax = new float2(math.sin(b.Yaw), math.cos(b.Yaw));
                if (math.abs(math.dot(rel, ax)) < b.HalfLength + clear && math.abs(math.dot(rel, new float2(ax.y, -ax.x))) < b.HalfWidth + clear) return true;
            }
            return false;
        }

        static int2 Lattice(Ctx c, float step) => new int2((int)math.round(c.Origin.E / step), (int)math.round(c.Origin.N / step));

        // ---- the shore patch ------------------------------------------------------------------------------------------

        static IEnumerator BuildShore(Ctx c, SceneryCellData o)
        {
            int n = (int)math.round(c.Size / ShoreGrid) + 1;
            var s = c.S;
            if (s.GridIndex == null || s.GridIndex.Length < n * n) { s.GridIndex = new int[n * n]; s.Weights = new Color32[n * n]; }
            var weights = s.Weights;
            bool any = false;
            for (int j = 0; j < n; j++)
            {
                if ((j & 1) == 1) yield return null;
                for (int i = 0; i < n; i++)
                {
                    var p = new float2(i, j) * ShoreGrid;
                    s.GridIndex[j * n + i] = -1;
                    float h = Height(c, p, out float slope);
                    var w = ShoreAt(c, p, h, slope, out bool sea, out _, out _);
                    if (math.cmax(w) < 0.01f) { weights[j * n + i] = default; continue; }
                    float edge = RoadEdge(c, p);
                    float clear = math.saturate((edge - 0.3f) / 1.2f);   // nothing on the road, faded in over its shoulder
                    w *= clear;
                    float rock = math.saturate((slope - 0.3f) / 0.4f);
                    weights[j * n + i] = new Color32((byte)(w.x * 255), (byte)(w.y * 255), (byte)(rock * 255), (byte)(sea ? 255 : 0));
                    any |= math.cmax(w) >= 0.01f;
                }
            }
            if (!any) yield break;
            for (int j = 0; j + 1 < n; j++)
            {
                if ((j & 15) == 15) yield return null;
                for (int i = 0; i + 1 < n; i++)
                {
                    int k00 = j * n + i, k10 = k00 + 1, k01 = k00 + n, k11 = k01 + 1;
                    if (Max(weights[k00]) < 3 && Max(weights[k10]) < 3 && Max(weights[k01]) < 3 && Max(weights[k11]) < 3) continue;
                    int a = Vert(s, o, weights, k00, n), b = Vert(s, o, weights, k10, n), cc = Vert(s, o, weights, k01, n), d = Vert(s, o, weights, k11, n);
                    // Unity: clockwise seen from above (y up, left-handed)
                    o.ShoreIdx.Add(a); o.ShoreIdx.Add(cc); o.ShoreIdx.Add(d);
                    o.ShoreIdx.Add(a); o.ShoreIdx.Add(d); o.ShoreIdx.Add(b);
                }
            }
        }

        static int Max(Color32 c) => math.max((int)c.r, (int)c.g);

        static int Vert(Scratch s, SceneryCellData o, Color32[] weights, int k, int n)
        {
            if (s.GridIndex[k] >= 0) return s.GridIndex[k];
            s.GridIndex[k] = o.ShoreVerts.Count;
            o.ShoreVerts.Add(new ShoreVertex { Pos = new float2(k % n, k / n) * ShoreGrid, W = weights[k] });
            return s.GridIndex[k];
        }

        // ---- boulders -------------------------------------------------------------------------------------------------

        static IEnumerator BuildBoulders(Ctx c, SceneryCellData o)
        {
            float step = SceneryRules.BoulderStep;
            int n = (int)math.round(c.Size / step);
            var i0 = Lattice(c, step);
            for (int j = 0; j < n && o.Boulders.Count < SceneryRules.MaxBouldersPerCell; j++)
            {
                if ((j & 1) == 1) yield return null;
                for (int i = 0; i < n && o.Boulders.Count < SceneryRules.MaxBouldersPerCell; i++)
                {
                    var g = i0 + new int2(i, j);
                    float u = VergeRules.Rand(g, 101);
                    if (u > SceneryRules.MaxBoulderChance) continue;   // most points end here, before any lookup
                    var p = (new float2(i, j) + 0.5f + (new float2(VergeRules.Rand(g, 102), VergeRules.Rand(g, 103)) - 0.5f) * 0.9f) * step;
                    float h = Height(c, p, out float slope);
                    var u33 = new Utm33(c.Origin.E + p.x, c.Origin.N + p.y);
                    var (_, crown, cls) = LandcoverSplat.Decode(c.W.Cover(u33));
                    var shore = ShoreAt(c, p, h, slope, out bool sea, out float hRel, out _);
                    if (u >= SceneryRules.BoulderChance(cls, slope, h, c.TreeLine, shore.y)) continue;
                    if (c.S.Plots.Count > 0 && InCemetery(c, p)) continue;   // a cemetery is a mown lawn
                    if (c.W is IFarmedLand farm && farm.Farmed(u33)) continue;
                    float r = SceneryRules.BoulderRadius(VergeRules.Rand(g, 104), VergeRules.Rand(g, 105), cls, shore.y);
                    if (!float.IsNaN(hRel) && hRel < -0.4f * r) continue;            // under the lake
                    if (sea && h - Water.SeaLevel < -0.3f * r) continue;            // under the sea
                    if (RoadEdge(c, p) < r + 1.5f || Obstructed(c, p, r + 0.3f)) continue;
                    float t = VergeRules.Rand(g, 106);
                    var tint = Granite(t, VergeRules.Rand(g, 107), cls == LandcoverSplat.Rock || h > c.TreeLine);
                    o.Boulders.Add(new Boulder
                    {
                        Pos = p, Radius = r, Yaw = VergeRules.Rand(g, 108) * 6.2831853f,
                        Squash = 0.5f + 0.3f * VergeRules.Rand(g, 109), Stretch = 1f + 0.45f * VergeRules.Rand(g, 110),
                        Rank = math.saturate(0.85f - r * 0.5f) * (0.6f + 0.4f * VergeRules.Rand(g, 111)),
                        Seed = ScatterJob.Hash3(new uint3((uint)g.x, (uint)g.y, 112u)), Tint = tint,
                        Moss = cls == LandcoverSplat.Forest && h < c.TreeLine && crown > 0.2f,
                    });
                }
            }
        }

        /// <summary>Grey gneiss / granite with a little warmth, lichen-pale on the fjell.</summary>
        static Color32 Granite(float t, float v, bool pale)
        {
            var a = new Color(0.33f, 0.32f, 0.30f); var b = new Color(0.39f, 0.36f, 0.33f); var c = new Color(0.27f, 0.27f, 0.28f);
            var col = t < 0.5f ? Color.Lerp(a, b, t * 2) : Color.Lerp(a, c, (t - 0.5f) * 2);
            col *= 0.88f + 0.24f * v;
            if (pale) col = Color.Lerp(col, new Color(0.48f, 0.48f, 0.43f), 0.35f);
            col.a = 1;
            return col;
        }

        // ---- reeds ----------------------------------------------------------------------------------------------------

        static IEnumerator BuildReeds(Ctx c, SceneryCellData o)
        {
            int n = (int)math.round(c.Size / ReedStep);
            var i0 = Lattice(c, ReedStep);
            for (int j = 0; j < n; j++)
            {
                Phase = "reeds"; yield return null;
                for (int i = 0; i < n; i++)
                {
                    var g = i0 + new int2(i, j);
                    var p = (new float2(i, j) + 0.5f + (new float2(VergeRules.Rand(g, 201), VergeRules.Rand(g, 202)) - 0.5f) * 0.9f) * ReedStep;
                    if (!NearestShore(c, p, out float d, out float level, out bool calm) || !calm || d > 4f) continue;
                    float h = Height(c, p, out float slope);
                    double e = c.Origin.E + p.x, nn = c.Origin.N + p.y;
                    float clump = ValueNoise(e / 22.0, nn / 22.0) * 0.65f + ValueNoise(e / 7.0 + 31.7, nn / 7.0) * 0.35f;
                    if (!SceneryRules.Reed(h - level, slope, h, c.TreeLine, RoadEdge(c, p), clump, VergeRules.Rand(g, 203))) continue;
                    if (Obstructed(c, p, 0.5f)) continue;
                    float v = VergeRules.Rand(g, 204);
                    var tint = Color.Lerp(new Color(0.78f, 0.86f, 0.55f), new Color(0.95f, 0.92f, 0.62f), v * 0.6f);
                    o.Reeds.Add(new VergePlant
                    {
                        Pos = p, Kind = VergeKind.TallGrass, Scale = 1.0f + 0.35f * VergeRules.Rand(g, 205), Yaw = VergeRules.Rand(g, 206) * 6.2831853f,
                        Rank = VergeRules.Rand(g, 207), Tint = tint, Stretch = 2.0f + 0.7f * VergeRules.Rand(g, 208),
                        Seed = ScatterJob.Hash3(new uint3((uint)g.x, (uint)g.y, 209u)),
                    });
                }
            }
        }

        /// <summary>Value noise 0..1 on the unit lattice (UTM-anchored by the caller's scale).</summary>
        public static float ValueNoise(double x, double y)
        {
            double fx = math.floor(x), fy = math.floor(y);
            var c = new int2((int)fx, (int)fy);
            float tx = (float)(x - fx), ty = (float)(y - fy);
            tx = tx * tx * (3 - 2 * tx); ty = ty * ty * (3 - 2 * ty);
            float a = VergeRules.Rand(c, 301), b = VergeRules.Rand(c + new int2(1, 0), 301), d = VergeRules.Rand(c + new int2(0, 1), 301), e = VergeRules.Rand(c + 1, 301);
            return math.lerp(math.lerp(a, b, tx), math.lerp(d, e, tx), ty);
        }

        // ---- fences ---------------------------------------------------------------------------------------------------

        /// <summary>Fence edges and posts tested between two steps: an edge's posts each read the road and shore buckets.</summary>
        const int FenceWorkPerStep = 120;

        static IEnumerator BuildFences(Ctx c, SceneryCellData o, Features f)
        {
            if (f == null) yield break;
            c.S.PostKeys.Clear(); c.S.EdgeKeys.Clear();
            int work = 0;
            foreach (var area in f.Areas)
            {
                if (area.Rings == null || area.Rings.Count == 0 || !SceneryRules.Fenced(area.Id, area.Kind)) continue;
                work += 1 + Ring(c, o, area.Rings[0], true, true);
                if (work >= FenceWorkPerStep) { work = 0; yield return null; }
            }
            if (f.Fences != null)
                foreach (var fence in f.Fences)
                {
                    work += 1 + Ring(c, o, fence.Points, false, false);
                    if (work >= FenceWorkPerStep) { work = 0; yield return null; }
                }
        }

        /// <summary>The fence along a ring or line: returns the work done (edges looked at + posts tested), for the step budget.</summary>
        static int Ring(Ctx c, SceneryCellData o, List<Utm33> pts, bool closed, bool nearRoads)
        {
            if (pts == null || pts.Count < 2) return 0;
            int work = 0;
            double x0 = c.Origin.E - SceneryRules.FenceStep, y0 = c.Origin.N - SceneryRules.FenceStep, x1 = c.Origin.E + c.Size + SceneryRules.FenceStep, y1 = c.Origin.N + c.Size + SceneryRules.FenceStep;
            int m = pts.Count, edges = closed && !Same(pts[0], pts[m - 1]) ? m : m - 1;
            work += edges / 8;   // the box rejects
            for (int k = 0; k < edges; k++)
            {
                var a = pts[k]; var b = pts[(k + 1) % m];
                if (math.max(a.E, b.E) < x0 || math.min(a.E, b.E) > x1 || math.max(a.N, b.N) < y0 || math.min(a.N, b.N) > y1) continue;
                // One direction for an edge two fields share (their posts and wires coincide: drawn once).
                if (a.E > b.E || (a.E == b.E && a.N > b.N)) (a, b) = (b, a);
                var key = (Q(a.E), Q(a.N), Q(b.E), Q(b.N));
                if (!c.S.EdgeKeys.Add(key)) continue;
                work += 1 + Edge(c, o, a, b, nearRoads);
            }
            return work;
        }

        static bool Same(Utm33 a, Utm33 b) => a.E == b.E && a.N == b.N;
        static long Q(double v) => (long)math.round(v * 4);

        static int Edge(Ctx c, SceneryCellData o, Utm33 a, Utm33 b, bool nearRoads)
        {
            var pa = new float2((float)(a.E - c.Origin.E), (float)(a.N - c.Origin.N));
            var pb = new float2((float)(b.E - c.Origin.E), (float)(b.N - c.Origin.N));
            int n = SceneryRules.FencePosts(math.distance(pa, pb));
            bool prevOk = false; float2 prev = default;
            int tested = 0;
            for (int k = 0; k <= n; k++)
            {
                var p = math.lerp(pa, pb, k / (float)n);
                // Only posts in the cell and the first one past it matter (a span belongs to its first post's cell).
                bool near = p.x >= -SceneryRules.FenceStep && p.y >= -SceneryRules.FenceStep && p.x < c.Size + SceneryRules.FenceStep && p.y < c.Size + SceneryRules.FenceStep;
                bool ok = near && FenceOk(c, p, nearRoads);
                if (near) tested++;
                bool inCell = p.x >= 0 && p.y >= 0 && p.x < c.Size && p.y < c.Size;
                if (ok && inCell && c.S.PostKeys.Add(Q(c.Origin.E + p.x) * 7919L ^ Q(c.Origin.N + p.y)))
                {
                    var g = new int2((int)Q(c.Origin.E + p.x), (int)Q(c.Origin.N + p.y));
                    o.Posts.Add(new FencePost { Pos = p, Height = SceneryRules.FencePostHeight * (0.92f + 0.16f * VergeRules.Rand(g, 401)), Lean = (VergeRules.Rand(g, 402) - 0.5f) * 0.06f, Seed = ScatterJob.Hash3(new uint3((uint)g.x, (uint)g.y, 403u)) });
                }
                // The span from the previous post belongs to the cell of the previous post.
                if (k > 0 && ok && prevOk && prev.x >= 0 && prev.y >= 0 && prev.x < c.Size && prev.y < c.Size)
                    foreach (float wh in SceneryRules.FenceWires)
                        o.Wires.Add(new WireSpan { A = prev, B = p, RootA = prev, RootB = p, Ha = wh, Hb = wh, Sag = 0.04f, Radius = 0.0025f, Segments = 1, Colour = new Color32(70, 70, 68, 255) });
                prev = p; prevOk = ok;
            }
            return tested;
        }

        static bool FenceOk(Ctx c, float2 p, bool nearRoads)
        {
            float edge = RoadEdge(c, p);
            if (edge < 1f || (nearRoads && edge > SceneryRules.FenceRoadReach)) return false;
            if (Obstructed(c, p, 0.3f)) return false;
            float h = Height(c, p, out _);
            if (NearestShore(c, p, out _, out float level, out _) && h < level + 0.1f) return false;   // not in the lake
            if (c.Sea && h < Water.SeaLevel + 0.3f) return false;
            return true;
        }
    }
}
