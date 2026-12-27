using System.Collections.Generic;
using NUnit.Framework;
using Rally.World;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;
using TreeInstance = Rally.World.TreeInstance;

namespace Rally.Tests.World
{
    /// <summary>Phase 2 of tasks/trees_verge_realism_20261210.md: the VEGETATION level, the forest floor and flowering; the woods as dense as the map has them (ForestCover, LandcoverSplat.Budget; plan_20261223_scenery_refresh).</summary>
    public class ForestEdgeTests
    {
        [Test]
        public void TheTreeBudgetFollowsTheDeviceAndTheVegetationLevel()
        {
            foreach (bool phone in new[] { true, false })
            {
                Assert.AreEqual(12000, VegetationQuality.ForestBudget(VegetationLevel.Low, phone), "LOW: as it always was");
                Assert.LessOrEqual(VegetationQuality.ForestBudget(VegetationLevel.High, phone) + 1000, VegetationQuality.Room(phone), "room for the belt and placed trees");
            }
            Assert.AreEqual(16000, VegetationQuality.ForestBudget(VegetationLevel.High, true), "phones: the forest and the wall they had");
            Assert.Greater(VegetationQuality.ForestBudget(VegetationLevel.High, false), 16000);
            Assert.Less(VegetationRenderer.Tiles * VegetationQuality.Room(false), 96 * 20000 / 5, "the store of the tiles near the car is under a fifth of the one for every tile");
            Assert.AreEqual(0f, VegetationQuality.FloorReach(VegetationLevel.Low));
        }

        [TestCase(0.95f, 0.80f)]
        [TestCase(0.75f, 0.55f)]
        [TestCase(0.45f, 0.31f)]
        [TestCase(0.25f, 0.15f)]
        public void TheCrownMapReadsAsTheCoverTheSurfaceModelMeasures(float map, float measured) => Assert.AreEqual(measured, ForestCover.Cover(map), 0.05f);

        const int Res = 32, N = 65;   // 512 m: 32 cover cells of 16 m, a 65 × 65 height / mask grid of 8 m

        /// <summary>A flat 512 m wood of one stand, scattered at its full density: the trees, and the share of the ground under their crowns.</summary>
        static (TreeInstance[] trees, float cover) Wood(int species, float crown, float topM, float height, float treeLine, bool road = false, TreeBlock[] blocks = null, List<PathMask.Line> paths = null)
        {
            var cover = new NativeArray<Color32>(Res * Res, Allocator.TempJob);
            var heights = new NativeArray<float>(N * N, Allocator.TempJob);
            var mask = new NativeArray<byte>(N * N, Allocator.TempJob);
            var outp = new NativeArray<TreeInstance>(40000, Allocator.TempJob);
            var count = new NativeArray<int>(1, Allocator.TempJob);
            var runs = new NativeArray<TreeBlock>(TreeBlock.PerTile, Allocator.TempJob);
            int hcode = (int)math.round(topM / LandcoverSplat.CanopyStepM);
            byte a = ForestCover.Code(ForestCover.PerCell(species, crown, LandcoverSplat.Forest, hcode, treeLine - height));
            for (int k = 0; k < cover.Length; k++) cover[k] = new Color32((byte)(species * 64 + hcode), (byte)math.round(crown * 255), LandcoverSplat.Forest * LandcoverSplat.ClassStep, a);
            for (int k = 0; k < heights.Length; k++) heights[k] = height;
            if (road) for (int j = 0; j < N; j++) mask[j * N + 32] = 255;   // the column at x = 256 m
            var bits = new NativeArray<uint>(PathMask.Words, Allocator.TempJob); if (paths != null) PathMask.Fill(bits, paths);
            new ScatterJob
            {
                Res = Res, N = N, Capacity = outp.Length, CellM = 8f, CoverCell = 16f, Density = 1f, TreeLine = treeLine, SnowLine = 2200f, Scale = 1f, Seed = 7,
                Cover = cover, Heights = heights, Mask = mask, Out = outp, Count = count, Blocks = runs, Paths = paths != null ? bits : default,
            }.Run(); bits.Dispose();
            var trees = outp.GetSubArray(0, count[0]).ToArray();
            if (blocks != null) runs.CopyTo(blocks);
            cover.Dispose(); heights.Dispose(); mask.Dispose(); outp.Dispose(); count.Dispose(); runs.Dispose();
            var hit = new bool[512 * 512];
            foreach (var t in trees)
            {
                float r = math.sqrt(ForestCover.CrownArea[t.Species] / math.PI) * t.Scale * ForestCover.Width(t.Scale, TreeVariety.Shapes[t.Species].Spread);
                for (int y = math.max(0, (int)(t.Pos.z - r)); y <= math.min(511, (int)(t.Pos.z + r)); y++)
                    for (int x = math.max(0, (int)(t.Pos.x - r)); x <= math.min(511, (int)(t.Pos.x + r)); x++)
                        if (math.distancesq(new float2(x + 0.5f, y + 0.5f), t.Pos.xz) <= r * r) hit[y * 512 + x] = true;
            }
            int n = 0; foreach (bool h in hit) if (h) n++;
            return (trees, n / (512f * 512f));
        }

        /// <summary>A cycle path drawn through a wood had trees in the middle of it: the road mask's 8 m cells miss a strip 3 m wide (26 Dec 2026).</summary>
        [Test]
        public void NoTreesOnAPathThroughAWood()
        {
            float2 a = new float2(-20, 130), b = new float2(540, 330);
            var path = new List<PathMask.Line> { new PathMask.Line { Points = new List<float2> { a, math.lerp(a, b, 0.4f), b }, Width = 3f } };
            int On(TreeInstance[] trees, float within) { int n = 0; foreach (var t in trees) { float2 d = math.normalize(b - a), v = t.Pos.xz - a; if (math.abs(v.x * d.y - v.y * d.x) < within) n++; } return n; }
            var before = Wood(LandcoverSplat.SpeciesSpruce, 0.75f, 18f, 200f, 1050f).trees; var after = Wood(LandcoverSplat.SpeciesSpruce, 0.75f, 18f, 200f, 1050f, paths: path).trees;
            Assert.Greater(On(before, 1.5f), 10); Assert.AreEqual(0, On(after, 1.6f)); Assert.Greater(after.Length, before.Length * 0.97f, "the wood beside it stays");
        }

        /// <summary>
        /// Owner 26 Dec 2026, "Tree in middle of road" on a 4.5 m wide bridge (OSM way 116715954, 59.91375, 11.13015): the carve mask's 8 m cells miss a narrow deck. Every width and direction: no trunk within
        /// 4 m of the deck, and the wood beside it stays.
        /// </summary>
        [Test]
        public void NoTreesThroughABridge([Values(1.5f, 2.6f, 6f)] float half, [Values(0f, 20f, 45f, 90f)] float degrees)
        {
            float2 dir = new float2(math.cos(math.radians(degrees)), math.sin(math.radians(degrees))), mid = 257f, a = mid - dir * 150f, b = mid + dir * 150f;
            var lines = new List<PathMask.Line>();
            PathMask.AddDecks(new List<CarveSegment> { new CarveSegment { A = a, B = mid, HalfWidth = half, Flags = CarveSegment.DeckOnly }, new CarveSegment { A = mid, B = b, HalfWidth = half, Flags = CarveSegment.DeckOnly },
                new CarveSegment { A = 0f, B = 500f, HalfWidth = 5f, Flags = Rally.Core.RoadBody.Body }, new CarveSegment { A = 0f, B = 500f, HalfWidth = 5f, Flags = CarveSegment.TunnelOnly } }, lines);
            Assert.AreEqual(2, lines.Count, "the decks only");
            int On(TreeInstance[] trees) { int n = 0; foreach (var t in trees) { float2 v = t.Pos.xz - a; if (math.distance(v, dir * math.clamp(math.dot(v, dir), 0f, 300f)) < half + 4f) n++; } return n; }
            var before = Wood(LandcoverSplat.SpeciesSpruce, 0.75f, 18f, 200f, 1050f).trees; var after = Wood(LandcoverSplat.SpeciesSpruce, 0.75f, 18f, 200f, 1050f, paths: lines).trees;
            Assert.Greater(On(before), 10); Assert.AreEqual(0, On(after)); Assert.Greater(after.Length, before.Length * 0.93f, "the wood beside it stays");
        }

        [TestCase(LandcoverSplat.SpeciesSpruce, 0.75f, 18f, 200f)]
        [TestCase(LandcoverSplat.SpeciesPine, 0.55f, 16f, 200f)]
        [TestCase(LandcoverSplat.SpeciesDeciduous, 0.65f, 12f, 200f)]
        [TestCase(LandcoverSplat.SpeciesDeciduous, 0.58f, 6f, 950f)]    // Venabygd, Drivdalen: mountain birch 100 m under the tree line
        [TestCase(LandcoverSplat.SpeciesDeciduous, 0.45f, 3f, 1000f)]   // scrub: low and dense
        [TestCase(LandcoverSplat.SpeciesSpruce, 0.25f, 12f, 200f)]
        public void AWoodCoversTheGroundTheMapSays(int species, float crown, float top, float height)
        {
            var (trees, cover) = Wood(species, crown, top, height, 1050f);
            float asked = math.lerp(ForestCover.Cover(crown), crown, ForestCover.Scrub(species, 1050f - height));
            TestContext.WriteLine($"map crown {crown:0.00}: asked {asked:0.00}, drawn {cover:0.00}, {trees.Length / 26.2f:0} trees/ha");
            Assert.AreEqual(asked, cover, math.max(0.05f, asked * 0.2f));
        }

        [Test]
        public void ScrubAtTheTreeLineIsLowAndDenseAndAMappedWoodStandsAboveTheRuleOfThumbLine()
        {
            var (scrub, _) = Wood(LandcoverSplat.SpeciesDeciduous, 0.45f, 3f, 1000f, 1050f);
            var (wood, _) = Wood(LandcoverSplat.SpeciesDeciduous, 0.45f, 7.5f, 1000f, 1050f);
            Assert.Greater(scrub.Length, wood.Length * 2, "smaller birches, more of them");
            var (above, _) = Wood(LandcoverSplat.SpeciesDeciduous, 0.45f, 4.5f, 1100f, 1050f);
            Assert.Greater(above.Length, 1000, "a wood the map has a height for is there, whatever the latitude's tree line says");
            foreach (var t in above) Assert.AreEqual((uint)VegetationSetSO.MountainBirch, t.Species);
        }

        [Test]
        public void BirchScrubIsLowerThanTheMapSaysNearTheTreeLineOnly()
        {
            Assert.AreEqual(1f, ForestCover.Scrub(LandcoverSplat.SpeciesDeciduous, 300f)); Assert.AreEqual(0f, ForestCover.Scrub(LandcoverSplat.SpeciesDeciduous, 600f));
            Assert.AreEqual(0f, ForestCover.Scrub(LandcoverSplat.SpeciesPine, 100f), "the pines of Karasjok are as tall as the map says");
            var (trees, _) = Wood(LandcoverSplat.SpeciesDeciduous, 0.45f, 7.5f, 170f, 465f);   // Karasjok: 170 m, tree line 465 m
            float mean = 0; int birches = 0;
            foreach (var t in trees) if (t.Species == VegetationSetSO.MountainBirch) { mean += t.Scale * ScatterJob.ProtoHeight[t.Species]; birches++; }
            Assert.Greater(birches, trees.Length * 0.8f, "many-stemmed birches");
            Assert.AreEqual(7.5f * 0.7f * 0.89f, mean / birches, 0.4f, "map top 7.5 m: tops of 5.3 m, the mean tree 4.7 m");
        }

        [Test]
        public void NoTreeOnTheRoadAndBirchesAlongIt()
        {
            var (trees, _) = Wood(LandcoverSplat.SpeciesSpruce, 0.8f, 15f, 200f, 1050f, road: true);
            int at = 0, atBirch = 0, far = 0, farBirch = 0;
            foreach (var t in trees)
            {
                float d = math.abs(t.Pos.x - 256f);
                Assert.Greater(d, 3f, "not on the road band");
                bool birch = t.Species == VegetationSetSO.Birch;
                if (d < 14f) { at++; if (birch) atBirch++; } else if (d > 60f) { far++; if (birch) farBirch++; }
            }
            Assert.Greater(atBirch / (float)at, 1.6f * farBirch / far, "a birch fringe");
        }

        [Test]
        public void TheSameTreesInAnyOrderHaveTheSameSumAndOneMovedTreeAnother()
        {
            var (trees, _) = Wood(LandcoverSplat.SpeciesPine, 0.6f, 14f, 200f, 1050f);
            uint Sum(TreeInstance[] t) { var a = new NativeArray<TreeInstance>(t, Allocator.Temp); uint h = VegetationRenderer.TreeSum(a, t.Length); a.Dispose(); return h; }
            uint sum = Sum(trees);
            var turned = (TreeInstance[])trees.Clone(); System.Array.Reverse(turned);
            Assert.AreEqual(sum, Sum(turned), "the compute path appends in any order");
            turned[5].Pos.y += 0.1f;
            Assert.AreNotEqual(sum, Sum(turned), "a tree on carved ground is a change");
            Assert.AreNotEqual(0u, Sum(new TreeInstance[0]), "no trees is not the same as not known yet");
        }

        [Test]
        public void EveryBlockHoldsItsOwnRunOfTrees()
        {
            var blocks = new TreeBlock[TreeBlock.PerTile];
            var (trees, _) = Wood(LandcoverSplat.SpeciesPine, 0.6f, 14f, 200f, 1050f, blocks: blocks);
            int sum = 0;
            for (int b = 0; b < 17; b++)   // 4 × 4 blocks of this small tile, then the placed trees' block
            {
                Assert.AreEqual(sum, blocks[b].Start); sum += blocks[b].Count;
                for (int k = blocks[b].Start; k < blocks[b].Start + blocks[b].Count; k++)
                    Assert.IsTrue(math.all(trees[k].Pos >= blocks[b].Lo) && math.all(trees[k].Pos <= blocks[b].Hi) && (int)(trees[k].Pos.x / 128f) + 4 * (int)(trees[k].Pos.z / 128f) == b);
            }
            Assert.AreEqual(trees.Length, sum);
        }

        [Test]
        public void TheBudgetFillsFromTheRoadOutwardWithoutAStep()
        {
            const int res = 128;
            var cover = new NativeArray<Color32>(res * res, Allocator.Temp);
            void Closed() { for (int k = 0; k < cover.Length; k++) cover[k] = new Color32(LandcoverSplat.SpeciesSpruce * 64 + 20, 217, LandcoverSplat.Forest * LandcoverSplat.ClassStep, 255); }
            float Sum() { float s = 0; for (int k = 0; k < cover.Length; k++) s += ForestCover.Trees(cover[k].a / 255f); return s; }
            Closed();
            var road = LandcoverSplat.RoadDistance((i, j) => i == 16);
            float fits = LandcoverSplat.Budget(cover, res, road, null, 28000, 1f, 30800, null, out _);
            Assert.Less(fits, 0.5f, "a closed wood asks for far more than a tile holds");
            Assert.AreEqual(28000, Sum(), 900, "the budget is used, not passed");
            float last = float.MaxValue;
            Assert.Greater(ForestCover.Trees(cover[64 * res + 66].a / 255f), 2f * ForestCover.Trees(cover[64 * res + 100].a / 255f), "denser at the road than 540 m behind it");
            for (int i = 66; i < res; i++)
            {
                float t = ForestCover.Trees(cover[64 * res + i].a / 255f);
                Assert.LessOrEqual(t, last * 1.03f, "never denser further off");
                if (last < 1e9f) Assert.Greater(t, last * 0.8f, "no step between two cells");
                last = t;
            }
            Assert.IsTrue(LandcoverSplat.Near(cover[64 * res + 70])); Assert.IsFalse(LandcoverSplat.Near(cover[64 * res + 100]), "the shrub belt's corridor");
            Assert.AreEqual(LandcoverSplat.Forest, LandcoverSplat.Decode(cover[64 * res + 70]).cls, "the class reads the same with the flag");
            Closed();
            Assert.AreEqual(1f, LandcoverSplat.Budget(cover, res, road, null, 1000000, 1f, 1100000, null, out _), 1e-5f, "all of it where it fits");
            cover.Dispose();
        }

        // ---- verges: forest floor and flowering ----------------------------------------------------------------------

        static VergeSite Forest(float edge, int species) => new VergeSite
        {
            Edge = edge, Cls = LandcoverSplat.Forest, Crown = 0.8f, Species = species, Height = 200f, Slope = 0.05f, Region = VergeRegion.Boreal,
        };

        [Test]
        public void TheForestFloorGrowsOnlyInForestBeyondTheBushesAndFollowsTheStand()
        {
            int spruceFloor = 0, pineLichen = 0, mantle = 0, none = 0;
            for (int x = 0; x < 400; x++)
            {
                var g = new int2(x, 3 * x + 1);
                var q = new float2(x * 3.2f, x * 7.1f) % 8192f;
                Assert.IsFalse(VergeRules.Floor(Forest(8f, LandcoverSplat.SpeciesSpruce), g, q, 40f, out _, out _, out _), "inside the bush band");
                Assert.IsFalse(VergeRules.Floor(Forest(45f, LandcoverSplat.SpeciesSpruce), g, q, 40f, out _, out _, out _), "beyond the reach");
                var open = Forest(25f, LandcoverSplat.SpeciesSpruce); open.Cls = LandcoverSplat.Field; open.Crown = 0f;
                Assert.IsFalse(VergeRules.Floor(open, g, q, 40f, out _, out _, out _), "not on a field");
                if (VergeRules.Floor(Forest(30f, LandcoverSplat.SpeciesSpruce), g, q, 40f, out var k, out _, out _))
                {
                    Assert.IsTrue(k == VergeKind.Bilberry || k == VergeKind.Fern, $"spruce floor {k}");
                    spruceFloor++;
                }
                else none++;
                if (VergeRules.Floor(Forest(30f, LandcoverSplat.SpeciesPine), g, q, 40f, out var kp, out _, out _) && kp == VergeKind.Lichen) pineLichen++;
                if (VergeRules.Floor(Forest(15f, LandcoverSplat.SpeciesSpruce), g, q, 40f, out var km, out _, out _)) { Assert.IsTrue(VergeRules.IsShrub(km), $"mantle {km}"); mantle++; }
            }
            Assert.Greater(spruceFloor, 120, "a carpet, not a few tufts");
            Assert.Greater(none, 20, "with gaps");
            Assert.Greater(pineLichen, 30, "lichen on pine heath");
            Assert.Greater(mantle, 20, "a sapling mantle 12–20 m out");
        }

        [Test]
        public void FlowersBloomInTheirSeasonAndLaterToTheNorthAndUpHigh()
        {
            const double oslo = 6650000, tromso = 7730000;
            int June10 = 161, July20 = 201, Aug25 = 237;
            Assert.IsTrue(VergeRules.Flowering(VergeKind.CowParsley, June10, oslo, 50f), "cow parsley in early June");
            Assert.IsFalse(VergeRules.Flowering(VergeKind.CowParsley, Aug25, oslo, 50f), "not in late August");
            Assert.IsTrue(VergeRules.Flowering(VergeKind.Lupin, July20, oslo, 50f), "lupins in July");
            Assert.IsFalse(VergeRules.Flowering(VergeKind.Fireweed, June10, oslo, 50f), "no fireweed in early June");
            Assert.IsTrue(VergeRules.Flowering(VergeKind.Fireweed, Aug25, oslo, 50f), "fireweed in August");
            Assert.IsFalse(VergeRules.Flowering(VergeKind.CowParsley, June10 - 22, tromso, 50f), "the north is weeks later");
            Assert.IsTrue(VergeRules.Flowering(VergeKind.CowParsley, July20 - 25, tromso, 50f));
            Assert.Greater(VergeRules.FloweringDaysPer100M, 0f);
            Assert.IsTrue(VergeRules.Flowering(VergeKind.CowParsley, 0, oslo, 50f), "unknown day: in flower");
            Assert.IsTrue(VergeRules.Flowering(VergeKind.TallGrass, Aug25, oslo, 50f), "grass is no flower");
        }
    }
}
