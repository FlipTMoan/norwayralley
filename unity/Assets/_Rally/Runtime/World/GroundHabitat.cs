using Rally.Geo;
using Unity.Mathematics;

namespace Rally.World
{
    /// <summary>
    /// Which low plants cover the ground of a wood, a heath or a bog (2026-12-26, group 2 of tasks/plan_20261226_vegetation_types.md; sources in tasks/report_20261226_tree_habitats.md): the
    /// weight of each at a place, from the same <see cref="TreeSite"/> as the trees (Wood 0 = open ground). The shares are estimates. Pure. Used on the
    /// heath by the sea in the north (VergeRules.Heath). NOT YET elsewhere: VergeRules.Floor still goes by the forest map's species alone (as much reindeer lichen in a pine wood by the sea as in
    /// Østerdalen) and there is nothing on open heath in the south.
    /// </summary>
    public static class GroundHabitat
    {
        public static readonly VergeKind[] Plants =
        {
            VergeKind.Bilberry, VergeKind.Heather, VergeKind.Crowberry, VergeKind.Lichen, VergeKind.Fern, VergeKind.TallGrass, VergeKind.CottonGrass, VergeKind.Juniper, VergeKind.DwarfBirch, VergeKind.Willow,
            VergeKind.Bearberry, VergeKind.MossCampion, VergeKind.MountainAvens,
        };

        /// <summary>0 on the outer west coast … 1 in the driest inland.</summary>
        static float Inland(BioSection s) => s == BioSection.C1 ? 1f : s == BioSection.OC ? 0.7f : s == BioSection.O1 ? 0.4f : s == BioSection.O2 ? 0.2f : 0.1f;
        static float Step(float x, float from, float to) => math.saturate((x - from) / (to - from));

        /// <summary>Coast heath: the outer coast from Hvaler to Lofoten, kept open by grazing and burning; low ground only.</summary>
        public static bool CoastHeath(in TreeSite s) => s.Wood == 0 && !s.Bog && (s.Section == BioSection.O3 || s.Section == BioSection.O2) && s.Lat < 69.0 && s.Height < 300f && s.Below > 100f;

        public static float Weight(VergeKind k, in TreeSite s)
        {
            if (s.Yard) return 0f;
            float inland = Inland(s.Section), dry = 1f - s.Moist, high = 1f - Step(s.Below, 0f, 300f), north = Step((float)s.Lat, 65f, 69f);
            float coastSouth = (s.Section == BioSection.O3 ? 1f : s.Section == BioSection.O2 ? 0.5f : 0f) * (1f - north);   // the dwarf birch is scarce outermost in the south-west
            if (s.Bog)
                switch (k)
                {
                    case VergeKind.CottonGrass: return 0.35f;
                    case VergeKind.DwarfBirch: return 0.25f * (1f - 0.9f * coastSouth);
                    case VergeKind.Heather: return 0.3f * (1f - 0.6f * high);
                    case VergeKind.Crowberry: return 0.15f + 0.1f * north;
                    default: return 0f;
                }
            switch (s.Wood)
            {
                case LandcoverSplat.SpeciesPine:
                    switch (k)
                    {
                        case VergeKind.Lichen: return 0.6f * inland * dry * dry;
                        case VergeKind.Heather: return 0.25f + 0.25f * (1f - inland);
                        case VergeKind.Crowberry: return 0.12f + 0.15f * math.max(north, high);
                        case VergeKind.Bilberry: return 0.2f + 0.35f * s.Moist;
                        default: return 0f;
                    }
                case LandcoverSplat.SpeciesSpruce:
                    return k == VergeKind.Bilberry ? 0.65f : k == VergeKind.Fern ? (0.15f + 0.6f * s.Moist) * (1f - 0.6f * high) : 0f;
                case LandcoverSplat.SpeciesDeciduous:
                    switch (k)
                    {
                        case VergeKind.Bilberry: return 0.3f + 0.2f * high;
                        case VergeKind.Crowberry: return 0.25f * math.max(north, high) * dry;
                        case VergeKind.Fern: return (0.2f + 0.4f * s.Moist) * (1f - 0.6f * high);
                        case VergeKind.TallGrass: return 0.25f;
                        default: return 0f;
                    }
            }
            if (CoastHeath(s))
                switch (k)
                {
                    case VergeKind.Heather: return 0.6f - 0.25f * north;
                    case VergeKind.Crowberry: return 0.1f + 0.3f * north;
                    case VergeKind.Juniper: return 0.1f;
                    case VergeKind.Lichen: return 0.06f * dry;
                    case VergeKind.TallGrass: return 0.15f;
                    default: return 0f;
                }
            // Open ground by its height: scrub and grass below, the heath of the mountains near and above the tree line, thin again far above it.
            float scrubby = Step(s.Below, -500f, -200f);   // no bushes 500 m over the trees
            switch (k)
            {
                case VergeKind.DwarfBirch: return 0.35f * high * scrubby * (1f - 0.7f * coastSouth);
                case VergeKind.Willow: return 0.7f * high * scrubby * s.Moist;
                case VergeKind.Crowberry: return 0.05f + 0.25f * high + 0.45f * high * north;   // the north's heaths are crowberry first
                case VergeKind.Bearberry: return 0.15f * high * north * dry;
                case VergeKind.MossCampion: return 0.05f * high * dry;
                case VergeKind.MountainAvens: return 0.04f * high * dry;   // on lime; no rock map in the game says where, so a little everywhere
                case VergeKind.Bilberry: return 0.05f + 0.12f * high * scrubby;
                case VergeKind.Lichen: return 0.4f * high * inland * dry;
                case VergeKind.Heather: return 0.2f * (1f - 0.6f * high);
                case VergeKind.Juniper: return 0.12f * Step(s.Below, -150f, 0f) * dry;
                case VergeKind.TallGrass: return 0.6f * (1f - high) + 0.1f;
                default: return 0f;
            }
        }

        /// <summary>One plant for a draw 0..1.</summary>
        public static VergeKind Pick(in TreeSite s, float u)
        {
            float sum = 0; foreach (var k in Plants) sum += Weight(k, s);
            float x = u * sum;
            foreach (var k in Plants) { x -= Weight(k, s); if (x < 0f) return k; }
            return VergeKind.Crowberry;
        }

        /// <summary>The plants' shares, in the order of <see cref="Plants"/> (they add up to 1; all 0 in a yard).</summary>
        public static float[] Shares(in TreeSite s)
        {
            var w = new float[Plants.Length]; float sum = 0;
            for (int k = 0; k < w.Length; k++) sum += w[k] = Weight(Plants[k], s);
            for (int k = 0; k < w.Length; k++) w[k] = sum > 0 ? w[k] / sum : 0f;
            return w;
        }
    }
}
