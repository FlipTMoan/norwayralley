// Houses (World/Buildings.cs, plan_20261202_norwegian_houses §2.1): the facade detail is drawn here, not modelled. No textures.
// COLOR: the face's base colour (wall or roof, sRGB).
// UV0: metres along the face (u) and up from the house's ground level (v); on a pitched roof v = metres up the slope from the eaves;
//      on a flat roof (u, v) = metres in the plane.
// UV1: x = code (below), y = trim colour as an sRGB 24-bit integer, z = eaves height above the ground level, w = the gable's rise
//      (0 on a wall that is not a gable end): windows fit under the eaves, on a gable end under the roof line.
// UV2: x = storey height, y = window spacing (0: no windows), z = the face's length, w = the door's u (−1: no door; −2: a gable of a
//      roof part over an L/T footprint, whose wall below has no rise, so only windows wholly above the eaves).
//      On a pitched roof: x, y = the verge overhang at u = 0 and at the far end (0: the end runs into another roof), z = the eaves'
//      length, w = the eaves' overhang. The overhang's underside is the same slope wound the other way: seen from below it is
//      drawn as a soffit (scenery plan Phase C).
// Code = mode (0 wall, 1 pitched roof, 2 flat roof) + 4 × cladding (HouseStyles Cladding) + 32 × window style (WindowStyle)
//      + 128 × roof covering (HouseStyles.Roofs index) + 1024 × dark window frames + 2048 × Christmas variant (World/ChristmasDecor:
//      0 none, 1–3 a decorated house, 4–7 an apartment block) + 16384 × weathering 0–3 (HouseStyles.Weathering)
//      + 65536 × pane layout 0–3 (HouseStyles.PaneVariant).
// Stave churches (World/Buildings.StaveChurch.cs, plan_20261214_stave_churches): cladding 7 is shingle (spon) — on a roof it replaces
//      the covering, on a wall it is a shingled wall; window style 3 on a wall (no windows) is the gallery's arcade of round arches.
// Landmarks (World/Buildings.Landmark.cs, plan_20261214_landmarks): + 262144 × material: 1 glass (sky reflection, mullions in the
//      trim colour), 2 ribbed metal panels, 3 a west front's empty niche grid (walls only).
// Facade use (World/FacadeUse.cs, plan_20261219_buildings R1, walls only): + 1048576 × use: 1 a shopfront (the ground storey a
//      glazed shop window in bays with a dark fascia over it, lit after dark), 2 an office (ribbon windows: the bays of UV2.y touch,
//      single lights, no head boards or sills), 3 balconies (every other column of windows on the upper storeys, stacked: a concrete
//      slab edge and a railing in front of the window), 4 old masonry (World/Buildings.Landmark.Masonry.cs): rough stones of UV2.x
//      metres in mortar of the trim colour; UV2.x under 0.05: worn plaster, brick of the trim colour where it has come off;
//      UV2.x below 0: frosted glass, lit from behind after dark;
//      UV2.w = −spacing (under −1.5): one row of windows on a plain wall, UV1.z high and UV1.w wide (below 0: round arches), v from
//      their sills, a surround in the trim colour.
// UV1 and UV2 are the same at every corner of a face: they lie in the _Faces table, not in the vertex (World/HouseFaces, 2026-12-28).
// Detail fades into the flat colours with distance, so nothing shimmers far away.
Shader "Rally/House"
{
    Properties { [NoScaleOffset] _Faces ("The faces' UV1 and UV2, two texels a row (World/HouseFaces)", 2D) = "black" {} }
    HLSLINCLUDE
    #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
    #include "../../Shaders/TerrainGround.hlsl"   // RallyEdgeShift: follows the ground's blend into the far terrain at the edge of the streamed world
    #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
    TEXTURE2D_FLOAT(_Faces);
    struct Attributes { float4 positionOS : POSITION; float4 normalOS : NORMAL; float4 color : COLOR; float2 uv : TEXCOORD0; };
    struct Varyings { float4 positionCS : SV_POSITION; float3 positionWS : TEXCOORD0; float3 normalWS : TEXCOORD1; float4 color : COLOR; float2 uv : TEXCOORD2; float4 p1 : TEXCOORD3; float4 p2 : TEXCOORD4; };
    // UV1 and UV2 of the vertex' face: its row's number is in the normal's and the colour's fourth bytes (HouseFaces.Low / High).
    void FaceRow(Attributes v, out float4 uv1, out float4 uv2)
    {
        uint row = (uint)(round(v.normalOS.w * 127) + 127 + 255 * round(v.color.a * 255));
        uint2 at = uint2(row % 256 * 2, row / 256);
        uv1 = LOAD_TEXTURE2D(_Faces, at); uv2 = LOAD_TEXTURE2D(_Faces, at + uint2(1, 0));
    }
    Varyings Vert(Attributes v)
    {
        Varyings o;
        o.positionWS = TransformObjectToWorld(v.positionOS.xyz);
        o.positionWS.y += RallyEdgeShift(o.positionWS.xz);
        o.positionCS = TransformWorldToHClip(o.positionWS);
        o.normalWS = TransformObjectToWorldNormal(v.normalOS.xyz);
        o.color = float4(v.color.rgb, 1); o.uv = v.uv; FaceRow(v, o.p1, o.p2);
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
            // The same without a derivative: px metres a pixel (for code inside a [branch]).
            float PxBand(float x, float w, float px) { return saturate((w - abs(x)) / px + 0.5); }
            float PxBox(float2 p, float2 h, float px) { return PxBand(p.x, h.x, px) * PxBand(p.y, h.y, px); }
            // 1 inside the box |p| < h, anti-aliased.
            float Box(float2 p, float2 h) { return Band(p.x, h.x) * Band(p.y, h.y); }

            // Window size by style (width, height): two-pane, large pane (2000+), divided (sprosser).
            float2 WindowSize(float style) { return style < 0.5 ? float2(1.0, 1.2) : style < 1.5 ? float2(1.7, 1.4) : float2(0.9, 1.2); }
            // Pane layout by window style and the house's variant (HouseStyles.PaneVariant): columns, rows and where the first mullion
            // sits (0.5 = the middle). Two-pane (1950–80): 2 side by side, 2 × 2, or 3 in a wider frame; large pane (2000+): a big
            // fixed light beside an opening one, a transom light, or 2; divided (sprosser, older houses): 2 × 3, 2 × 2 or 3 × 2.
            float3 Panes(float style, float v)
            {
                if (style < 0.5) return v < 1.5 ? float3(2, 1, 0.5) : v < 2.5 ? float3(2, 2, 0.5) : float3(3, 1, 0.5);
                if (style < 1.5) return v < 0.5 ? float3(2, 1, 0.68) : v < 1.5 ? float3(1, 2, 0.5) : v < 2.5 ? float3(2, 1, 0.5) : float3(2, 2, 0.68);
                return v < 1.5 ? float3(2, 3, 0.5) : v < 2.5 ? float3(2, 2, 0.5) : float3(3, 2, 0.5);
            }

            // Wall cladding: albedo factor and a small height for the bump (shadow under each board's lap, gaps between logs).
            // px: metres a pixel spans here. Each pattern fades to its mean once its period is under ~3 pixels (no swirls far away).
            float CladdingRaw(float kind, float2 uv, out float h, out float period);
            float CoveringRaw(float kind, float2 uv, out float h, out float period);
            float Shingles(float2 uv, out float h, out float period);
            float Fade(float px, float period) { return saturate(period / (3 * px) - 1); }
            float Cladding(float kind, float2 uv, float px, out float h)
            {
                float a; float f = CladdingRaw(kind, uv, h, a);
                float k = Fade(px, a);
                h *= k;
                return lerp(kind < 0.5 ? 0.93 : kind < 1.5 ? 0.92 : kind < 3.5 ? 1.0 : kind < 4.5 ? 0.82 : 0.95, f, k);
            }
            float CladdingRaw(float kind, float2 uv, out float h, out float period)
            {
                h = 0; period = 1;
                if (kind < 0.5)   // horizontal boards (dobbelfals / weatherboards), 12 cm visible: a dark line under each lap
                {
                    period = 0.12;
                    float f = frac(uv.y / 0.12);
                    h = f * 0.008;
                    return lerp(0.72, 1.0, smoothstep(0.0, 0.18, f)) * (0.96 + 0.04 * Hash12(float2(floor(uv.y / 0.12), floor(uv.x / 4.2))))
                           * (0.97 + 0.03 * VNoise(float2(uv.x * 1.2, uv.y * 45.0)));
                }
                if (kind < 1.5)   // standing boards (tømmermannskledning): 10 cm over-boards every 22 cm on the under-boards, a shadowed seam each side
                {
                    period = 0.22;
                    float x = uv.x / 0.22, f = frac(x), id = floor(x);
                    float overB = Band(f - 0.5, 0.23);
                    float seam = Band(abs(f - 0.5) - 0.24, 0.035);
                    h = overB * 0.02;
                    float grain = 0.96 + 0.04 * VNoise(float2(uv.x * 45.0, uv.y * 1.2));
                    return lerp(0.84, 1.0, overB) * (1 - 0.45 * seam) * (0.94 + 0.08 * Hash12(float2(id, 3))) * grain;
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
                if (kind > 6.5)   // shingles (stave churches): the roof's pattern on a wall
                    return Shingles(uv, h, period);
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

            // Shingles (spon) of the stave churches: 18 cm courses of 13 cm pointed shingles, staggered half a shingle, the course below
            // in shadow under each tip; tone varies per shingle.
            float Shingles(float2 uv, out float h, out float period)
            {
                period = 0.13;
                float row = floor(uv.y / 0.18), fr = frac(uv.y / 0.18);
                float x = uv.x / 0.13 + 0.5 * fmod(abs(row), 2), fx = frac(x);
                float tip = 0.42 * abs(fx - 0.5) * 2;   // the pointed lower edge, as a share of the course
                float lit = smoothstep(0.0, 0.1, fr - tip);
                h = lit * (1 - fr) * 0.012;
                return lerp(0.55, 1.0, lit) * (0.82 + 0.3 * Hash12(float2(floor(x), row)));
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
                if (kind > 7.5)   // shingles (stave churches; HouseStyles has no index for them: cladding 7 on a roof)
                    return Shingles(uv, h, period);
                // turf: patchy grass and earth
                return 0.75 + 0.5 * VNoise(uv * 1.3) * VNoise(uv * 4.1 + 7);
            }

            float3 BumpFromHeight(float3 n, float3 pos, float h)
            {
                float3 dpdx = ddx(pos), dpdy = ddy(pos);
                float3 r1 = cross(dpdy, n), r2 = cross(n, dpdx);
                float det = dot(dpdx, r1);
                float3 grad = sign(det) * (ddx(h) * r1 + ddy(h) * r2);
                float3 b = abs(det) * n - grad;
                float l2 = dot(b, b);
                return l2 > 1e-20 ? b * rsqrt(l2) : n;   // degenerate derivatives: the plain normal, never normalize(0), which is NaN (as Rally/Road)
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
                float mode = fmod(code, 4), clad = fmod(floor(code / 4), 8), wstyle = fmod(floor(code / 32), 4), cover = fmod(floor(code / 128), 8), darkFrame = fmod(floor(code / 1024), 2), xmas = fmod(floor(code / 2048), 8);
                float wear = fmod(floor(code / 16384), 4) / 3, paneV = fmod(floor(code / 65536), 4), use = fmod(floor(code / 1048576), 8);
                float3 baseC = SRGBToLinear(i.color.rgb), trimC = Rgb24(i.p1.y);
                float2 uv = i.uv;
                float dist = distance(i.positionWS, _WorldSpaceCameraPos);
                float near = 1 - saturate((dist - 60) / 160);
                float3 n = SafeNormalize(i.normalWS);
                float3 v = normalize(_WorldSpaceCameraPos - i.positionWS);
                float px = max(length(fwidth(uv)), 1e-4);   // before any branch: derivatives in uniform control flow
                float3 albedo = baseC; float h = 0, gloss = 0;
                float3 lamp = 0;   // lit window (walls only)
                float3 deco = 0;   // Christmas lights in it

                if (mode > 0.5)
                {
                    if (clad > 6.5) cover = 8;   // stave church shingles
                    float f = Covering(cover, uv, px, h);
                    albedo = baseC * lerp(0.95, f, near);
                    gloss = cover > 2.5 && cover < 4.5 ? 0.35 : cover < 0.5 ? 0.15 : 0.05;
                    // Weathering on tile, slate and turf: a mossy, darker cast in patches, more towards the eaves where the water runs.
                    if (cover < 3.5 || cover > 6.5)
                    {
                        float moss = wear * VNoise(uv * 0.6 + 3.1) * (0.6 + 0.4 * saturate(1 - uv.y / 3));
                        albedo *= lerp(float3(1, 1, 1), float3(0.78, 0.86, 0.68), 0.45 * moss);
                    }
                    if (mode < 1.5)
                    {
                        // Fascia along the eaves and verge boards along the free gable ends (vindski), in the trim colour.
                        float over = i.p2.w, uLen = i.p2.z;
                        float edge = over > 0.01 ? Band(uv.y - 0.09, 0.09) : 0;
                        edge = max(edge, i.p2.x > 0.01 ? Band(uv.x - 0.1, 0.1) : 0);
                        edge = max(edge, i.p2.y > 0.01 ? Band(uv.x - (uLen - 0.1), 0.1) : 0);
                        albedo = lerp(albedo * lerp(1, 0.75, Band(uv.y, 0.12) * (over > 0.01 ? 0 : 1)), trimC * 0.95, edge);
                        h *= 1 - edge;
                        // Seen from below: the overhang's underside (the same slope wound the other way), a soffit of narrow boards in the
                        // trim colour, lit from below only.
                        if (dot(n, v) < 0)
                        {
                            n = -n;
                            albedo = trimC * 0.9 * (1 - 0.12 * Band(frac(uv.x / 0.1) - 0.5, 0.06) * near);
                            h = 0; gloss = 0;
                        }
                    }
                }
                else
                {
                    float eaves = i.p1.z, rise = i.p1.w, storey = max(i.p2.x, 0.5), spacing = i.p2.y, len = max(i.p2.z, 0.1), door = i.p2.w;
                    // The ceiling over this point: the eaves, or on a gable end the roof line.
                    float tri = rise > 0 ? rise * (1 - abs(2 * uv.x / len - 1)) : 0;
                    float ceiling = eaves + tri;
                    // Plinth (sokkel): bare concrete up to 0.4 m over the ground level, and all the foundation below it.
                    float plinth = 1 - saturate((uv.y - 0.4) / max(fwidth(uv.y), 1e-4) + 0.5);
                    float ch; float f = Cladding(clad, uv, px, ch);
                    albedo = baseC * lerp(0.97, f, near);
                    h = ch;
                    bool boards = clad < 1.5 || clad > 3.5 && clad < 4.5;
                    // Trim on board houses (white on most): corner boards, a fascia under the eaves, verge boards under the roof line of a
                    // gable, a water board over the plinth.
                    if (boards)
                    {
                        float corner = max(Band(uv.x, 0.13), Band(uv.x - len, 0.13));
                        float fascia = rise > 0 ? 0 : Band(uv.y - (eaves - 0.12), 0.12);
                        float verge = rise > 0 ? Band(ceiling - uv.y - 0.1, 0.1) * step(eaves - 0.3, uv.y) : 0;
                        float water = Band(uv.y - 0.47, 0.07);
                        float t = saturate(corner + fascia + verge + water) * (1 - plinth);
                        albedo = lerp(albedo, trimC, t);
                        h *= 1 - t;
                        albedo *= 1 - 0.3 * Band(uv.y - 0.385, 0.015) * near;   // the drip line under the water board
                    }
                    // A stave church gallery's arcade (window style 3): round-arched openings 0.4 m wide every 0.55 m between the parapet
                    // (half the wall) and 0.2 m under the eaves, dark inside; posts and parapet stay.
                    if (wstyle > 2.5)
                    {
                        float ax = (frac(uv.x / 0.55) - 0.5) * 0.55, top = eaves - 0.2, low = max(eaves * 0.45, 0.6);
                        float archY = top - 0.2 + sqrt(saturate(0.04 - ax * ax));
                        float open = step(abs(ax), 0.2) * step(low, uv.y) * step(uv.y, archY);
                        albedo = lerp(albedo, baseC * 0.12, open * lerp(0.6, 1, near));
                        h *= 1 - open;
                    }
                    // Windows: a row per storey (sill 0.9 m over the floor), columns spaced along the face, centred. A storey under
                    // 2.4 m (World/Facades: ceil((h − 1) / 3) rows on a wall h m tall) shrinks the window, its sill and clearance in
                    // proportion (Facades.Scale). On a gable end the first row above the walls is one window centred under the apex.
                    float win = 0, frameM = 0, bars = 0; float3 glass = 0;
                    float streak = 0, balcM = 0, balcRail = 0;
                    bool shop = use > 0.5 && use < 1.5, office = use > 1.5 && use < 2.5, balconies = use > 2.5 && use < 3.5;
                    if (spacing > 0.5 && len > 1.8)
                    {
                        float3 pl = Panes(wstyle, paneV);
                        float2 ws = WindowSize(wstyle);
                        if (pl.x > 2.5) ws.x = 1.45;
                        if (office) { ws = float2(spacing - 0.02, 1.5); pl = float3(1, 1, 0.5); }   // ribbon: the bays touch
                        float k = min(1, storey / 2.4);   // Facades.Scale
                        ws *= float2(office ? 1 : sqrt(k), k);
                        float count = max(1, floor((len - 0.8) / spacing));
                        float start = (len - (count - 1) * spacing) * 0.5;
                        float col = clamp(round((uv.x - start) / spacing), 0, count - 1);
                        float cx = start + col * spacing;
                        float level = floor((uv.y - 0.4) / storey);
                        float floorY = 0.4 + level * storey;
                        // The gable's triangle (its floor at the top of the walls, Facades.EavesBandM under the eaves): one window under
                        // the apex in the first row there, none higher.
                        bool attic = rise > 0 && floorY > eaves - 0.35;
                        if (attic) { cx = len * 0.5; col = 0; }
                        float cy = floorY + 0.9 * k + ws.y * 0.5;
                        // The window's top must clear the ceiling at both its sides (gable ends: the roof line).
                        float lx = cx - ws.x * 0.5, rx = cx + ws.x * 0.5;
                        float ceilL = eaves + (rise > 0 ? rise * (1 - abs(2 * lx / len - 1)) : 0), ceilR = eaves + (rise > 0 ? rise * (1 - abs(2 * rx / len - 1)) : 0);
                        bool fits = level >= 0 && cy + ws.y * 0.5 + 0.25 * k < min(ceilL, ceilR) && lx > 0.35 && rx < len - 0.35
                                    && (door > -1.5 || cy - ws.y * 0.5 > eaves + 0.15)   // a roof part's gable (−2): only windows above the eaves
                                    && !(attic && floorY > eaves - 0.35 + storey);   // one row under the apex
                        bool clearOfDoor = door < 0 || level > 0.5 || abs(cx - door) > ws.x * 0.5 + 0.9;
                        if (shop && level < 0.5) fits = false;   // the shop window takes the ground storey
                        // Balconies: every other column (the same on every storey, so they stack) from the first floor up, the
                        // slab's edge at the floor and a railing to 1.0 m over it, 0.3 m wider than the window on each side.
                        if (balconies && fits && level > 0.5 && fmod(col + floor(frac(len * 3.17) * 2), 2) < 0.5)
                        {
                            float2 q = float2(uv.x - cx, uv.y - floorY);
                            float half_ = ws.x * 0.5 + 0.3;
                            balcM = Box(q - float2(0, 0.5), float2(half_, 0.5));
                            balcRail = Box(q - float2(0, 0.95), float2(half_, 0.04)) + Box(q - float2(0, 0.0), float2(half_, 0.1));
                        }
                        if (fits && clearOfDoor)
                        {
                            float2 p = float2(uv.x - cx, uv.y - cy);
                            float outer = Box(p, ws * 0.5 + 0.09);           // the trim surround
                            float inner = Box(p, ws * 0.5 - 0.05);           // the glass
                            // Head board over the casing and a sill under it that juts out (a shadow under each), in the trim colour.
                            float headM = Box(p - float2(0, ws.y * 0.5 + 0.14), float2(ws.x * 0.5 + 0.13, 0.05));
                            float sillM = Box(p - float2(0, -ws.y * 0.5 - 0.125), float2(ws.x * 0.5 + 0.15, 0.035));
                            float shade = Box(p - float2(0, ws.y * 0.5 + 0.06), float2(ws.x * 0.5 + 0.13, 0.03)) * (1 - outer)
                                        + Box(p - float2(0, -ws.y * 0.5 - 0.2), float2(ws.x * 0.5 + 0.15, 0.04));
                            if (office || balconies) { headM = 0; sillM = 0; shade = 0; }   // flush windows on modern blocks, no farmhouse boards
                            albedo = lerp(albedo, trimC, saturate(headM + sillM) * near);
                            albedo *= 1 - 0.35 * saturate(shade) * near;
                            h = lerp(h, 0.02, saturate(headM + sillM));
                            win = outer;
                            frameM = outer - inner;
                            // Mullions and transoms (2–6 panes, Panes()), the sash frames a little wider.
                            float2 g = p + ws * 0.5;   // from the glass's lower left corner
                            float mx = pl.x > 1.5 ? Band(g.x - ws.x * (pl.x > 2.5 ? 1.0 / 3 : pl.z), 0.035) : 0;
                            if (pl.x > 2.5) mx = max(mx, Band(g.x - ws.x * 2.0 / 3, 0.035));
                            float my = pl.y > 2.5 ? max(Band(g.y - ws.y / 3, 0.025), Band(g.y - ws.y * 2.0 / 3, 0.025))
                                     : pl.y > 1.5 ? Band(g.y - ws.y * (wstyle > 0.5 && wstyle < 1.5 ? 0.75 : 0.5), 0.03) : 0;
                            bars = saturate(mx + my) * inner;
                            // Glass: dark, with the sky reflected toward grazing angles and a little of a room behind; the reveal throws
                            // a shadow along the top and one side of the glass.
                            float3 r = reflect(-v, n);
                            float fres = pow(1 - saturate(dot(v, n)), 3);
                            float reveal = 1 - 0.5 * saturate(Band(p.y - (ws.y * 0.5 - 0.05), 0.05) + Band(p.x - (-ws.x * 0.5 + 0.05), 0.035));
                            glass = lerp(float3(0.035, 0.04, 0.045) * (0.7 + 0.6 * Hash12(float2(col, level) + floor(i.positionWS.xz))), SampleSH(r) * 0.9, 0.25 + 0.6 * fres) * reveal;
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
                            // Weathering: dirt washed down from the sill in uneven streaks.
                            float below = -(p.y + ws.y * 0.5 + 0.16);   // metres under the sill
                            float L = 0.3 + 0.9 * wear;
                            streak = saturate(1 - below / L) * step(0, below) * step(abs(p.x), ws.x * 0.5 + 0.1)
                                   * smoothstep(0.35, 0.8, VNoise(float2(p.x * 14 + col * 7.3 + level * 3.1, below * 0.7)));
                        }
                    }
                    // The door: 1.0 × 2.1 m on the ground floor, a darker painted or stained leaf in a trim surround with a head board,
                    // two raised panels and a narrow light, a handle; a concrete step in front.
                    float doorM = 0;
                    if (door >= 0)
                    {
                        float2 p = float2(uv.x - door, uv.y - (0.4 + 1.05));
                        float outer = Box(p, float2(0.59, 1.14)), leaf = Box(p, float2(0.5, 1.05));
                        float headD = Box(p - float2(0, 1.19), float2(0.68, 0.05));
                        albedo = lerp(albedo, trimC, saturate(outer - leaf + headD) * near);
                        albedo *= 1 - 0.35 * Box(p - float2(0, 1.11), float2(0.68, 0.03)) * (1 - outer) * near;
                        float hd = frac(len * 7.31);
                        float3 doorC = lerp(baseC * 0.45, float3(0.12, 0.07, 0.04), step(0.5, hd));
                        float panel = Box(p - float2(-0.12, 0.42), float2(0.24, 0.45)) - Box(p - float2(-0.12, 0.42), float2(0.21, 0.42))
                                    + Box(p - float2(-0.12, -0.55), float2(0.24, 0.38)) - Box(p - float2(-0.12, -0.55), float2(0.21, 0.35));
                        float lite = Box(p - float2(0.3, 0.2), float2(0.07, 0.65));
                        float handle = Box(p - float2(0.4, -0.05), float2(0.025, 0.05));
                        float3 leafC = doorC * (1 - 0.35 * panel) * (0.95 + 0.05 * Band(frac(p.y * 2.5) - 0.5, 0.45));
                        leafC = lerp(leafC, float3(0.04, 0.045, 0.05), lite);
                        leafC = lerp(leafC, float3(0.6, 0.6, 0.58), handle);
                        albedo = lerp(albedo, leafC, leaf * near);
                        float step0 = Box(p - float2(0, -1.05 - 0.2), float2(0.7, 0.2));
                        albedo = lerp(albedo, float3(0.42, 0.42, 0.40), step0 * plinth);
                        doorM = leaf;
                    }
                    float3 frameC = darkFrame > 0.5 ? float3(0.025, 0.026, 0.028) : trimC;
                    // A shopfront (use 1): the ground storey's glass from 0.5 m to 0.45 m under the first floor's level in bays
                    // of about 2.4 m between 0.3 m piers, a dark fascia (the sign band) over it; the bays light up after dark.
                    if (shop && spacing > 0.5 && len > 2)
                    {
                        float top = min(storey + 0.4, eaves) - 0.45, bays = max(1, round((len - 0.6) / 2.4)), bw = (len - 0.6) / bays;
                        float bx = (uv.x - 0.3) / bw, bay = floor(bx), fx = (frac(bx) - 0.5) * bw;
                        float pane = step(0.3, uv.x) * step(uv.x, len - 0.3) * step(abs(fx), bw * 0.5 - 0.15) * step(0.5, uv.y) * step(uv.y, top);
                        float doorGap = door >= 0 ? Box(float2(uv.x - door, uv.y - 1.45), float2(0.75, 1.2)) : 0;
                        pane *= 1 - doorGap;
                        float fascia = step(top + 0.05, uv.y) * step(uv.y, top + 0.42) * step(0.15, uv.x) * step(uv.x, len - 0.15);
                        float3 r = reflect(-v, n);
                        float fres = pow(1 - saturate(dot(v, n)), 3);
                        float3 shopGlass = lerp(float3(0.05, 0.05, 0.05) + baseC * 0.05, SampleSH(r) * 0.9, 0.2 + 0.6 * fres);
                        float transom = Band(uv.y - (top - 0.5), 0.03) * pane;
                        win = max(win, pane); glass = lerp(glass, shopGlass, pane); frameM = max(frameM, transom);
                        albedo = lerp(albedo, lerp(float3(0.05, 0.05, 0.055), trimC * 0.35, 0.3), fascia * lerp(0.7, 1, near));
                        h *= 1 - fascia;
                        float lit = step(Hash12(float2(bay * 3.7 + 1.3, round(len * 8.0) * 0.0137)), saturate(_WindowLights * 1.6));
                        lamp = lerp(lamp, float3(1.0, 0.86, 0.66) * 1.6 * (1 - transom), pane * lit);
                    }
                    float3 winC = lerp(glass, frameC, saturate(frameM + bars));
                    albedo = lerp(albedo, winC, win * near);
                    // Balconies (use 3): the railing a darker, slightly see-through panel over the window's foot, the slab's edge and
                    // the top rail concrete grey.
                    if (balcM > 0)
                    {
                        float3 railC = lerp(albedo * 0.55, float3(0.18, 0.19, 0.2), 0.5);
                        albedo = lerp(albedo, railC, balcM * 0.85 * lerp(0.5, 1, near));
                        albedo = lerp(albedo, float3(0.55, 0.55, 0.53), saturate(balcRail) * lerp(0.5, 1, near));
                        lamp *= 1 - 0.6 * balcM; h *= 1 - balcM;
                    }
                    // Far away the windows are a slightly darker wall, so the house keeps its tone without shimmer.
                    albedo *= lerp(1, 0.9, (1 - near) * step(0.5, spacing));
                    albedo = lerp(albedo, float3(0.30, 0.30, 0.29) * (0.9 + 0.2 * VNoise(uv * 3.0)), plinth);
                    h *= 1 - plinth;   // concrete: no board relief on the foundation (it showed the boards on a tall one, Lofoten 2026-12-16)
                    // A tall foundation (a house on a steep site, owner 2026-12-16): from 1 m under the ground level down, coursed natural stone
                    // (gråsteinsmur) in 0.45 m courses of uneven blocks with pale mortar, not a bare grey box.
                    if (uv.y < -0.9)
                    {
                        float sRow = floor(uv.y / 0.45);
                        float sX = uv.x / (0.55 + 0.45 * VNoise(float2(sRow * 1.3, 3.1))) + 3.0 * VNoise(float2(sRow * 0.7, 7.7));
                        float sCol = floor(sX);
                        float2 sF = float2(frac(sX), frac(uv.y / 0.45));
                        float sEdge = min(min(sF.x, 1 - sF.x) * 0.6, min(sF.y, 1 - sF.y) * 0.45);
                        float sMortar = 1 - smoothstep(0.012, 0.035, sEdge);
                        float sTone = 0.27 + 0.2 * VNoise(float2(sCol * 1.7 + 0.5, sRow * 2.3 + 0.5));
                        float3 sStone = float3(sTone, sTone * 0.98, sTone * 0.93) * (0.88 + 0.24 * VNoise(uv * 7.0));
                        sStone = lerp(sStone, float3(0.55, 0.54, 0.5), sMortar);
                        float sMask = plinth * saturate((-0.9 - uv.y) / 0.2);
                        albedo = lerp(albedo, sStone, sMask);
                        h = lerp(h, 0.03 * (1 - sMortar) * (0.7 + 0.3 * VNoise(uv * 4.0)), sMask);
                    }
                    // Weathering (HouseStyles.Weathering): the streaks under the sills, and dirt splashed up the plinth and the lowest
                    // boards; an old house's paint a little duller.
                    float splash = saturate(1 - (uv.y - 0.1) / (0.35 + 0.5 * wear)) * (0.55 + 0.45 * VNoise(uv * float2(2.3, 9.0)));
                    albedo *= (1 - 0.3 * wear * splash) * (1 - 0.22 * wear * streak * (1 - win) * near);
                    albedo = lerp(albedo, dot(albedo, float3(0.3, 0.55, 0.15)) * float3(1.0, 0.98, 0.93), 0.12 * wear * (1 - win));
                    h *= 1 - win;
                    gloss = win * (1 - frameM) * 0.8;
                }

                // Landmarks (World/Buildings.Landmark.cs, plan_20261214_landmarks): 262144 × material on walls and roofs.
                float lmMat = fmod(floor(code / 262144), 4);
                if (lmMat > 0.5 && lmMat < 1.5)
                {
                    // Glass: the sky reflected over a dark interior, mullions in the trim colour every 1.25 × 2.5 m.
                    float3 r = reflect(-v, n);
                    float fres = pow(1 - saturate(dot(v, n)), 3);
                    float3 gl = lerp(float3(0.05, 0.07, 0.08) + baseC * 0.12, SampleSH(r) * 0.95, 0.3 + 0.55 * fres);
                    float mull = saturate(Band(frac(uv.x / 1.25) - 0.5, 0.03) + Band(frac(uv.y / 2.5) - 0.5, 0.025)) * near;
                    albedo = lerp(gl, trimC, mull);
                    gloss = 0.85 * (1 - mull); h = 0;
                }
                else if (lmMat > 1.5 && lmMat < 2.5)
                {
                    // Ribbed metal cladding (The Twist, Holmenkollen's screen): panels 0.4 m wide with a dark seam.
                    albedo *= 1 - 0.28 * Band(frac(uv.x / 0.4) - 0.5, 0.06) * near;
                    gloss = 0.45; h = 0;
                }
                else if (lmMat > 2.5 && mode < 0.5)
                {
                    // A west front's niche grid (Nidarosdomen): pointed niches 1.0 m wide every 1.6 m in rows 3.6 m apart from 3 m up to
                    // 1.5 m under the eaves, empty and dark (the statues are artworks and are not copied).
                    float nx = (frac(uv.x / 1.6) - 0.5) * 1.6, row = floor((uv.y - 3) / 3.6), ny = (uv.y - 3) - row * 3.6;
                    float inRow = step(3, uv.y) * step(uv.y, i.p1.z - 1.5);
                    float arch = 2.4 + 0.5 * sqrt(saturate(1 - nx * nx / 0.25));
                    float niche = step(abs(nx), 0.5) * step(0.2, ny) * step(ny, arch) * inRow;
                    albedo = lerp(albedo, baseC * 0.3, niche * lerp(0.6, 1, near));
                    h *= 1 - niche;
                }

                [branch] if (use > 3.5)
                {
                    // A true branch, so ordinary houses do not pay for it: nothing in here takes a derivative (PxBand), or the compiler would run it for every pixel.
                    // Old masonry: large soft patches that carry across the harbour, and near the car the stones or the bricks.
                    float bay = -i.p2.w, size = i.p2.x, patches = 0.6 * VNoise(uv * 0.23 + 5.3) + 0.4 * VNoise(uv * 0.9);
                    if (size < 0)
                    {
                        // Frosted glass (Ureddplassen): the sky's light comes through it by day; after dark the room behind it glows.
                        albedo = baseC * (0.94 + 0.06 * VNoise(uv * 1.3));
                        lamp = baseC * dot(SampleSH(float3(0, 1, 0)), 0.3333) * 5 + float3(1.0, 0.84, 0.6) * 0.9 * step(0.001, _WindowLights) * (0.8 + 0.2 * patches);
                        h = 0;
                    }
                    else if (bay > 1.5)
                    {
                        float2 ws = float2(abs(i.p1.w), i.p1.z) * 0.5, p = float2((frac(uv.x / bay) - 0.5) * bay, uv.y - ws.y), q = p;
                        if (i.p1.w < 0) q.y += p.y > ws.y - ws.x ? ws.x - sqrt(max(ws.x * ws.x - min(p.x * p.x, ws.x * ws.x), 0)) : 0;   // the arch: the top bent down
                        float inner = PxBox(q, ws, px), bars2 = saturate(PxBand(p.x, 0.04, px) + PxBand(frac(uv.y / 0.95) - 0.5, 0.035, px)) * inner;
                        float3 r = reflect(-v, n);
                        albedo = lerp(baseC * (0.94 + 0.08 * VNoise(uv * 1.7)), trimC, PxBox(q, ws + 0.25, px) - inner);
                        albedo = lerp(albedo, lerp(float3(0.035, 0.04, 0.045), SampleSH(r) * 0.9, 0.25 + 0.6 * pow(1 - saturate(dot(v, n)), 3)), inner);
                        albedo = lerp(albedo, trimC * 0.8, bars2);
                        lamp = float3(1.0, 0.72, 0.42) * step(Hash12(float2(floor(uv.x / bay) * 1.71 + 3, round(i.p1.z * 8) + round(i.p2.z))), _WindowLights) * (inner - bars2);
                        h = 0;
                    }
                    else if (size > 0.05)
                    {
                        float low = size < 0.35 ? 0.13 : 0.25;   // small stones lie in courses
                        float2 g = uv / size * float2(0.75, 1.25), c0 = floor(g); float d1 = 9, d2 = 9; float2 id = 0;
                        [unroll] for (int y = -1; y <= 1; y++) [unroll] for (int x = -1; x <= 1; x++)
                        {
                            float2 c = c0 + float2(x, y); float2 q = c + float2(0.12, 0.5 - low) + float2(0.76, 2 * low) * float2(Hash12(c), Hash12(c + 17.7)) - g; float d = dot(q, q);
                            if (d < d1) { d2 = d1; d1 = d; id = c; } else d2 = min(d2, d);
                        }
                        float k = Fade(px, size * 1.6), joint = (1 - smoothstep(0.06, 0.2 + px / size, sqrt(d2) - sqrt(d1))) * k,   // out to half a stone a pixel, the joints softer first
                               tone = Hash12(id + 3.1);
                        float3 stone = baseC * lerp(1, lerp(float3(0.62, 0.59, 0.57), float3(1.32, 1.25, 1.12), tone), k);
                        float speck = 1 + (size < 0.35 ? 0.5 : 0.35) * (VNoise(uv * float2(1.3, 2.1)) - 0.5) * (1 - k) * Fade(px, 1.2);   // from further off the courses as a grain
                        albedo = lerp(stone * speck * (0.8 + 0.4 * patches), trimC * (0.6 + 0.3 * patches), joint * 0.6);
                        h = (1 - joint) * 0.095 * size * k;
                    }
                    else
                    {
                        float bare = smoothstep(0.6, 0.78, patches), row = floor(uv.y / 0.075), k = Fade(px, 0.075);
                        float2 bf = float2(frac(uv.x / 0.25 + 0.5 * fmod(row, 2)), frac(uv.y / 0.075)) - 0.5;
                        float brick = PxBand(bf.x, 0.46, px / 0.25) * PxBand(bf.y, 0.4, px / 0.075), b = lerp(1, lerp(1.6, 0.85 + 0.25 * Hash12(float2(floor(uv.x / 0.25 + 0.5 * fmod(row, 2)), row)), brick), k);
                        albedo = lerp(baseC * (0.86 + 0.24 * VNoise(uv * 0.5 + 9.1)), trimC * lerp(1, b, near), bare * 0.55);
                        h = brick * 0.006 * k * bare;
                    }
                    gloss = 0;
                }

                n = BumpFromHeight(n, i.positionWS, h * near);
                Light light = GetMainLight(TransformWorldToShadowCoord(i.positionWS));
                float ndl = saturate(dot(n, light.direction));
                float ao = 1;
                #if defined(_SCREEN_SPACE_OCCLUSION)
                ao = GetScreenSpaceAmbientOcclusion(GetNormalizedScreenSpaceUV(i.positionCS)).indirectAmbientOcclusion;   // URP's guarded read: 1 when no SSAO ran (raw texture was black then)
                #endif
                float spec = pow(saturate(dot(n, SafeNormalize(light.direction + v))), 48) * gloss;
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
