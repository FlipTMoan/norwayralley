---
name: texture-norwegian-landscapes
description: Texture and colour Norway's ground in Grand Tour Norway - forest floor, fields, bog, bare rock, scree, snow fields, shores, fjord edges, verges and gravel - from real data (Kartverket DTM, NIBIO SR16, OSM landuse, Artsdatabanken bioclimate). Use when terrain tiles repeat, biome edges look painted on, tree/snow lines look wrong for the latitude, or shader and gameplay ground disagree.
---

# Norwegian landscape surfaces

_Updated 2026-12-16 (rules cleanup: canonical home of no holes and full-width rivers; snow moved to build-norwegian-weather)._

Every surface needs a physical reason that comes from data or from the terrain itself, sampled in the **same world
coordinates** the car, water and placement use (EPSG:25833 via `Core/Coords.cs`, floating origin). Nothing in the
look may depend on tile order or what else has loaded (lessons 2026-11-14).

## Where the ground comes from

| Input | Source | Code |
|---|---|---|
| Height, slope, exposure | Kartverket DTM: bundle GTDM cells (20.48 m + generated detail) and 1 m WCS tiles along the route | `Geo/Dem/BundleDem.cs`, `KartverketDem.cs`, `World/TerrainTile.cs`, `Clipmap.cs` |
| Forest species / crown cover | NIBIO SR16 (16 m), bundle group `cover` (`bake/bake_cover.py`) | `Geo/Bundle/CoverCell.cs`, `Geo/Landcover/Sr16Source.cs`, `Sr16Colours.cs`, `World/ScatterJob.cs` (tree line) |
| Fields, pasture, bog, built-up, water | OSM landuse/natural via Overpass or the bundle | `World/LandcoverSplat.cs` |
| Verge plants by region | Artsdatabanken bioclimatic zones/sections | `Geo/Bioclimate/Bioclimate.cs`, `World/Verges/VergeRules.cs`, `unity/Tools/bake_bioclimate.py` |
| The shader | splats, snow line, tree line, fine/coarse blend | `World/Shaders/TerrainClipmap.shader`, `TerrainGround.hlsl`, `World/WorldStyleSO.cs` (`SnowLineOffset`, `TreeLineOffset`, Retro/Realistic presets), textures from `Editor/GroundTextures.cs`, `ProcTex.cs` |

Possible richer inputs (check licence + CORS + bundle first): NIBIO AR5 land types (cultivated, forest, bog, bare
rock), Kartverket N50 land cover. Plan them in `tasks/`; bake through `bake/` like the other layers.

## Norwegian rules of thumb (verify numbers before hard-coding)

- **Tree line** falls with latitude and towards the coast: roughly 1000–1100 m in the southern interior, a few
  hundred metres in Finnmark and on the outer coast. Mountain birch forms the last belt; spruce dominates
  Østlandet/Trøndelag lowlands, pine on poor/dry soils and rock.
- **Above the tree line**: heath (dwarf birch, heather, lichen — pale grey-green), bare rock and scree on steep
  ground, snow fields lingering in hollows and north faces well into summer. Snow line from `Core/SnowLine` (by season; `LandcoverSplat.SnowLine(lat)` is its summer value).
- **Coast**: bare smoothed rock (svaberg) at the shore, seaweed/dark band in the tidal zone, no beach sand except
  where OSM says so. Fjords: steep sides, water right against rock or a narrow road shelf.
- **Farmland**: green leys, yellow grain on Østlandet/Trøndelag in late summer, stone heaps and fence lines.
- **Bog (myr)**: flat, brown-olive, tussocky, often in valley floors and on plateaus.

## Three scales of detail

- **Valley scale**: big patches follow data (SR16 cells, OSM polygons) and terrain (slope, height above water). A
  river bank should follow the river seen from across the valley.
- **Roadside scale**: break edges with low-frequency noise fixed in world space; keep the road, verge bands and
  shoulder continuous (`VergeRules` bands from the drawn shoulder edge).
- **Wheel scale**: grain, stones, needles; filter detail finer than a pixel. Gravel roads and verges differ from
  forest floor — `Editor/RoadTextures.cs`.

Shorelines: use signed height above the local water surface (`TileWorld.WaterAt`), blend wet → rock/gravel → dry over
overlapping bands; the waterline itself stays tied to the water mesh (`World/Water.cs`, `Water.shader`). Use triplanar
on steep banks and rock faces where a top-down projection stretches.

## Weather and season

Wet ground darkens and gets glossier; snow settles on up-facing, exposed ground, thinner on roads and under spruce.
Keep a persistent coverage value so snowfall can stop while snow stays. The season's snow cover and snow line exist
(`GameController.Snow`, `SnowSeason.hlsl`); weather and its state: `build-norwegian-weather`.

## Check at both distances

Low sun (Norwegian noon is low; `SkyAndTime`), then from high up until roads are a few pixels wide: repeated tile
outlines, sparkling gravel, grass on cliffs, trees above the tree line, snow below it in summer. Pan across tile seams
(`TileWorld.Stitch`, `FineWeight`) and reload: patches must not move. Check the WebGL 2 path too (`GpuCaps.ForceNoCompute`,
`PreviewShots -previewNoCompute`). Keep legacy-js's vertex-coloured retro ground (`src/landcover.js`, `src/terrain.js`)
consistent in *colour meaning* only.

## No holes in the ground (owner rule, 2026-12-15; canonical)

No holes anywhere: an unknown height is NaN (skip, wait, or blend over what is known), never 0 ("the sea"); road ground is held
loaded for the whole build and a read of a missing tile is counted; a carve is never deeper than the feature drawn in it and is
always covered (water surface, road, tube); no gaps at tile/LOD seams. A river bed lowered under water has that water drawn:
flowing water areas that run down a valley are drawn **full width** down the slope (`Water.AddSloped`; this replaced the
2026-12-09 rule that left sloped areas to their centre-line ribbons, lessons 2026-12-15). Survey before "done" on any terrain,
carve, water, road-ground or streaming change: `PreviewShots -previewPits` (`Editor/PreviewPits.cs`, `pits.txt`: drawn ground
> 3 m under both the natural DTM and any water over it, outside tunnels, decks and road cut slopes) in the 13 survey areas + the
reported spots; the target is 0 (open 2026-12-16: small holes remain in every area, and the Tretten wedges are not detected;
`tasks/test_spots.md`).

Snow on roads and the car: `build-norwegian-weather` ("Snow on and beside the road").

## Project rules

Plan in `tasks/plan_<yyyymmdd>_<topic>.md`, read `tasks/lessons.md`. Shots you have looked at prove pixels; tests prove
rules (`Tests/EditMode/World`). Update `unity/README-world.md` ("Trees and ground from the overlays"), ARCHITECTURE,
CHANGES. Never `git add -A`. More: `.claude/skills/README.md#project-rules`.

_Adapted from `texture-3d-game-landscapes` in MengTo/Skills, MIT © 2026 Meng To — see `.claude/skills/LICENSES/`._
