using Unity.Mathematics;

namespace Rally.World
{
    /// <summary>
    /// How many trees a 16 m land-cover cell gets so that its crowns cover the ground the forest map says (owner 2026-12-23: "too few
    /// trees"; tasks/plan_20261223_scenery_refresh.md). It was 4.5 × crown whatever the trees' size, then thinned to fit a tile: a
    /// mountain wood the map has at 50 % crown was drawn at 5–10 % away from the road. Now: the crown map read as ground under crowns
    /// (<see cref="Cover"/>, against Kartverket's 1 m surface model), divided by the crown one tree of the cell's species and height
    /// covers (<see cref="PerCell"/>, crowns overlapping at random), times how much of that the tile can afford at the cell's distance
    /// from the road (<see cref="Falloff"/>, LandcoverSplat.Budget). The count goes into the cover texture's alpha (<see cref="Code"/>),
    /// so Scatter.compute and ScatterJob only read it. Pure.
    /// </summary>
    public static class ForestCover
    {
        /// <summary>Trees per cell at most (the alpha's full scale).</summary>
        public const int MaxPerCell = 24;

        /// <summary>The ground a prototype's crown covers seen from above at scale 1 (m²), by VegetationSetSO index: PreviewShots -previewForest measures the meshes.</summary>
        public static readonly float[] CrownArea = { 36.3f, 55.5f, 43.3f, 27.7f, 2.1f, 70.5f, 29.9f, 29.7f, 19.1f, 28.4f, 24.1f, 150.8f, 63.2f, 93.6f, 8.3f, 13.4f };

        /// <summary>
        /// The share of the ground under crowns over 2.5 m in Kartverket's 1 m surface model for a crown value of the forest map, over 710
        /// squares of 256 m (map 0.95 → 0.80, 0.75 → 0.55, 0.45 → 0.31, 0.25 → 0.15), 2026-12-23.
        /// </summary>
        public static float Cover(float crown) => crown * (0.6f + 0.25f * crown);

        /// <summary>
        /// Small trees are wider for their height than big ones (a bushy mountain birch, a young spruce): crown width × this at a scale
        /// under 1. Rally/Tree TreeShape has the same line (_TreeShape3.z = <see cref="TreeVariety.Shape.Spread"/>).
        /// </summary>
        public static float Width(float scale, float spread) => math.clamp(math.pow(math.max(scale, 0.05f), -spread), 1f, 2f);

        /// <summary>
        /// 0–1: how much a birch wood is scrub, by the metres under the tree line: 1 within 300 m, 0 from 600 m. There the map's stand height
        /// is too high and the wood closer to the ground: round Karasjok the surface model's tops are 0.7 × the map's (map 7.8 / 10.3 m, measured
        /// 5.5 / 7.3) and 0.60 of the ground is under birch over 0.8 m where the map's crown is 0.41–0.55; in Hallingdal, 600 m under the line, both fit.
        /// </summary>
        public static float Scrub(int species, float belowTreeLine) => species == LandcoverSplat.SpeciesDeciduous ? math.saturate((600f - belowTreeLine) / 300f) : 0f;
        /// <summary>The stand's top height in metres after <see cref="Scrub"/>, and the top under which its birches are the many-stemmed mountain birch.</summary>
        public static float Top(int hcode, float scrub) => hcode * LandcoverSplat.CanopyStepM * (1f - 0.3f * scrub);
        public const float BushyTop = 6.5f;

        /// <summary>Mean of <see cref="ScatterJob.InStand"/>².</summary>
        const float InStand2 = 0.879f;

        /// <summary>The share of a cell's trees that are mountain birch at <paramref name="belowTreeLine"/> metres under the tree line (<see cref="ScatterJob.Prototype"/>).</summary>
        public static float MountainShare(int species, float belowTreeLine)
        {
            float bias = math.saturate(1f - belowTreeLine / 300f);
            return species == LandcoverSplat.SpeciesDeciduous ? (bias > 0.5f ? 1f : 0f) : 0.7f * bias;
        }

        /// <summary>The top height of mountain birch where the map gives none (m): 7 m well under the tree line, 2.5 m at it.</summary>
        public static float MountainTop(float belowTreeLine) => math.lerp(2.5f, 7f, math.saturate(belowTreeLine / 250f));

        /// <summary>Trees in a full 16 m cell for its forest: 0 without crown.</summary>
        /// <param name="kinds">The tile's kinds (<see cref="TreeKinds.Table"/>): an oak wood has fewer trees under the same crowns, a wood of narrow mountain spruces more; null = the first six trees.</param>
        public static float PerCell(int species, float crown, int cls, int hcode, float belowTreeLine, float[] kinds = null, int ground = 0)
        {
            if (crown <= 0f) return 0f;
            float area, narrow = 1f, scrub = Scrub(species, belowTreeLine), cover = math.lerp(Cover(math.min(crown, 1f)), math.min(crown, 0.9f), scrub);
            if (cls == LandcoverSplat.Scrub && hcode == 0) area = 0.75f * CrownArea[VegetationSetSO.Shrub] + 0.25f * Area(VegetationSetSO.MountainBirch, MountainTop(belowTreeLine));
            else
            {
                int own = species == LandcoverSplat.SpeciesPine ? VegetationSetSO.Pine : species == LandcoverSplat.SpeciesDeciduous ? VegetationSetSO.Birch : VegetationSetSO.Spruce;
                float top = Top(hcode, scrub), share = cls == LandcoverSplat.Wetland ? 0f : scrub > 0f && hcode > 0 && top < BushyTop ? 1f : MountainShare(species, belowTreeLine);
                bool twisted = kinds != null && cls == LandcoverSplat.Wetland;
                if (twisted) own = VegetationSetSO.GnarledPine;
                float mean = kinds != null && !twisted ? TreeKinds.MeanCrown(kinds, own, ground, belowTreeLine) : 1f;
                narrow = math.min(1f, mean);
                area = (1f - share) * mean * (hcode > 0 ? Area(own, top) : CrownArea[own] * (cls == LandcoverSplat.Wetland && !twisted ? 0.6f : 1f)) + share * Area(VegetationSetSO.MountainBirch, hcode > 0 ? top : MountainTop(belowTreeLine));
            }
            // Birches stand in groups (TreeVariety.BirchClump), so in a dense wood their crowns overlap more than at random.
            if (species == LandcoverSplat.SpeciesDeciduous && scrub < 0.5f) area *= 1f - 0.35f * crown;
            float ask = math.min(MaxPerCell, -math.log(1f - cover) * 256f / area);
            bool low = cls == LandcoverSplat.Scrub && hcode == 0 || cls == LandcoverSplat.Wetland || scrub > 0f || MountainShare(species, belowTreeLine) > 0.5f;   // (mountain birch and scrub: many stems, counted for themselves)
            // Broadleaf crowns are round and run into each other: the surface model shows fewer tops than there are, and at its count the birches left the ground bare. Narrow spruces stand closer.
            float seen = Seen(cover, hcode > 0 ? Top(hcode, 0f) : 15f) * 0.0256f * (species == LandcoverSplat.SpeciesDeciduous ? 1.4f : 1f) / narrow;
            return low ? ask : math.min(ask, seen);
        }

        /// <summary>
        /// The crowns one sees from above, per hectare, for a cover (0-1) and a stand's top height (m): treetops counted in Kartverket's 1 m surface model, 16 948 plots of 64 m along
        /// roads from Agder to Finnmark (closed wood 16-20 m tall: 283, 8-12 m: 449; 31 Dec 2026). The stems under other crowns are more, but nobody sees them from a car.
        /// </summary>
        public static float Seen(float cover, float top) => 2043f * math.pow(math.max(cover, 0.01f), 0.98f) * math.pow(math.max(top, 3f), -0.6f);

        /// <summary>The mean crown area of a stand of a prototype whose top height is <paramref name="top"/> metres (ScatterJob's scale and <see cref="Width"/>).</summary>
        public static float Area(int proto, float top)
        {
            float s = ScatterJob.StandScale(proto, top), w = Width(s * 0.9f, TreeVariety.Shapes[proto].Spread);
            return CrownArea[proto] * s * s * InStand2 * w * w;
        }

        /// <summary>
        /// How the trees a tile can afford spread out from the road: the share of the full count at a distance is min(1, k × this), with the
        /// tile's k from LandcoverSplat.Budget. No step anywhere: a wood thins out slowly behind the first rows.
        /// </summary>
        public static float Falloff(float roadDistance) => 1f / (1f + roadDistance / 120f);

        /// <summary>The cover texture's alpha for a cell's expected trees (a square root: a sparse cell keeps its fraction) and back.</summary>
        public static byte Code(float trees) => (byte)math.round(math.sqrt(math.saturate(trees / MaxPerCell)) * 255f);
        public static float Trees(float alpha) => alpha * alpha * MaxPerCell;
    }
}
