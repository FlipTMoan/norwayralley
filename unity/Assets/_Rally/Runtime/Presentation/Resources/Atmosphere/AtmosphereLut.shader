// The atmosphere's lookup tables (Presentation/AtmosphereLuts.cs, tasks/plan_20261212_sky.md), each a full-screen fragment
// blit into a half-float RenderTexture, so WebGPU and WebGL 2 run the same path (no compute, no 3-D render targets):
//   0 transmittance 256×64 (to the top of the atmosphere, Bruneton's uv),
//   1 multiple scattering 32×32 (Hillaire's Ψms: 64 directions × 20 steps; only when the haze changes),
//   2 sky view 192×108 at the camera's height (30 steps; every frame),
//   3 aerial perspective, a 1024×32 atlas: 32 distance slices × 32 azimuths from the sun × 32 elevations, rgb in-scatter
//     and a = mean transmittance from the camera to that distance (every frame).
// Maths in AtmosphereCommon.hlsl (after sebh/UnrealEngineSkyAtmosphere, MIT). Target 3.5.
Shader "Hidden/Rally/AtmosphereLut"
{
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" }
        ZTest Always ZWrite Off Cull Off
        HLSLINCLUDE
        #pragma target 3.5
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "../../../World/Shaders/AtmosphereCommon.hlsl"
        struct Attributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; };
        struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; };
        Varyings Vert(Attributes v)
        {
            Varyings o;
            o.positionCS = TransformObjectToHClip(v.positionOS.xyz);
            o.uv = v.uv;
            return o;
        }
        // The pixel's own uv from its position (the blit's uv may be flipped on some back ends).
        float2 PixelUv(Varyings i, float2 size) { return i.positionCS.xy / size; }
        ENDHLSL

        Pass
        {
            Name "Transmittance"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            float4 Frag(Varyings i) : SV_Target
            {
                float r, mu;
                AtmoUvToTransmittance(PixelUv(i, float2(ATMO_TRANS_W, ATMO_TRANS_H)), r, mu);
                float3 o = float3(0, r, 0), d = float3(sqrt(saturate(1 - mu * mu)), mu, 0);
                float t = AtmoRaySphere(o, d, ATMO_RT);
                float3 od = 0;
                const int N = 40;
                float dt = max(t, 0) / N;
                for (int k = 0; k < N; k++)
                {
                    float3 p = o + d * ((k + 0.5) * dt);
                    od += AtmoSampleMedium(length(p) - ATMO_RB).extinction * dt;
                }
                return float4(exp(-od), 1);
            }
            ENDHLSL
        }

        Pass
        {
            Name "MultiScatter"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            float4 Frag(Varyings i) : SV_Target
            {
                float2 uv = PixelUv(i, ATMO_MS_N.xx);
                uv = float2(AtmoFromSubUv(uv.x, ATMO_MS_N), AtmoFromSubUv(uv.y, ATMO_MS_N));
                float sunMu = uv.x * 2 - 1;
                float r = ATMO_RB + saturate(uv.y + 1e-4) * (ATMO_RT - ATMO_RB);
                float3 o = float3(0, r, 0);
                float3 sun = float3(sqrt(saturate(1 - sunMu * sunMu)), sunMu, 0);
                float3 L2 = 0, F = 0;
                const int SQ = 8, N = 20;
                for (int a = 0; a < SQ; a++)
                for (int b = 0; b < SQ; b++)
                {
                    float th = acos(1 - 2 * (a + 0.5) / SQ), ph = 2 * PI * (b + 0.5) / SQ;
                    float3 d = float3(sin(th) * cos(ph), cos(th), sin(th) * sin(ph));
                    float tg = AtmoRaySphere(o, d, ATMO_RB);
                    float ttop = AtmoRaySphere(o, d, ATMO_RT);
                    bool ground = tg >= 0;
                    float tMax = ground ? tg : max(ttop, 0);
                    float3 T = 1, l = 0, f = 0;
                    float tPrev = 0;
                    for (int k = 0; k < N; k++)
                    {
                        float t = tMax * (k + 0.3) / N;
                        float dt = t - tPrev; tPrev = t;
                        float3 p = o + d * t;
                        float rp = length(p);
                        AtmoMedium m = AtmoSampleMedium(rp - ATMO_RB);
                        float3 st = exp(-m.extinction * dt);
                        float3 ext = max(m.extinction, 1e-7);
                        float shadow = AtmoRaySphere(p, sun, ATMO_RB) >= 0 ? 0 : 1;
                        float3 S = shadow * AtmoTransmittanceToTop(rp, dot(p / rp, sun)) * m.scattering * (1.0 / (4 * PI));
                        l += T * (S - S * st) / ext;
                        f += T * (m.scattering - m.scattering * st) / ext;
                        T *= st;
                    }
                    if (ground)
                    {
                        float3 p = o + d * tMax;
                        float3 up = normalize(p);
                        float nl = saturate(dot(up, sun));
                        l += AtmoTransmittanceToTop(ATMO_RB, dot(up, sun)) * T * nl * (0.3 / PI);
                    }
                    L2 += l; F += f;
                }
                // Integrated over the sphere (4π / samples) with the isotropic phase 1 / 4π: the average.
                L2 /= SQ * SQ; F /= SQ * SQ;
                return float4(L2 / max(1 - F, 1e-3), 1);
            }
            ENDHLSL
        }

        Pass
        {
            Name "SkyView"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            float4 Frag(Varyings i) : SV_Target
            {
                float2 uv = PixelUv(i, float2(ATMO_SKY_W, ATMO_SKY_H));
                uv = float2(AtmoFromSubUv(uv.x, ATMO_SKY_W), AtmoFromSubUv(uv.y, ATMO_SKY_H));
                float r = ATMO_RB + max(_AtmoParams.x, 0.005);
                float vh = sqrt(max(r * r - ATMO_RB * ATMO_RB, 0));
                float beta = acos(clamp(vh / r, -1, 1));
                float zenithHorizon = PI - beta;
                float viewMu;
                if (uv.y < 0.5)
                {
                    float c = 1 - 2 * uv.y;
                    c = 1 - c * c;
                    viewMu = cos(zenithHorizon * c);
                }
                else
                {
                    float c = uv.y * 2 - 1;
                    viewMu = cos(zenithHorizon + beta * c * c);
                }
                float lightViewCos = -(uv.x * uv.x * 2 - 1);
                float sunMu = _AtmoParams2.z;
                float3 sun = float3(sqrt(saturate(1 - sunMu * sunMu)), sunMu, 0);
                float vs = sqrt(saturate(1 - viewMu * viewMu));
                float3 d = float3(vs * lightViewCos, viewMu, vs * sqrt(saturate(1 - lightViewCos * lightViewCos)));
                float3 o = float3(0, r, 0);
                float tg = AtmoRaySphere(o, d, ATMO_RB), ttop = AtmoRaySphere(o, d, ATMO_RT);
                float tMax = tg >= 0 ? tg : max(ttop, 0);
                float3 L, T;
                AtmoIntegrate(o, d, sun, tMax, 30, L, T);
                return float4(L, 1);
            }
            ENDHLSL
        }

        Pass
        {
            Name "Aerial"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            float4 Frag(Varyings i) : SV_Target
            {
                float2 px = i.positionCS.xy;                       // pixel centre in the 1024 × 32 atlas
                float slice = floor(px.x / ATMO_AP_AZ);
                float u = (px.x - slice * ATMO_AP_AZ) / ATMO_AP_AZ; // 0..1 within the slice: 0 towards the sun
                float v = px.y / ATMO_AP_EL;
                float el = AtmoApVToElevation(v);
                float az = u * PI;
                float sunMu = _AtmoParams2.z;
                float3 sun = float3(0, sunMu, sqrt(saturate(1 - sunMu * sunMu)));   // the sun at azimuth 0 (+z)
                float3 d = float3(sin(az) * cos(el), sin(el), cos(az) * cos(el));
                float r = ATMO_RB + max(_AtmoParams.x, 0.005);
                float3 o = float3(0, r, 0);
                float km = AtmoApDistanceOf(slice);
                // Not through the ground (a far point below the horizon is on the ground) nor out of the atmosphere.
                float ttop = AtmoRaySphere(o, d, ATMO_RT);
                float tMax = min(km, ttop > 0 ? ttop : km);
                float3 L, T;
                AtmoIntegrate(o, d, sun, tMax, 12, L, T);
                return float4(L, dot(T, 1.0 / 3.0));
            }
            ENDHLSL
        }
    }
}
