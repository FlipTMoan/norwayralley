# Open items by topic — 2026-12-16

Generated 2026-12-16 from every `- [ ]` in `tasks/*.md` (about 340), the prose in the newest plans
(`plan_20261215_*`, `plan_20261216_resume`, `plan_20261214_tunnels_audit` §11–15) and today's agent reports.
Each item was checked briefly against the code (`unity/Assets/_Rally`), CHANGES.md and git log; items found done are
listed at the end, not above. Duplicates merged. Status: **open**, **unclear** (not settled by a quick check), **in progress**.
Within a topic, the most player-visible items come first.

| Topic | Items |
|---|---|
| Roads and crossings | 14 |
| Bridges and tunnels | 9 |
| Terrain and water | 6 |
| Snow and weather | 5 |
| Scenery, houses and landmarks | 13 |
| Traffic and actors | 9 |
| Cars and driving | 6 |
| Ferries, fuel and stops | 6 |
| Photo mode and collectibles | 3 |
| Multiplayer and sharing | 2 |
| HUD, UI and phone | 4 |
| Performance | 5 |
| Data and publishing | 9 |
| Docs and tests | 4 |
| **Total** | **95** |

## Roads and crossings (14)
| Item | Source | Status |
|---|---|---|
| Crossing survey leftovers across the 13 areas: MISSING_SEP 20, ROAD_ON_ROAD 101, PIER_ON_ROAD 7, BLOCKED_BY_BRIDGE 41 (also CROWN 24, GRADE_STEP 12, ROAD_IN_STREAM 7) | agent report; plan_20261214_tunnels_audit.md §15 | open |
| Carriageway pairing: unpaired carriageways in Stavanger and Bergen; open-road height steps in Oslo (29, max 2.15 m) and Bergen | plan_20261215_median.md | open |
| Speed bumps as a real height profile in the road (NVDB 103) | plan_20261122_nvdb_scene.md; plan_20261208_bundled_data.md | open |
| Sidewalks (fortau, NVDB 48): kerb + raised band in the cross section, car ground, mesh, props, corners, lowered kerbs; owner answers §9 first | plan_20261214_sidewalks.md; todo.md | open |
| Roadside guard rails from NVDB 5 (only median barriers exist), hand over generic bridge rails | plan_20261122_nvdb_scene.md | open |
| Lay-bys (NVDB 47) widened into the asphalt; bus-stop kerbs | plan_20261122_nvdb_scene.md; plan_20261214_sidewalks.md | open |
| Road-structure props: toll gantries (45), sign gantries (24), booms (23), snow fences (848) | plan_20261122_nvdb_scene.md | open |
| NVDB lane/edge markings (99, 519) where OSM has none; gangfelt staves | plan_20261122_nvdb_scene.md; plan_20261208_bundled_data.md | unclear (gangfelt code exists) |
| Embankment cleanup: junction kerbs on RoadBody, delete FilletHalf / ProfileHeight / CutOf, house pads, vertical curves below N100 radius | plan_20261212_embankment.md | open |
| Trees on car parks / junction patches (830 on drivable ground) | plan_20261214_tunnels_audit.md §12 | open |
| E6 Moelv / Lillehammer small regressions from fix round 1 (p99 9.78 → 9.90 cm, portal step) | plan_20261214_tunnels_audit.md §11–12 | open |
| Signs on the road (6) and overhead signs/signals (5/54) not explained | plan_20261214_tunnels_audit.md §12 | open |
| Junction templates P4 (roundabout entries as pieces) and P5 (deletions, perf) | plan_20261124_junction_templates.md | unclear |
| Road join survey and fixes (one ribbon per chain) | plan_20261122_road_regions.md | unclear |

## Bridges and tunnels (9)
| Item | Source | Status |
|---|---|---|
| Deck rails on shared decks; piers inside road bands (22 % of hits) | plan_20261214_tunnels_audit.md §11–12 | open |
| F3 box-culvert and F4 trough / cut-and-cover portal meshes | plan_20261214_tunnels_audit.md §11; todo.md | open |
| F5 portal moved to NVDB 69; F6 12 % grade rule | plan_20261214_tunnels_audit.md §11 | open |
| Untagged-crossing deck (DryCore) needs the fine DTM | plan_20261214_tunnels_audit.md §14 | open |
| Simple portal at a dropped mine's mouth | plan_20261214_tunnels_audit.md §11 | open |
| Approach-trench metric needs a filter before it can be a 0-gate | plan_20261214_tunnels_audit.md §13 | open |
| Split-mouth tunnels: check other mouths (Vallavik, Trondheim, Oslo), suite, docs | plan_20261212_tunnel_split_mouth.md | unclear |
| Cross-check NVDB 66 / 60 galleries and bridges against OSM | plan_20261122_nvdb_scene.md | open |
| Pace notes call "over bridge" | plan_20261119_bridges.md | open |

## Terrain and water (6)
| Item | Source | Status |
|---|---|---|
| Mountain wedges: black wedges at 61.30613,10.30353, cause unknown | agent report | open |
| Small holes still in every survey area (6–370 per area) | agent report | open |
| River edge sawtooth seen from 400 m up | agent report | open |
| SR16 stand height / stem count (SRRHOYDEO, SRRTREANTALL) for tree heights | plan_20261209_houses_trees.md; trees_verge_realism_20261210.md | open |
| AR50 + NiN land cover | plan_20261213_data_sources.md (P5) | open |
| DTM tiles preload velocity-led | todo.md | unclear |

## Snow and weather (5)
| Item | Source | Status |
|---|---|---|
| Drops on the windscreen | plan_20261215_precipitation.md; todo.md | open |
| Snowflakes dark at dusk | agent report | open |
| Rain-on-roof sound | plan_20261215_precipitation.md | open |
| seNorge live snow depth | plan_20261213_data_sources.md (P1) | open |
| Better snow lighting (snowflow-style wrap/sparkle), faster May melt | todo.md | unclear |

## Scenery, houses and landmarks (13)
| Item | Source | Status |
|---|---|---|
| Floating house at 68.82363,16.41861 | agent report | in progress |
| Buildings standing on roads | plan_20261214_tunnels_audit.md §11 | open |
| Farm tun inference: stabbur, barn with låvebru uphill, naust | plan_20261209_houses_trees.md | open |
| House details: overhang/fascia, roof:shape/colour overrides, dormers, mullioned windows | plan_20261209_houses_trees.md; todo.md | unclear (hipped/skillion/chimneys exist) |
| Stave churches: owner review of sheets, refine heights, frame-time check | plan_20261214_stave_churches.md; todo.md | open |
| Landmarks: owner review, B5 live shots (Trondheim, Oslo, Tromsø) | plan_20261214_landmarks.md; todo.md | open |
| Speed-camera model and gameplay (owner to confirm) | plan_20261122_nvdb_scene.md | unclear (cameras exist and flash) |
| Road webcams (vegkamera) HUD prompt and map icons | plan_20261122_nvdb_scene.md | unclear (WebcamList exists) |
| Matrikkel + Kirkebygg building kinds; realistic church/farm shapes | plan_20261213_data_sources.md (P2–P3) | open |
| Riksantikvaren tags (old houses, stabbur looks) | plan_20261213_data_sources.md (P6) | open |
| More tree species / spruce forms | trees_verge_realism_20261210.md | unclear (broadleaf done) |
| Ground palette from aerial photos (owner hold: licence) | scenery_plan_20261211.md; todo.md | open (on hold) |
| Rerun OSM sights in-game views (Tryvann, Stigfossen, bus stops) | todo.md | unclear |

## Traffic and actors (9)
| Item | Source | Status |
|---|---|---|
| P1 cars and vans on the road (IDM, spawn ring, collisions, TRAFFIC OFF/LOW/NORMAL) | plan_20261212_traffic.md; todo.md | open (no TrafficNet in code) |
| P0 RoadLink fields + TrafficNet + vehicle meshes and atlas | plan_20261212_traffic.md | open |
| P2 rules: signals, give-way/stop, høyreregel, roundabouts, yielding to the player | plan_20261212_traffic.md | open |
| P3 buses at stops and trucks (timber, tanker, plough); ÅDT density bake | plan_20261212_traffic.md | open |
| P4 passing, overtaking where marked, parked cars, ferry queues | plan_20261212_traffic.md | open |
| Animals near roads (SSB rates, fallvilt points) | plan_20261213_data_sources.md (P4) | open |
| Sheep, reindeer, pedestrians, cyclists as actors | plan_20261116_unity.md | unclear |
| Deterministic actor spawns in rooms | plan_20261116_unity.md | unclear |
| Traffic review section (ms, draws, heap) and docs | plan_20261212_traffic.md | open |

## Cars and driving (6)
| Item | Source | Status |
|---|---|---|
| Car damage decals, paint/reflection polish | plan_20261116_unity.md; plan_20261119_polish.md | unclear |
| Buggy model (needs owner's Sketchfab download) | plan_20261119_cars.md | open |
| Tyre probe 3 (hung at countdown) | plan_20261212_tyres.md | open |
| HUD current speed limit | plan_20261119_signs.md | unclear |
| Bump drive check on Fv258, HEAD vs FIX | plan_20261214_road_bumps.md | unclear |
| Optional crest/toe rounding, wider carve reach | plan_20261212_embankment.md | open |

## Ferries, fuel and stops (6)
| Item | Source | Status |
|---|---|---|
| Ferry quays with ramp, moored ferry, barrier so the car never drives into the fjord | plan_20261122_ferries_fuel.md; plan_20261208_bundled_data.md | open |
| Ferry legs in stages (timer pauses), free-drive ferry crossing | plan_20261122_ferries_fuel.md | open |
| Ferry lines dashed on the route map; Entur departures | plan_20261122_ferries_fuel.md | open |
| Petrol stations: forecourt, canopy, pumps, solids | plan_20261122_ferries_fuel.md | unclear (Buildings.Canopy exists for building=roof) |
| Fuel model and gauge | plan_20261122_ferries_fuel.md | open |
| Instant place-name search from global.gtnd | plan_20261208_bundled_data.md | unclear |

## Photo mode and collectibles (3)
| Item | Source | Status |
|---|---|---|
| PHOTO MODE + TAKE PHOTO + SAVE / SHARE (capture spike first) | todo.md; plan_20261120_landmarks.md | open |
| Postcards (front, back, QR link) and album (IndexedDB) | todo.md; plan_20261120_landmarks.md | open |
| Viewpoint stamps; postcards in friends rooms | todo.md | open |

## Multiplayer and sharing (2)
| Item | Source | Status |
|---|---|---|
| Two-browser test: car contact (feel at 100–200 ms lag, grid on a curved start) | plan_20261215_car_contact.md; todo.md | open |
| Two-browser test: joining a room from a SHARE link (and route sync) | agent report; todo.md | open |

## HUD, UI and phone (4)
| Item | Source | Status |
|---|---|---|
| Resume flow on a real phone (tab dropped, reload) | plan_20261216_resume.md; agent report | open |
| Red X on the expanded LOG on a real phone | agent report | open |
| Gamepad / touch / load-time work list | plan_20261116_unity.md | unclear (touch and gamepad exist) |
| Load-check panel: browser check | plan_20261202_load_check.md | unclear (LoadCheck, RetryNow exist) |

## Performance (5)
| Item | Source | Status |
|---|---|---|
| Clean frame-time A/B for precipitation | agent report | open |
| Per-frame allocations, terrain shader cost, adaptive render scale | plan_20261119_polish.md | unclear |
| Far-horizon frame time + memory check | plan_20261211_far_horizon.md | unclear |
| Startup benchmark after Chrome GPU restart (owner) | plan_20261209_startup_frametime.md | open |
| Binary cache container (GTN1) faster than JSON | plan_20261122_saved_routes_cache.md | unclear |

## Data and publishing (9)
| Item | Source | Status |
|---|---|---|
| Map-data publish: NVDB type 5 median barriers (test bundle ~/rally-bake/work-median/data) | plan_20261215_median.md; agent report | open |
| Map-data publish: OSM re-bake removing the old E6 crossing at 61.14674,10.41354 | plan_20261214_tunnels_audit.md §15 | open |
| Map-data publish: NVDB 67 tube floors (work-tunnels bundle) | plan_20261214_tunnels_audit.md §11 | open |
| Map-data publish: poi re-bake | agent report | open |
| Owner approvals: data-source downloads §6, Q1–Q6 | plan_20261213_data_sources.md; todo.md | open |
| NVDB 9/10 kerb data bake (~75 MB, needs approval); OSM sidewalk tags | plan_20261214_sidewalks.md | open |
| Sentinel-2 calibration: 3 areas × 2 months masks, apply constants | plan_20261214_sentinel2_calibration.md | unclear (calibration shipped 2026-12-14) |
| Overpass mirrors unreliable; cached/self-hosted source | todo.md; plan_20261113.md | unclear (bundle now covers most) |
| Owner question list for tunnels (§7) | plan_20261214_tunnels_audit.md; todo.md | unclear |

## Docs and tests (4)
| Item | Source | Status |
|---|---|---|
| Docs left open in older plans (README-world junction section, embankment diagrams, sidewalk cross section) | plan_20261122_smooth_crossings.md; plan_20261212_embankment.md | open |
| Asset review sheet: kerb and sidewalk | plan_20261214_sidewalks.md | open |
| Browser checks left unticked (signs fix, lights, verges, engine voices) | plan_20261122_signs_fix.md; plan_20261122_lights.md; plan_20261122_verges.md; engine_voices_20261210.md | unclear |
| Tests: freeze resume, contact and route sync once the owner signs off | plan_20261216_resume.md; plan_20261215_car_contact.md | open |

## Dropped as done or stale
- `plan_20261116_unity.md` (25): the Unity migration checklist — Unity project, terrain, roads, HUD, rooms, CI, car models
  and quality presets all exist; never ticked.
- `todo.md` early items: bootstrap scene, README/CHANGES/ARCHITECTURE (exist); glaciers from NVE (CHANGES 2026-12-12);
  analogue speedometer dial; wolf colour; tree variety and impostors.
- `scenery_plan_20261211.md`: shores, boulders, reeds, fences, power lines (CHANGES 2026-12-12); brøytestikker, snowbanks,
  packed-snow gravel roads, wear tracks, gravel shoulders (in CHANGES and code).
- `road_types_20261211.md`: pedestrian streets, car parks, tram rails (CHANGES 2026-12-11, RailMesh).
- `plan_20261119_cars.md` car chooser (now SETTINGS → CAR); `plan_20261202_load_check.md` code (LoadCheck, RetryNow).
- NVDB road widths (Dekkebredde in code), tunnel F1/F2, dedupe, poles off roads (§11).
