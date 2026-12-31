# Retro Norway Rally

A browser arcade rally game on real 1 m Norwegian terrain: the bundled
Preikestolen (Lysefjorden) DTM from Kartverket, plus on-demand worlds generated
anywhere in Norway straight from the national height model. Low-poly
PS1-style visuals, drift-heavy arcade physics, generated rally stages, and
real-road routing through OSRM from the CHOOSE ROUTE screen (start screen button, or click the minimap).

**Grand Tour Norway (Unity):** [install Unity and run the game on Linux](unity/README.md#install-unity-and-run-the-game-on-linux)
The Unity version drives under the real sun of the start point at the real time now (dusk and night with headlights);
TIME in SETTINGS opens a date and time picker: the months in their seasons, the day, and a 24-hour strip with the sun, sunrise and sunset, plus dawn, noon, dusk and night ([details](unity/README.md#time-of-day)). Its clouds,
light and fog follow the MET Norway forecast for the start point, or the sky you pick with WEATHER in SETTINGS (clear … overcast,
fog; `&w=` in the link) ([details](unity/README.md#weather)). In winter
the roads there are packed snow or ice by date and place, and the tyres you pick in SETTINGS (summer, winter, studded;
`&tyres=` in the link) decide how far you slide and stop ([details](unity/README.md#settings-winter-roads-and-tyres)).
Its start screen shows the car you drive (chosen in SETTINGS, like the tyres and the time) above CHOOSE ROUTE and
START ENGINE, with SETTINGS, SHARE and HELP under them ([details](unity/README.md#cars)), over a view from your last drive
(kept in the browser; a generated fjord picture before the first drive).
**MODE: FOLLOW GPS** on the start screen (beside FREE and RACE) is for a passenger in a real car: the game's car goes where the phone or tablet goes ([details](unity/README.md#follow-my-gps-2026-12-26)).
The JS version keeps its fixed afternoon light.

## Data sources

Everything in the world is built from open data about the real Norway. "Bundle" = baked once into the map data bundle on
GitHub Pages (`/data/`, `bake/`), then cached in the browser; "live" = asked when needed (cached too, where it makes sense);
the game falls back to an estimate or a default when a live service does not answer.

| What in the game | Source | Licence | How |
|---|---|---|---|
| Terrain heights (1 m along the route, coarser around) | **Kartverket** Nasjonal høydemodell DTM 1 m (WCS), DTM 10 (coarse) | CC BY 4.0 | bundle (coarse; the fine ground near the roads where it is baked, `bake/bake_fine.py`) + live (1 m, elsewhere) |
| Torghatten's ground round the hole (640 × 640 m, 4 m), 2026-12-18 | **Kartverket** Nasjonal høydemodell DTM 1 m (WCS, fetched once) | CC BY 4.0 | in the build (`Resources/Rock/TorghattenGround.bytes`, 51 KB) |
| Building heights and roof shapes, tree canopy (2026-12-17: TEST bundle only, central Oslo and Lillehammer; not published) | **Kartverket** Nasjonal høydemodell DOM 1 m (surface model) minus DTM 1 m (WCS) | CC BY 4.0 | test bundle (layer `osmh`, group `canopy`) |
| Building types (house, terrace, block of flats, shop, office, farm, church …), shops on the ground floor, units, SEFRAK and listed flags (2026-12-20: all of Norway, 3.75 million buildings, 91.9 % of the bundle's) | **Kartverket** Matrikkelen – Bygningspunkt (Geonorge), joined to OSM by `ref:bygningsnr` (`bake/bake_building_types.py`) | CC BY 4.0 | bundle |
| Place names (route search, postcards later) | **Kartverket** stedsnavn (Sentralt stedsnavnregister) | CC BY 4.0 | bundle + live search |
| Roads, streets, tracks, bridges, tunnels, buildings, water, land use, railways | **© OpenStreetMap contributors** (Overpass API mirrors) | ODbL | bundle + live |
| Sights: viewpoints and attractions, wind turbines, masts, towers, lighthouses, dams, waterfalls, cliffs, bus stops and shelters | **© OpenStreetMap contributors** (Geofabrik extract of 2026-12-08, bundle group `poi`) | ODbL | bundle |
| Road widths and surfaces, signs, speed limits, street lights, traffic lights, speed cameras, wildlife danger stretches, National Tourist Routes (Unity: made in advance, `bake/make_tourist_routes.py`), central barriers (Rekkverk, Midtdeler) | **Statens vegvesen NVDB** API Les v4 | NLOD | bundle + live (central barriers: bundle only) |
| Emergency stations, emergency exits and hydrants in tunnels (Unity, 2026-12-27) | **Statens vegvesen NVDB** API Les v4: Nødstasjon (500), Nødutgang (801), Hydrant (209) | NLOD | in the build (`bake/gen_tube_objects.py` → `Geo/Signs/TubeObjectTable.g.cs`, 45 kB) |
| Large bridges: kind, main span, width and the road's surveyed heights on them (2026-12-24, 360 bridges; tower heights of five from Wikipedia, Structurae and arkitekturguide.uit.no, the rest a rule by the span) | **Statens vegvesen NVDB** (Bru, Stigning, Kurvatur); axes **© OpenStreetMap contributors** | NLOD; ODbL | in the build (`bake/gen_bridges.py` → `Roads/BridgeTable.g.cs`) |
| Road webcam stills (at speed cameras) | **Statens vegvesen** DATEX II CCTV (open WFS) | NLOD | live |
| Forest: species, crown cover and top height | **NIBIO** Skogressurskart SR16 (WMS) | NLOD | bundle (`bake/bake_cover.py`, 2026-12-22); live only where the bundle has no cell (the JS game: live) |
| Verge plants by region; the coast and mountains of the birds beyond the loaded map (2026-12-17) | **Artsdatabanken / Miljødirektoratet** bioclimatic zones and sections | NLOD 2.0 | bundle |
| Where and when each bird species lives: numbers of records by month and part of the country, 2010–2026 (2026-12-25; counts only, no records) | **GBIF.org** occurrence counts, 25 December 2026: **Artsdatabanken / BirdLife Norge** Artsobservasjoner (doi 10.15468/zjbzel, CC BY 4.0, 84 %), Cornell Lab eBird (10.15468/aomfnb, CC BY 4.0), Fuglevennen.no (10.15468/tzw76a, CC BY-NC 4.0), bird observatories at Lista and Jomfruland (10.15468/ypvh2c, CC BY 4.0) and others | CC BY 4.0, 6 % CC BY-NC 4.0 | rules in the code (`BirdRules.Range.cs`, `BirdRangeTests.cs`) |
| Reindeer herding areas and seasonal pastures | **Landbruksdirektoratet** (Reindrift) | NLOD | bundle |
| Wild reindeer areas, carnivore management areas (bear, wolf) | **Miljødirektoratet** | NLOD 2.0 / NLOD | bundle |
| Protected areas — national parks, nature reserves, bird sanctuaries, landscape protection areas: more birds and animals there (2026-12-21) | **Miljødirektoratet** Naturbase, Naturvernområder (ArcGIS REST, fetched once) | NLOD 2.0 | bundle (`wildlife/areas.gtwa`, layer `protected`) |
| Where, when and how the hidden night singers sing: corncrake, spotted crake, water rail, grasshopper warbler, thrush nightingale, sedge warbler, nightjar (2026-12-26, Unity): read, rules written in code; region and kind of ground only, no finds or nest places | **Store norske leksikon** (snl.no, the seven articles), **BirdLife Norge** (NOF reports 2-2010, 2-2015 and 1-2016: numbers by county), **Wikipedia** (how far and how long they sing) | facts only | in the build (`NightSong.cs`) |
| Where the owls live, by region, habitat and numbers of pairs (2026-12-25, Unity): read, rules written in code; no finds or nest places | **Store norske leksikon** (snl.no, the owls' articles), **BirdLife Norge** (NOF reports 2020-4 on the eagle owl and 2023-4 on the Ural owl), no.wikipedia | facts only | in the build |
| How the females of ducks and songbirds and the wing ends of birds of prey look (2026-12-25, Unity): read, models built in code | **Wikipedia**, the species' articles (en.wikipedia.org) | CC BY-SA 4.0 (facts only, no text or pictures) | in the build |
| The 25 bird watching sites (2026-12-25, Unity): each site's kinds of birds and their months | **GBIF.org** numbers of records within 3 km by species and month, 2010–2026, asked 25 December 2026 (mostly **Artsdatabanken / BirdLife Norge** Artsobservasjoner, CC BY 4.0; about 6 % of Norway's bird records there are CC BY-NC 4.0) | CC BY 4.0 / CC BY-NC 4.0, counts only, no records | in the build (`BirdRules.Places.cs`) |
| Which kind of tree stands where: range, height limit, ground and autumn colour of 11 trees (2026-12-26, Unity): read, rules written in code | **Store norske leksikon** (snl.no, the trees' articles), **NIBIO** (nibio.no, the tree pages), **Universitetet i Oslo** (mn.uio.no, autumn colours) | facts only | in the build |
| Where mountain heath comes down to the shore in the north (2026-12-26, Unity): an 8 km grid worked out from the wood on the low ground and the climate zones | **NIBIO** SR16, **Artsdatabanken / Miljødirektoratet** bioclimatic zones, **Kartverket** heights, outline of Norway **© OpenStreetMap contributors** | NLOD, CC BY 4.0, ODbL | in the build (`heathline.bytes`, `unity/Tools/bake_heathline.py`) |
| The bird sites' facts, viewpoints and starts (2026-12-25, Unity) | **Wikipedia** (Norwegian, the sites' articles), **NIBIO** "Fugleturisme" fact sheets for Finnmark, **Statsforvalteren**, **Miljødirektoratet** (wetland visitor centres), birdingplaces.eu; car parks, bird towers and roads **© OpenStreetMap contributors**, names **Kartverket** stedsnavn, starts **OSRM** | facts only; ODbL, CC BY 4.0 | in the web page (`birdsites.json`) |
| Glaciers | **NVE** glacier inventory 2018–19 (Bre2) | NLOD | bundle |
| Place names on the status line: towns, villages, cities, city districts and suburbs (2026-12-21) | **© OpenStreetMap contributors** (Geofabrik extract, `place=*` nodes and areas, Oslo's bydeler `admin_level=9`) | ODbL | bundle |
| Norway's land borders and economic zone (route map), and where roads cross the border (closed booms, 2026-12-27) | **© OpenStreetMap contributors** (Geofabrik extract) | ODbL | bundle |
| National outline (JS game map) | **geoBoundaries** | CC BY 4.0 | bundled file |
| Weather: clouds, fog, temperature | **MET Norway** Locationforecast (api.met.no) | CC BY 4.0 | live (season climate when offline) |
| Routes between START and FINISH | **OSRM** (router.project-osrm.org, in the Unity game routing.openstreetmap.de when it does not answer; foot / bike: routing.openstreetmap.de) on OpenStreetMap data | ODbL data | live |
| The National Tourist Routes' driving lines and the starts of the sights (2026-12-24, Unity) | **OSRM** on **© OpenStreetMap contributors** data, asked once along **Statens vegvesen NVDB** 777 and 770; end names **Kartverket** stedsnavn; the sights' facts Wikipedia, their places OpenStreetMap | ODbL, NLOD, CC BY 4.0 | in the web page (`tourist/`, `sights.json`) |
| Route map tiles (CHOOSE ROUTE) | **OpenStreetMap** tile server, drawn with Leaflet | ODbL / CC BY-SA tiles | live |
| Stars | **Yale Bright Star Catalogue**, 5th ed. (Hoffleit & Warren 1991, NASA HEASARC) | public, credited | in the build |
| Marinas, harbours, slipways and their piers, berth capacity (boats, 2026-12-16) | **© OpenStreetMap contributors** (extract of 2026-12-07, `bake/bake_harbours.py`) | ODbL | in the build (`Resources/Boats/Harbours.bytes`) |
| Car ferry lines kept clear of boats | **Statens vegvesen NVDB 770** Ferjesamband | NLOD | bundle (global) |
| Famous landmarks' 3D shapes (Nidarosdomen, Akershus, Ishavskatedralen …): building:part outlines and heights, city walls | **© OpenStreetMap contributors** (extract of 2026-12-08), reviewed and corrected from SNL, Wikipedia and reference photos | ODbL | in the build (code: no download, nothing fetched at run time) |
| Ruins, fortresses and rest stops (2026-12-31: Margaretakirken, Steinvikholm, Kongsvinger, Tautra, Lysekloster, Ureddplassen, Hellåga, Gulldassen, Flotane, Akkarvikodden, Strømbu): outlines, city walls, houses | **© OpenStreetMap contributors** (extract of 2026-12-08); measures from Wikipedia and lokalhistoriewiki.no; heights of Ureddplassen, Hellåga, Flotane and Strømbu from **Kartverket** DOM 1 m and DTM 2 m (hoydedata.no) | ODbL; facts; CC BY 4.0 | in the build (code: no download, no height data) |
| Heights of Akershus festning, its ramparts and towers, of the Royal Palace (2026-12-27) and of the ramparts of Fredriksten and Vardøhus (2026-12-31) | **Kartverket** Nasjonal høydemodell DOM 1 m and DTM 1 m (hoydedata.no) | CC BY 4.0 | in the build (a table of measured heights, `bake/measure_landmarks.py`; no height data) |
| Nature sites (2026-12-24): the lines of 15 named waterfalls, walkways and platforms of the lookouts, three buildings' footprints | **© OpenStreetMap contributors** (extract of 2026-12-08, `bake/bake_nature.py`); heights, drops and sizes checked against Wikipedia; widths and materials by eye from photographs on Wikimedia Commons (looked at, none in the game) | ODbL | in the build (code) |
| Nature sites: the ground at eight cliffs (Preikestolen, Trolltunga, Kjerag, Trollveggen, Besseggen, Geirangerfjorden, Vettisfossen, Mardalsfossen) | **© Kartverket** DTM 10 (Terrengmodell 10 m) | CC BY 4.0 | in the build (`Resources/Nature/Ground.bytes`, 185 KB) |
| Vigeland installation, Frognerparken (2026-12-17): gate, bridge, fountain, plateau and Monolith outlines, 121 sculpture positions, 376 mapped trees, park paths | **© OpenStreetMap contributors** (extract of 2026-12-08, `bake/gen_vigeland.py`), figures from no.wikipedia "Vigelandsanlegget" | ODbL | in the build (code: `VigelandPark.Data.g.cs`) |
| Ground colour calibration (no imagery in the game): median surface colour per land class, region and month | **Contains modified Copernicus Sentinel data 2023–2025** (Sentinel-2 L2A, read as small windows from Element84 Earth Search), classes from SR16 © NIBIO and © OpenStreetMap contributors | Copernicus open licence (attribution) | offline tool `bake/s2cal/`, nothing shipped |
| International car ferries: Fjord Line Bergen–Stavanger–Hirtshals–Kristiansand timetable and quays | **Entur** national timetable (Journey Planner v3) | NLOD | live (one small query per day, cached), a bundled table checked 2026-12-16 as fallback |
| Passenger trains (2026-12-26): stations, minutes and days of an ordinary week (11–17 January 2027) | **Entur** NeTEx per operator (Vy, SJ Nord, Flytoget, Go-Ahead): *Inneholder data under Norsk lisens for offentlige data (NLOD) tilgjengeliggjort av Entur AS* | NLOD 2.0 | in the build, made small and approximate (`bake/bake_trains.py`, 37 KB) |
| The tracks they run on: line, bridges, tunnels, level crossings; heights | **© OpenStreetMap contributors** (extract of 2026-12-18); **© Kartverket** DTM 10 | ODbL; CC BY 4.0 | in the build (`bake/bake_rail_lines.py`, 147 KB compressed); the drawn tracks themselves come with the roads |
| Trains' colours and shapes | read by eye from dated photographs on Wikimedia Commons (2018–2026; none in the game), listed per type in `World/Trains/TrainSets.cs`; no logos or operators' names on the trains | – | in the build (code) |
| International car ferries: Color Line Oslo–Kiel and Larvik–Hirtshals, DFDS Oslo–Copenhagen sailing times | the operators' published sailing pattern (colorline.com, dfds.com; Larvik times via openferry.com / directferries), not open data, flagged for review | facts, no copied material | in the build (a small reviewed table in code); sea lanes from Kartverket DTM 10 sea cells |
| Runway ends of the big airports | **© OpenStreetMap contributors** (`aeroway=runway`, 2026-12-21), in `Runtime/Core/AirportTraffic.cs` | ODbL | in the build |
| Sun and moon positions, moon phase | computed (astronomical formulas) | — | in the game |
| Friends rooms (signalling only) | public **PeerJS** server | — | live |

Planned (2026-12-13, `tasks/plan_20261213_data_sources.md`): Hjorteviltregisteret (moose and deer activity near roads),
seNorge snow depth (live), NIBIO AR5 and NiN nature types (fields, bogs, heath), Riksantikvaren cultural heritage (stave churches). Each is listed here once it is used.

## Repository layout

- `legacy-js/` — the live Three.js game (this README describes it). All
  `npm` commands below run inside that folder.
- `unity/` — **Grand Tour Norway**, the Unity 6 / WebAssembly rewrite in progress (GPU clipmap
  terrain, compute carving, URP, WebGPU-first, PhysX collisions, damage,
  animals and pedestrians, endless stages). See [unity/README.md](unity/README.md).
  Plan: `tasks/plan_20261116_unity.md`. Car models: `unity/docs/car-models.md`.

- `server/` — the room server for driving together over the internet and at home (2026-12-23, step 3a of
  `tasks/plan_20261223_internet_multiplayer.md`): rooms, invite links, knocking. Runs on this PC or the home network.
  **The released game does not use it yet.** See [server/README.md](server/README.md).

## Run it

```bash
cd legacy-js
npm install
npm run dev
```

Open the address Vite prints (usually <http://localhost:5173>). Click
**START ENGINE** (or press Enter) after the mountain has loaded.

Production build, served locally:

```bash
npm run build
npm run preview        # http://localhost:4173/
```

The build is relocatable: `dist/` works from any static file server at any
path (`npx serve dist`, `python3 -m http.server -d dist`, an nginx folder,
GitHub Pages under `/norwayralley/`). It does not work opened as a
`file://` page, because browsers block module scripts and fetches there, so
always serve it over http. Everything the game needs at runtime is either in
`dist/` or fetched from the public geodata services.
```

## Controls

| Key | Action |
| --- | --- |
| `W` / `↑` | Throttle |
| `S` / `↓` | Brake / reverse |
| `A` `D` / `←` `→` | Steer |
| `Space` | Jump (when the wheels are on the ground) |
| `Shift` | Handbrake (drift) |
| `Q` / `E` | Manual gear down / up (switches the gearbox to manual) |
| `G` | Toggle automatic / manual gearbox |
| `R` | Restart the stage (Unity: after a route's finish the drive carries on as free drive; `R` restarts the route) |
| `N` | Scout a new stage |
| `1` / `2` / `3` | Camera: straight above / chase / driver's seat (`C` cycles) |
| `M` | Mute sound |
| `U` / `V` | Unity: time of day (NOW, DAWN, NOON, DUSK, NIGHT) / weather (LIVE, CLEAR … SNOW), the next one (`Shift` back); while driving also the **TIME** and **WEATHER** buttons in the top row (TIME also shows the season band with its months, as in SETTINGS) |
| `Y` | Unity: TEAM — while driving a small list of the friends in your room (names, health bars, gaps); on the start screen the TEAM popup (host / join, the room's QR code and join link, who is in the room, their health, LEAVE ROOM). Gamepad d-pad up; on a phone the TEAM chip in the top row |
| `F10` (or `F3`) | Debug window: coordinates, altitude, heading, ground/road/water state, fps, draw calls, streaming and cache stats. On a phone: tap the speedometer three times quickly, or open the game with `?debug=1` in the address |
| `Esc` | Close CHOOSE ROUTE, or back to the start screen (MENU) |
| (phone) | SETTINGS > DETAIL RANGE: NEAR (1 KM), the default on iPhone, iPad and Android phones and tablets, loads roads, houses, signs and scenery within about 1 km of the car (further ahead at speed) and the terrain and sea to the horizon, so a phone has the memory to run; FULL loads everything to the horizon. `&detail=near` or `&detail=full` in the link for one visit |
| (phone) | If the phone drops the game while you use another app, coming back within 30 min opens it paused where the car stood, clock and damage kept: START ENGINE drives on |

| `P` | Learn the steering wheel's pedals again |

CHOOSE ROUTE (start screen) is one screen for every way to pick a stage: the map with START / FINISH place search, your
saved routes and the NATIONAL TOURIST ROUTES (beside the map, under it on a phone: SEARCH narrows the 18 routes, DRIVE
makes a stage along the tourist road itself, at most its first 30 km; the status line says when it is cut short).

Touch controls appear automatically on narrow screens.

**Steering wheel and gamepad** (`legacy-js/src/wheel.js`, the same logic in the Unity game's `WheelInput`): a
Logitech G923 (PlayStation/PC model), G29 or another wheel the browser does not map as a standard gamepad steers with
the wheel (full lock at about 180° of a 900° wheel). The browsers number the pedal axes differently, so the first time
the game asks on screen for the GAS pedal, then the BRAKE pedal, and remembers which axis moved and which way
(localStorage `rally.wheel.<device id>`, shared by both versions on the same site); `P` learns them again. Paddles shift
(right up, left down), cross / square handbrake, triangle jump. The Xbox/PC G923 and ordinary gamepads come mapped as a
standard pad: left stick steers, right trigger gas, left trigger brake, B handbrake, A jump, shoulders shift. The
browser shows a wheel to the page only after it has been touched once (turn it or press a pedal).

## Debugging a freeze or a slow machine

The game logs to the browser console and keeps a rolling history:

- `?log=debug` — verbose logging (boot timings, terrain rebuilds, long frames).
- `?debug=1` or `F3` — on-screen FPS/frame-time/draw-call/chunk/LOD overlay.
- `__rally.dumpLog()` — print the last 800 log lines from the console.
- `__rally.perf` — live frame monitor; `__rally.terrainStats()` — chunk and LOD counts.

If the frame rate stays under 24 fps for 1.5 s, the game automatically lowers
the render scale, disables the larger shadow map and shows a toast. Long
frames are logged with their duration so a hitch can be told apart from a
genuinely frozen tab.

For the network/LAN launch (`npm run dev -- --host`), the same diagnostics work
from the other device's browser console. If it still looks frozen, check the
console for the boot timings first: the shader warm-up reaches "Warming up
shaders and shadows…" on the loading screen and is the slowest one-time step.

## Make your own route

**CHOOSE ROUTE** on the start screen (or a click on the minimap, bottom right, while driving) opens the route screen: a
Leaflet / OpenStreetMap picker covering the whole country, with the saved routes under it and the National Tourist
Routes beside it (under it on a phone). Type a town or place name in the START or FINISH box (Kartverket's place-name
register, towns and villages first, e.g. "Geiranger — tettsted, Stranda"; ↑ ↓ Enter Esc) and the pin goes there and
snaps to the nearest road, like a click. In the Unity version, opened with MAP while driving, the map centres on your car — a small magenta car icon turned
the way it faces (friends in a room in their paint colours); ◎ centres on it again. That is the car's in-game position, never
your device's GPS, and it is not put in the address bar or storage. Click a start and a finish
**anywhere in Norway**, or type `lat, lon` in the field and press Enter to
place the next pin. Choose how to route:

- `driving`, `cycling` or `foot` ask OSRM for a real road or trail. The game
  then drives it on the loaded terrain or generates a new world around it.
- `off-road (A*)` uses the game's own router across the mountain. Both points
  must lie inside the loaded world (the dashed outline on the map).

Press **GENERATE ROUTE**. **USE CURRENT STAGE** puts the pins on the active
stage's endpoints so it can be re-routed. A third click on the map starts a
new pair. **NEW STAGE** (`N`) in the STAGE panel scouts a random stage from
where you are; **MENU** (`Esc`) returns to the start screen to change car,
gearbox or sliding without losing the stage, and `R` restarts it.

The minimap (bottom right) is a north-up window that holds still while you
drive inside its inner half and re-centres on the car once you are halfway
to its edge.

The map opens on the stage you are driving (yellow line) with a red YOU pin
on the car, or centred on the car in free drive; zoom out for the whole
country. It shows Norway only: it cannot be panned or zoomed out beyond the
country. Every other country and the sea beyond Norway's economic zone are
shaded; the fjords and coastal waters are not (Unity: land borders and
economic zone from OpenStreetMap, ODbL, made by `bake/make_norway_mask.py`;
the JS game still shades the sea, national outline from geoBoundaries,
CC BY 4.0).

**Share a drive or a spot.** **SHARE ROUTE** (map footer and STAGE panel)
copies a link that rebuilds the current drive for anyone who opens it:
`?route=osrm:LAT,LON;LAT,LON;PROFILE` re-asks OSRM for the road between the
two points, `?route=demo:LAT,LON;LAT,LON` routes the demo mountain's own A\*
stage, and `?drive=LAT,LON` starts a free drive there. **SHARE POSITION**
copies a `?drive=` link to the exact spot your car stands on, so a friend can
start a free drive right there. Links load as soon as the game is up; press
START ENGINE. If the browser refuses the clipboard the link is shown instead. The Unity version
keeps the same stage formats and adds the car, tyres, time, weather, camera, gearbox, sliding and, from its SHARE
button, where the car stands (`&at=`) ([details](unity/README.md#links-2026-12-11)).

**Saved routes.** The second row of the map footer keeps a named list on
this device: type a name and press **SAVE CURRENT** to store the stage or
free drive you are on (OSRM road, off-road A\* on the demo tile, or a free
drive centre), then pick it from **SAVED ROUTES** and **LOAD** it any time.
**DELETE** removes the selected one. The list lives in the browser's
localStorage.

### Drive anywhere in Norway

When the chosen route does not fit the loaded world, the 2D map generates one:

1. The route's bounding box is measured and padded by roughly 500 m of horizon.
2. A square world is requested from Kartverket's national 1 m DTM through its
   CORS-enabled WCS (`nhm_dtm_topo_25833`), resampled to a height grid of
   384–900 samples (~6 m cells). The download and parsing happen in the
   browser with the vendored `geotiff.js`.
3. The old terrain, car, water, vegetation, road and distant peaks are torn
   down, and the new height field becomes the world shared by rendering,
   physics, the minimap and road carving.
4. The OSRM route is projected with a local equirectangular projection anchored
   at the route centre, the start pad and road are carved into the height
   field, and the chunked LOD mesh is rebuilt once from the final heights.

A generated world can be at most **6 km across**; longer routes are rejected
with a message asking for closer points (the road may be longer than the
world, as long as it stays inside it). Terrain remains vertex-coloured — there
is no orthophoto texturing, so the retro low-poly style is unchanged. Sea and
edge nodata are treated as height 0.

Generated worlds are not cached between reloads; they are rebuilt from the
national DTM each time. The baked Preikestolen scene still loads instantly and
works offline.

### Routing tips

Pins do not have to land on a road: each one is snapped to the nearest road
or trail of the chosen profile within 1 km the moment it is placed, dragged
or typed (and again when the profile changes), the pin moves there, and the
status line says how far it moved and onto which road. A pin with no road
within 1 km stays where you picked with a warning, and GENERATE ROUTE then
refuses with the same message; the route request itself carries the 1 km
limit. Public roads do not cross the Preikestolen plateau, but the mapped
hiking trails do, so pick `foot` there. Switch to `off-road (A*)` to build a
stage across the mountain instead. Off-road rejects points in the
fjord and on cliff faces. Every finished stage gets a level start pad,
whichever router produced it.

### Why OSRM sometimes fails here

The baked demo tile is only 2 km across and sits on a mountain plateau. The
nearest public road for driving is roughly 2 km outside it, so **driving**
pins on the demo world say "no driving road within 1 km" — but the 2D map can
generate a world around that road instead. The **foot** profile can use the
Preikestolen trails; its nearest mapped node may still be a few hundred metres
from the point you tapped, which the status line tells you. The 3D route
builder still works only inside the loaded world.

## What is in the game

- **Real terrain**: `public/terrain/scenes/preikestolen/dtm_1m.tif` is read in
  the browser with `geotiff.js`; the 2000 × 2000 grid is reduced to a 512 × 512
  height field shared by the renderer, collision, camera and minimap.
- **Generated worlds**: from the 2D map, the national Kartverket DTM is
  downloaded live and turned into a height field of 384–900 samples for a
  square world up to 6 km across, anywhere in Norway.
- **3d_terrain scene catalog**: the game reads
  `public/terrain/scenes/index.json` and each scene's `scene.json` /
  `index.json`, then loads its DTM and optional `basemap_kv_topo.jpg`. Open
  another scene with `?scene=<name>`.
- **CHOOSE ROUTE**: one screen (start screen button or the minimap) with the map (pick two points anywhere in Norway,
  or type them, and let OSRM or the off-road A* router build the stage), the saved routes and the National Tourist Routes.
- **Two cars**: the Porsche 911 (rear drive) and the Formula Offroad buggy
  (1 200 hp, 4WD, paddle tyres). At sliding levels 0 and 1 the buggy is
  deliberately planted: more lateral grip, less throttle kick and wander,
  calmer yaw, so it digs in instead of stepping out; levels 2 and 3 are the
  same lively and arcade drift feel for both.
- **Climb limits**: slope gravity is g·sin θ along and across the car, and
  each car has a steepest climbable slope: the Porsche 911 drives up to 30°,
  the Formula Offroad buggy up to 80°. Below the limit the tyres always find
  enough bite (a margin that shrinks towards the limit); above it the load on
  the tyres falls away and gravity wins, so the car slides back.
- **Tyre tracks by surface**: clear ruts on open ground, lighter ones on a
  gravel road, only a faint grey trace on asphalt that turns to black rubber
  while sliding, and a foam wake on water.
- **Water**: the car knows the sea, the fjord shore, OSM lakes and rivers.
  Hitting water throws a splash (and a second, bigger one when the bed drops
  away), the front wheels throw spray while wading, tyre tracks turn into a
  foam wake on the surface, and water drag plus wet tyres slow the car. With
  the roof under for a few seconds the car is fished out onto the last dry
  ground it crossed. The HUD surface label reads WATER / DEEP WATER.
- **Bridges**: where a road crosses water (OSM `bridge=*`, or an untagged
  crossing of a lake, river or the sea at least 6 m wide) it runs on a
  concrete deck with guard rails and piers instead of dipping into the
  valley. The deck is graded bank to bank, arched slightly and lifted to
  clear the water; the ground and the river under it are left as they are.
  The car drives on the deck, the rails and piers are solid, and a car that
  goes over the side lands in the water. Culverted streams stay plain road.
- **Flat start pad**: the start of every stage is levelled and blended into the
  mountain, so the car never spawns on a sideways slope or rolls away during
  the countdown.
- **Arcade-sim vehicle**: raycast suspension with spring/damper body bounce,
  weight transfer, a Pacejka-style slip curve for lateral grip, gravel vs.
  asphalt friction, six forward gears plus reverse, an engine torque curve,
  automatic or manual shifting, and a Spacebar jump with landing absorption.
- **Real jumps**: gravity is 9.81 m/s² and take-off is ballistic. The car
  carries the vertical speed the ground has been giving it, and when free
  flight with that speed would open a real gap to the ground ahead, it
  flies: a crest or a table-top launches the car further the faster it is
  taken, while a slow car, a bump or a kink in the surface just works the
  suspension. The flight ends when a wheel meets the ground again, the
  suspension absorbs the landing, and the car stays down: the lift it had
  before the jump is spent on landing.
- **50 km/h off the road**: rough ground takes the power. Off the carved
  road no car is driven past 50 km/h, and a car arriving faster is bled down
  to it; the roads themselves are unrestricted.
- **Pace notes**: while racing a stage, a box under the speedometer shows
  the next turn: an arrow swinging into the bend (its angle is the bend's),
  LEFT / RIGHT with EASY or HAIRPIN for the sharpness, and the distance to
  the turn-in in 50 m steps (NOW once you are in it). Free drive has no
  planned route and so no notes.
- **Chunked terrain LOD**: the height field is cut into a grid of chunks whose
  count scales with the sample grid (49 chunks for the demo's 512², 121 for a
  generated 784²). Each chunk has three detail levels (1×, 2× and 4×
  decimated) chosen by distance to the car, with vertical skirts hiding LOD
  seams. The car still drives on the full-resolution height field, and all LOD
  geometry is built up front so switching detail never causes a hitch.
- **Rooms**: host or join with a room code (Unity game: 6 characters, the host
  lets each player in and can remove one, lock the room and keep the choice of
  stage to itself; JS game: 4 letters); everyone drives the same
  stage. Whoever picks a new stage, loads a saved route, scouts with N or
  starts a free drive, the whole room follows (guests hand their pick to the
  host, who relays it), and late joiners get the current stage on arrival.
  Everyone also has the host's time and weather: the scene's date and time
  (NOW too) on the host's clock, the WEATHER choice and, for LIVE, the host's
  MET Norway forecast, so sun, clouds, rain, snow, fog, aurora and the winter
  road match for the whole stage; a guest's TIME and WEATHER rows say set by
  the host (Unity, 2026-12-17). In the Unity game the TEAM popup shows a QR
  code of the room's join link to everyone in the room: a friend scans it
  with a phone camera, or opens the link (COPY LINK), or types the code. A
  link asks JOIN / NOT NOW first (2026-12-24): players in a room see each
  other's name, car, top 10 and saved routes. The
  join link is the game's page and `?room=CODE`, nothing else (no stage,
  position or settings), and the QR code is made in the game, never by a web
  service (2026-12-18).
- **Solid houses**: the car cannot drive through a building; it is pushed
  back out of the wall with a thud and loses most of its speed.
- **Local cache**: every elevation tile, Overpass answer, NVDB sign and
  surface record, SR16 forest image, OSRM route, map tile and data-bundle file
  is kept in the browser's IndexedDB, so a place you have driven loads from
  disk and still works when a service is down. The Unity game never deletes it
  on its own (2026-12-11): only entries of an old data version are replaced
  (an older road-query version, bundle files of a re-baked folder, past weather
  hours) and a damaged entry is fetched again. At 32 GB, or when the browser
  reports its storage full, new data is played from the network but not
  stored, SETTINGS → LOCAL CACHE says so, and a MY ROUTES download made then says
  NOT STORED: CACHE FULL. The JS game on the same site keeps the same rule. The game asks the browser to make the
  storage persistent (Chrome, Edge and Safari decide silently at the first
  stage; Firefox, which shows a prompt, is asked at the first SAVE ROUTE).
  SETTINGS → LOCAL CACHE shows the size and has CLEAR CACHE (pressed twice): it
  removes the fetched map data and the stored start-screen view, never MY ROUTES or MY BIRDS.
- **MY BIRDS** (Unity, 2026-12-25): a bird you click goes onto a checklist of all the species with the
  place, date, sex and a note you can write; edit it under SETTINGS → MY BIRDS. Kept in your browser only
  ([details](unity/README.md#my-birds-the-birds-clicked-2026-12-25)).
- **Carved roads**: the route is stamped into the shared height field before
  the terrain mesh is rebuilt, so the visible surface, the gravel ribbon and
  the physics agree on where the road is. Roads are terraces cut through the
  DTM: a two-lane road is 10.5 m wide with 1.5 m shoulders inside an 18 m
  cut-through, a single-lane road 4.5 m wide with 1.5 m shoulders filling its
  7.5 m one (OSM `lanes` or class decides). Inside the cut-through the ground is
  one straight line from shoulder to shoulder at the graded road height
  (three passes of a ±60 m running mean, measured in metres along the road)
  and blends to the natural ground at the edge, whose height is smoothed along
  the road too; outside it the DTM is untouched, and the terrain next to the
  road is held at or under its surface so nothing pokes through the ribbon.
  Roads are centripetal Catmull-Rom splines through every OSM / OSRM node
  (junction nodes stay exact), sampled at most 5 m and 3° of heading apart, so
  bends have no corners. Where roads meet (they share an OSM node) the higher
  class keeps its profile — the stage road above all — and the lower road
  takes its surface inside the junction, height and crossfall, then ramps
  back to its own grade over 20–100 m without a step or a kink. Neighbouring
  chunks re-settle their copy of a road when the other side of a junction
  arrives later, so crossings agree across chunk borders too.
- **Stage generation**: A* over a drivability grid prefers gentle ground and
  avoids cliffs; the road ribbon, marker posts and gates are draped onto the
  terrain.
- **OSRM routing**: the route map fetches real OpenStreetMap roads/trails and
  generates a world around a route that lies outside the loaded terrain. Snap
  distances, degenerate routes and routes too long for a 6 km world are
  reported instead of silently making a bad stage.
- **Game loop**: countdown, stage timer, best time in `localStorage`, progress
  bar, wrong-way warning, finish gate, results screen and restart.
- **Retro presentation**: render at reduced resolution, then quantise colour,
  dither, add scanlines and vignette in `src/retro.js`.

## Build a new scene with 3d_terrain

The bundled `3d_terrain` builder can package any place in Norway into the same
folder format the game already uses. Install its Python requirements once:

```bash
python3 -m pip install -r 3d_terrain/requirements.txt
```

Then build a scene (latitude, longitude, optional name/title/radius):

```bash
npm run scene -- 58.98634 6.19051 --name preikestolen --title "Preikestolen (demo)"
# or directly:
python3 scripts/build-scene.py 59.0 6.2 --name lysebotn --title "Lysebotn"
```

The wrapper calls `3d_terrain/viz3d.py` with `--site public/terrain`, writes
the DTM, topo basemap, `scene.json` and `scenes/index.json` catalog, and prints
the `?scene=<name>` URL. Open that URL to drive the new place.

Kartverket's height WCS (`nhm_dtm_topo_25833`) is also what the in-game world
generator uses, so building a baked scene is only necessary if you want an
offline world with the topo basemap. Otherwise pick the area on the 2D map.

## Project layout

```
index.html                 UI shell and HUD markup
src/main.js                renderer, game loop, cameras, HUD, route map wiring
src/landcover.js           land cover grid per chunk: OSM polygons + NIBIO SR16 tiles → cover, species, density, ground tints
src/water.js               river/stream ribbons and lake polygons from OSM
src/signs.js               NVDB road signs: fetch, sign-face textures, placement along the stage road
src/roads.js               OSM roads per chunk: carve, ribbons, RoadNetwork spatial index (free drive)
src/bridges.js             bridge spans (OSM tag or water crossing), deck profile, deck/rail/pier mesh and rail colliders
src/buildings.js           Overpass fetch per chunk (buildings, areas, waterways) and footprint-oriented houses
src/terrain.js             GeoTIFF loading, height field, road carving, minimap
src/lod.js                 chunked terrain quadtree/LOD with edge skirts
src/worldgen.js            Kartverket WCS DEM fetch + on-demand world generation
src/car.js                 car model, suspension, tyre model and gearbox
src/map.js                 CHOOSE ROUTE screen: Leaflet map, place search, saved and tourist routes
src/places.js              place-name search (Kartverket stedsnavn) for the START / FINISH boxes
src/log.js                 logging, timing spans and the performance watchdog
src/stage.js               A*, route sampling, OSRM, road/gate visuals
src/retro.js               PS1-style post-processing
src/audio.js               synthesized engine/wind/gravel/skid audio
src/geo.js                 local projection, UTM 33N conversion, math helpers
scripts/build-scene.py     wrapper for the 3d_terrain scene builder
public/terrain/scenes/     scene catalog + Preikestolen DTM/topo map
public/vendor/geotiff.js   vendored GeoTIFF reader
3d_terrain/                bundled 3d_terrain viewer and python builder
```

`window.__rally` exposes the live scene, camera, terrain, car, route, phase,
stage time, `openMap()`, `generateRoute`, `fetchOsrm`,
`driveGeometry`, `generateWorld`, `screenFromWorld`, the 2D `mapPicker`,
`terrainStats()`, `toggleDebug()`, `dumpLog()` and the `perf` monitor for
debugging in the browser console.

### Free drive

Click the minimap, click one point anywhere in Norway and press **FREE DRIVE
HERE**. The point is first snapped to the nearest drivable road with OSRM
(heading included), then the world streams in around it and keeps loading
2 km chunks ahead of the car as you drive. Real roads come from OpenStreetMap: every
chunk's `highway=*` lines are carved into the terrain and drawn as tarmac or
gravel ribbons, and the car is placed on the nearest road as soon as the
first chunk's roads arrive. There is no finish and no stage time to beat;
`N` scouts a timed stage from wherever you are, `R` returns to the start.

In a normal stage the same OSM roads appear as side roads (cut away where
they would overlap the OSRM stage road).

**Two resolutions.** The streamed world is a 10.7 m grid (2 km chunks within
4.4 km of the car, loading in the background as you drive, so free drive is
unlimited). Inside ±100 m of the roads near the car the same Kartverket DTM
is fetched again at **1 m** in 171 m tiles: carved with the road profile,
drawn as their own meshes (1 m close by, 2 m then 3 m further out) with the coarse
mesh cut away underneath, and used by the car's physics. Up to 30 tiles are
held and dropped 900 m behind; everything is cached locally.

## Play with friends

Press **PLAY WITH FRIENDS** on the start card. One player hosts a room and
gets a 4-letter code; the others join with it. Everyone drives the host's
stage (the host's stage, free-drive area or demo route is sent to joiners
and whenever it changes) and sees the other players as named cars. The
connection is browser to browser (WebRTC data channels) with only the
handshake brokered by the public PeerJS server, so it works across the
internet and on one Wi-Fi or phone hotspot. Browsers cannot link phones
over Bluetooth from a web page, which is why rooms work this way.

A room server of our own, with invite links and a host who says yes or no at the door, is built and tested in
[server/](server/README.md) (2026-12-23), but no released game uses it yet: rooms still go through PeerJS as above.

## Map data: forests, fields, water, houses and road signs

In a streamed world (any route picked on the 2D map) every 2 km chunk asks
three open services for what is really there, and draws it low-poly:

| Feature | Source | How it is used |
|---|---|---|
| Forest species and density | **NIBIO SR16** forest-resource map (WMS, 16 m raster, NLOD): `SRRTRESLAG` (spruce / pine / deciduous) and `SRRKRONEDEK` (crown cover) tiles are read back pixel by pixel | Spruce cones, pine umbrellas and birch crowns are instanced per 16 m cell with a density that follows the canopy cover; the road corridor gets priority within a per-chunk budget |
| Fields, pasture, bog, built-up areas, lakes | **OpenStreetMap** polygons (`landuse=*`, `natural=*`) via the Overpass API, rasterised into the same 16 m grid | The ground mesh and minimap are tinted per cell: golden striped fields, green pasture, brown bog; no trees grow on them |
| Rivers and streams, lakes | OpenStreetMap `waterway=*` lines and `natural=water` polygons | Water ribbons draped into the valley floor (never flowing uphill), flat lake polygons at the shore level |
| Buildings | OpenStreetMap footprints (`building=*`, `out geom`) | Each footprint's minimum-area rectangle gives the house its heading and size; `building=*` picks a family (house, cabin, barn, shed, boathouse, church with tower, industrial hall, apartment block) for height, roof pitch and colours |
| Roads (free drive, side roads) | OpenStreetMap `highway=*` centre lines | Carved into the chunk heights and drawn as ribbons (asphalt or gravel by class / `surface=*`); indexed so the car, trees, houses and signs know where the nearest road is. `bridge=*` ways (and untagged water crossings, also on the OSRM stage road) become bridges |
| Road signs | **Statens vegvesen NVDB API v4** (`Skiltplate`, type 96) plus `Fartsgrense` (type 105) | Real sign plates on posts beside the stage road, facing oncoming traffic; speed-limit signs are synthesised where the limit changes and no plate is registered |
| Street lights (Unity game) | **NVDB API v4** `Belysningspunkt` (87), `Lysmast` (181), `Belysningsstrekning` (86) | Masts with their real height and arm beside the drawn road; posts every registered spacing along lit stretches without points; solid for the car |
| Central barriers (Unity game) | **NVDB API v4** `Rekkverk` (5), Bruksområde Midtdeler only, baked into the data bundle | Steel rail or concrete barrier between the directions of dual carriageways and 2+1 roads, solid for the car, broken at crossovers and junctions; where the bundle has none, a steel rail on paired motorway / motortrafikkvei carriageways |
| Traffic lights (Unity game) | **NVDB API v4** `Signalanlegg` (89), `Signalpunkt` (90), `Signalhode` (91) | Poles and heads (main, arrows, pedestrian, tunnel red flash) beside the drawn road on a simulated Norwegian cycle; running a red costs +10 s; plants registered without poles get one per road arm |
| Speed cameras (Unity game) | **NVDB API v4** `ATK-punkt` (162), `Streknings-ATK` (823); road webcams from Statens vegvesen's open **DATEX II** WFS (`CctvSimple_v2`) | Camera boxes beside the drawn road facing the traffic they measure; passing one above the limit flashes and fines you at the 2026 Norwegian rates (no time penalty); the nearest road webcam's live still shows for 3 s |

Everything is fetched per chunk, cached with the chunk, and degrades
gracefully. NIBIO and NVDB answer in a second or two; the public Overpass
mirrors can be slow or down, so OSM features arrive separately, are retried
every 45 s, and a circuit breaker skips Overpass for a minute after every
mirror failed. Degradation: if a service is unreachable the chunk simply has no trees from
SR16 (a sparse default forest is used), no houses, or no signs. The Unity game pauses each service on its own (Overpass, NVDB, SR16, the
DTM; the status line shows e.g. "NVDB paused 42 s") and asks only that one again; the others keep
loading. It also asks Overpass for the ramps and slip roads (`*_link`), so roads join at motorway
and trunk junctions.

**Live services only.** The JS game stays lightweight: it asks NVDB, Overpass and the other services directly and
does not read the pre-baked map data bundle (the Unity version does; owner 2026-12-08).

## Credits

- Terrain: **Kartverket NHM DTM 1 m**, CC BY 4.0.
- Building heights, roof shapes and tree canopy (test bundle): **Kartverket NHM DOM 1 m** (surface model), CC BY 4.0.
- Building types: **Kartverket** Matrikkelen – Bygningspunkt (Geonorge), CC BY 4.0.
- Topo basemap: **Kartverket** open topographic map, CC BY 4.0.
- Routing: **OSRM** / **OpenStreetMap** contributors.
- Forest species and crown cover: **Skogressurskart SR16 © NIBIO**, NLOD.
- Bioclimatic zones and sections (verge plants and the birds' coast and mountains in the Unity game): **Artsdatabanken / Miljødirektoratet**, "Bioklimatiske soner og seksjoner" (test version 2026), NLOD 2.0.
- Land use, water, buildings: **© OpenStreetMap contributors**, ODbL (Overpass API).
- Sights (viewpoints, wind turbines, masts, towers, lighthouses, dams, waterfalls, cliffs, bus stops): **© OpenStreetMap contributors**, ODbL (Geofabrik extract, `bake/bake_poi.py`).
- Norway's land borders and economic zone (Unity route map mask): **© OpenStreetMap contributors**, ODbL (Geofabrik extract, `bake/make_norway_mask.py`); national outline (JS game map): **geoBoundaries**, CC BY 4.0.
- Road signs, speed limits, street lights and traffic lights: *Inneholder data under norsk lisens for offentlige
  data (NLOD) tilgjengeliggjort av Statens vegvesen* (NVDB API Les v4).
- Speed cameras (Unity game): **Statens vegvesen** NVDB API Les v4 (`ATK-punkt` 162, `Streknings-ATK` 823), NLOD; road
  webcam images: **Statens vegvesen** (DATEX II CCTV via the open WFS, `kamera.atlas.vegvesen.no`), NLOD. Fine rates:
  Forskrift om forenklet forelegg i vegtrafikksaker (FOR-1990-06-29-492, as amended 15.02.2026), lovdata.no.
- Reindeer, bear and wolf areas (Unity game, data bundle `wildlife/`, `bake/bake_wildlife.py`): *Inneholder data under norsk
  lisens for offentlige data (NLOD) tilgjengeliggjort av Landbruksdirektoratet* (Reindrift – Reinbeiteområde, Årstidsbeite)
  *og Miljødirektoratet* (Villreinområder, NLOD 2.0, "Miljødirektoratet" as the source; Forvaltningsområder for rovdyr, NLOD),
  downloaded via Geonorge on 2026-12-11; simplified to 250 m. Protected areas (2026-12-21: more birds and animals in national
  parks, nature reserves and bird sanctuaries): *Miljødirektoratet*, Naturbase "Naturvernområder" (NLOD 2.0), fetched from
  kart.miljodirektoratet.no on 2026-12-21, simplified to 50 m (fetch) and 40 m (bake).
- Glaciers (Unity game, data bundle): *Inneholder data under norsk lisens for offentlige data (NLOD) tilgjengeliggjort av
  NVE* (Norges vassdrags- og energidirektorat), glacier inventory 2018–19 (Bre2).
- Weather (Unity game): **MET Norway** Locationforecast, CC BY 4.0.
- Trains (Unity game, `Runtime/World/Trains`): timetable *inneholder data under Norsk lisens for offentlige data (NLOD) tilgjengeliggjort av Entur AS*; tracks © OpenStreetMap contributors.
- International ferries (Unity game, `Runtime/Core/SeaFerries.cs`, `Runtime/Geo/Ferries/EnturFerries.cs`): Fjord Line timetable *inneholder data under
  norsk lisens for offentlige data (NLOD) tilgjengeliggjort av Entur* (Journey Planner v3, fetched live, bundled fallback);
  Color Line and DFDS sailing times from the operators' published schedules (only the times; no names, liveries or logos drawn);
  sea lanes computed over **Kartverket** DTM 10 (CC BY 4.0). The ships are original generic models.
- Ground colours (Unity game) calibrated against Sentinel-2: *Contains modified Copernicus Sentinel data 2023–2025* (ESA / EU Copernicus programme); only per-class
  reference colours are derived (`bake/s2cal/`), no imagery is shipped or drawn.
- Stars (Unity game): **Yale Bright Star Catalogue**, 5th ed. (Hoffleit & Warren 1991), via NASA HEASARC.
- Route map: **Leaflet** with **OpenStreetMap** tiles (© OpenStreetMap contributors); friends rooms: **PeerJS**.
- Scene packaging: the bundled **3d_terrain** project.
- Car models in the Unity build (Sketchfab, CC BY 4.0): Porsche 911 by WoTiger (Philipp Busse); Porsche 911 3.2 Carrera
  Coupe by cepela; Porsche 911 (930) Turbo 1975 by Lexyc16, improved by Wolf Hal (WolfGames36); Volvo 240 styled sedan by
  Libau Media; Placeholder MV6 '83 by Daniel Zhabotinsky; Ford Ranger Offroad by CursedCrown; Off Road 4X4 racer (Baja Bug)
  by duanesmind; Buggy type 736 by Andre_rmntc; Lamborghini Aventador SVJ LowPoly by Nieve5677; Renault 5 Turbo Low
  Poly by Cosmo (Cosmo_312); Audi Quattro S1 by TonyWony; Ferrari Testarossa 84 Low Poly by kekomag; Lancia Stratos HF - Rally -
  Alitalia Livery by James Slater (the last five simplified, badges, names and sponsors removed) (all scaled, re-rigged, recoloured).
- Loading-screen engine sound (Unity build): two excerpts of "Porsche 911 GT2 - engine and exhaust sound" by
  **timur_kiev_carspotter**, Wikimedia Commons, CC BY 3.0 (cut, mono, normalised; `unity/Assets/WebGLTemplates/Rally/engine-sound-credits.txt`).
- Tyre screech (Unity game): two loops cut from "Chrysler LHS tire squeal 04 (04-25-2009).wav" by **audible-edge**, freesound.org/s/71739, CC0
  (`unity/Tools/tyre_loops.py`).
- Passing cars (Unity game): the tone colour (dB per third of an octave) of "PassingCar02.wav" by **Pingel**, freesound.org/s/3180, and "CarPass.aiff" by **ahill86**, freesound.org/s/207118, both CC0 1.0; the sound is made in the game (`Core/OutsideSound`), no recording is shipped (2026-12-26).
- Birds' voices (Unity game; heard with the engine off): recordings from **iNaturalist**, **Wikimedia Commons** and the **British Library**, cut, cleaned of steady noise, levelled and packed small
  (`unity/Tools/birdsong.py`, every cut in `unity/Tools/birdsong_cuts.tsv` and `birdsong_night_cuts.tsv`).
  CC BY 4.0: **Christoph Moning** ([fieldfare](https://www.inaturalist.org/observations/68535320), [mallard](https://www.inaturalist.org/observations/95020219), [greylag goose](https://www.inaturalist.org/observations/77764670), [long-tailed duck](https://www.inaturalist.org/observations/69297397), [starling](https://www.inaturalist.org/observations/84867931), [lapwing](https://www.inaturalist.org/observations/73833571), [curlew](https://www.inaturalist.org/observations/74245668), [brambling](https://www.inaturalist.org/observations/67561492), [meadow pipit](https://www.inaturalist.org/observations/73021170), [blue tit](https://www.inaturalist.org/observations/69805388), [common sandpiper](https://www.inaturalist.org/observations/144938613), [black woodpecker](https://www.inaturalist.org/observations/70624264), [tawny owl](https://www.inaturalist.org/observations/67564227), [skylark](https://www.inaturalist.org/observations/125906449), [Ural owl](https://www.inaturalist.org/observations/70603370), [spotted crake](https://www.inaturalist.org/observations/130223234), [water rail](https://www.inaturalist.org/observations/77729599));
  **Andrejus Gaidamavičius** ([white wagtail](https://www.inaturalist.org/observations/278167136), [common crane](https://www.inaturalist.org/observations/347245636), [Bohemian waxwing](https://www.inaturalist.org/observations/347245585), [redwing](https://www.inaturalist.org/observations/322112616), [pink-footed goose](https://www.inaturalist.org/observations/286316768), [siskin](https://www.inaturalist.org/observations/342482365), [pied flycatcher](https://www.inaturalist.org/observations/338736713), [greenfinch](https://www.inaturalist.org/observations/265222096), [jackdaw](https://www.inaturalist.org/observations/414556341), [common buzzard](https://www.inaturalist.org/observations/264962667), [cuckoo](https://www.inaturalist.org/observations/338889555), [woodcock](https://www.inaturalist.org/observations/338859791), [long-eared owl](https://www.inaturalist.org/observations/267680121), [corncrake](https://www.inaturalist.org/observations/369812255));
  **Yves Bas** ([feral pigeon](https://www.inaturalist.org/observations/166030652), [barn swallow](https://www.inaturalist.org/observations/218574490), [bullfinch](https://www.inaturalist.org/observations/204524213), [redpoll](https://www.inaturalist.org/observations/339288596), [redshank](https://www.inaturalist.org/observations/415907063));
  **Nigel Bentley** ([herring gull](https://www.inaturalist.org/observations/214432175), [great spotted woodpecker](https://www.inaturalist.org/observations/203918374), [tawny owl](https://www.inaturalist.org/observations/349395011));
  **Jono** ([willow ptarmigan](https://www.inaturalist.org/observations/221904938), [common gull](https://www.inaturalist.org/observations/221981670), [red-throated diver](https://www.inaturalist.org/observations/221981838), [sedge warbler](https://www.inaturalist.org/observations/222893337));
  **Ron de Goede** ([black grouse](https://www.inaturalist.org/observations/362483548), [yellowhammer](https://www.inaturalist.org/observations/361149758));
  **Thorsten Hackbarth** ([white-tailed eagle](https://www.inaturalist.org/observations/343360714));
  **Donald Davesne** ([common eider](https://www.inaturalist.org/observations/222389109));
  **Richard Ridgeway (British Library)** ([whooper swan](https://commons.wikimedia.org/wiki/File:Whooper_Swan_%28Cygnus_cygnus%29_%28W_CYGNUS_CYGNUS_R1_C6%29.ogg));
  **William Sinclair (British Library)** ([oystercatcher](https://commons.wikimedia.org/wiki/File:Eurasian_Oystercatcher_%28Haematopus_ostralegus%29_%28W_HAEMATOPUS_OSTRALEGUS_R4_C7%29.ogg));
  **Owen** ([golden plover](https://www.inaturalist.org/observations/308040454));
  **Vladimír Fuka** ([kittiwake](https://www.inaturalist.org/observations/205958274));
  **cigazze (iNaturalist)** ([common swift](https://www.inaturalist.org/observations/229353536));
  **Linda Lötjönen** ([black-throated diver](https://www.inaturalist.org/observations/240392923));
  **Aurelijus Narbutas** ([willow tit](https://www.inaturalist.org/observations/343475667));
  **Victor C. Lewis (British Library)** ([house martin](https://commons.wikimedia.org/wiki/File:Common_House_Martin_%28Delichon_urbica%29_%28W_DELICHON_URBICA_R3_C3%29.ogg));
  **Rex Ashby (British Library)** ([common snipe](https://commons.wikimedia.org/wiki/File:Common_Snipe_%28Gallinago_gallinago%29_%28W_GALLINAGO_GALLINAGO_R3_C5%29.ogg));
  **Céline** ([eagle owl](https://www.inaturalist.org/observations/261889982)).
  CC BY 3.0: **Dengis Chantal** ([great tit](https://commons.wikimedia.org/wiki/File:Parus_major_15mars2011.ogg));
  **Amada44** ([robin](https://commons.wikimedia.org/wiki/File:Erithacus_rubecula_chirping.ogg));
  **Jonn Leffmann** ([song thrush](https://commons.wikimedia.org/wiki/File:Taltrast.ogg), [grasshopper warbler](https://commons.wikimedia.org/wiki/File:Gr%C3%A4shopps%C3%A5ngare_-_Locustella_naevia-Ystad-Sweden-2011.ogg));
  **Justin Jansen (Waarneming.nl)** ([bluethroat](https://commons.wikimedia.org/wiki/File:Luscinia_svecica_song.ogg)).
  CC0: **Dan Horowitz** ([Arctic tern](https://www.inaturalist.org/observations/300144073));
  **ElsaDono** ([nightjar](https://commons.wikimedia.org/wiki/File:Caprimulgus_europaeus.ogg)).
  Public domain: **Oona Räisänen (Mysid)** ([hooded crow](https://commons.wikimedia.org/wiki/File:Corvus_cornix.ogg), [house sparrow](https://commons.wikimedia.org/wiki/File:Passer_domesticus.ogg), [chaffinch](https://commons.wikimedia.org/wiki/File:Fringilla_coelebs.ogg), [magpie](https://commons.wikimedia.org/wiki/File:Pica_pica.ogg), [willow warbler](https://commons.wikimedia.org/wiki/File:Phylloscopus_rochilus.ogg), [blackbird](https://commons.wikimedia.org/wiki/File:Turdus_merula_2.ogg), [redstart](https://commons.wikimedia.org/wiki/File:Phoenicurus_phoenicurus.ogg), [thrush nightingale](https://commons.wikimedia.org/wiki/File:Luscinia_luscinia.ogg));
  **Rabe19** ([pygmy owl](https://commons.wikimedia.org/wiki/File:Sperlingskauz.OGG), [Tengmalm's owl](https://commons.wikimedia.org/wiki/File:Raufu%C3%9Fkauz_M%C3%A4nnchen.OGG));
  **National Park Service** ([raven](https://commons.wikimedia.org/wiki/File:Common_Raven_Grand_Teton_National_Park.ogg));
  **Sogning Norway** ([wren](https://commons.wikimedia.org/wiki/File:Troglodytes_troglodytes.ogg));
  **Sleepytomcat (Jens Kraglund)** ([wood pigeon](https://commons.wikimedia.org/wiki/File:Ringeltaube_%28ruft%29.ogg));
  **US National Park Service** ([Canada goose](https://commons.wikimedia.org/wiki/File:Branta_canadensis.ogg)).
  Where owls live and when they sing: **Store norske leksikon** (snl.no). No finds or nests are used.
- Stave churches (Unity game, `unity/Assets/_Rally/Runtime/World/StaveChurchTable.cs`): measurements and descriptions from
  **Store norske leksikon** (snl.no), **Wikipedia** and **Norges kirker** (NIKU, norgeskirker.no); footprints © OpenStreetMap
  contributors (ODbL). Measured drawings (public domain, Riksantikvaren / Fortidsminneforeningen archives via Wikimedia Commons)
  by **H. M. Schirmer** (Borgund 1861), **P. Hansen** (Heddal), **G. A. Bull** (Urnes, Hopperstad, Kaupanger, Torpo),
  **Chr. Christie** (Lom) and **H. Thorsen** (Ringebu); W. Hansteen's 1888 Gol facade, scan by **Roede** (CC BY-SA 4.0).
  Reference photographs (used to model the churches, **not shipped**), Wikimedia Commons: mendhak (CC BY-SA 2.0), Bjørn Erik
  Pedersen (CC BY-SA 4.0), Micha L. Rieser (Attribution), Bjoertvedt (CC BY-SA 4.0), Superbass (CC BY-SA 4.0), DeServian1431
  (CC BY-SA 4.0), W. Bulach (CC BY-SA 4.0), kallerna (CC BY-SA 3.0), Victuallers (CC BY-SA 4.0), Osloby2002 (CC BY-SA 3.0 no),
  Christian David (CC BY-SA 4.0), Rüdiger Stehn (CC BY-SA 2.0), Øyvind Holmstad (CC BY-SA 3.0), The Soul Driver (CC BY-SA 4.0),
  Eric Spenle (CC BY 3.0), Elena Giglia (CC BY 2.0), BjoernEisbaer and Concierge.2C (CC BY-SA 3.0 no), Daniel Mietchen (CC0),
  DimiTalen (public domain), Wolfmann (CC BY-SA 4.0), Trond Strandsberg (CC BY-SA 3.0), Tulipasylvestris, Zweisteinle, Giorgio
  Galeotti, Havardtl, Edmundo Sáez, Henny Stokseth, Diego Delso, DXR, Bjørn Christian Tørrissen, Marius Vassnes (CC BY-SA 4.0),
  Peter John Acklam and Henrik Dvergsdal (CC BY-SA 3.0), Municipal Archives of Trondheim (CC BY 2.0), Frode Inge Helland
  (CC BY 2.5), National Library of Norway (public domain). Every file with its link: `tasks/plan_20261214_stave_churches.md` §7, §10.
- Famous landmarks (Unity game, `unity/Assets/_Rally/Runtime/World/LandmarkTable.cs` + `LandmarkTable.Osm.g.cs`): 3D shapes from
  OpenStreetMap `building:part` outlines and heights, footprints and city walls (**© OpenStreetMap contributors**, ODbL), corrected
  with measurements and descriptions from **Store norske leksikon** (snl.no), **Wikipedia**, **lokalhistoriewiki.no**, **Bymuseet i
  Bergen**, **Riksantikvaren**, **Forsvarsbygg**, **Nasjonale turistveger**, **UiT arkitekturguide**, **visitnorway**, **frammuseum.no**,
  **Haugen/Zohar Arkitekter** (hza.no, Ureddplassen), **ArchDaily** / **designboom** (The Twist) and **Wikidata** (the Nordkapp globe's position). Statues, reliefs, mosaics, logos and
  lettering are left out (åndsverkloven § 31: buildings may be depicted, artworks not). Reference photographs and drawings (used to
  model the landmarks, **not shipped**), Wikimedia Commons: Holger Uwe Schmitt, Diego Delso, Falk2, Jma, Virtual-Pano, Ssu, W. Bulach,
  Andreas Haldorsen, Shyamal L., Dwxn, Palickap, Ad Meskens, Svein-Magne Tunli (tunliweb.no), Zairon, Frankemann, Geir Hval,
  Jan-Tore Egge, Pudelek (Marcin Szala), Herbert wie, Tulipasylvestris, Superbass (CC BY-SA 4.0); Tomasz Sienicki, Kjetil Bjørnsrud
  (CC BY 2.5); Alberto-g-rovi (CC BY 4.0); Øyvind Holmstad, René Bongard, Макс Вальтер, Arj, Ulflarsen, Guntars Mednis (CC BY-SA 3.0);
  Jarvin (CC BY-SA 3.0 no); Wolfgang Pehlemann (CC BY-SA 3.0 de); Ralf Roletschek (CC BY-SA 1.0 fi); Agtfjott (CC BY-SA 2.5);
  gcardinal, larsjuh, Jeanie Mackinder, Fabio Liggeri (CC BY 2.0); Mathieu Marquer, Timo Noko, Rasmus Olsen, Daniela_N, Markus
  Trienke (CC BY-SA 2.0); TomasEE (CC BY 3.0); Leonhard Lenz (CC0); Jensens, Mahlum, Joachim Frich and Riksantikvaren archive drawings
  (public domain). Every file with its link and the swaps: `tasks/plan_20261214_landmarks.md` §11–§12.
- The Vigeland installation in Frognerparken (Unity game, `unity/Assets/_Rally/Runtime/World/VigelandPark.cs` +
  `VigelandPark.Data.g.cs`): layout, sculpture and tree positions and paths from **OpenStreetMap** (© OpenStreetMap contributors, ODbL),
  numbers from **Wikipedia** (no: Vigelandsanlegget). Gustav Vigeland died in 1943, so his sculptures are in the public domain in Norway;
  the game still draws them as plain original low-poly figures, not copies. No reference photos were used.
- Built with **Three.js** and **Vite**.

## Deploying to GitHub Pages

The site is published at <https://fliptmoan.github.io/norwayralley/> by
`.github/workflows/pages.yml`. **The Unity version is the default:** the site root (`pages/index.html`) forwards to
`/norwayralley/unity/`, keeping a link's `?drive=` / `?route=` (both games read the same parameters), and the JS game
is at `/norwayralley/js/` (since 2026-12-09). Every push to `main` runs `npm ci && npm test &&
npm run build` inside `legacy-js/` and deploys `legacy-js/dist/` as `js/`. `base` in `vite.config.js` is relative (`./`), so the
same build also runs from a PC at any path; code that fetches runtime files
(terrain scenes) must build URLs from `import.meta.env.BASE_URL` rather than
a leading `/`.

The Unity game (WebAssembly) is served at `/norwayralley/unity/`: build and publish it from a PC with
`unity/Tools/publish-web.sh` (it uploads the build to the GitHub release `unity-web`, which `pages.yml` unpacks; no
Unity licence is needed on GitHub, see [unity/README.md](unity/README.md#ci)). Every Pages deploy replaces the whole site, so the
script also puts the previous build's own files into the zip for one more publish (a phone that kept an older `index.html` still
starts), and each build carries its stamp (commit + build time) in `index.html` and `version.json`: the page reloads itself once
when the site serves another build (unity/README "Stale page"). The Unity game loads no map data before START ENGINE
(unity/README "Nothing loads before START ENGINE"). When it is there, the JS start screen shows a VERSION row, CLASSIC (JS) or
GRAND TOUR NORWAY (UNITY · WEBASSEMBLY), the link to it.

The Pages source in the repository settings must be **GitHub Actions**, not
"Deploy from a branch" — the latter serves the unbuilt source `index.html`,
which loads no CSS or JS.
