# Route sync between friends in a room (2026-12-15)

Owner: "User should be able to sync routes between each other when joined in a room."

## Interpretation
- What already syncs: the room's *current stage* (`route` message: share-link query; the host relays a guest's pick) and
  the route top 10 (`top10`). Saved routes (MY ROUTES, localStorage `rally.routes`) did not sync. This adds that.
- In a room every player sends their MY ROUTES list (`{ t: 'routes', id, from, routes: [{ name, profile, a, b, km }] }`)
  on join (each PeerJoin) and whenever the list's names/ends change (not on download progress). The host relays like `top10`.
- CHOOSE ROUTE shows a new group FRIENDS' ROUTES: name, "from <friend>", ⇄, DRIVE (routes the two ends with OSRM, as a
  route from place names) and KEEP (one click: saved into MY ROUTES, its line routed and its world downloaded).
- One row per route: same route key (`TopTen.RouteKey(profile, a, b)`) from two friends shows once; a route already in
  MY ROUTES (either way) is not shown. A friend's resend replaces that friend's list (their deletes/renames show).
  Renames and deletes of own routes stay local (a kept copy is the player's own from then on).
- Only the route ends the player picked go over the wire (what a route share link already carries); no lines, no positions,
  nothing new in URLs or storage. Friends' routes live in memory for the room session only.
- Bounds on receipt: at most 50 routes per message, 8 friends' lists, name cleaned to 60 chars, sender name 16, profile one
  of driving/cycling/foot, both ends inside Norway's box (NorwayOutline.IsInNorway), length 0..3000 km. Saved routes have no
  waypoints (two ends + profile), so there is no waypoint list to cap.
- Old clients: the C# Session ignores unknown `t`; legacy-js multiplayer.js uses if/else and a switch on `t` with no default
  action, so `routes` is ignored there too.

## Tasks
- [x] Net/RouteShare.cs: SharedRoute, codec (Message/Read with bounds), FriendRoutes (per-friend lists, dedupe).
- [x] Session: `routes` relayed by the host, RoutesReceived event, SendRoutes.
- [x] GameController.RouteShare.cs: send on join/change, receive, rows to the route screen, DRIVE / KEEP.
- [x] index.html + dom.jslib: FRIENDS' ROUTES group.
- [x] EditMode tests: codec, validation, dedupe, two guests through a host Session with a fake transport.
- [x] Screens at desktop and phone width; docs (Help, README, CHANGES, ARCHITECTURE, todo).
