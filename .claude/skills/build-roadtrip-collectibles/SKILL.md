---
name: build-roadtrip-collectibles
description: Build a road-trip collection for Grand Tour Norway - stamps for tourist-route viewpoints, landmarks passed, towns visited, ferries taken, troll figurines, postcards, a sign-spotter album of N-300 signs - with one item source of truth, atomic awards and safe saves. Use for collectibles, achievements, a journal/album screen, or any inventory-like persistence.
---

# Road-trip collectibles

One item list, one owner, every award atomic. Collectibles come from real places the car actually reached, so they
double as a memory of the trip.

## Item contract

- Stable ids (`viewpoint:<osm id>`, `town:<name>`, `ferry:<nvdb id>`, `sign:<N-300 code>`, `troll:<seed>`), a
  definition table (title, category, region, picture, how earned) apart from the player's owned set (id → first date,
  count, best time). UI reads definitions by id; no copied text in UI code.
- Version the saved set (localStorage `rally.*` through `dom.jslib`; IndexedDB `rally-cache` is for geodata, not
  progress) and migrate; a retired id stays owned, shown as "legacy".

## Earning rules

| Collectible | Earned when |
|---|---|
| Viewpoint stamp | the car stops (< 5 km/h) within the rest area of a National Tourist Route viewpoint (`tourism=viewpoint`) |
| Town | the car drives through `place=town/city` centre |
| Sign album | the car passes an NVDB sign plate of a new N-300 code (`SignCatalog` codes) |
| Ferry | a ferry crossing completed (when ferries exist) |
| Troll / folklore | a creature encountered (`build-folklore-creatures`) |
Award = validate (not owned / count limit), compute the new set, commit once, then persist; repeated events in one
frame or a stage restart cannot double-award. Multiplayer: each player's own collection; the trigger is local.

## Album UI

A panel from the start screen (UI Toolkit, `Hud.uxml` pattern; one close path with `Esc`), filter by region and
category, a map of where each was earned (projection via `Core/Coords.cs`), keyboard and touch, no drag-only actions.

## Test

Duplicate trigger, two at once, restart mid-stage, reload, old save version, empty save, a friends room. Count of
owned ids only grows except by an explicit reset.

## Project rules

Plan first with the owner; update README, Help, CHANGES. Never `git add -A`. More:
`.claude/skills/README.md#project-rules`.

_Adapted from `build-game-inventory` in MengTo/Skills, MIT © 2026 Meng To — see `.claude/skills/LICENSES/`._
