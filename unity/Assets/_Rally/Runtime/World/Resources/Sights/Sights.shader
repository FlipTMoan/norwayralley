// The OSM sights' models (World/Sights: SightMesh, tasks/plan_20261214_osm_features.md): wind turbines, masts, towers, lighthouses,
// dam crests, bus-stop signs and shelters, brown sight signs. Opaque, vertex colour; positions are tile-local with absolute heights
// (the ground was read on the CPU). Colour alpha 1: a red aviation light, 0.5: a lighthouse lamp — both glow after dark (global
// _SceneDark from SkyAndTime), the red one blinking at ~20 per minute (medium intensity type B, as Norwegian wind farms), all
// lights of the world in step. UV0.w = 1: a rotor vertex, turned about the hub UV0.xyz on a horizontal axis looking along yaw UV1.x,
// phase UV1.y, ~14 rpm. Lit like Rally/Props: sun with shadows, ambient probe, street lamps, fog and height fog. Target 3.5.
Shader "Rally/Sights"
{
    Properties
    {
        _Rpm ("Rotor rpm", Float) = 14
    }
    HLSLINCLUDE
    #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
    #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
    #include "../../Shaders/AdditionalLights.hlsl"
    #include "../../Shaders/Foliage.hlsl"
    CBUFFER_START(UnityPerMaterial)
    float _Rpm;
    CBUFFER_END
    float _SceneDark;   // global (SkyAndTime): 0 day … ~0.9 night
    struct Attributes
    {
        float3 positionOS : POSITION;
        float3 normalOS : NORMAL;
        float4 color : COLOR;
        float4 hub : TEXCOORD0;    // rotor hub (object space), w = 1 on a rotor
        float2 axis : TEXCOORD1;   // rotor axis yaw (radians from +z), phase
    };
    struct Varyings
    {
        float4 positionCS : SV_POSITION;
        float3 positionWS : TEXCOORD0;
        float3 normalWS : TEXCOORD1;
        float4 color : TEXCOORD2;
    };
    float3 RotateAxis(float3 v, float3 k, float a)
    {
        float c = cos(a), s = sin(a);
        return v * c + cross(k, v) * s + k * dot(k, v) * (1 - c);
    }
    void Turn(inout float3 p, inout float3 n, float4 hub, float2 axis)
    {
        if (hub.w < 0.5) return;
        float3 k = float3(sin(axis.x), 0, cos(axis.x));
        float a = _Time.y * _Rpm * (6.2831853 / 60.0) + axis.y;
        p = hub.xyz + RotateAxis(p - hub.xyz, k, a);
        n = RotateAxis(n, k, a);
    }
    Varyings Vert(Attributes v)
    {
        Varyings o;
        float3 p = v.positionOS, n = v.normalOS;
        Turn(p, n, v.hub, v.axis);
        o.positionWS = TransformObjectToWorld(p);
        o.normalWS = TransformObjectToWorldNormal(n);
        o.positionCS = TransformWorldToHClip(o.positionWS);
        o.color = v.color;
        return o;
    }
    half4 Frag(Varyings i) : SV_Target
    {
        float3 n = normalize(i.normalWS);
        float3 albedo = i.color.rgb;
        Light light = GetMainLight(TransformWorldToShadowCoord(i.positionWS));
        float diffuse = saturate(dot(n, light.direction));
        float3 ambient = SampleSH(n) * (0.75 + 0.25 * n.y);
        float3 color = albedo * (light.color * diffuse * light.shadowAttenuation + ambient + RallyAdditionalLights(i.positionWS, n, i.positionCS));
        float night = smoothstep(0.25, 0.6, _SceneDark);
        if (i.color.a > 0.75)        // red aviation light: 1 s on, 2 s off (wind farms flash together)
            color = lerp(color, float3(6, 0.15, 0.05), night * step(frac(_Time.y / 3.0), 0.33));
        else if (i.color.a > 0.25)   // lighthouse lantern: steady warm light
            color = lerp(color, float3(5, 4.2, 2.6), night);
        // Lights stay visible through fog a while (a glow carries further than a facet).
        float fog = ComputeFogFactor(TransformWorldToHClip(i.positionWS).z);
        if (i.color.a > 0.25) fog = lerp(fog, 1, night * 0.7);
        color = MixFog(color, fog);
        color = RallyHeightFog(color, i.positionWS);
        return half4(color, 1);
    }
    float3 _LightDirection;
    Varyings ShadowVert(Attributes v)
    {
        Varyings o;
        float3 p = v.positionOS, n = v.normalOS;
        Turn(p, n, v.hub, v.axis);
        o.positionWS = TransformObjectToWorld(p);
        o.normalWS = TransformObjectToWorldNormal(n);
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
            Cull Off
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
            ZWrite On ZTest LEqual ColorMask 0 Cull Off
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
            ZWrite On ColorMask R Cull Off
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
            ZWrite On Cull Off
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment DepthNormalsFrag
            ENDHLSL
        }
    }
}
