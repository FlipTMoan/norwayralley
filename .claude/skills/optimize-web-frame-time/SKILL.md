---
name: optimize-web-frame-time
description: Profile and improve frame time, hitches, memory and load time of Grand Tour Norway's Unity 6 WebGPU/WebGL 2 build and the three.js legacy-js game without changing gameplay. Use for low fps, streaming hitches, draw calls, GC spikes, wasm heap growth/OOM, slow starts, or a phone/laptop that cannot keep up.
---

# Frame time in the browser

Measure first, on the frame you ship, with the same route every time. The web build is single-threaded (Burst jobs
run on the main thread) and its heap only grows, so the questions are: which work repeats although its input did not
change, which step is unbounded, and what is the peak memory.

## Fixed scene and tools

- Route: a share link (`?seed=beef;59.6501,6.34968`) or a saved route; record browser, GPU path (WebGPU vs WebGL 2:
  `navigator.gpu`), window size, render scale, preset (`WorldStyleSO` Retro/Realistic).
- In the build: `?bench` (ScriptedDriver drives 60 s, `bench:` lines every 10 s: average / p95, trees drawn), F10/F3
  debug window, the LOG bar, `Core/FrameProbe.cs` (slow frames attributed to sections), `FrameStats.cs`.
- Editor surveys: `PreviewShots -previewStream [-previewDrive S]` (time to load ahead, streaming cost),
  `-previewGlide -previewDrive`, `Editor/MemoryProbe.cs` (memory over repeated stage loads). Editor Mono timings are
  ~20× IL2CPP ones (lessons 2026-11-20) — confirm in the player.
- legacy-js: `?debug=1`, `?log=debug`, `__rally.perf`, `__rally.terrainStats()`, auto render-scale drop under 24 fps.

## Find the limiting side

- CPU: streaming steps (DEM resample, carve, ribbon build, overlays), JSON parse of cached answers
  (`Geo/Http/ParseBudget`: 8 IDB reads in flight, 8 MB per frame), per-frame allocations → GC (lessons 2026-11-23:
  the ribbon build time was the GC), work redone every frame although nothing changed (lessons 2026-11-30).
- GPU: resolution/render scale, shadows, transparent particles (exhaust, mud, verge cards), post (CRT feature, bloom,
  SSAO), tree count (`RenderMeshIndirect` on WebGPU, `RenderMeshInstanced` on WebGL 2), draw calls per tile.
- Memory: every Mesh/Material/Texture made in code is destroyed by its owner; stage loads yield one frame between
  `Teardown` and `CreateWorld`; nothing calls `UnloadUnusedAssets` (ARCHITECTURE "Unity memory in the browser").

## Fix in this order

1. Skip work whose input did not change; cache derived data per tile, keyed by its real inputs (size too — lessons
   2026-11-23 signs 2).
2. Bound steps by `Core/WorkBudget.cs` (driving vs loading budgets), `Gameplay/StreamRates.cs`, `StartBuffer.cs`.
3. Pool and reuse (meshes per near tile, `PropColliderPool`, `TreeColliderPool`), no per-frame `new`.
4. Lower decorative effects before anything the driver needs (road, signs, the car, moose).
Keep every quality knob explicit and reversible; gate GPU-only paths on `GpuCaps.Compute`, never on `SystemInfo`.

## Guard the result

Re-run the same route: average and p95 frame time, hitch count, heap peak, load-to-start time, and pixels (a shot you
looked at — lessons 2026-11-19 invisible trees). Benchmark on a quiet GPU (lessons 2026-11-20). Test the WebGL 2 path
and a phone width. Close benches, servers and tabs you started (find pids without `pkill -f` matching yourself,
lessons 2026-12-08). Write the numbers into the plan's review and ARCHITECTURE's frame-time sections.

## Project rules

Plan in `tasks/plan_<yyyymmdd>_<topic>.md`; experimental builds go to `unity/Build/WebDev`, never over `Build/Web`
(lessons 2026-11-19). Never `git add -A`. More: `.claude/skills/README.md#project-rules`.

_Adapted from `optimize-threejs-games` in MengTo/Skills, MIT © 2026 Meng To — see `.claude/skills/LICENSES/`._
