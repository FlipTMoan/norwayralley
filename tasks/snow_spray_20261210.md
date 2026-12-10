# Snow flurry and gravel dust from the wheels (2026-12-10)

Owner: "when driving on the snow, a flurry of snow should be blown into the air." + "for gravel roads, if no rain, there
should be a dust cloud."

## Facts
- `CarEffects.Dust/Spray` are empty in every car prefab: no dust is drawn today. `CarMud` (prefab-wired, driven wheels)
  throws mud/stones/smoke/water from wheelspin only.
- Every car has `CarExhaust` pipes with `Settings/Car/ExhaustSmoke.mat` (Rally/Smoke: soft puff, sun + sky ambient, fog).
- Snow cover at the car: `SnowCover.CoverFromParams(Shader global _SnowSeason, car height)` (world y = metres above sea).
- Winter road on roads: `CarState.Winter` (Bare / PackedSnow / Ice). Rain: `SceneState.Current.Weather.PrecipMmH`
  (forecast or the player's sky; presets and the season climate are dry).

## Plan
- [x] New `Vehicle/CarPowder.cs`: pure `Look(in CarState, cover, brake, wetness, tempC)` → kind (None/Snow/Dust), rate,
      size, life, throw speed, alpha; pure `Wetness(prev, precipMmH, dt)` (wet in rain, dries over ~15 min of driving).
- [x] Runtime: CarEffects adds CarPowder; two world-space systems at the rear contact patches, material borrowed from
      the exhaust (no prefab or asset edits), cap 180 each, culled beyond 120 m, cleared on rebase, maxParticleSize cap.
- [x] CarMud: no brown mud/stones while the powder says the ground is snow.
- [x] EditMode tests (Vehicle/CarPowderTests.cs).
- [x] Docs: unity/README.md, CHANGES.md.
- [x] Dev build, headless Chrome: Lillehammer January, forest road January/July, night; `&bench`.

## Review (2026-12-10)
- Snow: Lillehammer January (packed-snow street) ~10-24/s per wheel accelerating, a long trail drifting; forest road January
  off road in deep cover a big cloud (rate 60, 1.4 m puffs, up to ~270 alive). July: none, tan dust instead (gravel and,
  less, off road). Night: powder unlit behind the car (dim, not drawn by the headlights).
- Iterations from screenshots: (1) a low warm sun lit the powder brown in a shaded street (Rally/Smoke has no shadows) →
  `_SunWeight` 0.4 / `_Bright` 1.5 on the powder's own material instance; (2) puffs passing the chase camera made blobs →
  Rally/Smoke fades within ~4.5 m of the camera, screen-size cap 0.14; (3) dust too faint and grey → rate ×70, bigger,
  warmer tan, rising a little. The white jets in the first July shots were the cold-start exhaust (checked with `&nopowder`).
- Cost (headless Chrome, dev build, CDP profile over the 60 s `&bench`): CarPowder.Update 0.30 ms/s (snow) and 0.56 ms/s
  (dust) of drive ≈ 0.03-0.05 ms per frame at the ~12 fps this machine gave; all particle code 3.4-5.1 ms/s with vs
  4.1-4.6 ms/s with `&nopowder`, within run-to-run noise. Frame times themselves (65-120 ms) were dominated by the loaded
  machine, equal with and without.
