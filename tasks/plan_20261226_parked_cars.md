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
| House, first and second car | beside the house on the side to the road, 1.1 m off the wall, a car road within 45 m | .85/.40/.80; .70/.75 and .45/.15/.40; .35/.35 |
| Row houses, blocks | up to 4 along the side to the road, none with a car park within 45 m | .75/.35/.70; .60/.65 |
| Farm | the yard by the farmhouse, a van one time in three | .85/.65/.80; .75/.80 |
| Cabin | as a house, road within 60 m | .10 on workdays, .45 in weekends, Easter, summer, Christmas week |
| Shop, office, works | up to 3 in front | .05/.55/.35; .45/.25 |
| Church | up to 3 | .02/.10/.10; Sundays and holidays .70 by day |
| Car park (amenity=parking) | stalls 2.5 x 5 m in rows from its longest side, 6 m aisles, off the drawn aisles | by the houses about: homes, work or a country car park |
| Street | residential, living street, unclassified among houses, one side mostly; 8-60 % of the 6.3 m slots by how dense it is | .80/.45/.75; .65/.70 |
| Gate | beside a forest or farm track 14-22 m in from the road, no house near | .05/.20/.10; .45/.15 |

Never: on another road, a junction piece, a path, rails, a deck, by a tube; within 5 m of a junction's or drive's carriageway; within 20 m of a bus stop or 8 m of a crossing; in a bend; on the street in
front of a car on its drive; in a house, fence, tree, post, water, sports ground, cemetery, field in work; steeper than 14 % along or 9 % across; at roadworks; on the street while the snowbanks stand;
on the street during a RACE (a closed road). A street car leaves the lane of the traffic free by 0.35 m, and 3 m in all.

## Budget
At most 2 % of the frame on a PC, 1 % on a phone. PC 260 m and 140 cars; phone or NEAR 120 m and 40; without full traffic x 0.6 cars to 160 m; without far traffic 100 m. Planning 1 ms a frame, seating 24 cars a frame.
Memory: 100 B a spot, under 0.4 MB; no texture or mesh of its own (with TRAFFIC: OFF the traffic's skins at half size, 3.5 MB of graphics memory at most).

## Steps
- [x] Ten paints, shares, tone, no pattern in a row
- [ ] Rules, planner, layer, draw, shader snow, wiring
- [ ] Tests, survey outside Unity over real map data
- [ ] In Unity (27 Dec after 07:00 UTC): shader compiles, pictures, survey on the drawn ground, frame cost on and off
- [ ] Docs

## Review
