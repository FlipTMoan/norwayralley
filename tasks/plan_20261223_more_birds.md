# Plan 2026-12-23 (late evening): 51 more birds, 150 species

Owner (2026-12-23): "If the birds are not too resource hungry make 50 more species", then "Make it 150 species. Also the user should be able to click on birds and mammals and see their
name." On top of plan_20261223_typical_birds: 99 species before, 150 now. The clicking is another piece of work; this one gives it the names (`BirdNames`).

## The cost, before anything was built
A bird costs a place in the draw cap (160, phone 70) and a flock of one kind in one wing pose costs a draw call. The number of birds and groups does not change, so more species cost only where
two flocks that were one kind are two kinds now. Counted before (99 species) and after:

| | before (99 species) | after (150) | gate |
|---|---|---|---|
| Birds and groups per km² | – | the same groups; birds within a tenth, mostly a little fewer | the same |
| Draw cap, birds | 160, phone 70, half with QUALITY's full-birds step | the same | the same |
| Models kept in memory | at most 64 | at most 64 | 64 |
| Mesh memory | 5.5 KB a model, 64 kept: 0.35 MB (all 510: 2.7 MB) | the same for 64 (all 765 would be about 4.2 MB) | 0.35 MB |
| Building a model when a species first appears | 0.5–0.7 ms on average on a very busy machine, all of a new place in one frame | 0.12–0.16 ms on average for all 765 on a quieter machine; single ones to 0.9 ms in the best run, 3–6 ms in others, another model each time (the machine, not the model); nothing new is started in a frame after 0.7 ms | no hitch over 2 ms |
| Update and pose, a frame in the editor | Oslo 0.13 ms (37 birds, 10 draw calls), Vardø 0.35 ms (29 birds, 7 draw calls), on a very busy machine | Oslo 0.09 ms (37 birds, 11 draw calls), Vardø 0.09 ms (29 birds, 8 draw calls), on a quieter one | not slower |
| Frame time | not measurable today: 78 ms with birds and 118 ms without at Vardø, other work on the machine | not measured | 2 %: **open** |

Draw calls a frame of all birds at normal rates (simulated, 600 stands each; mean, and in brackets the 95th percentile):

| place | Jan | Apr | Jun | Oct | Dec |
|---|---|---|---|---|---|
| Oslo: town gardens + town gardens | 1.2 → 1.2 (3 → 3) | 1.9 → 2.0 (5 → 5) | 2.1 → 2.1 (5 → 5) | 1.6 → 1.6 (4 → 4) | 1.2 → 1.3 (4 → 4) |
| Oslo: city (fjord 800 m) + fjord | 5.5 → 5.5 (10 → 10) | 6.7 → 6.9 (12 → 12) | 6.8 → 7.0 (12 → 13) | 6.2 → 6.2 (11 → 11) | 5.6 → 5.6 (10 → 10) |
| Jæren: farm + shore | 3.5 → 3.5 (7 → 7) | 5.9 → 5.9 (11 → 11) | 6.0 → 6.0 (11 → 11) | 4.7 → 4.7 (9 → 9) | 3.5 → 3.5 (8 → 8) |
| Lofoten: town shore + sea | 6.8 → 6.9 (11 → 12) | 8.5 → 8.6 (14 → 14) | 9.9 → 10.0 (15 → 16) | 7.1 → 7.1 (11 → 12) | 7.0 → 7.1 (12 → 12) |
| Finnmark coast: town shore (Vardø) + sea (Vardø) | 6.8 → 7.0 (11 → 12) | 10.0 → 10.2 (16 → 16) | 11.7 → 11.8 (18 → 18) | 7.2 → 7.3 (11 → 12) | 7.0 → 7.2 (12 → 12) |
| Oslo: forest + lake | 1.0 → 1.0 (3 → 3) | 2.0 → 1.9 (5 → 5) | 1.5 → 1.5 (4 → 4) | 0.9 → 0.9 (3 → 3) | 1.1 → 1.0 (3 → 3) |
| Dovrefjell: mountain + bog | 0.2 → 0.2 (1 → 1) | 0.3 → 0.3 (1 → 1) | 0.5 → 0.5 (2 → 2) | 0.3 → 0.3 (1 → 1) | 0.2 → 0.2 (1 → 1) |
| Dovrefjell: lake + bog | 1.5 → 1.5 (4 → 4) | 2.5 → 2.5 (6 → 6) | 2.4 → 2.2 (5 → 5) | 1.3 → 1.3 (4 → 3) | 1.4 → 1.5 (4 → 4) |
| Oslo: lake + farm | 1.7 → 1.7 (4 → 4) | 3.3 → 3.3 (7 → 7) | 2.5 → 2.5 (6 → 6) | 1.6 → 1.6 (4 → 4) | 1.6 → 1.6 (4 → 4) |
| Jæren: farm + farm | 1.1 → 1.1 (3 → 3) | 3.3 → 3.3 (7 → 7) | 3.3 → 3.3 (7 → 7) | 2.1 → 2.1 (5 → 5) | 1.1 → 1.1 (3 → 3) |
| Trøndelag: farm + forest | 0.8 → 0.9 (3 → 3) | 2.9 → 2.9 (7 → 7) | 2.4 → 2.5 (6 → 6) | 1.3 → 1.4 (4 → 4) | 0.9 → 0.9 (3 → 3) |
| Værøy: sea by the puffin cliff + sea by the puffin cliff | 7.4 → 7.8 (11 → 13) | 11.8 → 12.2 (18 → 19) | 12.6 → 13.1 (19 → 20) | 7.6 → 8.0 (11 → 13) | 7.5 → 8.0 (11 → 12) |
| Finnmark coast: open heath + sea (Vardø) | 4.6 → 4.6 (8 → 9) | 6.1 → 6.2 (12 → 12) | 7.0 → 7.1 (13 → 13) | 4.8 → 4.8 (9 → 9) | 4.7 → 4.7 (9 → 9) |
| Finnmark coast: inland birch (Karasjok) + inland birch (Karasjok) | 0.2 → 0.2 (1 → 1) | 0.2 → 0.2 (1 → 1) | 0.5 → 0.5 (2 → 2) | 0.2 → 0.2 (1 → 1) | 0.2 → 0.2 (1 → 1) |

Largest rise: 0.5 on average, 2 at the 95th percentile (the gate was 5).

## The choice
From general knowledge of Norway's birds, **not from a register or a count**; the rates give the order of magnitude. No rarities. Species that are sensitive to disturbance are in their
general landscape only, as the rules have it for every bird (never a known place).
| Landscape | Taken |
|---|---|
| Coast, all year | razorbill (alke), shag (toppskarv), common scoter (svartand), fulmar (havhest) |
| Coast, spring and summer | common tern (makrellterne), lesser black-backed gull (sildemåke), Arctic skua (tyvjo), ringed plover (sandlo), rock pipit (skjærpiplerke); on the way: dunlin (myrsnipe), brent goose (ringgås) |
| Coast, winter | little auk (alkekonge), king eider (praktærfugl), glaucous gull (polarmåke), great northern diver (islom) |
| Lakes, brooks | teal (krikkand), great crested grebe (toppdykker), Slavonian grebe (horndykker), coot (sothøne), moorhen (sivhøne), red-necked phalarope (svømmesnipe), grey wagtail (vintererle), greenshank (gluttsnipe), sand martin (sandsvale) |
| Fell, bog, heath | rock ptarmigan (fjellrype), Lapland bunting (lappspurv), short-eared owl (jordugle), snipe (enkeltbekkasin), whimbrel (småspove), reed bunting (sivspurv), yellow wagtail (gulerle), whinchat (buskskvett), great grey shrike (varsler) |
| Woods | hazel grouse (jerpe), treecreeper (trekryper), nutcracker (nøttekråke), crested tit (toppmeis), long-tailed tit (stjertmeis), green woodpecker (grønnspett), blackcap (munk), spotted flycatcher (grå fluesnapper), woodcock (rugde), tawny owl (kattugle) |
| Farms, gardens | skylark (sanglerke), rook (kornkråke), collared dove (tyrkerdue), tree sparrow (pilfink), goldfinch (stillits), linnet (tornirisk), sparrowhawk (spurvehauk), peregrine (vandrefalk, coast) |

**Doubtful** (regular in Norway, but the place or the number is a guess): rook (its colonies: only the inner Trondheimsfjord and Hedmarken are in), brent goose (two weeks in May and three in September
along the west coast), collared dove (how far it still lives north of the Oslofjord), great northern diver and king eider (numbers), short-eared owl (depends on the vole year; here the same every year),
Slavonian grebe (Trøndelag to Troms), nutcracker in the inland south-east.

What a driver can tell them by, where they are like another: the razorbill's deep bill and pure black; the shag's slim neck and tuft, no white cheek; the common scoter all black with a yellow bill;
the common tern's dark wing tips, short streamers, orange bill; the lesser black-backed gull's yellow legs and smaller size; the rock ptarmigan grey, not rust, and only high up; the dunlin's black belly;
the collared dove's cream colour and white tail end; the rook's bare grey bill; the sparrowhawk's small size and rust breast. Behaviour: the skylark hangs singing over its field, the treecreeper
climbs the trunk, the phalarope spins on the water, the woodcock flies over the woods at dusk only and the tawny owl is out at dusk only, the short-eared owl quarters low by day, the snipe flies high over the bog.

Left out: chiffchaff, garden warbler, marsh tit, coal tit, tree pipit, twite, mistle thrush (like one of the others from a car); merlin, hen harrier, great skua, three-toed woodpecker, knot, bar-tailed godwit,
wood sandpiper, pine grosbeak, pheasant (next in line); eagle owl, gyrfalcon, lesser white-fronted goose, corncrake, great snipe, Steller's eider (sensitive or few: not worth a hint of a place).

## How
- [x] Names: `BirdNames.Of(species)` → (Norwegian, English) for all; `BirdRules.Name` reads it; test: none missing, none twice
- [x] Shares of the older species' groups (`BirdRules.Kinship`, `Share`), with new hosts: cormorant, Arctic tern, white ptarmigan, black grouse, capercaillie, magpie, dipper, common sandpiper, curlew
- [x] Seasons by latitude and height; winter visitors to the north's sea
- [x] Models in `BirdModels`, 106–154 vertices
- [x] A new place builds its models over some frames: no more once 0.7 ms has been spent in a frame (`BirdLayer.BuildMs`)
- [x] NEAR (phones): the lesser black-backed gull is drawn as a small great black-backed one, the glaucous gull as a herring gull, no draw calls of their own
- [x] Unity: suite, sheets, survey, pictures

## Totals per km², before → after
25 places × 12 months, on the 15th: groups are the same everywhere (at most 0.000 apart). Birds change with the flock sizes:

| place | groups Jan | groups Jun | groups Oct | birds Jan | birds Jun | birds Oct |
|---|---|---|---|---|---|---|
| Oslo, city (fjord 800 m) | 20.0 → 20.0 | 24.5 → 24.5 | 20.4 → 20.4 | 110 → 108 | 110 → 108 | 104 → 102 |
| Oslo, town gardens | 24.0 → 24.0 | 38.4 → 38.4 | 24.3 → 24.3 | 85 → 87 | 102 → 100 | 81 → 81 |
| Oslo, forest | 2.7 → 2.7 | 19.1 → 19.1 | 5.0 → 5.0 | 7 → 7 | 34 → 32 | 15 → 15 |
| Oslo, farm | 13.0 → 13.0 | 35.7 → 35.7 | 19.1 → 19.1 | 54 → 55 | 108 → 103 | 87 → 83 |
| Oslo, lake | 6.2 → 6.2 | 8.3 → 8.3 | 5.8 → 5.8 | 51 → 51 | 34 → 35 | 24 → 24 |
| Oslo, fjord | 20.7 → 20.7 | 23.5 → 23.5 | 22.8 → 22.8 | 131 → 131 | 128 → 122 | 129 → 129 |
| Jæren, farm | 13.3 → 13.3 | 37.1 → 37.1 | 20.7 → 20.7 | 61 → 62 | 113 → 108 | 107 → 103 |
| Jæren, shore | 14.3 → 14.3 | 28.2 → 28.2 | 20.4 → 20.4 | 73 → 73 | 101 → 96 | 108 → 108 |
| Jæren, town | 24.2 → 24.2 | 38.6 → 38.6 | 25.3 → 25.3 | 92 → 93 | 103 → 101 | 86 → 86 |
| Jæren, sea | 20.7 → 20.7 | 23.5 → 23.5 | 22.8 → 22.8 | 131 → 129 | 127 → 121 | 130 → 129 |
| Lofoten, town shore | 36.1 → 36.1 | 57.1 → 57.1 | 39.3 → 39.3 | 142 → 140 | 184 → 183 | 162 → 162 |
| Lofoten, shore | 13.9 → 13.9 | 27.8 → 27.8 | 18.8 → 18.8 | 72 → 70 | 98 → 97 | 102 → 102 |
| Lofoten, sea | 21.2 → 21.2 | 24.5 → 24.5 | 23.5 → 23.5 | 138 → 134 | 127 → 126 | 136 → 135 |
| Lofoten, mountain | 3.8 → 3.8 | 5.6 → 5.6 | 3.8 → 3.8 | 18 → 18 | 19 → 18 | 14 → 14 |
| Værøy, sea by the puffin cliff | 21.2 → 21.2 | 30.8 → 30.8 | 23.4 → 23.4 | 138 → 133 | 173 → 166 | 135 → 133 |
| Finnmark coast, town shore (Vardø) | 35.3 → 35.3 | 58.8 → 58.8 | 36.4 → 36.4 | 139 → 136 | 201 → 201 | 159 → 159 |
| Finnmark coast, open heath | 4.5 → 4.5 | 12.4 → 12.4 | 5.3 → 5.3 | 14 → 14 | 31 → 31 | 25 → 25 |
| Finnmark coast, sea (Vardø) | 21.2 → 21.2 | 30.0 → 30.0 | 21.1 → 21.1 | 138 → 132 | 167 → 161 | 135 → 133 |
| Finnmark coast, inland birch (Karasjok) | 2.6 → 2.6 | 18.9 → 18.9 | 2.8 → 2.8 | 6 → 6 | 38 → 38 | 9 → 9 |
| Dovrefjell, mountain | 1.4 → 1.4 | 2.9 → 2.9 | 1.4 → 1.4 | 9 → 9 | 7 → 6 | 6 → 6 |
| Dovrefjell, birch forest | 2.9 → 2.9 | 19.2 → 19.2 | 4.7 → 4.7 | 10 → 10 | 36 → 36 | 11 → 11 |
| Dovrefjell, bog | 2.8 → 2.8 | 9.9 → 9.9 | 4.3 → 4.3 | 10 → 10 | 22 → 21 | 17 → 17 |
| Dovrefjell, lake | 6.2 → 6.2 | 9.2 → 9.2 | 5.6 → 5.6 | 51 → 51 | 38 → 39 | 21 → 21 |
| Trøndelag, farm | 13.0 → 13.0 | 36.3 → 36.3 | 19.0 → 19.0 | 52 → 59 | 112 → 114 | 95 → 99 |
| Trøndelag, forest | 2.7 → 2.7 | 19.0 → 19.0 | 4.9 → 4.9 | 7 → 7 | 34 → 33 | 14 → 14 |

## The 51 by month (● near full numbers there, ◐ some, · few; the best habitat of the place)

Great crested and Slavonian grebe, coot, moorhen, grey wagtail and greenshank live at lakes and brooks that are not among the 25 places: see `BirdTests`.

Oslo:

| | J | F | M | A | M | J | J | A | S | O | N | D |
|---|---|---|---|---|---|---|---|---|---|---|---|---|
| razorbill | ● | ● | ● |  |  |  |  |  |  |  | ● | ● |
| European shag | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● |
| common scoter | ● | ● | ● | ◐ | ◐ | ◐ | ◐ | ◐ | ◐ | ◐ | ● | ● |
| teal |  |  |  | ◐ | ● | ● | ● | ● | ● | ◐ |  |  |
| common tern |  |  |  |  | ● | ● | ● | ◐ |  |  |  |  |
| lesser black-backed gull |  |  |  | ● | ● | ● | ● | ● | ◐ |  |  |  |
| hazel grouse | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● |
| collared dove | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● |
| sparrowhawk | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● |
| tawny owl | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● |
| treecreeper | ◐ | ◐ | ◐ | ● | ● | ● | ● | ● | ● | ● | ◐ | ◐ |
| nutcracker | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● |
| skylark |  |  |  | ◐ | ● | ● | ● | ● | ◐ |  |  |  |
| little auk | ● | ● | · |  |  |  |  |  |  |  | ● | ● |
| great northern diver | ● | ● | ● | ● | · |  |  |  |  | ◐ | ● | ● |
| whimbrel |  |  |  |  | ● | ● | ● | · |  |  |  |  |
| sand martin |  |  |  |  | ◐ | ● | ● | ● |  |  |  |  |
| short-eared owl |  |  |  | · | ● | ● | ● | ● | ◐ |  |  |  |
| peregrine falcon | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● |
| woodcock |  |  |  | ◐ | ● | ● | ● | ● | ● | ◐ |  |  |
| great grey shrike | ● | ● | ● |  |  |  |  |  |  |  | ● | ● |
| tree sparrow | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● |
| goldfinch | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● |
| linnet |  |  |  | ● | ● | ● | ● | ● | ● | · |  |  |
| whinchat |  |  |  |  | ● | ● | ● | ● |  |  |  |  |
| yellow wagtail |  |  |  |  | ● | ● | ● | ● |  |  |  |  |
| crested tit | ◐ | ◐ | ◐ | ● | ● | ● | ● | ● | ● | ● | ◐ | ◐ |
| long-tailed tit | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● |
| green woodpecker | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● |
| blackcap |  |  |  |  | ● | ● | ● | ● | ◐ |  |  |  |
| spotted flycatcher |  |  |  |  | · | ● | ● | ● |  |  |  |  |

Jæren:

| | J | F | M | A | M | J | J | A | S | O | N | D |
|---|---|---|---|---|---|---|---|---|---|---|---|---|
| razorbill | ● | ● | ● |  |  |  |  |  |  |  | ● | ● |
| European shag | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● |
| common scoter | ● | ● | ● | ◐ | ◐ | ◐ | ◐ | ◐ | ◐ | ◐ | ● | ● |
| common tern |  |  |  |  | ● | ● | ● | ◐ |  |  |  |  |
| lesser black-backed gull |  |  | ◐ | ● | ● | ● | ● | ● | ◐ |  |  |  |
| dunlin |  |  |  |  |  |  |  | ● | ● |  |  |  |
| collared dove | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● |
| sparrowhawk | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● |
| tawny owl | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● |
| nutcracker | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● |
| skylark |  |  |  | ● | ● | ● | ● | ● | ● | · |  |  |
| little auk | ● | ● |  |  |  |  |  |  |  |  | ● | ● |
| fulmar | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● |
| great northern diver | ● | ● | ● | ● |  |  |  |  |  | ◐ | ● | ● |
| ringed plover |  |  | ◐ | ● | ● | ● | ● | ● | · |  |  |  |
| rock pipit |  |  |  | ● | ● | ● | ● | ● | ◐ |  |  |  |
| brent goose |  |  |  |  |  |  |  |  | ● |  |  |  |
| whimbrel |  |  |  |  | ● | ● | ● | · |  |  |  |  |
| common snipe |  |  |  | ● | ● | ● | ● | ● | ● | · |  |  |
| sand martin |  |  |  |  | ● | ● | ● | ● |  |  |  |  |
| short-eared owl |  |  |  | ● | ● | ● | ● | ● | ◐ |  |  |  |
| peregrine falcon | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● |
| great grey shrike | ● | ● | ● |  |  |  |  |  |  |  | ● | ● |
| reed bunting |  |  |  | ● | ● | ● | ● | ● | ● | · |  |  |
| tree sparrow | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● |
| goldfinch | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● |
| linnet |  |  |  | ● | ● | ● | ● | ● | ● | · |  |  |
| whinchat |  |  |  |  | ● | ● | ● | ● | · |  |  |  |
| long-tailed tit | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● |
| green woodpecker | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● |
| blackcap |  |  |  |  | ● | ● | ● | ● | ◐ |  |  |  |
| spotted flycatcher |  |  |  |  | ● | ● | ● | ● |  |  |  |  |

Lofoten:

| | J | F | M | A | M | J | J | A | S | O | N | D |
|---|---|---|---|---|---|---|---|---|---|---|---|---|
| razorbill | ● | ● | ● | ● |  |  |  |  |  |  | ● | ● |
| European shag | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● |
| common scoter | ● | ● | ● | ● | ◐ | ◐ | ◐ | ◐ | ◐ | ◐ | ● | ● |
| lesser black-backed gull |  |  |  | ◐ | ● | ● | ● | ● | · |  |  |  |
| dunlin |  |  |  |  | · | · | · | ● | ● |  |  |  |
| sparrowhawk | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● |
| Lapland bunting |  |  |  |  | · | ● | ● | ● |  |  |  |  |
| little auk | ● | ● | · |  |  |  |  |  |  |  | ● | ● |
| Arctic skua |  |  |  |  | · | ● | ● | ◐ |  |  |  |  |
| fulmar | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● |
| glaucous gull | ● | ● | ● | ◐ |  |  |  |  |  |  | ● | ● |
| king eider | ● | ● | ● | ◐ |  |  |  |  |  |  | ● | ● |
| great northern diver | ● | ● | ● | ● | · |  |  |  |  | ◐ | ● | ● |
| ringed plover |  |  |  | ◐ | ● | ● | ● | ● | · |  |  |  |
| rock pipit |  |  |  |  | ● | ● | ● | ● | · |  |  |  |
| whimbrel |  |  |  |  | ◐ | ● | ● | · |  |  |  |  |
| common snipe |  |  |  |  | ● | ● | ● | ● | ◐ |  |  |  |
| short-eared owl |  |  |  |  | ● | ● | ● | ● | ◐ |  |  |  |
| peregrine falcon | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● |
| great grey shrike | ◐ | ◐ | ◐ | ◐ | ● | ● | ● | ● | ● | ● | ◐ | ◐ |
| reed bunting |  |  |  |  | ● | ● | ● | ● | ◐ |  |  |  |
| whinchat |  |  |  |  | · | ● | ● | ● |  |  |  |  |
| yellow wagtail |  |  |  |  | ◐ | ● | ● | ● |  |  |  |  |
| long-tailed tit | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● |
| spotted flycatcher |  |  |  |  |  | ● | ● | ● |  |  |  |  |

Finnmark coast:

| | J | F | M | A | M | J | J | A | S | O | N | D |
|---|---|---|---|---|---|---|---|---|---|---|---|---|
| razorbill | ◐ | ◐ | ◐ | ◐ | ● | ● | ● | ● |  | ◐ | ◐ | ◐ |
| European shag | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● |
| common scoter | ● | ● | ● | ● | ◐ | ◐ | ◐ | ◐ | ◐ | ● | ● | ● |
| hazel grouse | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● |
| sparrowhawk | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● |
| little auk | ● | ● | · |  |  |  |  |  |  | · | ● | ● |
| Arctic skua |  |  |  |  | · | ● | ● | ◐ |  |  |  |  |
| fulmar | ◐ | ◐ | ● | ● | ● | ● | ● | ● | ● | ◐ | ◐ | ◐ |
| glaucous gull | ● | ● | ● | ◐ |  |  |  |  |  | · | ● | ● |
| king eider | ● | ● | ● | ◐ |  |  |  |  |  | · | ● | ● |
| great northern diver | ● | ● | ● | ● | · |  |  |  |  | ● | ● | ● |
| ringed plover |  |  |  | · | ● | ● | ● | ● |  |  |  |  |
| rock pipit |  |  |  |  | ● | ● | ● | ● |  |  |  |  |
| whimbrel |  |  |  |  | · | ● | ● | · |  |  |  |  |
| common snipe |  |  |  |  | ● | ● | ● | ● | · |  |  |  |
| short-eared owl |  |  |  |  | ● | ● | ● | ● | · |  |  |  |
| peregrine falcon | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● |
| great grey shrike | ◐ | ◐ | ◐ | ◐ | ● | ● | ● | ● | ● | ◐ | ◐ | ◐ |
| reed bunting |  |  |  |  | ● | ● | ● | ● | · |  |  |  |
| yellow wagtail |  |  |  |  | · | ● | ● | ● |  |  |  |  |
| spotted flycatcher |  |  |  |  |  | ● | ● | ● |  |  |  |  |

Dovrefjell:

| | J | F | M | A | M | J | J | A | S | O | N | D |
|---|---|---|---|---|---|---|---|---|---|---|---|---|
| teal |  |  |  |  | ● | ● | ● | ● | ● | · |  |  |
| common tern |  |  |  |  |  | ● | ● | ◐ |  |  |  |  |
| rock ptarmigan | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● |
| dunlin |  |  |  |  | ◐ | ● | ● | ● |  |  |  |  |
| sparrowhawk | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● |
| treecreeper | ◐ | ◐ | ◐ | ◐ | ● | ● | ● | ● | ● | ● | ◐ | ◐ |
| Lapland bunting |  |  |  |  | ◐ | ● | ● | ● |  |  |  |  |
| red-necked phalarope |  |  |  |  |  | ● | ● | · |  |  |  |  |
| common snipe |  |  |  |  | ● | ● | ● | ● | · |  |  |  |
| sand martin |  |  |  |  | · | ● | ● | ● |  |  |  |  |
| short-eared owl |  |  |  |  | ● | ● | ● | ● | · |  |  |  |
| peregrine falcon | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● |
| woodcock |  |  |  | · | ● | ● | ● | ● | ◐ | · |  |  |
| great grey shrike | ◐ | ◐ | ◐ | ◐ | ● | ● | ● | ● | ● | ● | ◐ | ◐ |
| reed bunting |  |  |  |  | ● | ● | ● | ● | · |  |  |  |
| whinchat |  |  |  |  |  | ● | ● | ● |  |  |  |  |
| yellow wagtail |  |  |  |  | ◐ | ● | ● | ● |  |  |  |  |
| long-tailed tit | ◐ | ◐ | ◐ | ◐ | ● | ● | ● | ● | ● | ● | ◐ | ◐ |
| blackcap |  |  |  |  | · | ● | ● | ● | · |  |  |  |
| spotted flycatcher |  |  |  |  |  | ● | ● | ● |  |  |  |  |

Trøndelag:

| | J | F | M | A | M | J | J | A | S | O | N | D |
|---|---|---|---|---|---|---|---|---|---|---|---|---|
| hazel grouse | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● |
| collared dove | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● |
| rook | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● |
| sparrowhawk | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● |
| tawny owl | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● |
| treecreeper | ◐ | ◐ | ◐ | ● | ● | ● | ● | ● | ● | ● | ◐ | ◐ |
| nutcracker | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● |
| skylark |  |  |  | ◐ | ● | ● | ● | ● | ◐ |  |  |  |
| whimbrel |  |  |  |  | ● | ● | ● | · |  |  |  |  |
| sand martin |  |  |  |  | ◐ | ● | ● | ● |  |  |  |  |
| short-eared owl |  |  |  | · | ● | ● | ● | ● | ◐ |  |  |  |
| peregrine falcon | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● |
| woodcock |  |  |  | ◐ | ● | ● | ● | ● | ● | · |  |  |
| great grey shrike | ● | ● | ● |  |  |  |  |  |  |  | ● | ● |
| tree sparrow | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● |
| goldfinch | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● |
| whinchat |  |  |  |  | ◐ | ● | ● | ● |  |  |  |  |
| yellow wagtail |  |  |  |  | ● | ● | ● | ● |  |  |  |  |
| crested tit | ◐ | ◐ | ◐ | ● | ● | ● | ● | ● | ● | ● | ◐ | ◐ |
| long-tailed tit | ◐ | ◐ | ◐ | ● | ● | ● | ● | ● | ● | ● | ◐ | ◐ |
| green woodpecker | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● |
| blackcap |  |  |  |  | ● | ● | ● | ● | ◐ |  |  |  |
| spotted flycatcher |  |  |  |  |  | ● | ● | ● |  |  |  |  |

## Review
- EditMode suite on the final code: 1 913 tests, 1 910 passed, 0 failed, 3 skipped (they need map data that is not on this machine's old bundle, or a probe, as before).
- `-previewBirds` in the editor on `rel4-data`, June: Vardø and Oslo harbour at normal rates, Hamar ×10, Dovrefjell ×12: all fault counts 0. These four ran just before the last small changes of the rules
  (hazel grouse, blackcap and long-tailed tit out of the birch belt). On the final code: Oslo in January, Vardø in November and Runde in June (376 loops in the air) ×8, Hamar in January ×10: all 0.
  Of last time's places still to do with 150 species: Dovrefjell and Runde in January, Oslo and Vardø in June at ×8.
- With the 99 species the same survey found two gulls flying through something at Vardø (1.1 and 1.8 m): of the flying groups only every eighth check was done, so with 8 or 16 groups about some never had theirs.
  Each group has its turn now; the survey gives the layer the eight rounds that some seconds of driving give it, so what a loop meets in the first seconds after the map changes is not counted.
- Draw calls in the running game: Vardø 7 → 8, Oslo 10 → 11 at the same place and time; with the cap full (160 birds, ×8) 13 at Vardø, 16 at Oslo and at Runde.
- Sheets of all 51 with the game's material, looked at. Seen in the running game: rock pipit, Arctic skua, great crested grebe, moorhen, teal, rook, sand martin, hazel grouse, long-tailed tit, spotted flycatcher, blackcap,
  lesser black-backed gull, shag; in winter razorbill, common scoter, goldfinch, collared dove, glaucous gull, great northern diver. The others on their sheets only, their rules tested.
- Known: small birds in a tree in leaf are hard to see since the trees became denser, and one can sit in a gap between the branches; flocks of ducks among the new ones are drakes only.
- **Open: frame time** old against new (the gate of 2 %). Other work on the machine moved it by half: at Vardø 78 ms with birds, 118 ms without them a few minutes later. By the counts (as many birds, at most half a
  draw call more on average, pose time no higher) it should not show, but that is an inference, not a measurement. To do alone on the machine: `job.sh bench` in birds5-runs, 99 against 150.
- Not checked: a web build, WebGPU, a phone; the skylark's song flight, the treecreeper on its trunk, the spinning phalarope, the woodcock and the owl at dusk in the running game.
