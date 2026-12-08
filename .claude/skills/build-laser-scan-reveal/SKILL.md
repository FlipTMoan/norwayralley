---
name: build-laser-scan-reveal
description: Build a point-cloud "laser scan" effect for Grand Tour Norway that honours where the terrain comes from - Kartverket's national height model is airborne laser scanning - as a loading/route-preview sweep over the real terrain, a scan pulse revealing a town or the route ahead, or a car swap in the chooser. Use for loading views, route previews, map-to-3D transitions or showcase shots.
---

# Laser-scan reveal

Kartverket's 1 m DTM is made from airborne lidar. A scan pulse that turns real points into the solid world tells the
player "this is the real Norway" — use it where waiting happens anyway, never in the way of driving.

## Where it fits

- Loading view / start buffer (`Gameplay/StartBuffer.cs`, `LoadCheck.cs`): while the first tiles load, sweep dots
  over the terrain that has arrived; resolve to the solid ground as each tile becomes drivable.
- CHOOSE ROUTE → 3D: after GENERATE ROUTE, a pulse runs along the stage line from start to finish.
- Car chooser: dots and cage edges sweep up the car model between cards (`build-car-garage`).

## How

- One signed distance drives everything: `d = front − field(p)`; incoming solid where `d > gap`, outgoing or nothing
  where `d < −gap`, dots and edges in the band. For a terrain pulse: `behind = radius − distance_xz(p, origin)`,
  origin latched at the trigger in world (floating-origin aware: rebase shifts it).
- Dots: sample the height grid (`HeightGrid`, the coarse/fine tiles) on a regular grid in world space, a few per 8 m
  cell; feathered point sprites; edges from the clipmap grid lines. Real data, not noise: the dots *are* the DTM.
- Solid first to depth, overlay depth-tested without writes; additive colour restrained (cool white/cyan), off the
  HUD; WebGL 2 path without compute (CPU-built point mesh per tile, cached).
- The real world stays solid underneath; the effect only adds light. Reduced motion: commit instantly.

## Check

Pause at start/middle/end; drive through a finished pulse; retrigger; resource counts over repeated loads (no leaks:
the owner destroys its meshes); phone width; frame time on WebGL 2.

## Project rules

Plan first (owner decides where it appears); credit Kartverket's laser data in Help if the effect names it. Update
CHANGES. Never `git add -A`. More: `.claude/skills/README.md#project-rules`.

_Adapted from `build-point-cloud-scan` in MengTo/Skills, MIT © 2026 Meng To — see `.claude/skills/LICENSES/`._
