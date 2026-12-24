# Scenery refresh (2026-12-23)

Owner: "Do a general scenery refresh, eg there are too few trees around lat 61.63435 lon 10.05274" and "too few trees at lat 62.35137 lon 9.63204 as well".

Three steps, each a patch on the one before:
- [x] 1. Forest as dense as the map, mountain birch belt, scrub low and dense.
- [x] 2. Trees outside the mapped forest: gardens, streams, wood edges, cabins.
- [ ] 3. General refresh: the weakest things seen from the survey places.

## Causes (step 1), measured with -previewForest

1. 4.5 trees x crown per 16 m cell whatever the trees' size; a birch 6 m tall covers a fifth of what a 15 m one does.
2. 12 000 trees per 2 km tile (4 000 more for the wall by the road), 40 % weight beyond 260 m, then all scaled down.
3. No tree on ground steeper than 0.62 (32 degrees): the sides of Drivdalen.
4. No tree but shrubs over the latitude's tree line, although the map has a wood there.
5. The instance store could fill up before the north rows of a tile (two of nine tiles at Venabygd held exactly 16 000).

Rules: unity/README-world.md "As dense as the map" and "Trees outside the mapped forest".

## Ranked list for step 3

Effect against cost, from the pictures seen so far (Venabygd, Drivdalen, Gol, Karasjok, Nesbyen, Trysil, Jaeren, Lofoten; not all twelve):

| | What looks weak | Effect | Cost | Done |
|---|---|---|---|---|
| 1 | Birch foliage reads as fern or palm fronds | high, every birch wood | none (picture) | yes |
| 2 | Towns without a single tree | high | small | yes (step 2) |
| 3 | Birches in winter are poles without crowns | high, five months a year | small (shader) | partly: still thin |
| 4 | Orange dots in an even grid on birch-wood ground | medium | none (picture) | yes |
| 5 | Forest floor smooth as a lawn beyond the verge plants | medium | verge instances | no |
| 6 | Bright, evenly wavy verge ground in towns | medium | picture | no |
| 7 | Hills past 1 km bare against wooded ones nearer (canopy tone only) | medium | shader | no |

A layer of measured trees outside the forest (surface model, 16 m cells) was considered and not added: the rule gives the right amount on
average, and the surface model is only on this machine for land near roads we baked.

## Review

Released 2026-12-24 with all four patches. Frame time against the version before (four pairs a place, the order turned, machine shared; geometric mean of the average
frame): WebGPU Venabygd +2.6 %, Drivdalen +0.6 %, Hallingdal -19 %; WebGL 2 +4.4, +5.0, -1.1 % (single pairs up to 39 % apart). Game memory 6 to 15 % lower at three places.
What follows was written on the evening of 2026-12-23, before patch 4 was proven.

Ground under crowns over 2.5 m, before / patches 1-3 (28 000 trees a tile; simulated with the game's own scatter code on the real tiles) / map crown:

| | 12-32 m from the road | over 260 m |
|---|---|---|
| Venabygd | 0.26 / 0.33 / 0.51 | 0.05 / 0.15 / 0.61 |
| Drivdalen | 0.14 / 0.34 / 0.56 | 0.03 / 0.17 / 0.46 |
| Elverum | 0.33 / 0.36 / 0.68 (measured there 0.59) | 0.06 / 0.12 / 0.68 |

So the woods are two to six times denser away from the road but still well under the map. With 40 000 trees a tile Elverum met the measured cover near the road
(0.61 of 0.61), but the frame limit was passed. The pictures in scen1-runs/after2 are from that version: fuller than what patches 1-3 draw.

Frame cost (CPU per frame, page + GPU process, new against old, each pair, %; machine shared, pairs differ by 15 points or more):
- WebGL 2: Venabygd -2, -17; Hallingdal -7, -16; Trysil -20, -15; Drivdalen +6, +9, -13, +3, +3.
- WebGPU: Drivdalen -5, -6, +1; Venabygd -4, 0, +98, +42, -9, +78, +5. **The slow runs are a fault of patches 1-3**: the car's tile was planted again up to
  23 times while its neighbours loaded, and each planting rebuilt all verge plants near the car (4.0 s of work in a 60 s drive instead of 1.3).
- An early editor bench said the change was free. It was wrong; see tasks/lessons.md.

Patch 4: a tile planted at most every 1.5 s, the index and the verge told only when the trees changed; far woods 16 % fewer trees drawn; trees outside the
mapped forest stop 100 m under the tree line (Venabu: none there in the surface model, houses or not); the WebGPU read-back repaired (below).

With patch 4 before the read-back repair, WebGPU, old against new, CPU per frame: Venabygd +16 % (old first), +29 % (new first); Drivdalen +13, -8; Hallingdal -20, -17. Not
within the limit at Venabygd. All WebGPU pairs above are flawed: both builds had wrong lists of trees (next paragraph), the new one the car's 24 000 trees again in
every tile. Measure again, against the old build with webgpu-tree-readback.patch.

**Fault in the live game too**: on WebGPU every tile's list of trees was the first tile's, because the read-back ignored its offset. The trees are planted per tile on the GPU
(not seen in the browser: headless Chrome gives black pictures there), but collisions and the plants use the wrong list. Own patch, without the scenery: webgpu-tree-readback.patch.

Known limits: winter birches still thin; Lofoten gets about 0.04 trees on open ground where 0.02-0.03 is measured; which garden has a tree is drawn by lot;
at Venabygd the open ground by the road stays bare, as the map has it (no surface model there to check).

Not verified: phones; the read-back repair in a browser; patch 4's frame time after it, on both paths; WebGL 2 pairs for patch 4; the after pictures of most of the 12 places.
