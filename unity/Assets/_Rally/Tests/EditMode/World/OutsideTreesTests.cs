using System.Collections.Generic;
using NUnit.Framework;
using Rally.Core;
using Rally.Geo;
using Rally.World;
using Unity.Collections;
using Unity.Mathematics;
using UnityEngine;

namespace Rally.Tests.World
{
    /// <summary>Trees outside the mapped forest: gardens, stream banks, wood edges, cabins (LandcoverSplat.Outside.cs; plan_20261223_scenery_refresh step 2).</summary>
    public class OutsideTreesTests
    {
        /// <summary>The share of the ground under trees over a 4 km square of cells of one kind.</summary>
        static float Share(byte cls, byte by, float below, int from = 0)
        {
            int n = 0;
            for (int j = 0; j < 256; j++) for (int i = 0; i < 256; i++) if (LandcoverSplat.OutsideTrees(cls, by, below, from + i, 400000 + j) > 0f) n++;
            return n / 65536f * ForestCover.Cover(LandcoverSplat.OutsideCrown);
        }

        [Test]
        public void TheGroundOutsideTheForestHasTheTreesTheSurfaceModelMeasures()
        {
            Assert.AreEqual(0.02f, Share(LandcoverSplat.Open, 0, 500f), 0.01f, "open ground on its own: maybe a field OSM lacks");
            Assert.AreEqual(0.145f, Share(LandcoverSplat.Open, LandcoverSplat.ByForest, 500f), 0.02f, "beside a wood");
            Assert.AreEqual(0.145f, Share(LandcoverSplat.Open, LandcoverSplat.ByHouse, 500f), 0.02f, "beside a house");
            Assert.AreEqual(0.155f, Share(LandcoverSplat.Residential, LandcoverSplat.ByHouse, 500f), 0.02f, "gardens");
            Assert.AreEqual(0.09f, Share(LandcoverSplat.Built, 0, 500f), 0.02f);
            Assert.AreEqual(Share(LandcoverSplat.Open, LandcoverSplat.ByHouse, 500f), Share(LandcoverSplat.Open, LandcoverSplat.ByHouse, 500f, 31000), 0.02f, "the same in another part of the country");
        }

        [Test]
        public void NothingOnFieldsMeadowsBogsWaterRockGlaciersOrOverTheTreeLine()
        {
            const byte all = LandcoverSplat.ByForest | LandcoverSplat.ByHouse | LandcoverSplat.ByWater;
            foreach (byte cls in new[] { LandcoverSplat.Field, LandcoverSplat.Pasture, LandcoverSplat.Wetland, LandcoverSplat.Water, LandcoverSplat.Rock, LandcoverSplat.Glacier, LandcoverSplat.Scrub })
                Assert.AreEqual(0f, Share(cls, all, 500f), $"class {cls}");
            Assert.AreEqual(0f, Share(LandcoverSplat.Open, all, -1f), "over the tree line");
            Assert.AreEqual(0f, Share(LandcoverSplat.Open, all, 100f), "nor just under it: the map is right there (Venabu)");
            Assert.Less(Share(LandcoverSplat.Open, all, 150f), Share(LandcoverSplat.Open, all, 250f) * 0.5f, "thinning out up to it");
            Assert.Less(LandcoverSplat.OutsideTop(10f, 5, 5), 5f, "low there");
        }

        [Test]
        public void TheyStandInGroupsNotEverywhereEvenly()
        {
            int both = 0, one = 0;
            for (int j = 0; j < 256; j++)
                for (int i = 0; i < 256; i++)
                {
                    if (LandcoverSplat.OutsideTrees(LandcoverSplat.Open, LandcoverSplat.ByForest, 500f, i, j) <= 0f) continue;
                    one++;
                    if (LandcoverSplat.OutsideTrees(LandcoverSplat.Open, LandcoverSplat.ByForest, 500f, i + 1, j) > 0f) both++;
                }
            Assert.Greater(both / (float)one, 1.25f * one / 65536f, "a cell beside a group more often has trees than any cell");
        }

        [Test]
        public void ATileOfOpenLandGetsTreesByItsHouseAndStreamAndNoneInItsField()
        {
            const int n = 65, res = 32;
            var origin = new Utm33(200000, 6700000);
            List<Utm33> Box(double x0, double y0, double x1, double y1) => new List<Utm33> { origin + new double2(x0, y0), origin + new double2(x1, y0), origin + new double2(x1, y1), origin + new double2(x0, y1) };
            var f = new Features();
            f.Areas.Add(new Area { Kind = "farmland", Rings = { Box(0, 0, 200, 512) } });
            for (int k = 0; k < 8; k++) f.Buildings.Add(new Building { Polygon = Box(300, 30 + 60 * k, 310, 40 + 60 * k) });
            f.Waterways.Add(new Waterway { Kind = "stream", Points = { origin + new double2(420, -10), origin + new double2(420, 520) } });
            using var grid = new HeightGrid(n, 8f, origin);
            for (int k = 0; k < n * n; k++) grid.Heights[k] = 150f;
            NativeArray<Color32> C() => new NativeArray<Color32>(res * res, Allocator.Temp);
            NativeArray<Color32> splat = C(), splat2 = C(), cover = C(), again = C();
            LandcoverSplat.Build(null, f, grid, 60.0, res, splat, splat2, cover);
            LandcoverSplat.Build(null, f, grid, 60.0, res, splat, splat2, again);
            int field = 0, beside = 0, besideAll = 0;
            for (int k = 0; k < res * res; k++)
            {
                Assert.AreEqual(cover[k], again[k], "seeded: the same on every device");
                var (species, crown, cls) = LandcoverSplat.Decode(cover[k]);
                float x = (k % res + 0.5f) * 16f;
                if (x < 200f) { Assert.AreEqual(LandcoverSplat.Field, cls); if (crown > 0f) field++; }
                if (math.abs(x - 305f) < 24f || math.abs(x - 420f) < 24f) { besideAll++; if (crown > 0f) { beside++; Assert.Greater(cover[k].a, 0); Assert.Greater(cover[k].r & 63, 0, "a height of its own"); Assert.Greater(species, 0); } }
            }
            Assert.AreEqual(0, field, "no tree in the field");
            Assert.That(beside / (float)besideAll, Is.InRange(0.15f, 0.65f), "groves along the houses and the stream, with gaps");
        }
    }
}
