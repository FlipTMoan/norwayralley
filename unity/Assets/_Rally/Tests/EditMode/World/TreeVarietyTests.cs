using NUnit.Framework;
using Rally.Geo;
using Rally.World;

namespace Rally.Tests.World
{
    /// <summary>
    /// Tree variety (World/TreeVariety, tasks/plan_20261212_trees.md): the pine's height remap is continuous and keeps the tree
    /// in one piece, every shape fits the cull boxes, the broadleaf share follows the bioclimatic zones and the broadleaf rule
    /// leaves mountain birch, shrubs and bog pines alone.
    /// </summary>
    public class TreeVarietyTests
    {
        [Test]
        public void ThePineRemapIsContinuousAtTheCrownBaseAndNeverFoldsTheTree()
        {
            var pine = TreeVariety.Shapes[VegetationSetSO.Pine];
            foreach (float hash in new[] { 0f, 0.3f, 1f })
            {
                float age = TreeVariety.Age(hash), st = pine.Stretch * age, fl = pine.Flatten * age;
                float below = TreeVariety.Remap(pine.CrownBase - 1e-4f, pine.CrownBase, st, fl), above = TreeVariety.Remap(pine.CrownBase + 1e-4f, pine.CrownBase, st, fl);
                Assert.AreEqual(below, above, 1e-3f, $"continuous at the crown base (age {age})");
                float prev = -1;
                for (float y = 0; y <= 1.0001f; y += 0.02f)
                {
                    float r = TreeVariety.Remap(y, pine.CrownBase, st, fl);
                    Assert.Greater(r, prev, $"monotone at {y} (age {age})");
                    prev = r;
                }
            }
            float old = TreeVariety.Age(1f);
            Assert.Greater(TreeVariety.Remap(pine.CrownBase, pine.CrownBase, pine.Stretch * old, pine.Flatten * old), pine.CrownBase * 1.25f, "an old pine: a much taller bare stem");
            float crown = TreeVariety.Remap(1f, pine.CrownBase, pine.Stretch * old, pine.Flatten * old) - TreeVariety.Remap(pine.CrownBase, pine.CrownBase, pine.Stretch * old, pine.Flatten * old);
            Assert.Less(crown, (1f - pine.CrownBase) * 0.75f, "under a flatter crown");
            Assert.AreEqual(0.7f, TreeVariety.Remap(0.7f, 0f, 0.3f, 0.3f), 1e-6f, "no crown base: unchanged");
        }

        /// <summary>Mesh heights at scale 1 (Editor/TreeBuilder specs) against the cull boxes (TreeCullJob 0..28 m × scale, Scatter.compute
        /// a 16 m sphere around 12 m × scale, i.e. to 28 m).</summary>
        [TestCase(VegetationSetSO.Spruce, 22f)]
        [TestCase(VegetationSetSO.Pine, 19f)]
        [TestCase(VegetationSetSO.Birch, 15f)]
        [TestCase(VegetationSetSO.MountainBirch, 6f)]
        [TestCase(VegetationSetSO.Shrub, 1.4f)]
        [TestCase(VegetationSetSO.Broadleaf, 12f)]
        public void EveryShapeFitsTheCullBoxes(int prototype, float meshHeight)
        {
            float top = meshHeight * TreeVariety.MaxHeightFactor(prototype);
            TestContext.WriteLine($"prototype {prototype}: tallest {top:0.0} m × scale");
            Assert.LessOrEqual(top, 28f);
        }

        [Test]
        public void BroadleafFollowsTheBioclimaticZones()
        {
            float bn = TreeVariety.BroadleafShare(BioZone.BN, 59), sb = TreeVariety.BroadleafShare(BioZone.SB, 61), mb = TreeVariety.BroadleafShare(BioZone.MB, 63);
            float nb = TreeVariety.BroadleafShare(BioZone.NB, 68), la = TreeVariety.BroadleafShare(BioZone.LA, 62);
            Assert.Greater(bn, sb); Assert.Greater(sb, mb); Assert.Greater(mb, nb); Assert.Greater(nb, 0f);
            Assert.AreEqual(0f, la, "above the forest: birch only");
            Assert.Greater(TreeVariety.BroadleafShare(BioZone.None, 59), TreeVariety.BroadleafShare(BioZone.None, 69), "unmapped: from the latitude");
            Assert.Greater(TreeVariety.Shapes.Length, VegetationSetSO.Broadleaf, "a shape for every prototype");
            Assert.AreEqual(VegetationSetSO.SpeciesCount, TreeVariety.Shapes.Length);
        }

        [Test]
        public void TheBroadleafRuleLeavesMountainBirchShrubsAndBogPinesAlone()
        {
            const uint forest = LandcoverSplat.Forest, bog = LandcoverSplat.Wetland, home = LandcoverSplat.Residential;
            Assert.AreEqual(VegetationSetSO.Broadleaf, TreeVariety.Broadleaf(VegetationSetSO.Birch, forest, 0.4f, 0.39f));
            Assert.AreEqual(VegetationSetSO.Birch, TreeVariety.Broadleaf(VegetationSetSO.Birch, forest, 0.4f, 0.41f));
            Assert.AreEqual(VegetationSetSO.Broadleaf, TreeVariety.Broadleaf(VegetationSetSO.Birch, home, 0.1f, 0.6f), "gardens: mostly broadleaf");
            Assert.AreEqual(VegetationSetSO.Broadleaf, TreeVariety.Broadleaf(VegetationSetSO.Spruce, forest, 0.4f, 0.01f), "a rowan under the spruces");
            Assert.AreEqual(VegetationSetSO.Spruce, TreeVariety.Broadleaf(VegetationSetSO.Spruce, forest, 0.4f, 0.1f));
            Assert.AreEqual(VegetationSetSO.Pine, TreeVariety.Broadleaf(VegetationSetSO.Pine, bog, 0.4f, 0f), "bog pines stay");
            Assert.AreEqual(VegetationSetSO.MountainBirch, TreeVariety.Broadleaf(VegetationSetSO.MountainBirch, forest, 0.4f, 0f));
            Assert.AreEqual(VegetationSetSO.Shrub, TreeVariety.Broadleaf(VegetationSetSO.Shrub, forest, 0.4f, 0f));
            Assert.AreEqual(VegetationSetSO.Birch, TreeVariety.Broadleaf(VegetationSetSO.Birch, home, 0f, 0f), "no share: as before");
        }
    }
}
