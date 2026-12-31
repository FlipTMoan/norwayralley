# Road, bridge and tunnel heights: the owner's plan against the game

_31 December 2026. Base: main 3e3a58cd. Compared with `tasks/plan_20261230_terrain_road_pipeline_owner.md`. The trial ran offline; it changed no game code._

## In short

- Most of the owner's plan is already in the game, including its height solver. The height datum is not our problem.
- The plan as written (bridges and tunnels with weight 0) makes five known places worse. With NVDB's surveyed heights added it is better than today in most measures.
- Joining decks that share a map node works in the game without a new bake, but there are only 39 such places in the country.

## Status

- [ ] a. Surveyed tunnel mouths (branch `mouths-on`): checks under way
- [ ] b. Decks that share a node share its height: prototype offline only
- [ ] c. The two halves of a bridge tied across: with the owner
- [ ] d. The bridge height table switched on, bridge by bridge: with the owner
- [ ] e. NVDB heights on ground roads where they differ by over 0.5 m: with the owner, later in any case (needs a bake and an upload)
- [ ] f. 0.5 m limit on plan smoothing; NVDB's portal types kept out of the bridges

## 1. Have, partly, missing

Paths are under `unity/Assets/_Rally/Runtime` unless they start with `bake/`.

| Point in the plan | State |
|---|---|
| NN2000, srid 5973 | have: `bake/download_nvdb.py:108`, `Geo/Signs/NvdbSource.cs:59` |
| One centreline source | have: OSM only, NVDB lends heights and tags; matched within 8 m (`bake/gen_mouth_heights.py:17`) and 15 m (`bake/gen_bridge_heights.py:17`) |
| Terrain / bridge / tunnel split | partly: from OSM tags (`Roads/Bridges.cs:110`, `Roads/Tunnels.cs:75`), not NVDB's `medium` |
| Junction nodes locked in plan | have: `Roads/ProfileGrader.cs:154-163` |
| Resampling at 2-5 m | have: 5 m, `Roads/ProfileGrader.cs:22` |
| Horizontal smoothing | partly: corner cutting, no 0.5 m limit on how far a line moves; no clothoids |
| Solver, ground and curvature | have: `Roads/NetworkFit.cs`, weights `Roads/RoadNetwork.cs:352-383` |
| One height per junction | partly: not where a bridge meets the middle of another (the `layered` nodes in `Roads/RoadNetwork.cs`) |
| Weight 0 on spans | differs on purpose: bridges and tunnels get their own profile and are fixed |
| 10-25 m buffer at abutments and portals | missing as such; other rules there (joints, approaches to large bridges) |
| Heights from the surface model or NVDB on spans | partly: a table of 11,434 bridges ships but is off (`Roads/BridgeHeights.cs`); undersea floors on; mouths on this branch |
| Slope limits | partly: checked (`Roads/RoadLaws.cs:35`), not enforced in the fit |
| Carve only ground roads | have: `World/RoadCarveData.cs:14-27` |
| Solve first, then carve | have; no light smoothing of the terrain first |

## 2. The plan's claims, checked

- **EPSG:5973 is NN2000 and 6173 is NN54:** right. But NVDB's API v4 cannot return 6173 (allowed: 5972, 5973, 5975, 4326).
- **Old heights in our data:** no sign of them. On 15,786 flat, open points NVDB minus the terrain model has a median of +0.03 m, half of them within -0.10 to +0.16, and 5.6 % are off by over 1 m. Against Kartverket's NN54-NN2000 grid the slope is +0.06 (0: all NN2000, -1: all NN54). The grid gives -0.24 to +0.30 m at these points; the plan says -0.15 to +0.35.
- **Portals and bridge ends:** at 1,108 portals the median is -0.77 m and 61 % are off by over 1 m; at 18,449 bridge ends +0.17 m and 39 %. The terrain model shows the hillside or the river bank there.
- **Codes T, L, U, B:** right, but there are 13 codes, and ground roads mostly have the field empty.
- **Portals registered as bridges:** right. 1,737 of 29,456 "Bru" objects are of type Tunnelportal; 1,475 bridge lines lie on a tunnel tube.
- **Flicker T-L-U:** one direct L-U change in about 1,600 link sequences at the five places.
- **Not checked:** the N100 slope figures and the 30-60 % overlap rule.

## 3. The trial

300 m around each place: today / the plan as written / the plan with NVDB's heights on all roads.

| | Steepest, % | Crossings under 4.7 m | Spans off the survey, median m | Off the ground, 95 %, m |
|---|---|---|---|---|
| Hump 63.46307,9.44045, PC | 19 / 19 / 10 | 0 / 0 / 0 | 12.3 / 7.0 / 0.1 | 8.5 / 2.0 / 9.4 |
| the same, phone | 53 / 192 / 22 | 0 / 1 / 0 | 0.1 / 242 / 0.2 | 8.5 / 3.7 / 9.9 |
| Økern tunnel | 22 / 15 / 12 | 0 / 17 / 3 | 1.5 / 4.2 / 0.5 | 1.5 / 1.4 / 2.1 |
| Ulvensplitten | 18 / 46 / 24 | 0 / 0 / 0 | 0.4 / 1.9 / 0.9 | 3.2 / 1.0 / 1.7 |
| Kværner | 35 / 2110 / 28 | 1 / 29 / 2 | 2.3 / 6.8 / 0.5 | 3.2 / 2.0 / 2.4 |
| Bergen, Nygårdstangen | 8 / 13 / 13 | 0 / 35 / 0 | 1.5 / 3.2 / 0.7 | 2.5 / 0.9 / 2.5 |

- Weight 0 fails because a smooth line between two banks knows nothing of the road below, and a tunnel cut off at a region's edge has nothing to hold it.
- The third variant is fitted to the survey, so its small distance to it proves little. It has no headroom rule yet. The slope term (lambda 1) was left out and not tested.

## 4. Decks that share a node

- In the whole country 57 nodes have a bridge meeting the middle of another, in 25 PC regions. There 39 deck junctions have two heights today and none with the rule. Kværner (59.90345,10.78325) has a 3 m step.
- Side effects in these regions: steep places 574 -> 566, sudden changes 145 -> 136, too little headroom 22 -> 24, uneven pairs 130 -> 136.
- The lower deck is raised. None of Kværner's ways is in the shipped height table, so the junction comes out at about 18 m; NVDB has 16.2.
- It does not cure Bergen: 955 of 1,326 deck points there are the two halves of a bridge, which share no node (count of the roads helper).

## 5. What to adopt, in order

| | Gain | Cost | Bake and upload |
|---|---|---|---|
| a. Surveyed tunnel mouths | the hump and its kind | 127 KB; about 200 KB of memory (estimate) | no new map data |
| b. Decks sharing a node | 39 junctions | not timed | no |
| c. Bridge halves tied across | most of Bergen | not built, not measured | no |
| d. Bridge table on, bridge by bridge | decks at their real height | the table ships already | no; a rule for the bad ones (Kvelluren bru 0.59 -> 3.87 m) |
| e. NVDB heights on ground roads, where they differ by over 0.5 m (16 % of points) | slopes and cuttings | 1-2 MB by estimate; start time not measured | yes; the site is at 938 of 1,000 MB |
| f. 0.5 m limit on smoothing, portal types | small | small | no |

Not to adopt: weight 0 on spans without surveyed heights, and hard slope limits.

For e the files on disk cover 60,500 km of road with gradient data. Whether municipal roads are among them has not been checked.

Sources: epsg.io/5973 and /6173; nvdbapiles.atlas.vegvesen.no/api-docs/vegnett; register.geonorge.no (FKB code list Medium); Kartverket, "The Norwegian vertical reference frame NN2000".
