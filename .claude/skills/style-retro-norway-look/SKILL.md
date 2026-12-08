---
name: style-retro-norway-look
description: Own the look presets of Grand Tour Norway and legacy-js - the PS1-style retro mode (low resolution, colour quantisation, dither, scanlines, CRT) and the realistic mode - with a period identity of 1980s Norwegian rallying (Volvo 240, Group B, NRK-era graphics) and a reference loop against real places. Use for post-processing, presets, art direction, period details or when the two styles drift apart.
---

# Retro Norway and realistic presets

"Retro" here is literal: the JS game is a PS1-style rally, and the Unity game keeps a Retro preset next to Realistic.
Both show the same real Norway; the preset changes how, never what.

## Where the look lives

- Unity: `World/WorldStyleSO.cs` (Preset Retro/Realistic: splats, flat vs smooth shading, fog, tree density/distance,
  post stack: bloom, ACES, vignette, motion blur; SSAO on the renderer; snow/tree line offsets),
  `Presentation/CrtRenderFeature.cs` + `Shaders/CRT.shader`, `SkyAndTime.cs`, `Sky.shader`.
- legacy-js: `src/retro.js` (render at reduced resolution, quantise colour, dither, scanlines, vignette), vertex-coloured
  low-poly world.

## Period identity (retro preset)

A late-1970s/80s Norwegian rally feel: boxy cars (Volvo 240, MV6 Group B in the garage), gravel special stages in
forests (Hedmark, Värmland-like spruce), timing boards and start ramps, simple bold sans-serif HUD type like old TV
graphics, a limited warm palette with strong reds and greens, chunky fog hiding the distance. The data world stays
real: roads, signs and houses are present-day — do not fake a 1980s Norway.

## Rules

- Presets are data, not code paths; every knob reversible; quality and style separate (a phone gets lower quality in
  either style).
- Quantisation and dither must keep the road edge, signs, the road arrow and moose readable; test signs at 50 m.
- Wet roads and low sun: reflections broken by aggregate; Norwegian low sun produces long shadows — keep shadow
  distance where the road is.

## Reference loop

Fix one station, camera and time of day (`PreviewShots -previewStage`); capture both presets and a real photo of the
place at the same framing; rank the largest differences (framing, light, materials, detail); fix the first cause; re-shoot
and drive past it; keep a second angle so a fix does not only work in one frame.

## Check

Both presets on the same five spots (fjord, forest gravel, town at dusk, mountain pass, tunnel), WebGPU and WebGL 2,
phone; frame time per preset; HUD readable over both.

## Project rules

Plan first; update README/unity README, Help (if a toggle exists), CHANGES. Never `git add -A`. More:
`.claude/skills/README.md#project-rules`.

_Adapted from `build-retrofuturistic-3d-worlds` in MengTo/Skills, MIT © 2026 Meng To — see `.claude/skills/LICENSES/`._
