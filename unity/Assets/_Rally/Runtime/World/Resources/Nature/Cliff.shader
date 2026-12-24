// The sharp cliffs (World/Nature: CliffMesh, 2026-12-24): bare Norwegian rock drawn over the terrain where its coarse rings would round the
// edges off. Vertex colour: r heath and moss, g light in the hollows, a how solid: thinned out with a dither towards the square's edge and
// on gentle ground, where the terrain is right itself. The colour comes from noise in the mesh's own metres: grey gneiss and granite with
// rust, dark water stains and joints running down the steep faces, ledges across. Snow lies on what is flat (SnowSeason.hlsl). As Rally/Fall,
// the depth is pulled towards the camera by _Pull × distance (+ 0.5 m), so the terrain's rounded edge stays behind it. WebGL 2 / WebGPU, target 3.5.
Shader "Rally/Cliff"
{
    Properties { _Pull ("Depth pull per metre", Float) = 0.03 }
    HLSLINCLUDE
    #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
    #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
    #include "../../Shaders/SnowSeason.hlsl"
    #include "../../Shaders/Foliage.hlsl"
    CBUFFER_START(UnityPerMaterial)
    float _Pull;
    CBUFFER_END
    struct Attributes { float3 positionOS : POSITION; float3 normalOS : NORMAL; float4 color : COLOR; };
    struct Varyings { float4 positionCS : SV_POSITION; float3 positionWS : TEXCOORD0; float3 normalWS : TEXCOORD1; float4 color : TEXCOORD2; float3 local : TEXCOORD3; };
    float Hash(float2 p) { float3 q = frac(p.xyx * 0.1031); q += dot(q, q.yzx + 33.33); return frac((q.x + q.y) * q.z); }
    float Noise(float2 p)
    {
        float2 i = floor(p), f = p - i;
        f = f * f * (3 - 2 * f);
        return lerp(lerp(Hash(i), Hash(i + float2(1, 0)), f.x), lerp(Hash(i + float2(0, 1)), Hash(i + 1), f.x), f.y);
    }
    Varyings Vert(Attributes v)
    {
        Varyings o;
        o.local = v.positionOS;
        o.positionWS = TransformObjectToWorld(v.positionOS);
        o.normalWS = TransformObjectToWorldNormal(v.normalOS);
        o.color = v.color;
        o.positionCS = TransformWorldToHClip(o.positionWS);
        float3 toCam = _WorldSpaceCameraPos - o.positionWS;
        float dist = max(length(toCam), 0.01);
        float4 near = TransformWorldToHClip(o.positionWS + toCam / dist * min(_Pull * (17 + dist), dist * 0.3));
        o.positionCS.z = near.z / near.w * o.positionCS.w;
        return o;
    }
    void Thin(float a, float4 positionCS) { clip(a - 0.02 - 0.96 * InterleavedGradientNoise(positionCS.xy, 0)); }
    ENDHLSL
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }
        Cull Back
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
            // The relief: bands along the face (x), joints down it, ledges across.
            float Relief(float2 f, float steep, float fine)
            {
                float broad = Noise(f * float2(0.045, 0.012)), joints = Noise(f * float2(0.21, 0.035) + 7.7), ledges = Noise(f * float2(0.03, 0.16) + 3.1);
                float h = broad * 0.45 + joints * 0.35 * steep + ledges * 0.35;
                if (fine > 0.01) h += fine * (Noise(f * float2(1.1, 0.35)) * 0.16 + Noise(f * 2.9) * 0.07);
                return h;
            }
            half4 Frag(Varyings i) : SV_Target
            {
                Thin(i.color.a, i.positionCS);
                float3 n = normalize(i.normalWS), p = i.local;
                float dist = distance(i.positionWS, _WorldSpaceCameraPos), steep = smoothstep(0.75, 0.35, n.y), fine = saturate(1.2 - dist / 250);
                // Coordinates on the face: along the slope's contour and up it; on flat rock x and z.
                float2 along = normalize(float2(-n.z, n.x) + float2(1e-4, 0));
                along = floor(along * 2 + 0.5) / 2;   // eight directions: the pattern does not swim over a round face
                float2 f = lerp(p.xz, float2(dot(p.xz, along), p.y), step(0.5, steep));
                float h = Relief(f, steep, fine), e = lerp(2.5, 0.35, fine);
                float hx = Relief(f + float2(e, 0), steep, fine) - h, hy = Relief(f + float2(0, e), steep, fine) - h;
                float3 t = normalize(float3(-n.z, 0, n.x) + float3(1e-4, 0, 0)), b = cross(t, n);
                float bump = lerp(5.0, 1.1, fine);
                float3 nb = normalize(n - (t * hx + (b.y > 0 ? b : -b) * hy) * bump / e);
                float3 rock = lerp(float3(0.135, 0.132, 0.128), float3(0.33, 0.315, 0.29), smoothstep(0.30, 0.95, h));
                float rust = smoothstep(0.55, 0.85, Noise(f * float2(0.07, 0.015) + 21.3)) * steep;
                rock = lerp(rock, rock * float3(1.25, 0.98, 0.74), rust * 0.7);
                float stain = smoothstep(0.62, 0.9, Noise(f * float2(0.33, 0.012) + 51.7)) * steep;
                rock *= 1 - 0.5 * stain;
                float3 heath = lerp(float3(0.085, 0.105, 0.040), float3(0.150, 0.115, 0.060), 0.65 * RallyLeafless(i.positionWS.y) + 0.35 * Noise(p.xz * 0.06));
                float moss = i.color.r * smoothstep(0.30, 0.55, Noise(p.xz * 0.11) + 0.35 * i.color.r);
                float3 albedo = lerp(rock, heath, moss * 0.9);
                float snow = RallySnowCover(i.positionWS.y) * smoothstep(0.50, 0.72, n.y + (h - 0.6) * 0.55);
                albedo = lerp(albedo, float3(0.80, 0.83, 0.88), snow);
                nb = normalize(lerp(nb, n, max(snow, moss) * 0.7));
                Light light = GetMainLight(TransformWorldToShadowCoord(i.positionWS));
                float3 color = albedo * (light.color * saturate(dot(nb, light.direction)) * light.shadowAttenuation + SampleSH(nb) * (0.45 + 0.55 * i.color.g));
                color = MixFog(color, ComputeFogFactor(TransformWorldToHClip(i.positionWS).z));
                color = RallyHeightFog(color, i.positionWS);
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
            #pragma fragment ShadowFrag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"
            float3 _LightDirection;
            float4 ShadowVert(Attributes v) : SV_POSITION
            {
                float4 c = TransformWorldToHClip(ApplyShadowBias(TransformObjectToWorld(v.positionOS), TransformObjectToWorldNormal(v.normalOS), _LightDirection));
                #if UNITY_REVERSED_Z
                c.z = min(c.z, UNITY_NEAR_CLIP_VALUE);
                #else
                c.z = max(c.z, UNITY_NEAR_CLIP_VALUE);
                #endif
                return c;
            }
            half4 ShadowFrag() : SV_Target { return 0; }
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
            #pragma fragment DepthFrag
            half4 DepthFrag(Varyings i) : SV_Target { Thin(i.color.a, i.positionCS); return 0; }
            ENDHLSL
        }
        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormals" }
            ZWrite On
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment DepthNormalsFrag
            half4 DepthNormalsFrag(Varyings i) : SV_Target { Thin(i.color.a, i.positionCS); return half4(normalize(i.normalWS), 0); }
            ENDHLSL
        }
    }
}
