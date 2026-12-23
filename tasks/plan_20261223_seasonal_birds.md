# Plan 2026-12-23: more birds, each in its season

Owner (2026-12-23): "Maybe also add more bird species reflecting seasonal changes".

Built on plan_20261217_birds and plan_20261221_reserve_wildlife (its P2: puffins at bird cliffs, stopover sites). Skills:
build-roadside-actor-system, plan-game-assets, optimize-web-frame-time, test-driving-game. Rules and dates from general ornithological
knowledge; no new data source, no downloads.

## Principles
- More species, not more birds: the draw cap (160, NEAR 70), QUALITY's half and the one multiplier (`Density`) stay; groups per km² in a
  habitat and month stay near those of before.
- The older species do not move in full season: new values at the end of the enum, a seeded stream each, and a season factor of exactly 1.
- Nothing on or through a road, bridge or building.

## Species (16) and two models
- Winter: bullfinch, bohemian waxwing (broadleaf trees in towns), long-tailed duck, goldeneye (lakes in summer).
- Spring and autumn: snow bunting (flocks; the high fell in summer), pink-footed goose (inner Trondheimsfjord, Vesterålen, west coast), starling and
  redwing flocks.
- Summer: arctic tern, puffin and kittiwake (by known cliffs), starling, lapwing, curlew, redwing, common swift, black-throated diver.
- All year: raven.
- Models only: mallard hen and eider hen (half a flock; all of it while the drakes moult).
- Left out: skylark (a speck at 40 m, and there is no bird sound), common tern, siskin, redpoll, dipper.

## Seasons
One month for all Norway becomes `BirdRules.Season(species, site, date)`: arrival and departure ramps at 59.5° N at sea level, shifted by
latitude and height. Tables: unity/README-world.md, "The seasons' birds".
Changed on purpose for older species (their plans move on those days only):
| species | before | now, Oslo: first–full numbers … first leave–last | now, Troms (69° N, sea level) |
|---|---|---|---|
| kestrel | May–Sep | 7 Apr–30 Apr … 3 Sep–8 Oct | 25 Apr–18 May … 21 Aug–25 Sep |
| barn swallow | May–Sep | 27 Apr–16 May … 26 Aug–26 Sep | 15 May–3 Jun … 13 Aug–13 Sep |
| chaffinch | Apr–Sep | 23 Mar–12 Apr … 18 Sep–18 Oct | 14 Apr–5 May … 5 Sep–5 Oct |
| white wagtail | Apr–Sep | 4 Apr–22 Apr … 26 Aug–29 Sep | 26 Apr–15 May … 13 Aug–16 Sep |
| fieldfare | Apr–Oct | 31 Mar–20 Apr … 10 Oct–16 Nov | 22 Apr–13 May … 22 Sep–29 Oct |
| greylag goose | 15 Mar–Oct | 4 Mar–21 Mar … 9 Sep–25 Oct | to 69.5° N: 30 Mar–16 Apr … 9 Aug–24 Sep |
| oystercatcher | Mar–Sep | 4 Mar–22 Mar … 9 Aug–19 Sep | 26 Mar–14 Apr … 5 Aug–15 Sep |
| common crane | Apr–Sep | 5 Apr–22 Apr … 26 Aug–29 Sep | 28 Apr–15 May … 8 Aug–11 Sep |
| golden plover | fell May–Aug, fields Sep | 16 Apr–7 May … 24 Aug–19 Sep | 29 Apr–20 May … 15 Aug–10 Sep |
| willow ptarmigan, white | Nov–Apr | Dovrefjell at 1000 m: 28 Oct–3 May | sea level: 30 Oct–1 May; two days longer per 100 m up |
| winter rules (crows, tits, inland gulls, mallard flocks) | Nov–Mar | 1 Nov–31 Mar | 13 Oct–26 Apr |
Also: golden plovers on the fields in spring; fieldfares in flocks of 5–20 at half the rate while they leave; migration flights of geese and cranes follow
the arrival and departure of the place.

## Steps
- [x] Baseline of the rules before the change (groups and birds per km², 25 places × 12 months), outside Unity
- [x] Rules, seasons, group sizes, modes, hours; the older species' plans the same to the bit on 20 June and 15 January
- [x] Placement off roads and decks, broadleaf trees, loops clear of ground, decks and roofs; cloud flight; terns' dips
- [x] Models (`BirdModels`), looked at on sheets, several rounds; mallard and eider made anew, drake and hen (the old head floated off the body)
- [x] At most 64 models in memory
- [x] Tests, survey and shots in `PreviewBirds`, model sheets `PreviewBirdModels`
- [x] Help, README, README-world, ARCHITECTURE, CHANGES
- [x] EditMode suite, surveys and pictures in the game (Review)
- [ ] A web build and a look in the browser; a phone

## Totals, groups per km², before → after
On the 15th of the month, all species but the eagles (unchanged), summer daylight, outside reserves. A cell of the map has one habitat.

| place | J | F | M | A | M | J | J | A | S | O | N | D |
|---|---|---|---|---|---|---|---|---|---|---|---|---|
| Oslo, city (fjord 800 m) | 19.2 → 20.0 | 19.2 → 19.6 | 19.2 → 19.7 | 23.0 → 23.0 | 23.0 → 23.5 | 23.0 → 24.5 | 23.0 → 24.3 | 23.0 → 23.5 | 23.0 → 22.6 | 20.0 → 20.4 | 19.2 → 20.2 | 19.2 → 20.2 |
| Oslo, town gardens | 22.3 → 24.0 | 22.3 → 23.6 | 22.3 → 23.6 | 35.3 → 33.6 | 36.3 → 37.7 | 36.3 → 38.3 | 36.3 → 37.9 | 36.3 → 37.4 | 36.3 → 34.2 | 25.3 → 24.3 | 22.3 → 24.2 | 22.3 → 24.2 |
| Oslo, forest | 2.4 → 2.7 | 2.4 → 2.7 | 2.4 → 2.7 | 17.5 → 15.5 | 17.5 → 19.1 | 17.5 → 19.1 | 17.5 → 19.1 | 17.5 → 19.1 | 17.5 → 18.0 | 5.5 → 5.0 | 2.4 → 2.7 | 2.4 → 2.7 |
| Oslo, farm | 12.4 → 13.0 | 12.4 → 13.0 | 12.6 → 13.3 | 29.8 → 27.4 | 33.7 → 35.0 | 33.7 → 35.7 | 33.7 → 35.0 | 33.7 → 34.8 | 34.2 → 29.9 | 21.6 → 19.1 | 12.4 → 13.4 | 12.4 → 13.1 |
| Oslo, lake | 5.5 → 6.1 | 5.5 → 6.1 | 7.0 → 6.8 | 6.5 → 7.1 | 7.5 → 8.0 | 7.5 → 8.3 | 7.5 → 8.3 | 7.5 → 8.3 | 7.5 → 6.8 | 6.5 → 5.8 | 5.5 → 6.1 | 5.5 → 6.1 |
| Oslo, fjord | 19.7 → 20.7 | 19.7 → 20.7 | 20.5 → 21.3 | 23.2 → 23.6 | 23.1 → 23.5 | 23.1 → 23.5 | 23.1 → 23.5 | 23.1 → 23.2 | 23.1 → 23.0 | 23.2 → 22.8 | 19.7 → 20.7 | 19.7 → 20.7 |
| Jæren, farm | 12.4 → 13.3 | 12.4 → 13.3 | 13.4 → 16.4 | 30.6 → 33.5 | 34.1 → 37.1 | 34.1 → 37.1 | 34.1 → 36.1 | 34.1 → 35.7 | 35.0 → 31.9 | 22.4 → 20.7 | 12.4 → 13.9 | 12.4 → 13.3 |
| Jæren, shore | 14.1 → 14.3 | 14.1 → 14.3 | 15.6 → 16.4 | 27.2 → 28.2 | 27.3 → 28.2 | 27.3 → 28.2 | 27.3 → 28.1 | 27.3 → 27.9 | 27.3 → 25.3 | 21.1 → 20.4 | 14.1 → 14.7 | 14.1 → 14.3 |
| Jæren, town | 22.3 → 24.2 | 22.3 → 23.8 | 22.3 → 25.2 | 35.3 → 37.0 | 36.3 → 38.5 | 36.3 → 38.6 | 36.3 → 38.0 | 36.3 → 37.5 | 36.3 → 34.8 | 25.3 → 25.3 | 22.3 → 24.4 | 22.3 → 24.3 |
| Jæren, sea | 19.7 → 20.7 | 19.7 → 20.7 | 20.5 → 21.5 | 23.2 → 23.6 | 23.1 → 23.5 | 23.1 → 23.5 | 23.1 → 23.5 | 23.1 → 23.2 | 23.1 → 23.1 | 23.2 → 22.8 | 19.7 → 20.7 | 19.7 → 20.7 |
| Lofoten, town shore | 34.9 → 36.1 | 34.9 → 36.1 | 36.4 → 36.1 | 54.5 → 39.3 | 55.5 → 56.1 | 55.5 → 57.1 | 55.5 → 56.6 | 55.5 → 56.2 | 55.5 → 46.4 | 41.0 → 39.3 | 34.9 → 36.7 | 34.9 → 36.3 |
| Lofoten, shore | 13.7 → 13.9 | 13.7 → 13.9 | 15.2 → 13.9 | 26.8 → 16.1 | 26.9 → 27.8 | 26.9 → 27.8 | 26.9 → 27.8 | 26.9 → 27.3 | 26.9 → 22.8 | 20.7 → 18.8 | 13.7 → 14.0 | 13.7 → 13.9 |
| Lofoten, sea | 19.2 → 21.2 | 19.2 → 21.2 | 20.0 → 21.3 | 23.2 → 22.4 | 23.1 → 23.8 | 23.1 → 24.5 | 23.1 → 24.5 | 23.1 → 23.7 | 23.1 → 22.5 | 23.2 → 23.5 | 19.2 → 21.2 | 19.2 → 21.2 |
| Lofoten, mountain | 3.7 → 3.8 | 3.7 → 3.8 | 3.7 → 3.8 | 4.8 → 3.8 | 5.5 → 5.0 | 5.5 → 5.6 | 5.5 → 5.6 | 5.5 → 5.5 | 4.9 → 4.7 | 4.8 → 3.8 | 3.7 → 3.8 | 3.7 → 3.8 |
| Værøy, sea by the puffin cliff | 19.2 → 21.2 | 19.2 → 21.2 | 20.0 → 22.4 | 23.2 → 26.8 | 23.1 → 30.1 | 23.1 → 30.8 | 23.1 → 30.8 | 23.1 → 26.5 | 23.1 → 22.6 | 23.2 → 23.4 | 19.2 → 21.2 | 19.2 → 21.2 |
| Finnmark coast, town shore (Vardø) | 34.9 → 35.3 | 34.9 → 35.3 | 36.4 → 36.4 | 54.5 → 39.3 | 55.5 → 57.0 | 55.5 → 58.8 | 55.5 → 58.7 | 55.5 → 57.2 | 55.5 → 45.0 | 41.0 → 36.4 | 34.9 → 35.7 | 34.9 → 35.3 |
| Finnmark coast, open heath | 4.4 → 4.6 | 4.4 → 4.6 | 4.4 → 4.6 | 11.4 → 4.8 | 11.5 → 12.0 | 11.5 → 12.4 | 11.5 → 12.3 | 11.5 → 12.2 | 11.5 → 10.5 | 8.9 → 5.3 | 4.4 → 4.6 | 4.4 → 4.6 |
| Finnmark coast, sea (Vardø) | 19.2 → 21.2 | 19.2 → 21.2 | 19.2 → 22.3 | 22.4 → 25.7 | 22.2 → 29.2 | 22.2 → 30.0 | 22.2 → 30.0 | 22.2 → 25.7 | 22.2 → 22.3 | 22.4 → 21.1 | 19.2 → 21.2 | 19.2 → 21.2 |
| Finnmark coast, inland birch (Karasjok) | 2.4 → 2.6 | 2.4 → 2.6 | 2.4 → 2.6 | 17.5 → 2.6 | 17.5 → 18.6 | 17.5 → 18.9 | 17.5 → 18.9 | 17.5 → 18.9 | 17.5 → 13.2 | 5.5 → 2.8 | 2.4 → 2.6 | 2.4 → 2.6 |
| Dovrefjell, mountain | 1.3 → 1.4 | 1.3 → 1.4 | 1.3 → 1.4 | 1.9 → 1.4 | 2.5 → 2.5 | 2.5 → 2.9 | 2.5 → 2.9 | 2.5 → 2.8 | 1.9 → 1.7 | 1.9 → 1.4 | 1.3 → 1.4 | 1.3 → 1.4 |
| Dovrefjell, birch forest | 2.5 → 2.9 | 2.5 → 2.9 | 2.5 → 2.9 | 17.6 → 3.6 | 17.6 → 19.2 | 17.6 → 19.2 | 17.6 → 19.2 | 17.6 → 19.2 | 17.6 → 13.3 | 5.7 → 4.7 | 2.5 → 2.9 | 2.5 → 2.9 |
| Dovrefjell, bog | 2.6 → 2.8 | 2.6 → 2.8 | 2.6 → 2.8 | 9.2 → 2.9 | 9.3 → 9.9 | 9.3 → 9.9 | 9.3 → 9.9 | 9.3 → 9.8 | 9.3 → 8.0 | 6.5 → 4.3 | 2.6 → 2.9 | 2.6 → 2.8 |
| Dovrefjell, lake | 5.5 → 6.1 | 5.5 → 6.1 | 7.0 → 6.1 | 6.5 → 6.9 | 8.3 → 7.4 | 8.3 → 9.2 | 8.3 → 9.2 | 8.3 → 9.1 | 8.3 → 6.4 | 6.5 → 5.6 | 5.5 → 6.1 | 5.5 → 6.1 |
| Trøndelag, farm | 12.4 → 13.0 | 12.4 → 13.0 | 13.4 → 13.0 | 30.6 → 24.5 | 34.1 → 34.8 | 34.1 → 36.3 | 34.1 → 35.5 | 34.1 → 35.3 | 35.0 → 29.2 | 22.4 → 19.0 | 12.4 → 13.3 | 12.4 → 13.1 |
| Trøndelag, forest | 2.4 → 2.7 | 2.4 → 2.7 | 2.4 → 2.7 | 17.5 → 11.5 | 17.5 → 19.1 | 17.5 → 19.1 | 17.5 → 19.1 | 17.5 → 19.1 | 17.5 → 16.8 | 5.5 → 4.9 | 2.4 → 2.7 | 2.4 → 2.7 |

## The sixteen by month (● near full numbers there, ◐ some, · the first or last; the 15th)

Oslo:

| | J | F | M | A | M | J | J | A | S | O | N | D |
|---|---|---|---|---|---|---|---|---|---|---|---|---|
| raven | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● |
| bullfinch | ● | ● | ● | ◐ | ◐ | ◐ | ◐ | ◐ | ◐ | ◐ | ● | ● |
| bohemian waxwing | ● | · |  |  |  |  |  |  |  | · | ● | ● |
| snow bunting |  |  | ◐ | ◐ |  |  |  |  |  | ● | ● |  |
| long-tailed duck | ● | ● | ● | ● |  |  |  |  |  | ◐ | ● | ● |
| goldeneye | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● |
| arctic tern |  |  |  |  | ● | ● | ● | ◐ |  |  |  |  |
| starling |  |  | · | ● | ● | ● | ◐ | ◐ | ◐ | · |  |  |
| lapwing |  |  |  | ● | ● | ● | ● | ◐ | · |  |  |  |
| curlew |  |  |  | ◐ | ● | ● | ● | ◐ |  |  |  |  |
| redwing |  |  |  | ◐ | ● | ● | ● | ● | ◐ | · |  |  |
| common swift |  |  |  |  | · | ● | ● | ◐ |  |  |  |  |
| black-throated diver |  |  |  |  | ● | ● | ● | ● | ◐ |  |  |  |

Jæren:

| | J | F | M | A | M | J | J | A | S | O | N | D |
|---|---|---|---|---|---|---|---|---|---|---|---|---|
| raven | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● |
| bullfinch | ● | ● | ● | · | · | · | · | · | · | · | ● | ● |
| bohemian waxwing | ● | ◐ |  |  |  |  |  |  |  |  | ● | ● |
| snow bunting | ◐ | ◐ | ● | · |  |  |  |  |  | ● | ● | ◐ |
| long-tailed duck | ● | ● | ● | ● |  |  |  |  |  | · | ● | ● |
| goldeneye | ● | ● | ● |  |  |  |  |  |  |  | ● | ● |
| arctic tern |  |  |  |  | ● | ● | ● | ◐ |  |  |  |  |
| starling | · | · | ● | ● | ● | ● | ◐ | ◐ | ◐ | · | · | · |
| lapwing |  |  | ● | ● | ● | ● | ● | ● | · |  |  |  |
| curlew |  |  |  | ● | ● | ● | ● | ◐ |  |  |  |  |
| redwing |  |  |  | ● | ● | ● | ● | ● | ● | ◐ |  |  |
| common swift |  |  |  |  | ● | ● | ● | ◐ |  |  |  |  |
| pink-footed goose |  |  |  |  |  |  |  |  |  | ● |  |  |

Lofoten:

| | J | F | M | A | M | J | J | A | S | O | N | D |
|---|---|---|---|---|---|---|---|---|---|---|---|---|
| raven | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● |
| bullfinch | ● | ● | ● | ● | · | · | · | · | · | · | ● | ● |
| bohemian waxwing |  |  |  |  |  |  |  |  |  | ● | ● | ◐ |
| snow bunting |  |  |  | ● |  |  |  |  |  | ● | ◐ |  |
| long-tailed duck | ● | ● | ● | ● | · |  |  |  |  | ● | ● | ● |
| goldeneye | ● | ● | ● | ● |  |  |  |  |  |  | ● | ● |
| arctic tern |  |  |  |  | ◐ | ● | ● | ◐ |  |  |  |  |
| kittiwake |  |  | ◐ | ● | ● | ● | ● | ● |  |  |  |  |
| starling |  |  |  | ◐ | ● | ● | ◐ | ◐ | ◐ |  |  |  |
| curlew |  |  |  |  | ● | ● | ● | ◐ |  |  |  |  |
| redwing |  |  |  |  | ● | ● | ● | ● | ◐ |  |  |  |
| common swift |  |  |  |  |  | ● | ● | ◐ |  |  |  |  |

Finnmark coast:

| | J | F | M | A | M | J | J | A | S | O | N | D |
|---|---|---|---|---|---|---|---|---|---|---|---|---|
| raven | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● |
| bullfinch | ● | ● | ● | ● | ◐ | ◐ | ◐ | ◐ | ◐ | ● | ● | ● |
| bohemian waxwing |  |  |  |  |  |  |  |  |  | ● | ● | · |
| snow bunting |  |  |  | ● | ◐ |  |  |  |  | ● | · |  |
| long-tailed duck | ● | ● | ● | ● | · |  |  |  |  | ● | ● | ● |
| goldeneye | ● | ● | ● | ● |  |  |  |  |  | ● | ● | ● |
| arctic tern |  |  |  |  | · | ● | ● | ◐ |  |  |  |  |
| puffin |  |  |  | ◐ | ● | ● | ● | ◐ |  |  |  |  |
| kittiwake |  |  | ◐ | ● | ● | ● | ● | ● |  |  |  |  |
| starling |  |  |  | ◐ | ● | ● | ◐ | ◐ | · |  |  |  |
| curlew |  |  |  |  | ● | ● | ● | ◐ |  |  |  |  |
| redwing |  |  |  |  | ● | ● | ● | ● | ◐ |  |  |  |

Dovrefjell:

| | J | F | M | A | M | J | J | A | S | O | N | D |
|---|---|---|---|---|---|---|---|---|---|---|---|---|
| raven | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● |
| bullfinch | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● |
| snow bunting |  |  | · | ◐ | ● | ● | ● | ● | · | ● | ◐ |  |
| goldeneye | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● |
| arctic tern |  |  |  |  |  | ● | ● | ◐ |  |  |  |  |
| redwing |  |  |  |  | ● | ● | ● | ● | ◐ |  |  |  |
| black-throated diver |  |  |  |  |  | ● | ● | ● | · |  |  |  |

## Review
- EditMode suite on the final code: 1 771 tests, 1 768 passed, 0 failed, 3 skipped (the measured-roof probe; two that need newer layers in
  the old data folder).
- `-previewBirds` in the editor on the release data (`rel4-data`), all fault counts 0 on the final code: Oslo Grefsen 23 Dec (×8 rates), Varhaug on Jæren 25 April
  (×8), Vardø 15 June (×3 and ×12). Also 0 on the version just before: Oslo Kjelsås 23 Dec, Værøy 15 June; and earlier the same day: Jæren, Dovrefjell 20 June,
  Levanger 2 May.
- What the surveys and pictures found on the way, all fixed: 80 birds perched where the trees had been scattered anew, 6 birds in water, Værøy planned as sea before
  its heights came (these three older than this change); gull loops through narrow houses; terns' loops over low land; waxwings hidden inside the crown; kittiwakes
  over a spruce wood; ducks' legs seen through the water; colours too pale (sRGB numbers used as linear light).
- Cost: update and pose 0.20–0.24 ms a frame in the editor at these review rates (0.17 ms for 160 birds on 2026-12-17; the machine was busy with other builds). Drawn
  birds capped as before. Models 132–168 triangles against about 35 before: at most about 25 000 triangles with 160 birds in view, 11 000 on a phone. Draw calls at normal rates
  (simulated): mean +0.0–1.1, by a bird cliff +2.8. At most 64 models kept, about 0.35 MB; all 176 would be 0.8 MB.
- Not checked: a web build, WebGPU, a phone, frame time in the browser; a natural drive at ×1 rates. Not seen in a picture in the game: snow bunting,
  goldeneye, curlew, swift, diver, pink-footed goose (seen on their sheets, their rules tested).
- Real sizes: a waxwing or bullfinch is 4–8 pixels at 15 m on a 720-line picture. The season shows in flocks on the wing, birds on snow and on the water, less in single small birds.
- Birds do not know the boats: a tern may cross a mast in a harbour (as the gulls before).
- The bird cliffs and dates are from general knowledge, not from a register.
