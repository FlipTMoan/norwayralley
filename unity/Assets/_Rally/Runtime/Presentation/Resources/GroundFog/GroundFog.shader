// Ground fog (tasks/ground_fog_20261211.md): thin radiation / steam fog lying over lakes, bogs, fields and valley floors.
// One full-screen triangle blended over the frame before post-processing (Presentation/GroundFogPass.cs). Per pixel: the
// visible surface from the depth texture (sky: 3 km out), then the view ray's optical depth through an exponential layer,
// density(y) = d0 × source × patch × e^-(y − base)/H, integrated analytically over 4 segments, each with its own sample
// of the fog field (World/GroundFogField: R land source, G water source, B pool base − origin height, A thickness H).
// Water is transparent and writes no depth: a ray that ends under the pool base (a lake bed) stops at the base (the
// surface). Patches are value noise fixed in UTM, drifting with the wind (_GroundFogNoise). Capped (_GroundFogAmount.w)
// so the road stays readable, and drawn only within a reach of the camera (_GroundFogReach: ~1.5 km in the sun, so the far
// shore stays clear by day). All maths bounded: a NaN here would bloom over the screen. WebGL 2 / WebGPU, target 3.5.
Shader "Hidden/Rally/GroundFog"
{
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Transparent" }
        Pass
        {
            Name "GroundFog"
            ZTest Always
            ZWrite Off
            Cull Off
            Blend SrcAlpha OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"

            TEXTURE2D(_GroundFogField); SAMPLER(sampler_GroundFogField);
            float4 _GroundFogRect;     // world x, z of the field's south-west corner, 1 / size (m), origin height (m)
            float4 _GroundFogAmount;   // land amount, water amount, density at the base per metre at full fog, alpha cap
            float4 _GroundFogReach;    // x how far from the camera the fog is drawn (m; Core/GroundFog.ReachM: short by day), 0 = 6 km
            float4 _GroundFogNoise;    // noise domain offset x, z (UTM of the world origin mod 8192, minus the wind's drift)
            float3 _SunDir, _SunColor; // SkyAndTime
            float4 _GroundFogColor;    // the scene's fog colour, linear (GameController: RenderSettings.fogColor)
            float4x4 _GroundFogInvVP;  // the camera's inverse GPU view-projection (GroundFogPass)
            float3 _GroundFogCamera;   // the camera's position

            static const float Ts[5] = { 0.0, 0.06, 0.2, 0.5, 1.0 };

            struct Varyings { float4 positionCS : SV_POSITION; };

            Varyings Vert(uint id : SV_VertexID)
            {
                Varyings o;
                o.positionCS = GetFullScreenTriangleVertexPosition(id);
                return o;
            }

            float Hash12(float2 p) { float3 p3 = frac(p.xyx * 0.1031); p3 += dot(p3, p3.yzx + 33.33); return frac((p3.x + p3.y) * p3.z); }
            // Value noise periodic over 8192 m (cell divides 8192), like Foliage.hlsl RallyPeriodicNoise.
            float Noise(float2 q, float cell)
            {
                float period = 8192 / cell;
                float2 x = q / cell, c = floor(x), f = x - c, u = f * f * (3 - 2 * f);
                float2 c1 = c + 1; c1 -= floor(c1 / period) * period;
                return lerp(lerp(Hash12(c), Hash12(float2(c1.x, c.y)), u.x), lerp(Hash12(float2(c.x, c1.y)), Hash12(c1), u.x), u.y);
            }

            // The field at a world point: (land, water) faded out at the field's edge, base height (m), thickness (m).
            float4 Field(float2 xz)
            {
                float2 uv = (xz - _GroundFogRect.xy) * _GroundFogRect.z;
                float4 f = SAMPLE_TEXTURE2D_LOD(_GroundFogField, sampler_GroundFogField, saturate(uv), 0);
                float2 e = saturate(min(uv, 1 - uv) * 10);
                return float4(saturate(f.xy) * (e.x * e.y), f.z + _GroundFogRect.w, clamp(f.w, 1, 60));
            }

            // Density at the pool's base (per metre) and the thickness scale at a point.
            float2 Density(float4 f, float2 xz)
            {
                float s = saturate(f.x * _GroundFogAmount.x + f.y * _GroundFogAmount.y);
                float2 q = xz + _GroundFogNoise.xy;
                q -= floor(q / 8192) * 8192;
                float n = 0.65 * Noise(q, 256) + 0.35 * Noise(q + 517, 64);
                float t = lerp(0.82, 0.45, s);                     // more of the ground covered as the fog thickens, never all of it
                float patch = smoothstep(t - 0.12, t + 0.12, n);
                return float2(_GroundFogAmount.z * sqrt(s) * patch, min(f.w * (0.6 + 0.8 * n), 30));   // a low layer: at most ~30 m thick
            }

            // ∫ e^-(y − base)/H along a → b (y under the base counts as the base).
            float Segment(float3 a, float3 b, float base, float h)
            {
                float len = distance(a, b);
                float ka = min(max(a.y - base, 0) / h, 30), kb = min(max(b.y - base, 0) / h, 30);
                float ea = exp(-ka), eb = exp(-kb), dk = kb - ka;
                return len * (abs(dk) > 1e-3 ? (ea - eb) / dk : ea);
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
                float3 p = ComputeWorldSpacePosition(uv, depth, _GroundFogInvVP);
                float3 c = _GroundFogCamera;
                float3 ray = p - c;
                float dist = length(ray);
                float3 dir = ray / max(dist, 1e-4);
                float reach = _GroundFogReach.x > 1 ? min(_GroundFogReach.x, 6000) : 6000;
                dist = min(sky ? 3000 : dist, reach);
                p = c + dir * dist;
                float4 fp = Field(p.xz);
                if (p.y < fp.z && c.y > fp.z) dist *= saturate((c.y - fp.z) / max(c.y - p.y, 1e-3));   // a lake bed under the water: stop at the surface
                float tau = 0;
                [unroll] for (int k = 0; k < 4; k++)
                {
                    float3 a = c + dir * (dist * Ts[k]), b = c + dir * (dist * Ts[k + 1]);
                    float2 m = (a.xz + b.xz) * 0.5;
                    float4 f = Field(m);
                    float2 d = Density(f, m);
                    tau += d.x * Segment(a, b, f.z, max(d.y, 1));
                }
                float alpha = min(1 - exp(-min(tau, 20)), _GroundFogAmount.w);
                // The scene's fog colour (night-dark at night, warm at dawn), a little lifted, and the sun's light scattered forward.
                float fwd = pow(saturate(dot(dir, _SunDir)), 6);
                float3 col = _GroundFogColor.rgb * 1.1 + min(_SunColor, 3) * (0.12 * fwd);
                return half4(clamp(col, 0, 4), alpha);
            }
            ENDHLSL
        }
    }
}
