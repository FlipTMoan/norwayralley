using NUnit.Framework;
using Rally.Core;
using Rally.World;
using Unity.Collections;
using UnityEngine;

namespace Rally.Tests.World
{
    /// <summary>The uncarved heights are a texture only where Carve.compute reads them: on WebGL 2 the set was uploaded and never read, 10.6 MB on a phone (2026-12-28).</summary>
    public class HeightTexturesTests
    {
        [Test]
        public void WithoutComputeThereIsNoBaseTexture_AndTilesStillGetTheirHeights()
        {
            var atlas = new TileAtlas(TileScheduler.Samples, 2, 0, false);
            var tile = new TerrainTile(new TileKey(TileKind.Coarse, 2, 3), atlas); var baked = new TerrainTile(new TileKey(TileKind.Coarse, 3, 3), atlas);
            var dtm = new NativeArray<float>(atlas.N * atlas.N, Allocator.Temp);
            try
            {
                Assert.IsNull(atlas.Base);
                for (int i = 0; i < dtm.Length; i++) dtm[i] = 100 + i % 97;
                tile.SetBase(dtm);
                Assert.IsTrue(tile.HasHeights);
                Assert.AreEqual(dtm[1234], tile.Base[1234], "the processor's own copy, which the carve reads");
                Assert.AreEqual(dtm[1234], tile.Grid.Heights[1234]);
                dtm.CopyTo(baked.Base); dtm.CopyTo(baked.Grid.Heights); baked.SetBaked();   // a baked tile
                Assert.IsTrue(baked.HasHeights && baked.CpuInSync);
                bool back = false; baked.SyncCpu(_ => back = true);
                Assert.IsTrue(back, "nothing to read back: the processor carved it");
            }
            finally { dtm.Dispose(); tile.Dispose(); baked.Dispose(); atlas.Dispose(); }
        }

        /// <summary>
        /// The same ground from the graphics card's carve (Carve.compute: computers) as from the processor's (CarveJob: phones, tests, surveys), with every kind of line: roads with a bank, beds, kerbs, houses, streams,
        /// decks and tubes, more than one dispatch takes. Needs a graphics card: run the tests without -nographics.
        /// </summary>
        [Test]
        public void TheGraphicsCardsCarveIsTheProcessors([Values(TileKind.Coarse, TileKind.Fine)] TileKind kind)
        {
            if (!SystemInfo.supportsComputeShaders || SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) Assert.Ignore("no compute here (-nographics)");
            var shader = UnityEditor.AssetDatabase.LoadAssetAtPath<ComputeShader>("Assets/_Rally/Runtime/World/Carve.compute"); Assert.IsNotNull(shader);
            var key = new TileKey(kind, 2, 3); var atlas = new TileAtlas(TileScheduler.Samples, 1, 0, true); var tile = new TerrainTile(key, atlas); int n = atlas.N; var gpu = new ComputeCarver(shader); var cpu = new CpuCarver();
            var dtm = new NativeArray<float>(n * n, Allocator.Temp); var mine = new NativeArray<float>(n * n, Allocator.TempJob); var mask = new NativeArray<byte>(n * n, Allocator.TempJob); var segs = new NativeArray<CarveSegment>(2400, Allocator.TempJob);
            try
            {
                float Ground(float x, float y) => 100 + 12 * Mathf.Sin(x * 0.013f) + 9 * Mathf.Cos(y * 0.017f);
                for (int j = 0; j < n; j++) for (int i = 0; i < n; i++) dtm[j * n + i] = Ground(i * key.CellM, j * key.CellM);
                tile.SetBase(dtm); var rnd = new Unity.Mathematics.Random(7); float size = key.SizeM; bool fit = kind == TileKind.Coarse;
                for (int k = 0; k < segs.Length; k++)
                {
                    var a = rnd.NextFloat2(-20, size + 20); var b = a + rnd.NextFloat2Direction() * rnd.NextFloat(4, 30); float ya = Ground(a.x, a.y) + rnd.NextFloat(-7, 5), yb = ya + rnd.NextFloat(-1, 1); int what = k < 1700 ? k % 3 : k < 2200 ? 3 : k < 2300 ? 4 : 5;   // in the order of TileWorld.CollectSegments
                    segs[k] = what switch
                    {
                        0 => new CarveSegment { A = a, B = b, Ha = ya, Hb = yb, HalfWidth = 5, Shoulder = 3, Flags = RoadBody.Body | (k % 2 == 0 ? RoadBody.Ditches : 0u), BankA = 0.04f, BankB = -0.02f, CrossHalf = 5 },
                        1 => new CarveSegment { A = a, B = b, Ha = ya, Hb = yb, HalfWidth = 2.7f, Shoulder = 8, Flags = CarveSegment.Path | (fit ? CarveSegment.Fit : 0u) },
                        2 => new CarveSegment { A = a, B = b, Ha = ya, Hb = yb, HalfWidth = 7, Shoulder = 8, Flags = CarveSegment.Kerb },
                        3 => Buildings.PadOf(a, Unity.Mathematics.math.normalize(b - a), rnd.NextFloat(6, 60), rnd.NextFloat(5, 20), ya),
                        4 => new CarveSegment { A = a, B = b, HalfWidth = 3, Flags = RoadBody.Stream },
                        _ => new CarveSegment { A = a, B = b, Ha = ya, Hb = yb, HalfWidth = 5, Shoulder = RoadConstants.MaxEarthwork, Flags = k % 2 == 0 ? CarveSegment.DeckOnly : CarveSegment.TunnelOnly },
                    };
                }
                CpuCarver.CarveRows(tile, segs, segs.Length, 0, n, mine, mask);
                gpu.Carve(tile, segs, segs.Length);
                var h = UnityEngine.Rendering.AsyncGPUReadback.Request(atlas.Heights, 0, 0, n, 0, n, tile.Slice, 1, TextureFormat.RFloat); h.WaitForCompletion(); Assert.IsFalse(h.hasError); var card = h.GetData<float>(0);
                int off = 0, cut = 0; float worst = 0; int at = 0; for (int i = 0; i < n * n; i++) { float d = Mathf.Abs(card[i] - mine[i]); if (Mathf.Abs(mine[i] - dtm[i]) > 0.01f) cut++; if (d > 0.02f) off++; if (!(d <= worst)) { worst = d; at = i; } }
                TestContext.WriteLine($"{kind}: {cut} of {n * n} heights cut, {off} differ by more than 2 cm, the worst {worst:0.000} m at {at % n}, {at / n}: {card[at]:0.00} on the card, {mine[at]:0.00} on the processor");
                Assert.Greater(cut, n * n / 20, "the lines cut something"); Assert.LessOrEqual(off, cut / 1000, "the same but where two lines are equally near");
            }
            finally { dtm.Dispose(); mine.Dispose(); mask.Dispose(); segs.Dispose(); gpu.Dispose(); cpu.Dispose(); tile.Dispose(); atlas.Dispose(); }
        }

        [Test]
        public void WithComputeTheCarveHasItsBaseTexture()
        {
            if (!SystemInfo.supportsComputeShaders || SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) Assert.Ignore("no compute here (-nographics)");
            var atlas = new TileAtlas(TileScheduler.Samples, 1, 0, true);
            try { Assert.IsNotNull(atlas.Base); } finally { atlas.Dispose(); }
        }
    }
}
