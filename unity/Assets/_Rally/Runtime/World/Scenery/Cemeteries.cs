using System;
using System.Collections.Generic;
using Rally.Core;
using Rally.Geo;
using Unity.Mathematics;

namespace Rally.World
{
    /// <summary>
    /// Norwegian cemeteries (<c>landuse=cemetery</c>, <c>amenity=grave_yard</c>; owner 2026-12-17: "The graveyard next to 59.93383
    /// 10.70085 has no trees and looks strange", Vestre gravlund; tasks/plan_20261217_cemeteries.md). The land cover keeps them mown
    /// grass (LandcoverSplat: no wild scatter there); this class lays out what stands on it, from the outline alone so every tile,
    /// cell and client agrees:
    /// <list type="bullet">
    /// <item>The frame (<see cref="FrameOf"/>): rows run along the outline's longest edge (<see cref="Frame.U"/>), as grave fields are
    /// laid along the boundary wall or the street. Fields of <see cref="FieldU"/> × <see cref="FieldV"/> m between walks
    /// <see cref="WalkM"/> m wide.</item>
    /// <item>Trees (<see cref="Trees"/>; drawn by the tree system, VegetationRenderer's extra trees): avenues along every second cross
    /// walk and every third long walk, one species an avenue (lime/maple as the broadleaf, birch, now and then spruce); a row inside
    /// the boundary; now and then a large tree in a field. Mostly deciduous, so they follow the season.</item>
    /// <item>Headstones (<see cref="Stones"/>; drawn instanced near the camera by SceneryLayer, Rally/Headstones): rows in each field
    /// facing along <see cref="Frame.V"/>, <see cref="Occupied"/> of the plots taken, never on a walk, within
    /// <see cref="StoneInsetM"/> of the outline, near a tree trunk, or where the caller's check says no (roads, paths, buildings).</item>
    /// </list>
    /// Mapped walks (OSM footways inside the cemetery, bundle layer roadx since bake 2026-12-17) are drawn by the road strips; the
    /// headstones and trees keep off them through the caller's check.
    /// </summary>
    public static class Cemeteries
    {
        /// <summary>A grave field (m along the rows, across them) and the walk between fields.</summary>
        public const float FieldU = 30f, FieldV = 22f, WalkM = 5f;
        public const float BlockU = FieldU + WalkM, BlockV = FieldV + WalkM;
        /// <summary>Plot width along a row and the row spacing (m): single and family graves, a narrow strip between rows.</summary>
        public const float StoneStep = 1.8f, RowStep = 3.2f;
        /// <summary>Share of the plots with a stone.</summary>
        public const float Occupied = 0.85f;
        /// <summary>Stones keep this far inside the outline (the boundary hedge or wall and its walk), trees of the boundary row stand this far in.</summary>
        public const float StoneInsetM = 4f, EdgeTreeInsetM = 2.5f;
        /// <summary>Tree spacing along an avenue and along the boundary (m); trees stand this far from a walk's centre line.</summary>
        public const float AvenueStep = 9f, EdgeStep = 11f, AvenueSide = 1.9f;
        /// <summary>Clearances (m): a stone from a tree trunk; the callers' checks use the rest.</summary>
        public const float StoneTreeClearM = 1.6f;
        public const float StoneRoadClearM = 1f, StonePathClearM = 0.6f, StoneHouseClearM = 1.5f;
        public const float TreeRoadClearM = 2.5f, TreePathClearM = 1.5f, TreeHouseClearM = 3f;
        /// <summary>
        /// Phone budget (tasks/plan_20261216_phone_memory.md): stones are kept only for the scenery cells within SceneryLayer.Radius
        /// (300 m), at most <see cref="MaxStonesPerCell"/> a 128 m cell, and at most <see cref="MaxDrawn"/> drawn a frame, nearest
        /// cells first (one 64-byte matrix a stone: a full cell is 96 KB).
        /// </summary>
        public const int MaxStonesPerCell = 1500, MaxDrawn = 8000;
        /// <summary>Stones drawn a frame (nearest cells first): <see cref="MaxDrawn"/>; 3 000 on the phone budget or once QUALITY turns
        /// dense vegetation off, 1 500 with both (every rendered feature is throttled, owner 2026-12-17; 2026-12-23).</summary>
        public static int DrawBudget(bool phone, int qualityStep)
        {
            bool dense = QualityLadder.IsOn(QualityFeature.Vegetation, qualityStep);
            return phone && !dense ? 1500 : phone || !dense ? 3000 : MaxDrawn;
        }
        /// <summary>A field carries a large single tree with this chance.</summary>
        public const float FieldTreeChance = 0.3f;

        public static bool IsCemetery(Area a) => a != null && a.Kind == "cemetery" && a.Rings != null && a.Rings.Count > 0 && a.Rings[0] != null && a.Rings[0].Count >= 3;

        /// <summary>The layout frame: origin at the outline's first point, <see cref="U"/> along its longest edge, <see cref="V"/> left of it.</summary>
        public struct Frame
        {
            public double2 O;
            public double2 U, V;
            public double2 ToFrame(double2 p) { var d = p - O; return new double2(math.dot(d, U), math.dot(d, V)); }
            public double2 FromFrame(double u, double v) => O + U * u + V * v;
            /// <summary>The yaw (radians, Unity's Y rotation) that turns a mesh's +x onto <see cref="U"/>.</summary>
            public float Yaw => (float)math.atan2(-U.y, U.x);
        }

        /// <summary>One cemetery prepared for the layout: its outline (EPSG:25833), box and frame.</summary>
        public sealed class Plot
        {
            public long Id;
            public readonly List<double2> Ring = new List<double2>();
            public double2 Min, Max;
            public Frame Frame;
        }

        public static Plot Prepare(Area a)
        {
            var p = new Plot { Id = a.Id };
            var r = a.Rings[0];
            p.Min = new double2(double.MaxValue); p.Max = new double2(double.MinValue);
            foreach (var q in r)
            {
                var d = new double2(q.E, q.N);
                if (p.Ring.Count > 0 && math.distancesq(p.Ring[p.Ring.Count - 1], d) < 1e-6) continue;
                p.Ring.Add(d); p.Min = math.min(p.Min, d); p.Max = math.max(p.Max, d);
            }
            if (p.Ring.Count > 1 && math.distancesq(p.Ring[0], p.Ring[p.Ring.Count - 1]) < 1e-6) p.Ring.RemoveAt(p.Ring.Count - 1);
            p.Frame = FrameOf(p.Ring);
            return p;
        }

        public static Frame FrameOf(List<double2> ring)
        {
            double best = -1; double2 u = new double2(1, 0);
            for (int i = 0; i < ring.Count; i++)
            {
                var d = ring[(i + 1) % ring.Count] - ring[i];
                double l = math.lengthsq(d);
                if (l > best) { best = l; u = d; }
            }
            u = math.normalizesafe(u, new double2(1, 0));
            // The same frame whichever way the outline runs: U points east (or north when the edge runs north-south).
            if (u.x < -1e-9 || (math.abs(u.x) <= 1e-9 && u.y < 0)) u = -u;
            return new Frame { O = ring.Count > 0 ? ring[0] : default, U = u, V = new double2(-u.y, u.x) };
        }

        /// <summary>Even–odd test against the outline.</summary>
        public static bool Inside(Plot p, double2 q)
        {
            if (q.x < p.Min.x || q.x > p.Max.x || q.y < p.Min.y || q.y > p.Max.y) return false;
            bool inside = false;
            var r = p.Ring;
            for (int i = 0, j = r.Count - 1; i < r.Count; j = i++)
                if ((r[i].y > q.y) != (r[j].y > q.y) && q.x < (r[j].x - r[i].x) * (q.y - r[i].y) / (r[j].y - r[i].y) + r[i].x) inside = !inside;
            return inside;
        }

        /// <summary>Metres from the outline (either side).</summary>
        public static double EdgeDistance(Plot p, double2 q)
        {
            double best = double.MaxValue;
            var r = p.Ring;
            for (int i = 0, j = r.Count - 1; i < r.Count; j = i++)
            {
                var ab = r[i] - r[j];
                double t = math.saturate(math.dot(q - r[j], ab) / math.max(1e-9, math.lengthsq(ab)));
                best = math.min(best, math.lengthsq(q - (r[j] + ab * t)));
            }
            return math.sqrt(best);
        }

        /// <summary>Inside the outline and at least <paramref name="inset"/> m from it.</summary>
        public static bool InsideBy(Plot p, double2 q, double inset) => Inside(p, q) && EdgeDistance(p, q) >= inset;

        static float Hash(long id, int a, int b, int salt) => (math.hash(new int4((int)id ^ (int)(id >> 32), a, b, salt)) & 0xFFFFFF) / 16777216f;

        /// <summary>A tree of the layout (EPSG:25833), its size (1 = the scatter's mean) and tree-system prototype.</summary>
        public struct Tree { public double2 Pos; public float Scale; public int Species; }

        /// <summary>Prototype of an avenue or boundary row (one species along it): broadleaf (lime, maple) 65 %, else birch (2026-12-23: a row of
        /// spruces made a third of a cemetery's trees).</summary>
        static int RowSpecies(float h) => h < 0.65f ? VegetationSetSO.Broadleaf : VegetationSetSO.Birch;

        /// <summary>Prototype of a single tree in a field: broadleaf 60 %, birch 32 %, spruce 8 %.</summary>
        static int SpeciesOf(float h) => h < 0.6f ? VegetationSetSO.Broadleaf : h < 0.92f ? VegetationSetSO.Birch : VegetationSetSO.Spruce;

        /// <summary>
        /// The cemetery's trees within <paramref name="lo"/>..<paramref name="hi"/> (EPSG:25833; pass the plot's box for all), every
        /// one inside the outline; <paramref name="blocked"/> (may be null: all candidates) says where a trunk may not stand.
        /// </summary>
        public static void Trees(Plot p, double2 lo, double2 hi, Func<double2, bool> blocked, List<Tree> output)
        {
            lo = math.max(lo, p.Min); hi = math.min(hi, p.Max);
            if (lo.x > hi.x || lo.y > hi.y) return;
            FrameRange(p, lo, hi, out double u0, out double u1, out double v0, out double v1);
            var f = p.Frame;
            void Add(double2 q, float scale, int species)
            {
                if (q.x < lo.x || q.x >= hi.x || q.y < lo.y || q.y >= hi.y) return;
                if (!InsideBy(p, q, 1.0) || (blocked != null && blocked(q))) return;
                output.Add(new Tree { Pos = q, Scale = scale, Species = species });
            }
            // Avenues along every second cross walk (constant u) and every third long walk (constant v), trees either side.
            for (int k = (int)math.floor(u0 / BlockU) - 1; k <= (int)math.ceil(u1 / BlockU); k++)
            {
                if ((k & 1) != 0) continue;
                double uw = k * BlockU + FieldU + WalkM * 0.5;
                int sp = RowSpecies(Hash(p.Id, k, 0, 11));
                for (int m = (int)math.floor(v0 / AvenueStep); m <= (int)math.ceil(v1 / AvenueStep); m++)
                    for (int side = -1; side <= 1; side += 2)
                        Add(f.FromFrame(uw + side * AvenueSide, m * AvenueStep + AvenueStep * 0.5), 1.05f + 0.2f * Hash(p.Id, k, m * 2 + side, 12), sp);
            }
            for (int k = (int)math.floor(v0 / BlockV) - 1; k <= (int)math.ceil(v1 / BlockV); k++)
            {
                if (((k % 3) + 3) % 3 != 1) continue;
                double vw = k * BlockV + FieldV + WalkM * 0.5;
                int sp = RowSpecies(Hash(p.Id, k, 1, 13));
                for (int m = (int)math.floor(u0 / AvenueStep); m <= (int)math.ceil(u1 / AvenueStep); m++)
                {
                    double u = m * AvenueStep + AvenueStep * 0.5;
                    double uIn = u - math.floor(u / BlockU) * BlockU;
                    if (uIn > FieldU - 1 && (((int)math.floor(u / BlockU)) & 1) == 0) continue;   // the cross avenue has trees there
                    for (int side = -1; side <= 1; side += 2)
                        Add(f.FromFrame(u, vw + side * AvenueSide), 1.05f + 0.2f * Hash(p.Id, k, m * 2 + side, 14), sp);
                }
            }
            // A row inside the boundary: along each edge, every EdgeStep m, EdgeTreeInsetM in.
            var r = p.Ring;
            double area2 = 0;
            for (int i = 0, j = r.Count - 1; i < r.Count; j = i++) area2 += (r[j].x - r[i].x) * (r[j].y + r[i].y);
            double inward = area2 > 0 ? 1 : -1;   // counter-clockwise (area2 > 0 by this sum): the inside is left of each edge
            int edgeSp = RowSpecies(Hash(p.Id, 0, 0, 15));
            for (int i = 0; i < r.Count; i++)
            {
                var a = r[i]; var b = r[(i + 1) % r.Count];
                double len = math.distance(a, b);
                if (len < 1e-3) continue;
                var emn = math.min(a, b) - EdgeTreeInsetM; var emx = math.max(a, b) + EdgeTreeInsetM;
                if (emx.x < lo.x || emn.x > hi.x || emx.y < lo.y || emn.y > hi.y) continue;   // the edge's row lies outside the box
                var t = (b - a) / len; var n = new double2(-t.y, t.x) * inward;
                // Global spacing along each edge: positions from the edge's start, so one edge's trees do not depend on another's.
                for (double s = EdgeStep * 0.5; s < len; s += EdgeStep)
                {
                    var q = a + t * s + n * EdgeTreeInsetM;
                    if (EdgeDistance(p, q) < EdgeTreeInsetM - 0.3) continue;   // a corner: the next edge is nearer
                    Add(q, 0.95f + 0.25f * Hash(p.Id, i, (int)s, 16), edgeSp);
                }
            }
            // Now and then a large single tree in a field.
            for (int bu = (int)math.floor(u0 / BlockU); bu <= (int)math.floor(u1 / BlockU); bu++)
                for (int bv = (int)math.floor(v0 / BlockV); bv <= (int)math.floor(v1 / BlockV); bv++)
                {
                    if (Hash(p.Id, bu, bv, 17) >= FieldTreeChance) continue;
                    double u = bu * BlockU + 4 + (FieldU - 8) * Hash(p.Id, bu, bv, 18), v = bv * BlockV + 4 + (FieldV - 8) * Hash(p.Id, bu, bv, 19);
                    Add(f.FromFrame(u, v), 1.15f + 0.3f * Hash(p.Id, bu, bv, 20), SpeciesOf(Hash(p.Id, bu, bv, 21)));
                }
        }

        /// <summary>The frame coordinates covering a box (the box's corners in the frame).</summary>
        static void FrameRange(Plot p, double2 lo, double2 hi, out double u0, out double u1, out double v0, out double v1)
        {
            u0 = v0 = double.MaxValue; u1 = v1 = double.MinValue;
            for (int c = 0; c < 4; c++)
            {
                var q = p.Frame.ToFrame(new double2((c & 1) == 0 ? lo.x : hi.x, (c & 2) == 0 ? lo.y : hi.y));
                u0 = math.min(u0, q.x); u1 = math.max(u1, q.x); v0 = math.min(v0, q.y); v1 = math.max(v1, q.y);
            }
        }

        /// <summary>A headstone: position (EPSG:25833), yaw (radians, the mesh's +x along the row), size (m) and a seed for its colour.</summary>
        public struct Stone { public double2 Pos; public float Yaw, Width, Height, Thick; public uint Seed; }

        /// <summary>
        /// The stones in <paramref name="lo"/>..<paramref name="hi"/> (EPSG:25833, half open): rows in the fields, never on a walk,
        /// inside the outline by <see cref="StoneInsetM"/>, clear of the layout's trees by <see cref="StoneTreeClearM"/>, and where
        /// <paramref name="blocked"/> (may be null) allows. At most <paramref name="max"/> are added; returns the number added.
        /// </summary>
        public static int Stones(Plot p, double2 lo, double2 hi, Func<double2, bool> blocked, List<Stone> output, int max, List<Tree> treeScratch)
        {
            double2 clo = math.max(lo, p.Min), chi = math.min(hi, p.Max);
            if (clo.x > chi.x || clo.y > chi.y || max <= 0) return 0;
            treeScratch.Clear();
            Trees(p, clo - StoneTreeClearM - 1, chi + StoneTreeClearM + 1, null, treeScratch);
            FrameRange(p, clo, chi, out double u0, out double u1, out double v0, out double v1);
            var f = p.Frame;
            float yaw = f.Yaw;
            int added = 0;
            for (int bv = (int)math.floor(v0 / BlockV); bv <= (int)math.floor(v1 / BlockV); bv++)
                for (int row = 0; row * RowStep + RowStep * 0.5 < FieldV; row++)
                {
                    double v = bv * BlockV + RowStep * 0.5 + row * RowStep;
                    if (v < v0 - 1 || v > v1 + 1) continue;
                    for (int bu = (int)math.floor(u0 / BlockU); bu <= (int)math.floor(u1 / BlockU); bu++)
                        for (int c = 0; c * StoneStep + StoneStep * 0.5 < FieldU; c++)
                        {
                            double u = bu * BlockU + StoneStep * 0.5 + c * StoneStep;
                            if (u < u0 - 1 || u > u1 + 1) continue;
                            var q = f.FromFrame(u, v);
                            if (q.x < lo.x || q.x >= hi.x || q.y < lo.y || q.y >= hi.y) continue;
                            int ci = bu * 64 + c, ri = bv * 64 + row;
                            if (Hash(p.Id, ci, ri, 1) >= Occupied) continue;
                            if (!InsideBy(p, q, StoneInsetM)) continue;
                            bool nearTree = false;
                            foreach (var t in treeScratch) if (math.distancesq(t.Pos, q) < StoneTreeClearM * StoneTreeClearM) { nearTree = true; break; }
                            if (nearTree || (blocked != null && blocked(q))) continue;
                            float h1 = Hash(p.Id, ci, ri, 2), h2 = Hash(p.Id, ci, ri, 3), h3 = Hash(p.Id, ci, ri, 4);
                            bool family = h1 < 0.25f;
                            output.Add(new Stone
                            {
                                Pos = q, Yaw = yaw + (h3 - 0.5f) * 0.06f,
                                Width = family ? 0.9f + 0.35f * h2 : 0.45f + 0.35f * h2,
                                Height = family ? 0.7f + 0.35f * h3 : 0.5f + 0.5f * h3,
                                Thick = 0.12f + 0.08f * h2,
                                Seed = math.hash(new int4((int)p.Id, ci, ri, 5)),
                            });
                            if (++added >= max) return added;
                        }
                }
            return added;
        }

        /// <summary>A piece of a mapped walk or path (EPSG:25833) and its drawn half width.</summary>
        public struct PathSeg { public double2 A, B; public float Half; }

        /// <summary>
        /// The pieces of <paramref name="paths"/> (RoadGraphData.Paths: cycleways, mapped footways) reaching into lo..hi, with the
        /// strip width the road strips draw (RibbonMesh.LineAreasOf: a tagged width up to 6 m, else 3 m cycleway, 2.5 m footway).
        /// </summary>
        public static void PathSegs(List<RoadWay> paths, double2 lo, double2 hi, List<PathSeg> output)
        {
            if (paths == null) return;
            foreach (var w in paths)
            {
                if (w?.Nodes == null || w.Nodes.Count < 2) continue;
                float width = float.TryParse(w.Tag("width"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var t) && t > 0 && t <= 6f
                    ? t : w.Kind == "cycleway" ? 3f : 2.5f;
                for (int i = 0; i + 1 < w.Nodes.Count; i++)
                {
                    var a = new double2(w.Nodes[i].E, w.Nodes[i].N); var b = new double2(w.Nodes[i + 1].E, w.Nodes[i + 1].N);
                    var mn = math.min(a, b) - width; var mx = math.max(a, b) + width;
                    if (mx.x < lo.x || mn.x > hi.x || mx.y < lo.y || mn.y > hi.y) continue;
                    output.Add(new PathSeg { A = a, B = b, Half = width * 0.5f });
                }
            }
        }

        /// <summary>Metres beyond the nearest path strip's edge (negative: on it; +∞ none).</summary>
        public static double PathEdge(List<PathSeg> paths, double2 q)
        {
            double best = double.PositiveInfinity;
            if (paths == null) return best;
            foreach (var s in paths)
            {
                var ab = s.B - s.A;
                double t = math.saturate(math.dot(q - s.A, ab) / math.max(1e-9, math.lengthsq(ab)));
                best = math.min(best, math.distance(q, s.A + ab * t) - s.Half);
            }
            return best;
        }

        /// <summary>Metres from a house's outline box (negative: inside; +∞ none).</summary>
        public static double HouseEdge(List<FootprintBox> boxes, double2 q)
        {
            double best = double.PositiveInfinity;
            if (boxes == null) return best;
            foreach (var b in boxes)
            {
                var rel = q - b.Centre;
                var ax = new double2(math.sin(b.Yaw), math.cos(b.Yaw));
                double dl = math.abs(math.dot(rel, ax)) - b.HalfLength, dw = math.abs(math.dot(rel, new double2(ax.y, -ax.x))) - b.HalfWidth;
                double d = dl > 0 || dw > 0 ? math.length(math.max(new double2(dl, dw), 0)) : math.max(dl, dw);
                best = math.min(best, d);
            }
            return best;
        }

        /// <summary>
        /// Metres beyond the nearest drawn road's shoulder edge (negative: on it; +∞ none within <paramref name="limit"/>): roads on
        /// the ground, carriageway plus shoulder (RoadConstants.FlatHalf), as the scenery's RoadEdge and the surveys read them.
        /// </summary>
        public static double RoadEdge(IRoadQuery roads, double2 q, double limit)
        {
            if (roads == null || !roads.Nearest(new Utm33(q.x, q.y), limit, RoadLayer.Ground, out var h)) return double.PositiveInfinity;
            return h.Distance - RoadConstants.FlatHalf(h.Half);
        }

        /// <summary>The cemeteries among a tile's areas whose box reaches into lo..hi.</summary>
        public static void Near(List<Area> areas, double2 lo, double2 hi, List<Plot> output)
        {
            if (areas == null) return;
            foreach (var a in areas)
            {
                if (!IsCemetery(a)) continue;
                double2 mn = new double2(double.MaxValue), mx = new double2(double.MinValue);
                foreach (var q in a.Rings[0]) { mn = math.min(mn, new double2(q.E, q.N)); mx = math.max(mx, new double2(q.E, q.N)); }
                if (mx.x < lo.x || mn.x > hi.x || mx.y < lo.y || mn.y > hi.y) continue;
                output.Add(Prepare(a));
            }
        }
    }
}
