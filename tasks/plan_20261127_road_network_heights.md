# Road network per region, fitted heights (2026-11-27)

Owner-approved goal: (1) build the road network once per OSM road region (3 × 3 coarse tiles, the unit Overpass already
fetches), not per map tile, so nothing depends on tile load order; (2) replace the running-mean grading plus junction
easing by a least-squares height fit over each region's network. Concept doc §1, §4, §8: one canonical network, one
centre line / height profile / station system per way; tiles only cut ribbons and carve from it.

## Today (87fbac9)
- `RoadGraph.SetTileSteps` grades every way that reaches into the padded tile from *the tile's* data: plan line
  (`SmoothPlan`: pins and chain context from the tile's `nodeCount` / `wayEnds`), 5 m resample, coarse ground of the
  *loaded* tiles (`known`, `HoldKnownGround`), `SmoothRoadHeights` (3 × ±60 m mean, pinEnds), then `EaseOntoNodes`
  (take the height of ways graded *earlier* at shared nodes) and `EaseOntoJunctions` (conform within another road's band).
- Order dependence: the tile's subset of ways decides pins and chain context; grading order decides who eases onto whom;
  `Regrade` / `FollowAtNodes` / dirty tiles / `Rebuild` repair it afterwards (cascades). Measured symptoms: joint gaps,
  "tile tables disagreeing" (two tiles build different junction tables for one node).

## Design
### Region network (`Roads/RoadNetwork.cs`, new)
- Input: the region's Overpass answer (every way that intersects the region, full geometry) and a ground function.
  Topology for every node *inside* the region is complete in that answer (every way through the node intersects it).
- **Pieces**: each way is cut where its raw polyline crosses a region border (point X). A region owns the pieces inside it,
  so every junction node is solved by exactly one region, with complete topology.
- **Plan line** per piece: `SmoothPlan` as today (pins, chain context, rings), X kept as an end. Samples per *section*
  between anchors (pinned nodes, X, way ends), ≤ 5 m apart: every shared OSM node is a sample, exactly on the node.
- **Stations**: S = raw OSM arc length at the section's start anchor + plan arc × (raw/plan section length): one station
  system per way from raw data, identical whichever region computes it; S at the last sample = WayLength = raw length.
- **Fixed profiles** (hard constraints, not fitted): tagged bridge ways and tubes get their profile from the existing
  deck / tube grading, computed over the way's whole raw polyline (deterministic in every region) and read at S; spans
  found from water inside a piece keep the existing per-piece deck grading. Decks: ground → BridgeRaw → SmoothRoadHeights
  → ApplyProfile (unchanged code). Tubes: `Tunnels.Profile` between `PortalY` portal heights (ground only: the road
  meets the tube at the portal height, no more "tube follows the road" regrade).
- **Border pins**: the height at X is the 1-D fit of the way alone over its raw polyline within ±300 m of X (same weights,
  ground read through one function), so both regions pin X to the same value.
- **Fit** (`Roads/NetworkFit.cs`, new): minimise Σ wᵢ (hᵢ − gᵢ)² + Σ λ(class) (second difference)², with
  - one variable per shared OSM node (exact equality: the samples of all ways at the node *are* the same variable),
  - fixed values (decks, tubes, X), sea floor clamp on g (`MinGradeGround`), EndGround / PortalEnds on way ends kept,
  - junction plateaus, one way: a minor road's samples on an outranking road's flat band near a node they share are pulled
    onto that road's first-fit height (where already within 1.5 m), then fitted again — replacing `EaseOntoJunctions`.
  Solved exactly: chain samples between "separators" (nodes, their neighbours, fixed neighbours) eliminated by banded
  Cholesky (Schur complement), the separator system by LDLᵀ in minimum-degree order, then back-substitution. No
  dependencies, single thread, in 4 ms steps (`WorkBudget` + a step stopwatch).
- Covered flags (rank rule `UnderAnother`), sight flags and node lists are computed in the network, from region data only.

### Ground for a whole region
- Raw coarse DTM tiles (8 m, the same requests and cache entries as the world's coarse tiles), fetched for the region's
  3 × 3 coarse tiles plus the ring around (border pins look 300 m across) and for every coarse tile a tube of the region
  passes (portals, subsea flags). Read by the tile that holds the point (never two copies of one point), not stitched: the
  result does not depend on which world tiles are loaded. Fetched when the region's roads are asked for, so it lands
  with them; decoded in the DEM source's budgeted bands.

### RoadGraph per tile
- `SetTileSteps` no longer grades: it takes the pieces of the networks of the 1–4 regions its padded box touches and cuts
  runs (surface, width, segments, links, runs) as before. `graded` / `nodeWays` stay as per-way views (surveys read them).
- Removed (made dead): `EaseOntoNodes`, `EaseOntoJunctions`, `FollowAtNodes`, `Dependents`, `easedBy`, `Regrade`, dirty
  tiles, `Rebuild`, `TakeDirtyTiles`, `known` / `Unknown` / `HoldKnownGround`, GameController's dirty loop and the wait for
  the neighbours' DTMs (grading no longer reads tile ground).
- `RoadGraph.SetTile(key, data, ground)` keeps working for tests: a region without a network gets one from `data`.
- Networks are kept while a tile uses them, plus a few more (LRU); a rebuilt network is identical (deterministic).

### Not changed
Road widths (NVDB), junction polygons and markings, `StageRoute`'s own grader.

## Known limits (accepted, documented)
- Water found from the map (untagged bridges) uses the DTM sea and the water already built: not region-canonical.
- A tube or bridge split into several ways is chained only within one region's answer.
- A node exactly on a region border is pinned from one side and solved on the other (cm-level, never seen).

## Tests (EditMode)
- Load-order independence: tiles in two orders (and a region rebuild) → identical runs (P, RoadY, S), segments and junction
  tables at a junction on a tile border.
- Shared node heights exact (< 1 mm) on a sloped T / X network.
- Bridge decks unchanged (deck samples equal the existing deck grading).
- Fit within bounds of the ground on flat and steep synthetic roads; hairpin kept (plan through the apex, heights follow).
- Region border: pieces meet at X with one position, height (< 1 mm) and station.

## Acceptance
EditMode + PlayMode green; PreviewJoins live survey (spots20) before/after for Drammen and Lillehammer: joint gaps, mouth
gaps, tables disagreeing, z-fight, overlap, fallback, |ribbon − car ground|, carve depth, max grade, build time (top-8
worst BuildSteps step, budget 20 ms) and region solve time; sheets 87fbac9 | new | map.

## Steps
- [x] Baseline survey at 87fbac9 (+ profile stats in PreviewContinuity, temporary bench corpus hook)
- [x] NetworkFit solver + unit tests
- [x] RoadNetwork (pieces, plan, stations, fixed profiles, pins, ties, fit, covered, sight)
- [x] RoadGraph per tile from networks; remove easing / regrade machinery
- [x] Region ground + GameController orchestration
- [x] Adapt existing tests; new tests
- [x] EditMode + PlayMode; live survey; bench; sheets
- [x] Docs drafts, lessons

## Review (2026-11-28)
- EditMode 494/494, PlayMode 37/37. Survey spots20 + hairpin2 + steep, 87fbac9 → new (Drammen / Lillehammer): junction z-fight
  2134→1844 / 2022→1543, mouth z-fight 485→400 / 412→274, joint gaps 137→129 / 58→46, real table disagreements 11→7 / 6→5,
  fallback 0.7→0.2 / 0.5→0.1 %, continuity gaps 109→13 / 48→8, node joints 53→4 / 47→0, |road − ground| p99 3.85→1.74 / 4.61→2.00 m,
  grade p99 (25 m) 21.6→17.9 / 21.4→19.9 %. Worse: surface steps Lillehammer 146→180 (Drammen 233→148), ribbon/car > 5 cm 119→319 /
  693→1084, carved terrain above the ribbon (CPU) 564→634 / 579→939.
- Tie design took three rounds (both ways → one way by rank; band + 6 m → band; coupling → one-way pull onto the first fit), each found
  by a sheet (x_four, Lillehammer w00/w04) after the totals looked fine.
- Region build: ≤ 1.4 s work for the densest region (97 k samples), fit ≈ 0.2 s; steps p95 5–7 ms, largest non-GC step 10–12 ms warm.
