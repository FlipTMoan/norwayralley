// The retro-reflective bands of the snow poles (brøytestikker; Roads/RoadsideWinterLayer.AddGlow), owner 2026-12-15: "up to 400 m away
// they should light up brightly in clear weather". Each band is four vertices at its centre; the quad opens on screen (normal.xy = the
// corner) to a Gaussian of at least _MinPx pixels, so a 3 cm pole's band still reads as a bright point far beyond a pixel. Lit only
// inside the headlight beam (globals from GameController.RoadsideWinter): _PoleLamp = the lamps' midpoint (world) and w = on;
// _PoleBeam = the beam's forward and w = its reach (high beam ~400 m, dipped ~160 m, shortened by snowfall and rain); _PoleCone =
// cos of the outer / inner half cone and 1/softness² of the cut above the axis (the dipped beam stops at about the horizon).
// A retro-reflector sends the light back to its source, so the driver (camera beside the lamps) sees it bright. Fog dims it (less than a
// facet). Off (the quad collapses) when the lamps are off or the band lies outside the beam. Additive, depth-tested, one draw a tile.
Shader "Rally/PoleGlow"
{
    Properties
    {
        _MinPx ("Smallest sigma (px)", Float) = 1.1
        _Radius ("Glow sigma (m)", Float) = 0.06
        _Intensity ("Core intensity", Float) = 2.2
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
            float4 _PoleLamp, _PoleBeam, _PoleCone;

            struct Attributes { float3 positionOS : POSITION; float3 normalOS : NORMAL; };
            struct Varyings { float4 positionCS : SV_POSITION; float2 corner : TEXCOORD0; half gain : TEXCOORD1; };

            Varyings Vert(Attributes v)
            {
                Varyings o = (Varyings)0;
                float3 ws = TransformObjectToWorld(v.positionOS);
                // The beam: the cone around the lamps' axis, the cut above it, the reach (a retro band stays readable to its end).
                float3 fromLamp = ws - _PoleLamp.xyz;
                float dl = max(length(fromLamp), 0.5);
                float3 l = fromLamp / dl;
                float cone = saturate((dot(l, _PoleBeam.xyz) - _PoleCone.x) / max(_PoleCone.y - _PoleCone.x, 1e-3));
                float above = max(0, l.y - _PoleBeam.y);
                float cut = 1 / (1 + above * above * _PoleCone.z);
                float reach = max(_PoleBeam.w, 1);
                float u = dl / reach;
                float fall = (1 - smoothstep(0.75, 1, u)) * (0.45 + 0.55 / (1 + u * u * 16));
                float lit = _PoleLamp.w * cone * cut * fall;

                float3 toCam = _WorldSpaceCameraPos - ws;
                float d = max(length(toCam), 1);
                ws += toCam / d * min(0.3, d * 0.1);                          // in front of its own pole
                float pxA = 2.0 / (_ScreenParams.y * max(abs(UNITY_MATRIX_P._m11), 1e-4));   // radians per pixel
                float sigmaPx = max(_Radius / (d * pxA), _MinPx);
                float4 cs = TransformWorldToHClip(ws);
                cs.xy += v.normalOS.xy * (3 * sigmaPx) * 2 / _ScreenParams.xy * cs.w * (lit > 0.002 ? 1 : 0);
                o.positionCS = cs;
                o.corner = v.normalOS.xy * 3;                                 // in sigmas
                float fogI = ComputeFogIntensity(ComputeFogFactor(cs.z));    // 1: no fog
                float spread = saturate(_Radius / (d * pxA) / _MinPx);
                o.gain = lit * _Intensity * lerp(0.7, 1, spread) * lerp(fogI, 1, 0.3);
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                float g = exp(-0.5 * dot(i.corner, i.corner));
                return half4(float3(1, 0.97, 0.9) * (g * i.gain), 0);
            }
            ENDHLSL
        }
    }
}
