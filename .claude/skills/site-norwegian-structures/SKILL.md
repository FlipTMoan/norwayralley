---
name: site-norwegian-structures
description: Fit built structures to real Norwegian terrain in Grand Tour Norway - houses on slopes, bridges, tunnel portals, avalanche galleries, ferry quays, retaining walls, bus shelters and other solid roadside objects - so the drawn footprint, the carve, the car's ground and the collider agree. Use when something floats, sinks, blocks a road, lets the car through, or needs a new structure type.
---

# Structures on real ground

_Updated 2026-12-18 (structures join at one height: bridge → connector → tunnel, Hardangerbrua); 2026-12-16 (rules cleanup: canonical home of no structures on roads, no duplicates, tunnels natural, house plinths)._

One structure, one action that must work: the car drives over the bridge deck, past the house without clipping its
corner, into the tunnel without hitting the portal. Settle scale, footprint, ground contact and collider before
surface detail.

## Fit to the site

- **One local frame** per structure: footprint ring, entrance, pads and connection points are expressed in it and
  moved together (`Buildings.cs` keeps rings in metres from the box centre; boxes in EPSG:25833).
- **Slopes and plinths** (owner 2026-12-16, Nupsveien): houses keep a pad the carve flattens (`CarveSegment` with A == B),
  but the walls start at the plinth foot: `Buildings.GroundUnderRing` samples the natural ground every 2 m round the footprint
  and, within 22 m of a road's flat band, that road's ditch / cut; the plinth reaches 0.4 m under the **lowest** of them (the old
  rule "0.4 m + the slope at the centre" is gone). The visible plinth is typical in Norway, taller on the downhill side. Survey
  `PreviewShots -previewFloat` (plinth foot > 0.3 m over the drawn ground anywhere round the ring) must be 0; `HouseSiteTests`.
- **Bridges**: two surveyed ends, a continuous deck graded bank to bank (`Roads/Bridges.cs`, `BridgeMesh.cs`); the deck
  is the car's ground via `ILayeredGround` while the car is on it; spans carve nothing. Guard rails and piers are solid.
- **Tunnels natural** (owner 2026-12-14): a tube only where the road is under the ground, portals that meet the hillside, no
  tunnel walls in the open, a tube closed along its whole length including mouths and splits, no trees through its walls; no tube
  or structure blocks another road. A bridge over a road keeps `RoadConstants.OverpassClearance` 4.9 m headroom (N100; the
  owner's "≥ 4.5 m" is met by it); a road over a tube stays above crown + `Tunnels.UnderpassRoof` 0.6 m.
- **Structures join at one height** (owner 2026-12-18, Hardangerbrua: "tunnel has opening high above bridge"; "find a general rule for
  making sure tunnels, overpasses and bridges join nicely with roads"): where a tunnel, bridge or overpass way meets its neighbour way,
  the structure's end (portal sill, deck end, abutment) sits at the shared node's road height; along a chain bridge → connector →
  tunnel the heights are continuous with no step at any node; a portal's opening is centred on the road, sill at road level, top at
  road + clearance. Where the old heights are steep apart (> 8 % over the link, judged on the tube's own portal height and the deck's
  graded end, never the ground: an overpass's ends stand on its headroom ramps), one height is decided per joint from the best source
  and given to every structure and connector there (`RoadNetwork.StructureJoins`: NVDB 69's surveyed portal height, else the lowest of
  deck end, portal ground and portal height; the tube portal is pinned, the deck ends there, connectors ≤ 60 m are level). Never let
  each structure take "the ground at its own end": at a cliff the 20 m DTM is off by 5–20 m in different directions for each. When a
  structure moves, check what takes its height from it: paths are pulled only by roads they can reach (`RibbonMesh.StripReach`) and
  carved at their own width (`StripKerbOwnWidth`). Survey: `-previewTunnels` / `-previewAll` structjoins.txt (node_step, grade_kink, steep_connector,
  car_step, car_gap, portal_sill, portal_off_centre, overlap, deck_sag, deck_grade, deck_end_vs_nvdb) = 0; `StructureJoinTests`.
- **One tube, two one-way halves** (owner 2026-12-19, Nibetunnelen: "a large hole in the ground in tunnel, also entry seems to be
  somewhat blocked"): OSM often maps one tube as two one-way ways. Decide once for both: one-way ways running both ways along one
  both-ways NVDB width line each take half its width (`RoadWidths.SplitLines`); a portal node two tube ways share keeps the drawn portal
  on the node (`RoadNetwork.SharedMouthOnNode`); and no portal where a road meets the tube stands higher than another such portal of its
  tube network plus 10 % of the distance between them (`Tunnels.MaxGradeBetweenPortals`; the 20 m DTM reads the hill over a mouth; dead
  ends and underpasses under 60 m are left out). NVDB's tunnel lamps (87) carry
  the road's height through a tube: check a tube's floor against them. Guarded by `NibeTunnelTests`; A/B `-previewSplitTubeOff`.
- **Tubes smooth inside** (owner 2026-12-24: "make sure the inside is smooth an tubelike and no other graphics elements intersect the walls and
  space inside", "asphalt must go all the way to walls"): look from the driver's height, every 20 m, both ways (`-previewInside`), not at counts from
  the centre line. In a tube the road is one asphalt from wall to wall. Tubes that part are one open room on one floor while the lanes touch, then one
  wall stands between them (`TubeWalls`); every face is cut along the line where it enters another tube's room. Tubes that cross keep a roof and a road
  between them (`Tunnels.KeepApart`). A floor that is moved is passed on behind the next joint: no cliff. Guarded by `TubeInsideTests`.
  A rule that knows things in plan view only (house footprints) must ask which level the car is on: houses on the hill stopped the car in the tunnel under them. In a tube the
  road is flat from wall to wall. Drive every changed tunnel once in the browser: the survey of what is drawn did not see what stops a car.
- **Tunnels and avalanche galleries (rasoverbygg)**: tubes graded straight between portals, the mountain stays
  (`Roads/Tunnels.cs`, `TunnelMesh.cs`, `Resources/Tunnel/Tunnel.shader` `_GroundClip`); galleries are roofed roads with
  an open side of pillars toward the valley. Portals: concrete collar, often a lit sign with the tunnel name and length.
- **Ferry quays** (planned, `tasks/plan_20261122_ferries_fuel.md`): ramp (ferjelem) to the water level, waiting lanes
  with markings, a small ticket/shelter building; place from NVDB 64 Ferjekai, never invent.
- **Retaining walls** on hairpins and fjord shelves (stone or concrete), **bus shelters** at OSM bus stops, **snow
  sheds / poles** — always beside the drawn shoulder, never on the lane (`RoadNetwork.Nearest`).

## No structures on roads (owner rule, 2026-12-14)

Pylons, bridge legs / piers / abutments, lamp and sign posts, signal and camera masts, flagpoles, trees, houses and any other
solid never stand on a drivable surface or its shoulder (`RoadConstants.FlatHalf`, junction and area polygons included). Every
placer checks the drawn road + shoulder and moves or drops the object; bridge piers run parallel to the road below
(`Bridges.PierOn`); no kerb or rail where a deck stands on another road (`BridgeMesh` OnOtherRoad). Survey: the crossing audit's
PIER_ON_ROAD / BLOCKED_BY_BRIDGE and the solids count must be 0. Houses (owner decision 2026-12-16): a building whose footprint
reaches a drivable road's carriageway or shoulder by more than 0.3 m (`Buildings.OnRoadBand`, ring sampled every metre, roads on
the ground only: a deck over it or a tube under it is no overlap; pedestrian streets and busways are not drivable) is not drawn and
has no collider. On a town street (minor class, ≤ 50 km/h or a sidewalk tag: `RoadGraph.IsStreet`, owner 2026-12-17) only the
carriageway and its kerb count (`RoadConstants.StreetHalf`): a town street has a kerb and pavement at its edge, not a rural shoulder
(53–61 % of the dropped town houses stood only on that shoulder; owner 2026-12-17). The solids survey counts town streets the same way. Canopies and covered roads keep their own rule; landmarks and stave churches are never dropped, the survey lists
them (the road is probably wrong). Survey: `-previewFloat` "on a road" must be 0.

## No duplicate objects (owner rule, 2026-12-14)

One drawn object per real one. Code thresholds (current): street-light masts under 3 m apart are one mast
(`LightPlacement`); sign plates under 1 m apart are one post (`SignPlacement`, dedupe where the post stands, lessons 2026-12-15); signal points under 1.5 m apart are one pole, one head per kind and facing, more than 4 vehicle heads at one spot is a placeholder: one pole per arm; at a junction one vehicle pole per incoming street, on its right at the stop line (+ median when wide), plus NVDB's far-side pole facing it where NVDB has one (never made up, 2026-12-17), two vehicle poles < 8 m apart by the same road facing the same traffic are one (2026-12-18), none on exit-only arms (`SignalPlacement`, `-previewSignals`, 2026-12-16);
sights within 25 m (`SightRules.DuplicateM`); an OSM way lying for 90 % of its length within its mean half width on a longer way
of the same layer and direction is a second mapping, drawn once (`RoadNetwork.DuplicateShare`). New placers dedupe against what is
already placed with a kind-specific radius; the near-duplicate survey per kind must report 0 or only explained real cases.

## Give the kit a silhouette

Block out plinth, volume and roof at chase-camera distance first. A barn reads by its ramp and broad roof, a church by
its tower, a gallery by its pillar rhythm, a portal by its collar. Keep one recognisable change per variant.

Imported or generated models: check axes, ground pivot and real size next to the car (cars are 4–5 m); give the car
simple box/capsule colliders (`PropColliderPool`, `WallBox`), keep the detailed mesh for rendering only. Layers:
8 Buildings, 10 Props, 11 Water (`ProjectSettings/TagManager.asset`, `World/RallyLayers.cs`).

## Prove the placement

Place it flat, rotated and on steep ground (a Vestlandet fjord road, a Gudbrandsdalen hillside farm). Drive to it,
along it and into it: no hole under the threshold, no lip on the bridge joints (lessons 2026-11-20: square ends by
"nearest wins"), no camera inside the wall (`TileWorld.ClearView`), collider = footprint. Reload and stream the tile
back in from the other side: same result. Shots via `PreviewShots -previewLook/-previewPoses`; rules in EditMode tests.

## Project rules

Plan in `tasks/`; read `tasks/lessons.md` (bridges, tunnels, houses on two sides). Update `unity/README-world.md`,
ARCHITECTURE, CHANGES, Help. Never `git add -A`. More: `.claude/skills/README.md#project-rules`.

_Adapted from `site-3d-game-structures` in MengTo/Skills, MIT © 2026 Meng To — see `.claude/skills/LICENSES/`._

No holes under a structure: see `texture-norwegian-landscapes` ("No holes in the ground"); the car never under snow on a deck:
`build-norwegian-weather`.
