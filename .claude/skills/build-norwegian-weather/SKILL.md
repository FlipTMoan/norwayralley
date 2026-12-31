---
name: build-norwegian-weather
description: Add Norwegian weather and seasons to Grand Tour Norway - rain on the windscreen and lens, wet roads, fog in fjords, drizzle on the west coast, snowfall and snow cover, winter roads, polar night and midnight sun - optionally driven by real forecasts from MET Norway (the Yr data). Use for rain drops on glass, wetness/grip, fog, snow, season presets or a weather/time-of-day UI.
---

# Weather and seasons

_Updated 2026-12-16 (rules cleanup: what exists now; canonical home of the snow rules)._

What exists (2026-12-16): weather from MET Norway / season climate / the player's choice (`Core/Weather.cs` WeatherState,
`GameController.Weather`, SETTINGS WEATHER, `&w=`); clouds and fog in `SkyAndTime` / `SceneLook`; falling rain, sleet and snow
(`Core/Precipitation.cs`, `Presentation/PrecipitationView.cs`); ground fog (`Core/GroundFog`); the season's snow cover, snow line,
leaf season and tree snow (`GameController.Snow`, `World/Shaders/SnowSeason.hlsl`); winter roads by maintenance class and wet /
winter asphalt (`Core/WinterRoads`, `GameController.RoadsideWinter`, Rally/Road); snow poles and snowbanks
(`Roads/RoadsideWinter*`); drifting snow in wind (`Core/SnowDrift`, `World/Shaders/SnowDrift.hlsl`, `Presentation/SnowVeilView`). Not yet: lens / windscreen drops and wipers (below), weather in the road grip (`WinterRoads.At` takes
date and place only). The light is latitude- and date-aware (`Presentation/SkyAndTime.cs`). Plan new parts in
`tasks/plan_<yyyymmdd>_weather.md`; `tasks/plan_20261209_seasons_daylight_weather.md` is the existing plan.

## What Norwegian weather should feel like

- **Vestlandet**: frequent drizzle and low cloud on the mountainsides; wet asphalt that rarely dries.
- **Fjords and valleys**: morning fog lying on the water, inversion layers; clear above.
- **Mountain passes**: wind, sudden snow even in June; convoy driving (kolonnekjøring) and closed passes in winter.
- **Winter**: packed snow and ice on the road, snowbanks from ploughing, snow poles marking the edge, grit/gravel
  spread on ice, studded tyres; dark from mid-afternoon in the south, polar night in the north.
- **Spring**: meltwater, slush, dirty snowbanks; autumn: wet leaves, early frost on bridges.

## Real data (optional)

MET Norway's open APIs (api.met.no, the data behind Yr): `locationforecast/2.0` for a forecast at a point,
`nowcast` for the Nordic radar area. Terms: identify the app, cache and respect `Expires` / `If-Modified-Since`, keep
request rates low, credit MET Norway (CC BY 4.0 / NLOD). Check CORS and the User-Agent rule for browser use **before**
planning on it; ask through the GeoCache (`Geo/Cache/GeoCache.cs`) like other services, with its own circuit breaker
(`Geo/Http/CircuitBreaker.cs`) and a fake for tests. Always allow a manual override (clear / rain / fog / snow, season,
hour) — share links must reproduce the same weather in a friends room (put it in the seed or query).

## Lens and windscreen drops

Pipeline (URP renderer feature, next to `Presentation/CrtRenderFeature.cs`; legacy-js post pass in `src/retro.js`):
1. Scene to a sampleable colour target (clamp to edge). HUD stays a later layer (UI Toolkit draws after).
2. A half-resolution linear RGBA8 **drop field**: R/G = signed slopes, B = height; fine pinned beads plus larger
   runners with per-column timing; no tone mapping, sRGB or mips on it.
3. A refraction pass offsets the scene lookup by the field's slope (start with ~0.005 viewport heights).
4. Drive it from weather × speed and exposure: wetness rises fast and dries slowly; above ~30 km/h drops run upward
   and sideways on the windscreen; in tunnels, galleries and under bridges the target goes to zero. Wipers in the
   driver's-seat view clear a sector rhythmically. At zero, bypass both passes.
5. WebGL 2 budget: shrink the field first; measure GPU frame time.
Reference shaders exist upstream (MengTo/Skills `build-lens-raindrops/assets/*.frag`, MIT, WebGL 2 GLSL) — they are
not copied here; port the idea to HLSL, do not paste unreviewed code.

## The world under weather

Wet: darker, glossier road and ground, reflections broken by aggregate, spray from wheels (`CarMud`, `CarEffects`),
less grip only if `CarSim` models it (test on a repeatable stretch). Fog: `WorldStyleSO` fog plus height fog over
water. Snow: persistent coverage on up-facing ground (see `texture-norwegian-landscapes`), thinner on roads, snowbanks
along ploughed roads, white trees. Never let weather hide signs, the road arrow or moose beyond what a real driver
would face — keep readability first.

## Test

A bright contrast edge behind a bead bends locally and stays sharp on dry glass; camera pan keeps the field on the
screen; idle vs 100 km/h vs a tunnel; wide and portrait. A dry frame equals the unprocessed scene. Same weather in two
clients of one room. Frame time on WebGL 2.

## Snow on and beside the road (canonical: car never under snow, banks run on)

Owner rules 2026-12-15 (car under snow at 61.15621, 10.41110) and 2026-12-16 (Lærdal banks in pieces):
- **Car never under snow.** On every drivable surface (road, shoulder, junction mouth and fillets, car park, bridge deck, frozen
  lake) drawn snow stands at most 5 cm over the car's physical ground (`TileWorld.HeightAt`, the collider). Off road the terrain's
  snow is colour only, so the car rides on top; any future snow displacement must move the car's ground with it.
- **Banks and poles off the road.** Snowbanks (`RoadsideWinter.Banks`, raised by Rally/Roadside's vertex shader), plowed piles and
  snow poles stand only outside road + shoulder (`RoadConstants.FlatHalf`) and off every other drivable surface
  (`GameController.OnDrivable`), outside the network's wider band.
- **Banks run on.** They continue across run ends (tile edges, lane changes, way joins) and undrawn-path nodes, and open only at a
  drawn side road's, exit's or driveway's mouth (its flat half + `MouthMargin` 2 m, at most `BankClear` 9 m), at junction surfaces,
  car parks, other roads, bridges, tunnels and galleries. The old 9 m gap at every node is gone. Never trade continuity for the 0
  by deleting banks.
- **Survey** before "done" on any snow, bank, pole, road-edge or car-ground change: `PreviewShots -previewSnow` (`Editor/PreviewSnow.cs`;
  `-previewSnowShots` adds chase / seat shots) in the 13 survey areas in January (`&t=2027-01-20T12:00`): `car_under_drawn_snow` and
  poles `on a drivable surface` must be 0; watch the `bank continuity` line (coverage %, unexplained gaps). Tests:
  `RoadsideWinterTests.CarNeverUnderDrawnSnow_BankRisesOnlyOutsideEveryDrivableSurface`, `BanksRunOnAcrossAWayJoin…`,
  `BankStandsOutsideTheNetworksWiderBand…`. A car that vanishes in summer too is a stacked road surface (`check-road-surface-norms`).

## Project rules

Plan first; read `tasks/lessons.md`. Update README/unity README, Help (weather controls), ARCHITECTURE, CHANGES, and
README Credits for MET Norway. Never `git add -A`. More: `.claude/skills/README.md#project-rules`.

_Adapted from `build-lens-raindrops` (weather part from `texture-3d-game-landscapes`) in MengTo/Skills, MIT © 2026
Meng To — see `.claude/skills/LICENSES/`._
