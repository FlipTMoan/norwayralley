// The light the garden spruces' string lights throw on the ground (World/ChristmasDecor, submesh 1 of the tile's spruce mesh):
// a disc per tree, each vertex on the drawn ground at its own place (TerrainGround.hlsl), UV0.xy the disc coordinates −1 … 1,
// UV1 = (foot x, z, seed, multicolour). Additive like Rally/LightPool (a real light per tree would be per-pixel cost in WebGL
// forward), after the ground (Transparent−50); the same season and timer gates as Rally/GardenSpruce, so the pool and the bulbs
// go on together. Bounded maths only (no NaN can bloom). Target 3.5.
Shader "Rally/GardenSprucePool"
{
    Properties
    {
        _PoolGain ("Light at the centre (linear, before the post exposure)", Range(0, 0.2)) = 0.02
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
            Offset -2, -2
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "../../Shaders/TerrainGround.hlsl"
            CBUFFER_START(UnityPerMaterial)
            float _PoolGain;
            CBUFFER_END
            float4 _Xmas;
            struct Attributes { float3 positionOS : POSITION; float4 uv : TEXCOORD0; float4 root : TEXCOORD1; };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; float2 extra : TEXCOORD1; };   // extra = (gain, fog)
            Varyings Vert(Attributes v)
            {
                Varyings o;
                float3 p = TransformObjectToWorld(v.positionOS);
                float found;
                float g = GroundHeight(p.xz, found);
                p.y = found > 0.5 ? g + v.uv.w : p.y;
                float seed = v.root.z;
                float on = step(seed, _Xmas.x - 1e-4) * step(frac(seed * 17.3) * 0.8 + 0.05, _Xmas.y);   // Rally/GardenSpruce's gates
                p = lerp(TransformObjectToWorld(float3(v.root.x, -1, v.root.y)), p, on);
                o.positionCS = TransformWorldToHClip(p);
                o.uv = v.uv.xy;
                o.extra = float2(on * saturate(_PoolGain), ComputeFogFactor(o.positionCS.z));
                return o;
            }
            half4 Frag(Varyings i) : SV_Target
            {
                float r2 = saturate(dot(i.uv, i.uv));
                float fall = (1.0 - r2) * (1.0 - r2);
                float3 c = float3(1.0, 0.8, 0.58) * (i.extra.x * fall);
                c = MixFogColor(c, float3(0, 0, 0), i.extra.y);
                return half4(clamp(c, 0.0, 1.0), 1);
            }
            ENDHLSL
        }
    }
}
