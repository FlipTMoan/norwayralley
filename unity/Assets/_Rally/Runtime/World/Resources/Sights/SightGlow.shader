// The glow of the sights' red aviation lights (World/Sights: SightMesh.FinishGlow, SightLayer). Each light is four vertices at its
// centre; the quad opens on screen (normal.xy = the corner) to a Gaussian of at least _MinPx pixels, so a nacelle or mast-top light
// reads at several km at night where its 0.6 m box is under a pixel. Additive, no depth write, depth-tested (hills and houses hide it),
// pulled a little toward the camera so its own box does not. Blinks in step with Rally/Sights (1 s on, 2 s off); off by day
// (global _SceneDark from SkyAndTime) — the quad collapses, so the day costs only the vertex shader of four vertices a light.
// Fog dims it less than a facet (a light carries further). Target 3.5, one draw a tile.
Shader "Rally/SightGlow"
{
    Properties
    {
        _MinPx ("Smallest sigma (px)", Float) = 1.6
        _Radius ("Glow sigma (m)", Float) = 1.5
        _Intensity ("Core intensity", Float) = 5
    }
    SubShader
    {
        Tags { "Queue" = "Transparent" "RenderType" = "Transparent" "IgnoreProjector" = "True" "RenderPipeline" = "UniversalPipeline" }
        Pass
        {
            Name "Glow"
            Tags { "LightMode" = "UniversalForward" }
            Blend One One
            ZWrite Off
            ZTest LEqual
            Cull Off
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
            float _MinPx, _Radius, _Intensity;
            CBUFFER_END
            float _SceneDark;   // global (SkyAndTime): 0 day … ~0.9 night

            struct Attributes { float3 positionOS : POSITION; float3 normalOS : NORMAL; };
            struct Varyings { float4 positionCS : SV_POSITION; float2 corner : TEXCOORD0; half gain : TEXCOORD1; };

            Varyings Vert(Attributes v)
            {
                Varyings o = (Varyings)0;
                float3 ws = TransformObjectToWorld(v.positionOS);
                float3 toCam = _WorldSpaceCameraPos - ws;
                float d = max(length(toCam), 1);
                ws += toCam / d * min(2.0, d * 0.5);                          // in front of its own lamp box
                float pxA = 2.0 / (_ScreenParams.y * max(abs(UNITY_MATRIX_P._m11), 1e-4));   // radians per pixel
                float sigmaPx = max(_Radius / (d * pxA), _MinPx);
                float night = smoothstep(0.25, 0.6, _SceneDark) * step(frac(_Time.y / 3.0), 0.33);
                float4 cs = TransformWorldToHClip(ws);
                cs.xy += v.normalOS.xy * (3 * sigmaPx) * 2 / _ScreenParams.xy * cs.w * (night > 0 ? 1 : 0);
                o.positionCS = cs;
                o.corner = v.normalOS.xy * 3;                                 // in sigmas
                float fogI = ComputeFogIntensity(ComputeFogFactor(cs.z));    // 1: no fog
                // A light under a pixel keeps its energy spread over the minimum sprite (dimmer core), but never below a readable dot.
                float spread = saturate(_Radius / (d * pxA) / _MinPx);
                o.gain = night * _Intensity * lerp(0.6, 1, spread) * lerp(fogI, 1, 0.7);
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                float g = exp(-0.5 * dot(i.corner, i.corner));
                return half4(float3(1, 0.08, 0.03) * (g * i.gain), 0);
            }
            ENDHLSL
        }
    }
}
