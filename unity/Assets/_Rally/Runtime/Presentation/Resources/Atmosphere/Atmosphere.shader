// The air in front of the land (tasks/plan_20261212_sky.md): one full-screen triangle blended over the frame before the
// ground fog and post-processing (Presentation/AtmospherePass.cs), reading only the depth texture. Per pixel, from the
// visible surface's distance and direction:
//  - cloud shadows: the surface → sun ray meets the cloud base (_CloudShadowParams2.x m above sea level) where a tileable
//    noise texture, fixed in UTM and drifting with the forecast wind, is thresholded by the same deck cover as the sky's
//    clouds (SkyClouds.hlsl DeckCover); the sunlit share of the light is taken off under a cloud (Core/AirLook.CloudShadow);
//  - aerial perspective: the Hillaire atlas (AtmosphereCommon.hlsl AtmoAerial): surface × transmittance + in-scatter,
//    the in-scatter greying to the fog colour under cloud and at night; the weather's own exp² fog (URP, in every shader)
//    keeps its share in front of it;
//  - slope mist: a patchy band at the cloud base in humid weather (Core/AirLook.SlopeMist), integrated exactly (erf).
// Blend One SrcAlpha: out = src.rgb + dst × src.a. Sky pixels get only the mist (the sky draws its own atmosphere).
// All maths bounded (a NaN would bloom over the screen). WebGL 2 / WebGPU, target 3.5.
Shader "Hidden/Rally/Atmosphere"
{
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Transparent" }
        Pass
        {
            Name "Atmosphere"
            ZTest Always
            ZWrite Off
            Cull Off
            Blend One SrcAlpha
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            #include "../../../World/Shaders/AtmosphereCommon.hlsl"

            TEXTURE2D(_CloudShadowNoise); SAMPLER(sampler_CloudShadowNoise);
            float4 _CloudShadowParams;   // x strength (0 = none), y cover threshold, z 1 / edge width (noise units), w 1 / noise period (m)
            float4 _CloudShadowParams2;  // x cloud base (m above sea level), yz noise offset (m: UTM of the origin minus the wind's drift, mod period)
            float4 _MistParams;          // x amount, y band middle (m above sea level), z half thickness (m), w density per m at full mist
            float4 _AtmoFog;             // rgb the scene's fog colour (linear), a the URP exp² density
            float4 _AtmoLook;            // x greying of the in-scatter (cloud), y night (1 − SkyDay), z aerial perspective on (0/1), w the haze's share of the day lift (as the sky: SceneLook.SkyHeld)
            float3 _SunDir, _SunColor;   // SkyAndTime
            float4x4 _AtmoInvVP;         // the camera's inverse GPU view-projection (AtmospherePass)
            float3 _AtmoCamera;          // the camera's position

            struct Varyings { float4 positionCS : SV_POSITION; };
            Varyings Vert(uint id : SV_VertexID)
            {
                Varyings o;
                o.positionCS = GetFullScreenTriangleVertexPosition(id);
                return o;
            }

            float CloudNoise(float2 xz, float scale, float2 shift)
            {
                float2 uv = (xz + _CloudShadowParams2.yz) * (_CloudShadowParams.w * scale) + shift;
                return SAMPLE_TEXTURE2D_LOD(_CloudShadowNoise, sampler_CloudShadowNoise, uv, 0).r;
            }

            // 1 in the sun … 1 − strength under a cloud.
            float CloudShadow(float3 p, float3 sun)
            {
                float base = _CloudShadowParams2.x;
                if (p.y >= base || sun.y < 0.03) return 1;
                float3 c = p + sun * ((base - p.y) / sun.y);
                // The equalised noise sets the cover (a threshold of 1 − deck shades the share deck of the ground); a rotated
                // second scale only frays the edges and breaks the repeat.
                float n = CloudNoise(c.xz, 1.0, 0) + 0.12 * (CloudNoise(float2(c.x * 0.8 - c.z * 0.6, c.x * 0.6 + c.z * 0.8), 2.71, float2(0.37, 0.61)) - 0.5);
                float dens = saturate((n - _CloudShadowParams.y) * _CloudShadowParams.z + 0.5);
                return 1 - _CloudShadowParams.x * dens;
            }

            float Erf(float x)   // Winitzki's approximation, |error| < 1e-3
            {
                float x2 = x * x;
                return sign(x) * sqrt(1 - exp(-x2 * (1.2732395 + 0.147 * x2) / (1 + 0.147 * x2)));
            }

            // Optical depth of the mist band from the camera c along dir for dist metres: the Gaussian layer
            // exp(-((y − middle) / half)²) integrated exactly along the ray (erf), its patchiness looked up once where the ray
            // is deepest in the band (no segments, so no steps where a pixel's sample moves across the thin band).
            float MistDepth(float3 c, float3 dir, float dist)
            {
                float h = _MistParams.z, z0 = (c.y - _MistParams.y) / h, dz = dir.y * dist / h;
                float tau;
                if (abs(dz) < 0.05) tau = dist * exp(-min(z0 * z0, 30));
                else tau = dist * 0.8862269 * (Erf(z0 + dz) - Erf(z0)) / dz;   // √π / 2
                float tm = abs(dir.y) > 1e-4 ? clamp((_MistParams.y - c.y) / dir.y, 0, dist) : dist * 0.5;
                float n = CloudNoise((c + dir * tm).xz, 3.3, float2(0.11, 0.77));
                return max(tau, 0) * smoothstep(0.35, 0.65, n) * _MistParams.w * _MistParams.x;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                float2 uv = i.positionCS.xy / _ScaledScreenParams.xy;
                float depth = SampleSceneDepth(uv);
            #if UNITY_REVERSED_Z
                bool sky = depth <= 1e-6;
            #else
                depth = lerp(UNITY_NEAR_CLIP_VALUE, 1, depth);
                bool sky = depth >= 0.999999;
            #endif
                float3 p = ComputeWorldSpacePosition(uv, depth, _AtmoInvVP);
                float3 c = _AtmoCamera;
                float3 ray = p - c;
                float dist = length(ray);
                float3 dir = ray / max(dist, 1e-4);
                float3 sun = SafeNormalize(_SunDir);
                float3 inscatter = 0;
                float keep = 1;
                if (!sky)
                {
                    dist = min(dist, 80000);
                    if (_CloudShadowParams.x > 0.001) keep = CloudShadow(c + dir * dist, sun);
                    if (_AtmoLook.z > 0.5)
                    {
                        float4 ap = AtmoAerial(dir, dist * 0.001);
                        float T = saturate(ap.a);
                        float3 L = max(ap.rgb, 0) * _AtmoParams.z * _AtmoLook.w;
                        L = lerp(L, _AtmoFog.rgb * (1 - T), saturate(max(_AtmoLook.x, _AtmoLook.y)));
                        float fd = _AtmoFog.a * dist;
                        float clearShare = exp2(-fd * fd * 1.442695);   // what the weather's exp² fog leaves in front: e^-(ρd)², as URP
                        inscatter = L * clearShare;
                        keep *= 1 - (1 - T) * clearShare;
                    }
                }
                float mistA = 0;
                float3 mistCol = 0;
                if (_MistParams.x > 0.001)
                {
                    float md = sky ? 8000 : min(dist, 15000);
                    mistA = min(1 - exp(-min(MistDepth(c, dir, md), 20)), 0.75);
                    float fwd = pow(saturate(dot(dir, sun)), 6);
                    mistCol = _AtmoFog.rgb * 1.15 + min(_SunColor, 3) * (0.1 * fwd);
                }
                float3 rgb = inscatter * (1 - mistA) + mistCol * mistA;
                float a = keep * (1 - mistA);
                return half4(clamp(rgb, 0, 16), saturate(a));
            }
            ENDHLSL
        }
    }
}
