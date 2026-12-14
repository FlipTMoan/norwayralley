# Plan 2026-12-14 — planes in the sky (live data researched, generated planes with contrails)

Owner 2026-12-14: "We need planes flying over the sky. Maybe an idea to get actual flight data, and if not available just
generate planes w contrails on clear days. (not too many)". Skills: create-driving-vfx, build-norwegian-weather,
optimize-web-frame-time, plan-game-assets, test-driving-game, keep-game-changelog.

## 1. Live flight data — research and decision

Checked 2026-12-14 with one small bounding-box request per service (Gardermoen, a few hundred bytes; generic User-Agent,
`Origin: https://fliptmoan.github.io`) and the services' own terms pages. The game is a free public page on GitHub Pages:
the browser itself would have to call the service (no server of our own), so it needs a licence that allows use in a public
product with credit, CORS for our origin, no secret key, and a rate that fits one request per 30–60 s per player.

| Service | Licence / terms | Anonymous limits | CORS for fliptmoan.github.io | Usable? |
|---|---|---|---|---|
| OpenSky Network REST (`/api/states/all?lamin…`) | Non-profit research and education only; "integration into a live product, service, or automated system" needs a written licence, even for non-profits | 400 credits/day per IP (the probe answered, `X-Rate-Limit-Remaining: 399`) | **No**: `Access-Control-Allow-Origin: https://opensky-network.org` (GET and preflight) | **No** (licence and CORS) |
| adsb.lol (`api.adsb.lol/v2/…`) | ODbL 1.0 open data (credit + share-alike of a derived database; drawing positions would be fine) | 500 requests/day per IP without a key (fits: ~60/h while driving) | **No** `Access-Control-Allow-Origin` header on GET; OPTIONS → 405 | **No** (a proxy of our own would be needed) |
| airplanes.live (`api.airplanes.live/v2/point/…`) | Personal, non-commercial use; paid API plans "No commercial use" | **403 "Missing or invalid API key"** — a key is now required | `*` (but a key cannot be kept secret in a static page) | **No** (key) |
| adsb.fi open data (`opendata.adsb.fi/api/v2/…`) | Personal, non-commercial use only; must cite adsb.fi with a link | 1 request/s | **No** header on GET; OPTIONS → 405 | **No** (CORS; licence doubtful for a public product) |

**Decision: live data is off; generated planes are the default.** `&planes=live` is accepted and logged ("no open source may
be called from a browser here …") and flies the generated sky. If adsb.lol ever sends CORS headers (or the project gets a
tiny proxy), it is the candidate: ODbL with credit in README "Data sources" + Credits + the start-screen line. No data source
was added, so no credits change.

## 2. Generated planes — design

- **Core/AirTraffic.cs** (pure, tested): 8 airports (ENGM, ENBR, ENVA, ENZV, ENTC, ENBO, ENAT, plus ESSA and EKCH; public
  aerodrome coordinates) and 5 gates where corridors leave the map (North Sea → Amsterdam/London, Denmark → central Europe,
  Norwegian Sea → Iceland/North America, Gulf of Bothnia → Helsinki/Asia, Barents Sea → Asia). 22 routes with rough daytime
  flights per hour per direction (Oslo–Bergen/Trondheim 1.9, Oslo–Europe ~6 in all, the north 0.3–0.7, four overflights
  0.4–0.8). Straight lines in UTM 33 (great-circle-ish over these distances). The flights of an hour come from an integer
  hash of (hour, route, direction): every client of a room (same scene time) has the same sky. Night (23–06 Oslo): domestic
  ×0.15, overflights ×0.6. One ground speed (220 m/s); climb out of / descent into an airport along 65 m/km (~3.7°) from 200 m
  up to the flight's cruise level (domestic 9.0–10.8 km, overflights 10.4–12.2 km, 300 m steps). `Airborne()` fills a
  caller's array with the nearest (≤ 6 within 90 km), allocation-free.
- **Density** (dotnet harness on Rally.Core, = AirTrafficTests): planes within 80 km and ≥ 3° up, mean by day in June:
  Gardermoen 2.3, Oslo 1.8, Rondane 1.1, Lillehammer 1.05, Hardangervidda 0.9, Jotunheimen 0.6, Tromsø 0.36, Finnmark 0.19,
  Lofoten 0. Near Oslo they are low (climbing, no trails); the trails are over the inland, the mountains and the south coast.
- **Core/ContrailRule** (same file, tested): forms where the air is ≤ −40 °C (Schmidt–Appleman for modern engines, roughly;
  temperature = the weather's surface temperature − 6.5 °C/km to the tropopause at 11 km, ISA 15 °C when unknown: ~8.5 km
  on a mild day, ~6 km in winter cold, not at all on a hot day at 9 km); seen only when the lower deck ≤ 0.5 and no fog
  (clear, few, partly cloudy; not overcast or fog); a plane's own seeded draw between short (8–38 s, a few km) and long
  (3–10 min, spreading to a km-wide band) with the chance of "long" = 0.3 + the high-cloud fraction (+0.25 for humid air):
  MET's cirrus says the upper air is moist, presets give a seeded mix. Width 12 m + 0.8 (long 2.5) m/s, forming over 2.5 s
  behind the engines, fading to the end of life, thinner as it spreads. Drift with the wind aloft (surface direction,
  3× speed, 8–35 m/s).
- **Presentation/AirTrafficView.cs + Resources/Planes/Planes.shader** (view): one dynamic mesh, one material, one draw call:
  per plane a 70-vertex low-poly airliner (six-sided fuselage with nose/tail cones, swept wings, tailplane, fin, two engines;
  white/grey with a seeded livery colour on fin and engines; no logos or names), a 24-point contrail ribbon (48 vertices,
  camera-facing, never under 1.2 px wide), six navigation lights (red port, green starboard, white double-flash strobes,
  red beacon, white tail; 24 vertices). 6 × 142 = 852 vertices at most, rebuilt in place each frame (no allocation).
  The shader projects each vertex to the far plane along its true direction (like Rally/Stars): true angular size, hidden by
  terrain and everything opaque, drawn after the sky and stars; the body never under ~3 px long. Clouds: the same
  `DeckCover`/`CirrusCover` as the sky (SkyClouds.hlsl) — the deck hides all, the cirrus hides the trails by 45 % (they sit
  just under it) and the planes by 60 %. Light: the sun as seen from cruise height (still up to ~3.5° under the ground's
  horizon), reddened along the low path (pink-orange trails at dawn and dusk), the sky's `_SunColor`; bodies by day only;
  lights read only against a darkening sky; trails go dark with the sun; faded into the haze under ~5°.
- **Link** `&planes=0|1|live` (Core `AirTraffic.ModeByQuery`, set by GameController.PlaceWeather); the F9 debug window has a
  planes line (drawn, with trails, each plane's distance/azimuth/elevation/height). No SETTINGS row (proposal: a PLANES
  ON/OFF row under TIME & WEATHER if the owner wants one; not added).
- Not done (optional in the brief): small prop planes / helicopters over towns, engine sound.

## 3. Steps
- [x] Research live sources (above), decide.
- [x] Core/AirTraffic.cs (+ ContrailRule), EditMode tests (Tests/EditMode/Core/AirTrafficTests.cs).
- [x] Presentation/AirTrafficView.cs, Resources/Planes/Planes.shader; GameController.Weather.cs `PlacePlanes`, Debug line.
- [x] Lock job: EditMode suite + dev build in the private clone.
- [x] Browser shots (chase camera): clear summer day, sunset, overcast, night; frame time and draw calls with `&planes=0/1`.
- [x] Docs: CHANGES.md, unity/README.md (sky + `&planes=`), ARCHITECTURE.md, Help text (Hud.uxml WEATHER paragraph).

## 4. Review (2026-12-14)
- EditMode (private HEAD clone + these files): 1154/1154 passed, 10 of them `AirTrafficTests`. Logged: planes in view by day
  Oslo 1.79 (max 6), Gardermoen 2.28, Lillehammer 1.05, Hardangervidda 0.90, Tromsø 0.36, Finnmark 0.19, Lofoten 0; Oslo at
  night 0.29; the clear preset gives 110 of 400 long trails. Official `typecheck.sh` on the shared tree: 0 errors.
- Dev build (`BuildDevFromMenu`, clone) succeeded; `Rally/Planes` compiled. Shots: headless Chrome 1600×900, ANGLE GL, chase
  camera, Rondane (61.637, 10.0921):
  - clear summer day (`t=2026-07-15T11:05&w=few`, facing 70°): 4 planes, two long trails cross the view at ~10° — a fresh thin
    one and an older, wider, fainter one (`shots/day_chase.png`, zoom `day_chase_zoom.png`);
  - sunset (`t=2026-09-20T19:10`, sun 1.4°, facing 110°): two trails lit warm against the blue-grey east (`sunset_up.png`);
  - overcast (same moment, `w=overcast`): 4 planes computed, nothing drawn — no trails, bodies hidden by the deck (`overcast_up.png`);
  - night (`t=2026-12-14T18:20&w=clear`, facing 115°): bodies and trails gone, the navigation lights of a plane 47 km away
    read as a red/white/green point among the stars (`night3_chase.png`, zoom `night3_zoom.png`). The first night build had
    the lights' distance floor at 0.12 (invisible at 60–90 km); raised to 0.5 and steady lights 1.2 → 1.6.
- Cost: +1 draw call, ≤ 852 vertices (6 × 142), one 1.6k-triangle index buffer built once; per frame ~6 × 25 `Pose` calls and
  in-place array writes, no allocation. Frame time is not measurable in the headless runs: the same day view gave 44–47 ms
  with `&planes=0` and 61–89 ms with planes, but the world was still streaming in both (p95 116–186 ms, and the overcast run
  with planes hidden measured 87 ms); an A/B on a quiet GPU with `?bench` is left open.
- Open: the debug line's "with trails" counts trails computed, including ones the shader leaves dark at night; low planes
  near airports (within ~15 km) never get closer than the climb line allows, and their part-order (no depth among the
  parts, back faces culled) is right from below only. Optional items not done: small prop planes / helicopters, engine sound,
  a SETTINGS row.
