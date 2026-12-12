using System;
using System.IO;
using System.IO.Compression;
using NUnit.Framework;
using Rally.Core;
using Rally.Geo;

namespace Rally.Tests.Geo
{
    /// <summary>
    /// The bundle's far terrain (BundleSource.FarHeights, bake_terrain.py --far): a far tile's keys are 64 km tiles, not 8 km cells,
    /// so they must not count as covered cells; samples in cells outside the bundle (abroad) are NaN, not the bake's 0 (a cliff down
    /// to the border); a covered tile without a file is sea; a bundle without far tiles answers null.
    /// </summary>
    public class FarTileTests : NoSyncContext
    {
        string dir;

        [SetUp] public void Make() { WorkBudget.Reset(); dir = Path.Combine(Path.GetTempPath(), "rally-far-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(Path.Combine(dir, "far")); }
        [TearDown] public void Remove() { try { Directory.Delete(dir, true); } catch (IOException) { } }

        /// <summary>A GTDM version 1 file of n² heights all <paramref name="h"/> (planar residuals: h first, then zeros).</summary>
        static byte[] FlatGtdm(int n, float spacing, short h)
        {
            var body = new byte[n * n * 2];
            body[0] = (byte)(h & 0xFF); body[1] = (byte)(h >> 8);
            using (var ms = new MemoryStream())
            {
                ms.Write(new[] { (byte)'G', (byte)'T', (byte)'D', (byte)'M', (byte)1, (byte)0, (byte)(n & 0xFF), (byte)(n >> 8) }, 0, 8);
                ms.Write(BitConverter.GetBytes(spacing), 0, 4);
                ms.Write(BitConverter.GetBytes(1f), 0, 4);
                using (var z = new DeflateStream(ms, CompressionLevel.Fastest, true)) z.Write(body, 0, body.Length);
                return ms.ToArray();
            }
        }

        void Manifest(string far, string covered) => File.WriteAllText(Path.Combine(dir, "manifest.json"),
            "{\"format\":2,\"cell\":8192,\"built\":\"test\",\"stamps\":{},\"groups\":{\"dem\":{\"layers\":[\"dem\"],\"cells\":[\"1_1\"]}" +
            (far != null ? ",\"far\":{\"layers\":[\"far\"],\"cells\":[" + far + "]}" : "") + "},\"covered\":[" + covered + "]}");

        static int At(int r, int c) => r * BundleSource.FarSamples + c;

        [Test]
        public void SamplesAbroadAreUnknownAndFarKeysAreNotCells()
        {
            // Tile 0_0 holds cells 0..7 × 0..7; only cells 1_1 and 2_1 are in the bundle. The far key "0_0" must not make cell 0_0 covered.
            Manifest("\"0_0\"", "\"1_1\",\"2_1\"");
            File.WriteAllBytes(Path.Combine(dir, "far", "0_0.gtdm"), FlatGtdm(BundleSource.FarSamples, 163.84f, 700));
            var bundle = BundleSource.InDirectory(dir);
            Assert.IsTrue(bundle.HasFar().Sync());
            var h = bundle.FarHeights(0, 0).Sync();
            Assert.AreEqual(BundleSource.FarSamples * BundleSource.FarSamples, h.Length);
            Assert.AreEqual(700f, h[At(75, 75)], "inside cell 1_1 (50 samples per cell)");
            Assert.AreEqual(700f, h[At(75, 125)], "inside cell 2_1");
            Assert.AreEqual(700f, h[At(75, 100)], "the edge shared by two covered cells");
            Assert.IsTrue(float.IsNaN(h[At(25, 25)]), "cell 0_0 is not in the bundle: the far key 0_0 is not a cell");
            Assert.IsTrue(float.IsNaN(h[At(325, 325)]), "abroad");
            Assert.AreEqual(700f, h[At(50, 75)], "an edge sample of a covered cell stays");
        }

        [Test]
        public void ACoveredTileWithoutAFileIsSeaAndNoFarGroupMeansNone()
        {
            Manifest("\"0_0\"", "\"9_9\"");
            var bundle = BundleSource.InDirectory(dir);
            var h = bundle.FarHeights(1, 1).Sync();   // cells 8..15: 9_9 covered, no far file
            Assert.AreEqual(0f, h[At(75, 75)], "covered, no file: sea");
            Assert.IsTrue(float.IsNaN(h[At(325, 325)]), "the rest abroad");

            Manifest(null, "\"1_1\"");
            var none = BundleSource.InDirectory(dir);
            Assert.IsFalse(none.HasFar().Sync());
            Assert.IsNull(none.FarHeights(0, 0).Sync(), "a bundle baked before far/: no far terrain");
        }
    }
}
