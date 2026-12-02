# Plan: baked tracks (2026-11-30)

_Status: APPROVED (owner, 2026-12-02): go for phase 1. Phase 1 landed (see Review)._
_Decisions (owner, 2026-11-30): tracks are baked inside the game, not in the Unity Editor; bake only, with no route editing._
_Decision (owner, 2026-12-02): warn above 500 MB per route (BUILD TRACK asks first); no hard cap beyond the quota check._

Source paths are under `unity/Assets/_Rally/`.

## Goal
A saved route in MY ROUTES gets **BUILD TRACK**. The running game builds the route's corridor once, with the same code it
streams with and a progress bar. It stores each finished tile as one versioned binary record. Racing that route
restores the tiles instead of building them. Endless mode, free drive, unsaved routes, the far view ring and tiles off
the route keep the live path.

## 0. What baking fixes and what it does not
- **Fixed for corridor tiles**, from the survey `new4_dram` (editor, 200 km/h, 120 s):
  - signs 18.5 s (paint 8.4, reseat 7.1, build 2.4; 195 of the 314 frames over 33 ms);
  - verges 3.2 s, carve 2.0 s;
  - the splat as one 187 ms step;
  - about 35 s of the 52.8 s start spent building the start's roads.
- **Not fixed:** about 4.4 ms per frame in `world.update` outside any probe, and `markers` 0.8 ms per frame. Those are
  handled by the separate speedups work.

## 1. What to bake per tile
- **Bake set:** coarse tiles under the line plus their 8 neighbours, and fine tiles in `RouteTiles.Along(line).Fine`
  (±100 m).
- **Load set while baking:** `RouteTiles.Coarse` (4700 m, already downloaded and pinned). A tile is captured only once its
  neighbours are complete.
- **Assemblies:** Rally.World cannot reference Rally.Roads. World codecs go in Rally.World, road codecs (`RoadPolyline`,
  `JunctionPatch`) in Rally.Roads, and the record assembly and bake driver in Gameplay.

### Coarse tile chunks
| Chunk | Live today | Baked load |
|---|---|---|
| HGT0 base DTM 257² | SetBase → Stitch → UploadSlice | mm int32 row-delta → `Base`, UploadSlice, no stitch |
| HGT1 carved − base (mm), MASK | CollectSegments → CpuCarver | delta onto base → `Heights`/`Mask`, UploadHeights (compute path: staging RFloat + CopyTexture) |
| SPLT splat, splat2, cover (Color32 128²) | LandcoverSplat.Build (187 ms) + Budget | reinterpret → UploadSlice ×3, rerun the cheap Budget (density setting) |
| COVR CoverRaster | view.Cover (actor spawn rules) | raw bytes |
| ROAD runs | RoadNetwork.BuildSteps + SetTileSteps | `RoadGraph.SetTileBaked`; factor `RegisterRun` out of `Flush()` so both paths register runs the same way |
| JNCT junction patches (car ground, kerb carve) | LastJunctionSurfaces → SetJunctionSurfaces | decode → SetJunctionSurfaces |
| RIBN ribbon (56 B/vertex, 2 submeshes) | RibbonMesh.BuildSteps (union, RecalculateNormals) | generic mesh codec, normals stored |
| BRDG / TUNL | BridgeMesh / TunnelMesh + MeshCollider | mesh codec; **the collider still cooks at load** |
| WATR | Water.Build / BuildMeshes | lakes, rivers and two meshes → CreateTileObject |
| BLDG | Buildings.Build + MeshCollider | mesh + FootprintBox, rings, pads; collider attached lazily near the car |
| SIGN posts | SignPlacement + SignCatalog → SetTile; paint; reseat each frame | posts with plates and resolved zone km/h; faces from FACE records; mesh still built live; frozen tiles skip Reseat |
| LITE, SGNL, SPDL | placements; SpeedLimits read by speed cameras | lists; SPDL goes into a stub `TileOverlay` |
| VERG plants per 64 m cell (≤300 m from the line) | VergeBuilder.Build, 7 ms per cell | raw VergePlant + deflate; `VergeLayer.Baked(cell)`, never invalidated |

- **Trees stay live:** scatter is cheap and deterministic from the baked cover, heights and mask.
- **Fine tiles:** HGT0, HGT1 and MASK only.
- **Shared `FACE:{SignAtlas.KeyOf}` records:** painted RGBA32 pixels, loaded with a new `SignAtlas.AcquirePainted`.
- **Stays live:** car ground queries (against the restored data), RoadGround, actors, speed cameras, the signal cycle,
  RedLightWatch, tree scatter/render/colliders, verge, sign, light and signal meshes, fades, clipmap tables, tunnel holes,
  floating origin, StageRoute, RoadArrow, FinishGate.
- **Mesh codec:**
  - Capture: `Mesh.AcquireReadOnlyMeshData` (attributes, vertex bytes, u16 or u32 indices, submeshes, bounds), single
    stream asserted.
  - Load: `AllocateWritableMeshData` → SetVertexBufferParams → CopyFrom → SetSubMesh(DontRecalculateBounds) →
    `ApplyAndDisposeWritableMeshData`.

## 2. Format
- **Store:** a separate IndexedDB database `rally-bakes`, store `records`, in a new `Plugins/WebGL/bake.jslib` (listing
  with `getAllKeys`). Not the GeoCache store, because:
  - `RallyIdbList` reads every value (lessons 2026-11-23);
  - bakes belong to routes and must not be LRU-evicted;
  - no version bump on `rally-cache`, which the JS game shares;
  - quota is still counted by `GeoCache.BudgetFor`.
- **Backends:** `IBakeStore { Get, Put, Delete, Keys(prefix) }` with Idb, File (editor and surveys) and Memory (tests)
  backends, in `Runtime/Geo/Cache/BakeStore.cs`.
- **Keys:**
  - `{routeId}/C{i}_{j}` and `{routeId}/F{i}_{j}`, per route, because `Stitch` depends on load order;
  - `{routeId}/manifest`: format, generator, hash of the line, date, tiles with size, CRC and captured flag;
  - shared `FACE:{key}`.
- **Record:**
  ```
  "GTNB" | format u16 | generator u32 | kind u8 | pad u8 | i i32 | j i32 | createdMs f64
  chunkCount u16 | TOC {fourcc u32, codec u8, rawLen u32, storedLen u32}×n | crc32 u32 | body
  ```
  - Each chunk is deflated separately, so loading can go one chunk per step.
  - The CRC is checked before anything is applied.
- **Versions:**
  - `BakeFormat.Version` (the byte layout) and `TrackBake.Generator`, bumped when any producer's output changes.
  - The golden test `BakeGeneratorTests` hashes a fixture tile's record and fails with "bump TrackBake.Generator".
  - A different generator in the manifest makes the whole route race live; old and new generators are never mixed.
- **Floating origin:** geometry is stored tile-local, UTM points as doubles, never Unity world coordinates.
- **Compression:**
  - Managed DeflateStream (proven in the WebGL build); Fastest while baking.
  - Heights in mm with row deltas.
  - Pooled scratch buffers.
- **Estimated size: about 3–8 MB per km rural, more in towns, so 150–400 MB for a 50 km route.**
  - That is 3–6× the raw pinned download, and the ribbon dominates.
  - Measured in phase 2 from per-chunk logs and `-previewBake` → `bake.txt`.
  - If too big, in this order: a byte-shuffle filter before deflate, then mm-delta positions, then ribbons only for
    route tiles.

## 3. The bake step
1. Download the route first if it isn't (`StartDownload`).
2. **Quota check:** km × MB per km (default 6) against `IdbBackend.Room()`. If it doesn't fit, refuse with a row note.
3. **Bake mode** (`GameController.Bake.cs`): `LoadFromQuery` with `baking = true`, no car and no start buffer, one world
   at a time.
4. **Cursor:** a cursor along the line stands in for the car. `TileWorld.RoadPointsOverride` feeds the line's points,
   and `TileScheduler.Filter` limits tiles to the load set. `WorkBudget` gets 200 ms per frame. The camera shows the
   cursor from above.
5. **Determinism gates (bake mode only):**
   - (a) a tile's roads wait until every overlay lane has answered or failed. Today the ribbon reads NVDB signs only if
     they landed first.
   - (b) features, signs, lights and signals wait until all 8 neighbours have `RoadsIn`.
6. **Capture** (pure predicate in `Gameplay/TrackBake.cs`):
   - k and its 8 neighbours are complete;
   - nothing overlapping k's padded box is recarving or banded;
   - no overlay is pending.

   Fine tiles: their parent and the parent's neighbours are complete. Capture uses `TileWorld.CaptureTile` (TileWorld
   made partial: `TileWorld.Bake.cs`), plus ribbons, bridges, tunnels, `tileLines` (kept in bake mode),
   `JunctionSurfacesOf`, `signs.PostsOf` plus faces (`Atlas.PaintAll`), lights, signals, speed limits and verge cells
   (`VergeBuilder.Build` called directly). At most 2 writes in flight.
7. **Advance:** 256 m steps once the nearby bake tiles are captured. A tile with no answer after N minutes is marked
   failed and the bake ends **partial**. Captured tiles reload from the bake within the same session.
8. **UI:**
   - `SavedRoute.TrackStatus` ("", building, built, partial, stale, cleared), TrackDone, TrackTotal, TrackBytes and
     TrackGenerator, persisted; old JSON reads as "".
   - The row reads "track built, 210 MB". While baking: "BUILDING TRACK 37 % · coarse 12/30 · fine 140/380 · 3:20 left"
     with CANCEL. The ETA comes from the last 8 captures.
9. **Cancel and resume:** the manifest is written on cancel and every 10 captures; BUILD TRACK again resumes from the
   first uncaptured tile.
10. **Time:** about 4 s per km in the editor and 10–15 s per km in WebGL, so about 8–12 min for 50 km. Measured in
    phase 6.
11. **Lifecycle:**
    - Deleting a route deletes `{routeId}/*`.
    - CLEAR also clears bakes and sets status "cleared", because falling back to live needs the raw cache.
    - `RefreshBudget` after a bake.
    - A different generator or line hash shows "track out of date (game updated): BUILD TRACK again".

## 4. Racing from the bake
- **Index:** `BakeIndex` (the captured keys from the manifest) is set only for a saved route with a current bake.
- **`OnTileNeeded`:** if the key is captured, Get → check magic, format, generator and CRC → a stepped `ApplyBaked`.
  Road-region prefetch, DEM and overlays are skipped for that tile. A missing or corrupt record logs a warning, marks
  the track partial and takes the existing live path (the raw data is pinned).
- **`ApplyBaked` steps:**
  1. `world.OnTileBaked` (heights, mask, upload, ready; tile **frozen**);
  2. splat, cover, budget, water, buildings, scatter queued;
  3. `SetTileBaked` and junction surfaces;
  4. ribbon, bridge and tunnel objects;
  5. signs with baked faces, lights, signals, stub overlay, verge cells;
  6. shown at once;
  7. `rates.RoadWork` and `TileDone`.
- **Frozen tiles:** skip recarve and Reseat, and verge cells are never invalidated. Live neighbours stitch to the frozen
  edges.
- **Start buffer:** no new rules. A small W makes R much larger than V, so B ≈ Lmin; expect the start screen in seconds.
- **Off the corridor:** live, as today.

## 5. Phases (each lands on its own with tests green)
1. **Store, format, terrain:** BakeFormat with CRC, HeightCodec, IBakeStore backends and bake.jslib,
   CaptureTile/OnTileBaked for heights, mask, splat and cover, frozen recarve.
   - Tests: format round trip and CRC, height codec ≤ 0.5 mm, stores, terrain restore compared on a 64×64 grid,
     frozen tile ignores recarve.
2. **Meshes and roads:** MeshCodec, RoadBake, `RegisterRun` and `SetTileBaked`, water and building codecs, size logs.
   - Tests: byte-equal meshes; the restored RoadGraph gives the same Nearest, JunctionSurfaceAt and carve segments;
     WaterAt and FootprintPush equal; golden generator hash.
3. **Signs and instances:** FACE plus `AcquirePainted`, SIGN/LITE/SGNL/SPDL/VERG codecs, the verge Baked hook, reseat
   skip.
   - Tests: face pixels and sign vertex hash equal, verge immunity.
4. **Bake step and UI:** GameController.Bake, TrackBake helpers, SavedRoute fields, row button and progress.
   - Tests: bake set ⊂ RouteTiles.Coarse with a margin; capture predicate; manifest; old JSON.
   - PlayMode: a bake completes; cancel at 40 % then resume gives the same keys and hashes.
5. **Race path:** BakeIndex, the OnTileNeeded branch, ApplyBaked, fallback, stale handling.
   - PlayMode: > 90 % of corridor tiles from the bake; HeightAt, SurfaceAt and WaterAt along the line equal live within
     1 mm; corrupt record → live; bumped generator → fully live; car 3 km off-route → live tiles.
6. **Survey and docs:** `-previewBake` in PreviewStream/PreviewShots, survey before and after (Drammen and Lillehammer
   routes, CPU carve, editor numbers), the owner checks WebDev in Chrome (build, reload, drive offline), then
   ARCHITECTURE, CHANGES and lessons.

## 6. Risks and open questions
- **WebGL memory:** add a decode gate (≤ 16 MB inflated per frame); check with MemoryProbe.
- **IndexedDB quota:** limits differ per browser. Decided 2026-12-02: warn above 500 MB per route (estimate from km × MB/km), refuse only when the quota check fails.
- **MeshCollider cooking** can't be baked: attach colliders lazily near the car and measure in WebGL.
- **Determinism:**
  - gates (a) and (b) close the known order dependencies;
  - Stitch stays order-dependent, hence records per route;
  - statics (`NodeControl`, `LastJunctionSurfaces`) are read right after each build;
  - open: is the carve complete at the bake set's outer edge without the outer ring shown? A phase 1 test answers this.
- **Junction seams:** union decisions are per tile and region networks are order-independent, so seams hold when the
  generator and inputs match.
- **Drift between the two paths:** only producers are skipped and consumers are shared. The golden hash and the
  live-vs-baked PlayMode test catch drift. Add an "ApplyBaked checklist" to CONVENTIONS for new per-tile features.
- **The far ring stays live:** if `.ov.*` still shows in the worst frames, widen the bake set by one ring.
- **Sign mesh still built live:** bake it later if `.signs.build` stays in the worst frames.

## Things in the code that make baking hard
1. Ribbon markings depend on whether the signs landed first.
2. Buildings, Budget and the placements read whichever roads are loaded.
3. Stitch depends on load order.
4. TileView is private, TileWorld is not partial, and the per-tile lines are a local.
5. World cannot reference Roads.
6. Static RibbonMesh state.
7. Atlas UVs come from runtime packing.
8. PhysX cooked data can't be stored.
9. On the compute path, UploadHeights is a no-op.
10. RallyIdbList reads values.
11. Speed cameras read the overlay's SpeedLimits.
12. Verges are invalidated by events.
13. Reseat runs every frame.

## Review
### Phase 1 (2026-12-02): store, format, terrain — landed, no user-visible change
- **Built:** `World/BakeFormat.cs` (`BakeChunk`, `BakeHeader`, `BakeFormat.Write`, `BakeRecord.Parse` / `Chunk`, `Crc32`),
  `World/HeightCodec.cs`, `Gameplay/TrackBake.cs` (`Generator` only), `Geo/Cache/BakeStore.cs` (`IBakeStore`,
  `MemoryBakeStore`, `FileBakeStore`, `IdbBakeStore`), `Plugins/WebGL/bake.jslib` (`rally-bakes` / `records`, out-of-line
  keys, `getAllKeys` over a key range), `World/TileWorld.Bake.cs` (`CaptureTile`, `OnTileBaked`, `KeepBakeData`),
  `TerrainTile.Frozen` / `SetBaked`, `TileAtlas.UploadComputeSlice`. `TileWorld` is partial; `UploadSplat`, `SetClimate`
  and `Shown` were factored out of the live path so the restore shares them.
- **Tests:** EditMode 550 / 550 (537 before + 13): `BakeFormatTests` (round trip, every header/TOC byte and body samples
  flipped → refused, torn record, other format, zlib CRC vector, heights ≤ 0.5 mm + float step, carve delta exact to the mm),
  `BakeStoreTests` (memory, file, Idb outside the browser), `TerrainBakeTests` (coarse + fine tile restored and compared on a
  64×64 grid: base, carved, `HeightAt` ≤ 0.6 mm, mask and cover exact, re-capture byte-equal; capture refusals; frozen tiles
  ignore `RecarveWithin` / `QueueRecarveWithin` / `Carve` while a live tile carves the new road; carve at the edge).
  The WebGL player scripts compile (`PlayerBuildInterface.CompilePlayerScripts`, WebGL target).
- **Deviations:**
  - `BakeFormat` and `BakeChunk` live in Rally.World, not Gameplay: World (and in phase 2 Roads, which references World)
    produce chunks, so the chunk type must sit at or below World. The record *assembly* (which chunks make a tile) stays for
    Gameplay (phase 4). Only `TrackBake.Generator` is in Gameplay now.
  - HGT1 is stored as mm(carved) − mm(base) (each side rounded), so the restored carve is exact to the millimetre over the
    restored base rather than accumulating two roundings.
  - Splat capture needs CPU copies the live path never kept: `TileWorld.KeepBakeData` (off by default, bake mode turns it on)
    keeps splat/splat2 per coarse tile; the cover comes from the existing CPU copy (`tile.Cover`, after the tree budget, which
    rewrites only alpha and is rerun on restore).
  - **Compute path:** the carve mask lives only on the GPU there (the CPU `Mask` stays zero), so `CaptureTile` refuses live
    tiles on the compute path for now; phase 4 must read the mask back (AsyncGPUReadback of the `Mask` slice) before capture.
    The compute-path restore (staging RFloat + CopyTexture into the random-write arrays) is written but not exercised by tests
    (EditMode runs with no compute).
  - No pooled scratch buffers yet (one allocation per chunk); revisit with the phase 2 size/time logs.
- **Open question answered (carve at the bake set's outer edge):** not complete on the tile's own. A tile's carve reads roads
  via `IRoadQuery` over its box (+12 m coarse) — whatever the road graph holds — and the house pads of its 8 coarse
  neighbours, which exist only once a neighbour's DTM *and features* are in `TileWorld`
  (`TerrainBakeTests.CarveAtTheEdge_DependsOnTheNeighboursHousePads`: a house 5 m inside the east neighbour changes the
  tile's last columns when that neighbour loads). So the capture predicate must require all 8 neighbours to have
  `FeaturesIn` and their roads in, including the ring outside the bake set (it lies inside `RouteTiles.Coarse`: ring 2 is
  ≤ 4096 m from the line, the load set reaches 4700 m). Fine tiles take pads from their parent's 3×3 coarse block, so the
  same holds for them.
