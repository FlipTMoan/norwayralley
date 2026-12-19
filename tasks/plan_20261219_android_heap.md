# Android heap 2959 MB on an 85 km OSRM stage — 2026-12-19

Owner snapshot (build fc3b546): Samsung Xclipse 530, Android Chrome 159, 720×1560, render 70 %, QUALITY AUTO 9/9; tiles
48 coarse + 32 fine, 40 MB heights; cache 357.9 MB (346.4 MB MY ROUTES); stage osrm 58.9105,6.07715 → 59.64829,6.3491 (~85 km),
car in Nibetunnelen just after the start; wasm heap 2959 MB.

## Questions
- [x] NEAR only on iOS? Yes: `DetailFor` gave NEAR on iPhone / iPad / a start that died, FULL elsewhere — so Android ran FULL.
  The snapshot is FULL's signature: 32 fine tiles = `RouteFineMaxLive` × 1 (NEAR holds 16), 48 coarse = the 7 km view ring.
  NEAR is a detail range, not another start ("same start on every device" holds).
- [x] Long OSRM route? The line itself is small (StageRoute keeps the OSRM points). The stage prefetch reaches at most 6 km
  ahead (MaxBuffer) whatever the length; in FULL the 7 km ring already holds those tiles, in NEAR it added the 3 × 3 block round
  every tile under the line (9 coarse on this stage vs 6 after the fix). MY ROUTES stays in IndexedDB (JS side); the wasm heap
  sees one entry at a time and one key/size listing at the start (JSON, a few MB for ~10 k entries). A warm cache does take
  away the network's pacing, and FULL has no per-frame allocation cap (WorkBudget.FrameAllocBytes 0), so builds bunch up.
- [x] High-water mark? Yes: wasm memory only grows (no memory.shrink); Boehm never returns freed blocks. 2959 MB is the peak
  of the session, not what was live in the tunnel.

## Fix
- [x] Android (phones and tablets) defaults to NEAR (`DetailFor` → "Android"); a SETTINGS choice and `&detail=` still win.
- [x] NEAR stage prefetch: the tile under the line, a neighbour only where the line passes within the near lead ring
  (LoadRadius × Budget = 660 m) of it (`TileScheduler.PrefetchSide`); FULL unchanged.
- [x] Debug panel: `detail NEAR|FULL` before the tile counts (the snapshot could not tell).
- [x] Tests: PhoneBudgetTests.DetailRangeChoice (+Android), NearStagePrefetchTakesOnlyTheNeighboursTheLineComesNear.
- [x] Help text, SETTINGS tooltip, README, CHANGES, lessons.

## Measurements
Web: headless Chrome (SwiftShader), Android 14 Chrome 159 UA, touch, 144×312 css, `&quality=low&memlog`, local build of fc3b546
(port 4219) and of this change (4231), live bundle from ~/rally-bake/data; scratchpad mem1219/*.out|.console. Editor: MemoryProbe
`-memLive -memNoCompute`, 300 s per query (scratchpad mem1219/probe). Short stage: osrm 58.9105,6.07715 → 58.935,6.115 (~4 km).

| run | mode | coarse + fine | road segs | road ribbon verts | all mesh verts | wasm heap |
|---|---|---|---|---|---|---|
| fc3b546, 85 km, cold | FULL (Android default) | 42 + 32 (74 wanted) | 50 068 | 758 k | 1 633 k | 561 MB, carves not done in 30 min |
| fc3b546, 85 km, warm cache | FULL | 42 + 32 | 50 068 | 758 k | 1 633 k | 561 MB, houses / signs not built yet |
| fc3b546, 85 km | NEAR (`&detail=near`) | 9 + 16 | 15 760 | 244 k | 1 174 k | 529–545 MB |
| fc3b546, 4 km | NEAR | 9 + 16 | 15 760 | 244 k | 1 168 k | 529 MB |
| this change, 85 km, no `&detail` | NEAR (Android) | 6 + 16 | 12 186 | 186 k | 1 059 k | 529–544 MB |

Editor live memory after 300 s (alloc / mono used / meshes / heights): FULL 85 km 747 / 162 / 184 / 31 MB, 10 587 GameObjects;
FULL 4 km 743 / 156 / 183 / 31 MB; NEAR 85 km 569 / 91 / 89 / 8 MB, 704 GameObjects; NEAR 4 km 568 / 91 / 89 / 8 MB (this
change: 570 / 99 / 89 / 8 and 569 / 92 / 89 / 8; the editor's NEAR stage held 4 coarse tiles either way).

Reading: route length changes nothing (FULL 747 vs 743 MB, NEAR identical); FULL holds ~180 MB more native and ~70 MB more
managed live than NEAR here, and 15× the GameObjects — the rest of the phone's 2959 MB is FULL's build peak (3-tile road regions
decoded at once, no per-frame allocation cap, two ribbon builds, 24 bundle cells, idle networks kept), which the heap keeps.
The emulator cannot show that peak (it builds at a few frames a second, so the burst is spread out; every run ends on the same
529–561 MB growth step). The NEAR prefetch fix: −33 % coarse tiles, −23 % road segments and ribbon vertices on this stage.

## Review
- The phone was in FULL; Android now starts in NEAR like iPhone, with the same start place. NEAR's own budget (measured on the
  iPhone tier, Oslo: 1.0–1.3 GB) applies; a rural Rogaland stage holds less than Oslo.
- Not verified on a real Android phone (no GPU here): the owner's next snapshot should read `detail NEAR` and ~6–9 coarse + 16 fine.
