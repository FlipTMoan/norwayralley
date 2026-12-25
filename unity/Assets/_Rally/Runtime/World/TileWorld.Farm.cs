using System;
using Rally.Core;
using Rally.Geo;
using Unity.Mathematics;

namespace Rally.World
{
    /// <summary>What the farms (World/Farm, tasks/plan_20261225_farm_life.md) read of the world, and what the world asks of them.</summary>
    public sealed partial class TileWorld
    {
        /// <summary>The mapped ways of the coarse tile under a point, or null while they are not in; set by the game (its overlays hold them).</summary>
        public Func<Utm33, RoadGraphData> RoadDataAt;
        /// <summary>Whether a point lies in a worked field or a pasture (no boulders there); set by the farm layer.</summary>
        public Func<Utm33, bool> FarmedAt;

        /// <summary>The map of a coarse tile for the farm planner; null until its map, ways and forest are in.</summary>
        public IFarmMap FarmMapOf(TileKey key)
        {
            if (!Tiles.TryGetValue(key, out var t) || !(t.UserData is TileView v) || !v.FeaturesIn || v.Features == null || !t.HasHeights || !t.Cover.IsCreated) return null;
            var roads = RoadDataAt?.Invoke(key.Origin + new double2(key.SizeM / 2, key.SizeM / 2));
            return roads == null || v.Cover == null ? null : new TileFarmMap(t, v.Features, roads);
        }

        sealed class TileFarmMap : IFarmMap
        {
            readonly TerrainTile tile;
            public TileFarmMap(TerrainTile tile, Features features, RoadGraphData roads) { this.tile = tile; Features = features; Roads = roads; }
            public Features Features { get; }
            public RoadGraphData Roads { get; }
            public double TreeLine => tile.TreeLine;
            // The coarse tile's own heights, not the fine ones blended in: those depend on where the camera is.
            public float Height(double2 p) => !tile.Base.IsCreated ? float.NaN : tile.SampleBase(new Utm33(p.x, p.y));
            public int Cover(double2 p, out bool trees)
            {
                trees = true;
                if (!tile.Cover.IsCreated) return LandcoverSplat.Forest;
                float cell = tile.Key.SizeM / SplatRes;
                int i = math.clamp((int)((p.x - tile.Key.Origin.E) / cell), 0, SplatRes - 1), j = math.clamp((int)((p.y - tile.Key.Origin.N) / cell), 0, SplatRes - 1);
                var (_, crown, cls) = LandcoverSplat.Decode(tile.Cover[j * SplatRes + i]);
                trees = crown > 0f;
                return cls;
            }
        }
    }
}
