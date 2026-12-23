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
// Target 3.5: nothing here needs more, and 4.5 would mean GLES 3.1, which WebGL 2 does not have.
Shader "Rally/Water"
{
    Properties
    {
        _ShallowColor ("Shallow", Color) = (0.25, 0.62, 0.66, 0.55)
        _DeepColor ("Deep", Color) = (0.03, 0.12, 0.18, 0.95)
        _DepthFade ("Depth fade (m)", Float) = 3.5
        _NormalMap ("Ripple normals", 2D) = "bump" {}
        _Ripple1 ("Layer 1: tiling xy, scroll zw (m/s)", Vector) = (0.08, 0.08, 0.02, 0.015)
        _Ripple2 ("Layer 2: tiling xy, scroll zw (m/s)", Vector) = (0.21, 0.19, -0.03, 0.02)
        _RippleStrength ("Ripple strength", Range(0, 1)) = 0.35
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
            #include "SnowSeason.hlsl"

            TEXTURE2D(_NormalMap); SAMPLER(sampler_NormalMap);
            TEXTURE2D(_PlanarTex); SAMPLER(sampler_PlanarTex);
            TEXTURE2D(_WakeTex); SAMPLER(sampler_WakeTex);
            float4 _WakeWindow;    // (originX, originZ, size, 0) set by WaterWake
            float _SceneDark;      // 0 day … ~0.9 night (SkyAndTime): the baked sky reflection and the water's own glow fade with the light
            float _RallyNoMirror;  // 1 once QUALITY turns the water reflection off (GameController.Quality): sky only, no land march
            float4 _LakeIce;       // x: lowest frozen lake level (m), y: 1 once set (GameController.LakeIce); unset = no ice; z, w: the ice's age (LakeIce.AgeParams)
            CBUFFER_START(UnityPerMaterial)
            float4 _ShallowColor, _DeepColor, _Ripple1, _Ripple2, _FoamColor, _NormalMap_ST;
            float _DepthFade, _RippleStrength, _Fresnel, _Reflectivity, _FoamDepth, _Flow, _FlowSpeed, _SwellAmp, _SwellLength, _Planar;
            CBUFFER_END

            struct Attributes { float3 positionOS : POSITION; float2 uv : TEXCOORD0; };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float2 uv : TEXCOORD1;
                float4 screenPos : TEXCOORD2;
                float ice : TEXCOORD3;   // 1 on a frozen lake
            };

            Varyings Vert(Attributes v)
            {
                Varyings o;
                float3 ws = TransformObjectToWorld(v.positionOS);
                if (_SwellAmp > 0)
                {
                    // Two long crossing swells: the fjord heaves slowly, the ripples ride on top.
                    float k = 6.2831853 / _SwellLength;
                    ws.y += _SwellAmp * (sin(ws.x * k + _Time.y * 0.6) * 0.6 + sin((ws.x * 0.4 + ws.z * 0.9) * k * 0.7 + _Time.y * 0.45) * 0.4);
                }
                // Frozen: a lake that can freeze (UV.x), at or above the lowest frozen level; the ice lies IceDrop under the level.
                o.ice = _Flow < 0.5 && _SwellAmp <= 0 && _LakeIce.y > 0.5 && v.uv.x > 0.5 && ws.y >= _LakeIce.x ? 1 : 0;
                ws.y -= 0.15 * o.ice;   // Water.IceDrop
                o.positionWS = ws;
                o.positionCS = TransformWorldToHClip(ws);
                o.uv = v.uv;
                o.screenPos = ComputeScreenPos(o.positionCS);
                return o;
            }

            float Hash21(float2 p) { p = frac(p * float2(123.34, 456.21)); p += dot(p, p + 45.32); return frac(p.x * p.y); }

            // Coarse ground height under a world point (8 m tiles only: two fetches), or -1e5 where no tile is loaded.
            float CoarseGround(float2 wxz)
            {
                float2 local;
                int s = CoarseTile(wxz, local);
                if (s < 0) return -1e5;   // (Mirror stops there: nothing further out is loaded either)
                return SAMPLE_TEXTURE2D_ARRAY_LOD(_HeightsCoarse, sampler_HeightsCoarse, TileUV(local, _AtlasParams.y), s, 0).r;
            }

            // The land a reflected ray meets at distance th, climbing to height hit: a dark shore green turning to grey
            // rock and the season's snow with height, lit like the terrain, fogged over half the reflected path (the full
            // scene fog made the mirrored mountains the colour of the sky; the camera-to-water part is fogged by MixFog).
            float3 MirrorLand(float th, float hit, float base, Light light, float3 ambient)
            {
                float3 land = lerp(float3(0.040, 0.058, 0.030), float3(0.085, 0.085, 0.080), saturate((hit - base) / 450));
                land = lerp(land, float3(0.70, 0.73, 0.78), RallySnowCover(hit) * 0.85);
                float3 lit = land * (light.color * saturate(light.direction.y) * 0.6 + ambient);
                return lerp(unity_FogColor.rgb, lit, ComputeFogIntensity(ComputeFogFactorZ0ToFar(th * 0.5)));
            }

            // The low sun's glow in the reflected sky (2026-12-12, tasks/plan_20261212_shores.md): at a low sun the sky near it is far
            // brighter than the horizon's fog colour, and a lake under it shines; lowSun = 1 at the horizon, 0 from ~15° up.
            float3 SunGlow(float3 r, Light light, float lowSun)
            {
                return light.color * (pow(saturate(dot(r, light.direction)), 12) * 0.9 + pow(saturate(dot(r, light.direction)), 3) * 0.15) * lowSun;
            }

            // What the water mirrors along r from p: the land where the ray passes under the heightmap, else the sky.
            // 17 steps growing ×1.62 from 1.5 m to ~3.4 km (stopping where no tile is loaded), started at a per-pixel
            // dither; a hit is refined by the secant between the last two samples. The first ~60 m read the drawn ground (the
            // 1 m tiles where there are some: a bank a few metres off), further out the 8 m coarse tiles (2026-12-12: it began at
            // ~4 m on the coarse ground and missed the near shore). A near miss counts in part (a cone of
            // ~0.6°: the highest ground over the ray relative to its distance), so a ridge mirrors with a soft edge
            // instead of stair steps between the samples.
            float3 Mirror(float3 p, float3 r, float3 skyH, float3 skyZ, Light light, float3 ambient, float dither, float lowSun)
            {
                float3 sky = lerp(skyH, skyZ, sqrt(saturate(r.y))) + SunGlow(r, light, lowSun);
                const float cone = 0.011;
                float t = 1.5 * (0.7 + 0.6 * dither), tPrev = 0, dPrev = -1;
                float best = -1, bestT = 0, bestH = 0;   // the nearest miss: (ground − ray) / distance, where, how high
                [loop] for (int k = 0; k < 17; k++)
                {
                    float3 q = p + r * t;
                    float found = 1;
                    float g = t < 60 ? GroundHeight(q.xz, found) : CoarseGround(q.xz);
                    if (found < 0.5) g = -1e5;
                    if (g < -1e4) break;
                    float d = g - q.y;   // > 0: the ray is under the ground
                    if (d > 0)
                    {
                        float th = k > 0 ? lerp(tPrev, t, saturate(-dPrev / max(d - dPrev, 1e-3))) : t;
                        return MirrorLand(th, p.y + r.y * th, p.y, light, ambient);
                    }
                    if (d / t > best) { best = d / t; bestT = t; bestH = g; }
                    tPrev = t; dPrev = d;
                    t *= 1.62;
                }
                float near = smoothstep(-cone, 0, best);
                return near > 0 ? lerp(sky, MirrorLand(bestT, bestH, p.y, light, ambient), near) : sky;
            }

            // For the ice's snow: the hash of whole numbers that does not blow a rounding error up (with Hash21 the same corner came out
            // differently from the two cells beside it on some drivers: snow patches with ruler-straight edges, 2026-12-23).
            float HashCell(float2 c) { float3 q = frac(c.xyx * 0.1031); q += dot(q, q.yzx + 33.33); return frac((q.x + q.y) * q.z); }

            float ValueNoise(float2 p)
            {
                float2 c = floor(p), f = frac(p);
                f = f * f * (3 - 2 * f);
                return lerp(lerp(HashCell(c), HashCell(c + float2(1, 0)), f.x), lerp(HashCell(c + float2(0, 1)), HashCell(c + 1), f.x), f.y);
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

            half4 Frag(Varyings i) : SV_Target
            {
                float2 screenUV = i.screenPos.xy / i.screenPos.w;
                // Water depth from the scene depth under this pixel (the ground drawn before the transparents).
                float sceneEye = LinearEyeDepth(SampleSceneDepth(screenUV), _ZBufferParams);
                float waterEye = LinearEyeDepth(i.positionCS.z, _ZBufferParams);
                float depth = max(0, sceneEye - waterEye);
                [branch] if (i.ice > 0.5) return IceFrag(i, depth);
                // Ripple UVs: world-planar for lakes and sea, ribbon-aligned (flowing along v) for rivers.
                float2 base = _Flow > 0.5 ? float2(i.uv.x * 2, i.uv.y - _Time.y * _FlowSpeed) * 4 : i.positionWS.xz;
                float2 uv1 = base * _Ripple1.xy + _Time.y * _Ripple1.zw;
                float2 uv2 = base * _Ripple2.xy + _Time.y * _Ripple2.zw;
                float3 n1 = UnpackNormal(SAMPLE_TEXTURE2D(_NormalMap, sampler_NormalMap, uv1));
                float3 n2 = UnpackNormal(SAMPLE_TEXTURE2D(_NormalMap, sampler_NormalMap, uv2));
                float3 n = normalize(float3((n1.xy + n2.xy) * _RippleStrength, 1)).xzy;   // tangent z → world y
                float3 view = normalize(_WorldSpaceCameraPos - i.positionWS);
                // The sea is never a mirror (owner 2026-12-22: "it looks like the fjords are frozen"): seen low, from a car, a flat surface
                // mirrors ~90 % of a pale winter sky and white mountains. Real waves turn towards the eye (mean slope ~0.18), so the open
                // sea and the fjords mirror about a third, from higher in the sky, and the dark water shows. Lakes stay calm.
                float sea = _SwellAmp > 0 ? 1 : 0;
                float ndv = saturate(dot(n, view));
                ndv = lerp(ndv, sqrt(ndv * ndv + 0.18 * 0.18), sea);
                float fresnel = _Reflectivity * (0.02 + 0.98 * pow(1 - saturate(ndv), _Fresnel));   // Schlick (_Fresnel 5)
                float3 reflDir = reflect(-view, n);
                reflDir.y = abs(reflDir.y) + 0.3 * sea;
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
                float3 calm = normalize(float3(n.x * 0.35, 1, n.z * 0.35));
                float3 rCalm = reflect(-view, calm); rCalm.y = abs(rCalm.y);
                float dither = frac(52.9829189 * frac(dot(i.positionCS.xy, float2(0.06711056, 0.00583715))));
                // The march only where the reflection shows (Fresnel over ~4 %: a few hundred metres out and further from a car).
                float3 skyOnly = lerp(skyH, skyZ, sqrt(reflDir.y)) + SunGlow(reflDir, light, lowSun);
                // A real branch (a ?: on vectors may evaluate both sides); _RallyNoMirror is uniform, so it is coherent.
                float3 sky = skyOnly;
                [branch] if (fresnel > 0.04 && _RallyNoMirror < 0.5) sky = lerp(Mirror(i.positionWS, rCalm, skyH, skyZ, light, ambient, dither, lowSun), skyOnly, 0.25);
                if (_Planar > 0.5) sky = SAMPLE_TEXTURE2D(_PlanarTex, sampler_PlanarTex, float2(1 - screenUV.x, screenUV.y) + n.xz * 0.03).rgb;
                float fade = 1 - exp(-depth / _DepthFade);
                // The sea over the DTM's 0 m has no mapped depth: it is deep (Water.WaterAt counts it so too), never a view of the bed.
                float bedY = lerp(_WorldSpaceCameraPos.y, i.positionWS.y, sceneEye / max(waterEye, 1e-3));
                if (_SwellAmp > 0) fade = max(fade, 1 - smoothstep(0.02, 0.2, bedY));
                float4 water = lerp(_ShallowColor, _DeepColor, fade);
                float3 halfDir = normalize(light.direction + view);
                float spec = pow(saturate(dot(n, halfDir)), 180) * light.shadowAttenuation;
                // The body: light into the water from the sun and the sky (the ambient probe: dark at dusk and night).
                float3 color = water.rgb * (ambient + light.color * saturate(light.direction.y) * light.shadowAttenuation * 0.5) + sky * fresnel + light.color * spec;
                // Foam: shore line, wake, and a little noise in both.
                float noise = Hash21(floor(i.positionWS.xz * 3 + _Time.y * 2));
                float shore = saturate(1 - depth / _FoamDepth) * (0.5 + 0.5 * noise);
                float2 wakeUV = (i.positionWS.xz - _WakeWindow.xy) / _WakeWindow.z;
                float wake = all(wakeUV > 0) && all(wakeUV < 1) ? SAMPLE_TEXTURE2D(_WakeTex, sampler_WakeTex, wakeUV).r : 0;
                float foam = saturate(shore + wake * (0.7 + 0.3 * noise));
                color = lerp(color, _FoamColor.rgb * lit, foam);
                float alpha = saturate(lerp(water.a, 1, max(fresnel, foam)) * saturate(depth / 0.15));   // vanish at the water line
                color = MixFog(color, ComputeFogFactor(TransformWorldToHClip(i.positionWS).z));
                return half4(color, alpha);
            }
            ENDHLSL
        }
    }
}
