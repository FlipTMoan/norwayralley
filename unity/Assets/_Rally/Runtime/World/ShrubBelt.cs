using Unity.Mathematics;

namespace Rally.World
{
    /// <summary>
    /// The mountain shrub belt (owner 2026-12-21): from 100 m under the local tree line to 100 m over it (1000–1200 m in the
    /// south, lower in the north, <see cref="LandcoverSplat.TreeLine"/>) open ground carries scattered clumps of 0.5–1 m shrubs,
    /// about one per 50 m², and about one in 30 is a small mountain birch 2–4 m tall — whether or not the land cover has any
    /// crown there. Only on open land, forest and heath (not bare rock, bog, water, fields, meadows, built-up land, glaciers),
    /// not under the snow, never on a road band or a steep face. Scatter.compute and ScatterJob place it with the same hash;
    /// <see cref="LandcoverSplat.Budget"/> gives it the room the forest and the wall leave in the tile's instance store, so it
    /// never thins the forest (only in the 260 m road corridor: a 1 m shrub is not drawn past 350 m). Throttled with the
    /// vegetation: × <see cref="Share"/> of the VEGETATION level (QUALITY's "dense vegetation", which AUTO turns off on a slow
    /// machine) and × the world's tree density.
    /// </summary>
    public static class ShrubBelt
    {
        /// <summary>The belt from tree line − <see cref="Below"/> to tree line + <see cref="Above"/> (m), fading in over <see cref="Taper"/> m at both edges.</summary>
        public const float Below = 100f, Above = 100f, Taper = 25f;
        /// <summary>Plants per square metre over the belt's open ground (one per 50 m²).</summary>
        public const float PerSquareMetre = 1f / 50f;
        /// <summary>Share of 16 m cells holding a clump (the rest is open heath), and the clump's radius in metres.</summary>
        public const float ClumpShare = 0.4f, ClumpRadius = 5f;
        /// <summary>About one plant in 30 is a small mountain birch.</summary>
        public const float BirchShare = 1f / 30f;
        /// <summary>At most this many plants in one clump.</summary>
        public const int MaxPerCell = 32;
        /// <summary>
        /// Heights before Tree.shader's own ±25 % (shrub) / ±22 % (mountain birch) per-tree variety (TreeVariety.Shapes), so the
        /// drawn shrubs come out 0.45–1.0 m and the birches 1.9–4.0 m.
        /// </summary>
        public const float ShrubMinM = 0.6f, ShrubRangeM = 0.2f, BirchMinM = 2.4f, BirchRangeM = 0.9f;
        /// <summary>None where the snow on the plants would start (ScatterJob's Snow: 150 m under the snow line).</summary>
        public const float SnowClear = 150f;
        /// <summary>A cell is in the road corridor when its budget weight (cover alpha) is over this × the tile's budget scale (1 near, 0.4 far).</summary>
        public const float NearShare = 0.7f;

        /// <summary>The belt's share at a VEGETATION level: HIGH all, LOW (QUALITY LOW, or AUTO on a slow machine) 40 %.</summary>
        public static float Share(VegetationLevel l) => l == VegetationLevel.Low ? 0.4f : 1f;

        /// <summary>Cover classes the belt grows on: open land, forest, heath / scrub.</summary>
        public static bool Eligible(int cls) => cls == LandcoverSplat.Open || cls == LandcoverSplat.Forest || cls == LandcoverSplat.Scrub;

        /// <summary>0..1: how much of the belt's density a point at height <paramref name="h"/> gets (0 outside the belt and under the snow).</summary>
        public static float Weight(float h, float treeLine, float snowLine)
        {
            if (h > snowLine - SnowClear) return 0f;
            return math.min(math.saturate((h - (treeLine - Below)) / Taper), math.saturate((treeLine + Above - h) / Taper));
        }

        /// <summary>Expected plants in a full-weight cover cell of <paramref name="coverCell"/> metres.</summary>
        public static float PerCell(float coverCell) => PerSquareMetre * coverCell * coverCell;
    }
}
