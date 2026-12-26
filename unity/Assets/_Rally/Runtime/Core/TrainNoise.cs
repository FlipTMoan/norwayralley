using System;
using Unity.Mathematics;

namespace Rally.Core
{
    /// <summary>
    /// The noise of trains and of a level crossing's bell, made in code (OutsideSound.Noise asks here). An electric set: the roar of steel on steel round 800 Hz over a low rumble, hiss, a
    /// faint song of the rail, a slow swell as bogie after bogie goes by. A diesel engine with coaches: its engine's deep beat, the same roll softer, and two double thuds over a rail
    /// joint now and then. Loops at pitch 1 = 80 km/h; far off only the low tones are left.
    /// </summary>
    public static class TrainNoise
    {
        /// <summary>The loops' lengths (s), short for the memory's sake: whole bogies' swells, three joints, two strokes of the bell (one from afar).</summary>
        public static float Seconds(OutsideKind kind, bool far) => kind == OutsideKind.Bell ? (far ? 0.625f : 1.25f) : kind == OutsideKind.Diesel ? 2.7f : far ? 3.25f : 3.6f;

        public static float[] Samples(OutsideKind kind, int rate, float seconds, bool far, uint seed)
        {
            int n = (int)(rate * seconds), fade = rate / 3; var y = new float[n + fade]; var rng = new Unity.Mathematics.Random(seed + 977u * (uint)kind);
            float K(float hz) => 1f - math.exp(-2f * math.PI * hz / rate);
            // a whole number of turns in the loop: no seam
            float Turn(float hz) => 2f * math.PI * math.round(hz * seconds) / n;
            if (kind == OutsideKind.Bell)
            {
                int stroke = n / math.max(1, (int)math.round(seconds * 1.6f));
                for (int i = 0; i < y.Length; i++) { float t = (i % stroke) / (float)rate; y[i] = math.exp(-t * 7f) * (math.sin(2 * math.PI * 1180f * t) + 0.6f * math.exp(-t * 5f) * math.sin(2 * math.PI * 2010f * t) + (far ? 0f : 0.4f * math.exp(-t * 9f) * math.sin(2 * math.PI * 2790f * t))); }
                return Level(y, n, rate, 0);
            }
            bool diesel = kind == OutsideKind.Diesel;
            float r1 = 0, r2 = 0, b1 = 0, b2 = 0, l1 = 0, h1 = 0, h2 = 0, hl = 0, s1 = 0; float kr = K(diesel ? 95f : 140f), kb = K(far ? 420f : 1150f), kl = K(far ? 120f : 380f), kh = K(4200f), khl = K(1900f), ks = K(2.2f);
            // the rail's song: two narrow tones out of the noise
            var tone = new float4(0); float2 f = new float2(1130f, 1710f), damp = math.exp(-math.PI * 9f / rate * new float2(1f, 1.3f)), c = 2f * damp * math.cos(2f * math.PI * f / rate), d2 = damp * damp;
            float bogies = Turn(1.55f), engine = Turn(15f);
            for (int i = -rate / 2; i < y.Length; i++)
            {
                float w = rng.NextFloat(-1f, 1f);
                r1 += kr * (w - r1); r2 += kr * (r1 - r2); b1 += kb * (w - b1); b2 += kb * (b1 - b2); l1 += kl * (b2 - l1); h1 += kh * (w - h1); h2 += kh * (h1 - h2); hl += khl * (h2 - hl); s1 += ks * (rng.NextFloat(-1f, 1f) - s1);
                var now = c * tone.xy - d2 * tone.zw + w * 0.012f; tone = new float4(now, tone.xy);
                if (i < 0) continue;
                float pass = math.sin(bogies * i), swell = 1f + (diesel ? 0.12f : 0.2f) * pass * math.abs(pass) + math.clamp(s1 * 9f, -0.12f, 0.12f);
                float roll = far ? 3.4f * r2 + 1.5f * (b2 - l1) : 1.5f * r2 + 3.1f * (b2 - l1) + 0.75f * (h2 - hl) + 0.07f * (now.x + 0.7f * now.y);
                float v = swell * (diesel ? 0.55f : 1f) * roll;
                if (diesel)
                {
                    float p = engine * i, beat = 0.75f + 0.25f * math.sin(p);
                    v += beat * (0.17f * math.sin(4f * p) + 0.11f * math.sin(8f * p + 0.6f) + (far ? 0f : 0.05f * math.sin(16f * p + 1.1f)) + 0.05f * math.sin(3f * p + 2f)) + 1.3f * r2 * (0.6f + 0.4f * math.sin(2f * p));
                    // two axles over a joint, and the next bogie's two: every 0.9 s
                    float t = i / (float)rate % (seconds / math.round(seconds / 0.9f)); float hit = 0f;
                    for (int k = 0; k < 4; k++) { float u = t - (0.05f + (k & 1) * 0.105f + (k >> 1) * 0.31f); if (u > 0f && u < 0.16f) hit += math.exp(-u * 46f) * math.sin(2f * math.PI * 84f * u) * ((k & 1) == 0 ? 1f : 0.8f); }
                    v += (far ? 0.16f : 0.34f) * hit;
                }
                y[i] = v;
            }
            return Level(y, n, rate, fade);
        }

        /// <summary>The first n samples, their start mixed with what follows their end, at RMS 0.2.</summary>
        static float[] Level(float[] y, int n, int rate, int fade)
        {
            var x = new float[n]; for (int i = 0; i < n; i++) { float t = i < fade ? (float)i / fade : 1f; x[i] = i < fade ? y[i] * math.sqrt(t) + y[n + i] * math.sqrt(1f - t) : y[i]; }
            double e = 0; foreach (var v in x) e += v * v; float g = 0.2f / math.max(1e-6f, (float)Math.Sqrt(e / n));
            for (int i = 0; i < n; i++) x[i] = math.clamp(x[i] * g, -1f, 1f); return x;
        }
    }
}
