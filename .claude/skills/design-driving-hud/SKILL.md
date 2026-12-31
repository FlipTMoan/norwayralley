---
name: design-driving-hud
description: Design and implement Grand Tour Norway's HUD and overlays (Unity UI Toolkit Hud.uxml/uss, the WebGL template's DOM overlays, legacy-js index.html) - speedometer, gear/rpm, stage clock, pace notes, damage, speed-camera warning, minimap/compass registered to real coordinates, the CHOOSE ROUTE map, LOG bar, Help and translucent panels readable over snow, sky, fjord and forest. Use for any on-screen UI change.
---

# Driving HUD

_Updated 2026-12-16 (rules cleanup: the red X rule has its home here)._

Lay out on real frames, not mockups: a bright snowfield under a white sky, dark spruce forest, a fjord with sun
glare, a lit town at dusk. A panel that reads on one must read on all four.

## Where it lives

- Unity UI Toolkit: `Runtime/UI/Hud.uxml`, `Hud.uss`, `HudController.cs` (element names match the uxml: `speed`,
  `gear`, `rpmBar`, `clock`, `turnBox`/`noteDist`/`noteKind`, `surface`, `damageBar`, `slowReason`, `repairPanel`,
  `touchControls`, `hudButtons`, `logMini`, `loadCheck`, `helpOverlay`…), `HudSource.cs`, `SpeedCameraHud.cs`,
  `LogWindow.cs`. The direction arrow lies on the road (`Gameplay/RoadArrow.cs`), not in the HUD.
- DOM over the canvas: `Assets/WebGLTemplates/Rally/index.html` (CHOOSE ROUTE: Leaflet map, place search via
  Kartverket stedsnavn, MY ROUTES, tourist routes, attribution footer) bridged by `Plugins/WebGL/dom.jslib`.
- legacy-js: `index.html`, `src/style.css`, `src/main.js`, minimap in `src/terrain.js`, route map `src/map.js`.

## Panels that stay readable

Set label, value, icon and disabled colours first; give each panel a tinted backing that still works with no
backdrop blur (WebGL 2 / UI Toolkit has no real backdrop sampling — fake glass with tint + edge highlight); a fine
edge line to separate it from snow or sky. Text at native density. Norwegian touches: road numbers in the
E/Rv/Fv sign styles (green E-road plate, `SignCatalog` colours) for the current road, place names from
Kartverket stedsnavn, metric units, 24 h clock, `km/t` only if the owner wants Norwegian labels (the game's UI is
English).

**Every popup has a red X** (owner rule 2026-12-15; canonical here): Help, SETTINGS and its panels, CHOOSE ROUTE, TOP 10,
friends' routes, the LOG panel and any new overlay get a red cross close button that stays in view on a phone (lessons
2026-12-16: present but off-screen is a failure). Check desktop and phone width. **Not** the quick TIME and WEATHER bars while driving
(owner 2026-12-31): their lit button closes them. A button that opens something changes colour at once, before it opens.

## Map and compass on real coordinates

The game already has a projection (EPSG:25833, `Core/Coords.cs`; JS `src/geo.js`). Register every map/minimap through
it — never fit a picture by eye. Check with a fourth landmark far from the others. North-up: rotate the player arrow;
heading-up: rotate map and markers together. Use one transform for drawing markers and for turning clicks into
coordinates (pins snap to roads via OSRM within 1 km). Norway-only map: the outline from geoBoundaries
(`Geo/Outline/NorwayOutline.cs`).

## Fit the HUD to play

- One owner per cluster with its full rectangle reserved; on narrow screens collapse secondary text first, keep speed,
  pace note, damage and warnings.
- Values come from one game snapshot per frame; timers from the simulation clock (pause/Help freezes them).
- Opening a full panel (map, Help) suspends driving input and returns it cleanly; `Esc`/`H`/`F1`/CLOSE share one
  close path. Real key/pad/touch hints; Help text kept in step with the controls table.
- A phone media rule must come after the rule it overrides (lessons 2026-12-08); measure boxes, don't trust CSS.

## Review the moving frame

Drive past a snowfield, through forest, along a fjord and into a town at dusk; take damage, trigger a speed camera,
open and close the map and Help, finish a stage. Smallest phone portrait and landscape, a 4K window, 200 % DPR. Check
hit boxes, not just pixels. In the hidden Chrome tab trust `getBoundingClientRect()` over stale screenshots.

## Project rules

Plan in `tasks/`; read `tasks/lessons.md`. Any UX change updates README/unity README, the in-game Help, CHANGES.
Never `git add -A`. More: `.claude/skills/README.md#project-rules`.

_Adapted from `build-wayfinder-hud` and `design-glass-game-hud` in MengTo/Skills, MIT © 2026 Meng To — see
`.claude/skills/LICENSES/`._
