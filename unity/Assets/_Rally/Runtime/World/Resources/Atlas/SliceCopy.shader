// One terrain atlas slice from its staging texture into a render-texture array (World/TileAtlas.BlitSlices, WebGL 2, where
// Graphics.CopyTexture is unsupported): every target texel reads the staging texel under it with a texel fetch, in full
// precision. Unity's own blit samples at half precision (mediump in GLSL ES), which moved metre-scale heights by up to a
// metre and broke the splat weights (2026-12-09). No filtering, no flip: the fragment's own pixel is both read and written.
Shader "Hidden/Rally/SliceCopy"
{
    Properties { _MainTex ("Staging slice", 2D) = "black" {} }
    SubShader
    {
        ZTest Always ZWrite Off Cull Off Blend Off
        Pass
        {
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            float4x4 unity_ObjectToWorld;
            float4x4 unity_MatrixVP;
            Texture2D<float4> _MainTex;
            float4 Vert(float4 vertex : POSITION) : SV_POSITION { return mul(unity_MatrixVP, mul(unity_ObjectToWorld, float4(vertex.xyz, 1.0))); }
            float4 Frag(float4 pos : SV_POSITION) : SV_Target { return _MainTex.Load(int3(int2(pos.xy), 0)); }
            ENDHLSL
        }
    }
}
