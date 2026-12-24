// -previewInside (Editor/PreviewInside.cs): a depth target as raw numbers in a float texture. Editor only.
Shader "Hidden/Rally/PreviewDepth"
{
    SubShader
    {
        Pass
        {
            ZTest Always ZWrite Off Cull Off
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment frag
            #include "UnityCG.cginc"
            UNITY_DECLARE_DEPTH_TEXTURE(_PreviewDepth);
            float4 frag(v2f_img i) : SV_Target { return SAMPLE_DEPTH_TEXTURE(_PreviewDepth, i.uv).r; }
            ENDCG
        }
    }
}
