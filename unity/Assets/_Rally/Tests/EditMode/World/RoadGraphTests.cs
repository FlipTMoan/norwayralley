using System.Collections.Generic;
using NUnit.Framework;
using Rally.Core;
using Rally.Geo;
using Rally.Roads;
using Rally.World;
using Unity.Mathematics;

namespace Rally.Tests.World
{
    public class RoadGraphTests
    {
        static RoadWay Way(long id, string highway, double e, double n0, double n1, string surface = null)
        {
            var w = new RoadWay { Id = id };
            w.Tags["highway"] = highway;
            if (surface != null) w.Tags["surface"] = surface;
            for (double n = n0; n <= n1; n += 50) w.Nodes.Add(new Utm33(e, n));
            return w;
        }

        static RoadGraph Graph(params RoadWay[] ways)
        {
            var g = new RoadGraph();
            var data = new RoadGraphData(); data.Ways.AddRange(ways);
            g.SetTile(new TileKey(TileKind.Coarse, 0, 0), data, _ => 100f);
            return g;
        }

        /// <summary>Phones keep a few networks round the car, not those of every live tile (2026-12-27): a drive there and back gives the same roads, and what is asked
        /// about a way is answered with its network gone.</summary>
        [Test]
        public void NetworksLetGoOnceATileIsBuilt_LeaveTheSameRoads()
        {
            int tiles = RoadNetwork.RegionTiles; RoadNetwork.RegionTiles = 1;
            try
            {
                double t = TileScheduler.CoarseSize;
                var main = new RoadWay { Id = 1 }; main.Tags["highway"] = "residential"; main.Tags["oneway"] = "yes"; main.Tags["name"] = "Storgata";
                for (double e = 100; e < 5 * t; e += 90) main.Nodes.Add(new Utm33(e, t / 2 + 60 * math.sin(e / 400)));
                var data = new RoadGraphData(); data.Ways.Add(main);
                for (int k = 0; k < 5; k++) data.Ways.Add(Way(10 + k, k == 2 ? "pedestrian" : "tertiary", main.Nodes[10 + 22 * k].E, 50, t - 50));
                RoadGraph held = new RoadGraph { KeepIdle = 0 }, few = new RoadGraph { KeepIdle = 2, HoldBuilt = false };
                var live = new Queue<int>(); int most = 0, compared = 0;
                foreach (int i in new[] { 0, 1, 2, 3, 4, 2, 1, 0 })
                {
                    var key = new TileKey(TileKind.Coarse, i, 0); few.Focus = key.Origin + new double2(t / 2, t / 2);
                    var a = held.SetTile(key, data, p => 100f + (float)(p.E / 100)); var b = few.SetTile(key, data, p => 100f + (float)(p.E / 100));
                    Assert.AreEqual(a.Count, b.Count);
                    for (int l = 0; l < a.Count; l++)
                    {
                        Assert.AreEqual((a[l].Id, a[l].Samples.Count, a[l].Lanes.Half), (b[l].Id, b[l].Samples.Count, b[l].Lanes.Half));
                        for (int s = 0; s < a[l].Samples.Count; s++, compared++) { Assert.IsTrue(math.all(a[l].Samples[s].P == b[l].Samples[s].P)); Assert.AreEqual(a[l].Samples[s].RoadY, b[l].Samples[s].RoadY); }
                    }
                    live.Enqueue(i); if (live.Count > 2) { var gone = new TileKey(TileKind.Coarse, live.Dequeue(), 0); held.RemoveTile(gone); few.RemoveTile(gone); }
                    int n = 0; for (int r = -1; r < 7; r++) for (int j = -1; j < 2; j++) if (few.HasNetwork(new RegionKey(r, j))) n++;
                    most = math.max(most, n);
                    Assert.AreEqual(held.LinkNodes.Count, few.LinkNodes.Count);
                    var drawn = new HashSet<long>(); foreach (long node in few.LinkNodes) foreach (var link in few.LinksFrom(node)) drawn.Add(link.Id);   // the ways of the live tiles
                    foreach (var way in data.Ways)
                        if (drawn.Contains(way.Id)) Assert.AreEqual((held.KindOf(way.Id), held.WayOneway(way.Id), held.CarWay(way.Id), held.Kerbed(way.Id), held.TagOf(way.Id, "name")),
                            (few.KindOf(way.Id), few.WayOneway(way.Id), few.CarWay(way.Id), few.Kerbed(way.Id), few.TagOf(way.Id, "name")), $"way {way.Id} with tile {i} the last built");
                }
                Assert.Greater(compared, 1000); Assert.LessOrEqual(most, 2);
            }
            finally { RoadNetwork.RegionTiles = tiles; }
        }

        /// <summary>The corners of the paved ground in half the bytes (2026-12-27): under 0.1 mm off, and a corner shared by two pieces stays one point.</summary>
        [Test]
        public void NearPoints_KeepACornerSharedByTwoPiecesAsOnePoint()
        {
            var rnd = new Unity.Mathematics.Random(5);
            for (int k = 0; k < 2000; k++)
            {
                double2 p = new double2(261615.68, 6648697.77) + new double2(rnd.NextDouble(-300, 300), rnd.NextDouble(-300, 300)), a = p + new double2(rnd.NextDouble(-400, 400), 137.123456), b = p - new double2(77.77, rnd.NextDouble(-400, 400));
                double2 pa = NearPoints.Of(a, p)[0], pb = NearPoints.Of(b, p)[0];
                Assert.IsTrue(math.all(pa == pb), "the same point from both pieces"); Assert.Less(math.distance(p, pa), 1e-4);
            }
            var many = new Corners(3, 70000); many[1] = 69999; Assert.AreEqual(69999, many[1]); Assert.AreEqual(2, Corners.Of(0, 1, 2)[2]); Assert.AreEqual(0, default(Corners).Length + default(NearPoints).Length);
        }

        [Test]
        // Since 2026-12-11 (tasks/road_types_20261211.md) the highest triangle holding the point wins (the drawn top: a car park over a junction
        // piece's shoulder ring), not the first; the index must still agree with a scan of all of them.
        public void JunctionSurfaceAt_AnswersTheHighestTriangleHoldingThePoint_AsAScanOfAllOfThemDoes()
        {
            var rnd = new Unity.Mathematics.Random(11);
            JunctionPatch Patch(int tris, double size)
            {
                var p = new JunctionPatch { At = new double2(1000, 1000), Paved = true, TriP = new NearPoints(new double2(1000, 1000), tris * 3), TriY = new float[tris * 3], Tri = new Corners(tris * 3, tris * 3) };
                for (int k = 0; k < tris * 3; k++) { p.TriP[k] = new double2(1000, 1000) + (double2)rnd.NextFloat2(0, (float)size); p.TriY[k] = rnd.NextFloat(10, 20); p.Tri[k] = k; }
                return p;
            }
            var a = new TileKey(TileKind.Coarse, 0, 0); var b = new TileKey(TileKind.Coarse, 1, 0);
            var g = new RoadGraph();
            var setA = new List<JunctionPatch> { Patch(40, 120), Patch(5, 30) };
            var setB = new List<JunctionPatch> { Patch(30, 60) };
            g.SetJunctionSurfaces(a, setA);
            g.SetJunctionSurfaces(b, setB);
            void Check(List<JunctionPatch> order)
            {
                for (double x = 995; x < 1125; x += 1.7)
                    for (double z = 995; z < 1125; z += 2.3)
                    {
                        bool want = false; float wy = 0;
                        foreach (var jp in order)
                        {
                            for (int t = 0; t + 2 < jp.TriP.Length; t += 3)
                            {
                                double2 o = jp.TriP[t], v0 = jp.TriP[t + 1] - o, v1 = jp.TriP[t + 2] - o, v2 = new double2(x, z) - o;
                                double den = v0.x * v1.y - v1.x * v0.y;
                                if (math.abs(den) < 1e-12) continue;
                                double w1 = (v2.x * v1.y - v1.x * v2.y) / den, w2 = (v0.x * v2.y - v2.x * v0.y) / den, w0 = 1 - w1 - w2;
                                if (w0 < -1e-9 || w1 < -1e-9 || w2 < -1e-9) continue;
                                float yt = (float)(w0 * jp.TriY[t] + w1 * jp.TriY[t + 1] + w2 * jp.TriY[t + 2]);
                                if (!want || yt > wy) wy = yt;
                                want = true;
                            }
                        }
                        bool got = g.JunctionSurfaceAt(new Utm33(x, z), out float y, out _);
                        Assert.AreEqual(want, got, $"({x}, {z})");
                        if (want) Assert.AreEqual(wy, y, $"({x}, {z}): the highest triangle holding it");
                    }
            }
            Check(new List<JunctionPatch> { setA[0], setA[1], setB[0] });
            var setA2 = new List<JunctionPatch> { Patch(20, 100) };
            g.SetJunctionSurfaces(a, setA2);   // replaces the tile's patches, after the other tile's
            Check(new List<JunctionPatch> { setB[0], setA2[0] });
            g.SetJunctionSurfaces(b, null);
            Check(new List<JunctionPatch> { setA2[0] });
        }

        [Test]
        public void VersionChangesWhenSegmentsComeAndGo_PointsNearIsOneAnswerPerCell()
        {
            var g = new RoadGraph();
            var key = new TileKey(TileKind.Coarse, 125, 3311);
            var w = new RoadWay { Id = 7 };
            w.Tags["highway"] = "tertiary";
            for (double e = 256000; e <= 256500; e += 50) w.Nodes.Add(new Utm33(e, 6781000));
            var data = new RoadGraphData(); data.Ways.Add(w);
            int v0 = g.Version;
            g.SetTile(key, data, _ => 100f);
            Assert.AreNotEqual(v0, g.Version, "segments added");
            int v1 = g.Version;
            var a = new List<Utm33>(); var b = new List<Utm33>();
            double cell = g.CellSize;
            g.PointsNear(new Utm33(256200 - 256200 % cell + 1, 6781000 - 6781000 % cell + 1), 550, a);
            g.PointsNear(new Utm33(256200 - 256200 % cell + cell - 1, 6781000 - 6781000 % cell + cell - 1), 550, b);
            Assert.Greater(a.Count, 0);
            CollectionAssert.AreEqual(a, b, "the same answer anywhere in one cell");
            for (double x = 255500; x < 257000; x += 37)
                for (double z = 6780600; z < 6781400; z += 29)
                    foreach (var limit in new[] { 5.0, 24.0, 260.0 })
                        Assert.AreEqual(g.Nearest(new Utm33(x, z), limit, out _), g.AnyNear(new Utm33(x, z), limit), $"({x}, {z}) within {limit} m");
            g.RemoveTile(key);
            Assert.AreNotEqual(v1, g.Version, "segments removed");
        }

        [Test]
        public void NearestGivesDistanceSideWidthSurfaceAndHeight()
        {
            var g = Graph(Way(1, "tertiary", 1000, 0, 500));
            Assert.IsTrue(g.Nearest(new Utm33(1003, 250), 24, out var right));
            Assert.AreEqual(3, right.Distance, 1e-6);
            Assert.AreEqual(-1, right.Side, "east of a northbound road is the right-hand side (left normal is (−tz, tx))");
            Assert.AreEqual(3.25f, right.Half, 1e-6, "a tertiary road: the norm's 6.5 m (L1, 2 × 2.75 + 2 × 0.5)");
            Assert.AreEqual(Surface.Asphalt, right.Surface);
            Assert.AreEqual(100 + RoadBody.MoundMinor, right.RoadY, 1e-4, "graded on flat ground, on a tertiary road's mound (plan_20261212_embankment)");
            Assert.AreEqual(1, right.Tangent.y, 1e-9);
            Assert.AreEqual(250, right.Point.y, 1e-6);
            Assert.IsTrue(g.Nearest(new Utm33(997, 250), 24, out var left));
            Assert.AreEqual(1, left.Side);
            Assert.IsFalse(g.Nearest(new Utm33(1100, 250), 24, out _), "100 m away: nothing within the limit");
            Assert.IsTrue(g.Nearest(new Utm33(1100, 250), 120, out var farHit));
            Assert.AreEqual(100, farHit.Distance, 1e-6);
        }

        [Test]
        public void SurfaceAndLanesFromTags()
        {
            var g = Graph(Way(1, "track", 1000, 0, 500), Way(2, "primary", 2000, 0, 500, "gravel"), Way(3, "service", 1500, 0, 500, "asphalt")); // all inside the 2048 m coarse tile: ways outside the padded tile are skipped, as in roads.js
            Assert.IsTrue(g.Nearest(new Utm33(1000, 100), 10, out var track));
            Assert.AreEqual(Surface.Gravel, track.Surface, "untagged tracks are gravel");
            Assert.AreEqual(1.625f, track.Half, 1e-6, "a track: one lane, 3.25 m");
            Assert.IsTrue(g.Nearest(new Utm33(2000, 100), 10, out var primary));
            Assert.AreEqual(Surface.Gravel, primary.Surface, "surface tag wins over class");
            Assert.AreEqual(4.25f, primary.Half, 1e-6, "a primary road: 8.5 m (2 × 3.25 + 2 × 1)");
            Assert.IsTrue(g.Nearest(new Utm33(1500, 100), 10, out var service));
            Assert.AreEqual(Surface.Asphalt, service.Surface);
            Assert.AreEqual(1.75f, service.Half, 1e-6, "a service road: 3.5 m");
            var footway = new RoadWay { Id = 9 }; footway.Tags["highway"] = "footway";
            Assert.IsNull(ProfileGrader.LaneSpecFor(footway.Tags), "footways are not roads");
        }

        /// <summary>
        /// The carve appears with the ribbon (plan_20261122_road_regions): a road graded but not shown yet is not carved, so the
        /// car never stands on a bare carved patch with no road drawn on it.
        /// </summary>
        [Test]
        public void ARoadIsCarvedOnlyOnceItsTileIsShown()
        {
            var g = Graph(Way(1, "residential", 1000, 0, 500));
            var segs = new List<CarveSegment>();
            g.Shown = k => false;
            g.CollectCarveSegments(new Bounds25833(0, 0, 2048, 2048), new Utm33(0, 0), segs);
            Assert.AreEqual(0, segs.Count, "graded, not shown: nothing carved");
            g.Shown = k => k.Equals(new TileKey(TileKind.Coarse, 0, 0));
            g.CollectCarveSegments(new Bounds25833(0, 0, 2048, 2048), new Utm33(0, 0), segs);
            Assert.Greater(segs.Count, 50, "shown: carved");
        }

        [Test]
        public void CarveSegmentsAreTileLocalWithLift()
        {
            var g = Graph(Way(1, "residential", 1000, 0, 500));
            var segs = new List<CarveSegment>();
            g.CollectCarveSegments(new Bounds25833(0, 0, 2048, 2048), new Utm33(0, 0), segs);
            Assert.Greater(segs.Count, 50, "5 m samples over 500 m");
            Assert.AreEqual(100 + RoadConstants.RoadLift + RoadConstants.CarveLift, segs[0].Ha, 1e-5, "the carve meets the ribbon edge");
            Assert.AreEqual(RoadConstants.FlatHalf(2.25f) + RoadConstants.CarveApron, segs[0].HalfWidth, 1e-6, "flat band: carriageway (a 4.5 m residential street), shoulder and the carve apron");
            Assert.AreEqual(RoadConstants.Feather, segs[0].Shoulder, 1e-6, "single lane: the feather is the blend");
            Assert.AreEqual(1000, segs[0].A.x, 1e-3);
            segs.Clear();
            g.CollectCarveSegments(new Bounds25833(1500, 0, 2048, 2048), new Utm33(1500, 0), segs);
            Assert.AreEqual(0, segs.Count, "a road 500 m west of the box does not reach it");
        }

        [TestCase("primary", "asphalt", true)]
        [TestCase("secondary", "asphalt", true)]
        [TestCase("secondary", "compacted", false)]
        [TestCase("secondary", null, false)]
        [TestCase("unclassified", "asphalt", false)]
        public void AMainRoadTheMapCallsAsphaltStaysSo_WhereNvdbStillHasGravel(string highway, string surface, bool paved)
        {
            var data = new RoadGraphData(); data.Ways.Add(Way(1, highway, 1000, 0, 1000, surface));
            var nvdb = new List<RoadSurfaceLine> { new RoadSurfaceLine { Kind = Surface.Gravel, Points = { new Utm33(1003, -50), new Utm33(1003, 1050) } } };
            var lines = new RoadGraph().SetTile(new TileKey(TileKind.Coarse, 0, 0), data, _ => 100f, nvdb);
            foreach (var line in lines) Assert.AreEqual(paved, line.Paved);
        }

        [Test]
        public void NvdbGravelSplitsAnUntaggedWay_AndRibbonPhysicsAndLinksAgree()
        {
            var key = new TileKey(TileKind.Coarse, 0, 0);
            var way = Way(1, "unclassified", 1000, 0, 1000);   // no surface tag: asphalt by default
            var data = new RoadGraphData(); data.Ways.Add(way);
            var nvdb = new List<RoadSurfaceLine> { new RoadSurfaceLine { Kind = Surface.Gravel, Points = { new Utm33(1003, -50), new Utm33(1003, 700) } } };
            var g = new RoadGraph();
            var lines = g.SetTile(key, data, _ => 100f, nvdb);

            Assert.AreEqual(2, lines.Count, "one gravel run, one asphalt run");
            Assert.IsFalse(lines[0].Paved); Assert.IsTrue(lines[1].Paved);
            var join = lines[0].Samples[lines[0].Samples.Count - 1];
            Assert.AreEqual(join.P, lines[1].Samples[0].P, "the runs share the boundary sample");
            Assert.AreEqual(712, join.P.y, 5, "gravel up to 12 m past the end of the NVDB polyline");
            Assert.AreEqual(join.S, lines[1].Samples[0].S, "S runs on across the cut");
            Assert.AreEqual(1000, lines[0].Length + lines[1].Length, 1);
            foreach (var line in lines)
                for (int k = 0; k + 1 < line.Samples.Count; k++)
                {
                    var mid = (line.Samples[k].P + line.Samples[k + 1].P) / 2;
                    Assert.IsTrue(g.Nearest(new Utm33(mid.x, mid.y), 1, out var hit));
                    Assert.AreEqual(line.Surface, hit.Surface, $"segment at N {mid.y:0}");
                }
            var link = g.LinksFrom(RoadGraph.NodeKey(new Utm33(1000, 0)));
            Assert.AreEqual(1, link.Count);
            Assert.IsFalse(link[0].Paved, "the link takes its majority material (gravel)");

            var st = g.SurfaceStatsFor(key);
            Assert.AreEqual(712, st.GravelM, 6); Assert.AreEqual(288, st.AsphaltM, 6);
            Assert.AreEqual(st.GravelM, st.NvdbM, 6); Assert.AreEqual(st.AsphaltM, st.DefaultM, 6);
            Assert.AreEqual(0, st.OsmTagM); Assert.AreEqual(1, st.NvdbLines);

            var plain = g.SetTile(key, data, _ => 100f);
            Assert.AreEqual(1, plain.Count, "without NVDB the way is one asphalt run, as before");
            Assert.IsTrue(plain[0].Paved);
        }

        [Test]
        public void RemoveTileEmptiesTheIndex_AndPoseFollowsTheRoad()
        {
            var g = Graph(Way(1, "tertiary", 1000, 0, 500));
            var pose = g.PoseNear(new Utm33(1010, 200));
            Assert.IsTrue(pose.HasValue);
            Assert.AreEqual(0, pose.Value.Yaw, 1e-6, "northbound: yaw 0 like stage.js atan2(dx, dz)");
            Assert.AreEqual(1000, pose.Value.Position.E, 1e-6);
            g.RemoveTile(new TileKey(TileKind.Coarse, 0, 0));
            Assert.AreEqual(0, g.SegmentCount);
            Assert.IsFalse(g.Nearest(new Utm33(1000, 200), 50, out _));
        }

        /// <summary>
        /// 27 Dec 2026 (Tools/drivescan): where a road on the ground meets its bridge at a small angle, a wedge on the outside of the bend lies a hand's breadth past the end of both ways. Neither answered there: a slot
        /// across the outer part of the lane that was no road (LEARNER took it for a wall) and at Hardangerbrua 6.5 m deep.
        /// </summary>
        [Test]
        public void ABridgesJointHasNoSlotAcrossTheLane([Values(4.0, 8.0, 12.0)] double degrees)
        {
            double a = math.radians(degrees); Utm33 At(double along) => along <= 0 ? new Utm33(1024, 1024 + along) : new Utm33(1024 + along * math.sin(a), 1024 + along * math.cos(a));
            RoadWay Road(long id, double from, double to) { var w = new RoadWay { Id = id }; w.Tags["highway"] = "primary"; for (double d = from; d <= to + 1e-6; d += 10) w.Nodes.Add(At(d)); return w; }
            var data = new RoadGraphData(); data.Ways.Add(Road(1, -100, 0)); var deck = Road(2, 0, 100); deck.Tags["bridge"] = "yes"; data.Ways.Add(deck);
            var g = new RoadGraph(); g.SetTile(new TileKey(TileKind.Coarse, 0, 0), data, _ => 50f);
            for (double side = -3; side <= 3; side += 0.5) for (double n = -8; n <= 8; n += 0.05)
            {
                double2 t = n <= 0 ? new double2(0, 1) : new double2(math.sin(a), math.cos(a)); var m = At(n); var p = new Utm33(m.E + t.y * side, m.N - t.x * side);
                bool ground = g.Nearest(p, 16, RoadLayer.Ground, out var r) && r.Distance <= r.Flat, over = g.Nearest(p, 16, RoadLayer.Deck, out var d) && d.Distance <= d.Flat;
                Assert.IsTrue(ground || over, $"{side:0.0} m right of the middle, {n:0.00} m along: neither the road ({r.Distance:0.00} m) nor the deck ({d.Distance:0.00} m)");
            }
        }
    }
}
