---
name: build-car-garage
description: Build or extend the car chooser / garage of Grand Tour Norway - car cards, liveries (e.g. Norwegian rally colours, rescue/municipal schemes), wheels, roof racks, ski boxes, studded winter tyres, a lit preview, and saving the choice so the same build drives and shows to friends. Use for customisation, the start-screen chooser, or loadout persistence.
---

# Car chooser and garage

Ship the round trip first: open the chooser from the start screen, change one thing, START ENGINE, drive, reload,
come back — the change is still there, and a friend in the room sees it.

## What exists

- `Vehicle/Garage.cs`: wire ids (`porsche`, `carrera`, `turbo930`, `volvo240`, `mv6`, `ranger`, `baja`), names, CC BY
  credits, card stats; `Choosable` order; unknown ids fall back to the 911. Choice in localStorage `rally.car`
  (via `Plugins/WebGL/dom.jslib`), sent to peers in the room (`Net/StatePacket.cs`, `Session.cs`).
- Chooser UI: `UI/Hud.uxml` `carCards`/`carHint`, `HudController.SetCars`; pictures from `Editor/CarGarageBuilder.cs`.
- legacy-js: `porsche` and `buggy` only; it must keep working when a Unity player sends an id it does not know.

## Design a loadout

- Stable option ids per car model, versioned key per car (e.g. `rally.garage.<carId>.v1`), each option list starting
  with the factory choice. Retired ids fall back one option at a time, never wipe the save.
- Draft on entry; preview applies to the visible car; **Cancel** restores the saved one, **Apply** validates and saves,
  **Factory** previews the defaults before saving. A mesh/texture that loads late is attached only if car, slot and
  option still match the draft.
- Wire format: add fields so an old client (and the JS game) ignores them; never change the meaning of the car id.
- Norwegian-flavoured options worth considering (owner decides): studded/winter tyres that change grip on snow/ice
  only if the sim models it (`CarSpec`/`CarSim` — performance options must come from data and be tested on a repeatable
  stretch), roof box/ski rack, mud flaps, rally plates, liveries in national-team or classic Norwegian rally styles
  without real sponsor logos.

## Make finishes readable

One fixed light set (a broad overhead strip, a vertical side reflection, a dim fill for tyres), fixed exposure while
comparing swatches; solid, metallic, satin. Check again under the game's own low Norwegian sun and street lights
(`SkyAndTime`). Rotate slowly with a way to stop.

## Prove it

Two finishes under the same light; two rims standing and rolling; change car A, switch to B, back to A; cancel,
apply, reload, factory-preview; an old save with a retired id; a crest and full lock (no floating parts); a room with a
JS client and a Unity client. Write EditMode tests for the loadout store (`Tests/EditMode/Vehicle`).

## Project rules

Plan in `tasks/`; read `tasks/lessons.md` (2026-11-20 car chooser). Update `unity/README.md#cars`, Help, CHANGES.
Never `git add -A`. More: `.claude/skills/README.md#project-rules`.

_Adapted from `build-custom-car-garages` in MengTo/Skills, MIT © 2026 Meng To — see `.claude/skills/LICENSES/`._
