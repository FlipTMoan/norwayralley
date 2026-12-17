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
