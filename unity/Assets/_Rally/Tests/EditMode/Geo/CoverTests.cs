using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using Rally.Core;
using Rally.Gameplay;
using Rally.Geo;
using Rally.World;
using Unity.Collections;
using Unity.Jobs;
using UnityEngine;
using TreeInstance = Rally.World.TreeInstance;

namespace Rally.Tests.Geo
{
    /// <summary>
    /// The bundle's forest (bake/bake_cover.py, Rally.Geo.CoverCell, Sr16Source) against a real bake (Fixtures/Cover/make_fixtures.py): the decoder
    /// gives the baker's bytes, they are the forest NIBIO's WMS answers, and NIBIO is asked only where the bundle has none.
    /// </summary>
    public class CoverTests : NoSyncContext
    {
        static string Dir => Path.Combine(Application.dataPath, "_Rally/Tests/EditMode/Geo/Fixtures/Cover");
        static string Data => Path.Combine(Dir, "data");

        /// <summary>NIBIO through the cache's door: answers with the kept pictures, or is down; counts the asks.</summary>
        sealed class FakeNibio : IGeoCache
        {
            public int Asks;
            public (int i, int j)? Tile;
            public Task<byte[]> Fetch(string key, Func<Task<byte[]>> fetcher, string kind, bool isText = false)
            {
                Assert.AreEqual("sr16", kind);
                Asks++;
                if (Tile == null) return Task.FromException<byte[]>(new Exception("NIBIO is down"));
                string layer = key.Contains("SRRTRESLAG") ? "SRRTRESLAG" : "SRRKRONEDEK";
                return Task.FromResult(File.ReadAllBytes(Path.Combine(Dir, "wms", $"{Tile.Value.i}_{Tile.Value.j}_{layer}.png")));
            }
            public Task<CacheStats> Stats() => throw new NotSupportedException();
            public Task Clear() => throw new NotSupportedException();
            public long Budget => 0;
        }

        [SetUp] public void NoFrame() => WorkBudget.Reset();

        static Bounds25833 Tile(int i, int j) => new TileKey(TileKind.Coarse, i, j).Bounds;

        static CoverRaster Baked(int i, int j)
        {
            var nibio = new FakeNibio();
            var r = new Sr16Source(nibio) { Bundle = BundleSource.InDirectory(Data) }.FetchCover(Tile(i, j), CancellationToken.None).Sync();
            Assert.AreEqual(0, nibio.Asks, $"{i}_{j} comes from the bundle, with NIBIO down");
            Assert.AreEqual((128, 128), (r.Width, r.Height));
            Assert.AreEqual(16.0, r.CellE);
            return r;
        }

        static string Sha1(byte[] b) { using (var h = SHA1.Create()) return string.Concat(h.ComputeHash(b).Select(x => x.ToString("x2"))); }

        [Test]
        public void EveryTileIsTheBakers()
        {
            var expected = Json.ParseObject(File.ReadAllText(Path.Combine(Dir, "expected.json")));
            Assert.GreaterOrEqual(expected.Count, 48);
            foreach (var kv in expected)
            {
                var ij = kv.Key.Split('_');
                var r = Baked(int.Parse(ij[0]), int.Parse(ij[1]));
                var want = (List<object>)kv.Value;
                Assert.AreEqual(want[0], Sha1(r.Trees), kv.Key + " species");
                Assert.AreEqual(want[1], Sha1(r.Crown), kv.Key + " crown");
                Assert.AreEqual(want[2], Sha1(r.TreeHeight ?? new byte[128 * 128]), kv.Key + " height");
            }
        }

        [TestCase(82, 3322)]
        [TestCase(86, 3324)]
        [TestCase(60, 3388)]
        [TestCase(6, 3244)]
        public void TheForestIsTheOneNibioAnswers(int i, int j)
        {
            var nibio = new FakeNibio { Tile = (i, j) };
            var live = new Sr16Source(nibio).FetchCover(Tile(i, j), CancellationToken.None).Sync();
            Assert.AreEqual(2, nibio.Asks);
            var baked = Baked(i, j);
            int same = 0, woodedLive = 0, woodedBaked = 0; double crownLive = 0, crownBaked = 0;
            for (int k = 0; k < live.Trees.Length; k++)
            {
                if (live.Trees[k] == baked.Trees[k]) same++;
                if (live.Trees[k] > 0) woodedLive++;
                if (baked.Trees[k] > 0) woodedBaked++;
                crownLive += live.Crown[k]; crownBaked += baked.Crown[k];
            }
            Assert.Greater(woodedLive, 500, "a tile with forest");
            Assert.Greater(same / (double)live.Trees.Length, 0.92, "pixels with the same species, or none");
            Assert.AreEqual(1.0, woodedBaked / (double)woodedLive, 0.05, "wooded area");
            Assert.AreEqual(1.0, crownBaked / crownLive, 0.08, "crown cover: as many trees");   // 150 tiles measured: mean 1.007, 90 % within 0.957-1.042, 98 % within 0.93-1.10
        }

        [Test]
        public void NibioIsAskedOnlyWhereTheBundleHasNoCell()
        {
            var nibio = new FakeNibio { Tile = (82, 3322) };
            var source = new Sr16Source(nibio) { Bundle = BundleSource.InDirectory(Data) };
            var sea = source.FetchCover(Tile(-36, 3200), CancellationToken.None).Sync();
            Assert.AreEqual(0, nibio.Asks, "a covered cell without a file has no forest");
            Assert.IsFalse(sea.Trees.Any(t => t != 0) || sea.Crown.Any(c => c != 0));
            Assert.IsNull(source.Baked(Tile(500, 3200)).Sync());
            Assert.IsNotNull(source.FetchCover(Tile(500, 3200), CancellationToken.None).Sync());
            Assert.AreEqual(2, nibio.Asks, "abroad: NIBIO");
            Assert.IsNull(source.Baked(new Bounds25833(82 * 2048 + 16, 3322 * 2048, 83 * 2048 + 16, 3323 * 2048)).Sync(), "not a tile of the game's grid");
            Assert.IsNull(new Sr16Source(nibio).Baked(Tile(82, 3322)).Sync(), "no bundle");
        }

        [Test]
        public void TheWoodsHeightHasNoStepAtATilesEdge()
        {
            CoverRaster west = Baked(82, 3322), east = Baked(83, 3322);
            double Step(byte[] a, int ca, byte[] b, int cb)
            {
                double sum = 0; int n = 0;
                for (int r = 0; r < 128; r++)
                {
                    int p = a[r * 128 + ca], q = b[r * 128 + cb];
                    if (p > 0 && q > 0) { sum += Math.Abs(p - q) * 0.25; n++; }
                }
                Assert.Greater(n, 20);
                return sum / n;
            }
            double inside = 0;
            for (int c = 100; c < 120; c++) inside += Step(west.TreeHeight, c, west.TreeHeight, c + 1) / 20;
            Assert.Less(Step(west.TreeHeight, 127, east.TreeHeight, 0), 2 * inside + 0.25);
            Assert.Greater(west.TreeHeight.Max(), 60, "over 15 m somewhere");
        }

        [Test]
        public void TheTreesAreAsTallAsTheWoodAndEachItsOwnHeight()
        {
            const int res = 32, n = 65;
            var raster = new CoverRaster(res, res, new Bounds25833(0, 6800000, 512, 6800512)) { TreeHeight = new byte[res * res] };
            for (int k = 0; k < res * res; k++) { raster.Trees[k] = (byte)Species.Spruce; raster.Crown[k] = 217; raster.TreeHeight[k] = (byte)(k % res < 16 ? 4 * 5 : 4 * 20); }
            using var grid = new HeightGrid(n, 8f, new Utm33(0, 6800000));
            for (int k = 0; k < n * n; k++) grid.Heights[k] = 200f;
            NativeArray<Color32> Colors() => new NativeArray<Color32>(res * res, Allocator.TempJob);
            NativeArray<Color32> splat = Colors(), splat2 = Colors(), cover = Colors();
            var mask = new NativeArray<byte>(n * n, Allocator.TempJob);
            var trees = new NativeArray<TreeInstance>(8192, Allocator.TempJob);
            var count = new NativeArray<int>(1, Allocator.TempJob);
            try
            {
                LandcoverSplat.Build(raster, null, grid, 61, res, splat, splat2, cover);
                new ScatterJob
                {
                    Res = res, N = n, Capacity = trees.Length, CellM = 8f, CoverCell = 16f, Density = 1f, Scale = 1f, TreeLine = 1100f, SnowLine = 2200f,
                    Seed = 3, Cover = cover, Heights = grid.Heights, Mask = mask, Out = trees, Count = count,
                }.Run();
                List<double> young = new List<double>(), old = new List<double>();
                for (int k = 0; k < count[0]; k++)
                    if (trees[k].Species == VegetationSetSO.Spruce) (trees[k].Pos.x < 256 ? young : old).Add(trees[k].Scale * ScatterJob.ProtoHeight[trees[k].Species]);
                Assert.Greater(young.Count, 300); Assert.Greater(old.Count, 300);
                Assert.AreEqual(5 * 0.89, young.Average(), 0.4, "a young plantation, metres: the map has the top height, the mean tree is lower");
                Assert.AreEqual(20 * 0.89, old.Average(), 1.0, "an old forest, metres");
                Assert.That(old.Min(), Is.InRange(20 * 0.3 - 0.1, 20 * 0.4), "young trees among the old");
                Assert.That(old.Max(), Is.InRange(20 * 1.25, 20.25 * 1.35 + 0.1), "the tallest (heights come in 0.75 m steps: 20.25)");
            }
            finally { splat.Dispose(); splat2.Dispose(); cover.Dispose(); mask.Dispose(); trees.Dispose(); count.Dispose(); }
        }

        [Test]
        public void ADamagedFileIsRefusedOrReadWithoutAnException()
        {
            var good = File.ReadAllBytes(Directory.GetFiles(Path.Combine(Data, "cover"), "*.gtcv")[0]);
            Assert.Throws<InvalidDataException>(() => new CoverCell(good.Take(good.Length - 1).ToArray()));
            Assert.Throws<InvalidDataException>(() => new CoverCell(good.Take(20).ToArray()));
            Assert.Throws<InvalidDataException>(() => new CoverCell(new byte[] { 1, 2, 3 }));
            var rng = new System.Random(5);
            for (int n = 0; n < 20; n++)
            {
                var bad = (byte[])good.Clone();
                for (int k = 40; k < bad.Length; k++) if (rng.Next(20) == 0) bad[k] = (byte)rng.Next(256);
                var cell = new CoverCell(bad);
                for (int t = 0; t < 16; t++) cell.Read(t % 4, t / 4, new CoverRaster(128, 128, Tile(0, 0)));
            }
        }

        [Test]
        public void ThePauseOfNibioDoesNotHoldBackTheBakedForest()
        {
            var tile = new TileKey(TileKind.Coarse, 82, 3322);
            var nibio = new FakeNibio();
            var source = new Sr16Source(nibio) { Bundle = BundleSource.InDirectory(Data) };
            var fetch = new OverlayFetch
            {
                Roads = (b, c) => Task.FromResult(new RoadGraphData()), Features = (b, c) => Task.FromResult(new Features()),
                Cover = source.FetchCover, BakedCover = source.Baked,
            };
            fetch.Breakers.Sr16.Trip();
            var d = new TileOverlay();
            fetch.Fetch(tile, d, () => true, _ => { }, CancellationToken.None).Sync();
            Assert.IsNotNull(d.Cover);
            Assert.AreEqual(0, nibio.Asks);
        }
    }
}
