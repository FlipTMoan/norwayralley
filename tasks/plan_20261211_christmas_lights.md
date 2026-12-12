# Christmas lights in windows and lit garden spruces (2026-12-11)

Owner: "In december, add some christmas lights in some windows, as well as light decorated spruce trees in a few gardens.
(close to houses)"

## Design
- Season (Core/ChristmasSeason, pure): 0 before the first Sunday of Advent (the Sunday 27 Nov – 3 Dec), 0.5 on it rising to 1
  on 13 Dec (Lucia: more decorations go up through December), 1 to 6 Jan (helligtrekongersdag), down to 0 at the end of
  13 Jan (tjugendedagen, "Knut kjører julen ut"). `&xmas=1` forces 1. Lit only when dark: WindowLights' exposure gate
  (refactored into `WindowLights.Darkness`). Shader global `_Xmas` = (season, darkness, 0, 0), set by SkyAndTime.
- Windows (House.shader): homes (detached, terraced, farmhouse: 20 % of houses; apartment blocks: all, fewer windows each)
  carry a per-house variant 1..7 in the face code (+2048 × v). A decorated window (per-window hash) shows an adventsstake
  (7 warm bulbs in a triangle on the sill) or an adventsstjerne (a 5-point paper star hanging high); the room lamp dims
  behind it. Far away both blur to a soft blob of the same energy. Outside the season the code path is skipped.
- Garden spruces (World/GardenSpruces + Resources/GardenSpruce shader): 8 % of detached houses / farmhouses, 2–4 m, 3–10 m
  off the wall towards the nearest road first, never within 1.5 m of a house box, never on a road (half width + shoulder
  + 1.5 m), slope < 0.35. One mesh per tile (child of the houses object), on the drawn ground via TerrainGround.hlsl
  (follows carves and fine tiles), shown only in the season (GardenSpruces.Sync), bulbs only after dark: emissive
  dots over the crown (warm white, 25 % multicolour), slight twinkle; an additive light pool on the ground.
- No colliders for the spruces (open item).

## Steps
- [x] Core/ChristmasSeason + WindowLights.Darkness + EditMode tests (date edges)
- [x] `_Xmas` global (SkyAndTime) and `&xmas=1` (GameController.Boot)
- [x] House code bit + House.shader window patterns
- [x] GardenSpruces placement (Buildings) + mesh + shader + Sync; EditMode tests (placement rules)
- [x] EditMode suite; dev build to Build/WebDev; browser shots (15 Dec 18:00, 15 Oct 18:00, 15 Dec 12:00); frame cost
- [x] Docs: unity/README-world.md, unity/README.md (&xmas), CHANGES.md

## Review
- Tests: EditMode 990/990 (12 new) in the shared tree, inside the lock; dev build to Build/WebDev OK (copy in scratchpad
  xmas/web_b); ProjectSettings / URP global settings untouched by my runs (a later webGLDebugSymbols/exception change in
  ProjectSettings.asset appeared 12 s after my lock was released: another agent's).
- Browser (isolated headless Chrome :9853, Pages layout): Lillehammer, car across the road from a logged spruce
  (`at=61.114855,10.475197,73`). 15 Dec 18:00: lit spruce, candle bridge in a window; 15 Oct 18:00: none; 15 Dec 12:00:
  the spruce unlit, no lights.
- First pass looked wrong and was fixed: the crown read white (snow on every skirt + headlights) and the bulbs drowned, and
  the light pool lay mostly under the snow (a flat 13-vertex disc 6 cm up). Now: snow only on the flattest tufts, bulbs ×2.4,
  16-vertex pool 20 cm up.
- Frame cost: not resolvable on the shared GTX 1060 (A/B ABBA medians 100–150 ms at 3200×1800, GPU 67–99 % by others);
  structural: 259 vertices a tree, ≤ 81 trees a tile, 2 draws + 1 shadow draw per house tile.
- Open: no colliders on the garden spruces; no water check (only "ground > 0.8 m"); the adventsstjerne not seen in a shot yet.
