// Procedural sky for URP (skybox material): single-scattering atmosphere (Rayleigh + Mie, the
// analytic-optical-depth approximation popularised by Nishita/O'Neil, 8 view samples × 4 light samples)
// with a sun disc, horizon haze, a star field that fades in as the sun sets, and two wind-scrolled 2-D FBM
// cloud layers on the dome from the weather: a lower deck (cumulus heaps when broken, a flat grey stratus sheet when
// closed) and high cirrus wisps with a milky veil. _SunDir/_SunColor/_SkyDay/_Clouds/_Clouds2 are globals written by
// Rally.Presentation.SkyAndTime from SceneLook (the real sun of the chosen time and the weather's CloudLook; _SunColor
// keeps lighting the atmosphere and the clouds through civil twilight, so they glow at dusk and go dark at night).
// NaN guard: the bloom spreads a single NaN pixel into a white blob (2026-12-09), so directions are SafeNormalize'd
// (a zero _SunDir before the first frame gives 0, not NaN) and the result is clamped to a finite range.
Shader "Rally/Sky"
{
    Properties
    {
        _SunSize ("Sun disc size", Range(0.0005, 0.05)) = 0.004
        _Rayleigh ("Rayleigh scale", Float) = 1.0
        _Mie ("Mie scale", Float) = 1.0
        _MieG ("Mie anisotropy", Range(0.5, 0.99)) = 0.76
        _Exposure ("Exposure", Float) = 1.0
        _HazeColor ("Horizon haze", Color) = (0.75, 0.8, 0.88, 1)
        _Haze ("Haze amount", Range(0, 1)) = 0.35
        _NightColor ("Night sky", Color) = (0.02, 0.03, 0.06, 1)
        _Stars ("Star density", Range(0, 1)) = 0.5
        _CloudScale ("Cloud scale", Float) = 1.6
        _CloudColor ("Cloud lit", Color) = (1, 1, 1, 1)
        _CloudShadow ("Cloud shadow", Color) = (0.55, 0.58, 0.65, 1)
        _WindSpeed ("Cloud wind", Vector) = (0.004, 0.0015, 0, 0)
    }
    SubShader
    {
        Tags { "Queue" = "Background" "RenderType" = "Background" "PreviewType" = "Skybox" "RenderPipeline" = "UniversalPipeline" }
        Cull Off ZWrite Off
        Pass
        {
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            float3 _SunDir;       // direction TO the sun (world), SkyAndTime
            float3 _SunColor;     // the light the atmosphere scatters (colour × intensity)
            float _SkyDay;        // 0 night (stars) … 1 day, from the sun's elevation (SceneLook)
            float _SkyDim;        // stops taken off the sky against the post exposure at night (0 when unset)
            float4 _WindOffset;   // accumulated cloud scroll (xy)
            float4 _Clouds;       // x lower deck cover, y cirrus cover, z overcast (closed flat sheet), w stratus (flat, soft) vs cumulus
            float4 _Clouds2;      // x grey (dark bases), y veil (milky high sheet)
            CBUFFER_START(UnityPerMaterial)
            float _SunSize, _Rayleigh, _Mie, _MieG, _Exposure, _Haze, _Stars, _CloudScale;
            float4 _HazeColor, _NightColor, _CloudColor, _CloudShadow, _WindSpeed;
            CBUFFER_END

            struct Attributes { float3 positionOS : POSITION; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 dir : TEXCOORD0; };

            Varyings Vert(Attributes v)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(v.positionOS);
                o.dir = v.positionOS;    // the skybox cube: object position is the view direction
                return o;
            }

            // --- atmosphere ------------------------------------------------------------------------
            #define PLANET_R 6371e3
            #define ATMO_R   6471e3
            static const float3 BETA_R = float3(5.5e-6, 13.0e-6, 22.4e-6);
            static const float  BETA_M = 21e-6;
            static const float  H_R = 8000, H_M = 1200;

            float2 RaySphere(float3 o, float3 d, float r)
            {
                float b = dot(o, d), c = dot(o, o) - r * r, h = b * b - c;
                if (h < 0) return float2(1e9, -1e9);
                h = sqrt(h);
                return float2(-b - h, -b + h);
            }

            float3 Atmosphere(float3 dir, float3 sun)
            {
                float3 o = float3(0, PLANET_R + 200, 0);
                float2 t = RaySphere(o, dir, ATMO_R);
                float2 g = RaySphere(o, dir, PLANET_R);
                float tmax = g.x > 0 ? min(t.y, g.x) : t.y;
                const int N = 8, M = 4;
                float ds = tmax / N;
                float3 sumR = 0, sumM = 0;
                float odR = 0, odM = 0;
                float mu = dot(dir, sun);
                float phR = 3.0 / (16.0 * PI) * (1 + mu * mu);
                float gg = _MieG * _MieG;
                float phM = 3.0 / (8.0 * PI) * ((1 - gg) * (1 + mu * mu)) / ((2 + gg) * pow(1 + gg - 2 * _MieG * mu, 1.5));
                for (int i = 0; i < N; i++)
                {
                    float3 p = o + dir * (i + 0.5) * ds;
                    float h = length(p) - PLANET_R;
                    float hr = exp(-h / H_R) * ds, hm = exp(-h / H_M) * ds;
                    odR += hr; odM += hm;
                    float2 tl = RaySphere(p, sun, ATMO_R);
                    float dl = tl.y / M;
                    float odlR = 0, odlM = 0;
                    for (int j = 0; j < M; j++)
                    {
                        float3 q = p + sun * (j + 0.5) * dl;
                        float hq = length(q) - PLANET_R;
                        odlR += exp(-hq / H_R) * dl; odlM += exp(-hq / H_M) * dl;
                    }
                    float3 tau = BETA_R * _Rayleigh * (odR + odlR) + BETA_M * _Mie * 1.1 * (odM + odlM);
                    float3 att = exp(-tau);
                    sumR += att * hr; sumM += att * hm;
                }
                return 20.0 * (sumR * BETA_R * _Rayleigh * phR + sumM * BETA_M * _Mie * phM);
            }

            // --- clouds and stars ---------------------------------------------------------------------
            float Hash(float2 p) { return frac(sin(dot(p, float2(127.1, 311.7))) * 43758.5453); }
            float Noise(float2 p)
            {
                float2 i = floor(p), f = frac(p); f = f * f * (3 - 2 * f);
                return lerp(lerp(Hash(i), Hash(i + float2(1, 0)), f.x), lerp(Hash(i + float2(0, 1)), Hash(i + 1), f.x), f.y);
            }
            float Fbm(float2 p)
            {
                float v = 0, a = 0.5;
                for (int i = 0; i < 5; i++) { v += a * Noise(p); p = p * 2.03 + 17.1; a *= 0.5; }
                return v;
            }
            float Fbm3(float2 p)
            {
                float v = 0, a = 0.5;
                for (int i = 0; i < 3; i++) { v += a * Noise(p); p = p * 2.11 + 5.3; a *= 0.5; }
                return v / 0.875;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                float3 dir = SafeNormalize(i.dir);
                float3 sun = SafeNormalize(_SunDir);
                float deck = saturate(_Clouds.x), high = saturate(_Clouds.y), overcast = saturate(_Clouds.z), stratus = saturate(_Clouds.w);
                float grey = saturate(_Clouds2.x), veil = saturate(_Clouds2.y);
                float3 col = Atmosphere(dir, sun) * _SunColor * _Exposure;
                // Sun disc, dimmed by the atmosphere along the view.
                float sunDot = dot(dir, sun);
                col += _SunColor * smoothstep(1 - _SunSize * 2, 1 - _SunSize * 0.5, sunDot) * 8 * saturate(sun.y * 4 + 0.2) * (1 - 0.6 * veil);
                // Night: the atmosphere goes dark; stars fade in below the horizon, twinkling slightly.
                float day = _SkyDay;
                float3 stars = 0;
                if (dir.y > 0)
                {
                    float2 sp = dir.xz / (dir.y + 0.35) * 220;
                    float h = Hash(floor(sp));
                    float star = step(1 - _Stars * 0.02, h) * (0.6 + 0.4 * sin(_Time.y * 2 + h * 60));
                    stars = star * (1 - day);
                }
                col = lerp(_NightColor.rgb + stars, col, day);
                // Horizon haze, greyer under a closed deck.
                float horizon = pow(1 - saturate(abs(dir.y)), 6);
                float3 haze = lerp(_HazeColor.rgb, dot(_HazeColor.rgb, 0.333) * 0.8, overcast * 0.8);
                col = lerp(col, haze * (0.2 + 0.8 * day), horizon * _Haze);
                // How the clouds are lit: the sun's colour (SkyLight), weaker as the sun sinks, gone at night; high cloud keeps the
                // light a little longer after sunset. A faint floor of the night sky keeps an overcast night from going pure black.
                float sunUp = smoothstep(-0.12, 0.06, sun.y);
                float lit = saturate(sun.y * 0.6 + 0.4) * day * (0.15 + 0.85 * sunUp) + 0.05;
                float litHigh = saturate(sun.y * 0.6 + 0.5) * day * (0.25 + 0.75 * smoothstep(-0.2, 0.03, sun.y)) + 0.05;
                float3 nightFloor = _NightColor.rgb * 0.7 * (1 - day);
                // Cirrus: streaky high wisps, stretched across the wind, far above the deck (so they move slower).
                if (dir.y > 0.0 && high > 0.005)
                {
                    float2 cq = dir.xz / (dir.y + 0.06) * _CloudScale * 0.5;
                    cq = float2(cq.x * 0.35 + cq.y * 0.2, cq.y * 1.6 - cq.x * 0.3) + _WindOffset.xy * 0.6;
                    float ci = Fbm3(cq);
                    float wisps = saturate((ci - lerp(0.78, 0.25, high)) * 3) * 0.6;
                    float fade = saturate(dir.y * 5);
                    float3 ciCol = _CloudColor.rgb * litHigh * _SunColor + nightFloor;
                    col = lerp(col, ciCol, saturate(wisps + veil * 0.35) * fade);
                }
                // The lower deck on a dome: the direction projected onto a plane above the viewer, scrolled by the wind. Broken
                // cover is heaps with sharp edges and darker cores; a closed deck is a flat soft sheet that reaches the horizon.
                if (dir.y > -0.1 && deck > 0.005)
                {
                    float2 cp = dir.xz / (dir.y + 0.15) * _CloudScale * lerp(1.0, 0.6, stratus) + _WindOffset.xy;
                    float n = Fbm(cp);
                    float thr = lerp(0.80, 0.22, deck);
                    float dens = saturate((n - thr) * lerp(5.0, 2.0, stratus));
                    dens = max(dens, overcast);
                    float core = saturate((n - thr) * 1.5);
                    float fade = lerp(saturate(dir.y * 6), 1, overcast);   // a closed deck hides the sky down to (and behind) the horizon
                    float side = lerp(saturate(0.5 + 0.5 * sunDot), 0.6, overcast);
                    float shade = 1 - grey * lerp(core, 0.75, overcast);
                    float3 cloudCol = lerp(_CloudShadow.rgb, _CloudColor.rgb, side) * lit * _SunColor * shade;
                    cloudCol += (1 - dens) * pow(saturate(sunDot), 8) * 0.6 * lit * _SunColor;   // silver lining of thin edges near the sun
                    // Light through cloud is near neutral: the thicker the deck, the less of the low sun's colour it keeps.
                    cloudCol = lerp(cloudCol, dot(cloudCol, float3(0.2126, 0.7152, 0.0722)) * float3(0.95, 0.98, 1.03), lerp(0.25, 0.85, overcast));
                    col = lerp(col, cloudCol + nightFloor, dens * fade);
                }
                col = clamp(col, 0, 64);   // finite and non-negative, whatever the inputs (NaN → 0 on max)
                return half4(col * exp2(-_SkyDim), 1);
            }
            ENDHLSL
        }
    }
}
