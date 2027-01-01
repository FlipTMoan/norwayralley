using System.Collections.Generic;
using NUnit.Framework;
using Rally.Core;
using Rally.Geo;
using Rally.Roads;
using Rally.World;
using Unity.Mathematics;
using UnityEngine;
using static Rally.Tests.World.RoadJoinTests;

namespace Rally.Tests.World
{
    /// <summary>
    /// Roads drawn as wide as they are (2026-11-25): the width per sample comes from NVDB Vegbredde (838, else 583), else the OSM width
    /// tag, else the norm for the class and lanes (<see cref="RoadWidths"/>); the carve, the ribbon, its shoulder and markings follow it,
    /// and a junction may join two sides of one road of different widths. It replaces two fixed carriageways (10.5 m and 4.5 m).
    /// </summary>
    public class RoadWidthTests
    {
        static float Flat(Utm33 p) => 100f;
        static readonly TileKey Key = new TileKey(TileKind.Coarse, 0, 0);

        static RoadWay Way(long id, string kind, params double[] en)
        {
            var w = new RoadWay { Id = id };
            w.Tags["highway"] = kind;
            w.Tags["surface"] = "asphalt";
            for (int i = 0; i + 1 < en.Length; i += 2) w.Nodes.Add(new Utm33(en[i], en[i + 1]));
            return w;
        }

        static RoadGraphData Data(params RoadWay[] ways) { var d = new RoadGraphData(); d.Ways.AddRange(ways); return d; }

        static RoadSurfaceLine WidthLine(float width, int type, params double[] en)
        {
            var l = new RoadSurfaceLine { Width = width, WidthType = type, BothWays = true };
            for (int i = 0; i + 1 < en.Length; i += 2) l.Points.Add(new Utm33(en[i], en[i + 1]));
            return l;
        }

        static float HalfAt(RoadGraph g, double e, double n) { Assert.IsTrue(g.Nearest(new Utm33(e, n), 10, out var h), $"a road near {e} {n}"); return h.Half; }

        /// <summary>NVDB's width is still both roads' where a ramp goes down beside the road: the road's edge hung 6 m up over the middle of the ramp (Bjørvika, 59.90597, 10.74419).</summary>
        [Test]
        public void ARegisteredWidthLeavesTheLanesOfARoadOnAnotherLevelFree()
        {
            var ways = Data(Way(1, "secondary", 200, 500, 500, 500, 800, 500), Way(2, "residential", 200, 491, 500, 491, 800, 491));
            var width = new List<RoadSurfaceLine> { WidthLine(16f, 838, 200, 500, 800, 500) };
            (float road, float ramp) Halves(bool rule, float lower)
            {
                RoadGraph.RoomForLevels = rule;
                try { var g = new RoadGraph(); g.SetTile(Key, ways, p => p.N < 495.5 ? 100f - lower : 100f, width); return (HalfAt(g, 500, 500), HalfAt(g, 500, 491)); }
                finally { RoadGraph.RoomForLevels = true; }
            }
            var before = Halves(false, 5f); Assert.Greater(before.road + before.ramp, 9f, "before: over the lower road's lanes (else this shows nothing)");
            var now = Halves(true, 5f); Assert.LessOrEqual(now.road + now.ramp, 8.01f, "a metre between their lanes"); Assert.GreaterOrEqual(now.road, 3.75f, "never under its class's width");
            Assert.AreEqual(before.road, Halves(true, 0f).road, 1e-4, "on one level the registered width stays");
        }

        /// <summary>... and it narrows and widens 1 in 20 a side, stays narrow between two narrow places near each other, and narrows before the way it goes on as (way 241947708, 59.92337, 10.81606: 7.5, 4.5, 7.25 m within 60 m).</summary>
        [Test]
        public void TheWidthBesideARoadOnAnotherLevelChangesWithoutAStep()
        {
            // The lower road runs beside from E 400 to 430 and from 460 to 490 only; the upper one goes on as another way at E 520.
            var ways = Data(Way(1, "secondary", 200, 500, 360, 500, 520, 500), Way(3, "secondary", 520, 500, 700, 500, 900, 500), Way(2, "residential", 400, 491, 415, 491, 430, 491), Way(4, "residential", 460, 491, 475, 491, 490, 491));
            var g = new RoadGraph(); g.SetTile(Key, ways, p => p.N < 495.5 ? 95f : 100f, new List<RoadSurfaceLine> { WidthLine(16f, 838, 200, 500, 900, 500) });
            float At(double e) => HalfAt(g, e, 500);
            Assert.AreEqual(8f, At(230), 0.01f, "far before"); Assert.AreEqual(8f, At(800), 0.01f, "far past"); Assert.Less(At(415), 6.5f, "beside the lower road"); Assert.Less(At(445), At(415) + 0.3f, "between the two it stays narrow");
            for (double e = 207.5; e < 890; e += 5) Assert.LessOrEqual(math.abs(At(e + 5) - At(e)), 0.38f, $"a step at E {e}");
        }

        // ---- Resolution: NVDB > OSM tag > norm ---------------------------------------------------------------------------------

        [Test]
        public void Norm_ByClassLanesAndOneway()
        {
            Assert.AreEqual(9.0f, RoadWidths.Norm("trunk", 0, false), 1e-6, "H1: 2 × 3.5 + 2 × 1");
            Assert.AreEqual(8.5f, RoadWidths.Norm("primary", 0, false), 1e-6);
            Assert.AreEqual(7.5f, RoadWidths.Norm("secondary", 0, false), 1e-6, "Hø1 7.5 m");
            Assert.AreEqual(6.5f, RoadWidths.Norm("tertiary", 0, false), 1e-6, "L1 6.5 m");
            Assert.AreEqual(4.5f, RoadWidths.Norm("residential", 0, false), 1e-6, "a residential street: one lane");
            Assert.AreEqual(6.0f, RoadWidths.Norm("residential", 2, false), 1e-6, "lanes=2: 2 × 2.75 + 2 × 0.25");
            Assert.AreEqual(4.0f, RoadWidths.Norm("primary_link", 0, true), 1e-6, "a ramp: one 3.5 m lane (N100 §D.1.3.1)");
            Assert.AreEqual(5.25f, RoadWidths.Norm("primary", 0, true), 1e-6, "one carriageway of a one-way primary: one lane");
            Assert.AreEqual(9.0f, RoadWidths.Norm("motorway", 0, true), 1e-6, "a motorway carriageway: two lanes");
            Assert.AreEqual(RoadWidths.RingWidth, RoadWidths.Norm("residential", 0, true, ring: true), 1e-6, "a ring: one circulating lane, about 6 m");
        }

        [TestCase("6", 6f)]
        [TestCase("6.5", 6.5f)]
        [TestCase("6,5", 6.5f)]
        [TestCase("7 m", 7f)]
        [TestCase("20'", 6.096f)]
        public void OsmWidthTag_IsParsed(string tag, float expected)
        {
            var tags = new Dictionary<string, string> { ["highway"] = "residential", ["width"] = tag };
            Assert.AreEqual(expected, RoadWidths.Tagged(tags).Value, 1e-3);
            Assert.AreEqual(expected, RoadWidths.OfTags(tags, out var src), 1e-3);
            Assert.AreEqual(WidthSource.OsmTag, src);
        }

        [Test]
        public void OsmTag_BeatsTheNorm_EstWidthToo_NonsenseIgnored()
        {
            var tags = new Dictionary<string, string> { ["highway"] = "tertiary" };
            Assert.AreEqual(6.5f, RoadWidths.OfTags(tags, out var src), 1e-6); Assert.AreEqual(WidthSource.Norm, src);
            tags["est_width"] = "5";
            Assert.AreEqual(5f, RoadWidths.OfTags(tags, out src), 1e-6); Assert.AreEqual(WidthSource.OsmTag, src);
            tags["width"] = "1";   // not a road's width: the next one counts
            Assert.AreEqual(5f, RoadWidths.OfTags(tags, out _), 1e-6);
            Assert.AreEqual(2.5f, ProfileGrader.LaneSpecFor(tags).Value.Half, 1e-6, "the lane spec is half the tagged width");
        }

        [Test]
        public void Nvdb_BeatsTheOsmTag_838BeforeThe583_CrossingRoadsIgnored()
        {
            var tags = new Dictionary<string, string> { ["highway"] = "tertiary", ["width"] = "5" };
            float own = RoadWidths.OfTags(tags, out var ownSrc);
            var pts = new List<double2>(); for (int i = 0; i <= 40; i++) pts.Add(new double2(1000, i * 5));
            var lines = new List<RoadSurfaceLine>
            {
                WidthLine(6.2f, 583, 1001, -50, 1001, 400),     // historic, along the road
                WidthLine(7.1f, 838, 1002, 100, 1002, 400),     // computed, along the road from N 100
                WidthLine(12f, 838, 900, 50, 1100, 50),         // a crossing road's width: across, ignored
            };
            var src = new WidthSource[pts.Count];
            var w = RoadWidths.PerSample(pts, new RoadWidthIndex(lines), own, ownSrc, false, src);
            Assert.AreEqual(6.25f, w[2], 1e-6, "583 where it is the only one (6.2 drawn to 0.25 m)");
            Assert.AreEqual(6.25f, w[10], 1e-6, "the crossing road's 12 m is not this road's");
            Assert.AreEqual(7f, w[30], 1e-6, "838 before 583 (7.1 → 7.0)");
            Assert.AreEqual(WidthSource.Nvdb, src[30]);
            var none = RoadWidths.PerSample(pts, null, own, ownSrc, false, src);
            Assert.AreEqual(5f, none[30], 1e-6, "no NVDB: the OSM tag");
            Assert.AreEqual(WidthSource.OsmTag, src[30]);
        }

        /// <summary>Henrik Ibsens gate, Oslo: a bus lane between the street's halves, tagged as a service way closed to cars, took the street's 18 m and lay a metre high over both.</summary>
        [Test]
        public void ABusLaneOrServiceWayDoesNotTakeTheStreetsWidth()
        {
            Dictionary<string, string> T(params string[] kv) { var d = new Dictionary<string, string>(); for (int i = 0; i < kv.Length; i += 2) d[kv[i]] = kv[i + 1]; return d; }
            Assert.IsTrue(RoadGraph.BusLane(T("highway", "busway"))); Assert.IsTrue(RoadGraph.BusLane(T("highway", "service", "bus", "yes", "vehicle", "no", "lanes", "2")));
            Assert.IsFalse(RoadGraph.BusLane(T("highway", "service", "bus", "yes")), "open to cars"); Assert.IsFalse(RoadGraph.BusLane(T("highway", "service", "motor_vehicle", "no")), "no buses");
            Assert.IsFalse(RoadGraph.BusLane(T("highway", "secondary", "bus", "yes", "motor_vehicle", "no")), "a bus street is the street");
            var tags = T("highway", "service"); float own = RoadWidths.OfTags(tags, out var src0);
            var pts = new List<double2>(); for (int i = 0; i <= 20; i++) pts.Add(new double2(1000, i * 5));
            var beside = new RoadWidths.StreetPoints(); var streetPts = new List<double2>(); for (int i = 0; i <= 20; i++) streetPts.Add(new double2(1009, i * 5)); beside.Add(streetPts);
            float[] W(float line, Dictionary<string, string> t) => RoadWidths.PerSample(pts, new RoadWidthIndex(new List<RoadSurfaceLine> { WidthLine(line, 838, 1002, -50, 1002, 200) }), own, src0, false, new WidthSource[pts.Count], most: RoadWidths.MostOf(t, own), street: beside.Beside);
            Assert.AreEqual(own, W(18.3f, tags)[10], 0.13f, "the street's width is not the service way's"); Assert.AreEqual(6f, W(6f, tags)[10], 1e-3f, "its own registered width is");
            Assert.AreEqual(18.25f, W(18.3f, T("highway", "tertiary"))[10], 1e-3f, "a street takes it");
            beside = new RoadWidths.StreetPoints(); Assert.AreEqual(18.25f, W(18.3f, tags)[10], 1e-3f, "no street beside: a wide yard road or terminal keeps its registered width");
        }

        [Test]
        public void Nvdb_OneCarriagewayWidth_IsHalvedForOsmsTwoOnewayHalves()
        {
            var line = WidthLine(20f, 838, 1000, 0, 1000, 500);
            Assert.AreEqual(10f, RoadWidths.FromNvdb(line, oneway: true, distance: 6), 1e-6, "a one-way half 6 m off the centre line");
            Assert.AreEqual(20f, RoadWidths.FromNvdb(line, oneway: true, distance: 0.5), 1e-6, "a one-way street on the line: the whole width");
            Assert.AreEqual(10f, RoadWidths.FromNvdb(line, oneway: true, distance: 0.5, own: 5.25f), 1e-6, "on the line but twice its own width: one of two halves");
            Assert.AreEqual(20f, RoadWidths.FromNvdb(line, oneway: true, distance: 0.5, own: 14f), 1e-6, "about its own width: a wide one-way street");
            Assert.AreEqual(20f, RoadWidths.FromNvdb(line, oneway: false, distance: 6), 1e-6);
            line.BothWays = false;   // separate carriageways in NVDB: each has its own line
            Assert.AreEqual(20f, RoadWidths.FromNvdb(line, oneway: true, distance: 6), 1e-6);
        }

        [Test]
        public void Nvdb_VegbreddeObjects_AreParsed_FootwaysSkipped()
        {
            Dictionary<string, object> Obj(string props, string group, string split) => Json.ParseObject(
                "{\"id\":1,\"egenskaper\":[" + props + "],\"geometri\":{\"wkt\":\"LINESTRING Z (100 200 1, 100 300 1)\"},"
                + "\"lokasjon\":{\"vegsystemreferanser\":[{\"strekning\":{\"trafikantgruppe\":\"" + group + "\",\"adskilte_løp\":\"" + split + "\"}}]}}");
            var a = NvdbSource.ParseRoadWidth(Obj("{\"id\":9537,\"verdi\":7.37},{\"id\":9800,\"verdi\":6.5}", "K", "Nei"), 838);
            Assert.AreEqual(7.37f, a.Width, 1e-4, "838 Dekkebredde");
            Assert.IsTrue(a.BothWays); Assert.AreEqual(838, a.WidthType); Assert.AreEqual(2, a.Points.Count);
            var b = NvdbSource.ParseRoadWidth(Obj("{\"id\":5556,\"verdi\":6.6}", "K", "Med"), 583);
            Assert.AreEqual(7.1f, b.Width, 1e-4, "583 without Dekkebredde: Kjørebanebredde + 0.5 m");
            Assert.IsFalse(b.BothWays, "a separate carriageway (adskilte løp Med)");
            Assert.IsNull(NvdbSource.ParseRoadWidth(Obj("{\"id\":9537,\"verdi\":3.0}", "G", "Nei"), 838), "a footway / cycle way's width is not a road's");
            Assert.IsNull(NvdbSource.ParseRoadWidth(Obj("{\"id\":1216,\"verdi\":\"Asfalt\"}", "K", "Nei"), 838), "no width");
        }

        [Test]
        public void Graph_NvdbThenTagThenNorm_AndARunPerWidth()
        {
            // Three tertiary roads: one with an NVDB width over its north half only, one with a width tag, one with neither.
            var nvdb = Way(1, "tertiary", 500, 0, 500, 400);
            var tagged = Way(2, "tertiary", 900, 0, 900, 400); tagged.Tags["width"] = "5.5";
            var plain = Way(3, "tertiary", 1300, 0, 1300, 400);
            var surfaces = new List<RoadSurfaceLine> { WidthLine(7.4f, 838, 501, 200, 501, 600), new RoadSurfaceLine { Kind = Rally.Core.Surface.Asphalt, Points = { new Utm33(1300, -50), new Utm33(1300, 700) } } };
            var g = new RoadGraph();
            var lines = g.SetTile(Key, Data(nvdb, tagged, plain), Flat, surfaces);
            Assert.AreEqual(3.75f, HalfAt(g, 500, 350), 1e-6, "NVDB 7.4 m → 7.5 m drawn");
            Assert.AreEqual(3.25f, HalfAt(g, 500, 50), 1e-6, "past the NVDB object: the norm (6.5 m)");
            Assert.AreEqual(2.75f, HalfAt(g, 900, 200), 1e-6, "the width tag");
            Assert.AreEqual(3.25f, HalfAt(g, 1300, 200), 1e-6, "the norm");
            var runs = lines.FindAll(l => l.Id == 1);
            Assert.AreEqual(2, runs.Count, "way 1 is cut where its width changes");
            var a = runs[0].Samples; var b = runs[1].Samples;
            Assert.AreEqual(a[a.Count - 1].P.y, b[0].P.y, 1e-9, "the two runs share their boundary sample (mitred, RibbonMesh)");
            Assert.AreEqual(a[a.Count - 1].S, b[0].S, 1e-6, "S runs on");
            var st = g.SurfaceStatsFor(Key);
            Assert.Greater(st.WidthNvdbM, 150); Assert.Greater(st.WidthTagM, 350); Assert.Greater(st.WidthNormM, 500);
            Assert.AreEqual(1, st.WidthLines); Assert.AreEqual(1, st.NvdbLines, "the Vegdekke line alone counts as a surface line");
        }

        [Test]
        public void Graph_ShortWidthFlicker_IsAbsorbed()
        {
            // A 10 m NVDB object of another width in the middle of a long one: no 10 m notch in the ribbon.
            var w = Way(1, "secondary", 500, 0, 500, 600);
            var surfaces = new List<RoadSurfaceLine> { WidthLine(7f, 838, 500.5, -10, 500.5, 300), WidthLine(5f, 838, 500.5, 300, 500.5, 310), WidthLine(7f, 838, 500.5, 310, 500.5, 610) };
            var g = new RoadGraph();
            var lines = g.SetTile(Key, Data(w), Flat, surfaces);
            Assert.AreEqual(1, lines.Count, "one width, one run");
            Assert.AreEqual(3.5f, lines[0].Lanes.Half, 1e-6);
        }

        // ---- The carve, the ribbon and its markings follow the width -----------------------------------------------------------

        [Test]
        public void Carve_FollowsTheDrawnWidth()
        {
            var g = new RoadGraph();
            g.SetTile(Key, Data(Way(1, "residential", 1000, 0, 1000, 500)), Flat, new List<RoadSurfaceLine> { WidthLine(8f, 838, 1000, -20, 1000, 520) });
            var segs = new List<CarveSegment>();
            g.CollectCarveSegments(new Bounds25833(0, 0, 2048, 2048), new Utm33(0, 0), segs);
            Assert.Greater(segs.Count, 50);
            foreach (var s in segs)
            {
                Assert.AreEqual(RoadConstants.FlatHalf(4f) + RoadConstants.CarveApron, s.HalfWidth, 1e-5, "flat band: 4 m half width, its shoulder, the apron");
                Assert.AreEqual(RoadProfile.ShoulderFor(4f, RoadConstants.CutOf(4f)), s.Shoulder, 1e-5);
            }
            Assert.AreEqual(1.25f, RoadConstants.ShoulderOf(4f), 1e-6, "the shoulder scales with the width");
            Assert.AreEqual(4f + 1.25f + 1.3125f, RoadConstants.CutOf(4f), 1e-5, "the cut-through: flat band and a terrace growing with the width");
        }

        [TestCase(1.75f)]
        [TestCase(3.25f)]
        [TestCase(4.5f)]
        public void Ribbon_CarriagewayShoulderAndMarkings_FollowTheWidth(float half)
        {
            var line = StraightLine(1, half, 300, 700, 500);
            var mesh = RibbonMesh.Build(new List<RoadPolyline> { line }, Key.Origin);
            try
            {
                var v = mesh.vertices; var uv = RoadVertex.UVs(mesh, 0); var uv1 = RoadVertex.UVs(mesh, 1);
                float sh = RoadConstants.ShoulderOf(half);
                for (int i = 0; i < v.Length; i++)
                {
                    if (uv1[i].y < 0) continue;   // the faces that close the run's ends (RibbonMesh.Ends): no lines on them
                    float across = v[i].z + (float)Key.Origin.N - 500;
                    int code = CodeOf(uv1[i].x);
                    Assert.AreEqual(half, uv1[i].x - 16 * code, 1e-4, "UV1.x carries the run's half width (Rally/Road's markings and shoulder)");
                    if (math.abs(uv[i].x) < 1e-4) Assert.AreEqual(half, math.abs(across), 1e-3, "u = 0: the carriageway edge at the half width");
                    if (math.abs(uv[i].x - 1) < 1e-4) Assert.AreEqual(half, math.abs(across), 1e-3);
                    if (uv[i].x > 1.0001f && uv[i].x < 1.9999f) Assert.AreEqual(half + sh, math.abs(across), 1e-3, "the shoulder row: its scaled shoulder out");
                    bool wide = (code & 4) != 0;
                    Assert.AreEqual(RoadMarkings.Wide(RoadMarkings.DefaultKmh("secondary"), half), wide, "0.15 m lines only from 7.5 m paved");
                }
            }
            finally { Object.DestroyImmediate(mesh); }
            Assert.AreEqual(RoadConstants.IsTwoLane(half), half >= 3f, "centre and edge lines from 6 m paved (N302 §5.3)");
        }

        [Test]
        public void EdgeLineInset_ByThePavedWidth()
        {
            Assert.AreEqual(0.3f, RoadConstants.EdgeInset(3f), 1e-6, "6 m paved: 0.3 m (N302 Table 5.3, 0.25–0.5)");
            Assert.AreEqual(0.5f, RoadConstants.EdgeInset(3.5f), 1e-6, "7 m: 0.5");
            Assert.AreEqual(0.75f, RoadConstants.EdgeInset(4f), 1e-6, "8 m: 0.75");
            Assert.AreEqual(0.75f, RoadConstants.EdgeInset(6f), 1e-6, "at most 0.75 m: inside the 1 m inner ring of a junction polygon");
        }

        /// <summary>One way of two widths end to end (NVDB steps from 7 m to 6 m at a joint): one surface across the joint, no hole.</summary>
        [Test]
        public void Ribbon_WidthStepAtAJoint_IsJoinedWithoutAHole()
        {
            var a = StraightLine(1, 3.5f, 300, 500, 500); var b = StraightLine(1, 3f, 500, 700, 500);
            b.Samples = b.Samples.ConvertAll(q => { q.S += 200; return q; });
            a.WayLength = b.WayLength = 400;
            var mesh = RibbonMesh.Build(new List<RoadPolyline> { a, b }, Key.Origin);
            try
            {
                foreach (var off in new[] { -2.9, 0.0, 2.9 })
                    for (double x = 497; x <= 503; x += 0.5)
                        Assert.GreaterOrEqual(At(mesh, Key.Origin, new double2(x, 500 + off)).Count, 1, $"a surface at {x} {off}");
                Assert.GreaterOrEqual(At(mesh, Key.Origin, new double2(490, 500 + 3.2)).Count, 1, "the wider run's carriageway before the step");
                Assert.AreEqual(3f, At(mesh, Key.Origin, new double2(520, 500))[0].Half, 1e-4, "the narrower one after it");
                // Tapered to the mean (3.25 m) at the joint over RibbonMesh.WidthTaper: no notch at the step.
                Assert.GreaterOrEqual(At(mesh, Key.Origin, new double2(500.5, 500 + 3.2)).Count, 1, "just past the joint the carriageway is still 3.2 m wide");
                Assert.AreEqual(0, CountCarriageway(mesh, new double2(499.5, 500 + 3.45)), "just before it no longer 3.5 m");
            }
            finally { Object.DestroyImmediate(mesh); }
        }

        /// <summary>A side road onto a main road whose two sides of the node differ in width (two ways ending there, 7.5 m and 6.5 m): still
        /// a Priority junction with the two as its through pair, and the side road's mouth cut on the wider side's edge.</summary>
        [Test]
        public void Junction_TwoSidesOfDifferentWidths_StayAPriorityJunction()
        {
            var west = Way(1, "secondary", 300, 500, 400, 500, 500, 500); west.Tags["width"] = "7.5";
            var east = Way(2, "secondary", 500, 500, 600, 500, 700, 500); east.Tags["width"] = "6.5";
            var side = Way(9, "residential", 500, 600, 500, 550, 500, 500);
            var lines = new RoadGraph().SetTile(Key, Data(west, east, side), Flat);
            List<RoadJunction> table = null;
            var old = RibbonMesh.JunctionsBuilt;
            RibbonMesh.JunctionsBuilt = (own, js, ls) => table = js;
            Mesh mesh = null;
            try
            {
                mesh = RibbonMesh.Build(lines, Key.Origin);
                Assert.IsNotNull(table);
                var j = table.Find(x => math.distance(x.P, new double2(500, 500)) < 0.1);
                Assert.IsNotNull(j, "the node is a junction");
                Assert.AreNotEqual(JunctionKind.Fallback, j.Kind, j.Reason);
                Assert.AreEqual(2, j.Arms.FindAll(x => x.Through).Count, "the two main-road ways are the through pair");
                // The side road's surface reaches the main road and the main road is whole across the node.
                Assert.GreaterOrEqual(At(mesh, Key.Origin, new double2(500, 504)).Count, 1, "the mouth meets the main road");
                Assert.GreaterOrEqual(At(mesh, Key.Origin, new double2(495, 496.5)).Count, 1, "the main road's far lane, west");
                Assert.GreaterOrEqual(At(mesh, Key.Origin, new double2(505, 497)).Count, 1, "the main road's far lane, east");
            }
            finally { RibbonMesh.JunctionsBuilt = old; if (mesh != null) Object.DestroyImmediate(mesh); }
        }

        static int CountCarriageway(Mesh m, double2 p) => At(m, Key.Origin, p).FindAll(s => !s.Junction && s.U >= 0 && s.U <= 1).Count;

        /// <summary>Two ways side by side (three service ways off a loop, a street's two halves): a gap under RibbonMesh.GapPave between their
        /// carriageways is paved, a wider one (a median) stays ground.</summary>
        [TestCase(1.5, true)]
        [TestCase(4.0, false)]
        public void SideBySide_NarrowGapIsPaved_WideOneStaysGround(double gap, bool paved)
        {
            float h = 1.75f;
            var a = StraightLine(1, h, 300, 700, 500); var b = StraightLine(2, h, 300, 700, 500 + 2 * h + gap);
            var mesh = RibbonMesh.Build(new List<RoadPolyline> { a, b }, Key.Origin);
            try
            {
                for (double x = 400; x <= 600; x += 10)
                {
                    var mid = At(mesh, Key.Origin, new double2(x, 500 + h + gap / 2));
                    if (paved)
                    {
                        Assert.AreEqual(1, mid.FindAll(s => s.Junction).Count, $"one paved strip in the gap at {x}");
                        var top = mid[0]; foreach (var s in mid) if (s.Layer > top.Layer) top = s;
                        Assert.IsTrue(top.Junction, $"the paved strip is drawn over the shoulders under it at {x}");
                    }
                    else Assert.AreEqual(0, mid.Count, $"a median is ground at {x}");
                }
            }
            finally { Object.DestroyImmediate(mesh); }
        }

        static RoadPolyline StraightLine(long id, float half, double e0, double e1, double n)
        {
            var samples = new List<RoadSample>();
            for (double e = e0; e <= e1 + 1e-6; e += 5) samples.Add(new RoadSample { P = new double2(e, n), RoadY = 100, S = (float)(e - e0) });
            return new RoadPolyline { Id = id, Kind = "secondary", Lanes = new LaneSpec(half, RoadConstants.CutOf(half)), Paved = true, Samples = samples, Length = (float)(e1 - e0), WayLength = (float)(e1 - e0) };
        }
    }
}
