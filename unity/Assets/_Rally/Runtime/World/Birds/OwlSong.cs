using System;
using Unity.Mathematics;

namespace Rally.World
{
    /// <summary>The owls heard in the early spring.</summary>
    public enum Owl : byte { Tawny, Tengmalm, Pygmy, Eagle, LongEared, GreatGrey, Ural }

    /// <summary>A place as an owl sees it (BirdLayer.Owls, from the map the game has).</summary>
    public struct OwlSite
    {
        public double Lat, Lon;
        public float GroundM, TreeLineM, SeaM, Forest;
        /// <summary>The stand is spruce or pine; fields within a few hundred metres.</summary>
        public bool Conifer, Fields;
        public int Houses;
        /// <summary>Highest minus lowest ground within some 120 m.</summary>
        public float Steep;
    }

    /// <summary>
    /// Owls hooting (owner 2026-12-25: "early spring owl hooting based on realistic locations on clear quiet nights"): which owl may sing where, when and how often.
    /// Region, height and habitat after Store norske leksikon (snl.no: kattugle, perleugle, spurveugle, hubro, hornugle, lappugle, slagugle). Never from finds or nests: a
    /// singing owl's place is drawn from the seed of its square kilometre and the night, anywhere the habitat fits, so it says nothing of where real ones breed. Rare: most
    /// squares are silent. Pure, for the tests and a friends room.
    /// </summary>
    public static class OwlSong
    {
        public const int Count = 7;
        /// <summary>A square an owl may sing in (m), and how far off any is heard (m).</summary>
        public const float Cell = 1024f, Farthest = 2200f;
        /// <summary>No square has a greater chance than this.</summary>
        public const float MostChance = 0.2f;
        /// <summary>It sings for a stretch of this long (s), or is silent for one.</summary>
        public const float Bout = 420f;

        /// <summary>Heard to (m): the Tengmalm's owl 2-3 km on a still night, the Ural owl about 2 km, the long-eared and the great grey a few hundred metres (snl.no).</summary>
        public static float Range(Owl o) => o switch { Owl.Tengmalm => Farthest, Owl.Eagle or Owl.Ural => 2000f, Owl.Tawny => 1500f, Owl.Pygmy => 900f, _ => 500f };

        /// <summary>Seconds between its phrases.</summary>
        public static float Every(Owl o) => o switch { Owl.Tawny => 24f, Owl.Tengmalm => 14f, Owl.Pygmy => 18f, Owl.Eagle => 16f, Owl.LongEared => 15f, Owl.Ural => 35f, _ => 30f };

        /// <summary>The share of its best numbers an owl has in a part of the country (0..1); 0 where it does not live.</summary>
        public static float Region(Owl o, double lat, double lon)
        {
            float inland = lon < 7.5 && lat < 62.5 ? 0.2f : lat < 65 ? 1f : 0.3f;   // the conifer forest's owls: most in the east and in Trøndelag, few in the west, scattered in the north
            return o switch
            {
                Owl.Tawny => lat < 64.8 ? 1f : 0f,   // to the north of Trøndelag
                Owl.Tengmalm or Owl.Pygmy => inland,
                Owl.Eagle => lat > 58.3 && lat < 66.6 && lon < (lat < 59 ? 6.5 : 5.0 + (lat - 59.0) * 1.15) ? 1f : 0f,   // the coast from Rogaland to Helgeland
                Owl.LongEared => lat < 64.5 ? 1f : 0f,
                Owl.GreatGrey => lat > 60.2 && lat < 62.4 && lon > 10.8 ? 1f : 0f,   // the forests of Hedmark
                Owl.Ural => lat > 60.2 && lat < 62.4 && lon > 11.6 ? 1f : 0f,   // only along the border in the east of Hedmark
                _ => 0f,
            };
        }

        /// <summary>The chance that one of the kind holds a square kilometre like this and sings this night, in its best weeks (0..<see cref="MostChance"/>).</summary>
        public static float Chance(Owl o, in OwlSite s)
        {
            float below = s.TreeLineM - s.GroundM;
            bool woods = s.Forest >= 0.35f && s.Conifer && below > 30f, wild = woods && s.Houses < 3;
            return Region(o, s.Lat, s.Lon) * o switch
            {
                // old deciduous and mixed woods, parks, gardens and farms in the lowlands
                Owl.Tawny => s.GroundM > 400f || below < 200f ? 0f : s.Forest >= 0.2f && !s.Conifer ? 0.16f : s.Forest >= 0.08f && (s.Houses >= 3 || s.Fields) ? 0.1f : 0f,
                Owl.Tengmalm => wild && s.SeaM > 2500f && s.GroundM > 100f ? 0.09f : 0f,
                Owl.Pygmy => woods && s.Houses < 8 ? 0.14f : 0f,
                Owl.Eagle => s.SeaM < 1000f && s.Steep >= 35f && s.Forest < 0.4f && s.Houses == 0 ? 0.05f : 0f,   // open cliffs by the sea
                Owl.LongEared => s.Fields && s.Forest >= 0.1f && s.GroundM < 350f && s.Houses < 25 ? 0.12f : 0f,   // farmland with groves
                Owl.GreatGrey => wild && s.GroundM > 200f ? 0.08f : 0f,
                Owl.Ural => wild && s.GroundM > 200f ? 0.015f : 0f,   // a few birds
                _ => 0f,
            };
        }

        /// <summary>How much of its song the time of year brings (0..1): early spring, two or three weeks later in the far north; the tawny owl sings a little in autumn too.</summary>
        public static float Season(Owl o, double lat, DateTime local)
        {
            float d = local.DayOfYear - 2f * math.clamp((float)lat - 60f, 0f, 10f);
            var (a, b, c, e) = o switch
            {
                Owl.Tengmalm => (25f, 45f, 100f, 122f),   // late January to April
                Owl.Tawny => (25f, 48f, 100f, 125f),      // most from the second half of February
                Owl.Pygmy => (46f, 66f, 108f, 125f),      // March and April
                Owl.Eagle => (30f, 45f, 95f, 115f),       // February to mid April
                Owl.LongEared => (60f, 75f, 110f, 125f),  // back in March
                _ => (55f, 70f, 105f, 122f),
            };
            return o == Owl.Tawny && (local.Month == 9 || local.Month == 10) ? 0.35f : math.smoothstep(a, b, d) * (1f - math.smoothstep(c, e, d));
        }

        /// <summary>The hours by the sun (0..1): the pygmy owl at dusk and dawn, the eagle owl a little deeper into them, the others in the dark.</summary>
        public static float Hours(Owl o, float sunDeg) => o switch
        {
            Owl.Pygmy => math.smoothstep(-9f, -7f, sunDeg) * (1f - math.smoothstep(0f, 2f, sunDeg)),
            Owl.Eagle => math.smoothstep(-16f, -12f, sunDeg) * (1f - math.smoothstep(-3f, -1f, sunDeg)),
            _ => 1f - math.smoothstep(-8f, -5f, sunDeg),
        };

        /// <summary>A clear, still night (0..1): few clouds, nothing falling, no fog, wind to about 3 m/s.</summary>
        public static float Calm(float cloud, float precipMmH, float fog, float windMs)
            => precipMmH > 0.05f || fog > 0.5f ? 0f : (1f - math.smoothstep(0.35f, 0.6f, cloud)) * (1f - math.smoothstep(3f, 4.5f, windMs));

        /// <summary>Whether it is in one of its singing stretches; <paramref name="share"/> (season, hours, weather) makes them fewer.</summary>
        public static bool Singing(ulong seed, double seconds, float share)
        {
            if (share <= 0.02f) return false;
            long slot = (long)math.floor(seconds / Bout + BirdRules.Unit(seed));
            return BirdRules.Unit(BirdRules.Hash(seed, (ulong)slot)) < 0.55f * share;
        }
    }
}
