using Unity.Mathematics;

namespace Rally.Vehicle
{
    /// <summary>
    /// The smooth stop after the finish line (owner 2026-12-22: "it should come to a smooth stop"): no throttle, a brake that comes on gently,
    /// stronger at high speed and eased off before standing still, never hard enough to select reverse. The player's own steering stays; the
    /// learner guide keeps the car on the road meanwhile (GameController.FinishCard.cs). Pure.
    /// </summary>
    public static class FinishStop
    {
        /// <summary>Standing (m/s), and the longest a stop may take (s; a slope, ice).</summary>
        public const float Still = 0.4f, MaxSeconds = 14f;

        public static float Brake(float speed, float seconds)
        {
            float b = 0.17f + 0.15f * math.saturate((speed - 25f) / 20f);
            return b * math.smoothstep(0f, 0.7f, seconds) * math.lerp(0.4f, 1f, math.saturate(speed / 4f));
        }

        public static CarInput Input(CarInput player, float speed, float seconds) => new CarInput { Steer = player.Steer, Brake = Brake(speed, seconds) };

        public static bool Done(float speed, float seconds) => speed < Still || seconds > MaxSeconds;
    }
}
