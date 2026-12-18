using System.Collections.Generic;
using NUnit.Framework;
using Rally.Core;
using Rally.Geo;
using Rally.World;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;
using TreeInstance = Rally.World.TreeInstance;

namespace Rally.Tests.World
{
    /// <summary>Glaciers (OSM natural=glacier) and the baked summer snow line (tasks/plan_20261211_snow_line_glaciers.md).</summary>
    public class GlacierTests
    {
        const int N = 65, Res = 32;                 // 8 m samples, 16 m cover cells, 512 m square
        static readonly Utm33 Origin = new Utm33(100000, 6860000);

        [Test]
        public void OverpassAsksForGlaciersAndReadsThemAsAreas()
        {
            var q = OverpassQuery.Build(new LatLonBounds(61.6, 7.0, 61.62, 7.04));
            StringAssert.Contains("|glacier)$\"]", q, "glacier ways");
            StringAssert.Contains("relation[\"natural\"~\"^(water|glacier)$\"][\"type\"=\"multipolygon\"]", q, "glacier relations (under the lake outline limit)");
            const string p = "{\"lat\":61.60,\"lon\":7.00},{\"lat\":61.60,\"lon\":7.01},{\"lat\":61.61,\"lon\":7.01},{\"lat\":61.60,\"lon\":7.00}";
            string json = "{\"elements\":["
                + "{\"type\":\"way\",\"id\":1,\"tags\":{\"natural\":\"glacier\",\"name\":\"Bergsetbreen\"},\"geometry\":[" + p + "]},"
                + "{\"type\":\"relation\",\"id\":2,\"tags\":{\"natural\":\"glacier\",\"glacier:type\":\"icefield\",\"type\":\"multipolygon\"},\"members\":["
                + "{\"type\":\"way\",\"role\":\"outer\",\"geometry\":[" + p + "]}]}]}";
            var areas = OverpassSource.Parse(Json.ParseObject(json).Arr("elements")).Features.Areas;
            Assert.AreEqual(2, areas.Count);
            foreach (var a in areas) Assert.AreEqual("glacier", a.Kind);
        }

        sealed class Tile : System.IDisposable
        {
            public HeightGrid Grid;
            public NativeArray<Color32> Splat, Splat2, Cover;
            public void Dispose() { Grid.Dispose(); Splat.Dispose(); Splat2.Dispose(); Cover.Dispose(); }
            public Color32 At(NativeArray<Color32> a, int i) => a[(Res / 2) * Res + i];
        }

        /// <summary>The west half a glacier over SR16 spruce, the east half open ground, all at <paramref name="height"/>.</summary>
        static Tile Build(float height, double lat = 61.6)
        {
            var t = new Tile
            {
                Grid = new HeightGrid(N, 8f, Origin),
                Splat = new NativeArray<Color32>(Res * Res, Allocator.Persistent),
                Splat2 = new NativeArray<Color32>(Res * Res, Allocator.Persistent),
                Cover = new NativeArray<Color32>(Res * Res, Allocator.Persistent),
            };
            for (int i = 0; i < N * N; i++) t.Grid.Heights[i] = height;
            var raster = new CoverRaster(Res, Res, t.Grid.Bounds);
            for (int k = 0; k < Res * Res; k++) { raster.Trees[k] = (byte)Species.Spruce; raster.Crown[k] = 200; }
            var features = new Features();
            var glacier = new Area { Kind = "glacier" };
            glacier.Rings.Add(new List<Utm33> { Origin, Origin + new double2(256, 0), Origin + new double2(256, 512), Origin + new double2(0, 512), Origin });
            features.Areas.Add(glacier);
            LandcoverSplat.Build(raster, features, t.Grid, lat, Res, t.Splat, t.Splat2, t.Cover);
            return t;
        }

        [Test]
        public void AGlacierIsWhiteAllYearAndHasNoTrees()
        {
            using var t = Build(700f);
            var c = LandcoverSplat.Decode(t.At(t.Cover, 4));
            Assert.AreEqual(LandcoverSplat.Glacier, c.cls, "the glacier wins over SR16 forest");
            Assert.AreEqual(0f, c.crown, "no trees on a glacier");
            Assert.GreaterOrEqual(t.At(t.Splat2, 4).b, 250, "the snow layer, baked: white whatever the season");
            Assert.AreEqual(0, t.At(t.Splat, 4).r + t.At(t.Splat, 4).g, "no forest floor under it");
            Assert.AreEqual(0, t.At(t.Splat2, 28).b, "open ground beside it at 700 m: no baked snow");
            Assert.Greater(LandcoverSplat.Decode(t.At(t.Cover, 28)).crown, 0.5f, "and its forest");

            var mask = new NativeArray<byte>(N * N, Allocator.TempJob);
            var output = new NativeArray<TreeInstance>(4096, Allocator.TempJob);
            var count = new NativeArray<int>(1, Allocator.TempJob);
            try
            {
                new ScatterJob
                {
                    Res = Res, N = N, Capacity = output.Length, CellM = 8f, CoverCell = 16f, Density = 1f, Scale = 1f,
                    TreeLine = 1100f, SnowLine = LandcoverSplat.SnowLine(61.6), Seed = 3, Cover = t.Cover, Heights = t.Grid.Heights, Mask = mask, Out = output, Count = count,
                }.Run();
                int west = 0, east = 0;
                for (int i = 0; i < count[0]; i++) { if (output[i].Pos.x < 240f) west++; else if (output[i].Pos.x > 272f) east++; }
                Assert.AreEqual(0, west, "the scatter puts no tree on the glacier");
                Assert.Greater(east, 100, "but fills the forest beside it");
            }
            finally { mask.Dispose(); output.Dispose(); count.Dispose(); }
        }

        [Test]
        public void NoVergePlantsOnAGlacier()
        {
            var s = new VergeSite { Cls = LandcoverSplat.Glacier, Height = 1200, Region = VergeRegion.LowAlpine, MainRoad = true };
            for (int i = 0; i < 2000; i++)
            {
                var g = new int2(i % 97 * 37, i / 97 * 41);
                s.Edge = 1f + (i % 13);
                var q = new float2(g) * 0.8f % 8192f;
                Assert.IsFalse(VergeRules.Herb(s, g, q, out _, out _, out _), "herb");
                Assert.IsFalse(VergeRules.Shrub(s, g, q, out _, out _, out _), "shrub");
                Assert.IsFalse(VergeRules.Floor(s, g, q, 32f, out _, out _, out _), "forest floor");
            }
        }

        [Test]
        public void SnowIsBakedOnlyAboveTheSummerSnowLine()
        {
            Assert.AreEqual(SnowLine.Summer(61.6), LandcoverSplat.SnowLine(61.6), 1e-3f);
            using (var t = Build(2100f)) Assert.AreEqual(0, t.At(t.Splat2, 28).b, "Rondane's tops (2178 m) are not baked white");
            using (var t = Build(2300f)) Assert.Greater(t.At(t.Splat2, 28).b, 200, "Jotunheimen's are");
        }

        [Test]
        public void FarTilesCarryTheGlacierCoverBesideTheHeight()
        {
            var h = new[] { 1200f, float.NaN, 0f };
            var d = FarTerrain.Pack(h, new[] { 1f, 0f, 0.5f });
            Assert.AreEqual(6, d.Length);
            Assert.AreEqual(1200f, Mathf.HalfToFloat(d[0]), 0.5f);
            Assert.AreEqual(1f, Mathf.HalfToFloat(d[1]));
            Assert.AreEqual(FarTerrain.MissingHeight, Mathf.HalfToFloat(d[2]), 1f, "no data");
            Assert.AreEqual(0.5f, Mathf.HalfToFloat(d[5]));
            var none = FarTerrain.Pack(h, null);
            Assert.AreEqual(0f, Mathf.HalfToFloat(none[1]), "a tile without glaciers");
            Assert.AreEqual(0f, Mathf.HalfToFloat(none[5]));
        }

        [Test]
        public void FarLakesGoInTheSameChannelAsMinusWhereNoGlacier()
        {
            var c = Rally.Geo.BundleSource.MergeFarCover(new[] { 0.8f, 0f, 0f }, new[] { 0.5f, 1f, 0f });
            Assert.AreEqual(new[] { 0.8f, -1f, 0f }, c, "glacier wins, water is negative");
            Assert.AreEqual(new[] { 0f, -0.25f }, Rally.Geo.BundleSource.MergeFarCover(null, new[] { 0f, 0.25f }), "a tile with lakes and no glacier");
            Assert.IsNull(Rally.Geo.BundleSource.MergeFarCover(null, null));
            Assert.IsFalse(Rally.Geo.BundleSource.FarWaterOn, "off until bake_farwater.py's data is published");
        }
    }
}
