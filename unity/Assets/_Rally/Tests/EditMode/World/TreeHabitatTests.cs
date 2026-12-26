using NUnit.Framework;
using Rally.Geo;
using Rally.World;

namespace Rally.Tests.World
{
    /// <summary>Which trees stand where (World/TreeHabitat): places one knows, the limits the sources give (tasks/report_20261226_tree_habitats.md), and that the shares hold together.</summary>
    public class TreeHabitatTests
    {
        const int Deciduous = LandcoverSplat.SpeciesDeciduous, Spruce = LandcoverSplat.SpeciesSpruce, Pine = LandcoverSplat.SpeciesPine;

        static TreeSite At(double lat, double east, float height, BioZone zone, BioSection section, int wood = Deciduous, float moist = 0.1f, float south = 0f)
            => new TreeSite { Wood = wood, Zone = zone, Section = section, Lat = lat, East = east, Height = height, Below = LandcoverSplat.TreeLine(lat) - height, Moist = moist, South = south };

        static readonly TreeSite Grimstad = At(58.34, 135000, 40, BioZone.BN, BioSection.O2), Hamar = At(60.8, 285000, 180, BioZone.SB, BioSection.OC), Bergen = At(60.39, -32000, 60, BioZone.BN, BioSection.O3),
            Lom = At(61.84, 150000, 600, BioZone.MB, BioSection.C1), Tromso = At(69.65, 650000, 60, BioZone.MB, BioSection.O1), Karasjok = At(69.47, 870000, 150, BioZone.NB, BioSection.C1);

        static float[] Shares(in TreeSite s) { var w = new float[TreeHabitat.Kinds]; TreeHabitat.Weights(s, w); return w; }
        static float Share(in TreeSite s, TreeKind k) => Shares(s)[(int)k];

        [Test]
        public void KnownPlacesHaveTheirTrees()
        {
            Assert.Greater(Share(Grimstad, TreeKind.Oak), 0.2f, "oak woods by Grimstad");
            Assert.AreEqual(0f, Share(Bergen, TreeKind.SilverBirch), "no silver birch on the outer west coast");
            Assert.Greater(Share(Hamar, TreeKind.SilverBirch), 0.15f, "silver birch at Hamar");
            Assert.Greater(Share(Bergen, TreeKind.Ash), Share(Hamar, TreeKind.Ash), "ash in the west");
            Assert.Greater(Share(Tromso, TreeKind.DownyBirch), 0.5f, "downy birch at Tromsø");
            foreach (var north in new[] { Tromso, Karasjok, Lom })
                foreach (var k in new[] { TreeKind.Oak, TreeKind.Ash, TreeKind.Maple }) Assert.AreEqual(0f, Share(north, k), $"no {k} there");
            foreach (var s in new[] { Grimstad, Hamar, Bergen, Lom, Tromso }) { Assert.Greater(Share(s, TreeKind.Rowan), 0.02f); Assert.Greater(Share(s, TreeKind.Aspen), 0.02f); }
        }

        [Test]
        public void AldersFollowTheRiverAndAspensTheSunnySlope()
        {
            var bank = Hamar; bank.Moist = 1f; var dry = Hamar; dry.Moist = 0f;
            Assert.Greater(Share(bank, TreeKind.GreyAlder), 0.4f, "grey alder on the river bank"); Assert.Less(Share(dry, TreeKind.GreyAlder), 0.08f);
            var south = Lom; south.South = 1f; var north = Lom; north.South = -1f;
            Assert.Greater(Share(south, TreeKind.Aspen), 1.8f * Share(north, TreeKind.Aspen));
        }

        [Test]
        public void TowardsTheTreeLineComeMountainBirchSpiresAndTwistedPines()
        {
            for (int wood = Spruce; wood <= Deciduous; wood++)
            {
                var low = At(61.5, 230000, 250, BioZone.SB, BioSection.OC, wood); var high = low; high.Zone = BioZone.NB; high.Height = 1020; high.Below = LandcoverSplat.TreeLine(61.5) - 1020;
                var k = wood == Spruce ? TreeKind.SpireSpruce : wood == Pine ? TreeKind.GnarledPine : TreeKind.MountainBirch;
                Assert.Less(Share(low, k), 0.15f, k + " in the valley"); Assert.Greater(Share(high, k), 0.6f, k + " near the tree line");
            }
            var bog = At(60.5, 290000, 300, BioZone.MB, BioSection.OC, Pine); bog.Bog = true;
            Assert.AreEqual(1f, Share(bog, TreeKind.GnarledPine), 1e-5f, "a bog's pines are low and twisted");
        }

        [Test]
        public void TheLimitsOfTheSourcesHold()
        {
            for (double lat = 57.9; lat < 71.2; lat += 0.1)
                foreach (double east in new[] { -30000.0, 100000.0, 260000.0 })
                    foreach (var zone in new[] { BioZone.BN, BioZone.SB, BioZone.MB })
                        for (float h = 5; h < 1200; h += 60)
                        {
                            var s = At(lat, east, h, zone, east < 0 ? BioSection.O3 : BioSection.OC);
                            if (lat > 63.5) Assert.AreEqual(0f, Share(s, TreeKind.Oak), "oak only to Smøla");
                            if (lat > 65) { Assert.AreEqual(0f, Share(s, TreeKind.SilverBirch)); Assert.AreEqual(0f, Share(s, TreeKind.Ash)); }
                            if (h > 900) { Assert.AreEqual(0f, Share(s, TreeKind.SilverBirch)); Assert.AreEqual(0f, Share(s, TreeKind.Oak)); }
                        }
        }

        [Test]
        public void TheSharesAddUpAndThePickFollowsThem()
        {
            foreach (var s in new[] { Grimstad, Hamar, Bergen, Lom, Tromso, Karasjok })
            {
                var w = Shares(s); float sum = 0; foreach (float x in w) { Assert.GreaterOrEqual(x, 0f); sum += x; }
                Assert.AreEqual(1f, sum, 1e-4f);
                var got = new int[TreeHabitat.Kinds]; const int N = 20000;
                for (int i = 0; i < N; i++) got[(int)TreeHabitat.Pick(s, (i + 0.5f) / N)]++;
                for (int k = 0; k < w.Length; k++) Assert.AreEqual(w[k], got[k] / (float)N, 0.002f, ((TreeKind)k).ToString());
            }
        }
    }
}
