# Phone memory (iPhone start dies) — 2026-12-16

Target: iPhone-size Oslo start under ~900 MB wasm heap, flat for 2 min standing and driving; desktop unchanged in view range.
Measured with scratchpad iphone/mem.py + srv.py (local build + live data bundle), `&memlog`.

- [x] Crash-loop guard, safe start, splash title (index.html)
- [x] Phone budget (rings 0.4×, no idle networks, signs 400 m) — ~2.0–2.2 GB, not enough
- [ ] 1. Road graph census and trim: what each RoadNetwork holds; drop build-only data after the build; phones keep only networks near the car
- [ ] 2. Signs on phones: meshes only within ~200 m
- [ ] 3. House colliders only within ~300 m of the car (all platforms if safe)
- [ ] After each: compile, EditMode, mem.py 414×896

## Review
(filled in at the end)
