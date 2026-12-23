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

// The gust field (World/WindField.cs twin): _RallyWind = (toward x, z, speed m/s now, strength 0..1; speed 0 = unset, the old fixed
// sway). Gusts are value noise fixed in UTM (64 m and 16 m) drifting downwind (_RallyWindDrift.xy, metres added up frame by frame:
// speed x time would jump with every change of the wind), so a gust crosses water, verge and trees alike.
float4 _RallyWind, _RallyWindDrift;
float RallyGust(float2 worldXZ)
{
    float2 q = worldXZ + _VergeOrigin.xy - _RallyWindDrift.xy;
    q -= floor(q / 8192) * 8192;
    return saturate(0.7 * RallyPeriodicNoise(q, 64) + 0.3 * RallyPeriodicNoise(q, 16));
}
float RallyWindLocal(float gust) { return _RallyWind.z * (0.45 + 1.1 * gust); }
float RallyWindLeaf(float u) { return smoothstep(0.8, 6, u); }
float RallyWindBend(float u) { return 1.6 * min(u * u / 144, 1.6) * smoothstep(0.8, 2, u); }
// Verge plants' sway amplitude (x) and the wind's direction at a place: unset -> 1 and the old fixed lean. Still in a calm.
float RallyWindAmp(float2 worldXZ) { return _RallyWind.z > 0 ? 1.6 * min(max(RallyWindLocal(RallyGust(worldXZ)) - 0.8, 0) / 10, 1.4) : 1; }
float2 RallyWindDir() { return _RallyWind.z > 0 ? _RallyWind.xy : float2(0.948, 0.316); }
// A tree: x the bend of trunk and branches (the wind's pressure), y the flutter of its leaves; a bare crown catches less of both.
float2 RallyTreeWind(float2 worldXZ, float bare)
{
    if (_RallyWind.z <= 0) return 1;
    float u = RallyWindLocal(RallyGust(worldXZ));
    return float2(RallyWindBend(u) * (1 - 0.5 * bare), RallyWindLeaf(u) * (1 - 0.7 * bare));
}

// The car (GameController.Vegetation): a capsule from _RallyCar[0].xyz to _RallyCar[1].xyz, radius _RallyCar[0].w (0 = none),
// that verge plants bend away from and are pressed down under.
float4 _RallyCar[2];
// Push (0..1) and the horizontal direction away from the car for a plant rooted at rootWS.
float RallyCarPush(float3 rootWS, out float2 away)
{
    away = 0;
    float r = _RallyCar[0].w;
    if (r <= 0) return 0;
    float2 a = _RallyCar[0].xz, b = _RallyCar[1].xz, ab = b - a;
    float t = saturate(dot(rootWS.xz - a, ab) / max(dot(ab, ab), 1e-4));
    float3 c = lerp(_RallyCar[0].xyz, _RallyCar[1].xyz, t);
    float2 d = rootWS.xz - c.xz;
    float len = length(d);
    away = d / max(len, 1e-3);
    return saturate(1 - len / r) * step(abs(rootWS.y - c.y), 2.5);
}

// The terrain's height fog (TerrainClipmap: density × distance, thinning out 250 m above the base) for trees and verge plants,
// so coastal and valley haze does not stop at the tree line. _RallyHeightFog = (density, base height), WorldStyleSO.
float4 _RallyHeightFog;
// The weather's thinning of the height fog (0: the style's full haze, also when unset; 1: none), SkyAndTime from
// Core/AirLook.HeightFogThin: clear dry air has little low haze, humid, misty and foggy air the full amount.
float _RallyHeightFogThin;
float3 RallyHeightFog(float3 color, float3 positionWS)
{
    float dist = distance(positionWS, _WorldSpaceCameraPos);
    float f = 1 - exp(-_RallyHeightFog.x * (1 - saturate(_RallyHeightFogThin)) * dist * saturate(1 - (positionWS.y - _RallyHeightFog.y) / 250));
    return lerp(color, unity_FogColor.rgb, saturate(f));
}
#endif
