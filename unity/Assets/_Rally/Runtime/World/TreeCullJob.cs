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
        /// <remarks>
        /// The trees a tile holds have their number in 0-0.5, those of the dense wood near the car (VegetationRenderer.Near.cs) in 0.5-1 (<see cref="Yaw"/>): one curve thins both, first the
        /// near ones between <paramref name="near"/>.x and .y metres, then the tile's as before. Scatter.compute and Tree.shader (_TreeKeep) are the twins.
        /// </remarks>
        public static float Keep(float d, float2 near) => d < near.y ? math.lerp(1f + KeepBand, Far(near.y), math.saturate((d - near.x) / (near.y - near.x))) : Far(d);
        static float Far(float d) => 0.5f * math.lerp(1f + 2f * KeepBand, 0.15f, math.saturate((d - 120f) / 580f));
        public const float KeepBand = 0.025f;
        /// <summary>A tree's turn for a random 0-1, its <see cref="Draw"/> in the lower half (a tile's tree) or the upper (the near wood's).</summary>
        public static float Yaw(float u, bool near)
        {
            float t = u * 8f, f = math.frac(t);
            return (math.floor(t) + (near ? 0.505f : 0.005f) + 0.49f * f) * (6.2831853f / 8f);
        }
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
    /// The draws the trees are sorted into: three meshes for each of the first six species, two for each kind after them (they go to the far picture where the others take
    /// their third mesh), and ONE for the far pictures of all species (2026-12-26: one draw a species and level was 64 for 16 species, on the processor whether or not a
    /// tree was in it). Scatter.compute BucketOf, Room, Base are the twins.
    /// </summary>
    public static class TreeBuckets
    {
        const int FirstMeshes = 3, KindMeshes = 2, First = VegetationSetSO.FirstKinds;
        public static int Meshes(int species) => species < First ? FirstMeshes : KindMeshes;
        /// <summary>The first bucket of a species; of the number of species drawn: the far bucket.</summary>
        public static int Of(int species) => species < First ? species * FirstMeshes : First * FirstMeshes + (species - First) * KindMeshes;
        public static int Of(int species, int lod, int far) => lod < Meshes(species) ? Of(species) + lod : far;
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
        public int Capacity, MaxVisible, TileCount;
        /// <summary>Room of the buckets of the kinds after the first six (each a smaller share of a wood) and of the far bucket; 0 = as the others.</summary>
        public int KindVisible, FarVisible;
        /// <summary>Only the first six have meshes: the others are drawn with the nearest of them (TreeKinds.Nearest), and every tree takes its species along.</summary>
        public bool Six;
        public float3 CamPos;
        [ReadOnly] public NativeArray<TreeInstance> Instances;   // slots × Capacity
        [ReadOnly] public NativeArray<TreeBlock> Blocks;         // slots × TreeBlock.PerTile
        [ReadOnly] public NativeArray<float4> Origins;           // per slot: world xz of the tile origin
        [ReadOnly] public NativeArray<int> Tiles;                // the slots to visit (TileCount of them)
        /// <summary>The dense wood near the car (VegetationRenderer.Near.cs): its trees, their blocks (<see cref="NearCount"/>), the world xz they are counted from, and where it thins out (<see cref="TreeLod.Keep"/>). May be left out.</summary>
        [ReadOnly, Unity.Collections.LowLevel.Unsafe.NativeDisableContainerSafetyRestriction] public NativeArray<TreeInstance> Near;
        [ReadOnly, Unity.Collections.LowLevel.Unsafe.NativeDisableContainerSafetyRestriction] public NativeArray<TreeBlock> NearBlocks;
        public int NearCount;
        public float2 NearOrigin, KeepNear;
        [ReadOnly] public NativeArray<float4> Planes;            // 6 frustum planes, xyz normal (inward), w distance
        [ReadOnly] public NativeArray<float4> ProtoLod;          // per species: LOD 0/1/2 ends, draw distance (Six: the substitute's)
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
            int far = BucketCounts.Length - 1;
            for (int p = 0; p < ProtoLod.Length; p++) reach = math.max(reach, ProtoLod[p].w);
            for (int ti = 0; ti < TileCount; ti++)
                for (int bi = 0, s = Tiles[ti]; bi < TreeBlock.PerTile; bi++) wanted = Visit(Blocks[s * TreeBlock.PerTile + bi], Origins[s].xy, s * Capacity, false, far, reach, wanted);
            for (int bi = 0; bi < NearCount; bi++) wanted = Visit(NearBlocks[bi], NearOrigin, 0, true, far, reach, wanted);
            int at = 0;
            for (int b = 0; b < BucketCounts.Length; b++) { Starts[b] = at; at += BucketCounts[b]; }
            Starts[BucketCounts.Length] = wanted;
            if (wanted > Found.Length) return;
            for (int k = 0; k < wanted; k++)
            {
                int b = (int)(Found[k] >> BucketShift), i = (int)(Found[k] & ((1u << BucketShift) - 1));
                bool near = i >= Instances.Length; var t = near ? Near[i - Instances.Length] : Instances[i]; float2 o = near ? NearOrigin : Origins[i / Capacity].xy;
                int species = (int)t.Species; float scale = Six && TreeKinds.Nearest[species] != species ? t.Scale * TreeKinds.Taller(species) : t.Scale;
                var m = float4x4.TRS(new float3(t.Pos.x + o.x, t.Pos.y, t.Pos.z + o.y), quaternion.RotateY(t.Yaw), new float3(scale));
                // A far tree (and, with substitutes, every tree) takes its species along in the matrix (m10, which a tree turned about its own stem leaves at 0): the pictures of all species are one draw.
                if (b == far || Six) m.c0.y = species;
                Matrices[Starts[b]++] = m;
            }
            for (int b = 0; b < BucketCounts.Length; b++) Starts[b] -= BucketCounts[b];
        }

        /// <summary>The trees of a block that are drawn, into their buckets; how many there are by now.</summary>
        int Visit(in TreeBlock block, float2 o, int baseIdx, bool near, int far, float reach, int wanted)
        {
            if (block.Count == 0) return wanted;
            float3 lo = block.Lo + new float3(o.x - 12, 0, o.y - 12), hi = block.Hi + new float3(o.x + 12, 45, o.y + 12);   // the crowns round their feet
            if (math.distancesq(math.clamp(CamPos, lo, hi), CamPos) > reach * reach || !InFrustum((lo + hi) / 2, (hi - lo) / 2)) return wanted;
            int index = near ? Instances.Length : baseIdx;
            for (int k = block.Start; k < block.Start + block.Count; k++)
            {
                var t = near ? Near[k] : Instances[baseIdx + k];
                var world = new float3(t.Pos.x + o.x, t.Pos.y, t.Pos.z + o.y);
                float d2 = math.distancesq(world, CamPos);
                var ld = ProtoLod[(int)t.Species];
                if (d2 > ld.w * ld.w || TreeLod.Draw(t.Yaw) >= TreeLod.Keep(math.sqrt(d2), KeepNear)) continue;
                int species = (int)t.Species, mesh = Six ? TreeKinds.Nearest[species] : species;
                float scale = mesh == species ? t.Scale : t.Scale * TreeKinds.Taller(species);
                float d = TreeLod.LodDistance(math.sqrt(d2), scale);
                int lod = TreeLod.Lod(d, ld);
                int b = TreeBuckets.Of(mesh, lod, far);
                int next = TreeLod.InFadeBand(d, ld, lod) ? TreeBuckets.Of(mesh, lod + 1, far) : -1;   // also drawn by the next LOD, dithered (Tree.shader _LodFade)
                if (BucketCounts[b] >= Room(b, far) && (next < 0 || BucketCounts[next] >= Room(next, far))) continue;
                if (!InFrustum(world + new float3(0, 13 * scale, 0), new float3(13, 15, 13) * scale)) continue;   // up to 28 m × scale: the tallest shapes, the widest far crowns (TreeVariety)
                if (BucketCounts[b] < Room(b, far)) wanted = Put(wanted, b, index + k);
                if (next >= 0 && BucketCounts[next] < Room(next, far)) wanted = Put(wanted, next, index + k);
            }
            return wanted;
        }

        int Put(int n, int bucket, int instance)
        {
            if (n < Found.Length) Found[n] = (uint)instance | (uint)bucket << BucketShift;
            BucketCounts[bucket]++;
            return n + 1;
        }

        int Room(int b, int far) => b == far ? (FarVisible > 0 ? FarVisible : MaxVisible) : KindVisible > 0 && b >= TreeBuckets.Of(VegetationSetSO.FirstKinds) ? KindVisible : MaxVisible;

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
