# Farm life: cows and horses on pasture, spring ploughing, harvest (2026-12-25)

Owner, 25 December: "In April may just after snow dissapears one should see tractors on some fields plowing. In September on should see them
harvesting. Cows, horses should be in enclosed areas near farms."

## What is there to build on
- Fields: OSM farmland is patchy (Toten and Verdal: next to none mapped; Ringsaker, Voss: good). So a field is OSM farmland / meadow, **or** open land near a
  farm building of the register (241, 249) that no map calls anything else and that has no trees in the forest map. No new downloads.
- Snow by date, latitude, height and coast: `Core/SnowCover`. The scene's clock and weather: shared by a friends room.
- Animals: `AnimalMesh` / `AnimalRig` / `AnimalGait`. Fences and wires: the scenery's shaders. Instanced machines: the boats' material.

## Decisions
- Everything follows from the map, the place's number and the clock: no state to send in a room.
- One planner a coarse tile (`FarmPlanner`): a mask of 8 m squares, pastures beside some farms first, then fields grown row by row. Same map, same farms.
- A field is a strip with 48 rows and free ends: the machine's path, the drawing and the tests all read those numbers.
- The worked ground is one shared grid with uniforms per field (no texture, no terrain rebuild); standing grain is a second shared grid.
- Real speeds and widths: a field takes the hours it takes. With about 45 fields a tile of 4 km² that is a tractor every few kilometres in May.
- Fences are drawn, not solid, as the game's other field fences; animals, machines and bales are solid.

## Steps
- [x] 1 planner, rules, tests; offline maps of Toten, Jæren, Verdal, Ringsaker, Voss
- [x] 2 cows and horses, fences, names on a click
- [x] 3 spring: plough, harrow, turned soil, gulls
- [x] 4 harvest: combine, standing grain, straw rows, trailer; mower, baler, bales
- [x] 5 surveys at three places, pictures by season, web build, docs
- [ ] frame time on a quiet PC (coordinator)

## Not done, on purpose
- First and second silage cut (June, August), autumn ploughing, sowing machines, slurry: the same tables could hold them.
- Golf courses and parks without a map name near a farm can be taken for fields (no data that says otherwise).

## Review (2026-12-25, 18:00 UTC)
- Surveys at Toten, Verdal and Jæren in five seasons and an offline check of 72 tiles: nothing on a road, track, rail, in water or a house, no overlap, no animal out of its fence.
- Found on the way: two fields inside large buildings on Jæren (the mask had only the walls: now the whole building), snow bleached by the field's cover (now the ground's own patches), 27–36 ms frames at first use (now to 11).
- Left: frame time on a quiet PC, a phone, a room of two; bigger herds of horses only with `&farm=horses`; the end of a ploughed field turns from stubble to soil by fading, not by the last rounds of the plough.
