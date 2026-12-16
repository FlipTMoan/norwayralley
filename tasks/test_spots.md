# Test spots: owner reports turned into general rules

Updated 2026-12-16. Every spot the owner reports is fixed as a rule for its whole class. That rule is then checked here and at
similar spots, using the survey across the standard areas. After any change to that kind of object, re-check the spots of
the same kind. Agents add a row when they take a spot report.

Status: **fixed**, **open**, **in progress**, **data** (needs a data re-bake).

The general rules are indexed in `.claude/skills/README.md` "Rendering rules index" with their canonical skill. The crossing audit
counts (PIER_ON_ROAD, BLOCKED_BY_BRIDGE, TUBE_GAP, TREE_IN_TUBE, CROWN, MISSING_SEP, ROAD_ON_ROAD) come from a scratch tool
(`PreviewTunnels.cs` CrossAudit, plan_20261214_tunnels_audit), not from `unity/Assets/_Rally/Editor`.

## Bridges

| Lat, lon | Place | What was wrong | General rule | Guarded by | Status |
|---|---|---|---|---|---|
| 61.11643, 10.44596 | Mesna, E6 | Deck in four ways, 3.5 m steps at the joints | Bridge ways laid end to end are graded as one deck (`DeckChain`) | crossing survey deck_steps; `BridgeSplitIntoWays_OverARoad_IsOneDeck…` | fixed |
| 61.15621, 10.41110 | Gudbrandsdalsvegen over the E6 | Piers across the lanes; low headroom; the car vanished under the road | Piers run parallel to the road below; headroom over the deck's whole width; no wall where a run splits mid-deck | PIER_ON_ROAD, BLOCKED_BY_BRIDGE; `BridgeOverARoadAtAShallowAngle…` | fixed |
| 61.45330, 10.18460 | Tromsa bru, Fåvang | Overlapping link decks drew rails and kerbs across each other's lanes | No kerb or rail where it stands on another road (`OnOtherRoad`) | BLOCKED_BY_BRIDGE; `OverlappingDecks_NoRailOrKerb…` | fixed |
| 61.14674, 10.41354 | E6 near Lillehammer | Untagged crossing needs a bridge | Untagged crossing with high banks gets a deck (`DryCore`) | crossing survey; `UntaggedRoadOverARoad…` | data: the bundle holds the E6's old alignment; an OSM re-bake removes it |
| 61.1300, 10.4449 | Industrigata under Rv 213 | Tube under a tagged deck | Short tube under a tagged deck is drawn open; the deck keeps its headroom | MISSING_SEP; `ShortTubeUnderATaggedBridge…` | fixed |

## Tunnels, pipes and underpasses

| Lat, lon | Place | What was wrong | General rule | Guarded by | Status |
|---|---|---|---|---|---|
| 60.69710, 9.00057 | Ål | Canyon along the road (railway tunnels) | Short underpasses on flat ground are drawn open; no pits at unread tiles | tunnel round counts | fixed |
| 61.09189, 10.43352 | Service pipe under the E6 | Tube crown came up through the road | A road crossing a tube stays above crown + 0.6 m (`UnderpassCrowns`) | CROWN; `Underpass_UnderATrunk…` | fixed |
| 61.52920, 10.14504 | Circle K Ringebu | Forecourt `tunnel=covered` was drawn as a tube | `covered` is an open road; `building=roof` is a canopy on posts | tube-in-open count | fixed |
| 61.12235, 10.44346 | Mosoddentunnelen, E6 (way 19540412, tube) | Trees through the tunnel wall: the tube stands in the open for ~70 m, trees on the low ground beside it | No tree within 8 m of a tube's outer wall where its cover is under 10 m (carve mask, CPU and GPU: `CarveSegment.TunnelTreeMargin`) | TREE_IN_TUBE (13 areas 18 → 0, spots 5 → 0, small area 4 → 0); `TubeOutOfTheGround_NoHoleInTheShell_NoTreesAgainstItsWalls` | fixed |
| 61.12112, 10.44472 | Mosoddentunnelen south mouth | Hole in the roof: the tube was hidden above the ground (shader clip, camera outside) beyond 12 m from the portal, the ground there only 0.4–1.4 m over the road | A tube piece with any vertex above the ground is never hidden; caps between runs never hidden; pieces overlap 4 cm at cuts (hairline cracks) | TUBE_GAP (clip + rays from inside; spots 65 → 0, small area 28 → 0); same test | fixed |

## Roads, carriageways and junctions

| Lat, lon | Place | What was wrong | General rule | Guarded by | Status |
|---|---|---|---|---|---|
| 61.24540, 10.43634 | Granrudmoen, E6 | The two carriageways stood 0.5 m apart; no median barrier | Paired carriageways are graded together; a median barrier is placed from NVDB, with a fallback rule | `-previewPairs`; `MedianPairTests` | fixed (NVDB barrier data waits for the data publish) |
| 61.0993, 10.5030 | Ågårdvegen | Driveway stood 1.7 m off the road | A dead-end way whose loose end lies on a road is tied to it (≤ 3 m) | ROAD_ON_ROAD | fixed |

## Terrain and water

| Lat, lon | Place | What was wrong | General rule | Guarded by | Status |
|---|---|---|---|---|---|
| 61.23538, 10.43981 | Gudbrandsdalslågen, Øyer | River tiny | River areas running down a valley are drawn full width | river area survey; `WaterTests…FullWidthDownTheSlope` | fixed |
| 61.44635, 10.19722 | Fåvang | River dry | Same rule | Same survey | fixed |
| 61.23771, 10.43838 | Øyer | Huge holes | Road ground is held loaded for the whole build; a read of a missing tile is counted | `-previewPits` | fixed |
| 61.30613, 10.30353 | Tretten | Black wedges in the mountains | Unknown | `-previewPits` does not detect them | open |

## Traffic signals

| Lat, lon | Place | What was wrong | General rule | Guarded by | Status |
|---|---|---|---|---|---|
| 59.93556, 10.69126 | Smestad X160, Oslo | 8 heads side by side ("9 copies"): NVDB put all 5 points / 8 heads at one coordinate | More than 4 vehicle heads at one spot is a placeholder → one pole per arm; one head per kind and facing on a pole | `-previewSignals` crowded / repeated (spot, oslo, trd, bergen → 0); `HeadsStackedAtOnePlaceholderSpot_OnePolePerArm_NoRepeatedHeads` | fixed |
| — | All areas | Near-duplicate poles of one plant < 8 m, same side and approach (154/171/43/96); some look re-registered (old 2D point + newer 3D point 2–3 m apart) | Owner or data check to decide | `-previewSignals` near_dup | open |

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
| — | All areas | Houses with walls on a road (233–719 per area) | Owner to decide: remove, trim or leave | `-previewFloat` on-road count | open |
