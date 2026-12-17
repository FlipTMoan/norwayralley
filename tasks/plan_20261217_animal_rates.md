# Plan 2026-12-17: realistic, rare animal encounters (all species)

Owner: "There are way to many moose showing at dovrefjell. A typical 2 hour ride would show 1-2 mouse [moose]." Then:
"same with muskox, they are even more rare than moose", and "do this for all animals".

## What the code spawns
Only five kinds exist (`ActorKind`): moose, muskox, reindeer (semi-domestic herds and wild), bear, wolf. There are no sheep,
deer, lynx, foxes, birds or folklore figures in the actor system, so nothing to tune there (sheep on mountain roads would be a
new feature, not part of this change).

## Measuring (real routes, the seeded planners)
- `Tests/EditMode/Actors/Fixtures/wildlife_routes.txt`: five real routes sampled every 25 m (made by
  `Fixtures/make_wildlife_routes.py`): OSM roads by ref (shortest path), NVDB 291 Viltfare stretches within 40 m (as
  `GameController.WildlifeAlong`), `SpawnRules.MuskoxArea`, DTM10 heights.
  | route | km | on NVDB 291 stretch | in muskox range |
  |---|---|---|---|
  | E6 Dombås–Hjerkinn–Kongsvoll–Oppdal | 79.6 | 16.4 km (21 %) | 47.7 km |
  | E6 Lillehammer–Otta–Dombås | 161.6 | 8.5 km (5 %) | 0 |
  | Rv7 Gol–Haugastøl–Eidfjord | 142.6 | 3.4 km (2 %) | 0 |
  | E6 Alta–Lakselv–Karasjok | 247.4 | 0 | 0 |
  | Rv25 Elverum–Trysil | 64.0 | 13.9 km (22 %) | 0 |
- "A 2-hour drive" = 140 km (70 km/h average). Rates are at the default animal density 2.

## Targets (per 100 km of road at density 2)
| species | where | target / 100 km | per 2-h drive (140 km) | source / reasoning |
|---|---|---|---|---|
| reindeer herds | Finnmark, winter | 3 | ~4 | owner: "fairly common" in Finnmark; herds on and by the E6 are a normal winter sight, but not one every 3 km |
| reindeer herds | other herding areas, winter | 1 | ~1.4 | Trøndelag/Nordland/Troms herds: seen on many drives, not all |
| wild reindeer | wild reindeer areas above ~900 m | 0.4 | ~0.3 on Rv7/E6 over the fjell | wild herds shun roads (Hardangervidda, Snøhetta); a herd near the road is a lucky sight |
| moose | Dovrefjell E6 (21 % on stretches) | ~1.2 (0.05 per km of stretch, `ZoneDensity` 0.025) | 1–2 | owner's own experience on Dovrefjell; stretches mark where moose cross, so routes with fewer stretches see fewer |
| muskox herds | inside the Dovrefjell range | 0.2 | ~0.1 per crossing (most crossings none) | owner: "even more rare than moose"; ~300 animals, mostly away from the E6 |
| bear | bear regions, awake | 0.03 (× light: 0.045 at dusk) | ~0.04–0.06 | ~150 bears in Norway, mostly by the borders; most drivers never see one |
| wolf | wolf zone | 0.02 (0.03 at dusk) | ~0.03–0.04 | ~100 wolves in Norway, shy, mostly at night |
| wolf | elsewhere (wanderer) | 0.0008 | ~0.001 | dispersing young wolves cross the country, extremely rarely seen |

Ordering checked by a test: reindeer (Finnmark) > moose (Dovrefjell) > muskox (in its range, also per 100 km inside it,
against the moose there) > bear, wolf.

## Steps
- [x] Read lessons, project rules, actor code; measure before (dotnet harness against the planners, fixture routes).
- [x] Retune `SpawnRules.ZoneDensity`, `SpawnRules.MuskoxDensity`, `WildlifeRules` rates (constants only; planning stays
      seeded: same seed, sector and route give the same animals).
- [x] `WildlifeRateTests` (new): rates on the real routes over many seeds, the ordering, muskox below moose inside the range.
- [x] Existing tests that counted animals at the old rates run at a scaled density (the planners are linear in density).
- [x] Docs: Inspector tooltip, Hud.uxml help, unity/README.md, unity/README-world.md, CHANGES.md, tasks/test_spots.md.
- [x] EditMode run in the private clone (HEAD + these hunks): 1384/1384 passed (2026-12-17 17:12 UTC).

## Review
Before → after, per 100 km at density 2 (seeded planners on the fixture routes; 2-hour drive = 140 km):
| route | moose | muskox herds | reindeer herds | bear | wolf |
|---|---|---|---|---|---|
| E6 Dovrefjell (79.6 km) | 62 → 1.16 (1.6 per 2 h) | 42 → 0.11 per 100 km of route; 70 → 0.18 inside the range; 33.5 → 0.09 per crossing, 91 % of crossings none | Jan 2.1 → 0.21 (wild) | 0 | 0.045 → 0.0012 (wanderer) |
| E6 Gudbrandsdalen (161.6 km) | 15.5 → 0.27 | 0 | ~0.1 → 0.01 | 0 | 0.045 → 0.0012 |
| Rv7 Hardangervidda (142.6 km) | 7.1 → 0.12 | 0 | Jan 1.9 → 0.17 (wild) | 0 | 0.045 → 0.0012 |
| E6 Alta–Karasjok (247.4 km) | 0 (no NVDB stretch) | 0 | Jan 36 → 3.6; Jul 15 → 1.5 | Jul dusk 0.45 → 0.011 | 0.045 → 0.0012 |
| Rv25 Elverum–Trysil (64 km) | 64.5 → 1.09 | 0 | 0 | Jul dusk 1.6 → 0.04 | dusk 1.2 → 0.03 |
Moose inside the muskox range: 16.1 → 0.28 per 100 km, above the muskox 0.18. Not yet checked by a drive in a build (rates this
low need hours of driving to see; the test is the proof). WildlifeRateTests was not run on the old constants in Unity; the harness
shows the old code at 62 moose per 100 km on Dovrefjell, far outside its 0.71-1.43 band.
