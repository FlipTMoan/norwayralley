// The shore band (World/Scenery: SceneryMesh.Shore, tasks/plan_20261212_shores.md): a 2 m grid patch over the strip where water
// meets land, laid on the drawn ground in the vertex shader (TerrainGround.hlsl, the clipmap's own lookup) a few centimetres up,
// blended over the terrain before the water draws. Vertex colour = (wet, rim, rocky, sea) from SceneryRules: the wet band at
// the waterline is dark and a little glossy (the sky in it at grazing angles); the rim is gravel and pebbles on a gentle lake
// shore, grey rock where the bank is steep or at the sea (svaberg), the sea's tidal band dark olive-brown with seaweed. Edges are
// broken by UTM-fixed noise. Gone under the season's snow cover; fades out towards the layer's radius. Target 3.5.
Shader "Rally/Shore"
{
    Properties
    {
        _Fade ("Fade start, end (m)", Vector) = (210, 300, 0, 0)
        _Lift ("Lift over the ground (m)", Float) = 0.04
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent-60" "IgnoreProjector" = "True" }
        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            ZTest LEqual
            Cull Back
            Offset -1, -1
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
            float4 _Fade;
            float _Lift;
            CBUFFER_END

            struct Attributes { float3 positionOS : POSITION; float4 color : COLOR; };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                float4 w : TEXCOORD2;   // wet, rim, rocky, sea
                float live : TEXCOORD3;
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
                o.w = v.color;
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
            // Pebbles: a cell grid with one stone a cell, the stone's own shade, a dark seam between stones.
            float2 Pebbles(float2 p)
            {
                float2 c = floor(p), f = frac(p);
                float2 centre = 0.5 + (float2(Hash21(c + 3.1), Hash21(c + 7.7)) - 0.5) * 0.5;
                float d = length((f - centre) * float2(1, 1.3));
                return float2(Hash21(c), smoothstep(0.55, 0.35, d));
            }

            half4 Frag(Varyings i) : SV_Target
            {
                float2 xz = i.positionWS.xz + _VergeOrigin.xy;   // UTM-fixed noise (Foliage.hlsl: the floating origin, wrapped)
                float dist = distance(i.positionWS.xz, _WorldSpaceCameraPos.xz);
                float fade = saturate((_Fade.y - dist) / max(_Fade.y - _Fade.x, 1)) * i.live;
                float snow = RallySnowCover(i.positionWS.y);
                float wet = i.w.x, rim = i.w.y, rocky = i.w.z, sea = i.w.w;
                // break the band's edges
                float n1 = ValueNoise(xz / 3.1), n2 = ValueNoise(xz / 0.9 + 11.3);
                float n3 = ValueNoise(xz / 9.0 + 3.7);
                float rimA = saturate(rim * 1.6 - (n1 * 0.7 + n2 * 0.3) * 0.8) * (0.45 + 0.55 * n3);   // patches of gravel, grass between
                float wetA = saturate(wet * 1.3 - n2 * 0.25);
                // rim colour: gravel and pebbles, rock on steep banks and at the sea
                float2 peb = Pebbles(xz / 0.22);
                float2 peb2 = Pebbles(xz / 0.09 + 5.3);
                // albedos of wet-weathered shore gravel and gneiss (~0.2–0.3: the first pass at 0.4–0.5 read as concrete in the sun)
                float3 gravel = lerp(float3(0.20, 0.19, 0.17), float3(0.31, 0.29, 0.25), peb.x) * lerp(0.7, 1.0, peb.y);
                gravel *= lerp(0.85, 1.05, peb2.y * peb2.x) * (0.85 + 0.3 * ValueNoise(xz / 2.3 + 9.1));
                float3 rock = lerp(float3(0.22, 0.22, 0.21), float3(0.33, 0.32, 0.30), ValueNoise(xz / 1.7)) * (0.9 + 0.1 * n2);
                float3 rimCol = lerp(gravel, rock, saturate(max(rocky, sea * 0.8)));
                // wet band: dark, a little browner on a lake, olive seaweed at the sea
                float3 wetCol = lerp(float3(0.085, 0.078, 0.066), float3(0.075, 0.068, 0.035), sea) * lerp(0.8, 1.1, n2);
                float3 albedo = lerp(rimCol, wetCol, saturate(wetA / max(wetA + rimA * (1 - wetA), 1e-3)));
                float alpha = saturate(wetA * 0.85 + rimA * 0.8 * (1 - wetA)) * fade * (1 - snow);
                Light light = GetMainLight(TransformWorldToShadowCoord(i.positionWS));
                float3 n = normalize(i.normalWS);
                float3 ambient = SampleSH(n);
                float3 color = albedo * (light.color * saturate(dot(n, light.direction)) * light.shadowAttenuation + ambient);
                // the wet band shines: the sky at grazing angles, a soft sun highlight
                float3 view = normalize(_WorldSpaceCameraPos - i.positionWS);
                float fres = 0.04 + 0.96 * pow(1 - saturate(dot(n, view)), 5);
                float spec = pow(saturate(dot(n, normalize(light.direction + view))), 60) * light.shadowAttenuation;
                float shine = wetA * (1 - sea * 0.5);
                color += shine * (unity_FogColor.rgb * fres * 0.5 + light.color * spec * 0.25);
                color = MixFog(color, ComputeFogFactor(TransformWorldToHClip(i.positionWS).z));
                color = RallyHeightFog(color, i.positionWS);
                return half4(color, alpha);
            }
            ENDHLSL
        }
    }
}
