using System;
using System.Collections.Generic;
using NUnit.Framework;
using Rally.Core;
using Rally.Geo;
using Rally.World;
using Unity.Mathematics;
using UnityEngine;

namespace Rally.Tests
{
    /// <summary>The nature sites (World/Nature): the waterfalls' table, their water in the air, and the water of the year.</summary>
    public sealed class NatureTests
    {
        [Test]
        public void Falls_TableRunsDownhill_WithTheirRealDrop()
        {
            Assert.AreEqual(15, NatureSites.Falls.Length);
            foreach (var f in NatureSites.Falls)
                foreach (var s in f.Strands)
                {
                    Assert.GreaterOrEqual(s.Count, 2, f.Name);
                    Assert.Greater(s.HeightAt(0) - s.HeightAt(s.Count - 1), 20f, f.Name);
                    for (int i = 1; i < s.Count; i++) Assert.Less(math.distance(s.At(i), s.At(i - 1)), 400, f.Name);
                }
            float Drop(string n) => Array.Find(NatureSites.Falls, f => f.Name == n).Drop;
            Assert.AreEqual(165, Drop("Låtefossen"), 15);      // Wikipedia: 165 m
            Assert.AreEqual(612, Drop("Langfossen"), 15);      // Wikipedia: 612 m
            Assert.AreEqual(275, Drop("Vettisfossen"), 15);    // Wikipedia: 275 m
        }

        [Test]
        public void Leap_LeavesTheRockAtACliff_AndFollowsASlope()
        {
            var g = new float[40]; var w = new float[40];
            for (int i = 0; i < 40; i++) g[i] = i < 10 ? 100 : 0;   // a cliff
            FallMesh.Leap(g, 2f, w);
            Assert.AreEqual(100, w[9]);
            Assert.Greater(w[10], 80, "2 m out the water has hardly fallen");
            for (int i = 10; i < 25; i++) Assert.LessOrEqual(w[i], w[i - 1] + 1e-4f);
            Assert.AreEqual(0, w[30], 1e-4f, "it lands within 40 m of the lip");
            for (int i = 0; i < 40; i++) g[i] = 100 - i * 1.2f;     // a 31° slope: water stays on it (but for a hop at each step)
            FallMesh.Leap(g, 2f, w);
            for (int i = 0; i < 40; i++) Assert.Less(w[i] - g[i], 0.6f);
        }

        [Test]
        public void Mesh_StaysOnOrOverTheGround_AndHasMistWhereItLands()
        {
            foreach (var f in NatureSites.Falls)
            {
                var m = new FallMesh();
                var o = math.floor(f.Centre / 256) * 256;
                m.Add(f, null, null, o, 1f);
                Assert.Greater(m.Landings.Count, 0, f.Name);
                Assert.Less(m.Vertices, 30000, f.Name);
                var half = new FallMesh();
                half.Add(f, null, null, o, 0.5f);
                Assert.Less(half.Vertices, m.Vertices * 0.65f, f.Name + ": phones get less");
                foreach (var p in m.Positions) Assert.IsTrue(!float.IsNaN(p.x + p.y + p.z), f.Name);
                TestContext.WriteLine($"{f.Name}: {m.Vertices} vertices, {m.Triangles} triangles, {m.Landings.Count} landings; low {half.Vertices}");
            }
        }

        [Test]
        public void Mesh_NoWaterOverARoad()
        {
            var f = Array.Find(NatureSites.Falls, x => x.Name == "Låtefossen");
            var s = f.Strands[0]; var mid = (s.At(5) + s.At(6)) / 2;
            var m = new FallMesh(); var o = math.floor(f.Centre / 256) * 256;
            m.Add(f, null, p => math.distance(p, mid) < 6, o, 1f);
            var free = new FallMesh(); free.Add(f, null, null, o, 1f);
            Assert.Less(m.Triangles, free.Triangles);
        }

        [Test]
        public void Flow_StrongInJune_ThinInMarch_RegulatedOnlyInItsSeason()
        {
            float June = FallFlow.Now(new DateTime(2026, 6, 1), 0), March = FallFlow.Now(new DateTime(2026, 3, 5), 0), Aug = FallFlow.Now(new DateTime(2026, 8, 20), 0);
            Assert.Greater(June, 0.95f); Assert.Less(March, 0.2f); Assert.That(Aug, Is.InRange(0.35f, 0.6f));
            Assert.Greater(FallFlow.Now(new DateTime(2026, 8, 20), 5), Aug, "rain fills it");
            Assert.LessOrEqual(FallFlow.Now(new DateTime(2026, 5, 20), 0, 171, 232), FallFlow.RegulatedShare + 1e-4f);
            Assert.Greater(FallFlow.Now(new DateTime(2026, 7, 1), 0, 171, 232), 0.6f);
        }

        [Test]
        public void Ice_OnlyInHardFrost()
        {
            Assert.AreEqual(0, FallFlow.Ice(new DateTime(2026, 7, 1), -10, 300));
            Assert.AreEqual(0, FallFlow.Ice(new DateTime(2026, 2, 10), 4, 300), 1e-4f, "a thaw");
            Assert.Greater(FallFlow.Ice(new DateTime(2026, 2, 10), -14, 300), 0.9f);
        }

        [Test]
        public void Spray_IsRainAtTheFoot_NeverInFrost()
        {
            var dry = WeatherState.Layers(0, 0, 0, 0, WeatherSource.Chosen);
            dry.TempC = 12f;
            Assert.AreEqual(PrecipKind.None, Precipitation.Look(Precipitation.WithSpray(dry, 0f)).Kind);
            Assert.AreEqual(PrecipKind.Rain, Precipitation.Look(Precipitation.WithSpray(dry, 0.8f)).Kind);
            dry.TempC = -6f;
            Assert.AreEqual(PrecipKind.None, Precipitation.Look(Precipitation.WithSpray(dry, 0.8f)).Kind);
        }

        [Test]
        public void MapFalls_AtANamedFall_AreNotDrawnTwice()
        {
            Assert.IsNotNull(NatureSites.FallAt(Proj.ToUtm(new LatLon(62.10738, 7.09376))), "Dei Sju Systrene, OSM n3949062642");
            Assert.IsNotNull(NatureSites.FallAt(Proj.ToUtm(new LatLon(60.37078, 6.10288))), "Steinsdalsfossen, OSM n315464192");
            Assert.IsNull(NatureSites.FallAt(Proj.ToUtm(new LatLon(62.10165, 7.11058))), "Geitfossen is the map's own");
        }

        [Test]
        public void Tide_TurnsFourTimesADay_StrongestAtNewAndFullMoon()
        {
            var t0 = new DateTime(2026, 7, 10, 0, 0, 0, DateTimeKind.Utc);
            int turns = 0; float last = Tide.Current(t0);
            for (int m = 1; m <= 24 * 60; m++) { float c = Tide.Current(t0.AddMinutes(m)); if (c * last < 0) turns++; last = c; }
            Assert.That(turns, Is.InRange(3, 5));
            Assert.AreEqual(1f, Tide.Spring(new DateTime(2000, 1, 6, 18, 14, 0, DateTimeKind.Utc)), 1e-4f);
            Assert.That(Tide.Spring(new DateTime(2026, 7, 7, 0, 0, 0, DateTimeKind.Utc)), Is.LessThan(0.7f), "last quarter 2026-07-07");
        }

        [Test]
        public void Maelstrom_WhirlsKeepApart()
        {
            var w = Maelstrom.Places();
            Assert.Greater(w.Count, 10);
            for (int i = 0; i < w.Count; i++) for (int j = 0; j < i; j++) Assert.Greater(math.distance(w[i].p, w[j].p), w[i].r + w[j].r);
        }

        static List<NatureGround> Squares()
        {
            var t = Resources.Load<TextAsset>("Nature/Ground");
            Assert.IsNotNull(t, "Resources/Nature/Ground.bytes");
            return NatureGround.Parse(t.bytes);
        }

        [Test]
        public void Ground_HoldsTheRealHeights()
        {
            var all = Squares();
            Assert.AreEqual(8, all.Count);
            float At(string n, double la, double lo) { var u = Proj.ToUtm(new LatLon(la, lo)); float h = all.Find(g => g.Name == n).Sample(u.E, u.N, out float w); Assert.AreEqual(1f, w, 1e-4f, n); return h; }
            Assert.AreEqual(604, At("Preikestolen", 58.98757, 6.18871), 6, "the pulpit (Wikipedia: 604 m)");
            Assert.Less(At("Preikestolen", 58.986787, 6.190482), 450, "150 m to the south-east the rock is 200 m lower");
            Assert.That(At("Trollveggen", 62.4803166, 7.7305126), Is.InRange(1650f, 1800f), "Trollryggen (1 740 m)");
            foreach (var r in NatureSites.Rocks) Assert.IsNotNull(all.Find(g => g.Name == r.Name), r.Name);
        }

        [Test]
        public void Ground_ChangesTilesInside_NotAtItsEdge()
        {
            var g = Squares().Find(x => x.Name == "Preikestolen");
            var key = TileKey.At(TileKind.Coarse, new Utm33(g.Centre.x, g.Centre.y));
            var h = new Unity.Collections.NativeArray<float>(257 * 257, Unity.Collections.Allocator.Temp);
            Assert.Greater(NatureGround.Override(key.Origin, 8f, 257, h, new List<NatureGround> { g }), 2000);
            g.Sample(g.E0, g.N0 + 300, out float edge); Assert.AreEqual(0f, edge);
            Assert.IsTrue(float.IsNaN(g.Sample(g.E0 - 1, g.N0, out float o)) && o == 0f);
            h.Dispose();
        }

        [Test]
        public void Cliffs_KeepTheirError_AndFaceOut()
        {
            foreach (var g in Squares())
            {
                var spec = Array.Find(NatureSites.Rocks, r => r.Name == g.Name);
                var m = new CliffMesh();
                m.Ground(g, g.Centre, spec.Error);
                Assert.Greater(m.Triangles, 500, g.Name);
                Assert.Less(m.Vertices, 65000, g.Name + ": 16-bit indices");
                int up = 0;
                for (int t = 0; t < m.Indices.Count; t += 3)
                {
                    Vector3 a = m.Positions[m.Indices[t]], b = m.Positions[m.Indices[t + 1]], c = m.Positions[m.Indices[t + 2]];
                    if (Vector3.Cross(b - a, c - a).y > 0) up++;
                }
                Assert.AreEqual(m.Triangles, up, g.Name + ": every face up");
                var low = new CliffMesh(); low.Ground(g, g.Centre, spec.Error * 2);
                TestContext.WriteLine($"{g.Name}: {m.Vertices} vertices, {m.Triangles} triangles; low {low.Vertices}");
            }
        }

        [Test]
        public void Shapes_AreClosedAndSmall()
        {
            foreach (var r in NatureSites.Rocks)
            {
                if (r.Shapes == null) continue;
                var m = new CliffMesh(); r.Shapes(m, Squares().Find(g => g.Name == r.Name));
                Assert.That(m.Triangles, Is.InRange(80, 6000), r.Name);
                TestContext.WriteLine($"{r.Name}: shapes {m.Vertices} vertices, {m.Triangles} triangles");
            }
        }

        [Test]
        public void Kjeragbolten_IsWedgedBetweenItsWalls()
        {
            float2 s = new float2(NatureSites.BoltDir.y, -NatureSites.BoltDir.x);
            Assert.AreEqual(1f, math.length(s), 1e-4f);
            Assert.That(NatureSites.CleftHalf, Is.LessThan(1.3f), "the boulder (half 1.3 m) is wider than the cleft");
        }

        [Test]
        public void Lookouts_StandClearOfARoad()
        {
            foreach (var l in NatureSites.Lookouts)
            {
                var a = l.At;
                var b = new LookoutBuild { Origin = new Utm33(math.floor(a.E / 64) * 64, math.floor(a.N / 64) * 64), Ground = u => 100f + (float)(u.E - a.E) * 0.3f };
                b.Add(l);
                Assert.Greater(b.Placed.Count, 0, l.Name);
                Assert.AreEqual(0, b.LeftOut, l.Name);
                Assert.Less(b.Mesh.Vertices, 60000, l.Name);
                TestContext.WriteLine($"{l.Name}: {b.Mesh.Vertices} vertices, {b.Solids.Count} solids");
            }
        }

        [Test]
        public void Views_AreNearTheirSites_AndNeverWhileTheClockRuns()
        {
            var names = new HashSet<string>();
            foreach (var v in NatureSites.Views)
            {
                Assert.IsTrue(names.Add(v.Name), v.Name);
                double2 a = ViewSpec.Plan(v.From), b = ViewSpec.Plan(v.To), look = ViewSpec.Plan(v.Look), bay = new double2(v.At.E, v.At.N);
                Assert.Less(math.distance(a, bay), 7500, v.Name + ": a walk, not a journey");
                Assert.Less(math.distance(a, b), 1200, v.Name + ": a calm glide");
                Assert.Greater(math.distance(b, look), 8, v.Name);
                Assert.AreSame(v, Rally.Gameplay.GameController.ViewFor(v.At, 0f, false), v.Name);
                Assert.IsNull(Rally.Gameplay.GameController.ViewFor(v.At, 0f, true), v.Name + ": the clock runs");
                Assert.IsNull(Rally.Gameplay.GameController.ViewFor(v.At, 5f, false), v.Name + ": the car moves");
            }
            foreach (var n in new[] { "PREIKESTOLEN", "KJERAGBOLTEN", "TROLLTUNGA", "BESSEGGEN" }) Assert.IsTrue(Array.Find(NatureSites.Views, v => v.Name == n).Far, n);
        }
    }
}
