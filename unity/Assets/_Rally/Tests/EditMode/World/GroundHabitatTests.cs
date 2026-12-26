using NUnit.Framework;
using Rally.Geo;
using Rally.World;

namespace Rally.Tests.World
{
    /// <summary>Which low plants cover which ground (World/GroundHabitat): what the sources say (tasks/report_20261226_tree_habitats.md), at places one knows.</summary>
    public class GroundHabitatTests
    {
        const int Open = 0, Spruce = LandcoverSplat.SpeciesSpruce, Pine = LandcoverSplat.SpeciesPine, Birch = LandcoverSplat.SpeciesDeciduous;
        static TreeSite At(double lat, float height, BioZone zone, BioSection section, int wood, float moist = 0.1f, bool bog = false)
            => new TreeSite { Wood = wood, Zone = zone, Section = section, Lat = lat, East = 200000, Height = height, Below = LandcoverSplat.TreeLine(lat) - height, Moist = moist, Bog = bog };
        static float Share(VergeKind k, in TreeSite s) => GroundHabitat.Shares(s)[System.Array.IndexOf(GroundHabitat.Plants, k)];

        [Test]
        public void ReindeerLichenIsTheInlandPineHeaths()
        {
            var inland = At(61.9, 500, BioZone.MB, BioSection.C1, Pine); var coast = At(59.8, 40, BioZone.BN, BioSection.O3, Pine);
            Assert.Greater(Share(VergeKind.Lichen, inland), 0.3f, "Østerdalen"); Assert.Less(Share(VergeKind.Lichen, coast), 0.12f, "Bømlo");
            Assert.Greater(Share(VergeKind.Heather, coast), 0.4f); Assert.AreEqual(0f, Share(VergeKind.Lichen, At(60.8, 300, BioZone.SB, BioSection.OC, Spruce)));
        }

        [Test]
        public void BilberryLeadsTheSpruceWoodAndFernsItsWetGround()
        {
            var wood = At(60.8, 300, BioZone.SB, BioSection.OC, Spruce); var wet = At(60.8, 300, BioZone.SB, BioSection.OC, Spruce, 1f);
            Assert.Greater(Share(VergeKind.Bilberry, wood), 0.6f); Assert.Greater(Share(VergeKind.Fern, wet), 0.4f);
        }

        [Test]
        public void TheCoastHeathIsHeather_FromHvalerToLofotenAndLowOnly()
        {
            var jaeren = At(58.6, 30, BioZone.BN, BioSection.O3, Open); var lofoten = At(68.2, 30, BioZone.MB, BioSection.O2, Open);
            Assert.IsTrue(GroundHabitat.CoastHeath(jaeren)); Assert.IsTrue(GroundHabitat.CoastHeath(lofoten));
            Assert.Greater(Share(VergeKind.Heather, jaeren), 0.5f); Assert.Greater(Share(VergeKind.Crowberry, lofoten), 2f * Share(VergeKind.Crowberry, jaeren));
            Assert.IsFalse(GroundHabitat.CoastHeath(At(60.8, 200, BioZone.SB, BioSection.OC, Open))); Assert.IsFalse(GroundHabitat.CoastHeath(At(60.5, 700, BioZone.NB, BioSection.O3, Open)));
        }

        [Test]
        public void DwarfBirchAndWillowBelongToTheMountainAndTheBog()
        {
            float line = LandcoverSplat.TreeLine(61.5);
            var heath = At(61.5, line + 50, BioZone.LA, BioSection.OC, Open); var flat = At(61.5, line + 50, BioZone.LA, BioSection.OC, Open, 1f); var top = At(61.5, line + 600, BioZone.MA, BioSection.OC, Open);
            var valley = At(61.5, 300, BioZone.SB, BioSection.OC, Open);
            Assert.Greater(Share(VergeKind.DwarfBirch, heath), 0.2f); Assert.Greater(Share(VergeKind.Willow, flat), 0.3f); Assert.Less(Share(VergeKind.Willow, heath), 0.1f);
            Assert.AreEqual(0f, Share(VergeKind.DwarfBirch, top), "none far above the trees"); Assert.AreEqual(0f, Share(VergeKind.DwarfBirch, valley));
            Assert.Greater(Share(VergeKind.DwarfBirch, At(60.8, 400, BioZone.SB, BioSection.OC, Open, 1f, true)), 0.15f, "an inland bog");
            Assert.Less(Share(VergeKind.DwarfBirch, At(59.3, 60, BioZone.BN, BioSection.O3, Open, 1f, true)), 0.05f, "scarce outermost in the south-west");
        }

        [Test]
        public void EveryPlaceHasPlantsAndTheSharesAddUp()
        {
            foreach (BioSection section in new[] { BioSection.O3, BioSection.O2, BioSection.O1, BioSection.OC, BioSection.C1 })
                foreach (int wood in new[] { Open, Spruce, Pine, Birch })
                    foreach (float h in new[] { 10f, 300f, 700f, 1100f, 1600f })
                        foreach (bool bog in new[] { false, true })
                        {
                            float sum = 0; foreach (float w in GroundHabitat.Shares(At(61, h, BioZone.MB, section, wood, 0.3f, bog))) { Assert.GreaterOrEqual(w, 0f); sum += w; }
                            Assert.AreEqual(1f, sum, 1e-4f, $"{section} wood {wood} {h} m bog {bog}");
                        }
            var yard = At(60, 50, BioZone.BN, BioSection.O1, Open); yard.Yard = true;
            foreach (float w in GroundHabitat.Shares(yard)) Assert.AreEqual(0f, w, "a garden has its lawn");
        }
    }
}
