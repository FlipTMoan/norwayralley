---
name: site-norwegian-structures
description: Fit built structures to real Norwegian terrain in Grand Tour Norway - houses on slopes, bridges, tunnel portals, avalanche galleries, ferry quays, retaining walls, bus shelters and other solid roadside objects - so the drawn footprint, the carve, the car's ground and the collider agree. Use when something floats, sinks, blocks a road, lets the car through, or needs a new structure type.
---

# Structures on real ground

One structure, one action that must work: the car drives over the bridge deck, past the house without clipping its
corner, into the tunnel without hitting the portal. Settle scale, footprint, ground contact and collider before
surface detail.

## Fit to the site

- **One local frame** per structure: footprint ring, entrance, pads and connection points are expressed in it and
  moved together (`Buildings.cs` keeps rings in metres from the box centre; boxes in EPSG:25833).
- **Slopes**: sample several points round the footprint. Houses stand on a level pad the carve flattens (`CarveSegment`
  with A == B, like terrain.js `flattenPad`) and a plinth sunk into the slope; the visible plinth is typical in Norway
  (concrete or stone base, taller on the downhill side). Check the threshold and both ends.
- **Bridges**: two surveyed ends, a continuous deck graded bank to bank (`Roads/Bridges.cs`, `BridgeMesh.cs`); the deck
  is the car's ground via `ILayeredGround` while the car is on it; spans carve nothing. Guard rails and piers are solid.
- **Tunnels and avalanche galleries (rasoverbygg)**: tubes graded straight between portals, the mountain stays
  (`Roads/Tunnels.cs`, `TunnelMesh.cs`, `Resources/Tunnel/Tunnel.shader` `_GroundClip`); galleries are roofed roads with
  an open side of pillars toward the valley. Portals: concrete collar, often a lit sign with the tunnel name and length.
- **Ferry quays** (planned, `tasks/plan_20261122_ferries_fuel.md`): ramp (ferjelem) to the water level, waiting lanes
  with markings, a small ticket/shelter building; place from NVDB 64 Ferjekai, never invent.
- **Retaining walls** on hairpins and fjord shelves (stone or concrete), **bus shelters** at OSM bus stops, **snow
  sheds / poles** — always beside the drawn shoulder, never on the lane (`RoadNetwork.Nearest`).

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

## No holes in the ground (owner rule, 2026-12-15)

No holes anywhere: an unknown height is NaN (skip, wait, or blend over what is known), never 0 ("the sea"); a carve is never
deeper than the feature drawn in it and is always covered (water surface, road, tube); no gaps at tile/LOD seams. A river bed
lowered under water must have that water drawn (a sloped river area is drawn down its valley, `Water.AddSloped`). Survey before
"done" on any terrain, carve, water, road-ground or streaming change: `PreviewShots -previewPits` (`Editor/PreviewPits.cs`, writes
`pits.txt`: drawn ground > 3 m under both the natural DTM and any water over it, outside tunnels, decks and road cut slopes) in the
13 survey areas + the reported spots; `pits` must be 0.
