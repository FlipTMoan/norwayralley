// Natural rock round a hole in the terrain (World/Torghatten): the walls, floor and roof of Torghatten's hole, vertex-coloured
// granite with a world-space grain. The terrain shader cuts the hole's profile out of the ground (TerrainClipmap.shader TunnelClip);
// this rock lies just outside that profile. UV0.x is the natural ground over the vertex (the DTM when Torghatten built it), UV0.y
// the part (0 walls and roof, 1 floor): rock above the ground + a margin is not drawn, so where the slope opens the hole the rock
// opens with it; the floor only where the ground is over it. The margin grows a little with the clipmap ring that draws the ground
// there (2 m cells out to 64 m, then 4, 8 … 128 m); from the 16 m ring on (~250 m) the whole tube is drawn, as those rings smear the
// 1 m DTM's cliffs by tens of metres (Torghatten.ClipMargin).
// Snow on up-facing rock by the season (SnowSeason.hlsl).
// Both faces are drawn (a back face lit with its normal turned round): where the coarse rings dip under the natural ground, the
// rock's outside shows instead of a gap. Vertex alpha: the sky a point sees (1 at the mouths, down to 0.55 deep inside; the sun
// beyond the shadow distance too; the ambient keeps 45 % plus the daylight let in at the mouths). WebGL 2 / WebGPU, target 3.5.
Shader "Rally/Rock"
{
    Properties { }
    HLSLINCLUDE
    #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
    #include "../../Shaders/SnowSeason.hlsl"
    // Torghatten.ClipMargin / FloorLift: the ring's cell from the distance to the camera along x or z (32 cells each way per ring).
    void ClipRock(float3 positionWS, float2 ground)
    {
        float2 d = abs(positionWS.xz - _WorldSpaceCameraPos.xz);
        float cell = 2 * exp2(max(0, ceil(log2(max(max(d.x, d.y) * 1.1, 1) / 64))));
        float margin = (cell >= 16 ? 1e4 : 1.5 + max(0, 0.35 * cell - 2.2)) - ground.y * 1.8;
        if (positionWS.y > ground.x + margin) discard;
    }
    struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; float4 color : COLOR; float2 uv : TEXCOORD0; };
    struct Varyings { float4 positionCS : SV_POSITION; float3 positionWS : TEXCOORD0; float3 normalWS : TEXCOORD1; float4 color : TEXCOORD2; float2 ground : TEXCOORD3; };
    Varyings Vert(Attributes v)
    {
        Varyings o;
        o.positionWS = TransformObjectToWorld(v.positionOS.xyz);
        o.positionCS = TransformWorldToHClip(o.positionWS);
        o.normalWS = TransformObjectToWorldNormal(v.normalOS);
        o.color = v.color;
        o.ground = v.uv;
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
        Cull Off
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
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            half4 Frag(Varyings i, FRONT_FACE_TYPE face : FRONT_FACE_SEMANTIC) : SV_Target
            {
                ClipRock(i.positionWS, i.ground);
                float3 n = normalize(i.normalWS) * IS_FRONT_VFACE(face, 1.0, -1.0);
                // Granite: a coarse and a fine grain across the faces, darker cracks.
                float3 p = i.positionWS;
                float grain = VNoise(p.xz * 0.9 + p.y * 1.3) * 0.5 + VNoise(p.zy * 3.1 + p.x * 2.7) * 0.3 + VNoise(p.xy * 7.3 + p.z * 5.1) * 0.2;
                float crack = smoothstep(0.08, 0.0, abs(VNoise(p.xz * 0.35 + p.y * 0.6) - 0.5));
                float3 albedo = SRGBToLinear(i.color.rgb) * (0.8 + 0.35 * grain) * (1 - 0.25 * crack);
                float sky = i.color.a;
                float snow = RallySnowCover(p.y) * smoothstep(0.35, 0.7, n.y + (grain - 0.5) * 0.3) * smoothstep(0.6, 0.9, sky);
                albedo = lerp(albedo, float3(0.80, 0.83, 0.88), snow);
                Light light = GetMainLight(TransformWorldToShadowCoord(p));
                // Inside, the walls also see the daylight that comes in at the mouths: the sky over the opening and the sunlit ground in front
                // of it (2026-12-18: the walls were near black). Sky alpha only dims it with depth, never to nothing.
                float3 ambient = (SampleSH(n) + SampleSH(float3(0, 1, 0)) * 0.4) * (0.45 + 0.55 * sky)
                               + light.color * saturate(light.direction.y) * 0.12 * sky;
                float3 color = albedo * (light.color * saturate(dot(n, light.direction)) * light.shadowAttenuation * sky + ambient);
                color = MixFog(color, ComputeFogFactor(TransformWorldToHClip(p).z));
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
            Varyings ShadowVert(Attributes v)
            {
                Varyings o = (Varyings)0;
                o.positionWS = TransformObjectToWorld(v.positionOS.xyz);
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                o.ground = v.uv;
                o.positionCS = TransformWorldToHClip(ApplyShadowBias(o.positionWS, o.normalWS, _LightDirection));
                #if UNITY_REVERSED_Z
                o.positionCS.z = min(o.positionCS.z, UNITY_NEAR_CLIP_VALUE);
                #else
                o.positionCS.z = max(o.positionCS.z, UNITY_NEAR_CLIP_VALUE);
                #endif
                return o;
            }
            half4 ShadowFrag(Varyings i) : SV_Target { ClipRock(i.positionWS, i.ground); return 0; }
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
            half4 NullFrag(Varyings i) : SV_Target { ClipRock(i.positionWS, i.ground); return 0; }
            ENDHLSL
        }
    }
}
