# Data delivery: cache live sources on GitHub, larger bundle files — 2026-12-17

Owner (2026-12-17): "I notice NIBIO, Geonorge servers are called at startup. Can some of this data be cached on my GitHub?
Also the road data seems to be in very small files; can this be restructured giving larger, more compressible files?"

Status: plan only. No code or data changed. Measured 2026-12-17 ~09:30–09:45 UTC.

## How this was measured

- **Live site.** Headless Chrome, a fresh profile, `?drive=59.9141,10.7378&bench` (the Oslo default start, then the
  bench drive: 60 s at 70 km/h, then 60 s standing). CDP Network events were recorded. A second run used the same
  profile (warm). Script: scratchpad `net1217/rec.py` + `tools/summ.py`; results in `net1217/cold.json` and `warm.json`.
  - Headless uses software GL, so the absolute times are slow. Compare them only with each other.
- **Bundle.** Measured read-only from `~/rally-bake/data`. It is the same build as the live site (manifest
  `built 2026-12-12T21:49:26Z`).
- **Compression.** 300 random cells per group were re-encoded with brotli, zstd and a trained zstd dictionary
  (scratchpad `net1217/tools/comp.py`).
- **Probes.** A few `curl` header and Range probes against Pages. Six small NIBIO SR16 WMS GetMap requests. Geonorge
  catalogue metadata for the SR16 licence.

## 1. What is fetched at a start and drive (Oslo, cold profile)

Totals: **261 requests, 69 MB**. Of these, 247 requests and 66.6 MB came before "start buffer met" (124 s cold).
The Unity build is 45.6 MB of that.

**Warm** (same profile): **15 requests, ~0 MB**, start buffer met at **74 s**. Nothing external was asked: every bundle
cell, WCS tile, SR16 tile, MET, Entur and vegnett answer came from IndexedDB (GeoCache). The cache works; the cost is
the cold or new-area start.

### 1a. External services

| Source (URL pattern) | Count (start / total) | Bytes | Blocks start? | In bundle? Why still fetched | Licence / attribution | Redistribute on Pages? | Changes | Size if baked for all Norway |
|---|---|---|---|---|---|---|---|---|
| **Kartverket WCS 1 m DTM** `wcs.geonorge.no/skwms1/wcs.hoyde-dtm-nhm-25833?…GetCoverage…` | 24 / 34 | 5.5 / 8.0 MB (576 KB per 256 m tile, GeoTIFF float32 gzip) | **Yes**: dtm1 tiles along the route are in the start buffer ("dtm1 24× 5760 ms"); each answer takes 0.2–1.7 s on the wire | No. The bundle has 20.48 m terrain only (`dem/`); `BundleDem` sends cellM < 4 m to the WCS | CC BY 4.0, "© Kartverket" | Yes, with credit | Yearly or less (new laser scans) | **Too large.** ±100 m bands along ~95 000 km of public road: ~39 000 km² of 1 m samples, ≈ 600 k tiles × ~30 KB (decimetre-quantised, predicted, deflated) ≈ **15–20 GB**. National Tourist Routes only (≈1 850 km, ±300 m): ≈ 0.5 GB |
| **NIBIO SR16 WMS** `wms.nibio.no/cgi-bin/sr16?…LAYERS=SRRTRESLAG / SRRKRONEDEK…` | 82 / 82 (41 tiles × 2 layers) | 0.18 MB (0–4 KB each; 128 × 128 PNG per 2 km tile) | Yes: the overlay of a tile waits for its Cover (OverlayFetch). 82 requests on **HTTP/1.1** in t 40–44 s, 0.2–1.7 s each | No | NLOD 1.0 (Geonorge metadata, checked 2026-12-17), "Skogressurskart SR16 © NIBIO" | Yes (NLOD) | "Irregular" (raster updated 2026-08-31) | 16 m, species 2 bits + crown 4 bits = 1 byte/px, deflate: a fully forested 8 km cell is **94 KB** (brotli 87, zstd 91). ≈37 % of land is forest → **≈150–300 MB** for all land cells. At 32 m: **≈50–90 MB** |
| **NVDB vegnett** `nvdbapiles.atlas.vegvesen.no/vegnett/api/v4/veg?veglenkesekvens=…` (speed-camera direction, `NvdbSpeedCameras.Meter`) | 30 / 30 | 0.01 MB | No (overlay side work), but 30 HTTP/1.1 round trips at t 58 s | No: "the metering lookup stays live" | NLOD, "Statens vegvesen" | Yes | Weekly-ish (road net) | One heading per ATK point with a control direction: a few KB, as an `extra` on nvdb162/823 |
| **MET Locationforecast** `api.met.no/weatherapi/locationforecast/2.0/complete` | 1 / 1 | 91 KB | No (season climate if missing) | n/a (forecast) | CC BY 4.0, "MET Norway" | Not useful (real time) | Hourly | — **stays live** |
| **Entur Journey Planner** `api.entur.io/journey-planner/v3/graphql` | 2 / 2 | 1 KB | No | Fallback table in code | NLOD, "Entur" | — | Daily | — **stays live** |
| Overpass mirrors | 0 | — | — | Yes (osm, roads). Only asked where the bundle cannot answer (abroad, missing cell) | ODbL | — | — | already baked |
| NVDB vegobjekter | 0 | — | — | Yes (nvdb group) | NLOD | — | — | already baked |
| OSRM `router.project-osrm.org`, `routing.openstreetmap.de` | 0 (only on GENERATE ROUTE) | — | — | No (query-dependent) | ODbL data | — | — | — **stays live** |
| Kartverket stedsnavn `ws.geonorge.no/stedsnavn/v1/navn` | 0 (only when typing a place) | — | — | Partly (nvdb343 / global) | CC BY 4.0 | Yes | Continuous | Optional settlement gazetteer (By/Tettsted/Grend … ≈ 10–20 k names) ≈ 0.3–0.6 MB gz; fuzzy search over all names stays live |
| OSM tiles `tile.openstreetmap.org` (route map) | 0 at a link start | — | — | No | ODbL / tile policy | No (tile usage policy) | — | — **stays live** |
| Vegvesen DATEX webcams `ogckart-sn1…/datex_3_1/ows`, images `kamera.atlas…` | 0 in this run | — | — | No (list cached a month) | NLOD | Images: no (live stills) | Minutes | — **stays live** |
| cdnjs (Leaflet, PeerJS), PeerJS signalling | 3 | 0.06 MB | No | — | MIT | — | — | — |

Not fetched at run time (already in the build or bundle): Artsdatabanken bioclimate (`Resources/bioclimate.bytes`),
NVE glaciers (`farice/`), wildlife areas (`wildlife/`), harbours, stars, borders.

### 1b. Our own Pages bundle at the same start

| Group | Requests at start | MB | Note |
|---|---|---|---|
| manifest.json | 1 | 0.07 (280 KB JSON, gzip by Pages) | lists every cell of every group |
| dict/*.json | 22 | 0.71 | one JSON per layer; parsed to `Dictionary` trees (memory plan: "bundle JSON dicts") |
| nvdb/ | 16 | 5.32 | |
| osm/ | 8 | 4.15 | |
| roads/ | 23 | 2.72 | road regions reach 7 cells that nvdb/osm do not |
| dem/ | 16 (+4 driving) | 0.77 | |
| far/ | 6 | 0.53 | |
| global/, wildlife/ | 1 + 1 | 1.02 | whole-Norway files |
| **Total data** | **94** | **≈15.3** | HTTP/2, one connection, `cache-control: max-age=600`, `?v=<group stamp>` |

The union of 8 km cells asked by nvdb/osm/roads/dem is **23 cells**. Today that costs 63 cell requests (12.95 MB);
one file per cell would be 23 requests (16.8 MB, because nvdb/osm would also come for the 7 road-only cells).

**What "very small files" really is.** The small files at a start are **NIBIO's 82 PNGs (0–4 KB, HTTP/1.1)** and the
30 vegnett lookups, not the bundle. Bundle cells have a median of 7–37 KB, and they arrive multiplexed on one HTTP/2
connection.

## 2. The bundle's current layout (`~/rally-bake/data`, 709 MB; release asset `data-bundle.zip` 694 MB)

Grid: 8192 m cells in EPSG:25833 (`i_j` = ⌊E/8192⌋_⌊N/8192⌋); far/farice: 64 km tiles. 6 860 covered cells.

| Group | Files | Total | p10 | p50 | p90 | p99 | max | Format | How asked |
|---|---|---|---|---|---|---|---|---|---|
| nvdb | 5 042 | 131.5 MB | 1.4 KB | 15.6 KB | 53.9 KB | 196 KB | 1.31 MB | GTND v2, 30 layers per cell, each deflate-raw | per cell, by overlay bounds |
| osm | 6 999 | 255.5 MB | 1.5 KB | 31.6 KB | 65.7 KB | 208 KB | 0.84 MB | GTND, 4 layers (osmb/osml/osmw/osmp) | per cell |
| roads | 5 067 | 65.0 MB | 1.1 KB | 6.9 KB | 28.2 KB | 98 KB | 0.44 MB | GTND, roads + roadx | per cell, by 6 km road regions |
| dem | 6 471 | 225.6 MB | 14.9 KB | 37.5 KB | 48.8 KB | 56.5 KB | 63.6 KB | GTDM v2, 401² heights, 20.48 m, predictor + varints, deflate | per cell, coarse ring ≤ 7 km |
| far | 145 | 9.0 MB | 4.2 KB | 69 KB | 108 KB | 119 KB | 120 KB | GTDM, 401² at 163.84 m | per 64 km tile |
| farice | 80 | 0.4 MB | | 3.6 KB | 15 KB | | 33 KB | GTDM | per 64 km tile |
| dict | 38 | 2.4 MB | 0.16 KB | 3.5 KB | 177 KB | | 846 KB | JSON (gzip by Pages) | one per layer, all fetched at first use |
| global | 1 | 0.72 MB | | | | | | GTND (777, 770, 343) | at start |
| wildlife | 1 | 0.30 MB | | | | | | GTWA | at start |
| manifest | 1 | 0.28 MB | | | | | | JSON (68 KB gzip) | at start |
| poi (code ready, not published) | — | — | | | | | | GTND osmf | per cell |
| **All** | **23 845** | **≈690 MB** | | | | | | | |

Compression today:
- Cells are already **varint-packed and deflated per layer**. The raw-to-file ratio is only 1.4–1.7×.
- Pages **also gzips** `application/octet-stream` (69 331 B → 69 374 B: pure overhead).
- Pages applies a Range to the **gzipped** bytes (`content-range … /69374`).
- `.unityweb` (`application/vnd.unity`) is **not** gzipped by Pages.
- No `.br` Content-Encoding is served for data: decoding is done in C# (`GtndCell`, zlib inflate).

### Recompression experiment (300 random cells per group; MB for the sample)

| Group | file today (deflate per layer) | raw | deflate whole cell | brotli-11 per layer | brotli-11 whole cell | zstd-19 per layer | zstd-19 + trained 112 KB dict | brotli of 16 cells as one stream |
|---|---|---|---|---|---|---|---|---|
| nvdb | 8.44 | 14.60 | 7.59 (−10 %) | 7.66 | 6.63 (−21 %) | 8.22 | 7.07 (−16 %) | 6.36 (−25 %) |
| osm | 11.84 | 17.37 | 11.75 (−1 %) | 10.91 | 10.78 (−9 %) | 11.73 | 11.55 (−2 %) | 10.46 (−12 %) |
| roads | 3.14 | 4.45 | 3.11 (−1 %) | 2.85 | 2.82 (−10 %) | 3.11 | 3.02 (−4 %) | 2.65 (−16 %) |

Reading:
- **Larger files do not buy much compression.** The format already removes most redundancy.
- One deflate stream per cell gives −1 to −10 % for free.
- Brotli gives another ~10 % but needs a managed brotli decoder in wasm, because Pages serves no `br` encoding for
  our files. That costs code size, CPU (~2–3× slower than inflate in Mono) and a second window buffer (4 MB at lgwin 22).
- Trained zstd dictionaries help nvdb only.
- Whole-region packs (16 cells) gain 12–25 %, but must be downloaded and inflated as one: bigger peaks (below).

## 3. Options for larger files, weighed

Limits that matter (GitHub docs; Pages probed 2026-12-17):
- **Pages:** published site ≤ **1 GB**. Today: data 694 MB + Unity 45 MB + legacy-js, so **≈0.75 GB used**.
  - Soft bandwidth 100 GB/month: a cold start is ~60 MB, so ≈1 600 cold starts a month.
  - Deploy ≤ 10 min. 10 builds/hour soft.
  - No per-file limit below 100 MB that matters here.
  - HTTP/2 and h2 multiplexing: yes. `access-control-allow-origin: *`: yes. `accept-ranges: bytes`: yes.
  - `max-age=600`. Pages gzips octet-stream and JSON.
- **Release assets:** ≤ 2 GiB per file, no total cap. **Not readable by the game**: the `github.com/…/releases/download`
  302 has no CORS header (probed). Releases stay the *transport* to Pages, as today.
- **Memory (top problem).**
  - The wasm heap never shrinks. A download is a managed `byte[]` (`Http.GetBytes`). `ParseBudget` reserves ~4× the
    packed size for the decode.
  - Today the largest cell is 1.3 MB packed (≈5 MB decode). Fetching whole packs would hold **5–20 MB byte[] per
    pack** (32 km p99 5.2 MB, max 9.1 MB; 64 km max 20.6 MB). Fully decoding them would cost 4× that, in the same
    t 20–32 s burst the memory plan is fighting.

| Option | Requests at Oslo start (data) | Bytes | Heap peak | Cache / invalidation | Verdict |
|---|---|---|---|---|---|
| A. Today: file per group per cell | 94 | 15.3 MB | per cell (≤ 5 MB decode) | IDB per file, per-group stamp: a re-bake of one group refetches only that group | baseline |
| B. **One cell file, all groups, sections individually deflated** (GTNC) | ≈23 cells + 6 far + 4 = **≈33** | ≈+30 % (16.8 vs 12.95 MB for cells) unless sections are read by Range | same as today if sections are decoded lazily and the file's byte[] is dropped | a re-bake of any group changes every cell file (returning players refetch the visited area, ~15–20 MB) | good request cut, costs bytes and per-group invalidation |
| C. **Region packs (32 km, 629 files) + binary index + HTTP Range per cell section**, adjacent sections coalesced into one range | ≈23–33 | = today (only the needed sections) | = today (Range = one cell's sections) | IDB keyed `group/cell@stamp`: per-group invalidation kept; 23.8 k files → ~650 | **Best**, but **blocked by Pages gzip**: Range applies to the gzipped body. Needs an extension Pages does not gzip (`.unityweb` is not; `.bin`/`.pbf`/`.zip` untested) — probe first |
| D. Whole region packs (16/32 km) fetched whole | 6–10 | +60–200 % (cells outside the view come too) | **+5–20 MB byte[] per pack + 4× decode**: worse on iPhone | coarse invalidation | **reject** |
| E. Brotli / zstd-dict re-encoding of sections | = | −5 to −20 % | + decoder window (zstd dict 112 KB + window; brotli 4 MB) | format bump | later, only nvdb has a worthwhile gain (−16 to −21 %) |
| F. Dicts: 22 JSON → **one binary string table per group** (`dict/<group>.gtsd`) | −19 | −0.3 MB | −10 to −30 MB live (no `Dictionary<string,object>` trees; memory_impact_20261217) | per-group stamp | **do** |
| G. Manifest cell lists → binary bitset per group (`manifest.bin`, ~10 KB) | = | −60 KB | −2 to −5 MB transient (280 KB JSON → HashSets of strings) | — | do with F |

## 4. Recommendations

### Bake into the bundle (cache on GitHub)

1. **NIBIO SR16 → new group `cover`** (8 km cells, 512² at 16 m, one byte per pixel: species class 2 bits + crown class
   4 bits, deflated; decoded straight into `CoverRaster` with no PNG and no `Texture2D`).
   - **Result:** 82 HTTP/1.1 requests at the Oslo start become 0, or ≈23 sections within the cell file in option C.
   - **Licence:** NLOD, attribution "Skogressurskart SR16 © NIBIO". Already credited (README table, Credits, start-screen
     line), so only "live, cached" changes to "bundle". Add `sources.sr16` (raster date) to the manifest and the release
     notes.
   - **Source:** the NIBIO raster download (Geonorge "SR16 raster", kartkatalog.nibio.no ATOM) or WMS GetMap at 512² per
     cell (≈7 000 requests, polite, one bake).
   - **Size:** 150–300 MB at 16 m. That **does not fit** in the 1 GB Pages site next to today's 0.75 GB. Choose one:
     - (a) a second Pages site (repo `norwayralley-data`, same CDN, CORS `*`, its own 1 GB) for `cover/` (and later
       `dem/`);
     - (b) 32 m (50–90 MB, blockier forest edges);
     - (c) only cells within ~3 km of a road.
   - Recommended: (a), with the phase-0 size measured first.
   - The game keeps WMS as the fallback (abroad, missing cell), like Overpass.
2. **Speed-camera direction** (vegnett metering): computed in `bake_nvdb.py` for nvdb162/823 points with a control
   direction, and stored as `extra.travel`. This removes 30 live requests; the live lookup stays only for the
   no-bundle path.
3. **Optional: settlement gazetteer** for the START/FINISH boxes (By, Tettsted, Grend … from stedsnavn, CC BY 4.0,
   ≈0.5 MB gz in `global/`). It gives instant offline suggestions; the fuzzy search stays live.

### Must stay live (and why)

- **Kartverket 1 m DTM (WCS).** Norway-wide it is 15–20 GB even as road bands. That is beyond Pages and Releases-as-CDN.
  - Keep it live, cached in IndexedDB (warm start: 0 requests).
  - To make cold starts independent of it: **do not count dtm1 in the start buffer**. Start on the bundle's 20 m
    ground and fade the 1 m tiles in (TileWorld already fades). This is a gameplay-side change, Phase 4, optional.
  - Curated routes could later get pre-baked 1 m strips on the second Pages site (≈0.5 GB for all 18 tourist routes).
- **MET** forecast (hourly), **Entur** ferries (daily), **OSRM** routing (per query), **stedsnavn fuzzy search**
  (per keystroke, ~900 k names), **OSM map tiles** (tile policy, zoom-dependent), **webcam stills** (minutes),
  **PeerJS** (signalling).
- **Overpass/NVDB:** fallback only. Already baked.

### Layout change

- **F + G now** (cheap, memory-positive): dicts as binary string tables (22 → 3–4 requests) and a binary manifest.
- **C as the target**, gated on a Pages probe that some extension is served without gzip and with exact Ranges:
  - 32 km region packs (`pack/<I>_<J>.<ext>`) hold each cell's sections (dem, roads, osm, poi, nvdb, cover) contiguous
    in that order.
  - A binary index gives, per cell and group, offset and length. It is ≈7 000 cells × 6 × 8 B ≈ 340 KB raw,
    ≈100 KB deflated: smaller than today's manifest JSON + dict JSON together. It is fetched once and cached.
  - The game asks one Range per cell covering the groups it needs now (coalesced). IDB stores each section under
    `group/cell?v=<group stamp>`, so per-group invalidation is unchanged.
  - Expected at the Oslo start: data requests **94 → ≈30**, data bytes **≈15.3 → ≈14.5 MB** (gzip overhead and dict
    JSON gone, a one-deflate-per-section gain of 1–10 %), heap peak **unchanged or lower** (no dict trees, no manifest
    string sets, never more than one cell's sections per byte[]).
  - Pages file count **23 845 → ≈700**: faster unzip and deploy, smaller zip index.
  - With SR16 baked: external requests at the start **139 → 27** (24 WCS + MET + 2 Entur).
- **If the Pages probe fails** (everything is gzipped): fall back to **B without Range** for nvdb + osm + roads + poi + cover
  (one cell file, sections lazily inflated; dem stays its own group because its ring is wider). That gives ≈94 → ≈45
  requests at +10–30 % bytes, and the per-group invalidation is lost. Weigh this with the owner before doing it. The
  gain on HTTP/2 is small.
- **Not recommended:** whole-pack downloads (D), and brotli/zstd now (E). The gain is ≤ 10–20 %, paid in heap and a
  decoder in wasm.

## 5. Phased steps

Verification tools:
- **Requests:** `net1217/rec.py` (CDP network log) cold and warm, Oslo `&bench`; also Hemsedal `61.1153,10.4663` and
  Geiranger `61.5640,7.9990`.
- **Heap:** scratchpad `iphone/mem.py` 414×896 `&memlog` (wasm heap peak, mono reserved/used).
- **Bundle:** `python3 -I bake/verify_bundle.py`.
- **Tests:** EditMode suite.

**Phase 0 — measure and probe (no player-visible change)**
- [ ] Record the baseline: cold/warm requests, bytes, start time and heap peak for the 3 spots.
  - Verify: the table matches §1 (Oslo: 94 data + 139 external requests cold, 15 warm).
- [x] Probe Pages with a throwaway deploy of 4 test files (`.bin`, `.pbf`, `.zip`, `.unityweb`, 1 MB random):
  `content-encoding` and an exact `content-range` with `Accept-Encoding: gzip, br`.
  - Verify: at least one extension is not gzipped, with exact 206 ranges. Otherwise option C is off.
  - Done 2026-12-17 (review below): `.zip` and `.unityweb` pass; `.bin`, `.pbf`, `.dat`, `.gtnd` are gzipped and their ranges
    apply to the gzip bytes.
- [x] Bake SR16 for 50 sample cells (forest, coast, mountain) at 16 and 32 m.
  - Verify: Norway-wide size extrapolated. Pixels equal the WMS classes for 3 tiles (`Sr16Colours` classification).
  - Done 2026-12-17: 16 m ≈ 247 MB (90 %: 188–307), 32 m ≈ 71 MB (55–89); classified with `Sr16Colours`' own rules (review).
- [ ] Decide hosting with the owner: a second Pages repo (recommended) or 32 m in the main site.

**Phase 1 — SR16 and camera direction into the bundle**
- [x] `bake/bake_cover.py` writes `cover/<i>_<j>.gtcv`, and the manifest gets group `cover` + `sources.sr16`.
  - Verify: verify_bundle checks that every land cell has a cover file, it decodes, the classes are within range, and
    random cells match the WMS.
- [x] `BundleSource.Cover` + `Sr16Source { Bundle }`: the bundle first, the WMS as fallback.
  - Verify: EditMode test decoding a fixture cell. Oslo cold run: **0 `wms.nibio.no` requests**, overlay latency down.
  - Done 2026-12-22 (tasks/plan_20261222_heights_on_pages.md, step 2, review): 16 m near the roads, 32 m elsewhere, top height too, 62 MB. Not published.
- [x] `bake_nvdb.py`: `extra.travel` on 162/823. `NvdbSpeedCameras` skips Meter when it is present.
  - Verify: **0 vegnett requests**. The camera directions in a test equal the live lookup for 20 cameras.
  - Done 2026-12-17 as `extra["rally:travel"]` on 162 (823's line already carries its direction), baked into a test copy only;
    ships with the next data publish. Numbers in the review.
- [x] Credits:
  - README table: SR16 "bundle (+ live fallback)".
  - Credits: unchanged text.
  - Start-screen line in `Hud.uxml`: already has "forest SR16 © NIBIO (NLOD)".
  - `publish_data.sh` notes: add "forest SR16 © NIBIO (NLOD), terrain © Kartverket (CC BY 4.0)" (Kartverket DTM 10 is
    missing from the release notes today).
  - `bake_global.py` attribution.
  - Verify: the grep checklist in the memory rule credit-data-sources.

**Phase 2 — binary dicts and manifest (memory first)**
- [x] `dict/<group>.gtsd` (string table + typed values) and `manifest.bin` (groups, per-group cell bitset over the
  covered list). Keep `manifest.json` for one release, for old clients.
  - Verify: data requests at the Oslo start 94 → ≈75. `&memlog` census "bundle" shrinks (target −10 MB live). Heap
    peak not higher. verify_bundle round-trips the dicts.
  - Done 2026-12-17 against a test bundle; ships with the next data publish. Numbers in the review.

**Phase 3 — region packs with Range (only if the Phase 0 probe passed)**
- [ ] `bake/pack_bundle.py` turns cells into `pack/<I>_<J>.<ext>` (32 km) + `index.bin`. Sections are the existing GTND/GTDM
  bytes, unchanged, so the decoders stay as they are.
  - Verify: verify_bundle reads every section through the index and compares it byte-equal with the cell files.
- [ ] `BundleSource.Load` uses a Range per cell (coalesced), with IDB keys per section and group stamp. The cell-file path
  stays as a fallback when there is no `index.bin`.
  - Verify: Oslo cold data requests ≤ 35. Warm 0. Bytes ≤ today. Heap peak ≤ the Phase 2 value. Hemsedal and Geiranger
    the same. iPhone emulation 414×896 shows no new peak.
- [ ] Publish both layouts for one release (cells + packs), then drop the cells.
  - Verify: the Pages site size stays < 0.9 GB (`du` of the zip). Old cached clients still start.

**Phase 4 — optional**
- [ ] Start buffer without dtm1 (fine tiles fade in after the start).
  - Verify: cold start time drops by the WCS share. No car-on-wrong-ground (the start-placement survey).
- [ ] Settlement gazetteer in `global/`.
  - Verify: START/FINISH suggestions appear offline. Credits unchanged (stedsnavn is already credited).
- [ ] nvdb sections brotli/zstd-dict (−16 to −21 %), only if a decoder costs < 0.5 MB wasm and no heap peak.

Each phase also needs: EditMode green, CHANGES.md entry, bake/README.md and ARCHITECTURE.md (bundle layout diagram)
updated, and `tasks/lessons.md` if a step fails.

## 6. Risks

- **Pages size.** The 1 GB published-site limit, at 0.75 GB today. SR16 at 16 m breaks it. Hence the second Pages repo
  or 32 m. Track the zip size in `publish_data.sh` and fail above 0.95 GB. GitHub calls Pages "not a free file host",
  so bandwidth is a soft 100 GB/month. Watch it if traffic grows.
- **Gzip and Range on Pages.** Undocumented behaviour; it could change. Keep the cell-file fallback path in code.
- **Cache invalidation.** Keep the `?v=<group stamp>` keys per section. Never key packs by build time alone: a re-bake of
  one group must not refetch everything. The `max-age=600` HTTP cache plus the IDB stamp sweep (`CacheVersions`)
  already handle old copies. `index.bin` must carry the stamps it was built with.
- **Old clients.** A cached old Unity build asks for `manifest.json` + cell paths. Publish the old layout alongside for
  ≥ 1 release (size permitting), or bump `format` so old clients fall back to live services with a log line, not a
  crash. Saved routes pin cells by URL (PinningCache): migrate the pins or re-pin on the first load.
- **Memory.** Never fetch a whole pack into the heap. A Range covers one cell's sections only. Keep `ParseBudget` as is.
- **Licence drift.** If SR16 moves to CC BY 4.0 (other NIBIO sets did), the credit text changes. Re-check the Geonorge
  metadata at every bake and store it in `manifest.sources`.
- **Bake load on NIBIO.** One Norway-wide pass of ≈7 000 GetMap requests: throttle to 2 in flight, or use the raster
  download.

## 7. Publishing flow change

- `bake/publish_data.sh`:
  - Zip the new groups (`cover`, later `pack`, `index.bin`, `manifest.bin`, `dict/*.gtsd`).
  - Print the zip size and refuse above 0.95 GB.
  - Release notes list **every** source with its licence: NVDB (NLOD), OSM (ODbL), Kartverket DTM 10 (CC BY 4.0),
    NIBIO SR16 (NLOD), NVE glaciers (NLOD), wildlife areas Landbruksdirektoratet / Miljødirektoratet (NLOD), and
    stedsnavn (CC BY 4.0) if the gazetteer is added.
- If a second Pages repo hosts `cover/` (and later `dem/`):
  - A `publish_data.sh --shard cover` uploads to that repo's release `data-bundle` and dispatches its `pages.yml`.
  - The manifest names the shard base URL per group (`"base": "https://fliptmoan.github.io/norwayralley-data/"`).
  - `BundleSource` resolves group URLs from it.
- ship-grand-tour skill: add "probe `/data/manifest.json` (or `manifest.bin`) and one `cover/` cell on the live site;
  check that the LOG SOURCES chip shows no `wms.nibio.no` at the Oslo start".
- Credits rule (memory credit-data-sources): README "Data sources" + "Credits" + the start-screen line in `Hud.uxml` + the
  `bake_global.py` attribution, in the **same change** as the bake step.

## Review — steps 1–3 (2026-12-17, approved by the owner the same day)

Nothing was written to `~/rally-bake/data` and no data release was published: the bake and reader changes ship with the next data
publish. Test bundle: `~/rally-bake/work/datadelivery-data` (the live bundle's files, `nvdb/` re-joined with the new 162 layer,
`--tables-only` tables and `manifest.bin`). Game measurements: a web build of HEAD + these hunks only (clone `~/rally-bake/work/datadelivery`).

**SR16 size (Phase 0).** 50 cells (35 random land cells, seed 20261217, + 15 picked: forest, mountain, town, coast). 100 WMS
GetMaps at 512² (16 m), 32 m by taking every second pixel, classified with `Sr16Colours`' rules, 1 byte/px (species << 4 | crown
step), raw deflate. All 100 answered 200.

| | mean / cell | all 6 471 land cells | 90 % interval |
|---|---|---|---|
| 16 m | 37 KiB | **247 MB** | 188–307 MB |
| 32 m | 11 KiB | **71 MB** | 55–89 MB |

A left-neighbour predictor makes it ~15 % larger. Fully forested cell ≈ 100 KiB (16 m) / 28 KiB (32 m); mountain 6 KiB; 11 % of
land cells have no forest pixel. Against Pages (~0.75 GB of 1 GB used): 16 m takes all the room left and the upper end goes over;
32 m fits (≈ 0.82–0.84 GB). Not built further (a DOM canopy layer is being tested as a replacement). Scripts and per-cell results:
scratchpad `sr16probe/`.

**Pages probe (Phase 0).** Two commits on `main` (add / remove `legacy-js/public/probe/`; the Pages environment deploys `main`
only), 1 MiB files (768 KB compressible + 256 KB random), probed with `Accept-Encoding: gzip, br` and `Range: bytes=800000-800099`:

| extension | content-type | gzipped | Range with Accept-Encoding | raw bytes |
|---|---|---|---|---|
| .bin, .pbf, .dat, .gtnd | application/octet-stream | yes (453 115 B) | 416 (range applies to the gzip body) | no |
| **.zip** | application/x-zip-compressed | **no** | **206, exact** | **yes** |
| **.unityweb** | application/vnd.unity | **no** | **206, exact** | **yes** |

A browser cannot drop `Accept-Encoding`, so region packs (option C) need `.zip` or `.unityweb`. Both carry
`access-control-allow-origin: *` and `max-age=600`. The probe files are gone (404).

**Speed-camera directions (Phase 1).** `bake_nvdb.py` stores `extra["rally:travel"]` on 162: 452 of 465 boxes (the other 13 have
no control direction, which the game skips too). That took 449 vegnett lookups, 0 failures, ~4.5 min, kept in `~/rally-bake/raw/nvdb-meter/`.
Only the nvdb162 layer changed (177 of 5 042 cells); the dictionaries are byte-identical. An EditMode test checks 20 real boxes: the
game's MeterUrl and TravelOf on the bake's answer give the stored direction. Oslo cold `&bench`, live site → test build and bundle:
**vegnett requests 30 → 0** (all NVDB API requests 68 → 0 in that run), with the same speed-camera boxes per tile. 823 is unchanged:
its line already runs in the controlled direction.

**Binary tables and manifest (Phase 2).** `dict/{nvdb,osm,roads,global}.gtsd` and `manifest.bin` (format in `bake/gtnd.py`).

- **Formats.** Values are text ending in a 0 byte. A first layout (length prefixes, float64) was 13 % larger than the JSON gzipped
  (lessons). The manifest bitsets are over the union of every cell key.
- **Fallback.** A bundle without `manifest.bin` costs one 404, then the JSON as before. Old builds ignore `dicts` and keep reading
  the JSON files, which stay.
- **verify_bundle** on the test bundle passes every new check:
  - 38 dictionaries in 4 tables, equal values and types;
  - `manifest.bin` equals `manifest.json`;
  - 452/452 boxes carry `rally:travel`.

  It still shows 3 FAILs from the live bundle itself (one roadx-only road cell `93_941`, a dem pit, 16 dem seams at 115/116_95x).
- **C# check.** The C# decoders, run over the whole test bundle (a .NET harness on the compiled Rally.Geo), match all 197 669
  values, the covered list and every group.

| Oslo start (iPhone UA, 414×896, test build, same bundle, A = JSON layout / B = binary) | A | B |
|---|---|---|
| bundle requests until ~120 s | 81 (incl. the manifest.bin 404) | **62** |
| dictionary + manifest requests | 22 + 1 (+404) | **4 + 1** |
| dictionary bytes (body) | 1.90 MB | 0.88 MB |
| manifest bytes (body) | 280 KB | **4.4 KB** |
| on the Pages wire (gzip) | dicts 713 KB + manifest 69 KB (live run) | dicts ≈ 876 KB + manifest ≈ 4.4 KB (≈ +100 KB) |
| managed heap after a full GC at ~120 s (2 runs each) | 521, 512 MB | 531, 606 MB |
| mono reserved / wasm heap peak | 778 / 1282, 810 / 1314 MB | 788 / 1292, 826 / 1310 MB |

- **Bytes.** The wire bytes go up about 100 KB because one table per group also brings the dictionaries the start does not use
  (210 KB of nvdb types). Splitting nvdb into the 16 types the Oslo start reads and the rest would give 276 KB + 211 KB, so the start
  would be ≈ 665 KB against 713 KB today. Not done: the split would follow one start's use.
- **Heap.** No change shows in the game. Same tiles, regions and meshes in all four runs, yet B1 and B2 differ by 75 MB (Boehm,
  conservative GC), so a −10 MB target cannot be seen this way.
- **Direct measure** (.NET 8, the 22 start dictionaries):

  | | JSON | tables |
  |---|---|---|
  | live, nothing decoded | 7.6 MB | 2.3 MB (all 4 tables) |
  | live, every value of the 22 decoded (worst case, 64-bit) | 7.6 MB | 9.9 MB |
  | allocated while loading | 29.2 MB | 3.2 MB |
  | manifest parse, allocated | 5.9 MB | 1.4 MB |

  So the win is transient garbage at the start (−30 MB allocated), not live size.
- **Tests.** EditMode 1 380 / 1 380 passed in the clone (new: BinaryTablesHoldTheJsonDictionaries,
  BinaryManifestAndTablesAnswerLikeTheJson, BakedTravelEqualsTheLiveLookup, ABakedLookupWithoutDirectionIsNotAskedAgain).
  `python3 -I bake/gtnd.py` round-trips the formats. No console errors in any run.

**Still open:** the baseline for Hemsedal and Geiranger; hosting SR16 (owner); the nvdb table split (owner's call, above); the next data
publish (the coordinator: run `bake_nvdb.py` (162 only is enough: `--types 162` with the full pieces folder, then the join) and
`bake_global.py`, then `verify_bundle.py`).
