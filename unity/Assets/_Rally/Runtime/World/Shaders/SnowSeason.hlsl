// The season's snow cover and bare deciduous trees at a world height (Core/SnowCover.ShaderParams, set once a second by
// GameController.Snow): t = min(x + y * max(h, 0), z); cover = smoothstep01(t), leafless = smoothstep01(t + w).
// Unset (all zero) = no snow, leaves on. C# twins: SnowCover.CoverFromParams / LeaflessFromParams (EditMode tests).
#ifndef RALLY_SNOW_SEASON_INCLUDED
#define RALLY_SNOW_SEASON_INCLUDED
float4 _SnowSeason;
float RallySnowT(float h) { return min(_SnowSeason.x + _SnowSeason.y * max(h, 0), _SnowSeason.z); }
float RallySnowCover(float h) { return smoothstep(0, 1, RallySnowT(h)); }
float RallyLeafless(float h) { return smoothstep(0, 1, RallySnowT(h) + _SnowSeason.w); }
#endif
