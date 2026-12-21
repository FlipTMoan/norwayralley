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
    /// <summary>The mountain shrub belt (ShrubBelt, ScatterJob.ScatterBelt; owner 2026-12-21): band, density, heights, birch share, where not, throttling.</summary>
    public class ShrubBeltTests
    {
        const int Res = 32, N = 65;   // 32 cover cells of 16 m (512 m square); a 65 × 65 height / mask grid of 8 m
        const float TreeLine = 1100f, SnowLine = 2200f, Area = 512f * 512f;

        /// <summary>A 512 m square of one cover class at a height given per grid column (x), scattered with the belt on.</summary>
        static List<TreeInstance> Scatter(byte cls, System.Func<int, float> heightAtColumn, float belt = 1f, float density = 1f, float snowLine = SnowLine,
                                          System.Func<int, int, byte> alpha = null, float budgetScale = 1f, bool road = false)
        {
            var cover = new NativeArray<Color32>(Res * Res, Allocator.TempJob);
            var heights = new NativeArray<float>(N * N, Allocator.TempJob);
            var mask = new NativeArray<byte>(N * N, Allocator.TempJob);
            var outp = new NativeArray<TreeInstance>(40000, Allocator.TempJob);
            var count = new NativeArray<int>(1, Allocator.TempJob);
            for (int j = 0; j < Res; j++)
                for (int i = 0; i < Res; i++)
                    cover[j * Res + i] = new Color32(0, 0, (byte)(cls * LandcoverSplat.ClassStep), alpha != null ? alpha(i, j) : (byte)255);
            for (int j = 0; j < N; j++)
                for (int i = 0; i < N; i++)
                {
                    heights[j * N + i] = heightAtColumn(i);
                    if (road && i == 32) mask[j * N + i] = 255;   // a road band along x = 256 m
                }
            new ScatterJob
            {
                Res = Res, N = N, Capacity = outp.Length, CellM = 8f, CoverCell = 16f, Density = density, TreeLine = TreeLine, SnowLine = snowLine,
                Scale = 1f, Seed = 11, Belt = belt, BudgetScale = budgetScale, Cover = cover, Heights = heights, Mask = mask, Out = outp, Count = count,
            }.Run();
            var list = new List<TreeInstance>();
            for (int k = 0; k < count[0]; k++) list.Add(outp[k]);
            cover.Dispose(); heights.Dispose(); mask.Dispose(); outp.Dispose(); count.Dispose();
            return list;
        }

        static float Flat(int column) => TreeLine;

        [Test]
        public void TheBeltFollowsTheTreeLineFromHundredUnderToHundredOver()
        {
            Assert.AreEqual(0f, ShrubBelt.Weight(TreeLine - 101f, TreeLine, SnowLine));
            Assert.AreEqual(0f, ShrubBelt.Weight(TreeLine - 100f, TreeLine, SnowLine));
            Assert.AreEqual(1f, ShrubBelt.Weight(TreeLine - 75f, TreeLine, SnowLine), 1e-5f);
            Assert.AreEqual(1f, ShrubBelt.Weight(TreeLine, TreeLine, SnowLine), 1e-5f);
            Assert.AreEqual(1f, ShrubBelt.Weight(TreeLine + 75f, TreeLine, SnowLine), 1e-5f);
            Assert.AreEqual(0f, ShrubBelt.Weight(TreeLine + 100f, TreeLine, SnowLine));
            Assert.AreEqual(0f, ShrubBelt.Weight(TreeLine + 101f, TreeLine, SnowLine));
            float south = LandcoverSplat.TreeLine(61.0), north = LandcoverSplat.TreeLine(69.6);
            Assert.AreEqual(1f, ShrubBelt.Weight(1100f, south, LandcoverSplat.SnowLine(61.0)), 1e-5f, "1000–1200 m in the south");
            Assert.AreEqual(0f, ShrubBelt.Weight(1100f, north, LandcoverSplat.SnowLine(69.6)), "lower in the north");
            Assert.Greater(ShrubBelt.Weight(north, north, LandcoverSplat.SnowLine(69.6)), 0.99f, "around Tromsø's own tree line");

            // A slope from tree line − 130 m to + 130 m across the square: every plant inside the band.
            var ramp = Scatter(LandcoverSplat.Open, i => TreeLine - 130f + 260f * i / (N - 1));
            Assert.Greater(ramp.Count, 1000);
            foreach (var t in ramp) Assert.That(t.Pos.y, Is.InRange(TreeLine - ShrubBelt.Below, TreeLine + ShrubBelt.Above), "only in the belt");
        }

        [Test]
        public void ScatteredClumpsOfHalfToOneMetreShrubsAboutOnePer50SquareMetresAndAnOddSmallBirch()
        {
            var plants = Scatter(LandcoverSplat.Open, Flat);
            float perM2 = plants.Count / Area;
            int birches = 0;
            var pts = new List<float2>();
            foreach (var t in plants)
            {
                if (t.Species == VegetationSetSO.MountainBirch)
                {
                    birches++;
                    Assert.That(t.Scale * ScatterJob.ProtoHeight[VegetationSetSO.MountainBirch], Is.InRange(2.4f - 1e-3f, 3.3f + 1e-3f), "small birch");
                }
                else
                {
                    Assert.AreEqual((uint)VegetationSetSO.Shrub, t.Species);
                    Assert.That(t.Scale * ScatterJob.ProtoHeight[VegetationSetSO.Shrub], Is.InRange(0.6f - 1e-3f, 0.8f + 1e-3f), "0.6–0.8 m, ±25 % in the shader: 0.45–1.0 m");
                }
                pts.Add(t.Pos.xz);
            }
            var nearest = new List<float>();
            for (int a = 0; a < pts.Count; a++)
            {
                float best = float.MaxValue;
                for (int b = 0; b < pts.Count; b++) if (a != b) best = math.min(best, math.distancesq(pts[a], pts[b]));
                nearest.Add(math.sqrt(best));
            }
            nearest.Sort();
            float median = nearest[nearest.Count / 2];
            float birchShare = birches / (float)plants.Count;
            TestContext.WriteLine($"{plants.Count} plants, 1 per {1f / perM2:0} m², birch {birchShare:P1}, median nearest neighbour {median:0.0} m (even spread: ~3.5 m)");
            Assert.That(perM2, Is.InRange(1f / 60f, 1f / 42f), "about one per 50 m²");
            Assert.That(birchShare, Is.InRange(1f / 45f, 1f / 20f), "about one in 30 a mountain birch");
            Assert.Less(median, 2.2f, "in clumps, with open heath between");
        }

        [Test]
        public void NothingOnRockBogWaterFieldsMeadowsBuiltLandGlaciersSnowOrRoads()
        {
            foreach (byte cls in new[] { LandcoverSplat.Rock, LandcoverSplat.Wetland, LandcoverSplat.Water, LandcoverSplat.Field, LandcoverSplat.Pasture,
                                         LandcoverSplat.Built, LandcoverSplat.Residential, LandcoverSplat.Glacier })
                Assert.AreEqual(0, Scatter(cls, Flat).Count, $"class {cls}");
            Assert.Greater(Scatter(LandcoverSplat.Scrub, Flat).Count, 1000, "heath");
            Assert.Greater(Scatter(LandcoverSplat.Forest, Flat).Count, 1000, "open forest");
            Assert.AreEqual(0, Scatter(LandcoverSplat.Open, Flat, snowLine: TreeLine + 100f).Count, "under the snow");
            Assert.AreEqual(0, Scatter(LandcoverSplat.Open, Flat, belt: 0f).Count, "belt off: as before");
            foreach (var t in Scatter(LandcoverSplat.Open, Flat, road: true))
                Assert.Greater(math.abs(t.Pos.x - 256f), 3f, "not on the road band");
        }

        [Test]
        public void TheBeltIsThrottledWithTheVegetationLevelAndTheTreeDensity()
        {
            int high = Scatter(LandcoverSplat.Open, Flat, ShrubBelt.Share(VegetationLevel.High)).Count;
            int low = Scatter(LandcoverSplat.Open, Flat, ShrubBelt.Share(VegetationLevel.Low)).Count;
            int half = Scatter(LandcoverSplat.Open, Flat, density: 0.5f).Count;
            TestContext.WriteLine($"HIGH {high}, LOW {low}, density 0.5 {half}");
            Assert.Less(low, high * 0.5f, "QUALITY's dense vegetation off (LOW, or AUTO on a slow machine): fewer than half");
            Assert.Greater(low, 0, "but not none");
            Assert.AreEqual(0.5f, half / (float)high, 0.08f, "the world's tree density scales it");
        }

        [Test]
        public void TheBeltTakesTheRoomTheForestLeavesAndOnlyInTheRoadCorridor()
        {
            var cover = new NativeArray<Color32>(Res * Res, Allocator.Temp);
            for (int k = 0; k < cover.Length; k++) cover[k] = new Color32(0, 0, LandcoverSplat.Open * LandcoverSplat.ClassStep, 255);
            const int capacity = 800, wall = 200;
            float perCell = ShrubBelt.PerCell(16f);
            float scale = LandcoverSplat.Budget(cover, Res, (i, j) => i < 16, capacity, 1f, null, 0f, wall, out _, k => perCell, out float beltScale);
            Assert.AreEqual(1f, scale, "no forest here: nothing to thin");
            Assert.Less(beltScale, 1f, "a 256 × 512 m corridor of belt holds ~2600 plants: thinned to the store (800 + 200)");
            var alpha = new byte[Res * Res];
            for (int k = 0; k < cover.Length; k++) alpha[k] = cover[k].a;
            var plants = Scatter(LandcoverSplat.Open, Flat, belt: beltScale, alpha: (i, j) => alpha[j * Res + i], budgetScale: scale);
            TestContext.WriteLine($"belt scale {beltScale:0.00}: {plants.Count} plants (store {capacity + wall})");
            Assert.LessOrEqual(plants.Count, capacity + wall, "the budget holds");
            Assert.Greater(plants.Count, (capacity + wall) * 0.6f, "and is used");
            foreach (var t in plants) Assert.Less(t.Pos.x, 256f + ShrubBelt.ClumpRadius, "none outside the road corridor (a 1 m shrub is not drawn past 350 m)");

            // A closed forest that fills the forest budget: the belt never thins it, it gets only what is left.
            for (int k = 0; k < cover.Length; k++) cover[k] = new Color32(64, 255, LandcoverSplat.Forest * LandcoverSplat.ClassStep, 255);
            float plain = LandcoverSplat.Budget(cover, Res, (i, j) => i < 16, capacity, 1f, null, 0f, wall, out _);
            float withBelt = LandcoverSplat.Budget(cover, Res, (i, j) => i < 16, capacity, 1f, null, 0f, wall, out _, k => perCell, out float leftOver);
            Assert.AreEqual(plain, withBelt, 1e-6f, "the forest's scale is the same with the belt");
            Assert.Less(leftOver, 0.1f, "the belt gets the wall's unused room only");
            cover.Dispose();
        }
    }
}
