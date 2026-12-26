using Unity.Mathematics;

namespace Rally.Core
{
    /// <summary>
    /// How something that passes is heard (owner 2026-12-26: "The humm from passing cars should be heard when engine is off"): one rule for trains and cars. Loud by speed and
    /// distance, duller with distance (the air and the ground take the high tones first), whole with our engine off and faint beside it when it runs, nothing from outside in a tunnel.
    /// No filter component is used: a browser has none, so a sound is kept in a bright and a dull take and faded from one to the other (<see cref="Dull"/>). Pure.
    /// </summary>
    public static class PassingSound
    {
        /// <summary>What is left of it beside our own running engine.</summary>
        public const float EngineOn = 0.35f;

        public static float Ear(bool engineOff, bool inTunnel) => inTunnel ? 0f : engineOff ? 1f : EngineOn;

        /// <summary>0..1 at a distance (m, from its nearest part) and speed (m/s): 1 at <paramref name="loudSpeed"/> and more, half the loudness at <paramref name="near"/> m.</summary>
        public static float Level(float distance, float speed, float near, float loudSpeed)
            => speed < 0.3f ? 0f : math.pow(math.saturate(speed / loudSpeed), 0.8f) / (1f + math.pow(math.max(0f, distance - 6f) / near, 1.6f));

        /// <summary>The dull take's share: none close by, all of it from about 250 m.</summary>
        public static float Dull(float distance) => math.smoothstep(15f, 250f, distance);

        /// <summary>Pitch by how fast it comes nearer (m/s).</summary>
        public static float Doppler(float closing) => 1f + math.clamp(closing, -70f, 70f) / 343f;
    }
}
