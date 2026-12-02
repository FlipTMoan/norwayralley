using System;
using System.Collections.Generic;
using System.IO;
using Rally.Core;
using Rally.Geo;
using Unity.Collections;
using UnityEngine;

namespace Rally.World
{
    /// <summary>
    /// Baked tracks, terrain part (plan_20261130_baked_tracks): <see cref="CaptureTile"/> turns a finished tile's terrain into
    /// record chunks, <see cref="OnTileBaked"/> restores a tile from them instead of fetching, stitching, carving and building
    /// its splat. Only the producers are skipped: the uploads, the tree budget, the clipmap tables and the ground queries are
    /// the live path's own. A restored tile is <see cref="TerrainTile.Frozen"/>: road and pad arrivals never carve it again.
    /// Chunks: HGT0 base DTM and HGT1 carved − base (<see cref="HeightCodec"/>), MASK carve mask (raw bytes), and for coarse
    /// tiles SPLT (splat, splat2, cover: Color32 128² each) and COVR (the <see cref="CoverRaster"/> the actors read).
    /// </summary>
    public sealed partial class TileWorld
    {
        public static readonly uint ChunkBase = BakeChunk.Id("HGT0"), ChunkCarved = BakeChunk.Id("HGT1"), ChunkMask = BakeChunk.Id("MASK"),
            ChunkSplat = BakeChunk.Id("SPLT"), ChunkCover = BakeChunk.Id("COVR");

        /// <summary>
        /// Keep CPU copies of each coarse tile's splat layers when they are built (bake mode): the live path uploads them and
        /// drops them, and the GPU copy cannot be read back synchronously. Off by default (2 × 64 KB per coarse tile).
        /// </summary>
        public bool KeepBakeData;

        /// <summary>
        /// The terrain chunks of a ready tile, or null with <paramref name="why"/> when it cannot be captured as it stands: not
        /// loaded, its CPU heights waiting for a readback, a carve queued or under way, or (coarse) a splat built while
        /// <see cref="KeepBakeData"/> was off. On the compute path the carve mask lives only on the GPU, so it is refused there too
        /// (the bake step reads the mask back first: phase 4). Whether the tile's inputs are complete is the caller's predicate.
        /// </summary>
        public List<BakeChunk> CaptureTile(TileKey key, out string why)
        {
            why = null;
            if (!Tiles.TryGetValue(key, out var tile) || !tile.HasHeights) { why = "not loaded"; return null; }
            if (tile.Atlas.Compute && !tile.Frozen) { why = "compute path: the carve mask is on the GPU only"; return null; }
            if (!tile.CpuInSync) { why = "CPU heights wait for the GPU readback"; return null; }
            if (banded == tile || recarveQueue.Contains(tile)) { why = "carve pending"; return null; }
            var view = (TileView)tile.UserData;
            if (key.Kind == TileKind.Coarse && view.FeaturesIn && view.Splat == null) { why = "splat built without KeepBakeData"; return null; }
            int n = tile.Grid.N;
            var chunks = new List<BakeChunk>(5)
            {
                new BakeChunk(ChunkBase, HeightCodec.Encode(tile.Base, n)),
                new BakeChunk(ChunkCarved, HeightCodec.Encode(tile.Grid.Heights, n, tile.Base)),
                new BakeChunk(ChunkMask, tile.Mask.ToArray()),
            };
            if (key.Kind == TileKind.Coarse && view.FeaturesIn)
            {
                int px = SplatRes * SplatRes;
                var splat = new byte[px * 4 * 3];
                CopyColors(view.Splat, splat, 0);
                CopyColors(view.Splat2, splat, px * 4);
                CopyColors(tile.Cover.ToArray(), splat, px * 8);
                chunks.Add(new BakeChunk(ChunkSplat, splat));
                if (view.Cover != null) chunks.Add(new BakeChunk(ChunkCover, EncodeCover(view.Cover)));
            }
            return chunks;
        }

        /// <summary>
        /// Restore a tile the scheduler wants from its record (CRC already checked by <see cref="BakeRecord.Parse"/>): heights, mask
        /// and the slices without stitching or carving, then for a coarse tile with SPLT the splat, the tree budget and the cover.
        /// False (nothing changed) when the tile is not wanted, already has ground, or the record is another tile's or lacks the height chunks.
        /// </summary>
        public bool OnTileBaked(TileKey key, BakeRecord record, double latitude)
        {
            if (!Tiles.TryGetValue(key, out var tile) || tile.HasHeights) return false;
            var h = record.Header;
            if (h.Kind != (byte)key.Kind || h.I != key.I || h.J != key.J) return false;   // another tile's record
            byte[] hgt0 = record.Chunk(ChunkBase), hgt1 = record.Chunk(ChunkCarved), mask = record.Chunk(ChunkMask);
            int n = tile.Grid.N;
            if (hgt0 == null || hgt1 == null || mask == null || hgt0.Length != n * n * 4 || hgt1.Length != n * n * 4 || mask.Length != n * n) return false;
            var view = (TileView)tile.UserData;
            SetClimate(tile, latitude);
            long t0 = FrameProbe.Start();
            HeightCodec.Decode(hgt0, n, tile.Base);
            HeightCodec.Decode(hgt1, n, tile.Grid.Heights, tile.Base);
            tile.Mask.CopyFrom(mask);
            tile.Frozen = true;
            tile.SetBaked();
            if (key.Kind == TileKind.Fine) { tile.Fade = Clipmap != null ? 0f : 1f; fineFade[tile.Slice] = tile.Fade; fadesDirty = true; }
            GroundSet(tile);
            FrameProbe.Stop(".tile.upload", t0);
            view.Root = new GameObject(key.ToString());
            view.Root.transform.SetParent(Root, false);
            view.Root.transform.position = FloatingOrigin.ToWorld(key.Origin, 0);
            var splat = key.Kind == TileKind.Coarse ? record.Chunk(ChunkSplat) : null;
            if (splat != null && splat.Length == SplatRes * SplatRes * 4 * 3)
            {
                int px = SplatRes * SplatRes;
                ReadColors(splat, 0, splatScratch);
                ReadColors(splat, px * 4, splat2Scratch);
                ReadColors(splat, px * 8, coverScratch);
                if (KeepBakeData) { view.Splat = splatScratch.ToArray(); view.Splat2 = splat2Scratch.ToArray(); }
                UploadSplat(tile);
                var covr = record.Chunk(ChunkCover);
                view.Cover = covr != null ? DecodeCover(covr) : null;
                view.FeaturesIn = true;
                AfterCarve(tile);   // the forest scatters from the restored cover, heights and mask
            }
            Shown(tile);
            return true;
        }

        static void CopyColors(Color32[] from, byte[] to, int offset)
        {
            for (int i = 0; i < from.Length; i++)
            {
                var c = from[i]; int k = offset + i * 4;
                to[k] = c.r; to[k + 1] = c.g; to[k + 2] = c.b; to[k + 3] = c.a;
            }
        }

        static void ReadColors(byte[] from, int offset, NativeArray<Color32> to)
        {
            for (int i = 0; i < to.Length; i++) { int k = offset + i * 4; to[i] = new Color32(from[k], from[k + 1], from[k + 2], from[k + 3]); }
        }

        /// <summary>COVR: width i32, height i32, bounds (minE, minN, maxE, maxN) f64, species bytes, crown bytes.</summary>
        public static byte[] EncodeCover(CoverRaster c)
        {
            using var ms = new MemoryStream(40 + c.Trees.Length * 2);
            using (var w = new BinaryWriter(ms))
            {
                w.Write(c.Width); w.Write(c.Height);
                w.Write(c.Bounds.MinE); w.Write(c.Bounds.MinN); w.Write(c.Bounds.MaxE); w.Write(c.Bounds.MaxN);
                w.Write(c.Trees); w.Write(c.Crown);
            }
            return ms.ToArray();
        }

        public static CoverRaster DecodeCover(byte[] bytes)
        {
            using var r = new BinaryReader(new MemoryStream(bytes));
            int w = r.ReadInt32(), h = r.ReadInt32();
            if (w < 0 || h < 0 || bytes.Length != 40 + 2L * w * h) throw new InvalidDataException("COVR size does not match its raster");
            var c = new CoverRaster(w, h, new Bounds25833(r.ReadDouble(), r.ReadDouble(), r.ReadDouble(), r.ReadDouble()));
            r.Read(c.Trees, 0, w * h); r.Read(c.Crown, 0, w * h);
            return c;
        }
    }
}
