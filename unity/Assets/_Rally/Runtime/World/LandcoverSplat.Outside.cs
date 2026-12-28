using Rally.Core;
using Rally.Geo;
using Unity.Collections;
using Unity.Mathematics;

namespace Rally.World
{
    /// <summary>
    /// Trees outside the mapped forest (owner 2026-12-23: a general scenery refresh; tasks/plan_20261223_scenery_refresh.md step 2). The
    /// forest map leaves gardens, cabin plots, stream banks and the strips between woods and roads empty, but Kartverket's surface
    /// model has trees over 5 % of that ground on its own and 11–18 % of it next to a wood, a house or water. Which cells carry
    /// them is drawn from a noise fixed in UTM (groups of 30–60 m, not a sprinkling), so it is the same for everybody. Fields, meadows,
    /// bogs, water and rock keep what they have. Pure.
    /// </summary>
    public static partial class LandcoverSplat
    {
        /// <summary>What lies within a cell (16 m) of a cell: the flags of <see cref="Surroundings"/>.</summary>
        public const byte ByForest = 1, ByHouse = 2, ByWater = 4;

        /// <summary>The crown of a cell that has trees outside the forest (groves and single garden trees), and the ground its trees cover.</summary>
        public const float OutsideCrown = 0.5f;

        /// <summary>
        /// The share of the ground under trees outside the mapped forest, by the cell's class and what is beside it, measured on 1 m surface
        /// model minus ground (bake/forest_survey.py): open ground beside a wood or a house 0.145, beside
        /// water 0.125 (together they add up); residential land 0.155; built-up land 0.09. Open ground with nothing near measured 0.045 along roads, but
        /// many fields have no polygon in OSM (Jæren), so it gets 0.02. Nothing within 100 m under the tree line (Venabu: the
        /// map has no wood on the open ground there and the surface model not one tree, houses or not), all of it from 250 m (Karasjok, 300 m under, has it).
        /// On the heath by the sea in the north (<paramref name="heath"/>, HeathLine) that leaves none: only a few low birches by the houses (<see cref="ArcticGarden"/>). It was a row of 10 m spruces
        /// on the shore at Gamvik, where the forest map has no wood within 3 km (owner's picture, 2026-12-26).
        /// </summary>
        public static float OutsideCover(byte cls, byte by, float belowTreeLine, float heath = 0f)
        {
            float t = cls == Open ? 0.02f + ((by & ByForest) != 0 ? 0.125f : 0f) + ((by & ByHouse) != 0 ? 0.125f : 0f) + ((by & ByWater) != 0 ? 0.105f : 0f)
                    : cls == Residential ? 0.155f : cls == Built ? 0.09f : 0f;
            t *= math.saturate((belowTreeLine - 100f) / 150f);
            return cls == Residential || cls == Open && (by & ByHouse) != 0 ? math.max(t, ArcticGarden * heath) : t;
        }

        /// <summary>The share of a garden under trees where the heath comes down to the shore (an estimate: one low birch in a few gardens).</summary>
        public const float ArcticGarden = 0.015f;
        /// <summary>North of this (Saltfjellet) no spruce grows by itself, so none is made up outside the mapped wood; where the map has planted ones they stand.</summary>
        public const double SpruceNorth = 66.7;
        /// <summary>The kind of an unmapped cell's trees for a draw 0..1: three in four broadleaved, 15 % spruce, 10 % pine; in the north no spruce, and pine only beside a wood.</summary>
        public static int OutsideSpecies(float g, double latitude, byte by)
            => g < 0.75f ? SpeciesDeciduous : latitude < SpruceNorth ? g < 0.9f ? SpeciesSpruce : SpeciesPine : g >= 0.9f && (by & ByForest) != 0 ? SpeciesPine : SpeciesDeciduous;

        /// <summary>The crown of an unmapped cell: <see cref="OutsideCrown"/> in the share of the cells that gives <see cref="OutsideCover"/>, by a noise over the map's cells (<paramref name="ci"/>, <paramref name="cj"/>: UTM / 16 m).</summary>
        public static float OutsideTrees(byte cls, byte by, float belowTreeLine, int ci, int cj, float heath = 0f)
        {
            float share = OutsideCover(cls, by, belowTreeLine, heath) / ForestCover.Cover(OutsideCrown);
            if (share <= 0f) return 0f;
            // Groups: 48 m patches, each cell with a will of its own; the mean of two uniform draws, so its share under u is known.
            float a = 0.5f * (Hash((int)math.floor((ci + 0.5f * (cj & 1)) / 3f), (int)math.floor(cj / 3f), 71) + Hash(ci, cj, 72));
            float below = a < 0.5f ? 2f * a * a : 1f - 2f * (1f - a) * (1f - a);
            return below < share ? OutsideCrown : 0f;
        }

        /// <summary>Top height (m) of trees outside the forest: 8–19 m in the lowland, lower toward the tree line (measured tops of such groves,
        /// 10 / 50 / 90 %: Gol 8 / 14 / 19, Elverum 7 / 13 / 19, Jæren 7 / 10 / 16, Karasjok, 300 m under the line, 7 / 10 / 12).</summary>
        public static float OutsideTop(float belowTreeLine, int ci, int cj)
            => math.max(2.5f, math.lerp(3f, 13f, math.saturate(belowTreeLine / 400f)) * (0.6f + 0.85f * Hash(ci, cj, 73)));

        /// <summary>Marks every cell within one of a mapped wood, a house or water (<see cref="ByForest"/> …).</summary>
        static void Surroundings(CoverRaster cover, Features features, HeightGrid grid, float cell, int res, NativeArray<byte> cls, NativeArray<byte> by)
        {
            void Mark(int i, int j, byte flag)
            {
                for (int y = math.max(0, j - 1); y <= math.min(res - 1, j + 1); y++)
                    for (int x = math.max(0, i - 1); x <= math.min(res - 1, i + 1); x++) by[y * res + x] |= flag;
            }
            void At(double x, double y, byte flag) { int i = (int)math.floor(x / cell), j = (int)math.floor(y / cell); if (i >= 0 && j >= 0 && i < res && j < res) Mark(i, j, flag); }
            for (int j = 0; j < res; j++)
                for (int i = 0; i < res; i++)
                {
                    byte c = cls[j * res + i];
                    if (c == Water) Mark(i, j, ByWater);
                    if (c == Forest) { Mark(i, j, ByForest); continue; }
                    if (cover == null || cover.Width == 0 || c != Open && c != Scrub) continue;
                    int k = cover.IndexOf(grid.Origin + new double2((i + 0.5) * cell, (j + 0.5) * cell));
                    if (k >= 0 && cover.Trees[k] != SpeciesNone) Mark(i, j, ByForest);
                }
            if (features == null) return;
            foreach (var b in features.Buildings) if (b.Polygon.Count > 0) At(b.Polygon[0].E - grid.Origin.E, b.Polygon[0].N - grid.Origin.N, ByHouse);
            foreach (var w in features.Waterways)
            {
                if (w.Culvert) continue;
                for (int q = 0; q + 1 < w.Points.Count; q++)
                {
                    double2 a = w.Points[q].Minus(grid.Origin), d = w.Points[q + 1].Minus(w.Points[q]);
                    int steps = 1 + (int)(math.length(d) / (0.5 * cell));
                    for (int e = 0; e <= steps; e++) { var p = a + d * e / steps; At(p.x, p.y, ByWater); }
                }
            }
        }
    }
}
