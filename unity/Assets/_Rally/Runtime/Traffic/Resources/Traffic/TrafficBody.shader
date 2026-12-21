// Traffic bodies and wheels (Traffic/VehicleMesh, tasks/plan_20261212_traffic.md §1.4): one body type per draw, instanced from CPU
// matrices (RenderMeshInstanced; WebGPU and WebGL 2 alike) with a per-instance paint and lamp state. Opaque, flat shaded, cull back.
// Vertex colour rgb is the part colour, a = 1 where the paint multiplies it; TEXCOORD0.x is the lamp channel (VehicleMesh.LampChannel):
// 1 head, 2 tail, 3 brake (tail + brake), 4 / 5 indicator left / right. _Lamps = (dipped beams and tail lamps, brake, left, right).
// Lit like Rally/Boats: sun with shadows, ambient probe, street lamps, fog and height fog.
Shader "Rally/TrafficBody"
{
    Properties { }
    HLSLINCLUDE
    #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
    #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
    #include "../../../World/Shaders/AdditionalLights.hlsl"
    #include "../../../World/Shaders/Foliage.hlsl"
    struct Attributes
    {
        float3 positionOS : POSITION;
        float3 normalOS : NORMAL;
        float4 color : COLOR;
        float2 uv : TEXCOORD0;
        UNITY_VERTEX_INPUT_INSTANCE_ID
    };
    UNITY_INSTANCING_BUFFER_START(TrafficProps)
        UNITY_DEFINE_INSTANCED_PROP(float4, _Paint)
        UNITY_DEFINE_INSTANCED_PROP(float4, _Lamps)
    UNITY_INSTANCING_BUFFER_END(TrafficProps)
    struct Varyings
    {
        float4 positionCS : SV_POSITION;
        float3 positionWS : TEXCOORD0;
        float3 normalWS : TEXCOORD1;
        float4 color : TEXCOORD2;
        float3 emission : TEXCOORD3;
    };
    Varyings Vert(Attributes v)
    {
        Varyings o;
        UNITY_SETUP_INSTANCE_ID(v);
        o.positionWS = TransformObjectToWorld(v.positionOS);
        o.normalWS = TransformObjectToWorldNormal(v.normalOS);
        o.positionCS = TransformWorldToHClip(o.positionWS);
        float4 paint = UNITY_ACCESS_INSTANCED_PROP(TrafficProps, _Paint);
        float4 lamps = UNITY_ACCESS_INSTANCED_PROP(TrafficProps, _Lamps);
        o.color = float4(v.color.a > 0.5 ? v.color.rgb * paint.rgb : v.color.rgb, 1);
        float ch = v.uv.x;
        float3 e = 0;
        if (ch > 0.5 && ch < 1.5) e = float3(1.0, 0.97, 0.88) * 2.5 * lamps.x;
        else if (ch > 1.5 && ch < 2.5) e = float3(1.0, 0.05, 0.03) * 0.8 * lamps.x;
        else if (ch > 2.5 && ch < 3.5) e = float3(1.0, 0.05, 0.03) * (0.8 * lamps.x + 2.2 * lamps.y);
        else if (ch > 3.5 && ch < 4.5) e = float3(1.0, 0.55, 0.05) * 2.5 * lamps.z;
        else if (ch > 4.5) e = float3(1.0, 0.55, 0.05) * 2.5 * lamps.w;
        o.emission = e;
        return o;
    }
    half4 Frag(Varyings i) : SV_Target
    {
        float3 n = normalize(i.normalWS);
        float3 albedo = i.color.rgb;
        Light light = GetMainLight(TransformWorldToShadowCoord(i.positionWS));
        float diffuse = saturate(dot(n, light.direction));
        float3 ambient = SampleSH(n) * (0.75 + 0.25 * n.y);
        float3 color = albedo * (light.color * diffuse * light.shadowAttenuation + ambient + RallyAdditionalLights(i.positionWS, n, i.positionCS)) + i.emission;
        color = MixFog(color, ComputeFogFactor(TransformWorldToHClip(i.positionWS).z));
        color = RallyHeightFog(color, i.positionWS);
        return half4(color, 1);
    }
    float3 _LightDirection;
    Varyings ShadowVert(Attributes v)
    {
        Varyings o;
        UNITY_SETUP_INSTANCE_ID(v);
        o.positionWS = TransformObjectToWorld(v.positionOS);
        o.normalWS = TransformObjectToWorldNormal(v.normalOS);
        o.positionCS = TransformWorldToHClip(ApplyShadowBias(o.positionWS, o.normalWS, _LightDirection));
        #if UNITY_REVERSED_Z
        o.positionCS.z = min(o.positionCS.z, UNITY_NEAR_CLIP_VALUE);
        #else
        o.positionCS.z = max(o.positionCS.z, UNITY_NEAR_CLIP_VALUE);
        #endif
        o.color = 0; o.emission = 0;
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
            Cull Back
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
            ZWrite On ZTest LEqual ColorMask 0 Cull Back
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
            ZWrite On ColorMask R Cull Back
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
            ZWrite On Cull Back
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment DepthNormalsFrag
            #pragma multi_compile_instancing
            ENDHLSL
        }
    }
}
