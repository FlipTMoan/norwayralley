using System.Runtime.InteropServices;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;

namespace Rally.World
{
    /// <summary>One tree. Same layout as Scatter.compute's TreeInstance (32 bytes).</summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct TreeInstance
    {
        public float3 Pos;      // tile-local (x east, y height, z north)
        public float Scale;
        public float Yaw;
        public uint Species;    // VegetationSetSO prototype index
        public float Tint;
        public float Snow;
        public const int Stride = 32;
    }

    /// <summary>The trees of a 128 m square of a tile, one run in the CPU store, and the box of their feet: TreeCullJob skips it whole.</summary>
    public struct TreeBlock
    {
        /// <summary>Cover cells along a block's side; blocks of a 128-cell tile and one more for the placed trees.</summary>
        public const int Cells = 8, PerTile = 16 * 16 + 1;
        public int Start, Count;
        public float3 Lo, Hi;
    }

    /// <summary>
    /// CPU twin of Scatter.compute's ScatterTile kernel for WebGL 2 (no compute): one job index per
    /// land-cover cell row, same hash and the same rules, so a tile's trees are the same on every path.
    /// Appends with a single counter through <see cref="Count"/> (NativeReference, atomic add via Interlocked
    /// is unavailable in Burst for references, so the job runs rows sequentially: IJobFor with no parallel
    /// schedule — 128 rows × 8 trees is cheap).
    /// </summary>
    [BurstCompile]
    public struct ScatterJob : IJob
    {
        public int Res, N, Capacity;
        public float CellM, CoverCell, Density, TreeLine, SnowLine, Scale;
        /// <summary>The tile's kinds (<see cref="TreeKinds.Table"/>). May be left out: then only the map's spruce, pine and birch.</summary>
        [ReadOnly, Unity.Collections.LowLevel.Unsafe.NativeDisableContainerSafetyRestriction] public NativeArray<float> Kinds;
        /// <summary>
        /// The mountain shrub belt's density factor (ShrubBelt.Share of the VEGETATION level × the tile's belt scale from LandcoverSplat.Budget;
        /// 0 = none).
        /// </summary>
        public float Belt;
        public uint Seed;
        [ReadOnly] public NativeArray<Color32> Cover;
        [ReadOnly] public NativeArray<float> Heights;
        [ReadOnly] public NativeArray<byte> Mask;
        public NativeArray<TreeInstance> Out;
        public NativeArray<int> Count;   // length 1
        /// <summary>Placed trees appended after the scatter (tile-local x, z, scale, prototype; the first <see cref="ExtraCount"/>):
        /// cemetery avenues (Cemeteries). Scatter.compute AppendTrees is the GPU twin. May be left out (no extra trees).</summary>
        [ReadOnly, Unity.Collections.LowLevel.Unsafe.NativeDisableContainerSafetyRestriction] public NativeArray<float4> Extra;
        public int ExtraCount;
        /// <summary>Where each 128 m block's trees lie in <see cref="Out"/> (TreeBlock.PerTile; the last one holds the extra trees). May be left out.</summary>
        [Unity.Collections.LowLevel.Unsafe.NativeDisableContainerSafetyRestriction] public NativeArray<TreeBlock> Blocks;

        /// <summary>Where a drawn footpath, cycle path or railway bed lies (<see cref="PathMask"/>): no tree there. May be left out. Scatter.compute OnPath is the GPU twin.</summary>
        [ReadOnly, Unity.Collections.LowLevel.Unsafe.NativeDisableContainerSafetyRestriction] public NativeArray<uint> Paths;
        bool OnPath(float2 local) => Paths.IsCreated && PathMask.At(Paths, local);

        /// <summary>Only the trees that <see cref="Block"/> lacks of the full wood (VegetationRenderer.Near.cs), into <see cref="Out"/> from its start; no shrub belt, no placed trees.</summary>
        public bool Near;
        public int Block;
        public float2 Shift;
        /// <summary>The full wood, a <see cref="ForestCover.Code"/> a cell (TerrainTile.FullWood); needed for <see cref="Near"/> only.</summary>
        [ReadOnly, Unity.Collections.LowLevel.Unsafe.NativeDisableContainerSafetyRestriction] public NativeArray<byte> Full;
        /// <summary>The most trees the near wood adds to a cell: its room in Scatter.compute's store.</summary>
        public const int NearPerCell = 16;

        void EndBlock(int block, int first, int end)
        {
            if (!Blocks.IsCreated) return;
            var b = new TreeBlock { Start = first, Count = end - first, Lo = float.MaxValue, Hi = float.MinValue };
            for (int k = first; k < end; k++) { b.Lo = math.min(b.Lo, Out[k].Pos); b.Hi = math.max(b.Hi, Out[k].Pos); }
            Blocks[block] = b;
        }

        public static uint Hash3(uint3 v)
        {
            v = v * 1664525u + 1013904223u;
            v.x += v.y * v.z; v.y += v.z * v.x; v.z += v.x * v.y;
            v ^= v >> 16;
            v.x += v.y * v.z; v.y += v.z * v.x; v.z += v.x * v.y;
            return v.x;
        }
        float Rand(uint i, uint j, uint k) => Hash3(new uint3(i, j, k ^ Seed)) * (1f / 4294967296f);

        float HeightAt(float2 local)
        {
            float fx = math.clamp(local.x / CellM, 0, N - 1.0001f), fy = math.clamp(local.y / CellM, 0, N - 1.0001f);
            int c = (int)fx, r = (int)fy;
            float tx = fx - c, ty = fy - r;
            return math.lerp(math.lerp(Heights[r * N + c], Heights[r * N + c + 1], tx), math.lerp(Heights[(r + 1) * N + c], Heights[(r + 1) * N + c + 1], tx), ty);
        }
        float MaskAt(float2 local)
        {
            int c = math.clamp((int)(local.x / CellM + 0.5f), 0, N - 1), r = math.clamp((int)(local.y / CellM + 0.5f), 0, N - 1);
            return Mask[r * N + c] / 255f;
        }

        /// <summary>
        /// The species / skip rules of one tree, shared by both paths (Scatter.compute has the same lines):
        /// trees only where the cover texture has crown (LandcoverSplat), never on fields, meadows, water, built-up
        /// land or bare rock; bogs carry stunted pines, heath shrubs and a few mountain birches; mixed stands swap
        /// 12 % between conifers and birch (stream.js); toward the tree line conifers give way to mountain birch,
        /// above it only shrubs in a 150 m band — or small mountain birches where the map has a wood with a height
        /// (<paramref name="mapped"/>: the tree line is a rule by latitude, the map is measured). Returns the prototype, or −1 to skip; <paramref name="scaleMul"/> shrinks bog pines.
        /// </summary>
        public static int Prototype(uint species, uint cls, float h, float r, float treeLine, bool mapped, out float scaleMul)
        {
            scaleMul = 1f;
            if (cls == 2 || cls == 3 || cls == 4 || cls == 6 || cls == 7) return -1;
            if (h > treeLine + 150 && !mapped) return -1;
            int proto = species == 2 ? 1 : species == 3 ? 2 : 0;
            if (cls == 5) { scaleMul = 0.55f; proto = 1; }                       // bog pine
            else if (cls == 8) proto = r < 0.75f ? 4 : 3;                         // heath / scrub
            else if (r < 0.12f) proto = proto == 2 ? 0 : 2;                       // mixed stands
            float birchBias = math.saturate((h - (treeLine - 300)) / 300);
            if (proto <= 1 && r < birchBias * 0.7f) proto = 3;                    // conifers give way to mountain birch
            if (proto == 2 && birchBias > 0.5f) proto = 3;
            if (h > treeLine) { if (mapped) proto = 3; else { if (r > 0.35f) return -1; proto = 4; } }   // sparse shrubs above the tree line; small birches where the map has a wood
            return proto;
        }

        /// <summary>
        /// Distance from every height-grid point to the nearest road or pad band (carve mask over 0.25), in metres: a two-pass
        /// 3-4 chamfer over the N × N mask grid (8 m cells), capped at <see cref="VegetationQuality.EdgeEnd"/> + 1. Cheap on the
        /// web's IL2CPP path (two sweeps; a ring search per cell cost ~2 s of a 60 s drive). Scatter.compute's EdgeDistance
        /// rings are the GPU twin (the same distances to within a cell).
        /// </summary>
        public static NativeArray<float> EdgeField(NativeArray<byte> mask, int n, float cellM, Allocator allocator)
        {
            var d = new NativeArray<float>(n * n, allocator);
            const float Far = 1e6f, A = 3f, B = 4f;   // chamfer weights for 1 and √2 cells (× cellM / 3)
            for (int k = 0; k < n * n; k++) d[k] = mask[k] > 63 ? 0f : Far;
            for (int j = 0; j < n; j++)
                for (int i = 0; i < n; i++)
                {
                    int k = j * n + i; float v = d[k];
                    if (i > 0) v = math.min(v, d[k - 1] + A);
                    if (j > 0) { v = math.min(v, d[k - n] + A); if (i > 0) v = math.min(v, d[k - n - 1] + B); if (i < n - 1) v = math.min(v, d[k - n + 1] + B); }
                    d[k] = v;
                }
            for (int j = n - 1; j >= 0; j--)
                for (int i = n - 1; i >= 0; i--)
                {
                    int k = j * n + i; float v = d[k];
                    if (i < n - 1) v = math.min(v, d[k + 1] + A);
                    if (j < n - 1) { v = math.min(v, d[k + n] + A); if (i < n - 1) v = math.min(v, d[k + n + 1] + B); if (i > 0) v = math.min(v, d[k + n - 1] + B); }
                    d[k] = v;
                }
            for (int k = 0; k < n * n; k++) d[k] = math.min(d[k] * cellM / A, VegetationQuality.EdgeEnd + 1f);
            return d;
        }

        /// <summary>The edge field (<see cref="EdgeField"/>) at a tile-local point (the nearest grid point, like the mask).</summary>
        public static float EdgeAt(NativeArray<float> field, int n, float cellM, float2 local)
        {
            int c = math.clamp((int)(local.x / cellM + 0.5f), 0, n - 1), r = math.clamp((int)(local.y / cellM + 0.5f), 0, n - 1);
            return field[r * n + c];
        }

        /// <summary>The prototypes' heights at scale 1 (Editor/TreeBuilder Spec.Height), by VegetationSetSO index (Scatter.compute ProtoHeight).</summary>
        public static readonly float[] ProtoHeight = { 22f, 19f, 15f, 6f, 1.4f, 12f, 18f, 17f, 9f, 7f, 12f, 16f, 20f, 17f, 14f, 6f };

        /// <summary>
        /// A tree's height as a share of its stand's top height (the map's: the mean of the 100 thickest per hectare), for a random 0-1: 0.3 to 1.35, mean 0.89.
        /// Fitted to 36 000 tree tops of Kartverket's 1 m surface model round Lillehammer and Oslo (5 / 25 / 50 / 75 / 95 % at about 0.3 / 0.65 / 0.9 / 1.1 / 1.35), 2026-12-22.
        /// Scatter.compute twin.
        /// </summary>
        public static float InStand(float u) => 0.3f + u * (1.42f - 0.37f * u);
        /// <summary>Pines and broadleaf trees stand this share of a spruce's height for the same map height (200 000 tree tops in towns from Agder to Finnmark, 2026-12-22).</summary>
        public const float LowerCrown = 0.83f;
        /// <summary>A prototype's scale for a stand's top height in metres (before <see cref="InStand"/>); mountain birch 1.5–8 m. Scatter.compute twin.</summary>
        public static float StandScale(int proto, float top)
            => proto == VegetationSetSO.MountainBirch ? math.clamp(top, 1.5f, 8f) / ProtoHeight[proto]
             : (proto == VegetationSetSO.Spruce || proto == VegetationSetSO.SpireSpruce ? 1f : LowerCrown) * math.clamp(top / ProtoHeight[proto], 0.15f, 1.8f);
        /// <summary>The steepest ground a tree stands on (rise over run): birch and spruce woods on fjord sides, where the map has forest.</summary>
        public const float MaxSlope = 0.62f, MaxForestSlope = 1.1f;

        /// <summary>
        /// The mountain shrub belt in one cover cell (Scatter.compute ScatterBelt, line for line): in the road corridor, a clump in
        /// <see cref="ShrubBelt.ClumpShare"/> of the cells, its plants within <see cref="ShrubBelt.ClumpRadius"/> of a centre,
        /// each kept with the belt's weight at its own height; 0.5–1 m shrubs and a small mountain birch now and then.
        /// </summary>
        void ScatterBelt(uint i, uint j, uint cls, ref int count)
        {
            if (!ShrubBelt.Eligible((int)cls)) return;
            if (Rand(i, j, 0xB000u) >= ShrubBelt.ClumpShare) return;
            float expected = ShrubBelt.PerCell(CoverCell) / ShrubBelt.ClumpShare * Belt * Density;
            uint n = math.min((uint)math.floor(expected + Rand(i, j, 0xB001u)), (uint)ShrubBelt.MaxPerCell);
            var centre = (new float2(i, j) + 0.2f + 0.6f * new float2(Rand(i, j, 0xB002u), Rand(i, j, 0xB003u))) * CoverCell;
            for (uint k = 0; k < n && count < Capacity; k++)
            {
                uint key = 0xC000u + k * 8;
                float ang = Rand(i, j, key) * 6.2831853f, rad = ShrubBelt.ClumpRadius * math.sqrt(Rand(i, j, key + 1));
                float2 local = math.clamp(centre + new float2(math.cos(ang), math.sin(ang)) * rad, 0f, Res * CoverCell);
                float h = HeightAt(local);
                if (h < 1.5f) continue;
                float hx = HeightAt(local + new float2(2, 0)) - HeightAt(local - new float2(2, 0));
                float hz = HeightAt(local + new float2(0, 2)) - HeightAt(local - new float2(0, 2));
                if (math.length(new float2(hx, hz)) / 4f > 0.62f) continue;
                if (MaskAt(local) > 0.25f || OnPath(local)) continue;
                if (Rand(i, j, key + 2) >= ShrubBelt.Weight(h, TreeLine, SnowLine)) continue;
                bool birch = Rand(i, j, key + 3) < ShrubBelt.BirchShare;
                float s = Rand(i, j, key + 4);
                float scale = birch ? (ShrubBelt.BirchMinM + ShrubBelt.BirchRangeM * s) / ProtoHeight[VegetationSetSO.MountainBirch]
                                    : (ShrubBelt.ShrubMinM + ShrubBelt.ShrubRangeM * s) / ProtoHeight[VegetationSetSO.Shrub];
                Out[count++] = new TreeInstance
                {
                    Pos = new float3(local.x, h, local.y), Scale = scale * Scale, Yaw = TreeLod.Yaw(Rand(i, j, key + 5), false),
                    Species = (uint)(birch ? VegetationSetSO.MountainBirch : VegetationSetSO.Shrub), Tint = Rand(i, j, key + 6),
                    Snow = math.saturate((h - SnowLine + 150) / 150),
                };
            }
        }

        /// <summary>A cell's trees for an expected number: the same lot for the tile's trees and for the full wood near the car, so the first ones are the same.</summary>
        uint Number(float expected, int i, int j) => math.min((uint)math.floor(expected + Rand((uint)i, (uint)j, 0)), (uint)ForestCover.MaxPerCell);

        /// <summary>
        /// Where tree <paramref name="k"/> of a cell stands (0-1 of the cell): evenly spread from a random start (the R2 sequence), however many follow. Trees keep a distance from each other; at
        /// random they stood in heaps with gaps between, and closed the canopy only with half as many again (31 Dec 2026). Scatter.compute twin.
        /// </summary>
        float2 Spread(int i, int j, uint k) => math.frac(new float2(Rand((uint)i, (uint)j, 1), Rand((uint)i, (uint)j, 2)) + k * new float2(0.7548777f, 0.5698403f));

        /// <summary>Tree <paramref name="k"/> of a cell, if one may stand there: no road, path, water or slope too steep.</summary>
        void Place(int i, int j, uint k, Color32 cover, float edge, float maxSlope, float clump, float2 shift, ref int count)
        {
            uint species = (uint)cover.r >> 6, hcode = (uint)cover.r & 63u, cls = (uint)math.round(cover.b / (float)LandcoverSplat.ClassStep);   // LandcoverSplat: species × 64 + canopy height code
            float crown = cover.g / 255f;
            float2 local = (new float2(i, j) + Spread(i, j, k)) * CoverCell;
            float h = HeightAt(local);
            if (h < 1.5f) return;
            float hx = HeightAt(local + new float2(2, 0)) - HeightAt(local - new float2(2, 0));
            float hz = HeightAt(local + new float2(0, 2)) - HeightAt(local - new float2(0, 2));
            if (math.length(new float2(hx, hz)) / 4f > maxSlope) return;
            if (MaskAt(local) > 0.25f || OnPath(local)) return;
            float r = Rand((uint)i, (uint)j, 3 + k * 4);
            int proto = Prototype(species, cls, h, r, TreeLine, hcode > 0, out float scaleMul);
            if (proto < 0) return;
            float scrub = ForestCover.Scrub((int)species, TreeLine - h), top = ForestCover.Top((int)hcode, scrub);
            if (proto == VegetationSetSO.Birch && scrub > 0f && hcode > 0 && top < ForestCover.BushyTop) proto = VegetationSetSO.MountainBirch;   // birch scrub
            if (edge < VegetationQuality.Fringe && proto <= 1 && Rand((uint)i, (uint)j, 0x8000u + k) < 0.3f) proto = 2;   // a birch fringe on the road edge
            float tallest = 99f; bool groups = false;
            if (!Kinds.IsCreated) groups = proto == VegetationSetSO.Birch;
            else if (proto <= VegetationSetSO.Birch)
            {
                // The tree's kind by climate, height, slope and ground (TreeKinds; Scatter.compute twin); a rowan here and there under conifers.
                float u = Rand((uint)i, (uint)j, 0x9000u + k);
                int kind = cls == LandcoverSplat.Wetland ? (int)TreeKind.GnarledPine : proto < VegetationSetSO.Birch && u < TreeKinds.RowanUnderConifers ? (int)TreeKind.Rowan
                         : TreeKinds.Pick(Kinds, TreeKinds.Row(proto, TreeKinds.Ground(cover, (int)cls), hz / 4f, TreeLine - h), u);
                groups = TreeKinds.Groups(kind);
                if (kind >= 0) { proto = (int)Kinds[TreeKinds.Shares + kind]; tallest = Kinds[TreeKinds.Shares + TreeKinds.Kinds + kind]; }
                if (kind == (int)TreeKind.GnarledPine) scaleMul = 1f;
            }
            if (groups)
            {
                // Birches, aspens (one root, many stems) and alders in groups: drawn toward a clump centre in the cell (unless that lands on a road or a slope).
                var centre = (new float2(i, j) + 0.2f + 0.6f * new float2(Rand((uint)i, (uint)j, 0xA000u), Rand((uint)i, (uint)j, 0xA001u))) * CoverCell;
                var g = math.lerp(local, centre, clump);
                float hg = HeightAt(g);
                if (MaskAt(g) <= 0.25f && !OnPath(g) && hg >= 1.5f && math.abs(hg - h) < 3f) { local = g; h = hg; }
            }
            float scale = (0.75f + Rand((uint)i, (uint)j, 4 + k * 4) * 0.45f) * (0.85f + crown * 0.25f) * scaleMul * Scale;
            // The map's stand height (mountain birch without one: by the tree line). Scatter.compute twin.
            if (proto != VegetationSetSO.Shrub && (hcode > 0 || proto == VegetationSetSO.MountainBirch))
                scale = InStand(Rand((uint)i, (uint)j, 4 + k * 4)) * StandScale(proto, hcode > 0 ? math.min(top, tallest) : ForestCover.MountainTop(TreeLine - h)) * scaleMul * Scale;
            Out[count++] = new TreeInstance
            {
                Pos = new float3(local.x + shift.x, h, local.y + shift.y), Scale = scale, Yaw = TreeLod.Yaw(Rand((uint)i, (uint)j, 5 + k * 4), Near),
                Species = (uint)proto, Tint = Rand((uint)i, (uint)j, 6 + k * 4), Snow = math.saturate((h - SnowLine + 150) / 150),
            };
        }

        /// <summary>
        /// The dense wood near the car: the trees one block (8 x 8 cells) lacks of the full wood (<see cref="Full"/>, ForestCover.Code), past those the tile holds; <paramref name="shift"/> is added to
        /// their place. Scatter.compute ScatterBlock is the GPU twin.
        /// </summary>
        void NearBlock(float2 shift)
        {
            int count = 0; const int B = TreeBlock.Cells;
            for (int q = 0; q < B * B; q++)
            {
                int i = Block % (Res / B) * B + q % B, j = Block / (Res / B) * B + q / B;
                var cover = Cover[j * Res + i];
                if (cover.g == 0) continue;
                uint from = Number(ForestCover.Trees(cover.a / 255f) * Density, i, j), to = math.min(Number(ForestCover.Trees(Full[j * Res + i] / 255f) * Density, i, j), from + NearPerCell);
                if (to <= from) continue;
                uint cls = (uint)math.round(cover.b / (float)LandcoverSplat.ClassStep); float crown = cover.g / 255f;
                float edge = cls == LandcoverSplat.Forest || cls == LandcoverSplat.Open ? EdgeClose((new float2(i, j) + 0.5f) * CoverCell) : 1e3f;
                float maxSlope = cls == LandcoverSplat.Forest ? MaxForestSlope : MaxSlope, clump = TreeVariety.BirchClump * (1f - 0.6f * crown);
                for (uint k = from; k < to && count < Capacity; k++) Place(i, j, k, cover, edge, maxSlope, clump, shift, ref count);
            }
            Count[0] = count;
        }

        /// <summary>Metres to the nearest road or pad band within two mask cells (as <see cref="EdgeField"/> counts), else past the birch fringe: for a single block, where the whole field costs too much.</summary>
        float EdgeClose(float2 local)
        {
            int c = (int)(local.x / CellM + 0.5f), r = (int)(local.y / CellM + 0.5f); float best = 1e3f;
            for (int y = math.max(0, r - 2); y <= math.min(N - 1, r + 2); y++)
                for (int x = math.max(0, c - 2); x <= math.min(N - 1, c + 2); x++)
                    if (Mask[y * N + x] > 63) { int dx = math.abs(x - c), dy = math.abs(y - r); best = math.min(best, (math.max(dx, dy) * 3 + math.min(dx, dy)) * CellM / 3f); }
            return best;
        }

        public void Execute()
        {
            if (Near) { NearBlock(Shift); return; }
            int count = 0;
            var edgeField = EdgeField(Mask, N, CellM, Allocator.Temp);
            // Block by block (8 × 8 cells, 128 m): the CPU cull skips whole blocks (TreeCullJob).
            const int B = TreeBlock.Cells;
            for (int c = 0; c < (Res / B) * (Res / B); c++)
            {
                int first = count;
                for (int q = 0; q < B * B && count < Capacity; q++)
                {
                    int i = c % (Res / B) * B + q % B, j = c / (Res / B) * B + q / B;
                    var cover = Cover[j * Res + i];
                    float crown = cover.g / 255f;
                    uint cls = (uint)math.round(cover.b / (float)LandcoverSplat.ClassStep);
                    if (Belt > 0f && LandcoverSplat.Near(cover)) ScatterBelt((uint)i, (uint)j, cls, ref count);
                    if (crown <= 0) continue;
                    float expected = ForestCover.Trees(cover.a / 255f) * Density;   // LandcoverSplat.Budget
                    float edge = cls == LandcoverSplat.Forest || cls == LandcoverSplat.Open ? EdgeAt(edgeField, N, CellM, (new float2(i, j) + 0.5f) * CoverCell) : 1e3f;
                    float maxSlope = cls == LandcoverSplat.Forest ? MaxForestSlope : MaxSlope, clump = TreeVariety.BirchClump * (1f - 0.6f * crown);
                    uint n = Number(expected, i, j);
                    for (uint k = 0; k < n && count < Capacity; k++) Place(i, j, k, cover, edge, maxSlope, clump, float2.zero, ref count);
                }
                EndBlock(c, first, count);
            }
            int placed = count;
            for (int e = 0; e < ExtraCount && count < Capacity; e++)
            {
                var x = Extra[e];
                float h = HeightAt(x.xy);
                if (h < 1.5f || MaskAt(x.xy) > 0.25f) continue;
                Out[count++] = new TreeInstance
                {
                    Pos = new float3(x.x, h, x.y), Scale = x.z * Scale, Yaw = TreeLod.Yaw(Rand((uint)e, 0x7000u, 1), false),
                    Species = (uint)x.w, Tint = Rand((uint)e, 0x7000u, 2), Snow = math.saturate((h - SnowLine + 150) / 150),
                };
            }
            EndBlock(Res / B * (Res / B), placed, count);
            Count[0] = count;
            edgeField.Dispose();
        }
    }
}
