using System;
using Unity.Mathematics;

namespace Rally.Core
{
    /// <summary>What sounds outside the car.</summary>
    public enum OutsideKind : byte { Tyres, Jet, Train, Diesel, Bell }

    /// <summary>One thing that sounds this frame: where, how loud (0..1 at the ear), how bright (1 close by, 0 far off), its pitch.</summary>
    public struct OutsideVoice
    {
        /// <summary>The same thing keeps its number from frame to frame.</summary>
        public ulong Id;
        public OutsideKind Kind;
        public float3 At;
        public float Level, Bright, Pitch;
    }

    /// <summary>
    /// What is heard outside the car with its engine off (owner 2026-12-26: "The humm from passing cars should be heard when engine is off", "Make sure trains, close planes and waterfalls make sound when engine is
    /// off"). Cars (Traffic/PassBy), planes (Core/AirSound) and trains put their <see cref="OutsideVoice"/>s in one list; <see cref="OutsideChoir"/> plays the loudest. The birds (BirdChoir) and the waterfalls (CarAudio.FallRoar) have
    /// voices of their own. Rules and noise here, without the player.
    /// </summary>
    public static class OutsideSound
    {
        /// <summary>How well one hears out of the car (0..1): all with the engine off, a little over an idling engine, nothing over the car's own noise.</summary>
        public static float Ear(bool engineOff, float ownSpeed) => engineOff ? 1f - math.smoothstep(4f, 14f, ownSpeed) : 0.3f * (1f - math.smoothstep(1f, 6f, ownSpeed));

        /// <summary>The loops' lengths (s): a jet is heard for a minute, a short loop would beat like a helicopter.</summary>
        public static float Seconds(OutsideKind kind, bool far) => kind == OutsideKind.Tyres ? 65536f / 22050f : kind == OutsideKind.Jet ? (far ? 8.3f : 6.7f) : TrainNoise.Seconds(kind, far);

        /// <summary>Samples a second, no more than the highest tone needs (owner: "keep an eye on memory usage"): all loops together are under 2 MB.</summary>
        public static int Rate(OutsideKind kind, bool far) => far || kind == OutsideKind.Jet || kind == OutsideKind.Bell ? 11025 : 22050;

        /// <summary>
        /// The colour of a real car passing on asphalt: dB per third of an octave from 50 Hz, near and some 40 m on; the mean of two public domain (CC0) recordings, "PassingCar02" by Pingel and "CarPass" by ahill86
        /// (freesound.org/s/3180, /s/207118). A deep hum about 250 Hz and the tread about 1,000 Hz, a dip between. The sound itself is made here, so no recording is loaded or kept in memory.
        /// </summary>
        static readonly float[] TyreNear = { -35, -25, -13, -5, -3, -1, 0, 0, -2, -4, -5, -6, -4, -3, -6, -10, -14, -18, -22, -26, -31, -36, -40, -44 };
        static readonly float[] TyreFar = { -31, -21, -10, -9, -6, -4, -1, 0, -2, -6, -7, -7, -6, -4, -3, -7, -12, -16, -18, -21, -25, -30, -35, -40 };

        /// <summary>Noise of a given colour (<paramref name="db"/> per third of an octave from 50 Hz), <paramref name="n"/> samples (a power of two): made of whole waves, so the end runs into the start by itself. RMS 0.2.</summary>
        public static float[] Coloured(float[] db, int rate, int n, uint seed)
        {
            var re = new float[n]; var im = new float[n]; var rng = new Unity.Mathematics.Random(seed);
            for (int k = 1; k < n / 2; k++)
            {
                float band = 3f * math.log2(k * (float)rate / n / 50f), at = math.clamp(band, 0f, db.Length - 1.001f); int b = (int)at;
                float a = math.pow(10f, (math.lerp(db[b], db[b + 1], at - b) + math.min(0f, band) * 4f) / 20f), ph = rng.NextFloat(2f * math.PI);
                re[k] = re[n - k] = a * math.cos(ph); im[k] = a * math.sin(ph); im[n - k] = -im[k];
            }
            for (int i = 1, j = 0; i < n; i++)
            {
                int bit = n >> 1; for (; (j & bit) != 0; bit >>= 1) j ^= bit; j ^= bit;
                if (i < j) { (re[i], re[j]) = (re[j], re[i]); (im[i], im[j]) = (im[j], im[i]); }
            }
            for (int len = 2; len <= n; len <<= 1)
            {
                double step = 2.0 * Math.PI / len; int half = len / 2;
                for (int k = 0; k < half; k++)
                {
                    float c = (float)Math.Cos(step * k), s = (float)Math.Sin(step * k);
                    for (int i = k; i < n; i += len)
                    {
                        int j = i + half; float x = re[j] * c - im[j] * s, y = re[j] * s + im[j] * c;
                        re[j] = re[i] - x; im[j] = im[i] - y; re[i] += x; im[i] += y;
                    }
                }
            }
            return Even(re);
        }

        static float[] Even(float[] x)
        {
            double e = 0; foreach (var v in x) e += v * v;
            float g = 0.2f / math.max(1e-6f, (float)Math.Sqrt(e / x.Length));
            for (int i = 0; i < x.Length; i++) x[i] = math.clamp(x[i] * g, -1f, 1f);
            return x;
        }

        /// <summary>The loop of a kind, near or far, at <see cref="Rate"/>.</summary>
        public static float[] Loop(OutsideKind kind, bool far)
            => kind == OutsideKind.Tyres ? Coloured(far ? TyreFar : TyreNear, Rate(kind, far), far ? 32768 : 65536, far ? 12u : 11u) : Noise(kind, Rate(kind, far), Seconds(kind, far), far, far ? 12u : 11u);

        /// <summary>The noise of a kind, a loop of <paramref name="seconds"/> s at RMS 0.2; <paramref name="far"/>: without the high tones. The loop's end runs into its start.</summary>
        public static float[] Noise(OutsideKind kind, int rate, float seconds, bool far, uint seed = 11)
        {
            if (kind >= OutsideKind.Train) return TrainNoise.Samples(kind, rate, seconds, far, seed);
            int n = (int)(rate * seconds), fade = rate / 3;
            var rng = new Unity.Mathematics.Random(seed + 100u * (uint)kind);
            var y = new float[n + fade];
            bool jet = kind == OutsideKind.Jet;
            float rumbleHz = jet ? 110f : 180f, bodyHz = jet ? 420f : 700f, topHz = jet ? 1800f : 1400f, footHz = jet ? 500f : 600f;
            float a1 = K(rumbleHz, rate), a2 = K(bodyHz, rate), hi = K(topHz, rate), lo = K(footHz, rate), slow = K(jet ? 0.7f : 5f, rate), r1 = 0, r2 = 0, b1 = 0, b2 = 0, h1 = 0, h2 = 0, l1 = 0, s1 = 0;
            for (int i = -rate / 2; i < y.Length; i++)
            {
                float w = rng.NextFloat(-1f, 1f);
                r1 += a1 * (w - r1); r2 += a1 * (r1 - r2);
                b1 += a2 * (w - b1); b2 += a2 * (b1 - b2);
                h1 += hi * (w - h1); h2 += hi * (h1 - h2); l1 += lo * (h2 - l1);
                s1 += slow * (rng.NextFloat(-1f, 1f) - s1);
                if (i < 0) continue;
                float swell = 1f + math.clamp(s1 * (jet ? 40f : 0f), -0.3f, 0.3f);   // a jet's thunder rolls
                y[i] = swell * (far ? 3.2f * r2 + (jet ? 1.1f : 0.9f) * b2 : (jet ? 2.6f : 1.8f) * r2 + (jet ? 1.6f : 1f) * b2 + (jet ? 0.8f : 1.7f) * (h2 - l1));
            }
            var x = new float[n];
            for (int i = 0; i < n; i++) { float t = i < fade ? (float)i / fade : 1f; x[i] = i < fade ? y[i] * math.sqrt(t) + y[n + i] * math.sqrt(1f - t) : y[i]; }
            return Even(x);
            static float K(float hz, int rate) => 1f - math.exp(-2f * math.PI * hz / rate);
        }
    }
}
