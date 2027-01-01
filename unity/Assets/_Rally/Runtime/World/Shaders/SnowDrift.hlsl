// Drifting snow (Core/SnowDrift, tasks/plan_20261230_drifting_snow.md; owner 2026-12-30: "drifting snow low over the landscape and over
// roads"): thin white streamers over snow-covered ground, the roads and the ice, drawn as colour in the surface's own shader, so nothing
// ever lies over the car. Set by GameController.SnowDrift; unset or no wind = one branch.
//   _DriftSnow = (strength 0..1, direction the wind blows toward x, z, 1 = full detail / 0 = phones and QUALITY without snow detail)
//   _DriftSnowWind = (wind now m/s, the local wind where it starts, where it is full, 0)
//   _DriftSnowOff.xy = the streamers' own frame: along and across the wind, the UTM of the scene's origin turned into it (in doubles, on the CPU)
//   less what the wind has carried, wrapped at 8192 m; zw = the gust field's offset (world x, z). So a streamer keeps its place when the origin
//   moves and runs at the wind's speed without a jump. The frame's direction stands still while the wind only wanders; a new one fades in.
#ifndef RALLY_SNOW_DRIFT_INCLUDED
#define RALLY_SNOW_DRIFT_INCLUDED
#include "SnowSeason.hlsl"
float4 _DriftSnow, _DriftSnowWind, _DriftSnowOff;
float2 RallyDriftWrap(float2 q) { return q - floor(q / 8192) * 8192; }
// Value noise in cells of its own length and width (each divides 8192), periodic at 8192 m: the cells' random numbers lie in a 128 x 128
// texture (GameController.SnowDrift, RallySnowHash's own), so one bilinear sample does the work of four hashes (the hashes cost 2 ms a frame).
TEXTURE2D(_DriftHash); SAMPLER(sampler_DriftHash);
float RallyDriftNoise(float2 q, float2 cell)
{
    float2 x = q / cell, c = floor(x), f = x - c;
    return SAMPLE_TEXTURE2D_LOD(_DriftHash, sampler_DriftHash, (c + f * f * (3 - 2 * f) + 0.5) / 128, 0).r;
}
// How hard the snow runs at a place 0..1: the gusts of the trees and the grass (Foliage.hlsl RallyGust: 64 and 16 m, rolling downwind) over the threshold, times the snow there.
float RallyDriftForce(float2 wxz, float y)
{
    float2 q = RallyDriftWrap(wxz + _DriftSnowOff.zw);
    float gust = 0.7 * RallyDriftNoise(q, 64) + 0.3 * (_DriftSnow.w > 0.5 ? RallyDriftNoise(q, 16) : 0.5);   // phones: the long gusts only
    return smoothstep(_DriftSnowWind.y, _DriftSnowWind.z, _DriftSnowWind.x * (0.45 + 1.1 * gust)) * _DriftSnow.x * RallySnowCover(y);
}
float RallyStreamers(float2 q, float wide)
{
    // Long threads that wind a little, thick and thin.
    return 0.62 * RallyDriftNoise(q, float2(32, 1) * wide) + 0.38 * RallyDriftNoise(float2(q.x, q.y + 37), float2(16, 0.5) * wide);
}
// 0..1: how white the running snow makes a point at world xz, height y, dist from the camera; force: RallyDriftForce there (0 = none).
float RallySnowDrift(float2 wxz, float y, float dist, out float force)
{
    float cover = 0; force = 0;
    UNITY_BRANCH if (_DriftSnow.x > 0.004 && dist < 700)
    {
        force = RallyDriftForce(wxz, y) * (1 - smoothstep(350, 700, dist));
        UNITY_BRANCH if (force > 0.004)
        {
            float2 d = _DriftSnow.yz, q = float2(dot(wxz, d), dot(wxz, float2(-d.y, d.x))) + _DriftSnowOff.xy;
            q.y += 2.2 * (RallyDriftNoise(q, float2(16, 8)) - 0.5) + 0.35 * (_DriftSnow.w > 0.5 ? RallyDriftNoise(q, float2(4, 2)) - 0.5 : 0);
            // A thread is a decimetre or two wide close by and as wide as a pixel or two far off, where thin ones would shimmer.
            float lod = clamp(log2(max(dist, 1) / 28), 0, 4), l0 = floor(lod), n = RallyStreamers(q, 0.25 * exp2(l0));
            UNITY_BRANCH if (_DriftSnow.w > 0.5 && lod > l0) n = lerp(n, RallyStreamers(q, 0.5 * exp2(l0)), lod - l0);
            float sheet = RallyDriftNoise(q, float2(64, 8));   // sheets of them with bare road between
            float t = 0.70 - 0.24 * force - 0.35 * (sheet - 0.5);
            cover = smoothstep(t - 0.10, t + 0.22, n) * (0.4 + 0.6 * force) * 0.85;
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
