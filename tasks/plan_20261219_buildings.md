# Plan 2026-12-19 — better 3D buildings: Norwegian sources and rendering

Owner (2026-12-19): "we need to improve the 3d buildings, research which sources are available in norway and make suggestions
for improved rendering". Owner 2026-12-19: "Lets start as you sugest, 7,3,4" — R6, then D3, then R1. Builds on
[plan_20261202_norwegian_houses.md](plan_20261202_norwegian_houses.md), [plan_20261212_houses.md](plan_20261212_houses.md) and
[plan_20261217_building_heights.md](plan_20261217_building_heights.md) (the DOM roof fit, test bundle only).

## 1. Where we stand (live build 1429ad7, 2026-12-19)

- Footprints: OSM (bundle + Overpass). Shapes, storeys, roof pitch and colours from `HouseStyles` (seeded by OSM id); `Rally/House`
  draws cladding, windows, doors, plinths, roofs procedurally. Wooden houses read well (Bergen shot).
- City blocks read poorly (central Oslo shot): one height for the whole block, flat roofs, the same small framed house windows in a
  regular grid on every block, no ground-floor shops, no cornices or parapets, few materials (plaster colours only).
- Measured heights and roofs (`MeasuredRoof`, layer `osmh`, DOM − DTM 1 m) exist for central Oslo, Lillehammer and a Vestfold
  trial, in the test bundle only — not published.
- Big towns show their houses late: central Oslo and Bergen drew the houses ~3 min after START on a desktop GPU (the
  start area's overlays build them after roads, signs and scenery).

## 2. Sources in Norway (research 2026-12-19)

Measured from the Geofabrik Norway extract (2026-12-08): 4 191 288 OSM building polygons; 94.9 % carry `ref:bygningsnr` (the
Kartverket cadastral import), 4.4 % are `building=yes`; `building:levels` 5.2 %, `roof:shape` 0.9 %, `height` 0.25 %,
colours/materials/start_date ≤ 0.15 %. Footprints and types are near complete; heights and roofs are missing.

| Source | Gives | Coverage | Licence | Use? |
|---|---|---|---|---|
| OSM (Kartverket import) | footprints, type, address | national | ODbL | yes, as now |
| Kartverket DOM/DTM 1 m (WCS `nhm_dom_topo_25833` / `nhm_dtm_topo_25833`), laser point clouds (hoydedata.no) | eaves, ridge, pitch, roof shape via nDSM; better roof planes from points | national (point density varies) | CC BY 4.0 (some laser projects restricted) | **yes — the only open national height/roof source** |
| Matrikkelen – Bygningspunkt (WFS / download) | official bygningstype code, status, bygningsnr, SEFRAK id | national | CC BY 4.0 (one older record says CC BY-NC: confirm) | **yes — join on `ref:bygningsnr`** |
| Matrikkelen – Bygningspunkt Utvidet / Matrikkel API | storeys, area, year | national | access-controlled | no |
| FKB-Bygning (Geovekst) | roof edges, ridge lines, breaklines → LOD2 | ~90 % of built area | Norge digitalt, restricted | no (commercial deal only) |
| Vendor 3D (Norkart, Geodata GeosceneBygning, Norconsult 3D Tiles) | LOD2 from FKB | national / cities | commercial | no, unless bought |
| City models (Oslo, Bergen, Stavanger) | LOD2–3 | city | not open | no |
| Trondheim 3D bymodell 2014 | 3ds blocks | ~36 km² centre | NLOD | curiosity only, outdated |
| Overture buildings | OSM + Microsoft ML; optional height/roof | global | ODbL | little gain over OSM in Norway |
| SEFRAK / Kulturminnesøk (Riksantikvaren) | pre-1900 and listed buildings | national | NLOD vs a no-redistribution clause: conflicting | use the SEFRAK *id* from Bygningspunkt as a flag only |
| Norge i bilder (orthophoto) | roof colour | national | licensed (Geovekst) | **no** — not into a redistributed bundle |
| Mapillary | facades | patchy | CC BY-SA + ToS | manual reference only |

No open national LOD2 / 3D Tiles product exists (Kartverket/Geovekst volume-geometry pre-study, Oct 2025: no funding yet).
URLs: see the research notes in the session, and Geonorge records for FKB-Bygning, Matrikkelen-Bygningspunkt, NHM DOM/DTM.

## 3. Suggestions, in order of gain per effort

### Data (bake)
- [ ] **D1 Measured heights and roofs for all of Norway.** Run the existing streaming bake (`bake_building_heights_stream.py`)
      county by county into the published bundle: ~4.2 M buildings, 3.6 B each in `osmh` (~15 MB in the bundle). Needs the
      owner's go for the WCS download (the plan's estimate: DOM + DTM 1 m under 31 494 km² of 256 m tiles) and a polite schedule.
      Biggest single gain: true skylines, block heights, roof shapes and ridge directions.
- [ ] **D2 Height zones inside a footprint.** City blocks and buildings with wings: split the nDSM inside a footprint into
      2–4 height zones (building parts) in the bake, so a block is not one box.
- [x] **D3 Matrikkelen bygningstype join (CC BY 4.0).** Join Bygningspunkt on `ref:bygningsnr` in the bake: the 3-digit code
      (e.g. 111 detached, 121 semi-detached, 142 block of flats, 161 cabin, 181 garage, 241 farm building, 311 office,
      321 shop, 671 church) fills the 4.4 % `building=yes`, splits OSM's coarse types, and the SEFRAK id flags pre-1900
      buildings. Confirm the licence record (CC BY 4.0, not CC BY-NC) and credit Kartverket (README Data sources + Credits +
      start-screen line, per the data-credit rule).
      _Done 2026-12-19 (Oslo county test bundle):_ `bake/bake_building_types.py` → layer `osmt`; Oslo 121 513 of 214 893 OSM
      footprints join (56.5 %: the register has 135 599 buildings, many OSM outlines are garages/sheds without their own number),
      120 461 inside the bundle's cells, ~1.4 B a building (Norway ≈ 6 MB). Codes: 18x outbuildings 39 587, 11x detached 25 010,
      13x terraced 20 921, 12x 14 596, 14x flats 11 258. Game: `BuildingType` (kind, floor band, SEFRAK/listed → pre-1950).
      _National 2026-12-20_ (owner: "Continue w rest of norway"): 4 419 935 register buildings, 3 752 852 of the bundle's
      4 085 573 typed (91.9 %), +6.4 MB, baked onto the published bundle (rebake1217) and published.
- [ ] **D4 (later) Roof planes from laser points** where open laser projects exist, for complex roofs the 1 m nDSM fit marks
      `Complex`.

### Rendering (game)
- [x] **R1 Facade grammar by use**: shops/offices/mixed (from D3 or OSM `shop`/`amenity` nodes inside the footprint) get a tall
      glazed ground floor with signs and awnings; blocks of flats get balconies and stair-core windows; offices get ribbon
      windows; no framed farmhouse windows on city blocks. Cornice and parapet on flat-roofed town buildings.
      _Done 2026-12-19 (part):_ `Facade.For` + Rally/House: shopfront (glass in bays, dark fascia, lit after dark), office ribbon
      windows, stacked balconies on 3 in 4 post-war flats, flush windows (no head board / sill) on offices and balconied blocks.
      Not yet: awnings, signs, stair-core windows, cornices.
- [ ] **R2 Materials by era and region**: plaster (ochre, white, pastel), brick (red, yellow) for 1880–1930 town blocks, concrete
      and panels for post-1960 blocks, wood for houses, cabins and naust; SEFRAK flag → older styles (tarred logs, turf roofs on
      cabins and old farm buildings). All procedural in `Rally/House` (no image textures needed beyond small tiling atlases).
- [ ] **R3 Roofs**: hip, mansard and shed from the measured shape (D1); roof coverings by era (black glazed tile, red tile,
      slate in Western Norway, corrugated metal on barns, turf on cabins); flat roofs with parapets and rooftop boxes.
- [ ] **R4 Light**: windows reflect the sky (fresnel) by day and some are lit at night (interior colour by use); ambient
      occlusion at wall feet and under eaves.
- [ ] **R5 Distance**: impostors or a merged low-detail mesh beyond ~400 m so whole towns show at a distance cheaply.
- [x] **R6 Houses first near the car** (done 2026-12-19: the car's tile and tiles within 300 m skip the road-first wait; Oslo's first houses 182 s → 18 s after START, start unchanged; no box pass needed — the wait, not the build, was the delay): in big towns, build the footprints nearest the car and the road first (a plain box pass,
      then the detailed pass), so a town is not empty for minutes after START.

### Not to use
FKB-Bygning, vendor/city 3D models, Norge i bilder, Mapillary-derived data — restricted or not redistributable in the bundle.

## 4. Checks for any step
EditMode tests for the pure rules (style pick, parts, codes); `PreviewShots -previewHouses`, `-previewFloat`, `-previewWindows`;
before/after shots at fixed spots (central Oslo 59.9127,10.7392; Bergen 60.3975,5.3245; a farm; a cabin area); frame time and
heap on a phone; the no-duplicate and no-structures-on-roads surveys stay 0.
