using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Rally.Core;
using Rally.Geo;
using Rally.World;

namespace Rally.Gameplay
{
    /// <summary>
    /// The natural ground the region road networks are fitted on (Roads.RoadNetwork, plan_20261127_road_network_heights): the raw
    /// coarse DTM tiles (8 m), asked for exactly as the world asks for its coarse tiles (same requests, so the cache answers for
    /// the tiles the world has loaded and the other way round), one copy per tile, never stitched or carved, and a point is read
    /// from the tile that holds it. So a region's network does not depend on which world tiles happen to be loaded. Tiles are
    /// asked for when a network needs them (<see cref="Ready"/>); the least recently used beyond <see cref="KeepTiles"/> are freed.
    /// </summary>
    public sealed class RoadGround : IDisposable
    {
        /// <summary>Tiles kept (a region's network reads 5 × 5; two neighbouring regions share 10): ~264 KB each.</summary>
        public const int Keep = 40;
        /// <summary>Tiles kept: <see cref="Keep"/>; on phones <see cref="NearKeep"/>: the 5 × 5 that the networks round one tile read (2026-12-27). Fewer than that
        /// and one tile's own networks fetch the same ground twice, on a straight road too.</summary>
        public int KeepTiles = Keep;
        public const int NearKeep = 25;

        readonly Func<Bounds25833, float, CancellationToken, Task<HeightGrid>> fetch;
        readonly Dictionary<TileKey, Task<HeightGrid>> tiles = new Dictionary<TileKey, Task<HeightGrid>>();
        readonly Dictionary<TileKey, long> lastUse = new Dictionary<TileKey, long>();
        long uses;
        /// <summary>Tiles a build still reads (<see cref="Hold"/>): never freed by <see cref="Trim"/> meanwhile.</summary>
        readonly Dictionary<TileKey, int> held = new Dictionary<TileKey, int>();
        /// <summary>Reads of <see cref="HeightAt"/> where no tile was in (answered 0): each one can pull a road towards sea level.</summary>
        public int MissingReads;
        /// <summary>The DTM service is paused: failed tiles are not asked for again meanwhile.</summary>
        public Func<bool> Paused;

        /// <summary>Tiles in memory, and tiles a build holds (&amp;memlog).</summary>
        public int Count => tiles.Count;
        public int HeldCount => held.Count;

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

        /// <summary>
        /// Keeps tiles in while a build reads them over several frames (a region's network fit, a tile's grading). Before, another
        /// region's <see cref="Ready"/> could free them halfway: the rest of the build read 0 there, and the carve under Dovrebanen and
        /// the roads near Tretten dug pits ~190 m deep (2026-12-15). Every Hold needs its <see cref="Release"/>.
        /// </summary>
        public void Hold(List<TileKey> keys) { foreach (var k in keys) { held.TryGetValue(k, out int n); held[k] = n + 1; } }

        public void Release(List<TileKey> keys)
        {
            foreach (var k in keys)
                if (held.TryGetValue(k, out int n)) { if (n <= 1) held.Remove(k); else held[k] = n - 1; }
        }

        /// <summary>How far past its tile a tile's ways are read for its grading (<see cref="TilesFor"/>).</summary>
        const double Reach = 1000;

        /// <summary>The coarse tiles a tile's own ways read when graded: its 3 × 3 tiles and every tile under (40 m around) a node of its ways up to <see cref="Reach"/> past the tile.</summary>
        public static List<TileKey> TilesFor(TileKey key, RoadGraphData data)
        {
            var c = TileKey.At(TileKind.Coarse, key.Origin + new Unity.Mathematics.double2(key.SizeM / 2, key.SizeM / 2));
            var set = new HashSet<TileKey>();
            var b = key.Bounds;
            for (int dj = -1; dj <= 1; dj++) for (int di = -1; di <= 1; di++) set.Add(new TileKey(TileKind.Coarse, c.I + di, c.J + dj));
            if (data?.Ways != null)
                foreach (var w in data.Ways)
                    if (w.Nodes != null)
                        foreach (var n in w.Nodes)
                            if (n.E > b.MinE - Reach && n.E < b.MaxE + Reach && n.N > b.MinN - Reach && n.N < b.MaxN + Reach)
                                for (int dj = -1; dj <= 1; dj++) for (int di = -1; di <= 1; di++) set.Add(TileKey.At(TileKind.Coarse, new Utm33(n.E + di * 40, n.N + dj * 40)));
            return new List<TileKey>(set);
        }

        /// <summary>The natural ground at a point, from the coarse tile that holds it (0, the sea, where no tile is in).</summary>
        public float HeightAt(Utm33 p)
        {
            if (!tiles.TryGetValue(TileKey.At(TileKind.Coarse, p), out var t) || t.Status != TaskStatus.RanToCompletion || t.Result == null) { MissingReads++; return 0f; }
            return t.Result.Sample(p);
        }

        /// <summary>
        /// As <see cref="HeightAt"/>, but NaN where no tile is in: for readers that blend over whatever ground is known (the paved areas,
        /// paths and railway beds, RibbonMesh.SmoothGround). With 0 there, a railway bed at Ål (2026-12-15) next to a coarse tile not
        /// read yet took lattice heights pulled towards sea level, and the carve under its kerbs dug a pit 90 m deep beside the road.
        /// </summary>
        public float HeightOrNaN(Utm33 p)
        {
            // A tile's readers ask point by point in one place: the tile of the last answer first.
            var key = TileKey.At(TileKind.Coarse, p);
            if (last == null || !key.Equals(lastKey))
            {
                if (!tiles.TryGetValue(key, out var t) || t.Status != TaskStatus.RanToCompletion || t.Result == null) return float.NaN;
                last = t.Result; lastKey = key;
            }
            return last.Sample(p);
        }

        HeightGrid last; TileKey lastKey;

        void Trim(List<TileKey> inUse)
        {
            last = null;
            while (tiles.Count > KeepTiles)
            {
                TileKey oldest = default; long at = long.MaxValue; bool found = false;
                foreach (var kv in tiles)
                    if (kv.Value.IsCompleted && !inUse.Contains(kv.Key) && !held.ContainsKey(kv.Key) && lastUse[kv.Key] < at) { at = lastUse[kv.Key]; oldest = kv.Key; found = true; }
                if (!found) return;
                if (tiles[oldest].Status == TaskStatus.RanToCompletion) tiles[oldest].Result?.Dispose();
                tiles.Remove(oldest); lastUse.Remove(oldest);
            }
        }

        public void Dispose()
        {
            last = null;
            foreach (var t in tiles.Values) if (t.Status == TaskStatus.RanToCompletion) t.Result?.Dispose();
            tiles.Clear(); lastUse.Clear();
        }
    }
}
