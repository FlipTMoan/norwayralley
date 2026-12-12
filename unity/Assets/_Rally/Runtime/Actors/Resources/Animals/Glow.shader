// Rudolph's red nose (Actors/AnimalView.AddRedNose, owner 2026-12-11: "During december a few (5%) of these should have a red
// shining nose"). One shader, two materials: the nose ball (opaque, unlit, emissive red) and the halo (_Halo = 1: a quad turned
// to face the camera in the vertex shader round its object origin, a soft radial fall-off, blended additively). Both pulse a
// little (~0.7 Hz) and grow with the darkness the window lights use (_Xmas.y = WindowLights.Darkness, set every frame by
// SkyAndTime): the halo is faint by day and bright at night. No lighting, no shadows, no fog. WebGL 2 / WebGPU, target 3.5.
Shader "Rally/AnimalGlow"
{
    Properties
    {
        _Color ("Colour", Color) = (1, 0.07, 0.04, 1)
        _Intensity ("Intensity", Float) = 2.5
        _Halo ("Halo (camera-facing quad, additive)", Float) = 0
        _Size ("Halo radius (m)", Float) = 0.32
        [HideInInspector] _SrcBlend ("Src blend", Float) = 1
        [HideInInspector] _DstBlend ("Dst blend", Float) = 0
        [HideInInspector] _ZWrite ("ZWrite", Float) = 1
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Opaque" "Queue" = "Geometry" }
        Pass
        {
            Name "Glow"
            Tags { "LightMode" = "UniversalForward" }
            Blend [_SrcBlend] [_DstBlend]
            ZWrite [_ZWrite]
            Cull Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma target 3.5
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
            float4 _Color;
            float _Intensity;
            float _Halo;
            float _Size;
            float _SrcBlend;
            float _DstBlend;
            float _ZWrite;
            CBUFFER_END
            float4 _Xmas;   // x: Christmas amount, y: darkness 0 (day) .. 1 (night)
            struct Attributes { float4 positionOS : POSITION; };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; };
            Varyings Vert(Attributes v)
            {
                Varyings o;
                float3 ws;
                if (_Halo > 0.5)
                {
                    float3 c = TransformObjectToWorld(float3(0, 0, 0));
                    float3 right = UNITY_MATRIX_V[0].xyz, up = UNITY_MATRIX_V[1].xyz;
                    // A little towards the camera, so the head does not cut the halo in half.
                    ws = c + (right * v.positionOS.x + up * v.positionOS.y) * _Size + normalize(GetCameraPositionWS() - c) * 0.12;
                }
                else ws = TransformObjectToWorld(v.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(ws);
                o.uv = v.positionOS.xy;
                return o;
            }
            half4 Frag(Varyings i) : SV_Target
            {
                float pulse = 0.85 + 0.15 * sin(_Time.y * 4.4);
                float dark = saturate(_Xmas.y);
                if (_Halo > 0.5)
                {
                    // A wide faint glow and a small bright core, so it reads as light, not as a red disc.
                    float r2 = dot(i.uv, i.uv);
                    float wide = saturate(1.0 - r2), core = saturate(1.0 - r2 * 5.0);
                    float a = (0.35 * wide * wide * wide + 0.65 * core * core) * (0.1 + 0.9 * dark) * pulse;
                    return half4(_Color.rgb * a, 0);
                }
                return half4(_Color.rgb * (_Intensity * (0.6 + 0.4 * dark) * pulse), 1);
            }
            ENDHLSL
        }
    }
}
