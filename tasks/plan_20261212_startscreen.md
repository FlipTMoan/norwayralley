# Simpler start screen, car choice in SETTINGS — 2026-12-12

Owner 2026-12-12: "Simplify the start screen, move the car selection into setting and only display the selected car on
startscreen. Avoid duplicate functionalities".

## Inventory (before)

### Start screen (Hud.uxml `startScreen`, shown in the Loading and Intro phases)
| Control | What it does | Also reachable from |
|---|---|---|
| GRAND TOUR / NORWAY logo | title | loading splash (index.html) |
| `carCards` (8 cards: picture, name, stats) + `carHint` | pick the car (click/tap) | SETTINGS > CAR row (LEFT/RIGHT/click); LEFT / RIGHT keys and gamepad d-pad on the start screen; `&car=` link |
| CHOOSE ROUTE (`mapBtn`) | the route screen (index.html map overlay) | HUD MAP button while driving |
| START ENGINE (`startButton`) | start / carry on | Enter; gamepad A (welcome) |
| `startInfo` | status line under START ENGINE | (the HUD status line while driving) |
| `tyrePrompt` + TYRES button (winter start only) | step the tyres | SETTINGS > TYRES row |
| SETTINGS (`settingsBtn`) | the settings menu | O, gamepad Start, Help's SETTINGS button |
| TIME (`timePickBtn`) | the date/time picker | SETTINGS > TIME row (same picker) |
| SHARE (`shareBtn`) | copy the share link | (only here) |
| ? HELP (`helpBtn`) | the help | H / F1, HUD ? button |
| `settingsSummary` | one line: car, tyres, gearbox, sliding, time, weather, quality, sound | (SETTINGS rows) |
| `startControls` key line (desktop) | WASD … ESC … H | Help, welcome card, desktop `helpLine` while driving, SETTINGS keys note |
| DRIVE WITH FRIENDS: HOST A ROOM / code / JOIN / `roomStatus` | rooms | (only here) |
| footer `cacheInfo` + CLEAR (`cacheClear`, clear all, press twice) | cache size + clear | SETTINGS > LOCAL CACHE: CLEAR CACHE KEEP MY ROUTES / CLEAR ALL CACHE (the note shows the same size line) |
| credits line | data licences | (must stay) |

### Driving HUD
MENU (Esc → start screen), MAP (CHOOSE ROUTE), ? (help), RECOVER (Backspace), repair buttons (T/F), LOG bar (F2), touch ◀ ▶ BRAKE GAS DRIFT.
### MENU / Esc
Back to the start screen (paused drive); on the start screen Esc closes the map/help only.
### Help bar
WELCOME (first-drive card), SETTINGS, CLOSE.
### SETTINGS (O, gamepad Start)
CAR, TYRES, GEARBOX, SLIDING, TIME (opens the picker), WEATHER, CAMERA, SPEEDOMETER (other agent, 2026-12-12), DEBUG WINDOW,
QUALITY, SOUND, STEERING WHEEL, CLEAR CACHE KEEP MY ROUTES, CLEAR ALL CACHE.
### CHOOSE ROUTE (index.html)
START/FINISH search, ⇄, map, ROUTE BY, name, FREE DRIVE HERE, SAVE ROUTE, GENERATE ROUTE, route list (MY ROUTES + tourist
routes with ⇄ / DRIVE), ✕. No overlap with the start screen except being opened from it (and from MAP).

## Decisions
- Car: the cards go; the start screen shows one car panel (`carShown`: picture, name, stats, "CHANGE IN SETTINGS (O)").
  Clicking/tapping it opens SETTINGS on the CAR row. SETTINGS > CAR gets a thumbnail + stats in its row (same `rally.car`,
  `ChooseCar`, link `car=` unchanged). LEFT / RIGHT and the d-pad no longer change the car on the start screen (SETTINGS has them).
- Tyres: the TYRES button on the start screen goes; the winter notice stays (it is information the start needs) as a
  clickable line under the car panel that opens SETTINGS on the TYRES row (amber while summer tyres).
- TIME button goes (SETTINGS > TIME opens the same picker); the summary line still says the chosen time.
- Footer cache line + CLEAR go (SETTINGS > LOCAL CACHE has the size line and both clears).
- Start-screen key line goes (Help, welcome card and the driving help line have it).
- Summary line kept without the car (shown in the panel).
- Kept: CHOOSE ROUTE, START ENGINE, status, SETTINGS · SHARE · ? HELP, friends, credits.

## Tasks
- [x] Inventory
- [x] Hud.uxml: car panel, tyre line, remove cards/hint/TIME/key line/cache row; cacheInfo removed; SETTINGS CAR row thumbnail
- [x] Hud.uss: car panel and thumbnail rules, drop card rules
- [x] HudController: SetCarShown, OpenSettingsAt(row), tyre line click; remove SetCars/SelectCar/CarClicked/timePickBtn/cacheClear/SetCacheInfo/startControls
- [x] GameController: ShowCar instead of cards, drop LEFT/RIGHT/d-pad car keys, cache error path, Share.cs SelectCar
- [x] PlayMode GarageSceneTests: card count assertion → panel
- [x] EditMode StartScreenTests (UXML: main actions + credits on the start screen, no SETTINGS row duplicated there, unique names)
- [x] Clone build, shots 1600×900, 1280×720, 390×844, 844×390 (touch); keyboard O / arrows / Esc; START ENGINE while loading
- [x] Docs: Help text, README.md, unity/README.md, CHANGES.md, ARCHITECTURE.md if it lists the chooser

## Review
- Clone build (ss1212/proj, synced from the shared tree 12:17 UTC): 0 "missing script", 0 "error CS". EditMode 1065: 1061 passed,
  4 failed outside this change (TyreContactTests 1.5 cm wheel gap; LandcoverSplat birch groups, TreeCrownTests ×2 —
  the trees agent's files in progress); the 3 new StartScreenTests pass (and fail on the old UXML: carCards on the start screen).
- Browser (Lillehammer, 2027-01-15 12:00, packed snow): 1600×900, 1280×720, 390×844 and 844×390 (touch) all fit; the start
  column no longer needs to scroll at 1600×900 (before: friends cut off at the bottom). Car panel click → SETTINGS with CAR
  picked; → steps to 911 Carrera 3.2 (log `car: 911 Carrera 3.2`, panel and thumbnail follow); Esc closes SETTINGS; tyre
  notice click → SETTINGS with TYRES picked; Esc twice back on the start screen; touch tap on the panel opens SETTINGS (narrow
  rows stack, thumbnail under the CAR button). ← / → on the start screen no longer change the car (no `car:` log line).
  Enter at 8 s while loading: "START ENGINE while loading", countdown once ready, driving.
- Not rebuilt after the last tweak: the tyre notice's max-width 520 → 720 px (it wrapped "CHANGE IN SETTINGS" at 1600×900).
- No frame-time or heap effect expected (fewer UI elements; nothing per frame); not measured.
- Shots: scratchpad/ss1212/shots/{before,after}_{1600_start,1600_settings,1280_start,portrait_start,landscape_start}.png,
  after_interactions.jpg, after_tap_tap.png.

