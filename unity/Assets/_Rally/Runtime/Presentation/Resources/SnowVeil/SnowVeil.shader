// The low veil of drifting snow round the camera (Presentation/SnowVeilView, tasks/plan_20261230_drifting_snow.md): long soft ribbons
// lying along the wind, some decimetres over the ground the car drives on (_VeilGround: its heights in a 64 x 64 texture of 2 m cells,
// wrapped, so only the cells that come into view are written). One static mesh, one draw; nothing per ribbon on the CPU. Where, how much
// and how fast is SnowDrift.hlsl's: the gusts of the streamers on the ground, the snow cover at the height. Soft against the ground, the
// car and the houses by the depth texture. The 128 m box divides the origin's 2,048 m steps, so a rebase moves nothing.
Shader "Rally/SnowVeil"
{
    SubShader
    {
        Tags { "Queue" = "Transparent" "RenderType" = "Transparent" "IgnoreProjector" = "True" "RenderPipeline" = "UniversalPipeline" }
        Blend SrcAlpha OneMinusSrcAlpha
        ZWrite Off
        Cull Off
        Pass
        {
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            #include "../../../World/Shaders/SnowDrift.hlsl"
            #define VEIL_BOX 128.0
            TEXTURE2D(_VeilGround);
            float4 _VeilMove;    // how far the wind has carried the ribbons (world x, z, wrapped at the box), z: share drawn, w: time (s)
            struct Attributes { float3 seed : POSITION; float4 uv : TEXCOORD0; };   // uv: corner x -1/1, corner y 0/1, random, index / count
            struct Varyings { float4 positionCS : SV_POSITION; float4 q : TEXCOORD0; float3 light : TEXCOORD1; float3 ws : TEXCOORD2; };
            float Ground(float2 xz)
            {
                float2 c = xz / 2 - 0.5, f = frac(c); int2 i = (int2)floor(c), j = (i + 1) & 63; i &= 63;
                return lerp(lerp(LOAD_TEXTURE2D_LOD(_VeilGround, i, 0).r, LOAD_TEXTURE2D_LOD(_VeilGround, int2(j.x, i.y), 0).r, f.x),
                            lerp(LOAD_TEXTURE2D_LOD(_VeilGround, int2(i.x, j.y), 0).r, LOAD_TEXTURE2D_LOD(_VeilGround, j, 0).r, f.x), f.y);
            }
            Varyings Vert(Attributes v)
            {
                Varyings o = (Varyings)0; o.positionCS = float4(0, 0, -1, 1);
                float r = v.uv.z;
                if (v.uv.w >= _VeilMove.z || _DriftSnow.x <= 0.004) return o;
                float3 cam = _WorldSpaceCameraPos;
                float2 at = v.seed.xz * VEIL_BOX + _VeilMove.xy;
                at = cam.xz - VEIL_BOX * 0.5 + VEIL_BOX * frac((at - cam.xz) / VEIL_BOX + 0.5);
                float2 d = _DriftSnow.yz;
                float len = 3 + 5 * frac(r * 7.3), high = 0.25 + 0.8 * frac(r * 13.7) * frac(r * 13.7);
                float dist = distance(at, cam.xz);
                float2 q = at + _DriftSnowOff.xy;
                float gust = saturate(0.7 * RallySnowNoise(RallyDriftWrap(q), 64) + 0.3 * RallySnowNoise(RallyDriftWrap(q), 16));
                float2 end = at + d * len * v.uv.x;
                float ground = Ground(end), mid = Ground(at);
                float k = smoothstep(_DriftSnowWind.y, _DriftSnowWind.z, _DriftSnowWind.x * (0.45 + 1.1 * gust)) * _DriftSnow.x * RallySnowCover(mid);
                // No ribbon over a step in the ground (a wall, a deck's edge) or where the ground is not known.
                float a = k * k * smoothstep(3, 9, dist) * (1 - smoothstep(38, 60, dist)) * (1 - smoothstep(0.8, 2, abs(ground - mid)));
                if (a < 0.004 || mid < -900) return o;
                float3 p = float3(end.x, ground + 0.03 + high * v.uv.y, end.y);
                p.xz += float2(-d.y, d.x) * 0.35 * sin(_VeilMove.w * 1.3 + r * 40 + v.uv.x);   // they snake
                o.ws = p; o.q = float4(v.uv.x, v.uv.y, a * (0.35 + 0.65 * frac(r * 23.1)), r); o.positionCS = TransformWorldToHClip(p);
                Light l = GetMainLight(TransformWorldToShadowCoord(p));
                o.light = RallySnowDriftLit(l.color * l.shadowAttenuation, l.direction.y, SampleSH(float3(0, 1, 0)), 0);
                return o;
            }
            half4 Frag(Varyings i) : SV_Target
            {
                float ends = 1 - i.q.x * i.q.x, up = 1 - i.q.y;
                float n = RallySnowNoise(RallyDriftWrap(float2(i.q.x * 3 + i.q.w * 97 - _VeilMove.w * 1.5, i.q.y * 1.5 + i.q.w * 31) + 64), 0.5);
                float a = i.q.z * ends * ends * up * up * (0.35 + 1.1 * n) * 0.5;
                float2 uv = GetNormalizedScreenSpaceUV(i.positionCS);
                float scene = LinearEyeDepth(SampleSceneDepth(uv), _ZBufferParams), here = LinearEyeDepth(i.positionCS.z, _ZBufferParams);
                a *= saturate((scene - here) / 0.35);
                clip(a - 0.003);
                return half4(MixFog(i.light, ComputeFogFactor(TransformWorldToHClip(i.ws).z)), min(a, 0.45));
            }
            ENDHLSL
        }
    }
}
