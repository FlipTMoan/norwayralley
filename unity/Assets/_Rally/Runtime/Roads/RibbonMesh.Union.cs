using System.Collections.Generic;
using Clipper2Lib;
using Rally.Core;
using Unity.Mathematics;

namespace Rally.Roads
{
    /// <summary>
    /// Junction clusters as one merged surface (tasks/plan_20261128_junction_union.md; the road plan §6): where the drawn carriageways of
    /// several runs overlap or lie side by side near junction nodes (split carriageways, ramps, a cluster of nodes, service ways off a loop),
    /// the pieces, mouths, under-drawn arms and gap paving there are replaced by one outline: the union of the runs' carriageways and the
    /// nodes' junction polygons (their norm kerb fillets), closed by <see cref="UnionClose"/> (gaps under <see cref="GapPave"/> paved, island
    /// noses rounded), triangulated with its holes (<see cref="PolyTriangulator"/>). Every run leaves it at a cut whose cross-section is the
    /// ribbon's own (<see cref="RowsAt"/>), so the seams are exact; inside, the heights are the fitted roads' (one surface, the car's ground).
    /// Markings go on as overlays: the through runs' carriageways with the ribbon's UVs (the edge line dashed where the outline goes on past
    /// it) and the give-way / stop lines of the side arms. Depth layers and gap paving stay for what is not merged (over/under, bridges).
    /// </summary>
    public static partial class RibbonMesh
    {

        /// <summary>Merge junction clusters into one surface (off: the templates as before, for A/B measurements).</summary>
        public static bool UnionJunctions = true;
        /// <summary>The outline's closing radius: gaps under twice this are paved (as <see cref="GapPave"/>), island noses rounded with it.</summary>
        public const float UnionClose = GapPave * 0.5f;
        /// <summary>The outline's closing radius: gaps, slivers and notches between the merged pieces narrower than twice this are paved (as
        /// <see cref="GapPave"/>), and no concave corner is tighter than it, so a shoulder ring (at most 1.5 m) never folds there.</summary>
        const float UnionCrack = 0.5f;
        /// <summary>Island noses are rounded with this radius (each hole opened by it; a hole narrower than twice this is paved): at least a
        /// shoulder's width, so the shoulder ring into the hole does not fold at a nose.</summary>
        const float UnionNose = 0.5f;
        /// <summary>A conflict (two drawn carriageways on each other or side by side) belongs to the nearest junction node within this.</summary>
        const double UnionAssoc = 40;
        /// <summary>... and at most this far (m) above or below it: slip roads side by side at 4.2 m were hung on the trunk road's junction beside them at 8.9 m, one surface over both (58.14764, 7.98747; 2026-12-28).</summary>
        const float UnionLevel = 2;
        /// <summary>A cut that is not on the outline is moved this far out (m), at most this many times (59.95218, 10.76111: two crossings 9 m apart lay over the road between them, its lane markings gone).</summary>
        const float FurtherStep = 5; const int FurtherTries = 2;
        /// <summary>A run is cut at most this far past its conflicts and member nodes (else the cluster stays as it was).</summary>
        const float UnionGrow = 45;
        /// <summary>A cut's cross-section and the 3 m of ribbon beyond it keep this clear of every other carriageway of the cluster.</summary>
        const double UnionClear = UnionClose + 0.3;
        /// <summary>Kerb edges and interior edges are split to at most these lengths (the heights follow the fitted roads between them).</summary>
        const double UnionKerbStep = 3.5, UnionInnerStep = 8, UnionBareStep = 2.5;
        /// <summary>Holes smaller than this (m²) are paved; parts smaller than <see cref="UnionMinPart"/> dropped.</summary>
        const double UnionMinHole = 2, UnionMinPart = 1;
        /// <summary>The width of the band inside the kerb in which the kerb line is drawn exactly (UV0.x 0 → 1, as the junction polygons' inner ring).</summary>
        const double UnionBand = 1;
        /// <summary>UV3.y of a merged surface's vertices and of its overlays (Rally/Road ignores it there: junction polygons take no cover value,
        /// overlays have no shoulder), so the survey and the tests can tell them from the ribbons.</summary>
        public const float UnionTag = 7, OverlayTag = 8;
        /// <summary>Carve lines across a merged surface's inside are this far apart: the carve takes the nearest line's profile, so every point
        /// inside is within 2 m of one of them, nearer than any road centre line whose profile falls back to the ground past its band.</summary>
        const double CarveSpacing = 4;
        /// <summary>A merged cluster keeps this far inside its tile's own area (<see cref="Grow"/>).</summary>
        const double InsideMargin = 6;
        /// <summary>Clipper's integer unit: millimetres.</summary>
        const double UScale = 1000;

        /// <summary>One run's part of a cluster: S from <see cref="A"/> to <see cref="B"/>, cut there unless it is the run's end.</summary>
        sealed class UStretch
        {
            public int Strip; public float A, B; public bool CutA, CutB; public Station RowsA, RowsB; public bool Through, Side;
            /// <summary>The joint cut (<see cref="UCluster.Joints"/>) an end is part of, −1 for its own cut.</summary>
            public int JointA = -1, JointB = -1;
            /// <summary>The cluster's run count when an end was last found clear on its own (it stays so while no run joins).</summary>
            public int SettledA = -1, SettledB = -1;
            /// <summary>The end is the run's own end at a joint with a run outside the cluster (its mitred rows are the cut; nothing to undraw past it).</summary>
            public bool EndCutA, EndCutB;
        }

        /// <summary>A merged junction cluster: its nodes, its runs' stretches, why it could not be merged (<see cref="Fail"/>), and its
        /// surface and overlays (the tile that owns <see cref="At"/>, the lowest node, writes them).</summary>
        sealed class UCluster
        {
            public readonly List<NodePlan> Nodes = new List<NodePlan>();
            public readonly List<UStretch> Stretches = new List<UStretch>();
            public string Fail; public double2 At; public long Key; public float Layer;
            public JPoly Base; public readonly List<JPoly> Overlays = new List<JPoly>(4);
            /// <summary>Per overlay its layer over the surface: through runs one over another by rank (two of them may lie on each other: a
            /// split carriageway, a slip road), the give-way quads over all of them.</summary>
            public readonly List<float> OverlayLayer = new List<float>(4);
            public List<int> Gaps;
            public readonly List<UJoint> Joints = new List<UJoint>();
            /// <summary>Short accesses at member nodes that keep their ribbon: their cut (the node's own) is a cut of the outline.</summary>
            public readonly List<(int strip, Station rows)> KeptCuts = new List<(int, Station)>();
            /// <summary>The marked through runs by rank (0 lowest), for the edge lines between two of them.</summary>
            public readonly Dictionary<int, int> MarkedRank = new Dictionary<int, int>();
            public readonly List<(double2[] ring, bool hole)> RingsOut = new List<(double2[], bool)>();
            public readonly List<(double2 l, double2 r, float yl, float yr)> CutsOut = new List<(double2, double2, float, float)>();
            public readonly List<(int strip, float a, float b)> Conflicts = new List<(int, float, float)>();
            /// <summary>When a cut was not on the outline (a corner fillet or a paved gap lies over it): the runs cut there and how far they must reach at the next try.</summary>
            public List<(int strip, float a, float b)> Further;
        }

        /// <summary>Diagnostics: the clusters of the last build, as (anchor, nodes, runs, failure or null).</summary>
        public static readonly List<(double2 at, int nodes, int runs, string fail)> LastUnions = new List<(double2, int, int, string)>();
        /// <summary>Diagnostics (tests, surveys): the merged outlines of the last build's clusters (EPSG:25833; outer rings counter-clockwise,
        /// holes clockwise) and every cut (its two outline corners with the ribbon's heights there).</summary>
        public static readonly List<(double2[] ring, bool hole)> LastUnionRings = new List<(double2[], bool)>();
        public static readonly List<(double2 l, double2 r, float yl, float yr)> LastUnionCuts = new List<(double2, double2, float, float)>();
        /// <summary>Diagnostics: why each node of the last build was seeded (node key → reason).</summary>
        public static readonly Dictionary<long, string> LastUnionWhy = new Dictionary<long, string>(LongKeys.Comparer);

        /// <summary>
        /// The clusters of a build (after the junction plans, the mouths, the layers and the paved gaps): conflicts found and grouped, each
        /// cluster's stretches grown to clear cuts, its outline merged, triangulated and written (by the owner), and the runs, polygons and gaps
        /// it replaces taken out. A cluster that cannot be merged cleanly is left as the templates drew it.
        /// </summary>
        static IEnumerator<bool> UnionIt(List<Strip> strips, int[] stripOf, List<NodePlan> plans, List<GapQuad> gaps, System.Func<double2, int> zone, Box<List<UCluster>> result)
        {
            var clusters = new List<UCluster>();
            result.Value = clusters;
            LastUnions.Clear(); LastUnionWhy.Clear(); LastUnionRings.Clear(); LastUnionCuts.Clear();
            if (plans.Count == 0) yield break;
            // This build's tables (another build may run between two steps: they are put back after every yield).
            var myArms = new Dictionary<int, List<int>>(); var myEnds = new Dictionary<long, List<(int, bool)>>(LongKeys.Comparer);
            void Resume() { armNodes = myArms; runEnds = myEnds; mergeStrips = stripOf; }
            Resume();
            IndexArms(plans, stripOf);
            runEnds.Clear();
            for (int i = 0; i < strips.Count; i++) { var sm = strips[i].Smp; Add(runEnds, sm[0].P, (i, true)); Add(runEnds, sm[sm.Count - 1].P, (i, false)); }
            var found = new Box<(List<List<NodePlan>> groups, List<List<(int, float, float)>> segs)>();
            var fit = FindClusters(strips, stripOf, plans, found);
            while (fit.MoveNext()) { yield return true; Resume(); }
            var groups = found.Value.groups; var conflicts = found.Value.segs;
            var nodeByKey = new Dictionary<long, NodePlan>(LongKeys.Comparer);
            foreach (var n in plans) nodeByKey[n.J.Key] = n;
            if (Over()) { yield return true; Resume(); }
            // Grow every group; groups that come to share a node or a stretch of a run are one cluster (grown again).
            var grown = new List<UCluster>(groups.Count);
            for (int gi = 0; gi < groups.Count; gi++)
            {
                if (Over()) { yield return true; Resume(); }
                // Only the tile that holds a cluster merges it (Grow): a group with no node in this tile is another tile's.
                bool mine = !planOwn.HasValue;
                foreach (var n in groups[gi]) mine |= Owns(planOwn, n.J.P);
                if (!mine) continue; grown.Add(Grow(strips, stripOf, nodeByKey, groups[gi], conflicts[gi]));
            }
            for (int round = 0; round < 4; round++)
            {
                var parent = new int[grown.Count];
                for (int i = 0; i < parent.Length; i++) parent[i] = i;
                int Root(int k) { while (parent[k] != k) k = parent[k] = parent[parent[k]]; return k; }
                bool any = false;
                var byNode = new Dictionary<long, int>(LongKeys.Comparer); var byStrip = new Dictionary<int, List<int>>();
                for (int ci = 0; ci < grown.Count; ci++)
                {
                    foreach (var n in grown[ci].Nodes)
                    {
                        if (byNode.TryGetValue(n.J.Key, out int other)) { int a = Root(other), b = Root(ci); if (a != b) { parent[math.max(a, b)] = math.min(a, b); any = true; } }
                        else byNode[n.J.Key] = ci;
                    }
                    foreach (var u in grown[ci].Stretches)
                    {
                        if (!byStrip.TryGetValue(u.Strip, out var l)) byStrip[u.Strip] = l = new List<int>(2);
                        foreach (var oc in l)
                            foreach (var w in grown[oc].Stretches)
                                if (w.Strip == u.Strip && w.A < u.B + 0.5f && u.A < w.B + 0.5f) { int a = Root(oc), b = Root(ci); if (a != b) { parent[math.max(a, b)] = math.min(a, b); any = true; } }
                        l.Add(ci);
                    }
                }
                if (!any) break;
                var merged = new SortedDictionary<int, (List<NodePlan> nodes, List<(int, float, float)> segs)>();
                for (int ci = 0; ci < grown.Count; ci++)
                {
                    int r = Root(ci);
                    if (!merged.TryGetValue(r, out var m)) merged[r] = m = (new List<NodePlan>(), new List<(int, float, float)>());
                    foreach (var n in grown[ci].Nodes) if (!m.nodes.Contains(n)) m.nodes.Add(n);
                    m.segs.AddRange(grown[ci].Conflicts);
                }
                var next = new List<UCluster>(merged.Count);
                foreach (var kv in merged)
                {
                    if (Over()) { yield return true; Resume(); }
                    next.Add(Grow(strips, stripOf, nodeByKey, kv.Value.nodes, kv.Value.segs));
                }
                grown = next;
            }
            foreach (var first in grown)
            {
                var c = first; if (Over()) { yield return true; Resume(); }
                // Only the tile that holds it merges it (the cluster lies wholly inside that tile: Grow).
                if (c.Fail == null && !Owns(planOwn, c.At)) continue;
                if (c.Fail == null)
                {
                    var oit = Outline(strips, stripOf, c, gaps, zone);
                    while (oit.MoveNext()) { yield return true; Resume(); }
                    // A corner of a cut under a fillet or a paved gap: the same cluster with that run cut farther out. As it was when that does not help.
                    for (int go = 0; go < FurtherTries && c.Further != null && c.Further.Count > 0; go++)
                    {
                        var asked = new List<(int, float, float)>(c.Conflicts); asked.AddRange(c.Further); var next = Grow(strips, stripOf, nodeByKey, first.Nodes, asked);
                        if (next.Fail != null || !Owns(planOwn, next.At) || Touches(next, first, grown)) break;
                        c = next; oit = Outline(strips, stripOf, c, gaps, zone); while (oit.MoveNext()) { yield return true; Resume(); }
                    }
                }
                var keys = new System.Text.StringBuilder(); foreach (var nn in c.Nodes) keys.Append(System.FormattableString.Invariant($" {nn.J.P.x:0},{nn.J.P.y:0}"));
                string why = "?";
                foreach (var nn in c.Nodes) if (LastUnionWhy.TryGetValue(nn.J.Key, out var w)) { why = w; break; }
                LastUnions.Add((c.At, c.Nodes.Count, c.Stretches.Count, (c.Fail ?? "ok") + " |" + keys + " | " + why));
                if (c.Fail != null) continue;
                foreach (var n in c.Nodes) n.InUnion = true;
                LastUnionRings.AddRange(c.RingsOut); LastUnionCuts.AddRange(c.CutsOut);
                clusters.Add(c); Apply(strips, c, gaps);
            }
        }

        /// <summary>A cluster grown again reaches into another one of the build (they were made one before, when they met).</summary>
        static bool Touches(UCluster c, UCluster itself, List<UCluster> all)
        {
            foreach (var o in all)
            {
                if (o == itself) continue; foreach (var n in c.Nodes) if (o.Nodes.Contains(n)) return true;
                foreach (var u in c.Stretches) foreach (var w in o.Stretches) if (w.Strip == u.Strip && w.A < u.B + 0.5f && u.A < w.B + 0.5f) return true;
            }
            return false;
        }

        // ---- Clusters -------------------------------------------------------------------------------------------------------------

        /// <summary>
        /// Groups of nodes to merge: a node whose plan draws arms under another road (a merge, a converted arm, a crossing that cannot be
        /// cut), a node of a cluster of pieces (and every piece whose joining way runs on under it), and the nearest node (within
        /// <see cref="UnionAssoc"/>) of every place where two drawn carriageways of different runs overlap by more than 0.2 m or lie side by
        /// side closer than <see cref="GapPave"/> (at most 1 m apart in height, no bridge or tunnel). Nodes that share a conflict's runs or a
        /// joining way are one group.
        /// </summary>
        static IEnumerator<bool> FindClusters(List<Strip> strips, int[] stripOf, List<NodePlan> plans, Box<(List<List<NodePlan>>, List<List<(int, float, float)>>)> result)
        {
            var found = new List<(int node, int strip, float a, float b)>();
            var parent = new int[plans.Count];
            for (int i = 0; i < parent.Length; i++) parent[i] = i;
            int Root(int k) { while (parent[k] != k) k = parent[k] = parent[parent[k]]; return k; }
            void Join(int a, int b) { int ra = Root(a), rb = Root(b); if (ra != rb) { if (ra < rb) parent[rb] = ra; else parent[ra] = rb; } }
            var seed = new bool[plans.Count];
            // Node positions in 32 m cells.
            const double nc = 32;
            var nodeGrid = new Dictionary<long, List<int>>(LongKeys.Comparer);
            for (int i = 0; i < plans.Count; i++)
            {
                var p = plans[i].J.P;
                long k = GridKey((int)math.floor(p.x / nc), (int)math.floor(p.y / nc));
                if (!nodeGrid.TryGetValue(k, out var l)) nodeGrid[k] = l = new List<int>(2);
                l.Add(i);
            }
            var nodeY = new float[plans.Count];
            for (int i = 0; i < plans.Count; i++)
            {
                nodeY[i] = float.NaN;
                foreach (var a in plans[i].J.Arms) if (stripOf[a.Line] >= 0) { nodeY[i] = YAt(strips[stripOf[a.Line]], a.S); break; }
            }
            bool Level(int i, float y) => !(math.abs(nodeY[i] - y) > UnionLevel);
            int NearestNode(double2 p, float y)
            {
                int best = -1; double bd = UnionAssoc * UnionAssoc;
                int gx = (int)math.floor(p.x / nc), gz = (int)math.floor(p.y / nc), r = (int)math.ceil(UnionAssoc / nc);
                for (int x = gx - r; x <= gx + r; x++)
                    for (int z = gz - r; z <= gz + r; z++)
                    {
                        if (!nodeGrid.TryGetValue(GridKey(x, z), out var l)) continue;
                        foreach (var i in l) { if (!Level(i, y)) continue; double d = math.distancesq(plans[i].J.P, p); if (d < bd || d == bd && i < best) { bd = d; best = i; } }
                    }
                return best;
            }
            // Seeds from the plans: under-drawn arms, clusters of pieces, joining ways under pieces.
            var keepOwner = new Dictionary<int, int>();
            for (int i = 0; i < plans.Count; i++)
            {
                var n = plans[i];
                int major = 0;
                foreach (var a in n.J.Arms) if (stripOf[a.Line] >= 0 && !Minor(strips[stripOf[a.Line]])) major++;
                if ((n.UnderAll || n.J.Reason == "cluster") && major >= 3) { seed[i] = true; LastUnionWhy[n.J.Key] = n.UnderAll ? "under" : "cluster"; }
                if (n.Mouths != null) foreach (var m in n.Mouths) if (m.Merge && !Minor(strips[m.Strip])) { seed[i] = true; LastUnionWhy[n.J.Key] = "merge"; }
                if (n.Cross != null)
                    foreach (var cut in n.Cross.KeepDrawn)
                        foreach (var (si, fw, sn, ct) in n.Cross.Cuts)
                            if (ct == cut && !Minor(strips[si]))
                            {
                                seed[i] = true; LastUnionWhy[n.J.Key] = "keep";
                                if (keepOwner.TryGetValue(si, out int o)) Join(o, i); else keepOwner[si] = i;
                            }
            }
            // Conflicts between drawn carriageways: each drawn segment against the segments of later runs in every grid cell its reach touches
            // (two runs side by side may lie in neighbouring cells).
            float maxHalf = MaxHalf(strips);
            for (int sa = 0; sa < strips.Count; sa++)
            {
                if (Over()) yield return true;   // a frame apart (BuildSteps)
                var A = strips[sa];
                for (int ia = 0; ia + 1 < A.P.Length; ia++)
                {
                    if (!DrawnPart(A, ia, out double ta0, out double ta1) || Structure(A, ia)) continue;
                    double2 a0 = math.lerp(A.P[ia], A.P[ia + 1], ta0), a1 = math.lerp(A.P[ia], A.P[ia + 1], ta1);
                    float hA = A.Line.Lanes.Half, ay = (A.Y[ia] + A.Y[ia + 1]) * 0.5f;
                    double r = hA + maxHalf + GapPave;
                    double2 blo = math.min(a0, a1) - r, bhi = math.max(a0, a1) + r;
                    int gx0 = (int)math.floor(blo.x / GridCell), gz0 = (int)math.floor(blo.y / GridCell);
                    for (int gx = gx0; gx <= (int)math.floor(bhi.x / GridCell); gx++)
                        for (int gz = gz0; gz <= (int)math.floor(bhi.y / GridCell); gz++)
                        {
                            if (!scratchGrid.TryGetValue(GridKey(gx, gz), out var cell)) continue;
                            foreach (var (sb, ib) in cell)
                            {
                                if (sb <= sa) continue;
                                var B = strips[sb];
                                // Each pair once: in the lowest cell both the reach and the other segment's own cells share.
                                double2 bmin = math.min(B.P[ib], B.P[ib + 1]);
                                if (gx != math.max(gx0, (int)math.floor(bmin.x / GridCell)) || gz != math.max(gz0, (int)math.floor(bmin.y / GridCell))) continue;
                                float hB = B.Line.Lanes.Half;
                                double reach = hA + hB + GapPave;
                                double2 lo = math.min(a0, a1) - reach, hi = math.max(a0, a1) + reach;
                                if (math.any(math.max(B.P[ib], B.P[ib + 1]) < lo) || math.any(math.min(B.P[ib], B.P[ib + 1]) > hi)) continue;
                                if (math.abs(ay - (B.Y[ib] + B.Y[ib + 1]) * 0.5f) > 1f) continue;
                                if (!DrawnPart(B, ib, out double tb0, out double tb1) || Structure(B, ib)) continue;
                                double2 b0 = math.lerp(B.P[ib], B.P[ib + 1], tb0), b1 = math.lerp(B.P[ib], B.P[ib + 1], tb1);
                                double d2 = SegSegDist2(a0, a1, b0, b1);
                                if (d2 > reach * reach || SharedEnd(A, ia, B, ib) || NearJoint(A, ia, B, ib)) continue;
                                // The two carriageway rectangles overlap by more than 0.2 m, or (side by side) come within GapPave.
                                bool overlap = RectOverlap(a0, a1, hA, b0, b1, hB, 0) > 0.2;
                                bool beside = !overlap && math.abs(math.dot(math.normalizesafe(a1 - a0), math.normalizesafe(b1 - b0))) > GapCos && RectOverlap(a0, a1, hA + GapPave * 0.5, b0, b1, hB + GapPave * 0.5, 0) > 0.05;
                                if (!overlap && !beside) continue;
                                if ((Minor(A) || Minor(B)) && !(Minor(A) && Minor(B) && beside)) continue;   // driveways drawn as before; accesses side by side merge
                                if (DualHalves(A, a1 - a0, B, b1 - b0)) continue;   // a dual road's two halves: the mapped median between them stays
                                int n = NearestNode((a0 + a1 + b0 + b1) * 0.25, ay);
                                if (n < 0) continue;
                                seed[n] = true;
                                if (!LastUnionWhy.ContainsKey(plans[n].J.Key)) LastUnionWhy[plans[n].J.Key] = System.FormattableString.Invariant($"{(overlap ? "overlap" : "beside")} {A.Line.Kind}/{B.Line.Kind} {math.sqrt(d2):0.0}m {A.Line.Id}/{B.Line.Id}");
                                found.Add((n, sa, math.lerp(A.Smp[ia].S, A.Smp[ia + 1].S, (float)ta0), math.lerp(A.Smp[ia].S, A.Smp[ia + 1].S, (float)ta1)));
                                found.Add((n, sb, math.lerp(B.Smp[ib].S, B.Smp[ib + 1].S, (float)tb0), math.lerp(B.Smp[ib].S, B.Smp[ib + 1].S, (float)tb1)));
                                // The conflict's runs: every node they are arms of within reach joins it (two nodes of one dual road).
                                foreach (var si in new[] { sa, sb })
                                    if (armNodes.TryGetValue(si, out var nl))
                                        foreach (var m in nl) if (Level(m, ay) && math.distancesq(plans[m].J.P, plans[n].J.P) < UnionAssoc * UnionAssoc) { seed[m] = true; Join(n, m); }
                            }
                        }
                }
            }
            var byRoot = new SortedDictionary<int, List<NodePlan>>();
            for (int i = 0; i < plans.Count; i++)
            {
                if (!seed[i]) continue;
                int r = Root(i);
                if (!byRoot.TryGetValue(r, out var l)) byRoot[r] = l = new List<NodePlan>(4);
                l.Add(plans[i]);
            }
            var order = new List<int>(byRoot.Keys);
            var segs = new List<List<(int, float, float)>>(order.Count);
            foreach (var r in order) segs.Add(new List<(int, float, float)>());
            foreach (var (n, si, a, b) in found) segs[order.IndexOf(Root(n))].Add((si, math.min(a, b), math.max(a, b)));
            result.Value = (new List<List<NodePlan>>(byRoot.Values), segs);
        }

        /// <summary>Per run, the plans (indices) of the nodes it is an arm of (filled by <see cref="IndexArms"/> before the clusters are found).</summary>
        static Dictionary<int, List<int>> armNodes = new Dictionary<int, List<int>>();

        static void IndexArms(List<NodePlan> plans, int[] stripOf)
        {
            armNodes.Clear();
            for (int i = 0; i < plans.Count; i++)
                foreach (var a in plans[i].J.Arms)
                {
                    int si = stripOf[a.Line];
                    if (si < 0) continue;
                    if (!armNodes.TryGetValue(si, out var l)) armNodes[si] = l = new List<int>(2);
                    if (!l.Contains(i)) l.Add(i);
                }
        }

        /// <summary>The drawn part of segment i (parameters along it), false when none is.</summary>
        static bool DrawnPart(Strip st, int i, out double t0, out double t1)
        {
            float a = st.Smp[i].S, b = st.Smp[i + 1].S, len = b - a;
            t0 = 1; t1 = 0;
            if (math.abs(len) < 1e-4f) return false;
            foreach (var (x, y) in st.Drawn)
            {
                float lo = math.max(math.min(a, b), x), hi = math.min(math.max(a, b), y);
                if (hi <= lo + 0.01f) continue;
                double u0 = (lo - a) / len, u1 = (hi - a) / len;
                t0 = math.min(t0, math.min(u0, u1)); t1 = math.max(t1, math.max(u0, u1));
            }
            return t1 > t0;
        }

        /// <summary>A bridge, tunnel, gallery or portal sample at either end of segment i.</summary>
        static bool Structure(Strip st, int i)
        {
            RoadSample a = st.Smp[i], b = st.Smp[i + 1];
            return a.Bridge || b.Bridge || a.Tunnel || b.Tunnel || a.Gallery || b.Gallery || a.Portal || b.Portal;
        }

        /// <summary>
        /// How far two carriageway rectangles (segment a0–a1 ± ha across, b0–b1 ± hb) overlap: the least overlap over the four axes of the
        /// separating-axis test (≤ 0: apart). Lengthwise the rectangles end at the segment ends (+ <paramref name="ext"/>).
        /// </summary>
        static double RectOverlap(double2 a0, double2 a1, double ha, double2 b0, double2 b1, double hb, double ext)
        {
            double2 ta = math.normalizesafe(a1 - a0, new double2(1, 0)), tb = math.normalizesafe(b1 - b0, new double2(1, 0));
            double2 na = new double2(-ta.y, ta.x), nb = new double2(-tb.y, tb.x);
            double best = double.MaxValue;
            foreach (var ax in new[] { ta, na, tb, nb })
            {
                // Each rectangle's extent along the axis: its segment's projection ± its half width (and ext lengthwise) projected.
                double pa0 = math.dot(a0, ax), pa1 = math.dot(a1, ax), pb0 = math.dot(b0, ax), pb1 = math.dot(b1, ax);
                double ra = ha * math.abs(math.dot(na, ax)) + ext * math.abs(math.dot(ta, ax)), rb = hb * math.abs(math.dot(nb, ax)) + ext * math.abs(math.dot(tb, ax));
                double loA = math.min(pa0, pa1) - ra, hiA = math.max(pa0, pa1) + ra, loB = math.min(pb0, pb1) - rb, hiB = math.max(pb0, pb1) + rb;
                best = math.min(best, math.min(hiA, hiB) - math.max(loA, loB));
                if (best <= 0) return best;
            }
            return best;
        }

        /// <summary>Two runs of one road joined end to end (<see cref="EndToEnd"/>), both segments within 12 m of their joint: the inside of a
        /// bend, not two roads on each other.</summary>
        static bool NearJoint(Strip A, int ia, Strip B, int ib)
        {
            if (!EndToEnd(A, B)) return false;
            bool Near(Strip st, int i, double2 p) => math.distancesq(st.P[i], p) < 144 || math.distancesq(st.P[i + 1], p) < 144;
            int na = A.P.Length - 1, nb = B.P.Length - 1;
            foreach (var pa in new[] { A.P[0], A.P[na] })
                foreach (var pb in new[] { B.P[0], B.P[nb] })
                    if (math.distancesq(pa, pb) < 1e-4 && Near(A, ia, pa) && Near(B, ib, pb)) return true;
            return false;
        }

        /// <summary>Two one-way runs of one class side by side running opposite ways: a dual road's halves (OSM maps the median between them).</summary>
        static bool DualHalves(Strip a, double2 da, Strip b, double2 db)
        {
            int oa = a.Line.Oneway, ob = b.Line.Oneway;
            if (oa == 0 || ob == 0 || a.Line.Kind != b.Line.Kind) return false;
            double d = math.dot(math.normalizesafe(da), math.normalizesafe(db)) * oa * ob;
            return d < -GapCos;
        }

        /// <summary>A short access (service or track under <see cref="MinorLength"/>: a driveway): it neither seeds a cluster nor is merged.</summary>
        /// <summary>A driveway: a service way under 60 m, or a track of any length (a field or forest road, often mapped beside a main road
        /// and drawn as wide as it): drawn as before, never the start of a merge beside or under a road.</summary>
        static bool Minor(Strip st) => st.Line.Kind == "track" || RoadMarkings.IsAccess(st.Line.Kind) && st.Line.WayLength < MinorLength;
        const float MinorLength = 60;

        /// <summary>The run is a bridge, tunnel, gallery or portal at S or on the segment from S on (toward larger S when forward).</summary>
        static bool StructureAt(Strip st, float s, bool forward)
        {
            int i = SegmentAt(st.Smp, s);
            if (i < 0) i = s <= st.Smp[0].S ? 0 : st.Smp.Count - 2;
            return Structure(st, i);
        }

        /// <summary>Segments at the point where both runs end (a joint, a node both end at): they meet, they do not overlap.</summary>
        static bool SharedEnd(Strip A, int ia, Strip B, int ib)
        {
            int na = A.P.Length - 1, nb = B.P.Length - 1;
            double2? ea = ia == 0 ? A.P[0] : (double2?)null, ea2 = ia == na - 1 ? A.P[na] : (double2?)null;
            double2? eb = ib == 0 ? B.P[0] : (double2?)null, eb2 = ib == nb - 1 ? B.P[nb] : (double2?)null;
            bool Same(double2? p, double2? q) => p.HasValue && q.HasValue && math.distancesq(p.Value, q.Value) < 1e-4;
            return Same(ea, eb) || Same(ea, eb2) || Same(ea2, eb) || Same(ea2, eb2);
        }

        // ---- Stretches ------------------------------------------------------------------------------------------------------------

        /// <summary>
        /// The cluster's runs and how far along each it reaches: the S of every member node on its arms and of their cuts, mouths and
        /// corner stations, and of the run's conflicting segments; then each end grown until its cross-section (and the next 3 m) clears every
        /// other run of the cluster by <see cref="UnionClear"/>, at most <see cref="UnionGrow"/> m, or — runs side by side that do not part —
        /// cut together on one line across them (<see cref="JointEnd"/>). A node with an arm inside a stretch joins (a Fallback one, a bridge or
        /// tunnel inside, a run end cut off by the tile's data, or no clear cut: <see cref="UCluster.Fail"/>).
        /// </summary>
        static UCluster Grow(List<Strip> strips, int[] stripOf, Dictionary<long, NodePlan> nodeByKey, List<NodePlan> nodes, List<(int strip, float a, float b)> conflicts)
        {
            var c = new UCluster();
            c.Conflicts.AddRange(conflicts);
            var byStrip = new Dictionary<int, UStretch>();
            UStretch Touch(int si, float s)
            {
                if (!byStrip.TryGetValue(si, out var u)) { byStrip[si] = u = new UStretch { Strip = si, A = s, B = s }; c.Stretches.Add(u); }
                u.A = math.min(u.A, s); u.B = math.max(u.B, s);
                return u;
            }
            var inNodes = new HashSet<NodePlan>();
            var minorConflict = new HashSet<int>();
            foreach (var (si, _, _) in conflicts) if (Minor(strips[si])) minorConflict.Add(si);
            void AddNode(NodePlan n)
            {
                if (!inNodes.Add(n)) return;
                c.Nodes.Add(n);
                // A short access (a driveway) keeps its ribbon from the node's own cut, which becomes a cut of the outline: it is not merged.
                var keep = new HashSet<int>();
                if (n.Cross != null) foreach (var (si, fw, sn, cut) in n.Cross.Cuts) if (Minor(strips[si]) && !minorConflict.Contains(si) && cut.End.RowP != null) { keep.Add(si); c.KeptCuts.Add((si, cut.End)); }
                if (n.Mouths != null) foreach (var m in n.Mouths) if (m.Cut != null && Minor(strips[m.Strip]) && !minorConflict.Contains(m.Strip) && m.Cut.End.RowP != null) { keep.Add(m.Strip); c.KeptCuts.Add((m.Strip, m.Cut.End)); }
                // An arm that is a bridge or a tunnel from the node on keeps its ribbon (decks and tubes are not merged).
                foreach (var a in n.J.Arms) { int si = stripOf[a.Line]; if (si >= 0 && !keep.Contains(si) && !StructureAt(strips[si], a.S, a.Forward)) Touch(si, a.S); }
                if (n.Cross != null) foreach (var (si, fw, sn, cut) in n.Cross.Cuts) { if (keep.Contains(si)) continue; Touch(si, sn); Touch(si, cut.S + (fw ? 1 : -1)); }
                if (n.Mouths != null)
                    foreach (var m in n.Mouths)
                    {
                        if (!keep.Contains(m.Strip)) Touch(m.Strip, m.SN);
                        if (m.Cut != null && !keep.Contains(m.Strip)) Touch(m.Strip, m.Cut.S + (m.Forward ? 1 : -1));
                        foreach (var (si, lo, hi, _) in m.Gaps) { Touch(si, lo - 1); Touch(si, hi + 1); }
                        foreach (var (si, lo, hi, _) in m.EdgeOnly) { Touch(si, lo); Touch(si, hi); }
                        foreach (var (si, t) in m.Tangents) Touch(si, t.S);
                    }
            }
            foreach (var n in nodes) AddNode(n);
            foreach (var (si, a, b) in conflicts) { Touch(si, a); Touch(si, b); }
            var log = new System.Text.StringBuilder();
            
            for (int round = 0; round < 8; round++)
            {
                
                bool changed = false; log.Clear();
                // Every node with an arm inside a stretch joins the cluster.
                foreach (var u in new List<UStretch>(c.Stretches))
                {
                    var l = strips[u.Strip].Line;
                    if (l.Nodes == null) continue;
                    foreach (var (k, s) in l.Nodes)
                    {
                        if (s < u.A - 1 || s > u.B + 1) continue;
                        if (!nodeByKey.TryGetValue(k, out var n) || inNodes.Contains(n)) continue;
                        if (n.J.Kind == JunctionKind.Fallback) { c.Fail = "fallback node inside"; Anchor(c); return c; }
                        AddNode(n); changed = true; log.Append($" +node {k}");
                    }
                }
                // Each end grown to a clear cut (or a joint cut with the runs beside it), in run order.
                c.Stretches.Sort((x, y) => x.Strip.CompareTo(y.Strip));
                IndexCluster(strips, c);
                c.Joints.Clear();
                bool joints = c.Joints.Count > 0;
                foreach (var u in c.Stretches) { u.JointA = u.JointB = -1; if (joints) u.SettledA = u.SettledB = -1; }
                foreach (var u in c.Stretches)
                {
                    var st = strips[u.Strip]; var s = st.Smp;
                    float s0 = s[0].S, s1 = s[s.Count - 1].S;
                    for (int e = 0; e < 2; e++)
                    {
                        if ((e == 0 ? u.JointA : u.JointB) >= 0) continue;   // set by a joint cut this round
                        if ((e == 0 ? u.SettledA : u.SettledB) == c.Stretches.Count) continue;   // clear, and no run has joined since
                        int dir = e == 0 ? -1 : 1;
                        float from = e == 0 ? u.A : u.B, lim = e == 0 ? s0 : s1;
                        float ns = GrowEnd(strips, c, u, from, dir, lim);
                        if (float.IsNaN(ns))
                        {
                            var j = JointEnd(strips, c, u, from, dir, lim);
                            if (j == null) { c.Fail = $"no clear cut {st.Line.Id} {st.Line.Kind} {(e == 0 ? "A" : "B")}{from:0} [{s0:0},{s1:0}] "; Anchor(c); return c; }
                            int id = c.Joints.Count; c.Joints.Add(j);
                            foreach (var (o, so, odir, _) in j.Members)
                            {
                                if (odir < 0) { if (so < o.A - 0.01f) changed = true; o.A = math.min(o.A, so); o.JointA = id; }
                                else { if (so > o.B + 0.01f) changed = true; o.B = math.max(o.B, so); o.JointB = id; }
                            }
                            continue;
                        }
                        if (e == 0) { if (ns < u.A - 0.01f) { changed = true; log.Append($" {st.Line.Id}:A{u.A:0}>{ns:0}"); } u.A = math.min(u.A, ns); u.SettledA = c.Stretches.Count; }
                        else { if (ns > u.B + 0.01f) { changed = true; log.Append($" {st.Line.Id}:B{u.B:0}>{ns:0}"); } u.B = math.max(u.B, ns); u.SettledB = c.Stretches.Count; }
                    }
                }
                // A stretch that reaches its run's end pulls in the runs that end there too (a joint, a node).
                foreach (var u in new List<UStretch>(c.Stretches))
                {
                    var s = strips[u.Strip].Smp;
                    for (int e = 0; e < 2; e++)
                    {
                        bool atEnd = e == 0 ? u.A <= s[0].S + 0.01f : u.B >= s[s.Count - 1].S - 0.01f;
                        if (!atEnd) continue;
                        var p = e == 0 ? s[0].P : s[s.Count - 1].P;
                        if (!runEnds.TryGetValue(EndKey(p), out var at)) continue;
                        foreach (var (oi, start) in at)
                        {
                            if (oi == u.Strip || byStrip.ContainsKey(oi) || Minor(strips[oi])) continue;
                            var os = strips[oi].Smp; float so = start ? os[0].S : os[os.Count - 1].S;
                            if (StructureAt(strips[oi], so, start)) continue;
                            Touch(oi, so); changed = true; log.Append($" +end {strips[oi].Line.Id}");
                        }
                    }
                }
                if (!changed) break;
                if (round == 7) { c.Fail = "did not settle" + log; Anchor(c); return c; }
            }
            Anchor(c);
            foreach (var u in c.Stretches)
            {
                var st = strips[u.Strip]; var s = st.Smp;
                u.CutA = u.A > s[0].S + 0.01f; u.CutB = u.B < s[s.Count - 1].S - 0.01f;
                // A run end where another run goes on that the cluster does not hold: that joint's cross-section is a cut of the outline.
                if (!u.CutA && JoinsOutside(strips, u.Strip, true, byStrip)) { u.CutA = true; u.EndCutA = true; }
                if (!u.CutB && JoinsOutside(strips, u.Strip, false, byStrip)) { u.CutB = true; u.EndCutB = true; }
                for (int i = 0; i < s.Count; i++)
                    if (s[i].S >= u.A - 0.01f && s[i].S <= u.B + 0.01f && (s[i].Bridge || s[i].Tunnel || s[i].Gallery || s[i].Portal)) { c.Fail = "bridge or tunnel"; return c; }
                // A run end inside the cluster that is not its way's end: the tile's data stops there (the next tile merges it).
                if (!u.CutA && s[0].S > 0.05f && !EndsAtOther(strips, u.Strip, true)) { c.Fail = "data edge"; return c; }
                if (!u.CutB && s[s.Count - 1].S < st.Line.WayLength - 0.05f && !EndsAtOther(strips, u.Strip, false)) { c.Fail = "data edge"; return c; }
                if (u.CutA) u.RowsA = u.EndCutA ? EndRows(st, 0) : u.JointA >= 0 ? OnLine(c.Joints[u.JointA], st, u.A) : RowsAtS(st, u.A);
                if (u.CutB) u.RowsB = u.EndCutB ? EndRows(st, s.Count - 1) : u.JointB >= 0 ? OnLine(c.Joints[u.JointB], st, u.B) : RowsAtS(st, u.B);
            }
            // Only a cluster wholly inside one tile (every sample of its stretches, 5 m past its cuts, InsideMargin from the tile's edges): that
            // tile alone draws every segment it touches, so no other tile has to decide alike (a cluster across a tile border stays as the
            // templates drew it).
            if (planOwn.HasValue)
            {
                double size = planOwn.Value.MaxE - planOwn.Value.MinE;
                double ox = math.floor(c.At.x / size) * size, oy = math.floor(c.At.y / size) * size, m = InsideMargin;
                foreach (var u in c.Stretches)
                {
                    var smp = strips[u.Strip].Smp;
                    for (int i = 0; i < smp.Count; i++)
                    {
                        if (smp[i].S < u.A - 6 || smp[i].S > u.B + 6) continue;
                        var q = smp[i].P;
                        if (q.x < ox + m || q.x > ox + size - m || q.y < oy + m || q.y > oy + size - m) { c.Fail = "across a tile border"; return c; }
                    }
                }
            }
            // Through runs (their markings go on over the surface): arms that are through at every member node they belong to, and runs
            // that pass without being an arm; side arms (not through at a node with a through pair, every arm of a crossing) give way.
            foreach (var u in c.Stretches)
            {
                // A side arm only where a node has a through pair and this run is not in it (at a crossing every arm runs on as drawn).
                bool through = false, side = false;
                foreach (var n in c.Nodes)
                {
                    bool pair = false;
                    foreach (var a in n.J.Arms) pair |= a.Through;
                    foreach (var a in n.J.Arms)
                    {
                        if (stripOf[a.Line] != u.Strip) continue;
                        if (a.Through) through = true; else if (pair) side = true;
                    }
                }
                u.Side = side && !through; u.Through = !u.Side;
            }
            return c;
        }


        /// <summary>The cluster's anchor: its lowest node (its tile writes the surface).</summary>
        static void Anchor(UCluster c)
        {
            long key = long.MaxValue;
            foreach (var n in c.Nodes) if (n.J.Key < key) { key = n.J.Key; c.At = n.J.P; }
            c.Key = key;
        }

        /// <summary>A cut across runs side by side: the line (a point on it and its direction, local to nothing: EPSG:25833) and its runs
        /// (stretch, S where its centre line crosses the line, the direction out of the cluster: −1 toward smaller S).</summary>
        sealed class UJoint
        {
            public double2 Q, Dir, Out;
            public readonly List<(UStretch u, float s, int dir, int k)> Members = new List<(UStretch, float, int, int)>(2);
        }

        /// <summary>
        /// Runs side by side that do not part within <see cref="UnionGrow"/>: from <paramref name="from"/> outward, the first S of run u where the
        /// line across it (its cross-section) meets every run of the cluster that runs along it (within 30°, crossing the line within
        /// both half widths + <see cref="GapPave"/>, and not already reaching past it) and the cut across all of them — and the 3 m beyond —
        /// clears every other run by <see cref="UnionClear"/>. Null when there is none.
        /// </summary>
        static UJoint JointEnd(List<Strip> strips, UCluster c, UStretch u, float from, int dir, float limit)
        {
            var st = strips[u.Strip];
            for (float d = 0; d <= UnionGrow + 1e-3f; d += 1)
            {
                float s = from + dir * d;
                
                if (dir < 0 ? s <= limit + 0.01f : s >= limit - 0.01f) return null;
                if (Structure(st, math.clamp(SegmentAt(st.Smp, s), 0, st.Smp.Count - 2))) return null;
                var (l, r) = EdgesAt(st, s);
                double2 q = (l + r) * 0.5, nl = math.normalizesafe(r - l), tOut = new double2(nl.y, -nl.x);
                if (math.dot(tOut, TangentAt(st, s)) * dir < 0) tOut = -tOut;
                var j = new UJoint { Q = q, Dir = nl, Out = tOut };
                j.Members.Add((u, s, dir, 0));
                double lo = math.dot(l - q, nl), hi = math.dot(r - q, nl);
                bool ok = true;
                foreach (var o in c.Stretches)
                {
                    if (o == u) continue;
                    var os = strips[o.Strip];
                    if (!CrossLine(os, q, nl, st.Line.Lanes.Half + os.Line.Lanes.Half + GapPave + 1, out float so, out double2 to)) continue;
                    if (math.abs(math.dot(to, tOut)) < GapCos) continue;   // a run across the line: it must be clear (below)
                    int od = math.dot(to, tOut) > 0 ? 1 : -1;
                    if (od > 0 ? o.B > so + 0.01f : o.A < so - 0.01f) { ok = false; break; }   // it reaches past the line already
                    if (Structure(os, math.clamp(SegmentAt(os.Smp, so), 0, os.Smp.Count - 2))) { ok = false; break; }
                    j.Members.Add((o, so, od, 0));
                    var (ol, or) = EdgesAt(os, so);
                    lo = math.min(lo, math.min(math.dot(ol - q, nl), math.dot(or - q, nl)));
                    hi = math.max(hi, math.max(math.dot(ol - q, nl), math.dot(or - q, nl)));
                }
                if (!ok || j.Members.Count < 2) continue;
                // The cut across all of them and 3 m beyond clears every other run.
                for (float k = 0; k <= 3.01f && ok; k += 1.5f)
                {
                    double2 a = q + nl * lo + tOut * k, b = q + nl * hi + tOut * k;
                    if (ClusterDist(strips, a, b, null, o => { foreach (var m in j.Members) if (m.u == o) return true; return false; }, false, UnionClear + 0.01) < UnionClear) ok = false;
                }
                if (ok) return j;
            }
            return null;
        }

        /// <summary>The run's direction (increasing S) at S.</summary>
        static double2 TangentAt(Strip st, float s)
        {
            var smp = st.Smp; int i = SegmentAt(smp, s);
            if (i < 0) i = s <= smp[0].S ? 0 : smp.Count - 2;
            return math.normalizesafe(smp[i + 1].P - smp[i].P, new double2(1, 0));
        }

        /// <summary>Where the run's centre line crosses the line through q along nl within ±<paramref name="reach"/>: its S and direction there.</summary>
        static bool CrossLine(Strip o, double2 q, double2 nl, double reach, out float so, out double2 to)
        {
            so = 0; to = default; double best = double.MaxValue;
            var s = o.Smp;
            double2 a0 = q - nl * reach, a1 = q + nl * reach;
            for (int i = 0; i + 1 < s.Count; i++)
            {
                if (!Cross(s[i].P, s[i + 1].P, a0, a1, out double t)) continue;
                double2 x = math.lerp(s[i].P, s[i + 1].P, t);
                double d = math.abs(math.dot(x - q, nl));
                if (d >= best) continue;
                best = d; so = math.lerp(s[i].S, s[i + 1].S, (float)t); to = math.normalizesafe(s[i + 1].P - s[i].P);
            }
            return best < double.MaxValue;
        }

        /// <summary>A joint member's cut: its rows at S (<see cref="RowsAt"/>) moved along the run onto the joint's line, so the cuts of all its
        /// runs lie on one straight edge.</summary>
        static Station OnLine(UJoint j, Strip st, float s)
        {
            var q = RowsAtS(st, s);
            var t = TangentAt(st, s);
            double den = math.dot(t, j.Out);
            if (math.abs(den) < 1e-6) return q;
            for (int k = 0; k < Rows; k++) q.RowP[k] += t * (math.dot(j.Q - q.RowP[k], j.Out) / den);
            return q;
        }

        /// <summary>Another run, not in the cluster, ends where this run's start / end is (a joint the outline must leave open).</summary>
        static bool JoinsOutside(List<Strip> strips, int si, bool start, Dictionary<int, UStretch> byStrip)
        {
            var s = strips[si].Smp; var p = start ? s[0].P : s[s.Count - 1].P;
            if (!runEnds.TryGetValue(EndKey(p), out var at)) return false;
            foreach (var (oi, _) in at) if (oi != si && !byStrip.ContainsKey(oi)) return true;
            return false;
        }

        /// <summary>A sample's rows as the ribbon draws them (mitred at a joint), in a station of its own.</summary>
        static Station EndRows(Strip st, int i)
        {
            var q = SampleRows(st, i);
            q.RowP = (double2[])q.RowP.Clone(); q.RowY = (float[])q.RowY.Clone();
            return q;
        }

        /// <summary>Another run ends where this run's start / end is (a joint or a node: the run's end is real, not the data's edge).</summary>
        static bool EndsAtOther(List<Strip> strips, int si, bool start)
        {
            var s = strips[si].Smp; var p = start ? s[0].P : s[s.Count - 1].P;
            if (!runEnds.TryGetValue(EndKey(p), out var at)) return false;
            foreach (var (oi, _) in at) if (oi != si) return true;
            return false;
        }

        /// <summary>Run ends by position (<see cref="EndKey"/>), for the build's clusters.</summary>
        static Dictionary<long, List<(int, bool)>> runEnds = new Dictionary<long, List<(int, bool)>>(LongKeys.Comparer);

        /// <summary>A stretch end grown outward (dir −1 toward smaller S) from <paramref name="from"/> to the first S, in 1 m steps, whose
        /// cross-section and the 3 m beyond clear every other stretch's carriageway by <see cref="UnionClear"/>; the run's end when reached;
        /// NaN when none within <see cref="UnionGrow"/>.</summary>
        static float GrowEnd(List<Strip> strips, UCluster c, UStretch u, float from, int dir, float limit)
        {
            var st = strips[u.Strip];
            for (float d = 0; d <= UnionGrow + 1e-3f; d += 1)
            {
                float s = from + dir * d;
                if (dir < 0 ? s <= limit + 0.01f : s >= limit - 0.01f) return limit;
                bool clear = true;
                for (float k = 0; k <= 3.01f && clear; k += 1.5f)
                {
                    float sk = s + dir * k;
                    if (dir < 0 ? sk < limit : sk > limit) break;
                    var (l, r) = EdgesAt(st, sk);
                    if (ClusterDist(strips, l, r, u, null, false, UnionClear + 0.01, YAt(st, sk)) < UnionClear) clear = false;
                    if (Structure(st, math.clamp(SegmentAt(st.Smp, sk), 0, st.Smp.Count - 2))) return float.NaN;
                }
                if (clear) return s;
            }
            return float.NaN;
        }

        /// <summary>The run's height at S.</summary>
        static float YAt(Strip st, float s)
        {
            int j = SegmentAt(st.Smp, s); if (j < 0) j = s <= st.Smp[0].S ? 0 : st.Smp.Count - 2;
            float d = st.Smp[j + 1].S - st.Smp[j].S; return math.lerp(st.Y[j], st.Y[j + 1], math.abs(d) > 1e-6f ? math.saturate((s - st.Smp[j].S) / d) : 0);
        }

        /// <summary>The run's carriageway edge points (rows 2 and 3) at S, as its segments lay them out.</summary>
        static (double2 l, double2 r) EdgesAt(Strip st, float s)
        {
            var smp = st.Smp; int j = SegmentAt(smp, s);
            if (j < 0) j = s <= smp[0].S ? 0 : smp.Count - 2;
            float d = smp[j + 1].S - smp[j].S, mu = d > 1e-6f ? math.saturate((s - smp[j].S) / d) : 0;
            float half = st.Line.Lanes.Half;
            double2 l = math.lerp(smp[j].P - st.N[j] * (half * st.Scale[j]), smp[j + 1].P - st.N[j + 1] * (half * st.Scale[j + 1]), mu);
            double2 r = math.lerp(smp[j].P + st.N[j] * (half * st.Scale[j]), smp[j + 1].P + st.N[j + 1] * (half * st.Scale[j + 1]), mu);
            return (l, r);
        }

        /// <summary>The run's rows at S (<see cref="RowsAt"/>, a new station: the ribbon's end there and the outline's cut).</summary>
        static Station RowsAtS(Strip st, float s)
        {
            var smp = st.Smp; int j = SegmentAt(smp, s);
            if (j < 0) j = s <= smp[0].S ? 0 : smp.Count - 2;
            float d = smp[j + 1].S - smp[j].S;
            var q = RowsAt(st, j, d > 1e-6f ? math.saturate((s - smp[j].S) / d) : 0);
            q.S = s;
            return q;
        }

        /// <summary>The cluster being worked on: its stretch per run (index by strip; null when the run is not in it), for grid lookups.</summary>
        static UStretch[] stretchOf = new UStretch[256];
        static readonly Dictionary<int, (float a, float b)> keptOf = new Dictionary<int, (float, float)>();

        static void IndexCluster(List<Strip> strips, UCluster c)
        {
            if (stretchOf.Length < strips.Count) stretchOf = new UStretch[strips.Count * 2];
            System.Array.Clear(stretchOf, 0, stretchOf.Length);
            foreach (var u in c.Stretches) stretchOf[u.Strip] = u;
            // Kept driveways: their part from the cut to the member node is a height source of the surface (their mouth).
            keptOf.Clear();
            foreach (var (si, rows) in c.KeptCuts)
            {
                var smp = strips[si].Smp; float len = smp[smp.Count - 1].S;
                keptOf[si] = rows.S < len * 0.5f ? (0f, rows.S) : (rows.S, len);
            }
            surfCells.Clear();
        }

        /// <summary>
        /// The least distance from segment l–r to the carriageway of the cluster's runs (their centre lines less their half widths) other than
        /// <paramref name="skip"/> / <paramref name="skip2"/>, through the build's segment grid: where a run is drawn or in its stretch
        /// (<paramref name="inStretchOnly"/>: in its stretch only). Larger than <paramref name="cap"/>: cap. With a height <paramref name="y"/>
        /// only what lies within <see cref="UnionLevel"/> of it counts: a road well above or below is not one surface with this one.
        /// </summary>
        static double ClusterDist(List<Strip> strips, double2 l, double2 r, UStretch skip, System.Func<UStretch, bool> skip2, bool inStretchOnly, double cap, float y = float.NaN)
        {
            
            double best = cap;
            double2 lo = math.min(l, r), hi = math.max(l, r);
            double reach = cap + 13;   // widest half width
            int x0 = (int)math.floor((lo.x - reach) / GridCell), x1 = (int)math.floor((hi.x + reach) / GridCell);
            int z0 = (int)math.floor((lo.y - reach) / GridCell), z1 = (int)math.floor((hi.y + reach) / GridCell);
            for (int x = x0; x <= x1; x++)
                for (int z = z0; z <= z1; z++)
                {
                    if (!scratchGrid.TryGetValue(GridKey(x, z), out var cell)) continue;
                    foreach (var (si, i) in cell)
                    {
                        var u = stretchOf[si];
                        if (u == null || u == skip || skip2 != null && skip2(u)) continue;
                        var o = strips[si]; var smp = o.Smp;
                        if (math.abs((o.Y[i] + o.Y[i + 1]) * 0.5f - y) > UnionLevel) continue;
                        double2 a = smp[i].P, b = smp[i + 1].P;
                        double h = o.Line.Lanes.Half;
                        if (math.any(math.min(a, b) > hi + best + h) || math.any(math.max(a, b) < lo - best - h)) continue;
                        bool inStretch = smp[i + 1].S >= u.A - 0.01f && smp[i].S <= u.B + 0.01f;
                        if (!inStretch && (inStretchOnly || !DrawnPart(o, i, out _, out _))) continue;
                        if (inStretch && inStretchOnly)
                        {
                            float sa = smp[i].S, sb = smp[i + 1].S;
                            if (sa < u.A && sb > sa) a = math.lerp(a, b, (u.A - sa) / (sb - sa));
                            if (sb > u.B && sb > sa) b = math.lerp(smp[i].P, b, (u.B - sa) / (sb - sa));
                        }
                        best = math.min(best, math.sqrt(SegSegDist2(l, r, a, b)) - h);
                    }
                }
            return best;
        }

        /// <summary>The point lies beside the stretch (within <see cref="GapPave"/> of its carriageway, its foot on the centre line inside the
        /// stretch by 0.5 m: not past a cut).</summary>
        static bool Beside(Strip o, UStretch u, double2 p)
        {
            var s = o.Smp; double best = double.MaxValue; float bs = 0;
            for (int i = 0; i + 1 < s.Count; i++)
            {
                if (s[i + 1].S < u.A - 0.01f || s[i].S > u.B + 0.01f) continue;
                double2 a = s[i].P, ab = s[i + 1].P - a; double l2 = math.lengthsq(ab);
                double t = l2 > 1e-12 ? math.saturate(math.dot(p - a, ab) / l2) : 0;
                double d = math.distancesq(p, a + ab * t);
                if (d < best) { best = d; bs = math.lerp(s[i].S, s[i + 1].S, (float)t); }
            }
            return best < double.MaxValue && math.sqrt(best) - o.Line.Lanes.Half < GapPave && bs > u.A + 0.5f && bs < u.B - 0.5f;
        }

        /// <summary>Distance from segment l–r to the stretch's carriageway (its centre line within the stretch, less its half width).</summary>
        static double SegToStretch(Strip o, UStretch u, double2 l, double2 r)
        {
            var s = o.Smp; double best = double.MaxValue;
            double2 lo = math.min(l, r), hi = math.max(l, r);
            double reach = o.Line.Lanes.Half + UnionClear + 1;
            for (int i = 0; i + 1 < s.Count; i++)
            {
                if (s[i + 1].S < u.A - 0.01f || s[i].S > u.B + 0.01f) continue;
                double2 a = s[i].P, b = s[i + 1].P;
                float sa = s[i].S, sb = s[i + 1].S;
                // Clip the segment to the stretch.
                if (sa < u.A && sb > sa) a = math.lerp(a, b, (u.A - sa) / (sb - sa));
                if (sb > u.B && sb > sa) b = math.lerp(s[i].P, b, (u.B - sa) / (sb - sa));
                if (math.any(math.min(a, b) > hi + reach) || math.any(math.max(a, b) < lo - reach)) continue;
                best = math.min(best, math.sqrt(SegSegDist2(l, r, a, b)) - o.Line.Lanes.Half);
            }
            return best;
        }

        // ---- Outline ----------------------------------------------------------------------------------------------------------------

        /// <summary>A vertex of a cluster's surface (local metres, from the cluster's anchor).</summary>
        sealed class UMesh
        {
            public readonly List<double> X = new List<double>(512), Y = new List<double>(512);
            /// <summary>Per vertex: its kind (0 kerb, 1 inner / inside, 2 on a cut), and for a cut vertex the cut and the fraction across it.</summary>
            public readonly List<byte> Kind = new List<byte>(512);
            public readonly List<int> CutOf = new List<int>(512);
            public readonly List<float> CutT = new List<float>(512);
            public int Add(double x, double y, byte kind, int cut = -1, float t = 0) { X.Add(x); Y.Add(y); Kind.Add(kind); CutOf.Add(cut); CutT.Add(t); return X.Count - 1; }
        }

        /// <summary>
        /// A cut of the outline: one run's cross-section, or a joint cut across runs side by side (their cross-sections on one line). Its two ends
        /// <see cref="L"/>, <see cref="R"/> (local metres) are corners of the outline; between them the heights are the runs' own rows (where two
        /// overlap, the one drawn on top), straight across a gap between them.
        /// </summary>
        sealed class UCut
        {
            public readonly List<(UStretch u, Station rows, float layer)> M = new List<(UStretch, Station, float)>(2);
            /// <summary>A run's own end at a joint, or a driveway's own cut: wanted as a cut, but the outline may cover it (then it is kerb).</summary>
            public bool Soft;
            public double2 L, R, Dir; public double Len;
            /// <summary>Corners along the cut from L: (t, height, member, row 2 or 3).</summary>
            public readonly List<(double t, float y, int m, int row)> Corners = new List<(double, float, int, int)>(4);

            public void Finish(double2 o)
            {
                double2 p0 = M[0].rows.RowP[2] - o, p1 = M[0].rows.RowP[3] - o;
                Dir = math.normalizesafe(p1 - p0);
                var all = new List<(double t, float y, int m, int row, double2 p)>();
                for (int k = 0; k < M.Count; k++)
                    for (int row = 2; row <= 3; row++) { var p = M[k].rows.RowP[row] - o; all.Add((math.dot(p - p0, Dir), M[k].rows.RowY[row], k, row, p)); }
                all.Sort((a, b) => a.t.CompareTo(b.t));
                L = all[0].p; R = all[all.Count - 1].p; Dir = math.normalizesafe(R - L); Len = math.distance(L, R);
                foreach (var c in all) Corners.Add((math.dot(c.p - L, Dir), c.y, c.m, c.row));
            }

            /// <summary>The run whose cross-section holds t (the top one by layer), or −1 in a gap.</summary>
            public int MemberAt(double t)
            {
                int best = -1; float bl = float.MinValue;
                for (int k = 0; k < M.Count; k++)
                {
                    double a = double.MaxValue, b = double.MinValue;
                    foreach (var c in Corners) if (c.m == k) { a = math.min(a, c.t); b = math.max(b, c.t); }
                    if (t >= a - 1e-4 && t <= b + 1e-4 && M[k].layer > bl) { bl = M[k].layer; best = k; }
                }
                return best;
            }

            public float YAt(double t)
            {
                int k = MemberAt(t);
                if (k >= 0)
                {
                    double a = 0, b = 0; float ya = 0, yb = 0;
                    foreach (var c in Corners) if (c.m == k) { if (c.row == 2) { a = c.t; ya = c.y; } else { b = c.t; yb = c.y; } }
                    return math.abs(b - a) < 1e-6 ? ya : math.lerp(ya, yb, (float)math.saturate((t - a) / (b - a)));
                }
                // A gap between two runs: straight from the corner before to the corner after (as the paved gaps beside it).
                (double t, float y) lo = (double.MinValue, 0), hi = (double.MaxValue, 0);
                foreach (var c in Corners) { if (c.t <= t && c.t > lo.t) lo = (c.t, c.y); if (c.t >= t && c.t < hi.t) hi = (c.t, c.y); }
                if (lo.t == double.MinValue) return hi.y; if (hi.t == double.MaxValue) return lo.y;
                return hi.t - lo.t < 1e-6 ? lo.y : math.lerp(lo.y, hi.y, (float)((t - lo.t) / (hi.t - lo.t)));
            }

            /// <summary>The shoulder and skirt rows (position EPSG:25833, height) at an end of the cut (L or R).</summary>
            public (double2 sh, float ysh, double2 sk, float ysk) Outer(bool atL)
            {
                var c = atL ? Corners[0] : Corners[Corners.Count - 1];
                var q = M[c.m].rows; int sh = c.row == 2 ? 1 : 4, sk = c.row == 2 ? 0 : 5;
                return (q.RowP[sh], q.RowY[sh], q.RowP[sk], q.RowY[sk]);
            }
        }

        /// <summary>
        /// The cluster's outline, triangulated, its heights and UVs, shoulders, overlays, the car's ground: written as junction polygons by the
        /// tile that owns the anchor (every tile works it out, so all agree on whether it merges).
        /// </summary>
        static IEnumerator<bool> Outline(List<Strip> strips, int[] stripOf, UCluster c, List<GapQuad> gaps, System.Func<double2, int> zone)
        {
            IndexCluster(strips, c);
            double2 o = c.At;
            Point64 P64(double2 p) => new Point64((long)math.round((p.x - o.x) * UScale), (long)math.round((p.y - o.y) * UScale));
            var subj = new Paths64();
            var cuts = new List<UCut>(); var jointCut = new Dictionary<int, UCut>();
            foreach (var u in c.Stretches)
            {
                var st = strips[u.Strip]; var s = st.Smp;
                // The carriageway from A to B: the cut rows at the ends, the samples' rows between (mitred at a run's ends).
                var ls = new List<double2>(); var rs = new List<double2>();
                if (u.CutA) { ls.Add(u.RowsA.RowP[2]); rs.Add(u.RowsA.RowP[3]); }
                for (int i = 0; i < s.Count; i++)
                {
                    if (s[i].S < u.A + (u.CutA ? 0.01f : -0.01f) || s[i].S > u.B - (u.CutB ? 0.01f : -0.01f)) continue;
                    var q = SampleRows(st, i);
                    ls.Add(q.RowP[2]); rs.Add(q.RowP[3]);
                }
                if (u.CutB) { ls.Add(u.RowsB.RowP[2]); rs.Add(u.RowsB.RowP[3]); }
                // One polygon per stretch (its edges forward, back along the other side); NonZero fills a fold on the inside of a hairpin.
                var path = new Path64(ls.Count * 2);
                foreach (var q in ls) path.Add(P64(q));
                for (int i = rs.Count - 1; i >= 0; i--) path.Add(P64(rs[i]));
                if (Clipper.Area(path) < 0) path.Reverse();
                if (ls.Count >= 2) subj.Add(path);
                for (int e = 0; e < 2; e++)
                {
                    if (e == 0 ? !u.CutA : !u.CutB) continue;
                    int jid = e == 0 ? u.JointA : u.JointB;
                    UCut ct;
                    if (jid < 0 || !jointCut.TryGetValue(jid, out ct)) { ct = new UCut(); cuts.Add(ct); if (jid >= 0) jointCut[jid] = ct; }
                    ct.M.Add((u, e == 0 ? u.RowsA : u.RowsB, st.Layer));
                    if (jid < 0 && (e == 0 ? u.EndCutA : u.EndCutB)) ct.Soft = true;
                }
            }
            // The paved gaps between its runs (GapPaving): they pave the outline there (and are not written themselves).
            FindGaps(strips, c, gaps);
            if (c.Gaps != null)
                foreach (var gi in c.Gaps)
                {
                    var q = gaps[gi];
                    var path = new Path64(4) { P64(q.A0), P64(q.A1), P64(q.B1), P64(q.B0) };
                    if (Clipper.Area(path) < 0) path.Reverse();
                    if (System.Math.Abs(Clipper.Area(path)) > 1) subj.Add(path);
                }
            foreach (var (si, rows) in c.KeptCuts)
            {
                var ct = new UCut { Soft = true }; ct.M.Add((new UStretch { Strip = si }, rows, strips[si].Layer)); cuts.Add(ct);
            }
            // Two runs of the cluster meeting end to end (a joint, a change of width or material): their end cross-sections bridged, so no
            // notch opens between a mitred end and its neighbour's.
            foreach (var u in c.Stretches)
            {
                var su = strips[u.Strip].Smp;
                for (int e = 0; e < 2; e++)
                {
                    if (e == 0 ? u.CutA : u.CutB) continue;
                    int iu = e == 0 ? 0 : su.Count - 1;
                    if (!runEnds.TryGetValue(EndKey(su[iu].P), out var at)) continue;
                    foreach (var (oi, ostart) in at)
                    {
                        if (oi <= u.Strip) continue;
                        UStretch w = null; foreach (var x in c.Stretches) if (x.Strip == oi) w = x;
                        if (w == null || (ostart ? w.CutA : w.CutB)) continue;
                        var qa = SampleRows(strips[u.Strip], iu); double2 a2 = qa.RowP[2], a3 = qa.RowP[3];
                        var qb = SampleRows(strips[oi], ostart ? 0 : strips[oi].Smp.Count - 1); double2 b2 = qb.RowP[2], b3 = qb.RowP[3];
                        var pts = new List<double2> { a2, a3, b2, b3 };
                        double2 cen = (a2 + a3 + b2 + b3) * 0.25;
                        pts.Sort((x, y) => math.atan2(x.y - cen.y, x.x - cen.x).CompareTo(math.atan2(y.y - cen.y, y.x - cen.x)));
                        var path = new Path64(4); foreach (var q in pts) path.Add(P64(q));
                        if (System.Math.Abs(Clipper.Area(path)) > 1) { if (Clipper.Area(path) < 0) path.Reverse(); subj.Add(path); }
                    }
                }
            }
            // The member nodes' junction polygons: their carriageway triangles (the kerb fillets, the norm radii).
            foreach (var n in c.Nodes)
            {
                void Poly(JPoly p)
                {
                    if (p == null || p.Decal) return;
                    // Its kerb chains one after another are its outline (the cuts and the main road's seam between them): when that outline's area is
                    // the carriageway triangles' (within 3 %), it stands for them.
                    double triArea = 0;
                    for (int t = 0; t + 2 < p.TN; t += 3)
                    {
                        ref var a = ref jv[jt[p.T0 + t]]; ref var b = ref jv[jt[p.T0 + t + 1]]; ref var d = ref jv[jt[p.T0 + t + 2]];
                        if (a.Uv.x < -1e-3f || b.Uv.x < -1e-3f || d.Uv.x < -1e-3f) continue;
                        triArea += math.abs((b.P.x - a.P.x) * (d.P.y - a.P.y) - (b.P.y - a.P.y) * (d.P.x - a.P.x)) * 0.5;
                    }
                    if (p.KerbP != null && p.KerbP.Length > 0)
                    {
                        var outline = new Path64();
                        foreach (var ch in p.KerbP) foreach (var q in ch) outline.Add(P64(q));
                        double area = System.Math.Abs(Clipper.Area(outline)) / (UScale * UScale);
                        if (outline.Count >= 3 && math.abs(area - triArea) <= 0.03 * triArea)
                        {
                            if (Clipper.Area(outline) < 0) outline.Reverse();
                            subj.Add(outline);
                            return;
                        }
                    }
                    for (int t = 0; t + 2 < p.TN; t += 3)
                    {
                        ref var a = ref jv[jt[p.T0 + t]]; ref var b = ref jv[jt[p.T0 + t + 1]]; ref var d = ref jv[jt[p.T0 + t + 2]];
                        if (a.Uv.x < -1e-3f || b.Uv.x < -1e-3f || d.Uv.x < -1e-3f) continue;
                        var path = new Path64(3) { P64(a.P), P64(b.P), P64(d.P) };
                        if (Clipper.Area(path) < 0) path.Reverse();
                        if (System.Math.Abs(Clipper.Area(path)) > 1) subj.Add(path);
                    }
                }
                if (n.Cross != null) Poly(n.Cross.Poly);
                if (n.Mouths != null) foreach (var m in n.Mouths) Poly(m.Poly);
            }
            if (subj.Count == 0) { c.Fail = "empty"; yield break; }
            // A joint cut whose runs lie further apart along its line than GapPave (a median) is one cut per group; within a group the gap
            // between two runs is paved up to the cut (a quad from the cut line 6 m back between their facing edges).
            for (int k = cuts.Count - 1; k >= 0; k--)
            {
                var ct = cuts[k];
                if (ct.M.Count < 2) continue;
                double2 p0 = ct.M[0].rows.RowP[2], dir = math.normalizesafe(ct.M[0].rows.RowP[3] - p0);
                var iv = new List<(double lo, double hi, int m)>();
                for (int m = 0; m < ct.M.Count; m++)
                {
                    double a = math.dot(ct.M[m].rows.RowP[2] - p0, dir), b = math.dot(ct.M[m].rows.RowP[3] - p0, dir);
                    iv.Add((math.min(a, b), math.max(a, b), m));
                }
                iv.Sort((x, y) => x.lo.CompareTo(y.lo));
                var groups = new List<UCut>(); UCut cur = null; double reach = double.MinValue;
                foreach (var (lo, hi, m) in iv)
                {
                    if (cur == null || lo > reach + GapPave) { cur = new UCut(); groups.Add(cur); reach = double.MinValue; }
                    cur.M.Add(ct.M[m]); reach = math.max(reach, hi);
                }
                foreach (var g in groups)
                {
                    // Gap quads: between consecutive members' facing edge points, from the cut line inward (against Out).
                    var ends = new List<(double t, double2 p, int m)>();
                    foreach (var mm in g.M) foreach (int row in new[] { 2, 3 }) ends.Add((math.dot(mm.rows.RowP[row] - p0, dir), mm.rows.RowP[row], row));
                    ends.Sort((x, y) => x.t.CompareTo(y.t));
                    double2 inward = math.normalizesafe(new double2(dir.y, -dir.x));
                    var u0s = g.M[0].u; var st0 = strips[u0s.Strip];
                    float s0 = g.M[0].rows.S; double2 tan = TangentAt(st0, s0);
                    bool outB = g.M[0].rows.S >= u0s.B - 0.01f;   // this member's cut is its B end: the cluster lies toward smaller S
                    double2 back = outB ? -tan : tan;
                    if (math.dot(inward, back) < 0) inward = -inward;
                    double hiT = double.MinValue;
                    for (int e = 0; e + 1 < ends.Count; e++)
                    {
                        hiT = math.max(hiT, ends[e].t);
                        double gap = ends[e + 1].t - hiT;
                        if (gap <= 0.01) continue;
                        double2 a = p0 + dir * hiT, b = ends[e + 1].p;
                        var path = new Path64(4) { P64(a), P64(b), P64(b + inward * 6), P64(a + inward * 6) };
                        if (Clipper.Area(path) < 0) path.Reverse();
                        subj.Add(path);
                    }
                }
                if (groups.Count < 2) continue;
                cuts.RemoveAt(k); cuts.InsertRange(k, groups);
            }
            foreach (var ct in cuts) ct.Finish(o);
            // A paved gap across a cut: its part on this side of the cut's line paves the outline too (Apply trims the gap to the same line).
            if (gaps != null)
            {
                var inGaps = new HashSet<int>(c.Gaps ?? new List<int>());
                var (blo, bhi) = ClusterBox(strips, c);
                for (int gi = 0; gi < gaps.Count; gi++)
                {
                    if (inGaps.Contains(gi)) continue;
                    var q = gaps[gi];
                    if (math.any(q.A0 < blo) || math.any(q.A0 > bhi)) continue;
                    bool in0 = GapEndInside(strips, c, (q.A0 + q.B0) * 0.5), in1 = GapEndInside(strips, c, (q.A1 + q.B1) * 0.5);
                    if (in0 == in1) continue;
                    foreach (var ct in cuts)
                    {
                        if (!LineCross(q.A0, q.A1, ct.L + o, ct.R + o, out double ta) || !LineCross(q.B0, q.B1, ct.L + o, ct.R + o, out double tb)) continue;
                        double2 a0 = in1 ? math.lerp(q.A0, q.A1, ta) : q.A0, a1 = in1 ? q.A1 : math.lerp(q.A0, q.A1, ta);
                        double2 b0 = in1 ? math.lerp(q.B0, q.B1, tb) : q.B0, b1 = in1 ? q.B1 : math.lerp(q.B0, q.B1, tb);
                        var path = new Path64(4) { P64(a0), P64(a1), P64(b1), P64(b0) };
                        if (Clipper.Area(path) < 0) path.Reverse();
                        if (System.Math.Abs(Clipper.Area(path)) > 1) subj.Add(path);
                        break;
                    }
                }
            }
            // The outline closed by UnionCrack (gaps under GapPave paved; the gap quads above pave the same between runs side by side).
            if (Over()) { yield return true; IndexCluster(strips, c); }
            double rc = UnionCrack * UScale;
            var u0 = Clipper.Union(subj, FillRule.NonZero);
            if (Over()) { yield return true; IndexCluster(strips, c); }
            // The closing works on the outline simplified by 1 cm (the exact union is added back below).
            var grown = Clipper.InflatePaths(Clipper.SimplifyPaths(u0, 10), rc, JoinType.Round, EndType.Polygon, 2, 40);
            var closed = Clipper.InflatePaths(grown, -rc, JoinType.Round, EndType.Polygon, 2, 40);
            if (Over()) { yield return true; IndexCluster(strips, c); }
            
            // Nesting: outer rings and their holes; small holes paved, small parts dropped.
            var tree = new PolyTree64();
            var cl = new Clipper64();
            // Closing only adds; its arcs are approximated (corners cut by up to the arc tolerance): with the exact union again the convex
            // corners — the cuts' — are exact.
            cl.AddSubject(closed);
            cl.AddSubject(u0);
            cl.Execute(ClipType.Union, FillRule.NonZero, tree);
            if (Over()) { yield return true; IndexCluster(strips, c); }
            var polys = new List<(Path64 outer, List<Path64> holes)>();
            for (int i = 0; i < tree.Count; i++) Collect(tree.Child(i), polys);
            if (polys.Count == 0) { c.Fail = "empty"; yield break; }
            // Rings in local metres, every cut edge found and set exactly.
            var rings = new List<(List<double2> pts, bool hole)>();
            foreach (var (outer, holes) in polys)
            {
                rings.Add((ToRing(outer, false), false));
                foreach (var h in holes) rings.Add((ToRing(h, true), true));
            }
            var found = new bool[cuts.Count];
            for (int k = 0; k < cuts.Count; k++)
            {
                var ct = cuts[k];
                for (int ri = 0; ri < rings.Count && !found[k]; ri++)
                {
                    var (pts, hole) = rings[ri];
                    if (hole) continue;
                    if (SnapCut(pts, ct.L, ct.R, out _)) found[k] = true;
                }
                if (!found[k] && ct.Soft) continue;   // a joint or a driveway's own cut that is not an outline edge: a kerb there, as before
                if (!found[k])
                {
                    double dl = double.MaxValue, dr = double.MaxValue;
                    foreach (var rg in rings) foreach (var pp in rg.pts) { dl = math.min(dl, math.distance(pp, ct.L)); dr = math.min(dr, math.distance(pp, ct.R)); }
                    c.Further = new List<(int, float, float)>();
                    foreach (var (u, rows, _) in ct.M)
                    {
                        var sm = strips[u.Strip].Smp; bool a = math.abs(rows.S - u.A) < math.abs(rows.S - u.B); if (a ? u.EndCutA || !u.CutA : u.EndCutB || !u.CutB) continue;
                        // Not where a road well above or below lies there: those two are not to be one surface.
                        var (el, er) = EdgesAt(strips[u.Strip], rows.S); if (ClusterDist(strips, el, er, u, null, false, UnionClear + 0.01) < UnionClear && ClusterDist(strips, el, er, u, null, false, UnionClear + 0.01, YAt(strips[u.Strip], rows.S)) >= UnionClear) { c.Further = null; break; }
                        float to = math.clamp(a ? u.A - FurtherStep : u.B + FurtherStep, sm[0].S, sm[sm.Count - 1].S); c.Further.Add((u.Strip, to, to));
                    }
                    c.Fail = System.FormattableString.Invariant($"cut not on the outline (corners {dl:0.000} {dr:0.000} m off, members {ct.M.Count}, rings {rings.Count})"); yield break;
                }
            }
            for (int k = cuts.Count - 1; k >= 0; k--) if (!found[k]) cuts.RemoveAt(k);
            foreach (var rg in rings) { var a = new double2[rg.pts.Count]; for (int i = 0; i < a.Length; i++) a[i] = rg.pts[i] + o; c.RingsOut.Add((a, rg.hole)); }
            foreach (var ct in cuts) c.CutsOut.Add((ct.L + o, ct.R + o, ct.YAt(0), ct.YAt(ct.Len)));
            // The cut each ring edge is (−1: a kerb), by matching the snapped points.
            var mesh = new UMesh();
            var ringIdx = new List<int[]>();       // per ring: mesh index per point (after splitting)
            var ringCut = new List<int[]>();       // per ring point: the cut of the edge from it to the next (−1 kerb)
            foreach (var (pts, hole) in rings)
            {
                int n = pts.Count;
                var edgeCut = new int[n];
                for (int i = 0; i < n; i++)
                {
                    edgeCut[i] = -1;
                    double2 a = pts[i], b = pts[(i + 1) % n];
                    for (int k = 0; k < cuts.Count; k++)
                        if (math.distancesq(a, cuts[k].L) < 1e-12 && math.distancesq(b, cuts[k].R) < 1e-12 || math.distancesq(a, cuts[k].R) < 1e-12 && math.distancesq(b, cuts[k].L) < 1e-12) edgeCut[i] = k;
                }
                // Split: kerb edges to UnionKerbStep; a cut edge at UnionBand from both corners and between.
                var idx = new List<int>(n * 2); var ec = new List<int>(n * 2);
                for (int i = 0; i < n; i++)
                {
                    double2 a = pts[i], b = pts[(i + 1) % n];
                    int k = edgeCut[i];
                    double len = math.distance(a, b);
                    if (k >= 0)
                    {
                        // Points across the cut (fractions from a): UnionBand from both corners, the runs' corners between, and every ≤ UnionKerbStep.
                        var ct = cuts[k];
                        bool fromL = math.distancesq(a, ct.L) < 1e-12;
                        idx.Add(mesh.Add(a.x, a.y, 0, k, fromL ? 0 : 1)); ec.Add(k);
                        var ts = new List<double>();
                        if (len > 2 * UnionBand + 0.2) { ts.Add(UnionBand / len); ts.Add(1 - UnionBand / len); int m = (int)math.ceil((len - 2 * UnionBand) / UnionKerbStep); for (int j = 1; j < m; j++) ts.Add((UnionBand + (len - 2 * UnionBand) * j / m) / len); }
                        else ts.Add(0.5);
                        foreach (var cr in ct.Corners) { double f = cr.t / len; if (f > 0.02 && f < 0.98) ts.Add(fromL ? f : 1 - f); }
                        ts.Sort();
                        double lastT = 0;
                        foreach (var t in ts)
                        {
                            if (t - lastT < 0.05 / len || 1 - t < 0.05 / len) continue;
                            lastT = t;
                            var p = math.lerp(a, b, t); idx.Add(mesh.Add(p.x, p.y, 2, k, (float)(fromL ? t : 1 - t))); ec.Add(k);
                        }
                    }
                    else
                    {
                        idx.Add(mesh.Add(a.x, a.y, 0)); ec.Add(-1);
                        int m = (int)math.ceil(len / UnionKerbStep);
                        for (int j = 1; j < m; j++) { var p = math.lerp(a, b, (double)j / m); idx.Add(mesh.Add(p.x, p.y, 0)); ec.Add(-1); }
                    }
                }
                ringIdx.Add(idx.ToArray()); ringCut.Add(ec.ToArray());
            }
            // The inner ring UnionBand inside every kerb (the band where the kerb line is drawn), the core inside it.
            int nKerb = mesh.X.Count;
            var inner = new int[nKerb];
            for (int i = 0; i < nKerb; i++) inner[i] = -1;
            var coreRings = new List<int[]>();
            var bandTris = new List<int>(nKerb * 6);
            bool banded = true;
            for (int r = 0; r < ringIdx.Count && banded; r++)
            {
                var idx = ringIdx[r]; var ec = ringCut[r]; int n = idx.Length;
                var core = new List<int>(n);
                for (int i = 0; i < n; i++)
                {
                    int prev = (i + n - 1) % n, next = (i + 1) % n;
                    bool kin = ec[prev] < 0, kout = ec[i] < 0;
                    int v = idx[i];
                    if (!kin && !kout) { core.Add(v); inner[v] = v; continue; }          // on a cut: its own inner point
                    if (kin != kout)
                    {
                        // A cut's corner: its inner point is the cut point UnionBand along the cut.
                        inner[v] = kout ? idx[prev] : idx[next];
                        continue;
                    }
                    double2 p = new double2(mesh.X[v], mesh.Y[v]), pa = new double2(mesh.X[idx[prev]], mesh.Y[idx[prev]]), pb = new double2(mesh.X[idx[next]], mesh.Y[idx[next]]);
                    double2 d0 = math.normalizesafe(p - pa), d1 = math.normalizesafe(pb - p);
                    double2 n0 = new double2(-d0.y, d0.x), n1 = new double2(-d1.y, d1.x);   // the road lies left of every ring
                    double2 bis = math.normalizesafe(n0 + n1, n1);
                    double cosH = math.max(0.5, math.dot(bis, n1));
                    double2 ip = p + bis * (UnionBand / cosH);
                    int iv = mesh.Add(ip.x, ip.y, 1);
                    inner[v] = iv; core.Add(iv);
                }
                for (int i = 0; i < n; i++)
                {
                    if (ec[i] >= 0) continue;
                    int a = idx[i], b = idx[(i + 1) % n], ia = inner[a], ib = inner[b];
                    if (ia < 0 || ib < 0) { banded = false; break; }
                    // kerb a → b, inner b → a (counter-clockwise: the road lies left of the kerb).
                    if (ia == ib) { bandTris.Add(a); bandTris.Add(b); bandTris.Add(ia); continue; }
                    bandTris.Add(a); bandTris.Add(b); bandTris.Add(ib);
                    bandTris.Add(a); bandTris.Add(ib); bandTris.Add(ia);
                }
                coreRings.Add(core.ToArray());
            }
            // The band must not fold (a sharp corner, a narrow part) and the core ring must be simple; else no band (the kerb line less exact).
            if (banded) for (int t = 0; t < bandTris.Count && banded; t += 3) if (TriArea(mesh, bandTris[t], bandTris[t + 1], bandTris[t + 2]) <= 1e-6) banded = false;
            if (Over()) { yield return true; IndexCluster(strips, c); }   // a frame apart: the triangulation
            var tris = new List<int>(bandTris);
            if (banded && !TriangulateParts(mesh, polys, coreRings, tris)) banded = false;
            if (!banded)
            {
                mesh.X.RemoveRange(nKerb, mesh.X.Count - nKerb); mesh.Y.RemoveRange(nKerb, mesh.Y.Count - nKerb);
                mesh.Kind.RemoveRange(nKerb, mesh.Kind.Count - nKerb); mesh.CutOf.RemoveRange(nKerb, mesh.CutOf.Count - nKerb); mesh.CutT.RemoveRange(nKerb, mesh.CutT.Count - nKerb);
                bandTris.Clear(); coreRings.Clear(); tris.Clear();
                foreach (var idx in ringIdx) coreRings.Add(idx);
                // Without the band, triangles reach from kerb to kerb: inside edges split to 2.5 m so the kerb distance (UV0.x) is sampled
                // inside too (else Rally/Road reads the whole width as the ravelled road edge).
                if (!TriangulateParts(mesh, polys, coreRings, tris, UnionBareStep)) { c.Fail = "not triangulated"; yield break; }
            }
            for (int t = 0; t < tris.Count; t += 3) if (TriArea(mesh, tris[t], tris[t + 1], tris[t + 2]) <= 0) { c.Fail = "triangle turned over"; yield break; }
            c.Layer = 0;
            foreach (var u in c.Stretches) c.Layer = math.max(c.Layer, strips[u.Strip].Layer);
            c.Layer += 2;
            if (Over()) { yield return true; IndexCluster(strips, c); }   // a frame apart: heights, UVs, shoulders, overlays
            var wit = WriteUnion(strips, stripOf, c, mesh, tris, ringIdx, ringCut, cuts, banded, zone);
            while (wit.MoveNext()) yield return true;
        }

        /// <summary>Triangulate each part (an outer ring and its holes), flip to Delaunay and split the long inside edges; false when a part does
        /// not clip or its triangles do not cover exactly its area (a ring crossing itself or another).</summary>
        static bool TriangulateParts(UMesh mesh, List<(Path64 outer, List<Path64> holes)> polys, List<int[]> rings, List<int> tris, double step = UnionInnerStep)
        {
            int ri = 0, n0 = mesh.X.Count, t0 = tris.Count;
            foreach (var (outer, holes) in polys)
            {
                var part = new List<int[]>(1 + holes.Count) { rings[ri++] };
                for (int h = 0; h < holes.Count; h++) part.Add(rings[ri++]);
                var pt = new List<int>(part[0].Length * 3);
                bool ok = PolyTriangulator.Triangulate(mesh.X, mesh.Y, part, pt);
                if (ok)
                {
                    double want = 0, got = 0;
                    foreach (var rr in part) want += System.Math.Abs(RingArea(mesh, rr)) * (rr == part[0] ? 1 : -1);
                    for (int t = 0; t < pt.Count; t += 3) { double a = TriArea(mesh, pt[t], pt[t + 1], pt[t + 2]); if (a <= 0) ok = false; got += a; }
                    if (math.abs(got - want) > 0.005 * want + 0.01) ok = false;
                }
                if (!ok)
                {
                    mesh.X.RemoveRange(n0, mesh.X.Count - n0); mesh.Y.RemoveRange(n0, mesh.Y.Count - n0);
                    mesh.Kind.RemoveRange(n0, mesh.Kind.Count - n0); mesh.CutOf.RemoveRange(n0, mesh.CutOf.Count - n0); mesh.CutT.RemoveRange(n0, mesh.CutT.Count - n0);
                    tris.RemoveRange(t0, tris.Count - t0);
                    return false;
                }
                var fixedE = new HashSet<(int, int)>();
                foreach (var rr in part) for (int i = 0; i < rr.Length; i++) fixedE.Add(PolyTriangulator.Edge(rr[i], rr[(i + 1) % rr.Length]));
                int before = mesh.X.Count;
                PolyTriangulator.Delaunay(mesh.X, mesh.Y, pt, fixedE);
                PolyTriangulator.Refine(mesh.X, mesh.Y, pt, fixedE, step, 4000);
                for (int i = before; i < mesh.X.Count; i++) { mesh.Kind.Add(1); mesh.CutOf.Add(-1); mesh.CutT.Add(0); }
                tris.AddRange(pt);
            }
            return true;
        }

        static double RingArea(UMesh m, int[] r)
        {
            double a = 0;
            for (int i = 0; i < r.Length; i++) { int p = r[i], q = r[(i + 1) % r.Length]; a += m.X[p] * m.Y[q] - m.X[q] * m.Y[p]; }
            return a * 0.5;
        }

        static void Collect(PolyPath64 pp, List<(Path64 outer, List<Path64> holes)> polys)
        {
            if (pp.Polygon == null) return;
            if (System.Math.Abs(Clipper.Area(pp.Polygon)) < UnionMinPart * UScale * UScale) return;
            var holes = new List<Path64>();
            for (int i = 0; i < pp.Count; i++)
            {
                var h = pp.Child(i);
                if (System.Math.Abs(Clipper.Area(h.Polygon)) >= UnionMinHole * UScale * UScale)
                {
                    // Rounded noses: the hole opened by UnionNose (a hole is small: cheap); what is left of it (it may part or vanish).
                    var hp = new Path64(h.Polygon); if (Clipper.Area(hp) < 0) hp.Reverse();
                    var opened = Clipper.InflatePaths(Clipper.InflatePaths(new Paths64 { hp }, -UnionNose * UScale, JoinType.Round, EndType.Polygon, 2, 30), UnionNose * UScale, JoinType.Round, EndType.Polygon, 2, 30);
                    foreach (var oh in opened)
                    {
                        if (System.Math.Abs(Clipper.Area(oh)) < UnionMinHole * UScale * UScale) continue;
                        var r = new Path64(oh); if (Clipper.Area(r) > 0) r.Reverse();
                        holes.Add(r);
                    }
                }
                // Islands inside a hole: parts of their own.
                for (int j = 0; j < h.Count; j++) Collect(h.Child(j), polys);
            }
            polys.Add((pp.Polygon, holes));
        }

        /// <summary>A Clipper ring in local metres, counter-clockwise for an outer ring, clockwise for a hole (the road lies left of both).</summary>
        static List<double2> ToRing(Path64 path, bool hole)
        {
            var simple = Clipper.SimplifyPath(path, 5, true);
            if (simple.Count < 3) simple = path;
            var l = new List<double2>(simple.Count);
            foreach (var p in simple) l.Add(new double2(p.X / UScale, p.Y / UScale));
            double area = 0;
            for (int i = 0; i < l.Count; i++) { var a = l[i]; var b = l[(i + 1) % l.Count]; area += a.x * b.y - b.x * a.y; }
            if (area < 0 != hole) l.Reverse();
            return l;
        }

        /// <summary>Find a cut's two edge points on a ring (within 3 cm), set them exactly, drop the points between them (within 1 cm of the cut
        /// line) so the cut is one edge; its index (from the cut's first point on the ring) in <paramref name="at"/>.</summary>
        static bool SnapCut(List<double2> pts, double2 l, double2 r, out int at)
        {
            at = -1;
            int n = pts.Count, il = -1, ir = -1; double dl = 9e-4, dr = 9e-4;
            for (int i = 0; i < n; i++)
            {
                double a = math.distancesq(pts[i], l), b = math.distancesq(pts[i], r);
                if (a < dl) { dl = a; il = i; }
                if (b < dr) { dr = b; ir = i; }
            }
            if (il < 0 || ir < 0 || il == ir) return false;
            pts[il] = l; pts[ir] = r;
            // The cut runs one way round the ring from one point to the other; the other way is the rest of the outline.
            int Steps(int from, int to) => (to - from + n) % n;
            int first = Steps(il, ir) <= Steps(ir, il) ? il : ir, last = first == il ? ir : il;
            int between = Steps(first, last) - 1;
            if (between > 24) return false;
            double2 a0 = pts[first], a1 = pts[last], ab = a1 - a0; double len2 = math.lengthsq(ab);
            for (int k = 1; k <= between; k++)
            {
                var p = pts[(first + k) % n];
                double t = math.dot(p - a0, ab) / len2;
                if (t < -0.01 || t > 1.01 || math.distance(p, a0 + ab * math.saturate(t)) > 0.05) return false;
            }
            for (int k = 0; k < between; k++)
            {
                int rm = (first + 1) % pts.Count;
                pts.RemoveAt(rm);
                if (rm < first) first--;
            }
            at = first;
            return true;
        }

        static double TriArea(UMesh m, int a, int b, int c)
            => ((m.X[b] - m.X[a]) * (m.Y[c] - m.Y[a]) - (m.Y[b] - m.Y[a]) * (m.X[c] - m.X[a])) * 0.5;

        // ---- Heights, UVs, the surface --------------------------------------------------------------------------------------------

        /// <summary>The fitted roads' surface height at p (local metres) and the run that dominates there: per run of the cluster (its stretch
        /// ± 10 m) its graded height at the point's projection + the lift, weighted by exp(inside / 1.5 m) (inside: half width − distance).</summary>
        static float SurfaceY(List<Strip> strips, UCluster c, double2 p, out int dom, out float domS, out float nearHalf) => SurfaceY(strips, c, p, out dom, out domS, out nearHalf, out _);

        /// <summary><see cref="SurfaceY(List{Strip}, UCluster, double2, out int, out float, out float)"/> and the along coordinate (ribbon V)
        /// weighted like the height, so it runs on smoothly where one run's surface gives way to another's.</summary>
        static float SurfaceY(List<Strip> strips, UCluster c, double2 p, out int dom, out float domS, out float nearHalf, out float along)
        {
            double sw = 0, sy = 0, sv = 0, bestW = -1; dom = -1; domS = 0; nearHalf = 1;
            double nearOut = double.MaxValue;
            var best = surfBest; best.Clear();
            const double reach = 14;   // a run further than ~14 m weighs e^-6 and less
            int x0 = (int)math.floor((p.x - reach) / GridCell), x1 = (int)math.floor((p.x + reach) / GridCell);
            int z0 = (int)math.floor((p.y - reach) / GridCell), z1 = (int)math.floor((p.y + reach) / GridCell);
            for (int x = x0; x <= x1; x++)
                for (int z = z0; z <= z1; z++)
                {
                    var cell = SurfCell(strips, x, z);
                    if (cell == null) continue;
                    foreach (var (si, i) in cell)
                    {
                        var smp = strips[si].Smp;
                        double2 a = smp[i].P, ab = smp[i + 1].P - a; double l2 = math.lengthsq(ab);
                        double t = l2 > 1e-12 ? math.saturate(math.dot(p - a, ab) / l2) : 0;
                        double d = math.distancesq(p, a + ab * t);
                        if (best.TryGetValue(si, out var bv) && bv.d <= d) continue;
                        best[si] = (d, math.lerp(smp[i].RoadY, smp[i + 1].RoadY, (float)t), math.lerp(smp[i].S, smp[i + 1].S, (float)t));
                    }
                }
            double svw = 0;
            foreach (var kv in best)
            {
                if (keptOf.ContainsKey(kv.Key) && stretchOf[kv.Key] == null) continue;
                float half = strips[kv.Key].Line.Lanes.Half;
                double inside = half - math.sqrt(kv.Value.d);
                double w = math.exp(math.clamp(inside / 1.5, -30, 30));
                sw += w; sy += w * kv.Value.y; svw += w; sv += w * kv.Value.s * AlongScale(strips[kv.Key].Line.WayLength) / 4f;
                if (w > bestW || w == bestW && kv.Key < dom) { bestW = w; dom = kv.Key; domS = kv.Value.s; }
                if (-inside < nearOut) { nearOut = -inside; nearHalf = half; }
            }
            // A kept driveway's mouth: its own heights, fading out toward the cluster's carriageways (none on them), so the surface ramps
            // from the driveway's cut to the main road's edge as its mouth piece did.
            if (nearOut > 0)
                foreach (var kv in best)
                {
                    if (!keptOf.ContainsKey(kv.Key) || stretchOf[kv.Key] != null) continue;
                    double inside = strips[kv.Key].Line.Lanes.Half - math.sqrt(kv.Value.d);
                    double w = math.exp(math.clamp(inside / 1.5, -30, 30)) * math.saturate(nearOut / 1.5) * 4;
                    sw += w; sy += w * kv.Value.y;
                }
            float lift = RoadConstants.RoadLift + RoadConstants.SurfaceLift(0, 10);
            along = (float)(svw > 0 ? sv / svw : 0);
            return (float)(sw > 0 ? sy / sw : 0) + lift;
        }

        static readonly Dictionary<int, (double d, float y, float s)> surfBest = new Dictionary<int, (double, float, float)>();
        /// <summary>The build grid's cells with only the cluster's segments (within its stretches ± 10 m), filled as they are asked for
        /// (cleared by <see cref="IndexCluster"/>).</summary>
        static readonly Dictionary<long, List<(int, int)>> surfCells = new Dictionary<long, List<(int, int)>>(LongKeys.Comparer);
        static readonly List<(int, int)> noCell = new List<(int, int)>();

        static List<(int, int)> SurfCell(List<Strip> strips, int x, int z)
        {
            long k = GridKey(x, z);
            if (surfCells.TryGetValue(k, out var l)) return l;
            if (!scratchGrid.TryGetValue(k, out var cell)) { surfCells[k] = noCell; return noCell; }
            l = null;
            foreach (var (si, i) in cell)
            {
                var u = stretchOf[si];
                var smp = strips[si].Smp;
                if (u == null)
                {
                    if (!keptOf.TryGetValue(si, out var kr) || smp[i + 1].S < kr.a || smp[i].S > kr.b) continue;
                }
                else if (smp[i + 1].S < u.A - 10 || smp[i].S > u.B + 10) continue;
                (l ??= new List<(int, int)>(8)).Add((si, i));
            }
            surfCells[k] = l ?? noCell;
            return surfCells[k];
        }

        /// <summary>Write the cluster's surface (owner only), its shoulders and overlays, and the kerbs for the carve.</summary>
        static IEnumerator<bool> WriteUnion(List<Strip> strips, int[] stripOf, UCluster c, UMesh mesh, List<int> tris, List<int[]> ringIdx, List<int[]> ringCut, List<UCut> cuts,
            bool banded, System.Func<double2, int> zone)
        {
            if (!Owns(planOwn, c.At)) yield break;   // only the tile that holds it (UnionIt) gets here
            double2 o = c.At;
            int n = mesh.X.Count;
            var ys = new float[n]; var halves = new float[n]; var vs = new float[n]; var codes = new int[n];
            // One marking code for the whole surface (its widest road's line width): UV1.x = half + 16 × code is interpolated across each
            // triangle, and two codes in one triangle give Rally/Road random half widths and codes in between (a mottled, ravelled look).
            int surfCode = 0; float widest = 0;
            foreach (var u in c.Stretches)
            {
                var l = strips[u.Strip].Line;
                if (l.Lanes.Half <= widest) continue;
                widest = l.Lanes.Half; surfCode = RoadMarkings.JunctionCode(JunctionControl.None, RoadMarkings.Wide(KmhOf(l, zone), l.Lanes.Half), false) | l.Style | DeckCode(l, c.At);
            }
            for (int i = 0; i < n; i++)
            {
                if ((i & 127) == 127 && Over()) { yield return true; IndexCluster(strips, c); }   // a frame apart: heights in chunks
                var p = new double2(mesh.X[i], mesh.Y[i]) + o;
                ys[i] = SurfaceY(strips, c, p, out int dom, out float domS, out float nh, out float alongV);
                halves[i] = nh; codes[i] = surfCode;
                if (dom >= 0)
                {
                    var l = strips[dom].Line;
                    vs[i] = alongV;
                    codes[i] = surfCode;
                }
                int k = mesh.CutOf[i];
                if (k >= 0)
                {
                    // On a cut: the ribbon's own cross-section (straight between its edge rows 2 and 3; a joint cut: the runs' in turn).
                    var ct = cuts[k]; double t = mesh.CutT[i] * ct.Len;
                    ys[i] = ct.YAt(t);
                    int mk = ct.MemberAt(t); if (mk < 0) mk = 0;
                    var q = ct.M[mk].rows; var l = strips[ct.M[mk].u.Strip].Line;
                    halves[i] = l.Lanes.Half; vs[i] = q.S * AlongScale(l.WayLength) / 4f;
                    codes[i] = surfCode;
                }
            }
            // Every vertex's distance to the nearest kerb (outline edges that are not cuts), through 4 m cells of the kerb segments.
            var kerbDist = new float[n];
            {
                var cells = new Dictionary<long, List<(double2, double2)>>(LongKeys.Comparer);
                for (int r = 0; r < ringIdx.Count; r++)
                {
                    var ri = ringIdx[r]; var ec = ringCut[r];
                    for (int k = 0; k < ri.Length; k++)
                    {
                        if (ec[k] >= 0) continue;
                        double2 a = new double2(mesh.X[ri[k]], mesh.Y[ri[k]]), b = new double2(mesh.X[ri[(k + 1) % ri.Length]], mesh.Y[ri[(k + 1) % ri.Length]]);
                        double2 lo = math.min(a, b), hi = math.max(a, b);
                        for (int x = (int)math.floor(lo.x / 4); x <= (int)math.floor(hi.x / 4); x++)
                            for (int z = (int)math.floor(lo.y / 4); z <= (int)math.floor(hi.y / 4); z++)
                            {
                                long key = GridKey(x, z);
                                if (!cells.TryGetValue(key, out var l)) cells[key] = l = new List<(double2, double2)>(4);
                                l.Add((a, b));
                            }
                    }
                }
                for (int i = 0; i < n; i++)
                {
                    if ((i & 255) == 255 && Over()) { yield return true; IndexCluster(strips, c); }   // a frame apart
                    // Only as far as the half width matters (UV0.x is capped there).
                    double best = halves[i] + 0.01;
                    int cx = (int)math.floor(mesh.X[i] / 4), cz = (int)math.floor(mesh.Y[i] / 4), rr = (int)math.ceil(best / 4);
                    var p = new double2(mesh.X[i], mesh.Y[i]);
                    for (int x = cx - rr; x <= cx + rr; x++)
                        for (int z = cz - rr; z <= cz + rr; z++)
                        {
                            if (!cells.TryGetValue(GridKey(x, z), out var l)) continue;
                            foreach (var (a, b) in l) best = math.min(best, math.sqrt(PtSeg2(p, a, b)));
                        }
                    kerbDist[i] = (float)best;
                }
            }
            // The kerb's UV0.x: 0 on the kerb, UnionBand on the inner ring and inside; across a cut the distance to its nearer corner.
            float D(int i)
            {
                if (mesh.Kind[i] == 0) return 0;
                if (mesh.Kind[i] == 2) { var q = cuts[mesh.CutOf[i]]; float w = (float)q.Len; return math.min((float)UnionBand, math.min(mesh.CutT[i], 1 - mesh.CutT[i]) * w); }
                // Inside: the metres to the nearest kerb, at most the road's half width (Rally/Road reads half − UV0.x from the centre: past
                // the half width it would turn back toward the line). Exact on the band's inner ring (1 m); where the band could not be built,
                // the triangles from the kerb inward interpolate it, so the kerb line lands within centimetres of its place, not smeared.
                return math.min(kerbDist[i], halves[i]);
            }
            bool paved = false;
            foreach (var u in c.Stretches) paved |= strips[u.Strip].Line.Paved;
            var poly = new JPoly { At = c.At, Paved = paved, V0 = jvN, T0 = jtN };
            void V(double2 p, float y, float d, float v, float half, int code)
            {
                jv.Room(jvN + 1);
                jv[jvN++] = new JVert { P = p, Y = y, Uv = new float2(d, v), Uv1 = new float2(half + 16 * code, -1), Uv2 = new float2(-99, 0) };
            }
            void T(int a, int b, int cc)   // counter-clockwise in (E, N): written clockwise (Unity's front face)
            {
                jt.Room(jtN + 3);
                jt[jtN++] = a; jt[jtN++] = cc; jt[jtN++] = b;
            }
            int v0 = jvN;
            for (int i = 0; i < n; i++) V(new double2(mesh.X[i], mesh.Y[i]) + o, ys[i], D(i), vs[i], halves[i], codes[i]);
            for (int t = 0; t < tris.Count; t += 3) T(v0 + tris[t], v0 + tris[t + 1], v0 + tris[t + 2]);
            // Shoulder and skirt rings along every kerb (from cut to cut, or round a ring with no cut): outward from the road (right of the
            // ring), the ribbon's own rows at a cut's corners; into a hole no further than 0.45 of its width there.
            float lift = RoadConstants.SurfaceLift(0, 10) - RoadConstants.SurfaceLift(10 + RoadConstants.ShoulderOf(10), 10);
            var kerbP = new List<double2[]>(); var kerbY = new List<float[]>();
            for (int r = 0; r < ringIdx.Count; r++)
            {
                var idx = ringIdx[r]; var ec = ringCut[r]; int m = idx.Length;
                bool hole = r > 0 && IsHoleRing(mesh, idx);
                // Chains of kerb edges: start after a cut edge (or anywhere when there is none).
                int start = -1;
                for (int i = 0; i < m; i++) if (ec[(i + m - 1) % m] >= 0 && ec[i] < 0) { start = i; break; }
                bool closed = start < 0;
                if (closed) { bool anyCut = false; foreach (var e in ec) anyCut |= e >= 0; if (anyCut) continue; start = 0; }
                int i0 = start;
                while (true)
                {
                    var chain = new List<int>();
                    int i = i0;
                    chain.Add(i);
                    do { i = (i + 1) % m; chain.Add(i); } while (ec[(i + m - 1) % m] < 0 && ec[i] < 0 && i != i0 && !(closed && i == i0));
                    if (closed && chain[chain.Count - 1] != i0) chain.Add(i0);
                    WriteShoulders(strips, c, mesh, idx, chain, ec, cuts, ys, halves, vs, codes, hole, closed, lift, v0, V, T, kerbP, kerbY, o);
                    if (closed) break;
                    // Next chain: after the next cut edge.
                    int j = i; int guard = 0;
                    while (ec[j] >= 0 && guard++ < m) j = (j + 1) % m;
                    if (j == start || guard >= m) break;
                    i0 = j;
                    if (i0 == start) break;
                }
            }
            poly.KerbP = kerbP.ToArray(); poly.KerbY = kerbY.ToArray();
            poly.VN = jvN - poly.V0; poly.TN = jtN - poly.T0;
            c.Base = poly;
            if (Over()) { yield return true; IndexCluster(strips, c); }   // a frame apart: the overlays
            IndexBase(poly);
            // The carve flattens the terrain along kerbs and road bands, the nearest one's profile winning: across the merged surface lines every
            // CarveSpacing m (their inside parts, every 5 m at the surface's height) are kerb lines too, so no terrain shows through it.
            {
                var extra = new List<double2[]>(); var extraY = new List<float[]>();
                double2 lo = new double2(double.MaxValue), hi = new double2(double.MinValue);
                for (int i = 0; i < n; i++) { lo = math.min(lo, new double2(mesh.X[i], mesh.Y[i])); hi = math.max(hi, new double2(mesh.X[i], mesh.Y[i])); }
                var edges = new List<(double ax, double ay, double bx, double by)>();
                foreach (var ri in ringIdx)
                    for (int k = 0; k < ri.Length; k++) edges.Add((mesh.X[ri[k]], mesh.Y[ri[k]], mesh.X[ri[(k + 1) % ri.Length]], mesh.Y[ri[(k + 1) % ri.Length]]));
                for (double yl = lo.y + CarveSpacing * 0.5; yl < hi.y; yl += CarveSpacing)
                {
                    if (Over()) { yield return true; IndexCluster(strips, c); IndexBase(poly); }   // a frame apart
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
                        int m = (int)math.ceil((x1 - x0) / 5);
                        var pts = new List<double2>(m + 1); var hy = new List<float>(m + 1);
                        for (int j = 0; j <= m; j++)
                        {
                            var pw = new double2(math.lerp(x0, x1, (double)j / m), yl) + o;
                            if (!OnBase(pw, out float yb)) continue;
                            pts.Add(pw); hy.Add(yb);
                        }
                        if (pts.Count >= 2) { extra.Add(pts.ToArray()); extraY.Add(hy.ToArray()); }
                    }
                }
                if (extra.Count > 0)
                {
                    var kp2 = new List<double2[]>(poly.KerbP); kp2.AddRange(extra); poly.KerbP = kp2.ToArray();
                    var ky2 = new List<float[]>(poly.KerbY); ky2.AddRange(extraY); poly.KerbY = ky2.ToArray();
                }
            }
            // Lowest rank first (class, then the longer way, then the lower id: RoadJunctions.Outranks), each one layer over the last.
            var marked = new List<UStretch>();
            foreach (var u in c.Stretches) { var line = strips[u.Strip].Line; if (u.Through && line.Paved && RoadConstants.IsTwoLane(line.Lanes.Half)) marked.Add(u); }
            marked.Sort((x, y) => { var lx = strips[x.Strip].Line; var ly = strips[y.Strip].Line; return lx == ly ? 0 : RoadJunctions.Outranks(lx, ly) ? 1 : RoadJunctions.Outranks(ly, lx) ? -1 : x.Strip.CompareTo(y.Strip); });
            c.MarkedRank.Clear(); for (int k = 0; k < marked.Count; k++) c.MarkedRank[marked[k].Strip] = k;
            for (int k = 0; k < marked.Count; k++)
            {
                int before = c.Overlays.Count;
                ThroughOverlay(strips, c, marked[k], zone);
                while (c.OverlayLayer.Count < c.Overlays.Count) c.OverlayLayer.Add(1 + math.min(k, 5));
                if (Over()) { yield return true; IndexCluster(strips, c); IndexBase(poly); }
            }
            foreach (var n2 in c.Nodes) GiveWays(strips, stripOf, c, n2, zone);
            while (c.OverlayLayer.Count < c.Overlays.Count) c.OverlayLayer.Add(2 + math.min(marked.Count, 5));
        }

        static bool IsHoleRing(UMesh m, int[] idx)
        {
            double a = 0;
            for (int i = 0; i < idx.Length; i++) { int p = idx[i], q = idx[(i + 1) % idx.Length]; a += m.X[p] * m.Y[q] - m.X[q] * m.Y[p]; }
            return a < 0;
        }

        /// <summary>One kerb chain's shoulder and skirt (4 vertices per kerb point as the junction polygons: kerb, shoulder, skirt; the kerb
        /// vertex is the surface's own).</summary>
        static void WriteShoulders(List<Strip> strips, UCluster c, UMesh mesh, int[] idx, List<int> chain, int[] ec, List<UCut> cuts, float[] ys, float[] halves, float[] vs,
            int[] codes, bool hole, bool closed, float lift, int v0, System.Action<double2, float, float, float, float, int> V, System.Action<int, int, int> T,
            List<double2[]> kerbP, List<float[]> kerbY, double2 o)
        {
            int m = idx.Length, cn = chain.Count;
            var kp = new double2[cn]; var ky = new float[cn];
            var shP = new double2[cn]; var skP = new double2[cn]; var shY = new float[cn]; var skY = new float[cn]; var shW = new float[cn]; var fixedEnd = new bool[cn];
            int first = jvN;
            for (int k = 0; k < cn; k++)
            {
                int ri = chain[k], vi = idx[ri];
                double2 p = new double2(mesh.X[vi], mesh.Y[vi]);
                kp[k] = p + o; ky[k] = ys[vi];
                double2 pa = new double2(mesh.X[idx[(ri + m - 1) % m]], mesh.Y[idx[(ri + m - 1) % m]]), pb = new double2(mesh.X[idx[(ri + 1) % m]], mesh.Y[idx[(ri + 1) % m]]);
                double2 d0 = math.normalizesafe(p - pa), d1 = math.normalizesafe(pb - p);
                // Outward: right of the ring (the road lies left).
                double2 n0 = new double2(d0.y, -d0.x), n1 = new double2(d1.y, -d1.x);
                bool endA = !closed && k == 0, endB = !closed && k == cn - 1;
                if (endA) n0 = n1; if (endB) n1 = n0;
                double2 bis = math.normalizesafe(n0 + n1, n1);
                double cosH = math.max(0.5, math.dot(bis, n1));
                float half = halves[vi], sh = RoadConstants.ShoulderOf(half);
                double reachSh = sh / cosH, reachSk = (sh + SkirtOut) / cosH;
                if (hole)
                {
                    double room = HoleRoom(mesh, idx, ri, p, bis);
                    reachSh = math.min(reachSh, room * 0.45); reachSk = math.min(reachSk, room * 0.45 + 0.01);
                }
                double2 psh = p + bis * reachSh, psk = p + bis * reachSk;
                float ysh = ys[vi] - lift, ysk = ysh - SkirtDrop;
                // At a cut's corner: the ribbon's shoulder and skirt rows there.
                int cutEdge = endA ? ec[(ri + m - 1) % m] : endB ? ec[ri] : -1;
                if (cutEdge >= 0)
                {
                    var q = cuts[cutEdge]; bool atL = math.distancesq(p, q.L) < 1e-10;
                    var (osh, oysh, osk, oysk) = q.Outer(atL);
                    psh = osh - o; psk = osk - o; ysh = oysh; ysk = oysk;
                }
                shP[k] = psh; skP[k] = psk; shY[k] = ysh; skY[k] = ysk; shW[k] = sh; fixedEnd[k] = cutEdge >= 0;
            }
            // A ring point whose shoulder would cross its neighbour's (a tight notch, a short concave run) is pulled toward its kerb (halved, up
            // to four times; then the quad is left out) so no shoulder or skirt quad turns over.
            for (int pass = 0; pass < 4; pass++)
            {
                bool folded = false;
                for (int k = 0; k + 1 < cn; k++)
                {
                    double2 ka = new double2(mesh.X[idx[chain[k]]], mesh.Y[idx[chain[k]]]), kb = new double2(mesh.X[idx[chain[k + 1]]], mesh.Y[idx[chain[k + 1]]]);
                    if (Orient(ka, shP[k + 1], kb) > 1e-6 && Orient(ka, shP[k], shP[k + 1]) > 1e-6 && Orient(shP[k], skP[k + 1], shP[k + 1]) > 1e-6 && Orient(shP[k], skP[k], skP[k + 1]) > 1e-6) continue;
                    folded = true;
                    for (int e = k; e <= k + 1; e++)
                    {
                        if (fixedEnd[e]) continue;
                        double2 kq = new double2(mesh.X[idx[chain[e]]], mesh.Y[idx[chain[e]]]);
                        shP[e] = kq + (shP[e] - kq) * 0.5; skP[e] = kq + (skP[e] - kq) * 0.5;
                    }
                }
                if (!folded) break;
            }
            for (int k = 0; k < cn; k++)
            {
                int vi = idx[chain[k]];
                V(shP[k] + o, shY[k], -shW[k], vs[vi], halves[vi], codes[vi]);
                V(skP[k] + o, skY[k], -shW[k] - SkirtOut, vs[vi], halves[vi], codes[vi]);
            }
            for (int k = 0; k + 1 < cn; k++)
            {
                int ka = v0 + idx[chain[k]], kb = v0 + idx[chain[k + 1]];
                int sa = first + 2 * k, sb = first + 2 * (k + 1), xa = sa + 1, xb = sb + 1;
                // The road lies left of the chain: kerb → shoulder → skirt to the right (a quad still folded after the relaxing is left out).
                double2 pka = new double2(mesh.X[idx[chain[k]]], mesh.Y[idx[chain[k]]]), pkb = new double2(mesh.X[idx[chain[k + 1]]], mesh.Y[idx[chain[k + 1]]]);
                if (Orient(shP[k], shP[k + 1], pkb) > 1e-6 && Orient(shP[k], pkb, pka) > 1e-6) { T(sa, sb, kb); T(sa, kb, ka); }
                if (Orient(skP[k], skP[k + 1], shP[k + 1]) > 1e-6 && Orient(skP[k], shP[k + 1], shP[k]) > 1e-6) { T(xa, xb, sb); T(xa, sb, sa); }
            }
            kerbP.Add(kp); kerbY.Add(ky);
        }

        static double Orient(double2 a, double2 b, double2 c) => (b.x - a.x) * (c.y - a.y) - (b.y - a.y) * (c.x - a.x);

        /// <summary>How far a ray from a hole's kerb point into the hole runs before it meets the hole's other side.</summary>
        static double HoleRoom(UMesh m, int[] idx, int ri, double2 p, double2 dir)
        {
            double best = 50;
            int n = idx.Length;
            for (int i = 0; i < n; i++)
            {
                if (i == ri || (i + 1) % n == ri) continue;
                double2 a = new double2(m.X[idx[i]], m.Y[idx[i]]), b = new double2(m.X[idx[(i + 1) % n]], m.Y[idx[(i + 1) % n]]);
                if (RayHit(p, dir * 100, a, b, out double t) && t * 100 > 1e-3) best = math.min(best, t * 100);
            }
            return best;
        }

        // ---- Overlays ---------------------------------------------------------------------------------------------------------------

        /// <summary>The cluster surface's carriageway triangles (not its shoulders) by 2 m cell, for the overlays' lookups.</summary>
        static readonly Dictionary<long, List<int>> baseGrid = new Dictionary<long, List<int>>(LongKeys.Comparer);
        static readonly Stack<List<int>> basePool = new Stack<List<int>>();
        const double BaseCell = 2;

        static void IndexBase(JPoly poly)
        {
            foreach (var l in baseGrid.Values) { l.Clear(); basePool.Push(l); }
            baseGrid.Clear();
            for (int t = 0; t + 2 < poly.TN; t += 3)
            {
                ref var a = ref jv[jt[poly.T0 + t]]; ref var b = ref jv[jt[poly.T0 + t + 1]]; ref var d = ref jv[jt[poly.T0 + t + 2]];
                if (a.Uv.x < 0 || b.Uv.x < 0 || d.Uv.x < 0) continue;   // shoulder and skirt
                double2 lo = math.min(a.P, math.min(b.P, d.P)), hi = math.max(a.P, math.max(b.P, d.P));
                for (int x = (int)math.floor(lo.x / BaseCell); x <= (int)math.floor(hi.x / BaseCell); x++)
                    for (int z = (int)math.floor(lo.y / BaseCell); z <= (int)math.floor(hi.y / BaseCell); z++)
                    {
                        long k = GridKey(x, z);
                        if (!baseGrid.TryGetValue(k, out var l)) baseGrid[k] = l = basePool.Count > 0 ? basePool.Pop() : new List<int>(4);
                        l.Add(poly.T0 + t);
                    }
            }
        }

        /// <summary>The surface's height at a point on its carriageway (false outside it).</summary>
        static bool OnBase(double2 p, out float y)
        {
            y = 0;
            if (!baseGrid.TryGetValue(GridKey((int)math.floor(p.x / BaseCell), (int)math.floor(p.y / BaseCell)), out var l)) return false;
            foreach (var t in l)
            {
                ref var a = ref jv[jt[t]]; ref var b = ref jv[jt[t + 1]]; ref var d = ref jv[jt[t + 2]];
                double2 v0 = b.P - a.P, v1 = d.P - a.P, v2 = p - a.P;
                double den = v0.x * v1.y - v1.x * v0.y;
                if (math.abs(den) < 1e-12) continue;
                double w1 = (v2.x * v1.y - v1.x * v2.y) / den, w2 = (v0.x * v2.y - v2.x * v0.y) / den;
                if (w1 >= -1e-9 && w2 >= -1e-9 && w1 + w2 <= 1 + 1e-9) { y = (float)(a.Y * (1 - w1 - w2) + b.Y * w1 + d.Y * w2); return true; }
            }
            return false;
        }

        static bool OnBase(double2 p) => OnBase(p, out _);

        /// <summary>
        /// The markings over a cluster's surface (overlays one layer up, <see cref="DecalLift"/> over it): each through run's carriageway
        /// from cut to cut with the ribbon's own UVs (its centre and edge lines run on; the edge line dashed — solid past an access — where the
        /// surface goes on past its edge for 3 m: a side road, a slip road), and the give-way / stop quads of the side arms that give way
        /// (<see cref="GiveWays"/>); written by <see cref="WriteUnion"/>.
        /// </summary>
        static void ThroughOverlay(List<Strip> strips, UCluster c, UStretch u, System.Func<double2, int> zone)
        {
            var st = strips[u.Strip]; var line = st.Line; var smp = st.Smp;
            float half = line.Lanes.Half, along = AlongScale(line.WayLength);
            int kmh = KmhOf(line, zone);
            bool oneway = line.Oneway != 0 || line.Roundabout, wide = RoadMarkings.Wide(kmh, half);
            int Code(float s)
            {
                int seg = math.max(0, SegmentAt(smp, s));
                bool shortSight = smp[seg].ShortSight || smp[math.min(seg + 1, smp.Count - 1)].ShortSight;
                return RoadMarkings.RibbonCode(RoadMarkings.Centre(kmh, shortSight, oneway), wide) | line.Style;
            }
            // The stations: every 0.5 m (to find the mouths), written at the samples, every DecalStep and at the mouths' ends.
            var probe = new List<float>();
            for (float s = u.A; s < u.B; s += 1f) probe.Add(s);
            probe.Add(u.B);
            // Per side: the surface goes on past the edge (at 0.6 m and 3 m out) — a mouth; its mode by the run found there.
            var mouthL = new bool[probe.Count]; var mouthR = new bool[probe.Count]; var modeL = new int[probe.Count]; var modeR = new int[probe.Count];
            for (int i = 0; i < probe.Count; i++)
            {
                var (l, r) = EdgesAt(st, probe[i]);
                double2 out_ = math.normalizesafe(l - r);
                for (int side = 0; side < 2; side++)
                {
                    double2 e = side == 0 ? l : r, dir = side == 0 ? out_ : -out_;
                    // Paved past the edge: no edge line there (the surface goes on: another carriageway, a paved gap), except across a road
                    // that meets this one at an angle — dashed for a public road, solid past an access (N302 §7.1).
                    bool m = OnBase(e + dir * 0.6);
                    int mode = 0;
                    if (m)
                    {
                        var q = e + dir * 3.0;
                        var cand = scratchCand; cand.Clear();
                        ClusterDist(strips, q, q, u, o2 => { cand.Add(o2); return true; }, true, 0);
                        double2 own = TangentAt(st, probe[i]);
                        foreach (var o2 in cand)
                        {
                            var os = strips[o2.Strip];
                            if (SegToStretch(os, o2, q, q) > 0) continue;
                            // A run alongside: no line, unless it joins this one at a node of the cluster (a merge: dashed to the nose).
                            bool alongside = math.abs(math.dot(own, NearestTangent(os, q))) > GapCos;
                            if (alongside && !MergesInto(o2.Strip, u.Strip, c)) continue;
                            // Two marked carriageways side by side, one merging into the other: one dashed line between them, the
                            // higher-ranked one's (the other draws none on that side).
                            if (alongside && c.MarkedRank.TryGetValue(o2.Strip, out int ro) && c.MarkedRank.TryGetValue(u.Strip, out int ru) && ro > ru) continue;
                            mode = math.max(mode, RoadMarkings.IsAccess(os.Line.Kind) ? 2 : 1);
                        }
                    }
                    if (side == 0) { mouthL[i] = m; modeL[i] = mode; } else { mouthR[i] = m; modeR[i] = mode; }
                }
            }
            var spansL = Spans(probe, mouthL, modeL); var spansR = Spans(probe, mouthR, modeR);
            var rows = new List<float>();
            float last = float.NegativeInfinity;
            void Put(float s) { if (s >= u.A - 1e-4f && s <= u.B + 1e-4f) rows.Add(s); }
            Put(u.A); Put(u.B);
            foreach (var q in smp) Put(q.S);
            for (float s = u.A; s < u.B; s += DecalStep) Put(s);
            foreach (var (cc, h, _) in spansL) { Put(cc - h); Put(cc + h); }
            foreach (var (cc, h, _) in spansR) { Put(cc - h); Put(cc + h); }
            rows.Sort();
            var poly = new JPoly { At = c.At, Paved = true, V0 = jvN, T0 = jtN, Decal = true };
            int prev = -1, prevCode = -1;
            float lastL = -1, lastR = -1;
            void Row(float s, int code)
            {
                var q = RowsAtS(st, s);
                float v = s * along / 4f;
                float mL = SpanValue(spansL, s, ref lastL), mR = SpanValue(spansR, s, ref lastR);
                var uv1 = new float2(half + 16 * code, q.Inside); var uv2 = new float2(mL, mR);
                int l0 = jvN;
                for (int k = 0; k < 3; k++)
                {
                    double2 p = k == 0 ? q.RowP[2] : k == 2 ? q.RowP[3] : (q.RowP[2] + q.RowP[3]) * 0.5;
                    float y = (OnBase(p, out float yb) ? yb : math.lerp(q.RowY[2], q.RowY[3], k * 0.5f)) + DecalLift;
                    jv.Room(jvN + 1);
                    jv[jvN++] = new JVert { P = p, Y = y, Uv = new float2(k * 0.5f, v), Uv1 = uv1, Uv2 = uv2 };
                }
                if (prev >= 0)
                    for (int k = 0; k < 2; k++)
                    {
                        // Columns in row order (2 → 3), triangles as the ribbon's quads (IndexBuffer.Quad: Unity's front face).
                        jt.Room(jtN + 6);
                        jt[jtN++] = prev + k; jt[jtN++] = prev + k + 1; jt[jtN++] = l0 + k;
                        jt[jtN++] = prev + k + 1; jt[jtN++] = l0 + k + 1; jt[jtN++] = l0 + k;
                    }
                prev = l0;
            }
            foreach (var s in rows)
            {
                if (s - last < 0.05f) continue;
                int code = Code(s);
                if (prev >= 0 && code != prevCode) { prev = -1; Row(last, code); }   // one code per quad: the station again
                Row(s, code);
                prevCode = code; last = s;
            }
            poly.VN = jvN - poly.V0; poly.TN = jtN - poly.T0;
            if (poly.TN > 0) c.Overlays.Add(poly);
        }

        static readonly HashSet<UStretch> scratchCand = new HashSet<UStretch>();

        /// <summary>Run <paramref name="side"/> merges into run <paramref name="main"/> at a node of the cluster (a slip road: its mouth is a merge).</summary>
        static bool MergesInto(int side, int main, UCluster c)
        {
            foreach (var n in c.Nodes)
            {
                if (n.Mouths != null)
                    foreach (var m in n.Mouths)
                    {
                        if (!m.Merge || m.Strip != side) continue;
                        foreach (var (si, _, _, _) in m.EdgeOnly) if (si == main) return true;
                    }
                // A taper piece (no mouths): the side arm leaves a through arm of the main run at under 32°.
                foreach (var sa in n.J.Arms)
                {
                    if (sa.Through || mergeStripOf(sa) != side) continue;
                    foreach (var ta in n.J.Arms)
                        if (ta.Through && mergeStripOf(ta) == main && math.dot(sa.Dir, ta.Dir) > MergeCos) return true;
                }
            }
            return false;
        }

        /// <summary>The build's strip per line (set by <see cref="UnionIt"/> for <see cref="MergesInto"/>).</summary>
        static int[] mergeStrips;
        static int mergeStripOf(JunctionArm a) => mergeStrips != null && a.Line < mergeStrips.Length ? mergeStrips[a.Line] : -1;

        /// <summary>The run's direction at its segment nearest p.</summary>
        static double2 NearestTangent(Strip o, double2 p)
        {
            var s = o.Smp; double best = double.MaxValue; double2 t = new double2(1, 0);
            for (int i = 0; i + 1 < s.Count; i++)
            {
                double d = PtSeg2(p, s[i].P, s[i + 1].P);
                if (d < best) { best = d; t = math.normalizesafe(s[i + 1].P - s[i].P, t); }
            }
            return t;
        }

        /// <summary>Runs of mouth probes as (centre, half length, mode) spans along S.</summary>
        static List<(float c, float h, int mode)> Spans(List<float> s, bool[] on, int[] mode)
        {
            var l = new List<(float, float, int)>();
            int i = 0;
            while (i < s.Count)
            {
                if (!on[i]) { i++; continue; }
                int j = i; int md = mode[i];
                while (j + 1 < s.Count && on[j + 1]) { j++; md = math.max(md, mode[j]); }
                float a = s[math.max(0, i - 1)] * 0.5f + s[i] * 0.5f, b = s[math.min(s.Count - 1, j + 1)] * 0.5f + s[j] * 0.5f;
                if (b - a >= 1f) l.Add(((a + b) * 0.5f, (b - a) * 0.5f, md));
                i = j + 1;
            }
            return l;
        }

        /// <summary>UV2 of a side at S: (S − centre) / half length of the nearest span + its mode (as <see cref="NearestMouth"/>; past a span a
        /// far value with the last one's sign).</summary>
        static float SpanValue(List<(float c, float h, int mode)> spans, float s, ref float lastSign)
        {
            if (spans.Count == 0) return NoMouth;
            int k = 0;
            for (int i = 1; i < spans.Count; i++) if (math.abs(spans[i].c - s) < math.abs(spans[k].c - s)) k = i;
            var (c, h, mode) = spans[k];
            float m = (s - c) / h;
            if (math.abs(m) > 1.05f) m = 60f * lastSign; else lastSign = m < 0 ? -1 : 1;
            return m + MouthModeStep * mode;
        }

        /// <summary>The give-way or stop quads of a member node's side arms (as <see cref="PieceDecals"/>: 0.6 m inside the kerbs, from 0.85 m before
        /// the main road's edge line to the arm's cut, at most 25 m), on the merged surface.</summary>
        static void GiveWays(List<Strip> strips, int[] stripOf, UCluster c, NodePlan node, System.Func<double2, int> zone)
        {
            var j = node.J;
            int ta = -1, tb = -1;
            for (int k = 0; k < j.Arms.Count; k++) if (j.Arms[k].Through) { if (ta < 0) ta = k; else tb = k; }
            if (ta < 0 || tb < 0) return;
            double2 tdir = math.normalizesafe(j.Arms[tb].Dir - j.Arms[ta].Dir);
            float halfM = math.max(j.Arms[ta].Half, j.Arms[tb].Half);
            bool ring = strips[stripOf[j.Arms[ta].Line]].Line.Roundabout;
            for (int k = 0; k < j.Arms.Count; k++)
            {
                var a = j.Arms[k];
                if (a.Through) continue;
                int si = stripOf[a.Line];
                if (si < 0) continue;
                UStretch us = null;
                foreach (var u in c.Stretches) if (u.Strip == si) us = u;
                if (us == null) continue;
                var line = strips[si].Line; float halfS = line.Lanes.Half;
                // The main road's direction where this arm meets it (as GiveWayQuad: its nearest segment there, a ring curves).
                double2 tdirA = tdir; double bestD = double.MaxValue;
                foreach (int tk in new[] { ta, tb })
                {
                    int ts = stripOf[j.Arms[tk].Line];
                    if (ts < 0) continue;
                    var tsm = strips[ts].Smp; var near = j.P + a.Dir * halfM;
                    for (int i = 0; i + 1 < tsm.Count; i++)
                    {
                        double d2 = SegDist2(near, tsm[i].P, tsm[i + 1].P);
                        if (d2 < bestD) { bestD = d2; tdirA = math.normalizesafe(tsm[i + 1].P - tsm[i].P); }
                    }
                }
                double2 o = a.Dir, nOut = new double2(-tdirA.y, tdirA.x);
                if (math.dot(nOut, o) < 0) nOut = -nOut;
                double sinT = math.dot(o, nOut);
                if (sinT < math.sqrt(1 - MergeCos * MergeCos)) continue;
                // A cluster's joining way (cut where it meets the next node's piece, PlanMembers): inside the cluster, no line.
                if (node.CutAt != null && node.CutAt[k] > 0) continue;
                var ctl = NodeControl?.Invoke(j.Key, a) ?? JunctionControl.Auto;
                if (ctl == JunctionControl.Auto) ctl = RoadMarkings.Control(line.Kind, line.Paved, RoadConstants.IsTwoLane(halfS), ring);
                int one = line.Oneway * (a.Forward ? 1 : -1);
                if (one > 0 || ctl != JunctionControl.GiveWay && ctl != JunctionControl.Stop) continue;
                bool fullWidth = one < 0 || !RoadConstants.IsTwoLane(halfS);
                int code = RoadMarkings.JunctionCode(ctl, RoadMarkings.Wide(KmhOf(line, zone), halfS), fullWidth);
                double2 xe = j.P + o * (halfM / sinT);
                double2 nL = new double2(-o.y, o.x), tx = math.dot(tdirA, nL) > 0 ? tdirA : -tdirA;
                var uv1 = new float2(halfS + 16 * code, -1);
                float xw = (float)((halfS - 0.6f) / sinT);
                // To the arm's cut (or 25 m along it).
                float reach = a.Forward ? us.B - a.S : a.S - us.A;
                float gEnd = (float)math.min(25, math.max(1.75f, reach * sinT - halfM + RoadConstants.EdgeInset(halfM)) - 0.05f);
                var q = new JPoly { At = c.At, Paved = line.Paved, V0 = jvN, T0 = jtN, Decal = true };
                var gs = new List<float> { 0.85f };
                int steps = math.max(1, (int)math.ceil((gEnd - 0.85f) / DecalStep));
                for (int st = 1; st <= steps; st++) gs.Add(math.lerp(0.85f, gEnd, (float)st / steps));
                bool ccw = (tx.x * o.y - tx.y * o.x) > 0;
                for (int gi = 0; gi < gs.Count; gi++)
                {
                    float g = gs[gi];
                    foreach (var x in new[] { -xw, 0f, xw })
                    {
                        var p = xe + o * ((g - RoadConstants.EdgeInset(halfM)) / sinT) + tx * x;
                        jv.Room(jvN + 1);
                        float yb = OnBase(p, out float yo) ? yo : SurfaceY(strips, c, p, out _, out _, out _);
                        jv[jvN++] = new JVert { P = p, Y = yb + DecalLift, Uv = new float2(halfS, 0), Uv1 = uv1, Uv2 = new float2(g, x) };
                    }
                    if (gi > 0) QuadGrid(q.V0 + 3 * (gi - 1), ccw);
                }
                q.VN = jvN - q.V0; q.TN = jtN - q.T0;
                if (q.TN > 0) c.Overlays.Add(q);
            }
        }

        // ---- Writing --------------------------------------------------------------------------------------------------------------------

        /// <summary>A merged cluster's surface (the car's ground, <see cref="Emit"/>) and its overlays one layer up, by the anchor's tile.</summary>
        static void EmitUnion(UCluster c, Bounds25833? own, Utm33 origin, ref Blocks<Vertex> verts, ref int nv, IndexBuffer tarmac, IndexBuffer gravel)
        {
            if (c.Base == null) return;
            Emit(c.Base, c.Layer, own, origin, ref verts, ref nv, tarmac, gravel, UnionTag);
            for (int k = 0; k < c.Overlays.Count; k++) Emit(c.Overlays[k], c.Layer + c.OverlayLayer[k], own, origin, ref verts, ref nv, tarmac, gravel, OverlayTag);
        }

        // ---- Applying -----------------------------------------------------------------------------------------------------------------

        /// <summary>The cluster's box (its stretches ± 5 m, grown by 15 m): paved gaps outside it are not looked at.</summary>
        static (double2 lo, double2 hi) ClusterBox(List<Strip> strips, UCluster c)
        {
            double2 lo = new double2(double.MaxValue), hi = new double2(double.MinValue);
            foreach (var u in c.Stretches)
                foreach (var q0 in strips[u.Strip].Smp) if (q0.S >= u.A - 5 && q0.S <= u.B + 5) { lo = math.min(lo, q0.P); hi = math.max(hi, q0.P); }
            return (lo - 15, hi + 15);
        }

        /// <summary>The point lies between two of the cluster's runs, within their stretches (<see cref="Beside"/> both).</summary>
        static bool GapEndInside(List<Strip> strips, UCluster c, double2 pt)
        {
            var cand = new HashSet<UStretch>();
            ClusterDist(strips, pt, pt, null, u => { cand.Add(u); return true; }, true, GapPave);
            int near = 0;
            foreach (var u in cand) if (Beside(strips[u.Strip], u, pt)) near++;
            return near >= 2;
        }

        /// <summary>Segment a–b crosses the line through l and r (extended by GapPave past them): its parameter along a–b.</summary>
        static bool LineCross(double2 a, double2 b, double2 l, double2 r, out double t)
        {
            t = 0;
            double2 d = math.normalizesafe(r - l);
            return Cross(a, b, l - d * GapPave, r + d * GapPave, out t);
        }

        /// <summary>The paved gaps wholly between two of the cluster's runs within their stretches (<see cref="UCluster.Gaps"/>).</summary>
        static void FindGaps(List<Strip> strips, UCluster c, List<GapQuad> gaps)
        {
            if (gaps == null || c.Gaps != null) return;
            c.Gaps = new List<int>();
            double2 lo = new double2(double.MaxValue), hi = new double2(double.MinValue);
            foreach (var u in c.Stretches)
                foreach (var q0 in strips[u.Strip].Smp) if (q0.S >= u.A - 5 && q0.S <= u.B + 5) { lo = math.min(lo, q0.P); hi = math.max(hi, q0.P); }
            lo -= 15; hi += 15;
            for (int i = 0; i < gaps.Count; i++)
            {
                var q = gaps[i];
                if (math.any(q.A0 < lo) || math.any(q.A0 > hi)) continue;
                // Wholly between two of the cluster's runs, within their stretches: the outline paves it (one across a cut stays).
                bool inside = true;
                foreach (var pt in new[] { (q.A0 + q.B0) * 0.5, (q.A1 + q.B1) * 0.5 })
                {
                    int near = 0;
                    var cand = new HashSet<UStretch>();
                    ClusterDist(strips, pt, pt, null, u => { cand.Add(u); return true; }, true, GapPave);
                    foreach (var u in cand) if (Beside(strips[u.Strip], u, pt)) near++;
                    if (near < 2) { inside = false; break; }
                }
                if (inside) c.Gaps.Add(i);
            }
        }

        /// <summary>Take out what the merged surface replaces: the stretches' ribbons (each ends at its cut's cross-section), the paved gaps
        /// whose middle lies on it; the member nodes' polygons are left unwritten (<see cref="NodePlan.InUnion"/>).</summary>
        static void Apply(List<Strip> strips, UCluster c, List<GapQuad> gaps)
        {
            IndexCluster(strips, c);
            foreach (var u in c.Stretches)
            {
                var st = strips[u.Strip];
                Undraw(st.Drawn, u.A, u.B);
                if (u.CutA && !u.EndCutA) (st.Cuts ??= new List<Cut>()).Add(new Cut { S = u.A, R = 0, End = u.RowsA });
                if (u.CutB && !u.EndCutB) (st.Cuts ??= new List<Cut>()).Add(new Cut { S = u.B, R = 0, End = u.RowsB });
            }
            if (gaps == null) return;
            if (c.Gaps == null) FindGaps(strips, c, gaps);
            // A paved gap across a cut (one end between the cluster's runs, the other beyond): trimmed to the cut's line, so it meets the
            // surface there instead of lying on it.
            var gone = new HashSet<int>(c.Gaps);
            var (glo, ghi) = ClusterBox(strips, c);
            for (int i = 0; i < gaps.Count; i++)
            {
                if (gone.Contains(i)) continue;
                var q = gaps[i];
                if (math.any(q.A0 < glo) || math.any(q.A0 > ghi)) continue;
                bool in0 = GapEndInside(strips, c, (q.A0 + q.B0) * 0.5), in1 = GapEndInside(strips, c, (q.A1 + q.B1) * 0.5);
                if (in0 == in1) continue;
                foreach (var (l, r, _, _) in c.CutsOut)
                {
                    if (!LineCross(q.A0, q.A1, l, r, out double ta) || !LineCross(q.B0, q.B1, l, r, out double tb)) continue;
                    if (in1)
                    {
                        q.A1 = math.lerp(q.A0, q.A1, ta); q.YA1 = math.lerp(q.YA0, q.YA1, (float)ta);
                        q.B1 = math.lerp(q.B0, q.B1, tb); q.YB1 = math.lerp(q.YB0, q.YB1, (float)tb); q.V1 = math.lerp(q.V0, q.V1, (float)ta);
                    }
                    else
                    {
                        q.A0 = math.lerp(q.A0, q.A1, ta); q.YA0 = math.lerp(q.YA0, q.YA1, (float)ta);
                        q.B0 = math.lerp(q.B0, q.B1, tb); q.YB0 = math.lerp(q.YB0, q.YB1, (float)tb); q.V0 = math.lerp(q.V0, q.V1, (float)ta);
                    }
                    gaps[i] = q;
                    break;
                }
            }
        }
    }
}
