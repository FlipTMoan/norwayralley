using Unity.Mathematics;

namespace Rally.Vehicle
{
    /// <summary>
    /// The tyres' screech (owner 2026-12-24: "When braking at high speed there should be screeching sounds", "Screeching when starting to lose control"): how loud, from a real car's
    /// recording (Resources/Tyres, two loops: braking and the limit in a bend). Hard braking begun over 60 km/h on bare asphalt screeches "until speed goes down or user releases
    /// brake button"; in a bend the tyres sing from just before the grip runs out, louder as the car lets go; locked rear wheels and, less, spinning ones screech too. Gravel, grass, snow
    /// and ice do not: there the rumble grows (CarAudio). Pure, so EditMode tests hear it (TyreSquealTests).
    /// </summary>
    public static class TyreSqueal
    {
        public const int Rate = 22050;
        /// <summary>Braking bites from this speed (m/s): 60 km/h.</summary>
        public const float BiteSpeed = 60f / 3.6f;

        /// <summary>Is the car in a braking that screeches: begun hard at speed (<paramref name="was"/>), over when the pedal is let up or the car is slow.</summary>
        public static bool Biting(bool was, float brake, float speed) => was ? brake > 0.35f && speed > 2.5f : brake > 0.6f && speed >= BiteSpeed;

        /// <summary>The braking loop, 0..1: full while <paramref name="biting"/>, fading as the car comes down from 35 to 10 km/h; and a car that slides far, on locked rears or spinning.</summary>
        public static float Braking(bool biting, bool handbrake, float limit, float spin, float speed)
        {
            float bite = biting ? math.smoothstep(2.8f, 9.7f, speed) : 0f;
            float locked = handbrake ? 0.8f * math.smoothstep(3f, 10f, speed) : 0f;
            float slide = 0.8f * math.smoothstep(1.1f, 2.1f, limit) * math.smoothstep(5f, 12f, speed);
            return math.max(math.max(bite, locked), math.max(slide, 0.5f * math.saturate((math.abs(spin) - 3f) / 8f)));
        }

        /// <summary>The bend's loop, 0..1, from <paramref name="limit"/> (CarState.TyreLimit; 1: the most grip): it starts a little before.</summary>
        public static float Limit(float limit, float speed) => 0.45f * math.smoothstep(0.8f, 1.05f, limit) * math.smoothstep(6f, 14f, speed);

        /// <summary>A loop of 16-bit samples as floats.</summary>
        public static float[] Samples(byte[] pcm)
        {
            var x = new float[pcm.Length / 2];
            for (int i = 0; i < x.Length; i++) x[i] = (short)(pcm[2 * i] | pcm[2 * i + 1] << 8) / 32768f;
            return x;
        }
    }
}
