---
name: build-mobile-driving
description: Make Grand Tour Norway (Unity WebGL/WebGPU) and the legacy-js game playable on phones and tablets - touch steering/pedals, safe areas, portrait and landscape layouts, the CHOOSE ROUTE map on a small screen, memory and battery budgets, and real mobile-browser QA. Use for anything touch, small-screen or low-power.
---

# Phones and tablets

Treat the phone as a real platform: a driver with two thumbs, a small screen in sunlight, a GPU and heap far smaller
than a desktop's, and a browser that suspends the tab.

## Controls

- Unity: `Core/TouchInput.cs` + `Hud.uxml touchControls` (◀ ▶ BRAKE GAS DRIFT), read by `Vehicle/CarInput.cs` next to
  keyboard, gamepad (`BrowserPad`, `pad.jslib`) and wheel (`WheelInput`). legacy-js: `#touchControls` in `index.html`,
  shown automatically on narrow screens.
- Thumb zones away from the screen edges and notches (`env(safe-area-inset-*)` in the WebGL template
  `Assets/WebGLTemplates/Rally/index.html` and in `legacy-js/src/style.css`); no overlap between steer, pedals, drift
  and view-drag; visible pressed state. Optional tilt steering needs a user-gesture permission on iOS — plan it.
- Phone-only paths exist: three quick taps on the speedometer open the debug window; `?debug=1`.

## Layout

- Portrait and landscape at real sizes (360×800, 390×844, 412×915, and a tablet). Speed, gear, pace-note box, damage
  and the speed-camera warning stay legible; secondary text collapses first. Rotation must not reset the stage.
- CHOOSE ROUTE on a phone: map on top, saved routes and the 18 National Tourist Routes under it (lessons 2026-12-08:
  a media block must come *after* the rules it overrides — measure `getBoundingClientRect()` at the target width).
- UI Toolkit: anchor in logical pixels, scale with DPR; hit areas ≥ 44 px.

## Performance and power

Default to lower render scale and lighter effects on mobile (tree density, verge distance, particles, shadows,
post). The wasm heap starts at 256 MB and grows to at most 4 GB; phones die far earlier — measure the peak
(`MemoryProbe`) on a long free drive. Expect WebGL 2 (no compute: CPU carve/scatter paths, `GpuCaps.Compute == false`).
Audio starts only after a gesture (`CarAudio.Started`). Pause cleanly on `visibilitychange` and resume without
replaying sounds or jumping the clock.

## QA

Chrome device emulation for layout, then a real phone over the LAN (`python3 -m http.server` in a copied build) for
touch, heat, frame time and memory: start, choose a route by touch, drive 10 min, background the tab, come back,
rotate, open Help, join a friends room. Note device, browser, GPU path and the numbers in the plan's review.

## Project rules

Plan in `tasks/`; read `tasks/lessons.md`. Update the touch rows of the controls tables (README.md, unity/README.md),
Help, CHANGES. Never `git add -A`. More: `.claude/skills/README.md#project-rules`.

_Adapted from `build-mobile-threejs-games` in MengTo/Skills, MIT © 2026 Meng To — see `.claude/skills/LICENSES/`._
