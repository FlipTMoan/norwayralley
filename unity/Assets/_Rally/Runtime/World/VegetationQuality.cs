using Unity.Mathematics;

namespace Rally.World
{
    /// <summary>The vegetation level: HIGH, or LOW once QUALITY turns "dense vegetation" off (Core/QualityLadder).</summary>
    public enum VegetationLevel : byte { Low, High }

    /// <summary>
    /// The expensive parts of the trees and verges, one step of QUALITY (tasks/trees_verge_realism_20261210.md, phase 2):
    /// HIGH draws the dense forest wall along the roads (<see cref="EdgeBoost"/>, a bigger tree budget per tile), the forest
    /// floor and scrub mantle 12–40 m into the forest (<see cref="FloorReach"/>), the grass sward and the plants bending away
    /// from the car; LOW keeps the phase-1 forest (the 12 000-tree budget, no edge wall) and the verges to 12 m. Pure;
    /// <see cref="Current"/> follows QUALITY (GameController.Quality, Core/QualityLadder <c>Vegetation</c>), read by TileWorld,
    /// VegetationRenderer and VergeLayer.
    /// </summary>
    public static class VegetationQuality
    {
        public static VegetationLevel Current = VegetationLevel.High;

        /// <summary>Trees per tile the forest itself is budgeted to (the phase-1 forest, the same on both levels): the wall never thins it.</summary>
        public const int ForestBudget = 12000;

        /// <summary>Extra trees per tile for the forest wall (the instance store holds <see cref="ForestBudget"/> + this, <see cref="VegetationRenderer.CapacityFor"/>).</summary>
        public static int WallBudget(VegetationLevel l, bool gpu) => l == VegetationLevel.Low ? 0 : gpu ? 8000 : 4000;

        /// <summary>
        /// The forest wall: trees per 16 m cell within <see cref="EdgeFull"/> m of a road or pad band, × this over the forest's
        /// own density, fading to ×1 at <see cref="EdgeEnd"/> m (Scatter.compute / ScatterJob). 0 on LOW (no wall).
        /// </summary>
        public static float EdgeBoost(VegetationLevel l) => l == VegetationLevel.Low ? 0f : 3f;
        public const float EdgeFull = 32f, EdgeEnd = 64f;

        /// <summary>×-multiplier on a cell's expected trees at a distance from the nearest road / pad band (1 = the forest's own density).</summary>
        public static float EdgeMultiplier(float distance, float boost)
            => boost <= 1f ? 1f : math.lerp(boost, 1f, math.saturate((distance - EdgeFull) / (EdgeEnd - EdgeFull)));

        /// <summary>How far into the forest the verge builds the forest floor and scrub mantle (metres past the shoulder edge); 0 = none.</summary>
        public static float FloorReach(VegetationLevel l) => l == VegetationLevel.Low ? 0f : 40f;
    }
}
