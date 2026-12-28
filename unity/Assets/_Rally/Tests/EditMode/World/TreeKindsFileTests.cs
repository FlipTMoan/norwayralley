using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Rally.Gameplay;
using Rally.World;
using UnityEditor;
using UnityEngine;

namespace Rally.Tests.World
{
    /// <summary>The ten kinds of trees after the first six are a file phones do not fetch (TreeKindsSO, 2026-12-27: the whole page under 1,000 MB there).</summary>
    public class TreeKindsFileTests
    {
        const string Six = "Assets/_Rally/Settings/VegetationSet.asset", Kinds = "Assets/_Rally/Settings/TreeKinds.asset";

        [Test]
        public void ThePhonesTreesCarryNothingOfTheOthers()
        {
            var with = AssetDatabase.GetDependencies(Six, true);
            CollectionAssert.IsEmpty(with.Where(p => p.Contains("/kind") || p.Contains("oldtree") || p.Contains("sixteen") || p == Kinds), "the game's data file must not carry the kinds' art");
            var set = AssetDatabase.LoadAssetAtPath<VegetationSetSO>(Six);
            Assert.AreEqual(VegetationSetSO.FirstKinds, set.Prototypes.Length); Assert.IsNotNull(set.FarQuad); Assert.IsNotNull(set.FarMaterial);
            Assert.AreEqual(2f, set.FarMaterial.GetVector("_ImpostorFrames").w); Assert.LessOrEqual(set.FarMaterial.GetTexture("_ImpostorMap").height, 1024);
            foreach (var p in set.Prototypes) { Assert.AreEqual(3, p.Lods.Length, p.Name); Assert.Greater(p.Far.x * p.Far.y, 0f, p.Name); }
        }

        [Test]
        public void TheFileHasNoShaderAndMakesSixteenTreesWithTheSix()
        {
            CollectionAssert.IsEmpty(AssetDatabase.GetDependencies(Kinds, true).Where(p => p.EndsWith(".shader") || p.EndsWith(".mat")), "meshes and textures only");
            var six = AssetDatabase.LoadAssetAtPath<VegetationSetSO>(Six); var kinds = AssetDatabase.LoadAssetAtPath<TreeKindsSO>(Kinds); var all = kinds.Join(six);
            Assert.AreEqual(VegetationSetSO.SpeciesCount, all.Prototypes.Length);
            for (int s = 0; s < all.Prototypes.Length; s++)
            {
                var p = all.Prototypes[s];
                Assert.AreEqual(ScatterJob.ProtoHeight[s], p.Height, 1e-3f, p.Name); Assert.AreEqual(TreeBuckets.Meshes(s), p.Lods.Length, p.Name); Assert.IsTrue(p.Lods.All(m => m != null), p.Name);
                Assert.IsNotNull(p.Material.GetTexture("_BaseMap"), p.Name); Assert.IsNotNull(p.Material.GetTexture("_BarkMap"), p.Name); Assert.Greater(p.Far.x * p.Far.y, 0f, p.Name);
                if (s >= VegetationSetSO.FirstKinds) Object.DestroyImmediate(p.Material);
            }
            Assert.AreEqual(4f, all.FarMaterial.GetVector("_ImpostorFrames").w); Assert.AreEqual(2f, six.FarMaterial.GetVector("_ImpostorFrames").w, "the six's own stays");
            Object.DestroyImmediate(all.FarMaterial); Object.DestroyImmediate(all);
        }

        [Test]
        public void ABuildWithoutTheFileGoesOnWithTheSix()
        {
            var none = new CarFiles(new Dictionary<string, string> { { "shared", "s.bundle" } }, f => throw new System.Exception("asked for " + f)).Trees();
            Assert.IsTrue(none.IsCompleted); Assert.IsNull(none.Result);
            var gone = new CarFiles(new Dictionary<string, string> { { CarFiles.TreesId, "trees-1.bundle" } }, f => throw new System.Exception("asked for " + f)).Trees();
            Assert.IsTrue(gone.IsFaulted, "a file that does not come is an error the game says and drives on with"); _ = gone.Exception;
        }
    }
}
