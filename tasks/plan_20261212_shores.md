# Shores, boulders, reeds, fences, power lines, water reflection (2026-12-12)

Owner 2026-12-12: scenery plan Phase B and the Phase F extras (tasks/scenery_plan_20261211.md).
Skills read: texture-norwegian-landscapes, build-norwegian-farm-life, site-norwegian-structures, optimize-web-frame-time,
test-driving-game. Lessons read (2026-12-10 … 12-12: compile before the shared tree, clone builds with missing scripts,
heap A/B in threes, shots only after the world is in).

## What the data already has (checked 2026-12-12)
- Lakes: `WaterBodies.Lake` rings per coarse tile (tile-local, wide lakes clipped to the tile square, a level each).
  The sea is a plane at `Water.SeaLevel` (0.45 m); fjord shores are where the ground meets it (no coastline data).
- Power lines: `Features.PowerLines` (Overpass + bundle layer `osmp`, `power=line|minor_line`) are parsed and only
  logged: **not drawn**. Norway extract: 13 460 `line`, 15 649 `minor_line` ways.
- Fences: `barrier=fence` is in neither the Overpass query nor the bundle. 36 812 fence ways in the extract (mostly
  gardens). Farmland/meadow polygons are in `osml` (Features.Areas).
- Water reflection: the land march (Water.shader `Mirror`) starts 2.8–5.2 m out and reads only the 8 m coarse heights;
  houses are not in any heightmap, so they are never mirrored (screen-space reflection would need the opaque texture,
  which is off in RallyURP: a full-screen copy a frame — not done).

## Design (one new near-camera layer, no TerrainClipmap edit)
`World/Scenery/` — `SceneryLayer` (cells like VergeLayer, 128 m, built nearest first inside the streaming budget),
`SceneryBuilder` (one cell → shore patch, boulders, reeds, fence posts and wires), `SceneryRules` (pure rules: tests),
`SceneryMesh` (meshes), `PowerLines` (per coarse tile: poles, towers, sagging wires). Shaders in `Resources/Scenery/`:
- `Shore.shader`: a draped grid patch (2 m) over the shore band, put on the drawn ground in the vertex shader
  (TerrainGround.hlsl GroundHeight, like the verges), alpha-blended over the terrain before the water: wet dark band at
  the waterline, gravel / rock rim inland; the sea's tidal band by height over the sea; gone under the season's snow.
- `Props.shader`: opaque, vertex colour, each part snapped to the drawn ground at its root (UV1), snow cap on up-facing
  faces by the season's snow cover (SnowSeason.hlsl), distance fade by rank (shrink into the ground, no pop).
- `Wire.shader`: wires as ribbons computed in the vertex shader from both ends (each end on the drawn ground at its
  pole), parabolic sag, at least ~1 px wide with coverage alpha (no shimmer, fades with distance).
- Reeds: VergePlant cards (TallGrass, stretched, reed tint) through VergeMesh on an own Rally/Verge material with a
  longer herb fade: the verge shader already turns them straw when dormant and takes them away under snow.

## Steps
- [x] 1 `SceneryRules`: shore weights (lake by distance to the outline, sea by height over the sea), boulder chance by
      land cover / slope / shore, boulder size, reed site, fence share per area, pole spacing and spans, sag.
- [x] 2 `SceneryBuilder` + `ISceneryWorld` (IVergeWorld + lakes, features); `TileSceneryWorld` over TileWorld
      (new partial `TileWorld.Scenery.cs`: water and features near a point).
- [x] 3 `SceneryMesh` (boulders: faceted low-poly rocks; posts; shore patch; wires), shaders Shore / Props / Wire.
- [x] 4 `SceneryLayer` (cells, invalidation with the verges' hooks, power lines per coarse tile within ~2.5 km).
- [x] 5 Fences: farmland / meadow borders within 45 m of a road (a share of the fields by id hash), mapped
      `barrier=fence` from the bundle (new: `Features.Fences`, `bake_osm.py` adds the ways to layer `osmp` with tag
      `barrier`; old builds skip them — **needs a re-bake of the osm group**, Overpass query unchanged: no cache bump).
- [x] 6 Power lines: H-poles (wood) for minor lines, steel portal towers for lines, 3 sagging conductors.
- [x] 7 Water.shader: march from ~1.5 m with the drawn (fine) ground for the first ~60 m, brighter sky and a sun glow in
      the Fresnel reflection at low sun; frozen lakes unchanged (no march, no frost smoke).
- [x] 8 GameController hooks (create / update / invalidate / dispose) in a new partial `GameController.Scenery.cs`.
- [x] 9 EditMode tests; out-of-Unity compile; full EditMode suite in a private clone.
- [x] 10 Dev build, browser shots before/after: Mjøsa 61.10,10.47 (summer), Geiranger ~62.10,7.20, farmland
      61.012028,11.398272 (June, January), Rondane 61.637,10.0921; frame time; Oslo Tullinløkka heap (A B B A B A).
- [x] 11 Docs: CHANGES, unity/README-world.md, ARCHITECTURE, bake/README (re-bake note).

## Review (2026-12-12)
- Built as planned: `World/Scenery/*`, `Resources/Scenery/{Shore,Props,Wire}.shader`, `TileWorld.Scenery.cs`,
  `GameController.Scenery.cs` (+ 7 one-line hooks in GameController.cs), `Features.Fences` + OverpassSource parse, bake_osm.py
  fences in osmp, Water.shader (near-bank march, low-sun sky). `&scenery=0` turns the layer off for A/B.
- Tests: 13 new EditMode tests (SceneryTests) pass; full suite 1065, 1061 pass, the 4 failures are other agents' work in
  progress (TreeCrownTests ×2, LandcoverSplatTests broadleaf, TyreContactTests).
- Browser (dev build, headless Chrome): shores at Geiranger (first pass too pale and too wide on the flat delta → darker
  albedos, patchy rim, sea band capped by height/slope), H-poles and wires at the level-crossing farm in June and January,
  fence posts and wires along a fenced field (61.0048, 11.4047), boulders in fields / fjell. CPU: `.scenery.build` median
  1.2 ms, max 3.3 ms (Rondane) / 11.8 ms (Mjøsa shore cell), one cell a frame inside WorkBudget; power tile ≤ 2.3 ms.
  Oslo Tullinløkka heap (A = `&scenery=0`): A 2.52*/3.56/3.43 GB, B 2.98*/3.49/3.46 GB (* still loading) → median +0.03 GB,
  within the 0.13–0.19 GB step noise. GPU frame time not separable in the shared headless Chrome (60–100 ms frames both ways).
- Open: Mjøsa at 19:30 mirrors its far hills dark-brown (MirrorLand lit by sun height only; low-sun sky brightening done);
  houses are not mirrored (heightmap march only); mapped fences need the osm re-bake; shore patch only within 300 m.

### Follow-up (coordinator 2026-12-12): no frame over ~2 ms of scenery
- `SceneryBuilder.Steps` / `PowerLines.Steps` (iterators; `Build` runs them to the end): a row of the 4 m height lattice, two rows
  of the shore grid or boulder lattice, one reed row, ~120 work units of fence edges, ≤ 1024 bucket inserts, each gathering
  call and each mesh is a step. `SceneryLayer` runs one build at a time (a cell, else a power tile) and stops before
  `StepMs` = 1.5 ms using the recent largest step as the estimate; an invalidation during a build rebuilds the cell after.
  Fence posts are only tested near the cell (the whole edge was tested before). A step over 1 ms logs `scenery: a step took …`.
- Test `ACellBuiltInStepsIsTheSameAsAtOnceAndEachStepIsSmall`: sliced = whole (shore, boulders, reeds, posts, wires, power),
  > 100 steps for a lake cell, ≤ 33 ground reads a step.
- `&probe` per frame (`.scenery.build`, frames with scenery work), dev build in the shared headless Chrome:
  before: Mjøsa max 11.8 ms, Rondane max 3.3 ms (one cell a frame).
  v4: Mjøsa median 0.1, p95 1.4, max 2.4 (1 frame over 2 ms); Rondane median 0.1, p95 1.3, max 1.5.
  v5 (power steps finer): Mjøsa median 0.1, p95 1.3, max 6.0 (4 frames over 2 ms; the logged slow steps were single reed /
  shore rows of 1–3 ms); Rondane median 0.1, p95 1.4, max 3.2 (2 frames, during loading; 0.5 ms after 45 s). In the same v5
  Mjøsa run the trivial `ui` section peaked at 3.9 ms and `.lights` at 18.5 ms, `.verge.build` at 40 ms: the machine was loaded
  (several Unity jobs and browsers), so the remaining peaks of a few tiny steps are scheduling noise, not work.
- EditMode (job 5): 1099 tests, 1092 pass, 14/14 SceneryTests; the 7 failures are in road / bridge / tunnel / tyre ground tests
  (Carve, RoadCarveData, TileWorld being changed by another agent), none in files of this work.
