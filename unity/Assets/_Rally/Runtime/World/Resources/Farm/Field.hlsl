// A worked field (World/Farm/FarmLayer.Fields.cs, tasks/plan_20261225_farm_life.md): shared by Rally/Field (the ground) and Rally/Crop (standing grain).
// Both draw one shared grid; everything about the field is in these uniforms, so the work goes on without touching a mesh or a texture.
#ifndef RALLY_FIELD
#define RALLY_FIELD
#include "../../Shaders/TerrainGround.hlsl"
#include "../../Shaders/SnowSeason.hlsl"
#include "../../Shaders/AdditionalLights.hlsl"
#include "../../Shaders/Foliage.hlsl"

CBUFFER_START(UnityPerMaterial)
float4 _FieldAt;        // world xz of u = v = 0; the rows' direction
float4 _FieldRows;      // lowest v, step between two of the 48 rows, unused, seed
float4 _FieldEnds[24];  // from and to (u) of each row, two rows a vector
float4 _FieldWork;      // the row being worked: its low edge (v), its width, direction (+1 / -1), and how far the tool has come (u)
float4 _FieldLook;      // look before the work, look after it, the headland is done (0..1), strength
float4 _FieldHead;      // headland (u) and side strip (v) left for the turns, crop height, first row's low edge
float4 _FieldFade;      // drawn to full from, to (m), the machine's lamps (0..1)
float4 _FieldLamp;      // where the machine is (u, v) and which way it looks
CBUFFER_END

float2 FieldEnds(float v)
{
    float f = clamp((v - _FieldRows.x) / _FieldRows.y, 0, 46.999);
    int i = (int)f;
    float4 a = _FieldEnds[i / 2], b = _FieldEnds[(i + 1) / 2];
    float2 p = (i % 2) == 0 ? a.xy : a.zw, q = ((i + 1) % 2) == 0 ? b.xy : b.zw;
    return lerp(p, q, f - i);
}

float2 FieldToWorld(float2 uv) { float2 d = _FieldAt.zw; return _FieldAt.xy + d * uv.x + float2(-d.y, d.x) * uv.y; }

// 1 where the work has been: every row before the one at hand, and that one up to the tool; the headland apart.
float FieldDone(float2 uv, float2 ends)
{
    float vMax = _FieldRows.x + 47 * _FieldRows.y;
    bool head = min(uv.x - ends.x, ends.y - uv.x) < _FieldHead.x || min(uv.y - _FieldRows.x, vMax - uv.y) < _FieldHead.y;
    if (head) return _FieldLook.z;
    if (uv.y < _FieldWork.x) return 1;
    if (uv.y >= _FieldWork.x + _FieldWork.y) return 0;
    return (_FieldWork.w - uv.x) * _FieldWork.z > 0 ? 1 : 0;
}

float FieldHash(float2 p) { p = frac(p * float2(123.34, 456.21)); p += dot(p, p + 45.32); return frac(p.x * p.y); }
float FieldNoise(float2 p)
{
    float2 c = floor(p), f = frac(p);
    f = f * f * (3 - 2 * f);
    return lerp(lerp(FieldHash(c), FieldHash(c + float2(1, 0)), f.x), lerp(FieldHash(c + float2(0, 1)), FieldHash(c + 1), f.x), f.y);
}

// The machine's work lamps on the field in front of it.
float3 FieldLamps(float2 uv)
{
    float2 r = uv - _FieldLamp.xy; float d = max(length(r), 0.5);
    float pool = smoothstep(0.35, 0.85, dot(r / d, _FieldLamp.zw)) * saturate(1 - d / 34) / (1 + d * d * 0.012);
    return float3(1.0, 0.9, 0.7) * (pool * 1.1 * _FieldFade.z);
}

float3 FieldLit(float3 albedo, float3 n, float3 ws, float4 cs, float2 uv)
{
    Light light = GetMainLight(TransformWorldToShadowCoord(ws));
    float3 color = albedo * (light.color * saturate(dot(n, light.direction)) * light.shadowAttenuation + SampleSH(n) + RallyAdditionalLights(ws, n, cs) + FieldLamps(uv));
    color = MixFog(color, ComputeFogFactor(TransformWorldToHClip(ws).z));
    return RallyHeightFog(color, ws);
}
#endif
