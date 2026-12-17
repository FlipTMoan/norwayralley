using System;
using NUnit.Framework;
using Rally.Core;
using Rally.Gameplay;
using Rally.Geo;
using Rally.Roads;
using Rally.World;
using Unity.Collections;
using Unity.Mathematics;

namespace Rally.Tests.World
{
    /// <summary>
    /// The winter road of the road the car is on, at its own level (owner 2026-12-17, Knarrlagsundet bru, 63.66298, 9.09120: "the car only
    /// goes forward even if I press the brake button"). The maintenance class (WinterRoads.ClassFor: DkA salted bare for trunk roads, DkC
    /// snow or ice by the weather) was taken from the nearest road on the ground: a bridge deck or a tunnel has none within 15 m, so every
    /// deck and tube fell back to DkC and a bare trunk road turned to snow or ice there, where summer tyres hardly brake.
    /// </summary>
    public class WinterRoadLayerTests
    {
        const double RoadE = 1000, MidN = 1000;
        const int N = TileScheduler.Samples;

        static RoadWay Way(long id, double n0, double n1, string highway, string bridge = null, string tunnel = null)
        {
            var w = new RoadWay { Id = id };
            w.Tags["highway"] = highway; w.Tags["surface"] = "asphalt";
            if (bridge != null) { w.Tags["bridge"] = bridge; w.Tags["layer"] = "1"; }
            if (tunnel != null) { w.Tags["tunnel"] = tunnel; w.Tags["layer"] = "-1"; }
            for (double n = n0; n < n1 - 1e-6; n += 10) w.Nodes.Add(new Utm33(RoadE, n));
            w.Nodes.Add(new Utm33(RoadE, n1));
            return TestWidths.Legacy(w);
        }

        static (TileWorld world, RoadGraph graph) MakeWorld(Func<double, double, float> ground, params RoadWay[] ways)
        {
            FloatingOrigin.Set(new Utm33(0, 0));
            var world = new TileWorld(null, null);
            var graph = new RoadGraph();
            world.Roads = graph;
            var focus = new Utm33(RoadE, MidN);
            world.Scheduler.Update(focus, double2.zero, null);
            var key = TileKey.At(TileKind.Coarse, focus);
            var dtm = new NativeArray<float>(N * N, Allocator.Temp);
            for (int row = 0; row < N; row++)
                for (int col = 0; col < N; col++)
                    dtm[row * N + col] = ground(key.Origin.E + col * key.CellM, key.Origin.N + row * key.CellM);
            world.OnTileData(key, dtm, null, null, 63.66);
            dtm.Dispose();
            var data = new RoadGraphData(); data.Ways.AddRange(ways);
            var probe = new WaterProbe(null, p => world.BaseHeightAt(p), p => world.IsLoaded(FloatingOrigin.ToWorldXZ(p)), world.InMappedWater);
            graph.SetTile(key, data, p => ground(p.E, p.N), null, probe.Wet);
            world.RecarveWithin(key.Bounds);
            return (world, graph);
        }

        /// <summary>The class the game gives a car standing on its ground at N (world.HeightAt there, no reference height).</summary>
        static WinterClass ClassOnTheRoad(TileWorld world, RoadGraph graph, double n, float lift = 0.4f)
        {
            var xz = new float2((float)RoadE, (float)n);
            return GameController.WinterClassOf(world, graph, new float3(xz.x, world.HeightAt(xz) + lift, xz.y), 63.66);
        }

        /// <summary>A 120 m sound at the DTM's sea value 0, banks at 3 m.</summary>
        static float Sound(double e, double n) { double d = math.abs(n - MidN); return (float)(d < 60 ? 0 : d < 70 ? (d - 60) * 0.3 : 3); }

        [Test]
        public void TrunkRoadBridge_DeckHasTheTrunksWinterClass_NotTheFallback()
        {
            var (world, graph) = MakeWorld(Sound, Way(1, 500, 930, "trunk"), Way(2, 930, 1070, "trunk", bridge: "yes"), Way(3, 1070, 1500, "trunk"));
            try
            {
                Assert.IsTrue(graph.Nearest(new Utm33(RoadE, MidN), 3, RoadLayer.Deck, out _), "a deck over the sound");
                Assert.IsFalse(graph.Nearest(new Utm33(RoadE, MidN), 15, RoadLayer.Ground, out _), "no road on the ground within 15 m of its middle");
                Assert.AreEqual(WinterClass.DkA, ClassOnTheRoad(world, graph, 700), "on the land: a trunk road, salted bare");
                Assert.AreEqual(WinterClass.DkA, ClassOnTheRoad(world, graph, MidN), "on the deck: the same trunk road");
                Assert.AreEqual(WinterClass.DkA, ClassOnTheRoad(world, graph, MidN - 50), "near the abutment too");
                // A car in the sea under the deck is on no road.
                Assert.AreEqual(WinterClass.DkC, GameController.WinterClassOf(world, graph, new float3((float)RoadE, 0.3f, (float)MidN), 63.66));
            }
            finally { world.Dispose(); }
        }

        /// <summary>A 100 m high ridge across the road on a plain at 50 m.</summary>
        static float Ridge(double e, double n) { double x = (n - MidN) / 120; return (float)(50 + 100 * math.exp(-x * x)); }

        [Test]
        public void TrunkRoadTunnel_TubeHasTheTrunksWinterClass_TheMountainOverItHasNoRoad()
        {
            var (world, graph) = MakeWorld(Ridge, Way(1, 400, 760, "trunk"), Way(2, 760, 1240, "trunk", tunnel: "yes"), Way(3, 1240, 1600, "trunk"));
            try
            {
                Assert.IsTrue(graph.Nearest(new Utm33(RoadE, MidN), 3, RoadLayer.Tunnel, out _), "a tube under the crest");
                Assert.AreEqual(WinterClass.DkA, ClassOnTheRoad(world, graph, 600), "before the portal: the trunk road");
                Assert.AreEqual(WinterClass.DkA, ClassOnTheRoad(world, graph, MidN), "in the tube: the same trunk road");
                Assert.AreEqual(WinterClass.DkC, GameController.WinterClassOf(world, graph, new float3((float)RoadE, Ridge(RoadE, MidN) + 1f, (float)MidN), 63.66),
                    "on the mountain over the tube: no road");
            }
            finally { world.Dispose(); }
        }
    }
}
