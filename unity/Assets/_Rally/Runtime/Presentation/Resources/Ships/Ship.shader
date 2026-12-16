// The international car ferries (Presentation/SeaFerryView, tasks/plan_20261216_intl_ferries.md). Opaque, vertex colour; colour
// alpha = window/deck-light mask, glowing warm by night (_SceneDark from SkyAndTime). Lit by the sun with shadows and the
// ambient probe; fog and the terrain's height fog (the same rule as Foliage.hlsl's RallyHeightFog). Target 3.5.
Shader "Rally/Ship"
{
    Properties
    {
        _WindowColor ("Lit windows", Color) = (1.0, 0.78, 0.45, 1)
        _WindowGain ("Lit windows gain", Float) = 2.2
    }
    HLSLINCLUDE
    #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
    #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
    CBUFFER_START(UnityPerMaterial)
    float4 _WindowColor; float _WindowGain;
    CBUFFER_END
    float _SceneDark;
    float4 _RallyHeightFog;
    float _RallyHeightFogThin;

    struct Attributes { float3 positionOS : POSITION; float3 normalOS : NORMAL; float4 color : COLOR; };
    struct Varyings { float4 positionCS : SV_POSITION; float3 positionWS : TEXCOORD0; float3 normalWS : TEXCOORD1; float4 color : TEXCOORD2; };

    Varyings Vert(Attributes v)
    {
        Varyings o;
        o.positionWS = TransformObjectToWorld(v.positionOS);
        o.normalWS = TransformObjectToWorldNormal(v.normalOS);
        o.positionCS = TransformWorldToHClip(o.positionWS);
        o.color = v.color;
        return o;
    }

    half4 Frag(Varyings i) : SV_Target
    {
        float3 n = normalize(i.normalWS);
        Light light = GetMainLight(TransformWorldToShadowCoord(i.positionWS));
        float diffuse = saturate(dot(n, light.direction));
        float3 ambient = SampleSH(n) * (0.75 + 0.25 * n.y);
        float3 color = i.color.rgb * (light.color * diffuse * light.shadowAttenuation + ambient);
        float night = smoothstep(0.2, 0.6, _SceneDark);
        color += i.color.a * night * _WindowColor.rgb * _WindowGain;
        color = MixFog(color, ComputeFogFactor(i.positionCS.z));
        float dist = distance(i.positionWS, _WorldSpaceCameraPos);
        float f = 1 - exp(-_RallyHeightFog.x * (1 - saturate(_RallyHeightFogThin)) * dist * saturate(1 - (i.positionWS.y - _RallyHeightFog.y) / 250));
        color = lerp(color, unity_FogColor.rgb, saturate(f));
        return half4(color, 1);
    }

    float3 _LightDirection;
    Varyings ShadowVert(Attributes v)
    {
        Varyings o = (Varyings)0;
        o.positionWS = TransformObjectToWorld(v.positionOS);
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
    }
}
