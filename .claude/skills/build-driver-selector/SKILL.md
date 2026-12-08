---
name: build-driver-selector
description: Add a driver / co-driver chooser to Grand Tour Norway's start screen next to the car cards - roster data, portraits, a small 3D preview, keyboard/touch selection, saving the choice in localStorage and sending it to a friends room without breaking JS clients. Use for any crew or character selection UI.
---

# Driver and co-driver chooser

Copy the car chooser, do not invent a second system: `UI/Hud.uxml` `carCards`/`carHint`, `HudController.SetCars`
(card per entry: picture, name, stats; selected outlined), pictures generated in the editor like
`Editor/CarGarageBuilder.cs` → `Runtime/UI/Resources/UI/Cars`, ids in a `Garage`-style table, stored through
`Plugins/WebGL/dom.jslib` in localStorage (`rally.driver`, `rally.codriver`).

## Roster entries

Stable id, name, role (driver / co-driver), short line (home town, a trait), portrait, optional 3D preview model,
credit/licence line. Keep "selected" separate from "confirmed": the game uses the confirmed id on START ENGINE.
Unknown or retired ids fall back to the default one entry at a time.

## The preview

A portrait card is enough to start. A live 3D preview (a second camera rendering to a RenderTexture shown in the card)
costs memory on WebGL — only if the owner wants it; keep the current figure visible while the next loads, discard
stale loads by a request token, no double confirm.

## Rooms

Send the ids as new optional fields in the hello/state messages (`Net/Session.cs`, `StatePacket.cs`); old Unity and JS
clients must ignore them (the JS game only knows its own fields). Never change the meaning of an existing field.

## Verify

Keyboard (arrows/Enter), mouse, touch at phone widths (cards wrap, the start column scrolls), gamepad; switch quickly
A → B → C; reload keeps the choice; a retired id; a room with a JS client. EditMode tests for the store and the
fallback.

## Project rules

Plan in `tasks/`; read `tasks/lessons.md` (2026-11-20 car chooser). Update the start-screen docs, Help, CHANGES. Never
`git add -A`. More: `.claude/skills/README.md#project-rules`.

_Adapted from `build-3d-character-selector` in MengTo/Skills, MIT © 2026 Meng To — see `.claude/skills/LICENSES/`._
