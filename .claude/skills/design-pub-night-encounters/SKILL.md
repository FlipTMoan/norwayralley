---
name: design-pub-night-encounters
description: Decide where, when and how often Grand Tour Norway's street-life encounters happen - late-night revellers outside pubs, bars and nightclubs, a bygdefest at the community hall, 17. mai crowds, sheep on mountain roads - from real OSM places and the game clock, seeded so a friends room meets the same thing. Use for spawn places and times, pacing, caps and difficulty along a stage.
---

# Street-life encounters along a real road

Encounters are decisions for the driver, not head counts. They come from **real places**: no pub in the data, no
revellers there.

## Where and when

| Encounter | Where (data) | When |
|---|---|---|
| Pub night | OSM `amenity=pub/bar/nightclub` within ~60 m of the drawn road, in `place=town/village` centres | Friday/Saturday after ~23:00 game time (`Presentation/SkyAndTime.cs` hour); empty by day |
| Bygdefest | OSM `amenity=community_centre` (grendehus/samfunnshus) on a rural road | Summer Saturday nights |
| 17. mai | town centres, the main street, school (`amenity=school`) | the game date 17 May, daytime: a slow parade, flags, children — slow-driving only, no scuffles |
| Sheep / cows on the road | mountain pasture (OSM `landuse=meadow`, above the tree line, cattle grids) | summer |
| Moose | NVDB 291 wildlife danger stretches (exists: `Actors/SpawnRules.cs`) | any time, more at dusk |

Fetch the places through the bundle first (`Geo/Bundle/BundleSource`, OSM layers) and live Overpass otherwise;
as of 2026-12-08 the bundle keeps `amenity` only on polygons (`POLY_TAGS` in `bake/bake_osm.py`), so a pub mapped
as a point is not in it — plan a bake change or ask Overpass for those, and say which in the plan.

## Compose and pace

Objective (get through town on time), space (street width from `RoadWidths`, parked cars, kerbs), roles (the swayer,
the stumbler, the sitter, the friend who pulls them back), timing, recovery room after each one, reward (a clean pass,
a near-miss shout). One new pressure at a time; at most one group per block; quiet stretches between towns. Stages
pass through few towns — a whole endless stage (`Track/RoadWalk.cs`) should not become a pub crawl.

## Determinism

Plan encounters per stage sector from the stage seed and sector index with `RallyRandom` (like `SpawnRules`), so
every client in a room (`Net/Session.cs`) and every replay meets the same people at the same metre. Free drive uses
the same rule keyed by tile.

## Validate

Seeded starts for each encounter, a stage through a town at 23:30 on a Saturday and at noon on a Tuesday (nothing),
17 May, a room with two clients. Measure frame time with a crowd (`?bench`). Tone check with the owner: slapstick,
no injury, no real people or businesses named.

## Project rules

Plan in `tasks/`; new actor kinds need owner approval (Actors are moose-only since 2026-12-08). Update docs, Help,
CHANGES. Never `git add -A`. More: `.claude/skills/README.md#project-rules`.

_Adapted from `design-game-encounters` in MengTo/Skills, MIT © 2026 Meng To — see `.claude/skills/LICENSES/`._
