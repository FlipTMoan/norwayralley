// The season's snow cover and bare deciduous trees at a world height (Core/SnowCover.ShaderParams, set once a second by
// GameController.Snow): t = min(x + y * max(h, 0), z); cover = smoothstep01(t), leafless = smoothstep01(t + w).
// Unset (all zero) = no snow, leaves on. C# twins: SnowCover.CoverFromParams / LeaflessFromParams (EditMode tests).
// The trees' bareness: RallyLeafOff (LeafSeason.hlsl, Core/TreeWinter).
#ifndef RALLY_SNOW_SEASON_INCLUDED
#define RALLY_SNOW_SEASON_INCLUDED
float4 _SnowSeason;
float RallySnowT(float h) { return min(_SnowSeason.x + _SnowSeason.y * max(h, 0), _SnowSeason.z); }
float RallySnowCover(float h) { return smoothstep(0, 1, RallySnowT(h)); }
float RallyLeafless(float h) { return smoothstep(0, 1, RallySnowT(h) + _SnowSeason.w); }
// Snow load on the tree crowns (Core/TreeWinter.SnowLoad, set with _SnowSeason): x = the load factor for the date and weather;
// times the ground cover at the tree's height, so nothing where no snow lies. Unset = no load.
float4 _TreeSnow;
float RallyTreeSnow(float h) { return RallySnowCover(h) * _TreeSnow.x; }
// The snow line (Core/SnowLine by date and latitude, eased by GameController.Snow): above it the mountains are white whatever the
// season's window says (2200 m in the south in July, 600 m in winter). Unset (0) = no line. RallyLineSnow: the cover above it with
// a ragged edge (noise 0..1 moves it ±80 m) and not on faces steeper than ~45° — TerrainClipmap and TerrainFar use the same rule.
float _SnowLineM;
float RallySnowLine() { return _SnowLineM > 0 ? _SnowLineM : 1e5; }
float RallyLineSnow(float h, float noise, float slope) { return saturate((h - RallySnowLine() + (noise - 0.5) * 160) / 60) * saturate(1.2 - slope * 2); }
#endif
