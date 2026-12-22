# Heights on our own site: terrain, forest, buildings (plan, 2026-12-22)

Owner (2026-12-22): "The log is showing we are downloading height dtm files larger than 500kb from source. Why? We want to precompute
height data for trees, buildings etc. Good compressed format and leave that on pages." and "Always keep to the 1gb limit."

Why today: the 1 m ground round the car is asked live from Kartverket's WCS as an uncompressed Float32 GeoTIFF, 330-590 kB for a 256 m
tile; ~24 tiles a start. The same tile in our own coding: ~18 kB at 1 m / 10 cm, ~5 kB at 2 m / 20 cm (25 tiles at one place, zlib).

## Budget (site 829 MB on 2026-12-22, limit 1000 MB, reserve >= 30 MB)

| Layer | Detail | Size | From | Removes for the player |
|---|---|---|---|---|
| Terrain `fine` | 2 m / 20 cm, 256 m tiles along the 18 tourist routes, the default start and the town centres | <= 60 MB | Kartverket DTM 1 m, ~2 GB asked at 2 m | the 330-590 kB tiles there |
| Forest `cover` | 32 m: species + crown cover (SR16) | ~71 MB (55-89, 50 cells) | NIBIO, ~0.3 GB | ~82 requests a start |
| Buildings `osmh` | eaves, ridge, roof shape per house | ~12 MB (3.6 B a house, Vestfold) | Kartverket DOM - DTM: ~37 GB, 1.8 M requests, ~5 days | nothing live (guessed heights today) |
| Tree heights | measured canopy | 150-300 MB at 32 m: does NOT fit; height from SR16's own raster to be looked at in step 2 | | |

Sum ~143 MB -> ~972 MB. If a layer comes out bigger, terrain shrinks (fewer routes) - never over 970 MB.

## Steps
- [x] 1a. Terrain near the roads, pilot: `bake/bake_fine.py`, adaptive coding `bake/gtad.py`, `BundleDem` reads group `fine` before Kartverket
      (review below). Pilot area: 8 km from Geiranger, 1.5 km round Karl Johans gate.
- [ ] 1b. The full fetch and bake of `fine` (plan below; the owner's yes covers ~2 GB once he likes the pilot).
- [ ] 1c. The same coding for the coarse ground instead of `dem` (design below).
- [ ] 2. Forest: `bake/bake_cover.py` + `Sr16Source` reads the bundle first (data-delivery plan, phase 1). Look for a tree height in SR16.
- [ ] 3. Buildings: `bake_building_heights_stream.py` exists. All of Norway needs Kartverket's bulk export or their OK first (its
      quota answer: "Overforbruk over lang tid"); until then county by county, towns first.
- [ ] 4. Publish data: `bake/site_size.sh` first; the old build must still start on the new bundle.


## Step 1, review (2026-12-22)

Owner while it was under way: "let's consider an adaptive format of our own: 1 or 2m near all roads and gradually corser data away from
roads eg 250m at 1000m adapting to details in landscape".

**Coding** (`bake/gtad.py`). An error-bounded pyramid: from the widest spacing down, each level is predicted (4-point cubic), a difference
is stored only where the prediction is off by more than the sample's tolerance, and the tolerance grows with the distance to the nearest
drivable road. Whole millimetres, range coder. An edge depends on itself and its place in the world only, so neighbours agree
exactly. Fixed 2 m tiles in the old GTDM coding took 4.4 kB a tile on the pilot, this 1.5 kB (fetched: ~590 kB).

| 243 pilot tiles, 73 mirror tiles | |
|---|---|
| Tolerance used | 10 cm to 25 m from a road, + 1.2 cm/m, 3 m from 267 m on |
| kB per 256 m tile | Oslo 1.6, Geiranger 1.7, Ryfylke hills 2.3, Jotunheimen 1.5, Jæren 0.5 (tiles with a road within 100 m) |
| Error of the 2 m samples (rms) | 5 cm up to 25 m, 21 cm to 100 m, 79 cm further out |
| Against the 1 m model, up to 25 m from a road (2 m spacing included) | Oslo 9 cm rms, steep hillside at Geiranger 19 cm |
| Ground along the road centre lines, baked - live | mean 4-5 cm, p99 11 (Oslo) / 27 cm (Geiranger) |
| Shared edges | baked-baked 0; baked-live mean 6 / 24 cm, live-live 3 / 18 cm (bent together by `TileWorld.Stitch` as before) |
| Start, bytes of 1 m terrain | Geiranger 11.4 MB -> 0.04 MB, Karl Johans gate 11.8 -> 0.18 MB |

**The full `fine` bake** (`bake_fine.py --plan`, tiles within 100 m of a road, 60 MB): 33 032 tiles in 2 458 files; 8 462 requests, ~1.7 GB on the
wire, ~4 h. All 151 towns and cities (11 MB), 8 airports (0.5 MB), all 18 tourist routes (33 MB), 19 % of the motorways and trunk
roads (15 MB, motorways first). All motorways and trunk roads too: 95 000 tiles, 172 MB, 4.9 GB.

**Every road near 2 m does not fit** (roads counted over the whole bundle; bytes per km measured at five places, 0.9-5 kB, so the MB are rough):

| Roads | km | tiles within 25 m | to fetch | on top of 8 m ground |
|---|---|---|---|---|
| (a) motorway-tertiary | 65 000 | 327 000 | ~17 GB, ~90 000 requests, ~2 days without a pause | ~150 MB (90-330) |
| (b) all public | 148 000 | 622 000 | ~32 GB | ~280 MB |
| (c) with service roads and tracks | 302 000 | 1 016 000 | ~52 GB | ~480 MB |

**Coarse ground with the same coding** (measured, not in the game): DTM 10 at 8 m, 150 random cells of all Norway, tolerance 30 cm to 30 m
from a road, then as given; the size scaled to today's real total.

| | MB | rms / max error m: < 30 m, < 250 m, < 1 km, beyond | skyline from the roads (within the cell), mean / p99 |
|---|---|---|---|
| today's `dem` (20.48 m, 1 m steps) | 232 | 0.68/34, 0.73/35, 0.85/62, 0.73/184 | 0.26 / 2.7 deg |
| public roads, + 0.6 %, 6 m at most | 162 +- 12 | 0.14/0.3, 0.42/2, 1.56/6, 2.36/6 | 0.07 / 0.4 deg |
| service roads and tracks too | 218 +- 16 | 0.14/0.3, 0.36/2, 1.23/6, 2.26/6 | 0.07 / 0.4 deg |
| motorway-tertiary only | 121 +- 9 | 1.21/6, 1.44/6, 1.99/6, 2.36/6 | 0.26 / 2.7 deg |

**Recommendation: adaptive for all.** `fine` 60 MB + coarse 162 MB = 222 MB, less than `dem` alone today, with real 8 m ground along every
public road. With (a) near 2 m later: ~310 MB of the 390.

Design of 1c: per 8 km cell the pyramid 512-16 m in one stream (513 x 513, ~1 MB decoded, as today's cell), then the 8 m level in 16
streams, one per coarse tile, decoded when that tile is asked for. The generated detail (`BundleDem.Detail`) scaled by the class lattice:
none where the ground is real, full far out. What it needs before it can go out: every road is graded on this ground, so all 13 survey areas and
the spots before / after; and the order of release: first a build that reads both, then the data without `dem` (an older build
would ask Kartverket for its coarse tiles; both groups together do not fit).

**Found on the way.** `Proj.ToLatLon` is off by up to 1.4 m on the west coast and 26-42 m in Kirkenes / Vardø (`ToUtm` is right), so the live 1 m
tiles there show the ground from beside the road. Baked tiles are right. Not changed here.
