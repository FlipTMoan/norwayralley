# Plan: five OSM feature sets (2026-12-14)

Owner request 2026-12-14: "plan and implement the top 5" — bare rock / scree / heath ground, viewpoints and attractions, tall
landmarks seen from afar, waterfalls, bus stops and shelters. Source for all: the Geofabrik Norway extract already on disk
(`~/rally-bake/raw/osm/norway-latest.osm.pbf`, 2026-12-08; OpenStreetMap, ODbL — already credited; no new download).

## Data (one new bundle group)
- Nodes: the extract's GeoPackage (`~/rally-bake/work/osm/norway.gpkg`) has only `lines` and `multipolygons`. The nodes needed are
  pulled from the .pbf once with ogr2ogr (`bake/poi_where.txt` filter, 2 min) into `~/rally-bake/work-osmfeat/points.gpkg`.
- `bake/bake_poi.py` → group **`poi`**, layer **`osmf`**, 8 km cells (`poi/<i>_<j>.gtnd`, `dict/osmf.json`), each object with
  `rally:kind` and only the tags the game reads (name, height, tower:type, rotor:diameter, shelter, direction). A group of its own:
  the `osm` cells and their stamp stay as they are (players keep their cached copy; older game builds never see the layer).
  `bake_global.py` lists the group and stamps the folder. Game: `BundleSource.SightObjects` → `Features.Sights`
  (`Geo/Osm/Sights.cs`), read with the tile's features and cached like every bundle cell; a bundle without the group → no sights.

| kind | tags | in Norway (extract) |
|---|---|---|
| viewpoint | tourism=viewpoint (nodes; areas → centre, not when a node is within 50 m) | 3 876 nodes + 50 areas |
| attraction | tourism=attraction | 784 + 251 |
| turbine | power=generator + generator:source=wind | 1 434 |
| mast | man_made=mast, height ≥ 20 m or tower:type=communication (8 498 masts in all) | 6 245 |
| tower | man_made=tower / communications_tower | 859 + 356 areas |
| lighthouse | man_made=lighthouse | 159 + 60 areas (landmarks agent draws some as buildings) |
| dam | waterway=dam / man_made=dam ways and area outlines | 4 093 ways + 646 areas |
| waterfall | waterway=waterfall nodes (+ downstream bearing of the nearest river/stream within 30 m: 4 061 of 4 157) and 8 ways | 4 165 |
| cliff | natural=cliff ways | 9 479 |
| bus stop | highway=bus_stop, public_transport=platform (bus) | 89 635 (shelter=yes 7 775; a mapped amenity=shelter within 20 m: 1 435) |

Already in the bundle before: natural=bare_rock 54 047, scree 6 924, heath 21 420, scrub 29 320, wetland 818 155 polygons (osml).
Size: 123 056 objects in 4 506 cells, **2.59 MB** (18 MB on disk in small files).

## 1. Bare rock, scree, heath (report item 6, part of 9)
- Finding: the classes are already drawn (LandcoverSplat: bare_rock/scree → rock, heath/scrub → heath, wetland → bog). Trollstigen —
  the report's worst view — has **no** bare_rock/scree/heath polygon in OSM at all (only water, glacier, 2 wetland, 6 short cliffs within
  3 km), so OSM alone cannot move its green 0.95; that needs the height/slope/coast tree-line rule of item 6 (separate task).
- Do: `natural=cliff` lines → a 10 m band of bare rock (priority over fields/forest, not water/glacier); heath / scrub / rock
  verges: no tall grass band (1.5 m at most). Test: rasterising a cliff and a viewpoint; scenic compare on the views with mapped
  rock (lysefjorden, reine, sorfjord, trollstigen) before/after.

## 2. Viewpoints and attractions
- Lookout: no trees within 40 m, gravel ground and mown verges within 22 m (cover class built-up). A brown sign (0.9 × 0.6 m) on a
  post beside the nearest road within 120 m, on the sight's side, beyond the shoulder. Data: `Features.Sights`
  (`SightLayer.ViewpointsNear`) for postcards/stamps later. Tests: placement beside the road; clear-ring rasterising.

## 3. Tall landmarks
- Turbine (white tube, nacelle, three blades turning ~14 rpm in the vertex shader, rotor plane to the SW), mast (slim square shaft,
  red/white bands from 100 m), tower (concrete shaft, equipment ring on communication towers > 50 m), lighthouse (white, red band,
  lantern lit at night). Heights from `height` (a turbine's tip height turned into hub height when the rotor is tagged), defaults
  otherwise. Red aviation lights after dark on all turbines and on everything ≥ 60 m (Norwegian obstacle rule), blinking in step.
- Drawn on coarse tiles within 7 km (tall only beyond 1.5 km). Duplicates: same family within 25 m → the taller; a thing standing in
  a mapped building's box is left to the houses (its light kept). Budget: one mesh + one draw a tile with content.

## 4. Waterfalls
- A strip draped down the ground along the flow from 6 m above the point to the foot (where the ground stops falling, ≤ 80 m),
  5 m wide (8 m for a mapped way), animated streaks, two crossed mist cards at the foot (Rally/Waterfall, transparent, no
  textures). Not where a road crosses. Sound: not in this round (optional).

## 5. Bus stops and shelters
- Sign (blue panel, 2.1 m post) beyond the shoulder edge on the stop's side (mapped beside the road: that side; on the road's line:
  `direction=forward|backward`, else by id hash); a shelter (glass back and ends, flat roof, bench) 2.6 m beyond the shoulder,
  beside the sign, only for `shelter=yes` without a mapped shelter within 20 m. Every foot is checked against every road's drawn
  shoulder (+0.5 m) and house boxes; an independent `SightStats.CountOnRoads` must be 0.

## Credits
OpenStreetMap (ODbL) is already in README "Data sources", Credits and the start-screen credits line; the README row names the new
layer. No new source.

## Tests
EditMode `Tests/EditMode/World/SightTests.cs`: height parsing, hub height, aviation-light rule, de-duplication, tile ownership,
beside-the-road placement on both sides and clearances, Build with a fake world (no solids on roads, shelter rules, waterfall on a
slope), cliff / lookout rasterising.

## Review
Model sheet (`Editor/PreviewSights.cs`, day and night), in-game shots through the scenic tool's renderer at real places (Smøla wind
farm, Tryvann tower, Stigfossen, a bus stop), scenic compare for item 1.

## Review section (results)
One lock job 2026-12-14 15:28–19:55 UTC (clone `scratchpad/osmfeat/proj`, bundle `~/rally-bake/work-osmfeat/data` = the live bundle + `poi`).
- EditMode: 1229 tests, 1226 passed; the 3 failures are not in this work (TunnelRoundTests ×2, TrafficSignalTests "forde": files of the
  tunnel / signals work in the shared tree). All 11 SightTests pass.
- Model sheet (`out/sheet`, PreviewSights): every model drawn; stats: solids on roads 0 (independent check), duplicates 0, 584 triangles
  for the 13 test sights. Turbines, banded mast, tower, shelter and sign read right; dam wall and the night lights are too small to see at
  sheet distance.
- In game, Smøla (63.37° N): ~30 turbines read on the skyline from 1.5–7 km (log: 18 + 6 + 3 + 2 … per tile, lights on all, solids on
  roads 0, by roads 1); a bus stop tile drew 2 signs and 1 shelter. Night shot: turbines visible as silhouettes; the red lights are not
  visible at that distance (sub-pixel) — open.
- The sight-view render then hung at Tryvann (Oslo) until killed (4 h): the log shows the sign layer still painting Oslo tiles; not
  diagnosed, not shown to be this layer. Stigfossen and the bus-stop views were not rendered.
- Scenic subset, before/after on the same tree: Trollstigen unchanged (no rock/heath mapped there, as predicted); Lysefjorden: small change
  at the cliff tops; Aurland, Reine, Sørfjord: no visible change; Senja lookout still in forest (the photo spot is not within 40 m of a
  mapped viewpoint). Item 1 by OSM moves almost nothing in these views; item 6's height/slope rule is the real fix.
- Data publish needed for players (new `poi/`, `dict/osmf.json`, manifest; `publish_data.sh` now zips `poi`). The `dict` stamp changes,
  so players fetch the small dictionaries again; osm/roads/dem stamps unchanged.

### Review 2026-12-15 — fixes round (Tryvann tower, aviation-light glow, colliders)
Lock job 08:18–08:31 UTC, clone `scratchpad/osmfeat/proj` refreshed from the shared tree, bundle `~/rally-bake/work-osmfeat/data`.
- EditMode: 1252 / 1252 passed (13 SightTests, 2 new: `ATowerOnALowBaseBuildingIsDrawn_Tryvann`, `SignsAndSheltersGetCollidersClearOfTheRoad`).
- Tryvann: the earlier render used the live bundle without `poi` (no timing fault). Tryvannstårnet was skipped "by houses" (node in its low
  office base); a house now hides a sight only at ≥ half its height. Log: tile (126,3251) now draws Tower 1 (was 0, by houses 1). The grey
  mid-air slab is the Holmenkollbakken landmark in-run (Buildings.Landmark.cs, landmarks work), not the sights.
- Glow: Rally/SightGlow sprites; Smøla at night now shows the farm's lights as red-orange dots on the skyline at 1.5–7 km (before: none).
  At Tryvann at night the tower's light was not caught in the shot (1 s in 3 lit; blink phase), open to check in the browser.
- Colliders: capsules for sign posts, boxes for shelters, from PropColliderPool (Props) ≤ 35 m of the car; solids on roads 0 in every log line.
- Shots (`scratchpad/sightsfix/out/views`, contact_sheet.jpg): tryvann_tower_high shows the tower on the skyline; the ground view from the
  arena is blocked by a stand roof (bad camera spot); Stigfossen's streak reads faintly on the cliff; the Hinnåa bus stop shows sign and
  shelter from above, the ground view is blurred grass in front (camera low in the verge).
- verify_bundle (full, 10.5 min): 161 OK incl. both poi checks; 1 FAIL "roads: layer roads in the road cells (sampled)": 35 road cells
  hold only `roadx` (paths/rails, no car roads) — the same 35 in the live bundle; the check is stricter than the data, not a poi fault.


### Review 2026-12-18 — one bus-stop sign a stop side (owner rule: no duplicate objects)
Clone `~/rally-bake/work/sights/unity` (main b40dc51 + the fix), bundle `~/rally-bake/work/sights/data` (live + `poi`, restored from the
work-osmfeat archive). GPU down (NVIDIA driver/library mismatch since 09:51): `-nographics` surveys and EditMode only, renders queued for
after the reboot (`~/rally-bake/work/sights-render-after-reboot.sh`).
- Found from the data: `SightLayer.BusStop` drew a blue sign for every stop node, checked against roads and houses only. 39 142 of 89 635
  OSM stops have an NVDB 512 within 25 m, which the sign layer draws too; untagged nodes on the road's line took a side by id hash.
  Old code on the fixtures (harness against main's Rally.World): Besserud T two sight signs 2.7 m apart on one side (NVDB's two 512 posts
  besides); Hinnåa two signs 0.6 m apart on one side, none on the other.
- Rule (`SightRules.StopMergeM` 12 m, `NvdbStopSignM` 25 m, `StopPairM` 25 m; `SightLayer.BusStops`): an untagged node on the line takes
  the side opposite a stop mapped beside the road within 25 m (else the hash); nodes on one side within 12 m are one stop (lead: the
  `shelter=yes` node, else the lowest id; drawn by the tile holding the lead); no sight sign where an NVDB 512 post stands within 25 m on
  its side (the shelter stays). `ISightWorld.BusStopSigns` reads the placed 512 posts (`SignLayer.PostsWithPlate`); the sign layer's
  `SetTile` invalidates the near sight tiles so they rebuild once NVDB's signs land.
- Survey: `-previewDupes` adds "bus-stop sign pairs on one side (< 12 m)", "bus-stop signs beside an NVDB 512 on their side (< 25 m)"
  and "sight sign post" (< 1 m); it builds every near tile's sights itself for the count (the layer builds a tile a frame). Log line:
  `bus stops merged N, left to NVDB 512 M`. `-nographics` runs need `-previewNoCompute`.
- Survey results (`~/rally-bake/work/sights-runs/fix_*`, R 1500 m): pairs on one side 0 and beside a 512 0 at Besserud (11 sight signs,
  369 NVDB 512 posts, 90 stops left to NVDB), Hinnåa (2 signs, one each side, 1 shelter), Holmenkollen (9 signs, 90 left to NVDB),
  Stigfossen (1), Oslo centre (39 signs, 597 NVDB 512 posts, 29 nodes merged, 148 left to NVDB); sight solids on roads 0 in every log
  line; brown sight sign posts < 1 m: 0. Baseline at Hinnåa (main): `BusStop 2, signs 2` on one side (harness: 0.6 m apart).
- Tests: SightTests 16 / 16 (3 new: `BesserudT_StopNodesWithNvdb512SignsOnBothSides_NoSightSign`,
  `Hinnaa_OneStopEachSide_ASignEach_TheShelterOnTheShelterNodesSide`,
  `TwoNodesOfOneStopOnOneSide_OneSign_TheShelterFollowsTheShelterNode_TheOtherSideKept`); full EditMode 1440 / 1441 passed, 0 failed
  (1 skipped: `MeasuredRoofProbe.WriteTheProbe`, a probe).
- Data: the staged `rebake1217` bundle has no `poi` group (no `poi/`, no `dict/osmf.json`, not in the manifest), and the published bundle
  never had one: players see no sights at all until `poi` is baked into a bundle and published; this fix must be in the build by then.
