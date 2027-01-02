// Clipmap terrain for URP. Vertex: displace a flat ring mesh by the tile heightmaps (TerrainGround.hlsl),
// normals from finite differences one cell apart. Fragment: nine ground layers in LandcoverSplat order (grass,
// conifer floor, birch floor, field, rock, heath, bog, snow, sand) from the two splat atlases, height-blended by
// each layer's albedo alpha, anti-tiled with a rotated second sample, rock added on steep slopes with triplanar
// sampling (no stretching on cliff faces), snow by height above the snow line, a low-frequency macro colour
// variation, field furrows per plot; layers below 1 % weight are skipped (dynamic branch with explicit
// gradients, which GLES 3.0 supports), so a pixel usually pays for two or three; main light + shadows + ambient SH,
// URP fog plus a height fog. Pixels where no tile is loaded are clipped (nothing instead of a wrong
// flat plane; the sea plane sits under everything anyway).
// Target 3.5 everywhere (texture arrays + texel fetches, no SSBOs), so the one SubShader also runs on GLES 3.0 / WebGL 2.
Shader "Rally/TerrainClipmap"
{
    Properties
    {
        _Albedo ("Albedo array (A = height): 0 grass, 1 conifer floor, 2 birch floor, 3 field, 4 rock, 5 heath, 6 bog, 7 snow, 8 sand", 2DArray) = "" {}
        _Normals ("Normal array (same order)", 2DArray) = "" {}
        _Tiling ("Texture metres per repeat", Float) = 6
        _RetroFlat ("Retro flat shading 0/1", Float) = 0
        _HeightFog ("Height fog: colour rgb, density a", Color) = (0.72, 0.78, 0.85, 0.0)
        _HeightFogBase ("Height fog base height", Float) = 0
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }
        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "TerrainGround.hlsl"
        #include "DrawnGround.hlsl"
        #include "SnowSeason.hlsl"
        #include "SnowDrift.hlsl"
        #include "LeafSeason.hlsl"
        #include "HeathMosaic.hlsl"

        float4 _Level;        // (originX, originZ, cell, skirtDrop) per clipmap level
        float _ClipBandsOff;  // 1: no look-ups for a lower road beside a road in the far rings (Clipmap.FarBands, &farbands=0; to compare), unset 0

        // Road tunnels (TileWorld.UpdateTunnelHoles): the terrain is one height per point, so at a portal it runs down across
        // the tube's mouth and where the rock is thin it cuts through the tube. Pixels inside a tube's plan (a 5 m piece,
        // reaching 2.5 m past both ends, out to the walls' outside) between 0.25 m over its floor and a metre over its crown
        // are discarded in every pass. _TunnelA = piece ends (world xz), _TunnelB = (floor at A, floor at B, half width, top).
        // A negative top is a natural arch (World/Torghatten): only its rounded profile |lat / half|^3 + (height over floor / top)^3 < 1.
        #define MAX_TUNNEL_HOLES 48
        float4 _TunnelA[MAX_TUNNEL_HOLES];
        float4 _TunnelB[MAX_TUNNEL_HOLES];
        float _TunnelCount;
        float4 _TunnelBox;    // xz bounds of all pieces (overlap and half widths included): most pixels skip the loop
        void TunnelClip(float3 pw)
        {
            if (pw.x < _TunnelBox.x || pw.z < _TunnelBox.y || pw.x > _TunnelBox.z || pw.z > _TunnelBox.w) return;
            int count = (int)_TunnelCount;
            for (int k = 0; k < count; k++)
            {
                float4 a = _TunnelA[k], b = _TunnelB[k];
                float2 ab = a.zw - a.xy;
                float len = max(length(ab), 1e-3);
                float2 dir = ab / len, rel = pw.xz - a.xy;
                float t = dot(rel, dir), lat = abs(dot(rel, float2(-dir.y, dir.x)));
                if (t < -2.5 || t > len + 2.5 || lat > b.z) continue;
                float floorY = lerp(b.x, b.y, saturate(t / len));
                float top = abs(b.w);
                if (pw.y > floorY + 0.25 && pw.y < floorY + top)
                {
                    if (b.w >= 0) discard;
                    float x = lat / b.z, u = (pw.y - floorY) / top;
                    if (x * x * x + u * u * u < 1) discard;
                }
            }
        }
        float _Tiling, _RetroFlat, _HeightFogBase;
        float4 _HeightFog;
        float _RallyHeightFogThin;   // the weather's thinning of the height fog, 0 (unset) … 1 (SkyAndTime, Core/AirLook.HeightFogThin)

        struct Attributes { float3 positionOS : POSITION; float2 uv : TEXCOORD0; };
        struct Varyings
        {
            float4 positionCS : SV_POSITION;
            float3 positionWS : TEXCOORD0;
            float3 normalWS   : TEXCOORD1;
            float  found      : TEXCOORD2;
            float  skirt      : TEXCOORD3;
            float  sky        : TEXCOORD4;   // sky visibility from the heightmap (forward pass; 1 elsewhere)
        };

        // The one vertex function all passes share: world XZ from the level origin and cell, height from the tiles.
        // Rings coarser than 2 m cannot draw the road's flat band edge where it is (a 4–16 m triangle from a vertex on
        // the band to one down an embankment sagged under the ribbon edge: the road floated). So a vertex off the band
        // with a grid neighbour on it (±x, ±z and the two neighbours across the triangles' split diagonal) takes their
        // height (the lowest of them): the band grows by up to one cell and every triangle that holds the ribbon edge is at
        // road height or under it, embankment or cutting. Clipmap.DrawnHeight is the CPU twin (tests, PreviewShots).
        float VertexHeight(float2 wxz, float cell, out float3 normalWS, out float found, out float road)
        {
            road = 1;   // the most any point asked here lies on a road's band; the 2 m ring does not ask
            // One loop over the neighbours, so the ground's lookup stands in the program once and not 27 times: compiled in line at every point it took the
            // shader compiler over two minutes a program, and the hand-blended heights on top were more than it could take (2026-12-28).
            bool fine = cell <= 2.5;   // the 2 m ring draws the band edge where it is (CarveApron): no masks needed
            const float none = 1e9;
            float m, h = GroundHeightMask(wxz, found, m), lo = none, most = m;
            [branch] if (fine && found > 0.5) h = EdgeBlend(wxz, h);
            float2 fall = 0;
            // 0–3 the neighbours along x and z (the normal's), 4–5 the two across the split diagonal, then the points between.
            // On a neighbour's band the vertex takes the lowest of them, not their mean: the mean mixed in another road's band (a hillside
            // road 60 m above, one cell away on the 32 m ring: the vertex 12 m over the road below) and, on a grade, a band
            // point a cell further up the road (the 16 m ring 3 m over a 20 % track). The lowest errs under the road,
            // which the ribbon's skirt covers, never over it (2026-12-09, RoadCoverTests).
            // The band seen between the vertices too, at the half-way points of the six edges (quarter points from 64 m
            // cells): a band narrower than the cell can lie between them (a track in a cutting at the 16 m ring), and on a
            // grade the nearer band points are the truer height for this vertex.
            bool on = m >= 0.75;   // on a band itself a vertex keeps its height, but from 16 m cells on it gives way to a lower road half way to the next one (Clipmap.BandGives)
            int points = fine || on && (cell < 12 || _ClipBandsOff > 0.5) ? 4 : cell > 32.5 ? 24 : 12;
            float full[6] = { 0, 0, 0, 0, 0, 0 };   // the next vertices' heights, a whole cell off
            [loop] for (int i = 0; i < points; i++)
            {
                int k = i % 6;
                float2 d = (k < 2 ? float2(1, 0) : k < 4 ? float2(0, 1) : float2(1, -1)) * (1 - 2 * (k & 1));
                float t = i < 6 ? cell : points == 12 ? 0.5 * cell : (i / 6) * 0.25 * cell, f, ms;
                float2 at = wxz + d * t;
                float hs = GroundHeightMask(at, f, ms);
                [branch] if (fine && f > 0.5) hs = EdgeBlend(at, hs);
                if (i < 4) fall -= d * hs;
                most = max(most, ms);
                [branch] if (i < 6) full[k] = hs;
                [branch] if (ms >= 0.75)
                {
                    if (!on) lo = min(lo, hs);
                    else if (i / 6 == (points == 12 ? 1 : 2) && hs <= h - 0.05 * cell * 0.5 * length(d) - 0.3) lo = min(lo, hs + max(0, hs - full[k]));   // (only the half-way points: a whole cell off it has no weight)
                }
            }
            normalWS = normalize(float3(fall.x, 2 * cell, fall.y));
            if (points > 4)
            {
                road = on ? 1 : most;
                if (lo < (on ? h : none))
                {
                    h = lo;
                    normalWS = normalize(lerp(normalWS, float3(0, 1, 0), 0.5));
                }
            }
            return h;
        }

        // Towards its outer edge a ring goes over to the ring outside it (DrawnGround.hlsl ClipMorph; 2026-12-25): the rings move on in steps of two cells, and
        // without this each step raised or sank a strip of hillside ahead of the car by up to several metres in one frame. The outside ring's vertices are worked out in full
        // only on this ring's very edge (32 cells out: any difference there is an open slit), by a road and in the 2 m ring; elsewhere 2 samples do for 26 to 50.
        float3 DisplacedPosition(Attributes v, out float3 normalWS, out float found, bool lit, bool shadow)
        {
            float cell = _Level.z;
            float2 wxz = _Level.xy + v.positionOS.xz * cell;
            bool rim = v.uv.x < 0.5 && max(abs(v.positionOS.x), abs(v.positionOS.z)) > 31.5,   // (the skirt under the edge need not be exact)
                  outer = cell > _ClipView.z * exp2(_ClipView.w - 1.5);
            float road, h = VertexHeight(wxz, cell, normalWS, found, road), a = _ClipMorphOff > 1.5 ? (rim && !outer ? 1 : 0) : ClipMorph(wxz, cell);
            // Edges only: past 256 m (no shadow is seen past 200 m) the shadow pass can leave them out. Not when the rings go over: a plain hill shaded the blended slope before it.
            if (shadow && cell > 12 && _ClipMorphOff > 1.5) { a = 0; outer = false; }
            [branch] if (a > 0)
            {
                float2 d = ClipParentStep(wxz, cell);
                float3 n1 = normalWS, n2; float f1, f2, m1, m2, f;
                float h1 = GroundHeightMask(wxz + d, f1, m1), h2 = GroundHeightMask(wxz - d, f2, m2);
                [branch] if (max(road, max(m1, m2)) > 0.01 || rim)
                {
                    h1 = VertexHeight(wxz + d, 2 * cell, n1, f1, m1); h2 = h1; n2 = n1; f2 = f1;
                    [branch] if (any(d != 0)) h2 = VertexHeight(wxz - d, 2 * cell, n2, f2, m2);   // else it is a vertex of the outside ring itself
                    n1 = 0.5 * (n1 + n2);
                }
                else if (lit)
                {
                    float c = 2 * cell;
                    n1 = normalize(float3(GroundHeightMask(wxz - float2(c, 0), f, m1) - GroundHeightMask(wxz + float2(c, 0), f, m1), 2 * c,
                                          GroundHeightMask(wxz - float2(0, c), f, m1) - GroundHeightMask(wxz + float2(0, c), f, m1)));
                }
                [branch] if (min(f1, f2) > 0.5)
                {
                    h = lerp(h, 0.5 * (h1 + h2), a);
                    normalWS = normalize(lerp(normalWS, n1, a));
                }
            }
            // The outermost ring goes over to the far terrain's triangles in the same way (none without a far terrain: _RallyEdgeBand 0).
            [branch] if (outer && _RallyEdgeBand > 0 && (_ClipMorphOff < 0.5 || (_ClipMorphOff > 1.5 && rim)))
            {
                float2 e = abs(wxz - _ClipView.xy);
                float t = rim ? 1 : saturate((max(e.x, e.y) / cell - 24) / 5.5), y;
                [branch] if (t > 0) { if (FarSurface(wxz, y)) h = lerp(h, y, t); }
            }
            h -= v.uv.x * _Level.w;   // skirt vertices hang below the surface
            return float3(wxz.x, h, wxz.y);
        }
        ENDHLSL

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
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "AdditionalLights.hlsl"

            TEXTURE2D_ARRAY(_Albedo);  SAMPLER(sampler_Albedo);
            TEXTURE2D_ARRAY(_Normals); SAMPLER(sampler_Normals);

            // How much of the sky a point sees past the ground around it (2026-12-10): in 8 directions the highest rise
            // above the point's own tangent plane at 24, 96 and 384 m (the plane, so an even slope is not counted twice:
            // the ambient's ground half already darkens it), as the occluded share of a cosine-weighted sky, sin² of the
            // horizon angle. Valley floors, gullies, the foot of a cliff and fjord shores get less ambient light; ridges
            // and even slopes keep it all. Heightmap fetches in the vertex shader only (~25k vertices), nothing per pixel,
            // and the same world point gets the same value on every clipmap ring (no ring seams).
            float SkyVisibility(float2 wxz, float h0, float3 nrm)
            {
                float2 grad = -nrm.xz / max(nrm.y, 0.25);   // height change per metre along x / z on the tangent plane
                float occ = 0, f;
                [loop] for (int k = 0; k < 8; k++)
                {
                    float a = k * 0.7853982 + 0.3927;
                    float2 d = float2(cos(a), sin(a));
                    float t = 0;   // tan of the highest horizon angle in this direction
                    [unroll] for (int r = 0; r < 3; r++)
                    {
                        float R = 24 * exp2(2 * r);
                        float dh = GroundHeight(wxz + d * R, f) - (h0 + dot(grad, d) * R);
                        t = f > 0.5 ? max(t, dh / R) : t;
                    }
                    occ += t * t / (1 + t * t);
                }
                return 1 - occ / 8;
            }

            Varyings Vert(Attributes v)
            {
                Varyings o;
                o.positionWS = DisplacedPosition(v, o.normalWS, o.found, true, false);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                o.skirt = v.uv.x;
                o.sky = _RetroFlat > 0.5 ? 1 : SkyVisibility(o.positionWS.xz, o.positionWS.y + v.uv.x * _Level.w, normalize(o.normalWS));
                return o;
            }

            // Value noise for the macro variation and the splat jitter (ALU only: no extra texture on WebGL 2).
            float Hash12(float2 p) { float3 p3 = frac(p.xyx * 0.1031); p3 += dot(p3, p3.yzx + 33.33); return frac((p3.x + p3.y) * p3.z); }
            float VNoise(float2 p)
            {
                float2 c = floor(p), f = frac(p), u = f * f * (3 - 2 * f);
                return lerp(lerp(Hash12(c), Hash12(c + float2(1, 0)), u.x), lerp(Hash12(c + float2(0, 1)), Hash12(c + 1), u.x), u.y);
            }
            // VergeRules' twins (C#): value noise periodic over VERGE_PERIOD m, the flower drifts and the patch pick.
            #define VERGE_PERIOD 8192.0
            float4 _VergeOrigin, _VergeFlowers[3];
            float _VergeShare;
            float VergeNoise(float2 q, float cell)
            {
                float period = VERGE_PERIOD / cell;
                float2 x = q / cell, c = floor(x), f = x - c, u = f * f * (3 - 2 * f);
                float2 c1 = c + 1; c1 -= floor(c1 / period) * period;
                return lerp(lerp(Hash12(c), Hash12(float2(c1.x, c.y)), u.x), lerp(Hash12(float2(c.x, c1.y)), Hash12(c1), u.x), u.y);
            }
            float VergeDrift(float2 q) { return 0.7 * VergeNoise(q, 16) + 0.3 * VergeNoise(q, 4); }
            float VergePatch(float2 q)
            {
                float2 w = float2(VergeNoise(q, 16), VergeNoise(q + 97.3, 16)) - 0.5;
                return Hash12(floor(q / 24 + w * 1.2) + 0.5);
            }

            // Metres per texture repeat of each layer, relative to _Tiling (grass, conifer floor, birch floor, field,
            // rock, heath, bog, snow, sand): the fields and the bog are coarser, the gravel finer.
            static const float LayerScale[9] = { 1.0, 1.0, 1.0, 1.6, 1.4, 1.2, 1.5, 2.0, 0.7 };

            // One layer without visible repetition: the base sample blended with a second one at 0.29 × the frequency,
            // rotated by 37°, by a low-frequency noise and the distance (far away the large sample takes over, so a
            // hillside does not show a grid). Gradients are passed in because the caller branches on the weight.
            float4 AntiTiled(int layer, float2 uv, float2 dx, float2 dy, float far, float n)
            {
                float4 a = SAMPLE_TEXTURE2D_ARRAY_GRAD(_Albedo, sampler_Albedo, uv, layer, dx, dy);
                const float2x2 R = float2x2(0.799, -0.602, 0.602, 0.799);
                float2 uv2 = mul(R, uv) * 0.29 + 0.37;
                float4 b = SAMPLE_TEXTURE2D_ARRAY_GRAD(_Albedo, sampler_Albedo, uv2, layer, mul(R, dx) * 0.29, mul(R, dy) * 0.29);
                float t = saturate(0.35 + (n - 0.5) * 1.4 + far * 0.45);
                return lerp(a, b, t);
            }

            // Triplanar rock (cliff faces are not stretched): projections along the three axes, weighted by the normal.
            float4 TriplanarRock(float3 p, float3 n, float tiling, float3 dpx, float3 dpy)
            {
                float3 w = pow(abs(n), 4); w /= (w.x + w.y + w.z);
                float4 cx = SAMPLE_TEXTURE2D_ARRAY_GRAD(_Albedo, sampler_Albedo, p.zy / tiling, 4, dpx.zy / tiling, dpy.zy / tiling);
                float4 cy = SAMPLE_TEXTURE2D_ARRAY_GRAD(_Albedo, sampler_Albedo, p.xz / tiling, 4, dpx.xz / tiling, dpy.xz / tiling);
                float4 cz = SAMPLE_TEXTURE2D_ARRAY_GRAD(_Albedo, sampler_Albedo, p.xy / tiling, 4, dpx.xy / tiling, dpy.xy / tiling);
                return cx * w.x + cy * w.y + cz * w.z;
            }

            // Value noise with its gradient (per metre), periodic like VergeNoise (cell must divide VERGE_PERIOD): the meadow's
            // tussocks in the detail normal from one evaluation (2026-12-12).
            float3 VergeNoiseGrad(float2 q, float cell)
            {
                float period = VERGE_PERIOD / cell;
                float2 x = q / cell, c = floor(x), f = x - c, u = f * f * (3 - 2 * f), du = 6 * f * (1 - f);
                float2 c1 = c + 1; c1 -= floor(c1 / period) * period;
                float a = Hash12(c), b = Hash12(float2(c1.x, c.y)), d = Hash12(float2(c.x, c1.y)), e = Hash12(c1);
                float k = a - b - d + e;
                return float3(a + (b - a) * u.x + (d - a) * u.y + k * u.x * u.y, du * float2(b - a + k * u.y, d - a + k * u.x) / cell);
            }

            half4 Frag(Varyings i) : SV_Target
            {
                clip(i.found - 0.5);
                TunnelClip(i.positionWS);
                float3 n = normalize(i.normalWS);
                if (_RetroFlat > 0.5) n = normalize(cross(ddy(i.positionWS), ddx(i.positionWS)));   // faceted, like the low-poly original
                float2 wxz = i.positionWS.xz;
                float dist = distance(i.positionWS, _WorldSpaceCameraPos);
                // Splat looked up a few metres off, by noise: the 16 m land-cover texels get ragged, natural edges.
                float2 jitter = (float2(VNoise(wxz / 19), VNoise(wxz / 19 + 31.7)) - 0.5) * 18;
                float4 s0, s1; float mask;
                GroundCover(wxz, jitter, s0, s1, mask);
                float slope = 1 - n.y;                                   // 0 flat, 1 vertical
                float w[9];
                w[1] = s0.r; w[2] = s0.g; w[3] = s0.b;
                w[4] = saturate(s0.a + saturate((slope - 0.3) * 3.5));   // rock on steep faces
                w[5] = s1.r; w[6] = s1.g; w[8] = s1.a;
                float2 sq = wxz + _VergeOrigin.xy;
                sq -= floor(sq / VERGE_PERIOD) * VERGE_PERIOD;
                // The heath by the sea in the north: bare rock and stones in it, gravel near the shore, from the layers there are.
                float heathShare = RallyHeathShare(wxz);
                UNITY_BRANCH if (heathShare > 0.01)
                {
                    float open = heathShare * (1 - mask) * saturate(1 - 1.5 * (w[1] + w[2] + w[3] + w[6] + w[8]));
                    float2 stones = RallyHeathStones(sq, i.positionWS.y) * open;
                    w[4] = saturate(w[4] + stones.x); w[8] = saturate(w[8] + stones.y);
                }
                // Snow: baked (glaciers, ground above the summer snow line) and above the season's snow line (SnowSeason.hlsl,
                // Core/SnowLine) with a ragged edge in UTM-anchored noise.
                float lineSnow = RallyLineSnow(i.positionWS.y, 0.6 * VergeNoise(sq, 97) + 0.4 * VergeNoise(sq, 23), slope);
                // No snow on the sea bed (owner 2026-12-22: "it looks like the fjords are frozen"): the DTM's sea is flat at 0 m, 0.45 m
                // under the sea plane, and white snow there shone through the water as ice.
                float dryLand = smoothstep(0.35, 0.65, i.positionWS.y);
                lineSnow *= dryLand;
                w[7] = saturate(s1.b + lineSnow);
                // Season snow (SnowSeason.hlsl RallySnowPatch, Core/SnowCover; 2026-12-12): all white from cover 0.8, patchy only in
                // the melt and the first snow, fine-grained and soft-edged, lasting in hollows and on north faces; not on faces
                // steeper than ~45° (rock stays dark); it covers the other layers. Dormant (brown) grass while the birches are bare.
                float snowWet;
                float seasonSnow = RallySnowPatch(RallySnowCover(i.positionWS.y), sq, n, i.sky, dist, snowWet) * saturate((0.45 - slope) * 6) * dryLand;
                float dormant = RallyLeafless(i.positionWS.y) * (1 - seasonSnow);
                [unroll] for (int Ls = 1; Ls < 9; Ls++) w[Ls] = Ls == 7 ? max(w[7], seasonSnow) : w[Ls] * (1 - seasonSnow);
                float others = w[1] + w[2] + w[3] + w[4] + w[5] + w[6] + w[7] + w[8];
                w[0] = saturate(1 - others);
                float alpine = w[0] * RallyAlpine(i.positionWS.y, _FarLines.x, heathShare, VergeNoise(sq + 57.1, 64)) * (1 - mask);

                // Height blend: each layer's albedo alpha is its height (stones stand out of the moss, grass out of the
                // soil), so transitions follow the texture instead of a soft cross-fade.
                float far = saturate((dist - 60) / 400);
                float3 dpx = ddx(i.positionWS), dpy = ddy(i.positionWS);   // outside the branches: derivatives need uniform control flow
                float nTile = VNoise(wxz / 41);
                float4 col[9];
                float b[9];
                float bMax = 0;
                [unroll] for (int L = 0; L < 9; L++)
                {
                    col[L] = 0; b[L] = 0;
                    if (w[L] > 0.01)
                    {
                        float tiling = _Tiling * LayerScale[L];
                        float2 uv = wxz / tiling;
                        col[L] = L == 4 && slope > 0.25 ? TriplanarRock(i.positionWS, n, tiling, dpx, dpy) : AntiTiled(L, uv, dpx.xz / tiling, dpy.xz / tiling, far, nTile);
                        // Heath (2026-12-10): the texture's purple-brown heather read as burnt moorland from the car; Norwegian
                        // mountain heath in summer is olive and straw with pale lichen. Most of the way to an olive of the same brightness.
                        if (L == 5) col[L].rgb = lerp(col[L].rgb, dot(col[L].rgb, float3(0.3, 0.59, 0.11)) * float3(1.02, 1.10, 0.66), 0.85);
                        b[L] = w[L] * (0.35 + col[L].a);
                        bMax = max(bMax, b[L]);
                    }
                }
                float3 albedo = 0; float bSum = 0;
                float3 tn = 0;
                [unroll] for (int L2 = 0; L2 < 9; L2++)
                {
                    float bb = b[L2] > 0 ? max(b[L2] - bMax + 0.25, 0) : 0;
                    albedo += col[L2].rgb * bb; bSum += bb;
                    if (bb > 0.05)
                    {
                        float tiling = _Tiling * LayerScale[L2];
                        float3 ln = UnpackNormal(SAMPLE_TEXTURE2D_ARRAY_GRAD(_Normals, sampler_Normals, wxz / tiling, L2, dpx.xz / tiling, dpy.xz / tiling));
                        if (L2 == 0 || L2 == 3 || L2 == 5) ln.xy *= 0.5;   // a sward is soft: at full strength it read as scales or a carpet (2026-12-26)
                        tn += ln * bb;
                    }
                }
                albedo /= max(bSum, 1e-4);
                tn /= max(bSum, 1e-4);

                // Fields (terrain.js tintByCover): faint furrows and a different crop per 160 m plot.
                float2 plot = floor(wxz / 160);
                float ph = Hash12(plot + 7.1);
                float2 dir = ph < 0.5 ? float2(1, 0) : float2(0, 1);
                float furrow = 0.94 + 0.06 * sin(dot(wxz, dir) * 6.2832 / 3.2);
                float3 crop = lerp(float3(1.12, 1.02, 0.86), float3(0.82, 1.0, 0.92), Hash12(plot + 2.3)) * (0.9 + 0.25 * Hash12(plot + 5.9));
                float fieldW = b[3] > 0 ? max(b[3] - bMax + 0.25, 0) / max(bSum, 1e-4) : 0;
                albedo *= lerp(1, crop * furrow, fieldW);
                albedo = lerp(albedo, dot(albedo, float3(0.3, 0.59, 0.11)) * float3(1.32, 1.04, 0.55), dormant * saturate(w[0] + w[3] + w[5]) * (0.55 + 0.35 * snowWet));   // season: dead straw / olive-brown grass (2026-12-12: was × 1.08 / 0.92 / 0.66, still green), most beside the melting snow
                // Late summer: grass drier and yellower; autumn: heath and bog rust and straw (LeafSeason.hlsl).
                float late = RallyLateSummer(i.positionWS.y) * (1 - dormant);
                albedo = lerp(albedo, dot(albedo, float3(0.3, 0.59, 0.11)) * float3(0.98, 1.06, 0.66), alpine * (1 - dormant));
                albedo *= lerp(1, lerp(float3(1, 1, 1), float3(1.08, 1.0, 0.92), late) * RallyFreshGrass(i.positionWS.y), saturate(w[0] - alpine + w[3]) * (1 - dormant));
                albedo = lerp(albedo, dot(albedo, float3(0.3, 0.59, 0.11)) * RALLY_HEATH_AUTUMN, RallyHeathAutumn(i.positionWS.y) * (1 - dormant) * saturate(alpine + w[5] + w[6]));
                UNITY_BRANCH if (heathShare > 0.01)
                {
                    // Its patches' colours with the texture's light and dark; the texture's pale lichen (white scraps on this coast) not lighter than the rest. Rock and gravel keep theirs.
                    float hard = ((b[4] > 0 ? max(b[4] - bMax + 0.25, 0) : 0) + (b[8] > 0 ? max(b[8] - bMax + 0.25, 0) : 0)) / max(bSum, 1e-4);
                    float detail = clamp(dot(albedo, float3(0.3, 0.59, 0.11)) / 0.085, 0.65, 1.1);
                    albedo = lerp(albedo, RallyHeathMosaic(sq, i.positionWS.y, 1 - smoothstep(250, 900, dist)) * detail, heathShare * saturate(alpine / 0.9 + w[5]) * (1 - saturate(hard)) * (1 - seasonSnow));
                }
                // Thaw (2026-12-12): ground beside the melting snow is wet and dark; on flat grass and fields small meltwater
                // puddles (2.7 m / 0.9 m noise, close range) that mirror the sky (in the lighting below).
                float thaw = snowWet * (1 - seasonSnow);
                albedo *= 1 - 0.3 * thaw;
                float puddle = 0;
                UNITY_BRANCH if (thaw > 0.05 && dist < 150 && _RallySnowLite < 0.5)   // (not on QUALITY's snow-detail step)
                    puddle = smoothstep(0.31, 0.26, 0.7 * VergeNoise(sq, 2.7) + 0.3 * VergeNoise(sq, 0.9)) * thaw * saturate((0.012 - slope) * 120)
                           * saturate(w[0] + w[3]) * (1 - saturate((dist - 100) / 50));
                // Macro variation: a hillside is never one colour (moisture, exposure, stand age).
                float m1 = VNoise(wxz / 230), m2 = VNoise(wxz / 61 + 13.0);
                float macro = (m1 * 0.65 + m2 * 0.35) - 0.5;
                albedo *= 1 + macro * 0.32 * (1 - 0.7 * seasonSnow);   // (not as grey blotches on the snow)
                albedo.rg *= 1 + float2(0.06, -0.02) * (VNoise(wxz / 470 + 5.0) - 0.5) * 2 * (1 - w[7]);
                // Glacier ice (the baked snow weight: OSM natural=glacier, ground above the summer snow line) where no fresh snow lies
                // on it: blue-white, crevasse-like blue streaks (stretched noise) and grey dirty ice in its outer metres; rock on the
                // steepest faces stays rock.
                float iceW = s1.b * (1 - max(seasonSnow, lineSnow)) * saturate((0.6 - slope) * 4);
                if (iceW > 0.01)
                {
                    float crev = VNoise(float2(dot(wxz, float2(0.8, 0.6)) / 6, dot(wxz, float2(-0.6, 0.8)) / 70));
                    float3 ice = lerp(float3(0.80, 0.87, 0.93), float3(0.50, 0.66, 0.80), smoothstep(0.6, 0.8, crev)) * (0.94 + 0.12 * m2);
                    ice = lerp(ice, float3(0.40, 0.39, 0.37) * (0.8 + 0.4 * nTile), (1 - smoothstep(0.35, 0.85, s1.b)) * 0.7);
                    albedo = lerp(albedo, ice, iceW);
                }
                // Forest floor under the canopy reads darker and browner than a meadow, most of all from a distance
                // where the needle litter texture has averaged out to green.
                float forest = saturate(w[1] + w[2] * 0.6);
                albedo *= lerp(1, float3(0.80, 0.80, 0.70), forest * (0.35 + 0.65 * far));
                // Rock faces (2026-12-10): dark water streaks running down the face, on the scale of metres to tens of
                // metres (a fjord wall was one even grey): value noise stretched ~10× along the height, projected on the two
                // vertical world planes and blended by the normal like the triplanar rock (a projection along the contour
                // bent the streaks into wood grain), in world coordinates so it does not swim or tile.
                float rockW = b[4] > 0 ? max(b[4] - bMax + 0.25, 0) / max(bSum, 1e-4) : 0;
                if (rockW > 0.01)
                {
                    float y = i.positionWS.y, wx = n.x * n.x / max(n.x * n.x + n.z * n.z, 1e-4);
                    float sx = VNoise(float2(wxz.y / 6, y / 60)) * 0.6 + VNoise(float2(wxz.y / 2, y / 22) + 5.1) * 0.4;   // face looking along x: across = z
                    float sz = VNoise(float2(wxz.x / 6, y / 60) + 2.3) * 0.6 + VNoise(float2(wxz.x / 2, y / 22) + 9.7) * 0.4;
                    float streak = lerp(sz, sx, wx);
                    float3 face = lerp(float3(0.74, 0.74, 0.76), float3(1.06, 1.05, 1.02), smoothstep(0.25, 0.65, streak));
                    albedo *= lerp(1, face, rockW * saturate((slope - 0.2) * 4));
                }
                // Forest past the trees (2026-12-10): from 450 m, where the trees are impostors, to their 900 m draw distance
                // the ground under them takes the canopy's colour by the crown cover the scatter places them from (the cover
                // texture's G): spruce / pine dark blue-green, birch lighter, mottled by stands. Far forested hillsides read
                // as forest instead of bare meadow, and the trees do not end at a line (summer; the winter twin is below).
                // Crown cover × 2: seen at a slant from afar, half-closed crowns already hide the ground between them.
                float crownCover = GroundCrown(wxz + jitter * 0.5);
                // Under the trees (2026-12-10, trees_verge_realism phase 2): the denser the crowns, the darker the ground they
                // shade, out to where the canopy tone takes over; a closed spruce stand's floor is dim, a birch grove's light.
                albedo *= 1 - 0.24 * saturate(crownCover * 1.4) * saturate(w[1] + w[2]) * (1 - smoothstep(450, 900, dist)) * (1 - seasonSnow);
                float crownFar = saturate(crownCover * 2) * saturate((s0.r + s0.g) * 1.6) * max(smoothstep(450, 900, dist), CanopyTone(wxz, _WorldSpaceCameraPos.xz)) * (1 - seasonSnow);
                if (crownFar > 0.01)
                {
                    float conifer = s0.r / max(s0.r + s0.g, 1e-3);
                    float stand = VNoise(wxz / 23 + 3.1) * 0.6 + VNoise(wxz / 7.3) * 0.4;
                    // Birch canopy through the leaf season (LeafSeason.hlsl, as the trees): autumn gold, then bare grey-brown twigs.
                    float3 birch = lerp(float3(0.060, 0.077, 0.026), float3(0.20, 0.13, 0.02), _LeafSeason.z * RallyLeafColour(i.positionWS.y, (stand - 0.5) * 0.4));
                    birch = lerp(birch, float3(0.09, 0.075, 0.07), RallyLeafBare(i.positionWS.y, (stand - 0.5) * 0.4));
                    float3 canopy = lerp(birch, float3(0.034, 0.044, 0.019), conifer) * (0.75 + 0.5 * stand) * (0.9 + 0.2 * m1);
                    albedo = lerp(albedo, canopy, crownFar * 0.9);
                }
                // Treetops some 5 m apart with darker gaps between, seen from above only: flat on the ground they drew out into streaks at a low angle, and past a pixel's size they are
                // their mean. Colour alone, the ground is not raised (tried 31 Dec 2026: it read as dunes, in winter as wet rock).
                float canopyTops = CanopyTone(wxz, _WorldSpaceCameraPos.xz) * smoothstep(0.35, 0.7, crownCover) * saturate(1.6 - 0.35 * length(float2(length(dpx.xz), length(dpy.xz))))
                    * smoothstep(0.1, 0.4, dot(n, normalize(_WorldSpaceCameraPos - i.positionWS)));
                if (canopyTops > 0.01) albedo *= lerp(1, 0.55 + 0.9 * smoothstep(0.25, 0.8, 0.6 * VergeNoise(sq, 4) + 0.4 * VergeNoise(sq + 31.7, 8)), canopyTops);
                // Season: past the trees' 900 m draw distance a snowy forest still reads dark (crowns over the snow: spruce and
                // pine dark green, birch grey-purple twigs), not as an open snowfield; the land-cover weights before the snow.
                float farForest = seasonSnow * max(saturate((dist - 500) / 400), 0.45 * CanopyTone(wxz, _WorldSpaceCameraPos.xz));   // nearer the trees themselves are white with snow: a light tone between them
                albedo = lerp(albedo, float3(0.13, 0.16, 0.12) * (0.85 + 0.3 * m2), farForest * saturate(s0.r) * 0.65);
                albedo = lerp(albedo, float3(0.40, 0.36, 0.35) * (0.85 + 0.3 * m2), farForest * saturate(s0.g) * 0.5);
                // The carved terrace beside a road is worn verge (corridor.js EARTH): grass with earth showing through,
                // the flat band around the ribbon a gravel shoulder. Kept close in tone to the ground and broken by
                // noise, because the mask has 8 m texels and a hard, contrasting band showed them as steps.
                float verge = saturate(mask + (VNoise(wxz / 3.1) - 0.5) * 0.45);
                // (2026-12-10, trees_verge_realism phase 3: grass-green, not soil, under the verge's grass field; was × 0.82/0.76/0.62 + earth)
                albedo = lerp(albedo, albedo * float3(0.95, 0.97, 0.90) + float3(0.012, 0.014, 0.004), smoothstep(0.1, 0.6, verge) * 0.35 * (1 - seasonSnow));
                albedo = lerp(albedo, float3(0.40, 0.38, 0.33) * (0.9 + 0.2 * nTile), smoothstep(0.65, 1.0, verge) * 0.3 * (1 - seasonSnow));   // (season: snow on the verge, all white under a full cover) 0.6 before the verge plants: a gravel band 2 m wider than the shoulder
                // Far verge drifts (VergeLayer): past the 3D plants the verge terrace takes the region's flower colours in the
                // same drift noise (VergeRules.Drift / PatchPick, UTM-anchored), so lupin or cow-parsley drifts still read.
                float2 vq = wxz + _VergeOrigin.xy;
                vq -= floor(vq / VERGE_PERIOD) * VERGE_PERIOD;
                float vBand = smoothstep(0.12, 0.3, verge) * (1 - smoothstep(0.7, 0.95, verge));
                float vPick = VergePatch(vq);
                float3 vFlower = vPick < 0.45 ? _VergeFlowers[0].rgb : vPick < 0.8 ? _VergeFlowers[1].rgb : _VergeFlowers[2].rgb;
                float vAmount = vBand * smoothstep(1 - _VergeShare, 1.12 - _VergeShare, VergeDrift(vq)) * saturate((dist - 90) / 60) * saturate(w[0] + w[3]) * (1 - RallyLeafless(i.positionWS.y));
                albedo = lerp(albedo, vFlower * 0.8, vAmount * 0.55);
                // Meadow (2026-12-12, scenery plan Phase E): grass and fields are not one even lawn. Moisture: 30–100 m patches,
                // lush and greener where wet, straw-olive where dry, brown-olive sedge toward a bog; stones: rare 10–20 m patches of
                // grey stones in bare soil; tussocks: a 0.5–1 m bump field in the detail normal (analytic gradient, near range) with
                // lighter tops and darker hollows. UTM-anchored (sq): nothing moves on a rebase. Not on the verge terrace, not under snow.
                float meadowW = saturate((b[0] > 0 ? max(b[0] - bMax + 0.25, 0) / max(bSum, 1e-4) : 0) + fieldW * 0.5 + w[6] * 0.5) * (1 - smoothstep(0.35, 0.8, verge)) * (1 - seasonSnow);
                UNITY_BRANCH if (meadowW > 0.01)
                {
                    float moist = 0.6 * VergeNoise(sq + 31.3, 64) + 0.4 * VergeNoise(sq + 7.9, 32);
                    float wetP = smoothstep(0.54, 0.7, moist), dryP = smoothstep(0.44, 0.28, moist), sedge = saturate(w[6] * 2.5);
                    float3 tone = lerp(float3(1, 1, 1), float3(0.86, 0.98, 0.86) * 0.84, wetP);
                    tone = lerp(tone, float3(1.18, 1.06, 0.84), dryP * (1 - dormant) * (0.6 + 0.4 * late) * (1 - saturate(alpine * 1.2)));
                    tone = lerp(tone, float3(1.08, 0.93, 0.76), sedge * 0.7);
                    float near = 1 - smoothstep(60, 140, dist);
                    float stonePatch = smoothstep(0.74, 0.82, VergeNoise(sq + 211.7, 16)) * (1 - wetP);
                    float stones = 0;
                    UNITY_BRANCH if (stonePatch > 0.01 && near > 0)
                        stones = smoothstep(0.66, 0.74, VergeNoise(sq + 5.3, 0.5)) * stonePatch * near;
                    tone = lerp(tone, float3(0.92, 0.84, 0.72), stonePatch * 0.35);   // bare soil between the stones (and the patch from afar)
                    float3 tus = 0;
                    UNITY_BRANCH if (dist < 90)
                        tus = 0.65 * VergeNoiseGrad(sq, 1) + 0.35 * VergeNoiseGrad(sq + 3.7, 0.5);
                    float tusFade = (1 - smoothstep(35, 90, dist)) * (1 - stonePatch);
                    tone *= 1 + (tus.x - 0.5) * 0.4 * tusFade;
                    albedo = lerp(albedo, albedo * tone, meadowW);
                    albedo = lerp(albedo, float3(0.13, 0.125, 0.115) * (0.7 + 0.6 * VergeNoise(sq + 9.1, 0.25)), stones * meadowW);   // linear: mid-grey stones (0.36 read as pale patches)
                    tn.xy -= tus.yz * 0.3 * tusFade * meadowW;
                }
                // Tangent-space normals blended like the albedo, applied in world space (terrain is mostly up-facing).
                n = normalize(n + float3(tn.x, 0, tn.y) * 0.8 * (1 - _RetroFlat) * (1 - far * 0.7));

                float4 shadowCoord = TransformWorldToShadowCoord(i.positionWS);
                Light light = GetMainLight(shadowCoord);
                float ndl = saturate(dot(n, light.direction));
                float3 ambient = SampleSH(n);
                float ao = 1;
                #if defined(_SCREEN_SPACE_OCCLUSION)
                ao = GetScreenSpaceAmbientOcclusion(GetNormalizedScreenSpaceUV(i.positionCS)).indirectAmbientOcclusion;   // URP's guarded read: 1 when no SSAO ran (raw texture was black then)
                #endif
                float3 addLight = RallyAdditionalLights(i.positionWS, n, i.positionCS);
                float3 V = normalize(_WorldSpaceCameraPos - i.positionWS);
                float sward = saturate(w[0] + w[3] + (w[1] + w[2] + w[5] + w[6]) * 0.6) * (1 - saturate((slope - 0.35) * 4)) * (1 - rockW) * (1 - _RetroFlat);
                ndl = lerp(ndl, RallySwardSun(dot(n, light.direction)), sward);
                albedo *= lerp(1, RallySwardGraze(V.y), sward);
                float3 color = albedo * (light.color * ndl * light.shadowAttenuation + ambient * ao * i.sky + addLight);
                // Snow (season, snow line, glaciers) in its own light (SnowSeason.hlsl RallySnowLight): soft, blue in shade, glints.
                float snowLit = (b[7] > 0 ? max(b[7] - bMax + 0.25, 0) / max(bSum, 1e-4) : 0) * (1 - farForest * saturate(s0.r + s0.g));
                UNITY_BRANCH if (snowLit > 0.01)
                    color = lerp(color, RallySnowLight(albedo, n, V, light.direction, light.color, light.shadowAttenuation, ambient * ao * i.sky, sq, dist) + RallyLampOnSnow(albedo * addLight), snowLit);
                // Meltwater puddles: dark water, the sky and the sun mirrored (Schlick).
                UNITY_BRANCH if (puddle > 0.01)
                {
                    float3 R = reflect(-V, float3(0, 1, 0));
                    float fr = 0.02 + 0.98 * pow(1 - saturate(V.y), 5);
                    float3 water = color * 0.25 + (SampleSH(R) * i.sky + light.color * light.shadowAttenuation * pow(saturate(dot(R, light.direction)), 300) * 4) * fr;
                    color = lerp(color, water, puddle);
                }
                // Snow running over the ground in the wind (SnowDrift.hlsl); not down in a pit or under a cliff's foot (i.sky).
                float force, drift = RallySnowDrift(i.positionWS.xz, i.positionWS.y, dist, force), lee = saturate(i.sky * 1.5 - 0.5);
                UNITY_BRANCH if (force * lee > 0.004)   // white on white: the ground between the threads a little darker, in the air's shade
                    color = lerp(color * (1 - 0.13 * force * lee), RallySnowDriftLit(light.color * light.shadowAttenuation, light.direction.y, ambient * i.sky, RallyLampOnSnow(addLight)), drift * lee);
                // Fog: URP distance fog, then a height fog that pools in the valleys.
                float fogFactor = ComputeFogFactor(TransformWorldToHClip(i.positionWS).z);   // clip z from the world position: SV_Position.z here is window depth (no fog on WebGL 2)
                color = MixFog(color, fogFactor);
                float heightFog = 1 - exp(-_HeightFog.a * (1 - saturate(_RallyHeightFogThin)) * dist * saturate(1 - (i.positionWS.y - _HeightFogBase) / 250));
                color = lerp(color, unity_FogColor.rgb, saturate(heightFog));   // the scene's fog colour (night-dark at night), not a fixed day grey
                return half4(color, 1);
            }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }
            ZWrite On ZTest LEqual ColorMask 0 Cull Off
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex ShadowVert
            #pragma fragment ShadowFrag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"
            float3 _LightDirection;
            Varyings ShadowVert(Attributes v)
            {
                Varyings o;
                o.positionWS = DisplacedPosition(v, o.normalWS, o.found, false, true);
                o.positionCS = TransformWorldToHClip(ApplyShadowBias(o.positionWS, o.normalWS, _LightDirection));
                o.skirt = v.uv.x; o.sky = 1;
                return o;
            }
            half4 ShadowFrag(Varyings i) : SV_Target { clip(i.found - 0.5); TunnelClip(i.positionWS); return 0; }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ZWrite On ColorMask R
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex DepthVert
            #pragma fragment DepthFrag
            Varyings DepthVert(Attributes v)
            {
                Varyings o;
                o.positionWS = DisplacedPosition(v, o.normalWS, o.found, false, false);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                o.skirt = v.uv.x; o.sky = 1;
                return o;
            }
            half4 DepthFrag(Varyings i) : SV_Target { clip(i.found - 0.5); TunnelClip(i.positionWS); return 0; }
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormals" }
            ZWrite On
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex DepthVert
            #pragma fragment DepthNormalsFrag
            Varyings DepthVert(Attributes v)
            {
                Varyings o;
                o.positionWS = DisplacedPosition(v, o.normalWS, o.found, true, false);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                o.skirt = v.uv.x; o.sky = 1;
                return o;
            }
            half4 DepthNormalsFrag(Varyings i) : SV_Target { clip(i.found - 0.5); TunnelClip(i.positionWS); return half4(normalize(i.normalWS), 0); }
            ENDHLSL
        }
    }
}
