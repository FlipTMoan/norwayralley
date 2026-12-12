using System.Collections.Generic;
using NUnit.Framework;
using Rally.Core;
using Rally.Geo;
using Rally.Roads;
using Rally.World;
using Unity.Collections;
using Unity.Mathematics;

namespace Rally.Tests.World
{
    /// <summary>
    /// Waterways and roads (owner 2026-12-11: "the river at 63.437226, 10.62665 seems to go straight over the road"; Vikhammerelva,
    /// w1550884548 tunnel=culvert layer=-1 under Malvikvegen): an underground waterway is no open water; an untagged one crossing a
    /// road on the ground is cut under the road (an implied culvert), drawn and waded alike; a river under a bridge still shows; a
    /// causeway keeps its lakes on both sides and none over the road.
    /// </summary>
    public class CulvertTests
    {
        const double RoadE = 4096 + 1000, MidN = 1000;   // a road along N through tile (2, 0), the water crossing it along E at MidN
        const float Ground = 20f;

        static RoadWay Way(long id, double n0, double n1, bool bridge = false)
        {
            var w = new RoadWay { Id = id };
            w.Tags["highway"] = "primary";
            if (bridge) { w.Tags["bridge"] = "yes"; w.Tags["layer"] = "1"; }
            for (double n = n0; n <= n1 + 1e-6; n += 10) w.Nodes.Add(new Utm33(RoadE, n));
            return TestWidths.Legacy(w);
        }

        static Waterway Stream(string kind = "stream", bool culvert = false, float width = 0)
            => new Waterway { Kind = kind, Width = width, Culvert = culvert, Points = new List<Utm33> { new Utm33(RoadE - 150, MidN), new Utm33(RoadE + 150, MidN) } };

        static TileKey Key => TileKey.At(TileKind.Coarse, new Utm33(RoadE, MidN));

        /// <summary>A coarse tile of <paramref name="ground"/>, its roads graded and carved as in BridgeTests; features after the roads unless <paramref name="featuresFirst"/>.</summary>
        static (TileWorld world, RoadGraph graph) MakeWorld(System.Func<double, double, float> ground, Features features, bool featuresFirst, params RoadWay[] ways)
        {
            FloatingOrigin.Set(new Utm33(0, 0));
            var world = new TileWorld(null, null);
            var graph = new RoadGraph();
            world.Roads = graph;
            var focus = new Utm33(RoadE, MidN);
            world.Scheduler.Update(focus, double2.zero, null);
            var key = Key;
            var dtm = new NativeArray<float>(TileScheduler.Samples * TileScheduler.Samples, Allocator.Temp);
            for (int row = 0; row < TileScheduler.Samples; row++)
                for (int col = 0; col < TileScheduler.Samples; col++)
                    dtm[row * TileScheduler.Samples + col] = ground(key.Origin.E + col * key.CellM, key.Origin.N + row * key.CellM);
            world.OnTileData(key, dtm, null, null, 63.4);
            dtm.Dispose();
            if (featuresFirst) world.OnTileFeatures(key, null, features);
            var data = new RoadGraphData(); data.Ways.AddRange(ways);
            graph.SetTile(key, data, p => ground(p.E, p.N));
            if (featuresFirst) world.RoadsDrawnWithin(key.Bounds);
            else world.OnTileFeatures(key, null, features);
            world.RecarveWithin(key.Bounds);
            return (world, graph);
        }

        static float Flat(double e, double n) => Ground;
        static float2 Xz(double e, double n) => FloatingOrigin.ToWorldXZ(new Utm33(e, n));
        static bool InRiver(TileWorld w, double e, double n) => Water.InLakeOrRiver(w.WaterBodiesAt(new Utm33(e, n)), new Utm33(e, n));

        [Test]
        public void UndergroundTags_TunnelAnyButNo_OrLocationUnderground_NotLayerAlone()
        {
            Assert.IsTrue(Waterway.IsUnderground("culvert", null));
            Assert.IsTrue(Waterway.IsUnderground("yes", null));
            Assert.IsTrue(Waterway.IsUnderground("flooded", null));
            Assert.IsTrue(Waterway.IsUnderground(null, "underground"));
            Assert.IsFalse(Waterway.IsUnderground(null, null));
            Assert.IsFalse(Waterway.IsUnderground("no", null));
            Assert.IsFalse(Waterway.IsUnderground("", "overground"));
        }

        [Test]
        public void ACulvertTaggedStream_IsNotDrawnNorWaded()
        {
            var f = new Features();
            f.Waterways.Add(Stream("river", culvert: true, width: 8));
            var bodies = Water.Build(f, Key, _ => Ground);
            Assert.AreEqual(0, bodies.Rivers.Count, "no ribbon for a culvert");
            var p = new Utm33(RoadE - 100, MidN);
            Assert.IsFalse(Water.InLakeOrRiver(bodies, p));
            Assert.AreEqual(0f, Water.WaterAt(bodies, p, Ground).Depth, "nothing to wade in");
            f.Waterways[0].Culvert = false;
            bodies = Water.Build(f, Key, _ => Ground);
            Assert.AreEqual(1, bodies.Rivers.Count, "the same river in the open");
            Assert.Greater(Water.WaterAt(bodies, p, Ground).Depth, 0f);
        }

        [Test]
        public void AnUntaggedStreamCrossingARoad_IsCutUnderTheRoad_DrawnAndWadedAlike([Values(false, true)] bool featuresFirst)
        {
            var f = new Features(); f.Waterways.Add(Stream());
            var (world, graph) = MakeWorld(Flat, f, featuresFirst, Way(1, 600, 1400));
            try
            {
                Assert.IsTrue(graph.Nearest(new Utm33(RoadE, MidN), 2, RoadLayer.Ground, out var road) && !road.Bridge, "a road on the ground over the stream");
                float half = Water.RiverWidth(f.Waterways[0]) / 2, band = RoadConstants.FlatHalf(road.Half);
                var bodies = world.WaterBodiesAt(new Utm33(RoadE, MidN));
                Assert.AreEqual(2, bodies.Rivers.Count, "one piece either side of the road");
                foreach (var r in bodies.Rivers)
                    foreach (var p in r.Points)
                        Assert.Greater(math.abs(p.x + bodies.Origin.E - RoadE), band + half, $"a ribbon station at {p} is on the road's band");
                for (double de = -band; de <= band; de += 0.25)
                    Assert.IsFalse(InRiver(world, RoadE + de, MidN), $"no river under the road or its shoulders, {de:0.00} m from its centre");
                Assert.AreEqual(0f, world.WaterAt(Xz(RoadE, MidN)).Depth, "dry on the road");
                Assert.AreEqual(0f, world.WaterAt(Xz(RoadE + band + 0.5, MidN)).Depth, "dry on the verge by the culvert");
                Assert.IsTrue(InRiver(world, RoadE - 30, MidN) && InRiver(world, RoadE + 30, MidN), "the stream on both sides");
                Assert.Greater(world.WaterAt(Xz(RoadE + 30, MidN)).Depth, 0f, "and wadeable there");
            }
            finally { world.Dispose(); }
        }

        [Test]
        public void ARiverUnderARoadBridge_StillShows()
        {
            var f = new Features(); f.Waterways.Add(Stream("river", width: 12));
            var (world, graph) = MakeWorld(Flat, f, false, Way(1, 600, 980), Way(2, 980, 1020, bridge: true), Way(3, 1020, 1400));
            try
            {
                Assert.IsTrue(graph.Nearest(new Utm33(RoadE, MidN), 2, RoadLayer.Deck, out var deck) && deck.Bridge, "a bridge over the river");
                var bodies = world.WaterBodiesAt(new Utm33(RoadE, MidN));
                Assert.AreEqual(1, bodies.Rivers.Count, "the river in one piece");
                for (double de = -20; de <= 20; de += 1) Assert.IsTrue(InRiver(world, RoadE + de, MidN), $"water under the deck, {de:0} m from the road");
            }
            finally { world.Dispose(); }
        }

        [Test]
        public void ACauseway_KeepsTheLakesOnBothSides_NoneOverTheRoad()
        {
            // Two lakes, the road between them on a 4 m fill 24 m wide (OSM ends the water at the fill's foot).
            static float Fill(double e, double n) => math.abs(e - RoadE) < 12 ? Ground + 4 : Ground;
            Area Lake(long id, double e0, double e1)
            {
                var a = new Area { Kind = "water", Water = "lake", Id = id };
                a.Rings.Add(new List<Utm33> { new Utm33(e0, MidN - 200), new Utm33(e1, MidN - 200), new Utm33(e1, MidN + 200), new Utm33(e0, MidN + 200) });
                return a;
            }
            var f = new Features();
            f.Areas.Add(Lake(1, RoadE - 300, RoadE - 12));
            f.Areas.Add(Lake(2, RoadE + 12, RoadE + 300));
            var (world, graph) = MakeWorld(Fill, f, false, Way(1, 600, 1400));
            try
            {
                Assert.IsTrue(graph.Nearest(new Utm33(RoadE, MidN), 2, RoadLayer.Ground, out var road) && !road.Bridge, "the causeway is a road, not a bridge");
                Assert.Greater(world.WaterAt(Xz(RoadE - 40, MidN)).Depth, 0.3f, "the lake west of the causeway");
                Assert.Greater(world.WaterAt(Xz(RoadE + 40, MidN)).Depth, 0.3f, "and east of it");
                Assert.AreEqual(0f, world.WaterAt(Xz(RoadE, MidN)).Depth, "dry on the road");
                var bodies = world.WaterBodiesAt(new Utm33(RoadE, MidN));
                float top = 0f; foreach (var l in bodies.Lakes) top = math.max(top, l.Level);
                Assert.Less(top, road.RoadY, "the water's surface is under the road");
                Assert.IsFalse(Water.InLakeOrRiver(bodies, new Utm33(RoadE, MidN)), "no lake drawn on the road");
            }
            finally { world.Dispose(); }
        }
    }
}
