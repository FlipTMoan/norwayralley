# Plan 2026-12-23 (evening): the 25 most common birds that were missing

Owner (2026-12-23): "the birds look great, add 25 most common missing birds to the collection". Built on plan_20261223_seasonal_birds.

## The ranking
From general knowledge of Norwegian breeding and wintering numbers, **not from a register or a count**: the order of magnitude is meant, not the place in the list.
| Numbers (breeding pairs, roughly) | Taken |
|---|---|
| Millions | willow warbler (løvsanger), brambling (bjørkefink), meadow pipit (heipiplerke) |
| Around a million, or many hundred thousand | robin (rødstrupe), blackbird (svarttrost), siskin (grønnsisik), redpoll (gråsisik), song thrush (måltrost), goldcrest (fuglekonge), willow tit (granmeis), blue tit (blåmeis), dunnock (jernspurv), wren (gjerdesmett) |
| Some hundred thousand | pied flycatcher (svarthvit fluesnapper), wheatear (steinskvett), bluethroat (blåstrupe), wood pigeon (ringdue) |
| Around a hundred thousand | redstart (rødstjert), greenfinch (grønnfink), house martin (taksvale), common gull (fiskemåke), common sandpiper (strandsnipe) |
| Many ten thousand | yellowhammer (gulspurv), jackdaw (kaie), great black-backed gull (svartbak) |

The herring gull (gråmåke) is not one of the 25: it is what the generic "gull" was, named and modelled as such now.

Skipped as look-alikes from a car, though as common as some of the 25: coal tit and marsh tit (willow tit), chiffchaff, garden warbler, blackcap and other warblers (willow warbler), tree pipit
and skylark (meadow pipit), tree sparrow (house sparrow), spotted flycatcher (a plain brown bird among others), ring ouzel (blackbird), lesser black-backed gull (great black-backed).
Next in line by numbers or by what is seen from a road: crossbill, reed bunting, jay, great spotted woodpecker, snipe, redshank, teal, cuckoo, razorbill, guillemot, black guillemot,
common tern, red-breasted merganser, tufted duck. Rare for their fame: mute swan, buzzard.

## How: the same birds, more kinds
- [x] The older species are planned exactly as before; a seeded share of their groups turns into the common birds that live beside them (`BirdRules.Kinship`, `Share`,
      `KinFor`). So the total of a place and month does not change, a group that stays is where it was, and nothing more is drawn or kept in memory.
- [x] Shares by habitat, latitude, height and the bird's own season. Older species that give the most: chaffinch (in Oslo's forest in June 12 groups per km² → 4.7), great tit
      (town gardens 10 → 5.6), fieldfare on the bare fell (nearly all: they were never fell birds), gull (14 by the sea → 7 herring gulls), brown ptarmigan (a third).
- [x] Only the common sandpiper has a rate of its own (0.4 groups per km² at the water's edge).
- [x] Models in `BirdModels` (one small build `Small` with the paint by part, `GullForm` for the gulls), a cocked tail, a bar across the open wing; `BirdPose.Afloat` without legs.
- [x] Tests; survey and pictures; sheets looked at
- [x] Help shortened; README, README-world, ARCHITECTURE, CHANGES

## Part 2: the new look for the older species
Owner (2026-12-23): "go for the new bird look". The 23 species still built of diamonds in `BirdMesh` get rounded models in `BirdModels`: hooded crow, pigeon, house sparrow, great tit, golden and
white-tailed eagle, kestrel, chaffinch, fieldfare, wagtail, swallow, magpie, greylag goose, whooper swan, grey heron, oystercatcher, cormorant, crane, black grouse, capercaillie, willow
ptarmigan (brown and white), golden plover.
- [x] Same lengths and spans, rates, seeds, behaviour; at most 156 triangles
- [x] The old builder removed
- [x] A sheet before and after for each

## Totals per km², before → after
25 places × 12 months, on the 15th: groups are the same everywhere (a cell at the water's edge, none among these, has up to 0.4 more: the sandpiper). Birds change with the flock sizes:

| place | groups Jan | groups Jun | groups Oct | birds Jan | birds Jun | birds Oct |
|---|---|---|---|---|---|---|
| Oslo, city (fjord 800 m) | 20.0 → 20.0 | 24.5 → 24.5 | 20.4 → 20.4 | 110 → 110 | 111 → 106 | 101 → 101 |
| Oslo, town gardens | 24.0 → 24.0 | 38.4 → 38.4 | 24.3 → 24.3 | 82 → 86 | 111 → 102 | 88 → 82 |
| Oslo, forest | 2.7 → 2.7 | 19.1 → 19.1 | 5.0 → 5.0 | 6 → 7 | 43 → 33 | 17 → 15 |
| Oslo, farm | 13.0 → 13.0 | 35.7 → 35.7 | 19.1 → 19.1 | 51 → 54 | 114 → 108 | 90 → 87 |
| Oslo, lake | 6.2 → 6.2 | 8.3 → 8.3 | 5.8 → 5.8 | 53 → 53 | 32 → 32 | 24 → 24 |
| Oslo, fjord | 20.7 → 20.7 | 23.5 → 23.5 | 22.8 → 22.8 | 141 → 134 | 144 → 130 | 144 → 134 |
| Jæren, farm | 13.3 → 13.3 | 37.1 → 37.1 | 20.7 → 20.7 | 59 → 61 | 119 → 112 | 111 → 107 |
| Jæren, shore | 14.3 → 14.3 | 28.2 → 28.2 | 20.4 → 20.4 | 76 → 69 | 119 → 99 | 117 → 106 |
| Jæren, town | 24.2 → 24.2 | 38.6 → 38.6 | 25.3 → 25.3 | 89 → 93 | 111 → 103 | 94 → 87 |
| Jæren, sea | 20.7 → 20.7 | 23.5 → 23.5 | 22.8 → 22.8 | 141 → 134 | 144 → 130 | 145 → 135 |
| Lofoten, town shore | 36.1 → 36.1 | 57.1 → 57.1 | 39.3 → 39.3 | 143 → 139 | 200 → 184 | 168 → 158 |
| Lofoten, shore | 13.9 → 13.9 | 27.8 → 27.8 | 18.8 → 18.8 | 73 → 69 | 119 → 98 | 106 → 98 |
| Lofoten, sea | 21.2 → 21.2 | 24.5 → 24.5 | 23.5 → 23.5 | 147 → 142 | 149 → 135 | 150 → 142 |
| Lofoten, mountain | 3.8 → 3.8 | 5.6 → 5.6 | 3.8 → 3.8 | 18 → 18 | 20 → 19 | 14 → 14 |
| Værøy, sea by the puffin cliff | 21.2 → 21.2 | 30.8 → 30.8 | 23.4 → 23.4 | 147 → 142 | 197 → 183 | 150 → 141 |
| Finnmark coast, town shore (Vardø) | 35.3 → 35.3 | 58.8 → 58.8 | 36.4 → 36.4 | 140 → 136 | 217 → 201 | 160 → 155 |
| Finnmark coast, open heath | 4.5 → 4.5 | 12.4 → 12.4 | 5.3 → 5.3 | 14 → 14 | 38 → 31 | 25 → 25 |
| Finnmark coast, sea (Vardø) | 21.2 → 21.2 | 30.0 → 30.0 | 21.1 → 21.1 | 147 → 142 | 193 → 178 | 146 → 140 |
| Finnmark coast, inland birch (Karasjok) | 2.6 → 2.6 | 18.9 → 18.9 | 2.8 → 2.8 | 5 → 6 | 42 → 38 | 8 → 10 |
| Dovrefjell, mountain | 1.4 → 1.4 | 2.9 → 2.9 | 1.4 → 1.4 | 9 → 9 | 10 → 7 | 6 → 6 |
| Dovrefjell, birch forest | 2.9 → 2.9 | 19.2 → 19.2 | 4.7 → 4.7 | 9 → 10 | 44 → 36 | 13 → 12 |
| Dovrefjell, bog | 2.8 → 2.8 | 9.9 → 9.9 | 4.3 → 4.3 | 10 → 10 | 30 → 22 | 17 → 17 |
| Dovrefjell, lake | 6.2 → 6.2 | 9.2 → 9.2 | 5.6 → 5.6 | 53 → 53 | 35 → 35 | 20 → 20 |
| Trøndelag, farm | 13.0 → 13.0 | 36.3 → 36.3 | 19.0 → 19.0 | 50 → 52 | 117 → 111 | 97 → 95 |
| Trøndelag, forest | 2.7 → 2.7 | 19.1 → 19.1 | 4.9 → 4.9 | 6 → 7 | 43 → 34 | 15 → 14 |

## The 25 by month (● near full numbers there, ◐ some, · few; the best habitat of the place)

Oslo:

| | J | F | M | A | M | J | J | A | S | O | N | D |
|---|---|---|---|---|---|---|---|---|---|---|---|---|
| willow warbler |  |  |  |  | ● | ● | ● | ● | · |  |  |  |
| brambling |  |  |  |  |  |  |  |  | ● | ◐ |  |  |
| robin |  |  |  | ● | ● | ● | ● | ● | ● | · |  |  |
| blackbird | ◐ | ◐ | ◐ | ● | ● | ● | ● | ● | ● | ◐ | ◐ | ◐ |
| siskin | ◐ | ◐ | ◐ | ● | ● | ● | ● | ● | ● | · | ◐ | ◐ |
| redpoll | ● | ● | ● | ● | ● | ● | ● | ● | ● |  | ● | ● |
| song thrush |  |  |  | · | ● | ● | ● | ● | ◐ | · |  |  |
| goldcrest | ◐ | ◐ | ◐ | ● | ● | ● | ● | ● | ● | ● | ◐ | ◐ |
| willow tit | ◐ | ◐ | ◐ | ● | ● | ● | ● | ● | ● | ● | ◐ | ◐ |
| blue tit | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● |
| dunnock |  |  |  | ◐ | ● | ● | ● | ● | ● |  |  |  |
| wren |  |  |  | ● | ● | ● | ● | ● | ● | · |  |  |
| pied flycatcher |  |  |  |  | ● | ● | ● | ◐ |  |  |  |  |
| wood pigeon |  |  | · | ● | ● | ● | ● | ● | ● | ◐ |  |  |
| redstart |  |  |  |  | ● | ● | ● | ● |  |  |  |  |
| greenfinch | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● |
| house martin |  |  |  |  | ◐ | ● | ● | ● | · |  |  |  |
| common gull | ◐ | ◐ | ◐ | ● | ● | ● | ● | ● | ● | ◐ | ◐ | ◐ |
| yellowhammer | ◐ | ◐ | ◐ | ● | ● | ● | ● | ● | ● | ● | ◐ | ◐ |
| jackdaw | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● |
| great black-backed gull | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● |

Jæren:

| | J | F | M | A | M | J | J | A | S | O | N | D |
|---|---|---|---|---|---|---|---|---|---|---|---|---|
| willow warbler |  |  |  |  | ● | ● | ● | ● | · |  |  |  |
| brambling |  |  |  |  |  |  |  |  | ● | ◐ |  |  |
| meadow pipit |  |  |  | ● | ● | ● | ● | ● | ● | · |  |  |
| robin |  |  |  | ● | ● | ● | ● | ● | ● | · |  |  |
| blackbird | ◐ | ◐ | · | ● | ● | ● | ● | ● | ● | ◐ | ◐ | ◐ |
| siskin | ● | ● | ● | ● | ● | ● | ● | ● | ● | · | ● | ● |
| redpoll | ● | ● | ● | ◐ | ◐ | ◐ | ◐ | ◐ | ◐ | · | ● | ● |
| song thrush |  |  |  | ● | ● | ● | ● | ● | ● | · |  |  |
| willow tit | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● |
| blue tit | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● |
| dunnock |  |  |  | ● | ● | ● | ● | ● | ● | · |  |  |
| wren | · | · | · | ● | ● | ● | ● | ● | ● | · | · | · |
| pied flycatcher |  |  |  |  | ● | ● | ● | ● |  |  |  |  |
| wheatear |  |  |  | ● | ● | ● | ● | ● | ◐ |  |  |  |
| wood pigeon |  |  |  | ● | ● | ● | ● | ● | ● | · |  |  |
| redstart |  |  |  |  | ● | ● | ● | ● | · |  |  |  |
| greenfinch | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● |
| house martin |  |  |  |  | ● | ● | ● | ● | · |  |  |  |
| common gull | ◐ | ◐ | ◐ | ● | ● | ● | ● | ● | ● | ◐ | ◐ | ◐ |
| yellowhammer | ◐ | ◐ | ● | ● | ● | ● | ● | ● | ● | ● | ◐ | ◐ |
| jackdaw | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● |
| great black-backed gull | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● |

Lofoten:

| | J | F | M | A | M | J | J | A | S | O | N | D |
|---|---|---|---|---|---|---|---|---|---|---|---|---|
| willow warbler |  |  |  |  | ◐ | ● | ● | ● |  |  |  |  |
| brambling |  |  |  |  | ● | ● | ● | ● | ◐ |  |  |  |
| meadow pipit |  |  |  |  | ● | ● | ● | ● | ◐ |  |  |  |
| robin |  |  |  |  | ● | ● | ● | ● | ● |  |  |  |
| blackbird |  |  |  |  | ● | ● | ● | ● | ● | · |  |  |
| redpoll | ◐ | ◐ | ◐ | ◐ | ● | ● | ● | ● | ● |  | ◐ | ◐ |
| song thrush |  |  |  |  | ● | ● | ● | ● | · |  |  |  |
| willow tit | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● |
| blue tit | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● |
| dunnock |  |  |  |  | ● | ● | ● | ● | ◐ |  |  |  |
| pied flycatcher |  |  |  |  | ◐ | ● | ● | ◐ |  |  |  |  |
| wheatear |  |  |  |  | ● | ● | ● | ● | · |  |  |  |
| bluethroat |  |  |  |  | · | ● | ● | ● |  |  |  |  |
| redstart |  |  |  |  | · | ● | ● | ● |  |  |  |  |
| greenfinch | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● |
| house martin |  |  |  |  |  | ● | ● | ● |  |  |  |  |
| common gull | · | · | · | ◐ | ● | ● | ● | ● | ● | · | · | · |
| great black-backed gull | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● |

Finnmark coast:

| | J | F | M | A | M | J | J | A | S | O | N | D |
|---|---|---|---|---|---|---|---|---|---|---|---|---|
| willow warbler |  |  |  |  | · | ● | ● | ◐ |  |  |  |  |
| brambling |  |  |  |  | ● | ● | ● | ● | ◐ |  |  |  |
| meadow pipit |  |  |  |  | ● | ● | ● | ● | ◐ |  |  |  |
| redpoll | · | · | · | · | ● | ● | ● | ● | ◐ | · | · | · |
| willow tit | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● |
| dunnock |  |  |  |  | ● | ● | ● | ● | ◐ |  |  |  |
| pied flycatcher |  |  |  |  |  | ● | ● | ◐ |  |  |  |  |
| wheatear |  |  |  |  | ◐ | ● | ● | ● |  |  |  |  |
| bluethroat |  |  |  |  |  | ● | ● | ● |  |  |  |  |
| redstart |  |  |  |  |  | ● | ● | ● |  |  |  |  |
| house martin |  |  |  |  |  | ● | ● | ● |  |  |  |  |
| common gull | · | · | · | ◐ | ● | ● | ● | ● | ● | · | · | · |
| great black-backed gull | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● |

Dovrefjell:

| | J | F | M | A | M | J | J | A | S | O | N | D |
|---|---|---|---|---|---|---|---|---|---|---|---|---|
| willow warbler |  |  |  |  | · | ● | ● | ◐ |  |  |  |  |
| brambling |  |  |  |  | ● | ● | ● | ● | ◐ |  |  |  |
| meadow pipit |  |  |  |  | ● | ● | ● | ● | ◐ |  |  |  |
| robin |  |  |  |  | ● | ● | ● | ● | ◐ |  |  |  |
| blackbird |  |  |  |  | ● | ● | ● | ● | ◐ | · |  |  |
| siskin | ● | ● | ● | ● | ◐ | ◐ | ◐ | ◐ | ◐ |  | ● | ● |
| redpoll | · | · | · | · | ● | ● | ● | ● | ◐ |  | · | · |
| song thrush |  |  |  |  | ● | ● | ● | ● | · |  |  |  |
| willow tit | ◐ | ◐ | ◐ | ◐ | ● | ● | ● | ● | ● | ● | ◐ | ◐ |
| dunnock |  |  |  |  | ● | ● | ● | ● | ◐ |  |  |  |
| wren |  |  |  |  | ● | ● | ● | ● | ◐ |  |  |  |
| pied flycatcher |  |  |  |  | · | ● | ● | ◐ |  |  |  |  |
| wheatear |  |  |  |  | ● | ● | ● | ● |  |  |  |  |
| bluethroat |  |  |  |  | ◐ | ● | ● | ● |  |  |  |  |
| wood pigeon |  |  |  |  | ● | ● | ● | ● | ◐ |  |  |  |
| redstart |  |  |  |  | · | ● | ● | ● |  |  |  |  |
| house martin |  |  |  |  |  | ● | ● | ● |  |  |  |  |

## Review
- EditMode suite on the code of this patch: 1 822 tests, 1 819 passed, 0 failed, 3 skipped (the measured-roof probe; two that need newer layers in the old data folder).
- `-previewBirds` in the editor on `rel4-data`, all fault counts 0: Oslo Kjelsås June and January, Varhaug on Jæren June and January, Vardø June and October, Dovrefjell June and
  January (×6–8 rates), Levanger 1 October.
- In June and January the older species that keep their groups stand where they stood, to the bit (`CommonBirdsShareTheGroupsThereWere`, and the two reference sums of this morning).
- Found in the pictures and fixed: the closed wing of one side was lit from behind (black in the sun) on all models of this morning; winter flocks made January in a village as full as June.
- Cost: update and pose 0.09–0.40 ms a frame in the editor at the raised rates, on a busy machine. The same caps and 64 models. Draw calls at normal rates (simulated): the same inland, +0.4 to
  +2.4 on average on the coast in summer (three gulls; Vardø 9 → 11.4), which NEAR saves one gull of.
- Known: gulls stand in woods within 300 m of the sea (an old rule); in bare winter trees a small bird can sit a little beside the twig.
- Not checked: a web build, WebGPU, a phone, frame time in the browser; pictures at normal rates. A small bird is 3–6 pixels at 15 m on a 720-line picture.
- Part 2, the new look: suite 1 822 tests, 1 819 passed, 0 failed, 3 skipped; every species before and after on one sheet with the game's material, looked at; the eagles, kestrel, heron and
  crane were too short from bill to tail at first (the size test). 106–154 vertices, 132–156 triangles (before about 35); 345 models would be 1.7 MB, 64 are kept (about 0.35 MB).
  Not yet seen in the running game, only on the sheets.
