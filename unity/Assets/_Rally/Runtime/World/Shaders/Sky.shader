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
// Northern lights (_Aurora from SkyAndTime / Rally.Core.Aurora: strength, the curtain's distance towards magnetic north, its
// azimuth, the night's phase): curtains as vertical sheets 95–300 km up along the magnetic latitude circle, found by one analytic
// crossing of the view ray per curtain (no ray march). Held to aurora photography: oxygen green 557.7 nm (sRGB ~#5cff8a, not
// teal), a thin magenta N2 fringe on the lower edge of strong curtains (~100 km), weak 630 nm red only high up, blue-violet only
// on tops still in sunlight in twilight (above the earth's shadow height); a sharp lower edge and a fading top; rays along the
// field (inclined ~12° from the vertical, so they converge on the magnetic zenith, south of the zenith); folds that drift over
// minutes at quiet times and faster in bursts (_Aurora2.x: a clock SkyAndTime runs faster the stronger it is). Faint at normal
// activity (about the Milky Way, brightness ∝ strength^1.5), capped below the bloom threshold, dithered against banding. Drawn
// before the haze and the clouds (which hide it); the stars (Rally/Stars, additive) shine through it. Six value-noise lookups,
// only while _Aurora.x > 0.
// Since 2026-12-12 the atmosphere comes from the Hillaire sky-view LUT (AtmosphereCommon.hlsl, Presentation/AtmosphereLuts,
// tasks/plan_20261212_sky.md) once SkyAndTime has written it; the per-pixel march below is the fallback.
// NaN guard: the bloom spreads a single NaN pixel into a white blob (2026-12-09), so directions are SafeNormalize'd
// (a zero _SunDir before the first frame gives 0, not NaN) and the result is clamped to a finite range.
Shader "Rally/Sky"
{
    Properties
    {
        _SunRadius ("Sun disc radius, degrees (the real one: 0.27)", Range(0.2, 3)) = 0.5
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
            float4 _Aurora;       // x northern lights 0..1, y curtain distance towards magnetic north (km), z magnetic north azimuth (rad), w night phase
            float4 _Aurora2;      // x the aurora's clock (s, faster in bursts)
            #include "SkyClouds.hlsl"
            #include "AtmosphereCommon.hlsl"   // the Hillaire sky-view LUT (SkyAndTime / AtmosphereLuts), when _AtmoParams.w is 1
            CBUFFER_START(UnityPerMaterial)
            float _SunRadius, _Rayleigh, _Mie, _MieG, _Exposure, _Haze, _MilkyWay, _MoonBright, _CloudScale;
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

            // --- northern lights ------------------------------------------------------------------------
            #define AURORA_GAIN 0.12
            // The fold of a curtain (km towards magnetic north) at a distance e (km) along it: two drifting waves and a noise.
            float AuroraFold(float e, float t, float ph)
            {
                return 45 * sin(e * 0.0055 + t * 0.021 + ph * 6.283) + 16 * sin(e * 0.019 - t * 0.067 + ph * 17.0)
                     + 60 * (Noise(float2(e * 0.012 + t * 0.006, ph * 31.0)) - 0.5);
            }

            // The light of the aurora in a direction (before the strength). Each curtain is a vertical sheet at a distance N towards
            // magnetic north (m, horizontal; u east of it): the view ray reaches it at the horizontal distance rH = N·cosE/hn, at the
            // height h = N·tanE·cosE/hn + rH²/2R (the earth curving away), at e = N·he/hn along it. The fold is looked up once at the
            // unfolded crossing; the path through the sheet (1/|hn|, an edge-on curtain is brighter) is capped. px: the pixel's angle
            // (radians, taken outside the branch), for the size of e on screen without derivatives in flow control.
            float3 AuroraLight(float3 dir, float t, float px)
            {
                // Linear colours: oxygen green 557.7 nm (sRGB ~#5cff8a), oxygen red 630 nm, the N2 magenta fringe, N2+ blue-violet 427.8 nm.
                const float3 GREEN = float3(0.10, 1.0, 0.25), RED = float3(0.9, 0.06, 0.08), MAGENTA = float3(0.9, 0.12, 0.45), VIOLET = float3(0.35, 0.25, 1.0);
                float a = saturate(_Aurora.x), N0 = clamp(_Aurora.y, -1500, 1500), az = _Aurora.z, ph = _Aurora.w;
                float3 m = float3(sin(az), 0, cos(az)), u = float3(cos(az), 0, -sin(az));
                float hn0 = dot(dir, m), he = dot(dir, u);
                float sE = dir.y, ce = sqrt(max(1 - sE * sE, 1e-6));
                // The sheet leans with the field (inclination ~78°: 0.21 km south per km up, from 110 km): N(h) = N − 0.21 (h − 110),
                // which is the vertical sheet's crossing with hn + 0.21 sinE in place of hn and N + 23 km.
                float hn = hn0 + 0.21 * sE;
                float hs = hn >= 0 ? max(hn, 1e-3) : min(hn, -1e-3);
                // Height of the earth's shadow above the viewer (the sun's depression d: R (1/cos d − 1)): tops above it are sunlit.
                float dep = max(-SafeNormalize(_SunDir).y, 0);
                float shadowH = 6371 * (1 / max(sqrt(1 - dep * dep), 0.5) - 1);
                float twilight = 1 - smoothstep(0.26, 0.33, dep);   // sun deeper than ~17°: no sunlit tops
                float3 col = 0;
                [unroll] for (int k = 0; k < 2; k++)
                {
                    float Nk = N0 + 23 + k * (70 + 30 * sin(ph * 9.0));           // a second, fainter curtain further north
                    float Nf = Nk + AuroraFold(clamp(Nk * he / hs, -4000, 4000), t, ph + k * 0.37) * (1 - 0.3 * k);
                    float valid = step(0, Nf * hs);                               // in front of the viewer, not behind
                    float e1 = clamp(Nf * he / hs, -4000, 4000);
                    float rH = min(Nf * ce / hs, 4000);
                    float h = min(Nf * sE / hs, 4000) + rH * rH / (2 * 6371);
                    float green = smoothstep(100, 114, h) * exp(-max(h - 114, 0) / 50);
                    float red = smoothstep(210, 270, h) * exp(-max(h - 280, 0) / 70);
                    float lower = smoothstep(90, 95, h) * (1 - smoothstep(98, 105, h));   // under the green, so it reads pink, not tan
                    float sunlit = smoothstep(shadowH, shadowH + 30, h) * smoothstep(130, 180, h) * twilight;
                    float path = rsqrt(hs * hs + 0.06);                           // ≤ ~4: an edge-on curtain is brighter, softly capped
                    float r = Noise(float2(e1 * 0.45 + t * 0.35 + k * 13, t * 0.12 + ph * 50));
                    float de = min((abs(Nf) + 30) * px * (1 + abs(he) / abs(hs)) / abs(hs), 100);   // km of the sheet in one pixel
                    float contrast = saturate(1 - de * 0.4);                      // rays finer than a pixel blend to their mean
                    float rays = lerp(0.6, 0.15 + 1.4 * r * r, contrast);
                    // Each ray ends at its own height (150–280 km), so the tops are ragged, not one line.
                    float top = 150 + 130 * frac(r * 7.31 + k * 0.5);
                    rays *= lerp(1, 1 - smoothstep(top - 40, top + 40, h), contrast * 0.7);
                    float along = 0.35 + 0.65 * Noise(float2(e1 * 0.004 + ph * 7 + k * 3, t * 0.01));
                    col += valid * path * rays * along * (1 - 0.45 * k)
                         * (green * lerp(GREEN, VIOLET, sunlit * 0.8) + (red * (0.04 + 0.08 * a) + sunlit * 0.25) * lerp(RED, VIOLET, sunlit)
                            + lower * MAGENTA * 0.5 * smoothstep(0.6, 1, a));
                }
                // A soft glow where the curtains stand (the diffuse aurora), 115 km up.
                float tE = sE / max(ce, 1e-3);
                float rG = 230 / (tE + sqrt(tE * tE + 230.0 / 6371));
                float nG = rG * hn0 / max(ce, 1e-3);
                float g = (nG - N0) / 200;
                col += GREEN * 0.05 * exp(-g * g);
                return col * saturate(dir.y * 30 + 0.6);
            }

            half4 Frag(Varyings i) : SV_Target
            {
                float3 dir = SafeNormalize(i.dir);
                float3 sun = SafeNormalize(_SunDir);
                float overcast = saturate(_Clouds.z), grey = saturate(_Clouds2.x), veil = saturate(_Clouds2.y);
                // The sky's light: the Hillaire sky-view LUT (Presentation/AtmosphereLuts: multiple scattering, ozone, the earth's
                // shadow in twilight, the haze of the day), or the old per-pixel march before the tables exist (editor, first frame).
                bool lut = _AtmoParams.w > 0.5;
                float3 col;
                [branch] if (lut) col = AtmoSkyView(dir, sun) * _AtmoParams.z * _Exposure;
                else col = Atmosphere(dir, sun) * _SunColor * _Exposure;
                // The clear day sky as photos of Norway show it (tasks/report_20261214_scenic_compare.md item 3): the LUT's sky came out pale
                // cyan after ACES (too bright, so the shoulder washed the blue out). By day under a clear or broken sky: a little darker,
                // more saturated and a touch bluer; dusk, night and the overcast deck keep the LUT's colour.
                {
                    float clearDay = saturate(_SkyDay) * smoothstep(-0.05, 0.25, sun.y) * (1 - overcast) * (1 - 0.8 * saturate(_Clouds.x));   // weaker under broken cloud
                    float3 tuned = col * float3(0.56, 0.60, 0.66);
                    float lq = dot(tuned, float3(0.2126, 0.7152, 0.0722));
                    tuned = max(lq + (tuned - lq) * 1.5, 0);
                    col = lerp(col, tuned, clearDay);
                }
                // Sun disc, dimmed by the atmosphere along the view, and the glare round it. The disc was 14 degrees across, 27 times the real sun, and flat white: a flash whenever it came out behind a house
                // (owner 28 Dec 2026). Now twice the real one, for a small screen, with a glare that is gone within about 6 degrees; the bloom adds its own.
                float sunDot = dot(dir, sun);
                float2 off = float2(length(dir - sun) * 57.2958, _SunRadius);   // degrees
                col += _SunColor * (8 * (1 - smoothstep(off.y * 0.7, off.y * 1.2, off.x)) + 0.8 * exp(-off.x * off.x / 3.0) + 0.12 * exp(-off.x / 2.0)) * saturate(sun.y * 4 + 0.2) * (1 - 0.6 * veil);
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
                // Northern lights (a uniform branch: off for every pixel unless SkyAndTime says so).
                float px = length(fwidth(dir));
                if (_Aurora.x > 0.001)
                {
                    // Faint at normal activity (∝ strength^1.5: a burst ~5× a quiet arc), capped under the bloom; dithered
                    // (interleaved gradient noise) against banding.
                    float aS = saturate(_Aurora.x);
                    float3 aur = min(AuroraLight(dir, _Aurora2.x, px) * (AURORA_GAIN * aS * sqrt(aS)) * saturate(1 - day * 2), 0.15);
                    float ign = frac(52.9829189 * frac(dot(i.positionCS.xy, float2(0.06711056, 0.00583715))));
                    col += aur * (1 + (ign - 0.5) * 0.08);
                }
                // Horizon haze, greyer under a closed deck.
                float horizon = pow(1 - saturate(abs(dir.y)), 6);
                float3 haze = lerp(_HazeColor.rgb, dot(_HazeColor.rgb, 0.333) * 0.8, overcast * 0.8);
                // The LUT's horizon is hazy already (and the aerial perspective fades far land into it): its own haze only under cloud.
                col = lerp(col, haze * (0.2 + 0.8 * day), horizon * _Haze * (lut ? lerp(0.15, 1.0, overcast) : 1.0));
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
