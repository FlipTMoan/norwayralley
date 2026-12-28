using System.Collections.Generic;
using System.Linq;
using Rally.Core;
using Unity.Mathematics;

namespace Rally.Roads
{
    /// <summary>
    /// Junctions of the ribbon (plan_20261122_smooth_crossings P1 + P2, tasks/norms_20261123_vegvesen_roads.md), from the shared OSM nodes
    /// (<see cref="RoadJunctions"/>), not from Covered and the grading order.
    /// <para><b>Priority</b> (a give-way junction): the through pair is drawn unbroken. Each side arm ends at a cut past its two corner
    /// fillets; between the cut and the main road's carriageway edge a <b>mouth polygon</b> fills the side road's end and both fillets
    /// (circles tangent to the side road's and the main road's carriageway edges, found on those edges as the ribbons draw them). The main
    /// road gets a station at each tangent point and leaves its shoulder and skirt out between them; the cut is one cross-section that the
    /// side road's ribbon and the polygon share. So every seam is closed by construction.</para>
    /// <para><b>Crossing</b> (no through road): every arm ends at its cut and one polygon fills the node, with a fillet between each pair of
    /// neighbouring arms.</para>
    /// <para>A polygon has kerb, shoulder and skirt rings like the ribbon's rows, an inner ring 1 m inside the kerb (so the kerb line
    /// 0.3–0.75 m in, RoadConstants.EdgeInset, is exact) and an ear-clipped inside; heights are the ribbons' at the seams and run between them along the fillets. Rally/Road knows
    /// its vertices by UV1.y &lt; 0: UV0.x = metres inside the kerb, UV2 = the give-way coordinates.</para>
    /// </summary>
    public static partial class RibbonMesh
    {
        /// <summary>Optional: the control of a side arm at a junction node (key, arm), e.g. traffic signals or a stop sign from NVDB; null or
        /// <see cref="JunctionControl.Auto"/> lets <see cref="RoadMarkings.Control"/> decide.</summary>
        public static System.Func<long, JunctionArm, JunctionControl> NodeControl;

        /// <summary>Every priority junction as one piece (<see cref="JunctionKind.Piece"/>), not only those whose side arms' mouths cannot be
        /// cut (plan_20261124_junction_templates §4: both settings measured).</summary>
        public static bool AllPieces = false;

        /// <summary>Fillets below this radius are left as a sharp corner (their shoulder and skirt rings would fold round the centre).</summary>
        public const float MinFillet = 3f;
        /// <summary>A cut or tangent point further than this from its node is not cut here (Fallback).</summary>
        public const float MaxTrim = 25f;
        /// <summary>Arcs are drawn in steps that leave at most <see cref="ArcSag"/> between chord and circle, at most this (degrees), at least two.</summary>
        const float ArcStepDeg = 22.5f, ArcSag = 0.05f;

        // ---- Plans ----------------------------------------------------------------------------------------------------------------

        /// <summary>A main road's piece at a junction: a through arm's strip, its samples within <see cref="RoadJunctions.ArmReach"/> of
        /// the node (J0..J1), and the side of it (along ∓N) a side road leaves on.</summary>
        struct Piece { public int Strip, J0, J1, Side; }

        /// <summary>A junction being planned: Priority (its main road's pieces, its side arms kept for the retries with smaller kerb radii,
        /// the mouths) or Crossing (its cuts and the one polygon), or why it cannot be cut cleanly.</summary>
        sealed class NodePlan
        {
            public RoadJunction J; public Piece[] Pieces; public float HalfM; public int KmhM;
            public readonly List<SideArm> Arms = new List<SideArm>(2);
            public List<MouthPlan> Mouths; public string Fail;
            public CrossPlan Cross;
            /// <summary>A Crossing that cannot be cut (a shallow fork, a cluster): every arm runs to the node, one under another by layer.</summary>
            public bool UnderAll;
            /// <summary>A priority junction drawn as one piece (<see cref="JunctionKind.Piece"/>).</summary>
            public bool Piece;
            /// <summary>Per arm (index in <see cref="RoadJunction.Arms"/>): its cut exactly this far out (a cluster's joining way, cut where it
            /// meets the next node's piece), else 0.</summary>
            public float[] CutAt;
            /// <summary>Part of a merged cluster (<see cref="UCluster"/>): its polygons and decals are not written, the cluster's surface is.</summary>
            public bool InUnion;
        }

        /// <summary>What a side arm's mouth needs that does not depend on the kerb radius: the side of each main piece it leaves on, the main
        /// road's carriageway edge on that side (per piece, index i − J0), where the side road's centre line crosses it (<see cref="XE"/>, at S
        /// <see cref="SE"/>, the side road's own direction there <see cref="TSE"/>, the edge's <see cref="EdgeDir"/>), the side road's rows from
        /// the node out; or why it cannot be cut (<see cref="Fail"/>).</summary>
        sealed class SideArm
        {
            public JunctionArm Arm; public int Strip; public Piece[] Pieces; public double2[][] EdgeLine;
            public double2 XE, TSE, EdgeDir; public float SE; public int Kmh;
            public Walk W; public string Fail;
            /// <summary>It merges (<see cref="JunctionKind.Merge"/>): no cut, no polygon.</summary>
            public bool Merge;
            /// <summary>It runs under the main road because its mouth could not be cut (not a merge, not a cluster arm).</summary>
            public bool Converted;
        }

        /// <summary>One side arm's mouth: its cut, the main road's corner stations and shoulder gaps, the edge line's mode across the mouth
        /// (0 broken, 1 dashed, 2 solid), the polygon and the two kerb radii.</summary>
        sealed class MouthPlan
        {
            public int Strip; public bool Forward; public float SN; public Cut Cut; public int Mode;
            public readonly List<(int strip, Station t)> Tangents = new List<(int, Station)>(2);
            public readonly List<(int strip, float lo, float hi, int side)> Gaps = new List<(int, float, float, int)>(2);
            public JPoly Poly; public float RL, RR;
            /// <summary>A merging arm (<see cref="SideArm.Merge"/>): no cut, no polygon, no shoulder gap; the main road's edge line takes
            /// <see cref="Mode"/> over <see cref="EdgeOnly"/> (main strip, S range, side).</summary>
            public bool Merge;
            public readonly List<(int strip, float lo, float hi, int side)> EdgeOnly = new List<(int, float, float, int)>(2);
        }

        /// <summary>A Crossing node's cuts (one per arm) and the polygon.</summary>
        sealed class CrossPlan
        {
            public readonly List<(int strip, bool forward, float sn, Cut cut)> Cuts = new List<(int, bool, float, Cut)>(4);
            public JPoly Poly; public readonly List<float> Radii = new List<float>(4);
            /// <summary>A priority piece's markings over it: the main road's carriageway (ribbon UVs) and the side arms' give-way quads.</summary>
            public readonly List<JPoly> Decals = new List<JPoly>(3);
            /// <summary>A cluster's joining ways: their cut (shared with the next node's piece) is a seam, but the run stays drawn under the
            /// pieces (one depth layer down), so the middle of a cluster that no piece's corner reaches (a dual road's crossing) is paved.</summary>
            public readonly List<Cut> KeepDrawn = new List<Cut>(2);
        }

        /// <summary>A junction polygon's vertices and triangles in the build's scratch (<see cref="jv"/>, <see cref="jt"/>), emitted by the tile
        /// that owns its node.</summary>
        sealed class JPoly
        {
            public double2 At; public bool Paved; public int V0, VN, T0, TN; public double2[][] KerbP; public float[][] KerbY; public bool Decal;
            /// <summary>Only its surface inside the kerb is the car's ground (a paved area: its shoulder ring is left to the carve, which is
            /// flattened there by the kerb line; registering it cost a town tile tens of MB).</summary>
            public bool SurfaceOnly;
            /// <summary>Its kerb lines, one after the other, are its whole outline (mouths and crossings; not merged pieces and areas).</summary>
            public bool Outline;
            /// <summary>The ground under a shaped junction: lines along its roads, and the most the ground may reach there and at the kerbs.</summary>
            /// <summary>A crossing's shape, for the markings laid over it.</summary>
            public JunctionShape Shape;
            public double2[][] LineP; public float[][] LineY, LowY;
            /// <summary>Closed to cars (learner mode: <see cref="JunctionPatch.NoCars"/>): a path, a railway bed or a pedestrian square.</summary>
            public bool NoCars;
            /// <summary>A path's or railway bed's outline: its kerb lines are carved flat this far (its own half width + apron), not
            /// <see cref="Rally.World.RoadProfile.FilletFlat"/> (0: a junction piece or paved area, the fillet width).</summary>
            public float KerbFlat;
        }

        /// <summary>The junction polygons of the last <see cref="Build"/> / <see cref="BuildSteps"/> that its tile owns, as the car's ground and the
        /// carve need them (<see cref="RoadGraph.SetJunctionSurfaces"/>); taken by the caller.</summary>
        public static List<JunctionPatch> LastJunctionSurfaces = new List<JunctionPatch>();

        /// <summary>A vertex of a junction polygon (EPSG:25833, height with the lift, UV0–2 as Rally/Road reads them).</summary>
        struct JVert { public double2 P; public float Y; public float2 Uv, Uv1, Uv2; }

        static Blocks<JVert> jv = new Blocks<JVert>(); static int jvN;
        /// <summary>The bounds of the tile being built: a polygon whose node it does not own is checked (both tiles cut alike) but not kept.</summary>
        static Bounds25833? planOwn;
        static Blocks<int> jt = new Blocks<int>(); static int jtN;
        /// <summary>Emit's scratch: a polygon vertex's corner in its <see cref="JunctionPatch"/> (−1: none yet).</summary>
        static int[] patchCorner = new int[4096];

        /// <summary>The run end of an arm at its node (strip, at its start), or null where the way goes on through the node.</summary>
        static (int, bool)? RunEnd(List<Strip> strips, int[] stripOf, JunctionArm a)
        {
            int si = stripOf[a.Line];
            if (si < 0) return null;
            var s = strips[si].Smp;
            if (a.Forward && math.abs(s[0].S - a.S) < 0.01f) return (si, true);
            if (!a.Forward && math.abs(s[s.Count - 1].S - a.S) < 0.01f) return (si, false);
            return null;
        }

        /// <summary>The run ends at Priority and Crossing nodes (decided there: no position-matched mitre, no <see cref="EndsOnOtherRoads"/>),
        /// and the through pairs of two run ends, which are mitred.</summary>
        static HashSet<(int, bool)> JunctionEnds(List<Strip> strips, int[] stripOf, List<RoadJunction> junctions, out List<(int, bool, int, bool)> pairs)
        {
            var ends = new HashSet<(int, bool)>();
            pairs = new List<(int, bool, int, bool)>();
            foreach (var j in junctions) if (j.Kind != JunctionKind.Fallback) EndsAt(strips, stripOf, j, ends, pairs);
            return ends;
        }

        static void EndsAt(List<Strip> strips, int[] stripOf, RoadJunction j, HashSet<(int, bool)> ends, List<(int, bool, int, bool)> pairs)
        {
            (int, bool)? ta = null, tb = null;
            int through = 0;
            foreach (var a in j.Arms)
            {
                var e = RunEnd(strips, stripOf, a);
                if (e.HasValue) ends.Add(e.Value);
                if (a.Through) { if (through++ == 0) ta = e; else tb = e; }
            }
            if (pairs != null && ta.HasValue && tb.HasValue) pairs.Add((ta.Value.Item1, ta.Value.Item2, tb.Value.Item1, tb.Value.Item2));
        }

        /// <summary>A run's speed limit: OSM <c>maxspeed</c>, else the zone the game knows (NVDB, <paramref name="zone"/> at the run's middle; asked
        /// for two-lane roads only, the ones with markings), else the class default.</summary>
        static int KmhOf(RoadPolyline l, System.Func<double2, int> zone)
        {
            if (l.Kmh > 0) return l.Kmh;
            if (zone != null && RoadConstants.IsTwoLane(l.Lanes.Half) && l.Samples != null && l.Samples.Count > 0)
            {
                int z = zone(l.Samples[l.Samples.Count / 2].P);
                if (z > 0) return z;
            }
            return RoadMarkings.DefaultKmh(l.Kind);
        }

        /// <summary>
        /// Every Priority and Crossing junction: Priority side arms get a mouth (cut, fillets, polygon, the main road's corner stations and
        /// shoulder gaps), a Crossing one polygon. A node where an arm cannot be cut cleanly (it merges at under 32°, the fillets do not fit,
        /// the polygon is not simple, mouths on one side still overlap with the smallest radii) becomes Fallback, untouched. Grading's covered
        /// marks near a junction that is cut here are cleared.
        /// </summary>
        static IEnumerator<bool> PlanJunctionsIt(List<Strip> strips, int[] stripOf, List<RoadJunction> junctions, System.Func<double2, int> zone, Box<List<NodePlan>> result)
        {
            jvN = 0; jtN = 0; walkN = 0;
            // Run ends by position: a main road's piece goes on through a joint into the run that continues it.
            var ends = new Dictionary<long, List<(int, bool)>>(LongKeys.Comparer);
            for (int i = 0; i < strips.Count; i++)
            {
                var s = strips[i].Smp;
                Add(ends, s[0].P, (i, true));
                Add(ends, s[s.Count - 1].P, (i, false));
            }
            var compound = PlanClusters(strips, stripOf, ends, junctions, zone, out var members);
            var nodes = new List<NodePlan>();
            foreach (var j in junctions)
            {
                if (Over()) yield return true;   // a frame apart (BuildSteps): node by node
                if (j.Kind == JunctionKind.Fallback || members.Contains(j.Key)) continue;
                var node = new NodePlan { J = j };
                if (j.Kind == JunctionKind.Crossing)
                {
                    if (!j.Under) PlanCrossing(strips, stripOf, node, zone);
                    if (j.Under || node.Fail != null)
                    {
                        j.Reason ??= node.Fail;
                        node.Fail = null; node.Cross = null; node.UnderAll = true;
                    }
                    nodes.Add(node); continue;
                }
                node.Pieces = Pieces(strips, stripOf, ends, j, out node.HalfM);
                foreach (var a in j.Arms) if (a.Through) node.KmhM = math.max(node.KmhM, KmhOf(strips[stripOf[a.Line]].Line, zone));
                if (AllPieces && TryPiece(strips, stripOf, node, zone)) { nodes.Add(node); continue; }
                PlanNode(strips, stripOf, node, 1f, zone);
                nodes.Add(node);
            }
            // Pieces whose cuts overlap another junction's (nodes a few metres apart along one road): the mouth template instead, whose
            // mouths share the main road's ribbon and are checked against each other below.
            foreach (var node in ResolvePieceOverlaps(nodes, compound)) { node.Piece = false; node.Cross = null; node.Fail = null; PlanNode(strips, stripOf, node, 1f, zone); }
            // Side roads a few metres apart on one side of a main road (driveways): their mouths would overlap. Smaller kerb radii there,
            // and Fallback where they still do.
            for (int round = 0; round <= RadiusRetries.Length; round++)
            {
                var spans = new List<(int strip, int side, float lo, float hi, int node)>();
                for (int n = 0; n < nodes.Count; n++)
                    if (nodes[n].Fail == null && nodes[n].Mouths != null)
                        foreach (var c in nodes[n].Mouths) foreach (var (si, lo, hi, side) in c.Gaps) spans.Add((si, side, lo, hi, n));
                spans.Sort((a, b) => a.strip != b.strip ? a.strip.CompareTo(b.strip) : a.side != b.side ? a.side.CompareTo(b.side) : a.lo.CompareTo(b.lo));
                var again = new SortedSet<int>();
                for (int k = 0; k + 1 < spans.Count; k++)
                    for (int m = k + 1; m < spans.Count && spans[m].strip == spans[k].strip && spans[m].side == spans[k].side && spans[m].lo < spans[k].hi - 0.05f; m++)
                    { again.Add(spans[k].node); again.Add(spans[m].node); }
                if (again.Count == 0) break;
                foreach (var n in again)
                {
                    if (round == RadiusRetries.Length)
                    {
                        // Still overlapping with sharp corners: its side arms run under the main road instead.
                        nodes[n].J.Reason ??= "mouths overlap";
                        foreach (var arm in nodes[n].Arms) if (arm.Strip >= 0) { arm.Merge = true; arm.Converted = true; arm.Fail = null; }
                        PlanNode(strips, stripOf, nodes[n], 0f, zone);
                    }
                    else PlanNode(strips, stripOf, nodes[n], RadiusRetries[round], zone);
                }
            }
            // A priority node whose side arms could not all be cut (they would run under the main road) is one piece instead, where it builds.
            // All tried first, then one overlap check (one per node was quadratic in a town tile's merges).
            var tried = new List<(NodePlan node, List<MouthPlan> keep)>();
            foreach (var node in nodes)
            {
                if (Over()) yield return true;
                if (node.Fail != null || node.Piece || node.Mouths == null || node.J.Kind != JunctionKind.Priority) continue;
                bool converted = false;
                foreach (var arm in node.Arms) converted |= arm.Converted || arm.Merge && !arm.Arm.Butt;   // a merge: a taper piece
                if (!converted) continue;
                var keep = node.Mouths;
                if (!TryPiece(strips, stripOf, node, zone)) { node.Mouths = keep; node.Fail = null; node.Cross = null; continue; }
                tried.Add((node, keep));
            }
            if (tried.Count > 0)
            {
                // Overlapping tries go back to their mouths, the rest are checked again (a reverted one no longer blocks its neighbour).
                for (int round = 0; round < 3; round++)
                {
                    var bad = ResolvePieceOverlaps(nodes, compound);
                    bool any = false;
                    foreach (var (node, keep) in tried) if (node.Piece && bad.Contains(node)) { node.Piece = false; node.Cross = null; node.Mouths = keep; any = true; }
                    if (!any) break;
                }
            }
            var list = new List<NodePlan>(compound);
            foreach (var c in compound) if (c.Cross != null) ClearCuts(strips, c.Cross);
            foreach (var node in nodes)
            {
                if (node.Fail != null) { RoadJunctions.Fall(node.J, node.Fail); continue; }
                ClearCovered(strips, stripOf, node);
                list.Add(node);
                if (node.UnderAll) { node.J.Kind = JunctionKind.Merge; node.J.Radii = new List<float>(); continue; }
                if (node.Piece) node.J.Kind = JunctionKind.Piece;
                node.J.Radii = new List<float>(4);
                if (node.Mouths != null)
                {
                    bool allMerge = node.Mouths.Count > 0;
                    foreach (var m in node.Mouths) { if (m.Merge) continue; allMerge = false; node.J.Radii.Add(m.RL); node.J.Radii.Add(m.RR); }
                    if (allMerge) node.J.Kind = JunctionKind.Merge;
                }
                if (node.Cross != null) node.J.Radii.AddRange(node.Cross.Radii);
            }
            result.Value = list;
        }

        /// <summary>The kerb radius fractions tried for mouths that overlap (<see cref="PlanJunctions"/>); each mouth also tries <see cref="RadiusTries"/>
        /// when its fillets do not fit.</summary>
        static readonly float[] RadiusRetries = { 0.5f, 0f }, RadiusTries = { 1f, 0.6f, 0.35f, 0f };

        /// <summary>The main road's pieces at a node: each through arm's strip (its samples within reach of the node), and where an arm's run
        /// ends within reach at a joint (one other run ends there, of about the same width), the run that continues it.</summary>
        static Piece[] Pieces(List<Strip> strips, int[] stripOf, Dictionary<long, List<(int, bool)>> ends, RoadJunction j, out float halfM)
        {
            var pieces = new List<Piece>(3);
            halfM = 0;
            void AddPiece(int si, float sAt, float reach)
            {
                foreach (var pc in pieces) if (pc.Strip == si) return;
                var s = strips[si].Smp;
                int j0 = s.Count - 1, j1 = 0;
                for (int i = 0; i < s.Count; i++) if (math.abs(s[i].S - sAt) <= reach) { j0 = math.min(j0, i); j1 = math.max(j1, i); }
                // Also the segment the node lies in when no sample is within reach of it.
                for (int i = 0; i + 1 < s.Count; i++) if (s[i].S <= sAt && s[i + 1].S >= sAt) { j0 = math.min(j0, i); j1 = math.max(j1, i + 1); }
                if (j1 > j0) pieces.Add(new Piece { Strip = si, J0 = j0, J1 = j1 });
            }
            foreach (var a in j.Arms)
            {
                if (!a.Through) continue;
                int si = stripOf[a.Line];
                halfM = math.max(halfM, a.Half);   // the wider of the two sides (they may differ: RoadConstants.SameRoad)
                AddPiece(si, a.S, (float)RoadJunctions.ArmReach);
                var s = strips[si].Smp;
                var end = a.Forward ? s[s.Count - 1] : s[0];
                float left = (float)RoadJunctions.ArmReach - math.abs(end.S - a.S);
                if (left <= 0 || !ends.TryGetValue(EndKey(end.P), out var at) || at.Count != 2) continue;
                foreach (var (oi, ostart) in at)
                {
                    if (oi == si || !RoadConstants.SameRoad(strips[oi].Line.Lanes.Half, a.Half)) continue;
                    var os = strips[oi].Smp;
                    AddPiece(oi, ostart ? os[0].S : os[os.Count - 1].S, left);
                }
            }
            return pieces.ToArray();
        }

        /// <summary>The mouths of every side arm of a Priority node with kerb radii at most <paramref name="rf"/> of the norm's
        /// (<see cref="NodePlan.Mouths"/>); null and a reason (<see cref="NodePlan.Fail"/>) when one cannot be cut cleanly. Each side arm's lines
        /// are worked out on the first call only.</summary>
        static void PlanNode(List<Strip> strips, int[] stripOf, NodePlan node, float rf, System.Func<double2, int> zone)
        {
            string fail = node.Pieces.Length == 0 ? "no main road piece" : null;
            var mouths = new List<MouthPlan>();
            int k = 0;
            foreach (var a in node.J.Arms)
            {
                if (a.Through || fail != null) continue;
                if (k == node.Arms.Count)
                {
                    var sa = a.Butt || Merges(node.J, a) ? new SideArm { Arm = a, Strip = stripOf[a.Line], Merge = true } : SideArmAt(strips, stripOf[a.Line], a, node.Pieces, node.HalfM, zone);
                    node.Arms.Add(sa);
                }
                var arm = node.Arms[k++];
                fail = arm.Fail;
                var c = fail != null ? null : arm.Merge ? MergeMouth(strips, node, arm) : PlanMouth(strips, node, arm, rf, out fail);
                // A side arm that cannot be cut cleanly (no corner fits, it ends within its cut, its polygon is not simple, it does not reach
                // the main road's edge) runs under the main road instead, square to it (its reason kept on the junction).
                if (c == null && fail != null && arm.Strip >= 0 && node.Pieces.Length > 0)
                {
                    node.J.Reason ??= fail;
                    arm.Merge = true; arm.Converted = true; arm.Fail = null; fail = null;
                    c = MergeMouth(strips, node, arm);
                }
                if (c != null) mouths.Add(c);
            }
            node.Fail = fail;
            node.Mouths = fail != null ? null : mouths;
        }

        /// <summary>The radius-independent part of a side arm's mouth (<see cref="SideArm"/>).</summary>
        static SideArm SideArmAt(List<Strip> strips, int si, JunctionArm a, Piece[] shared, float halfM, System.Func<double2, int> zone)
        {
            var st = strips[si];
            var arm = new SideArm { Arm = a, Strip = si, Kmh = KmhOf(st.Line, zone) };
            // The side of each main piece the side road leaves on (3 m out along it).
            var q3 = a.At + a.Dir * 3;
            var pieces = new Piece[shared.Length];
            for (int k = 0; k < pieces.Length; k++)
            {
                var pc = shared[k]; var m = strips[pc.Strip].Smp;
                double best = double.MaxValue; int side = 1;
                for (int i = pc.J0; i < pc.J1; i++)
                {
                    double2 a0 = m[i].P, ab = m[i + 1].P - a0; double l2 = math.lengthsq(ab);
                    if (l2 < 1e-9) continue;
                    double d = math.distancesq(q3, a0 + ab * math.saturate(math.dot(q3 - a0, ab) / l2));
                    if (d < best) { best = d; side = math.dot(q3 - a0, new double2(-ab.y, ab.x)) >= 0 ? 1 : -1; }
                }
                pc.Side = side; pieces[k] = pc;
            }
            // The main road's carriageway edge on that side, per piece (index i - J0).
            var edgeLine = new double2[pieces.Length][];
            for (int k = 0; k < pieces.Length; k++)
            {
                int n = pieces[k].J1 - pieces[k].J0 + 1;
                edgeLine[k] = new double2[n];
                for (int i = 0; i < n; i++) edgeLine[k][i] = OnLine(strips, pieces[k], pieces[k].J0 + i);
            }
            arm.Pieces = pieces; arm.EdgeLine = edgeLine;
            arm.W = WalkOut(strips, si, a);
            var w = arm.W;
            if (w.N < 2) { arm.Fail = "side arm too short"; return arm; }
            // Where the side road's centre first crosses the main road's edge.
            bool found = false;
            for (int p = 0; p + 1 < w.N && !found; p++)
            {
                double2 p0 = w.C[p], p1 = w.C[p + 1], lo = math.min(p0, p1), hi = math.max(p0, p1);
                double bestT = double.MaxValue;
                for (int k = 0; k < pieces.Length; k++)
                    for (int i = 0; i + 1 < edgeLine[k].Length; i++)
                    {
                        double2 q0 = edgeLine[k][i], q1 = edgeLine[k][i + 1];
                        if (math.any(math.min(q0, q1) > hi + 0.01) || math.any(math.max(q0, q1) < lo - 0.01)) continue;
                        if (!Cross(p0, p1, q0, q1, out double t) || t >= bestT) continue;
                        bestT = t; arm.XE = math.lerp(p0, p1, t); arm.SE = math.lerp(w.S[p], w.S[p + 1], (float)t);
                        arm.EdgeDir = math.normalizesafe(q1 - q0);
                        var d = math.normalizesafe(p1 - p0);
                        arm.TSE = a.Forward ? d : -d;   // the run's own direction
                        found = true;
                    }
            }
            if (!found) { arm.Fail = "side arm does not reach the edge"; return arm; }
            // A road merging at a shallow angle runs along the edge for metres: left to the old mouths (and to P4's taper wedge). Also by
            // the arms' directions at the node (the edge crossing of a merge can be on a bend of the plan line).
            if (math.abs(math.dot(arm.TSE, arm.EdgeDir)) > MergeCos) arm.Merge = true;
            return arm;
        }

        /// <summary>Junction nodes joined by a way at most this long, one of them in a cluster, are one compound piece.</summary>
        public const float JoinR = 20f;

        /// <summary>
        /// Clusters (plan_20261124_junction_templates §2.5): nodes in a cluster (<see cref="RoadJunction.Reason"/> "cluster") and the junction
        /// nodes joined to them by a way of at most <see cref="JoinR"/> are grouped; each group (2–6 nodes) becomes one piece whose arms are the
        /// external ways (<see cref="PlanCompound"/>). Returns the groups' plans (one with the piece, owned by the node with the lowest key; the
        /// others empty) and their nodes' keys; a group whose piece cannot be built is left to its nodes.
        /// </summary>
        static List<NodePlan> PlanClusters(List<Strip> strips, int[] stripOf, Dictionary<long, List<(int, bool)>> ends, List<RoadJunction> junctions, System.Func<double2, int> zone, out HashSet<long> members)
        {
            members = new HashSet<long>(LongKeys.Comparer);
            var result = new List<NodePlan>();
            var byKey = new Dictionary<long, RoadJunction>(LongKeys.Comparer);
            foreach (var j in junctions) if (j.Kind != JunctionKind.Fallback) byKey[j.Key] = j;
            var parent = new Dictionary<long, long>(LongKeys.Comparer);
            long Root(long k) { while (parent[k] != k) k = parent[k] = parent[parent[k]]; return k; }
            void Join(long a, long b) { if (!parent.ContainsKey(a)) parent[a] = a; if (!parent.ContainsKey(b)) parent[b] = b; long ra = Root(a), rb = Root(b); if (ra != rb) { if (ra < rb) parent[rb] = ra; else parent[ra] = rb; } }
            foreach (var j in junctions)
            {
                if (j.Kind == JunctionKind.Fallback || j.Reason != "cluster") continue;
                if (!parent.ContainsKey(j.Key)) parent[j.Key] = j.Key;
                foreach (var a in j.Arms)
                {
                    if (stripOf[a.Line] < 0) continue;
                    var l = strips[stripOf[a.Line]].Line;
                    if (l.Nodes == null) continue;
                    foreach (var (k, s) in l.Nodes)
                    {
                        if (k == j.Key || !byKey.ContainsKey(k)) continue;
                        float d = a.Forward ? s - a.S : a.S - s;
                        if (d > 0.01f && d <= JoinR) Join(j.Key, k);
                    }
                }
            }
            var groups = new SortedDictionary<long, List<RoadJunction>>();
            foreach (var k in new List<long>(parent.Keys)) { long r = Root(k); if (!groups.TryGetValue(r, out var g)) groups[r] = g = new List<RoadJunction>(); g.Add(byKey[k]); }
            foreach (var g in groups.Values)
            {
                if (g.Count < 2 || g.Count > 6) continue;
                g.Sort((x, y) => x.Key.CompareTo(y.Key));
                // Each node its own piece, the joining ways cut where the pieces meet; else one compound piece.
                var own = PlanMembers(strips, stripOf, ends, g, zone);
                if (own != null)
                {
                    foreach (var m in own) { members.Add(m.J.Key); m.J.Kind = JunctionKind.Piece; m.J.Reason = "cluster"; m.J.Radii = new List<float>(m.Cross.Radii); }
                    result.AddRange(own);
                    continue;
                }
            }
            return result;
        }

        /// <summary>
        /// A cluster with each node as its own piece (the N-arm generator): a joining way is cut at the middle of its stretch between the two
        /// nodes, the same station for both, so the two pieces share that seam exactly (no ribbon between); corners next to it must fit in
        /// half the stretch. Each piece keeps its own markings (a priority node's overlay and give-way lines). Null when one cannot be built.
        /// </summary>
        static List<NodePlan> PlanMembers(List<Strip> strips, int[] stripOf, Dictionary<long, List<(int, bool)>> ends, List<RoadJunction> g, System.Func<double2, int> zone)
        {
            var keys = new HashSet<long>(LongKeys.Comparer); foreach (var m in g) keys.Add(m.Key);
            var result = new List<NodePlan>(g.Count);
            foreach (var m in g)
            {
                var node = new NodePlan { J = m, CutAt = new float[m.Arms.Count] };
                for (int ai = 0; ai < m.Arms.Count; ai++)
                {
                    var a = m.Arms[ai]; int si = stripOf[a.Line];
                    if (si < 0) return null;
                    var l = strips[si].Line;
                    if (l.Nodes == null) continue;
                    foreach (var (k, s) in l.Nodes)
                    {
                        if (k == m.Key || !keys.Contains(k)) continue;
                        float d = a.Forward ? s - a.S : a.S - s;
                        if (d > 0.01f && d <= JoinR) { node.CutAt[ai] = d * 0.5f; break; }
                    }
                }
                if (m.Kind == JunctionKind.Priority) node.Pieces = Pieces(strips, stripOf, ends, m, out node.HalfM);
                PlanCrossing(strips, stripOf, node, zone);
                if (node.Fail != null || node.Cross == null) return null;
                node.Piece = true;
                result.Add(node);
            }
            return result;
        }

        /// <summary>
        /// A priority node as one piece (<see cref="JunctionKind.Piece"/>): the N-arm generator (<see cref="PlanCrossing"/>) cuts every arm, the
        /// main road's too, at its set-back. Not for nodes with a merging or a cluster arm (their templates come later). False (and the node
        /// as it was) when the piece cannot be built.
        /// </summary>
        static bool TryPiece(List<Strip> strips, int[] stripOf, NodePlan node, System.Func<double2, int> zone)
        {
            foreach (var a in node.J.Arms) if (!a.Through && a.Butt) return false;
            var mouths = node.Mouths; node.Mouths = null;
            PlanCrossing(strips, stripOf, node, zone);
            if (node.Fail != null || node.Cross == null) { node.Fail = null; node.Cross = null; node.Mouths = mouths; return false; }
            node.Piece = true;
            return true;
        }

        /// <summary>The height of a piece's surface at p (its triangles; the nearest vertex's outside them).</summary>
        static int pieceYAt;   // the triangle the last lookup hit: decal vertices come in order, so the next one is usually in it or near

        static float PieceY(JPoly poly, double2 p)
        {
            float near = 0; double best = double.MaxValue;
            int nt = poly.TN / 3;
            if (pieceYAt < 0 || pieceYAt >= nt) pieceYAt = 0;
            for (int q = 0; q < nt; q++)
            {
                int ti = (pieceYAt + q) % nt, t = poly.T0 + 3 * ti;
                ref var a = ref jv[jt[t]]; ref var b = ref jv[jt[t + 1]]; ref var c = ref jv[jt[t + 2]];
                if (p.x < math.min(a.P.x, math.min(b.P.x, c.P.x)) - 1e-6 || p.x > math.max(a.P.x, math.max(b.P.x, c.P.x)) + 1e-6
                    || p.y < math.min(a.P.y, math.min(b.P.y, c.P.y)) - 1e-6 || p.y > math.max(a.P.y, math.max(b.P.y, c.P.y)) + 1e-6) continue;
                double2 v0 = b.P - a.P, v1 = c.P - a.P, v2 = p - a.P;
                double den = v0.x * v1.y - v1.x * v0.y;
                if (math.abs(den) < 1e-12) continue;
                double w1 = (v2.x * v1.y - v1.x * v2.y) / den, w2 = (v0.x * v2.y - v2.x * v0.y) / den, w0 = 1 - w1 - w2;
                if (w0 >= -1e-6 && w1 >= -1e-6 && w2 >= -1e-6) { pieceYAt = ti; return (float)(a.Y * w0 + b.Y * w1 + c.Y * w2); }
            }
            for (int i = poly.V0; i < poly.V0 + poly.VN; i++) { double d = math.distancesq(jv[i].P, p); if (d < best) { best = d; near = jv[i].Y; } }
            return near;
        }

        /// <summary>A walk's row at S (between its samples), position and height.</summary>
        static (double2 p, float y) WalkRowAt(Walk w, int row, float s)
        {
            float d = math.abs(s - w.S[0]);
            int i = 0; while (i + 2 < w.N && math.abs(w.S[i + 1] - w.S[0]) < d) i++;
            float ds = w.S[i + 1] - w.S[i], tt = math.abs(ds) > 1e-6f ? math.saturate((s - w.S[i]) / ds) : 0;
            return (math.lerp(w.Row(i, row), w.Row(i + 1, row), tt), math.lerp(w.RowY(i, row), w.RowY(i + 1, row), tt));
        }

        /// <summary>A decal's lift over its piece: the piece's ear-clipped triangles are not one plane, and a decal sampled every
        /// <see cref="DecalStep"/> must stay over their creases (markings 3 cm proud do not show).</summary>
        const float DecalLift = 0.03f, DecalStep = 2.5f;

        /// <summary>A decal polygon's vertex (on a piece, <see cref="DecalLift"/> over its surface).</summary>
        static void DecalVertex(JPoly piece, double2 p, float2 uv, float2 uv1, float2 uv2)
        {
            jv.Room(jvN + 1);
            jv[jvN++] = new JVert { P = p, Y = PieceY(piece, p) + DecalLift, Uv = uv, Uv1 = uv1, Uv2 = uv2 };
        }

        static void DecalTri(int a, int b, int c)   // counter-clockwise in (E, N), written clockwise (Unity's front face)
        {
            jt.Room(jtN + 3);
            jt[jtN++] = a; jt[jtN++] = c; jt[jtN++] = b;
        }

        /// <summary>
        /// A priority piece's markings (decals one depth layer over it): the main road's carriageway from one through arm's cut to the other's,
        /// with the ribbon's own UVs (its centre line and edge lines run on; the edge line dashed — an access: solid — across the side arms on
        /// either side: UV2 mouths over the stretch between the tangent points of the corners next to them), and a give-way quad per side arm that
        /// gives way.
        /// </summary>
        static void PieceDecals(List<Strip> strips, NodePlan node, List<int> order, Walk[] walks, Corner[] corners, bool[] straight, Station[] cuts, int[] kmh, System.Func<double2, int> zone, CrossPlan plan)
        {
            var j = node.J; int n = walks.Length;
            int kA = -1, kB = -1;
            for (int k = 0; k < n; k++) if (j.Arms[order[k]].Through) { if (kA < 0) kA = k; else kB = k; }
            if (kA < 0 || kB < 0) return;
            var piece = plan.Poly;
            // Side arms between A and B going counter-clockwise lie on A's left looking out (the overlay runs from A's cut in to the node and out
            // along B: their side is its right); those between B and A on its left.
            bool any(int from, int to) => (from + 1) % n != to;
            bool access(int from, int to) { bool acc = true; for (int k = (from + 1) % n; k != to; k = (k + 1) % n) acc &= RoadMarkings.IsAccess(strips[walks[k].Strip].Line.Kind); return acc; }
            // Mouth spans in the overlay's along coordinate t (metres from the node, negative on A).
            bool rightM = any(kA, kB), leftM = any(kB, kA);
            float rLo = rightM ? -(straight[kA] ? 0 : corners[kA].DistA) : 0, rHi = rightM ? (straight[(kB + n - 1) % n] ? 0 : corners[(kB + n - 1) % n].DistB) : 0;
            float lLo = leftM ? -(straight[(kA + n - 1) % n] ? 0 : corners[(kA + n - 1) % n].DistB) : 0, lHi = leftM ? (straight[kB] ? 0 : corners[kB].DistA) : 0;
            int rMode = access(kA, kB) ? 2 : 1, lMode = access(kB, kA) ? 2 : 1;
            float Mouth(bool on, float lo, float hi, int mode, float t)
            {
                if (!on || hi - lo < 0.1f) return NoMouth;
                float c = (lo + hi) * 0.5f, h = (hi - lo) * 0.5f, m = (t - c) / h;
                if (math.abs(m) > 1.05f) m = 60f * math.sign(m);
                return m + MouthModeStep * mode;
            }
            var poly = new JPoly { At = j.P, Paved = piece.Paved, V0 = jvN, T0 = jtN, Decal = true };
            int prevL = -1; float prevS = 0, prevT = 0; Walk prevW = null;
            void Row(Walk w, int sg, float s, float t, int code, float half)
            {
                // sg: +1 on B (left looking out = the overlay's left), −1 on A (its right looking out = the overlay's left). Three columns
                // (left edge, centre, right edge).
                var (pl, _) = WalkRowAt(w, w.EdgeRow(sg), s);
                var (pr, _) = WalkRowAt(w, w.EdgeRow(-sg), s);
                float v = WalkV(w, s);
                var uv1 = new float2(half + 16 * code, 0);
                var uv2 = new float2(Mouth(leftM, lLo, lHi, lMode, t), Mouth(rightM, rLo, rHi, rMode, t));
                int l = jvN;
                DecalVertex(piece, pl, new float2(0, v), uv1, uv2);
                DecalVertex(piece, (pl + pr) * 0.5, new float2(0.5f, v), uv1, uv2);
                DecalVertex(piece, pr, new float2(1, v), uv1, uv2);
                if (prevL >= 0)
                    for (int c = 0; c < 2; c++) { DecalTri(prevL + c, prevL + c + 1, l + c + 1); DecalTri(prevL + c, l + c + 1, l + c); }
                prevL = l;
            }
            // A station, with rows every DecalStep back to the previous one on the same walk.
            void Station(Walk w, int sg, float s, float t, int code, float half)
            {
                if (prevW == w && prevL >= 0)
                {
                    int steps = (int)math.ceil(math.abs(t - prevT) / DecalStep);
                    for (int k = 1; k < steps; k++) { float f = (float)k / steps; Row(w, sg, math.lerp(prevS, s, f), math.lerp(prevT, t, f), code, half); }
                }
                Row(w, sg, s, t, code, half);
                prevW = w; prevS = s; prevT = t;
            }
            int Code(Walk w, float s)
            {
                var st = strips[w.Strip]; var line = st.Line; int km = KmhOf(line, zone);
                int seg = math.max(0, SegmentAt(st.Smp, s));
                bool shortSight = st.Smp[seg].ShortSight || st.Smp[math.min(seg + 1, st.Smp.Count - 1)].ShortSight;
                return RoadMarkings.RibbonCode(RoadMarkings.Centre(km, shortSight, line.Oneway != 0 || line.Roundabout), RoadMarkings.Wide(km, line.Lanes.Half)) | line.Style;
            }
            var wa = walks[kA]; var wb = walks[kB];
            float halfA = strips[wa.Strip].Line.Lanes.Half, halfB = strips[wb.Strip].Line.Lanes.Half;
            int codeA = Code(wa, cuts[kA].S), codeB = Code(wb, cuts[kB].S);
            // A: from its cut in to the node (its samples between), then B: from the node out to its cut.
            float sCutA = cuts[kA].S, dA = math.abs(sCutA - wa.S[0]);
            Station(wa, -1, sCutA, -dA, codeA, halfA);
            for (int i = wa.N - 1; i >= 1; i--) { float d = math.abs(wa.S[i] - wa.S[0]); if (d < dA - 0.05f) Station(wa, -1, wa.S[i], -d, codeA, halfA); }
            Station(wa, -1, wa.S[0], 0, codeA, halfA);
            float sCutB = cuts[kB].S, dB = math.abs(sCutB - wb.S[0]);
            for (int i = 1; i < wb.N; i++) { float d = math.abs(wb.S[i] - wb.S[0]); if (d < dB - 0.05f) Station(wb, 1, wb.S[i], d, codeB, halfB); }
            Station(wb, 1, sCutB, dB, codeB, halfB);
            poly.VN = jvN - poly.V0; poly.TN = jtN - poly.T0;
            DrapeDecal(poly, piece); if (poly.TN > 0) plan.Decals.Add(poly);
            // Give-way quads on the side arms.
            double2 tdir = math.normalizesafe(j.Arms[order[kB]].Dir - j.Arms[order[kA]].Dir);
            float halfM = math.max(halfA, halfB);
            bool ring = strips[wa.Strip].Line.Roundabout;
            for (int k = 0; k < n; k++)
            {
                if (k == kA || k == kB) continue;
                if (node.CutAt != null && node.CutAt[order[k]] > 0) continue;   // a cluster's joining way: inside the cluster, no give-way line
                var a = j.Arms[order[k]]; var line = strips[walks[k].Strip].Line; float halfS = line.Lanes.Half;
                double2 o = a.Dir, nOut = new double2(-tdir.y, tdir.x);
                if (math.dot(nOut, o) < 0) nOut = -nOut;
                double sinT = math.dot(o, nOut);
                if (sinT < math.sqrt(1 - MergeCos * MergeCos)) continue;
                var ctl = NodeControl?.Invoke(j.Key, a) ?? JunctionControl.Auto;
                if (ctl == JunctionControl.Auto) ctl = RoadMarkings.Control(line.Kind, line.Paved, RoadConstants.IsTwoLane(halfS), ring);
                int one = line.Oneway * (a.Forward ? 1 : -1);
                if (one > 0 || ctl != JunctionControl.GiveWay && ctl != JunctionControl.Stop) continue;
                bool fullWidth = one < 0 || !RoadConstants.IsTwoLane(halfS);
                int code = RoadMarkings.JunctionCode(ctl, RoadMarkings.Wide(kmh[k], halfS), fullWidth);
                double2 xe = j.P + o * (halfM / sinT);
                double2 nL = new double2(-o.y, o.x), tx = math.dot(tdir, nL) > 0 ? tdir : -tdir;
                var uv1 = new float2(halfS + 16 * code, -1);
                var q = new JPoly { At = j.P, Paved = line.Paved, V0 = jvN, T0 = jtN, Decal = true };
                // 0.6 m inside the kerbs (the piece's own edge lines along them stay visible: straight and round the fillets).
                float xw = (float)((halfS - 0.6f) / sinT);
                // From just before the triangles to the cut (the side road's centre line runs on up to 0.6 m behind them).
                float gCut = math.max(1.75f, (float)(math.abs(cuts[k].S - a.S) * sinT - halfM + RoadConstants.EdgeInset(halfM)) - 0.05f);
                foreach (var g in new[] { 0.85f, gCut })
                    foreach (var x in new[] { -xw, 0f, xw })
                        DecalVertex(piece, xe + o * ((g - RoadConstants.EdgeInset(halfM)) / sinT) + tx * x, new float2(halfS, 0), uv1, new float2(g, x));
                QuadGrid(q.V0, (tx.x * o.y - tx.y * o.x) > 0);
                q.VN = 6; q.TN = 12; DrapeDecal(q, piece);
                plan.Decals.Add(q);
            }
        }

        /// <summary>Triangles of a 2 × 3 vertex grid (rows near / far, columns −x, 0, +x) written at v0; ccw: +x then +g turns left.</summary>
        static void QuadGrid(int v0, bool ccw)
        {
            for (int c = 0; c < 2; c++)
            {
                int a = v0 + c, b = v0 + c + 1, d = v0 + 3 + c, e = v0 + 3 + c + 1;   // near a, b; far d, e
                if (ccw) { DecalTri(a, b, e); DecalTri(a, e, d); } else { DecalTri(a, d, e); DecalTri(a, e, b); }
            }
        }

        /// <summary>A taper piece's arms are cut at most this far out (its nose and a little past it).</summary>
        public const float MaxMergeTrim = 60f;

        /// <summary>How far along a merging side road its nose is looked for (where its carriageway leaves the main road's).</summary>
        public const float MaxMergeNose = 120f;

        /// <summary>
        /// A merging side arm (<see cref="JunctionKind.Merge"/>): the nose is where its carriageway stops touching the main road's (its centre
        /// line the two half widths from the main road's), walking out from the node; the main road's edge line on that side takes the mouth's
        /// mode from the node to the nose, on each main run the node and the nose project onto.
        /// </summary>
        static MouthPlan MergeMouth(List<Strip> strips, NodePlan node, SideArm arm)
        {
            var a = arm.Arm; var st = strips[arm.Strip]; var s = st.Smp;
            float halfS = st.Line.Lanes.Half, apart = node.HalfM + halfS;
            var plan = new MouthPlan { Strip = arm.Strip, Forward = a.Forward, SN = a.S, Merge = true, Mode = RoadMarkings.IsAccess(st.Line.Kind) ? 2 : strips[node.Pieces[0].Strip].Line.Roundabout ? 0 : 1 };
            // The side road's carriageway edges from the node out to the nose (where its centre line is the two half widths off the main
            // road's): the main road's edge line takes the mouth's mode over their projection (a slip road: node to nose; a road meeting it
            // square: its width).
            var foot = new List<double2>(16) { a.At };
            int n = s.Count, i0 = SegmentAt(s, a.S);
            if (i0 < 0) i0 = a.Forward ? 0 : n - 2;
            double2 prev = a.At; double prevD = 0;
            // Where its centre line crosses the main road's carriageway edge (for a give-way line).
            bool edgeFound = false; double2 xe = default; float sxe = 0; double2 dir = default;
            for (int k = 0; k < n; k++)
            {
                int i = a.Forward ? i0 + 1 + k : i0 - k;
                if (i < 0 || i >= n || math.abs(s[i].S - a.S) > MaxMergeNose) break;
                double d = double.MaxValue;
                foreach (var pc in node.Pieces) d = math.min(d, DistToRun(strips[pc.Strip], pc, s[i].P));
                if (!edgeFound && d >= node.HalfM)
                {
                    double te = d - prevD > 1e-6 ? (node.HalfM - prevD) / (d - prevD) : 1;
                    xe = math.lerp(prev, s[i].P, math.saturate(te)); dir = math.normalizesafe(s[i].P - prev);
                    float sPrev = k == 0 ? a.S : s[a.Forward ? i - 1 : i + 1].S;
                    sxe = math.lerp(sPrev, s[i].S, (float)math.saturate(te)); edgeFound = true;
                }
                double2 p = s[i].P, nn = st.N[i] * halfS;
                if (d >= apart)
                {
                    double t = d - prevD > 1e-6 ? (apart - prevD) / (d - prevD) : 1;
                    p = math.lerp(prev, s[i].P, math.saturate(t));
                    foot.Add(p + nn); foot.Add(p - nn);
                    break;
                }
                foot.Add(p + nn); foot.Add(p - nn);
                prev = s[i].P; prevD = d;
            }
            var done = new HashSet<int>();
            foreach (var pc in node.Pieces)
            {
                if (!done.Add(pc.Strip)) continue;
                var m = strips[pc.Strip];
                float lo = float.MaxValue, hi = float.MinValue; int side = 0;
                foreach (var p in foot)
                {
                    float sp = ProjectOnRun(m, pc, p, out int sd);
                    if (sp <= m.Smp[0].S + 0.01f || sp >= m.Smp[m.Smp.Count - 1].S - 0.01f) continue;   // past this run's end: the next one's
                    lo = math.min(lo, sp); hi = math.max(hi, sp); side += sd;
                }
                if (hi - lo > 0.5f) plan.EdgeOnly.Add((pc.Strip, lo, hi, side >= 0 ? 1 : -1));
            }
            if (edgeFound && Owns(planOwn, node.J.P)) plan.Poly = GiveWayQuad(strips, node, arm, xe, sxe, dir);
            return plan;
        }

        /// <summary>
        /// A side road running under the main road that meets it at 32° or more and should give way (N302 §7.3: public, paved, two-lane, not
        /// an exit; or an NVDB plate): a quad across it 0.85–1.75 m before the main road's edge line, at its surface, written as a junction
        /// polygon (UV2 = the give-way coordinates) so Rally/Road paints the triangles (or the stop line) on it. Null when none.
        /// </summary>
        static JPoly GiveWayQuad(List<Strip> strips, NodePlan node, SideArm arm, double2 xe, float sxe, double2 dir)
        {
            var a = arm.Arm; var st = strips[arm.Strip]; var line = st.Line;
            float halfS = line.Lanes.Half;
            // The main road's edge direction there, and its normal toward the side road.
            double2 tdir = default; double best = double.MaxValue;
            foreach (var pc in node.Pieces)
            {
                var m = strips[pc.Strip];
                MergeWindow(m, pc, out int j0, out int j1);
                for (int i = j0; i < j1; i++) { double d2 = SegDist2(xe, m.P[i], m.P[i + 1]); if (d2 < best) { best = d2; tdir = math.normalizesafe(m.P[i + 1] - m.P[i]); } }
            }
            double2 o = dir;   // the walk ran out from the node: the direction out along the side road
            double2 nOut = new double2(-tdir.y, tdir.x);
            if (math.dot(nOut, o) < 0) nOut = -nOut;
            double sinT = math.dot(o, nOut);
            if (sinT < math.sqrt(1 - MergeCos * MergeCos)) return null;   // a merge: no give-way line
            bool ring = strips[node.Pieces[0].Strip].Line.Roundabout;
            var ctl = NodeControl?.Invoke(node.J.Key, a) ?? JunctionControl.Auto;
            if (ctl == JunctionControl.Auto) ctl = RoadMarkings.Control(line.Kind, line.Paved, RoadConstants.IsTwoLane(halfS), ring);
            int one = line.Oneway * (a.Forward ? 1 : -1);
            if (one > 0 || ctl != JunctionControl.GiveWay && ctl != JunctionControl.Stop) return null;
            bool fullWidth = one < 0 || !RoadConstants.IsTwoLane(halfS);
            int code = RoadMarkings.JunctionCode(ctl, RoadMarkings.Wide(KmhOf(line, null), halfS), fullWidth);
            double2 nL = new double2(-o.y, o.x);
            double2 tx = math.dot(tdir, nL) > 0 ? tdir : -tdir;
            float topLift = RoadConstants.RoadLift + RoadConstants.SurfaceLift(0, halfS);
            var uv1 = new float2(halfS + 16 * code, -1);
            var poly = new JPoly { At = node.J.P, Paved = line.Paved, V0 = jvN, T0 = jtN };
            // 0.6 m inside the kerbs: the side road's edge lines stay visible beside it.
            float xw = (float)((halfS - 0.6f) / sinT);
            foreach (var g in new[] { 0.85f, 1.75f })
                foreach (var x in new[] { -xw, 0f, xw })
                {
                    double along = (g - RoadConstants.EdgeInset(node.HalfM)) / sinT;
                    var p = xe + o * along + tx * x;
                    float y = LerpY(st.Smp, a.Forward ? sxe + (float)along : sxe - (float)along) + topLift;
                    jv.Room(jvN + 1);
                    jv[jvN++] = new JVert { P = p, Y = y, Uv = new float2(halfS, 0), Uv1 = uv1, Uv2 = new float2(g, x) };
                }
            QuadGrid(poly.V0, (tx.x * o.y - tx.y * o.x) > 0);
            poly.VN = 6; poly.TN = 12;
            return poly;
        }

        /// <summary>The samples of a main piece's run a merging side road can lie along: the piece and <see cref="MaxMergeNose"/> on.</summary>
        static void MergeWindow(Strip m, Piece pc, out int i0, out int i1)
        {
            float s0 = m.Smp[pc.J0].S - MaxMergeNose, s1 = m.Smp[pc.J1].S + MaxMergeNose;
            i0 = pc.J0; while (i0 > 0 && m.Smp[i0].S > s0) i0--;
            i1 = pc.J1; while (i1 < m.P.Length - 1 && m.Smp[i1].S < s1) i1++;
        }

        /// <summary>Distance from p to a run's centre line (near the piece).</summary>
        static double DistToRun(Strip m, Piece pc, double2 p)
        {
            MergeWindow(m, pc, out int i0, out int i1);
            double best = double.MaxValue;
            for (int i = i0; i < i1; i++) best = math.min(best, SegDist2(p, m.P[i], m.P[i + 1]));
            return math.sqrt(best);
        }

        /// <summary>S of p projected on a run's centre line (near the piece; clamped to the run), and the side of it p lies on (−1: along −N).</summary>
        static float ProjectOnRun(Strip m, Piece pc, double2 p, out int side)
        {
            double best = double.MaxValue; float sAt = 0; side = 1;
            MergeWindow(m, pc, out int j0, out int j1);
            for (int i = j0; i < j1; i++)
            {
                double2 a0 = m.P[i], ab = m.P[i + 1] - a0; double l2 = math.lengthsq(ab);
                if (l2 < 1e-12) continue;
                double t = math.saturate(math.dot(p - a0, ab) / l2), d = math.distancesq(p, a0 + ab * t);
                if (d >= best) continue;
                best = d; sAt = math.lerp(m.Smp[i].S, m.Smp[i + 1].S, (float)t);
                side = math.dot(p - a0, new double2(-ab.y, ab.x)) >= 0 ? 1 : -1;
            }
            return sAt;
        }

        /// <summary>A side arm leaving within 32° of a through arm's direction (a slip road, a fork) merges.</summary>
        static bool Merges(RoadJunction j, JunctionArm a)
        {
            foreach (var t in j.Arms) if (t.Through && math.dot(a.Dir, t.Dir) > MergeCos) return true;
            return false;
        }

        /// <summary>A Priority side arm's mouth with kerb radii at most <paramref name="rf"/> of the norm's: null and a reason when it cannot
        /// be cut cleanly.</summary>
        static MouthPlan PlanMouth(List<Strip> strips, NodePlan node, SideArm arm, float rf, out string fail)
        {
            fail = null;
            var a = arm.Arm; var st = strips[arm.Strip]; var s = st.Smp; var w = arm.W;
            float halfS = st.Line.Lanes.Half;
            double2 o = a.Forward ? arm.TSE : -arm.TSE, nL = new double2(-o.y, o.x);
            double2 nOut = new double2(-arm.EdgeDir.y, arm.EdgeDir.x);
            if (math.dot(nOut, o) < 0) nOut = -nOut;
            var mainLine = strips[node.Pieces[0].Strip].Line;
            bool ring = mainLine.Roundabout;
            int kmh = math.min(arm.Kmh, node.KmhM);
            float rNorm = ring ? RoadMarkings.RingEntryRadius : RoadMarkings.KerbRadius(st.Line.Kind, RoadGraph.ClassOf(st.Line.Kind), RoadGraph.ClassOf(mainLine.Kind), kmh);
            double sinA = math.sqrt(math.max(0, 1 - math.dot(arm.TSE, arm.EdgeDir) * math.dot(arm.TSE, arm.EdgeDir)));
            // The two corners: [0] on the side road's left (n_L, looking out from the node), [1] on its right.
            var corner = new Corner[2];
            // Each corner's fit per radius try, worked out once (0 untried, 1 fits, −1 not).
            var fits = new sbyte[2 * RadiusTries.Length]; var found = new Corner[2 * RadiusTries.Length];
            foreach (var f in RadiusTries)
            {
                if (f > rf) continue;
                // Each corner the largest radius up to this try's that fits there (an oblique side road: the obtuse corner keeps the norm's
                // radius where the acute one cannot; the fillets are carved, P3: no clamp to the roads' own bands).
                bool ok = true;
                for (int c = 0; c < 2 && ok; c++)
                {
                    int sg = c == 0 ? 1 : -1;
                    ok = false;
                    for (int fi = 0; fi < RadiusTries.Length && !ok; fi++)
                    {
                        float f2 = RadiusTries[fi];
                        if (f2 > f) continue;
                        int key = c * RadiusTries.Length + fi;
                        if (fits[key] == 0)
                        {
                            float r = rNorm * f2;
                            if (r < MinFillet) r = 0;
                            bool fit = MouthCorner(strips, arm, w, sg, r, nL, out found[key]) && found[key].DistA + 0.25f <= MaxTrim && found[key].DistB <= MaxTrim;
                            fits[key] = (sbyte)(fit ? 1 : -1);
                        }
                        if (fits[key] > 0) { corner[c] = found[key]; ok = true; }
                    }
                }
                if (!ok) { fail = "no corner"; continue; }
                // The cut: past both tangent points and past the give-way line, within MaxTrim, inside the run.
                float dE = math.abs(arm.SE - a.S);
                float gw = RoadMarkings.LineBefore + RoadMarkings.TriangleLength + RoadMarkings.CentreGap + 0.6f;
                float dCut = math.max(math.max(corner[0].DistA, corner[1].DistA) + 0.25f, dE + gw / (float)math.max(0.5, sinA));
                if (dCut > MaxTrim || corner[0].DistB > MaxTrim || corner[1].DistB > MaxTrim) { fail = "trim too long"; continue; }
                float sCut = a.Forward ? a.S + dCut : a.S - dCut;
                int seg = SegmentAt(s, sCut);
                if (seg < 0 || (a.Forward ? s[s.Count - 1].S < sCut + 0.5f : s[0].S > sCut - 0.5f)) { fail = "side arm ends within its cut"; continue; }
                if (RunsAlong(w, dCut, arm.EdgeLine)) { arm.Merge = true; return MergeMouth(strips, node, arm); }
                float dS = s[seg + 1].S - s[seg].S;
                var cut = RowsAt(st, seg, dS > 1e-6f ? (sCut - s[seg].S) / dS : 0);
                cut.S = sCut;
                var plan = new MouthPlan
                {
                    Strip = arm.Strip, Forward = a.Forward, SN = a.S, RL = corner[0].R, RR = corner[1].R,
                    Cut = new Cut { S = sCut, End = cut, R = 0, CoveredAfter = !a.Forward },
                    Mode = RoadMarkings.IsAccess(st.Line.Kind) ? 2 : ring ? 0 : 1,
                };
                // The main road's stations at the two tangent points, and each piece's stretch between them (no shoulder there).
                var tanAt = new (int piece, float s)[2];
                for (int c = 0; c < 2; c++)
                {
                    var pc = arm.Pieces[corner[c].PieceB];
                    var t = RowsAt(strips[pc.Strip], corner[c].SegB, (float)corner[c].MuB);
                    corner[c].MainT = t;
                    plan.Tangents.Add((pc.Strip, t));
                    tanAt[c] = (corner[c].PieceB, t.S);
                }
                // Each piece's stretch between the tangent points: its tangent point and its edge samples between the two (along the edge),
                // so a ring's short ways (and a main road split at the node) get exactly the stretch the mouth covers.
                double2 tdir = math.normalizesafe(corner[1].TB - corner[0].TB, arm.EdgeDir);
                double t0 = math.dot(corner[0].TB - arm.XE, tdir), t1 = math.dot(corner[1].TB - arm.XE, tdir);
                for (int k = 0; k < arm.Pieces.Length; k++)
                {
                    var pc = arm.Pieces[k]; var ms = strips[pc.Strip].Smp;
                    float lo = float.MaxValue, hi = float.MinValue;
                    for (int c = 0; c < 2; c++) if (tanAt[c].piece == k) { lo = math.min(lo, tanAt[c].s); hi = math.max(hi, tanAt[c].s); }
                    for (int i = pc.J0; i <= pc.J1; i++)
                    {
                        double tt = math.dot(OnLine(strips, pc, i) - arm.XE, tdir);
                        if (tt <= t0 || tt >= t1) continue;
                        lo = math.min(lo, ms[i].S); hi = math.max(hi, ms[i].S);
                    }
                    if (hi - lo > 0.05f) plan.Gaps.Add((pc.Strip, lo, hi, pc.Side));
                }
                // N302 §7.1–7.4: a give-way line on paved two-lane side roads and roundabout entries, nothing at an exit of a one-way arm.
                var ctl = NodeControl?.Invoke(node.J.Key, a) ?? JunctionControl.Auto;
                if (ctl == JunctionControl.Auto) ctl = RoadMarkings.Control(st.Line.Kind, st.Line.Paved, RoadConstants.IsTwoLane(halfS), ring);
                int one = st.Line.Oneway * (a.Forward ? 1 : -1);   // +1: traffic leaves the node along the arm (an exit), -1: it comes in
                if (one > 0) ctl = JunctionControl.None;
                // A one-lane side road (no centre line) gets its line across the whole width.
                bool fullWidth = one < 0 || !RoadConstants.IsTwoLane(halfS);
                plan.Poly = MouthPolygon(strips, node, arm, w, corner, cut, o, nL, nOut, RoadMarkings.JunctionCode(ctl, RoadMarkings.Wide(arm.Kmh, halfS), fullWidth) | st.Line.Style | DeckCode(st.Line, node.J.P), out fail);
                if (plan.Poly == null) continue;
                ShapeMouth(plan.Poly, node, arm, w, cut, strips);
                fail = null;
                return plan;
            }
            fail ??= "no corner";
            return null;
        }

        /// <summary>One corner of a mouth or a crossing: the fillet (centre <see cref="C"/>, radius <see cref="R"/>; 0 for a sharp corner at
        /// <see cref="TA"/> = <see cref="TB"/>), its tangent point on edge A (the arm: its S, distance from the node, segment, fraction) and on edge
        /// B (the main road: piece, sample segment, fraction; or the next arm's walk segment), and the main road's station there.</summary>
        struct Corner
        {
            public double2 C, TA, TB; public float R, SA, DistA, DistB, SB;
            public int SegA, PieceB, SegB; public double MuA, MuB;
            public Station MainT;
        }

        /// <summary>A mouth's corner on side <paramref name="sg"/> (+1: the side road's left): the circle of radius r tangent to the side road's
        /// carriageway edge (outside it) and the main road's (outside it) nearest the node; r = 0: where the two edges cross.</summary>
        static bool MouthCorner(List<Strip> strips, SideArm arm, Walk w, int sg, float r, double2 nL, out Corner c)
        {
            c = default;
            int edge = w.EdgeRow(sg);
            double best = double.MaxValue; bool found = false;
            for (int i = 0; i + 1 < w.N; i++)
            {
                double2 a0 = w.Row(i, edge), da = w.Row(i + 1, edge) - a0; double la = math.length(da);
                if (la < 1e-6) continue;
                double2 ua = da / la, na = sg * new double2(-ua.y, ua.x);   // into the corner: the side road's left for sg = +1
                double2 alo = math.min(a0, a0 + da) - (2 * r + 1), ahi = math.max(a0, a0 + da) + (2 * r + 1);
                for (int k = 0; k < arm.Pieces.Length; k++)
                {
                    var line = arm.EdgeLine[k]; var pc = arm.Pieces[k]; var m = strips[pc.Strip].Smp;
                    for (int jj = 0; jj + 1 < line.Length; jj++)
                    {
                        double2 b0 = line[jj], b1 = line[jj + 1];
                        if (math.any(math.min(b0, b1) > ahi) || math.any(math.max(b0, b1) < alo)) continue;   // too far apart for a fillet of r
                        double2 db = b1 - b0; double lb = math.length(db);
                        if (lb < 1e-6) continue;
                        // Only the main edge on this corner's side of the crossing.
                        if (math.dot(b0 + db * 0.5 - arm.XE, nL * sg) < -lb) continue;
                        double2 ub = db / lb, nb = new double2(-ub.y, ub.x);
                        if (math.dot(nb, b0 - m[pc.J0 + jj].P) < 0) nb = -nb;   // away from the main road's centre
                        double den = ua.x * ub.y - ua.y * ub.x;
                        if (math.abs(den) < 1e-6) continue;
                        double2 wv = (b0 + nb * r) - (a0 + na * r);
                        double sa = (wv.x * ub.y - wv.y * ub.x) / den, tb = (wv.x * ua.y - wv.y * ua.x) / den;
                        if (sa < -1e-6 || sa > la + 1e-6 || tb < -1e-6 || tb > lb + 1e-6) continue;
                        var tB = b0 + ub * tb;
                        if (math.dot(tB - arm.XE, nL * sg) < -0.05) continue;   // the other corner's side
                        float sAt = math.lerp(w.S[i], w.S[i + 1], (float)(sa / la));
                        double dist = math.abs(sAt - w.S[0]);
                        if (dist >= best) continue;
                        // A fillet tangent to one segment may cut the next one where an edge bends toward it (a side road on the inside of
                        // the main road's curve): it must clear both edges everywhere.
                        var cc = a0 + ua * sa + na * r;
                        if (r > 0 && !Clears(cc, r, w, edge, arm.EdgeLine)) continue;
                        best = dist; found = true;
                        c.TA = a0 + ua * sa; c.TB = tB; c.C = c.TA + na * r; c.R = r;
                        c.SA = sAt; c.DistA = (float)dist; c.SegA = i; c.MuA = sa / la;
                        c.PieceB = k; c.SegB = pc.J0 + jj; c.MuB = tb / lb; c.DistB = (float)math.distance(tB, arm.XE);
                    }
                }
            }
            return found;
        }

        /// <summary>A side road whose carriageway edge is still within two shoulders and skirts (4 m) of the main road's edge 8–15 m past the
        /// cut runs along it (a slip road, a fork that opens slowly): their shoulders would lie on each other. Left to the old mouths (P4).</summary>
        static bool RunsAlong(Walk w, float dCut, double2[][] lines)
        {
            const double near2 = 4.0 * 4.0;
            for (int i = 1; i < w.N; i++)
            {
                float d = math.abs(w.S[i] - w.S[0]);
                if (d < dCut + 8) continue;
                if (d > dCut + 15) break;
                for (int row = 2; row <= 3; row++)
                {
                    var p = w.Row(i, row);
                    foreach (var l in lines) for (int k = 0; k + 1 < l.Length; k++) if (SegDist2(p, l[k], l[k + 1]) < near2) return true;
                }
            }
            return false;
        }

        /// <summary>The circle (centre <paramref name="c"/>, radius r) keeps clear of the walk's edge row and of the main road's edge lines
        /// (1 cm slack: it touches them at its tangent points).</summary>
        static bool Clears(double2 c, float r, Walk w, int edge, double2[][] lines)
        {
            double r2 = (r - 0.01) * (r - 0.01);
            for (int i = 0; i + 1 < w.N; i++) if (SegDist2(c, w.Row(i, edge), w.Row(i + 1, edge)) < r2) return false;
            if (lines != null) foreach (var l in lines) for (int i = 0; i + 1 < l.Length; i++) if (SegDist2(c, l[i], l[i + 1]) < r2) return false;
            return true;
        }

        static double SegDist2(double2 p, double2 a, double2 b)
        {
            double2 ab = b - a; double l2 = math.lengthsq(ab);
            double t = l2 > 1e-12 ? math.saturate(math.dot(p - a, ab) / l2) : 0;
            return math.distancesq(p, a + ab * t);
        }

        // ---- An arm's rows from the node out ------------------------------------------------------------------------------------

        /// <summary>An arm's stations from its node out to <see cref="RoadJunctions.ArmReach"/>: the node (rows interpolated in its segment), then
        /// the run's samples, every row as the ribbon draws it (pooled per build).</summary>
        sealed class Walk
        {
            public int Strip; public bool Forward; public int N;
            public float[] S = new float[32], V = new float[32];
            public double2[] C = new double2[32], R = new double2[32 * Rows];
            public float[] RY = new float[32 * Rows];
            public double2 Row(int i, int k) => R[i * Rows + k];
            public float RowY(int i, int k) => RY[i * Rows + k];
            /// <summary>Rows of the carriageway edge, shoulder and skirt on side <paramref name="sg"/> (+1: the arm's left, looking out).</summary>
            public int EdgeRow(int sg) => (sg > 0) == Forward ? 3 : 2;
            public int ShoulderRow(int sg) => (sg > 0) == Forward ? 4 : 1;
            public int SkirtRow(int sg) => (sg > 0) == Forward ? 5 : 0;
        }

        static List<Walk> walkPool = new List<Walk>();
        static int walkN;

        static Walk WalkOut(List<Strip> strips, int si, JunctionArm a, double reach = RoadJunctions.ArmReach)
        {
            if (walkN == walkPool.Count) walkPool.Add(new Walk());
            var w = walkPool[walkN++];
            var st = strips[si]; var s = st.Smp; float along = AlongScale(st.Line.WayLength);
            w.Strip = si; w.Forward = a.Forward; w.N = 0;
            void Put(Station q)
            {
                if (w.N == w.S.Length) return;
                int n = w.N++;
                w.S[n] = q.S; w.C[n] = q.P; w.V[n] = q.S * along / 4f;
                for (int k = 0; k < Rows; k++) { w.R[n * Rows + k] = q.RowP[k]; w.RY[n * Rows + k] = q.RowY[k]; }
            }
            int seg = SegmentAt(s, a.S);
            if (seg < 0) seg = a.Forward ? 0 : s.Count - 2;
            float d = s[seg + 1].S - s[seg].S;
            var q0 = RowsAt(st, seg, d > 1e-6f ? math.saturate((a.S - s[seg].S) / d) : 0, scratch: true); q0.S = a.S;
            Put(q0);
            if (a.Forward) { for (int i = RoadJunctions.First(s, a.S + 1e-3f); i < s.Count; i++) { Put(SampleRows(st, i)); if (s[i].S - a.S > reach) break; } }
            else { for (int i = RoadJunctions.First(s, a.S - 1e-3f) - 1; i >= 0; i--) { if (s[i].S >= a.S - 1e-3f) continue; Put(SampleRows(st, i)); if (a.S - s[i].S > reach) break; } }
            return w;
        }

        /// <summary>The along coordinate (ribbon V) at S on the walk's run.</summary>
        static float WalkV(Walk w, float s)
        {
            float ds = w.S[w.N - 1] - w.S[0];
            return math.abs(ds) < 1e-6f ? w.V[0] : w.V[0] + (s - w.S[0]) * (w.V[w.N - 1] - w.V[0]) / ds;
        }

        /// <summary>A sample's rows as the ribbon lays them out (no flare; written into a scratch station).</summary>
        static Station SampleRows(Strip m, int i)
        {
            var s = m.Smp; float half = m.Line.Lanes.Half;
            var q = new Station { P = s[i].P, N = m.N[i], Scale = m.Scale[i], Y = s[i].RoadY, B = s[i].Bank, S = s[i].S, RowP = scratchRowP, RowY = scratchRowY };
            for (int k = 0; k < Rows; k++)
            {
                float offset = k <= 2 ? -(k == 2 ? half : half + RoadConstants.ShoulderOf(half)) : (k == 3 ? half : half + RoadConstants.ShoulderOf(half));
                bool skirt = k == 0 || k == 5;
                q.RowP[k] = s[i].P + m.N[i] * (offset * m.Scale[i] + math.sign(offset) * (skirt ? SkirtOut : 0));
                q.RowY[k] = s[i].RoadY + RoadConstants.RoadLift + RoadConstants.SurfaceLift(math.abs(offset), half) - (skirt ? SkirtDrop : 0)
                    + RoadConstants.BankHeight(s[i].Bank, offset * m.Scale[i], RoadConstants.FlatHalf(half) * m.Scale[i]);
            }
            return q;
        }

        static readonly double2[] scratchRowP = new double2[Rows];
        static readonly float[] scratchRowY = new float[Rows];

        /// <summary>The piece's carriageway edge on its side at sample i (as its rows are laid out): its own half width, which may differ from
        /// the other through piece's (RoadConstants.SameRoad) and from the node's <see cref="NodePlan.HalfM"/>.</summary>
        static double2 OnLine(List<Strip> strips, Piece pc, int i)
        {
            var m = strips[pc.Strip];
            return m.Smp[i].P + m.N[i] * (pc.Side * m.Line.Lanes.Half * m.Scale[i]);
        }

        /// <summary>A station on a run at fraction <paramref name="mu"/> of segment j: every row interpolated between the rows of samples j and
        /// j + 1, so it lies exactly on the lines its quads are drawn along.</summary>
        static Station RowsAt(Strip m, int j, float mu, bool scratch = false)
        {
            var s = m.Smp; float half = m.Line.Lanes.Half;
            var q = new Station
            {
                P = math.lerp(s[j].P, s[j + 1].P, mu), N = math.normalizesafe(math.lerp(m.N[j], m.N[j + 1], mu)), Scale = 1,
                Y = math.lerp(s[j].RoadY, s[j + 1].RoadY, mu), B = math.lerp(s[j].Bank, s[j + 1].Bank, mu), S = math.lerp(s[j].S, s[j + 1].S, mu),
                Inside = math.lerp(Tunnels.InsideWeight(s[j]), Tunnels.InsideWeight(s[j + 1]), mu),
                RowP = scratch ? scratchRowP : new double2[Rows], RowY = scratch ? scratchRowY : new float[Rows],
            };
            for (int k = 0; k < Rows; k++)
            {
                float offset = k <= 2 ? -(k == 2 ? half : half + RoadConstants.ShoulderOf(half)) : (k == 3 ? half : half + RoadConstants.ShoulderOf(half));
                bool skirt = k == 0 || k == 5;
                float extra = math.sign(offset) * (skirt ? SkirtOut : 0);
                q.RowP[k] = math.lerp(s[j].P + m.N[j] * (offset * m.Scale[j] + extra), s[j + 1].P + m.N[j + 1] * (offset * m.Scale[j + 1] + extra), mu);
                q.RowY[k] = q.Y + RoadConstants.RoadLift + RoadConstants.SurfaceLift(math.abs(offset), half) - (skirt ? SkirtDrop : 0)
                    + RoadConstants.BankHeight(q.B, offset, RoadConstants.FlatHalf(half));
            }
            return q;
        }

        // ---- Crossing --------------------------------------------------------------------------------------------------------------

        /// <summary>A Crossing node: arms by angle, a fillet between each pair of neighbours (a straight kerb between their cuts where they open
        /// past 170°), every arm cut past its two corners, one polygon.</summary>
        static void PlanCrossing(List<Strip> strips, int[] stripOf, NodePlan node, System.Func<double2, int> zone)
        {
            var j = node.J; int n = j.Arms.Count;
            var order = new List<int>(n);
            for (int i = 0; i < n; i++) order.Add(i);
            double Ang(int i) => math.atan2(j.Arms[i].Dir.y, j.Arms[i].Dir.x);
            order.Sort((x, y) => Ang(x).CompareTo(Ang(y)));
            // A priority node with a side arm under 32° to its main road (a slip road, a fork): a taper piece (plan §3.5) — the corner between
            // them sharp at the nose, where the slip road's edge leaves the main road's, the arms walked and cut out to it.
            bool taper = false;
            if (j.Kind == JunctionKind.Priority)
                foreach (var a in j.Arms) if (!a.Through && Merges(j, a)) taper = true;
            float trim = taper ? MaxMergeTrim : MaxTrim;
            var walks = new Walk[n]; var kmh = new int[n];
            for (int k = 0; k < n; k++)
            {
                var a = j.Arms[order[k]];
                if (stripOf[a.Line] < 0) { node.Fail = "no run"; return; }
                walks[k] = WalkOut(strips, stripOf[a.Line], a, taper ? MaxMergeTrim + 10 : RoadJunctions.ArmReach);
                if (walks[k].N < 2) { node.Fail = "arm too short"; return; }
                kmh[k] = KmhOf(strips[stripOf[a.Line]].Line, zone);
            }
            int top = 0;
            for (int k = 1; k < n; k++) if (RoadJunctions.Outranks(strips[walks[k].Strip].Line, strips[walks[top].Strip].Line)) top = k;
            float Cap(int k) => node.CutAt != null ? node.CutAt[order[k]] : 0;
            // Each corner's fit per radius try, worked out once (0 untried, 1 fits, −1 not).
            var fits = new sbyte[n * RadiusTries.Length]; var found = new Corner[n * RadiusTries.Length];
            foreach (var f in RadiusTries)
            {
                var corners = new Corner[n]; var straight = new bool[n];
                string fail = null;
                for (int k = 0; k < n && fail == null; k++)
                {
                    int k1 = (k + 1) % n;
                    double gap = Ang(order[k1]) - Ang(order[k]);
                    if (gap <= 0) gap += 2 * math.PI;
                    if (gap < math.radians(32))
                    {
                        // The taper: a slip road and its main road meet at the nose (a sharp corner).
                        if (taper && (j.Arms[order[k]].Through || j.Arms[order[k1]].Through) && ArmCorner(walks[k], walks[k1], 0, out corners[k])
                            && corners[k].DistA + 0.25f <= trim && corners[k].DistB + 0.25f <= trim) continue;
                        fail = "merge under 32°"; break;
                    }
                    if (gap > math.radians(170)) { straight[k] = true; continue; }
                    // The corner's radius by the lower-ranked of the two roads: the largest up to this try's that fits there (per corner).
                    var la = strips[walks[k].Strip].Line; var lb = strips[walks[k1].Strip].Line;
                    var minor = RoadJunctions.Outranks(la, lb) ? lb : la; var major = minor == la ? lb : la;
                    float rNorm = RoadMarkings.KerbRadius(minor.Kind, RoadGraph.ClassOf(minor.Kind), RoadGraph.ClassOf(major.Kind), math.min(kmh[k], kmh[k1]));
                    bool ok = false;
                    // An arm cut at a fixed place (a cluster's joining way) bounds its corners' tangent points.
                    float limA = Cap(k) > 0 ? Cap(k) : MaxTrim, limB = Cap(k1) > 0 ? Cap(k1) : MaxTrim;   // fillets: within the usual reach
                    for (int fi = 0; fi < RadiusTries.Length && !ok; fi++)
                    {
                        if (RadiusTries[fi] > f) continue;
                        int key = k * RadiusTries.Length + fi;
                        if (fits[key] == 0)
                        {
                            float r = rNorm * RadiusTries[fi];
                            if (r < MinFillet) r = 0;
                            bool fit = ArmCorner(walks[k], walks[k1], r, out found[key]) && found[key].DistA + 0.25f <= limA && found[key].DistB + 0.25f <= limB;
                            fits[key] = (sbyte)(fit ? 1 : -1);
                        }
                        if (fits[key] > 0) { corners[k] = found[key]; ok = true; }
                    }
                    // Next to a cluster's joining way no corner fits in half its stretch even sharp (the two halves of a dual road closer than
                    // their kerbs): a straight kerb between the two cuts (the median's nose), not the whole cluster as one plaza.
                    if (!ok && (Cap(k) > 0 || Cap(k1) > 0)) { straight[k] = true; continue; }
                    if (!ok) fail = "no corner";
                }
                if (fail != null) { node.Fail = fail; if (fail != "no corner") return; continue; }
                // Each arm's cut past both of its corners (its left: corner k, its right: corner k - 1).
                var plan = new CrossPlan();
                var cuts = new Station[n];
                for (int k = 0; k < n; k++)
                {
                    int km = (k + n - 1) % n;
                    var a = j.Arms[order[k]]; var st = strips[walks[k].Strip]; var s = st.Smp;
                    // The set-back: past both of its corners' tangent points, at least its half width + 1 m; a cluster's joining way exactly
                    // where the next node's piece takes over.
                    float dCut = a.Half + 1f;
                    if (!straight[k]) dCut = math.max(dCut, corners[k].DistA + 0.25f);
                    if (!straight[km]) dCut = math.max(dCut, corners[km].DistB + 0.25f);
                    if (Cap(k) > 0) dCut = Cap(k);
                    float sCut = a.Forward ? a.S + dCut : a.S - dCut;
                    int seg = SegmentAt(s, sCut);
                    if (dCut > trim || seg < 0 || (a.Forward ? s[s.Count - 1].S < sCut + 0.5f : s[0].S > sCut - 0.5f)) { node.Fail = dCut > trim ? "trim too long" : "arm ends within its cut"; return; }
                    float dS = s[seg + 1].S - s[seg].S;
                    cuts[k] = RowsAt(st, seg, dS > 1e-6f ? (sCut - s[seg].S) / dS : 0);
                    cuts[k].S = sCut;
                    var cutK = new Cut { S = sCut, End = cuts[k], R = 0, CoveredAfter = !a.Forward };
                    plan.Cuts.Add((walks[k].Strip, a.Forward, a.S, cutK));
                    if (Cap(k) > 0) plan.KeepDrawn.Add(cutK);
                }
                for (int k = 0; k < n; k++) if (!straight[k]) plan.Radii.Add(corners[k].R);
                bool wide = false; for (int k = 0; k < n; k++) wide |= RoadMarkings.Wide(kmh[k], strips[walks[k].Strip].Line.Lanes.Half);
                var topLine = strips[walks[top].Strip].Line;
                plan.Poly = CrossPolygon(walks, corners, straight, cuts, j.P, topLine.Paved, topLine.Lanes.Half, RoadMarkings.JunctionCode(JunctionControl.None, wide, false) | topLine.Style | DeckCode(topLine, j.P), out var why);
                if (plan.Poly == null) { node.Fail = why; continue; }
                var goesOn = new bool[n]; for (int k = 0; k < n; k++) goesOn[k] = j.Arms[order[k]].Through;
                ShapeCrossing(plan.Poly, walks, goesOn, top, cuts, strips);
                node.Fail = null;
                node.Cross = plan;
                if (j.Kind == JunctionKind.Priority && Owns(planOwn, j.P)) PieceDecals(strips, node, order, walks, corners, straight, cuts, kmh, zone, plan);
                return;
            }
        }

        /// <summary>The corner between arm A's left edge and arm B's right edge (B the next arm counter-clockwise): the circle of radius r
        /// outside both nearest the node; r = 0: where the two edges cross.</summary>
        static bool ArmCorner(Walk wa, Walk wb, float r, out Corner c)
        {
            c = default;
            int ea = wa.EdgeRow(1), eb = wb.EdgeRow(-1);
            double best = double.MaxValue; bool found = false;
            for (int i = 0; i + 1 < wa.N; i++)
            {
                double2 a0 = wa.Row(i, ea), da = wa.Row(i + 1, ea) - a0; double la = math.length(da);
                if (la < 1e-6) continue;
                double2 ua = da / la, na = new double2(-ua.y, ua.x);   // A's left
                for (int k = 0; k + 1 < wb.N; k++)
                {
                    double2 b0 = wb.Row(k, eb), db = wb.Row(k + 1, eb) - b0; double lb = math.length(db);
                    if (lb < 1e-6) continue;
                    double2 ub = db / lb, nb = new double2(ub.y, -ub.x);   // B's right
                    double den = ua.x * ub.y - ua.y * ub.x;
                    if (math.abs(den) < 1e-6) continue;
                    double2 wv = (b0 + nb * r) - (a0 + na * r);
                    double sa = (wv.x * ub.y - wv.y * ub.x) / den, tb = (wv.x * ua.y - wv.y * ua.x) / den;
                    if (sa < -1e-6 || sa > la + 1e-6 || tb < -1e-6 || tb > lb + 1e-6) continue;
                    float sA = math.lerp(wa.S[i], wa.S[i + 1], (float)(sa / la)), sB = math.lerp(wb.S[k], wb.S[k + 1], (float)(tb / lb));
                    double dist = math.abs(sA - wa.S[0]) + math.abs(sB - wb.S[0]);
                    if (dist >= best) continue;
                    if (r > 0 && !(Clears(a0 + ua * sa + na * r, r, wa, ea, null) && Clears(a0 + ua * sa + na * r, r, wb, eb, null))) continue;
                    best = dist; found = true;
                    c.TA = a0 + ua * sa; c.TB = b0 + ub * tb; c.C = c.TA + na * r; c.R = r;
                    c.SA = sA; c.DistA = math.abs(sA - wa.S[0]); c.SegA = i; c.MuA = sa / la;
                    c.SB = sB; c.DistB = math.abs(sB - wb.S[0]); c.SegB = k; c.MuB = tb / lb;
                }
            }
            return found;
        }

        // ---- Polygons ------------------------------------------------------------------------------------------------------------

        /// <summary>A kerb point of a polygon: on the carriageway edge, with its shoulder and skirt points, the unit direction into the road
        /// and the along coordinate (ribbon V, for the shader's edge noise).</summary>
        struct KerbPt { public double2 P, Sh, Sk, In; public float Y, YSh, YSk, V; }

        static KerbPt[] kp = new KerbPt[256]; static int kpN;
        /// <summary>Chains of kerb points (start, count) in <see cref="kp"/>, and the inside ring being assembled.</summary>
        static readonly List<(int a, int n)> chains = new List<(int, int)>(8);
        static double2[] ring = new double2[256]; static float[] ringY = new float[256], ringV = new float[256], ringD = new float[256]; static int ringN;
        /// <summary>Per ring point: the kerb point whose inner point it is (its vertex is written with the chain), or −1 (a seam point).</summary>
        static int[] ringK = new int[256];
        static int curK = -1;
        static readonly List<(double t, double2 p, float y, float v)> scratchSeam = new List<(double, double2, float, float)>(16);
        static readonly List<double2> scratchClip = new List<double2>(16);
        static readonly List<(double2 p, float d)> scratchInner = new List<(double2, float)>(64);

        static void PutKerb(double2 p, float y, double2 sh, float ysh, double2 sk, float ysk, double2 inward, float v)
        {
            if (kpN == kp.Length) System.Array.Resize(ref kp, kp.Length * 2);
            kp[kpN++] = new KerbPt { P = p, Y = y, Sh = sh, YSh = ysh, Sk = sk, YSk = ysk, In = inward, V = v };
        }

        static void PutRing(double2 p, float y, float v, float d)
        {
            if (ringN > 0 && math.distancesq(ring[ringN - 1], p) < 1e-4) return;
            if (ringN == ring.Length)
            {
                System.Array.Resize(ref ring, ring.Length * 2);
                System.Array.Resize(ref ringY, ring.Length); System.Array.Resize(ref ringV, ring.Length); System.Array.Resize(ref ringD, ring.Length); System.Array.Resize(ref ringK, ring.Length);
            }
            ring[ringN] = p; ringY[ringN] = y; ringV[ringN] = v; ringD[ringN] = d; ringK[ringN] = curK; ringN++;
        }

        /// <summary>The straight kerb of a walk's edge on side <paramref name="sg"/> from S <paramref name="s0"/> to <paramref name="s1"/> (either
        /// way), its rows as drawn: the ends interpolated (or a cut station's rows), the samples between.</summary>
        static void StraightKerb(Walk w, int sg, float s0, float s1, Station? cutAt0, Station? cutAt1)
        {
            int e = w.EdgeRow(sg), sh = w.ShoulderRow(sg), sk = w.SkirtRow(sg);
            void At(float sAt, Station? cut)
            {
                double2 p, ps, pk; float y, ys, yk;
                if (cut.HasValue) { var q = cut.Value; p = q.RowP[e]; ps = q.RowP[sh]; pk = q.RowP[sk]; y = q.RowY[e]; ys = q.RowY[sh]; yk = q.RowY[sk]; }
                else
                {
                    float dAt = math.abs(sAt - w.S[0]);
                    int i = 0; while (i + 2 < w.N && math.abs(w.S[i + 1] - w.S[0]) < dAt) i++;
                    float d = w.S[i + 1] - w.S[i], t = math.abs(d) > 1e-6f ? math.saturate((sAt - w.S[i]) / d) : 0;
                    p = math.lerp(w.Row(i, e), w.Row(i + 1, e), t); ps = math.lerp(w.Row(i, sh), w.Row(i + 1, sh), t); pk = math.lerp(w.Row(i, sk), w.Row(i + 1, sk), t);
                    y = math.lerp(w.RowY(i, e), w.RowY(i + 1, e), t); ys = math.lerp(w.RowY(i, sh), w.RowY(i + 1, sh), t); yk = math.lerp(w.RowY(i, sk), w.RowY(i + 1, sk), t);
                }
                PutKerb(p, y, ps, ys, pk, yk, math.normalizesafe(p - ps), WalkV(w, sAt));
            }
            At(s0, cutAt0);
            float d0 = math.abs(s0 - w.S[0]), d1 = math.abs(s1 - w.S[0]), lo = math.min(d0, d1), hi = math.max(d0, d1);
            void Sample(int i)
            {
                float d = math.abs(w.S[i] - w.S[0]);
                if (d > lo + 0.05f && d < hi - 0.05f) PutKerb(w.Row(i, e), w.RowY(i, e), w.Row(i, sh), w.RowY(i, sh), w.Row(i, sk), w.RowY(i, sk), math.normalizesafe(w.Row(i, e) - w.Row(i, sh)), w.V[i]);
            }
            if (d1 > d0) { for (int i = 1; i < w.N; i++) Sample(i); }
            else { for (int i = w.N - 1; i >= 1; i--) Sample(i); }
            At(s1, cutAt1);
        }

        /// <summary>The kerb of a fillet from A's tangent point to B's (or a sharp corner: the shoulder and skirt fanned round it), heights and
        /// along coordinates running from A's to B's. The first and last shoulder and skirt points are the ribbons' rows there, so the rings
        /// meet them exactly. <paramref name="nA"/>, <paramref name="nB"/>: the outward (into the corner) normals at either end.</summary>
        static void ArcKerb(Corner c, double2 nA, double2 nB, float ya, float yb, float va, float vb,
            double2 shA, float yshA, double2 skA, float yskA, double2 shB, float yshB, double2 skB, float yskB, bool reverse)
        {
            float lift = RoadConstants.SurfaceLift(0, 10) - RoadConstants.SurfaceLift(10 + RoadConstants.ShoulderOf(10), 10);
            double2 p0 = reverse ? c.TB : c.TA, p1 = reverse ? c.TA : c.TB;
            // The shoulder blends round the fillet from one road's (its ribbon's rows at the tangent point) to the other's.
            float sh0 = math.clamp((float)math.distance(p0, reverse ? shB : shA), 0.5f, 1.5f), sh1 = math.clamp((float)math.distance(p1, reverse ? shA : shB), 0.5f, 1.5f);
            double2 n0 = reverse ? nB : nA, n1 = reverse ? nA : nB;
            float y0 = reverse ? yb : ya, y1 = reverse ? ya : yb, v0 = reverse ? vb : va, v1 = reverse ? va : vb;
            double a0, a1;
            if (c.R > 0) { a0 = math.atan2(p0.y - c.C.y, p0.x - c.C.x); a1 = math.atan2(p1.y - c.C.y, p1.x - c.C.x); }
            else { a0 = math.atan2(n0.y, n0.x); a1 = math.atan2(n1.y, n1.x); }
            double da = a1 - a0;
            while (da > math.PI) da -= 2 * math.PI;
            while (da < -math.PI) da += 2 * math.PI;
            double step = math.min(math.radians(ArcStepDeg), c.R > ArcSag ? 2 * math.acos(1 - ArcSag / c.R) : math.radians(ArcStepDeg));
            int steps = math.max(2, (int)math.ceil(math.abs(da) / step));
            for (int k = 0; k <= steps; k++)
            {
                double t = (double)k / steps, a = a0 + da * t;
                var u = new double2(math.cos(a), math.sin(a));
                float y = math.lerp(y0, y1, (float)t), v = math.lerp(v0, v1, (float)t), shw = math.lerp(sh0, sh1, (float)t);
                double2 p, inward, sh, sk;
                if (c.R > 0) { p = c.C + u * c.R; inward = u; sh = c.C + u * (c.R - shw); sk = c.C + u * (c.R - shw - SkirtOut); }
                else { p = c.TA; inward = -math.normalizesafe(n0 + n1, -u); sh = p + u * shw; sk = p + u * (shw + SkirtOut); }
                float ysh = y - lift, ysk = ysh - SkirtDrop;
                if (k == 0) { sh = reverse ? shB : shA; ysh = reverse ? yshB : yshA; sk = reverse ? skB : skA; ysk = reverse ? yskB : yskA; }
                if (k == steps) { sh = reverse ? shA : shB; ysh = reverse ? yshA : yshB; sk = reverse ? skA : skB; ysk = reverse ? yskA : yskB; }
                PutKerb(p, y, sh, ysh, sk, ysk, inward, v);
            }
        }

        /// <summary>
        /// The mouth polygon of a Priority side arm (counter-clockwise): the main road's edge from the left tangent point to the right one,
        /// the right fillet, the side road's right edge out to the cut, across the cut, back along its left edge, the left fillet. Null and a
        /// reason when the inside ring is not a simple polygon.
        /// </summary>
        static JPoly MouthPolygon(List<Strip> strips, NodePlan node, SideArm arm, Walk w, Corner[] corner, Station cut, double2 o, double2 nL, double2 nOut, int code, out string fail)
        {
            kpN = 0; chains.Clear(); ringN = 0;
            float halfM = node.HalfM, topLift = RoadConstants.RoadLift + RoadConstants.SurfaceLift(0, halfM);
            int eM(int c) => arm.Pieces[corner[c].PieceB].Side < 0 ? 2 : 3;
            int shM(int c) => arm.Pieces[corner[c].PieceB].Side < 0 ? 1 : 4;
            int skM(int c) => arm.Pieces[corner[c].PieceB].Side < 0 ? 0 : 5;
            float vM(int c) => corner[c].MainT.S * AlongScale(strips[arm.Pieces[corner[c].PieceB].Strip].Line.WayLength) / 4f;
            // The main seam: the main road's edge samples between the two tangent points, by their place along it.
            var seam = scratchSeam; seam.Clear();
            double2 tdir = math.normalizesafe(corner[1].TB - corner[0].TB, arm.EdgeDir);
            double t0 = math.dot(corner[0].TB - arm.XE, tdir), t1 = math.dot(corner[1].TB - arm.XE, tdir);
            for (int k = 0; k < arm.Pieces.Length; k++)
            {
                var pc = arm.Pieces[k]; var m = strips[pc.Strip]; float along = AlongScale(m.Line.WayLength);
                for (int i = pc.J0; i <= pc.J1; i++)
                {
                    var p = OnLine(strips, pc, i);
                    double t = math.dot(p - arm.XE, tdir);
                    if (t <= t0 + 0.02 || t >= t1 - 0.02) continue;   // on this side's edge already (a ring curves away from the tangent at the entry)
                    bool dup = false; foreach (var e in seam) if (math.distancesq(e.p, p) < 1e-4) dup = true;
                    if (!dup) seam.Add((t, p, m.Smp[i].RoadY + topLift, m.Smp[i].S * along / 4f));
                }
            }
            seam.Sort((x, y) => x.t.CompareTo(y.t));
            // The side road's values at a tangent point.
            float WY(Corner c, int row) => math.lerp(w.RowY(c.SegA, row), w.RowY(c.SegA + 1, row), (float)c.MuA);
            double2 WP(Corner c, int row) => math.lerp(w.Row(c.SegA, row), w.Row(c.SegA + 1, row), c.MuA);
            float WV(Corner c) => math.lerp(w.V[c.SegA], w.V[c.SegA + 1], (float)c.MuA);
            // Chain R: T_R on the main edge → the fillet → the side road's right edge → the cut.
            {
                var c = corner[1]; int sg = -1, a0 = kpN;
                double2 nA = c.R > 0 ? math.normalizesafe(c.C - c.TA) : -nL;
                ArcKerb(c, nA, nOut, WY(c, w.EdgeRow(sg)), c.MainT.RowY[eM(1)], WV(c), vM(1),
                    WP(c, w.ShoulderRow(sg)), WY(c, w.ShoulderRow(sg)), WP(c, w.SkirtRow(sg)), WY(c, w.SkirtRow(sg)),
                    c.MainT.RowP[shM(1)], c.MainT.RowY[shM(1)], c.MainT.RowP[skM(1)], c.MainT.RowY[skM(1)], true);
                kpN--;   // the straight kerb starts at T_A itself
                StraightKerb(w, sg, c.SA, cut.S, null, cut);
                kp[a0].P = c.MainT.RowP[eM(1)]; kp[a0].Y = c.MainT.RowY[eM(1)];
                chains.Add((a0, kpN - a0));
            }
            // Chain L: the cut → the side road's left edge → the fillet → T_L on the main edge.
            {
                var c = corner[0]; int sg = 1, a0 = kpN;
                double2 nA = c.R > 0 ? math.normalizesafe(c.C - c.TA) : nL;
                StraightKerb(w, sg, cut.S, c.SA, cut, null);
                kpN--;   // the fillet starts at T_A
                ArcKerb(c, nA, nOut, WY(c, w.EdgeRow(sg)), c.MainT.RowY[eM(0)], WV(c), vM(0),
                    WP(c, w.ShoulderRow(sg)), WY(c, w.ShoulderRow(sg)), WP(c, w.SkirtRow(sg)), WY(c, w.SkirtRow(sg)),
                    c.MainT.RowP[shM(0)], c.MainT.RowY[shM(0)], c.MainT.RowP[skM(0)], c.MainT.RowY[skM(0)], false);
                kp[kpN - 1].P = c.MainT.RowP[eM(0)]; kp[kpN - 1].Y = c.MainT.RowY[eM(0)];
                chains.Add((a0, kpN - a0));
            }
            // The inside ring: T_L, the seam, T_R, then the chains' inner points (clipped at the main road's edge).
            PutRing(corner[0].MainT.RowP[eM(0)], corner[0].MainT.RowY[eM(0)], vM(0), 0);
            foreach (var e in seam) PutRing(e.p, e.y, e.v, 1);
            PutRing(corner[1].MainT.RowP[eM(1)], corner[1].MainT.RowY[eM(1)], vM(1), 0);
            int seamEnd = ringN;
            var clip = scratchClip; clip.Clear();
            clip.Add(corner[0].MainT.RowP[eM(0)]); foreach (var e in seam) clip.Add(e.p); clip.Add(corner[1].MainT.RowP[eM(1)]);
            // Heights along the fillets: where the side road's edge is nearer than the main road's, the side road's own height there (the
            // car's ground follows the nearer road; a steep side road climbs away from the main road right at the corner).
            float halfS = strips[arm.Strip].Line.Lanes.Half;
            foreach (var (a0, cn) in chains)
                for (int k = 1; k + 1 < cn; k++)
                {
                    ref var q = ref kp[a0 + k];
                    double dMain = double.MaxValue, dSide = double.MaxValue; float ySide = q.Y;
                    for (int s2 = 0; s2 + 1 < clip.Count; s2++) dMain = math.min(dMain, SegDist2(q.P, clip[s2], clip[s2 + 1]));
                    for (int i = 0; i + 1 < w.N; i++)
                    {
                        double2 c0 = w.C[i], c1 = w.C[i + 1], cd = c1 - c0; double l2 = math.lengthsq(cd);
                        double u = l2 > 1e-12 ? math.saturate(math.dot(q.P - c0, cd) / l2) : 0, dd = math.distancesq(q.P, c0 + cd * u);
                        if (dd < dSide) { dSide = dd; ySide = math.lerp(w.RowY(i, 2), w.RowY(i + 1, 2), (float)u); }
                    }
                    if (math.sqrt(dSide) - halfS >= math.sqrt(dMain)) continue;
                    float dy = ySide - q.Y;
                    q.Y += dy; q.YSh += dy; q.YSk += dy;
                }
            var innerP = scratchInner; innerP.Clear();
            bool lined = Lined(strips[arm.Strip].Line.Lanes.Half, strips[arm.Strip].Line.Paved) || (code & 3) != 0;
            foreach (var (a0, cn) in chains)
                for (int k = 0; k < cn; k++)
                {
                    ref var q = ref kp[a0 + k];
                    double t = lined ? 1 : 0, near = double.MaxValue;
                    for (int s2 = 0; s2 + 1 < clip.Count; s2++)
                    {
                        double2 c0 = clip[s2], c1 = clip[s2 + 1];
                        if (math.any(math.min(c0, c1) > q.P + 1.1) || math.any(math.max(c0, c1) < q.P - 1.1)) continue;
                        if (RayHit(q.P, q.In, clip[s2], clip[s2 + 1], out double h)) t = math.min(t, h * 0.98);
                        near = math.min(near, SegDist2(q.P, clip[s2], clip[s2 + 1]));
                    }
                    // A kerb point on the main road's edge (a tangent point, a sharp corner: millimetres either side of it) pointing into the
                    // main road gets no inner point: the ray from just past the edge would not meet it.
                    if (!lined || near < 0.03 * 0.03 && math.dot(q.In, nOut) < 0) t = 0;
                    t = math.max(0, t);
                    var ip = q.P + q.In * t;
                    innerP.Add((ip, (float)t));
                    curK = innerP.Count - 1; PutRing(ip, q.Y, q.V, (float)t); curK = -1;
                }
            return FinishPolygon(node.J.P, strips[arm.Strip].Line.Paved, strips[arm.Strip].Line.Lanes.Half, code, arm.XE, nOut, arm.EdgeDir, o, nL, innerP, false, out fail, node.HalfM);
        }

        /// <summary>The Crossing polygon (counter-clockwise): for each arm by angle, across its cut (right to left), back along its left edge,
        /// the fillet (or a straight kerb to the next cut), out along the next arm's right edge.</summary>
        static JPoly CrossPolygon(Walk[] walks, Corner[] corners, bool[] straight, Station[] cuts, double2 at, bool paved, float half, int code, out string fail)
        {
            int n = walks.Length;
            kpN = 0; chains.Clear(); ringN = 0;
            for (int k = 0; k < n; k++)
            {
                int k1 = (k + 1) % n;
                Walk wa = walks[k], wb = walks[k1];
                int a0 = kpN;
                var c = corners[k];
                if (straight[k])
                {
                    // A straight kerb from arm k's cut (left) to arm k1's cut (right).
                    int e = wa.EdgeRow(1), sh = wa.ShoulderRow(1), sk = wa.SkirtRow(1), eb = wb.EdgeRow(-1), shb = wb.ShoulderRow(-1), skb = wb.SkirtRow(-1);
                    var qa = cuts[k]; var qb = cuts[k1];
                    var dir = math.normalizesafe(qb.RowP[eb] - qa.RowP[e]);
                    var inward = new double2(-dir.y, dir.x);   // the road lies left of the kerb (the polygon runs counter-clockwise)
                    PutKerb(qa.RowP[e], qa.RowY[e], qa.RowP[sh], qa.RowY[sh], qa.RowP[sk], qa.RowY[sk], inward, WalkV(wa, qa.S));
                    // Points between, where the junction's shape bends (JunctionShape): one straight piece ran 25 m across a dip of 2 m (60.46168, 5.27534).
                    int more = KeepThrough ? (int)(math.distance(qa.RowP[e], qb.RowP[eb]) / 3) : 0; float va = WalkV(wa, qa.S), vb = WalkV(wb, qb.S);
                    for (int i = 1; i <= more; i++) { float t = i / (more + 1f); PutKerb(math.lerp(qa.RowP[e], qb.RowP[eb], t), math.lerp(qa.RowY[e], qb.RowY[eb], t), math.lerp(qa.RowP[sh], qb.RowP[shb], t), math.lerp(qa.RowY[sh], qb.RowY[shb], t), math.lerp(qa.RowP[sk], qb.RowP[skb], t), math.lerp(qa.RowY[sk], qb.RowY[skb], t), inward, math.lerp(va, vb, t)); }
                    PutKerb(qb.RowP[eb], qb.RowY[eb], qb.RowP[shb], qb.RowY[shb], qb.RowP[skb], qb.RowY[skb], inward, WalkV(wb, qb.S));
                }
                else
                {
                    StraightKerb(wa, 1, cuts[k].S, c.SA, cuts[k], null);
                    kpN--;
                    float WYa(int row) => math.lerp(wa.RowY(c.SegA, row), wa.RowY(c.SegA + 1, row), (float)c.MuA);
                    double2 WPa(int row) => math.lerp(wa.Row(c.SegA, row), wa.Row(c.SegA + 1, row), c.MuA);
                    float WYb(int row) => math.lerp(wb.RowY(c.SegB, row), wb.RowY(c.SegB + 1, row), (float)c.MuB);
                    double2 WPb(int row) => math.lerp(wb.Row(c.SegB, row), wb.Row(c.SegB + 1, row), c.MuB);
                    double2 nA = c.R > 0 ? math.normalizesafe(c.C - c.TA) : math.normalizesafe(WPa(wa.ShoulderRow(1)) - WPa(wa.EdgeRow(1)));
                    double2 nB = c.R > 0 ? math.normalizesafe(c.C - c.TB) : math.normalizesafe(WPb(wb.ShoulderRow(-1)) - WPb(wb.EdgeRow(-1)));
                    ArcKerb(c, nA, nB, WYa(wa.EdgeRow(1)), WYb(wb.EdgeRow(-1)), WalkV(wa, c.SA), WalkV(wb, c.SB),
                        WPa(wa.ShoulderRow(1)), WYa(wa.ShoulderRow(1)), WPa(wa.SkirtRow(1)), WYa(wa.SkirtRow(1)),
                        WPb(wb.ShoulderRow(-1)), WYb(wb.ShoulderRow(-1)), WPb(wb.SkirtRow(-1)), WYb(wb.SkirtRow(-1)), false);
                    kpN--;
                    StraightKerb(wb, -1, c.SB, cuts[k1].S, null, cuts[k1]);
                }
                chains.Add((a0, kpN - a0));
            }
            // The inside ring: every chain's inner points (chain k ends at arm k1's cut, chain k1 starts at its other side).
            var innerP = scratchInner; innerP.Clear();
            float inset = Lined(half, paved) ? 1 : 0;
            foreach (var (a0, cn) in chains)
                for (int k = 0; k < cn; k++)
                {
                    ref var q = ref kp[a0 + k];
                    var ip = q.P + q.In * inset;
                    innerP.Add((ip, inset));
                    curK = innerP.Count - 1; PutRing(ip, q.Y, q.V, inset); curK = -1;
                }
            return FinishPolygon(at, paved, half, code, at, new double2(1, 0), new double2(0, 1), new double2(0, 1), new double2(1, 0), innerP, true, out fail);
        }

        /// <summary>A polygon of a road with markings (Rally/Road paints two-lane asphalt): only those need the inner ring that makes the kerb line exact.</summary>
        static bool Lined(float half, bool paved) => paved && half > 3;

        /// <summary>The ray p + d·t (t in [0, 1]) hits segment a–b: t.</summary>
        static bool RayHit(double2 p, double2 d, double2 a, double2 b, out double t)
        {
            t = 0;
            double2 q = b - a;
            double den = d.x * q.y - d.y * q.x;
            if (math.abs(den) < 1e-9) return false;
            double2 w = a - p;
            t = (w.x * q.y - w.y * q.x) / den;
            double v = (w.x * d.y - w.y * d.x) / den;
            return t > -1e-6 && t <= 1 && v >= -1e-6 && v <= 1 + 1e-6;
        }

        /// <summary>Distance from p to the nearest kerb of the polygon being built (its chains).</summary>
        static float KerbDistance(double2 p)
        {
            double best = double.MaxValue;
            foreach (var (a0, cn) in chains)
                for (int k = 0; k + 1 < cn; k++)
                {
                    double2 a = kp[a0 + k].P, ab = kp[a0 + k + 1].P - a; double l2 = math.lengthsq(ab);
                    double t = l2 > 1e-12 ? math.saturate(math.dot(p - a, ab) / l2) : 0;
                    best = math.min(best, math.distancesq(p, a + ab * t));
                }
            return (float)math.sqrt(best);
        }

        /// <summary>
        /// Check the inside ring is a simple counter-clockwise polygon, then write the polygon: per chain the kerb → inner band and the kerb →
        /// shoulder → skirt rings, and the ear-clipped inside. UVs as Rally/Road reads junction vertices: UV0 = (metres inside the kerb, along),
        /// UV1 = (half + 16 × code, −1), UV2 = the give-way coordinates (metres before the main road's edge line; metres along it from the side
        /// road's centre line toward its approach lane), or (−99, 0) for none.
        /// </summary>
        static JPoly FinishPolygon(double2 at, bool paved, float half, int code, double2 xe, double2 nOut, double2 edgeDir, double2 o, double2 nL,
            List<(double2 p, float d)> innerP, bool crossing, out string fail, float halfM = 0)
        {
            fail = null;
            if (ringN > 1 && math.distancesq(ring[0], ring[ringN - 1]) < 1e-4) ringN--;
            if (ringN < 3) { fail = "polygon too small"; return null; }
            double area = 0;
            for (int i = 0; i < ringN; i++) { var a = ring[i]; var b = ring[(i + 1) % ringN]; area += a.x * b.y - a.y * b.x; }
            if (area <= 1e-3) { fail = "polygon turned over"; return null; }
            for (int i = 0; i < ringN; i++)
            {
                double2 a0 = ring[i], a1 = ring[(i + 1) % ringN], lo = math.min(a0, a1), hi = math.max(a0, a1);
                for (int k = i + 2; k < ringN; k++)
                {
                    if (i == 0 && k == ringN - 1) continue;
                    double2 b0 = ring[k], b1 = ring[(k + 1) % ringN];
                    if (math.any(math.min(b0, b1) > hi) || math.any(math.max(b0, b1) < lo)) continue;
                    if (SegmentsCross(a0, a1, b0, b1)) { fail = "polygon not simple"; return null; }
                }
            }
            // Every tile that sees the node checks it the same way (so both tiles at a border cut alike); only its owner writes the mesh
            // (a ring that is simple ear-clips: the other tile need not).
            if (!Owns(planOwn, at)) return new JPoly { At = at, Paved = paved, V0 = jvN, T0 = jtN };
            // Give-way coordinates: g along nOut from the main road's edge line, x' along its edge from the side road's centre line (sheared
            // so that x' = 0 follows the side road's centre line), positive toward the approach lane (the driver's right).
            double2 tx = math.dot(edgeDir, nL) > 0 ? edgeDir : -edgeDir;
            double kShear = math.abs(math.dot(o, nOut)) > 1e-3 ? math.dot(o, tx) / math.dot(o, nOut) : 0;
            double2 sx = tx - kShear * nOut;
            float2 Gw(double2 p) => crossing ? new float2(-99, 0) : new float2((float)(math.dot(p - xe, nOut) + RoadConstants.EdgeInset(halfM)), (float)math.dot(p - xe, sx));
            var uv1 = new float2(half + 16 * code, -1);
            var poly = new JPoly { At = at, Paved = paved, V0 = jvN, T0 = jtN };
            void V(double2 p, float y, float d, float v)
            {
                jv.Room(jvN + 1);
                jv[jvN++] = new JVert { P = p, Y = y, Uv = new float2(d, v), Uv1 = uv1, Uv2 = Gw(p) };
            }
            void T(int a, int b, int c)   // counter-clockwise in (E, N): written clockwise, Unity's front face seen from above
            {
                jt.Room(jtN + 3);
                jt[jtN++] = a; jt[jtN++] = c; jt[jtN++] = b;
            }
            float dSh = -RoadConstants.ShoulderOf(half), dSk = dSh - SkirtOut;   // Rally/Road: the skirt past halfW + RALLY_SHOULDER(halfW)
            int ii = 0;
            foreach (var (a0, cn) in chains)
            {
                int vb = jvN;
                for (int k = 0; k < cn; k++)
                {
                    ref var q = ref kp[a0 + k];
                    var (ip, d) = innerP[ii++];
                    V(q.P, q.Y, 0, q.V); V(ip, q.Y, d, q.V); V(q.Sh, q.YSh, dSh, q.V); V(q.Sk, q.YSk, dSk, q.V);
                }
                for (int k = 0; k + 1 < cn; k++)
                {
                    int a = vb + 4 * k, b = a + 4;
                    if (innerP[ii - cn + k].d > 0 || innerP[ii - cn + k + 1].d > 0) { T(a, b, b + 1); T(a, b + 1, a + 1); }   // kerb → inner (the road lies left of the chain)
                    T(a + 2, b + 2, b); T(a + 2, b, a);               // shoulder → kerb
                    T(a + 3, b + 3, b + 2); T(a + 3, b + 2, a + 2);   // skirt → shoulder
                }
            }
            // The inside ring's vertices: a chain's inner point is its vertex already (written above, 4 per kerb point, the 2nd), a seam
            // point is new.
            if (ringMap.Length < ringN) ringMap = new int[ringN * 2];
            for (int i = 0; i < ringN; i++)
            {
                if (ringK[i] >= 0) { ringMap[i] = poly.V0 + 4 * ringK[i] + 1; continue; }
                ringMap[i] = jvN; V(ring[i], ringY[i], ringD[i], ringV[i]);
            }
            if (!EarClip()) { fail = "polygon not triangulated"; jvN = poly.V0; jtN = poly.T0; return null; }
            poly.Outline = true;
            // The kerb lines (fillets and straight pieces), for the carve under the fillets.
            poly.KerbP = new double2[chains.Count][]; poly.KerbY = new float[chains.Count][];
            for (int c = 0; c < chains.Count; c++)
            {
                var (a0, cn) = chains[c];
                poly.KerbP[c] = new double2[cn]; poly.KerbY[c] = new float[cn];
                for (int k = 0; k < cn; k++) { poly.KerbP[c][k] = kp[a0 + k].P; poly.KerbY[c][k] = kp[a0 + k].Y; }
            }
            poly.VN = jvN - poly.V0; poly.TN = jtN - poly.T0;
            return poly;
        }

        static bool SegmentsCross(double2 a, double2 b, double2 c, double2 d)
        {
            double Orient(double2 p, double2 q, double2 r) => (q.x - p.x) * (r.y - p.y) - (q.y - p.y) * (r.x - p.x);
            double o1 = Orient(a, b, c), o2 = Orient(a, b, d), o3 = Orient(c, d, a), o4 = Orient(c, d, b);
            return (o1 > 1e-9 && o2 < -1e-9 || o1 < -1e-9 && o2 > 1e-9) && (o3 > 1e-9 && o4 < -1e-9 || o3 < -1e-9 && o4 > 1e-9);
        }

        static int[] earNext = new int[256], earPrev = new int[256], ringMap = new int[256];
        static bool[] earReflex = new bool[256];

        /// <summary>Ear clipping of the inside ring (counter-clockwise, simple; its vertices at <see cref="ringMap"/>): O(n²) for the 20–60 points
        /// of a junction, testing only reflex points. A point on the line through its neighbours is dropped without a triangle.</summary>
        static bool EarClip()
        {
            int n = ringN;
            if (earNext.Length < n) { earNext = new int[n * 2]; earPrev = new int[n * 2]; earReflex = new bool[n * 2]; }
            for (int i = 0; i < n; i++) { earNext[i] = (i + 1) % n; earPrev[i] = (i + n - 1) % n; }
            double Cross2(int a, int b, int c) { var p = ring[a]; var q = ring[b]; var r = ring[c]; return (q.x - p.x) * (r.y - p.y) - (q.y - p.y) * (r.x - p.x); }
            // Only a reflex (or flat) vertex can lie inside an ear.
            for (int i = 0; i < n; i++) earReflex[i] = Cross2(earPrev[i], i, earNext[i]) <= 1e-9;
            void Tri(int a, int b, int c) { jt.Room(jtN + 3); jt[jtN++] = ringMap[a]; jt[jtN++] = ringMap[c]; jt[jtN++] = ringMap[b]; }
            int m = n, cur = 0, stall = 0;
            while (m > 3)
            {
                int pv = earPrev[cur], nx = earNext[cur];
                double cr = Cross2(pv, cur, nx);
                bool ear = cr > 1e-9;
                if (ear)
                    for (int k = earNext[nx]; k != pv; k = earNext[k])
                    {
                        if (!earReflex[k]) continue;
                        if (math.distancesq(ring[k], ring[pv]) < 1e-8 || math.distancesq(ring[k], ring[nx]) < 1e-8 || math.distancesq(ring[k], ring[cur]) < 1e-8) continue;
                        if (Cross2(pv, cur, k) >= -1e-12 && Cross2(cur, nx, k) >= -1e-12 && Cross2(nx, pv, k) >= -1e-12) { ear = false; break; }
                    }
                if (ear || stall > m && math.abs(cr) <= 1e-6)
                {
                    if (ear) Tri(pv, cur, nx);
                    earNext[pv] = nx; earPrev[nx] = pv; m--; cur = nx; stall = 0;
                    earReflex[pv] = Cross2(earPrev[pv], pv, nx) <= 1e-9; earReflex[nx] = Cross2(pv, nx, earNext[nx]) <= 1e-9;
                    continue;
                }
                cur = nx;
                if (++stall > 2 * m + 2) return false;
            }
            int x0 = cur, x1 = earNext[cur], x2 = earNext[x1];
            if (Cross2(x0, x1, x2) > 1e-12) Tri(x0, x1, x2);
            return true;
        }

        // ---- Applying the plans ---------------------------------------------------------------------------------------------------

        /// <summary>
        /// Grading's covered marks near a junction cut here belong to that junction: cleared on the side arms (every arm of a Crossing) to past
        /// their cut (and the rest of a covered stretch from the node), on the through arms over the side roads' width (else a main piece that
        /// a longer side road outranks in grading had a hole there).
        /// </summary>
        static void ClearCovered(List<Strip> strips, int[] stripOf, NodePlan node)
        {
            var j = node.J;
            float throughLim = 0;
            foreach (var a in j.Arms)
            {
                if (a.Through) continue;
                foreach (var t in j.Arms)
                    if (t.Through)
                    {
                        double sin = math.abs(a.Dir.x * t.Dir.y - a.Dir.y * t.Dir.x);
                        throughLim = math.max(throughLim, (float)((RoadConstants.FlatHalf(a.Half) + 1) / math.max(0.5, sin)));
                    }
            }
            foreach (var a in j.Arms)
            {
                var st = strips[stripOf[a.Line]]; var s = st.Smp;
                float lim = node.UnderAll ? (float)RoadJunctions.ArmReach : throughLim;
                if (!a.Through)
                {
                    if (node.Mouths != null) foreach (var c in node.Mouths) if (c.Strip == stripOf[a.Line] && c.Forward == a.Forward && c.SN == a.S) lim = c.Merge ? (float)RoadJunctions.ArmReach : math.abs(c.Cut.S - a.S) + 1;
                    if (node.Cross != null) foreach (var c in node.Cross.Cuts) if (c.strip == stripOf[a.Line] && c.forward == a.Forward && c.sn == a.S) lim = math.abs(c.cut.S - a.S) + 1;
                }
                else if (node.Piece && node.Cross != null)
                    foreach (var c in node.Cross.Cuts) if (c.strip == stripOf[a.Line] && c.forward == a.Forward && c.sn == a.S) lim = math.abs(c.cut.S - a.S) + 1;
                int n = s.Count;
                for (int k = 0; k < n; k++)
                {
                    int i = a.Forward ? k : n - 1 - k;
                    float d = a.Forward ? s[i].S - a.S : a.S - s[i].S;
                    if (d < -0.01f) continue;
                    if (d > RoadJunctions.ArmReach) break;
                    if (d <= lim) { st.Cov[i] = false; continue; }
                    if (a.Through || !st.Cov[i]) break;
                    st.Cov[i] = false;
                }
            }
        }

        /// <summary>
        /// The pieces (<see cref="NodePlan.Piece"/>, not compound ones) whose cut stretch on a run (node to cut, per arm) overlaps another
        /// junction's: a piece's, a compound's, or a mouth's (its side road's cut, its stretch of the main road between the tangent points).
        /// Of two pieces both are listed.
        /// </summary>
        static HashSet<NodePlan> ResolvePieceOverlaps(List<NodePlan> nodes, List<NodePlan> fixedPlans)
        {
            var spans = new List<(int strip, float lo, float hi, NodePlan node)>();
            void AddPlan(NodePlan node)
            {
                if (node.Cross != null) foreach (var (si, fw, sn, cut) in node.Cross.Cuts) spans.Add((si, math.min(sn, cut.S), math.max(sn, cut.S), node));
                if (node.Mouths != null)
                    foreach (var m in node.Mouths)
                    {
                        if (m.Cut != null) spans.Add((m.Strip, math.min(m.SN, m.Cut.S), math.max(m.SN, m.Cut.S), node));
                        foreach (var (si, lo, hi, _) in m.Gaps) spans.Add((si, lo, hi, node));
                    }
            }
            foreach (var n in nodes) if (n.Fail == null) AddPlan(n);
            foreach (var n in fixedPlans) AddPlan(n);
            spans.Sort((a, b) => a.strip != b.strip ? a.strip.CompareTo(b.strip) : a.lo.CompareTo(b.lo));
            var bad = new HashSet<NodePlan>();
            for (int k = 0; k + 1 < spans.Count; k++)
                for (int m = k + 1; m < spans.Count && spans[m].strip == spans[k].strip && spans[m].lo < spans[k].hi - 0.05f; m++)
                {
                    var a = spans[k].node; var b = spans[m].node;
                    if (a == b) continue;
                    bool pa = a.Piece && !fixedPlans.Contains(a), pb = b.Piece && !fixedPlans.Contains(b);
                    if (pa) bad.Add(a);
                    if (pb) bad.Add(b);
                }
            return bad;
        }

        /// <summary>A compound piece's arms: their runs are drawn (not Covered) from the node out to the cut.</summary>
        static void ClearCuts(List<Strip> strips, CrossPlan plan)
        {
            foreach (var (si, fw, sn, cut) in plan.Cuts)
            {
                var st = strips[si]; var s = st.Smp;
                float lo = math.min(sn, cut.S) - 0.01f, hi = math.max(sn, cut.S) + 1f;
                if (!fw) { lo = math.min(sn, cut.S) - 1f; hi = math.max(sn, cut.S) + 0.01f; }
                for (int i = 0; i < s.Count; i++) if (s[i].S >= lo && s[i].S <= hi) st.Cov[i] = false;
            }
        }

        static void ApplyJunctions(List<Strip> strips, List<NodePlan> plans)
        {
            void CutArm(int si, bool forward, float sn, Cut cut)
            {
                var st = strips[si];
                if (forward) Undraw(st.Drawn, sn - 0.01f, cut.S); else Undraw(st.Drawn, cut.S, sn + 0.01f);
                (st.Cuts ??= new List<Cut>()).Add(cut);
            }
            foreach (var node in plans)
            {
                if (node.Cross != null) foreach (var (si, fw, sn, cut) in node.Cross.Cuts) if (!node.Cross.KeepDrawn.Contains(cut)) CutArm(si, fw, sn, cut);
                if (node.Mouths == null) continue;
                foreach (var c in node.Mouths)
                {
                    foreach (var (si, lo, hi, side) in c.EdgeOnly)
                        (strips[si].Mouths ??= new List<(float, float, int, int)>()).Add(((lo + hi) * 0.5f, (hi - lo) * 0.5f, side, c.Mode + EdgeOnlyMode));
                    if (c.Merge) continue;
                    CutArm(c.Strip, c.Forward, c.SN, c.Cut);
                    foreach (var (si, t) in c.Tangents) (strips[si].Inserts ??= new List<Station>()).Add(t);
                    foreach (var (si, lo, hi, side) in c.Gaps)
                    {
                        var m = strips[si];
                        (m.Gaps ??= new List<(float, float, int)>()).Add((lo, hi, side));
                        (m.Mouths ??= new List<(float, float, int, int)>()).Add(((lo + hi) * 0.5f, (hi - lo) * 0.5f, side, c.Mode));
                    }
                }
            }
        }

        /// <summary>Bit 1: the −N side's shoulder and skirt are left out at <paramref name="s"/> (a junction mouth), bit 2: the +N side's.</summary>
        static int GapSides(Strip st, float s)
        {
            if (st.Gaps == null) return 0;
            int m = 0;
            foreach (var (a, b, side) in st.Gaps) if (s > a && s < b) m |= side < 0 ? 1 : 2;
            return m;
        }

        /// <summary>Near a junction mouth on the main road (its shoulder gap ± 2 m): the rows there are a polygon's seam, not clamped in bends.</summary>
        static bool NearGap(Strip st, float s)
        {
            if (st.Gaps == null) return false;
            foreach (var (a, b, _) in st.Gaps) if (s > a - 2 && s < b + 2) return true;
            return false;
        }

        /// <summary>Append a node's junction polygons when the tile owns the node.</summary>
        static void EmitJunction(NodePlan node, List<Strip> strips, Bounds25833? own, Utm33 origin, ref Blocks<Vertex> verts, ref int nv, IndexBuffer tarmac, IndexBuffer gravel)
        {
            if (node.InUnion) return;   // a merged cluster's surface is written instead (EmitUnion)
            {
                // A polygon is just over its main road (a Crossing: its highest arm), whose surface it continues (RibbonMesh.AssignLayers).
                // A piece over every arm it cuts (a cluster's joining ways run on under it).
                float layer = 0;
                if (node.Cross != null) foreach (var c in node.Cross.Cuts) layer = math.max(layer, strips[c.strip].Layer + 1);
                else if (node.Pieces != null && node.Pieces.Length > 0) layer = strips[node.Pieces[0].Strip].Layer;
                layer += 2;
                if (node.Cross?.Poly != null) Emit(node.Cross.Poly, layer, own, origin, ref verts, ref nv, tarmac, gravel);
                if (node.Cross != null) foreach (var d in node.Cross.Decals) Emit(d, layer + 1, own, origin, ref verts, ref nv, tarmac, gravel);
                if (node.Mouths != null) foreach (var m in node.Mouths) if (m.Poly != null) Emit(m.Poly, layer, own, origin, ref verts, ref nv, tarmac, gravel);
            }
        }

        static void Emit(JPoly p, float layer, Bounds25833? own, Utm33 origin, ref Blocks<Vertex> verts, ref int nv, IndexBuffer tarmac, IndexBuffer gravel, float tag = 0)
        {
            if (!Owns(own, p.At)) return;
            verts.Room(nv + p.VN);
            int b = nv;
            for (int i = 0; i < p.VN; i++)
            {
                ref var q = ref jv[p.V0 + i];
                ref var vx = ref verts[nv++];
                vx.Pos = new float3((float)(q.P.x - origin.E), q.Y, (float)(q.P.y - origin.N));
                vx.Normal = new float3(0, 1, 0); vx.UV = q.Uv; vx.UV1 = q.Uv1; vx.UV2 = q.Uv2; vx.UV3 = new float2(layer, tag);
                // A skirt's foot (written after its shoulder's edge) follows falling ground down.
                if (wGround == null || i == 0 || q.Uv1.y >= 0f || q.Uv.x > jv[p.V0 + i - 1].Uv.x - SkirtOut * 0.9f || jv[p.V0 + i - 1].Uv.x > -0.05f) continue;
                if (((int)(q.Uv1.x / 16) & RoadMarkings.DeckBit) != 0) continue;   // on a bridge the skirt ends at the slab
                ref var sh = ref verts[nv - 2];
                float under = wGround(new Utm33(q.P.x, q.P.y));
                if ((float.IsNaN(under) || sh.Pos.y - under > PolySkirtMost) && !(LowRoadAt(new Utm33(q.P.x, q.P.y), sh.Pos.y) < sh.Pos.y - SkirtLevel)) continue;
                FollowGround(sh.Pos, ref vx.Pos, origin);
            }
            var idx = p.Paved ? tarmac : gravel;
            for (int t = 0; t < p.TN; t++) idx.Add((uint)(b + jt[p.T0 + t] - p.V0));
            // Markings over a piece or a cluster (decals, DecalLift over it) are the ground too: they are drawn opaque over the whole
            // carriageway of a through run, and with the piece under them as the ground the tyres stood 3 cm inside them (owner 2026-12-12).
            // The car's ground: the drawn triangles but the skirts (UV0.x = metres inside the kerb, the skirt ring at −2), each corner once.
            var patch = new JunctionPatch { Rim = p.Outline ? p.KerbP.Length : 0, RimY = p.KerbY, At = p.At, Paved = p.Paved, KerbP = p.KerbP, KerbY = p.LowY ?? p.KerbY, Area = tag == AreaTag, NoCars = p.NoCars, KerbFlat = p.KerbFlat };
            if (p.LineP != null) { patch.KerbP = patch.KerbP.Concat(p.LineP).ToArray(); patch.KerbY = patch.KerbY.Concat(p.LineY).ToArray(); }
            if (patchCorner.Length < p.VN) patchCorner = new int[math.max(p.VN, patchCorner.Length * 2)];
            for (int i = 0; i < p.VN; i++) patchCorner[i] = -1;
            int kept = 0, corners = 0;
            for (int pass = 0; pass < 2; pass++)
            {
                if (pass == 1) { patch.Tri = new Corners(kept * 3, corners); patch.TriP = new NearPoints(p.At, corners); patch.TriY = new float[corners]; kept = 0; }
                for (int t = 0; t + 2 < p.TN; t += 3)
                {
                    ref var a = ref jv[jt[p.T0 + t]]; ref var bb = ref jv[jt[p.T0 + t + 1]]; ref var c = ref jv[jt[p.T0 + t + 2]];
                    if (Skirt(a) || Skirt(bb) || Skirt(c)) continue;
                    if (p.SurfaceOnly && (a.Uv.x < -0.01f || bb.Uv.x < -0.01f || c.Uv.x < -0.01f)) continue;
                    for (int k = 0; k < 3; k++)
                    {
                        int v = jt[p.T0 + t + k] - p.V0;
                        if (pass == 0) { if (patchCorner[v] < 0) patchCorner[v] = corners++; continue; }
                        int ci = patchCorner[v];
                        patch.Tri[kept * 3 + k] = ci; patch.TriP[ci] = jv[p.V0 + v].P; patch.TriY[ci] = jv[p.V0 + v].Y;
                    }
                    kept++;
                }
            }
            // A skirt vertex: past the polygon's shoulder (its half width is UV1.x less 16 × its code, as Rally/Road reads it).
            static bool Skirt(in JVert q) => q.Uv.x < -RoadConstants.ShoulderOf(math.max(q.Uv1.x - 16 * math.floor(q.Uv1.x / 16), 1)) - 0.01f;
            LastJunctionSurfaces.Add(patch);
        }
    }
}
