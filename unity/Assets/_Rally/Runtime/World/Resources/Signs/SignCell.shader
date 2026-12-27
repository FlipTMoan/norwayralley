// One painted sign face from its own small texture into its cell of an atlas page (World/Signs/SignAtlas, in the player): a texel copy, no
// filtering, no flip (as Hidden/Rally/SliceCopy). The page lives on the graphics side only, so no 16 MB copy of it stays in the heap.
Shader "Hidden/Rally/SignCell"
{
    Properties { _MainTex ("Face", 2D) = "black" {} }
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
            float4 _Cell;   // x, y, width, height in texels of the page
            float4 Vert(float4 vertex : POSITION) : SV_POSITION { return mul(unity_MatrixVP, mul(unity_ObjectToWorld, float4(vertex.xyz, 1.0))); }
            float4 Frag(float4 pos : SV_POSITION) : SV_Target
            {
                int2 p = int2(pos.xy) - int2(_Cell.xy);
                if (any(p < 0) || any(p >= int2(_Cell.zw))) discard;
                return _MainTex.Load(int3(p, 0));
            }
            ENDHLSL
        }
    }
}
