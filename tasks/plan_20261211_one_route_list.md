# One route list on CHOOSE ROUTE (2026-12-11)

Owner: "Use the same table for routes created myself and the premade (National Tourist routes). The difference is that
User can rename, and delete the self made ones. All routes should have a Drive and direction button (swapping direction).
The route list should be to the right of the map, not where my routes is now (under the map)."

## Design
- One list `#map-list` in the right column (`#map-side`): MY ROUTES group first, then NATIONAL TOURIST ROUTES, as group
  header rows inside one table; one search box filters both.
- Row: name; info line "A → B · length/status"; ⇄ and DRIVE on all; RENAME/DELETE (inline, YES/NO) on own routes only.
- Row click (any kind) selects it and draws its line with direction arrows, fit to view, plus start/finish dots.
  Own routes: C# rows now carry ends `a`, `b`; the line is asked for with `{ ev: 'route', action: 'line', id }` and comes
  back through a new `RallyMapRouteLine(id, json)` (dom.jslib → `rallyMap.setRouteLine`). Until it arrives, or if the
  cache lost it, a dashed straight line between the ends.
- Old block under the map removed; the map gets its height. Phones: the list stacks under the map (existing media query).
- Events stay backward compatible (only a new `action: 'line'`, ignored by old C#).

## Steps
- [x] C#: `RouteRow` (+ a, b), `LinePoints`, `ShowSavedLine`, `case "line"`; BrowserDom + dom.jslib `MapRouteLine`
- [x] EditMode tests for RouteRow / LinePoints
- [x] index.html: CSS, markup, JS (one list), keyboard guards
- [x] Template preview outside Unity (lesson 2026-12-11)
- [x] Full EditMode suite (lock), dev build to Build/WebDev (lock), restore ProjectSettings/URP asset
- [x] Browser: create own route, rename, delete, ⇄, DRIVE each kind, 1600×900 + 390×844 shots
- [x] Docs: unity/README.md, Hud.uxml Help, ARCHITECTURE.md diagram, CHANGES.md

## Review
- Built as planned. C#: `RouteRow` (ends a, b), `LinePoints` (shared with the tourist line), `ShowSavedLine` and
  `case "line"`, `BrowserDom.MapRouteLine` / dom.jslib `RallyMapRouteLine`. Template: one `row(kind, r)` for both kinds,
  `drawSel` for any selected row, one search, one key guard.
- Tests: 2 new EditMode tests passed; full suite 849/849 (inside the lock). Dev build `BuildDevFromMenu` exit 0;
  ProjectSettings and the URP asset restored and clean.
- Template preview (stub unityInstance): every event checked; screenshots prev_*.png.
- Dev build in isolated headless Chrome (Pages layout, own port and profile): saved "Test tur" (Lillehammer → Øyer,
  SAVE ROUTE), RENAME by Enter, row click drew the 659-point saved line, ⇄ + DRIVE → `routes: drive … the other way`,
  `drives its saved line the other way (659 points, no router)`, start buffer met; Atlanterhavsvegen ⇄ + DRIVE →
  `national tourist route "Atlanterhavsvegen" (36 km) driven the other way` (Utheim → Bud); DELETE / YES → `routes: deleted`.
  Shots real_*.png at 1600×900 and 390×844 (no horizontal scroll).
- Found in the build and fixed: a route saved while the end-name queue was busy never got its ends named (the queue now
  runs once more when it drains, and returns at once when empty); the start screen showed through the list (solid ul
  backing). Both fixes were applied to the template and, with identical text, to the build copy for the session (no
  `{{{ }}}` tags involved), not via a second Unity build.
- Not mine, noted: "routes: deleted" is logged after the cache unpin, ~30 s while that route's download runs; some ends
  stay "south end" where Kartverket `/punkt` has no settlement within 5 km of the snapped point (Lillehammer station).
- The ARCHITECTURE.md mermaid diagram was not machine-checked (no CDN libraries); same syntax as before, for review by eye.
