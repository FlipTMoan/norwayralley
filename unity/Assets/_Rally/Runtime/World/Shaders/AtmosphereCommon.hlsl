// The Hillaire 2020 atmosphere ("A Scalable and Production Ready Sky and Atmosphere Rendering Technique"), shared by the LUT
// passes (Presentation/Resources/Atmosphere/AtmosphereLut.shader), the sky (Rally/Sky) and the aerial-perspective pass
// (Presentation/Resources/Atmosphere/Atmosphere.shader). Structure, LUT parameterisations and the medium follow the reference
// code sebh/UnrealEngineSkyAtmosphere (MIT, Copyright (c) 2020 Epic Games, Inc.), rewritten for this project: distances in
// km, +y up, the planet's centre under the camera. tasks/plan_20261212_sky.md.
#ifndef RALLY_ATMOSPHERE_COMMON
#define RALLY_ATMOSPHERE_COMMON

#define ATMO_RB 6360.0      // ground radius (km)
#define ATMO_RT 6460.0      // top of the atmosphere (km)
#define ATMO_TRANS_W 256.0
#define ATMO_TRANS_H 64.0
#define ATMO_MS_N 32.0
#define ATMO_SKY_W 192.0
#define ATMO_SKY_H 108.0
#define ATMO_AP_SLICES 32.0  // distance slices of the aerial-perspective atlas
#define ATMO_AP_AZ 32.0      // azimuths (relative to the sun, 0..180°) per slice
#define ATMO_AP_EL 32.0      // elevations

TEXTURE2D(_AtmoTransmittance); SAMPLER(sampler_AtmoTransmittance);
TEXTURE2D(_AtmoMultiScatter);  SAMPLER(sampler_AtmoMultiScatter);
TEXTURE2D(_AtmoSkyView);       SAMPLER(sampler_AtmoSkyView);
TEXTURE2D(_AtmoAerial);        SAMPLER(sampler_AtmoAerial);
float4 _AtmoParams;    // x camera height above sea level (km), y Mie (haze) scale, z sun illuminance (× calibration), w 1 when the LUTs are ready
float4 _AtmoParams2;   // x aerial-perspective reach (km), y sun's azimuth (rad, from +z towards +x), z cos of the sun's zenith angle

// The medium at a height (km above the ground): Rayleigh and Mie scattering, total scattering, extinction (ozone absorbs).
struct AtmoMedium { float3 rayleigh; float mie; float3 scattering; float3 extinction; };
AtmoMedium AtmoSampleMedium(float h)
{
    const float3 RAY = float3(5.802e-3, 13.558e-3, 33.1e-3);
    const float3 OZONE = float3(0.650e-3, 1.881e-3, 0.085e-3);
    h = max(h, 0);
    float r = exp(-h / 8.0), m = exp(-h / 1.2) * _AtmoParams.y, o = max(0, 1 - abs(h - 25.0) / 15.0);
    AtmoMedium s;
    s.rayleigh = RAY * r;
    s.mie = 3.996e-3 * m;
    s.scattering = s.rayleigh + s.mie;
    s.extinction = s.rayleigh + 4.40e-3 * m + OZONE * o;
    return s;
}

float AtmoRayleighPhase(float mu) { return 3.0 / (16.0 * PI) * (1 + mu * mu); }
float AtmoMiePhase(float mu)   // Cornette-Shanks, g = 0.8
{
    const float g = 0.8, k = 3.0 / (8.0 * PI) * (1 - g * g) / (2 + g * g);
    return k * (1 + mu * mu) / pow(max(1 + g * g - 2 * g * mu, 1e-4), 1.5);
}

// Nearest positive hit of a ray (origin o, unit d) with a sphere of radius r at the origin; -1 when none.
float AtmoRaySphere(float3 o, float3 d, float r)
{
    float b = dot(o, d), c = dot(o, o) - r * r, h = b * b - c;
    if (h < 0) return -1;
    h = sqrt(h);
    float t0 = -b - h, t1 = -b + h;
    return t0 >= 0 ? t0 : (t1 >= 0 ? t1 : -1);
}

float AtmoFromSubUv(float u, float n) { return (u - 0.5 / n) * (n / (n - 1)); }
float AtmoToSubUv(float u, float n) { return (u + 0.5 / n) * ((n - 1) / n); }

// Transmittance LUT (Bruneton's parameterisation): uv ↔ (radius r, cos of the view zenith angle mu).
void AtmoUvToTransmittance(float2 uv, out float r, out float mu)
{
    float H = sqrt(ATMO_RT * ATMO_RT - ATMO_RB * ATMO_RB);
    float rho = H * uv.y;
    r = sqrt(rho * rho + ATMO_RB * ATMO_RB);
    float dmin = ATMO_RT - r, dmax = rho + H;
    float d = dmin + uv.x * (dmax - dmin);
    mu = d == 0 ? 1 : (H * H - rho * rho - d * d) / (2 * r * d);
    mu = clamp(mu, -1, 1);
}
float2 AtmoTransmittanceToUv(float r, float mu)
{
    float H = sqrt(ATMO_RT * ATMO_RT - ATMO_RB * ATMO_RB);
    float rho = sqrt(max(r * r - ATMO_RB * ATMO_RB, 0));
    float disc = r * r * (mu * mu - 1) + ATMO_RT * ATMO_RT;
    float d = max(0, -r * mu + sqrt(max(disc, 0)));
    float dmin = ATMO_RT - r, dmax = rho + H;
    return float2((d - dmin) / (dmax - dmin), rho / H);
}
float3 AtmoTransmittanceToTop(float r, float mu)
{
    return SAMPLE_TEXTURE2D_LOD(_AtmoTransmittance, sampler_AtmoTransmittance, AtmoTransmittanceToUv(r, mu), 0).rgb;
}

// Multiple scattering (Hillaire's Ψms) at a radius for a sun zenith cosine.
float3 AtmoMultiScatter(float r, float sunMu)
{
    float2 uv = saturate(float2(sunMu * 0.5 + 0.5, (r - ATMO_RB) / (ATMO_RT - ATMO_RB)));
    uv = float2(AtmoToSubUv(uv.x, ATMO_MS_N), AtmoToSubUv(uv.y, ATMO_MS_N));
    return SAMPLE_TEXTURE2D_LOD(_AtmoMultiScatter, sampler_AtmoMultiScatter, uv, 0).rgb;
}

// Sky-view LUT: (cos view zenith, cos of the azimuth between view and sun) at a radius ↔ uv; finer near the horizon.
float2 AtmoSkyViewToUv(bool hitsGround, float viewMu, float lightViewCos, float r)
{
    float vh = sqrt(max(r * r - ATMO_RB * ATMO_RB, 0));
    float beta = acos(clamp(vh / r, -1, 1));
    float zenithHorizon = PI - beta;
    float2 uv;
    if (!hitsGround)
    {
        float c = acos(clamp(viewMu, -1, 1)) / zenithHorizon;
        c = 1 - sqrt(saturate(1 - c));
        uv.y = c * 0.5;
    }
    else
    {
        float c = (acos(clamp(viewMu, -1, 1)) - zenithHorizon) / max(beta, 1e-5);
        uv.y = sqrt(saturate(c)) * 0.5 + 0.5;
    }
    uv.x = sqrt(saturate(-lightViewCos * 0.5 + 0.5));
    return float2(AtmoToSubUv(uv.x, ATMO_SKY_W), AtmoToSubUv(uv.y, ATMO_SKY_H));
}

// The sky-view lookup for a world direction (unit, +y up) from the camera: in-scattered light for a sun illuminance of 1.
float3 AtmoSkyView(float3 dir, float3 sun)
{
    float r = ATMO_RB + max(_AtmoParams.x, 0.005);
    float viewMu = dir.y;
    float2 h = normalize(float2(dir.x, dir.z) + float2(1e-6, 0)), s = float2(sun.x, sun.z);
    float sl = length(s);
    float lightViewCos = sl > 1e-4 ? dot(h, s / sl) : 1;
    float3 o = float3(0, r, 0);
    bool hitsGround = AtmoRaySphere(o, dir, ATMO_RB) >= 0 && viewMu < 0;
    return SAMPLE_TEXTURE2D_LOD(_AtmoSkyView, sampler_AtmoSkyView, AtmoSkyViewToUv(hitsGround, viewMu, lightViewCos, r), 0).rgb;
}

// Aerial-perspective atlas: the slice of a distance (km) on a squared scale, 0 at the camera.
float AtmoApSliceOf(float km) { return sqrt(saturate(km / _AtmoParams2.x)) * ATMO_AP_SLICES - 0.5; }
float AtmoApDistanceOf(float slice) { float w = (slice + 0.5) / ATMO_AP_SLICES; return w * w * _AtmoParams2.x; }
// Elevation ↔ v: sign-preserving square root, fine near the horizon.
float AtmoApElevationToV(float sinEl) { float a = asin(clamp(sinEl, -1, 1)) / (0.5 * PI); return 0.5 + 0.5 * sign(a) * sqrt(abs(a)); }
float AtmoApVToElevation(float v) { float a = v * 2 - 1; return sign(a) * a * a * 0.5 * PI; }

// In-scatter (rgb, for a sun illuminance of 1) and transmittance (a) between the camera and a point dir × km away.
float4 AtmoAerial(float3 dir, float km)
{
    float slice = AtmoApSliceOf(km);
    float2 h = normalize(float2(dir.x, dir.z) + float2(1e-6, 0));
    float sa = _AtmoParams2.y;
    float rel = abs(atan2(h.x * cos(sa) - h.y * sin(sa), h.x * sin(sa) + h.y * cos(sa))) / PI;   // 0 towards the sun … 1 away
    float u = clamp(rel * ATMO_AP_AZ, 0.5, ATMO_AP_AZ - 0.5);
    float v = AtmoApElevationToV(dir.y);
    float s0 = floor(slice), f = slice - s0;
    float4 a = s0 >= 0 ? SAMPLE_TEXTURE2D_LOD(_AtmoAerial, sampler_AtmoAerial, float2((s0 * ATMO_AP_AZ + u) / (ATMO_AP_SLICES * ATMO_AP_AZ), v), 0) : float4(0, 0, 0, 1);
    float s1 = min(s0 + 1, ATMO_AP_SLICES - 1);
    float4 b = SAMPLE_TEXTURE2D_LOD(_AtmoAerial, sampler_AtmoAerial, float2((s1 * ATMO_AP_AZ + u) / (ATMO_AP_SLICES * ATMO_AP_AZ), v), 0);
    return lerp(a, b, saturate(f));
}

// Ray-march the in-scatter and transmittance from o (km, planet-centred) along dir to tMax (Hillaire's
// IntegrateScatteredLuminance without the ground term), N steps on a squared spacing. Sun illuminance 1.
void AtmoIntegrate(float3 o, float3 dir, float3 sun, float tMax, int N, out float3 L, out float3 T)
{
    float mu = dot(dir, sun);
    float phR = AtmoRayleighPhase(mu), phM = AtmoMiePhase(mu);
    L = 0; T = 1;
    float tPrev = 0;
    for (int i = 0; i < N; i++)
    {
        float x = (i + 0.3) / N;
        float t = tMax * x * x;
        float dt = t - tPrev; tPrev = t;
        float3 p = o + dir * t;
        float r = length(p);
        float3 up = p / r;
        AtmoMedium m = AtmoSampleMedium(r - ATMO_RB);
        float3 st = exp(-m.extinction * dt);
        float sunMu = dot(up, sun);
        float3 toSun = AtmoTransmittanceToTop(r, sunMu);
        float shadow = AtmoRaySphere(p, sun, ATMO_RB) >= 0 ? 0 : 1;   // the planet's shadow (twilight)
        float3 S = shadow * toSun * (m.rayleigh * phR + m.mie * phM) + AtmoMultiScatter(r, sunMu) * m.scattering;
        float3 ext = max(m.extinction, 1e-7);
        L += T * (S - S * st) / ext;
        T *= st;
    }
}
#endif
