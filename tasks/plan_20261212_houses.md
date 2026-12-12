# Houses that read as Norwegian wood (scenery plan Phase C), 2026-12-12

Owner task (2026-12-12, `tasks/scenery_plan_20261211.md` Phase C): vertical board cladding with shadowed seams, white corner
boards and trim, framed windows with mullions (2–6 panes) and sills, door frames; roof overhang (eaves 0.4–0.6 m) and gable
trim; slate / corrugated metal / tile roofs by style; a chimney on older houses; a little dirt at the base and streaks under
windows by age. One material, no textures, colliders unchanged, small and measured vertex growth (Oslo heap).

## Design (decided before coding)
- **Overhang with zero new vertices.** The roof slope quads are moved: the eaves edge out by `over_e` along the wall's normal
  and down by `over_e·tanθ` (stays in the roof plane), the ridge and eaves ends out by `over_g` past the gable walls (box
  houses only; L/T parts get the eaves overhang). The underside (soffit) is the same four vertices drawn again with the
  opposite winding (6 indices a slope); Rally/House sees it from below (`dot(n, view) < 0`), flips the normal and paints it
  as a soffit in the trim colour. `HouseStyles.OverhangM` (kind, era, OSM id): houses 0.4–0.6 m, barns/sveitserstil 0.5–0.7,
  blocks 0.15–0.3, flat roofs 0. No `Generator` bump (no stored field; a pure function).
- **Colliders unchanged:** each house's vertices and indices are laid out [collider body][decoration]; the moved slope
  corners keep their old positions for `ColliderOf` (a per-house override list), the underside indices and the chimney lie
  after the body's ranges.
- **Chimney** (`HouseStyle.Chimney`, 36 % of pre-2000 detached houses and farmhouses — already picked, never drawn): a
  0.5–0.6 m box near the ridge, 0.6–0.9 m over it, 20 vertices (4 sides + top), black plate / grey render / brick by id.
- **Shader (House.shader)**, all procedural, fading with distance like today:
  - vertical boards (tømmermannskledning: over-boards with a shadowed seam on each side, per-board tone, faint grain);
    horizontal laps keep their shadow line and get the grain; survey shares unchanged (homes 92–100 % horizontal, §3.2 of
    plan_20261202) — the vertical pattern shows on barns, sheds, churches, cabins and new homes;
  - trim: corner boards (exists), a water board over the plinth, gable verge boards under the roof line, fascia at the
    eaves (roof edge band) and verge boards along the roof ends, soffit underside;
  - windows: casing with a heavier head board, a sill with a shadow under it, mullions/transoms by style and house hash
    (2, 3, 4 or 6 panes), the glass recessed (reveal shadow);
  - door: casing (exists) + panels, a narrow glass light, handle;
  - weathering by an age level 0–3 in the face code (+16384 × w; from era and id): dirt splash above the plinth, streaks
    under the window sills, a slightly darker/greener roof on old houses;
  - Christmas variant read as `fmod(floor(code/2048), 8)` so the new bits do not disturb it; window-light hash inputs unchanged.
- Roof coverings already exist per `HouseStyles.Roofs` (dark/red tile, slate, glazed, standing seam, membrane, corrugated
  Eternit, turf); check them in renders and sharpen only what does not read.

## Steps
- [x] Baseline: clone project `scratchpad/houses/proj` (Library copied inside the lock), dev build A from HEAD; editor
      `-previewHouses` shots at the reference spots (before).
- [x] `HouseStyles.OverhangM`, `HouseStyles.Weathering`; `Buildings.BuildSteps`: overhang, soffit indices, chimney, collider
      body ranges + position overrides; face codes (+16384 × w).
- [x] `House.shader`: cladding, trim, windows, sills, doors, soffit, fascia/verge, weathering.
- [x] EditMode tests: overhang geometry (eaves `over_e` outside the wall and `over_e·tanθ` below), collider vertices equal
      to the old footprint body (no overhang / chimney in the collider), chimney only on flagged houses and above the ridge,
      underside triangles face down, vertex growth on the town tile ≤ 10 %, codes decode (Christmas variant intact).
- [x] Editor shots after; dev build B; browser shots at Lillehammer (noon, night), the level-crossing village, Røros,
      December night (Christmas windows); frame time; heap A/B at Tullinløkka (A B B A B A).
- [x] Full EditMode suite; docs: CHANGES.md, unity/README-world.md, ARCHITECTURE.md, scenery plan Phase C ticks.

## Review (2026-12-12)
- Built as designed. Clone `scratchpad/houses/proj` = git HEAD + these files; A = HEAD dev build, B = A + this change.
- Tests: `HouseDetailTests` (6: overhang in the roof plane, soffit twins face down, collider = footprint with 30 vertices and
  no soffit/chimney, chimney only on flagged older houses 0.6–0.9 m over the ridge, face code fields incl. the Christmas
  variant, weathering by age); `HouseFaceTests` accepts the soffit twins; `HouseMeshTests` subtracts chimney vertices from
  the collider count. Full EditMode suite in the clone: 1013 / 1013 passed.
- Vertices: synthetic all-detached town tile 96 000 → 115 380 (+20 %, chimneys only; 5.5 MB < 8 MB budget); real tiles have
  sheds, blocks and new houses without chimneys, so less.
- Heap, Tullinløkka (150 s settle, A B B A B A): A 3.48 / 3.47 / 3.53 GB (median 3.48), B 3.46 / 3.53 / 3.54 GB (median 3.53):
  within one heap step, no clear growth.
- Frame time (`?bench`, Lillehammer, three rounds): the shared machine made it unmeasurable (A ran 16.7–149 ms between
  runs). Pairs run back to back on the quietest stretch: A 16.7 / B 19.0, A 20.4 / B 18.9, A 24.0 / B 28.5 ms. Not proven
  under 1 ms — re-measure on a quiet GPU; if it costs, gate the near-only detail (grain, streaks) behind QUALITY.
- Browser shots (A `scratchpad/houses/shots/before`, B `.../shots/after1`): overhangs, white fascia/verge boards, chimneys,
  sills and mullions read from the chase camera (Lillehammer noon, level crossing village); lit windows at night and in
  December unchanged; Røros from the start spot shows sills and mullions on the brick block and the overhang on the green
  house. Editor close-ups `scratchpad/houses/before_*/` vs `after1_*/`.
- Open: cladding shares kept from the survey (homes mostly horizontal); a little shadow-map stair-stepping under barn verges.

