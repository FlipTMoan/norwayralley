// Exhaust smoke particles (Vehicle/CarExhaust): alpha-blended billboards, colour and opacity from the particle colour,
// shape from a soft procedural puff texture (Editor/CarExhaustSetup). Lit softly — sky ambient plus a wrapped sun term —
// so the smoke is grey in shade and bright against the light without a normal map. Target 3.5: WebGL 2 and WebGPU.
// _Bright scales that light and _SunWeight the sun's share (1 and 1 for smoke; CarPowder's snow and dust instance takes
// more sky and less sun: this shader has no shadows, so a low warm sun would turn powder brown in a shaded street). Puffs fade out within ~4.5 m of the
// camera, so a cloud the chase camera drives through stays see-through.
Shader "Rally/Smoke"
{
    Properties
    {
        _MainTex ("Puff (alpha)", 2D) = "white" {}
        _Bright ("Light scale", Float) = 1
        _SunWeight ("Sun share", Float) = 1
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }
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
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            TEXTURE2D(_MainTex); SAMPLER(sampler_MainTex);
            CBUFFER_START(UnityPerMaterial)
            float4 _MainTex_ST;
            float _Bright, _SunWeight;
            CBUFFER_END
            struct Attributes { float4 positionOS : POSITION; float4 color : COLOR; float2 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; float4 color : COLOR; float2 uv : TEXCOORD0; float fog : TEXCOORD1; };
            Varyings Vert(Attributes v)
            {
                Varyings o;
                float3 posWS = TransformObjectToWorld(v.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(posWS);
                float near = saturate((distance(posWS, _WorldSpaceCameraPos) - 1.5) / 3.0);   // the chase camera is ~6 m from the rear wheels
                o.uv = TRANSFORM_TEX(v.uv, _MainTex);
                Light sun = GetMainLight();
                float3 lit = SampleSH(float3(0, 1, 0)) + sun.color * ((0.35 + 0.25 * saturate(sun.direction.y)) * _SunWeight);
                o.color = float4(v.color.rgb * lit * _Bright, v.color.a * near);
                o.fog = ComputeFogFactor(o.positionCS.z);
                return o;
            }
            half4 Frag(Varyings i) : SV_Target
            {
                float a = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, i.uv).a * i.color.a;
                return half4(MixFog(i.color.rgb, i.fog), a);
            }
            ENDHLSL
        }
    }
}
