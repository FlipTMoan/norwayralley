using System.IO;
using System.IO.Compression;
using NUnit.Framework;
using Rally.Geo;
using Rally.World;
using UnityEngine;

namespace Rally.Tests.World
{
    /// <summary>
    /// Tree canopy from Kartverket's surface model (bake_canopy.py, tasks/plan_20261217_building_heights.md §5): the bundle file decodes,
    /// the measured cover drives the crown where the land may hold trees (none under 5 %: clearings, fields stay open), the height
    /// travels in the cover texel's R low bits without changing the species the scatter reads, and unmeasured cells stay as before.
    /// </summary>
    public class CanopyTests
    {
        [Test]
        public void AGtchFileDecodesToItsTwoPlanes()
        {
            int n = 4;
            var planes = new byte[2 * n * n];
            for (int k = 0; k < planes.Length; k++) planes[k] = (byte)(k * 7 % 256);
            var ms = new MemoryStream();
            ms.Write(new byte[] { (byte)'G', (byte)'T', (byte)'C', (byte)'H', 1, 0, (byte)n, 0 }, 0, 8);
            using (var z = new DeflateStream(ms, CompressionMode.Compress, true)) z.Write(planes, 0, planes.Length);
            CollectionAssert.AreEqual(planes, BundleSource.DecodeCanopy(ms.ToArray()));
            Assert.Throws<InvalidDataException>(() => BundleSource.DecodeCanopy(new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 }));
        }

        static (int species, float crown, byte cls, int hcode) Run(byte osmClass, byte cover, byte height, int species = LandcoverSplat.SpeciesNone, float crown = 0.5f)
        {
            byte c = osmClass;
            LandcoverSplat.Canopy(osmClass, cover, height, 0, 3, 4, ref c, ref species, ref crown, out int h);
            return (species, crown, c, h);
        }

        [Test]
        public void MeasuredCoverDrivesTheCrownAndLeavesTreelessClassesAlone()
        {
            var forest = Run(LandcoverSplat.Forest, 2, 80, LandcoverSplat.SpeciesSpruce, 0.55f);
            Assert.AreEqual(0f, forest.crown, "a clearing in an OSM forest: no trees");
            var stand = Run(LandcoverSplat.Forest, 85, 80, LandcoverSplat.SpeciesPine, 0.55f);
            Assert.AreEqual(0.85f, stand.crown, 1e-4f); Assert.AreEqual(LandcoverSplat.SpeciesPine, stand.species, "SR16's species kept");
            Assert.AreEqual(27, stand.hcode, "20 m canopy in 0.75 m steps");
            var park = Run(LandcoverSplat.Pasture, 40, 60);
            Assert.AreEqual(0.4f, park.crown, 1e-4f); Assert.AreNotEqual(LandcoverSplat.SpeciesNone, park.species);
            Assert.AreEqual(LandcoverSplat.Open, park.cls, "grass with trees: open land the scatter plants");
            var open = Run(LandcoverSplat.Open, 50, 40);
            Assert.AreEqual(LandcoverSplat.Forest, open.cls);
            foreach (var treeless in new[] { LandcoverSplat.Field, LandcoverSplat.Water, LandcoverSplat.Built, LandcoverSplat.Rock, LandcoverSplat.Glacier })
            {
                var r = Run(treeless, 90, 80, LandcoverSplat.SpeciesNone, 0f);
                Assert.AreEqual(0f, r.crown); Assert.AreEqual(0, r.hcode); Assert.AreEqual(treeless, r.cls);
            }
            Assert.AreEqual(0, Run(LandcoverSplat.Forest, 60, 0).hcode, "no height: the scatter's own scale");
        }

        [Test]
        public void TheHeightCodeKeepsTheSpeciesTheScatterDecodes()
        {
            for (int sp = 0; sp < 4; sp++)
                for (int h = 0; h < 64; h++)
                    Assert.AreEqual(sp, LandcoverSplat.Decode(new Color32((byte)(sp * 64 + h), 128, 25, 255)).species);
        }
    }
}
