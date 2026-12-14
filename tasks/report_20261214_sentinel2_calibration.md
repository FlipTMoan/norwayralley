# Ground palette vs Sentinel-2 (2026-12-14)

Plan: `tasks/plan_20261214_sentinel2_calibration.md`. Contains modified Copernicus Sentinel data 2023–2025.
The proposed values (§4) were approved and applied on 2026-12-14 (see §5).

## What was run
- **Sentinel-2 L2A** (Collection 1, Element84 Earth Search), 20 windows of 3×3 km at 10 m (EPSG:25833) in 6 regions
  (`bake/s2cal/areas.json`), Mar–Oct 2023–2025, scenes with sun > 15° and tile cloud < 60 %, up to 2 usable windows
  per area and month (≥ 40 % clear after SCL masking). **742 windows**, 381 MB kept in `~/rally-bake/raw/s2cal/windows`
  (STAC lists 1.7 MB in `stac/`). Lofoten had only 1 usable window (cloud); Lyngen, Geiranger and Aurland had fewer.
- **Masking**: SCL 4/5 kept (11 = snow class), clouds, cirrus and cloud shadow dropped with a 40 m buffer, dark/topographic
  shadow dropped. No slope or terrain-shadow filter from the DTM (not done: DTM10 is zipped; SCL 2 covers the darkest shadow).
- **Classes**: SR16 from the game's own source (NIBIO WMS `wms.nibio.no/cgi-bin/sr16`, `Sr16Source.cs`; serves 300×300
  windows fine, 412 KB) for conifer/deciduous (crown ≥ 0.5); OSM landuse/natural from the local gpkg (field, grass, heath,
  bog, rock, glacier) where the crown is < 0.25; in the mountain and Finnmark regions unmapped open land is `open_fjell`
  (OSM maps heath almost nowhere: the heath class got no pixels). Pixels within 20 m of a class edge dropped.
- **Game side** (`bake/s2cal/game_palette.py`): mean linear albedo per frame of `Settings/Terrain/GroundAlbedo.png`
  (the GroundTextures.cs array, with the shader's heath olive shift) and the TerrainFar.shader constants.
- ΔE2000 is between swatches lit as clear noon (albedo × 2.0) through ACES (Narkowicz fit of the URP ACES mode, no post
  exposure) in sRGB. "lum" is the linear-luminance ratio game / S-2.
- Tools: `bake/s2cal/s2cal.py` (search, sr16, osm, windows, stats), `report.py`, tests `test_s2cal.py` (6 pass).

## Summer (Jun-Aug), all regions: Sentinel-2 vs game (linear albedo)

| S-2 class | areas | pixels | S-2 median R,G,B | NDVI | game colour | game R,G,B | lum game/S-2 | ΔE2000 (lit, ACES) |
|---|---|---|---|---|---|---|---|---|
| conifer | 9 | 758207 | [0.02, 0.035, 0.019] #1f331e | 0.85 | far_conifer | [0.035, 0.06, 0.03] #334f2d | 1.73 | 9.3 |
| deciduous | 14 | 543962 | [0.029, 0.054, 0.03] #2b482e | 0.87 | far_birch | [0.085, 0.115, 0.045] #657a3f | 2.22 | 19.6 |
| field | 9 | 2059054 | [0.048, 0.069, 0.036] #425735 | 0.79 | field | [0.14, 0.188, 0.027] #889d29 | 2.68 | 30.1 |
| grass | 4 | 82778 | [0.044, 0.067, 0.03] #3e552e | 0.80 | grass | [0.079, 0.122, 0.02] #607e1f | 1.78 | 17.1 |
| bog | 10 | 157448 | [0.055, 0.056, 0.038] #4a4a36 | 0.63 | bog | [0.151, 0.102, 0.028] #8e712b | 1.98 | 22.3 |
| rock | 2 | 73158 | [0.092, 0.089, 0.075] #6a685c | 0.13 | rock | [0.201, 0.19, 0.164] #a29e94 | 2.15 | 20.5 |
| rock | 2 | 73158 | [0.092, 0.089, 0.075] #6a685c | 0.13 | far_rock | [0.19, 0.19, 0.18] #9e9e9a | 2.14 | 20.7 |
| glacier | 2 | 529 | [0.297, 0.26, 0.2] #bcb3a2 | 0.02 | far_ice | [0.72, 0.8, 0.87] #e3e6e9 | 2.99 | 15.6 |
| snow | 12 | 2528895 | [0.593, 0.606, 0.599] #dddedd | 0.09 | snow | [0.696, 0.752, 0.83] #e2e5e7 | 1.24 | 2.3 |
| snow | 12 | 2528895 | [0.593, 0.606, 0.599] #dddedd | 0.09 | far_snow | [0.8, 0.82, 0.86] #e6e7e8 | 1.36 | 2.3 |
| open_fjell | 7 | 4132140 | [0.076, 0.077, 0.057] #5d5e4c | 0.41 | heath | [0.067, 0.065, 0.036] #555334 | 0.84 | 6.4 |
| open_fjell | 7 | 4132140 | [0.076, 0.077, 0.057] #5d5e4c | 0.41 | far_heath | [0.185, 0.185, 0.128] #9c9c81 | 2.40 | 24.3 |

## By season (all regions), S-2 median R,G,B

| class | spring | summer | autumn | march |
|---|---|---|---|---|
| conifer | [0.023, 0.033, 0.018] #24311c | [0.02, 0.035, 0.019] #1f331e | [0.017, 0.025, 0.016] #1a2719 | [0.026, 0.035, 0.026] #273327 |
| deciduous | [0.049, 0.062, 0.043] #44503d | [0.029, 0.054, 0.03] #2b482e | [0.028, 0.037, 0.016] #2a361a | [0.061, 0.054, 0.046] #4f4840 |
| field | [0.09, 0.084, 0.057] #69644c | [0.048, 0.069, 0.036] #425735 | [0.068, 0.073, 0.041] #575a3a | [0.097, 0.079, 0.053] #6e6048 |
| grass | [0.111, 0.098, 0.063] #776f52 | [0.044, 0.067, 0.03] #3e552e | [0.046, 0.067, 0.03] #40552c | [0.138, 0.101, 0.068] #877156 |
| heath | – | – | – | – |
| bog | [0.081, 0.06, 0.046] #614f40 | [0.055, 0.056, 0.038] #4a4a36 | [0.066, 0.053, 0.038] #554737 | [0.088, 0.062, 0.05] #675145 |
| rock | [0.223, 0.252, 0.25] #a9b1b1 | [0.092, 0.089, 0.075] #6a685c | [0.093, 0.087, 0.073] #6b675b | [1.094, 1.03, 0.962] #eeedeb |
| glacier | – | [0.297, 0.26, 0.2] #bcb3a2 | [0.514, 0.532, 0.552] #d7d9da | – |
| snow | [0.787, 0.801, 0.805] #e6e6e7 | [0.593, 0.606, 0.599] #dddedd | [0.649, 0.654, 0.672] #e0e0e1 | [0.76, 0.763, 0.773] #e5e5e6 |
| open_fjell | [0.093, 0.082, 0.071] #6b6259 | [0.076, 0.077, 0.057] #5d5e4c | [0.083, 0.074, 0.057] #635c4b | [0.971, 0.951, 0.934] #ebebeb |

## Summer by region, S-2 median R,G,B (pixels)

| class | south | west | mountains | trondelag | nordland | finnmark |
|---|---|---|---|---|---|---|
| conifer | [0.022, 0.035, 0.021] (338409) | [0.028, 0.045, 0.03] (35211) | – | [0.018, 0.034, 0.017] (334273) | [0.016, 0.029, 0.013] (50314) | – |
| deciduous | [0.019, 0.038, 0.02] (31013) | [0.031, 0.058, 0.034] (393542) | – | [0.02, 0.038, 0.018] (50448) | [0.024, 0.046, 0.021] (56598) | [0.028, 0.049, 0.025] (12361) |
| field | [0.053, 0.066, 0.037] (700576) | [0.042, 0.071, 0.035] (699283) | – | [0.049, 0.07, 0.036] (641849) | – | [0.056, 0.071, 0.039] (17346) |
| grass | [0.043, 0.063, 0.038] (1520) | [0.036, 0.064, 0.03] (6938) | – | [0.045, 0.067, 0.03] (74320) | – | – |
| heath | – | – | – | – | – | – |
| bog | [0.043, 0.049, 0.031] (6168) | [0.064, 0.066, 0.039] (710) | [0.059, 0.059, 0.041] (56214) | [0.06, 0.056, 0.037] (24053) | [0.05, 0.05, 0.036] (14340) | [0.051, 0.054, 0.036] (55963) |
| rock | – | – | – | – | [0.008, 0.015, 0.014] (98) | [0.092, 0.089, 0.075] (73060) |
| glacier | – | – | [0.345, 0.301, 0.232] (423) | – | – | [0.108, 0.1, 0.071] (106) |
| snow | – | [0.343, 0.346, 0.338] (358690) | [0.697, 0.712, 0.705] (1618055) | – | [0.141, 0.135, 0.128] (87236) | [0.508, 0.524, 0.522] (464914) |
| open_fjell | – | – | [0.089, 0.086, 0.066] (1853191) | – | – | [0.065, 0.07, 0.05] (2278949) |

## Reading the numbers (caveats)
1. A 10 m pixel seen from above includes the shadows in the grass, between crowns and between stones. A texture is the
   lit surface. Satellite medians of vegetation and rock therefore run darker than a ground-level albedo, roughly 10–30 %
   by the literature on canopy shadow. A game/S-2 ratio of ~1.2 would be fine; **2–2.7 is not**.
2. The near layers' means include the texture's own shading (stones, soil); the shader then darkens forest ground under
   crowns (−24 %) and adds macro noise (mean ~1). The comparison holds for averages, not for the look of one texture.
3. Small samples: rock (2 Finnmark areas), glacier (529 px, dirty summer ice by the edge), grass (4 areas). March "rock"
   and "open_fjell" > 0.9 are snow the SCL called rock: ignore. Heath (OSM) has no sample; open_fjell stands in.
4. The scenic photo comparison (`report_20261214_scenic_compare.md`) found overcast and twilight scenes too dark: that
   was exposure (now fixed in SceneLook). It is not evidence that albedo is too dark: the albedo is about 2× too bright,
   and the exposure that hid it was tuned with these too-bright colours.

## Findings
- **Snow** matches (ΔE 2.3; the game's blue tint is ~10 % bluer than the near-white S-2 snow). Keep.
- **Near heath vs open fjell** matches well (lum 0.84, ΔE 6.4). Keep or nudge.
- **Everything green or brown is about 2× too bright and too saturated**, with too little blue. Fields are the worst:
  2.7× too bright, ΔE 30, a yellow-green (B/G 0.14) where Norwegian leys and cereal fields are a soft olive (B/G 0.52).
  Grass is 1.8× too bright, the far birch 2.2×, the far conifer 1.7×.
- **Bog** is orange-brown in the game (R > G). From above, Norwegian bogs are a grey olive (R ≈ G, B ~0.7 G) in every region.
- **Far heath** (0.185) is 2.4× too bright: the far mountains read pale khaki where the near heath reads right. The
  near/far mismatch is itself a seam to fix.
- **Rock** is ~2.1× too bright (near and far), on a thin sample (Finnmark only).
- **Seasons**: the S-2 field and grass medians are brown-straw in spring (Apr–May: R > G) and green only from June. The
  dormant-grass rule in TerrainClipmap is in line with this. Deciduous canopy is leafless grey-brown in March–April
  ([0.061, 0.054, 0.046]) and olive-brown by October, which agrees with LeafSeason.hlsl's direction.
- **Regions**: summer colours differ little between regions (ΔE < 5 for field, bog and conifer). **No per-region palette is
  needed** (plan §8 rule: only at > ΔE 8).

## 4. Proposed changes (await owner approval)
Rule: take the S-2 chromaticity, and move the luminance **halfway** (geometric mean) between game and S-2. This allows for
caveat 1 and avoids a jump in look. The exposure is tuned for the current colours, so after approval, re-run PreviewScenic on
the 15 usable views and adjust only if they get worse.

| Game colour | Where | Now (linear) | Proposed | ΔE now → proposed |
|---|---|---|---|---|
| far_conifer | TerrainFar.shader `conifer` | 0.035, 0.060, 0.030 | 0.026, 0.046, 0.025 | 9.3 → 4.1 |
| far_birch | TerrainFar.shader `birch` (+ the same constant in TerrainClipmap's birch canopy) | 0.085, 0.115, 0.045 | 0.043, 0.080, 0.045 | 19.6 → 8.0 |
| field (layer 3) | GroundTextures.cs `Field` base colours: scale so the layer mean becomes → | 0.140, 0.188, 0.027 | 0.079, 0.113, 0.059 | 30.1 → 11.9 |
| grass (layer 0) | GroundTextures.cs case 0 green/dry colours, same | 0.079, 0.122, 0.020 | 0.058, 0.089, 0.040 | 17.1 → 6.4 |
| bog (layer 6) | GroundTextures.cs `Bog`, same | 0.151, 0.102, 0.028 | 0.077, 0.078, 0.053 | 22.3 → 7.3 |
| rock (layer 4) | GroundTextures.cs `Rock` (thin sample: maybe a 25 % step only) | 0.201, 0.190, 0.164 | 0.134, 0.131, 0.110 | 20.5 → 10.8 |
| far_rock | TerrainFar.shader `rock` | 0.19, 0.19, 0.18 | 0.134, 0.130, 0.109 | 20.7 → 10.7 |
| far_heath | TerrainFar.shader `heath` lerp ends (×0.64, B ×0.7) | mid 0.185, 0.185, 0.128 | mid 0.118, 0.119, 0.089 | 24.3 → 11.6 |
| heath (layer 5), snow, far_snow, far_ice | — | — | keep (good match; glacier sample too small) | — |

The near texture layers (GroundTextures.cs) are best changed by scaling each layer's colour constants so that the measured
layer mean hits the target, then regenerating GroundAlbedo.png. `game_palette.py` re-measures the result.
After approval:
- add an EditMode `GroundPaletteTests` that freezes the approved means, ±10 % per channel;
- take PreviewShots near and far, in summer and autumn;
- run the scenic re-check.

## 5. Applied 2026-12-14 (owner approved) and checked
- **Near layers**: `Editor/GroundTextures.cs` has an `S2Gain` linear gain per layer: grass (0.733, 0.732, 2.041), field
  (0.564, 0.600, 2.177), rock (0.666, 0.689, 0.670) and bog (0.510, 0.766, 1.879). The other layers are 1.
  `GroundAlbedo.png` was regenerated (`SceneBuilder.RebuildArt` in a private clone; only the PNG was copied back).
  Re-measured means: grass 0.058/0.089/0.040, field 0.079/0.113/0.059, rock 0.134/0.131/0.110, bog 0.077/0.078/0.053,
  which are the §4 targets. `GroundNormals.png` is unchanged.
- **Far colours**: in `TerrainFar.shader`, conifer, birch, heath (lerp ends 0.096/0.096/0.059 – 0.140/0.141/0.119) and rock
  have the §4 values. In `TerrainClipmap.shader` the crown canopy past the trees uses the same conifer and birch.
- **Test**: `Tests/EditMode/World/GroundPaletteTests.cs` checks the layer means within 10 % and the shader lines.
  It passed 6/6 in the clone.
- **Shots**: `~/rally-bake/review/s2cal/shots/` holds before | after side by side:
  - `hedmarken_*`: farmland, near and from 150 m up;
  - `vidda_*`: Hardangervidda heath, near and far;
  - `scenic_<view>.jpg`: before | after | photo, 20 views rendered. PreviewScenic hung on `tromso_winter` and was
    killed, so 7 views are missing.

  Both sides were rendered in the same clone, a snapshot taken before the scenic agent's latest exposure and fog edits.
  The only difference between before and after is the palette.
- **Scenic numbers** (medians over the 11–13 usable views that rendered, render minus photo, CIELab):

  | region | ΔE | ΔL | Δb |
  |---|---|---|---|
  | near | 31.3 → 31.5 | −25.6 → −27.4 | — |
  | mid | 20.4 → 19.9 | — | −4.8 → −6.4 |
  | far | 21.2 → 22.6 | −8.9 → −12.3 | — |

  Hue (Δa) moved slightly towards the photos. The renders in this snapshot were already too dark, and the darker albedo
  adds to that, as caveat 4 predicted. The ground colours are now right, and the brightness is the exposure's job:
  re-check after the scenic agent's exposure change.
- **What to look at**: fields and grass now read darker and bluer-olive, not lime. In the far view from Hedmarken they
  may read too grey-teal under the clear sky. If the owner finds them too cool, the next step is to drop the blue gain of
  grass and field (2.0–2.2) towards about 1.5. That keeps the brightness and makes the colour warmer.
- **Clone pitfall**: `RebuildArt` under `-nographics` re-baked the tree impostors as white cards. Those first after-shots
  are kept in `shots/after_whiteimpostors/` and were re-shot with the shared tree's impostors. None of this reached the
  shared tree.
