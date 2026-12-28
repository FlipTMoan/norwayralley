// What a mirror on the ground shows along a ray: the scene's sky, its broken clouds and the land (a march over the drawn ground, the coarse heightmap with
// its woods and the far terrain). Moved here from Water.shader (2026-12-26, for the water unchanged): Rally/Water and the puddles of Rally/Road mirror the same world.
// Include after Core, Lighting, TerrainGround, SnowSeason, SkyClouds and AtmosphereCommon.
#ifndef RALLY_SKY_MIRROR
#define RALLY_SKY_MIRROR
float3 _SunDir, _SunColor;   // SkyAndTime, as Rally/Sky
float _SkyDay;

// For the ice's snow and the noise on the water: the hash of whole numbers that does not blow a rounding error up (with Hash21 the same corner came out
// differently from the two cells beside it on some drivers: snow patches with ruler-straight edges, 2026-12-23).
float HashCell(float2 c) { float3 q = frac(c.xyx * 0.1031); q += dot(q, q.yzx + 33.33); return frac((q.x + q.y) * q.z); }

float ValueNoise(float2 p)
{
    float2 c = floor(p), f = frac(p);
    f = f * f * (3 - 2 * f);
    return lerp(lerp(HashCell(c), HashCell(c + float2(1, 0)), f.x), lerp(HashCell(c + float2(0, 1)), HashCell(c + 1), f.x), f.y);
}

// Crown cover 0..1 between the 16 m texels of a loaded coarse tile. The cover texture is sampled by the nearest texel (it holds codes beside the crowns), so a wood
// was a block with straight sides in a puddle; read by hand (a sampler of another texture is ignored on WebGL 2).
float SoftCrown(int slice, float2 local)
{
    float2 x = local / _CoarseWindow.z * _AtlasParams.w - 0.5, c = floor(x), f = x - c;
    int2 a = (int2)clamp(c, 0, _AtlasParams.w - 1), b = (int2)clamp(c + 1, 0, _AtlasParams.w - 1);
    float4 g = float4(LOAD_TEXTURE2D_ARRAY_LOD(_CoverAtlas, a, slice, 0).g, LOAD_TEXTURE2D_ARRAY_LOD(_CoverAtlas, int2(b.x, a.y), slice, 0).g,
                      LOAD_TEXTURE2D_ARRAY_LOD(_CoverAtlas, int2(a.x, b.y), slice, 0).g, LOAD_TEXTURE2D_ARRAY_LOD(_CoverAtlas, b, slice, 0).g);
    f = f * f * (3 - 2 * f);
    return lerp(lerp(g.x, g.y, f.x), lerp(g.z, g.w, f.x), f.y);
}

// The same with the wood on it for a ray at height y: a shore's trees mirror too (2026-12-23: a still lake showed bare ground and sky where
// its spruces should stand on their heads). The crown cover is read only where the ray is within a tree's height of the ground.
float CoarseCanopy(float2 wxz, float y, float level, out float crown)
{
    float2 local;
    crown = 0;
    int s = CoarseTile(wxz, local);
    if (s < 0) { float f; return FarDrawn(wxz, f) ? f : -1e5; }   // the mountains past the loaded tiles (the far terrain)
    float h = AtlasHeight(TEXTURE2D_ARRAY_ARGS(_HeightsCoarse, sampler_HeightsCoarse), TileUV(local, _AtlasParams.y), s);
    #ifdef RALLY_SOFT_TOPS
    float from = level - 3;   // (the wood grows in with the ground's height: beginning at one it stood as a wall in a puddle)
    #else
    float from = level + 0.3;
    #endif
    [branch] if (h > from && y < h + 16)
    {
        #ifdef RALLY_SOFT_TOPS
        crown = smoothstep(0.08, 0.45, SoftCrown(s, local));
        crown *= smoothstep(0, 6, h - from);
        h += crown * (6 + 9 * ValueNoise(wxz / 4));
        #else
        crown = smoothstep(0.08, 0.35, SAMPLE_TEXTURE2D_ARRAY_LOD(_CoverAtlas, sampler_CoverAtlas, local / _CoarseWindow.z, s, 0).g);
        h += crown * (6 + 9 * HashCell(floor(wxz / 4)));   // tops of 6 to 15 m, 4 m apart
        #endif
    }
    return h;
}

// The land a reflected ray meets at distance th, climbing to height hit: a dark shore green turning to grey
// rock and the season's snow with height, lit like the terrain, fogged over half the reflected path (the full
// scene fog made the mirrored mountains the colour of the sky; the camera-to-water part is fogged by MixFog).
float3 MirrorLand(float3 p, float3 r, float th, float hit, float crown, Light light, float3 ambient)
{
    float3 land = lerp(float3(0.060, 0.085, 0.036), float3(0.095, 0.092, 0.088), saturate((hit - p.y) / 350));
    land = lerp(land, float3(0.040, 0.062, 0.030), crown);
    land = lerp(land, float3(0.70, 0.73, 0.78), RallySnowCover(hit) * 0.85 * (1 - 0.6 * crown));
    float2 at = p.xz + r.xz * th;
    land *= 0.65 + 0.7 * (0.6 * ValueNoise(at / 160) + 0.4 * ValueNoise(float2(at.x / 37, hit / 23)));   // woods, screes and ledges: a mirrored mountain is not one flat grey
    // Lit as a slope that faces the water: bright with the sun behind the viewer, dark against a low sun.
    float3 lit = land * (light.color * saturate(dot(normalize(float3(-r.x, 0.9, -r.z)), light.direction)) + ambient);
    lit = lerp(lit, unity_FogColor.rgb, 1 - exp(-th / 40000));   // the air on the way (the air pass sees only as far as the water)
    // The fog by hand (exp²), not URP's ComputeFogIntensity: the web build strips the fog keywords (the scene file has no fog, WorldStyleSO turns it on
    // at run time), and without them that returns 0: every mirrored mountain was a flat fog grey in the browser (2026-12-23).
    float fz = unity_FogParams.x * th * 0.5;
    return lerp(unity_FogColor.rgb, lit, exp2(-fz * fz));
}

// The low sun's glow in the reflected sky (2026-12-12, tasks/plan_20261212_shores.md): at a low sun the sky near it is far
// brighter than the horizon's fog colour, and a lake under it shines; lowSun = 1 at the horizon, 0 from ~15° up.
float3 SunGlow(float3 r, Light light, float lowSun)
{
    return light.color * (pow(saturate(dot(r, light.direction)), 12) * 0.9 + pow(saturate(dot(r, light.direction)), 3) * 0.15) * lowSun;
}

// The sky the water mirrors (2026-12-23: a calm lake mirrored one flat grey under a blue sky). By day under an open sky the
// atmosphere's own table, darkened as Rally/Sky does by day; under a closed deck, at dusk and at night the old gradient from the fog colour.
float3 WaterSky(float3 r, float3 skyH, float3 skyZ, Light light, float lowSun)
{
    float3 old = lerp(skyH, skyZ, sqrt(saturate(r.y))) + SunGlow(r, light, lowSun);
    float w = saturate(_SkyDay) * (1 - saturate(_Clouds.z));
    [branch] if (_AtmoParams.w < 0.5 || w <= 0) return old;
    float3 sun = SafeNormalize(_SunDir), col = AtmoSkyView(normalize(float3(r.x, max(r.y, 0.004), r.z)), sun) * _AtmoParams.z;
    float3 tuned = col * float3(0.61, 0.67, 0.67);
    float lum = dot(tuned, float3(0.2126, 0.7152, 0.0722));
    tuned = max(lum + (tuned - lum) * lerp(0.5, 0.95, saturate(lum * 1.5)), 0);   // the dark upper sky less blue than the sky itself: a bright sky pales on its way to the screen, its darker mirror does not
    col = lerp(col, tuned, smoothstep(-0.05, 0.25, sun.y) * (1 - 0.8 * saturate(_Clouds.x)));
    return lerp(old, col, w);
}

// The broken clouds of Rally/Sky in still water.
float3 WaterClouds(float3 col, float3 r)
{
    [branch] if (_Clouds.x < 0.02 || _Clouds.z > 0.9 || _SkyDay < 0.2) return col;
    float dens, core, dc = DeckCover(r, 1.6, dens, core);
    float3 sun = SafeNormalize(_SunDir);
    float lit = saturate(sun.y * 0.6 + 0.4) * _SkyDay * (0.15 + 0.85 * smoothstep(-0.12, 0.06, sun.y)) + 0.05;
    float3 cloud = lerp(float3(0.26, 0.30, 0.38), 1, saturate(0.5 + 0.5 * dot(r, sun))) * lit * _SunColor * (1 - saturate(_Clouds2.x) * core);
    return lerp(col, cloud, dc);
}

// What the water mirrors along r from p: the land where the ray passes under the heightmap (a = how much of it), else the sky.
// 17 steps growing ×1.72 from 1.5 m to ~9 km (the far terrain past the loaded tiles; stopping where there is neither), started at a per-pixel
// dither; a hit is refined by the secant between the last two samples. The first ~30 m read the drawn ground (the
// 1 m tiles where there are some: a bank a few metres off), further out the 8 m coarse tiles (2026-12-12: it began at
// ~4 m on the coarse ground and missed the near shore). A near miss counts in part (a cone of
// ~0.6°: the highest ground over the ray relative to its distance), so a ridge mirrors with a soft edge
// instead of stair steps between the samples.
// Rough water (sigma, the spread of its slopes) smears the picture: a wider cone and longer steps (~11 instead of 17).
float4 Mirror(float3 p, float3 r, Light light, float3 ambient, float dither, float sigma)
{
    float cone = 0.011 + 0.35 * sigma, grow = lerp(1.72, 2.1, saturate(sigma * 10));
    float t = 1.5 * (0.7 + 0.6 * dither), tPrev = 0, dPrev = -1;
    float best = -1, bestT = 0, bestH = 0, bestC = 0;   // the nearest miss: (ground − ray) / distance, where, how high
    [loop] for (int k = 0; k < 17; k++)
    {
        float3 q = p + r * t;
        float found = 1, crown = 0, g;
        [branch] if (t < 30) g = GroundHeight(q.xz, found);
        else g = CoarseCanopy(q.xz, q.y, p.y, crown);
        if (found < 0.5) g = -1e5;
        if (g < -1e4) break;
        float d = g - q.y;   // > 0: the ray is under the ground
        if (d > 0)
        {
            float th = k > 0 ? lerp(tPrev, t, saturate(-dPrev / max(d - dPrev, 1e-3))) : t;
            return float4(MirrorLand(p, r, th, p.y + r.y * th, crown, light, ambient), 1);
        }
        if (d / t > best) { best = d / t; bestT = t; bestH = g; bestC = crown; }
        tPrev = t; dPrev = d;
        t *= grow;
        if (t > 9000) break;
    }
    // Still water: a ridge between two samples is found by halving steps round the nearest miss, so it mirrors as a line, not as
    // a band of dither (four more samples, only near a ridge).
    [branch] if (sigma < 0.04 && best > -0.12)
    {
        float h = 0.24, tm = bestT;
        [loop] for (int j = 0; j < 4; j++)
        {
            float tj = tm * (1 + ((j & 1) == 0 ? -h : h)), c;
            float3 q = p + r * tj;
            float g = CoarseCanopy(q.xz, q.y, p.y, c), m = (g - q.y) / tj;
            if (m > best) { best = m; bestT = tj; bestH = g; bestC = c; }
            if ((j & 1) == 1) { h *= 0.5; tm = bestT; }
        }
    }
    float near = smoothstep(-cone, 0, best);
    return near > 0 ? float4(MirrorLand(p, r, bestT, bestH, bestC, light, ambient), near) : 0;
}
#endif
