using System;
using System.Collections.Generic;
using Unity.Collections;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;

namespace Rally.World
{
    /// <summary>
    /// The GPU side of all tiles of one kind: texture arrays with one slice per live tile, so the
    /// clipmap shader reaches any tile through a slice index instead of a material switch.
    ///   Base    untouched DTM (RFloat), uploaded from the CPU
    ///   Heights carved heights (RFloat): a random-write RenderTexture array when compute is available
    ///           (Carve.compute writes it, AsyncGPUReadback reads it back), else a plain Texture2DArray
    ///           re-uploaded after the CPU carve
    ///   Mask    carve mask, same shape (1 flat band, 0.5 blend, 0 untouched)
    ///   Splat, Splat2  ground layer weights RGBA8 (coarse tiles only), eight layers in LandcoverSplat order, grass = remainder
    ///   Cover   species / crown / cover class RGBA8 (coarse tiles only), read by Scatter.compute
    /// Slices come from a free list; a tile keeps its slice for life. Where Graphics.CopyTexture is unsupported (WebGL 2) the
    /// CPU-written arrays are render-texture arrays and a slice goes up as a blit of its staging texture: Texture2DArray.Apply
    /// re-sends every slice (25 MB for the coarse heights), and a tile's few uploads and re-carves sent ~100 MB through the
    /// browser's GPU process, seconds per tile when that process is busy (2026-12-09).
    /// </summary>
    public sealed class TileAtlas : IDisposable
    {
        public readonly int N, Slices, SplatRes;
        public readonly bool Compute;
        /// <summary>The uncarved heights for Carve.compute, the only shader that reads them; null without compute (WebGL 2), where the carve works on <see cref="TerrainTile.Base"/>: 10.6 MB on a phone went there unread (2026-12-28).</summary>
        public readonly Texture Base;
        public readonly Texture Heights;
        public readonly Texture Mask;
        public readonly RenderTexture BestD, BestY, LayerD, Low, LowWide;   // compute scratch (Carve.compute)
        public readonly Texture Splat, Splat2, Cover; // null for fine tiles
        /// <summary>The CPU-written arrays are render textures filled slice by slice with a blit (no CopyTexture: WebGL 2).</summary>
        public readonly bool BlitSlices;
        readonly Stack<int> free = new Stack<int>();
        readonly Texture2D stagingF, stagingB, stagingRGBA;   // one slice's worth, so an upload never re-sends the whole array
        readonly Material sliceCopy;   // Hidden/Rally/SliceCopy: full-precision texel copy into a slice (BlitSlices)

        public TileAtlas(int n, int slices, int splatRes, bool compute)
        {
            N = n; Slices = slices; SplatRes = splatRes; Compute = compute;
            var copy = Resources.Load<Shader>("Atlas/SliceCopy");
            BlitSlices = SystemInfo.copyTextureSupport == CopyTextureSupport.None && SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null && copy != null && copy.isSupported;
            if (BlitSlices) sliceCopy = new Material(copy) { name = "SliceCopy" };
            if (compute)
            {
                Base = BlitSlices ? NewArrayRT(n, slices, "TileBase", RenderTextureFormat.RFloat, FilterMode.Bilinear, false)
                    : new Texture2DArray(n, n, slices, TextureFormat.RFloat, false, true) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp, name = "TileBase" };
                Heights = NewArrayRT(n, slices, "TileHeights");
                Mask = NewArrayRT(n, slices, "TileMask");
                BestD = new RenderTexture(n, n, 0, RenderTextureFormat.RFloat) { enableRandomWrite = true, name = "CarveBestD" };
                BestD.Create();
                BestY = new RenderTexture(n, n, 0, RenderTextureFormat.RFloat) { enableRandomWrite = true, name = "CarveBestY" };
                BestY.Create();
                LayerD = new RenderTexture(n, n, 0, RenderTextureFormat.RFloat) { enableRandomWrite = true, name = "CarveLayerD" };
                LayerD.Create();
                Low = new RenderTexture(n, n, 0, RenderTextureFormat.RFloat) { enableRandomWrite = true, name = "CarveLow" };
                Low.Create();
                LowWide = new RenderTexture(n, n, 0, RenderTextureFormat.RFloat) { enableRandomWrite = true, name = "CarveLowWide" };
                LowWide.Create();
            }
            else if (BlitSlices)
            {
                Heights = NewArrayRT(n, slices, "TileHeights", RenderTextureFormat.RFloat, FilterMode.Bilinear, false);
                Mask = NewArrayRT(n, slices, "TileMask", RenderTextureFormat.R8, FilterMode.Bilinear, false);
            }
            else
            {
                Heights = new Texture2DArray(n, n, slices, TextureFormat.RFloat, false, true) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp, name = "TileHeights" };
                Mask = new Texture2DArray(n, n, slices, TextureFormat.R8, false, true) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp, name = "TileMask" };
            }
            if (splatRes > 0 && BlitSlices)
            {
                Splat = NewArrayRT(splatRes, slices, "TileSplat", RenderTextureFormat.ARGB32, FilterMode.Bilinear, false);
                Splat2 = NewArrayRT(splatRes, slices, "TileSplat2", RenderTextureFormat.ARGB32, FilterMode.Bilinear, false);
                Cover = NewArrayRT(splatRes, slices, "TileCover", RenderTextureFormat.ARGB32, FilterMode.Point, false);
            }
            else if (splatRes > 0)
            {
                Splat = new Texture2DArray(splatRes, splatRes, slices, TextureFormat.RGBA32, false, true) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp, name = "TileSplat" };
                Splat2 = new Texture2DArray(splatRes, splatRes, slices, TextureFormat.RGBA32, false, true) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp, name = "TileSplat2" };
                Cover = new Texture2DArray(splatRes, splatRes, slices, TextureFormat.RGBA32, false, true) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, name = "TileCover" };
            }
            for (int i = slices - 1; i >= 0; i--) free.Push(i);
            stagingF = new Texture2D(n, n, TextureFormat.RFloat, false, true) { name = "StagingF" };
            stagingB = new Texture2D(n, n, TextureFormat.R8, false, true) { name = "StagingB" };
            if (splatRes > 0) stagingRGBA = new Texture2D(splatRes, splatRes, TextureFormat.RGBA32, false, true) { name = "StagingRGBA" };
        }

        /// <summary>
        /// Upload one slice: through a staging texture and Graphics.CopyTexture (only that slice crosses the bus), or, where
        /// CopyTexture is unsupported, a blit of the staging texture into the render-texture array's slice (<see cref="BlitSlices"/>);
        /// SetPixelData + Apply on a Texture2DArray (re-sends every slice) only without graphics (tests).
        /// </summary>
        public void UploadSlice<T>(Texture target, NativeArray<T> data, int slice) where T : struct
        {
            var staging = target == Splat || target == Splat2 || target == Cover ? stagingRGBA : target == Mask ? stagingB : stagingF;
            if (BlitSlices && target is RenderTexture rt)
            {
                staging.SetPixelData(data, 0);
                staging.Apply(false, false);
                Graphics.Blit(staging, rt, sliceCopy, 0, slice);
            }
            else if (SystemInfo.copyTextureSupport != CopyTextureSupport.None && staging != null)
            {
                staging.SetPixelData(data, 0);
                staging.Apply(false, false);
                Graphics.CopyTexture(staging, 0, 0, target, slice, 0);
            }
            else if (target is Texture2DArray array)
            {
                array.SetPixelData(data, 0, slice);
                array.Apply(false, false);
            }
        }

        /// <summary>
        /// One RFloat slice into a compute-path array (<see cref="Heights"/> / <see cref="Mask"/> are random-write RenderTextures
        /// that only Carve.compute writes): through the RFloat staging texture and Graphics.CopyTexture (a baked tile's heights).
        /// </summary>
        public void UploadComputeSlice(Texture target, NativeArray<float> data, int slice)
        {
            if ((SystemInfo.copyTextureSupport & CopyTextureSupport.TextureToRT) == 0) { Rally.Core.RallyLog.Warn("CopyTexture to a RenderTexture unsupported: baked heights not uploaded"); return; }
            stagingF.SetPixelData(data, 0);
            stagingF.Apply(false, false);
            Graphics.CopyTexture(stagingF, 0, 0, target, slice, 0);
        }

        static RenderTexture NewArrayRT(int n, int slices, string name) => NewArrayRT(n, slices, name, RenderTextureFormat.RFloat, FilterMode.Bilinear, true);

        static RenderTexture NewArrayRT(int n, int slices, string name, RenderTextureFormat format, FilterMode filter, bool randomWrite)
        {
            var desc = new RenderTextureDescriptor(n, n, format, 0)
            {
                dimension = TextureDimension.Tex2DArray, volumeDepth = slices, enableRandomWrite = randomWrite, useMipMap = false, msaaSamples = 1, sRGB = false,
            };
            var rt = new RenderTexture(desc) { filterMode = filter, wrapMode = TextureWrapMode.Clamp, name = name };
            rt.Create();
            return rt;
        }

        public int Allocate() => free.Count > 0 ? free.Pop() : throw new InvalidOperationException("TileAtlas full: raise Slices");
        public void Release(int slice) => free.Push(slice);

        public void Dispose()
        {
            RallyObjects.Destroy(Base);
            RallyObjects.Destroy(Heights);
            RallyObjects.Destroy(Mask);
            if (BestD != null) BestD.Release();
            if (BestY != null) BestY.Release();
            if (LayerD != null) LayerD.Release(); if (Low != null) Low.Release(); if (LowWide != null) LowWide.Release();
            if (Splat != null) RallyObjects.Destroy(Splat);
            if (Splat2 != null) RallyObjects.Destroy(Splat2);
            if (Cover != null) RallyObjects.Destroy(Cover);
            RallyObjects.Destroy(stagingF); RallyObjects.Destroy(stagingB); if (stagingRGBA != null) RallyObjects.Destroy(stagingRGBA);
            if (sliceCopy != null) RallyObjects.Destroy(sliceCopy);
        }
    }
}
