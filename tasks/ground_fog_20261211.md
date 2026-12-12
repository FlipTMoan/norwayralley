# Ground fog over lakes, bogs and valley floors — 2026-12-11

Owner: "When weather conditions permit, add a little fog over lakes, steppes, in valleys".
Norway has no steppes: read as open flat low ground — bogs/mires (myr), wet meadows and fields on valley floors.

## Design

- **When** — `Core/GroundFog.cs` (pure): `Amount(weather, sun altitude, solar hour, day of year, latitude)` → two
  amounts 0..1: `Land` (radiation fog: calm, humid, clear night → dawn, burns off as the sun climbs; most in late summer and
  autumn) and `Water` (Land, or steam fog / frost smoke over open water when the water is much warmer than the air).
  Humidity from MET `relative_humidity` (new `WeatherState.Humidity`, NaN when unknown). `&fog=0..1` forces both.
- **Where** — `World/GroundFogField.cs`: one 256 × 256 RGBAHalf texture of 32 m texels (8 km) around the car, built in
  steps from the loaded coarse tiles (untouched DTM + the cover class of LandcoverSplat): R land source (bog 1, field/pasture,
  open, forest a little, plus valley-ness = height below the ~640 m mean), G water source (lakes/rivers from OSM, sea under
  0.8 m), B pool base height (local floor: min filter + blur, relative to an origin height), A layer thickness (5–24 m).
- **How** — option (c): one full-screen pass (`Presentation/GroundFogPass.cs` + `Resources/GroundFog/GroundFog.shader`)
  injected with `beginCameraRendering` before post-processing, alpha-blended over the frame, reading only the depth texture:
  the view ray's optical depth through an exponential layer (density × e^-(y-base)/H) integrated analytically over 4
  segments with the field sampled at each, patchy value noise drifting with the wind; capped so the road stays readable;
  off in tunnels and when the amount is 0 (no cost then). No edits to the six world shaders other agents touch.
- Debug window line; `&fog=` link; log line on each field build.

## Steps

- [x] Core/GroundFog.cs + EditMode tests (conditions)
- [x] WeatherState.Humidity + MetForecast parse/ToJson + test
- [x] World/GroundFogField.cs (pure compose + tile sampling) + EditMode tests
- [x] GroundFog shader + pass
- [x] GameController.GroundFog.cs (+ one-line hooks: UpdateWinter, PlaceWeather, DebugText)
- [x] Full EditMode suite in the lock; ProjectSettings restored
- [x] Dev build (Build/WebDev) and browser shots: Mjøsa dawn, valley, bog/field, windy/midday none; frame cost
- [x] Quality ladder step only if > ~1 ms (not measurable → none added)
- [x] Docs: README-world.md, unity/README.md, ARCHITECTURE.md, CHANGES.md

## Review

- Built and checked in five dev builds (Build/WebDev, copies in the scratchpad), isolated headless Chrome, GTX 1060,
  `&t=2026-09-20T07:45&w=clear` against `&fog=0`: Otta valley pool, Mjøsa from Gjøvik, Fokstumyra; July noon 0 %; overcast
  4 m/s dawn 0 % land, 5 % water. Full EditMode suite 990/990.
- Two bugs found by the pictures (lessons 2026-12-11): `ConfigureInput(Depth)` in the injected pass turned on a depth prepass
  with depth priming (road ribbons and walls missing near the camera); the fog colour was made linear twice (black fog). A
  one-build debug view of distance / optical depth / camera height proved the fog maths before the fix.
- Steam fog tightened after the overcast shot (6–14 °C, wind 2–6 m/s); field rebuilds checked every 15 s, ~43 steps.
- Frame cost: ABBA 2560×1440 HIGH 54.2/55.3 vs 54.8/53.8 ms — not measurable (frame bound elsewhere); no QUALITY step.
- Open: a quiet-GPU timing of the pass on WebGPU and a phone; lake ice is not drawn, so winter frost smoke shows over every
  lake; MET dew point is not used (relative humidity only); the fog colour at night is the dark scene fog (no headlight glow).
