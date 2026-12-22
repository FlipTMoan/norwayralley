# Plan 2026-12-21: more birds and wildlife in nature reserves; species by place and season

Owner (2026-12-21): "In nature reserves etc there should be more birds and wildlife, make sure also to add more suiting species
for both place and time of year."

Skills: build-roadside-actor-system, build-rigged-roadside-figures, rig-and-animate-roadside-figures, optimize-web-frame-time,
test-driving-game. Lessons read (clone from HEAD, flock the Unity lock, never `pkill -f`, read-then-write, `git add -N`, web build
strips INSTANCING_ON unless a Resources material asset has it on: the birds keep using `Boats/Boats`, InstancingMaterialTests).
Built on: the bird layer (plan_20261217_birds), the wildlife areas bundle (plan_20261211_wildlife) and, for the new mammals, the
uncommitted draft tasks/plan_20261217_more_mammals.md (sheep, roe deer, red deer, lynx, fox; its clone
~/rally-bake/work/mammals has meshes and rates from 2026-12-17 that never landed) — P2 picks that up instead of starting over.

## Data: protected areas (verneområder)
- Source: **Miljødirektoratet, Naturbase "Naturvernområder"** (NLOD 2.0). ArcGIS REST
  `https://kart.miljodirektoratet.no/arcgis/rest/services/vern/MapServer/0/query` (CORS `*`, 3 550 areas, 2 000 per page),
  fetched generalised (`maxAllowableOffset=50`, EPSG:25833, fields naturvernId, navn, verneform, verneplan): 2 pages, 2.5 MB, in
  `~/rally-bake/raw/wildlife/vern/`. (The full GeoJSON download is 64 MB: not needed.) OSM `boundary=protected_area` is the
  fallback only (same areas, less consistent classes).
- Baked, not fetched at run time: `bake/bake_wildlife.py` adds a layer `protected` to `data/wildlife/areas.gtwa` (same file,
  same format v1, old games ignore the layer). Tag = class, overlaps resolved by priority (a reserve inside a national park
  keeps its own class):
  | tag | class | from (verneform / verneplan) |
  |---|---|---|
  | S | seabird reserve | verneplan VerneplanSjoefugl |
  | W | wetland / bird sanctuary | VerneplanVatmark, VerneplanMyr, Dyrefredningsomrade, Dyrelivsfredning, BiotopvernVilt (+ landscape areas with dyrelivsfredning) |
  | N | national park | Nasjonalpark |
  | F | forest reserve | Naturreservat with Skogvern / VerneplanLoevskog |
  | R | other nature reserve | other Naturreservat |
  | L | landscape protection area | Landskapsvernomraade* |
  Not used: Naturminne (points/trees), plant-only protection, geology, marine areas, Svalbard/Jan Mayen.
- [x] Bake into a private data copy for the checks; publishing the bundle is the owner's step (question 1).

## Rules (pure, deterministic)
- `Rally.Core.NatureReserve`: `ReserveKind` (None, Landscape, Reserve, Forest, NationalPark, Wetland, Seabird), the tag mapping, and
  the factors. Bird guilds: water birds, forest birds, open-land/mountain birds, raptors, town birds (town birds ×1 everywhere).
  | reserve | water | forest | open/mountain | eagles | mammals |
  |---|---|---|---|---|---|
  | Seabird | ×5 | ×1.2 | ×1.5 | ×3 | ×1 |
  | Wetland | ×5 | ×1.5 | ×2.5 | ×2 | ×1.3 |
  | National park | ×2 | ×2 | ×2.5 | ×2.5 | ×2 |
  | Forest reserve | ×1.5 | ×3 | ×1.5 | ×1.5 | ×1.5 |
  | Other reserve | ×2 | ×2 | ×2 | ×1.5 | ×1.5 |
  | Landscape | ×1.5 | ×1.5 | ×1.5 | ×1.5 | ×1.3 |
- Birds: `BirdSite.Reserve` (looked up at the cell centre, eagle cells too); `PlanCell` multiplies each species' λ by its factor;
  every species keeps its own seeded stream (cell, day, species), so outside reserves nothing moves and friends see the same.
- Mammals: `WildlifeRules.Per100Km` × the mammal factor at the route point (reindeer, bears, wolves); moose in national parks and
  forest reserves get a second, reserve-only stream (below the tree line), so the NVDB-stretch moose stay where they were.
- Budget: the reserve raises plans, not the draw cap: `MaxDrawn` 160 / NEAR 70 stay, nearest first; the AUTO ladder's "birds
  halved" step (other branch) scales `BirdLayer.Density`, the one multiplier — reserve factors multiply under it.

## New species (P1: birds; real sizes, original code meshes, the instanced bird path)
| species | where | when | mode |
|---|---|---|---|
| greylag goose | fields and water near the coast and lakes | 15 Mar – 31 Oct; flocks of 15–50 flying over in Mar–Apr and Sep–Oct | ground (grazing), water, flying in a V |
| whooper swan | open water: winter on the coast and lakes south of 66°; summer on northern / mountain lakes | all year by region (Nov–Mar south, May–Sep north and high) | water |
| grey heron | shores (sea or lake) south of 67° | all year on the coast, Apr–Oct inland | ground at the water's edge, still |
| oystercatcher | shores and coastal fields | Mar–Sep (some winter on the south-west coast) | ground |
| great cormorant | the sea near the shore | all year | water |
| common crane | bogs and fields | Apr–Sep; migrating flocks of 10–40 in Apr and late Aug–Sep | ground (pairs), flying in a V |
| black grouse | forest edges and bogs below the tree line | all year; leks of 4–12 at dawn in Apr–May | ground |
| capercaillie | coniferous forest | all year | ground, flushes late |
| willow ptarmigan | mountain birch and heath above ~tree line −150 m | all year; white Nov–Apr, brown May–Oct | ground |
| golden plover | mountain heath above the tree line | May–Aug (Sep on fields) | ground |
Time of day: grouse, cranes and herons are busiest at dawn and dusk; geese and swans day and twilight; none in full dark.

## Red and roe deer (moved into P1, owner 2026-12-21: "seeing very few red deer and other mammals")
There were none. Road actors like the reindeer (seen grazing beside the road, a minority crossing), so they get the existing
skinned views, idle grazing and flight for free; models, rigs and gaits taken over from the 2026-12-17 mammals clone.
- Red deer: `WildlifeAreas.RedDeerWest` (Ryfylke – Trøndelag coast) 22 groups / 100 km at dusk, ×0.15 elsewhere south of 64°,
  ×0.02 north; by height and winter. Roe deer: south/east lowland 14 / 100 km, Trøndelag 0.6, west coast 0.25, north 0.03.
- Light: day 0.35–0.4, dusk/dawn 1, night 0.6. Reserve factor (Mammal) on top.
- 80 % Graze 15–70 m off (seen), 15 % walk across, 5 % bound across. `ActorManager.MaxLive` 40 / 20 (phone budget).
- [x] Test: Sunnfjord at dusk ≥ 1.5 red deer groups per 10 km (measured 2.0; 1.7 grazing in view), Vestfold ≥ 1.0 roe deer.
- [x] Headless count from the game's `actors:` log lines on a real route.

## Steps
- [x] P1 bake: `protected` layer in bake_wildlife.py; README rows; private data copy.
- [x] P1 Core: `NatureReserve` (kinds, tags, factors) + EditMode tests (factors, unknown tag, None = ×1).
- [x] P1 Actors: `WildlifeAreas.Reserve(lat, lon)`; reserve factor in `WildlifeRules`; reserve moose stream; tests (×1 outside,
      more inside, determinism, other kinds unmoved).
- [x] P1 birds: 11 new species values at the end of `BirdSpecies` (ptarmigan white as its own value), rules (rate, season,
      activity, group size, mode, flush, reach), meshes (neck, long legs, plumages), V flocks, shore placement; reserve factor in
      `PlanCell` / `PlanEagle`; tests (species by zone/season/time, reserve multiplier, determinism, cap).
- [x] P1 Gameplay: lookups wired (`BirdLayer.ReserveAt`), log lines with the reserve, `&reserve` not needed (logs + survey).
- [x] P1 docs: Hud.uxml Help (nature) + credits lines, unity/README.md, ARCHITECTURE.md, README Data sources + Credits, CHANGES.md,
      bake/README.md.
- [x] P1 verify: full EditMode suite, web build, browser at a bird reserve in summer and Dovrefjell; 0 console errors.
- [ ] P2 mammals (from the 2026-12-17 draft and its clone): red fox, mountain hare
      (white in winter), lynx (very rare); sheep on summer pastures; reindeer calving (May: cows and calves, fewer on roads) and
      rut (Sep–Oct: bulls); dusk/dawn peaks; meshes ≤ 2.5 k triangles, `ActorManager` live cap.
- [ ] P2 birds: sea eagles more often over seabird reserves in spring, white-tailed eagle nests, auks/puffins on bird cliffs
      (Runde, Hornøya, Røst), migrating flocks at the stopover sites (Lista, Jæren, Ørland), the season of the moult.

## Owner questions (max 4)
1. Publish the data bundle with the new `protected` layer (bake/publish_data.sh)? Without it the game runs as before (no boost).
2. Factors: is ×5 water birds in bird sanctuaries and ×2–3 elsewhere the right "much more", or stronger?
3. P2 mammals: continue the 2026-12-17 mammals clone (sheep, lynx, fox) and add mountain hare? (red and roe deer are now in P1.)
4. Should reserves show on the map / the HUD? Owner: yes, briefly — done, with place names (see below).

## Owner answers and additions (2026-12-21, evening)
- Deer models are the owner's (keep, credited); deer rates right; publish the new layers at the next data release.
- Names on entry, one mechanism for places and reserves ("place names of major places (suburbs in cities) should also be shown"):
  - [x] Bake: `protected` one piece list per area, names in the header; new layers `places` (OSM town / village / city areas,
        then nodes: city 5 km, town 2 km, village 700 m, Voronoi-cut) and `districts` (admin_level 9/10 and suburb / quarter
        areas, then suburb / quarter nodes 1 km). Not the live Overpass path: the bundle only (a free start without the bundle
        shows no names).
  - [x] `Actors/EntryWatch` (once per entry, 100 m settle = hysteresis, no repeat within 1 km), `EntryNames` (priority queue:
        town, district, reserve; 4 s each); `GameController.CheckEntries` a lookup a second.
  - [x] Tests: entry, hysteresis, re-entry, priority, header names, baked names and class radius; Help, READMEs, CHANGES.

## Review, evening (2026-12-21 ~16:35 UTC)
- EditMode suite run 5: 1576/1577 passed, 1 skipped (MeasuredRoofProbe). Web build 4 succeeded.
- Browser (0 console errors): Oslo free start → "OSLO", then "GRÜNERLØKKA" 4 s later after the countdown; Hamar → "SANDVIKA"
  (a Hamar quarter) at once, "ÅKERSVIKA NATURRESERVAT" when the car drove into the reserve.
- Bundle file: wildlife/areas.gtwa 634 kB (protected 3945 pieces, places 2059, districts 2551).

## Review (2026-12-21 ~14:45 UTC)
- EditMode suite: run 1 1571/1573 passed, 1 failed (BirdTests asserted that every water bird but the mallard is on the sea;
  fixed with `BirdRules.FreshWater`, lessons.md), 1 skipped (the measured-roof probe); run 2 after the deer: see wildlife_status.md.
- Web build: succeeded (build 1). Browser: Fokstumyra 2026-06-15 21:00, Førde/Jølster 2026-05-20 dusk, `&reddeer&roedeer`;
  0 console errors; bundle loaded with 3805 protected pieces; Fokstumyra bird cells logged "17 in a wetland / bird sanctuary",
  crane and willow ptarmigan planned; red deer planned and spawned grazing at Førde; the debug deer render on the road.
- Not shown in pictures: a natural group grazing beside the road (the test driver only holds the throttle and leaves the
  road at the first bend); birds are too small to judge in 1280×633 frames.
- Deer rates along the real fixture routes at dusk (groups per 10 km, 200 seeds): Gudbrandsdalen roe 1.07 red 0.30, Trysil
  roe 1.36, Rv7 Gol–Eidfjord roe 0.54 red 0.31, Dovrefjell 0.43, Finnmark 0.08; Sunnfjord (rules) red 2.03 (1.70 grazing).

