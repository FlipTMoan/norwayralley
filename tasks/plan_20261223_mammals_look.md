# Plan 2026-12-23: all mammals look more realistic

Owner: "Try to refresh all the mammals so they look more realistic." On top of plan_20261217_more_mammals (own patch).

Limits: at most ~4 000 triangles near, cheaper further off, throttled by device and QUALITY; from 40 m on not dearer than before; no downloads, no copied pictures; same collision sizes,
behaviour and rates.

- [x] Baseline sheet of every kind (side, front three-quarter, 10 m, 40 m).
- [x] `AnimalMesh`: filleted tubes, bulges, painter, eyes, cupped ears, three levels.
- [x] `AnimalRig` / `AnimalGait`: head joint, hocks, feet that do not slide, grazing solved.
- [x] Ten kinds modelled afresh with seasonal coats and antlers.
- [x] `Rally/Fur`: strands along the lie of the hair, wool, spots, wet eyes and noses, ragged outline.
- [x] `AnimalView`: season, levels of detail, meshes built ahead.
- [x] Tests (`AnimalLooksTests`), docs.

## Review (2026-12-23)
- EditMode suite: 1797 tests, 1794 passed, 0 failed, 3 skipped.
- Triangles near / middle / far: 3 100–4 170 / 1 130–1 870 / 390–900; the one mesh before had 1 870–3 000 at every distance. 270–385 KB for a look's three levels.
- Building a near mesh: 16–45 ms the first time in the editor, ~4 ms once compiled (.NET); done ahead, one mesh in ten frames, never on phones. Not measured in a browser.
- Skeleton: one bone more (13). Collision radii, masses, speeds, rates and plans untouched.
- Weakest: the lynx's face and the moose's antler palm (a flat plate with points) close up; the neck folds sharply when a short-necked animal (bear, muskox) lowers its head to the grass.
- Not checked: a web build, WebGPU, a phone, frame time in the game.

