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
// Deciduous trees and bushes bare (Core/TreeWinter.LeafOff, C# twin LeafOffFromParams): the leaf calendar or snow on the
// ground (a third of full cover), whichever comes first. Without a leaf season (editor previews) the winter window's leafless.
float RallyLeafOff(float h, float shift)
{
    return _LeafSeason.w > 0 ? max(RallyLeafBare(h, shift), saturate(RallySnowCover(h) * 3)) : RallyLeafless(h);
}
#endif
