using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Rally.Core;
using Rally.World;

namespace Rally.Gameplay
{
    /// <summary>
    /// The natural ground the region road networks are fitted on (Roads.RoadNetwork, plan_20261127_road_network_heights): the raw
    /// coarse DTM tiles (8 m), asked for exactly as the world asks for its coarse tiles (same requests, so the cache answers for
    /// the tiles the world has loaded and the other way round), one copy per tile, never stitched or carved, and a point is read
    /// from the tile that holds it. So a region's network does not depend on which world tiles happen to be loaded. Tiles are
    /// asked for when a network needs them (<see cref="Ready"/>); the least recently used beyond <see cref="Keep"/> are freed.
    /// </summary>
    public sealed class RoadGround : IDisposable
    {
        /// <summary>Tiles kept (a region's network reads 5 × 5; two neighbouring regions share 10): ~264 KB each.</summary>
        public const int Keep = 40;

        readonly Func<Bounds25833, float, CancellationToken, Task<HeightGrid>> fetch;
        readonly Dictionary<TileKey, Task<HeightGrid>> tiles = new Dictionary<TileKey, Task<HeightGrid>>();
        readonly Dictionary<TileKey, long> lastUse = new Dictionary<TileKey, long>();
        long uses;
        /// <summary>The DTM service is paused: failed tiles are not asked for again meanwhile.</summary>
        public Func<bool> Paused;

        public RoadGround(Func<Bounds25833, float, CancellationToken, Task<HeightGrid>> fetch) { this.fetch = fetch; }

        /// <summary>Ask for the tiles not in yet (again for failed ones, unless paused); true once all are in.</summary>
        public bool Ready(List<TileKey> keys, CancellationToken ct)
        {
            bool all = true;
            foreach (var k in keys)
            {
                lastUse[k] = ++uses;
                if (tiles.TryGetValue(k, out var t))
                {
                    if (t.Status == TaskStatus.RanToCompletion && t.Result != null) continue;
                    if (!t.IsCompleted || Paused != null && Paused()) { all = false; continue; }
                    if (t.IsFaulted) RallyLog.Info($"roads: ground {k} for the road network failed ({t.Exception?.GetBaseException().Message}); asking again");
                }
                tiles[k] = fetch(k.Bounds, k.CellM, ct);
                all = false;
            }
            if (all) Trim(keys);
            return all;
        }

        /// <summary>The natural ground at a point, from the coarse tile that holds it (0, the sea, where no tile is in).</summary>
        public float HeightAt(Utm33 p)
        {
            if (!tiles.TryGetValue(TileKey.At(TileKind.Coarse, p), out var t) || t.Status != TaskStatus.RanToCompletion || t.Result == null) return 0f;
            return t.Result.Sample(p);
        }

        /// <summary>
        /// As <see cref="HeightAt"/>, but NaN where no tile is in: for readers that blend over whatever ground is known (the paved areas,
        /// paths and railway beds, RibbonMesh.SmoothGround). With 0 there, a railway bed at Ål (2026-12-15) next to a coarse tile not
        /// read yet took lattice heights pulled towards sea level, and the carve under its kerbs dug a pit 90 m deep beside the road.
        /// </summary>
        public float HeightOrNaN(Utm33 p)
        {
            if (!tiles.TryGetValue(TileKey.At(TileKind.Coarse, p), out var t) || t.Status != TaskStatus.RanToCompletion || t.Result == null) return float.NaN;
            return t.Result.Sample(p);
        }

        void Trim(List<TileKey> inUse)
        {
            while (tiles.Count > Keep)
            {
                TileKey oldest = default; long at = long.MaxValue; bool found = false;
                foreach (var kv in tiles)
                    if (kv.Value.IsCompleted && !inUse.Contains(kv.Key) && lastUse[kv.Key] < at) { at = lastUse[kv.Key]; oldest = kv.Key; found = true; }
                if (!found) return;
                if (tiles[oldest].Status == TaskStatus.RanToCompletion) tiles[oldest].Result?.Dispose();
                tiles.Remove(oldest); lastUse.Remove(oldest);
            }
        }

        public void Dispose()
        {
            foreach (var t in tiles.Values) if (t.Status == TaskStatus.RanToCompletion) t.Result?.Dispose();
            tiles.Clear(); lastUse.Clear();
        }
    }
}
