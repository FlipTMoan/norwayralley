# Culverts and streams under roads (2026-12-11)

Owner: "The river at 63.437226, 10.62665 seems to go straight over the road. Fix this in general. I think the river goes in a tunnel".

## Findings
- At the spot: Vikhammerelva. Way 1117128505 (`waterway=stream`) is open, then way 1550884548 (`tunnel=culvert`, `layer=-1`)
  runs ~185 m under Vikhammerdalen and the Malvikvegen junction, then way 1550884547 (stream) is open again.
- The tags were in the game's data (the bundle keeps `tunnel`/`layer` for osmw; Overpass answers are cached whole), and
  `Waterway.Culvert` (`tunnel=culvert`) was parsed, but only `WaterProbe` (the bridge rule) used it. `Water.Build` drew every
  waterway and the car could wade in all of them.
- Extract count (norway.gpkg): 25 k culverts with `layer<0`, ~2 k other tunnel values, 720 with `layer<0` and no tunnel tag
  (a third of them > 200 m, up to 12 km rivers), 5 with only `location=underground`.

## Plan
- [x] `Waterway.IsUnderground(tunnel, location)`: tunnel any value but `no`, or `location=underground`; not `layer<0` alone.
- [x] `Water.Build` skips underground waterways (not drawn, not wadeable).
- [x] `Water.CutUnderRoads`: an untagged waterway is cut where a ground road (not a deck, not a tube) is within its flat band +
      river half + 1 m; a deck as near keeps the water (river under a bridge).
- [x] `TileWorld.RoadsDrawnWithin`: rivers built before their roads are cut again (from the overlay after RoadsIn).
- [x] Lakes: no cut; the causeway case stays correct by height (test). Open: a lake over a road graded below its level.
- [x] Tests `CulvertTests` (5); full EditMode suite inside the lock.
- [x] Dev build, before/after screenshots at the owner's spot and a bridge over a river.
- [x] Docs: unity/README-world.md, CHANGES.md, tasks/lessons.md.

## Review
- EditMode suite in a private copy of the project, inside the lock: 975/975 passed, including the 6 `CulvertTests` cases.
  ProjectSettings and the URP global settings were unchanged before and after.
- Dev build `BuildDevFromMenu` OK. Overhead shot at the owner's spot: before, a translucent stream ribbon lay across
  Vikhammerdalen and the junction; after, there is none. Tillerbrua (Nidelva, a ribbon-only river under a tagged bridge):
  the river shows under the deck, unbroken.
- Not done: a culvert mouth at the open ends; lakes over roads graded below their level.
