---
name: build-roadside-food-stops
description: Build Norwegian roadside food stops in Grand Tour Norway - the petrol-station kiosk with pølse i lompe, the veikro (roadside diner), waffles with brunost at a viewpoint café, soft-is in summer, a ferry cafeteria, Christmas lutefisk/rakfisk/pinnekjøtt - as real places from OSM and optional rest/refuel stops tied to the drive. Use when adding stops, a fuel/food system, rest breaks or the look of kiosks and cafés.
---

# Roadside food stops

Build one complete stop first: a real petrol station from OSM on a stage, visible before the turn-off, the car pulls
in, a short stop happens, the stage continues — and the result shows in the game (time, a repair, a stamp).

## Places from data, not invented

- OSM `amenity=fuel` (often with a kiosk/shop), `amenity=fast_food` / `cafe` / `restaurant`, `shop=kiosk`,
  `tourism=viewpoint` (tourist-route rest areas, `highway=rest_area`), ferry quays (NVDB 64 Ferjekai). Fuel stations
  and ferries are planned already: `tasks/plan_20261122_ferries_fuel.md` — extend that plan, do not start a second one.
- Ask through the bundle/Overpass path (`Geo/Osm/OverpassSource.cs`, `BundleSource`); check `bake/README.md` for which
  amenity tags are baked. No brand names or logos on buildings or signs.

## The Norwegian menu (data, one row per item)

| Item | Where / when | Game meaning (owner decides) |
|---|---|---|
| Pølse i lompe / med brød | any petrol-station kiosk, all year | quick stop: a few seconds, small "driver fresh" bonus |
| Vafler med brunost / syltetøy | viewpoint café, tourist-route rest area | longer stop, a collectible stamp (`build-roadtrip-collectibles`) |
| Soft-is | summer only (June–August) | none, a smile — season from the stage date |
| Kaffe og bolle / skillingsbolle | veikro, ferry cafeteria (Bergen area: skillingsbolle) | waiting for a ferry |
| Lutefisk, rakfisk, pinnekjøtt, ribbe | December only, veikro | seasonal flavour |
Keep items, durations and effects in one data table driving the menu, the countdown and the effect.

## Run one stop

1. Anchor: entry from the road, parking bays, the kiosk door — beside the drawn road (`RoadNetwork.Nearest`), solid
   building box (`Buildings.cs`).
2. States `approach → parked → buying → done`; the clock rule is explicit (stage time runs, like `RoadsideRepair`,
   which already holds the car a few seconds and charges time — reuse its pattern in `Gameplay/RoadsideRepair.cs`).
3. Validate once (car stopped in the bay, stop not used yet this stage), apply the effect once, save it with the
   stage state; restarting the stage resets it (`GameFlow` owns per-stage resets).
4. Look: lit kiosk sign at dusk (long Norwegian winter evenings), steam from the pølse grill, people at a bench.

## Prove it

Stop, leave too early, stop twice, restart mid-stop, a friends room (the same stops for everyone), a stage at night and
in summer vs December. EditMode tests for the rules.

## Project rules

Plan first (owner approves gameplay effects); read `tasks/lessons.md`. Update README, Help, CHANGES. Never
`git add -A`. More: `.claude/skills/README.md#project-rules`.

_Adapted from `build-game-cooking` in MengTo/Skills, MIT © 2026 Meng To — see `.claude/skills/LICENSES/`._
