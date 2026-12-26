# Parked cars (owner 2026-12-26)

"Various cars(used for traffic) should be parked outside houses and on the side of smaller roads."
And, for the same models: "For the traffic cars change colors among the 10 most collars in norway."

## How it works
- `Traffic/ParkedRules` (pure): when a spot is taken, by kind, part of the day (night 22-07, day 07-16, evening 16-22) and kind of day; the limits by device and QUALITY.
- `Traffic/ParkedPlanner` (pure over `IParkedMap`): the spots of one 128 m cell, in steps. A car stands wholly in its own cell, so two cells never put cars into each other and the
  order they load in does not matter: every player gets the same spots.
- `Traffic/ParkedCars`: the cells round the camera, who is out now, each car set on the drawn ground (again when the ground changes), what stands near for the draw, contacts, walkers and LEARNER.
- `TrafficView` draws them in the traffic's own batches (same meshes, skins, material): standing cars cost instances, few draws. Snow comes per car in the lamp value (a parked car has no lamps on).
- `GameController.ParkedCars.cs` wires it where the scenery is made. `&parked=0` off, `&parked=all` every spot taken (pictures, surveys).

## Where
| Kind | Rule | Taken: night / workday day / evening; weekend day / evening |
|---|---|---|
| House, first and second car | beside the house on the side to the road, 1.1 m off the wall, a car road within 45 m, the house levelled by its plot (coarse ground up to 17 % along, 13 % across) | .85/.40/.80; .70/.75 and .45/.15/.40; .35/.35 |
| Row houses, blocks | up to 4 in front, never behind a building seen from the road (closed courtyards), none with a car park within 45 m | .75/.35/.70; .60/.65 |
| Farm | the yard by the farmhouse, a van one time in three | .85/.65/.80; .75/.80 |
| Cabin | as a house, road within 90 m | .10 on workdays, .45 in weekends, Easter, summer, Christmas week |
| Shop, office, works | up to 3 in front | .05/.55/.35; .45/.25 |
| Church | up to 3 | .02/.10/.10; Sundays and holidays .70 by day |
| Car park (amenity=parking) | stalls 2.5 x 5 m in rows from its longest side, 6 m aisles, 0.5 m off the drawn aisles; a narrow strip beside a street: one behind the other | by the houses about: homes, work or a country car park |
| Street | residential, living street, unclassified among houses, one side mostly; 8-60 % of the 6.3 m slots by how dense it is | .80/.45/.75; .65/.70 |
| Gate | beside a forest or farm track 14-22 m in from the road, no house near | .05/.20/.10; .45/.15 |

Never: on another road, a junction piece, a path, rails, a deck, by a tube; within 5 m of a junction's or drive's carriageway; within 20 m of a bus stop or 8 m of a crossing; in a bend; on the street in
front of a car on its drive; in a house, fence, tree, post, water, sports ground, cemetery, field in work; steeper than 17 % along or 12 % across on the drawn ground, or with a wheel more than 12 cm off it; at roadworks; on the street while the snowbanks stand;
on the street during a RACE (a closed road). A street car leaves the lane of the traffic free by 0.35 m, and 3 m in all.

## Budget
At most 2 % of the frame on a PC, 1 % on a phone. PC 260 m and 140 cars; phone or NEAR 120 m and 40; without full traffic x 0.6 cars to 160 m; without far traffic 100 m. Planning 1 ms a frame, seating 24 cars a frame.
Memory (the owner 2026-12-26: a page under 1 GB of RAM on older phones): per-instance data only, 0.13 MB on a PC, 0.10 MB at phone size (measured outside Unity, Lillehammer and Stabekk). No texture or mesh of its own. It does bring the traffic's ten types in
sooner: at phone size all their skins (256 x 256) are 3.5 MB and their meshes 0.27 MB of graphics memory, what the traffic reaches by itself on a longer drive; with TRAFFIC: OFF these are new.

## Steps
- [x] Ten paints, shares, tone, no pattern in a row
- [x] Rules, planner, layer, draw, shader snow, wiring (the shader is not compiled yet)
- [x] Tests, survey outside Unity over real map data
- [ ] In Unity (27 Dec after 07:00 UTC): shader compiles, pictures, survey on the drawn ground, frame cost on and off
- [x] Docs

## Review (2026-12-26, outside Unity)
Real roads, widths, houses, car parks, signs, lamps and the 20 m terrain of nine places, 1.05 km2 each; no trees, no 1 m ground. Cars standing per km2:

| Place | Weekday night | Weekday noon | Saturday noon | July noon | Within 260 m, night |
|---|---|---|---|---|---|
| Lillehammer, town | 507 | 503 | 526 | 494 | 117 |
| Oslo, Grunerlokka | 336 (212 in the street) | 221 | 297 | 227 | 85 |
| Stabekk, villas | 721 | 495 | 667 | 452 | 151 |
| Vagamo, village | 475 | 306 | 423 | 319 | 120 |
| Toten, farms (60.6537,10.8013) | 25 | 12 | 21 | 15 | 7 |
| Sjusjoen, cabins (61.1413,10.6976) | 38 | 31 | 105 | 106 | 10 |
| Geiranger | 24 | 56 | 43 | 62 | 10 |
| Reine | 94 | 82 | 127 | 103 | 53 |
| Tromso | 315 | 437 | 411 | 406 | 34 |

Every place taken, about 6 400 cars: 0 in a house, 0 in a lane, 0 leaving under 3 m, 0 in a post, 0 in water, 0 in another car. 2 with a wheel 0.2-0.3 m off the ground (Grunerlokka 59.926603,10.766913; Vagamo 61.874302,9.099061), both on car parks: not explained,
perhaps the survey's own simple ground at a road's edge. Check there in Unity.
Cost in .NET on two cores of a busy PC, not the game: planning 0.2-5.5 ms a cell, 99.9 % of the steps under 0.8 ms; driving 0.004-0.13 ms a frame, single frames to 19 ms (not explained; the runtime's own compiling and clean-up are in it); standing still no garbage.
Drawn at night on a PC: 26-43 cars in view, 13-15 draws more (at most 20), 20-33 k triangles; at phone size 3-7 cars, 3-5 draws, 1 k triangles.
