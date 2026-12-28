// Birch leaf season (Core/LeafSeason.ShaderParams, set with _SnowSeason by GameController.Snow): s(h) = x + y * max(h, 0) in
// units of 30 days from the season's event at world height h (m a.s.l.); z = 1 autumn (event: the colour turn), 0 spring
// (event: leaf-out); w = 1 when set (all zero = no season: summer leaves). Colour = autumn yellow (z 1) or spring's fresh
// green (z 0), 0..1; bare = leaves fallen (autumn, 20 days after the turn) or not out yet (spring). Rally/Tree: bare = max(this,
// snow cover) all year. Rally/TerrainClipmap's far birch canopy follows it too. shift moves one tree a
// few days. C# twins: LeafSeason.ColourFromParams / BareFromParams (EditMode tests).
#ifndef RALLY_LEAF_SEASON_INCLUDED
#define RALLY_LEAF_SEASON_INCLUDED
#include "SnowSeason.hlsl"
float4 _LeafSeason;
float RallyLeafS(float h) { return _LeafSeason.x + _LeafSeason.y * max(h, 0); }
float RallyLeafColour(float h, float shift) { return _LeafSeason.w * smoothstep(0, 1, RallyLeafS(h) + shift + 0.5 + (1 - _LeafSeason.z) * (25.0 / 30)); }
float RallyLeafBare(float h, float shift) { return _LeafSeason.w * smoothstep(0, 1, RallyLeafS(h) + shift + 0.5 - _LeafSeason.z * (20.0 / 30)); }
// The mountain heath and the bogs are grey-green all July, turn from about mid August and are rust by the end of it (at 900 m in the south; 2026-12-26; photos: Rv7
// on 31 July, Trollstigen, 850 m, on 31 August),
// and the grass is drier and yellower from late July on (0 at midsummer, 1 in August, half when the birches turn: the autumn rain greens it again). Both 0 without a season.
#define RALLY_HEATH_AUTUMN float3(1.52, 0.93, 0.50)
float RallyHeathAutumn(float h) { return 0.75 * _LeafSeason.w * _LeafSeason.z * smoothstep(-0.65, 0, RallyLeafS(h)); }
float RallyLateSummer(float h) { float s = RallyLeafS(h); return _LeafSeason.w * _LeafSeason.z * smoothstep(-2.6, -1.4, s) * (1 - 0.6 * smoothstep(-0.8, 0.2, s)); }
// Fresh summer grass: greener while it grows (June and July), most on the coast and in the north (_GrassFresh, VergeLayer: 0 dry inland … 1 oceanic).
float _GrassFresh;
float3 RallyFreshGrass(float h) { return lerp(float3(1, 1, 1), float3(0.86, 1.01, 1.0), (0.35 + 0.65 * _GrassFresh) * (1 - RallyLateSummer(h))); }
// A sward is not a flat matt surface: it is blades standing in the light. The sun reaches round them (a wrapped cosine, the verge plants' own), and seen along the
// ground, as from a car, one sees their lit sides and not the soil and shade between them that a satellite looks down on. up: the view direction's y (1 from above).
float RallySwardSun(float ndl) { return saturate(ndl * 0.6 + 0.4); }
float RallySwardGraze(float up) { float a = 1 - saturate(up); return 1 + 0.45 * a * a; }
// Open grass towards and above the tree line is mountain pasture, not a lawn: how much of it (0..0.9) shows as heath (2026-12-26; the map calls most unmapped
// open ground grass). The tree line is the latitude's (0 = not known: none), 250 m lower on the coast, and by heath (RallyHeathShare) down to under the sea on the outer coast of the north. noise 0..1
// moves the edge ±60 m. Fields keep their colour. C# twin: HeathLine.Alpine.
float RallyAlpine(float h, float treeLine, float heath, float noise)
{
    float edge = lerp(treeLine - 250 * _GrassFresh, -150, heath);
    return treeLine > 1 ? 0.9 * smoothstep(min(0.55 * edge, edge - 63), edge + 40, h + (noise - 0.5) * 120) : 0;
}
// Deciduous trees and bushes bare (Core/TreeWinter.LeafOff, C# twin LeafOffFromParams): the leaf calendar or snow on the
// ground (a third of full cover), whichever comes first. Without a leaf season (editor previews) the winter window's leafless.
float RallyLeafOff(float h, float shift)
{
    return _LeafSeason.w > 0 ? max(RallyLeafBare(h, shift), saturate(RallySnowCover(h) * 3)) : RallyLeafless(h);
}
#endif
