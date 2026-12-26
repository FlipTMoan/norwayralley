using Rally.Geo;
using Unity.Collections;
using Unity.Mathematics;

namespace Rally.World
{
    /// <summary>
    /// <see cref="TreeHabitat"/> for the scatter: a tile's shares of the kinds worked out once for every combination a tree can stand in — the map's wood (spruce, pine,
    /// deciduous), the ground (dry, moist, a yard), the slope (north, level, south) and the height under the tree line in 80 m steps — as running sums, so ScatterJob and
    /// Scatter.compute pick a tree's kind with one draw from the same numbers. After the shares come each kind's prototype and the tallest it grows.
    /// </summary>
    public static class TreeKinds
    {
        public const int Woods = 3, Grounds = 3, Slopes = 3, Bands = 16, Kinds = TreeHabitat.Kinds;
        public const float BandM = 80f, BandTop = -100f;
        public const int Rows = Woods * Grounds * Slopes * Bands, Shares = Rows * Kinds, Length = Shares + 2 * Kinds, Full = Length + Rows;
        /// <summary>One conifer in this many hundred is a rowan in its shade.</summary>
        public const float RowanUnderConifers = 0.03f;

        /// <summary>The kinds' prototypes (VegetationSetSO), and on phones the nearest of the first six: the same trees stand at the same places, less of a kind.</summary>
        public static readonly int[] Proto =
        {
            VegetationSetSO.Spruce, VegetationSetSO.SpireSpruce, VegetationSetSO.Pine, VegetationSetSO.GnarledPine, VegetationSetSO.SilverBirch, VegetationSetSO.Birch, VegetationSetSO.MountainBirch,
            VegetationSetSO.Aspen, VegetationSetSO.Rowan, VegetationSetSO.GoatWillow, VegetationSetSO.GreyAlder, VegetationSetSO.Oak, VegetationSetSO.Ash, VegetationSetSO.Maple,
        };
        public static readonly int[] PhoneProto =
        {
            VegetationSetSO.Spruce, VegetationSetSO.Spruce, VegetationSetSO.Pine, VegetationSetSO.Pine, VegetationSetSO.Birch, VegetationSetSO.Birch, VegetationSetSO.MountainBirch,
            VegetationSetSO.Broadleaf, VegetationSetSO.Broadleaf, VegetationSetSO.Broadleaf, VegetationSetSO.Broadleaf, VegetationSetSO.Broadleaf, VegetationSetSO.Broadleaf, VegetationSetSO.Broadleaf,
        };
        /// <summary>The tallest a kind grows (m): a rowan in a 25 m wood stays a small tree under it.</summary>
        static readonly float[] Tallest = { 40f, 20f, 30f, 8f, 26f, 24f, 8f, 26f, 11f, 9f, 17f, 24f, 30f, 25f };

        static readonly float[] South = { -1f, 0f, 1f };

        /// <summary>
        /// The table of a tile by its climate, latitude and easting at the centre (<see cref="Full"/> long): the scatter reads the first <see cref="Length"/>, after them comes each
        /// row's mean crown for <see cref="MeanCrown"/>.
        /// </summary>
        public static float[] Table(BioZone zone, BioSection section, double latitude, double east, float treeLine, bool phone)
        {
            var table = new float[Full];
            float[] w = new float[Kinds], crown = new float[Kinds];
            for (int k = 0; k < Kinds; k++) crown[k] = ForestCover.Area(Proto[k], math.min(MeanTop, Tallest[k]));
            for (int wood = 0; wood < Woods; wood++)
                for (int ground = 0; ground < Grounds; ground++)
                    for (int slope = 0; slope < Slopes; slope++)
                        for (int band = 0; band < Bands; band++)
                        {
                            float below = BandTop + (band + 0.5f) * BandM;
                            TreeHabitat.Weights(new TreeSite
                            {
                                Wood = wood + 1, Zone = zone, Section = section, Lat = latitude, East = east, Height = math.max(0f, treeLine - below), Below = below,
                                South = South[slope], Moist = ground == 1 ? 1f : 0.1f, Yard = ground == 2,
                            }, w);
                            int o = Offset(wood, ground, slope, band);
                            float sum = 0;
                            float area = 0;
                            for (int k = 0; k < Kinds; k++)
                            {
                                table[o + k] = sum += w[k];
                                area += w[k] * crown[k];
                            }
                            table[Length + o / Kinds] = sum > 0 ? area / ForestCover.Area(wood, MeanTop) : 1f;
                        }
            for (int k = 0; k < Kinds; k++) { table[Shares + k] = (phone ? PhoneProto : Proto)[k]; table[Shares + Kinds + k] = Tallest[k]; }
            return table;
        }

        /// <summary>The stand height the crowns are compared at (m).</summary>
        const float MeanTop = 13f;
        /// <summary>The mean crown of the wood's kinds on level ground, as a share of the crown of its one tree before (spruce, pine or birch) at the same height: ForestCover counts the trees by it.</summary>
        public static float MeanCrown(float[] table, int wood, int ground, float below) => table[Length + Row(wood, ground, 0f, below) / Kinds];

        /// <summary>The ground a cell of the cover texture is: 0 dry, 1 moist, 2 a yard.</summary>
        public static int Ground(UnityEngine.Color32 cover, int cls) => cls == LandcoverSplat.Residential ? 2 : LandcoverSplat.Moist(cover) ? 1 : 0;

        /// <summary>The kinds that grow in groups (birches, aspen from one root, grey alder). Scatter.compute twin.</summary>
        public static bool Groups(int kind) => kind == (int)TreeKind.SilverBirch || kind == (int)TreeKind.DownyBirch || kind == (int)TreeKind.Aspen || kind == (int)TreeKind.GreyAlder;

        static int Offset(int wood, int ground, int slope, int band) => (((wood * Grounds + ground) * Slopes + slope) * Bands + band) * Kinds;

        /// <summary>Where a tree's shares start: its wood (0 spruce, 1 pine, 2 deciduous), its ground, the ground's rise to the north (metres a metre) and its metres under the tree line. Scatter.compute twin.</summary>
        public static int Row(int wood, int ground, float riseNorth, float below)
            => Offset(wood, ground, riseNorth < -0.13f ? 0 : riseNorth > 0.13f ? 2 : 1, math.clamp((int)math.floor((below - BandTop) / BandM), 0, Bands - 1));

        /// <summary>The kind for a draw 0..1, or −1 where the table has none (the tree stays as the map says). Scatter.compute twin.</summary>
        public static int Pick(NativeArray<float> table, int row, float u)
        {
            if (table[row + Kinds - 1] <= 0f) return -1;
            for (int k = 0; k < Kinds; k++) if (u < table[row + k]) return k;
            return Kinds - 1;
        }
    }
}
