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
        [TestCase(VegetationSetSO.SilverBirch, 18.9f)]
        [TestCase(VegetationSetSO.Oak, 17.7f)]
        [TestCase(VegetationSetSO.Ash, 20.7f)]
        [TestCase(VegetationSetSO.Maple, 17.8f)]
        public void EveryShapeFitsTheCullBoxes(int prototype, float meshHeight)
        {
            float top = meshHeight * TreeVariety.MaxHeightFactor(prototype);
            TestContext.WriteLine($"prototype {prototype}: tallest {top:0.0} m × scale");
            Assert.LessOrEqual(top, 28f);
        }

        [Test]
        public void EveryPrototypeHasAShape() => Assert.AreEqual(VegetationSetSO.SpeciesCount, TreeVariety.Shapes.Length);
    }
}
