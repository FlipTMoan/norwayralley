using System;
using Unity.Mathematics;

namespace Rally.World
{
    /// <summary>
    /// The owls of Norway: where each lives, in which numbers and when it is about (owner 2026-12-25: "Make sure they are distributed correctly"). Regions, heights, habitats and numbers of pairs
    /// from Store norske leksikon (snl.no: hubro, slagugle, lappugle, perleugle, kattugle, hornugle, jordugle, haukugle, spurveugle, snøugle), BirdLife Norge (NOF) report 2020-4 (eagle owl by
    /// region) and report 2023-4 (Ural owl in Hedmark), and no.wikipedia. Whole regions and habitats only, never finds or nest places: those of the eagle owl and the other rare owls are kept
    /// secret for the birds' sake, and the game does not know them.
    /// </summary>
    public static partial class BirdRules
    {
        public static bool Owl(BirdSpecies s) => s == BirdSpecies.EagleOwl || s == BirdSpecies.UralOwl || s == BirdSpecies.GreatGreyOwl || s == BirdSpecies.TengmalmsOwl || s == BirdSpecies.TawnyOwl
            || s == BirdSpecies.LongEaredOwl || s == BirdSpecies.ShortEaredOwl || s == BirdSpecies.HawkOwl || s == BirdSpecies.PygmyOwl || s == BirdSpecies.SnowyOwl;

        /// <summary>Owls that sit still in a tree or on a rock by day and hunt in the dusk and the night (the hawk, pygmy, short-eared and snowy owl hunt by day too).</summary>
        public static bool NightOwl(BirdSpecies s) => s == BirdSpecies.EagleOwl || s == BirdSpecies.UralOwl || s == BirdSpecies.GreatGreyOwl || s == BirdSpecies.TengmalmsOwl || s == BirdSpecies.TawnyOwl || s == BirdSpecies.LongEaredOwl;

        /// <summary>The sea is this close (m) to an owl of the coast.</summary>
        public const float OwlCoast = 3000f;

        /// <summary>
        /// The share of its best Norwegian numbers an owl has in a part of the country (0..1; 0 where it does not live), whatever the habitat (<see cref="EagleOwlGround"/> for the eagle owl's).
        /// The one place for it: the rates here, and the owls' voices. <paramref name="seaM"/>: distance to the sea (m), for the eagle owl, now a bird of the coast, and the short-eared owl, rarer there.
        /// </summary>
        public static float OwlRegion(BirdSpecies owl, double lat, double lon, float seaM)
        {
            bool coast = seaM <= OwlCoast, west = lon < 7.5 && lat < 62.5;   // west of the watershed: few conifers, few of the conifer forest's owls
            switch (owl)
            {
                case BirdSpecies.EagleOwl:   // 451-681 pairs: Rogaland 110-150, Hordaland 50-80, Nordland 60-80 (Helgeland), Agder, Trøndelag's coast; gone from most of the low south-east, Troms and Finnmark
                    if (lat >= 68.5) return 0f;
                    if (coast)
                        return lon > 8.9 && lat < 60.2 ? 0.05f : lat < 59.6 ? (lon < 6.6 ? 1f : 0.7f) : lat < 61 ? 0.8f : lat < 62.2 ? 0.3f : lat < 63.2 ? 0.2f : lat < 64.9 ? 0.6f : lat < 67 ? 0.8f : 0.1f;
                    // inland, by the big valleys: 20-25 pairs in the old Oppland, 20-30 in Hedmark (most in the north of Østerdalen), some in Telemark, Setesdal and upper Trøndelag
                    return lat < 60.2 ? (lon < 9.6 ? 0.4f : 0.05f) : lat < 61.2 ? (lon < 10.4 ? 0.25f : 0.08f) : lat < 64.5 ? 0.35f : lat < 67 ? 0.1f : 0f;
                case BirdSpecies.UralOwl:   // 15-25 pairs, all but a few in the forests of eastern Hedmark; single ones along the border to Trøndelag
                    return lat > 60.1 && lat < 62.1 && lon >= 11.4 ? 1f : lat >= 62.1 && lat < 64.5 && lon >= 11.9 ? 0.1f : 0f;
                case BirdSpecies.GreatGreyOwl:   // once in Pasvik only; now Hedmark first, spreading in Innlandet and the south-east
                    if (lat > 60.0 && lat < 62.4 && lon >= 10.9) return 1f;
                    if (lat > 60.3 && lat < 62.0 && lon >= 9.3) return 0.25f;
                    if (lat >= 62.4 && lat < 64.2 && lon >= 11.0) return 0.12f;
                    if (lat > 59.0 && lat <= 60.3 && lon >= 10.6) return 0.12f;
                    return lat > 68.9 && lat < 70 ? (lon >= 28.5 ? 0.5f : lon >= 23 ? 0.08f : 0f) : 0f;
                case BirdSpecies.TengmalmsOwl:   // the commonest owl of the conifer forest in good years, most in the east and in Trøndelag; nests to Alta
                    return west ? 0.12f : lat < 64.9 ? 1f : lat < 68 ? 0.3f : lat < 70.2 ? 0.15f : 0f;
                case BirdSpecies.PygmyOwl:   // most in the east and in Trøndelag, scattered in the north
                    return west ? 0.35f : lat < 64.9 ? 1f : lat < 68 ? 0.3f : lat < 69.3 ? 0.1f : 0f;
                case BirdSpecies.TawnyOwl:   // the lowland to the north of Trøndelag, a few pairs to Helgeland
                    return lat < 64.6 ? 1f : lat < 66 ? 0.05f : 0f;
                case BirdSpecies.LongEaredOwl:   // the south but the high fell, most on the fields of the east; now and then as far as Finnmark
                    return lat < 64.3 ? (west ? 0.4f : 1f) : 0.03f;
                case BirdSpecies.ShortEaredOwl:   // open country from Agder to Finnmark; few by the coast of the south
                    return coast && lat < 62 ? 0.25f : 1f;
                case BirdSpecies.HawkOwl:   // most from the middle of Norway north; not in Vestfold and Østfold
                    return lat < 59.7 && lon > 9.4 ? 0f : west ? 0.1f : math.lerp(0.35f, 1f, math.saturate(((float)lat - 61f) / 2.5f));
                case BirdSpecies.SnowyOwl:   // since the 1980s from Børgefjell to Finnmark only, some tens of pairs in the best years
                    return lat > 69 ? 1f : lat > 68 ? 0.5f : lat > 64.9 ? 0.25f : 0f;
                default: return 0f;
            }
        }

        /// <summary>
        /// How well the land fits an eagle owl (0..1), from the terrain alone: on the coast crags best, low islands and heath too; inland only steep, broken sides of a big valley or a ravine, with the
        /// open floor below, under the tree line (owner 2026-12-25: "also be found rarely Inland near large valleys etc."), and even there well under the coast's.
        /// <paramref name="steepM"/>: highest less lowest ground within some 300 m; <paramref name="dropM"/>: how far the ground falls below the place within some 600 m.
        /// </summary>
        public static float EagleOwlGround(float seaM, float groundM, float treeLineM, float steepM, float dropM)
        {
            if (seaM <= OwlCoast) return groundM > 500f ? 0f : math.lerp(0.3f, 1f, math.saturate((steepM - 20f) / 50f));
            return groundM > treeLineM - 50f ? 0f : 0.5f * math.saturate((steepM - 70f) / 70f) * math.saturate((dropM - 60f) / 90f);
        }

        /// <summary>
        /// The rodent year (0.25..1): the owls that live on voles and lemmings breed and are seen in the good years only. The peaks of Hedmark are 2007, 2011, 2014, 2018 and 2022 (BirdLife Norge,
        /// report 2023-4), every 3.75 years; the north is set some time behind the south, a guess: the two do not peak together.
        /// </summary>
        public static float RodentYear(BirdSpecies owl, double lat, int year)
        {
            if (owl == BirdSpecies.EagleOwl || owl == BirdSpecies.TawnyOwl || owl == BirdSpecies.PygmyOwl) return 1f;   // they take birds, frogs and rats too
            float since = year - 2022f - 1.2f * math.saturate(((float)lat - 63f) / 5f);
            return 0.625f + 0.375f * math.cos(2f * math.PI * since / 3.75f);
        }

        /// <summary>Region and year together: what is left of an owl's groups at a place (1 for the other birds).</summary>
        static float OwlPart(BirdSpecies sp, in BirdSite s, DateTime local) => !Owl(sp) ? 1f : OwlRegion(sp, s.Lat, s.Lon, s.SeaM) * RodentYear(sp, s.Lat, local.Year);

        /// <summary>Owls per km² that can be seen, of those planned by themselves: an owl is an event.</summary>
        static float OwlRate(BirdSpecies sp, in BirdSite s, BirdHabitat h, bool winter, float here, DateTime local)
        {
            if (h == BirdHabitat.City || h == BirdHabitat.Water) return 0f;
            bool woods = h == BirdHabitat.Forest && s.GroundM < s.TreeLineM - 50f, old = woods && s.Forest >= 0.4f;
            float r = sp switch
            {
                BirdSpecies.EagleOwl => s.HousesAround > 2 || h == BirdHabitat.Town ? 0f : 0.03f * EagleOwlGround(s.SeaM, s.GroundM, s.TreeLineM, s.SteepM, s.DropM),   // away from people
                BirdSpecies.UralOwl => old ? 0.008f : 0f,
                BirdSpecies.GreatGreyOwl => woods ? 0.014f : h == BirdHabitat.Farm ? 0.005f : 0f,
                BirdSpecies.TengmalmsOwl => old ? 0.05f : 0f,
                BirdSpecies.LongEaredOwl => s.GroundM > 700f ? 0f : here * (h == BirdHabitat.Farm ? 0.05f : h == BirdHabitat.Forest || h == BirdHabitat.Open ? 0.008f : 0f),
                BirdSpecies.SnowyOwl => winter ? (s.SeaM <= 1500f && h == BirdHabitat.Open ? 0.012f : h == BirdHabitat.Mountain ? 0.006f : 0f) : h == BirdHabitat.Mountain ? 0.03f : h == BirdHabitat.Open && s.Lat > 69 ? 0.015f : 0f,   // the high fell; out to the coast in winter
                BirdSpecies.PygmyOwl => s.GroundM > s.TreeLineM - 50f ? 0f : h switch { BirdHabitat.Forest => winter ? 0.2f : 0.1f, BirdHabitat.Farm => winter ? 0.15f : 0.02f, BirdHabitat.Town => winter ? 0.06f : 0f, _ => 0f },   // on the very top of a spruce, by day; in winter by the farms and the feeders too
                BirdSpecies.HawkOwl => s.SeaM < FarSea ? 0f : h == BirdHabitat.Forest || h == BirdHabitat.Open ? 0.08f * Boreal(s) + (winter && h == BirdHabitat.Forest ? 0.02f : 0f) : 0f,   // the birch belt's and the upper conifers', on a treetop in full daylight; some come south in winter
                _ => 0f,   // the tawny and the short-eared owl share the groups of crows and kestrels
            };
            return r > 0f ? r * OwlPart(sp, s, local) : 0f;
        }

        /// <summary>How much of its numbers an owl shows at a sun elevation: the night owls by day one in four, still on its branch or rock; most in the dusk; fewer are made out in the dark.</summary>
        static float OwlActivity(BirdSpecies sp, float sunDeg)
        {
            if (NightOwl(sp)) return sunDeg > 2f ? 0.25f : sunDeg >= -10f ? 1f : 0.6f;
            if (sp == BirdSpecies.SnowyOwl) return sunDeg >= -8f ? 1f : 0.6f;   // in the midnight sun and the polar night
            if (sp == BirdSpecies.ShortEaredOwl) return sunDeg >= -8f ? 1f : 0.3f;
            return sunDeg >= 0f ? 1f : sunDeg >= -6f ? 0.7f : 0f;   // the pygmy and the hawk owl hunt by day, the pygmy most at dawn and dusk
        }
    }
}
