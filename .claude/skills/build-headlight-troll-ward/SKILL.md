---
name: build-headlight-troll-ward
description: The driver's-seat folklore twist for Grand Tour Norway - from the first-person cabin view, flash the high beams (a little "sunrise") or sound the horn at the right moment to turn a troll on the road to stone, with hands on the wheel, the stalk and the light that connect on the visible frame. Use for first-person cabin controls, hands/steering-wheel poses, aiming from the cabin, or the troll-ward mechanic.
---

# Headlight troll ward

Folklore: trolls turn to stone in sunlight. In the game, a troll stepping onto a dark road at night can be stopped by
a burst of light — the high beams — timed while it is in the beam. A troll caught in daylight is already stone (a
roadside rock with a face). Keep it comedic and eerie, never gory. Owner approves before building; creatures come
from `build-folklore-creatures` and the actor system (`build-roadside-actor-system`).

## Cabin view and hands

- The driver's-seat camera is `CameraRig` view 3. Look input (mouse/drag) is clamped and suspended when the map or
  Help opens; release held inputs on blur; ignore the first pointer delta on return.
- Hands on the rim from the real steering value (one value drives physics, uprights, the dash wheel and the hands,
  see `model-rally-cars`). Two-bone arm reach toward fixed grip points on the rim, elbow poles outward-down.
- The stalk: a left-hand flick toward the dashboard for the high-beam flash (key: propose `L` or a pad button — check
  the controls table and `CarInput.cs` for free keys; touch: a button in `Hud.uxml`), the right hand stays on the rim.

## The ward as an event

| Step | Rule |
|---|---|
| Trigger | the flash input crossing its marker in sim time (a frame spanning the marker still fires once) |
| Beam | headlight cone from the car's lamps (`CarEffects` headlights), range ~60–100 m with high beams |
| Hit | the troll is inside the cone and in line of sight at the flash frame (raycast from the lamps, blockers first) |
| Effect | troll freezes, greys and cracks to stone over ~1 s; becomes a static roadside prop with a collider; stage keeps it |
| Cooldown | short (the "battery"), visible on the dash; a miss shows the beam hitting nothing |
Daylight (sun above the horizon from `SkyAndTime`) means no living trolls at all — at midnight sun in the north they
stay hidden in the forest.

## Check in play

Record a night stage at narrow and wide aspect: the flash frame, the troll's frame of contact, a miss, two trolls,
a troll behind a house (blocked), a room of two clients (seeded, same outcome), reduced motion (no flicker flash —
use a steady beam). One effect per flash, one stone per troll.

## Project rules

Plan first; read `tasks/lessons.md`. Update the controls tables, Help, CHANGES. Never `git add -A`. More:
`.claude/skills/README.md#project-rules`.

_Adapted from `build-first-person-spellblade` in MengTo/Skills, MIT © 2026 Meng To — see `.claude/skills/LICENSES/`._
