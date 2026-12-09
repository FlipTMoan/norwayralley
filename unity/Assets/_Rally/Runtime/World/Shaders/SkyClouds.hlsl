// The weather's clouds on the sky dome, shared by Rally/Sky (which draws them) and Rally/Stars (whose stars they hide): the
// noise, the cirrus and lower-deck cover of a view direction, and the globals Rally.Presentation.SkyAndTime / SkyBinder set.
#ifndef RALLY_SKY_CLOUDS
#define RALLY_SKY_CLOUDS

float4 _WindOffset;   // accumulated cloud scroll (xy), SkyBinder
float4 _Clouds;       // x lower deck cover, y cirrus cover, z overcast (closed flat sheet), w stratus (flat, soft) vs cumulus
float4 _Clouds2;      // x grey (dark bases), y veil (milky high sheet)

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

// Cirrus: streaky high wisps, stretched across the wind, far above the deck (so they move slower). Returns the cover 0..1.
float CirrusCover(float3 dir, float scale)
{
    float high = saturate(_Clouds.y), veil = saturate(_Clouds2.y);
    if (dir.y <= 0.0 || high <= 0.005) return 0;
    float2 cq = dir.xz / (dir.y + 0.06) * scale * 0.5;
    cq = float2(cq.x * 0.35 + cq.y * 0.2, cq.y * 1.6 - cq.x * 0.3) + _WindOffset.xy * 0.6;
    float wisps = saturate((Fbm3(cq) - lerp(0.78, 0.25, high)) * 3) * 0.6;
    return saturate(wisps + veil * 0.35) * saturate(dir.y * 5);
}

// The lower deck on a dome: the direction projected onto a plane above the viewer, scrolled by the wind. Broken cover is heaps
// with sharp edges and darker cores; a closed deck is a flat soft sheet that reaches the horizon. Returns the cover 0..1
// (density × the fade at the horizon), the density alone and the core (for the shading).
float DeckCover(float3 dir, float scale, out float dens, out float core)
{
    float deck = saturate(_Clouds.x), overcast = saturate(_Clouds.z), stratus = saturate(_Clouds.w);
    dens = 0; core = 0;
    if (dir.y <= -0.1 || deck <= 0.005) return 0;
    float2 cp = dir.xz / (dir.y + 0.15) * scale * lerp(1.0, 0.6, stratus) + _WindOffset.xy;
    float n = Fbm(cp);
    float thr = lerp(0.80, 0.22, deck);
    dens = max(saturate((n - thr) * lerp(5.0, 2.0, stratus)), overcast);
    core = saturate((n - thr) * 1.5);
    float fade = lerp(saturate(dir.y * 6), 1, overcast);   // a closed deck hides the sky down to (and behind) the horizon
    return dens * fade;
}

#endif
