using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Rally.World;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;
using TreeInstance = Rally.World.TreeInstance;

namespace Rally.Tests.World
{
    /// <summary>
    /// The dense wood near the car (VegetationRenderer.Near.cs; owner 31 Dec 2026: "density of forest is wrong. Typically not dense enough"): what a tile's budget leaves out is planted
    /// round the car in blocks, by the same lot and the same rules.
    /// </summary>
    public class NearWoodTests
    {
        const int Res = 32, N = 65;   // 512 m of 16 m cells, an 8 m height and mask grid

        static List<TreeInstance> Scatter(float baseTrees, float fullTrees, bool near, bool road, List<PathMask.Line> paths = null)
        {
            var cover = new NativeArray<Color32>(Res * Res, Allocator.TempJob); var full = new NativeArray<byte>(Res * Res, Allocator.TempJob);
            for (int k = 0; k < cover.Length; k++) { cover[k] = new Color32((byte)(LandcoverSplat.SpeciesSpruce * 64 + 24), 230, LandcoverSplat.Forest * LandcoverSplat.ClassStep, ForestCover.Code(baseTrees)); full[k] = ForestCover.Code(fullTrees); }
            var heights = new NativeArray<float>(N * N, Allocator.TempJob); for (int k = 0; k < heights.Length; k++) heights[k] = 200;
            var mask = new NativeArray<byte>(N * N, Allocator.TempJob); if (road) for (int j = 0; j < N; j++) mask[j * N + 32] = 255;
            var bits = new NativeArray<uint>(PathMask.Words, Allocator.TempJob); if (paths != null) PathMask.Fill(bits, paths);
            var o = new NativeArray<TreeInstance>(20000, Allocator.TempJob); var count = new NativeArray<int>(1, Allocator.TempJob); var all = new List<TreeInstance>();
            for (int b = 0; b < (near ? Res / TreeBlock.Cells * (Res / TreeBlock.Cells) : 1); b++)
            {
                new ScatterJob
                {
                    Near = near, Block = b, Full = full, Res = Res, N = N, Capacity = near ? 1024 : o.Length, CellM = 8f, CoverCell = 16f, Density = 1f, TreeLine = 1100f, SnowLine = 2200f, Scale = 1f, Seed = 7,
                    Cover = cover, Heights = heights, Mask = mask, Out = o, Count = count, Paths = paths != null ? bits : default,
                }.Run();
                for (int k = 0; k < count[0]; k++) all.Add(o[k]);
            }
            cover.Dispose(); full.Dispose(); heights.Dispose(); mask.Dispose(); bits.Dispose(); o.Dispose(); count.Dispose();
            return all;
        }
        static List<int3> Places(IEnumerable<TreeInstance> t) => t.Select(x => (int3)math.round(new float3(x.Pos.x * 100, x.Pos.z * 100, x.Scale * 1000))).OrderBy(p => p.x).ThenBy(p => p.y).ThenBy(p => p.z).ToList();

        [Test]
        public void TheTilesTreesAndTheNearWoodAreTheWholeWood_NoneTwiceNoneMissing()
        {
            var tile = Scatter(1.1f, 8.3f, false, false); var near = Scatter(1.1f, 8.3f, true, false); var whole = Scatter(8.3f, 8.3f, false, false);
            Assert.Greater(near.Count, 5 * tile.Count); Assert.AreEqual(whole.Count, tile.Count + near.Count);
            CollectionAssert.AreEqual(Places(whole), Places(tile.Concat(near)));
            Assert.IsTrue(tile.All(t => TreeLod.Draw(t.Yaw) < 0.5f) && near.All(t => TreeLod.Draw(t.Yaw) > 0.5f), "the near wood thins out first (TreeLod.Keep)");
            Assert.AreEqual(0, Scatter(8.3f, 8.3f, true, false).Count, "nothing to add where the tile holds them all");
        }

        [Test]
        public void NoTreeOfTheNearWoodOnARoadOrAPath()
        {
            var near = Scatter(0.5f, 9f, true, true); Assert.Greater(near.Count, 5000 / 2);
            Assert.AreEqual(0, near.Count(t => math.abs(t.Pos.x - 256f) < 4f), "on the road band");
            var path = new List<PathMask.Line> { new PathMask.Line { Points = new List<float2> { new float2(-20, 100), new float2(540, 100) }, Width = 3f } };
            Assert.Greater(Scatter(0.5f, 9f, true, false).Count(t => math.abs(t.Pos.z - 100f) < 1.5f), 20); Assert.AreEqual(0, Scatter(0.5f, 9f, true, false, path).Count(t => math.abs(t.Pos.z - 100f) < 1.5f), "on the path");
        }

        [Test]
        public void TheWoodHasTheCrownsTheSurfaceModelShows()
        {
            // Treetops a hectare in closed wood, 16 948 plots of Kartverket's 1 m surface model: 12-16 m tall 342 (295-396), 16-20 m 283 (242-320), 20-25 m 217 (183-256).
            foreach (var (top, lo, hi) in new[] { (14f, 270f, 400f), (18f, 230f, 340f), (20.25f, 190f, 330f) })
                foreach (int sp in new[] { LandcoverSplat.SpeciesSpruce, LandcoverSplat.SpeciesPine, LandcoverSplat.SpeciesDeciduous })
                {
                    float ha = ForestCover.PerCell(sp, 0.92f, LandcoverSplat.Forest, (int)math.round(top / LandcoverSplat.CanopyStepM), 800f) / 0.0256f;
                    Assert.LessOrEqual(ha, hi * (sp == LandcoverSplat.SpeciesDeciduous ? 1.4f : 1f), $"species {sp}, {top} m"); if (sp == LandcoverSplat.SpeciesSpruce) Assert.GreaterOrEqual(ha, lo, $"{top} m");
                }
        }

        [Test]
        public void NoTreeUnderAPowerLine()
        {
            var power = new List<Rally.Geo.PowerLine>(); foreach (var (kind, n) in new[] { ("line", 100.0), ("minor_line", 300.0), ("cable", 440.0) }) { var l = new Rally.Geo.PowerLine { Kind = kind }; l.Points.Add(new Rally.Core.Utm33(1000 - 20, 5000 + n)); l.Points.Add(new Rally.Core.Utm33(1000 + 540, 5000 + n)); power.Add(l); }
            var strips = new List<PathMask.Line>(); PathMask.AddPowerLines(power, new Rally.Core.Utm33(1000, 5000), strips); Assert.AreEqual(2, strips.Count);
            foreach (bool wood in new[] { true, false })
            {
                var trees = Scatter(wood ? 0.5f : 9f, 9f, wood, false, strips);
                Assert.AreEqual(0, trees.Count(t => math.abs(t.Pos.z - 100f) < 14f), "a transmission line's clearing"); Assert.AreEqual(0, trees.Count(t => math.abs(t.Pos.z - 300f) < 4.5f), "a local line's");
                Assert.Greater(trees.Count(t => math.abs(t.Pos.z - 440f) < 4.5f), 50, "a cable lies in the ground");
            }
        }

        [Test]
        public void TreesOfACellKeepADistance()
        {
            var whole = Scatter(8f, 8f, false, false); int close = 0;
            for (int i = 0; i < 1500; i++) for (int j = i + 1; j < math.min(whole.Count, i + 12); j++) if (math.distance(whole[i].Pos.xz, whole[j].Pos.xz) < 1.5f) close++;
            Assert.Less(close, 60, "at random some 350 of 1 500 trees had a neighbour within 1.5 m");
        }

        [Test]
        public void ALinkMaySetTheReach()
        {
            Assert.AreEqual(new float2(90, 200), VegetationRenderer.ParseReach("90,200").Value); Assert.AreEqual(new float2(100, 200), VegetationRenderer.ParseReach("200").Value); Assert.AreEqual(float2.zero, VegetationRenderer.ParseReach("0").Value);
            foreach (var no in new[] { null, "", "x", "200,90", "80,80", "-5,20", "1,2,3" }) Assert.IsNull(VegetationRenderer.ParseReach(no), no);
        }

        [Test]
        public void TheReachHoldsNoMoreTreesThanATile()
        {
            foreach (bool phone in new[] { true, false })
            {
                float r = VegetationQuality.NearWood(VegetationLevel.High, phone).y, ha = math.PI * r * r / 1e4f;
                Assert.Less(ha * 340f, VegetationQuality.Room(phone), "a closed wood within the reach");
                Assert.Less(VegetationQuality.NearWood(VegetationLevel.Low, phone).y, r, "a slow device draws the reach in"); Assert.Greater(VegetationQuality.NearWood(VegetationLevel.Low, phone).x, 60f, "not the density by the road");
            }
        }
    }
}
