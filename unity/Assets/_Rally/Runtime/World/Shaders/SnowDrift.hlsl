// Drifting snow (Core/SnowDrift, tasks/plan_20261230_drifting_snow.md; owner 2026-12-30: "drifting snow low over the landscape and over
// roads"): thin white streamers over snow-covered ground, the roads and the ice, drawn as colour in the surface's own shader, so nothing
// ever lies over the car. Set by GameController.SnowDrift; unset or no wind = one branch.
//   _DriftSnow = (strength 0..1, direction the wind blows toward x, z, 1 = full detail / 0 = phones and QUALITY without snow detail)
//   _DriftSnowWind = (wind now m/s, the local wind where it starts, where it is full, 0)
//   _DriftSnowOff = the noise's offset (UTM of the scene's origin minus what the wind has carried, wrapped at 8192 m), so a streamer
//   keeps its place in the world when the origin moves and runs at the wind's speed without a jump when the wind changes.
// The streaks are round noise smeared along the wind (a few samples in a row): turning the noise itself would swing the whole land round
// the origin with every change of the wind's direction.
#ifndef RALLY_SNOW_DRIFT_INCLUDED
#define RALLY_SNOW_DRIFT_INCLUDED
#include "SnowSeason.hlsl"
float4 _DriftSnow, _DriftSnowWind, _DriftSnowOff;
float2 RallyDriftWrap(float2 q) { return q - floor(q / 8192) * 8192; }
// 0..1: how white the running snow makes a point at world xz, height y, dist from the camera.
float RallySnowDrift(float2 wxz, float y, float dist)
{
    float cover = 0;
    UNITY_BRANCH if (_DriftSnow.x > 0.004 && dist < 700)
    {
        float2 q = wxz + _DriftSnowOff.xy, d = _DriftSnow.yz;
        // The gusts of the trees and the grass (Foliage.hlsl RallyGust): 64 and 16 m, rolling downwind.
        float gust = saturate(0.7 * RallySnowNoise(RallyDriftWrap(q), 64) + 0.3 * RallySnowNoise(RallyDriftWrap(q + 0.0), 16));
        float k = smoothstep(_DriftSnowWind.y, _DriftSnowWind.z, _DriftSnowWind.x * (0.45 + 1.1 * gust)) * _DriftSnow.x * RallySnowCover(y);
        UNITY_BRANCH if (k > 0.004)
        {
            // Streamers some decimetres wide and metres long, wider and softer further off, where thin ones would shimmer.
            float cell = dist < 45 ? 0.5 : dist < 140 ? 1 : 4, len = cell * 5.5;
            float n;
            UNITY_BRANCH if (_DriftSnow.w > 0.5)
                n = (RallySnowNoise(RallyDriftWrap(q - d * len * 0.75), cell) + RallySnowNoise(RallyDriftWrap(q - d * len * 0.45), cell) + RallySnowNoise(RallyDriftWrap(q - d * len * 0.15), cell)
                   + RallySnowNoise(RallyDriftWrap(q + d * len * 0.15), cell) + RallySnowNoise(RallyDriftWrap(q + d * len * 0.45), cell) + RallySnowNoise(RallyDriftWrap(q + d * len * 0.75), cell)) / 6;
            else
                n = (RallySnowNoise(RallyDriftWrap(q - d * len * 0.3), cell) + RallySnowNoise(RallyDriftWrap(q), cell) + RallySnowNoise(RallyDriftWrap(q + d * len * 0.3), cell)) / 3;
            float sheet = RallySnowNoise(RallyDriftWrap(q), 8);   // sheets of them with bare road between
            float t = 0.72 - 0.42 * k - 0.22 * (sheet - 0.5);
            cover = smoothstep(t - 0.10, t + 0.16, 0.5 + (n - 0.5) * 1.9) * (0.35 + 0.65 * k) * 0.8;
            cover *= 1 - smoothstep(350, 700, dist);
        }
    }
    return cover;
}
// The running snow's light: loose grains take the light from every side.
float3 RallySnowDriftLit(float3 sun, float sunUp, float3 ambient, float3 lamps)
{
    float3 lit = 0.86 * (sun * (0.25 + 0.65 * saturate(sunUp)) + ambient);
    return lit / max(1, max(lit.r, max(lit.g, lit.b))) + 0.8 * lamps;
}
#endif
