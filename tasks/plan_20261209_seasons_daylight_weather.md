# Plan: seasons, daylight (dawn, dusk, night) and weather from the real forecast — 2026-12-09

Owner (2026-12-09): "Consider also seasons and night, dawn and dusk driving as well as weather based on current
forecast." Design, data checks and a non-Unity prototype only; no game code changed, no Unity run.

Prototype: `/tmp/claude-1000/-home-pc-git-norwayralley/25af83f8-95f3-4924-b2e5-dc89686f7e40/scratchpad/weather/scripts/scene_state.py`
(captured MET answers in `.../scratchpad/weather/data/`, outputs in `.../scratchpad/weather/out/`).

## 0. Decisions for the owner (proposed defaults in bold)

| # | Question | Options | Proposal |
|---|---|---|---|
| D1 | Default time | real time at the place now / fixed afternoon / chosen | **Real time at the start point now**, with a TIME menu (Now, Dawn, Noon, Dusk, Night, chosen date + hour) |
| D2 | Default weather | live forecast / clear / chosen | **Live** when the time is "now" (± 2 days uses the forecast); a chosen date outside the forecast uses **season climate** (no rain) unless the player picks Rain/Snow/Fog |
| D3 | Clock speed while driving | real time / ×10 / frozen | **Real time** (a 30 km stage is 20–30 min, the light moves a little, which is the point at dusk) |
| D4 | Winter grip | realistic (packed snow μ≈0.25) / **game-scaled** (×0.62 of asphalt) | **Game-scaled**, winter tyres assumed (Norway: winter tyres compulsory in conditions); a later "summer tyres in winter" option. **Owner 2026-12-09: tyre choice SUMMER (default) / WINTER / STUDDED in SETTINGS; done early (item 13a).** |
| D5 | Real snow depth | none (climate model) / nightly baked national grid via a GitHub Action | **Climate model + forecast temperature first**; the nightly grid only if the owner wants it (see 3.6) |
| D6 | Dipped headlights | always on (Norwegian law: kjørelys always) | **Always on**; the beams only *show* when the scene is dark enough |
| D7 | JS version | nothing / sun position only / full | **Sun position + time presets only** (no weather, no seasons) — it stays light |

## 1. What exists (code read 2026-12-09)

- `Runtime/Presentation/SkyAndTime.cs`: sun from `Hour` (0–24), `Month`, `LatitudeDeg`; declination from the month only,
  hour angle `(Hour − 12)` = solar time (no longitude, no equation of time, no time zone, no day of month). Sun
  colour lerps horizon→zenith, intensity `2.2·clamp(3·sin el)`, trilight ambient. `GameController` sets only the
  latitude (`Sky.LatitudeDeg = anchor lat`): **every stage is at 15:00 in July**. Error if fed clock time: Bergen
  solar noon is ~13:20 CEST, Kirkenes ~11:55; up to ±1 h plus ±16 min (equation of time).
- `Runtime/World/SkyBinder.cs`: feeds `_SunDir`, `_SunColor`, `_WindOffset` to `Rally/Sky` (`World/Shaders/Sky.shader`),
  **and also writes ambient (Flat) and fog colour every frame** — it overrides SkyAndTime's trilight ambient
  (whichever `Update` runs last wins), and `fogColor = lerp(night, fogColor, day)` feeds on its own previous value:
  once the sun is low the fog colour converges to the night colour and never returns when the sun rises (it is set
  only once by `WorldStyleSO.Apply`). Harmless today (always 15:00 July, day = 1) but a **bug the moment time moves**.
  Fix in phase 1: one owner of ambient/fog (the new `SceneState` applier).
- `WorldStyleSO`: one fog colour/density (exp², 0.00035 → ~5.65 km horizon used by `TileScheduler.HorizonFor`), height
  fog uniforms on the terrain shader, Bloom/ACES/Vignette/MotionBlur volume. No auto-exposure (URP has none).
- Snow: a static snow line `LandcoverSplat.SnowLine(lat) = TreeLine + 300 m`; baked into the splat (layer 7) per tile
  on the CPU, the terrain shader adds "height snow", trees whiten above `_TreeSnowLine − 150 m` (global per frame),
  verges drop flowers 150 m under it. No seasonal snow.
- Car: `CarEffects` turns two headlight spot lights on when `RenderSettings.sun.intensity < 0.3`; `CarDamageVisual`
  kills a broken lamp; brake-light emissive. URP asset: additional lights per object 4, **no additional-light shadows**.
- Street lights: NVDB 87 masts (`World/Lights`), Rally/Tunnel material, the LED head's underside a **fixed** warm glow
  vertex colour — always "on", no light cast.
- Houses: `House.shader` draws window rows by `HouseStyles.WindowSpacing` — a hook for lit windows.
- Grip: `SurfaceModel {Mu, Peak, Loose, SlipK, Spin*}` for Asphalt/Gravel/Offroad (`Vehicle/CarSpec.cs`), plus wet tyres
  only from wading water (`CarSim` line ~455). No weather input.
- Cache: `Geo/Cache/GeoCache.cs` stores answers by URL, LRU, **no expiry** (geodata is immutable) — weather needs one.
- Bioclimate grid (`Geo/Bioclimate`, 1 km, zones BN…HA and sections O3…C1): usable for coast vs inland snow.
- No oncoming traffic exists (actors are animals/crossers), so "oncoming glare" = street lamps, low sun, other players.

## 2. Time of day

### 2.1 Sun position (replace the month formula)
- `Rally.Core.SunPosition.At(lat, lon, DateTime utc) → (elevation, azimuth, declination)`: NOAA solar calculator
  (Meeus, ~0.01°), ~60 lines, pure, Burst-free. Apparent elevation with the NOAA refraction term (the eye sees the sun
  0.5° higher at the horizon; MET's sunrise API reports the geometric centre — test against geometric).
- Prototype check against MET Sunrise 3.0 (`api.met.no/weatherapi/sunrise/3.0/sun`, fetched 2026-12-09):

| Place / event | MET | Prototype |
|---|---|---|
| Lillehammer solar noon 09.12. 12:10, elevation | 6.04° | 6.04° |
| Lillehammer sunrise 09:18, azimuth | 140.99° | 141.0° |
| Tromsø solar midnight 21.06. 00:45, elevation (midnight sun) | 3.08° | 3.09° |
| Tromsø 09.12. noon (polar night; MET 11:36 −2.49°) | −2.49° | −2.59° at 12:00 |

- Local time: Europe/Oslo with DST (`TimeZoneInfo` is not reliable in WebGL builds — implement the EU rule: last Sunday
  of March/October 01:00 UTC; Norway only, Svalbard same zone). Real "now" = `DateTime.UtcNow`.
- Phases from apparent elevation: day ≥ 6°, golden 6…−0.83°, civil −0.83…−6°, nautical −6…−12°, astronomical
  −12…−18°, night. Polar night in Tromsø is civil twilight at noon (−2.5°): blue, bright enough to drive without beams
  showing much; Lillehammer's December noon sun is 6°, so the whole day is "golden".

### 2.2 Look per phase (one `SceneState` → shader globals, no per-material code)
- **Sun colour** from Rayleigh/aerosol transmittance over the Kasten–Young air mass (prototype `clear_light`):
  white at noon, orange 1.0/0.6/0.4 at the horizon; intensity fades to 0 at −0.83°.
- **Sky** (`Rally/Sky`): zenith and horizon colours from elevation (deep blue at nautical, warm horizon band from −8° to
  +15°), plus **stars** (hash in the sky shader, fade in below −8°) and an optional **aurora** band north of 65° N
  on clear winter nights (cheap: two scrolling noise curtains in the sky shader; owner's call, effort S).
- **Moon** (optional, M): position from a short Meeus series; it lights snow strongly at night. Phase 3 at the earliest.
  **Done 2026-12-09** (with the stars): real stars from the Yale Bright Star Catalogue turned by the sidereal time
  (`SkyFrame`, `StarField`, Rally/Stars), the moon from Meeus ch. 47/48 with its phase, earthshine and maria in Rally/Sky,
  moonlight in `SceneLook` (ambient lift, the moon as key light); see unity/README-world.md "Night sky". Snow is not drawn
  yet, so "lights snow strongly" waits for phase 3.
- **Ambient**: trilight sky/equator/ground ×`ambient_scale` (0.03 at night → 1 by day); night ambient clamped to a
  playable floor (0.05) so a dark forest is never pure black; **snow cover raises the ground ambient** ×(1 + 1.5·snow)
  — winter nights in Norway are bright.
- **Fog colour** = horizon colour mixed with grey by cloud; exp² density from visibility (`√ln50 / vis`).
- **Exposure**: URP has no auto-exposure. Add one `ColorAdjustments.postExposure` driven from a target EV (prototype
  `exposure_ev`: noon 14, civil dusk ~5, night −1) mapped to a narrow stops range so night is dark-but-readable;
  ease 1–2 s; tunnels already have their own lamp lighting (no extra adaptation in phase 1).
- **Shadows**: shadow strength = direct share (overcast → 0.15); the sun's shadow fades out below 2° (long shadows
  under 5° alias badly with 4 cascades at 200 m — test at Lillehammer December noon).

### 2.3 Lights in the dark
- **Headlights** (dipped always, D6): two existing spots; enable their light when `exposure_ev < 9` (not the raw sun
  intensity, so overcast dusk counts). **High beam** key (H) / auto: longer range (40 → 120 m) and narrower angle;
  auto-dips when another player's car or a lit town (street lights within 150 m) is ahead. Cookie texture for a
  realistic asymmetric dipped pattern (right side reaches further). Cost: 2 per-pixel spots, no shadows.
- **Street lights** (NVDB 87, already placed): a global `_NightGlow` (0…1, on when apparent elevation < −0.5° or
  EV < 8, staggered per mast by hash over ~20 s like photocells) multiplies the head glow; **light pools** on the road
  as one additive decal quad per mast (ellipse along the road, in the existing `LightMesh`), *not* real lights
  (WebGL forward: 4 lights per object, every extra light is per-pixel cost). Bloom gives the halo.
- **Lit windows**: `House.shader` window cells get emissive warm light by a per-window hash < `windows_lit_fraction`
  (0.65 at evening, ×0.25 between 01 and 06, a few at dusk); cabins/farms lower; churches lit at Christmas (Dec)
  as an easter egg. Effort S, zero extra draw calls.
- **Glare**: low sun ahead (azimuth within ±25° of the car's heading, elevation < 10°): a screen-space lens flare
  (URP `LensFlareComponentSRP` works on WebGL; one flare) and a contrast loss; street lamps get bloom only; another
  player's headlights (rooms) get a flare sprite. No dazzle that hides the road or a moose (readability first).

## 3. Seasons

### 3.1 Season state from date, latitude, height, coast
`SeasonState { snowCover 0..1, snowLineM, foliage (bare/budding/green/autumn), autumnTint 0..1, melt 0..1 }`.
- **Snow cover (climate)**: a smooth season window centred mid-February whose half-length grows with latitude
  (+3.2 days/°) and height (+9 days/100 m) and shrinks on the oceanic coast (−35 days, Bioclimate sections O2/O3).
  It sets a **seasonal snow line** (snow from this height up), so the existing snow line, tree snow and verge rules
  keep working; the terrain gets a shader-side seasonal snow term on up-facing ground (`_SeasonSnow`: line + cover),
  so changing the date does **not** re-splat tiles.
- **Forecast nudge** (when live): mild air (> 2 °C) thins cover, falling snow adds a fresh layer.
- **Reality check**: NVE's snow model (GridTimeSeries `sd`, 1 km cell at 338 m near Lillehammer) shows
  **0–0.2 cm of snow from 1 to 8 Dec 2026**, while the climate window says full cover. Climate alone is wrong in a
  mild early winter → real snow data is worth having (3.6), and until then the climate window must be conservative
  (start later in Nov/Dec) and the TIME/SEASON menu must let the player force "bare" or "snow".
- **Foliage**: birch leaf-out ~15 May in the southern lowlands, later by 3 days/° north and 2 days/100 m
  (Tromsø ~mid-June); autumn peak ~25 Sep south, earlier north/high. **Autumn colours**: birch yellow (`Tree.shader`
  tint hue shift per instance hash, so not all at once), rowan/aspen red-orange (a share of the deciduous instances),
  heath/blueberry red on the fjell (terrain heath layer tint). **Winter**: birches bare (impostor/billboard swapped
  to a bare variant, or leaves alpha-cut by a global), spruce keeps needles with snow on top (exists).
- **Spring**: dirty snowbanks, meltwater (wet road + puddles at verges, rivers fuller: `Rally/Water` flow ×1.5),
  brown grass (terrain grass tint) until green-up. **Summer**: current look, lupins (exist).

### 3.2 Winter roads
- **Road class decides the surface** (Statens vegvesen winter strategy, to verify against handbook R610): main roads
  with high traffic (E/Rv, much of the south) are kept **bare** ("bar veg", salted: dark wet asphalt, white edges
  and between lanes); minor roads, most of the north and mountain roads are **winter roads** ("vinterveg": packed
  snow/ice with gravel grit, tyre tracks). Road class is already known (`RoadConstants`, OSM/NVDB categories).
- **Road shader** (`Road.shader`): `_RoadSnow` (0..1), `_RoadWet`, track mask in the two wheel paths (cleaner),
  gravel-grit speckle on packed snow; markings fade under snow (realistic and fine: the road arrow stays).
- **Snow banks (brøytekanter)**: a strip mesh along both road edges from the verge builder (`World/Verges`), height
  0.3–1.2 m by snow depth and road class, broken at junction mouths, driveways and bridges, dirty grey in spring.
  Collision: low soft wall (slows, no crash) — later.
- **Snow poles (brøytestikker)**: thin 2 m poles with a reflector/orange top, every ~25–50 m on both sides of rural
  roads in the snow season (spacing to verify), placed like sign posts (instanced, no colliders or a cheap one).
- **Gravel roads** in winter: packed snow over gravel (the Gravel surface with winter multiplier), no dust.

### 3.3 Grip per surface and season (CarSim)
- Add `RoadCondition` (dry, damp, wet, standing water, slush, packed snow, loose snow, ice, black ice) with a grip
  multiplier on `SurfaceModel.Mu`/`Peak` and a `Loose` bonus; game values (D4), real friction in brackets:

| Condition | Mu × | real μ |
|---|---|---|
| dry | 1.00 | 0.8–1.0 |
| damp | 0.95 | |
| wet | 0.85 | 0.5–0.7 |
| standing water | 0.75 (+ aquaplaning above ~90 km/h, later) | |
| slush | 0.70 (+ drag) | 0.3–0.4 |
| packed snow | 0.62 | 0.2–0.3 |
| loose snow | 0.58 (+ rolling drag) | |
| ice (gritted) | 0.45 | 0.1–0.2 (studded higher) |
| black ice (patches) | 0.40 locally, on bridges and shaded bends | 0.05–0.15 |

- The condition is per road class and per stage (from `SceneState`), with **patches** (black ice on bridges,
  slush in wheel tracks) from a seeded hash along the road — deterministic: same seed and weather → same physics
  (replays, ghosts, rooms). The HUD shows the condition like the "GRAVEL – MAX" hint ("ICE – SLIPPERY").
- Off-road under snow: Offroad with more rolling drag.

## 4. Weather from the current forecast (MET Norway)

### 4.1 API findings (requests made 2026-12-08 23:47 UTC, Lillehammer 61.12/10.47 and Tromsø 69.65/18.96)
- **Locationforecast 2.0** `/compact` (37 kB, 86 steps: hourly ~2.5 days, then 6-hourly to 10 days) has per step
  `instant.details`: air_pressure_at_sea_level, **air_temperature, cloud_area_fraction**, relative_humidity,
  **wind_from_direction, wind_speed**; `next_1_hours`/`next_6_hours`/`next_12_hours`: **symbol_code** and
  **precipitation_amount**. **`fog_area_fraction` is NOT in compact.** `/complete` (92 kB, **6.3 kB gzipped**) adds
  fog_area_fraction, cloud_area_fraction_low/medium/high, dew_point_temperature, wind_speed_of_gust, percentiles,
  probability_of_precipitation/thunder, UV. → **use `/complete`** (gzip makes the size irrelevant).
- **Nowcast 2.0** `/complete` (2.8 kB): 5-min steps for 2 h, radar `precipitation_rate` (mm/h), temperature, wind,
  gust; only the first step has full details (later steps: precipitation_rate only — the prototype falls back to the
  forecast for the rest); `meta.radar_coverage: ok`; Nordic area only; `Expires` = 3 min.
- Headers: `Expires` (~30 min for locationforecast), `Last-Modified`; **If-Modified-Since → 304** confirmed;
  **`Access-Control-Allow-Origin: *`**, `Allow-Methods: GET`, `Allow-Headers: Origin`. A preflight (OPTIONS) answers
  204, but MET says preflights are "explicitly not supported".
- Sample (Lillehammer, 09.12.): −5 °C overcast at midnight, light snow 03–08 (0.1–0.2 mm/h, `lightsnow`),
  −1.6 °C cloudy at noon; fog 0. Tromsø: +0.5…1.3 °C, overcast, dry.

### 4.2 Terms of Service (api.met.no/doc/TermsOfService, read 2026-12-09)
- Identify the app: a User-Agent with app name and a contact *website*; **browsers cannot set User-Agent**, so a
  website "must instead identify itself using an `Origin` header" — the browser sends it automatically
  (`https://fliptmoan.github.io`). Native/editor builds and the bake tools send
  `User-Agent: grand-tour-norway/1.0 github.com/FlipTMoan/norwayralley` (no personal email).
- "Browsers and mobile apps should not contact the API directly, but instead use a local proxy" **but**
  "Low-volume websites and mobile apps may use simple cross-origin Javascript requests". Only **simple** requests:
  no custom headers (a manual `If-Modified-Since` header is *not* CORS-safelisted and would trigger a preflight).
- Cache; never repeat before `Expires`; use If-Modified-Since with the exact previous Last-Modified; no HEAD+GET.
- < 20 requests/s for the whole app; 403 = bad UA/coords, 429 = throttled → back off immediately.
- Coordinates truncated to **max 4 decimals** (5+ → 403 on new products); `altitude` (integer m) only corrects the
  temperature — pass the DTM height of the start point.
- Don't fetch while the app is not in use; don't schedule at XX:00.
- Licence: CC BY 4.0 (MET Norway) — credit "Weather data: MET Norway (api.met.no), CC BY 4.0" in Help/Credits.
- Conclusion: **the game is a low-volume website; direct simple GETs from the browser are allowed today.** GitHub
  Pages cannot host a proxy. If traffic grows or MET finalises stricter CORS rules ("still under review"), the fall
  back is a free edge cache (e.g. a Cloudflare Worker) — owner decision, not now. MET also recommends a proxy for
  user IP privacy: mention in Help ("the game asks api.met.no for the weather at your start point").

### 4.3 Fetching and caching
- `Geo/Weather/MetSource.cs` (new) behind an `IWeatherSource` with `FakeWeather` for tests, its own
  `CircuitBreaker`. One GET per stage start (forecast; plus nowcast only when "now" and Nordic): key =
  `lat/lon` truncated to **2 decimals** (≈1 km; fewer distinct URLs, better MET cache hits; ToS allows ≤ 4) + altitude.
- **Browser**: plain `UnityWebRequest.Get` with **no request headers** (check the network panel: no OPTIONS, no
  `X-Unity-Version`; unverified whether Unity's WebGL XHR adds any — phase 2 browser check). Revalidation is left to
  the browser HTTP cache (it sends If-Modified-Since itself from Last-Modified, without a preflight).
- **GeoCache with expiry**: GeoCache has no TTL (immutable geodata). Store the body plus `{expires, lastModified}` in
  a small envelope under `wx:<url>`; a hit before `expires` never touches the network; after it, refetch (editor:
  with If-Modified-Since; 304 → bump expiry). Keep stale answers up to 12 h as the **offline fallback**, then climate.
  Never pinned by saved routes.
- **Fallbacks**, in order: fresh cache → network → stale cache (≤ 12 h) → season climate (clear/fair, temperature
  from a monthly normal by latitude/height) → the player's manual choice always wins. A failed fetch never blocks
  the stage start (fetch in parallel with the route; start with climate, cross-fade when the answer lands ≤ 10 s).
- **Rooms/replays/share links**: the host resolves the weather and sends the compact `SceneState` (time UTC, weather
  numbers, road condition, seed) to guests; share links carry `&t=<utc>&wx=live|clear|overcast|rain|snow|fog`;
  replays store the resolved state, not "live".

### 4.4 Mapping forecast → rendering and physics (prototype `scene()`)
| Input | Rendering | Physics |
|---|---|---|
| cloud_area_fraction (+low) | sky cloud cover in `Sky.shader` (coverage threshold), direct sun ×(1 − 0.85·c^1.5), shadow strength, exposure −1.5 EV, grey zenith | — |
| fog_area_fraction (else dew-point spread < 0.5–3 °C, else RH > 94 %) | visibility 25 km → 120 m (game floor), exp² density, **height fog** in valleys/over water when low cloud is low and wind < 3 m/s | — (`TileScheduler` horizon follows fog: fewer tiles in fog, a perf win) |
| precipitation_amount / rate + symbol_code + temperature | type: symbol "snow/sleet/rain" first, else T ≤ 0.5 °C snow, ≤ 2 °C sleet, else rain; particles (rain ≤ 8k streaks, snow ≤ 4k flakes), **lens/windscreen drops** (skill's drop field) ×min(1, mm/h ÷ 3), wet road (darker, smoothness 0.85, sky reflection + headlight/street light highlights), puddles in ruts; visibility cut (snow 1.5 km ÷ (1+mm/h)) | road condition wet / standing water / slush / loose snow |
| air_temperature | breath/exhaust steam below 5 °C (CarExhaust), frost on verges < 0 °C | ice/black ice (−2…+1 °C, RH > 90 %, no precipitation), packed snow (≤ 0 °C on snow cover) |
| wind_speed, gust, wind_from | tree/grass sway (`Tree.shader` wind ×min(1, v/15)), cloud scroll (`SkyBinder.Wind` direction), snow/rain slant, drifting snow over the road on the fjell above 8 m/s | side force on the car in gusts on bridges/fjell (later, optional) |

Prototype outputs (`.../scratchpad/weather/out/*.json`; real forecast where marked):

| Place, local time | Sun el / az | Phase | Sun int. | EV | Weather | Snow, foliage | Road (grip ×) | Beams / street / windows |
|---|---|---|---|---|---|---|---|---|
| Tromsø 21.06. 00:45 (no forecast: climate) | 3.09° / 360° | golden (midnight sun, due north) | 0.14 | 9.7 | — | 0, budding | dry 1.00 | off / off / 0.11 |
| Tromsø 09.12. 12:00, forecast | −2.59° / 185° | civil twilight (polar night) | 0 | 3.7 | 1.2 °C cloudy, dry | 0.6, bare | dry 1.00 | on / on / 0.33 |
| Lillehammer 09.12. 00:49 ("now"), nowcast | −51° / 14° | night | 0 | −2.5 | −4.5 °C cloudy, wind 1.9 m/s | 1.0*, bare | packed snow 0.62* | on / on / 0.65 |
| Lillehammer 09.12. 09:18 (sunrise), forecast | −0.84° / 141° | golden | 0 | 5.5 | −1.8 °C light snow 0.2 mm/h, vis 1.25 km | 1.0*, bare | packed snow 0.62 | on / on / 0.28 |
| Lillehammer 09.12. 12:10, forecast | 6.04° / 180° | day (low) | 0.15 (overcast) | 10.7 | −1.6 °C cloudy | 1.0*, bare | packed snow 0.62 | off / off / 0.18 |
| Lillehammer 01.10. 16:00 (climate) | 17.5° / 226° | day | 1.54 | 13.6 | — | 0, autumn tint 1.0 | dry 1.00 | off / off / 0.1 |

\* The climate window says full snow; NVE's model says ~0 cm at Lillehammer on 1–8 Dec 2026 — see 3.1/3.6.

### 4.5 Real snow depth (optional, D5)
- NVE GridTimeSeries (`gts.nve.no/api/GridTimeSeries/{E}/{N}/{from}/{to}/sd.json`, UTM33, 1 km seNorge model) works
  without a key, but sends **no CORS header** → not usable from the browser. MET Frost needs a client id.
- Feasible without a server: a **scheduled GitHub Action** (nightly) that fetches a coarse national snow-depth grid
  (e.g. 5 km, ~25 k cells → ~25 kB as uint8 cm/4) from NVE/seNorge (THREDDS or GTS area endpoint, licence NLOD to
  verify) and publishes `data/snow_latest.bin` to Pages next to the bundle. The game reads it like other bundle
  files (same origin, no CORS issue) and falls back to the climate window. Effort M; needs the owner's yes
  (a daily commit or Pages artifact deploy, and the request volume to NVE).

## 5. Phased implementation (Unity) — tests and browser checks per phase

Effort: S ≤ ½ day, M 1–2 days, L 3–5 days. Every phase: EditMode tests first, a browser check on the WebGL build,
README/unity README-world/Help/CHANGES/ARCHITECTURE updated, `tasks/lessons.md` read.

**Phase 1 — real sun and one owner of the light (M+S)**
1. [x] `Core/SunPosition.cs` (NOAA) + `Core/OsloTime.cs` (DST rule). Tests: the MET table in 2.1 within 0.15° (geometric),
   midnight sun (Tromsø 21.06. never below 0°), polar night (Tromsø 09.12. max < 0°), DST switch dates 2026/2027. S
2. [x] `Presentation/SceneState.cs` (plain struct) + `SceneLook.Evaluate(sun, weather, season) → SceneState` (pure, the
   prototype's mapping) + `SceneApplier` MonoBehaviour: the **only** writer of sun rotation/colour/intensity,
   ambient, fog colour/density, sky globals, post exposure. SkyAndTime becomes a thin wrapper or is removed;
   SkyBinder keeps only sky globals + cloud scroll (fixes the fog-colour drift and the ambient fight). Tests:
   table tests of `Evaluate` (night/dusk/noon/overcast), fog never darker than its night floor and returns to day. M
3. [x] TIME menu (Now / Dawn / Noon / Dusk / Night / date+hour), clock runs in real time; share link `&t=`. S
4. [~] Headlights by EV (done: dipped spots on every car, lit on Road/Terrain/Verge/Sign shaders, sign retroreflection);
   [x] (2026-12-09) street lights at night: `World/Lights/LampSwitch` photocells (sun < −0.5° or EV < 8), global
       `_StreetLampGlow` over 20 s with per-mast hash stagger, LED heads grey by day / 4000 K at night (`_StreetLamp` on the
       lights' own Rally/Tunnel copy), road light pools `Rally/LightPool` (one draw per tile, none by day);
   [ ] high-beam key + auto-dip, lit windows. M
Browser: screenshots of one stretch at noon, sunset, civil dusk, night, Tromsø midnight sun; fog colour back to day
after a dusk→noon jump; frame time at night in a lit town (Lillehammer) vs day ≤ +0.5 ms.

**Phase 2 — live weather (M+M)**
5. [~] (2026-12-09: `Geo/Weather/MetForecast` + parser, GeoCache per area and UTC hour instead of an expiry envelope, breaker,
   2-decimal rounding, fixture tests; still open: nowcast, stale ≤ 12 h fallback, 304 revalidation in the editor)
   `Geo/Weather/MetSource` + parser + `FakeWeather`, GeoCache expiry envelope, circuit breaker, 4-decimal truncation,
   429/403 back-off. Tests: parser on the captured `complete`/`nowcast` fixtures (copied from the scratchpad into
   `Tests/Fixtures`), expiry honoured (no second request before `Expires`), stale fallback, climate fallback, key
   truncation, symbol/temperature → type table. M
6. [~] (2026-12-09: clouds by layer, light and fog from cover, WEATHER menu LIVE / CLEAR / FEW / PARTLY / OVERCAST / FOG,
   `&w=`, MET credit, cloud drift by wind; still open: height fog, wind on trees/grass, Rain / Snow choices)
   Clouds (sky coverage), fog/height fog, wind on trees/grass/clouds, the WEATHER menu (Live / Clear / Overcast /
   Rain / Snow / Fog), MET credit in Help. S–M
7. Precipitation: one camera-locked box of quads animated in the vertex shader (stateless, one draw call; rain
   streaks / snow flakes, slant by wind and speed) — not VFX Graph (no compute on the WebGL 2 path). M
8. Wet road look (Road.shader `_RoadWet`: albedo ×0.6, smoothness → 0.85, puddles in ruts) + spray (CarMud). S–M
Browser: network panel — exactly one GET per host per stage within `Expires`, **no OPTIONS**, no extra request
headers; offline (DevTools) → climate weather, no error; a forced rain frame time on WebGL 2.

**Phase 3 — seasons and winter roads (L)**
9. `SeasonState` (climate window, Bioclimate coast factor, forecast nudge); seasonal snow line globals for terrain
   (shader-side, no re-splat), trees, verges; bare birches; autumn tints; spring melt tint. Tests: season table
   (Lillehammer/Tromsø/Bergen/Finse × Jan/Apr/Jun/Oct). M
10. Road snow (Road.shader `_RoadSnow`, wheel tracks, grit), bar veg vs vinterveg by road class. M
11. Snow banks along edges (verge strips) and snow poles (instanced). M
12. Lens/windscreen drops (skill pipeline, half-res drop field) — rain/sleet only, zero in tunnels. M
Browser: the same stretch in Jan/Apr/Jun/Oct; Dovrefjell in June (snow above the line, not on the road).

**Phase 4 — grip and polish (M)**
13a. [x] (2026-12-09, ahead of phases 2–3) Stage-wide winter road from date + place (`Core/WinterRoads`: Bare / PackedSnow /
    Ice from §3.1's window ×0.8 for roads, coast → ice, season ends → ice), tyres Summer / Winter / Studded
    (`Vehicle/TyreGrip`: grip, brakes, looseness; studs ×0.97/×0.92 on dry asphalt), HUD hint, SETTINGS menu, `&tyres=`.
    Tests: WinterRoadsTests, TyreTests (failed first on the unchanged sim). Still open from 13: per road class (bar veg),
    patches, slush/wet/black ice, weather input, determinism test.
13. `RoadCondition` in CarSim (multipliers above, seeded patches, HUD hint); EditMode: braking distance 80→0 km/h
    and max cornering speed on the repeatable test stretch per condition within bands (ice ≥ 2× dry stopping
    distance); determinism test (same seed + state → identical trace). Run the new test once against the unchanged
    sim and see it fail first (lessons 2026-12-08). M
14. Low-sun glare + lens flare; stars/aurora (optional); moon (optional). S each
15. Optional: nightly snow-depth grid (4.5). M

**JS game (legacy-js)**: D7 — `sunPosition()` port (~60 lines) driving `main.js`'s DirectionalLight/hemisphere colours
and fog for a time preset menu (Now/Dawn/Noon/Dusk/Night), headlights as one SpotLight after dark. No weather API, no
seasons. Effort S.

## 6. WebGL performance limits (budget per feature, measured with `FrameProbe` on WebGL 2)

- Lights: keep URP additional lights ≤ 4 per object; only the 2 headlights are real lights (no shadows). Street lights
  = emissive + additive pool decals (instanced, in the existing light mesh). No real-time point lights per mast.
- Precipitation: ≤ 8k quads, one draw call, no overdraw-heavy big particles near the camera (fade < 1 m); cap at
  0.6 ms GPU on a mid laptop; halve the count when `GpuCaps` says WebGL 2 fallback.
- Lens drops: half-res RGBA8 field, bypass both passes when dry (zero cost dry).
- Wet/snow road and seasonal snow: shader branches on globals only (uniform branch), no new textures beyond one small
  noise/track mask; no re-splat or re-bake on date change.
- Exposure: one `ColorAdjustments` value; no auto-exposure histogram.
- Fog in bad weather shortens the horizon (`TileScheduler.HorizonFor`) → fewer tiles: weather may *reduce* load.
- Weather fetch: one ≤ 7 kB gzipped request per stage start; no polling while racing except a refresh at `Expires`
  for stages longer than 30 min (and never while the tab is hidden).

## 7. Risks and open points

- Night readability: night must stay drivable at the speed limits (beams + markings + reflective sign faces already
  have a retroreflective lobe — point it at the headlights, not only the sun: S in phase 1).
- MET's CORS conditions are "under review" — keep the fetch behind `IWeatherSource` so a proxy URL is one setting.
- Climate snow vs reality (Lillehammer Dec 2026 bare) — players will notice; prefer the nightly grid if accepted.
- `TimeZoneInfo` in WebGL (assumed unreliable — implement the DST rule; verify).
- Unity WebGL `UnityWebRequest` extra headers (unverified) — must not trigger a preflight.
- Snow-pole spacing and the bar veg / vinterveg split need a check against Statens vegvesen handbooks (R610 winter
  operation) before tuning.

## Review (to fill in after implementation)

**Phase 2 clouds, 2026-12-09** (items 5 and 6 in part; owner: "based on weather data generate clouds, with user override like
for time of day"; D2 as proposed): pure parts in `Core/Weather.cs` (`WeatherState`, `Forecast.At` linear between steps,
`WeatherChoice` precedence chosen > forecast at the scene's time > `SeasonClimate`, link `w=`) and `CloudLook` in
`SceneLook.cs`; the fetch in `Geo/Weather/MetForecast.cs` (plain GET, no headers, compacted answer cached per area and hour);
`GameController.Weather.cs` asks once per start when LIVE and the time is −2 h … +10 days from now; `SkyAndTime` stays the one
light owner and also writes the fog density (style × weather) and the sky's `_Clouds`/`_Clouds2`. Tests: `WeatherTests`,
`MetForecastTests` (the captured Lillehammer `complete` answer as fixture). Rain and snow are stored, not drawn. Rooms do not
send the host's weather yet (a chosen sky travels in the link).

**Phase 1, 2026-12-09** (items 1–3 done, item 4 headlights only):
- Pure parts in `Core/` (not `Presentation/`, so the EditMode tests reach them without a new asmdef reference):
  `SunPosition`, `OsloTime`, `SceneTime` (`TimeChoice`, presets from a minute scan of the day), `SceneLook` → `SceneState`.
  `Presentation/SkyAndTime` was rewritten as the applier (kept its name so the scene and `GameController.Sky` stay wired);
  `SkyBinder` only scrolls the clouds. TIME glue in `Gameplay/GameController.Time.cs`.
- Found on the way: the old light's azimuth was mirrored (Euler(el, az) points the light *towards* az), so the sun stood
  in the NE in the afternoon. The car prefabs had no headlights at all (slots empty), and the custom shaders ignored
  additional lights: `Shaders/AdditionalLights.hlsl` added to Road, TerrainClipmap, Verge, Sign (retroreflection).
- Tuned from shots at Lillehammer (15 Sep noon / 19:00 golden / 19:55 civil / 23:30 night): ambient floor 0.08, post
  exposure (13 − EV)·0.2 ≤ 2.8 stops, sky taken down by half of it, `_SceneDark` for the water's own glow, its baked
  sky reflection and the sign sheeting (they glowed cyan/white at night).
- Tests: `Tests/EditMode/Core/SunAndSceneTests.cs` (MET values, midnight sun, polar night, phases, DST 2026/2027,
  presets incl. polar night/midnight sun, links, look table, fog back to day).
- Open: high beam / auto-dip, street-light glow + pools, lit windows; trees, houses and water ignore the headlights;
  the chase view at night sees only the near beam pool; rooms do not send the host's time; the JS version (D7) not done.

**Winter roads and tyres, 2026-12-09** (item 13a): see unity/README.md "Settings, winter roads and tyres" for the grip table
and the measured stopping distances. Decisions: one road state per place and date (no road class yet, so E6 in January is
packed snow too); asphalt and gravel take the same winter grip (snow covers both); the brakes, which are not grip-limited
on a summer road (21 m/s²), get their own factor so the stopping distance follows the tyres; off-road unchanged.
The plan's window was too early and too long for roads (Finse white all year, Lillehammer white on 9 Dec): capped at
115 days and ×0.8. Stud season (Statens vegvesen): 1 Nov – first Sunday after Easter Monday (not "first Monday after
Easter", as older sources say); Nordland, Troms, Finnmark 16 Oct – 30 Apr, approximated as north of 65° N.

