# Bundled map data (GTND)

_Updated 2026-12-11._ Norway's NVDB and OSM data, downloaded once, packed per 8 km cell and served next to the games
on GitHub Pages, so the Unity game needs the slow public services only where the bundle has nothing. The JS game stays lightweight
and asks the live services directly.
Plan and measurements: [tasks/plan_20261208_bundled_data.md](../tasks/plan_20261208_bundled_data.md).

## Making it

| Step | Command | Output |
|---|---|---|
| NVDB, 33 types, politely (2 requests in flight, 1 s pause, back-off, stops on 403/429) | `python3 -I bake/download_nvdb.py` | `~/rally-bake/raw/nvdb/<type>/*.json.gz` |
| OSM extract | `curl -L -C - -o ~/rally-bake/raw/osm/norway-latest.osm.pbf https://download.geofabrik.de/europe/norway/norway-latest.osm.pbf` | 1.4 GB |
| OSM → GeoPackage (2 min) | `OSM_CONFIG_FILE=bake/osmconf.ini ogr2ogr -f GPKG ~/rally-bake/work/osm/norway.gpkg ~/rally-bake/raw/osm/norway-latest.osm.pbf lines multipolygons -gt 200000 -lco SPATIAL_INDEX=NO` | 7.6 GB |
| Terrain DTM 10 (254 sheets, one at a time, 2 s pause) | `python3 -I bake/download_dtm10.py` | `~/rally-bake/raw/dtm10/zip/`, ~20 GB |
| NVDB cells | `python3 -I bake/bake_nvdb.py` | `~/rally-bake/data/nvdb/` |
| OSM cells | `python3 -I bake/bake_osm.py` | `~/rally-bake/data/osm/`, `roads/` |
| Terrain cells (after the OSM/NVDB cells: uses the manifest's covered list; GTDM version 2, `--format 1` for the older, 31 % larger version 1) | `python3 -I bake/bake_terrain.py` | `~/rally-bake/data/dem/`, 226 MB |
| (experimental, not in the bundle) far-terrain tiles (64 km, 163.84 m, 9 MB) | `… bake_terrain.py --far` | `far/`; see tasks/lab_20261209_landscape.md |
| Lake levels from the terrain too (after the terrain cells; the first OSM bake has DTM 10 only) | `python3 -I bake/bake_osm.py --layers osml,osmw` | `~/rally-bake/data/osm/` |
| Glaciers on the far-terrain grid (82 tiles, 406 kB; needs the OSM GeoPackage) | `python3 -I bake/bake_farice.py` | `farice/` (manifest group `farice`) |
| Reindeer, bear and wolf areas (the downloads below, unpacked into fresh folders `~/rally-bake/work/wildlife/<name>/`; 80 s) | `python3 -I bake/bake_wildlife.py` | `wildlife/areas.gtwa`, 299 kB (manifest group `wildlife`) |
| Global file, manifest | `python3 -I bake/bake_global.py` | `~/rally-bake/data/global/`, `manifest.json` |
| (not in the bundle) CHOOSE ROUTE map mask: mainland land, fjords and sea out to the economic zone, from the OSM extract's counties and `border_type=eez` ways (2.5 min) | `python3 -I bake/make_norway_mask.py` | `unity/Assets/WebGLTemplates/Rally/norway-outline.json`, 13 KB (needs a Unity build to ship) |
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
dict/<layer>.json       the layer's common property values for all of Norway: {key: [value, …]}
nvdb/<i>_<j>.gtnd       layers nvdb<type> (one per NVDB type present in the cell)
osm/<i>_<j>.gtnd        layers osmb (buildings), osml (land cover), osmw (waterways, water relations), osmp (power lines)
                        water wider than 2048 m (osml ways, osmw relations) carries "rally:level" (its surface, metres);
                        a water relation with >= 50 km of shore is cut per cell and through its islands (see below)
roads/<i>_<j>.gtnd      layer roads (OSM drivable roads); layer roadx (2026-12-11, tasks/road_types_20261211.md): pedestrian
                        streets and busways, railway=tram lines, car parks (amenity=parking) and pedestrian squares (highway=
                        pedestrian areas) as polygons / multipolygon relations, not under ground or on roofs. A layer of its own
                        so older game builds never see them; the Unity game reads roadx only where the manifest lists it.
                        Tags not in the GeoPackage columns (psv, bus, motor_vehicle, railway, parking, …) come from other_tags.
                        A trial bake goes to its own folders: --layers roads,roadx --work ~/rally-bake/work-roadtypes
                        --out ~/rally-bake/data-roadtypes (join skips the layers a work folder has no pieces for)
dem/<i>_<j>.gtdm        coarse terrain: 401 x 401 heights 20.48 m apart, 1 m steps (format in bake_terrain.py): GTDM version 2
                        (per-cell least-squares predictor, zig-zag varints, deflate) since 2026-12-09; the Unity game also
                        reads version 1 (planar predictor, int16), so cells cached from an older bundle still decode;
                        no file for open sea (height 0); the Unity game's 1 m tiles along the route still come from the WCS
wildlife/areas.gtwa     (2026-12-11) reindeer herding areas, the five seasonal pastures, wild reindeer areas, bear management areas
                        (+ a 30 km roaming fringe) and the wolf zone as lat/lon polygon pieces (format in bake_wildlife.py);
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

`extra.lokasjon` (speed cameras 162, sections 823) replaces the synthesized `lokasjon`. WKT: `POINT Z`, `LINESTRING Z`,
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
