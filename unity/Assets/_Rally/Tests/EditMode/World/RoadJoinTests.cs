using System.Collections.Generic;
using NUnit.Framework;
using Rally.Core;
using Rally.Gameplay;
using Rally.Geo;
using Rally.Roads;
using Rally.World;
using Unity.Mathematics;
using UnityEngine;

namespace Rally.Tests.World
{
    /// <summary>
    /// "The streets are still badly joined. Make sure lines etc are properly connected" (2026-11-22; the join survey,
    /// PreviewShots -previewContinuity, joins.txt). Each way was smoothed alone with its ends on its last OSM edge, and each
    /// run's ribbon ended square to its own last segment: two ways joined in a bend met at the OSM corner with a wedge open on
    /// the outside and two ribbons overlapping on the inside, edge lines crossing. The centre dashes restarted at every way.
    /// A side road's ribbon ran 0–5 m into the main road (coplanar: z-fight, its lines over the main road's) and the main
    /// road's edge line was painted across the mouth.
    /// </summary>
    public class RoadJoinTests
    {
        static float Flat(Utm33 p) => 100f;
        static readonly TileKey Key = new TileKey(TileKind.Coarse, 0, 0);

        static RoadWay Way(long id, string kind, params double[] en)
        {
            var w = new RoadWay { Id = id };
            w.Tags["highway"] = kind;
            w.Tags["surface"] = "asphalt";
            for (int i = 0; i + 1 < en.Length; i += 2) w.Nodes.Add(new Utm33(en[i], en[i + 1]));
            return TestWidths.Legacy(w);
        }

        static RoadGraphData Data(params RoadWay[] ways) { var d = new RoadGraphData(); d.Ways.AddRange(ways); return d; }

        /// <summary>A surface over a point as Rally/Road reads it. <see cref="MouthNeg"/> / <see cref="MouthPos"/>: the mouth parameter per side
        /// with the edge line's mode taken off (<see cref="ModeNeg"/> …); <see cref="Junction"/>: a junction polygon's (UV1.y &lt; 0), whose
        /// <see cref="U"/> is given as the ribbon's would be (from <see cref="Kerb"/>, the metres inside its kerb) and <see cref="G"/>,
        /// <see cref="X"/> are the give-way coordinates; <see cref="Code"/> the marking code, <see cref="Half"/> the half width.</summary>
        internal struct Surface
        {
            public float Y, U, V, MouthNeg, MouthPos, Half, Kerb, G, X, Layer; public int Code, ModeNeg, ModePos; public bool Junction;
        }

        /// <summary>UV1.x = half + 16 × code (RibbonMesh, Rally/Road).</summary>
        internal static int CodeOf(float uv1x) => (int)math.floor(uv1x / 16 + 1e-4f);

        /// <summary>A mouth value: (S − centre) / half length + <see cref="RibbonMesh.MouthModeStep"/> × mode.</summary>
        internal static float MouthOf(float m, out int mode) { mode = (int)math.round(m / RibbonMesh.MouthModeStep); return m - RibbonMesh.MouthModeStep * mode; }

        /// <summary>
        /// Every ribbon surface drawn over the point (a point on an edge two triangles share counts once). Rally/Road leaves out
        /// a road's shoulder and skirt in a junction mouth on that side (|UV2| &lt; RibbonMesh.MouthKeep) and where it lies on another road's
        /// carriageway (UV3.y): not drawn. <see cref="Surface.Layer"/>: the depth layer (UV3.x).
        /// </summary>
        internal static List<Surface> At(Mesh m, Utm33 origin, double2 p)
        {
            var v = m.vertices; var t = m.triangles; var uv = m.uv;
            var uv2 = new List<Vector2>(); m.GetUVs(2, uv2);
            var uv1 = new List<Vector2>(); m.GetUVs(1, uv1);
            var uv3 = new List<Vector2>(); m.GetUVs(3, uv3);
            var list = new List<Surface>();
            for (int i = 0; i < t.Length; i += 3)
            {
                double2 a = new double2(origin.E + v[t[i]].x, origin.N + v[t[i]].z), b = new double2(origin.E + v[t[i + 1]].x, origin.N + v[t[i + 1]].z), c = new double2(origin.E + v[t[i + 2]].x, origin.N + v[t[i + 2]].z);
                double2 v0 = b - a, v1 = c - a, v2 = p - a;
                double den = v0.x * v1.y - v1.x * v0.y;
                if (math.abs(den) < 1e-12) continue;
                double w1 = (v2.x * v1.y - v1.x * v2.y) / den, w2 = (v0.x * v2.y - v2.x * v0.y) / den, w0 = 1 - w1 - w2;
                if (w0 < -1e-7 || w1 < -1e-7 || w2 < -1e-7) continue;
                float f0 = (float)w0, f1 = (float)w1, f2 = (float)w2;
                float x1 = uv1[t[i]].x; int code = CodeOf(x1);
                float half = x1 - 16 * code;
                bool jn = uv1[t[i]].y < 0;
                float u = uv[t[i]].x * f0 + uv[t[i + 1]].x * f1 + uv[t[i + 2]].x * f2;
                float m2x = uv2.Count > 0 ? uv2[t[i]].x * f0 + uv2[t[i + 1]].x * f1 + uv2[t[i + 2]].x * f2 : RibbonMesh.NoMouth;
                float m2y = uv2.Count > 0 ? uv2[t[i]].y * f0 + uv2[t[i + 1]].y * f1 + uv2[t[i + 2]].y * f2 : RibbonMesh.NoMouth;
                var s = new Surface
                {
                    Y = v[t[i]].y * f0 + v[t[i + 1]].y * f1 + v[t[i + 2]].y * f2,
                    U = jn ? 0.5f + (half - u) / (2 * half) : u,
                    V = uv[t[i]].y * f0 + uv[t[i + 1]].y * f1 + uv[t[i + 2]].y * f2,
                    Half = half, Code = code, Junction = jn, Kerb = jn ? u : half - math.abs((u - 0.5f) * 2 * half),
                    G = jn ? m2x : 0, X = jn ? m2y : 0,
                    Layer = uv3.Count > 0 ? uv3[t[i]].x * f0 + uv3[t[i + 1]].x * f1 + uv3[t[i + 2]].x * f2 : 0,
                };
                float cover = uv3.Count > 0 ? uv3[t[i]].y * f0 + uv3[t[i + 1]].y * f1 + uv3[t[i + 2]].y * f2 : 0;
                int mn = 0, mp = 0;
                s.MouthNeg = jn ? RibbonMesh.NoMouth : MouthOf(m2x, out mn); s.MouthPos = jn ? RibbonMesh.NoMouth : MouthOf(m2y, out mp);
                // Mode 3 and up (RibbonMesh.EdgeOnlyMode): only the edge line takes the mouth, the shoulder stays.
                bool keepN = mn >= RibbonMesh.EdgeOnlyMode, keepP = mp >= RibbonMesh.EdgeOnlyMode;
                s.ModeNeg = keepN ? mn - RibbonMesh.EdgeOnlyMode : mn; s.ModePos = keepP ? mp - RibbonMesh.EdgeOnlyMode : mp;
                float e = math.abs((s.U - 0.5f) * 2 * half) - half;
                if (!jn && (s.U < 0 || s.U > 1) && !(s.U < 0.5f ? keepN : keepP) && math.abs(s.U < 0.5f ? s.MouthNeg : s.MouthPos) < RibbonMesh.MouthKeep(e)) continue;
                if (!jn && cover > 0f && e > 0.02f) continue;
                bool same = false;
                foreach (var o in list) if (math.abs(o.Y - s.Y) < 1e-3f && math.abs(o.U - s.U) < 1e-3f && math.abs(o.V - s.V) < 1e-3f) same = true;
                if (!same) list.Add(s);
            }
            return list;
        }

        // ---- Two ways end to end in a bend --------------------------------------------------------------------

        /// <summary>A two-lane road bending 40° at the node where one OSM way ends and the next begins (nodes every 10 m).</summary>
        static RoadGraphData Bend(out double2 joint, out double2 dirIn, out double2 dirOut)
        {
            joint = new double2(500, 500);
            dirIn = new double2(1, 0);
            dirOut = new double2(math.cos(math.radians(40)), math.sin(math.radians(40)));
            var a = new List<double>(); var b = new List<double>();
            for (int i = 10; i >= 0; i--) { var p = joint - dirIn * (i * 10); a.Add(p.x); a.Add(p.y); }
            for (int i = 0; i <= 10; i++) { var p = joint + dirOut * (i * 10); b.Add(p.x); b.Add(p.y); }
            return Data(Way(1, "secondary", a.ToArray()), Way(2, "secondary", b.ToArray()));
        }

        [Test]
        public void TwoWaysInABend_OneSurfaceAcrossTheJoint_NoWedgeNoOverlap()
        {
            var lines = new RoadGraph().SetTile(Key, Bend(out var j, out var din, out var dout), Flat);
            var mesh = RibbonMesh.Build(lines, Key.Origin);
            try
            {
                // Across the whole width (shoulders too), 2 m either side of the joint along the bisector: one surface everywhere.
                var t = math.normalize(din + dout); var n = new double2(-t.y, t.x);
                float outer = TestWidths.TwoLaneHalf + RoadConstants.ShoulderOf(TestWidths.TwoLaneHalf) - 0.3f;
                int miss = 0, twice = 0;
                for (double x = -1; x <= 1; x += 0.1)
                    for (double o = -outer; o <= outer; o += 0.25)
                    {
                        int c = At(mesh, Key.Origin, j + t * x + n * o).Count;
                        if (c == 0) miss++; else if (c > 1) twice++;
                    }
                Assert.AreEqual(0, miss, "no wedge open on the outside of the bend");
                Assert.AreEqual(0, twice, "no two ribbons over each other on the inside");
            }
            finally { Object.DestroyImmediate(mesh); }
        }

        [Test]
        public void TwoWaysInABend_SmoothedTogether_NoCornerAtTheJoint()
        {
            var lines = new RoadGraph().SetTile(Key, Bend(out var j, out _, out _), Flat);
            RoadPolyline a = lines.Find(l => l.Id == 1), b = lines.Find(l => l.Id == 2);
            var sa = a.Samples; var sb = b.Samples;
            Assert.Less(math.distance(sa[sa.Count - 1].P, j), 1e-6, "the first way still ends on the node");
            Assert.Less(math.distance(sb[0].P, j), 1e-6, "the second way still starts on it");
            float Turn(double2 a, double2 b, double2 c) => math.degrees((float)math.acos(math.clamp(math.dot(math.normalize(b - a), math.normalize(c - b)), -1, 1)));
            float atJoint = Turn(sa[sa.Count - 2].P, j, sb[1].P);
            float around = 0;
            for (int i = math.max(1, sa.Count - 4); i < sa.Count - 1; i++) around = math.max(around, Turn(sa[i - 1].P, sa[i].P, sa[i + 1].P));
            for (int i = 1; i < math.min(sb.Count - 1, 4); i++) around = math.max(around, Turn(sb[i - 1].P, sb[i].P, sb[i + 1].P));
            Assert.Less(atJoint, 30f, "the 40° OSM corner is not kept at the joint (each way was smoothed alone, its end on its last OSM edge)");
            Assert.Greater(around, 3f, $"the turn is spread over the curve on both sides ({atJoint:0.0}° at the joint, {around:0.0}° next to it)");
        }

        /// <summary>
        /// Two ways of one road end to end in a 20° bend, a side road joining the second way 20 m after the joint (a junction
        /// node: pinned too). Pulling the junction node back onto OSM moved the joint off its node (each pinned node's offset
        /// fades over 40 m), and only the way graded with that junction in its context ended off it: the next way started
        /// 0.1–2.5 m away, a gap across the road (the "joint ribbon gaps" of 33517c5, 2026-11-22).
        /// </summary>
        [Test]
        public void JointNextToAJunction_BothWaysEndOnTheNode_NoGapAcrossTheRoad()
        {
            var joint = new double2(500, 500);
            var din = new double2(1, 0);
            var dout = new double2(math.cos(math.radians(20)), math.sin(math.radians(20)));
            var a = new List<double>(); var b = new List<double>();
            for (int i = 10; i >= 0; i--) { var p = joint - din * (i * 10); a.Add(p.x); a.Add(p.y); }
            for (int i = 0; i <= 10; i++) { var p = joint + dout * (i * 10); b.Add(p.x); b.Add(p.y); }
            var side = joint + dout * 20;
            var data = Data(Way(1, "secondary", a.ToArray()), Way(2, "secondary", b.ToArray()), Way(3, "residential", side.x, side.y, side.x + 20, side.y - 60));
            var lines = new RoadGraph().SetTile(Key, data, Flat);
            var sa = lines.Find(l => l.Id == 1).Samples; var sb = lines.Find(l => l.Id == 2).Samples;
            Assert.Less(math.distance(sa[sa.Count - 1].P, joint), 1e-6, "the first way ends on the joint node");
            Assert.Less(math.distance(sb[0].P, joint), 1e-6, "the second way starts on it");
            var mesh = RibbonMesh.Build(lines, Key.Origin);
            try
            {
                var t = math.normalize(din + dout); var n = new double2(-t.y, t.x);
                float outer = TestWidths.TwoLaneHalf + RoadConstants.ShoulderOf(TestWidths.TwoLaneHalf) - 0.15f;
                int miss = 0;
                for (double x = -1.5; x <= 1.5; x += 0.05)
                    for (double o = -outer; o <= outer; o += 0.25)
                        if (At(mesh, Key.Origin, joint + t * x + n * o).Count == 0) miss++;
                Assert.AreEqual(0, miss, "no ribbon gap across the joint");
            }
            finally { Object.DestroyImmediate(mesh); }
        }

        /// <summary>
        /// A roundabout of 12 m radius sampled every 5 m (24° per sample): its ribbon was a polygon, the carriageway edge cut
        /// straight across between samples (0.3 m inside the circle at mid-chord) and the edge lines bent at every sample.
        /// The carriageway follows the circle within 0.15 m now.
        /// </summary>
        [Test]
        public void TightCurve_CarriagewayFollowsTheCircle_NotAPolygon()
        {
            const double R = 12; var c = new double2(500, 500);
            var samples = new List<RoadSample>();
            int n = (int)(1.5 * math.PI * R / 5);
            for (int i = 0; i <= n; i++)
            {
                double a = i * 5 / R;
                samples.Add(new RoadSample { P = c + R * new double2(math.cos(a), math.sin(a)), RoadY = 100, S = i * 5f });
            }
            float half = TestWidths.OneLaneHalf;
            var line = new RoadPolyline { Id = 1, Kind = "residential", Lanes = new LaneSpec(half, 6), Paved = true, Samples = samples, Length = n * 5f, WayLength = n * 5f };
            var mesh = RibbonMesh.Build(new List<RoadPolyline> { line }, Key.Origin);
            try
            {
                int off = 0;
                for (double a = 10 / R; a <= (n - 2) * 5 / R; a += 0.01)
                    foreach (var r in new[] { R + half - 0.15, R - half + 0.15 })
                    {
                        var hits = At(mesh, Key.Origin, c + r * new double2(math.cos(a), math.sin(a)));
                        if (hits.Count != 1 || hits[0].U < 0 || hits[0].U > 1) off++;
                    }
                Assert.AreEqual(0, off, "points 0.15 m inside the circle's carriageway edges are on the carriageway");
            }
            finally { Object.DestroyImmediate(mesh); }
        }

        // ---- Two roads drawn over each other -------------------------------------------------------------------

        /// <summary>A road and a street side by side on a slope lie on each other some 25 cm apart: what the mesh hands the car's ground (IRoadOverlaps) is the topmost drawn surface there,
        /// not the nearest road's (the car stood inside the asphalt, Oslo 2026-12-27).</summary>
        [Test]
        public void WhereTwoRoadsLieOnEachOther_TheTopmostDrawnIsHandedOver()
        {
            float Slope(Utm33 p) => 100f + (float)(p.N - 500) * 0.05f;
            var a = Way(1, "secondary", 300, 500, 700, 500); var b = Way(2, "residential", 300, 505, 700, 505); a.Tags["width"] = b.Tags["width"] = "8";
            var graph = new RoadGraph(); var lines = graph.SetTile(Key, Data(a, b), Slope);
            var mesh = RibbonMesh.Build(lines, Key.Origin);
            try
            {
                graph.SetJunctionSurfaces(Key, RibbonMesh.LastJunctionSurfaces);
                Assert.IsFalse(graph.JunctionSurfaceAt(new Utm33(500, 501), out _, out _), "it is no junction");
                int two = 0;
                for (double e = 340; e < 660; e += 7.3) for (double n = 497; n < 508.5; n += 0.4)
                {
                    var hits = At(mesh, Key.Origin, new double2(e, n)); float top = float.MinValue; foreach (var h in hits) top = math.max(top, h.Y);
                    // Where the nearest road's own height lies under what is drawn, the drawn one is handed over.
                    if (hits.Count == 0 || !graph.Nearest(new Utm33(e, n), 16, RoadLayer.Ground, out var q) || q.Distance > q.Half) continue;
                    if (top - (q.RoadY + RoadConstants.RoadLift + RoadConstants.SurfaceLift((float)q.Distance, q.Half)) < 0.05f) continue;
                    two++; Assert.IsTrue(graph.OverlapTop(new Utm33(e, n), out float y), $"({e}, {n})"); Assert.AreEqual(top, y, 0.01f, $"({e}, {n})");
                }
                Assert.Greater(two, 50, "they do lie on each other");
            }
            finally { Object.DestroyImmediate(mesh); }
        }

        // ---- Centre dashes across a join -----------------------------------------------------------------------

        [TestCase(false)]
        [TestCase(true)]
        public void CentreDashes_CentredOnEveryWayEnd(bool secondReversed)
        {
            // 107 m and 83 m: neither a whole number of 12 m dash periods.
            var a = Way(1, "secondary", 0, 300, 107, 300);
            var b = secondReversed ? Way(2, "secondary", 190, 300, 107, 300) : Way(2, "secondary", 107, 300, 190, 300);
            var lines = new RoadGraph().SetTile(Key, Data(a, b), Flat);
            var mesh = RibbonMesh.Build(lines, Key.Origin);
            try
            {
                // The along coordinate (v·4) at the joint, seen from either side, is a dash centre (DashShift into a dash period).
                foreach (var x in new[] { 106.95, 107.05 })
                {
                    var s = At(mesh, Key.Origin, new double2(x, 300));
                    Assert.AreEqual(1, s.Count);
                    float along = s[0].V * 4, phase = math.frac(along / RibbonMesh.DashPeriod);
                    Assert.Less(math.min(phase, 1 - phase) * RibbonMesh.DashPeriod, 0.2f, $"a dash centre at the joint ({x}: along {along:0.00})");
                }
                // And each way's pattern keeps close to 12 m (whole periods over its length).
                Assert.AreEqual(RibbonMesh.DashPeriod * 9 / 107f, RibbonMesh.AlongScale(107), 1e-4);
            }
            finally { Object.DestroyImmediate(mesh); }
        }

        // ---- Grading: the ways that took a way's height, from an index --------------------------------------------

        [Test]
        public void WhileOtherTilesRoadsWait_SignsAndLightsWaitToo()
        {
            // Placing a town tile's signs took 0.1–0.7 s, in the start area's critical path (the car's tile shows its roads once
            // its 8 neighbours' are drawn): signs, lights, houses and forest go after the other tiles' roads.
            var later = GameController.AfterOtherRoads(OverlayData.Features | OverlayData.Signs, OverlayData.Signs | OverlayData.Lights);
            Assert.AreEqual(OverlayData.Features | OverlayData.Signs | OverlayData.Lights, later);
            Assert.AreEqual(OverlayData.None, GameController.AfterOtherRoads(OverlayData.Roads | OverlayData.Surfaces, OverlayData.None) & (OverlayData.Roads | OverlayData.Surfaces), "the roads never wait");
        }

        // ---- A side road meeting a main road -------------------------------------------------------------------

        /// <summary>A two-lane main road west–east and a residential road from the north ending on it at a shared node.</summary>
        static List<RoadPolyline> Tee(out RoadGraph g)
        {
            var main = Way(1, "secondary", 300, 500, 400, 500, 500, 500, 600, 500, 700, 500);
            var side = Way(2, "residential", 500, 600, 500, 550, 500, 500);
            g = new RoadGraph();
            return g.SetTile(Key, Data(main, side), Flat);
        }

        [Test]
        public void SideRoad_EndsOnTheMainRoadsEdge_NoOverlapNoGap()
        {
            var lines = Tee(out _);
            var mesh = RibbonMesh.Build(lines, Key.Origin);
            try
            {
                float halfM = TestWidths.TwoLaneHalf, halfS = TestWidths.OneLaneHalf;
                // Inside the main road's carriageway, across the side road's width: only the main road's surface.
                for (double y = 500 - halfM + 0.1; y <= 500 + halfM - 0.05; y += 0.1)
                    for (double x = 500 - halfS; x <= 500 + halfS; x += 0.25)
                        Assert.AreEqual(1, At(mesh, Key.Origin, new double2(x, y)).Count, $"one surface at {x:0.00}, {y:0.00}");
                // From the main road's edge out along the side road: drawn, one surface, no gap.
                for (double y = 500 + halfM + 0.02; y <= 500 + halfM + 12; y += 0.1)
                    for (double x = 500 - halfS + 0.1; x <= 500 + halfS - 0.1; x += 0.5)
                        Assert.AreEqual(1, At(mesh, Key.Origin, new double2(x, y)).Count, $"the side road at {x:0.00}, {y:0.00}");
            }
            finally { Object.DestroyImmediate(mesh); }
        }

        /// <summary>
        /// The side road graded before the main road came in (another tile), or off its height: grading never marked it covered
        /// on the main road, and its ribbon ran on into it, two surfaces over the main road's carriageway (z-fight; 5 800 of 8 100
        /// mouths in Lillehammer, 2026-11-22). Its way end on the main road's band ends it on the main road's edge all the same.
        /// </summary>
        [TestCase(0f)]
        [TestCase(0.8f)]
        public void SideRoadNotMarkedCovered_StillEndsOnTheMainRoadsEdge(float offHeight)
        {
            var lines = Tee(out _);
            var side = lines.Find(l => l.Id == 2).Samples;
            for (int i = 0; i < side.Count; i++) { var q = side[i]; q.Covered = false; q.RoadY += offHeight; side[i] = q; }
            var mesh = RibbonMesh.Build(lines, Key.Origin);
            try
            {
                float halfM = TestWidths.TwoLaneHalf, halfS = TestWidths.OneLaneHalf;
                for (double y = 500 - halfM + 0.1; y <= 500 + halfM - 0.05; y += 0.1)
                    for (double x = 500 - halfS; x <= 500 + halfS; x += 0.25)
                        Assert.AreEqual(1, At(mesh, Key.Origin, new double2(x, y)).Count, $"one surface at {x:0.00}, {y:0.00}");
                for (double y = 500 + halfM + 0.02; y <= 500 + halfM + 12; y += 0.1)
                    for (double x = 500 - halfS + 0.1; x <= 500 + halfS - 0.1; x += 0.5)
                        Assert.AreEqual(1, At(mesh, Key.Origin, new double2(x, y)).Count, $"the side road at {x:0.00}, {y:0.00}");
            }
            finally { Object.DestroyImmediate(mesh); }
        }

        /// <summary>
        /// A crossing of two streets, each split into two ways at the node (four way ends, four lengths), none marked covered by
        /// grading. A guard for <c>RibbonMesh.EndsOnOtherRoads</c>: in Drammen it took every arm's end for a side road of another
        /// arm and cut them all back, leaving the middle of the crossing bare (2026-11-23); a way that goes on through the node
        /// in another way is now left as it is. (This layout did not show the hole without the fix: which arm Mouths picks as
        /// the main road depends on the order of the runs.)
        /// </summary>
        [Test]
        public void CrossingOfSplitStreets_NoHoleInTheMiddle()
        {
            var data = Data(Way(1, "residential", 300, 500, 400, 500, 500, 500), Way(2, "residential", 500, 500, 600, 500, 650, 500),
                Way(3, "residential", 500, 200, 400 + 100, 350, 500, 500), Way(4, "residential", 500, 500, 500, 620, 500, 750));
            var lines = new RoadGraph().SetTile(Key, data, Flat);
            foreach (var l in lines) { var sm = l.Samples; for (int i = 0; i < sm.Count; i++) { var q = sm[i]; q.Covered = false; sm[i] = q; } }
            var mesh = RibbonMesh.Build(lines, Key.Origin);
            try
            {
                float h = TestWidths.OneLaneHalf - 0.1f;
                int miss = 0;
                for (double a = -10; a <= 10; a += 0.25)
                    for (double b = -h; b <= h; b += 0.25)
                    {
                        if (At(mesh, Key.Origin, new double2(500 + a, 500 + b)).Count == 0) miss++;
                        if (At(mesh, Key.Origin, new double2(500 + b, 500 + a)).Count == 0) miss++;
                    }
                Assert.AreEqual(0, miss, "both streets drawn through the crossing");
            }
            finally { Object.DestroyImmediate(mesh); }
        }

        [Test]
        public void SideRoad_FlaresToTheCornerRadius_AndTheMainRoadsEdgeLineBreaks()
        {
            var lines = Tee(out _);
            var mesh = RibbonMesh.Build(lines, Key.Origin);
            try
            {
                float halfM = TestWidths.TwoLaneHalf, halfS = TestWidths.OneLaneHalf, r = RibbonMesh.MouthRadius("residential");
                // Just outside the main road's edge, the side road's carriageway is about r wider on each side (the kerb radius).
                double y = 500 + halfM + 0.05;
                Assert.AreEqual(1, At(mesh, Key.Origin, new double2(500 + halfS + r * 0.8, y)).Count, "the flare reaches out towards the radius");
                Assert.AreEqual(1, At(mesh, Key.Origin, new double2(500 - halfS - r * 0.8, y)).Count);
                // The main road's edge line (u side of the mouth): broken over the mouth, painted away from it; never on the far side.
                var mouth = At(mesh, Key.Origin, new double2(500, 500 + halfM - 0.35));
                Assert.AreEqual(1, mouth.Count);
                var s = mouth[0];
                float m = s.U < 0.5f ? s.MouthNeg : s.MouthPos, other = s.U < 0.5f ? s.MouthPos : s.MouthNeg;
                Assert.Less(math.abs(m), 1f, "the edge line on the side road's side is broken across the mouth");
                Assert.GreaterOrEqual(math.abs(other), 1f, "the other edge line goes on");
                var away = At(mesh, Key.Origin, new double2(530, 500 + halfM - 0.35))[0];
                Assert.GreaterOrEqual(math.abs(away.U < 0.5f ? away.MouthNeg : away.MouthPos), 1f, "30 m on the edge line is painted again");
            }
            finally { Object.DestroyImmediate(mesh); }
        }

        [Test]
        public void SideRoadCrossingTheMainRoad_TwoMouths_NotDrawnOverTheMainRoad()
        {
            var main = Way(1, "primary", 300, 500, 400, 500, 500, 500, 600, 500, 700, 500);
            var cross = Way(2, "residential", 500, 400, 500, 450, 500, 500, 500, 550, 500, 600);
            var lines = new RoadGraph().SetTile(Key, Data(main, cross), Flat);
            var mesh = RibbonMesh.Build(lines, Key.Origin);
            try
            {
                float halfM = TestWidths.TwoLaneHalf;
                for (double y = 500 - halfM + 0.1; y <= 500 + halfM - 0.1; y += 0.2)
                {
                    var at = At(mesh, Key.Origin, new double2(500, y));
                    var cr = lines.Find(l => l.Id == 2);
                    Assert.AreEqual(1, at.Count, $"one surface on the main road at {y:0.0}: " + string.Join(" ", at.ConvertAll(q => $"[u {q.U:0.000} v {q.V:0.00} y {q.Y:0.00}]"))
                        + " crossing samples: " + string.Join(" ", cr.Samples.FindAll(q => q.P.y > 485 && q.P.y < 515).ConvertAll(q => $"{q.P.y:0.0}{(q.Covered ? "C" : "")}")));
                }
                Assert.AreEqual(1, At(mesh, Key.Origin, new double2(500, 500 + halfM + 1)).Count, "the crossing road north of the mouth");
                Assert.AreEqual(1, At(mesh, Key.Origin, new double2(500, 500 - halfM - 1)).Count, "and south of it");
            }
            finally { Object.DestroyImmediate(mesh); }
        }
    }
}
