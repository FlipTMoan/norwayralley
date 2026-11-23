using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using Rally.Core;
using Rally.Gameplay;
using Rally.Geo;
using Rally.Roads;
using Rally.Vehicle;
using Rally.World;
using Unity.Collections;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Rally.Tests.Play
{
    /// <summary>
    /// Traffic signals in play: a car driven (CarController, physics) through a signalled crossing's stop line on red gets
    /// <see cref="GameFlow.RedLightPenaltySeconds"/> once, on green nothing — the same step check the GameController runs each
    /// frame (<see cref="RedLightWatch"/> over <see cref="SignalLayer.PlantsNear"/>). And the offline scene draws the fake crossing.
    /// </summary>
    public class TrafficSignalPlayTests
    {
        readonly List<GameObject> made = new List<GameObject>();
        TileWorld world;
        SignalLayer signals;

        [TearDown]
        public void TearDown()
        {
            Time.captureDeltaTime = 0f;
            foreach (var g in made) if (g != null) Object.Destroy(g);
            made.Clear();
            signals?.Dispose(); signals = null;
            world?.Dispose(); world = null;
        }

        /// <summary>A flat world with an east–west residential road along z = 1000 and a pedestrian crossing's signals at x = 1000.</summary>
        TrafficPlant Build()
        {
            FloatingOrigin.Set(new Utm33(0, 0));
            world = new TileWorld(null, null);
            var graph = new RoadGraph();
            world.Roads = graph;
            var focus = new Utm33(1000, 1000);
            world.Scheduler.Update(focus, double2.zero, null);
            var key = TileKey.At(TileKind.Coarse, focus);
            int n = TileScheduler.Samples;
            var dtm = new NativeArray<float>(n * n, Allocator.Temp);
            for (int i = 0; i < dtm.Length; i++) dtm[i] = 50f;
            world.OnTileData(key, dtm, null, null, 60.0);
            dtm.Dispose();
            var way = new RoadWay { Id = 1 };
            way.Tags["highway"] = "residential";
            for (double e = 200; e <= 1800; e += 50) way.Nodes.Add(new Utm33(e, 1000));
            var data = new RoadGraphData(); data.Ways.Add(way);
            graph.SetTile(key, data, p => world.BaseHeightAt(p));
            world.PropColliders = new PropColliderPool(16, 0);
            signals = new SignalLayer(null, world.PropColliders, p => world.HeightAt(FloatingOrigin.ToWorldXZ(p)));
            world.Signals = signals;
            var set = new SignalSet();
            set.Plants.Add(new SignalPlant { Id = 77, Use = "Gangfelt", PointIds = { 1, 2 } });
            for (int k = 0; k < 2; k++)
            {
                var p = new SignalPoint { Id = 1 + k, PlantId = 77, Position = new Utm33(1000, k == 0 ? 994 : 1006), Mount = "Egen stolpe" };
                p.Heads.Add(new SignalHead { Kind = SignalHeadKind.Main, Lamps = 3 });
                p.Heads.Add(new SignalHead { Kind = SignalHeadKind.Pedestrian, Lamps = 2 });
                set.Points.Add(p);
            }
            var plants = SignalPlacement.Place(set, graph, key.Bounds, null, out _);
            Assert.AreEqual(1, plants.Count);
            signals.SetTile(key, plants);
            return plants[0];
        }

        CarController MakeCar()
        {
            var go = new GameObject("TestCar");
            int carLayer = LayerMask.NameToLayer("Car");
            if (carLayer >= 0) go.layer = carLayer;
            go.AddComponent<Rigidbody>();
            go.AddComponent<BoxCollider>();
            var car = go.AddComponent<CarController>();
            car.SolidLayers = (1 << RallyLayers.Buildings) | (1 << RallyLayers.Trees) | (1 << RallyLayers.Props);
            car.TreeLayers = 1 << RallyLayers.Trees;
            car.Driver = new ScriptedDriver { TargetKmh = 45f };
            car.Ground = world;
            made.Add(go);
            return car;
        }

        /// <summary>Drives the car east from x = 975 in the eastbound lane for <paramref name="seconds"/> with the signals' clock held at <paramref name="clock"/>.</summary>
        IEnumerator Drive(TrafficPlant plant, double clock, GameFlow flow, float seconds)
        {
            signals.Clock = () => clock;
            var car = MakeCar();
            yield return null;
            car.ResetTo(new float2(975, 998.5f), math.PI / 2);
            flow.WorldReady(); flow.StartEngine(); flow.Update(GameFlow.CountdownSeconds + 0.1f);
            Assert.AreEqual(Phase.Racing, flow.Phase);
            var watch = new RedLightWatch();
            var near = new List<TrafficPlant>();
            var u = FloatingOrigin.ToUtm(car.State.Pos.xz);
            var last = new double2(u.E, u.N);
            Time.captureDeltaTime = 0.02f;
            for (float t = 0; t < seconds; t += 0.02f)
            {
                yield return null;
                signals.Update(FloatingOrigin.ToUtm(car.State.Pos.xz), car.State.Pos);
                u = FloatingOrigin.ToUtm(car.State.Pos.xz);
                var now = new double2(u.E, u.N);
                near.Clear();
                signals.PlantsNear(now, 80, near);
                if (watch.Check(near, last, now, car.State.Speed, signals.Clock()) != null) flow.OnRedLight();
                last = now;
            }
            Time.captureDeltaTime = 0f;
            Assert.Greater(car.State.Pos.x, 1010f, $"the car drove through the crossing (at x = {car.State.Pos.x:0.0})");
        }

        [UnityTest]
        public IEnumerator ThroughRedCostsTenSeconds()
        {
            var plant = Build();
            const double redFrom = SignalCycle.RedAmber + SignalCycle.Green + SignalCycle.Amber;
            double clock = redFrom + 5 - plant.Offset;   // group 0 (the road) red for the next ~20 s
            Assert.AreEqual(SignalState.Red, SignalCycle.Vehicle(plant.Offset, 0, clock));
            var flow = new GameFlow();
            yield return Drive(plant, clock, flow, 10f);
            Assert.AreEqual(1, flow.RedLights, "one red light run (two heads, one approach)");
            Assert.AreEqual(GameFlow.RedLightPenaltySeconds, flow.PenaltyTime, 1e-4);
            Assert.Greater(signals.LitLamps, 0, "the lamps are lit");
        }

        [UnityTest]
        public IEnumerator ThroughGreenCostsNothing()
        {
            var plant = Build();
            double clock = 5 - plant.Offset;   // group 0 green
            Assert.AreEqual(SignalState.Green, SignalCycle.Vehicle(plant.Offset, 0, clock));
            var flow = new GameFlow();
            yield return Drive(plant, clock, flow, 10f);
            Assert.AreEqual(0, flow.RedLights);
            Assert.AreEqual(0f, flow.PenaltyTime);
        }

        [UnityTest]
        public IEnumerator FakeCrossingIsDrawnInTheOfflineScene()
        {
            using var watch = new LogWatch();
            SceneManager.LoadScene("Assets/_Rally/Scenes/Rally.unity");
            yield return null;
            var game = Object.FindAnyObjectByType<GameController>();
            Assert.IsTrue(game.UseFakeSources);
            MeshRenderer r = null;
            float until = Time.realtimeSinceStartup + 25f;
            while (r == null && Time.realtimeSinceStartup < until)
            {
                foreach (var m in Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None))
                    if (m.name.StartsWith("Signals Coarse") && !m.name.Contains("empty")) { r = m; break; }
                yield return null;
            }
            Assert.IsNotNull(r, "no traffic-signal mesh within 25 s");
            Assert.AreEqual("Rally/Tunnel", r.sharedMaterial.shader.name);
            var lamps = r.transform.Find("Lamps").GetComponent<MeshFilter>().sharedMesh;
            int lit = 0; foreach (var c in lamps.colors) if (c.a > 0.95f) lit++;
            Assert.Greater(lit, 0, "some lamps are lit");
            Assert.IsEmpty(watch.Problems, watch.Summary);
        }
    }
}
