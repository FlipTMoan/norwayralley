---
name: model-rally-cars
description: Add, fit or model cars for Grand Tour Norway - imported CC BY / CC0 models through CarGarageBuilder and CarSpec, procedural low-poly cars in legacy-js car.js, and future Norwegian traffic (Volvo 240, Toyota, Tesla, tractors, buses, timber trucks). Use for wheel/axle fitting, body box and colliders, lamps, glass, damage meshes, LODs, or a car that looks or drives wrong.
---

# Rally and traffic cars

A car must read from the chase camera by silhouette — wheelbase, overhangs, roofline, lamp signature — and drive like
the same car it looks like. Paint is the last distinction.

## Sources and licences first

- Only redistributable licences: **CC0** or **CC BY 4.0** (no NC/SA/ND, no Asset Store raw files, no game rips). Read
  `unity/docs/car-models.md` before searching. Each model folder `unity/Assets/_Rally/Art/Cars/<name>/` carries a
  `LICENSE.txt`; the credit line goes into `Vehicle/Garage.cs` (`CarInfo.Credit`) and README Credits.
- Norwegian flavour that is fair game: generic period shapes (a boxy 240-style estate, a pickup, a Hilux-style 4×4,
  a Bobcat-sized tractor, a red Volvo/MAN timber truck, a Tesla-like EV — Norway's most common new car). Avoid brand
  logos/trademarks on procedural or generated cars.

## Hard points (metres, +Y up, +Z to the nose)

Record length, track, both axle centres, tyre radius and width, ride height, windscreen base, roof peak. Unity: one
`Vehicle/CarSpec.cs` per car (mass, power, gears, driven wheels, grip, travel, turbo lag, **body box measured off the
model**); the editor builder `Editor/CarGarageBuilder.cs` makes prefabs and chooser pictures
(`Runtime/UI/Resources/UI/Cars`), `Editor/CarExhaustSetup.cs` and `CarMudSetup.cs` place pipes and wheel emitters.
legacy-js: `CARS` in `src/car.js` (wheelbase, track, wheelRadius, frontAxle) and its procedural meshes.

## Fit the parts

1. Wheels: tyre + rim on the spinning hub, brake caliper on the upright (steers, does not spin). Check full lock both
   ways and a crest at full suspension travel: no tyre through the arch, no floating wheel.
2. Glass and lamps: recessed lamps with housing, emitter and lens; headlights after dark matter (long Norwegian
   winter dusk); brake lights readable one car length away with bloom off (`Vehicle/CarEffects.cs`).
3. Body material: `Vehicle/Shaders/CarBody.shader`; damage dents (`DamageStamp.shader`, `CarDamageVisual.cs`) need a
   mesh dense enough where dents land; the windscreen and lights take damage separately (`CarDamage.cs`).
4. One steering value drives physics, front uprights, the dashboard wheel and the driver's hands.
5. Traffic/LOD: keep roofline, wheel openings and lamp signature at every LOD; batch static parts by material, keep
   wheels/lamps separate. Mind the WebGL 2 budget (no compute: CPU dents).

## Review in motion

Chooser card (`HudController.SetCars`), then a wet/dusk approach from behind, an oncoming pass, a left–right reversal
in the driver's seat, a jump and a crash. `PreviewShots -previewDamage` for damage. Test through the real chooser and
a friends room (wire id in `Garage.cs`, `rally.car`; unknown ids fall back to the 911 — a JS client knows only
`porsche`/`buggy`).

## Project rules

Plan in `tasks/` (see `tasks/plan_20261119_cars.md`); never commit model zips (lessons 2026-11-16: keep
`*.zip/*.rar/*.7z` ignored, check `git diff --cached --stat` for files > 5 MB, never `git add -A`). Update
`unity/README.md#cars`, `unity/docs/car-models.md`, README Credits, CHANGES. More: `.claude/skills/README.md#project-rules`.

_Adapted from `model-procedural-3d-cars` in MengTo/Skills, MIT © 2026 Meng To — see `.claude/skills/LICENSES/`._
