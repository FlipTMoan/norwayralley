// Wake and navigation/deck lights of the generated vessels (World/Ships/ShipLayer), drawn instanced (RenderMeshInstanced with the
// material asset Resources/Ships/VesselGlow.mat, instancing on; else the web build strips the variants). Rally/ShipGlow's maths
// (the ferries' glow), with the instance id. Premultiplied alpha: the wake's
// foam blends (rgb × a, a), a light adds (rgb, a = 0). A light vertex (uv.x = 1) opens on screen around its point (uv.zw = the
// corner) to at least _MinPx pixels so it reads at km by night, and is off by day (_SceneDark). No depth write. Target 3.5.
Shader "Rally/VesselGlow"
{
    Properties
    {
        _MinPx ("Smallest light sigma (px)", Float) = 1.4
        _Radius ("Light sigma (m)", Float) = 0.9
        _Wake ("Wake strength (speed)", Float) = 1
    }
    SubShader
    {
        Tags { "Queue" = "Transparent" "RenderType" = "Transparent" "IgnoreProjector" = "True" "RenderPipeline" = "UniversalPipeline" }
        Pass
        {
            Name "Glow"
            Tags { "LightMode" = "UniversalForward" }
            Blend One OneMinusSrcAlpha
            ZWrite Off
            ZTest LEqual
            Cull Off
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            CBUFFER_START(UnityPerMaterial)
            float _MinPx, _Radius, _Wake;
            CBUFFER_END
            float _SceneDark;

            struct Attributes { float3 positionOS : POSITION; float4 color : COLOR; float4 uv : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 positionCS : SV_POSITION; float4 color : TEXCOORD0; float3 k : TEXCOORD1; };

            Varyings Vert(Attributes v)
            {
                Varyings o = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(v);
                float3 ws = TransformObjectToWorld(v.positionOS);
                float4 cs;
                if (v.uv.x > 0.5)
                {
                    float3 toCam = _WorldSpaceCameraPos - ws;
                    float d = max(length(toCam), 1);
                    ws += toCam / d * min(3.0, d * 0.5);
                    float pxA = 2.0 / (_ScreenParams.y * max(abs(UNITY_MATRIX_P._m11), 1e-4));
                    float sigmaPx = max(_Radius / (d * pxA), _MinPx);
                    float on = smoothstep(0.25, 0.6, _SceneDark);
                    cs = TransformWorldToHClip(ws);
                    cs.xy += v.uv.zw * (3 * sigmaPx) * 2 / _ScreenParams.xy * cs.w * (on > 0 ? 1 : 0);
                    float spread = saturate(_Radius / (d * pxA) / _MinPx);
                    o.color = float4(v.color.rgb * on * lerp(0.6, 1, spread), 0);
                    o.k = float3(v.uv.zw * 3, 1);
                }
                else
                {
                    cs = TransformWorldToHClip(ws);
                    Light light = GetMainLight();
                    float3 lit = light.color * saturate(light.direction.y) + SampleSH(float3(0, 1, 0));
                    float a = v.color.a * _Wake;
                    o.color = float4(v.color.rgb * lit * a, a);
                    o.k = float3(v.uv.zw, 0);
                }
                float fogI = ComputeFogIntensity(ComputeFogFactor(cs.z));
                o.color *= lerp(fogI, 1, o.k.z * 0.6);
                o.positionCS = cs;
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                if (i.k.z > 0.5) { float g = exp(-0.5 * dot(i.k.xy, i.k.xy)); return half4(i.color.rgb * g, 0); }
                // the wake: foam strongest on the centre line (k.x = -1..1 across), broken up along it
                float across = 1 - i.k.x * i.k.x;
                float a = saturate(across * (0.7 + 0.3 * sin(i.k.y * 0.9 + i.k.x * 3)));
                return half4(i.color.rgb * a, i.color.a * a);
            }
            ENDHLSL
        }
    }
}
