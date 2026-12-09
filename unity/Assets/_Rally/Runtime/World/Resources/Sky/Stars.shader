// The real stars (Rally.World.StarField: the Yale Bright Star Catalogue to V 6.5, one quad per star). Each vertex carries the
// star's J2000 direction; _StarRotation (SkyAndTime: sidereal time, latitude, precession) turns it into the world, so the sky
// stands as it does at the scene's moment and place and turns through the night. The quad is a few pixels wide in screen space
// around the star, drawn at the far plane after the skybox (terrain and everything opaque hide it by depth), additively, with
// a Gaussian of at least 0.55 px: the light of a star moves smoothly between pixels when the camera turns instead of popping.
// Brightness and size from the magnitude (Pogson's scale: few bright, many faint), colour from B−V; the stars fade
// in as the sky darkens (the limiting magnitude follows _SkyDay and the moonlit sky), dim and twinkle more in the air mass near
// the horizon, and are hidden by the weather's clouds (the same cover functions as Rally/Sky, per star in the vertex shader).
Shader "Rally/Stars"
{
    Properties
    {
        _Brightness ("Brightness", Float) = 2.0
        _CloudScale ("Cloud scale (as Rally/Sky)", Float) = 1.6
    }
    SubShader
    {
        Tags { "Queue" = "Transparent-499" "RenderType" = "Transparent" "IgnoreProjector" = "True" "RenderPipeline" = "UniversalPipeline" }
        Blend One One
        ZWrite Off
        ZTest LEqual
        Cull Off
        Pass
        {
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            float4x4 _StarRotation;   // J2000 equatorial → world (SkyAndTime)
            float _SkyDay, _SkyDim, _MoonLight;
            #include "../../Shaders/SkyClouds.hlsl"
            CBUFFER_START(UnityPerMaterial)
            float _Brightness, _CloudScale;
            CBUFFER_END

            struct Attributes { float3 positionOS : POSITION; float4 color : COLOR; float2 corner : TEXCOORD0; float2 star : TEXCOORD1; };
            struct Varyings { float4 positionCS : SV_POSITION; half3 color : COLOR; float3 g : TEXCOORD0; };   // g: corner in px / sigma, intensity

            Varyings Vert(Attributes v)
            {
                Varyings o;
                float3 dir = mul((float3x3)_StarRotation, v.positionOS);
                float len = length(dir);
                dir = len > 1e-4 ? dir / len : float3(0, -1, 0);   // no rotation yet (zero matrix): every star below the horizon
                float mag = v.star.x, seed = v.star.y;
                // Air mass (Kasten–Young) at the star's height: extinction (0.25 mag per air mass) and stronger scintillation.
                float altDeg = degrees(asin(clamp(dir.y, -1, 1)));
                float airmass = altDeg > 0 ? 1 / (dir.y + 0.50572 * pow(max(altDeg, 0) + 6.07995, -1.6364)) : 40;
                float m = mag + 0.25 * (airmass - 1);
                // The limiting magnitude: 6.5 in a dark sky, brighter stars only in twilight and under a bright moon.
                float limit = lerp(6.5, -1.5, pow(saturate(_SkyDay), 0.7)) - 2 * saturate(_MoonLight);
                float vis = saturate((limit - m) * 1.2) * saturate(dir.y * 60);
                // Hidden by cloud: the cover of both layers in this direction.
                float dens, core;
                float clear = (1 - CirrusCover(dir, _CloudScale)) * (1 - DeckCover(dir, _CloudScale, dens, core));
                float twinkle = 1 + (0.08 + 0.3 * saturate((airmass - 1) / 6)) * (0.6 * sin(_Time.y * (7 + 6 * seed) + seed * 40) + 0.4 * sin(_Time.y * (13 + 5 * seed) + seed * 97));
                float flux = min(exp2(-0.4 * 3.321928 * (m - 1.5)), 4);   // Pogson, 10^(-0.4 (m − 1.5)): magnitude 1.5 → 1, 4 → 0.1, 6 → 0.016, Sirius 4
                float sigma = clamp(0.55 + 0.3 * (3.5 - m), 0.55, 1.8);   // pixels: the bright few are bigger
                float intensity = _Brightness * flux * vis * clear * twinkle * exp2(-_SkyDim) * 0.9 / (sigma * sigma);
                // At the far plane: the direction through the view rotation and projection, then the quad in pixels.
                float3 vdir = mul((float3x3)UNITY_MATRIX_V, dir);
                float4 cs = mul(UNITY_MATRIX_P, float4(vdir, 1));
                float hw = ceil(3 * sigma) + 0.5;
                cs.xy += v.corner * hw * 2 / _ScreenParams.xy * cs.w;
            #if UNITY_REVERSED_Z
                cs.z = cs.w * 1e-6;
            #else
                cs.z = cs.w * (1 - 1e-6);
            #endif
                if (!(intensity > 1e-4)) cs = float4(0, 0, 0, -1);   // invisible (or NaN): no quad, nothing to rasterise
                o.positionCS = cs;
                o.color = v.color.rgb;
                o.g = float3(v.corner * hw / sigma, min(intensity, 32));
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                float r2 = dot(i.g.xy, i.g.xy);
                return half4(i.color * (i.g.z * exp(-0.5 * r2)), 0);
            }
            ENDHLSL
        }
    }
}
