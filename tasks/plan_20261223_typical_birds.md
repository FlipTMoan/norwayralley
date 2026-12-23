# Plan 2026-12-23 (night): 33 more birds typical of Norway

Owner (2026-12-23): "Keep adding typical norwegian bird species...". On top of plan_20261223_common_birds (the 25 common birds and the new look). 66 species before, 99 now.

## The choice
Ranked by what someone driving in Norway would see or know, each landscape and season served; from general knowledge, not from a register. Kept to birds that can be told from the others by
shape, colour, place or behaviour.
| Landscape | Taken |
|---|---|
| Coast, fjord | guillemot (lomvi), black guillemot (teist), gannet (havsule), red-breasted merganser (siland), velvet scoter (sjøorre), shelduck (gravand), turnstone (steinvender); winter: purple sandpiper (fjæreplytt) |
| Lakes, rivers | dipper (fossekall, the national bird), osprey (fiskeørn), goosander (laksand), red-throated diver (smålom), tufted duck (toppand), wigeon (brunnakke), black-headed gull (hettemåke) |
| Fell | rough-legged buzzard (fjellvåk), long-tailed skua (fjelljo), dotterel (boltit), ring ouzel (ringtrost) |
| Woods | black woodpecker (svartspett), great spotted woodpecker (flaggspett), crossbill (grankorsnebb), jay (nøtteskrike), Siberian jay (lavskrike), hawk owl (haukugle), goshawk (hønsehauk), nuthatch (spettmeis), cuckoo (gjøk) |
| Farmland, the south, towns | common buzzard (musvåk), redshank (rødstilk), mute swan (knoppsvane), Canada goose (kanadagås), barnacle goose (hvitkinngås) |

Left out:
- Taken already: yellowhammer, jackdaw, bluethroat and the rest of the 25.
- Look-alikes from a car: razorbill (guillemot), shag (cormorant), common scoter (velvet scoter), teal, common tern (arctic tern), lesser black-backed gull, rock ptarmigan (willow ptarmigan), hazel
  grouse, dunlin (purple sandpiper), collared dove (pigeon), rook (few, and a crow from a car), sparrowhawk (goshawk).
- Hardly ever seen by day or from a road: tawny owl, corncrake, treecreeper, nutcracker, lapland bunting, red-necked phalarope, snipe on the ground; the skylark is a speck high up, and there is no bird sound.

## How
- [x] Shares of the older species' groups, as the 25 (`BirdRules.Kinship`, `Share`); the dipper has a small rate of its own (0.2 per km² at the edge of fresh water)
- [x] Seasons by latitude and height for the visitors; gannets, guillemots by their cliffs; barnacle geese in the Oslofjord's parks and on Helgeland 20 April – 21 May
- [x] Buzzards, osprey and goshawk circle on spread wings; the rough-legged buzzard hovers; gannets and guillemots over open water only
- [x] Models in `BirdModels`
- [x] Gulls no longer stand in woods by the sea; birds in broadleaf trees sit closer to the stem
- [x] Suite, sheets, survey, pictures

## Totals per km², before → after
25 places × 12 months, on the 15th: groups are the same everywhere (at most 0.000 apart; a cell at the edge of fresh water, none among these, has 0.2 more: the dipper). Birds change with the flock sizes:

| place | groups Jan | groups Jun | groups Oct | birds Jan | birds Jun | birds Oct |
|---|---|---|---|---|---|---|
| Oslo, city (fjord 800 m) | 20.0 → 20.0 | 24.5 → 24.5 | 20.4 → 20.4 | 110 → 110 | 106 → 110 | 101 → 104 |
| Oslo, town gardens | 24.0 → 24.0 | 38.4 → 38.4 | 24.3 → 24.3 | 86 → 85 | 102 → 102 | 82 → 81 |
| Oslo, forest | 2.7 → 2.7 | 19.1 → 19.1 | 5.0 → 5.0 | 7 → 7 | 33 → 34 | 15 → 15 |
| Oslo, farm | 13.0 → 13.0 | 35.7 → 35.7 | 19.1 → 19.1 | 54 → 54 | 108 → 108 | 87 → 87 |
| Oslo, lake | 6.2 → 6.2 | 8.3 → 8.3 | 5.8 → 5.8 | 53 → 51 | 32 → 34 | 24 → 24 |
| Oslo, fjord | 20.7 → 20.7 | 23.5 → 23.5 | 22.8 → 22.8 | 134 → 131 | 130 → 128 | 134 → 129 |
| Jæren, farm | 13.3 → 13.3 | 37.1 → 37.1 | 20.7 → 20.7 | 61 → 61 | 112 → 113 | 107 → 107 |
| Jæren, shore | 14.3 → 14.3 | 28.2 → 28.2 | 20.4 → 20.4 | 69 → 73 | 99 → 101 | 106 → 108 |
| Jæren, town | 24.2 → 24.2 | 38.6 → 38.6 | 25.3 → 25.3 | 93 → 92 | 103 → 103 | 87 → 86 |
| Jæren, sea | 20.7 → 20.7 | 23.5 → 23.5 | 22.8 → 22.8 | 134 → 131 | 130 → 127 | 135 → 130 |
| Lofoten, town shore | 36.1 → 36.1 | 57.1 → 57.1 | 39.3 → 39.3 | 139 → 142 | 184 → 184 | 158 → 162 |
| Lofoten, shore | 13.9 → 13.9 | 27.8 → 27.8 | 18.8 → 18.8 | 69 → 72 | 98 → 98 | 98 → 102 |
| Lofoten, sea | 21.2 → 21.2 | 24.5 → 24.5 | 23.5 → 23.5 | 142 → 138 | 135 → 127 | 142 → 136 |
| Lofoten, mountain | 3.8 → 3.8 | 5.6 → 5.6 | 3.8 → 3.8 | 18 → 18 | 19 → 19 | 14 → 14 |
| Værøy, sea by the puffin cliff | 21.2 → 21.2 | 30.8 → 30.8 | 23.4 → 23.4 | 142 → 138 | 183 → 173 | 141 → 135 |
| Finnmark coast, town shore (Vardø) | 35.3 → 35.3 | 58.8 → 58.8 | 36.4 → 36.4 | 136 → 139 | 201 → 201 | 155 → 159 |
| Finnmark coast, open heath | 4.5 → 4.5 | 12.4 → 12.4 | 5.3 → 5.3 | 14 → 14 | 31 → 31 | 25 → 25 |
| Finnmark coast, sea (Vardø) | 21.2 → 21.2 | 30.0 → 30.0 | 21.1 → 21.1 | 142 → 138 | 178 → 167 | 140 → 135 |
| Finnmark coast, inland birch (Karasjok) | 2.6 → 2.6 | 18.9 → 18.9 | 2.8 → 2.8 | 6 → 6 | 38 → 38 | 10 → 9 |
| Dovrefjell, mountain | 1.4 → 1.4 | 2.9 → 2.9 | 1.4 → 1.4 | 9 → 9 | 7 → 7 | 6 → 6 |
| Dovrefjell, birch forest | 2.9 → 2.9 | 19.2 → 19.2 | 4.7 → 4.7 | 10 → 10 | 36 → 36 | 12 → 11 |
| Dovrefjell, bog | 2.8 → 2.8 | 9.9 → 9.9 | 4.3 → 4.3 | 10 → 10 | 22 → 22 | 17 → 17 |
| Dovrefjell, lake | 6.2 → 6.2 | 9.2 → 9.2 | 5.6 → 5.6 | 53 → 51 | 35 → 38 | 20 → 21 |
| Trøndelag, farm | 13.0 → 13.0 | 36.3 → 36.3 | 19.0 → 19.0 | 52 → 52 | 111 → 112 | 95 → 95 |
| Trøndelag, forest | 2.7 → 2.7 | 19.1 → 19.0 | 4.9 → 4.9 | 7 → 7 | 34 → 34 | 14 → 14 |

## The 33 by month (● near full numbers there, ◐ some, · few; the best habitat of the place)

Oslo:

| | J | F | M | A | M | J | J | A | S | O | N | D |
|---|---|---|---|---|---|---|---|---|---|---|---|---|
| common guillemot | ● | ● | ● |  |  |  |  |  |  |  | ● | ● |
| black guillemot | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● |
| red-breasted merganser | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● |
| velvet scoter | ● | ● | ● | · | · | · | · | · | · | · | ● | ● |
| barnacle goose |  |  |  | ● | ● | ● | ● | ● | ● | ● |  |  |
| canada goose |  |  | ◐ | ● | ● | ● | ● | ● | ● | · |  |  |
| mute swan | ● | ● | ● | ● | ◐ | ◐ | ◐ | ◐ | ◐ | ● | ● | ● |
| osprey |  |  |  | ◐ | ● | ● | ● | ● | · |  |  |  |
| goosander | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● |
| red-throated diver |  |  |  |  | ● | ● | ● | ● | · |  |  |  |
| tufted duck |  |  |  | ◐ | ● | ● | ● | ● | ● | ◐ |  |  |
| wigeon |  |  |  | · | ● | ● | ● | ● | ● | ◐ |  |  |
| black-headed gull |  |  |  | ● | ● | ● | ● | ● | ◐ |  |  |  |
| black woodpecker | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● |
| great spotted woodpecker | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● |
| crossbill | ◐ | ◐ | ◐ | ● | ● | ● | ● | ● | ● | ● | ◐ | ◐ |
| jay | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● |
| goshawk | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● |
| nuthatch | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● |
| common buzzard |  |  |  | ◐ | ● | ● | ● | ● | ◐ |  |  |  |
| cuckoo |  |  |  |  | ● | ● | ● |  |  |  |  |  |

Jæren:

| | J | F | M | A | M | J | J | A | S | O | N | D |
|---|---|---|---|---|---|---|---|---|---|---|---|---|
| common guillemot | ● | ● | ● |  |  |  |  |  |  |  | ● | ● |
| black guillemot | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● |
| northern gannet |  | · | ● | ● | ● | ● | ● | ● | ● | ◐ |  |  |
| purple sandpiper | ● | ● | ● | ● |  |  |  |  |  | ● | ● | ● |
| turnstone |  |  |  |  | ● | ● | ● | ● | · |  |  |  |
| red-breasted merganser | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● |
| velvet scoter | ● | ● | ● | · | · | · | · | · | · | · | ● | ● |
| shelduck |  |  | ● | ● | ● | ● | ● | ◐ |  |  |  |  |
| canada goose |  |  | ● | ● | ● | ● | ● | ● | ● | ◐ |  |  |
| mute swan | ● | ● | ● | ● | ◐ | ◐ | ◐ | ◐ | ◐ | ● | ● | ● |
| goosander | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● |
| wigeon |  |  |  | ● | ● | ● | ● | ● | ● | ◐ |  |  |
| black-headed gull |  |  | ◐ | ● | ● | ● | ● | ● | ◐ |  |  |  |
| great spotted woodpecker | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● |
| nuthatch | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● |
| common buzzard |  |  |  | ● | ● | ● | ● | ● | ● |  |  |  |
| cuckoo |  |  |  |  | ● | ● | ● |  |  |  |  |  |
| redshank |  |  |  | ● | ● | ● | ● | ◐ |  |  |  |  |

Lofoten:

| | J | F | M | A | M | J | J | A | S | O | N | D |
|---|---|---|---|---|---|---|---|---|---|---|---|---|
| common guillemot | ● | ● | ● | ● |  |  |  |  |  |  | ● | ● |
| black guillemot | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● |
| northern gannet |  |  | ◐ | ● | ● | ● | ● | ● | ● | ◐ |  |  |
| purple sandpiper | ● | ● | ● | ● | · |  |  |  |  | ● | ● | ● |
| turnstone |  |  |  |  | ● | ● | ● | ◐ | · |  |  |  |
| red-breasted merganser | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● |
| velvet scoter | ● | ● | ● | ● | · | · | · | · | · | · | ● | ● |
| barnacle goose |  |  |  |  | ● |  |  |  |  |  |  |  |
| goosander | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● |
| wigeon |  |  |  |  | ● | ● | ● | ● | ● | ◐ |  |  |
| ring ouzel |  |  |  |  | ◐ | ● | ● | ● | · |  |  |  |
| rough-legged buzzard |  |  |  |  | ● | ● | ● | ● | ◐ |  |  |  |
| long-tailed skua |  |  |  |  |  | ● | ● | ◐ |  |  |  |  |
| great spotted woodpecker | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● |
| cuckoo |  |  |  |  | · | ● | ● |  |  |  |  |  |
| redshank |  |  |  |  | ● | ● | ● | ◐ |  |  |  |  |

Finnmark coast:

| | J | F | M | A | M | J | J | A | S | O | N | D |
|---|---|---|---|---|---|---|---|---|---|---|---|---|
| common guillemot | ◐ | ◐ | ◐ | ◐ | ● | ● | ● | ● |  | ◐ | ◐ | ◐ |
| black guillemot | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● |
| northern gannet |  |  | ◐ | ● | ● | ● | ● | ● | ● | · |  |  |
| purple sandpiper | ● | ● | ● | ● | ◐ |  |  |  | · | ● | ● | ● |
| turnstone |  |  |  |  | ● | ● | ● | ◐ |  |  |  |  |
| red-breasted merganser | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● |
| velvet scoter | ● | ● | ● | ● | · | · | · | · | · | ● | ● | ● |
| goosander | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● |
| wigeon |  |  |  |  | ● | ● | ● | ● | ● | ◐ |  |  |
| rough-legged buzzard |  |  |  |  | ● | ● | ● | ● | · |  |  |  |
| great spotted woodpecker | ◐ | ◐ | ◐ | ◐ | ● | ● | ● | ● | ● | ◐ | ◐ | ◐ |
| siberian jay | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● |
| goshawk | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● |
| hawk owl | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● |
| cuckoo |  |  |  |  |  | ● | ● |  |  |  |  |  |
| redshank |  |  |  |  | ● | ● | ● | ◐ |  |  |  |  |

Dovrefjell:

| | J | F | M | A | M | J | J | A | S | O | N | D |
|---|---|---|---|---|---|---|---|---|---|---|---|---|
| canada goose |  |  |  | ● | ● | ● | ● | ● | ◐ |  |  |  |
| goosander | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● |
| red-throated diver |  |  |  |  |  | ● | ● | ● |  |  |  |  |
| tufted duck |  |  |  |  | ● | ● | ● | ● | ● | ◐ |  |  |
| wigeon |  |  |  |  | ● | ● | ● | ● | ● | ◐ |  |  |
| ring ouzel |  |  |  |  | ● | ● | ● | ● | ◐ |  |  |  |
| rough-legged buzzard |  |  |  |  | ● | ● | ● | ● | · |  |  |  |
| long-tailed skua |  |  |  |  |  | ● | ● | ◐ |  |  |  |  |
| black woodpecker | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● |
| great spotted woodpecker | ◐ | ◐ | ◐ | ◐ | ● | ● | ● | ● | ● | ● | ◐ | ◐ |
| siberian jay | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● |
| goshawk | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● |
| hawk owl | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● |
| cuckoo |  |  |  |  | · | ● | ● |  |  |  |  |  |

## Review
- EditMode suite: 1 825 tests, 1 822 passed, 0 failed, 3 skipped (the same three as before).
- `-previewBirds` in the editor on `rel4-data`, all fault counts 0: Oslo harbour January (×8) and June (×8 and ×1), Hamar June and January (×10), Dovrefjell June and January (×12),
  Runde June and January (×8 and ×1; in a bird sanctuary), Vardø June and November (×8).
- The older species that keep their groups stand where they stood in June and January; draw calls at normal rates as with the 25 (simulated, within 0.3).
- Update and pose 0.10–0.45 ms a frame in the editor on a busy machine (one run of 1.54 ms at Runde in January was 0.45 ms when repeated).
- 510 models if all were built, 64 are kept, as before (about 0.35 MB).
- Seen in pictures: guillemot, black guillemot, merganser, velvet scoter, shelduck, black-headed gull, jay, redshank, rough-legged buzzard, hawk owl, wigeon, goosander, Siberian jay, mute swan. The others on their
  sheets, their rules tested.
- At normal rates a driver meets few birds: round the car in an Oslo street in June 2 were drawn, in Vardø 29. A hundred species at the same total are seldom seen in one drive.
- Known: a bird in a bare winter tree can sit a little beside the twig; birds do not know the boats.
- Not checked: a web build, WebGPU, a phone, frame time in the browser.
