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

        [Test]
        public void WithComputeTheCarveHasItsBaseTexture()
        {
            if (!SystemInfo.supportsComputeShaders || SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) Assert.Ignore("no compute here (-nographics)");
            var atlas = new TileAtlas(TileScheduler.Samples, 1, 0, true);
            try { Assert.IsNotNull(atlas.Base); } finally { atlas.Dispose(); }
        }
    }
}
