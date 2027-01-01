using NUnit.Framework;
using Rally.World;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;
using TreeInstance = Rally.World.TreeInstance;

namespace Rally.Tests.World
{
    public class TreeCullJobTests
    {
        [Test]
        public void BinsByLodAndDropsTreesOutOfViewOrRange()
        {
            const int cap = 8, lods = 4, maxVisible = 4, species = 1;
            var inst = new NativeArray<TreeInstance>(cap, Allocator.TempJob);
            var blocks = new NativeArray<TreeBlock>(TreeBlock.PerTile, Allocator.TempJob);
            var origins = new NativeArray<float4>(1, Allocator.TempJob);
            var tiles = new NativeArray<int>(1, Allocator.TempJob);
            var planes = new NativeArray<float4>(6, Allocator.TempJob);
            var lod = new NativeArray<float4>(species, Allocator.TempJob);
            var bucketCounts = new NativeArray<int>(species * lods, Allocator.TempJob);
            var matrices = new NativeArray<Matrix4x4>(species * lods * maxVisible, Allocator.TempJob); var starts = new NativeArray<int>(species * lods + 1, Allocator.TempJob); var found = new NativeArray<uint>(species * lods * maxVisible, Allocator.TempJob);
            // Tile origin (100, 0): trees at local z 10 (LOD 0), 60 (LOD 1), 150 (LOD 2), 400 (impostor), 2000 (out of range), z −50 (behind).
            float[] z = { 10, 60, 150, 400, 2000, -50 };
            for (int i = 0; i < z.Length; i++) inst[i] = new TreeInstance { Pos = new float3(-100, 0, z[i]), Scale = 1, Yaw = 0.04f };
            blocks[3] = new TreeBlock { Start = 0, Count = z.Length, Lo = new float3(-100, 0, -50), Hi = new float3(0, 0, 2000) }; origins[0] = new float4(100, 0, 0, 0); tiles[0] = 0;
            lod[0] = new float4(40, 100, 300, 900);
            // A wide frustum looking along +z from the origin: only the near plane z > 0 matters.
            planes[0] = new float4(0, 0, 1, 0);
            for (int p = 1; p < 6; p++) planes[p] = new float4(0, 1, 0, 1e5f);
            var job = new TreeCullJob
            {
                Capacity = cap, MaxVisible = maxVisible, TileCount = 1, CamPos = float3.zero,
                Instances = inst, Blocks = blocks, Origins = origins, Tiles = tiles, Planes = planes, ProtoLod = lod,
                BucketCounts = bucketCounts, Matrices = matrices, Starts = starts, Found = found,
            };
            job.Run();
            CollectionAssert.AreEqual(new[] { 1, 1, 1, 1 }, bucketCounts.ToArray());
            var m = matrices[starts[1]];   // LOD 1: the tree at z 60
            Assert.AreEqual(60f, m.m23, 1e-4f);
            Assert.AreEqual(0f, m.m03, 1e-4f);
            var expected = Matrix4x4.TRS(new Vector3(0, 0, 60), Quaternion.Euler(0, math.degrees(0.04f), 0), Vector3.one);
            for (int i = 0; i < 16; i++) Assert.AreEqual(expected[i], m[i], 1e-4f);
            inst.Dispose(); blocks.Dispose(); origins.Dispose(); tiles.Dispose(); planes.Dispose(); lod.Dispose(); bucketCounts.Dispose(); matrices.Dispose(); starts.Dispose(); found.Dispose();
        }

        [Test]
        public void ABlockOutOfRangeOrBehindTheCameraIsSkippedWhole()
        {
            // The boxes say where the trees are; a box that lies puts them out of the draw although their own places are in view.
            Assert.AreEqual(1, Drawn(new float3(0, 0, 50)));
            Assert.AreEqual(0, Drawn(new float3(0, 0, 1000)), "beyond the draw distance");
            Assert.AreEqual(0, Drawn(new float3(0, 0, -100)), "behind");
            Assert.AreEqual(1, Drawn(new float3(0, 0, -8)), "a crown can reach in");
        }

        static int Drawn(float3 at)
        {
            var inst = new NativeArray<TreeInstance>(1, Allocator.TempJob); inst[0] = new TreeInstance { Pos = new float3(0, 0, 50), Scale = 1 };
            var blocks = new NativeArray<TreeBlock>(TreeBlock.PerTile, Allocator.TempJob); blocks[0] = new TreeBlock { Start = 0, Count = 1, Lo = at, Hi = at };
            var origins = new NativeArray<float4>(1, Allocator.TempJob); var tiles = new NativeArray<int>(1, Allocator.TempJob);
            var planes = new NativeArray<float4>(6, Allocator.TempJob); var lod = new NativeArray<float4>(1, Allocator.TempJob); lod[0] = new float4(40, 100, 300, 900);
            var bucketCounts = new NativeArray<int>(4, Allocator.TempJob); var matrices = new NativeArray<Matrix4x4>(16, Allocator.TempJob); var starts = new NativeArray<int>(5, Allocator.TempJob); var found = new NativeArray<uint>(16, Allocator.TempJob);
            planes[0] = new float4(0, 0, 1, 0);
            for (int p = 1; p < 6; p++) planes[p] = new float4(0, 1, 0, 1e5f);
            new TreeCullJob { Capacity = 1, MaxVisible = 4, TileCount = 1, Instances = inst, Blocks = blocks, Origins = origins, Tiles = tiles, Planes = planes, ProtoLod = lod, BucketCounts = bucketCounts, Matrices = matrices, Starts = starts, Found = found }.Run();
            int n = 0; foreach (int c in bucketCounts) n += c;
            inst.Dispose(); blocks.Dispose(); origins.Dispose(); tiles.Dispose(); planes.Dispose(); lod.Dispose(); bucketCounts.Dispose(); matrices.Dispose(); starts.Dispose(); found.Dispose();
            return n;
        }

        /// <summary>Runs the job over trees at the given distances along +z (one species, LOD switches 40 / 100 / 300, draw distance 900).</summary>
        static int[] Bin(params float[] z)
        {
            const int lods = 4, maxVisible = 8;
            var inst = new NativeArray<TreeInstance>(z.Length, Allocator.TempJob);
            var blocks = new NativeArray<TreeBlock>(TreeBlock.PerTile, Allocator.TempJob);
            var origins = new NativeArray<float4>(1, Allocator.TempJob);
            var tiles = new NativeArray<int>(1, Allocator.TempJob);
            var planes = new NativeArray<float4>(6, Allocator.TempJob);
            var lod = new NativeArray<float4>(1, Allocator.TempJob);
            var bucketCounts = new NativeArray<int>(lods, Allocator.TempJob);
            var matrices = new NativeArray<Matrix4x4>(lods * maxVisible, Allocator.TempJob); var starts = new NativeArray<int>(5, Allocator.TempJob); var found = new NativeArray<uint>(lods * maxVisible, Allocator.TempJob);
            for (int i = 0; i < z.Length; i++) inst[i] = new TreeInstance { Pos = new float3(0, 0, z[i]), Scale = 1 };
            blocks[3] = new TreeBlock { Start = 0, Count = z.Length, Lo = new float3(-100, 0, -50), Hi = new float3(0, 0, 2000) };
            lod[0] = new float4(40, 100, 300, 900);
            planes[0] = new float4(0, 0, 1, 0);
            for (int p = 1; p < 6; p++) planes[p] = new float4(0, 1, 0, 1e5f);
            new TreeCullJob
            {
                Capacity = z.Length, MaxVisible = maxVisible, TileCount = 1, CamPos = float3.zero,
                Instances = inst, Blocks = blocks, Origins = origins, Tiles = tiles, Planes = planes, ProtoLod = lod,
                BucketCounts = bucketCounts, Matrices = matrices, Starts = starts, Found = found,
            }.Run();
            var result = bucketCounts.ToArray();
            inst.Dispose(); blocks.Dispose(); origins.Dispose(); tiles.Dispose(); planes.Dispose(); lod.Dispose(); bucketCounts.Dispose(); matrices.Dispose(); starts.Dispose(); found.Dispose();
            return result;
        }

        [Test]
        public void ATreeInTheBandBeforeASwitchIsDrawnByBothLods_OutsideByOne()
        {
            // Bands: 32–40 (8 m minimum), 90–100 (10 %), 270–300; the impostor fades out over 810–900 but has no next LOD.
            CollectionAssert.AreEqual(new[] { 1, 0, 0, 0 }, Bin(20), "LOD 0 only");
            CollectionAssert.AreEqual(new[] { 1, 1, 0, 0 }, Bin(36), "0 → 1 band");
            CollectionAssert.AreEqual(new[] { 0, 1, 0, 0 }, Bin(60), "LOD 1 only");
            CollectionAssert.AreEqual(new[] { 0, 1, 1, 0 }, Bin(95), "1 → 2 band");
            CollectionAssert.AreEqual(new[] { 0, 0, 1, 1 }, Bin(280), "2 → impostor band");
            CollectionAssert.AreEqual(new[] { 0, 0, 0, 1 }, Bin(850), "impostor fading out");
            CollectionAssert.AreEqual(new[] { 0, 0, 0, 0 }, Bin(901), "beyond the draw distance");
        }

        [Test]
        public void FarWoodsAreDrawnInFewerTreesFromNoneMissingAt120M()
        {
            var rnd = new Unity.Mathematics.Random(3);
            foreach (var near in new[] { float2.zero, new float2(130, 260), new float2(180, 350) })
            {
                float Kept(float d, bool wood) { int k = 0; for (int i = 0; i < 4000; i++) if (TreeLod.Draw(TreeLod.Yaw(rnd.NextFloat(), wood)) < TreeLod.Keep(d, near)) k++; return k / 4000f; }
                Assert.AreEqual(1f, Kept(100f, false)); Assert.AreEqual(1f, Kept(120f, false), "none of a tile's trees missing up to 120 m");
                Assert.AreEqual(0.15f, Kept(700f, false), 0.03f); Assert.AreEqual(0.15f, Kept(1000f, false), 0.03f);
                if (near.y > 0) { Assert.AreEqual(1f, Kept(near.x, true), 1e-3f, "the near wood is whole up to its reach"); Assert.AreEqual(0f, Kept(near.y, true), "and gone at its end"); }
                float last = 2f;
                for (float d = 0; d <= 1000f; d += 5f) { float k = TreeLod.Keep(d, near); Assert.LessOrEqual(k, last + 1e-5f); Assert.Less(last - k, last > 1.5f ? 2f : 0.045f, "no step"); last = k; }
            }
            Assert.AreEqual(TreeLod.Draw(4f), TreeLod.Draw(4f - 2 * math.PI), 1e-3f, "the shader reads the yaw back as -pi..pi");
        }

        [Test]
        public void ASmallTreeSwitchesCloserUp()
        {
            Assert.AreEqual(100f, TreeLod.LodDistance(100f, 1.4f), 1e-4f, "a big tree: as before");
            Assert.AreEqual(200f, TreeLod.LodDistance(100f, 0.5f), 1e-4f);
            Assert.AreEqual(100f / 0.45f, TreeLod.LodDistance(100f, 0.1f), 1e-3f, "at most to 45 % of the distance");
        }

        [Test]
        public void TheTwoLodsOfABandShareThePixelsWithoutGapOrOverlap()
        {
            var ld = new float4(40, 100, 300, 900);
            for (float d = 0; d < 800; d += 0.5f)
            {
                float sum = 0;
                for (int l = 0; l < 4; l++)
                {
                    float c = TreeLod.Coverage(l, d, ld);
                    if (c > 0) Assert.IsTrue(l == TreeLod.Lod(d, ld) || (l == TreeLod.Lod(d, ld) + 1 && TreeLod.InFadeBand(d, ld, l - 1)),
                                             $"LOD {l} draws at {d} m but the cull does not put the tree in its bucket");
                    sum += c;
                }
                Assert.AreEqual(1f, sum, 1e-5f, $"coverage at {d} m");
            }
            Assert.AreEqual(1f, TreeLod.Coverage(0, 31.9f, ld), 1e-6f, "before the band: all LOD 0");
            Assert.AreEqual(0.5f, TreeLod.Coverage(0, 36f, ld), 1e-5f, "half way through the 8 m band");
            Assert.AreEqual(0.5f, TreeLod.Coverage(3, 855f, ld), 1e-5f, "the impostor half gone 45 m before the draw distance");
            Assert.AreEqual(0f, TreeLod.Coverage(3, 900f, ld), 1e-6f);
        }

        /// <summary>One list for all buckets: too short, the job says how long it must be and draws nothing past its end; long enough, every tree stands in its bucket once.</summary>
        [Test]
        public void AShortListSaysHowLongItMustBe()
        {
            const int trees = 40, lods = 4;
            var inst = new NativeArray<TreeInstance>(trees, Allocator.TempJob); var blocks = new NativeArray<TreeBlock>(TreeBlock.PerTile, Allocator.TempJob);
            for (int k = 0; k < trees; k++) inst[k] = new TreeInstance { Pos = new float3(0, 0, 10 + k * 20), Scale = 1 };
            blocks[0] = new TreeBlock { Start = 0, Count = trees, Lo = new float3(0, 0, 10), Hi = new float3(0, 0, 10 + trees * 20) };
            var origins = new NativeArray<float4>(1, Allocator.TempJob); var tiles = new NativeArray<int>(1, Allocator.TempJob); var planes = new NativeArray<float4>(6, Allocator.TempJob);
            for (int p = 0; p < 6; p++) planes[p] = new float4(0, 1, 0, 1e6f);
            var lod = new NativeArray<float4>(1, Allocator.TempJob); lod[0] = new float4(40, 100, 300, 900);
            var counts = new NativeArray<int>(lods, Allocator.TempJob); var starts = new NativeArray<int>(lods + 1, Allocator.TempJob);
            int wanted = 0;
            foreach (int room in new[] { 8, 128 })
            {
                var matrices = new NativeArray<Matrix4x4>(room, Allocator.TempJob); var found = new NativeArray<uint>(room, Allocator.TempJob);
                new TreeCullJob
                {
                    Capacity = trees, MaxVisible = 64, TileCount = 1, CamPos = float3.zero, Instances = inst, Blocks = blocks, Origins = origins, Tiles = tiles, Planes = planes, ProtoLod = lod,
                    BucketCounts = counts, Matrices = matrices, Starts = starts, Found = found,
                }.Run();
                int sum = 0; foreach (int c in counts) sum += c;
                Assert.AreEqual(sum, starts[lods]); if (room == 8) { wanted = starts[lods]; Assert.Greater(wanted, room); }
                else
                {
                    Assert.AreEqual(wanted, sum); int at = 0;
                    for (int b = 0; b < lods; b++) { Assert.AreEqual(at, starts[b]); for (int k = 1; k < counts[b]; k++) Assert.Greater(matrices[at + k].m23, matrices[at + k - 1].m23, $"bucket {b}: its own trees, in order"); at += counts[b]; }
                }
                matrices.Dispose(); found.Dispose();
            }
            inst.Dispose(); blocks.Dispose(); origins.Dispose(); tiles.Dispose(); planes.Dispose(); lod.Dispose(); counts.Dispose(); starts.Dispose();
        }

        /// <summary>The index keeps a tree in 16 bytes: what comes back is the tree, to a millimetre in place and a centimetre in height.</summary>
        [Test]
        public void TheIndexGivesBackTheTree()
        {
            using var index = new TreeIndex(); var r = new Unity.Mathematics.Random(5); const int n = 500; var origin = new Rally.Core.Utm33(262144, 6649344);
            var trees = new NativeArray<TreeInstance>(n, Allocator.Temp); for (int k = 0; k < n; k++) trees[k] = new TreeInstance { Pos = new float3(r.NextFloat(0, 2048), r.NextFloat(0, 900), r.NextFloat(0, 2048)), Scale = r.NextFloat(0.3f, 1.6f), Species = 2 };
            index.AddTile(new TileKey(TileKind.Coarse, 128, 3247), origin, trees, n, null); Assert.AreEqual(n, index.Count);
            var hits = new NativeList<TreeHit>(Allocator.Temp);
            for (int k = 0; k < n; k++)
            {
                hits.Clear(); var u = new Rally.Core.Utm33(origin.E + trees[k].Pos.x, origin.N + trees[k].Pos.z); var w = Rally.Core.FloatingOrigin.ToWorldXZ(u); index.Query(w, 0.5f, hits); bool found = false;
                foreach (var h in hits) found |= math.abs(h.Position.x - u.E) < 1e-3 && math.abs(h.Position.y - u.N) < 1e-3 && h.GroundY == trees[k].Pos.y && math.abs(h.Height - 12f * trees[k].Scale) < 0.01f && math.abs(h.Radius - 0.25f * trees[k].Scale) < 1e-3f && h.Species == 2;
                Assert.IsTrue(found, $"tree {k}");
            }
            hits.Dispose(); trees.Dispose();
        }

        /// <summary>A block of the dense wood says where trees came or went, and nothing where there are none: the grass and bushes there are built again for it (2027-01-01).</summary>
        [Test]
        public void ANearBlockTellsOnlyWhereItsTreesChanged()
        {
            using var index = new TreeIndex(); var origin = new Rally.Core.Utm33(262144, 6649344); var block = new int2((int)(262144 / 128), (int)(6649344 / 128));
            var told = new System.Collections.Generic.List<Rally.Core.Bounds25833>(); index.NearChanged += told.Add;
            var trees = new NativeArray<TreeInstance>(3, Allocator.Temp);
            index.SetNear(block, 128, origin, trees, 3, null); index.SetNear(block, 128, origin, default, 0, null); Assert.AreEqual(0, told.Count, "a block without trees (scale 0)");
            trees[1] = new TreeInstance { Pos = new float3(40, 100, 70), Scale = 1 };   // in the second bucket of 32 m to the east, the third to the north
            index.SetNear(block, 128, origin, trees, 3, null); Assert.AreEqual(1, index.NearCount); Assert.AreEqual(1, told.Count);
            Assert.AreEqual((262176.0, 262208.0, 6649408.0, 6649440.0), (told[0].MinE, told[0].MaxE, told[0].MinN, told[0].MaxN));
            trees[1] = new TreeInstance { Pos = new float3(100, 100, 10), Scale = 1 }; index.SetNear(block, 128, origin, trees, 3, null);
            Assert.AreEqual((262176.0, 262272.0, 6649344.0, 6649440.0), (told[1].MinE, told[1].MaxE, told[1].MinN, told[1].MaxN), "where the old one stood and where the new one stands");
            index.SetNear(block, 128, origin, default, 0, null, false); Assert.AreEqual(0, index.NearCount); Assert.AreEqual(2, told.Count, "left behind the car");
            trees.Dispose();
        }
    }
}
