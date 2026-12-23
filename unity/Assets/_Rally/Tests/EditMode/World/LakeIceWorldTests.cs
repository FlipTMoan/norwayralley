using System.Collections.Generic;
using NUnit.Framework;
using Rally.Core;
using Rally.Geo;
using Rally.World;
using Unity.Collections;
using Unity.Mathematics;

namespace Rally.Tests.World
{
    /// <summary>
    /// Frozen lakes in the world (tasks/plan_20261211_lake_ice.md): Water.FrozenLakeAt and the lakes that can freeze, the cached
    /// point-in-lake test, the shader's flag in the lake mesh, and TileWorld answering a frozen lake as solid, dry lake ice.
    /// </summary>
    public class LakeIceWorldTests
    {
        const float S = TileScheduler.CoarseSize;

        static Area Lake(long id, float level, string water, params double2[] pts)
        {
            var ring = new List<Utm33>();
            foreach (var p in pts) ring.Add(new Utm33(p.x, p.y));
            return new Area { Kind = "water", Water = water, Id = id, Level = level, Rings = new List<List<Utm33>> { ring } };
        }

        /// <summary>A 400 m square lake in tile (100, 3000), 300 m from its corner.</summary>
        static Area Square(long id, float level, string water = "lake", double dx = 0)
            => Lake(id, level, water, new double2(100 * S + 300 + dx, 3000 * S + 300), new double2(100 * S + 700 + dx, 3000 * S + 300),
                new double2(100 * S + 700 + dx, 3000 * S + 700), new double2(100 * S + 300 + dx, 3000 * S + 700));

        static WaterBodies Build(params Area[] areas)
            => Water.Build(new Features { Areas = new List<Area>(areas) }, new TileKey(TileKind.Coarse, 100, 3000), _ => 300f);

        static Utm33 At(double x, double y) => new Utm33(100 * S + x, 3000 * S + y);

        [Test]
        public void AStreamStopsAtTheShoreAndGoesOnBehindTheLake()
        {
            var lake = new WaterBodies.Lake { Ring = new List<float2> { new float2(100, 0), new float2(200, 0), new float2(200, 100), new float2(100, 100) }, Min = new float2(100, 0), Max = new float2(200, 100) };
            var line = new List<float2>();
            for (int x = 0; x <= 300; x += 6) line.Add(new float2(x + 1, 50));
            var parts = Water.OutsideLakes(line, new List<WaterBodies.Lake> { lake });
            Assert.AreEqual(2, parts.Count);
            Assert.AreEqual(103f, parts[0][parts[0].Count - 1].x, 6f, "one step into the water");
            Assert.AreEqual(199f, parts[1][0].x, 6f);
            Assert.AreEqual(1, Water.OutsideLakes(line, new List<WaterBodies.Lake>()).Count, "no lake: one line");
        }

        [Test]
        public void OnlyStillLakesAboveTheSeaFreeze()
        {
            var near = new List<WaterBodies> { Build(Square(1, 300f)) };
            Assert.IsTrue(Water.FrozenLakeAt(near, At(500, 500), 200f, out float level), "a lake at 300 m with lakes from 200 m frozen");
            Assert.AreEqual(300f + Water.LakeLift, level, 1e-4f);
            Assert.IsFalse(Water.FrozenLakeAt(near, At(100, 100), 200f, out _), "outside the outline");
            Assert.IsFalse(Water.FrozenLakeAt(near, At(500, 500), 400f, out _), "lakes from 400 m frozen: this one is open");
            Assert.IsFalse(Water.FrozenLakeAt(near, At(500, 500), float.PositiveInfinity, out _), "summer");
            Assert.IsFalse(Water.FrozenLakeAt(new List<WaterBodies> { Build(Square(2, 300f, "river")) }, At(500, 500), 0f, out _), "flowing water never freezes");
            Assert.IsFalse(Water.FrozenLakeAt(new List<WaterBodies> { Build(Square(3, 0.5f)) }, At(500, 500), float.NegativeInfinity, out _), "a lagoon at sea level is brackish");
        }

        [Test]
        public void TheCachedPointInLakeTestAgreesWithTheOutline()
        {
            // A concave lake (a bay cut into the south shore) and a random walk in and out of it, steps up to 30 m and jumps.
            var lake = new WaterBodies.Lake
            {
                Ring = new List<float2> { new float2(0, 0), new float2(300, 0), new float2(300, 200), new float2(320, 200), new float2(320, 0), new float2(800, 0), new float2(800, 600), new float2(0, 600) },
                Min = new float2(0, 0), Max = new float2(800, 600),
            };
            var rng = new Unity.Mathematics.Random(7);
            var p = new float2(310, 100);
            for (int i = 0; i < 20000; i++)
            {
                p += rng.NextFloat2(-30f, 30f) * (i % 97 == 0 ? 20f : rng.NextFloat() < 0.5f ? 0.05f : 1f);
                p = math.clamp(p, -50f, 850f);
                Assert.AreEqual(Geometry2D.PointInRing(p, lake.Ring) && p.x >= 0 && p.y >= 0 && p.x <= 800 && p.y <= 600, lake.Contains(p), $"step {i} at {p}");
            }
        }

        [Test]
        public void TheLakeMeshTellsTheShaderWhichLakesCanFreeze()
        {
            Water.BuildMeshes(Build(Square(1, 300f)), _ => 300f, out var still, out _);
            Water.BuildMeshes(Build(Square(2, 300f, "river")), _ => 300f, out var flowing, out _);
            var uv = new List<UnityEngine.Vector2>();
            still.GetUVs(0, uv); Assert.IsTrue(uv.TrueForAll(u => u.x == 1f), "a still lake: UV.x = 1");
            flowing.GetUVs(0, uv); Assert.IsTrue(uv.TrueForAll(u => u.x == 0f), "flowing water: UV.x = 0");
            UnityEngine.Object.DestroyImmediate(still); UnityEngine.Object.DestroyImmediate(flowing);
        }

        [Test]
        public void AFrozenLakeIsSolidDryLakeIceInTheWorld()
        {
            FloatingOrigin.Set(At(0, 0));   // world floats stay small (6 000 km north would round to half metres)
            var world = new TileWorld(null, null);
            try
            {
                var focus = At(500, 500);
                world.Scheduler.Update(focus, double2.zero, null);
                var key = TileKey.At(TileKind.Coarse, focus);
                var dtm = new NativeArray<float>(TileScheduler.Samples * TileScheduler.Samples, Allocator.Temp);
                for (int i = 0; i < dtm.Length; i++) dtm[i] = 300f;
                world.OnTileData(key, dtm, null, new Features { Areas = new List<Area> { Square(1, 300f) } }, 61.0);
                dtm.Dispose();
                var onLake = FloatingOrigin.ToWorldXZ(focus);
                var ashore = FloatingOrigin.ToWorldXZ(At(150, 150));
                float level = 300f + Water.LakeLift;

                Assert.Greater(world.WaterAt(onLake).Depth, 0.3f, "not frozen yet: water");
                Assert.AreEqual(Surface.Water, world.SurfaceAt(onLake));
                Assert.Less(world.HeightAt(onLake), level - 0.3f, "the car would be on the lake bed");

                world.SetLakeIce(200f, float4.zero);   // lakes from 200 m frozen, no snow
                Assert.AreEqual(0f, world.WaterAt(onLake).Depth, "frozen: dry");
                Assert.AreEqual(Surface.Ice, world.SurfaceAt(onLake));
                Assert.AreEqual(level - Water.IceDrop, world.HeightAt(onLake), 1e-4f, "the ice top");
                Assert.AreEqual(Surface.Offroad, world.SurfaceAt(ashore), "the shore stays ground");
                Assert.AreEqual(300f, world.HeightAt(ashore), 1e-3f);

                world.SetLakeIce(200f, new float4(10f, 0f, 10f, 0f));   // the season's snow everywhere
                Assert.AreEqual(Surface.SnowyIce, world.SurfaceAt(onLake));
                world.SetLakeIce(200f, new float4(10f, 0f, 10f, 0f), new float2(5f, 100f));
                Assert.AreEqual(Surface.Ice, world.SurfaceAt(onLake), "the first month the ice is bare whatever the snow on land");

                world.SetLakeIce(float.PositiveInfinity, float4.zero);   // spring: open again
                Assert.Greater(world.WaterAt(onLake).Depth, 0.3f);
            }
            finally { world.Dispose(); }
        }
    }
}
