// The colour of the ground under a plant without its textures (2026-12-26): the mean albedo of the ground layers (Editor/GroundTextures Gain; the means are
// GroundPaletteTests') by the land-cover weights at that point, with TerrainClipmap's large-scale tones (macro variation, moisture, late summer, the heath's
// autumn). Rally/Verge takes a plant's hue from it, so grass and the ground it stands on agree and the sward has no edge where it ends.
// Rock, snow and sand grow nothing: the plants there take the grass between.
#ifndef RALLY_GROUND_TONE_INCLUDED
#define RALLY_GROUND_TONE_INCLUDED
#include "TerrainGround.hlsl"
#include "LeafSeason.hlsl"
#include "HeathMosaic.hlsl"
#include "Foliage.hlsl"

float RallyToneNoise(float2 p)   // TerrainClipmap VNoise
{
    float2 c = floor(p), f = frac(p), u = f * f * (3 - 2 * f);
    return lerp(lerp(RallyHash12(c), RallyHash12(c + float2(1, 0)), u.x), lerp(RallyHash12(c + float2(0, 1)), RallyHash12(c + 1), u.x), u.y);
}

float3 RallyGroundTone(float2 wxz, float height)
{
    float4 s0, s1; float mask;
    GroundCover(wxz, 0, s0, s1, mask);
    float bare = s0.a + s1.b + s1.a, grass = saturate(1 - s0.r - s0.g - s0.b - s1.r - s1.g - bare) + 0.02;
    float2 q = wxz + _VergeOrigin.xy;
    q -= floor(q / 8192.0) * 8192.0;
    float heathShare = RallyHeathShare(wxz), alpine = grass * RallyAlpine(height, _FarLines.x, heathShare, RallyPeriodicNoise(q + 57.1, 64)) * (1 - mask);
    s1.r += alpine; grass -= alpine;
    float3 c = float3(0.0717, 0.0864, 0.0259) * grass + float3(0.0708, 0.0746, 0.0224) * s0.r + float3(0.0800, 0.0930, 0.0270) * s0.g
             + float3(0.0843, 0.1139, 0.0330) * s0.b + float3(0.0846, 0.0871, 0.0504) * s1.r + float3(0.0886, 0.0757, 0.0417) * s1.g;
    float plants = grass + s0.r + s0.g + s0.b + s1.r + s1.g;
    c /= plants;
    float open = saturate((grass + s0.b) / plants), sedge = saturate(s1.g * 2.5), late = RallyLateSummer(height);
    c *= lerp(1, lerp(float3(1, 1, 1), float3(1.08, 1.0, 0.92), late) * RallyFreshGrass(height), open);
    c = lerp(c, dot(c, float3(0.3, 0.59, 0.11)) * RALLY_HEATH_AUTUMN, RallyHeathAutumn(height) * saturate((s1.r + s1.g) / plants));
    UNITY_BRANCH if (heathShare > 0.01) c = lerp(c, RallyHeathMosaic(q, height, 1), heathShare * saturate(s1.r / plants));
    c *= 1 + ((RallyToneNoise(wxz / 230) * 0.65 + RallyToneNoise(wxz / 61 + 13.0) * 0.35) - 0.5) * 0.32;
    float moist = 0.6 * RallyPeriodicNoise(q + 31.3, 64) + 0.4 * RallyPeriodicNoise(q + 7.9, 32);
    float3 tone = lerp(float3(1, 1, 1), float3(0.86, 0.98, 0.86) * 0.84, smoothstep(0.54, 0.7, moist));
    tone = lerp(tone, float3(1.18, 1.06, 0.84), smoothstep(0.44, 0.28, moist) * (0.6 + 0.4 * late));
    tone = lerp(tone, float3(1.08, 0.93, 0.76), sedge * 0.7);
    return c * lerp(1, tone, open * (1 - smoothstep(0.35, 0.8, mask)));
}
#endif
