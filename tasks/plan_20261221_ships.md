# Ships on the fjords and the sea — 2026-12-21

Owner 2026-12-21: "On fjords and on the ocean there should be boats, smaller fishing vessels and larger freight ships on the horizon."

Already there (not changed): harbour boats, sailboats and rowing boats (World/Boats, BoatLayer), the international car ferries on
their timetable (Core/SeaFerries + Presentation/SeaFerryView), domestic car ferries' lanes (NVDB 770, kept clear by the boats).

## Data and live sources (checked 2026-12-21)

| Source | What | Use from a public web page? | Decision |
|---|---|---|---|
| BarentsWatch AIS (live.ais.barentswatch.no) | live AIS, Norwegian waters | Needs an OAuth client (id + **secret**) from a BarentsWatch registration; a secret cannot ship in a public page. Docs page answered 403 to our fetch: CORS not confirmed | **not used**; needs a small proxy (owner decision Q1) |
| Kystverket AIS raw TCP stream (NLOD) | live AIS | TCP, not callable from a browser | not used |
| Kystdatahuset (kystdatahuset.kystverket.no) | AIS history, statistics, API | API access steps not public on the page (not confirmed: token/licence) | not used |
| Kystverket "Farleder" (hovedled/biled) on Geonorge, NLOD (to be verified at bake time) | the real fairways | bake into the data bundle (bake/), not fetched live | **P2** (Q2) |
| Bundle far tiles (Kartverket DTM via bake_terrain.py --far, 163.84 m) | sea vs land to ~57 km | already loaded | **P1**: the water check for every generated vessel |

No new data in P1, so no new credits line (the far tiles are Kartverket's, credited).

## P1 — generated traffic (today)

- [x] Pure rules `World/Ships/ShipTraffic.cs`: kinds Sjark (11 m), Trawler (45–60 m), Cargo (100–180 m), Tanker (130–230 m).
  - Freighters and trawlers on **sea tracks**: per 16 km cell a seed point in open water; the track is walked from it both ways in
    400 m steps, turning at most 45° a step, keeping a clearance to land (seed 350 m, walk 250 m; trawlers share the tracks) checked
    on the far heights (sea = height < 0.5 m); at most 20 km each way. Fjords therefore get along-fjord tracks, the open sea
    long straight ones. Tracks are cached per cell once their far tiles are in.
  - Schedule like AirTraffic: per track, hour slot and direction an integer hash gives the departures (rate by kind, fewer at
    night), speed by kind (cargo/tanker 6–7.5 m/s, trawler 4.5 m/s). Same clock + same terrain = same sea in a friends room.
  - A ship rises out of / sinks into the water over the first and last 1.2 km of its track (no pop; reads as hull-down far away).
  - Fishing boats (sjarker): per 3 km cell within 8 km, 0–3 boats on a small loop (radius 80–250 m) in water with 100 m
    clearance, preferring the coast (land within 4 km). Out mostly 05–20 h; none in a gale (> 14 m/s); Lofoten/Vesterålen
    skrei season Jan–Apr: 3× as many.
- [x] Budget (owner rule: every rendered feature scales): `MaxDrawn` 24 desktop, 12 on NEAR (phones); the quality ladder's
  dense-vegetation step halves the far ships (> 3 km), the shadows step turns ship shadows off. Shadows only within 1.5 km.
- [x] View `World/Ships/ShipLayer.cs` + `ShipMesh.cs`: original low-poly models (no livery, no names): sjark, trawler, container
  ship, tanker; hulls drawn instanced with the boats' material asset (Resources/Boats/Boats.mat); lights and wakes with a new
  instanced glow shader + material asset `Resources/Ships/VesselGlow.mat` (instancing on; InstancingMaterialTests). Night:
  masthead/side/stern lights and deck lights with a minimum pixel size so they read at 20 km. Far ships drop with the earth's
  curvature (as the far terrain), so the horizon hides their hulls.
- [x] Near the camera a vessel is hidden where the loaded tiles say land / not sea (the 164 m grid is coarse at the shore).
- [x] `&ships=0` hides them; debug line in the debug window ("ships: n near · …").
- [x] EditMode tests: track stays in water with clearance, never crosses land in a fjord fixture, determinism (same input, same
  ships; independent of viewer position), budget scaling, season/night/gale rules, sink-in at the ends.
- [x] Help (Hud.uxml), unity/README.md, ARCHITECTURE.md, CHANGES.md.
- [x] Full suite, web build, browser check (Lofoten E10, Oslofjord, Ålesund), 0 console errors.
- [x] `&ships=review`: one of every kind on the nearest open water (review shots; added after the first browser check, where
  real traffic was too small at distance to judge the models).

## Review (2026-12-21)

- EditMode: 1570 tests, 1569 passed, 1 skipped (ShipTrafficTests 9 + InstancingMaterialTests). Web build OK; the build log
  keeps Rally/VesselGlow's instancing variant (2 of 8 after stripping, fog × instancing).
- Browser (headless Chrome on the GPU, WebGL 2), 0 console errors in 11 runs. Vessels in reach (debug line):
  Lofoten E10 (68.2, 14.0) July 13:00 17, February (skrei) 23 (budget 24, mostly sjarker); Ramberg 13; Atlantic Road
  (63.017, 7.355) 8–9; Drøbak 1 (a tanker 16 km S, no sjark: the inner Oslofjord is narrow on the 164 m grid). None hidden
  over land by the near check.
- Look: the review row (Atlantic Road, 0.3–1.2 km) reads as a container ship with mixed boxes, a tanker, a stern trawler and a
  sjark; real traffic at 2–6 km is a few pixels (a sjark next to a sailboat), freighters past 6 km are specks; at night their
  lights dot the horizon (white blobs a little large for 5 km).
- Cost: `ships.update` 111 ms over a 60 s bench at Ramberg (3308 frames: 0.03 ms a frame CPU). The A/B against `&ships=0`
  was noise (18.2 ms with, 24.1 ms without, the machine shared with other builds): no measured GPU cost.
- Weak spots: the inner Oslofjord is quiet (real fairways and its leisure traffic are P2); wakes are subtle at distance;
  the review row lies along the line of sight, so the three ships overlap from the road.


## P2 — later

- [ ] Real fairways: bake Kystverket's farleder (hovedled/biled) into the bundle; freighters on them, sea-walk tracks as fallback.
- [x] Coastal express (generic, not Hurtigruten's livery) on its real route — done in P1b below with an estimated timetable (owner: estimates are fine).
- [ ] Depth: Kartverket's depth data (dybdedata) for "too shallow" instead of clearance to land.
- [ ] Live AIS through an owner-run proxy (BarentsWatch credentials server-side), generated traffic as fallback.
- [ ] Fishing grounds by data (Fiskeridirektoratet's open fishing-ground maps) instead of "near the coast".

## P1b — owner answers 2026-12-21 (generated only; no fairway download; coastal express yes; more boats near the coast)

- [x] `bake/bake_coastal_route.py`: least-cost sea path (scikit-image MCP over the far heights on a 328 m grid, cost
  1 + 12·e^(−d/600 m) off the shore; a permissive grid for sounds narrower than the grid) between the 34 ports →
  `CoastalRoute.g.cs` (1485 points, 3065 km, no leg over land on the grid; a call lies at the nearest water with 300 m room,
  up to 1.2 km off the quay).
- [x] `CoastalExpress`: estimated timetable (Bergen 20:30 north, Kirkenes day 6 09:00 / 12:30 south, Bergen day 11 14:30;
  calls 15 min–3 h), one speed per direction (7.6 / 8.4 m/s), 11 ships one day apart on the Oslo clock; kept in the budget
  ahead of nearer small boats. Mesh: dark hull, white decks, lit windows.
- [x] Sjarker in coast cells within 2 km of the shore, 1.1 per cell (was 0.55); leisure motorboats May–September by day
  (1.6 per coast cell in June–August); budget 32 / NEAR 16.
- [x] Tests: port order, one departure a day each way on the 11-day cycle (winter and summer time), nearshore density.

## Open questions for the owner

1. Live AIS needs a server-side proxy holding a BarentsWatch secret. Run one, or stay with generated traffic?
2. P2 real fairways from Kystverket's farleder data: OK to add to the data bundle (small download, NLOD to be verified)?
3. A generic coastal-express ship on the real Bergen–Kirkenes route and times (Entur): wanted?
4. How busy: the P1 rates give ~2–6 freighters and ~3–8 fishing boats in view on an open coast by day. More or fewer?
