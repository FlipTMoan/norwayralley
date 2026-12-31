using Unity.Mathematics;

namespace Rally.World
{
    /// <summary>The vegetation level: HIGH, or LOW once QUALITY turns "dense vegetation" off (Core/QualityLadder).</summary>
    public enum VegetationLevel : byte { Low, High }

    /// <summary>
    /// The expensive parts of the trees and verges, one step of QUALITY (tasks/trees_verge_realism_20261210.md, phase 2):
    /// HIGH draws the woods as dense as the map has them as far as a bigger tree budget per tile goes (<see cref="ForestBudget"/>), the forest
    /// floor and scrub mantle 12–40 m into the forest (<see cref="FloorReach"/>), the grass sward and the plants bending away
    /// from the car; LOW keeps the 12 000-tree budget and the verges to 12 m. Pure;
    /// <see cref="Current"/> follows QUALITY (GameController.Quality, Core/QualityLadder <c>Vegetation</c>), read by TileWorld,
    /// VegetationRenderer and VergeLayer.
    /// </summary>
    public static class VegetationQuality
    {
        public static VegetationLevel Current = VegetationLevel.High;

        /// <summary>
        /// Trees a 2 km tile may hold: LOW the 12 000 it always had; HIGH 16 000 on the phone budget (DETAIL RANGE NEAR; the 12 000 and the
        /// 4 000 of the wall before 2026-12-23), else 28 000, the same on WebGPU and WebGL 2 (40 000 cost 5 to 9 % of a frame in the mountain birch). Only
        /// the tiles within the trees' draw distance hold trees (VegetationRenderer.Tiles), so the store is smaller than it was.
        /// </summary>
        public static int ForestBudget(VegetationLevel l, bool phone) => l == VegetationLevel.Low ? 12000 : phone ? 16000 : 28000;

        /// <summary>The instance store per tile: the largest budget, a tenth for the shrub belt and 1 000 for placed trees and the scatter's chance.</summary>
        public static int Room(bool phone) => ForestBudget(VegetationLevel.High, phone) * 11 / 10;

        /// <summary>
        /// The wood as dense as the crowns one sees (ForestCover.Seen) round the car, metres: whole to x, thinning to what the tiles hold at y (VegetationRenderer.Near.cs). A tile's budget is
        /// a seventh to a third of a closed wood (Maridalen, 31 Dec 2026), and 350 m round the car take fewer trees than one tile. LOW, a slow device's step, draws the reach in, not the density by the road.
        /// Measured in the wood at Skar, phone size, a quiet machine: 90 / 180 m cost 0.9 ms of a frame of 34 more than the thin woods before, 130 / 260 m 1.3 (the simpler meshes, VegetationRenderer.LodOf, save 0.5 of it).
        /// </summary>
        public static float2 NearWood(VegetationLevel l, bool phone) => l == VegetationLevel.Low ? new float2(70f, 140f) : phone ? new float2(90f, 180f) : new float2(180f, 350f);

        /// <summary>How far from a road band the edge field reaches (m, ScatterJob.EdgeField), and the birch fringe of a wood along it.</summary>
        public const float EdgeEnd = 64f, Fringe = 16f;

        /// <summary>How far into the forest the verge builds the forest floor and scrub mantle (metres past the shoulder edge); 0 = none.</summary>
        public static float FloorReach(VegetationLevel l) => l == VegetationLevel.Low ? 0f : 40f;
    }
}
