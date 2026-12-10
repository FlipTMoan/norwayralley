using NUnit.Framework;
using Rally.World;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;
using TreeInstance = Rally.World.TreeInstance;

namespace Rally.Tests.World
{
    /// <summary>Phase 2 of tasks/trees_verge_realism_20261210.md: the VEGETATION level, the forest wall along roads, the forest floor and flowering.</summary>
    public class ForestEdgeTests
    {
        [Test]
        public void TouchDevicesStartLowDesktopsHighAndTheChoiceRoundTrips()
        {
            Assert.AreEqual(VegetationLevel.Low, VegetationQuality.Default(true));
            Assert.AreEqual(VegetationLevel.High, VegetationQuality.Default(false));
            foreach (var l in new[] { VegetationLevel.Low, VegetationLevel.High })
                Assert.AreEqual(l, VegetationQuality.Parse(VegetationQuality.ToStored(l)));
            Assert.IsNull(VegetationQuality.Parse(null));
            Assert.IsNull(VegetationQuality.Parse("ultra"));
            Assert.AreEqual(0, VegetationQuality.WallBudget(VegetationLevel.Low, true), "LOW keeps the phase-1 forest");
            foreach (bool gpu in new[] { true, false })
                Assert.LessOrEqual(VegetationQuality.ForestBudget + VegetationQuality.WallBudget(VegetationLevel.High, gpu), VegetationRenderer.CapacityFor(gpu));
            Assert.AreEqual(0f, VegetationQuality.FloorReach(VegetationLevel.Low));
        }

        [Test]
        public void TheWallIsFullNearTheRoadFadesOutAndIsOffOnLow()
        {
            float b = VegetationQuality.EdgeBoost(VegetationLevel.High);
            Assert.Greater(b, 1f);
            Assert.AreEqual(b, VegetationQuality.EdgeMultiplier(5f, b), 1e-5f);
            Assert.AreEqual(b, VegetationQuality.EdgeMultiplier(VegetationQuality.EdgeFull, b), 1e-5f);
            Assert.AreEqual((b + 1) / 2, VegetationQuality.EdgeMultiplier((VegetationQuality.EdgeFull + VegetationQuality.EdgeEnd) / 2, b), 1e-5f);
            Assert.AreEqual(1f, VegetationQuality.EdgeMultiplier(VegetationQuality.EdgeEnd, b), 1e-5f);
            Assert.AreEqual(1f, VegetationQuality.EdgeMultiplier(5f, VegetationQuality.EdgeBoost(VegetationLevel.Low)), 1e-5f);
        }

        /// <summary>A 256 m square of closed spruce forest with a road band along x = 128 m (mask cells), scattered at the given wall boost.</summary>
        static (int near, int far, int total) Scatter(float boost)
        {
            const int res = 16, n = 33;   // 16 cover cells of 16 m; a 33 × 33 height / mask grid of 8 m
            var cover = new NativeArray<Color32>(res * res, Allocator.TempJob);
            var heights = new NativeArray<float>(n * n, Allocator.TempJob);
            var mask = new NativeArray<byte>(n * n, Allocator.TempJob);
            var outp = new NativeArray<TreeInstance>(20000, Allocator.TempJob);
            var count = new NativeArray<int>(1, Allocator.TempJob);
            for (int k = 0; k < cover.Length; k++) cover[k] = new Color32(LandcoverSplat.SpeciesSpruce * 64, 255, LandcoverSplat.Forest * LandcoverSplat.ClassStep, 255);
            for (int k = 0; k < heights.Length; k++) heights[k] = 200f;
            for (int j = 0; j < n; j++) mask[j * n + 16] = 255;   // the road: the column at x = 128 m
            var job = new ScatterJob
            {
                Res = res, N = n, Capacity = outp.Length, CellM = 8f, CoverCell = 16f, Density = 1f, TreeLine = 1000f, SnowLine = 1300f, Scale = 1f, Seed = 7,
                EdgeBoost = boost, Cover = cover, Heights = heights, Mask = mask, Out = outp, Count = count,
            };
            job.Run();
            int near = 0, far = 0;
            for (int i = 0; i < count[0]; i++)
            {
                float d = math.abs(outp[i].Pos.x - 128f);
                if (d < 32f) near++; else if (d > 80f) far++;
            }
            var result = (near, far, count[0]);
            var field = ScatterJob.EdgeField(mask, n, 8f, Allocator.Temp);
            Assert.Greater(ScatterJob.EdgeAt(field, n, 8f, new float2(8, 8)), VegetationQuality.EdgeEnd, "120 m from the road: beyond the wall");
            Assert.AreEqual(16f, ScatterJob.EdgeAt(field, n, 8f, new float2(144, 100)), 0.01f, "16 m from the road");
            Assert.AreEqual(0f, ScatterJob.EdgeAt(field, n, 8f, new float2(128, 40)), 0.01f, "on it");
            field.Dispose();
            cover.Dispose(); heights.Dispose(); mask.Dispose(); outp.Dispose(); count.Dispose();
            return result;
        }

        [Test]
        public void TheScatterPutsAWallOfTreesAlongTheRoadOnHighOnly()
        {
            var low = Scatter(0f);
            var high = Scatter(VegetationQuality.EdgeBoost(VegetationLevel.High));
            // Same area on both sides: the band within 32 m (64 m wide) vs beyond 80 m (2 × 48 m wide).
            Assert.Greater(high.near, 2 * low.near, $"the wall: {high.near} trees within 32 m on HIGH, {low.near} on LOW");
            Assert.AreEqual(low.far, high.far, "the forest behind the wall is the same");
            Assert.Greater(high.near / 64f, 2f * high.far / 96f, "denser at the road than in the stand");
        }

        [Test]
        public void TheBudgetCountsTheWallAndKeepsTheTileInsideIt()
        {
            const int res = 128;
            var cover = new NativeArray<Color32>(res * res, Allocator.Temp);
            for (int k = 0; k < cover.Length; k++) cover[k] = new Color32(LandcoverSplat.SpeciesSpruce * 64, 255, LandcoverSplat.Forest * LandcoverSplat.ClassStep, 255);
            float plain = LandcoverSplat.Budget(cover, res, (i, j) => true, 12000, 1f);
            float wall = LandcoverSplat.Budget(cover, res, (i, j) => true, 12000, 1f, (i, j) => i == 16, 3f, 8000, out float roomy);
            Assert.AreEqual(plain, wall, 1e-6f, "the wall never thins the forest behind it");
            Assert.AreEqual(1f, roomy, 1e-6f, "one road's wall fits an 8000-tree wall budget");
            LandcoverSplat.Budget(cover, res, (i, j) => true, 12000, 1f, (i, j) => true, 3f, 1000, out float tight);
            Assert.Less(tight, 0.5f, "a wall along every square is shrunk to its budget");
            Assert.Greater(tight, 0f);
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
