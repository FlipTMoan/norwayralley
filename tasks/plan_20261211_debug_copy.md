# Debug window: copyable, more information (2026-12-11)

Owner: "note the text in the debug window should be copyable. also add more information".

## Plan
- [x] COPY button in the debug panel + F9 (free key, also when the panel is closed): the full snapshot to the clipboard
      through `BrowserDom.ClipboardWrite` (dom.jslib `navigator.clipboard.writeText`, textarea + `execCommand('copy')`
      fallback, now also when writeText is refused); status line "DEBUG INFO COPIED".
- [x] Label text selectable (UI Toolkit `selection.isSelectable`); the refresh pauses while a selection exists.
- [x] Panel avoids the DOM position map (K): to its left when there is room, else below it (map rect from the page).
      Panel scrolls (ScrollView) when taller than the space.
- [x] More lines: build stamp (commit + UTC build time written into index.html by BuildWeb's postprocess), UTC + Oslo,
      scene time / sun / season (snow, leaves), weather + wind, stage link, page URL, here-link, car + tyres, graphics API,
      GPU, screen + render scale, camera mode + zoom, nearest road (name, ref, class, OSM way, width, limit, distance),
      wasm heap, short user agent, last 3 warnings.
- [x] Pure helpers in `Gameplay/DebugReport.cs` + EditMode tests.
- [x] Docs: unity/README.md, Hud.uxml Help, CHANGES.md.
- [x] Verify: EditMode suite, dev build, headless Chrome (COPY + clipboard read back, screenshot with map open).

## Review
- COPY (button) and F9 both proved in an isolated headless Chrome with clipboard permission: `navigator.clipboard.readText()`
  returned the snapshot (UTC stamp, page URL, here link, panel). Drag-select highlights and freezes the text; Ctrl+C on a
  selection also reaches the browser clipboard in the WebGL build (C no longer cycles the camera while Ctrl is held).
- With the position map open (1600×900) the panel moved to the map's left; without it, right under the pace-note box.
- The UI font has no em dash: section headers "— car —" drew as blanks; changed to "[car]", "…" to "...".
- UI Toolkit collapses runs of spaces in the label; the copied text keeps them.
- EditMode suite: 874/874 on the first version (7 new tests), rerun after the here-link change (8 new).
