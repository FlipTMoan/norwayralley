# Winter look: snow on the ground, no verge plants, bare deciduous trees (2026-12-10)

Owner: "in winter time, there should not be plants along roads, and deciduous trees should not have leafs. The ground
should be covered by snow."

## Design
- One pure C# model, `Core/SnowCover.cs`, on WinterRoads' climate window (same centre 15 Feb, same half-length rule,
  same 0.8 share and ±15-day edge), so the road state and the ground agree: the ground's only difference is a higher cap
  (145 instead of 115 days) so high ground stays white longer than the road; ground ≥ road cover everywhere.
  `Leafless` = the same window widened by 40 days in autumn (leaf fall before the snow) and 15 days in spring.
- The window is linear in height for a fixed date/latitude/coast, so the GPU gets it as one global float4
  (`_SnowSeason`, `ShaderParams`) and evaluates cover/leafless per pixel from world y (absolute height). `FromParams`
  is the C# twin, tested against `Ground` / `Leafless`. Zero (unset) means no snow.
- GameController (new partial GameController.Snow.cs; one call line in GameController.Settings.UpdateWinter) sets it
  once a second from the scene date + car lat/coast, eased per frame (~3 s), so TIME changes apply without a reload.
- Shaders (new include `World/Shaders/SnowSeason.hlsl`):
  - TerrainClipmap: seasonal snow into the snow layer w[7], other layers scaled by (1 − snow); patchy by stable noise at
    the season edges; slopes steeper than ~45° keep their rock; verge earth/gravel tint and far flower drifts fade
    under snow; dormant (brown) grass tint while leafless and snow-free.
  - Verge: plants collapse (vertex) where snow covers them (per-plant hash vs cover → patchy), thinned and straw-brown
    while dormant; shadows follow (same vertex function).
  - Tree: `_Deciduous` (set by VegetationRenderer on birch / mountain birch / shrub copies): foliage thinned to a
    twig haze and recoloured purple-brown while leafless (cards, impostors' green texels, shadow/depth passes alike);
    seasonal snow on upper faces of all trees (conifers keep needles).
  - Roads: unchanged (asphalt stays).
- No extra passes, no new keywords, a few ALU per pixel.

## Steps
- [x] SnowCover.cs + EditMode tests
- [x] SnowSeason.hlsl + shader edits (terrain, verge, tree)
- [x] VegetationRenderer `_Deciduous`; GameController.Snow.cs + call
- [x] Help (Hud.uxml), SETTINGS roadInfo text, unity/README.md, README-world.md, CHANGES.md
- [x] EditMode suite; dev build; Chrome: Lillehammer Jan vs midday, Sognefjellet May, Bergen Jan

## Review (2026-12-10)
- EditMode 768/768 (8 new SnowCoverTests). Two dev builds (Build/WebDev copied to scratchpad winter/web, port 8098); before = the
  09:42 WebDev copy on 8097.
- Lillehammer 15 Jan: ground white, verges without plants, spruce dark green with a little snow, birches a purple-brown twig
  haze. TIME → MIDDAY in SETTINGS: green, leafy, flowers back within a few seconds, no reload.
- First build: far forested hills (beyond the 900 m tree draw distance) turned into plain snowfields; the green "forest" there had
  been the terrain's forest-floor tone. Fixed with a dark crown tone for forest land past 500–900 m under snow. Spruce looked
  khaki with 0.6 season snow: cut to 0.45 on the flattest faces only.
- Sognefjellet 15 May: heath and bog between the lakes white (lakes stay open water: not modelled). Bergen 15 Jan: patchy snow.
- Frame time not measured (shared Chrome's GL is ~1 s per synchronous call, lessons 2026-12-09); cost is ALU only: terrain two
  value-noise lookups + a few ops per pixel, verge one hash per vertex, trees one uniform branch + one hash (an extra impostor
  sample only for deciduous billboards).
- Not done: snow on roofs, snow banks, frozen lakes, falling snow; the road shoulder (Road.shader) stays gravel-coloured.
