using Unity.Mathematics;

namespace Rally.World
{
    /// <summary>
    /// One gust field for the trees and the verge plants (tasks/trees_verge_realism_20261210.md, phase 3): the wind of the
    /// weather (MET Norway's wind on LIVE, the season's climate otherwise) as a direction and a strength, and gusts as value
    /// noise fixed in UTM (64 m and 16 m cells, periodic like the verge noise) that drifts downwind at the wind's speed, so a
    /// gust rolls across a verge and then into the trees behind it. Pure; the shaders' twin is Foliage.hlsl RallyGust
    /// (global <c>_RallyWind</c> = (direction x, z, speed m/s, strength 0..1), set by GameController.Vegetation).
    /// </summary>
    public static class WindField
    {
        /// <summary>Plants' sway strength 0..1 from the wind speed: calm under 1 m/s, full at 12 m/s (a strong breeze).</summary>
        public static float Strength(float windMs) => float.IsNaN(windMs) ? 0.25f : math.saturate((windMs - 1f) / 11f) * 0.85f + 0.15f;

        /// <summary>Unit vector (x east, z north) the wind blows toward, from the meteorological "from" direction in degrees.</summary>
        public static float2 Toward(float fromDeg)
        {
            float a = math.radians((float.IsNaN(fromDeg) ? 225f : fromDeg) + 180f);
            return new float2(math.sin(a), math.cos(a));
        }

        /// <summary>
        /// Gust 0..1 at a noise-domain point q (UTM metres wrapped, VergeRules.NoiseCoord) at time t (s): the field moves with
        /// the wind (<paramref name="toward"/> × <paramref name="speed"/>).
        /// </summary>
        public static float Gust(float2 q, float t, float2 toward, float speed)
        {
            var p = q - toward * (speed * t);
            p -= math.floor(p / (float)VergeRules.NoisePeriod) * (float)VergeRules.NoisePeriod;
            return math.saturate(0.7f * VergeRules.VNoise(p, 64f) + 0.3f * VergeRules.VNoise(p, 16f));
        }

        /// <summary>The sway amplitude the shaders use (× the material's sway): 1.6 × strength × (0.4 + 1.2 × gust).</summary>
        public static float Amplitude(float strength, float gust) => 1.6f * strength * (0.4f + 1.2f * gust);
    }
}
