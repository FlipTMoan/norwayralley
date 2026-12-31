using Rally.Geo;
using Unity.Mathematics;

namespace Rally.World
{
    /// <summary>A kind of tree as one tells it from the car (tasks/plan_20261226_vegetation_types.md, group 1).</summary>
    public enum TreeKind : byte
    {
        Spruce, SpireSpruce, Pine, GnarledPine, SilverBirch, DownyBirch, MountainBirch, Aspen, Rowan, GoatWillow, GreyAlder, Oak, Ash, Maple,
    }

    /// <summary>What decides which trees grow at a place. Plain numbers, so the rule needs no world.</summary>
    public struct TreeSite
    {
        /// <summary>The forest map's wood (LandcoverSplat.Species*: 1 spruce, 2 pine, 3 deciduous).</summary>
        public int Wood;
        public BioZone Zone;
        public BioSection Section;
        /// <summary>Latitude (degrees) and UTM 33 easting (metres).</summary>
        public double Lat, East;
        /// <summary>Metres above the sea, and under the tree line (negative above it).</summary>
        public float Height, Below;
        /// <summary>−1 a steep north slope … 0 flat … 1 a steep south slope (warm and dry).</summary>
        public float South;
        /// <summary>0 dry … 1 on a river bank, a lake shore or a wet valley floor.</summary>
        public float Moist;
        public bool Bog, Yard;
    }

    /// <summary>
    /// Which kinds of trees stand where (owner 2026-12-26: "include them accordingly in the right biotipes"). The forest map (SR16) says spruce, pine or
    /// deciduous; this splits it by climate zone and section, latitude, height, slope and water. Pure and the same for everyone. The ranges are from open
    /// sources, listed with what each says in tasks/report_20261226_tree_habitats.md; the shares inside a range are estimates, not counts.
    /// </summary>
    public static class TreeHabitat
    {
        public const int Kinds = 14;

        /// <summary>1 below <paramref name="from"/>, 0 above <paramref name="to"/>, straight between.</summary>
        static float Until(double x, double from, double to) => (float)math.saturate((to - x) / (to - from));
        static float From(double x, double from, double to) => (float)math.saturate((x - from) / (to - from));

        /// <summary>How much of <paramref name="k"/> a wood at <paramref name="s"/> has, against the other kinds (not a share: see <see cref="Weights"/>).</summary>
        public static float Weight(TreeKind k, in TreeSite s)
        {
            bool conifer = k <= TreeKind.GnarledPine;
            // The map's spruce and pine stay what they are; only their form changes. A broadleaf wood has no conifers here (ScatterJob mixes a few in).
            if (conifer != (s.Wood == LandcoverSplat.SpeciesSpruce || s.Wood == LandcoverSplat.SpeciesPine)) return 0f;
            bool coast = s.Section == BioSection.O3 || s.Section == BioSection.O2;
            float upper = Until(s.Below, 60, 320);   // the last 300 m under the tree line
            switch (k)
            {
                // Spruce: narrow spires towards the tree line and on cold inland ground.
                case TreeKind.Spruce: return s.Wood == LandcoverSplat.SpeciesSpruce ? 1f - 0.9f * upper : 0f;
                case TreeKind.SpireSpruce: return s.Wood == LandcoverSplat.SpeciesSpruce ? 0.05f + 0.9f * upper : 0f;
                // Pine: low and twisted on bogs, on the windy outer coast and at its upper limit; Finnmark's inland pines stand open and stout, not twisted.
                case TreeKind.Pine: return s.Wood == LandcoverSplat.SpeciesPine ? 1f - Gnarled(s) : 0f;
                case TreeKind.GnarledPine: return s.Wood == LandcoverSplat.SpeciesPine ? Gnarled(s) : 0f;
            }
            if (s.Below < -150f) return 0f;
            bool warm = s.Zone == BioZone.BN, south = s.Zone == BioZone.SB, low = warm || south || s.Zone == BioZone.MB || s.Zone == BioZone.None;
            float forest = Until(-s.Below, 0, 60);   // 1 under the tree line
            switch (k)
            {
                case TreeKind.MountainBirch: return 0.05f * upper + 3.5f * Until(s.Below, 0, 220);
                case TreeKind.DownyBirch: return forest * (0.45f + 0.35f * s.Moist + (low ? 0f : 0.35f)) * (s.Yard ? 0.6f : 1f);
                case TreeKind.SilverBirch:
                    // The lowland of the south and east, north to Trøndelag, to about 900 m; not on the west coast; dry ground.
                    return forest * (warm ? 0.55f : south ? 0.45f : s.Zone == BioZone.MB ? 0.2f : 0f) * (coast ? 0f : s.Section == BioSection.O1 ? 0.6f : 1f)
                         * Until(s.Lat, 63.6, 64.8) * Until(s.Height, 600, 900) * (1f - 0.6f * s.Moist);
                case TreeKind.Aspen:
                    // The whole country, to 1200 m in the south; most on dry sunny slopes.
                    return forest * (0.10f + 0.22f * math.max(0f, s.South)) * (coast ? 0.7f : 1f) * (1f - 0.7f * s.Moist) * (s.Yard ? 0.5f : 1f);
                case TreeKind.Rowan:
                    // Everywhere up to the birch's limit, a few in every wood, more by houses.
                    return Until(-s.Below, 20, 120) * (0.09f + 0.06f * upper + (s.Yard ? 0.2f : 0f));
                case TreeKind.GoatWillow:
                    // Common in the whole country but for the far north's coast and inland.
                    return forest * (0.07f + 0.10f * s.Moist) * Until(s.Lat, 69.8, 70.8);
                case TreeKind.GreyAlder:
                    // River banks, flood plains and unstable wet slopes, to 1100 m; hardly on the southernmost coast (black alder there) and not in the far north-east.
                    return forest * (0.05f + 1.3f * s.Moist * s.Moist + 0.10f * math.max(0f, -s.South)) * (coast && s.Lat < 59.5 ? 0.15f : 1f) * Until(s.Lat, 70.0, 70.8) * Until(s.Height, 800, 1100);
                case TreeKind.Oak: return forest * Oak(s) * (1f - 0.6f * s.Moist) * (1f + 0.6f * s.South);
                case TreeKind.Ash:
                    // Rich moist ground in the lowland, the coast north to Sogn og Fjordane and scattered to Trøndelag; inland to Mjøsa and Randsfjorden.
                    return forest * (warm ? 0.14f : south && coast ? 0.05f : 0f) * (0.6f + 0.8f * s.Moist) * (s.Lat < 62.2 ? 1f : 0.35f) * Until(s.Lat, 64.0, 64.6) * Until(s.Height, 200, 400);
                case TreeKind.Maple:
                {
                    // Wild from Lista to Sweden and up Gudbrandsdalen, spreading in the west; planted by houses and in avenues much further.
                    float wild = (warm ? 0.12f : south ? 0.04f : 0f) * (coast && s.East < 0 ? 0.35f : 1f) * Until(s.Lat, 61.3, 62.3) * Until(s.Height, 250, 500);
                    return forest * (wild + (s.Yard && low ? 0.35f * Until(s.Lat, 66.5, 68.5) : 0f));
                }
                default: return 0f;
            }
        }

        static float Gnarled(in TreeSite s)
        {
            float coast = (s.Section == BioSection.O3 ? 0.55f : s.Section == BioSection.O2 ? 0.2f : 0f) * Until(s.Height, 60, 250);
            return s.Bog ? 1f : math.min(0.95f, 0.05f + coast + 0.8f * Until(s.Below, 30, 180));
        }

        /// <summary>
        /// Oak: only where the summer is warm (June to September about 12.6 °C): the south coast most, the Oslofjord, outer Rogaland, thinner up the west coast to
        /// Nordmøre and inland to Ringsaker, below some 300 m.
        /// </summary>
        static float Oak(in TreeSite s)
        {
            if (s.Zone != BioZone.BN && !(s.Zone == BioZone.SB && s.Lat < 59.6)) return 0f;
            float best = 0.9f * Until(s.Lat, 58.7, 59.5) + 0.12f * Until(s.Lat, 60.6, 61.1);          // Agder and the Skagerrak coast; a little to Ringsaker
            if (s.East > 230000) best *= 0.45f;                                                         // east of the Oslofjord
            if (s.East < 60000) best = math.min(best, 0.35f) + 0.05f * Until(s.Lat, 63.0, 63.5);      // the west coast: scattered, to Smøla
            return best * (s.Zone == BioZone.BN ? 1f : 0.3f) * Until(s.Height, 180, 350);
        }

        /// <summary>The shares of the kinds at a place (they add up to 1, or are all 0 where no tree of the map's wood can stand).</summary>
        public static void Weights(in TreeSite s, float[] shares)
        {
            float sum = 0;
            for (int k = 0; k < Kinds; k++) sum += shares[k] = Weight((TreeKind)k, s);
            for (int k = 0; k < Kinds; k++) shares[k] = sum > 0 ? shares[k] / sum : 0f;
        }

        /// <summary>One tree's kind from its own draw 0..1.</summary>
        public static TreeKind Pick(in TreeSite s, float u)
        {
            float sum = 0;
            for (int k = 0; k < Kinds; k++) sum += Weight((TreeKind)k, s);
            float x = u * sum;
            int last = (int)TreeKind.MountainBirch;
            for (int k = 0; k < Kinds; k++)
            {
                float w = Weight((TreeKind)k, s);
                if (w <= 0) continue;
                last = k;
                if ((x -= w) < 0) break;
            }
            return (TreeKind)last;
        }
    }
}
