# Boats: marinas, harbours, sailboats and rowing boats (2026-12-16)

Owner (2026-12-16): marinas and harbours with boats, scenery only (not usable). Summer: boats ready to use; winter: mostly
under tarpaulins on land. Nice weather: a few sailboats on fjords; calm nice weather: a few rowing boats on large lakes.

## Data

- OSM (Geofabrik extract 2026-12-07, ODbL, already credited): `leisure=marina`, `seamark:harbour:category` (marina,
  marina_no_facilities, fishing; ferry / passenger / cargo / roro / tanker / bulk / naval left out), `harbour=yes`,
  `seamark:type=harbour`, `leisure=slipway`, `man_made=pier` (lines and areas), `capacity` / `seamark:harbour:berths`.
- Not in the data bundle (bake_osm keeps buildings, land cover, water, power, fences; bake_poi keeps sights). Measured on the
  extract: 564 marina areas, 534 marina nodes, 810 slipway nodes + 312 ways, 987 seamark harbour nodes, 24 234 pier lines,
  6 397 pier areas; only 44 harbours carry a capacity.
- Step 1 ships a small table instead of a re-bake: `bake/bake_harbours.py` → `Runtime/World/Resources/Boats/Harbours.bytes`
  (2 675 harbours, 13 986 piers within 150 m of an area / 300 m of a node; 346 kB, 226 kB gzip), as the landmark table was made.
- **Proposed bake (not done):** the same records as a layer `osmh` in the bundle's `poi` group (bake_poi.py: harbours as points
  with `rally:kind` marina / harbour / fishing / slipway, `capacity`, the area outline; piers as lines with `rally:kind` pier),
  ~250 kB over all poi cells; also every pier outside harbours (cabin docks, 24 k lines, ~+600 kB) if the owner wants boats at
  cabin docks. The game would then read `Features` instead of the table.
- Water: the natural DTM (sea cells 0 → sea), the tile's lakes (`WaterBodies`), "large lake" = a still lake ≥ 2 km².
- Ferry lines: NVDB 770 Ferjesamband in the bundle's global file (140 lines); international lanes can be added by the ferry
  feature through `BoatLayer.AddFerryLane`.
- Weather: `Sky.Weather` (MET forecast / climate / chosen), date: the scene clock (`Sky.Utc`), shared by a friends room.

## Rules

- Summer May–Sep (and not snow-covered at sea level: `SnowCover.Ground < 0.3`), else winter.
- Summer: motorboats, small sailboats, dinghies in finger berths along piers (fishing boats alongside in fishing harbours);
  no piers: boats on moorings in the water near the harbour, bow to the wind. ~80 % of berths taken (per day), never above
  OSM capacity.
- Winter: ~60 % of the summer boats on land in rows on cradles, under blue / white / green tarps; ~15 % of berths with a covered
  boat in the water; fishing harbours keep their boats in the water, uncovered.
- Nice weather (summer, < 0.1 mm/h, wind 2–11 m/s, daylight): sailboats on the sea, heeled to leeward, sailing slowly back and
  forth across the forecast wind on a checked straight course. Calm (< 4.5 m/s), dry, daylight: rowing boats and canoes on large
  lakes 15–150 m from the shore, mostly near houses (cabins, villages).
- Never: a water boat over land, a land boat over water, a boat on a road / shoulder / bridge, within 120 m (sailing 200 m) of a
  ferry line, inside a pier, overlapping another boat.
- Seeded from the harbour id / 1 km cell and the date: a friends room sees the same boats; a berth's boat (kind, colour) stays.
- Original low-poly procedural models (BoatMesh), one instanced draw per model, drawn within 900 m (600 m on the low quality
  steps, no shadows there), at most 600 instances.

## Steps

- [x] Data probe and table (`bake/bake_harbours.py`)
- [x] Step 1: `World/Boats` HarbourTable, BoatRules, BoatPlacement (marinas, seasonal), BoatMesh, BoatLayer, Rally/Boats shader;
      GameController.Boats.cs
- [x] Step 2: sailboats on the sea, rowing boats and canoes on large lakes (BoatPlacement.Sailing / Rowing)
- [x] Survey `-previewBoats` (PreviewBoats.cs): boats on land / in water / on roads / overlapping / on ferry lines = 0, boats per harbour vs berths and capacity
- [x] Tests (BoatTests)
- [x] Renders: Frognerkilen summer / winter, Lofoten (Svolvær) summer / winter, a lake
- [x] CHANGES, Help, README-world

## Review

- Tests: BoatTests 14/14 pass (EditMode, clone ~/rally-bake/work/boats).
- Survey `-previewBoats` (live, final run): Oslo summer 2 827 boats in 10 harbours, Oslo winter 1 181 (629+ on land), Lofoten
  summer 258, Lake (Tyrifjorden) 22 + 1 rowing boat, Lofoten winter 129: afloat over land 0, stored over water 0, on roads 0,
  overlapping 0 (1–3 before placement used the survey's box test and shared neighbours), on ferry lines 0; boats under way at
  ten moments: 0 problems; harbours over OSM capacity 0.
- Fixes found by the runs: the layer never built under a spent streaming budget (floor of one harbour / 0.5 s); piers were not
  drawn (boats floated in rows): pier decks added; overlaps between neighbouring marinas.
- Open: OSM berth capacity tagged on only 44 harbours, so most counts come from the mapped piers; Frognerkilen freezes in the
  game in January, covered boats there sit on the ice; rowing boats are small at 150 m; placement of a 1 000-berth marina costs a
  few ms in one frame (not measured on a phone).
