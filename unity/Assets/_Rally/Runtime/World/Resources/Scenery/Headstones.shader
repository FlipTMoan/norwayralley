// Cemetery headstones (World/Scenery: Cemeteries, SceneryLayer.DrawStones; tasks/plan_20261217_cemeteries.md). One tiny slab mesh,
// instanced from CPU matrices (RenderMeshInstanced; WebGPU and WebGL 2 alike): the matrix carries the stone's place on the map, its
// yaw and its width / height / thickness, never its height — the vertex is put on the drawn ground at the stone's foot
// (TerrainGround.hlsl, as Rally/Props), so stones follow re-carves and fine tiles. Stone colour from a hash of its size (stable when
// the floating origin moves): grey and dark granite, black polished stone, a little red granite and pale marble. Beyond _Fade.x a
// stone sinks into the ground by its rank, gone by _Fade.y (the scenery cell's reach), so nothing pops. Snow on the top by the
// season (SnowSeason.hlsl). Lit like the props. Target 3.5 (WebGL 2 / WebGPU).
Shader "Rally/Headstones"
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
        UNITY_VERTEX_INPUT_INSTANCE_ID
    };
    struct Varyings
    {
        float4 positionCS : SV_POSITION;
        float3 positionWS : TEXCOORD0;
        float3 normalWS : TEXCOORD1;
        float4 color : TEXCOORD2;   // rgb stone colour, a snow take
    };

    float Hash31(float3 p) { p = frac(p * float3(0.1031, 0.1030, 0.0973)); p += dot(p, p.yzx + 33.33); return frac((p.x + p.y) * p.z); }

    // The instance's size (the matrix columns' lengths): its seed.
    float3 InstanceSize()
    {
        return float3(length(UNITY_MATRIX_M._m00_m10_m20), length(UNITY_MATRIX_M._m01_m11_m21), length(UNITY_MATRIX_M._m02_m12_m22));
    }

    float3 StoneColour(float h)
    {
        float3 c = float3(0.47, 0.47, 0.46);                       // grey granite
        if (h < 0.30) c = float3(0.20, 0.20, 0.21);                 // dark / black polished
        else if (h < 0.40) c = float3(0.10, 0.10, 0.11);
        else if (h < 0.50) c = float3(0.46, 0.33, 0.30);            // red granite
        else if (h < 0.58) c = float3(0.78, 0.77, 0.74);            // pale marble / limestone
        else if (h < 0.80) c = float3(0.38, 0.38, 0.38);
        return c;
    }

    float3 StoneToWorld(float3 positionOS, out float h)
    {
        float3 rootWS = TransformObjectToWorld(float3(0, 0, 0));
        float found;
        float ground = GroundHeight(rootWS.xz, found);
        float3 ws = TransformObjectToWorld(positionOS);
        h = Hash31(InstanceSize() * 17.0);
        float dist = distance(rootWS.xz, _WorldSpaceCameraPos.xz);
        float density = saturate((_Fade.y - dist) / max(_Fade.y - _Fade.x, 1));
        float keep = saturate((density - h * 0.999) * 6) * found;
        ws.y = ground + (ws.y - rootWS.y) * keep;
        ws.xz = rootWS.xz + (ws.xz - rootWS.xz) * keep;
        return ws;
    }

    Varyings Vert(Attributes v)
    {
        Varyings o;
        UNITY_SETUP_INSTANCE_ID(v);
        float h;
        o.positionWS = StoneToWorld(v.positionOS, h);
        o.normalWS = TransformObjectToWorldNormal(v.normalOS);
        o.positionCS = TransformWorldToHClip(o.positionWS);
        o.color = float4(StoneColour(frac(h * 7.31)), v.color.a);
        return o;
    }

    half4 Frag(Varyings i) : SV_Target
    {
        float3 n = normalize(i.normalWS);
        float3 albedo = i.color.rgb;
        float grain = Hash31(floor(i.positionWS * 24));
        albedo *= 0.9 + 0.2 * grain;
        float cover = max(RallySnowCover(i.positionWS.y), RallyLineSnow(i.positionWS.y, 0.5, 0));
        float snow = i.color.a * cover * smoothstep(0.35, 0.7, n.y);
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
        float h;
        o.positionWS = StoneToWorld(v.positionOS, h);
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
