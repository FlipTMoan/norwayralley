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
