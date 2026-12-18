# Torghatten's hole (owner 2026-12-17)

Owner: "Make sure to make the hole in torghatten near brønnøysund". Goal: daylight through the hole from the road and the sea,
and a look through it from the right angle. Skills: site-norwegian-structures (portal / tube rules), texture-norwegian-landscapes
(no holes, the ground's look), plan-game-assets (procedural mesh, budget), test-driving-game (tests, PreviewShots).

## Figures and sources (checked 2026-12-17)

| What | Value | Source |
|---|---|---|
| Axis | SW end 364828.2 / 7255822.9, NE end 364963.9 / 7255952.5 (EPSG:25833), bearing 46° / 226°: **NE–SW**, not W–E | OSM w231514348 (`highway=path`, `tunnel=yes`, `layer=-1`, 190 m) end nodes in the 2026-12-08 extract |
| Length / height / width | 160 m / 35 m / 20 m | Wikipedia (en, no) Torghatten |
| Floor | 112–124 m a.s.l.; which end is higher is not published in what I have: 124 at NE, 112 at SW assumed | Wikipedia |
| Summit | 258–260 m (WP); the bundle's DTM 10 (20.48 m cells) tops out at 239 m over the hole | Kartverket DTM 10 (bundle `dem/44_885.gtdm`) |
| Paths | steps both sides (w1537429891 / w1537432607 E, w1205124598 W, 452 steps), parking w1295086874 / w1421395886 on Torghattveien (Fv 7234) | OSM |
| `natural=arch` / `cave_entrance` / `peak` | not in the extract (the gpkg has no point layer) | — |

The coarse DTM smooths the cliffs at the mouths into ~50 % slopes: the ground drops under the floor ~60 m outside the true
mouths, so the drawn opening is a ~280 m tube: the true 160 m hole plus a wider "forecourt" (×1.3) in the slope at each end.
The 1 m DTM would give the real cliffs (ask the owner before fetching; see the report).

## Design

- [x] `World/Torghatten.cs`: the record's geometry (axis, profile, floor), the rock mesh (rings every ≤ 4 m, superellipse arch
  |x|³ + u³ < 1, floor, the step faces at the true mouths, walls pushed 0.6–2.4 m outward by noise, never inward), the cut
  pieces for the terrain shader, and the CPU twins of both clips (tests).
- [x] Terrain cut: `TerrainClipmap.shader` TunnelClip: an entry with `b.w < 0` is an arch (the profile test); `TileWorld.UpdateTunnelHoles`
  adds Torghatten's three pieces first while its mesh is live and the camera within 4 km.
- [x] Rock draw: `Resources/Rock/Rock.shader` (Rally/Rock): granite vertex colours, both faces, nothing above the natural ground
  + a margin that grows with distance (the clipmap's coarser rings), floor only under the ground; sky light by depth into the hole.
- [x] Landmark record `torghatten` (point, `LandmarkShape.Arch`, no collider: the car cannot get there), built by the tile that
  holds the centre (`Buildings.AddPointLandmark`), its own object (`Buildings.CreateLandmarkObject`).
- [x] No collider (no one walks or flies there in the game).

## Tests and renders

- [x] EditMode `TorghattenTests`: open along the axis (a ray through hits no rock and the cut removes the terrain on it); closed
  elsewhere (rays from inside meet drawn rock before rock-free ground or sky); the vertex budget; the shader twin = the profile.
- [x] PreviewShots poses: road at the foot, sea SW and NE, inside looking through.
- [x] `tasks/test_spots.md` row; CHANGES.md; `unity/README-world.md`.

## Review (2026-12-18)

- Built: `World/Torghatten.cs` (record geometry, rock mesh, cut pieces, CPU twins), `Resources/Rock/Rock.shader`, the arch mode in
  TunnelClip, the `torghatten` record, `TorghattenTests` (8) with a DTM fixture (`Fixtures/Torghatten/dtm10_44_885.txt`).
- Rock on the bundle's ground: −178 … 154 m along the axis, 2 164 vertices, 3 768 triangles, ~98 KB; one draw + shadow within 4 km.
- Full EditMode suite in the clone (HEAD b26689c + this change): 1 430 tests, 1 429 passed, 1 skipped (`MeasuredRoofProbe.WriteTheProbe`), 0 failed.
- Renders (`~/rally-bake/work/torghatten-runs/shots_r3_{summer,winter,head}`): daylight through the hole from the sea SW
  (1.45 km) and inside; the SW road (900 m) sees the mouth; the NE road and sea do not, because of the DTM's 100 m shoulder (data).
  The thin slits on the steep slopes are in the HEAD render too (clipmap ring cracks).
- Open: a local fine terrain patch would keep the mouth sharp beyond ~1.6 km (64 m ring); the 1 m DTM would give the real cliffs
  (the owner must allow the download).
