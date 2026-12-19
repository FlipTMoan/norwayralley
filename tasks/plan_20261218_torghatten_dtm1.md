# Torghatten: the real cliffs from Kartverket's 1 m DTM (2026-12-18)

The owner approved the download of the 1 m DTM for the ~0.6 × 0.6 km round the hole (follow-up of `plan_20261217_torghatten.md`).
Goals: give the mouths their real cliffs, fix the "beyond ~1.6 km SW the 64 m clipmap ring draws over the mouth" limit if possible,
brighten the dark walls inside, and keep the tests passing and extend them. Skills: texture-norwegian-landscapes,
site-norwegian-structures, plan-game-assets, test-driving-game.

## Data

- [x] WCS `wcs.hoyde-dtm-nhm-25833`, box E 364576–365216, N 7255568–7256208, 640 × 640 px, GeoTIFF: 1 639 735 bytes, starts
  `II*\0` (not the quota XML), 10.1–257.8 m. Stored in `~/rally-bake/raw/torghatten-dtm1/` (a new, empty directory), read with `python3 -I`.
- [x] Along the axis: the plateau is 235–240 m; the SW cliff is at s ≈ −100 (foot at 124 m); the NE cliff is at s ≈ +72, with an
  alcove at s 58–72 (ground 145–150 m, foot at 142 m). So the hole is 172 m long (Wikipedia: 160 m) and the floor is 124 → 145 m
  (Wikipedia: 112–124 m). The data is used; the difference is noted in the record's sources.

## Design (simplest that works)

- [x] `bake/bake_torghatten_dtm.py`: 4 m block means in decimetres, `Resources/Rock/TorghattenGround.bytes` (51 KB).
- [x] `Torghatten.GroundPatch` and `OverrideGround`: the coarse tiles (8 m samples) take the patch, blended over the outer 48 m. It is
  applied in `TileWorld.OnTileData` before `Stitch`, so the tiles across the patch's north edge agree. Every user of the natural
  ground (mesh, clip, cut, houses, trees) follows it.
- [x] Hole geometry from the data: `SwMouth` −100, `NeMouth` 72, floor 124 → 145, `ScaleAt`; the forecourts are now short.
- [x] Far rings: `ClipMargin` covers the whole tube from the 16 m ring on (ray probes: a finite margin let a look into the rock
  through at the 32 m ring). A ray that passes under a far ring only where that ring covers open air is a true view, not a gap.
- [x] Inside: the ambient keeps 45 % plus the sky over the mouth and the sunlit ground (`Rally/Rock`).
- Considered and not done: a local fine terrain patch drawn with the clipmap material (an extra draw, a seam to morph and a change
  to the terrain shader's vertex stage); not needed now that the far rings draw the whole tube.

## Tests and renders

- [x] `TorghattenTests` 10: the new patch test and the tile-override test; the older tests on the new geometry; the ray probes on the
  1 m ground (road_sw, sea_sw, near_sw, mouth_sw).
- [x] Full EditMode suite in the clone (job r4, `-nographics`, HEAD b40dc51 + this change): 1 440 tests, 1 439 passed, 1 skipped (`MeasuredRoofProbe.WriteTheProbe`), 0 failed.
- [ ] Before/after renders sea_sw, road_sw, mouth_sw, inside (+ sea_sw_far at 2 km, winter): `tools/job5.sh r5`, after the reboot
  (OpenGL is down: NVIDIA driver/library mismatch).

## Review

- The rock on the 1 m ground (harness, the test fixture): −132 … 90 m along the axis, 1 492 vertices, 2 536 triangles, ~67 KB (was
  2 164 / 3 768 / 98 KB). The ground patch adds 51 KB to the build and ~100 KB of floats once loaded; it is applied to the ≤ 2 coarse
  tiles it reaches (~6 400 samples).
- Sight lines on the bundle's DEM cell with the clipmap's rings: the SW sea at 1.7 / 2.0 / 2.5 km now sees through the hole at all
  four heights tried (before: blocked at 1.7–2.0 km, one height of four at 2.5 km).
- Renders: pending the reboot (`tools/job5.sh r5`).
- 2026-12-19: committed on top of fc07628 with the birds; EditMode suite there 1 532 tests, 1 531 passed, 1 skipped, 0 failed.
