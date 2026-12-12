# Share links: one set of URL params, a current address bar and SHARE (2026-12-11)

Owner: "Use URL params to share routes, settings, game state etc."

## Param set (ShareLinks.cs is the one source)
| key | values | written by the game |
|---|---|---|
| `route=osrm:A;B;PROFILE` / `route=demo:A;B` / `drive=LAT,LON` / `seed=HEX;LAT,LON` | the stage (as before; ⇄ = ends swapped) | always |
| `at=LAT,LON,HDG` | car position, heading ° from true north (optional HDG) | SHARE only |
| `car=` | garage id (porsche, volvo240 …) | always |
| `tyres=` | summer, winter, studded | always |
| `t=` | dawn, noon, midday, dusk, night, YYYY-MM-DDTHH:MM (Oslo); NOW = no key | when not NOW |
| `w=` | live, clear, few, partly, overcast, fog | always |
| `cam=` | overhead, chase, seat | when not chase |
| `gear=` | auto, manual | always |
| `slide=` | 0-3 | always |
| `quality=` | auto, high, medium, low | read only (device preference) |
| `sound=` | on, off | read only (device preference) |

Stored settings (car, tyres, weather, gearbox, sliding) are written explicitly so a friend with other saved settings
lands in the same state; settings nobody stores (time, camera) are omitted at their default.

## Precedence
Link params apply for the visit and override localStorage without writing it; a change in SETTINGS is the player's
own act and is saved as before. Unknown values are ignored and logged (`link: ignored …`); unknown keys (debug flags)
are kept in the address bar untouched.

## Items
- [x] ShareLinks: State, ParseState (with problems), Compose, Address (compose + kept extras), Without, at format/parse, heading ↔ grid yaw
- [x] GameController: apply car/gear/slide/cam/sound from the link (not saved); `at` → start area + car pose (free, osrm, demo; endless ignores it)
- [x] Address bar: compose once a second, replaceState only on change, no `at`; drop the scattered UrlReplace calls
- [x] SHARE button (start screen / MENU) → clipboard (existing RallyClipboardWrite) → status line
- [x] Tests: round trip of every param, bad values, compat with old links
- [x] Docs: unity/README Links, Help, ARCHITECTURE, CHANGES
- [x] Browser: a link with car/tyres/time/weather/at; SHARE → clipboard → fresh profile lands in the same state

## Review
- EditMode: 905 tests, 903 passed; the 2 failures are FarTileTests (the far-horizon agent's untracked work in progress). All 7
  ShareStateTests and the 2 older ShareLinksTests pass.
- Browser (dev build, isolated headless Chrome, Pages layout): a link with route + at + car/tyres/t/w/cam/gear/slide applied all of
  them (`link: car volvo240, manual gearbox, sliding 2, camera seat, car at 61.15262,10.41619 heading 6°`, `link: the car starts at
  … 6.0 km into the stage`, 14.00 km left of 20.07); localStorage only had `rally.welcomed` (nothing saved); the address bar
  dropped `at` and kept the rest. SHARE on the MENU: clipboard read back over CDP = the full link with `at`; LINK COPIED on the
  status line. That link in a fresh profile gave the same log lines and view; after driving ~50 m, SHARE gave the new spot.
- Open: a host who resumed with `at=` and then opens a room sends only the stage (guests start on the line); the debug window's
  "here" link (GameController.Debug.cs, another agent) could use `ShareLinks.Compose(link, ShareState(true))`.
