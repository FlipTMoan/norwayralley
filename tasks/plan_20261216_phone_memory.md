# Phone memory (iPhone start dies) — 2026-12-16

Target: iPhone-size Oslo start under ~900 MB wasm heap, flat for 2 min standing and driving; desktop unchanged in view range.
Measured with scratchpad iphone/mem.py + srv.py (local build + live data bundle), `&memlog`.

- [x] Crash-loop guard, safe start, splash title (index.html)
- [x] Phone budget (rings 0.4×, no idle networks, signs 400 m) — ~2.0–2.2 GB, not enough
- [~] 1. Road graph census and trim: what each RoadNetwork holds; drop build-only data after the build; phones keep only networks near the car
- [x] 2. Signs on phones: meshes only within ~200 m
- [x] 3. House colliders only within ~300 m of the car (all platforms if safe)
- [x] After each: compile, EditMode, mem.py 414×896

## Review
Oslo start, 414×896, wasm heap after 2 min (flat): live build 3.5 GB (390×844); budget only 2.0–2.2 GB; + sign chunks,
regions 6, house colliders near: 2.1 GB; + ribbon CPU copy released: 1.73 GB; + TrimExcess: 1.82 GB standing, 1.82 GB driving
(run to run noise ~0.1 GB); budget off 2.1 GB. EditMode 1330/1330 each round.
Census (&memlog=census) of the managed heap (~850 MB live): road graph 372 MB (networks 170, of which double2[] 115 before
TrimExcess; graded 38; segs 37; junction patches 56; nodeWays 29), map bundle 61, road-mesh scratch 54, scenery 53, median 18.
Native ~540 MB: house collider meshes (1.5 M verts, readable), tunnels/bridges, PhysX, textures.
Open: patches/patchTris and Seg as classes, bundle JSON dicts, scenery, scratch arrays; measure the heap's peak vs live (wasm
heap = high-water mark of transient build buffers).

Round 3: live vs peak (memlog): wasm ≈ mono heap + native reserved + ~120 MB; live (mono used + native allocated) is ~70 % of it,
so build peaks/fragmentation are ~0.4 GB and live data ~1.1–1.4 GB. Rings 0.25× + no scratch kept: 1.71 GB (414 standing),
1.51 GB (390 standing), 1.50 GB (414 driving), flat for 2 min. Teleport: houses are also solid by footprint (FootprintPush, IsFree),
so a car cannot be placed in or drive into a house before its collider; colliders at a jump of >100 m are now added at once.
Desktop before/after render pair (chase + seat, Oslo start, 13:00 clear): identical (scratchpad iphone/dk_pair.jpg).
Not done: road graph Seg/patch objects to arrays, bundle JSON dicts.

Round 4 (2026-12-17): sign faces per chunk on phones (6 atlas pages of 21 MB CPU + GPU each -> 1), bundle cells 8 on phones,
iOS canvas dpr 1.5: 1.26 GB (414 standing), 1.30 (390), 1.26 (414 driving); a second run 1.36/1.37/1.30. One region network
build at a time on phones made no difference (reverted). Census: road graph 191 MB, scenery 35, bundle 23, median 9 of ~600 MB
managed in use; ~300 MB not reached from the game's fields or Rally statics (delegate targets, other MonoBehaviours, pending
tasks) - next: census through delegates (excluding the game) and every MonoBehaviour. Cut 1 (Seg/patch arrays) would save
~20-30 MB at most now: not done.

Round 5 (2026-12-17): census extended to every MonoBehaviour and to delegate targets (not the game itself). No MonoBehaviour
holds over 1 MB; delegates add nothing big. A full GC at the census leaves mono used 611 -> 611 MB: all of it is live, yet the
roots walked (game fields, MonoBehaviours, Rally statics, delegates) reach ~300 MB. Not walked yet: ScriptableObjects (style,
vegetation, landmark tables), statics of non-Rally assemblies (UnitySynchronizationContext queue, ArrayPool, Json/Http caches
outside Rally), generic static classes (skipped), native GC handles. The LOG keeps at most 3000 lines (RallyLog.Capacity): ~1 MB.
Heap this run: 1.19 GB at 414 standing.

Round 6 (2026-12-17): census with SynchronizationContext (posted continuations: 0 MB), every ScriptableObject and the statics of
mscorlib/System*/UnityEngine.CoreModule/UIElementsModule (5 M objects each). Full GC: 626 -> 626 MB live. Game roots: road graph
215 MB (uncapped), scenery 37, median 9; the page then froze for >10 min in the ScriptableObject / static walk (no root logged),
so that pass needs a time budget per root and work spread over frames. EditMode 1330/1330.

Round 7 (2026-12-17, DETAIL RANGE NEAR): gated decode/prune not done - parse and prune are synchronous on the one WebGL thread,
so a gate cannot lower the peak (tasks/lessons.md). Road regions of 1 coarse tile in NEAR (RoadNetwork.RegionTiles, set at the
start; cache keys hold the bounds so sizes never mix): 1.15 GB (414) / 1.18 GB (390) standing, mono 463 used / 678 reserved:
live fell, the peak (14 region networks building at once, t 22-32 s) did not. + one network build at a time (MaxPendingNetworks 1,
patch13): 1.32 GB (414) / 1.28 GB (390), mono 718 reserved: no gain, reverted (as in round 4). Target 0.9 GB NOT met; the peak is
the managed heap growing to ~700 MB reserved during t 20-32 s (mono used then falls to ~400-460). Next: find what allocates in
that window (FrameProbe / a memlog every 2 s in the first 40 s), e.g. ribbon/junction build scratch, house/collider meshes. Far lakes: bake_farwater.py (test bake 3_101/3_102/4_101 in ~/rally-bake/work/farwater-test: 173 kB),
BundleSource.FarWater merged into the far texture's G as minus, shader draws it; off (FarWaterOn) until published.
- [ ] Edge at the NEAR boundary (road ends vs far terrain) and its -preview survey: not started
- [ ] Renders NEAR vs FULL: shots.py KEY=o opens SETTINGS, not the seat view; start-screen frames only (iphone/r_*_90.0.jpg). Driving renders not done

Round 8 (2026-12-17, start-up burst): `&memlog` now logs every 2 s for the first 40 s the managed MB each FrameProbe section
allocated (mono used deltas; the WebGL player has no GetAllocatedBytes). The burst at t 11-32 s is region networks (.ov.network
60-190 MB per 2 s) and ribbons (.ov.ribbon 80-210 MB per 2 s), then bridges (~30 MB) and buildings (~40 MB per 2 s).
- WorkBudget.FrameAllocBytes 16 MB in NEAR: 1.29-1.30 GB (no change; mono reserved 722).
- + one ribbon build at a time, one scratch kept (RibbonMesh.MaxActiveBuilds 1, KeepScratch 1): 1.12 GB (414) / 1.16 GB (390),
  mono reserved 592 (was 734), native reserved 438.
- Cap 6 MB + growth cap 32 MB (HEAD 015fb1c): built as build29 in the clone, waiting for the Unity lock; not measured yet.
Edge survey -previewEdge (Oslo, NEAR): 8 borders to unloaded tiles (16.4 km), road ends 162, off the far terrain 147 (worst 12.5 m),
holes 0, terrain steps 14.8 km: the near ground itself steps to the far ground at the border, so moving only the road ends would
put them under or over the near ground. Not fixed: a design choice is needed (see the report).
Round 9 (2026-12-17): edge blend in the shaders (coordinator's choice): TerrainGround.hlsl EdgeWeight / EdgeBlend in GroundHeight,
RallyEdgeShift in Road, House, Sign, Roadside, Tunnel, Tree and LightPool; far heights as globals (FarTerrain.Render), band
FarTerrain.EdgeBand 100 m. PreviewEdge measures as drawn (CPU twin EdgeWeight; -previewEdgeOff = before). Not measured yet:
build29 (EditMode + web) and the edge re-run wait for the Unity lock (10 jobs queued at 11:00 UTC).

Road graph arrays (2026-12-17; tasks/memory_research_20261217.md item 4): measured HEAD (phone budget = the iPhone default
there; FULL = `&budget=full`) vs HEAD + this change, clone `~/rally-bake/work/roadarrays`. `&memlog=roads` = the road graph by field
(the full census stopped the page in its root walk). Road graph without `inputs` (that field mostly reaches the game's RoadGround
height cache through the ground delegate, not road data): NEAR 125 → 93 MB, FULL (482 k segs, 38 patch tiles) 363 → 256 MB. By field,
FULL: segments (buckets, byTile) 109 → 51 MB (struct chunks + int handles), junction index (patchTris, patchKerbs) 62 → 34 MB
(per-tile compact index), networks 77 → 56 MB (NodeCount, PublicJunctions and NetPiece.Nodes dropped after the build in the player).
The census counts 8 B per object field and 4 B per bool, so class objects are overstated; the live managed heap after a full GC is
the firmer number: NEAR 574 → 522 MB, FULL 924 → 846 MB. wasm heap at 2 min: NEAR 1152/1315/1331/1424 MB (414/390 standing,
414/390 bench) before, 1185/1265/1388/1282 and 1285/1249/1251/1365 after; FULL 2.0–2.6 GB on both sides: the peak, not live data,
sets it (item 1 of the research note). Desktop start view identical (roadarrays/dk_*). EditMode 1376/1376.
Still in the graph: junction patch triangles (TriP double2 + Tri int, FULL 75 MB: float2 offsets from At would halve TriP), links
(FULL 35 MB, the back link is a reversed copy of the forward one), NetPiece Heights as double (6.5 MB).

Round 10 (2026-12-18): HEAD's town kerbs (5cec15f) took NEAR Oslo to 1664 MB (Kerbs 4.7 M vertices, 114 MB: three separate
quads per 1 m piece and side, 24 vertices a street metre). KerbMesh now draws each side's stretch as one strip (station per 5 m
sample + opening ends, 6 shared vertices), no CPU copy (UploadMeshData): 538 k vertices / 19-20 MB, heap 986 MB (build31),
1114-1128 MB (build35, later HEAD). Openings test every other way (not only the nearest) at a piece's middle and 0.1 m from its
ends, and the lower way id draws a kerb two streets share. -previewKerbs: on a road 0 m, duplicates 0 m, gaps 167 (single open
metres), 1.4 vertices a kerb metre. Edge survey after RallyEdgeRoad: road ends off 0, steps 0, holes 0. EditMode 1437 (1436 + 1
skipped). Rural render hang: the first-drive welcome card paused the scripted drive (now marked seen; -previewDriveDeadline).
