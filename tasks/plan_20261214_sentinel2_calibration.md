# Plan: calibrate the ground palettes against Copernicus Sentinel-2 (2026-12-14)

Status: PLAN ONLY. Nothing downloaded, no code changed. Owner approved Sentinel-2 (instead of Esri, whose terms forbid
derived data) for **calibration only**: the game never drapes imagery; we derive reference colours per land class, region
and month, and tune the existing palette constants against them. Skills: `texture-norwegian-landscapes` (ground rules,
check near and far), `test-driving-game` (tests, PreviewShots), `keep-game-changelog` (CHANGES.md), `plan-game-assets`
(provenance). Builds on `tasks/report_20261214_scenic_compare.md` (photo-vs-render: exposure/haze dominated; this plan
isolates the *albedo* half of that problem, which photos cannot separate from light).

## 0. Assumptions and open questions (ask owner)
- A1. Compare in **linear albedo space**, not tonemapped pixels. S-2 L2A BOA reflectance (0–1, after atmospheric
  correction) is close to the shader's linear `albedo` (URP linear colour space). Tonemapping/exposure are calibrated by the
  photo comparison, not here. sRGB/tonemapped swatches are made only for the report, through the game's own curve.
- A2. Nadir 10–20 m reflectance includes canopy, shadows between trees and mixed pixels; the shader's near ground is the
  *floor under* the trees (trees are separate meshes). So: forest classes calibrate the **far canopy** colours
  (`TerrainFar.shader` conifer/birch, `TerrainClipmap` `crownFar`/`birch`), not the conifer-floor texture. Open classes
  (grass, field, heath, bog, bare rock, snow, gravel) calibrate the near layers directly.
- A3. Targets are ±tolerance bands, not exact matches (art direction may stay brighter/greener for readability; any
  deliberate deviation is written down in the report).
- Q1. Data access route: Planetary Computer/Earth Search (anonymous, no account) vs Copernicus Data Space (free account,
  Sentinel Hub Statistical API does the masking and stats server-side). Recommendation below: **Earth Search COG windows**
  (no account, reproducible, everything local); CDSE Statistical API as fallback.
- Q2. Is the AR50 download (or SR16 raster) OK, or use only OSM landuse + DTM-derived classes already on disk?

## 1. Where the game's ground colours live (what we tune)
| What | File | Constants |
|---|---|---|
| Near ground texture layers 0–8 (grass, conifer floor, birch floor, field, rock, heath, bog, snow, gravel) | `unity/Assets/_Rally/Editor/GroundTextures.cs` `Sample()` and per-layer functions (`Grass`, `ConiferFloor`, `BirchFloor`, `Field`, `Rock`, `Heath`, `Bog`, `Snow`, `Gravel`) | `new Color(...)` base/dry/soil/moss colours (generated texture array, sRGB) |
| Near shader adjustments | `unity/Assets/_Rally/Runtime/World/Shaders/TerrainClipmap.shader` | heath olive shift (L==5), field `crop` tints, dormant straw (`*float3(1.32,1.04,0.55)`), crown darkening 0.24, `crownFar`, birch canopy `float3(0.085,0.115,0.045)`→autumn, verge tints, gravel band `float3(0.40,0.38,0.33)` |
| Far terrain (> ~900 m, the most visible area) | `unity/Assets/_Rally/Runtime/World/Resources/Far/TerrainFar.shader` | conifer `(0.035,0.060,0.030)`, birch `(0.085,0.115,0.045)`, heath `(0.15,0.15,0.085)–(0.22,0.22,0.17)`, rock `(0.19,0.19,0.18)`, ice `(0.72,0.80,0.87)`, snow `(0.80,0.82,0.86)` |
| Seasons | `Runtime/World/Shaders/SnowSeason.hlsl`, `LeafSeason.hlsl` | snow cover, leaf colour curve, dormant grass |
| Tonemapping/post (report swatches only) | `Runtime/World/WorldStyleSO.cs`, `Editor/SceneBuilder.cs` | look up the active tonemapper + exposure; reuse, do not change here |

Step 1 of implementation: an Editor dump `Editor/DumpGroundPalette.cs` (batch mode) writes the **effective mean linear
albedo per layer** (average of the generated texture array layer, after the shader's constant adjustments that are
position-independent) plus the far-shader constants to `~/rally-bake/review/s2cal/game_palette.json`. This is the "game"
side of the comparison, measured from the real assets, not copied by hand.

## 2. Data access (no full scenes; small windows only)
**Primary: Element84 Earth Search STAC** `https://earth-search.aws.element84.com/v1`, collection `sentinel-2-c1-l2a`
(Collection-1 reprocessed L2A, consistent BOA offset handling), COGs on public `s3://e84-earth-search-sentinel-data`
(HTTPS, anonymous). Read with `rasterio` windowed reads (HTTP range requests): bands B02, B03, B04 (10 m), B08 (10 m,
for NDVI checks), SCL (20 m). Only the window of each sample area is fetched.
Alternative: Microsoft Planetary Computer `sentinel-2-l2a` (needs free SAS token signing via `planetary-computer` pkg;
apply the −1000 BOA_ADD_OFFSET for processing baseline ≥ 04.00).
**Fallback: CDSE Sentinel Hub Statistical API** (`https://sh.dataspace.copernicus.eu/api/v1/statistics`, free account,
OAuth client): an evalscript masks with SCL and returns per-polygon percentiles per month as JSON – no imagery at all
leaves the server. Use if window reads are slow or the owner prefers zero imagery on disk.
Script: `bake/s2_calibrate.py` (new, offline tool, not part of the bundle bake), run with `python -I`, downloads into
its own empty dir `~/rally-bake/raw/s2cal/` (untrusted-data rule), cached per (area, scene).

## 3. Sample areas (≈ 30 windows, each 3 × 3 km = 300 × 300 px at 10 m)
Chosen so each region covers its main classes; coordinates fixed in `bake/s2cal_areas.json` (EPSG:25833, matching DTM10).
| Region | Areas (examples) | Classes covered |
|---|---|---|
| South / Østlandet | Hedmarken (farm + conifer), Telemark lowland forest, Sørlandet coast (Lindesnes skerries) | field, grass, conifer, mixed, bare coastal rock |
| West fjords | Sognefjord/Aurland, Hardanger Sørfjord (orchards), Geiranger/Trollstigen, Jæren (farmland) | steep rock, birch slopes, grass, field, scree, snow |
| Mountains | Hardangervidda (Rv7), Jotunheimen (Sognefjellet), Dovrefjell, Filefjell | heath, lichen heath, bog, bare rock, snow, glacier (Jostedal edge) |
| Trøndelag | Stjørdal/Værnes farmland, Røros (heath/pine), Namdalen forest | field, pine, bog, heath |
| Nordland | Saltfjellet, Helgeland coast, Lofoten (Reine) | birch, heath, rock, bog, coastal grass |
| Finnmark / Troms | Lyngen, Finnmarksvidda (Kautokeino), Varanger/Nordkapp | lichen heath, birch scrub, tundra, rock |
Several of these are the scenic-compare views (report §alignment), so both studies cross-check.

## 4. Time span and months
- Years: 2022–2025 (4 seasons per month gives enough clear observations at 60–70° N). Credit year = last year used.
- Months: all 12 attempted; expect no usable data Nov–Jan north of ~65° (polar night, sun < ~15°: skip scenes with
  `view:sun_elevation` < 15°, flag such months as "no reference" and keep the current palette).
- STAC filter: `eo:cloud_cover < 60` per scene (the window may be clear even when the tile is not), max ~6 scenes per
  area-month after window cloud check.

## 5. Cloud and quality masking (SCL)
Keep SCL classes 4 (vegetation), 5 (not vegetated), 6 (water – kept only for a water class), 11 (snow/ice); drop 0, 1,
2 (dark/topographic shadow), 3 (cloud shadow), 7–10 (unclassified, clouds, cirrus). Buffer cloud/shadow by 2 px (40 m).
Window rejected if < 40 % valid. Also drop pixels with terrain shadow from DTM (hillshade at the scene's sun < 0.25) and
slopes > 35° except for the rock/scree classes — steep north faces bias reflectance dark (no BRDF/topographic correction in
L2A). Optional: a simple C-correction from DTM10 for the rock class, reported both ways.

## 6. Classes and per-class statistics
Class map per pixel (10 m grid), from data already used by the game so the categories match the shader's layer weights:
OSM landuse/natural (local `~/rally-bake/raw/osm` gpkg: farmland, meadow, grassland, wetland, heath, bare_rock, scree,
glacier, beach), SR16 (NIBIO; conifer vs deciduous, crown cover) and/or AR50 (forest, bog, open firm ground, agriculture),
DTM10 for elevation band relative to the tree line used by the game (`_FarLines.x` rule) and slope.
Map each class to a game layer/constant: grass→L0, field→L3, rock/scree→L4, heath→L5, bog→L6, snow→L7, gravel (roads,
NVDB gravel surfaces, only wide ones)→L8, conifer/birch forest→far canopy constants. Pixels within 20 m of a class edge are
dropped (mixed pixels).
Stats per (class, region, month): pixel count, scene count, median and P25/P75 of B04/B03/B02 BOA reflectance, NDVI
median, and the same converted to linear-sRGB primaries (see §7). Output `~/rally-bake/review/s2cal/s2_stats.json` + CSV.

## 7. Reflectance → game colour
- Spectral bands to linear sRGB: B04 ≈ R (665 nm), B03 ≈ G (560 nm), B02 ≈ B (490 nm), with a fixed 3×3 matrix fitted
  once on known targets (snow ≈ 0.85 flat, the S-2 "true colour" literature) – first version: identity, documented as an
  approximation (band-vs-CIE mismatch inflates green saturation of vegetation ~10 %).
- Values are BOA reflectance = linear albedo, compared directly with the game's linear albedo (§1 dump).
- Report swatches: both linear albedo lit by a fixed neutral sun+sky (as the shader's `albedo * (light*ndl + ambient)` at
  noon, clear), then exposure + the game's tonemapper from `WorldStyleSO` (same operator, same exposure as PreviewScenic
  "clear"), then sRGB encode. Implemented in Python mirroring the C# curve; a unit test pins the Python curve to the C#
  one on 5 sample values.

## 8. Comparison report and tuning
`tasks/report_<date>_s2_palette.md` + sheets in `~/rally-bake/review/s2cal/`:
- Table per class × region × season (summer Jun–Aug, autumn Sep–Oct, spring Apr–May, winter where available): S-2 median
  (P25–P75) vs game, ΔE2000 in the lit+tonemapped swatch, and luminance ratio game/S-2.
- Swatch strips (S-2 vs game) per class; month curves for birch canopy (leaf colour/fall timing vs `LeafSeason.hlsl`)
  and dormant grass (spring straw vs the dormant formula), snow cover by month/elevation vs `SnowSeason.hlsl` (fraction of
  SCL=11 per elevation band – a bonus check of the snow-line rule).
- Proposed changes listed as constant → new value with reason; owner approves before any shader edit. Tuning order:
  far terrain (most screen area) → heath/rock/bog/grass/field → seasonal curves. After tuning: re-run PreviewScenic on the
  15 usable scenic views to confirm the photo ΔE did not worsen (aerial albedo right but scene wrong = exposure issue, not
  palette).
- No per-region palettes unless a class differs > ΔE 8 between regions consistently (simplicity first); if so, propose
  a small region lerp keyed on the existing bioclimate zones.

## 9. Tests
- Python (`bake/tests/test_s2_calibrate.py`): SCL mask keeps/drops the right classes; BOA offset applied for baseline
  ≥ 04.00; edge-buffer and class mapping on a tiny synthetic raster; tonemap mirror matches pinned C# values.
- EditMode `Tests/EditMode/World/GroundPaletteTests.cs`: freezes the approved targets – each layer's mean linear albedo
  (from the generated texture array) and the far-shader constants lie inside the approved band (stored in a small
  `GroundPaletteTargets` table with the S-2 source noted). Prevents later edits drifting from the calibration silently.
- Visual: PreviewShots before/after at the standard views (near and far, summer and autumn), per the skill's "check at
  both distances" rule.

## 10. Credits and docs (same change as the first tuned colour, per credit-data-sources memory)
Text: **"Contains modified Copernicus Sentinel data [2025]"** (year = last year of data used), processed by ESA/EU
(Copernicus licence, free use with attribution). Places:
- `README.md` "Data sources" (Sentinel-2 L2A via Earth Search/Element84 or CDSE, used only to calibrate ground colours,
  no imagery shipped) and Credits.
- `unity/Assets/_Rally/Runtime/UI/Hud.uxml` start-screen credits line (l.89) and help text (l.205): "· ground colours
  calibrated with modified Copernicus Sentinel data 2025".
- `bake/bake_global.py` `sources` dict: `sources["s2cal"] = "Contains modified Copernicus Sentinel data 2025 (ground palette calibration only)"`.
- If AR50 is used: "AR50 © NIBIO (NLOD)" in the same places.
- CHANGES.md entry, ARCHITECTURE.md (calibration tool box, offline), `texture-norwegian-landscapes` SKILL note, lessons.

## 11. Steps (checklist)
- [x] Owner approves downloads (below) and access route (Q1/Q2): Earth Search, downloads 1, 2, 4, 5; no AR50, no CDSE.
- [x] Game palette: done without Unity — `bake/s2cal/game_palette.py` measures GroundAlbedo.png + TerrainFar constants.
- [x] `bake/s2cal/areas.json`, `bake/s2cal/s2cal.py` + tests (scripts moved to bake/s2cal/).
- [ ] Run on 3 areas × 2 months first; inspect masks by eye (contact sheet of the RGB window + mask) before the full run.
- [x] Full run (742 windows); report_20261214_sentinel2_calibration.md. [ ] owner reviews proposed constants.
- [ ] Apply approved constants, GroundPaletteTests, PreviewShots + scenic re-check.
- [x] Credits/CHANGES (README, Hud.uxml, bake_global.py).

## Downloads awaiting approval
| # | What | Endpoint / file | Source / licence | Est. size |
|---|---|---|---|---|
| 1 | STAC searches (item metadata only) | `https://earth-search.aws.element84.com/v1/search` collection `sentinel-2-c1-l2a`, ~30 areas × 4 years × 12 months | Element84 Earth Search (metadata, open) | ~20–40 MB JSON total (cache) |
| 2 | Windowed COG reads B02, B03, B04, B08 (10 m) + SCL (20 m) | `https://e84-earth-search-sentinel-data.s3.us-west-2.amazonaws.com/sentinel-2-c1-l2a/...` (HTTP range requests) | ESA Copernicus Sentinel-2 L2A (Copernicus open licence, attribution) | per window ~0.4–0.8 MB (300×300×4 uint16 + SCL, plus COG header/overview fetches); ~30 areas × ~40 usable scenes ≈ 1200 windows → **~0.6–1 GB transferred, ~0.5 GB kept** in `~/rally-bake/raw/s2cal/` |
| 2b | (Alternative to 2) CDSE Statistical API | `https://sh.dataspace.copernicus.eu/api/v1/statistics` (+ free CDSE account, OAuth) | Copernicus Data Space Ecosystem | JSON only, < 10 MB; uses processing units of the free quota |
| 3 | AR50 land resource map (only if Q2 = yes) | NIBIO Kilden/GeoNorge "AR50" national FGDB/GeoPackage download (`https://kartkatalog.geonorge.no`, AR50) | NIBIO, NLOD | ~300–600 MB zip (whole Norway) or per-county ~10–50 MB × the ~10 counties of the areas |
| 4 | SR16 rasters for the sample windows (if not already reachable from the game's live SR16 source) | NIBIO SR16 WMS/WCS `https://wms.nibio.no/...` / `https://wcs.nibio.no` small windows | NIBIO, NLOD | ~30 windows × ~1 MB ≈ 30 MB |
| 5 | Python packages | `pystac-client`, `rasterio` (GDAL already used by bake), optional `planetary-computer` | PyPI | ~30 MB |
Not needed: full SAFE products (~800 MB each), Esri anything, Planetary Computer mosaics.
