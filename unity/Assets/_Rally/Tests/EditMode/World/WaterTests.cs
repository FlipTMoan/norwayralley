using System.Collections.Generic;
using NUnit.Framework;
using Rally.Core;
using Rally.Geo;
using Rally.World;
using Unity.Mathematics;

namespace Rally.Tests.World
{
    /// <summary>
    /// Lakes per tile (Water.Build): a lake up to a tile wide is built whole by the tile holding its centroid, as before; a wider one
    /// (or one with a baked level, Area.Level) is clipped into every tile it covers at one level, so it is water wherever the car is
    /// (Jonsvatnet, 52 km of shore, was grass, 2026-12-08).
    /// </summary>
    public class WaterTests
    {
        const float S = TileScheduler.CoarseSize;

        static TileKey Tile(int i, int j) => new TileKey(TileKind.Coarse, i, j);

        static Area Lake(long id, float level, params double2[] pts)
        {
            var ring = new List<Utm33>();
            foreach (var p in pts) ring.Add(new Utm33(p.x, p.y));
            return new Area { Kind = "water", Id = id, Level = level, Rings = new List<List<Utm33>> { ring } };
        }

        /// <summary>6 km × 3 km, over tiles (100..103, 3000..3001), with a bay cut into its south shore.</summary>
        static Area BigLake(float level = float.NaN) => Lake(42, level,
            new double2(100 * S + 500, 3000 * S + 500), new double2(100 * S + 3000, 3000 * S + 500), new double2(100 * S + 3000, 3000 * S + 1500),
            new double2(100 * S + 3200, 3000 * S + 1500), new double2(100 * S + 3200, 3000 * S + 500), new double2(100 * S + 6500, 3000 * S + 500),
            new double2(100 * S + 6500, 3000 * S + 3500), new double2(100 * S + 500, 3000 * S + 3500));

        static Features With(params Area[] areas) => new Features { Areas = new List<Area>(areas) };

        static double Area(WaterBodies b)
        {
            double a = 0;
            foreach (var l in b.Lakes) a += math.abs(Geometry2D.SignedArea2(l.Ring)) / 2;
            return a;
        }

        [Test]
        public void AWideLakeIsInEveryTileItCoversAtOneLevel()
        {
            var levels = new Dictionary<long, float>();
            var f = With(BigLake());
            double total = 0;
            float? level = null;
            for (int j = 3000; j <= 3001; j++)
                for (int i = 100; i <= 103; i++)
                {
                    float h = 100 + i - 100 + 10 * (j - 3000);   // each tile's ground differs: only the first one's level counts
                    var b = Water.Build(f, Tile(i, j), _ => h, levels);
                    Assert.Greater(b.Lakes.Count, 0, $"tile {i},{j} has its part of the lake");
                    foreach (var l in b.Lakes)
                    {
                        level ??= l.Level;
                        Assert.AreEqual(level.Value, l.Level, 1e-5f, "one level in every tile");
                        foreach (var p in l.Ring) Assert.IsTrue(p.x >= -1e-3f && p.y >= -1e-3f && p.x <= S + 1e-3f && p.y <= S + 1e-3f, "clipped to the tile");
                    }
                    total += Area(b);
                }
            Assert.AreEqual(100 + Water.LakeLift, level.Value, 1e-4f, "the first tile's ground");
            Assert.AreEqual(6000.0 * 3000 - 200 * 1000, total, 1.0, "the parts add up to the lake, the bay left out");
            Assert.IsEmpty(Water.Build(f, Tile(104, 3000), _ => 0, levels).Lakes, "a tile beside the lake has none");
        }

        [Test]
        public void ABakedLevelWinsOverTheGround()
        {
            var b = Water.Build(With(BigLake(150f)), Tile(102, 3001), _ => 3f);
            Assert.Greater(b.Lakes.Count, 0);
            foreach (var l in b.Lakes) Assert.AreEqual(150f + Water.LakeLift, l.Level, 1e-4f);
        }

        [Test]
        public void TheWaterIsThereInATileWithoutTheCentroid()
        {
            // The centroid lies in tile (101, 3000); (103, 3001) only holds the north-east corner.
            var f = With(BigLake(150f));
            var b = Water.Build(f, Tile(103, 3001), _ => 140f);
            var inside = new Utm33(103 * S + 100, 3001 * S + 100);
            var w = Water.WaterAt(b, inside, 140f);
            Assert.AreEqual(150f + Water.LakeLift - 140f, w.Depth, 1e-3f);
            Assert.AreEqual(150f + Water.LakeLift, w.SurfaceY, 1e-3f);
            Assert.IsTrue(Water.InLakeOrRiver(b, inside));
            var c = Water.Build(f, Tile(101, 3000), _ => 140f);
            Assert.IsFalse(Water.InLakeOrRiver(c, new Utm33(100 * S + 3100, 3000 * S + 600)), "not in the bay");
            Assert.IsTrue(Water.InLakeOrRiver(c, new Utm33(100 * S + 2900, 3000 * S + 600)), "beside it");
            Water.BuildMeshes(b, _ => 140f, out var lakes, out _);
            Assert.IsNotNull(lakes, "drawn there");
            UnityEngine.Object.DestroyImmediate(lakes);
        }

        [Test]
        public void ASmallLakeIsBuiltWholeByItsCentroidTileAsBefore()
        {
            // 400 m across the border between tiles (100, 3000) and (101, 3000), centroid in the first.
            var o = new double2(100 * S, 3000 * S);
            var small = Lake(7, float.NaN, o + new double2(1800, 1000), o + new double2(2200, 1000), o + new double2(2200, 1300), o + new double2(1800, 1300));
            var a = Water.Build(With(small), Tile(100, 3000), p => 50f);
            Assert.AreEqual(1, a.Lakes.Count);
            CollectionAssert.AreEqual(new[] { new float2(1800, 1000), new float2(2200, 1000), new float2(2200, 1300), new float2(1800, 1300) }, a.Lakes[0].Ring, "the whole outline, not clipped");
            Assert.AreEqual(50f + Water.LakeLift, a.Lakes[0].Level, 1e-5f);
            var b = Water.Build(With(small), Tile(101, 3000), p => 60f);
            Assert.IsEmpty(b.Lakes, "the neighbour does not build it again");
            // Its part in the neighbour is water when the neighbours' bodies are asked too (TileWorld.WaterNear).
            var p2 = new Utm33(o.x + 2100, o.y + 1100);
            Assert.AreEqual(0f, Water.WaterAt(b, p2, 49f).Depth);
            Assert.AreEqual(1.25f, Water.WaterAt(new List<WaterBodies> { b, a }, p2, 49f).Depth, 1e-4f);
            Assert.IsTrue(Water.InLakeOrRiver(new List<WaterBodies> { b, a }, p2));
        }
    }
}
