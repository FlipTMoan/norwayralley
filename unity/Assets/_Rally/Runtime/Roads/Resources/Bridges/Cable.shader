// Thin members of the large bridges (Roads/BridgeShapes, BridgeShapeLayer): main cables, stays, hangers, truss bars. Each bar is a quad
// turned to the camera in the vertex shader, as wide as the bar but at least ~_MinPixels; its alpha is the real width over the drawn width,
// so a 0.6 m cable at 5 km is a faint steady line, not a dotted one (as Rally/Wire). Shaded as a round bar across its width. Bars of the
// Web mesh fade out over _Fade. Two materials draw the same mesh: _Solid, an opaque one with depth for what is wider than a pixel (the haze
// drawn after the opaques reads the depth, DepthOnly / DepthNormals below: a blended hanger took the haze of the mountain behind it, 2026-12-24), and a blended one for the
// rest, after the water, which writes no depth. Target 3.5.
Shader "Rally/Cable"
{
    Properties
    {
        _Fade ("Fade start, end (m)", Vector) = (60000, 64000, 0, 0)
        _MinPixels ("Least width (px)", Float) = 1.0
        _Solid ("1: the part a pixel or more wide, opaque; 0: the thinner part, blended", Float) = 0
        _Src ("", Float) = 5
        _Dst ("", Float) = 10
        _ZW ("", Float) = 0
    }
    HLSLINCLUDE
    #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
    #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
    #include "../../../World/Shaders/Foliage.hlsl"

    CBUFFER_START(UnityPerMaterial)
    float4 _Fade;
    float _MinPixels, _Solid;
    CBUFFER_END

    struct Attributes
    {
        float3 positionOS : POSITION;
        float4 color : COLOR;
        float4 bar : TEXCOORD0;   // unit direction, radius; its sign the side
    };
    struct Varyings
    {
        float4 positionCS : SV_POSITION;
        float3 positionWS : TEXCOORD0;
        float4 color : TEXCOORD1;   // rgb, coverage
        float4 across : TEXCOORD2;  // unit side vector, −1..1 across
    };

    Varyings Vert(Attributes v)
    {
        Varyings o;
        float3 p = TransformObjectToWorld(v.positionOS);
        float3 toCam = _WorldSpaceCameraPos - p;
        float dist = max(length(toCam), 0.01);
        float3 side = cross(v.bar.xyz, toCam);
        side *= rsqrt(max(dot(side, side), 1e-12));
        float pixel = dist * 2 / (abs(UNITY_MATRIX_P[1][1]) * _ScreenParams.y);
        float r = abs(v.bar.w), s = v.bar.w < 0 ? -1 : 1;
        float w = max(r, pixel * _MinPixels * 0.5);
        p += side * (w * s);
        o.positionWS = p;
        o.positionCS = TransformWorldToHClip(p);
        o.color = float4(v.color.rgb, saturate(r / w) * saturate((_Fade.y - dist) / max(_Fade.y - _Fade.x, 1)));
        o.across = float4(side, s);
        return o;
    }
    void Part(float a) { clip(_Solid > 0.5 ? a - 0.97 : 0.97 - a); }
    half4 DepthFrag(Varyings i) : SV_Target { Part(i.color.a); return 0; }
    half4 DepthNormalsFrag(Varyings i) : SV_Target { Part(i.color.a); return half4(normalize(_WorldSpaceCameraPos - i.positionWS), 0); }
    ENDHLSL
    SubShader
    {
        Tags { "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent+1" "IgnoreProjector" = "True" }
        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            Blend [_Src] [_Dst]
            ZWrite [_ZW]
            Cull Off
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog
            half4 Frag(Varyings i) : SV_Target
            {
                Part(i.color.a);
                Light light = GetMainLight();
                float x = clamp(i.across.w, -1, 1);
                float3 n = normalize(i.across.xyz * x + normalize(_WorldSpaceCameraPos - i.positionWS) * sqrt(saturate(1 - x * x)));
                float3 color = SRGBToLinear(i.color.rgb) * (SampleSH(n) + light.color * saturate(dot(n, light.direction)));
                color = MixFog(color, ComputeFogFactor(TransformWorldToHClip(i.positionWS).z));
                color = RallyHeightFog(color, i.positionWS);
                return half4(color, i.color.a);
            }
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
            #pragma fragment DepthFrag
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
