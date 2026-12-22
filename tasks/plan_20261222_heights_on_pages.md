# Heights on our own site: terrain, forest, buildings (plan, 2026-12-22)

Owner (2026-12-22): "The log is showing we are downloading height dtm files larger than 500kb from source. Why? We want to precompute
height data for trees, buildings etc. Good compressed format and leave that on pages." and "Always keep to the 1gb limit."

Why today: the 1 m ground round the car is asked live from Kartverket's WCS as an uncompressed Float32 GeoTIFF, 330-590 kB for a 256 m
tile; ~24 tiles a start. The same tile in our own coding: ~18 kB at 1 m / 10 cm, ~5 kB at 2 m / 20 cm (25 tiles at one place, zlib).

## Budget (site 829 MB on 2026-12-22, limit 1000 MB, reserve >= 30 MB)

| Layer | Detail | Size | From | Removes for the player |
|---|---|---|---|---|
| Terrain `fine` | 2 m / 20 cm, 256 m tiles along the 18 tourist routes, the default start and the town centres | <= 60 MB | Kartverket DTM 1 m, ~2 GB asked at 2 m | the 330-590 kB tiles there |
| Forest `cover` | 16 m near the roads, 32 m elsewhere: species + crown cover + top height at 64 m (SR16) | 62 MB (done, below) | NIBIO, 304 MB | ~82 requests a start |
| Buildings `osmh` | eaves, ridge, roof shape per house | ~12 MB (3.6 B a house, Vestfold) | Kartverket DOM - DTM: ~37 GB, 1.8 M requests, ~5 days | nothing live (guessed heights today) |
| Tree heights | SR16's own top height, 64 m, in `cover`; each tree varied at random in the game (owner) | ~10 MB, in the line above | NIBIO | |

Sum ~143 MB -> ~972 MB. If a layer comes out bigger, terrain shrinks (fewer routes) - never over 970 MB.

## Steps
- [x] 1a. Terrain near the roads, pilot: `bake/bake_fine.py`, adaptive coding `bake/gtad.py`, `BundleDem` reads group `fine` before Kartverket
      (review below). Pilot area: 8 km from Geiranger, 1.5 km round Karl Johans gate.
- [ ] 1b. The full fetch and bake of `fine` (plan below; the owner's yes covers ~2 GB once he likes the pilot).
- [ ] 1c. The same coding for the coarse ground instead of `dem` (design below).
- [x] 2. Forest: `bake/bake_cover.py` + `Sr16Source` reads the bundle first (data-delivery plan, phase 1), with SR16's top height (review below). Not published.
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


## Step 2, review: the forest (2026-12-22)

**Fetched**: 482 windows of 4 x 4 cells x 3 layers (`SRRTRESLAG`, `SRRKRONEDEK` at 16 m, `SRRHOYDEO` at 64 m) as palette PNGs: 1 446 requests,
304 MB, one at a time, no error, no quota answer. Kept in `~/rally-bake/raw/sr16`.

**Coding** (one wooded 33 x 33 km window by Lillehammer, 36 % forest; kB; the last column scaled by today's 71 MB for its 32 m deflate):

| | kB | all Norway |
|---|---|---|
| 16 m, deflate | 839 | ~247 MB |
| 16 m, context range coder: wooded 74, species 96, crown 397 | 568 | ~167 MB |
| 32 m, every second pixel, deflate | 242 | ~71 MB |
| 32 m, context range coder | 174 | ~51 MB |
| 16 m wood + species, crown per 32 m within a class where cheaper | 247 | ~73 MB |
| **the same within 100 m of any drivable road, all 32 m elsewhere** | 198 | ~58 MB |

Crown cover is the noise: 70 % of the bits at 16 m. The baked whole: 5 506 cells, 61.7 MB (heights included, 16 % of it), 11 kB a cell; against the 16 m map the wooded area is 1.005 and the crown cover
1.014 times as large, 97.3 % of the pixels have the same species or none. Against 222 tiles as the game got them from the WMS: 98.2 %, within the
blocks near a road 99.4 % (the WMS itself moves its pixels a little with the window it is asked for).

**Heights**: SR16 has a mean (`SRRHOYDEM`) and a top height (`SRRHOYDEO`) raster, both in 2 m classes to 16 m, then 16-17 and over 17 (the top class is
drawn as 20 m: SR16's pictures do not say how much taller). Corners of 64 m squares, 2 m classes: ~10 MB.

**In the game** (web build, headless Chrome, WebGL 2): requests to NIBIO a start 82-84 -> 0 at two forest roads, the coast and Oslo; with every service cut
off all forest tiles still come (only the 24 one-metre ground tiles wait for Kartverket: step 1b). Start at a forest road by Lillehammer, three runs each, NIBIO
asked for real before: 13.3-13.6 s -> 10.8-11.0 s, the last forest tile 6.5-6.9 s -> 2.3 s after START (the bundle from this machine's disk). The previous
build starts on the new bundle without errors. Without the heights the forest looks as before; with them, young stands are low. The scatter's lower
limit for a tree of a given height went from 0.35 to 0.15 of its model (a 3 m plantation stood 8 m tall).
Site: 829 + 62 = ~891 MB; with `fine` (60 MB) ~951.
