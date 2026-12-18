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

## 7. Streaming bake, one-county trial (2026-12-17/18)

Owner 2026-12-17: Norway-wide "one tile at a time, doing each house, i.e. not downloading all tiles first". Approved: rewrite the
bake to stream, and a ONE-COUNTY trial of at most ~2 GB from the WCS. The Norway-wide run is NOT approved yet.

### Design (`bake/bake_building_heights_stream.py`)

- Work unit = one 8 km bundle cell. A building is measured once, in the lowest cell holding it (`home_cell`: bake_osm's `cells_of`
  rule; a building on a cell edge is stored in each cell, quantised against that cell's origin, so the copies differ by centimetres —
  the tile bake measured the first copy too). Area filter: the box centre in the county polygon (OSM admin_level 4).
- Windows: a k-d split of the cell's buildings at the centroids' median; a node stays one window when it costs less than its halves'
  best (cost = DOM pixels + DTM pixels + 2 × `--cost` per request, default 10 000 px) and is ≤ 256 m a side. DOM over the footprint
  boxes (+ `--margin`, 2 m in the trial; 0 gives identical results), DTM over the box of the centroids ± 2 m only (measure() reads the
  DTM at the centroid ± 1 m). Measured with `bake_building_heights.measure()` / `analyse()` unchanged (the window is a `Mosaic`).
- Per window: GET DOM, GET DTM (gzip), check (TIFF magic, size cap, georeference read back by `gdal_translate -of ENVI` = the asked
  window), measure in a process pool, results into sqlite, the window's files deleted one by one. At most `--queue` windows on disk
  (≤ ~3 MB). Raw files in `/media/pc/SSD2/dom-stream/raw/` (own folder, python -I, scripts in the repo).
- Polite: `--inflight` 1–2, a global pause between requests, User-Agent "GrandTourNorway-bake/1.0 (map data bake; building heights)"
  (no e-mail). Errors / 5xx / DNS: retry after 5, 20, 60, 180 s, then the window is marked error (resumable), the run goes on.
  Kartverket's quota answer is an XML ServiceException with **HTTP 200**: "[99][Interceptor] Overforbruk over lang tid. Kontakt
  Kartverket. (429)" (also "(427)"); it and HTTP 429 back off 120 s doubling to 30 min, and more than 4 in a row stop the run;
  HTTP 403 stops at once. `--max-mb` caps the bytes (all runs of the database together).
- Resumable: sqlite tables `windows` (box, buildings, status, bytes, requests, errors, fetch / measure seconds, time), `results`
  (per building: key, window, status ok / skip / error, e r s p a c as osmh codes, and the raw eaves, ridge, shape, angle, pitch,
  cover, points, rms, area, centroid, ground), `cells` (finished), `events`, `meta` (the plan parameters: a resumed database must use
  the same ones, window ids are plan indices). `stats`, `export --csv`, `write --out` (layer osmh as bake_building_heights.py writes
  it; a full hard-linked test bundle when `--out` is on the same disk as `--data`, else a delta: the touched osm cells,
  dict/osmh.json, manifest.json; never inside `--data`).

### Checks (no download)

- Self-tests: `bake_building_heights_stream.py --selftest` (planner: every footprint inside its DOM window and every centroid ± 1 m
  inside its DTM window, one window per far farm, few for a dense block, deterministic, cost monotone; the quota answer backs off,
  repeated it stops), `bake_building_heights.py --selftest`: ok.
- Lillehammer test box with the tiles already in `~/rally-bake/raw/dom-test` (`--source local:`, the same windows cut with
  gdal_translate from a VRT with no-data outside): **0 of 5 836** buildings differ from the 2026-12-17 dump (eaves, ridge to 6 mm,
  shape, angle, pitch, conf, point count); 613 more buildings are "skip" (measure() returned None, as in the tile bake); conf
  2 / 1 / 0 = 4 201 / 371 / 1 264 as §4. `write` gives a byte-identical `osmh` layer in both cells (31_827, 31_828). `--margin 0`:
  also 0 differences, 5 % fewer DOM pixels there. Resume: a cell with 50 windows removed redid exactly those 50, 0 differences.
  2 min 21 s on 6 processes (46 buildings/s).
- Grid: the WCS grid edges are whole metres (DescribeCoverage origin −100 274.5 = a pixel centre); two 50 m windows offset by 7 m
  agree pixel for pixel in their overlap (max |diff| 0.0).
- First run found two faults, both fixed before the trial: buildings assigned by frame_of's centroid were lost when it lay in
  another cell (see below), and one Norway footprint has non-finite coordinates (skipped; measure() cannot cover it either).

### Found: frame_of()'s centroid is metres off (bake_building_heights.py, not changed here)

`frame_of` computes the area-weighted centroid from cross products of absolute UTM coordinates (~2.5e5 × 6.8e6); float64
cancellation puts the centroid of houses (60–300 m²) a median **1.6 m** off (p90 4.5 m), small sheds tens of metres, up to 3.7 km
(4 test cells, 83 000 buildings: 67–75 % over 1 m). measure() reads the ground (DTM) there. Against the DTM mean under the
footprint: |ground error| median 0.09 m, p90 0.46 m, 8.9 % over 0.5 m in Lillehammer (Oslo 0.07 / 0.40 / 7.2 %); with the centroid
computed relative to the first vertex 0.04 / 0.17 / 1.1 % (Oslo 0.05 / 0.29 / 4.6 %). The fix is one line (`r = r - r[0]` before the
sums, add it back): it changes eaves / ridge of most buildings by centimetres and of ~8 % by over 0.5 m, so it needs a re-bake of
the test area — approved and done 2026-12-18, see "Fix and Lillehammer re-bake" below. Also tested: the ground from the DOM
around the house instead of the DTM (20th percentile of a 2–6 m ring, other buildings left out) is too poor (median 0.4–0.5 m), so
the DTM requests stay.

### Trial: Vestfold (2026-12-17 23:07 → 2026-12-18 02:46 UTC)

| | |
|---|---|
| Area | Vestfold county (OSM admin_level 4, 4 046 km² incl. sea; towns Tønsberg, Sandefjord, Larvik, Horten, Holmestrand and countryside), 68 cells in random order |
| Buildings | **179 275**: measured 170 494 (conf 2 **123 256** = 69 %, conf 1 12 679 = 7 %, conf 0 rejected 34 559 = 19 %), skipped 8 781 (5 %: under 6 m² or too few points, as the tile bake); conf 2 shapes gable 97 107, flat 13 412, hip 6 478, shed 6 259 |
| Windows | 27 363 (6.6 buildings a window, median 3), 0 failed; DOM 240 Mpx + DTM 172 Mpx |
| Download | **1 422.5 MB** over the wire (gzip; Float32 heights pack only to **0.863** of raw), **54 735 requests**, + ~0.3 MB probes; disk: ≤ 10 windows (a few MB) at any time, `raw/` empty at the end |
| Per 1000 buildings | **7.9 MB**, 305 requests, 153 windows |
| Rate | 2 requests in flight: 0.3 s pause 5 788 windows/h (3.2 req/s), 0.1 s pause **7 876 windows/h** (4.4 req/s, 114 kB/s; the server's ~0.5 s per request is the limit); fetch 0.87 s and measure 0.84 s a window (6 processes: CPU is not the bottleneck). Wall 3 h 39 min |
| Errors | 12 retried, all recovered (9 × HTTP 504, 2 DNS, 1 no route): **0.02 %**; **0 quota answers** in the trial (4 of 5 quick probes before it, 22:52 UTC, got "Overforbruk over lang tid … (429/427)"; a single probe 15 min later was fine) |
| Output | `/media/pc/SSD2/dom-stream/out/vestfold.sqlite` (26 MB), `vestfold_results.csv` (20 MB), test-bundle delta `vestfold_bundle_delta/` (osm cells with `osmh`: 136 417 rows, **3.6 B a building**, + dict/osmh.json, manifest.json) |
| Sanity | gable / hip houses 60–300 m²: eaves median 3.2 m, ridge 6.2 m, pitch 27°; no ridge over 60 m |

The planned pixels × 0.863 predicted the download exactly (1.65 GB raw planned → 1.42 GB), so the offline plan extrapolates.

### Norway extrapolation (offline plan of all 4 191 101 OSM buildings + the trial's bytes per pixel and windows per hour)

| `--cost` | Windows | Requests | Raw | Download (× 0.86, ±10 %) | Time at 7 900 windows/h (5 800) |
|---|---|---|---|---|---|
| 2 000 | 1 571 725 | 3.14 M | 19.8 GB | **~17 GB** (15–19) | 8.3 days (11.3) |
| **10 000 (trial)** | 914 573 | **1.83 M** | 42.5 GB | **~37 GB** (33–40) | **4.8 days** (6.6) |
| 40 000 | 789 252 | 1.58 M | 59.1 GB | ~51 GB (46–56) | 4.2 days (5.7) |

The request count, not the bytes, sets the duration (half of the requests are the DTM windows; planning them apart saves little:
22 k instead of 27 k in Vestfold, with more pixels). Measuring: ~0.9 M windows × 0.84 s / 6 processes ≈ 36 h CPU, runs alongside.
Bundle: ~3.2 M measured buildings × 3.6 B ≈ **+11–12 MB** in the osm cells. Uncertainty: mountain and coastal cells may pack
differently (±10 % assumed); the service's speed and its quota over days are unknown — the "Overforbruk over lang tid" answer says
long-term use is metered, so a week-long run should be agreed with Kartverket first (or use hoydedata's bulk export instead).

### Proposal (not run): canopy in road corridors

Canopy needs area cover, not house windows. A corridor of 200 m each side of the roads (bundle layer `roads`, 25 m grid, unions per
cell, offline): main roads (motorway–tertiary + links) **23 800 km²**, + unclassified / residential **44 800 km²**, all incl. service
and track **72 200 km²**. Download for DOM + DTM at the trial's 6.9 MB per km² (8 B a 1 m pixel × 0.863): main-road corridor
**~160 GB** at 1 m, **~41 GB at 2 m** (WCS WIDTH / HEIGHT halved, nearest neighbour), ~10 GB at 4 m; public roads ~310 / 77 / 19 GB.
Same streaming: work unit = cell, windows = the corridor cut into ≤ 512 m squares (at 2 m: 256² px, 1 request per product), the 16 m
cover / height cells written as bake_canopy.py does (masks from osmb / roads / water of the same cell), files deleted after each window.
Suggested next trial: main-road corridor at 2 m in Vestfold (~0.5–1 GB, not measured per county), compared with the 1 m canopy of the test boxes for the loss
at 2 m.

### Needs approval next

1. ~~The `frame_of` centroid fix and a re-bake of the test area~~ — approved and done 2026-12-18 (below); Oslo not re-baked yet.
2. A Norway-wide run: ~37 GB, ~1.8 M requests, ~5–7 days at 2 requests in flight (or `--cost 2000`: ~17 GB, 3.1 M requests, 8–11
   days); ideally after telling Kartverket (the quota answer asks to "Kontakt Kartverket"), or via hoydedata's bulk export.
3. The canopy corridor trial (2 m, Vestfold main roads, ~0.5–1 GB).
4. Where the results go: `write` into a full test bundle once ~/rally-bake has moved to SSD2 (hard links need the same disk).

### Fix and Lillehammer re-bake (2026-12-18, approved by the main session)

- `frame_of`: the sums are taken relative to the first vertex; and its closing-point test is exact (`allclose(…, rtol=0,
  atol=1e-6)`): with the default rtol (±68 m at N 6.8e6) the **last corner of most open rings was dropped** as a "closing point"
  (gtnd rings come without one) — found by the new self-test, part of the same "metres off" bug. Self-test: a 4 × 3 m shed at real
  Lillehammer coordinates, centroid within 1 mm and all four corners kept; it fails on the old code (0.83 m off, a corner lost).
- Re-bake of the Lillehammer box from the local tiles (`--source local:~/rally-bake/raw/dom-test`, no download), streamed (identical to
  the tile bake, §7 checks): `/media/pc/SSD2/dom-stream/out/lill_fixed.sqlite`, `lill_fixed_results.csv`, delta bundle
  `lill_fixed_bundle_delta/` (31_827: 534, 31_828: 4 118 osmh rows). conf 2 / 1 / 0 = **4 244 / 380 / 1 212** (before 4 201 / 371 / 1 264).
- Ground error (|ground − DTM mean under the footprint|, 5 023 buildings ≥ 30 m² in Lillehammer, 3 623 in Oslo):

  | | median | p90 | p99 | > 0.5 m |
  |---|---|---|---|---|
  | Lillehammer before | 0.09 m | 0.46 m | 1.45 m | 8.9 % |
  | Lillehammer after | **0.04 m** | **0.17 m** | **0.52 m** | **1.1 %** |
  | Oslo before | 0.07 m | 0.40 m | 1.65 m | 7.2 % |
  | Oslo after (measure() on the fixed code, not re-baked) | 0.05 m | 0.29 m | 1.23 m | 4.6 % |

- Changes in Lillehammer: ground moved a median 0.07 m (p90 0.60, 12.3 % over 0.5 m, max 8.2 m); eaves of buildings with conf ≥ 1 both
  times median 0.05 m (p90 0.35; 6.2 % over 0.5 m); 189 conf changes (109 rejected → confident, 61 confident → rejected), 43 shapes
  changed. Against 914 OSM `roof:shape` tags: confident labels agree 87.5 % before, 87.3 % after (no loss).
- The Vestfold trial (above) ran with the old frame_of; its results would change the same way (re-run from the WCS needed, not done).
- The game's test bundle `~/rally-bake/work/dom-test/data` is not updated (outside this job's write area): lay the delta's two osm cells
  over it, or re-run `bake_building_heights.py` there.

### Canopy corridor trial: PAUSED before any download (2026-12-18 09:25 UTC, owner)

- **Approved:** owner 2026-12-18. Main roads (motorway–tertiary and links) in Vestfold, 200 m each side, DOM − DTM at **2 m** (WCS
  WIDTH / HEIGHT halved), `--max-mb 1200`. Source: Kartverket / hoydedata.no WCS `nhm_dom_topo_25833` / `nhm_dtm_topo_25833`,
  **CC BY 4.0, "© Kartverket"** (credited already, "surface model (DOM)").
- **Script:** `bake/bake_canopy_stream.py` (new, uncommitted).
  - Per bundle cell, the corridor is the 16 m cells within 200 m of a main road (STRtree `dwithin`, exact).
  - Windows are squares on the bundle grid, cropped to the corridor cells in them.
  - CHM and masks follow `bake_canopy.exclusion`'s rules; per cell it uses `bake_canopy.cell_stats` unchanged; output is `.gtch` via
    `bake_canopy.write_gtch`.
  - Resumable sqlite; the polite `Net` of bake_building_heights_stream.py (quota answer stops the run).
- **Checks (local tiles, no download), Lillehammer box:**
  - Stream at 1 m vs bake_canopy.py's test canopy: 20 458 corridor cells, **100 % identical**.
  - 2 m vs 1 m: cover |diff| mean 0.83 pp (p90 3 pp), height |diff| median 0.25 m (p90 1.0 m, mean −0.18 m).
  - 256 m vs 512 m windows: identical.
  - Self-test ok.
- **Plan for Vestfold (offline):** 65 cells, 2 076 023 corridor cells = **531 km²**.

  | Window size | Windows | Requests | Estimated download |
  |---|---|---|---|
  | 512 m | 4 199 | 8 398 | ~1 236 MB (over the cap) |
  | **256 m (chosen)** | **12 795** | **25 590** | **~1 058 MB** (~1.6 h at 4.4 requests/s) |
  | 128 m | 41 784 | 83 568 | ~978 MB |

- **Downloaded so far: 0 MB, 0 requests.** No WCS run was started.
- **Resume (when the owner says so):**
  `cd /media/pc/SSD2/dom-stream/canopy && python3 -I /home/pc/git/norwayralley/bake/bake_canopy_stream.py run --county Vestfold
  --square 256 --res 2 --db /media/pc/SSD2/dom-stream/canopy/out/vestfold.sqlite --raw /media/pc/SSD2/dom-stream/canopy/raw
  --max-mb 1200 --inflight 2 --pause 0.1 --jobs 5`.
  - It is resumable (stop with SIGINT by PID).
  - Then run `stats` and `write --out /media/pc/SSD2/dom-stream/canopy/out/vestfold_canopy`.
- **Not done yet:** the game comparison and proposal (layer format and size, Norway extrapolation, spots).
  - Today, without the canopy, a tree is ProtoHeight (spruce 22, pine 19, birch 15, broadleaf 12 m) × 0.75–1.2 × (0.85 + 0.25 ×
    SR16 crown).
  - With a `.gtch` group the game already uses the measured cover and height (`LandcoverSplat.Canopy`, `ScatterJob`).
