# Plan 2026-12-19: slow / stale start on a phone, nothing loads before START

Owner reports (2026-12-19): "Game slow at loading on phone" (Samsung, Android 10, Chrome 159, 360×780 dpr 3, start diagnostics
dump), then "an OLD version of the game loaded", then the decision: "Do not start loading location data at start. Instead use a
generated background image. Only start loading game data when user clicks start (for current location if no route or spot is
chosen, if chosen use that)".

## A. Stale page (the previous start hung at "loading 90 %" for 119 s)

Cause (dump): the phone reused a cached index.html of an older deploy; it named e9378d8d….wasm / 45c3e3d3….data, which the next
Pages deploy had removed (every deploy replaces the whole site) → 404 HTML → "expected magic word 00 61 73 6d, found 3c 21 44 4f"
→ START FAILED; a progress call after the failure overwrote the message with "Loading 90%". Another time the stale page found its
old files in the browser caches and ran an old build; nothing showed which build ran.

- [x] Build stamp: BuildWeb.StampBuild writes `window.rallyBuild` first in `<head>` (diagnostics see it) and `version.json` beside
      index.html; shown on the loading screen (corner), the start screen (under the credits), F10 and the diagnostics' first lines.
- [x] Version check before the big files: `version.json?t=…` with `cache: 'no-store'`, 2.5 s cap; another build → reload once with
      `?fresh=…` (sessionStorage `rally.fresh` guard, taken out of the address at once, nothing of the drive in the URL);
      offline / no answer → go on.
- [x] A missing build file while starting (404 on Build/, the magic-word error, the loader script failing) → the same one reload;
      after it, the reason and a RELOAD button on the loading screen (not a popup); no progress text over a failure.
- [x] publish-web.sh keeps the previous build's files (only those its index.html names) for one more publish, so pages from
      before this fix still start.

## B. Slow start, and nothing before START

- [x] Diagnostics: the copied text carries the copy time and seconds since the page start; `load:` lines every 5 s while a stage
      load waits (which wait, start-area terrain / roads in vs wanted, per-type waits, queue, open / done requests, MB);
      `start:` / `stage:` / `location:` / `stream:` / `load:` lines kept with the steps (kind GAME).
- [x] Nothing loads before START ENGINE (Gameplay/StartChoice, GameController.StartChoice): no geolocation, no bundle / DEM / Overpass /
      NVDB / forecast request, no world; the start screen over World/StartBackdrop (a fjord at dusk drawn in code, no download).
      START loads the chosen route (link route= / seed=, CHOOSE ROUTE, saved / tourist route), the chosen spot (drive=, at=, FREE DRIVE
      HERE) or free drive where the browser says you are (asked at START; refused / outside Norway / 15 s → Oslo, logged).
      A choice on CHOOSE ROUTE before anything loaded waits for START too. At once: a resumed drive, ?bench, &qsweep, editor runs.
      A friends room's stage loads when the host sends it.
- [x] Measure in headless Chrome (SwiftShader, 360×780, Android UA, 150 ms / 9 Mbit/s): requests and bytes until the start screen,
      START → car placed, before vs after.
- [x] EditMode tests: StartChoiceTests, StartBackdropTests; full suite.
- [x] Docs: Help, unity/README, README, ARCHITECTURE (start flow), CHANGES, lessons, test_spots.

## Review (2026-12-19)

Environment: headless Chrome 159 with SwiftShader (the GPU is down), `?gl=webgl2` (what the phone ran: Unity's loader found no
WebGPU adapter; with WebGPU on SwiftShader the page's main thread froze a second into the stage load), 360×780 dpr 3, Android UA,
CDP throttle 150 ms / 9 Mbit/s, cold profile, local copy of the live build (008444c, port 4219) vs this change (port 4232), the
local data bundle (built 2026-12-12, no manifest.bin: one extra 404 round trip in both). Harness `scratchpad/slowstart/run.py`.

| Run | Before START | Load: map-data req / MB | START (or stage load) → car | Map data all in | Route made | Car on |
|---|---|---|---|---|---|---|
| before, location refused (Oslo) | load starts at boot | 74 / 10.7 | 323.5 s | 47 s | 200 s | offroad (roads not in when the route was made) |
| after, location refused (Oslo) | 16 req, 0 map data | 84 / 13.0 | 158.8 s | 12.6 s | 38 s | asphalt |
| after + `&loadview` (camera on) | 16 req, 0 map data | 74 / 10.7 | 375.9 s | 43 s | 247 s | offroad |
| before, location after 6 s (Lillehammer) | load starts at boot | 105 / 15.1 (Oslo ~7.0 wasted) | 316.1 s | 59 s | 197 s | offroad |
| after, location at START (Lillehammer) | 16 req, 0 map data | 82 / 8.1 | 159.5 s | 7.7 s | 39 s | asphalt, 17 m from the fix |

Every run ends with the start buffer's 120 s timeout (stream 10-60 km/h on this machine): the start-buffer rule itself is unchanged.

Causes found:
1. Stale page (previous start): cached index.html of an older deploy → 404 build files → magic-word error, hidden by a later progress
   call. Fixed (version check + guarded reload + 404 reload + RELOAD message + no progress over a failure + previous build kept).
2. The link-less start loaded Oslo's centre (the densest tiles) behind the start screen on every visit, and a location answer then
   superseded it (double load: 18 requests / ~7 MB of Oslo for nothing, and the superseded stage's ground fog was still built around
   Oslo at 147 s). Fixed by the owner's rule: nothing before START.
3. While the start screen covered it, the 3D world was drawn every frame; on this machine that starved the main thread (no request
   issued for 14 s at a time, CDP events delayed in bunches). Resting the camera behind the opaque picture: map data 43 s → 12.6 s,
   route 247 s → 38 s. On a phone's real GPU the share is smaller; not measured on a phone.
4. The diagnostics could not say what the load waited for: `load:` lines now (the after runs show "requests open 0, … 4 queued":
   CPU-bound building the town tiles, not the network, once the data is in).

Unknown: the phone's own numbers (no phone here); whether the live bundle has manifest.bin (the local one does not); how much the
camera rest gives on a real GPU. The WebGPU fallback: Unity's loader starts WebGL 2 when `requestAdapter()` gives none (the diagnostics
now note it); "Android 10; K" is Chrome's frozen UA, so the phone's Android version is unknown. ProjectSettings untouched.

## P2 (2026-12-21 evening): slow devices start sooner

Owner 2026-12-21: on slow devices start sooner — a shorter start buffer, the car's speed capped until the road ahead is loaded
(lifted as loading catches up, said plainly on the HUD); the start point and route identical on every device. Also (data delivery
"Start buffer without dtm1"): the 1 m terrain need not hold the start, it fades in after.

"Slow device" = DETAIL RANGE NEAR (iPhone / iPad / Android, a start that died, SETTINGS, `&detail=near` / `&budget=phone`). There
is no separate device score at load time (the AUTO ladder measures frame time only while driving).

- [x] Baseline: NEAR start (`seed=beef;68.0915,13.229&detail=near`), headless Chrome, CPU ×4, 9 Mbit/s, the live build.
- [x] StartBuffer.Slow: NEAR waits for the lead at `SlowStartSpeed` (60 km/h), at most `SlowMaxBuffer` (1 km), never more than
      the full buffer. Same route, same start pin, same tiles around the car.
- [x] 2026-12-22: the short buffer cut to `SlowBuffer` = 300 m (1 km waited out the timeout 450 m from a tile edge).
- [x] StartBuffer.EarlyCap: on a NEAR start, until the full buffer is ready (or the line, or nothing more is loading), the car is
      held to the speed the ready road allows (the lead model inverted), at least `SlowStartSpeed`; under the governor's cap
      too. HUD: "ROAD AHEAD LOADING - MAX 60 KM/H" (not a car fault); the stage clock slows like the governor's.
- [x] dtm1 after the start (every device): while the start waits, only 1 m tiles within `StartFineRadius` (150 m) of the pin
      are fetched (TileScheduler.FineHold); the rest are created once the car is placed and fade in (FineFadeSeconds).
- [x] EditMode tests: buffer by budget, cap lifts when loaded ahead, same start for NEAR / FULL links, FineHold.
- [x] Help, unity/README, ARCHITECTURE, CHANGES.
- [x] Browser check before/after (see review): no faster start measured in Oslo; the early cap seen working.

### Review P2 (2026-12-21 21:00 UTC)

Setup: headless Chrome on the GPU, `?gl=webgl2&drive=59.9139,10.7522&detail=near` (Oslo free drive, NEAR), CPU ×4, 9 Mbit/s,
70 ms, cold profile, the local bundle; START → car placed (`stream: start buffer met / starting after N s`, from START).
Baseline = work/rel3's build (the release candidate, the same base); the first three were on the live build (dbd8810).

| Run | START → car | requests / MB at the start | note |
|---|---|---|---|
| live dbd8810 ×3 (Unity idle) | 200.9, 129.3, 118.9 s | 57 / 16.1 | idle path, 2550 of 3000 m |
| rel3 ×2 (Unity busy) | 143.2 s; > 195 s (run ended first) | 57 / 16.1 | the free start waited 60 s for a nearer road |
| this change ×3 (Unity busy) | 145.1, 224.3 (120 s timeout), 146.3 s | 49 / 11.6 | 2 × 1 km met at 2550 m; once only 450 m ready |

Reading: no start-time gain measurable on this machine. The Oslo start is bound by building the 4 start-area tiles (CPU) and
the free start's road search; ready road comes a 2 km tile at a time, so 1 km is met only when the same tiles the full buffer
needed are done (the 5–12 s idle wait is saved, within the noise). The 1 m hold works: −8 requests, −4.5 MB (−28 %) before the
start. The early cap works: `ROAD AHEAD LOADING - MAX 60 KM/H` on the HUD (after_osl3), lifted 19–99 s after the start. One run
(450 m to the next tile edge) waited the full 120 s for 1 km: a short buffer of ~300 m (the lead margin) would start there — left
for the owner; it needs a build and a check. Not checked on a real phone.

### 2026-12-22 — what really holds an Oslo start (release 1 vs 2, CPU ×4, 9 Mbit/s, machine otherwise idle)
- START → engine: release 1 116.6 / 119.9 s, release 2 (300 m buffer) 115.4 / 114.9 s. The buffer is not the limit there.
- All map data is in after ~40 s. A tile's roads show only once its neighbours are applied too (Showable: junctions across tile
  edges), and each recarve near the tile holds `roadsCarved` back: four city tiles at ~19 s each, applied one after another.
- [ ] Next: at the start, apply only roads (not houses, signs, trees) of the four tiles first; the rest after the car is placed.
