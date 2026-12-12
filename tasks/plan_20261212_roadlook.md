# Road look: snow poles, snowbanks, worn and wet asphalt, gravel shoulders (2026-12-12)

Owner 2026-12-12, scenery plan Phase D and the roadside part of Phase F (`tasks/scenery_plan_20261211.md`).
Skills: check-road-surface-norms, build-norwegian-driving-towns, build-norwegian-weather, optimize-web-frame-time, test-driving-game.
Another agent owns TerrainClipmap / SnowSeason.hlsl (only read here: `RallySnowCover`).

## Findings before the work
- Rally/Road draws no winter at all: in January the carriageway, shoulders and skirts are summer asphalt and gravel, while
  `Core/WinterRoads` already decides BARE / PACKED SNOW / ICE for the grip. No shader reads the scene's wetness either
  (`CarPowder.Wetness` exists for the spray only).
- Per tile the ribbon is built from `RoadPolyline`s (samples every ~5 m, `S` counted from the OSM way's start, kind, limit,
  width, bridge / tunnel / covered flags, junction nodes); they are not kept after the ribbon is built.
- Centre lines (task 5): every paved road ≥ 6 m (half ≥ 3 m) that is not a pedestrian street gets an N302 centre line and
  edge lines. The Lillehammer reference street (Morterudvegen, residential) is tagged `lane_markings=no`; in Norway's OSM
  4 856 residential ways say `lane_markings=no` and 22 say `yes` (living_street 23 / 0, service 157 / 2): residential
  streets are unmarked. N302 marks by speed and width but leaves municipal streets to the road owner, and the edge line may be
  left out at ≤ 50 km/h with kerb and lighting. The bundle does not carry `lane_markings` (not in ROAD_TAGS), so the rule
  goes by class. The screenshot street with no centre line is right; a ≥ 6 m residential street with a yellow 3/1 line is
  wrong → fix by class.

## Plan
- [x] 1. `Roads/RoadsideWinter.cs` (pure): pole season (≈ 1 Oct – mid May, earlier/later up north and in the mountains),
      which roads get poles (paved or gravel public roads at ≥ 60 km/h by OSM maxspeed / NVDB zone / class default; never
      residential, service, track, pedestrian, motorway; not on bridges, in tunnels or galleries, on another road, within
      12 m of a junction node, within 25 m of a street light), both sides, 25 m lattice on the way's S from a per-way phase,
      every other one on lowland straights, all in bends and in the mountains; 2.0 m tall, up to 3.5 m from ~250 m under the
      tree line; lean seeded per pole. Bank stations: every sample of public roads (not service, track, pedestrian), adaptive
      (≥ 6° turn or 10 m), gaps at bridges, tunnels, junctions; base height by class (main 0.9 m, other 0.6 m) with seeded lumps.
- [x] 2. `Roads/RoadsideWinterLayer.cs`: per coarse tile the pole candidates and bank stations (kept small), meshes built lazily
      near the car (poles 900 m, banks 700 m) a few per frame on the WorkBudget, as children of the tile's ribbon (shown, hidden
      and destroyed with it). Poles only in their season, banks only where the ground cover at the tile is ≥ 0.25. No colliders:
      a soft visual bank the car drives through (cannot trap it), poles are flexible.
- [x] 3. `World/Resources/Roadside/Roadside.shader`: poles (orange, white reflective band that lights up in the headlights) and
      banks (vertex-raised by the snow cover at their height and fresh snow; dirty grey on the road face of main roads, greyer
      in thaw). ForwardLit + DepthOnly, no textures.
- [x] 4. `Gameplay/GameController.RoadsideWinter.cs`: globals `_RoadWinter` (road snow window + coast/ice) and `_RoadWeather`
      (rain wetness, fresh snow, thaw), eased; `&wet=0..1` debug override; hooks in BuildRibbon / DropRibbon / PlaceLights / Update.
- [x] 5. Road.shader: winter (packed white with darker tracks / ice sheen / bare-wet), white or slushy shoulders and skirts,
      markings under snow; gravel in winter packed snow with two darker tyre tracks; wet / damp patches after rain (tracks dry
      first) and thaw with Fresnel sky reflection and a sun glint; per-segment age (40 m): crack lines (longitudinal by the
      tracks, transverse, sealed black cracks, crazing in old tracks); gravel shoulder and loose gravel with Voronoi stones.
- [x] 6. RoadMarkings: `UnmarkedBit` (64) for residential, living_street and service: no centre or edge lines (give-way / stop
      lines from signs stay). Rally/Road honours it.
- [x] 7. Tests (EditMode): pole season, pole rules and determinism across tile layouts, gaps, bank stations, unmarked style.
- [x] 8. Browser: level crossing 61.012028,11.398272 (Jan / Jun), Valdresflye / Sognefjellet (March), Lillehammer street,
      a gravel road in winter; frame time and heap A/B (Tullinløkka).
- [x] 9. Docs: CHANGES.md, unity/README-world.md, ARCHITECTURE.md, scenery plan review.

## Owner follow-up (2026-12-12, via the coordinator)
- [x] Snow on smaller roads: winter maintenance classes from Statens vegvesen håndbok R610 (2014) §9.3 (DkA–DkE, chosen there by ÅDT;
      the game by class): trunk/motorway DkA (salted bare) and primary DkB (bare tracks) south of 65° N below 700 m, else DkC; secondary
      DkC; every smaller and every gravel road DkD (packed whenever snow lies on the road). `WinterRoads.ClassFor` / `At(…, cls)`; the car's
      grip and the HUD use the class of the road under the car (`GameController.WinterClassAt`, `RoadGraph.KindOf`); Rally/Road reads
      `RoadMarkings.WinterBitA/B`. Test `MainRoadsAreSaltedBareWhereSmallRoadsBesideThemArePackedSnow`.
- [x] Poles on the small rural roads too: every public road trunk … unclassified above 40 km/h (class defaults included), residential
      from 60 km/h; lit streets left out by the street-light rule.
- [x] Spacing from R610 §5.3 (read: vegvesen.no hb-r610.pdf, 2014): pairs, ≤ ~50 m on straights, ≤ ~25 m in curves R < 300 m and at
      sharp crests; white reflective band 10 cm from 1 m up; plastic 25 mm; up 1–30 September, gone before 1 May; height to local snow.
      Used as such (the owner's ~40 m lies within "up to about 50 m").

## Coordinator follow-up 2 (2026-12-12)
- [x] Street-light rule only for residential / living streets and roads under 60 km/h (`SnowPole.LitCheck`); lit rural roads keep poles.
- [x] Junction clearance 12 → 6 m; feet on a junction's drawn surface (mouth, fillets) dropped by `GameController.OnOtherRoad`
      (`RoadGraph.JunctionSurfaceAt`). Tests: `PolesKeepSixMetresFromAJunctionNodeAndEveryOtherLatticePointStays`,
      `StreetLightsKeepPolesOffStreetsAndSlowRoadsOnly`, `NoPoleWhereTheGroundIsAnotherRoadsSurface`.

## Review
- Shots (scratchpad/roadlook/shotsA before, shotsB / shotsC / shotsD after): level crossing in January (packed snow, darker tracks,
  banks), June (cracks, sealed seams, shoulder stones), April (ice), gravel road in January (white, two tyre tracks, lumpy banks),
  Sognefjellet in March (3.5 m poles with the band), Lillehammer street wet (`&wet=1`).
- Found in the browser: bank runs ended in a full-height flap (now sloping ends); banks too smooth (vertex lumps every 5 m + bump);
  asphalt tracks too dark, gravel tracks too faint; ICE looked packed (packed now from cover 0.9 on DkC); near-car poles missing at
  Valdresflye and the crossing although the lattice placed them (the foot's ground taken from a tile still loading — the foot now
  falls back to the road's height when the ground is > 1.5 m off; the log names the pole nearest the car).
- Frame time / heap (dev build, isolated headless Chrome, GTX 1060 shared with other agents' Unity jobs and Chrome runs, ABBA,
  `&bench` 60 s drive): when the machine was quiet both builds sat at the 16.7 ms vsync cap (Oslo June A0 16.7 / B0 16.7 ms; minor
  road in January B 17.5–18.6 ms); the other runs were 30–110 ms in both builds by contention, so no cost above noise is measurable
  and no QUALITY step was added. Roadside meshes: 1–6 k vertices per tile (poles 20 vertices each, one draw per tile, banks 12 per
  station). Wasm heap Oslo (Tullinløkka) June A 3.47–3.51 / B 3.48–3.67 GB, January A 3.44–3.50 / B 3.37–3.60 GB (one ~0.15 GB step
  either way); bank stations are now held only in the snow half of the year (`KeepBanks`), after the measured build.
- Tests: full EditMode 1048, my 10 + new pass; 4 failures are other agents' work in progress (TreeWinter, LandcoverSplat, TreeCrown ×2).
