using System.Collections.Generic;
using System.Runtime.InteropServices;
using Rally.Core;
using Rally.World;
using Unity.Collections;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;

namespace Rally.Roads
{
    /// <summary>
    /// The road surface mesh (port of stage.js buildRibbon as roads.js buildRoadMeshes uses it): six rows per
    /// station — skirt, shoulder, carriageway edge, carriageway edge, shoulder, skirt — and short skirts sloping
    /// off both shoulders so the road reads as a solid ribbon. Every row height is the car's own ground there (what
    /// TileWorld.HeightAt answers on the road: the graded road height + ROAD_LIFT + RoadConstants.SurfaceLift), so the
    /// drawn road and the wheel contact are one surface, straight across the carriageway. It used to sample the carved height grid instead, which is the 8 m coarse grid when a tile's
    /// roads arrive before its 1 m tiles: the ribbon then sat up to metres off the road the car drove on and the
    /// finer terrain cut through it in steps.
    /// UVs: u = −1 at the left skirt, 0..1 across the carriageway, 2 at the right skirt (markings in the
    /// material by u), v = the along coordinate / 4 (<see cref="AlongScale"/>); UV1.x = the carriageway half width (Rally/Road draws markings on two-lane
    /// asphalt only); UV1.y how far inside a road tunnel (<see cref="Tunnels.InsideWeight"/>: lamp light, not the sun);
    /// UV2 the junction mouths on the −normal / +normal side (<see cref="NoMouth"/> when none). Sub-mesh 0 is tarmac, 1 gravel.
    /// <para><b>Joins</b> (2026-11-22, "the streets are still badly joined"): two runs that end at the same point (two OSM ways
    /// end to end, or one way's material change) share their end cross-section: both are cut square to the bisector of
    /// their two directions (a mitre), so the ribbons, the edge lines and the centre line meet with no wedge in a bend.
    /// The centre dashes are centred on every way end (<see cref="AlongScale"/>, <see cref="DashShift"/>), so they run on
    /// across every join and every tile border. Where a side road meets a road that outranks it (its samples
    /// <see cref="RoadSample.Covered"/> there), its ribbon ends on the main road's carriageway edge, flared to a corner
    /// radius (<see cref="MouthRadius"/>); the main road's edge line is broken and its shoulder left out across the mouth
    /// (UV2, Rally/Road), so the two surfaces never overlap. It used to run on 0–5 m into the main road, both ribbons
    /// coplanar (z-fight), the side road's lines over the main road's and the main road's edge line across the mouth.</para>
    /// <para><b>Junctions</b> (2026-11-23, plan_20261122_smooth_crossings P1): side roads are found from the OSM nodes the runs share
    /// (<see cref="RoadJunctions"/>), not from Covered and the grading order: at a Priority node the through pair is drawn unbroken
    /// and every other arm ends on its carriageway edge with a second station on its shoulder line; the main road's shoulder and
    /// skirt are left out exactly between the side road's corners (<see cref="PlanJunctions"/>). Fallback nodes keep the mouths
    /// from Covered and the shader's <see cref="MouthKeep"/> taper.</para>
    /// </summary>
    public static partial class RibbonMesh
    {
        /// <summary>Half-open ownership test: a point on a border belongs to the tile east / north of it.</summary>
        public static bool Owns(Bounds25833? own, double2 p) => !own.HasValue || (p.x >= own.Value.MinE && p.x < own.Value.MaxE && p.y >= own.Value.MinN && p.y < own.Value.MaxN);

        public const int Rows = 6;
        /// <summary>Skirts run SkirtOut beyond the shoulder edge and SkirtDrop down: buried in the terrain that meets the edge
        /// (RoadConstants.CarveLift), they show only where a coarse terrain ring sags, as an earth-coloured embankment face
        /// rather than the vertical wall and shadow line they used to draw.</summary>
        public const float SkirtDrop = 0.55f, SkirtOut = 0.5f;
        /// <summary>Rally/Road's centre line: a 3 m dash every <see cref="DashPeriod"/> m of the along coordinate, centred on
        /// its multiples (the shader shifts by <see cref="DashShift"/>), so a dash sits on every way end whichever way it runs.</summary>
        public const float DashPeriod = 12f, DashShift = 1.5f;
        /// <summary>UV2 where no mouth is near (the shader breaks the edge line where |UV2| &lt; 1).</summary>
        public const float NoMouth = 99f;

        /// <summary>
        /// Rally/Road leaves out a road's shoulder and skirt <paramref name="e"/> m past its carriageway edge where |UV2| is under
        /// this: the mouth narrows with the side road's kerb fillet (1 − √(e(2r − e)) / half length, bounded for r 3–10 m), so
        /// no notch of bare ground opens at the corners.
        /// </summary>
        public static float MouthKeep(float e) => 1f - 0.36f * math.sqrt(math.clamp(e, 0f, 1.6f));

        /// <summary>Along-coordinate metres per metre of a way: a whole number of dash periods over its length, so each of its
        /// ends sits on a dash centre and the dashes run on across a join to the next way (also one drawn by another tile).</summary>
        public static float AlongScale(float wayLength) => wayLength > 0.5f ? DashPeriod * math.max(1f, math.round(wayLength / DashPeriod)) / wayLength : 1f;

        /// <summary>The kerb radius where a side road of this kind meets a road that outranks it (by the side road's class).</summary>
        public static float MouthRadius(string kind)
        {
            switch (RoadGraph.ClassOf(kind))
            {
                case 0: case 1: return 10f;
                case 2: case 3: return 8f;
                case 5: return 3f;
                default: return 5f;
            }
        }

        [StructLayout(LayoutKind.Sequential)]
        struct Vertex { public float3 Pos; public float3 Normal; public float2 UV; public float2 UV1; public float2 UV2; public float2 UV3; }

        /// <summary>A cross-section of a strip: its rows lie along <see cref="N"/> (× <see cref="Scale"/> at a mitre), or at <see cref="Rows"/> on a mouth.</summary>
        struct Station
        {
            public double2 P, N; public float Y, S, Inside, Scale, Flare;
            /// <summary>Cross slope (RoadSample.Bank): the rows gain RoadConstants.BankHeight for their offset along <see cref="N"/>.</summary>
            public float B;
            public double2[] RowP; public float[] RowY;
            /// <summary>Near a mouth: no row past the main road's edge (the line through <see cref="EdgeP"/>, <see cref="EdgeIn"/> pointing into
            /// the main road); a row that would be is slid back along <see cref="Into"/> (the run's way into the main road) onto it.</summary>
            public bool Clip; public double2 EdgeP, EdgeIn, Into;
        }

        /// <summary>One run's stations, its drawn stretches (along S) and the mouths other runs open in its edges.</summary>
        sealed class Strip
        {
            public RoadPolyline Line; public List<RoadSample> Smp; public double2[] N; public float[] Scale;
            /// <summary>Covered: <see cref="RoadSample.Covered"/>, or a way end on a road that outranks it (<see cref="EndsOnOtherRoads"/>).</summary>
            public bool[] Cov;
            public List<(float a, float b)> Drawn = new List<(float, float)>();
            public List<Cut> Cuts;
            /// <summary>Mouths in its edges: centre and half length along S, side, and the edge line's mode across it (0 broken, 1 dashed 2/2,
            /// 2 solid: N302 §7.1).</summary>
            public List<(float c, float h, int side, int mode)> Mouths;
            /// <summary>On a main road at a junction (<see cref="JunctionKind.Priority"/>): the stations at the side roads' corners, and
            /// the stretches (along S) where its shoulder and skirt on that side are left out (the side road's surface is there).</summary>
            public List<Station> Inserts;
            public List<(float a, float b, int side)> Gaps;
            /// <summary>Its depth layer (<see cref="AssignLayers"/>), and per sample: another run's carriageway or shoulder comes within reach.</summary>
            public float Layer;
            /// <summary>At a joint with a run of another width (<see cref="Mitres"/>): the half width both meet at (their mean), at the start / end;
            /// the carriageway and shoulder taper to it over <see cref="WidthTaper"/> m instead of stepping. NaN: none.</summary>
            public float TaperStart = float.NaN, TaperEnd = float.NaN;
            public List<(int seg, int o, int oseg)> Near;
            /// <summary>… and those of runs that lie lower (more than <see cref="SkirtLevel"/>) there: <see cref="OffLowerLanes"/>. Null: none.</summary>
            public List<(int seg, int o, int oseg)> Lower;
            /// <summary>The samples' positions and graded heights (copies, for the hot loops).</summary>
            public double2[] P; public float[] Y;
            /// <summary>Its first / last sample is a road's blind end (<see cref="MarkBlindEnds"/>).</summary>
            public bool BlindStart, BlindEnd;
            /// <summary>A tunnel goes on from this end, this way's own or another's.</summary>
            public bool TubeStart, TubeEnd;
        }

        /// <summary>
        /// Where two roads' surfaces lie on each other (a dual carriageway drawn 10.5 m wide each, a slip road, a road beside another, an old
        /// mouth), Rally/Road orders them by a layer (UV3.x: a depth bias of <see cref="LayerStep"/> per step, positions unchanged), so the
        /// higher one is drawn whole and nothing flickers (<see cref="AssignLayers"/>): 3 per level (the run; + 1 by its heading,
        /// <see cref="SawLayer"/>; its junction polygons + 2).
        /// </summary>
        public const int MaxLevel = 7;

        /// <summary>The depth bias of one layer in normalised device depth (Rally/Road): two steps of a 24-bit depth buffer. At most
        /// <see cref="MaxLevel"/> levels (the top one's bias, 23 steps, is what a far road gains over what stands just in front of it: ~0.9 m at 300 m
        /// with a 24-bit buffer).</summary>
        public const float LayerStep = 2.5e-7f;

        /// <summary>
        /// Each run's layer (<see cref="Strip.Layer"/>). Two runs whose drawn carriageways and shoulders come within reach of each other (segments
        /// in one grid cell, at most 1 m apart in height) are ordered: by class (the higher on top), then a road that is a side arm at a
        /// junction under one that is not, then by id; each run goes one level over the highest of the runs below it that it touches (few
        /// levels: a run that touches nothing stays at 0). Also lists per run the other runs' segments near enough that one of its shoulders
        /// may lie on their carriageway (<see cref="Strip.Near"/>). After the junctions are planned (what is drawn is known).
        /// </summary>
        static void AssignLayers(List<Strip> strips, SegCells grid, HashSet<int> sideArms)
        {
            var near = scratchNear; near.Clear(); scratchBeside.Clear();
            if (clsOf.Length < strips.Count) clsOf = new int[strips.Count * 2];
            for (int i = 0; i < strips.Count; i++) clsOf[i] = math.clamp((int)RoadGraph.ClassOf(strips[i].Line.Kind), 0, 5);
            // A cell's entries come run by run (Grid adds them so): only pairs of two runs are tried.
            foreach (var cell in grid.Values)
            {
                if (cell.Count < 2 || cell[0].strip == cell[cell.Count - 1].strip) continue;
                for (int a = 0; a < cell.Count; a++)
                {
                    var (sa, ia) = cell[a]; var A = strips[sa];
                    int b = a + 1;
                    while (b < cell.Count && cell[b].strip == sa) b++;
                    if (b == cell.Count) break;
                    double2 a0 = A.P[ia], a1 = A.P[ia + 1], alo = math.min(a0, a1), ahi = math.max(a0, a1);
                    float ay = A.Y[ia] + A.Y[ia + 1];
                    bool aDrawn = SegDrawn(A, ia);
                    for (; b < cell.Count; b++)
                    {
                        var (sb, ib) = cell[b];
                        var B = strips[sb];
                        double2 b0 = B.P[ib], b1 = B.P[ib + 1];
                        float shA = RoadConstants.ShoulderOf(A.Line.Lanes.Half), shB = RoadConstants.ShoulderOf(B.Line.Lanes.Half), shMax = math.max(shA, shB);
                        double reach = A.Line.Lanes.Half + B.Line.Lanes.Half + math.max(shA + shB, GapPave);
                        if (math.any(math.min(b0, b1) > ahi + reach) || math.any(math.max(b0, b1) < alo - reach)) continue;
                        // A pair lies in several cells: tried once, in the first one both reach.
                        double2 first = math.floor(math.max(alo - GridRoom(A), math.min(b0, b1) - GridRoom(B)) / GridCell);
                        if (GridKey((int)first.x, (int)first.y) != cell.Key) continue;
                        float up = (ay - (B.Y[ib] + B.Y[ib + 1])) * 0.5f; double d2 = -1;
                        if (math.abs(up) > SkirtLevel)
                        {
                            bool atEnd = up > 0 ? ia == 0 || ia + 2 == A.P.Length : ib == 0 || ib + 2 == B.P.Length;   // a rounded end reaches farther than the sides
                            double reachD = A.Line.Lanes.Half + B.Line.Lanes.Half + (up > 0 ? shA : shB) + (atEnd ? EndReach + EndRamp : SkirtOut) + LaneClear; d2 = SegSegDist2(a0, a1, b0, b1);
                            if (d2 <= reachD * reachD) { if (up > 0) (A.Lower ??= new List<(int, int, int)>(8)).Add((ia, sb, ib)); else (B.Lower ??= new List<(int, int, int)>(8)).Add((ib, sa, ia)); }
                            if (math.abs(up) > 1f) continue;
                        }
                        if (d2 < 0) d2 = SegSegDist2(a0, a1, b0, b1);
                        if (d2 > reach * reach) continue;
                        // Two runs side by side with a narrow strip between their carriageways (GapPaving): noted per pair of runs.
                        double reachG = A.Line.Lanes.Half + B.Line.Lanes.Half + GapPave;
                        if (d2 <= reachG * reachG && sa != sb && math.abs(math.dot(math.normalizesafe(a1 - a0), math.normalizesafe(b1 - b0))) > GapCos && !EndToEnd(A, B))
                            scratchBeside.Add(sa < sb ? ((long)sa << 32) | (uint)sb : ((long)sb << 32) | (uint)sa);
                        // Either segment may have a shoulder on the other's carriageway (CoverDepth looks only there).
                        double reachS = A.Line.Lanes.Half + B.Line.Lanes.Half + shMax;
                        if (d2 <= reachS * reachS && !EndToEnd(A, B))
                        {
                            (A.Near ??= new List<(int, int, int)>(8)).Add((ia, sb, ib));
                            (B.Near ??= new List<(int, int, int)>(8)).Add((ib, sa, ia));
                        }
                        // Ordered when their carriageways and a shoulder's width overlap (a capsule test: a side road cut at a junction
                        // polygon would touch its main road through its round end with both shoulders counted, and every such link adds a level).
                        double reachL = A.Line.Lanes.Half + B.Line.Lanes.Half + shMax + 0.5;
                        if (d2 <= reachL * reachL && aDrawn && SegDrawn(B, ib))
                            near.Add(sa < sb ? ((long)sa << 32) | (uint)sb : ((long)sb << 32) | (uint)sa);
                    }
                }
            }
            foreach (var st in strips)
            {
                st.Near?.Sort(nearOrder); st.Lower?.Sort(nearOrder);
            }
            var adj = scratchAdj; adj.Clear();
            foreach (var key in near)
            {
                int x = (int)(key >> 32), y = (int)(key & 0xffffffff);
                if (!adj.TryGetValue(x, out var lx)) adj[x] = lx = new List<int>(4);
                if (!adj.TryGetValue(y, out var ly)) adj[y] = ly = new List<int>(4);
                lx.Add(y); ly.Add(x);
            }
            // Lowest first: each run one level over the highest it touches among those already placed.
            int Rank(int s) => (5 - clsOf[s]) * 2 + (sideArms.Contains(s) ? 0 : 1);
            var order = new int[strips.Count];
            for (int i = 0; i < order.Length; i++) order[i] = i;
            System.Array.Sort(order, (x, y) =>
            {
                int c = Rank(x).CompareTo(Rank(y));
                if (c != 0) return c;
                c = strips[x].Line.Id.CompareTo(strips[y].Line.Id);
                return c != 0 ? c : x.CompareTo(y);
            });
            var level = new int[strips.Count];
            var placed = new bool[strips.Count];
            foreach (var si in order)
            {
                // Over every touching run of a lower rank; among those of its own rank only a level none of them has (a colour, not a
                // chain: streets of one class touching one after another would climb a level each).
                int lv = 0, rank = Rank(si); long same = 0;
                if (adj.TryGetValue(si, out var l))
                    foreach (var o in l)
                    {
                        if (!placed[o]) continue;
                        if (Rank(o) < rank) lv = math.max(lv, level[o] + 1); else same |= 1L << level[o];
                    }
                while ((same & (1L << lv)) != 0 && lv < MaxLevel) lv++;
                level[si] = math.min(lv, MaxLevel); placed[si] = true;
                strips[si].Layer = 3 * level[si];
            }
        }

        /// <summary>Two runs of one road joined end to end (a joint, mitred; their widths may step, RoadConstants.SameRoad): neither's shoulder is
        /// left out on the other's carriageway (at a bend the inner shoulder lies in the other's capsule but on its own side of the mitre).</summary>
        static bool EndToEnd(Strip a, Strip b)
        {
            if (!RoadConstants.SameRoad(a.Line.Lanes.Half, b.Line.Lanes.Half)) return false;
            int na = a.P.Length - 1, nb = b.P.Length - 1;
            for (int ea = 0; ea < 2; ea++)
                for (int eb = 0; eb < 2; eb++)
                {
                    double2 pa = ea == 0 ? a.P[0] : a.P[na], pb = eb == 0 ? b.P[0] : b.P[nb];
                    if (math.distancesq(pa, pb) > 1e-4) continue;
                    double2 da = math.normalizesafe(ea == 0 ? a.P[1] - a.P[0] : a.P[na - 1] - a.P[na]);
                    double2 db = math.normalizesafe(eb == 0 ? b.P[1] - b.P[0] : b.P[nb - 1] - b.P[nb]);
                    if (math.dot(da, db) < -0.5) return true;   // they go on from each other within 60°
                }
            return false;
        }

        /// <summary>Some of the segment is drawn (a cut may lie inside it).</summary>
        static bool SegDrawn(Strip st, int i)
        {
            float a = st.Smp[i].S, b = st.Smp[i + 1].S;
            foreach (var (x, y) in st.Drawn) if (y > a + 0.01f && x < b - 0.01f) return true;
            return false;
        }

        static readonly HashSet<long> scratchNear = new HashSet<long>(LongKeys.Comparer);
        static readonly System.Comparison<(int seg, int o, int oseg)> nearOrder = (x, y) => x.seg != y.seg ? x.seg.CompareTo(y.seg) : x.o != y.o ? x.o.CompareTo(y.o) : x.oseg.CompareTo(y.oseg);
        static int[] clsOf = new int[256];
        static readonly Dictionary<int, List<int>> scratchAdj = new Dictionary<int, List<int>>();

        /// <summary>Squared distance between segments a0–a1 and b0–b1.</summary>
        static double SegSegDist2(double2 a0, double2 a1, double2 b0, double2 b1)
        {
            if (Cross(a0, a1, b0, b1, out _)) return 0;
            return math.min(math.min(PtSeg2(a0, b0, b1), PtSeg2(a1, b0, b1)), math.min(PtSeg2(b0, a0, a1), PtSeg2(b1, a0, a1)));
        }

        static double PtSeg2(double2 p, double2 a, double2 b)
        {
            double2 ab = b - a; double l2 = math.lengthsq(ab);
            double t = l2 > 1e-12 ? math.saturate(math.dot(p - a, ab) / l2) : 0;
            return math.distancesq(p, a + ab * t);
        }
        /// <summary>The along-the-road part of the layer: by the way's heading (one half-plane of directions + 1), so a way lying on itself
        /// (out and back) differs by one where its two legs overlap.</summary>
        static float SawLayer(double2 n) => math.dot(n, new double2(0.8, -0.6)) > 0 ? 1 : 0;

        /// <summary>Where a side road's ribbon ends: its end station (S) on the main road's carriageway edge, flared to the kerb radius
        /// (the old mouths of Fallback nodes), or square at a junction's cut (R = 0: the junction polygon goes on from there).</summary>
        sealed class Cut
        {
            public float S, R; public Station End; public bool CoveredAfter; public double2 EdgeIn, Into;
        }

        /// <summary>Diagnostics (the editor's join survey): every Build's junction table, with the tile it was built for and its runs.</summary>
        public static System.Action<Bounds25833?, List<RoadJunction>, List<RoadPolyline>> JunctionsBuilt;

        /// <summary>
        /// Build one mesh for a tile's runs, in metres relative to <paramref name="origin"/>. A tile's runs reach TilePad into
        /// its neighbours (grading and carving need that context), so with <paramref name="own"/> only the segments whose
        /// middle lies inside the tile itself (half-open) are drawn: every stretch of road by exactly one tile. Two tiles used to
        /// draw the same 120 m at every border, from different meshes with V restarting at each run: z-fighting dashes.
        /// The joins and mouths are worked out from the runs alone, so the two tiles at a border build the same ones: mouths at the
        /// junctions of <see cref="RoadJunctions"/> first (<see cref="PlanJunctions"/>), the old <see cref="Mouths"/> from
        /// <see cref="RoadSample.Covered"/> for the rest.
        /// </summary>
        public static Mesh Build(List<RoadPolyline> lines, Utm33 origin, Bounds25833? own = null, System.Func<double2, int> zoneKmh = null,
            List<Rally.Geo.RoadArea> areas = null, System.Func<Utm33, float> ground = null, List<LineArea> lineAreas = null)
        {
            var bp = Plan(lines, own, zoneKmh);
            bp.Areas = areas; bp.Ground = ground; bp.Lines = lineAreas;
            return MakeMesh(bp, origin, own);
        }

        /// <summary>
        /// <see cref="Build"/> in steps of about <see cref="StepMs"/>, a frame apart (the caller yields between MoveNext calls): planning (strips,
        /// the junction table, node by node: fillets and polygons), then the mesh (run by run, then the junction polygons and the upload);
        /// <paramref name="done"/> gets the mesh (null when empty). The same mesh as <see cref="Build"/>. Each build has its own scratch (polygons,
        /// walks, grid, vertex buffers), swapped in for its steps, so builds may interleave (the overlay queue does). A town tile's build was
        /// one 70 ms frame, then two of ~55 ms.
        /// </summary>
        public static System.Collections.IEnumerator BuildSteps(List<RoadPolyline> lines, Utm33 origin, Bounds25833? own, System.Func<double2, int> zoneKmh, System.Action<Mesh> done,
            List<Rally.Geo.RoadArea> areas = null, System.Func<Utm33, float> ground = null, List<LineArea> lineAreas = null)
        {
            // NEAR (phones): one build at a time, so one scratch grows instead of several at once (the start's heap peak). A build whose
            // caller stopped stepping it (its tile dropped) no longer holds the others back after 3 frames.
            while (MaxActiveBuilds > 0 && activeBuilds >= MaxActiveBuilds && UnityEngine.Time.frameCount - lastBuildStep < 3) yield return null;
            if (MaxActiveBuilds > 0 && activeBuilds >= MaxActiveBuilds) activeBuilds = 0;   // the others were abandoned
            activeBuilds++;
            // The build's own scratch (the polygons, the walks, the grid, the vertex buffers): another build may run between two steps.
            var mine = scratchPool.Count > 0 ? scratchPool.Pop() : Scratch.Fresh();
            var bp = new Box<BuildPlan>(); var bm = new Box<Mesh>();
            var plan = PlanIt(lines, own, zoneKmh, bp);
            var make = (IEnumerator<bool>)null;
            for (;;)
            {
                lastBuildStep = UnityEngine.Time.frameCount;
                var theirs = Scratch.Capture(); mine.Restore();
                double budget = stepBudget; stepBudget = StepMs; stepWatch.Restart();
                bool more;
                try
                {
                    more = plan.MoveNext();
                    if (!more)
                    {
                        if (make == null) { bp.Value.Areas = areas; bp.Value.Ground = ground; bp.Value.Lines = lineAreas; }   // the paved areas (RibbonMesh.Areas)
                        make ??= MakeMeshIt(bp.Value, origin, own, bm);
                        more = make.MoveNext();
                    }
                }
                finally { stepBudget = budget; mine = Scratch.Capture(); theirs.Restore(); }
                if (!more) break;
                yield return null;
            }
            activeBuilds = System.Math.Max(0, activeBuilds - 1);
            if (scratchPool.Count < KeepScratch) scratchPool.Push(mine);   // its walks and grid (the large blocks are given back)
            LastJunctionSurfaces = mine.Surfaces;
            var mesh = bm.Value; if (!LetGo) { done(mesh); yield break; }
            bp.Value = null; bm.Value = null; plan = null; make = null; mine = null;   // the strips and all that was planned: a finished iterator keeps its locals
            done(mesh);
        }

        /// <summary>The longest a <see cref="BuildSteps"/> step runs before it yields (ms of planning nodes or writing runs; one node or run
        /// over it finishes first).</summary>
        public static double StepMs = 10;
        /// <summary>A/B: <c>&amp;mem=0</c> in a link leaves a finished build to whoever holds it, as before 2026-12-28.</summary>
        public static bool LetGo = true;
        static double stepBudget = double.PositiveInfinity;
        static readonly System.Diagnostics.Stopwatch stepWatch = new System.Diagnostics.Stopwatch();
        /// <summary>A path's or bed's share of the build, for the log.</summary>
        static void LineTook(System.Diagnostics.Stopwatch w) { double ms = w.Elapsed.TotalMilliseconds; LastLineMs += ms; LastLineMaxMs = System.Math.Max(LastLineMaxMs, ms); }

        static bool Over() => stepWatch.Elapsed.TotalMilliseconds > stepBudget;

        sealed class Box<T> { public T Value; }

        /// <summary>A scratch array in blocks outside the managed heap, given back after each build (<see cref="Free"/>). Kept from build to build in managed blocks of 200 kB they were 30 MB of central
        /// Oslo's 190 in use, and for a block of that size the web heap grows several times over when it is in pieces (2026-12-28, tasks/plan_20261227_phone_memory.md).</summary>
        internal sealed class Blocks<T> where T : unmanaged
        {
            const int Bits = 12, Size = 1 << Bits;
            readonly List<NativeArray<T>> blocks = new List<NativeArray<T>>();
#if UNITY_EDITOR
            public ref T this[int i] => ref blocks[i >> Bits].AsSpan()[i & (Size - 1)];
#else
            // Straight to the value: through the list and a span, checked twice, the road surfaces took 8 % longer (2026-12-31). The editor and its tests keep the checks.
            System.IntPtr[] at = new System.IntPtr[8];
            public unsafe ref T this[int i] => ref ((T*)at[i >> Bits])[i & (Size - 1)];
#endif
            /// <summary>Room for <paramref name="n"/> values.</summary>
            public void Room(int n) { while (blocks.Count << Bits < n) More(); }
            unsafe void More()
            {
                var b = new NativeArray<T>(Size, Allocator.Persistent, NativeArrayOptions.UninitializedMemory);
#if !UNITY_EDITOR
                if (blocks.Count == at.Length) System.Array.Resize(ref at, at.Length * 2);
                at[blocks.Count] = (System.IntPtr)Unity.Collections.LowLevel.Unsafe.NativeArrayUnsafeUtility.GetUnsafePtr(b);
#endif
                blocks.Add(b);
            }
            /// <summary>The first <paramref name="n"/> values, block by block: (block, where it starts, how many).</summary>
            public IEnumerable<(NativeArray<T> block, int at, int count)> Parts(int n) { for (int b = 0, at = 0; at < n; b++, at += Size) yield return (blocks[b], at, math.min(Size, n - at)); }
            public void Free() { foreach (var b in blocks) b.Dispose(); blocks.Clear(); }
#if !UNITY_EDITOR
            /// <summary>A build whose tile was dropped half-way is never finished: its blocks go when the collector finds it (the editor's own thread for this may not free them).</summary>
            ~Blocks() => Free();
#endif
        }

        /// <summary>The look-ups between builds that hold on to the last one: its strips with every point of the tile's roads (<see cref="stripBoxes"/>), its cells and ground heights. Each build empties them
        /// when it needs them; the last tile's stayed for the whole drive (2026-12-28).
        /// Only where one build runs at a time (phones): another one's would go too.</summary>
        static void ForgetLookups()
        {
            stripBoxes.Clear(); surfCells.Clear(); latticeGround.Clear(); latticeMean.Clear(); runEnds.Clear(); armNodes.Clear();
            if (!Application.isEditor) { LastUnionRings.Clear(); LastUnionCuts.Clear(); LastUnionWhy.Clear(); }   // the editor's surveys read them
        }

        /// <summary>A build's scratch: swapped in for each of its steps (<see cref="BuildSteps"/>), so builds may interleave frame by frame.</summary>
        sealed class Scratch
        {
            public Blocks<JVert> Jv; public int JvN; public Blocks<int> Jt; public int JtN; public List<Walk> Walks; public int WalkN; public Bounds25833? Own;
            public SegCells Grid;
            public Blocks<Vertex> Verts; public IndexBuffer Tarmac, Gravel; public List<JunctionPatch> Surfaces; public List<Strip> WStrips; public LowRoads Low; public KerbMap Kerbs;
            public static Scratch Fresh() => new Scratch
            {
                Jv = new Blocks<JVert>(), Jt = new Blocks<int>(), Walks = new List<Walk>(), Grid = new SegCells(),
                Verts = new Blocks<Vertex>(), Tarmac = new IndexBuffer(), Gravel = new IndexBuffer(), Surfaces = new List<JunctionPatch>(),
            };
            public static Scratch Capture() => new Scratch
            {
                Jv = jv, JvN = jvN, Jt = jt, JtN = jtN, Walks = walkPool, WalkN = walkN, Own = planOwn, Grid = scratchGrid,
                Verts = scratchVerts, Tarmac = scratchTarmac, Gravel = scratchGravel, Surfaces = LastJunctionSurfaces, WStrips = wStrips, Low = lowRoads, Kerbs = kerbMap,
            };
            public void Restore()
            {
                jv = Jv; jvN = JvN; jt = Jt; jtN = JtN; walkPool = Walks; walkN = WalkN; planOwn = Own; scratchGrid = Grid;
                scratchVerts = Verts; scratchTarmac = Tarmac; scratchGravel = Gravel; LastJunctionSurfaces = Surfaces; wStrips = WStrips; lowRoads = Low; kerbMap = Kerbs;
            }
        }
        static readonly Stack<Scratch> scratchPool = new Stack<Scratch>();
        /// <summary>Build scratches kept for the next build: 2, none under the phone memory budget (GameController.PhoneBudget.cs).</summary>
        public static int KeepScratch = 2;
        /// <summary>Ribbon builds stepped at once, 0 = no limit (NEAR: 1, GameController.PhoneBudget.cs).</summary>
        public static int MaxActiveBuilds;
        static int activeBuilds, lastBuildStep;

        static BuildPlan Plan(List<RoadPolyline> lines, Bounds25833? own, System.Func<double2, int> zoneKmh)
        {
            var b = new Box<BuildPlan>(); var it = PlanIt(lines, own, zoneKmh, b);
            while (it.MoveNext()) { }
            return b.Value;
        }

        static Mesh MakeMesh(BuildPlan bp, Utm33 origin, Bounds25833? own)
        {
            var b = new Box<Mesh>(); var it = MakeMeshIt(bp, origin, own, b);
            while (it.MoveNext()) { }
            return b.Value;
        }

        /// <summary>What the planning step hands the mesh step.</summary>
        sealed class BuildPlan
        {
            public List<Strip> Strips; public List<NodePlan> Plans; public System.Func<double2, int> Zone; public List<GapQuad> Gaps; public List<UCluster> Unions;
            /// <summary>Car parks and pedestrian squares (<see cref="AreaPoly"/>) and the natural ground under them.</summary>
            public List<Rally.Geo.RoadArea> Areas; public System.Func<Utm33, float> Ground;
            /// <summary>Paths and railway beds (<see cref="LinePoly"/>), drawn by each tile for its own part.</summary>
            public List<LineArea> Lines;
        }

        static IEnumerator<bool> PlanIt(List<RoadPolyline> lines, Bounds25833? own, System.Func<double2, int> zoneKmh, Box<BuildPlan> result)
        {
            var strips = new List<Strip>(lines.Count);
            var stripOf = new int[lines.Count];
            for (int li = 0; li < lines.Count; li++)
            {
                var line = lines[li];
                var s = line.Samples;
                stripOf[li] = -1;
                if (s == null || s.Count < 2) continue;
                stripOf[li] = strips.Count;
                var st = new Strip { Line = line, Smp = s, N = new double2[s.Count], Scale = new float[s.Count], Cov = new bool[s.Count], P = new double2[s.Count], Y = new float[s.Count] };
                for (int i = 0; i < s.Count; i++)
                {
                    st.P[i] = s[i].P; st.Y[i] = s[i].RoadY;
                    double2 prev = s[math.max(0, i - 1)].P, next = s[math.min(s.Count - 1, i + 1)].P;
                    double2 t = math.normalizesafe(next - prev, new double2(1, 0));
                    st.N[i] = new double2(-t.y, t.x); st.Scale[i] = 1; st.Cov[i] = s[i].Covered;
                }
                strips.Add(st);
            }
            var grid = Grid(strips);
            // Junctions from the shared OSM nodes (RoadJunctions): the through pair is mitred, every other arm ends on its edge.
            var junctions = RoadJunctions.Find(lines, own);
            var ends = JunctionEnds(strips, stripOf, junctions, out var pairs);
            Mitres(strips, pairs, ends);
            planOwn = own;
            if (Over()) yield return true;
            var pj = new Box<List<NodePlan>>();
            var pjIt = PlanJunctionsIt(strips, stripOf, junctions, zoneKmh, pj);
            while (pjIt.MoveNext()) yield return true;
            var plans = pj.Value;
            if (Over()) yield return true;
            ends.Clear();
            foreach (var node in plans) EndsAt(strips, stripOf, node.J, ends, null);
            EndsOnOtherRoads(strips, grid, ends);
            foreach (var st in strips)
                for (int i = 0; i + 1 < st.Smp.Count; i++)
                    if (!(st.Cov[i] && st.Cov[i + 1])) AddDrawn(st.Drawn, st.Smp[i].S, st.Smp[i + 1].S);   // inside a junction the major road's ribbon is the surface
            ApplyJunctions(strips, plans);
            Mouths(strips, grid);
            if (Over()) yield return true;   // the layers in a step of their own when the mouths filled this one
            var sideArms = new HashSet<int>();
            foreach (var j in junctions) foreach (var a in j.Arms) if (!a.Through && stripOf[a.Line] >= 0) sideArms.Add(stripOf[a.Line]);
            AssignLayers(strips, Grid(strips, true), sideArms);   // with room round the segments: two roads side by side with a cell border between them share a cell too
            yield return true;   // the paved gaps in a step of their own (the layers and mouths before them fill one)
            var gaps = GapPaving(strips);
            // Junction clusters merged into one surface (RibbonMesh.Union): what they replace is taken out of the runs, plans and gaps.
            var unions = new Box<List<UCluster>>();
            if (UnionJunctions)
            {
                if (Over()) yield return true;
                var uit = UnionIt(strips, stripOf, plans, gaps, zoneKmh, unions);
                while (uit.MoveNext()) yield return true;
            }
            MarkBlindEnds(strips);
            JunctionsBuilt?.Invoke(own, junctions, lines);
            result.Value = new BuildPlan { Strips = strips, Plans = plans, Zone = zoneKmh, Gaps = gaps, Unions = unions.Value };
        }

        static IEnumerator<bool> MakeMeshIt(BuildPlan bp, Utm33 origin, Bounds25833? own, Box<Mesh> result)
        {
            var strips = bp.Strips; var plans = bp.Plans; var zoneKmh = bp.Zone;
            wStrips = strips;
            LastJunctionSurfaces = new List<JunctionPatch>(); lowRoads = LowRoads.Of(strips, origin); kerbMap = null;
            var verts = scratchVerts; int nv = 0;
            IndexBuffer tarmac = scratchTarmac, gravel = scratchGravel;
            tarmac.N = gravel.N = 0; LastStations = LastStationsKept = 0;
            List<Station> stations = scratchStations, extra = scratchExtra;
            var quadsAt = new List<bool>(); var rowsAt = new List<int>();   // for the ends (RibbonMesh.Ends)
            LastRoundEnds = LastFlatEnds = LastEndVerts = 0;
            // Per run, by row: the offset from the centre, its sign, the skirt's extra reach and drop, the surface lift, u.
            float[] rowOff = new float[Rows], rowSign = new float[Rows], rowOut = new float[Rows], rowDrop = new float[Rows], rowLift = new float[Rows], rowU = new float[Rows];
            for (int si = 0; si < strips.Count; si++)
            {
                if (Over()) { scratchVerts = verts; yield return true; verts = scratchVerts; wStrips = strips; }   // a frame apart: run by run
                wSi = si;
                var st = strips[si];
                var line = st.Line; var smp = st.Smp;
                float half = line.Lanes.Half, shoulder = RoadConstants.ShoulderOf(half), along = AlongScale(line.WayLength);
                float tubeWall = RoadConstants.TunnelHalf(half, line.Lanes.Tube) + WallTuck;
                wWall = line.Lanes.Tube.Half > 0f ? tubeWall : float.PositiveInfinity;
                float behind = tubeWall + 5f * RoadGraph.WallFlare;   // a wall that opens out to the next run's (a run every 5 m) is that much further out at its end
                var idx = line.Paved ? tarmac : gravel;
                for (int k = 0; k < Rows; k++)
                {
                    float offset = k <= 2 ? -(k == 2 ? half : half + shoulder) : (k == 3 ? half : half + shoulder);
                    bool skirt = k == 0 || k == 5;
                    rowOff[k] = offset; rowSign[k] = math.sign(offset); rowOut[k] = skirt ? SkirtOut : 0; rowDrop[k] = skirt ? SkirtDrop : 0;
                    rowLift[k] = RoadConstants.SurfaceLift(math.min(math.abs(offset), wWall), half);
                    rowU[k] = k == 0 ? -1 : k == 1 ? -shoulder / (2 * half) : k == 2 ? 0 : k == 3 ? 1 : k == 4 ? 1 + shoulder / (2 * half) : 2;
                }
                // N302 markings (RoadMarkings): the centre line by the limit and the sight, none on one-way roads and rings.
                int kmh = KmhOf(line, zoneKmh);
                bool oneway = line.Oneway != 0 || line.Roundabout, wide = RoadMarkings.Wide(kmh, half);
                Stations(st, stations, extra);
                Folds(stations);
                verts.Room(nv + stations.Count * Rows * 2);
                int seg = 0, prevCode = -1, runAt = nv, nextQuad = -1;
                tN = 0;
                wGround = CloseEnds ? bp.Ground : null;
                quadsAt.Clear(); rowsAt.Clear();
                wNear = 0;
                SortMouths(st);
                lastSignNeg = lastSignPos = -1;   // before the first mouth d < 0
                for (int i = 0; i < stations.Count; i++)
                {
                    var q = stations[i];
                    while (seg + 2 < smp.Count && smp[seg + 1].S <= q.S + 1e-4f) seg++;
                    wSeg = seg;
                    wLeft = wRight = 0f;
                    if (smp[seg].Tunnel && smp[math.min(seg + 1, smp.Count - 1)].Tunnel || q.S <= smp[seg].S + 1e-3f && smp[seg].Tunnel)
                    {
                        // Into the wall it shares with the next tube, or its own; where the two are one room the shoulder is a road's own, and never short of half way to the other road.
                        float2 w = behind;
                        if (line.Walls != null)
                        {
                            int to = math.min(seg + 1, smp.Count - 1); float2 a = line.Walls[seg], b = line.Walls[to]; float ds = smp[to].S - smp[seg].S;
                            float free = math.min(tubeWall, half + shoulder);
                            float2 Reach(float2 wall) => math.min(behind, math.select(wall + TubeWalls.HalfWall, math.max(free, -wall), wall < 0f)); a = Reach(a); b = Reach(b);
                            w = math.min(behind, math.lerp(a, b, ds > 1e-3f ? math.saturate((q.S - smp[seg].S) / ds) : 0f));
                        }
                        wLeft = w.x; wRight = w.y;
                        int on = math.min(seg + 1, smp.Count - 1); float run = smp[on].S - smp[seg].S;
                        wDeep = math.saturate((run > 1e-3f ? math.lerp(smp[seg].Depth, smp[on].Depth, math.saturate((q.S - smp[seg].S) / run)) : smp[seg].Depth) / 5f);
                    }
                    bool shortSight = smp[seg].ShortSight || smp[math.min(seg + 1, smp.Count - 1)].ShortSight;
                    bool onDeck = line.Paved && smp[seg].Bridge && smp[math.min(seg + 1, smp.Count - 1)].Bridge;
                    int code = RoadMarkings.RibbonCode(RoadMarkings.Centre(kmh, shortSight, oneway), wide) | st.Line.Style | (onDeck ? RoadMarkings.DeckBit : 0);
                    // Where the line changes the station is written twice, so each quad has one code (Rally/Road interpolates UV1).
                    int inBase = nv, quad = nextQuad;
                    nextQuad = -1;
                    if (i + 1 < stations.Count)
                    {
                        var p = stations[i + 1];
                        if (IsDrawn(st.Drawn, (p.S + q.S) * 0.5f) && Owns(own, (p.P + q.P) * 0.5)) nextQuad = GapSides(st, (p.S + q.S) * 0.5f);
                    }
                    if (quad < 0 && nextQuad < 0)
                    {
                        // No quad on either side: another tile's part of the run, or inside a junction (half of a town tile's stations). Only the mouths go on.
                        MouthsAt(st, q.S, out _, out _);
                        ThinAdd(-1, -1, -1); prevCode = code; quadsAt.Add(false); rowsAt.Add(-1);
                        continue;
                    }
                    if (i > 0 && code != prevCode) WriteStation(st, q, prevCode, half, along, i, rowOff, rowSign, rowOut, rowDrop, rowLift, rowU, origin, verts, ref nv);
                    int outBase = nv;
                    WriteStation(st, q, code, half, along, i, rowOff, rowSign, rowOut, rowDrop, rowLift, rowU, origin, verts, ref nv);
                    if (i == 0 || code == prevCode) inBase = outBase;
                    ThinAdd(inBase, outBase, quad);
                    prevCode = code;
                    quadsAt.Add(quad >= 0); rowsAt.Add(-1);
                }
                ThinRun(verts, runAt, ref nv, idx, rowsAt, st, stations, OverlapMask(strips, st), origin);
                WriteEnds(st, stations, quadsAt, rowsAt, bp.Areas, origin, ref verts, ref nv, idx);
            }
            int nvRuns = nv;
            wStrips = null; wGround = CloseEnds ? bp.Ground : null;   // the junctions' and car parks' skirts; left set (another tile's build may be between two of its steps, with the same ground)
            EmitGaps(bp.Gaps, bp.Unions, own, origin, ref verts, ref nv, tarmac, gravel);
            // The junction polygons and merged surfaces node by node, a frame apart when a step is full.
            for (int k = 0; k < plans.Count; k++)
            {
                EmitJunction(plans[k], strips, own, origin, ref verts, ref nv, tarmac, gravel);
                if (Over()) { scratchVerts = verts; yield return true; verts = scratchVerts; }
            }
            int nvJunctions = nv;
            var flat = new List<(int a, int b)>();
            if (bp.Unions != null)
                foreach (var u in bp.Unions)
                {
                    int v0 = nv;
                    EmitUnion(u, own, origin, ref verts, ref nv, tarmac, gravel);
                    if (nv > v0) flat.Add((v0, nv));
                    if (Over()) { scratchVerts = verts; yield return true; verts = scratchVerts; }
                }
            // Car parks and pedestrian squares (RibbonMesh.Areas), one by one: written into the scratch, emitted, the scratch given back.
            LastRunVerts = nvRuns; LastJunctionVerts = nvJunctions - nvRuns; LastUnionVerts = nv - nvJunctions;
            LastAreas = LastAreasSkipped = 0; LastAreaMs = LastAreaMaxMs = LastLineMs = LastLineMaxMs = 0; LastAreaVerts = LastLineVerts = 0;
            latticeGround.Clear(); latticeMean.Clear(); stripBoxes.Clear();
            var areaWatch = new System.Diagnostics.Stopwatch();
            SegCells areaGrid = null;   // the runs' ground segments for every area's heights, made at first use
            if (bp.Areas != null)
                foreach (var area in bp.Areas)
                {
                    areaWatch.Restart();
                    int jv0 = jvN, jt0 = jtN;
                    areaGrid ??= TileSegGrid(strips);
                    var ap = AreaPoly(strips, area, own, bp.Ground, out float areaLayer, out string why, areaGrid);
                    if (ap == null) { if (why != null) LastAreasSkipped++; jvN = jv0; jtN = jt0; continue; }
                    ap.NoCars = area.Kind != "parking";   // a pedestrian square: drawn and the car's ground, but closed to cars (learner mode)
                    int v0 = nv;
                    Emit(ap, areaLayer, own, origin, ref verts, ref nv, tarmac, gravel, AreaTag);
                    if (nv > v0) { flat.Add((v0, nv)); LastAreas++; LastAreaVerts += nv - v0; }
                    jvN = jv0; jtN = jt0;
                    double ms = areaWatch.Elapsed.TotalMilliseconds; LastAreaMs += ms; LastAreaMaxMs = System.Math.Max(LastAreaMaxMs, ms);
                    if (Over()) { scratchVerts = verts; yield return true; verts = scratchVerts; }
                }
            // Paths, then railway beds: one polygon per kind and LineSquare × LineSquare square of the tile (each clipped exactly to its square,
            // so a step stays bounded and the squares meet as two tiles do).
            LastLineParts = 0;
            if (bp.Lines != null && bp.Lines.Count > 0 && own.HasValue)
                for (int g = 0; g < 2 * LineSquares * LineSquares; g++)
                {
                    areaWatch.Restart();
                    var ob = own.Value; int sq = g / 2, sx = sq % LineSquares, sz = sq / LineSquares;
                    double w = (ob.MaxE - ob.MinE) / LineSquares, h = (ob.MaxN - ob.MinN) / LineSquares;
                    var square = new Bounds25833(ob.MinE + sx * w, ob.MinN + sz * h, ob.MinE + (sx + 1) * w, ob.MinN + (sz + 1) * h);
                    areaGrid ??= TileSegGrid(strips);
                    int jv0 = jvN, jt0 = jtN;
                    foreach (var (lp, lineLayer) in LinePolys(strips, bp.Lines, (g & 1) == 1, square, bp.Ground, areaGrid))
                    {
                        lp.NoCars = true;   // paths and railway beds: closed to cars (learner mode)
                        int v0 = nv;
                        Emit(lp, lineLayer, own, origin, ref verts, ref nv, tarmac, gravel, AreaTag);
                        if (nv > v0) { flat.Add((v0, nv)); LastLineParts++; LastLineVerts += nv - v0; }
                        jvN = jv0; jtN = jt0;
                        LineTook(areaWatch);
                        if (Over()) { scratchVerts = verts; yield return true; verts = scratchVerts; }
                        areaWatch.Restart();
                    }
                    LineTook(areaWatch);
                    if (Over()) { scratchVerts = verts; yield return true; verts = scratchVerts; }
                }
            foreach (var jp in LastJunctionSurfaces) jp.DropOutline();
            lowRoads?.Done(); lowRoads = null; kerbMap = null;
            // Let go of by hand: a finished iterator keeps its locals for as long as somebody holds it (central Oslo on a phone: 14 MB of these lists alive after the start, 2026-12-28).
            areaGrid?.Clear(); scratchGrid.Clear(); if (LetGo && MaxActiveBuilds == 1) ForgetLookups();
            jv.Free(); jt.Free();   // all emitted
            if (nv == 0 || tarmac.N + gravel.N == 0) { verts.Free(); tarmac.Free(); gravel.Free(); result.Value = null; yield break; }
            // The normals from the triangles' areas, here and not by Mesh.RecalculateNormals: the packed vertex (RoadVertex) has no normal Unity knows.
            // A merged surface's heights blend several roads: its own normals would ripple (a mottled shading the ribbon next to it does
            // not have). Up, as the ribbon's are on its gentle grades. In small pieces with the packing: a dense town tile has some 250 000 vertices.
            foreach (var (block, _, count) in verts.Parts(nv)) { ClearNormals(block, count); if (Over()) { scratchVerts = verts; yield return true; verts = scratchVerts; } }
            foreach (var part in new[] { tarmac, gravel })
                for (int k = 0; k < part.N; k += IndexBuffer.Step) { part.AddNormals(verts, k); if (Over()) { scratchVerts = verts; yield return true; verts = scratchVerts; } }
            foreach (var (a, b) in flat) for (int i = a; i < b; i++) verts[i].Normal = new float3(0, 1, 0);
            foreach (var (block, _, count) in verts.Parts(nv)) { Pack(block, count); if (Over()) { scratchVerts = verts; yield return true; verts = scratchVerts; } }
            if (Over()) { scratchVerts = verts; yield return true; verts = scratchVerts; }
            // Straight into the mesh: a writable mesh data first was a second copy of the tile's ~23 MB in the wasm heap, which keeps its peak.
            var mesh = new Mesh { name = "RoadRibbon" };
            mesh.SetVertexBufferParams(nv, RoadVertex.Layout);
            const MeshUpdateFlags quiet = MeshUpdateFlags.DontRecalculateBounds | MeshUpdateFlags.DontValidateIndices;
            foreach (var (block, at, count) in verts.Parts(nv)) mesh.SetVertexBufferData(Packed(block), 0, at, count, 0, quiet);
            verts.Free();
            mesh.SetIndexBufferParams(tarmac.N + gravel.N, IndexFormat.UInt32);
            tarmac.Upload(mesh, 0, quiet);
            gravel.Upload(mesh, tarmac.N, quiet);
            mesh.subMeshCount = 2;
            mesh.SetSubMesh(0, new SubMeshDescriptor(0, tarmac.N), quiet);
            mesh.SetSubMesh(1, new SubMeshDescriptor(tarmac.N, gravel.N), quiet);
            tarmac.Free(); gravel.Free();
            mesh.RecalculateBounds();
            // The player never reads a ribbon back (a change builds a new one): no CPU copy of its vertices (a town tile's
            // ribbons were ~2.7 M vertices, ~150 MB of wasm heap at 56 bytes; iPhone 2026-12-16). The editor's surveys and tests read them.
            if (!Application.isEditor) mesh.UploadMeshData(true);
            result.Value = mesh;
        }

        /// <summary>The vertices of the mesh being built (Build runs on the main thread, as the Mesh API).</summary>
        static Blocks<Vertex> scratchVerts = new Blocks<Vertex>();

        /// <summary>A block of vertices as the packed ones (<see cref="RoadVertex"/>) that <see cref="Pack"/> writes over them.</summary>
        static NativeArray<RoadVertex> Packed(NativeArray<Vertex> block) => block.Reinterpret<RoadVertex>(Unity.Collections.LowLevel.Unsafe.UnsafeUtility.SizeOf<Vertex>());

        /// <summary>A block's vertices as the mesh takes them, written over the plain ones (the packed ones are smaller: none is overwritten before it is
        /// read), so it needs no memory of its own. Their normals are the summed ones, normalised here.</summary>
        static void Pack(NativeArray<Vertex> block, int count)
        {
            var from = block.AsSpan(); var to = Packed(block).AsSpan();
            for (int i = 0; i < count; i++)
            {
                var v = from[i];
                to[i] = RoadVertex.Pack(v.Pos, math.normalizesafe(v.Normal, new float3(0, 1, 0)), v.UV, v.UV1, v.UV2, v.UV3);
            }
        }

        static void ClearNormals(NativeArray<Vertex> block, int count) { var v = block.AsSpan(); for (int i = 0; i < count; i++) v[i].Normal = float3.zero; }

        static readonly List<Station> scratchStations = new List<Station>(256), scratchExtra = new List<Station>(64);
        static IndexBuffer scratchTarmac = new IndexBuffer(), scratchGravel = new IndexBuffer();

        /// <summary>A sub-mesh's triangle indices, two triangles per quad (Clockwise seen from above: Unity's front face, mirrored from the three.js winding).</summary>
        sealed class IndexBuffer
        {
            readonly Blocks<uint> all = new Blocks<uint>();
            public int N;

            /// <summary>The quad between rows a, a + 1 of one station and b, b + 1 of the next.</summary>
            public void Quad(uint a, uint b) { Add(a); Add(a + 1); Add(b); Add(a + 1); Add(b + 1); Add(b); }

            public void Add(uint i) { all.Room(N + 1); all[N++] = i; }

            /// <summary>Indices in a step of <see cref="AddNormals"/>.</summary>
            public const int Step = 3 * 4096;
            /// <summary>Adds each triangle's normal, as long as twice its area, to its corners: the triangles from index <paramref name="from"/>, a step of them.</summary>
            public void AddNormals(Blocks<Vertex> verts, int from)
            {
                for (int k = from, end = math.min(N, from + Step); k < end; k += 3)
                {
                    ref var a = ref verts[(int)all[k]]; ref var b = ref verts[(int)all[k + 1]]; ref var c = ref verts[(int)all[k + 2]];
                    var n = math.cross(b.Pos - a.Pos, c.Pos - a.Pos);
                    a.Normal += n; b.Normal += n; c.Normal += n;
                }
            }

            public void Upload(Mesh mesh, int start, MeshUpdateFlags flags) { foreach (var (block, at, count) in all.Parts(N)) mesh.SetIndexBufferData(block, 0, start + at, count, flags); }

            public void Free() { all.Free(); N = 0; }
        }

        /// <summary>Per station of the run being written, how far its rows may reach on the −N and +N side before the quad to a neighbour
        /// folds over (a hairpin, an S-bend tighter than the ribbon is wide): the rows at offset o of two stations whose normals converge
        /// cross where o exceeds |ΔP|² / |Δ(N·scale)·ΔP|; 0.9 of that (<see cref="WriteStation"/> clamps to it).</summary>
        static float[] foldNeg = new float[256], foldPos = new float[256];

        static void Folds(List<Station> stations)
        {
            int n = stations.Count;
            if (foldNeg.Length < n) { foldNeg = new float[n * 2]; foldPos = new float[n * 2]; }
            for (int i = 0; i < n; i++) { foldNeg[i] = float.MaxValue; foldPos[i] = float.MaxValue; }
            for (int i = 0; i + 1 < n; i++)
            {
                Station a = stations[i], b = stations[i + 1];
                double2 dp = b.P - a.P; double l2 = math.lengthsq(dp);
                if (l2 < 1e-6) continue;
                double k = math.dot(b.N * b.Scale - a.N * a.Scale, dp);
                if (math.abs(k) < 1e-9) continue;
                float lim = (float)(l2 / math.abs(k)) * 0.9f;
                if (k < 0) { foldPos[i] = math.min(foldPos[i], lim); foldPos[i + 1] = math.min(foldPos[i + 1], lim); }
                else { foldNeg[i] = math.min(foldNeg[i], lim); foldNeg[i + 1] = math.min(foldNeg[i + 1], lim); }
            }
            // One limit over three stations: rows clamped station by station to different reaches zigzag round the bend (only where a
            // limit is short enough to matter: under the widest row's reach).
            bool tight = false;
            for (int i = 0; i < n && !tight; i++) tight = foldNeg[i] < 8 || foldPos[i] < 8;
            if (!tight) return;
            float pn = float.MaxValue, pp = float.MaxValue;
            for (int i = 0; i < n; i++)
            {
                float cn = foldNeg[i], cp = foldPos[i];
                if (i + 1 < n) { foldNeg[i] = math.min(foldNeg[i], foldNeg[i + 1]); foldPos[i] = math.min(foldPos[i], foldPos[i + 1]); }
                foldNeg[i] = math.min(foldNeg[i], pn); foldPos[i] = math.min(foldPos[i], pp);
                pn = cn; pp = cp;
            }
        }

        /// <summary><see cref="RoadMarkings.DeckBit"/> for a junction's surface where its road is on a bridge there (406 junctions in Norway are).</summary>
        internal static int DeckCode(RoadPolyline line, double2 at)
        {
            var s = line.Samples; if (!line.Paved || s == null || s.Count < 2) return 0;
            int k = 0; double best = double.PositiveInfinity; for (int i = 0; i < s.Count; i++) { double d = math.distancesq(s[i].P, at); if (d < best) { best = d; k = i; } }
            return s[k].Bridge && s[math.max(0, k - 1)].Bridge && s[math.min(s.Count - 1, k + 1)].Bridge ? RoadMarkings.DeckBit : 0;
        }

        /// <summary>The mouths' values at a station (UV2), the stations asked in order.</summary>
        static void MouthsAt(Strip st, float s, out float mouthNeg, out float mouthPos)
        {
            mouthNeg = NoMouth; mouthPos = NoMouth;
            if (st.Mouths != null)
            {
                // The nearest mouth on each side by centre (stations come in S order: the per-side lists, sorted by centre, are walked).
                // The mode rides on UV2 in steps of MouthModeStep (Rally/Road: m − step × round(m / step)); |d / h| is kept under 60. Past a
                // mouth (|d / h| > 1.05) a far value with the sign of the last one written on that side.
                mouthNeg = NearestMouth(mouthsNeg, ref mNegAt, s, lastSignNeg);
                mouthPos = NearestMouth(mouthsPos, ref mPosAt, s, lastSignPos);
            }
            if (mouthNeg != NoMouth) lastSignNeg = MouthOffset(mouthNeg) < 0 ? -1 : 1;
            if (mouthPos != NoMouth) lastSignPos = MouthOffset(mouthPos) < 0 ? -1 : 1;
        }

        /// <summary>One station's six vertices with marking <paramref name="code"/> (UV1.x = half + 16 × code, <see cref="RoadMarkings.RibbonCode"/>).</summary>
        static void WriteStation(Strip st, Station q, int code, float half, float along, int i, float[] rowOff, float[] rowSign, float[] rowOut, float[] rowDrop, float[] rowLift, float[] rowU,
            Utm33 origin, Blocks<Vertex> verts, ref int nv)
        {
            MouthsAt(st, q.S, out float mouthNeg, out float mouthPos);
            var uv1 = new float2(half + 16 * code, q.Inside); var uv2 = new float2(mouthNeg, mouthPos);
            float v = q.S * along / 4f;
            bool clamp = q.RowP == null && !NearGap(st, q.S);
            float layer = st.Layer + SawLayer(q.N);
            // A shoulder (and its skirt) lying on another road's carriageway is not drawn (Rally/Road): that road's surface is there.
            float coverNeg = -CoverClamp, coverPos = -CoverClamp;
            if (st.Near != null)
            {
                while (wNear < st.Near.Count && st.Near[wNear].seg < wSeg - 1) wNear++;
                // Only a shoulder lying wholly on other carriageways (just past the edge and just inside its outer line): one partly on
                // another road is kept (drawn under or over it by layer) rather than leave a hole beyond that road's edge.
                double inner = 0.1 / RoadConstants.ShoulderOf(half), outer = 1 - inner;
                double2 pn, pp, pn2, pp2;
                if (q.RowP != null)
                {
                    pn = math.lerp(q.RowP[2], q.RowP[1], inner); pp = math.lerp(q.RowP[3], q.RowP[4], inner);
                    pn2 = math.lerp(q.RowP[2], q.RowP[1], outer); pp2 = math.lerp(q.RowP[3], q.RowP[4], outer);
                }
                else
                {
                    double o = half * q.Scale + 0.1, o2 = half * q.Scale + RoadConstants.ShoulderOf(half) - 0.1;
                    pn = q.P - q.N * o; pp = q.P + q.N * o; pn2 = q.P - q.N * o2; pp2 = q.P + q.N * o2;
                }
                coverNeg = CoverDepth(st, pn, q.Y); if (coverNeg > -CoverClamp) coverNeg = math.min(coverNeg, CoverDepth(st, pn2, q.Y));
                coverPos = CoverDepth(st, pp, q.Y); if (coverPos > -CoverClamp) coverPos = math.min(coverPos, CoverDepth(st, pp2, q.Y));
            }
            float taper = TaperAt(st, q.S);
            int v0 = nv;
            for (int k = 0; k < Rows; k++)
            {
                double2 p;
                float y;
                if (q.RowP != null) { p = q.RowP[k]; y = q.RowY[k]; }
                else
                {
                    float o = (rowOff[k] + rowSign[k] * taper) * q.Scale + rowSign[k] * (q.Flare + rowOut[k]);
                    if (clamp) o = o > 0 ? math.min(o, foldPos[i]) : math.max(o, -foldNeg[i]);   // no fold in a hairpin
                    o = math.clamp(o, -wWall, wWall);   // never wider than the tube
                    if (wLeft > 0f && k != 2 && k != 3) o = (k > 3 ? wLeft : -wRight) * q.Scale;   // inside it the shoulder goes to the wall: one straight line at its foot
                    p = q.P + q.N * o;
                    if (q.Clip)
                    {
                        // A flared row of an oblique side road would reach past the main road's edge on the acute side.
                        double inside = math.dot(p - q.EdgeP, q.EdgeIn), toward = math.dot(q.Into, q.EdgeIn);
                        if (inside > 0 && toward > 0.2) p -= q.Into * (inside / toward);
                    }
                    // Skirts: from the shoulder edge out and down into the ground. A banked bend tilts the rows (held level past the edge).
                    float edgeO = (half + RoadConstants.ShoulderOf(half) + taper) * q.Scale + q.Flare;
                    y = q.Y + RoadConstants.RoadLift + (wLeft > 0f ? math.lerp(rowLift[k], rowLift[2], wDeep) : rowLift[k] - rowDrop[k]) + RoadConstants.BankHeight(q.B, o, edgeO);
                }
                ref var vx = ref verts[nv++];
                vx.Pos = new float3((float)(p.x - origin.E), y, (float)(p.y - origin.N));
                vx.Normal = new float3(0, 1, 0); vx.UV = new float2(rowU[k], v); vx.UV1 = uv1; vx.UV2 = uv2;
                // The edge row carries its side's value too, so it is uniform across the shoulder (the carriageway between rows 2 and 3 is
                // never clipped): metres the shoulder lies inside another carriageway (negative: outside), so where Rally/Road's interpolated
                // value passes 0 follows that road's edge between two stations.
                vx.UV3 = new float2(layer, k <= 2 ? coverNeg : coverPos);
            }
            if (wGround == null) return;
            // The skirts' feet follow falling ground down (not off a bridge, not in a tube).
            var on = st.Smp[wSeg]; var to = st.Smp[math.min(wSeg + 1, st.Smp.Count - 1)];
            bool deep = wLeft <= 0f && !on.Bridge && !to.Bridge && !on.Tunnel && !to.Tunnel;
            if (!deep) return;
            OffLowerLanes(st, verts[v0 + 2].Pos, ref verts[v0 + 1].Pos, ref verts[v0].Pos, origin); OffLowerLanes(st, verts[v0 + 3].Pos, ref verts[v0 + 4].Pos, ref verts[v0 + 5].Pos, origin);
            FollowGround(verts[v0 + 1].Pos, ref verts[v0].Pos, origin, st); FollowGround(verts[v0 + 4].Pos, ref verts[v0 + 5].Pos, origin, st);
        }

        /// <summary>The natural ground (NaN: unknown) while a run is written, else null.</summary>
        static System.Func<Utm33, float> wGround;
        /// <summary>The skirt goes this far under the natural ground (m; the coarse ground is carved some 0.4 m lower), at most so far under the edge.</summary>
        const float SkirtUnder = 1f, SkirtMost = 4f, SkirtLevel = 0.45f, SkirtBank = 1.8f;
        /// <summary>A junction piece's, car park's or path's skirt follows the ground only so far down (m): higher up it is on a bridge.</summary>
        const float PolySkirtMost = 2f;

        /// <summary>
        /// Where a lower road runs close beside, the higher road's shoulder and skirt stay off its lanes: they reached 0.9 m over the edge line of the road below Ekeberg (59.89940, 10.75722: centre lines 7.1 m apart, 2 m between
        /// their heights). The shoulder narrows down to nothing at most; the carriageway stays.
        /// </summary>
        static void OffLowerLanes(Strip st, float3 lane, ref float3 edge, ref float3 foot, Utm33 origin)
        {
            if (st.Lower == null || !LowerRoads.KeepDown) return;
            float2 way = lane.xz - edge.xz; float room = math.length(way); if (room < 1e-3f) return; way /= room;
            float top = edge.y; float In(float3 p) => InLowerLane(st, new double2(origin.E + p.x, origin.N + p.z), top);
            float over = In(edge); if (over > 0f) { edge.xz += way * math.min(over, room); foot.xz = edge.xz; return; }
            over = In(foot); if (over > 0f) foot.xz += way * math.min(over, math.max(0f, math.dot(edge.xz - foot.xz, way)));
        }

        /// <summary>How far (m) a point lies inside the lanes of a road on the ground that is lower than <paramref name="y"/> and runs beside it; 0: not.</summary>
        static float InLowerLane(Strip st, double2 p, float y)
        {
            float most = 0f;
            foreach (var (seg, oi, i) in st.Lower)
            {
                if (seg < wSeg - 1 || seg > wSeg + 1) continue; var o = wStrips[oi]; if (o.Smp[i].Bridge || o.Smp[i + 1].Bridge || o.Smp[i].Tunnel || o.Smp[i + 1].Tunnel) continue;
                double2 ap = o.P[i], ab = o.P[i + 1] - ap; double t0 = math.dot(p - ap, ab) / math.max(1e-9, math.lengthsq(ab)), t = math.saturate(t0); if (math.abs(t0 - t) * math.length(ab) > 6 || math.lerp(o.Y[i], o.Y[i + 1], (float)t) > y - SkirtLevel) continue;   // (6 m past its end: a bend's outside, the tile's border)
                most = math.max(most, o.Line.Lanes.Half + LaneClear - (float)math.distance(p, ap + ab * t));
            }
            return most;
        }
        const float LaneClear = 0.15f;

        /// <summary>As <see cref="LowRoads.At"/> by the run's own list of the lower pieces beside it, which misses none: where a road's width changes every piece of 5 m is a run of its own, and a cell knows one of them.</summary>
        static float LowerBeside(Strip st, double2 p, float y)
        {
            float low = float.PositiveInfinity;
            foreach (var (seg, oi, i) in st.Lower)
            {
                if (seg < wSeg - 1 || seg > wSeg + 1) continue; var o = wStrips[oi]; if (o.Smp[i].Bridge || o.Smp[i + 1].Bridge || o.Smp[i].Tunnel || o.Smp[i + 1].Tunnel) continue;
                double2 a = o.P[i], ab = o.P[i + 1] - a; double t = math.dot(p - a, ab) / math.max(1e-9, math.lengthsq(ab)); if (t < 0 || t > 1 || math.distance(p, a + ab * t) < o.Line.Lanes.Half + 0.1) continue;
                float h = math.lerp(o.Y[i], o.Y[i + 1], (float)t) + RoadConstants.RoadLift + RoadConstants.CarveLift; if (h < y - SkirtLevel) low = math.min(low, h);
            }
            return low;
        }

        /// <summary>A skirt's foot follows falling ground down: under a shoulder's edge that stands over a slope one saw below the road (Runde, 2026-12-26).</summary>
        static void FollowGround(float3 edge, ref float3 foot, Utm33 origin, Strip st = null)
        {
            var at = new Utm33(origin.E + foot.x, origin.N + foot.z); float g = wGround(at), low = LowRoadAt(at, edge.y); if (st?.Lower != null && LowerRoads.KeepDown) low = math.min(low, LowerBeside(st, new double2(at.E, at.N), edge.y));
            if (low < edge.y - SkirtLevel && !(g < low)) { foot.y = math.min(foot.y, low - 0.3f); return; }   // a lower road beside it keeps the ground down (CarveSegment.Keeps): a wall down to that, at the shoulder's edge
            if (float.IsNaN(g)) return;
            // On level ground the edge lies 28 cm over it (RoadLift, RoadRibbonLift) and the skirt reaches it as it is: nothing moves, so a straight stretch stays thin (RibbonMesh.Thin).
            float depth = edge.y - foot.y, fall = edge.y - g;
            if (fall < SkirtLevel) return;
            float need = fall + 0.1f + (SkirtUnder - 0.1f) * math.saturate((fall - SkirtLevel) * 2f);
            if (need <= depth) return;
            // Down at about the skirt's own slope, a metre further out at most: a bank of gravel, not a wall.
            var o = foot.xz - edge.xz; float l = math.length(o);
            if (l > 1e-3f)
            {
                if (need > SkirtBank) { foot.y = edge.y - math.min(need, SkirtMost); return; }   // a drop: straight down, out of the way of a road below
                foot.xz += o / l * math.min(1f, (need - depth) * 0.9f);
                float g2 = wGround(new Utm33(origin.E + foot.x, origin.N + foot.z));
                if (!float.IsNaN(g2)) need = math.max(need, edge.y - g2 + SkirtUnder);
            }
            foot.y = edge.y - math.min(need, SkirtMost);
        }

        /// <summary>
        /// The lowest road on the ground near a point, for the foot of a higher road's skirt: the ground beside it is carved down to that road over its whole band (<see cref="CarveSegment.Keeps"/>), not to the natural ground.
        /// One raster of 8 m cells for the build's tile and its margin, kept from build to build.
        /// </summary>
        sealed class LowRoads
        {
            const int N = 320; const double Cell = 8, Spread = 3;   // (the 2 m ring's triangles reach 2.8 m past the band)
            readonly int[] seg = new int[N * N]; double2 from; List<Strip> strips;
            static readonly Stack<LowRoads> pool = new Stack<LowRoads>();

            public static LowRoads Of(List<Strip> all, Utm33 origin) { var l = pool.Count > 0 ? pool.Pop() : new LowRoads(); l.Fill(all, origin); return l; }
            public void Done() { strips = null; pool.Push(this); }

            static double Off(double2 p, double2 a, double2 b) { double2 ab = b - a; return math.distance(p, a + ab * math.saturate(math.dot(p - a, ab) / math.max(1e-9, math.lengthsq(ab)))); }
            static float Y(Strip st, int i) => math.min(st.Y[i], st.Y[i + 1]);
            static double Keeps(Strip st) => RoadConstants.FlatHalf(st.Line.Lanes.Half) + RoadConstants.CarveApron;

            void Fill(List<Strip> all, Utm33 origin)
            {
                System.Array.Fill(seg, -1); strips = all; from = new double2(origin.E, origin.N) - 256;
                for (int s = 0; s < all.Count && s < 1 << 19; s++)
                {
                    var st = all[s]; double reach = Keeps(st) + Spread;
                    for (int i = 0; i + 1 < st.Smp.Count && i < 4096; i++)
                    {
                        if (st.Smp[i].Bridge || st.Smp[i + 1].Bridge || st.Smp[i].Tunnel || st.Smp[i + 1].Tunnel) continue; float y = Y(st, i);
                        double2 a = st.P[i] - from, b = st.P[i + 1] - from, lo = (math.min(a, b) - reach) / Cell, hi = (math.max(a, b) + reach) / Cell;
                        for (int z = math.max(0, (int)lo.y); z <= math.min(N - 1, (int)hi.y); z++) for (int x = math.max(0, (int)lo.x); x <= math.min(N - 1, (int)hi.x); x++) { if (Off(new double2(x + 0.5, z + 0.5) * Cell, a, b) > reach + Cell * 0.71) continue; ref int k = ref seg[z * N + x]; if (k < 0 || y < Y(all[k >> 12], k & 4095)) k = s << 12 | i; }
                    }
                }
            }

            /// <summary>The height a lower road keeps the ground at there, +∞: none.</summary>
            public float At(Utm33 p, float y)
            {
                double2 q = new double2(p.E, p.N) - from; int x = (int)(q.x / Cell), z = (int)(q.y / Cell); float low = float.PositiveInfinity; if (q.x < 0 || q.y < 0 || x >= N || z >= N) return low;
                int here = seg[z * N + x]; if (here < 0 || !(Y(strips[here >> 12], here & 4095) < y - SkirtLevel)) return low;
                // The lowest of this cell may lie too far off (a motorway in a cutting beyond the slip road that is meant): the cells around know others.
                for (int dz = -1; dz <= 1; dz++)
                    for (int dx = -1; dx <= 1; dx++)
                    {
                        int cx = x + dx, cz = z + dz; if (cx < 0 || cz < 0 || cx >= N || cz >= N) continue; int k = seg[cz * N + cx]; if (k < 0) continue; int i = k & 4095; var st = strips[k >> 12];
                        double2 a = default, ab = default; double t = 0;
                        bool Open(int n) => n >= 0 && n + 1 < st.Smp.Count && !(st.Smp[n].Bridge || st.Smp[n + 1].Bridge || st.Smp[n].Tunnel || st.Smp[n + 1].Tunnel);
                        // A cell knows the lowest piece only: along a falling ramp the piece beside the point is another one of the same road. From the one it knows to that one (every other skirt of the road over the ramp at
                        // Bjørvika, 59.90597, 10.74419, ended in the air 6 m over it; 2027-01-01).
                        for (int step = 0, n = i; ; step++, n = i + (t < 0 ? -1 : 1))
                        {
                            if (step > 0 && (t >= 0 && t <= 1 || step > 4 || !Open(n))) break;
                            i = n; a = st.P[i] - from; ab = st.P[i + 1] - from - a; double was = t; t = math.dot(q - a, ab) / math.max(1e-9, math.lengthsq(ab));
                            if (step > 0 && was < 0 != t < 0 && (t < 0 || t > 1)) break;   // on the outside of a bend: beside neither
                        }
                        double far = Keeps(st) + Spread, lane = st.Line.Lanes.Half + 0.1, off = math.distancesq(q, a + ab * t);
                        // Beside it only: past the end of the approach lies the tunnel (the skirt of the street over Tåsentunnelen's mouth, 59.95108, 10.73924, hung down in front of it as a wall), and never on its lanes.
                        if (t < 0 || t > 1 || off > far * far || off < lane * lane) continue;
                        float h = math.lerp(st.Y[i], st.Y[i + 1], (float)t) + RoadConstants.RoadLift + RoadConstants.CarveLift; if (h < y - SkirtLevel) low = math.min(low, h);
                    }
                return low;
            }
        }
        static LowRoads lowRoads;
        static float LowRoadAt(Utm33 p, float y) => lowRoads != null && LowerRoads.KeepDown ? lowRoads.At(p, y) : float.PositiveInfinity;

        /// <summary>The build's strips and segment grid while its stations are written (<see cref="MakeMesh"/>), and the strip being written.</summary>
        static List<Strip> wStrips; static int wSi, wSeg, wNear;
        /// <summary>The strip being written lies in a registered tube (<see cref="LaneSpec.Tube"/>): its rows end at the wall, just inside its face.</summary>
        static float wWall = float.PositiveInfinity;
        const float WallTuck = 0.05f;
        /// <summary>The station being written is in a tube: where its shoulders end to the left and the right, just behind the walls (0: outside).</summary>
        static float wLeft, wRight;
        /// <summary>… and how far it is flat from wall to wall there (0 at the portal, 1 within 5 m: <see cref="RoadConstants.TubeLift"/>).</summary>
        static float wDeep;

        /// <summary>UV3.y's range (m): how far a shoulder lies inside another carriageway, ± this.</summary>
        public const float CoverClamp = 2f;

        /// <summary>How far the point lies inside the drawn carriageway of another run near the segment being written (<see cref="Strip.Near"/>;
        /// within 0.6 m of <paramref name="y"/>): its half width minus the distance from its centre line, the deepest of them, clamped to
        /// ±<see cref="CoverClamp"/> (−CoverClamp: none near).</summary>
        /// <remarks>With <paramref name="cut"/> where the other run is left out too: a junction polygon is its surface there.</remarks>
        static float CoverDepth(Strip st, double2 p, float y, bool cut = false)
        {
            float best = -CoverClamp;
            for (int k = wNear; k < st.Near.Count && st.Near[k].seg <= wSeg + 1; k++)
            {
                var (_, oi, oseg) = st.Near[k];
                var o = wStrips[oi];
                double2 ap = o.P[oseg], ab = o.P[oseg + 1] - ap; double l2 = math.lengthsq(ab); if (l2 < 1e-9) continue;
                double tr = math.dot(p - ap, ab) / l2, t = math.saturate(tr);
                if (oseg == 0 && tr < 0 || oseg + 2 == o.P.Length && tr > 1) continue;   // past the run's end
                float inside = o.Line.Lanes.Half - (float)math.distance(p, ap + ab * t);
                if (inside <= best) continue;
                if (math.abs(math.lerp(o.Y[oseg], o.Y[oseg + 1], (float)t) - y) > 0.6f) continue;
                if (!cut && !IsDrawn(o.Drawn, math.lerp(o.Smp[oseg].S, o.Smp[oseg + 1].S, (float)t))) continue;
                best = inside;
            }
            return math.clamp(best, -CoverClamp, CoverClamp);
        }

        /// <summary>The run being written's mouths per side, sorted by centre, and how far along each list the stations are.</summary>
        static readonly List<(float c, float h, int mode)> mouthsNeg = new List<(float, float, int)>(), mouthsPos = new List<(float, float, int)>();
        static int mNegAt, mPosAt;
        static readonly System.Comparison<(float c, float h, int mode)> byCentre = (x, y) => x.c.CompareTo(y.c);

        static void SortMouths(Strip st)
        {
            mouthsNeg.Clear(); mouthsPos.Clear(); mNegAt = mPosAt = 0;
            if (st.Mouths == null) return;
            foreach (var (c, h, side, mode) in st.Mouths) (side < 0 ? mouthsNeg : mouthsPos).Add((c, h, mode));
            mouthsNeg.Sort(byCentre); mouthsPos.Sort(byCentre);
        }

        static float NearestMouth(List<(float c, float h, int mode)> l, ref int at, float s, float lastSign)
        {
            if (l.Count == 0) return NoMouth;
            while (at + 1 < l.Count && l[at + 1].c <= s) at++;
            int k = at;
            if (k + 1 < l.Count && math.abs(l[k + 1].c - s) < math.abs(l[k].c - s)) k++;
            var (c, h, mode) = l[k];
            float m = (s - c) / h; if (math.abs(m) > 1.05f) m = 60f * lastSign;
            return m + MouthModeStep * mode;
        }

        /// <summary>UV2 of a mouth = (S − its centre) / its half length + this × the edge line's mode (0 broken, 1 dashed, 2 solid).</summary>
        public const float MouthModeStep = 200f;
        /// <summary>Added to a mouth's mode where only the edge line takes it and the shoulder stays (a side road running under the main road:
        /// a merge, a cluster arm; their shoulders are left out where they lie on its carriageway, UV3.y).</summary>
        public const int EdgeOnlyMode = 3;
        static float MouthOffset(float uv2) => uv2 - MouthModeStep * math.round(uv2 / MouthModeStep);
        /// <summary>The sign of the last mouth value written on either side of the run being written (<see cref="WriteStation"/>): past a mouth
        /// the far value keeps it, so the value interpolated along a quad does not pass through 0 between two mouths.</summary>
        static float lastSignNeg = -1, lastSignPos = -1;


        static void AddDrawn(List<(float a, float b)> drawn, float a, float b)
        {
            if (drawn.Count > 0 && math.abs(drawn[drawn.Count - 1].b - a) < 1e-4f) drawn[drawn.Count - 1] = (drawn[drawn.Count - 1].a, b);
            else drawn.Add((a, b));
        }

        static bool IsDrawn(List<(float a, float b)> drawn, float s)
        {
            foreach (var (a, b) in drawn) if (s > a && s < b) return true;
            return false;
        }

        /// <summary>Take (a, b) out of the drawn stretches.</summary>
        static void Undraw(List<(float a, float b)> drawn, float a, float b)
        {
            for (int i = drawn.Count - 1; i >= 0; i--)
            {
                var (x, y) = drawn[i];
                if (y <= a || x >= b) continue;
                drawn.RemoveAt(i);
                if (y > b) drawn.Insert(i, (b, y));
                if (x < a) drawn.Insert(i, (x, a));
            }
        }

        /// <summary>
        /// Runs that end at the same point (two ways end to end, a material change; where more end there, the two of one road
        /// (about one width, RoadConstants.SameRoad) that run on most nearly straight): both end stations are cut along the bisector of the two directions, widened by
        /// 1/cos of the half turn (a mitre).
        /// </summary>
        static void Mitres(List<Strip> strips, List<(int a, bool sa, int b, bool sb)> pairs, HashSet<(int, bool)> skip)
        {
            foreach (var (a, sa, b, sb) in pairs) Mitre(strips, a, sa, b, sb);
            var ends = new Dictionary<long, List<(int strip, bool start)>>(LongKeys.Comparer);
            for (int i = 0; i < strips.Count; i++)
            {
                var s = strips[i].Smp;
                if (!skip.Contains((i, true))) Add(ends, s[0].P, (i, true));
                if (!skip.Contains((i, false))) Add(ends, s[s.Count - 1].P, (i, false));
            }
            foreach (var kv in ends)
            {
                var l = kv.Value;
                if (l.Count < 2) continue;
                int pa = 0, pb = 1;
                if (l.Count > 2)
                {
                    // A road split where a side road joins it (three or more ends at the node): the two ends of one road that
                    // run on most nearly straight, turning less than 60°, are the road; the others meet it (Mouths).
                    double best = 0.5; pa = -1;
                    for (int x = 0; x < l.Count; x++)
                        for (int y = x + 1; y < l.Count; y++)
                        {
                            if (l[x].strip == l[y].strip || !RoadConstants.SameRoad(strips[l[x].strip].Line.Lanes.Half, strips[l[y].strip].Line.Lanes.Half)) continue;
                            double straight = -math.dot(Into(strips[l[x].strip].Smp, l[x].start), Into(strips[l[y].strip].Smp, l[y].start));
                            if (straight > best) { best = straight; pa = x; pb = y; }
                        }
                    if (pa < 0) continue;
                }
                var (ia, sa) = l[pa]; var (ib, sb) = l[pb];
                Mitre(strips, ia, sa, ib, sb);
                float ha = strips[ia].Line.Lanes.Half, hb = strips[ib].Line.Lanes.Half;
                if (ha != hb)
                {
                    float mean = (ha + hb) * 0.5f;
                    if (sa) strips[ia].TaperStart = mean; else strips[ia].TaperEnd = mean;
                    if (sb) strips[ib].TaperStart = mean; else strips[ib].TaperEnd = mean;
                }
            }
        }

        static void Mitre(List<Strip> strips, int ia, bool sa, int ib, bool sb)
        {
            if (ia == ib && sa == sb) return;
            double2 inA = Into(strips[ia].Smp, sa), inB = Into(strips[ib].Smp, sb);
            if (math.lengthsq(inA) < 1e-8 || math.lengthsq(inB) < 1e-8) return;
            var t = inA - inB;     // the way through: in along A, out against B's way in
            if (math.lengthsq(t) < 1e-6) return;   // a hairpin back onto itself
            t = math.normalize(t);
            Set(strips[ia], sa, inA, t); Set(strips[ib], sb, inB, t);
        }

        static void Add(Dictionary<long, List<(int, bool)>> d, double2 p, (int, bool) e)
        {
            long k = EndKey(p);
            if (!d.TryGetValue(k, out var l)) d[k] = l = new List<(int, bool)>(2);
            l.Add(e);
        }

        static long EndKey(double2 p) => ((long)math.round(p.x * 100) << 32) ^ (uint)(long)math.round(p.y * 100);

        /// <summary>The unit direction of the run's end segment, pointing into its end point.</summary>
        static double2 Into(List<RoadSample> s, bool start)
            => start ? math.normalizesafe(s[0].P - s[1].P) : math.normalizesafe(s[s.Count - 1].P - s[s.Count - 2].P);

        static void Set(Strip st, bool start, double2 into, double2 through)
        {
            var own = start ? -into : into;                       // the run's own direction at that end
            var t = math.dot(through, own) >= 0 ? through : -through;
            int i = start ? 0 : st.Smp.Count - 1;
            st.N[i] = new double2(-t.y, t.x);
            st.Scale[i] = 1f / (float)math.max(0.5, math.dot(t, own));
        }

        /// <summary>
        /// Every place a run goes from drawn to covered (a side road reaching a road that outranks it, <see cref="RoadSample.Covered"/>):
        /// the run ends where its centre line crosses the main road's carriageway edge (drawn on, a flared end station on that
        /// edge), and the main road gets a mouth on that side over the side road's width.
        /// </summary>
        /// <summary>Grid cell (m) of <see cref="Grid"/>.</summary>
        const double GridCell = 16;
        internal static long GridKey(int x, int z) => ((long)x << 32) ^ (uint)z;

        static SegCells scratchGrid = new SegCells();

        /// <summary>The room round a run's segments in the wide grid (<see cref="AssignLayers"/>): its shoulder or half a paved gap, and a little.</summary>
        static double GridRoom(Strip s) => s.Line.Lanes.Half + math.max(RoadConstants.ShoulderOf(s.Line.Lanes.Half), GapPave * 0.5) + 0.5;

        /// <summary>Segments of every run in <see cref="GridCell"/> cells (<paramref name="wide"/>: with <see cref="GridRoom"/>; the store is the next build's too: main thread only).</summary>
        static SegCells Grid(List<Strip> strips, bool wide = false)
        {
            const double cell = GridCell;
            var grid = scratchGrid; grid.Clear();
            for (int round = 0; round < 2; round++)
            {
                for (int si = 0; si < strips.Count; si++)
                {
                    var s = strips[si].Smp; double by = wide ? GridRoom(strips[si]) : 0;
                    for (int i = 0; i + 1 < s.Count; i++)
                    {
                        double2 lo = math.min(s[i].P, s[i + 1].P) - by, hi = math.max(s[i].P, s[i + 1].P) + by;
                        for (int x = (int)math.floor(lo.x / cell); x <= (int)math.floor(hi.x / cell); x++)
                            for (int z = (int)math.floor(lo.y / cell); z <= (int)math.floor(hi.y / cell); z++)
                                if (round == 0) grid.Count(GridKey(x, z)); else grid.Put(GridKey(x, z), si, i);
                    }
                }
                if (round == 0) grid.Ready();
            }
            return grid;
        }

        /// <summary>A side road ending this far off the main road's height still ends on it (further: a road passing over or under).</summary>
        public const float EndOnOtherMaxStep = 1.5f;

        /// <summary>
        /// A way's end sample on the carriageway band of another run that outranks it (class, then the longer way, then the lower
        /// id), not on a bridge or in a tunnel, within <see cref="EndOnOtherMaxStep"/> of its height, and not where that run ends
        /// too (two ways end to end): covered, so <see cref="Mouths"/> ends it on that road's edge. Grading marks
        /// <see cref="RoadSample.Covered"/> only where the other road was graded first and within 0.3 m of its height: a side road
        /// graded before the main road came in (another tile), or graded off its height, used to run on into it, its surface
        /// over the main road's (z-fight; 5 800 of 8 100 mouths in Lillehammer, 2026-11-22). Decided from the runs alone, so
        /// both tiles at a border decide the same.
        /// </summary>
        static void EndsOnOtherRoads(List<Strip> strips, SegCells grid, HashSet<(int, bool)> skip)
        {
            const double cell = GridCell;
            float maxHalf = MaxHalf(strips);
            for (int si = 0; si < strips.Count; si++)
            {
                var st = strips[si]; var s = st.Smp; int n = s.Count;
                for (int e = 0; e < 2; e++)
                {
                    int i = e == 0 ? 0 : n - 1;
                    bool wayEnd = e == 0 ? s[0].S < 0.01f : math.abs(s[n - 1].S - st.Line.WayLength) < 0.05f;
                    if (!wayEnd || st.Cov[i] || s[i].Bridge || s[i].Tunnel || skip.Contains((si, e == 0))) continue;   // at a junction: decided there
                    var p = s[i].P;
                    var into = math.normalizesafe(e == 0 ? s[0].P - s[1].P : s[n - 1].P - s[n - 2].P);
                    if (GoesOn(strips, grid, si, p, into)) continue;   // a road split into ways at a junction is the through road
                    double reach = RoadConstants.FlatHalf(maxHalf) + 1;
                    bool hit = false;
                    for (int gx = (int)math.floor((p.x - reach) / cell); gx <= (int)math.floor((p.x + reach) / cell) && !hit; gx++)
                        for (int gz = (int)math.floor((p.y - reach) / cell); gz <= (int)math.floor((p.y + reach) / cell) && !hit; gz++)
                        {
                            if (!grid.TryGetValue(GridKey(gx, gz), out var near)) continue;
                            foreach (var (oi, oseg) in near)
                            {
                                var o = strips[oi];
                                if (o.Line.Id == st.Line.Id || !Outranks(o.Line, st.Line)) continue;
                                RoadSample a = o.Smp[oseg], b = o.Smp[oseg + 1];
                                if (a.Bridge || b.Bridge || a.Tunnel || b.Tunnel || o.Cov[oseg] && o.Cov[oseg + 1]) continue;
                                double2 ab = b.P - a.P; double l2 = math.lengthsq(ab); if (l2 < 1e-9) continue;
                                double t = math.dot(p - a.P, ab) / l2;
                                if (t < 0 || t > 1) continue;
                                // Where that run's way ends too and goes on from this one within 60°, the two are one road end to end: no mouth.
                                bool oStart = math.distancesq(p, a.P) < 0.25 && oseg == 0 && a.S < 0.01f;
                                bool oEnd = math.distancesq(p, b.P) < 0.25 && oseg + 1 == o.Smp.Count - 1 && math.abs(b.S - o.Line.WayLength) < 0.05f;
                                if ((oStart || oEnd) && math.dot(into, math.normalizesafe(oStart ? ab : -ab)) > 0.5) continue;
                                if (math.distance(p, a.P + ab * t) > RoadConstants.FlatHalf(o.Line.Lanes.Half)) continue;
                                if (math.abs(math.lerp(a.RoadY, b.RoadY, (float)t) - s[i].RoadY) > EndOnOtherMaxStep) continue;
                                hit = true; break;
                            }
                        }
                    if (hit) st.Cov[i] = true;
                }
            }
        }

        /// <summary>Another way's run ends at <paramref name="p"/> too and goes on from it within 60° of <paramref name="into"/> (the way into p).</summary>
        static bool GoesOn(List<Strip> strips, SegCells grid, int si, double2 p, double2 into)
        {
            if (!grid.TryGetValue(GridKey((int)math.floor(p.x / GridCell), (int)math.floor(p.y / GridCell)), out var near)) return false;
            foreach (var (oi, oseg) in near)
            {
                var o = strips[oi]; var os = o.Smp;
                if (o.Line.Id == strips[si].Line.Id) continue;
                if (oseg == 0 && os[0].S < 0.01f && math.distancesq(os[0].P, p) < 0.25 && math.dot(into, math.normalizesafe(os[1].P - os[0].P)) > 0.5) return true;
                int m = os.Count - 1;
                if (oseg == m - 1 && math.abs(os[m].S - o.Line.WayLength) < 0.05f && math.distancesq(os[m].P, p) < 0.25 && math.dot(into, math.normalizesafe(os[m - 1].P - os[m].P)) > 0.5) return true;
            }
            return false;
        }

        static bool Outranks(RoadPolyline a, RoadPolyline b) => RoadJunctions.Outranks(a, b);

        /// <summary>Metres over which a run's width tapers to the mean at a joint with a run of another width (<see cref="Strip.TaperStart"/>).</summary>
        public const float WidthTaper = 10f;

        static bool JunctionWithin(Strip st, float a, float b)
        {
            const float m = 2f;
            if (st.Cuts != null) foreach (var c in st.Cuts) if (c.S > a - m && c.S < b + m) return true;
            if (st.Mouths != null) foreach (var mo in st.Mouths) if (mo.c + mo.h > a - m && mo.c - mo.h < b + m) return true;
            if (st.Inserts != null) foreach (var q in st.Inserts) if (q.S > a - m && q.S < b + m) return true;
            if (st.Gaps != null) foreach (var g in st.Gaps) if (g.b > a - m && g.a < b + m) return true;
            foreach (var (x, y) in st.Drawn) if (x > a + 0.01f && x < b - 0.01f || y > a + 0.01f && y < b - 0.01f) return true;   // a drawn stretch ends in it
            return false;
        }

        /// <summary>How much wider (+) or narrower than its own half width the run is drawn at S (the taper to a joint of two widths).</summary>
        static float TaperAt(Strip st, float s)
        {
            if (float.IsNaN(st.TaperStart) && float.IsNaN(st.TaperEnd)) return 0f;
            var smp = st.Smp; float s0 = smp[0].S, s1 = smp[smp.Count - 1].S, half = st.Line.Lanes.Half;
            float len = math.min(WidthTaper, (s1 - s0) * 0.5f), d = 0f;
            if (len <= 1e-3f) return 0f;
            // Not where a junction meets the stretch (a cut, a mouth, a corner station, a left-out shoulder): its pieces are laid against the
            // run's own width.
            if (!float.IsNaN(st.TaperStart) && s - s0 < len && !JunctionWithin(st, s0, s0 + len)) d += (st.TaperStart - half) * (1f - math.saturate((s - s0) / len));
            if (!float.IsNaN(st.TaperEnd) && s1 - s < len && !JunctionWithin(st, s1 - len, s1)) d += (st.TaperEnd - half) * (1f - math.saturate((s1 - s) / len));
            return d;
        }

        /// <summary>The widest carriageway half width of the runs (the reach of searches for another road's surface).</summary>
        static float MaxHalf(List<Strip> strips)
        {
            float m = 0;
            foreach (var st in strips) m = math.max(m, st.Line.Lanes.Half);
            return m;
        }

        static void Mouths(List<Strip> strips, SegCells grid)
        {
            const double cell = GridCell;
            float maxHalf = MaxHalf(strips);
            long Key(int x, int z) => GridKey(x, z);
            for (int si = 0; si < strips.Count; si++)
            {
                var st = strips[si]; var s = st.Smp; var cov = st.Cov;
                for (int i = 0; i + 1 < s.Count; i++)
                {
                    if (cov[i] == cov[i + 1]) continue;
                    bool coveredAfter = cov[i + 1];
                    int c = coveredAfter ? i + 1 : i, u = coveredAfter ? i : i + 1;
                    // The main road: the other run whose centre line is nearest the covered sample (projected inside a segment).
                    int mi = -1, mseg = -1; double best = double.MaxValue;
                    var pc = s[c].P;
                    double reach = RoadConstants.FlatHalf(maxHalf) + 1;
                    for (int gx = (int)math.floor((pc.x - reach) / cell); gx <= (int)math.floor((pc.x + reach) / cell); gx++)
                        for (int gz = (int)math.floor((pc.y - reach) / cell); gz <= (int)math.floor((pc.y + reach) / cell); gz++)
                        {
                            if (!grid.TryGetValue(Key(gx, gz), out var near)) continue;
                            foreach (var (oi, oseg) in near)
                            {
                                var o = strips[oi];
                                if (o.Line.Id == st.Line.Id) continue;
                                double2 a = o.Smp[oseg].P, b = o.Smp[oseg + 1].P, ab = b - a;
                                double l2 = math.lengthsq(ab); if (l2 < 1e-9) continue;
                                double t = math.dot(pc - a, ab) / l2;
                                if (t < -0.01 || t > 1.01) continue;
                                double d = math.distance(pc, a + ab * math.saturate(t));
                                if (d <= RoadConstants.FlatHalf(o.Line.Lanes.Half) + 0.5 && d < best) { best = d; mi = oi; mseg = oseg; }
                            }
                        }
                    if (mi < 0) continue;
                    var m = strips[mi];
                    float halfM = m.Line.Lanes.Half;
                    // The side of the main road the run comes from, and the main road's drawn carriageway edge there.
                    double2 ma = m.Smp[mseg].P, mb = m.Smp[mseg + 1].P, mn = new double2(-(mb - ma).y, (mb - ma).x);
                    int side = math.dot(s[u].P - ma, mn) >= 0 ? 1 : -1;
                    double2 Edge(int j) => m.Smp[j].P + m.N[j] * (side * halfM * m.Scale[j]);
                    // Walk the side road's centre from the covered sample outwards (up to four more segments) to the edge.
                    bool found = false; double2 x = default; float sx = 0; int ex = -1; double2 edgeDir = default;
                    int step = coveredAfter ? -1 : 1;
                    for (int k = c, n = 0; n < 5 && k + step >= 0 && k + step < s.Count && !found; k += step, n++)
                    {
                        if (n > 0 && cov[k]) break;
                        double2 p0 = s[k].P, p1 = s[k + step].P;
                        for (int j = math.max(0, mseg - 4); j + 1 < m.Smp.Count && j <= mseg + 4; j++)
                        {
                            if (!Cross(p0, p1, Edge(j), Edge(j + 1), out double tp)) continue;
                            x = math.lerp(p0, p1, tp); sx = math.lerp(s[k].S, s[k + step].S, (float)tp);
                            ex = j; edgeDir = math.normalizesafe(Edge(j + 1) - Edge(j)); found = true; break;
                        }
                    }
                    if (!found) continue;
                    // The end station: rows on the main road's edge line, flared to the corner radius.
                    float halfS = st.Line.Lanes.Half, r = MouthRadius(st.Line.Kind);
                    var ts = coveredAfter ? math.normalizesafe(s[c].P - s[u].P) : math.normalizesafe(s[u].P - s[c].P);   // the run's own direction
                    // A road merging at a shallow angle (a slip road, a fork) runs along the edge for metres: no mouth (a cut there
                    // left a hole between the two ribbons); it is drawn on to its covered sample as before.
                    double cosA = math.abs(math.dot(ts, edgeDir));
                    if (cosA > MergeCos) continue;
                    // The kerb radius shrinks to nothing as the road meets the edge more obliquely (under 60° to it): a full flare
                    // on a roundabout entry laid rows metres along the ring.
                    r *= (float)math.saturate((math.sqrt(1 - cosA * cosA) - 0.5) / 0.4);
                    double2 ns = new double2(-ts.y, ts.x);
                    var end = new Station { P = x, N = ns, Scale = 1, S = sx, Y = LerpY(s, sx), Inside = 0, RowP = new double2[Rows], RowY = new float[Rows] };
                    float mLo = float.MaxValue, mHi = float.MinValue;
                    for (int k = 0; k < Rows; k++)
                    {
                        float offset = k <= 2 ? -(k == 2 ? halfS : halfS + RoadConstants.ShoulderOf(halfS)) : (k == 3 ? halfS : halfS + RoadConstants.ShoulderOf(halfS));
                        bool skirt = k == 0 || k == 5;
                        float o = offset + math.sign(offset) * (r + (skirt ? SkirtOut : 0));
                        // On the main road's drawn edge (its stations' edge points, near the crossing), else on its tangent there:
                        // x + ns·o + ts·λ on that line. A row put on the tangent of a bending main road reached into its carriageway.
                        double2 a0 = ns * o;
                        double lambda = double.NaN;
                        for (int j = math.max(0, ex - 6); j + 1 < m.Smp.Count && j <= ex + 6; j++)
                        {
                            double2 e0 = Edge(j), e1 = Edge(j + 1), ed = e1 - e0;
                            double den = ts.x * -ed.y + ed.x * ts.y;
                            if (math.abs(den) < 1e-9) continue;
                            double2 w = e0 - (x + a0);
                            double l = (w.x * -ed.y + ed.x * w.y) / den, mu = (ts.x * w.y - ts.y * w.x) / den;
                            if (mu < -1e-6 || mu > 1 + 1e-6) continue;
                            if (double.IsNaN(lambda) || math.abs(l) < math.abs(lambda)) lambda = l;
                        }
                        if (double.IsNaN(lambda))
                        {
                            double det = ts.x * -edgeDir.y + edgeDir.x * ts.y;
                            lambda = math.abs(det) > 0.2 ? -(a0.x * -edgeDir.y + edgeDir.x * a0.y) / det : 0;
                        }
                        lambda = math.clamp(lambda, -1.5 * math.abs(o), 1.5 * math.abs(o));
                        var p = x + a0 + ts * lambda;
                        end.RowP[k] = p;
                        // The main road's own surface height at that point (its carriageway: the side road meets it flush).
                        float ym = MainY(m, ex, p, out float sm);
                        end.RowY[k] = ym + RoadConstants.RoadLift + RoadConstants.SurfaceLift(0, halfM) - (skirt ? SkirtDrop : 0);
                        if (k == 1 || k == 4) { mLo = math.min(mLo, sm); mHi = math.max(mHi, sm); }
                    }
                    if (mHi <= mLo) continue;
                    var edgeIn = new double2(-edgeDir.y, edgeDir.x);
                    if (math.dot(edgeIn, m.Smp[ex].P - x) < 0) edgeIn = -edgeIn;
                    (st.Cuts ??= new List<Cut>()).Add(new Cut { S = sx, End = end, R = r, CoveredAfter = coveredAfter, EdgeIn = edgeIn, Into = coveredAfter ? ts : -ts });
                    if (coveredAfter) Undraw(st.Drawn, sx, s[c].S); else Undraw(st.Drawn, s[c].S, sx);
                    (m.Mouths ??= new List<(float, float, int, int)>()).Add(((mLo + mHi) * 0.5f, (mHi - mLo) * 0.5f + 0.05f, side, RoadMarkings.IsAccess(st.Line.Kind) ? 2 : m.Line.Roundabout ? 0 : 1));
                }
            }
        }

        /// <summary>Segment p0→p1 crosses q0→q1: the parameter along p0→p1.</summary>
        static bool Cross(double2 p0, double2 p1, double2 q0, double2 q1, out double t)
        {
            t = 0;
            double2 r = p1 - p0, q = q1 - q0;
            double den = r.x * q.y - r.y * q.x;
            if (math.abs(den) < 1e-9) return false;
            double2 w = q0 - p0;
            t = (w.x * q.y - w.y * q.x) / den;
            double v = (w.x * r.y - w.y * r.x) / den;
            return t >= 0 && t <= 1 && v >= -1e-6 && v <= 1 + 1e-6;
        }

        /// <summary>The first segment i with S(i) ≤ <paramref name="at"/> ≤ S(i + 1), or −1 (S never decreases along a run).</summary>
        static int SegmentAt(List<RoadSample> s, float at)
        {
            int j = RoadJunctions.First(s, at);
            if (j == 0) return s.Count > 1 && at == s[0].S ? 0 : -1;
            return j < s.Count ? j - 1 : -1;
        }

        static float LerpY(List<RoadSample> s, float at)
        {
            int i = SegmentAt(s, at);
            if (i >= 0)
            {
                float d = s[i + 1].S - s[i].S;
                return math.abs(d) < 1e-6f ? s[i].RoadY : math.lerp(s[i].RoadY, s[i + 1].RoadY, (at - s[i].S) / d);
            }
            return at <= s[0].S ? s[0].RoadY : s[s.Count - 1].RoadY;
        }

        /// <summary>The main road's graded height at the point (projected on its centre line near segment <paramref name="seg"/>) and its S there.</summary>
        static float MainY(Strip m, int seg, double2 p, out float s)
        {
            double best = double.MaxValue; float y = m.Smp[seg].RoadY; s = m.Smp[seg].S;
            for (int j = math.max(0, seg - 4); j + 1 < m.Smp.Count && j <= seg + 4; j++)
            {
                double2 a = m.Smp[j].P, b = m.Smp[j + 1].P, ab = b - a;
                double l2 = math.lengthsq(ab); if (l2 < 1e-9) continue;
                double t = math.saturate(math.dot(p - a, ab) / l2);
                double d = math.distancesq(p, a + ab * t);
                if (d < best)
                {
                    best = d; y = math.lerp(m.Smp[j].RoadY, m.Smp[j + 1].RoadY, (float)t); s = math.lerp(m.Smp[j].S, m.Smp[j + 1].S, (float)t);
                    // On a banked main road the point's height across it (normally flat here: RoadConstants.BankJunctionFlat).
                    var c = a + ab * t;
                    float u = (float)((ab.x * (p.y - c.y) - ab.y * (p.x - c.x)) / math.sqrt(l2));
                    y += RoadConstants.BankHeight(math.lerp(m.Smp[j].Bank, m.Smp[j + 1].Bank, (float)t), u, RoadConstants.FlatHalf(m.Line.Lanes.Half));
                }
            }
            return y;
        }

        /// <summary>A side road meeting the main road's edge at less than ~32° merges along it: no mouth.</summary>
        const double MergeCos = 0.85;

        /// <summary>Flare stations before a mouth's end station, as fractions of the corner radius back from the main road's edge.</summary>
        static readonly float[] FlareAt = { 1f, 0.6f, 0.3f, 0.12f };

        /// <summary>The run's stations: its samples, plus each mouth's end station and the flare stations before it (<paramref name="extra"/>: scratch).</summary>
        static void Stations(Strip st, List<Station> output, List<Station> extra)
        {
            output.Clear(); extra.Clear();
            var s = st.Smp;
            if (st.Inserts != null) extra.AddRange(st.Inserts);
            if (st.Cuts != null)
                foreach (var c in st.Cuts)
                {
                    extra.Add(c.End);
                    var edge = c.End;
                    float r = c.R, sx = c.S;
                    // Flare stations back from the edge (S decreasing when the road runs into the main road).
                    if (r >= 0.5f) foreach (var f in FlareAt)
                    {
                        float at = c.CoveredAfter ? sx - r * f : sx + r * f;
                        if (!IsDrawn(st.Drawn, c.CoveredAfter ? at + 0.01f : at - 0.01f)) continue;
                        var q = Interp(st, at);
                        float d = r * f;
                        q.Flare = r - math.sqrt(math.max(0f, d * (2 * r - d)));
                        q.Clip = true; q.EdgeP = edge.P; q.EdgeIn = c.EdgeIn; q.Into = c.Into;
                        extra.Add(q);
                    }
                }
            Curves(st, extra);
            int e = 0;
            extra.Sort((a, b) => a.S.CompareTo(b.S));
            bool ascending = s[s.Count - 1].S >= s[0].S;
            for (int i = 0; i < s.Count; i++)
            {
                if (ascending) while (e < extra.Count && extra[e].S < s[i].S - 1e-4f) output.Add(extra[e++]);
                // A sample inside a flare (between a flare station and the end) keeps its place but takes the flare there.
                var q = new Station { P = s[i].P, N = st.N[i], Scale = st.Scale[i], Y = s[i].RoadY, B = s[i].Bank, S = s[i].S, Inside = Tunnels.InsideWeight(s[i]) };
                if (st.Cuts != null)
                    foreach (var c in st.Cuts)
                    {
                        float r = c.R, d = c.CoveredAfter ? c.S - q.S : q.S - c.S;
                        if (d > 0 && d < r) { q.Flare = math.max(q.Flare, r - math.sqrt(math.max(0f, d * (2 * r - d)))); q.Clip = true; q.EdgeP = c.End.P; q.EdgeIn = c.EdgeIn; q.Into = c.Into; }
                    }
                output.Add(q);
            }
            while (e < extra.Count) output.Add(extra[e++]);
            if (!ascending) output.Sort((a, b) => a.S.CompareTo(b.S));
        }

        /// <summary>A segment turning at least <see cref="CurveMinDeg"/> at either end (a radius under ~30 m) gets a station per
        /// <see cref="CurveStepDeg"/> of the turn, at most <see cref="CurveMaxSplit"/> pieces; gentler bends stay at the samples
        /// (5 m chords there are under 0.1 m off the curve, and every station costs ribbon build time).</summary>
        public const float CurveMinDeg = 10f, CurveStepDeg = 6f;
        public const int CurveMaxSplit = 4;

        /// <summary>
        /// A segment whose cross slope changes (a banked bend's run-off) is drawn as quads twisted about the centre line, and a quad's two
        /// triangles cannot follow a twist: the carriageway's middle lay up to half × ΔBank / 2 off the road (2.2 cm on a 7 m road at the
        /// run-off's 0.25 % per metre over 5 m), up and down from one quad to the next (owner 2026-12-14, "bumps in the middle of roads");
        /// likewise a quad on a grade whose two cross lines turn (a gentle bend). Such a segment gets stations along its chord (heights and
        /// banks interpolated as the car's ground is, the cross line turned gradually from one sample's to the next) until a quad's error is
        /// under <see cref="TwistTolerance"/> m, at most <see cref="TwistMaxSplit"/> pieces.
        /// </summary>
        public const float TwistTolerance = 0.004f;
        public const int TwistMaxSplit = 8;

        /// <summary>
        /// Stations between two samples where the road turns (a roundabout, a hairpin), on the Catmull-Rom curve through the
        /// samples: the 5 m samples drew a 12 m roundabout as a 15-gon, its edge lines as straight pieces with corners. Not near a
        /// mouth (its flare stations sit there), nor on a run's end segments.
        /// </summary>
        static void Curves(Strip st, List<Station> extra)
        {
            var s = st.Smp; int n = s.Count;
            if (n < 3) return;
            // The turn at each sample, from the directions of the segments either side (each worked out once).
            double2 dirIn = math.normalizesafe(s[1].P - s[0].P), dirOut = math.normalizesafe(s[2].P - s[1].P);
            float turnNext = Turn(dirIn, dirOut);
            // Not the end segments: their end stations may be mitred to another run's, and stations near them folded over it.
            for (int i = 1; i + 2 < n; i++)
            {
                float turnHere = turnNext;
                dirIn = dirOut; dirOut = math.normalizesafe(s[i + 2].P - s[i + 1].P);
                turnNext = Turn(dirIn, dirOut);
                float turn = math.max(turnHere, turnNext);
                int split = turn < CurveMinDeg ? 1 : math.min(CurveMaxSplit, (int)math.ceil(turn / CurveStepDeg));
                // The carriageway quad's error at its middle: its twist (half × |ΔBank| / 2), and on a grade where the stations' cross lines
                // turn (a bend under CurveMinDeg per sample) |ΔY| × half × turn / (4 × length): the cross lines at different heights are not
                // in one plane either (Vingarvegen, 12 % in a bend: ±7 cm).
                double segLen = math.distance(s[i].P, s[i + 1].P);
                float rot = (float)math.acos(math.clamp(math.dot(st.N[i], st.N[i + 1]), -1, 1));
                float twist = st.Line.Lanes.Half * (math.abs(s[i + 1].Bank - s[i].Bank) * 0.5f + math.abs(s[i + 1].RoadY - s[i].RoadY) * rot / (4f * (float)math.max(segLen, 1)));
                int twistSplit = math.min(TwistMaxSplit, (int)math.ceil(twist / TwistTolerance));
                bool chord = twistSplit > split;   // twist alone: stations on the chord the car's ground uses, cross lines turned gradually
                split = math.max(split, twistSplit);
                if (split < 2 || segLen < 1) continue;
                if (st.Cuts != null)
                {
                    bool near = false;
                    foreach (var c in st.Cuts) if (math.min(math.abs(s[i].S - c.S), math.abs(s[i + 1].S - c.S)) < c.R + 6) near = true;
                    if (near) continue;
                }
                if (st.Gaps != null)
                {
                    // Not across a junction mouth: the side road's rows sit on the edge between the samples.
                    bool near = false;
                    float lo = math.min(s[i].S, s[i + 1].S) - 1, hi = math.max(s[i].S, s[i + 1].S) + 1;
                    foreach (var (a, b, _) in st.Gaps) if (b > lo && a < hi) near = true;
                    if (near) continue;
                }
                double2 p1 = s[i].P, p2 = s[i + 1].P;
                double2 p0 = i > 0 ? s[i - 1].P : 2 * p1 - p2, p3 = i + 2 < n ? s[i + 2].P : 2 * p2 - p1;
                float in1 = Tunnels.InsideWeight(s[i]), in2 = Tunnels.InsideWeight(s[i + 1]);
                for (int k = 1; k < split; k++)
                {
                    double t = (double)k / split, t2 = t * t, t3 = t2 * t;
                    var p = chord ? math.lerp(p1, p2, t) : 0.5 * (2 * p1 + (p2 - p0) * t + (2 * p0 - 5 * p1 + 4 * p2 - p3) * t2 + (3 * p1 - p0 - 3 * p2 + p3) * t3);
                    var d = chord ? math.normalizesafe(p2 - p1) : math.normalizesafe(0.5 * ((p2 - p0) + 2 * (2 * p0 - 5 * p1 + 4 * p2 - p3) * t + 3 * (3 * p1 - p0 - 3 * p2 + p3) * t2), math.normalizesafe(p2 - p1));
                    float ft = (float)t;
                    double2 nrm = chord ? math.normalizesafe(math.lerp(st.N[i], st.N[i + 1], t), new double2(-d.y, d.x)) : new double2(-d.y, d.x);
                    float scale = chord ? math.lerp(st.Scale[i], st.Scale[i + 1], ft) : 1f;
                    extra.Add(new Station { P = p, N = nrm, Scale = scale, Y = math.lerp(s[i].RoadY, s[i + 1].RoadY, ft), B = math.lerp(s[i].Bank, s[i + 1].Bank, ft), S = math.lerp(s[i].S, s[i + 1].S, ft), Inside = math.lerp(in1, in2, ft) });
                }
            }
        }

        /// <summary>The turn (degrees) between two unit directions; 0 for any under ~8° (no acos: Curves only compares it with <see cref="CurveMinDeg"/>).</summary>
        static float Turn(double2 a, double2 b)
        {
            double c = math.dot(a, b);
            return c >= 0.99 ? 0 : math.degrees((float)math.acos(math.clamp(c, -1, 1)));
        }

        static Station Interp(Strip st, float at)
        {
            var s = st.Smp;
            int i = SegmentAt(s, at);
            if (i >= 0)
            {
                float d = s[i + 1].S - s[i].S, t = d > 1e-6f ? (at - s[i].S) / d : 0;
                var dir = math.normalizesafe(s[i + 1].P - s[i].P, new double2(1, 0));
                return new Station
                {
                    P = math.lerp(s[i].P, s[i + 1].P, t), N = new double2(-dir.y, dir.x), Scale = 1, Y = math.lerp(s[i].RoadY, s[i + 1].RoadY, t), B = math.lerp(s[i].Bank, s[i + 1].Bank, t), S = at,
                    Inside = math.lerp(Tunnels.InsideWeight(s[i]), Tunnels.InsideWeight(s[i + 1]), t),
                };
            }
            var last = s[s.Count - 1];
            return new Station { P = last.P, N = st.N[s.Count - 1], Scale = 1, Y = last.RoadY, B = last.Bank, S = at };
        }
    }
}
