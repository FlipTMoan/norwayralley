# Grand Tour Norway — Unity 6 web build

_Updated 2026-12-26 (Unity: parked cars; Unity: FOLLOW MY GPS; JUMP is a setting); earlier 2026-12-25 (Unity: cyclists and pedestrians, MY BIRDS); earlier 2026-12-24 (tourist routes in advance, route screen tabs, 50 sights); earlier 2026-12-23 (Unity: safer friends' rooms; friends' cars drawn where they are now; sheep, lynx and red foxes); earlier 2026-12-22 (Unity: traffic cars that look like cars; petrol stations and shop signs, slow devices start sooner, road traffic P2; solid traffic cars, ships and the coastal express, New Year fireworks, wildlife in nature reserves, airport traffic); earlier 2026-12-21 (road traffic merged, off by default, throttled by the phone budget and QUALITY; the QUALITY ladder in the owner's order, 12 steps with full traffic, full birds and far traffic); earlier 2026-12-19 (nothing loads before START ENGINE: the start screen over a generated fjord picture, START loads the chosen route or spot or asks where you are then; the build stamp on the loading and start screens; a page of an older build reloads itself once for the new one; start diagnostics with `load:` lines every 5 s; AI opponents P0: `&opp=1` puts one AI car on a stage, debug only); earlier 2026-12-18 (room UI: the TEAM popup in one state at a time, a failed JOIN no longer leaves a dead room, the join card with a QR code of the room's join link made in the game, COPY LINK copies only the page and the room code); earlier 2026-12-17 (TEAM: the start screen's TEAM button and popup replace the DRIVE WITH FRIENDS panel, every player's health, connection, place and finish, `Y` while driving); earlier 2026-12-15 (friends rooms: every car starts on its own grid slot, friends' cars are solid, contacts push and damage both cars, learner none, `bump` message; the L plate: learner mode switched with a click on the L on the start screen or while driving, on for new players, carried by links, a run with it on at any moment marked L; route top 10 per route stage on the finish screen and in SETTINGS > TOP 10 LISTS, merged between friends in rooms, your own best learner run marked L, SETTINGS > NAME, `rally.top10` / `rally.playerId` / `rally.name`; 2026-12-14: light and air against photos: day exposure adapts under cloud and in twilight, bluer clear sky, low haze by weather, ground fog on some nights only; start where you are: without a link the game asks the browser for your position and starts free drive on the nearest road a car may use there, Oslo while it answers and when it cannot; every free-drive and `&at=` start goes onto a car road, clear of houses, walls, posts and rails, never onto a footpath; the position never reaches the address bar, links, storage or the LOG; 2026-12-13: SETTINGS > WHEEL FORCE / CONNECT WHEEL FORCE: force feedback and recentring for the Logitech G923 in Chrome / Edge (WebHID), `rally.wheelforce`, `&wheelflip=`; LEARNER on the start screen: the car is kept on the roads by a soft guide, slides less, shifts by itself, takes no damage and gets no time penalties, `&learner=`, `rally.learner`; SETTINGS > STEERING: TILT on phones with a motion sensor — tilt to steer, big BRAKE left and GAS right, `&steer=`; the traffic lights of one junction switch together, NVDB's pieces of a junction run as one controller; flagpoles at ~10 % of houses and the flag on flag days, `&flag=` / `&poles=`; sky and air: Hillaire sky, aerial perspective, cloud shadows, slope mist, grade; the car is chosen in SETTINGS → CAR, the start screen shows it and has no duplicate controls; SETTINGS > SPEEDOMETER: an analogue dial on the HUD by default, DIGITAL as before; 2026-12-11: reindeer, bear and wolf areas from the official open data in the map bundle, herds most often on the season's pastures; animals in free drive too, on the roads around and ahead of the car, the same ones on every visit, no time penalty there; a little ground fog over lakes, bogs and valley floors when the weather allows, `&fog=`; reindeer in the herding areas and on the wild reindeer fjell, Rudolph's red nose on 5 % of them in December, bears (never in winter) and wolves in their areas, `&reindeer` / `&bear` / `&wolf` / `&rudolph`; TIME: a graphical date and time picker — the months in their seasons, a day slider, a 24-hour strip with the sun, sunrise / sunset, midnight sun and polar night, live preview; links: one documented set of URL params — stage, `&at=` position, car, tyres, time, weather, camera, gearbox, sliding — the address bar follows the setup, SHARE copies the link with where the car stands; a struck moose or muskox splats blood, dies and lies on the road, a herd scatters, `&moose` / `&muskox`; CHOOSE ROUTE: one route list right of the map — MY ROUTES and the national tourist routes in one table with one search, ⇄ and DRIVE on every row, RENAME / DELETE on your own, a click draws any route on the map; debug window: COPY / F9 puts a snapshot with links on the clipboard, more lines (build, nearest road, season, weather, camera, graphics, last warnings), stays clear of the position map; CHOOSE ROUTE: ⇄ drives a route the other way — swap START / FINISH, or turn a saved or tourist route round — with arrows on the map and "A → B" in the rows; 2026-12-10: QUALITY in SETTINGS: AUTO turns one graphics feature off at a time when the game is slow; snow powder and gravel dust from the rear wheels; headlights light the road about 90 m ahead on dipped beam and 200 m on high beam; START ENGINE while loading starts the countdown once the stage is ready, one loading bar that never falls back; 2026-12-09: the real night sky: stars and the moon; clouds, light and fog from the MET Norway forecast, WEATHER setting and `&w=`; SETTINGS menu; winter roads from date and place, summer / winter / studded tyres; the real sun and time of day, TIME menu, night driving with headlights; lifelike moose, muskox on Dovrefjell; 2026-12-08: moose in the wildlife danger stretches instead of the placeholder capsules; CHOOSE ROUTE: map, place search, MY ROUTES and the national tourist routes on one screen; coarse terrain from the bundle with generated detail, the 1 m terrain only along the route; map data bundle: NVDB and OSM answered from pre-baked cells next to the game, the live services only where it has nothing; 2026-11-23: traffic lights from NVDB on a simulated cycle, +10 s for running a red; install and run on Linux, step by step; 2026-11-22: roads joined: one surface across every join, junction mouths with kerb radii and a broken edge line, centre dashes across joins, a view over the start while loading, the car's roads sooner in town; MY ROUTES: saved routes, downloaded and pinned for offline driving; 2026-11-20: direction arrow on the road ahead, checkered finish gate, ASPHALT / GRAVEL from the drawn road on stages; solid houses, trees, posts and rails at every placement and spin; gravel roads max 120 km/h, on the road while a wheel is on it; renamed to Grand Tour Norway; tidy start screen, log minimised with a progress bar, Esc / MENU back to the start screen; wheelspin and mud off road; car chooser: eight cars incl. two buggies, real top speeds, per-car off-road limit; 2026-11-19: real road signs; help screen, collision log lines, exhaust)._

The Unity rewrite of the browser game, named **Grand Tour Norway** since 2026-11-20 (the JS game keeps the name Retro
Norway Rally). The rename touched only what the player sees (`productName`, page and start-screen title, the loader,
debug window): C# namespaces `Rally.*`, the `_Rally` folder, the repo URL, room ids and the browser keys stay, so saved
settings (localStorage `rally.*`) and the tile cache (IndexedDB `rally-cache`) survive it. Unity's own `PlayerPrefs` /
`persistentDataPath` do depend on the product name, but the web game uses neither; in the editor the file cache moves to
`~/.config/unity3d/Filip Tobias Moan/Grand Tour Norway/rally-cache` (copy the old folder over to keep it).

The JS original lives in `../legacy-js/` and is still what
`npm run build` deploys to GitHub Pages. The Unity build is served next to it at
`/norwayralley/unity/`, published from this PC with `Tools/publish-web.sh` (see CI below).

## Install Unity and run the game on Linux

Tested on Linux Mint 22.1 (Ubuntu 24.04 base); Unity supports Ubuntu 22.04 / 24.04 and their derivatives.
You need about 15 GB free disk for the editor and the project's `Library/`, a GPU with Vulkan or OpenGL 4.5
drivers, and Python 3 (to serve the web build).

### 1. Install Unity Hub

```bash
wget -qO - https://hub.unity3d.com/linux/keys/public | gpg --dearmor | sudo tee /usr/share/keyrings/Unity_Technologies_ApS.gpg > /dev/null
sudo sh -c 'echo "deb [signed-by=/usr/share/keyrings/Unity_Technologies_ApS.gpg] https://hub.unity3d.com/linux/repos/deb stable main" > /etc/apt/sources.list.d/unityhub.list'
sudo apt update && sudo apt install unityhub
```

Start `unityhub`, sign in with a Unity ID and activate a free **Personal** licence (Preferences → Licenses).

### 2. Install the editor version this project uses

The version is in `ProjectSettings/ProjectVersion.txt`: **6000.6.9f1** (changeset `8c45277fb9c5`). In the Hub:
**Installs → Install Editor → Archive** → 6000.6.9f1, and tick **Web Build Support**. Or from a terminal:

```bash
unityhub -- --headless install --version 6000.6.9f1 --changeset 8c45277fb9c5 --module webgl
```

The editor lands in `~/Unity/Hub/Editor/6000.6.9f1/Editor/Unity`. The commands below call it `$UNITY`:

```bash
export UNITY=~/Unity/Hub/Editor/6000.6.9f1/Editor/Unity
```

### 3. Open the project and play in the editor

```bash
git clone https://github.com/FlipTMoan/norwayralley.git
cd norwayralley
```

In the Hub: **Projects → Add → Add project from disk** → the `unity/` folder, then open it. The first open restores
the packages in `Packages/manifest.json` (URP, Burst, Mathematics, Collections, Input System, Test Framework,
glTFast) and imports everything; that takes 10–20 minutes once. Open `Assets/_Rally/Scenes/Rally.unity` and press
**Play**. The scene has `UseFakeSources` on, so this first run needs no network; untick it on the GameController
to load real Norway (details: `Assets/_Rally/Runtime/Gameplay/SCENE.md`). If the scene is missing or broken,
**Rally → Build Bootstrap Scene** recreates it (headless: `$UNITY -batchmode -nographics -quit -projectPath . -executeMethod Rally.Editor.SceneBuilder.Build`).

### 4. Build the web version and play it in the browser

This is the real game: live terrain, roads and signs from Kartverket, OSM and NVDB, cached in the browser.

```bash
cd unity
$UNITY -batchmode -nographics -quit -projectPath . -executeMethod Rally.Editor.BuildWeb.BuildDevFromMenu -logFile build.log
cd Build/WebDev && python3 -m http.server 8091
# open http://localhost:8091/ in Chrome or Edge (WebGPU; Firefox falls back to WebGL 2)
```

Close the editor first: only one Unity instance may have the project open. The build takes 5–15 minutes; check
`build.log` if `Build/WebDev` stays empty. **Rally → Build Web (dev, Build/WebDev, symbols)** does the same from the
editor menu; **Rally → Build Web (Brotli, WebGPU)** / `BuildFromMenu` makes the release build in `Build/Web`. Other
devices on your network can play at `http://<this machine's IP>:8091/`. Hard-refresh (Ctrl+Shift+R) after a rebuild.

### Troubleshooting

- **"No valid Unity Editor license found"** in batch mode: open the Hub once and activate the Personal licence.
- **The project opens in Safe Mode:** a compile error; see the Console. Delete `unity/Library/` to force a clean
  reimport if packages are corrupted.
- **Another Unity instance is running:** batch commands fail while the editor has the project open; check with
  `pgrep -a "^Unity"`.
- **Black or pink world in the browser:** the browser lacks WebGPU and WebGL 2 failed; try current Chrome, and see
  "WebGPU or WebGL 2?" below.

## Run the EditMode tests

**Window → General → Test Runner → EditMode → Run All.** The Geo tests
(`Assets/_Rally/Tests/EditMode/Geo`) need no network: they decode a synthetic GeoTIFF, build the
Overpass / OSRM / SR16 / NVDB request strings and check them against the JS, race fake Overpass
mirrors, and run the cache (no eviction, full store, version sweep) and the circuit breaker on a fake clock.

Headless (what CI does):

```bash
$UNITY -batchmode -nographics -projectPath unity -runTests -testPlatform EditMode -testResults results.xml
```

The PlayMode smoke test (`Assets/_Rally/Tests/PlayMode`) boots the bootstrap scene offline, starts the
engine and checks that the car drives; it needs a real GPU, so drop `-nographics` and run it with a display:

```bash
$UNITY -batchmode -projectPath unity -runTests -testPlatform PlayMode -testResults results.xml
```

## Build for the web

**Rally → Build Web (Brotli, WebGPU)** in the editor menu, or headless:

```bash
$UNITY -batchmode -nographics -quit -projectPath unity -executeMethod Rally.Editor.BuildWeb.BuildFromMenu
```

Output goes to `unity/Build/Web`. Work-in-progress builds go to `unity/Build/WebDev` instead (with the wasm function
names embedded, so a stack trace is readable): **Rally → Build Web (dev, Build/WebDev, symbols)** or
`-executeMethod Rally.Editor.BuildWeb.BuildDevFromMenu`. A build takes minutes and writes its files one by one, so
never build into the folder someone is playing from; copy a checked build over. `Assets/_Rally/Editor/BuildWeb.cs` applies the Player Settings
before building, so the editor and CI agree. If you want to set them by hand
(**Edit → Project Settings → Player → Web tab**):

- **Publishing Settings → Compression Format: Brotli**, **Decompression Fallback: on**.
  GitHub Pages cannot send `Content-Encoding: br`, so the Unity loader must inflate the `.br` files
  itself; without the fallback the page shows "Unable to parse Build/….framework.js.br".
- **Resolution and Presentation → WebGL Template: Rally** (`Assets/WebGLTemplates/Rally`).
- **Other Settings → Graphics APIs**: untick *Auto Graphics API*, order **WebGPU, OpenGLES3**
  (WebGL 2 is the fallback). Colour space Linear, IL2CPP, Release.
- **Publishing Settings → Memory**: initial 256 MB, maximum 4096 MB, growth mode Geometric (the heap never shrinks; see ARCHITECTURE "Unity memory in the browser")
  (step 0.2, cap 96 MB). Data caching on.

## Run the web build locally

The template loads the Unity files with the decompression fallback, so any static server works:

```bash
python3 unity/Tools/serve.py              # serves unity/Build/Web at http://localhost:8000/ (127.0.0.1 only)
python3 unity/Tools/serve.py DIR --port N # another folder, e.g. one with unity/ and data/ side by side
```

`serve.py` is a static server that also keeps the game's log as text (2026-12-20): a page opened from localhost sends every
start-up and game line, whole and timestamped, every 2 s and when it closes; each page load is written to
`unity/Logs/web/<date>-<time>-<id>.log` and copied to `unity/Logs/web/latest.log` (git-ignored). `python3 -m http.server`
works too, without the log files (the page stops sending after the first refused post); the live site sends nothing.

**Map services from this machine** (owner 2026-12-22). A page opened through `serve.py` on localhost asks Kartverket (1 m terrain), NIBIO,
NVDB, Overpass and OSRM through `/__mirror/`: every good answer is kept in `~/rally-bake/raw/mirror/<host>/` (with a `.json` saying what
it is) and read from there the next time. Use it for all browser tests; `--offline` asks no service at all, `&live=1` in the page's link
goes past the mirror (a last check of the real services). Weather and ferry times stay live. Put `data` beside `unity` in the served
folder as a link to the local copy of the bundle, so nothing is loaded from GitHub either.

Graphics API: the loader takes WebGPU where the browser offers it, except on Macs with an Intel or AMD GPU (before 2020;
Chrome's WebGPU is where a 2015 MacBook Pro hung on the loading screen) and on iPhone / iPad (Safari's WebGPU froze the start at ~90 %, 2026-12-13), which get WebGL 2. `?gl=webgl2` forces WebGL 2,
`?gl=webgpu` WebGPU, `?gl=auto` goes back to the automatic choice; the choice is remembered (localStorage `rally.gl`). If the
start does not move for 60 s, the loading screen shows its status again with STUCK? TRY SIMPLER GRAPHICS (WebGL 2).

Full screen on phones (2026-12-13): on a touch screen the first tap on the game (START ENGINE, or whatever is tapped
first) goes full screen with the browser's bars hidden (Android Chrome); leaving it (Back) is respected for the rest of the
visit. iPhone Safari has no full-screen API for pages, so the game is a home-screen app (`manifest.webmanifest`,
`icon-180/192/512.png`, `apple-mobile-web-app-capable`): Share → Add to Home Screen, then it opens from its icon without
Safari's bars; a hint says so once on iPhone (localStorage `rally.homeHint`).

Start-up diagnostics (2026-12-13): a window at the bottom of the loading screen lists each start step with its time
(graphics chosen, loader script, download per 10 %, the build files with size and time, wasm compile / instantiate,
"downloads done, starting the engine", engine started, the game's own boot lines, game ready), the wasm heap, every
console line, error and failed request. COPY puts it all on the clipboard for a bug report, X closes it. It is saved as it
grows (localStorage `rally.diag`), so after a tab that iOS killed and reloaded it shows LAST START STOPPED AT: … from the
attempt before. It opens by itself on iPhone / iPad, after a start that never finished, when a step takes over 60 s, and
with `?diag=1` (which also keeps it open after the start); elsewhere it stays hidden. The
console says which one was used (`[Rally] graphics: …`).
Since 2026-12-20 (owner: "Add more relevant log of startup. Also filterable on warnings and errors"): filter buttons **STEPS**
(the default: steps, downloads, wasm, errors), **ALL** (every console line too), **WARN** (warnings and errors) and **ERR**
(errors only), with the counts in the bar (`· 3 warn · 1 ERR`) and a WARNINGS AND ERRORS block in COPY; and more facts at
the top: window size and orientation, language and time zone, network type and speed (where the browser tells), JS heap limit,
IndexedDB (the build cache) and storage used of the quota, and a WebGL 2 probe before the engine starts (GPU name, max
texture and renderbuffer size, ASTC / ETC / S3TC; "no context" as an error), a MEM line each time the game's heap grows (with the JS heap where the browser
tells; the bar shows both), plus Unity's canvas losing or failing to create
its WebGL context (an iPad stopped at "Texture has out of range width (got 4 max supported 0)").
Since 2026-12-19 its first line is the build stamp (`build 008444c 2026-12-19 05:32:10 UTC`, the same stamp stands in a corner of
the loading screen, under the start screen's credits and in F10); COPY adds the copy time and the seconds since the page start;
the game's `start:`, `stage:`, `location:`, `stream:` lines and, while a stage load waits, a `load:` line every 5 s (`load: 25 s,
waiting for the roads of the start tiles; terrain 4/4, roads 1/4, roads 3; 0 queued; requests open 2, done 41 (6.3 MB)`) stay
with the steps. The stage load after START ENGINE counts as an unfinished start until the game is ready (the crash guard). When the browser takes the graphics memory back or the game throws, the page shows a window of its own with RELOAD (`rallyStop`); after a lost context that start is light.
Since 2026-12-24 a start counts as finished only 20 s after the game is ready, or when the player leaves the page: a tab the phone kills just after
that is reported at the next start too. The heap is what the game uses of its memory, not the size (on iPhone the memory is reserved at once), and COPY's line
`GAME MEMORY` also tells how often it grew and how long that took: growths of more than a few milliseconds mean the browser copied it all. New lines: `VIEW` when it changes (the canvas on the page and its buffer in pixels, the window, Safari's
zoom), `STALL` when the page stood still for more than 1.5 s; COPY starts with the view now and the longest stall. A lost WebGL context opens the window.

Stale page (2026-12-19): a phone may keep an index.html of an older deploy. Before the big files index.html fetches `version.json`
(written beside it by `BuildWeb`, fetched uncached, 2.5 s at most) and, when it names another build, reloads once with `?fresh=…`
(taken out of the address at once; sessionStorage `rally.fresh` makes it once per tab, nothing of the drive goes into the URL); a
build file missing while starting (a 404, the wasm "magic word" error, the loader script) does the same. After that one reload a
failure shows its reason and a RELOAD button on the loading screen. Offline (no answer) the page starts what it has.
`publish-web.sh` keeps the previous build's files on Pages for one more publish, so a page from before this check still starts.

What takes time on a device is always in the LOG, and in the debug text (F10, COPY or F9; on a phone tap the speedometer) under `[timings]`: every 10 s of driving a
`timings:` line, a `slow frame:` line for one over 0.1 s (at most one in 5 s), and a `start-up:` line per step of the start. In a `timings:` line "the game" is our own
code, "drawing calls" the engine's drawing step (sorting what is seen and sending the calls; it also waits there when the graphics chip is behind), "the engine" the rest of Unity's loop, and "outside the
game" everything between two loops: the browser, the graphics chip or the wait for the screen, which cannot be told apart from here. The graphics chip has a number only where
the browser offers its timer (WebGL 2, `EXT_disjoint_timer_query_webgl2`); else the line says why not. The five things that took most are own times: what runs inside another
section is not counted twice. "Memory" is the managed heap in use and its size, and the used part of the page's wasm memory.
Once a minute of driving a `collector:` line says how often the collector of the game's memory stopped the game, the longest stop, all of them together, and the heap in use (`GcPace`). It waits for 32 MB given out on phones
and 48 MB elsewhere; `&gcwait=16` in the link gives Unity's own pace back, to compare.

Frame-rate check: add `bench` to the query (`?seed=beef;59.6501,6.34968&bench`): the car drives the stage for 60 s
with the ScriptedDriver and the console gets a `bench:` line every 10 s (frame time average / p95, trees drawn). The
debug window (F10 / F3) shows the same frame-time numbers while you play. Add `probe` too (`&bench&probe`) and every frame
over 33 ms is logged (`probe:`) with its sections (FrameProbe) and Unity's player-loop phases (`.loop.Update`,
`.loop.PostLateUpdate` = rendering …; "other" is time outside them: waiting for the GPU or the browser); at the end of the
bench a `bench: 60 s` line gives average, p95, p99 and the worst frame and `bench: section totals` where the time went.
`&bench` pins QUALITY at HIGH (add `&quality=auto` to bench the automatic quality); `&qsweep` measures every QUALITY step
standing at the start (Settings below).
For a measurement that the agents' shared Chrome cannot distort, `Rally.Editor.BuildWeb.BuildDevReleaseLike` builds the
release settings with function names into `Build/WebDev` (for a CPU profile in an own `--headless=new --enable-gpu
--use-angle=gl` Chrome).

The Leaflet map tiles, PeerJS and the geodata services (Kartverket WCS, Overpass,
NVDB, OSRM; NIBIO SR16 only where the bundle has no forest cell) are fetched live (the map's place search asks Kartverket's stedsnavn API directly, uncached) and cached in IndexedDB (`rally-cache`, the same database the JS game
uses). In the editor the same cache lives under `Application.persistentDataPath/rally-cache`.

### Local cache: kept until the player clears it (2026-12-11)

Owner: "Make sure cached data stay put on local machine, and are not removed unless versioning requires it or user asks for it".

- **No eviction.** `Geo/Cache/GeoCache` deletes only (a) entries of an old data version (the version sweep below), (b) a
  damaged entry, fetched again (`GeoCache.Intact`), (c) what the player clears. There is no LRU any more.
- **Full.** The write limit (`GeoCache.Budget`: at most 32 GB, never filling the disk past 90 %; in a browser 90 % of the
  quota, re-measured at start, every 5 min and every 256 MB written) or a refused write (IndexedDB `QuotaExceededError`,
  a full disk in the editor: `CacheFullException`) makes the cache `Full`: new answers are used but not stored, nothing is
  deleted, a refused store is not asked again until a re-measure 5 min later finds room. The start-screen line says
  `FULL: new map data is not stored, CLEAR frees room`; the log has one warning. A saved-route download that fetched data
  the full cache did not keep ends as `NOT STORED: CACHE FULL` on its MY ROUTES row, not "done" (`PinningCache.NotStored`:
  an answer that cannot be pinned was not stored), and downloads again once the cache has room (CLEAR CACHE, KEEP MY
  ROUTES, or the 10-minute retry after a re-measure found room).
- **The JS game** (`legacy-js/src/cache.js`, same IndexedDB on the origin) follows the same rule: no eviction (its backends
  have no per-key delete at all), writing stops at its limit or on `QuotaExceededError`, and only its CLEAR empties the
  store (which clears the Unity game's entries too: one shared database). It has no versioned keys, so no sweep.
- **Persistent storage.** `navigator.storage.persist()` keeps the browser from clearing the store under storage pressure.
  It is asked when the first stage's sources are made (the session's first cache write): Chrome, Edge and Safari answer
  silently (Chrome grants it to sites used often or bookmarked, so a refusal is asked again next session). Firefox shows a
  permission prompt, so at the session start it is only checked (`persisted()`), and asked at the first SAVE ROUTE. The
  state shows in SETTINGS → LOCAL CACHE, in the debug window (`cache …` line) and, when refused, in MY ROUTES.
- **Clearing.** SETTINGS → LOCAL CACHE → CLEAR CACHE (press twice) removes every entry no saved route pins: the fetched map
  data and the start screen's stored view. MY BIRDS (localStorage) is not touched. MY ROUTES and their downloads stay (since 2026-12-21 there is no button that clears
  them; DELETE in MY ROUTES removes a route).
  Baked tracks (`rally-bakes`) belong to their routes and are not touched.
- **Version sweep** (`Geo/Cache/CacheVersions`, once a session, 30 s after the first stage is ready, 200 keys per IndexedDB
  transaction with a pause between): `osmroads{N}:` with N below `CacheVersions.OldestRoadsVersionRead` (=
  `OverpassQuery.RoadsVersion`); bundle files `…/data/{folder}/{file}?v={stamp}` whose stamp is not the manifest's stamp
  for that folder (`BundleSource.StaleRule`; only when the manifest loaded); weather forecasts of an hour older than the
  last one. Kept on purpose: `overpass2:`/`overpass3:` (still read as fallbacks), `overpass:` and every other key of the
  JS game on the same origin. A saved route that had pinned a removed entry downloads again (only what is missing).
- **A data-bundle publish** changes the stamps of the folders whose files changed (`bake_global.py stamps`, a content hash
  per folder): those folders' files are fetched again and their old copies swept; unchanged folders stay cached. New far
  terrain (`far/`) only adds files. Granularity is the folder: one changed `roads/` cell refetches all of `roads/`.
- **Unity's loader cache** (`UnityCache`, Cache Storage + IndexedDB, `dataCaching`) is Unity's own: it removes entries of
  another `productVersion` and trims the rest to 1 GB by last access. `productVersion` stays `1.0`, and build files are
  named by hash, so old builds' `.data`/`.wasm` (~47 MB each) pile up until that 1 GB is reached and then go oldest first.

### WebGPU or WebGL 2?

The build lists WebGPU first and falls back to WebGL 2 (GLES 3.0: no compute, Burst carve + CPU scatter, see
`README-world.md`). Unity's console line `Renderer: WebKit WebGL / OpenGL ES 3.0` means WebGL 2 was picked; the
quick check is `navigator.gpu` in the DevTools console (`undefined` = no WebGPU in this browser). Chrome on Linux
ships WebGPU behind a flag in many versions: `chrome://flags/#enable-unsafe-webgpu` (and a recent Chrome; Vulkan
on the GPU helps), then reload. Nothing in the build changes the browser's choice.

## Links (2026-12-11)

Every stage and setup is a link (`Gameplay/ShareLinks.cs`, tests `ShareStateTests`). The stage comes first, in the formats
legacy-js reads too; the rest follows in this order (`&` between them):

| param | values | written to the address bar |
|---|---|---|
| `route=osrm:LAT,LON;LAT,LON;PROFILE` | a route stage (profile driving, cycling or foot); ⇄ = the ends swapped | stage |
| `route=demo:LAT,LON;LAT,LON` | the demo stage | stage |
| `seed=HEX;LAT,LON` | an endless stage from that start | stage |
| `drive=LAT,LON` | free drive there | stage |
| `at=LAT,LON,HEADING` | the car starts here, heading in degrees clockwise from true north (leave it out: along the road); off the road (a field, a house, a footpath) it starts on the nearest road instead (free drive: the nearest car road; a stage: the stage road), see "Start where you are"; the world loads around it first, R restarts here; ignored on an endless stage (it is walked from its start as it is driven) | only by SHARE |
| `car=` | porsche, carrera, turbo930, volvo240, mv6, ranger, baja, type736 | always |
| `tyres=` | summer, winter, studded | always |
| `t=` | dawn, noon, midday, dusk, night, or `2026-12-24T15:00` (Norwegian time); NOW = no `t` | when not NOW |
| `w=` | live, clear, few, partly, overcast, fog | always |
| `wind=` | calm, breeze, strong; AUTO = no `wind` | when not AUTO |
| `aurora=` | 1, 0: NORTHERN LIGHTS ON / OFF | when not AUTO |
| `cam=` | overhead, chase, seat | when not chase |
| `gear=` | auto, manual | always |
| `slide=` | 0-3 (minimal, normal, medium, loose) | always |
| `quality=` | auto, high, medium, low | never (read only) |
| `sound=` | on, off | never (read only) |
| `steer=` | buttons, tilt (phones with a motion sensor) | never (read only) |
| `learner=` | 1, 0 (also on, off): LEARNER mode (the L plate) | always (since 2026-12-15) |
| `track=gps` | START ENGINE follows the device's GPS (see "Follow my GPS") | never (read only; STOP FOLLOWING drops it) |
| `wheelflip=` | 1, 0: turn the wheel force's direction round (stored in `rally.wheelforce.flip`) | never (read only) |

- **Precedence**: a link's params apply for that visit and win over the saved settings (localStorage `rally.*`), which they
  never overwrite; a change in SETTINGS is the player's own and is saved as before (and only that setting is saved). Changed before START ENGINE it also
  leaves the link START is about to load (`GameController.SettingChosen`, 2026-12-24), or the link's old car came back.
  `quality=`, `sound=` and `steer=` are this device's preferences: read from a link, never written into one, and dropped
  from the address bar once changed in SETTINGS. `learner=` is written (SHARE and the address bar), so a friend drives the link as
  the sharer does; a click on the L plate saves the new choice. A value the game does not understand is ignored (the saved setting stays) and logged
  as `link: ignored w=sunnyish`; what a link set is logged as `link: car volvo240, manual gearbox, … (for this visit, not
  saved)`. Other keys (`gl=`, `bench`, `probe`, `log=`, `opp=`, `loadview` (the 3D view keeps drawing behind the start picture while the first stage loads: an A/B switch), `moose`, `muskox`, `reindeer`, `bear`, `wolf`, `sheep`, `lynx`, `fox`, `rudolph`, `xmas=` …) are left alone. `&xmas=1` shows the Christmas
  lights (window candles and stars, lit garden spruces; README-world "Christmas lights") whatever the date, `&xmas=0` hides them.
  `&works=N` sets a roadworks site N m ahead, `&works=0` none (see "Roadworks"). `&mode=race&opp=N&skill=easy|normal|hard` races N AI cars on a stage (see "AI opponents"). `&planes=0` hides the planes in the sky (`live`: see Weather). `&fireworks=0` hides the New Year fireworks, `&fireworks=N` fires N times as many (Fireworks, see Weather). `&trout=0` hides the trout (README-world "Trout"). `&naturelook=0` draws grass and trees in the light before 26 December 2026, to compare (README-world "Natural colours"). `&birds=0` hides the birds, `&birds=N` shows N times as many (Birds). `&flag=1` flies the Norwegian flag on the house flagpoles whatever the date and hour, `&flag=0` leaves them bare, `&poles=0`
  hides the poles (README-world "Flagpoles and flag days").
- **Address bar**: checked once a second and replaced (`history.replaceState`) only when the stage or a setting changed —
  never with the car's position, so driving does not touch it. A start without a link (where you are, or Oslo) writes the
  settings only, no stage, so a reload asks for the position again. The settings players save (car, tyres, weather, gearbox,
  sliding) are always written, so a friend with other saved settings lands in the same setup.
- **SHARE** (start screen; Esc or MENU while driving): the full link with `&at=` where the car stands (left out on the start
  line) to the clipboard (`BrowserDom.ClipboardWrite`, the debug window's COPY uses the same), the status line says LINK
  COPIED, and the log has `share: <link>`.
- Old links keep working: links without the new params use the saved settings; legacy-js reads only the stage (`at=` is not
  `drive=`, so a route link with a position still opens the route there). Friends rooms send only the stage.

## Nothing loads before START ENGINE (2026-12-19)

Owner: "Do not start loading location data at start. Instead use a generated background image. Only start loading game data when
user clicks start (for current location if no route or spot is chosen, if chosen use that)" (plan `tasks/plan_20261219_slow_start.md`;
`Gameplay/StartChoice`, `Gameplay/GameController.StartChoice.cs`, `World/StartBackdrop`).

- The page opens on the start screen over a view from your last drive (2026-12-19: kept while driving — the first after 20 s, then
  every 45 s at a moment on the ground at 30 km/h or more, out of tunnels and with the scenery ready, and at a stage finish; the
  camera's picture without the HUD, ≤ 960 px, a JPEG in the browser's IndexedDB, `ui:lastview`; `Gameplay/LastViewRule`,
  `GameController.LastView.cs`). Before the first drive, or after CLEAR in SETTINGS, a generated picture (a fjord at dusk drawn in
  code for the screen's shape, no download, `World/StartBackdrop`), which also shows for the moment the kept view takes to read. No location is asked and no map data (bundle, terrain, Overpass, NVDB, forecast) is fetched, no world
  is built. The start screen's info line says what START ENGINE will load; a named route (MY ROUTES or a National Tourist Route)
  puts its name in place of NORWAY under GRAND TOUR (owner 2026-12-20, `GameController.UpdateStartTitle`).
  The CHOOSE ROUTE button says what is chosen (owner 2026-12-22, `StartChoice.ButtonText`): the route's or searched place's name, else
  the closest village, town or city district (`PlaceNames`, a table in the build from `bake/bake_place_names.py`).
- **START ENGINE** (or Enter) loads: the chosen **route** (a link's `route=` / `seed=`, or a route, saved route or tourist route picked
  on CHOOSE ROUTE), the chosen **spot** (`drive=`, `at=`, FREE DRIVE HERE on the map), or with nothing chosen free drive **where you
  are**: the browser is asked then (a permission prompt gets 15 s); refused, outside Norway or no answer → Karl Johans gate, Oslo,
  with one LOG line (`location: answered after 2.1 s - not shared - starting in Oslo`). The countdown starts once the start is ready.
- A choice on CHOOSE ROUTE before anything loaded waits for START too (status line `START ENGINE LOADS THE CHOSEN ROUTE`); once a world
  is loaded (MENU while driving) a new choice loads at once, as before.
- **A load that fails** (2026-12-24: the route server did not answer and the start screen said ROUTING for ever): the line under START ENGINE says
  `LOAD FAILED: … · START ENGINE TRIES AGAIN` (`GameController.LoadFailed`, `StartChoice.Failed`) and the choice waits for START again. A driving
  route is asked of a second server when the first gives no answer in 8 s (`OsrmRouter.Ask`). A read from the browser's
  store (IndexedDB) and the end of a write are waited for 8 s at most, 1 s once a read was missed and until the store answers again; a
  slow write goes on by itself (`idb.jslib`, `once`).
- **At once, without START**: a drive the phone dropped and the game carries on (`rally.resume`), `?bench`, `&qsweep`, editor / batch
  runs (PreviewShots, PlayMode tests). A friends room's stage loads when the host sends it (START as a guest only says "go").
- SHARE before anything loaded says `NOTHING TO SHARE YET`. LOG: `start: waiting for START ENGINE, nothing loaded yet (it loads …)`,
  `start: START ENGINE pressed, loading …`.

## Start where you are (2026-12-14; asked at START ENGINE since 2026-12-19)

Owner: "The default start point if no route is selected is current location in free drive mode. Make sure to start at closest
road, not inside houses and other structures." (plan `tasks/plan_20261214_start_here.md`; `Gameplay/GameController.StartHere.cs`,
`Core/LocatedStart`, `Gameplay/StartSnap`, `Plugins/WebGL/geo.jslib`).

- **When**: a visit whose link has no stage (`route=`, `seed=`, `drive=`) and no `at=`; settings (`car=`, `t=` …) and debug flags do
  not count. The game asks the browser when START ENGINE is pressed (`navigator.geolocation`, low accuracy, 8 s once allowed, a fix
  up to 5 minutes old is fine; a prompt left open: 15 s) and loads free drive there; nothing loads before (see above). A route picked
  meanwhile, or a friends room open, wins over the answer.
- **Oslo instead**, with one LOG line: `location: not shared - starting in Oslo` (refused), `not available in this browser`,
  `no answer` (no answer in 15 s), `not found`, `outside Norway` (outside the
  route map's mask, `WebGLTemplates/Rally/norway-outline.json`: land, fjords and sea out to the economic zone, so islands count and
  Sweden, Finland and Russia do not; the land outline + 3 km if the mask cannot be loaded).
- **On the closest road, never inside a structure** (every free-drive start and every `&at=` start, not only this one): the nearest
  road a car may use (`RoadGraph.NearestCarRoad`: not a pedestrian street or busway; footways, cycleways and paths are never
  candidates) within 1 km, then 2.5 km and 4 km once those tiles' roads are in; none at all: the pin, as before. The car stands in
  the right-hand lane facing along the road (a one-way road: its way). A bridge deck counts like a road (the car stands on the
  deck, not in the river); a tunnel counts 60 m further than an open road (a phone over a tunnel is on the ground), and the car
  then stands on its floor. An `&at=` spot already on a car surface (road, car park, deck, tunnel) is kept exactly. On the spot
  `CarController.Place` moves a car whose box touches a house footprint or a solid (walls, posts, trees, bridge rails, tunnel walls)
  along the road (2 m steps, both ways, up to 60 m, following the bend) to the first free spot, never onto ground a car may not
  use. LOG: `start: on the road (asphalt), 37 m from where you are` (or `from the pin`).
- **Privacy**: the position is used for the stage load and the map-data requests of that area (the bundle, NVDB, Overpass, the
  terrain, MET Norway's forecast) and nothing else. It is never written to the address bar (no stage there, see above), to a link
  or to localStorage (but the place of a bird the player clicks is kept in MY BIRDS, on this device only), and a located start puts no coordinates in the LOG / console (`stage: loading free drive where you are`;
  the area-level lines of the time, winter road, lake ice and weather keep their two decimals, about 1 km; the overlay lines still
  list map objects of the area, such as bridges and flagpoles, and the start-up diagnostics record the template keeps in
  localStorage `rally.diag` replaces every coordinate pair in its log lines by `(lat,lon)`). SHARE, only when pressed,
  copies free drive where the car stands (as `drive=` and `at=`), never the browser's fix. Rooms: the route message is
  `{t:'route', kind, query, seed}` with `query = ?drive=LAT,LON` for free drive; a guest's own position never leaves the device, a
  position that arrives while a room is open is not used, and a player who hosts a located free drive sends the snapped road
  spot (5 decimals) once the car is placed, as any free-drive host does.
- Tests: `Core/LocatedStartTests` (answers, the mask and the outline, the level), `Gameplay/StartSnapTests` (pedestrian street,
  field, widening, deck, tunnel), `ShareStateTests` (which visits start here, the address bar without a stage), PlayMode
  `ObstacleTests` (a car placed in a house on a bend ends on the line; it moves only where it may stand).

## Follow my GPS (2026-12-26)

Owner: "Add a tracking mode where game uses GPS to place car at the right spot in right direction w bcontinous tracking" (plan
`tasks/plan_20261226_gps_tracking.md`; `Gameplay/GameController.Gps.cs`, `GpsFilter`, `GpsMatcher`, `GpsFollower`, `Vehicle/CarMove`,
`Plugins/WebGL/geo.jslib`). For a passenger with a phone or tablet in a real car, not for the driver.

- **MODE: FOLLOW GPS** on the start screen (FREE, RACE, FOLLOW GPS; owner: "Let follow gps be one of the driving modes together w free and race") and START ENGINE, or START ENGINE on a link with `&track=gps` or `&mode=gps`; the mode is for the visit, never saved: the browser asks for the position (high accuracy), the world loads
  there as free drive, and the game's car goes where the real one goes: the same road, the right-hand lane, the same speed. From MENU while driving the same button
  starts or stops it; **STOP FOLLOWING** among the buttons gives the player the wheel right there, the car rolling as it was.
- The car is drawn **1.2 s behind** the positions, so that it moves evenly between them. It is moved, not driven: height, tilt and bank from the
  drawn road, wheels, steering, gears, engine sound and brake lamps from the speed. No crashes, damage, fines, red lights, clock, race, learner pull,
  animals, cyclists or made-up roadworks; the game's traffic ahead goes at least as fast, and leaves the road before it would be hit. Cameras and looking round work.
- **Without a signal** it goes on at the last speed: all the way through a tunnel, elsewhere for 8 s and then slower until it stands after 18 s. Back in reach it catches
  up smoothly. More than 300 m off (the first position, a ferry's far quay) the picture goes dark, the place loads, and it lights up again; more than 5 km off the place loads as a new start.
- **No road near** (a car park, a ferry): the plain, smoothed position; over water the car stands level on the water.
- **The status line**: `WAITING FOR GPS`, `WEAK GPS SIGNAL`, `TUNNEL: GOING ON WITHOUT GPS`, `NO GPS SIGNAL`, `LOADING THE ROAD`; it stops with `NO PERMISSION: ALLOW YOUR POSITION IN THE BROWSER`, `NO GPS IN THIS BROWSER`
  or `OUTSIDE NORWAY: NO ROADS HERE`. After a refusal the browser's settings for the page must allow the position again.
- **Battery**: positions and the screen lock (`navigator.wakeLock`, iPhone from iOS 16.4) only while following and while the page is seen; hidden, both end, and go on when it is seen again.
- **Privacy**: the position is used on this page only. Not in the address bar, a link or the copied debug report (two decimals there); SHARE, HOST and JOIN refuse while it follows, and a room that opens anyway (an invite
  answered late) ends the following first. While it follows every LOG line goes through `GpsLog.WithoutPlace`: degrees cut to two decimals, map tiles, grid places and road numbers left out.
  Fetched: the map pieces of the area, as on any drive there; MAP, the small map (K) and the 3D map (Shift+K) fetch map pictures round the car when the player opens them. Kept on the device as on any drive: the last view's
  picture for the start screen, stamps of sights passed, and the place of a bird the player clicks. After STOP FOLLOWING it is a drive as any other: SHARE copies where the car stands, and hosting a room sends the road spot the drive started from.
- **LOG**: one line at every change and every 30 s (every 10 s before the first position): `gps: on, following on the road; matched to a primary, 62 km/h; position 0.8 s old, accuracy 8 m; 30 come, 1 not used`; `gps: moves the car from now on` for every new car.
- **How well it follows** (`GpsTrackTests`: made-up drives over made-up roads, positions as a phone's: an error that wanders over half a minute, 1 a second, 0.1-0.4 s late; 8 drives each,
  measured against the real car at the moment drawn, the first 10 s left out; the filter was tuned on these same roads):

  | drive | right road, error 5 / 10 / 15 m | sideways, mean (10 m) | lengthwise, mean (10 m) |
  |---|---|---|---|
  | town, 80 m blocks, 7 turns | 100 / 99.6 / 99.3 % | 0.4 m | 4.1 m |
  | the same, a browser that gives no speed or course | 98.4 / 95.9 / 93.7 % | 2.5 m | 6.9 m |
  | motorway, a road 25 m beside it | 100 / 100 / 98.5 % | 0.0 m | 5.0 m |
  | that road, the motorway beside it | 100 / 97.9 / 100 % | 0.5 m | 4.7 m |
  | off the motorway by a slip road | 94.8 / 92.5 / 93.3 % | 0.6 m | 5.2 m |
  | roundabout | 100 / 99.4 / 97.4 % | 0.4 m | 3.8 m |
  | bridge over a motorway | 100 / 100 / 99.8 % | 0.0 m | 3.2 m |
  | tunnel of 3 km without a signal | 99.4 / 99.4 / 99.6 % | 0.1 m | 26.5 m |
  | 45 s at a red light (it does not creep) | 99.9 / 99.8 / 99.3 % | 0.3 m | 3.5 m |
  | ferry, 5 km | 99.9 / 99.8 / 99.7 % | 3.8 m | 4.8 m |
  | start on a car park (from 2 s) | 96.2 / 96.2 / 96.3 % | 2.6 m | 4.6 m |

  In a slip road the first seconds look like the motorway: the car takes the wrong one for up to some seconds and slides over.
- **On real roads** (the bundle's own map, made-up positions 5-15 m off, 9 drives each; outside Unity): 2 km through Trondheim with a stop, and 6.6 km at 80 km/h through Sløverfjordtunnelen in Lofoten (3.3 km without a signal). Once under
  way the car was never more than 8 m off the driven line, the tunnel's far end was reached 45-50 m wrong at most (95 %), and only the first position was a jump.
- **In the web build** (headless Chrome with set positions, WebGL 2): the Trondheim drive at desktop size, within 5 m of the driven lane 99.5 % of the time, 2.3 m off lengthwise on average; the tunnel at 393x852 with an iPhone's user agent, always within 5 m, at most
  52 m wrong lengthwise at the tunnel's far end (positions 5 m off, made up). A leap of 0.9 km went dark for some seconds, one of 600 km loaded anew.
- **Weak spots**: a start while the real car *stands*: a position more than about 10 m off can put the car beside the road or on a side road, until the real one moves (6 of 18 drives, the 20 s they stood). Which way a standing car faces is
  told by the compass where the browser gives one unasked (iPhone: only after motion was allowed for tilt steering), else it is a guess until it moves. Which lane of several it is in cannot be told: the right one is drawn.
- **Not tried in a real car yet.**

## Resume after the phone drops the tab (2026-12-16)

Phone browsers free the memory of a hidden tab and reload it when the player comes back, so the game started over. Now
`GameController.Resume.cs` saves a `ResumeSnapshot` (localStorage `rally.resume`) every 3 s while racing or paused, and when
the template reports `visibilitychange`→hidden or `pagehide` (`{ev:'hide'}` to the `Map` object): the stage as a share link
with `at=` (the car's spot), the address bar, stage clock, penalties, damage and a guest's room code. On boot a snapshot of the
same build, at most 30 min old, whose address equals the address bar (or the bar is bare: a home-screen icon) replaces the
query; after the load the flow is paused on the start screen (`GameFlow.Resume`) and START ENGINE carries on. It is cleared on
the start line, in the countdown and after the finish. Never saved for a located start (the player's position) or an endless
stage. The reload itself still starts the engine: the build files come from the browser caches (the `.data` from Unity's
IndexedDB cache, revalidated; `.wasm` and `.framework.js` from the HTTP cache, `max-age=600` then 304), file names are hashes so
nothing busts them, and map tiles from the game's IndexedDB cache.

## Play with friends (rooms over WebRTC)

A room is a 6-character code (4 until 2026-12-23; JOIN takes both) on the public PeerJS signalling server (`nrr-CODE`), as the JS
game, so a JS client and a Unity client can share a room. **Signalling needs the internet** (the
PeerJS server brokers the handshake), but the data path itself is a direct WebRTC connection: when
both devices are on one LAN / hotspot, ICE picks *host* candidates and the packets never leave the
network. The TEAM popup shows what was selected — **LAN direct**, **via internet** (through the
NATs) or **relayed** (TURN, only when `IceConfig.Turn` is set; the open question Cloudflare TURN vs
Metered is in `Runtime/Net/IceConfig.cs`). Browsers hide LAN addresses behind mDNS `.local`
candidates; those still count as LAN, but a router with *client isolation* (many guest Wi-Fis)
blocks them and the pair falls back to "via internet".

Per peer there are two channels (`Plugins/WebGL/peer.jslib`, `Runtime/Net/Session.cs`):

- the PeerJS default channel, unreliable/unordered JSON — the 80 ms car-state packets, byte-compatible
  with the JS game (more keys, see "Lag" below);
- `ctl`, reliable and ordered, with sequence numbers and acks (resend after 1 s, 64 in flight) —
  hello/join/leave, the stage hand-over, `go`, results and a 1 s heartbeat. A peer silent for 5 s is
  dropped (reason `timeout`, its ghost disappears); a guest rejoins with 1/2/4/8…60 s backoff while
  the game keeps running, and the host hands the same grid slot back to a callsign seen within 2
  minutes. Messages for a closed ctl channel are queued and flushed when it reopens. A JS client has
  no ctl channel: it gets the roster messages plainly on the state channel and ignores the rest.

Challenges: the host (or a guest who picked a stage, when the host allows it) sends `{t:'route', kind, query, seed}` where
`query` is the share-link query (`?route=osrm:…`, `?seed=…`, `?drive=…`); every client rebuilds the
identical stage with `GameController.LoadFromQuery`. When the host's countdown starts it sends
`{t:'go', atMs}` on the host clock; guests align through the heartbeat round trip (`ClockSync`,
offset = host time at the reply − send time − RTT/2, the mean over the faster half of the last 16 replies) so everyone's lights go out together. Each
finish sends `{t:'result', name, timeMs, penaltyMs}`; the host keeps the leaderboard
(`Session.Results`) and broadcasts it as `board`, shown in the room status line. Route top 10 lists travel as
`{t:'top10', key, name, entries}` (see "Route top 10, merged between friends").

One sky for the room (owner 2026-12-17: "all who join a room have the same weather and time"; `Net/RoomSky.cs`,
`GameController.RoomSky.cs`): the host sends `{t:'sky', utc, at, tc, w, wi, fs, fc, au, pk, pm, mf, gf}` on `ctl` to every Unity guest
— the scene was at `utc` (ms since 1970) when the host's clock read `at`, the TIME choice `tc` (for the labels), the WEATHER choice
`w`, the forecast status `fs` and, for LIVE, the host's MET forecast `fc` from 2 h before the scene's time on (≤ 100 steps, values as
the host has them, ~6 KB), the WIND choice `wi` and the NORTHERN LIGHTS choice `au` when they are not AUTO, plus the link's forced precipitation / mist / ground fog. It goes out whenever the choice, the
start point, the forecast or the stage changes (checked twice a second), and to every late joiner and rejoin re-anchored to the
host's now. A guest pins its sky to it (`SkyAndTime.Pin`) and keeps the scene's clock on the host's through the heartbeat's
`ClockSync` (before the first reply: as if the message took no time), re-pinning when it drifts by more than 0.5 s; the host keeps
its own sky on the same anchor, so the room's clock runs in real time for the whole stage. A guest asks MET for nothing while it
has the host's sky; everything else — sun, moon and stars, the aurora night, cloud, fog and slope mist, rain/sleet/snow, ground
fog, snow cover and birch season, the winter road, lit windows, Christmas lights — follows from these inputs and the start point
(the seeded parts are seeded by date and place). A guest's TIME and WEATHER rows say "set by the host" and a pick only shows
TIME AND WEATHER ARE SET BY THE HOST OF THE ROOM. When the room ends for a guest, whichever way (LEAVE ROOM, another HOST or JOIN, the session closed), it gets its own sky back: the TIME choice, WEATHER choice, forecast and forced extras it had when the host's first sky arrived (`Net/GuestSky`; 2026-12-18, before only a new room did, and only the weather). The JS game and
older builds never get or send `sky` (a guest of an older host keeps its own sky). Not shared: the cloud-shadow and ground-fog
drift phase (integrated per client) and the eased transition (~2 s) after a change.

TEAM (owner 2026-12-17): the start screen's **TEAM** button, between SETTINGS and SHARE, replaced the always-visible DRIVE WITH
FRIENDS panel. It reads **TEAM 3** in a room of three and opens a popup styled like SETTINGS (red X upper right, `Esc`, `Y` or a
click outside closes it): outside a room a short explanation with HOST A ROOM, the code field (Enter joins) and JOIN; in a room the
code with **COPY CODE** and **COPY LINK** (since 2026-12-18 the join link, see below), host or guest, one row per player — paint
colour, name (HOST, YOU, the L plate), car, connection (LAN direct / via internet / relayed, the heartbeat round trip in ms, SLOW
after 2 s of silence, NO SIGNAL after 5 s, JOINING before the first word), place and metres along the stage (P2 · 3.40 km, +620 m
ahead / -80 m behind; free drive: the straight distance), **HEALTH** as a bar and a % and the finish time from the board — refreshed
four times a second, and **LEAVE ROOM**. `Y` (gamepad d-pad up, the TEAM chip on a phone) shows the compact list while driving
(`teamMini`, `picking-mode` Ignore, never pauses). The data rides on the state packets as optional keys, so the JS game and older
builds read the packets as before: `hp` (health %, 100 − the damage model's total), `sd` (metres along a stage with a finish),
`ln` (1 in learner mode); the host adds `pg` (that guest's ping to the host) when relaying a guest's state. A missing key means
unknown (a JS player shows HEALTH ?). Code: `Net/TeamStatus` (rows, texts, the key's toggle), `PeerInfo.Apply`,
`Gameplay/GameController.Team`, `HudController` TEAM block; tests `TeamStatusTests`.

Room UI tidy-up and QR code (2026-12-18, owner: "Tidy up the room interface, but add a QR code for easy joining";
`tasks/plan_20261218_room_ui.md`). The popup has one state (`TeamStatus.StateOf`): **out** (the short text, HOST A ROOM, the
code field with a CODE placeholder, JOIN, and the reason when a HOST or JOIN failed), **joining** (a guest whose host has not
answered yet, or who is reconnecting: CONNECTING TO ROOM KQ7M… and LEAVE ROOM to stop), **host** and **guest** (the join card,
PLAYERS · 3 · YOU HOST / GUEST over the rows, LEAVE ROOM; the room status line is hidden in a room, the rows say it all). A JOIN
that never reaches the host now closes its session (before, the game stayed in a "room of 1" with a code that did not exist).
Leaving destroys the PeerJS peer after forgetting it (`peer.jslib` `RallyPeer.destroy`): before, the peer's own 'disconnected' event
during `destroy()` still counted it as current and called `reconnect()` (a `WebSocket … id=null … 400` 4 s after LEAVE ROOM; for a
host the room id could be registered again). Events of a replaced or destroyed peer are dropped.
The **join card**, for host and guests alike: a QR code of the join link (dark on white, a 4-module quiet zone, error
correction M; 200 panel px, 240 on a narrow screen), beside it (above it on a narrow screen) ROOM, the code, the link as text,
COPY CODE and COPY LINK (SEND INVITE on a phone). The **join link** is the page and `?room=CODE`, nothing else (`ShareLinks.RoomLink`): no stage, no
`at=`, no car or settings; the room sends the host's stage, time and weather, and a guest keeps its own car. COPY LINK copies
exactly that string and the QR code encodes it; a link with `room=` and no stage does not ask the browser for the position.
SHARE is unchanged (stage, the car's spot, settings and `&room=`). The QR code is made in the game by `Core/QrCode.cs`, a
minimal byte-mode encoder written for it from ISO/IEC 18004 (versions 1–10, ECC L/M/Q/H, the mask by the penalty rules): the
link never goes to a web service. `HudController.QrTexture` makes one RGBA32 texture, one texel per module (41×41, 6.7 KB, for
the version 4 a GitHub Pages link needs), point filtered, no mipmaps, no CPU copy; it is made when the popup shows a room and
destroyed when the popup closes, the room is left or the link changes. One button look in the popup (`.teamAction`, 36 panel px
high: filled for HOST A ROOM / JOIN, outlined for COPY, red-edged for LEAVE ROOM). Tests: `QrCodeTests` (modules against segno
1.6.6 at fixed masks, every level and length read back by a small reader in the test: format BCH, Reed–Solomon syndromes, byte
mode; capacities; the texture), `TeamStatusTests` (the four states and their sections, the join link). Renders:
`-executeMethod Rally.Editor.PreviewShots.RunTeam -previewOut DIR [-previewTeamTag TAG]` (the HUD alone into a texture at
1280×800, 720×1600, 780×1688 and 1688×780, every state, where the X and the QR sit, and a 200× open/close texture count).

Safer rooms (2026-12-23, step 2 of the internet plan; `Net/Session` "Coming in", `Net/MessageCheck`, `GameController.Team`):

- **Knock.** A new connection is a `Knock`: the host's card (15 s, upper left, red X = later) and the TEAM popup ask LET IN / NO. The newcomer gets
  `{t:'wait'}` and answers to its heartbeats, nothing else, and nothing it sends is read. LET IN sends `hello` with a random `pass`; a rejoin shows it (PeerJS metadata) and comes
  straight back into its slot, also into a locked room. Otherwise `{t:'no', why}` (`refused`, `no-answer` after 2 min, `locked`, `full` at 8 players, `removed`,
  `messages`) and the line is closed half a second later. After a NO the same browser is refused unasked for a minute.
- **What this cannot do without a room server (next section):** WebRTC is connected before the host is asked, so both sides can learn the other's IP address, and the public
  PeerJS server can be asked for codes by any program. The host's yes protects the room, not the address.
- **A link asks first** (2026-12-24, `GameController.AskRoom`): `?room=CODE` shows JOIN / NOT NOW on the same card as an invite, once per page; nothing connects before JOIN.
  A guest sends its top 10 and MY ROUTES only after the host's `hello` (`Session.SendTopTen`), so both have said yes. A reload in the same tab (resume) is not asked again.
- **REMOVE** (in the guest's row, press twice) keeps out the browser's id (`rally.playerId`, in the metadata) and the name for as long as the room lives. Both can be changed by
  somebody who clears the browser's data: that person knocks like a stranger.
- **LOCK ROOM**: new knocks are refused. **ONLY I CHOOSE THE STAGE** (default on, kept in `rally.hostStage`): `hs` in `hello` and `{t:'rules', hs}`; a guest's game says so
  instead of loading another stage, and an older build that sends one gets the host's stage back.
- **One reader** for everything received, `MessageCheck.Clean`: known type, at most 4 KB (64 KB for routes, lists and the sky; `RallyPeer.hear` hands on only an object of that size nested at most 20 deep, anything else as a fault without its text),
  needed fields there, numbers finite and possible, ids and names of allowed characters. It returns a new message with only the known fields, which is what the host passes on.
  Unknown types are ignored without fault, so newer builds can add some. `MessageGuard`: 60 a second in the long run with a reserve of 1,200 (a page that stood still
  while loading gets everything at once); three faults in a minute disconnect. `Json` stops at 100 levels of nesting.
- **Stages** from others are parsed as a share link and written anew (`GameController.OnRoomRoute`): no setting, room or address comes with them.
- **Names** in rooms: letters of any alphabet, digits, dash, at most 16 (`RoomCodes.CleanName`). Names and route names lose `<` and `>`, which labels read as tags.
- **SEND INVITE** on a touch device with `navigator.share` (link and stage name); refused by the browser: the link is copied. On a PC COPY LINK.
- Leaflet and PeerJS come with the page (`WebGLTemplates/Rally/lib`); `DoorTests` checks that a script tag to another host would carry an integrity hash.
- Older builds and the JS game join a new room as before but see an empty room until the yes; a new game joins an older host, who lets everybody in, as before.

The room server (2026-12-23, step 3 of the internet plan; `Net/Session.Server`, `Plugins/WebGL/room.jslib`, [server/PROTOCOL.md](../server/PROTOCOL.md),
to run it: [server/README.md](../server/README.md)):

- **Finding it** (`RallyRoom.find`): `?server=` in the address (localhost and private number addresses at once, any other after the player's yes to the named host), else
  `server.json` beside the page (`{"v":1,"url":"wss://…/ws"}`; the room server answers it for a game it hands out). No answer in 2 s: PeerJS, as above. A code that server does not
  know is tried on PeerJS too (an older build's room).
- **Coming in**: `knock` with a code or `join` with an invite ticket. The server asks the host; only then does the newcomer call the host with a WebRTC offer through the server. The
  host accepts a direct connection only from an id the server named as a member, under the server's name for it.
- **Same channels, same messages**: `room.jslib` dresses its two data channels as PeerJS connections in `RallyPeer.conns`, so everything after the door is unchanged, `MessageCheck` too.
- **Invite link**: `<page>#invite=<ticket>`; the ticket leaves the address bar at once. The card (`HudController.Ask`) comes before anything connects.
- **Who may speak**: a guest hears its host only (`Session.OnBridgeEvent`) and answers a WebRTC call from the host only (`RallyRoom.signal`).
- **Place**: the server's address, room, id and secret in `sessionStorage` (`rally.place`, this tab only); it is offered to that address and no other (`RallyRoomConnect(game, only)`). The host's place also keeps the lock and the removed players the server has not confirmed: they are said again at `back`. After a reload `back`; after a lost line to the server the same, after 1, 2, 4 … 30 s, while driving
  goes on over the direct connection. `away` never hangs up, `left` does.
- **Versions**: `Session.GameProtocol`; raise it when old and new builds can no longer drive together.
- **Plain http**: Player settings "Allow downloads over HTTP" is on (`insecureHttpOption` 2), or a game handed out by `npm run lan` could not load its map data. An https page can still
  not use plain http or `ws:` (the browser's rule), except on localhost.
- Not there yet: the relay (step 3b), everyone to everyone (step 4), the friends list (step 5).

Lag (2026-12-23, step 1 of the internet plan; `Net/GhostTrack`, `Net/StatePacket`): a state packet also carries `at` (send time, ms on
the host's clock), `q` (sequence number), `vx`/`vz` (velocity over the ground) and `w` (yaw rate). A guest leaves `at` out until its first
heartbeat reply, about 1 s after joining. A packet with a `q` not above the last one is dropped, by the host before it is passed on. With `at` the car is drawn
where it is now: the newest packet moved on by its age with its velocity, the velocity's change since the packet before (at most 12 m/s²) and its
yaw rate, at most 250 ms, then rolling out over another 200 ms' worth of its speed at most. What a new packet corrects fades over 150 ms; a correction over 8 m (RECOVER,
a restart) is taken at once. `GameController.WireToWorld` keeps a predicted car on our own ground (never under it, not floating over a crest,
in a jump at the height it had). Without `at` (the JS game, an older build) it is drawn as before: 120 ms behind the arrivals, held at the newest.
`Tests/EditMode/Net/LagSim.cs` simulates the line (delay, jitter, loss, copies, overtaking; seeded) between real `Session`s; `LagTests` drives the
AI racer over real roads and compares. At 60 ± 20 ms one way and 3 % loss the mean error is 0.05–0.08 m from the host and 0.10–0.15 m from another guest (before: 4.4–7.2 m and 5.9–9.6 m).
At 200 ms per leg through the host (400 ms in all) the 250 ms are not enough: 3.4–5.5 m.

Starting grid and car contact (2026-12-15, `tasks/plan_20261215_car_contact.md`): every start in a room (the countdown,
RESTART, free drive, a stage handed over, the `go`) puts the car on its grid slot (`Net/StartGrid`: the host's join order, host 0;
a rejoin keeps its slot): on a two-lane road two wide and staggered, even slots in the right lane, odd slots in the left lane 7 m
further back, 14 m per row; single file 7 m apart on a one-lane road; walked back along the road graph from the start line (or the
link's `at=`), inside the lanes for a car up to 2.3 m wide. TO ROAD moves back a car length at a time while a friend's car stands
on the spot. Friends' cars are solid (`Net/CarContact`, `Gameplay/GameController.CarContact`): the other car is an oriented box at
its drawn pose with its velocity (what you see is what you hit; no PhysX layer, so nothing in
ProjectSettings). Each client owns its own car: while the boxes overlap its car is pushed out by its mass share and loses its
share of the closing speed (so a car pushes another); at the start of a contact (one per pair per 0.3 s plus the round trip) it takes the impulse
of a collision with restitution 0.3, clamped to 12 m/s, and the damage of the existing model at the closing speed with the reduced
mass (front / side / rear as for walls; learner mode and the recovery shield: no damage), and sends
`{t:'bump', to, nx, nz, v, j, m, at}` (`at`: when it happened, so a late one is known as the crash already taken) on the state channel; the host passes it only to `to`. The other owner applies the equal and
opposite impulse and its damage unless it already took that contact itself. Incoming bumps are bounds-checked (finite, unit
normal, v ≤ 60 m/s, j ≤ 30 000 N·s, mass 300–4000 kg, one per peer per 0.2 s, only from a known peer). The JS game and older
builds ignore `bump`. A car whose newest packet was sent more than 300 ms ago is not solid.

## CI

`.github/workflows/unity.yml` runs the EditMode tests and the web build with game-ci on every push
to `main` that touches `unity/**` (and on *Run workflow*), and uploads the build as the artifact
`unity-web`. `pages.yml` then copies the newest successful `unity-web` into `legacy-js/dist/unity/`
before deploying Pages. Add these repository secrets (Settings → Secrets and variables → Actions):

| Secret | What |
| --- | --- |
| `UNITY_LICENSE` | The contents of a `Unity_v*.ulf` licence file (game-ci docs: *Activation → Personal licence*). |
| `UNITY_EMAIL` | The Unity ID e-mail the licence belongs to. |
| `UNITY_PASSWORD` | Its password. |

Of these, only `UNITY_EMAIL` is set as of 2026-12-07, so every `unity.yml` run skips its jobs (and "succeeds" in
seconds). This PC's Unity Personal licence is the Hub's entitlement file
`~/.config/unity3d/Unity/licenses/UnityEntitlementLicense.xml` (no `Unity_lic.ulf`; Unity no longer allows manual
activation of Personal licences), and whether game-ci accepts it is untried.

**Publishing without a licence on GitHub** (what Pages serves now): `unity/Tools/publish-web.sh` makes the release
build here (`Build/Web`; `--no-build` uploads the one already there), uploads it as `unity-web.zip` to the GitHub release
`unity-web` (replacing the previous zip) and starts `pages.yml`. `pages.yml` takes the Unity build from that release
first, then from the newest `unity.yml` artifact, else deploys the JS game alone. Pages serves the Brotli files without a
`Content-Encoding` header; the build's decompression fallback handles that in the browser. Pushing to `main` redeploys
Pages with the last published zip, so the Unity game on Pages changes only when the script is run.

## Folder layout

```
unity/
  Assets/_Rally/Runtime/<Layer>/      one asmdef per layer, Core ← Geo ← World ← Roads ← Track ← Vehicle/Actors/Net/UI/Presentation ← Gameplay (GameController, see Gameplay/SCENE.md)
    Core/                             Utm33, LatLon, Proj, Bounds25833, FloatingOrigin, HeightGrid, IGround, RallyRandom, RallyLog;
                                      SunPosition, OsloTime, SceneTime (TIME choices), TimePicker (TIME popup logic), SceneLook (sun → SceneState)
    Geo/                              every geodata client (ports of worldgen.js, buildings.js, landcover.js, signs.js, stage.js, cache.js)
      Sources/                        the interfaces + plain data: IDemSource, IRoadSource, IFeatureSource, ILandcoverSource, ISignSource, IRouter, IGeoCache
      Http/                           Http (UnityWebRequest + await), CircuitBreaker (60 s open / 45 s retry), CachedSource<T>
      Cache/                          GeoCache (kept, no eviction; write limit 32 GB, pins for saved routes), CacheVersions (version sweep), IdbBackend (web, via idb.jslib), FileBackend (editor), MemoryBackend (tests)
      Bundle/                         GtndCell (GTND cell decoder), GtdmCell (terrain cell decoder), BundleSource (map data bundle, asked before NVDB, Overpass and the WCS)
      Dem/                            GeoTiff decoder, KartverketDem (WCS GetCoverage, the 1 m tiles), BundleDem (coarse tiles from the bundle's terrain + generated detail)
      Osm/                            OverpassQuery, OverpassMirrors (race + penalties), OverpassSource (roads + features)
      Landcover/                      Sr16Colours, Sr16Source (the bundle's forest, `Bundle/CoverCell`; NIBIO WMS where it has none)
      Signs/                          Wkt, NvdbSource (NVDB v4 types 96 Skiltplate / 105 Fartsgrense / 241 Vegdekke), RoadSurfaces
      Routing/                        OsrmRouter (route / nearest / segmented, 1 km snap)
      Outline/ + Resources/           NorwayOutline (geoBoundaries ADM0 rings)
      Fake/                           FakeSources for tests and offline editor runs
      Json/                           the small JSON reader/writer the clients and the peer wire format use
  Assets/_Rally/Plugins/WebGL/        idb.jslib (IndexedDB), dom.jslib (URL, localStorage, clipboard, map overlay), peer.jslib (PeerJS rooms)
  Assets/_Rally/Editor/BuildWeb.cs    the web build + Player Settings
  Assets/_Rally/Tests/EditMode/       pure tests (Rally.Tests.Edit)
  Assets/WebGLTemplates/Rally/        index.html: loader, canvas, CHOOSE ROUTE overlay (Leaflet map greyed beyond Norway's land borders and economic zone, fjords and coast not greyed: norway-outline.json from OSM, ODbL, made by `bake/make_norway_mask.py`; place search, tabs: MY ROUTES, tourist routes), PeerJS, attribution footer
  ProjectSettings/TagManager.asset    layers 8 Buildings, 9 Trees, 10 Props, 11 Water, 12 Actors, 13 Car; tags Car, Actor
```


## Map data bundle (2026-12-08)

Signs, speed limits, street lights, traffic signals, speed cameras, road surfaces and widths (NVDB) and the OSM roads,
houses, land cover, water and power lines (Overpass) are asked from the **map data bundle** first: Norway baked once
into 8 km cells (`../bake/`, see [bake/README.md](../bake/README.md)) and served next to the game at
`/norwayralley/data/`. Where every cell of a request is in the bundle and its layer is baked, the answer comes from there
in the live service's shape and the request never leaves the site; elsewhere (outside Norway, a layer not baked yet, no
bundle deployed, a failed cell) NVDB and Overpass are asked as before. Cells are cached like the other geodata. The log
shows one line per tile or region it answered (`bundle: signs 96×12 105×3 for …`) and one line at the start
(`bundle: … built …` or `bundle: off (…)`).

In the editor the bundle is read from `~/rally-bake/data` when that directory exists; `RALLY_DATA` names another
directory, an http(s) base URL, or `off` (then everything is asked live, as before 2026-12-08). Code:
`Runtime/Geo/Bundle` (`GtndCell` decoder, `BundleSource`); details in
[README-world.md](README-world.md#map-data-bundle-2026-12-08). Tests: `Tests/EditMode/Geo/BundleTests.cs` with fixture
cells written by the bakers' own code (`Tests/EditMode/Geo/Fixtures/Bundle/make_fixtures.py`, run with `python3 -I`).

**Terrain.** The coarse ground (2 km tiles, 8 m samples) comes from the bundle's terrain cells (`data/dem/<i>_<j>.gtdm`,
Kartverket DTM 10 averaged to 20.48 m, `bake/bake_terrain.py`) instead of Kartverket's WCS, which took 18–44 s per tile:
a tile is now a few milliseconds. The 20 m surface gets a generated detail (gradient noise of 16–40 m, up to ~1.2 m on
steep slopes, ridged on very steep ground, none on flat ground and at sea level): realistic, not real, the same on every
visit. The real 1 m terrain (the bundle's `data/fine/` where it is baked, `bake/bake_fine.py`, else the WCS) is loaded only along the route on a stage, 300 m each side of the line ahead; in free
drive it follows the roads near the car as before. A cell the bundle covers without a terrain file and without map data is sea (0) (with map data: not baked yet, WCS); outside
the bundle (abroad, no bundle) every tile asks the WCS as before. The log shows `tile: DEM 257×257 from the bundle's
terrain (1 cells) in … ms`. Code: `Runtime/Geo/Dem/BundleDem.cs`, `Runtime/Geo/Bundle/GtdmCell.cs`; tests:
`Tests/EditMode/Geo/BundleDemTests.cs` (fixtures from `Tests/EditMode/Geo/Fixtures/Dem/make_fixtures.py`).

## Sights from OpenStreetMap (2026-12-14)

Wind turbines (blades turning), radio/TV masts, towers and lighthouses stand at their OSM height and are drawn up to 7 km away;
wind parks are seen further, 30 km on a PC and 15 km on a phone (`World/Sights/WindParks.cs`, a table of its own, `bake/bake_wind.py`);
after dark every turbine and everything 60 m or taller carries a blinking red aviation light, lighthouses a lit lantern. Within
1.5 km also: dams' crest walls (open where a road runs over the dam), waterfalls (a white strip down the ground along the river
and mist at its foot), bus stops (a sign beside the road on the stop's side; a glass shelter where OSM tags `shelter=yes` and no
shelter is mapped) and brown signs at the road to viewpoints and attractions. Lookouts keep 40 m clear of trees; OSM cliffs are
bare rock. Nothing stands on a road or its shoulder. Data: the bundle group `poi` (`../bake/bake_poi.py`, © OpenStreetMap
contributors, ODbL); a bundle without it has no sights. Debug: `&sights=0`. Code: `Runtime/Geo/Osm/Sights.cs`,
`Runtime/World/Sights/` (`SightRules`, `SightMesh`, `SightLayer`, shaders `Resources/Sights/`), `LandcoverSplat.Sights.cs`;
tests `Tests/EditMode/World/SightTests.cs`; model sheet `-executeMethod Rally.Editor.PreviewSights.Run -previewOut DIR`.

## Shops and petrol stations from OpenStreetMap (2026-12-21)

A building with a mapped shop (`shop=*` node inside it, or its outline tagged) gets a shopfront (glass ground storey, dark fascia,
also over the building register's type) and a sign plate with the shop's name on the fascia of the wall facing the nearest road (at
most three names a building; a station's own shop, `ShopParse.StationShop`, gets the station's name when it has none); petrol stations (`amenity=fuel`) get pump islands under their mapped canopy (`building=roof`, drawn by
`Buildings.Canopy`, since 2026-12-27 with the chain's edge round it where `ShopRules.OwnRoof` says it is the station's) or under a generated 14 × 9 m canopy beside the nearest road with a white band, on a paved forecourt (asphalt
cells from the shoulder's edge to 3 m beyond the canopy, each only clear of every road and house) with a 10 × 7 m kiosk behind it
where no house stands within 30 m, and a pylon at the road with the station's name and its fuels (95, DIESEL, HVO100, EL when a
charger is mapped within 40 m; owner 2026-12-21: types only, no prices); EV chargers (`amenity=charging_station`) a pillar. Names are plain
text in one neutral style (white on dark grey), painted into the road signs' atlas at 0.25 scale; signs, pylons and bands glow
after dark (`_WindowLights`, Rally/Sign vertex alpha 0.75) while open by the mapped `opening_hours` (`Geo/Osm/OpeningHours.cs`:
24/7, day rules, times past midnight; closed: dimly, alpha 0.85; unknown hours: lit every night; tiles with known hours are built
again every game quarter hour). The shop windows themselves still follow the town's window lights. Nothing solid on a road or its shoulder, nothing in a house, one
station per 40 m; pumps, posts, pylons and chargers are solid (pooled colliders). Within 600 m of the camera, half on phones / NEAR,
0.6 × when the QUALITY ladder lightens the vegetation; at most 250 signs a tile (94 at half range), nearest the camera first. Data: the bundle group `shop`
(`../bake/bake_shops.py`, © OpenStreetMap contributors, ODbL); a bundle without it has none. Debug: `&shops=0`. Code:
`Runtime/Geo/Osm/Shops.cs` (`ShopParse`, `TagBuildings`), `Runtime/World/Shops/` (`ShopRules`, `ShopLayer`, `ShopMesh`),
`Buildings.ShopSign.cs`, `FacadeUse.cs`, `GameController.Shops.cs`; tests `Tests/EditMode/World/ShopTests.cs`.

Known chains (2026-12-22): `World/Shops/ShopBrands.cs` holds 112 chains' plate, letter and accent colours, matched on the OSM
`brand` or a name only the chain has. Colours only, no logos: names and colours are their owners' trademarks. A new chain is one line.

**Espa Bolleland** (2026-12-27, `World/Shops/EspaBolleland.cs`): the St1 station by the E6 in Stange, OSM n6082909887, is the ordinary station with its own dress in the same mesh and sign pages (1,360 vertices,
71 kB, 7 % of one page): the pump roof's white, yellow and red edge with "St1" and a 24t sign, the BOLLELAND front with windows full of buns, posters, the board on the north wall, a stand with trays of buns, yellow
pump feet and bins. The white shop is a landmark (`LandmarkTable.Espa`). `GameController.Espa.cs`: a seller in yellow and by day two customers (they go with TRAFFIC like the other people), and `BunStop`: 2 s
at a standstill within 12 m of the shop or the pump roof is a bun, once a visit, counted in `rally.buns`. In the SIGHTS list as `espa-bolleland`. Tests: `EspaTests`.

## Road signs

Every sign plate in Statens vegvesen's NVDB (Skiltplate, type 96) stands beside the road where it stands in reality,
facing the traffic it is meant for, drawn after the Norwegian designs (speed limits, warning triangles, yield / stop /
priority, prohibitions, blue mandatory and information signs, yellow direction signs with road numbers, place and street
names, chevrons and obstacle markers). The answers are cached with the other geodata, so a second visit needs no NVDB
request. The car can hit the posts. Code: `Runtime/World/Signs` (catalog, painter, atlas, placement, mesh, layer),
`Runtime/World/Resources/Signs` (shader, font), fetch in `Geo/Signs/NvdbSource.FetchSigns`; details in
[README-world.md](README-world.md#road-signs-2026-11-19). Check the designs: menu **Rally → Sign faces sheet** (or
`-executeMethod Rally.Editor.SignFacesSheet.Run -signSheet out.png`, works headless; `SignFacesSheet.Plates` draws every
design in Liten, Middels and Stor through the atlas and the plate mesh, as the game does). A sign in another size is a
face of its own (2026-11-23: a Middels plate drawn from a Liten plate's atlas cell showed its neighbours' faces).

## Traffic lights

The traffic signals in NVDB (Signalanlegg, Signalpunkt, Signalhode: types 89–91) stand where they stand in reality: grey
poles beside the carriageway (or an arm over the road where NVDB says gantry / half gantry / hung), black heads with 200 mm
lamps — main 3-light heads, arrows, pedestrian heads, the two-lamp red stop-flash of tunnels and level crossings, amber
warning flashers. NVDB has no timing, so every junction runs a simulated cycle from its own fixed offset: **green 18 s →
amber 3 s → red**, and **red+amber 1.5 s** before green, as in Norway; the crossing road's heads run half a cycle later
(2.5 s all-red between), pedestrians walk while the road they cross is red. All heads of one junction switch together —
those facing one approach, and the opposite approach on the same road, always show the same — even where NVDB splits the
junction into several plants (2026-12-12: one per pole in Førde, the plant and its poles unrelated in Oslo and Trondheim):
plants and pole clusters within 30 m of each other run as one controller, and poles without a plant within 30 m of a plant
without poles are that plant's. Junctions further apart run independently (no green wave). Tunnel, level-crossing and fire-station signals are
dark (their red flash goes on only for an incident; `PreviewShots -previewSignalFlash` switches them all on).

**Rule:** crossing a stop line (across the road at the signal's pole, in the direction of the traffic it faces) while its
head shows red or red+amber — from 0.5 s after the amber turned red — at 1 m/s or more adds **+10 s**
(`GameFlow.RedLightPenaltySeconds`, the one constant) to the clock: the HUD says `RAN A RED LIGHT +10s` with a short red
flash, and the finish line shows how many were run. A flashing red counts the same; amber, creeping over the line under
1 m/s and the other direction do not; one penalty per plant per 8 s (a main head and its repeater are one approach).
Rules apply on stages and in free drive (racing phase). The temporary lights of roadworks follow the same rule. In a friends' room all lights run on the host's clock (2026-12-25). The poles are solid (prop capsules).

Coverage: NVDB has ~5 600 plants nationwide; most state and county plants have their poles and heads, but most municipal
plants (Oslo: ~330 of ~390) are registered without them — their poles are mostly in NVDB without a plant beside them and
are used; only where none is near does the game put a pole with a main head on the right of every road arm it finds round
the plant's centre. Lane signals over motorway lanes and in tunnels (1090) are not drawn. Code:
`Runtime/World/Signals` (placement, cycle, mesh, layer, red-light rule), fetch in `Geo/Signs/NvdbSignals.cs`; details in
[README-world.md](README-world.md#traffic-signals-2026-11-23).

## Speed cameras

Every speed camera box in NVDB (ATK-punkt, type 162; 467 in Norway) stands where it stands: a light grey box with a lens
and a round dark-red flash window on a grey pole with a concrete foot, beside the road on the right of the traffic it
measures, facing it (boxes in tunnels measure but are not drawn yet). The poles are solid. Pass one **in its direction
above the posted limit** (NVDB 105, the same data as the signs) while racing and it flashes: a white screen flash, the box's
window strobes, and the HUD shows the ticket, e.g. `SPEED CAMERA · 80 km/h in a 60 zone` / `NOK 8 650 · 3 PRIKKER` /
`Ringebu mot Dombås (P1) · fined at 77 km/h`. Average-speed sections (Streknings-ATK, 823) fine the average between their
two ends. **No time penalty**: the fines add up (`SPEED FINES NOK … (n)` under the pace-note box) and the finish lists them.

**Fines** are Norway's forenklet forelegg rates in force in 2026 (FOR-1990-06-29-492 § 1 nr. 1, last amended
FOR-2026-02-06-147, in force 15.02.2026), data in one place: `Runtime/Gameplay/SpeedFines.cs`. The measured speed first
loses the measuring deduction (3 km/h up to 100 km/h, 3 % above), decimals cut. Limit ≤ 60: 1–5 km/h over NOK 1 250,
6–10 3 350, 11–15 5 950 (2 prikker), 16–20 8 650 (3), 21–25 13 450 (3). Limit ≥ 70: 1 250, 3 350, 5 350, 7 450 (2 from
16 over), 10 100 (3 from 21), 13 450, 16 050 (31–35 over); 36–40 over a motorway limit of 90+ (the game: 100+) 16 700.
Beyond the table: `ANMELDT – FØRERKORTBESLAG` (reported, licence seized) instead of an amount.

**Webcam glimpse:** after a flash the nearest Statens vegvesen road webcam (open DATEX II WFS, `CctvSimple_v2`; within
50 km) shows its live still for 3 s in a small panel in the lower right corner, captioned with its name, view, road and
"Statens vegvesen". The image host sends no CORS header, so the web build shows it as an HTML `<img>` over the canvas
(`Plugins/WebGL/webcam.jslib`); the editor loads it into a texture. Offline or a camera down: no panel. Code:
`Geo/Signs/NvdbSpeedCameras.cs`, `Geo/Webcams/WebcamList.cs`, `Runtime/World/SpeedCameras`, `Gameplay/SpeedCamera*.cs`,
`GameController.SpeedCameras.cs`, `UI/SpeedCameraHud.cs`; details in [README-world.md](README-world.md#speed-cameras-2026-11-23).

## Cars

The car is chosen in **SETTINGS → CAR** (owner 2026-12-12, `tasks/plan_20261212_startscreen.md`): the row steps through the
cars (click, Enter or → forward, ← back) with the car's picture and its power, weight, driven wheels and gears beside it.
The start screen only shows the chosen car (picture, name, stats, `CHANGE IN SETTINGS (O)`); a click or tap on it opens
SETTINGS on the CAR row. The choice is kept in localStorage `rally.car` (the JS game's key; `porsche` is shared) and
sent to the room, so friends see the right car. It can only change on the start screen: `Esc` or the HUD's **MENU**
button goes there from any point of a stage (countdown, racing, finished; route, endless or free drive), where the car,
gearbox, sliding, route and room can be changed. While driving this is a pause (`GameFlow.Paused`, owner 2026-12-10): the car
stays where it stood (a new car takes its place) and the clock where it was, and START ENGINE carries on without a countdown;
`R` restarts the stage from the line, and after the finish START ENGINE starts it again. At a route's finish the result is shown
(status line, the route's top 10, the room's result) and the drive carries on as free drive from where the car stands: no clock,
no pace notes, animals planned round the car (owner 2026-12-20, `GameController.ContinueFree`); `R` brings the route back (MENU
pauses as in any drive).
Nothing loads before the first START ENGINE ("Nothing loads before START ENGINE"); after it the start screen stays up while the
stage loads and the countdown starts by itself once the stage is ready. START ENGINE
(or Enter) pressed while a stage loads (a new route picked after MENU) is kept the same way: the status line says `ENGINE STARTS
WHEN READY`. START ENGINE never loads the stage again; only a new stage (CHOOSE
ROUTE, a saved or tourist route, a room's stage) does, and the car, tyres, time and weather change without a reload.

| Car | Game hp | kg | Drive | Gears | Character | Model (CC BY 4.0) |
|---|---|---|---|---|---|---|
| Porsche 911 | 300 | 1180 | RWD | 5 | the original | WoTiger (Philipp Busse) |
| 911 Carrera 3.2 | 365 | 1210 | RWD | 5 | a touch more grip on tarmac | cepela |
| 911 Turbo (930) | 473 | 1300 | RWD | 4 | fastest, turbo lag 1.2 s | Lexyc16, improved by Wolf Hal |
| Volvo 240 Turbo | 245 | 1300 | RWD | 5 | soft, front-engined, small turbo | Libau Media |
| MV6 '83 Group B | 563 | 1050 | 4WD | 5 | short gears, planted on gravel | Daniel Zhabotinsky |
| Ford Ranger Offroad | 316 | 2100 | 4WD | 6 | long travel, 1 m tyres, climbs 60° | CursedCrown |
| Baja Bug | 236 | 850 | RWD | 5 | the buggy: 0.77 m tyres, long travel, 100 km/h off road | duanesmind ("Off Road 4X4 racer") |
| Buggy Type 736 | 94 | 700 | RWD | 4 | Skoda 736 beach buggy: small and slow, 125 km/h | Andre_rmntc |
| Aventador SVJ | 1200 | 1700 | 4WD | 7 | V12, 350 km/h, quickest on asphalt; low and stiff: poor on gravel, 30 km/h off road | Nieve5677 (simplified) |
| Renault 5 Turbo | 249 | 970 | RWD | 5 | mid-engined, short, turbo lag 1.4 s | Cosmo (cabin added) |
| Audi Quattro S1 | 748 | 1090 | 4WD | 5 | Group B five-cylinder, turbo lag 0.9 s, planted on gravel | TonyWony (simplified, cabin added) |
| Ferrari Testarossa | 607 | 1500 | RWD | 5 | flat-twelve, 290 km/h, low: 40 km/h off road | kekomag (simplified) |
| Lancia Stratos HF | 436 | 980 | RWD | 5 | Dino V6, very short wheelbase, quick to turn | James Slater (simplified) |

Top speed on flat asphalt is the real car's (`CarSpec.TopSpeed`: 225 / 245 / 260 / 195 / 210 / 175 / 160 / 125 / 350 / 200 / 220 / 290 / 230 km/h):
`CarSpec.Aero` scales the air drag per car so full power balances it there (car.js's one drag for every car held the
911 to ~175 km/h). Off the road each car has its own limit (`CarSpec.OffroadMax`: 911s 45–50 km/h as in car.js, Volvo
50, MV6 75, 736 70, Ranger 90, Baja Bug 100, Aventador 30, Renault 50, Quattro 75, Testarossa 40, Stratos 60). Gravel roads and tracks are limited to 120 km/h (`CarSim.GravelMaxSpeed`:
no drive above it, a faster car is eased back; asphalt is limited only by the car). A car counts as on the road while a
wheel is on any drawn road (carriageway + shoulder + half the track from the centre line), not only within the one-lane
stage line (see CHANGES: the 50 km/h bug, and the minor-road slowdown of 2026-11-20). `PreviewShots -previewMinor` drives
every car along the longest links of each road class against the live world and logs top speed, on-road share, surface,
the binding limit and the steepest step of the drawn road (`minor_roads.txt`).

Solids: houses (wall mesh colliders plus the footprint rings, `World/Footprints.cs`), trees (pooled capsules, nearest 96
within 40 m), sign posts (pooled capsules, nearest first within 35 m) and bridge rails. `CarController` sweeps the move
(box cast) and spins over 15° per frame (stepped overlap tests), pushes a car more than 0.5 m into a house footprint the
shortest way out of the house (a house that streamed in around it), then resolves shallow overlaps with PhysX. Every
placement (`SetRoute`, `ResetTo`, sink recovery) moves the pooled colliders to the spot first and, if the car box overlaps
a solid there, puts the car on the nearest free spot along the road. A Q/E press switches the gearbox to manual for the visit only;
the gear then reads e.g. `3 M`, and a manual box on the limiter for 1.5 s says how to shift up.

Off road, and less on gravel, the driven wheels spin under power (`CarSim.SlipTarget`, `CarState.WheelSlip`): the revs
flare, the wheels turn faster than the car moves, a hard-spinning wheel pushes a little less, and `CarMud` throws mud and
clods (off road), stones and dust (gravel), water (wading) or a little tyre smoke (asphalt, only when really spinning)
from the driven wheels. How readily each car spins is `CarSpec.Spin` (911s 1.0, Volvo 1.1, MV6 0.8, 736 0.65, Baja Bug
and Ranger 0.55). The mud systems are put on the prefabs by `Editor/CarMudSetup` (`RunAll`, also called by the builder).

**Snow powder and gravel dust** (2026-12-10, `Vehicle/CarPowder.cs`, tasks/snow_spray_20261210.md): the rear wheels throw
fine white powder on snow and a tan dust trail on dry gravel. `CarEffects` adds `CarPowder` at start; it builds two
world-space particle systems at the rear contact patches with one shared copy of the exhaust's soft `Rally/Smoke` material
(lit mostly by the sky: `_Bright` 1.5, `_SunWeight` 0.4, since the shader has no shadows and a low sun would light powder brown in a shaded street; fogged like the scene; no prefab or asset changes). `Rally/Smoke`
now fades every puff (exhaust and mud too) within ~4.5 m of the camera, so a cloud the chase camera drives through stays
see-through. The pure rule `CarPowder.Look` picks what and how much:
- **Snow** where the wheels roll on it: a PACKED SNOW road (depth 0.45), an ICE road (0.15, thin wisps), off road the
  ground's cover at the car (`SnowCover.CoverFromParams` on the shaders' `_SnowSeason` at the car's height: none below
  0.25, deep from 0.9, depth 1). Rate = 70 × depth × (speed term 0..1 from 1.5 to ~30 m/s + 0.8 × kick), kick = wheelspin,
  lateral slip, drift, handbrake and braking (0..2). Start size 0.3-1.4 m growing ×3, life 1-3 s, opacity 0.18-0.45, a
  little gravity so it settles. A packed road at 70 km/h ~20/s per wheel, a drift there ~50/s, deep snow off road ~60/s with
  the biggest puffs. CarMud throws no mud or stones while the wheels are on snow.
- **Dust** on dry gravel (and less, ×0.6, on dry ground off road), never on snow, ice or asphalt: rate = 70 × dryness ×
  (speed term from 3 to 28 m/s + 0.7 × kick), start size 0.8-1.9 m spreading ×4, life 2-5 s (hangs longer than snow),
  rising a little; a dry gravel road at 70 km/h ~45/s per wheel. Dryness: the scene weather's precipitation (`SceneState.Current.Weather.PrecipMmH`, the MET Norway forecast on
  LIVE, the RAIN and SNOW presets; the other presets and the season climate are dry) wets the ground in about a minute of rain (≥ 0.1 mm/h) and it
  dries over ~15 min; frozen bare ground (forecast below 0 °C) dusts at 35 %. Rain that fell before the visit started is not
  known (the forecast starts now).
- Budget: 180 particles per wheel (≤ 360 per car), at most 60/s per wheel, no collisions, no sorting, nothing emitted beyond
  120 m from the camera, particles at most 14 % of the screen (a puff passing the chase camera stays see-through), cleared
  on a floating-origin rebase. Not lit by the headlights (the shader takes the sun/moon and the sky only), so at night the
  powder is dim. `&nopowder` in a link turns it off (frame-time A/B); the browser log says `powder: Snow rate … (cover …)`
  when it changes. Tests: `Tests/EditMode/Vehicle/CarPowderTests.cs`.

Engines are the real car's power × 1.58, the arcade factor the original 911 already had. The prefabs come from
`Editor/CarGarageBuilder.cs` (**Rally → Build Car Prefabs**, or `-executeMethod Rally.Editor.CarGarageBuilder.Build`;
`BuildSceneAndPictures` with a display also rebuilds the scene and the card pictures, `-carShots DIR` writes side / top /
front / rear views for checking). It scales each FBX to the real car's length, turns it nose-forward, hangs the wheels
(splitting a mesh that holds all four), bakes the paint panels into one car-space mesh for the dents, puts the exhaust on
the tailpipes and the mud on the driven wheels; it logs the measured wheelbase, track, wheel radius and body box, which `CarSpec` must match.

A new model: unpack it into `Art/Cars/<name>/` with a LICENSE.txt, list its parts with
`-executeMethod Rally.Editor.CarGarageBuilder.ProbeFbx -probeFbx PATH`, add a `Model` entry (wheels, paint panels, nose
direction, length, tailpipes, textures; every texture a car uses is imported at most 1024² and crunched, `CompressTextures`), a `CarKind`, a `CarSpec` and a `Garage`
line, run `BuildSceneAndPictures`, copy the logged geometry into the spec and check the `-carShots` views.

A car slower than 0.5 m/s with no throttle holds on any slope its tyres can climb, like a parking brake
(`CarSim.StandSpeed`); steeper slopes still slide. Before, it crept slowly downhill, which looked like the ground sliding.

### Lamps (2026-12-26)

Head and tail lamps are always lit (Norwegian law), brake and reversing lamps when used, on every garage car seen from outside: the player's (`SpawnCar`), the RACE opponents (`CreateOpponents`) and friends' cars
(`GhostCarView.Placed`), all in `Gameplay/GameController.CarLamps.cs`; no setting. The LOG says once for each of the three that they are on ("car lamps: on for …").

- `Vehicle/CarLampTable.cs`: where each car's lamps are (the right side; the left mirrors it), measured on the models. Each lens is a small net on the model's own surface; its depths are read off the prefab in the editor
  and kept in `Vehicle/Resources/CarLamps/shapes.bytes` (5 KB).
- `Vehicle/CarLamps.cs` + `Rally/CarLamps`: one mesh and one additive draw a car: the lenses, a glow a lamp (never under 1.5 pixels, wider in mist, dark by day) and a red shine on the road behind a braking car, or on a wet road. On the phone budget and once QUALITY
  turns full traffic off: small glows and no shine.
- Brake lamps: the player's from the pedals, the others' from how fast they slow down (`CarLampSense`; the state packet has no pedals). A head lamp is dark from 60 % damage, as its beam. With the engine stopped the lamps stay on.
- A new car: a row in `CarLampTable.For`, read off the straight pictures of `-executeMethod Rally.Editor.PreviewCarLamps.Measure -lampOut DIR`, then `PreviewCarLamps.Bake` (a test fails until it is run), then
  `PreviewCarLamps.Look -lampOut DIR` for pictures of every car by day, at dusk, at night and in fog.

### Steering, turning circle and sliding (2026-12-10)

Owner: "the turn radius of the cars should be improved, but when turning too abruptly sideways sliding occurs". Before, a
hard cap held every car on every surface to the same 1.1·μ·g of yaw and the lock shrank with speed alone (0.6 rad at walking
pace to 0.08 rad at 180 km/h), so a sudden full lock at speed turned exactly like a gradual one and nothing slid on asphalt.
Now (`Vehicle/CarSim.cs`, `SimulateStep`):

- **Walking pace to ~30 km/h**: the body-slip model and the kinematic yaw (v·tan δ / wheelbase) as before, blended over
  3–8 m/s (`DynFrom`, `DynFull`) into
- **a two-axle model at speed**: each axle's tyres push sideways from their own slip angle (peak, then less past it), the
  front's push turns the body about its centre of mass against its yaw inertia, the rear resists; the steered tyres' push
  also scrubs speed. The full-lock angle at speed is what asks the front for 1.25 × its grip (`SteerAngle`,
  `SteerOverGrip`), so the lock is limited by grip, not by a fixed share.
- **Sudden input**: the body's roll follows the cornering as a damped spring (`CarState.RollLoad`, 1.4 Hz, ζ 0.3); while it
  swings fast (more than 1.5 g/s, counted against the surface's grip, so a yank on gravel or snow counts for more) the load
  jumps between the tyres and the rear loses up to `GripMode.Unsettle` of its grip. A gradual input keeps the roll slow and the
  line; a yank lets the tail step out. Both axles are equally stiff per unit of load at small slip (only the limit differs), so a
  cross-fall does not turn a car driven straight.
- **Loose ground** (the surface's `Loose` × the level's): takes rear grip (`LooseRear`) and lets full lock ask further past the
  grip (`LooseSteer`, the old loose mode's extra yaw), so gravel and snow slide more and level 3 drifts there.
- **SLIDING 0–3** (`GripMode`): rear grip share of the front (`Rear` 1.16 / 1.10 / 1.04 / 1.00), how much it lets go past
  its peak (`RearCurve`), `Unsettle`, and how firmly a slide is caught once the rear is past its peak (`Assist`, none on the
  handbrake). Level 0 still slides when thrown but recovers by itself; level 1–2 recover when the wheel is let go or with a
  short counter-steer; level 3 comes round readily.
- **Per car**: `CarSpec.SteerLock` (front-wheel angle at full lock); 0.6 rad unless the real car needs another: the Volvo 240
  0.625 rad for its 9.9 m kerb-to-kerb. The 911s turn in 9.1–9.9 m (real 10.95 m), the Ranger in 12.8 m (real 12.7 m).
- **Keys and touch buttons** are on or off, so `CarController.RampKeySteer` winds a held key on over 0.1 s at walking pace
  to 0.4 s from 90 km/h and lets it off three times as fast; pad, wheel and scripted drivers steer as they are. The front
  wheels are drawn at the angle the sim steers (`CarState.SteerAngle`). Each slide at speed logs one `slide:` line at its start
  and end (peak body slip angle; `CarDiagnostics`).

Measured (Carrera, level 0, cruise control; before → after): path radius at full lock 3.8 → 3.1 m at 20 km/h, 6.0 → 6.3 m at
30, 10.7 → 10.3 m at 40; cornering limit 1.19 g → ~1.24 g on dry asphalt; full lock at 90 km/h thrown in within 0.05 s vs wound
on over 1 s: peak body slip 1.3° vs 1.3° before (every level alike), now 7° vs 3° (level 1: 9° vs 5°, level 2: 15° vs 7°,
level 3: a spin vs 12°); a held key (0.4 s ramp) lands in between. Same at 30, 60 and 144 frames a second. Tests:
`Tests/EditMode/Vehicle/SteeringTests.cs`; `HandlingTests` now steer through the key ramp as the game does.

### Engine sound (2026-12-10)

Each car has its own synthesized engine (no recordings): `Vehicle/EngineVoice.cs` holds the recipe per car as data,
`Vehicle/EngineSynth.cs` bakes it, `Vehicle/CarAudio.cs` plays it. A four-stroke fires each cylinder once every two
turns, so the note is rpm × cylinders / 120 Hz; the firing angles and pulse strengths over the 720° cycle give each
layout its character, and fixed formants per car (exhaust body and rasp, intake, valve clatter, diesel knock) its timbre.

| Car | Engine as heard | Idle–redline (rpm) | Firing Hz idle / 4 000 rpm | Extras |
|---|---|---|---|---|
| Porsche 911 | early flat-six on carburettors, loud intake howl, banks alternating | 950–7 200 (the game's 12 000 mapped) | 48 / 200 | |
| 911 Carrera 3.2 | injected flat-six, smoother, deeper | 900–6 800 | 45 / 200 | |
| 911 Turbo (930) | flat-six muffled by the turbine | 900–6 800 | 45 / 200 | turbo whine with the boost, wastegate flutter on lift-off |
| Volvo 240 Turbo | even inline-four, buzzy | 800–6 000 | 27 / 133 | turbo whistle, blow-off "pssh" |
| MV6 '83 Group B | 90° V6 firing 90°/150°: raspy, open trumpets | 1 100–9 000 | 55 / 200 | backfire pops on lift-off high in the revs |
| Ford Ranger Offroad | 3.2 l inline-five turbo-diesel: low warble, knock | 750–4 500 | 31 / 167 | soft turbo whistle (throttle × revs) |
| Baja Bug | VW air-cooled flat-four on short pipes: uneven "putt", valve clatter, fan whine | 850–6 000 | 28 / 133 | |
| Buggy Type 736 | Skoda 1000 MB rear inline-four, 1 litre: thin and busy | 850–5 500 | 28 / 133 | |
| Aventador SVJ | 6.5 l 60° V12, even firing every 60°: clean scream (6th order over the banks' 3rd), metallic rasp, intake howl | 900–8 700 | 90 / 400 | crackle on lift-off high in the revs, faint gear whine |
| Renault 5 Turbo | 1.4 l turbo inline-four, buzzy | 950–6 500 | 32 / 133 | turbo whistle, blow-off "pssh", a few pops |
| Audi Quattro S1 | 2.1 l turbo inline-five, open pipe: warble (each pulse a little different) | 1 100–8 000 | 46 / 167 | loud turbo whistle, wastegate flutter, bangs on lift-off |
| Ferrari Testarossa | 4.9 l flat-twelve, even firing: deep, round, smooth | 900–6 800 | 90 / 400 | |
| Lancia Stratos HF | 2.4 l Dino 65° V6, even firing (offset pins), three carburettors: metallic howl, loud intake | 1 000–8 000 | 50 / 200 | pops on lift-off |
| Formula Offroad (JS buggy) | cross-plane V8 burble | 800–7 000 | 53 / 267 | a few pops |

How it plays in the web player (no runtime filters there): when a car is spawned, 4 rpm points (idle to 0.9 × redline)
× 3 loops (on load outside, on load in the cabin with the exhaust muffled, off load with weak uneven overrun pulses) are
baked one point per frame (~5 ms each in Mono; the browser log says `audio: <car> engine … baked in N ms over 5 frames`)
and freed with the car. Every loop holds whole engine cycles and starts on a firing, so all layers play in step; each is
pitched to the rpm and cross-faded by rpm (linear in log rpm), throttle (the load) and the view (camera at the driver's
eye = cabin; the wind is also quieter there). The limiter chops the note, a misfire cuts it, engine damage makes it
stutter. About 0.5 MB of clips per car. Mute (`M`), pause and the start screen work as before.
In a tunnel (the camera inside a tube) the engine is deeper and louder (owner 2026-12-19): 65 % of the outside voice moves
onto the low-passed cabin layers and the engine is ×1.7 (~+4.6 dB), eased in over ~0.35 s (`EngineMix.TunnelMix`; no new clips —
the web player has no runtime filters or reverb).
Tests: `Tests/EditMode/Vehicle/EngineVoiceTests.cs`.

## Road arrow and finish gate

The direction arrow lies on the road ahead of the car (`Runtime/Gameplay/RoadArrow.cs`; it replaced the small arrow in
the pace-note box: since 2026-12-20 an arrow at the turn's angle, soft 45°, 90° or hard 120° left or right, straight on while
the next turn is over 400 m away, with the metres under it, `UI/TurnArrow`; on a phone it sits under the clock row, beside the
HUD buttons, which keep clear of it). It is a flat, unlit,
semi-transparent yellow arrow (shaft 8 m, head 4.5 m) whose tail is 15 m ahead at rest and up to 30 m at speed
(`AheadFor`). The chase camera rides at least 1 m over the car's roof (`GameController.WireCamera`: 3.06 m for the
Ford Ranger, whose 2.06 m roof hid the road for ~40 m from the 2.4 m camera; unchanged for the other cars), and the arrow
never lies nearer than the road the chase camera sees over the roof (`SeenOver`). On a stage it follows the stage
line, so it bends with a corner and points the way the pace note says; in free drive it walks along the road the car is
on in the direction the car faces (straight on across junctions). Every vertex is put on the drawn road each frame
(`IGround.HeightAt`, the layered ground asked at the car's own level: on a deck it stays on the deck, under an overpass on
the road below, in a tunnel on the floor), 5 cm up and drawn with `Resources/Marks/RoadMark.shader` (blended, depth
offset, no depth write: no z-fight, never through the car). It fades out within 8–14 m of the car, dims under a bridge
deck or in water, shows during the countdown and racing, and stops at the finish line.

The finish gate (`Runtime/Gameplay/FinishGate.cs`) stands where the clock stops (`GameController.FinishBefore`, 6 m before
the end of the stage line; on an endless stage over the end of the sector the car is in; none in free drive): two red and
white posts 0.8 m outside the drawn road's shoulders (the road graph's width there), standing on the flat carve apron, a
black-and-white checkered banner across the road 5 m up (in a tunnel lower, under the arch, at least 2.8 m), lit like the
world (Rally/Tunnel vertex colours: lamp-lit in a tube) and casting shadows, and a checkered line painted across the
carriageway (RoadMark, lit). The posts are box colliders on layer Buildings, solid for the car like house walls. The game
places it again twice a second, so a road graded again under it, the road's width arriving with its tile or a rebase moves
it; a new stage, restart, shared link or MENU → START ENGINE builds it for that stage.

On a stage the surface the car reads (HUD tag and the gravel 120 km/h limit) comes from the drawn road under it
(`IGround.SurfaceAt`), not from the stage line, which only knows the stage's default gravel: before, every asphalt road
of a stage read GRAVEL and held the car to 120 km/h (Nestunnelen too), and during the countdown the tag read GRAVEL
before the first step.

`PreviewShots -previewStage "NAME|WHERE|CAM;…"` shoots the car placed on the stage line with the engine running (WHERE:
metres, `end-N`, `bend`, `hairpin`, `tunnel`, `tunnelin`, `bridge`, `side-N` for a view across the line at the finish, or
`@LAT,LON,YAWDEG`; CAM 1 overhead, 2 chase, 3 seat) and logs the surface the car reads, the arrow and the gate.

## AI opponents (P1, merged 2026-12-22; P0 2026-12-19)

`tasks/plan_20261218_ai_opponents.md`, Mode A RACE. On the start screen **MODE** switches FREE (the default)
and RACE; for RACE, **OPPONENTS** sets how many AI cars (1–7, at most 3 on a phone / NEAR detail range) and **SKILL**
EASY / NORMAL / HARD. Saved in localStorage (`rally.mode`, `rally.opp`, `rally.skill`). A link's `&mode=race|free`,
`&opp=N`, `&skill=` win for the visit (`&mode=race` alone: 3 cars); SHARE and the address bar carry the choice
(`&mode=race&opp=N&skill=hard`; FREE, the default, is not written). Any stage: an OSRM route, a saved or tourist route, `seed=` endless.
- **Endless stage.** It has no end, so a race on it has a length: `&len=` km (1–100, 10 by default) from your grid slot; the
  race box shows the km left. At the line you finish and drive on free. A field of cars cannot turn round in a dead end, as an
  endless stage does now and then: for a race up to 32 variants of the seed are tried, then the start road the other way (`StageSeed`), and the race ends 40 m before
  the first turn back at the latest (`RoadLine.FirstTurnBack`); with under 500 m it is refused. Town starts can give a short race.
- **Ferries.** A route with a ferry leg (≥ 400 m of the stage line on an NVDB 770 ferry line) is not raced: "RACE: NOT ON
  ROUTES WITH A FERRY · FREE DRIVE".
- **Traffic.** No road traffic while a race runs (a closed road: the AI drivers use its whole width); it comes back after the finish.
- **Rooms.** No race in a friends room yet ("RACE: NOT IN A ROOM YET · FREE DRIVE"; phase P3).
- **Rules equal for both.** A stuck AI car (4 s free to go without progress) is put back on the road out of your view, after 10 s in view too (+5 s, as TO ROAD costs you); an AI car
  that runs a red light gets your 10 s (it does not stop for reds yet).

- **Field.** N of 12 fictional characters (`Runtime/Opponents/Roster.cs`: name, home place, favourite garage car, one paint,
  pace, aggression, consistency), picked and ordered by the stage's start (rounded to 10 m), so a shared link gives the same
  field. Each drives its own garage car (another one when that car is not in the garage) in its paint with its start number.
- **Grid.** The AI cars take the `Net/StartGrid` slots 0..N−1 ahead of you; you are slot N, last, where the stage put you
  (your start never moves). They drive off at GO.
- **Driving.** Each follows its own racing line at the speed the bends, the surface, your tyres and the winter road allow
  (P0). Among cars (`RaceTraffic`): behind a car in its way it keeps a time headway (0.8 s careful … 0.4 s aggressive); when
  it is faster by more than 3 km/h, the road is wide enough (half width ≥ 2.6 m), the side has room and no bend within the
  pass asks it to slow, it moves beside the car, passes, and goes back to its line once clear. Off its line it slows for the
  tighter inside of a bend. It never moves onto a car already beside it.
- **The road, not the stage line.** The stage line is simplified and cuts corners (up to 13 m at a hairpin); the AI cars drive the
  points it was made from (`RoadLine`), their metres stay the stage's. Metres off the road count against the drawn road.
- **Contact.** You, and the AI cars among themselves, are solid to each other as friends' cars are in a room
  (`Net/CarContact`): pushed apart by mass shares, a new contact an impact and damage for both (learner mode: the push, no
  damage). A wrecked AI car is out (DNF); after 5 s standing it is taken off the road.
- **Place and gaps.** Under the pace-note arrow, top right: your place (`P3/5`) and the gaps to the cars ahead (`NILS +1.8 s`)
  and behind (`KARI -0.6 s`); on a phone the place and one gap, and the box gives way to the open quick bar.
- **Physics.** Within 300 m of you on loaded ground the nearest 4 cars (1 on a phone, the P0 cost gate) run the same car
  physics as yours (CarSim); the rest, and cars beyond 400 m and out of view, the kinematic model. Not drawn beyond 600 m
  (300 m on a phone) or past the finish. Once QUALITY (AUTO too, during a race) turns far traffic off: 1 physics car, drawn to
  300 m, shadows within 25 m instead of 60 (`GameController.OpponentLimits`, `ShadowMetres`, `QualityLadder.OpponentPhysicsSlots`).
- **Not yet**: the list on Y, MAP icons, stopping for reds, mistakes, catch-up, reversing out when stuck, sound.
- **Survey.** `PreviewShots -previewRace SECONDS` drives like `-previewDrive` and appends `race:` lines to bench.txt: per AI
  car its metres, metres off the road, stuck seconds, recoveries, handovers, DNF; the totals with AI–AI impacts.
- Cost: with `&probe` an `opp:` line every 10 s gives the average and p95 ms per frame of all AI cars, how many run physics,
  the leader's metres, a line per car (place, speed, pedals, the drawn road under it), metres off the road, stuck seconds and handovers; `bench: section totals` lists `opp`, `.opp.sim`,
  `.opp.view`.
- Tests: `Tests/EditMode/Opponents/OpponentTests` (P0: the driver in a bare CarSim on synthetic roads and three real stage
  lines, `Fixtures/race_routes.txt`) and `RaceTests` (roster, grid, following, passing, a field on the bends course, contact,
  wrecks, place and gaps).

## Road traffic (P0 and P1, 2026-12-20; merged 2026-12-21, NORMAL by default since 2026-12-24; P2 bodies, town density, signals 2026-12-21 evening)

`tasks/plan_20261212_traffic.md`: computer-driven cars and vans on the loaded roads round you. **NORMAL (up to 32) by default** (owner 2026-12-24;
off in batch-mode surveys and tests unless the link asks); `&traffic=off|low|normal` in a link wins, then the player's own choice, localStorage `rally.traffic`. SETTINGS > TRAFFIC: OFF / LOW / NORMAL (remembered; Help has a TRAFFIC paragraph). Traffic is local
to your browser: friends in a room see their own.

- Roads: `RoadLink` carries `Oneway` (+1 with / −1 against the way's one-way; roundabout rings and motorways are one-way),
  `Roundabout`, `Kmh` (OSM maxspeed), `Half` (the drawn half width), `Lanes` and `Access` (`RoadAccess`: Public,
  Motorway, PsvOnly, Private, Closed). `Barred` (the stage walk's rule) is unchanged.
- `Runtime/Traffic` (`Rally.Traffic`, pure C# apart from the view): `TrafficNet` (lane links in right-hand traffic, never
  against a one-way, no private, bus-only or closed roads, no tracks; built from the loaded road graph in WorkBudget slices
  when it changed), `TrafficSim` (spawn ring 400–1200 m — in a town, where the cap fills nearer, only as far out as it fills,
  retired 300 m beyond that — never in view within 250 m, retired beyond 1500 m or 600 m behind; slow for turns at nodes;
  density per road class × the hour curve; seeded identity; IDM following under each lane's limit and curve speed; a seeded
  path choice at every node with turn signals; one box lock per junction; dead ends park; you are a leader and an obstacle;
  oriented-box contacts), `VehicleSheet` / `VehicleMesh` (procedural generic bodies C1–C8 and vans V1–V2, no brands, generic
  plates with a leading 0 that no real car has), `TrafficView` (one instanced draw per type and LOD plus the wheels,
  `Rally/TrafficBody` through the material asset `Resources/Traffic/TrafficBody.mat`: a build keeps a shader's instancing
  variants only for a material asset with instancing on, so a `new Material(shader)` drew nothing on the web).
- A contact with a vehicle pushes and damages your car by the masses (`CarController.ApplyCarHit`), from 60 km/h between them it can fly and roll over, LEARNER too (`Vehicle/CarTumble`, 2026-12-24); the vehicle stops with
  its hazard lights on.
- Throttled by the machine (`GameController.TrafficLimits`): the phone budget / NEAR detail range halves the cap (NORMAL 16,
  LOW 6) and keeps the ring and the drawing within 700 m; QUALITY's full-traffic step halves the cap again and draws the
  LOD2 box beyond 120 m, its far-traffic step draws none beyond 300 m (ring 600 m). A lower cap retires the farthest first.
- The bodies (2026-12-22, owner: "look more realistic"): `VehicleShape` is the surface as formulas of the sheet's row (lower body in rings
  with a shoulder crease, bonnet, cabin with bowed screens, roof); `VehicleMesh` samples it at each level's stations, so a change of level
  keeps the outline: Near (≤ 1 500 triangles: wheel wells, mirrors, crease), Body (≤ 350), Mid (≤ 160), Far (≤ 40, two blocks with lamps).
  What would cost triangles is on the type's skin (`VehicleSkin`): one 512² texture (256² on a phone; 1.4 / 0.35 MB with mips) painted in
  code in four steps, one step a frame, when the type first comes within the body range; until then it is drawn as Far. Skin: colour =
  paint × r + g, b gloss, a lamp lens (b 1 the lamp, 0 its indicator). Lamp channel, skin flag and skin uv are in TEXCOORD0.
- Levels by the machine (`GameController.TrafficDetailed` / `TrafficLod0M`, `TrafficView.Level`): Near to 60 m, Body to 300 m, Far to 1000 m; on
  the phone budget and once QUALITY turns full traffic off Body to 30 m, Mid to 300 m (120 m), Far beyond, the 48-triangle wheel and
  `_Plain` shading (the mirror per vertex, no glint).
- `Rally/TrafficBody`: sun, probe, street lamps, fogs; a clear coat that mirrors the probe's sky and ground by Fresnel, the sun's glint,
  dirt from the sill up (`TrafficView.Dirt`: dust, or salt by the road's winter `_RoadWinter`). Probe, dirt and fogs per vertex.
- Town streets (an OSM limit of 50 km/h or less, off the trunk roads: `TrafficSim.TownStreet`) carry three times the class
  density (plan §3.2), so a town street at rush hour has cars in view; the cap still binds and the ring then shrinks to where
  it fills.
- Signals (P2, first part): vehicles stop at the stop line of a red, red+amber or a dark plant's red flash (`SignalCycle.MustStop`),
  stop at amber only when they still can at their comfortable rate, and go on green; a vehicle waiting at a red does not hold the
  junction box. The plants within the ring are handed to the sim every frame (`TrafficSim.Plants`, the signals' own clock).
- Animals in the road (the live actors within 600 m: moose, deer, reindeer, muskox, bodies) are leaders for the traffic, so it
  stops for them; never a contact.
- Not yet: priority rules, give way, stop signs and roundabout entry (rest of P2), buses and trucks (P3), overtaking and parked cars (P4).
- Cost: with `&probe` a `traffic:` line every 10 s (cap, ring and draw range, average and p95 ms, live, drawn, draws, nearest, lanes); FrameProbe `.traffic`,
  `.traffic.draw`.
- Tests: `Tests/EditMode/Traffic` (`VehicleMeshTests`: sizes, triangles per level, closed bodies, open arches, a lens for every lamp). Pictures of
  every type by day and night, at 10 / 25 / 60 m and of every level, with triangles.txt: `DISPLAY=:0 Unity -batchmode -projectPath unity
  -executeMethod Rally.Editor.PreviewTraffic.Run -trafficOut DIR [-trafficPhone] -quit`.

## Moose and muskox

Nothing crosses the road but animals, and only where they really live (people go along it: "Cyclists and pedestrians"). **Moose** come out only on the road authority's
wildlife danger stretches (NVDB 291, from the map data bundle or NVDB): while you drive through one, a moose comes out
of the trees at random (seeded per stage, so every player meets the same ones) and walks across, bounds across in leaps,
leaps into the road or walks in and stands there for a while; without the stretch data no moose appear. **Muskox** live
on Dovrefjell (E6 Hjerkinn–Kongsvoll and around): herds of 3-10 graze within sight of the road, bunch up and face the
car, and now and then a herd crosses or a lone bull stands in the road. Both are **rare**, as on a real drive (2026-12-17):
one or two moose in a two-hour drive over Dovrefjell (one per ~20 km of wildlife stretch; fewer where the road has fewer
stretches), and a muskox herd on about one E6 crossing of Dovrefjell in ten. A hit costs **20 s** (moose) or **25 s** (muskox)
and damages the car. Struck at 15 km/h or more the animal dies: a short splat of blood, it is thrown ahead and to the side
and falls onto its side, a blood stain spreads and fades over minutes, a herd near it scatters, and the body stays on
the road — driving into it again is a jolt and a knock (no penalty). Slower, it staggers and runs off. The hit itself slows
the car by the animal's weight (a moose at 80 km/h takes about 30 % of the speed, a muskox a little less, a nudge almost
nothing) and damages the front — a holed radiator, a misfiring engine, a burst tyre at speed — but never wrecks it. Debug links
`&moose` and `&muskox` put animals standing in the road near the start. Both animals are procedural skinned meshes with a fur shader, animated in code (`Runtime/Actors`,
see README-world.md, "Wildlife danger stretches, moose and muskox"); `Rally/Render Moose Previews`
(`Rally.Editor.PreviewMoose.Run -mooseOut DIR`) renders check pictures of both.

**Reindeer, bears and wolves** (2026-12-11) live where they really do: **reindeer** in the reindeer herding areas (all of
Norway north of Femunden–Trollheimen; most of all in Finnmark, about a herd every 30 km in winter) and on the wild reindeer
fjell (Hardangervidda, Setesdal heiane, Nordfjella, Ottadalen, Snøhetta, Rondane, Knutshø, Forollhogna, above the tree
line) — herds of 3-15 that stand on the road, cross one by one or graze on the verge, fewer in summer; **bears** in Pasvik,
inner Finnmark, inner Troms/Nordland, Lierne and eastern Hedmark (Trysil, Engerdal, Åmot, Stor-Elvdal), rare, never in the
den season (mid-October/November to April, later in the north), mostly at dusk and dawn; **wolves** in the wolf zone along
the Swedish border (Østfold, Akershus, Hedmark), alone or in pairs, very rare, mostly at dusk and at night. Bears and
wolves are so rare (2026-12-17: about one in 2 500–3 500 km inside their areas) that most players never meet one. In **December 5 % of the reindeer have Rudolph's red nose**, glowing at night. A hit costs **15 s**
(reindeer, ~100 kg), **25 s** (bear, ~200 kg) or **10 s** (wolf, ~40 kg) and slows and damages the car by the mass, as for a
moose. Debug links: `&reindeer` (a herd standing in the road), `&bear`, `&wolf` (a pair) and `&rudolph` (every reindeer
red-nosed). Rates, areas and sources: README-world.md, "Reindeer (and Rudolph), bears and wolves".

**In free drive too** (2026-12-11): the roads around the car are planned as it drives — about 2 km straight on and the side
roads at the junctions ahead, in ~1 km pieces of road that are forgotten again behind the car — with the same areas, seasons,
light, wildlife stretches and rates as a stage. Each piece is seeded by the road itself, so the same road gives the same
animals on every visit and to friends in a room. Animals come out 150–350 m ahead, never beside the car, never in a tunnel.
Free drive has no clock, so a hit costs no time, but the damage, the lost speed, the blood and the body on the road are the
same. The debug links work there too (from 200 m along the road ahead of the start). Details: README-world.md, "Animals in
free drive".

## Parked cars (2026-12-26)

The traffic's cars and vans stand by houses (none, one or two), in farm yards, at cabins, shops and churches, on the mapped car parks, along small streets among houses (few by villas, most among blocks) and
now and then where a track begins. The place, the car and its colour come from the map; whether it is there from the date and the part of the day (night 22-07, day 07-16, evening 16-22).

- **Never** in a lane, within 5 m of a junction, at a bus stop, a crossing, a bend or roadworks, on a bridge or a main road, in a house, tree, fence or water. None along the road in a RACE or where the snowbanks stand.
- **Solid:** a hit pushes and damages like the traffic (LEARNER: no damage). TRAFFIC: OFF leaves them.
- **Cost:** to 260 m and 140 cars; phones and NEAR 120 m and 40; fewer with QUALITY.
- **Links:** `&parked=0` none, `&parked=all` every place taken. Survey and pictures: `PreviewShots -previewParked` (parked.txt, every fault count 0).

## Cyclists and pedestrians (2026-12-25)

Owner: "We need to add the odd bicyclist and pedestrians along smaller roads. If any are hit add significant time penalty." Now and then somebody rides or walks along a **smaller road**, on stages and in free drive.

- **Where:** residential streets, living streets, unclassified and tertiary roads, service roads in built-up places, and secondary roads with a limit of 50 km/h or less. Never on motorways, trunk or primary roads, motor
  roads, tracks, in tunnels or roundabouts, where the road forbids them, or where the map has a foot or cycle way of its own within 12 m of the road (people use that one; nobody is drawn on it).
- **How many** at noon on a fine summer day, per km: in towns and villages 0.3–0.9 walkers and 0.1–0.5 cyclists by the kind of road, in the open country 0.04–0.12 and 0.08–0.09. Fewer towards the evening, almost none from 23 to 5
  and in heavy rain or snow (3 mm an hour of rain, 1.5 mm of water as snow); cyclists at a twelfth in winter. At most 6 are alive at once (3 on the phone budget, three quarters from the QUALITY step that halves the birds).
- **How they go:** a cyclist keeps to the right with the traffic (about 18 km/h), a pedestrian on the left shoulder facing it (5 km/h), behind the kerb on a town street; a quarter of the walkers are two. They look round and move to the edge
  when a car comes fast, a cyclist wobbles when it passes close and lets a car that has followed him for 3 s by. Where a bend or a hilltop would hide them within the stopping distance at the limit, nobody comes out. They come out
  beyond what is drawn (260 m, 200 m on lower QUALITY, 160 m on phones) and are faded in over 25 m.
- **Others:** the traffic waits behind them while somebody comes the other way, else goes round with 0.6–1.2 m to spare; the AI drivers of a RACE pass them like slow cars; LEARNER's guide steers round them and brakes where there is no way round.
- **A hit** (from 5 km/h between the car and them): **+60 s** on a stage (`GameFlow.PersonHitPenaltySeconds`), `HIT A CYCLIST  +60 s` on the status line, a dent in the bodywork (never the engine, the radiator or a tyre) and about 6 % of the speed. LEARNER adds no time and takes no damage, free
  drive has no clock; the message and the count come all the same, and the finish line says how many. He tumbles onto the verge, sits up and stands; no blood and no injury is ever shown, and the same person cannot be hit twice.
- **Clothes:** adults, twelve sets for each kind; winter jackets, hats and scarves in winter, a helmet on five of six cyclists, reflective vests in the dark (and on some by day), a lamp and a rear light on the bicycle.
- **Switch:** SETTINGS > TRAFFIC (OFF none, LOW half as many). **Friends** in a room meet the same people starting from the same places that day (they come from the road and the game's date); how far each has walked or ridden, and
  who has been hit, is each player's own.
- **Links:** `&people=0` nobody, `&people=5` five times as many at any hour, `&people=near` two cyclists and a pair of walkers just ahead of the start, `&people=lane` a cyclist and a walker in the way near the middle of the road, to try a hit.

## Roadworks (2026-12-25)

Owner: "There should be odd roadworks crews blocking one lane. Setting up temporary traffic lights." One lane closed, the other shared in turns, laid out after Statens vegvesen's handbook N301, plan 2.03 "Fast arbeid med bruk av
trafikklyssignaler".

- **Where:** two-way, two-lane, paved trunk, primary, secondary and tertiary roads from 6 m of carriageway with a limit of 50 to 90 km/h (trunk roads up to 80, no motor roads), where 40–120 m of works and the lights fit: no junction between the lights nor within 35 m of a stop line, no bridge, tunnel, level
  crossing or path, no road beside it, at most 6 % steep (N301 3.4.3.1), no bend under 150 m radius, the lights seen from 110 m, no real traffic lights within 250 m, 500 m from the start and the finish.
- **How often:** at most one 2 km map tile in nine has a site in a week, and only if a place in it will do; the share follows the month (June–August all, May and September 90 %, April and October about half, November to March 10–25 %). Two sites are 2 km or more
  apart. Road, map tile and week (Monday to Sunday) are the seed: the same for everybody in a room, and it stands for the whole visit.
- **The lights** stand 25 m before the works and 50 m after them and run red+amber 1.5 s, green 12 s, amber 3 s, then red both ways until the lane is empty: the length between the stop lines at 35 km/h (25 at a limit of 30) + 5 s (N301 fig. 3.4.2), 17 to
  26 s. A whole cycle is 68–84 s. Real sites change by the traffic; here the clock decides, so friends see the same phase.
- **They are lights like the others:** a red one run is +10 s by the same rule; traffic cars stop at the line, go in turn at 36 km/h and stay out while anybody comes the other way, whatever the lights say. The AI drivers of a RACE pay for a red
  as at real lights, keep to the free lane and pass at about 60 km/h.
- **Signs:** 110 over 132 and "200 m" at 200 m, the lowered 362 (50 km/h; 30 where the road has 50) on both sides, "Ved rødt lys stopp her" at the line, and the end: 364, or the road's own 362 where that is not 80 or 50. Temporary warning signs, limits and
  plates have the fluorescent yellow-green ground.
- **Solid or not:** lorry, digger, roller, heap, trailers and barriers are solid; cones and 906 marker boards fly off when touched and stay down. The crew: GameController.People's figures, +60 s and up again.
- **Hours:** the crew works Monday to Friday 7–16, not on public holidays; else the site stands alone and its lights go on.
- **LEARNER** has the closed lane as a kerb; the road arrow, the pace note (metres to the light, then the arrow over to the left where our lane is the closed one), TO ROAD (before the stop line) and the limit on the HUD know the site.
- **Links:** `&works=0` none, `&works=400` a site at the first good place from 400 m ahead of the start, our lane closed (`&works=-400`: the oncoming one); with none within 3 km, the nearest place in the loaded tiles (the log has its position). TRAFFIC OFF does not remove them. Surveys and pictures in the editor have none unless the link asks.
- Code: `Roads/RoadworksRules`, `RoadworksPlanner`, `RoadworksSite` (all pure), `RoadworksSigns`, `RoadworksMesh`, `RoadworksView`; `Gameplay/RoadworksCrew`, `GameController.Roadworks`. Details: README-world.md, "Roadworks".
## Farms (2026-12-25)

Cows and horses stand in fenced pastures beside some farms (cattle from May to October, horses all year); a click shows their name. When the snow has gone at a place, in April or May, tractors
plough and harrow some of the fields there for about four weeks, gulls and crows behind them. From late August into October combines cut the golden grain, the straw and the last silage are
baled. Work goes on by day in dry weather, now and then with lights at dusk, seldom on Sundays. Which fields, which day and where the machine is follow from the map and the game's clock, so friends in a room see the same.
Animals, machines and bales are solid, the pasture fences are not. For a look at each: `&farm=cows`, `horses`, `plough`, `harrow`, `combine`, `mow`, `bale` in the link near a farm; `&farm=0` turns it off.
How it is built: `README-world.md`, "Farms: pastures, spring work, harvest".

## Birds (2026-12-17)

Birds are scenery: nothing to hit and no time penalty. **Hooded crows** (kråke) are about wherever people are — towns,
farmland, shores — in pairs and small groups on the ground, in trees and flying over; a few in the woods, hardly any above
the tree line. **Pigeons** (bydue) live in cities only (dense blocks over a few hundred metres): flocks on squares and streets
that flutter up when the car comes close. **House sparrows** (gråspurv) and **great tits** (kjøttmeis) live in towns, villages
and farmyards — sparrows in flocks on the ground and in trees, tits in the real trees of gardens and woods. **Gulls** (måke) are
everywhere on the coast: floating on the sea, on shores and quays, gliding over the harbour; a few inland in summer. Two eagles
are a special sight: the **white-tailed eagle** (havørn) soars near the coast and fjords, commonest from Trøndelag north
(Lofoten, Helgeland), and the **golden eagle** (kongeørn) over inland mountains and deep valleys. Both circle high and drift
in and out over half an hour; most drives show none, an hour on the coast of Nordland about every other one shows a
white-tailed eagle.

Summer is the busiest season (owner 2026-12-17: "in summer maybe some kestrel and generally more birdlife passerines, ducks"):
the **kestrel** (tårnfalk, May–September) hangs on fast wing beats over open farmland, verges and moorland — uncommon, about
one in 10 km of farmland; **chaffinches** (bokfink) in the woods and gardens, **fieldfares** (gråtrost) in flocks on fields and
lawns, **white wagtails** (linerle) on farmyards, roads and shores and **barn swallows** (låvesvale) skimming low over farms
and water, all gone south in winter; **magpies** (skjære) near houses all year. **Mallards** (stokkand) sit on lakes, rivers and
sheltered sea all year — never on a frozen lake — and **eiders** (ærfugl) in rafts on the coastal sea.

**Red deer and roe deer** (owner 2026-12-21: "seeing very few red deer and other mammals"): red deer (hjort) live in Western
Norway from Ryfylke to the Trøndelag coast (`WildlifeAreas.RedDeerWest`; 0.15 of that rate spreading east in the south, 0.02 in
the north), roe deer (rådyr) on the lowland of the south and east (below ~500 m, fading out by 900 m), less in Trøndelag and on
the west coast. Both are road actors planned like the reindeer (`WildlifeRules`, a Poisson process along the road, a seeded
stream per kind): 22 red deer / 14 roe deer groups per 100 km at dusk and dawn in their heartland (×0.35–0.4 by day, ×0.6 at
night; red deer ×0.2 above 400 m in winter). 80 % graze in the fields or at the forest edge 15–70 m from the road and stand to
watch the car — that is how you see them — the rest walk or bound across, the hazard (hit: 8 s roe, 15 s red deer). Sunnfjord at
dusk: ~2 red deer groups per 10 km. Debug `&reddeer`, `&roedeer`.

**Sheep, lynx and red foxes** (owner 2026-12-23: "The mammals would be nice to include"): **sheep** (sau) are out from 1 June to
15 September only, in flocks of 2–7 (ewes with bells, lambs), about one flock every 25–30 km on the fjell, a fifth of that in the valleys,
fewer in Finnmark, none in towns. 45 % of the flocks rest, half of them on the warm asphalt, and get up when the car is 25–60 m
away; 30 % wander into the road and stand; the rest graze on the verge. They are only on the road where its line shows them from
100 m both ways. **Red foxes** (rødrev) trot or gallop across anywhere, towns too, at dusk and at night (~2 per 100 km, 0.3 by day);
a **lynx** (gaupe) in the forest is the rarest animal of all where bears and wolves live (~0.01 per 100 km). All three turn back from a fast
car. Hits: 10 s, 5 s, 8 s. Debug `&sheep` (a flock lying in the road), `&lynx`, `&fox`. At most 32 animals live at once
(`ActorManager.LiveCap`; 16 on the phone budget, three quarters once QUALITY halves the birds). Rates and rules: README-world.md, "Sheep, lynx and red foxes".

**How they look** (owner 2026-12-23: "refresh all the mammals so they look more realistic"): every mammal has its summer and winter coat and its antlers by sex and month
(moose bulls bare-headed January–April, reindeer cows antlered until May), in three levels of detail. README-world.md, "How the mammals are drawn".

**Species by place and season** (owner 2026-12-21: "make sure also to add more suiting species for both place and time of
year"): **greylag geese** (grågås) graze coastal fields and sit on lakes from mid-March to October and fly over in flocks of
15–50 in a V in spring (March–April) and autumn (September–October); **whooper swans** (sangsvane) winter on open water south of
66° and breed on northern and mountain lakes in summer; **grey herons** (gråhegre) stand still at the water's edge, on the coast
all year to Nordland, by lakes in summer; **oystercatchers** (tjeld, March–September) on shores and coastal fields; **great
cormorants** (storskarv) on the sea; **common cranes** (trane, April–September) on bogs and, on the way in April and
August–September, in flocks on the fields and in the air; **black grouse** (orrfugl) at forest edges and bogs — cocks at the
lek at dawn in April–May — and **capercaillie** (storfugl) in the coniferous forest, both busiest at dawn and dusk; **willow
ptarmigan** (lirype) in the mountain birch and on the heath, white November–April; **golden plovers** (heilo) on the summer heath.

**The seasons' birds** (owner 2026-12-23: "Maybe also add more bird species reflecting seasonal changes"): sixteen more species.
In winter **bullfinches** (dompap) sit in the garden trees and pick seeds on the snow, flocks of 10–35 **waxwings** (sidensvans) sit in the towns' broadleaf trees or wheel over them
(the game's stand-in for their rowans; from late September in Finnmark, from the middle of October in Oslo, gone when the berries are:
the north by Christmas, the south during February), **long-tailed ducks** (havelle) on the sea and **goldeneyes** (kvinand) on
fjords and open rivers. Spring brings **starlings** (stær), **lapwings** (vipe) and **curlews** (storspove) to the fields, Jæren
first, **redwings** (rødvingetrost) to the birch woods, **snow buntings** (snøspurv) in flocks on the fields on their way to the high fell,
and **pink-footed geese** (kortnebbgås) to the inner Trondheimsfjord (mid April – mid May, and again from mid September). In summer **arctic
terns** (rødnebbterne) hover and dip over the shore water, **swifts** (tårnseiler) race over the towns' roofs, **black-throated divers**
(storlom) lie on forest and mountain lakes, and **puffins** (lunde) and **kittiwakes** (krykkje) are at sea by their known
cliffs (Runde, Røst, Værøy, Bleiksøya, Gjesværstappan, Hornøya … and the kittiwake towns such as Tromsø, Vardø, Ålesund). From July
starlings, then fieldfares and redwings, gather in flocks. **Ravens** (ravn) are about all year outside the cities. The summer birds now
come and go by place: a swallow is in Oslo at the end of April and in Finnmark three to four weeks later, later too on the fell, and
leaves earlier there; inland the residents' winter lasts to the end of April in the far north. Mallard and eider flocks are half brown hens, all brown
when the drakes moult in late summer. More species, not more birds: the same cap, and groups per km² within about a tenth of before,
fewer in April, September and October in the north, more by the bird cliffs.

**The common birds** (owner 2026-12-23: "the birds look great, add 25 most common missing birds to the collection"): willow warbler (løvsanger),
brambling (bjørkefink), meadow pipit (heipiplerke), robin (rødstrupe), blackbird (svarttrost), siskin (grønnsisik), redpoll (gråsisik), song thrush
(måltrost), goldcrest (fuglekonge), willow tit (granmeis), blue tit (blåmeis), dunnock (jernspurv), wren (gjerdesmett), pied flycatcher (svarthvit
fluesnapper), wheatear (steinskvett), bluethroat (blåstrupe), wood pigeon (ringdue), redstart (rødstjert), greenfinch (grønnfink), house martin
(taksvale), common gull (fiskemåke), common sandpiper (strandsnipe), yellowhammer (gulspurv), jackdaw (kaie) and great black-backed gull (svartbak); the
"gull" of before is the herring gull (gråmåke) now. No more birds than before: some of the chaffinches, tits, fieldfares, gulls and crows are now the birds
that live beside them. Chaffinches give way to bramblings and redpolls toward the tree line and the north, great tits to willow tits; meadow pipits, wheatears
and, at the tree line, bluethroats are the fell's small birds.

**Typical birds** (owner 2026-12-23: "Keep adding typical norwegian bird species..."): coast — guillemot (lomvi), black guillemot (teist), gannet (havsule), red-breasted merganser
(siland), velvet scoter (sjøorre), shelduck (gravand), turnstone (steinvender), purple sandpiper (fjæreplytt, winter); lakes and rivers — the dipper (fossekall, the national bird, all year at
running water), osprey (fiskeørn), goosander (laksand), red-throated diver (smålom), tufted duck (toppand), wigeon (brunnakke), black-headed gull (hettemåke); fell — rough-legged
buzzard (fjellvåk), long-tailed skua (fjelljo), dotterel (boltit), ring ouzel (ringtrost); woods — black woodpecker (svartspett), great spotted woodpecker (flaggspett), crossbill
(grankorsnebb), jay (nøtteskrike), Siberian jay (lavskrike), hawk owl (haukugle), goshawk (hønsehauk), nuthatch (spettmeis), cuckoo (gjøk); farmland and the south — common buzzard
(musvåk), redshank (rødstilk), mute swan (knoppsvane), Canada goose (kanadagås), barnacle goose (hvitkinngås). They share the groups of the older species, so there are no more birds than before.

**Birds of prey, 156 species** (owner 2026-12-24): pygmy owl (spurveugle), great grey owl (lappugle), hen harrier (myrhauk), merlin (dvergfalk), gyrfalcon (jaktfalk), hobby (lerkefalk). They, goshawk,
sparrowhawk, hawk owl, peregrine and the buzzards have rates of their own (`BirdRules.HostRate`); `WinterHunter` species are out by day and in the blue light all winter.

**Bird watching sites** (owner 2026-12-25: "Add a list of the top 25 bird watching sites in norway, preferably reachable by car. Also make sure there good number of suitable species there"):
within 1.5 km of each of the 25 sites, most at its viewpoint, there are groups of the site's own birds besides the ordinary ones: cranes and bluethroats on Fokstumyra in June, puffins and gannets
off Runde, king eiders at Vardø in March, waders on the flats at Ørland in August. Each kind has its months there, so a site is quiet when it is quiet in nature: a month chosen in TIME brings
the birds. The waders stand at the water's edge. Birds of prey and owls are not in the lists, and no nest place is told. The most birds drawn at once is as everywhere else.

**Females and finger feathers** (owner 2026-12-25): the ducks and the songbirds whose sexes can be told apart have a female model of their own (35 with mallard and eider), and a flock holds both: about half and
half, pairs in spring, more females and brown young birds after the summer. A click on one says "bokfink (hunn)", "chaffinch (female)". Eagles, buzzards, hawks, harrier and osprey soar on wings that end in
separate finger feathers, as do raven, crows, crane and heron; falcons have pointed wings, owls round ones.

**Owls, 161 species** (owner 2026-12-25): eagle owl (hubro), Ural owl (slagugle), Tengmalm's owl (perleugle), long-eared owl (hornugle) and snowy owl (snøugle) join the five there were, each in its part of the country and
rare: the eagle owl on the coast's crags and, more rarely, on the steep sides of the big valleys, the Ural owl in eastern Hedmark only, the great grey owl in Hedmark first, the snowy owl on the northern fells. By day the night
owls sit still in a tree or on a rock; in the dusk and at night they fly. More of them in good vole years.

**Heard, not seen** (owner 2026-12-26): with the engine off on a night in May, June or July you may hear a corncrake (åkerrikse) rasp in a hay meadow in Rogaland or the lowlands of the east, a spotted crake (myrrikse) whip in
a wet bog, a water rail (vannrikse) squeal like a pig in the reeds, a grasshopper warbler (gresshoppesanger) reel for minutes on Jæren, a thrush nightingale (nattergal) round the Oslofjord, a sedge warbler (sivsanger) in the
willows by the water and a nightjar (nattravn) churr in open pine wood in the south-east. The rare ones are rare: at a random stop in Rogaland or the south-east some 5 nights in 100 have a corncrake within hearing. They are never drawn and do
not count in MY BIRDS. Where they sing is made up anew every night from the kind of ground, never from where real ones have been found.

**51 more, 150 species** (owner 2026-12-23: "make 50 more species", "Make it 150 species"): coast — razorbill (alke), shag (toppskarv), common scoter (svartand), fulmar (havhest), common tern
(makrellterne), lesser black-backed gull (sildemåke), Arctic skua (tyvjo), ringed plover (sandlo), rock pipit (skjærpiplerke), dunlin (myrsnipe), brent goose (ringgås), in winter little auk (alkekonge),
king eider (praktærfugl), glaucous gull (polarmåke), great northern diver (islom); lakes and brooks — teal (krikkand), great crested grebe (toppdykker), Slavonian grebe (horndykker), coot (sothøne),
moorhen (sivhøne), red-necked phalarope (svømmesnipe), grey wagtail (vintererle), greenshank (gluttsnipe), sand martin (sandsvale); fell and bog — rock ptarmigan (fjellrype), Lapland bunting (lappspurv),
short-eared owl (jordugle), snipe (enkeltbekkasin), whimbrel (småspove), reed bunting (sivspurv), yellow wagtail (gulerle), whinchat (buskskvett), great grey shrike (varsler); woods — hazel grouse (jerpe),
treecreeper (trekryper), nutcracker (nøttekråke), crested tit (toppmeis), long-tailed tit (stjertmeis), green woodpecker (grønnspett), blackcap (munk), spotted flycatcher (grå fluesnapper), and at dusk
woodcock (rugde) and tawny owl (kattugle); farms and gardens — skylark (sanglerke), rook (kornkråke), collared dove (tyrkerdue), tree sparrow (pilfink), goldfinch (stillits), linnet (tornirisk),
sparrowhawk (spurvehauk), peregrine (vandrefalk, coast). Again no more birds than before. Names: `World/Birds/BirdNames.cs`.

**Nature reserves** (owner 2026-12-21: "In nature reserves etc there should be more birds and wildlife"): Miljødirektoratet's
protected areas (Naturvernområder, in the wildlife bundle's `protected` layer) raise the wild birds by class — up to 5× the water
birds in wetlands, bird sanctuaries and seabird reserves, 3× the forest birds in forest reserves, 2–2.5× in national parks,
1.5× in landscape protection areas, 1.5–3× the eagles; town birds (crows, pigeons, sparrows, magpies, swallows) stay as they
are. In national parks the reindeer, bears and wolves are twice as common (1.3–1.5× in other reserves), and moose wander in
the wooded reserves (about one in 100 km at dusk in a national park), on top of the moose of the wildlife danger stretches.
The draw cap stays (160 birds, 70 at NEAR), nearest first. Without the layer (an older bundle) nothing changes.

**Names on entry** (owner 2026-12-21): once a second the car's place is looked up in three layers of the wildlife bundle file —
`places` (towns, villages, cities: OSM areas, else the nearest place node within 5 km city / 2 km town / 700 m village),
`districts` (city districts such as Oslo's bydeler, suburbs and quarters within 1 km) and `protected` — and each new entry is
shown on the status line for 4 s, town before district before reserve ("LILLEHAMMER", "GRÜNERLØKKA", "FOKSTUMYRA
NATURRESERVAT"). `EntryWatch` per layer: once per entry, a change counts after 100 m (no flicker on a border), no repeat on a
re-entry within 1 km. The names are in the bundle header (`names.<layer>`, `names.<layer>_piece`). Without the layers: no names.

The places come from the map: houses and their footprints (towns and cities), OSM landuse (fields, meadow), the forest map,
the ground's height and tree line, the sea; the time from the game clock: no birds in the dark, no songbirds or pigeons from
23 to 04 even under the midnight sun, fewer in twilight and heavy rain, no eagles in fog. In winter (November–March, longer in the north and
on the fell) the residents and the winter visitors are about, fewer small birds in the woods and more at the feeders in the gardens,
no gulls inland. Crows and gulls take off from the car at 25–35 m, pigeons and sparrows at 10–12 m, and land again further on;
a crow on the road may just hop off to the verge; geese, herons and cranes lift off at 60–90 m, grouse burst up at 10–30 m. The birds of a place are the same on every visit on the same day and for
every friend in a room; who takes off is each player's own. Ducks and swallows do not take off. NEAR detail range plans a smaller ring and draws fewer birds.
Debug: `&birds=0` leaves them out, `&birds=N` multiplies every rate by N (review shots). Rates and code: README-world.md,
"Birds".

## Off road, car health, damage and why the car is slow

Driving off the road costs **10 s per km** on a stage (counted per metre, onto the red penalty next to the clock;
`GameFlow.OffroadSecondsPerKm`). The surface label reads `OFF ROAD +10 s/km` while it counts, and the finish line names the
distance (`1.2 KM OFF ROAD +12 S`). Free drive is not charged. Rough ground also **wears the car**: 5 % suspension and 3 % body
per km at 50 km/h, from ×0.3 crawling to ×2.5 flat out (`CarDamage.WearOffroad`). Worn springs are softer; wear never
touches the engine, so it never retires the car on its own.

The health panel at the bottom right shows `CAR 87%` over a bar of what is left: green, amber under 70 %, red under 40 %.
Systems at 35 % damage or more are named under it (`ENGINE · RADIATOR · SUSPENSION`).

When something holds the car back, an orange line above the speed says what (`CarSim.SlowReason`):
`OFF ROAD - MAX 50 KM/H`, `ENGINE DAMAGED - POWER -30% - MAX 144 KM/H - OVERHEATING`, `RADIATOR LEAKING - ENGINE OVERHEATS`
(a holed radiator keeps hurting the engine, so the car gets slower and slower), `GRAVEL - MAX 120 KM/H` (near it),
`WATER - DRAG`, and while the road ahead is still loading a passing fault such as `ENGINE HOT - EASING OFF - MAX 70 KM/H`
(see "Log window": the stream governor; no damage, clears by itself). Each change of limit is logged as a `limit:` line with the speed and the damage per
system (F2).

### Damage you can see and feel

- **Engine:** past 5 % damage dark smoke rises from the bonnet, thicker the worse it is. From 25 % the engine **misfires**
  under throttle (about 1.8 cuts a second at 60 %, each 0.18 s at 15 % power, `CarSim.MisfireFrom` and the constants after it).
  Every misfire pops a dark puff and a flash from the exhaust, and the slow-reason line adds `- MISFIRING`.
- **Radiator:** a leak vents white steam from the bonnet and keeps cooking the engine, as before. The health panel names
  `RADIATOR LEAK` at any leak, since even a small one ends the engine over time.
- **Flat tyres:** a side hit at about 45 km/h bursts the front tyre on that side and one at about 65 km/h the rear too
  (`CarDamage.PunctureSideSeverity`). A frontal hit at about 55 km/h bursts the front tyre on the side that took it. Rocks off
  the road puncture a tyre about once every 4 km at 50 km/h, more often at speed (`CarDamage.PuncturesPerKm`, drawn from the
  car's seeded dice). A flat caps the car at **90 km/h** (two or more: 60 km/h) and drags. It costs 12 % sideways grip per flat
  and **pulls** the car towards the flat side. The wheel runs on the rim: it sinks 30 % of its radius, leans out and wobbles once a
  turn, the corner sits low, and on asphalt the rim throws sparks. The panel shows `FLAT TYRE` and the orange line
  `FLAT TYRE - MAX 90 KM/H - PULLS`. The service park (a new stage) fits new tyres.

### Roadside repair

Stopped on a stage (under 1 km/h, on the ground, not wrecked) with a flat tyre or a leaking radiator, a panel above the speed
offers **CHANGE WHEEL (T)** and **PATCH RADIATOR (F)** (gamepad X / Y; click or tap the buttons). Each can be used **once
per stage**; afterwards it shows greyed (`SPARE USED`, `RADIATOR PATCHED`). The panel goes away as soon as the car moves.
Each button carries a tools icon (a wrench crossed with a screwdriver, `UI/ToolsIcon.cs`, drawn as vectors with Painter2D in
the button's text colour, so it stays sharp on a phone; 2026-12-10, owner).

- **Change wheel:** fits the spare on one flat, the first in the order front-left, front-right, rear-left, rear-right (a
  front flat pulls the steering hardest). **+60 s** on the clock (`RoadsideRepair.WheelPenaltySeconds`).
- **Patch radiator:** the leak goes to 0, so the steam and the overheating stop; engine damage already done stays.
  **+90 s** (`RoadsideRepair.RadiatorPenaltySeconds`).

While a repair is done the car is held for a few real seconds (3 s wheel, 4 s radiator: `WheelHoldSeconds`,
`RadiatorHoldSeconds`) in an amber-edged box: the tools icon, what is fixed and its cost (`TYRE - FITTING THE SPARE WHEEL +60 S`,
`RADIATOR - PATCHING THE LEAK +90 S`, `RoadsideRepair.WorkText`) and a progress bar; the roadside time itself goes on as a penalty, so nobody waits a minute. The
stage clock keeps running during the hold. Free drive repairs without a penalty. A new stage, a restart (R) or the menu
gives the spare and the patch back (`GameFlow` resets `RoadsideRepair`). Each repair is logged as `repair:` lines (F2).
Keys 1 and 2 were not used: they pick the cameras.

The garage car prefabs have no smoke or spark emitters, so `CarDamageVisual` builds them at start with the exhaust's smoke
material. `PreviewShots -previewDamage` renders a car with all three kinds of damage.

## Speed-limit sign, RECOVER, TO ROAD and the welcome card

Three helpers after coastlinedrive.com (2026-12-10, plan `tasks/hud_coastline_20261210.md`; `GameController.Assist.cs`):

- **Speed-limit sign.** Bottom left, beside the speedometer: the posted limit where the car is, drawn as the Norwegian 362
  Fartsgrense disc (thin white rim, red ring, black number). It comes from the NVDB Fartsgrense (type 105) polylines of the
  coarse tile under the car, the data the speed cameras and the road markings already use (`SpeedLimitRule`): the polyline
  nearest the car within 12 m, the one running along the car's heading winning at a junction; asked 5× a second; a change
  shows after 0.5 s of the same answer; hidden after 1.5 s off the road or without an answer (private roads, data not in yet).
  More than 5 km/h over, the sign pulses gently (scale 1.12, every 0.6 s).
- **RECOVER** (`R`, the **RECOVER** button in the top row next to MENU / MAP / ?, on touch screens too; owner 2026-12-25): all
  damage repaired and the car back at the start, the clock at zero (`GameController.Recover`, `Restart`).
- **TO ROAD** (`Backspace`, gamepad View / Back, the **TO ROAD** button, which shows only while the car is stuck; called RECOVER
  until 2026-12-25): the damage is kept and the car goes back onto the nearest road, standing still in the middle of the right-hand lane (a one-lane road:
  its centre), with 2 s in which nothing damages it (`CarController.Shield`). On a stage the place is the stage line's nearest
  point, but never more than 30 m past the furthest point reached on the stage road (`Recovery.StageS`: cutting a hairpin
  and recovering is no shortcut), facing the stage's way; in free drive the nearest road within 150 m, facing the way the car
  last drove on a road. Racing only, not during a roadside repair, at most every 2 s. On a stage it
  costs **+5 s** on the clock (`Recovery.PenaltySeconds`, `GameFlow.OnRecover`); free drive is free. Off the road or in
  water and under 1.5 m/s for 4 s, the status line says `STUCK? BACK TO THE ROAD (BACKSPACE)` (VIEW on a gamepad, TAP TO ROAD on
  touch) and the button shows (`RecoverHint`). Logged as `recover:` lines. (The car sim keeps the car on its wheels, so
  there is no roof case.) The older automatic rescue stays: 2.5 s with the roof under water fishes the car out onto the
  last dry ground.
- **Welcome card.** At the first countdown in a browser (localStorage `rally.welcomed` unset) a card shows the goal and the
  controls for the player's input (`WelcomeCard.Pick`: a steering wheel, else a gamepad, else a touch screen, else the
  keyboard); the game is paused under it like under the help. DRIVE, any key or any gamepad button closes it (keys are
  ignored for its first 0.4 s, so the Enter that started the countdown does not close it). **WELCOME** in the help bar
  shows it again.

## Log window

The log starts minimised to the **LOG bar** at the bottom centre of the screen (owner 2026-12-12; while driving on a touch screen it sits above the dial, and above the thumb buttons in portrait; on the start screen it stays at the bottom edge). While driving it is hidden
as long as loading keeps up and comes back when loading falls behind for a second (road ahead not ready, car eased by the
stream governor, world under 90 %), going again 3 s after it has caught up (`LogBarRule`); on the start screen and while loading it always shows. Its
progress bar shows how much of the world is in. While loading it is one bar that never falls back: the first half is the
start area the route is chosen in (`LOADING 30% · start area`), the second half the **start buffer**: how far along the
route the ground and roads must be ready before START ENGINE (`LOADING 82% · road 1.8 km ahead`). The game works the buffer out from how fast this device and
connection loaded the start area (`Gameplay/StartBuffer`, `StreamRates`), so a fast machine with a warm cache starts
with a short buffer and a slow one waits longer. Once the start area is ready and nothing more is loading for 3 s (no tile
queued or loading, no request open, no data type waiting), the start goes with the road that is ready, even short of the buffer
(2026-12-19: on a phone with the NEAR detail range the route's far end is never loaded and the start waited out its 120 s timeout).
While driving it shows every tile the stream wants around the car and
the road ready ahead (`WORLD 85% · 2.4 km ready · terrain 37/41 · roads 30/37 · 3 queued`; `catching up` while the
stream gets more of the frame). The car is never stopped for loading (2026-12-19; before, a **LOADING AHEAD** hold froze it until the road ahead
was drawn). When the ready road ahead runs short, a soft top speed eases the car down to what the stream keeps up with
(`Gameplay/StreamGovernor`: the growth rate of the ready road over the last 45 s, at least the
stream rate the game's own model expects from this device's fetch and build times, plus the surplus spread over 15 s, never
more than stops the car within the ready road at 2.5 m/s², never under 35 km/h while there is ground to drive on (in a tunnel and on a bridge it stops before the gap); it lifts
as soon as the road ahead is ready). The HUD names a passing fault for it (`ENGINE HOT`, `OIL PRESSURE LOW`, `MISFIRE`,
`TURBO LIMP MODE`, `FUEL FILTER CLOGGED`, seeded by the stage, never the same twice in a row): no damage, no repair, and the
stage clock runs slower in proportion while the cap holds the car, so it costs no time. The log gives the real cause
(`stream: cap 70 km/h (ENGINE HOT on the HUD; the cause is loading, not the car) - road ready 420 m / 12 s …, pending: …`
and `stream: cap lifted after 6.0 s`), and the debug window (F10) shows `road ready ahead: N m / N s (wanted N m) ·
growing N km/h · cap … · capped N× N s, lowest N km/h, stops for loading N`. On DETAIL RANGE NEAR (phones; `&detail=near`) the start is
shorter (2026-12-21): it waits for 300 m of ready road instead of the full buffer, from the same start
point on the same route, and until the rest of the buffer is in the car is held to what the ready road allows, at least
60 km/h, shown plainly as `ROAD AHEAD LOADING - MAX 60 KM/H` (the clock slows with it; `stream: short start …` /
`stream: early cap lifted after N s`). On every device the 1 m terrain no longer holds the start: only the 1 m tiles within
150 m of the start pin load first, the route's others after the car is placed, fading in. The LOG bar also shows the warnings written since the window was last open in red. Click the bar or press **F2** to open the scrolling log (X or F2 minimises it): tile requests and
readiness, OSM road/feature counts, SR16 forest rasters, trees placed and cache hits and misses, every download with where it
came from (`net: github …` from the game's own site on GitHub Pages, i.e. the data bundle; `net: source …` from NVDB, Overpass,
Kartverket, MET, OSRM …), with filter chips (ALL, TILES, OVERLAYS, CACHE = local cache, GITHUB, SOURCES, WARN),
FOLLOW (stick to the newest line) and COPY (visible lines to the clipboard). The same lines go to the browser
console with a `[rally]` prefix. Source: `Runtime/UI/LogWindow.cs`, `Runtime/Core/RallyLog.cs`.
Lines starting with `collision:` say why the car stopped: every hit (tree with its trunk size, building), damage steps,
water under the car (and whether it was on the road), and any slow-down of more than 15 km/h in 0.2 s without brake or
handbrake, with the surface, water, ground and contact at that moment (`Runtime/Vehicle/CarDiagnostics.cs`).

### Load check

Once the start screen is up, the game checks that everything wanted around you loaded (`Gameplay/LoadCheck`). It
shows nothing when all of it is in; after 30 s with something still missing it opens, and it closes by itself as soon as
everything has arrived (no ALL LOADED window over the road while driving; owner, 2026-12-08). There is one line per data type, with the tiles that have it: terrain, OSM roads, OSM houses and water, NVDB road
surfaces, signs, street lights and traffic lights, forest. The last line is **Signs placed**: how many plates were drawn and
how many found no drawn road within 25 m. A line reads IN PROGRESS while its data is still on its way (being asked for, or the tile is waiting its turn to be built) and MISSING when it is stuck (the service is paused, named with its time left). **RETRY** asks every service again at once,
lifting the pauses (`OverlayFetch.RetryNow`; each type already retries by itself every 45-60 s). It also places the dropped
plates again on the roads drawn by now. **L** opens and closes the check at any time (opened with L it stays until closed). The result is logged as
`load check: …`.

Signs near a tile border used to go missing for good: a tile's plates are placed against the roads drawn at that moment, so a
plate by a road on a neighbouring tile that was not drawn yet was dropped. Now a tile whose roads are drawn makes its
neighbours with dropped plates place their signs again (`GameController.PlaceDroppedSignsAgain`).

## Time of day

The light is the real sun at the start point (NOAA sun position, Norwegian time with summer time): by default the real
time now, so an evening stage in December is driven in the dark and a June night in the north has the midnight sun. In
**SETTINGS** (TIME & WEATHER) the **TIME** row opens the date and time picker
(`Runtime/UI/TimePickerView.cs`, logic in `Runtime/Core/TimePicker.cs`, 2026-12-11): it sits at the bottom of the screen over a
light veil, and the scene above follows every pick live (the sun at once, the snow, leaves and lake ice ease in over a few
seconds; the game is paused meanwhile). Rows, top to bottom:
- a summary line, e.g. `15 FEBRUARY 2027 · 12:00 · WINTER · SUN 14° · SNOW` (sun height as seen; snow cover of the ground at
  the car / start point from `SnowCover.Ground`);
- quick picks **NOW** (the real clock), **DAWN**, **NOON**, **DUSK**, **NIGHT** (those moments of the picked day at the start
  point, found from the sun itself, so they also work in the polar night; on today's date the short link `&t=dusk`, on another
  date the moment as `&t=YYYY-MM-DDTHH:MM`); no MIDDAY button since 2026-12-12 (an old `&t=midday` link still opens noon on
  midsummer day);
- the season band: WINTER (December–February, blue, a snowflake), SPRING (March–May, green, a sprout), SUMMER (June–August,
  yellow, a sun), AUTUMN (September–November, orange, a leaf), three month cells each; one band of twelve on wide screens,
  two by two on narrow ones / phone portrait. A month cell picks the nearest such month (from February 2027, DECEMBER is
  December 2026, the same winter) and keeps the day (clamped: 31 → 28 in February) and the hour; LEFT / RIGHT step a month across
  the year's end;
- the day: a slider with − / + (− / + cross month ends);
- the 24-hour strip (Norwegian time): coloured by the sun's height on that date at the start point (night, twilight, golden,
  day), with the horizon, the sun's path, ticks at sunrise and sunset (centre at −0.833°, as MET Norway counts it) and the
  picked minute with the sun on its path; click or drag it (5-minute steps). The caption says `SUNRISE 09:18 · SUNSET 15:03`,
  `MIDNIGHT SUN` or `POLAR NIGHT` (a late-July sunset after midnight in the north says so);
- a field for a typed date and hour (`2026-12-24 15:00`, Enter), any year 1900–2100.

Keys: UP / DOWN pick a row, LEFT / RIGHT change it (month, day, 15 min on the strip, SHIFT or a shoulder button an hour), Enter
picks a quick pick or starts typing; gamepad d-pad, A, B; Esc, gamepad Start or the red X close it (back to SETTINGS when opened
there). The choice always wins, goes into the stage link as `&t=dusk` / `&t=2026-12-24T15:00` (the address bar follows within
a second), and the clock then runs in real time while you drive. The sun turns golden when low, the sky blue and then starry after sunset (the real stars of the Yale Bright Star Catalogue
where they stand at that hour and place, turning through the night, and the moon with its real phase, which lights the night
when it is bright; north of Trondheim, on dark, clear nights from September to March, there is a chance of the northern lights:
most nights around Tromsø and in Finnmark, about two in five at Bodø, rarely in northern Trøndelag, never at Trondheim or further
south — green curtains with the odd red top, low in the north or overhead in the far north, slowly folding, brighter in bursts
around 23:00, hidden by cloud; **NORTHERN LIGHTS** under WEATHER: AUTO, ON (every dark, clear night, everywhere) or OFF; saved in `rally.aurora`, link `&aurora=1|0`, 2026-12-24), a post exposure keeps the night dark but
readable, and by day the exposure adapts like an eye or a camera (2026-12-14): an overcast day or civil twilight is lifted up
to about 2.7 stops, a clear day not at all, the night rule unchanged, and the dipped headlights (always on, as Norwegian law asks) light the road about 100 m ahead once it is dark; when it
is properly dark the high beam (langlys) comes on by itself and lights the road about 200 m ahead, fading out beyond; it dips by itself for a car that comes (300 m) and behind one (200 m), as the others do for you (B turns it
off and back to automatic). Houses, trees, animals, signs and tunnel walls catch the light too. In winter the snow poles' reflective bands
shine back as bright points out to about 400 m on high beam (160 m dipped) in clear weather, less in fog, snow and rain. The street lights
(NVDB) switch on at dusk (the sun under about half a degree, or earlier under a dark overcast sky), one after another over
some 20 seconds like real photocells, glow warm white and throw pools of light on the road; by day their LED panels are
dull grey. Stars: Yale Bright Star Catalogue, 5th ed. (Hoffleit & Warren 1991, NASA HEASARC; public, credited); the moon
from Meeus' lunar theory. How it works:
[README-world.md, "Time of day and the light"](README-world.md#time-of-day-and-the-light-2026-12-09-plan_20261209_seasons_daylight_weather-phase-1).

## Weather

The sky's clouds, the light and the fog follow the weather (plan_20261209_seasons_daylight_weather phase 2, clouds only):

- **LIVE** (the default): MET Norway's forecast for the start point (Locationforecast 2.0 `complete`), interpolated to the
  scene's time, when that time is from 2 hours ago to 10 days ahead; otherwise (a chosen date further away, offline, MET
  failing) a typical dry sky for the season, greyer in winter. The settings row shows it: `LIVE · 7/8 CLOUD, -2 °C`.
- **CLEAR, FEW CLOUDS, PARTLY CLOUDY, OVERCAST, FOG, RAIN, SNOW**: a fixed sky (RAIN: moderate rain, 2.5 mm/h; SNOW: moderate snowfall, 1.2 mm/h as water, both under a closed deck). The choice always wins, is saved (localStorage
  `rally.weather`) and goes into the stage link as `&w=overcast` (`&w=live` for LIVE; a link's `w` wins over the saved choice for that visit, see Links).
- What it changes: low cloud is drawn as cumulus heaps or, when the deck closes, a flat grey stratus sheet; high cloud as
  cirrus wisps and a milky veil that dims the sun disc; under cloud the sun is weaker (overcast ×0.1), shadows softer
  (×0.15), ambient and fog greyer, the exposure a little lower (overcast dusk turns the headlight beams on earlier); forecast
  fog (and low cloud a little) thickens the fog up to ×3.25, and the tile horizon follows the fog. The clouds take the sun's
  colour at dawn and dusk and go dark at night; they drift with the forecast wind.
- **Wind** (2026-12-23, `tasks/plan_20261223_wind_and_trout.md`): **WIND** under WEATHER is AUTO, CALM (0.2 m/s), BREEZE (5) or STRONG (12); saved
  (`rally.wind`), in the link as `&wind=calm`, the host's in a room. AUTO is MET Norway's wind on a LIVE forecast; under a chosen sky, or outside the
  forecast, a wind from the place, height, hour, date and weather (`Core/WindModel`). It moves the water (mirror, cat's paws, ripples, whitecaps),
  leaves, branches, verges, flags, boats, rain, clouds and fog. The debug window (F10) shows it. How it works: README-world.md "Gust wind" and "Wind on the water".
- **Drifting snow** (2026-12-31, `tasks/plan_20261230_drifting_snow.md`): where snow lies and it blows (WIND: STRONG, or a windy day on AUTO), dry snow runs in threads
  along the wind over the land, the roads and the ice, with a low veil round the car (not on phones); not above +1 °C or in rain, little in woods and towns. `&drift=0` switches it off
  (comparison). Code: `Core/SnowDrift.cs`, `Gameplay/GameController.SnowDrift.cs`, `World/Shaders/SnowDrift.hlsl`, `Presentation/SnowVeilView.cs`. Tests: `SnowDriftTests`.
- **Rain, sleet and snow** (2026-12-15, `tasks/plan_20261215_precipitation.md`): when the forecast (or RAIN / SNOW) has
  precipitation it falls around the camera — thin streaks of rain that slant with the forecast wind and towards the car at
  speed, drifting flakes of snow, both for sleet. The kind comes from MET's `symbol_code` (rain, sleet, snow, showers, light /
  heavy, thunder), else from the temperature (≤ 0.5 °C snow, under 2 °C sleet); the density from the mm/h (heavy at ~10 mm/h of
  rain or ~3 mm/h of snow as water). The view shortens with it (fog up to +1.2× the clear air's density in a downpour, +4× in heavy
  snow; dry weather unchanged), the road gets wet in rain as before, and nothing falls in tunnels. No drops inside the cabin
  (they fade in from ~1 m). Phones and slow machines (QUALITY without full resolution) draw 40 % of the drops. The settings
  row shows it (`LIVE · 8/8 CLOUD, 4 °C, RAIN 1.2 MM/H`); `&precip=rain|sleet|snow[,mm/h]` in a link forces it (screenshots).
  Not yet: drops on the windscreen, rain on the roof. Code: `Core/Precipitation.cs`, `Presentation/PrecipitationView.cs`,
  `Presentation/Resources/Precip/Precip.shader`.
- **Low haze** (2026-12-14): the style's low height haze over fjords and valley floors follows the water in the air: light on a
  clear dry day (the far shore stays clear), full in humid, rainy, foggy or low-cloud weather.
- **Ground fog** (2026-12-11; since 2026-12-14 only on some nights, seeded by date and place, about one in three; patchier,
  within 1.5 km of the camera once the sun is up): when the weather allows, a little fog lies over lakes and rivers, bogs and open fields, and
  pools in valley bottoms — a few metres to a few tens of metres thick, in patches drifting slowly with the wind. Radiation
  fog needs calm air (under ~3 m/s), humid air and a clear or partly clear sky; it forms in the evening, is thickest around
  sunrise and burns off as the sun climbs, most often in late summer and autumn. Over open water it also comes as steam fog
  when the air is much colder than the water (autumn evenings, frost smoke in a cold winter). None in rain, wind, under a
  low overcast or in the midday sun. The debug window (F10) shows the amount and why; `&fog=1` (0..1, `on`/`off`) in a link
  forces it for screenshots. How it works: [README-world.md, "Ground fog"](README-world.md#ground-fog-over-lakes-bogs-and-valley-floors-2026-12-11-tasksground_fog_20261211md).
- **Sky and air** (2026-12-12): the sky is a physically based atmosphere (multiple scattering, ozone, the earth's shadow at
  dusk), and the same air lies in front of the land: far hills and Rondane fade blue into the horizon, warm towards a low sun;
  hazier in humid air, crisper in dry. Broken cloud throws shadows that drift over the ground with the forecast wind; in
  near-saturated, calm, cloudy weather mist bands cling to the mountain sides at the cloud base. A small warm-highlight /
  cool-shade grade follows the time of day. `&atmo=0` shows the old sky and fog, `&mist=1` forces the mist. How it works:
  [README-world.md, "Sky, air and grade"](README-world.md#sky-air-and-grade-2026-12-12-tasksplan_20261212_skymd).
- **Planes** (2026-12-14, `tasks/plan_20261214_planes.md`): generated airliners on the real routes between the big
  airports and the corridors abroad (1–2 in view by day over the south, fewer in the far north and at night, at most six
  drawn; the same sky for everyone in a room). Contrails only in cold air at cruise under an open sky (none when overcast
  or foggy): short, or long and spreading when the forecast has cirrus / humid air, drifting with the wind, warm at sunset,
  dark at night, when only the navigation lights and strobes show. Planes and trails hide behind terrain and the clouds.
  `&planes=0` hides them, `&planes=live` asks for live flight data but flies the generated ones (no open ADS-B service can
  be called from the browser: OpenSky's licence and CORS, adsb.lol / adsb.fi without CORS, airplanes.live needs a key).
  **Take-offs and landings** (2026-12-21, `tasks/plan_20261221_airport_traffic.md`): within 40 km of Gardermoen, Flesland,
  Værnes, Sola, Kjevik, Vigra, Bodø or Tromsø up to three planes land (3° approach, touchdown 400 m past the threshold, the
  roll) or take off (lined up, roll, 8 % climb, turn towards the destination) on the runway in use — into the wind from the
  forecast, else the airport's usual one; Gardermoen lands on 01R/19R and takes off from 01L/19L, at night landing 19R and
  taking off 01L. They join the en-route flights 60 km out; low ones are drawn at their true depth (hills and houses hide
  them), in the fog, with landing lights. Their times are estimated: the generated timetable (Kjevik about 30 and Vigra
  about 40 movements a day, the owner's choice of 2026-12-21: no real flight data). Fewer at lower QUALITY (3, 2 without dense vegetation, 1 without shadows).
  The debug window (F9/F10) lists the planes, the runways in use and each take-off / landing. Code: `Core/AirTraffic.cs`, `Core/AirportTraffic.cs`, `Presentation/AirTrafficView.cs`,
  `Presentation/Resources/Planes/Planes.shader`.
- **New Year fireworks** (2026-12-21, `tasks/plan_20261221_fireworks.md`): by the scene's Norwegian time. 29–30 December and
  1–2 January: sparse launches here and there, mostly in the dark evening; 31 December from 20:00 rising strongly to midnight,
  (23:00 ×15, 23:30 ×25), a five-minute climax 00:00–00:05 (150 times the sparse rate; within 1.5 km three times more again,
  launches weighted to the sky in front of the camera so several bursts are in view at once) plus the public shows of ten city centres (Oslo, Bergen,
  Trondheim, Stavanger, Tromsø, Kristiansand, Drammen, Fredrikstad, Bodø, Ålesund; 00:00–00:10, seen up to 15 km), tapering to
  01:00 and gone by 03:00. Past 1.5 km, and over 70 towns (SSB tettsteder, approximate centres) out to 25 km (12 km on NEAR),
  each burst is one procedural sprite on the sky with a faint pop, so whole towns glitter to the horizon. Launches come from the 128 m cells with houses within 2.5 km (NEAR: 1.2 km), as many as the cell has
  houses, off houses and water: none in forest, fjell or at sea. Rockets with sparkling tails burst as peony, chrysanthemum,
  willow or crackle; cakes fire 15–40 small shots; every burst leaves smoke on the wind and a flash, the nearest big one lights
  the scene faintly at night. By day only smoke and bangs; fog, rain and a low deck hide them. Bangs, crackles and thumps
  arrive at the speed of sound, a rumble under the climax (the car's sound mix, M mutes). The same sky for everyone in a room
  (hash of the second and the cell). Budget: one dynamic mesh, 16384 particles on desktop (a sixth for the distant sprites), 2048 on NEAR / phones, fewer stars in a burst the farther it is, 7 % fewer per
  QUALITY step (≥ 40 %); beyond that launches are thinned by hash, the far ones (past 500 m) first, since those are the ones hidden behind the nearest roofs. `&fireworks=0` hides them, `&fireworks=N` multiplies the rates,
  `&t=2026-12-31T23:59` shows the climax. Real rule for reference: private fireworks are legal only 31 Dec 18:00–02:00.
  Code: `Core/Fireworks.cs`, `Presentation/FireworksView.cs`, `Presentation/Resources/Fireworks/Fireworks.shader`,
  `Gameplay/GameController.Fireworks.cs`, the sounds in `Vehicle/CarAudio.cs`.

- **Ships and fishing boats** (2026-12-21, `tasks/plan_20261221_ships.md`): generated traffic on the fjords and the sea.
  Cargo ships, tankers and trawlers sail tracks walked through open water on the far terrain's heights (sea = below 0.5 m,
  250 m clear of land, seeded where there is 350 m; along the fjords, straight on the open sea) out to 30 km, sinking over the horizon with the earth's
  curvature; sjarker (small fishing boats) work near the coast within 8 km, in coast cells within 2 km of the shore (seen from
  the coast roads), mostly by day, none in a gale, three times as many round Lofoten / Vesterålen in the skrei season
  (January–April); small leisure motorboats come out by day from May to September, also within 2 km of the shore. A generic
  **coastal express** (white with a dark hull, no line's name or colours; `World/Ships/CoastalExpress.cs`) sails the real
  Bergen–Kirkenes route calling at 34 ports on an estimated daily timetable: north from Bergen 20:30, in Kirkenes day 6 09:00,
  south from Kirkenes 12:30, back in Bergen day 11 14:30 (Oslo time) — 11 ships one day apart, lit windows at night. The route
  (`CoastalRoute.g.cs`) is baked by `bake/bake_coastal_route.py` (least-cost sea path over the bundle's far heights, kept
  off the shore). Navigation and deck lights at night, wakes. Budget 32 drawn (16 on NEAR detail; the express is kept
  before nearer small boats); QUALITY's dense-vegetation step halves the far ones, shadows only within 1.5 km. The same
  sea for everyone in a room (hashes of cell, hour and day on the scene clock). No live AIS (BarentsWatch needs a secret)
  and no fairway data yet (P2). `&ships=0` hides them, `&ships=review` puts one of every kind side by side on the
  nearest open water (review shots); the debug window lists them with distance and compass point. Code: `World/Ships/ShipTraffic.cs`
  (rules), `ShipMesh.cs`, `ShipLayer.cs`, `Gameplay/GameController.Ships.cs`, `World/Resources/Ships/VesselGlow.shader` +
  `VesselGlow.mat`.
- The request: one plain GET per start area and hour (latitude and longitude rounded to 2 decimals, about 1 km; no headers
  of ours, nothing about the player), kept in the GeoCache (kind `weather`); after a failure MET is left alone for a minute.
  Credit: Weather: MET Norway (CC BY 4.0). Code: `Core/Weather.cs`, `CloudLook` in `Core/SceneLook.cs`,
  `Geo/Weather/MetForecast.cs`, `Gameplay/GameController.Weather.cs`, `Presentation/SkyAndTime.cs`, `World/Shaders/Sky.shader`.

## Settings, winter roads and tyres

**SETTINGS** (start screen SETTINGS or its car panel, the help screen's SETTINGS button, `O`, gamepad Start) gathers the one-off settings in one
menu, in sections: **CAR & TYRES** (car, tyres, gearbox, sliding 0–3), **TIME & WEATHER** (TIME and the date field, WEATHER, and what
the road is like at that date and place), **DISPLAY** (camera, SPEEDOMETER, debug window, QUALITY below), **SOUND**, **CONTROLS** (STEERING on phones, JUMP, learn the steering
wheel's pedals; a short keys list). Every row is a button: click it, or pick it with ↑ ↓ (W / S, d-pad) and change it
with ← → / Enter / Space (d-pad, A); `O`, `Esc`, gamepad B, the red X in the upper right corner (always in view, also on a phone) or a click outside the panel close it. It pauses the game like the help. The keys that
did these before (G, M, C, 1–3, P, F10) still work, and the choices are saved where they always were
(localStorage `rally.gearbox`, `rally.sliding`, `rally.muted`, `rally.car`, now also `rally.tyres`, `rally.weather` and `rally.wind`); the car and the tyres
change on the start screen only (open SETTINGS there). Each function has one place (owner 2026-12-12): car, tyres, TIME
and the cache are SETTINGS rows only; the start screen shows the chosen car, CHOOSE ROUTE and START ENGINE, with SETTINGS,
SHARE, ? HELP and a one-line summary of the settings under them.

**SPEEDOMETER** (DISPLAY, 2026-12-12, `tasks/plan_20261212_speedo.md`; localStorage `rally.speedo`, not in links — a device
preference like QUALITY and SOUND): **DIAL** (the default) is a round instrument bottom left (`UI/SpeedDialView`, Painter2D,
no textures): white ticks and numbers on a dark face with a chrome bezel, the scale to the next 20 km/h above the car's top
speed with 5 % to spare (`Core/SpeedDial.ScaleMax`: the rally car 0–240, the fastest car 0–280), numbers every 20 km/h (every
40 past 240 and on the small touch dial), a red needle eased toward the speed (no jumps), the engine speed as an inner amber
arc (red over 92 % of the redline), km/h and the gear inside; the 362 speed-limit sign stands to its right. On touch screens the dial (120 px) is centred at the bottom — between the thumb buttons in landscape, just above
them in portrait — and the status lines move above it. **DIGITAL** is the earlier row: the number, the gear and the rev bar. Three
quick taps on either open the debug window on a phone.

**STEERING** (CONTROLS, owner 2026-12-13, `tasks/plan_20261213_tilt_steering.md`; localStorage `rally.steer`, `&steer=` read
only — a device preference): shown only on a touch screen whose motion sensor has answered (or that asks for motion access,
iPhone). **TILT** is the default on phones and tablets (owner 2026-12-24: "let tilt be default on mobile"), **BUTTONS**, the ◀ ▶ arrows, elsewhere; a saved choice wins. TILT steers by tilting the phone like a steering wheel, in portrait
and in either landscape (the screen's rotation is taken into account): the roll of the screen's horizontal axis, 2° deadzone,
full lock at 25°, smoothed over ~33 ms (`Core/TiltSteer`). The way the phone is held at GO is straight ahead; a tap on the
speedometer (dial or digits) centres it again. The thumb buttons become two big circles, **BRAKE** at the left edge with
**DRIFT** beside it and **GAS** at the right edge; the dial stays in the free middle. On an iPhone the next tap after TILT is
chosen (or the first tap on the page, e.g. START ENGINE) asks for motion access; a tap Safari does not count (the end of a drag) is asked again. Refused, or no
sensor reading at all within 3 s: the buttons, until a reading comes, said in the LOG (`steering: TILT off, back to BUTTONS - …`). The debug window shows a `tilt`
line (sensor state, beta / gamma, screen angle, roll, neutral, steer). Android browsers send the sensor only on https (the
published game), not over a plain-http LAN copy.

**WHEEL FORCE** and **CONNECT WHEEL FORCE** (CONTROLS, owner 2026-12-13, `tasks/plan_20261213_wheel_force.md`; localStorage
`rally.wheelforce` — a device preference): force feedback and recentring for a Logitech G923 for PlayStation/PC (046d:c266 /
c267) in Chrome or Edge on a computer (WebHID; the Gamepad API has no force feedback). Shown where WebHID exists or a wheel has
been seen (elsewhere the note says which browser it needs). **CONNECT WHEEL FORCE** opens the browser's device list once — pick
the G923; if no list opens, click once more. The next visit opens the granted wheel by itself. A wheel in its PlayStation mode is
switched to its PC mode first and comes back as a new device: press **CONNECT WHEEL FORCE AGAIN** and pick it once more (the
pedals may need P once). **WHEEL FORCE: OFF / LIGHT / NORMAL** (default) **/ STRONG**: the wheel's centring spring is light when
parked and firm from ~90 km/h; in a bend the front tyres pull the wheel back towards straight, more as they work harder, and the
wheel goes light when they slide (less pull on gravel, little on ice); gravel and off road shake it a little, asphalt not; walls,
landings and kerbs knock it. Stopped, on the start screen, in the countdown and after a reset it is held gently straight. At most
25 / 40 / 60 % of the wheel's force. Paused (Help, SETTINGS), another tab or closing the page stop every force and leave a moderate
spring on; OFF sends nothing (the spring off too). If the wheel pushes the wrong way, open the game once with `&wheelflip=1`
(stored; `&wheelflip=0` undoes it). The browser console shows `wheel force:` lines.

**QUALITY** (DISPLAY, 2026-12-10, `tasks/adaptive_quality_20261210.md`; localStorage `rally.quality`): **AUTO** (the default on
every device, phones too) starts with every feature on and, while you drive, turns one off at a time when the game is slow;
**HIGH** (all on), **MEDIUM** (the first seven off, through SMAA) and **LOW** (all off) are fixed. The order (the owner's, 2026-12-21),
the least visible for the most frame time first, measured with `&qsweep` (at 2560×1440 on a GTX 1060, `tasks/adaptive_quality_20261210.md`): ambient
occlusion (SSAO, 12–29 ms) → far shadows (80 m and 2 cascades instead of 200 m and 4, 6–12 ms by day; boats lose their shadows
and stop at 600 m) → full traffic (half the TRAFFIC cap, bodies to 120 m and the LOD2 box beyond) → water reflection
(the shores mirrored in the water: nothing on a road view, ~11 ms on a water-filled one) → snow detail (2026-12-12: the snow's
glints, soft blue light and the meltwater puddles; plain-lit snow instead, the same white patches; 1.5–2.2 ms on a snowy view in a
headless Chrome before the full-cover early-out, within noise after it; nothing without snow; `_RallySnowLite`) → full birds (half
the bird groups, the same half by seed, and half the drawn cap) → SMAA (FXAA instead, 1–2 ms; phones have FXAA from the start, 9 MB less) →
dense vegetation (the full tree budget, forest floor, grass sward, plants bending from the car, 1–2 ms) → far traffic (no traffic drawn
beyond 300 m, the spawn ring within 600 m; AI opponents down to one physics slot, `QualityLadder.OpponentPhysicsSlots`, read once
the opponents are merged) → resolution 85 % → 70 % (6–8
ms each) → shadows (6–12 ms by day). Slow means the median frame of 6 s of driving
over 36 ms (under ~28 fps; a vsync-locked 30 fps is fine); only driving counts (not loading, the start screen, the countdown,
pauses, the first 15 s of a stage while its world finishes loading, the 3 s after a RECOVER, a teleport
or a step, or a hidden tab), and the median ignores streaming
hitches. After a step it waits 3 s and measures 6 s again before the next. It turns one feature back on only after a minute
of driving with 90 % of frames under 22 ms, once per stage, and never again in that session if the game got slow within 2
minutes of it. Each step is logged (`quality: ambient occlusion off (median 41 ms, avg 43 ms, p90 52 ms over 6 s; AUTO step
1/12)`) and shown on the status line; the debug window (F10) shows the level and what is off. AUTO starts all on at every
visit (nothing is remembered); in the editor it never steps. `&quality=auto|high|medium|low` sets it for one visit; `&bench`
pins HIGH unless the link says otherwise; `&qsweep` stands at the start for 60 s and then logs the frame time of
every step (`quality sweep: step N median … ms`), 10 s each, twice.

**Winter roads** (plan_20261209_seasons_daylight_weather §3.1; the road's grip, and since 2026-12-10 the winter look below): from the
scene date and where the car is (latitude, height, and the bioclimatic section: O2/O3 is the oceanic coast) the road is
BARE, PACKED SNOW or ICE (`Core/WinterRoads.cs`, a climate guess, no weather yet): mid-January inland is packed snow,
the oceanic coast and the season's ends are icy, summer is bare everywhere. It is worked out once a second from the
car's position (a mountain pass can be white above a bare valley) and shown on the HUD next to the surface tag
(`PACKED SNOW · WINTER TYRES`, `ICE · SUMMER TYRES - SLIPPERY`). When the start is wintry the start screen shows a notice
under the car (`WINTER ROAD AT THE START: PACKED SNOW · SUMMER TYRES - SLIPPERY · CHANGE IN SETTINGS`, amber while they
are summer tyres); a click on it opens SETTINGS on the TYRES row.

**Tyres**: SUMMER (the default), WINTER (friction, piggfrie) or STUDDED (piggdekk); in the link as `&tyres=winter` /
`&tyres=studded` (a link's tyres win over the saved choice, like `&t=`). On a winter road the tyres scale the asphalt
grip (asphalt and gravel alike under snow), the brakes and the looseness (`Vehicle/TyreGrip.cs`):

| Road | Tyres | Grip × | Brakes × | Looseness + | 80→0 km/h (Porsche 911) |
|---|---|---|---|---|---|
| bare | summer / winter | 1 | 1 | 0 | 11.3 m |
| bare (dry asphalt) | studded | 0.97 | 0.92 | 0 | 12.3 m |
| packed snow | studded | 0.66 | 0.40 | 0.15 | 24.4 m |
| packed snow | winter | 0.62 | 0.36 | 0.15 | 26.5 m |
| packed snow | summer | 0.36 | 0.15 | 0.45 | ~58 m |
| ice | studded | 0.60 | 0.165 | 0.25 | ~55 m |
| ice | winter | 0.50 | 0.095 | 0.30 | ~81 m |
| ice | summer | 0.24 | 0.016 | 0.55 | ~179 m |

Real stopping distances from 80 km/h (v²/2μg, braking only): dry ~31 m (μ 0.8), packed snow ~84 m on winter tyres (μ 0.3)
and ~170 m on summer tyres (μ 0.15), ice ~140 m studded (μ 0.18), ~195 m friction (μ 0.13), ~360 m summer (μ 0.07). The
game's brakes are arcade-strong on a dry road (21 m/s²), so its distances are shorter, but the ratios to dry are close
(snow on winter tyres 2.3× dry, real 2.7×; summer tyres on snow 2.0× winter tyres, real ~2×; summer tyres on ice 9.8× dry, real ~12×); ice is a little kinder than real. The studs' season is
shown as a note, never a block: 1 November to the first Sunday after Easter Monday, in Nordland, Troms and Finnmark
(taken as north of 65° N) 16 October to 30 April (Statens vegvesen). Off the road nothing changes yet (deep snow: phase 3).
The debug window (F10) shows the road, the tyres and the last full stop on the brakes from 30 km/h or more
(`last stop 62-0 km/h in 41.0 m (PACKED SNOW, SUMMER tyres)`, also logged as `brakes: …`), to compare in the browser.
Tests: `Tests/EditMode/Core/WinterRoadsTests.cs`, `Tests/EditMode/Vehicle/TyreTests.cs`.

**Frozen lakes** (2026-12-11, `tasks/plan_20261211_lake_ice.md`): in winter the lakes carry ice you can drive on. Before, every
lake was water (wading, then the car sank and was fished out). When (`Core/LakeIce.cs`, the same kind of climate guess as the
winter road; the forecast's air temperature is not used): ice from 13 December to 10 April at 59° N and sea level inland,
each end 3 days further out per degree north and 4.5 days per 100 m up, 59 / 45 days shorter on the oceanic coast
(O2/O3), never before 13 September or after 29 June: small lakes round Oslo early December to mid-April, mountain lakes at 1000 m
late October to late May, inner Finnmark early November to mid-May. The first 26 days the ice is bare, then the season's snow settles on it
until day 46 (`LakeIce.SnowShare`, 2026-12-23), for the eye and the tyres alike; the west coast a few weeks in February. Never the sea, the
fjords, rivers, flowing-water areas (river/stream/canal/rapids) or lakes at 1 m or lower (brackish). For one date the rule is
"lake level ≥ a height", worked out once a second with the snow (`GameController.LakeIce.cs`) and logged as
`lake ice: lakes from 450 m up frozen (…)`. A frozen lake is solid 0.15 m under the drawn water level (`Water.IceDrop`, so the
shore meets it without a step), dry, and its surface is `Surface.Ice` or, where the season's ground snow is ≥ 0.5 at the lake's
height, `Surface.SnowyIce` (`TileWorld.SetLakeIce`). It is smooth (no rough-ground speed limit, drag or wear) but still off the
stage's road, so the off-road penalty counts. The HUD tag and the debug window say `LAKE ICE` / `SNOW ON LAKE ICE`. Grip ×
asphalt, brakes × 21 m/s², looseness + (`TyreGrip.ForLakeIce`, on `SurfaceModel.LakeIce`: rolling 0.1, little scrub,
`CarSim.IceScrub`), measured on the Porsche 911 (sliding normal):

| Lake ice | Tyres | Grip × | Brakes × | Looseness + | 80→0 km/h | Top speed | 0→50 km/h |
|---|---|---|---|---|---|---|---|
| bare | studded | 0.42 | 0.105 | 0.20 | 90 m | 218 km/h | 5.7 s |
| bare | winter | 0.30 | 0.062 | 0.55 | 135 m | 208 km/h | 8.1 s |
| bare | summer | 0.06 | 0.015 | 0.75 | 320 m | 64 km/h | 67 s |
| snow on it | studded | 0.50 | 0.137 | 0.20 | 69 m | 218 km/h | 4.9 s |
| snow on it | winter | 0.42 | 0.091 | 0.45 | 95 m | 218 km/h | 6.0 s |
| snow on it | summer | 0.12 | 0.027 | 0.65 | 199 m | 96 km/h | 32 s |

The brakes follow real friction on bare lake ice (studded μ ~0.28 → ~95 m, friction ~0.17 → ~150 m, summer ~0.07 → ~300+ m),
and an icy road (owner 2026-12-11) stops about halfway between bare asphalt and lake ice for each tyre (the ICE rows above). On an icy road the HUD hint says the lake surface while the car is on lake ice. Studs hold their line (slip angle under 3° on
a gentle bend at 80 km/h, sliding normal), winter tyres slide a lot (7°, 22° on medium), summer tyres spin their wheels and
hardly turn the car; each SLIDING level slides more than the one below. On snow over the ice the rear wheels throw powder
(`CarPowder.LakeSnowDepth` 0.3); no mud, dust or tyre smoke on ice; the gravel noise is pitched up to a hiss on bare ice and a
crunch on snow. The water shader draws frozen lakes as snow with blue-grey wind-swept streaks of bare ice (all bare without
snow), no waves, foam or reflection march. Tests: `Core/LakeIceTests.cs`, `World/LakeIceWorldTests.cs`,
`Vehicle/LakeIceTyreTests.cs`.

**Winter look** (2026-12-10, `Core/SnowCover.cs`, tasks/winter_look_20261210.md): the same climate window covers the ground
with snow, takes the plants off the verges and the leaves off the birches. Ground cover uses the road's window with a higher
cap (145 instead of 115 days, so high ground stays white longer than its road; the ground is never less white than the road);
the cover rises from 0 to 1 over the ±15-day edge, so the season's ends are patchy. Birches (birch, mountain birch, the
shrubs above the tree line) are bare from 40 days before the snow in autumn to 15 days after it in spring, and the verge
plants are brown and half gone over the same time. Examples: Lillehammer (200 m) white from late November to late April,
birches bare ~22 Oct - 16 May; Bergen in mid-January patchy (cover 0.56); Sognefjellet (1400 m) white in mid-May, patchy in
mid-June, bare in July (the permanent snow fields above the snow line stay). The shaders get the window as one global
(`_SnowSeason`, `World/Shaders/SnowSeason.hlsl`) and work it out per pixel from the height: terrain (snow layer over the others,
not on faces steeper than ~45°, verge earth and far flower drifts fade; straw-brown grass while dormant; past the trees' 900 m draw
distance forest land keeps a dark crown tone so far forested hills do not read as open snowfields), verge plants
(collapsed under snow, per plant), trees (deciduous foliage thinned to a purple-brown twig haze; season snow on the upper faces
of every tree). Roads stay asphalt. It follows TIME in SETTINGS without a reload (eased over ~3 s). Not drawn yet: snow on
roofs, snow banks, frozen lakes, falling snow. Tests: `Tests/EditMode/Core/SnowCoverTests.cs`.

## Learner mode (2026-12-13)

Owner: "Add a learner mode where car is forced to stay on roads" (plan `tasks/plan_20261213_learner_mode.md`). Since 2026-12-15 it
is switched with an **L plate** button: a red bold L on a white square with a red border while on, a gray L and gray border while
off, labelled LEARNER. It sits on the driving HUD (the start screen's button went on 2026-12-22, owner),
under the clock (`learnerBadge`; under the MENU / MAP / ? row on a narrow screen, 34 px on touch screens), so it can be switched at
any moment, also while driving (no key). **On for a new player** (nothing in localStorage `rally.learner`); a saved choice and
`&learner=1|0` win (the link for that visit; SHARE and the address bar carry the current state, see Links). The first-drive welcome
card says when it is on. Switching mid-run is safe: off, the car's guide disarms at once and damage and penalties count again; on,
the guide arms once the car stands on a road. A run with LEARNER on at any moment (switched on at the start, during the countdown,
while driving, or on the start screen and carried on) is a learner run in the top 10 (`GameFlow.LearnerRun`); switching it off
again does not clear it. `GameController.Learner.cs` wires it; the guide is `Core/LearnerGuide`, `GameController.Learner.cs` wires it; the guide is `Core/LearnerGuide`,
run by `Vehicle/CarController` around `CarSim.Step` (static `LearnerInput` / `LearnerKerb`, so the tests run the same steps).

- **Where the car may go**: every road, street, track, car park, bridge and tunnel a car may use, not only the stage line; not
  fields, forest, water, lake ice, paths and cycleways, railway beds, pedestrian streets and squares, busways
  (`TileWorld.CarMayDrive`: the car's own ground queries in `SurfaceAt`'s order, the tunnel or deck at the car's height; the road
  classes through `IDrivableRoads` on `RoadGraph`, polygons by `JunctionPatch.NoCars`). Where the coarse tile's ground and roads are
  not shown yet the answer is unknown and nothing is pushed there (streaming).
- **Soft guide**: the leading wheels (rear ones when reversing) are followed ~0.9 s ahead (4-30 m) along the arc the player's own
  steering asks for. If a wheel would leave the drivable surface, the steering is pulled toward the side that stays on, at most half
  of full lock, more the sooner the edge comes (a turn into a side road is not fought: that arc stays on). Over a dead end that no steering
  clears (the bent arcs, straight on, full lock either way) the car brakes gently from ~22 km/h (forwards only). In the last ~0.35 s before a wheel reaches the edge, the speed toward it is taken away and a car
  pointing into the edge is turned along it (60°/s, down to 8°); a wheel that would still cross stops at the edge and the car slides
  on along it. Only speed is ever taken away: no bounce, no launch. Under 1.5 m/s there is no pull, the kerb still holds.
- **The roadside never takes the speed** (2026-12-26): while the road goes on ahead (`LearnerGuide.Road`, wired to `GameController.LearnerRoad`: followed 24 m on in steps of 6 m, at the road's own height, streets for
  cars only) its edge, a railing, a wall or a house beside it turns the car along the road at the speed it had (`LearnerGuide.GoesOn`, `CarController.LearnerWall`); posts and signs are passed through. Only a real end
  of the road brakes. Into a roundabout or a T the car goes on round at 40 km/h.
- **LEARNER slows the car before sharp bends** (2026-12-27, owner: "Yes slow cars in learner"), T-junctions and roundabouts, as late as is safe, with full gas again straight after; straights and gentle bends are
  left alone. `Core/LearnerBends` holds the road's middle line ahead (the route's own on a route, else read along the road, `GameController.Learner.cs` `ReadRoadAhead`, ten times a second, at most 150 m) and gives
  the most speed for it to `CarState.Governor`: 0.9 of the tyres' grip, all of it when the driver steers; 6 m/s² of braking. With the steering let go the pull follows that line round a bend, not the edge.
  Other cars of the traffic count too (`TrafficCapAhead`, `LearnerBends.Behind`): behind one ahead in its lane, right of the middle of a two-way road when one comes (always, with `LearnerBends.OwnLane`: on since 2026-12-30), slow for one that comes where two have no room.
- **LEARNER stops at red lights** (2027-01-02, owner), also while somebody steers: `World/Signals/LearnerLights` asks the signal plants within 220 m for the stop line the road ahead crosses; the cap goes to `CarState.Governor` as at a closed level
  crossing. Red, red+amber, and amber where 6 m/s² will do. A new press of the gas at the light (`CarController.Pedal`, not HOLD's gas) drives on; a junction passed is done with for 60 m or 30 s.
- **Off the road at walking pace** (2026-12-26, owner: "for turning car around etc"): under `LearnerGuide.TurnSpeed` (5 km/h), or under 10 km/h and more than 37° across the road or past its end, no pull, cushion or kerb;
  a wheel that leaves sets `LearnerGuide.Out`: at most 5 km/h until all four wheels are on a road. `MayLeave` (`GameController.LearnerMayLeave`) keeps the wheels out of water over 0.3 m, off drops over 2.5 m and out of a
  closed lane. A car half on the road that wants to drive on along it is moved in. Against a wall at that pace the car is led along the road only after 1.5 s.
- **Arming**: once a wheel stands on known drivable ground and none on blocked ground. Every placement (start, `&at=`, R, RECOVER, a
  new stage) disarms it, so a car started in a field or on a footpath is left alone until it reaches a road (TO ROAD puts it on the
  nearest road).
- **Gentler car**: SLIDING 0 and the automatic box while on (Q/E do not switch to manual; SETTINGS notes the override; the saved
  `rally.sliding` / `rally.gearbox` stay); no damage from walls, houses, animals or rough ground (`CarController.Unhurt`).
- **No time penalties**: `GameFlow.Learner` gates every penalty (red light, off road, animals, RECOVER, roadside repairs); the
  events are still counted, the clock runs, a speed camera still flashes and fines; the status messages leave out `+N s`.
- Friends rooms: only the local car is guided; ghosts are not. The debug window has a `learner` line (armed, pull, brake, clear
  ahead, kerb holds); `&learnerlog` logs `learnerlog:` lines four times a second while racing (offset from the road's centre line
  against its edge, surface, wheels on a car surface, pull, holds), learner on or off.
- Tests: `Core/LearnerGuideTests`, `Vehicle/LearnerCarTests` (the guide with `CarSim`: wheel held hard over at 50 / 90 km/h, 60 / 30
  fps, both sides; letting go; a side road; a dead end; a bend; reversing), `Gameplay/LearnerFlowTests`, `Gameplay/LearnerToggleTests`
  (the run mark on every switch, the default, links, the welcome line, the plates' `off` class), `StartScreenTests`.

## The finish: a smooth stop and the time card (2026-12-22)

Over the line `GameFlow.Finish` and `ContinueFree` run as before; `GameController.FinishCard.cs` then has the input (`CarController.Override`):
`Vehicle/FinishStop` brakes gently to a stand (about 4 m/s² on dry asphalt, longer on snow, 14 s at most), LEARNER mode's guide keeps the car
on the road, the player's steering still counts. Then `UI/FinishCardView` shows the time card, laid out at 460 px and scaled as a whole to the
screen. `Core/StageRecord` takes a split about every 2 km (the stage in equal parts, clock with penalties; none under 3 km, 100 at most), the top speed and the
metres driven. The gaps are to the best run on the route's list before this one; the splits are saved with each entry (`sp`, older versions
skip it). In a race the last row is the place in the race. A retirement has no card; an endless race has no list, so no gaps.

## Route top 10, merged between friends (2026-12-15)

`tasks/plan_20261213_route_top10.md`. A route stage with a fixed start and finish (START / FINISH, a MY ROUTES row, a National
Tourist Route; ⇄ the other way is another route) keeps the ten best drivers on this device; endless and free drive have none.
- Each driver once (their best run), by a random player id made once per device (localStorage `rally.playerId`), shown under
  **SETTINGS > NAME** (`rally.name`, at most 16 characters, by default the room callsign; also the name in rooms). Every car counts;
  the car and the date stand next to the time. TO ROAD is allowed (it costs time); a retirement or a run left by MENU does not count.
- **Learner runs** (LEARNER on at any moment of the run): only your own best learner run per route is kept, beside the ten; it takes
  no place, never replaces your normal best, is never sent to friends, and shows (a red **L** on a white square, unnumbered, placed by
  time) only while it is faster than your normal entry or you have none.
- **Finish screen**: the route's list with your row highlighted and NEW BEST · #3 OF 10 (or NEW LEARNER BEST). **SETTINGS > TOP 10
  LISTS**: every route with a list, newest driven first (record, holder, your place); a click opens it, BACK returns; Esc, X or a click
  outside closes. **CLEAR TOP 10 LISTS** (press twice).
- Saved in localStorage `rally.top10` = `{v:1, routes:{key:{name, last, entries[], learner}}}`; key `r1:` + a hash of profile and the
  two ends (5 decimals). Over 200 routes, the ones driven longest ago go. A newer version's save is left untouched.
- **Rooms**: on join, after a finish and after a route change each player sends `{t:'top10', key, name, entries}` (normal runs only, at
  most ten); the host passes it to the others; everyone merges (best per player, top 10) and saves. Entries out of bounds (time ≤ 0,
  faster than 400 km/h over the route, name over 16 characters or not printable) are dropped. Old clients ignore the message.
- Code: `Core/TopTen`, `Net/TopTenCodec`, `Session.SendTopTen` / `TopTenReceived`, `Gameplay/GameController.TopTen`; tests `Core/TopTenTests`.

## MY BIRDS: the birds clicked (2026-12-25)

**SETTINGS > BIRDWATCHING** (`birding`, localStorage `rally.birding`, owner 2026-12-26) turns the songs, the names on a click and this list off; the birds are drawn all the same.

Owner: "Add a checklist of birds seen and clicked which is stored locally. List should be editable, contain places where species was seen etc."

- **A click or tap on a bird** that shows its name (`GameController.AnimalNames.cs`) records a sighting (`GameController.BirdBook.cs`, `BirdBook.See`): the species (a female, a white
  ptarmigan or a diver in summer dress is its species), the sex where the dress tells it, the place, the bird's position, the game's date and hour, the real date, the car. The label's second
  line says `NEW, 24 of 156` (the total comes from the groups in the code), `sighting no. 3` or `counted 2 times here today`, and MY BIRDS: a click on the label opens the species. The same species within 1 km on the same day of
  the game is counted on the sighting it has. Mammals, whales and trout only show their names.
- **The place in words** (`BirdBook.PlaceText`): the protected area, the village, town or city district within 2 km and the town round it ("Grünerløkka, Oslo"), farther off "near Dombås"
  (up to 30 km), else the coordinates. Names from the wildlife bundle's areas and `Resources/PlaceNames.txt`; nothing is asked of a server.
- **The popup** (`Hud.uxml` birdOverlay, `UI/BirdListView`): SETTINGS > MY BIRDS. The species in the six groups of the owner's review figures, with tick, number of sightings, first date
  (real) and last place; ALL / SEEN / NOT SEEN; the search finds Norwegian and English names and places. A click on a species: its sightings, newest first, with PLACE (at most 60
  characters) and NOTE (200) to type in and DELETE. The tick box ticks a species by hand (a sighting without a place until one is typed) or unticks it (asks when that deletes
  more than a bare tick). DELETE ALL asks YES / NO. Enter keeps what is typed, Esc takes it back. Esc goes from the species to the list to the game; red X or a click outside close. Rows are 40 px high on a phone.
- **SHOW ON MAP** opens the route screen on the place with a named pin (`rallyMap.open({bird})`). **DRIVE THERE** starts free drive on the nearest road (`?drive=`), as for the sights; not
  offered in a friends' room, where it would move everybody there. Ticks by hand have no position, so neither.
- **Stored** in localStorage `rally.birds` only: `{"v":1,"s":[{"b":"Waxwing","n":"Dombås","p":[62.075,9.125],"g":"2026-06-10 14:00","d":"2026-12-25","x":"mf","c":"Porsche 911","k":2,"t":"note"}]}`,
  about 150 characters a sighting. At most 1,000: then the oldest sighting of the species with the most goes, but never a species' first, and those with a note last. A species is stored by its name in `BirdSpecies`, never its number, so a list lives through new species (a new one must
  be put into a group of `BirdBook.Groups`; the test names it if not). A record with a species
  this version does not know is kept as it is; a broken field is left out; a text that cannot be read at all is put aside as `rally.birds.unread` and a new list begun; a newer format is
  shown and not written over. When the browser refuses to store (full, or switched off) the popup says so and the list lasts for the visit. CLEAR CACHE does not touch it. Two tabs: the list is read
  again before each click when the other tab has changed it.
- Nothing is sent: no room message, no link, and the log names the species without the place. SHOW ON MAP loads OpenStreetMap's map images of the place, as the route screen always does.
- Tests `Gameplay/BirdBookTests`, `World/AnimalPickTests`.

## Friends' routes: MY ROUTES shared in a room (2026-12-15)

`tasks/plan_20261215_route_sync.md`. In a room each player sends `{t:'routes', id, from, routes:[{name, profile, a, b, km}]}` (their
MY ROUTES: names and the two picked ends only, at most 50) on every join and when the list's names or routes change; the host passes it
on. CHOOSE ROUTE shows **FRIENDS' ROUTES** under MY ROUTES ("from Kari · 210 km") with ⇄, **DRIVE** (OSRM between the ends) and
**KEEP** (saved into MY ROUTES, its world downloaded). Each route once (route key either way); one already in MY ROUTES is hidden. A
friend's resend replaces their list; nothing is stored (memory only, cleared with a new room). Bounds: name ≤ 60, sender ≤ 16, profile
driving/cycling/foot, both ends in Norway's box, ≤ 3000 km, ≤ 8 friends. Old clients ignore the message. Code: `Net/RouteShare`
(`SharedRoute`, `FriendRoutes`), `Session.SendRoutes` / `RoutesReceived`, `Gameplay/GameController.RouteShare`, `rallyMap.setFriends`;
tests `Net/RouteShareTests`.

## Help screen

`H`, `F1`, the **? HELP** button on the start screen or the **?** button next to MENU / MAP open an overlay
(`Hud.uxml` `helpOverlay`, `HudController.HelpVisible`) with the goal, the keyboard / gamepad / touch controls,
the game keys, what the HUD shows, the stage types and the data credits. It pauses the game (time scale 0, sound
paused) and gives everything back when closed with `H`, `F1`, `Esc` or CLOSE; with a friends room open it only
overlays. **WELCOME** in its top bar shows the first-drive welcome card again. Keep it in step with the controls table below.

**WHAT'S NEW** ends the Help: the five newest Unity sections of `CHANGES.md`, one dated line each (the section title without
"Unity:", at most 120 characters, cut with "..." (the UI font has no "…"), dashes as "-"; data, bake and
docs-only sections left out). `Rally.UI.WhatsNew` parses, `Editor/WhatsNewAsset`
writes the generated `Runtime/UI/Resources/WhatsNew.txt` (not in git) before every web build and when the editor loads, so a
release shows the change log it was built with. The section heading `## YYYY-MM-DD[ (…)] — Unity: title` is what counts: keep
titles player-facing.


## Debug window

F10 or F3 (phones: three quick taps on the speed; SETTINGS → DISPLAY) opens it on the right, under the pace-note box; with the
position map (K) open it stands to the map's left, or under it when there is no room, and it scrolls when it is taller than
the space. Refreshed four times a second, in groups: UTC and Oslo time and the build (`window.rallyBuild`, the git commit with
`+` for uncommitted changes and the build time, written into `index.html` by `BuildWeb`); fps and frame time; **car**
(position, speed, gear, sliding, surface, damage, car, winter road, tyres, last brake stop) and the **nearest road** within
60 m (name and ref, OSM highway class and way id, drawn width, OSM limit and the posted sign, distance to the centre line,
bridge / tunnel); **time and weather** (the scene's time and day phase, sun height and azimuth, snow cover and birch season at
the car, the WEATHER setting with the forecast's cloud, temperature, wind and precipitation); **view and machine** (camera
mode and wheel zoom, screen and render scale, QUALITY, WebGPU or WebGL 2 and the GPU, a short browser name, tiles and the wasm
heap); **stage** (kind, name, the share link); the **last three warnings** of the log.

The text can be selected with the mouse (the refresh waits while a selection is up), but the reliable way is **COPY** (or
F9): it puts the whole snapshot on the clipboard, headed by a UTC stamp, `page` (the address as it is now, with its stage,
time and weather) and `here` (a `?drive=` link to where the car is, with the page's other settings: time, weather, car, tyres …), so a pasted bug report
opens at the same spot. In the browser it uses `navigator.clipboard`, else a hidden textarea and `execCommand('copy')`
(`dom.jslib` RallyClipboardWrite); in the editor `GUIUtility.systemCopyBuffer`. Text: `Gameplay/GameController.Debug.cs`,
`Gameplay/DebugReport.cs` (tests `DebugReportTests`).

## Controls (same as the JS game)

| Key | Action |
|---|---|
| `W` / `↑` | Throttle |
| `S` / `↓` | Brake / reverse |
| `A` `D` / `←` `→` | Steer |
| `Space` | Jump, with SETTINGS > CONTROLS > **JUMP: ON** (off by default, 2026-12-26; localStorage `rally.jump`, not in links; also for gamepad A and a wheel's triangle) |
| `Shift` | Handbrake (drift) |
| `X` | Hold the present speed (from 20 km/h), as a car's cruise control; with the gas down, the speed when the gas is let up; again, gas, brake or handbrake ends it, and a hit; where the game slows the car (LEARNER before a bend, a red light, loading) it is taken up again. Gamepad: press the left stick. Touch: tap **GAS** twice; tap, press on and let go holds the speed at the release. The speedometer shows `HOLD 80` in green (`Vehicle/SpeedHold`, 2026-12-24) |
| `Q` / `E` | Gear down / up (switches the gearbox to manual) |
| `P` | Learn the steering wheel's pedals again (GAS, then BRAKE, when the status line asks) |
| `O` | SETTINGS (gamepad Start): car and tyres, gearbox, sliding, time, camera, debug window, quality (AUTO: all on, one feature off at a time while driving is slow; HIGH, MEDIUM, LOW fixed), sound, pedals |

NATIONAL TOURIST ROUTES, SIGHTS and BIRD SITES on the CHOOSE ROUTE screen: see "Tourist routes and sights" below.
| `U` / `V` | Time of day (NOW, DAWN, NOON, DUSK, NIGHT) / weather (LIVE, CLEAR, FEW CLOUDS, PARTLY CLOUDY, OVERCAST, FOG, RAIN, SNOW): the next one, `Shift` back; while driving also the **TIME** and **WEATHER** buttons in the top row, which open a bar of chips (red X or `Esc` closes it; the game keeps running); TIME also shows SETTINGS → TIME's season band, a month moving the date to the nearest such month with the time of day kept (2026-12-20). The same choices as SETTINGS: remembered, in the link, the host's in a friends room (2026-12-19, `GameController.QuickSky.cs`) |
| `G` | Automatic / manual gearbox |
| `R` | RECOVER (also the button): all damage repaired, back at the start, the clock at zero (after a route's finish, where the drive carries on as free drive, the route again) |
| `N` | Scout a new endless stage from where the car is |
| `1` / `2` / `3`, `C` | Camera: above / chase / driver's seat, `C` cycles |
| Left mouse button, drag | Look around (the chase and overhead cameras swing around the car, the seat turns the head); from above, dragging up tilts the view all the way down to the horizon; eases back on release |
| Mouse wheel | Zoom the chase and overhead cameras in (up) and out (0.55×–4× the distance, one step per notch, eased); a wheel over a menu scrolls it |
| `M` | Mute |
| `Y` | TEAM (owner 2026-12-17): while driving a compact list of the room in the upper left (paint, name, health bar, gap or finish time); the game keeps running and the car keeps every driving key. On the start screen it opens the TEAM popup. Gamepad d-pad up; on a phone the **TEAM 3** chip in the top row. |
| `L` | Load check: what of the world did not load, with RETRY (see "Load check" under Log window). |
| `K` | Position map: a small OpenStreetMap window (upper right, under the pace-note box) with an arrow for the car, the stage line, and the map following the car. Drag it to look around (FOLLOW CAR or 10 s brings it back), ✕ or K closes it. Web build only (`window.rallyMini` in the template). |
| `Shift+K` | The 3D terrain map ([3d_terrain](https://pcmoan70.github.io/3d_terrain/)) in a new tab at the car's position and the game's day of the year (`lat`, `lon`, `day`; radius 1000 m, Esri base map, 3-D objects on, contours off, the owner's camera). The page opens it inside the key press so it is not blocked as a pop-up (`dom.jslib` RallySetTerrainMapUrl, `GameController.TerrainMap`). Web build only. |
| `H` / `F1` | Help screen (controls, HUD, stage types, data credits); pauses the game unless a friends room is open |
| `F10` / `F3` | Debug window (phone: three quick taps on the speed); see "Debug window" below |
| `F9` | Copy the debug snapshot to the clipboard (also the window's **COPY** button), open or not; the status line says DEBUG INFO COPIED |
| `T` / `F` | Roadside repair when stopped: spare wheel / radiator patch, once each per stage (gamepad X / Y; see "Roadside repair") |
| `Backspace` | TO ROAD: back onto the nearest road, standing in the right-hand lane facing the way to go; +5 s on a stage (gamepad View / Back, the **TO ROAD** button while stuck; see "Speed-limit sign, RECOVER, TO ROAD and the welcome card") |
| `F8` (debug window open) | Testing aid: bursts the front-left tyre and holes the radiator |
| `F2` | Log window (open / minimise to the LOG bar) |
| `Esc` | Close the help screen or CHOOSE ROUTE, or back to the start screen (also the **MENU** button); while driving it pauses there and START ENGINE carries on |
| `Enter` | Start the engine |
| L plate LEARNER (driving HUD, click / tap) | red L: on, gray L: off — the car is kept on the roads, slides less, shifts by itself, takes no damage and gets no time penalties (see "Learner mode") |

The start screen is one centred column (title, the chosen car with the winter tyre notice under it when the start is wintry,
CHOOSE ROUTE, START ENGINE with the status line under it, one row of the L plate LEARNER, SETTINGS, TEAM, SHARE and ? HELP with a summary line, then the
credits); it scrolls when it does not fit,
and the driving HUD is hidden under it. The UI panel scales with the screen matched half by width and half by height
(`RallyPanel`, `match` 0.5), so a phone in portrait is not shrunk to a 1280-wide layout; below 900 panel units the HUD
buttons move under the clock and the car panel gets smaller (`.narrow`). The loading splash shows no credits line (owner
2026-12-12); the start screen carries the credits.

The touch controls (BRAKE, GAS, DRIFT and the steering circles) show only on touch screens: a phone or tablet, or any device once a finger touches the page (`BrowserDom.TouchUi`, `(pointer: coarse)`); desktops never get them, a narrow window included. With SETTINGS > STEERING: TILT (phones with a motion sensor) the phone is tilted to steer and the buttons are a big BRAKE circle on the left (DRIFT beside it) and a big GAS circle on the right; see "Settings, winter roads and tyres".

Mouse and touch: **MENU** (top row) goes back to the start screen; **CHOOSE ROUTE** on the start screen (and the **MAP**
button while driving) opens the route screen in the web build: one screen with the Leaflet map and its place search,
three lists right of the map (under it below 760 px), one at a time under its tab (2026-12-24): MY ROUTES (with FRIENDS' ROUTES), NATIONAL TOURIST ROUTES and SIGHTS (the tab says how many the list has), with one SEARCH box that looks in the tab in view and says when another tab has matches. The last tab is remembered (`rally.routeTab`); a first visit opens on MY ROUTES when there are some, else on the tourist routes. Every route has its name, which way it goes ("A → B"), its length, **⇄** and **DRIVE**, and a click on a row draws that route on the map with arrows the way DRIVE goes and a yellow start and red finish dot; the start screen no longer lists routes
itself. Opened while driving (a stage or free drive running, or paused on the start screen mid-drive) the map centres on the
car: a small magenta car seen from above, turned the way it faces, with a white edge; in a friends room the friends' cars are
smaller icons in their paint. They follow twice a second while the screen is open (`GameController.MapCars.cs` →
`BrowserDom.MapSetCars` → `rallyMap.setCars`); **◎** under the zoom buttons centres the map on the car again. The icons are
not clickable (a click there sets a pin as anywhere else). It is the car's in-game position, never the device's GPS, and it
goes only to the map: not into the address bar, a link or storage. Outside the web build (the editor) the screen does not exist. Type a town or place name in the START or FINISH box (Kartverket's place-name register; towns
and villages first, shown as "Hovden — tettsted, Bykle"; ↑ ↓ Enter Esc) or click the map (start, then finish);
pins snap to the nearest road of the chosen profile within 1 km (the map places no pins itself; yours stay between visits),
with both set a "Name this route" field keeps the route in MY ROUTES under the typed name (SAVE ROUTE, Enter, or GENERATE ROUTE),
GENERATE ROUTE and FREE DRIVE HERE (from the S pin; without one it asks for a START) load the stage and update the address bar so it can be shared.
**⇄** between the START and FINISH boxes swaps them (pins and place names; a drawn stage line between them turns round),
so GENERATE drives the route the other way. Arrowheads along the drawn stage line and the selected route point the
way it is driven (one every ~90 screen pixels, re-placed on zoom and pan). The start screen also has
SETTINGS (car, tyres, gearbox, sliding 0–3, time, the local cache …, saved in the browser). **MY ROUTES** (the first tab of the CHOOSE
ROUTE screen): a route made from START and FINISH place names is kept when it is generated, a pin route with
SAVE ROUTE, and since 2026-12-20 every other route stage once it is built (map pins, a National Tourist Route, a shared link:
under its tourist route name or its two ends; owner: "Make sure routes etc are cached on local device when built"), its 3D world
downloaded and kept; each row has ⇄ (drive it from its finish to its start: the row's "A → B" turns round; the
saved line is driven backwards, offline too), DRIVE, RENAME (≤ 60 characters, in the row) and DELETE (YES / NO in the row); a green ✓ before the name marks a route that is fully in the local cache (drives offline; 2026-12-11); a click on the row draws its saved line
(`{ev:'route', action:'line', id}` → `BrowserDom.MapRouteLine` → `rallyMap.setRouteLine`; a dashed straight line between its
ends until it comes, or when the cache lost it); it shows how much of
the route's 3D world is downloaded ("cached 100 %, 38 MB · fine 412/412 · coarse 38/38"). The list is localStorage
`rally.routes`; the line and every tile along it are pinned in the cache, so a downloaded route drives offline. A tile
counts as downloaded when all its data is in: DTM, roads, houses and water, forest, NVDB surfaces, signs, street lights,
traffic lights and speed cameras. The tiles still missing are saved with the route (`missing`). A partial route asks for
only those again, at start, every 10 minutes and on the load check's RETRY, and only their uncached data goes to the network. On phones and
narrow screens ◀ ▶ BRAKE GAS DRIFT buttons appear. Gamepad: triggers throttle/brake, left stick steers,
B handbrake, A jump, shoulders gears. Steering wheel (Logitech G923 and alike, `Vehicle/WheelInput.cs`, read in the
browser by `Plugins/WebGL/pad.jslib` / `BrowserPad` because the Input System does not map it as a Gamepad): the wheel
steers, the pedals are learnt on first use (the status line asks for GAS, then BRAKE; `P` again), paddles shift, cross
handbrake, triangle jump; what was learnt is shared with the JS game (localStorage `rally.wheel.<id>`). The Xbox G923
is a standard pad and goes through the Gamepad path. In the editor only standard pads work. Off-road routing on the map is not in the Unity build yet.

**Tourist routes and sights** (2026-12-24). Both lists are files of the page, loaded when the game has started, so the tabs show at once and need no map data or other server:

- `tourist/routes.json` (18 routes: name, length, map line, stages with their ends' names), `tourist/<route>-<stage>.txt` (one driving line each way, polyline6, 2 to 52 kB, fetched only for
  the route chosen) and `Resources/TouristRoutes.txt` (ids, names and ends for C#: `Gameplay/TouristStages.cs`) are made by `bake/make_tourist_routes.py` from NVDB 777 and OSRM. The
  driving lines follow the tourist road itself (96 to 100 % of each; the router's own way took the E6 past Helgelandskysten, the E39 past Jæren and the tunnel under Aurlandsfjellet). A route
  with ferries has a stage between each two quays, chosen in its row; side roads of 5 km and more are stages too. `StageLine` finds a tourist stage by the ends in the link, so share links,
  rooms and TOP 10 need nothing new; when its file does not come, the route server is asked as for any other route.
- `sights.json` is written by hand, one line a sight: `look` says whether it has a 3D look of its own, `see` and `r` where the stamp is given, `start` where DRIVE THERE puts the car.
  `bake/check_sights.py` checks every start (in its lane: other cars drive) and the road to the sight; `--look ID,ID` marks sights that got their 3D look. Stamps: `Gameplay/SightStamps.cs`, localStorage `rally.sights` (`{"v":1,"s":{"bryggen":{"d":"2026-12-24","c":"Porsche 911"}}}`).
- `birdsites.json` (2026-12-25) is the same for the 25 BIRD SITES, with the best and the quiet months and four to six kinds of birds to look for in place of `look`; checked by
  `bake/check_sights.py --birds`, stamps in localStorage `rally.birdsites`. The selection is ours: no official ranking was found; all have a public road, bridge or tunnel, none needs a ferry.
  A second button, IN MAY and so on (`go`), drives there on the 15th of a best month (`&t=`). The row also counts the species of MY BIRDS clicked within 1.5 km. The birds there: "Bird watching sites" under Birds.
