// Planes in the sky (Rally.Presentation.AirTrafficView, tasks/plan_20261214_planes.md): tiny low-poly airliners, their contrails
// and their navigation lights in one dynamic mesh. Vertices hold true world positions (2–12 km up, up to ~100 km away); like
// Rally/Stars each is drawn at the far plane along its direction from the camera, so the shape keeps its true angular size and
// terrain and everything opaque hide it by depth. uv0.x says what a vertex is: 0 body (uv1 = the plane's centre; scaled about it
// to stay at least ~3 px long), 1 contrail (uv0.y across the band, -1..1), 2 light (normal.xy = the corner; a screen-space
// Gaussian a few px wide, additive). colour.a < 0: hidden (no quad). uv0.z = 1: a low plane taking off or landing near the camera
// (tasks/plan_20261221_airport_traffic.md): drawn at its true depth (runway, hills and houses hide it), under the sky's clouds,
// in the scene's fog, without the horizon fade.
// Light: the sun as seen from cruise height (it sets ~3.5° later up there, so trails glow after sunset), reddened through the
// long low path at dawn and dusk (pink-orange trails), the clouds' _SunColor; bodies only by day, lights only show against a dark
// sky, contrails go dark with the sun. Hidden by the sky's clouds (SkyClouds.hlsl: the lower deck fully, the cirrus partly, so
// trails read as just under it) and faded into the haze near the horizon.
Shader "Rally/Planes"
{
    Properties
    {
        _CloudScale ("Cloud scale (as Rally/Sky)", Float) = 1.6
        _MinPx ("Smallest body length (px)", Float) = 3.0
    }
    SubShader
    {
        Tags { "Queue" = "Transparent-498" "RenderType" = "Transparent" "IgnoreProjector" = "True" "RenderPipeline" = "UniversalPipeline" }
        Blend One OneMinusSrcAlpha
        ZWrite On   // the low planes' parts sort by depth; the far ones write the far plane's depth, which hides nothing
        ZTest LEqual
        Cull Back
        Pass
        {
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            float3 _SunDir, _SunColor;
            float _SkyDay, _SkyDim;
            #include "../../../World/Shaders/SkyClouds.hlsl"
            CBUFFER_START(UnityPerMaterial)
            float _CloudScale, _MinPx;
            CBUFFER_END

            struct Attributes { float3 positionOS : POSITION; float3 normal : NORMAL; float4 color : COLOR; float4 uv0 : TEXCOORD0; float3 centre : TEXCOORD1; };
            struct Varyings { float4 positionCS : SV_POSITION; half4 color : COLOR; float3 g : TEXCOORD0; float kind : TEXCOORD1; float2 fog : TEXCOORD2; };

            Varyings Vert(Attributes v)
            {
                Varyings o = (Varyings)0;
                float3 cam = _WorldSpaceCameraPos;
                float kind = v.uv0.x;
                float3 rc = v.centre - cam;
                float dc = max(length(rc), 1);
                float3 dirC = rc / dc;
                float pxA = 2.0 / (_ScreenParams.y * max(abs(UNITY_MATRIX_P._m11), 1e-4));   // radians per pixel
                float3 p = v.positionOS;
                if (kind < 0.5) p = v.centre + (p - v.centre) * max(1, _MinPx * pxA * dc / 38.0);
                float3 dir = normalize(p - cam);
                bool nearPlane = v.uv0.z > 0.5;
                float4 cs = nearPlane ? mul(UNITY_MATRIX_VP, float4(p, 1)) : mul(UNITY_MATRIX_VP, float4(cam + dir * 50.0, 1));
                float hw = 3.5;   // light sprites: px from the centre to the quad's edge (sigma 0.8 px)
                if (kind > 1.5) cs.xy += v.normal.xy * hw * 2 / _ScreenParams.xy * cs.w;
                if (!nearPlane)
                {
            #if UNITY_REVERSED_Z
                    cs.z = cs.w * 1e-6;
            #else
                    cs.z = cs.w * (1 - 1e-6);
            #endif
                }
                o.fog = float2(nearPlane ? ComputeFogFactor(cs.z) : 0, nearPlane ? 1 : 0);
                // The sky's clouds in front: the deck hides everything, the cirrus (at the trails' height) half.
                float dens, core;
                float deck = DeckCover(dirC, _CloudScale, dens, core);
                float ci = CirrusCover(dirC, _CloudScale);
                float clear = nearPlane ? 1 : (1 - deck) * (1 - (kind > 0.5 && kind < 1.5 ? 0.45 : 0.6) * ci);
                float horizon = nearPlane ? 1 : smoothstep(0.01, 0.08, dirC.y);
                // The sun from cruise height: up to ~3.5° under the ground's horizon still lights a plane; the low path reddens.
                float3 sun = SafeNormalize(_SunDir);
                float sunlit = smoothstep(-0.065, -0.02, sun.y);
                float e = max(sun.y + 0.06, 0.004);
                float3 tint = exp(-float3(0.015, 0.06, 0.15) * min(1 / (e + 0.02), 40) * 0.3);
                float3 light = _SunColor * tint * sunlit;
                float a = v.color.a;
                float3 rgb;
                if (kind < 0.5)
                {
                    float3 n = SafeNormalize(v.normal);
                    float3 toEye = -dir;
                    float glint = pow(saturate(dot(reflect(-sun, n), toEye)), 60) * 5;
                    rgb = v.color.rgb * (light * (0.3 + 0.7 * saturate(dot(n, sun))) + _SunColor * _SkyDay * (0.22 + 0.12 * n.y)) + light * glint;
                    a *= saturate(_SkyDay * 3);   // no body against the night sky (only its lights)
                }
                else if (kind < 1.5)
                {
                    rgb = _SunColor * (0.85 * tint * sunlit + 0.15 * _SkyDay);   // as the cirrus: the sun's light, a little sky
                    a *= saturate(sunlit * 3);
                }
                else
                {
                    rgb = v.color.rgb * (1 - 0.85 * _SkyDay);   // lights read only against a darkening sky
                    a = 1;
                    o.g = float3(v.normal.xy * hw / 0.8, 0);
                }
                float k = clear * horizon;
                // Hidden (no primitive): a slot not in use, or a body or light that cannot be seen (all its vertices alike). A trail's
                // vertices differ along it, so a faded one keeps its place and draws with alpha 0.
                bool trail = kind > 0.5 && kind < 1.5;
                if (!(v.color.a >= 0) || (!trail && !(k * a > 1e-4))) cs = float4(0, 0, 0, -1);
                o.positionCS = cs;
                rgb *= exp2(-_SkyDim);
                o.color = kind > 1.5 ? half4(min(rgb * k, 64), 0) : half4(min(rgb, 64), saturate(a * k));
                o.kind = kind;
                if (kind > 0.5 && kind < 1.5) o.g = float3(v.uv0.y, 0, 0);
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                float fogI = i.fog.y > 0.5 ? ComputeFogIntensity(i.fog.x) : 1;   // a low plane: the scene's fog (1 = clear)
                if (i.kind > 1.5) return half4(i.color.rgb * fogI * exp(-0.5 * dot(i.g.xy, i.g.xy)), 0);   // a light: additive Gaussian
                float a = i.color.a;
                if (i.kind > 0.5) a *= exp(-2.5 * i.g.x * i.g.x);   // a trail: soft across
                float3 rgb = i.fog.y > 0.5 ? MixFog(i.color.rgb, i.fog.x) : i.color.rgb;
                return half4(rgb * a, a);
            }
            ENDHLSL
        }
    }
}
