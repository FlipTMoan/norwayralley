---
name: tune-drunkard-behaviour
description: Build, debug and balance the behaviour of tipsy pedestrians in Grand Tour Norway's towns at night - loiter, sway, argue, shove, swing-and-miss, stumble into the road, fall, sit, wander home, startled by headlights or the horn - as a small deterministic state machine beside the moose. Use for behaviour states, perception of the car, fairness and regression tests.
---

# Tipsy pedestrian behaviour

Make choices legible, bounded and reproducible. Every player in a friends room must see the same person stumble at
the same metre (seeded, like `SpawnRules`). New actor kinds need owner approval and a plan (Actors are moose-only
since 2026-12-08).

## States

`Loiter → Sway → Argue → Shove / SwingMiss → Stumble (toward the lane) → Fall → Sit → GetUp → WanderHome`, plus
`Startled` (headlights or horn: freeze, step back to the pavement) and `Gone` (despawned behind the car). Each
transition states its prerequisites, exit condition, minimum dwell time and cooldown. Copy the shape of
`Runtime/Actors/CrossingActor.cs` (pure C#, no Unity objects; positions along the road from the stage line or
`RoadNetwork.Nearest`).

## Perception → intent → motion

1. Inputs: distance and time-to-arrival of the car along the road, its speed, headlights on (`CarEffects` after dark),
   horn pressed, which side of the road, kerb/pavement edge, friends nearby, the stage clock.
2. Choose one intent from the legal moves (no stumble while the car is inside the fairness window).
3. Move toward it without rewriting the decision mid-move; the path is a short line on the pavement or across the
   lane, like the moose's crossing line; heights from `IGround`.

## Fairness

Telegraph before every lane intrusion (a lean, arms out); never a stumble into the lane when the car is closer than
its stopping distance at the local limit; no endless dancing in the road — a sitter gets up and leaves after a few
seconds or when the car crawls up (like the standing moose). Cap simultaneous intruders per 100 m.

## Tests

Seeded EditMode fixtures (`Tests/EditMode/Actors`): car approaching fast/slow, stopped car, horn in startup,
headlights on/off, two groups, restart mid-stumble, rebase of the floating origin. Assert transitions and times,
not only end positions. Run a new test against the unfixed code once and see it fail (lessons 2026-12-08). Then a
night drive through a real town centre in the build.

## Project rules

Plan in `tasks/`; read `tasks/lessons.md`. Keep the tone slapstick, no injury. Update docs, Help, CHANGES. Never
`git add -A`. More: `.claude/skills/README.md#project-rules`.

_Adapted from `tune-enemy-ai` in MengTo/Skills, MIT © 2026 Meng To — see `.claude/skills/LICENSES/`._
