using System;
using Rally.Core;
using Unity.Mathematics;

namespace Rally.World
{
    /// <summary>When a species is heard: while it is about; also in the twilight and the light nights; at dusk and dawn only. The owls have rules of their own (OwlSong).</summary>
    public enum BirdHours : byte { Day, Early, Dusk }

    /// <summary>How a species is heard. Its sounds are Resources/Birdsong/&lt;species&gt;_song and _call (BirdChoir); a missing one is not played.</summary>
    public readonly struct BirdVoice
    {
        /// <summary>Heard no farther than this (m); 0: no voice.</summary>
        public readonly float Range;
        /// <summary>Seconds from one phrase to the next in full song.</summary>
        public readonly float Every;
        /// <summary>First and last month of song (0: it only calls).</summary>
        public readonly int From, To;
        public readonly BirdHours Hours;
        public BirdVoice(float range, float every, int from = 0, int to = 0, BirdHours hours = BirdHours.Day) { Range = range; Every = every; From = from; To = to; Hours = hours; }
        public bool Sings(int month) => month >= From && month <= To;
    }

    /// <summary>
    /// The birds' voices (owner 2026-12-25: "When engine is stopped ... one should hear the sounds of the birds near by"): who is heard, how far, when and how
    /// often, and the sounds' own small format. Pure, so the EditMode tests hear it (BirdSongTests); BirdChoir plays.
    /// </summary>
    public static class BirdSong
    {
        /// <summary>What most small birds carry (m).</summary>
        public const float Usual = 150f;

        /// <summary>A species' voice; Range 0 without one.</summary>
        public static BirdVoice Voice(BirdSpecies s) => s switch
        {
            BirdSpecies.Sparrow => new BirdVoice(110f, 7f, 3, 7),
            BirdSpecies.Tit => new BirdVoice(Usual, 9f, 2, 6),
            BirdSpecies.BlueTit => new BirdVoice(120f, 9f, 2, 6),
            BirdSpecies.WillowTit => new BirdVoice(120f, 10f, 3, 6),
            BirdSpecies.WillowWarbler => new BirdVoice(Usual, 9f, 5, 7, BirdHours.Early),
            BirdSpecies.Chaffinch => new BirdVoice(Usual, 9f, 4, 7),
            BirdSpecies.Brambling => new BirdVoice(Usual, 9f, 5, 7),
            BirdSpecies.Blackbird => new BirdVoice(200f, 9f, 3, 7, BirdHours.Early),
            BirdSpecies.SongThrush => new BirdVoice(250f, 9f, 4, 7, BirdHours.Early),
            BirdSpecies.Redwing => new BirdVoice(200f, 8f, 4, 7, BirdHours.Early),
            BirdSpecies.Fieldfare => new BirdVoice(Usual, 11f),
            BirdSpecies.RingOuzel => new BirdVoice(250f, 10f, 4, 6, BirdHours.Early),
            BirdSpecies.Robin => new BirdVoice(130f, 9f, 3, 7, BirdHours.Early),
            BirdSpecies.Wren => new BirdVoice(160f, 11f, 3, 7),
            BirdSpecies.Dunnock => new BirdVoice(110f, 10f, 4, 7),
            BirdSpecies.Goldcrest => new BirdVoice(70f, 9f, 3, 7),
            BirdSpecies.Wagtail => new BirdVoice(110f, 9f),
            BirdSpecies.MeadowPipit => new BirdVoice(130f, 12f, 4, 7),
            BirdSpecies.Wheatear => new BirdVoice(110f, 11f, 5, 6),
            BirdSpecies.Bluethroat => new BirdVoice(160f, 11f, 5, 7, BirdHours.Early),
            BirdSpecies.Redstart => new BirdVoice(130f, 9f, 5, 7, BirdHours.Early),
            BirdSpecies.PiedFlycatcher => new BirdVoice(130f, 8f, 5, 6),
            BirdSpecies.Blackcap => new BirdVoice(150f, 9f, 5, 7),
            BirdSpecies.Magpie => new BirdVoice(180f, 16f),
            BirdSpecies.HoodedCrow => new BirdVoice(300f, 15f),
            BirdSpecies.Raven => new BirdVoice(400f, 16f),
            BirdSpecies.Jackdaw => new BirdVoice(200f, 10f),
            BirdSpecies.Rook => new BirdVoice(250f, 10f),
            BirdSpecies.Jay => new BirdVoice(200f, 25f),
            BirdSpecies.WoodPigeon => new BirdVoice(220f, 14f, 3, 8),
            BirdSpecies.Pigeon => new BirdVoice(50f, 11f, 1, 12),
            BirdSpecies.Cuckoo => new BirdVoice(420f, 12f, 5, 6, BirdHours.Early),
            BirdSpecies.Skylark => new BirdVoice(200f, 11f, 3, 7),
            BirdSpecies.Swallow => new BirdVoice(100f, 7f, 5, 8),
            BirdSpecies.HouseMartin => new BirdVoice(90f, 8f),
            BirdSpecies.Swift => new BirdVoice(180f, 8f),
            BirdSpecies.Starling => new BirdVoice(110f, 11f, 3, 6),
            BirdSpecies.Yellowhammer => new BirdVoice(Usual, 10f, 3, 8),
            BirdSpecies.ReedBunting => new BirdVoice(100f, 9f, 4, 7),
            BirdSpecies.SnowBunting => new BirdVoice(130f, 9f, 5, 7),
            BirdSpecies.Bullfinch => new BirdVoice(80f, 12f),
            BirdSpecies.Greenfinch => new BirdVoice(130f, 10f, 3, 7),
            BirdSpecies.Siskin => new BirdVoice(110f, 9f, 3, 6),
            BirdSpecies.Redpoll => new BirdVoice(110f, 9f),
            BirdSpecies.Crossbill => new BirdVoice(150f, 10f),
            BirdSpecies.Waxwing => new BirdVoice(100f, 7f),
            BirdSpecies.Nuthatch => new BirdVoice(170f, 11f, 2, 5),
            BirdSpecies.CommonGull or BirdSpecies.BlackHeadedGull => new BirdVoice(280f, 11f),
            BirdSpecies.Gull or BirdSpecies.GreatBlackBackedGull or BirdSpecies.LesserBlackBackedGull => new BirdVoice(350f, 13f),
            BirdSpecies.Kittiwake => new BirdVoice(280f, 7f),
            BirdSpecies.ArcticTern or BirdSpecies.CommonTern => new BirdVoice(200f, 7f),
            BirdSpecies.Oystercatcher => new BirdVoice(300f, 12f),
            BirdSpecies.Curlew => new BirdVoice(380f, 14f, 4, 7, BirdHours.Early),
            BirdSpecies.Whimbrel => new BirdVoice(300f, 14f),
            BirdSpecies.Lapwing => new BirdVoice(220f, 10f),
            BirdSpecies.GoldenPlover => new BirdVoice(280f, 13f),
            BirdSpecies.Redshank => new BirdVoice(250f, 11f, 4, 7),
            BirdSpecies.CommonSandpiper => new BirdVoice(180f, 11f),
            BirdSpecies.Snipe => new BirdVoice(280f, 12f, 4, 7, BirdHours.Early),
            BirdSpecies.Woodcock => new BirdVoice(180f, 9f, 3, 7, BirdHours.Dusk),
            BirdSpecies.Mallard => new BirdVoice(180f, 14f),
            BirdSpecies.Eider => new BirdVoice(200f, 11f, 2, 6),
            BirdSpecies.LongTailedDuck => new BirdVoice(300f, 10f),
            BirdSpecies.GreylagGoose or BirdSpecies.CanadaGoose or BirdSpecies.PinkFootedGoose => new BirdVoice(350f, 9f),
            BirdSpecies.WhooperSwan => new BirdVoice(420f, 14f),
            BirdSpecies.Crane => new BirdVoice(480f, 18f),
            BirdSpecies.BlackThroatedDiver or BirdSpecies.RedThroatedDiver => new BirdVoice(480f, 20f, 4, 8, BirdHours.Early),
            BirdSpecies.BlackGrouse => new BirdVoice(420f, 15f, 3, 6, BirdHours.Early),
            BirdSpecies.Capercaillie => new BirdVoice(100f, 14f, 4, 5, BirdHours.Early),
            BirdSpecies.Ptarmigan or BirdSpecies.PtarmiganWhite => new BirdVoice(280f, 18f, 3, 6, BirdHours.Early),
            BirdSpecies.WhiteTailedEagle => new BirdVoice(450f, 35f),
            BirdSpecies.CommonBuzzard => new BirdVoice(350f, 25f),
            BirdSpecies.Osprey => new BirdVoice(280f, 25f),
            BirdSpecies.SpottedWoodpecker => new BirdVoice(250f, 14f, 2, 5),
            BirdSpecies.BlackWoodpecker => new BirdVoice(420f, 18f, 3, 5),
            BirdSpecies.GreyHeron => new BirdVoice(200f, 40f),
            _ => default,
        };

        /// <summary>Whether a planned group may be heard now. The woodcock has hours of its own (BirdRules.Activity is about being seen).</summary>
        public static bool Awake(BirdHours hours, in BirdGroup g, in BirdTime t) => hours switch
        {
            BirdHours.Dusk => t.SunDeg > -9f && t.SunDeg < 5f,
            BirdHours.Early => BirdRules.Out(g, t) || (t.SunDeg > -8f && t.SunDeg < 6f),
            _ => BirdRules.Out(g, t),
        };

        /// <summary>The share of its phrases a bird sings or calls (0..1): full song at dawn, less in the evening, least by day; outside the song's months it calls now and then.</summary>
        public static float Share(in BirdVoice v, in BirdTime t)
        {
            if (v.Hours == BirdHours.Dusk) return v.Sings(t.Local.Month) ? 0.8f : 0f;   // the woodcock's round
            if (v.From > 0 && !v.Sings(t.Local.Month)) return 0.2f;
            float low = 1f - math.smoothstep(6f, 25f, t.SunDeg);   // the low sun of the morning and the evening
            float share = math.lerp(0.4f, t.Local.Hour < 12 ? 1f : 0.7f, low);
            return v.From > 0 ? share : 0.6f * share;
        }

        /// <summary>Rain and wind keep the birds quiet (0..1): none in more than 2 mm/h or from 13 m/s.</summary>
        public static float Weather(float precipMmH, float windMs) => (1f - math.smoothstep(0.3f, 2f, precipMmH)) * (1f - math.smoothstep(6f, 13f, windMs));

        /// <summary>How well one hears out of the car (0..1): all with the engine off, little over an idling engine, nothing when driving or in a tunnel.</summary>
        public static float Ear(bool engineOff, float speed, bool tunnel)
            => tunnel ? 0f : engineOff ? 1f - math.smoothstep(4f, 12f, speed) : 0.18f * (1f - math.smoothstep(1f, 4f, speed));

        /// <summary>Loudness by distance: full beside the bird, nothing at the voice's range.</summary>
        public static float Gain(float distance, float range) { float k = math.saturate(1f - distance / range); return k * k; }

        /// <summary>
        /// Whether a bird begins a phrase between two moments of the scene clock: one chance in each stretch of <paramref name="every"/> seconds, at a moment and with
        /// an outcome that follow from its seed, so it does not hang on the frame rate and a friends room hears about the same.
        /// </summary>
        public static bool Begins(ulong seed, float every, float share, double from, double to)
        {
            every *= 0.85f + 0.3f * BirdRules.Unit(seed);
            double shift = every * (double)BirdRules.Unit(BirdRules.Hash(seed, 11));
            for (long k = (long)math.floor((from + shift) / every); k <= (long)math.floor((to + shift) / every); k++)
            {
                ulong h = BirdRules.Hash(seed, (ulong)k);
                double at = (k + 0.6 * BirdRules.Unit(h)) * every - shift;
                if (at > from && at <= to && BirdRules.Unit(BirdRules.Hash(h, 7)) < share) return true;
            }
            return false;
        }

        // --- the sounds' format (Tools/birdsong.py writes it): four bits a sample, so 45 species fit in 2 MB ------------------
        public const int Block = 64;
        /// <summary>The block predictors (in 64ths): none, a slow wave, and a tone at 14 pitches, which is what a bird's voice is.</summary>
        public static readonly int[] A1 = { 0, 60, 122, 120, 115, 108, 98, 86, 72, 56, 38, 19, 0, -19, -47, -72 }, A2 = { 0, 0, -60, -60, -60, -60, -60, -60, -60, -60, -60, -60, -60, -60, -60, -60 };

        /// <summary>The first byte is the rate (kHz: 22 or 11); then blocks of a head (shift, predictor) and 64 samples of 4 bits.</summary>
        public static float[] Decode(byte[] d, out int rate)
        {
            rate = d[0] == 11 ? 11025 : 22050;
            int blocks = (d.Length - 1) / (1 + Block / 2), p = 1, n = 0, x1 = 0, x2 = 0;
            var x = new float[blocks * Block];
            for (int b = 0; b < blocks; b++)
            {
                int head = d[p++], shift = head >> 4, a1 = A1[head & 15], a2 = A2[head & 15];
                for (int i = 0; i < Block; i++)
                {
                    int q = (i & 1) == 0 ? d[p] & 15 : d[p++] >> 4;
                    int v = math.clamp(((q << 28 >> 28) << shift) + ((a1 * x1 + a2 * x2) >> 6), -32768, 32767);
                    x2 = x1; x1 = v; x[n++] = v / 32768f;
                }
            }
            return x;
        }
    }
}
