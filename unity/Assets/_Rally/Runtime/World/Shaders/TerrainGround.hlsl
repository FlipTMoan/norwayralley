// Shared ground lookup for the clipmap, the water, the trees and anything else that must sit on the
// drawn ground. World XZ (Unity, FloatingOrigin-relative) -> height, by way of the tile tables:
//
//   _FineWindow / _CoarseWindow = (originX, originZ, tileSize, dim)   a dim x dim window of tile cells
//   _FineSlices / _CoarseSlices  = dim x dim RFloat Texture2D, texel (i, j) = slice of the tile there or -1
//                                  (a texel fetch, not a StructuredBuffer: GLES 3.0 / WebGL 2 has no SSBOs)
//   _HeightsFine / _HeightsCoarse = Texture2DArray RFloat, texel (col, row) = HeightGrid[row * N + col]
//   _AtlasParams = (N, coarseCell, fineCell, splatRes)
//
// Texel i sits at tile-local position i * cell, so uv = (local / cell + 0.5) / N samples texel centres
// and the bilinear filter reproduces HeightGrid.Sample bit for bit (same weights, same corners).
#ifndef RALLY_TERRAIN_GROUND
#define RALLY_TERRAIN_GROUND

TEXTURE2D_ARRAY(_HeightsFine);   SAMPLER(sampler_HeightsFine);
TEXTURE2D_ARRAY(_HeightsCoarse); SAMPLER(sampler_HeightsCoarse);
TEXTURE2D_ARRAY(_MaskCoarse);    SAMPLER(sampler_MaskCoarse);
TEXTURE2D_ARRAY(_MaskFine);
TEXTURE2D_ARRAY(_SplatAtlas);    SAMPLER(sampler_SplatAtlas);
TEXTURE2D_ARRAY(_SplatAtlas2);
TEXTURE2D_ARRAY(_CoverAtlas);    SAMPLER(sampler_CoverAtlas);
TEXTURE2D(_FineSlices);
TEXTURE2D(_CoarseSlices);
float4 _FineWindow, _CoarseWindow, _AtlasParams;

// The ground's height from a height atlas. Some graphics chips cannot blend 32-bit float textures (WebGL 2 without OES_texture_float_linear):
// a read there gives the nearest point, the ground stood in 8 m steps and grass came up across the roads at every step (Lienvegen,
// 2026-12-28). There (_HeightsByHand = 1, TerrainBinding.Bind) the four points are blended here, with the filter's own weights.
float _HeightsByHand;   // 1 the heights, 2 the carve masks as well (float in the compute path's atlases, 8-bit elsewhere)
float AtlasByHand(TEXTURE2D_ARRAY(atlas), float2 uv, int slice)
{
    float2 p = clamp(uv * _AtlasParams.x - 0.5, 0, _AtlasParams.x - 1), f = frac(p);
    int2 a = (int2)p, b = min(a + 1, (int)_AtlasParams.x - 1);
    return lerp(lerp(LOAD_TEXTURE2D_ARRAY_LOD(atlas, a, slice, 0).r, LOAD_TEXTURE2D_ARRAY_LOD(atlas, int2(b.x, a.y), slice, 0).r, f.x),
                lerp(LOAD_TEXTURE2D_ARRAY_LOD(atlas, int2(a.x, b.y), slice, 0).r, LOAD_TEXTURE2D_ARRAY_LOD(atlas, b, slice, 0).r, f.x), f.y);
}
float AtlasHeight(TEXTURE2D_ARRAY_PARAM(heights, smp), float2 uv, int slice)
{
    [branch] if (_HeightsByHand > 0.5) return AtlasByHand(heights, uv, slice);
    return SAMPLE_TEXTURE2D_ARRAY_LOD(heights, smp, uv, slice, 0).r;
}
float AtlasMask(TEXTURE2D_ARRAY(masks), float2 uv, int slice)
{
    [branch] if (_HeightsByHand > 1.5) return AtlasByHand(masks, uv, slice);
    return SAMPLE_TEXTURE2D_ARRAY_LOD(masks, sampler_MaskCoarse, uv, slice, 0).r;
}

// Slice of the tile under a world XZ in a table window, and the position inside that tile.
int CoarseTile(float2 wxz, out float2 local)
{
    float2 rel = wxz - _CoarseWindow.xy;
    int2 ij = (int2)floor(rel / _CoarseWindow.z);
    int dim = (int)_CoarseWindow.w;
    local = rel - (float2)ij * _CoarseWindow.z;
    if (any(ij < 0) || any(ij >= dim)) return -1;
    return (int)LOAD_TEXTURE2D_LOD(_CoarseSlices, ij, 0).r;
}

int FineTile(float2 wxz, out float2 local, out int2 ij)
{
    float2 rel = wxz - _FineWindow.xy;
    ij = (int2)floor(rel / _FineWindow.z);
    int dim = (int)_FineWindow.w;
    local = rel - (float2)ij * _FineWindow.z;
    if (any(ij < 0) || any(ij >= dim)) return -1;
    return (int)LOAD_TEXTURE2D_LOD(_FineSlices, ij, 0).r;
}

// Fine tiles blend into the coarse ground over _FineBlend metres at an outline no fine neighbour continues, and fade in
// over half a second (_FineFade, one entry per fine atlas slice, TileWorld.AdvanceFades). TileWorld.FineWeight is the CPU twin.
float _FineFade[32];
float _FineBlend;

float FineFadeAt(int2 ij)
{
    int dim = (int)_FineWindow.w;
    if (any(ij < 0) || any(ij >= dim)) return 0;
    int s = (int)LOAD_TEXTURE2D_LOD(_FineSlices, ij, 0).r;
    return s >= 0 ? _FineFade[s] : 0;
}

float FineOpen(float fadeNeighbour, float d) { return 1 - (1 - fadeNeighbour) * (1 - smoothstep(0, _FineBlend, d)); }

// How much of the fine tile shows: its fade times, near each side / corner, 1 where a faded-in neighbour continues it and
// down to 0 at a bare outline. Seen from either tile of a shared edge the product is the same, so the blend is seamless.
float FineWeight(int slice, int2 ij, float2 local)
{
    float w = _FineFade[slice];
    float s = _FineWindow.z, b = _FineBlend;
    float2 hi = s - local;
    if (min(min(local.x, local.y), min(hi.x, hi.y)) >= b) return w;
    int sx = local.x < b ? -1 : (hi.x < b ? 1 : 0), sy = local.y < b ? -1 : (hi.y < b ? 1 : 0);
    float dx = sx < 0 ? local.x : hi.x, dy = sy < 0 ? local.y : hi.y;
    if (sx != 0) w *= FineOpen(FineFadeAt(ij + int2(sx, 0)), dx);
    if (sy != 0) w *= FineOpen(FineFadeAt(ij + int2(0, sy)), dy);
    if (sx != 0 && sy != 0) w *= FineOpen(FineFadeAt(ij + int2(sx, sy)), sqrt(dx * dx + dy * dy));
    return w;
}

float2 TileUV(float2 local, float cell) { return (local / cell + 0.5) / _AtlasParams.x; }

// Ground height and the carve mask (1 on a road's / pad's flat band): the 1 m tiles along the roads blended into the 8 m
// tiles by FineWeight (stream.js sample() took the fine tile outright: a step at every fine outline).
// found = 0 where nothing is loaded yet (the clipmap clips those pixels).
float GroundHeightMask(float2 wxz, out float found, out float mask)
{
    float2 local, cl; int2 ij;
    float w = 0, hf = 0, mf = 0;
    int slice = FineTile(wxz, local, ij);
    if (slice >= 0)
    {
        float2 uv = TileUV(local, _AtlasParams.z);
        mf = AtlasMask(_MaskFine, uv, slice);
        hf = AtlasHeight(TEXTURE2D_ARRAY_ARGS(_HeightsFine, sampler_HeightsFine), uv, slice);
        w = FineWeight(slice, ij, local);
        if (w >= 1) { found = 1; mask = mf; return hf; }
    }
    int cs = CoarseTile(wxz, cl);
    if (cs >= 0)
    {
        found = 1;
        float2 uv = TileUV(cl, _AtlasParams.y);
        float mc = AtlasMask(_MaskCoarse, uv, cs);
        float hc = AtlasHeight(TEXTURE2D_ARRAY_ARGS(_HeightsCoarse, sampler_HeightsCoarse), uv, cs);
        mask = lerp(mc, mf, w);
        return lerp(hc, hf, w);
    }
    found = slice >= 0 ? 1 : 0; mask = mf;
    return hf;
}

// ---- The edge of the streamed world (DETAIL RANGE NEAR, tasks/plan_20261216_phone_memory.md) -------------------------------
// Past the loaded coarse tiles the far terrain (Resources/Far/TerrainFar.shader, 163.84 m samples) draws the ground; at the border
// the near ground stood up to ~12 m off it. Over _RallyEdgeBand metres next to a coarse tile that is not loaded, the ground (and
// everything that reads GroundHeight, and roads, houses and solids by RallyEdgeShift) is blended to the far height as the far terrain
// draws it (minus the earth's curvature from the camera), reaching it at the border. 0 = off (no far terrain). The car is never in
// the band: loaded tiles reach >= 650 m round it (TileScheduler), so physics (CPU heights, colliders) is not blended.
#define FAR_DIM 768.0   // FarTerrain.Dim
TEXTURE2D(_FarHeights); SAMPLER(sampler_FarHeights);
float4 _FarMap;         // world xz of the reference sample, its texel (FarTerrain.Render)
float4 _FarBounds;      // world xz min / max of the valid samples
// Where the mountain's plants come down to the shore in the north (World/HeathLine): 8 x 8 nodes 8 km apart round the camera, 0..1; _HeathMap: world xz of the first, 1 / 8000, 1 where any is over 0.
float4 _HeathNodes[16], _HeathMap;
float RallyHeathNode(int k) { return _HeathNodes[k >> 2][k & 3]; }
float RallyHeathShare(float2 wxz)
{
    float share = 0;
    UNITY_BRANCH if (_HeathMap.w > 0.5)
    {
        float2 t = clamp((wxz - _HeathMap.xy) * _HeathMap.z, 0, 6.999), c = floor(t), f = t - c;
        int k = (int)c.y * 8 + (int)c.x;
        share = lerp(lerp(RallyHeathNode(k), RallyHeathNode(k + 1), f.x), lerp(RallyHeathNode(k + 8), RallyHeathNode(k + 9), f.x), f.y);
    }
    return share;
}
float4 _FarLines;       // tree line (m), unused, curvature (1 - k) / 2R, sample spacing (m)
float _RallyEdgeBand;

float FarHeight(float2 wxz)
{
    float2 t = (wxz - _FarMap.xy) / _FarLines.w + _FarMap.zw;
    return SAMPLE_TEXTURE2D_LOD(_FarHeights, sampler_FarHeights, (t + 0.5) / FAR_DIM, 0).r;
}

bool CoarseLoaded(int2 ij)
{
    int dim = (int)_CoarseWindow.w;
    if (any(ij < 0) || any(ij >= dim)) return false;
    return LOAD_TEXTURE2D_LOD(_CoarseSlices, ij, 0).r >= 0;
}

// 0 inside, rising to 1 at a side or corner of the loaded coarse tiles that borders one not loaded. CPU twin: PreviewEdge.EdgeWeight.
float EdgeWeight(float2 wxz)
{
    float b = _RallyEdgeBand;
    if (b <= 0) return 0;
    float2 rel = wxz - _CoarseWindow.xy;
    float s = _CoarseWindow.z;
    int2 ij = (int2)floor(rel / s);
    float2 local = rel - (float2)ij * s, hi = s - local;
    if (min(min(local.x, local.y), min(hi.x, hi.y)) >= b) return 0;
    int sx = local.x < b ? -1 : (hi.x < b ? 1 : 0), sy = local.y < b ? -1 : (hi.y < b ? 1 : 0);
    float dx = sx < 0 ? local.x : hi.x, dy = sy < 0 ? local.y : hi.y;
    float w = 0;
    if (sx != 0 && !CoarseLoaded(ij + int2(sx, 0))) w = max(w, 1 - dx / b);
    if (sy != 0 && !CoarseLoaded(ij + int2(0, sy))) w = max(w, 1 - dy / b);
    if (sx != 0 && sy != 0 && !CoarseLoaded(ij + int2(sx, sy))) w = max(w, 1 - sqrt(dx * dx + dy * dy) / b);
    return smoothstep(0, 1, saturate(w));
}

// The far terrain's drawn height at wxz (curvature from the camera), or false where it has no data.
bool FarDrawn(float2 wxz, out float h)
{
    h = FarHeight(wxz);
    if (any(wxz < _FarBounds.xy) || any(wxz > _FarBounds.zw) || h < -1000) return false;
    float d = distance(wxz, _WorldSpaceCameraPos.xz);
    h -= _FarLines.z * d * d;
    return true;
}

// The drawn ground: the loaded tiles' height, blended to the far terrain at the edge (above).
float EdgeBlend(float2 wxz, float h)
{
    float t = EdgeWeight(wxz);
    float f;
    if (t <= 0 || !FarDrawn(wxz, f)) return h;
    return lerp(h, f, t);
}

float GroundHeight(float2 wxz, out float found)
{
    float mask;
    float h = GroundHeightMask(wxz, found, mask);
    return found > 0.5 ? EdgeBlend(wxz, h) : h;
}

// Metres to add to a world position's height so a road, house or other solid built on the tiles' ground follows the drawn ground
// at the edge (0 elsewhere): the same blend applied to the ground under it.
float RallyEdgeShift(float2 wxz)
{
    if (EdgeWeight(wxz) <= 0) return 0;
    float found, mask;
    float h = GroundHeightMask(wxz, found, mask);
    return found > 0.5 ? EdgeBlend(wxz, h) - h : 0;
}

// A road's drawn height at the edge: shifted with the ground, and pulled onto it (at most 0.1 m over) as the blend nears the border,
// so a road on an embankment, in a cutting or on an uncarved stretch ends on the far terrain too. CPU twin: PreviewEdge.RoadDrawn.
float RallyEdgeRoad(float2 wxz, float y)
{
    float t = EdgeWeight(wxz);
    if (t <= 0) return y;
    float found, mask;
    float h = GroundHeightMask(wxz, found, mask);
    if (found < 0.5) return y;
    float b = EdgeBlend(wxz, h);
    return lerp(y + (b - h), b + clamp(y - h, 0, 0.1), t);
}

// Ground layer weights of the coarse tile under a point (LandcoverSplat order: s0 = conifer floor, birch floor,
// field, rock; s1 = heath, bog, snow, sand; grass = remainder) and the carve mask. The weights are looked up at
// wxz + splatOffset (the caller jitters them so 16 m texel edges do not show), the mask at wxz itself: from the 1 m
// tile where there is one (smooth road edges), else from the 8 m coarse tile.
void GroundCover(float2 wxz, float2 splatOffset, out float4 s0, out float4 s1, out float mask)
{
    float2 local;
    s0 = 0; s1 = 0; mask = 0;
    int slice = CoarseTile(wxz, local);
    if (slice < 0) return;
    float2 fl; int2 fij;
    int fs = FineTile(wxz, fl, fij);
    mask = AtlasMask(_MaskCoarse, TileUV(local, _AtlasParams.y), slice) * 0.35;   // coarse: a faint verge tone only (its flat band is widened, TileWorld.Carve)
    if (fs >= 0) mask = lerp(mask, AtlasMask(_MaskFine, TileUV(fl, _AtlasParams.z), fs), FineWeight(fs, fij, fl));   // TileWorld.VergeMaskAt
    float2 jl;
    int js = CoarseTile(wxz + splatOffset, jl);
    if (js < 0) { js = slice; jl = local; }
    float2 uv = jl / _CoarseWindow.z;
    s0 = SAMPLE_TEXTURE2D_ARRAY_LOD(_SplatAtlas, sampler_SplatAtlas, uv, js, 0);
    s1 = SAMPLE_TEXTURE2D_ARRAY_LOD(_SplatAtlas2, sampler_SplatAtlas, uv, js, 0);
}

// Crown cover 0..1 of the coarse tile under a point (the cover texture's G, LandcoverSplat.Decode: what the tree scatter
// reads), bilinear over its 16 m texels; 0 where nothing is loaded. The clipmap uses it for the forest's far canopy tone.
float GroundCrown(float2 wxz)
{
    float2 local;
    int slice = CoarseTile(wxz, local);
    if (slice < 0) return 0;
    return SAMPLE_TEXTURE2D_ARRAY_LOD(_CoverAtlas, sampler_CoverAtlas, local / _CoarseWindow.z, slice, 0).g;
}

// The closed canopy past the dense wood (&canopy=1, a trial, 31 Dec 2026): how high its surface lies over the ground, 0 in open land and thin wood. x, y the distances between which it
// rises, z its share of the stand's top height (the far trees stand in it and look out), w 1 on. Drawn only: the car's ground, roads, houses and water know nothing of it.
float4 _CanopyLift;
float CanopyHeight(float2 wxz)
{
    float2 local;
    int slice = CoarseTile(wxz, local);
    if (slice < 0) return 0;
    float2 uv = local / _CoarseWindow.z;
    float crown = SAMPLE_TEXTURE2D_ARRAY_LOD(_CoverAtlas, sampler_CoverAtlas, uv, slice, 0).g;
    uint w, t, n; _CoverAtlas.GetDimensions(w, t, n);
    float code = fmod(round(LOAD_TEXTURE2D_ARRAY(_CoverAtlas, min((int2)(uv * w), (int)w - 1), slice).r * 255), 64);   // LandcoverSplat: species x 64 + height code (0.75 m)
    float top = code > 0.5 ? code * 0.75 : 12;
    return top * _CanopyLift.z * smoothstep(0.35, 0.7, crown) * (0.8 + 0.4 * frac(sin(dot(floor(wxz / 8), float2(12.9898, 78.233))) * 43758.5453));
}
float CanopyRise(float2 wxz, float2 eye) { return _CanopyLift.w > 0.5 ? smoothstep(_CanopyLift.x, _CanopyLift.y, distance(wxz, eye)) : 0; }
#endif
