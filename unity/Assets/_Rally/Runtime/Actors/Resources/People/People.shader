// The people by the road and their bicycles (Actors/PersonMesh): vertex colour is the cloth, its alpha what it is: 0 cloth, 0.5 reflective tape (headlights
// come straight back, as from a sign face), 1 a lamp (dim by day, bright in the dark, a little larger far off so it is still seen). Lit like Rally/TrafficBody without its coat:
// sun with shadows, ambient probe, street lamps and headlights, both fogs (per vertex). Within _PeopleDraw metres; dithered in over the last 25. WebGL 2 / WebGPU, target 3.5.
Shader "Rally/People"
{
    Properties { _Lamp ("Lamp brightness at night", Float) = 5 }
    HLSLINCLUDE
    #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
    #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
    #include "../../../World/Shaders/AdditionalLights.hlsl"
    #include "../../../World/Shaders/Foliage.hlsl"
    CBUFFER_START(UnityPerMaterial)
        float _Lamp;
    CBUFFER_END
    float _PeopleDraw;   // m (PersonView.SetDrawM); 0: not set, everywhere
    float4 _Xmas;        // y: darkness 0 (day) .. 1 (night), WindowLights.Darkness
    struct Attributes { float3 positionOS : POSITION; float3 normalOS : NORMAL; float4 color : COLOR; };
    struct Varyings
    {
        float4 positionCS : SV_POSITION;
        float3 positionWS : TEXCOORD0;
        float4 normalWS : TEXCOORD1;    // w how far in from the edge of the drawn range, 0..1
        float4 color : TEXCOORD2;
        float3 ambient : TEXCOORD3;
        float4 fog : TEXCOORD4;         // colour × a + rgb
    };
    Varyings Vert(Attributes v)
    {
        Varyings o;
        float3 p = TransformObjectToWorld(v.positionOS), n = TransformObjectToWorldNormal(v.normalOS);
        float d = distance(p, _WorldSpaceCameraPos);
        if (v.color.a > 0.9) p += n * min(d * 0.0009, 0.12);
        o.positionCS = TransformWorldToHClip(p);
        o.positionWS = p;
        o.normalWS = float4(n, _PeopleDraw > 0 ? saturate((_PeopleDraw - d) / 25) : 1);
        o.color = float4(SRGBToLinear(v.color.rgb), v.color.a);
        o.ambient = SampleSH(n) * (0.75 + 0.25 * n.y);
        float fog = ComputeFogFactor(o.positionCS.z);
        o.fog.rgb = RallyHeightFog(MixFog(float3(0, 0, 0), fog), p);
        o.fog.a = RallyHeightFog(MixFog(float3(1, 1, 1), fog), p).g - o.fog.g;
        return o;
    }
    // A pixel's place in the dither (interleaved gradient noise).
    void Dither(float4 cs, float keep) { if (keep < 0.999) clip(keep - frac(52.9829189 * frac(dot(cs.xy, float2(0.06711056, 0.00583715)))) - 0.001); }
    half4 Frag(Varyings i) : SV_Target
    {
        Dither(i.positionCS, i.normalWS.w);
        float3 n = normalize(i.normalWS.xyz), view = normalize(_WorldSpaceCameraPos - i.positionWS), retro;
        Light light = GetMainLight(TransformWorldToShadowCoord(i.positionWS));
        float wrap = saturate((dot(n, light.direction) + 0.2) / 1.2);
        float3 lamps = RallyAdditionalLights(i.positionWS, n, i.positionCS, view, retro);
        float tape = saturate(1 - abs(i.color.a - 0.5) * 5), lamp = saturate(i.color.a * 5 - 4);
        float3 color = i.color.rgb * (light.color * light.shadowAttenuation * wrap + i.ambient + lamps);
        color += tape * retro * i.color.rgb * 1.5;
        color = lerp(color, i.color.rgb * (0.5 + _Lamp * saturate(_Xmas.y)), lamp);
        return half4(color * i.fog.a + i.fog.rgb, 1);
    }
    float3 _LightDirection;
    Varyings ShadowVert(Attributes v)
    {
        Varyings o = (Varyings)0;
        o.positionCS = TransformWorldToHClip(ApplyShadowBias(TransformObjectToWorld(v.positionOS), TransformObjectToWorldNormal(v.normalOS), _LightDirection));
        #if UNITY_REVERSED_Z
        o.positionCS.z = min(o.positionCS.z, UNITY_NEAR_CLIP_VALUE);
        #else
        o.positionCS.z = max(o.positionCS.z, UNITY_NEAR_CLIP_VALUE);
        #endif
        return o;
    }
    half4 NullFrag(Varyings i) : SV_Target { return 0; }
    half4 DepthFrag(Varyings i) : SV_Target { Dither(i.positionCS, i.normalWS.w); return 0; }
    half4 DepthNormalsFrag(Varyings i) : SV_Target { Dither(i.positionCS, i.normalWS.w); return half4(normalize(i.normalWS.xyz), 0); }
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
            #pragma fragment DepthFrag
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
