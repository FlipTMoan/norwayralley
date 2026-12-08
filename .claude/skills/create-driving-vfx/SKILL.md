---
name: create-driving-vfx
description: Create readable, cheap visual effects for Grand Tour Norway (Unity URP particles/shaders, WebGL 2 safe) and legacy-js - gravel dust, mud and stones from the wheels, water spray and wake, snow spray and powder, exhaust in cold air, tyre smoke, skid marks, damage smoke and steam, speed-camera flash, sparks on guard rails. Use for any new effect, a quality tier, or an effect that hurts frame time or readability.
---

# Driving effects

Every effect says something about the road or the car. Specify the meaning before the spectacle.

## What exists

`Vehicle/CarEffects.cs` (dust/smoke, spray and splash, exhaust pop, skid trails, brake lights, headlights),
`CarMud.cs` (per driven wheel: mud off road, stones/dust on gravel, smoke on asphalt only when spinning, water when
wading; rate = slip × wheel speed), `CarExhaust.cs` (haze/plume by throttle and rpm, cold-start white smoke, wind
drift), `Shaders/Smoke.shader`, `CarDamageVisual.cs` (engine smoke). legacy-js: `car.js` `updateDust`, `emitSplash`,
`emitSpray`; foam wake on water. All world-space, no collisions, culled beyond a distance, small per-system caps.

## Specify each effect

Trigger, owner, duration, meaning, silhouette at chase distance, colour, spawn cap, cleanup, quality-tier and
reduced-motion version. Norway-specific looks:

- **Gravel roads (grusvei)**: grey-beige dust that hangs in dry summer, almost none when wet; stones ticking.
- **Snow** (needs the weather/season work): powder plume behind each wheel, a spray of slush on wet winter asphalt,
  brown roadside snowbanks.
- **Cold air**: visible exhaust condensation below about +5 °C, stronger at idle; breath-like plume in winter dusk.
- **Water**: spray when wading and on wet roads behind other cars; the fjord wake.
- **Guard rails / rock**: short sparks and a scrape mark on contact.
- **Speed camera**: a short white flash at the box itself (it already flashes; keep it at the emitter).

## Implement safely

Pool systems, reuse materials, no per-frame allocation; caps for WebGL 2 (60 particles a pipe is the current exhaust
budget); transparency sparingly near the HUD and the road ahead; idempotent cleanup on restart, stage change,
teardown and floating-origin rebase (world-space particles must be shifted or cleared at a rebase).

## Verify

Repeated triggers, all four wheels spinning on a 4WD, a stage restart mid-effect, the rebase, the lowest quality,
reduced motion, a phone. Measure frame time and draw calls with it on and off (`?bench`, F10). Look at a shot.

## Project rules

Plan in `tasks/`; read `tasks/lessons.md` (2026-11-20 wheelspin: keep a visual quantity out of control loops). Update
unity README, CHANGES. Never `git add -A`. More: `.claude/skills/README.md#project-rules`.

_Adapted from `create-game-vfx` in MengTo/Skills, MIT © 2026 Meng To — see `.claude/skills/LICENSES/`._
