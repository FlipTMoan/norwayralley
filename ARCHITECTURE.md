# Architecture

_Updated 2026-12-28 (timers on the player's own device); earlier 2026-12-26 (trains by the timetable; GPS tracking mode); earlier 2026-12-25 (nature sites; large bridges: BridgeTable, BridgeShapes; cyclists and pedestrians, MY BIRDS); earlier 2026-12-24 (tourist routes in advance, route screen tabs, 50 sights); earlier 2026-12-23 (room server in `server/`; Unity: safer rooms; friends' cars predicted to now; cars as files of their own in the web build; cemeteries; sheep, lynx and red foxes); earlier 2026-12-22 (Unity: traffic bodies: VehicleShape / VehicleSkin; RACE against AI competitors — Opponents Roster / OpponentRace / RaceTraffic / OpponentContact / RaceSplits; petrol stations and shop signs, slow devices start sooner, road traffic P2; solid traffic cars, ships and the coastal express, New Year fireworks, wildlife in nature reserves, airport traffic); earlier 2026-12-21 (road traffic merged, off by default: Rally.Traffic, throttled by the phone budget and the QUALITY ladder, now 12 steps with traffic, birds and the opponents' physics slots); earlier 2026-12-19 (Unity road first: the LOADING AHEAD hold replaced by Gameplay/StreamGovernor, a soft top speed from the ready road ahead and its growth rate, named as a passing car fault (CarState.Governor, CarSim.GovernorDecel); scenery-only overlays wait behind waiting roads (GameController.DeferredForRoads); Unity start: nothing loads before START ENGINE — StartChoice, GameController.StartChoice, World/StartBackdrop; stale-page reload through version.json and the build stamp; Http request counters and `load:` lines; Unity AI opponents P0: Rally.Opponents, one AI car on the stage, CarSim near / kinematic far, FrameProbe opp); earlier 2026-12-17 (Unity TEAM: room status with health and ping over the existing state packets); earlier 2026-12-16 (rendering rules: one canonical home each, indexed in `.claude/skills/README.md`; stale notes on sloped rivers and winter roads corrected; 2026-12-15: dual carriageways and central barriers — RoadNetwork.Pairs (paired one-way ways graded on one cross section), MedianBarrier (NVDB 5 Midtdeler from the bundle, default steel rail on paired motorways / motortrafikkveier), RoadSurfaceLine.Rail, GameController.Median, -previewPairs; 2026-12-15: friends' cars — Net/StartGrid, Net/CarContact (CarBox, ContactBook, Bump), Session `bump` relay, GameController.CarContact, CarController.ApplyCarHit / PushOut; 2026-12-15: route top 10 — Core/TopTen + TopTenStore, Net/TopTenCodec, Session `top10` relay, GameController.TopTen, HUD top10Overlay with the L plate; 2026-12-14: look calibrated against photos — SceneLook day adaptation (KeyLight, DayAdaptation, PostExposure = max(night, day)), Sky.shader clear-day tune, AirLook.HeightFogThin → _RallyHeightFogThin, GroundFog.Formed / ReachM / MaxAlpha; 2026-12-14: OSM sights — bake_poi.py → bundle group poi (layer osmf), Geo/Osm/Sights (SightParse), BundleSource.SightObjects, Features.Sights, World/Sights SightRules / SightMesh / SightLayer, Rally/Sights + Rally/Waterfall, LandcoverSplat.Sights (cliff rock, lookout clearing), GameController.Sights, Editor/PreviewSights; 2026-12-14: famous landmarks — World/Landmarks (records by (OSM type, id), point records, hidden buildings, tier S restyle) + LandmarkTable (hand corrections, sources) + LandmarkTable.Osm.g (OSM building:part shapes, footprints, city walls, ODbL), Buildings.Landmark (three LOD meshes from parts, walls and bespoke shapes in the house vertex layout, LODGroup, wall colliders, no pad over rivers), Rally/House landmark materials (glass, ribbed metal, niche grid), Editor/PreviewLandmarks; 2026-12-14: start where you are — geo.jslib + BrowserDom.GeoStart / GeoRead, Core/LocatedStart (answer → switch / stay / ignore, the route map's mask as coverage, the start's road level), Gameplay/StartSnap + RoadGraph.NearestCarRoad, GameController.StartHere (ask at Boot, switch before START ENGINE, snap free and `&at=` starts, address bar without a stage, room / SHARE / LOG privacy), CarController.Place follows the road and MayStand; 2026-12-14: stave churches — World/StaveChurches (trigger rule, church frame, fit) + StaveChurchTable (records by OSM way id, sources per value), Buildings.StaveChurch (three LOD meshes in the house vertex layout, LODGroup under the tile's buildings, wall collider, box/ring/pad as a house), Rally/House shingle (cladding 7) and arcade (window style 3), Editor/PreviewStaveChurches; 2026-12-14: planes in the sky — Core/AirTraffic + ContrailRule, Presentation/AirTrafficView, Planes.shader; 2026-12-13: road body — Core/RoadBody (mound in the network fit, fill / cut faces and ditches in CarveJob / Carve.compute via Shaders/RoadBody.hlsl, the car's ground beside the ribbon), RoadGraph body flags, -previewEmbank survey; 2026-12-13: steering-wheel force feedback — Core/WheelForceModel, Vehicle/BrowserWheelForce + ffb.jslib (WebHID, lg4ff commands), GameController.WheelForce; 2026-12-13: learner mode — Core/LearnerGuide (arc look-ahead pull, dead-end brake, soft kerb), CarController.LearnerInput / LearnerKerb around CarSim.Step, TileWorld.CarMayDrive + IDrivableRoads (RoadGraph.CarWay, JunctionPatch.NoCars), GameFlow.Learner, GameController.Learner; 2026-12-13: tilt steering — Core/TiltSteer, Vehicle/BrowserTilt + tilt.jslib, GameController.Tilt, TouchInput.TiltSteer, Hud .tilt; 2026-12-12: tunnel split mouths — TunnelMesh.TubeRooms (a tube's faces and solids inside another tube's room left out, portal mouths 8 m out), MouthOpen (mouth never hidden by _GroundClip), joint step rings, SignPlacement.OnOtherRoad; 2026-12-12: tyres on the drawn road — TileWorld.HeightAt takes the top drawn surface: markings decals as JunctionPatches, JunctionPatch.Area (car parks / paths under a carriageway), TopSurface / TopOverPieces A/B, survey PreviewShots -previewTyres (Editor/PreviewTyres.cs); 2026-12-12: houses Phase C — roof overhang from the slope corners, soffit by reversed winding, chimney, collider body ranges (Builder.SolidPos), Rally/House trim/windows/weathering; 2026-12-12: traffic-light controllers — SignalPlacement Adopt / Join / GroupAxes; 2026-12-12: bridge decks never have terrain above them — RoadProfile.UnderDeck in the carve (Eidfjordelv bru); flagpoles and flag days — Core/FlagDays (flag days, Easter, flag hours to sunset), World/Flagpoles (10 % of homes, yard placement, mesh, Props collider, `_FlagUp`), Rally/Flagpole (cloth in the gust field); 2026-12-12: sky, air and grade — Hillaire LUTs, AtmospherePass, AirLook; 2026-12-12: start screen shows the chosen car only, the car is chosen in SETTINGS, StartScreenTests; 2026-12-12: bundle glaciers from NVE — bake_osm.py --glaciers, bake_farice.py --nve; 2026-12-12: snow — SnowSeason.hlsl RallySnowPatch / RallySnowLight (twins SnowCover.Patch, PatchThreshold, PatchFavour), WinterRoads.SpringDays; 2026-12-12: road look — Roads/RoadsideWinter + RoadsideWinterLayer (snow poles, snowbanks), Rally/Roadside, GameController.RoadsideWinter (_RoadWinter, _RoadWeather), Rally/Road winter / wet / cracks / stones, RoadMarkings.UnmarkedBit; 2026-12-12: near scenery — World/Scenery SceneryLayer / SceneryBuilder / SceneryRules / SceneryMesh / PowerLines, Rally/Shore, Rally/Props, Rally/Wire, TileWorld.Scenery, GameController.Scenery, Features.Fences; Water.shader near-bank march and low-sun sky; 2026-12-12: tree variety — World/TreeVariety, broadleaf prototype, meadow ground, grey wolf coat; 2026-12-12: HUD speedometer dial — Core/SpeedDial, UI/SpeedDialView, SETTINGS SPEEDOMETER; 2026-12-11: official wildlife areas — bake_wildlife.py → bundle group wildlife (areas.gtwa), Actors/WildlifeMap, WildlifeAreas.Data, BundleSource.WildlifeAreas, GameController.LoadWildlifeAreas; 2026-12-11: animals in free drive — Gameplay/FreeDriveSectors (road-link sectors ahead of the car, seeded by the road), GameController.FreeDrive, GameController.PlanSector shared by stages and free drive, ActorManager.AddPlaced / ForgetSector / Accept(plan, road); 2026-12-11: ground fog — Core/GroundFog, World/GroundFogField, Presentation/GroundFogRender (injected full-screen pass), GameController.GroundFog, WeatherState.Humidity; 2026-12-11: road types — OverpassQuery v3 / bundle layer roadx, RibbonMesh.BudgetAreas (dense-tile car-park budget), RoadGraphData.Rails / Areas / Paths, RibbonMesh.Areas (AreaPoly, LinePoly: car parks, squares, paths, railway beds as JunctionPatches), RailMesh, RoadMarkings PlainBit / SettsBit in Rally/Road; reindeer, bears and wolves — Actors WildlifeAreas / WildlifeRules (areas, seasons, light, rates, planner, Rudolph), ReindeerMesh / BearMesh / WolfMesh, Rally/AnimalGlow, ActorManager.Accept (not in a tunnel; no road factor), GameController.PlanWildlife; 2026-12-11: TIME picker — Core/TimePicker (seasons, compose, quick picks, SunDay), UI/TimePickerView (season band, day slider, 24 h strip, Painter2D icons), HudController.ShowTimePicker, GameController.Time fills it; 2026-12-11: local cache kept — no eviction, write limit stops writing, version sweep, persist() timing, CLEAR in SETTINGS (see "Unity local cache"); 2026-12-11: far terrain — Geo BundleSource.FarHeights (bundle far/), World/FarTerrain + Rally/TerrainFar, Core/FarView clear-air fog; share links — ShareLinks.State / ParseState / Compose / Address, GameController.Share (link state for the visit, `&at=` start area and pose, address bar once a second, SHARE → BrowserDom.ClipboardWrite); struck animals — CrossingActor Dead state, AnimalPose.Roll, Actors/AnimalBlood, GameController.Wildlife, CarAudio.Impact, CarController.Bump; CHOOSE ROUTE one route list — `#map-list` right of the map with own and tourist rows, `{ev:'route', action:'line'}` → `GameController.ShowSavedLine` → `BrowserDom.MapRouteLine` → `rallyMap.setRouteLine`, `GameController.RouteRow` (ends a, b) / `LinePoints`; CHOOSE ROUTE driving direction — reverse flag on map events, ShareLinks.Osrm(…, reverse), SavedRouteList.FindEitherWay, map arrows; 2026-12-10: QUALITY AUTO: Core AdaptiveQuality / QualityLadder, GameController.Quality, WorldStyleSO.ApplyQuality; smooth tunnel mouths: RoadNetwork.ThroughJoints (grade tie across way joints in NetworkFit), Tunnels.VerticalCurves (tube floor kinks rounded), RoadGraph.Nearest gives no flat-band head start past a way's end (RoadSample.WayEnd); Gameplay SpeedLimitRule (HUD 362 sign from NVDB 105), Recovery / RecoverHint (RECOVER, +5 s, CarController.Shield), WelcomeCard (first-drive card, localStorage rally.welcomed) in GameController.Assist; Core HeadlightBeam + headlight shaping of spot lights in AdditionalLights.hlsl (House, Tree, Fur, Tunnel take the lights too); GameFlow.StartWanted (START ENGINE while loading starts the countdown at WorldReady), GameController.LoadingFraction (one loading bar: start area then start buffer); 2026-12-09: Unity start and frame time: TileAtlas.BlitSlices on WebGL 2, LongKeys comparer, ?probe with ProbeLoop, stepped street-light masts; 2026-12-09: Unity crossings: tube networks (Tunnels.NetworkProfiles, tubeContext across regions), bridge headroom (Bridges.UnderPasses / KeepHeadroom), PreviewCrossings survey; Unity weather and clouds: Core Weather (WeatherState, Forecast, WeatherChoice, SeasonClimate), CloudLook in SceneLook, Geo MetForecast (MET Norway Locationforecast, GeoCache kind "weather" per area and hour), GameController.Weather, SkyAndTime resolves and eases the weather, Rally/Sky two cloud layers, link `&w=`; Unity winter roads and tyres: Core WinterRoads (date, latitude, height, coast → Bare / PackedSnow / Ice), Vehicle TyreGrip (Summer / Winter / Studded on the CarSim surface and brakes), SETTINGS menu (Hud settingsOverlay, HudController.SettingStep, GameController.Settings), link `&tyres=`; Unity houses: every house of a tile (safety caps 6 000 / 3 500), Buildings.BuildSteps and AddColliderSteps, collider squares of 512 m; Unity time of day: Core SunPosition / OsloTime / SceneTime / SceneLook → SceneState, Presentation SkyAndTime the one writer of sun, ambient, fog, sky globals and post exposure (SkyBinder only scrolls clouds), TIME menu and `&t=`, headlight spots by exposure; bundle terrain cells in GTDM version 2, GtdmCell reads versions 1 and 2; Unity banked bends (Roads/Banking, RoadConstants.BankHeight shared by ribbon, carve and IGround; CarSim rides on four wheel contacts and corners faster on a bank); Unity clipmap rings never draw the terrain over a road (lowest band height around a vertex, RoadCoverTests); Unity animals: lifelike moose, muskox herds on Dovrefjell, Rally/Fur (Actors); 2026-12-08: Unity lakes in every tile they cover: wide lakes clipped per tile at the bundle's baked level, lakes with ≥ 50 km of shore in the bundle as pieces; Unity moose in the wildlife zones: the capsule placeholders removed, procedural moose (Actors); CHOOSE ROUTE: map, place search, saved routes and the national tourist routes on one screen in both games; Unity coarse terrain from the bundle: Geo/Bundle GtdmCell, Geo/Dem BundleDem with generated detail, the WCS only for 1 m tiles, which follow the route on a stage (TileScheduler.RouteFineBand 300 m); the JS game reads the live services only, its bundle reader removed; Unity map data bundle reader: Geo/Bundle GtndCell + BundleSource asked first by NvdbSource, NvdbSpeedCameras and OverpassSource; 2026-12-03: Unity Norwegian houses phase 2: Rally/House shader, face UVs and parameters, box gables for notched footprints; phase 1: HouseStyles / HouseStyle / HouseStyleCodec, styles seeded by the OSM id; Overpass water multipolygons with joined rings; 2026-12-02: Unity baked tracks phase 1: BakeFormat "GTNB" records, HeightCodec, IBakeStore + bake.jslib (`rally-bakes`), TileWorld.CaptureTile / OnTileBaked, frozen tiles; 2026-11-30: Unity frame time: per-frame work only when its input changed (water wake, road points, sign reseat via TileWorld.GroundChanged), sign faces in 8-row bands, sign meshes per 128 posts, indexed ground queries; Unity adaptive streaming: StreamRates / StartBuffer, start buffer instead of a fixed start area, route corridor first, behind budget and LOADING AHEAD hold, CPU carve in bands, zone speed only for zone plates; Unity junction clusters as one surface: RibbonMesh.Union (Clipper2 union, PolyTriangulator), medians kept as kerbed holes; Unity taper pieces for merges, cluster corners chamfered with joining ribbons under the pieces, no compound polygon; Unity clusters as per-node pieces with shared seams (PlanMembers, NodePlan.CutAt), ribbon build as time-budgeted iterators with per-build Scratch; Unity junction templates: one piece per junction from the N-arm generator (JunctionKind.Piece, RibbonMesh.AllPieces, PieceDecals overlay + give-way quads), clusters as compound pieces (PlanClusters / PlanCompound), overlapping pieces back to mouths (ResolvePieceOverlaps); Unity road rendering close-out: signed shoulder cover depth (CoverDepth), GiveWayQuad, kerb carve band 8.75 m; Unity road rendering: depth layers for overlapping roads (RibbonMesh.AssignLayers, UV3, Rally/Road depth bias), shoulders on another carriageway left out, JunctionKind.Merge for merges / clusters / arms that cannot be cut, per-corner kerb radii; Unity smooth crossings P3/P5: fillets carved and the car's ground (IJunctionSurfaces, JunctionPatch), rings from their shape, 9/3 before junctions, NVDB stop/give-way, RibbonMesh.BuildSteps; Unity smooth crossings P2: RibbonMesh.Junctions fillets and junction polygons, Crossing kind, RoadMarkings N302 markings in Rally/Road, fold clamp; Unity speed cameras from NVDB: NvdbSpeedCameras, SpeedCameraPlacement / SpeedCameraLayer, SpeedCameraSystem, SpeedFines (2026 rates), WebcamList + webcam.jslib, SpeedCameraHud; Unity traffic signals from NVDB: NvdbSource.FetchSignals, SignalPlacement / SignalCycle / SignalMesh / SignalLayer, RedLightWatch, GameFlow.OnRedLight; Unity junctions from shared OSM nodes: RoadPolyline.Nodes, RoadJunctions table, RibbonMesh.PlanJunctions cuts and main-road shoulder gaps, smooth crossings P1; Unity road joins 2: SmoothThrough pins, RibbonMesh.EndsOnOtherRoads / Curves; 2026-11-22: Unity road joins: RibbonMesh mitres and junction mouths (UV2 in Rally/Road), RoadGraph.SmoothPlan, dependents index, signs after the other tiles' roads, loading view; Unity road regions: RoadRegions, health-based OverpassMirrors with per-server slots, roads before houses, ShowRoads; Unity MY ROUTES: SavedRouteList, RouteTiles / RoutePrefetch / PinningCache, cache pins skipped by LRU, deflate works in WebGL; Unity continuous roads: link roads, survey `-previewContinuity`; Unity overlay data per type with one pause per service: OverlayFetch / ServiceBreakers; Unity road verges: Bioclimate grid, VergeRules / VergeBuilder / VergeMesh / VergeLayer, Rally/Verge; Unity street lights from NVDB: LightPlacement / LightMesh / LightLayer; 2026-11-20: Unity road arrow and finish gate, surface from the drawn road on stages; Unity road tunnels and avalanche galleries, overpass carve rule, ways meeting at one height; Unity solids: footprint push-out, placement check, swept spins; gravel max 120 km/h; Unity game renamed Grand Tour Norway, start screen / LOG bar / MENU; Unity tile seams and streaming frame budget; Unity route map place search; Unity bridges over water: Roads/Bridges + BridgeMesh, deck-aware TileWorld ground; Unity car chooser: eight cars from Art/Cars incl. two buggies, CarSpec per car; 2026-11-19: Unity road signs; JS road splines, junctions and bridges; 2026-11-16 evening: Unity rewrite layers added)._

Retro Norway Rally is a static, browser-only Three.js game, kept in
`legacy-js/` while the Unity/WebAssembly rewrite grows in `unity/`
(plan: `tasks/plan_20261116_unity.md`, layout: `unity/CONVENTIONS.md`). There is no
backend: terrain, map features and road signs are fetched straight from
public Norwegian geodata services and OpenStreetMap, then turned into
low-poly geometry on the fly.

## Modules

```mermaid
flowchart LR
  subgraph UI["index.html + main.js"]
    HUD[HUD / start screen / cameras]
    LOOP[frame loop]
    MM[minimap / CHOOSE ROUTE button] -->|click| MAP[map.js CHOOSE ROUTE screen]
  end
  subgraph World
    TERRAIN[terrain.js<br/>baked GeoTIFF world]
    STREAM[stream.js<br/>streamed chunks]
    FINE[fine.js<br/>1 m road tiles]
    WORLDGEN[worldgen.js<br/>Kartverket DEM WCS]
    LC[landcover.js]
    WATER[water.js]
    BLD[buildings.js]
    SIGNS[signs.js]
    STAGE[stage.js<br/>routes, ribbon, A*, OSRM]
  end
  CAR[car.js<br/>arcade physics + 911 model]
  AUDIO[audio.js]
  RETRO[retro.js<br/>640×360 CRT presenter]

  LOOP --> CAR --> STAGE
  LOOP --> STREAM --> WORLDGEN
  STREAM --> FINE --> WORLDGEN
  STREAM --> LC & WATER & BLD & SIGNS & STAGE
  LOOP --> TERRAIN --> STAGE
  LOOP --> RETRO
  LOOP --> AUDIO
  MAP --> STREAM
```

| Module | Responsibility |
|---|---|
| `main.js` | Renderer, lights, game phases (`loading → intro → countdown → racing → finished`), input, three cameras (`1` overhead, `2` chase, `3` driver's seat), HUD, minimap (click → route map), off-road A* from map picks, debug handle `window.__rally`. |
| `car.js` | Raycast-style arcade car: drivetrain, slip tyres, single-DOF suspension with bounded travel, per-wheel ground following, ballistic take-off and wheel-first landing under real gravity, 50 km/h off the road, anti-tunnelling; water (splash, spray, drag, recovery); the lofted Porsche 911 body. |
| `turns.js` | Pace notes from the stage line: bends (direction, angle, severity) and the next one ahead with its distance in 50 m steps for the HUD. |
| `stage.js` | `StageRoute` (4–5 m samples with `nearest()` to the closest segment), A* rally router, OSRM fetch and segmentation, the gravel ribbon, posts and gates. Exports the ribbon lift constants the car rides on. |
| `terrain.js` | The baked demo world (GeoTIFF → height field), `carveRoad` / `flattenPad`, terrain colouring, sea, vegetation, minimap. |
| `stream.js` | Infinite world: 2048 m chunks of 192² samples fetched from Kartverket's WCS, per-chunk carve, LOD meshes with skirts (holes under fine tiles), forest scatter, map features, disposal. |
| `fine.js` | 1 m ground along the roads: 171 m DTM tiles inside ±100 m of the roads near the car, carved with the road profile, meshed at 1 m / 2 m with skirts; `sample()` answers from them first. |
| `landcover.js` | Per-chunk 16 m grid of cover / species / density from OSM polygons and NIBIO SR16 tiles; ground tint. |
| `water.js` | River and stream ribbons draped in the valley floor; flat lake polygons; remembers the bodies and answers `waterAt(x, z)` (depth + surface) for the sea, shore, lakes and rivers, which the car uses for splash, spray, drag and the foam wake. |
| `buildings.js` | One Overpass request per chunk (`out geom`); footprint → oriented rectangle → typed house instances. |
| `signs.js` | NVDB (Statens vegvesen) sign plates and speed limits → textured plates on posts along the route. |
| `bridges.js` | Bridge spans: OSM `bridge=*` (not `no`/`culvert`) or an untagged water crossing ≥ 6 m with water on both sides and the DTM at water level (`waterProbe`, `wetCore`, `markBridgeSpans`); the grade runs bank to bank (`bridgeRaw`), the deck gets an arch and a clearance lift with ramps (`applyBridgeProfile`); one merged mesh per chunk for deck slab, guard rails and piers, plus height-banded rail/pier boxes for the car. The OSRM stage road is matched to the chunk's bridge ways and water when its Overpass answer arrives (`stream.js markRouteBridges`), then re-graded and the chunks around re-carved. |
| `roads.js` | OSM `highway=*` per chunk: spline, grade, settle junctions by rank (`settleJunctions`), carve into the heights, tarmac/gravel ribbons, `RoadNetwork` (24 m buckets) answering `nearest(x, z, limit, filter)` (with grade, crossfall and rank) for the car, trees, houses and signs. In free drive the network is the car's route. |
| `map.js` | CHOOSE ROUTE, the one route screen (Leaflet over OSM tiles): pins by place-name search (`places.js`), click or typed `lat, lon`, each snapped to the nearest road of the profile within 1 km (OSRM `/nearest`, via `stage.js`), route-by select (OSRM profiles or off-road A*), FREE DRIVE, saved routes, and the National Tourist Routes list (`setTouristRoutes`, `onTourist`; routes from `tourist.js`). Opened from the start screen's CHOOSE ROUTE button or the minimap. |
| `places.js` | Place-name search for the START / FINISH boxes: Kartverket stedsnavn (prefix, then fuzzy), settlements first, Norway only, 12 rows (`rankPlaces`, same rules as the Unity template). |
| `cache.js` | IndexedDB cache in front of every geodata fetch: DEM, Overpass, NVDB, SR16, OSRM, map tiles. Nothing is evicted (2026-12-11): writing stops at 32 GB / 90 % of the browser quota (re-measured every 5 min / 256 MB) or on QuotaExceededError; only CLEAR deletes. |
| `retro.js` | Low-resolution render target with scanlines and dithering. |

## Data sources

```mermaid
sequenceDiagram
  participant S as stream.js (chunk)
  participant K as Kartverket WCS<br/>hoyde-dtm-nhm-25833
  participant O as Overpass API
  participant N as NIBIO SR16 WMS
  participant V as NVDB API v4
  S->>K: GetCoverage 193×193 GeoTIFF (1 m DTM resampled)
  K-->>S: heights → carve road → mesh + default scatter
  S->>O: buildings, landuse/natural areas, waterways, highways (out geom)
  O-->>S: roads (roads.js), houses (buildings.js), water (water.js), area polygons
  S->>N: GetMap SRRTRESLAG + SRRKRONEDEK (EPSG:25833, 16 m px)
  N-->>S: species + crown cover → landcover grid → recolour mesh, regrow forest
  S->>V: vegobjekter/96 + /105 (kartutsnitt, X-Client)
  V-->>S: sign plates + speed limits → signs.js
```

The JS game asks the live services directly; it does not read the map data bundle (only the Unity version does).

All requests run in the background after the chunk's terrain is visible, so
a slow or failing service only delays its own feature. SR16 and NVDB are
awaited independently of Overpass; a failed Overpass answer sets a 60 s
circuit breaker and the chunk retries every 45 s from `world.update`.

## Free drive

`createStreamingWorld({ center, freeDrive: true })` builds the same world
without a stage route. `world.roads` (a `RoadNetwork`) is handed to
`car.setRoute()`: it implements `nearest()`, `roadWidth`, `startPose()` and
the HUD fields of a `StageRoute`, returns the per-road half width, and snaps
the spawn to the first road that arrives (`world.onSpawnSnapped`).

## Ground truth: one height field

The car, the ribbon, the gates, the trees and the camera all read the same
per-chunk `heights` array through `world.sample(x, z)`:

1. Every road line is a centripetal Catmull-Rom spline through its OSM / OSRM
   nodes (`geo.js splinePolyline`: ≤ 5 m and ≤ 3° per sample) with a graded
   `roadY` (running mean by distance) and a crossfall `bank` (rise per metre
   to the left, non-zero only at junctions). Across the carriageway and
   shoulder the surface is the straight line `roadY + bank · offset`.
2. `carveChunk` pulls every ground cell within the road's half width to that
   line, interpolated along the nearest **segment** (not sample), with a
   smoothstep blend out to the hillside; cells up to 1.4 grid steps beyond the
   band are held at or under the road plane so no triangle rises through it.
   The ribbon mesh is that line itself lifted by `ROAD_RIBBON_LIFT + ROAD_CROWN`
   (not draped on the terrain).
3. `car.groundAt(x, z)` evaluates the same line (plus the ribbon lift blended
   over the shoulder), so the tyres stand on the visible gravel.
4. Bridges are the exception: segments whose two samples are both bridge
   samples are not carved (nor is the terrace drawn), so the ground and the
   river stay natural under the span; the ribbon lies on `roadY` and the car's
   `groundAt` returns the deck for a car up on it (within the rails, no more
   than `DECK_CATCH` below the deck) and the natural ground otherwise; a deck
   the car is on wins over a road passing under it.

### Junctions

```mermaid
flowchart LR
  A[chunk's ways: spline, grade, bridges, registry] --> S[sort by rank: stage road, motorway … track, then OSM id]
  S --> J{inside the flat band of a road<br/>that outranks it and shares a node?}
  J -- yes --> P[take that road's surface plane:<br/>height + crossfall]
  J -- no --> K[keep own grade]
  P --> R[C1 ramp back to own grade over 20–100 m,<br/>2 m samples in the ramp]
  R --> N[RoadNetwork chunk copy]
  N --> D{neighbour's copy of a shared way<br/>differs by > 2 cm?}
  D -- yes --> Q[re-settle that chunk next frame,<br/>mesh rebuilt via the dirty-chunk queue]
```

`roads.js settleJunctions` does the settling; the per-way height registry
(`world.roadHeights`) holds the graded profile *before* junctions, so every
copy of a way starts from the same heights and the junction step is computed
from whatever roads are loaded. `streamStats()` reports `roadSettles` and the
slowest chunk road refresh (`roadMsMax`).

## Car physics loop

```mermaid
flowchart TD
  I[input] --> D[drivetrain: gear, rpm, torque curve]
  D --> S[substeps ≤ 8 × 1/120 s]
  S --> L[longitudinal: drive, brakes, drag, rolling, slope]
  S --> T[lateral: slip-angle tyre curve, handbrake, gravel wander]
  S --> Y[yaw: bicycle model, speed-softened]
  S --> G[ground: bounded bounce spring, ballistic take-off when free flight opens a real gap to the ground ahead, wheel-first landing that spends the lift]
  G --> V[visual: pitch/roll from ground samples, body roll/dive, per-wheel travel, dust]
```

## Build and deploy

Vite with a relative `base`; `npm test` runs Node tests under
`legacy-js/tests/` (browser globals stubbed); GitHub Actions runs the tests,
builds and deploys `legacy-js/dist/` to Pages on every push to `main`.


## Unity / WebAssembly rewrite (`unity/`) — "Grand Tour Norway"

The Unity game is called **Grand Tour Norway** (renamed 2026-11-20; player-visible names only: `productName`, titles,
loader. Namespaces `Rally.*`, folder `_Rally`, storage keys `rally.*` / IndexedDB `rally-cache` and the repo URL stay).
Started 2026-11-16 from `tasks/plan_20261116_unity.md`. Unity 6 (6000.6),
URP, WebGPU first with a WebGL 2 fallback, IL2CPP → wasm. Nothing has been
compiled yet (no Unity on the build machine); `unity/docs/integration-review.md`
lists what to verify in the editor. The JS game in `legacy-js/` stays live
until the Unity build reaches parity.

```mermaid
flowchart TB
  subgraph Browser
    DOM[Leaflet map · loader · friends panel]
    JS[jslib bridges<br/>idb.jslib IndexedDB · peer.jslib PeerJS · dom.jslib URL/storage]
  end
  subgraph Unity["Unity (wasm, one C# thread)"]
    UI[Rally.UI<br/>UI Toolkit HUD] --> GP[Rally.Gameplay<br/>GameController · GameFlow · ShareLinks]
    PR[Rally.Presentation<br/>CameraRig · CRT feature · SkyAndTime: the one owner of the light] --> GP
    NET[Rally.Net<br/>Session · GhostTrack · IceConfig] --> GP
    GP --> VH[Rally.Vehicle<br/>CarSim port · CarController PhysX · CarDamage · effects · audio]
    GP --> AC[Rally.Actors<br/>SpawnRules · CrossingActor · ActorManager · AnimalView]
    GP --> OPP[Rally.Opponents<br/>PathBuffer · RacingLine · SpeedProfile · RaceDriver · OpponentCar]
    GP --> TRF[Rally.Traffic<br/>TrafficNet · TrafficSim · VehicleShape · VehicleMesh · VehicleSkin · TrafficView]
    TRF --> RD
    OPP --> VH
    GP --> TR[Rally.Track<br/>StageRoute · PaceNotes · RoadWalk]
    VH --> TR
    TR --> RD[Rally.Roads<br/>RoadGraph · ProfileGrader · RibbonMesh · Bridges · BridgeMesh · Tunnels · TunnelMesh]
    RD --> WD[Rally.World<br/>TileScheduler · TerrainTile · Clipmap · Carve.compute · Scatter.compute · Vegetation · Water · Buildings · TileWorld:IGround · Signs]
    VH --> CORE
    AC --> CORE
    WD --> GEO[Rally.Geo<br/>bundle: GTND + terrain · Kartverket WCS · Overpass · SR16 · NVDB · OSRM · GeoCache · breakers · fakes]
    GEO --> CORE[Rally.Core<br/>Utm33 · Proj · FloatingOrigin · HeightGrid · IGround · RoadConstants · RallyRandom · SunPosition · SceneLook]
  end
  GEO <--> JS
  NET <--> JS
  UI <--> DOM
```

| Layer | What it owns |
|---|---|
| Core | EPSG:25833 frame, floating origin (rebases every 2048 m), the `HeightGrid` ground truth, `IGround`, road profile constants, seeded RNG, log. |
| Geo | Every geodata request with the JS URL formats, the map data bundle asked before NVDB and Overpass (`BundleSource`, GTND cells), the coarse terrain from the bundle's GTDM cells with generated detail (`BundleDem` over `KartverketDem`, which keeps the 1 m tiles and anything outside the bundle), the IndexedDB cache **shared with the JS game** (same database; a hit that fails its type's signature check is dropped and fetched again; the jslib bridges read pointers unsigned, `>>> 0`, as the heap may grow to 4 GB), circuit breakers, fakes for tests. |
| World | Tile streaming (`TileScheduler`: coarse rings, 1 m tiles around the roads near the car or, on a stage, 300 m each side of the route ahead), "Full GPU" ground: heightmaps in a texture array, geometry clipmap with vertex displacement (rings coarser than 2 m give a vertex beside a road's carved band the lowest band height around it, so terrain is never drawn over the road), compute carve (Burst job fallback), landcover splats with tree line and snow line, GPU scatter of species-typed trees drawn with `RenderMeshIndirect` (six prototypes incl. broadleaf by bioclimatic zone; every tree its own shape in the vertex shader from a UTM hash, `TreeVariety`: no extra meshes or draws), water (lakes, rivers, sea, wake), extruded OSM buildings, road tunnels kept under the natural ground when seen from outside (Rally/Tunnel `_GroundClip`), short dead-end accesses left out of the road regions (`RoadStubs`), real road signs (NVDB plates placed on the shoulders, Norwegian faces painted into a shared atlas, one mesh per near tile), street lights (NVDB light points, masts and lit stretches beside the drawn road, one mesh per near tile), traffic signals (NVDB plants, poles and heads beside the drawn road on a simulated cycle; poles, arms and housings in one mesh per near tile, the lamps in a second whose colours change with the phase), road-verge grass, wildflowers and bushes by bioclimatic region (64 m cells near the camera, plants put on the drawn ground by the shader), physics colliders (buildings: one MeshCollider per 512 m square, added over frames; pooled tree capsules, sign posts and light masts as props, water triggers), procedural sky. |
| Roads | OSM road graph with NVDB attributes (surface, width per sample: `RoadWidths`), grading, banked bends (`Banking`: superelevation from radius and speed, run-off ≤ 0.25 %/m, flat at junctions; one cross section `RoadConstants.BankHeight` for ribbon, carve and the car's ground), carve segments, ribbon meshes, `Nearest` (all roads, on the ground, or bridge decks). Bridges: spans from `bridge=*` or a water crossing, deck profile (bank to bank, clearance, ramps, N100 headroom over roads passing under it: `Bridges.KeepHeadroom`), one deck/rail/pier mesh per tile with a rail/pier collider; spans carve nothing and the car's ground (`TileWorld`, an `ILayeredGround`) is the deck while the car is up on it. Tunnels: `tunnel=yes` ways are tubes; tube ways that meet only each other are one tube network (`Tunnels.NetworkProfiles`: portals where another road meets it, joints solved in between, tubes of neighbouring regions read in), graded straight between its portals (under the sea 40 m down, under land with 5 m of ground over the roof; kinks rounded into vertical curves, `Tunnels.VerticalCurves`), carve nothing (the mountain stays), drawn as tube + lamps + portals (Rally/Tunnel), solid walls; the car's ground is the floor while it is below the roof, the terrain shader cuts holes at portals; avalanche galleries are roofed roads. Ways that share an OSM node meet at one height (node registry). Joins: two ways of one road are smoothed together through their joint (`RoadGraph.SmoothPlan`), runs ending at one point share a mitred end cross-section, centre dashes are centred on every way end; junctions come from the OSM nodes the runs share (`RoadPolyline.Nodes` → `RoadJunctions`): at a Priority node the through pair stays unbroken, every other arm ends at a cut past its corner fillets (circles tangent to both carriageway edges, norm radii; the polygons are the car's ground and are carved, `IJunctionSurfaces`) and a mouth polygon fills between the cut and the main road, whose shoulder is left out exactly between the tangent points; a Crossing node (no through road) gets one polygon (`RibbonMesh.Junctions.cs`); markings by N302 (`RoadMarkings`: centre line by limit and sight, 9/3 within L_s before junctions, give-way lines, stop/give-way from NVDB plates 204/202, dashed edge line across mouths); roundabout rings also found from their shape (circle fit, `RoadGraph.FindRings`); the ribbon is built over two frames (`RibbonMesh.BuildSteps`); other nodes fall back to mouths from `Covered` (`RibbonMesh.Mouths`, `EndsOnOtherRoads`, UV2 in Rally/Road); pinned nodes stay exactly on OSM (`ProfileGrader.SmoothThrough`); tight curves get stations on a Catmull-Rom curve between the 5 m samples (`RibbonMesh.Curves`). |
| Track | Stage line (4 m samples, segment-nearest), pace notes (positive = left in Unity's frame), the seeded `RoadWalk` endless-stage generator. |
| Vehicle | Faithful port of `car.js` as a pure `CarSim` (the body on the mean of four tyre-envelope contacts, banked bends add lateral grip: `ChassisGround`, `BankLateral`) + PhysX overlap collisions, water triggers, per-system damage (engine, steering, suspension corners, radiator, body, windscreen, lights) feeding back into the sim, GPU dents, particles, lights, audio. The garage: one `CarSpec` per car (mass, power, gears, driven wheels, grip, travel, turbo lag, body box measured off the model) and `Garage` (wire ids, names, credits, card stats). |
| Actors | (2026-12-11) Stages and free drive alike: in free drive `Gameplay/FreeDriveSectors` plans the road graph ahead of the car in ~1 km sectors of each `RoadLink` (seeded by the way and its junction keys), each through the stage's `GameController.PlanSector`, and `ActorManager.AddPlaced` spawns those plans by straight distance (150–350 m, not behind the car, retired 450 m away). Moose only on the NVDB 291 wildlife danger stretches along the route, muskox herds only in the Dovrefjell range, and (2026-12-11) reindeer herds, bears and wolves in their areas (`WildlifeAreas`: since 2026-12-11 the official areas from the data bundle — `Actors/WildlifeMap` reads `wildlife/areas.gtwa` (bake/bake_wildlife.py: Landbruksdirektoratet's herding areas and five seasonal pastures, Miljødirektoratet's wild reindeer areas, bear management areas and wolf zone; lat/lon pieces of a 0.5° × 1° grid, indexed by a 0.25° grid), loaded by `GameController.LoadWildlifeAreas` before `CreateRoute` plans, with `BundleSource.WildlifeAreas()`; the herds' season factor from the pasture of the month (`WildlifeRules.HerdSeason`), bears 0.35 in a 30 km fringe; without the group the hand-drawn lat/lon polygons of the reindeer herding areas, the Finnmark core, nine wild reindeer areas, the bear regions and the wolf zone; `WildlifeRules`: rates per 100 km × season (reindeer by month, the bears' latitude-adjusted den season) × light (sun elevation) × height (wild reindeer), a per-kind seeded hazard planner, Rudolph's 5 % in December, no thinning by road kind (only tunnels refused by `ActorManager.Accept`); `ReindeerMesh` (antlers on both sexes, `Nose` for the red nose: `AnimalView.AddRedNose` + `Rally/AnimalGlow`), `BearMesh`, `WolfMesh`, gait styles incl. the bear's sway; the new kinds run on the ground: `ActorSpec.Leaps` only for moose) (`SpawnRules`: seeded plans; moose walk or bound across, leap into the road or walk in and stand; muskox herds graze within sight, bunch up and face the car, cross one by one, or a lone bull stands in the road); `CrossingActor` state machine with ballistic leaps, hits and near misses (2026-12-11: struck at 15 km/h or more `Dead` — thrown by momentum, falls onto its side, stays as a body the car bumps (`ActorManager.Bump`), a herd within 60 m scatters; slower a stagger; blood burst and fading ground stains in `AnimalBlood`, wired in `GameController.Wildlife`; the car: `CarController.HitAnimal` → `CarSim.ApplyAnimalHit` inelastic speed loss, `CarDamage.ApplyAnimal` front damage that never wrecks); the animals are procedural skinned meshes (`AnimalMesh` smooth tubes, `MooseMesh`, `MuskoxMesh`, ~3k triangles) with a fur shader (`Rally/Fur`), animated in code (`AnimalRig`, `AnimalGait`: walk, trot, gallop, leap, stand, graze, watching the car, ear flicks; feet kept on the ground by forward kinematics; `AnimalView`). |
| Opponents | (2026-12-19, P0 of `tasks/plan_20261218_ai_opponents.md`) A pure AI driver for a car of its own: `PathBuffer` (the stage line ahead in 2.5 m samples, one 500 m sector a frame), `RacingLine` (relaxed inside the drawn road), `SpeedProfile` (grip × curvature, top speed, gravel, crests, braking envelope), `RaceDriver` (a `CarInput` like `ScriptedDriver`), `OpponentCar` (CarSim near the player, a calibrated kinematic model far). P1 (2026-12-20): `Roster`, `OpponentRace` (N cars, grid, splits, finish and projected times), `RaceTraffic` (following, passing, blocking, courtesy), `OpponentContact`, `RaceSplits`; the start screen's MODE / OPPONENTS / SKILL (GameController.Opponents). Not an Actor kind. |
| People | (2026-12-25) The odd cyclist and walker along smaller roads, on stages and in free drive: `Actors/PeopleRules` (rates, hour, season, day seed) → `Gameplay/PeopleRoads` (a way over the `RoadGraph`) → `Actors/RoadPerson` (sim, EPSG:25833) → `PersonView`; `GameController.People` plans them with the `FreeDriveSectors`, hands them to `TrafficSim.People`, `OpponentRace.People` and `LearnerGuide.Avoid`, and turns a hit into `GameFlow.OnPersonHit` (+60 s). Apart from the animals: no blood. Switch: TRAFFIC. README-world.md, "Cyclists and pedestrians" |
| Roadworks | (2026-12-25) One closed lane with shuttle lights here and there: `Roads/RoadworksRules` (tile, week, season, hours) → `RoadworksPlanner` (a place on the `RoadGraph`) → `RoadworksSite` (its frame, line round, lights, what stands where; pure) → `RoadworksSigns` into `SignLayer`, two `TrafficPlant`s with their own `SignalTiming` into `SignalLayer`, `RoadworksView` (meshes, colliders, loose cones). `GameController.Roadworks` plans per coarse tile once roads and signals are in and answers for LEARNER, the arrow, the AI line (`PathBuffer.Narrow`), pace notes, HUD limit and TO ROAD; the crew are People's figures. README-world.md, "Roadworks" |
| Traffic | (2026-12-20, P0 and P1 of `tasks/plan_20261212_traffic.md`; NORMAL by default since 2026-12-24, `&traffic=off|low|normal`; a crash from 60 km/h closing speed can throw the player's car over: `Vehicle/CarTumble`, a rigid box that takes over from `CarSim` until the car is back on its wheels) Road traffic local to the client: `TrafficNet` (directed lane links from the loaded `RoadGraph` links and their `Oneway`/`Access`/`Lanes`/`Half`/`Kmh`, rebuilt in WorkBudget slices on `RoadGraph.Version`), `TrafficSim` (pure: spawn ring by class density × hour, seeded identity, IDM following under a per-lane speed profile, seeded path choice, one junction box lock per node, the player as leader/obstacle, OBB contacts → `CarController.ApplyCarHit`), procedural generic bodies (`VehicleSheet`, `VehicleMesh`: LOD0 rounded body with pillars, wells and mirrors within 60 m, LOD1 low-poly to 300 m, LOD2 box) drawn instanced by `TrafficView` (`Rally/TrafficBody`). 2026-12-21 evening: town streets (OSM limit ≤ 50 km/h) ×3 density; vehicles stop for signals (`TrafficSim.Plants` from `SignalLayer.PlantsNear`, `SignalCycle.MustStop`, amber only when they can stop); live actors within 600 m are obstacles (leaders) for the traffic. 2026-12-22: bodies from `VehicleShape` (the surface) sampled by `VehicleMesh` at four levels, their windows, lines, lamps and plates on one code-painted texture per type (`VehicleSkin`, made when first needed, a step a frame), clear coat and road dirt in the shader; one step coarser and `_Plain` on the phone budget or without full traffic (`TrafficView.Detailed`). Wired in `Gameplay/GameController.Traffic.cs` after the opponents. |
| Parked cars | (2026-12-26, `tasks/plan_20261226_parked_cars.md`) The traffic's models standing still. `Traffic/ParkedRules` (pure: when a spot is taken by kind, part of the day and kind of day; limits by device and QUALITY) → `ParkedPlanner` (pure over `IParkedMap`: the spots of a 128 m cell from houses, car parks, streets and track mouths, in steps; a car lies wholly in its own cell, so the load order does not matter) → `ParkedCars` (cells round the camera, who is out decided out of sight only, four wheels on the drawn ground, contacts, `Still`) → `TrafficView.Draw`, in the traffic's own batches; snow per car in `_Lamps.x` under 0. Wired in `Gameplay/GameController.ParkedCars.cs`, made with the scenery; `&parked=0` off. Paints: `VehicleSheet.Colours`, `VehicleSheet.Paint(type, seed)`. |
| Gameplay | Phases, clock, penalties (moose or muskox hit, red lights run: `RedLightWatch` against the stop lines each frame, +10 s), roadside repairs (`RoadsideRepair`, owned and reset per stage by `GameFlow`: spare wheel +60 s, radiator patch +90 s, once each, car held a few seconds), retirement, share links (the stage in the JS formats, then the state params `at car tyres t w cam gear slide`, read-only `quality sound`: `ShareLinks.State`; `GameController.Share` applies a link for the visit without saving it, starts the car at `&at=` with the world loaded around it first, keeps the address bar on the stage and settings via `history.replaceState` once a second, and SHARE copies the link with the car's spot), the bootstrap `GameController`. Driving helpers (`GameController.Assist`): the posted limit for the HUD sign (`SpeedLimitRule`: nearest NVDB 105 polyline with a heading tie-break, calm changes), RECOVER (`Recovery`: the stage line or nearest road, right-hand lane, +5 s on a stage, never past where the car left the stage road; `RecoverHint` suggests it when stuck) and the first-drive welcome card (`WelcomeCard`: controls for keyboard, gamepad, wheel or touch). The road marks it owns: `RoadArrow` (the direction arrow lying on the road 15–30 m ahead, following the stage line or, in free drive, the road under the car; heights from the layered ground every frame, Rally/RoadMark) and `FinishGate` (checkered banner on two solid posts over the finish line, a checkered line painted across the road; re-placed twice a second). QUALITY (`GameController.Quality`, 2026-12-10): `Core/QualityLadder` orders the rendered features (since 2026-12-21, 12 steps in the owner's order: SSAO, far shadows, full traffic, water reflection, snow detail, full birds, SMAA, dense vegetation, far traffic + the AI opponents' physics slots, resolution 85 % / 70 %, shadows; measured with `&qsweep`; the knobs `TrafficShare` / `TrafficNearM` / `TrafficFarM` / `TrafficReachM`, `BirdShare` and `OpponentPhysicsSlots` are read by `GameController.TrafficLimits` (with the phone budget), `GameController.UpdateBirds` and, once merged, the opponents) and `Core/AdaptiveQuality` (pure, EditMode-tested) turns one off at a time when the median driving frame of a 6 s window is over 36 ms, 9 s apart, back up once per stage after a fast minute; `WorldStyleSO.ApplyQuality` applies a step to the URP asset, the camera, SSAO and `_RallyNoMirror`. |
| Net | PeerJS rooms byte-compatible with the JS wire format, ghost cars, ICE config with a TURN slot. |
| UI / Presentation | HUD, start screen hooks, three cameras, CRT presenter, sun by hour/month/latitude. |

Car art: `unity/Assets/_Rally/Art/Cars/<name>/` with a `LICENSE.txt` each
(CC BY 4.0 models only; list in `unity/docs/car-models.md`).

### Unity map data bundle (2026-12-08)

Norway's NVDB objects and OSM ways are baked once into 8 km GTND cells (`bake/`, format in `bake/gtnd.py`, layout in
`bake/README.md`) and served at `/norwayralley/data/`, next to the Unity build at `/norwayralley/unity/`. The Unity
reader is `Runtime/Geo/Bundle/`: `GtndCell` (the cell's layer table; each layer inflated with `DeflateStream` and
decoded into flat arrays only when asked, bit for bit what `gtnd.decode_layer` gives) and `BundleSource` (manifest once:
`manifest.bin` first, `manifest.json` for a bundle without it; the dictionaries from one binary table per group,
`dict/<group>.gtsd` (`GtsdTable`, values decoded on first use, 2026-12-17), or `dict/<layer>.json` once per layer; cells through the GeoCache as kind `bundle`, keyed by URL + the manifest's build
stamp, the last 24 cells kept decoded). It rebuilds the live answer for the asked box: NVDB `objekter` (WKT, `egenskaper`,
`lokasjon` from the baked side / direction / road-user group or the whole stored `lokasjon` of speed cameras,
`relasjoner`) and Overpass `elements` (ways with geometry and tags, multipolygon relations with outer / inner member
ways; the road answer in the slim cached shape), every object whose bounding box meets the box, each id once, ways
before relations by id. The parsers are unchanged. (2026-12-12) The land-cover layer's `natural=glacier` areas and the far
glacier cover (`farice/`) are baked from NVE's official 2018–19 glacier inventory (`bake_osm.py --glaciers`,
`bake_farice.py --nve`; NLOD), not from OSM, with the same tags, so no reader changed.

```mermaid
flowchart LR
  F[NvdbSource.FetchObjects<br/>NvdbSpeedCameras.Objects<br/>OverpassSource.FetchRoads / FetchFeatures] --> B{BundleSource}
  B -- "every cell of the box in the manifest,<br/>layer baked, cells loaded" --> A[answer in the live shape<br/>→ existing parser]
  B -- "null: no manifest · layer not baked ·<br/>a cell absent · a load failed" --> C[GeoCache of live answers → NVDB / Overpass]
  B -. cells .-> G[GeoCache kind bundle<br/>→ HTTP ../data/ or editor directory]
```

Where the bundle lives: WebGL resolves `../data/` against `Application.absoluteURL`; the editor reads
`~/rally-bake/data` (or `RALLY_DATA` / `BundleSource.DataOverride`: a directory, an http(s) URL or `off`) straight from
disk. No manifest → one log line and everything asks the live services as before. A saved route's download sees the
bundle through its pinning cache (`BundleSource.Over`), so the cells it used are pinned with the route. One log line per
tile or region the bundle answered (`bundle: signs 96×12 105×3 for …`, `bundle: roads roads 812 for …`).

**Slimming** (2026-12-23, `bake/slim_bundle.py`, the last bake step): the osm, nvdb and roads cells without what no reader takes. Waterways,
speed limits (105) and surfaces (241) are cut at the cell edges and numbered from 2^43 on, so their ids are not OSM's or NVDB's; a new
reader for a dropped type, tag or relation needs it taken off that script's lists and the bundle baked again.

**Terrain** (same date): the bundle's `dem` group holds one GTDM cell per 8 km cell (`bake/bake_terrain.py`: 401 × 401
heights 20.48 m apart, 1 m steps; GTDM version 2 since 2026-12-09: a per-cell least-squares predictor of 10 taps, zig-zag
varints, deflate, 226 MB for Norway; `GtdmCell` also reads version 1, planar predictor + int16 + deflate, 329 MB, so
cells cached from an older bundle still work). `BundleSource.DemCell` gives a cell (`GtdmCell`), the sea
(a covered cell without a file) or null; `Geo/Dem/BundleDem` reads coarse tiles from it bilinearly and adds a generated,
slope-scaled noise detail in world coordinates, and hands whatever the bundle cannot answer to `KartverketDem`.
`bake/repair_ground.py` (2026-12-24) runs over both ground groups after their bakes: false hills in lakes and rivers go down to the water in `dem` and `fine`,
and `dem` takes the 1 m model where the ground has changed since DTM 10.

**Fine ground** (2026-12-22): the group `fine` holds the 1 m tiles near the roads, one GTFN file per 2048 m block that has any
(`bake/bake_fine.py`; up to 8 × 8 tiles, an offset each, so a start asks for 1-4 files). A tile is 129 × 129 samples 2 m apart
in an error-bounded pyramid (`bake/gtad.py`, `AdaptiveGround`): from 128 m spacing down, each level is predicted from the ones before
(4-point cubic) and only differences larger than the sample's tolerance are stored, range coded. The tolerance grows with the
distance to the nearest drivable road (10 cm up to 25 m, 3 m from 267 m on). An edge is predicted from itself and its
tolerance follows from the world position, so neighbours agree exactly; whole millimetres, so the game's heights are the
baker's bit for bit. `BundleSource` keeps the last 8 blocks packed; decoded tiles are not kept. `BundleDem.HasFine` lets such a tile pass
the DTM breaker's pause. The road surface itself does not depend on these tiles (it is graded on the coarse ground, `RoadGround`).

**Forest** (2026-12-22): the group `cover` holds NIBIO's SR16, one GTCV file per 8 km cell with forest (`bake/bake_cover.py`; 16 tiles of
2048 m, each decoded alone, so nothing big is kept: `BundleSource` holds the last 9 cells packed). Within 100 m of a drivable road the
raster's 16 m pixels are kept as they are, elsewhere 32 m squares; the crown class is one per 32 m square, at most one class (of ten) from the
mean of its pixels. The height of the wood (SR16's top height, 2 m classes) is stored at the corners of 64 m squares, the same on a shared tile edge;
`CoverCell` blends between them into `CoverRaster.TreeHeight`, `LandcoverSplat` puts it in the cover texture's height code, and the scatter varies each tree
± 23 % round it, seeded by its place (a file without heights: the trees' own sizes). Same range coder as the ground, contexts from the pixels to the west and south, starting chances counted over Norway (`PRIORS`,
in the baker and in `CoverCell`). `OverlayFetch.BakedCover` is asked first and also while NIBIO is paused; `Sr16Source` asks NIBIO's WMS only where
the bundle has no cell (abroad, no bundle, a file that failed). A covered cell without a file has no forest (manifest `complete`).

```mermaid
flowchart LR
  T[coarse tile 2048 m, 8 m] --> BD{BundleDem}
  F1[1 m tile] --> BD
  BD -- "cellM ≥ 4 m, every cell in the bundle" --> C[GtdmCell bilinear 20.48 m<br/>+ Detail: noise 40/24/16 m × slope]
  BD -- "sea cell" --> Z[0]
  BD -- "1 m, tile baked" --> FB[FineBlock: AdaptiveGround 2 m<br/>+ cubic to 1 m]
  BD -- "1 m not baked · abroad · no bundle · failed" --> K[PausedDem → KartverketDem → WCS]
  FB -. blocks .-> G
  C -. cells .-> G[BundleSource.DemCell → GeoCache kind bundle]
```

**Lakes** (same date): `World/Water.Build` builds a lake up to a coarse tile wide whole in the tile holding its centroid
(as water.js); a wider one, or one with the bundle's `rally:level` (`Area.Level`, baked by `bake_osm.py` for water wider
than 2048 m), is clipped into every tile it covers (Clipper2 `RectClip`) at that one level (abroad: the first tile's
percentile, kept by OSM id in `TileWorld`). `TileWorld.WaterAt` / `InMappedWater` read the tile under the point and its
8 neighbours. Lakes with ≥ 50 km of shore (Mjøsa, Jonsvatnet; left out by the live query) are in the bundle cut per cell
and through their islands into hole-free pieces with their own negative ids. Flowing water that drops more than 2 m inside
(`rally:sloped`, or `Water.RunsDownhill` on the tile's ground for small ones) is not drawn as a flat lake but full width down its valley (`Water.AddSloped`). The ground inside lake outlines is lowered 0.5 m under the water (`TileWorld.LowerLakeBeds` → `Water.LowerBeds` on the base heights, then carved again).

```mermaid
flowchart LR
  A[Area water<br/>Level = rally:level or NaN] --> W{wider than 2048 m<br/>or a baked level?}
  W -- no --> C[whole, in the centroid's tile<br/>20th percentile + 0.25 m]
  W -- yes --> R[RectClip to each tile it covers<br/>baked level + 0.25 m, else lakeLevels by id]
  C --> Q[TileWorld.WaterNear: 3 × 3 tiles<br/>WaterAt · InMappedWater]
  R --> Q
```

### Unity far terrain (2026-12-11)

The near clipmap ends at 4 km; the mountains beyond come from the bundle's far tiles (`far/<I>_<J>.gtdm`, 64 km, 163.84 m,
`bake_terrain.py --far`). `World/FarTerrain` keeps a 768² toroidal half-float heightmap (125.8 km) around the car, draws it
with a second `Clipmap` (256 / 512 / 1024 m rings) and `Rally/TerrainFar`, and gives way where the near clipmap draws.
`Core/FarView` thins clear-weather fog while it is on; the camera's far clip is 64 km; the tile view ring is capped at the near
clipmap's reach. Details in `unity/README-world.md` ("Far terrain").

```mermaid
flowchart LR
  B[BundleSource.FarHeights<br/>far/I_J.gtdm, NaN abroad] --> F[FarTerrain<br/>768² RHalf, toroidal window<br/>moves every 6 km]
  F -->|_FarHeights, _FarMap, _FarBounds, _FarNear| S[Rally/TerrainFar<br/>Clipmap 3 × 160 cells from 256 m]
  N[near Clipmap square + tile tables] -->|discard where near draws| S
  F -->|FarView.Active| K[SkyAndTime fog density<br/>clear air 2.5e-5]
```

### Unity sky, air and grade (2026-12-12)

The Hillaire atmosphere (`tasks/plan_20261212_sky.md`). `SkyAndTime` owns the tables and drives the air pass; everything is
fragment blits and one full-screen pass, so WebGPU and WebGL 2 share the path.

```mermaid
flowchart LR
  W[WeatherState<br/>MET / climate / preset] --> AL[Core/AirLook<br/>haze · cloud shadow · slope mist · grade]
  SAT[SkyAndTime.UpdateAir] --> L[AtmosphereLuts<br/>transmittance 256×64 · multi-scatter 32×32<br/>sky view 192×108 · aerial atlas 1024×32]
  AL --> SAT
  L -->|_AtmoSkyView| SKY[Rally/Sky<br/>sun · moon · aurora · clouds on top]
  L -->|_AtmoAerial| AP[AtmospherePass<br/>full screen, before ground fog<br/>aerial perspective · cloud shadows · mist]
  SAT -->|FarView.FogDensity aerial| FOG[URP exp² fog = weather haze only]
  FOG --> AP
  AP --> GF[GroundFogPass] --> PP[post: split toning · bloom · ACES]
  SAT -->|AirLook.Grade| PP
```

- The aerial atlas is camera-centred (distance × azimuth from the sun × elevation), not frustum froxels: any surface with
  a world position finds its air without the screen.
- Cost: the per-frame tables are ~50 k texels (sky view 30 steps, atlas 12 steps); the pass is one depth read, two atlas
  taps, two noise taps, and one more (plus an erf) only in mist weather. `&atmo=0` is the A/B switch.

### Unity planes in the sky (2026-12-14, `tasks/plan_20261214_planes.md`)

Generated flights only (live ADS-B services are unusable from a static page: licence or CORS). `Core/AirTraffic` is pure:
routes as UTM 33 lines between airports and corridor gates, flights per hour hashed from (hour, route, direction) so a room
shares the sky; `Airborne()` fills the nearest ≤ 6 within 90 km. `Core/ContrailRule` decides formation (≤ −40 °C), visibility
(open sky) and life (short / long by high cloud and humidity). `Presentation/AirTrafficView` (added to SkyAndTime's object by
`GameController.PlacePlanes`, link `&planes=`) rewrites one dynamic mesh per frame — body, contrail ribbon and light sprites
per plane — and `Rally/Planes` projects every vertex to the far plane along its true direction (as Rally/Stars), hiding it
by depth behind anything opaque and by `SkyClouds.hlsl` behind the sky's deck and cirrus. One draw call, ≤ 852 vertices.

**Take-offs and landings** (2026-12-21, `tasks/plan_20261221_airport_traffic.md`). `Core/AirportTraffic` (pure) holds eight
airports and their runways (OSM end points), picks the flow per kind (into the wind, else a preference; OSL lands right and
departs left) and turns a `Movement` (kind, runway time, bearing to the other end, size) into a path of constant-acceleration
legs: entry 60 km out → FAF 18 km on the 3° glide → touchdown → roll, or line-up → roll → 8 % climb → 60 km out. Generated
flights become movements timed at their 60 km crossing (`AirTraffic.EdgeMovements`), and `Airborne(…, mask)` leaves out
their part inside 60 km, so nothing is drawn twice. The times are estimated (no flight-data service is called). The view adds three slots (9 × 158 vertices at most); a low near plane (`uv0.z = 1`) is
drawn at its true depth with the scene's fog instead of at the far plane, on the drawn ground (`GameController.PlaneGround`).

```mermaid
flowchart LR
  G[AirTraffic routes] -->|EdgeMovements| M[movements]
  W[MET wind] --> R[Flow: runway in use]
  M --> P[AirportTraffic.Pose<br/>approach / roll / climb]
  R --> P
  P --> V[AirTrafficView<br/>near: true depth]
  G -->|Airborne, mask 60 km| V
```

### Unity New Year fireworks (2026-12-21, `tasks/plan_20261221_fireworks.md`)

```mermaid
flowchart LR
  T[Scene clock UTC] --> R[Core/Fireworks.Shape: sparse days, 20:00 ramp, climax 00:00-00:05]
  H[TileBirdWorld house grid, 128 m cells] --> G[GameController.Fireworks: IFireworkGround]
  R --> P[PlanCell / PlanShow per 1 s slot: hash slot+cell]
  G --> P
  P --> V[Presentation/FireworksView: ring of particles, one mesh]
  V --> S[Rally/Fireworks shader: closed-form motion]
  V --> A[CarAudio: bang / crackle / thump, rumble]
```

`Core/Fireworks` is pure: the rate curve (launches per house per hour by Oslo local time), the city shows, the Poisson plan of a
cell or show for one second of the scene clock from an integer hash (a friends room sees the same launches), the site in a cell
off houses and water (`IFireworkGround`), the device budget (`Particles`, `SparkScale`, `ThinSplit`: launches within 500 m are kept first, the far ones thinned), visibility, cloud base and sound
delay. `Presentation/FireworksView` (on SkyAndTime's object, `GameController.PlaceFireworks`, link `&fireworks=`) plans each new
slot, writes every particle of a launch once into a ring buffer of one dynamic mesh (`SetVertexBufferData` on the written range:
start, velocity, birth, life, drag, gravity, colours) and sets four uniforms a frame; `Rally/Fireworks` moves each particle in
closed form (linear drag toward the wind plus gravity, the same as `Fireworks.Ballistic`), draws stars and rocket heads as
streaks, smoke as alpha-blended puffs and flashes / crackle as billboards, never under ~1.5 px. Positions are relative to an
anchor (re-anchored past 8 km), times to an epoch (reset past ~1 h or on a clock jump, replaying the last 6 s). One point light
follows the strongest recent flash near the camera at night. Bangs are queued with distance / 343 m/s and played through
CarAudio. Off season the object is inactive. Within 1.5 km (`Fireworks.FullM`) launches are full rockets and cakes, boosted ×3 on
New Year's night and weighted ×2 in front of the camera / ×0.6 behind (`CellBoost`: only the rate, the hashes stay); beyond it,
and for the `Fireworks.Towns` table out to 25 km (`PlanTown`), a burst is one particle of kind 5 that the fragment shader draws
as an opening ring of stars with a halo, from its own part of the buffer (stars 75 %, smoke 10 %, sprites 15 %).

### Unity ships and fishing boats (2026-12-21, `tasks/plan_20261221_ships.md`)

Generated vessels only (live AIS needs a BarentsWatch secret, which cannot ship in a public page). `World/Ships/ShipTraffic`
is pure apart from the height sampler it is given (`FarTerrain.HeightAt`): one track per 16 km cell, walked from a seed point
from a seed with 350 m room to land in 400 m steps keeping 250 m (Drøbaksundet stays passable), cached; departures per (cell, hour, direction) and sjarker per
(3 km cell, day) from integer hashes, so a room shares the sea; in coast cells sjarker and summer leisure boats lie within
2 km of the shore. `CoastalExpress` (pure) poses 11 coastal express ships on a baked Bergen–Kirkenes route
(`bake/bake_coastal_route.py` → `CoastalRoute.g.cs`: least-cost path over the far heights) from an estimated daily timetable
on the Oslo clock (one departure a day each way, 11-day round trip). `ShipLayer` searches twice a second within the device budget
and the quality ladder, hides a vessel the loaded tiles show on land, and draws per frame with `RenderMeshInstanced`.

```mermaid
flowchart LR
  F["FarTerrain.HeightAt<br/>(bundle far tiles, 164 m)"] --> T["ShipTraffic<br/>tracks per 16 km cell · sjark cells 3 km"]
  C["scene clock · wind · month"] --> T
  B["bake_coastal_route.py → CoastalRoute.g.cs"] --> X["CoastalExpress<br/>timetable · 11 ships"]
  C --> X
  X --> T
  T -->|"Near(): ≤ 32, NEAR 16;<br/>far half off at the vegetation step"| L["ShipLayer"]
  W["TileWorld.BaseHeightAt"] -->|"on land? hide"| L
  L --> H["hulls: Boats.mat (Rally/Boats)"]
  L --> G["wake + lights: VesselGlow.mat"]
```

### Unity trains by the timetable (2026-12-26, `tasks/plan_20261226_trains.md`)

```mermaid
flowchart LR
  NX[Entur NeTEx<br/>7 zips, not in the repository] -->|bake_trains.py| TT[Timetable.bytes<br/>stations · lines · patterns · starts]
  OSM[OSM extract: railway=rail] -->|bake_rail_lines.py<br/>rail_graph.py| LN[Lines.bytes<br/>links · heights · bridges · tunnels<br/>level crossings · each pattern's way]
  DTM[DTM 10] -->|rail_heights.py: one fit| LN
  TT --> LN
  TT --> TC[TrainClock + TrainTable.Pose<br/>pure: clock to place]
  LN --> TC
  LN --> RT[RailTracks<br/>bed heights · decks · mouths · sidings]
  RT --> RA[RibbonMesh.LineAreasOf] & RM[RailMesh]
  TC --> TV[TrainView<br/>nearest trains on the drawn track]
  TC --> LC[LevelCrossings<br/>lamps + barriers by seconds to go]
  LC -->|dark TrafficPlant, Flashing| SL[SignalLayer: traffic, red light rule]
  BT[Border/Crossings.txt<br/>make_border_crossings.py] --> BB[BorderBooms<br/>closed booms at the border] -->|Shut| TN[TrafficNet]
  TM[TrainSets + TrainMesh<br/>types, paint] --> TV
  TV --> HIT[contact · sound · click]
```

- **No national graph at run time.** The baker walks the OSM rail graph once: a Viterbi walk per pattern over the platform tracks of its stations (right-hand running, no turning back on a switch, another track
  where two trains would stand in each other); `dispatch` then plans who waits for whom at stations and passing loops. The table keeps each way as choices at switches, so the game only adds up lengths.
- **The clock decides.** `TrainTable.Pose(pattern, minutes, half length)` is a closed formula (0.9 m/s² up and down, even speed between), with doubles for time and metres; a friends' room needs no messages.
- **The drawn track.** The table's line is within 1.2 m of OSM's; `TrainView` moves every wheel onto OSM's own line and the drawn bed's height, sampled every 4 m and kept until roads are drawn again.
- **Crossings** ask `TrainClock.SecondsTo`, which inverts the same formula: a train that waits before the crossing closes it only when it is about to leave.
- **Sound**: `TrainPass.Gather` (nearest point of a train, crossing bells) adds to `GameController.MoreOutside`; `OutsideChoir` plays it with the cars and planes. Loops from `TrainNoise`.
- **Memory**: 2.6 MB of tables wherever one drives; meshes only while trains are drawn (`TrainView.Trim` frees them 30 s after the last one), sound only while listening.
- **Cost**: at most 5 trains on a PC, 2 on a phone (`GameController.TrainLimits`, with QUALITY's steps), one draw call per car, 1,300–8,200 triangles a train near and about a tenth of that past 260 m.

### Unity memory in the browser (2026-11-23)

The wasm heap (256 MB at start, at most 4 GB) grows and never shrinks, and WebGL collects managed garbage only between
frames, so what counts is the peak. Three rules keep it down: every Mesh / Material / Texture made in code is destroyed
by its owner with its GameObject (ribbons `DropRibbon`, tile water and houses `TileWorld.DestroyView`, the car's damage
copies) — nothing calls `UnloadUnusedAssets`; a stage load yields one frame between `Teardown` and `CreateWorld`, so the
old world's texture arrays are gone before the new ones are allocated; and a cached area's answers, which otherwise arrive
together, are metered (`Geo/Http/ParseBudget`): at most 8 IndexedDB reads in flight (`IdbBackend.Get`) and 8 MB of JSON
decoded and parsed per frame (`CachedSource.Get`, the old Overpass tiles). `PlayMode MemoryTests` guards the first two; `Editor/MemoryProbe` logs memory over repeated stage loads.

Phones (2026-12-24, `tasks/plan_20261224_iphone_memory.md`). On iPhone and iPad `Core/WebHeap` grows the memory once, at the start, to 1280 MB
(`heap.jslib`): where WebKit cannot reserve 4 GB of addresses every growth is a new block and a full copy, so the 21 small steps of an Oslo start needed twice the memory and stood the page
still each time. Untouched pages take no real memory. DETAIL RANGE NEAR also sets the managed heap to grow by a sixteenth instead of a third and to collect after every 16 MB
(`WebHeap.SmallSteps`), paints sign faces at 0.7 of the size (`SignAtlas.Density`), and lets the resting main camera draw behind the start picture every 0.7 s
(`GameController.DrawBehindPicture`, the first ones a layer at a time), so WebGL makes the shaders bit by bit and not all in the first picture, and gives the terrain
texture arrays room for 48 coarse and 16 fine tiles (`NearCoarseSlices`; 96 and 32 else). The web player uses Unity's own allocator, not mimalloc, which reserves
32 to 64 MB at a time (`ProjectSettings/MemorySettings.asset`, platform 20; desktops too). Everywhere: a map answer from the bundle is rebuilt and
parsed object by object (`BundleSource.NvdbEach`, `WorkBudget.SliceBytes`), the forest's CPU buffer holds only the tiles that live, meshes that are only
drawn keep no copy in the heap, and the kerbs, tunnels, barriers and bridges of a tile are built in steps. `&memlog` logs the heap (`&memlog=parts`: what each store holds).

Since 2026-12-27 a built tile holds no road network on phones (`RoadGraph.HoldBuilt` false): `KeepIdle` = `NearNetworks` (16) in all are kept, the farthest from `Focus` (a little ahead of the car) go
first, and what is asked about a way later (`KindOf`, `WayOneway`, `TagOf`, `Kerbed`, `CarWay`) is answered from the tile's own ways (`wayOf`). A network built again is the same network. A tile's surface lines go
once its roads are drawn (`TileOverlay.Used`), its runs are kept for the editor's survey only, `RoadGround` keeps 25 tiles, and plates that look alike share one `SignDesign`. Scratch that a tile's build grows lies in
blocks (`RibbonMesh.Blocks`, `VertexBuffer`, `ChunkList`): the web's heap never shrinks, so one array of 6 MB counts for the rest of the visit.

### Unity streaming: tile seams and the frame budget (2026-11-20)

Every tile is its own Kartverket request, so neighbours disagreed on their common edge (coarse 0.75 m on average, up to
33 m at cliffs) and the 1 m tiles stood up to 10 m off the 8 m ground at their outline. Now a new tile takes its loaded
neighbours' edges and corners (`TileWorld.Stitch`), a fine tile blends into the coarse ground over 16 m at a bare outline
and fades in over 0.5 s (`TerrainGround.hlsl FineWeight`; `TileWorld.FineWeight` is the CPU twin the car drives on), the
carve collects what it carves on both sides of an edge, a ribbon stretch is drawn by one tile, and roads over ground not
loaded yet are graded again once it is in. Streaming work runs in pieces within 5 ms per frame (`Core/WorkBudget`; the
web build has one C# thread, so pieces, not jobs):

```mermaid
flowchart LR
  F[fetch task<br/>DEM, then OverlayFetch lanes:<br/>Overpass · SR16 (bundle, then WMS) · NVDB surfaces / signs / lights / signals<br/>each with its own pause] -->|decode, resample in 32-row bands;<br/>each type as it lands| Q[results queue]
  Q -->|while budget lasts| D[OnTileData<br/>stitch · upload · carve]
  Q -->|one step per call| O[overlay steps<br/>grade ways · ribbon · bridges · signs · lights · signals · splat · water · houses in steps · colliders in steps]
  O --> RQ[re-carve queue<br/>nearest tile first]
  RQ -->|TileWorld.Update, budget| C[carve]
  P[prefetch path<br/>endless: next sector · stage: 2.5 km ahead] --> S[TileScheduler]
  S --> F
```

A coarse tile's overlay data come in one lane per type (`Gameplay/OverlayFetch`, `TileOverlay`): each is applied as it
lands (roads first where signs and lights stand against them) and a type without an answer pauses only its own service
(`ServiceBreakers`: Overpass, NVDB, SR16, DTM) and is asked again alone.

OSM roads (2026-11-22) come per **road region** of 3 × 3 coarse tiles (`Gameplay/RoadRegions`, `OverpassQuery.BuildRoads`),
asked for when a tile is requested (before its DTM); a tile's roads lane returns only when the regions of the tile and its
8 neighbours are in. `Geo/Osm/OverpassMirrors` spreads queries over the healthy public servers (probe first, fastest free
server, per-server slots, hedge after 3 × the usual time, per-server pause; road regions before features). The overlay queue
draws roads nearest the car first and before any tile's houses (`NearestOverlaysFirst`, `OtherRoadsWaiting`); a tile's
ribbon, carve (`RoadGraph.Shown`), bridges and tunnels are shown together once every wanted neighbour's roads are drawn
(`ShowRoads`, `RoadRegions.Showable`).

```mermaid
flowchart LR
  T[tile requested] -->|at once| R[RoadRegions.Prefetch<br/>regions of tile + 8 neighbours]
  R --> M[OverpassMirrors<br/>probe · fastest free · slots per server · hedge]
  T --> D[DTM] --> L[OverlayFetch lanes]
  L -->|roads: all 1–4 regions in| G[grade · ribbon · bridges<br/>nearest first, before houses]
  L -->|features: tile query| H[houses · water · fields]
  G --> S{every wanted neighbour drawn?}
  S -->|yes| V[show ribbon + carve + bridges]
```

`FrameProbe` (Core) times every frame and attributes slow ones; `PreviewShots -previewGlide -previewDrive`,
`-previewSeams` and `-previewContinuity` (roads drawn without gaps, steps or open tunnel / deck ends) are the measuring tools.

### Unity adaptive streaming: a measured start buffer, the route built while driving (2026-11-28)

The world is no longer loaded to a fixed start area and then left to the ring. While loading, the game measures this
session's streaming rates on the start area's own tiles (`Gameplay/StreamRates`): per data type the latency of each answer
and the answers per second while any are outstanding (DTM 8 m, DTM 1 m, Overpass road regions, the other overlays). It also
measures the main-thread work on the way to drawn roads (ground uploads, overlay steps until the roads are drawn, carves)
per coarse tile, over the last 8 tiles, and the frame time without the streaming work. A warm cache answers in milliseconds,
so the build work sets the pace there.

`Gameplay/StartBuffer.Estimate` (pure, EditMode-tested) turns the rates and the speed profile of the route ahead into a start
buffer. The profile is the car's top speed, capped on known gravel or narrow roads, over the stage or 10 km of the endless
line (free drive: 3 km straight on). `StartBuffer.Met` lets the start go before the buffer is ready once the start area is ready and the stream has been idle for
`StartBuffer.IdleStart` (3 s: every scheduled tile Ready, no results queued, no requests open, no data type outstanding): a
NEAR detail range never loads the buffer's far end, and the soft top speed (`StreamGovernor`) covers the rest while driving.

Slow devices start sooner (2026-12-21): on DETAIL RANGE NEAR the start waits for `StartBuffer.BufferFor` —
`SlowBuffer` (300 m), never more than `B` — not `B` itself. The start point, the route
and the tiles round the car are the same on every device; only the wait differs. Once the car is placed, `StartBuffer.EarlyCap`
holds it to `max(60 km/h, (R − 300 m) / (latency + Tb))` (the lead model inverted) under the governor's cap, named plainly on
the HUD (`ROAD AHEAD LOADING - MAX 60 KM/H`), with the governor's clock rule. It lifts for the stage when `R ≥ B`, all of the
line is ready, or the stream has been idle for `IdleStart`. On every device the 1 m terrain stays out of the start: while it
waits, `TileScheduler.FineHold` (150 m round the pin) keeps the route band's fine tiles uncreated (they dequeue before coarse
tiles, so 16–32 of them used to go before the road ahead); lifted at the car's placement, they load and fade in.

- Per tile while driving: `Tb = W × (render + b) / b` (W = road work per tile, b = the driving budget), `T = max(Tb, download interval)`.
- `R = route metres per corridor tile / T`. The corridor is the route's tiles and their 8 neighbours, because a tile's roads
  show only with its neighbours' (`RoadRegions.Showable`).
- Minimum lead `Lmin(V) = V × (latency + Tb) + 300 m`.
- Buffer `B = max over s of [ min(L, s + Lmin) − R × t(s) ]`, with `t(s) = ∫ ds / V`, clamped to [Lmin, min(L, 6 km)].
  With `R ≥ V` this is just the lead; with `R < V` it also covers the deficit up to the end of the route or horizon.

```mermaid
flowchart TD
  subgraph Loading
    SA[start area tiles<br/>ground, roads, overlays] -->|timed: Timed / OnTileNeeded / RoadWork / CarveMs| SR[StreamRates<br/>latency + interval per type<br/>road work per tile · render ms]
    RT[route: stage / endless line / free-drive heading] --> SP[speed profile V s<br/>top speed, gravel 120, narrow 140]
    SR --> EST[StartBuffer.Estimate<br/>B, Lmin, R]
    SP --> EST
    EST --> BF[BufferFor: FULL waits for B<br/>NEAR: 300 m<br/>dtm1 held to 150 m round the pin]
    BF --> GATE{route's first B m<br/>and the tiles around the start<br/>ground + roads shown?}
    GATE -->|no| BAR[LOG bar: LOADING 82% · road 1.8 km ahead<br/>area = first half, buffer = second half]
    GATE -->|yes / 120 s timeout| CAR[place car · start screen · START ENGINE<br/>pressed while loading: GameFlow.StartWanted → countdown at WorldReady]
  end
  subgraph Racing
    PF[PrefetchStage: line from the car,<br/>max 2.5 km, B + Lmin up to 6 km] --> SCH[TileScheduler:<br/>route corridor by distance along it]
    SCH --> Q[overlay order Urgency:<br/>car's tile + neighbours → corridor by route distance → rest]
    Q --> RA[ready road ahead, 4× a second]
    RA -->|ahead < Lmin or around the car missing| BEH[WorkBudget.BehindMs 12 ms]
    RA -->|NEAR short start, R < B| EC[EarlyCap: speed whose lead fits R, ≥ 60 km/h<br/>HUD: ROAD AHEAD LOADING - MAX 60 KM/H<br/>lifts at R ≥ B, line ready or idle 3 s]
    EC --> GOV
    RA -->|ready road short for the speed| GOV[StreamGovernor: soft top speed<br/>min of stop-within-ready-road and growth rate + surplus / 15 s<br/>never under 35 km/h on ready ground · HUD: ENGINE HOT ... EASING OFF<br/>clock slowed in proportion · lifts when ready]
    SR -.->|re-estimated while driving| RA
  end
```

While racing, the scheduler loads the coarse tiles under the line ahead and their neighbours by distance along the route.
These come before ring tiles that are farther out (`TileScheduler.SetPrefetchPath`, `RouteDistance`). Before, they sorted
behind every ring tile. Waiting overlays go in this order: the car's tile and its neighbours, then the corridor by route
distance, then the rest by distance (`GameController.Urgency`). Four times a second the game measures the ready road ahead:
the first sample along the line whose coarse tile lacks ground or shown roads.

- Under the minimum lead at the car's speed, or with a tile within 300 m of the car not ready, the stream gets
  `WorkBudget.BehindMs` (12 ms) a frame. It is logged once per episode (`stream: behind …` / `stream: caught up`).
- The car is never stopped for loading (2026-12-19). Until then a LOADING AHEAD hold froze the car whenever it came within
  1.5 s + 40 m of a coarse tile (2 km) whose roads were not shown, and released it only when the full minimum lead and all
  tiles within 300 m of the car were ready: the owner's "sometimes the game does not allow continuation… after a few seconds
  I can continue". Now `Gameplay/StreamGovernor` measures, four times a second, the ready road ahead (`R`, metres to the first
  coarse tile along the line without ground or shown roads; 0 when the car's own tile is not shown) and the ready ground
  ahead (`G`, ground only), and the growth rate of the ready road's far end over the last 45 s (`r`, m/s, this device), at least the stream rate
  `StartBuffer.Estimate` expects (readiness steps a 2 km tile at a time, so a window can see no step at all). The
  cap is `max(min(√(2·a·(R − 60)), r + (R − 60) / 15 s), min(35 km/h, √(2·a·(G − 60))))` with `a = CarSim.GovernorDecel`
  (2.5 m/s²): the car settles at what the stream keeps up with well before the end, can always stop within the ready road,
  and rolls on at a crawl over the terrain where the road is not drawn yet; only with no ground ahead at all can the cap
  reach 0. It is `CarState.Governor` for `CarSim` (no drive past it, eased down at `a`), shown on the HUD as a seeded
  passing fault (`ENGINE HOT - EASING OFF - MAX 70 KM/H`), with no damage; while it limits the car the stage clock runs at
  cap / speed when the cap began, and rolling over undrawn road costs no off-road time. Logged as `stream: cap …` with the
  pending work, `stream: cap lifted …`; the debug window shows `road ready ahead: N m / N s (wanted N m) · growing … · cap …
  · capped N× N s, lowest …, stops for loading N`.
- In a tunnel and on a bridge the 35 km/h do not hold (the ground there is the hill above or the water below): the car stops before the gap, 30 s at most. In free drive "ahead" is along the road (`WayAhead`), and the squares on that way are built before the car's other neighbours (`StreamGovernor.Turn`).
- Drivable road before scenery in the overlay queue: an overlay with only scenery left to apply (land cover, water,
  houses, signs, lights, signals) is put back behind another tile's waiting roads (`GameController.DeferredForRoads`); it
  used to step on to its end once started, so a town tile's houses held the next tile's roads back.
  Except round the car (2026-12-19): the car's tile and tiles within `GameController.SceneryNearM` (300 m) never wait
  (`SceneryWaits`) and sort with the road work (`ByDistance`); before, central Oslo's houses came ~3 min after START behind
  every road tile of the town, now ~18 s, with the start time unchanged.

Smoothness fixes from the same surveys:

- The CPU carve of a coarse tile (the WebGL 2 path) runs in bands of 16 rows into a scratch copy, a band per step while the
  budget lasts (`TileWorld.CarveBand`). The tile keeps its old heights and stays in the re-carve queue, so its roads stay
  hidden until the last band.
- Placing a town tile's signs asked the zone speed of every plate (a scan of every speed-limit point); now only the 366 / 368
  zone plates ask (`SignPlacement.IsZonePlate`).
- The splat and the tree budget are two steps.

Survey: `PreviewShots -previewStream [-previewDrive S] [-previewDriveKmh K]` (Editor/PreviewStream.cs) reports the time to
the start screen, START ENGINE at once, a glide along the line at K km/h, the ready road ahead per frame, near-misses (under
300 m), frames on undrawn road, and the frame percentiles with the 10 worst frames and their FrameProbe sections.

### Unity start and frame time in the browser (2026-12-09)

A start that froze the agents' Chrome tab for 1.5–2 minutes was measured three ways: `longtask` entries and a wrapped
`WebGL2RenderingContext.prototype` in that tab, and a CPU profile (CDP Profiler, 2 ms) in an own headless Chrome
(`--headless=new --enable-gpu --use-angle=gl`, own profile directory) of a release-like build with function names
(`BuildWeb.BuildDevReleaseLike` → `Build/WebDev`). In the shared tab every synchronous WebGL call (a shader's compile status,
`getExtension`, `getParameter`, a full command buffer) took ~1 s, quantised to the second — a page compiling one shader per
50 ms measured 950 ms per compile there and 1 ms in a fresh Chrome — and Unity's start makes ~250 of them: one 146 s task with
no CPU in use. The morning's build froze as long in the same tab; in the own Chrome both start in ~15 s (Lillehammer).

What the game did add to every upload on WebGL 2 (no `Graphics.CopyTexture`) was the whole texture array. The slice copy
uses its own shader: Unity's default blit material gave visibly wrong terrain (snow fields as rock, lake water through the
ground on Sognefjellet; checked by screenshots against the published build at the same link and time).

```mermaid
flowchart LR
  T[tile heights / mask / splat<br/>NativeArray] --> S[staging Texture2D<br/>one slice, point-sampled]
  S -->|CopyTexture supported<br/>WebGPU, desktop| A[Texture2DArray slice]
  S -->|WebGL 2: TileAtlas.BlitSlices| R[RenderTexture array slice<br/>Graphics.Blit with Hidden/Rally/SliceCopy<br/>texel fetch, full precision]
  T -.->|before 2026-12-09 on WebGL 2| X[Texture2DArray.Apply<br/>re-sends all 96 slices: 25 MB]
```

Measured in the own headless Chrome, warm cache, night, 1600×900, GTX 1060 (shared with other GPU users):

| Start (stage load → start buffer met) | published 7968880 | this build |
|---|---|---|
| Lillehammer `?drive=61.1153,10.4663` | 13.2 / 11.8 s | 11.0 / 9.7 s |
| Oslo, Karl Johans gate `?drive=59.9141,10.7378` | 42.9 / 43.4 s | 34.3 / 34.0 s |

Road lookups keyed by packed grid cells (`(x << 32) ^ z`, node keys in cm) hashed with `long.GetHashCode` (x XOR z), so
neighbouring cells collided in rows (64 × 64 cells of 48 m: 216 hashes; 128 × 128 of 8 m: 412). Every
`Dictionary<long,…>` / `HashSet<long>` of Roads, World, Track and the NVDB indexes now takes `LongKeys.Comparer` (Fibonacci
hash; enumeration order does not depend on the hash, so results are the same). Over a 60 s bench in Oslo the scripts'
`Update` went from 18.1 s to 15.1 s, the splat's tree budget (`RoadGraph.AnyNear`) from 1.25 s to 0.25 s. Frames there are
GPU-bound (main thread ~77 % idle, GPU ~97 %).

`?probe` (with `&bench`: a 60 s summary and section totals) logs each frame over 33 ms with its FrameProbe sections and the
player-loop phases from `ProbeLoop` (`.loop.Update`, `.loop.PostLateUpdate` …); "other" is time outside them.

### Unity timers on the player's own device (2026-12-28)

```mermaid
flowchart LR
  L[ProbeLoop<br/>markers in Unity's player loop] --> P[FrameProbe.Start / Stop<br/>sections in the game's code]
  P --> T[FrameTimes<br/>own time per section, no allocation]
  L --> T
  L --> G[GpuTimer + timer.jslib<br/>EXT_disjoint_timer_query_webgl2, 1 picture in 4]
  T --> C[GameController.Timings<br/>LOG lines, debug text]
  G --> C
```

Always on in the game (`FrameTimes.On`, set in `Boot`). `FrameProbe`'s sections feed `FrameTimes`, which sums each section's own time: a section that ends takes the ones that
ran inside it off its own. `Into` says which sum a picture goes to: ten seconds of driving, or a step of the start (`loadWait` in `LoadWorld` names the steps). `ProbeLoop`
marks the whole loop, its phases and the named steps (own scripts, loading tasks, late update, collisions, drawing). Time outside the loop is called just that; only the
browser's timer extension is called the graphics chip. `CostLine` in the debug text gives the timers' own cost, measured on the device at the start. New sections need plain
words in `FrameTimes` (a test checks it). `?probe` still logs every frame over 33 ms with its raw sections.

### Unity frame time: work only when its input changed, bounded steps (2026-11-30)

Measured with the stream survey (`PreviewShots -previewStream`, editor, release code, CPU carve as WebGL 2). `FrameProbe`
now also times every call in `TileWorld.Update` (`.w.points`, `.w.sched`, `.w.dequeue`, `.w.tables`, `.w.wake`, `.w.treecol`,
`.w.fades`, `.w.tunnel`, `.w.clipmap`), the lights and signals under `signs.update` (`.lights`, `.tsignals`), the finish gate
(`.m.gate`) and the sign atlas upload (`.signs.upload`); a frame keeps up to 64 sections.

What runs per frame now does work only when its input changed:

| Per frame | Depends on | Now |
|---|---|---|
| Water wake (`WaterWake.Update`) | foam on the water | idle (window moved only) once the foam has decayed below 1e-4 |
| Road points for the fine tiles (`TileWorld.GatherRoadPoints`) | the led point's 48 m road-index cell, `IRoadQuery.Version` | gathered again only when one changes |
| Fine tiles near those points (`TileScheduler.UpdateFine`) | the points (stamp) | kept; only their distance to the car each frame |
| Sign post feet against the ground (`SignLayer.Reseat`) | the ground under them | checked only where `TileWorld.GroundChanged` says (carve done, heights set, fine tile faded in or dropped) |
| A coarse overlay waiting for a road region or its ground | the answer | yields `WaitingForData`: not stepped again that frame |

Queries are indexed by what they ask, keeping the old scan order inside the smaller set (the same first hit, nearest and
tie-break), each with an EditMode test against the full scan:

- `RoadGraph`: deck and tunnel segments also in their own buckets (every `HeightAt` asks both); junction triangles in 8 m
  cells instead of 48 m buckets; `AnyNear` (the splat's tree budget) stops at the first segment. Since 2026-12-17 (phone
  memory) segments are structs in 4 096-slot chunks, the buckets hold int handles, and each tile's junction triangles and kerbs
  are one compact index (sorted cells, offsets, int entries) scanned in the order the tiles were set, so ties go as before.
- `CpuCarver`: a band's segments in 16-column bins (`CarveJob.BinStart`), so a cell tests a few dozen, not all of its rows'.
- `LandcoverSplat.Rasterize`: a polygon a row at a time (sorted edge crossings), not a point-in-ring test per cell.
- `SignPlacement`: post points and speed-limit ends in small grids instead of comparing each with every earlier one.

Steps that were "one item" are cut so a frame does at most a budget and one piece:

```mermaid
flowchart LR
  A[SignAtlas.Pump] -->|8 pixel rows per band, painter clipped<br/>SignCanvas.ClipRows: same pixels| A2[face stored in its cell]
  A2 -->|queue empty| U[one dirty page uploaded per frame]
  M[SignLayer] -->|posts in 256 m cells, chunks of ≤128| C[one mesh per chunk<br/>32 posts a step]
  G[TileWorld.GroundChanged box] --> R[Reseat: feet in the box,<br/>24 ground queries a frame] -->|a foot off by > 5 cm| C
```

- Sign faces are painted in bands of 8 rows (`SignAtlas.BandRows`); every shape walks and decides the same blocks, so a banded
  face is pixel-identical to a one-pass one. Pages are uploaded one per frame (`SignAtlas.Settled` holds mesh builds until
  every face is painted and uploaded), and a new page is filled in place.
- A tile's sign posts are drawn in chunks of up to 128 neighbouring posts (`SignLayer.ChunkPosts`), each its own mesh; a
  ground change rebuilds only the chunk whose foot moved.

### Unity traffic signals (2026-11-23)

NVDB registers signal plants (89 Signalanlegg: junction, pedestrian crossing, tunnel …), their poles (90 Signalpunkt) and
heads (91 Signalhode: main 3-light, arrows, pedestrian, red stop-flash, amber flash, lane signals), but no timing and almost
never a facing. `NvdbSource.FetchSignals` asks for the three types per tile (60 m margin; own overlay lane "NVDB traffic
signals", NVDB pause, GeoCache) and joins heads → points → plants by their relations. `SignalPlacement` keeps a plant whose
centre is in the tile: poles where NVDB has them, moved straight out when they land on a road's flat band; vehicle heads face
the traffic approaching the plant's centre on the pole's nearest road (or keeping right past it at a crossing); conflict
groups by approach axis (two widest gaps between the axes); the pieces NVDB splits one junction into (plants without points,
points without a plant, one plant per pole) within 30 m run as one controller (2026-12-12); a controller without any
registered points gets a pole on the right of each road arm found round its centre. `SignalCycle` runs every controller from
a deterministic offset (50 s: red+amber 1.5 s, green 18 s,
amber 3 s, red; the other group half a cycle later); tunnel / level-crossing plants stay dark (red flash only when switched
on). `GameController.CheckRedLights` feeds the car's frame step to `RedLightWatch`.

```mermaid
flowchart LR
  N[NVDB 89 · 90 · 91<br/>per tile + 60 m] -->|BuildSignals| SS[SignalSet<br/>plants · points · heads]
  SS --> P[SignalPlacement<br/>seat beside the road · facing · groups ·<br/>stop lines · poles made up without points]
  R[IRoadQuery ground roads] --> P
  P --> L[SignalLayer per tile<br/>body mesh + lamp mesh, colliders]
  C[SignalCycle<br/>offset per plant, 2 groups] --> L
  C --> W[RedLightWatch<br/>crossed a stop line on red ≥ 1 m/s,<br/>0.5 s grace, 8 s per plant]
  L -->|PlantsNear 80 m| W
  W -->|violation| F[GameFlow.OnRedLight +10 s<br/>HUD message + red flash]
```

### Unity roadworks (2026-12-25)

```mermaid
flowchart LR
  T[coarse tile: roads + signals in] --> Q{RoadworksRules<br/>tile · week · month}
  Q -->|has a site| PL[RoadworksPlanner<br/>candidates in seeded order<br/>width · junctions · grade · sight · lights]
  PL --> S[RoadworksSite<br/>axis · free lane · line round · limit]
  S --> SG[RoadworksSigns → SignLayer]
  S --> LT[2 TrafficPlants, SignalTiming.Shuttle<br/>→ SignalLayer]
  S --> V[RoadworksView<br/>meshes · solids · loose boards and cones]
  S --> C[RoadworksCrew → RoadPerson, PersonView]
  LT --> RL[RedLightWatch +10 s:<br/>player and AI drivers]
  LT --> TS[TrafficSim: stop, take turns]
  S --> TS
  S --> G[LEARNER kerb · arrow · PathBuffer.Narrow ·<br/>pace note · HUD limit · TO ROAD]
  RC[room: host's clock] --> LT
```

### Unity speed cameras, fines and the webcam glimpse (2026-11-23)

NVDB registers every speed camera box (162 ATK-punkt) with the direction it measures and the average-speed sections (823
Streknings-ATK). `SpeedCameraSystem` (Gameplay) follows the live coarse tiles on its own lane (NVDB pause, GeoCache, never
holding up the roads or the start), places each box once the tile's roads are drawn, and checks the car's frame step
against the gates while racing. The fine is pure data (`SpeedFines`: FOR-1990-06-29-492 § 1 nr. 1 as in force from
15.02.2026, the measuring deduction, prikker); there is no time penalty. GameController.cs only calls the hooks in
`GameController.SpeedCameras.cs`; the HUD part is built in code on the HUD's root (`SpeedCameraHud`, no shared UXML).

```mermaid
flowchart LR
  N[NVDB 162 · 823<br/>per coarse tile] --> NS[NvdbSpeedCameras<br/>parse · metering: baked rally:travel,<br/>else lookup vegnett/veg]
  NS --> SET[SpeedCameraSet<br/>boxes · sections]
  R[IRoadQuery drawn roads] --> P[SpeedCameraPlacement<br/>gate · direction · pole on the right]
  SET --> P
  P --> L[SpeedCameraLayer<br/>box + strobe, pole colliders]
  P --> SYS[SpeedCameraSystem.Check<br/>gate crossed in its direction ·<br/>section average]
  LIM[NVDB 105 limit<br/>tile signs data] --> SYS
  SYS --> F[SpeedFines<br/>deduction · 2026 rates · prikker ·<br/>anmeldt beyond the table]
  F --> T[ticket: flash · HUD · running total ·<br/>list at the finish]
  T --> W[WebcamList DATEX WFS<br/>nearest webcam ≤ 50 km]
  W -->|web build| IMG[HTML img overlay<br/>webcam.jslib]
  W -->|editor| TEX[texture in SpeedCameraHud]
```

### Unity road verges (2026-11-22)

```mermaid
flowchart LR
  BIO[Geo/Bioclimate<br/>1 km zone + section grid] --> RULES
  ROADS[IRoadQuery segments<br/>ground · decks · tunnels] --> B[VergeBuilder<br/>UTM lattice per 64 m cell:<br/>metres past the shoulder edge]
  TW[TileWorld: cover · carved ground ·<br/>trees · houses] --> B
  SL[SignLayer · LightLayer posts] --> B
  B --> RULES[VergeRules<br/>bands · region palette · land cover]
  RULES --> M[VergeMesh<br/>crossed cards, root in UV1]
  M --> L[VergeLayer<br/>one renderer per cell: herbs ≤ 130 m, bushes ≤ 260 m,<br/>WorkBudget, Invalidate]
  L --> SH[Rally/Verge shader<br/>ground lookup · wind · rank fade]
  L -->|_VergeFlowers, _VergeShare| T[TerrainClipmap far verge tint]
```

The vertex shader looks up the drawn ground at each plant's root (`TerrainGround.hlsl`), so the meshes hold no heights and
survive re-carves; WebGL 2 needs nothing beyond what the clipmap already uses.

### Nature sites (2026-12-24, `World/Nature`)

```mermaid
flowchart LR
  OSM[OSM river lines] --> B[bake/bake_nature.py]
  K[Kartverket DTM 10 / 2 m] --> B
  B --> F[NatureSites.Data.g.cs<br/>15 falls, 27 arms]
  B --> G[Resources/Nature/Ground.bytes<br/>8 squares]
  G --> T[TileWorld: coarse heights]
  F & G --> L[NatureLayer]
  D[date, weather: FallFlow, Tide] --> L
  L --> R1[Rally/Fall: water, ice, mist, whirls]
  L --> R2[Rally/Cliff: rock]
  L --> R3[Rally/Sights: lookouts + pooled colliders]
  L -->|spray| W[wet road, drops]
  L -->|roar| A[CarAudio]
  V[NatureSites.Views] --> C[GameController.View: VIEW button, I]
```

Details: `unity/README-world.md` "Nature sites".

### Unity near scenery: shores, boulders, reeds, fences, power lines (2026-12-12)

```mermaid
flowchart LR
  VW[TileVergeWorld<br/>roads · carved ground · cover ·<br/>trunks · posts · houses] --> SW[TileSceneryWorld]
  WA[TileWorld.WaterAround<br/>lake outlines + levels] --> SW
  FA[TileWorld.FeaturesAt<br/>fields · fences · power lines] --> SW
  SW --> B[SceneryBuilder<br/>one 128 m cell]
  R[SceneryRules<br/>shore weights · boulder chance ·<br/>reeds · fence share · sag] --> B
  B --> M[SceneryMesh<br/>shore patch · props · wires]
  B --> VM[VergeMesh<br/>reed cards]
  FA --> PL[PowerLines<br/>per coarse tile ≤ 2.6 km]
  PL --> M
  M --> L[SceneryLayer<br/>cells ≤ 300 m, WorkBudget, Invalidate]
  VM --> L
  L --> SH[Rally/Shore · Rally/Props · Rally/Wire · Rally/Verge<br/>ground lookup at each root, rank fade, season snow]
```

Like the verges, the meshes hold no ground heights: each vertex carries its root and the shaders read the drawn ground
(`TerrainGround.hlsl`). The shore patch blends over the terrain before the water (Transparent−60), so the terrain shader is
unchanged. Fences come from field borders near roads and, after a re-bake, from `barrier=fence` in bundle layer `osmp`.
Outdoor sports areas (2026-12-17, `World/Sports`): `SportsLayer` draws the pitches, tracks, rinks and stadiums of bundle layer `osms`
(`Features.Sports`) within 900 m of the camera, one grid patch per area on the drawn ground (Rally/Sports; roads and smaller areas cut
out with Clipper2) and one Rally/Props mesh of boards, floodlight masts and a stand; ice in winter from `_SnowSeason`. GPU copies only.

### Unity OSM sights: turbines, masts, towers, lighthouses, dams, waterfalls, bus stops, viewpoints (2026-12-14)

```mermaid
flowchart LR
  PBF[Geofabrik .osm.pbf<br/>nodes via ogr2ogr] --> BP[bake/bake_poi.py<br/>rally:kind + few tags]
  GP[norway.gpkg<br/>lines · multipolygons] --> BP
  BP --> PC[bundle group poi<br/>layer osmf, 8 km cells]
  PC --> BS[BundleSource.SightObjects]
  BS --> OS[OverpassSource.FetchFeatures<br/>Features.Sights · SightParse]
  OS --> LS[LandcoverSplat.RasterizeSights<br/>cliff → rock band · lookout: no trees,<br/>gravel core]
  OS --> SL[SightLayer<br/>coarse tiles ≤ 7 km tall, ≤ 1.5 km all]
  R[SightRules<br/>heights · aviation lights · duplicates ·<br/>beside the road, clear of shoulders] --> SL
  SL --> SM[SightMesh / WaterfallMesh<br/>one mesh each a tile]
  SM --> SH[Rally/Sights: rotors turn, red lights blink after dark<br/>Rally/Waterfall: streaks + mist<br/>Rally/SightGlow: light sprites ≥ a few px]
  SL --> PP[PropColliderPool<br/>signs: capsules · shelters: boxes ≤ 35 m of the car]
```

Shops and petrol stations (2026-12-21) follow the same path in a group of their own (`shop`):

```mermaid
flowchart LR
  PBF[Geofabrik .osm.pbf<br/>points + multipolygons via ogr2ogr] --> BSH[bake/bake_shops.py<br/>fuel · charging · shop, few tags]
  BSH --> SC[bundle group shop<br/>layer shop, 8 km cells]
  SC --> BO[BundleSource.ShopObjects]
  BO --> FS[OverpassSource.FetchFeatures<br/>Features.Shops · ShopParse]
  FS --> TB[ShopParse.TagBuildings<br/>rally:shops on the building a shop is in]
  TB --> BU[Buildings: FacadeUse.ShopFront<br/>BuildingSet.ShopSigns on the wall facing the road]
  FS --> SLY[ShopLayer ≤ 600 m × RadiusScale<br/>stations: canopy, islands, pylon · chargers]
  BU --> SLY
  SR[ShopRules<br/>clear of roads and houses · one station per 40 m ·<br/>mapped canopy first · sign budget] --> SLY
  SLY --> AT[SignAtlas faces<br/>names as plain text] --> SHD[Rally/Sign<br/>alpha 0.75: lit after dark]
  SLY --> PCP[PropColliderPool<br/>pumps, posts, pylons, chargers ≤ 35 m]
```

The sights are a bundle group of their own (`poi`), so the `osm` cells and their cached copies are untouched and a bundle without
the group simply has no sights. Unlike the near scenery the meshes carry absolute heights (the ground is read on the CPU when a tile
is built): tall things must stand beyond the reach of the drawn-ground lookup. Bus-stop signs and shelters and the brown signs are
placed beyond the drawn shoulder edge and checked against every road (`SightStats.CountOnRoads`); dams leave a road on the crest
open; a structure inside a mapped building at least half its height is left to the houses (its light kept), a low base building
(Tryvannstårnet's offices) does not hide the tower. Red aviation lights also get a third mesh per tile, four vertices a light, that
Rally/SightGlow opens on screen to a Gaussian of at least ~1.6 px sigma after dark, so they read at several km (one additive draw a
tile; collapsed by day). Bus-stop and brown sign posts (capsules) and shelters (boxes) within 35 m of the car take colliders from the
shared `PropColliderPool` (layer Props, as sign posts and light masts), refreshed every 0.2 s nearest first; the shelter box is checked
clear of every road shoulder end to end (2026-12-15). One bus-stop sign a stop side (2026-12-18): a stop leaves its sign to an
NVDB 512 post within 25 m on its side, stop nodes on one side within 12 m share one sign (the shelter at the `shelter=yes` node), and
the layer rebuilds the near tiles' sights when NVDB 512 signs are placed next to them (`SightLayer.Invalidate`).

### Unity wind (2026-12-23, `tasks/plan_20261223_wind_and_trout.md`)

One wind for everything that moves with it; details in unity/README-world.md, "Gust wind" and "Wind on the water".

```mermaid
flowchart LR
  MET[MET forecast wind] --> A
  M["Core/WindModel<br/>place, height, coast, hour, date, sky"] --> A
  C["WIND: AUTO / CALM / BREEZE / STRONG<br/>setting, &wind=, room sky wi"] --> A
  A[SkyAndTime.Weather: mean wind] --> V["GameController.Vegetation<br/>× lulls over minutes, drift added up"]
  A --> O[clouds, rain, ground fog, boats, ships, runways]
  V --> G["_RallyWind, _RallyWindDrift<br/>Foliage.hlsl RallyGust: gusts of 64 m and 16 m"]
  G --> T[Rally/Tree, Rally/Verge, Rally/Flagpole]
  G --> W["Rally/Water: × lake size × lee<br/>mirror, cat's paws, waves, whitecaps"]
  R[World/WaterRipples 128² texture] --> W
```

### Unity sea mammals (2026-12-23, `tasks/plan_20261223_sea_mammals_and_names.md`)

```mermaid
flowchart LR
  C[scene clock, 10 min slots] --> V["SeaMammalRules.Visit<br/>1 km cell, species, month, region"]
  F[FarTerrain heights] --> W{"SeaMammalLayer.Clear<br/>open sea, off the shore"}
  L[ferry lines, harbours] --> W
  V --> W --> G[groups of the slot]
  T["loaded tiles, bridge decks, boats"] -->|hide| G
  T -->|low rock| H[seals on skerries]
  G --> P["SeaMammalRules.Pose<br/>roll, fluke, breach, head, blow"]
  P --> D["Rally/Boats material, instanced"]
  H --> D
  D -->|IAnimalNames.Offer| N[name on a click]
```

### Unity names of animals on a click (2026-12-23, `tasks/plan_20261223_sea_mammals_and_names.md`)

```mermaid
flowchart LR
  P[mouse or finger press] --> C["Core/ClickTap<br/>short, still, not on a control"]
  C -->|click| K[Core/AnimalPick]
  B[BirdLayer] -->|IAnimalNames.Offer| K
  T[TroutLayer] -->|Offer| K
  A[Actors/AnimalNames] -->|Offer| K
  S[SeaMammalLayer] -->|Offer| K
  K -->|best score in sight| L["HudController.ShowAnimal<br/>4 s, follows the animal"]
  K -->|a bird: species, sex| G[GameController.BirdBook]
  W["WildlifeAreas · PlaceNames"] -->|place in words| G
  G --> BB["BirdBook<br/>See · Tick · Delete · Rows"] <-->|JSON, v 1| LS[(localStorage rally.birds)]
  BB --> V["UI/BirdListView<br/>MY BIRDS popup"]
  L -->|click on a bird's label| V
  V -->|SHOW ON MAP| RM[route screen, pin]
  V -->|DRIVE THERE| FD[free drive, nearest road]
```

MY BIRDS (2026-12-25): `BirdBook` is pure and owns the list (merging, the cap, the rows, the save); the controller part does the storage and the popup's events, on clicks only. Nothing
of it enters `Net/`.

### Unity birds: crows, pigeons, sparrows, tits, gulls, eagles, kestrels, summer passerines and ducks (2026-12-17)

Scenery only (`Runtime/World/Birds`, `tasks/plan_20261217_birds.md`), apart from the road actors (`Runtime/Actors`): no
colliders, no GameObjects, no penalty.

```mermaid
flowchart LR
  TW[TileWorld: houses per tile · cover class + crown · DTM · lakes · TreeIndex · roads] --> BW[TileBirdWorld<br/>houses binned per 128 m cell<br/>sea: tile DTM, beyond it the bioclimate grid]
  BW --> SITE[BirdSite per 128 m cell<br/>2 km cells for eagles]
  SITE --> R["BirdRules: habitat → rates per species,<br/>season, Poisson, RallyRandom of cell and day, forked per species<br/>eagles per cell and 30 min slot"]
  R --> L[BirdLayer: place groups — ground clear of houses and water,<br/>tits in real trees, ducks and gulls on open water, flocks looping,<br/>kestrels hovering, eagles soaring<br/>take-off from the car, crows hop off the road]
  GC[GameController.Birds: date, sun, weather, NEAR, car] --> L
  L --> D["RenderMeshInstanced per species × wing pose<br/>BirdMesh · Rally/Boats shader · ≤ 160 birds, NEAR 70"]
```

The plan of a cell depends on the cell, the scene's date and the rates only, so a friends room sees the same birds; the time of
day and the weather only decide which planned groups are about (`BirdRules.Out`). Guards: `BirdTests`, `-previewBirds`.

#### Farms: pastures, spring work, harvest (2026-12-25)

`tasks/plan_20261225_farm_life.md`, `Runtime/World/Farm`, `Runtime/Actors/Livestock*`. Nothing is sent in a room: the map gives the farms, the clock the rest.

```mermaid
flowchart LR
  F[OSM areas, buildings with register codes,<br/>ways, waterways, power lines] --> P
  C[coarse tile: land cover, forest, heights] --> P[FarmPlanner<br/>8 m mask, once a tile, 1 ms a frame]
  P --> PD[Paddock: 4 corners, gate, herd size]
  P --> FF[FarmField: 48 rows with two ends]
  FF --> FY["FieldYear(field, crop, year, place)<br/>jobs by snow, height, latitude"]
  CL[scene clock, rain, sun] --> FY --> FP["FieldPath(seconds driven)<br/>place, heading, tool"]
  FP --> G["Field.shader / Crop.shader<br/>one shared grid, uniforms a field"]
  FP --> M[machines, bales, gulls: RenderMeshInstanced]
  PD --> FE[fence mesh, Rally/Props and Rally/Wire]
  PD --> H["HerdMotion(clock)"] --> LV[LivestockLayer: pooled skinned views, 18 / phone 8]
  LV --> N[names on a click]
  M & LV --> S[PropColliderPool boxes near the car]
```

#### Protected areas: more birds and wildlife, species by place and season (2026-12-21)

`tasks/plan_20261221_reserve_wildlife.md`. Miljødirektoratet's Naturvernområder are baked by `bake/bake_wildlife.py` into the
wildlife bundle file as a layer `protected` (tag = class: S seabird reserve, W wetland / bird sanctuary, N national park,
F forest reserve, R other nature reserve, L landscape protection area; one piece list per area, higher classes first, so a
lookup's first hit wins). Two more layers, `places` (towns, villages, cities) and `districts` (city districts, suburbs), from
OSM place areas and nodes (class radius cut by Voronoi). Each piece's name is in the header, read by `GameController.PieceNames`
into `WildlifeMap.SetPieceNames`; `GameController.CheckEntries` looks up the three names once a second and `Actors/EntryNames`
(an `EntryWatch` per layer: once per entry, 100 m to settle, no repeat within 1 km) puts each new one on the status line for 4 s,
road tunnel (2026-12-23, `Geo/TubeTags`; no metres to settle), town, district, reserve in that order. The pure factors live
in `Rally.Core.NatureReserve` so both the birds (Rally.World, which cannot see Rally.Actors) and the road animals use them.

```mermaid
flowchart LR
  V[Naturbase vern<br/>ArcGIS REST, 2 pages] --> B[bake_wildlife.py<br/>layer protected, tag S W N F R L]
  B --> F[data/wildlife/areas.gtwa]
  F --> M[WildlifeMap → WildlifeAreas.Reserve lat, lon]
  M -->|BirdLayer.ReserveAt| BS[BirdSite.Reserve<br/>128 m cells, 2 km eagle cells]
  M -->|WildSiteOf| WS[WildSite.Reserve<br/>route samples every 25 m]
  BS --> NR["NatureReserve.Factor(class, guild)<br/>town birds ×1 · water up to ×5 · forest ×3 · raptors ×1.5–3"]
  WS --> NR2["NatureReserve.Factor(class, Mammal)<br/>×1.3–2 reindeer, bears, wolves<br/>+ reserve moose stream"]
  NR --> PC[BirdRules.PlanCell / PlanEagle]
  NR2 --> WP[WildlifeRules.Plan]
```

New birds (11 values appended to `BirdSpecies`, so the existing species' seeded streams do not move): greylag goose, whooper
swan, grey heron, oystercatcher, great cormorant, common crane, black grouse, capercaillie, willow ptarmigan (brown and white
as two values), golden plover — each with its season (`InSeason`, migration windows), habitat rate, hours (`Activity`: grouse,
cranes, herons busiest in twilight), group size (migrating flocks, leks) and mode (V flocks for geese and cranes on the move,
herons and oystercatchers placed within 12 m of water, swans and geese also on fresh water). Models get necks and long legs in
`BirdMesh` (still ≤ 200 vertices). Red and roe deer are road actors (`ActorKind.RedDeer`, `RoeDeer` appended; `DeerMesh`,
`AnimalRig`, `AnimalGait` styles from the 2026-12-17 mammals clone), planned in `WildlifeRules` with `WildlifeAreas.RedDeerShare` /
`RoeDeerShare`, 80 % `ActorMove.Graze` beside the road. Sheep, lynx and red foxes (2026-12-23, `ActorKind` 7–9: `SheepMesh`, `LynxMesh`, `FoxMesh`) use the same path, with `ActorMove.Rest` (lying on the road), `ActorSpec.Shy` (turning back), `WildlifeRules.InSight` and `GameController.OpenGround`; `GameController.LimitAnimals` sets `ActorManager.MaxLive` (32 / 16 on the phone budget × `QualityLadder.AnimalShare`) and `AnimalView.Lite`. Since 2026-12-23 all mammals are built by `AnimalLooks` (seasonal coat, antlers by month, three levels of detail) from `AnimalMesh`'s filleted tubes, with the head on its own bone (`AnimalRig.Head`) and feet that do not slide (`AnimalGait`). Budget: the reserve raises the plans, the draw cap (160 / NEAR 70) stays; `BirdLayer.Density`
stays the one multiplier for the quality ladder. Guards: `ReserveWildlifeTests`, `BirdTests`.

#### The seasons' birds (2026-12-23)

`tasks/plan_20261223_seasonal_birds.md`. Sixteen species appended (raven, bullfinch, waxwing, snow bunting, long-tailed duck, goldeneye,
arctic tern, puffin, kittiwake, starling, lapwing, curlew, redwing, swift, black-throated diver, pink-footed goose), and arrival and departure
by latitude and height instead of by month.

```mermaid
flowchart LR
  S[BirdSite: lat, lon, height, sea, houses, cover] --> SE["Season(species, site, date) 0–1<br/>Stays: arrival / departure ramps, days per degree and per 100 m"]
  S --> RA["Rate: groups per km² by habitat<br/>bird cliffs, Jæren, Trondheimsfjord by position"]
  SE --> PC[PlanCell: Poisson, own stream per species]
  RA --> PC
  PC --> PL["BirdLayer.Place<br/>off roads and decks · broadleaf trees for waxwings<br/>ClearLoop: over ground, decks, roofs; terns and puffins over open water"]
  PL --> DR["Draw: ModelOf (females, eclipse, summer dress) · Cloud flight<br/>cap 160 / 70 · BirdModels, at most 64 meshes kept"]
```

Rates and dates: unity/README-world.md, "The seasons' birds". Guards: `BirdTests` (seasons by place, the older species' plans unchanged to the bit
in June and January, groups per km² near the older total, off roads, clear of roofs), `-previewBirds`.

The 25 common birds (2026-12-23, evening; `tasks/plan_20261223_common_birds.md`) add no groups: `PlanCell` plans the older species (`HostRate`) and `KinFor` turns a seeded share of
their groups into the birds that live beside them (`Kinship`, `Share`), so totals, places and the older birds' streams stay. `Rate` = the host's rate less what it gives, plus what a bird takes.
The 33 typical birds and the 51 after them (`tasks/plan_20261223_more_birds.md`; 150 species) join the same way. The six birds of prey of 2026-12-24 (156 species) and the older hawks, buzzards and falcons are planned by themselves. `BirdNames` has the Norwegian and English name of each. `BirdLayer.MeshOf` builds a model when it
is first drawn, at most about 0.7 ms a frame, and keeps 64.

### Unity road look: snow poles, snowbanks, winter and wet asphalt (2026-12-12)

```mermaid
flowchart LR
  BR[GameController.BuildRibbon<br/>tile's RoadPolylines] --> RW[Roads/RoadsideWinter<br/>Poles: 25 m lattice on the way's S · Banks: stations]
  RW --> L[Roads/RoadsideWinterLayer<br/>per tile: pole feet + bank stations]
  L -->|near the car, in season, WorkBudget| M[pole / bank meshes<br/>children of the ribbon · Rally/Roadside]
  UW[GameController.RoadsideWinter<br/>date, place, weather once a second] -->|SetSeason| L
  UW -->|_RoadWinter · _RoadWeather| RS[Rally/Road<br/>packed snow, ice, wet, slush]
  UW --> RSD[Rally/Roadside<br/>bank height = cover × fresh snow]
  SS[_SnowSeason] --> RS
  SS --> RSD
```

Pole feet and bank stations are derived from the ribbon's runs (seeded by the OSM way and its S, owned by the tile the foot
lies in); the meshes are made only near the car and dropped out of range or season. Nothing is solid: the car's ground and the
carve do not change. `RoadMarkings.UnmarkedBit` (64) leaves residential and service streets without centre and edge lines.

### Unity bridges (2026-11-20)

```mermaid
flowchart LR
  OSM[Overpass ways + water] --> P[WaterProbe<br/>OSM lakes/rivers · DTM sea · built tiles]
  OSM --> G[RoadGraph.SetTile]
  P --> G
  G -->|bridge=* or wet core ≥ 6 m| S[spans + piers<br/>Bridges.WetCore / MarkSpans]
  S --> PR[BridgeRaw → grade → junctions → ApplyProfile<br/>bank to bank, arch, clearance lift]
  PR --> SEG[segments: Bridge flag]
  SEG --> C[CollectCarveSegments<br/>DeckOnly: wins cells, only cuts what stands above the deck]
  SEG --> N[Nearest Any / Ground / Deck]
  PR --> M[BridgeMesh: slab · kerbs · rails · piers<br/>+ rail/pier MeshCollider]
  BT[BridgeTable<br/>360 large bridges: kind, spans, surveyed heights<br/>bake/gen_bridges.py from NVDB 60 and OSM] -->|Crown: the road's real curve| PR
  BT --> BS[BridgeShapes: towers · cables · arches · trusses<br/>on the drawn deck, else on the table]
  BS --> BL[BridgeShapeLayer<br/>far shape to 9 km, full within 1.8 km, colliders near the car]
  N --> TW[TileWorld HeightAt / WaterAt / SurfaceAt<br/>deck if ReferenceY ≥ deck − 1 m]
  CAR[CarController sets ReferenceY] --> TW
```

### Unity dual carriageways and central barriers (2026-12-15, `tasks/plan_20261215_median.md`)

OSM draws a dual carriageway as two one-way ways. `RoadNetwork.Pairs` finds pairs (same `ref`, else name; same class; no ramps;
opposite traffic; centre lines ≤ 30 m apart) and, in the second network fit, pulls each paired sample to the pair's mean height,
keeping at most 2 % across the lanes plus 1:4 across the median ground. Junction ties lean on these paired heights. Decks and
tunnels keep their own profiles. `MedianBarrier` draws the central barrier as a mesh plus a collider on layer Buildings.

```mermaid
flowchart LR
  NV[bundle nvdb/ layer nvdb5<br/>NVDB 5 Rekkverk, Midtdeler only] --> NS[NvdbSource.FetchSurfaces<br/>RoadSurfaceLine.Rail + RailsKnown]
  NS --> RG[RoadGraph.SetTile<br/>SurfacesFor key]
  RN[RoadNetwork fit<br/>PairCandidates → PairedHeights] --> RG
  RG --> MB{MedianBarrier.Build}
  MB -->|tile has barrier data| FD[FromData: midway between paired carriageways,<br/>or on the centre line of a two-way 2+1 road; steel / concrete]
  MB -->|no data in the bundle| DR[Lines: default steel rail on paired<br/>motorway / motorroad=yes]
  FD --> GO[GameController.Median: mesh + collider]
  DR --> GO
```

Both placements keep 0.4 m clear of each paved edge on paired carriageways. Both break where another road comes near (crossovers,
junctions) and leave out decks and tubes. The bundle's NVDB 5 is the central barriers only (`egenskap=1248=11789`); it is never
asked from the live API.

### Unity road types: pedestrian / bus streets, car parks, tram rails (2026-12-11, `tasks/road_types_20261211.md`)

```mermaid
flowchart LR
  B[bundle roads/ layer roads<br/>+ roadx if the manifest lists it] --> P[OverpassSource.Parse]
  O[Overpass BuildRoads v3<br/>osmroads3: cache] --> P
  P -->|highway incl. pedestrian, busway| W[RoadGraphData.Ways → RoadNetwork / RoadGraph<br/>graded, junction pieces, unions<br/>IsBarred: never a stage]
  P -->|railway=tram| R[RoadGraphData.Rails]
  P -->|amenity=parking, highway area| A[RoadGraphData.Areas]
  W --> RB[RibbonMesh.BuildSteps<br/>style bits: PlainBit 16, SettsBit 32 → Rally/Road]
  A --> BA[RibbonMesh.BudgetAreas in GameController.BuildRibbon<br/>over 40 a tile: those touching a street + largest, none under 150 m²]
  BA --> RB
  RB -->|RibbonMesh.Areas: outline − carriageways,<br/>heights from the roads' surface → smoothed ground| JP[JunctionPatch: car's ground + kerb carve lines]
  JP --> TW[TileWorld.HeightAt / carve / tree mask]
  R --> RM[RailMesh: rails 3 cm over RailMesh.SurfaceY<br/>flush on any paved polygon, sleepers only on a bed<br/>child of the tile's ribbon]
  JP -.->|beds less DrivableUnder: the road wins (2026-12-17)| RB
  W -->|busway: own width, not NVDB's street width;<br/>TileWorld.CarRoadWins on a car carriageway| TW
```

### Unity tunnels and ways meeting at a node (2026-11-20; heights per region since 2026-11-27)

```mermaid
flowchart LR
  W[tile's ways] --> O[order: tubes last · class · longer first]
  O --> K{tunnel tag}
  K -->|yes| T[Tunnels.Profile<br/>straight portal to portal<br/>portal height from the ground outside<br/>subsea dip ≤ 8 %<br/>kinks as vertical curves (2026-12-10)]
  K -->|no / gallery| R[ground → EndGround → SmoothRoadHeights pinEnds<br/>bridges: BridgeRaw … ApplyProfile]
  T --> E[NetworkFit per road region: one height per shared node<br/>tubes and decks fixed (2026-11-27)]
  R --> E
  E --> SEG[segments: Tunnel / Bridge flags]
  SEG --> C[CollectCarveSegments<br/>TunnelOnly · DeckOnly: layer claims<br/>beat ground roads only within PassOver,<br/>a deck never has ground above it]
  SEG --> TM[TunnelMesh: tube · lamps · portals · galleries<br/>+ wall MeshCollider<br/>TubeRooms: overlapping tubes one room,<br/>mouth 12 m never ground-clipped (2026-12-12)]
  SEG --> H[TileWorld.UpdateTunnelHoles → _TunnelA/_TunnelB<br/>TerrainClipmap TunnelClip discards]
  SEG --> DT[DryTubes → _DryTubeA/_DryTubeB<br/>Water.shader discards water in a tube]
  SEG --> Q[TileWorld.TunnelAt / HeightAt<br/>floor while ReferenceY below the roof]
  Q --> CAR[CarController · CameraRig.KeepInTunnel]
  N[NVDB 67 tubes · 69 portals<br/>of the region's bundle answer] --> TT["Geo/TubeTags.Apply: tags on the tube ways<br/>rally:tunnel name|length · rally:tube width;roof · rally:mouth from;to (2026-12-23)"]
  TT -->|LaneSpec.Tube, TubeShape| SEG
  TT -->|RoadNetwork.PortalAt| T
  TT -->|TileWorld.TunnelWayAt → RoadGraph.TagOf → EntryNames| HUD[status line]
```

`TubeTags` is the only reader of NVDB's tube shapes and names; `RoadConstants.TunnelHalf / TunnelCrown / TunnelRoofAt` take the `TubeShape` beside the
carriageway's half width, so mesh, colliders, terrain holes, carve, camera and car agree. Details: unity/README-world.md "Tunnels as Statens vegvesen has them".

### Unity junctions from shared OSM nodes (2026-11-23; fillets, junction polygons and N302 markings: P2)
`RoadGraph` marks the shared nodes on each run; the ribbon builds a junction table from the runs alone (same in every
tile that draws near the node) and cuts side roads from it instead of from grading's `Covered` marks and grading order.

```mermaid
flowchart LR
  RG[RoadGraph.SetTileSteps<br/>RoadPolyline.Nodes, Kmh, Oneway,<br/>Roundabout, ShortSight] --> RJ[RoadJunctions.Find<br/>arms within 30 m, sorted keys]
  RJ --> K{through pair?<br/>same width, turn under 60°,<br/>ring first, step ≤ 0.3 m}
  K -- yes --> P[Priority]
  K -- no --> C[Crossing]
  K -- bridge, 7+ arms, step --> F[Fallback + reason]
  P --> PM[PlanMouth per side arm:<br/>MouthCorner fillets, cut, give-way code]
  C --> PC[PlanCrossing:<br/>ArmCorner fillets, cut per arm]
  PM --> MP[MouthPolygon / CrossPolygon:<br/>kerb, shoulder, skirt rings,<br/>inner ring, ear clip]
  PC --> MP
  PM --> MI[main road: tangent stations,<br/>shoulder gap, UV2 mouth + mode]
  PM -- cannot cut --> F
  PC -- cannot cut --> F
  F --> OM[old path: EndsOnOtherRoads,<br/>Mouths from Covered, MouthKeep]
  MI --> B[RibbonMesh.Build: strips with<br/>N302 codes in UV1, fold clamp]
  OM --> B
  MP --> E[EmitJunctions: polygons of the<br/>nodes the tile owns]
  B --> E
  E --> JS[LastJunctionSurfaces:<br/>JunctionPatch per node]
  JS --> GS[RoadGraph.SetJunctionSurfaces:<br/>48 m cells, kerb carve segments]
  GS --> TW[TileWorld.HeightAt / SurfaceAt<br/>via IJunctionSurfaces]
```
Overlaps and merges (2026-11-24): after the junctions are planned, `RibbonMesh.AssignLayers` orders every pair of runs whose drawn
carriageways overlap (by class, a side arm under a through road, then id; one level over the highest touched) and lists, per run, the
other runs' segments near enough for one of its shoulders to lie on their carriageway. UV3 = (layer, metres the shoulder lies inside another carriageway):
`Rally/Road` biases the depth per layer (positions unchanged, at most 7 levels) and drops the shoulder where that value is above 0. Side arms that merge (< 32°), run along the main road,
are in a cluster or cannot be cut cleanly get no cut and no polygon (`MergeMouth`): they run under the main road and the main road's
edge line takes the mouth's mode over their footprint (`JunctionKind.Merge`; `EdgeOnlyMode`: the shoulder stays), and a public side road
among them gets its give-way line on a quad written as a junction polygon (`GiveWayQuad`); only height steps and bridges/tunnels stay Fallback.

```mermaid
flowchart LR
  PJ[PlanJunctions] -->|cut cleanly| PM[mouth polygon + fillets]
  PJ -->|merge, cluster, no corner,<br/>ends in its cut, overlap| MM[MergeMouth: no cut,<br/>edge-line mouth node..nose]
  PJ -->|height step, bridge| FB[Fallback: old mouths]
  PM --> AL[AssignLayers: pairs of runs that overlap<br/>-> levels, Near lists]
  MM --> AL
  FB --> AL
  AL --> WS[WriteStation: UV3 = layer + heading,<br/>shoulder cover depth]
  WS --> SH[Rally/Road: depth bias per layer,<br/>shoulder clipped where cover > 0]
```

Build steps (2026-11-24): `BuildSteps` runs `PlanIt` → `PlanJunctionsIt` → `MakeMeshIt` as iterators that yield after `StepMs` (10 ms,
at node and run boundaries); a per-build `Scratch` (polygon vertices/triangles, walk pool, segment grid, vertex/index buffers, junction
surfaces) is swapped in around each step, so interleaved builds cannot clobber each other.

Junction templates (2026-11-24, tasks/plan_20261124_junction_templates.md): a junction is one **piece** built by the N-arm generator
(`PlanCrossing`): every arm, the main road's too, ends at a set-back (its corners' furthest tangent + 0.25 m, at least its half width + 1 m)
with a square cut the ribbon shares; between neighbouring arms a kerb arc of the per-corner norm radius. A priority piece carries the main
road's markings as an overlay (ribbon UVs, one depth layer over it) and a give-way quad per side arm. Clusters (nodes joined by a way
≤ 20 m) are one compound piece over their external arms (medians and arms from different nodes joined by straight kerbs, the joining ways
not drawn). Pieces that would overlap another junction fall back to the mouth template.

```mermaid
flowchart LR
  T[junction table] --> C{cluster?}
  C -- yes --> PMB[PlanMembers: a piece per node,<br/>joining ways cut at their middle]
  PMB -- a corner does not fit --> CH[straight kerb between the cuts,<br/>joining ribbons under the pieces]
  C -- no --> K{kind}
  K -- Priority --> AP{AllPieces or mouths fail}
  AP -- yes --> PC[PlanCrossing: N-arm piece,<br/>all arms cut at their set-backs]
  AP -- no --> PM[mouth template: main ribbon through,<br/>mouth polygons]
  K -- Crossing --> PC
  PC --> OV{overlaps another junction?}
  OV -- yes --> PM
  OV -- no --> PD[PieceDecals: main markings overlay,<br/>give-way quads]
  K -- merge under 32° --> TP[taper piece: sharp corner at the nose,<br/>arms cut out to it]
  K -- height step / bridge --> UF[under-mode / Fallback, depth layers]
```

P3/P5 (2026-11-24): `GameController.BuildRibbon` runs `RibbonMesh.BuildSteps` (plan in one frame, mesh in the next) and then
hands the tile's junction patches to the road graph and recarves; the car stands on the drawn fillet. Rings split into several
untagged ways are found by a circle fit in `RoadGraph.FindRings` and treated as roundabouts. NVDB plates 204/202 near a side arm
set its control through `RibbonMesh.NodeControl`.
Build is main-thread only (Mesh API): it reuses its station and segment-grid buffers from one build to the next (static
scratch, 2026-11-23); vertices, indices and polygons lie in blocks outside the managed heap and are given back after each build
(`Blocks`, 2026-12-28); and each side arm's radius-independent lines (`SideArm`) are kept across the kerb-radius
retries of its node (`NodePlan`). Polygons are built into static scratch too (`jv`, `jt`); a tile checks every polygon near
it (so the tiles at a border cut alike) and writes only those of the nodes it owns. Markings: `RoadMarkings` holds the N302 /
V121 values; the ribbon packs a per-station code into UV1.x (half + 16 × code) and the mouth's edge-line mode into UV2, and
`Rally/Road` decodes them; junction polygons are marked by UV1.y < 0 (UV0.x = metres inside the kerb, UV2 = give-way
coordinates). `GameController.BuildRibbon` passes NVDB's speed zones when the tile's signs are in.

### Unity road width per sample per sample (2026-11-25)

```mermaid
flowchart LR
  N838[NVDB 838 Vegbredde beregnet] --> IDX[RoadWidthIndex<br/>nearest line ≤ 12 m, ≤ 30°]
  N583[NVDB 583 Vegbredde historisk] --> IDX
  IDX -->|one-way half of a both-ways line: ½| PS[RoadWidths.PerSample<br/>median ±2, 0.25 m, ≥ 40 m stretches]
  TAG[OSM width / est_width] --> OWN[RoadWidths.OfTags]
  NORM[norm: class, lanes, one-way] --> OWN
  OWN -->|where NVDB has none| PS
  PS --> RUN[RoadGraph runs<br/>cut where the width changes]
  RUN --> LS[LaneSpec.Half / Cut]
  LS --> CARVE[carve band, CutOf, ShoulderOf]
  LS --> RIB[RibbonMesh rows, taper at joints,<br/>GapPaving]
  LS --> SH[Rally/Road markings<br/>IsTwoLane, EdgeInset, Wide]
  LS --> MISC[decks, tubes, car ground,<br/>signs, lights, verges]
```

### Unity road network per region, fitted heights (2026-11-27)
Roads are built once per OSM road region (3 × 3 coarse tiles, ≈ 6 km), from the region's whole Overpass answer and the raw coarse
DTM, so the result does not depend on which tiles are loaded or in which order. Tiles cut runs, segments and links from the networks
of the regions their padded box touches.

On phones a road region is one coarse tile, so a tile's runs (60 m past it, `RoadGraph.TilePad`) touch nine regions. Since 2026-12-28 only its own network is built whole; a
neighbour nobody has built yet gives a **strip** (`RoadGraph.EnsureStripSteps`, `RoadNetwork.BuildSteps(near:)`): only the ways that reach 500 m past the 60 m (`StripM`), with what
meets what looked up 300 m further. Its heights are the whole network's (`RoadStripTests`); it is let go of as soon as the tile's runs are cut, and its region is built whole when its own
tile is. `&strips=0` in a link builds all nine, as before.

```mermaid
flowchart LR
  RR[RoadRegions<br/>region answer] --> NB[RoadNetwork.BuildSteps<br/>4 ms steps + frame budget]
  RG[RoadGround<br/>raw coarse DTM tiles<br/>3×3 + ring + tube tiles] --> NB
  NB --> CUT[pieces: ways cut at region borders]
  CUT --> PL[SmoothPlan per piece<br/>samples per section between anchors<br/>S = raw OSM arc length]
  PL --> FX[fixed: tagged decks · tubes (whole raw way)<br/>water spans (per piece) · border pins (1-D fit ±300 m)]
  PL --> FIT[NetworkFit: Σ w(h−g)² + λ(class)(h″)²<br/>one variable per shared node<br/>h″ also across way joints (2026-12-10)]
  FX --> FIT
  FIT -->|first fit| TIE[plateaus, one way: a minor road on the outranking road's flat band<br/>pulled to its first-fit height near a shared node, where within 1.5 m]
  TIE -->|second fit| SOL[chains: banded Cholesky<br/>separators: min-degree LDLᵀ]
  SOL --> CV[Covered · sight flags]
  CV --> NET[(network: NetPiece list)]
  NET --> ST[RoadGraph.SetTileSteps<br/>pieces in the padded tile, joined across borders<br/>NVDB surface + width per sample]
  ST --> RUNS[runs · segments · links] --> RIB[RibbonMesh] & CARVE[carve] & CAR[car's ground]
```

Removed with it: grading per tile (`EaseOntoNodes`, `EaseOntoJunctions`, `FollowAtNodes`, regrade / dirty tiles / `Rebuild`, held ground
for unloaded tiles) and the roads' wait for the neighbours' DTMs. Measuring tools: `-previewContinuity` writes a `profile:` block
(|road − natural ground|, fill, cut, grade), `-previewRoadDebug` with `RALLY_ROADCHECK_AT=E,N[,R]` checks a place instead of the car's
surroundings, `RALLY_RECARVE_ALL=1` carves everything again before the survey; the junction survey no longer counts "beyond reach"
as a disagreement and lists the disagreeing verdicts.

### Unity road body: the mound, fill and cut faces, ditches (2026-12-13, `tasks/plan_20261212_embankment.md` Phases 0–1)

Every road on the ground stands on a built road body (vegkropp). Two changes, both one place each:

- **The mound** (`Core/RoadBody.Mound`, added to the network fit's ground target in `RoadNetwork.BuildSteps` and to the border pins,
  `RoadNetwork.MoundOf`): main roads 0.5 m, tertiary / unclassified 0.4 m, tracks, gravel minor roads and gravel service roads 0.3 m,
  town streets 0 (a tagged limit ≤ 50 km/h, residential / living streets, driveways and parking aisles, paved service roads; the
  map data has no kerb / sidewalk / lighting tags). From tags only, so the same in every region and load order. Decks and tubes
  keep their fixed heights; shared nodes are one height, so a mounded road fades into a town street over the fit's wavelength.
- **The body** (`Core/RoadBody`, HLSL twin `World/Shaders/RoadBody.hlsl` included by `Carve.compute`; `RoadBodyTests` checks every
  `#define` against the C# constant): past the carve's flat band (shoulder edge + 2 m apron, as before) the terrain is the natural
  ground clamped between a fill face (1:3 for the first 1.5 m of height, then 1:1.5) and a cut face (1:2 soil, 5:1 rock). A ditch
  (owner 2026-12-14: depth from the natural ground, 0.5 m / 0.8 m bottom, deep 1.0 m / 0.5 m) sits at the fill face's toe, or in a cut
  at the band's foot (N200); the two meet where the ground is level with the band. Drawn streams (`RoadBody.Stream` segments, after
  the roads) keep a face or blend down at the natural ground over their width. Continuous in
  the offset and in the ground; a face that has not met the ground at the reach (10 m past the band) turns into a 5:1 wall there.
  A road segment claims a cell only where its body differs from the ground (`RoadBody.Claims`); nearest wins as before.

```mermaid
flowchart LR
  T[way tags] --> M[RoadBody.Mound] --> F[NetworkFit target: ground + mound] --> G[graded heights]
  T --> W[RoadGraph.WayBody: Body + ditch sides<br/>rural only, not a ring's inside]
  W --> BF[RoadGraph.BodyFlags: ditch switch,<br/>no ditch 10 m from a deck, rock 30 m from a tunnel]
  BF --> CS[CarveSegment.Flags] --> CJ[CarveJob / Carve.compute<br/>RoadBody.Height]
  BF --> RH[RoadHit.Body] --> HA[TileWorld.HeightAt<br/>beside the ribbon]
  G --> CJ
  G --> HA
```

Flags (`CarveSegment.Flags`, 48-byte struct unchanged): 1 deck, 2 tunnel (layers, as before), 4 `Body`, 8 / 16 ditch left / right of
A → B, 32 deep, 64 rock, 128 stream (no claim). Pads and junction kerb lines carry no `Body` bit and keep the old smoothstep (`RoadProfile.Height`) until
phase 2. The switch `RoadBody.Ditch` (Off / Shallow (default) / Deep) is read from `&ditch=` in the browser (`RoadGraph`'s static
constructor) and `-previewDitch` / `-previewDitchAB` in the editor. Survey: `PreviewShots -previewEmbank` (terrain above the
asphalt, slope roughness, toe wander, fill / cut, mound, vertical curves against N100 floors (`Core/ProfileCurvature`), carve time
per tile, managed heap; on the compute path a CPU-vs-GPU carve parity check). Flat across by owner decision (2026-12-16: no crown, roundabouts flat). Not done yet: guardrails on high
fills, junction / pad bodies, the gravel edge strip (plan Phases 2–3).

### Unity junction clusters as one surface (2026-11-28)

Junction clusters as one surface (2026-11-28, tasks/plan_20261128_junction_union.md, `RibbonMesh.Union.cs`): after the templates,
layers and paved gaps are planned, `UnionIt` finds places near (≤ 40 m) a junction node where drawn carriageways of different runs overlap
(> 0.2 m, oriented-rectangle test) or lie side by side within `GapPave`, plus nodes that draw arms under another road, piece clusters
and their joining ways. Two kinds of pairs never start a cluster. The first is the two one-way halves of a dual road (their mapped median
stays). The second is a short access (service or track under 60 m) beside or under a road; it stays a ribbon, and accesses beside each
other may merge; a track counts as a driveway whatever its length. Each group then grows. Per run, a stretch reaches from its member nodes, cuts and conflicts out to the first
cross-section that clears every other run of the cluster by 1.8 m. Runs side by side that never part are cut together on one line across
them (a joint cut). A run that ends at a joint with a run outside the cluster is cut at its mitred end rows. The outline is the Clipper2
union (vendored in `Assets/ThirdParty/Clipper2`, in mm integers) of these shapes:
- the stretches' carriageways;
- the member nodes' piece and mouth polygons (their norm fillets);
- today's paved gaps between the runs, trimmed at the cuts;
- quads that bridge two runs' ends at a joint.

The union is closed by 0.5 m, so only slivers under about 1 m are filled. Each hole is opened by 0.5 m to give round island noses, holes
under 2 m² are paved, and mapped medians stay holes with kerbs. Every cut is one outline edge set exactly to the ribbon's cross-section.
A driveway's own cut, or a run-end cut that the outline covers, becomes kerb. `PolyTriangulator` (own code: ear clipping with bridged
holes, Lawson flips, longest-edge refinement) triangulates two parts: a 1 m kerb band and the core. Where the band cannot be built,
inside edges are kept to at most 2.5 m. The surface's shader inputs are set to match the ribbon's:
- UV0.x is the true kerb distance, capped at the half width;
- one marking code for the whole surface;
- the along coordinate is blended like the heights;
- normals point up.

Heights come from the fitted runs (weighted by exp(depth inside each carriageway / 1.5 m)); a kept driveway's mouth adds its own
heights, fading to nothing at the cluster's carriageways. On the cuts they are the ribbon's rows. The
surface is one junction polygon, which gives the car's ground and the kerbs for the carve, with carve lines across the inside every 4 m.
Overlays sit one layer up and 3 cm over the surface. They carry each through run's centre line with the ribbon's own UVs. Its edge line is
drawn only where the surface ends past it: dashed across a road that meets it at an angle (solid past an access), dashed along a merging
slip road (one line, the higher-ranked road's, between two marked carriageways where one merges into the other), and absent beside
another carriageway. The overlays also carry the side arms' give-way and stop quads. Only clusters wholly
inside one tile are merged, so that tile draws every segment involved. The replaced ribbons are cut, and the member nodes' polygons and
the inner paved gaps are not written.

```mermaid
flowchart LR
  PL[PlanJunctionsIt, ApplyJunctions,<br/>AssignLayers, GapPaving] --> FC[FindClusters: overlaps / side by side<br/>near a node, merges, piece clusters;<br/>not dual halves, not short accesses]
  FC --> GR[Grow: stretches to clear cuts,<br/>joint cuts, run-end cuts]
  GR -->|across a tile border, bridge,<br/>no clear cut| KEEP[templates + layers as before]
  GR --> UN[Clipper2: union of carriageways,<br/>pieces, paved gaps, joint bridges;<br/>close 0.5 m; holes opened 0.5 m]
  UN --> SN[cuts snapped to the ribbon's<br/>cross-sections; soft cuts may be kerb]
  SN -->|a hard cut not on the outline| KEEP
  SN --> TR[PolyTriangulator: kerb band + core,<br/>ear clip, Delaunay flips, refine]
  TR --> HU[heights from the fitted runs;<br/>kerb distance, along, one code, normals up]
  HU --> OV[overlays: through runs' markings,<br/>give-way / stop quads]
  HU --> JS[JunctionPatch: the car's ground,<br/>kerb and inside carve lines]
  OV --> EM[EmitUnion: surface layer max+2,<br/>overlays above by rank]
  GR --> AP[Apply: ribbons cut at the cuts,<br/>member polygons and inner gaps dropped]
```

### Unity route map: place search (2026-11-20)

The START / FINISH boxes live in the web template (`unity/Assets/WebGLTemplates/Rally/index.html`, `window.rallyMap`);
C# is unchanged: a chosen place is sent as the same `pick` event as a map click.

```mermaid
sequenceDiagram
  participant U as Player
  participant T as index.html (rallyMap)
  participant K as Kartverket stedsnavn API
  participant C as GameController.OnMapEvent
  U->>T: types "Hovden" (300 ms debounce, stale fetch aborted)
  T->>K: /navn?sok=Hovden*&treffPerSide=500 (fuzzy=true only if nothing found)
  K-->>T: names (type, municipality, point)
  T->>T: rank: By/Tettsted → small settlements → kommune → rest; dedupe; Norway only; 12 rows
  U->>T: ↑↓ Enter or click "Hovden — tettsted, Bykle"
  T->>T: pin + pan/zoom (fit both pins)
  T->>C: SendMessage('Map','OnMapEvent',{ev:'pick',which,lat,lon})
  C->>T: OSRM /nearest → MapSetPin (snapped) + MapStatus
```

Keys typed in a box are stopped in a window capture listener registered before Unity loads, so G / M / R / N / H / Esc
do not reach the game; Esc closes the list, then the map.

### CHOOSE ROUTE: one route screen (2026-12-08)

Every way to pick a stage is on one screen, in both games. Unity: the web template's overlay (`#map-overlay`,
`window.rallyMap`) holds the Leaflet map with the START / FINISH place search and its buttons, and a side column (under
the map below 760 px, the overlay then scrolls) with three lists under tabs (`#map-tabs`, `showTab`, since 2026-12-24): MY ROUTES with
FRIENDS' ROUTES, the NATIONAL TOURIST ROUTES, the SIGHTS and the BIRD SITES (2026-12-25; the tabs count their lists), with one SEARCH box.
The UI Toolkit start screen only has the CHOOSE ROUTE button (`mapBtn`); the HUD's MAP button opens the same screen.
JS: `#mapPicker` (map.js) has the START / FINISH place search above the map (`places.js`, Kartverket stedsnavn, the
same ranking as the Unity template) and the tourist list beside it; the start screen's `#routeBtn` and the minimap open
it. A JS tourist route is routed along its own road: `tourist.js touristStagePoints` takes the NVDB line's start, a via
point every 3 km and the point 30 km along, `stage.js fetchOsrmVia` asks OSRM once through them and cuts the answer at
`MAX_STAGE_LENGTH` (30 km: the streamed world plans a stage from one corridor elevation fetch of at most 720 cells a side
and has no floating origin). The straight-line 4 km segmentation used for map picks snapped its joints to roads across
the mountains, which is why tourist routes failed before.

Driving direction (2026-12-11, Unity): ⇄ between the START and FINISH boxes swaps the pins and names in the template
(`swapPins`, `{ev:'swap'}` swaps `pinRoads` in C#); ⇄ on a MY ROUTES or tourist row sets `reverse: true` on its DRIVE
event (`{ev:'route', action:'drive', id, reverse}`, `{ev:'tourist', id, reverse}`; missing = as saved).
`ShareLinks.Osrm(a, b, profile, reverse)` turns that into the ordinary `?route=osrm:` link with the ends swapped, so the
start pose, finish gate, checkpoints, pace notes, seeding, the address bar and a room's `RoomRoute` query all follow from
the link with no new field. `StageLine` asks `SavedRouteList.FindEitherWay`: a route saved the other way drives its stored
line reversed (offline too). Own routes not named "A → B" get the nearest settlement of each end
from Kartverket stedsnavn `/punkt` (tourist stages carry their names); the template draws arrowheads (`arrowLine` / `placeArrows`: rotated SVG divIcons every 90 screen
px, re-placed on `moveend`) along the stage line and the selected route.

The rows (Unity) of every kind are built by one `row(kind, r)` in the template, keyed
`mine:<id>` / `friend:<id>` / `tourist:<id>` / `sight:<id>` / `bird:<id>` for the ⇄ state and the selection. Every row has its name, its direction ("A → B": an own
route named that way by its name, else the nearest settlements of its ends), its info, ⇄ and DRIVE; own rows add RENAME
and DELETE. A click on any row selects it and draws its line (`drawSel`, the same `arrowLine`, plus a
yellow start and red finish dot), fit to view. Own rows carry their ends (`GameController.RouteRow`: id, name, info, a, b);
their line is not in the rows (it can be thousands of points and the rows are resent on every download progress) but is
asked for on the first click with `{ev:'route', action:'line', id}`: `ShowSavedLine` reads the cached polyline
(`SavedLine`) and answers through `BrowserDom.MapRouteLine(id, json)` → `rallyMap.setRouteLine`; `[]` (the cache lost it)
leaves the dashed straight line drawn between the ends while it waited.

Tourist routes and sights (2026-12-24): both lists are files beside the page, so neither the data bundle nor NVDB nor a router is
asked to show them. `bake/make_tourist_routes.py` cuts each NVDB 777 route into stages between its ferries and asks OSRM once through a
point every 5 km of it; `tourist/routes.json` feeds the page, `Resources/TouristRoutes.txt` C# (`TouristStages`: id → name and ends), and
`tourist/<id>.txt` holds a stage's line both ways. A tourist stage is still an ordinary `?route=osrm:` link: `StageLine` recognises its
ends (`TouristStages.Between`) and reads the file (`TouristLine`) before it would ask the router. `sights.json` holds the sights; DRIVE
THERE sends `{ev:'sight', name, query}` with a `?drive=…&at=…` link. While driving `UpdateSightStamps` compares the car with each sight's
`see` point once a second (`SightStamps`) and writes localStorage `rally.sights`, which the page reads when it draws the list and pins.
The bird sites (`birdsites.json`, stamps `rally.birdsites`) go the same way; `BirdRules.Places` knows them by the same ids and viewpoints and plans more of their own birds there.

The car on the route screen (2026-12-17): `GameController.OpenMap` puts `cars` into the open options while a stage or drive
runs (`GameController.MapCars.cs`: the car's in-game position and heading from `car.State`, friends from
`GhostCarView.Shown` with `RoomCodes.PaintForSlot`), and the map opens centred on it; while it is open `UpdateMapCars` sends
the same JSON twice a second through `BrowserDom.MapSetCars` → `dom.jslib RallyMapSetCars` → `rallyMap.setCars` (magenta
icon for the car, smaller paint-coloured icons for friends, ◎ control to centre). The device's GPS is never used for it, and
the positions reach only these markers (no address bar, no storage).

```mermaid
flowchart LR
  BTN[start screen CHOOSE ROUTE<br/>HUD MAP / JS minimap] --> OV
  subgraph OV[route screen]
    MAP[map + place search<br/>GENERATE / FREE DRIVE / SAVE]
    subgraph LIST[lists right of the map under tabs: SEARCH, row click draws the line]
      MY[MY ROUTES rows<br/>⇄ / DRIVE / RENAME / DELETE]
      TR[NATIONAL TOURIST ROUTES rows<br/>⇄ / which stage / DRIVE]
      SI[SIGHTS and BIRD SITES<br/>rows and pins, DRIVE THERE]
    end
  end
  SR[SavedRouteList<br/>ShowRoutes → RouteRow] -->|MapSetRoutes → rallyMap.setRoutes| MY
  NV[NVDB 777 + OSRM, once<br/>bake/make_tourist_routes.py] -->|tourist/routes.json<br/>JS: tourist.js → setTouristRoutes| TR
  SJ[sights.json, birdsites.json] --> SI
  ST2[SightStamps<br/>localStorage rally.sights, rally.birdsites] --> SI
  SI -->|ev sight → drive= and at=| FD[free drive before the sight]
  TR -->|ev tourist, reverse? → DriveTouristRoute<br/>JS: onTourist| ST[OSRM stage, screen closes<br/>reverse = link ends swapped]
  MY -->|ev route, action drive, reverse?| ST
  MY -->|ev route, action line| SL[ShowSavedLine<br/>cached polyline]
  SL -->|MapRouteLine → rallyMap.setRouteLine| MY
  MAP -->|pick / generate / free| ST
```

### Unity MY ROUTES: saved routes and their download kept locally (2026-11-22)

`Gameplay/SavedRoutes.cs` keeps the list (localStorage `rally.routes`, newest first, names ≤ 60 characters); the OSRM
line is a cache entry `route:<id>` (polyline6, `Geo/Routing/Polyline.cs`). A GENERATE from two place names saves the
route once it is routed; SAVE ROUTE saves a pin route. An OSRM link whose picks match a saved route drives the saved
line without asking OSRM. `GameController.Routes.cs` wires the list to the CHOOSE ROUTE screen (`MapSetRoutes` →
`rallyMap.setRoutes`; rows come back as `{ev:'route', action, id}`). Since 2026-12-08 the start screen has no list of its own.

```mermaid
flowchart LR
  G[GENERATE with names / SAVE ROUTE] --> S[SavedRouteList<br/>localStorage rally.routes]
  G --> L["cache route:id<br/>(polyline6, pinned)"]
  L --> T[RouteTiles.Along<br/>coarse within 4.7 km · fine within 100 m]
  T --> P[RoutePrefetch<br/>≤ 2 requests · yields to driving · per-service pauses]
  P --> V[PinningCache view]
  V --> C[GeoCache: entry pins = route ids<br/>CLEAR CACHE keeps pinned]
  P -->|progress| S
  D[DELETE] -->|Unpin: entries become plain entries| C
```

- **One tile list, two levels.** `RouteTiles.Along(line)` gives every coarse tile within `LoadRadius` + 300 m (the
  scheduler's ring sits 3.5 s ahead of the car) and every fine tile within `RouteFineBand` (300 m, since 2026-12-08; 100 m
  before) of the line, by the scheduler's own band rule on a stage, over the whole route; the download and the pins use it.
  The live scheduler holds at most 32 fine tiles on a stage (`RouteFineMaxLive`, 24 in free drive); ahead of the car they
  now come from the cache. The coarse tiles' DTM comes from the bundle's terrain cells, pinned with the route.
- **Pins.** Each cache record has a pin list (IndexedDB field `pins`, line 6 of a `.meta` file); a rewrite (a "last used"
  touch) keeps it, `AddPin` / `RemovePin` change it in one transaction. Nothing is evicted (2026-12-11); CLEAR CACHE, KEEP
  MY ROUTES skips pinned entries; an entry several routes share is one record and counted once. Deleting a route only unpins.
- **Pacing.** The download goes through the game's own sources (same cache keys), at most two requests at a time, each
  waiting up to 5 s while the driving world has tiles pending, and each data type behind its service's breaker shared
  with driving. One worker per level, so a coarse tile waiting for a slow Overpass does not hold back the 1 m DTM tiles;
  waits are counted in frames. A tile that fails 3 times is left out (route "partial"; DRIVE tries again). DELETE
  removes the row at once and the stopped download gives its request slots back at once; a load still shared with
  driving may finish but pins nothing more.
- **Persistence.** `navigator.storage.persist()` is asked at the session's first stage (silent browsers) and at the first
  saved route (every browser, Firefox's prompt included); refused → MY ROUTES says the downloads may be cleared by the
  browser. See "Unity local cache".
- **Deflate in WebGL** (for the compact formats still to come): the managed `System.IO.Compression.DeflateStream`
  works in the IL2CPP WebGL build (590 KB inflated in 8 ms in Chrome); no jslib or own inflater needed.

### Unity local cache: kept until the player clears it (2026-12-11)

Owner: "Make sure cached data stay put on local machine, and are not removed unless versioning requires it or user asks
for it". `Geo/Cache/GeoCache` has no eviction; three things delete entries, and none of them is "room needed".

```mermaid
flowchart LR
  F[source fetch] --> GC{GeoCache.Fetch}
  GC -->|hit, Intact| R[answer]
  GC -->|hit, damaged| DEL1[delete + fetch again]
  GC -->|miss| NET[network] --> W{Full?}
  W -->|no| PUT[backend.Put] -->|QuotaExceededError / disk full| FULL[Full: stop writing<br/>log once, HUD 'FULL … CLEAR']
  W -->|yes| R
  PUT --> R
  RB[RefreshBudget<br/>start · 5 min · 256 MB] -->|limit reached| FULL
  RB -->|room again| W
  SW[version sweep<br/>once a session, 30 s after start] -->|CacheVersions.Obsolete<br/>BundleSource.StaleRule| DM[DeleteMany<br/>200 keys / transaction]
  U[player: CLEAR ×2 / SETTINGS] -->|Clear| ALL[everything]
  U -->|ClearUnpinned| UNP[all but MY ROUTES]
```

- **Write limit, not budget.** `GeoCache.Budget` (32 GB, never past 90 % of the disk or quota; `BudgetFor`) is where writing
  stops. `Full` is also set by a refused write: idb.jslib's put waits for the transaction's `complete` (a full store lets the
  request succeed and aborts the commit) and answers 2 for `QuotaExceededError`; `IdbBackend.Put` throws
  `CacheFullException`, as `FileBackend.Put` does for ENOSPC / ERROR_DISK_FULL. While full, `Fetch` returns network answers
  without touching the store; after a refusal, writing resumes only when a re-measure at least 5 min later finds room.
- **Persistent storage** (`IdbBackend.RequestPersistence(always, done)` → `RallyStoragePersist`): `persisted()` first; at the
  session start (`always` false) Firefox is not asked, because it prompts; Chromium and Safari decide silently. The first
  SAVE ROUTE asks with `always` true. State: start-screen cache line, SETTINGS → LOCAL CACHE, debug window, MY ROUTES note.
- **Version sweep** (`Geo/Cache/CacheVersions`, `GameController.Cache.cs StartCacheSweep`): `osmroads{N}:` below
  `OldestRoadsVersionRead` (= `OverpassQuery.RoadsVersion`), bundle files whose `?v=` is not the manifest's folder stamp
  (`BundleSource.IsStale`; no manifest → nothing judged), weather hours older than the last one. `overpass2/3:` (fallback
  reads) and the JS game's keys (`overpass:`, its URLs) stay. Routes whose pins were swept download again.
- **Clearing** (`GameController.Cache.cs`): SETTINGS → CLEAR CACHE → `GeoCache.ClearUnpinned` (MY ROUTES' pinned entries
  stay); it needs a second press within 5 s. No player button calls `GeoCache.Clear` (owner 2026-12-21).
- **Not this cache:** `rally-bakes` (baked tracks, deleted with their route), Unity's own `UnityCache` for the build files
  (deletes other `productVersion`s, trims to 1 GB by last access; old hash-named builds pile up to that 1 GB), and the JS
  game's `cache.js` (same database), which since 2026-12-11 also evicts nothing: no per-key delete in its backends,
  writing stops when full, only its CLEAR empties the store.
- **Saved routes while full:** `PinningCache` counts answers it could not pin (`NotStored`); the route ends `notstored`
  ("NOT STORED: CACHE FULL" on the row) and `RetryPartialRoutes` downloads it again once `GeoCache.Full` is false.

### Unity baked tracks, phase 1: store, format, terrain (2026-12-02)

Plan: `tasks/plan_20261130_baked_tracks.md`. A saved route's corridor tiles are to be built once and restored from
records when that route is raced. Phase 1 has the pieces under it; nothing in the game calls them yet.

```mermaid
flowchart LR
  TW[TileWorld live tile] -->|CaptureTile| CH["chunks HGT0 · HGT1 · MASK<br/>SPLT · COVR (coarse)"]
  CH -->|BakeFormat.Write| R["GTNB record<br/>header · TOC · CRC-32 · deflated chunks"]
  R --> S[IBakeStore<br/>Memory · File rally-bakes/ · Idb rally-bakes]
  S -->|Get| P[BakeRecord.Parse<br/>magic · format · CRC]
  P -->|OnTileBaked| TW2[TileWorld restored tile<br/>Frozen: no recarve]
```

- **Record** (`World/BakeFormat.cs`): `"GTNB" | format u16 | generator u32 | kind u8 | pad u8 | i i32 | j i32 | createdMs f64 |
  chunkCount u16 | TOC {fourcc, codec, rawLen, storedLen}×n | crc32 | body`, little-endian. Each chunk is stored deflated
  (managed `DeflateStream`, Fastest) or raw when that is smaller; the CRC covers every byte but its own, and `Parse` checks it
  before a chunk is inflated (`Chunk(id)` inflates one at a time). `BakeFormat.Version` is the layout,
  `Gameplay/TrackBake.Generator` the producers' version (a record of another generator is not to be applied).
- **Heights** (`World/HeightCodec.cs`): whole millimetres, int32, each sample minus the one above (row 0: minus its west
  neighbour). HGT0 is the stitched base, HGT1 the carve as mm(carved) − mm(base), so the restore is exact to the mm.
- **Stores** (`Geo/Cache/BakeStore.cs`): `IBakeStore { Get, Put, Delete, Keys(prefix) }`. The browser one is its own IndexedDB
  database `rally-bakes` / store `records` (`Plugins/WebGL/bake.jslib`, out-of-line keys, `getAllKeys` over a key range),
  not `rally-cache`: no LRU, no pins, no version bump on the database the JS game shares, and listing reads no values.
- **Terrain capture / restore** (`World/TileWorld.Bake.cs`, `TileWorld` is partial now): `CaptureTile(key)` refuses a tile with
  a carve pending, a readback outstanding, or (coarse) a splat built while `KeepBakeData` was off; on the compute path the mask
  is only on the GPU, so capture there needs a readback first (phase 4). `OnTileBaked(key, record, latitude)` decodes the
  heights and mask into the tile, uploads the slices without stitch or carve (compute path: RFloat staging + CopyTexture into
  the random-write arrays), and for a coarse tile runs the live path's own `UploadSplat` (tree budget again, cover slice and
  CPU copy) and queues the scatter. The tile is `Frozen`: `Carve`, `CarveSoon` and `Requeue` skip it.
- **Carve at the bake set's edge** (open question of the plan, `TerrainBakeTests.CarveAtTheEdge_DependsOnTheNeighboursHousePads`):
  a tile's carve reads the roads through `IRoadQuery` over its box (+12 m for coarse tiles) and the house pads of its 8 coarse
  neighbours, which exist only once a neighbour's DTM and features are in the world. So an outer-ring tile of the bake set is
  complete only when the ring outside it (inside `RouteTiles.Coarse`) has its features in, and its roads in the road graph.

### Unity car chooser (2026-11-20)

```mermaid
flowchart LR
    FBX[Art/Cars/*.fbx] -->|CarGarageBuilder: drop 2nd trim, nose to +Z, scale to real length,<br/>split/hang wheels, bake paint panels to car space, exhaust| PF[Prefabs/Car_KIND.prefab]
    PF -->|Pictures| PNG[Resources/UI/Cars/KIND.png]
    PF --> SB[SceneBuilder]
    SB -->|CarPrefabs in chooser order| GC[GameController]
    SB -->|wire id → prefab| GV[GhostCarView]
    PNG --> HUD[HudController.SetCarShown:<br/>start-screen car panel + SETTINGS CAR thumbnail]
    SETR[SETTINGS → CAR row<br/>click / ← → / Enter] -->|SettingStep carBtn| GC
    HUD -->|panel click: OpenSettingsAt carBtn| SETR
    GC -->|ChooseCar: localStorage rally.car,<br/>respawn on the line, Session.Kind| NET[Session state packets k=id]
    NET --> GV
    SPEC[CarSpec.For kind + Garage] --> GC
```

In the web build the prefabs are not in the scene (2026-12-23): `Editor/CarBundles` makes an asset bundle of each (`cars/<id>-<hash>.bundle`, and
`shared` with the shader and materials they have in common), lists them in `Resources/CarFiles.txt`, and empties the scene's prefab fields.
`CarFiles` (Gameplay) fetches a car once: the player's while the world loads, the race field's before the grid, a friend's when they are seen,
another choice when it is made (`SwapCar`). In the editor and the play mode tests the scene's prefabs are used as before.

Each prefab's `CarController.Kind` picks its `CarSpec`; the wheel pivots sit at the spec's axles, so the builder logs the
geometry it measures and warns when CarSpec drifts from the model. A car whose model is not in Art/Cars yet (the buggy)
is left out of the scene list and so out of the chooser. A car is "on the road" while a wheel is on the stage
line's ribbon or on any road the world draws (`IGround.SurfaceAt` at the centre and the wheels); top speed on asphalt comes
from `CarSpec.Aero`, gravel roads stop at `CarSim.GravelMaxSpeed` (120 km/h), the off-road limit is `CarSpec.OffroadMax`.

### Unity solids: the car stays outside objects (2026-11-20)

```mermaid
flowchart TD
    PLACE[SetRoute / ResetTo / sink recovery<br/>CarState.Resets changed] --> REF[ISolidGround.RefreshColliders:<br/>tree pool at the new spot]
    REF --> FREE{IsFree: OverlapBox on Buildings/Trees/Props<br/>+ FootprintPush depth 0}
    FREE -->|blocked| ALONG[next spot along the road<br/>2 m steps both ways, ≤ 60 m]
    ALONG --> FREE
    STEP[CarSim.Step] --> YAW[SweepYaw: spin over 15°/frame<br/>stepped overlap, bisect to first new contact]
    YAW --> SWEEP[SweepWalls: box cast along the move]
    SWEEP --> HOUSE[PushOutOfHouses: deeper than 0.5 m in a footprint ring<br/>→ shortest way out of the outline box, TileWorld → Footprints]
    HOUSE --> RES[ResolveCollisions: OverlapBox + ComputePenetration,<br/>wall rule + damage]
```

Houses are `BuildingSet` per coarse tile: a combined wall/roof mesh with a MeshCollider (layer Buildings), an outline box
(`FootprintBox`) and the footprint ring per house. PhysX alone cannot tell a car wholly inside a house (no triangle touched)
and pushes a car past half way through a wall along the nearest triangle; the ring test catches both, so a house that
streams in on top of the car, a replaced overlay or a fast hit always ends with the car outside.

Each house's look comes from `HouseStyles.For` (2026-12-03, plan_20261202_norwegian_houses): a pure function of the OSM id,
tags, kind (`KindFor`: detached, terraced, apartments, farmhouse, barn, cabin, shed, commercial, church), region (`RegionAt`,
lat/lon boxes) and size, picking era, wall/trim/roof colours, cladding, roof shape and pitch, windows, storeys and extras
from weighted tables (a photo survey of 620 ordinary buildings blended with NIBIO/SSB/PBL facts). The result is a
`HouseStyle` record of small integers (`BuildingSet.Styles`); `HouseStyleCodec` packs a tile's records into a versioned,
column-ordered, deflated entry (~6 B a house, stale `HouseStyles.Generator` ignored) for the cache and the baked track.

```mermaid
flowchart LR
  OSM[OSM building: id, tags, footprint] --> K[KindFor + RegionAt]
  K --> F[HouseStyles.For<br/>seeded by the OSM id]
  F --> S[HouseStyle<br/>~19 B of indices]
  S --> M[Buildings.Build: colours, storeys → eaves, pitch, flat or gable]
  S --> C[HouseStyleCodec<br/>columns · deltas · deflate]
  M --> H[Rally/House shader<br/>boards · trim · mullioned windows · sills · door · plinth · roof covering · soffit · weathering]
  M --> D[overhang: slope corners moved out<br/>underside = same corners wound back<br/>chimney 20 vertices<br/>collider = body only]
```

`Buildings.Build` builds a near-rectangular footprint (≥ 85 % of its oriented box) as that box with a gable, an L/T outline
under cross gables (`RoofParts`: ≤ 6 rectangles from slabs of the outline, wings run into the main roof), writes each face's
metres (UV0) and its parameters (UV1: code, trim, eaves, gable rise; UV2: storey height, window spacing, length, door), and
`Rally/House` (Resources/House) draws the facade from them with no textures, fading the patterns by pixel size.

Measured heights and roofs (2026-12-17, TEST bundle only, tasks/plan_20261217_building_heights.md): `bake/bake_building_heights.py`
samples Kartverket's surface model minus the terrain (DOM − DTM, 1 m) inside each OSM footprint shrunk 1 m, fits one plane, two
planes at a ridge and a hip, and writes layer `osmh` of the osm cells (eaves, ridge in 0.25 m, shape, ridge angle, pitch,
confidence; ~4.4 B a building). `BundleSource.OverpassFeatures` puts it on the building's tags as `rally:dom` where the manifest
lists the layer (`BundleSource.MeasuredBuildings`); `MeasuredRoof` reads it. Height priority: measured (confidence ≥ 1) → OSM
`height` → `building:levels` → the style's guess; a confident roof sets the shape (flat, gable, hip, shed), the pitch and whether
the ridge runs along or across the long axis, and a measured hip or shed on a box is drawn as one. Window rows (owner 2026-12-17):
`Facades.StoreyM` splits the wall into ceil((h − 1) / 3) storeys (owner 2026-12-20: over 4 m a second row; Rally/House scales windows
down where a storey is under 2.4 m) and a gable end adds one window under its apex where it fits (`-previewWindows`).

```mermaid
flowchart LR
  DOM[Kartverket DOM − DTM, 1 m] --> B[bake_building_heights.py<br/>plane / ridge / hip fits]
  OSMB[osmb footprints] --> B
  B --> L[layer osmh<br/>e r s a p c]
  L --> BS[BundleSource: tag rally:dom]
  BS --> MR[MeasuredRoof.Of / Restyle]
  MR --> BB[Buildings.Build: eaves, roof, ridge edge, hip / shed]
  BB --> F[Facades.StoreyM → Rally/House window rows]
```

Building types and facades by use (2026-12-19, national bundle 2026-12-20; tasks/plan_20261219_buildings.md D3 + R1):
`bake/bake_building_types.py` joins Kartverket's Matrikkelen – Bygningspunkt (CC BY 4.0) to OSM by `ref:bygningsnr` and writes
layer `osmt` of the osm cells (bygningstype, næringsgruppe, a units bucket, SEFRAK / listed flags; ~1.4 B a building; Norway:
3 752 852 of the bundle's 4 085 573 buildings, 91.9 %, +6.4 MB; then `bake_global.py --tables-only` for the dictionary tables
and manifest.bin). `BundleSource.AddLayerTag` (shared with `osmh`) puts it on the tags as `rally:bt`;
`BuildingType` maps the code to the `HouseKind` (`HouseStyles.KindFor`), the floor band of 141–146 to the storeys and SEFRAK or
listed to the pre-1950 era. `Facade.For` then picks the wall's use for blocks and commercial buildings — a shopfront (register
32x or a block with retail / food business, OSM `retail`/`commercial`/`shop`), an office's ribbon windows (31x / OSM `office`, from
1950), balconies on 3 in 4 post-war blocks of flats — and Rally/House draws it from the wall code (+ 1048576 × use): no new
vertices. A bundle without the layer: the houses as before (OSM rules), and the facades from OSM tags alone.

```mermaid
flowchart LR
  M[Matrikkelen Bygningspunkt] --> T[bake_building_types.py<br/>join on ref:bygningsnr]
  OSM[OSM ref:bygningsnr] --> T
  T --> L2[layer osmt<br/>t g u f]
  L2 --> BS2[BundleSource: tag rally:bt]
  BS2 --> BT[BuildingType: kind, storeys, era]
  BT --> FU[Facade.For: shopfront / office / balconies]
  FU --> RH[Rally/House wall code]
```

Phase C of the scenery plan (2026-12-12, plan_20261212_houses): the roof overhangs its walls (`HouseStyles.OverhangM`, houses
0.4–0.65 m) with **no new vertices** — each slope's four corners move out along the wall normal and down the roof plane, the
soffit is the same corners indexed again with the opposite winding (Rally/House flips the normal where it sees a roof from
below) — and older houses with `HouseStyle.Chimney` get a 20-vertex chimney on the main ridge. Each house is laid out as
[body][decoration] in vertices and indices; the MeshCollider takes the body ranges only and puts the moved corners back on the
wall line (`Builder.SolidPos`), so the car's solid is the footprint as before. The face code adds weathering (+16384 × 0–3,
`HouseStyles.Weathering`) and the pane layout (+65536 × 0–3, `PaneVariant`); the Christmas variant is read as
`(code / 2048) mod 8`.

Landmarks (2026-12-14, plan_20261214_landmarks) are handed off in the same loop, before the size clamp and the road / fjord / cliff
skips: an OSM building whose (type, id) has a `LandmarkSpec` is drawn by `Buildings.LandmarkMeshes` (its OSM building:part shapes,
walls and bespoke shape, three LODs) under the tile's buildings object; buildings inside one are hidden; point and wall records
(Lindesnes, the Nordkapp globe, Stegastein, the fortress walls) are added by the tile holding their anchor; Bryggen, Stiftsgården,
Eidsvollsbygningen and Kristiansten's donjon stay houses with their real colours (`Landmarks.Restyle`). All landmark data is in the
code: nothing is fetched for it at run time.
The Vigeland park (2026-12-17) is a point record with a `Reach` (800 m): every tile within reach builds the elements it holds
(`World/VigelandPark.Build`, called from `AddPointLandmark` with the tile's roads), and draws them in its own shader (`Rally/Statues`):
a forms mesh under a LODGroup, plus a `VigelandPark.View` component that draws the paths mesh and the instanced figures and trees
(`RenderMeshInstanced`, 10 shared models) within 450 m of the camera.

```mermaid
flowchart LR
  F[features.Buildings] --> K{Landmarks.For type,id}
  K -- yes --> LM[Buildings.LandmarkMeshes: parts · walls · bespoke · 3 LODs] --> G[LODGroup + wall collider + box/pad]
  K -- hidden --> X[skipped]
  K -- no --> H[house extrusion] --> R[Landmarks.Restyle: tier S colours]
  T[tile origin] --> PI[Landmarks.PointsIn] --> LM
```

Flagpoles (2026-12-12, plan_20261212_flagpoles) ride on the same build: `Buildings.Build` collects the houses that want one
(`Flagpoles.WantsPole`, 10 % of detached houses, farmhouses and cabins by the OSM id) and `Flagpoles.Place` puts each in the
yard clear of every `FootprintBox`, road shoulder and garden spruce; the tile's pole mesh and a Props-layer prism collider
hang under the houses object. Whether the flag flies is one global, set from the game clock each frame:

```mermaid
flowchart LR
  SKY[SkyAndTime.Utc + start lat/lon] --> FD[FlagDays.FlagUp<br/>flag day? 08/09 → sunset, ≤ 21:00<br/>north Nov–Feb 10–15]
  FD --> SY[Flagpoles.Sync → _FlagUp]
  B[Buildings.Build] --> P[Flagpoles.Place → Pole list] --> M[mesh per tile + Props collider]
  SY --> SH[Rally/Flagpole: cloth laid out<br/>in the gust field, or collapsed]
  M --> SH
  W[_RallyWind / RallyGust] --> SH
```

### Unity learner mode (2026-12-13)

```mermaid
flowchart LR
  BTN[start screen LEARNER<br/>rally.learner · &learner=] --> GCL[GameController.Learner]
  GCL -->|Learner probe| CC[CarController]
  GCL --> FLOW[GameFlow.Learner<br/>no penalties]
  TW[TileWorld.CarMayDrive<br/>tunnel · deck · road band · polygons] --> PROBE{coarse tile ready?<br/>else Unknown}
  IDR[IDrivableRoads on RoadGraph<br/>CarWay · PatchAt NoCars] --> TW
  PROBE --> GCL
  CC --> BEF[LearnerGuide.Before<br/>arc look-ahead pull · dead-end brake · soft kerb push/turn]
  BEF --> SIM[CarSim.Step]
  SIM --> HOLD[LearnerGuide.Hold<br/>wheel stopped at the edge, slides on]
```

The road ahead (`Core/LearnerBends`, filled by `GameController.Learner.cs`) caps the speed for bends, junctions and roundabouts through `CarState.Governor` and gives the pull its line while nobody steers.

The guide is pure (`Core/LearnerGuide`, a `Func<float2, LearnerGround>` probe), so EditMode tests run it with analytic roads and,
through `CarController`'s static `LearnerInput` / `LearnerKerb`, with the real `CarSim`. The probe asks the same ground queries as the
car's surface (`TileWorld.CarMayDrive`, with the car's `ReferenceY` set, so a bridge deck or the river bed under it answers), and the
game answers *unknown* where the coarse tile's ground and roads are not shown yet (`GameController.TileReady`): the guide never
pushes against road still streaming in. Which surfaces cars may not use comes from data the road graph already has: the OSM class of
a way (`RoadGraph.KindOf`: pedestrian, busway) and a flag on the junction / area polygons (`JunctionPatch.NoCars`: paths, railway
beds, pedestrian squares, set where `RibbonMesh` emits them). Only speed is taken away (the outward velocity, never a push outward
or a gain), so no launch; the pull eases per second and the kerb bisects the frame's own step, so 30 and 60 fps behave alike.

### Unity route top 10, merged between friends (2026-12-15, `tasks/plan_20261213_route_top10.md`)

```mermaid
flowchart LR
  FIN[GameFlow Finished<br/>not retired] --> GCT[GameController.TopTen]
  GCT -->|RouteKey r1:hash| TT[Core/TopTen<br/>Add · Merge · Rows]
  TT --> ST[TopTenStore] -->|TopTenCodec.Save| LS[(localStorage rally.top10)]
  GCT --> HUD[HUD top10Overlay<br/>finish list · SETTINGS > TOP 10 LISTS<br/>L plate for the own learner best]
  GCT -->|normal runs only| S[Session.SendTopTen<br/>t: top10]
  S -->|host relays to others| P[friends' Session.TopTenReceived]
  P -->|Merge, bounds checked| ST
```

One best normal run per player id (`rally.playerId`), sorted by time, date, player id, so the merge is commutative and idempotent
and every device ends with the same ten. The player's own best learner run lives beside the list (`TopTenRoute.Learner`), is never
merged or sent, and `TopTen.Rows` shows it as an unnumbered L row only while it beats their normal entry.

### Unity friends' routes: MY ROUTES shared in a room (2026-12-15, `tasks/plan_20261215_route_sync.md`)

```mermaid
flowchart LR
  MR[SavedRouteList.Changed<br/>or PeerJoin] --> GRS[GameController.RouteShare]
  GRS -->|RouteShare.Message<br/>names + two ends| S[Session.SendRoutes<br/>t: routes]
  S -->|host relays to others| P[friends' Session.RoutesReceived]
  P -->|RouteShare.Read, bounds checked| FR[FriendRoutes<br/>one list per sender, in memory]
  FR -->|Rows: once per route key,<br/>not in MY ROUTES| MAP[CHOOSE ROUTE<br/>FRIENDS' ROUTES · DRIVE · KEEP]
  MAP -->|KEEP| MR
```

### Unity TEAM: who is in the room, their health and where they are (2026-12-17)

```mermaid
flowchart LR
  CAR[own car: damage, stage metres, learner] -->|StatePacket hp, sd, ln<br/>optional keys, every 80 ms| S[Session]
  S -->|host relays, adds pg<br/>= guest's heartbeat round trip| O[other players' Session]
  HB[hb / hbr heartbeat] -->|PingMs| S
  O --> PI[PeerInfo.Apply<br/>Health, StageM, Learner, PingMs]
  PI --> TS[Net/TeamStatus.Build<br/>rows sorted: finished, furthest, slot]
  B[board: Session.Results] --> TS
  TS --> GT[GameController.Team<br/>4 Hz while shown]
  GT --> POP[TEAM popup: start screen TEAM / Y]
  GT --> MINI[teamMini while driving: Y, d-pad up, TEAM chip]
```

### Unity room sky: one time and weather for everyone in a room (2026-12-17)

```mermaid
flowchart LR
  HC[host: Sky.Choice, Sky.Utc,<br/>WEATHER, MET forecast, forced extras] -->|changed? twice a second| GR[GameController.RoomSky]
  GR -->|RoomSky: utc at host clock 'at',<br/>forecast slice| S[Session.SendSky<br/>t: sky on ctl]
  S -->|also late joiners / rejoins,<br/>re-anchored to now| G[guest Session.SkyReceived]
  HB[hb / hbr heartbeat] -->|ClockSync| G
  G --> AP[ApplyRoomSky: WeatherMode, Forecast,<br/>forced extras, no MET fetch]
  AP --> PIN[SkyAndTime.Pin<br/>re-pinned when off by > 0.5 s]
  PIN --> OUT[sun, moon, aurora, clouds, fog,<br/>precipitation, snow, winter road]
```

### Unity rooms: the door (2026-12-23, `tasks/plan_20261223_internet_multiplayer.md` step 2)

```mermaid
stateDiagram-v2
  [*] --> Connected: PeerJS data channel open
  Connected --> In: shows its pass (lost line)
  Connected --> Refused: removed, locked, full, NO less than 1 min ago
  Connected --> Knocking: wait
  Knocking --> In: LET IN (hello, pass, stage, sky)
  Knocking --> Refused: NO, or 2 min without an answer
  In --> Refused: REMOVE, or 3 faults in a minute
  Refused --> [*]: no + why, closed after 0.5 s
```

Before all this the player presses JOIN (a typed code, or the card a link opens); top 10 and saved routes go out after the `hello`. Every message, on both sides: `RallyPeer.hear` (≤ 64 KB, ≤ 20 levels, else a fault) → `Json` → `MessageGuard` (host) → `MessageCheck.Clean` → `Session`. While
knocking only the heartbeat is answered. Without a room server the WebRTC connection exists before the answer (IP addresses are visible). With one:

```mermaid
flowchart LR
  F[room.jslib find<br/>?server=, server.json] -->|welcome in 2 s| SRV[(room server)]
  F -->|none| PJS[PeerJS room, door above]
  G[newcomer: knock / join] --> SRV -->|knock| H[host: LET IN]
  H --> SRV -->|in + came| CALL[newcomer calls the host<br/>offer, answer, candidates through the server]
  CALL --> CONN[RallyPeer.conns: '' and ctl<br/>as with PeerJS] --> S[Session, MessageCheck, driving]
  SRV -->|left| X[hang up]
  SS[sessionStorage rally.place] -->|reload, lost line: back| SRV
```

### Unity friends' cars: lag (2026-12-23, `tasks/plan_20261223_internet_multiplayer.md` step 1)

```mermaid
flowchart LR
  CAR[own CarState] -->|x y z, vx vz, yaw rate| SND[Session.SendState<br/>adds q = sequence, at = host clock]
  HB[heartbeats] --> CS[ClockSync<br/>faster half of 16 replies] --> SND
  SND -->|80 ms, unreliable;<br/>the host passes it on| PUSH[GhostTrack.Push<br/>drops old and repeated ones]
  CS --> PUSH
  PUSH -->|at known| PRE[predict by age, ≤ 250 ms,<br/>blend 150 ms, snap over 8 m]
  PUSH -->|no at: JS, older build| OLD[120 ms behind, interpolated]
  PRE --> W[WireToWorld<br/>keeps it on our ground] --> V[GhostCarView, car contact, TEAM]
  OLD --> W
```

Nothing of the player's own car depends on it. The error and the jumps are measured by `LagTests` over `LagSim`, a seeded bad line between real `Session`s.

### Room server (`server/`, 2026-12-23, step 3a of `tasks/plan_20261223_internet_multiplayer.md`)

Built and tested, **not used by the released game yet**; the next web build uses it when it finds one ("Unity rooms: the door") and PeerJS (`peer.jslib`) otherwise. Node, one dependency (`ws`), settings from
environment variables only, so this PC, the LAN and later a rented machine run the same code. No driving data passes through it.

```mermaid
flowchart LR
  A[player A's browser] <-->|WebSocket /ws<br/>server/PROTOCOL.md| APP
  B[player B's browser] <-->|WebSocket /ws| APP
  A <-->|driving: WebRTC data channels, direct| B
  subgraph server["server/ (one process)"]
    CFG[config.js<br/>environment, .env, checked at start] --> APP
    APP[app.js<br/>origin, caps, message rate, /health, clean stop] --> MSG[messages.js<br/>one checked reader]
    MSG --> ROOMS[rooms.js, in memory<br/>code, ticket hash, knock, lock, remove, away 10 min]
    ROOMS --> RELAY[relay.js plug<br/>none · static · coturn]
    ROOMS --> LIM[limits.js<br/>tries per address, growing wait]
    APP --> LIM
    APP --> FILES[files.js, --lan<br/>/unity/ and /data/, ranges]
  end
  FILES -->|game build and map data| A
```

Handshakes pass only between members the host or a ticket let in. `rooms.js` has no sockets and no clock of its own; the tests give it a clock they can move.

### Unity friends' cars: starting grid and car contact (2026-12-15, `tasks/plan_20261215_car_contact.md`)

```mermaid
flowchart LR
  H[Host Session<br/>slot = join order, rejoin keeps it] -->|hello / join slot| G[GameController.OnSlot]
  RS[ResetToStart · stage loaded · OnSlot] --> PG[PlaceOnGrid<br/>StartGrid.Offset back, side<br/>walked back on RoadGraph]
  G --> PG
  TRK[peer GhostTrack<br/>predicted to now, packet ≤ 300 ms old] --> BOX[CarBox where it is drawn]
  CAR[own CarController.State] --> OV{CarContact.Overlap<br/>2D SAT}
  BOX --> OV
  OV -->|every frame| PUSH[PushOut by mass share<br/>closing speed share off]
  OV -->|new contact: ContactBook| IMP[CarContact.Impulse clamp 12 m/s<br/>CarController.ApplyCarHit<br/>CarDamage.Apply, learner none]
  IMP --> SB[Session.SendBump t: bump<br/>state channel]
  SB -->|host relays to 'to' only,<br/>Bump.Decode bounds, 0.2 s/peer| RB[other owner: OnBump<br/>equal and opposite, once per contact]
```

TO ROAD asks `PeerCarAt` and moves back a car length while a friend's car stands on the spot. No PhysX layer for ghosts: the
contact is pure C# (`Rally.Net`), so ProjectSettings stay untouched and EditMode tests cover it.

### Unity AI opponents, P0: one AI car on the stage (2026-12-19, `tasks/plan_20261218_ai_opponents.md`)

Debug only (`&opp=1` on a stage link; off without it). `Rally.Opponents` is a pure assembly (Core, Track, Vehicle): the
game draws it, EditMode tests drive it on bare grounds (`Tests/EditMode/Opponents`, real stage lines in
`Fixtures/race_routes.txt`). It is not an Actor kind (actors stay animals); it copies their contract: a pure sim, a separate view.

```mermaid
flowchart LR
  SR[Track.StageRoute<br/>stage line, RoadWalk grows it] --> PB[Opponents.PathBuffer<br/>ring of 2.5 m samples, ~1 km ahead<br/>one 500 m sector per frame]
  HW[roads.NearestCarRoad half width<br/>world.SurfaceAt] --> PB
  PB --> RL[RacingLine.Relax<br/>corridor half − car − 0.5 m]
  RL --> SP[SpeedProfile<br/>v = sqrt of mu·g·skill / kappa, top speed,<br/>gravel 120, crest sqrt g·R, braking envelope]
  SP --> DRV[RaceDriver<br/>pursuit steer, PI throttle, brake to the<br/>profile ahead, slip guard]
  DRV -- CarInput --> NEAR{WantPhysics<br/>≤ 300 m and loaded;<br/>kept to 400 m or in view}
  NEAR -- yes --> CS[CarSim.Step<br/>own CarState, CarSpec, damage<br/>ReferenceY, FootprintPush]
  NEAR -- no --> KIN[kinematic<br/>v += Accel up to the profile<br/>s += K·v·dt, pose on the line]
  CS --> OC[OpponentCar<br/>S, counters]
  KIN --> OC
  OC --> GC[GameController.Opponents<br/>after the player's car, FrameProbe opp]
  GC --> VIEW[garage prefab, no CarController<br/>paint, start number<br/>CarController.Pose]
```

- **Path.** `PathBuffer` resamples the stage line every 2.5 m (graded `Carriageway` heights) into a ring of 640 samples
  (from 120 m behind to ~1 km ahead) and builds one 500 m sector per `Advance` call, so a 50 km or endless stage costs
  nothing up front. The corridor half width is the drawn road's (`RoadGraph.NearestCarRoad`, NVDB widths) where the graph is
  loaded, else the stage's 2.25 m; the surface is the drawn road's, else the stage line's (gravel: the safe side).
- **Line and profile.** `RacingLine` relaxes every third sample toward its neighbours' midpoint inside the corridor (120
  passes, O(n)); `SpeedProfile` takes the curvature over ±7.5 m, the grip from `TyreGrip` × the car's own, the car's top
  speed, the gravel limit and crests (`ProfileCurvature.Radius` over ±10 m), then a backward braking pass at 55 % of the
  car's brakes. The player's tyres and the winter road at the player apply.
- **Driver.** `RaceDriver.Drive` returns a `CarInput` like `ScriptedDriver`: pure pursuit on the line (4 m + 0.5 s·v ahead)
  turned into a wheel angle with `CarSim.SteerAngle`, yaw-rate damping, a PI on the speed a moment ahead, the brake the
  deceleration to it needs, less throttle while sliding or spinning.
- **Near and far.** Physics (`CarSim.Step`, no PhysX; houses by `ISolidGround.FootprintPush`) within 300 m of the player on
  loaded ground, kinematic beyond 400 m or where the ground is not loaded, never handed over in view; the handover keeps the
  place on the line and the speed and picks the gear. The kinematic model is `OpponentCar.Accel` (CarSim's torque curve,
  power limit, grip and drag) up to the profile, × K = 0.97 (measured against the physics on the fixtures).
- **View.** A garage prefab of another kind than the player's, instantiated under an inactive holder and stripped of its
  CarController, audio, effects, exhaust, mud and damage visuals before it wakes, colliders off; paint by property block,
  a start number (white disc, seven-segment digits) on both doors and the roof. No contact, sound or HUD yet (P1).
- **Cost.** FrameProbe `opp` (`.opp.sim`, `.opp.view`); with `?probe` an `opp:` line every 10 s gives the average and p95
  per frame, the model and the counters (off-road metres, stuck seconds, handovers). Measured numbers: the plan's review.

### Unity AI opponents, P1: RACE against N AI cars (2026-12-20, merged 2026-12-22)

```mermaid
flowchart LR
  SS[start screen MODE / OPPONENTS / SKILL<br/>rally.mode · rally.opp · rally.skill<br/>link &mode= &opp= &skill= &len=] --> GC[GameController.Opponents<br/>ferry refusal · race length on endless]
  GC --> OR[OpponentRace<br/>Roster.Pick by the start · StartGrid · splits · finish / projected]
  OR --> RT[RaceTraffic.Decide per car<br/>follow · pass · block · courtesy]
  RT --> RD[RaceDriver<br/>SpeedCap · LatTarget]
  RD --> OC[OpponentCar<br/>CarSim near · kinematic far<br/>TO ROAD · DNF · red-light penalty]
  OC --> CT[OpponentContact<br/>AI–AI and player–AI]
  OR --> HUD[race box: place, gaps, km left<br/>name tags · result table]
```

- **Profile rule.** `SpeedProfile.Limits` takes the larger of the smoothed circle (±7.5 m, 5-tap mean) and the line's real
  sharp turn (`Turn`: chords 1 and 2 samples either side, counted from 20°, the sharpest of the sample and its neighbours),
  so a short tight corner is never read as a wide one; the braking envelope brakes back from it.
- **Rules equal for both.** TO ROAD +5 s out of view and > 60 m from the player; a red light run +10 s (a `RedLightWatch`
  per car where the signals are loaded). The table shows times with penalties.
- **Endless.** `OpponentRace.Length` (`&len=` km, 10) sets `FinishAt` on every car; the player finishes there too and
  drives on free. `RunToLine` estimates the rest at the car's average where the stage is not built that far yet.
- **Centre line.** `RoadLine` (the stage's points before `StageRoute.Make` simplifies them) gives `PathBuffer` its centre: where the
  stage line runs on the road the two metre counts are tied, between such places they are spread evenly. `FirstTurnBack` sets
  `OpponentRace.RoadEnd` on an endless stage, and `GameController.StageSeed` picks a variant of the seed without one where it can.
- **Machine and neighbours.** `GameController.OpponentLimits` (physics slots, draw range) reads the phone budget and
  `QualityLadder.Current` each frame. While `race != null`, `UpdateTraffic` disposes the road traffic (a closed road). No race in a
  friends room (P3). `OpponentRace.PlaceGrid` starts every car over (repaired, no penalties).
- **Survey.** `PreviewShots -previewRace SECONDS`: `race:` lines in bench.txt (off-road, stuck, recoveries, handovers, DNF, AI–AI impacts).

### Unity start: nothing before START ENGINE, stale pages, build stamp (2026-12-19, `tasks/plan_20261219_slow_start.md`)

```mermaid
flowchart TD
  OPEN[index.html opens<br/>window.rallyBuild first in head] --> VER{version.json?t=…<br/>no-store, 2.5 s}
  VER -->|other build, first time this tab| FRESH["location.replace(?fresh=…)<br/>sessionStorage rally.fresh"]
  VER -->|same · offline · no answer| LOADER[Unity loader: framework, wasm, data]
  LOADER -->|404 on Build/ · magic word · loader script| FRESH
  FRESH -->|reloaded page strips ?fresh| OPEN
  LOADER -->|second failure in this tab| MSG[reason + RELOAD on the loading screen]
  LOADER --> BOOT[GameController.Boot]
  BOOT -->|resume · ?bench · &qsweep · editor<br/>StartChoice.LoadsAtOnce| LOAD
  BOOT -->|everything else| WAIT[WaitForStart: start screen over<br/>World/StartBackdrop, nothing fetched]
  WAIT -->|CHOOSE ROUTE / saved / tourist pick| WAIT
  WAIT -->|START ENGINE / Enter| WHERE{StartChoice.Of}
  WHERE -->|route= · seed=| LOAD["LoadFromQuery(query, go)"]
  WHERE -->|drive= · at=| LOAD
  WHERE -->|nothing chosen| ASK[AskWhereNow: geo.jslib, 15 s<br/>LocatedStart.Decide]
  ASK -->|in Norway| HERE["LoadHere → LoadFromQuery(?drive=fix, here, go)"]
  ASK -->|refused · outside · no answer| OSLO["LoadFromQuery(query, go): Karl Johans gate"]
  LOAD --> READY[world ready: DropBackdrop, WorldReady → countdown]
  HERE --> READY
  OSLO --> READY
```

`Gameplay/StartChoice` holds the pure rules (what START loads, which starts load at once, the start screen's line);
`GameController.StartChoice` the wiring: `pendingQuery` is the stage START will load (null once any load began; `LoadFromQuery`
clears it), `LoadStage` turns a CHOOSE ROUTE pick into the pending choice while nothing is loaded, `StartEngine` with a pending
query calls `LoadChosenStart`, and `LoadFromQuery(..., go: true)` sets `GameFlow.StartWanted` after its `Reload`, so the countdown
starts at `WorldReady`. A guest in a friends room loads nothing at START (the host's route does). `OpenMap` creates the sources
when nothing is loaded yet (the pins snap through the router) and centres on the pending choice or Oslo. `World/StartBackdrop`
draws the picture on the CPU at most 960 px on the long side for the screen's shape (~0.1 s, once); `HudController.SetBackdrop`
puts it in `startBackdrop` under a lighter veil (`.startScreen.overBackdrop`) and `DropBackdrop` destroys it once the world is
ready. `GameController.LastView.cs` (2026-12-19) swaps in the previous drive's view: `ShowLastView` reads `ui:lastview` from the
IndexedDB `rally-cache` (the editor: the file cache), decodes the JPEG and replaces the generated texture; while driving
`Gameplay/LastViewRule` (20 s, then every 45 s, on the ground ≥ 30 km/h, camera out of tubes, no loading cap; and at a finish) has
`KeepLastView` render `MainCamera` once into a ≤ 960 px RenderTexture (no UI Toolkit in it), `ReadPixels`, `EncodeToJPG(80)` and `Put`. While a stage load waits, `LogLoadProgress` writes a `load:` line every 5 s (which wait of `LoadFromQuery` —
`loadWait` —, start-area tiles, per-type waits, `Http.Open` / `Done` / `Bytes`); the template's diagnostics keep the game's
`start:` / `stage:` / `location:` / `stream:` / `load:` lines with the steps and treat a `game:` step after "ready" as a start again.
`BuildWeb.StampBuild` writes the stamp into `index.html` and `version.json`; `unity/Tools/publish-web.sh` adds the previous
release's own build files to the zip for one more publish.

### Unity start where you are (2026-12-14, `tasks/plan_20261214_start_here.md`)

```mermaid
flowchart LR
  BOOT[START ENGINE, nothing chosen<br/>StartChoice.Of = Here, since 2026-12-19] --> ASK[AskWhereNow: geo.jslib getCurrentPosition<br/>low accuracy · 8 s · 5 min old ok · prompt 15 s]
  ASK -->|polled| DEC{LocatedStart.Decide<br/>in the route map's mask?<br/>other stage / room?}
  DEC -->|stay| OSLO[LoadFromQuery: Karl Johans gate]
  DEC -->|switch| HERE["LoadFromQuery(?drive=fix, here)"]
  DEC -->|stay / ignore| LOG[one LOG line, no coordinates]
  HERE --> SNAP[CreateRoute: StartSnap.Find<br/>RoadGraph.NearestCarRoad 1 → 2.5 → 4 km<br/>ground · deck · tunnel +60 m → right-hand lane]
  SNAP --> SETTLE[SettleHere: link + room frame = road spot]
  SETTLE --> PLACE[CarController.Place: free spot along the road<br/>houses · walls · posts · rails · tunnel walls<br/>never off a car surface MayStand]
```

The pure parts are `Core/LocatedStart` (what an answer means, coverage by rings, which road level) and `Gameplay/StartSnap` (the
nearest car road of a `RoadGraph`, in the right-hand lane through `Recovery.Pose`). `GameController.StartHere` wires them: since
2026-12-19 the browser is asked only when START ENGINE is pressed with nothing chosen (see the section above); the load generation
at the ask is remembered, so a stage picked meanwhile wins; a located load is an ordinary free-drive
`LoadFromQuery` with a `here` flag that keeps its coordinates out of the LOG, out of the address bar (`ShareLinks.Compose(...,
withStage: false)` for every link-less start) and, once the car's road spot is known (`SettleHere`), out of the room's route message
and SHARE (which takes the car's own spot). The same snap now serves every free-drive start and an `&at=` spot that is not on a car
surface (`TileWorld.CarMayDrive`). Coverage uses the route map's own mask (`WebGLTemplates/Rally/norway-outline.json`, fetched beside
`index.html`), so islands count and neighbouring countries do not; the ~1 km land outline + 3 km is the fallback.

### Unity GPS tracking mode (2026-12-26, `tasks/plan_20261226_gps_tracking.md`)

```mermaid
flowchart LR
  BTN[MODE: FOLLOW GPS + START ENGINE / &track=gps] --> WATCH[geo.jslib watchPosition<br/>high accuracy · only while seen · wakeLock]
  WATCH -->|"queue, 1 a second"| TAKE[GameController.UpdateGps<br/>true north → grid]
  TAKE -->|first| LOAD[LoadHere: free drive there]
  TAKE --> FILT[GpsFilter<br/>vague / stray / repeated out · standing still<br/>missing speed and course · plain position]
  FILT --> MATCH[GpsMatcher<br/>guesses along RoadGraph links<br/>branch at junctions · cost per fix · fade]
  MATCH -->|link chain, s, v| FOL[GpsFollower<br/>path + knots, drawn 1.2 s behind<br/>dead reckoning · catch-up · slide · jump]
  FOL -->|"pose per frame"| MOVE[CarController.Moved → CarMove<br/>drawn ground, wheels, gears, lamps]
  FOL -->|Jump| DARK[dark → place loads → light<br/>over 5 km: LoadHere again]
  FOL -->|Ahead 2.5 km| PRE[TileScheduler.SetPrefetchPath]
```

- **Matching** (`GpsMatcher`): up to 40 guesses, each on a directed `RoadLink` with its own distance and speed (a Kalman filter along the road). At a link's end a guess goes on into every link
  there, at a price for the turn, a one-way street the wrong way and closed roads. A fix costs each guess its sideways and lengthwise error and the course's, halved because a phone's error is not new
  each second; old costs fade 4 % per fix. A guess gets onto a road it is not joined to only by starting afresh there, at a price of 12: what keeps the car off a parallel road, a bridge
  over it or a tunnel under it. "No road" has a cost of its own. Candidates come from `RoadGraph.LinksNear`, one pass over the loaded links per fix.
- **Drawing** (`GpsFollower`): the shown guess's links are joined to the path the car is drawn on (`WayTo` finds the way after a gap); the car runs along that path towards where the fixes had it 1.2 s ago, never
  backwards, at most a little faster than the real one. The lane's line is averaged over ±5 m, so a corner is a turn. Whenever the line under the car changes, the difference is slid over in 1-4 s.
- **Moving** (`CarMove`): with `CarController.Moved` set there is no `CarSim.Step`, no PhysX and no learner guide; `CarSim.ChassisGround` and `UpdateVisual` at the road's own level (`ILayeredGround.ReferenceY`) stand it on the drawn deck, tube or street.
  `TrafficSim.MakeWay` keeps the traffic out of it.
- The pure parts and their numbers: `GpsTrackTests`, `CarMoveTests`; table in unity/README.md "Follow my GPS".

### Unity start screen, LOG bar and MENU (2026-11-20)

```mermaid
flowchart LR
    FLOW[GameFlow.PhaseChanged] -->|Loading / Intro| SS[HudController.ShowStartScreen:<br/>.menu on the HUD root hides the driving HUD,<br/>status line → startInfo]
    ESC[Esc key] --> BTM[GameController.BackToMenu]
    MENU[MENU button] -->|MenuClicked| BTM
    BTM -->|map open: close it; help open: close it| BTM
    BTM -->|Countdown / Racing / Finished| TM[ToMenu: ResetToStart + flow.ToMenu → Intro]
    FIN2[route finish: flow.Finish, then ContinueFree] -->|free drive on from the car,<br/>the stage put aside| FD[Racing, FreeDrive]
    FD -->|FinishStop: braked to a stand,<br/>the learner guide steers| CARD[FinishCardView: time card, paused]
    CARD -->|DRIVE ON| FD
    FD -->|R: ResetToStart restores the stage| CD
    TM --> SS
    SS -->|CHOOSE ROUTE, SETTINGS, SHARE, HELP, rooms| GC[GameController]
    GC -->|START ENGINE| CD[Countdown on the same stage]
    SCH[TileScheduler tiles + RoadGraph.HasTile] -->|CountStreaming every 0.25 s:<br/>start area while Loading, every wanted tile after| PB[LogWindow.SetProgress → LOG bar]
    LOG[RallyLog.Written WARN/ERR] -->|count while minimised| PB
```

The start screen is one column inside a ScrollView (min-height = viewport, so it centres when it fits and scrolls when
it does not). The panel scales with width and height alike (`RallyPanel.match` 0.5); `.narrow` (panel narrower than 900
units, phones in portrait) moves the HUD buttons under the clock and shrinks the car panel. The log window starts
minimised; F2 or a click on the LOG bar opens it. Since 2026-12-12 (`tasks/plan_20261212_startscreen.md`) each function has
one place: the start screen shows the chosen car (`carShown`, a click → `HudController.OpenSettingsAt("carBtn")`) and a
winter tyre notice (→ `tyresBtn`); car, tyres, TIME and the cache are SETTINGS rows only (`StartScreenTests` checks the UXML).

Speedometer (2026-12-12, `tasks/plan_20261212_speedo.md`): `HudController` inserts a `SpeedDialView` (Rally.UI) next to the
digital row inside `speedo` (with the 362 sign); the class `dialMode` on the HUD root picks the dial or the digital row,
`touch` (from `BrowserDom.TouchUi`) moves the dial between the thumb buttons (Hud.uss). The scale, sweep, easing and the
setting are pure (`Core/SpeedDial`, EditMode tests).

```mermaid
flowchart LR
  CAR[CarState speed / rpm<br/>CarSpec TopSpeed, Redline] --> HF[HudFrame]
  HF --> HC[HudController.Show]
  HC -->|dialMode| SD[SpeedDialView.Set<br/>SpeedDial.Ease needle]
  SD --> FACE[face: Painter2D ticks, rpm track, gear box<br/>repainted on resize / scale]
  SD --> NEEDLE[needle layer: rpm arc, needle, hub<br/>repainted when it moves]
  SD --> LBL[Labels: numbers, km/h, gear]
  SET[SETTINGS SPEEDOMETER<br/>localStorage rally.speedo] --> HC
```

Tilt steering (2026-12-13, `tasks/plan_20261213_tilt_steering.md`): SETTINGS > STEERING: TILT on a touch screen with a
motion sensor. `Plugins/WebGL/tilt.jslib` keeps one `deviceorientation` listener (on iOS `requestPermission()` on the next
touchend / click, since Unity handles taps a frame later, outside the gesture); `Vehicle/BrowserTilt` reads it;
`GameController.Tilt` turns it into `TouchInput.TiltSteer` through the pure `Core/TiltSteer` (roll of the screen's horizontal
axis for any screen rotation, deadzone, full lock, neutral, smoothing; EditMode tests), re-centres at GO and on
`HudController.SpeedoTapped`, and falls back to BUTTONS on a refusal or when no reading has come within 3 s. `CarController` adds the value to
its steer like a gamepad stick. `HudController.TiltMode` sets `.tilt` on the HUD root: `.buttonsPad` (◀ ▶ BRAKE GAS DRIFT)
hidden, `.tiltPad` (big BRAKE, DRIFT, big GAS) shown.

```mermaid
flowchart LR
  DO[deviceorientation<br/>beta, gamma] --> JS[tilt.jslib<br/>window.__rallyTilt]
  SO[screen.orientation.angle] --> JS
  JS --> BT[BrowserTilt.Read]
  BT --> GT[GameController.UpdateTilt<br/>fallback to BUTTONS]
  GT --> TS[TiltSteer.RollDeg / Update<br/>deadzone, 25° lock, neutral]
  TS --> TI[TouchInput.TiltSteer]
  TI --> CC[CarController input.Steer]
  GT -->|TiltMode| HUD[Hud .tilt: BRAKE left, GAS right]
  HUD -->|SpeedoTapped| GT
```

Steering-wheel force feedback (2026-12-13, `tasks/plan_20261213_wheel_force.md`): SETTINGS > WHEEL FORCE / CONNECT WHEEL FORCE.
The Gamepad API (pad.jslib, `WheelInput`) still reads the wheel; the forces go the other way over WebHID. `GameController.WheelForce`
reads the car each frame without touching its physics (speed, the front tyres' slip angle `atan2(vR + a·yawRate, vF) − steerAngle`
as in CarSim's two-axle model, surface, airborne, `Crash`, `LandingImpact` on touch-down, a front wheel's compression jump) into the
pure `Core/WheelForceModel` (spring by speed, aligning torque that fades past the tyres' peak, surface texture, jolts, recentre,
level caps; EditMode tests), and hands spring and constant force to `Vehicle/BrowserWheelForce` → `Plugins/WebGL/ffb.jslib`. The
jslib opens only 046d:c266 / c267 (a granted one at start, `requestDevice` from CONNECT, or on the next click when the browser wants
a fresh gesture), switches a PlayStation-mode wheel to PC mode (report 0x30), encodes Logitech's classic 7-byte commands as
`hid-lg4ff.c` does (spring `fe 0d … / 14`, constant `11 08 x 80`, stop `f3`), sends at most ~60 reports a second and only on change, and
on pause (`RallyFfbSafe`), a hidden tab and `pagehide` stops every force and leaves a moderate spring on.

```mermaid
flowchart LR
  CS[CarController.State<br/>speed, VF/VR, yaw rate, steer angle,<br/>surface, Crash, landing, compression] --> GW[GameController.UpdateWheelForce<br/>paused / OFF: Safe]
  GW --> WM[Core/WheelForceModel.Step<br/>spring, aligning torque, texture, jolts, caps]
  WM --> BW[BrowserWheelForce.Set]
  BW --> FJ[ffb.jslib<br/>encode lg4ff, rate limit, only on change]
  FJ -->|navigator.hid sendReport| G923[G923 PC mode 046d:c266]
  SET[SETTINGS WHEEL FORCE<br/>localStorage rally.wheelforce] --> GW
  CON[CONNECT WHEEL FORCE] -->|requestDevice| FJ
  PAGE[visibilitychange hidden / pagehide] -->|stop + safe spring| FJ
```

### Time of day and the light (Unity, 2026-12-09)

```mermaid
flowchart LR
  PICK[TIME picker popup<br/>UI/TimePickerView: seasons · months · day · 24 h strip] -->|Core/TimePicker.Compose / Quick| TC
  TC -.->|TimePicker.Day: sun samples, sunrise / sunset,<br/>midnight sun / polar night| PICK
  MENU[share link &t=, typed date] --> TC[TimeChoice<br/>Now / Dawn / Noon / Dusk / Night / chosen]
  TC -->|resolved at the start point,<br/>then real time| SAT[SkyAndTime]
  SAT --> SP[SunPosition.At<br/>NOAA + refraction · OsloTime]
  SP --> SL[SceneLook.Evaluate<br/>pure] --> SS[SceneState]
  SS --> SAT
  SAT --> SUN[sun light · shadows]
  SAT --> AMB[trilight ambient · reflections]
  SAT --> FOG[fog colour → valley fog too]
  SAT --> SKY[_SunDir · _SunColor · _SkyDay → Rally/Sky]
  SAT --> EXP[post exposure, own Volume]
  SS -->|SceneState.Current.HeadlightBeams| CE[CarEffects headlight spots]
```

TIME picker (2026-12-11): `HudController.ShowTimePicker` opens `timeOverlay` (Hud.uxml frame, the rest built by
`UI/TimePickerView`); each pick is raised at once (`Picked(osloLocal, final)`, `QuickPicked(mode)`) and `GameController.Time`
turns it into a `TimeChoice` (`Core/TimePicker.Compose` / `Quick`), calls `ChooseTime` (SkyAndTime.Choose, winter refresh next
frame, the address bar via the share code) and fills the popup back (`TimePickerView.Show`: summary, `TimePicker.Day` cached
per date and place). The popup pauses like SETTINGS and has the keys while open (`HandleKeys` returns early).

Headlights (2026-12-10): `CarEffects` sets its two spot lights from `Core/HeadlightBeam` (dipped / high: intensity, range,
cone, aim; `HeadlightRule` picks the beam) and publishes the shaping (`_RallyHeadlight`, `_RallyHeadlightCut`). Every world
shader (Road, TerrainClipmap, Verge, Sign, House, Tree, Fur, Tunnel) adds the lights through `Shaders/AdditionalLights.hlsl`,
which treats each spot light as a headlight: falloff 1/(1+(d/(range/3))²), a smooth end from 70 % of the range, softened
Lambert (wrap 0.35), a cut above the beam axis; point lights stay physical. `HeadlightBeam.Lit` is its C# twin (tests).
Car paint (URP Lit) keeps Unity's 1/d², equal at 20 m. What glows on the car itself is `CarLamps` (2026-12-26: lenses, glows, one draw a car;
`GameController.CarLamps` for the player, opponents and friends).

SkyAndTime is the only writer of these; SkyBinder only assigns the skybox and scrolls the clouds (with the weather's wind).
Seasons (phase 3) of `tasks/plan_20261209_seasons_daylight_weather.md` come in as a further input of `SceneLook.Evaluate`.

### Weather and clouds (Unity, 2026-12-09)

```mermaid
flowchart LR
  SET[SETTINGS WEATHER · link &w= · localStorage rally.weather] -->|link wins over saved| GW[GameController.Weather<br/>WeatherMode]
  GW -->|LIVE and scene time within reach:<br/>one GET per area and hour| MET[Geo MetForecast<br/>api.met.no Locationforecast complete<br/>lat/lon 2 decimals, no headers]
  MET <--> GC[(GeoCache kind weather<br/>key URL#UTC hour, compact JSON)]
  MET -->|Forecast steps| SAT[SkyAndTime]
  GW -->|WeatherMode| SAT
  SAT --> RES[WeatherChoice.Resolve<br/>chosen &gt; forecast at the time &gt; SeasonClimate]
  RES -->|eased ~2 s| SL[SceneLook.Evaluate sun, palette, weather<br/>CloudLook.From]
  SL --> SS[SceneState: sun ×Direct, shadows ×Shadow,<br/>grey ambient and fog, FogDensityScale, exposure]
  SS --> SAT
  SAT --> SKY[_Clouds, _Clouds2 → Rally/Sky<br/>cumulus / stratus deck, cirrus, veil]
  SAT --> FD[RenderSettings.fogDensity → TileScheduler.HorizonFor]
  SS -->|wind| SB[SkyBinder cloud scroll]
  SAT -->|Weather mm/h, symbol, temp, wind| PR[Core/Precipitation.Look<br/>kind · intensity · fall · drift]
  PR --> PV[Presentation/PrecipitationView<br/>one static quad mesh, Rally/Precip<br/>wrapped around the camera in the vertex shader]
  SL -->|+ Precipitation.FogThickening| SS
```

All the rules are pure and tested in Core (`Weather.cs`, `CloudLook` in `SceneLook.cs`); the fetch is the only network part and
falls back to the season's climate (no forecast, failed request, breaker open for 60 s after a failure, date out of reach).
Precipitation (2026-12-15, `tasks/plan_20261215_precipitation.md`): `WeatherState.PrecipMmH` and `Phase` (MET `symbol_code`
of next_1_hours / next_6_hours, kept in the compact cache) give `Precipitation.Kind` (symbol, else temperature) and `Look`;
`PrecipitationView` (on the Sky object, added by GameController.Weather) draws up to 12 000 quads in one call — each quad a seed
in a box (26 × 16 × 26 m rain, 22 × 12 × 22 m snow) the shader wraps around the camera and moves by the accumulated fall and
drift, so the CPU only sets six globals a frame. Hidden when `SkyAndTime.Sheltered` (tunnels); 40 % of the drops below full
resolution on the QUALITY ladder. RAIN / SNOW presets and `&precip=` (debug) go through `Precipitation.Force`. The wet road
reads the same `Sky.Weather` (GameController.RoadsideWinter → `_RoadWeather.x`).

**Drifting snow** (2026-12-31, `tasks/plan_20261230_drifting_snow.md`): `Core/SnowDrift` (pure: wind threshold by the days since snowfall, loose snow by
temperature and rain, open land by crown cover and town) → `GameController.SnowDrift` (once a second the strength, each frame `_DriftSnow`, `_DriftSnowWind`,
`_DriftSnowOff`: the threads' frame along and across the wind, from the origin's UTM in doubles) → `World/Shaders/SnowDrift.hlsl`, called at the end of
TerrainClipmap, Road and the ice of Water: colour only, so nothing lies over the car. `Presentation/SnowVeilView` (Rally/SnowVeil) adds ribbons near the ground
round the camera: one mesh, one draw, the ground's height in a 64 × 64 texture filled by at most 48 `HeightAt` a frame. Snow detail off or a touch
screen: fewer noise samples and a third of the ribbons; below full resolution no ribbons.

**Look against photos** (2026-12-14, `tasks/report_20261214_scenic_compare.md`): `SceneLook` post exposure = max(night rule,
day adaptation of the key light against a clear noon, ≤ 2.7 stops, off below −9°); `SkyDim` only against the night part.
`AirLook.HeightFogThin(weather, groundFog)` → global `_RallyHeightFogThin` scales the style's height fog in TerrainClipmap,
TerrainFar and Foliage.hlsl (0 when unset = old look). `GroundFog.Amount(w, sun, utc, lat, lon)` adds the night's seeded draw
(`Formed`), caps (`MaxAmount`, `MaxAlpha`) and the draw reach (`ReachM` → `_GroundFogReach`).

**Ground fog** (2026-12-11, `tasks/ground_fog_20261211.md`): `Core/GroundFog.Amount` (pure: wind, rain, MET relative humidity,
cloud, solar hour and sun height, season, water − air temperature) gives a land and a water amount; `World/GroundFogField`
builds an 8 km RGBA-half texture around the car in steps from the coarse tiles (DTM, LandcoverSplat cover class: bog, field,
water, valley-ness, pool base, thickness); `Presentation/GroundFogRender` injects one full-screen pass
(`Resources/GroundFog/GroundFog.shader`) before post-processing via `beginCameraRendering`, reading the depth texture and
integrating an exponential layer along each view ray. `GameController.GroundFog` ties them together (`&fog=`, debug line).

```mermaid
flowchart LR
  W[SkyAndTime.Weather + sun] --> GF[Core GroundFog.Amount<br/>land, water 0..1]
  T[TileWorld coarse tiles<br/>Base DTM + Cover class] --> FF[World GroundFogField<br/>256² × 32 m, built in ~40 steps]
  GF --> GC[GameController.GroundFog<br/>globals _GroundFog*]
  FF --> GC
  GC --> P[GroundFogRender pass<br/>depth → ray → optical depth]
```

### Winter roads, tyres and the SETTINGS menu (Unity, 2026-12-09)

```mermaid
flowchart LR
  DATE[scene date · SkyAndTime.Utc → OsloTime] --> WR[WinterRoads.At<br/>pure, Core]
  POS[car position<br/>latitude · height] --> WR
  BIO[Bioclimate section O2/O3<br/>= oceanic coast] --> WR
  WR -->|Bare / PackedSnow / Ice<br/>once a second| GC[GameController.Settings]
  SET[SETTINGS menu · start-screen notice opens it on TYRES<br/>localStorage rally.tyres · link &tyres=] -->|Summer / Winter / Studded| GC
  GC -->|CarController.Winter, .Tyres → CarInput| SIM[CarSim.Step]
  SIM --> TG[TyreGrip.Apply<br/>Mu × · Brake × · Loose +]
  GC --> HUD[HUD road hint<br/>PACKED SNOW · WINTER TYRES]
```

`WinterRoads.At(date, lat, height, coastal)` is a climate guess (plan §3.1: a snow season window centred on 15 February,
longer north and high, shorter on the oceanic coast, ×0.8 for roads; from mid-February `SpringDays(lat)` shorter in the
south, 2026-12-12, the same for the ground's `SnowCover`); there is no weather input yet; the road's winter maintenance class
(`WinterRoads.ClassFor`) and drawn snow came later (2026-12-10/12, see "Road look" in unity/README-world.md). `TyreGrip` is the only place the tyres touch the physics: on a wintry road asphalt and
gravel alike take the asphalt grip × `Mu`, the brakes (21 m/s², not grip-limited on a summer road) × `Brake`, and the
surface's looseness + `Loose`; a bare road is the old physics bit for bit (studs: ×0.97 grip, ×0.92 brakes on dry
asphalt). The SETTINGS overlay (`Hud.uxml settingsOverlay`) is a column of value buttons (`settingValue`) that raise
`HudController.SettingStep(name, dir)`; GameController.Settings.cs maps each name to the existing action (gearbox,
sliding, time, car, tyres, camera, debug, sound, pedals) and refreshes the rows; the overlay pauses like the help.

