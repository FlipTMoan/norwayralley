// Boulders, fence posts and power poles of the near scenery (World/Scenery: SceneryMesh.Props, tasks/plan_20261212_shores.md).
// Opaque, vertex colour (alpha = how much snow the part takes). The mesh carries no ground height: every vertex has its root
// (UV0.xy, object-local xz) and its height over the ground there (position y), and is put on the drawn ground at its root
// (TerrainGround.hlsl, as the verges), so props follow re-carves and fine tiles. With distance a part shrinks into the ground
// at its root by its rank (UV0.z) between _Fade.x and _Fade.y (no popping when the cell goes). Snow on up-facing faces by the
// season's cover at that height (SnowSeason.hlsl) and above the snow line. Lit like the verges: sun with shadows, the ambient
// probe, the street lamps; fog and height fog. Target 3.5 (WebGL 2 / WebGPU).
Shader "Rally/Props"
{
    Properties
    {
        _Fade ("Fade start, end (m)", Vector) = (210, 300, 0, 0)
        _SnowColor ("Snow", Color) = (0.90, 0.92, 0.96, 1)
    }
    HLSLINCLUDE
    #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
    #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
    #include "../../Shaders/TerrainGround.hlsl"
    #include "../../Shaders/DrawnGround.hlsl"
    #include "../../Shaders/SnowSeason.hlsl"
    #include "../../Shaders/AdditionalLights.hlsl"
    #include "../../Shaders/Foliage.hlsl"

    CBUFFER_START(UnityPerMaterial)
    float4 _Fade, _SnowColor;
    CBUFFER_END

    struct Attributes
    {
        float3 positionOS : POSITION;
        float3 normalOS : NORMAL;
        float4 color : COLOR;
        float4 root : TEXCOORD0;   // root xz (object), fade rank
    };
    struct Varyings
    {
        float4 positionCS : SV_POSITION;
        float3 positionWS : TEXCOORD0;
        float3 normalWS : TEXCOORD1;
        float4 color : TEXCOORD2;
    };

    float3 PropToWorld(Attributes v)
    {
        float3 rootWS = TransformObjectToWorld(float3(v.root.x, 0, v.root.y));
        float found;
        float ground = DrawnGround(rootWS.xz, found);   // as the ring there draws it: a boulder on a hillside 100-300 m off stood in the air or in the ground
        float3 ws = TransformObjectToWorld(float3(v.positionOS.x, 0, v.positionOS.z));
        float dist = distance(rootWS.xz, _WorldSpaceCameraPos.xz);
        float density = saturate((_Fade.y - dist) / max(_Fade.y - _Fade.x, 1));
        float keep = saturate((density - v.root.z * 0.999) * 6) * found;
        ws.xz = rootWS.xz + (ws.xz - rootWS.xz) * keep;
        ws.y = ground + v.positionOS.y * keep;
        return ws;
    }

    float Hash21(float2 p) { p = frac(p * float2(123.34, 456.21)); p += dot(p, p + 45.32); return frac(p.x * p.y); }

    Varyings Vert(Attributes v)
    {
        Varyings o;
        o.positionWS = PropToWorld(v);
        o.normalWS = TransformObjectToWorldNormal(v.normalOS);
        o.positionCS = TransformWorldToHClip(o.positionWS);
        o.color = v.color;
        return o;
    }

    half4 Frag(Varyings i) : SV_Target
    {
        float3 n = normalize(i.normalWS);
        float3 albedo = i.color.rgb;
        // fine grain so a facet is not one flat colour
        float grain = Hash21(floor(i.positionWS.xz * 9) + floor(i.positionWS.y * 9));
        albedo *= 0.92 + 0.16 * grain;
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
        o.positionWS = PropToWorld(v);
        o.normalWS = TransformObjectToWorldNormal(v.normalOS);
        o.positionCS = TransformWorldToHClip(ApplyShadowBias(o.positionWS, o.normalWS, _LightDirection));
        #if UNITY_REVERSED_Z
        o.positionCS.z = min(o.positionCS.z, UNITY_NEAR_CLIP_VALUE);
        #else
        o.positionCS.z = max(o.positionCS.z, UNITY_NEAR_CLIP_VALUE);
        #endif
        o.color = 0;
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
            ENDHLSL
        }
    }
}
