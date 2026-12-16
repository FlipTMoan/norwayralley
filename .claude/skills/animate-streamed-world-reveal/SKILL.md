---
name: animate-streamed-world-reveal
description: Make the streamed world of Grand Tour Norway appear without popping - terrain tiles, 1 m detail, houses, trees, verges, signs and lights fading or rising in on a reversible clock that ends in exactly the playable state (colliders ready) - and animate roadwork sites (vegarbeid) with cones, barriers and machines. Use for pop-in, reveal effects on the loading view, or staged construction scenes.
---

# Reveals that end in the playable state

_Updated 2026-12-16 (rules cleanup: ribbon build steps; placement rules a reveal must end in)._

Streaming adds things near the car all the time. A reveal must be cheap, readable from the chase camera and finish in
the exact final state — same mesh, same shadows, same collider — as a tile that loaded before the stage began.

## What exists

Fine terrain tiles blend over 16 m and fade in over 0.5 s (`TerrainGround.hlsl FineWeight`, CPU twin
`TileWorld.FineWeight` which the car drives on); ribbons are built in time-budgeted steps (`RibbonMesh.BuildSteps`); the
loading view and start buffer (`StartBuffer.cs`, `LoadCheck.cs`). Check how houses, trees, verges and signs appear
today before designing (`PreviewShots -previewStream`).

## Pick the reveal from the asset

- Per-tile combined meshes (houses, signs, lights): a shader parameter per tile (fade/dither, or a height clip that
  lets walls rise from the plinth); draw ranges by build order if the mesh is ordered (pads → walls → roofs).
- Instanced trees/verges: scale or dither in by instance id from the reveal clock; the distance fade already thins
  verges by order (`VergeRules` thinning order) — reuse that.
- Colliders exist from frame one of the reveal if the car could reach the place; otherwise the reveal must finish
  before the car arrives. Never let the car drive on a ground that will still move (one ground truth).
- The final state obeys the placement rules (no solid on a road, no duplicates, no holes, no snow over the car): see
  `.claude/skills/README.md#rendering-rules-index`; a reveal never shows a hole or an object a survey would count.

## One reversible clock

Everything from a normalised clock per tile; seeking equals playing; reduced motion = instant. No reveal on tiles
loaded behind the loading screen. Recycled/rebased tiles restart cleanly.

## Roadwork sites (optional content)

Norwegian vegarbeid: orange-white barriers, cones, the yellow temporary signs (the yellow variants are the temporary
N-300 versions), a manually controlled or temporary signal, a parked excavator and a lane closed with gravel. From
NVDB/road-work data if available (check), else not invented on real roads. A construction animation (a barrier
placed, a machine moving) uses the same clock rules.

## Verify

Pause at 25 %, 50 % and one frame before the end; compare the final frame with a pre-loaded tile (shadows, collider,
camera clearance); WebGL 2; fast driving at 120 km/h into new tiles; frame time with reveals on/off.

## Project rules

Plan first; read `tasks/lessons.md` (seams and streaming, 2026-11-20/28). Update `unity/README-world.md`, CHANGES.
Never `git add -A`. More: `.claude/skills/README.md#project-rules`.

_Adapted from `animate-3d-construction` in MengTo/Skills, MIT © 2026 Meng To — see `.claude/skills/LICENSES/`._
