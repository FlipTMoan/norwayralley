using System.Collections.Generic;
using Rally.Core;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;

namespace Rally.World
{
    /// <summary>
    /// Draws every live tile's trees with RenderMeshIndirect, one draw per (species, LOD) bucket (a tree near a LOD switch is in
    /// both buckets and dissolves from one into the other: <see cref="TreeLod"/>):
    /// instances live in a GPU store (<see cref="Tiles"/> slots, one per tile near the car), Scatter.compute fills a
    /// slot when a tile's land cover and carve are in, and per frame its Cull kernel frustum-tests,
    /// LOD-sorts and writes the visible list plus the indirect args. The CPU never touches instances
    /// except for the one readback per tile that feeds <see cref="TreeIndex"/> for collisions.
    /// Without compute (WebGL 2) the same scatter runs as <see cref="ScatterJob"/> and the draw falls back
    /// to RenderMeshInstanced from CPU-culled matrices.
    /// </summary>
    public sealed partial class VegetationRenderer : System.IDisposable
    {
        /// <summary>
        /// The tiles that hold trees: those within <see cref="Reach"/> of the car (at most nine; trees are drawn to 1 km) and a few just
        /// left behind. Until 2026-12-23 every coarse tile out to 7 km had a place (96 × 20 000 instances, 61 MB on the GPU): the same
        /// memory now holds far denser woods and still shrinks to 12 MB.
        /// </summary>
        public const int Tiles = 12;
        /// <summary>Trees are scattered this far ahead of the car (m to the tile): beyond every draw distance, with time to spare at speed.</summary>
        public const float Reach = 1300f;
        /// <summary>Seconds between two plantings of the same tile.</summary>
        public const float Settle = 1.5f;
        readonly float[] plantedAt = new float[Tiles];
        readonly uint[] planted = new uint[Tiles];   // TreeSum of what the index has
        /// <summary>The tile has no trees yet, or was planted at least <see cref="Settle"/> seconds ago.</summary>
        public bool Settled(TerrainTile tile) { int s = SlotOf(tile); return s < 0 || Time.realtimeSinceStartup - plantedAt[s] >= Settle; }

        /// <summary>A sum over the trees that does not depend on their order (the compute path appends in any): the same trees, the same sum.</summary>
        public static uint TreeSum(NativeArray<TreeInstance> trees, int n)
        {
            uint h = (uint)n + 1u;
            for (int i = 0; i < n; i++) { var t = trees[i]; h += ScatterJob.Hash3(math.asuint(t.Pos) + t.Species) + math.asuint(t.Scale); }
            return h;
        }

        /// <summary>
        /// The tile's trees into the index — only when they changed: TreeIndex.AddTile makes the verge build every plant near the car again
        /// (three times the verge's work in a drive on WebGPU, 2026-12-23), and most carves move no tree.
        /// </summary>
        bool Index(int slot, TileKey key, Rally.Core.Utm33 origin, NativeArray<TreeInstance> trees, int n)
        {
            uint kindsHere = 0;
            for (int i = 0; i < n; i++) kindsHere |= 1u << MeshOf((int)trees[i].Species);
            present[slot] = kindsHere;
            uint sum = TreeSum(trees, n);
            if (sum == planted[slot]) return false;
            planted[slot] = sum;
            index.AddTile(key, origin, trees, n, set);
            return true;
        }
        /// <summary>Instances per tile (VegetationQuality.Room of the device).</summary>
        public readonly int Capacity;
        /// <summary>Trees the forest of a tile may have at the current VEGETATION level (TileWorld → LandcoverSplat.Budget).</summary>
        public int Budget => VegetationQuality.ForestBudget(VegetationQuality.Current, phone);
        public bool Gpu => gpu;
        public const int MaxVisible = 8192;      // per (species, LOD) bucket per frame
        /// <summary>Room of a bucket of the kinds after the first six (each is a smaller share of a wood), and of the far trees' one bucket.</summary>
        public const int KindVisible = 2048, FarVisible = 32768;
        static readonly int FirstBuckets = TreeBuckets.Of(VegetationSetSO.FirstKinds);
        /// <summary>Species with meshes: all, or on phones the first six (the others drawn with theirs, TreeKinds.Nearest), and their buckets (TreeBuckets), the last the far trees'.</summary>
        readonly int Species, Buckets, Far;
        /// <summary>Per bucket its species (the far one: −1) and mesh; per slot the species its trees are (a bit each; all until they are known), so a species nowhere near is no draw at all.</summary>
        readonly int[] speciesOf, lodOf;
        readonly uint[] present;
        /// <summary>The device has the art of the first six trees only.</summary>
        public bool SixTrees => Species <= VegetationSetSO.FirstKinds;
        static int Base(int b) => b < FirstBuckets ? b * MaxVisible : FirstBuckets * MaxVisible + (b - FirstBuckets) * KindVisible;
        public float Density = 1f, Scale = 1f, DrawDistance = 900f;
        /// <summary>Instances submitted last frame (CPU path; the GPU path culls on the GPU and reports −1).</summary>
        public int Drawn { get; private set; } = -1;

        readonly VegetationSetSO set;
        readonly ComputeShader cs;
        readonly TileAtlas atlas;
        readonly TreeIndex index;
        readonly bool gpu, phone;
        readonly int slots, kScatter, kClear, kCull, kArgs, kAppend = -1, kCopy;
        readonly TerrainTile[] bySlot;
        readonly GraphicsBuffer instances, counts, tileOrigins, visible, drawCounts, args;
        readonly Material[] materials;
        readonly Material firstMaterial;
        readonly MaterialPropertyBlock[] props;
        NativeArray<float> kinds;
        GraphicsBuffer kindBuffer;
        readonly Plane[] planes = new Plane[6];
        readonly Vector4[] planeVecs = new Vector4[6];
        readonly Vector4[] protoLod = new Vector4[VegetationSetSO.SpeciesCount];
        NativeArray<float4> originsCpu;
        NativeArray<uint> zero;
        // Placed trees appended after a tile's scatter (cemetery avenues): grown on demand, GPU buffer or CPU copy.
        GraphicsBuffer extraBuffer, tileCopy, pathBuffer;
        NativeArray<uint> pathBits;   // PathMask of the tile being planted
        NativeArray<float4> extraCpu;
        // CPU path
        NativeArray<TreeInstance> cpuInstances;
        NativeArray<TreeBlock> cpuBlocks;
        NativeArray<int> cpuCounts, jobCount;
        NativeArray<Matrix4x4> matrices;   // what is drawn this frame, bucket after bucket (TreeCullJob); doubles when a frame wants more
        NativeArray<int> starts; NativeArray<uint> found;
        const int FirstRoom = 8192;
        NativeArray<int> bucketCounts, cullTiles;
        NativeArray<float4> cullPlanes, cullLod;
        static readonly int OffsetId = Shader.PropertyToID("_InstanceOffset"), BillboardId = Shader.PropertyToID("_Billboard"), SnowLineId = Shader.PropertyToID("_TreeSnowLine"),
            DeciduousId = Shader.PropertyToID("_Deciduous"), LodFadeId = Shader.PropertyToID("_LodFade"), AutumnId = Shader.PropertyToID("_AutumnColor"), LeafGainId = Shader.PropertyToID("_LeafGain"), EarlyId = Shader.PropertyToID("_Early"), LeafCellsId = Shader.PropertyToID("_LeafCells"), BerriesId = Shader.PropertyToID("_Berries"), BySpeciesId = Shader.PropertyToID("_BySpecies"),
            ShapeAId = Shader.PropertyToID("_TreeShape"), ShapeBId = Shader.PropertyToID("_TreeShape2"), ShapeCId = Shader.PropertyToID("_TreeShape3");
        /// <summary>Autumn colours (Rally/Tree _AutumnColor, LeafSeason): birch and mountain birch golden yellow, the heath shrubs
        /// (dwarf birch, bilberry) red-orange.</summary>
        static readonly Color BirchAutumn = new Color(0.85f, 0.70f, 0.12f), ShrubAutumn = new Color(0.66f, 0.27f, 0.12f);
        /// <summary>Broadleaf autumn: aspen gold-orange (Rally/Tree turns a per-tree share of it red: aspen and rowan, TreeVariety AutumnRed).</summary>
        static readonly Color BroadleafAutumn = new Color(0.88f, 0.52f, 0.08f);

        /// <summary>
        /// Linear gain on the leaves and needles, near trees and impostors alike (Rally/Tree _LeafGain), by species: the painted foliage had hue 128–158° and
        /// up to twice the chroma of trees in photos (birch 111–118°, spruce about 125–135°). About the same brightness, other hue (2026-12-26).
        /// </summary>
        static readonly Vector4[] LeafGain =
        {
            new Vector4(1.61f, 0.93f, 0.84f), new Vector4(1.20f, 0.90f, 1.02f), new Vector4(1.17f, 0.86f, 1.50f),   // spruce, pine, birch
            new Vector4(1.17f, 0.86f, 1.50f), new Vector4(1.60f, 0.85f, 2.8f), new Vector4(1.22f, 0.86f, 1.75f),   // mountain birch, shrub, broadleaf
            Vector4.one, Vector4.one, Vector4.one, Vector4.one, Vector4.one, Vector4.one, Vector4.one, Vector4.one,   // the kinds are painted in the measured greens (Editor/TreeKindTextures)
            new Vector4(1.55f, 0.90f, 0.95f), new Vector4(1.20f, 0.90f, 1.02f),   // mountain spruce, twisted pine
        };

        /// <summary>
        /// The kinds' autumn, silver birch to maple: the colour, and how much earlier (+) or later (−) than the birch it comes, in months. Aspen gold (some red, TreeVariety), rowan red
        /// and early, willow dull yellow and late, grey alder drops its leaves green, oak late and brown, ash early and pale, maple orange-yellow.
        /// </summary>
        static readonly (Color colour, float early)[] KindAutumn =
        {
            (new Color(0.88f, 0.72f, 0.14f), 0f), (new Color(0.92f, 0.68f, 0.08f), 0.05f), (new Color(1.00f, 0.48f, 0.13f), 0.3f), (new Color(0.72f, 0.68f, 0.20f), -0.05f),
            (new Color(0.36f, 0.42f, 0.16f), -0.1f), (new Color(0.62f, 0.42f, 0.18f), -0.6f), (new Color(0.82f, 0.78f, 0.24f), 0.2f), (new Color(0.94f, 0.58f, 0.10f), 0.05f),
        };

        /// <summary>
        /// Where a species' meshes switch: the finest ones (a spruce 3 292 triangles, the next 508) only close by. The dense wood near the car has five times the trees it had (31 Dec 2026), and
        /// behind its first row nobody sees a tree whole.
        /// </summary>
        Vector4 LodOf(int species) { var ld = set.LodFor(species, DrawDistance); ld.x *= phone ? 0.5f : 0.75f; ld.y *= phone ? 0.7f : 0.9f; return ld; }

        int MeshOf(int species) => SixTrees ? TreeKinds.Nearest[species] : species;
        readonly Vector4[] meshOf = new Vector4[VegetationSetSO.SpeciesCount];   // Scatter.compute _Mesh

        /// <summary>Bare in winter (Core/SnowCover, SnowSeason.hlsl); spruces and pines keep their needles.</summary>
        static bool Deciduous(int species) => species > VegetationSetSO.Pine && species < VegetationSetSO.SpireSpruce;
        static (Color colour, float early) Autumn(int species)
            => species == VegetationSetSO.Shrub ? (ShrubAutumn, 0f) : species == VegetationSetSO.Broadleaf ? (BroadleafAutumn, 0f)
             : species >= VegetationSetSO.FirstKinds && species <= VegetationSetSO.Maple ? KindAutumn[species - VegetationSetSO.FirstKinds] : (BirchAutumn, 0f);

        /// <summary>The far trees are one draw of all species: what a species' material says for its meshes stands in arrays by species (Tree.shader RallyFarKinds).</summary>
        void SetFarKinds()
        {
            const int n = VegetationSetSO.SpeciesCount;
            Vector4[] a = new Vector4[n], b = new Vector4[n], c = new Vector4[n], gain = new Vector4[n], autumn = new Vector4[n], size = new Vector4[n];
            for (int s = 0; s < n; s++)
            {
                int mesh = MeshOf(s); meshOf[s] = new Vector4(mesh, mesh == s ? 1f : TreeKinds.Taller(s));
                var p = mesh < set.Prototypes.Length ? set.Prototypes[mesh] : null; if (p == null) continue;
                var shape = TreeVariety.Shapes[mesh]; a[s] = shape.A; b[s] = SixTrees && s == VegetationSetSO.GnarledPine ? TreeKinds.Bent : shape.B; c[s] = TreeVariety.Shapes[s].C;   // (thin crowns, red ones in autumn: the kind's own)
                gain[s] = mesh == s || s > VegetationSetSO.Maple ? LeafGain[s] : Vector4.Scale(LeafGain[mesh], (Vector3)TreeKinds.Leaf[s - VegetationSetSO.FirstKinds]); gain[s].w = Deciduous(s) ? 1 : 0;
                var (colour, early) = Autumn(s); autumn[s] = colour.linear; autumn[s].w = early;
                size[s] = new Vector4(p.Far.x, p.Far.y, p.Height, s == VegetationSetSO.Rowan && mesh == s ? 1 : 0);
            }
            Shader.SetGlobalVectorArray("_FarShape", a); Shader.SetGlobalVectorArray("_FarShape2", b); Shader.SetGlobalVectorArray("_FarShape3", c);
            Shader.SetGlobalVectorArray("_FarGain", gain); Shader.SetGlobalVectorArray("_FarAutumn", autumn); Shader.SetGlobalVectorArray("_FarSize", size);
        }

        /// <param name="phoneBudget">DETAIL RANGE NEAR at the start: the phone's tree budget and store.</param>
        public VegetationRenderer(VegetationSetSO set, ComputeShader scatterShader, TileAtlas coarseAtlas, TreeIndex treeIndex, bool phoneBudget = false)
        {
            this.set = set; cs = scatterShader; atlas = coarseAtlas; index = treeIndex;
            slots = Tiles; phone = phoneBudget;
            Species = phone || set.Prototypes == null || set.Prototypes.Length < VegetationSetSO.SpeciesCount ? VegetationSetSO.FirstKinds : VegetationSetSO.SpeciesCount;
            Far = TreeBuckets.Of(Species); Buckets = Far + 1;
            speciesOf = new int[Buckets]; lodOf = new int[Buckets]; present = new uint[slots];
            for (int sp = 0; sp < Species; sp++) for (int l = 0; l < TreeBuckets.Meshes(sp); l++) { speciesOf[TreeBuckets.Of(sp) + l] = sp; lodOf[TreeBuckets.Of(sp) + l] = l; }
            speciesOf[Far] = -1; lodOf[Far] = 3;
            materials = new Material[Buckets]; props = new MaterialPropertyBlock[Buckets];
            kinds = new NativeArray<float>(TreeKinds.Length, Allocator.Persistent);
            bySlot = new TerrainTile[slots];
            gpu = GpuCaps.Compute && cs != null;
            Capacity = VegetationQuality.Room(phone);
            MakeNear();
            originsCpu = new NativeArray<float4>(slots + nearSlots, Allocator.Persistent);
            zero = new NativeArray<uint>(1, Allocator.Persistent);
            for (int b = 0; b < Buckets; b++)
            {
                props[b] = new MaterialPropertyBlock();
                int species = speciesOf[b];
                bool billboard = b == Far;
                var src = billboard ? set.FarMaterial : species < set.Prototypes.Length ? set.Prototypes[species]?.Material : null;
                if (src == null) continue;
                materials[b] = new Material(src);   // a copy: the keyword must not be baked into the asset
                if (firstMaterial == null) firstMaterial = materials[b];
                materials[b].SetFloat(BillboardId, billboard ? 1 : 0);
                materials[b].SetFloat(BySpeciesId, SixTrees ? 1 : 0);
                if (!billboard)
                {
                    materials[b].SetFloat(DeciduousId, Deciduous(species) ? 1 : 0);
                    materials[b].SetColor(AutumnId, Autumn(species).colour); materials[b].SetFloat(EarlyId, Autumn(species).early);
                    materials[b].SetVector(LeafGainId, LeafGain[species]);
                    materials[b].SetVector(LeafCellsId, species >= VegetationSetSO.FirstKinds && species <= VegetationSetSO.Maple ? new Vector4(2, 4, 0, 0) : new Vector4(1, 2, 0, 0));   // the leaf atlas's columns and rows (Tree.shader TwigCover)
                    materials[b].SetFloat(BerriesId, species == VegetationSetSO.Rowan ? 1f : 0f);
                    var shape = TreeVariety.Shapes[species];   // every tree its own shape (TreeVariety, Tree.shader TreeShape)
                    materials[b].SetVector(ShapeAId, shape.A); materials[b].SetVector(ShapeBId, shape.B); materials[b].SetVector(ShapeCId, shape.C);
                }
                materials[b].enableInstancing = true;   // the fallback draws with RenderMeshInstanced
                if (gpu) materials[b].EnableKeyword("_RALLY_INDIRECT"); else materials[b].DisableKeyword("_RALLY_INDIRECT");
            }
            SetFarKinds();
            if (gpu)
            {
                kScatter = cs.FindKernel("ScatterTile"); kClear = cs.FindKernel("ClearCounts"); kCull = cs.FindKernel("Cull"); kArgs = cs.FindKernel("WriteArgs"); kCopy = cs.FindKernel("CopyTile");
                if (cs.HasKernel("AppendTrees")) kAppend = cs.FindKernel("AppendTrees");
                tileOrigins = new GraphicsBuffer(GraphicsBuffer.Target.Structured, slots + nearSlots, 16);
                instances = new GraphicsBuffer(GraphicsBuffer.Target.Structured, (slots + nearSlots) * Capacity, TreeInstance.Stride);   // new buffers are all 0: no tree
                counts = new GraphicsBuffer(GraphicsBuffer.Target.Structured, slots + nearSlots, 4);
                visible = new GraphicsBuffer(GraphicsBuffer.Target.Structured, Base(Far) + FarVisible, TreeInstance.Stride);
                drawCounts = new GraphicsBuffer(GraphicsBuffer.Target.Structured, Buckets, 4);
                args = new GraphicsBuffer(GraphicsBuffer.Target.IndirectArguments | GraphicsBuffer.Target.Structured, Buckets, GraphicsBuffer.IndirectDrawIndexedArgs.size);
                var a = new GraphicsBuffer.IndirectDrawIndexedArgs[Buckets];
                for (int b = 0; b < Buckets; b++)
                {
                    var mesh = MeshFor(b);
                    if (mesh == null) continue;
                    a[b] = new GraphicsBuffer.IndirectDrawIndexedArgs { indexCountPerInstance = mesh.GetIndexCount(0), startIndex = mesh.GetIndexStart(0), baseVertexIndex = mesh.GetBaseVertex(0), instanceCount = 0, startInstance = 0 };
                }
                args.SetData(a);
                var zeros = new NativeArray<uint>(slots + nearSlots, Allocator.Temp);
                for (int s = slots; s < slots + nearSlots; s++) zeros[s] = (uint)Capacity;   // the near wood's: every place, those without a tree have scale 0
                counts.SetData(zeros);
                zeros.Dispose();
                Shader.SetGlobalBuffer("_TreeVisible", visible);
            }
            else
            {
                cpuBlocks = new NativeArray<TreeBlock>(slots * TreeBlock.PerTile, Allocator.Persistent);
                cpuCounts = new NativeArray<int>(slots, Allocator.Persistent);
                jobCount = new NativeArray<int>(1, Allocator.Persistent);
                matrices = new NativeArray<Matrix4x4>(FirstRoom, Allocator.Persistent, NativeArrayOptions.UninitializedMemory);
                starts = new NativeArray<int>(Buckets + 1, Allocator.Persistent); found = new NativeArray<uint>(FirstRoom, Allocator.Persistent, NativeArrayOptions.UninitializedMemory);
                bucketCounts = new NativeArray<int>(Buckets, Allocator.Persistent);
                cullTiles = new NativeArray<int>(slots, Allocator.Persistent);
                cullPlanes = new NativeArray<float4>(6, Allocator.Persistent);
                cullLod = new NativeArray<float4>(VegetationSetSO.SpeciesCount, Allocator.Persistent);
            }
        }

        Mesh MeshFor(int bucket)
        {
            if (bucket == Far) return set.FarQuad;
            var proto = speciesOf[bucket] < set.Prototypes.Length ? set.Prototypes[speciesOf[bucket]] : null;
            return proto?.Lods != null && lodOf[bucket] < proto.Lods.Length ? proto.Lods[lodOf[bucket]] : null;
        }

        /// <summary>
        /// Generate a coarse tile's trees (after its carve: the mask keeps them off roads and pads), then append <paramref name="extra"/>
        /// (tile-local x, z, scale, prototype; may be null): trees placed by a rule rather than the land cover, the cemetery avenues
        /// (Cemeteries), on the ground and off the mask like the rest.
        /// </summary>
        public void ScatterTile(TerrainTile tile, List<float4> extra = null, List<PathMask.Line> paths = null)
        {
            if (tile.Key.Kind != TileKind.Coarse || !tile.HasHeights) return;
            int slot = SlotOf(tile);
            if (slot < 0) slot = SlotOf(null);
            if (slot < 0) return;   // MakeRoom comes first
            if (bySlot[slot] != tile) planted[slot] = 0;
            bySlot[slot] = tile; present[slot] = uint.MaxValue; plantedAt[slot] = Time.realtimeSinceStartup;
            uint seed = ScatterJob.Hash3(new uint3((uint)tile.Key.I, (uint)tile.Key.J, 7u));
            int res = atlas.SplatRes;
            if (gpu) kindBuffer ??= new GraphicsBuffer(GraphicsBuffer.Target.Structured, TreeKinds.Length, 4);
            if (gpu) kindBuffer.SetData(tile.Kinds, 0, 0, TreeKinds.Length); else NativeArray<float>.Copy(tile.Kinds, kinds, TreeKinds.Length);
            bool masked = paths != null && paths.Count > 0;
            if (!pathBits.IsCreated) pathBits = new NativeArray<uint>(PathMask.Words, Allocator.Persistent);
            if (masked) PathMask.Fill(pathBits, paths);
            NearTileChanged(tile, false);   // its blocks near the car follow (VegetationRenderer.Near.cs), with the path mask just made
            if (tile.Key.RectDistance(nearFocus) < Reaches.y + NearHold) KeepPathMask(tile, pathBits, masked, nearFocus);
            if (gpu)
            {
                pathBuffer ??= new GraphicsBuffer(GraphicsBuffer.Target.Structured, PathMask.Words, 4);
                if (masked) pathBuffer.SetData(pathBits);
                cs.SetBuffer(kScatter, "_Paths", pathBuffer); cs.SetInt("_PathsN", masked ? PathMask.N : 0);
                counts.SetData(zero, 0, slot, 1);
                cs.SetTexture(kScatter, "_CoverAtlas", atlas.Cover);
                cs.SetTexture(kScatter, "_HeightsCoarse", atlas.Heights);
                cs.SetTexture(kScatter, "_MaskCoarse", atlas.Mask);
                cs.SetBuffer(kScatter, "_Instances", instances);
                cs.SetBuffer(kScatter, "_Counts", counts);
                cs.SetInt("_Slot", slot); cs.SetInt("_Slice", tile.Slice); cs.SetInt("_Capacity", Capacity); cs.SetInt("_Res", res); cs.SetInt("_N", atlas.N);
                cs.SetFloat("_CellM", tile.Key.CellM); cs.SetFloat("_CoverCell", tile.Key.SizeM / res);
                cs.SetFloat("_Density", Density); cs.SetFloat("_Scale", Scale);
                cs.SetFloat("_TreeLine", tile.PlantLine); cs.SetFloat("_SnowLine", tile.SnowLine);
                cs.SetFloat("_Belt", ShrubBelt.Share(VegetationQuality.Current) * tile.BeltScale);
                cs.SetInt("_Seed", unchecked((int)seed));
                cs.SetBuffer(kScatter, "_Kinds", kindBuffer);
                cs.Dispatch(kScatter, (res + 7) / 8, (res + 7) / 8, 1);
                if (extra != null && extra.Count > 0 && kAppend >= 0)
                {
                    if (extraBuffer == null || extraBuffer.count < extra.Count) { extraBuffer?.Dispose(); extraBuffer = new GraphicsBuffer(GraphicsBuffer.Target.Structured, math.ceilpow2(math.max(64, extra.Count)), 16); }
                    extraBuffer.SetData(extra);
                    cs.SetTexture(kAppend, "_HeightsCoarse", atlas.Heights);
                    cs.SetTexture(kAppend, "_MaskCoarse", atlas.Mask);
                    cs.SetBuffer(kAppend, "_Instances", instances);
                    cs.SetBuffer(kAppend, "_Counts", counts);
                    cs.SetBuffer(kAppend, "_Extra", extraBuffer);
                    cs.SetInt("_ExtraCount", extra.Count);
                    cs.Dispatch(kAppend, (extra.Count + 63) / 64, 1, 1);
                }
                // CPU copy for collisions: the tile's trees and their number, from a buffer of their own (Scatter.compute CopyTile).
                tileCopy ??= new GraphicsBuffer(GraphicsBuffer.Target.Structured, Capacity + 1, TreeInstance.Stride);
                cs.SetBuffer(kCopy, "_Instances", instances); cs.SetBuffer(kCopy, "_Counts", counts); cs.SetBuffer(kCopy, "_TileCopy", tileCopy);
                cs.Dispatch(kCopy, (Capacity + 64) / 64, 1, 1);
                var key = tile.Key; var origin = tile.Key.Origin;
                AsyncGPUReadback.Request(tileCopy, r =>
                {
                    if (!zero.IsCreated || bySlot[slot] != tile) return;   // the world is gone (another stage while the card answered), or another tile has the slot
                    if (r.hasError) { Rally.Core.RallyLog.Warn($"trees: {key} not read back: no collisions with them"); return; }
                    var trees = r.GetData<TreeInstance>();
                    int n = math.min((int)trees[Capacity].Species, Capacity);
                    if (n == 0) { index.RemoveTile(key); planted[slot] = 0; return; }
                    if (Index(slot, key, origin, trees, n)) Rally.Core.RallyLog.Info($"overlay: {key} {n} trees placed ({SpeciesCounts(trees, n)}; GPU scatter)");
                });
            }
            else
            {
                if (!tile.Cover.IsCreated) return;
                HoldSlot(slot);
                int extraCount = extra?.Count ?? 0;
                if (!extraCpu.IsCreated || extraCpu.Length < math.max(1, extraCount)) { if (extraCpu.IsCreated) extraCpu.Dispose(); extraCpu = new NativeArray<float4>(math.ceilpow2(math.max(64, extraCount)), Allocator.Persistent); }
                for (int e = 0; e < extraCount; e++) extraCpu[e] = extra[e];
                var job = new ScatterJob
                {
                    Res = res, N = atlas.N, Capacity = Capacity, CellM = tile.Key.CellM, CoverCell = tile.Key.SizeM / res,
                    Density = Density, TreeLine = tile.PlantLine, SnowLine = tile.SnowLine, Scale = Scale, Seed = seed,
                    Kinds = kinds, Belt = ShrubBelt.Share(VegetationQuality.Current) * tile.BeltScale,
                    Cover = tile.Cover, Heights = tile.Grid.Heights, Mask = tile.Mask,
                    Out = cpuInstances.GetSubArray(slot * Capacity, Capacity), Count = jobCount,
                    Paths = masked ? pathBits : default, Extra = extraCpu, ExtraCount = extraCount, Blocks = cpuBlocks.GetSubArray(slot * TreeBlock.PerTile, TreeBlock.PerTile),
                };
                job.Run();
                cpuCounts[slot] = jobCount[0];
                if (Index(slot, tile.Key, tile.Key.Origin, cpuInstances.GetSubArray(slot * Capacity, Capacity), jobCount[0])) Rally.Core.RallyLog.Info($"overlay: {tile.Key} {jobCount[0]} trees placed ({SpeciesCounts(cpuInstances.GetSubArray(slot * Capacity, Capacity), jobCount[0])}; CPU scatter)");
            }
        }

        /// <summary>
        /// Room for the trees of <paramref name="slot"/>, four tiles at a time: a tile takes the first free slot, so the live tiles are the first ones
        /// and the rest of the store is never made (half a megabyte of web heap a tile on a phone, 2026-12-24).
        /// </summary>
        void HoldSlot(int slot)
        {
            int have = cpuInstances.IsCreated ? cpuInstances.Length / Capacity : 0;
            if (slot < have) return;
            var more = new NativeArray<TreeInstance>(math.min(slots, (slot / 4 + 1) * 4) * Capacity, Allocator.Persistent, NativeArrayOptions.UninitializedMemory);
            if (have > 0) { NativeArray<TreeInstance>.Copy(cpuInstances, more, cpuInstances.Length); cpuInstances.Dispose(); }
            cpuInstances = more;
        }

        public static string NameOf(int species) => SpeciesNames[species];
        static readonly string[] SpeciesNames = { "spruce", "pine", "birch", "mountain birch", "shrub", "broadleaf", "silver birch", "aspen", "rowan", "goat willow", "grey alder", "oak", "ash", "maple", "mountain spruce", "twisted pine" };
        static readonly int[] speciesCount = new int[VegetationSetSO.SpeciesCount];

        /// <summary>"spruce n, pine n, birch n, mountain birch n, shrub n, broadleaf n" for the per-tile overlay log line.</summary>
        public static string SpeciesCounts(NativeArray<TreeInstance> trees, int n)
        {
            System.Array.Clear(speciesCount, 0, speciesCount.Length);
            for (int i = 0; i < n; i++) { uint s = trees[i].Species; if (s < speciesCount.Length) speciesCount[s]++; }
            var sb = new System.Text.StringBuilder();
            for (int s = 0; s < speciesCount.Length; s++) if (s < VegetationSetSO.FirstKinds || speciesCount[s] > 0) sb.Append(s == 0 ? "" : ", ").Append(SpeciesNames[s]).Append(' ').Append(speciesCount[s]);
            return sb.ToString();
        }

        int SlotOf(TerrainTile tile) => System.Array.IndexOf(bySlot, tile);

        /// <summary>A place in the store for <paramref name="tile"/>: null when it has one or one is free, else the tile farthest from
        /// <paramref name="focus"/>, whose trees are dropped.</summary>
        public TerrainTile MakeRoom(TerrainTile tile, Utm33 focus)
        {
            if (SlotOf(tile) >= 0 || SlotOf(null) >= 0) return null;
            TerrainTile far = null; double best = -1;
            foreach (var t in bySlot) { double d = t.Key.RectDistance(focus); if (d > best) { best = d; far = t; } }
            ClearTile(far);
            return far;
        }

        public void ClearTile(TerrainTile tile)
        {
            int slot = SlotOf(tile);
            if (slot < 0) return;
            bySlot[slot] = null; planted[slot] = 0; present[slot] = 0; NearTileChanged(tile, true);
            index.RemoveTile(tile.Key);
            if (gpu) counts.SetData(zero, 0, slot, 1); else cpuCounts[slot] = 0;
        }

        /// <summary>Once per frame after FloatingOrigin.MaybeRebase.</summary>
        public void Render(Camera cam, int layer = 0)
        {
            SetAmbient();
            for (int s = 0; s < slots; s++)
            {
                var t = bySlot[s];
                originsCpu[s] = t == null ? float4.zero : new float4(FloatingOrigin.ToWorldXZ(t.Key.Origin), 0, 0);
            }
            float2 nearAt = FloatingOrigin.ToWorldXZ(nearOrigin);
            for (int s = 0; s < nearSlots; s++) originsCpu[slots + s] = new float4(nearAt, 0, 0);
            Shader.SetGlobalVector(TreeKeepId, new Vector4(Reaches.x, Reaches.y, 0, 0)); Shader.SetGlobalVector(CanopyToneId, CanopyTone());
            GeometryUtility.CalculateFrustumPlanes(cam, planes);
            // new RenderParams(material), not an object initializer: the default struct has renderingLayerMask 0, which URP's
            // colour passes filter out — the trees drew only into the shadow map and were invisible.
            var rp = new RenderParams(firstMaterial) { layer = layer, receiveShadows = true, worldBounds = new Bounds(cam.transform.position, new Vector3(4000, 2000, 4000)) };
            if (gpu)
            {
                long t0 = Rally.Core.FrameProbe.Start();
                tileOrigins.SetData(originsCpu);
                Rally.Core.FrameProbe.Stop(".gpu.veg.setdata", t0);
                t0 = Rally.Core.FrameProbe.Start();
                for (int p = 0; p < 6; p++) planeVecs[p] = new Vector4(planes[p].normal.x, planes[p].normal.y, planes[p].normal.z, planes[p].distance);
                cs.SetVectorArray("_FrustumPlanes", planeVecs);
                cs.SetVector("_CameraPos", cam.transform.position);
                for (int sp = 0; sp < protoLod.Length; sp++) protoLod[sp] = LodOf(MeshOf(sp));
                cs.SetVectorArray("_ProtoLod", protoLod);
                SetLodFade();
                cs.SetInt("_Capacity", Capacity); cs.SetInt("_Slots", slots + nearSlots); cs.SetVector(TreeKeepId, new Vector4(Reaches.x, Reaches.y, 0, 0)); cs.SetInt("_MaxVisible", MaxVisible); cs.SetInt("_KindVisible", KindVisible); cs.SetInt("_FarVisible", FarVisible); cs.SetVectorArray("_Mesh", meshOf); cs.SetInt("_Buckets", Buckets);
                cs.SetBuffer(kClear, "_DrawCounts", drawCounts);
                cs.Dispatch(kClear, (Buckets + 31) / 32, 1, 1);
                cs.SetBuffer(kCull, "_Instances", instances); cs.SetBuffer(kCull, "_Counts", counts); cs.SetBuffer(kCull, "_TileOrigins", tileOrigins);
                cs.SetBuffer(kCull, "_Visible", visible); cs.SetBuffer(kCull, "_DrawCounts", drawCounts);
                cs.Dispatch(kCull, ((slots + nearSlots) * Capacity + 63) / 64, 1, 1);
                cs.SetBuffer(kArgs, "_DrawCounts", drawCounts); cs.SetBuffer(kArgs, "_Args", args);
                cs.Dispatch(kArgs, (Buckets + 31) / 32, 1, 1);
                Rally.Core.FrameProbe.Stop(".gpu.veg.cull", t0);
                uint here = nearSet ? uint.MaxValue : 0;
                for (int s = 0; s < slots; s++) if (bySlot[s] != null) here |= present[s];
                for (int b = 0; b < Buckets; b++)
                {
                    var mesh = MeshFor(b);
                    if (mesh == null || materials[b] == null || b != Far && (here & 1u << speciesOf[b]) == 0) continue;
                    int lod = lodOf[b];
                    props[b].SetInt(OffsetId, Base(b));
                    rp.material = materials[b];
                    rp.matProps = props[b];
                    rp.shadowCastingMode = lod <= 1 || set.FarShadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
                    Graphics.RenderMeshIndirect(rp, mesh, args, 1, b);
                }
            }
            else
            {
                // Tiles first (whole tile out of range or out of view: skipped), then TreeCullJob over the trees of the
                // rest: LOD + frustum, binned per (species, LOD) bucket, then one instanced draw per bucket. Tint and
                // snow come from the shader (position hash, _TreeSnowLine).
                var camPos = (float3)cam.transform.position;
                for (int sp = 0; sp < protoLod.Length; sp++) { protoLod[sp] = LodOf(MeshOf(sp)); cullLod[sp] = protoLod[sp]; }
                SetLodFade();
                for (int p = 0; p < 6; p++) cullPlanes[p] = new float4((float3)planes[p].normal, planes[p].distance);
                float snowLine = 0, nearest = float.MaxValue;
                int tileCount = 0;
                for (int s = 0; s < slots; s++)
                {
                    var tile = bySlot[s];
                    if (tile == null || cpuCounts[s] == 0) continue;
                    float2 o = originsCpu[s].xy;
                    float dTile = math.distance(o, camPos.xz);
                    if (dTile < nearest) { nearest = dTile; snowLine = tile.SnowLine; }
                    float size = tile.Key.SizeM;
                    var tb = new Bounds(new Vector3(o.x + size / 2, camPos.y, o.y + size / 2), new Vector3(size, 4000, size));
                    if (math.sqrt(tb.SqrDistance(camPos)) > DrawDistance || !GeometryUtility.TestPlanesAABB(planes, tb)) continue;
                    cullTiles[tileCount++] = s;
                }
                if (!cpuInstances.IsCreated) return;   // no tile's trees yet
                var cull = new TreeCullJob
                {
                    Capacity = Capacity, MaxVisible = MaxVisible, KindVisible = KindVisible, FarVisible = FarVisible, Six = SixTrees, TileCount = tileCount, CamPos = camPos,
                    Instances = cpuInstances, Blocks = cpuBlocks, Origins = originsCpu, Tiles = cullTiles, Planes = cullPlanes, ProtoLod = cullLod,
                    Near = nearTrees, NearBlocks = nearBlocks, NearCount = nearSet ? places.Length : 0, NearOrigin = nearAt, KeepNear = Reaches,
                    BucketCounts = bucketCounts, Matrices = matrices, Starts = starts, Found = found,
                };
                cull.Run();
                if (starts[Buckets] > matrices.Length)
                {
                    int room = math.ceilpow2(starts[Buckets]); matrices.Dispose(); found.Dispose();
                    matrices = new NativeArray<Matrix4x4>(room, Allocator.Persistent, NativeArrayOptions.UninitializedMemory); found = new NativeArray<uint>(room, Allocator.Persistent, NativeArrayOptions.UninitializedMemory);
                    cull.Matrices = matrices; cull.Found = found;
                    cull.Run();
                    Rally.Core.RallyLog.Info($"trees: room for {room} drawn trees");
                }
                Shader.SetGlobalFloat(SnowLineId, snowLine);
                int drawn = 0;
                for (int b = 0; b < Buckets; b++) drawn += bucketCounts[b];
                Drawn = drawn;
                for (int b = 0; b < Buckets; b++)
                {
                    var mesh = MeshFor(b);
                    int n = bucketCounts[b];
                    if (n == 0 || mesh == null || materials[b] == null) continue;
                    rp.material = materials[b];
                    rp.matProps = props[b];
                    rp.shadowCastingMode = lodOf[b] <= 1 || set.FarShadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
                    Graphics.RenderMeshInstanced(rp, mesh, 0, matrices.GetSubArray(starts[b], n), n);
                }
            }
        }

        /// <summary>Each bucket's LOD switch below and above it (Tree.shader _LodFade: x the switch into this LOD or −1, y the one out
        /// of it, the draw distance for the impostor), for the dithered cross-fade (TreeLod).</summary>
        void SetLodFade()
        {
            for (int b = 0; b < Buckets; b++)
            {
                if (b == Far) continue;
                var ld = protoLod[speciesOf[b]];
                int lod = lodOf[b];
                props[b].SetVector(LodFadeId, new Vector4(lod > 0 ? ld[lod - 1] : -1f, ld[lod], 0, 0));
            }
            for (int sp = 0; sp < farLod.Length; sp++) farLod[sp] = new Vector4(protoLod[sp].z, protoLod[sp].w, MeshOf(sp), SixTrees ? TreeKinds.Wider(sp) : 1f);
            Shader.SetGlobalVectorArray(FarLodId, farLod);
        }

        static readonly int FarLodId = Shader.PropertyToID("_FarLod");
        readonly Vector4[] farLod = new Vector4[VegetationSetSO.SpeciesCount];
        static readonly int AmbientUpId = Shader.PropertyToID("_TreeAmbientUp"), AmbientDownId = Shader.PropertyToID("_TreeAmbientDown");
        static readonly Vector3[] ambientDirs = { Vector3.up, Vector3.down };
        readonly Color[] ambientOut = new Color[2];

        /// <summary>Rally/Tree's ambient: the scene's ambient probe evaluated up and down (see the shader for why not SampleSH).</summary>
        void SetAmbient()
        {
            RenderSettings.ambientProbe.Evaluate(ambientDirs, ambientOut);
            Shader.SetGlobalVector(AmbientUpId, ambientOut[0]);
            Shader.SetGlobalVector(AmbientDownId, ambientOut[1]);
        }

        public void Dispose()
        {
            originsCpu.Dispose(); zero.Dispose(); DisposeNear(); kinds.Dispose(); kindBuffer?.Dispose(); tileOrigins?.Dispose(); extraBuffer?.Dispose(); tileCopy?.Dispose(); if (extraCpu.IsCreated) extraCpu.Dispose(); pathBuffer?.Dispose(); if (pathBits.IsCreated) pathBits.Dispose();
            instances?.Dispose(); counts?.Dispose(); visible?.Dispose(); drawCounts?.Dispose(); args?.Dispose();
            if (cpuInstances.IsCreated) cpuInstances.Dispose();
            if (cpuCounts.IsCreated) { cpuBlocks.Dispose(); cpuCounts.Dispose(); jobCount.Dispose(); matrices.Dispose(); starts.Dispose(); found.Dispose(); bucketCounts.Dispose(); cullTiles.Dispose(); cullPlanes.Dispose(); cullLod.Dispose(); }
            foreach (var m in materials) if (m != null) RallyObjects.Destroy(m);
        }
    }
}
