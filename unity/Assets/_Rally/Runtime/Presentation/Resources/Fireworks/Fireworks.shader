// New Year fireworks (Rally.Presentation.FireworksView, tasks/plan_20261221_fireworks.md): every particle of every burst in one
// dynamic mesh, 4 vertices a particle. The CPU writes a particle once (start, velocity, birth, life, drag, gravity, colours); this
// shader moves it in closed form (linear drag toward the wind plus gravity, the same as Core/Fireworks.Ballistic), so nothing is
// touched per frame but the uniforms. Kinds (uv2.w): 0 star (a streak from its position a trail-time ago, white-hot turning to its
// colour, fading), 1 rocket head (a bright orange streak), 2 smoke (a soft grey puff, alpha-blended, growing and drifting),
// 3 crackle pop (a flickering white point), 4 flash (a big soft glow for a moment), 5 a distant burst in one sprite (a ring of
// stars opening with rays from the centre and a faint halo on the sky, drawn in the fragment; no particles). Emissive kinds go out additive (alpha 0, the
// premultiplied blend), dimmed by day (_FwGlow), by the weather's visibility and above the cloud base. Particles never shrink
// under ~1.5 px (their light spread over the wider quad). Plain vertex/fragment, no instancing: WebGL 2 safe.
Shader "Rally/Fireworks"
{
    Properties { }
    SubShader
    {
        Tags { "Queue" = "Transparent" "RenderType" = "Transparent" "IgnoreProjector" = "True" "RenderPipeline" = "UniversalPipeline" }
        Blend One OneMinusSrcAlpha
        ZWrite Off
        ZTest LEqual
        Cull Off
        Pass
        {
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            // x now (s since the view's epoch), y glow (1 night … ~0.1 day), z visibility (m), w cloud base (m a.s.l.)
            float4 _FwTime;
            float4 _FwOrigin;   // world position of the view's anchor
            float4 _FwWind;     // m/s (world x, y, z)
            float4 _FwSmoke;    // smoke colour (lit by the ambient light)

            struct Attributes
            {
                float3 start : POSITION;    // m from the anchor
                float3 vel : NORMAL;        // m/s at birth
                float4 uv0 : TEXCOORD0;     // corner across (-1/1), end (0 head, 1 tail), birth, life
                float4 uv1 : TEXCOORD1;     // drag, gravity, half width (m), trail (s)
                float4 uv2 : TEXCOORD2;     // colour (HDR), kind
                float4 uv3 : TEXCOORD3;     // late colour, seed 0..1
            };
            struct Varyings { float4 positionCS : SV_POSITION; half4 color : COLOR; float3 q : TEXCOORD0; float2 aux : TEXCOORD1; };

            float3 Move(float3 start, float3 v0, float k, float g, float t)
            {
                k = max(k, 1e-3);
                float3 term = _FwWind.xyz + float3(0, -g / k, 0);
                return start + term * t + (v0 - term) * ((1 - exp(-k * t)) / k);
            }

            float Hash(float n) { return frac(sin(n) * 43758.5453); }

            Varyings Vert(Attributes v)
            {
                Varyings o = (Varyings)0;
                float age = _FwTime.x - v.uv0.z, life = v.uv0.w;
                float kind = v.uv2.w;
                if (!(age >= 0 && age < life)) { o.positionCS = float4(0, 0, 0, -1); return o; }
                float k = v.uv1.x, g = v.uv1.y, size = v.uv1.z;
                float3 head = Move(v.start, v.vel, k, g, age) + _FwOrigin.xyz;
                float3 cam = _WorldSpaceCameraPos;
                float3 toP = head - cam;
                float dist = max(length(toP), 1);
                float pxA = 2.0 / (_ScreenParams.y * max(abs(UNITY_MATRIX_P._m11), 1e-4));
                float lifeT = age / life;
                bool streak = kind < 1.5;
                if (kind > 1.5 && kind < 2.5) size *= 1 + 0.35 * age;   // smoke spreads
                float minHalf = 0.75 * pxA * dist;
                float hw = max(size, minHalf);
                float thin = size / hw;
                float3 p;
                if (streak)
                {
                    float tl = max(age - v.uv1.w, 0);
                    float3 tail = Move(v.start, v.vel, k, g, tl) + _FwOrigin.xyz;
                    float3 axis = head - tail;
                    float len = length(axis);
                    float3 along = len > 1e-3 ? axis / len : float3(0, 1, 0);
                    float3 across = normalize(cross(along, toP) + float3(1e-5, 0, 0));
                    float3 endP = v.uv0.y < 0.5 ? head + along * hw : tail - along * hw;
                    p = endP + across * v.uv0.x * hw;
                }
                else
                {
                    float3 right = UNITY_MATRIX_V[0].xyz, up = UNITY_MATRIX_V[1].xyz;
                    p = head + (right * v.uv0.x + up * (v.uv0.y * 2 - 1)) * hw;
                }
                o.positionCS = mul(UNITY_MATRIX_VP, float4(p, 1));

                // Light: hot white first, the colour, the late colour, fading out; crackle flickers, the flash dies at once.
                float3 c = v.uv2.rgb;
                float a = 0;
                float seed = v.uv3.w;
                if (kind < 0.5)
                {
                    c = lerp(float3(4, 3.6, 3.2), c, saturate(age / 0.12));
                    c = lerp(c, v.uv3.rgb, smoothstep(0.35, 0.9, lifeT));
                    float fade = pow(saturate(1 - lifeT), 1.4);
                    float twinkle = lifeT > 0.6 ? 0.55 + 0.45 * step(0.5, Hash(floor(age * 18) + seed * 131)) : 1;
                    c *= fade * twinkle;
                }
                else if (kind < 1.5) c *= 0.8 + 0.2 * Hash(floor(age * 30) + seed * 71);
                else if (kind < 2.5)
                {
                    a = 0.2 * smoothstep(0, 1.2, age) * (1 - lifeT) * thin;
                    c = _FwSmoke.rgb * a;
                }
                else if (kind < 3.5) c *= step(0.45, Hash(floor(age * 28) + seed * 197)) * (1 - lifeT);
                else if (kind < 4.5) c *= exp(-age / 0.07);
                else c *= pow(saturate(1 - lifeT), 1.3);   // a distant burst fades as it opens
                if (kind < 1.5 || kind > 2.5)
                {
                    float vis = exp(-3 * dist / max(_FwTime.z, 1));
                    float cloud = 1 - smoothstep(_FwTime.w - 15, _FwTime.w + 15, head.y);
                    c *= _FwTime.y * vis * cloud * thin;
                }
                else a *= saturate(exp(-2 * dist / max(_FwTime.z, 1)));
                o.color = half4(min(c, 64), a);
                o.q = float3(v.uv0.x, streak ? 0 : v.uv0.y * 2 - 1, kind);
                o.aux = float2(0.85 * (1 - exp(-3.5 * age)), seed);   // kind 5: the ring's radius (0..1 of the sprite) and its seed
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                float r2 = i.q.x * i.q.x + i.q.y * i.q.y;
                float f = exp(-2.8 * r2);
                if (i.q.z > 1.5 && i.q.z < 2.5) return half4(i.color.rgb * f, i.color.a * f);   // smoke: premultiplied, alpha-blended
                if (i.q.z > 4.5)
                {
                    // A distant burst: stars on a ring at aux.x, rays behind them toward the centre, a halo lighting the sky round it.
                    float r = sqrt(r2), rho = i.aux.x;
                    float ang = atan2(i.q.y, i.q.x);
                    float rays = pow(abs(cos(ang * 9 + i.aux.y * 40)), 24);
                    float ring = exp(-pow((r - rho) / 0.07, 2));
                    float trail = step(r, rho) * smoothstep(0, rho + 1e-3, r) * 0.35;
                    float v = rays * (ring * 2.5 + trail) + 0.06 * exp(-r2 * 3);
                    return half4(i.color.rgb * v, 0);
                }
                return half4(i.color.rgb * f, 0);                                                // light: additive
            }
            ENDHLSL
        }
    }
}
