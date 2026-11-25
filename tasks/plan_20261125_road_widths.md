# Roads as wide as they are (2026-11-25)

Owner's decision (2026-11-25): draw every road at its real width, NVDB measured widths first, because the widened roads
(10.5 m two-lane, 4.5 m one-lane for every road) made split carriageways and ramp clusters overlap at junctions.
Replaces the 2026-11-23 "keep 10.5 m for playability" decision (norms_20261123_vegvesen_roads.md §B1).

## Width per 5 m sample (Rally.Roads.RoadWidths)
- [x] NVDB 838 Vegbredde beregnet (Dekkebredde 9537, else Kjørebanebredde 9800 + 0.5 m), else 583 Vegbredde historisk
      (5555 / 5556 + 0.5) — NVDB's datakatalog says 583 only where 838 has nothing. Fetched with Vegdekke (241) in the
      surfaces lane (`NvdbSource.FetchSurfaces`), matched like Vegdekke (nearest within 12 m) but only lines running along
      the road (≤ 30°). Footway objects (trafikantgruppe G) skipped. A one-way OSM way ≥ 2.5 m off a both-ways NVDB line
      (adskilte løp "Nei") is one of OSM's two halves: half the width (also when the line runs along it but the width is
      ≥ 1.6 × the way's own).
- [x] OSM `width`, else `est_width` (RoadTags + RoadsVersion 2: cached road regions are asked again).
- [x] Norm by class / lanes / one-way (N100 §C.3, §D.1.3.1; ramps one 3.5 m lane, 4 m paved).
- [x] Running median over ±2 samples, rounded to 0.25 m, stretches under 40 m absorbed; runs cut where the width changes
      (like a material change), mitred end to end and tapered to their mean over 10 m (joint gaps rose with plain steps).

## What follows the width
- [x] carve (flat band, cut-through `RoadConstants.CutOf`), ribbon rows, shoulder `ShoulderOf(half)` (0.75–1.5 m), skirts
- [x] markings: two-lane from 6 m paved (`IsTwoLane`), edge line inset by N302 Table 5.3 (`EdgeInset`), 0.15 m lines from
      7.5 m paved (`RoadMarkings.Wide`); Rally/Road mirrors ShoulderOf / EdgeInset; asphalt edge ragged about the carriageway edge
- [x] bridges, tunnels, car ground / on-road test, signs, lights (mast by two-lane), verges, finish gate: per hit / per run
- [x] junctions: through pairs, joints and continuations accept two sides of one road with different widths
      (`SameRoad`: within 1 m half width, both one- or both two-lane); main-road edge per piece's own width
- [x] gaps under 3 m between runs side by side paved (`RibbonMesh.GapPaving`): no gravel slivers between a street's halves or
      parallel service ways
- [x] a car in a tunnel reads the floor 1 m past the wall (narrower tubes: one 20 fps step crossed the 0.6 m wall)
- [x] survey (PreviewJoins) reads the drawn per-run width; driver's-eye shots stand on the nearest carriageway

## Verification
- [x] EditMode + PlayMode in the clone; RoadWidthTests (resolution order, NVDB parsing / halving, run cuts, carve, ribbon,
      markings, width step at a joint, junction with two widths)
- [x] live survey before / after (Drammen, Lillehammer, spots20), bench (top-8, worst step), acceptance sheets, width check
