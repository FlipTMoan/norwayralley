# Plan: a local top 10 per defined route, merged between friends (2026-12-13)

Owner (2026-12-13): "On defined routes user keeps a local top 10 list of best runs. When users join playing w each other
users lists are merged and top 10 are preserved on all users local storage."

Owner answers (2026-12-13):
1. **One entry per driver**: a better run replaces your own entry; at most ten different drivers per route.
2. **Learner runs marked L** (owner, 2026-12-15, replaces "normal runs only"): learner-mode runs are listed on the same
   list, marked with a red "L" on a white square. Only the player's own learner runs, and only their single best
   one per route; learner runs are never sent to or taken from friends. A learner run never replaces a normal best.
   Rule as built (2026-12-15): the learner best is kept beside the list (`TopTenRoute.Learner`), takes none of the ten places, and
   its L row shows, placed by time and without a number, only while it is faster than the player's own normal entry (or they have
   none on the list). So each driver shows once, except that a faster learner run of your own shows as an extra L row. Every car counts on the same list; the car is shown next to
   the time.
3. **Editable NAME**: SETTINGS > NAME (≤ 16 characters), defaulting to the room callsign; used in rooms and on the lists.
4. **Where**: on the **finish screen** (the route's top 10, your new place highlighted), and a **SETTINGS choice that shows
   all the top-10 lists** (every route with a list, each opening its top 10).

Status: built 2026-12-15 (review at the end).

Skills: build-roadtrip-collectibles (one owner of the saved set, atomic award, versioned save), design-driving-hud,
author-real-road-stages (what a "defined route" is), test-driving-game, keep-game-changelog.

## 1. What a "defined route" is, and its key

A route with a fixed start and finish, the same for everyone who drives it:
- a route stage from START / FINISH (place names or pins): key from the OSRM request, i.e. the two snapped end points
  rounded to ~10 m, the profile, and the direction (⇄ reversed is a different route);
- a National Tourist Route: its id and direction;
- a MY ROUTES row: the same key as the route it was made from, so a saved route and the same link agree.

Not listed: endless (N / `?seed=`) and free drive (`?drive=`), which have no finish.

Key: `r1:` + a short stable hash of `profile|lat,lon→lat,lon` (5 decimals), or `ntr:<id>:<dir>`. A display name is kept
beside it ("Lillehammer → Gjøvik", the tourist route's name). One pure function, `Core/RouteKey`, with tests: the same
route from a link, from CHOOSE ROUTE and from MY ROUTES gives the same key; a reversed route gives a different one.

## 2. Entry and list

`Core/TopTen.cs`, pure, with EditMode tests:
- Entry: `name`, `player id`, `time ms` (the stage clock including penalties, as the finish shows it), `car`, `tyres`,
  `date`, `game version`.
- `player id`: a random id made once per device (localStorage `rally.playerId`), so a renamed player keeps one entry and two
  players with the same name stay two.
- `Add(list, entry)`: keep the best run per player id, sort by time, then date, keep 10. A slower run of the same player
  changes nothing.
- `Merge(a, b)`: the union by player id with each player's best, then top 10. It is commutative and idempotent (tests).
- Version field `v: 1`; an unknown future version is kept untouched and never shrunk.

Storage: localStorage `rally.top10` = `{ v, routes: { key: { name, entries[] } } }`. ~50 routes × 10 entries ≈ 60 KB. Over
200 routes, drop the routes not driven longest ago (stated in Help).

## 3. When a run counts

At the finish of a defined route, when:
- learner mode: a run with LEARNER on at any moment (set at the countdown, and again if it was switched on during a pause on the
  start screen) is a learner run: kept as the player's own learner best (rule 2), never a normal entry, never sent to friends;
- no RECOVER / teleport that skips the route? → decision: **RECOVER is allowed** (it costs time already); the restart R
  starts a new run;
- the run finished normally (not abandoned via MENU).

## 4. Merging in friends rooms

- On join, and after each finish, each player sends `{ t: 'top10', key, name, entries }` for the room's current route over
  the existing PeerJS data channel (`Session` / `PeerBridge`). The message is small: ≤ 10 entries.
- The host relays to all. Everyone merges into their local list and saves. The room's own results board (Session.Results)
  stays as it is.
- Also merged: when the room changes route, the new route's list is exchanged. Lists of other routes are not sent; they
  merge the next time the room drives them.
- Trust: friends' times are taken as sent (a friendly game; no server to check). Bounds: time > 0 and ≥ distance / 400 km/h,
  name ≤ 16 characters and printable, at most 10 entries per message. Anything else is dropped and logged.
- Old clients (JS version, older Unity) ignore the unknown message type; check that they do.

## 5. UI

- **Finish screen**: the route's name and its top 10 (place, name, time, car, date), your row highlighted, "NEW BEST" or
  "#3 OF 10" in the summary; a learner run says "NEW LEARNER BEST" and its row has the L plate (a red bold L on a white square, a
  styled label, not a font glyph).
- **SETTINGS > TOP 10 LISTS**: opens a panel listing every route with a list (name, record time and holder, your place),
  newest driven first; a click opens that route's top 10. It closes with Esc, the red X or a click outside (the SETTINGS
  pattern). CLEAR TOP 10 LISTS, pressed twice.
- **SETTINGS > NAME**: a text field, ≤ 16 characters, Enter or leaving saves it; also sent to the room.
- Help text: the top 10, what counts, merging with friends.

## 6. Tests and checks

- EditMode: RouteKey (link vs CHOOSE ROUTE vs MY ROUTES, reversed), TopTen Add / Merge (best per player, ties, 11 drivers,
  idempotent, commutative, renamed player, bad entries dropped), the learner rule (own best only, no place taken, never replaces
  the normal best, L shown only while faster, never merged or sent), the save round-trip and version.
- PlayMode / Session tests with the fake transport: two clients with different lists join a room and both end with the
  same merged top 10; a guest finishing updates the host's and the other guests' lists.
- Browser: two headless Chrome tabs in a room on one route (as the friends-room checks before), the finish screen and the
  SETTINGS panel at desktop and phone portrait.

## 7. Docs

Help (Hud.uxml), unity/README.md (settings, the room message, localStorage keys), CHANGES.md, ARCHITECTURE.md (a short
paragraph and the merge in the room diagram), the review section here.

## Review (2026-12-15)

Built: `Core/TopTen.cs` (RouteKey, Add, Merge, Rows, TopTenStore), `Net/TopTenCodec.cs` (save + room message), `Session.SendTopTen` /
`TopTenReceived` (host relays to everyone but the sender), `Gameplay/GameController.TopTen.cs` (finish, NAME, panel, room sends on
join / finish / route change), HUD `top10Overlay` + SETTINGS rows NAME, TOP 10 LISTS, CLEAR TOP 10 LISTS (press twice).
Tests: `Tests/EditMode/Core/TopTenTests.cs` (6: key, best per driver, merge, learner rule, save/message, two friends through a host
Session with a fake transport). Old clients: legacy-js `multiplayer.js` and older Unity `Session` drop unknown `t` silently (no default case).
Deviations: the key uses the link's two ends (5 decimals), not the OSRM-snapped ends: a link, CHOOSE ROUTE and MY ROUTES all carry
the same ends, so they agree. The two-tab browser room check is not done (no web build in this round).

### Review addendum (2026-12-15): the L plate toggle
The learner rule moved from `GameController.TopTen` (`runLearner`, set only on phase changes) into `GameFlow.LearnerRun`: set at the
countdown, OR-ed in on Racing (carried on from the start screen) and on any switch ON during the countdown or the run (the new L plate
on the driving HUD); never cleared by switching off. Before, switching mid-run was blocked ("ESC or MENU: back to the start screen"),
so the rule was never exercised there. Tests: `Gameplay/LearnerToggleTests`.
