---
name: build-roadside-actor-system
description: Extend Grand Tour Norway's Runtime/Actors layer from moose-only to data-driven archetypes - moose, sheep, reindeer, tipsy pedestrians, trolls and other folklore figures - with one shared contract (ActorKind/ActorSpec, SpawnRules, a pure-C# CrossingActor-style sim, ActorManager, a View per kind), honest placeholders and seeded tests. Use when adding a new kind of thing on or beside the road.
---

# One actor system for everything by the road

Today (2026-12-08): `ActorKind { Moose }`, `ActorSpec` (speeds, mass, penalty), `SpawnRules` (NVDB 291 stretches,
seeded), `CrossingActor` (pure C# state machine, ballistic leaps), `ActorManager` (spawn ahead out of sight, retire
behind, hit events; never touches Unity objects), views `MooseView` + `MooseMesh` + `MooseGait`. The owner removed the
old generic actors on purpose — any new kind needs owner approval and a plan in `tasks/`.

## Content vs runtime

- **Spec (authored, immutable)**: kind id, size, mass, speeds, penalty, where it may appear (data rule), its moves with
  timing, view id, sound/VFX hook ids. Validate: unique ids, positive timings, a view for every kind.
- **Runtime instance**: id, position along the road and side, state, move clock, cooldowns, hit-once flag. No live
  timers in specs; one clock per actor (the stage clock), not one in the sim and another in the animation.

## Presentation contract (per view)

Model space +z forward, y up, feet at y = 0, metres; scale checked next to the car and a 2 m moose; a simple collider
on layer 12 Actors (`World/RallyLayers.cs`) independent of the mesh; named pivots for head (look at the car), hands,
feet; a pose function `(state, phase) → bone angles` like `MooseGait`; LOD keeps silhouette. Normalise at the asset
boundary — no scale fixes in gameplay code.

## Moves as data

Each move: id, eligibility (distance/time to the car, side, light level, data place), tell, active window (in lane),
recovery, cancel rules, lane footprint. The sim picks only legal moves; `ActorManager` resolves contact against the
car once per actor and raises the hit event; `GameFlow` turns it into penalty and damage (by mass — a sheep is not a
moose; a pedestrian contact stops the car and only costs time).

## Honest fallback

No model yet → a deliberate placeholder (a plain capsule with the right footprint, height and facing), logged once,
clearly not final. Never a mismatched asset.

## Adding a kind

1. Fits an existing move set? Add a spec row, not a code branch. 2. New behaviour? Smallest new move. 3. Model ready?
Fit the contract, else placeholder. 4. Seeded EditMode tests (`Tests/EditMode/Actors`): spawn, each phase boundary,
wrong side, stopped car, restart, floating-origin rebase, many instances sharing one spec, cleanup. 5. Drive it in
the build; frame time with ten of them; a JS client in the room must not break (actors are local and seeded).

## Project rules

Plan in `tasks/`; read `tasks/lessons.md`. Update ARCHITECTURE (Actors row), unity README, Help, CHANGES. Never
`git add -A`. More: `.claude/skills/README.md#project-rules`.

_Adapted from `build-threejs-enemy-systems` in MengTo/Skills, MIT © 2026 Meng To — see `.claude/skills/LICENSES/`._
