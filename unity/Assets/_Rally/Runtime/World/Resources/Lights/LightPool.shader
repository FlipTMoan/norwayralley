// The light the street lamps throw on the road at night (World/Lights: LightMesh.BuildPools, one mesh per tile): an ellipse per
// mast lying a few centimetres over the drawn ground, its UV0.xy the ellipse coordinates (−1 … 1) and UV0.z the mast's switch
// point. Not a real light (WebGL forward: every extra light is per-pixel cost): additive, the light an LED pool sends back
// from asphalt (_PoolGain, linear, at the centre; the night's post exposure lifts it like the rest). A multiplying blend
// (dst × (1 + light)) was tried first and left the pools invisible: the night road under them is nearly black. The added
// light fades with the fog (MixFogColor towards black). All maths bounded (saturate, no divide,
// no pow, no normalize): a NaN here would bloom over the whole road. WebGL 2 / WebGPU, target 3.5.
Shader "Rally/LightPool"
{
    Properties
    {
        _PoolColor ("Pool light (LED 4000 K)", Color) = (1.0, 0.81, 0.65, 1)
        _PoolGain ("Light at the centre (linear, before the post exposure)", Range(0, 0.5)) = 0.05
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent-50" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }
        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            Blend One One
            ZWrite Off
            ZTest LEqual
            Cull Back
            Offset -2, -2   // over the road ribbon (Rally/Road draws at -1, -1)
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "../../Shaders/TerrainGround.hlsl"   // RallyEdgeShift: follows the ground's blend into the far terrain at the edge of the streamed world
            CBUFFER_START(UnityPerMaterial)
            float4 _PoolColor;
            float _PoolGain;
            CBUFFER_END
            float _StreetLampGlow;
            struct Attributes { float4 positionOS : POSITION; float3 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 uv : TEXCOORD0; float fog : TEXCOORD1; };
            Varyings Vert(Attributes v)
            {
                Varyings o;
                float3 ws = TransformObjectToWorld(v.positionOS.xyz); ws.y += RallyEdgeShift(ws.xz);
                o.positionCS = TransformWorldToHClip(ws);
                o.uv = v.uv;
                o.fog = ComputeFogFactor(o.positionCS.z);
                return o;
            }
            half4 Frag(Varyings i) : SV_Target
            {
                float r2 = saturate(dot(i.uv.xy, i.uv.xy));
                float fall = (1.0 - r2) * (1.0 - r2);                          // soft edge, 0 at the rim
                float on = saturate((_StreetLampGlow - i.uv.z) * 20.0);        // LampSwitch.Mast (Fade 0.05)
                float3 c = _PoolColor.rgb * (saturate(_PoolGain) * fall * on);
                c = MixFogColor(c, float3(0, 0, 0), i.fog);
                return half4(clamp(c, 0.0, 1.0), 1);
            }
            ENDHLSL
        }
    }
}
