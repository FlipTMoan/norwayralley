// Winter road furniture (Roads/RoadsideWinterLayer, tasks/plan_20261212_roadlook.md): snow poles (brøytestikker) and plowed snowbanks
// (brøytekanter) in one material, no textures, the same on WebGPU and WebGL 2 (target 3.5, one SubShader).
// Poles: UV0 = (metres above the ground, −1). Orange, a white retro-reflective band 10 cm high from 1 m up (R610 §5.3) that lights up in the
//   headlights (the retro term of RallyAdditionalLights × RETRO, as on the sign faces).
// Banks: UV0 = (share of the height across the bank 0..1, full height m), UV1 = the full-height cross slope as a horizontal normal
//   component, colour R = the road face, G = a main road, B = a per-station hash. The mesh lies just under the ground; the vertex
//   shader raises it by share × height × the season's ground cover at its height (_SnowSeason, SnowSeason.hlsl) and fresh snow
//   (_RoadWeather.y, GameController.RoadsideWinter), so it grows and melts with the TIME and the weather without a rebuild. Thaw
//   (_RoadWeather.z) greys the road face and wets the snow. Not solid: the car drives through.
Shader "Rally/Roadside"
{
    Properties { }
    HLSLINCLUDE
    #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
    #include "../../Shaders/TerrainGround.hlsl"   // RallyEdgeShift: follows the ground's blend into the far terrain at the edge of the streamed world
    #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
    #include "../../Shaders/SnowSeason.hlsl"
    #include "../../Shaders/AdditionalLights.hlsl"
    float4 _RoadGrit;      // GameController.RoadGrit: y how dirty the snow is by the days since a snowfall 0..1, z 1 = on
    float4 _PoleBend[8]; int _PoleBends;   // Roads/PoleBend: poles a car drives over: foot xz, angle, direction
    float4 _RoadWeather;   // x rain wetness, y fresh snow, z thaw (GameController.RoadsideWinter)
    #define RALLY_BANK_SINK 0.06
    struct Attributes { float3 positionOS : POSITION; float3 normalOS : NORMAL; float2 uv : TEXCOORD0; float2 slope : TEXCOORD1; float4 color : COLOR; };
    struct Varyings { float4 positionCS : SV_POSITION; float3 positionWS : TEXCOORD0; float3 normalWS : TEXCOORD1; float2 uv : TEXCOORD2; float4 color : TEXCOORD3; float amount : TEXCOORD4; };

    float Hash12(float2 p) { float3 p3 = frac(p.xyx * 0.1031); p3 += dot(p3, p3.yzx + 33.33); return frac((p3.x + p3.y) * p3.z); }
    float VNoise(float2 p)
    {
        float2 c = floor(p), f = frac(p), u = f * f * (3 - 2 * f);
        return lerp(lerp(Hash12(c), Hash12(c + float2(1, 0)), u.x), lerp(Hash12(c + float2(0, 1)), Hash12(c + 1), u.x), u.y);
    }

    Varyings Vert(Attributes v)
    {
        Varyings o;
        float3 p = TransformObjectToWorld(v.positionOS);
        p.y += RallyEdgeShift(p.xz);
        float3 n = TransformObjectToWorldNormal(v.normalOS);
        o.amount = 0;
        if (v.uv.y < 0)
            for (int k = 0; k < _PoleBends; k++)
            {
                if (dot(p.xz - _PoleBend[k].xy, p.xz - _PoleBend[k].xy) > 0.36) continue;   // poles stand 25 m apart
                float h = max(v.uv.x, 0), a = _PoleBend[k].z;
                float2 way = float2(sin(_PoleBend[k].w), cos(_PoleBend[k].w));
                p.xz += way * (h * sin(a));
                p.y -= h * (1 - cos(a)) - 0.03 * saturate(a);
                break;
            }
        if (v.uv.y < 0 && n.y < 0.5)
        {
            // A pole is 3 cm thick (R610: 25 mm): past ~25 m it is thinner than a pixel and drops out of the picture. Its sides move out
            // (along their horizontal normals) so it stays about 1.5 pixels wide, as a real pole's orange and reflector stay visible.
            float pix = 2.0 / (max(_ScreenParams.y, 1) * max(abs(UNITY_MATRIX_P[1][1]), 1e-3));   // radians per pixel
            float d = distance(p, _WorldSpaceCameraPos);
            p += n * max(0, 0.75 * pix * d - 0.015);
        }
        if (v.uv.y >= 0)
        {
            // The bank: its share of the height × the cover at its height (no bank under 0.3, full from 0.85), more after a snowfall.
            float a = smoothstep(0.3, 0.85, RallySnowCover(p.y)) * (1 + 0.35 * saturate(_RoadWeather.y));
            float lumps = 0.75 + 0.35 * VNoise(p.xz * 0.45) + 0.15 * VNoise(p.xz * 1.7 + 5.1);
            p.y += v.uv.x * (RALLY_BANK_SINK + v.uv.y * a * lumps) * saturate(a * 20);
            n = normalize(float3(v.slope.x * a * lumps, 1, v.slope.y * a * lumps));
            o.amount = a;
        }
        o.positionWS = p;
        o.positionCS = TransformWorldToHClip(p);
        o.normalWS = n;
        o.uv = v.uv; o.color = v.color;
        return o;
    }
    half4 DepthFrag(Varyings i) : SV_Target { return 0; }
    ENDHLSL

    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }
        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _SHADOWS_SOFT
            #pragma multi_compile_fog
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _CLUSTER_LIGHT_LOOP
            #define RETRO 3.0

            // Bump from a procedural height h (m) by screen derivatives (as Rally/Road's BumpFromHeight).
            float3 Bump(float3 n, float3 pos, float h)
            {
                float3 dpdx = ddx(pos), dpdy = ddy(pos);
                float3 r1 = cross(dpdy, n), r2 = cross(n, dpdx);
                float det = dot(dpdx, r1);
                float3 b = abs(det) * n - sign(det) * (ddx(h) * r1 + ddy(h) * r2);
                float l2 = dot(b, b);
                return l2 > 1e-20 ? b * rsqrt(l2) : n;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                float3 n = normalize(i.normalWS);
                // The bank's lumps and clods (plowed snow is never smooth), fading with distance; worked out for every pixel (derivatives).
                float dist = distance(i.positionWS, _WorldSpaceCameraPos);
                float clods = VNoise(i.positionWS.xz * 1.3) * 0.12 + VNoise(i.positionWS.xz * 4.1 + 3.3) * 0.04 + VNoise(i.positionWS.xz * 11.0) * 0.012;
                n = Bump(n, i.positionWS, clods * (i.uv.y >= 0 ? 1 : 0) * saturate(1 - dist / 80) * saturate(i.amount * 3));
                Light light = GetMainLight(TransformWorldToShadowCoord(i.positionWS));
                float3 retro;
                float3 extra = RallyAdditionalLights(i.positionWS, n, i.positionCS, normalize(_WorldSpaceCameraPos - i.positionWS), retro);
                float3 albedo, color;
                if (i.uv.y < 0)
                {
                    // Pole: orange plastic, the reflective band near the top.
                    float band = step(1.0, i.uv.x) * step(i.uv.x, 1.1);
                    albedo = lerp(float3(0.62, 0.11, 0.015), float3(0.78, 0.78, 0.74), band);
                    float ndl = saturate(dot(n, light.direction)) * 0.8 + 0.2;   // a thin round post: never black on the shade side
                    color = albedo * (light.color * ndl * light.shadowAttenuation + SampleSH(n) + extra) + band * retro * RETRO;
                }
                else
                {
                    // Bank: snow, the road face grey with grit and slush thrown by the plough (more on main roads, more in thaw).
                    float noise = VNoise(i.positionWS.xz * 3.1) * 0.6 + VNoise(i.positionWS.xz * 0.7) * 0.4 - clods * 1.5;
                    albedo = float3(0.84, 0.87, 0.91) * (0.93 + 0.1 * noise);
                    float thaw = saturate(_RoadWeather.z);
                    float dirt = i.color.r * (0.2 + 0.45 * i.color.g + 0.35 * thaw) * (0.55 + 0.45 * noise + 0.3 * i.color.b);
                    // By the days since it snowed (Core/RoadGrit.Dirt): clean after a snowfall, then grey and speckled with sand and grit to about half a metre up.
                    float low = 1 - smoothstep(0.25, 0.65, i.uv.x * i.uv.y * min(i.amount, 1));
                    dirt *= _RoadGrit.z > 0.5 ? 0.25 + 0.75 * _RoadGrit.y : 1;
                    float thrown = saturate(_RoadGrit.y) * low * (0.25 + 0.75 * i.color.r) * (0.5 + 0.5 * i.color.g) * (0.55 + 0.6 * noise);
                    float grit = smoothstep(0.62, 0.8, VNoise(i.positionWS.xz * 23 + i.positionWS.y * 17)) * saturate(1.3 - dist / 25);
                    albedo = lerp(albedo, float3(0.42, 0.40, 0.37), saturate(dirt));
                    albedo = lerp(albedo, float3(0.30, 0.275, 0.24), saturate(thrown * (0.75 + 0.5 * grit)));
                    albedo *= 1 - 0.15 * thaw;
                    // Snow scatters: a wrapped diffuse keeps the shade side blue-white, not grey.
                    float ndl = saturate((dot(n, light.direction) + 0.3) / 1.3);
                    color = albedo * (light.color * ndl * light.shadowAttenuation + SampleSH(n)) + RallyLampOnSnow(albedo * extra);
                }
                color = MixFog(color, ComputeFogFactor(i.positionCS.z));
                return half4(color, 1);
            }
            ENDHLSL
        }
        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ZWrite On ColorMask R
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment DepthFrag
            ENDHLSL
        }
    }
}
