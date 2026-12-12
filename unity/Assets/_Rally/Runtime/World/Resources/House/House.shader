// Houses (World/Buildings.cs, plan_20261202_norwegian_houses §2.1): the facade detail is drawn here, not modelled. No textures.
// COLOR: the face's base colour (wall or roof, sRGB).
// UV0: metres along the face (u) and up from the house's ground level (v); on a pitched roof v = metres up the slope from the eaves;
//      on a flat roof (u, v) = metres in the plane.
// UV1: x = code (below), y = trim colour as an sRGB 24-bit integer, z = eaves height above the ground level, w = the gable's rise
//      (0 on a wall that is not a gable end): windows fit under the eaves, on a gable end under the roof line.
// UV2: x = storey height, y = window spacing (0: no windows), z = the face's length, w = the door's u (−1: no door; −2: a gable of a
//      roof part over an L/T footprint, whose wall below has no rise, so only windows wholly above the eaves).
// Code = mode (0 wall, 1 pitched roof, 2 flat roof) + 4 × cladding (HouseStyles Cladding) + 32 × window style (WindowStyle)
//      + 128 × roof covering (HouseStyles.Roofs index) + 1024 × dark window frames + 2048 × Christmas variant (World/ChristmasDecor:
//      0 none, 1–3 a decorated house, 4–7 an apartment block).
// Detail fades into the flat colours with distance, so nothing shimmers far away.
Shader "Rally/House"
{
    Properties { }
    HLSLINCLUDE
    #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
    #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
    struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; float4 color : COLOR; float2 uv : TEXCOORD0; float4 uv1 : TEXCOORD1; float4 uv2 : TEXCOORD2; };
    struct Varyings { float4 positionCS : SV_POSITION; float3 positionWS : TEXCOORD0; float3 normalWS : TEXCOORD1; float4 color : COLOR; float2 uv : TEXCOORD2; float4 p1 : TEXCOORD3; float4 p2 : TEXCOORD4; };
    Varyings Vert(Attributes v)
    {
        Varyings o;
        o.positionWS = TransformObjectToWorld(v.positionOS.xyz);
        o.positionCS = TransformWorldToHClip(o.positionWS);
        o.normalWS = TransformObjectToWorldNormal(v.normalOS);
        o.color = v.color; o.uv = v.uv; o.p1 = v.uv1; o.p2 = v.uv2;
        return o;
    }
    float3 _LightDirection;
    Varyings ShadowVert(Attributes v)
    {
        Varyings o = Vert(v);
        o.positionCS = TransformWorldToHClip(ApplyShadowBias(o.positionWS, o.normalWS, _LightDirection));
        #if UNITY_REVERSED_Z
        o.positionCS.z = min(o.positionCS.z, UNITY_NEAR_CLIP_VALUE);
        #else
        o.positionCS.z = max(o.positionCS.z, UNITY_NEAR_CLIP_VALUE);
        #endif
        return o;
    }
    half4 NullFrag(Varyings i) : SV_Target { return 0; }
    ENDHLSL

    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }
        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _SHADOWS_SOFT
            #pragma multi_compile_fog
            #pragma multi_compile _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _CLUSTER_LIGHT_LOOP
            #include "../../Shaders/AdditionalLights.hlsl"

            float Hash12(float2 p) { float3 p3 = frac(p.xyx * 0.1031); p3 += dot(p3, p3.yzx + 33.33); return frac((p3.x + p3.y) * p3.z); }
            float VNoise(float2 p)
            {
                float2 c = floor(p), f = frac(p), u = f * f * (3 - 2 * f);
                return lerp(lerp(Hash12(c), Hash12(c + float2(1, 0)), u.x), lerp(Hash12(c + float2(0, 1)), Hash12(c + 1), u.x), u.y);
            }
            float3 Rgb24(float c) { c = round(c); float r = floor(c / 65536); float g = floor((c - r * 65536) / 256); float b = c - r * 65536 - g * 256; return SRGBToLinear(float3(r, g, b) / 255); }
            // 1 inside |x| < w, anti-aliased over a pixel.
            float Band(float x, float w) { float fw = max(fwidth(x), 1e-4); return saturate((w - abs(x)) / fw + 0.5); }
            // 1 inside the box |p| < h, anti-aliased.
            float Box(float2 p, float2 h) { return Band(p.x, h.x) * Band(p.y, h.y); }

            // Window size by style (width, height): two-pane, large pane (2000+), divided (sprosser).
            float2 WindowSize(float style) { return style < 0.5 ? float2(1.0, 1.2) : style < 1.5 ? float2(1.7, 1.4) : float2(0.9, 1.2); }

            // Wall cladding: albedo factor and a small height for the bump (shadow under each board's lap, gaps between logs).
            // px: metres a pixel spans here. Each pattern fades to its mean once its period is under ~3 pixels (no swirls far away).
            float CladdingRaw(float kind, float2 uv, out float h, out float period);
            float CoveringRaw(float kind, float2 uv, out float h, out float period);
            float Fade(float px, float period) { return saturate(period / (3 * px) - 1); }
            float Cladding(float kind, float2 uv, float px, out float h)
            {
                float a; float f = CladdingRaw(kind, uv, h, a);
                float k = Fade(px, a);
                h *= k;
                return lerp(kind < 0.5 ? 0.93 : kind < 1.5 ? 0.95 : kind < 3.5 ? 1.0 : kind < 4.5 ? 0.82 : 0.95, f, k);
            }
            float CladdingRaw(float kind, float2 uv, out float h, out float period)
            {
                h = 0; period = 1;
                if (kind < 0.5)   // horizontal boards (dobbelfals / weatherboards), 12 cm visible: a dark line under each lap
                {
                    period = 0.12;
                    float f = frac(uv.y / 0.12);
                    h = f * 0.008;
                    return lerp(0.72, 1.0, smoothstep(0.0, 0.18, f)) * (0.96 + 0.04 * Hash12(float2(floor(uv.y / 0.12), floor(uv.x / 4.2))));
                }
                if (kind < 1.5)   // vertical board and batten: 15 cm boards, battens every 0.3 m
                {
                    period = 0.3;
                    float f = frac(uv.x / 0.3);
                    float batten = Band(f - 0.5, 0.08);
                    h = batten * 0.012;
                    return lerp(0.93, 1.0, batten) * lerp(0.85, 1, Band(f - 0.5, 0.11)) * (0.97 + 0.03 * Hash12(float2(floor(uv.x / 0.3), 3)));
                }
                if (kind < 2.5)   // render: soft mottling
                    return 0.94 + 0.08 * VNoise(uv * 1.7) - 0.03 * VNoise(uv * 9.0);
                if (kind < 3.5)   // brick: 25 × 7.5 cm, half-bond, light mortar
                {
                    period = 0.075;
                    float row = floor(uv.y / 0.075);
                    float2 b = float2(frac(uv.x / 0.25 + 0.5 * fmod(row, 2)), frac(uv.y / 0.075));
                    float mortar = 1 - Band(b.x - 0.5, 0.46) * Band(b.y - 0.5, 0.40);
                    h = (1 - mortar) * 0.006;
                    return lerp(0.85 + 0.25 * Hash12(float2(floor(uv.x / 0.25 + 0.5 * fmod(row, 2)), row)), 1.6, mortar);
                }
                if (kind < 4.5)   // logs: 20 cm, rounded, dark gaps
                {
                    period = 0.2;
                    float f = frac(uv.y / 0.2);
                    h = sin(f * 3.14159) * 0.03;
                    return lerp(0.55, 1.0, sin(f * 3.14159)) * (0.9 + 0.1 * VNoise(uv * float2(0.5, 5)));
                }
                // Panels and concrete: a grid of joints (3 m × storey), slight tone per panel
                period = 1.5;
                float2 cell = floor(uv / float2(3.0, 1.5));
                float joint = 1 - Band(frac(uv.x / 3.0) - 0.5, 0.495) * Band(frac(uv.y / 1.5) - 0.5, 0.49);
                return lerp(0.95 + 0.07 * Hash12(cell), 0.7, joint) * (kind > 5.5 ? 0.97 + 0.06 * VNoise(uv * 3) : 1);
            }

            // Roof covering by HouseStyles.Roofs index: albedo factor and height.
            float Covering(float kind, float2 uv, float px, out float h)
            {
                float a; float f = CoveringRaw(kind, uv, h, a);
                float k = Fade(px, a);
                h *= k;
                return lerp(kind < 3.5 ? 0.85 : 0.95, f, k);
            }
            float CoveringRaw(float kind, float2 uv, out float h, out float period)
            {
                h = 0; period = 1;
                if (kind < 0.5 || (kind > 0.5 && kind < 1.5) || (kind > 2.5 && kind < 3.5))   // concrete / clay / glazed tile: rows 34 cm, waves 30 cm
                {
                    period = 0.3;
                    float fr = frac(uv.y / 0.34), fw = frac(uv.x / 0.3);
                    h = (1 - fr) * 0.02 + sin(fw * 6.2832) * 0.012;
                    float tone = 0.93 + 0.1 * Hash12(float2(floor(uv.x / 0.3), floor(uv.y / 0.34)));
                    return lerp(0.6, 1.0, smoothstep(0.0, 0.15, fr)) * (0.85 + 0.15 * (0.5 + 0.5 * sin(fw * 6.2832))) * tone;
                }
                if (kind < 2.5)   // slate: 25 cm rows, staggered 30 cm slates, varied tone
                {
                    period = 0.25;
                    float row = floor(uv.y / 0.25);
                    float fx = frac(uv.x / 0.3 + 0.5 * fmod(row, 2)), fr = frac(uv.y / 0.25);
                    h = (1 - fr) * 0.012;
                    return lerp(0.65, 1, smoothstep(0, 0.12, fr)) * lerp(0.75, 1, Band(fx - 0.5, 0.47)) * (0.85 + 0.3 * Hash12(float2(floor(uv.x / 0.3 + 0.5 * fmod(row, 2)), row)));
                }
                if (kind < 4.5)   // standing-seam metal: seams every 0.5 m
                {
                    period = 0.5;
                    float f = frac(uv.x / 0.5);
                    h = Band(f - 0.5, 0.03) * 0.02;
                    return lerp(1.0, 1.25, Band(f - 0.5, 0.02)) * lerp(1, 0.85, Band(f - 0.56, 0.03));
                }
                if (kind < 5.5)   // membrane: plain, faint seams every 1 m
                    return (0.95 + 0.07 * VNoise(uv * 0.8)) * lerp(0.9, 1, Band(frac(uv.x) - 0.5, 0.49));
                if (kind < 6.5)   // corrugated sheet (eternit): waves 18 cm across u
                {
                    period = 0.18;
                    float s = sin(uv.x / 0.18 * 6.2832);
                    h = s * 0.015;
                    return 0.88 + 0.12 * s;
                }
                // turf: patchy grass and earth
                return 0.75 + 0.5 * VNoise(uv * 1.3) * VNoise(uv * 4.1 + 7);
            }

            float3 BumpFromHeight(float3 n, float3 pos, float h)
            {
                float3 dpdx = ddx(pos), dpdy = ddy(pos);
                float3 r1 = cross(dpdy, n), r2 = cross(n, dpdx);
                float det = dot(dpdx, r1);
                float3 grad = sign(det) * (ddx(h) * r1 + ddy(h) * r2);
                return normalize(abs(det) * n - grad);
            }

            float _WindowLights;   // global (SkyAndTime): the share of windows lit, 0 by day
            float4 _Xmas;          // global (SkyAndTime): x = Christmas season 0..1 (Core/ChristmasSeason), y = darkness 0..1 (WindowLights.Darkness)

            // Christmas lights in a window (World/ChristmasDecor), linear light: p = metres from the window's centre, ws = its size,
            // px = metres per pixel. star < 0.5: an adventsstake, seven warm bulbs rising to the middle on a triangle bridge on the
            // sill; else an adventsstjerne, a five-point paper star hanging in the upper half, brightest at its heart. Each bulb is a
            // small Gaussian that widens with the pixel and keeps its energy, so far away the stake becomes a soft warm smudge
            // instead of shimmering; the star turns into a blob of its own light the same way.
            float3 XmasWindow(float2 p, float2 ws, float px, float star)
            {
                const float3 warm = float3(1.0, 0.56, 0.20);
                float3 light = 0;
                if (star < 0.5)
                {
                    float y0 = -ws.y * 0.5 + 0.05;   // the sill (bottom of the glass)
                    float sig = max(0.011, px * 0.6), k = (0.011 / sig) * (0.011 / sig);
                    float e = 0;
                    [unroll] for (int j = 0; j < 7; j++)
                    {
                        float2 d = (p - float2((j - 3) * 0.06, y0 + 0.12 + 0.035 * (3 - abs(j - 3)))) * float2(1.0, 0.65);   // flames taller than wide
                        e += exp(-dot(d, d) / (sig * sig));
                    }
                    // the bridge: a triangle 0.44 m wide, 0.25 m high, lit faintly by its bulbs; a glow on the glass around it
                    float2 q = p - float2(0, y0);
                    float tri = saturate((0.22 * (1 - q.y / 0.25) - abs(q.x)) / max(px, 1e-3) + 0.5) * step(0, q.y);
                    float2 h = (p - float2(0, y0 + 0.14)) / float2(0.32, 0.18);
                    light = warm * (e * k * 1.6 + tri * 0.035 + exp(-dot(h, h)) * 0.05);
                }
                else
                {
                    float R = min(0.2, ws.x * 0.27);
                    float2 q = p - float2(0, ws.y * 0.5 - 0.05 - 0.1 - R);
                    float r = length(q);
                    float f = frac(atan2(q.x, q.y) / 1.2566);   // five points, one up (abs(f − 0.5) × 2 is 1 on a point)
                    float rs = R * (0.42 + 0.58 * abs(f - 0.5) * 2);
                    float sharp = saturate((rs - r) / max(px, 1e-3) + 0.5) * (0.5 + 0.5 * saturate(1 - r / R));
                    float sg = max(R * 0.55, px), blob = (R * 0.55 / sg) * (R * 0.55 / sg) * exp(-r * r / (sg * sg)) * 0.75;
                    float shape = lerp(sharp, blob, saturate(px / (R * 0.2) - 1));
                    light = float3(1.0, 0.62, 0.30) * (shape * 0.9 + exp(-r * r / (2.6 * R * R)) * 0.06);
                }
                return light;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                float code = round(i.p1.x);
                float mode = fmod(code, 4), clad = fmod(floor(code / 4), 8), wstyle = fmod(floor(code / 32), 4), cover = fmod(floor(code / 128), 8), darkFrame = fmod(floor(code / 1024), 2), xmas = floor(code / 2048);
                float3 baseC = SRGBToLinear(i.color.rgb), trimC = Rgb24(i.p1.y);
                float2 uv = i.uv;
                float dist = distance(i.positionWS, _WorldSpaceCameraPos);
                float near = 1 - saturate((dist - 60) / 160);
                float3 n = normalize(i.normalWS);
                float3 albedo = baseC; float h = 0, gloss = 0;
                float3 lamp = 0;   // lit window (walls only)
                float3 deco = 0;   // Christmas lights in it

                if (mode > 0.5)
                {
                    float px = max(length(fwidth(uv)), 1e-4);
                    float f = Covering(cover, uv, px, h);
                    albedo = baseC * lerp(0.95, f, near);
                    if (mode < 1.5) albedo *= lerp(1, 0.75, Band(uv.y, 0.12));   // the eaves' shadowed edge
                    gloss = cover > 2.5 && cover < 4.5 ? 0.35 : cover < 0.5 ? 0.15 : 0.05;
                }
                else
                {
                    float eaves = i.p1.z, rise = i.p1.w, storey = max(i.p2.x, 2.2), spacing = i.p2.y, len = max(i.p2.z, 0.1), door = i.p2.w;
                    // The ceiling over this point: the eaves, or on a gable end the roof line.
                    float tri = rise > 0 ? rise * (1 - abs(2 * uv.x / len - 1)) : 0;
                    float ceiling = eaves + tri;
                    // Plinth (sokkel): bare concrete up to 0.4 m over the ground level, and all the foundation below it.
                    float plinth = 1 - saturate((uv.y - 0.4) / max(fwidth(uv.y), 1e-4) + 0.5);
                    float px = max(length(fwidth(uv)), 1e-4);
                    float ch; float f = Cladding(clad, uv, px, ch);
                    albedo = baseC * lerp(0.97, f, near);
                    h = ch;
                    bool boards = clad < 1.5 || clad > 3.5 && clad < 4.5;
                    // Trim: corner boards and a fascia under the eaves on board houses.
                    if (boards)
                    {
                        float corner = max(Band(uv.x, 0.12), Band(uv.x - len, 0.12));
                        float fascia = rise > 0 ? 0 : Band(uv.y - (eaves - 0.12), 0.12);
                        albedo = lerp(albedo, trimC, saturate(corner + fascia) * (1 - plinth));
                    }
                    // Windows: a row per storey (sill 0.9 m over the floor), columns spaced along the face, centred.
                    float win = 0, frameM = 0, bars = 0; float3 glass = 0;
                    if (spacing > 0.5 && len > 1.8)
                    {
                        float2 ws = WindowSize(wstyle);
                        float count = max(1, floor((len - 0.8) / spacing));
                        float start = (len - (count - 1) * spacing) * 0.5;
                        float col = clamp(round((uv.x - start) / spacing), 0, count - 1);
                        float cx = start + col * spacing;
                        float level = floor((uv.y - 0.4) / storey);
                        float floorY = 0.4 + level * storey;
                        float cy = floorY + 0.9 + ws.y * 0.5;
                        // The window's top must clear the ceiling at both its sides (gable ends: the roof line).
                        float lx = cx - ws.x * 0.5, rx = cx + ws.x * 0.5;
                        float ceilL = eaves + (rise > 0 ? rise * (1 - abs(2 * lx / len - 1)) : 0), ceilR = eaves + (rise > 0 ? rise * (1 - abs(2 * rx / len - 1)) : 0);
                        bool fits = level >= 0 && cy + ws.y * 0.5 + 0.25 < min(ceilL, ceilR) && lx > 0.35 && rx < len - 0.35
                                    && (door > -1.5 || cy - ws.y * 0.5 > eaves + 0.15);   // a roof part's gable (−2): only windows above the eaves
                        bool clearOfDoor = door < 0 || level > 0.5 || abs(cx - door) > ws.x * 0.5 + 0.9;
                        if (fits && clearOfDoor)
                        {
                            float2 p = float2(uv.x - cx, uv.y - cy);
                            float outer = Box(p, ws * 0.5 + 0.09);           // the trim surround
                            float inner = Box(p, ws * 0.5 - 0.05);           // the glass
                            win = outer;
                            frameM = outer - inner;
                            // Sash bars: a two-pane window splits in the middle, a divided one into 2 × 3 panes.
                            if (wstyle < 0.5) bars = Band(p.x, 0.035);
                            else if (wstyle > 1.5) bars = saturate(Band(p.x, 0.025) + Band(p.y - ws.y / 6, 0.025) + Band(p.y + ws.y / 6, 0.025));
                            bars *= inner;
                            // Glass: dark, with the sky reflected toward grazing angles and a little of a room behind.
                            float3 v = normalize(_WorldSpaceCameraPos - i.positionWS);
                            float3 r = reflect(-v, n);
                            float fres = pow(1 - saturate(dot(v, n)), 3);
                            glass = lerp(float3(0.035, 0.04, 0.045) * (0.7 + 0.6 * Hash12(float2(col, level) + floor(i.positionWS.xz))), SampleSH(r) * 0.9, 0.25 + 0.6 * fres);
                            // Lit after dark (Core/WindowLights, global _WindowLights = the share lit): each window has its own fixed
                            // hash (column, storey, the face's length, the house's trim and wall colour), on when it is under the share,
                            // so windows switch on one by one at dusk and off through the night. Mostly warm bulbs, some cooler LED, a
                            // few blue TV glows; a little brighter towards the ceiling.
                            // Inputs rounded to whole steps first: the interpolated per-vertex values differ in their last bits from
                            // pixel to pixel, and the hash would turn that into static inside one window.
                            float faceId = round(len * 8.0) * 0.0137 + round(i.color.g * 255.0) * 0.0071 + round(i.p1.y / 65536.0) * 0.131;
                            float seed = Hash12(float2(col * 1.71 + level * 13.13, frac(faceId) * 397.0));
                            float tone = Hash12(float2(seed * 91.7, level + 5.0));
                            float3 lc = tone < 0.7 ? float3(1.0, 0.60, 0.28) : tone < 0.94 ? float3(1.0, 0.80, 0.58) : float3(0.45, 0.6, 1.0);
                            lamp = lc * step(seed, _WindowLights) * inner * (1 - bars) * (0.75 + 0.25 * saturate(p.y / ws.y + 0.5));
                            // Christmas (World/ChristmasDecor, Core/ChristmasSeason): in a home some windows hold a candle bridge or a
                            // star: a house ~1 in 4.5 of its windows, a block fewer (each flat is a household). Each decorated window
                            // has its own rank: it is up when the season's amount passes it (more through Advent, fewer after
                            // Epiphany) and lit when the dusk passes it, so they come on one by one. The room behind it dims.
                            if (xmas > 0.5 && _Xmas.x > 0 && _Xmas.y > 0)
                            {
                                float dh = Hash12(float2(seed * 57.31 + xmas * 3.17, level * 1.37 + col * 0.71 + 11.0));
                                float share = xmas > 3.5 ? 0.07 : 0.22;
                                if (dh < share)
                                {
                                    float rank = dh / share;
                                    float up = step(frac(rank * 7.31), _Xmas.x) * step(frac(rank * 13.7) * 0.8 + 0.05, _Xmas.y);
                                    deco = XmasWindow(p, ws, px, step(frac(rank * 3.91), 0.35)) * inner * (1 - bars) * up;
                                    lamp *= 1 - 0.65 * up;
                                }
                            }
                        }
                    }
                    // The door: 1.0 × 2.1 m on the ground floor, a darker painted or stained leaf in a trim surround.
                    float doorM = 0;
                    if (door >= 0)
                    {
                        float2 p = float2(uv.x - door, uv.y - (0.4 + 1.05));
                        float outer = Box(p, float2(0.59, 1.14)), leaf = Box(p, float2(0.5, 1.05));
                        albedo = lerp(albedo, trimC, (outer - leaf) * near);
                        float3 doorC = lerp(baseC * 0.45, float3(0.12, 0.07, 0.04), step(0.5, frac(len * 7.31)));
                        albedo = lerp(albedo, doorC * (0.9 + 0.1 * Band(frac(p.y * 2.5) - 0.5, 0.45)), leaf * near);
                        doorM = leaf;
                    }
                    float3 frameC = darkFrame > 0.5 ? float3(0.025, 0.026, 0.028) : trimC;
                    float3 winC = lerp(glass, frameC, saturate(frameM + bars));
                    albedo = lerp(albedo, winC, win * near);
                    // Far away the windows are a slightly darker wall, so the house keeps its tone without shimmer.
                    albedo *= lerp(1, 0.9, (1 - near) * step(0.5, spacing));
                    albedo = lerp(albedo, float3(0.30, 0.30, 0.29) * (0.9 + 0.2 * VNoise(uv * 3.0)), plinth);
                    h *= 1 - win;
                    gloss = win * (1 - frameM) * 0.8;
                }

                n = BumpFromHeight(n, i.positionWS, h * near);
                Light light = GetMainLight(TransformWorldToShadowCoord(i.positionWS));
                float ndl = saturate(dot(n, light.direction));
                float ao = 1;
                #if defined(_SCREEN_SPACE_OCCLUSION)
                ao = GetScreenSpaceAmbientOcclusion(GetNormalizedScreenSpaceUV(i.positionCS)).indirectAmbientOcclusion;   // URP's guarded read: 1 when no SSAO ran (raw texture was black then)
                #endif
                float3 v = normalize(_WorldSpaceCameraPos - i.positionWS);
                float spec = pow(saturate(dot(n, normalize(light.direction + v))), 48) * gloss;
                float3 color = albedo * (light.color * ndl * light.shadowAttenuation + SampleSH(n) * ao + RallyAdditionalLights(i.positionWS, n, i.positionCS) * ao) + light.color * spec * light.shadowAttenuation;
                color += lamp * 0.12 + deco;   // the room light and the Christmas lights (emissive; the night's post exposure brings them up, fog dims them far away)
                color = MixFog(color, ComputeFogFactor(TransformWorldToHClip(i.positionWS).z));
                return half4(color, 1);
            }
            ENDHLSL
        }
        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }
            ZWrite On ZTest LEqual ColorMask 0
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex ShadowVert
            #pragma fragment NullFrag
            ENDHLSL
        }
        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ZWrite On ColorMask R
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment NullFrag
            ENDHLSL
        }
    }
}
