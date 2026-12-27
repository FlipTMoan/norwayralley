using System;
using Unity.Mathematics;

namespace Rally.World
{
    /// <summary>Birds that are heard from their hiding places by night and in the twilight and are not drawn (the seen birds are BirdSpecies).</summary>
    public enum NightVoice : byte { Corncrake, SpottedCrake, WaterRail, GrasshopperWarbler, ThrushNightingale, SedgeWarbler, Nightjar }

    /// <summary>A place as those birds see it: the ground there and the shares (0..1) of 16 points within some 110 m.</summary>
    public struct NightSite
    {
        public double Lat, Lon;
        public float GroundM, TreeLineM, SeaM, Crown;
        /// <summary>LandcoverSplat's class and species at the place; houses in the 3×3 cells round it.</summary>
        public int Cls, Stand, Houses;
        /// <summary>Lake, river or sea; mapped wetland; scrub and heath; grass, fields and open ground without trees.</summary>
        public float Water, Bog, Shrub, Grass;
    }

    /// <summary>
    /// The skulking night singers (owner 2026-12-26: "Some small birds do sing at night like Robin, blackbird, grasshopper warbler etc"; "add corncrake and spotted crake as well as water rail in suitable
    /// habitats w sound"): who may sing where, when, how long and how far. Region, habitat and season after Store norske leksikon (snl.no: åkerrikse, myrrikse, vannrikse, gresshoppesanger, nattergal,
    /// sivsanger, nattravn) and BirdLife Norge (NOF) reports 2-2010, 2-2015 and 1-2016 (numbers by county).
    /// NEVER from finds or nests: corncrake, spotted crake and water rail are threatened in Norway. The game knows a rough part of the country and a kind of ground, nothing else; a singer's place is drawn from
    /// the seed of its 128 m cell and the night, on any ground of the right kind, and is another one the next night. So a voice here says nothing of where real ones breed. Pure, for the tests and a friends room.
    /// </summary>
    public static class NightSong
    {
        public const int Count = 7;
        /// <summary>One place in each cell (m) may hold a singer of each kind.</summary>
        public const float Cell = BirdRules.Cell;

        /// <summary>Heard to (m): the corncrake 1.5 km, the spotted crake 1-2 km, the thrush nightingale 2 km at best, the grasshopper warbler 0.5-1 km, the nightjar 600 m; the water rail and the sedge warbler are guesses.</summary>
        public static float Range(NightVoice v) => v switch { NightVoice.Corncrake => 1300f, NightVoice.SpottedCrake => 1500f, NightVoice.WaterRail => 500f, NightVoice.GrasshopperWarbler => 800f, NightVoice.ThrushNightingale => 1500f, NightVoice.SedgeWarbler => 300f, _ => 600f };
        public const float Farthest = 1500f;

        /// <summary>It goes on without a break through a whole bout: rasps, whips, reels or churrs (the sound is a loop); the others sing phrase by phrase.</summary>
        public static bool Loops(NightVoice v) => v == NightVoice.Corncrake || v == NightVoice.SpottedCrake || v == NightVoice.GrasshopperWarbler || v == NightVoice.Nightjar;
        /// <summary>A usual bout and the pause after it (s): the corncrake for hours with short breaks, the grasshopper warbler and the nightjar some minutes at a time.</summary>
        public static (float bout, float pause) Bout(NightVoice v) => v switch { NightVoice.Corncrake => (420f, 60f), NightVoice.SpottedCrake => (300f, 90f), NightVoice.WaterRail => (240f, 400f), NightVoice.GrasshopperWarbler => (110f, 40f), NightVoice.ThrushNightingale => (900f, 120f), NightVoice.SedgeWarbler => (90f, 40f), _ => (180f, 50f) };
        /// <summary>Seconds between the phrases of a bout.</summary>
        public static float Every(NightVoice v) => v == NightVoice.WaterRail ? 35f : v == NightVoice.SedgeWarbler ? 9f : 11f;

        // --- where ------------------------------------------------------------------------------------------------------------

        /// <summary>The parts of the country the sources tell apart, roughly.</summary>
        public enum Part : byte { Rogaland, Agder, Oslofjord, Inland, West, Trondelag, Helgeland, North }
        public static Part PartOf(double lat, double lon)
        {
            if (lat >= 66.6) return Part.North;
            if (lat >= 64.9) return Part.Helgeland;
            if (lat >= 62.8) return lon < 8.4 ? Part.West : Part.Trondelag;
            if (lon < 6.9 && lat < 59.6) return Part.Rogaland;
            if (lon < (lat < 61.5 ? 7.6 : 8.0) && lat >= 59.6) return Part.West;
            if (lat < 58.95 && lon < 9.35) return Part.Agder;
            return lon >= 9.3 && lat < 60.35 ? Part.Oslofjord : Part.Inland;   // Østfold, Akershus, Oslo, Vestfold, the low Buskerud and Telemark; then Innlandet and the upper valleys
        }

        /// <summary>The share of its best numbers a bird has in a part of the country (0..1), on ground that fits.</summary>
        public static float Region(NightVoice v, double lat, double lon)
        {
            var p = PartOf(lat, lon);
            float Of(float rogaland, float agder, float oslofjord, float inland, float west, float trondelag, float helgeland, float north)
                => p switch { Part.Rogaland => rogaland, Part.Agder => agder, Part.Oslofjord => oslofjord, Part.Inland => inland, Part.West => west, Part.Trondelag => trondelag, Part.Helgeland => helgeland, _ => north };
            return v switch
            {
                NightVoice.Corncrake => Of(1f, 1f, 1f, 1f, 0.5f, 0.2f, 0.1f, 0f),   // goes with the farmland: 204 heard singing in the best year (2013), Rogaland 20-41 a year, Oslo and Akershus 23-51, then Hedmark and Oppland
                NightVoice.SpottedCrake => Of(0.4f, 0.8f, 1f, 0.5f, 0.1f, 0.3f, 0.1f, 0f),   // 25-30 pairs, most in the east and on the south coast
                NightVoice.WaterRail => Of(1f, 1f, 1f, 1f, 0.02f, 0.05f, 0.02f, 0f),   // 70-170 pairs, from the Oslofjord to Haugesund and round Mjøsa
                NightVoice.GrasshopperWarbler => Of(1f, 0.3f, 0.05f, 0.08f, 0.07f, 0.01f, 0.01f, 0f),   // 200-250 pairs, most on Jæren, few along the coast to Møre, hardly any in the east
                NightVoice.ThrushNightingale => Of(0.03f, 0.4f, 1f, 0.15f, 0.01f, 0f, 0f, 0f),   // 500-1000 pairs, Agder to the Oslofjord, the south of Innlandet
                NightVoice.SedgeWarbler => Of(1f, 0.9f, 0.9f, 0.5f, 0.6f, 0.8f, 0.6f, 0.35f),   // 10 000-30 000 pairs, the coast to Helgeland, inland as far as the east of Finnmark
                _ => p == Part.Oslofjord ? (lat < 59.7 && lon > 10.6 ? 1f : 0.5f) : p == Part.Agder && lon > 7.85 ? 0.5f : p == Part.Inland || p == Part.Agder ? 0.02f : 0f,   // 715-1225 churring, densest in Østfold, west to Kristiansand
            };
        }

        /// <summary>How well the ground fits (0..1).</summary>
        public static float Habitat(NightVoice v, in NightSite s)
        {
            float below = s.TreeLineM - s.GroundM;
            bool field = s.Cls == LandcoverSplat.Field || s.Cls == LandcoverSplat.Pasture, bare = s.Cls == LandcoverSplat.Open && s.Crown < 0.1f, bog = s.Cls == LandcoverSplat.Wetland, shrub = s.Cls == LandcoverSplat.Scrub;
            switch (v)
            {
                case NightVoice.Corncrake:   // hay meadows and fields; many are not mapped, there it is open low ground by a farm
                    return s.GroundM > 400f || below < 400f || s.Houses > 15 || s.Grass < 0.8f || s.Bog > 0.1f ? 0f : field ? 1f : bare && s.Houses > 0 ? 0.7f : 0f;
                case NightVoice.SpottedCrake:   // wet sedge bogs and shallow, overgrown lake sides
                    return !bog || s.Bog < 0.45f || s.GroundM > 350f || below < 300f || s.Houses > 5 ? 0f : s.Water > 0f && s.Water < 0.5f ? 1f : 0.4f;
                case NightVoice.WaterRail:   // reeds: the map does not name them, so marsh at the water's edge, and the shores of lakes among fields
                    return s.GroundM > 250f || below < 400f || s.Water <= 0f || s.Water > 0.7f ? 0f : bog ? 1f : s.SeaM > 300f && s.Grass > 0.3f && s.Water > 0.15f && (field || bare) ? 0.2f : 0f;
                case NightVoice.GrasshopperWarbler:   // long grass with a few bushes, by marsh, ditch or water
                    return s.GroundM > 250f || below < 400f || s.Houses > 15 || !(bare || shrub || bog || s.Cls == LandcoverSplat.Pasture) || s.Grass + s.Shrub + s.Bog < 0.5f ? 0f : s.Bog + s.Shrub > 0.1f ? 1f : s.Water > 0f && s.Water < 0.5f ? 0.5f : 0f;
                case NightVoice.ThrushNightingale:   // dense, damp broadleaf thickets near fields or water
                    return s.GroundM > 200f || !(shrub || (s.Cls == LandcoverSplat.Forest && s.Stand == LandcoverSplat.SpeciesDeciduous && s.Crown >= 0.2f)) ? 0f : s.Water + s.Bog > 0f && s.Water < 0.6f ? 1f : s.Grass > 0.2f ? 0.3f : 0f;
                case NightVoice.SedgeWarbler:   // reeds and willows by the water, marshes; in the mountains and the north too
                {
                    float land = bog ? (s.Water > 0f ? 1f : 0.15f) : s.Water <= 0f || s.Water > 0.7f ? 0f : shrub ? 0.6f : bare || s.Cls == LandcoverSplat.Pasture ? 0.12f : 0f;
                    return below < -50f ? 0f : land * (1f - 0.75f * math.smoothstep(200f, 500f, s.GroundM));
                }
                default:   // the nightjar: dry, open pine wood on low hills
                    return s.Cls != LandcoverSplat.Forest || s.Stand != LandcoverSplat.SpeciesPine || s.GroundM > 350f || s.Houses > 3 || s.Bog > 0.2f || s.Water > 0.3f ? 0f : 1f - math.smoothstep(0.4f, 0.7f, s.Crown);
            }
        }

        /// <summary>The chance that a cell of the best ground in the best part of the country holds a singer in its best weeks. Set so that a June night in
        /// the whole country has about as many as the reports say (a survey over the map data: some 200 corncrakes, 40 spotted crakes, 160 water rails, 200 grasshopper warblers, 700 thrush nightingales, 15 000 sedge warblers,
        /// 1100 nightjars).</summary>
        public static float Most(NightVoice v) => v switch { NightVoice.Corncrake => 0.0017f, NightVoice.SpottedCrake => 0.012f, NightVoice.WaterRail => 0.03f, NightVoice.GrasshopperWarbler => 0.015f, NightVoice.ThrushNightingale => 0.04f, NightVoice.SedgeWarbler => 0.25f, _ => 0.018f };

        // --- when -------------------------------------------------------------------------------------------------------------

        /// <summary>How much of its song the time of year brings (0..1).</summary>
        public static float Season(NightVoice v, double lat, float seaM, DateTime local)
        {
            float d = local.DayOfYear - (v == NightVoice.SedgeWarbler ? math.clamp((float)lat - 60f, 0f, 10f) : 0f);
            var (a, b, c, e) = v switch
            {
                NightVoice.Corncrake => (132f, 152f, 190f, 212f),            // the first at the end of May, most in the second week of June
                NightVoice.SpottedCrake => (112f, 128f, 165f, 190f),         // from the end of April; silent once it is paired
                NightVoice.WaterRail => (78f, 98f, 160f, 190f),              // most in spring
                NightVoice.GrasshopperWarbler => (120f, 135f, 185f, 212f),
                NightVoice.ThrushNightingale => (124f, 134f, 160f, 176f),    // back in the first half of May
                NightVoice.SedgeWarbler => (125f, 138f, 175f, 200f),
                _ => (138f, 150f, 200f, 225f),                               // back at the end of May, gone in August and September
            };
            float song = math.smoothstep(a, b, d) * (1f - math.smoothstep(c, e, d));
            if (v != NightVoice.WaterRail) return song;
            return math.max(song, local.Month > 3 && local.Month < 11 ? 0.15f : lat < 65 && seaM < 5000f ? 0.12f : 0f);   // it squeals all the year; in winter only the mild coast has any
        }

        /// <summary>The hours by the sun (0..1): the crakes and the nightjar in the dusk and the night, the warblers and the nightingale also in the early morning and some by day; the water rail by day too, and by night in spring.</summary>
        public static float Hours(NightVoice v, float sunDeg, int month) => v switch
        {
            NightVoice.Corncrake => math.lerp(1f, 0.1f, math.smoothstep(-1f, 5f, sunDeg)),
            NightVoice.SpottedCrake => 1f - math.smoothstep(-3f, 2f, sunDeg),
            NightVoice.WaterRail => sunDeg < -4f ? (month >= 3 && month <= 6 ? 1f : 0.15f) : math.lerp(1f, 0.6f, math.smoothstep(2f, 12f, sunDeg)),
            NightVoice.GrasshopperWarbler => math.lerp(1f, 0.15f, math.smoothstep(2f, 10f, sunDeg)),
            NightVoice.ThrushNightingale => math.lerp(1f, 0.1f, math.smoothstep(4f, 14f, sunDeg)),
            NightVoice.SedgeWarbler => sunDeg < -5f ? 0.5f : math.lerp(1f, 0.5f, math.smoothstep(5f, 15f, sunDeg)),
            _ => (1f - math.smoothstep(-2f, 1f, sunDeg)) * math.lerp(0.5f, 1f, math.smoothstep(-13f, -9f, sunDeg)),   // most at dusk and dawn
        };

        /// <summary>Whether it is in a bout of song, and the seconds that are left of it; <paramref name="share"/> (season, hours) makes the bouts fewer.</summary>
        public static bool Singing(NightVoice v, ulong seed, double seconds, float share, out float left)
        {
            left = 0f;
            var (bout, pause) = Bout(v);
            double round = 1.5 * bout + pause, at = seconds / round + BirdRules.Unit(seed);
            ulong h = BirdRules.Hash(seed, (ulong)(long)math.floor(at));
            if (BirdRules.Unit(h) >= share) return false;
            float length = bout * (0.5f + BirdRules.Unit(BirdRules.Hash(h, 1))), start = (float)(round - length) * BirdRules.Unit(BirdRules.Hash(h, 2)), t = (float)((at - math.floor(at)) * round);
            left = start + length - t;
            return t >= start && left > 0f;
        }
    }
}
