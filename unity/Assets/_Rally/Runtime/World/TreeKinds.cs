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

        /// <summary>The kinds' prototypes (VegetationSetSO).</summary>
        public static readonly int[] Proto =
        {
            VegetationSetSO.Spruce, VegetationSetSO.SpireSpruce, VegetationSetSO.Pine, VegetationSetSO.GnarledPine, VegetationSetSO.SilverBirch, VegetationSetSO.Birch, VegetationSetSO.MountainBirch,
            VegetationSetSO.Aspen, VegetationSetSO.Rowan, VegetationSetSO.GoatWillow, VegetationSetSO.GreyAlder, VegetationSetSO.Oak, VegetationSetSO.Ash, VegetationSetSO.Maple,
        };

        /// <summary>
        /// Without the kinds' art (phones, TreeKindsSO) a prototype is drawn with the meshes of the nearest of the first six, at its own height (<see cref="Taller"/>) and crown width
        /// (<see cref="Wider"/>), in its own leaf colour (<see cref="Leaf"/>) and season: only the branching is the other tree's.
        /// </summary>
        public static readonly int[] Nearest =
        {
            0, 1, 2, 3, 4, 5, VegetationSetSO.Birch, VegetationSetSO.Broadleaf, VegetationSetSO.Broadleaf, VegetationSetSO.Broadleaf, VegetationSetSO.Broadleaf, VegetationSetSO.Broadleaf,
            VegetationSetSO.Broadleaf, VegetationSetSO.Broadleaf, VegetationSetSO.Spruce, VegetationSetSO.Pine,
        };
        /// <summary>The tall pine's mesh as a twisted pine where the ten kinds are not drawn (phones; coordinator 2026-12-27): lean, crown base, and with a negative stretch a short stem under a deep crown
        /// at every age, the stem crooked (Tree.shader TreeShape). As it was it stood there as a low parasol.</summary>
        public static readonly UnityEngine.Vector4 Bent = new UnityEngine.Vector4(0.30f, 0.62f, -0.60f, -0.95f);
        /// <summary>A prototype's height as a share of its substitute's.</summary>
        public static float Taller(int prototype) => ScatterJob.ProtoHeight[prototype] / ScatterJob.ProtoHeight[Nearest[prototype]];
        /// <summary>Its crown's width as a share of the substitute's drawn at its height (from the ground both cover, ForestCover.CrownArea).</summary>
        public static float Wider(int prototype) => math.min(MaxWider, math.sqrt(ForestCover.CrownArea[prototype] / ForestCover.CrownArea[Nearest[prototype]]) / Taller(prototype));
        /// <summary>No wider than this: a low twisted pine drawn with the tall pine's crown was a parasol.</summary>
        const float MaxWider = 1.15f;
        /// <summary>Its leaf colour over the substitute's as drawn, linear, silver birch to maple: the mean of its leaves in the atlas (KindLeaves) over that of the birch's or broadleaf's with their gain (measured 2026-12-27).</summary>
        public static readonly float3[] Leaf =
        {
            new float3(0.96f, 0.88f, 1.05f), new float3(1.28f, 1.18f, 1.47f), new float3(0.90f, 0.85f, 1.10f), new float3(1.53f, 1.29f, 2.14f),
            new float3(0.94f, 0.87f, 1.06f), new float3(1.21f, 1.12f, 1.29f), new float3(1.10f, 1.03f, 1.22f), new float3(1.39f, 1.23f, 1.27f),
        };
        /// <summary>The tallest a kind grows (m): a rowan in a 25 m wood stays a small tree under it.</summary>
        static readonly float[] Tallest = { 40f, 20f, 30f, 8f, 26f, 24f, 8f, 26f, 11f, 9f, 17f, 24f, 30f, 25f };

        static readonly float[] South = { -1f, 0f, 1f };

        /// <summary>A class of its own: the scatter job reads this class's tables under Burst, which takes no class with a dictionary among its statics.</summary>
        static class Neighbours
        {
            public static readonly System.Collections.Generic.Dictionary<(BioZone, BioSection, int, int, int), float[]> Tables = new System.Collections.Generic.Dictionary<(BioZone, BioSection, int, int, int), float[]>();
        }

        /// <summary>
        /// <see cref="Table"/> for a tile, one for all tiles of the same climate, latitude to 0.05°, easting to 20 km and tree line to 20 m, worked out at the rounded values (the same on every device,
        /// whichever tile comes first). A table a tile was 26 kB of managed memory living as long as the tile: small pieces that settle in the web heap's holes and make it grow (2026-12-27).
        /// </summary>
        public static float[] Shared(BioZone zone, BioSection section, double latitude, double east, float treeLine)
        {
            var key = (zone, section, (int)math.round(latitude * 20), (int)math.round(east / 20000), (int)math.round(math.clamp(treeLine, -1000f, 5000f) / 20f));
            if (!Neighbours.Tables.TryGetValue(key, out var table)) Neighbours.Tables[key] = table = Table(zone, section, key.Item3 / 20.0, key.Item4 * 20000.0, key.Item5 * 20f);
            return table;
        }

        /// <summary>
        /// The table of a tile by its climate, latitude and easting at the centre (<see cref="Full"/> long): the scatter reads the first <see cref="Length"/>, after them comes each
        /// row's mean crown for <see cref="MeanCrown"/>.
        /// </summary>
        public static float[] Table(BioZone zone, BioSection section, double latitude, double east, float treeLine)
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
            for (int k = 0; k < Kinds; k++) { table[Shares + k] = Proto[k]; table[Shares + Kinds + k] = Tallest[k]; }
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
