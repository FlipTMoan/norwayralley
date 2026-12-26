// The lamps of the garage cars (Vehicle/CarLamps), one mesh and one draw a car: the lenses lie on the model's own surface (cut at the lamp
// table), a glow stands before each lamp and a red shine on the road behind. Added light, depth-tested, no textures; a red lens also covers what is under it.
// Three kinds of vertices (TEXCOORD0.x): 0 a lens (TEXCOORD1.xy −1..1 across it), 1 a glow (at the lamp's middle; TEXCOORD1 = its corner and the lens's half size),
// 2 the shine (TEXCOORD1.xy −1..1). TEXCOORD0.y the lamp (CarLampPart: 1 head, 2 tail and brake, 3 brake, 4 reversing), .z its side
// (−1 left, 1 right), .w how round the lens is (0 a rectangle … 1 an ellipse). NORMAL = where the lamp points.
// _CarLampRear = (tail lamps, brake, reversing, how dark it is 0..1), _CarLampFront = (left and right head lamp, shine on the road 0..1, mist 0..1);
// _CarLampPlain 1 = small glows (phones, QUALITY without full traffic). By day only the lenses show, and the head lamps from afar.
// A lamp is seen from in front of it and a little from the side, never through the car. Same numbers for every car: target 3.5.
Shader "Rally/CarLamps"
{
    SubShader
    {
        Tags { "Queue" = "Transparent+10" "RenderType" = "Transparent" "IgnoreProjector" = "True" "RenderPipeline" = "UniversalPipeline" }
        Pass
        {
            Name "Lamps"
            Tags { "LightMode" = "UniversalForward" }
            Blend One OneMinusSrcAlpha
            ZWrite Off
            ZTest LEqual
            Cull Off
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            float4 _CarLampRear, _CarLampFront;
            float _CarLampPlain;

            struct Attributes { float3 positionOS : POSITION; float3 normalOS : NORMAL; float4 kind : TEXCOORD0; float4 at : TEXCOORD1; };
            struct Varyings { float4 positionCS : SV_POSITION; float4 at : TEXCOORD0; half4 color : TEXCOORD1; };   // at: xy across, z roundness, w kind

            // The point's depth as if it lay nearer the eye by m metres: over the paint it lies on, still behind what stands before it.
            float4 Nearer(float3 ws, float3 toCam, float m)
            {
                float4 cs = TransformWorldToHClip(ws), near = TransformWorldToHClip(ws + toCam * m);
                cs.z = near.z / near.w * cs.w;
                return cs;
            }

            Varyings Vert(Attributes v)
            {
                Varyings o = (Varyings)0;
                float dark = _CarLampRear.w, mist = _CarLampFront.w;
                float part = v.kind.y;
                bool head = part < 1.5, back = part > 3.5;
                float lit = head ? (v.kind.z < 0 ? _CarLampFront.x : _CarLampFront.y) : back ? 0.33 * _CarLampRear.z
                          : (part < 2.5 ? 0.34 * _CarLampRear.x : 0) + 1.1 * _CarLampRear.y;
                float3 color = head ? float3(1.0, 0.88, 0.66) : back ? float3(1.0, 0.95, 0.86) : float3(1.0, 0.035, 0.018);

                float3 ws = TransformObjectToWorld(v.positionOS), axis = TransformObjectToWorldDir(v.normalOS);
                float3 toCam = _WorldSpaceCameraPos - ws;
                float d = max(length(toCam), 0.5);
                toCam /= d;
                float facing = dot(axis, toCam), gain, cover = 0;
                float4 cs;
                if (v.kind.x < 0.5)
                {
                    cs = Nearer(ws, toCam, 0.03);
                    // Seen from afar a lens is a few pixels: brighter instead of smaller (as Rally/TrafficBody).
                    gain = (head ? 1.3 : 1) * smoothstep(-0.3, -0.1, facing) * lerp(0.55, 1, smoothstep(-0.1, 0.6, facing)) * (1 + min(d * 0.03, 3));
                    cover = head || back ? 0 : 0.92;   // red glass: also in the beams of the car behind
                    o.at = float4(v.at.xy, v.kind.w, 0);
                }
                else if (v.kind.x < 1.5)
                {
                    float plain = _CarLampPlain;
                    float seen = smoothstep(0.02, 0.45, facing);
                    // The glow's standard deviation: the lens and a rim, wider in mist, never under 1.5 pixels.
                    float sigma = (sqrt(v.at.z * v.at.w) * 0.55 + lerp(0.035, 0.025, plain)) * (back ? 0.7 : 1) * (1 + 0.8 * mist * (1 - 0.5 * plain));
                    float px = 2.0 / (_ScreenParams.y * max(abs(UNITY_MATRIX_P._m11), 1e-4)) * d;   // metres a pixel
                    float s = max(sigma, 1.5 * px);
                    float show = max(dark, head ? saturate(d / 60 - 0.5) : 0);
                    gain = seen * show * (head ? 0.16 : 0.28) * lerp(1, 0.75, saturate(s / sigma - 1)) * (1 + min(d * 0.02, 2));
                    float k = lit * gain > 0.002 ? 3 * s : 0;                                       // off: no pixels
                    cs = TransformWorldToHClip(ws + toCam * min(0.45, d * 0.1));
                    cs.xy += v.at.xy * k * float2(abs(UNITY_MATRIX_P._m00), abs(UNITY_MATRIX_P._m11));
                    o.at = float4(v.at.xy * 3, 0, 1);
                }
                else
                {
                    gain = 0.012 * _CarLampFront.z * dark * saturate(1.5 - d * 0.02);
                    cs = Nearer(ws, toCam, 0.2);
                    if (lit * gain < 1e-4) cs = float4(0, 0, -10, 1);
                    o.at = float4(v.at.xy, 0, 2);
                }
                gain *= lerp(ComputeFogIntensity(ComputeFogFactor(cs.z)), 1, 0.3);                    // a lamp is seen further into fog than what it lights
                o.positionCS = cs;
                o.color = half4(color * (lit * gain), cover);
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                float2 p = i.at.xy;
                float r2 = dot(p, p), a;
                if (i.at.w < 0.5)
                {
                    // The lens: a soft edge along its outline, brightest in the middle.
                    float edge = lerp(max(abs(p.x), abs(p.y)), sqrt(r2), i.at.z), w = max(fwidth(edge), 0.06);
                    a = saturate((1 - edge) / w) * (0.6 + 0.9 * exp(-3 * r2));
                }
                else if (i.at.w < 1.5) a = (exp(-0.5 * r2) + 0.5 * exp(-3.5 * r2)) * saturate(1 - r2 / 9);
                else { float q = saturate(1 - p.x * p.x); a = q * q * exp(1.3 * p.y - 0.8) * smoothstep(-1, -0.4, p.y) * smoothstep(1, 0.45, p.y); }   // strongest just behind the bumper, fading under the car and backwards
                return half4(i.color.rgb * a, i.color.a * saturate(a));
            }
            ENDHLSL
        }
    }
}
