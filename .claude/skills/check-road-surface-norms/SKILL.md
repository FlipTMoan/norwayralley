---
name: check-road-surface-norms
description: Make and keep the road surface of Grand Tour Norway smooth and true to Norwegian road norms (Statens vegvesen handbook N100 road and street design, N302 markings) - especially at street crossings, junction mouths, roundabouts, turns and bends, slip roads, bridges and tunnel mouths. Use whenever road meshes, grading, carving, junction pieces, kerbs, camber/banking or the terrain under roads change, and when the owner reports bumps, steps, gaps, terrain poking through, or odd-looking crossings and turns.
---

# Road surface: smooth, and built like a Norwegian road

_Updated 2026-12-18 (no step where a bridge, tunnel or overpass meets its road: structure joins); 2026-12-16 (rules cleanup: snow and holes rules moved to their canonical skills; widths and flat-across stated here)._

Owner, 2026-12-09: "we also need a way to make sure road cover is smooth and follows the road norms, especially at street
crossings and turns". The road is what the player looks at most and what the car drives on: a 5 cm step makes the car
jump (see JumpTests, `CarSim.GroundVyLambda`), terrain above the asphalt reads as a bug, and a crossing that no road
engineer would build breaks the illusion. Smooth and norm-true are measured, not eyeballed.

## Where the road is made (read these first)

- Centre lines and grading: `Runtime/Roads/RoadNetwork.cs`, `RoadGraph.cs`, `ProfileGrader.cs` (Gaussian σ 60 m long
  profile, embankments/cuttings), `NetworkFit.cs` (heights fitted over the network), `Bridges.cs`, `Tunnels.cs`.
- Surface meshes: `RibbonMesh.cs` (ribbons, mitres, crown), `RibbonMesh.Junctions.cs` (junction pieces, kerb radii per
  corner, fillets), `RibbonMesh.Union.cs` (Clipper2 union of clusters, medians), `RibbonMesh.Gaps.cs`, `RoadStubs.cs`,
  `RoadMarkings.cs` (N302), `RoadWidths.cs` (NVDB 838/583 widths).
- Constants: `Runtime/Core/RoadConstants.cs` (RoadLift, RoadRibbonLift, RoadCrown 0.06 m lift, OverpassClearance 4.9 m, CarveMargin, FillRun/CutRun,
  EdgeTuck, CarveApron ...).
- Terrain under the road: `World/TileWorld.cs` carve (CarveSegment, coarse tiles widen by CellM*1.5),
  `World/TerrainTile.cs`, `Geo/Dem/BundleDem.cs` (coarse 20.48 m + generated noise), fine 1 m WCS tiles.
- Ground the car reads: `IGround` / `ILayeredGround` (road ribbon lift, junction patches `IJunctionSurfaces`).
- Tests: `Tests/EditMode/World/` RoadCover, RoadContinuity, RoadJoin, RoadJunction, JunctionMesh, JunctionUnion,
  RibbonGround, RoadEdgeFit, ProfileGrader, RoadWidth tests.

## The norms to hold (Statens vegvesen N100 / N302 - check the current edition before relying on a number)

Values below are the usual design values; where the code differs, write down why (playability, data quality).

| Item | Norwegian practice (verify in N100) | Check in the game |
|---|---|---|
| Cross slope (tverrfall) on straights | N100: about 3 % from the crown (two-lane) or one-sided | **owner decision 2026-12-16: flat across, no crown** (playability, smooth surface). The carriageway is one flat quad between its edges (`RoadCrown` 0.06 m is a flat lift over the shoulder, not a crown). Do not add a crown or test for one |
| Superelevation (overhøyde) in bends | rises with design speed and falls with radius, rural max about 8 %, built up over a transition | **required** (owner, 2026-12-09): every bend banked towards its inside, see "Banked turns" |
| Superelevation run-off | the cross slope rotates gradually (over the transition curve), never a step | no twist step between adjacent ribbon rows |
| Vertical curves | crest/sag radii by design speed: long, smooth; no kinks | grade change per sample; crest radius vs speed (JumpTests crest) |
| Lane / road width | lanes about 3.0-3.5 m, shoulders by road class; NVDB widths are real | `RoadWidths`: NVDB 583 Vegbredde / 838, then OSM width/lanes, then norm width by class (owner 2026-11-25; replaces the old fixed 10.5 m / 4.5 m). Never re-widen for playability without asking |
| Junction corner radius | by design vehicle and road class: small in towns, larger on main roads (lorry turning) | kerb/edge radius per corner in `RibbonMesh.Junctions` |
| Minor road entering a major road | minor road's grade eased to the major road's cross slope over the last metres (a short flat "platform" before give-way) | the side road meets the main road's surface with no step or kink |
| Kerbs (kantstein) | town streets: a raised kerb (typically 10-16 cm) with a lowered kerb at crossings | **owner decision 2026-12-17: town streets get kerbs, not a gravel shoulder.** A town street (`RoadMarkings.IsTownStreet`: residential, service, living street, unclassified, maxspeed ≤ 50 or a sidewalk tag; paved) carries `RoadMarkings.KerbBit`: `KerbMesh` draws a granite stone `RoadConstants.KerbWidth` 0.15 m wide, `KerbRise` 0.12 m high at the carriageway edge, open at junction/area polygons and other roads' carriageways (side roads, driveways, car parks), none on bridges, in tunnels or on covered samples; Rally/Road draws the shoulder band beyond it as pavement. Drawn only: the car's ground stays flush (no jolt), the band, carve and car ground are unchanged. Nothing may stand on carriageway + kerb (`RoadConstants.StreetHalf`; `-previewSolids`, `-previewFloat`); `KerbTests` |
| Roundabouts | N100: round, central island, outward cross slope | **owner decision 2026-12-16: flat** (no outward slope). `JunctionKind` ring from the shape, drawn flat |
| Markings | N302: centre line by speed, edge lines, give-way/stop lines, crossings (174) | `RoadMarkings` |

## Banked turns (owner, 2026-12-09: "add banking, so that roads are smooth ... sloping turns allowing higher speed")

- **Geometry.** Each bend tilts towards its inside: superelevation e from the bend radius R (from the graded centre line,
  or NVDB curvature 639/640/825 where present) and the road's design speed V (speed limit, NVDB 105). Norm-style
  relation: e + f = V² / (127 R) (V in km/h, R in m, f the side friction the design allows); use the N100 table
  where available, cap e at about 8 % rural (6 % in towns, 0 at junctions and on bridges unless real), never negative
  (adverse) on the outside lane of a two-lane road in a bend. Straights are flat across (owner 2026-12-16: no crown) - do not
  add or test for a crown.
- **Run-off.** The cross slope rotates gradually over a transition length before and after the bend (the whole flat
  section rotates about its centre line from 0 up to e): the rotation per metre is
  bounded, so there is never a twist step (check 3). Ends of the run-off meet the flat straight.
- **Junctions.** A banked road flattens through a junction (the side road meets it as on a straight); a roundabout
  is flat (owner 2026-12-16).
- **One formula everywhere.** The carve under the road, the ribbon mesh, the junction pieces, the markings and the car's
  ground (`IGround.HeightAt`, `RoadConstants.ProfileHeight`) use the same cross section, so nothing pokes through and
  the car drives on what is drawn.
- **Higher speed through banked turns.** The car must feel the bank: on a road tilted by θ the lateral force balance
  gains g·tan θ (the normal force leans into the turn), so the grip-limited cornering speed rises from √(μgR) to
  √(gR (μ + tan θ) / (1 − μ tan θ)). In `CarSim` use the ground's cross slope at the wheels (the four contact points,
  research report item 1) rather than only the height: the gravity component along the slope then pushes the car
  into the turn instead of out of it. Test: on a banked test bend the same car holds a higher speed than on a flat
  bend of the same radius before sliding, and on a flat bend nothing changes.
- **Tests.** Superelevation follows R and V within the cap; run-off rotation per metre bounded; flat across on straights and in roundabouts (no crown);
  flat through junctions; the car's maximum cornering speed rises on banked bends; drive a real hairpin road
  (Trollstigen, Stalheimskleiva) and a fast main-road bend in the browser.

## Measurable "smooth" (write these as tests, run them on real places)

Owner rule (2026-12-14): a road is plane across (flat, or the designed bank in a bend; no crown, owner 2026-12-16) and continuous along the driving direction - no
bumps, steps or waves mid-road. Measure the along-road profile and the cross section on the drawn surface **and** the car's ground
before and after every road, grading, fit, carve or road-body change (`-previewProfile`, below); neither may get worse.

1. **No step**: along every drivable surface the height difference between neighbouring surface points is under
   ~2 cm per 0.5 m (across seams between ribbon, junction piece, bridge deck, tunnel floor, fine/coarse terrain).
2. **No kink**: slope change between consecutive 1 m samples along a lane under a bound set by design speed (a crest
   that launches the car at the posted limit is a bug unless the real road does it).
3. **No twist step**: cross slope changes gradually along the road (rotation per metre bounded).
4. **Nothing above the asphalt**: terrain, verge, kerb apron or another road's skirt never above the road surface
   inside the paved width (+ shoulder), on coarse and fine tiles, during and after streaming.
5. **Crossings**: both roads' surfaces meet inside the junction piece within 1 cm; the minor road's last 10-20 m
   flatten to the major road's cross slope; the corner kerb follows a circular arc of the chosen radius; no hole,
   overlap flicker or double surface.
6. **Turns**: the inside edge of a tight turn has no spike or fold (mitre clamp), the ribbon width stays the road's
   width, markings follow the arc.
7. **Structure joins** (owner 2026-12-18, Hardangerbrua): where a deck or a tube meets its neighbour way, one height at the
   shared node, no grade change over 8 % across it, and a short connector between two structures (≤ 60 m) level between them, not
   fitted to the cliff (canonical rule: `site-norwegian-structures` "Structures join at one height"; survey `-previewTunnels`
   structjoins.txt, `StructureJoinTests`).

Probe with the car itself too: drive the place at the speed limit with the `jump:` log (CarDiagnostics) and the
LOG panel; any take-off on asphalt at or below the limit is a surface defect until proven otherwise.

## Smooth along: what the survey found (owner 2026-12-14, "bumps in the middle of roads", tasks/plan_20261214_road_bumps.md)

Measure with `PreviewShots -previewProfile` (`Editor/PreviewProfile.cs`): the car's ground, the drawn road and the graded line
every 0.5 m along the centre and both wheel tracks, d2 over 1 / 5 / 20 m, radius vs the N100 floor, steps, cross sections, places
mid-road apart from junctions, a cause per place and ±40 m profiles with the nearest-road hit. Run it on the code before a change
too. Rules it taught:
- **The car's ground is a reading of the road, not the road.** Readings can be wrong where the road is right: a run's end point
  kept the flat-band head start past a width change (a plateau, then a drop of the grade times ~3 m); give a run's end no head
  start strictly past it (`Seg.RunA / RunB`), never on the joint itself. Still open: heights are read at the projection onto the
  nearest 5 m segment, which jumps across the inside of a bend sample and stands still outside it (a 2 cm step on a 12 % helix of
  R 40 m); reading them between the ribbon's cross lines fixed the helix but added small kinks on real roads (Lillehammer: 2–5 cm
  wheel-track kinks ×2.3), so it was left out — measure an A/B on real places before shipping a reading change.
- **A run-off is rounded.** A constant rotation rate that starts and stops at a corner is a kink in each wheel track's grade
  (u × rate); `Banking` rounds the corners with two moving means and keeps every flat sample exactly 0.
- **One quad across the carriageway cannot follow a twist or a turn on a grade.** The ribbon has no centre row; segments whose bank
  changes or whose cross lines turn on a grade get extra stations on the chord (`RibbonMesh.TwistTolerance`).
- **A mound or any target step in the network fit is smooth by construction** (curvature term over shared nodes and through joints);
  look elsewhere before blaming it, but do check joints that are not "through" (turns > `ChainMaxTurnDeg`).
- **Underpasses** (a road over a short tube without a shared node): the DTM bridges the opening, so a tube graded from its portals'
  ground stands in the embankment; `Tunnels.NetworkProfiles` keeps the crown `UnderpassRoof` under every road crossing over it.

## Tracks in and across streets: the road wins (owner 2026-12-17, Solli plass, Oslo)

"Tram rails in the street like this should not block the cars." Where a tram, light rail or railway meets a surface a car drives on
(a carriageway, a junction piece, a car park), that surface is the car's ground and is drawn whole:
- Rails are visual only: flush grooved strips `RailMesh.Lift` (3 cm) over any paved surface (street, junction piece, car park, square);
  sleepers and the 16 cm rail head only on a gravel bed. No collider.
- No railway or tram bed over a junction piece or car park (`RibbonMesh.DrivableUnder`); the bed stops at the drivable surface.
- A busway (bus and tram lanes, `embedded_rails=tram`) keeps its own width, never the NVDB width of the street around it (Henrik
  Ibsens gate: 18 m of busway drawn over both carriageways). Where a bus / tram or pedestrian street still overlaps a car road, the car
  road answers on its carriageway and shoulder (`TileWorld.CarRoadWins`): the car's ground and learner mode follow the car road.
- A polygon open to cars wins over one closed to them where both lie (`RoadGraph.TopPatchAt`), and past a bridge deck's carriageway a
  ground road's carriageway at the deck's height wins over the slab top (`TileWorld.HeightAt`). Open: at two Oslo bridge ends on
  tram streets (Nybrua 59.9177,10.7591; 59.9038,10.7673) the car's ground still stands 0.13–0.37 m over the drawn street (survey `raised`).
- Lines away from roads keep their bed. Guard: `-previewTrams [R]` (in `-previewAll`): every track walked at 0.5 m, both rails and
  0.6 m beside; closed / learner / raised (> 3 cm) / collider places on a car's surface = 0. `TramStreetTests`.

## Workflow

1. Reproduce at a real spot (`?drive=LAT,LON` or a route) - junctions in a town grid, a hairpin (Trollstigen), a
   motorway slip road, a bridge end, a tunnel mouth, a roundabout. Screenshot from the chase camera and from above.
2. Measure with a test before changing code: sample the built surface (ribbon + pieces + terrain) on a grid along the
   road and assert the checks above; make it fail on the defect.
3. Fix the root cause (grading, piece geometry, carve band, seam heights) - not a bigger lift or margin, which only
   hides the defect and makes the road float.
4. Re-run all EditMode tests; re-check the same spots in the browser (dev build, localhost:8091) and drive them.
5. Record the place and the fix in `unity/README-world.md` (roads section); norm deviations go in a table there.

## Rules owned elsewhere (one home each, see `.claude/skills/README.md#rendering-rules-index`)

- Car never under snow, snowbank continuity: `build-norwegian-weather` ("Snow on and beside the road"). A car that vanishes in
  summer too is a stacked road surface, not snow - that one is this skill's.
- No holes in the ground, rivers drawn full width: `texture-norwegian-landscapes` ("No holes in the ground").
- No structures on roads, no duplicate objects, tunnels natural, bridge headroom: `site-norwegian-structures`.

## Project rules

Plans for non-trivial changes in `tasks/<name>_<yyyymmdd>.md`; lessons in `tasks/lessons.md`; docs (README.md,
ARCHITECTURE.md, unity/README*.md, help text) updated with behaviour changes; tests before "done"; verify in the
browser; never `git add -A`; push only when asked; one Unity batchmode process at a time (`flock ~/rally-bake/unity.lock`).
