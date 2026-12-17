# Building heights, roof shapes and tree canopy from Kartverket's surface model (DOM), test area

_Created and updated 2026-12-17._ Owner approval 2026-12-17: measure building heights with Kartverket's surface model (DOM,
hoydedata.no, CC BY 4.0), TEST AREA only (central Oslo and Lillehammer), ≤ ~1 GB download. Same day, two additions: classify the
roof shape (flat, gable, hip, shed, complex) with ridge direction and pitch; phase 2, tree canopy cover and height per 16 m.
Builds on phase 4 of [plan_20261202_norwegian_houses.md](plan_20261202_norwegian_houses.md). Nothing here is published.

## 1. Download (checked before fetching)

| | |
|---|---|
| Source | Kartverket / hoydedata.no WCS 1.0.0, CC BY 4.0 |
| DOM | `https://wcs.geonorge.no/skwms1/wcs.hoyde-dom-nhm-25833`, coverage `nhm_dom_topo_25833` |
| DTM (same lidar, same grid) | `https://wcs.geonorge.no/skwms1/wcs.hoyde-dtm-nhm-25833`, coverage `nhm_dtm_topo_25833` (the game's 1 m tiles come from it; the bake's DTM 10 is too coarse to subtract from a 1 m DOM) |
| Format | GeoTIFF, Float32, uncompressed, 1 m, EPSG:25833; 1000 × 1000 px tiles = 4.0 MB each (probe 200 × 200 = 263 kB) |
| Oslo | E 260 500–263 500, N 6 647 500–6 650 500 (3 × 3 km: Sentrum, Kvadraturen, Bjørvika, Grønland), 9 tiles × 2 products |
| Lillehammer | E 254 300–257 300, N 6 782 600–6 785 600 (3 × 3 km round Storgata), 9 tiles × 2 products |
| Total | 36 requests × 4.0 MB = **144 MB** (+ 0.5 MB probes), well under the approved ~1 GB; 1 s pause; fetched in 2 min |
| Phase 2 extra | NIBIO SR16 WMS for the comparison only: 4 PNG (species + crown cover, 186 × 187 px at 16 m), **15 KB** |
| Where | `~/rally-bake/raw/dom-test/`, `~/rally-bake/raw/sr16-test/` (new, untrusted; read with `python3 -I` via `gdal_translate -of ENVI`); scratch scripts in `~/rally-bake/work/dom-test/scripts/` |

## 2. Steps

- [x] Download the 36 tiles (§1).
- [x] `bake/bake_building_heights.py` (self-test: percentiles, plain shapes, a tree over a quarter of a roof, a crane over a flat
      block, a building missing from the DOM, encoding): layer `osmh` into the TEST bundle `~/rally-bake/work/dom-test/data`
      (hard links of `data/`; touched osm cells, dict/, manifest real files; the live bundle's files checked unchanged).
- [x] Tuned on 801 OSM `roof:shape` tags in Lillehammer (samples cached, thresholds swept in minutes; lesson 2026-12-17).
- [x] Game: `BundleSource.MeasuredBuildings` + `osmh` only where the manifest lists it → tag `rally:dom`; `MeasuredRoof` (parse,
      restyle, ridge edge); `Buildings`: height priority, measured hip / shed on boxes, ridge across; `Facades` window rule.
- [x] Phase 2: `bake/bake_canopy.py` (self-test) → group `canopy`; `BundleSource.MeasuredCanopy` + `CanopyInto` → `CoverRaster`;
      `LandcoverSplat.Canopy`; canopy height in the cover texel's R low bits, `Scatter.compute` / `ScatterJob` scale.
- [x] Unity lock job (own clone `~/rally-bake/work/heights`, HEAD + own hunks): EditMode tests, probe, 6 preview runs (§4).
- [x] Docs: CHANGES, README (data sources + credits), Hud credits / Help credits ("surface model (DOM)"), ARCHITECTURE, README-world,
      bake/README, lessons.

## 3. Method

**Heights.** Per OSM footprint (ways and multipolygon relations of `osmb`), the 1 m pixel centres inside the footprint shrunk by
1 m; z = DOM − the DTM at the centroid (the game stands a house on the ground at its centroid). Roof points: z > 1.5 m; cover = their
share (< 60 % → rejected: missing, new or demolished). Fits, each least squares refitted three times on the points within max(0.5 m,
2.5 × RMS) and scored by the RMS of residuals capped at 0.6 m (a tree crown, chimney, dormer or crane counts little):
one plane (flat if under 5°, else shed); two planes at a ridge scanned every 10° and over the middle 70 % of offsets, then ±5° by 1°;
a hip (the gable's frame, the ridge shortened, the ends at the same pitch). Eaves = the fitted roof at the walls (footprint edge),
ridge = the fitted ridge; flat: median and p95; complex: p25 (the median when p95 − p25 > 6 m, a tower on a podium) and p95.
Confidence 2 = the fit explains the roof (score ≤ 0.45 m or 6 % of the rise, pitch ≤ 60°), 1 = heights only (complex), 0 = rejected.

**Storage.** `osmh`: one point object per building (id = way id, −id for a relation, no geometry), six attributes coded through a
global dictionary of their values (code = value + 1): e, r (0.25 m), s (shape), a (2° steps), p (°), c.

**Game.** Height priority: measured (c ≥ 1) → OSM `height` × 0.8 → `building:levels` × 2.9 m → the style's guess. c = 2: the shape
(flat / gable / hip / shed), the pitch, and the ridge along or across the long axis (shed: the low eave faces the measured downhill);
a measured hip or shed on a box house is drawn as one (no overhang); on L/T outlines gables as before. c = 1 complex keeps the
style's shape with pitch = atan((ridge − eaves) / half width). Window rule (owner): `Facades.StoreyM(eaves, rise)` = the larger of
wall / floor(wall / 3 m) for the eaves and for the apex (≥ 3 m), raised to 3 + 0.25 / L m in the rare case where a face between them
would get an extra row; proved for eaves 1–80 m, rises 0–8 m (`MeasuredRoofTests`) and surveyed on every built face (`-previewWindows`).

**Canopy (phase 2).** CHM = DOM − DTM per 1 m pixel; buildings (+1.5 m), water and roads / railways (half width + 1.5 m) left out;
canopy = 2.5–45 m. Per 16 m cell (the data plan's SR16 grid, 512² per 8 km cell): cover % and the p90 canopy height (0.25 m); 255 =
not measured. Game: in classes that may hold trees (open, forest, scrub, grass, bog, gardens) the crown = the measured cover, none
under 5 %; species stays SR16 / OSM; the height goes to the scatter in R's low 6 bits (0.75 m steps) and sets the tree's scale
against the prototype's height (spruce 22, pine 19, birch 15, broadleaf 12 m; shrubs and mountain birch as before).

## 4. Results

### Download, bake, size, memory

| | Oslo | Lillehammer |
|---|---|---|
| Buildings in the box (OSM, measured attempt) | 3 857 | 5 836 |
| conf 2 / 1 / 0 | 2 304 / 1 290 / 263 | 4 201 / 371 / 1 264 |
| Rejected (conf 0), why (both areas) | 1 527: under 12 roof points (tiny garages and sheds) 55 %, eaves < 1.8 m 25 %, cover < 60 % 20 % | |
| Confident shapes | gable 1 378, flat 550, shed 309, hip 67 | gable 3 321, flat 449, shed 252, hip 179 |
| Bytes added per osm cell (deflated) | 31_811 +8 372 (1 840 buildings), 32_811 +8 354 (1 782) | 31_828 +15 535 (4 066), 31_827 +2 302 (535) |
| Per measured building | **4.3–4.7 B** | **3.8–4.3 B** |
| Bake | 9 693 buildings in 5 min 41 s on 7 processes (~28 / s), 380 MB RSS | |
| Canopy | 4 × `.gtch`, 80 KB; **1.03–1.32 B per measured 16 m cell** (2 bytes raw) | |

Memory in the game: one 6-field tag string per measured building while a tile's features live (~70 B with its dictionary entry:
~0.3 MB for a town tile of 4 000 houses), the decoded `osmh` layer per cell while parsing (~40 B an object), and for the canopy two
byte arrays of 128² per coarse tile (32 KB) plus up to four decoded 8 km cells (2 × 512² = 512 KB each) in `BundleSource`'s small
cache. The house mesh does not grow (hip and shed roofs have fewer vertices than a gable with its overhang).

### Accuracy, heights

- Against OSM `height` (Oslo 110, Lillehammer 106 tagged buildings): measured ridge − OSM height, median **+0.84 m** (MAD 1.84) in
  Oslo, **+0.61 m** (MAD 0.70) in Lillehammer — the DOM agrees with the mapped heights to about a metre.
- Against `building:levels` × 2.9 m (what the game draws today): Lillehammer 2 levels: measured eaves median **4.6 m** (794 buildings,
  game 5.8 m); 1 level 3.2 m (258, game 2.9). Oslo's older blocks have tall storeys: 4 levels **14.5 m** (748, game 11.6), 5 levels
  16.2 (627, game 14.5), 8 levels 23.9 (107, game 23.2).
- Known buildings: Posthuset (Postgirobygget, 111 m with its top, 26 floors; OSM: levels only, the game drew 40 m eaves: 26 × 2.9 m capped at 40): ridge
  **107.4 m**, eaves 96.2 m. Radisson Blu Plaza (117 m to the top; no OSM height or levels, the game drew a 3–9 m "commercial"
  block): ridge **107.7 m**; complex (tower on a podium): walls at the median, 18.5 m (the tower needs OSM `building:part`). Barcode (Bjørvika, OSM height 64–71 m,
  the game capped them at 40 m eaves): ridges **57–63.8 m**.
- Typical houses (Lillehammer, `building=house|detached`, 1 351): eaves median **4.2 m**, ridge 7.3 m (1½-storey houses with lofts
  dominate; the owner rule gives them one row on the long walls and up to two on the gable ends).

### Accuracy, roof shapes

- Against 801 OSM `roof:shape` tags in Lillehammer (tuning set): 81 % agree overall (complex counted as a miss), **89 % of the
  confident labels**; gable 561 / 637, flat 56 / 85, shed 6 / 11, hip 22 / 68 (hips are the weak class: 20 read as gables, 21 complex).
- Hand check, 50 random measured buildings (60–1 500 m²) per area, judged on contact sheets of the DOM coloured by slope direction
  (each roof plane its own hue, flat grey; a gable shows two hues, a hip four, a shed one) with the footprint drawn, OSM tags where
  mapped (`~/rally-bake/work/dom-test/sheets/{oslo,lill}_{1,2}.png`, labels hidden in `*_key.csv`): **Lillehammer 41 / 50 (82 %)**,
  **Oslo 33 / 50 (66 %)**. The misses that change the look (a confident wrong shape) were 7 / 50 in Lillehammer (two hips read as
  gables and the other way round, a low gable read as flat, a near-flat roof as a 7° shed, a cross gable read as one gable) and 13 / 50
  in Oslo (perimeter blocks round courtyards read as one gable, saltbox / mansard roofs as gables or flat). The rest of Oslo's misses
  are "complex" where a person sees a simple roof: those keep today's style pick (no harm).

### Canopy vs SR16 (phase 2)

| | Oslo | Lillehammer |
|---|---|---|
| 16 m cells compared | 34 782 | 34 969 |
| SR16 forest / DOM cover ≥ 30 % | 7 % / 15 % | 18 % / 19 % |
| Where SR16 says forest: DOM cover median, SR16 crown median, mean difference | 81 %, 95 %, 14 pp | 68 %, 95 %, 19 pp |
| SR16 forest with DOM cover < 5 % (clearings, felled, built since) | 5 % | 9 % |
| Not SR16 forest but DOM cover ≥ 30 % (parks, gardens, avenues) | 10 % | 6 % |
| Canopy height p90 (cells ≥ 30 % cover): median (p10–p90) | 17.2 m (8.0–25.5) | 15.0 m (8.8–21.0) |

**DOM canopy vs SR16 for the data plan's "cover" group** (tasks/plan_20261217_data_delivery.md): they complement each other.
SR16 gives the species (spruce / pine / deciduous), which the DOM cannot; the DOM gives what the game lacks from SR16 — the real
cover at 1 m (SR16's crown classes saturate: median 95 % where the lidar sees 68–81 %), the clearings SR16 still calls forest (5–9 %
of its forest cells), the trees outside "forest" (parks, gardens, avenues: 6–10 % of the other cells) and the tree height (SR16 has
none). Recommendation: bake SR16 as the plan says (species, 2 bits; small, Norway-wide, removes the 82 start requests now) and add
the DOM canopy later as cover + height in one byte (4 + 4 bits) at 32 m, replacing SR16's crown classes where present.

### Tests, surveys and renders

Lock job 2026-12-17 12:02–12:23 UTC in the own clone (HEAD + own hunks), runs in `~/rally-bake/work/heights-runs/1217_1301/`:

- EditMode, whole suite: **1 386 passed, 0 failed**, 1 skipped (the explicit probe), incl. `MeasuredRoofTests` (7) and `CanopyTests` (3);
  Scatter.compute imported without errors. Bake self-tests: `bake_building_heights.py --selftest`, `bake_canopy.py --selftest` ok.
- Probe (`MeasuredRoofProbe`, the test bundle read through `BundleSource` as the game reads it): 7 735 of 10 755 buildings carry
  `rally:dom`. Measured − current eaves, 100 random buildings: Oslo median **+1.5 m**, mean |diff| 3.3 m (56 over 2 m; by source:
  OSM height +1.5, levels +2.2, guess +2.6 m, mean |diff| 5.8 m for guesses); Lillehammer median **−0.2 m**, mean |diff| 1.1 m
  (levels −0.8, guess −0.5). Largest: Posthuset 40 → 98 m walls (tiered), two Oslo civic / office blocks 6.3 → 45–50 m.
  Roof shape changed on 1 365 of 3 594 Oslo and 1 328 of 4 141 Lillehammer buildings (flat ↔ gable, guessed skillion → gable most).
- Window survey (`-previewWindows`, every face built in the run): after **0** faces over the rule in Oslo (178 413 and 174 958
  faces) and 3 of 144 516 in Lillehammer — shed roofs' high wall strips logged at their full height; Rally/House draws no window above
  the eaves there (UV2.w = −2 with no rise), so the log now records the eaves (re-run below). Before (2.7 m storeys): 88 724,
  89 323 and 42 645 faces over the rule.
- Renders (street level 1.7 m, and 25 m up for the canopy), `{osloA,osloB,lill}_{before,after}/live_18_*.png` and the chase view
  `live_01_chase.png`: Radisson Blu Plaza 3.6 m → 18.5 m (one footprint for podium and tower: the walls at the median, the tower
  cannot be drawn from one outline without `building:part`); a Lillehammer 1½-storey house drops from two window rows to one, its
  walls from the guessed ~5.8 m to the measured eaves; the park by Oslo City Hall gets its trees (bare grass before); a Lillehammer
  forest edge follows the measured canopy with the path cut through it; around the clearing spot garden and roadside trees appear.
  Two of the first Oslo street poses stood against a facade; street views along the road (`scripts/streetposes.py`) are in the
  follow-up run.
- Follow-up 13:41–13:50 UTC (`heights-runs/1217_1441b/`; the survey logs a shed's high wall at its eaves): window survey **0** faces
  over the rule in Lillehammer (125 460 faces) and Oslo (152 589); before 87 521 of 173 067. Oslo street views
  `osloC_{before,after}/live_18_o7_karljohan.png`, `o3_kirkegata`, `o2_dronningeufemia` and a skyline from 30 m over Bjørvika
  (`o1_skyline`): the blocks along the street stand at their measured heights (taller than the levels × 2.9 m guess), with rows
  spaced to the walls.
- The own hunks re-applied to the newer HEAD (8fe99cf) and type-checked with Unity's Roslyn: all 12 Rally assemblies compile.

## 5. Review

- Works: heights within about a metre of OSM `height`; tall Oslo buildings no longer capped at 40 m or guessed at 3–9 m; roof
  shapes right for 82 % (Lillehammer) and 66 % (Oslo) of a hand-checked sample, 89 % of confident labels against OSM tags; the window
  rule holds on every face (0 in three areas); canopy follows the lidar (clearings open, park trees, measured heights); ~4.4 B per
  building and ~1.1 B per 16 m cell; the live bundle without the layers behaves exactly as before (flags, manifest check; tests).
- Weak: hips (a third found), Oslo perimeter blocks (courtyard U shapes read as one gable), a tower on a podium in one OSM outline
  (needs `building:part`); a building built after the lidar flight is rejected (cover < 60 %), one demolished since is still drawn
  from OSM.
- Next if the owner wants it Norway-wide: §6; the classifier could split a footprint into its roof planes for L/T/U blocks.

## 6. Norway-wide cost

| | Buildings (heights, roofs) | Canopy |
|---|---|---|
| What must be downloaded | DOM + DTM 1 m under the buildings: 4 191 139 OSM buildings stand in 480 828 tiles of 256 m (31 494 km²) or 116 111 km tiles | DOM + DTM for all land below the tree line, ~200 000 km² |
| Download size (WCS Float32, uncompressed) | 256 m tiles: **~250 GB** (2 × 126 GB), ~960 000 requests; km tiles: ~930 GB | 1 m: ~1.6 TB; at 2 m (WCS resampled) **~0.4 TB**; at 4 m ~0.1 TB. Hoydedata's bulk export (GeoTIFF / LAZ projects) instead of the WCS: similar order |
| Download time (polite, 1–2 requests in flight, 0.5–1.5 s each) | **~3–6 days** | weeks at 1 m; ~3–5 days at 4 m |
| Bake time | ~28 buildings/s on 7 processes → **~42 h** (one machine) | the test boxes: 3–4 min each for 9 km² incl. masks → ~200 000 km² ≈ 1–1.5 days |
| Bundle size | +4.4 B × ~3.5 M measured ≈ **+15 MB** in the osm cells (stamp osm changes once) | 2 B at 16 m ≈ 1.1 B deflated per cell → **~1.3 GB** (too big); 1 B (4 + 4 bits) at 32 m ≈ **150–300 MB**, a second Pages site (data plan option a) |
| Licence / credit | CC BY 4.0, "© Kartverket" (already credited; "surface model (DOM)" added) | same |
