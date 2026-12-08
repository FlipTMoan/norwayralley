---
name: build-norwegian-farm-life
description: Make Norwegian farmland alive along the roads of Grand Tour Norway - fields and leys by season, haymaking on hesjer, white silage bales, red barns with låvebru, summer farms (setrer) in the mountains, sheep and cattle on mountain pastures and on the road, tractors, cattle grids, stone fences. Use when farmland looks empty, for seasonal fields, or farm animals as roadside life and hazards.
---

# Farms and summer pastures

Farmland is where most rural Norwegian roads run. Make the driver read the season and the farm from the car.

## Where farms are (data)

- OSM `landuse=farmland/meadow/farmyard`, `building=farm/barn/farm_auxiliary`, `place=farm`, setrer as
  `place=isolated_dwelling` / `building=hut` in mountain pastures, `barrier=cattle_grid`, `barrier=gate` on roads.
- NIBIO AR5 (cultivated land, pasture) as a possible richer layer (check licence/CORS; bake through `bake/`).
- SSB statistics for shares (grass vs grain by region) when tuning distributions — record the table in the plan.
- Ground: `World/LandcoverSplat.cs`; houses: `HouseStyles` (farmhouse, barn colours: red barn, white/yellow house).

## Season and region

| Season (stage date) | Field look |
|---|---|
| May–June | bright green leys, spring ploughing brown on Østlandet grain land |
| July | first hay cut: stripes, rows of white/green round bales ("traktoregg"); a few hesjer (hay drying racks on wires) as a traditional touch, more in Vestlandet/inland valleys |
| August–September | yellow grain (Østlandet, Trøndelag, Jæren), second cut, potatoes |
| Winter | snow-covered fields with fence lines and snow poles; bales stacked by the barn |
Vestlandet: small steep fields, stone walls; Jæren: flat, stone fences, big barns; Gudbrandsdalen/Østerdalen: big
old farms (tun) with many buildings; Nord-Norge: small farms by the shore.

## Animals and machines (roadside life)

- Sheep on mountain pastures and roads in summer (utmarksbeite, June–September), with bells; they lie on warm asphalt
  and move slowly — a hazard like the moose, through the actor system (`build-roadside-actor-system`), seeded.
- Cattle behind fences, a cattle grid where the road enters the pasture (rattle cue: `build-driving-audio`).
- A slow tractor with a trailer on a country road (traffic is not in the game yet — plan it).

## Render cheaply

Instance bales, hesjer, fences and posts per near tile like other props (`SignMesh`/`LightMesh` pattern); stripes and
stubble in the ground shader, not geometry; seeded placement by OSM id and cell so they stay put on reload; nothing on
the drawn road.

## Prove it

Shots of one farm valley in June, August and winter (`PreviewShots -previewLook`), a drive past sheep on the road,
a cattle grid, an overview checking the rendered share (lessons 2026-12-03). EditMode tests for placement rules.

## Project rules

Plan first; read `tasks/lessons.md`. Update `unity/README-world.md`, CHANGES, Help if gameplay changes. Never
`git add -A`. More: `.claude/skills/README.md#project-rules`.

_Adapted from `build-game-farming` in MengTo/Skills, MIT © 2026 Meng To — see `.claude/skills/LICENSES/`._
