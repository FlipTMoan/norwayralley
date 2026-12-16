---
name: build-norwegian-weather
description: Add Norwegian weather and seasons to Grand Tour Norway - rain on the windscreen and lens, wet roads, fog in fjords, drizzle on the west coast, snowfall and snow cover, winter roads, polar night and midnight sun - optionally driven by real forecasts from MET Norway (the Yr data). Use for rain drops on glass, wetness/grip, fog, snow, season presets or a weather/time-of-day UI.
---

# Weather and seasons

There is no weather or season system yet (2026-12-08): plan it first in `tasks/plan_<yyyymmdd>_weather.md`, with
the owner deciding scope. The light is already latitude- and date-aware (`Presentation/SkyAndTime.cs`: low sun,
long dusk, polar night north of ~66.5° N, midnight sun in summer).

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

## Car never under snow (owner rule, 2026-12-15)

The car must never be hidden by or sink into drawn snow. On every drivable surface (road, shoulder, junction mouth and fillets,
car park, bridge deck, frozen lake) drawn snow stands at most a few cm (5 cm) over the car's physical ground (`TileWorld.HeightAt`,
the collider). Snowbanks (`RoadsideWinterLayer`, lifted by `Rally/Roadside`'s vertex shader), plowed piles and snow poles stand only
outside road + shoulder (`RoadConstants.FlatHalf`) and off every other drivable surface (the layer's `onDrivable` check:
`GameController.OnDrivable`). Off road, drawn snow depth must match how far the car sinks - today snow is colour only on the
terrain, so the car rides on top; any future snow displacement (shader lift, snow mesh) must move the car's ground with it.
Survey before "done" on any snow, bank, pole or road-edge change: `PreviewShots -previewSnow` (editor audit
`Editor/PreviewSnow.cs`, add `-previewSnowShots` for the chase/seat shots too: samples every built bank at its worst lift against the car's ground on drivable surfaces) in the 13
survey areas in January (`&t=2027-01-20T12:00`); `car_under_drawn_snow` and `on a drivable surface` (poles) must be 0. The banks must still run on (owner 2026-12-16): they break only
at a side road's, exit's or driveway's mouth (its width + 2 m) and at junction surfaces, car parks, other roads and decks; watch the
survey's `bank continuity` line (coverage %, unexplained gaps) and never trade continuity for the 0 by deleting banks. Test:
`RoadsideWinterTests.CarNeverUnderDrawnSnow_BankRisesOnlyOutsideEveryDrivableSurface`. Note: a car that vanishes in summer too is
a stacked road surface, not snow (`check-road-surface-norms`).

## Project rules

Plan first; read `tasks/lessons.md`. Update README/unity README, Help (weather controls), ARCHITECTURE, CHANGES, and
README Credits for MET Norway. Never `git add -A`. More: `.claude/skills/README.md#project-rules`.

_Adapted from `build-lens-raindrops` (weather part from `texture-3d-game-landscapes`) in MengTo/Skills, MIT © 2026
Meng To — see `.claude/skills/LICENSES/`._
