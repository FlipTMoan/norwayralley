# QUALITY AUTO: lower one feature at a time when the game is slow (2026-12-10)

Owner (2026-12-10): "Try to detect machine responsiveness, and automatically reduce one feature at a time if machine/game
is going slow. Start with all features on."

## Plan
- [x] Pure controller `Core/AdaptiveQuality` + the ordered ladder `Core/QualityLadder` (EditMode tests).
- [x] QUALITY row in SETTINGS (DISPLAY) replaces VEGETATION: AUTO (default, every device) / HIGH / MEDIUM / LOW.
- [x] Apply a step: `WorldStyleSO.ApplyQuality` (water mirror global, SSAO feature, SMAA/FXAA, camera shadows, shadow
      distance/cascades, tree draw distance, URP render scale); vegetation level + forest/verge rebuild in `GameController.Quality`.
- [x] Detection only on driving frames; log + status line per step; debug window line.
- [x] `&quality=` link override, `&bench` pins HIGH, `&qsweep` cost sweep.
- [x] Measure the cost of each step (qsweep) and confirm / reorder the ladder (reordered; far trees dropped).
- [x] Browser: AUTO steps down on a slow run, stays all on on a fast one.
- [x] Docs: Hud.uxml help + row, unity/README.md, README-world.md, ARCHITECTURE.md, CHANGES.md.

## Design
- UI: one QUALITY row instead of VEGETATION + a new GRAPHICS row: two rows would fight over the same features (vegetation
  is one of AUTO's steps) and the player has one question ("is it smooth?"). The old `rally.vegetation` key is ignored.
- Detection: median frame of a 6 s window of driving frames > 36 ms (~28 fps; a vsync-locked 30 fps = 33.3 ms is fine).
  Not counted (window cleared + 3 s grace): loading, start screen, countdown, finish, pause/menus (timeScale 0), LOADING
  AHEAD, a RECOVER / room teleport / a step; the first 15 s of driving of a stage (an AUTO run at 720p stepped twice in its
  first 18 s while the start area's overlays were still being built, then sat at 32 ms). Frames > 1 s (hidden tab back, stalls) are left out without
  clearing the window (first version cleared it at > 0.5 s: a browser run with 1–2 s stalls every few seconds never filled
  a window and never stepped). The median ignores streaming hitches.
- Cool-down: after a step 3 s grace + a full 6 s window → steps at least ~9 s apart.
- Hysteresis: one step back up only after 60 s of windows with p90 < 0.6 × 36 ms, at most once per stage; a step down
  within 120 s of a step up blocks step-ups for the session. AUTO never steps in the editor.
- Memory: AUTO starts all on at every visit (owner's rule); nothing settled is stored.

## Measurements (`&qsweep`, dev build, isolated headless Chrome with vsync, WebGPU, GTX 1060, car standing at the start)
Median frame (ms) after each step, second pass (the first pass agreed within ~1 ms once loading had settled). The ladder was
water → SSAO → SMAA → far shadows → vegetation → far trees → 85 % → 70 % → shadows when measured.

| step off            | Lillehammer night 5120×2880 | Bergen night 2560×1440 | Oslo night 2560×1440 | Bergen 13:00 July 2560×1440 | Oslo 13:00 July 2560×1440 |
|---------------------|-----:|-----:|-----:|-----:|-----:|
| all on              | 194  | 59   | 89   | 73   | 116  |
| water reflection    | 194  | 59   | 89   | 73   | 116  |
| SSAO                | 153  | 45   | 60   | 61   | 89   |
| SMAA → FXAA         | 151  | 44   | 60   | 59   | 87   |
| far shadows         | 150  | 44   | 60   | 53   | 75   |
| dense vegetation    | 149  | 44   | 59   | 52   | 74   |
| far trees (65 %)    | 149  | 44   | 58   | 52   | 73   |
| resolution 85 %     | 116  | 38   | 51   | 46   | 66   |
| resolution 70 %     | 88   | 32   | 44   | 40   | 58   |
| shadows off         | 88   | 32   | 45   | 34   | 46   |

- SSAO is the most expensive by far (12–29 ms, 16–25 % of the frame) and the least visible → first.
- Far shadows cost 6–12 ms by day (nothing at night) and only change shadows past 80 m → second.
- The water's land march cost nothing on these road views (water a sliver of the screen); the 2026-12-10 landscape work
  measured ~11 ms on water-filled views → third, before SMAA (1–2 ms, visible as jaggies).
- Dense vegetation: 1–2 ms on the GPU standing, ~1 ms/frame CPU while driving (phase 2 numbers) → fifth.
- Far trees saved 0–1 ms everywhere → dropped from the ladder (a 9 s step for nothing).
- Resolution 85 % / 70 %: 6–8 ms each (more at high DPR); shadows off 6–12 ms by day but the most visible → last.
- Without vsync (`--disable-gpu-vsync --disable-frame-rate-limit`) headless Chrome gave bimodal frame times (median 5 ms,
  p90 350 ms) — useless for this; measure with vsync on.

## Review (2026-12-10)
- EditMode 838/838 (7 AdaptiveQuality tests + ForestEdge test renamed). Dev build `BuildDevFromMenu`, isolated headless
  Chrome (CDP 9723, vsync on), Pages layout (build as `unity/`, ~/rally-bake/data as `data/`), WebGPU.
- Slow (Oslo 13:00 July, 1920×1080, `&bench&quality=auto`): eight steps 9 s apart in ladder order, each logged
  (`quality: ambient occlusion off (median 69 ms, avg 81 ms, p90 103 ms over 6 s; AUTO step 1/8)` …), status line
  "QUALITY AUTO: AMBIENT OCCLUSION OFF - THE GAME RAN SLOW", debug window "quality AUTO step 8/8 off: …". It went all the way
  down because the dev build is CPU-bound there (~42 ms with everything off).
- Middle (Lillehammer, 1280×720 / 800×450): two steps (SSAO, far shadows) then 32 ms / 25.6 ms held for 30+ s, no more steps.
  Far shadows also cost CPU (shadow casters over 200 m in 4 cascades): 37 → 25.6 ms at 800×450.
- Fast (Sognefjellet 61.564,7.999, 1280×720): 60 fps, all on, no step in 140 s.
- Deferred: telling a CPU-bound machine from a GPU-bound one (AUTO then strips features that do not help; a "did the last
  step help?" check could stop it); remembering the settled level (owner: start all on); a water-filled view in the sweep
  table; a phone run.
