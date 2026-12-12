# Plan 2026-12-11 — more OSM road types (pedestrian, bus/tram streets, car parks; then paths, railways, race tracks)

Owner: "Render more OSM road types, making sure junctions etc. are continuous as they should be." First pedestrian streets,
bus/tram streets and car parks; then cycle paths / footpaths along roads, railways with level crossings, race tracks. Out of
scope: trails, steps, bridleways. Skills read: check-road-surface-norms (continuity is the quality bar), build-norwegian-driving-towns,
site-norwegian-structures, optimize-web-frame-time, test-driving-game, ship-grand-tour (bundle only), lessons.md.

Builds on the Tullinløkka agent's `Roads/RoadEnds.cs` (closed street ends with a 930 barrier). Its own finding: the spot is not a tram
street; between the two residential pieces of Universitetsgata lie a 4 m `highway=pedestrian` stub (w1058191592, shares a node with
w884806335) and `construction=*` pieces. Once pedestrian ways are drawn the south end continues 4 m as the pedestrian stub and the
barrier moves to the stub's end; the gap over the construction site stays closed (it really is: Ring 1 works until 2027-07).

## Design choices

### Data (Overpass query, bundle bake, parse)
- Classes: `pedestrian`, `busway` join `OverpassQuery.RoadClasses` / `ROAD_CLASSES`-equivalent. The roads query also asks for
  `railway=tram` ways (phase 2: `rail`, `narrow_gauge`) and `amenity=parking` / `highway=pedestrian` areas (ways and multipolygons).
- Tags kept (`RoadTags` / `ROAD_TAGS`) gain `area amenity parking railway motor_vehicle motorcar vehicle psv bus location building`.
- `RoadsVersion` 2 → 3 (cache key `osmroads3:`): old answers stay in the cache (not read, aged out by the LRU), new ones carry the new kinds.
- Bundle: the existing `roads` layer keeps exactly its classes (plus the new tags, which old builds ignore); everything new goes into a
  new layer `roadx` in the same `roads` group, so a published old build never sees a pedestrian way, a rail or a car park. The game asks
  for `roadx` only when the manifest lists it (`BundleSource.Layers` answers null for a missing layer, which would send every road
  request to Overpass with an old bundle). Bundle stamps (folder hashes) make players fetch the re-baked `roads/` folder only.
- `OverpassSource.Parse`: `railway=*` ways → `RoadGraphData.Rails`; `amenity=parking` and `highway=* + area=yes` (ways, multipolygon
  outer rings with holes) → `RoadGraphData.Areas`; skipped: `parking=underground|multi-storey|rooftop`, anything with `building`,
  `location=underground`, `layer<0`. Everything else with `highway` → `Ways` as before.

### Pedestrian and bus streets: ordinary ways in the road pipeline
- `ProfileGrader.RoadKinds` += pedestrian, busway: graded, carved, ribbons, bridges/tunnels and **junction pieces / unions as every
  other street**, so the joins with the streets around them are the existing, tested ones (no new join code, no gap, no verge between).
- Widths (`RoadWidths.Norm`): pedestrian 6.5 m (one 6 m surface + 2 × 0.25), busway two 3.25 m lanes; OSM `width` wins as for roads.
- Markings: pedestrian ribbons and the junction pieces they own carry a new code bit (`RoadMarkings.PlainBit` = 16): Rally/Road draws
  no lines, no wheel tracks, oil line or patches there. `surface=sett|paving_stones|cobblestone|unhewn_cobblestone` adds
  `SettsBit` (32): a procedural paver pattern in Rally/Road. Pedestrian side arms get no give-way line (`RoadMarkings.Control`).
  Busways are drawn as streets with their normal markings. Kerbs: the game draws no raised kerbs, so the join is flush already.
- Barred (`RoadGraph.IsBarred`): pedestrian, busway, and `motor_vehicle|motorcar|vehicle = no|private` (bus/psv-only streets):
  drawn and drivable in free drive, never a stage or RoadWalk link. `ClassOf(pedestrian)` = 5 (below streets in junction rank).

### Car parks and pedestrian squares: paved areas (`Roads/RibbonMesh.Areas.cs`)
- Written inside the tile's ribbon build (the owner tile: the one holding the area's anchor), as a junction polygon (`JPoly`):
  triangulated with holes (`PolyTriangulator`, Delaunay + refine to 4 m), a shoulder and skirt ring outward.
- Heights: on a road's flat band the road's drawn surface (the same formula `TileWorld.HeightAt` uses on a ribbon), blending over
  10 m to a smoothed natural ground (mean of 9 coarse-ground samples ±15 m) away from roads. One surface, so the access road, the
  aisles (already drawn as service ribbons) and the area meet without a step.
- Registered as `JunctionPatch` (same path as junction pieces): the car's ground (`IJunctionSurfaces.JunctionSurfaceAt`) is the drawn
  surface; its outline and carve lines every 4 m are kerb lines, so the carve flattens the terrain under it (as merged junction
  surfaces) and the tree mask keeps trees off. Drawn one depth layer under the ribbons (UV3.x = −1): where an aisle ribbon lies on it,
  the ribbon wins without z-fighting; plain asphalt (code PlainBit, no lines). Bay lines: not in phase 1 (open item).
- Areas over 300 m across are skipped (the owner tile only sees roads 60 m past its edge).

### Tram tracks (`Roads/RailMesh.cs`)
- Phase 1: rails where a `railway=tram` way runs on a drawn street or area: two dark steel strips (gauge 1.435 m, 8 cm each) 2 cm over
  the car's ground (`TileWorld.HeightAt`: the graded ribbon / junction piece / area height, never the streamed fine terrain), one
  vertex-coloured mesh per tile (Buildings material), each tile drawing only the part inside its own bounds.
- Own right of way (no road under it): drawn in phase 2 with the railways (ballast bed + rails).

### Phase 2 design
- Race tracks (`highway=raceway`): roads in the pipeline (`RoadKinds`), 12 m by default, driven one way (no centre line), barred.
- Cycle / foot paths (`RoadGraphData.Paths`: every `cycleway` but crossings; `footway` / `path` with `foot|bicycle=designated`, not
  `footway=sidewalk|crossing`; in Norway the gang- og sykkelvei is mapped as `cycleway` + `foot=designated`, 65 k ways, the designated
  footways/paths only ~2.5 k) and railway beds (`rail`, `narrow_gauge`, `light_rail`, trams off their streets; abandoned / disused /
  razed are other values; tunnels, bridges, yards, sidings, spurs left out): **strips through the same paved-area writer**
  (`RibbonMesh.LinePoly`): the centre lines buffered (3 m cycleway, 2.5 m footway, 3.4 m standard / 2.8 m narrow-gauge bed, 2.4 m tram
  bed), merged per tile, less the carriageways, **clipped exactly to the tile** (each tile draws its own part; at the border both parts
  have the same heights: same roads within reach, same ground, edges on the border are cuts, not kerbs), heights / carve / ground as
  the areas. A path meets a road at its carriageway edge (a lowered kerb: one surface, no step); not part of the road network
  (no junction pieces, no give-way lines, not a stage).
- Level crossings: the bed is cut away on the road, so the road goes on unbroken; `RailMesh` draws the rails flush (3 cm) across the
  road and 16 cm up on sleepers (every 0.6 m) along the bed. No crossing sign (open item).
- Data: query and `RoadTags` gain the paths, rails and their tags (`foot`, `bicycle`, `footway`, `cycleway`, `service`); same
  `RoadsVersion` 3 (nothing was released in between); bake `roadx` likewise (`bake_osm.is_path`).

## Tasks — phase 1
- [ ] Data: OverpassQuery (classes, rails, areas, tags, RoadsVersion 3), OverpassSource.Parse, RoadGraphData.Rails/Areas,
      RoadRegions.ForTile + RoadStubs.Prune carry them, BundleSource asks `roadx` when listed.
- [ ] Bake: bake_osm.py `roadx` layer + tags; bake into `~/rally-bake/work-roadtypes` → `~/rally-bake/data-roadtypes`
      (new folders), manifest; size change.
- [ ] Classes: RoadKinds, RoadWidths, IsBarred, ClassOf, RoadMarkings (Plain/Setts bits, Control), ribbon/junction codes.
- [ ] Rally/Road: PlainBit (no lines/tracks), SettsBit (pavers).
- [ ] Areas: RibbonMesh.Areas.cs, BuildSteps(areas), GameController passes the tile's areas.
- [ ] Tram rails: RailMesh.cs, GameController builds/drops per tile.
- [ ] EditMode tests: classification, barred, pedestrian–street join continuity, car park–access road join, tram rails on a street,
      Universitetsgata with the pedestrian stub (barrier at the stub's end).
- [ ] Full EditMode suite.
- [ ] Browser: dev build (Build/WebDev), Pages layout with data-roadtypes; shots Tullinløkka, Karl Johan, a tram street, a car park;
      frame time / memory Oslo centre and a valley.
- [ ] Docs: unity/README-world.md, ARCHITECTURE.md, bake/README.md, CHANGES.md.

## Progress log
- Phase 1 code in a shadow copy, type-checked with the editor's Roslyn (`scratchpad/roadtypes/tc.sh`), EditMode tests written
  (`RoadTypeTests`), bundle baked: `~/rally-bake/data-roadtypes` (roads group 61.5 MB compressed: roads 59.7 + roadx 1.7 MB; folder
  70 MB on disk vs 68 MB before; stamps unchanged for nvdb/osm/dem/global, so players re-fetch roads/ and dict/ only).
- The shared Unity lock had 6–7 runs queued all afternoon (~30 min each). To verify with one queue slot each, phase 2 was written while
  phase 1 waited, and the private project clone (`scratchpad/roadtypes/proj`) got both before its test run and its dev build started;
  phase 1 and phase 2 are judged separately in the results below.
- Clone test run 1 (phase 1+2, full EditMode suite, 917 tests): 908 passed; failures: 2 × FarTileTests (another agent's work in
  progress in the snapshot), OverpassTests (my frozen query string, updated), and my own RoadTypeTests: probes placed off the drawn
  road (test geometry), a tram expectation from phase 1, the Universitetsgata stub (see below), and two real defects:
  - a car park over a junction piece's shoulder ring: the drawn top was the car park, the car's ground the shoulder 6 cm lower
    (`JunctionSurfaceAt` returned the first hit) → now the highest polygon;
  - rails missing in the 0.1–1 m between a bed's end and the carriageway edge → flush rails out to the shoulder's edge.
- Universitetsgata: the 4 m pedestrian stub lies inside the residential street's flat band, so `RoadEnds.OnAnotherRoad` called
  its end "on another road" and no barrier stood anywhere on the south side. A way that shares a node with the end's own way no
  longer counts there (`RoadEnds.cs`, the Tullinløkka agent's file: one rule, its tests unchanged).
- Browser, dev build 2 (`scratchpad/roadtypes/build2`), Pages layout (unity → build, data → bundle), noon in June:
  Karl Johan drawn on setts and joined to its cross streets; Tullinløkka square in setts joined to Universitetsgata; car park at
  Lillehammer station joined to its roads; Rørosbanen crossing at Torgerstuvegen (61.01203, 11.39827): ballast, sleepers, rails
  flush across the unbroken road; Lillehammer cycle paths along Kirkegata. Before/after shots in `scratchpad/roadtypes/shots/noon`.
- Cost, first measurement (build 2, GPU shared with other agents' Unity runs and Chromes — frame times are noise here):
  per-tile road overlay time (grading done → ribbon, bridges, tunnels done) 0.8 → 3.7 s median in Oslo, so houses (which wait
  for the neighbours' roads) came much later; wasm heap in Oslo 2.2–3.0 GB without the new data and 4.08 GB (the cap) with it,
  valley 1.43 → 1.66 GB. Causes found and changed for build 3: a Dictionary allocated per area vertex, 9 ground samples per vertex
  (now a cached global 12 m lattice), the whole tile's paths as one polygon in one step (now 16 squares of 512 m), triangles
  refined to 3 m inside (now 6 m; outline 4 m) and the areas' shoulder rings registered as ground (now left to the carve).
- 2026-12-11 ~15:30 UTC: code merged (3-way, git merge-file) with the other agents' concurrent edits to GameController,
  OverpassQuery/Source, BundleSource, Road.shader and OverpassTests, type-checked against the whole shared tree, and copied into
  `Assets/` (no compile errors). Clone run 5 (full EditMode suite + dev build of exactly that code) is queued on the Unity lock
  (13 jobs ahead at hand-back): `scratchpad/roadtypes/run_both.sh 5` → `both_5.txt`, `em_5.xml`, `proj/Build/WebDev`.

## Review (phase 1 and 2, at hand-back)
- Done: data (query v3, bake `roadx`, parse), pedestrian / bus streets and race tracks through the road pipeline, plain and setts
  styles, barred rules, car parks and squares, cycle paths and railway beds as clipped strips, tram rails / tracks / level
  crossings, Tullinløkka stub rule, docs, tests (14 in `RoadTypeTests`).
- Verified: full suite on the earlier iteration (only my own test-geometry failures and other agents' FarTileTests);
  RoadTypeTests run 3: 9 / 12 with the remaining 3 being probe geometry (fixed since, not yet re-run); browser shots of all
  six spots (build 2).
- Open: run 5 result (tests + memory/load-time re-measure of the build-3 changes); Oslo heap reached the 4 GB cap with the new
  data on build 2 — must be re-measured before any release; frame times on this shared GPU are noise (ABBA 80–150 ms both ways);
  bridges / tunnels of paths and railways not drawn; no level-crossing sign; car-park bay lines; Help text not updated (HUD files
  are being edited by another agent); bundle not published.

## Memory and load-time round (coordinator: Oslo heap ≤ ~3.2 GB, overlay ≤ ~1.5 s), 2026-12-11 evening
- Run 5 (full suite + build of the hand-back code): 986 tests, 981 passed; the 5 failures were mine (RoadGraphTests pinned "first
  triangle" for `JunctionSurfaceAt` → updated to "highest"; probe geometry; one polygon per 512 m square now). Run 7: 990 / 990 green.
- Oslo centre (Karl Johan, noon June, dev build, isolated headless Chrome, `data/` = old bundle (A) or data-roadtypes2 (B);
  P = B with `&nopaths`, R = B with `&noareas&nopaths`); heap = wasm memory after ~150 s, overlay = per tile, grading done → roads drawn:

  | build | run | heap | overlay median | areas ms/tile (med) | paths+beds ms/tile (med) |
  |---|---|---|---|---|---|
  | 5 | A ×2 | 3.03 / 3.12 GB | 0.81 / 0.75 s | – | – |
  | 5 | B ×2 | 3.55 / 3.54 GB | 3.69 / 1.96 s | 355 / 217 | 837 / 654 |
  | 5 | P | 3.46 GB | 1.12 s | 188 | – |
  | 5 | R | 3.14 GB | 1.02 s | – | – |
  | 7 | A ×2 | 3.08 / 3.09 GB | 0.86 / 0.82 s | – | – |
  | 7 | B ×2 | 3.60 / 3.46 GB | 1.81 / 2.47 s | 173 / 245 | 343 / 483 |
  | 7 | P | 3.22 GB | 2.00 s | 249 | – |

  Build 7 vertices per tile (median): areas 11.9 k, paths/beds 15.7 k; 1.04 M over the 36 tiles.
- CPU profile of a B load (build 7): `WriteArea` 18 s inclusive, of it `Clipper.Union` of the road quads 3.3 s, Delaunay ~4 s, the
  per-area segment grid 1 s. Changes for build 8: no union (Difference takes the overlapping quads with NonZero), no Delaunay and no
  inside points for strips, one segment grid per build, outline 5 m / inside 10 m, tracks as one sleeper band (Oslo S had 32 km of
  track in one tile: a quad per sleeper was ~1 M vertices), and the fallback: paths and railway beds left out of a tile with more than
  12 km of them (`RibbonMesh.MaxLineMetresPerTile`; city centres; tram rails in streets stay).
- Build 8 (those changes; full suite 991 / 991 green), Oslo centre ABBA:

  | run | heap | overlay median | areas ms/tile | paths+beds ms/tile | vertices/tile area + line (median) |
  |---|---|---|---|---|---|
  | A ×2 | 3.11 / 3.01 GB | 0.74 / 0.70 s | – | – | – |
  | B ×2 | 3.25 / 3.23 GB | 1.10 / 1.12 s | 129 (max 430, one area ≤ 52) | 14 (max 171) | 9.3 k + 1.2 k |

  14 of 32 Oslo tiles left their paths and beds out (over 12 km). Overlay time is inside the target (≤ 1.5 s); the heap is +0.18 GB
  over the old bundle, at the ~3.2 GB line (A itself moved 3.01–3.12 between runs).
- Build 9: strips shaded as surface (a strip has no inside points; UV0.x 0 on every vertex had drawn it as its ravelled edge: pale
  beds, half-gravel paths). Build 10: sleepers back as quads (a band read as a pale slab with a dark core); Oslo B 3.39 GB, 1.34 s.
  Build 11: sleepers only where a tile has ≤ 4 km of track (`RailMesh.SleeperMaxMetres`). Full suite 991 / 991 green on builds 8–11.

  | build 11 run | heap | overlay median | areas ms/tile | paths+beds ms/tile |
  |---|---|---|---|---|
  | A ×2 | 3.03 / 3.02 GB | 0.76 / 0.74 s | – | – |
  | B ×2 | 3.32 / 3.37 GB | 1.12 / 1.16 s | 130 / 137 | 3 / 14 |

  Overlay time meets the target. The heap is +0.30 GB over the old bundle (3.32–3.37 vs the ~3.2 GB target); builds 5 → 11 the
  B–A gap went 0.48 → 0.30 GB. What is left: build 5's R run (pedestrian / bus streets and tram rails only, no areas, no strips)
  was 3.14 GB, about A; the car parks and squares are most of the rest (~9 k vertices, their ground patches and carve lines per Oslo
  tile; about 100 car parks per tile), plus the larger road answers. Not cut further: the next lever would be a per-tile cap on car
  parks in city centres, a phase-1 feature (owner's call).
- Owner's decision (via lead, 2026-12-11): take the car-park cut. `RibbonMesh.BudgetAreas`: a tile owning more than 40 car parks and
  squares (`AreaBudgetPerTile`) keeps every one touching a drawn road, then the largest of the rest up to 40, none under 150 m²
  (`AreaMinM2`); fewer than 40: all kept (towns, countryside). Test `ADenseTileKeepsItsRoadsideAndLargestCarParksAndDropsTinyOnes`.
  Build 12 (full suite 1006 / 1005 passed, 0 failed, 1 not run), Oslo ABBA:

  | build 12 run | heap | overlay median | areas ms/tile | paths+beds ms/tile | vertices/tile area + line (median) |
  |---|---|---|---|---|---|
  | A ×2 | 3.09 / 3.00 GB | 0.70 / 0.73 s | – | – | – |
  | B ×2 | 3.36 / 3.24 GB | 1.04 / 1.09 s | 79 / 79 | 14 / 14 | 7.3 k + 1.2 k |

  ~1 040 of the 36 Oslo tiles' areas left out, but most centre car parks touch a road (tiles still drew 60–94): "touching" counted the
  car park's own service aisle. The heap grows in ~0.13–0.16 GB steps, so one run moves by a step (B 3.24 vs 3.36 in one build).
  Build 13: only a street counts as touching (a `service` or `track` way does not). Full suite 1006 / 1005 passed, 0 failed, 1 skipped
  (`WildlifeDataTests.TheBakedFileIsSmall…`, not ours). Oslo A B B A B A:

  | build 13 run | heap | overlay median | areas ms/tile | paths+beds ms/tile | vertices/tile area + line (median) |
  |---|---|---|---|---|---|
  | A ×3 | 3.07 / 3.11 / 3.11 GB | 0.75 / 0.70 / 0.71 s | – | – | – |
  | B ×3 | 3.16 / 3.27 / 3.20 GB | 1.01 / 1.09 / 1.01 s | 75 / 76 / 80 | 14 / 14 / 15 | 6.8 k + 1.2 k |

  1 032 car parks and squares drawn in the 36 Oslo tiles, 1 261 left out over the budget. B's heap median is 3.20 GB (target
  ~3.2), +0.09–0.16 GB over A; overlay ~1.0 s (target ≤ 1.5 s). Heap in MiB / 1000 like every table here.
  Valley check, Lillehammer (61.11415,10.46053, build 13, one run each): heap 1.43 (A) vs 1.51 GB (B), overlay median 0.10 vs
  0.11 s (p90 0.32 vs 0.52 s). Lillehammer's four centre tiles own 46–112 car parks each and so hit the budget too (72, 21, 13
  and 6 left out); its other 22 tiles keep all of theirs. Shots from build 13: Tullinløkka (the street goes on into the
  pedestrian stub, setts square, barrier at the end) and the level crossing at 61.012028,11.398272 (road whole, rails flush
  across, bed with sleepers either side) as before.
  Open: starting at Tullinløkka itself (59.91717,10.73920, 150 s settle, one run each) the heap was 3.11 (A) vs 3.55 GB (B;
  the 75 s shot run 3.49), ready 63 vs 98 s. Its log shows why B runs vary: B applies a tile's overlay in pieces as they land
  (NVDB surfaces, signs, lights, then land cover with trees before the roads, and everything again when the roads come) in far
  more tiles than A: 120–190 "applied" lines per run vs 37–43 for A (Karl Johan B 121 → 3.16–3.36 GB, Tullinløkka 188 →
  3.49–3.55 GB). The heap follows that streaming order more than the car-park meshes. Not changed here (streaming order in
  `GameController.ApplyTileResults`, not part of the road types); a next step would be to hold a tile's land cover until its
  roads are in, measured A/B.

## Streaming-order round (coordinator: Tullinløkka B ≤ ~3.2 GB, apply count near A), 2026-12-11 night
- Root cause, from the build-13 logs and the build-7 CPU profile: with bundle B every road region landed 6–9 s late and all
  at once (Tullinløkka: road files in by 12.5 s, `bundle: roads` at 19.6 s; A 11.2–12.3 s). `BundleSource.Layers` awaited a
  cell's layer dictionaries one after the other, the second only once the first layer was decoded, so `dict/roadx.json` was
  asked ~1.8 s after `dict/roads.json`, behind the start area's NVDB / feature loads (cold: its IndexedDB put, which
  `GeoCache.Fetch` awaits, queued behind them until 19.5 s; warm: its read waited behind the 8-read limit until 13.6 s vs
  7.4 s for A's roads), while NVDB object building took the main thread (6 of 10 s in the profile window). Meanwhile each
  tile's SR16 forest, map features, NVDB surfaces, signs, lights and signals landed and `QueueOverlay` applied each piece
  at once: forest with trees and houses before the roads, then everything again when the roads came (167 "applied" lines,
  29 forest-only, houses built twice in up to 12 tiles). In A the roads usually came first, so the same race stayed hidden
  (A too had 5–17 forest-only applies and up to 7 rebuilt houses per run).
- Changes: (1) `BundleSource.Layers` asks every layer dictionary of a cell at once before awaiting any. (2)
  `GameController.QueueOverlay`: nothing of a tile is applied before its roads have landed (`d.Roads != null`), at most
  `RoadsWait` = 30 s from the overlay's first try and not while the Overpass breaker is open (then as before). What is drawn
  is unchanged (the same steps, only not before the roads); load-check shot at Tullinløkka the same as before.
- Build 14 (change 1 only), A B B A B A, cold profiles, 150 s settle: applies A 44–51 / B 59–62 (Tullinløkka), A 49–63 /
  B 42–68 (Karl Johan); first road region 11.6–12.6 s in both; heap Tullinløkka A 3.09 / 3.10 / 3.27, B 3.32 / 3.51 / 3.51 GB;
  Karl Johan A 3.06 / 3.02 / 3.01, B 3.18 / 3.18 / 3.41 GB. Outer regions could still land late (23 s), and those tiles built
  houses before their roads and again with the forest.
- Build 15 (both changes; full EditMode suite 1006: 1005 passed, 0 failed, 1 skipped), A B B A B A:

  | spot | run | heap | ready | applied | houses rebuilt |
  |---|---|---|---|---|---|
  | Tullinløkka | A ×3 | 3.10 / 3.14 / 3.07 GB | 89 / 91 / 86 s | 36 / 36 / 36 | 0 |
  | Tullinløkka | B ×3 | 3.44 / 3.31 / 3.44 GB | 69 / 100 / 98 s | 36 / 36 / 36 | 0 |
  | Karl Johan | A ×3 | 3.09 / 3.03 / 3.10 GB | 52 / 52 / 52 s | 36 / 36 / 36 | 0 |
  | Karl Johan | B ×3 | 3.17 / 3.27 / 3.22 GB | 58 / 58 / 58 s | 36 / 36 / 36 | 0 |

  Every run now applies each tile's overlay once (36 for 36 tiles, both bundles) and the order no longer varies. Karl Johan
  B median 3.22 GB (was 3.20, A 3.09). Tullinløkka B median 3.44 GB (was 3.49–3.55): better, but over the ~3.2 GB target.
- What is left at Tullinløkka is content, not order: with identical apply sequences B's managed heap expands earlier (B passes
  1.5 GB at ~41 s, A at ~48 s, during the region decode and network build), and the gap of ~0.25–0.35 GB holds to the end
  (the last grows in both are per-tile sign meshes after the start, `SignLayer.StepBuild`). Next levers, not done here: the
  road regions' decode builds a full `List<object>` of element dictionaries (`BundleSource.OsmElement`, +3 000 `roadx`
  elements per central region) before `OverpassSource.Parse`; decoding the GTND layers straight into `RoadGraphData` would
  remove that peak; then the areas' per-tile meshes and ground patches.
- Measurement: `scratchpad/roadtypes/m14/run.sh` (build 14 → `m14/b14`, build 15 → `m14/b15`), `m14/sum.py`.

## Heap round (coordinator: Tullinløkka B ≤ ~3.2 GB, Karl Johan B not worse), 2026-12-12
- Profiled first (temporary probe build, not kept: `GC.GetTotalMemory` per frame and per `FrameProbe` section, managed heap /
  native allocated / native reserved every 2 s, the "used" value right after each GC = the live managed set, and counts of
  the retained junction patches and region data). Tullinløkka, build 16, one A and one B: managed heap 1.35 vs 1.57 GB,
  native reserved 1.59 vs 1.72 GB; live managed after loading ~1.03 vs ~1.14 GB, native allocated 1.39 vs 1.45 GB.
- Where the bytes went:
  - The element dictionaries (`BundleSource.OsmElement`) are a transient peak, but not the binding one: the 29 feature answers
    of the start area are built and parsed in one frame (~300 MB in A and B alike, managed heap 0.19 → 0.48 GB at 15 s), the
    road regions' dictionaries 40–70 MB per frame. The later growth (40–80 s, ribbons, network, houses) set the final heap.
  - The managed heap grows in ~0.1 GB steps whenever a large array finds no free block in a frame; the grow stacks named
    `RibbonMesh.MakeMeshIt` → `mesh.normals` 7 times in B (3 in A): every tile with car parks or paths has flat parts, so
    it read and wrote back a managed copy of all its normals. Removing it alone moved B by ~0.05 GB (the next large array
    took its place): the cause was the live set, not the caller.
  - The live set: the junction ground patches (`JunctionPatch`, the car's ground and the carve, kept for every tile) held
    three `double2` + three heights per triangle, unindexed: 1.67 M triangles in A, 1.89 M in B, 95 / 108 MB, plus the
    8 m cell index (2.45 M / 3.73 M entries). The roadx region data itself is small (12 k objects, 134 k points).
- Changes: (1) `BundleSource.RoadObjects` + `OverpassSource.ParseRoads`: the road layers straight into `RoadGraphData`, no
  element dictionaries (`Parse` and `ParseRoads` share `Classify` / `AddLine` / `AddArea`; test
  `BundleRoadsParseStraightFromTheLayersAsFromTheirElements` checks both give the same ways, paths, rails and areas).
  (2) `RibbonMesh.MakeMeshIt`: flat normals set through `Mesh.AcquireReadOnlyMeshData` / `SetNormals(NativeArray)` (test:
  the car park's area vertices point up). (3) `JunctionPatch` indexed (`Tri` + corners once; `RoadGraph`, `RibbonMesh.Emit`,
  `RibbonMesh.Gaps`): B's patches 108 → 47 MB, A's 95 → 41 MB; live managed B ~1.14 → ~1.09 GB, A ~1.03 → ~0.96 GB.
  What is drawn and the car's ground are unchanged (the same triangles and corner values); bake format unchanged.
- Build 19 (all three; the probe code was in the build but off without `&probe`), A B B A B A, fresh profiles, 150 s:

  | spot | run | heap | ready |
  |---|---|---|---|
  | Tullinløkka | A ×3 | 3.27 / 3.45 / 2.95 GB | 85 / 85 / 85 s |
  | Tullinløkka | B ×3 | 3.14 / 3.29 / 3.26 GB | 95 / 95 / 95 s |
  | Karl Johan | A ×3 | 2.97 / 3.04 / 3.02 GB | 51 / 52 / 53 s |
  | Karl Johan | B ×3 | 3.18 / 3.13 / 3.09 GB | 57 / 57 / 56 s |

  Control in the same session with build 15 (before this round), Tullinløkka A B A B: A 3.49 / 3.07, B 3.51 / 3.50 GB — the
  A runs vary by up to 0.5 GB today (tunnel and house-building expansions land in clusters), so A today is no tighter than
  this; B is reproducible. Tullinløkka B median 3.44 (build 15) → 3.26 GB (range 3.14–3.29), control B 3.50 → 3.26; Karl
  Johan B median 3.22 → 3.13 GB. The ~3.2 GB target is met by one of three Tullinløkka B runs, not by the median.
- Shots (B, noon, 75 s): `scratchpad/roadtypes/shots/s19/tullinlokka_s19.png` (setts square, Tullinpassasjen and its barrier,
  car park outline as in `shots/noon/tullinlokka_after.png`), `levelx_s19.png` (level crossing: the road whole, rails flush
  across, as in `noon/levelx_after.png`).
- Tests: full EditMode suite 1007 (one new): 1005 passed, 1 failed, 1 skipped (WildlifeDataTests). The failure was my new test's
  fixture (the square lacked `area=yes`); fixed, and `BundleTests` re-run: 13/13 passed.
- Next levers, not done: the 8 m triangle index of the patches (B 3.7 M entries in 154 k cells, ~45 MB); the start area's
  feature answers in one frame (~300 MB transient: meter them with `ParseBudget` or read them straight like the roads);
  native: B +60 MB allocated (area, path and rail meshes, their colliders).
