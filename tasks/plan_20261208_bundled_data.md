# Plan: Norway's map data baked once and served with the game (2026-12-08)

**Why.** The public services are slow or overloaded at times (Overpass on 2026-12-06: 36 s for one node, mirrors
hanging; NVDB has ~12 calls per tile). Most of what the games ask for changes slowly and is small once packed, so it
is downloaded once for the whole of Norway, packed per 8 km cell and served from GitHub Pages next to the games. The
games ask the bundle first and the live service only where the bundle has nothing.

Owner's requests: bundle road signs, traffic lights etc. and any other data that fits (2026-12-07); find more
efficient compression first; download carefully so as not to be blocked; add lane/edge markings, sidewalks, bus
shelters, lay-bys/bus stops, bridges, tunnels, ferry quays, speed bumps, pedestrian crossings, wildlife danger
(show moose there), road curvature and gradient (more lifelike roads), National Tourist Routes (pick one from a
dropdown / search), ferry connections and place names, and see how they compress and can be used (2026-12-08).

## Measured (compression lab, 2026-12-07/08, on the 2.9 GB local cache; scripts in the session scratchpad survey/)

| Choice | Result |
|---|---|
| deflate vs brotli vs xz | brotli 10–15 % smaller than deflate on NVDB, 4–7 % on houses; xz ≈ brotli −3 % |
| columns (counts / x / y / attributes apart) vs rows | 5–15 % smaller |
| precision 0.1 → 0.5 m | 10–25 % smaller (houses 30 %) |
| Hilbert order vs row-major | no gain |
| attribute dictionary per layer | signs 30 k distinct sets per 164 k plates; other layers < 200 |
| rectangles for houses | only 16 % of Norway's outlines are rectangles: 3 % gain, not worth it |
| **one road geometry + layers as intervals on it** (linear referencing) | speed limits 14.4 → 1.2 B, surfaces 15.7 → 4.2 B, widths 9.3 → 7.6 B per object; the geometry once ≈ 17 B per piece |

**Decision.** deflate (raw) per layer: both browsers (`DecompressionStream('deflate-raw')`) and Unity
(`System.IO.Compression.DeflateStream`, already used by the baked tracks) decode it with no extra code; brotli would
need a decoder in both games for ~10 %. The savings come from structure: columns, 0.5 m, dictionaries. Linear
referencing is phase 5 (it saves ~30 MB of ~250 but needs the geometry cutting in both games).

## Sizes for the whole of Norway (estimates from the lab, × Norway-wide counts)

| Layer | Count | Est. packed |
|---|---|---|
| NVDB signs 96 | 1.16 M | 6–8 MB |
| NVDB street lights 87 + masts 181 + stretches 86 | 1.4 M | 5–7 MB (ids kept: +4 B each) |
| NVDB speed limits 105, surfaces 241, widths 838/583 (own geometry) | 2.2 M | 35–45 MB |
| NVDB traffic lights 89/90/91, cameras 162/823 | 65 k | < 1 MB |
| NVDB new layers (markings 99/519, sidewalks 48, shelters 25, lay-bys 47, bridges 60, tunnels 581/67/69, quays 64, ferries 770, bumps 103, crossings 174, wildlife 291, curvature 639/640/825, tourist routes 777, place names 343) | 2.7 M | 30–45 MB (curvature is most of it) |
| OSM houses | 4.19 M | ~55 MB |
| OSM roads (drivable classes) | ~1.2 M | 30–40 MB |
| OSM land use, natural, water, waterways, power | ~2.5 M | 60–100 MB |
| **Total** | | **~230–300 MB** (GitHub Pages site limit 1 GB; Unity build 41 MB) |

**Measured after the full bake (2026-12-08 05:40Z; 32 NVDB types, all downloaded without a block):** NVDB cells
131 MB in 5042 cells, OSM 252 MB + roads 68 MB, global.gtnd 0.49 MB, dictionaries 2.4 MB: **~455 MB**. New layers:

| Layer | Objects | Packed | Use in the game |
|---|---|---|---|
| 99 lane / edge markings (lines) | 196 k | 11.2 MB | centre / edge line type per stretch (solid, dashed, none) |
| 519 marking points (arrows, text) | 146 k | 1.9 MB | painted arrows and words at junctions |
| 48 sidewalks / paths | 58 k | 1.2 MB | kerbs and pavements beside town roads |
| 25 bus shelters | 17 k | 0.6 MB | shelter props |
| 47 lay-bys / bus stops | 78 k | 2.0 MB | widened shoulder; a place to stop in free roam |
| 60 bridges | 29 k | 1.8 MB | bridge extents cross-checked with OSM |
| 581 / 67 / 69 tunnels | 1.3 k + 6 k + 2 k | 1.6 MB | tunnel extents and tunnel lights |
| 64 ferry quays | 0.7 k | 0.06 MB | a stage ends at the quay |
| 770 ferry connections | 140 | global | ferries on the route map |
| 103 speed bumps | 38 k | 0.5 MB | bumps in the road surface |
| 174 pedestrian crossings | 30 k | 0.6 MB | zebra markings |
| 291 wildlife danger | 1.2 k | 0.4 MB | **done**: moose / deer / reindeer there |
| 639 / 640 / 825 curvature, gradient | 747 k + 773 k + 499 k | 27.8 MB | surveyed bend radius and gradient; pace notes |
| 777 tourist routes | 18 | global | **done**: search + DRIVE |
| 343 place names | 31 k | 1.0 MB + global | instant route search |

The first bake also put 777 and 770 into the cells: 11.6 MB for 18 routes, each copied into every cell it crosses.
They are now only in global.gtnd (`GLOBAL_ONLY_TYPES` in bake_nvdb.py).

## Format: GTND cells

- Grid: EPSG:25833, cells of 8192 m (4 × 4 game tiles of 2048 m), cell (i, j) = E ∈ [8192 i, 8192 (i+1)), N likewise.
- Files: `data/<group>/<i>_<j>.gtnd`, groups `nvdb`, `osm` (houses, land, water, power), `roads` (OSM drivable roads),
  plus `data/global.gtnd` (tourist routes, ferry connections, place names) and `data/manifest.json` (format version,
  data dates, the cells present per group, attribution).
- A cell file: magic `GTND`, version, a table of layers (name, raw length, packed length), each layer one deflate-raw
  block of columns: counts, ids (delta), coordinates (0.5 m, delta zigzag varint, x/y/z apart; z for NVDB),
  attribute-set index into a JSON dictionary stored with the layer, relations (NVDB parent/child ids).
- An object is stored in every cell its bounding box touches (the games already drop duplicates by id when tiles
  overlap); a line or polygon is never cut.
- The games read a cell and answer exactly what the live service would have (NVDB `objekter` with the fields the game
  reads, Overpass `elements` with `geometry` / `members` and the tags the game reads), so the parsers stay as they are
  and the GeoCache keeps working. Kept fields: NVDB geometry WKT (Z), properties the games read, `lokasjon`
  (stedfestinger, vegsystemreferanser: strekning, trafikantgruppe, retning, sideposisjon, adskilte_løp), relations;
  OSM the tags both games' queries and parsers use.

## Steps

### 1. Download (careful)
- [x] `bake/download_nvdb.py`: 33 types for the whole country, 1000 a page (NVDB answers 800), gzipped pages under
      `~/rally-bake/raw/nvdb/<type>/`, resumable. Politeness: 2 requests in flight, 1 s between pages, exponential
      back-off, Retry-After on 429, stop and write `BLOCKED` on 403 / repeated 429. Started 2026-12-08 00:00 (a
      connection reset at 3 workers / 0.2 s led to the slower settings).
- [x] Geofabrik `norway-latest.osm.pbf` (1.38 GB, 2026-12-07) to `~/rally-bake/raw/osm/`, once.
- [x] NVDB catalogue (427 types) and Norway-wide counts of 62 candidates: `~/rally-bake/raw/catalog/`.

### 2. Bake
- [x] `bake/gtnd.py`: the cell writer and a reader (round-trip test), shared by the bakers.
- [x] `bake/bake_nvdb.py`: pages → cells (group `nvdb`), layers per type; measure real sizes.
- [x] `bake/bake_osm.py`: pbf → GeoPackage with `ogr2ogr` (own `osmconf.ini` with the tags the games read) → cells
      (groups `osm`, `roads`); multipolygons as relations with outer/inner members like Overpass `out geom`.
- [x] `bake/bake_global.py`: tourist routes (name, geometry 5 m), ferry connections, place names (name, kind, position).
- [x] `bake/publish_data.sh`: zip `data/`, upload to the GitHub release `data-bundle`; `pages.yml` unpacks it to `/data/`.
      Published 2026-12-08 08:15Z on the owner's go (426 MB zip, 16 768 files); Unity on Pages reads it (checked: no
      NVDB / Overpass requests, cells in 150–350 ms). Never in git. The JS game does not read it (owner: keep it light).

### 3. Games read the bundle (both)
- [x] Unity: `Geo/Bundle/GtndCell` (decode) + `BundleSource` (cells for a bounds → API-shaped answers), asked before NVDB
      and Overpass in `NvdbSource`, `NvdbSignals`, `NvdbSpeedCameras`, `OverpassSource`; live service where a cell is
      absent; EditMode tests with a fixture cell written by `bake/gtnd.py`.
      Done 2026-12-08: 11 EditMode tests (fixtures by `Tests/EditMode/Geo/Fixtures/Bundle/make_fixtures.py`); checked on
      the real bundle: 62 layers decode as gtnd.py, 3170 real sign plates and 465 speed cameras parse identically.
- [x] ~~JS: `src/bundle.js`~~ removed 2026-12-08 on the owner's word: the JS game stays lightweight and asks the live
      services directly, like before.
- [x] The manifest is read once; a missing cell is asked once per visit (404 is cached).

### 4. New data in the game
- [x] Wildlife danger stretches (291): moose (and deer where the stretch says hjort) appear near the road there,
      using the existing animal actors; warning sign already from NVDB signs.
- [x] National Tourist Routes (777): a searchable dropdown on the start screen (both games) builds the stage along
      the chosen route.
- [ ] Place names (343 + Kartverket SSR fallback): instant route search from `global.gtnd`.
- [ ] Ferry connections (770) and quays (64): shown on the route map; a stage ends at a quay instead of driving into the fjord.
- [ ] Speed bumps (103) and pedestrian crossings (174): bumps in the road surface, zebra markings.
- [ ] Lane / edge markings (99, 519): NVDB line types where OSM has none.
- [ ] Bus shelters (25), lay-bys (47), sidewalks (48), bridges (60), tunnels (581/67/69): props and kerbs; tunnel
      and bridge extents cross-checked with OSM.
- [ ] Curvature and gradient (639/640/825): bends drawn as arcs with the surveyed radius instead of OSM's polyline
      corners, and road gradients from the surveyed profile; pace notes from the radius.

### 4b. Terrain (owner 2026-12-08: coarse terrain bundled, 1 m only along the route, a few hundred metres each side)
Measured on two DTM 10 sheets (planar predictor, deflate): 10 m/0.5 m ~740 MB for Norway, 20 m/0.5 m ~260 MB,
30 m/0.5 m ~140 MB. Source: Geonorge DTM10-2021 UTM33, 254 zips (~20 GB) from the static file server.
- [x] Owner picked 20 m + generated detail; 1 m height steps after the 0.5 m bake came to 429 MB: 329 MB, 6 471 land cells,
      389 sea (2026-12-08). No pyramid: a cell is ~50 kB.
- [x] Coarse tiles from the bundle; Kartverket WCS only for the 1 m corridor (±300 m along the route).
- [x] Generated detail: slope-scaled noise (none at sea level).
- [ ] OSM water / river / coast constraints on the terrain; forest from OSM when SR16 fails.
- [x] `bake/verify_bundle.py`: the bundle against this spec; 157 checks pass (place names fixed).

### 5. Later
- [ ] Linear referencing: one road geometry per veglenkesekvens, line layers as intervals (−30 MB).
- [ ] Monthly re-bake in a scheduled GitHub workflow (Python only, no Unity licence).
- [ ] Forest map (SR16) if it fits.

## Review
(filled in at the end)
