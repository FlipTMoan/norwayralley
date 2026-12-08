---
name: build-grand-tour-roadtrip
description: Build the road-trip progression of Grand Tour Norway - a tour of Norway in legs (e.g. Lindesnes to Nordkapp, the 18 National Tourist Routes), regions as zones, objectives, rewards, saves and continue - in vertical slices on the existing stage, route and save code. Use when adding a campaign, tour mode, progression, or a save/continue flow.
---

# The Grand Tour road trip

The game's name promises a journey. Build one playable loop before any scope: start screen → pick the tour → drive
leg 1 → finish → reward → continue next session at leg 2.

## Contract first

- Inspect: `Gameplay/GameController*.cs`, `GameFlow.cs` (phases, penalties, resets), `SavedRoutes.cs`,
  `TrackBake.cs`, `ShareLinks.cs`, `Track/StageRoute.cs`, `RoadWalk.cs`, tourist routes in the template, localStorage
  keys `rally.*` via `dom.jslib`.
- Data, not code: a tour = ordered legs (start/end lat-lon or a tourist route id, OSRM profile, region, title,
  landmark, objective). Keep authored tour data apart from the player's progress.
- Natural legs: Lindesnes fyr → Kristiansand → Stavanger (Preikestolen) → Bergen → Sognefjellet → Geiranger/
  Trollstigen → Atlanterhavsveien → Trondheim → Helgeland coast → Lofoten → Senja → Alta → Nordkapp. Ferries where
  the road needs them (planned). Regions match `HouseStyles.RegionAt` and the bioclimatic regions.

## Slices, in order

1. One leg as a stage with start, finish and time (exists — reuse).
2. Progress record: legs done, best times, penalties, collected stamps; versioned and migrated; written once at
   finish, idempotent on a reload or double finish.
3. Continue: the start screen offers "next leg"; the leg's area prefetched (`RoutePrefetch`, saved-route pinning in
   `GeoCache` so the downloads stay).
4. Objectives per leg: "reach Geiranger before sunset" (`SkyAndTime`), "no speed fines", "no moose hits".
5. Rooms: a tour leg is a normal stage for guests (`?route=…`), so mixed JS/Unity rooms still work.
Do not add a second system until the previous slice has a test, a drive and a stable save.

## Boundaries

Deterministic, serialisable state; outcomes from the sim (finish, penalties), never from visuals; one clock for stage
time; fixtures to jump to "leg 7 done", "empty save", "old save version".

## Validate

EditMode tests for the tour data and save migration; a real drive of one leg in the build; reload/continue; loss
(retire) and retry; a phone. Report baseline failures separately.

## Project rules

Plan in `tasks/plan_<yyyymmdd>_grand_tour.md` with the owner; update README, Help, ARCHITECTURE, CHANGES. Never
`git add -A`. More: `.claude/skills/README.md#project-rules`.

_Adapted from `build-isometric-arpg` in MengTo/Skills, MIT © 2026 Meng To — see `.claude/skills/LICENSES/`._
