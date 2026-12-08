---
name: build-coastal-fishing-life
description: Bring Norway's fishing coast into Grand Tour Norway - harbours and quays, rorbuer on posts, naust rows, stockfish racks (hjell) in Lofoten, fish-farm rings in the fjords, small boats, people fishing from quays and bridges, and an optional fishing stop while waiting for a ferry. Use for coastal and fjord scenery, harbour towns, or a fishing mini-activity tied to the drive.
---

# Fishing coast and fjords

The coast road is half of Norway's driving. The driver should recognise a fishing village from the car: red rorbuer
on posts, fish racks, a working quay, boats, the smell of the sea in the sound.

## Data

- Shore and water: `World/Water.cs` (sea, lakes, fjords), OSM coastline, `Geo/Osm/OverpassSource.cs`.
- Harbours: OSM `harbour=*`, `leisure=marina`, `man_made=pier/quay`, `seamark:*` tags; fish farms
  `landuse=aquaculture` / `seamark:type=marine_farm`; buildings `building=boathouse` (naust), `building=cabin` on posts.
- Ferry quays: NVDB 64 Ferjekai, 770 Ferjesamband (`tasks/plan_20261122_ferries_fuel.md`).

## Look by region

| Region | Signature |
|---|---|
| Lofoten / Vesterålen | red rorbuer on stone/timber posts over the water, wooden A-frame hjeller hung with drying cod (Feb–June), steep peaks behind |
| Helgeland / Trøndelag coast | white and red houses on skerries, long quays, many small boats |
| Vestlandet fjords | naust rows on the shore, fish-farm rings (round floating pens with a feed barge) in the fjord, ferry quays |
| Sørlandet | white wooden harbour towns, leisure boats, a lighthouse |
Rorbuer and naust stand on the shore line, not in the sea and not on the road; tie them to the water mesh height.

## Optional stop: fish while the ferry comes

If the owner wants an activity: at a quay or ferry wait, `idle → cast → wait → bite → reel → keep/release`, with
species by place and season (sei/saithe and torsk/cod from quays, makrell in summer, ørret/trout in mountain lakes),
measured in real play seconds (paused with Help), deterministic per seed so a room agrees, one catch committed once
(a stale button cannot take the next fish). Rewards go to the roadtrip journal (`build-roadtrip-collectibles`), not
to car performance.

## Render cheaply

Instance posts, racks, pens and boats per near tile; boats bob with a shared vertex wave matching the water shader;
gulls as a few sprites; nothing that hides the road.

## Prove it

Shots of a Lofoten village, a Vestlandet fjord with fish farms and a Sørlandet harbour (`PreviewShots -previewLook`);
a drive along the shore at low sun; rack placement on slopes; WebGL 2 frame time.

## Project rules

Plan first; read `tasks/lessons.md`. Update `unity/README-world.md`, CHANGES, Help. Never `git add -A`. More:
`.claude/skills/README.md#project-rules`.

_Adapted from `build-game-fishing` in MengTo/Skills, MIT © 2026 Meng To — see `.claude/skills/LICENSES/`._
