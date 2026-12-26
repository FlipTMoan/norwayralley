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
    /// The bundle's coarse terrain (Rally.Geo.GtdmCell, BundleDem) against fixtures written by the baker's own encoder
    /// (Fixtures/Dem/make_fixtures.py: bake/bake_terrain.py): the decoder gives what bake_terrain.decode gives, the surface is
    /// continuous across cells, tile edges agree (generated detail included), sea is 0, and what the bundle cannot answer goes to
    /// the inner source (Kartverket's WCS in the game).
    /// </summary>
    public class BundleDemTests : NoSyncContext
    {
        static string Dir => Path.Combine(Application.dataPath, "_Rally/Tests/EditMode/Geo/Fixtures/Dem");
        static string Data => Path.Combine(Dir, "data");
        const double CellEdgeE = 11 * 8192;   // 90112: the edge between cells 10_840 and 11_840
        const double SouthN = 840 * 8192;     // 6881280
        const float Coarse = 8f;              // TileScheduler.CoarseCell

        /// <summary>Answers every ask with a flat 42 m grid and counts the asks.</summary>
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

        static Bounds25833 Tile(double e, double n, double size = 2048) => new Bounds25833(e, n, e + size, n + size);

        static float[] Fetch(IDemSource dem, Bounds25833 b, float cellM = Coarse)
        {
            using (var g = dem.Fetch(b, cellM, CancellationToken.None).Sync())
                return g.Heights.ToArray();
        }

        /// <summary>The fixture's surface (make_fixtures.py surface()).</summary>
        static double Surface(double e, double n)
        {
            if (n < 6881600) return 0;
            return 300 + 120 * Math.Sin(e / 1700.0) * Math.Cos(n / 2300.0) + 400 / (1 + Math.Exp(-(e - 90500) / 120.0));
        }

        [Test]
        public void APausedElevationServiceNeverHoldsBackTheBundlesOwnGround()
        {
            // 2026-12-22: Kartverket answered HTTP 500 and the start hung for two minutes with every coarse tile's cells in.
            double paused = 60000;
            var service = new FakeDem();
            var dem = new BundleDem(BundleSource.InDirectory(Data), new PausedDem(service, () => paused));
            Assert.AreEqual(257 * 257, Fetch(dem, Tile(CellEdgeE, SouthN + 2048)).Length, "the coarse ground comes at once");
            Assert.AreEqual(0, service.Calls);
            using (var stop = new CancellationTokenSource())
            {
                var fine = dem.Fetch(Tile(CellEdgeE, SouthN + 2048, 256), 1f, stop.Token);
                Assert.IsFalse(fine.IsCompleted, "a 1 m tile waits for the service");
                Assert.AreEqual(0, service.Calls, "which is not asked meanwhile");
                stop.Cancel();
            }
            paused = 0;
            Assert.AreEqual(42f, Fetch(dem, Tile(CellEdgeE, SouthN + 2048, 256), 1f)[0], "asked again after the pause");
        }

        [Test]
        public void DecoderMatchesBakeTerrainPy()
        {
            var expected = Json.ParseObject(File.ReadAllText(Path.Combine(Dir, "expected.json")));
            int checkedSamples = 0;
            foreach (var kv in expected)
            {
                var cell = new GtdmCell(File.ReadAllBytes(Path.Combine(Data, "dem", kv.Key + ".gtdm")));
                Assert.AreEqual(401, cell.N);
                Assert.AreEqual(20.48f, cell.Spacing);
                foreach (var o in (List<object>)kv.Value)
                {
                    var s = (List<object>)o;
                    int r = (int)(double)s[0], c = (int)(double)s[1];
                    Assert.AreEqual((float)(double)s[2], cell.Heights[r * cell.N + c], 0f, $"{kv.Key} ({r}, {c})");
                    checkedSamples++;
                }
            }
            Assert.AreEqual(20, checkedSamples);
            var west = new GtdmCell(File.ReadAllBytes(Path.Combine(Data, "dem", "10_840.gtdm")));
            var east = new GtdmCell(File.ReadAllBytes(Path.Combine(Data, "dem", "11_840.gtdm")));
            for (int r = 0; r < 401; r++) Assert.AreEqual(west.Heights[r * 401 + 400], east.Heights[r * 401], 0f, "the shared edge, row " + r);
            Assert.Throws<InvalidDataException>(() => new GtdmCell(new byte[] { (byte)'G', (byte)'T', (byte)'N', (byte)'D', 1, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0 }));
        }

        static string V2 => Path.Combine(Dir, "v2");

        [Test]
        public void Version2DecodesToExactlyTheHeightsOfVersion1()
        {
            // make_fixtures.py: the same heights in both versions; a 401² cell, 65² of real steep DTM 10 (negative weights,
            // multi-byte varints) and 4² (planar only).
            foreach (var (name, n) in new[] { ("cell", 401), ("steep", 65), ("tiny", 4) })
            {
                var v1 = new GtdmCell(File.ReadAllBytes(Path.Combine(V2, name + "_v1.gtdm")));
                var v2 = new GtdmCell(File.ReadAllBytes(Path.Combine(V2, name + "_v2.gtdm")));
                Assert.AreEqual(1, v1.Version, name);
                Assert.AreEqual(2, v2.Version, name);
                Assert.AreEqual(n, v2.N, name);
                Assert.AreEqual(v1.Spacing, v2.Spacing, name);
                int differ = 0;
                for (int i = 0; i < v1.Heights.Length; i++) if (v1.Heights[i] != v2.Heights[i]) differ++;
                Assert.AreEqual(0, differ, name + ": samples that differ");
            }
            var steep = new GtdmCell(File.ReadAllBytes(Path.Combine(V2, "steep_v2.gtdm")));
            Assert.AreEqual(1643f, steep.Heights.Max(), "the real crop");
            var bytes = File.ReadAllBytes(Path.Combine(V2, "cell_v2.gtdm"));
            Assert.Throws<InvalidDataException>(() => new GtdmCell(bytes.Take(bytes.Length / 2).ToArray()).Decode(), "truncated");
            var v3 = (byte[])bytes.Clone();
            v3[4] = 3;
            Assert.Throws<InvalidDataException>(() => new GtdmCell(v3).Decode(), "version 3");
        }

        [Test]
        public void DecodeTimeOfVersion1AndVersion2()
        {
            double Ms(string path)
            {
                var b = File.ReadAllBytes(path);
                new GtdmCell(b);   // JIT
                var watch = System.Diagnostics.Stopwatch.StartNew();
                for (int k = 0; k < 10; k++) new GtdmCell(b);
                return watch.Elapsed.TotalMilliseconds / 10;
            }
            double t1 = Ms(Path.Combine(V2, "cell_v1.gtdm")), t2 = Ms(Path.Combine(V2, "cell_v2.gtdm"));
            TestContext.WriteLine($"GTDM decode per 401² cell: v1 {t1:0.0} ms, v2 {t2:0.0} ms (editor, Mono)");
            Debug.Log($"[rally] GTDM decode per 401² cell: v1 {t1:0.0} ms, v2 {t2:0.0} ms (editor, Mono)");
            Assert.Less(t2, 100, "a v2 cell decodes in milliseconds");
        }

        [Test]
        public void TheSurfaceIsContinuousAcrossACellEdgeAndFollowsTheBakedHeights()
        {
            var inner = new FakeDem();
            var dem = new BundleDem(BundleSource.InDirectory(Data), inner);
            // A tile across the cell edge (not aligned to the 2048 m grid: any bounds work).
            var b = Tile(CellEdgeE - 1000, SouthN + 3000);
            var h = Fetch(dem, b);
            Assert.AreEqual(0, inner.Calls, "answered from the bundle");
            int n = 257, edgeCol = 125;   // E = 89112 + 125 × 8 = 90112
            Assert.AreEqual(CellEdgeE, b.MinE + edgeCol * 8, 0.0);
            double worst = 0, worstStep = 0, worstStepAtEdge = 0;
            for (int r = 0; r < n; r++)
                for (int c = 0; c < n; c++)
                {
                    double e = b.MinE + c * 8, no = b.MinN + r * 8;
                    worst = Math.Max(worst, Math.Abs(h[r * n + c] - Surface(e, no)));
                    if (c + 1 < n)
                    {
                        double step = Math.Abs(h[r * n + c + 1] - h[r * n + c]);
                        if (c == edgeCol - 1 || c == edgeCol) worstStepAtEdge = Math.Max(worstStepAtEdge, step);
                        else worstStep = Math.Max(worstStep, step);
                    }
                }
            // 0.25 m rounding, the bilinear between 20.48 m samples on the steep face, and the generated detail.
            Assert.Less(worst, 0.25 + 0.6 + BundleDem.MaxAmplitudeM * 1.5, "within the baked surface plus the detail");
            Assert.LessOrEqual(worstStepAtEdge, worstStep, "no step at the cell edge: neighbouring samples there differ no more than elsewhere");
        }

        [Test]
        public void TileEdgesAgreeAndTheDetailIsTheSameOnEveryVisit()
        {
            var bundle = BundleSource.InDirectory(Data);
            var dem = new BundleDem(bundle, new FakeDem());
            // Tiles of the game's 2048 m grid: 43 ends on the cell edge (on the steep face), 44 starts there; 45 above 44.
            var west = Fetch(dem, Tile(43 * 2048, 3361 * 2048));
            var east = Fetch(dem, Tile(44 * 2048, 3361 * 2048));
            var north = Fetch(dem, Tile(44 * 2048, 3362 * 2048));
            int n = 257;
            for (int r = 0; r < n; r++) Assert.AreEqual(west[r * n + n - 1], east[r * n], 0f, "east edge of 43 = west edge of 44, row " + r);
            for (int c = 0; c < n; c++) Assert.AreEqual(east[(n - 1) * n + c], north[c], 0f, "north edge = south edge, column " + c);
            var again = Fetch(new BundleDem(BundleSource.InDirectory(Data), new FakeDem()), Tile(44 * 2048, 3361 * 2048));
            CollectionAssert.AreEqual(east, again, "a second visit (another bundle instance) gives the same heights");
            // A tile offset by 1024 m reads the same world: its samples equal the aligned tiles' where they coincide.
            var offset = Fetch(dem, Tile(43 * 2048 + 1024, 3361 * 2048));
            for (int r = 0; r < n; r++)
                for (int c = 0; c < n; c++)
                {
                    float want = c <= 128 ? west[r * n + c + 128] : east[r * n + c - 128];
                    Assert.AreEqual(want, offset[r * n + c], 0f, $"({r}, {c})");
                }
        }

        [Test]
        public void TheDetailFollowsTheSlopeAndLeavesSeaAndFlatGroundAlone()
        {
            Assert.AreEqual(0f, BundleDem.Detail(90000, 6885000, 0f, 1f), "sea");
            Assert.AreEqual(0f, BundleDem.Detail(90000, 6885000, 0.5f, 1f), "at the sea level limit");
            Assert.AreEqual(0f, BundleDem.Detail(90000, 6885000, 300f, 0.01f), "flat");
            double sumSteep = 0, sumGentle = 0, most = 0;
            int count = 0;
            for (int k = 0; k < 4000; k++)
            {
                double e = 300000 + k * 3.7, no = 6900000 + (k % 61) * 5.3;
                float steep = BundleDem.Detail(e, no, 300f, 0.7f), gentle = BundleDem.Detail(e, no, 300f, 0.15f);
                Assert.AreEqual(steep, BundleDem.Detail(e, no, 300f, 0.7f), "deterministic");
                sumSteep += steep * steep; sumGentle += gentle * gentle; most = Math.Max(most, Math.Abs(BundleDem.Detail(e, no, 300f, 1.5f)));
                count++;
                // Continuous in the world: 1 cm further changes it by far less than its size.
                Assert.Less(Math.Abs(BundleDem.Detail(e + 0.01, no, 300f, 0.7f) - steep), 0.02, "continuous");
            }
            double rmsSteep = Math.Sqrt(sumSteep / count), rmsGentle = Math.Sqrt(sumGentle / count);
            Assert.Greater(rmsSteep, 0.25, "visible on steep ground");
            Assert.Less(rmsSteep, BundleDem.MaxAmplitudeM, "subtle");
            Assert.Less(rmsGentle, rmsSteep * 0.3, "gentle slopes get much less");
            Assert.Less(most, 2.5, "never more than about twice the amplitude, ridged included");
        }

        [Test]
        public void ASeaCellIsZero()
        {
            var inner = new FakeDem();
            var dem = new BundleDem(BundleSource.InDirectory(Data), inner);
            // Cell 10_839 is covered without a terrain file; the tile on its north edge also reads 10_840 (0 along that edge) for the slope.
            foreach (var b in new[] { Tile(10 * 8192 + 2048, 839 * 8192 + 2048), Tile(10 * 8192, 839 * 8192 + 6144) })
            {
                var h = Fetch(dem, b);
                foreach (var v in h) Assert.AreEqual(0f, v);
            }
            Assert.AreEqual(0, inner.Calls);
        }

        [Test]
        public void WhatTheBundleCannotAnswerGoesToTheInnerSource()
        {
            var inner = new FakeDem();
            var dem = new BundleDem(BundleSource.InDirectory(Data), inner);
            Assert.AreEqual(42f, Fetch(dem, Tile(20 * 8192, 840 * 8192))[0], "abroad");
            Assert.AreEqual(1, inner.Calls);
            inner.Calls = 0;
            Fetch(dem, Tile(10 * 8192 - 1024, 840 * 8192 + 2048));
            Assert.AreEqual(1, inner.Calls, "a tile half in cell 9_840 (abroad)");
            inner.Calls = 0;
            Assert.AreEqual(42f, Fetch(dem, Tile(12 * 8192 + 2048, 840 * 8192 + 2048))[0], "a cell with map data but no terrain file is land not baked yet, not sea");
            Assert.AreEqual(1, inner.Calls);
            // A tile ending on the edge to that unbaked cell is still the bundle's: its edge samples are in the baked cell too.
            var edge = Fetch(dem, Tile(11 * 8192 + 6144, 840 * 8192 + 2048));
            Assert.AreEqual(1, inner.Calls, "the tile on the edge to an unbaked cell comes from the bundle");
            for (int r = 0; r < 257; r++)
                Assert.AreEqual(Surface(12 * 8192, 840 * 8192 + 2048 + r * 8), edge[r * 257 + 256], 0.25 + BundleDem.MaxAmplitudeM * 1.5, "edge column, row " + r);
            Assert.AreEqual(42f, Fetch(dem, Tile(10 * 8192 + 4096, 840 * 8192 + 4096, 256), 1f)[0], "1 m tiles stay on the inner source");
            Assert.AreEqual(2, inner.Calls);
            var none = new BundleDem(BundleSource.InDirectory(Path.Combine(Dir, "no-such-dir")), inner);
            Assert.AreEqual(42f, Fetch(none, Tile(10 * 8192, 840 * 8192))[0], "no manifest");
            Assert.AreEqual(3, inner.Calls);
            Assert.AreEqual(42f, Fetch(new BundleDem(null, inner), Tile(10 * 8192, 840 * 8192))[0], "no bundle");
            Assert.AreEqual(4, inner.Calls);
        }

        [Test]
        public void ACoarseTileFromTheBundleIsQuick()
        {
            var dem = new BundleDem(BundleSource.InDirectory(Data), new FakeDem());
            Fetch(dem, Tile(42 * 2048, 3361 * 2048));   // the cell decoded once, as in the game
            var watch = System.Diagnostics.Stopwatch.StartNew();
            for (int k = 0; k < 4; k++) Fetch(dem, Tile((40 + k) * 2048, 3362 * 2048));
            double ms = watch.Elapsed.TotalMilliseconds / 4;
            TestContext.WriteLine($"coarse tile from the bundle: {ms:0.0} ms (editor, Mono)");
            Debug.Log($"[rally] bundle dem: {ms:0.0} ms per 257² coarse tile (editor, Mono)");
            Assert.Less(ms, 500, "a coarse tile is milliseconds, not the WCS's tens of seconds");
        }
    }
}
