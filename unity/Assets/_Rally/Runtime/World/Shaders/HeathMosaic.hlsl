// The heath by the sea in the north (World/HeathLine; coordinator's ground photos of the Varanger coast, 2026-12-27): not one sheet but patches of 2 to 20 m of three plant covers with an autumn each.
//  a third   crowberry: evergreen, dark olive, the same all year
//  a third+  sedge and grass: green-straw in July, ochre in September, straw in October
//  the rest  dwarf birch and bearberry: green in July, rust red in September, brown twigs when the leaves are gone
// The near ground (TerrainClipmap), the plants' roots (GroundTone) and the far ground (TerrainFar, their mean) use it where RallyHeathShare is over 0; nothing of it runs elsewhere.
// q: metres in the noise domain (+ _VergeOrigin, wrapped at 8192); fine: 1 patches, 0 their mean. Colours are linear albedos.
#ifndef RALLY_HEATH_MOSAIC_INCLUDED
#define RALLY_HEATH_MOSAIC_INCLUDED
#include "LeafSeason.hlsl"
float RallyMosaicHash(float2 p) { float3 p3 = frac(p.xyx * 0.1031); p3 += dot(p3, p3.yzx + 33.33); return frac((p3.x + p3.y) * p3.z); }
float RallyMosaicNoise(float2 q, float cell)   // Foliage.hlsl RallyPeriodicNoise (the terrain does not include that file); cell divides 8192
{
    float period = 8192 / cell;
    float2 x = q / cell, c = floor(x), f = x - c, u = f * f * (3 - 2 * f), c1 = c + 1; c1 -= floor(c1 / period) * period;
    return lerp(lerp(RallyMosaicHash(c), RallyMosaicHash(float2(c1.x, c.y)), u.x), lerp(RallyMosaicHash(float2(c.x, c1.y)), RallyMosaicHash(c1), u.x), u.y);
}
// The large patches lie in a bent grid (no straight edges), the tufts and the two-metre patches do not.
float2 RallyMosaicBend(float2 q) { return q + (float2(RallyMosaicNoise(q + 13.1, 32), RallyMosaicNoise(q + 59.3, 32)) - 0.5) * 18; }
float3 RallyHeathMosaic(float2 q, float h, float fine)
{
    float evergreen = 0.40, shrub = 0.36;
    if (fine > 0)
    {
        float2 p = RallyMosaicBend(q);
        float a = 0.42 * RallyMosaicNoise(p + 311.3, 16) + 0.33 * RallyMosaicNoise(p + 77.1, 8) + 0.25 * RallyMosaicNoise(q, 2) + 0.16 * (RallyMosaicNoise(q, 0.5) - 0.5);
        evergreen = lerp(evergreen, 1 - smoothstep(0.36, 0.54, a), fine); shrub = lerp(shrub, smoothstep(0.49, 0.67, a), fine);
    }
    float turn = saturate(RallyHeathAutumn(h) / 0.75), bare = _LeafSeason.z * RallyLeafBare(h, 0);
    float3 sedge = lerp(float3(0.092, 0.095, 0.042), lerp(float3(0.165, 0.120, 0.044), float3(0.140, 0.114, 0.058), bare), turn);
    float3 birch = lerp(float3(0.068, 0.079, 0.032), lerp(float3(0.165, 0.055, 0.022), float3(0.092, 0.058, 0.035), bare), turn);
    return lerp(lerp(sedge, birch, shrub), float3(0.046, 0.056, 0.024), evergreen) * (0.86 + 0.28 * RallyMosaicNoise(q + 5.7, 32));
}
// Bare rock (x) and gravel towards the shore (y) in it, 0..1.
float2 RallyHeathStones(float2 q, float h)
{
    float2 p = RallyMosaicBend(q);
    float rock = 0.45 * RallyMosaicNoise(p + 211.3, 8) + 0.35 * RallyMosaicNoise(q + 19.7, 2) + 0.20 * RallyMosaicNoise(q, 0.5);
    float gravel = 0.6 * RallyMosaicNoise(p + 97.1, 16) + 0.4 * RallyMosaicNoise(q + 41.3, 4);
    return float2(0.85 * smoothstep(0.66, 0.76, rock), 0.45 * smoothstep(0.60, 0.76, gravel) * (1 - smoothstep(4, 14, h)));
}
#endif
