using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;

namespace Rally.World
{
    /// <summary>
    /// A tree's LOD by its distance and the cross-fade before each switch (tasks/trees_verge_realism_20261210.md, phase 1): in the
    /// last <see cref="Band"/> metres before a switch (10 % of its distance, at least 8 m) the tree is drawn by both LODs and
    /// Rally/Tree keeps complementary dithered shares of the pixels (<see cref="Coverage"/>), so a switch is a short dissolve, not a
    /// pop; the far LOD fades out the same way before the draw distance. Scatter.compute's Cull and Tree.shader are the twins.
    /// </summary>
    public static class TreeLod
    {
        public const float BandShare = 0.1f, MinBand = 8f;

        public static float Band(float edge) => math.max(MinBand, BandShare * edge);

        /// <summary>
        /// The distance a tree's LOD goes by: a small tree shows its detail from closer up, so a half-size birch switches at half the
        /// distance (2026-12-23: the woods' many small trees cost no more triangles than the few big ones did). The draw distance stays.
        /// </summary>
        public static float LodDistance(float d, float scale) => d / math.clamp(scale, 0.45f, 1f);

        /// <summary>
        /// Far woods in fewer, wider trees (2026-12-23): past 120 m a tree is drawn only while <see cref="Draw"/> of it is under this, 1 (and
        /// the fade's 0.05) falling to 0.15 at 700 m, where the crowns are <see cref="TreeVariety.Shape.Far"/> wider. Each tree dissolves at its own
        /// distance, so there is no ring and no pop. Four trees in five drawn are out there.
        /// </summary>
        public static float Keep(float d) => math.lerp(1f + KeepBand, 0.15f, math.saturate((d - 120f) / 580f));
        public const float KeepBand = 0.05f;
        /// <summary>A tree's own 0..1 for <see cref="Keep"/>, from its yaw: the one random number all three twins have.</summary>
        public static float Draw(float yaw) => math.frac(yaw * (8f / 6.2831853f));

        /// <summary>0 near … 3 the impostor, from the switch distances (xyz) of <see cref="VegetationSetSO.LodFor"/>.</summary>
        public static int Lod(float d, float4 ld) => d < ld.x ? 0 : d < ld.y ? 1 : d < ld.z ? 2 : 3;

        /// <summary>The tree is in the band before its LOD's switch, so the next LOD draws it too.</summary>
        public static bool InFadeBand(float d, float4 ld, int lod)
        {
            if (lod >= 3) return false;
            float e = ld[lod];
            return d >= e - Band(e);
        }

        /// <summary>The share of the dither values below which the outgoing LOD keeps a pixel: 1 before the band, 0 at the switch.</summary>
        public static float FadeT(float edge, float d) => math.saturate((edge - d) / Band(edge));

        /// <summary>The dither range [x, y) a LOD's bucket keeps (Tree.shader _LodFade): from the switch below it to the one above (the draw distance for the impostor).</summary>
        public static float2 KeepRange(int lod, float d, float4 ld)
            => new float2(lod > 0 ? FadeT(ld[lod - 1], d) : 0f, FadeT(lod < 3 ? ld[lod] : ld.w, d));

        /// <summary>The share of a tree's pixels that LOD draws at distance d.</summary>
        public static float Coverage(int lod, float d, float4 ld) { var r = KeepRange(lod, d, ld); return math.max(0f, r.y - r.x); }
    }

    /// <summary>
    /// CPU twin of Scatter.compute's Cull kernel for the WebGL 2 path: for every tree of the visible tiles, range +
    /// LOD by distance, a frustum test of its box, and the instance matrix written into its (species, LOD) bucket (and
    /// the next LOD's too in the cross-fade band, <see cref="TreeLod"/>).
    /// Pure math (no engine calls per tree), so it is Burst-compiled where Burst runs and plain IL2CPP on the web;
    /// VegetationRenderer used to do this loop with GeometryUtility.TestPlanesAABB and Matrix4x4.TRS per tree.
    /// </summary>
    [BurstCompile]
    public struct TreeCullJob : IJob
    {
        public int Capacity, MaxVisible, Lods, TileCount;
        public float3 CamPos;
        [ReadOnly] public NativeArray<TreeInstance> Instances;   // slots × Capacity
        [ReadOnly] public NativeArray<TreeBlock> Blocks;         // slots × TreeBlock.PerTile
        [ReadOnly] public NativeArray<float4> Origins;           // per slot: world xz of the tile origin
        [ReadOnly] public NativeArray<int> Tiles;                // the slots to visit (TileCount of them)
        [ReadOnly] public NativeArray<float4> Planes;            // 6 frustum planes, xyz normal (inward), w distance
        [ReadOnly] public NativeArray<float4> ProtoLod;          // per species: LOD 0/1/2 ends, draw distance
        public NativeArray<int> BucketCounts;
        /// <summary>One list for all buckets, one after the other (bucket b from <see cref="Starts"/>[b]), as long as what is drawn: a list a bucket of MaxVisible was 12.6 MB for some thousand trees (2026-12-28).</summary>
        public NativeArray<Matrix4x4> Matrices;
        public NativeArray<int> Starts;                          // one more than the buckets; the last: how many there was wanted room for (over Matrices.Length: grow and run again)
        public NativeArray<uint> Found;                          // as long as Matrices: instance | bucket << BucketShift
        const int BucketShift = 22;

        public void Execute()
        {
            for (int b = 0; b < BucketCounts.Length; b++) BucketCounts[b] = 0;
            float reach = 0; int wanted = 0;
            for (int p = 0; p < ProtoLod.Length; p++) reach = math.max(reach, ProtoLod[p].w);
            for (int ti = 0; ti < TileCount; ti++)
            {
                int s = Tiles[ti];
                float2 o = Origins[s].xy;
                int baseIdx = s * Capacity;
                for (int bi = 0; bi < TreeBlock.PerTile; bi++)
                {
                var block = Blocks[s * TreeBlock.PerTile + bi];
                if (block.Count == 0) continue;
                float3 lo = block.Lo + new float3(o.x - 12, 0, o.y - 12), hi = block.Hi + new float3(o.x + 12, 45, o.y + 12);   // the crowns round their feet
                if (math.distancesq(math.clamp(CamPos, lo, hi), CamPos) > reach * reach || !InFrustum((lo + hi) / 2, (hi - lo) / 2)) continue;
                for (int k = block.Start; k < block.Start + block.Count; k++)
                {
                    var t = Instances[baseIdx + k];
                    var world = new float3(t.Pos.x + o.x, t.Pos.y, t.Pos.z + o.y);
                    float d2 = math.distancesq(world, CamPos);
                    var ld = ProtoLod[(int)t.Species];
                    if (d2 > ld.w * ld.w || d2 > 14400f && TreeLod.Draw(t.Yaw) >= TreeLod.Keep(math.sqrt(d2))) continue;
                    float d = TreeLod.LodDistance(math.sqrt(d2), t.Scale);
                    int lod = TreeLod.Lod(d, ld);
                    int b = (int)t.Species * Lods + lod;
                    bool fade = TreeLod.InFadeBand(d, ld, lod);   // also drawn by the next LOD, dithered (Tree.shader _LodFade)
                    if (BucketCounts[b] >= MaxVisible && (!fade || BucketCounts[b + 1] >= MaxVisible)) continue;
                    if (!InFrustum(world + new float3(0, 13 * t.Scale, 0), new float3(13, 15, 13) * t.Scale)) continue;   // up to 28 m × scale: the tallest shapes, the widest far crowns (TreeVariety)
                    if (BucketCounts[b] < MaxVisible) wanted = Put(wanted, b, baseIdx + k);
                    if (fade && BucketCounts[b + 1] < MaxVisible) wanted = Put(wanted, b + 1, baseIdx + k);
                }
                }
            }
            int at = 0;
            for (int b = 0; b < BucketCounts.Length; b++) { Starts[b] = at; at += BucketCounts[b]; }
            Starts[BucketCounts.Length] = wanted;
            if (wanted > Found.Length) return;
            for (int k = 0; k < wanted; k++)
            {
                int b = (int)(Found[k] >> BucketShift), i = (int)(Found[k] & ((1u << BucketShift) - 1));
                var t = Instances[i]; float2 o = Origins[i / Capacity].xy;
                Matrices[Starts[b]++] = float4x4.TRS(new float3(t.Pos.x + o.x, t.Pos.y, t.Pos.z + o.y), quaternion.RotateY(t.Yaw), new float3(t.Scale));
            }
            for (int b = 0; b < BucketCounts.Length; b++) Starts[b] -= BucketCounts[b];
        }

        int Put(int n, int bucket, int instance)
        {
            if (n < Found.Length) Found[n] = (uint)instance | (uint)bucket << BucketShift;
            BucketCounts[bucket]++;
            return n + 1;
        }

        /// <summary>Box (centre, half extents) against the six planes: outside when fully behind any one.</summary>
        public bool InFrustum(float3 c, float3 e)
        {
            for (int p = 0; p < 6; p++)
            {
                var pl = Planes[p];
                if (math.dot(pl.xyz, c) + pl.w + math.dot(math.abs(pl.xyz), e) < 0) return false;
            }
            return true;
        }
    }
}
