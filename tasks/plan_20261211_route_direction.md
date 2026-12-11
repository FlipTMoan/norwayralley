# CHOOSE ROUTE: drive a route the other way (2026-12-11)

Owner: "When selecting route allow user to switch direction. Indicate w arrow on map and route text."

## Design
- A reversed route is the ordinary `?route=osrm:B;A;profile` link (ends swapped). No new link field: start pose, finish
  gate, checkpoints, pace notes, seeding, the address bar and a room's `RoomRoute` query all follow from the link, and
  legacy-js / old links read it unchanged.
- Map events gain an optional `reverse` (MY ROUTES drive, tourist DRIVE) and `{ev:'swap'}` (pins swapped; C# swaps
  `pinRoads`). Missing = as before.
- A saved route driven the other way reads its stored line backwards (`SavedRouteList.FindEitherWay`), offline too.
- Arrows: rotated SVG divIcons every 90 screen px along the stage line and the selected tourist line, re-placed on
  `moveend`; tourist parts chained from the start end.
- Text: tourist rows "A → B · n km" (nearest settlement within 5 km of each end, stedsnavn `/punkt`, else a compass end);
  MY ROUTES names flipped ("B → A" or "(other way)"); status line.

## Steps
- [x] C#: `ShareLinks.Osrm(…, reverse)`, `SavedRouteList.FindEitherWay`, `DriveTouristRoute/DriveSavedRoute(id, reverse)`,
      `StageLine` reversal, tourist rows carry `a`/`b`, `swap` event
- [x] Template: ⇄ between START/FINISH, ⇄ on MY ROUTES and tourist rows, arrows, direction text, protocol comment
- [x] EditMode tests (2) + full suite
- [x] JS-only preview of the map (arrows both ways, swap)
- [x] Dev build in a headless Chrome: tourist route driven reversed, log shows the start at the other end
- [x] Docs: unity/README.md, Hud.uxml Help, ARCHITECTURE.md, CHANGES.md

## Review
- EditMode: 840/840 passed (incl. `ShareLinksTests.AReversedRouteIsTheSameLinkWithItsEndsSwapped`,
  `SavedRoutesTests.ASavedRouteIsFoundTheOtherWayForAReversedDrive`). ProjectSettings / URP asset unchanged after the runs.
- Dev build (Build/WebDev) in an isolated headless Chrome, Pages layout: Gaularfjellet row "Sande → Balestrand", ⇄ →
  "Balestrand → Sande", DRIVE → `stage: loading ?route=osrm:61.21679,6.55953;61.32648,5.80166;driving`, the car at
  61.21679, 6.55952 (end b, Balestrand) heading −59° (towards Sande); MAP shows the stage line with arrows westwards.
- Not done: the Unity start pose for a reversed *saved* route was not driven in the browser (covered by the FindEitherWay
  test and the shared link path); no HUD route title exists, so no HUD text changed.
