using Unity.Mathematics;

namespace Rally.Core
{
    /// <summary>
    /// How a plane sounds from the ground (owner 2026-12-26: "close planes ... make sound when engine is off"): loud under a take-off, a dull rumble from one passing high over, and from where the plane was when the sound left it.
    /// </summary>
    public static class AirSound
    {
        /// <summary>Nothing is heard from here on (m).</summary>
        public const float Reach = 14000f;
        /// <summary>The speed of sound (m/s) in the air between.</summary>
        public const float Speed = 330f;

        /// <summary>Loudness 0..1 at <paramref name="distance"/> m; <paramref name="power"/>: 1 a take-off, 0.5 a landing, 0.6 at cruise.</summary>
        public static float Level(float distance, float power)
            => distance >= Reach ? 0f : math.saturate(power * math.min(1f, math.pow(600f / math.max(distance, 1f), 0.95f))) * (1f - math.smoothstep(0.64f * Reach, Reach, distance));

        /// <summary>The high tones go with the way through the air.</summary>
        public static float Bright(float distance) => 1f - math.smoothstep(400f, 4000f, distance);

        /// <summary>Pitch by the speed toward the ear (m/s, + nearing), never past what sounds natural.</summary>
        public static float Pitch(float closing) => math.clamp(Speed / (Speed - math.clamp(closing, -250f, 160f)), 0.6f, 1.5f);

        /// <summary>When the sound heard now left a plane <paramref name="distance"/> m away (s ago).</summary>
        public static float Delay(float distance) => distance / Speed;
    }
}
