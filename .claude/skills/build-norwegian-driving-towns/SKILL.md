---
name: build-norwegian-driving-towns
description: Make Norwegian towns, villages, farms and countryside read right from the car in Grand Tour Norway (Unity first, legacy-js where relevant). Use when houses, churches, barns, kerbs, road furniture, quays or a town centre look generic, empty, un-Norwegian or unreadable at driving speed, or when adding a new kind of roadside place.
---

# Norwegian towns and countryside from the driver's seat

_Updated 2026-12-16 (rules cleanup: placement rules cross-referenced to site-norwegian-structures)._

The world is real: roads from OSM + NVDB, houses from OSM footprints, terrain from Kartverket. You do not lay out a
town; you make real data *look like the place it is*. Start from one real spot the owner can recognise (a share link
`?drive=LAT,LON` or `?seed=…`), drive it at the road's real limit with the normal chase camera, and name what is wrong.

## Read the place before styling it

1. Pick 2–3 reference spots of different types: a coastal white town (Sørlandet, e.g. Lillesand 58.25,8.38), a
   farm valley (Gudbrandsdalen, Lillehammer area), a fjord village with ferry quay (Vestlandet), a post-war
   rebuilt town in the north (Finnmark/Nord-Troms). Save them as `PreviewShots -previewLook "LAT,LON;…"` /
   `-previewPoses` so every change is judged on the same frames (Editor/PreviewShots*.cs).
2. Compare with real photos of the same place (Norgeskart / public street-level imagery) at a matching camera height
   and lens. Rank the largest differences (silhouette, colour share, roof share, density, road edge) and fix the
   cause of the first one, then re-shoot the fixed view **and** drive past it.
3. Check facts against a source before drawing them (lessons 2026-11-20: warning triangles are white with a red
   border, not yellow). Record the source in the plan.

## The Norwegian vocabulary to get right

| What | Typical look | Where it lives in the code |
|---|---|---|
| Detached wooden homes | Standing board cladding, white/yellow/grey/red/brown by era and region, corner boards and window trims in white, gable roofs 22–40°, black/dark-grey concrete tiles or steel, red clay tile on older ones; flat roofs only on modern/funkis/offices (lessons 2026-12-03) | `World/HouseStyles.cs` (kind × era × region tables, seeded by OSM id), `HouseStyleCodec`, `Resources/House/House.shader` (boards, windows), `World/Buildings.cs`; survey: `tasks/plan_20261202_norwegian_houses.md` |
| Regions | Sørlandet: white coast towns, tight streets. Vestlandet: steep plots, boathouses (naust) on the shore. Østlandet/inland: greyer/browner, big farms. Trøndelag: long white trønderlån farmhouses. Nord-Norge: post-1945 gjenreisningshus (simple 1½ storey, steep gable), red rorbuer on posts in Lofoten | `HouseStyles.RegionAt` (lat/lon boxes) |
| Farms | Red barn (låve) with a ramp (låvebru) to the upper floor, white or yellow farmhouse, stabbur on posts, fields and pasture | OSM `building=barn/farm_auxiliary`, landuse from `Geo/Osm/OverpassSource`, `LandcoverSplat` |
| Churches | White wooden long church or octagonal church with a west tower and spire; medieval stone churches; stave churches are rare landmarks — never the default | `building=church` family in `Buildings.cs` |
| Cemeteries (gravlund, kirkegård) | Mown grass, gravel walks between grave fields, avenues of lime, maple and birch, rows of low granite headstones facing one way, a hedge or stone wall, the church or chapel; snow on the stones in winter (owner 2026-12-17, Vestre gravlund) | `World/Scenery/Cemeteries.cs` (layout), `TileWorld.Cemeteries.cs` (trees into the tree store), `SceneryBuilder` / `SceneryLayer.DrawStones` + `Resources/Scenery/Headstones.shader` (instanced stones ≤ 300 m); survey `-previewCemetery` |
| Cabins (hytter) | Dark brown/black stain, small windows, turf (torvtak) or dark roof, in clusters above the tree line or by water | `building=cabin`, height above sea from the DTM |
| Town centre | 2–4 storey blocks, swiss-style (sveitserstil) villas, a 1960–70s block or shopping centre, a petrol station | era/height from `building:levels`, OSM landuse=retail |
| Road edge | Granite kerbs (kantstein) and pavements in towns (built 2026-12-17: town streets have a kerb at the carriageway edge and pavement instead of a gravel shoulder, `Roads/KerbMesh.cs`, `RoadMarkings.IsTownStreet`; houses, posts and lights may stand on the pavement, never on carriageway + kerb); asphalt with yellow centre line, white edge lines (N302); gravel verge in the country; black/white edge posts (kantstolper) with reflectors; tall snow poles (brøytestikker) on mountain and rural roads; steel W-beam guard rails (rekkverk) on fills and bridges; bus shelters (leskur) at stops | `Roads/RoadMarkings.cs`, `World/Verges/*`, `Roads/BridgeMesh.cs`; signs `World/Signs/*` (N-300 faces in `SignCatalog`, painted by `Editor/SignFacesSheet`); street lights `World/Lights/*`; norms `tasks/norms_20261123_vegvesen_roads.md` |
| Sports grounds | Football pitches (kunstgress, older grus, grass), red athletics tracks, outdoor rinks (asphalt in summer, ice with boards in winter), bandy and the speed-skating ovals of Oslo, stands, floodlight masts (owner 2026-12-17) | bundle layer `osms` → `World/Sports` (`SportsRules`, `SportsLayer`, Rally/Sports); survey `-previewSports` |
| Water edge | Ferry quays (ferjekai) with a ramp and waiting lane, small-boat harbours, naust rows, quay timber | planned: `tasks/plan_20261122_ferries_fuel.md` (NVDB 770 Ferjesamband, 64 Ferjekai) |

Use OSM/NVDB data for *where* (bus stops `highway=bus_stop`, NVDB objects for rails, kerbs, poles if baked — check
`bake/README.md` for which NVDB types the bundle carries) and seeded tables for *how it looks*. Never place a feature
only because it looks nice: if the data has no stop there, there is no shelter there.

## Build detail at the scale it is seen

- From the car at 50–80 km/h the driver reads silhouettes: roof pitch and colour, wall colour, eaves, chimney, the
  white trims. Put boards, window bars and plinth in the shader (`House.shader`), not in the mesh. Instance repeated
  furniture (poles, posts, rails) into one mesh per near tile like `SignMesh`, `LightMesh`, `SignalMesh`.
- Window rows (owner 2026-12-20, replacing 2026-12-17's one row per 3 m): ceil((h − 1) / 3) rows on a wall h m tall (up to 4 m
  one, 4–7 m two, 7–10 m three), windows scaled down where a storey is under 2.4 m, one window under a gable's apex where it
  fits, measured or guessed: `Facades.StoreyM` sets the storey height Rally/House gets; survey `-previewWindows`
  (faces off the rule = 0), `MeasuredRoofTests`. Measured heights and roofs (DOM, test bundle) beat OSM height, levels and the
  guess (`MeasuredRoof`, tasks/plan_20261217_building_heights.md).
- Every distribution change: check the *rendered share* in an overview shot of a town and a suburb, not only the
  table — geometry fallbacks can override the pick (lessons 2026-12-03).
- Light at high latitude: a low sun even at noon, long dusk, dark winter afternoons; lit windows and street lights
  matter from mid-afternoon in winter (`Presentation/SkyAndTime.cs`). Vary lit windows so rooflines stay readable.
- Keep the car's world solid: anything a car can hit needs a collider (`PropColliderPool`, building boxes in
  `Buildings.cs`) and must not sit on the drawn road or shoulder, nor stand twice in one spot: the rules and their surveys are
  in `site-norwegian-structures` ("No structures on roads", "No duplicate objects"); house plinths there too.
- legacy-js keeps its retro low-poly look (`src/buildings.js` families, `src/retro.js`): port *colour and roof
  shares* there only when asked; it reads live services, not the bundle.

## Check the drive

Drive each reference spot both directions at the limit, once slow, once at dusk/winter light. Ask: can the driver tell
town from village from farm from cabin field? Do kerbs, posts and rails sit on the shoulder, not on the lane? Any
flicker (z-fighting at pads and kerbs), floating fixtures on slopes, camera inside a house (`TileWorld.ClearView`)?
Fix the placement or material at its cause and re-run the same shots.

## Project rules

Plan non-trivial work in `tasks/plan_<yyyymmdd>_<topic>.md`; read `tasks/lessons.md` first. Update
`unity/README-world.md`, ARCHITECTURE.md, CHANGES.md and the in-game Help when behaviour changes. EditMode tests for
the pick/placement, a PreviewShots image you have looked at for the pixels. Never `git add -A`; commit/push only when
asked. More: `.claude/skills/README.md#project-rules`.

_Adapted from `build-japanese-driving-towns` (+ the reference loop of `build-retrofuturistic-3d-worlds`) in
MengTo/Skills, MIT © 2026 Meng To — see `.claude/skills/LICENSES/`._
