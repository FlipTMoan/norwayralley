# Memory impact of open items — 2026-12-17

Estimates of what each open item would add to (or save from) memory on a phone in **DETAIL RANGE: NEAR** (detail within ~1.1 km).
Source list: `tasks/open_items_20261216.md` (95 items), plus open items in `tasks/test_spots.md` and the newest plans
(`plan_20261216_phone_memory.md`, `plan_20261216_intl_ferries.md`, `plan_20261216_boats.md`, `plan_20261216_resume.md`).
Analysis only; no code measured or changed.

**Baseline (2026-12-17, Oslo, 414×896):** wasm heap 1.15–1.3 GB NEAR (target ≤ 0.9 GB), ~1.9 GB FULL; live ~0.73 GB in NEAR.
The heap never shrinks, so build peaks count as much as live data. GPU memory shares RAM on iPhone.

**Rules of thumb used:** mesh vertex 32–48 B (CPU copy if readable + GPU copy); 1 k verts ≈ 0.04 MB per copy; a 1024² RGBA32
texture 4 MB (5.3 MB with mips), 1024² ASTC/ETC2 ~1 MB; MeshCollider ≈ 1.5–2× the mesh's vertex data; managed object ~40–100 B;
per-tile arrays in NEAR cover ~9–16 streamed tiles. "H" = wasm heap, "G" = GPU. Negative = saves memory.
Ranges are order-of-magnitude, not measurements.

## Done since 2026-12-16 (left out)
- Floating house at 68.82363,16.41861 — fixed (CHANGES 2026-12-16, plinth reaches the lowest ground; test_spots fixed).
- Buildings standing on roads — rule fixed (`NoHouseOnARoadBand`, survey on-road = 0); the remaining owner decision is listed below.
- Pairing of opposite one-ways / duplicate roads (part of road join work) — DuplicateWays guards (commits 354eb55, 0748637).
- Entur departures for Fjord Line (intl) — live from Entur (e8787fb). Domestic ferry lines on the map stay open.
- Phone memory items 2 and 3 (signs near only, house colliders near only), sign faces per chunk — done.

## 1. All items by topic

### Roads and crossings
| Item | Signif. | Est. MB (NEAR) | Basis | Source |
|---|---|---|---|---|
| Crossing survey leftovers (MISSING_SEP, ROAD_ON_ROAD, PIER_ON_ROAD, BLOCKED_BY_BRIDGE…) | high | 0 to +1 | rule fixes in existing meshes; a few extra decks/seps | open_items; tunnels_audit §15 |
| Carriageway pairing (Stavanger, Bergen), height steps Oslo/Bergen | high | 0 to +1 | grading logic; tiny pair tables | plan_20261215_median |
| Speed bumps as height profile (NVDB 103) | low | +0.5–2 H | bundle points + extra ribbon rows near bumps | plan_20261122_nvdb_scene |
| Sidewalks (kerb + raised band, mesh, ground, corners) | medium | +8–25 H, +4–10 G | 2 extra strips per urban road, ~150–300 k verts within 1 km in a city + collider/ground samples; kerb data | plan_20261214_sidewalks |
| Roadside guard rails (NVDB 5) | medium | +3–8 H, +2–4 G | ~20–60 km rail within 1 km band in hilly areas, ~50–100 k verts, instanced posts; bundle lines | plan_20261122_nvdb_scene |
| Lay-bys widened; bus-stop kerbs | low | +0.5–2 | small ribbon widenings | nvdb_scene; sidewalks |
| Toll/sign gantries, booms, snow fences | medium | +1–4 H, +1–2 G | few dozen meshes near, instanced fences | nvdb_scene |
| NVDB lane/edge markings where OSM has none; gangfelt | medium | +1–3 | marking strips in existing road mesh; bundle lines | nvdb_scene; bundled_data |
| Embankment cleanup (delete FilletHalf/ProfileHeight/CutOf…) | low | −2 to −10 H | removes build-only code paths and their scratch arrays | plan_20261212_embankment |
| Trees on car parks / junction patches (830) | medium | ~0 (−) | fewer tree instances | tunnels_audit §12 |
| E6 Moelv/Lillehammer small regressions | low | 0 | grading fix | tunnels_audit §11–12 |
| Signs on the road / overhead signs not explained | medium | 0 | placement fix | tunnels_audit §12 |
| Junction templates P4/P5 (roundabout pieces; deletions, perf) | medium | −5 to +3 H | P5 deletes duplicate junction patches (patches were 56 MB in census) | plan_20261124_junction_templates |
| Road join survey (one ribbon per chain) | medium | −2 to −8 H | fewer ribbon objects/seams, fewer duplicate vertices | plan_20261122_road_regions |
| Asphalt gap at Vikhammerdalen (carve 0.38 m, width step) | medium | 0 | local fix | test_spots |
| 12 signal approaches without room for a pole | low | 0 | placement | test_spots |

### Bridges and tunnels
| Item | Signif. | Est. MB | Basis | Source |
|---|---|---|---|---|
| Deck rails on shared decks; piers in road bands | high | 0 | placement rules | tunnels_audit §11–12 |
| F3 box-culvert / F4 trough portal meshes | low | +0.5–2 | a few portal meshes near | tunnels_audit §11 |
| F5 portal at NVDB 69; F6 12 % grade rule | low | 0 to +0.5 | bundle points | tunnels_audit §11 |
| Untagged-crossing deck needs fine DTM | medium | +2–8 H | fine DTM tiles at a few crossings held during build (peak) | tunnels_audit §14 |
| Portal at dropped mine mouth | low | +0.1 | one mesh | tunnels_audit §11 |
| Approach-trench metric filter | low (dev) | 0 | editor only | tunnels_audit §13 |
| Split-mouth tunnels, other mouths | medium | 0 | logic | plan_20261212_tunnel_split_mouth |
| Cross-check NVDB 66/60 vs OSM | low | 0 (bake) | bake-side | nvdb_scene |
| Pace notes "over bridge" | medium | ~0 | flag per note | plan_20261119_bridges |

### Terrain and water
| Item | Signif. | Est. MB | Basis | Source |
|---|---|---|---|---|
| Mountain black wedges (Tretten) | high | 0 | bug fix | agent report; test_spots |
| Small holes in every survey area | high | 0 | bug fix | agent report |
| River edge sawtooth from 400 m | low | 0 to +1 | finer edge verts | agent report |
| SR16 stand height / stem count for tree heights | medium | +1–4 H, +1–2 G | 2 byte grids per tile (~16 tiles × 64–256 kB) | plan_20261209_houses_trees |
| AR50 + NiN land cover | medium | +2–8 H, +2–6 G | class grid per tile + a class texture per tile | data_sources P5 |
| DTM tiles preload velocity-led | low | +5–20 H | more tiles in flight ahead at speed (peak) | todo.md |
| Far lakes in NEAR (bake_farwater publish + FarWaterOn) | high | +0.2–1 H, ~0 G | 173 kB test bake for 3 cells; merged into existing far texture channel | plan_20261216_phone_memory |
| Edge at the NEAR boundary (road ends vs far terrain) + survey | high | +0.5–3 | fade/skirt strip at the ring | plan_20261216_phone_memory |
| Bundle data: 1 pit, 16 seams (Finnmark) | low | 0 | data fix | test_spots |

### Snow and weather
| Item | Signif. | Est. MB | Basis | Source |
|---|---|---|---|---|
| Drops on the windscreen | high | +1–5 G, +0.5 H | screen-space normal/drop texture (512²–1024²) + one quad; 1 render texture at most | plan_20261215_precipitation |
| Snowflakes dark at dusk | medium | 0 | shader lighting | agent report |
| Rain-on-roof sound | medium | +0.5–3 H | one looped clip (compressed ~0.3–1 MB, decoded PCM up to 3 MB) | plan_20261215_precipitation |
| seNorge live snow depth | medium | +0.5–3 H | 1 km grid near the route (few kB) + fetch cache | data_sources P1 |
| Better snow lighting / faster May melt | low | 0 to +1 G | shader + maybe a sparkle noise texture | todo.md |

### Scenery, houses and landmarks
| Item | Signif. | Est. MB | Basis | Source |
|---|---|---|---|---|
| Houses with walls on a road (owner: remove/trim/leave) | medium | 0 to −3 | removing fewer/more houses | test_spots |
| Farm tun inference (stabbur, barn+låvebru, naust) | medium | +2–6 H, +1–3 G | extra house variants near; procedural meshes per farm ~2–5 k verts | plan_20261209_houses_trees |
| House details (overhang, roof overrides, dormers, windows) | medium | +5–15 H, +3–8 G | +30–80 % verts on ~2–5 k houses near (houses+colliders ~40 MB now); colliders can stay boxes | plan_20261209_houses_trees |
| Stave churches: review, heights, frame time | low | 0 | tuning | plan_20261214_stave_churches |
| Landmarks: review, B5 live shots | low | 0 | review | plan_20261214_landmarks |
| Speed-camera model and gameplay | medium | +0.2–1 | one small model, instanced | nvdb_scene |
| Road webcams HUD prompt and map icons | low | +0.5–3 H | webcam list exists; thumbnails would add ~0.1 MB each if loaded | nvdb_scene |
| Matrikkel + Kirkebygg kinds; church/farm shapes | medium | +1–4 H | a kind byte per building in bundle + few meshes | data_sources P2–P3 |
| Riksantikvaren tags | low | +0.5–1 H | a tag per building | data_sources P6 |
| More tree species / spruce forms | medium | +2–6 G, +1–2 H | 1–2 more tree atlases (1–4 MB compressed each) + meshes | trees_verge_realism |
| Ground palette from aerial photos (on hold) | medium | +10–40 H/G | ortho texture per near tile (16 tiles × 1–4 MB compressed) | scenery_plan |
| Rerun OSM sights views | low | 0 | review | todo.md |

### Traffic and actors
| Item | Signif. | Est. MB | Basis | Source |
|---|---|---|---|---|
| P1 cars and vans on the road (IDM, spawn ring) | high | +8–20 H, +4–10 G | 20–40 vehicles near, 5–10 meshes × 2–5 k verts, atlas 2–4 MB; sim small; graph links reuse road graph | plan_20261212_traffic |
| P0 RoadLink fields + TrafficNet + meshes/atlas | (enabler) | +10–30 H | per-link lane/speed/next-link arrays over the road graph (191 MB now) ~5–15 %; atlas | plan_20261212_traffic |
| P2 rules (signals, give-way, roundabouts) | medium | +1–4 H | per-junction tables | plan_20261212_traffic |
| P3 buses and trucks; ÅDT density bake | medium | +3–8 H/G | more vehicle meshes, density per link in bundle | plan_20261212_traffic |
| P4 passing, overtaking, parked cars, ferry queues | medium | +3–10 H/G | parked cars instanced (hundreds in towns) | plan_20261212_traffic |
| Animals near roads (SSB, fallvilt) | medium | +0.5–2 H | rate grid/points in bundle; moose exists | data_sources P4 |
| Sheep, reindeer, pedestrians, cyclists | high | +3–10 H, +2–5 G | 4 skinned rigs × ~2–5 k verts + anims; dozens of instances | plan_20261116_unity |
| Deterministic actor spawns in rooms | medium | 0 | seeding | plan_20261116_unity |
| Traffic review section, docs | low | 0 | docs | plan_20261212_traffic |

### Cars and driving
| Item | Signif. | Est. MB | Basis | Source |
|---|---|---|---|---|
| Car damage decals, paint/reflection polish | medium | +1–5 G | decal atlas, reflection probe/cubemap (256² ~1.5 MB) | plan_20261119_polish |
| Buggy model | low | +1–4 H/G | one more car model loaded only when chosen | plan_20261119_cars |
| Tyre probe 3 (hung at countdown) | low (dev) | 0 | debugging | plan_20261212_tyres |
| HUD current speed limit | high | +0–0.5 | speed limit per road link exists in data; a label | plan_20261119_signs |
| Bump drive check Fv258 | low (dev) | 0 | check | plan_20261214_road_bumps |
| Crest/toe rounding, wider carve reach | low | +1–3 H | more carve samples | plan_20261212_embankment |

### Ferries, fuel and stops
| Item | Signif. | Est. MB | Basis | Source |
|---|---|---|---|---|
| Ferry quays: ramp, moored ferry, barrier | high | +1–3 H/G | ~1 k-vert ferry (as intl, ~1.1 k) + ramp + barrier at quays near | plan_20261122_ferries_fuel |
| Ferry legs in stages; free-drive crossing | high | +1–3 H | ferry moves car, uses quay meshes; timetable table | ferries_fuel |
| Ferry lines dashed on route map; domestic Entur departures | medium | +0.5–2 H | line list + cached departures (JSON) | ferries_fuel |
| Petrol stations: forecourt, canopy, pumps | medium | +1–3 H/G | few instanced meshes per station near | ferries_fuel |
| Fuel model and gauge | medium | ~0 | a float + HUD element | ferries_fuel |
| Instant place-name search from global.gtnd | medium | +2–10 H | name index (~50–150 k names × 30–60 B) if held in memory | plan_20261208_bundled_data |
| Intl ferries: summer extra sailings | low | ~0 | table | plan_20261216_intl_ferries |
| Intl ferries: owner check; Stena Oslo–Frederikshavn | low | +0.1 | one more ship ≤ 1.1 k verts | plan_20261216_intl_ferries |
| Intl ferries: terminal buildings, linkspans; ferry horn | low | +1–3 H/G | a few meshes near terminals + one clip | plan_20261216_intl_ferries |
| Intl ferries: 12-box far LOD | low | ~−0.1 | smaller far mesh (6 ships only) | plan_20261216_intl_ferries |

### Photo mode and collectibles
| Item | Signif. | Est. MB | Basis | Source |
|---|---|---|---|---|
| PHOTO MODE + TAKE PHOTO + SAVE/SHARE | medium | +15–40 H transient, +8–15 G | full-res ReadPixels (1170×2532 ×4 B ≈ 12 MB) + PNG encode + RT; peak sticks in a heap that never shrinks | todo.md; plan_20261120_landmarks |
| Postcards and album (IndexedDB) | low | +2–10 H | thumbnails in memory when the album opens | todo.md |
| Viewpoint stamps; postcards in rooms | low | +0.2–1 | small list | todo.md |

### Multiplayer and sharing
| Item | Signif. | Est. MB | Basis | Source |
|---|---|---|---|---|
| Two-browser test: car contact | medium (test) | 0 | test | plan_20261215_car_contact |
| Two-browser test: joining from SHARE link | medium (test) | 0 | test | agent report |

### HUD, UI and phone
| Item | Signif. | Est. MB | Basis | Source |
|---|---|---|---|---|
| Resume flow on a real phone | high | 0 | test | plan_20261216_resume |
| Red X on expanded LOG (phone) | low | 0 | UI | agent report |
| Gamepad / touch / load-time work list | medium | 0 to −10 | load-time work can lower start peaks | plan_20261116_unity |
| Load-check panel browser check | low | 0 | test | plan_20261202_load_check |
| Renders NEAR vs FULL (driving renders) | low (dev) | 0 | renders | plan_20261216_phone_memory |

### Performance and memory
| Item | Signif. | Est. MB | Basis | Source |
|---|---|---|---|---|
| Find the t 20–32 s allocation peak (managed heap → ~700 MB reserved) and flatten it | high | −150 to −350 H | peak vs live ~0.4 GB measured (round 3/7); heap = high-water mark | plan_20261216_phone_memory |
| Road graph Seg/patch objects to arrays (cut 1) | medium | −20 to −30 H | plan's own estimate | plan_20261216_phone_memory |
| Bundle JSON dicts → compact arrays | medium | −10 to −30 H | bundle 23–60 MB; dicts ~2–3× raw | plan_20261216_phone_memory |
| Census of unwalked roots (~300 MB unreached) | medium | −0 to −100 H (enabler) | finds owner of ~300 MB live | plan_20261216_phone_memory |
| Clean frame-time A/B for precipitation | low | 0 | test | agent report |
| Per-frame allocs, terrain shader, adaptive render scale | medium | −5 to −30 G | render scale <1 shrinks frame/depth buffers (1170×2532 ×~16 B ≈ 47 MB at 1×) | plan_20261119_polish |
| Far-horizon frame time + memory check | medium | 0 (check) | measurement | plan_20261211_far_horizon |
| Startup benchmark after GPU restart | low | 0 | test | plan_20261209_startup_frametime |
| Binary cache container GTN1 | medium | −10 to −40 H peak | no JSON strings/tokens while parsing caches | plan_20261122_saved_routes_cache |

### Data and publishing
| Item | Signif. | Est. MB | Basis | Source |
|---|---|---|---|---|
| Publish NVDB type 5 median barriers | high | +0.5–2 H | line data (median already 9 MB in census) | plan_20261215_median |
| OSM re-bake removing the old E6 crossing | medium | 0 | data | tunnels_audit §15 |
| Publish NVDB 67 tube floors | medium | +0.2–1 | tube data | tunnels_audit §11 |
| poi re-bake | low | ~0 | data | agent report |
| Owner approvals: data-source downloads | (gate) | 0 | approval | plan_20261213_data_sources |
| NVDB 9/10 kerb data (~75 MB bake); OSM sidewalk tags | medium | +2–6 H | ~75 MB nationwide → a few MB in the 8 kept bundle cells | plan_20261214_sidewalks |
| Sentinel-2 calibration masks | low | 0 | bake constants | plan_20261214_sentinel2_calibration |
| Overpass cached/self-hosted source | low | 0 | infra | todo.md |
| Owner tunnel questions §7 | (gate) | 0 | owner | tunnels_audit |
| Edge-case DuplicateWays tags in next bundle (turn:lanes, placement, covered, level) | low | +0.5–2 H | more tag strings per way | CHANGES 2026-12-16 |

### Docs and tests
| Item | Signif. | Est. MB | Basis | Source |
|---|---|---|---|---|
| Docs left open (junction section, embankment, sidewalk) | low | 0 | docs | smooth_crossings; embankment |
| Asset review sheet: kerb and sidewalk | low | 0 | editor | plan_20261214_sidewalks |
| Browser checks left unticked | low | 0 | test | signs_fix; lights; verges; engine_voices |
| Tests: freeze resume, contact, route sync | low | 0 | tests | resume; car_contact |

## 2. Top 10: most significant, lowest memory
| # | Item | Signif. | Est. MB | Reason |
|---|---|---|---|---|
| 1 | Resume flow on a real phone | high | 0 | Decides whether a dropped tab is a lost drive; test only. |
| 2 | Mountain black wedges + small holes | high | 0 | Visible defects in every area; pure bug fixes. |
| 3 | Crossing survey leftovers | high | 0 to +1 | Piers/roads/bridges in the way are the most visible road errors; rule fixes in existing meshes. |
| 4 | Deck rails on shared decks; piers in road bands | high | 0 | Blocks/clutters lanes; placement only. |
| 5 | Carriageway pairing and height steps | high | 0 to +1 | 2 m steps on main roads; grading only. |
| 6 | HUD current speed limit | high | +0–0.5 | Speed limits already in data; one label. |
| 7 | Far lakes in NEAR (publish + FarWaterOn) | high | +0.2–1 | Lakes vanish beyond 1 km in NEAR today; folded into the existing far texture. |
| 8 | NVDB median barriers publish | high | +0.5–2 | Real barriers on motorways; small line data, code ready. |
| 9 | Edge at the NEAR boundary | high | +0.5–3 | Road ends vs far terrain is what every phone player sees. |
| 10 | Ferry quays + ferry legs (ramp, moored ferry, barrier, crossing) | high | +1–3 | Core Norwegian drive; ~1 k-vert ships as proven by intl ferries. |

(Next: windscreen drops +1–5 G, high; pace note "over bridge" ~0, medium; snowflakes at dusk 0, medium.)

## 3. Notes
**Avoid on phones (or gate to FULL / desktop):**
- Traffic P0+P1 (+20–50 MB H plus G) and P3/P4 parked cars — biggest single add; on phones keep a small vehicle ring (≤ 10) and share the road graph.
- Photo mode at full resolution (+15–40 MB transient, permanent in a heap that never shrinks) — capture at reduced size on phones.
- Aerial-photo ground palette (+10–40 MB) and AR50/NiN textures — per-tile textures scale with tiles.
- Sidewalks (+12–35 MB) and house details (+8–23 MB) — city-dense meshes; keep colliders as boxes, NEAR-only.
- Velocity-led DTM preload (+5–20 MB peaks) and fine-DTM deck builds — raise the startup peak, which is what kills iPhones.

**Save memory (do first for the ≤ 0.9 GB target):**
- Flatten the t 20–32 s build peak (−150 to −350 MB): the only item that alone can reach the target.
- Census of the ~300 MB unreached live data (enabler, up to −100 MB).
- Binary cache GTN1 (−10 to −40 MB peak), bundle JSON dicts to arrays (−10 to −30), Seg/patch arrays (−20 to −30),
  junction template P5 / road join (−5 to −15), embankment code cleanup (−2 to −10).
- Adaptive render scale (−5 to −30 MB GPU/shared RAM).
