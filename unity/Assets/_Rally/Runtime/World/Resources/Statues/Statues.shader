// The Vigeland installation (World/VigelandPark, tasks/plan_20261217_vigeland.md): granite, bronze and wrought iron in plain
// low-poly forms, its trees and its paths. Opaque, vertex colour (alpha = how much snow a face takes), lit like Rally/Props (sun
// with shadows, ambient probe, street lamps, fog, height fog). Drawn as a tile mesh (the main forms), a near mesh (the paths) and
// instanced from CPU matrices (figures, groups, trees: RenderMeshInstanced, WebGPU and WebGL 2 alike). UV0 = (root x, root z, root
// y, kind) in object space: kind 1 a path vertex, put on the drawn ground at its own root (TerrainGround.hlsl, as the verges) and
// lifted a little more with distance; kind 2 a deciduous crown, which in the leafless season (LeafSeason.hlsl) draws in and turns
// twig grey round the trunk (the instance origin); kind 0 rigid (placed on the CPU ground when built). Snow on up-facing faces by
// the season's cover at that height (SnowSeason.hlsl). Target 3.5.
Shader "Rally/Statues"
{
    Properties
    {
        _SnowColor ("Snow", Color) = (0.90, 0.92, 0.96, 1)
    }
    HLSLINCLUDE
    #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
    #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
    #include "../../Shaders/TerrainGround.hlsl"
    #include "../../Shaders/LeafSeason.hlsl"
    #include "../../Shaders/AdditionalLights.hlsl"
    #include "../../Shaders/Foliage.hlsl"

    CBUFFER_START(UnityPerMaterial)
    float4 _SnowColor;
    CBUFFER_END

    struct Attributes
    {
        float3 positionOS : POSITION;
        float3 normalOS : NORMAL;
        float4 color : COLOR;
        float4 root : TEXCOORD0;
        UNITY_VERTEX_INPUT_INSTANCE_ID
    };
    struct Varyings
    {
        float4 positionCS : SV_POSITION;
        float3 positionWS : TEXCOORD0;
        float3 normalWS : TEXCOORD1;
        float4 color : TEXCOORD2;
    };

    float3 StatueToWorld(Attributes v, inout float4 color)
    {
        float3 ws = TransformObjectToWorld(v.positionOS);
        int kind = (int)round(v.root.w);
        if (kind == 1)
        {
            float3 rootWS = TransformObjectToWorld(v.root.xzy);
            float found;
            float g = GroundHeight(rootWS.xz, found);
            float dist = distance(rootWS.xz, _WorldSpaceCameraPos.xz);
            ws.y = (found > 0.5 ? g : rootWS.y) + 0.06 + 0.0015 * dist;
        }
        else if (kind == 2)
        {
            float bare = RallyLeafOff(ws.y, 0);
            float3 axis = TransformObjectToWorld(float3(0, v.positionOS.y, 0));
            ws.xz = lerp(ws.xz, axis.xz, 0.3 * bare);
            color.rgb = lerp(color.rgb, float3(0.30, 0.28, 0.26), bare);
            color.a *= 1 - 0.6 * bare;
        }
        return ws;
    }

    Varyings Vert(Attributes v)
    {
        Varyings o;
        UNITY_SETUP_INSTANCE_ID(v);
        o.color = v.color;
        o.positionWS = StatueToWorld(v, o.color);
        o.normalWS = TransformObjectToWorldNormal(v.normalOS);
        o.positionCS = TransformWorldToHClip(o.positionWS);
        return o;
    }

    float Hash21(float2 p) { p = frac(p * float2(123.34, 456.21)); p += dot(p, p + 45.32); return frac(p.x * p.y); }

    half4 Frag(Varyings i) : SV_Target
    {
        float3 n = normalize(i.normalWS);
        float3 albedo = SRGBToLinear(i.color.rgb);   // vertex colours are sRGB bytes (the hex colours); light in linear
        float grain = Hash21(floor(i.positionWS.xz * 7) + floor(i.positionWS.y * 7));
        albedo *= 0.93 + 0.14 * grain;
        float cover = max(RallySnowCover(i.positionWS.y), RallyLineSnow(i.positionWS.y, 0.5, 0));
        float snow = i.color.a * cover * smoothstep(0.25, 0.6, n.y + (grain - 0.5) * 0.25);
        albedo = lerp(albedo, _SnowColor.rgb, snow);
        Light light = GetMainLight(TransformWorldToShadowCoord(i.positionWS));
        float diffuse = saturate(dot(n, light.direction));
        float3 ambient = SampleSH(n) * (0.75 + 0.25 * n.y);
        float3 color = albedo * (light.color * diffuse * light.shadowAttenuation + ambient + RallyAdditionalLights(i.positionWS, n, i.positionCS));
        color = MixFog(color, ComputeFogFactor(TransformWorldToHClip(i.positionWS).z));
        color = RallyHeightFog(color, i.positionWS);
        return half4(color, 1);
    }

    float3 _LightDirection;
    Varyings ShadowVert(Attributes v)
    {
        Varyings o;
        UNITY_SETUP_INSTANCE_ID(v);
        o.color = v.color;
        o.positionWS = StatueToWorld(v, o.color);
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
    half4 DepthNormalsFrag(Varyings i) : SV_Target { return half4(normalize(i.normalWS), 0); }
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
            #pragma multi_compile_instancing
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _SHADOWS_SOFT
            #pragma multi_compile_fog
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _CLUSTER_LIGHT_LOOP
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
            #pragma multi_compile_instancing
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
            #pragma multi_compile_instancing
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
            #pragma multi_compile_instancing
            ENDHLSL
        }
    }
}
