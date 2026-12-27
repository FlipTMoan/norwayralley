// The timetable's trains (World/Trains/TrainMesh, Traffic/TrainView; tasks/plan_20261226_trains.md). Opaque, vertex colour (sRGB; a: how much it
// mirrors). TEXCOORD0.x the channel (TrainChannel): 1 a window, lit from inside in the dark (_SceneDark), 2 dark glass, 3 white and 4 red lamps of a
// front. _Ends = (lamps at the +z end, at the -z end: 1 white, -1 red, 0 none; how bright the windows; share of road dirt). Lit as Rally/TrafficBody:
// sun with shadows, ambient probe, street lamps, a clear coat mirroring the probe's sky, both fogs. _Plain = 1 (phone budget): no mirror.
Shader "Rally/Train"
{
    Properties { _Ends ("Ends", Vector) = (0, 0, 1, 0.2) _Plain ("Plain", Float) = 0 }
    HLSLINCLUDE
    #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
    #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
    #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"
    #include "../../Shaders/AdditionalLights.hlsl"
    #include "../../Shaders/Foliage.hlsl"
    CBUFFER_START(UnityPerMaterial)
        float4 _Ends;
        float _Plain;
    CBUFFER_END
    float _SceneDark;
    struct Attributes { float3 positionOS : POSITION; float3 normalOS : NORMAL; float4 color : COLOR; float2 uv : TEXCOORD0; };
    struct Varyings
    {
        float4 positionCS : SV_POSITION;
        float4 positionWS : TEXCOORD0;   // w the light it gives itself (- red)
        float4 normalWS : TEXCOORD1;     // w 1: a lit window
        float4 color : TEXCOORD2;        // a: how much it mirrors
        float4 ambient : TEXCOORD3;      // a: how bright the ground is to the sky
        float3 sky : TEXCOORD4;
        float4 fog : TEXCOORD5;          // colour x a + rgb
    };
    float3 Mirrored(float3 sky, float ground, float up) { return lerp(sky.ggg * ground, sky * (1.25 - 0.35 * saturate(up)), smoothstep(-0.12, 0.18, up)); }

    Varyings Vert(Attributes v)
    {
        Varyings o;
        float3 p = TransformObjectToWorld(v.positionOS), n = TransformObjectToWorldNormal(v.normalOS);
        o.positionCS = TransformWorldToHClip(p);
        float end = v.positionOS.z > 0 ? _Ends.x : _Ends.y, ch = v.uv.x, e = 0;
        // A lamp is a few pixels: far away it is brighter instead of smaller, as a lamp is seen (up to x6 at 170 m).
        float far = 1 + min(distance(p, _WorldSpaceCameraPos) * 0.03, 5);
        if (ch > 2.5 && ch < 3.5) e = 3.0 * saturate(end) * far; else if (ch > 3.5 && ch < 4.5) e = -1.4 * saturate(-end) * far;
        o.positionWS = float4(p, e);
        o.normalWS = float4(n, ch > 0.5 && ch < 1.5 ? _Ends.z * smoothstep(0.15, 0.6, _SceneDark) * lerp(0.35, 1, saturate((v.positionOS.y - 2.08) / 0.84)) : 0);   // brighter towards the ceiling lamps
        float3 c = SRGBToLinear(v.color.rgb);
        c = lerp(c, float3(0.13, 0.115, 0.09), _Ends.w * smoothstep(1.6, 0.2, v.positionOS.y));
        o.color = float4(c, v.color.a);
        float3 sky = SampleSH(float3(0, 1, 0));
        o.ambient = float4(SampleSH(n) * (0.75 + 0.25 * n.y), 0.7 * SampleSH(float3(0, -1, 0)).g / max(sky.g, 1e-4));
        o.sky = sky;
        float fog = ComputeFogFactor(o.positionCS.z);
        o.fog.rgb = RallyHeightFog(MixFog(float3(0, 0, 0), fog), p);
        o.fog.a = RallyHeightFog(MixFog(float3(1, 1, 1), fog), p).g - o.fog.g;
        return o;
    }
    half4 Frag(Varyings i) : SV_Target
    {
        float3 n = normalize(i.normalWS.xyz);
        Light light = GetMainLight(TransformWorldToShadowCoord(i.positionWS.xyz));
        float3 sun = light.color * light.shadowAttenuation;
        float3 color = i.color.rgb * (sun * saturate(dot(n, light.direction)) + i.ambient.rgb + RallyAdditionalLights(i.positionWS.xyz, n, i.positionCS));
        UNITY_BRANCH if (_Plain < 0.5)
        {
            float3 view = normalize(_WorldSpaceCameraPos - i.positionWS.xyz);
            float g = 1 - saturate(dot(n, view)), g4 = g * g * g * g, f = i.color.a * (0.05 + 0.5 * g4);
            color = color * (1 - f) + Mirrored(i.sky, i.ambient.a, reflect(-view, n).y) * f;
            float h = saturate(dot(n, normalize(light.direction + view))), h8 = h * h; h8 *= h8; h8 *= h8;
            color += sun * i.color.a * h8 * h8 * h8 * 0.10;
        }
        color += i.normalWS.w * float3(1.0, 0.74, 0.44) * 0.3;   // about a house's window
        color += (i.positionWS.w > 0 ? float3(1.0, 0.97, 0.88) : float3(-1.0, -0.05, -0.03)) * i.positionWS.w;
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
    half4 DepthNormalsFrag(Varyings i) : SV_Target { return half4(normalize(i.normalWS.xyz), 0); }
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
            ENDHLSL
        }
    }
}
