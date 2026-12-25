using System;
using Unity.Mathematics;

namespace Rally.World
{
    /// <summary>
    /// Owls hooting (owner 2026-12-25: "early spring owl hooting based on realistic locations on clear quiet nights"): which owl may sing where, when and how often.
    /// Regions and vole years are the seen owls' (BirdRules.OwlRegion, RodentYear); habitat, song time and how far they carry after Store norske leksikon (snl.no: kattugle,
    /// perleugle, spurveugle, hubro, hornugle, lappugle, slagugle). Never from finds or nests: a singing owl's place is drawn from the seed of its square kilometre and the night,
    /// anywhere the habitat fits, so it says nothing of where real ones breed. Rare: most squares are silent. Pure, for the tests and a friends room.
    /// </summary>
    public static class OwlSong
    {
        /// <summary>The owls that hoot. The hawk owl has no recording; the snowy and the short-eared owl are hardly heard.</summary>
        public static readonly BirdSpecies[] Kinds = { BirdSpecies.TawnyOwl, BirdSpecies.TengmalmsOwl, BirdSpecies.PygmyOwl, BirdSpecies.EagleOwl, BirdSpecies.LongEaredOwl, BirdSpecies.GreatGreyOwl, BirdSpecies.UralOwl };
        /// <summary>A square an owl may sing in (m), and how far off any is heard (m).</summary>
        public const float Cell = 1024f, Farthest = 2200f;
        /// <summary>No square has a greater chance than this.</summary>
        public const float MostChance = 0.12f;
        /// <summary>It sings for a stretch of this long (s), or is silent for one.</summary>
        public const float Bout = 420f;

        /// <summary>Heard to (m): the Tengmalm's owl 2-3 km on a still night, the Ural owl about 2 km, the long-eared and the great grey a few hundred metres (snl.no).</summary>
        public static float Range(BirdSpecies o) => o switch { BirdSpecies.TengmalmsOwl => Farthest, BirdSpecies.EagleOwl or BirdSpecies.UralOwl => 2000f, BirdSpecies.TawnyOwl => 1500f, BirdSpecies.PygmyOwl => 900f, _ => 500f };

        /// <summary>Seconds between its phrases.</summary>
        public static float Every(BirdSpecies o) => o switch { BirdSpecies.TawnyOwl => 24f, BirdSpecies.TengmalmsOwl => 14f, BirdSpecies.PygmyOwl => 18f, BirdSpecies.EagleOwl => 16f, BirdSpecies.LongEaredOwl => 15f, BirdSpecies.UralOwl => 35f, _ => 30f };

        /// <summary>
        /// The chance that one of the kind holds a square kilometre like this and sings this night, in its best weeks (0..<see cref="MostChance"/>).
        /// <paramref name="conifer"/>: the stand is spruce or pine; <paramref name="fields"/>: fields within a few hundred metres.
        /// </summary>
        public static float Chance(BirdSpecies o, in BirdSite s, bool conifer, bool fields, int year)
        {
            float below = s.TreeLineM - s.GroundM;
            bool woods = s.Forest >= 0.35f && conifer && below > 30f, wild = woods && s.HousesAround < 3;
            float land = s.Water ? 0f : o switch
            {
                // old deciduous and mixed woods, parks, gardens and farms in the lowlands
                BirdSpecies.TawnyOwl => s.GroundM > 400f || below < 200f ? 0f : s.Forest >= 0.2f && !conifer ? 0.09f : s.Forest >= 0.08f && (s.HousesAround >= 3 || fields) ? 0.05f : 0f,
                BirdSpecies.TengmalmsOwl => wild && s.GroundM > 100f ? 0.05f : 0f,
                BirdSpecies.PygmyOwl => woods && s.HousesAround < 8 ? 0.1f : 0f,
                BirdSpecies.EagleOwl => s.HousesAround > 0 ? 0f : 0.05f * BirdRules.EagleOwlGround(s.SeaM, s.GroundM, s.TreeLineM, s.SteepM, s.DropM),
                BirdSpecies.LongEaredOwl => fields && s.Forest >= 0.1f && s.GroundM < 350f && s.HousesAround < 25 ? 0.12f : 0f,   // farmland with groves
                BirdSpecies.GreatGreyOwl => wild ? 0.08f : 0f,
                BirdSpecies.UralOwl => wild ? 0.015f : 0f,   // a few birds
                _ => 0f,
            };
            return land <= 0f ? 0f : land * BirdRules.OwlRegion(o, s.Lat, s.Lon, s.SeaM) * BirdRules.RodentYear(o, s.Lat, year);
        }

        /// <summary>How much of its song the time of year brings (0..1): early spring, two or three weeks later in the far north; the tawny owl sings a little in autumn too.</summary>
        public static float Season(BirdSpecies o, double lat, DateTime local)
        {
            float d = local.DayOfYear - 2f * math.clamp((float)lat - 60f, 0f, 10f);
            var (a, b, c, e) = o switch
            {
                BirdSpecies.TengmalmsOwl => (25f, 45f, 100f, 122f),   // late January to April
                BirdSpecies.TawnyOwl => (25f, 48f, 100f, 125f),      // most from the second half of February
                BirdSpecies.PygmyOwl => (46f, 66f, 108f, 125f),      // March and April
                BirdSpecies.EagleOwl => (30f, 45f, 95f, 115f),       // February to mid April
                BirdSpecies.LongEaredOwl => (60f, 75f, 110f, 125f),  // back in March
                _ => (55f, 70f, 105f, 122f),
            };
            return o == BirdSpecies.TawnyOwl && (local.Month == 9 || local.Month == 10) ? 0.35f : math.smoothstep(a, b, d) * (1f - math.smoothstep(c, e, d));
        }

        /// <summary>The hours by the sun (0..1): the pygmy owl at dusk and dawn, the eagle owl a little deeper into them, the others in the dark.</summary>
        public static float Hours(BirdSpecies o, float sunDeg) => o switch
        {
            BirdSpecies.PygmyOwl => math.smoothstep(-9f, -7f, sunDeg) * (1f - math.smoothstep(0f, 2f, sunDeg)),
            BirdSpecies.EagleOwl => math.smoothstep(-16f, -12f, sunDeg) * (1f - math.smoothstep(-3f, -1f, sunDeg)),
            _ => 1f - math.smoothstep(-8f, -5f, sunDeg),
        };

        /// <summary>A clear, still night (0..1): few clouds, nothing falling, no fog, wind to about 3 m/s.</summary>
        public static float Calm(float cloud, float precipMmH, float fog, float windMs)
            => precipMmH > 0.05f || fog > 0.5f ? 0f : (1f - math.smoothstep(0.35f, 0.6f, BirdSong.Known(cloud))) * (1f - math.smoothstep(3f, 4.5f, BirdSong.Known(windMs)));

        /// <summary>Loudness by distance: on a still night it falls more slowly than by day, so an owl a kilometre and a half off is soft but heard (in the web build it was some 25 dB under the birds of a morning).</summary>
        public static float Gain(float distance, float range) => 0.6f * math.saturate(1f - distance / range);

        /// <summary>Whether it is in one of its singing stretches; <paramref name="share"/> (season, hours, weather) makes them fewer.</summary>
        public static bool Singing(ulong seed, double seconds, float share)
        {
            if (share <= 0.02f) return false;
            long slot = (long)math.floor(seconds / Bout + BirdRules.Unit(seed));
            return BirdRules.Unit(BirdRules.Hash(seed, (ulong)slot)) < 0.55f * share;
        }
    }
}
