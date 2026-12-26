// The named waterfalls (World/Nature: FallMesh, 2026-12-24). One mesh a fall, one draw. UV0.z the part:
//   0 water: a sheet draped down the rock, several columns wide; UV0.x across 0..1, UV0.y the seconds the water has travelled from the
//     top, so its streaks speed up and stretch as it falls; colour r how white it is (steep: foam; flat: dark running water), g the free
//     fall's share (a veil that waves), a fades at a break (under a road).
//   1 mist: a quad opened towards the camera (normal.xy the corner, normal.z its size), rising and growing over its life; a rainbow in
//     it when the sun stands behind the viewer.
//   2 the wet rock beside and under the water: dark, a little glossy.
//   3 a whirlpool on the sea (Saltstraumen, World/Nature/Maelstrom): UV0.xy −1..1 from its middle; 4 foam streaks on the current: UV0.x metres
//     across, UV0.y metres along; both by x (the current's strength), z its direction (1 or −1).
// _FallFlow (NatureLayer from Core/FallFlow.cs): x water 0..1, y ice 0..1, z 1 for a fall on the plain ground, not on a drawn cliff (a whirl: the current's direction), w 1 on phones and at low QUALITY: fewer noises a point. In hard frost the sheet turns to blue-white
// ice columns and the mist dies. The coarse terrain rings far from the camera are off the true ground by tens of metres: the depth (not
// the place on the screen) is pulled towards the camera by a share of the distance, so the fall stays on the drawn hillside.
// No depth write, no textures. WebGL 2 / WebGPU, target 3.5.
Shader "Rally/Fall"
{
    Properties { _FallFlow ("Water, ice", Vector) = (1, 0, 0, 0) }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent-10" "IgnoreProjector" = "True" }
        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Off
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "../../Shaders/TerrainGround.hlsl"
            #include "../../Shaders/DrawnGround.hlsl"
            #include "../../Shaders/Foliage.hlsl"
            CBUFFER_START(UnityPerMaterial)
            float4 _FallFlow;
            CBUFFER_END
            struct Attributes { float3 positionOS : POSITION; float3 normalOS : NORMAL; float4 color : COLOR; float4 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 positionWS : TEXCOORD0; float3 normalWS : TEXCOORD1; float4 uv : TEXCOORD2; float4 color : TEXCOORD3; float2 fogDist : TEXCOORD4; };

            #define PERIOD 128.0   // seconds: the time wraps here, and so do the noise's rows (no jump, no lost precision on phones)
            float Hash(float2 p) { float3 q = frac(p.xyx * 0.1031); q += dot(q, q.yzx + 33.33); return frac((q.x + q.y) * q.z); }
            // Value noise whose rows repeat every "wrap" cells.
            float Noise(float2 p, float wrap)
            {
                float2 i = floor(p), f = p - i;
                f = f * f * (3 - 2 * f);
                float y0 = i.y - wrap * floor(i.y / wrap), y1 = i.y + 1 - wrap * floor((i.y + 1) / wrap);
                return lerp(lerp(Hash(float2(i.x, y0)), Hash(float2(i.x + 1, y0)), f.x), lerp(Hash(float2(i.x, y1)), Hash(float2(i.x + 1, y1)), f.x), f.y);
            }
            float Clock() { return _Time.y - PERIOD * floor(_Time.y / PERIOD); }

            Varyings Vert(Attributes v)
            {
                Varyings o;
                float3 p = TransformObjectToWorld(v.positionOS);
                o.uv = v.uv; o.color = v.color;
                o.normalWS = v.normalOS;
                float pull = 0.6;
                if (v.uv.z > 0.5 && v.uv.z < 1.5)
                {
                    float life = 5 + 4 * v.uv.w, age = frac(Clock() / PERIOD * floor(PERIOD / life) + v.uv.w * 7.31);
                    float size = v.normalOS.z * (0.55 + 0.75 * age) * (0.55 + 0.45 * _FallFlow.x);
                    p.y += v.normalOS.z * (0.75 * age - 0.05);
                    p.xz += (float2(Hash(v.uv.ww * 97.1), Hash(v.uv.ww * 41.7 + 3)) - 0.4) * v.normalOS.z * age;
                    float3 right = UNITY_MATRIX_V[0].xyz, up = UNITY_MATRIX_V[1].xyz;
                    p += (right * v.normalOS.x + up * v.normalOS.y) * size * 0.5;
                    o.color.a = v.color.a * sin(3.14159 * age);
                    o.normalWS = float3(0, 1, 0);
                    pull = v.normalOS.z * 0.35;
                }
                else if (v.uv.z < 0.5)
                {
                    // A free fall waves in its own wind.
                    // The ground a far ring draws may be metres off the true one the water was laid on (DrawnGround.hlsl): the part on the rock goes with it.
                    float f1, f2, shift = DrawnGround(p.xz, f1) - GroundHeight(p.xz, f2);
                    if (_FallFlow.z > 0.5 && min(f1, f2) > 0.5) p.y += shift * (1 - v.color.g);
                    float w = v.color.g * (Noise(float2(v.uv.x * 3 + v.uv.w * 31, (v.uv.y * 0.8 - Clock()) * 0.5), PERIOD * 0.5) - 0.5);
                    p.xz += o.normalWS.xz * w * 2.5 * (1 - _FallFlow.y);
                }
                else if (v.uv.z > 2.5) pull = 0.1;
                float3 toCam = _WorldSpaceCameraPos - p;
                float dist = max(length(toCam), 0.01);
                o.positionWS = p;
                o.positionCS = TransformWorldToHClip(p);
                // Depth only: as if it stood nearer the camera.
                float4 near = TransformWorldToHClip(p + toCam / dist * min(pull + dist * (v.uv.z > 2.5 ? 0.004 : 0.035), dist * 0.5));
                o.positionCS.z = near.z / near.w * o.positionCS.w;
                o.fogDist = float2(ComputeFogFactor(o.positionCS.z), dist);
                o.fogDist.x = ComputeFogFactor(TransformWorldToHClip(p).z);
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                float t = Clock(), flow = _FallFlow.x, ice = _FallFlow.y, dist = i.fogDist.y;
                Light light = GetMainLight(TransformWorldToShadowCoord(i.positionWS));
                float3 sun = light.color * light.shadowAttenuation, sky = SampleSH(float3(0, 1, 0));
                float3 n = normalize(i.normalWS + float3(0, 1e-3, 0));
                float3 color; float a;
                if (i.uv.z < 0.5)
                {
                    float wide = i.uv.w * 17, white = i.color.r;
                    // Streaks: rows by travel time (2 a second), so they move with the water and stretch where it is fast.
                    float2 q = float2(i.uv.x * i.color.b * 60 + wide, i.uv.y * 2 - t * 2);
                    float s = Noise(q * float2(0.55, 1), PERIOD * 2) * 0.55 + Noise(q * float2(1.7, 2) + 3.7, PERIOD * 4) * 0.45;
                    float fine = saturate(1 - dist / 500);
                    if (_FallFlow.w < 0.5 && fine > 0) s = lerp(s, s * 0.6 + 0.4 * Noise(q * float2(4.9, 3) + 9.1, PERIOD * 6), fine);
                    // Less water: the sheet narrows and breaks into threads.
                    float edge = abs(i.uv.x * 2 - 1);
                    float reach = lerp(0.35, 1.0, sqrt(flow));
                    float side = 1 - smoothstep(reach * 0.55, reach, edge + (s - 0.5) * 0.35);
                    float body = smoothstep(0.62 - 0.62 * flow, 0.95 - 0.55 * flow, s + 0.12 * white);
                    float thread = 1;
                    if (i.color.g > 0.02) thread = saturate(0.45 + 0.9 * Noise(float2(q.x * 0.35, q.y * 0.375) + 57.1, PERIOD * 0.75) + 0.5 * (s - 0.5));   // seen from afar: denser and thinner pulses falling
                    float water = side * lerp(0.55, saturate(0.25 + body) * lerp(1, thread, i.color.g * 0.8), white);
                    // Relief: lit from the left where the streak rises, clumps of foam between bluish hollows.
                    float s2 = s - 0.05, clump = 0.5;
                    if (_FallFlow.w < 0.5)
                    {
                        s2 = Noise((q + float2(0.35, 0.12)) * float2(0.55, 1), PERIOD * 2) * 0.55 + Noise((q + float2(0.35, 0.12)) * float2(1.7, 2) + 3.7, PERIOD * 4) * 0.45;
                        clump = Noise(q * float2(0.21, 0.5) + 17.3, PERIOD);
                    }
                    float relief = saturate(0.30 + 1.15 * s * s + 0.55 * (s - s2) + 0.40 * (clump - 0.5));
                    float3 foam = lerp(float3(0.36, 0.46, 0.52), float3(0.93, 0.95, 0.96), relief), dark = float3(0.10, 0.16, 0.17) + 0.35 * smoothstep(0.55, 0.85, s);
                    float3 albedo = lerp(dark, foam, saturate(white * 1.25));
                    // Ice: standing columns that do not move, bluish in the hollows.
                    float2 c = float2(i.uv.x * i.color.b * 34 + wide, i.uv.y * 0.6);
                    float col = 0.5;
                    if (ice > 0.001) col = Noise(c, 64) * 0.65 + Noise(c * float2(2.7, 1.6) + 5, 64) * 0.35;
                    float iceA = ice * (1 - smoothstep(0.75, 1.05, edge + (col - 0.5) * 0.4)) * saturate(0.55 + white);
                    float3 iceRgb = lerp(float3(0.42, 0.60, 0.70), float3(0.86, 0.91, 0.95), smoothstep(0.25, 0.7, col));
                    water *= lerp(1, 0.35, ice);
                    a = saturate(water + iceA * (1 - water));
                    albedo = lerp(albedo, iceRgb, a > 0.001 ? saturate(iceA * (1 - water * 0.5) / a) : 0);
                    a *= i.color.a * 0.97;
                    // Water scatters: lit from every side, a little brighter facing the sun and against it.
                    float d = 0.30 + 0.38 * saturate(dot(n, light.direction)) + 0.15 * saturate(dot(normalize(i.positionWS - _WorldSpaceCameraPos), light.direction));
                    color = albedo * (sun * d + sky * 0.95);
                }
                else if (i.uv.z < 1.5)
                {
                    float2 c = i.uv.xy * 2 - 1;
                    float r = dot(c, c), nn = Noise(i.uv.xy * 3.1 + float2(i.uv.w * 57, -t * 0.5), PERIOD * 0.5) * 0.6 + 0.2;
                    if (_FallFlow.w < 0.5) nn += Noise(i.uv.xy * 7.3 + float2(i.uv.w * 23, -t), PERIOD) * 0.4 - 0.2;
                    a = saturate(1 - r) * saturate(0.15 + 1.25 * nn - 0.35 * r) * i.color.a * 0.60;
                    a *= smoothstep(0.05, 0.9, flow) * (1 - 0.85 * ice) * smoothstep(0.8, 6, dist);
                    float3 dir = normalize(i.positionWS - _WorldSpaceCameraPos);
                    float toSun = dot(dir, light.direction);
                    color = float3(0.93, 0.95, 0.96) * (sun * (0.55 + 0.35 * pow(saturate(toSun), 6)) + sky);
                    // The rainbow: 40.5° (violet) … 42.5° (red) from the point opposite the sun, while it is up and shines here.
                    float deg = acos(clamp(-toSun, -1, 1)) * 57.2958;
                    float3 bow = saturate(1 - abs(deg - float3(42.4, 41.6, 40.7)) / float3(0.9, 0.8, 0.9));
                    color += bow * sun * 0.30 * saturate(1 - dist / 700);
                }
                else if (i.uv.z > 2.5)
                {
                    float foam, deep = 0;
                    if (i.uv.z < 3.5)
                    {
                        // Three arms of foam winding in, turning as one (20 turns in the clock's period), a dark sunken eye.
                        float r = length(i.uv.xy), ang = atan2(i.uv.y, i.uv.x) + 3.4 * log(r + 0.10) - t * 6.2831853 * 20 / PERIOD;
                        float n0 = Noise(i.uv.xy * 5 + i.uv.w * 40, 4096);
                        float arms = 0.5 + 0.5 * cos(3 * ang + 2.2 * n0);
                        float ring = smoothstep(0.12, 0.4, r) * (1 - smoothstep(0.62, 1.0, r));
                        foam = smoothstep(0.45, 0.95, arms * 0.75 + n0 * 0.45) * ring * smoothstep(0.25, 0.75, flow);
                        deep = (1 - smoothstep(0.05, 0.55, r)) * smoothstep(0.3, 0.8, flow) * 0.75;
                    }
                    else
                    {
                        // Streaks drawn out along the current (7.8 m/s at its strongest), boils between them.
                        float2 q = float2(i.uv.x * 0.22, i.uv.y * 0.04 - t * 40 / PERIOD * _FallFlow.z);
                        float s = Noise(q + 13.1, 40) * 0.6 + Noise(q * float2(2.6, 2) + 4.7, 80) * 0.4;
                        foam = smoothstep(0.66 - 0.12 * flow, 0.92, s) * flow * 0.8;
                        deep = smoothstep(0.62, 0.85, Noise(float2(i.uv.x * 0.09, i.uv.y * 0.03 - t * 20 / PERIOD * _FallFlow.z) + 71.3, 20)) * flow * 0.30;
                    }
                    a = saturate(foam + deep) * i.color.a;
                    color = lerp(float3(0.012, 0.035, 0.035), float3(0.80, 0.85, 0.86), foam / max(foam + deep, 1e-3)) * (sun * saturate(light.direction.y + 0.1) + sky);
                }
                else
                {
                    float edge = abs(i.uv.x * 2 - 1);
                    float grain = Noise(i.positionWS.xz * 0.7 + i.positionWS.y * 0.4, 4096);
                    a = (1 - smoothstep(0.45, 1, edge + (grain - 0.5) * 0.5)) * 0.62 * i.color.a * (0.35 + 0.65 * sqrt(flow)) * (1 - 0.8 * ice);
                    float3 v = normalize(_WorldSpaceCameraPos - i.positionWS), h = normalize(v + light.direction);
                    color = float3(0.030, 0.032, 0.030) * (sun * saturate(dot(n, light.direction)) + sky) + sun * pow(saturate(dot(n, h)), 40) * 0.10 * grain + sky * 0.03;
                }
                color = MixFog(color, i.fogDist.x);
                color = RallyHeightFog(color, i.positionWS);
                return half4(color, a);
            }
            ENDHLSL
        }
    }
}
