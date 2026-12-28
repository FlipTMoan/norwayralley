# Roadside bushes: natural shapes close up (plan, NOT started)

_2026-12-27. After the merge of plant-kinds; the coordinator asked for the plan and its cost first._

## What is wrong

- Birch saplings look like eggs, junipers like draped cloth, rowan saplings carry orange berries in July (pictures: Bømlo, Grimstad, Losna, 27 December).
- **Why:** each of the ten kinds is ONE picture of 128 x 128 pixels (`VergeAtlas.png`, 8 x 8 cells), its leaves scattered evenly inside an oval, on 3 to 6 crossing cards. A 3.6 m sapling has 28 pixels a metre and
  a smooth outline from every side. The berries are painted into the rowan's picture, so no calendar can take them away.
- How many (the game's own rule, 9.6 km of road a place): 18-25 bushes per 100 m of road on open ground, 49-66 in a wood. A third to a half are saplings (birch, grey alder, rowan).

## What to do

1. **Saplings become trees.** Birch, grey alder and rowan saplings go from the bush cards to the tree layer as small trees (2-4 m), at the places the bush rule picks now. The meshes, leaves, autumn, bare winter crowns and the
   rowan's berry calendar exist already; phones draw them on their six meshes like the other kinds. No eggs, no berries in July, and small trees keep their distance steps.
2. **The seven bushes get new pictures in the free part of the atlas.** The two bottom rows are empty: room for four pictures of 256 x 256 (willow, juniper, hazel, dog rose), and the six free cells above them for
   a second picture of the smaller ones. Drawn as shoots with leaves and gaps between them, not as a filled oval; the juniper as upright, pointed sprays to the ground.
3. **Cards that follow the shoots:** a bush of 5-7 smaller cards fanned from the root instead of 3-6 full-width ones, so the outline is broken. The juniper loses its "column" form.
4. Tests: berries only from August; every bush kind keeps its place and number; triangle budget per 100 m. Review sheet close up at 3, 8 and 20 m before anything is merged.

## What it costs (estimates, nothing measured)

| | Page memory | Site | Triangles, drawing |
|---|---|---|---|
| 1. Saplings as trees | about 50 kB a tile (1 500 saplings of 32 bytes on 5 km of road in woods) | 0 | a small tree near the car is 1 500-2 300 triangles against about 9 now, 560-870 farther out: about +60 000 in a dense wood, a quarter of that on open ground. Few or no new draws: the same tree batches |
| 2. New pictures | 0: the atlas keeps its 1024 x 1024 | about +0.2-0.3 MB (the atlas is 0.75 MB as PNG) | 0 |
| 3. More, smaller cards | under 0.1 MB | 0 | bushes only: x 1.4 cards, about the same covered area |

- The frame time of step 1 is the open question, on phones most of all: triangles and leaves drawn over each other. Rule: at most 5 %, measured on a quiet PC and at phone size BEFORE step 2 begins. If it is over, phones
  start saplings on the middle mesh (560-870 triangles) and the AUTO quality ladder thins them first.
- Not known: how many triangles the trees of a dense wood take today, so the +60 000 has no share beside it yet.

## Order

Step 1 alone, measured, shown; then 2 and 3 together. Step 1 already takes away the eggs and the July berries. The juniper needs step 2.
