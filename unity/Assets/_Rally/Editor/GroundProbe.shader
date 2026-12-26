// -previewFalls (PreviewFalls.GpuCheck): the heights the vertex shaders get, one small triangle a point: r DrawnGround, g GroundHeight, b found, a the point's number + 1.
Shader "Hidden/Rally/GroundProbe"
{
    SubShader
    {
        Pass
        {
            Cull Off ZWrite Off ZTest Always
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "../Runtime/World/Shaders/TerrainGround.hlsl"
            #include "../Runtime/World/Shaders/DrawnGround.hlsl"
            struct Attributes { float3 positionOS : POSITION; float4 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; float4 v : TEXCOORD0; };
            Varyings Vert(Attributes a)
            {
                Varyings o;
                float f, g;
                o.positionCS = float4(a.positionOS.xy, 0.5, 1);
                o.v = float4(DrawnGround(a.uv.xy, f), GroundHeight(a.uv.xy, g), 0, a.uv.z + 1);
                o.v.z = f;
                return o;
            }
            float4 Frag(Varyings i) : SV_Target { return i.v; }
            ENDHLSL
        }
    }
}
