# Plan 2026-12-09 — Unity web start (1.5–2 min freeze) and frame time while driving

Skills: optimize-web-frame-time, test-driving-game. Builds: `Build/WebDev` only (release-like via
`BuildWeb.BuildDevReleaseLike`), served from scratchpad copies on own ports; never `Build/Web`.

## Steps
- [x] Measure the start in the shared Chrome (longtask observer + console timestamps) and in an isolated headless Chrome
      (`--headless=new --enable-gpu --use-angle=gl`, own profile, CDP Profiler 2 ms) — published build, HEAD dev build,
      the morning's code (3554a53, dev build from `git archive`).
- [x] `?probe`: FrameProbe on in the player, spikes in the log, player-loop phases (`ProbeLoop`), CreateWorld sections,
      bench summary (avg/p95/p99/worst, section totals).
- [x] Find what blocks: in the shared Chrome every synchronous WebGL call took ~1 s (glprobe page: 950 ms per shader
      compile + status there, 1 ms in a fresh Chrome); the morning's build froze as long. Environment, not today's code.
- [x] Fix the amplifier: WebGL 2 terrain slices uploaded with `Texture2DArray.Apply` (whole array each time) → render-texture
      arrays + `Graphics.Blit` per slice (`TileAtlas.BlitSlices`).
- [x] Driving CPU: `LongKeys` comparer for every `Dictionary<long,…>` / `HashSet<long>` keyed by packed coordinates
      (chains of 19–40 under `long.GetHashCode`); street-light masts in steps; TunnelShade only on change.
- [x] EditMode: 751 pass (3 new: LongKeysTests ×2, LightTests stepped masts).
- [ ] Owner: restart Chrome (or `chrome://gpucrash`) to get the GPU process out of its 1 Hz state; benchmark on a quiet GPU.

## Review
See the numbers in the subagent report of 2026-12-09 and ARCHITECTURE.md "Unity start and frame time in the browser (2026-12-09)".
