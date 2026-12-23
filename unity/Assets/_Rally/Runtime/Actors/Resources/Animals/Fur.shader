// Animal coats (Actors/AnimalMesh). Vertex colour (sRGB) is the coat's colour, its alpha the grizzle (banded guard hairs: the wolf's back).
// UV0: the vertex's rest position in the model times the animal's hair fineness, so the hair stays on the coat while the skeleton moves. UV1: x the hair
// length (0 bare .. 1 the muskox's long hair, 2 curly wool), y spots (the lynx) or gloss (-1: eyes, noses), z how far the coat faces sideways, w "calm": no strands (facing
// along the hair, or a fillet). The hair lies back and down: strands of value noise stretched along it, fine ones over broader tufts, both tilting the light as well as
// the colour; each fades to its mean once a pixel covers more than about a strand, so far off the coat is an even tone and never flickers. Lighting: a soft wrap diffuse,
// the sun's shadows, sky light darker underneath, a rim of lit hair tips; long hair breaks the outline a little. No highlight but on eyes and noses. WebGL 2 / WebGPU, target 3.5.
Shader "Rally/Fur"
{
    Properties
    {
        _Streaks ("Hair streak strength", Range(0, 1)) = 0.4
        _Sheen ("Rim of lit hair", Range(0, 1)) = 0.25
        _Ragged ("Ragged outline of long hair", Range(0, 1)) = 0.3
    }
    HLSLINCLUDE
    #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
    CBUFFER_START(UnityPerMaterial)
    float _Streaks, _Sheen, _Ragged;
    CBUFFER_END
    struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; float4 color : COLOR; float3 uv0 : TEXCOORD0; float4 uv1 : TEXCOORD1; };
    struct Varyings { float4 positionCS : SV_POSITION; float3 positionWS : TEXCOORD0; float3 normalWS : TEXCOORD1; float4 color : TEXCOORD2; float3 rest : TEXCOORD3; float4 coat : TEXCOORD4; };
    Varyings Vert(Attributes v)
    {
        Varyings o;
        o.positionWS = TransformObjectToWorld(v.positionOS.xyz);
        o.positionCS = TransformWorldToHClip(o.positionWS);
        o.normalWS = TransformObjectToWorldNormal(v.normalOS);
        o.color = v.color;
        o.rest = v.uv0; o.coat = v.uv1;
        return o;
    }
    float Hash12(float2 p) { float3 p3 = frac(p.xyx * 0.1031); p3 += dot(p3, p3.yzx + 33.33); return frac((p3.x + p3.y) * p3.z); }
    float VNoise(float2 p)
    {
        float2 c = floor(p), f = frac(p), u = f * f * (3 - 2 * f);
        return lerp(lerp(Hash12(c), Hash12(c + float2(1, 0)), u.x), lerp(Hash12(c + float2(0, 1)), Hash12(c + 1), u.x), u.y);
    }
    // A strand's shade 0..1: along the hair (0, -0.55, -0.83), across it the flank's (y, z) or the back's x by how far the coat faces sideways.
    float Strand(float3 r, float side, float dens, float len, float shift)
    {
        float along = (r.y * 0.55 + r.z * 0.83) * len + shift;
        return lerp(VNoise(float2(r.x * dens + shift * 2, along)), VNoise(float2((r.y * 0.83 - r.z * 0.55) * dens + shift, along)), smoothstep(0.25, 0.65, side));
    }
    // Tight locks of wool: rounded cells, the same from every side.
    float Curl(float3 p) { return 1 - abs(VNoise(p.xy + p.z * 0.71) + VNoise(p.zy * 1.07 + p.x * 0.63 + 5) - 1) * 1.6; }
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
                float3 n = normalize(i.normalWS), r = i.rest;
                float3 V = normalize(_WorldSpaceCameraPos - i.positionWS);
                float px = length(fwidth(r));                                   // metres of coat (at its fineness) under this pixel
                float wool = saturate(i.coat.x - 1), shag = min(i.coat.x, 1), side = i.coat.z, calm = i.coat.w, griz = i.color.a;
                float ndv = saturate(dot(n, V)), rim = pow(1 - ndv, 3);
                Light light = GetMainLight(TransformWorldToShadowCoord(i.positionWS));
                float3 sun = light.color * light.shadowAttenuation, albedo = SRGBToLinear(i.color.rgb), color;
                if (i.coat.y < -0.5)
                {
                    // Wet: the eye and the nose.
                    float3 h = normalize(light.direction + V);
                    color = albedo * (sun * saturate(dot(n, light.direction)) + SampleSH(n) + RallyAdditionalLights(i.positionWS, n, i.positionCS))
                          + pow(saturate(dot(n, h)), 60) * 0.35 * sun + SampleSH(reflect(-V, n)) * (0.03 + 0.15 * rim);
                }
                else
                {
                    float dens = lerp(230, 110, shag), len = lerp(34, 9, shag), coat = saturate(shag * 12) * (1 - 0.85 * calm);
                    float nearHair = saturate(1.6 - px * dens * 0.8), nearTuft = saturate(1.8 - px * dens * 0.2);
                    float hair = 0, tuft = 0;
                    if (nearHair > 0 && wool < 1) hair = (Strand(r, side, dens, len, 0) - 0.5) * nearHair * coat;
                    if (nearTuft > 0 && wool < 1) tuft = (Strand(r, side, dens * 0.24, len * 0.4, 7.3) - 0.5) * nearTuft * coat;
                    if (wool > 0)
                    {
                        hair = lerp(hair, 0.32 * (Curl(r * 95 + 9) - 0.5) * saturate(1.6 - px * 95), wool);
                        tuft = lerp(tuft, 0.3 * (Curl(r * 42) - 0.5) * saturate(1.8 - px * 42), wool);
                    }
                    // The outline of long hair is ragged close up.
                    float ragged = _Ragged * (wool > 0 ? 0.35 : shag) * nearHair * saturate(1 - 1.7 * calm);
                    if (ragged > 0.01) clip(ndv - ragged * Strand(r, side, dens * 0.7, 14, 3.7));
                    float blotch = VNoise(r.xz * 3.1 + r.y * 2.3) - 0.5;
                    albedo *= 1 + (_Streaks + 0.35 * shag) * hair + (0.12 + 0.4 * shag) * tuft + 0.1 * blotch;
                    if (i.coat.y > 0.01)
                    {
                        // The lynx's spots: one in most of the cells, none in some.
                        float3 q = r * 14, c0 = floor(q - 0.5);
                        float d = 9;
                        for (int k = 0; k < 8; k++)
                        {
                            float3 c = c0 + float3(k & 1, (k >> 1) & 1, k >> 2);
                            float h0 = Hash12(c.xy + c.z * 7.1);
                            float3 o = c + 0.5 + 0.5 * (float3(h0, Hash12(c.yz + c.x * 3.7), Hash12(c.zx + c.y * 5.3)) - 0.5);
                            if (h0 > 0.25) d = min(d, length(q - o) / (0.7 + 0.5 * h0));
                        }
                        albedo = lerp(albedo, albedo * float3(0.22, 0.18, 0.15), saturate(i.coat.y) * smoothstep(0.52, 0.34, d + 0.25 * hair));
                    }
                    // Grizzle: banded guard hairs, dark tips and cream bands, close up only.
                    float g = griz * 2 * hair;
                    albedo *= 1 + 0.45 * g;
                    albedo = lerp(albedo, float3(0.50, 0.46, 0.38) * dot(albedo, float3(0.3, 0.59, 0.11)) * 2.2, 0.15 * saturate(g));

                    float ndl = dot(n, light.direction) + (0.25 + 0.35 * shag) * (hair + 0.6 * tuft);
                    float wrap = saturate((ndl + 0.45) / 1.45);                     // hair scatters light past the terminator
                    wrap *= 0.65 + 0.35 * wrap;
                    float3 sky = SampleSH(n) * (0.62 + 0.38 * saturate(n.y * 0.7 + 0.75)) * 1.4;
                    color = albedo * (sun * wrap + sky + RallyAdditionalLights(i.positionWS, n, i.positionCS));
                    color += (albedo * 0.8 + 0.015) * (sky * 0.8 + sun * 0.35 * saturate(ndl + 0.5)) * rim * (_Sheen + 0.55 * shag) * coat;
                }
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
