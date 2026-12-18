// Outdoor sports areas (World/Sports: SportsMesh.Ground, tasks/plan_20261217_sports_areas.md): a grid patch of the area (roads cut out) laid
// on the drawn ground in the vertex shader (TerrainGround.hlsl, as the shore band) a few centimetres up. UV0 = the point in the area's frame
// (u along the long side, v across, metres from the centre) and the frame's half length / width; UV1 = (summer marking, surface, winter
// marking or 0 for no ice, lanes). The surface (grass mown in stripes, artificial turf, tartan, gravel, clay, asphalt, concrete, sand) and
// the markings (football, athletics lanes, the speed-skating oval, bandy, ice hockey, tennis, courts) are drawn here; lines are
// antialiased by their screen size and fade out under a pixel. In winter (the season's snow cover at this height, SnowSeason.hlsl) an ice
// area is ice with its winter markings and the rest takes the snow. Opaque; lit like the shore (sun with shadows, ambient, fog). Target 3.5.
Shader "Rally/Sports"
{
    Properties
    {
        _Lift ("Lift over the ground (m)", Float) = 0.06
        _SnowColor ("Snow (no terrain albedo array)", Color) = (0.80, 0.82, 0.86, 1)
        [NoScaleOffset] _Albedo ("Terrain ground layers (copied from the terrain material: the snow slice)", 2DArray) = "" {}
        _Tiling ("Texture metres per repeat (the terrain's)", Float) = 6
        _HasAlbedo ("Albedo array set", Float) = 0
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry+10" }
        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            ZWrite On
            ZTest LEqual
            Cull Back
            Offset -1, -2
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _SHADOWS_SOFT
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "../../Shaders/TerrainGround.hlsl"
            #include "../../Shaders/SnowSeason.hlsl"
            #include "../../Shaders/Foliage.hlsl"

            CBUFFER_START(UnityPerMaterial)
            float _Lift, _Tiling, _HasAlbedo;
            float4 _SnowColor;
            CBUFFER_END
            TEXTURE2D_ARRAY(_Albedo); SAMPLER(sampler_Albedo);
            #define SNOW_SLICE 7          // LandcoverSplat.LayerSnow
            #define SNOW_SCALE 2.0        // TerrainClipmap LayerScale[7]
            #define VERGE_PERIOD 8192.0   // TerrainClipmap: the UTM-anchored noise period

            struct Attributes { float3 positionOS : POSITION; float4 frame : TEXCOORD0; float4 look : TEXCOORD1; };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                float4 frame : TEXCOORD2;
                nointerpolation float4 look : TEXCOORD3;
                float live : TEXCOORD4;
            };

            Varyings Vert(Attributes v)
            {
                Varyings o;
                float3 ws = TransformObjectToWorld(float3(v.positionOS.x, 0, v.positionOS.z));
                float found, f1;
                float h = GroundHeight(ws.xz, found);
                float hx = GroundHeight(ws.xz + float2(1, 0), f1), hz = GroundHeight(ws.xz + float2(0, 1), f1);
                ws.y = h + _Lift;
                o.positionWS = ws;
                o.normalWS = normalize(float3(h - hx, 1, h - hz));
                o.positionCS = TransformWorldToHClip(ws);
                o.frame = v.frame;
                o.look = v.look;
                o.live = found;
                return o;
            }

            float Hash21(float2 p) { p = frac(p * float2(123.34, 456.21)); p += dot(p, p + 45.32); return frac(p.x * p.y); }
            float ValueNoise(float2 p)
            {
                float2 c = floor(p), f = frac(p);
                f = f * f * (3 - 2 * f);
                return lerp(lerp(Hash21(c), Hash21(c + float2(1, 0)), f.x), lerp(Hash21(c + float2(0, 1)), Hash21(c + 1), f.x), f.y);
            }

            // A painted line of width w (m) centred where d = 0: antialiased by the pixel's size in metres (gPx, set once per fragment outside
            // any branch: WGSL allows derivatives in uniform control flow only), fading out once thinner than a pixel.
            static float gPx;
            float Line(float d, float w)
            {
                return saturate((w * 0.5 - abs(d)) / gPx + 0.5) * saturate(w / gPx);
            }
            // The outline of a box |u| <= a, |v| <= b, and a circle.
            float Box(float2 p, float2 half, float w) { float2 q = abs(p) - half; float d = max(q.x, q.y); return Line(d, w) * step(min(-q.x, -q.y), w); }
            float Ring(float2 p, float r, float w) { return Line(length(p) - r, w); }
            // The distance inward from the outer edge of the frame's stadium shape (two half circles joined by the straights).
            float OvalIn(float2 uv, float2 half)
            {
                float r = half.y, s = max(half.x - half.y, 0);
                float2 q = float2(max(abs(uv.x) - s, 0), uv.y);
                return r - length(q);
            }

            // Football (IFAB Law 1), scaled to the frame for small pitches: touch and goal lines, halfway line, centre circle, penalty and
            // goal areas, spots. The lines stand 1 m inside the frame (the mapped area takes in the run-off).
            float Football(float2 p, float2 half)
            {
                float2 f = max(half - 1.0, 1);
                float k = saturate(f.x / 52.5);   // 1 on a full pitch, less on 7- and 5-a-side
                float w = 0.12;
                float m = Box(p, f, w) + Line(p.x, w) * step(abs(p.y), f.y) + Ring(p, 9.15 * k, w) + step(length(p), 0.2);
                // penalty area 16.5 m deep, 40.3 m wide; goal area 5.5 by 18.3 m; penalty spot 11 m
                m += Box(float2(abs(p.x) - f.x + 8.25 * k, p.y), float2(8.25 * k, min(20.15 * k, f.y)), w);
                m += Box(float2(abs(p.x) - f.x + 2.75 * k, p.y), float2(2.75 * k, min(9.16 * k, f.y)), w);
                m += step(length(float2(abs(p.x) - f.x + 11 * k, p.y)), 0.2);
                return saturate(m);
            }
            float Tennis(float2 p, float2 half)
            {
                float w = 0.05;
                float m = Box(p, float2(11.885, 5.485), w) + Line(abs(p.y) - 4.115, w) * step(abs(p.x), 11.885)
                        + Line(abs(p.x) - 6.4, w) * step(abs(p.y), 4.115) + Line(p.y, w) * step(abs(p.x), 6.4) + Line(p.x, 0.1) * step(abs(p.y), 6.4);
                return saturate(m);
            }
            float Court(float2 p, float2 half)
            {
                float2 f = max(half - 1.0, 1);
                return saturate(Box(p, f, 0.05) + Line(p.x, 0.05) * step(abs(p.y), f.y) + Ring(p, min(1.8, f.y * 0.4), 0.05));
            }
            // Bandy (red lines, FIB): the outline, centre line and circle, the penalty arcs (17 m) and the goal areas.
            float Bandy(float2 p, float2 half)
            {
                float2 f = max(half - 1.0, 1);
                float k = saturate(f.x / 50);
                float w = 0.15;
                float m = Box(p, f, w) + Line(p.x, w) * step(abs(p.y), f.y) + Ring(p, 5 * k, w);
                float2 g = float2(abs(p.x) - f.x, p.y);
                m += Line(length(g) - 17 * k, w) * step(g.x, 0) * step(abs(p.y), f.y);
                return saturate(m);
            }
            // Ice hockey (IIHF): red centre and goal lines, blue lines, the centre circle.
            float3 Hockey(float2 p, float2 half, out float m)
            {
                float L = half.x;
                float red = Line(p.x, 0.3) + Line(abs(p.x) - (L - 4), 0.05) + Ring(p, 4.5, 0.05);
                float blue = Line(abs(p.x) - L * 0.29, 0.3);
                m = saturate(red + blue) * step(abs(p.y), half.y - 0.3);
                return blue > red ? float3(0.05, 0.15, 0.55) : float3(0.7, 0.05, 0.05);
            }
            // Athletics: lane lines every 1.22 m inward from the outer edge, the finish line at the end of the home straight.
            float Lanes(float2 p, float2 half, float lane, float n, float w)
            {
                float d = OvalIn(p, half);
                float k = d / lane;
                float lines = Line((frac(k + 0.5) - 0.5) * lane, w) * step(k, n + 0.05) * step(-0.05, k);
                float s = max(half.x - half.y, 0);
                float finish = Line(p.x - s, w) * step(p.y, 0) * step(d, n * lane);
                return saturate(lines + finish);
            }

            float3 Surface(int kind, float2 xz, float2 uv)
            {
                float n = ValueNoise(xz / 1.7), g = Hash21(floor(xz * 20));
                if (kind == 0) return lerp(float3(0.11, 0.20, 0.06), float3(0.15, 0.25, 0.08), n) * (0.92 + 0.12 * g)
                                   * (abs(frac(uv.x / 10) - 0.5) < 0.25 ? 1.0 : 0.88);                              // grass, mown in 5 m stripes
                if (kind == 1) return lerp(float3(0.07, 0.21, 0.08), float3(0.09, 0.25, 0.10), n) * (0.94 + 0.08 * g)
                                   * (abs(frac(uv.x / 10) - 0.5) < 0.25 ? 1.0 : 0.93);                              // artificial turf
                if (kind == 2) return float3(0.36, 0.10, 0.07) * (0.92 + 0.1 * n + 0.06 * g);                       // tartan, rust red
                if (kind == 3) return lerp(float3(0.34, 0.29, 0.23), float3(0.42, 0.36, 0.28), n) * (0.85 + 0.25 * g); // gravel (grus)
                if (kind == 4) return float3(0.48, 0.22, 0.12) * (0.9 + 0.1 * n + 0.06 * g);                        // clay
                if (kind == 5) return float3(0.16, 0.16, 0.17) * (0.9 + 0.12 * n + 0.1 * g);                        // asphalt
                if (kind == 6) return float3(0.31, 0.30, 0.29) * (0.92 + 0.08 * n + 0.05 * g);                      // concrete
                return float3(0.62, 0.55, 0.40) * (0.92 + 0.08 * n + 0.08 * g);                                      // sand
            }

            float Mark(int kind, float2 p, float2 half, float lanes, out float3 col)
            {
                col = float3(0.92, 0.92, 0.90);
                if (kind == 2) return Football(p, half);
                if (kind == 3) return Lanes(p, half, 1.22, lanes > 0 ? lanes : 8, 0.05);
                if (kind == 4) { col = float3(0.75, 0.1, 0.08); return Lanes(p, half, 4.0, 2, 0.2); }
                if (kind == 5) { col = float3(0.75, 0.08, 0.06); return Bandy(p, half); }
                if (kind == 6) { float m; col = Hockey(p, half, m); return m; }
                if (kind == 7) return Tennis(p, half);
                if (kind == 8) return Court(p, half);
                return 0;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                clip(i.live - 0.5);
                gPx = max(length(fwidth(i.frame.xy)) * 0.7071, 1e-4);
                float2 xz = i.positionWS.xz + _VergeOrigin.xy;   // UTM-fixed noise (Foliage.hlsl)
                float2 p = i.frame.xy, half = i.frame.zw;
                int summer = (int)round(i.look.x), surface = (int)round(i.look.y), winter = (int)round(i.look.z);
                float cover = RallySnowCover(i.positionWS.y);
                float iced = winter > 0 ? smoothstep(0.15, 0.35, cover) : 0;
                // Snow on the rest: the terrain's own rule and look (TerrainClipmap): its patch rule (RallySnowPatch, sky 1 on a level
                // pitch), its snow layer's texture at its tiling (sampled outside any branch), lit by RallySnowLight below.
                float dist = distance(i.positionWS.xz, _WorldSpaceCameraPos.xz);
                float2 sq = xz; sq -= floor(sq / VERGE_PERIOD) * VERGE_PERIOD;
                float snowWet;
                float snow = winter > 0 ? 0 : RallySnowPatch(cover, sq, normalize(i.normalWS), 1, dist, snowWet);
                float tiling = _Tiling * SNOW_SCALE;
                const float2x2 R = float2x2(0.799, -0.602, 0.602, 0.799);
                float3 snowTex = lerp(SAMPLE_TEXTURE2D_ARRAY(_Albedo, sampler_Albedo, xz / tiling, SNOW_SLICE).rgb,
                                      SAMPLE_TEXTURE2D_ARRAY(_Albedo, sampler_Albedo, mul(R, xz / tiling) * 0.29 + 0.37, SNOW_SLICE).rgb,
                                      saturate(0.35 + (ValueNoise(xz / 41) - 0.5) * 1.4 + saturate((dist - 60) / 400) * 0.45));
                float3 snowAlbedo = _HasAlbedo > 0.5 ? snowTex : _SnowColor.rgb;
                float3 col;
                float3 albedo = Surface(surface, xz, p);
                float m = Mark(summer, p, half, i.look.w, col);
                albedo = lerp(albedo, col, m * (1 - iced));
                // ice: grey-blue, smoother and darker than the snow round it (it reads as ice by its sheen), skate-scratched, the winter
                // markings under it
                float3 ice = float3(0.50, 0.60, 0.68) * (0.95 + 0.06 * ValueNoise(xz / 0.8) + 0.04 * ValueNoise(xz * float2(6, 0.5)));
                float3 wcol;
                float wm = Mark(winter, p, half, i.look.w, wcol);
                ice = lerp(ice, wcol, wm * 0.9);
                albedo = lerp(albedo, ice, iced);
                Light light = GetMainLight(TransformWorldToShadowCoord(i.positionWS));
                float3 n = normalize(i.normalWS);
                float3 ambient = SampleSH(n);
                float3 color = albedo * (light.color * saturate(dot(n, light.direction)) * light.shadowAttenuation + ambient);
                // ice and wet turf shine: the sky at grazing angles, a sun highlight
                float3 view = normalize(_WorldSpaceCameraPos - i.positionWS);
                UNITY_BRANCH if (snow > 0.01)
                    color = lerp(color, RallySnowLight(snowAlbedo, n, view, light.direction, light.color, light.shadowAttenuation, ambient, sq, dist), snow);
                float fres = 0.04 + 0.96 * pow(1 - saturate(dot(n, view)), 5);
                float spec = pow(saturate(dot(n, normalize(light.direction + view))), 80) * light.shadowAttenuation;
                float3 sky = SampleSH(reflect(-view, n));
                color += iced * (sky * (0.15 + fres * 0.6) + light.color * spec * 0.8);
                color = MixFog(color, ComputeFogFactor(i.positionCS.z));
                color = RallyHeightFog(color, i.positionWS);
                return half4(color, 1);
            }
            ENDHLSL
        }
    }
}
