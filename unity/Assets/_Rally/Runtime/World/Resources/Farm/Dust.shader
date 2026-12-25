// The dust behind a harrow or a combine (World/Farm/FarmLayer.Machines.cs): eighteen soft puffs that leave the tool one after another, are left behind as the machine drives
// on, drift with the wind, grow and thin out. All from the time in the vertex shader; lit as a cloud (sun and sky, no shadow). Target 3.5.
Shader "Rally/FarmDust"
{
    Properties { }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent" "IgnoreProjector" = "True" }
        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off ZTest LEqual Cull Off
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "../../Shaders/Foliage.hlsl"
            CBUFFER_START(UnityPerMaterial)
            float4 _DustAt;       // where it rises, half the tool's width
            float4 _DustGo;       // the machine's velocity
            float4 _DustColour;   // and strength
            CBUFFER_END
            struct Attributes { float3 positionOS : POSITION; };
            struct Varyings { float4 positionCS : SV_POSITION; float2 q : TEXCOORD0; float a : TEXCOORD1; float3 light : TEXCOORD2; float3 ws : TEXCOORD3; };
            float Hash(float n) { return frac(sin(n * 91.7) * 43758.5); }
            Varyings Vert(Attributes v)
            {
                Varyings o;
                const float Life = 6.0;
                float k = v.positionOS.z, cycle = _Time.y / Life + k, n = floor(cycle), life = frac(cycle), age = life * Life;
                float3 side = normalize(cross(float3(0, 1, 0), _DustGo.xyz + float3(1e-4, 0, 0)));
                float2 wind = _RallyWind.xy * min(_RallyWind.z, 9) * 0.55;
                float3 p = _DustAt.xyz - _DustGo.xyz * age + side * (Hash(k * 13 + n) * 2 - 1) * _DustAt.w + float3(wind.x, 0, wind.y) * age;
                p.y += 0.25 + age * (0.22 + 0.25 * Hash(k * 7 + n));
                float size = 0.5 + age * 0.62;
                float3 right = UNITY_MATRIX_V[0].xyz, up = UNITY_MATRIX_V[1].xyz;
                p += (right * v.positionOS.x + up * v.positionOS.y) * size;
                o.ws = p; o.positionCS = TransformWorldToHClip(p); o.q = v.positionOS.xy;
                o.a = _DustColour.a * smoothstep(0, 0.08, life) * (1 - life) * (1 - life);
                Light l = GetMainLight();
                o.light = l.color * (0.35 + 0.35 * saturate(l.direction.y)) + SampleSH(float3(0, 1, 0));
                return o;
            }
            half4 Frag(Varyings i) : SV_Target
            {
                float r = saturate(1 - dot(i.q, i.q));
                float3 c = MixFog(_DustColour.rgb * i.light, ComputeFogFactor(TransformWorldToHClip(i.ws).z));
                return half4(RallyHeightFog(c, i.ws), i.a * r * r);
            }
            ENDHLSL
        }
    }
}
