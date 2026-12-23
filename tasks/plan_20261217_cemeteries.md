# Cemeteries: trees, headstones, walks (2026-12-17)

Owner report 2026-12-17: "The graveyard next to lat 59.93383 lon 10.70085 has no trees and looks strange" (Vestre gravlund, Oslo,
OSM way 4740772, 24.5 ha). Rule for every cemetery (`landuse=cemetery`, `amenity=grave_yard`), checked at Vestre gravlund, Vår
Frelsers gravlund (way 32807655) and Brøttum kirke's churchyard (way 559204702, rural). Skills: build-norwegian-driving-towns,
texture-norwegian-landscapes, plan-game-assets, optimize-web-frame-time.

## Cause

- `LandcoverSplat.OsmCover` maps `cemetery` to Pasture: meadow grass, and Pasture is one of the classes the scatter never puts a tree
  on (Scatter.compute / ScatterJob.Prototype: field, meadow, water, built-up, rock). So a cemetery was an empty lawn, with the
  odd boulder (SceneryRules pasture chance 0.005), in the middle of town.
- Nothing drew headstones or the walks: the bundle has no cemetery footways (roadx keeps only designated foot / cycle paths; Vestre
  has 235 footway pieces in OSM, almost none designated), no barriers but fences, no `natural=tree` nodes.
- The bundle held 642 of Norway's 2 397 cemeteries: osml keeps closed ways with `landuse` only; 1 041 are multipolygon relations,
  1 131 are tagged `amenity=grave_yard` only (most rural churchyards).

## Built

- [x] `World/Scenery/Cemeteries.cs` (pure): a frame along the outline's longest edge; fields 30 × 22 m between 5 m walks; trees
  (avenues on every 2nd cross walk and every 3rd long walk, one species an avenue, a row 2.5 m inside the boundary, 30 % of fields a
  large single tree; 60 % broadleaf = lime / maple, 32 % birch, 8 % spruce); headstones in rows (1.8 m plots, 3.2 m rows, 85 %
  taken, 25 % family stones), 4 m inside the outline, 1.6 m from trunks, never on a walk.
- [x] Trees through the tree system: `VegetationRenderer.ScatterTile(tile, extra)` appends placed trees after the scatter (GPU
  kernel `AppendTrees`, CPU twin in `ScatterJob`): on the ground, off the carve mask, the scatter's snow; so culled, LODed,
  collided with (TreeIndex) and leafless in winter like every tree. `TileWorld.CemeteryTrees` places them off roads (2.5 m beyond
  the shoulder), mapped paths (1.5 m) and houses (3 m).
- [x] Headstones in the scenery cells (`SceneryBuilder` "headstones" step, 128 m cells within 300 m): off roads and shoulders (1 m),
  mapped paths (0.6 m), houses / trunks / posts (1.5 m), water, slopes over 0.4; no boulders in a cemetery. Drawn by
  `SceneryLayer.DrawStones`: one 32-vertex slab instanced (RenderMeshInstanced, 1023 a call), nearest cell first, at most 8 000,
  shadows within 140 m; `Rally/Headstones` sets each on the drawn ground, colours it from a hash of its size (grey / dark granite,
  black, red granite, pale marble), sinks it into the ground from 210 to 300 m, snow on the top by the season.
- [x] Churchyards: `OverpassSource` reads `amenity=grave_yard` as kind `cemetery`.
- [ ] Left out 2026-12-23 (owner: "650 cemeteries are fine, no need for more"): the bake of the other 1 755 cemeteries and the footways.
  What was planned:
  Bake (`bake/bake_osm.py`, not re-baked): osml + `amenity=grave_yard` and cemetery relations; roadx + footways / paths whose
  middle lies in a cemetery (5 440 of the first 400 000 footways tested), `surface=gravel` when untagged: drawn as path strips, the
  stones and trees keep off them.
- [x] Survey `-previewCemetery` (Editor/PreviewCemetery.cs): stones and trees on a road / path / in a house, stones outside: 0.
- [x] Tests `CemeteryTests` (7).
- [ ] Not done: mapped `natural=tree` (2 933 nodes in 134 cemeteries; Vestre 1, Vår Frelsers 31, Brøttum 0) and `barrier=hedge` /
  `wall` lines: neither is in the bundle; both need a bake layer and a reader (proposal below).

## Memory and frame (phone budget)

- Stones: one 64-byte matrix each, held only for the scenery cells within 300 m (≤ 1 500 a cell), ≤ 8 000 drawn. Mesh 32 vertices.
- Trees: in the existing fixed-capacity tree buffers (no growth); the extra list 16 bytes a tree (GPU buffer / NativeArray, grown).
- Measured: see Review.

## Review

2026-12-23: taken into the release with `Cemeteries.DrawBudget` (phone budget, QUALITY). Survey numbers: see CHANGES / the release run.
