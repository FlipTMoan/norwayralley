using System.Collections.Generic;
using Clipper2Lib;
using Rally.Core;
using Rally.Geo;
using Unity.Mathematics;

namespace Rally.Roads
{
    /// <summary>
    /// Paved areas (tasks/road_types_20261211.md): car parks (<c>amenity=parking</c>) and pedestrian squares (<c>highway=pedestrian</c> +
    /// <c>area=yes</c>), written by the tile that holds the area's anchor as one more junction polygon (<see cref="JPoly"/>), so they are the
    /// car's ground and carved exactly as the junction pieces are (<see cref="RoadGraph.SetJunctionSurfaces"/>):
    /// <list type="bullet">
    /// <item>the outline less the carriageways of the runs across it (Clipper2), triangulated with its holes (<see cref="PolyTriangulator"/>),
    /// inside edges split to <see cref="AreaStep"/>; a shoulder and a skirt ring outward, as every polygon of the road;</item>
    /// <item>heights: on a road's carriageway edge the road's own drawn surface (the formula of TileWorld.HeightAt on a ribbon: graded height,
    /// ROAD_LIFT, bank, surface lift), blending over <see cref="AreaBlend"/> m to the smoothed natural ground (mean of a 3 × 3 grid
    /// ±<see cref="AreaGroundReach"/> m): the access road, the aisles drawn as service ribbons and the area meet without a step;</item>
    /// <item>one depth layer over the runs it borders (its edge covers their gravel shoulders) and under their junction pieces; plain asphalt
    /// (<see cref="RoadMarkings.PlainBit"/>, setts where its surface says so), UV3.y = <see cref="AreaTag"/>;</item>
    /// <item>kerb lines: its outline and lines every <see cref="CarveSpacing"/> m across it, so the carve flattens the terrain under it and no
    /// tree grows on it.</item>
    /// </list>
    /// An area the tile cannot see whole (it reaches further than the tile's runs, <see cref="RoadGraph.TilePad"/> less the blend, past the tile)
    /// or wider than <see cref="AreaMaxSize"/> is left out (counted in <see cref="LastAreasSkipped"/>).
    /// </summary>
    public static partial class RibbonMesh
    {
        /// <summary>UV3.y of an area's vertices (Rally/Road ignores it on polygons), so surveys and tests can tell them apart.</summary>
        public const float AreaTag = 9;
        /// <summary>The half width an area's vertices carry in UV1.x (the kerb distance UV0.x is capped there).</summary>
        public const float AreaHalf = 10f;
        /// <summary>Metres past a road's carriageway edge over which an area goes from the road's surface to its own (smoothed ground) height.</summary>
        public const double AreaBlend = 20;
        /// <summary>
        /// A path or railway bed (a strip) is pulled toward a road's height only as far as it could reach it from its own ground at
        /// <see cref="StripReachGrade"/> per metre past the road's edge plus <see cref="StripReachBase"/>; the pull fades out over
        /// <see cref="StripReachRamp"/> m of excess. Owner 2026-12-18, Hardangerbrua: once the Bu portal took its surveyed 50.6 m, a cycleway
        /// on the hillside 23 m above it (OSM 237168107) was blended down to the road in the portal's cut, and its kerb lines carved a 14–24 m
        /// pit into the mountain over the tunnel mouth. A road 20 m below or above a path is not a road the path meets.
        /// </summary>
        public const double StripReachGrade = 0.5, StripReachBase = 2, StripReachRamp = 2;
        /// <summary>A path or railway bed whose own ground lies further than this (m) over or under a road runs over or under it, also where it crosses its carriageway.</summary>
        public static float StripOver = 12;
        /// <summary>
        /// ... but a path this close (m) past a road's edge runs beside it, whatever its own ground is: at the foot of a cliff the terrain's 8 m grid has the rock there, and the path climbed 5 m up it beside the road
        /// (Bontelabo, Bergen, 60.40194, 5.31971). The pull fades out by <see cref="StripFar"/>. Not where its ground lies <see cref="StripCliff"/> over the road: that path runs on a wall or above a tunnel's mouth (Gulli, 7 to 9 m).
        /// </summary>
        public const double StripClose = 4.5, StripFar = 8, StripCliff = 7;
        /// <summary>A/B switch for previews and tests: false pulls strips toward every road within <see cref="AreaBlend"/> (before 2026-12-18).</summary>
        public static bool StripReach = true;
        /// <summary>A strip's kerb lines are carved flat this far (m) past its half width (<see cref="JPoly.KerbFlat"/>; the junction kerb's
        /// <see cref="Rally.World.RoadProfile.FilletFlat"/> was 8.75 m). A/B switch: <see cref="StripKerbOwnWidth"/>.</summary>
        public const float StripKerbApron = 1f;
        /// <summary>A/B switch for previews: false carves strips with the junction kerb's flat (before 2026-12-18).</summary>
        public static bool StripKerbOwnWidth = true;
        /// <summary>Outline edges are split to at most this, inside edges to <see cref="AreaInnerStep"/> (the surface follows the blend between
        /// them; the blend runs over 20 m and the smoothed ground over 24 m, so 6 m inside is close enough and keeps an Oslo tile's areas to
        /// a quarter of the triangles 3 m gave — they are the car's ground too and each costs memory there).</summary>
        public const double AreaStep = 5, AreaInnerStep = 10;
        /// <summary>At most this many inside points per area part (PolyTriangulator.Refine re-scans its triangles while it splits).</summary>
        const int AreaMaxRefine = 1500;
        /// <summary>Areas wider or longer than this (m) are left out.</summary>
        public const double AreaMaxSize = 300;
        /// <summary>The smoothed ground under an area: the mean of the ground on a 3 × 3 grid this far apart.</summary>
        public const double AreaGroundReach = 12;
        /// <summary>The shoulder ring outside an area's outline (m), and its drop (the ribbon's shoulder drop).</summary>
        const double AreaShoulder = 0.75;
        const float AreaShoulderDrop = RoadConstants.RoadCrown;

        /// <summary>Diagnostics: the areas the last build wrote, and those it left out (too big, not seen whole, not triangulated).</summary>
        public static int LastAreas, LastAreasSkipped;
        /// <summary>Diagnostics: the path and railway-bed polygons the last build wrote; the time spent on areas and on paths / beds (total and the
        /// longest single one, ms).</summary>
        public static int LastLineParts;
        public static double LastAreaMs, LastAreaMaxMs, LastLineMs, LastLineMaxMs;
        /// <summary>Diagnostics: vertices the last build wrote for its areas and for its paths / beds.</summary>
        public static int LastAreaVerts, LastLineVerts, LastRunVerts, LastJunctionVerts, LastUnionVerts;
        /// <summary>Paths and beds are written per square of a tile, LineSquares × LineSquares (512 m in a coarse tile).</summary>
        public const int LineSquares = 4;

        /// <summary>
        /// A tile that owns more car parks and squares than this is dense (a city centre: Oslo's tiles own ~100 each): there it keeps every one
        /// that touches a drawn street (a service aisle or driveway does not count), then the largest of the rest up to this many, and none under <see cref="AreaMinM2"/>. Measured
        /// 2026-12-11: Oslo's areas were most of the +0.3 GB of wasm heap the new road types cost. Fewer: every one is kept.
        /// </summary>
        public const int AreaBudgetPerTile = 40;
        /// <summary>In a dense tile, areas smaller than this (m²: a few parking spaces, a backyard) are left out.</summary>
        public const double AreaMinM2 = 150;

        /// <summary>The outline's area (m²).</summary>
        public static double AreaM2(RoadArea a)
        {
            double s = 0; var r = a.Outer;
            for (int i = 0, j = r.Count - 1; i < r.Count; j = i++) s += (r[j].E + r[i].E) * (r[j].N - r[i].N);
            return System.Math.Abs(s) * 0.5;
        }

        /// <summary>
        /// The areas a tile draws under <see cref="AreaBudgetPerTile"/> (see there); areas owned by other tiles pass through (they decide).
        /// <paramref name="touchesRoad"/>: the area meets a drawn carriageway. <paramref name="dropped"/>: the tile's areas left out.
        /// </summary>
        public static List<RoadArea> BudgetAreas(List<RoadArea> areas, Bounds25833 own, System.Func<RoadArea, bool> touchesRoad, out int dropped)
        {
            dropped = 0;
            if (areas == null) return null;
            var mine = new List<RoadArea>(); var result = new List<RoadArea>();
            foreach (var a in areas) { if (a.Outer != null && a.Outer.Count >= 4 && Owns(own, AreaAnchor(a))) mine.Add(a); else result.Add(a); }
            if (mine.Count <= AreaBudgetPerTile) { result.AddRange(mine); return result; }
            var rest = new List<(RoadArea a, double m2)>();
            int kept = 0;
            foreach (var a in mine)
            {
                double m2 = AreaM2(a);
                if (m2 < AreaMinM2) { dropped++; continue; }
                if (touchesRoad(a)) { result.Add(a); kept++; }
                else rest.Add((a, m2));
            }
            rest.Sort((x, y) => y.m2.CompareTo(x.m2));
            foreach (var (a, _) in rest)
            {
                if (kept < AreaBudgetPerTile) { result.Add(a); kept++; }
                else dropped++;
            }
            return result;
        }

        /// <summary>Unpaved car parks (gravel, grass …) take the gravel material.</summary>
        static bool AreaPaved(RoadArea a) => ProfileGrader.IsPaved(a.Tags);

        /// <summary>The tile that writes an area: the one holding the middle of its box.</summary>
        public static double2 AreaAnchor(RoadArea a)
        {
            double2 lo = new double2(double.MaxValue), hi = new double2(double.MinValue);
            foreach (var p in a.Outer) { lo = math.min(lo, new double2(p.E, p.N)); hi = math.max(hi, new double2(p.E, p.N)); }
            return (lo + hi) * 0.5;
        }

        /// <summary>
        /// One area's polygon in the build's scratch (<see cref="jv"/>, <see cref="jt"/>), or null (<paramref name="why"/>: not this tile's: null;
        /// left out: a reason). <paramref name="layer"/>: one over the runs it touches.
        /// </summary>
        static JPoly AreaPoly(List<Strip> strips, RoadArea a, Bounds25833? own, System.Func<Utm33, float> ground, out float layer, out string why,
            SegCells grid = null)
        {
            layer = 1; why = null;
            if (a.Outer == null || a.Outer.Count < 4) { why = "no outline"; return null; }
            double2 o = AreaAnchor(a);
            if (!Owns(own, o)) return null;
            double2 lo = new double2(double.MaxValue), hi = new double2(double.MinValue);
            foreach (var p in a.Outer) { lo = math.min(lo, new double2(p.E, p.N)); hi = math.max(hi, new double2(p.E, p.N)); }
            if (math.any(hi - lo > AreaMaxSize)) { why = "too big"; return null; }
            if (own.HasValue)
            {
                double m = RoadGraph.TilePad - AreaBlend * 0.5;
                var b = own.Value;
                if (lo.x < b.MinE - m || lo.y < b.MinN - m || hi.x > b.MaxE + m || hi.y > b.MaxN + m) { why = "beyond the tile's runs"; return null; }
            }
            var segs = SegsNear(strips, lo, hi, out float maxLayer);
            layer = maxLayer + 1;
            // The outline (mm from the anchor) less the carriageways across it.
            Point64 P64(double2 p) => new Point64((long)math.round((p.x - o.x) * UScale), (long)math.round((p.y - o.y) * UScale));
            var subj = new Paths64();
            var outer = new Path64(a.Outer.Count); foreach (var p in a.Outer) outer.Add(P64(new double2(p.E, p.N)));
            subj.Add(outer);
            var holes = new Paths64();
            foreach (var h in a.Holes) { var hp = new Path64(h.Count); foreach (var p in h) hp.Add(P64(new double2(p.E, p.N))); holes.Add(hp); }
            var shape = Clipper.Union(subj, FillRule.NonZero);
            if (holes.Count > 0) shape = Clipper.Difference(shape, holes, FillRule.NonZero);
            int code = RoadMarkings.PlainBit | (RoadMarkings.StyleOf(a.Tags, true) & RoadMarkings.SettsBit);
            // A pedestrian square is no more over a junction piece or car park than a path is (LinePolys).
            // A car park ends at a junction's kerb and meets it there: it lay over its asphalt at the height of its own roads (steps of 10 cm where the junction turns from one slope into the other, 2026-12-27).
            var under = a.Kind == "parking" ? KeepThrough ? JunctionOutlines(lo, hi, P64) : null : PathsLeaveRoadsWhole && RoadWinsOverBeds ? DrivableUnder(lo, hi, P64) : null;
            if (under != null && under.Count > 0) { shape = Clipper.Difference(shape, under, FillRule.NonZero); if (shape.Count == 0) { why = "all on the road"; return null; } }
            // On a tunnel's roof the open road before the mouth pulls it down as it does a path: a square hung into all three tubes of Økerntunnelen, from the road's height at the mouth to 3 m over it 12 m in (59.92900, 10.80620).
            if (AreasLeaveTubes)
            {
                var tubes = TubesInTheOpen(strips, new Bounds25833(lo.x, lo.y, hi.x, hi.y), grid ?? AreaSegGrid(strips, segs), ground, P64, false);
                if (tubes.Count > 0) { shape = Clipper.Difference(shape, tubes, FillRule.NonZero); if (shape.Count == 0) { why = "all in a tunnel's mouth"; return null; } }
            }
            return WriteArea(strips, segs, shape, o, ground, AreaPaved(a), code, null, o, out why, grid: grid, under: under);
        }

        /// <summary>
        /// The runs' ground segments within reach of a box (a bridge over an area or a tunnel under it is not its edge), and the highest depth
        /// layer of those touching it.
        /// </summary>
        static List<(int s, int i)> SegsNear(List<Strip> strips, double2 lo, double2 hi, out float maxLayer)
        {
            double reach = AreaBlend + RoadConstants.MaxHalf + 1;
            var segs = new List<(int s, int i)>();
            maxLayer = -1;
            for (int si = 0; si < strips.Count; si++)
            {
                var st = strips[si];
                var bb = StripBox(st);
                if (bb.hi.x < lo.x - reach || bb.lo.x > hi.x + reach || bb.hi.y < lo.y - reach || bb.lo.y > hi.y + reach) continue;
                for (int i = 0; i + 1 < st.Smp.Count; i++)
                {
                    if (st.Smp[i].Bridge || st.Smp[i + 1].Bridge || st.Smp[i].Tunnel || st.Smp[i + 1].Tunnel) continue;
                    double2 p0 = st.P[i], p1 = st.P[i + 1];
                    if (math.max(p0.x, p1.x) < lo.x - reach || math.min(p0.x, p1.x) > hi.x + reach || math.max(p0.y, p1.y) < lo.y - reach || math.min(p0.y, p1.y) > hi.y + reach) continue;
                    segs.Add((si, i));
                    if (math.max(p0.x, p1.x) >= lo.x - 2 && math.min(p0.x, p1.x) <= hi.x + 2 && math.max(p0.y, p1.y) >= lo.y - 2 && math.min(p0.y, p1.y) <= hi.y + 2) maxLayer = math.max(maxLayer, st.Layer);
                }
            }
            return segs;
        }

        /// <summary>
        /// A paved shape (mm from <paramref name="o"/>) as a polygon in the build's scratch: less the carriageways of <paramref name="segs"/>,
        /// triangulated, heights, kerb distance, shoulder and skirt rings, kerb lines. <paramref name="clip"/> (mm from o): edges lying on its
        /// sides are cuts between two tiles, not kerbs (no shoulder, no kerb line). <paramref name="at"/>: the tile that owns it.
        /// </summary>
        static JPoly WriteArea(List<Strip> strips, List<(int s, int i)> segs, Paths64 shape, double2 o, System.Func<Utm33, float> ground, bool paved, int code,
            Rect64? clip, double2 at, out string why, bool strip = false, SegCells grid = null, RailTracks.Bed rail = null, Paths64 under = null, List<double2> line = null)
        {
            why = null;
            var roads = new Paths64();
            Point64 P64(double2 p) => new Point64((long)math.round((p.x - o.x) * UScale), (long)math.round((p.y - o.y) * UScale));
            foreach (var (s, i) in segs)
            {
                var st = strips[s]; float half = st.Line.Lanes.Half;
                double2 p0 = st.P[i], p1 = st.P[i + 1], n0 = st.N[i] * half, n1 = st.N[i + 1] * half;
                roads.Add(new Path64(4) { P64(p0 - n0), P64(p1 - n1), P64(p1 + n1), P64(p0 + n0) });
            }
            if (clip.HasValue) shape = Clipper.RectClip(clip.Value, shape);
            var tree = new PolyTree64();
            var cl = new Clipper64();
            cl.AddSubject(shape);
            if (roads.Count > 0) cl.AddClip(roads);   // NonZero takes the overlapping quads as one (a Union first cost Oslo ~3 s per load)
            cl.Execute(roads.Count > 0 ? ClipType.Difference : ClipType.Union, FillRule.NonZero, tree);
            var parts = new List<(Path64 outer, List<Path64> holes)>();
            for (int i = 0; i < tree.Count; i++) AreaParts(tree.Child(i), parts);
            if (parts.Count == 0) { why = "nothing left beside the roads"; return null; }

            // The mesh: per part its rings (edges split to AreaStep), triangulated, Delaunay, inside edges split.
            var X = new List<double>(); var Y = new List<double>();
            var rings = new List<int[]>(); var tris = new List<int>();
            foreach (var (po, ph) in parts)
            {
                var part = new List<int[]>(1 + ph.Count) { AreaRing(po, X, Y, true) };
                foreach (var h in ph) part.Add(AreaRing(h, X, Y, false));
                var pt = new List<int>();
                if (!PolyTriangulator.Triangulate(X, Y, part, pt)) continue;   // a ring crossing itself: that part left out
                var fixedE = new HashSet<(int, int)>();
                foreach (var rr in part) for (int i = 0; i < rr.Length; i++) fixedE.Add(PolyTriangulator.Edge(rr[i], rr[(i + 1) % rr.Length]));
                // A strip too (2026-12-13): ear clipping a long bed or path left triangles from one end to the other, and their heights
                // were interpolated over 100 m and more — a railway bed 18 cm high 125 m from a road on its mound (RoadTypeTests.LevelCrossing).
                PolyTriangulator.Delaunay(X, Y, pt, fixedE);
                // A strip (a path, a bed: 2.4–3.4 m wide) needs no inside points: its outline is split every AreaStep.
                if (!strip) PolyTriangulator.Refine(X, Y, pt, fixedE, AreaInnerStep, AreaMaxRefine);
                tris.AddRange(pt);
                rings.AddRange(part);
            }
            if (tris.Count == 0) { why = "not triangulated"; return null; }

            // A ring edge along a side of the clip box: the cut between this tile's part and the next tile's, not a kerb.
            bool OnClip(double2 pa, double2 pb)
            {
                if (!clip.HasValue) return false;
                var c = clip.Value; const double tol = 0.002;
                bool Side(double u, double v, long s) => math.abs(u - s / UScale) < tol && math.abs(v - s / UScale) < tol;
                return Side(pa.x, pb.x, c.left) || Side(pa.x, pb.x, c.right) || Side(pa.y, pb.y, c.bottom) || Side(pa.y, pb.y, c.top);
            }
            // The surface just outside a ring edge (right of it) is one the shape was cut at.
            bool Beside(double2 pa, double2 pb)
            {
                if (under == null || under.Count == 0) return false;
                var d = math.normalizesafe(pb - pa); var p = P64((pa + pb) * 0.5 + new double2(d.y, -d.x) * 0.1 + o);
                int winding = 0;   // outlines run counter-clockwise, their holes clockwise
                foreach (var t in under)
                {
                    long x0 = long.MaxValue, x1 = long.MinValue, y0 = long.MaxValue, y1 = long.MinValue; foreach (var c in t) { x0 = System.Math.Min(x0, c.X); x1 = System.Math.Max(x1, c.X); y0 = System.Math.Min(y0, c.Y); y1 = System.Math.Max(y1, c.Y); }
                    if (p.X < x0 || p.X > x1 || p.Y < y0 || p.Y > y1) continue;
                    if (Clipper.PointInPolygon(p, t) != PointInPolygonResult.IsOutside) winding += Clipper.IsPositive(t) ? 1 : -1;
                }
                if (winding > 0) return true;
                return false;
            }
            // Heights and the kerb distance (to outline edges that are not a carriageway's edge).
            var near = grid ?? AreaSegGrid(strips, segs);
            int n = X.Count;
            var ys = new float[n];
            var kerbs = KeepThrough && rail == null && grid != null ? kerbMap ??= new KerbMap(strips, grid, ground) : null;
            for (int i = 0; i < n; i++) { var p = new double2(X[i], Y[i]) + o; ys[i] = line != null && PathsLevel ? PathY(strips, near, p, ground, line) : AreaSurfaceY(strips, near, p, ground, strip, rail); if (kerbs != null) ys[i] += kerbs.Shift(p); }
            var kerbEdges = new List<(double2 a, double2 b)>();
            var ringKerb = new List<bool[]>();
            foreach (var r in rings)
            {
                var flags = new bool[r.Length];
                for (int k = 0; k < r.Length; k++)
                {
                    double2 pa = new double2(X[r[k]], Y[r[k]]), pb = new double2(X[r[(k + 1) % r.Length]], Y[r[(k + 1) % r.Length]]);
                    // Within a metre of a carriageway the edge is the road's (its own shoulder is there): no kerb, no shoulder ring (the jagged cut
                    // along a road's 5 m segments folded the ring into spikes).
                    // Nor along a junction piece it was cut at: that surface goes on there.
                    flags[k] = !OnCarriageway(strips, near, (pa + pb) * 0.5 + o, 1.0) && !OnClip(pa, pb) && !Beside(pa, pb);
                    if (flags[k]) kerbEdges.Add((pa, pb));
                }
                ringKerb.Add(flags);
            }
            var poly = new JPoly { At = at, Paved = paved, V0 = jvN, T0 = jtN, SurfaceOnly = true };
            void V(double2 p, float y, float d)
            {
                jv.Room(jvN + 1);
                jv[jvN++] = new JVert { P = p, Y = y, Uv = new float2(d, 0), Uv1 = new float2(AreaHalf + 16 * code, -1), Uv2 = new float2(-99, 0) };
            }
            void T(int p, int q, int r)   // counter-clockwise in (E, N): written clockwise (Unity's front face)
            {
                jt.Room(jtN + 3);
                jt[jtN++] = p; jt[jtN++] = r; jt[jtN++] = q;
            }
            // The kerb edges in 4 m cells: the distance is only wanted up to AreaHalf.
            var kerbCells = new Dictionary<long, List<int>>(LongKeys.Comparer);
            for (int e = 0; e < kerbEdges.Count; e++)
            {
                double2 lo = math.min(kerbEdges[e].a, kerbEdges[e].b), hi = math.max(kerbEdges[e].a, kerbEdges[e].b);
                for (int x = (int)math.floor(lo.x / 4); x <= (int)math.floor(hi.x / 4); x++)
                    for (int z = (int)math.floor(lo.y / 4); z <= (int)math.floor(hi.y / 4); z++)
                    {
                        long key = GridKey(x, z);
                        if (!kerbCells.TryGetValue(key, out var l)) kerbCells[key] = l = new List<int>(4);
                        l.Add(e);
                    }
            }
            int v0 = jvN;
            int reachCells = (int)math.ceil(AreaHalf / 4);
            for (int i = 0; i < n; i++)
            {
                var p = new double2(X[i], Y[i]);
                double best2 = AreaHalf * AreaHalf;
                int cx = (int)math.floor(p.x / 4), cz = (int)math.floor(p.y / 4);
                for (int x = cx - reachCells; x <= cx + reachCells; x++)
                    for (int z = cz - reachCells; z <= cz + reachCells; z++)
                        if (kerbCells.TryGetValue(GridKey(x, z), out var l))
                            foreach (var e in l) best2 = math.min(best2, PtSeg2(p, kerbEdges[e].a, kerbEdges[e].b));
                // A strip has no inside points: every vertex lies on its outline, and a kerb distance of 0 there made Rally/Road draw the whole
                // strip as its ravelled edge (a pale bed, a path half gravel). Its surface reads as inside; the shoulder ring gives its edge.
                V(p + o, ys[i], strip ? StripInside : (float)math.sqrt(best2));
            }
            for (int t = 0; t < tris.Count; t += 3) T(v0 + tris[t], v0 + tris[t + 1], v0 + tris[t + 2]);
            // Shoulder and skirt rings outward (right of every ring: outer rings run counter-clockwise, holes clockwise).
            float shoulderU = -RoadConstants.ShoulderOf(AreaHalf), skirtU = shoulderU - 0.5f;
            var kerbP = new List<double2[]>(); var kerbY = new List<float[]>();
            for (int r = 0; r < rings.Count; r++)
            {
                var ring = rings[r]; int m = ring.Length;
                int s0 = jvN;
                for (int k = 0; k < m; k++)
                {
                    double2 pp = new double2(X[ring[(k + m - 1) % m]], Y[ring[(k + m - 1) % m]]), pc = new double2(X[ring[k]], Y[ring[k]]), pn = new double2(X[ring[(k + 1) % m]], Y[ring[(k + 1) % m]]);
                    double2 e0 = math.normalizesafe(pc - pp), e1 = math.normalizesafe(pn - pc);
                    double2 r0 = new double2(e0.y, -e0.x), r1 = new double2(e1.y, -e1.x);
                    double2 mit = math.normalizesafe(r0 + r1, r1);
                    double cosH = math.max(math.dot(mit, r1), 0.7);   // a sharp corner: the ring cut short, not a spike
                    double2 outv = mit / cosH;
                    float y = ys[ring[k]];
                    V(pc + o + outv * AreaShoulder, y - AreaShoulderDrop, shoulderU);
                    V(pc + o + outv * (AreaShoulder + SkirtOut), y - AreaShoulderDrop - SkirtDrop, skirtU);
                }
                for (int k = 0; k < m; k++)
                {
                    // Along a carriageway's edge the ribbon is the surface past it: no shoulder (it would be the car's ground there, 6 cm low).
                    int k1 = (k + 1) % m;
                    int kc = v0 + ring[k], kn = v0 + ring[k1], sc = s0 + 2 * k, sn = s0 + 2 * k1;
                    if (!ringKerb[r][k])
                    {
                        // Straight to the skirt's foot, under that carriageway: seen only where the road lies lower than the path or car park.
                        if (!OnClip(new double2(X[ring[k]], Y[ring[k]]), new double2(X[ring[k1]], Y[ring[k1]]))) { T(sc + 1, sn + 1, kn); T(sc + 1, kn, kc); }
                        continue;
                    }
                    T(sc, sn, kn); T(sc, kn, kc);
                    T(sc + 1, sn + 1, sn); T(sc + 1, sn, sc);
                }
                // Kerb lines (carve): runs of edges that are not a cut between tiles.
                var chainP = new List<double2>(); var chainY = new List<float>();
                for (int k = 0; k <= m; k++)
                {
                    bool cut = k < m && OnClip(new double2(X[ring[k]], Y[ring[k]]), new double2(X[ring[(k + 1) % m]], Y[ring[(k + 1) % m]]));
                    chainP.Add(new double2(X[ring[k % m]], Y[ring[k % m]]) + o); chainY.Add(ys[ring[k % m]]);
                    if (cut || k == m)
                    {
                        if (chainP.Count >= 2) { kerbP.Add(chainP.ToArray()); kerbY.Add(chainY.ToArray()); }
                        chainP.Clear(); chainY.Clear();
                    }
                }
            }
            // Carve lines across it every CarveSpacing m (points every 5 m at the surface's height), so no terrain shows through its inside
            // (a strip is narrower than its outline's kerb flat: none needed).
            if (!strip)
            {
                var edges = new List<(double ax, double ay, double bx, double by)>();
                double2 mlo = new double2(double.MaxValue), mhi = new double2(double.MinValue);
                foreach (var ri in rings)
                    for (int k = 0; k < ri.Length; k++)
                    {
                        int k1 = (k + 1) % ri.Length;
                        edges.Add((X[ri[k]], Y[ri[k]], X[ri[k1]], Y[ri[k1]]));
                        mlo = math.min(mlo, new double2(X[ri[k]], Y[ri[k]])); mhi = math.max(mhi, new double2(X[ri[k]], Y[ri[k]]));
                    }
                for (double yl = mlo.y + CarveSpacing * 0.5; yl < mhi.y; yl += CarveSpacing)
                {
                    var xs = new List<double>();
                    foreach (var (ax, ay, bx, by) in edges)
                    {
                        if ((ay <= yl) == (by <= yl)) continue;
                        xs.Add(ax + (yl - ay) * (bx - ax) / (by - ay));
                    }
                    xs.Sort();
                    for (int k = 0; k + 1 < xs.Count; k += 2)
                    {
                        double x0 = xs[k] + 0.5, x1 = xs[k + 1] - 0.5;
                        if (x1 - x0 < 1) continue;
                        int cnt = (int)math.ceil((x1 - x0) / 5);
                        var pts = new double2[cnt + 1]; var hy = new float[cnt + 1];
                        for (int j = 0; j <= cnt; j++)
                        {
                            pts[j] = new double2(math.lerp(x0, x1, (double)j / cnt), yl) + o;
                            hy[j] = AreaSurfaceY(strips, near, pts[j], ground) + (kerbs?.Shift(pts[j]) ?? 0);
                        }
                        kerbP.Add(pts); kerbY.Add(hy);
                    }
                }
            }
            poly.KerbP = kerbP.ToArray(); poly.KerbY = kerbY.ToArray();
            poly.VN = jvN - poly.V0; poly.TN = jtN - poly.T0;
            if (grid == null) near.Clear();
            return poly;
        }

        // ---- Paths and railway beds (phase 2) ----------------------------------------------------------------------------------------

        /// <summary>A cycle / foot path or a railway bed as a strip: its centre line, width, material and style (<see cref="LineAreasOf"/>).</summary>
        public sealed class LineArea
        {
            public long Id; public List<double2> Points; public float Width; public bool Paved; public int Code;
            /// <summary>0 a path, 1 a railway bed, 2 a tram track's bed (none where it runs in a street).</summary>
            public int Kind;
            /// <summary>The timetable's trains run here: the bed lies at the table's height (<see cref="RailTracks"/>) and is drawn in a dense tile too.</summary>
            public bool Trains;
        }

        /// <summary>Path widths (m): a gang- og sykkelvei (cycleway) 3 m, a designated footway or path 2.5 m; railway beds: standard gauge 3.4 m,
        /// narrow gauge 2.8 m, tram 2.4 m. An OSM <c>width</c> on a path wins.</summary>
        public const float CyclewayWidth = 3f, FootwayWidth = 2.5f, RailBedWidth = 3.4f, NarrowBedWidth = 2.8f, TramBedWidth = 2.4f;

        /// <summary>
        /// Paths and railway beds are left out of a tile where more than this many metres of them lie in it (a city centre: Oslo's tiles carry
        /// 20–60 km of cycleways and station tracks). Measured 2026-12-11 in Oslo (dev build): they doubled the time a tile's roads take to
        /// draw and cost ~400 MB of wasm heap; a town or the countryside stays well under it and keeps them. Their tram rails in the streets
        /// are drawn either way.
        /// </summary>
        public const double MaxLineMetresPerTile = 12000;

        /// <summary>The metres of <paramref name="lines"/> inside the box (segments counted by their middle).</summary>
        public static double LineMetresIn(List<LineArea> lines, Bounds25833 b)
        {
            double m = 0;
            foreach (var la in lines)
                for (int i = 0; i + 1 < la.Points.Count; i++)
                {
                    var mid = (la.Points[i] + la.Points[i + 1]) * 0.5;
                    if (mid.x >= b.MinE && mid.x < b.MaxE && mid.y >= b.MinN && mid.y < b.MaxN) m += math.distance(la.Points[i], la.Points[i + 1]);
                }
            return m;
        }

        /// <summary>
        /// The strips of a road answer's paths and railway lines: bridges and tunnels left out (the strip lies on the ground), yards, sidings
        /// and spurs too. A path is asphalt unless its surface says otherwise, plain (no lines); a bed is gravel.
        /// </summary>
        public static List<LineArea> LineAreasOf(RoadGraphData d)
        {
            var list = new List<LineArea>();
            if (d == null) return list;
            bool Ground(RoadWay w) { var b = w.Tag("bridge"); var t = w.Tag("tunnel"); return (b == null || b == "no") && (t == null || t == "no"); }
            List<double2> Pts(RoadWay w) { var l = new List<double2>(w.Nodes.Count); foreach (var p in w.Nodes) l.Add(new double2(p.E, p.N)); return l; }
            if (d.Paths != null)
                foreach (var w in d.Paths)
                {
                    if (w.Nodes == null || w.Nodes.Count < 2 || !Ground(w)) continue;
                    float width = RoadWidths.Tagged(w.Tags) is float t && t <= 6f ? t : w.Kind == "cycleway" ? CyclewayWidth : FootwayWidth;
                    bool paved = ProfileGrader.IsPaved(w.Tags);
                    list.Add(new LineArea { Id = w.Id, Points = Pts(w), Width = width, Paved = paved, Code = RoadMarkings.PlainBit | RoadMarkings.StyleOf(w.Tags, paved), Kind = 0 });
                }
            if (d.Rails != null)
                foreach (var w in d.Rails)
                {
                    if (w.Nodes == null || w.Nodes.Count < 2 || !Ground(w)) continue;
                    if (RailTracks.Carries(w))
                    {
                        foreach (var part in RailTracks.OnGround(w)) if (part.Count > 1) list.Add(new LineArea { Id = w.Id, Points = part, Width = RailBedWidth, Paved = false, Code = RoadMarkings.PlainBit, Kind = 1, Trains = true });
                        continue;
                    }
                    var service = w.Tag("service");
                    if (service == "yard" || service == "siding" || service == "spur" || service == "crossover") continue;
                    var kind = w.Tag("railway");
                    bool tram = kind == "tram";
                    float width = tram ? TramBedWidth : kind == "narrow_gauge" ? NarrowBedWidth : RailBedWidth;
                    list.Add(new LineArea { Id = w.Id, Points = tram ? RailCurve.Of(d.Rails).Line(w) : Pts(w), Width = width, Paved = false, Code = RoadMarkings.PlainBit, Kind = tram ? 2 : 1 });   // a tram's bed bends with its rails
                }
            return list;
        }

        /// <summary>
        /// A tile's paths (kind 0) or railway beds (kinds 1 and 2) as one polygon, clipped exactly to the tile (each tile draws its own part; the
        /// next tile's part meets it with the same heights: the same roads within reach, the same ground): the strips merged where they cross or
        /// run side by side, less the carriageways (a tram bed less a carriageway widened by <see cref="TramStreetPad"/>: none in its street).
        /// </summary>
        static IEnumerable<(JPoly poly, float layer)> LinePolys(List<Strip> strips, List<LineArea> lines, bool rails, Bounds25833 own, System.Func<Utm33, float> ground,
            SegCells grid = null)
        {
            // One polygon per line (no union over all lines: a 512 m square of Oslo's paths as one ring with holes cost the ear clipping
            // hundreds of ms); where two lines cross, the same height function draws both at one height. Line by line, so the build can take a break after each (2026-12-27: a square's
            // paths in one go took a third of a second at Fetsund).
            double2 o = new double2(own.MinE, own.MinN);
            Point64 P64(double2 p) => new Point64((long)math.round((p.x - o.x) * UScale), (long)math.round((p.y - o.y) * UScale));
            var segs = SegsNear(strips, new double2(own.MinE, own.MinN), new double2(own.MaxE, own.MaxN), out float maxLayer);
            float layer = maxLayer + 1;
            var clip = new Rect64(0, 0, (long)math.round((own.MaxE - own.MinE) * UScale), (long)math.round((own.MaxN - own.MinN) * UScale));
            var at = new double2((own.MinE + own.MinE + (own.MaxE - own.MinE)) * 0.5, (own.MinN + own.MinN + (own.MaxN - own.MinN)) * 0.5);
            Paths64 streets = null, tubes = null;
            foreach (var la in lines)
            {
                if ((la.Kind != 0) != rails) continue;
                double2 lo = new double2(double.MaxValue), hi = new double2(double.MinValue);
                foreach (var p in la.Points) { lo = math.min(lo, p); hi = math.max(hi, p); }
                if (hi.x < own.MinE - 5 || lo.x > own.MaxE + 5 || hi.y < own.MinN - 5 || lo.y > own.MaxN + 5) continue;
                var path = new Path64(la.Points.Count); foreach (var p in la.Points) path.Add(P64(p));
                var shape = Clipper.InflatePaths(new Paths64 { path }, la.Width * 0.5 * UScale, JoinType.Round, EndType.Butt, 2, 50);
                shape = Clipper.RectClip(clip, shape);
                if (shape.Count == 0) continue;
                if (!rails)
                {
                    tubes ??= TubesInTheOpen(strips, own, grid ?? AreaSegGrid(strips, segs), ground, P64, true);
                    if (tubes.Count > 0) shape = Clipper.Difference(shape, tubes, FillRule.NonZero);
                    if (shape.Count == 0) continue;
                }
                if (la.Kind == 2)
                {
                    // A tram bed only off the streets: less each carriageway widened by TramStreetPad.
                    if (streets == null)
                    {
                        var q = new Paths64();
                        foreach (var (s, i) in segs)
                        {
                            var st = strips[s]; float half = st.Line.Lanes.Half + TramStreetPad;
                            double2 p0 = st.P[i], p1 = st.P[i + 1], n0 = st.N[i] * half, n1 = st.N[i + 1] * half;
                            q.Add(new Path64(4) { P64(p0 - n0), P64(p1 - n1), P64(p1 + n1), P64(p0 + n0) });
                        }
                        streets = Clipper.Union(q, FillRule.NonZero);
                    }
                    if (streets.Count > 0) shape = Clipper.Difference(shape, streets, FillRule.NonZero);
                    if (shape.Count == 0) continue;
                }
                // The road wins (owner 2026-12-17, Solli plass): no railway or tram bed over a junction piece or car park this build drew (a tram
                // turning through a junction's corner, outside both streets' bands): their surface goes on, the rails lie flush in it (RailMesh.SurfaceY).
                // Nor a foot or cycle path (2026-12-27): the car's ground is the road there, and the path drawn up to 0.4 m over it swallowed the wheels.
                var under = (rails || PathsLeaveRoadsWhole) && RoadWinsOverBeds ? DrivableUnder(lo - la.Width, hi + la.Width, P64, la.Points, la.Width) : null;
                if (under != null && under.Count > 0) shape = Clipper.Difference(shape, under, FillRule.NonZero);
                if (shape.Count == 0) continue;
                // Only the runs near this line take part in its carriageway cut and heights.
                var mySegs = new List<(int s, int i)>();
                double reach = AreaBlend + RoadConstants.MaxHalf + 1;
                foreach (var (s, i) in segs)
                {
                    double2 p0 = strips[s].P[i], p1 = strips[s].P[i + 1];
                    if (math.max(p0.x, p1.x) < lo.x - reach || math.min(p0.x, p1.x) > hi.x + reach || math.max(p0.y, p1.y) < lo.y - reach || math.min(p0.y, p1.y) > hi.y + reach) continue;
                    mySegs.Add((s, i));
                }
                double2 lo0 = new double2(own.MinE, own.MinN), hi0 = new double2(own.MaxE, own.MaxN);
                var poly = WriteArea(strips, mySegs, shape, o, ground, !rails && la.Paved, la.Code, clip, at, out _, strip: true, grid: grid, under: PathsLeaveRoadsWhole ? under : null, rail: la.Trains ? new RailTracks.Bed(la.Points, lo0, hi0) : null, line: rails ? null : la.Points);
                // Its outline is carved at its own width (owner 2026-12-18, option 1): the junction kerb's 8.75 m flat either side cut a
                // shelf 20 m wide into the hill along every path on a slope (Bergen South: pit holes).
                if (poly != null) { if (StripKerbOwnWidth) poly.KerbFlat = la.Width * 0.5f + StripKerbApron; yield return (poly, layer); }
            }
        }

        /// <summary>
        /// The plan of the road tubes where a path (<paramref name="strip"/>) or a car park or square over them would lie lower than their roof: the shell stands out of the ground there and hides what lies on it, and from inside a path hung across the
        /// tube under its ceiling (59.31435, 10.37010, Gulli miljøtunnel, 2026-12-27). No path is drawn there. Owner: "tunnels smooth and empty". The path's own height counts, not the ground's: near a
        /// portal the road in front of it pulls a path down to 3 m under the ground (Gulli's western tube, 2026-12-28).
        /// </summary>
        static Paths64 TubesInTheOpen(List<Strip> strips, Bounds25833 own, SegCells grid, System.Func<Utm33, float> ground, System.Func<double2, Point64> p64, bool strip)
        {
            var q = new Paths64();
            foreach (var st in strips)
            {
                if (!strip) { var bb = StripBox(st); if (bb.hi.x < own.MinE - 30 || bb.lo.x > own.MaxE + 30 || bb.hi.y < own.MinN - 30 || bb.lo.y > own.MaxN + 30) continue; }   // once per area: most runs are far off
                var lanes = st.Line.Lanes; double half = RoadConstants.TunnelHalf(lanes.Half, lanes.Tube) + RoadConstants.TunnelWallThick; float roof = RoadConstants.TunnelCrown(lanes.Half, lanes.Tube) + RoadConstants.TunnelRoofThick(lanes.Tube);
                bool Low(int i)
                {
                    if (i < 0 || i + 1 >= st.Smp.Count || !st.Smp[i].Tunnel || !st.Smp[i + 1].Tunnel) return false;
                    double2 mid = (st.P[i] + st.P[i + 1]) / 2; float road = 0.5f * (st.Smp[i].RoadY + st.Smp[i + 1].RoadY);
                    if (mid.x < own.MinE - 15 - half || mid.x > own.MaxE + 15 + half || mid.y < own.MinN - 15 - half || mid.y > own.MaxN + 15 + half) return false;
                    for (int side = -1; side <= 1; side++) { float over = AreaSurfaceY(strips, grid, mid + st.N[i] * half * side, ground, strip, path: strip) - road; if (over > 1f && over < roof) return true; }
                    return false;
                }
                bool before = false, low = Low(0);
                for (int i = 0; i + 1 < st.Smp.Count; i++)
                {
                    bool next = Low(i + 1), any = before || low || next; before = low; low = next;
                    if (!any || !st.Smp[i].Tunnel || !st.Smp[i + 1].Tunnel) continue;   // (the pieces next to a low one too: a path's triangles are 5 m long)
                    double2 p0 = st.P[i], p1 = st.P[i + 1], n0 = st.N[i] * (half + AreaShoulder), n1 = st.N[i + 1] * (half + AreaShoulder);   // (the path's own shoulder goes on past the cut: it stood 0.15 m inside the wall)
                    q.Add(new Path64(4) { p64(p0 - n0), p64(p1 - n1), p64(p1 + n1), p64(p0 + n0) });
                }
            }
            return q.Count > 1 ? Clipper.Union(q, FillRule.NonZero) : q;
        }

        /// <summary>The kerb distance (UV0.x) a strip's outline vertices carry: inside the edge band, so the surface shades as surface.</summary>
        const float StripInside = 1.5f;

        /// <summary>A tram bed is left out within this of a street's carriageway edge (the track runs in the street there: rails only).</summary>
        public const float TramStreetPad = 1.5f;

        /// <summary>A/B (PreviewShots -previewTramsOff): false draws railway beds over junction pieces and car parks as before 2026-12-17.</summary>
        public static bool RoadWinsOverBeds = true;

        /// <summary>Car parks and squares are left out where they would hang into a tunnel's tube (A/B).</summary>
        public static bool AreasLeaveTubes = true;

        /// <summary>Foot and cycle paths and squares too leave junction pieces and car parks whole (A/B).</summary>
        public static bool PathsLeaveRoadsWhole = true;

        /// <summary>The triangles (counter-clockwise) of the junction pieces and car parks this build has written so far (<see cref="LastJunctionSurfaces"/>:
        /// the build's own list while it steps) that reach into the box: what a railway bed must leave whole.</summary>
        /// <param name="line">a path or bed: only the pieces within <paramref name="pad"/> m of the box of one of its stretches.</param>
        static Paths64 DrivableUnder(double2 lo, double2 hi, System.Func<double2, Point64> p64, IReadOnlyList<double2> line = null, double pad = 0)
        {
            var q = new Paths64(); underSegs.Clear();
            foreach (var jp in LastJunctionSurfaces)
            {
                if (jp.NoCars || jp.Road) continue;
                jp.Box(out var jlo, out var jhi);
                if (jhi.x < lo.x || jlo.x > hi.x || jhi.y < lo.y || jlo.y > hi.y) continue;
                if (line != null)
                {
                    underSegs.Clear();
                    for (int i = 0; i + 1 < line.Count; i++)
                    {
                        double2 sl = math.min(line[i], line[i + 1]) - pad, sh = math.max(line[i], line[i + 1]) + pad;
                        if (!(jhi.x < sl.x || jlo.x > sh.x || jhi.y < sl.y || jlo.y > sh.y)) underSegs.Add((sl, sh));
                    }
                    if (underSegs.Count == 0) continue;
                }
                foreach (var ring in jp.Outline()) { var path = new Path64(ring.Length); foreach (var c in ring) path.Add(p64(c)); q.Add(path); }
            }
            return q;
        }
        static readonly List<(double2 lo, double2 hi)> underSegs = new List<(double2, double2)>();

        /// <summary>An outer ring and its holes from a Clipper tree node (islands in a hole are parts of their own); slivers under 1 m² dropped.</summary>
        static void AreaParts(PolyPath64 pp, List<(Path64 outer, List<Path64> holes)> parts)
        {
            if (pp.Polygon == null) return;
            if (System.Math.Abs(Clipper.Area(pp.Polygon)) < UScale * UScale) { for (int i = 0; i < pp.Count; i++) for (int j = 0; j < pp.Child(i).Count; j++) AreaParts(pp.Child(i).Child(j), parts); return; }
            var hs = new List<Path64>();
            for (int i = 0; i < pp.Count; i++)
            {
                var h = pp.Child(i);
                if (System.Math.Abs(Clipper.Area(h.Polygon)) >= 0.05 * UScale * UScale) hs.Add(h.Polygon);
                for (int j = 0; j < h.Count; j++) AreaParts(h.Child(j), parts);
            }
            parts.Add((pp.Polygon, hs));
        }

        /// <summary>A ring's points (metres from the anchor) appended to X, Y with its long edges split to <see cref="AreaStep"/>; its indices, outer
        /// counter-clockwise, holes clockwise.</summary>
        static int[] AreaRing(Path64 path, List<double> X, List<double> Y, bool outer)
        {
            var pts = new List<double2>(path.Count * 2);
            int n = path.Count;
            for (int i = 0; i < n; i++)
            {
                double2 a = new double2(path[i].X, path[i].Y) / UScale, b = new double2(path[(i + 1) % n].X, path[(i + 1) % n].Y) / UScale;
                int split = (int)math.ceil(math.distance(a, b) / AreaStep);
                for (int k = 0; k < math.max(split, 1); k++) pts.Add(math.lerp(a, b, (double)k / math.max(split, 1)));
            }
            double area = 0;
            for (int i = 0; i < pts.Count; i++) { var p = pts[i]; var q = pts[(i + 1) % pts.Count]; area += p.x * q.y - q.x * p.y; }
            if ((area > 0) != outer) pts.Reverse();
            var idx = new int[pts.Count];
            for (int i = 0; i < pts.Count; i++) { idx[i] = X.Count; X.Add(pts[i].x); Y.Add(pts[i].y); }
            return idx;
        }

        /// <summary>Every ground segment of the build's runs in the 16 m height grid, made once per build for all its areas and strips (one grid per
        /// area was a second of Oslo's load).</summary>
        static SegCells TileSegGrid(List<Strip> strips)
        {
            var segs = new List<(int s, int i)>();
            for (int si = 0; si < strips.Count; si++)
            {
                var st = strips[si];
                for (int i = 0; i + 1 < st.Smp.Count; i++)
                    if (!(st.Smp[i].Bridge || st.Smp[i + 1].Bridge || st.Smp[i].Tunnel || st.Smp[i + 1].Tunnel)) segs.Add((si, i));
            }
            return AreaSegGrid(strips, segs);
        }

        /// <summary>The runs' ground segments near an area in 16 m cells (the reach of a height question: the widest carriageway plus the blend).</summary>
        static SegCells AreaSegGrid(List<Strip> strips, List<(int s, int i)> segs)
        {
            var grid = new SegCells();
            double reach = AreaBlend + RoadConstants.MaxHalf;
            for (int round = 0; round < 2; round++)
            {
                foreach (var (s, i) in segs)
                {
                    double2 a = strips[s].P[i], b = strips[s].P[i + 1];
                    double2 lo = math.min(a, b) - reach, hi = math.max(a, b) + reach;
                    for (int x = (int)math.floor(lo.x / 16); x <= (int)math.floor(hi.x / 16); x++)
                        for (int z = (int)math.floor(lo.y / 16); z <= (int)math.floor(hi.y / 16); z++)
                            if (round == 0) grid.Count(GridKey(x, z)); else grid.Put(GridKey(x, z), s, i);
                }
                if (round == 0) grid.Ready();
            }
            return grid;
        }

        /// <summary>
        /// A/B: a path's own ground goes up and down with the road beside it: by as much as the road lies over or under the terrain it was laid in, all of it within <see cref="StripClose"/> of the lane, none at
        /// <see cref="AreaBlend"/>. Where the road's height is measured and the 20 m terrain is metres off, the terrain is off beside it too; a path on a real wall over its road keeps its distance to it.
        /// </summary>
        public static bool PathsFollowRoads = true;
        /// <summary>A road this little over or under its terrain (m) is an ordinary cut or bank: the path beside it keeps its own ground.</summary>
        const double PathLeast = 0.5;
        /// <summary>A/B: false gives every point of a path its own height, as before 2027-01-01.</summary>
        public static bool PathsLevel = true;
        /// <summary>A foot or cycle path falls across at most this much (m per m from its middle line).</summary>
        const float PathCrossFall = 0.1f;

        /// <summary>
        /// A path's height at a point: what <see cref="AreaSurfaceY"/> gives, but no farther from the height of its middle line beside it than its cross fall allows. Point by point its inner edge took the height of
        /// the road beside it and its outer edge the old ground's: a wall of asphalt where the road goes down in a cutting (Lyderhornsveien, Bergen, 60.36278, 5.24569).
        /// </summary>
        static float PathY(List<Strip> strips, SegCells near, double2 p, System.Func<Utm33, float> ground, List<double2> line)
        {
            double best = double.MaxValue; double2 c = p;
            for (int i = 0; i + 1 < line.Count; i++)
            {
                double2 a = line[i], ab = line[i + 1] - a; double l2 = math.lengthsq(ab);
                double2 q = a + ab * (l2 > 1e-12 ? math.saturate(math.dot(p - a, ab) / l2) : 0); double d2 = math.distancesq(p, q);
                if (d2 < best) { best = d2; c = q; }
            }
            float y = AreaSurfaceY(strips, near, p, ground, true, path: true), mid = AreaSurfaceY(strips, near, c, ground, true, path: true), most = PathCrossFall * (float)math.sqrt(best);
            return math.clamp(y, mid - most, mid + most);
        }

        /// <summary>The point lies on a run's carriageway (within its half width plus <paramref name="tol"/>).</summary>
        static bool OnCarriageway(List<Strip> strips, SegCells grid, double2 p, double tol)
        {
            if (!grid.TryGetValue(GridKey((int)math.floor(p.x / 16), (int)math.floor(p.y / 16)), out var l)) return false;
            foreach (var (s, i) in l)
            {
                float half = strips[s].Line.Lanes.Half;
                if (PtSeg2(p, strips[s].P[i], strips[s].P[i + 1]) <= (half + tol) * (half + tol)) return true;
            }
            return false;
        }

        /// <summary>
        /// An area's surface height at <paramref name="p"/> (lift included): on a run's carriageway that run's drawn surface; past it each run
        /// within <see cref="AreaBlend"/> of its edge pulls toward its edge's height (weight 1 → 0 by smoothstep), the rest is the smoothed ground.
        /// Continuous everywhere (every weight is), so the polygon has no step where the nearest road changes. A <paramref name="strip"/> (path,
        /// railway bed) is pulled only by roads it could reach from its own ground (<see cref="StripReachGrade"/>).
        /// </summary>
        static float AreaSurfaceY(List<Strip> strips, SegCells grid, double2 p, System.Func<Utm33, float> ground, bool strip = false, RailTracks.Bed rail = null, bool path = false)
        {
            path &= PathsFollowRoads; float top = RoadConstants.RoadLift + RoadConstants.SurfaceLift(0, 1);
            float bed = rail != null ? rail.Top(p) : float.NaN;   // a railway's even height, not the ground's
            double sum = 0, wsum = 0, wmax = 0;
            double own = !strip || !StripReach ? double.NaN : !float.IsNaN(bed) ? bed : SmoothGround(p, ground) + top;
            float onY = 0; double onDepth = double.MaxValue, shift = 0;
            double Laid(double2 c) => ground == null ? double.NaN : ground(new Utm33(c.x, c.y));   // the terrain a road was laid in
            if (grid.TryGetValue(GridKey((int)math.floor(p.x / 16), (int)math.floor(p.y / 16)), out var l))
            {
                // Per run its nearest segment (one weight per road, not per segment): a few runs, a linear scratch (no allocation per vertex).
                bestN = 0;
                foreach (var (s, i) in l)
                {
                    var st = strips[s]; float half = st.Line.Lanes.Half;
                    double2 a = st.P[i], ab = st.P[i + 1] - a; double l2 = math.lengthsq(ab);
                    double t = l2 > 1e-12 ? math.saturate(math.dot(p - a, ab) / l2) : 0;
                    double2 c = a + ab * t; double d = math.distance(p, c);
                    double e = d - half;
                    if (e > AreaBlend) continue;
                    float roadY = math.lerp(st.Y[i], st.Y[i + 1], (float)t);
                    float bank = math.lerp(st.Smp[i].Bank, st.Smp[i + 1].Bank, (float)t);
                    double2 nrm = math.normalizesafe(st.N[i] + (st.N[i + 1] - st.N[i]) * t, st.N[i]);
                    float u = (float)math.dot(p - c, nrm);
                    float edge = RoadConstants.FlatHalf(half);
                    float dd = (float)math.min(d, half);
                    float y = roadY + RoadConstants.RoadLift + RoadConstants.BankHeight(bank, math.clamp(u, -half, half), edge) + RoadConstants.SurfaceLift(dd, half);
                    bool mouth = t <= 0 ? i == 0 ? st.TubeStart : st.Smp[i - 1].Tunnel : t >= 1 && (i + 2 == st.P.Length ? st.TubeEnd : st.Smp[i + 2].Tunnel);
                    // A path high over a road is not on it: where one ran over a tunnel's mouth, cut off at the open road's end, the corner on the centre line lay on the road and two triangles hung down into the lane, a ridge of
                    // 1.4 m for the car (Hardangerbrua's southern mouth, 60.47296, 6.83707; 31 December 2026).
                    // Elsewhere it is high over it only where the terrain of the two says so: a road whose measured height lies metres under the terrain is crossed on the road.
                    if (e <= 0)
                    {
                        if (e < onDepth && (!(math.abs(y - own) > StripOver) || path && !mouth && math.abs(Laid(c) + top - own) <= StripOver)) { onDepth = e; onY = y; }
                        continue;
                    }
                    int k = 0; while (k < bestN && bestS[k] != s) k++;
                    if (k == bestN)
                    {
                        if (bestN == bestS.Length) { System.Array.Resize(ref bestS, bestN * 2); System.Array.Resize(ref bestE, bestN * 2); System.Array.Resize(ref bestY, bestN * 2); System.Array.Resize(ref bestC, bestN * 2); System.Array.Resize(ref bestMouth, bestN * 2); }
                        bestS[k] = s; bestE[k] = e; bestY[k] = y; bestC[k] = c; bestMouth[k] = mouth; bestN++;
                    }
                    else if (e < bestE[k]) { bestE[k] = e; bestY[k] = y; bestC[k] = c; bestMouth[k] = mouth; }
                }
                if (onDepth < double.MaxValue) return onY;
                if (path && !double.IsNaN(own))
                {
                    double dw = 0, dsum = 0, dmax = 0;
                    for (int k = 0; k < bestN; k++)
                    {
                        if (bestMouth[k]) continue;   // the nearest it has is a tunnel's mouth: the path runs over the tube
                        double w = 1 - Smoothstep01((bestE[k] - StripClose) / (AreaBlend - StripClose)), was = Laid(bestC[k]); if (w <= 0 || double.IsNaN(was)) continue;
                        double off = bestY[k] - was - top; dsum += w * (off - math.clamp(off, -PathLeast, PathLeast)); dw += w; dmax = math.max(dmax, w);
                    }
                    if (dw > 0) shift = dsum / dw * dmax;
                    own += shift;
                }
                for (int k = 0; k < bestN; k++)
                {
                    double w = 1 - Smoothstep01(bestE[k] / AreaBlend);
                    if (rail != null && !float.IsNaN(bed) && !rail.AtCrossing(p)) break;   // a road beside a train's track, not across it
                    if (!double.IsNaN(own))
                    {
                        double up = own - bestY[k], within = math.saturate(1 - (math.abs(up) - StripReachBase - StripReachGrade * bestE[k]) / StripReachRamp);
                        double beside = rail != null || up <= 0 ? 0 : (1 - Smoothstep01((bestE[k] - StripClose) / (StripFar - StripClose))) * math.saturate((StripCliff - up) / 2);
                        w *= math.max(within, beside); if (beside > within) w = math.max(w, beside);
                    }
                    sum += w * bestY[k]; wsum += w; wmax = math.max(wmax, w);
                }
            }
            if (wmax >= 1) return (float)(sum / wsum);
            double g = !float.IsNaN(bed) ? bed - top : SmoothGround(p, ground) + shift;
            if (double.IsNaN(g)) { if (wsum > 0) return (float)(sum / wsum); g = 0; }   // no ground known here: the roads' heights alone
            double baseY = g + top;
            double rest = 1 - wmax;
            return (float)((sum + rest * baseY) / (wsum + rest));
        }

        /// <summary>The asphalt of the junctions written so far that reach into the box: their kerb lines, one after the other, closed by the cuts.</summary>
        static Paths64 JunctionOutlines(double2 lo, double2 hi, System.Func<double2, Point64> p64)
        {
            var q = new Paths64();
            foreach (var jp in LastJunctionSurfaces)
            {
                if (jp.Rim == 0) continue; jp.Box(out var jlo, out var jhi); if (jhi.x < lo.x || jlo.x > hi.x || jhi.y < lo.y || jlo.y > hi.y) continue;
                var ring = new Path64(); for (int c = 0; c < jp.Rim; c++) foreach (var p in jp.KerbP[c]) ring.Add(p64(p)); q.Add(ring);
            }
            return q;
        }

        /// <summary>
        /// How much a junction's surface lies over or under the height an area or a path has there by the roads alone (<see cref="AreaSurfaceY"/>): it turns from the one road's slope into the other's (<see cref="JunctionShape"/>), so
        /// in a side road's mouth it is not the side road's own (4.5 cm between a car park and its aisle, 2026-12-27). An area takes all of it on the kerb and inside, nothing <see cref="Reach"/> m away. One per build, made at first
        /// use: the junctions by 32 m cells, a kerb point's difference worked out when an area first asks for that junction.
        /// </summary>
        sealed class KerbMap
        {
            const double Reach = 5, Cell = 32;
            readonly List<Strip> strips; readonly SegCells grid; readonly System.Func<Utm33, float> ground;
            readonly Dictionary<long, List<int>> cells = new Dictionary<long, List<int>>(LongKeys.Comparer); readonly List<JunctionPatch> junctions = new List<JunctionPatch>(); readonly List<float[][]> over = new List<float[][]>();

            public KerbMap(List<Strip> strips, SegCells grid, System.Func<Utm33, float> ground)
            {
                this.strips = strips; this.grid = grid; this.ground = ground;
                foreach (var jp in LastJunctionSurfaces)
                {
                    if (jp.Rim == 0) continue; jp.Box(out var lo, out var hi); int id = junctions.Count; junctions.Add(jp); over.Add(null);
                    for (int x = (int)math.floor((lo.x - Reach) / Cell); x <= (int)math.floor((hi.x + Reach) / Cell); x++)
                        for (int z = (int)math.floor((lo.y - Reach) / Cell); z <= (int)math.floor((hi.y + Reach) / Cell); z++) { long key = GridKey(x, z); if (!cells.TryGetValue(key, out var l)) cells[key] = l = new List<int>(4); l.Add(id); }
                }
            }

            public float Shift(double2 p)
            {
                if (!cells.TryGetValue(GridKey((int)math.floor(p.x / Cell), (int)math.floor(p.y / Cell)), out var l)) return 0; double best = Reach; float shift = 0;
                foreach (int id in l)
                {
                    var jp = junctions[id]; jp.Box(out var lo, out var hi); if (math.any(p < lo - Reach) || math.any(p > hi + Reach)) continue; var d = over[id] ??= Over(jp);
                    // The kerb lines, one after the other, are the outline: inside or not, how far, and the differences by nearness.
                    bool inside = false; double near = double.MaxValue, sum = 0, all = 0; double2 was = jp.KerbP[jp.Rim - 1][^1];
                    for (int c = 0; c < jp.Rim; c++)
                        for (int k = 0; k < jp.KerbP[c].Length; k++)
                        {
                            var q = jp.KerbP[c][k]; if (q.y > p.y != was.y > p.y && p.x < (was.x - q.x) * (p.y - q.y) / (was.y - q.y) + q.x) inside = !inside;
                            if (k > 0) { double2 ab = q - was; double t = math.saturate(math.dot(p - was, ab) / math.max(1e-9, math.lengthsq(ab))), e = math.distancesq(p, was + ab * t), w = 1 / (e + 1e-4); near = math.min(near, e); sum += w * math.lerp(d[c][k - 1], d[c][k], t); all += w; }
                            was = q;
                        }
                    if (all <= 0) continue; double from = inside ? 0 : math.sqrt(near); if (from < best) { best = from; shift = (float)(sum / all * (1 - Smoothstep01(from / Reach))); }
                }
                return math.abs(shift) > 0.5f ? 0 : shift;   // (more: another level)
            }

            float[][] Over(JunctionPatch jp)
            {
                var d = new float[jp.Rim][];
                for (int c = 0; c < d.Length; c++) { d[c] = new float[jp.KerbP[c].Length]; for (int k = 0; k < d[c].Length; k++) d[c][k] = jp.RimY[c][k] - AreaSurfaceY(strips, grid, jp.KerbP[c][k], ground); }
                return d;
            }
        }
        static KerbMap kerbMap;

        static double Smoothstep01(double t) { t = math.saturate(t); return t * t * (3 - 2 * t); }

        /// <summary>A strip's box (its samples), cached per strip object.</summary>
        static (double2 lo, double2 hi) StripBox(Strip st)
        {
            if (stripBoxes.TryGetValue(st, out var b)) return b;
            double2 lo = new double2(double.MaxValue), hi = new double2(double.MinValue);
            foreach (var p in st.P) { lo = math.min(lo, p); hi = math.max(hi, p); }
            if (stripBoxes.Count > 20000) stripBoxes.Clear();
            return stripBoxes[st] = (lo, hi);
        }
        static readonly Dictionary<Strip, (double2, double2)> stripBoxes = new Dictionary<Strip, (double2, double2)>();

        static int[] bestS = new int[16]; static double[] bestE = new double[16]; static float[] bestY = new float[16]; static double2[] bestC = new double2[16]; static bool[] bestMouth = new bool[16]; static int bestN;

        /// <summary>The ground at the nodes of a global <see cref="AreaGroundReach"/> m lattice, and its 3 × 3 means (cleared per build: tiles' ground arrives).</summary>
        static readonly Dictionary<long, float> latticeGround = new Dictionary<long, float>(LongKeys.Comparer), latticeMean = new Dictionary<long, float>(LongKeys.Comparer);

        /// <summary>The smoothed natural ground: the 3 × 3 mean of the ground on a global lattice (the same in every tile), bilinear between its
        /// nodes; NaN where no ground is known.</summary>
        static double SmoothGround(double2 p, System.Func<Utm33, float> ground)
        {
            if (ground == null) return double.NaN;
            double L = AreaGroundReach;
            int i0 = (int)math.floor(p.x / L), j0 = (int)math.floor(p.y / L);
            double fx = p.x / L - i0, fy = p.y / L - j0;
            float G(int i, int j)
            {
                long k = GridKey(i, j);
                if (!latticeGround.TryGetValue(k, out var h)) latticeGround[k] = h = ground(new Utm33(i * L, j * L));
                return h;
            }
            float M(int i, int j)
            {
                long k = GridKey(i, j);
                if (latticeMean.TryGetValue(k, out var m)) return m;
                double s = 0; int n = 0;
                for (int dx = -1; dx <= 1; dx++) for (int dz = -1; dz <= 1; dz++) { float h = G(i + dx, j + dz); if (!float.IsNaN(h)) { s += h; n++; } }
                m = n > 0 ? (float)(s / n) : float.NaN;
                latticeMean[k] = m;
                return m;
            }
            // Bilinear over the corners whose ground is known (a corner in a coarse tile not read yet is NaN: left out, not read as 0 m).
            double sum = 0, wsum = 0;
            void Add(float h, double w) { if (!float.IsNaN(h) && w > 0) { sum += w * h; wsum += w; } }
            Add(M(i0, j0), (1 - fx) * (1 - fy)); Add(M(i0 + 1, j0), fx * (1 - fy)); Add(M(i0, j0 + 1), (1 - fx) * fy); Add(M(i0 + 1, j0 + 1), fx * fy);
            return wsum > 1e-9 ? sum / wsum : double.NaN;
        }
    }
}
