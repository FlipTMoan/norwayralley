# Test spots: owner reports turned into general rules

Updated 2026-12-24. Every spot the owner reports is fixed as a rule for its whole class. That rule is then checked here and at
similar spots, using the survey across the standard areas. After any change to that kind of object, re-check the spots of
the same kind. Agents add a row when they take a spot report.

Status: **fixed**, **open**, **in progress**, **data** (needs a data re-bake).

The general rules are indexed in `.claude/skills/README.md` "Rendering rules index" with their canonical skill. The crossing audit
counts (PIER_ON_ROAD, BLOCKED_BY_BRIDGE, TUBE_GAP, TREE_IN_TUBE, CROWN, MISSING_SEP, ROAD_ON_ROAD, ...) come from
`PreviewShots -previewTunnels` (`unity/Assets/_Rally/Editor/PreviewTunnels.cs`, in the project since 2026-12-16), the solids count
from `-previewSolids`, the near-duplicates from `-previewDupes`. `unity/Tools/surveys.sh spots` runs `-previewAll` at every spot
in this file (first column), `surveys.sh areas` in the 13 standard areas.

## Bridges

| Lat, lon | Place | What was wrong | General rule | Guarded by | Status |
|---|---|---|---|---|---|
| 61.11643, 10.44596 | Mesna, E6 | Deck in four ways, 3.5 m steps at the joints | Bridge ways laid end to end are graded as one deck (`DeckChain`) | crossing survey deck_steps; `BridgeSplitIntoWays_OverARoad_IsOneDeck…` | fixed |
| 59.93927, 10.78240 (route `?route=osrm:59.95337,10.76482;59.94898,10.72896;driving`) | Ring 3 Storoveien at Sinsen, Oslo (OSM 311606466 → 141145849 + slip road 4239254) | 2026-12-20 "Huge bump in road": the bridge way ends where the trunk and a slip road both start, all three on the bridge; the chain stopped at that split, so each deck was graded alone and they ended 3.3 m apart at the shared node (105.5 / 108.9 m); the car met a 70 % ramp in the last 5 m and stopped | At a split on the bridge (three or more bridge ways end at a node, nothing else meets: `DeckSplit`) every deck ends at one height, the highest of their own ends with their headroom lifts; along the decks from split to split a lower split is raised to within 5 % of a higher one (`SplitHeights`; Nylandsveien at Oslo S, splits 8 m apart) | profile survey d2_5 on the deck; `-previewTunnels` deck_steps; `BridgeSplittingOnTheDeck_OverARoad_NoStepThroughTheSplit…`, `TwoSplitsOnTheBridgeCloseTogether…` | fixed |
| 61.15621, 10.41110 | Gudbrandsdalsvegen over the E6 | Piers across the lanes; low headroom; the car vanished under the road | Piers run parallel to the road below; headroom over the deck's whole width; no wall where a run splits mid-deck | PIER_ON_ROAD, BLOCKED_BY_BRIDGE; `BridgeOverARoadAtAShallowAngle…` | fixed |
| 61.45330, 10.18460 | Tromsa bru, Fåvang | Overlapping link decks drew rails and kerbs across each other's lanes | No kerb or rail where it stands on another road (`OnOtherRoad`) | BLOCKED_BY_BRIDGE; `OverlappingDecks_NoRailOrKerb…` | fixed |
| 61.14674, 10.41354 | E6 near Lillehammer | Untagged crossing needs a bridge | Untagged crossing with high banks gets a deck (`DryCore`) | crossing survey; `UntaggedRoadOverARoad…` | data: the bundle holds the E6's old alignment; an OSM re-bake removes it |
| 61.1300, 10.4449 | Industrigata under Rv 213 | Tube under a tagged deck | Short tube under a tagged deck is drawn open; the deck keeps its headroom | MISSING_SEP; `ShortTubeUnderATaggedBridge…` | fixed |
| 63.66298, 9.09120 (also Nygårdstangen / Nygårdsbroen, Bergen, E39 decks) | Knarrlagsundet bru, Fv 6448 (Hitra) | "The car only goes forward even if I press the brake": in December the road is Ice (DkC, O1 coast) and the default summer tyres brake at 0.016 × 21 m/s², less than the deck's 2 % downhill takes back (owner's tyre tuning, unchanged). Found with it: every deck and tube took winter class DkC, so salted trunk bridges were ice | The winter class is that of the road the car is on at its level: deck, tube, else ground (`TileWorld.RoadUnder`, `GameController.WinterClassOf`) | `-previewBrake` winter_class_mismatch 0 (trd + bergen, 20 Jan: 36 → 0); `WinterRoadLayerTests` (2) | fixed (class); summer tyres on ice: owner's decision |
| 60.48329, 6.82438 (Vallavik end, heading 344°) and 60.47322, 6.83686 (Bu end, heading 159°) | Hardangerbrua, Rv 13 (OSM 71221277 + 718438249) into Vallaviktunnelen and Butunnelen | "Tunnel has opening high above bridge" at both ends, "the bridge seems to be placed too low": deck ends from the 20 m DTM at its end nodes (31.8 / 57.7 m), portals from the DTM at theirs (50.3 / 69.4 m), the 13 / 15 m links between them climbed 18.5 / 11.7 m, the deck fell 26 m across the fjord. NVDB 69: portals at 52.05 / 50.6 m | Structures join at one height: where a deck runs into a tube portal (directly or over ≤ 60 m of links) and the old heights are > 8 % apart, one joint height (NVDB 69's portal height, else the lowest of deck end, portal ground and portal height) for the portal, the deck's end and level links; no deck clearance over the smeared cliff within 60 m of a joined end. Paths are not pulled by roads they cannot reach and are carved at their own width (a cycleway over the Bu portal had dug a pit) | `-previewTunnels` / `-previewAll` structjoins.txt (node_step, grade_kink, steep_connector, car_step, car_gap, portal_sill, portal_off_centre, overlap, deck_sag, deck_grade, deck_end_vs_nvdb); pit survey; `StructureJoinTests` (5) | fixed (deck 52.05 → 52.4 → 50.6 m, all joint ends ok; 14 areas equal or better but one pit sample at Butunnelen's other portals and one at a Stavanger cycleway cut, tasks/todo.md); renders after the fix wait for the GL reboot |

## Tunnels, pipes and underpasses

| Lat, lon | Place | What was wrong | General rule | Guarded by | Status |
|---|---|---|---|---|---|
| 59.92898, 10.80638 | Økerntunnelen, the east mouth, from the road down to it | dark sheets of grass across the lanes inside, until 45 m before the mouth | the tube is whole for who comes down a road falling to it (12 m in 100) | TunnelTests.ADriverBeforeThePortalLooksIntoTheTube | repaired 2027-01-01, not seen in the browser yet |
| 59.90660, 10.74400 | Bjørvikatunnelen, driving east | the car rolled at 30 km/h into a stretch of tunnel not drawn yet | no crawl over undrawn road in a tunnel or on a bridge; the squares on the road ahead are built first | StreamGovernorTests, WayAheadTests | fixed 2027-01-01, not published |
| 60.69710, 9.00057 | Ål | Canyon along the road (railway tunnels) | Short underpasses on flat ground are drawn open; no pits at unread tiles | tunnel round counts | fixed |
| 61.09189, 10.43352 | Service pipe under the E6 | Tube crown came up through the road | A road crossing a tube stays above crown + 0.6 m (`UnderpassCrowns`) | CROWN; `Underpass_UnderATrunk…` | fixed |
| 61.52920, 10.14504 | Circle K Ringebu | Forecourt `tunnel=covered` was drawn as a tube | `covered` is an open road; `building=roof` is a canopy on posts | tube-in-open count | fixed |
| 61.12235, 10.44346 | Mosoddentunnelen, E6 (way 19540412, tube) | Trees through the tunnel wall: the tube stands in the open for ~70 m, trees on the low ground beside it | No tree within 8 m of a tube's outer wall where its cover is under 10 m (carve mask, CPU and GPU: `CarveSegment.TunnelTreeMargin`) | TREE_IN_TUBE (13 areas 18 → 0, spots 5 → 0, small area 4 → 0); `TubeOutOfTheGround_NoHoleInTheShell_NoTreesAgainstItsWalls` | fixed |
| 61.12112, 10.44472 | Mosoddentunnelen south mouth | Hole in the roof: the tube was hidden above the ground (shader clip, camera outside) beyond 12 m from the portal, the ground there only 0.4–1.4 m over the road | A tube piece with any vertex above the ground is never hidden; caps between runs never hidden; pieces overlap 4 cm at cuts (hairline cracks) | TUBE_GAP (clip + rays from inside; spots 65 → 0, small area 28 → 0); same test | fixed |
| 58.92511, 6.09261 (heading 88°, 15 m inside the west portal) | Nibetunnelen, Rv 523, Oanes (OSM 1157461612 + 35541441, one NVDB tube) | "A large hole in the ground in tunnel, also entry seems to be somewhat blocked": the two one-way halves of one tube took different widths (8.3 / 4.15 m, NVDB 838 8.3 m), their portals were moved in apart (20 / 17 m) so the wide half's wall and face stood in the other lane, and the east portals took the hillside (70.6 / 73.6 m, NVDB lamps 50.1 m): 22 % climb, crown out of the hill | One-way ways both ways on one both-ways NVDB line are halves (`RoadWidths.SplitLines`); a portal node shared by two tube ways keeps its portal on the node (`RoadNetwork.SharedMouthOnNode`); no portal over another one + 10 % of the distance along the tubes (`Tunnels.MaxGradeBetweenPortals`) | `NibeTunnelTests` (3); `-previewTunnels` TUBE_GAP, portals.txt; `-previewSplitTubeOff` A/B | fixed, renders pending (GPU) |
| 59.95327, 10.75948 and 59.95339, 10.7571 (westbound, south shoulder) | Tåsentunnelen, Ring 3, Oslo (OSM 311648213 / 4341399 under Kaj Munks vei and Bergrådveien) | "The tunnel is undrivable" (2026-12-20): the car stopped on the tube's shoulder against sign posts. Street plates over the shallow tube (bus stop, speed hump, zone, 40 km/h) took the tube as nearest road, or kept the street but every post's height was asked with no level (`HeightAt`, NaN asker counts as in the tube at any depth), so the posts stood on the tube floor; tunnel plates set back into one tube's wall stood on the floor of the overlapping twin tube | A plate belongs to the road at its level (`SignPlacement.RoadOf`: the road on the ground where its posts reach, the tube when NVDB's height is > 2.5 m under it); a post stands at its road's level (`SignPost.Level`, `TileWorld.HeightAtLevel`); no post in another tube's room (`SignPlacement.OtherRoadBand`). Python model over Norway: 1 264 post spots (2 118 plates, 395 tube ways) on tube floors before, 3 after | `TunnelSignTests` (3) | fixed in clone tunnelsplit, Unity checks pending |
| 61.09885, 7.48022 (Fodnestunnelen; any registered tunnel) | Lærdal | Owner 2026-12-23: "Does veivesenet have tunnel info? Is this used in getting things right?" (1 of 3: the name) | A tunnel of 100 m or more says its name and length on entering, from NVDB 67 (`Geo/TubeTags`) | `TubeDataTests`; log `place: entering` | fixed |
| 62.24514, 5.89583 (Eiksundtunnelen, T8,5); 59.90763, 10.74582 (Bjørvikatunnelen, a box); 58.88529, 9.22207 (Nygård, underpass) | Tube size and shape (2 of 3) | A T8,5 was 11 m wide, a rectangular tunnel and an underpass had a mountain tunnel's arch; a road outside wider than its tube ran into the portal's side | The registered profile is the tube's width; the road gives way to it, inside and before the mouth; lids, rectangular tubes and unregistered tubes under 60 m are boxes | `-previewTunnels` WALL_ON_ROAD 0 where both tubes are registered; `TubeDataTests`; `-previewTubeShapesOff` | fixed |
| 59.90167, 10.78250 (heading 115° / 295° and 151° / 331°) | Vålerenga, Oslo (tubes OSM 1254087882 and 311012201) | "does not look nice, asphalt must go all the way to walls, and other features intersection" (2026-12-24): gravel shoulders with a ragged edge inside the tube; two tubes that cross ran through each other, 1.6 m between their roads | In a tube one asphalt from wall to wall; tubes that cross keep a roof and a road between them (`Tunnels.KeepApart`) | `-previewInside` (HOLE, WALL_IN, ROAD_IN, FOREIGN = 0); `TubeInsideTests` | fixed |
| 60.48923, 6.82294 (start `?drive=60.48860,6.82300`, full gas north) and 58.17893, 7.11473 | Vallaviktunnelen, Rv 13; Rossåstunnelen, E39 | The road rose 4 m in 5 m and threw the car through the roof (found by our survey 2026-12-24, old); Rossåstunnelen 12 m, and with only the border mended the step moved to its portal by Kvellandsbrua, 58.18473, 7.10520 | A tunnel that crosses a road region's border is worked out from the same input on both sides, and the region a portal lies in decides its height (`SharedTubes`, `NeighbourTubes`) | `TubeBorderTests`; `-previewTubeNets`: borders and mouths | fixed in code, not driven yet |
| 59.89936, 10.75726 (start `?drive=59.8998,10.7573`, full gas) | Bjørvikatunnelen, a ramp | The two regions' floors were 4.5 m apart on their border (2026-12-24, came with that day's floor rules; seen in the survey, not driven. The car that got stuck at this start leaned on the wall: another fault, in `CarSim.ApplyWallHit`) | A tunnel's registered profile is worked out from what all its regions know (`SharedTubes`) | `TubeBorderTests.…SameProfile`; `-previewTubeNets` | fixed in code, not driven yet |
| 59.90666, 10.73787 | Akershus festning, the gate road (OSM 131444633) | The rampart stood across the road, solid (found by our survey 2026-12-24) | Ramparts are open where a car road goes through them (`Buildings.OpenAtRoads`) | `LandmarkTests.ARampartIsOpen…`; `-previewInside` STOP = 0 | fixed in code, not driven |
| 59.90122, 10.78373 and 59.90163, 10.78256 (start `?drive=59.90239,10.78240`) | Svartdalstunnelen at Vålerenga | The car stopped dead by nothing one can see, or was thrown aside, and the camera went into the car (found in our own drive 2026-12-24, old): a house on the hill over the tunnel pushed it, by its footprint in plan view | House footprints and the camera's house rule are off for a car in a tube or on a deck (`TileWorld.OffTheGround`); the camera asks at the car's level (`CameraRig.Level`) | `-previewInside` STOP = 0; `TubeDataTests.AHouseOnTheHill_…`; `CameraRigTests` | the stop: fixed, driven through in the browser (build 6cca845); the camera: fixed in code, drive pending |
| 59.90130, 10.78329 and 59.90133, 10.78442 | Vålerenga, Oslo | An edge across the asphalt where the tube gets wider; a sand-coloured ledge of one floor over the other road's edge line | In a tube the road is flat from wall to wall (`RoadConstants.TubeLift`), widths at a joint follow the same rule as along the tube (`RoadGraph.LeaveRoom`); the wall begins before the floors part (`TubeWalls.NoseGap` < `FloorGap`) | `-previewInside` EDGE, WALL_IN; `TubeInsideTests` | fixed (survey 2026-12-24: 4 of 484 views left, 2 of them the tube's own signs); a small patch is left at 59.90131, 10.78076 |
| 59.91119, 10.72530 (from Filipstad `?drive=59.910055,10.717955`); 59.90667, 10.74536 | Festningstunnelen at Vestbanen; Bjørvika | "make sure the inside is smooth an tubelike and no other graphics elements intersect the walls and space inside" (2026-12-24) | Wavy strips at the wall foot, flat wall ends and ledges at the ramps, holes to the sky, a sudden one-lane stretch | See README-world "Tubes smooth inside" | `-previewInside` | fixed |
| 59.80549, 5.73643 (Halsnøytunnelen, 25 m in); 60.81757, 7.54765 (Botnatunnelen, 45 m in) | Tunnel entrances (3 of 3) | The OSM tube starts before the real one; elsewhere our own rule had moved the portal further into the mountain than it is | The portal stands where NVDB's tube (67) ends and a portal (69) stands, while the ground covers the crown and nothing is dug out of a mountain | `ThePortal…` in `TubeDataTests`; `-previewTubeMouthsOff` | fixed |

## Roads, carriageways and junctions

| Lat, lon | Place | What was wrong | General rule | Guarded by | Status |
|---|---|---|---|---|---|
| 59.90172, 10.76039 | The small roundabout under Kong Håkon 5.s gate, from the south-west, LEARNER with HOLD | the car ran straight on to the ring's outer edge, slid and stayed there: HOLD had let go (no barrier there) | HOLD lasts where the game or LEARNER takes the speed | SpeedHoldTests | HOLD repaired 2027-01-01, not seen in the browser yet; that it runs wide in so small a ring is left |
| 61.24540, 10.43634 | Granrudmoen, E6 | The two carriageways stood 0.5 m apart; no median barrier | Paired carriageways are graded together; a median barrier is placed from NVDB, with a fallback rule | `-previewPairs`; `MedianPairTests` | fixed (NVDB barrier data waits for the data publish) |
| 59.91469, 10.71805 | Solli plass / Henrik Ibsens gate, Oslo (busway 317844855, `embedded_rails=tram`) | "Tram rails stop the car": the busway between the two carriageways had taken NVDB's 18 m street width, lay over both, closed to cars (learner held the car) and 0.1–0.5 m higher; rails on sleepers over junction pieces | Tracks never block a car: rails flush on any paved surface, no bed over a junction piece or car park, a busway keeps its own width, a car road answers on its carriageway and shoulder (`TileWorld.CarRoadWins`). Similar spots: the Oslo, Trondheim (Gråkallbanen) and Bergen (Bybanen) surveys | `-previewTrams` closed / learner / raised / collider = 0 at the spot (before: learner 37, raised 37), Trondheim 0, Bergen learner / raised 0; Oslo area: 11 raised places at two bridge ends on tram streets (Nybrua 59.9177,10.7591; 59.9038,10.7673) open; `-previewTramCross` henrik_e STOPPED (52 learner holds) → passes; `TramStreetTests` | fixed at the spot; bridge ends open |
| 61.0993, 10.5030 | Ågårdvegen | Driveway stood 1.7 m off the road | A dead-end way whose loose end lies on a road is tied to it (≤ 3 m) | ROAD_ON_ROAD | fixed |
| 63.43642, 10.62738 | Vikhammerdalen × way 815964560, Malvik (Trondheim east) | Asphalt not continuous at the mouth of the side road | A road's surface is continuous along its length and across joins and junctions; material changes only on a real change ≥ 50 m (`RoadGraph.MinSurfaceRun`, NVDB line must run along the way) | `-previewAsphalt` (gaps, short runs, terrain above); `AsphaltContinuityTests` | open: material rule fixed; at the spot carved ground is 0.38 m above the side road mouth and the main road has a 10 → 6.75 m width step at the node |
| 71.07198, 28.24512 (heading 92°, `&detail=near`) | Track OSM 560526443 at its dead end, Gamvik | 2026-12-26 "Road hanging air": the plate cut straight off at the end; along the side a gap of 0.3-0.5 m between the gravel edge and the skirt (coarse terrain only) | Every road end goes into the ground; the shoulder's edge is whole over the coarse terrain, skirts reach the ground (`RibbonMesh.Ends`, `FollowGround`, `_RoadRim`) | `PreviewShots -previewEnds`: open ends 0, gaps to the skirt 0; `DeadEndTests` | in progress (branch road-sand) |
| 59.95218, 10.76111 | Ring 3 junction, ways 338680314 / 338680315 with slip roads 4341401, 147687356, Oslo | 2026-12-26 Pale gravel bands right across the carriageway | A narrow junction polygon is asphalt all over: UV0.x = 0 inside is no edge (Rally/Road) | `PreviewShots -previewEnds`: bands.txt; picture | in progress (branch road-sand) |
| 59.93554, 10.78039 | A slip road joining at Sagene, Oslo (12.5 km GPS drive, 7,045 m) | 2026-12-28: the white edge line zigzags in steps, a kerb runs between the two lanes; the same in c19 and cand10 (e5894f00) | OPEN: cause not looked for | pictures only | open |

## Terrain and water

| Lat, lon | Place | What was wrong | General rule | Guarded by | Status |
|---|---|---|---|---|---|
| 59.97443, 10.64687 · 59.96403, 10.65864 · 59.95503, 10.70235 | Small roads on steep slopes round Ring 3, 8 places | a shelf dug 16 m into the slope above the road, 4 to 8 m deep, closed in by the ground of a higher road | on the coarse grid a cutting is no wider than the road needs | CarveJobTests.OnCoarseCells_ACuttingIsNoWiderThanTheRoadNeeds, pit audit | repaired 2027-01-01 |
| 59.97443, 10.64687 | The same place, behind the red house | a pit of 7.9 m is left: the cut above the lower road runs against the ground the higher road holds | none yet | pit audit round Ring 3 (13 holes) | OPEN 2027-01-01 |
| 59.96403, 10.65864 | Between the end of a small road and the road above it | a dark steep face of 10 m and more across the slope, where the higher road's bank meets it; no hole by the audit | none yet | pictures only | OPEN 2027-01-01 |
| 59.92715, 10.80000 | Økernkrysset, seen from 59.92699, 10.79991 to the north-east | the roundabout's edge as a strip in the sky, no ground under it | a lower road keeps the ground down over its own width, not the coarse tile's widened one | CarveJobTests.OnCoarseCells_AHigherRoadsBandGivesWayFurtherOut, Tools/drivescan BEDS | repaired 2027-01-01, not seen in the browser yet |
| 61.23538, 10.43981 | Gudbrandsdalslågen, Øyer | River tiny | River areas running down a valley are drawn full width | river area survey; `WaterTests…FullWidthDownTheSlope` | fixed |
| 61.44635, 10.19722 | Fåvang | River dry | Same rule | Same survey | fixed |
| 61.23771, 10.43838 | Øyer | Huge holes | Road ground is held loaded for the whole build; a read of a missing tile is counted | `-previewPits` | fixed |
| 61.30613, 10.30353 | Tretten | Black wedges in the mountains | Unknown | `-previewPits` does not detect them | open (2026-12-16: not road trenches, not DTM data; unchanged by the trench fix) |
| 62.00797, 7.63016 | Breiddalsvatnet, Fv258 Gamle Strynefjellsvegen | Lake over the road (1.34 m) | Drawn water stays 0.3 m under any road on the ground (small lakes lowered, wide lakes cut around the road, rivers capped) | `-previewPits` "water over roads"; `WaterTests.ALakeNeverStandsOverARoad…`, `…WideLakeIsCutAroundARoad…` | fixed (0 along Fv258 and in 4 areas) |
| 67.89550, 13.02971 | Sørvågen, Lofoten | Huge hole | A step under 1 m in a road's height fit carries no slope (a border pin next to a node) | `RoadTrenchTests`; `-previewPits` trench list | fixed |
| whole bundle | all terrain cells | Holes in the data? | No nodata, no spike or pit over 100 m, no sea-level hole inland, no seam between cells | `bake/verify_bundle.py` | 1 pit, 16 seams (Finnmark) in the data |
| 60.41546, 5.94287 | Samnanger (bundle cell 0_821); also 61.67017, 12.07670 (42_835) and the seam cells 115\|116_952–960 (70.46022, 27.13306) | Bundle check: a 136 m pit in the coarse terrain (DTM 10 2021 void), a 137 m two-sample pit the check missed, 16 cell-edge seams of 2–9 m | Coarse terrain is the 10 m average (`-ovr NONE`). Voids over 100 m below the samples two away are filled (`bake_terrain.fill_pits`). Shared cell edges are identical | `verify_bundle.py` (pits incl. ring of two, seams, sea holes asked of DTM 10), `bake_terrain.py --self-test`, `-previewPits` at the spots | data (staged in rebake1217, not published) |

## Traffic signals

| Lat, lon | Place | What was wrong | General rule | Guarded by | Status |
|---|---|---|---|---|---|
| 59.93556, 10.69126 | Smestad X160, Oslo | 8 heads side by side ("9 copies"): NVDB put all 5 points / 8 heads at one coordinate | More than 4 vehicle heads at one spot is a placeholder → one pole per arm; one head per kind and facing on a pole | `-previewSignals` crowded / repeated (spot, oslo, trd, bergen → 0); `HeadsStackedAtOnePlaceholderSpot_OnePolePerArm_NoRepeatedHeads` | fixed |
| 59.93556, 10.69126 | Smestad, and every signalled junction (owner 2026-12-16: "traffic lights along each incoming street") | Approaches without a light (88/97/19/24/8), lights on no approach (48/47/12/10/0) or on the wrong side (90/102/41/31/8) (spot/oslo/trd/bergen/stav) | At a junction (3+ incoming streets) every incoming street has one vehicle pole on its right at the stop line, facing it. A wide one-way approach also gets one on its left (median). NVDB poles within 15 m of that spot stay. Others move to an approach without a pole or go. Pedestrian poles stay by the stop line (one each side). Exit-only arms get none | `-previewSignals` no signal 5/6/0/6/0, off approach 0, wrong side 0; `EveryIncomingStreetHasOnePoleOnItsRight_ExitOnlyArmsNone` | fixed (12 approaches in oslo/bergen without room for a pole: open) |
| — | All areas | Near-duplicate poles < 8 m, same side and approach (154/171/43/96/8) | Decided by approach: one vehicle pole per approach (plus a left/median one when wide) and pedestrian poles | `-previewSignals` near_dup now 82/87/26/81/8: same-side pairs of a vehicle and a pedestrian pole, or poles of neighbouring junctions | fixed |
| 63.43308, 10.40369 | Olav Tryggvasons gate x Kjøpmannsgata, Trondheim (owner 2026-12-17: keep far-side signals) | The by-approach rule dropped NVDB's far-side poles | Per incoming street: the near-side pole, plus NVDB's far-side pole across the junction facing it (at most one, never made up, ≥ 8 m from the near-side poles), plus pedestrian poles | `-previewSignals` far-side poles 84/96/38/30/5 (spot/oslo/trd/bergen/stav), no signal 0/1/0/1/0, wrong side 0; `EveryIncomingStreetHasOnePoleOnItsRight_ExitOnlyArmsNone`, `RealJunctions…` (Kjøpmannsgata 7, Nordre gate 7, Førde 8) | fixed |
| — | All areas (2026-12-18) | Near-duplicate poles 78/83/26/81/8; one made-up pole pushed off its street (59.93496, 10.74472); approaches without a light | Same road, same side, same facing, < 8 m: one pole carrying both poles' heads (`MergeSameApproach`); a made-up pole only where it stays on its street; junction lights placed again when a neighbour tile's roads arrive | `-previewSignals` near_dup 0, no signal 0, off approach 0, wrong side 0; `TwoPolesFacingTheSameTrafficWithinEightMetres_AreOne` | fixed; no room for a pole (another road over the spot): 59.84877,10.80446 and 60.38451,5.29915, counted apart |

## Snow

| Lat, lon | Place | What was wrong | General rule | Guarded by | Status |
|---|---|---|---|---|---|
| 61.15621, 10.41110 | E6 bridge | The car vanished under snow | Banks stand outside every drivable surface | `-previewSnow` car_under_drawn_snow (re-checked 2026-12-16: 0, bank coverage 84 %) | fixed |
| 61.05539, 7.52114 | Lærdal | Snowbanks broken up | Banks run on across run ends (tile edges, lane changes, way joins) and undrawn-path nodes; open at a drawn side road's mouth (its width + 2 m), junction surfaces, car parks, other roads, decks; stand outside the network's band | `-previewSnow` bank continuity (spot covered 64→76 %, unexplained gaps 538→260 m; E6 spot 78→84 %), car_under_drawn_snow 0; `BanksRunOnAcrossAWayJoin…`, `BankStandsOutsideTheNetworksWiderBand…` | fixed (some unexplained gaps remain in Lærdal centre: 756 m within 350 m) |

## Buildings

| Lat, lon | Place | What was wrong | General rule | Guarded by | Status |
|---|---|---|---|---|---|
| 68.82363, 16.41861 | Nupsveien | House hung in the air | The plinth reaches the lowest ground round the footprint, including the road's ditch and cut | `-previewFloat`; `HouseSiteTests` | fixed |
| 67.88756, 13.00191 | E10 Moskenesveien, Lofoten (OSM 163027577, 163027581) | Two houses on a 6 m drop to the road: no gap, but a 6 m bare foundation box drawn with board relief, read as floating | The foundation reaches the lowest ground (also the coarse grid's nodes round each ring point: the cliff foot between samples); below 1 m it is drawn as a natural stone wall, never boards | `-previewFloat` steep class (gap, wall > 3 m, sunk); `PlinthReachesTheCliffFootBetweenGridNodes` | fixed |
| 59.92413, 10.77149 (also 60.39354, 5.32854; 61.11713, 10.48399) | Oslo, Bergen, Lillehammer streets | Houses whose walls stood on the carriageway or shoulder (survey: 173 at Nupsveien, 551 Lillehammer, 1203 Oslo) | A building whose footprint reaches a drivable road's carriageway or shoulder by > 0.3 m is not built (no mesh, no collider); decks over / tubes under it, canopies and pedestrian streets do not count; landmarks and stave churches are kept and listed (Akershus area church 59.906658 10.736118, Bergen church 60.399039 5.318309) | `-previewFloat` on-road = 0; `NoHouseOnARoadBand` | fixed |
| 59.92413, 10.77149 (also 60.39354, 5.32854; 61.11713, 10.48399) | Oslo, Bergen, Lillehammer town streets | The on-road rule removed ~6 % of town houses, whole frontages (owner 2026-12-17: "is the road too wide?") | Town streets (minor class, ≤ 50 km/h or a sidewalk tag: `RoadMarkings.IsTownStreet`) have a kerb at the carriageway edge and pavement, not a gravel shoulder (owner approved 2026-12-17; `KerbMesh`, drawn only, car ground flush); a house may stand on the pavement, not on carriageway + kerb (+0.3 m graze); a rural road keeps its shoulder clear. Houses over the centre line or in the carriageway stay out | `-previewFloat` on-road = 0, dropped Oslo 440 / Bergen 487 / Lill 324 (was 972 / 975 / 551); `-previewSolids` to carriageway + kerb on town streets; `KerbTests`, `TownStreetHasNoShoulderForHouses` | fixed |
| — | All areas | Houses with walls on a road (233–719 per area) | Owner to decide: remove, trim or leave | `-previewFloat` on-road count | open |
| 59.926, 10.725 (middle of map square 127_3247, 2 km across; the house itself not named) | Majorstuen, Oslo; phone size, Oslo GPS drive | 2026-12-28: one house of 3,174 with its foot 3.7 m over the ground, in two of three drives of c19 | OPEN: cause not looked for; it comes and goes, so timing plays a part | `&memlog`, "houses check" in the LOG (`TileWorld.CheckHouses`) | open |
| 59.94851, 10.91904 (garage OSM 182086140, and one more near it; map square 132_3248) | Linjeveien by the Hovedbanen railway, Oslo; phone size, 12.5 km GPS drive | 2026-12-28: foot at 154.1 m, ground under it 149.1 m, natural ground 156.7 m; two houses of 2,773 | Cause found 1 Jan 2027: the railway's table has the bed at 149.2 m, 15.9 m from the garage, as deep as the ground was; `Buildings.GroundUnderRing` asked for roads only. It now reaches down to a railway on the ground within 24.7 m, its height from the table (`RailLines.InUse`), for the bed's own lines are drawn with the near roads only, often after the houses. The single garage at 59.91671, 10.74673 has no railway within 60 m and no road within 37 m: another cause, not found. It hung 3.7 m in 3 of 6 Oslo rounds with the build of 28 Dec (c19) and in none of 9 with c20, c21 and c22: not seen again, `houses check` in the LOG (`&memlog`) would show it | `HouseSiteTests.PlinthReachesDownToARailwayBed` (real table) | in code, not yet run or seen |
| 59.956852, 10.891819; 59.900344, 10.777124; 60.389390, 5.346606; 63.424379, 10.370319 | Oslo (terraced houses; east of the centre), Bergen, Trondheim | `-previewFloat`, 1 Jan 2027: a gap under a wall of 3.22, 5.91, 5.44 and 6.05 m, the worst of 10,347, 3,107, 7,358 and 6,033 houses | cause not looked for; the first has a road 4.6 m off; the railways' narrower cutting (`CarveSegment.Fit`) changes none of them | `-previewFloat` at these places | open |

## International ferries (2026-12-17)

| Lat, lon | Place | What was wrong | General rule | Guarded by | Status |
|---|---|---|---|---|---|
| 59.9085, 10.7093 → 59.6758, 10.6153 → 58.14, 7.99 → 60.39, 5.31 | Ferry lanes: Oslo Hjortneskaia / Vippetangen down the Oslofjord (Drøbak sound), Larvik, Kristiansand, Bergen–Risavika | New: ferries must stay on water, dock at the real quays, never meet | A lane keeps ≥ ~150 m from land in DTM 10 (narrow sounds: starboard offset ≤ 40 % of the room), bow at the quay between arrival and departure, ships ≥ 100 m apart hull to hull; times from the clock alone | `SeaFerriesTests` (quay at every call, keep apart, Entur answer); renders `ferries-shots.sh` Oslo 13:55 / 16:40, Kristiansand 14:20 | guarded |

## Landmarks (2026-12-17)

| Lat, lon | Place | What was wrong | General rule | Guarded by | Status |
|---|---|---|---|---|---|
| 59.92497, 10.70788 | Vigelandsparken, Oslo (main gate on Kirkeveien; axis to 59.92855, 10.69625) | The park was not drawn (owner request); a first build put 6 gate pillars and 1 form on drawn paths | No landmark shape (pillar, figure, tree, column) stands on a road's carriageway or shoulder or on a drawn path; trees are nudged off paths, path strips stop at solid forms; no second deck where the game draws one | `vigeland:` log line (solids on roads 0, on paths 0); `VigelandParkTests` | fixed |
| 65.39761, 12.09088 | Torghatten, Brønnøysund (the hole; axis NE 65.39822, 12.09227 – SW 65.39700, 12.08949) | No hole: the terrain is a heightfield (owner request 2026-12-17); 2026-12-18 the 20 m DTM's slopes instead of cliffs, the far rings over the mouth | A natural arch is a terrain cut (TunnelClip arch profile) plus a rock mesh just outside it, drawn only under the ground: open along the axis, closed elsewhere, no gap seen over the clipmap's drawn rings | `TorghattenTests` (open, closed, ray probes from the SW road / sea / mouth on the 1 m ground, the 1 m patch and its tile override); `torghatten:` log line; PreviewShots poses foot, road_axis, road_sw, near_sw, mouth_sw, sea_sw, sea_ne, inside | fixed |

## Sports areas (2026-12-17)

| Lat, lon | Place | What was wrong | General rule | Guarded by | Status |
|---|---|---|---|---|---|
| 59.92764, 10.71025 (also Valle Hovin 59.91848, 10.80433; Ringebu stadion 61.52599, 10.14445) | Frogner stadion, Oslo (OSM way 4272321, relation 17408527) | The ice rink / stadium was missing: no `leisure=*` sports area was baked or drawn anywhere | Every outdoor `leisure=pitch | track | stadium | ice_rink` (and ice areas tagged only `sport=*`) is drawn on the drawn ground with its surface and markings, ice with winter markings while the season's snow lies, boards round rinks, mapped floodlight masts (or corner masts on `lit=yes`), a stand at a stadium with none mapped; roads cut out, nothing on a road band | `-previewSports` missing = 0, on_road = 0, props_on_road = 0 (Frogner 25 areas, Valle Hovin 23, Ringebu 7); `SportsTests` (8) | fixed (data: bundle layer `osms` reaches players with the next data publish) |

## Animals (2026-12-17)

| Lat, lon | Place | What was wrong | General rule | Guarded by | Status |
|---|---|---|---|---|---|
| 62.2342, 9.5301 (E6 Dombås 62.0742, 9.1256 – Oppdal 62.5939, 9.6923) | E6 over Dovrefjell (Hjerkinn–Kongsvoll) | Far too many moose (~62 per 100 km, ~49 per crossing) and muskox herds (~33 per crossing); owner: 1–2 moose per 2-hour drive, muskox rarer still | Every species at a realistic, rare rate measured on real routes (NVDB stretch share, areas, heights), in the order reindeer (herding areas) > moose > muskox > bear, wolf; muskox below moose also inside their range | `WildlifeRateTests` on `Fixtures/wildlife_routes.txt` (E6 Dovrefjell, E6 Gudbrandsdalen, Rv7 Hardangervidda, E6 Alta–Karasjok, Rv25 Elverum–Trysil) | fixed (EditMode); not yet driven in a build |

## OSM sights (2026-12-18)

| Lat, lon | Place | What was wrong | General rule | Guarded by | Status |
|---|---|---|---|---|---|
| 59.98864, 10.66813 (seen from the arena 59.96342, 10.66945 and 40 m up at 59.96200, 10.66800) | Tryvannstårnet, Oslo | 2026-12-15: the 120 m tower was left out "by houses" (node in its low office base) | A house hides a tall sight only when it is at least half its height (`SightRules.HouseDrawsShare`) | `ATowerOnALowBaseBuildingIsDrawn_Tryvann`; render tryvann_tower(_high, _night) | fixed (EditMode); in-game re-render on main open (no GPU 2026-12-18, `~/rally-bake/work/sights-job.sh`) |
| 62.45559, 7.67137 (camera 62.45900, 7.67000 and the viewpoint 62.45695, 7.67410) | Stigfossen, Trollstigen | 2026-12-15: the streak read only faintly on the cliff | — (look check) | render stigfossen, stigfossen_view, stigfossen_high | open: re-render (no GPU 2026-12-18) |
| 59.95795, 10.67477 (also Hinnåa, Smøla 63.35744, 7.94069) | Besserud T bus stop, Oslo | Found from the data 2026-12-18: two OSM stop nodes and two NVDB 512 "Holdeplass for buss" signs within 8 m; `SightLayer.BusStop` draws its own blue sign for every node, so the stop gets up to four bus signs. Nationally 39 142 of 89 635 stops have a 512 within 25 m; untagged nodes on the road's line took a side by id hash: Hinnåa's two nodes (one per direction, 7.6 m apart) both got the right, signs 0.6 m apart | One bus-stop sign per stop side: no sight sign where an NVDB 512 post stands within 25 m on that side (shelter kept); stop nodes within 12 m on one side give one sign (the shelter at the `shelter=yes` node); an untagged node on the line takes the side opposite a stop beside the road within 25 m | `-previewDupes` "bus-stop sign pairs on one side" and "bus-stop signs beside an NVDB 512" = 0; `BesserudT_StopNodesWithNvdb512SignsOnBothSides_NoSightSign`, `Hinnaa_OneStopEachSide_ASignEach_TheShelterOnTheShelterNodesSide`, `TwoNodesOfOneStopOnOneSide_OneSign_TheShelterFollowsTheShelterNode_TheOtherSideKept`; renders besserud_stop(_high), hinnaa_stop(_high) after the reboot | fixed (survey 0 at Besserud, Hinnåa, Holmenkollen, Stigfossen, Oslo centre; EditMode); renders after the reboot |

## Start and loading (2026-12-19)

| Lat, lon | Place | What was wrong | General rule | Guarded by | Status |
|---|---|---|---|---|---|
| 59.91410, 10.73780 | Karl Johans gate, Oslo (the default start), Samsung phone on 4G | "Slow at loading": the link-less start loaded Oslo's centre — the densest tiles — behind the start screen on every visit, then a location answer loaded again; the dump said nothing after "Fetching terrain…" | Nothing loads before START ENGINE; START loads the chosen route / spot or asks where you are then; a waiting load logs `load:` every 5 s | `StartChoiceTests`; headless phone run (`scratchpad slowstart/run.py`): 0 game-data requests before START | fixed |
| 59.74400, 10.20400 / 59.91410, 10.73780 | Drammen and Karl Johans gate, free drive at 120 km/h, NEAR, main thread ×6 slower | "Sometimes the game does not allow continuation on a road; after a few seconds I can continue": the LOADING AHEAD hold froze the car within 1.5 s + 40 m of a 2 km tile whose roads were not shown (base: Drammen 1 stop, 12.7 s held; Oslo 3 stops, 64.3 s held in 300 s) | Never stop the car for loading: a soft top speed from the ready road and its growth (StreamGovernor), never under 35 km/h on ready ground, named as a passing fault; scenery waits behind waiting roads; off-route tiles drawn nearest the point the car reaches in 15 s | `PreviewShots -previewStream -previewCpuSlow 6 -previewDrive 300 -previewDriveKmh 120 -previewQuery "?drive=…&detail=near"` (stops for loading must be 0); StreamGovernorTests | fixed |
| — | any page after a deploy | A cached index.html of an older deploy: 404 build files and a hang at "loading 90 %", or an old build from the caches | `version.json` checked before the big files, one guarded fresh reload, previous build kept one publish, build stamp on screen | stale-page check in the plan's Review | fixed |
| 59.910055, 10.717955 (also 59.90674, 10.73922; 59.90740, 10.74536; 59.90068, 10.75886) | Festningstunnelen's west mouth at Filipstad; Bjørvikatunnelen and its ramps, Oslo | "fix the tunnels in oslo , some are flooded w water": the sea's plane (0.45 m) stood across 2.5 km of tube that dives under it | No water is drawn inside a road tube (DryTubes, Water.shader DryTubeClip) | `DryTubesTests`; `-previewTunnels` wettubes.txt "not cleared" 0 m | fixed 2026-12-24 |

## Woods (2026-12-23)

Examples of a class, mountain birch valleys near the tree line. Survey: `-previewForest` + `bake/forest_survey.py`.

| Lat, lon | Place | What was wrong | General rule | Guarded by | Status |
|---|---|---|---|---|---|
| 61.63435, 10.05274 | Venabygd / Ringebufjellet, 942 m | "Too few trees": map crown 0.61 beyond 260 m from the road, drawn 0.05 of the ground | Trees per cell from the map's crown cover and the stand's height (`ForestCover`), the tile's budget filled from the road outward | `ForestEdgeTests.AWoodCoversTheGroundTheMapSays`, `TheBudgetFillsFromTheRoadOutwardWithoutAStep` | fixed in scenery step 1; bare ground round the cabins is outside the forest map (step 2) |
| 62.35137, 9.63204 | Drivdalen, E6 | "Too few trees as well": map crown 0.55, drawn 0.06; valley sides over 32° and woods above the latitude's tree line had none | Forest class up to 48°, small mountain birches wherever the map has a wood with a height | `ForestEdgeTests.ScrubAtTheTreeLine…` | fixed in scenery step 1 |

## Nature sites (2026-12-24)

Look checks: `PreviewShots.Run -previewLive -previewViews NAME` (`Editor/PreviewNature.cs`); the log line "lookout solids N, on roads 0" must hold.

| Lat, lon | Place | What was wrong | General rule | Guarded by | Status |
|---|---|---|---|---|---|
| 59.94785, 6.58402 (camera 59.94815, 6.58392 at 199 m a.s.l.) | Låtefossen, Rv13 | Drawn as nothing (not in the poi data); calm green river surface up the fall | A named fall has its own bed: no calm water, ribbon or trees in it; water fills the bed, does not climb its walls | `NatureTests`; view LÅTEFOSSEN | fixed |
| 58.98757, 6.18871 | Preikestolen | The edge was a rounded slope; first try: black blots where the terrain's coarse shadow fell on the new rock | Drawn cliffs look up their shadow some metres towards the sun, and give their depth nearer than they are | view PREIKESTOLEN | fixed |
| 62.08988, 7.22280 | Flydalsjuvet | A walk dived over the edge where one map point lay outside it | A walk falls at most 12 % (`LookoutBuild.MaxGrade`) | view FLYDALSJUVET | fixed |

## Ground heights (2026-12-24)

Found by comparing the coarse ground (`dem/`, Kartverket DTM 10 2021) with the fine tiles (`fine/`, Kartverket's 1 m model). Survey: `bake/repair_ground.py --plan` on a bundle (about 1 h).

| Lat, lon | Place | What was wrong | General rule | Guarded by | Status |
|---|---|---|---|---|---|
| 60.03246, 6.56069 | lake at 87 m | `dem/` had a hill up to 293 m standing in the lake (in DTM 10 itself, 337 m) | A hill in a lake or river that the other model lacks, or that DTM 10 drew with walls and straight faces, goes down to the water | `repair_ground.py --self-test`, `--plan` finds none | fixed in the data (rel10) |
| 61.37598, 10.27122 | Losna by the E6 | `dem/` was right (181 m); the 1 m tile had a slope up to 254 m over the lake | the same, in `fine/` | the same | fixed in the data (rel10) |
| 60.53506, 9.15570 | Hallingdalselva by road 7 | `dem/` was right (152 m); the 1 m tile had a hill of 190 m over the river | the same | the same | fixed in the data (rel10) |
| 60.14503, 11.39563 | pit by the E16 | `dem/` had a pit of 142 m, filled in since (173 m) | Where the two models differ by more than 6 m over 60 m or more on land, `dem/` takes the 1 m model | the same | fixed in the data (rel10) |
| 60.4822, 6.8258 | Hardangerbrua (not an owner report: found 2026-12-24) | A wall stood in the fjord under the deck where OSM splits the bridge into two ways | No abutment where the next way's deck begins (`BridgeMesh` `DeckGoesOn`); large bridges carry their real structure (`BridgeShapes`) | `LargeBridgeTests`, `-previewBridges` = 0 | fixed |
| 60.4745, 6.8150 | Hardangerbrua, seen in bridges_preview.jpg (owner 2026-12-25: "pilars under Hardanger brua, but this bridge is a suspension bridge") | Four frames in the fjord under the bridge: power-line towers put evenly between the mapped ones on the shores | No power pole in the sea, a lake or a river: one span from shore to shore, clear of bridge decks (`PowerLines.OutOfWater`) | `PowerPoleRoadTests.NoPoleInTheFjord…`, `-previewPower` = 0 | fixed |
| 59.61303, 6.77245 | Skårajuvet and 1 600 others (the owner's question for other bridges, 2026-12-25) | A pier every 30 m under every deck over 24 m, also in the middle of one long span | At most ceil(length / longest span − 0.05) − 1 piers, none under a bridge of one span, from the bridge register (`BridgePiers`) | `BridgePiersTests` | fixed |
| 62.59540, 6.25202 (also 68.95658, 16.63304 Sandsøysundbrua and 62.61079, 7.12292 Tresfjordbrua) | Lepsøybrua (not an owner report: found 2026-12-25 before release) | The road beyond the bridge began 8 to 16 m under the deck's end: a causeway the terrain model has under water was spanned like a bridge from the sea bed | A span on a road that runs on from a large bridge comes up to its end like the ground does (`RoadNetwork.BridgeApproaches`) | `LargeBridgeTests.TheRoadUpToABridge_ComesUpToItsEnd`, `-previewBridgeSet all` ("the road on") | fixed |
| 60.79092, 10.13743 (seen from 60.79023, 10.14751 and 60.80052, 10.11800) | Tranlivegen by Dokka, and 28 more ways (found by the birdsites helper 2026-12-25) | A road deck with rails stood 60 m up over the valley, like a suspension bridge | OSM has `bridge=yes` on the whole 5 km farm road; the deck was lifted over the highest land under it | `OverpassSource.CanBeBridge`, `Bridges.OverLand`, `Bridges.Impossible` | `LargeBridgeTests.ARoadTaggedAsABridgeByMistake_...` |


## Cyclists and pedestrians (2026-12-25)

Survey: `-previewPeople` with `&people=near` (people.txt): the ways of both kinds every 60 m of the small roads round a start; all fault counts must be 0.

| Lat, lon | Place | What was wrong | General rule | Guarded by | Status |
|---|---|---|---|---|---|
| 61.11916, 10.45843 | by a bridge, Lillehammer | the walker's shoulder was 2.8 m over the ground (the road below the bridge) | the ground where somebody goes is his road's own banked surface within 0.35 m, else he takes the carriageway's edge or stops | the survey | fixed |
| 58.14200, 7.99673 | Kristiansand | the shoulder lay on another road's carriageway alongside | nobody goes on a neighbouring carriageway; where the road goes on in a wider way he follows that one's edge | the survey | fixed |
## Farms (2026-12-25)

Pastures and fields by the road, for `-previewFarm` and `&farm=` (`unity/README-world.md`, "Farms: pastures, spring work, harvest"). Survey: on a road, in a house, in water, overlaps, trees in a field, out of the fence: all 0.

| Lat, lon | Place | What is there |
|---|---|---|
| 60.6470, 10.8162 | Toten, south of Lena | cattle beside the road, 36 fields within 900 m, mostly grain |
| 58.6785, 5.6213 | Jæren, Nærbø | two herds, mostly grass |
| 63.8195, 11.4455 | Verdal | small fields, two herds |

## Streams, waterfalls and the rings of the landscape (2026-12-25)

Survey: `PreviewShots.Run -previewFalls` (falls.txt: streams and falls against the drawn ground, jumps of the ground ahead per km).

| Lat, lon | Place | What was wrong | General rule | Guarded by | Status |
|---|---|---|---|---|---|
| 59.9432, 6.5870 (seen from 59.9415, 6.5860, Rv13 northwards; also the whole road 59.930-59.960) | Rv13 by Låtefossen | Streams as pale strips in the air, up to many metres over the rock | What lies on the ground takes its height from the ground that is drawn (`DrawnGround.hlsl`), not from the heights it was built on | `ClipmapTests`, `SightTests.AWaterfallFollowsItsStream…`; survey | fixed |
| the same road, any road with hills | Rv13 by Låtefossen | Strips of hillside changed shape in one frame ahead of the car | A ring of the landscape goes over to the next before it ends (`Clipmap.Morph`) | `ClipmapTests.TheDrawnGroundDoesNotJump…`; survey | fixed |
| 58.13706, 7.96175 (also 60.37013, 5.19613 Sotraveien / Breivikskiftet bru) | Vesterveien into Hanneviktunnelen, Kristiansand (not an owner report: found in the deck survey 2026-12-25) | The deck fell 3 m in its last 5 m, 62 % | Lifted for headroom right up to an end that the tunnel's mouth holds | `Bridges.EaseToPins`, `RoadNetwork.SplitHeights` (landEnd), no arch on a climbing deck | `LargeBridgeTests.ADeckLiftedForHeadroom_...`, `PreviewShots -previewDeckSet` |
| 59.95343, 10.76628 (heading 54°, way 33784320; the pair 33784322) | Ring 3 Rolf Wickstrøms vei over Gjerdrums vei, Oslo (owner 2026-12-26: "Bridge at point is a mess") | Two railings side by side between the carriageways, a ragged white deck edge, a gravel shoulder, railings that end at the abutment, a 5 m hump | To do 2026-12-27: the road under a deck is as high as beside the bridge, not as the terrain model's bridge deck; asphalt out to the railing on a paved deck; one railing between decks of one bridge; railings that follow the slope and run on past the abutment | to come: national counts (double railings, gravel shoulders on paved decks) | open |
| 60.4262, 7.2520 (`&view=VØRINGSFOSSEN`) | Vøringsfossen | Pale triangles on the cliff right of the foot: the river area's outline on the gorge's wall | Steep water comes from above; what nothing runs into is the bank. A named fall draws all the steep water joined to its bed | `WaterTests.SteepWaterComesFromAbove…` | fixed 2026-12-26 |
| 59.91375, 11.13015 (`?drive=59.91138,11.12572`, a wood; OSM way 116715954) | A 4.5 m wide bridge by Fetsund | A tree in the middle of the road, the car stood against it (owner's phone, 26 Dec 2026) | No tree within 4 m of any bridge deck (`PathMask.AddDecks`): the carve mask's 8 m cells miss a narrow deck | `ForestEdgeTests.NoTreesThroughABridge` |
| 59.95108, 10.73924 (start `?drive=59.95090,10.73676`, eastwards on Ring 3) | Tåsentunnelen's western mouth | Sky, water and houses through the ground beside the portal's walls (found by us 27 Dec 2026, also in the live game) | Wing walls close the sides of the cut in front of a portal; nothing is cut under a road beside it (`PortalWings`) | `TunnelTests.ThePortalsCut…`, `TheCutEnds…`, `-previewMouths` | **in progress** |
| 59.31435, 10.37010 (north on E18) | Gulli miljøtunnel | A dark blue slab under the ceiling and a green one behind it: the cycle way over the tunnel (OSM 170123231) and the terrain, both lower than the tube's roof (coordinator, 27 Dec 2026) | Tubes whole for who looks in (`TileWorld.LooksIn`), ground cut in runs, no path drawn over a tube that stands out of the ground | `TunnelTests.ADriverBeforeThePortal…` | **in progress** |
| 59.95108, 10.73924 (approach from the west) | Tåsentunnelen's western mouth | The grass bank covers the right shoulder and its white line: the slip road lies 8 m beside and 6 m higher, and the 8 m ground cannot make that step. Seen in the live frames too | (open: ground at steep steps between two roads) | – | **open** |
| 71.07198, 28.24512 (`&t=2026-06-15T10:00&w=clear`) | By the sea near Gamvik | A row of tall spruces, a pine, full-grown broadleaved trees and knee-high lush grass on a treeless arctic coast | The mountain's plants come down to the shore where no wood stands on the low ground (`HeathLine`); no trees are made up there | `HeathLineTests.GamvikHasNoTallTreesByTheSea`; plantkinds-runs/north/survey.sh | Seen in pictures 2026-12-27 (July, 20 September, 5 October): bare heath, no trees, low willows by the house |

## Holes round Ring 3 in Oslo (2026-12-31, `-previewPits 400`; old: the same places, sizes and depths with and without the changes of that day)

| Lat, lon | Hole (points of 2 m, deepest) | Drawn / natural ground (m) | Status |
|---|---|---|---|
| 59.936330, 10.717817 | 3, 6.8 m | 68.4 / 75.2 | fixed (`Buildings.PadOf`) |
| 59.940790, 10.768997 | 8, 6.3 m | 75.2 / 81.6 | fixed (`Buildings.PadOf`) |
| 59.938562, 10.735592 | 4, 5.8 m | 79.5 / 85.3 | fixed (`Buildings.PadOf`) |
| 59.948716, 10.766049 | 2, 5.6 m | 90.1 / 95.6 | fixed (`Buildings.PadOf`) |
| 59.950983, 10.786267 | 1, 4.9 m | 164.7 / 169.6 | fixed (`Buildings.PadOf`) |
| 59.947270, 10.769174 | 5, 4.2 m | 93.1 / 97.2 | no hole: a shallow hollow in the lawn between two buildings (picture of 31 December); its cause is not known |
| 59.963060, 10.695926 and 59.967737, 10.682763 | 1 each, 7.7 and 4.2 m | 229.9 / 237.6 and 270.1 / 274.3 | seen only in the run without the changes; far from them, so perhaps loaded differently: look again |

Counted again with the survey that waits for the finished ground (76d3f4dd): 190 holes round Ring 3 and 182 round Tåsen before, 41 and 45 after, 35 round Ring 3 with the repair beside portals (59.93602, 10.78960; `TileWorld.CollectSegments`) (part of the difference: cuttings of railways, paths and junctions are now counted apart). **Open:**
59.90873, 10.79450 and 59.90640, 10.79472 (10 and 9 m, by Hovedbanen's tunnel), 59.90360, 10.76794 (6 m, tracks), and single points by steep service roads.
Houses that now run into the slope with their roof: a row of garages at 59.96431, 10.67575 and a wing of Svendstuen skole, 59.95904, 10.68849.

**To do before the next release:** the rule that a road's band is not levelled to a house beside it is also in `Carve.compute` (branch house-pads), which has never been compiled or run: the tests and surveys use the processor's carve
(`CarveJob`). Check it on a graphics card with the next release's web build (WebGPU drive, planned by the coordinator): a road beside houses on a slope, e.g. round 59.93633, 10.71782.

## Roads and bridge ends still at a wrong height (2026-12-31, a tenth of the country, `RoadNetwork` heights against the terrain)

| Lat, lon | What | Status |
|---|---|---|
| 59.94733, 10.72237 | Ring 3 at Sognsveien 15 m under the ground: the last 3 m of the bridge fell 3.4 m and the road beyond took that slope over | fixed (`RoomUnderBridgesTests.ARoadBeyondAShortSteepDeckStaysByTheGround`) |
| 67.28943, 14.43665; 60.86323, 7.30579; 59.61305, 6.77246 | A kink where a road meets a bridge or tunnel, sharper since that repair (0.61, 0.38, 0.31 m a metre) | **open** |
| 62.41424, 8.32514 (by a tunnel); 60.86788, 7.29145; 58.75465, 6.24167; 63.62432, 11.07036; 59.44803, 8.75037; 60.87525, 7.26816 | Roads 34, 19, 17, 15, 11 and 10 m under the terrain | **open**, not looked at |
| 59.95329, 10.76168 | Tåsentunnelen's east exit: the arm's side stood in the main road's lane (2.4 m) | fixed (`TubeInsideTests.AnArmThatHasToClimbAtOnce…`); splits left: 61.16196, 7.33769 (2.7 m), 59.70747, 10.73617 (2.4 m) and ten more |
| 59.95332, 10.76276; 59.95333, 10.76364 | Pits of 0.3 to 0.5 m at bridge joints after the tunnel | fixed (`BridgeTests.ADriveOverABridgesJointsHasNoPit`) |
| 60.47296, 6.83707 | Hardangerbrua's southern mouth: a corner of the cycle way over it hung into the lane, 1.4 m | fixed (`RibbonMesh.StripOver`), checked outside Unity |

## Closed booms at the border (2026-12-27, owner: "The border crossing roads should have closed barriers showing "Grense"")

| Lat, lon | Place | What to see | Status |
|---|---|---|---|
| 59.0967, 11.2511 | E6 Svinesund, before the new bridge | a boom on each carriageway, on the ground before the bridge | seen 2026-12-28, 80 and 20 m |
| 59.0990, 11.2696 | the old Svinesund bridge | one boom before the bridge | not seen yet |
| 59.4872, 11.7490 | E18 Ørje, the customs yard | five roads side by side: the hardest place for posts | seen 2026-12-28: every lane in view has its boom; the post of one stands beyond the next lane (no room by its own) |
| 59.9309, 12.2405 | Rv 2 Magnor | one boom | seen 2026-12-28, by night, on a phone, driven against at 134 km/h, with LEARNER, and through it on a route |
| 63.3363, 12.0592 | E14 Storlien | one boom, a side road beside it has its own | seen 2026-12-28, and in winter |
| 69.1119, 20.7495 | E8 at the Finnish border | one boom | seen 2026-12-28 |
| 69.6577, 30.2042 | E105 Storskog | one boom | seen 2026-12-28 |
| 60.4280, 12.6060 | a small forest road in Finnskogen | one boom of about 5 m | seen 2026-12-28 |
| 60.4276, 12.6044 (start `?drive=60.428,12.606&at=60.4276,12.6044,70`, gas held, LEARNER) | the same road, driven at the boom | after 3 s at the boom the car is turned round; it stood there for good until 2026-12-28 | `TurnAtWall` |
| 60.2815, 12.5043 | Rotnemovegen, Grue | the road goes over the border and back: closed where it leaves | not seen yet |
| 68.7193, 22.6403 | a track along the reindeer fence, Kautokeino | five booms on 6 km where it goes far into Finland | not seen yet |

| 59.95331, 10.75986 (westbound); 59.56310, 10.17840 (Hanekleivtunnelen) | Tåsentunnelen, Ring 3; E18 | The display's limit fell to the street's above (40 for 70); none for 731 m (found by us 27 Dec 2026, also in the live game) | In a tunnel the limits on the register's own tunnel line are asked first (`TubeLimits.Mark`) | `HudAssistTests.ATunnelAndTheStreetAboveKeepTheirOwnLimits` | **in progress** |
| 60.66797, 10.36868 (`?drive=60.66709,10.36922&detail=near`, way 506005296) | Lienvegen, gravel (owner's phone, 27 Dec 2026) | "Gravel not continuous, there is grass at regular intervals" | The ground's float heights are blended by hand where the device cannot. Reproduce on a PC by hiding `OES_texture_float_linear` before the page loads, WebGL 2, phone size | `PreviewShots -previewEnds 1 -previewPointHeights [-previewByHand]`; `cover.txt` (roads covered, metre by metre) |
| 59.95218, 10.76111 | Ring 3 at Maridalsveien, two crossings 9 m apart | A wall across the road; lane markings covered between the crossings | One even surface per junction, and the two merged | offline count (`RibbonMesh.LastUnions`: "cut not on the outline"), pictures j_on / f_on |
| 58.14764, 7.98747 | Kristiansand, trunk road's bridge end above two slip roads | One surface from the trunk road down to the slip roads, 186 % | Only what lies within 2 m in height is one surface (`UnionLevel`) | `JunctionUnionTests.SlipRoadsWellBelowAJunction_AreNotMergedWithIt` |

## Steps at the borders between road regions (2026-12-28)

| Lat, lon | Place | What to see | Status |
|---|---|---|---|
| 63.42335, 10.39424 | Trondheim, a bridge in several ways | no step on the bridge (7.5 m before) | repaired, pictures to be seen |
| 59.92773, 11.07832 | a local bridge, phones (`&detail=near`) | no step (13.4 m before) | repaired, pictures to be seen |
| 63.46307, 9.44045 | a cut between a tunnel's mouth and the border, phones | the road goes down evenly from the mouth | OPEN: evened out to some 15 % (53 % before); the region past the border still does not know the mouth |
| 58.13696, 7.96156 | a trunk bridge into a tunnel, phones | 33 m down into the tunnel | OPEN: 22 %, 11 % on a PC |
| 67.90733, 15.18260 | the approach to a large bridge, PC | no bump | OPEN: 1.4 m evened out over some 55 m; only one side knows the bridge |
| 59.90342, 10.78315 (from 59.90321, 10.78280, heading 55: against the traffic) | two bridges over each other at Kværner | the car stays on the upper one, and LEARNER on its deck | 31 Dec 2026: it fell 7 m onto the lower one, and ten metres on over the side |
| 60.79, 11.03 | pitches among streets in Hamar | no stutter when they are built | 31 Dec 2026: 387 ms in one frame, all in joining the road pieces |
| 59.91235, 10.75838 | the bridge at Nylandsveien, a notch in the right-hand edge of its deck | LEARNER keeps the car on the deck | 31 Dec 2026: it came in at 62 km/h and fell 6 m. With the bridge joints and railings of the same day it falls no more: 0 of 10 starts, none in 191 drives. OPEN in LEARNER itself: neither a brake before the edge nor a hold at it cured it on the old roads (with the brake it fell 20 m earlier, at 21 km/h) |
| no place yet; test `TyreGroundTests.OnTwoDecksLyingPartlyOnEachOther_...` with `Apart = 7` | two roads or decks whose lanes overlap by less than some 1.3 m | the car stands on the one drawn on top | OPEN, 31 Dec 2026: `RibbonMesh.OverlapMask` asks at 0 and 0.8 of the half width and misses the strip at the edge, at most 0.65 m wide; there the car stands on the lower one |

## 31 December 2026: things on a road's lanes in Bergen

| Lat, lon | Place | What to see | Status |
|---|---|---|---|
| 60.39245, 5.32995 | Allehelgens gate, end of a pedestrian street | no gravel mound on the lanes | repaired, seen in pictures |
| 60.40194, 5.31971 | Bontelabo, path at the foot of the cliff | a low whole strip beside the road, no holes | repaired, seen in pictures; still a small bulge and white kerb slivers |
| 60.39428, 5.32457 | Strandkaien, street over the square | the car stands on the street up to its edge | the car's ground repaired; the wall of about 1 m is OPEN (heights) |
| 60.38275, 5.31371 | Michael Krohns gate | no rounded gravel end on the lanes; no hump in the road (13.7 - 17.1 - 16.5 m in some 20 m) | the end repaired, seen in pictures; the hump is OPEN (heights) |

## 31 December 2026, evening: Oslo

| Lat, lon | Place | What to see | Status |
|---|---|---|---|
| 59.92900, 10.80620 | Økerntunnelen, the mouth here, all three tubes | nothing over the lanes in the first 15 m | repaired, seen in pictures |
| 59.93720, 10.78510 | Dag Hammarskjölds vei, slip road, phones | the slip road and the road beside it at one height | OPEN: on phones the slip road goes 4 m lower than on a PC (heights) |
| 59.91240, 10.75766 | Nylandsveien, the ramp off the bridge's ring: the outer corner between two of the ring's parts | no railing in the ring's lane; drive round the ring at 55 km/h or more, LEARNER on | a 1 m piece of the ramp's railing stood in the lane (1 Jan 2027, RoadRoom.Apart) |
| 61.71573, 10.16846 | Rv 27 Rondevegen over Venabygdsfjellet (owner 2027-01-01: "Why not asphalt here?") | asphalt with lines, all the way over the mountain | NVDB's "Enkel overflatebehandling grus" is bound with bitumen; was read as gravel |

## 1 January 2027: with the road heights worked out as one network (`-previewHeights`, off by default)

| Lat, lon | Place | What to see | Status |
|---|---|---|---|
| 59.90597, 10.74419 | ramp to Bjørvikatunnelen | dry road and sides, both ways; the sea in the harbour whole | repaired, seen in pictures; the strip that hung over the ramp was the edge of the road beside it, drawn too wide: a wall goes down to the ramp now, seen in pictures |
| 60.36278, 5.24569 | Lyderhornsveien, cycle path | the path level beside the lane, a slope behind it | repaired, seen in pictures |
| 59.90597, 10.74419 | the same ramp, kerb strip by the portal | no dark notches on its outer side | open: a few small dark notches in our pictures of 1 January (carve-trough c6654602, heights of today); not compared with an older version |
| 59.93615, 10.78930 | Ring 3, between two tunnel mouths under a ramp | no ground on the asphalt, no cones of earth beside the lanes, no bare tube or slab in the open | repaired by mouth-cones, seen in pictures: two steep green cones stood between the lanes, the foot of one over the edge of the asphalt (d79/hole before, d81/hole after) |
| 59.93615, 10.78930 | the same place, right side | no wall standing free on the verge | open: the abutment of the ramp above stands as a wide upright slab on the verge with nothing behind it; d81/hole/live_gl2_01_chase.png (1 January 2027) |
| 59.99885, 10.77187 | Maridalsveien, in the corner of square Coarse(129,3251), phone, DETAIL NEAR, route osrm:59.96257,10.75646;59.99951,10.77084 | the road goes on, no asphalt that ends in the grass | reported 2 January 2027 on 2e1bccbc; not seen again in three drives there (c30, c35); squares without roads are taken up again now (`GameController.LostRoads.cs`), the cause on the phone is open |
