# Speed cameras (ATK) with Norwegian fines and a road-webcam glimpse — plan (2026-11-23)

Owner (2026-11-23): "Let cameras flash and briefly show an image from a camera from the web, automatically fine user
using the fine scale in use today." Spec: tasks/plan_20261122_nvdb_scene.md §7 (speed cameras) and §8 (webcams).

## Data (surveyed 2026-11-23, NVDB API Les v4, X-Client header)
- **162 ATK-punkt** (467 in Norway): Navn ("Ringebu mot Dombås (P1)"), Kontollretning (sic, 9527: Med / Mot
  metreringsretning), Tilleggsinformasjon ("I tunnel"), own geometry (347 of 467; the box 5–9 m beside the centre line)
  and `lokasjon` (the centre-line point, veglenkesekvens + relativPosisjon + stedfesting `retning` + sideposisjon);
  parents 775 (influence stretch) or 823 (section control).
- **Direction**: the controlled travel = the veglenkesekvens metering direction (one `vegnett/api/v4/veg?veglenkesekvens=`
  lookup 0.0005 further along), flipped when the stedfesting runs MOT, flipped again for "Mot metreringsretning".
  Checked on 37 boxes with own geometry: 35 stand on the right of the traffic this gives (Norway keeps right).
  Fallbacks: the box's side of the road (box on the right of its traffic), else both directions.
- **823 Streknings-ATK** (86): Navn, Kontrollretning, LINESTRING Z (70) / MULTILINESTRING Z (16) in the object's own direction
  (first vertex = startposisjon for MED; checked against the names of the 18 sections placed MOT). Average speed = line length / time between its two ends in the controlled direction.
- **775** (influence stretch) not needed for gameplay. **556 "Automatisk trafikkontroll"** plates come from 96 Skiltplate
  but SignCatalog has no 556 design (sign files belong to the sign-fix task) → open point.
- **Webcams**: open WFS `ogckart-sn1.atlas.vegvesen.no/datex_3_1/ows`, layer `datex_3_1:CctvSimple_v2`, GeoJSON,
  `Access-Control-Allow-Origin: *`, 922 cameras (363 kB with 7 properties). Images `kamera.atlas.vegvesen.no/api/images/<id>`
  (800×600 JPEG) have **no CORS header** → in WebGL an HTML `<img>` overlay (new `webcam.jslib`), in the editor a
  UnityWebRequestTexture (no CORS there). List cached per month (GeoCache key + "#yyyy-MM").

## Fine rates (FOR-1990-06-29-492 § 1 nr. 1, last amended FOR-2026-02-06-147, in force 15.02.2026; lovdata.no read 2026-11-23)
| over (km/h, after the deduction) | limit ≤ 60 | limit ≥ 70 |
|---|---|---|
| 1–5 | 1 250 | 1 250 |
| 6–10 | 3 350 | 3 350 |
| 11–15 | 5 950 | 5 350 |
| 16–20 | 8 650 | 7 450 |
| 21–25 | 13 450 | 10 100 |
| 26–30 | anmeldt | 13 450 |
| 31–35 | anmeldt | 16 050 |
| 36–40 | anmeldt | 16 700 on a motorway with limit ≥ 90 (game: limit ≥ 100), else anmeldt |
| beyond | anmeldt – førerkortbeslag | anmeldt – førerkortbeslag |
- Prikker (Forskrift om prikkbelastning; vegvesen.no/forerkort/har-forerkort/prikker): ≤ 60: 11–15 → 2, ≥ 16 → 3;
  ≥ 70: 16–20 → 2, ≥ 21 → 3.
- Deduction: 3 km/h up to 100 km/h measured (Vegdirektoratet: "teknisk feilmargin på tre km/t" in the boxes), 3 % above
  100 km/h (owner's spec; the usual rule for certified meters — no Norwegian public source found, see open points);
  decimals cut in the driver's favour.

## Steps
- [x] Survey NVDB 162/823, direction rule check, webcams WFS + CORS, fine table + prikker sources
- [x] `SpeedFines` (Gameplay, pure): deduction, table, prikker, text — EditMode tests at every band edge
- [x] `NvdbSpeedCameras` (Geo): fetch 162 + 823 per coarse tile through the GeoCache ("nvdb"), metering lookups, parse; fixtures
- [x] `SpeedCameraPlacement` (World, pure): gate on the centre line, travel direction, box foot beside the road on the right of
      its traffic, none drawn in tunnels / on decks
- [x] `SpeedCameraRules` (Gameplay, pure): gate crossing in the covered direction; section entry/exit average speed
- [x] `SpeedCameraMesh` + `SpeedCameraLayer` (World): grey box with lens + red flash window on a pole with a concrete foot,
      facing its traffic; strobe; pole colliders (Props)
- [x] `SpeedCameraSystem` (Gameplay): per-tile fetch lanes (NVDB breaker, "waiting" entry, retry), placement once the
      tile's roads are in, detection, tickets, running total, reset on a new start; webcam lookup after a flash
- [x] `WebcamList` (Geo) + `webcam.jslib` + `SpeedCameraHud` (UI): screen flash, ticket toast, total line, fines list at the
      finish, webcam corner panel (~3 s, non-blocking, caption + "Statens vegvesen"), silent when offline
- [x] GameController hooks (small, one block): create, update, waiting text, dispose, finish status
- [x] EditMode tests: fixtures parse, direction, tolerance, fine table edges, section average; PlayMode: limit+20 → fine +
      flash, at the limit → nothing
- [x] Editor shots at a real ATK site (E6 Ringebu), bench before/after (+3 % max)
- [x] Docs: CHANGES.md, ARCHITECTURE.md, unity/README.md, unity/README-world.md, Help text, README credits, lessons
- [x] WebDev build, Chrome check of the webcam panel (page loads, no console errors; a webcam `<img>` loads 800×600 from the localhost page, the WFS fetch passes CORS)

## Review
- **Built**: NVDB 162/823 per coarse tile on its own lane (NVDB pause, GeoCache, waiting line after the start), direction from
  Kontrollretning + one cached metering lookup (fallback: the box's side, else both ways), boxes on the right of their
  traffic facing it, strobe + white screen flash, ticket on the HUD, running total, list at the finish, section average
  speed, 2026 fine table with deduction / prikker / anmeldt, nearest webcam still for 3 s (HTML `<img>` in WebGL, texture in
  the editor). GameController.cs: five hook lines; everything else in new files.
- **Tests**: EditMode `SpeedCameraTests` 41/41 (fine table at every band edge, deduction, fixtures of real NVDB/DATEX
  objects, direction, placement, gates, section average, webcams); PlayMode `SpeedCameraPlayTests` 2/2 (a real car at
  80 km/h in a 60 zone: NOK 8 650 + 3 prikker, box strobe and screen flash; at 60: nothing). Full suites in the shared tree:
  EditMode 389/414 and PlayMode 1/32 — every failure is `ArgumentOutOfRangeException` in `RibbonMesh.Build` line 261 (the
  ribbon-profiling task's uncommitted work), not from this task; my tests pass in isolation and in the full EditMode run.
- **Live** (E6 Ringebu, `?drive=61.521868,10.158425`): tiles 118,3333/3335 got 3 boxes and 2 sections, all placed on drawn
  roads; shots `speed-cameras/shots/live_18_atk_side.png`, `bench/live_18_atk_front.png`.
- **Bench** (same spot, machine not idle: three agents): `speedcams.update` rounds to 0.0 ms in every reported frame
  (< 0.05 ms of an 12 ms average drive frame, < 0.5 %).
- **Open**: 556 "Automatisk trafikkontroll" plates have no design in SignCatalog (sign files belong to the sign-fix task);
  boxes in tunnels are not drawn (no wall mount); the 3 % deduction above 100 km/h is the owner's spec — no Norwegian public
  source found (Vegdirektoratet confirms 3 km/h in the boxes); motorway row q approximated as limit ≥ 100; a live drive past a
  box (OSRM stage did not load in 240 s in the editor tool) was not recorded — the PlayMode test covers the rule.
