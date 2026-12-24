using Rally.Core;
using Unity.Mathematics;

namespace Rally.Vehicle
{
    /// <summary>
    /// The tyres' squeal (owner 2026-12-24: "When braking at high speed there should be screeching sounds"): how loud, and a loop of it. Hard braking from speed on bare asphalt
    /// screeches, down to about 30 km/h; the tyres start to sing when the car is about to lose its grip in a bend ("Screeching when starting to lose control"), louder as it lets go;
    /// so do locked rear wheels and, less, spinning wheels. Gravel, grass, snow and ice do not: there the rumble grows (CarAudio).
    /// Pure, so EditMode tests hear it (TyreSquealTests).
    /// </summary>
    public static class TyreSqueal
    {
        /// <summary>The loop's length (s) and its first tone (Hz).</summary>
        public const float LoopS = 2f, ToneHz = 860f;

        /// <summary>0..1. <paramref name="brake"/>: the pedal that slows the car, 0..1; <paramref name="limit"/>: CarState.TyreLimit (1: the most grip); <paramref name="speed"/>, <paramref name="spin"/>: m/s (wheelspin over the ground).</summary>
        public static float Level(float brake, bool handbrake, float limit, float spin, float speed, bool bareAsphalt, bool grounded)
        {
            if (!bareAsphalt || !grounded) return 0f;
            float braking = math.smoothstep(0.45f, 0.85f, brake) * math.smoothstep(8f, 24f, speed);
            float locked = handbrake ? 0.8f * math.smoothstep(3f, 12f, speed) : 0f;
            float slide = (0.35f * math.smoothstep(0.8f, 1.05f, limit) + 0.55f * math.smoothstep(1f, 2.2f, limit)) * math.smoothstep(6f, 14f, speed);
            float wheelspin = 0.5f * math.saturate((math.abs(spin) - 3f) / 8f);
            return math.max(math.max(braking, locked), math.max(slide, wheelspin));
        }

        /// <summary>The loop's pitch: a little higher the faster and the harder.</summary>
        public static float Pitch(float speed, float level) => 0.88f + 0.16f * math.saturate(speed / 45f) + 0.08f * level;

        /// <summary>
        /// The screech, seamless: two tyres a little apart, each a rough tone with its overtones whose pitch wanders (sines that fit the loop a whole number of times), and hiss
        /// from <paramref name="noise"/>.
        /// </summary>
        public static float[] Loop(int rate, float[] noise)
        {
            int n = (int)(rate * LoopS);
            var x = new float[n];
            const float Two = 2f * math.PI;
            for (int tyre = 0; tyre < 2; tyre++)
            {
                float hz = math.round(ToneHz * (tyre == 0 ? 1f : 1.19f) * LoopS) / LoopS;   // whole cycles in the loop
                for (int i = 0; i < n; i++)
                {
                    float u = (float)i / n;
                    float wander = 1.6f * math.sin(Two * (3 * u + 0.1f * tyre)) + 1.1f * math.sin(Two * (7 * u + 0.37f)) + 0.6f * math.sin(Two * (17 * u + 0.7f * tyre)) + 0.25f * math.sin(Two * 53 * u);
                    float p = Two * hz * LoopS * u + 4f * wander;
                    float rough = 0.72f + 0.28f * math.sin(Two * ((tyre == 0 ? 41 : 57) * u) + 1.5f * math.sin(Two * 5 * u));
                    x[i] += rough * (0.55f * math.sin(p) + 0.3f * math.sin(2f * p + 0.6f) + 0.18f * math.sin(3f * p + 1.1f) + 0.08f * math.sin(4f * p)) * (tyre == 0 ? 0.55f : 0.4f);
                }
            }
            for (int i = 0; i < n; i++) x[i] = math.clamp(x[i] + 0.22f * (noise[i % noise.Length] - noise[(i + noise.Length - 1) % noise.Length]), -1f, 1f);
            return x;
        }
    }
}
