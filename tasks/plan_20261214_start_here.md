# Start where you are (owner 2026-12-14)

_Plan written 2026-12-14. Owner: "The default start point if no route is selected is current location in free drive mode. Make
sure to start at closest road, not inside houses and other structures."_

## What changes for the player
- A link-less visit (no `route=`, `seed=`, `drive=`, `at=`; settings params such as `car=` or `t=` do not count) asks the browser
  for the player's position (`navigator.geolocation`, low accuracy, timeout 8 s, a fix up to 5 min old is fine) and starts free
  drive there. The start screen never waits for it: Karl Johans gate loads at once as today, and the game switches when the
  position comes before START ENGINE. After START ENGINE (or a picked route, or in a friends room) it stays.
- Fallbacks (one LOG line each, no coordinates): `location: not shared - starting in Oslo` (denied), `location: not available in
  this browser - starting in Oslo`, `location: no answer - starting in Oslo` (timeout; a later answer before START ENGINE still
  switches), `location: not found - starting in Oslo` (error), `location: outside Norway - starting in Oslo` (outside the
  route map's mask `WebGLTemplates/Rally/norway-outline.json`: land, fjords and sea to the EEZ, land borders within 150 m;
  the ~1 km land outline `NorwayOutline` + 3 km only if the mask cannot be fetched — the outline alone cuts Kirkenes, Henningsvær,
  Utsira, Røst, Hvasser).
- **Every free-drive and `&at=` start lands on a road a car may use**: the nearest carriageway that is not a pedestrian street or
  busway (footways, cycleways and paths are area polygons, never candidates), in the right-hand lane, facing along the road (a
  one-way way: its direction; an `&at=` heading or the stage line's direction wins). A tunnel counts 60 m further than open roads
  (a phone over a tunnel is on the ground); bridge decks are candidates like roads, and the car stands on the deck. Search: what
  is loaded within 1 km (the start already waits for those tiles), then 2.5 km and 4 km after waiting for those tiles' roads; none
  -> the old behaviour (the pin). An `&at=` spot that is already on a car surface (`TileWorld.CarMayDrive`, tunnel or deck
  included) is kept exactly (SHARE round trip); else it is snapped like a free start.
- **Clear of structures**: `CarController.Place` (every placement) already walks along the road in 2 m steps to the nearest spot
  where the car box touches no house footprint and no solid (walls, posts, trees, bridge rails, tunnel walls). New: the walk
  follows the road (each step re-projected onto the route, keeping the lateral offset) instead of a straight line, and never moves
  a car that started on a car surface onto a surface cars may not use (`CarController.MayStand` = `TileWorld.CarMayDrive`).

## Privacy
- The position goes only into the stage load (`LoadFromQuery` with an internal `?drive=` query) and the map-data requests.
- Address bar: a link-less start (default or located) writes the settings only, no stage (`ShareLinks.Compose(..., stage: false)`),
  so a reload asks for the position again; never coordinates.
- After the snap the located link's point becomes the snapped road point, so HOST A ROOM sends the road spot, never the raw fix
  (hosting before the snap sends the stage once it is placed). SHARE (on press only) makes its stage from where the car stands;
  before the car is placed it says to wait.
- The start-up diagnostics record (template, localStorage `rally.diag`, the last 30 console lines) has every coordinate pair
  replaced by `(lat,lon)`: the overlay logs list map objects (bridges, flagpoles) of the player's area with 5-6 decimals.
- LOG / console: no coordinates for a located start (`stage: loading free drive where you are`, `start: on <surface> road, N m
  from where you are`); localStorage untouched.
- Rooms: a guest's position never leaves the device; a fix that arrives while a room is open is not used. The room's route
  message is `{t:'route', kind, query, seed}` with `query = ?drive=LAT,LON` for free drive: hosting a located free drive sends the
  snapped road point (5 decimals), as any free-drive host does.

## Steps
- [x] Core `StartHere`: fix kinds, `Decide` (switch / stay / ignore + LOG line), `Covered` (outline + buffer), `PickLayer`
- [x] `ShareLinks.StartsHere(query)`, `Compose(link, state, stage)`
- [x] `RoadGraph.NearestCarRoad` (Nearest over `CarWay` ways), Gameplay `StartSnap.Find` (layer choice, lane pose)
- [x] `geo.jslib` + `BrowserDom.GeoStart / GeoRead` (polled, no callbacks into C#)
- [x] `GameController.StartHere.cs`: ask at Boot, poll in Update, switch; snap in `CreateRoute` (free) and `PlanResume` (`at=`);
      address bar, SHARE and room guards; LOG lines without coordinates
- [x] `CarController.Place`: re-project along the route, `MayStand`
- [x] EditMode: `StartHereTests` (Core), `StartSnapTests` (pedestrian street / field 300 m / tunnel / deck / widening),
      `ShareStateTests` (StartsHere, no stage in the address); PlayMode `ObstacleTests` (house on a bend: car ends on the line)
- [x] Headless Chrome: Lillehammer house block, field 300 m from a road, Oslo footpath, Eidfjord bridge, Stockholm, denied;
      desktop + phone portrait; address bar / localStorage / console checked for coordinates; screenshots
- [x] Docs: Hud.uxml help, unity/README (start, links, privacy), CHANGES, ARCHITECTURE

## Review (2026-12-14)

**Tests.** EditMode 1198 / 1198 passed (9 new: `LocatedStartTests` 5, `StartSnapTests` 3, `ShareStateTests` 1), run again after the
last edit (1198 / 1198). PlayMode `ObstacleTests` 10 / 10 (2 new). TEMP-RED run with the old `Place` (no road-follow, no `MayStand`,
clone only): both new PlayMode tests fail as they should (car 2.25 m off the bend's line; car placed north at z 28 where it may not
stand); the pedestrian-street snap test also asserts that the old any-road query picks the pedestrian street.

**Browser** (dev build, isolated headless Chrome, one profile, CDP geolocation override + permission grant / deny, Pages layout with
the bundle; `?t=2026-06-20T13:00&w=clear` only, i.e. no stage link). Desktop 1600×900 and phone portrait 390×844 gave the same spots.

| start | LOG decision | car ends on | moved from the position | address bar |
|---|---|---|---|---|
| Lillehammer, inside a 2 400 m² building (61.11902, 10.46093) | starting free drive where you are | Fåberggata (primary, asphalt), 2.1 m from the centre line (right-hand lane) | 17.5 m | settings only |
| field 300 m from a road, Toten (60.73268, 10.73335) | starting free drive where you are | Almshøgda (ref 2362, secondary, asphalt), 1.6 m from the centre line (right-hand lane) | 300.8 m | settings only |
| footway in Slottsparken, Oslo (59.91636, 10.73008) | starting free drive where you are | Henrik Ibsens gate (secondary), 2.3 m from the centre line (right-hand lane) | 119.4 m | settings only |
| on Eidfjordelv bru (60.46768, 7.07144) | starting free drive where you are | the bridge deck (altitude 5.0 m), 2.1 m right of the centre | 1.6 m | settings only |
| Stockholm (59.3293, 18.0686) | outside Norway - starting in Oslo | Karl Johans gate (residential part) | (Oslo) | settings only |
| permission denied | not shared - starting in Oslo | Karl Johans gate | (Oslo) | settings only |
| `?drive=` into the Lillehammer building | (link) | Fåberggata, as above | 17.5 m | the link's stage |
| `?drive=Oslo&at=` the Slottsparken footway | (link) `link: at= was off the road …` | Henrik Ibsens gate | 119.4 m | the link's stage (no `at=`) |

Final build (4 reruns: Lillehammer, Eidfjord phone, Slottsparken, denied): `start: the car stands on asphalt, a road cars may use,
clear of houses and solids` each time; no `collision:` line (no placement walk, no house push) in any of the 18 runs. SHARE after a located start copied `?drive=<the car's spot>&…` (Lillehammer 61.11896,10.46063 vs the fix
61.11902,10.46093) and logged `share: link copied (where the car stands)`. Ready (start buffer met) 20–112 s; Oslo slowest.

**Privacy checks.** Address bar before and after START: settings only, never a stage or coordinates. localStorage: `rally.diag` and
`rally.welcomed` only; no coordinates of the position. Console: no coordinate of the position to 3 decimals; the time line says
`at 60.73,10.73` (2 decimals, area), and the existing overlay lines list map objects of the area (bridges, flagpoles, garden spruces)
with 5–6 decimals: area-level, not the player's spot (open issue below). Rooms: the route message is `{t:'route', kind, query, seed}`
with `query = ?drive=LAT,LON`; a fix is not used while a room is open; hosting a located free drive sends the snapped road spot.

**Where the plan was wrong.** It named the land outline (`NorwayOutline`) + 2 km for coverage; that outline misses Utsira, Røst,
Værøy, Hvasser and cuts Kirkenes and Henningsvær. The route map's own mask (template `norway-outline.json`: land, fjords and sea
to the EEZ) answers all of them and leaves Strömstad, Charlottenberg, Riksgränsen, Karigasniemi and Nikel out; the outline + 3 km
is only the fallback. Also not foreseen: the start-up diagnostics record copies console lines into localStorage, so it now drops
coordinate pairs.

**Open issues.** (1) The overlay / time / winter-road LOG lines keep area-level coordinates of map objects (2–6 decimals) in every
build; gating them behind `&log=debug` would remove even that. (2) A late answer after START ENGINE is dropped by the pure rule
(tested), but no browser run delays the browser's answer past START. (3) The last edit (an `at=` heading picks the lane when a free
start is snapped) ran through the EditMode suite, not through a browser build. (4) Phone screenshots show the ◀ ▶ touch buttons
without their glyphs in headless Chrome (not touched here).
