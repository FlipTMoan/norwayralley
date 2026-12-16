// Falling rain, sleet and snow around the camera (Rally.Presentation.PrecipitationView, tasks/plan_20261215_precipitation.md).
// One static mesh of quads; each quad's vertex position is a seed in [0,1)^3. The vertex shader places the drop in a box of
// _PrecipBox around the camera, fixed in the world and moving with the accumulated fall and drift (_PrecipMove.xyz), wrapped
// so the box always surrounds the camera: no CPU work per drop, one draw. uv0 = (corner x -1/1, corner y 0/1, random, index
// / count); quads past the density (_PrecipMove.w) collapse to nothing. Rain: a thin streak along the drop's velocity relative
// to the camera (_PrecipStreak: longer and slanted towards the camera when driving). Snow: a small round flake, wobbling.
// Sleet: half of each. Drops fade in from ~1 m (none inside the cabin) and out towards the box's edge; lit by _PrecipColor.
Shader "Rally/Precip"
{
    SubShader
    {
        Tags { "Queue" = "Transparent" "RenderType" = "Transparent" "IgnoreProjector" = "True" "RenderPipeline" = "UniversalPipeline" }
        Blend SrcAlpha OneMinusSrcAlpha
        ZWrite Off
        ZTest LEqual
        Cull Off
        Pass
        {
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            float4 _PrecipBox;     // box size xyz (m)
            float4 _PrecipMove;    // world offset of the drops xyz (fall + drift, wrapped), w: share of the quads drawn
            float4 _PrecipStreak;  // drop velocity relative to the camera xyz (m/s), w: streak exposure (s)
            float4 _PrecipLook;    // x: share of snowflakes (0 rain, 0.5 sleet, 1 snow), y: alpha, z: time (s), w: flake radius (m)
            float4 _PrecipColor;   // lit colour (linear)
            float4 _PrecipFade;    // near fade from x to y (m), far fade from z to w (m)

            struct Attributes { float3 seed : POSITION; float4 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 c : TEXCOORD0; };   // c: corner x, corner y, alpha (<0 snow)

            Varyings Vert(Attributes v)
            {
                Varyings o = (Varyings)0;
                float3 box = _PrecipBox.xyz;
                float3 cam = _WorldSpaceCameraPos;
                float3 p = v.seed * box + _PrecipMove.xyz;
                p = cam - box * 0.5 + box * frac((p - cam + box * 0.5) / box);
                float r = v.uv.z;
                bool snow = r < _PrecipLook.x;
                float3 toCam = cam - p;
                float d = length(toCam);
                float a = smoothstep(_PrecipFade.x, _PrecipFade.y, d) * (1 - smoothstep(_PrecipFade.z, _PrecipFade.w, d)) * _PrecipLook.y;
                if (v.uv.w >= _PrecipMove.w) a = 0;
                float3 right = UNITY_MATRIX_V[0].xyz, up = UNITY_MATRIX_V[1].xyz;
                float pxM = 2.0 * d / (_ScreenParams.y * max(abs(UNITY_MATRIX_P._m11), 1e-4));   // metres per pixel at the drop
                if (snow)
                {
                    float t = _PrecipLook.z;
                    p.x += 0.25 * sin(t * (1.1 + r) + r * 41.0);
                    p.z += 0.25 * cos(t * (0.9 + r) + r * 67.0);
                    float s = _PrecipLook.w * (0.6 + 0.8 * frac(r * 13.7));
                    float sp = max(s, pxM * 0.9);
                    a *= saturate(s / sp) * saturate(s / sp);
                    p += (right * v.uv.x + up * (v.uv.y * 2 - 1)) * sp;
                    o.c = float3(v.uv.x, v.uv.y * 2 - 1, -max(a, 1e-5));
                }
                else
                {
                    float3 vel = _PrecipStreak.xyz;
                    float3 dir = normalize(vel + float3(0, -1e-3, 0));
                    float len = clamp(length(vel) * _PrecipStreak.w, 0.25, 2.5) * (0.7 + 0.6 * frac(r * 7.3));
                    float3 side = normalize(cross(dir, toCam / max(d, 1e-3)));
                    float w = 0.006;
                    float wp = max(w, pxM * 0.7);
                    a *= w / wp * 1.5;
                    p += -dir * len * v.uv.y + side * v.uv.x * wp;
                    o.c = float3(v.uv.x, v.uv.y, max(a, 0));
                }
                o.positionCS = a > 0 ? TransformWorldToHClip(p) : float4(0, 0, -1, 1);
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                float a;
                if (i.c.z < 0) a = -i.c.z * saturate(1 - dot(i.c.xy, i.c.xy));           // round flake
                else a = i.c.z * (1 - abs(i.c.x)) * sin(3.14159 * i.c.y);                  // streak: soft sides and ends
                clip(a - 0.003);
                return half4(_PrecipColor.rgb, a);
            }
            ENDHLSL
        }
    }
}
