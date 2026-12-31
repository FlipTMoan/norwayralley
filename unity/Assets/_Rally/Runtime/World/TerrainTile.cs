using System;
using Rally.Core;
using Unity.Collections;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;

namespace Rally.World
{
    /// <summary>
    /// One streamed tile: its slice in the <see cref="TileAtlas"/> plus the CPU <see cref="HeightGrid"/>
    /// the car drives on. The GPU heightmap is built from exactly this grid (or carved on the GPU and
    /// read back into it), so the drawn ground and the physics ground are the same numbers.
    /// No MonoBehaviour: TileWorld creates and disposes these from the scheduler's events.
    /// </summary>
    public sealed class TerrainTile : IDisposable
    {
        public readonly TileKey Key;
        public readonly TileAtlas Atlas;
        public readonly int Slice;
        public readonly HeightGrid Grid;        // carved heights, what the car reads
        public NativeArray<float> Base;          // untouched DTM, what the carve starts from
        public NativeArray<byte> Mask;           // CPU carve mask (CPU path; stays zero on the GPU path)
        public NativeArray<Color32> Cover;       // coarse tiles: CPU copy of the cover texture (species/crown/class): CPU scatter, verge plants
        public double Latitude;                  // for the tree line / snow line
        public float TreeLine, SnowLine;
        /// <summary>The line the wood and the heath go by: <see cref="TreeLine"/>, down to under the sea on the outer coast of the north (HeathLine). Farms, houses, birds and snow poles go by TreeLine.</summary>
        public float PlantLine;
        /// <summary>The wood as dense as it is, a <see cref="ForestCover.Code"/> a cover cell; the cover's alpha has what the tile's budget leaves of it (VegetationRenderer.Near.cs).</summary>
        public NativeArray<byte> FullWood;
        /// <summary>The shares of the tree kinds here (TreeKinds.Table).</summary>
        public float[] Kinds;
        /// <summary>The mountain shrub belt's scale (LandcoverSplat.Budget: what the forest leaves of the store; 1 = full).</summary>
        public float BeltScale = 1f;
        public bool HasHeights, CpuInSync = true;
        /// <summary>Restored from a baked record (TileWorld.OnTileBaked): its carve came with it, so TileWorld never carves it again.</summary>
        public bool Frozen;
        public uint GpuVersion;
        public ulong HoleMask;                   // coarse tiles: fine tiles that cover them (TileScheduler.HoleMask)
        public float ReadyAt;                    // Time.realtimeSinceStartup when its ground was shown (TileWorld lead statistics)
        public float Fade = 1f;                  // fine tiles: 0 → 1 over TileWorld.FineFadeSeconds after they arrive (blend weight towards the coarse ground)
        public object UserData;                  // roads/water/buildings views attach their per-tile state here
        bool disposed;
        int pendingReadbacks;

        public TerrainTile(TileKey key, TileAtlas atlas)
        {
            Key = key; Atlas = atlas;
            Slice = atlas.Allocate();
            Grid = new HeightGrid(atlas.N, key.CellM, key.Origin);
            Base = new NativeArray<float>(atlas.N * atlas.N, Allocator.Persistent, NativeArrayOptions.UninitializedMemory);
            Mask = new NativeArray<byte>(atlas.N * atlas.N, Allocator.Persistent, NativeArrayOptions.ClearMemory);
        }

        /// <summary>
        /// The fetched DTM arrives: keep it as the base (after <paramref name="prepare"/> — TileWorld bends its edges onto the
        /// neighbours'), start the carved grid equal to it, upload both slices.
        /// </summary>
        public void SetBase(NativeArray<float> dtm, Action<NativeArray<float>> prepare = null)
        {
            dtm.CopyTo(Base);
            prepare?.Invoke(Base);
            Base.CopyTo(Grid.Heights);
            UploadBase();
            HasHeights = true;
            UploadHeights();
        }

        /// <summary><see cref="Base"/> to the compute carve's texture, where there is one.</summary>
        public void UploadBase() { if (Atlas.Base != null) Atlas.UploadSlice(Atlas.Base, Base, Slice); }

        /// <summary>CPU grid → GPU slice. On the compute path the carve itself fills the slice, so this only copies the base.</summary>
        public void UploadHeights()
        {
            if (Atlas.Compute)
            {
                // No carve yet: the heights slice must still show the base. A zero-segment carve does that
                // (ComputeCarver resets the slice on its first dispatch); TileWorld calls Carve right after SetBase.
                return;
            }
            Atlas.UploadSlice(Atlas.Heights, Grid.Heights, Slice);
            Atlas.UploadSlice(Atlas.Mask, Mask, Slice);
            GpuVersion = Grid.Version;
        }

        /// <summary>
        /// A baked tile's <see cref="Base"/>, <see cref="Grid"/> heights and <see cref="Mask"/> are filled in: upload all three
        /// slices (no stitch, no carve). On the compute path the heights and mask are random-write arrays that only the carve
        /// writes, so they go up through the RFloat staging texture and CopyTexture instead.
        /// </summary>
        public void SetBaked()
        {
            UploadBase();
            HasHeights = true;
            Grid.Version++;
            CpuInSync = true;
            if (!Atlas.Compute) { UploadHeights(); return; }
            Atlas.UploadComputeSlice(Atlas.Heights, Grid.Heights, Slice);
            var mask = new NativeArray<float>(Mask.Length, Allocator.Temp, NativeArrayOptions.UninitializedMemory);
            for (int i = 0; i < mask.Length; i++) mask[i] = Mask[i] / 255f;
            Atlas.UploadComputeSlice(Atlas.Mask, mask, Slice);
            mask.Dispose();
            GpuVersion++;
        }

        public void Carve(ICarver carver, NativeArray<CarveSegment> segments, int count) => carver.Carve(this, segments, count);

        /// <summary>After a GPU carve: read the slice back into the HeightGrid (bumping its Version) so the car feels the new ground.</summary>
        public void SyncCpu(Action<TerrainTile> onDone = null)
        {
            if (!Atlas.Compute || CpuInSync || disposed) { onDone?.Invoke(this); return; }
            if (!SystemInfo.supportsAsyncGPUReadback) { RallyLog.Warn("AsyncGPUReadback unsupported: CPU heights stay uncarved"); return; }
            pendingReadbacks++;
            uint version = GpuVersion;
            AsyncGPUReadback.Request(Atlas.Heights, 0, 0, Atlas.N, 0, Atlas.N, Slice, 1, TextureFormat.RFloat, req =>
            {
                pendingReadbacks--;
                if (disposed) return;
                if (req.hasError) { RallyLog.Warn($"Readback failed for {Key}"); return; }
                req.GetData<float>(0).CopyTo(Grid.Heights);
                Grid.Version++;
                if (version == GpuVersion) CpuInSync = true;   // a newer carve may already be in flight
                onDone?.Invoke(this);
            });
        }

        /// <summary>Bilinear sample of the untouched DTM (the "natural ground" the road profile blends to).</summary>
        public float SampleBase(Utm33 p)
        {
            int n = Grid.N;
            float fx = math.clamp((float)((p.E - Grid.Origin.E) / Grid.CellM), 0, n - 1.0001f);
            float fy = math.clamp((float)((p.N - Grid.Origin.N) / Grid.CellM), 0, n - 1.0001f);
            int c = (int)fx, r = (int)fy;
            float tx = fx - c, ty = fy - r;
            float h00 = Base[r * n + c], h10 = Base[r * n + c + 1], h01 = Base[(r + 1) * n + c], h11 = Base[(r + 1) * n + c + 1];
            return math.lerp(math.lerp(h00, h10, tx), math.lerp(h01, h11, tx), ty);
        }

        /// <summary>Bilinear sample of the CPU carve mask, 0..1 (1 = flat band). CPU path only: zero on the GPU path.</summary>
        public float SampleMask(Utm33 p)
        {
            int n = Grid.N;
            if (!Mask.IsCreated) return 0f;
            float fx = math.clamp((float)((p.E - Grid.Origin.E) / Grid.CellM), 0, n - 1.0001f);
            float fy = math.clamp((float)((p.N - Grid.Origin.N) / Grid.CellM), 0, n - 1.0001f);
            int c = (int)fx, r = (int)fy;
            float tx = fx - c, ty = fy - r;
            float m00 = Mask[r * n + c], m10 = Mask[r * n + c + 1], m01 = Mask[(r + 1) * n + c], m11 = Mask[(r + 1) * n + c + 1];
            return math.lerp(math.lerp(m00, m10, tx), math.lerp(m01, m11, tx), ty) / 255f;
        }

        /// <summary>Slope (rise per metre) of the carved grid at a point, from the cell's gradient (terrain.js slope).</summary>
        public float Slope(Utm33 p)
        {
            int n = Grid.N;
            int c = math.clamp((int)((p.E - Grid.Origin.E) / Grid.CellM), 1, n - 2), r = math.clamp((int)((p.N - Grid.Origin.N) / Grid.CellM), 1, n - 2);
            float gx = (Grid[c + 1, r] - Grid[c - 1, r]) / (2 * Grid.CellM), gy = (Grid[c, r + 1] - Grid[c, r - 1]) / (2 * Grid.CellM);
            return math.sqrt(gx * gx + gy * gy);
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            Grid.Dispose();
            if (Base.IsCreated) Base.Dispose();
            if (Mask.IsCreated) Mask.Dispose();
            if (Cover.IsCreated) Cover.Dispose();
            if (FullWood.IsCreated) FullWood.Dispose();
            Atlas.Release(Slice);
        }
    }
}
