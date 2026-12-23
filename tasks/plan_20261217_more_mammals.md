# Plan 2026-12-17: more mammals (sheep, roe deer, red deer, lynx, red fox)

Owner: "We need all the mentioned animals". The actor system spawns moose, muskox, reindeer, bear and wolf. Add sheep (sau),
roe deer (rådyr), red deer (hjort), lynx (gaupe) and red fox (rødrev) at realistic rates, calibrated against the 2026-12-17
retune (moose 1–2 per 2-hour drive on Dovrefjell; tasks/plan_20261217_animal_rates.md).

Skills: build-roadside-actor-system, build-rigged-roadside-figures, rig-and-animate-roadside-figures, build-norwegian-farm-life
(sheep), test-driving-game. Lessons read (rates per 100 km on real routes, clone from HEAD + own hunks, quick-compile before the
lock, never `pkill -f`, check members in `git show HEAD:`).

## Design
Same architecture as reindeer/bears/wolves: `ActorKind` + `ActorSpec` + `WildlifeRules` (area × season × light × height → rate per
100 km; a Poisson process along the route with a seeded stream per kind, so adding kinds moves no other kind's animals) +
`CrossingActor` moves + `AnimalView` with one shared code mesh per kind and sex (`AnimalMesh` / `AnimalRig` / `AnimalGait`), on the
Actors layer, the car's disc test for hits. Free drive and stages share `PlanSector`, so both get them.

| kind | where (factor 1) | season | light (day / dusk-dawn / night) | per 100 km at density 2 | group | moves |
|---|---|---|---|---|---|---|
| sheep | everywhere in Norway, full on the fjell (from 250 m under the tree line), 0.2 in the lowland, 0.3 in Finnmark | 1 Jun – 15 Sep only (fetched home in the autumn, none in winter) | 1 / 1 / 1 | 4 on the fjell | 2–7 (ewes with bells, lambs) | lie on the road and get up as the car comes (new `Rest`), walk into the road and stand, graze on the verge |
| roe deer | south and east Norway and Trøndelag below the tree line (full 500 m under it), 0.4 in the west (red deer polygon), 0.25 to 66.5° N, 0.05 north of it | all year | 0.3 / 2 / 0.8 | 1.5 | 1–2 | bound across, walk across, watch from the field edge |
| red deer | Western Norway (hand-drawn polygon: Rogaland north of Stavanger, Vestland, Møre og Romsdal, the Trøndelag coast), 0.3 above the tree line; 0.04 elsewhere | all year | 0.3 / 2 / 1 | 1 | a stag alone or hinds 1–5 | cross one by one, gallop across, watch from the field |
| lynx | forest across the mainland (below the tree line), 0.2 above | all year | 0.3 / 1.5 / 1.2 | 0.008 | 1 | walk across, bound across, watch |
| red fox | everywhere, 0.5 above the tree line | all year | 0.25 / 1.5 / 1.5 | 1.5 | 1 | gallop across, trot across, sit and watch (mousing) |

Expected (to be measured on the route fixture): fox ~1.8 per 100 km at dusk/night (2.5 per 2-hour drive), roe deer ~3 at dusk
in the lowland, red deer ~2 at dusk on a fjord road, sheep ~3–4 on a fjell road in July, lynx ~0.01 at dusk (below bear 0.045
and wolf 0.03). Moose stay at 1.16 per 100 km on Dovrefjell.

Hazard and fairness: sheep are on the road or step onto it while the car is still ≥ 60 m away at 80 km/h (lying ones are on it
from the moment they spawn, 350 m ahead); a fast car hits a lying sheep (it needs a second to get up), a crawling car makes them
get up and walk off. Small animals cost little on a hit (fox 7 kg: 5 s, lynx 20 kg, roe deer 25 kg: 8 s, sheep 75 kg: 10 s,
red deer 130 kg: 15 s).

Phones: shared meshes (one per kind and sex, built on first use), ≤ 2.5 k triangles each; a strict cap on live animals in
`ActorManager` (`MaxLive`: 32, phone budget 16; a plan over the cap is dropped, logged); measure mesh bytes in a test.

## Steps
- [x] Read lessons, project rules, skills' contract, the actor code and the rates plan.
- [x] Private clone `~/rally-bake/work/mammals` = HEAD + the shared tree's rate files (17–18 December; suite 1449 of 1451, one failure: the
      bell test looked under y 0.45 m, the bell ends at 0.46).
- [x] Roe deer and red deer shipped separately on 2026-12-21 (own rates, areas and `ActorKind` values; plan_20261221_reserve_wildlife.md).
- [x] 2026-12-23, worktree `mam2` on main 3c70fa4: sheep, lynx, fox ported onto the live Actors code: `ActorKind` 7–9, `ActorSpec` (`Shy`, `DrawM`),
      `ActorMove.Rest`, `WildlifeRules` (season, light, height, rates, planners, `InSight`), `CrossingActor` (rest, get up, turn back), rigs, gaits, meshes, `AnimalView`.
- [x] Gameplay: plan log counts, debug links `&sheep &lynx &fox`, `LimitAnimals` (32 / 16 alive, × 0.75 from QUALITY's half-birds step; `AnimalView.Lite`), `OpenGround`.
- [x] The five existing routes: every other animal stands where it stood (200 seeds × 6 times compared bit for bit with main; pinned in `WildlifeRateTests`).
- [ ] Two more fixture routes (E39, Rv2): not added; they were for the deer. The rates there were measured from the December fixture.
- [x] Tests: season, region, time of day, rates on the routes, order, determinism, sight, fairness, the live cap, mesh sizes and bytes.
- [x] Pictures: studio sheets and beside a real road.
- [x] Docs: CHANGES.md, unity/README.md, unity/README-world.md, Hud.uxml help, ARCHITECTURE.md.

## Changed from the December version
- Deer, their west polygon and rates: the live ones stay. The deer do not turn back from a fast car (`Shy` only on the three new kinds).
- New: a flock is on the road only where the road's line shows it from 100 m both ways; no loose sheep or lynx in towns; no reserve factor for sheep; the three never at a bridge, in water
  or in a house; draw distance and shadows by device; the cap follows the QUALITY ladder. A grazing flock starts 6 m off (was 3), so bunching up never puts it on the road.

## Review (2026-12-23)
- Rates measured, per 100 km (400 seeds, density 2): sheep in July 3.56 Dovrefjell, 2.45 Hardangervidda, 0.99 Finnmark, 0.84–0.87 Gudbrandsdalen, Trysil, Solør and Sunnfjord
  (63–75 % of the flocks on the road); foxes 1.97–2.19 at dusk, 0.29–0.33 by day; lynx 0.012 at dusk below the tree line (Rv25: bear 0.040, wolf 0.030).
- Lynx is rarer than bears and wolves where those live; outside their areas it is the likelier of the three (0.012 against a wandering wolf's 0.0012).
- Not checked: a browser build, a phone, a drive through a natural flock.
- EditMode suite: 1791 tests, 1788 passed, 0 failed, 3 skipped.
