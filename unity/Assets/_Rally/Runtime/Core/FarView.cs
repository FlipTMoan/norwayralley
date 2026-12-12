using System;

namespace Rally.Core
{
    /// <summary>
    /// The air once the far terrain (World/FarTerrain) draws the mountains past the streamed world (tasks/plan_20261211_far_horizon.md).
    /// The style's exp² fog (0.00035) left 2 % of a colour at 5.65 km and nothing at 30 km, which hid every mountain past the
    /// 4 km clipmap: clear air is thinned to an aerial perspective, while weather (fog, low cloud) keeps the style's density. Pure.
    /// </summary>
    public static class FarView
    {
        /// <summary>
        /// exp² density of clear air: 6 % fog at 10 km, 22 % at 20 km, 51 % at 34 km (Rondane from Venabygdsfjellet), 89 % at 60 km;
        /// 2 % of a colour left at 79 km (√ln 50 / density).
        /// </summary>
        public const float ClearAirDensity = 2.5e-5f;

        /// <summary>Set by World/FarTerrain while it draws (the bundle has far tiles); SkyAndTime then fogs for clear air.</summary>
        public static bool Active;

        /// <summary>Debug: <c>&amp;farview=0</c> in the link turns the far terrain and the clear air off (A/B in one build).</summary>
        public static bool OffByQuery(string query)
        {
            if (string.IsNullOrEmpty(query)) return false;
            foreach (var part in query.TrimStart('?').Split('&'))
                if (part == "farview=0" || part == "farview=off") return true;
            return false;
        }

        /// <summary>
        /// URP exp² fog density for the style's density and the weather's scale (SceneLook.FogDensityScale: 1 clear, up to 3 in
        /// fog). Without far terrain it is the old <c>style × scale</c> (the world ends at ~6 km and the fog hides that). With it,
        /// clear air (<see cref="ClearAirDensity"/>) and the weather's haze, <c>style × scale × min(1, (scale − 1) / 2)</c>, add as
        /// exp² media do (√ of the sum of squares): full fog (scale 3) is the old density exactly, overcast low cloud (1.25)
        /// fogs 34 km out, a few low clouds (1.075) barely change clear air.
        /// </summary>
        /// <remarks>
        /// With <paramref name="aerial"/> (the Hillaire aerial perspective draws, Presentation/AtmospherePass, tasks/plan_20261212_sky.md)
        /// the clear air is the atmosphere's: the URP fog keeps only the weather's haze (0 on a clear day).
        /// </remarks>
        public static float FogDensity(float style, float weatherScale, bool farTerrain, bool aerial = false)
        {
            if (!farTerrain) return style * weatherScale;
            float haze = style * weatherScale * Math.Min(1f, Math.Max(0f, (weatherScale - 1f) * 0.5f));
            if (aerial) return haze;
            return (float)Math.Sqrt(ClearAirDensity * ClearAirDensity + haze * haze);
        }

        /// <summary>Share of a colour fogged at <paramref name="distance"/> metres by exp² fog of <paramref name="density"/>.</summary>
        public static float Fogged(float density, float distance) => 1f - (float)Math.Exp(-(density * distance) * (density * distance));
    }
}
