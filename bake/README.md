# Bundled map data (GTND)

_Updated 2026-12-08._ Norway's NVDB and OSM data, downloaded once, packed per 8 km cell and served next to the games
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
| Global file, manifest | `python3 -I bake/bake_global.py` | `~/rally-bake/data/global/`, `manifest.json` |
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
roads/<i>_<j>.gtnd      layer roads (OSM drivable roads)
dem/<i>_<j>.gtdm        coarse terrain: 401 x 401 heights 20.48 m apart, 1 m steps (format in bake_terrain.py): GTDM version 2
                        (per-cell least-squares predictor, zig-zag varints, deflate) since 2026-12-09; the Unity game also
                        reads version 1 (planar predictor, int16), so cells cached from an older bundle still decode;
                        no file for open sea (height 0); the Unity game's 1 m tiles along the route still come from the WCS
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
