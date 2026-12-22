using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using Rally.Core;
using Rally.Geo;
using UnityEngine;

namespace Rally.Tests.Geo
{
    /// <summary>
    /// The bundle's fine ground (bake/bake_fine.py, Rally.Geo.FineBlock, BundleDem) against a real bake (Fixtures/Fine/make_fixtures.py): the
    /// decoder gives the baker's heights, they follow Kartverket's 1 m model, neighbouring tiles meet, and what is not baked goes to
    /// Kartverket while what is baked never waits for it.
    /// </summary>
    public class FineGroundTests : NoSyncContext
    {
        static string Dir => Path.Combine(Application.dataPath, "_Rally/Tests/EditMode/Geo/Fixtures/Fine");
        static string Data => Path.Combine(Dir, "data");
        const int N = 257;

        /// <summary>Kartverket: answers every ask with a flat 42 m grid and counts the asks.</summary>
        sealed class FakeDem : IDemSource
        {
            public int Calls;
            public Task<HeightGrid> Fetch(Bounds25833 b, float cellM, CancellationToken ct, ProgressCallback progress = null)
            {
                Calls++;
                int n = (int)Math.Round(b.Width / cellM) + 1;
                var g = new HeightGrid(n, cellM, b.Min);
                for (int i = 0; i < n * n; i++) g.Heights[i] = 42f;
                return Task.FromResult(g);
            }
        }

        [SetUp] public void NoFrame() => WorkBudget.Reset();

        static Bounds25833 Tile(int i, int j) => new Bounds25833(i * 256.0, j * 256.0, (i + 1) * 256.0, (j + 1) * 256.0);

        static float[] Fetch(IDemSource dem, Bounds25833 b, float cellM = 1f)
        {
            using (var g = dem.Fetch(b, cellM, CancellationToken.None).Sync())
                return g.Heights.ToArray();
        }

        static float[] Baked(int i, int j)
        {
            var service = new FakeDem();
            var h = Fetch(new BundleDem(BundleSource.InDirectory(Data), service), Tile(i, j));
            Assert.AreEqual(0, service.Calls, $"{i}_{j} comes from the bundle");
            Assert.AreEqual(N * N, h.Length);
            return h;
        }

        [Test]
        public void DecoderMatchesBakeFinePy()
        {
            var expected = Json.ParseObject(File.ReadAllText(Path.Combine(Dir, "expected.json")));
            Assert.AreEqual(6, expected.Count);
            foreach (var kv in expected)
            {
                var ij = kv.Key.Split('_');
                var h = Baked(int.Parse(ij[0]), int.Parse(ij[1]));
                foreach (var o in (List<object>)kv.Value)
                {
                    var s = (List<object>)o;
                    int r = (int)(double)s[0], c = (int)(double)s[1];
                    Assert.AreEqual((float)(double)s[2], h[r * N + c], 0.0005f, $"{kv.Key} ({r}, {c})");
                }
            }
        }

        [TestCase("kj", 1025, 25975, 0.12, 0.08)]
        [TestCase("gei", 367, 26993, 0.50, 0.20)]
        public void TheGroundFollowsTheOneMetreModel(string name, int i, int j, double rms, double rmsGentle)
        {
            var truth = new GtdmCell(File.ReadAllBytes(Path.Combine(Dir, $"truth_{name}.gtdm")));
            Assert.AreEqual(N, truth.N);
            var h = Baked(i, j);
            var t = truth.Heights;
            double sum = 0, gentle = 0; int gentleCount = 0;
            for (int r = 1; r < N - 1; r++)
                for (int c = 1; c < N - 1; c++)
                {
                    int k = r * N + c;
                    double d = h[k] - t[k], gx = (t[k + 1] - t[k - 1]) / 2, gy = (t[k + N] - t[k - N]) / 2;
                    sum += d * d;
                    if (gx * gx + gy * gy < 0.04) { gentle += d * d; gentleCount++; }
                }
            Assert.Less(Math.Sqrt(sum / ((N - 2) * (N - 2))), rms, "the whole tile");
            Assert.Less(Math.Sqrt(gentle / gentleCount), rmsGentle, "slopes under 20 % (roads, verges, yards)");
        }

        [Test]
        public void NeighbouringTilesHaveTheSameEdgeExactly()
        {
            foreach (var (i, j) in new[] { (1024, 25974), (366, 26992) })   // the south-west corner of the three tiles
            {
                float[] nw = Baked(i, j + 1), ne = Baked(i + 1, j + 1), se = Baked(i + 1, j);
                for (int k = 0; k < N; k++)
                {
                    Assert.AreEqual(nw[k * N + N - 1], ne[k * N], 0f, $"at {i}_{j}, east edge, {k}");
                    Assert.AreEqual(ne[k], se[(N - 1) * N + k], 0f, $"at {i}_{j}, north edge, {k}");
                }
            }
        }

        [Test]
        public void WhatIsNotBakedGoesToKartverket()
        {
            var service = new FakeDem();
            var dem = new BundleDem(BundleSource.InDirectory(Data), service);
            int calls = 0;
            void Asked(Bounds25833 b, float cell, string why)
            {
                Assert.AreEqual(42f, Fetch(dem, b, cell)[0], why);
                Assert.AreEqual(++calls, service.Calls, why);
            }
            Asked(Tile(1026, 25975), 1f, "a tile the block does not have");
            Asked(Tile(1100, 25975), 1f, "a block the bundle does not have");
            Asked(Tile(-5, 25975), 1f, "west of the zone's origin");
            Asked(new Bounds25833(1025 * 256 + 1, 25975 * 256, 1026 * 256 + 1, 25976 * 256), 1f, "not a tile of the game's grid");
            Asked(Tile(1025, 25975), 2f, "another cell size");
            Assert.IsFalse(dem.HasFine(Tile(1026, 25975)).Sync());
            Assert.IsTrue(dem.HasFine(Tile(1025, 25975)).Sync());
            Assert.AreEqual(42f, Fetch(new BundleDem(null, service), Tile(1025, 25975))[0], "no bundle");
            Assert.IsNull(BundleSource.InDirectory(Data).DemCell(128, 3246).Sync(), "a block's key is not a covered 8 km cell");
        }

        [Test]
        public void ADamagedBlockGoesToKartverket()
        {
            string tmp = Path.Combine(Path.GetTempPath(), "rally-fine-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Path.Combine(tmp, "fine"));
            try
            {
                File.Copy(Path.Combine(Data, "manifest.json"), Path.Combine(tmp, "manifest.json"));
                var good = File.ReadAllBytes(Path.Combine(Data, "fine", "128_3246.gtfn"));
                File.WriteAllBytes(Path.Combine(tmp, "fine", "128_3246.gtfn"), good.Take(good.Length / 2).ToArray());
                var service = new FakeDem();
                var dem = new BundleDem(BundleSource.InDirectory(tmp), service);
                Assert.AreEqual(42f, Fetch(dem, Tile(1025, 25975))[0], "a cut file");
                Assert.AreEqual(42f, Fetch(dem, Tile(367, 26993))[0], "a file that is not there");
                Assert.AreEqual(2, service.Calls);
            }
            finally { Directory.Delete(tmp, true); }
            Assert.Throws<InvalidDataException>(() => new FineBlock(null));
            Assert.Throws<InvalidDataException>(() => new FineBlock(new byte[40]));
            var junk = new byte[600];   // damaged tiles end in some height, never in an exception or an endless loop
            for (int seed = 0; seed < 40; seed++)
            {
                new System.Random(seed).NextBytes(junk);
                Assert.AreEqual(129 * 129, AdaptiveGround.Decode(junk, 0, junk.Length, 129, 64, 16).Length);
            }
            Assert.IsTrue(AdaptiveGround.Decode(junk, 0, 0, 129, 64, 16).All(h => h == 0), "no bytes: sea");
        }

        [Test]
        public void AnOutageAtKartverketDoesNotMatterInsideTheBakedArea()
        {
            var service = new FakeDem();
            var dem = new BundleDem(BundleSource.InDirectory(Data), new PausedDem(service, () => 60000));
            Assert.AreNotEqual(42f, Fetch(dem, Tile(1025, 25975))[0], "baked: at once");
            using (var stop = new CancellationTokenSource())
            {
                var waiting = dem.Fetch(Tile(1026, 25975), 1f, stop.Token);
                Assert.IsFalse(waiting.IsCompleted, "not baked: waits for the service");
                stop.Cancel();
            }
            Assert.AreEqual(0, service.Calls);
        }

        [Test]
        public void ATileIsDecodedInMilliseconds()
        {
            var dem = new BundleDem(BundleSource.InDirectory(Data), new FakeDem());
            Fetch(dem, Tile(367, 26993));
            var watch = System.Diagnostics.Stopwatch.StartNew();
            for (int k = 0; k < 10; k++) Fetch(dem, Tile(367, 26993));
            double ms = watch.Elapsed.TotalMilliseconds / 10;
            Debug.Log($"[rally] fine tile from the bundle: {ms:0.0} ms (editor, Mono)");
            Assert.Less(ms, 100);
        }
    }
}
