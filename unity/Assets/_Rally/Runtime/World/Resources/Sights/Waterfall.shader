// Waterfalls of the OSM sights (World/Sights: WaterfallMesh, tasks/plan_20261214_osm_features.md): a strip draped down the ground
// along the flow (UV0.x across 0..1, UV0.y metres along, UV0.z 0) with white water streaking downhill, and crossed mist cards at the
// foot (UV0.z 1, UV0.xy 0..1) that billow slowly. Transparent, no depth write, no textures (streaks and mist from value noise).
// Lit by the ambient probe and the sun, fog and height fog. Target 3.5 (WebGL 2 / WebGPU).
Shader "Rally/Waterfall"
{
    Properties
    {
        _Speed ("Flow speed (m/s)", Float) = 3.5
        _Tint ("Water tint", Color) = (0.86, 0.92, 0.95, 1)
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent-10" "IgnoreProjector" = "True" }
        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Off
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "../../Shaders/Foliage.hlsl"
            CBUFFER_START(UnityPerMaterial)
            float _Speed;
            float4 _Tint;
            CBUFFER_END
            struct Attributes { float3 positionOS : POSITION; float3 normalOS : NORMAL; float4 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 positionWS : TEXCOORD0; float3 normalWS : TEXCOORD1; float4 uv : TEXCOORD2; float fog : TEXCOORD3; };
            float Hash(float2 p) { p = frac(p * float2(123.34, 456.21)); p += dot(p, p + 45.32); return frac(p.x * p.y); }
            float Noise(float2 p)
            {
                float2 i = floor(p), f = frac(p);
                f = f * f * (3 - 2 * f);
                return lerp(lerp(Hash(i), Hash(i + float2(1, 0)), f.x), lerp(Hash(i + float2(0, 1)), Hash(i + 1), f.x), f.y);
            }
            Varyings Vert(Attributes v)
            {
                Varyings o;
                o.positionWS = TransformObjectToWorld(v.positionOS);
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                o.uv = v.uv;
                o.fog = ComputeFogFactor(o.positionCS.z);
                return o;
            }
            half4 Frag(Varyings i) : SV_Target
            {
                float t = _Time.y;
                float a;
                if (i.uv.z < 0.5)
                {
                    // Streaks: noise stretched along the flow, moving down; thinner at the strip's edges.
                    float2 q = float2(i.uv.x * 6 + i.uv.w * 17, i.uv.y * 0.35 - t * _Speed * 0.35);
                    float s = Noise(q) * 0.65 + Noise(q * float2(2.3, 2.1) + 3.1) * 0.35;
                    float edge = smoothstep(0, 0.22, i.uv.x) * smoothstep(1, 0.78, i.uv.x);
                    a = saturate((s - 0.25) * 1.6) * edge * 0.85;
                }
                else
                {
                    // Mist: a soft round puff, billowing.
                    float2 c = i.uv.xy - float2(0.5, 0.35);
                    float r = length(c * float2(1, 1.3));
                    float n = Noise(i.uv.xy * 4 + float2(i.uv.w * 9, -t * 0.4));
                    a = saturate(1 - r * 2.1) * (0.35 + 0.4 * n) * 0.55;
                }
                Light light = GetMainLight();
                float3 n = normalize(i.normalWS);
                float3 color = _Tint.rgb * (light.color * (0.45 + 0.55 * saturate(dot(n, light.direction))) + SampleSH(float3(0, 1, 0)));
                color = MixFog(color, i.fog);
                color = RallyHeightFog(color, i.positionWS);
                return half4(color, a);
            }
            ENDHLSL
        }
    }
}
