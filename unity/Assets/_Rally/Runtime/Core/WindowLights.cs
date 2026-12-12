using System;

namespace Rally.Core
{
    /// <summary>
    /// Lit house windows after dark (owner 2026-12-10: "when dark outside, windows in houses should light up"): the share of windows
    /// with the light on, by how dark it is (the scene's exposure, like the headlight beams) and the local hour (most in the
    /// evening, few in the small hours, some again before work). Each window of Rally/House is on when its own fixed hash is below
    /// the share, so a window stays on or off as the share changes and the street fills up and empties smoothly.
    /// </summary>
    public static class WindowLights
    {
        /// <summary>Exposure (EV) above which no window is lit (daylight) and below which the full share is lit (dark).</summary>
        public const float DayEv = 10.5f, DarkEv = 8f;

        // Share of windows lit by local hour (piecewise linear, wraps at 24).
        static readonly float[] Hours = { 0f, 1f, 3f, 5f, 6.5f, 8f, 12f, 15f, 17f, 20f, 22f, 23f, 24f };
        static readonly float[] Shares = { 0.22f, 0.12f, 0.06f, 0.10f, 0.35f, 0.25f, 0.15f, 0.30f, 0.50f, 0.60f, 0.50f, 0.35f, 0.22f };

        /// <summary>The share of windows lit at a local (Norwegian) time with the scene at this exposure: 0 by day.</summary>
        public static float Share(DateTime local, float exposureEv)
        {
            return Darkness(exposureEv) * ByHour((float)local.TimeOfDay.TotalHours);
        }

        /// <summary>How dark the scene is for lamps indoors, 0 (daylight, EV ≥ <see cref="DayEv"/>) … 1 (EV ≤ <see cref="DarkEv"/>), smooth;
        /// also the gate of the Christmas lights (<see cref="ChristmasSeason"/>).</summary>
        public static float Darkness(float exposureEv)
        {
            if (float.IsNaN(exposureEv)) return 0f;
            float t = Math.Clamp((DayEv - exposureEv) / (DayEv - DarkEv), 0f, 1f);
            return t * t * (3f - 2f * t);
        }

        public static float ByHour(float hour)
        {
            hour = ((hour % 24f) + 24f) % 24f;
            for (int i = 1; i < Hours.Length; i++)
                if (hour <= Hours[i]) return Shares[i - 1] + (Shares[i] - Shares[i - 1]) * (hour - Hours[i - 1]) / (Hours[i] - Hours[i - 1]);
            return Shares[0];
        }
    }
}
