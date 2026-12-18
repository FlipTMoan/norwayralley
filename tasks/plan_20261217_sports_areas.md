# Plan 2026-12-17: outdoor sports areas (pitches, tracks, rinks, stadiums)

_Updated 2026-12-17._

Owner report (2026-12-17): "The Frogner ice rink is missing at lat 59.92764 lon 10.71025" (Frogner stadion, Oslo: speed-skating oval
and bandy rink in winter, football / athletics in summer, stands). Fixed as a general rule for every outdoor sports area.

## Cause

Nothing of the kind was in the game. The bake (`bake_osm.py`) kept only `landuse` / `natural` areas, buildings, waterways, power lines and
fences; `leisure=*` and `sport=*` (in GDAL's `other_tags`) were never read, so the bundle had no pitch, track, rink or stadium. The game
had no reader and no renderer for them either. At Frogner the OSM extract (2026-12) holds way 4272321 "Frogner stadion" (`leisure=pitch`,
`sport=bandy;soccer;ice_skating;american_football;speed_skating`, `surface=artificial_turf`, `lit=yes`) and relation 17408527 (the oval
round it, `leisure=track`, `sport=ice_skating`, infield as its inner ring); no stand building and no mapped floodlight there.

## Design facts (sources)

- Football: 105 × 68 m, lines 0.12 m, centre circle 9.15 m, penalty area 16.5 × 40.3 m, goal area 5.5 × 18.3 m, spot 11 m (IFAB Laws of
  the Game, Law 1; NFF uses them).
- Athletics: 400 m oval, lanes 1.22 m, 6–8 lanes, tartan red (World Athletics Track and Field Facilities Manual, C2.1).
- Speed skating: 400 m oval, two 4 m lanes (ISU Special Regulations Speed Skating, rule 253).
- Bandy: 90–110 × 45–65 m, red lines, boards 0.15 m along the sides (FIB Bandy Rules §1).
- Ice hockey: 60 × 30 m, boards 1.07–1.22 m, red centre and goal lines, blue lines (IIHF Rule Book, rules 1–17).
- Tennis: 23.77 × 10.97 m (ITF Rules of Tennis, rule 1).
- Norwegian pitches: grus (gravel) on older ones, kunstgress (artificial turf) on most new ones; outdoor rinks asphalt in summer.

## Steps

- [x] Bake: layer `osms` in group osm (`bake_sports`): `leisure=pitch|track|stadium|ice_rink` polygons and relations, ice areas tagged
      only `sport=skating|ice_skating|ice_hockey|bandy|speed_skating`, not buildings / indoor / covered / layer ≠ 0; closed athletics /
      running track lines (`area=no`); mapped floodlight masts from a points GeoPackage (`--sport-points`). 15 625 areas, 169 lines,
      896 masts; 0.72 MB packed in 1 825 cells. `~/rally-bake/data` NOT re-baked: an overlay copy in `~/rally-bake/work/sports/data`.
- [x] Geo: `SportArea`, `Floodlight`, `Features.Sports / Floodlights`; `OverpassSource.AddSport`; `BundleSource.FeatureLayers` + osms.
- [x] World/Sports: `SportsRules` (look, frame, masts, stand), `SportsMesh` (ground grid patch with road and smaller-area cuts; boards,
      masts, stands for Rally/Props), `SportsLayer` (near build/drop, road-change rebuild, winter boards), `Resources/Sports/Sports.shader`.
- [x] Gameplay: `GameController.Sports.cs`, hooked with the sights; `&sports=0`.
- [x] Editor: `-previewSports [R]` survey (missing, on_road, props_on_road, flatness, memory), `-previewSportsOff`.
- [x] Tests: `SportsTests`.
- [x] Before / after renders summer and winter: Frogner, Valle Hovin, Ringebu stadion (`~/rally-bake/work/sports-runs/{before,after,after2}_*`).
- [x] Docs: CHANGES, test_spots, rules index, README-world, bake/README, ARCHITECTURE.

## Review

- `-previewSports` (own clone, HEAD + own hunks, overlay data with osms): Frogner 25 areas / Valle Hovin 23 / Ringebu 7: missing 0,
  on_road 0, props_on_road 0 (layer off: all missing). Road cut 147 / 568 / 163 m². Untriangulated slivers 5–7 m² (degenerate
  triangles under 1 cm², not holes you can see). Height range of the drawn ground over an area: worst 1.6 m (Frogner), 2.9 m (a
  1 290 m² pitch at Valle Hovin), 5.5 m (a 915 m² pitch on a slope at Ringebu): the surface follows the drawn ground and is not
  carved flat (the carve code is other agents' work this week). Most real pitches lie within 0.1–0.7 m.
- Memory (GPU meshes, CPU copies released): Frogner 27 areas 7 965 + 3 080 vertices ≈ 0.56 MB in winter; Valle Hovin ≈ 0.57 MB;
  Ringebu ≈ 0.18 MB. Bundle +0.72 MB packed.
- Not done: no floodlights / ice lights at night; a stand only where the rule finds a free long side (Valle Hovin yes, Frogner no:
  its curved stand building is mapped and drawn); the live Overpass query does not ask for sports areas (bundle only).
- `SportsTests` 8/8.
- Follow-up (coordinator): snow on a pitch now uses the terrain's own rule, texture (slice 7 of the terrain material's `_Albedo`, its
  tiling) and `RallySnowLight`. Ringebu stadion from 45 m: pitch (188, 178, 170) vs snow beside it (178, 169, 164) — before
  (154, 151, 160), a blue-grey rectangle. Renders `after3_*`.
