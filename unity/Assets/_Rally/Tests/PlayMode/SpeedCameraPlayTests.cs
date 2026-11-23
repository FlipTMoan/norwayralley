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
using UnityEngine.TestTools;

namespace Rally.Tests.Play
{
    /// <summary>
    /// A real car (CarController + ScriptedDriver) on a flat world drives east past a speed camera standing south of the road
    /// (it measures the eastbound traffic) in a 60 zone: at 80 km/h (limit + 20) it is flashed (the box strobes, the system's
    /// screen flash is on) and fined NOK 8 650 with 3 prikker (77 km/h after the 3 km/h deduction: 17 over); at 60 km/h nothing.
    /// </summary>
    public class SpeedCameraPlayTests
    {
        readonly List<GameObject> made = new List<GameObject>();
        TileWorld world;
        SpeedCameraSystem sys;
        float oldScale;

        [SetUp] public void SetUp() { oldScale = Time.timeScale; }

        [TearDown]
        public void TearDown()
        {
            Time.timeScale = oldScale;
            foreach (var g in made) if (g != null) Object.Destroy(g);
            made.Clear();
            sys?.Dispose(); sys = null;
            world?.Dispose(); world = null;
        }

        IEnumerator Pass(float kmh, System.Action<SpeedTicket, bool, bool> check)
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
            way.Tags["highway"] = "secondary";
            for (double e = 100; e <= 1900; e += 50) way.Nodes.Add(new Utm33(e, 1000));
            var data = new RoadGraphData(); data.Ways.Add(way);
            graph.SetTile(key, data, p => world.BaseHeightAt(p));
            world.PropColliders = new PropColliderPool(16, 0);

            var layer = new SpeedCameraLayer(null, world.PropColliders, p => world.HeightAt(FloatingOrigin.ToWorldXZ(p)));
            sys = new SpeedCameraSystem(graph, null, _ => 60, layer, null);
            var site = SpeedCameraPlacement.PlaceOne(new AtkPoint { Id = 42, Name = "Test mot Dombås (P1)", Position = new Utm33(1000, 993) }, graph, null);
            Assert.IsNotNull(site);
            Assert.AreEqual(1.0, site.Travel.x, 1e-6, "it measures the eastbound traffic");
            sys.AddSite(site);
            SpeedTicket ticket = null; bool strobed = false, flashed = false;
            sys.Flashed += t => { ticket = t; strobed = layer.Strobing; flashed = sys.FlashUntil > sys.Clock; };

            var go = new GameObject("TestCar");
            int carLayer = LayerMask.NameToLayer("Car");
            if (carLayer >= 0) go.layer = carLayer;
            go.AddComponent<Rigidbody>();
            go.AddComponent<BoxCollider>();
            var car = go.AddComponent<CarController>();
            car.SolidLayers = (1 << RallyLayers.Buildings) | (1 << RallyLayers.Trees) | (1 << RallyLayers.Props);
            car.TreeLayers = 1 << RallyLayers.Trees;
            car.Driver = new ScriptedDriver { TargetKmh = kmh };
            car.Ground = world;
            made.Add(go);
            yield return null;
            // the stage line along the road: on it the car counts as on the road (else the off-road limit holds it at ~50 km/h)
            car.SetRoute(Rally.Track.StageRoute.Make(new[] { new Utm33(100, 1000), new Utm33(1900, 1000) }, world, roadWidth: 3.5f, surface: Surface.Asphalt));
            car.ResetTo(FloatingOrigin.ToWorldXZ(new Utm33(650, 1000)), math.PI / 2);   // heading east, 350 m before the gate
            Time.timeScale = 3f;
            float until = Time.realtimeSinceStartup + 60f;
            while (Time.realtimeSinceStartup < until && FloatingOrigin.ToUtm(car.State.Pos.xz).E < 1100)
            {
                var p = car.State.Pos;
                sys.Update(null, null, FloatingOrigin.ToUtm(p.xz), p, math.abs(car.State.SpeedKmh), true, Time.deltaTime);
                yield return null;
            }
            Assert.Greater(FloatingOrigin.ToUtm(car.State.Pos.xz).E, 1100, "the car passed the camera");
            check(ticket, strobed, flashed);
        }

        [UnityTest]
        public IEnumerator TwentyOverTheLimitIsFlashedAndFined()
        {
            yield return Pass(80f, (t, strobed, flashed) =>
            {
                Assert.IsNotNull(t, "no ticket at 80 in a 60");
                Assert.That(t.Fine.MeasuredKmh, Is.InRange(79.0, 83.9), "cruising at the target speed");
                Assert.AreEqual(8650, t.Fine.Nok);
                Assert.AreEqual(3, t.Fine.Points);
                Assert.AreEqual(8650, sys.TotalNok);
                Assert.IsTrue(strobed, "the box's flash window fired");
                Assert.IsTrue(flashed, "the screen flash is on");
            });
        }

        [UnityTest]
        public IEnumerator AtTheLimitNothingHappens()
        {
            yield return Pass(60f, (t, strobed, flashed) =>
            {
                Assert.IsNull(t, $"fined at the limit: {t?.Headline}");
                Assert.AreEqual(0, sys.Tickets.Count);
            });
        }
    }
}
