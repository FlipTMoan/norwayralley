---
name: author-real-road-stages
description: Author and tune stages on real Norwegian roads in Grand Tour Norway - OSRM routes, the seeded endless RoadWalk, National Tourist Routes, saved and baked tracks, start/finish placement, pace notes, landmarks and what the driver can see coming. Use when making new stage types, picking or curating routes, fixing an unreadable stage, or tuning stage length, difficulty and rhythm.
---

# Stages from real roads

The level is the country. You do not sculpt it; you **choose and frame** real roads so a stage reads: where am I, what
comes next, where is the finish. Unlike flat-arena games, height is the point — hairpins, passes, fjord shelves,
tunnels and bridges are the content.

## Layers to keep separate

- **Route data**: stage line (`Track/StageRoute.cs`, 4 m samples), the seeded endless generator (`Track/RoadWalk.cs`,
  `RoadNetworkRoute.cs`, `RoadGraphEdges.cs`), OSRM (`Geo/Routing/OsrmRouter.cs`, 1 km snap), tourist routes (the 18
  Nasjonale turistveger: template `index.html`, legacy `src/tourist.js`), saved routes (`Gameplay/SavedRoutes.cs`), baked
  tracks (`Gameplay/TrackBake.cs`, `Geo/Cache/BakeStore.cs`, plan `tasks/plan_20261130_baked_tracks.md`).
- **Drawn world**: roads, junctions, signs, houses — from data, never invented for the stage.
- **Stage marks**: start pad, `Gameplay/FinishGate.cs`, `RoadArrow.cs`, pace notes (`Track/PaceNotes.cs`, positive =
  left), penalties (red lights, moose, speed cameras).
- **Share format**: `Gameplay/ShareLinks.cs` (`?seed=`, `?route=osrm:`, `?drive=`), identical to legacy-js `src/share.js`
  so rooms of mixed clients agree.

## Make a stage readable

1. Purpose of each section: a fast valley run, a technical pass, a town with lights and cameras, a fjord shelf, a
   tunnel. Vary them; a stage of only identical forest road is dull.
2. Landmarks before decisions: a church tower, a bridge, a ferry quay, a lake — visible before the junction they
   explain. Pace notes call the bends; the arrow covers junctions in free drive.
3. Norwegian rhythm: 80 km/h default outside built-up areas, 50 in towns, 60/70 approaches, 30 near schools; gravel
   side roads; single-lane roads with passing places (møteplass); tunnels; toll and cattle grids. Respect them as data
   (NVDB `Fartsgrense`), and let speed cameras and fines do the rest.
4. Start and finish on a safe straight with room for the gate; never inside a tunnel, on a bridge or at a junction.
5. Stage length vs streaming: the start buffer (`Gameplay/StartBuffer.cs`, `RoutePrefetch.cs`) must keep ahead at
   the road's real speed; measure with `PreviewShots -previewStream`.

## Validate

- Deterministic: same seed → same stage, same moose, same signals, in every client (`RallyRandom`); routes snap
  within limits; no stage line through water unless a bridge/ferry exists.
- Drive it in the build both directions at the limit: readable turns, no surprise dead ends, gate and arrow visible,
  pace notes agree with the road (left/right sign convention), no hitch at tile borders.
- Desktop, wheel and phone. Report new failures separately from baseline ones.

## Project rules

Plan in `tasks/`; read `tasks/lessons.md` (road regions, joins, junctions). Update README/unity README (stage types),
Help, CHANGES. Never `git add -A`. More: `.claude/skills/README.md#project-rules`.

_Adapted from `author-game-levels` in MengTo/Skills, MIT © 2026 Meng To — see `.claude/skills/LICENSES/`._
