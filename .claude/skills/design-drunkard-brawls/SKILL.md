---
name: design-drunkard-brawls
description: Design the comedic late-night street scuffles of Grand Tour Norway - tipsy townsfolk outside a pub or at a bygdefest staggering, shoving, swinging and missing, falling over and sitting down - as timed, readable street hazards the driver must slow for and steer around. Use for the timing of stagger/shove/swing/fall moves, what the driver sees from the car, comedy beats, near-miss scoring and what happens on contact. No gore, no injury.
---

# Pub-night scuffles as a driving hazard

The player never fights. The scuffle is **traffic**: people who might stumble into the road. The skill is reading
them early, braking, and threading past. Tone: slapstick (a Saturday night outside the only pub in town, a
bygdefest dance in a barn), never violence, never injury, no blood, no weapons, no mocking real groups.
The player's driver is always sober; nothing in the game rewards or jokes about drink-driving.
Owner approval and a plan in `tasks/` are required before adding a new actor kind — Actors are moose-only since
2026-12-08 (`Runtime/Actors/ActorSpec.cs`).

## Specify every move as data

For each move (sway, argue, shove, wild swing that misses, spin, stumble, fall, sit down, get up, wave at the car,
stagger into the lane, wander home along the shoulder) define: startup (the tell), active window (when the body
crosses into the lane or moves fast), recovery, cancel rules (headlights, horn, a friend pulling them back), the
lane footprint it covers, and the cue the driver reads at 50 km/h from the chase camera (big arm arcs, a lean
before the stumble, a hat flying). Readable at the real camera distance, in the dark under street lights
(`World/Lights/*`) and in a car's headlight beam.

## Outcomes come from the simulation

- Contact is decided by the pure-C# actor sim against the car's footprint, like the moose (`CrossingActor`,
  `ActorManager` hit events → `Gameplay/GameFlow` penalties). Visuals follow the resolved event; never decide a hit
  from the rendered pose.
- One contact per actor per pass (stable actor id + pass id).
- On contact the car is stopped hard (low speed is the norm in a town centre anyway), a time penalty is added, and
  the person **sits down on the kerb, dazed and fine**, waving a fist; a near miss gives a comic shout and a small
  bonus. No ragdoll flung, no damage shown on people.
- Speed matters: at a walking-pace pass they just lean out of the way; a fast car through a crowd outside a pub is
  what costs time.

## Tune for decisions

Each move needs a distinct answer: slow down (the swaying group), steer wide (the shove that pushes one into the
lane), stop (the one who sits down in the road), honk or flash (cancel a stumble). Avoid unavoidable stumbles:
the tell must come at least ~2 s before the lane is blocked at the road's speed limit (50 km/h ≈ 28 m).

## Test deterministically

Seeded fixtures (`RallyRandom`, the stage seed) for each move phase: early/late car arrival, wrong side, car
stopped, two actors crossing at once, horn during startup, pause/frame step, restart. EditMode tests in
`Tests/EditMode/Actors`. Then drive a real town centre at night in the build (`?seed=…`) and look at it.

## Project rules

Plan in `tasks/plan_<yyyymmdd>_<topic>.md`; read `tasks/lessons.md`. Update README/unity README (Actors), Help (what
costs time), CHANGES. Never `git add -A`; commit/push only when asked. More: `.claude/skills/README.md#project-rules`.

_Adapted from `design-action-combat` in MengTo/Skills, MIT © 2026 Meng To — see `.claude/skills/LICENSES/`._
