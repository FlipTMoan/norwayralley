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
// Wear (tasks/plan_20261212_roadlook.md): each 40 m of a way has its own age (a hash of the stretch): old asphalt is greyer, with
//   crack lines (by the wheel tracks, along the centre joint, across), some sealed with black bitumen, crazing in old tracks.
// Stones: the gravel shoulder and gravel roads show single stones near the camera (Voronoi cells, ~7 cm, each its own rock colour).
// Winter and weather (globals from GameController.RoadsideWinter): _RoadWinter = the road's snow window by height (RallyRoadCover,
//   the grip's WinterRoads model) and w = 1 on the oceanic coast; _RoadWeather = (rain wetness, fresh snow, thaw). Packed snow on
//   the carriageway (darker, polished wheel tracks; on gravel two darker tyre tracks), ice (a glaze, frost in patches) where the road
//   is icy, a snow fringe at the edges, white shoulders and skirts as the ground beside them (slush in a thaw), markings under the
//   snow; wet asphalt (rain, meltwater, ice) darker with a Fresnel sky reflection and a sun glint, drying in patches (tracks first).
//   Style bit 64 (RoadMarkings.UnmarkedBit: residential and service streets): no centre or edge lines. Bits 128 / 256: the winter
//   maintenance class (R610 §9.3): main roads salted bare (DkA) or with bare wheel tracks (DkB), smaller and gravel roads packed (DkD).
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
    #include "TerrainGround.hlsl"   // RallyEdgeShift: the road follows the ground's blend into the far terrain at the edge of the streamed world
    CBUFFER_START(UnityPerMaterial)
    float4 _Tint;
    float _Gravel;
    CBUFFER_END
    // The mesh's packed vertex, 32 bytes (Roads/RoadVertex.cs is the C# twin: change both together).
    struct Packed { float3 positionOS : POSITION; float along : TEXCOORD0; float2 nxz : TEXCOORD1; float2 acrossHalf : TEXCOORD2; float4 rest : TEXCOORD3; };
    struct Attributes { float3 positionOS; float3 normalOS; float2 uv, uv1, uv2, uv3; };   // the plain values, as the head of this file has them
    float2 Metres2(float2 v) { float2 k = v - 32768, a = abs(k); return sign(k) * lerp(16 + (a - 16384) / 64, a / 1024, step(a, 16384)); }
    float2 Mouth2(float2 v)
    {
        float2 mode = floor(v / 8192), k = v - 8192 * mode - 4096, a = abs(k);
        return sign(k) * lerp(1.25 + (a - 2560) / 10, a / 2048, step(a, 2560)) + 200 * mode;
    }
    Attributes RoadVertex(Packed p)
    {
        Attributes v;
        float2 ah = round(p.acrossHalf * 65535); float4 r = round(p.rest * 65535);
        v.positionOS = p.positionOS;
        v.normalOS = float3(p.nxz.x, sqrt(max(1 - dot(p.nxz, p.nxz), 0)), p.nxz.y);
        v.uv = float2(Metres2(ah.xx).x, p.along);
        float lightLow = floor(ah.y / 16384), lightHigh = floor(r.z / 2048), light = lightLow + 4 * lightHigh;
        bool junction = light > 126.5;
        v.uv1 = float2((ah.y - 16384 * lightLow) / 512 + 16 * (r.z - 2048 * lightHigh), junction ? -1 : light * (0.9 / 126));
        v.uv2 = junction ? Metres2(r.xy) : Mouth2(r.xy);
        float cover = floor(r.w / 256);
        v.uv3 = float2(r.w - 256 * cover, cover > 200.5 ? cover - 200 : (cover - 100) / 50);
        return v;
    }
    struct Varyings { float4 positionCS : SV_POSITION; float3 positionWS : TEXCOORD0; float3 normalWS : TEXCOORD1; float2 uv : TEXCOORD2; float halfW : TEXCOORD3; float inside : TEXCOORD4; float2 mouth : TEXCOORD5; float2 mark : TEXCOORD6; float cover : TEXCOORD7; };
    // RibbonMesh.LayerStep: the depth bias of one layer (UV3.x), in normalised device depth.
    #define RALLY_LAYER_STEP 2.5e-7
    Varyings Vert(Packed p)
    {
        Attributes v = RoadVertex(p);
        Varyings o;
        o.positionWS = TransformObjectToWorld(v.positionOS);
        o.positionWS.y = RallyEdgeRoad(o.positionWS.xz, o.positionWS.y);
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
    // In a road tunnel the surface is one from wall to wall: no gravel, no ragged edge, no skirt (owner 2026-12-24).
    bool InTube(Varyings i) { return i.inside > 0.002; }
    // On a paved bridge deck (RoadMarkings.DeckBit; ribbons and the surfaces of junctions on it): asphalt from railing to railing.
    bool OnDeck(Varyings i) { return fmod(round(i.mark.x), 2048) > 1023.5; }
    // The ragged outer edge of the shoulder: 1 = keep. Skirts (|across| past the shoulder) are kept; in a mouth nothing past
    // the carriageway edge is.
    float _RoadRim;   // GameController.RoadGrit: 1 = the edge whole everywhere, the coarse ground lies far under it; 0 = ragged: the fine ground is carved up to the edge
    float EdgeKeep(Varyings i)
    {
        float across = abs(AcrossOf(i)), outer = i.halfW + RALLY_SHOULDER_OF(i.halfW);
        // On a deck the asphalt goes out to the railing, no ragged edge over the slab; also in a mouth and on another road's carriageway: that road's asphalt ends at this road's edge,
        // and the bare slab showed between them (Nylandsveien, 59.91235, 10.75838).
        if (OnDeck(i)) return 1;
        if (across > i.halfW && InMouth(i, across - i.halfW) > 0.5) return -1;
        bool kerbed = fmod(round(i.mark.x), 1024) > 511.5 && fmod(round(i.mark.x), 32) < 15.5;   // RoadMarkings.KerbBit: the pavement ends straight
        // A shoulder lying on another road's carriageway (UV3.y = metres inside it, RibbonMesh.CoverDepth): that road's surface is there.
        if (!Junction(i) && across > i.halfW + 0.02 && i.cover > 0) return -1;
        if (across > outer + 0.01 || kerbed || InTube(i)) return 1;
        float ragged = VNoise(i.positionWS.xz * 2.3) * 0.65 + VNoise(i.positionWS.xz * 7.1) * 0.35;
        return ragged - saturate((across - (outer - 0.45)) / 0.45) * (1 - max(_RoadRim, saturate(distance(i.positionWS, _WorldSpaceCameraPos) / 50 - 1))) + 0.02;   // whole over coarse ground (_RoadRim), and past 100 m (the coarse ground again): no gap to the skirt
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
            #include "SnowSeason.hlsl"
            #include "SnowDrift.hlsl"
            #include "SkyClouds.hlsl"
            #include "AtmosphereCommon.hlsl"
            #define RALLY_SOFT_TOPS   // a puddle is a few metres from the eye: rounded tree tops, not 4 m steps
            #include "SkyMirror.hlsl"

            float4 _RoadLook;      // GameController.RoadsideWinter: x 1 = the look of 2026-12-26 (roughness, sun highlight, sky and land in the wet), 0 the plain one (&roadlook=0); y 1 = the land, the clouds, the lamps and the rings in the wet (PCs; off with QUALITY's water reflection)
            float4 _RoadGrit;      // GameController.RoadGrit (Core/RoadGrit): x how much sand the winter left 0..1 (0 before the spring), y how dirty the snow is by the days since a snowfall, z 1 = on (&sand=0 off)
            float4 _RoadWater;     // x how full the puddles are 0..1 (Core/RoadWater.Fill), y rain falling on them 0..1 (the rings), z ice on them 0..1
            float4 _RoadWinter;    // RoadsideWinter.RoadShaderParams: the road's snow window (x + y·h capped at z), w = 1 on the oceanic coast
            float _RoadDebug;      // the link's &roaddbg=N (GameController.RoadsideWinter): 1 no stones, 2 no wear / cracks, 3 no winter / wet, 4 show onCarriage (R), junction (G), wheel track (B), 5 show the code / 512 (R), half width / 8 (G), frac(along / 40) (B), 6 ignore the winter bits, 7 show frac(u·4), frac(half·4), lane / 4, 8 albedo only, 9 no stones and no crazing, 10 _Gravel / plain / setts, 11 the detail texture, 12 frac(world xz / 2)
            float4 _RoadWeather;   // x rain wetness, y fresh snow, z thaw, w 1 south of 65° N (DkA / DkB roads salted) (GameController.RoadsideWinter)
            float RallyRoadCover(float h) { return smoothstep(0, 1, min(_RoadWinter.x + _RoadWinter.y * max(h, 0), _RoadWinter.z)); }

            // Voronoi in cells: distance to the nearest and second-nearest point and the nearest cell's id (stones, crazing).
            void Voronoi(float2 p, out float f1, out float f2, out float2 id)
            {
                float2 c = floor(p), f = frac(p);
                f1 = 8; f2 = 8; id = c;
                [unroll] for (int y = -1; y <= 1; y++)
                    [unroll] for (int x = -1; x <= 1; x++)
                    {
                        float2 g = float2(x, y), cell = c + g;
                        float2 r = g + float2(Hash12(cell), Hash12(cell + 17.7)) * 0.8 + 0.1 - f;
                        float d = dot(r, r);
                        if (d < f1) { f2 = f1; f1 = d; id = cell; } else if (d < f2) f2 = d;
                    }
                f1 = sqrt(f1); f2 = sqrt(f2);
            }

            // Loose stones ~7 cm (and a few bigger) over a gravel colour: the colour and a dome height (m) for the bump; `amount` fades them.
            float3 Stones(float2 wxz, float3 fines, float amount, inout float h)
            {
                float f1, f2; float2 id;
                Voronoi(wxz / 0.06, f1, f2, id);
                float inside = smoothstep(0.03, 0.3, f2 - f1);
                float k = Hash12(id + 3.7);
                float3 rock = k < 0.35 ? float3(0.40, 0.39, 0.38) : k < 0.55 ? float3(0.24, 0.24, 0.25) : k < 0.75 ? float3(0.46, 0.38, 0.29) : float3(0.58, 0.56, 0.52);
                rock *= 0.85 + 0.3 * Hash12(id + 9.1);
                float3 c = lerp(fines * 0.85, lerp(fines, rock, 0.5), inside);
                h += 0.01 * inside * saturate(1 - f1 * 1.3) * amount;
                return lerp(fines, c, amount);
            }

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

            // The sun's highlight on a rough surface (GGX, height-correlated Smith, Schlick; F0 0.04, water 0.02), per unit of light.color as the
            // Lambert term is (URP leaves out 1/π). Old asphalt at a roughness of 0.8 comes out near the CIE's road tables: ~2 × the mean
            // towards a high sun, and the well-known glare towards a low one.
            float SunSpec(float3 n, float3 V, float3 L, float rough, float f0)
            {
                float3 h = SafeNormalize(L + V);
                float a = rough * rough, a2 = a * a;
                float nl = saturate(dot(n, L)), nv = max(dot(n, V), 0.01), nh = saturate(dot(n, h)), vh = saturate(dot(V, h));
                float d = nh * nh * (a2 - 1) + 1;
                float vis = 0.5 / (nl * sqrt(nv * nv * (1 - a2) + a2) + nv * sqrt(nl * nl * (1 - a2) + a2) + 1e-4);
                return min(a2 / max(d * d, 1e-6) * vis * (f0 + (1 - f0) * pow(1 - vh, 5)) * nl, 24);
            }

            // How much of the sky a rough surface sends back at a view angle (Karis' fit of the split-sum table, 2014; F0 0.04).
            float SkySpec(float nv, float rough)
            {
                float4 r = rough * float4(-1, -0.0275, -0.572, 0.022) + float4(1, 0.0425, 1.04, -0.04);
                float a = min(r.x * r.x, exp2(-9.28 * nv)) * r.x + r.y;
                return 0.04 * (-1.04 * a + r.z) + 1.04 * a + r.w;
            }

            // Sand on the road (Core/RoadGrit: Left, Across, Sanded and Busy are the C# twins, RoadGritTests compares the numbers). The days since the melt at a height come
            // from the road's snow window: 15 − 30 · t.
            float GritLeft(float days, float sweep) { return smoothstep(-10, -2, days) * (1 - smoothstep(sweep - 4, sweep + 3, days)); }
            float GritAcross(float track, float edge, float junction, float grade, bool salted, bool path)
            {
                if (path) return 0.8;
                if (salted) return 0.6 * edge * (1 - 0.9 * track);
                float lane = saturate(0.55 + 0.3 * junction + 0.25 * smoothstep(0.03, 0.07, abs(grade)));
                return lerp(lane * (1 - 0.8 * track), 1, edge);
            }
            float GritSanded(float track, float junction, float grade, float dirt)
            {
                return saturate((0.55 + 0.3 * junction + 0.3 * smoothstep(0.03, 0.07, abs(grade))) * lerp(0.35, 1, dirt) * (1 - 0.3 * track));
            }
            float GritBusy(float wcls, bool town, bool paved) { return wcls > 2.5 ? 0.8 : wcls > 1.5 ? 0.95 : wcls > 0.5 ? 1 : !paved ? 0.3 : town ? 0.85 : 0.5; }

            // Depth of standing water (mm, under 0 none): the water's level over the road's own small hollows. Core/RoadWater.DepthMm is the C# twin
            // (its tests say where puddles may lie): place = how worn this part of the road is, fall = the cross slope towards this side's edge, out01 = 0 the middle … 1 the edge.
            float PuddleMm(float fill, float rut, float edge, float kerb, float fall, float out01, float grade, float noise, float place)
            {
                float low = clamp(fall / 0.03, -1, 1);
                return -9.5 - 16 * (1 - fill) * (1 - fill) + 7 * rut * (1 - 0.5 * smoothstep(0.02, 0.06, abs(fall)))
                     + (kerb > 0.5 ? 7 : 3) * edge * saturate(low + 1) + 3 * low * out01 + (noise - 0.5) * 36 - 16 * smoothstep(0.01, 0.04, abs(grade))
                     - 4 * (1 - smoothstep(0, 0.35, out01)) - 6 * (1 - smoothstep(0.25, 0.6, place));
            }

            // Rings of the raindrops (slopes, world xz): two layers of cells, in each a drop now and then and a ring widening from it.
            float2 RainRings(float2 p, float rain)
            {
                float2 sum = 0;
                [unroll] for (int k = 0; k < 2; k++)
                {
                    float2 q = p / (0.21 + 0.09 * k) + 13.7 * k, cell = floor(q);
                    float h = Hash12(cell + 3.1 * k), t = _Time.y * (1.5 + 0.4 * k) + h, tick = floor(t), age = t - tick;
                    float2 at = 0.3 + 0.4 * float2(Hash12(cell + tick * 1.7 + 5.3), Hash12(cell + tick * 2.3 + 9.1));
                    float2 v = q - cell - at;
                    float r = length(v), e = (r - 0.32 * age) / 0.055;
                    sum += v / max(r, 0.02) * (sin(e * 3) * exp(-e * e) * (1 - age) * (1 - age) * step(Hash12(cell + tick * 0.7 + 21.3), rain));
                }
                return sum;
            }

            // The sky a wet road mirrors: the sky's own table (SkyMirror.hlsl, as the lakes; one texture read), a grey gradient under a closed deck.
            float3 RoadSky(float3 r, Light light)
            {
                float3 skyH = unity_FogColor.rgb;
                float lowSun = saturate(1 - light.direction.y * 4) * saturate(light.direction.y * 20 + 1) * saturate(_SkyDay);
                skyH = lerp(skyH, max(skyH, dot(skyH, float3(0.2126, 0.7152, 0.0722)) * float3(0.86, 0.97, 1.12)) * 1.3, 0.6 * lowSun);   // as Rally/Water
                float3 skyZ = unity_FogColor.rgb * lerp(float3(0.55, 0.72, 1.0), 0.8, saturate(_Clouds.z));   // grey overhead under a closed deck
                return WaterSky(r, skyH, skyZ, light, lowSun);
            }

            // The land a wet film shows: its mirror is blurred up and down over some ten degrees, so four looks along the ray for the ground and
            // the woods on it are enough, laid over each other from the nearest out (rgb over a black sky, a = how much of the blurred picture is
            // land). Everything in it is smooth: a nearest hit or a first tree drew straight edges across the road. PCs only.
            float4 FilmLand(float3 p, float3 r, Light light, float3 ambient)
            {
                float ray = r.y / max(length(r.xz), 0.1), t = 12, open = 1;
                float3 lit = light.color * saturate(dot(normalize(float3(-r.x, 0.9, -r.z)), light.direction)) + ambient, sum = 0;   // a slope that faces the road (MirrorLand)
                [loop] for (int k = 0; k < 4; k++)
                {
                    float2 q = p.xz + r.xz * t, local;
                    int s = CoarseTile(q, local);
                    [branch] if (s >= 0)
                    {
                        float h = AtlasHeight(TEXTURE2D_ARRAY_ARGS(_HeightsCoarse, sampler_HeightsCoarse), TileUV(local, _AtlasParams.y), s);
                        float crown = smoothstep(0.05, 0.6, SoftCrown(s, local));
                        float up = (h + 10 * crown * smoothstep(-6, 6, h - p.y) - p.y) / t;
                        float a = 0.8 * smoothstep(-0.05, 0.4, up - ray * 0.6);
                        float3 land = lerp(lerp(float3(0.060, 0.085, 0.036), 0.092, saturate((h - p.y) / 350)), float3(0.040, 0.062, 0.030), crown);
                        land = lerp(land, float3(0.70, 0.73, 0.78), RallySnowCover(h) * 0.85 * (1 - 0.6 * crown));
                        float fz = unity_FogParams.x * t;
                        sum += open * a * lerp(unity_FogColor.rgb, land * lit, exp2(-fz * fz));
                        open *= 1 - a;
                    }
                    t *= 3;
                }
                return float4(sum, 1 - open);
            }

            // The street lamps in a wet road at night (World/Lights/LightLayer.WetLamps: the nearest ahead of the camera, w how bright 0..1): the long
            // streaks of a damp road, a lamp's own picture in a puddle. No real lights: their pools of light are drawn over the road (LightPool.shader).
            float4 _WetLamps[8];
            float _WetLampCount;
            float3 LampShine(float3 p, float3 n, float3 V, float rough)
            {
                float sum = 0;
                [loop] for (int k = 0; k < (int)_WetLampCount; k++)
                {
                    float3 to = _WetLamps[k].xyz - p;
                    float d2 = max(dot(to, to), 1);
                    float3 l = to * rsqrt(d2);
                    sum += _WetLamps[k].w * saturate(l.y * 6) / d2 * SunSpec(n, V, l, rough, 0.03);   // a street lamp throws little light flatter than ~10°
                }
                return sum * 25 * float3(1.0, 0.81, 0.65);   // 25: about what lights the road under a 9 m mast as LightPool's _PoolGain does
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
                // The code is an integer per triangle, but interpolation leaves it a hair off (127.99998 for 128): rounded first, or every fmod
                // test below flips per pixel where the code is a multiple of 16 / 32 / 64 / 128 (a trunk road with no centre line, code 128,
                // drew as noisy setts and plain surface by turns: Mjøsa at Gjøvik, 2026-12-12).
                float styleCode = round(i.mark.x);
                if (abs(_RoadDebug - 6) < 0.5) styleCode = fmod(styleCode, 64);   // debug 6: ignore the winter bits
                bool setts = fmod(styleCode, 64) > 31.5;
                bool unmarked = fmod(styleCode, 128) > 63.5;           // RoadMarkings.UnmarkedBit: a residential or service street
                bool plain = fmod(styleCode, 32) > 15.5;
                bool kerbed = fmod(styleCode, 1024) > 511.5 && !plain && !OnDeck(i);  // RoadMarkings.KerbBit: a town street, kerb and pavement (KerbMesh); a deck has no kerbs and is asphalt to the railing (Nylandsveien: the band lay as white slabs across the arms)
                float markCode = fmod(styleCode, 16);
                float across = AcrossOf(i);                            // metres from the centre line
                // A narrow junction polygon (half width up to 3 m, RibbonMesh.Lined) says 0 m inside its kerb all over: that is its inside, not one great edge. Drawn as an edge its asphalt
                // broke into gravel bands right across the road and dark spots (Ring 3, 59.95218,10.76111, 2026-12-26).
                if (jn && abs(i.uv.x) < 1e-3) across = max(i.halfW - 1, 0);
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
                // Winter and weather at this height (GameController.RoadsideWinter's globals); none inside a tunnel.
                float open = (1 - i.inside) * (abs(_RoadDebug - 3) < 0.5 ? 0 : 1);
                float roadC = RallyRoadCover(i.positionWS.y) * open, groundC = RallySnowCover(i.positionWS.y) * open;
                // The winter maintenance class (R610 §9.3; RoadMarkings.WinterBitA / B, Core/WinterRoads.ClassFor): 1 DkA salted bare, 2 DkB bare
                // wheel tracks, 3 DkC by the weather, 0 DkD packed snow; DkA and DkB count as DkC north of 65° N (_RoadWeather.w = 0) and from 700 m.
                float wcls = floor(fmod(styleCode, 512) / 128 + 1e-3);
                if (wcls > 0.5 && wcls < 2.5 && (_RoadWeather.w < 0.5 || i.positionWS.y >= 700)) wcls = 3;
                float coastK = _RoadWinter.w > 0.5 ? 0.2 : 1;          // WinterRoads: icy rather than packed on the oceanic coast
                float packSnow = wcls > 2.5 ? smoothstep(0.82, 0.97, roadC) * coastK : wcls < 0.5 ? smoothstep(0.45, 0.6, roadC) * coastK : 0;
                float ice = wcls > 2.5 || wcls < 0.5 ? smoothstep(0.4, 0.6, roadC) * (1 - packSnow) : 0;
                float salted = wcls > 0.5 && wcls < 1.5 ? smoothstep(0.3, 0.7, roadC) : 0;        // DkA: wet with salt brine, slush at the edges
                float bareTracks = wcls > 1.5 && wcls < 2.5 ? smoothstep(0.4, 0.8, roadC) : 0;    // DkB: snow outside the bare, wet tracks
                float fresh = saturate(_RoadWeather.y) * groundC, thaw = saturate(_RoadWeather.z) * open;
                // How the road leans here: outDir points across it, away from the centre line; fall > 0 where it falls towards this side's edge.
                float2 pX = ddx(wxz), pY = ddy(wxz);
                float2 outDir = float2(ddx(side) * pY.y - ddy(side) * pX.y, ddy(side) * pX.x - ddx(side) * pY.x) * (pX.x * pY.y - pX.y * pY.x < 0 ? -1 : 1);
                outDir *= rsqrt(max(dot(outDir, outDir), 1e-20));
                float2 down = n.xz / max(n.y, 0.2);
                float fall = dot(down, outDir), grade = dot(down, float2(-outDir.y, outDir.x)), hole = 0;
                float tyre = 0, onCarriage = 1;                         // the wheel tracks (ruts on gravel) and the carriageway, set below
                float fwCell = max(length(fwidth(wxz)) / 0.22, 1e-4);   // the crazing cells' pixel size, taken here (not in a branch that changes per stretch)
                // Voronoi detail (stones ~6 cm, crazing 22 cm) only where a cell spans a few pixels: smaller, it aliases into noise (a grazing
                // view, a lower render scale). fwidth of the world position over a cell = cells per pixel.
                float stoneSeen = saturate(2 - length(fwidth(wxz)) / 0.06 * 4) * (abs(_RoadDebug - 1) < 0.5 || abs(_RoadDebug - 9) < 0.5 ? 0 : 1);
                float crazeSeen = saturate(2 - fwCell * 4) * (abs(_RoadDebug - 9) < 0.5 ? 0 : 1);

                float4 tex; float2 slope;
                Detail(wxz, gravel ? 1 : 0, gravel ? 3.0 : 2.0, tex, slope);
                // The asphalt texture is brownish (linear mean 0.162, 0.147, 0.129): beside the blue of a damp road its dry spots looked like mud. Three quarters
                // of the way to grey, its brightness as before.
                float3 albedo = tex.rgb * (gravel || _RoadLook.x < 0.5 ? float3(1, 1, 1) : float3(0.94, 1.01, 1.115));
                float strength;
                float macroH = 0;                                       // metres, for the derivative bump
                float rough = 0.95;                                     // GGX roughness (gravel, setts' joints, the verge)

                if (gravel)
                {
                    // Ruts: packed, darker, fewer loose stones, a few cm deep; potholes now and then in them.
                    float rut = Soft(trackX, 0.18, 0.28);
                    tyre = rut; onCarriage = 1 - smoothstep(i.halfW - 0.1, i.halfW + 0.3, side);
                    float ridge = Soft(side - lane, 0.25, 0.3) * (1 - rut);
                    float edgeZone = smoothstep(i.halfW - 0.6, i.halfW + 0.2, side);
                    float3 packedC = float3(0.36, 0.32, 0.26) * (0.9 + 0.2 * VNoise(wxz * 1.7));
                    albedo = lerp(albedo, packedC, rut * 0.55);
                    albedo *= lerp(1, 1.12, ridge) * lerp(1, 1.08, edgeZone * (1 - rut));   // loose, dry, lighter crown and edges
                    float2 cell = float2(floor(along / 3.5), across > 0 ? 1 : 0);
                    hole = !jn && Hash12(cell + 7.3) > 0.82 ? 1 - saturate(distance(float2(frac(along / 3.5) * 3.5 - 1.75, trackX), 0) / (0.18 + 0.15 * Hash12(cell))) : 0;
                    albedo *= 1 - 0.35 * saturate(hole * 3);
                    macroH = -0.04 * rut - 0.06 * saturate(hole * 2) + 0.015 * ridge;
                    // Colour drift: grey crushed rock ↔ ochre local gravel, darker damp patches.
                    albedo *= lerp(float3(0.96, 0.98, 1.02), float3(1.08, 1.0, 0.86), drift);
                    albedo *= 1 - 0.14 * smoothstep(0.62, 0.8, VNoise(wxz * 0.23 + 11));
                    // Loose stones on the crown and the edges (fewer in the packed ruts), close up.
                    float stoneAmt = saturate(1 - (dist - 5) / 20) * (1 - rut * 0.7) * stoneSeen;
                    if (stoneAmt > 0.01) albedo = Stones(wxz, albedo, stoneAmt, macroH);
                    // Verge: dust and grass creeping onto the shoulder.
                    float verge = InTube(i) ? 0 : smoothstep(i.halfW + 0.3, outer, side) * (0.5 + 0.5 * VNoise(wxz * 1.3));
                    albedo = lerp(albedo, float3(0.30, 0.31, 0.19) * (0.8 + 0.4 * VNoise(wxz * 3.7)), verge * 0.7);
                    strength = lerp(1.0, 0.45, rut) * lerp(1, 1.3, ridge);
                }
                else
                {
                    // Asphalt to a ragged edge ±0.12 m about the carriageway edge (the carriageway is the paved width: RoadWidths), gravel
                    // shoulder beyond.
                    float edgeA = kerbed ? i.halfW : i.halfW - 0.125 + 0.25 * VNoise(float2(along * 0.9, across > 0 ? 2 : 8));   // a kerbed street: a straight edge
                    float onAsphalt = InTube(i) ? 1 : 1 - smoothstep(edgeA - 0.03, edgeA + 0.03, side);
                    onCarriage = onAsphalt;                             // the winter's snow lies beside the lanes on a deck too
                    if (OnDeck(i)) onAsphalt = 1;
                    // Ravelling near the edge: aggregate lost in spots, darker binder holes.
                    // (none in a mouth: the surface goes on past the edge there)
                    float ravel = kerbed || InTube(i) || OnDeck(i) ? 0 : smoothstep(edgeA - 0.6, edgeA, side) * smoothstep(0.55, 0.75, VNoise(wxz * 3.3)) * (1 - InMouth(i, 0));
                    float track = plain ? 0 : Soft(trackX, 0.22, 0.25);
                    tyre = track;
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
                    // Bare aggregate is rough; tyres polish it in the wheel tracks, and binder, bitumen seals and paint are smoother still.
                    float roughA = lerp(lerp(lerp(0.86, 0.80, track), 0.68, oil * 0.6), 0.76, inPatch * (1 - track));
                    roughA = lerp(roughA, 0.42, Band(pd, 0.05) * inPatch * 0.8 * near);
                    // Age of this 40 m stretch of the way (seeded on its S): old asphalt greyer and cracked, new asphalt dark and whole.
                    float age = saturate(Hash12(float2(floor(along / 40), round(i.halfW * 4) + 0.5)) * 1.35 - 0.2);
                    if (!plain && !setts && abs(_RoadDebug - 2) > 0.5)
                    {
                        albedo *= lerp(0.92, 1.1, age);
                        if (!jn)
                        {
                            // Cracks: along the outside of the wheel tracks, along the centre joint, across now and then; a sealed stretch
                            // has them filled with black bitumen bands, an open one shows thin dark lines.
                            float sideId = across > 0 ? 3 : 7;
                            float wander = (VNoise(float2(along * 0.55, sideId)) - 0.5) * 0.3;
                            float lOn = smoothstep(0.5, 0.62, VNoise(float2(along * 0.09, sideId + 20)) + age * 0.25);
                            float lc = abs(side - lane) - 1.2 + wander;
                            float cc = TwoLane(i.halfW) ? across + wander * 0.5 : 9;
                            float tcell = floor(along / 6.5);
                            float tpos = (tcell + 0.15 + 0.7 * Hash12(float2(tcell, 5.1))) * 6.5;
                            float tc = along - tpos + (VNoise(float2(across * 1.1, tcell)) - 0.5) * 0.5;
                            float tOn = step(Hash12(float2(tcell, 31.7)), age * 0.75) * step(side, i.halfW * (0.35 + 0.65 * Hash12(float2(tcell, 8.3))));
                            bool seal = Hash12(float2(floor(along / 40), 77.7)) < 0.45;
                            float cw = seal ? 0.025 : 0.006;
                            float crack = saturate(Band(lc, cw) * lOn + Band(cc, cw) * lOn * step(0.5, age) + Band(tc, cw) * tOn);
                            if (age > 0.7 && crazeSeen > 0)
                            {
                                // Crazing (krakelering) in the wheel tracks of the oldest stretches.
                                float f1, f2; float2 cid;
                                Voronoi(wxz / 0.22, f1, f2, cid);
                                crack = max(crack, saturate((0.05 - (f2 - f1)) / fwCell + 0.5) * track * smoothstep(0.7, 0.95, age) * near * crazeSeen);
                            }
                            float seen = 1 - saturate((dist - (seal ? 40 : 12)) / (seal ? 120 : 50));
                            albedo = lerp(albedo, seal ? float3(0.03, 0.03, 0.035) : albedo * 0.35, crack * seen);
                            roughA = lerp(roughA, seal ? 0.42 : 1, crack * seen);
                            macroH -= 0.004 * crack * (seal ? 0 : 1);
                        }
                    }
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
                        roughA = lerp(0.66, 0.95, sJoint);
                    }
                    if (!plain && (TwoLane(i.halfW) || jn && fmod(markCode, 4) > 0.5))   // markings on two-lane asphalt; a junction's give-way / stop line also on one lane
                    {
                        float wear = saturate(0.35 + 0.9 * VNoise(wxz * 4.1)) * lerp(1, 0.55, track);   // traffic wears the paint
                        float fade = (1 - saturate(dist / 250)) * wear * (1 - saturate(packSnow + fresh)) * (1 - 0.5 * ice);   // under snow and ice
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
                        if (unmarked) { centre = 0; edgeLine = 0; }   // a residential street: the give-way or stop line from the signs only
                        albedo = lerp(albedo, float3(0.80, 0.62, 0.12), centre * fade);
                        albedo = lerp(albedo, float3(0.78, 0.78, 0.76), saturate(edgeLine + white) * fade);
                        roughA = lerp(roughA, 0.68, saturate(centre + edgeLine + white) * fade);   // worn paint with glass beads: smoother than bare stone, but the yellow must not drown in a low sun
                    }
                    // Gravel shoulder beyond the asphalt: the gravel slice, dusty, grass toward the verge.
                    float4 g; float2 gs;
                    Detail(wxz, 1, 3.0, g, gs);
                    float verge = smoothstep(edgeA + 0.3, outer, side) * (0.5 + 0.5 * VNoise(wxz * 1.3));
                    // Single stones in the shoulder close up (not a flat band), fines between them.
                    float3 fines = g.rgb * 0.92;
                    float stoneAmt = kerbed ? 0 : (1 - onAsphalt) * saturate(1 - (dist - 5) / 20) * stoneSeen, stoneH = 0;
                    if (stoneAmt > 0.01) fines = Stones(wxz, fines, stoneAmt, stoneH);
                    macroH += stoneH;
                    float3 shoulderC = lerp(fines, float3(0.30, 0.31, 0.19) * (0.8 + 0.4 * VNoise(wxz * 3.7)), verge * 0.7);
                    // A town street (owner 2026-12-17): a granite kerb stone at the edge (RoadConstants.KerbWidth; KerbMesh draws it raised), then
                    // pavement: light grey asphalt with faint patches, no gravel, stones or grass.
                    if (kerbed)
                    {
                        float3 paveC = float3(0.47, 0.47, 0.46) * (0.93 + 0.14 * VNoise(wxz * 0.9 + 5.3)) * (1 - 0.06 * smoothstep(0.6, 0.8, VNoise(wxz * 0.35)));
                        shoulderC = side < i.halfW + 0.15 ? float3(0.58, 0.57, 0.55) * (0.95 + 0.1 * VNoise(float2(along * 1.6, 3))) : paveC;
                        gs = slope;
                    }
                    albedo = lerp(shoulderC, albedo, onAsphalt);
                    slope = lerp(gs, slope, onAsphalt);
                    strength = lerp(1.0, lerp(0.7, 0.45, track), onAsphalt);
                    rough = lerp(kerbed ? 0.85 : 0.95, roughA, onAsphalt);
                }
                // Winter: packed snow or ice on the carriageway, a snow fringe at its edges, polished darker tracks (on gravel the gravel
                // shows through), the shoulders white as the ground beside them, slushy toward the road in a thaw.
                float snowN = VNoise(wxz * 1.7) * 0.5 + VNoise(wxz * 0.33 + 7.7) * 0.5;
                float fringe = smoothstep(i.halfW - 1.0 - 0.5 * snowN, i.halfW - 0.1, side) * saturate(groundC * 2 - 0.4);
                float snowRidge = packSnow * (TwoLane(i.halfW) && !jn ? Soft(across, 0.3, 0.4) : 0);   // the ridge between the lanes' tracks
                float trackSnow = tyre * (0.65 + 0.35 * snowN) * (gravel ? 0.95 : 0.6);   // how much the tyres have polished / cleared the track
                float onSnow = onCarriage * saturate(max(packSnow * (1 - trackSnow) + snowRidge * 0.5 + fresh * (1 - 0.5 * tyre), fringe)
                               + ice * smoothstep(0.5, 0.8, snowN) * 0.6 * (1 - tyre) + bareTracks * saturate(1 - 1.4 * tyre) * 0.8);
                // The dirt of the traffic, sand and grit in the snow (0 when &sand=0): full on the carriageway, less out over the shoulder; clean for a day or two after a snowfall.
                float dirt = saturate(_RoadGrit.y) * GritBusy(wcls, kerbed, !gravel) * open;
                float dirtHere = dirt * lerp(0.6 * (1 - 0.6 * smoothstep(i.halfW, outer, side)), 0.75, onCarriage) * (0.75 + 0.5 * snowN);
                float3 snowC = lerp(float3(0.70, 0.72, 0.75), float3(0.86, 0.89, 0.93), saturate(fresh + 0.3 * snowN)) * (0.94 + 0.08 * snowN);
                snowC = lerp(snowC, float3(0.50, 0.50, 0.49), onCarriage * salted * 0.8);   // a salted road's edge snow is grey slush
                snowC = lerp(snowC, lerp(float3(0.34, 0.31, 0.27), float3(0.22, 0.20, 0.17), salted * onCarriage), saturate(dirtHere));
                float3 trackC = gravel ? lerp(albedo, float3(0.30, 0.27, 0.23), 0.6) : lerp(albedo, float3(0.50, 0.52, 0.55), 0.5);
                trackC = lerp(trackC, float3(0.19, 0.175, 0.15), 0.6 * dirt);
                albedo = lerp(albedo, trackC, onCarriage * packSnow * trackSnow);
                albedo = lerp(albedo, snowC, onSnow);
                float groundSnow = saturate(groundC * 1.6 - 0.15 + 0.3 * (snowN - 0.5));
                float shoulderSnow = (1 - onCarriage) * groundSnow;
                float slush = thaw * (1 - smoothstep(i.halfW + 0.2, outer, side));
                albedo = lerp(albedo, lerp(snowC, float3(0.46, 0.46, 0.45), slush * 0.7), shoulderSnow);
                float snowy = max(onSnow, shoulderSnow);
                strength *= 1 - 0.75 * snowy;
                [branch] if (_RoadGrit.z > 0.5)
                {
                    float junction = jn ? 1 : 0, days = 15 - 30 * min(_RoadWinter.x + _RoadWinter.y * max(i.positionWS.y, 0), _RoadWinter.z);
                    bool saltedRoad = wcls > 0.5 && wcls < 2.5;
                    float gritEdge = 1 - smoothstep(0.1, 0.9, i.halfW - side);
                    // The spring's layer on bare asphalt, blown and rolled into patches and streaks along the road; not on gravel (it is gravel already).
                    float left = gravel ? 0 : saturate(_RoadGrit.x) * GritLeft(days, kerbed || saltedRoad ? 14 : 19) * open;
                    left *= GritAcross(jn ? 0 : tyre, gritEdge, junction, grade, saltedRoad, plain) * (kerbed || plain ? 1 : 1 - 0.5 * (1 - onCarriage));
                    // The winter's, strewn on the snow and ice of the roads that are not salted.
                    float strewn = GritSanded(tyre, junction, grade, saturate(_RoadGrit.y)) * saturate(packSnow + ice) * onCarriage * (saltedRoad ? 0 : 1);
                    [branch] if (left + strewn > 0.01)
                    {
                        float patchN = VNoise(wxz * 0.8 + 9.1) * 0.55 + (jn ? VNoise(wxz * 2.2) : VNoise(float2(along * 0.22, across * 2.4))) * 0.45;
                        float grains = 0.5, nearGrain = saturate(1.4 - dist / 12) * saturate(2 - length(pX) * 47 - length(pY) * 47);
                        [branch] if (_RoadLook.y > 0.5 && nearGrain > 0) grains = lerp(0.5, smoothstep(0.35, 0.65, VNoise(wxz * 47)), nearGrain);   // single grains near the camera (PCs)
                        float3 sandC = float3(0.30, 0.265, 0.215) * (0.7 + 0.6 * patchN);   // crushed rock, grey-beige
                        float cov = saturate(left * (0.25 + 1.3 * patchN)) * (0.45 + 0.55 * grains) * 0.85 * (1 - snowy);
                        albedo = lerp(albedo, sandC, cov);
                        rough = lerp(rough, 0.95, cov);
                        albedo = lerp(albedo, sandC * 0.58, saturate(strewn * (0.3 + 0.9 * patchN)) * (0.25 + 0.75 * grains) * 0.55);
                    }
                }
                macroH *= 1 - 0.85 * snowy;
                // Wet: rain (drying in patches — the wheel tracks first, low spots and the edges last), meltwater in a thaw, the ice's glaze.
                float dampN = VNoise(wxz * 0.17 + 5.3) * 0.7 + VNoise(wxz * 0.9) * 0.3 + tyre * 0.25 - smoothstep(i.halfW - 1, i.halfW, side) * 0.15;
                float wet = saturate((saturate(_RoadWeather.x) * 1.3 - dampN) / 0.12) * open;
                wet = max(wet, thaw * saturate((0.85 - dampN) / 0.25));
                wet = max(wet, ice * 0.8);
                // A salted road dries between the snowfalls: grey with salt, the tracks darker.
                float saltDry = dirt * (1 - saturate(_RoadWeather.x));
                wet = max(wet, max(salted * 0.85, bareTracks * tyre * 0.9) * onCarriage * (1 - 0.8 * saltDry));
                albedo = lerp(albedo, float3(0.21, 0.21, 0.205), 0.5 * saltDry * max(salted, bareTracks) * onCarriage * (1 - snowy) * (1 - 0.4 * tyre) * (0.7 + 0.6 * snowN));
                // Standing water (Core/RoadWater): in the ruts, by the kerb, on the low side of a banked road and in the slow hollows of the surface; the
                // stones break through its edge, and the road stays damp round it. None in a tunnel, under snow or on the shoulder.
                float pool = 0, pudN = 0.5;
                float fill = max(_RoadWater.x, 0.55 * thaw * (1 - saturate(roadC * 5)));   // meltwater by a bare road in spring; none on a winter road, salted or not
                [branch] if (_RoadLook.x > 0.5 && fill * open > 0.01)
                {
                    float n1 = VNoise(wxz / 4.3);
                    pudN = 0.6 * n1 + 0.28 * VNoise(wxz / 1.4 + 31.7) + 0.12 * VNoise(wxz * 2.9);
                    float rut = plain || setts ? 0 : 1 - smoothstep(0.08, 0.6, abs(trackX + (n1 - 0.5) * 0.35));
                    float edge = 1 - smoothstep(0.1, 0.7, i.halfW - side);
                    if (InMouth(i, 0) > 0.5) edge = 0;
                    float mm = PuddleMm(fill, rut, edge, kerbed ? 1 : 0, fall, jn ? 1 : gravel ? max(side / i.halfW, 0.35) : side / i.halfW, grade, pudN, gravel ? 1 : VNoise(wxz / 55 + 71.3))   /* gravel: no crown left, always worn */ + 10 * saturate(hole * 2) - 3 * (tex.a - 0.5) * near;
                    float dryLand = open * onCarriage * (1 - snowy);
                    pool = smoothstep(0, 1, mm) * dryLand;
                    wet = max(wet, smoothstep(-6, -1, mm) * dryLand);
                }
                wet *= 1 - snowy;
                albedo *= lerp(1, gravel ? 0.7 : 0.55, wet);
                // Skirts: the embankment face hanging under the shoulder, earth-coloured (white under snow).
                float skirt = InTube(i) ? 0 : step(outer + 0.01, side);
                albedo = lerp(albedo, float3(0.25, 0.23, 0.17), skirt);
                albedo = lerp(albedo, snowC, skirt * groundSnow);
                wet *= 1 - skirt;
                albedo *= _Tint.rgb;

                // Normals: micro detail from the array, road-scale bumps by derivatives, both fading with distance.
                n = normalize(n + float3(slope.x, 0, slope.y) * strength * near);
                n = BumpFromHeight(n, i.positionWS, macroH * saturate(1 - dist / 70));
                // A skirt that stands as a wall (RibbonMesh.FollowGround, OffLowerLanes): lit as the face it is; the texture seen from above is only streaks on it.
                float3 face = cross(ddy(i.positionWS), ddx(i.positionWS)); face /= max(length(face), 1e-7);
                face *= dot(face, _WorldSpaceCameraPos - i.positionWS) < 0 ? -1 : 1;
                float wall = skirt * (1 - smoothstep(0.25, 0.6, abs(face.y)));
                n = normalize(lerp(n, face, wall));
                tex.a = lerp(tex.a, 1, wall);
                albedo *= lerp(1, 0.85 + 0.3 * VNoise(float2(i.positionWS.x + i.positionWS.z, i.positionWS.y * 1.6) * 1.3), wall);

                Light light = GetMainLight(TransformWorldToShadowCoord(i.positionWS));
                float ndl = saturate(dot(n, light.direction));
                float ao = 1;
                #if defined(_SCREEN_SPACE_OCCLUSION)
                ao = GetScreenSpaceAmbientOcclusion(GetNormalizedScreenSpaceUV(i.positionCS)).indirectAmbientOcclusion;   // URP's guarded read: 1 when no SSAO ran (raw texture was black then)
                #endif
                ao *= lerp(0.75, 1, saturate(tex.a * 1.6));               // crevices between the stones
                float3 lamps = RallyAdditionalLights(i.positionWS, n, i.positionCS);
                float3 lampLit = albedo * lamps;
                lampLit = lerp(lampLit, RallyLampOnSnow(lampLit), saturate(max(snowy, skirt * groundSnow)));
                float3 color = albedo * (light.color * ndl * light.shadowAttenuation + SampleSH(n) * ao) + lampLit;
                [branch] if (_RoadLook.x > 0.5)
                {
                    float3 V = normalize(_WorldSpaceCameraPos - i.positionWS), nr = normalize(i.normalWS), L = light.direction;
                    float3 sun = light.color * light.shadowAttenuation, ambient = SampleSH(float3(0, 1, 0));
                    bool mirror = _RoadLook.y > 0.5;                       // PCs: the land, clouds, lamps, rings
                    float open2 = (1 - snowy) * (1 - skirt) * (1 - i.inside);
                    // The dry road's shine and, where it is damp, the film's: water fills the texture (a smoother normal, half the roughness, no dark crevices).
                    // Seen flat the stones hide the dips between them: the highlight takes more of the road's own normal than the light on it does.
                    float rw = lerp(rough, clamp(rough * 0.42, 0.24, 0.4), wet);
                    float3 ns = normalize(lerp(nr, n, 0.6 - 0.35 * wet));
                    float3 r = reflect(-V, ns); r.y = abs(r.y);
                    r = normalize(lerp(r, ns, rw * rw));
                    float3 env = SampleSH(r);
                    [branch] if (wet > 0.05)
                    {
                        float3 skyF = RoadSky(r, light);
                        env = lerp(env, lerp(dot(skyF, float3(0.2126, 0.7152, 0.0722)), skyF, 0.45), 0.65 * wet);   // (a rough mirror mixes in the paler sky lower down)
                        // The land by the road's own normal: by the stones' its edge was a scatter of dark dots.
                        float3 rl = reflect(-V, nr); rl.y = abs(rl.y);
                        float summer = 1 - saturate(roadC * 5);            // a winter road, salted or icy, mirrors the plain sky as it did: its classes must read the same
                        [branch] if (mirror && summer > 0) { float4 land = FilmLand(i.positionWS, rl, light, ambient); env = lerp(env, env * (1 - land.a) + land.rgb, wet * summer); }
                    }
                    float aoS = lerp(ao, 1, 0.7 * wet);
                    color += open2 * (SkySpec(saturate(dot(ns, V)), rw) * aoS * (env - albedo * SampleSH(n)) + sun * aoS * lerp(lerp(1, 0.6, smoothstep(0.1, 0.45, L.y)), 1, wet) * SunSpec(ns, V, L, rw, 0.04));   // (0.6 under a high sun: a dry road keeps its dark wheel tracks)
                    [branch] if (mirror && wet > 0.05 && _WetLampCount > 0.5) color += open2 * wet * LampShine(i.positionWS, ns, V, rw);
                    [branch] if (pool > 0.004)
                    {
                        // Open water: level (not the road's slope), a mirror broken by the rain's rings near the camera and dulled by them further off.
                        float rain = saturate(_RoadWater.y) * (1 - _RoadWater.z), ringNear = 1 - smoothstep(14, 24, dist);
                        float2 w1 = float2(3.1, 1.7), w2 = float2(-1.9, 4.3);
                        float2 slope2 = (w1 * cos(dot(wxz, w1) + _Time.y * 1.7) + w2 * cos(dot(wxz, w2) - _Time.y * 2.3)) * 0.0006;
                        [branch] if (rain * ringNear > 0.01 && mirror) slope2 += RainRings(wxz, rain) * 0.13 * ringNear;
                        float3 nw = normalize(float3(-slope2.x, 1, -slope2.y));
                        float3 rp = reflect(-V, nw); rp.y = abs(rp.y) + 0.004; rp = normalize(rp);
                        float3 sky = RoadSky(rp, light);
                        [branch] if (mirror)
                        {
                            sky = WaterClouds(sky, rp);
                            float4 land = Mirror(i.positionWS, rp, light, ambient, 0.5, 0.07 + 0.03 * rain);   // (no dither: so near it shows as dots)
                            sky = lerp(sky, land.rgb, 0.85 * land.a);
                        }
                        float F = 0.02 + 0.98 * pow(1 - saturate(dot(nw, V)), 5);
                        // What shows through it: the wet road, darker still; on gravel the stirred-up clay.
                        float3 lit = sun * saturate(L.y) + ambient + lamps;   // (the headlights: a line under water stays readable)
                        float3 under = gravel ? lerp(albedo * lit * 0.7, float3(0.17, 0.125, 0.08) * lit, 0.6) : albedo * lit * 0.8;
                        float3 water = lerp(under, sky, F) + sun * SunSpec(nw, V, L, 0.1 + 0.1 * rain, 0.02);
                        [branch] if (mirror && _WetLampCount > 0.5) water += LampShine(i.positionWS, nw, V, 0.12 + 0.1 * rain);
                        // Frozen: grey ice, white where air lies under it, a dull shine.
                        [branch] if (_RoadWater.z > 0.01)
                        {
                            float white = smoothstep(0.35, 0.75, VNoise(wxz * 3.7) * 0.6 + VNoise(wxz * 11) * 0.4);
                            float3 iceC = lerp(float3(0.16, 0.18, 0.20), float3(0.55, 0.58, 0.61), white) * lit + SkySpec(saturate(dot(nr, V)), 0.3) * lerp(sky, ambient, 0.5) + sun * SunSpec(nr, V, L, 0.3, 0.02);
                            water = lerp(water, iceC, _RoadWater.z);
                        }
                        color = lerp(color, water, pool);
                    }
                }
                else if (wet > 0.01)
                {
                    // Water fills the texture: a smoother normal, a Fresnel reflection of the sky (the ambient probe mirrored) and the sun's glint.
                    float3 V = normalize(_WorldSpaceCameraPos - i.positionWS);
                    float3 nw = normalize(lerp(n, normalize(i.normalWS), 0.75));
                    float F = 0.06 + 0.94 * pow(1 - saturate(dot(nw, V)), 5);
                    float glint = pow(saturate(dot(nw, normalize(light.direction + V))), 160) * 8;
                    color += wet * F * (SampleSH(reflect(-V, nw)) * 1.6 * ao + glint * light.color * light.shadowAttenuation);
                }
                // Snow running over the road in the wind (SnowDrift.hlsl); none in a tunnel.
                float blownBy, blown = RallySnowDrift(i.positionWS.xz, i.positionWS.y, dist, blownBy) * open;
                [branch] if (blown > 0.004)
                    color = lerp(color, RallySnowDriftLit(light.color * light.shadowAttenuation, light.direction.y, SampleSH(float3(0, 1, 0)), RallyLampOnSnow(lamps)), blown);
                color = lerp(color, albedo * float3(0.70, 0.66, 0.58) * ao, i.inside);   // Rally/Tunnel _TunnelLight
                color = MixFog(color, ComputeFogFactor(TransformWorldToHClip(i.positionWS).z));
                if (abs(_RoadDebug - 4) < 0.5) color = float3(onCarriage, jn ? 1 : 0, tyre);
                if (abs(_RoadDebug - 5) < 0.5) color = float3(styleCode / 512, i.halfW / 8, frac(along / 40));
                if (abs(_RoadDebug - 7) < 0.5) color = float3(frac(i.uv.x * 4), frac(i.halfW * 4), lane / 4);
                if (abs(_RoadDebug - 8) < 0.5) color = albedo;
                if (abs(_RoadDebug - 10) < 0.5) color = float3(_Gravel, plain ? 1 : 0, setts ? 1 : 0);
                if (abs(_RoadDebug - 11) < 0.5) color = tex.rgb;
                if (abs(_RoadDebug - 12) < 0.5) color = float3(frac(wxz / 2.0), 0);
                if (abs(_RoadDebug - 13) < 0.5) color = float3(pool, wet, 0.5 + fall * 5);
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
