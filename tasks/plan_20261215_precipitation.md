# Plan 2026-12-15 — falling rain, sleet and snow from the forecast

Owner: "When forecast indicates snow or rain this should be rendered."

- [x] Core/Precipitation.cs (pure): kind (none/rain/sleet/snow) from MET `symbol_code` (rain, sleet, snow, showers,
      light/heavy, thunder), else by temperature (≤0.5 °C snow, <2 °C sleet, else rain); intensity 0..1 from mm/h (snow
      on its water equivalent, ~3× denser per mm); fall speed, wind drift (forecast wind), extra fog density.
      Debug link `&precip=rain|sleet|snow[,mm/h]` forces it (renders, tests).
- [x] WeatherState.Phase (from symbol_code, kept in the cached compact JSON); MetForecast parses next_1_hours/next_6_hours summary.
- [x] WEATHER setting: RAIN and SNOW presets (overcast deck + 2.5 / 1.2 mm/h); `&w=rain|snow`; cycle LIVE…FOG, RAIN, SNOW.
- [x] SceneLook: fog density × (1 + precipitation term) — 0 with no precipitation, so the clear look is untouched.
- [x] Presentation/PrecipitationView + Resources/Precip/Precip.shader: one static mesh of quads wrapped in a box around
      the camera in the vertex shader (no CPU per drop, one draw): stretched streaks for rain, wobbling flakes for snow,
      both for sleet; fade near the camera (no drops inside the cabin) and far; lit by the scene's ambient + sun.
      Mobile tier: 40 % of the drops when QUALITY has dropped full resolution. Off in tunnels (Sky.Sheltered).
- [x] Wet road: already driven by Sky.Weather.PrecipMmH (GameController.RoadsideWinter) — nothing new.
- [ ] Not done (optional): windscreen drops, rain-on-roof sound.
- [x] Tests: symbol/temperature → kind, intensity, presets, `&w=` and `&precip=` parsing, MET parse + compact round trip.
- [x] Renders: light/heavy rain, sleet, light/heavy snow; day & dusk; chase & driver; clear pixel diff vs before.
