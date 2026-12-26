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
        public static float Seconds(OutsideKind kind, bool far) => kind == OutsideKind.Bell ? 2.5f : kind == OutsideKind.Train || kind == OutsideKind.Diesel ? (far ? 5.4f : 4.5f) : kind == OutsideKind.Jet ? (far ? 8.3f : 6.7f) : far ? 3.1f : 2.6f;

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
            double e = 0; foreach (var v in x) e += v * v;
            float g = 0.2f / math.max(1e-6f, (float)Math.Sqrt(e / n));
            for (int i = 0; i < n; i++) x[i] = math.clamp(x[i] * g, -1f, 1f);
            return x;
            static float K(float hz, int rate) => 1f - math.exp(-2f * math.PI * hz / rate);
        }
    }
}
