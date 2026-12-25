// Water for URP (lakes, rivers, sea): depth-fade colour from the scene depth (shallow turquoise to deep
// dark), two scrolling normal-map layers, Fresnel reflection of the sky (reflection probe / skybox, or a
// planar reflection texture when _Planar = 1 and a presentation camera fills _PlanarTex), foam where the
// water is shallower than _FoamDepth and under the car's wake (_WakeTex from WaterWake), flow along the
// ribbon for rivers (_Flow = 1 scrolls along UV.v), a long swell for the sea (_SwellAmp > 0).
// 2026-12-10: the reflection is the live scene instead of the baked noon cubemap: the sky from the scene's fog colour
// (horizon) to a deeper zenith, and the land around the water found by marching the reflected ray over the coarse
// heightmap (TerrainGround.hlsl), so a fjord or lake mirrors its dark shores and mountains; lit by the sun and the
// ambient probe (it stayed bright cyan at dusk), Schlick Fresnel.
// 2026-12-11: frozen lakes (tasks/plan_20261211_lake_ice.md): a lake vertex with UV.x = 1 (Water.CanFreeze) at or above the
// global _LakeIce.x (Core/LakeIce.MinFrozenHeight, _LakeIce.y = 1 once GameController set it) is ice: lowered by Water.IceDrop
// to where the car drives, drawn as snow (the season's cover at that height, _SnowSeason) with blue-grey wind-swept patches of
// bare ice, lit like the ground, a little sky and sun gloss on the bare ice; no waves, foam or reflection march.
// 2026-12-23: the wind (tasks/plan_20261223_wind_and_trout.md; globals _RallyWind, _RallyWindDrift, the trees' gust field, Foliage.hlsl):
// a calm lake is a blank mirror; light air ruffles it in patches drifting downwind (cat's paws); a breeze roughens all of it, darker in the
// gusts, with small waves running downwind; from ~8 m/s whitecaps on wide water. The wind on the water is the gust's, less on small lakes
// (UV.y = the lake's size in m) and in the lee of the shore upwind. Rough water mirrors less and higher sky (sigma = the slopes' spread, Cox
// and Munk 1954), so its reflection march is shorter. The sea always keeps a light roughness. _TroutRings: rings of rising trout (TroutLayer).
// 2026-12-24: no water inside road tubes that dive under its level (DryTubeClip, World/DryTubes).
// Until then the materials had no ripple map at all (Unity's flat "bump"): every water was a plane mirror.
// Target 3.5: nothing here needs more, and 4.5 would mean GLES 3.1, which WebGL 2 does not have.
Shader "Rally/Water"
{
    Properties
    {
        _ShallowColor ("Shallow", Color) = (0.25, 0.62, 0.66, 0.55)
        _DeepColor ("Deep", Color) = (0.03, 0.12, 0.18, 0.95)
        _DepthFade ("Depth fade (m)", Float) = 3.5
        _RippleStrength ("Ripples of flowing water", Range(0, 1)) = 0.35
        _Fresnel ("Fresnel power", Float) = 4
        _Reflectivity ("Reflectivity", Range(0, 1)) = 0.8
        _FoamColor ("Foam", Color) = (0.9, 0.95, 0.95, 1)
        _FoamDepth ("Foam depth (m)", Float) = 0.4
        _Flow ("Flow along UV.v 0/1", Float) = 0
        _FlowSpeed ("Flow speed", Float) = 0.6
        _SwellAmp ("Swell amplitude (m)", Float) = 0
        _SwellLength ("Swell wavelength (m)", Float) = 38
        _Planar ("Planar reflection 0/1", Float) = 0
        _PlanarTex ("Planar reflection", 2D) = "black" {}
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent" }
        Blend SrcAlpha OneMinusSrcAlpha
        ZWrite Off
        Cull Off
        Pass
        {
            Name "Water"
            Tags { "LightMode" = "UniversalForward" }
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            #include "TerrainGround.hlsl"
            #include "DrawnGround.hlsl"
            #include "SnowSeason.hlsl"
            #include "Foliage.hlsl"
            #include "SkyClouds.hlsl"
            #include "AtmosphereCommon.hlsl"

            TEXTURE2D(_WaterRipples); SAMPLER(sampler_WaterRipples);   // World/WaterRipples: slopes along / across the wind, height
            TEXTURE2D(_PlanarTex); SAMPLER(sampler_PlanarTex);
            TEXTURE2D(_WakeTex); SAMPLER(sampler_WakeTex);
            float4 _WakeWindow;    // (originX, originZ, size, 0) set by WaterWake
            float3 _SunDir, _SunColor;   // SkyAndTime, as Rally/Sky
            float _SkyDay;
            float _SceneDark;      // 0 day … ~0.9 night (SkyAndTime): the baked sky reflection and the water's own glow fade with the light
            float _RallyNoMirror;  // 1 once QUALITY turns the water reflection off (GameController.Quality): sky only, no land march
            float4 _LakeIce;       // x: lowest frozen lake level (m), y: 1 once set (GameController.LakeIce); unset = no ice; z, w: the ice's age (LakeIce.AgeParams)
            CBUFFER_START(UnityPerMaterial)
            float4 _ShallowColor, _DeepColor, _FoamColor;
            float _DepthFade, _RippleStrength, _Fresnel, _Reflectivity, _FoamDepth, _Flow, _FlowSpeed, _SwellAmp, _SwellLength, _Planar;
            CBUFFER_END

            float4 _TroutRings[4];   // xz, radius (m), strength 0..1 (0 = none)
            float _TroutRingCount;

            // Road tubes a water surface would stand in (World/DryTubes: the sea's plane runs on under the land, Operatunnelen dives through it): no water inside them.
            // _DryTubeA = a straight run's ends (world xz), _DryTubeB = (floor at A, floor at B, half width, top over the floor). As DryTubes.Inside.
            #define MAX_DRY_TUBES 48
            float4 _DryTubeA[MAX_DRY_TUBES];
            float4 _DryTubeB[MAX_DRY_TUBES];
            float4 _DryTubeBox;    // xz bounds of all runs: most pixels skip the loop
            float _DryTubeCount;
            void DryTubeClip(float3 pw)
            {
                int count = (int)_DryTubeCount;
                if (count == 0 || pw.x < _DryTubeBox.x || pw.z < _DryTubeBox.y || pw.x > _DryTubeBox.z || pw.z > _DryTubeBox.w) return;
                for (int k = 0; k < count; k++)
                {
                    float4 a = _DryTubeA[k], b = _DryTubeB[k];
                    float2 ab = a.zw - a.xy, rel = pw.xz - a.xy;
                    float len = max(length(ab), 1e-3), t = dot(rel, ab) / len;
                    if (t < -2.5 || t > len + 2.5 || abs(rel.x * ab.y - rel.y * ab.x) > b.z * len) continue;
                    float over = pw.y - lerp(b.x, b.y, saturate(t / len));
                    if (over > -1 && over < b.w) discard;
                }
            }

            struct Attributes { float3 positionOS : POSITION; float3 normalOS : NORMAL; float2 uv : TEXCOORD0; };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float2 uv : TEXCOORD1;
                float4 screenPos : TEXCOORD2;
                float ice : TEXCOORD3;   // 1 on a frozen lake
            };

            float WindNow() { return _RallyWind.z > 0 ? _RallyWind.z : 3; }   // unset (editor previews): a light breeze

            Varyings Vert(Attributes v)
            {
                Varyings o;
                float3 ws = TransformObjectToWorld(v.positionOS);
                float fade = 0;
                if (_Flow > 0.5)
                {
                    // A stream lies on the ground that is drawn (DrawnGround.hlsl), not on the tile's 8 m heights it was laid out on: beside a road the 1 m ground stood metres
                    // lower, and far away the rings' long triangles do (2026-12-25, Rv13 by Låtefossen: "waterfalls in the air"). Flat across, but on the downhill side
                    // no higher than the ground there. normalOS: xz from the stream's middle to this vertex, y the highest it may stand (under a road beside it).
                    // Only near enough to be seen: a stream 2.4 m wide to 1.3 km, a river to 3.5 km (Water.RiverCap); past that nothing is drawn, nor worked out.
                    float reach = v.normalOS.y > 1.5e5 ? 3500 : 1300, away = distance(ws.xz, _WorldSpaceCameraPos.xz);
                    fade = saturate((reach - away) / (0.15 * reach)) - 1;
                    [branch] if (away < reach)
                    {
                        float f1, f2;
                        float mid = DrawnGround(ws.xz - v.normalOS.xz, f1), here = DrawnGround(ws.xz, f2);
                        if (min(f1, f2) > 0.5) ws.y = min(min(mid, here) + 0.12, v.normalOS.y);   // Water.SurfaceLift
                    }
                    if (v.uv.x < 0.1 || (v.uv.x > 0.9 && v.uv.x < 2)) ws.y -= 0.6;   // the skirts: Water.SkirtDrop
                }
                if (_SwellAmp > 0)
                {
                    // Two long crossing swells: the fjord heaves slowly, the ripples ride on top.
                    float k = 6.2831853 / _SwellLength;
                    ws.y += _SwellAmp * lerp(0.2, 1.3, saturate(WindNow() / 12)) * (sin(ws.x * k + _Time.y * 0.6) * 0.6 + sin((ws.x * 0.4 + ws.z * 0.9) * k * 0.7 + _Time.y * 0.45) * 0.4);
                }
                // Frozen: a lake that can freeze (UV.x), at or above the lowest frozen level; the ice lies IceDrop under the level.
                o.ice = _Flow < 0.5 && _SwellAmp <= 0 && _LakeIce.y > 0.5 && v.uv.x > 0.5 && ws.y >= _LakeIce.x ? 1 : 0;
                ws.y -= 0.15 * o.ice;   // Water.IceDrop
                o.ice += fade;          // a stream: 0 … −1, how far it has faded out
                o.positionWS = ws;
                o.positionCS = TransformWorldToHClip(ws);
                if (_Flow > 0.5)
                {
                    // The ground between two of its points may bulge a little over it: its depth (not its place on the screen) a little nearer the camera (4 m at most: water behind a far ridge must not show through it).
                    float3 toCam = _WorldSpaceCameraPos - ws;
                    float dist = max(length(toCam), 0.01);
                    float4 near = TransformWorldToHClip(ws + toCam / dist * min(min(0.25 + 0.012 * dist, 4), 0.3 * dist));
                    o.positionCS.z = near.z / near.w * o.positionCS.w;
                    if (fade <= -1) o.positionCS = float4(2, 2, 2, 1);   // off the screen
                }
                o.uv = v.uv;
                o.screenPos = ComputeScreenPos(o.positionCS);
                return o;
            }

            float Hash21(float2 p) { p = frac(p * float2(123.34, 456.21)); p += dot(p, p + 45.32); return frac(p.x * p.y); }

            // For the ice's snow and the noise on the water: the hash of whole numbers that does not blow a rounding error up (with Hash21 the same corner came out
            // differently from the two cells beside it on some drivers: snow patches with ruler-straight edges, 2026-12-23).
            float HashCell(float2 c) { float3 q = frac(c.xyx * 0.1031); q += dot(q, q.yzx + 33.33); return frac((q.x + q.y) * q.z); }

            float ValueNoise(float2 p)
            {
                float2 c = floor(p), f = frac(p);
                f = f * f * (3 - 2 * f);
                return lerp(lerp(HashCell(c), HashCell(c + float2(1, 0)), f.x), lerp(HashCell(c + float2(0, 1)), HashCell(c + 1), f.x), f.y);
            }

            // Coarse ground height under a world point (8 m tiles only: two fetches), or -1e5 where no tile is loaded.
            float CoarseGround(float2 wxz)
            {
                float2 local;
                int s = CoarseTile(wxz, local);
                if (s < 0) return -1e5;   // (Mirror stops there: nothing further out is loaded either)
                return SAMPLE_TEXTURE2D_ARRAY_LOD(_HeightsCoarse, sampler_HeightsCoarse, TileUV(local, _AtlasParams.y), s, 0).r;
            }

            // The same with the wood on it for a ray at height y: a shore's trees mirror too (2026-12-23: a still lake showed bare ground and sky where
            // its spruces should stand on their heads). The crown cover is read only where the ray is within a tree's height of the ground.
            float CoarseCanopy(float2 wxz, float y, float level, out float crown)
            {
                float2 local;
                crown = 0;
                int s = CoarseTile(wxz, local);
                if (s < 0) { float f; return FarDrawn(wxz, f) ? f : -1e5; }   // the mountains past the loaded tiles (the far terrain)
                float h = SAMPLE_TEXTURE2D_ARRAY_LOD(_HeightsCoarse, sampler_HeightsCoarse, TileUV(local, _AtlasParams.y), s, 0).r;
                [branch] if (h > level + 0.3 && y < h + 16)
                {
                    crown = smoothstep(0.08, 0.35, SAMPLE_TEXTURE2D_ARRAY_LOD(_CoverAtlas, sampler_CoverAtlas, local / _CoarseWindow.z, s, 0).g);
                    h += crown * (6 + 9 * HashCell(floor(wxz / 4)));   // tops of 6 to 15 m, 4 m apart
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

            // The wind on the water at a point (m/s): the gust there, less on a small lake and behind a shore upwind. A shore, a wood (taken as
            // 8 m) or a hill shelters the water behind it to about 15 times its height: the ground at four distances upwind (8 m tiles), moved about
            // by the gust and a noise so the edge of the lee is ragged, not a line along the shore.
            float WaterWind(float2 xz, float level, float size)
            {
                float gust = RallyGust(xz), u = RallyWindLocal(gust) * lerp(0.6, 1, saturate(size / 500));
                [branch] if (u < 1.3) return u;   // a mirror with or without a lee
                float2 up = RallyWindDir() * (0.5 + 0.5 * gust + 0.3 * ValueNoise(xz / 13) + 0.2 * ValueNoise(xz / 4));
                const float4 reach = float4(40, 90, 160, 270), share = float4(0.35, 0.28, 0.21, 0.16);
                float lee = 0;
                [loop] for (int k = 0; k < 4; k++)
                {
                    float h = CoarseGround(xz - up * reach[k]) - level;
                    lee += share[k] * saturate((h + 8 * saturate(h)) / (reach[k] * 0.05));
                }
                return u * (1 - 0.75 * lee);
            }

            float3 Ripple(float2 uv, float2 dx, float2 dy, float tile)
            {
                return SAMPLE_TEXTURE2D_GRAD(_WaterRipples, sampler_WaterRipples, uv / tile, dx / tile, dy / tile).rgb * 6 - 3;
            }

            // Slopes the wind gives the water (world xz), sigma their spread for what is finer than a pixel, foam 0..1. dx, dy: the wind-frame
            // position's screen derivatives (taken before any branch).
            void WindOnWater(float2 xz, float level, float size, float sea, float2 dx, float2 dy, out float2 slope, out float sigma, out float foam)
            {
                float u = WaterWind(xz, level, size);
                u = max(u, 2.2 * sea);   // the sea and the fjords are never a blank mirror (owner 2026-12-22)
                slope = 0; sigma = 0; foam = 0;
                [branch] if (u <= 1.3) return;
                float2 d = RallyWindDir(), side = float2(-d.y, d.x);
                float2 q = float2(dot(xz, d), dot(xz, side));
                float t = _Time.y;
                // Ripples start at ~1.5 m/s: below, the patch is a mirror. Waves need more wind and room to grow.
                float ruffle = smoothstep(1.3, 2.6, u), room = saturate(size / 1500);
                sigma = ruffle * min(0.055 + 0.0165 * u, 0.27);
                float waves = smoothstep(2.5, 10, u) * lerp(0.35, 1, room);
                float3 r1 = Ripple(q - float2(0.35 * t, 0), dx, dy, 1.7);
                float3 r2 = Ripple(q.yx * float2(-1, 1) * 0.12 + q * 0.99 - float2(1.1 * t, 0.1 * t), dx, dy, 8.3);
                // The large waves 20 degrees off, so the two tiles' repeats do not line up into combed streaks.
                float2x2 turn = float2x2(0.94, -0.342, 0.342, 0.94);
                float3 r3 = Ripple(mul(turn, q) + float2(-2.8 * t, 0.25 * t), mul(turn, dx), mul(turn, dy), 43);
                r3.xy = mul(r3.xy, turn);
                float2 s = sigma * (r1.xy * 0.6 + r2.xy * lerp(0.45, 0.65, waves) + r3.xy * 0.95 * waves);
                slope = s.x * d + s.y * side;
                // Whitecaps (Monahan and O'Muircheartaigh 1980: ~0.5 % of the sea at 8 m/s, 2 % at 12): on the crests where two waves meet.
                float cap = saturate((u - 6.5) / 9) * saturate((size - 300) / 900);
                if (cap > 0)
                {
                    float crest = (r2.z + r3.z) * 0.7071 + 0.35 * r1.z;
                    float edge = lerp(2.7, 1.35, cap);
                    foam = smoothstep(edge, edge + 0.6, crest) * 0.85 + 0.05 * cap * cap;
                }
            }

            // Rings round a rising trout: a packet of three waves widening from where it broke the surface.
            float2 TroutSlope(float2 xz)
            {
                float2 s = 0;
                [loop] for (int k = 0; k < 4; k++)
                {
                    float2 v = xz - _TroutRings[k].xy;
                    float r = length(v), e = (r - _TroutRings[k].z) / 0.42;
                    if (_TroutRings[k].w <= 0 || abs(e) > 2) continue;
                    s += v / max(r, 0.05) * (sin(e * 5.5) * exp(-e * e) * 0.3 * _TroutRings[k].w);
                }
                return s;
            }

            // A frozen lake: snow drifts with wind-swept streaks of bare blue-grey ice (more of them the less snow the season has
            // at this height: all bare ice without snow, and the first month after the lake froze), lit like the ground, the bare ice glossy; fades where the shore rises above it.
            half4 IceFrag(Varyings i, float depth)
            {
                float2 p = i.positionWS.xz;
                float2 w = float2(p.x * 0.8 + p.y * 0.6, p.y * 0.8 - p.x * 0.6);   // streaks along the prevailing south-westerly
                float n = ValueNoise(float2(w.x / 70, w.y / 16)) * 0.55 + ValueNoise(float2(w.x / 26, w.y / 6) + 17.3) * 0.3 + ValueNoise(p / 3) * 0.15;
                float age = min(_LakeIce.w, _LakeIce.z + 0.045 * max(0, i.positionWS.y));   // days, LakeIce.AgeFromParams (DaysPer100m)
                float snow = RallySnowCover(i.positionWS.y) * smoothstep(26, 46, age);          // LakeIce.SnowShare
                float edge = lerp(1.1, 0.36, snow);                 // bare where the streak noise is under it
                float bare = 1 - smoothstep(edge - 0.05, edge + 0.05, n);
                float fine = ValueNoise(p * 0.9);
                float3 snowCol = float3(0.86, 0.89, 0.93) * (0.94 + 0.08 * fine);
                float3 iceCol = lerp(float3(0.30, 0.40, 0.47), float3(0.17, 0.24, 0.30), ValueNoise(p / 9 + 3.1));   // grey-blue, darker clear patches
                iceCol = lerp(iceCol, float3(0.55, 0.62, 0.68), 0.35 * smoothstep(0.6, 0.9, ValueNoise(float2(w.x / 2, w.y * 1.5))));   // frosted scratches
                float3 albedo = lerp(snowCol, iceCol, bare);
                Light light = GetMainLight(TransformWorldToShadowCoord(i.positionWS));
                float3 ambient = SampleSH(float3(0, 1, 0));
                float shadow = light.shadowAttenuation;
                float3 color = albedo * (light.color * saturate(light.direction.y) * shadow + ambient);
                float3 view = normalize(_WorldSpaceCameraPos - i.positionWS);
                float fresnel = 0.02 + 0.98 * pow(1 - saturate(view.y), 5);
                float3 sky = lerp(unity_FogColor.rgb, unity_FogColor.rgb * float3(0.55, 0.72, 1.0), 0.3);
                float spec = pow(saturate(dot(float3(0, 1, 0), normalize(light.direction + view))), 90) * shadow;
                color += bare * (sky * fresnel * 0.6 + light.color * spec * 0.5);
                color = MixFog(color, ComputeFogFactor(TransformWorldToHClip(i.positionWS).z));
                return half4(color, saturate(depth / 0.1));
            }

            float FallStreak(float2 q) { return ValueNoise(q) * 0.6 + ValueNoise(q * float2(2.3, 2) + 5.1) * 0.4; }

            half4 Frag(Varyings i) : SV_Target
            {
                DryTubeClip(i.positionWS);
                float2 screenUV = i.screenPos.xy / i.screenPos.w;
                // Water depth from the scene depth under this pixel (the ground drawn before the transparents).
                float sceneEye = LinearEyeDepth(SampleSceneDepth(screenUV), _ZBufferParams);
                float waterEye = LinearEyeDepth(i.positionCS.z, _ZBufferParams);
                float depth = max(0, sceneEye - waterEye);
                float2 wdir = RallyWindDir();
                float2 wq = float2(dot(i.positionWS.xz, wdir), dot(i.positionWS.xz, float2(-wdir.y, wdir.x))), dx = ddx(wq), dy = ddy(wq);
                float2 flow = float2(i.uv.x * 2, i.uv.y - _Time.y * _FlowSpeed) * 4, fdx = ddx(float2(i.uv.x * 8, i.uv.y * 4)), fdy = ddy(float2(i.uv.x * 8, i.uv.y * 4));
                [branch] if (i.ice > 0.5) return IceFrag(i, depth);
                float sea = _SwellAmp > 0 ? 1 : 0;
                float wind = WindNow();
                float2 slope = 0; float sigma = 0, caps = 0;
                [branch] if (_Flow > 0.5)
                {
                    // Rivers keep their flow: ripples running with the ribbon (v), whatever the wind.
                    float3 r1 = Ripple(flow.yx, fdx.yx, fdy.yx, 9), r2 = Ripple(flow.yx * 0.93 + 3.7, fdx.yx, fdy.yx, 4.1);
                    slope = (r1.yx + r2.yx) * 0.12 * _RippleStrength;
                    sigma = 0.17 * _RippleStrength;
                }
                else if (wind * 1.55 > 1.2 || sea > 0.5)
                    WindOnWater(i.positionWS.xz, i.positionWS.y, sea > 0.5 ? 5000 : i.uv.y, sea, dx, dy, slope, sigma, caps);
                float ruffled = saturate(sigma * 12);
                // Still water is not glass: long, millimetre-high undulations let the mirrored shore breathe.
                float2 w1 = float2(0.21, 0.13), w2 = float2(-0.09, 0.27);
                slope += (w1 * cos(dot(i.positionWS.xz, w1) + _Time.y * 0.5) + w2 * cos(dot(i.positionWS.xz, w2) - _Time.y * 0.41)) * 0.006;
                [branch] if (_TroutRingCount > 0.5) slope += TroutSlope(i.positionWS.xz);
                float3 n = normalize(float3(-slope.x, 1, -slope.y));
                float3 view = normalize(_WorldSpaceCameraPos - i.positionWS);
                // Seen low, from a car, a flat surface mirrors ~90 % of a pale sky; the slopes of rough water turn towards the eye, so it mirrors
                // about a third, from higher in the sky, and the dark water shows. That is what makes a gust dark and a calm shiny.
                float ndv = saturate(dot(n, view));
                ndv = sqrt(ndv * ndv + sigma * sigma);
                float fresnel = _Reflectivity * (0.02 + 0.98 * pow(1 - saturate(ndv), _Fresnel));   // Schlick (_Fresnel 5)
                float3 reflDir = reflect(-view, n);
                reflDir.y = abs(reflDir.y) + 1.7 * sigma;
                reflDir = normalize(reflDir);
                Light light = GetMainLight(TransformWorldToShadowCoord(i.positionWS));
                float3 ambient = SampleSH(float3(0, 1, 0));
                float lit = 1 - _SceneDark;
                // The sky in the water follows the live scene: the fog colour at the horizon (time of day, weather), deeper
                // overhead; the land is marched with a calmer normal so the shores mirror as shapes, not noise.
                float3 skyH = unity_FogColor.rgb, skyZ = unity_FogColor.rgb * float3(0.55, 0.72, 1.0);
                // A low sun: the horizon's fog colour turns a dull brown in the evening haze (Mjøsa at 19:30 mirrored mud, 2026-12-12),
                // while the sky the water really mirrors there is pale and bright: towards a cooler grey of the same light, +30 %.
                float lowSun = saturate(1 - light.direction.y * 4) * saturate(light.direction.y * 20 + 1) * lit;
                float skyLum = dot(skyH, float3(0.2126, 0.7152, 0.0722));
                skyH = lerp(skyH, max(skyH, skyLum * float3(0.86, 0.97, 1.12)) * 1.3, 0.6 * lowSun);
                float3 calm = normalize(float3(n.x, n.y * lerp(1, 2.9, ruffled), n.z));
                float3 rCalm = reflect(-view, calm); rCalm.y = abs(rCalm.y) + 0.8 * sigma; rCalm = normalize(rCalm);
                float dither = frac(52.9829189 * frac(dot(i.positionCS.xy, float2(0.06711056, 0.00583715))));
                // The march only where the reflection shows (Fresnel over ~4 %: a few hundred metres out and further from a car).
                bool march = fresnel > 0.04 && _RallyNoMirror < 0.5;
                float3 skyOnly = 0;
                [branch] if (!march || ruffled > 0) skyOnly = WaterSky(reflDir, skyH, skyZ, light, lowSun);
                // A real branch (a ?: on vectors may evaluate both sides); _RallyNoMirror is uniform, so it is coherent.
                float3 sky = skyOnly;
                [branch] if (march)
                {
                    float4 land = Mirror(i.positionWS, rCalm, light, ambient, dither, sigma);
                    float3 up = WaterSky(rCalm, skyH, skyZ, light, lowSun);
                    [branch] if (ruffled < 0.5 && land.a < 1) up = lerp(WaterClouds(up, rCalm), up, ruffled * 2);
                    sky = lerp(lerp(up, land.rgb, land.a), skyOnly, 0.35 * ruffled);
                }
                if (_Planar > 0.5) sky = SAMPLE_TEXTURE2D(_PlanarTex, sampler_PlanarTex, float2(1 - screenUV.x, screenUV.y) + n.xz * 0.03).rgb;
                float fade = 1 - exp(-(_Flow > 0.5 ? max(0, sceneEye + TransformWorldToView(i.positionWS).z) : depth) / _DepthFade);   // (a stream's own depth is pulled nearer: Vert)
                // The sea over the DTM's 0 m has no mapped depth: it is deep (Water.WaterAt counts it so too), never a view of the bed.
                float bedY = lerp(_WorldSpaceCameraPos.y, i.positionWS.y, sceneEye / max(waterEye, 1e-3));
                if (_SwellAmp > 0) fade = max(fade, 1 - smoothstep(0.02, 0.2, bedY));
                // A lake's bed is the height model's water surface, half a metre down (Water.LowerBeds): that deep means unknown, so deep water,
                // not a stony floor seen all the way across.
                else if (_Flow < 0.5) fade = max(fade, smoothstep(0.2, 0.46, i.positionWS.y - bedY));
                float4 water = lerp(_ShallowColor, _DeepColor, fade);
                float3 halfDir = normalize(light.direction + view);
                float gloss = clamp(2 / (sigma * sigma + 0.0005), 40, 4000);   // the sun: a small disc in a mirror, a wide glitter on waves
                float spec = pow(saturate(dot(n, halfDir)), gloss) * (0.4 + min(gloss, 900) * 0.0033) * light.shadowAttenuation;
                // The body: light into the water from the sun and the sky (the ambient probe: dark at dusk and night).
                float3 color = water.rgb * (ambient + light.color * saturate(light.direction.y) * light.shadowAttenuation * 0.5) + sky * fresnel + light.color * spec;
                // Foam: shore line, wake, and a little noise in both.
                float noise = ValueNoise(i.positionWS.xz * 3 + _Time.y * 0.8);   // (was a hash per 33 cm cell: square tiles of foam close up)
                float shore = saturate(1 - depth / _FoamDepth) * (0.5 + 0.5 * noise) * ruffled;   // no lapping in a calm
                float2 wakeUV = (i.positionWS.xz - _WakeWindow.xy) / _WakeWindow.z;
                float wake = all(wakeUV > 0) && all(wakeUV < 1) ? SAMPLE_TEXTURE2D(_WakeTex, sampler_WakeTex, wakeUV).r : 0;
                float foam = saturate(shore + caps + wake * (0.7 + 0.3 * noise));
                color = lerp(color, _FoamColor.rgb * lit, foam);
                float alpha = saturate(lerp(water.a, 1, max(fresnel, foam)) * saturate(depth / 0.15));   // vanish at the water line
                [branch] if (_Flow > 0.5)
                {
                    // Steep water is white: from about 20° streaks of foam, from 45° a fall (a stream down a cliff mirrored the sky like a strip of glass).
                    float3 face = cross(ddy(i.positionWS), ddx(i.positionWS));
                    float steep = 1 - abs(face.y) / max(length(face), 1e-6);
                    bool area = i.uv.x > 2;   // a river area's steep part (Water.AreaUv): no banks
                    float fall = smoothstep(0.05, 0.28, steep) * (area ? 1 : smoothstep(0.24, 0.36, i.uv.x) * smoothstep(0.76, 0.64, i.uv.x));
                    // Streaks run down the slope: along the stream's own line, or on a river area straight down, laid from the side its rock faces.
                    float2 still = area ? float2(i.positionWS.x * 1.3, -i.positionWS.y * 1.2) : float2(i.uv.x * 9, i.uv.y * 0.9), run = float2(0, frac(_Time.y / 64) * 64 * 1.75);
                    float streak = FallStreak(still - run);
                    [branch] if (area) streak = lerp(streak, FallStreak(float2(i.positionWS.z * 1.3, still.y) - run), smoothstep(0.35, 0.65, abs(face.x) / max(abs(face.x) + abs(face.z), 1e-6)));
                    float white = fall * lerp(smoothstep(0.35, 0.85, streak), 1, 0.35 + 0.5 * saturate(2 * steep));
                    float3 falling = float3(0.80, 0.86, 0.89) * (0.6 + 0.4 * streak);
                    // Deep winter (the snow lies closed): the steep parts stand as ice, bluish in its hollows; what runs flat stays open, as the car finds it.
                    float frozen = smoothstep(0.75, 1, RallySnowCover(i.positionWS.y));
                    [branch] if (frozen > 0)
                    {
                        float column = ValueNoise(still * float2(1.6, 0.35) + 31.7);
                        falling = lerp(falling, lerp(float3(0.42, 0.59, 0.68), float3(0.84, 0.90, 0.94), smoothstep(0.2, 0.75, column)), frozen);
                        white = lerp(white, fall, frozen);
                    }
                    color = lerp(color, falling * (ambient + light.color * light.shadowAttenuation * 0.5), white);
                    alpha = max(alpha * (1 - smoothstep(0.05, 0.28, steep)), white * 0.95) * (1 + i.ice);
                }
                color = MixFog(color, ComputeFogFactor(TransformWorldToHClip(i.positionWS).z));
                return half4(color, alpha);
            }
            ENDHLSL
        }
    }
}
