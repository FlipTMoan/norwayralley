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

REVIEW
