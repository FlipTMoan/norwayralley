using NUnit.Framework;
using Rally.Geo;
using Rally.World;
using Unity.Mathematics;

namespace Rally.Tests.World
{
    /// <summary>The scatter's table of tree kinds (World/TreeKinds): the same shares as TreeHabitat, a tree for every row, phones with the nearest of the six at the same places, and as much crown over the ground as the map has.</summary>
    public class TreeKindsTests
    {
        const float TreeLine = 1000f;
        static float[] Table(BioZone zone = BioZone.BN, BioSection section = BioSection.O2, double lat = 58.4, double east = 130000)
            => TreeKinds.Table(zone, section, lat, east, TreeLine);
        static float Share(float[] t, int row, TreeKind k) => t[row + (int)k] - (k == 0 ? 0f : t[row + (int)k - 1]);

        [Test]
        public void EveryRowHasTreesAndItsSharesAddUp()
        {
            var t = Table();
            for (int wood = 0; wood < 3; wood++) for (int ground = 0; ground < 3; ground++) for (int b = 0; b < TreeKinds.Bands; b++)
            {
                int row = TreeKinds.Row(wood, ground, 0f, TreeKinds.BandTop + (b + 0.5f) * TreeKinds.BandM);
                Assert.AreEqual(1f, t[row + TreeKinds.Kinds - 1], 1e-4f, $"wood {wood} ground {ground} band {b}");
                for (int k = 1; k < TreeKinds.Kinds; k++) Assert.GreaterOrEqual(t[row + k], t[row + k - 1]);
            }
        }

        [Test]
        public void TheRowIsThePlace()
        {
            var t = Table();
            int low = TreeKinds.Row(2, 0, 0f, 950f), bank = TreeKinds.Row(2, 1, 0f, 950f), sunny = TreeKinds.Row(2, 0, 0.4f, 950f), shady = TreeKinds.Row(2, 0, -0.4f, 950f);
            Assert.Greater(Share(t, low, TreeKind.Oak), 0.2f, "oak by Grimstad");
            Assert.Greater(Share(t, bank, TreeKind.GreyAlder), Share(t, low, TreeKind.GreyAlder) * 3f, "alder on the bank");
            Assert.Greater(Share(t, sunny, TreeKind.Aspen), Share(t, shady, TreeKind.Aspen), "aspen in the sun: the ground rises to the north");
            Assert.AreEqual(0f, Share(t, TreeKinds.Row(2, 0, 0f, 50f), TreeKind.Oak), 1e-6f, "none at the tree line");
            Assert.AreEqual(TreeKinds.Row(1, 0, 0f, -100f), TreeKinds.Row(1, 0, 0f, -500f), "clamped above"); Assert.AreEqual(TreeKinds.Row(1, 0, 0f, 1179f), TreeKinds.Row(1, 0, 0f, 5000f), "and below");
        }

        [Test]
        public void PhonesDrawTheKindsOnTheNearestTreeAtTheirOwnHeightAndWidth()
        {
            Assert.AreEqual(VegetationSetSO.SpeciesCount, TreeKinds.Nearest.Length); Assert.AreEqual(VegetationSetSO.Maple - VegetationSetSO.FirstKinds + 1, TreeKinds.Leaf.Length);
            for (int s = 0; s < VegetationSetSO.SpeciesCount; s++)
            {
                int near = TreeKinds.Nearest[s]; Assert.Less(near, VegetationSetSO.FirstKinds);
                if (s < VegetationSetSO.FirstKinds) { Assert.AreEqual(s, near); Assert.AreEqual(1f, TreeKinds.Taller(s)); Assert.AreEqual(1f, TreeKinds.Wider(s), 1e-5f); continue; }
                Assert.AreEqual(ScatterJob.ProtoHeight[s], TreeKinds.Taller(s) * ScatterJob.ProtoHeight[near], 1e-3f, $"{s}: as tall as it is");
                float covers = ForestCover.CrownArea[near] * math.pow(TreeKinds.Taller(s) * TreeKinds.Wider(s), 2); if (s != VegetationSetSO.GnarledPine) Assert.AreEqual(ForestCover.CrownArea[s], covers, 0.01f * covers, $"{s}: covers the ground it does");
                Assert.That(TreeKinds.Wider(s), Is.InRange(0.4f, 1.6f), "no caricature");
            }
        }

        [Test]
        public void EveryPrototypeHasItsNumbers()
        {
            Assert.AreEqual(VegetationSetSO.SpeciesCount, ScatterJob.ProtoHeight.Length); Assert.AreEqual(VegetationSetSO.SpeciesCount, ForestCover.CrownArea.Length);
            Assert.AreEqual(TreeKinds.Kinds, System.Enum.GetValues(typeof(TreeKind)).Length); Assert.AreEqual(TreeKinds.Kinds, TreeKinds.Proto.Length);
        }

        [Test]
        public void AWoodOfBigCrownsHasFewerTrees()
        {
            float Trees(float[] t, int wood) => ForestCover.PerCell(wood, 0.6f, LandcoverSplat.Forest, 17, 950f, t);
            Assert.Less(Trees(Table(), LandcoverSplat.SpeciesDeciduous), Trees(null, LandcoverSplat.SpeciesDeciduous), "oaks among the birches");
            var mountain = Table(zone: BioZone.NB, section: BioSection.OC, lat: 61, east: 240000);
            Assert.Greater(ForestCover.PerCell(LandcoverSplat.SpeciesSpruce, 0.6f, LandcoverSplat.Forest, 17, 150f, mountain), ForestCover.PerCell(LandcoverSplat.SpeciesSpruce, 0.6f, LandcoverSplat.Forest, 17, 150f), "narrow spruces near the tree line");
        }

        [Test]
        public void TheWetAndTheRoadFlagsLeaveTheClassReadable()
        {
            for (int cls = 0; cls <= LandcoverSplat.Glacier; cls++) foreach (int flag in new[] { 0, LandcoverSplat.MoistFlag, LandcoverSplat.NearFlag, LandcoverSplat.MoistFlag + LandcoverSplat.NearFlag })
            {
                if (cls == LandcoverSplat.Glacier && flag > 0) continue;
                var c = new UnityEngine.Color32(0, 0, (byte)(cls * LandcoverSplat.ClassStep + flag), 0);
                Assert.AreEqual(cls, LandcoverSplat.Decode(c).cls); Assert.AreEqual((flag & LandcoverSplat.MoistFlag) != 0, LandcoverSplat.Moist(c)); Assert.AreEqual(flag >= LandcoverSplat.NearFlag, LandcoverSplat.Near(c));
            }
        }

        [Test]
        public void EveryLevelOfEveryTreeHasItsDraw_AndTheFarOnesShareOne()
        {
            int far = TreeBuckets.Of(VegetationSetSO.SpeciesCount); var used = new System.Collections.Generic.HashSet<int>();
            for (int s = 0; s < VegetationSetSO.SpeciesCount; s++) for (int lod = 0; lod < VegetationSetSO.Lods; lod++)
            {
                int b = TreeBuckets.Of(s, lod, far);
                Assert.That(b, Is.InRange(0, far));
                if (lod >= TreeBuckets.Meshes(s)) Assert.AreEqual(far, b); else Assert.IsTrue(used.Add(b), $"{s} {lod}: a draw of its own");
            }
            Assert.AreEqual(far, used.Count, "no draw nobody uses");
            // Where the trees of a place are at most all but the mountain's two and the cemeteries' one: 32 draws at most.
            int lowland = 1; for (int s = 0; s < VegetationSetSO.SpeciesCount; s++) if (s != VegetationSetSO.MountainBirch && s != VegetationSetSO.Shrub && s != VegetationSetSO.Broadleaf) lowland += TreeBuckets.Meshes(s);
            Assert.LessOrEqual(lowland, 32);
        }

        /// <summary>Scatter.compute (WebGPU, desktop) has its own copy of the numbers: the same ones.</summary>
        [Test]
        public void TheComputeTwinHasTheSameNumbers()
        {
            string text = System.IO.File.ReadAllText(System.IO.Path.Combine(System.IO.Path.GetDirectoryName(Here()), "../../../Runtime/World/Scatter.compute"));
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            int Define(string name) => int.Parse(System.Text.RegularExpressions.Regex.Match(text, "#define " + name + @"\s+(\d+)").Groups[1].Value, inv);
            Assert.AreEqual(TreeKinds.Kinds, Define("KINDS")); Assert.AreEqual(TreeKinds.Shares, Define("KIND_SHARES")); Assert.AreEqual(LandcoverSplat.NearFlag, Define("NEAR_FLAG"));
            Assert.AreEqual(VegetationSetSO.SpeciesCount, Define("SPECIES")); Assert.AreEqual(TreeBuckets.Of(VegetationSetSO.FirstKinds), Define("FIRST_BUCKETS"));
            var heights = System.Text.RegularExpressions.Regex.Match(text, @"PROTO_HEIGHT\[SPECIES\] = \{([^}]*)\}").Groups[1].Value.Split(',');
            Assert.AreEqual(ScatterJob.ProtoHeight.Length, heights.Length);
            for (int k = 0; k < heights.Length; k++) Assert.AreEqual(ScatterJob.ProtoHeight[k], float.Parse(heights[k], inv), 1e-4f, $"prototype {k}");
            // Which kinds stand in groups, by the line that names them.
            var line = System.Text.RegularExpressions.Regex.Match(text, @"groups = (kind == \d+(?: \|\| kind == \d+)*);").Groups[1].Value;
            for (int k = 0; k < TreeKinds.Kinds; k++) Assert.AreEqual(TreeKinds.Groups(k), System.Text.RegularExpressions.Regex.IsMatch(line, $@"== {k}\b"), $"kind {k}");
        }

        static string Here([System.Runtime.CompilerServices.CallerFilePath] string path = "") => path;

        /// <summary>Phones: the tall pine's mesh bent into a twisted pine; no higher than the cull boxes hold, and no other tree gets the crooked stem.</summary>
        [Test]
        public void ThePhonesTwistedPineFitsItsBoxes()
        {
            var b = TreeKinds.Bent; var pine = TreeVariety.Shapes[VegetationSetSO.Pine];
            for (float age = 0.5f; age <= 1f; age += 0.1f)
                Assert.LessOrEqual((1 + pine.HeightVar) * TreeVariety.Remap(1f, b.y, b.z * age, b.w * age), TreeVariety.MaxHeightFactor(VegetationSetSO.GnarledPine) + 1e-3f, $"age {age}");
            foreach (var s in TreeVariety.Shapes) { Assert.Less(s.Lean, 0.15f); Assert.GreaterOrEqual(s.Stretch, 0f); }
        }

        /// <summary>One table for a neighbourhood, close to a tile's own.</summary>
        [Test]
        public void NeighboursShareATable()
        {
            var a = TreeKinds.Shared(BioZone.SB, BioSection.OC, 59.951, 262100, 1172f); Assert.AreSame(a, TreeKinds.Shared(BioZone.SB, BioSection.OC, 59.962, 264100, 1175f));
            var own = TreeKinds.Table(BioZone.SB, BioSection.OC, 59.951, 262100, 1172f); Assert.AreEqual(own.Length, a.Length);
            for (int k = 0; k < TreeKinds.Shares; k++) Assert.AreEqual(own[k], a[k], 0.05f, $"row {k / TreeKinds.Kinds}");
        }
    }
}
