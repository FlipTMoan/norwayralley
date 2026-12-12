# Seasonal snow line and glaciers — 2026-12-11

Owner: "the limit in norway for snow in winther is about 2000m so rondane would acctually not have any snow" (read by the
lead as the summer snow line), extended: glaciers and permanent snow fields located (OSM natural=glacier) and drawn.

## Plan
- [x] Core/SnowLine.cs: pure line by date and latitude (summer ~2200 m at <=62 N, 130 m/deg lower north, >= 1000 m; spring
      melt 600 -> 900 -> 1600 -> summer; autumn summer -> 1500 -> 900 -> 600; north 1.5 days/deg later in spring, earlier in autumn)
- [x] EditMode tests (curve, continuity, north later, Rondane bare in July)
- [x] Shader global _SnowLineM (SnowSeason.hlsl, RallySnowLine / RallyLineSnow), set and eased by GameController.Snow;
      TerrainClipmap and TerrainFar use it with a noise edge (replaces the material's fixed _SnowLine)
- [x] Baked splat: height snow only above the summer line (permanent), glacier class -> full snow
- [x] LandcoverSplat: class Glacier (natural=glacier), no trees; VergeRules: no plants; glacier tint (blue-white, streaks,
      dirty margin) on the near terrain from the baked snow weight
- [x] Car: powder / OnSnow on glaciers and above the line (IGround side interface on TileWorld)
- [x] Data: glacier in OverpassQuery (ways + relations under the lake outline limit, Version bump) and bake_osm.py (osml;
      relations cut per cell and through nunataks with huge_pieces); TrackBake.Generator bump
- [x] Far: bundle group farice (coverage per far tile, GTDM) -> FarTerrain RG texture -> TerrainFar ice
- [x] Bake a few cells (Jostedalsbreen, Folgefonna, Jotunheimen) into a scratch overlay; screenshots
- [x] Docs: unity/README-world.md, CHANGES.md

## Review
- EditMode 974/975 (the one failure, CacheKeepTests quota, is the cache-keep agent's untracked work in progress); SnowLineTests 5,
  GlacierTests 5 pass. Dev build in a private clone (Build/WebDev), settings unchanged.
- Screenshots (July): Rondane bare from Venabygdsfjellet; Smørstabbreen white over bare Sognefjellet; Briksdalsbreen and a
  Folgefonna tongue white. May: white at 914 m (the season model, not the line). January: snow 100 % (lighting dark at 7° sun).
- Open: the published bundle needs a re-bake of osm/ and a farice/ bake; far ice not seen in a frame (tiles load, no view found).
