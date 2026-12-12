// Animal coats (Actors/AnimalMesh: moose, muskox). Vertex colour (sRGB) is the coat's colour; UV0.xy + UV1.x are the vertex's
// rest position in the model, so the hair streaks stay on the coat while the skinned skeleton moves; UV1.y is the hair
// length (0 short coat .. 1 the muskox's long hair: longer, stronger streaks and more sheen). Vertex alpha: grizzle (0 plain; the wolf's
// back: fine, low-contrast banded guard hairs that fade to an even tone with distance). The streaks are value noise
// stretched along the hair (fine across, long downwards), with coarser blotches; lighting is a soft wrap diffuse (hair
// scatters light round the terminator), the sun's shadows, sky light, and a dull sheen at grazing angles, so the coat
// reads as fur and not as plastic. No specular highlight. WebGL 2 / WebGPU, target 3.5, one SubShader.
Shader "Rally/Fur"
{
    Properties
    {
        _Streaks ("Hair streak strength", Range(0, 1)) = 0.35
        _Sheen ("Sheen at grazing angles", Range(0, 1)) = 0.25
    }
    HLSLINCLUDE
    #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
    CBUFFER_START(UnityPerMaterial)
    float _Streaks, _Sheen;
    CBUFFER_END
    struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; float4 color : COLOR; float2 uv0 : TEXCOORD0; float2 uv1 : TEXCOORD1; };
    struct Varyings { float4 positionCS : SV_POSITION; float3 positionWS : TEXCOORD0; float3 normalWS : TEXCOORD1; float4 color : TEXCOORD2; float4 rest : TEXCOORD3; };
    Varyings Vert(Attributes v)
    {
        Varyings o;
        o.positionWS = TransformObjectToWorld(v.positionOS.xyz);
        o.positionCS = TransformWorldToHClip(o.positionWS);
        o.normalWS = TransformObjectToWorldNormal(v.normalOS);
        o.color = v.color;
        o.rest = float4(v.uv0.x, v.uv0.y, v.uv1.x, v.uv1.y);
        return o;
    }
    float Hash12(float2 p) { float3 p3 = frac(p.xyx * 0.1031); p3 += dot(p3, p3.yzx + 33.33); return frac((p3.x + p3.y) * p3.z); }
    float VNoise(float2 p)
    {
        float2 c = floor(p), f = frac(p), u = f * f * (3 - 2 * f);
        return lerp(lerp(Hash12(c), Hash12(c + float2(1, 0)), u.x), lerp(Hash12(c + float2(0, 1)), Hash12(c + 1), u.x), u.y);
    }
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
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "../../../World/Shaders/AdditionalLights.hlsl"

            half4 Frag(Varyings i) : SV_Target
            {
                float3 n = normalize(i.normalWS);
                float3 r = i.rest.xyz;
                float shag = i.rest.w;
                // Hair streaks: fine across the coat, long downwards (longer for long hair), and coarse blotches.
                float across = (r.x + r.z) * (70 - 30 * shag);
                float along = r.y * (14 - 10 * shag);
                float streak = VNoise(float2(across, along)) * 0.6 + VNoise(float2((r.x - r.z) * 130, r.y * 22)) * 0.4;
                float blotch = VNoise(r.xz * 3.1 + r.y * 2.3);
                float3 albedo = SRGBToLinear(i.color.rgb);
                albedo *= 1 + (_Streaks * (0.6 + 0.6 * shag)) * (streak - 0.5) + 0.12 * (blotch - 0.5);
                // Grizzle (vertex alpha, the wolf's back, 2026-12-12): banded guard hairs, black tips and pale cream bands in fine flecks
                // along the hair, so the coat reads salt-and-pepper grey-brown rather than one flat grey.
                float griz = i.color.a;
                // Fine banded guard hairs (2026-12-12, second pass: the 2 cm flecks read as camouflage): hair-thin streaks along the hair,
                // ~4 mm across and ~2.5 cm long, two noises so every side of the body has them; low contrast (±30 %, a touch of
                // cream in the pale bands) and faded to the mean by the screen footprint, so from the road the coat is a smooth
                // grey-brown and only close up it is grizzled.
                float2 hairA = float2((r.x + r.z) * 260, r.y * 40), hairB = float2((r.x - r.z) * 260 + 17.3, r.y * 40 + 5.1);
                float band = 0.5 * VNoise(hairA) + 0.5 * VNoise(hairB) - 0.5;
                float foot = max(length(fwidth(hairA)), length(fwidth(hairB)));
                float g = griz * saturate(1.5 - foot) * 2 * band;   // −1 … 1 close up, 0 when a pixel covers more than ~1.5 hairs
                albedo *= 1 + 0.3 * g;
                albedo = lerp(albedo, float3(0.50, 0.46, 0.38) * dot(albedo, float3(0.3, 0.59, 0.11)) * 2.2, 0.12 * saturate(g));

                Light light = GetMainLight(TransformWorldToShadowCoord(i.positionWS));
                float3 V = normalize(_WorldSpaceCameraPos - i.positionWS);
                float ndl = dot(n, light.direction);
                float wrap = saturate((ndl + 0.45) / 1.45);                     // hair scatters light past the terminator
                float shadow = light.shadowAttenuation;
                float3 color = albedo * (light.color * wrap * shadow + SampleSH(n) * 1.1 + RallyAdditionalLights(i.positionWS, n, i.positionCS));
                float rim = pow(1 - saturate(dot(n, V)), 3);
                color += (albedo * 0.6 + 0.04) * light.color * rim * (_Sheen * (0.6 + 0.8 * shag)) * saturate(ndl + 0.6) * shadow;
                color = MixFog(color, ComputeFogFactor(TransformWorldToHClip(i.positionWS).z));
                return half4(color, 1);
            }
            ENDHLSL
        }
        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }
            ZWrite On ZTest LEqual ColorMask 0
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex ShadowVert
            #pragma fragment NullFrag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"
            float3 _LightDirection;
            Varyings ShadowVert(Attributes v)
            {
                Varyings o = (Varyings)0;
                o.positionWS = TransformObjectToWorld(v.positionOS.xyz);
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                o.positionCS = TransformWorldToHClip(ApplyShadowBias(o.positionWS, o.normalWS, _LightDirection));
                #if UNITY_REVERSED_Z
                o.positionCS.z = min(o.positionCS.z, UNITY_NEAR_CLIP_VALUE);
                #else
                o.positionCS.z = max(o.positionCS.z, UNITY_NEAR_CLIP_VALUE);
                #endif
                return o;
            }
            half4 NullFrag(Varyings i) : SV_Target { return 0; }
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
            #pragma fragment NullFrag
            half4 NullFrag(Varyings i) : SV_Target { return 0; }
            ENDHLSL
        }
    }
}
