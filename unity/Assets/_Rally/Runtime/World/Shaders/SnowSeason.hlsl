// The season's snow cover and bare deciduous trees at a world height (Core/SnowCover.ShaderParams, set once a second by
// GameController.Snow): t = min(x + y * max(h, 0), z); cover = smoothstep01(t), leafless = smoothstep01(t + w).
// Unset (all zero) = no snow, leaves on. C# twins: SnowCover.CoverFromParams / LeaflessFromParams (EditMode tests).
// The trees' bareness: RallyLeafOff (LeafSeason.hlsl, Core/TreeWinter).
#ifndef RALLY_SNOW_SEASON_INCLUDED
#define RALLY_SNOW_SEASON_INCLUDED
float4 _SnowSeason;
float RallySnowT(float h) { return min(_SnowSeason.x + _SnowSeason.y * max(h, 0), _SnowSeason.z); }
float RallySnowCover(float h) { return smoothstep(0, 1, RallySnowT(h)); }
float RallyLeafless(float h) { return smoothstep(0, 1, RallySnowT(h) + _SnowSeason.w); }
// Snow load on the tree crowns (Core/TreeWinter.SnowLoad, set with _SnowSeason): x = the load factor for the date and weather;
// times the ground cover at the tree's height, so nothing where no snow lies. Unset = no load.
float4 _TreeSnow;
float RallyTreeSnow(float h) { return RallySnowCover(h) * _TreeSnow.x; }
// The snow line (Core/SnowLine by date and latitude, eased by GameController.Snow): above it the mountains are white whatever the
// season's window says (2200 m in the south in July, 600 m in winter). Unset (0) = no line. RallyLineSnow: the cover above it with
// a ragged edge (noise 0..1 moves it ±80 m) and not on faces steeper than ~45° — TerrainClipmap and TerrainFar use the same rule.
float _SnowLineM;
float RallySnowLine() { return _SnowLineM > 0 ? _SnowLineM : 1e5; }
float RallyLineSnow(float h, float noise, float slope) { return saturate((h - RallySnowLine() + (noise - 0.5) * 160) / 60) * saturate(1.2 - slope * 2); }
// Snow patches (2026-12-12, owner: an even white cover in proper winter, patches only in the melt and the first snow, following
// the ground, fine-grained, soft-edged). A point is white once the season's cover beats its threshold: noise (1.3 / 3.7 / 11 m,
// plus 0.4 m within ~25 m; UTM-anchored and periodic like VergeNoise: q = world xz + _VergeOrigin wrapped at 8192 m) and the terrain's favour (north faces
// and hollows keep the snow, south faces and open ridges lose it first; z = north). From cover 0.8 every threshold is met: all
// white. The fine octaves fade out with distance and the edge widens, so far ground takes a smooth share instead of aliasing.
// C# twins: SnowCover.PatchThreshold / Patch / PatchFavour (EditMode tests). wet: how close bare ground is to melting snow (thaw).
float RallySnowHash(float2 p) { float3 p3 = frac(p.xyx * 0.1031); p3 += dot(p3, p3.yzx + 33.33); return frac((p3.x + p3.y) * p3.z); }
float RallySnowNoise(float2 q, float cell)
{
    float period = 8192.0 / cell;
    float2 x = q / cell, c = floor(x), f = x - c, u = f * f * (3 - 2 * f);
    float2 c1 = c + 1; c1 -= floor(c1 / period) * period;
    return lerp(lerp(RallySnowHash(c), RallySnowHash(float2(c1.x, c.y)), u.x), lerp(RallySnowHash(float2(c.x, c1.y)), RallySnowHash(c1), u.x), u.y);
}
float RallySnowFavour(float3 n, float sky) { return clamp(n.z * 1.5 + (0.95 - sky) * 1.5, -0.5, 0.5); }
float RallySnowPatch(float cover, float2 q, float3 n, float sky, float dist, out float wet)
{
    float fine = 1 - saturate((dist - 40) / 160), mid = 1 - saturate((dist - 150) / 600), grain = 1 - saturate((dist - 10) / 30);
    float noise = 0.5, c = (cover - 0.05) / 0.6, edge = 0.2 + 0.45 * saturate((dist - 60) / 500);
    // Full cover (proper winter: every threshold met) and no season: no noise to evaluate.
    UNITY_BRANCH if (mid > 0 && cover > 0.001 && c < 0.95 + 0.5 * edge)
        noise = 0.5 + (0.45 * (RallySnowNoise(q, 1.3) - 0.5) + 0.25 * (RallySnowNoise(q, 3.7) - 0.5)) * fine + 0.3 * (RallySnowNoise(q, 11) - 0.5) * mid
              + (grain > 0 ? 0.2 * (RallySnowNoise(q, 0.4) - 0.5) * grain : 0);   // tussock-sized grain close up
    float threshold = clamp(0.5 + (noise - 0.5) * 1.4 - RallySnowFavour(n, sky) * 0.6, 0.05, 0.95);
    wet = saturate(1 - (threshold - c) / 0.3) * saturate((cover - 0.02) * 20);
    return saturate((c - threshold) / edge + 0.5) * saturate(cover * 10);
}
// Snow light (2026-12-12, "better snow"): lit in its own shading, not in post, so the colour grade sees snow as snow.
// Fresh snow is ~0.8 linear, light goes into the pack and comes out soft (a wrapped terminator, a little cold blue where the
// sun is blocked: subsurface-ish), the shade is lit by the blue sky rather than the grey mean of the ambient, facets glint at
// a low sun close to the camera (world-anchored 5 cm cells, so they twinkle as the view moves, not as the frame changes), and
// a soft shoulder above 1 keeps the white from clipping. q: the anchored xz (as RallySnowPatch); ambient: the surface's own
// (occlusion and sky visibility applied).
// QUALITY's snow-detail step (Core/QualityLadder.SnowLite, set by WorldStyleSO.ApplyQuality): 1 = plain Lambert snow, no glints,
// no puddles (TerrainClipmap), grey-neutral shade on the trees; the patch cover above is the same on every step.
float _RallySnowLite;
float3 RallySnowLight(float3 albedo, float3 n, float3 V, float3 L, float3 lightCol, float shadow, float3 ambient, float2 q, float dist)
{
    UNITY_BRANCH if (_RallySnowLite > 0.5) return albedo * (lightCol * saturate(dot(n, L)) * shadow + ambient);
    albedo = min(albedo, 0.8);
    float ndl = dot(n, L);
    float direct = saturate((ndl + 0.3) / 1.3) * shadow;
    float aLum = dot(ambient, float3(0.2126, 0.7152, 0.0722));
    float3 shade = lerp(ambient, aLum * float3(0.78, 0.95, 1.30), 0.6);
    float3 sss = lightCol * float3(0.30, 0.55, 0.85) * 0.10 * (1 - direct) * saturate(L.y * 5);
    float3 col = albedo * (lightCol * direct + shade + sss);
    float m = max(col.r, max(col.g, col.b));
    col *= m > 1 ? (1 + (m - 1) / m) / m : 1;
    UNITY_BRANCH if (dist < 35 && L.y > 0)
    {
        float2 g = q / 0.05, cell = floor(g);
        float2 hn = float2(RallySnowHash(cell + 11.3), RallySnowHash(cell + 23.9)) * 2 - 1;
        float3 facet = normalize(n + float3(hn.x, 0, hn.y) * 0.3);
        float glint = pow(saturate(dot(facet, normalize(L + V))), 300) * (RallySnowHash(cell + 0.37) > 0.8 ? 1 : 0)
                    * saturate(1 - length(g - cell - 0.5) * 2.5);
        col += lightCol * glint * 5 * shadow * (1 - smoothstep(0.15, 0.6, L.y)) * saturate(1 - dist / 35) * (ndl > 0 ? 1 : 0);
    }
    return col;
}
#endif
