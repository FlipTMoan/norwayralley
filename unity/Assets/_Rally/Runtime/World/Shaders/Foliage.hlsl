// Shared by Rally/Tree and Rally/Verge (tasks/trees_verge_realism_20261210.md, phase 1).
//  RallyDither:    interleaved gradient noise (Jimenez 2014) per screen pixel, 0..1: the LOD cross-fade keeps the pixels whose
//                  value lies in a bucket's [low, high) share, so the outgoing and the incoming LOD never draw the same pixel
//                  and never leave a hole (colour, depth and shadow passes use the same pixel test).
//  RallyMipAlpha:  alpha scaled up with the mip level before the cut-out test (Golus, "Anti-aliased alpha test"), so leaf
//                  edges far away do not dissolve; small, because the importer already preserves the coverage per mip.
//  RallyStandNoise: two 0..1 value noises fixed in UTM (512 m and 256 m cells; _VergeOrigin = the floating origin in the
//                  verge noise domain, VergeLayer), so a stand of trees has one shade that does not move on a rebase.
#ifndef RALLY_FOLIAGE_INCLUDED
#define RALLY_FOLIAGE_INCLUDED
float4 _VergeOrigin;

float RallyDither(float2 pixel) { return frac(52.9829189 * frac(dot(floor(pixel), float2(0.06711056, 0.00583715)))); }

// The cross-fade: keep the pixel when its dither value lies in [lowHigh.x, lowHigh.y).
void RallyLodClip(float2 pixel, float2 lowHigh)
{
    float n = RallyDither(pixel);
    clip(n - lowHigh.x);
    clip(lowHigh.y - n - 1e-5);
}

#define RALLY_MIP_ALPHA 0.12
float RallyMipAlpha(float a, float2 dx, float2 dy, float2 texSize)
{
    float2 x = dx * texSize, y = dy * texSize;
    float mip = max(0, 0.5 * log2(max(max(dot(x, x), dot(y, y)), 1e-8)));
    return a * (1 + min(mip, 6) * RALLY_MIP_ALPHA);
}

float RallyHash12(float2 p) { float3 p3 = frac(p.xyx * 0.1031); p3 += dot(p3, p3.yzx + 33.33); return frac((p3.x + p3.y) * p3.z); }
// Value noise periodic over 8192 m (VergeRules.VNoise / TerrainClipmap VergeNoise): cell must divide 8192.
float RallyPeriodicNoise(float2 q, float cell)
{
    float period = 8192 / cell;
    float2 x = q / cell, c = floor(x), f = x - c, u = f * f * (3 - 2 * f);
    float2 c1 = c + 1; c1 -= floor(c1 / period) * period;
    return lerp(lerp(RallyHash12(c), RallyHash12(float2(c1.x, c.y)), u.x), lerp(RallyHash12(float2(c.x, c1.y)), RallyHash12(c1), u.x), u.y);
}
float2 RallyStandNoise(float2 worldXZ)
{
    float2 q = worldXZ + _VergeOrigin.xy;
    q -= floor(q / 8192) * 8192;
    return float2(RallyPeriodicNoise(q, 512), RallyPeriodicNoise(q + 1733, 256));
}
#endif
