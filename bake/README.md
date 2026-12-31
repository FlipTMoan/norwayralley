# Bundled map data (GTND)

_Updated 2026-12-23 (slimming: `slim_bundle.py`)._ Norway's NVDB and OSM data, downloaded once, packed per 8 km cell and served next to the games
on GitHub Pages, so the Unity game needs the slow public services only where the bundle has nothing. The JS game stays lightweight
and asks the live services directly.
Plan and measurements: [tasks/plan_20261208_bundled_data.md](../tasks/plan_20261208_bundled_data.md).

**The site stays under 1 GB** (owner 2026-12-22, and GitHub Pages' limit): `bake/site_size.sh` adds up map data, game (twice: the previous
build's files stay one publish) and the JS game; `publish_data.sh` and `publish-web.sh` stop before uploading when it is too much, and
`pages.yml` does not deploy a site over the limit. 2026-12-22: 829 MB.

## Making it

| Step | Command | Output |
|---|---|---|
| NVDB, 33 types, politely (2 requests in flight, 1 s pause, back-off, stops on 403/429) | `python3 -I bake/download_nvdb.py` | `~/rally-bake/raw/nvdb/<type>/*.json.gz` |
| OSM extract | `curl -L -C - -o ~/rally-bake/raw/osm/norway-latest.osm.pbf https://download.geofabrik.de/europe/norway/norway-latest.osm.pbf` | 1.4 GB |
| OSM → GeoPackage (2 min) | `OSM_CONFIG_FILE=bake/osmconf.ini ogr2ogr -f GPKG ~/rally-bake/work/osm/norway.gpkg ~/rally-bake/raw/osm/norway-latest.osm.pbf lines multipolygons -gt 200000 -lco SPATIAL_INDEX=NO` | 7.6 GB |
| Terrain DTM 10 (254 sheets, one at a time, 2 s pause) | `python3 -I bake/download_dtm10.py` | `~/rally-bake/raw/dtm10/zip/`, ~20 GB |
| NVDB cells | `python3 -I bake/bake_nvdb.py` | `~/rally-bake/data/nvdb/` |
| NVE glacier outlines (once; see "Glacier outlines" below), then Esri JSON → GeoPackage | `ogr2ogr -f GPKG [-append] -nln bre -a_srs EPSG:25833 -nlt MULTIPOLYGON ~/rally-bake/work/nve-glacier/bre_2018_2019/bre.gpkg ESRIJSON:<page>` per page | `bre.gpkg`, 18 MB, 6 217 glaciers |
| OSM cells (osml's glaciers from NVE) | `python3 -I bake/bake_osm.py --glaciers ~/rally-bake/work/nve-glacier/bre_2018_2019/bre.gpkg` | `~/rally-bake/data/osm/`, `roads/` |
| Terrain cells (after the OSM/NVDB cells: uses the manifest's covered list; GTDM version 2, `--format 1` for the older, 31 % larger version 1; since 2026-12-18 the 10 m pixels are averaged, `-ovr NONE` — the sheets' 20 m overviews made 16 seams of 2–9 m — and holes in DTM 10 over 100 m deep are filled, `fill_pits`) | `python3 -I bake/bake_terrain.py` | `~/rally-bake/data/dem/`, 226 MB |
| Fine ground (2026-12-22, PILOT: Geiranger and central Oslo; needs numba, scipy, pyproj): Kartverket's 1 m model at 2 m for the 256 m tiles near the roads, adaptive (`gtad.py`: within 10 cm up to 25 m from any road, up to 3 m off from 267 m on, more where the landscape needs it), ~1.5 kB a tile. `--plan` prints tiles, MB and hours per group and downloads nothing; polite, resumable, stops at `--max-mb` and on "Overforbruk"; then `bake_global.py --fine-only`. `--wide` (2026-12-23) adds what the game asks for on the 18 tourist routes: 300 m each side for a stage, the tiles by the roads near the car for a free drive; `--main` (2026-12-23) adds the tiles within 100 m of every motorway and trunk road, by road number, in parts of `--max-mb`; with both the tiles already in `--out` stay as they are | `python3 -I bake/bake_fine.py --plan`; `… --pilot --max-mb 40 --out COPY`; `… --wide --max-mb 1150 --out COPY`; `… --main --max-mb 150 --budget-mb 90 --fetch-mb 3200 --out COPY`; `… --self-test` | `fine/` (manifest group `fine`, keys are 2048 m blocks); answers kept in `~/rally-bake/raw/dtm2/` |
| False ground out of the models (2026-12-24; after the terrain cells and the fine ground, and again after either; needs rasterio, shapely; the water areas of the OSM GeoPackage once as `water.gpkg`, command in the script): hills that Kartverket's models have standing in lakes and rivers go down to the water, and `dem/` takes the 1 m model where the two differ by more than 6 m over 60 m or more (new roads, filled pits, quarries). `--plan` lists and counts only. `--data` names the bundle whose `roads/` the fine ground was baked with. Then `bake_terrain.py --far`, `bake_global.py --fine-only` | `python3 -I bake/repair_ground.py --water water.gpkg --out COPY [--data BUNDLE] [--plan]`; `… --self-test` | `dem/`, `fine/` |
| Forest (2026-12-22; needs numba, scipy, pyproj, Pillow): NIBIO SR16 species, crown cover and top height, the 16 m pixels within 100 m of a road a car can use, 32 m squares elsewhere, one crown class per square, the height at every 64 m, range coded (~11 kB a cell). `--plan` prints requests and MB; 1 446 requests of 4 × 4 cells, 304 MB, about an hour, polite, resumable, stops at `--max-mb`, 429 and 403; then `bake_global.py --cover-only` | `python3 -I bake/bake_cover.py --plan`; `… --out COPY`; `… --train`; `… --self-test` | `cover/` (manifest group `cover`), 62 MB; answers kept in `~/rally-bake/raw/sr16/` |
| (experimental, not in the bundle) far-terrain tiles (64 km, 163.84 m, 9 MB) | `… bake_terrain.py --far` | `far/`; see tasks/lab_20261209_landscape.md |
| Lake levels from the terrain too (after the terrain cells; the first OSM bake has DTM 10 only) | `python3 -I bake/bake_osm.py --layers osml,osmw --glaciers …/bre.gpkg` | `~/rally-bake/data/osm/` |
| Glaciers on the far-terrain grid (80 tiles, 420 kB; NVE's outlines, OSM's on Svalbard / Jan Mayen; without `--nve` OSM's everywhere, 82 tiles) | `python3 -I bake/bake_farice.py --nve ~/rally-bake/work/nve-glacier/bre_2018_2019/bre.gpkg` | `farice/` (manifest group `farice`) |
| Reindeer, bear and wolf areas (the downloads below, unpacked into fresh folders `~/rally-bake/work/wildlife/<name>/`; 80 s) | `python3 -I bake/bake_wildlife.py` | `wildlife/areas.gtwa`, 299 kB; 634 kB with the protected areas and the place names (2026-12-21; needs `~/rally-bake/raw/osm/norway-latest.osm.pbf` for the places, 3 min; manifest group `wildlife`) |

| Large bridges (2026-12-24): NVDB 60 / 825 / 640 and the OSM GeoPackage → input files in a work folder (~10 min), then the table (kinds, spans, towers, the road's surveyed heights; 360 decks), no download | `cd WORK && python3 -I …/bake/bridges_input.py`; `python3 -I bake/gen_bridges.py WORK` | `unity/Assets/_Rally/Runtime/Roads/BridgeTable.g.cs` (144 kB); README-world "Large bridges" |
| Piers of ordinary bridges (2026-12-25): NVDB 60 length and longest span, matched to the OSM bridge ways; same work folder, after gen_bridges.py; ~6 min, no download | `python3 -I bake/gen_bridge_piers.py WORK` | `unity/Assets/_Rally/Runtime/Roads/Resources/Bridges/Piers.bytes` (37 kB); README-world "Piers of ordinary bridges" |
| Surveyed roads at tunnel mouths (2026-12-28): NVDB 825 / 640 lines on disk → `Mouths.bytes` (~137 KB); no download. **Make `bake/mouths_left_out.txt` again when the road data, the terrain or the network fit (RoadNetwork, Tunnels) changes:** scan every region with a tunnel without and with the table, `python3 bake/mouths_worse.py BEFORE AFTER bake/mouths_left_out.txt` adds the mouths where a road got worse, `bake/mouths_side.py` those where two roads side by side came apart, bake again, until it adds none | `python3 -I bake/gen_mouth_heights.py` |
| Tunnels without a registered emergency station (2026-12-27): NVDB 67 against the plates 605, 606, 600, U604 of 96, ~1 min, no download | `python3 bake/gen_tube_stations.py DATA` | `unity/Assets/_Rally/Runtime/Geo/Signs/TubeStationTable.g.cs` (117 ids); after every new NVDB bake |
| Coastal express route Bergen–Kirkenes (2026-12-21; after the far tiles): least-cost sea path between the 34 ports over the far heights, 12 s, no download | `python3 -I bake/bake_coastal_route.py` | `unity/Assets/_Rally/Runtime/World/Ships/CoastalRoute.g.cs` (1485 points); tasks/plan_20261221_ships.md |
| Reindeer, bear and wolf areas (the downloads below, unpacked into fresh folders `~/rally-bake/work/wildlife/<name>/`; 80 s) | `python3 -I bake/bake_wildlife.py` | `wildlife/areas.gtwa`, 299 kB (manifest group `wildlife`) |
| OSM sights (2026-12-14): viewpoints, attractions, wind turbines, masts, towers, lighthouses, dams, waterfalls, cliffs, bus stops — nodes first pulled from the .pbf into `~/rally-bake/work-osmfeat/points.gpkg` (ogr2ogr with `bake/poi_where.txt`, 2 min, see the script), then 3 min; 123 056 objects, 2.59 MB | `python3 -I bake/bake_poi.py` | `poi/` (manifest group `poi`, layer `osmf`), `dict/osmf.json` |
| Wind turbines for the skyline (2026-12-27; in the game, not the bundle): all with a height, 12 bytes each | `python3 bake/bake_wind.py ~/rally-bake/raw/osm/norway-latest.osm.pbf unity/Assets/_Rally/Runtime/World/Resources/Sights/WindTurbines.bytes` | 1,430 turbines, 17 kB |
| OSM petrol stations, EV chargers and shops (2026-12-21) — nodes and areas first pulled from the .pbf into two GeoPackages (ogr2ogr, 1.5 min, see the script), then 6 s; 28 447 objects (23 187 shops, 2 363 stations, 2 897 chargers), 1.04 MB | `python3 -I bake/bake_shops.py --points …/points.gpkg --polys …/polys.gpkg`, then `bake_global.py` | `shop/` (manifest group `shop`, layer `shop`), `dict/shop.json` |
| Passenger trains (2026-12-26): the timetable of an ordinary week from Entur's NeTEx zips (in `~/rally-bake/raw/entur-rail-20261226`, not in the repository), one timetable for trains within a minute of each other at every stop; then the tracks its trains use out of the OSM extract (needs pyproj, shapely, scipy, rasterio; prepare `rail.gpkg` and `railp.gpkg` as the script says), with even heights fitted to DTM 10, bridges, tunnels and level crossings. 20 s and 3 min on one core | `python3 -I bake/bake_trains.py --raw … --out …/Timetable.bytes --dump trains.txt`; `python3 bake/bake_rail_lines.py --trains …/Timetable.bytes --lines rail.gpkg --points railp.gpkg --dtm …/dtm10.vrt --roads …/norway.gpkg --out …/Lines.bytes` | `unity/Assets/_Rally/Runtime/World/Resources/Trains/`; formats in the scripts' headers; tasks/plan_20261226_trains.md |
| Torghatten's ground from Kartverket's 1 m DTM (2026-12-18, owner approved): the 640 × 640 m round the hole fetched once from the hoydedata.no WCS (1.6 MB GeoTIFF, checked to be a TIFF), 4 m block means in decimetres (51 KB), read by the game (`World/Torghatten.GroundPatch`) | `python3 -I bake/bake_torghatten_dtm.py --tif ~/rally-bake/raw/torghatten-dtm1/dtm1_364576_7255568_640.tif --out unity/Assets/_Rally/Runtime/World/Resources/Rock/TorghattenGround.bytes` | `unity/Assets/_Rally/Runtime/World/Resources/Rock/TorghattenGround.bytes`; tasks/plan_20261218_torghatten_dtm1.md |
| (TEST only, 2026-12-17, not in the published bundle) building heights and roof shapes from Kartverket's DOM − DTM 1 m (WCS tiles in `~/rally-bake/raw/dom-test/`, 144 MB for central Oslo and Lillehammer): layer `osmh` of the osm cells, ~4.4 B a building, 7 min on 7 processes; tree canopy per 16 m: group `canopy` (`.gtch`) | `python3 -I bake/bake_building_heights.py --jobs 7 --dump buildings.csv` then `python3 -I bake/bake_canopy.py` (both `--out ~/rally-bake/work/dom-test/data`: hard links of `data/`, touched cells / dict / manifest real files) | `~/rally-bake/work/dom-test/data/`; tasks/plan_20261217_building_heights.md |
| (TRIAL, 2026-12-17/18, not in the published bundle) the same heights STREAMED, no tiles first: per 8 km cell the buildings are grouped into small WCS windows (footprint boxes merged while one window costs less than two requests, ≤ 256 m), DOM over the window + DTM over the centroids ± 2 m, measured with `bake_building_heights.measure()` unchanged, window files deleted (a few MB on disk); resumable (sqlite), 1–2 requests in flight, back-off, stops on Kartverket's quota answer ("Overforbruk … (429)", HTTP 200), byte cap. Same results as the tile bake (Lillehammer: 0 of 5 836 differ; `osmh` byte-identical). `plan` estimates windows / requests / pixels offline (Norway: 4.19 M buildings, 0.9 M windows, 1.8 M requests, ~36 GB at cost 10 000) | `python3 -I bake/bake_building_heights_stream.py plan --county Vestfold`; `… run --county Vestfold --db /media/pc/SSD2/dom-stream/out/vestfold.sqlite --raw /media/pc/SSD2/dom-stream/raw --max-mb 2000 --inflight 2 --pause 0.3 --jobs 5`; `… stats|export|write --db …` (write: `--out` a test bundle, never inside `--data`; on another disk a delta of the touched osm cells, dict/osmh.json, manifest.json); `--selftest`; counties from the OSM .pbf: `ogr2ogr -f GeoJSON -t_srs EPSG:25833 …/counties.geojson norway-latest.osm.pbf multipolygons -where "boundary='administrative' AND admin_level='4'" -select name` | `/media/pc/SSD2/dom-stream/`; tasks/plan_20261217_building_heights.md §7 |
| (2026-12-22) house heights and roofs in the towns, at the airports, along the tourist routes and the main roads: Kartverket's surface model at 2 m for the windows `bake_fine.py` has the ground of (~2 GB, `raw/dom2/`), measured per house with `bake_building_heights.measure()` | `python3 -I bake/fetch_surface.py --data <bundle> --max-mb 4000`, `python3 -I bake/bake_houses.py --out <bundle copy>`, then `bake_global.py --houses-only --out <bundle copy>` | layer `osmh` of `osm/`, `dict/osmh.json` |
| (2026-12-20, in the published bundle) building types from Kartverket's Matrikkelen – Bygningspunkt (CC BY 4.0, Geonorge FGDB `Basisdata_0000_Norge_25833_MatrikkelenBygning_FGDB.zip`, 590 MB, in `~/rally-bake/raw/matrikkel/`; a county file for trials, e.g. Oslo 25.7 MB) joined to OSM by `ref:bygningsnr` → layer `osmt` (type code, næringsgruppe, units bucket, SEFRAK / listed; ~1.4 B a building; Norway 3.75 M buildings, +6.4 MB) | `python3 -I bake/bake_building_types.py --gdb <.gdb> --data <bundle> --out <new bundle>` (hard links of the bundle, touched cells, dict and manifest real; Norway 4.7 min), then `python3 -I bake/bake_global.py --tables-only --out <new bundle>` (dict tables and manifest.bin) | the new bundle; publish with `bake/publish_data.sh <new bundle>`; tasks/plan_20261219_buildings.md D3 |
| Global file, manifest | `python3 -I bake/bake_global.py` | `~/rally-bake/data/global/`, `manifest.json`, `manifest.bin`, `dict/*.gtsd` |
| (in the game, not the bundle; 2026-12-27) where roads cross the land border, for the closed booms: the counties' outline from the extract (ogr2ogr, 6 min, see the script) and the bundle's roads, 45 s, no download | `python3 -I bake/make_border_crossings.py --border admin4.geojson` | `unity/Assets/_Rally/Runtime/Roads/Resources/Border/Crossings.txt` (9 KB) |
| (not in the bundle) CHOOSE ROUTE map mask: mainland land, fjords and sea out to the economic zone, from the OSM extract's counties and `border_type=eez` ways (2.5 min) | `python3 -I bake/make_norway_mask.py` | `unity/Assets/WebGLTemplates/Rally/norway-outline.json`, 13 KB (needs a Unity build to ship) |
| (not in the bundle; 2026-12-24) the National Tourist Routes of CHOOSE ROUTE: list, stages between the ferries and driving lines both ways, from `raw/nvdb/777` and `770` and the public OSRM server (10 min the first time, answers kept in `raw/tourist-osrm/`) | `python3 -I bake/make_tourist_routes.py` |
| (check only) the starts of the sights and the road to each: OSRM and the bundle's roads | `python3 bake/check_sights.py` |
| **Small roads' surface, after slimming** (2026-12-26; needs numpy, numba, pandas, scipy, scikit-learn, shapely, pyproj): marks the small roads without a surface tag that are gravel in `roads/`, +0.5 MB. `bake_dead_ends.py` holds the road graph and the short dead ends | `cp -al <bundle> <copy>`, `python3 bake/bake_surfaces.py --out <copy> --work <dir>` (what the dir holds: the script's head); hit rates only: `--check` | the copy's `roads/`, `dict/`, manifests (10 min) |
| **Slimming, last of all** (2026-12-23; needs numpy, pyproj; libdeflate optional): osm, nvdb and roads 459 → 359 MB, nothing the game reads lost; see "Slimming" below | `python3 -I bake/slim_bundle.py --out <bundle copy> [--jobs 2]`, then `python3 -I bake/verify_slim.py --before <bundle> --after <copy>` and `bake/verify_bundle.py --data <copy>` | the copy's `osm/`, `nvdb/`, `roads/`, `dict/`, manifests (4 min on 2 processes) |
| Publish | `bake/publish_data.sh` | GitHub release `data-bundle` → Pages `/data/` |

Downloaded files are untrusted: the scripts are run with `python3 -I` and keep raw data in `~/rally-bake/raw`.

## Layout (Unity reads `../data/` next to its build; the raw downloads and the baked data stay on this machine in `~/rally-bake/`)

```
manifest.json           {"format": 2, "cell": 8192, "built": "2026-12-08T…Z", "sources": {...},
                         "stamps": {"nvdb": "6be29fee99a0", "dem": …},   (content hash per folder: the games cache a file
                                    keyed with its folder's stamp, so a re-bake of one part is downloaded again, the rest not)
                         "groups": {"nvdb": {"layers": ["nvdb96", …], "cells": ["30_811", …]}, "osm": {…}, "roads": {…}},
                         "covered": ["30_811", …],   (every cell within 12 km of Norway's outline, land or sea)
                         "attribution": "…"}
                        "dicts": {"version": 1, "tables": {"nvdb": ["nvdb96", …], "osm": […], "roads": […], "global": […]}}
                                    (2026-12-17: which binary table holds each dictionary)
manifest.bin            (2026-12-17) the same manifest in binary, "covered" and the cell lists as bitsets over one key list (format
                        in gtnd.py; 4.4 KB against 280 KB, 73 KB gzipped); newer Unity builds read it first and fall back to
                        manifest.json (kept for older builds)
dict/<layer>.json       the layer's common property values for all of Norway: {key: [value, …]}
dict/<table>.gtsd       (2026-12-17) the same dictionaries, one binary table per group (gtnd.encode_table, values decoded on first
                        use by the game): one request per group instead of one per layer; the JSON files stay for older builds.
                        `bake_global.py` writes them with the manifest; `bake_global.py --tables-only` for an existing bundle
nvdb/<i>_<j>.gtnd       layers nvdb<type> (one per NVDB type present in the cell)
osm/<i>_<j>.gtnd        layers osmb (buildings), osml (land cover), osmw (waterways, water relations), osmp (power lines; barrier=fence ways since 2026-12-12),
                        osms (2026-12-17, next bake: outdoor sports areas and floodlight masts, "Sports areas" below)
                        osml's natural=glacier: NVE's 2018-19 outlines (bake_osm.py --glaciers; "Glacier outlines" below)
                        water wider than 2048 m (osml ways, osmw relations) carries "rally:level" (its surface, metres);
                        a water relation with >= 50 km of shore is cut per cell and through its islands (see below)
roads/<i>_<j>.gtnd      layer roads (OSM drivable roads); layer roadx (2026-12-11, tasks/road_types_20261211.md): pedestrian
                        streets and busways, railway=tram lines, car parks (amenity=parking) and pedestrian squares (highway=
                        pedestrian areas) as polygons / multipolygon relations, not under ground or on roofs. A layer of its own
                        so older game builds never see them; the Unity game reads roadx only where the manifest lists it.
                        Tags not in the GeoPackage columns (psv, bus, motor_vehicle, railway, parking, …) come from other_tags.
                        A trial bake goes to its own folders: --layers roads,roadx --work ~/rally-bake/work-roadtypes
                        --out ~/rally-bake/data-roadtypes (join skips the layers a work folder has no pieces for)
poi/<i>_<j>.gtnd        layer osmf (2026-12-14, bake_poi.py): OSM sights as points / lines with "rally:kind" (viewpoint, attraction, turbine,
                        mast, tower, lighthouse, dam, waterfall + "rally:dir", cliff, bus_stop + "rally:shelter"); a group of its own so the
                        osm cells and their stamp stay as they are; the Unity game reads it where the manifest lists it
shop/<i>_<j>.gtnd       layer shop (2026-12-21, bake_shops.py): OSM petrol stations (point, or the forecourt / shop building outline with
                        "rally:building"), EV chargers and shops (a point inside the shop's building) with "rally:kind" (fuel, charging,
                        shop) and name, shop, brand, opening_hours, fuel:*; a group of its own as poi (World/Shops reads it)
dem/<i>_<j>.gtdm        coarse terrain: 401 x 401 heights 20.48 m apart, 1 m steps (format in bake_terrain.py): GTDM version 2
                        (per-cell least-squares predictor, zig-zag varints, deflate) since 2026-12-09; the Unity game also
                        reads version 1 (planar predictor, int16), so cells cached from an older bundle still decode;
                        no file for open sea (height 0); the Unity game's 1 m tiles along the route still come from the WCS
wildlife/areas.gtwa     (2026-12-11) reindeer herding areas, the five seasonal pastures, wild reindeer areas, bear management areas
                        (+ a 30 km roaming fringe), the wolf zone and (2026-12-21) the protected areas by class (layer
                        "protected", tag S/W/N/F/R/L, one piece list per area) and the place names for the status line (layers
                        "places": towns, villages, cities; "districts": city districts, suburbs; OSM) as lat/lon polygon
                        pieces, each piece's name in the header names.<layer> / names.<layer>_piece (format in bake_wildlife.py);
                        manifest group "wildlife" with the one key "areas"; read whole by the Unity game (Actors/WildlifeMap)
global/global.gtnd      layers nvdb777 (tourist routes), nvdb770 (ferry connections), nvdb343 (place names), read whole;
                        777 and 770 are not in the cells (long lines would be copied into every cell they cross)
```

Cell (i, j) covers EPSG:25833 E ∈ [8192 i, 8192 (i+1)), N ∈ [8192 j, 8192 (j+1)). An object is in every cell its
bounding box touches and is not cut, so readers drop duplicates by (layer, element type, id). The one exception: a
`natural=water` relation with 50 km of shore or more (Mjøsa, Femunden, Jonsvatnet; 255 in Norway, left out by the live
Overpass query's `(if:length()<50000)`) is simplified (1 m), cut exactly at the cell edges and then by vertical lines
through its islands into hole-free pieces (`bake_osm.huge_pieces`); each piece is a relation in its own cell only, with the
lake's tags and id `-(relation id · 65536 + k)`, so neighbouring pieces meet edge to edge and none is dropped as a duplicate.
`rally:level` is the 20th percentile of the terrain sampled ~150 times 30 m inside the shore, the higher of DTM 10
(`gdallocationinfo` on `work/dem/dtm10.vrt`) and the bundle's 1 m-step terrain (`data/dem/`, so run after `bake_terrain.py`);
the Unity game adds its 0.25 m lake lift and draws the lake in every tile at that level. Flowing water (`water=river`,
`stream`, `canal`, `rapids`) whose samples spread more than 2 m (10th to 90th percentile) gets `rally:sloped: yes` and no
level: it runs downhill, and the game draws its centre line instead (2002 of the 4932 water areas wider than 2048 m in Norway, 2026-12-09). `--layers osml,osmw` bakes only
those layers again (the other layers' pieces in `work/pieces-osm` are joined unchanged).
A cell in `covered` or in any group is covered: a group without it answers empty there (open sea, a mountain without
roads). Only a cell outside all of them (abroad) sends the ask to the live service.

## Slimming (2026-12-23)

GitHub Pages holds 1 GB and the site had grown to 944 MB. `slim_bundle.py` rewrites a finished bundle's `osm/`, `nvdb/` and `roads/` without
what no code reads. The format stays GTND version 2: today's game and the build before it (679ba13) read the result as it is.

```bash
cp -al ~/rally-bake/work/rel5-data ~/rally-bake/work/slim-data        # hard links: the script never writes through one
python3 -I bake/slim_bundle.py --out ~/rally-bake/work/slim-data
python3 -I bake/verify_slim.py --before ~/rally-bake/work/rel5-data --after ~/rally-bake/work/slim-data
taskset -c 0,1 python3 -I bake/verify_bundle.py --data ~/rally-bake/work/slim-data
```

Run it after every other step (`bake_houses.py` too) and on a copy; running it again changes nothing. A full bake (`bake_nvdb.py`,
`bake_osm.py`, `bake_global.py` without an option) brings everything back: slim the new bundle again.

| Group | Before | After | |
|---|---|---|---|
| `osm/` | 262.7 MB, 6 999 cells | 234.4 MB, 6 998 | |
| `nvdb/` | 131.5 MB, 5 042 cells | 62.9 MB, 4 726 | 316 cells held nothing but unread types or a line's bounding box |
| `roads/` | 65.2 MB, 5 067 cells | 61.8 MB, 5 067 | sorted and packed better only |
| `dict/` | 4.0 MB | 3.2 MB | |
| whole bundle | 835.0 MB | 733.7 MB | |

- **Left out: NVDB types no code asks for** (`DROPPED_TYPES`): 25 shelters, 48 sidewalks, 60 bridges, 64 ferry quays, 99 / 519 markings, 343 place
  names per cell (they stay in `global/`), 581 tunnels, 639 / 640 / 825 curvature and gradient. 47 lay-bys, 103 speed bumps and 174
  crossings are unread too but stay for the traffic plan. The downloads stay in `raw/nvdb/`; a type that gets a reader is taken off the list.
- **Left out: what the parsers skip**: the names of lakes and rivers, wetland kinds, inner rings (the game draws outer rings only), relations and
  location values without a reader, widths and surfaces the parser answers null for. Adding a reader for one of them: `DROPPED_TAGS`,
  `RELATIONS`, `filter_nvdb`.
- **Cut at the cell edges: waterways, speed limits (105), surfaces (241)**, stored whole in every cell they touch until now. A cut is a point
  on the edge that both pieces hold; no cut within 3 m of a line's end. Their ids are now numbers from 2^43 on, not OSM's or NVDB's: the
  game takes no id of these three (`Waterway` has none, `ParseSpeedLimit` and `ParseRoadSurface` drop it).
- **Lines of several parts taken apart** (105, 241, 838, 583, 291): the game reads an NVDB line only as LINESTRING, so 10 434 speed limits, 6 017
  surfaces and about 1 500 widths were missing. Not 241 on foot and cycle paths (a road would take the path's surface), and not
  the 852 lit stretches (86): `LightPlacement` does not keep the posts of two lines apart, and 4 % of theirs would stand within 15 m of another.
- **`landuse=reservoir` or `basin` on `natural=water`** is dropped (17 lakes and ponds): the game takes `landuse` first and drew no water.
- **Buildings keep every id, tag and ring.** `osmh` (heights) and `osmt` (types) are keyed by osmb's ids and pass through byte for byte.
- A cell with nothing left has no file; it stays on the manifest's `covered` list, so the game answers it empty and asks no live service. The
  manifest's `"slim"` says what was done, so that `verify_bundle.py` does not look for the renumbered objects by id; `verify_slim.py` compares
  those with the bundle before, in at least 1 000 cells with all of Oslo, Bergen, Trondheim, Stavanger and Tromsø (16 min on 2 processes; all checks passed 2026-12-23).
- libdeflate (level 12) packs the same deflate format 2 % smaller; without the library zlib is used and the script says so.

## Glacier outlines (NVE, 2026-12-12)

Owner 2026-12-12: use NVE's official glacier data. `bake_osm.py --glaciers` puts NVE's outlines into layer osml as
`natural=glacier` relations (tags `natural`, `type=multipolygon`, `name` from `brenavn` / `hovedbrenavn`; id
`1 000 000 000 + objectid`, cut per cell and through the nunataks into pieces with ids `-(id · 65536 + k)` as
`huge_pieces` does), and leaves out OSM's `natural=glacier` except on Svalbard and Jan Mayen (north of 71.5° N or west
of 4° E; NVE maps the mainland only). Same layer, same tags as before, so every game build reads them unchanged
(no new layer, no manifest group); `bake_farice.py --nve` fills `farice/` from the same outlines.
Why: the OSM glaciers are mostly the older N50 outlines — 2 598 km² on the mainland against NVE's 2 329 km² mapped
2018–19 (OSM-only 382 km², mostly retreated tongues and margins; NVE-only 113 km²; 3 002 of NVE's 6 217 glaciers, 69 km², meet no OSM glacier at all).
Per area (OSM / NVE / both, km²): Jostedalsbreen 609 / 575 / 566, Folgefonna 160 / 159 / 156, Svartisen 297 / 274 / 273,
Hardangerjøkulen 69 / 62 / 62, Jotunheimen 175 / 159 / 154, Lyngen 77 / 74 / 69 (tasks/plan_20261212_nveglacier.md).

| | |
|---|---|
| Dataset | "Breer i Norge" (NVE), Geonorge uuid ef3e36ad-6914-432e-a0e0-4ff8e091a423; the 2018–19 Sentinel-2 inventory (Andreassen et al. 2022, J. Glaciol., doi 10.1017/jog.2022.20), `produktid` 2018_2019 |
| Licence | **NLOD** (Norsk lisens for offentlige data, data.norge.no/nlod/no/1.0), as the Geonorge record states; NVE asks for "kilde: NVE" |
| Attribution | "Glaciers: NVE (Norges vassdrags- og energidirektorat), glacier inventory 2018–19, NLOD." (manifest `attribution`, `publish_data.sh` notes) |
| Taken from | NVE's map service named in the Geonorge record, layer 15 "Bre" (glaciers joined across ice divides; layer 9 "Breflate" has the 6 743 units): `https://kart.nve.no/enterprise/rest/services/Bre2/MapServer/15/query?where=1%3D1&outFields=*&returnGeometry=true&outSR=25833&orderByFields=objectid&resultOffset=N&resultRecordCount=2000&f=json`, N = 0, 2000, 4000, 6000 (2026-12-12 ~10:31 UTC, generic User-Agent, no account) |
| Files | `~/rally-bake/raw/nve-glacier/bre2_15_{0,2000,4000,6000}.esrijson`, 36 064 554 bytes together, 6 217 glaciers, 2 328.6 km²; sha256 (first 16) bccf2e7dfa824ee6, 048a8200cd963a79, 9de7a7963c2d55ca, 03c127b2bc4df184 (full in `SHA256SUMS`) |

Not used: the zip in Nasjonalt Vitenarkiv (doi 10.58059/vh1m-h762, `GlacierAreaOutline_NO_2018_2019_N.zip`, 8.1 MB) is
licensed **CC BY-NC-SA 4.0**, not an open licence for the bundle; NVE's own download service (nedlasting.nve.no/gis, NLOD)
sends its files to an e-mail address.

## Wildlife area downloads (2026-12-11)

Owner: "Yes download the official distribution data". Found in the Geonorge catalogue (kartkatalog.geonorge.no) and fetched
anonymously (no e-mail, no account, generic User-Agent) on 2026-12-11 ~18:35 UTC, each into its own new folder under
`~/rally-bake/raw/wildlife/`. The Landbruksdirektoratet files come from the Geonorge download API at NIBIO
(`POST https://kart8.nibio.no/api/v2/order` with an empty e-mail, area 0000 "Hele landet", EPSG:25833, format shp, answered
at once with these static files); the wild reindeer file from Miljødirektoratet's Geonorge download API
(`POST https://geoapi.p.aks.miljodirektoratet.no/geonorge/order`, area 0000, EPSG:4326 GeoJSON: the GPKG link it gave was
404); the carnivore areas from the download link on Miljødirektoratet's dataset page (kartkatalog.miljodirektoratet.no,
Datasetid=1000).

| Dataset (owner, Geonorge uuid) | URL | File, bytes, sha256 (first 16) | Licence |
|---|---|---|---|
| Reindrift – Reinbeiteområde (Landbruksdirektoratet, d02dc4bd-77d5-4b3b-a316-5a488b6fe811) | `https://kart8.nibio.no/uttak_Download/reindrift/0000_25833_reindrift-reinbeiteomrade_shp.zip` | 6 491 536, 39c3e3a8dfbf1ea3 | NLOD 1.0 |
| Reindrift – Reinbeitedistrikt (6bfec384-92cf-44d3-863b-0187afa06658) — downloaded, not baked (districts add nothing to the rates) | `…/reindrift/0000_25833_reindrift-reinbeitedistrikt_shp.zip` | 7 325 927, 851e98cad344859b | NLOD 1.0 |
| Reindrift – Årstidsbeite – Vårbeite (fa02a652-cd6d-4828-9fb5-7bd4515aa6d0) | `…/reindrift/0000_25833_reindrift-varbeite_shp.zip` | 6 121 560, 3fec1c066a96f207 | NLOD 1.0 |
| Reindrift – Årstidsbeite – Sommerbeite (d5d1e2d4-7dc0-47ce-8776-ff64b07d788e) | `…/reindrift/0000_25833_reindrift-sommerbeite_shp.zip` | 5 576 175, f3e94c3bfddca928 | NLOD 1.0 |
| Reindrift – Årstidsbeite – Høstbeite (6383f5a8-3a4d-48fc-8c67-f1eeec24fd8b) | `…/reindrift/0000_25833_reindrift-hostbeite_shp.zip` | 4 220 010, 894ea598c53128fa | NLOD 1.0 |
| Reindrift – Årstidsbeite – Høstvinterbeite (85a4c5e3-25ab-427c-b664-bbac2d0c9e79) | `…/reindrift/0000_25833_reindrift-hostvinterbeite_shp.zip` | 3 659 681, b0de342800217da6 | NLOD 1.0 |
| Reindrift – Årstidsbeite – Vinterbeite (63f655ef-f625-43cf-a512-bb8164bf53a4) | `…/reindrift/0000_25833_reindrift-vinterbeite_shp.zip` | 10 248 675, 96503129ad76b483 | NLOD 1.0 |
| Villreinområder (Miljødirektoratet, fc59e9a4-59df-4eb3-978a-1c173b84bf4e) | `https://pgisnedlasting.blob.core.windows.net/data/nedlasting/villrein/GEOJSON/4326/villrein_0000_norge_4326_GEOJSON.zip` | 5 119 383, 98a6bc676e30a5e0 | NLOD 2.0, "Miljødirektoratet" as the source |
| Naturvernområder (Miljødirektoratet, Naturbase; 2026-12-21): national parks, nature reserves, landscape protection areas, wildlife sanctuaries — fetched generalised from the ArcGIS REST service (CORS `*`) in two pages of 2 000 into `~/rally-bake/raw/wildlife/vern/` and copied to `~/rally-bake/work/wildlife/vern/` (the full GeoJSON download is 64 MB and not needed) | `https://kart.miljodirektoratet.no/arcgis/rest/services/vern/MapServer/0/query?where=1%3D1&outFields=naturvernId,navn,verneform,verneplan&returnGeometry=true&maxAllowableOffset=50&geometryPrecision=0&outSR=25833&resultOffset={0,2000}&resultRecordCount=2000&orderByFields=OBJECTID&f=json` | vern_0.json 1 433 074, de29d77557777d46; vern_2000.json 1 025 065, c84869e222889105 (3 550 areas) | NLOD 2.0 |
| Forvaltningsområder for rovdyr (Miljødirektoratet, 800b3274-7c07-41d8-956b-313d253ea564): bjorn_, ulv_, jerv_, gaupe_forvaltningsomrade | `https://kart.miljodirektoratet.no/geoserver/forvaltningsomrader_rovdyr/ows?service=WFS&version=1.0.0&request=GetFeature&typeName=gaupe_forvaltningsomrade,bjorn_forvaltningsomrade,jerv_forvaltningsomrade,ulv_forvaltningsomrade&outputformat=SHAPE-ZIP&format_options=filename:rovdyr_forvaltningsomrader.zip` | rovdyr_forvaltningsomrader.zip, 3 814 982, b25bacb242b228ee | NLOD 1.0 |

Not downloaded: **Rovbase** observations (Miljødirektoratet, rovbase.no). Its Geonorge entry (c13efe1e-…) is a web
application ("Åpne data", no licence named, distribution "Webside" only); the public app offers no export and names no
licence for redistribution, and its records mix Norwegian and Swedish data. Not used (brief: only openly licensed,
non-sensitive data). No separate "rovviltregioner" (the eight regions) dataset is on Geonorge; the region number is an
attribute of the bear areas (kept as the piece tag).

## Cell format

See the docstring of [gtnd.py](gtnd.py) (the reference writer and reader). Summary: `GTND`, u16 version 2, u16 layer
count, per layer name / raw length / packed length, then per layer one deflate-raw block. A layer is ten sections
(uvarint length each): header JSON, ids, geometry types, parts, x, y, z, property columns, relations, extra JSON.
Coordinates are delta zigzag varints of `(value − origin) / q`; rings come without their closing point.

## What the readers answer

The games keep their parsers: the reader turns a cell back into the live service's answer for the asked bounds
(every object whose bounding box meets the bounds, each id once).

**NVDB** (`vegobjekter/<type>?kartutsnitt=…`): `{"objekter": [...], "metadata": {"returnert": n, "sidestørrelse": n}}`,
no `neste`. Each object:

```json
{"id": 84137753,
 "geometri": {"wkt": "POINT Z (246864.5 6643716.5 12.3)"},
 "egenskaper": [{"id": 5530, "verdi": "715.2 - …"}, …],          // property keys without "_", as numbers
 "lokasjon": {"stedfestinger": [{"sideposisjon": "H", "retning": "MED"}],      // from "_side", "_dir" when present
              "vegsystemreferanser": [{"strekning": {"trafikantgruppe": "K", "adskilte_løp": "Nei"}}]},  // "_tg", "_al"
 "relasjoner": {"foreldre": [{"type": {"id": 823}, "vegobjekter": [1027851480]}], "barn": [...]}}
```

`extra.lokasjon` (speed cameras 162, sections 823) replaces the synthesized `lokasjon`. `extra["rally:travel"]` (162, 2026-12-17,
next bake): the unit [dE, dN] of the traffic the box watches, or [] when NVDB's road net gives no direction; `bake_nvdb.py` asks
NVDB's `vegnett/api/v4/veg` once per box (as the Unity game did at every start, ~30 requests at Oslo) and keeps the answers in
`~/rally-bake/raw/nvdb-meter/` (452 boxes, 2026-12-17); the object carries it as `"rally:travel"` and the game skips its live lookup. WKT: `POINT Z`, `LINESTRING Z`,
`MULTILINESTRING Z`, `POLYGON Z` (outer then holes), `MULTIPOLYGON Z` (a polygon starts at each outer ring); heights
as stored (NVDB uses −999999 for unknown).

**Overpass** (Unity `OverpassQuery.Build` → layers osmb, osml, osmw, osmp; `BuildRoads` → roads; the JS game's chunk
query → osmb, osml, the waterways of osmw (no relations) and the roads of its own classes):

```json
{"type": "way", "id": 2494528, "bounds": {"minlat": …, "minlon": …, "maxlat": …, "maxlon": …},
 "geometry": [{"lat": 58.8286936, "lon": 5.7164736}, …], "tags": {"highway": "primary", …}}
{"type": "relation", "id": 17085159, "bounds": {…}, "tags": {"natural": "water", "type": "multipolygon"},
 "members": [{"type": "way", "ref": 0, "role": "outer", "geometry": [...]}, {"type": "way", "ref": 0, "role": "inner", …}]}
```

gtype 5 (relation) gives `relation`, every other gtype a `way`. Coordinates in degrees, quantum 4e-6.

Fences (2026-12-12, `tasks/plan_20261212_shores.md`): `bake_osm.py` puts `barrier=fence` lines (from `other_tags`; 36 812 ways
in the 2026-12 extract, many of them garden fences) into layer `osmp` with the one tag `barrier`. The live Overpass query does
not ask for them (no cache version bump), so only the bundle has them; game builds before 2026-12-12 skip them (no `power`,
no `landuse`). **Not baked yet**: re-bake with `python3 -I bake/bake_osm.py --layers osmp` (joins the other layers' pieces as
they are) and publish the data to reach the game.

Sports areas (2026-12-17, `tasks/plan_20261217_sports_areas.md`): `bake_osm.py` layer `osms` (`bake_sports`) holds
`leisure=pitch | track | stadium | ice_rink` polygons and multipolygon relations (holes kept: a track's infield), areas tagged only
`sport=skating | ice_skating | ice_hockey | bandy | speed_skating`, never buildings, indoor, covered or layer ≠ 0; closed athletics /
running `leisure=track` lines (tag `area=no`); and, with `--sport-points`, mapped floodlight masts (`tower:type=lighting`,
`light_source=floodlight`) from a points GeoPackage (the ogr2ogr line is in the script's docstring). Tags: leisure, sport, surface, lit,
name, seasonal, lanes, width (masts: man_made, height). 2026-12 extract: 15 625 areas, 169 track lines, 896 masts, 0.72 MB packed.
Older game builds never ask for `osms`. **Not baked yet**: `python3 -I bake/bake_osm.py --layers osms --sport-points
~/rally-bake/work/sports/points/points.gpkg`, then `bake_global.py` (the manifest lists the layer) and publish.

## Test fixture: 1 m DTM at Eidfjordelv bru (2026-12-12)

For `BridgeAbutmentTests` (terrain over a bridge deck, tasks/plan_20261212_bridge_abutment.md): one small crop of Kartverket's
national 1 m terrain model (the service the game's fine tiles ask, `KartverketDem.WcsUrl`), fetched with curl on 2026-12-12
~15:08 UTC into `~/rally-bake/raw/eidfjord_bru/`; no bake, no bundle change.

| | |
|---|---|
| URL | `https://wcs.geonorge.no/skwms1/wcs.hoyde-dtm-nhm-25833?service=WCS&version=1.0.0&request=GetCoverage&Coverage=nhm_dtm_topo_25833&CRS=EPSG%3A25833&BBOX=64639.5,6729727.5,64896.5,6729840.5&WIDTH=257&HEIGHT=113&FORMAT=GeoTIFF` (257 × 113 samples 1 m apart, centres at E 64640–64896, N 6729728–6729840, EPSG:25833) |
| Files | `crop_raw.tif` 197 767 bytes, sha256 8346a4fb2144779436be5117d1c266d93ab1778bdcf495e2ae5be0e06b95b3c2; deflated with `gdal_translate -co COMPRESS=DEFLATE -co TILED=NO` to `unity/Assets/_Rally/Tests/EditMode/World/Fixtures/EidfjordBridge/eidfjord_bru_dtm1.geotiff`, 104 925 bytes, sha256 3ab7df9c4914a7e96eba26bd93e307cead8eaa90cdb33fb104c376b5d8fb3385 (also two larger look-around crops, `dtm1m.tif` and `fine_253_26288.tif`, not used by the test) |
| Licence | Kartverket høydedata, **CC BY 4.0** ("© Kartverket") |
