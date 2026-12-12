// Road ribbon (Roads/RibbonMesh): asphalt or gravel, the same on WebGPU and WebGL 2 (target 3.5, one SubShader).
// UV0: u = 0..1 across the carriageway (−1 / 2 at the skirts, the shoulders between), v = metres along / 4.
// UV1.x: the carriageway (paved) half width in metres + 16 × a marking code (markings only on two-lane asphalt, half width ≥ 3 m; RoadMarkings.RibbonCode:
// bits 0–1 the centre line by N302 — 0 none, 1 3 m/1 m (≤ 50 km/h), 2 9/3 (60, and short sight at ≥ 70), 3 3/9 — bit 2 the 0.15 m
// lines, else 0.10 m). UV1.y: how far inside a road tunnel (0 outside … 0.9 from 40 m past a portal, as Rally/Tunnel's vertex alpha):
// there the tunnel lamps light the road, not the sun. UV1.y < 0: a junction polygon (below).
// UV2: a junction mouth on the u < 0.5 (x) and u > 0.5 (y) side, as (metres along − its centre) / its half length + 200 × the edge
// line's mode there (0 broken, 1 dashed 2 m / 2 m, 2 solid: N302 §7.1): where the remainder is under 1 the edge line takes the mode,
// and past the carriageway edge the shoulder and skirt are left out where it is under RibbonMesh.MouthKeep (an old mouth's flared
// ribbon is the surface there). Every centre line pattern is centred on every 12 m of v·4 (RibbonMesh.DashShift: way ends).
// Junction polygons (RibbonMesh.Junctions, UV1.y < 0): UV0.x = metres inside the kerb (0 on it, 1 deep inside, −RALLY_SHOULDER_OF(half)
// the shoulder edge), so the kerb line follows the fillets; UV1.x = half + 16 × RoadMarkings.JunctionCode (the line across a side arm: 1 give-way
// triangles, 2 stop line; bit 2 wide lines; bit 3 across the whole width); UV2 = (metres before the main road's edge line, metres
// along it from the side road's centre line toward its approach lane) for the give-way line, the stop line and the centre line up to them.
// Style bits over the marking code (RoadMarkings.PlainBit / SettsBit, ribbons and junction polygons alike): code ≥ 16 a plain surface (a pedestrian
// street, a car park: no lines, no wheel tracks, oil line or patches), ≥ 32 setts / paving stones (a running-bond paver pattern in world XZ).
// Detail: _Detail / _DetailNormals, a 2-slice Texture2DArray from Editor/RoadTextures (0 asphalt aggregate, 1 gravel),
// alpha = height; sampled in world XZ (no stretch along bends or seams between runs), twice at two scales and angles
// so the tile does not repeat, normal detail fading out with distance (no shimmer). Everything at road scale is
// procedural, in metres across (from the centre line) and along:
//   _Gravel 0  asphalt: darker rubbered wheel tracks, oil line between them, patches of newer asphalt with sealed seams,
//              colour drift along the road, a ragged, ravelled edge onto a gravel shoulder; Norwegian markings on two-lane
//              roads (dashed yellow centre, white edges), worn by traffic.
//   _Gravel 1  gravel: two packed, darker ruts (a few centimetres deep, shaded through a derivative bump) with the odd
//              pothole, a lighter, stonier crown between them and at the edges, loose grit fading into the verge,
//              colour drifting between grey and ochre along the road.
// The outer 0.45 m of the shoulder is clipped by noise, so the road edge breaks up into the terrain verge under it
// (the carve meets the ribbon edge, RoadConstants.CarveLift). Skirts (beyond the shoulder) take an earth colour.
Shader "Rally/Road"
{
    Properties
    {
        _Gravel ("Gravel 0/1", Float) = 0
        _Tint ("Tint", Color) = (1, 1, 1, 1)
        _Detail ("Detail albedo (array: asphalt, gravel), alpha = height", 2DArray) = "" {}
        _DetailNormals ("Detail normals (array)", 2DArray) = "" {}
    }
    HLSLINCLUDE
    #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
    CBUFFER_START(UnityPerMaterial)
    float4 _Tint;
    float _Gravel;
    CBUFFER_END
    struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; float2 uv : TEXCOORD0; float2 uv1 : TEXCOORD1; float2 uv2 : TEXCOORD2; float2 uv3 : TEXCOORD3; };
    struct Varyings { float4 positionCS : SV_POSITION; float3 positionWS : TEXCOORD0; float3 normalWS : TEXCOORD1; float2 uv : TEXCOORD2; float halfW : TEXCOORD3; float inside : TEXCOORD4; float2 mouth : TEXCOORD5; float2 mark : TEXCOORD6; float cover : TEXCOORD7; };
    // RibbonMesh.LayerStep: the depth bias of one layer (UV3.x), in normalised device depth.
    #define RALLY_LAYER_STEP 2.5e-7
    Varyings Vert(Attributes v)
    {
        Varyings o;
        o.positionWS = TransformObjectToWorld(v.positionOS.xyz);
        o.positionCS = TransformWorldToHClip(o.positionWS);
        // Two roads lying on each other (a dual carriageway, a slip road, an old mouth): the higher layer wins by a depth bias, positions
        // unchanged (RibbonMesh.AssignLayers), so nothing flickers and the seams stay closed.
        #if UNITY_REVERSED_Z
        o.positionCS.z += v.uv3.x * RALLY_LAYER_STEP * o.positionCS.w;
        #else
        o.positionCS.z -= v.uv3.x * RALLY_LAYER_STEP * o.positionCS.w;
        #endif
        o.cover = v.uv3.y;   // metres inside another carriageway (RibbonMesh.CoverDepth); junction polygons and old builds 0
        if (v.uv1.y < 0) o.cover = -1;
        o.normalWS = TransformObjectToWorldNormal(v.normalOS);
        // UV1.x = half + 16 × code (each triangle has one code: RibbonMesh writes a station twice where it changes).
        float code = floor(v.uv1.x / 16 + 1e-4);
        o.uv = v.uv; o.halfW = max(v.uv1.x - 16 * code, 1); o.mouth = v.uv2;
        o.inside = v.uv1.y < 0 ? 0 : saturate(v.uv1.y / 0.9);
        o.mark = float2(code, v.uv1.y < 0 ? 1 : 0);
        return o;
    }
    float Hash12(float2 p) { float3 p3 = frac(p.xyx * 0.1031); p3 += dot(p3, p3.yzx + 33.33); return frac((p3.x + p3.y) * p3.z); }
    float VNoise(float2 p)
    {
        float2 c = floor(p), f = frac(p), u = f * f * (3 - 2 * f);
        return lerp(lerp(Hash12(c), Hash12(c + float2(1, 0)), u.x), lerp(Hash12(c + float2(0, 1)), Hash12(c + 1), u.x), u.y);
    }
    // The gravel shoulder beyond the carriageway and the edge line's inset, by the carriageway half width (RoadConstants.ShoulderOf,
    // RoadConstants.EdgeInset: keep them in step). A road is two-lane from a half width of 3 m (paved 6 m, RoadConstants.TwoLaneMin).
    float RALLY_SHOULDER_OF(float halfW) { return clamp(0.25 + 0.25 * halfW, 0.75, 1.5); }
    float EdgeInsetOf(float halfW) { return clamp(0.5 * halfW - 1.25, 0.3, 0.75); }
    bool TwoLane(float halfW) { return halfW >= 2.999; }
    bool Junction(Varyings i) { return i.mark.y > 0.5; }
    // Metres from the centre line (a junction polygon: half width − metres inside the kerb, so every road-scale rule follows its kerb).
    float AcrossOf(Varyings i) { return Junction(i) ? i.halfW - i.uv.x : (i.uv.x - 0.5) * 2 * i.halfW; }
    // The mouth on this side: (S − centre) / half length, and its edge line mode (UV2 = that + 200 × mode).
    float MouthAt(Varyings i, out float mode) { float m = i.uv.x < 0.5 ? i.mouth.x : i.mouth.y; mode = round(m / 200); return m - 200 * mode; }
    // In a junction mouth on this side (another surface is there past the carriageway edge): 1, else 0. Past the edge (e metres) the
    // mouth narrows like the side road's kerb fillet (RibbonMesh.MouthKeep), so the shoulder left out is always under an old mouth's flare.
    // Mode 3 and up (RibbonMesh.EdgeOnlyMode): only the edge line takes the mouth, the shoulder stays.
    float InMouth(Varyings i, float e) { if (Junction(i)) return 0; float mode; float m = MouthAt(i, mode); return mode > 2.5 ? 0 : step(abs(m), 1 - 0.36 * sqrt(clamp(e, 0, 1.6))); }
    // The ragged outer edge of the shoulder: 1 = keep. Skirts (|across| past the shoulder) are kept; in a mouth nothing past
    // the carriageway edge is.
    float EdgeKeep(Varyings i)
    {
        float across = abs(AcrossOf(i)), outer = i.halfW + RALLY_SHOULDER_OF(i.halfW);
        if (across > i.halfW && InMouth(i, across - i.halfW) > 0.5) return -1;
        // A shoulder lying on another road's carriageway (UV3.y = metres inside it, RibbonMesh.CoverDepth): that road's surface is there.
        if (!Junction(i) && across > i.halfW + 0.02 && i.cover > 0) return -1;
        if (across > outer + 0.01) return 1;
        float ragged = VNoise(i.positionWS.xz * 2.3) * 0.65 + VNoise(i.positionWS.xz * 7.1) * 0.35;
        return ragged - saturate((across - (outer - 0.45)) / 0.45) + 0.02;
    }
    half4 DepthFrag(Varyings i) : SV_Target { clip(EdgeKeep(i)); return 0; }
    ENDHLSL

    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "AlphaTest+10" }
        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            Offset -1, -1   // the terrain meets the ribbon edge a few centimetres under it: no depth fighting far away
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
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "AdditionalLights.hlsl"

            TEXTURE2D_ARRAY(_Detail); SAMPLER(sampler_Detail);
            TEXTURE2D_ARRAY(_DetailNormals); SAMPLER(sampler_DetailNormals);

            // Anti-aliased band: 1 where |x| < w, fading over one pixel.
            float Band(float x, float w) { float fw = max(fwidth(x), 1e-4); return saturate((w - abs(x)) / fw + 0.5); }
            // Soft band for road-scale features (ruts, ridge): 1 inside w, smooth to 0 over soft.
            float Soft(float x, float w, float soft) { return 1 - smoothstep(w, w + soft, abs(x)); }

            // Detail sample at two scales / angles (no visible repeat), alpha = height. xy of n = slope in world x / z.
            void Detail(float2 wxz, float slice, float tile, out float4 albedo, out float2 slope)
            {
                float2 uv1 = wxz / tile;
                float2 uv2 = float2(wxz.x * 0.8 - wxz.y * 0.6, wxz.x * 0.6 + wxz.y * 0.8) / (tile * 2.3) + 0.37;
                float mixw = 0.3 + 0.4 * VNoise(wxz * 0.31);
                albedo = lerp(SAMPLE_TEXTURE2D_ARRAY(_Detail, sampler_Detail, uv1, slice), SAMPLE_TEXTURE2D_ARRAY(_Detail, sampler_Detail, uv2, slice), mixw);
                float3 n1 = UnpackNormal(SAMPLE_TEXTURE2D_ARRAY(_DetailNormals, sampler_DetailNormals, uv1, slice));
                float3 n2 = UnpackNormal(SAMPLE_TEXTURE2D_ARRAY(_DetailNormals, sampler_DetailNormals, uv2, slice));
                // The second sample is rotated by (0.8, 0.6): turn its slope back into world x / z.
                float2 s2 = float2(n2.x * 0.8 + n2.y * 0.6, -n2.x * 0.6 + n2.y * 0.8);
                slope = lerp(n1.xy, s2, mixw);
            }

            // Bump from a procedural height h (metres) by screen derivatives (Mikkelsen's surface gradient).
            float3 BumpFromHeight(float3 n, float3 pos, float h)
            {
                float3 dpdx = ddx(pos), dpdy = ddy(pos);
                float3 r1 = cross(dpdy, n), r2 = cross(n, dpdx);
                float det = dot(dpdx, r1);
                float3 grad = sign(det) * (ddx(h) * r1 + ddy(h) * r2);
                float3 b = abs(det) * n - grad;
                float l2 = dot(b, b);
                return l2 > 1e-20 ? b * rsqrt(l2) : n;                 // degenerate or NaN derivatives (D3D/ANGLE): keep the plain normal
            }

            half4 Frag(Varyings i) : SV_Target
            {
                // The ragged edge is clipped at the end: the derivatives below (fwidth, BumpFromHeight) need every pixel of the 2×2
                // quad alive. Clipped first, WebGL 2 (GLSL ES) left them undefined at the edge: Inf / NaN pixels that bloom spread
                // into white blobs over the road once the light-loop variant changed the compiled code (browser check 2026-12-09).
                float keep = EdgeKeep(i);
                float2 wxz = i.positionWS.xz;
                bool jn = Junction(i);
                // Style bits over the marking code (RoadMarkings.PlainBit 16, SettsBit 32); the lines read the code below 16.
                float styleCode = i.mark.x;
                bool setts = styleCode > 31.5;
                bool plain = fmod(styleCode, 32) > 15.5;
                float markCode = fmod(styleCode, 16);
                float across = AcrossOf(i);                            // metres from the centre line
                float side = abs(across);
                float along = i.uv.y * 4;                              // metres along
                float dist = distance(i.positionWS, _WorldSpaceCameraPos);
                float near = 1 - saturate((dist - 25) / 90);           // normal detail and small features fade out
                bool gravel = _Gravel > 0.5;
                float outer = i.halfW + RALLY_SHOULDER_OF(i.halfW);
                float lane = TwoLane(i.halfW) ? i.halfW * 0.5 : 0;           // two lanes: tracks either side of the centre line
                float trackX = jn ? 9 : abs(side - lane) - 0.85;        // 0 on a wheel track of a lane (none across a junction)
                float drift = VNoise(wxz * 0.021 + 3.1) * 0.6 + VNoise(float2(along * 0.07, side > 0 ? 1 : 5)) * 0.4;   // along the road
                float3 n = normalize(i.normalWS);

                float4 tex; float2 slope;
                Detail(wxz, gravel ? 1 : 0, gravel ? 3.0 : 2.0, tex, slope);
                float3 albedo = tex.rgb;
                float strength;
                float macroH = 0;                                       // metres, for the derivative bump

                if (gravel)
                {
                    // Ruts: packed, darker, fewer loose stones, a few cm deep; potholes now and then in them.
                    float rut = Soft(trackX, 0.18, 0.28);
                    float ridge = Soft(side - lane, 0.25, 0.3) * (1 - rut);
                    float edgeZone = smoothstep(i.halfW - 0.6, i.halfW + 0.2, side);
                    float3 packedC = float3(0.36, 0.32, 0.26) * (0.9 + 0.2 * VNoise(wxz * 1.7));
                    albedo = lerp(albedo, packedC, rut * 0.55);
                    albedo *= lerp(1, 1.12, ridge) * lerp(1, 1.08, edgeZone * (1 - rut));   // loose, dry, lighter crown and edges
                    float2 cell = float2(floor(along / 3.5), across > 0 ? 1 : 0);
                    float hole = !jn && Hash12(cell + 7.3) > 0.82 ? 1 - saturate(distance(float2(frac(along / 3.5) * 3.5 - 1.75, trackX), 0) / (0.18 + 0.15 * Hash12(cell))) : 0;
                    albedo *= 1 - 0.35 * saturate(hole * 3);
                    macroH = -0.04 * rut - 0.06 * saturate(hole * 2) + 0.015 * ridge;
                    // Colour drift: grey crushed rock ↔ ochre local gravel, darker damp patches.
                    albedo *= lerp(float3(0.96, 0.98, 1.02), float3(1.08, 1.0, 0.86), drift);
                    albedo *= 1 - 0.14 * smoothstep(0.62, 0.8, VNoise(wxz * 0.23 + 11));
                    // Verge: dust and grass creeping onto the shoulder.
                    float verge = smoothstep(i.halfW + 0.3, outer, side) * (0.5 + 0.5 * VNoise(wxz * 1.3));
                    albedo = lerp(albedo, float3(0.30, 0.31, 0.19) * (0.8 + 0.4 * VNoise(wxz * 3.7)), verge * 0.7);
                    strength = lerp(1.0, 0.45, rut) * lerp(1, 1.3, ridge);
                }
                else
                {
                    // Asphalt to a ragged edge ±0.12 m about the carriageway edge (the carriageway is the paved width: RoadWidths), gravel
                    // shoulder beyond.
                    float edgeA = i.halfW - 0.125 + 0.25 * VNoise(float2(along * 0.9, across > 0 ? 2 : 8));
                    float onAsphalt = 1 - smoothstep(edgeA - 0.03, edgeA + 0.03, side);
                    // Ravelling near the edge: aggregate lost in spots, darker binder holes.
                    // (none in a mouth: the surface goes on past the edge there)
                    float ravel = smoothstep(edgeA - 0.6, edgeA, side) * smoothstep(0.55, 0.75, VNoise(wxz * 3.3)) * (1 - InMouth(i, 0));
                    float track = plain ? 0 : Soft(trackX, 0.22, 0.25);
                    float oil = jn || plain ? 0 : Soft(side - lane, 0.3, 0.3) * (TwoLane(i.halfW) ? 1 : 0.6);
                    albedo *= lerp(1, 0.74, track) * lerp(1, 0.9, oil);       // rubber in the tracks, a drip line between
                    albedo *= lerp(float3(0.95, 0.97, 1.0), float3(1.06, 1.03, 0.98), drift) * (0.92 + 0.16 * VNoise(wxz * 0.5));
                    // Patches of newer, darker asphalt with a black sealed seam, every ~19 m with odds 0.4.
                    float pc = floor(along / 19);
                    float ph = Hash12(float2(pc, round(i.halfW)));
                    float p0 = frac(ph * 7.1) * 12, plen = 2 + frac(ph * 13.7) * 6;
                    float pa = along - pc * 19 - p0;
                    float pside = frac(ph * 3.3) > 0.5 ? 1 : -1;
                    float pacross = across * pside;
                    float pw = lerp(0.6, i.halfW, frac(ph * 5.9));
                    float lo = lane - pw * 0.5 - 0.6, hi = lane + pw * 0.5 + 0.6;
                    float pd = min(min(pa, plen - pa), min(pacross - lo, hi - pacross));   // metres inside the patch
                    float inPatch = ph < 0.4 && !jn && !plain ? step(0, pd) : 0;
                    albedo *= lerp(1, 0.8, inPatch);
                    albedo = lerp(albedo, float3(0.035, 0.035, 0.038), Band(pd, 0.05) * inPatch * 0.8 * near);   // sealed seam
                    albedo = lerp(albedo, albedo * 0.55, ravel);
                    macroH = -0.006 * ravel - 0.003 * track;
                    // Setts / paving stones: 0.20 × 0.10 m in running bond, each stone its own shade of grey granite, dark sand joints that fade
                    // into the mean colour with distance (no moiré). Worked out for every pixel (fwidth must not sit in a branch), used where set.
                    float2 sg = wxz / float2(0.2, 0.1);
                    sg.x += 0.5 * floor(sg.y);
                    float2 sid = floor(sg), sfr = frac(sg);
                    float sEdge = min(min(sfr.x, 1 - sfr.x) * 0.2, min(sfr.y, 1 - sfr.y) * 0.1);   // metres to the stone's edge
                    float sJoint = lerp(0.12, saturate((0.009 - sEdge) / max(fwidth(sEdge), 1e-4) + 0.5), near);
                    if (setts)
                    {
                        float3 stone = lerp(float3(0.36, 0.35, 0.34), float3(0.56, 0.54, 0.51), Hash12(sid + 17.0)) * (0.92 + 0.16 * VNoise(wxz * 0.37));
                        stone = lerp(stone, stone * tex.rgb / max(dot(tex.rgb, 0.333), 0.05), 0.5);
                        albedo = lerp(stone, float3(0.17, 0.16, 0.15), sJoint);
                        macroH = -0.005 * sJoint;
                    }
                    if (!plain && (TwoLane(i.halfW) || jn && fmod(markCode, 4) > 0.5))   // markings on two-lane asphalt; a junction's give-way / stop line also on one lane
                    {
                        float wear = saturate(0.35 + 0.9 * VNoise(wxz * 4.1)) * lerp(1, 0.55, track);   // traffic wears the paint
                        float fade = (1 - saturate(dist / 250)) * wear;
                        float code = markCode;
                        float w = fmod(code, 8) >= 3.5 ? 0.075 : 0.05;   // 0.15 m lines at >= 60 km/h, else 0.10 m (N302 §3.1)
                        float edgeLine = Band(side - (i.halfW - EdgeInsetOf(i.halfW)), w) * (TwoLane(i.halfW) ? 1 : 0);   // a junction polygon's follows its kerb (and the fillets)
                        float centre = 0, white = 0;
                        if (!jn)
                        {
                            // N302 centre lines, each centred on every 12 m of the along coordinate (a way end): 3/1, 9/3, 3/9.
                            float pat = fmod(code, 4);
                            float dash = pat < 0.5 ? 0 : pat < 1.5 ? step(frac((along + 1.5) / 4), 0.75) : pat < 2.5 ? step(frac((along + 4.5) / 12), 0.75) : step(frac((along + 1.5) / 12), 0.25);
                            centre = Band(across, w) * dash;
                            // Across a mouth: broken, dashed 2 m / 2 m (a give-way junction) or solid (a private access).
                            float mode; float m = MouthAt(i, mode);
                            if (mode > 2.5) mode -= 3;   // RibbonMesh.EdgeOnlyMode
                            if (abs(m) < 1) edgeLine *= mode < 0.5 ? 0 : mode < 1.5 ? step(frac(along / 4), 0.5) : 1;
                        }
                        else
                        {
                            // The side arm's give-way line (white triangles 0.5 m wide, 0.5 m apart, 0.6 m long, their base 1 m before the
                            // main road's edge line, tips toward the driver) or stop line (0.5 m), over the approach lane (the whole width on a
                            // one-way entry) and 0.5 m clear of the kerb; the centre line from 0.6 m behind them to the cut.
                            float g = i.mouth.x, x = i.mouth.y, kind = fmod(code, 4);
                            bool full = code >= 7.5;
                            float lateral = (full ? 1 : saturate((x - 0.1) / max(fwidth(x), 1e-4) + 0.5)) * saturate((i.uv.x - 0.5) / max(fwidth(i.uv.x), 1e-4) + 0.5);
                            float gl = g - 1.0;
                            float tri = Band(frac(x) - 0.5, 0.25 * saturate(1 - gl / 0.6)) * Band(gl - 0.3, 0.3);
                            float stopL = Band(g - 1.25, 0.25);
                            white = (kind > 0.5 && kind < 1.5 ? tri : kind > 1.5 && kind < 2.5 ? stopL : 0) * lateral;
                            float from = kind < 1.5 ? 1.0 + 0.6 + 0.6 : 1.0 + 0.5 + 0.6;
                            centre = kind > 0.5 && !full ? Band(x, w) * step(from, g) : 0;
                        }
                        albedo = lerp(albedo, float3(0.80, 0.62, 0.12), centre * fade);
                        albedo = lerp(albedo, float3(0.78, 0.78, 0.76), saturate(edgeLine + white) * fade);
                    }
                    // Gravel shoulder beyond the asphalt: the gravel slice, dusty, grass toward the verge.
                    float4 g; float2 gs;
                    Detail(wxz, 1, 3.0, g, gs);
                    float verge = smoothstep(edgeA + 0.3, outer, side) * (0.5 + 0.5 * VNoise(wxz * 1.3));
                    float3 shoulderC = lerp(g.rgb * 0.92, float3(0.30, 0.31, 0.19) * (0.8 + 0.4 * VNoise(wxz * 3.7)), verge * 0.7);
                    albedo = lerp(shoulderC, albedo, onAsphalt);
                    slope = lerp(gs, slope, onAsphalt);
                    strength = lerp(1.0, lerp(0.7, 0.45, track), onAsphalt);
                }
                // Skirts: the embankment face hanging under the shoulder, earth-coloured.
                float skirt = step(outer + 0.01, side);
                albedo = lerp(albedo, float3(0.25, 0.23, 0.17), skirt);
                albedo *= _Tint.rgb;

                // Normals: micro detail from the array, road-scale bumps by derivatives, both fading with distance.
                n = normalize(n + float3(slope.x, 0, slope.y) * strength * near);
                n = BumpFromHeight(n, i.positionWS, macroH * saturate(1 - dist / 70));

                Light light = GetMainLight(TransformWorldToShadowCoord(i.positionWS));
                float ndl = saturate(dot(n, light.direction));
                float ao = 1;
                #if defined(_SCREEN_SPACE_OCCLUSION)
                ao = GetScreenSpaceAmbientOcclusion(GetNormalizedScreenSpaceUV(i.positionCS)).indirectAmbientOcclusion;   // URP's guarded read: 1 when no SSAO ran (raw texture was black then)
                #endif
                ao *= lerp(0.75, 1, saturate(tex.a * 1.6));               // crevices between the stones
                float3 color = albedo * (light.color * ndl * light.shadowAttenuation + SampleSH(n) * ao + RallyAdditionalLights(i.positionWS, n, i.positionCS));
                color = lerp(color, albedo * float3(0.70, 0.66, 0.58) * ao, i.inside);   // Rally/Tunnel _TunnelLight
                color = MixFog(color, ComputeFogFactor(TransformWorldToHClip(i.positionWS).z));
                clip(keep);
                return half4(color, 1);
            }
            ENDHLSL
        }
        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ZWrite On ColorMask R
            Offset -1, -1
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment DepthFrag
            ENDHLSL
        }
    }
}
