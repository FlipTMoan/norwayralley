using System;
using Unity.Mathematics;

namespace Rally.Core
{
    /// <summary>
    /// When snow drifts along the ground (tasks/plan_20261230_drifting_snow.md, owner 2026-12-30: "in winter when ground is snow covered and it is
    /// windy"). Snowdrift needs loose, dry snow and wind enough to lift it: fresh snow runs from a mean wind of some 6 m/s (8 in
    /// its gusts), older and packed snow from some 8 (10); above the freezing point and in rain it sticks. Woods and towns take the wind off the ground. Pure, from the scene's
    /// weather and moment only, so the players of a room see the same. The look: World/Shaders/SnowDrift.hlsl. Tests: SnowDriftTests.
    /// </summary>
    public static class SnowDrift
    {
        /// <summary>The local wind (gusts included, m/s) where snow starts to run and where it is in full drift, by the days since the last snowfall.</summary>
        public static float2 Threshold(float daysSinceSnow)
        {
            float old = math.saturate(daysSinceSnow / 6f);
            return new float2(math.lerp(8f, 10f, old), math.lerp(14f, 16f, old));
        }

        /// <summary>How loose the snow is 0..1: all of it at −2 °C and colder, none from +1 °C or in rain; an unknown temperature (NaN) leaves it to the season.</summary>
        public static float Loose(float tempC, float rainMmH)
            => (float.IsNaN(tempC) ? 1f : 1f - math.smoothstep(-2f, 1f, tempC)) * (1f - math.saturate(rainMmH / 0.3f));

        /// <summary>The wind's hold on the ground: open land 1, under a closed wood 0.1, in a town's streets 0.35.</summary>
        public static float Open(float crown, bool town) => math.min(math.lerp(1f, 0.1f, math.saturate(crown * 1.4f)), town ? 0.35f : 1f);

        /// <summary>The strength for the shaders (0: nothing to draw): loose snow × open land, 0 where the strongest gust stays under the threshold.</summary>
        public static float Strength(float windMs, float daysSinceSnow, float tempC, float rainMmH, float open)
            => windMs * 1.55f <= Threshold(daysSinceSnow).x ? 0f : Loose(tempC, rainMmH) * math.saturate(open);
    }
}
