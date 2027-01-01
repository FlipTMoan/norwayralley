using System;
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
    /// The dense wood near the car (owner 31 Dec 2026: "density of forest is wrong. Typically not dense enough"). A tile's budget holds a seventh to a third of a closed wood's trees; the rest
    /// of them are planted here in blocks of 128 m, only within <see cref="VegetationQuality.NearWood"/> of the car: a block at a time as it comes nearer, long before its trees show
    /// (<see cref="TreeLod.Keep"/> fades each in at its own distance). A cell's trees are drawn by the same lot as the tile's and only go on counting, so none stands twice.
    /// </summary>
    public sealed partial class VegetationRenderer
    {
        public const float NearBlockM = 128f;
        const int NearRoom = TreeBlock.Cells * TreeBlock.Cells * ScatterJob.NearPerCell;   // trees a block may add
        /// <summary>A block is kept this far (m) past the reach before its place is given to another.</summary>
        const float NearHold = 70f;

        struct NearPlace { public int2 Block; public TerrainTile Tile; public bool Used, Stale; }
        NearPlace[] places;
        NativeArray<TreeInstance> nearTrees;      // CPU path: places × NearRoom
        NativeArray<TreeBlock> nearBlocks;
        NativeArray<int> nearCount;
        GraphicsBuffer nearFull, nearCopy;
        readonly float[] fullScratch = new float[TreeBlock.Cells * TreeBlock.Cells];
        int kNear = -1, kNearCopy, nearSlots;
        Utm33 nearOrigin, nearFocus; bool nearSet; float lastPlant;
        /// <summary>The path masks of the tiles round the car, for blocks planted after their tile (128 kB each).</summary>
        readonly List<(TerrainTile tile, NativeArray<uint> bits, bool any)> pathMasks = new List<(TerrainTile, NativeArray<uint>, bool)>();
        const int PathMasks = 4;
        static readonly int TreeKeepId = Shader.PropertyToID("_TreeKeep");

        /// <summary>A link's own reach for comparing (&amp;nearwood=0: only the tiles' trees; =200: gone at 200 m, whole to half of it; =90,200; at most the device's own); null: by device and level.</summary>
        public static float2? NearAsked;
        float2 Reaches => NearAsked is float2 a ? math.min(a, VegetationQuality.NearWood(VegetationLevel.High, phone)) : VegetationQuality.NearWood(VegetationQuality.Current, phone);

        /// <summary>"0", "200" or "90,200" from a link; null when it is none of them.</summary>
        public static float2? ParseReach(string s)
        {
            var p = s?.Split(','); var inv = System.Globalization.CultureInfo.InvariantCulture; const System.Globalization.NumberStyles num = System.Globalization.NumberStyles.Float;
            if (p == null || p.Length > 2 || !float.TryParse(p[p.Length - 1], num, inv, out float end) || end < 0) return null;
            float whole = end / 2;
            if (p.Length == 2 && !float.TryParse(p[0], num, inv, out whole) || whole < 0 || whole > end || end > 0 && whole == end) return null;
            return new float2(whole, end);
        }

        /// <summary>The ground under closed wood goes over to the tone of the crowns where the dense wood thins out (TerrainGround.hlsl CanopyTone); &amp;canopy=0: from 450 m on.</summary>
        public static bool Canopy = true;
        static readonly int CanopyToneId = Shader.PropertyToID("_CanopyTone");
        Vector4 CanopyTone() { float r = math.max(Reaches.y, 140f); return new Vector4(r * 0.9f, r * 1.6f, Canopy ? 1 : 0, 0); }

        /// <summary>Blocks planted now and their trees (CPU path), the longest a block took (ms): debug window, tests.</summary>
        public string NearStats()
        {
            int n = 0, trees = 0; for (int p = 0; p < places.Length; p++) if (places[p].Used) { n++; if (!gpu) trees += nearBlocks[p].Count; }
            return FormattableString.Invariant($"near wood {n} of {places.Length} blocks{(gpu ? "" : $", {trees} trees")}, reach {Reaches.y:0} m, longest block {nearWorst:0.0} ms, {nearPlanted} planted");
        }
        double nearWorst; int nearPlanted;

        /// <summary>The near wood's trees, places from the returned origin (CPU path; the forest survey, Editor/PreviewForest).</summary>
        public Utm33 NearTrees(List<TreeInstance> into)
        {
            if (nearTrees.IsCreated) for (int p = 0; p < places.Length; p++) for (int k = 0; k < nearBlocks[p].Count; k++) into.Add(nearTrees[nearBlocks[p].Start + k]);
            return nearOrigin;
        }

        static int PlacesFor(float reach) { float r = reach + NearHold + NearBlockM; return (int)math.ceil(math.PI * r * r / (NearBlockM * NearBlockM)) + 4; }

        void MakeNear()
        {
            places = new NearPlace[PlacesFor(VegetationQuality.NearWood(VegetationLevel.High, phone).y)];
            if (gpu)
            {
                if (cs.HasKernel("ScatterBlock")) { kNear = cs.FindKernel("ScatterBlock"); kNearCopy = cs.FindKernel("CopyBlock"); nearSlots = (places.Length * NearRoom + Capacity - 1) / Capacity; }
                nearFull = new GraphicsBuffer(GraphicsBuffer.Target.Structured, fullScratch.Length, 4);
                nearCopy = new GraphicsBuffer(GraphicsBuffer.Target.Structured, NearRoom, TreeInstance.Stride);
            }
            else
            {
                nearTrees = new NativeArray<TreeInstance>(places.Length * NearRoom, Allocator.Persistent, NativeArrayOptions.UninitializedMemory);
                nearBlocks = new NativeArray<TreeBlock>(places.Length, Allocator.Persistent); nearCount = new NativeArray<int>(1, Allocator.Persistent);
            }
        }

        void DisposeNear()
        {
            nearFull?.Dispose(); nearCopy?.Dispose();
            if (nearTrees.IsCreated) { nearTrees.Dispose(); nearBlocks.Dispose(); nearCount.Dispose(); }
            foreach (var m in pathMasks) m.bits.Dispose();
            pathMasks.Clear();
        }

        /// <summary>The tile's trees are planted again or gone: its near blocks follow (they keep their trees until then), its path mask is the one just made.</summary>
        void NearTileChanged(TerrainTile tile, bool gone)
        {
            for (int p = 0; p < places.Length; p++)
                if (places[p].Used && places[p].Tile == tile) { if (gone) Drop(p); else places[p].Stale = true; }
            for (int m = pathMasks.Count - 1; m >= 0; m--) if (pathMasks[m].tile == tile) { pathMasks[m].bits.Dispose(); pathMasks.RemoveAt(m); }
        }

        void KeepPathMask(TerrainTile tile, NativeArray<uint> bits, bool any, Utm33 focus)
        {
            if (pathMasks.Count >= PathMasks)
            {
                int far = 0; for (int m = 1; m < pathMasks.Count; m++) if (pathMasks[m].tile.Key.RectDistance(focus) > pathMasks[far].tile.Key.RectDistance(focus)) far = m;
                pathMasks[far].bits.Dispose(); pathMasks.RemoveAt(far);
            }
            pathMasks.Add((tile, new NativeArray<uint>(bits, Allocator.Persistent), any));
        }

        static Bounds25833 BlockBounds(int2 b) => new Bounds25833(b.x * (double)NearBlockM, b.y * (double)NearBlockM, (b.x + 1) * (double)NearBlockM, (b.y + 1) * (double)NearBlockM);
        static double BlockDistance(int2 b, Utm33 p)
        {
            double dx = math.max(math.max(b.x * (double)NearBlockM - p.E, p.E - (b.x + 1) * (double)NearBlockM), 0), dy = math.max(math.max(b.y * (double)NearBlockM - p.N, p.N - (b.y + 1) * (double)NearBlockM), 0);
            return math.sqrt(dx * dx + dy * dy);
        }

        void Drop(int p)
        {
            var had = places[p]; places[p] = default;
            if (!gpu) nearBlocks[p] = default;
            else if (kNear >= 0) { cs.SetInt("_NearOn", 0); BindBlock(p, had.Tile); cs.Dispatch(kNear, 1, 1, 1); }
            index.SetNear(had.Block, NearBlockM, nearOrigin, default, 0, set, false);
        }

        /// <summary>
        /// One block a frame at most, the nearest that lacks its trees; at 100 km/h a new one is wanted every second or so. Blocks past the reach give their place up first.
        /// </summary>
        /// <param name="keepClear">The lines no tree may grow through on a tile (TileWorld.KeepClear), asked once a tile.</param>
        public void PlantNear(Utm33 focus, Func<TerrainTile, List<PathMask.Line>> keepClear)
        {
            float reach = Reaches.y; nearFocus = focus;
            if (gpu && kNear < 0) return;
            for (int p = 0; p < places.Length; p++) if (places[p].Used && BlockDistance(places[p].Block, focus) > (reach > 0 ? reach + NearHold : 0)) Drop(p);
            if (reach <= 0) return;
            int free = -1; for (int p = 0; p < places.Length; p++) if (!places[p].Used) { free = p; break; }
            int r = (int)math.ceil(reach / NearBlockM); var at = new int2((int)math.floor(focus.E / NearBlockM), (int)math.floor(focus.N / NearBlockM));
            int2 best = default; double bestD = double.MaxValue; int bestPlace = -1; TerrainTile bestTile = null;
            for (int j = -r; j <= r; j++)
                for (int i = -r; i <= r; i++)
                {
                    var b = at + new int2(i, j); double d = BlockDistance(b, focus);
                    if (d > reach || d >= bestD) continue;
                    int have = PlaceOf(b);
                    if (have >= 0 && !places[have].Stale || have < 0 && free < 0) continue;
                    var tile = TileAt(b);
                    if (tile == null) continue;
                    best = b; bestD = d; bestPlace = have >= 0 ? have : free; bestTile = tile;
                }
            // Not on top of a frame whose work is spent (a tile's carve, houses), but a quarter of a second is the longest it waits: the block is still far from where its trees show.
            if (bestPlace < 0 || !WorkBudget.Left && Time.unscaledTime - lastPlant < 0.25f && bestD > Reaches.x) return;
            lastPlant = Time.unscaledTime;
            long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
            Plant(bestPlace, best, bestTile, focus, keepClear);
            nearWorst = math.max(nearWorst, (System.Diagnostics.Stopwatch.GetTimestamp() - t0) * 1000.0 / System.Diagnostics.Stopwatch.Frequency); nearPlanted++;
        }

        int PlaceOf(int2 block) { for (int p = 0; p < places.Length; p++) if (places[p].Used && math.all(places[p].Block == block)) return p; return -1; }

        /// <summary>The planted tile a block lies in.</summary>
        TerrainTile TileAt(int2 block)
        {
            var key = TileKey.At(TileKind.Coarse, new Utm33((block.x + 0.5) * NearBlockM, (block.y + 0.5) * NearBlockM));
            foreach (var t in bySlot) if (t != null && t.Key.Equals(key) && t.FullWood.IsCreated && t.Cover.IsCreated) return t;
            return null;
        }

        void BindBlock(int place, TerrainTile tile)
        {
            cs.SetInt("_NearStart", slots * Capacity + place * NearRoom);
            cs.SetTexture(kNear, "_CoverAtlas", atlas.Cover); cs.SetTexture(kNear, "_HeightsCoarse", atlas.Heights); cs.SetTexture(kNear, "_MaskCoarse", atlas.Mask);
            cs.SetBuffer(kNear, "_Instances", instances); cs.SetBuffer(kNear, "_Full", nearFull); cs.SetBuffer(kNear, "_Paths", pathBuffer); cs.SetBuffer(kNear, "_Kinds", kindBuffer);
            cs.SetInt("_Slice", tile.Slice);
        }

        void Plant(int place, int2 block, TerrainTile tile, Utm33 focus, Func<TerrainTile, List<PathMask.Line>> keepClear)
        {
            // One origin for all near trees. A float is good for 4 mm at 50 km: then everything is planted again from a new one.
            if (!nearSet || math.length(focus.Minus(nearOrigin)) > 50000) { for (int p = 0; p < places.Length; p++) if (places[p].Used) Drop(p); nearOrigin = tile.Key.Origin; nearSet = true; }
            int mask = -1; for (int m = 0; m < pathMasks.Count; m++) if (pathMasks[m].tile == tile) mask = m;
            if (mask < 0)
            {
                // The tile was planted before the car came near it. Its mask costs several times a block: it has the frame to itself, the trees come in the next.
                var lines = keepClear?.Invoke(tile); bool some = lines != null && lines.Count > 0;
                if (some) PathMask.Fill(pathBits, lines);
                KeepPathMask(tile, pathBits, some, focus);
                return;
            }
            var (_, bits, any) = pathMasks[mask];
            const int B = TreeBlock.Cells; int res = atlas.SplatRes;
            var local = new int2((int)math.round((block.x * (double)NearBlockM - tile.Key.Origin.E) / NearBlockM), (int)math.round((block.y * (double)NearBlockM - tile.Key.Origin.N) / NearBlockM));
            var shift = (float2)tile.Key.Origin.Minus(nearOrigin);
            uint seed = ScatterJob.Hash3(new uint3((uint)tile.Key.I, (uint)tile.Key.J, 7u));
            places[place] = new NearPlace { Block = block, Tile = tile, Used = true };
            if (gpu)
            {
                for (int q = 0; q < fullScratch.Length; q++) fullScratch[q] = ForestCover.Trees(tile.FullWood[(local.y * B + q / B) * res + local.x * B + q % B] / 255f);
                nearFull.SetData(fullScratch); kindBuffer.SetData(tile.Kinds, 0, 0, TreeKinds.Length);
                if (any) pathBuffer.SetData(bits);
                BindBlock(place, tile);
                cs.SetInt("_NearOn", 1); cs.SetInts("_NearCell", local.x * B, local.y * B); cs.SetVector("_NearShift", new Vector4(shift.x, shift.y, 0, 0)); cs.SetInt("_PathsN", any ? PathMask.N : 0);
                cs.SetInt("_Res", res); cs.SetInt("_N", atlas.N); cs.SetFloat("_CellM", tile.Key.CellM); cs.SetFloat("_CoverCell", tile.Key.SizeM / res); cs.SetFloat("_Density", Density); cs.SetFloat("_Scale", Scale);
                cs.SetFloat("_TreeLine", tile.PlantLine); cs.SetFloat("_SnowLine", tile.SnowLine); cs.SetInt("_Seed", unchecked((int)seed));
                cs.Dispatch(kNear, 1, 1, 1);
                cs.SetBuffer(kNearCopy, "_Instances", instances); cs.SetBuffer(kNearCopy, "_TileCopy", nearCopy);
                cs.Dispatch(kNearCopy, (NearRoom + 63) / 64, 1, 1);
                var origin = nearOrigin;
                AsyncGPUReadback.Request(nearCopy, q =>
                {
                    if (!zero.IsCreated || q.hasError || !places[place].Used || math.any(places[place].Block != block)) return;
                    index.SetNear(block, NearBlockM, origin, q.GetData<TreeInstance>(), NearRoom, set);
                });
                return;
            }
            NativeArray<float>.Copy(tile.Kinds, kinds, TreeKinds.Length);
            var into = nearTrees.GetSubArray(place * NearRoom, NearRoom);
            new ScatterJob
            {
                Near = true, Block = local.y * (res / B) + local.x, Shift = shift, Full = tile.FullWood,
                Res = res, N = atlas.N, Capacity = NearRoom, CellM = tile.Key.CellM, CoverCell = tile.Key.SizeM / res, Density = Density, TreeLine = tile.PlantLine, SnowLine = tile.SnowLine, Scale = Scale, Seed = seed,
                Kinds = kinds, Cover = tile.Cover, Heights = tile.Grid.Heights, Mask = tile.Mask, Out = into, Count = nearCount, Paths = any ? bits : default, Extra = extraCpu.IsCreated ? extraCpu : (extraCpu = new NativeArray<float4>(64, Allocator.Persistent)),
            }.Run();
            int n = nearCount[0]; var box = new TreeBlock { Start = place * NearRoom, Count = n, Lo = float.MaxValue, Hi = float.MinValue };
            for (int k = 0; k < n; k++) { box.Lo = math.min(box.Lo, into[k].Pos); box.Hi = math.max(box.Hi, into[k].Pos); }
            nearBlocks[place] = box;
            index.SetNear(block, NearBlockM, nearOrigin, into, n, set);
        }
    }
}
