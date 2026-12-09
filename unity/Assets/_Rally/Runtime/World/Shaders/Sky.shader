// Procedural sky for URP (skybox material): single-scattering atmosphere (Rayleigh + Mie, the
// analytic-optical-depth approximation popularised by Nishita/O'Neil, 8 view samples × 4 light samples)
// with a sun disc, the moon with its real phase, a faint Milky Way (the stars themselves are Rally/Stars, drawn over this), horizon
// haze, and two wind-scrolled 2-D FBM
// cloud layers on the dome from the weather: a lower deck (cumulus heaps when broken, a flat grey stratus sheet when
// closed) and high cirrus wisps with a milky veil. _SunDir/_SunColor/_SkyDay/_Clouds/_Clouds2 are globals written by
// Rally.Presentation.SkyAndTime from SceneLook (the real sun of the chosen time and the weather's CloudLook; _SunColor
// keeps lighting the atmosphere and the clouds through civil twilight, so they glow at dusk and go dark at night). _StarRotation
// (J2000 → world: the sidereal time at the place), _Moon (direction, angular radius) and _MoonLight (its light by phase and
// height, 0..1) come from SkyAndTime too. The moon is a sphere lit by _SunDir, so the phase and the side of the bright limb follow
// from the real sun (Lommel–Seeliger: the full moon is a flat disc), with a few soft maria in selenographic coordinates turned
// to the celestial north, earthshine on the dark part, reddening and dimming in the air mass and a glow through thin cloud.
// The cloud cover functions are in SkyClouds.hlsl (shared with Rally/Stars, whose stars they hide).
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
        _MilkyWay ("Milky Way", Range(0, 1)) = 0.5
        _MoonBright ("Moon brightness", Float) = 1.6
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
            float4x4 _StarRotation; // J2000 equatorial → world (SkyAndTime); zero before the first frame
            float4 _Moon;         // xyz direction to the moon (world), w angular radius (radians)
            float _MoonLight;     // the moon's light by phase and height before cloud, 0..1
            #include "SkyClouds.hlsl"
            CBUFFER_START(UnityPerMaterial)
            float _SunSize, _Rayleigh, _Mie, _MieG, _Exposure, _Haze, _MilkyWay, _MoonBright, _CloudScale;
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

            // --- moon and Milky Way ------------------------------------------------------------------------
            // The maria (selenographic latitude, longitude east positive, radius; degrees): Imbrium, Serenitatis, Tranquillitatis,
            // Crisium, Fecunditatis, Nectaris, Nubium, Procellarum, Humorum, Frigoris, Vaporum.
            static const float4 MARIA[11] = {
                float4(33, -16, 17, 1), float4(28, 17, 10, 1), float4(8.5, 31, 12, 1), float4(17, 59, 7, 1), float4(-8, 51, 10, 0.9),
                float4(-15, 35, 5, 0.8), float4(-21, -17, 9, 0.8), float4(18, -57, 22, 0.8), float4(-24, -39, 5, 0.9), float4(56, 1, 6, 0.6),
                float4(13, 4, 4, 0.8) };

            // The moon's disc in a direction: rgb radiance (before the night/day scaling) and its coverage 0..1 in a.
            float4 MoonDisc(float3 dir, float3 sun, float day)
            {
                float3 md = SafeNormalize(_Moon.xyz);
                float mr = clamp(_Moon.w, 1e-4, 0.05);
                float cd = dot(dir, md);
                // Basis on the sky at the moon: up towards the celestial north pole (the third column of _StarRotation), right =
                // sky west (to the right when facing the moon with north up), so selenographic east is on the right.
                float3 pole = float3(_StarRotation._m02, _StarRotation._m12, _StarRotation._m22);
                float3 up = pole - md * dot(pole, md);
                up = dot(up, up) > 1e-8 ? normalize(up) : (abs(md.y) < 0.99 ? normalize(float3(0, 1, 0) - md * md.y) : float3(1, 0, 0));
                float3 right = cross(up, md);
                float3 t = dir - md * cd;
                float2 p = float2(dot(t, right), dot(t, up)) / sin(mr);
                float rho = length(p);
                float aa = clamp(fwidth(rho), 1e-3, 0.5);   // derivatives before any branch
                if (cd < cos(mr * 1.6)) return 0;
                float cover = 1 - smoothstep(1 - aa, 1 + aa, rho);
                float2 pc = p / max(rho, 1) * min(rho, 0.999);
                float3 nl = float3(pc, sqrt(saturate(1 - dot(pc, pc))));   // x west, y north, z towards the earth
                float3 nW = right * nl.x + up * nl.y - md * nl.z;
                // Lommel–Seeliger with a soft terminator; the maria darken the albedo.
                float mu0 = dot(nW, sun), mu = nl.z;
                float lit = sqrt(saturate(mu0) / max(saturate(mu0) + mu, 1e-3) * 2) * smoothstep(-0.03, 0.05, mu0);   // sqrt: the dim side of a quarter moon still reads at 7 px
                float lat = asin(clamp(nl.y, -1, 1)), lon = atan2(nl.x, nl.z);
                float3 sp = float3(cos(lat) * sin(lon), sin(lat), cos(lat) * cos(lon));
                float mare = 0;
                [unroll] for (int q = 0; q < 11; q++)
                {
                    float4 m = MARIA[q];
                    float la = radians(m.x), lo = radians(m.y);
                    float3 c = float3(cos(la) * sin(lo), sin(la), cos(la) * cos(lo));
                    mare = max(mare, m.w * smoothstep(cos(radians(m.z + 4)), cos(radians(max(m.z - 4, 1))), dot(sp, c)));
                }
                mare = saturate(mare * (0.8 + 0.4 * Noise(nl.xy * 9 + 3)));
                float albedo = 1 - 0.42 * mare;
                // Earthshine: the dark part of a thin crescent glows faintly (the earth seen from the moon is nearly full then).
                float k = 0.5 * (1 - dot(md, sun));                  // illuminated fraction (phase angle ~ 180° − elongation)
                float earth = 0.025 * (1 - k) * (1 - k) * (1 - day);
                // Air mass: dimmer and redder near the horizon.
                float alt = max(md.y, 0) + 0.02;
                float3 ext = exp(-float3(0.09, 0.16, 0.32) * (1 / alt - 1) * 0.35);
                float3 rgb = float3(1.0, 0.97, 0.9) * (lit + earth) * albedo * ext;
                return float4(rgb, cover * saturate(md.y * 40 + 1));
            }

            // A faint Milky Way: a band along the galactic equator, brighter and wider towards the centre (Sagittarius), mottled.
            float MilkyWay(float3 dir)
            {
                float3 eq = mul(dir, (float3x3)_StarRotation);   // world → J2000 (the rotation's transpose)
                const float3 NGP = float3(-0.86766, -0.19808, 0.45599);   // north galactic pole, J2000
                const float3 GC = float3(-0.05487, -0.87344, -0.48387);   // galactic centre
                float sb = dot(eq, NGP);
                float u = dot(eq, GC);
                float centre = 0.5 + 0.5 * u;                     // 1 at the centre, 0 at the anticentre
                float width = lerp(0.10, 0.22, centre * centre);
                float band = exp(-sb * sb / (width * width));
                if (band < 0.01) return 0;
                // Mottling: noise on the three coordinate planes of the J2000 direction, blended by the normal (no seam, no streaks).
                float3 w = eq * eq;
                float n = (Fbm3(eq.yz * 9 + 3.1) * w.x + Fbm3(eq.zx * 9 + 7.7) * w.y + Fbm3(eq.xy * 9 + 1.3) * w.z) / max(w.x + w.y + w.z, 1e-4);
                float rs = (sb - 0.02) / 0.025;
                float rift = 1 - 0.6 * centre * exp(-rs * rs) * step(0, u + 0.3);   // the Great Rift towards Cygnus–Sagittarius
                return band * (0.35 + 0.65 * centre) * (0.45 + 0.9 * n) * rift;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                float3 dir = SafeNormalize(i.dir);
                float3 sun = SafeNormalize(_SunDir);
                float overcast = saturate(_Clouds.z), grey = saturate(_Clouds2.x), veil = saturate(_Clouds2.y);
                float3 col = Atmosphere(dir, sun) * _SunColor * _Exposure;
                // Sun disc, dimmed by the atmosphere along the view.
                float sunDot = dot(dir, sun);
                col += _SunColor * smoothstep(1 - _SunSize * 2, 1 - _SunSize * 0.5, sunDot) * 8 * saturate(sun.y * 4 + 0.2) * (1 - 0.6 * veil);
                // Night: the atmosphere goes dark to the night colour (bluer and brighter under a bright moon) with the Milky Way.
                float day = _SkyDay;
                float moonSky = saturate(_MoonLight);
                float3 night = _NightColor.rgb * (1 + 2.5 * moonSky);
                if (day < 0.995 && dir.y > -0.05)
                    night += float3(0.75, 0.8, 1.0) * 0.022 * _MilkyWay * MilkyWay(dir) * saturate(dir.y * 8 + 0.4) * (1 - moonSky) * (1 - moonSky) * (1 - day);
                col = lerp(night, col, day);
                // The moon: bright at night (blooms), pale against the day sky.
                float4 moon = MoonDisc(dir, sun, day);
                col = lerp(col, col + moon.rgb * _MoonBright * lerp(1.0, 0.6, day), moon.a);
                float mdot = dot(dir, SafeNormalize(_Moon.xyz));
                float aureole = exp(min(mdot - 1, 0) * 2500) * moonSky * (1 - day);
                col += float3(0.6, 0.66, 0.75) * 0.05 * aureole;
                // Horizon haze, greyer under a closed deck.
                float horizon = pow(1 - saturate(abs(dir.y)), 6);
                float3 haze = lerp(_HazeColor.rgb, dot(_HazeColor.rgb, 0.333) * 0.8, overcast * 0.8);
                col = lerp(col, haze * (0.2 + 0.8 * day), horizon * _Haze);
                // How the clouds are lit: the sun's colour (SkyLight), weaker as the sun sinks, gone at night; high cloud keeps the
                // light a little longer after sunset. A faint floor of the night sky keeps an overcast night from going pure black;
                // the moon lights the clouds a little at night.
                float sunUp = smoothstep(-0.12, 0.06, sun.y);
                float lit = saturate(sun.y * 0.6 + 0.4) * day * (0.15 + 0.85 * sunUp) + 0.05;
                float litHigh = saturate(sun.y * 0.6 + 0.5) * day * (0.25 + 0.75 * smoothstep(-0.2, 0.03, sun.y)) + 0.05;
                float3 nightFloor = _NightColor.rgb * 0.7 * (1 - day) * (1 + 2 * moonSky);
                float ci = CirrusCover(dir, _CloudScale);
                if (ci > 0)
                {
                    float3 ciCol = _CloudColor.rgb * litHigh * _SunColor + nightFloor;
                    col = lerp(col, ciCol, ci);
                }
                float dens, core;
                float dc = DeckCover(dir, _CloudScale, dens, core);
                if (dc > 0)
                {
                    float side = lerp(saturate(0.5 + 0.5 * sunDot), 0.6, overcast);
                    float shade = 1 - grey * lerp(core, 0.75, overcast);
                    float3 cloudCol = lerp(_CloudShadow.rgb, _CloudColor.rgb, side) * lit * _SunColor * shade;
                    cloudCol += (1 - dens) * pow(saturate(sunDot), 8) * 0.6 * lit * _SunColor;   // silver lining of thin edges near the sun
                    // Light through cloud is near neutral: the thicker the deck, the less of the low sun's colour it keeps.
                    cloudCol = lerp(cloudCol, dot(cloudCol, float3(0.2126, 0.7152, 0.0722)) * float3(0.95, 0.98, 1.03), lerp(0.25, 0.85, overcast));
                    col = lerp(col, cloudCol + nightFloor, dc);
                }
                // The moon glows through thin cloud: a corona where cloud covers it, gone under a thick closed deck.
                float cover = 1 - (1 - ci) * (1 - dc);
                col += float3(0.75, 0.8, 0.9) * moonSky * (1 - day * 0.8) * cover * (1 - 0.9 * overcast)
                       * (0.25 * exp(min(mdot - 1, 0) * 800) + 0.6 * (1 - overcast) * exp(min(mdot - 1, 0) * 12000));
                col = clamp(col, 0, 64);   // finite and non-negative, whatever the inputs (NaN → 0 on max)
                return half4(col * exp2(-_SkyDim), 1);
            }
            ENDHLSL
        }
    }
}
