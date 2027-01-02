# World / Roads layers — editor setup

Updated 2026-12-28 (smaller vertices); 2026-12-26 (trains by the timetable; natural colours, plants lit with the ground; the road's shine and its puddles, see "Road shine and puddles"); 2026-12-25 (nature sites: falls, cliffs, lookouts, VIEW; the drawn ground: streams, falls, rings; large bridges, see "Large bridges"; piers from the register; cyclists and pedestrians); 2026-12-24 (road tubes smooth and closed inside, see "Tubes smooth inside"); 2026-12-23 (sheep, lynx and red foxes); 2026-12-19 (split tubes: OSM's two one-way halves of one tube take half NVDB's width each, keep one portal on a shared node, and no portal stands over another one + 10 % of the distance between them, Nibetunnelen; see "Split tubes"); 2026-12-18 (structure joins: a bridge deck that runs into a tunnel mouth meets the portal at one height where the old heights were steep apart, NVDB 69 portal heights there; paths not pulled by roads they cannot reach and carved at their own width; `-previewTunnels` structjoins.txt; see "Structure joins"); 2026-12-16 (rules cleanup: sloped rivers drawn full width, snowbanks open only at mouths, house plinths to the lowest ground — the canonical rules are indexed in `.claude/skills/README.md` "Rendering rules index"; 2026-12-14: smooth along the road: no head start past a run's end, rounded bank run-off, ribbon stations where a quad cannot follow a twist, `-previewProfile`; underpasses keep their roof under the road over them; 2026-12-13: road body: mound in the network fit, fill / cut faces and ditches in the carve and the car's ground, `-previewEmbank`; tyres on the top drawn surface: markings overlays and car parks under carriageways are the car's ground, `-previewTyres`; water drawn with ambient occlusion off: the depth copied after the opaques; no terrain on bridge decks: a deck cuts a bank that stands above it, RoadProfile.UnderDeck, Eidfjordelv bru; flagpoles in house yards and the Norwegian flag on official flag days: World/Flagpoles, Core/FlagDays; sky, air and grade: Hillaire LUT sky and aerial perspective, cloud shadows, slope mist, split toning; shores, boulders, reeds, field fences and power lines: World/Scenery; 2026-12-11: official reindeer, bear and wolf areas from the data bundle (Landbruksdirektoratet, Miljødirektoratet), herds steered by the seasonal pastures; animals in free drive too: the road graph around the car planned in ~1 km sectors seeded by the road, the stage rules and rates, none in tunnels, no time penalty; distance fog on the near terrain, roads, houses and water in WebGL 2; no frost smoke over frozen lakes; ground fog over lakes, bogs and valley floors when calm, humid and clear from night to the morning, steam fog over warm water; seasonal snow line: Rondane bare in summer, 2200 m in a southern July, lower north and outside summer; glaciers from OSM white all year on the near and far terrain, no trees or verge plants on them, driven as snow; more road types: pedestrian / bus streets and race tracks as roads, car parks and squares, cycle paths, railway beds with level crossings, tram rails; reindeer in the herding and wild reindeer areas, a red-nosed Rudolph in December, bears outside the den season and wolves in their areas, `&reindeer` / `&bear` / `&wolf` / `&rudolph`; Christmas lights: candle bridges and stars in some windows of homes, lit spruces in a few gardens, from Advent to tjugendedagen, after dark, `&xmas=1` / `&xmas=0`; a struck animal splats blood and dies: thrown, falls onto its side and lies on the road as an obstacle, a herd scatters, `&moose` / `&muskox`; 2026-12-10: tunnel mouths smooth: grades tied across way joints in the network fit, vertical curves in the tube floor, the car's ground past a way's end on the next way (Vallaviktunnelen, Granvin); headlights: the road lit to about 90 m on dipped beam and 200 m on high beam, houses, trees, animals and tunnels lit by them too; 2026-12-09: tunnels: daylight counted from the real portals, the car lit by the tunnel lamps inside, no houses in a portal or over a shallow tube; the real night sky: stars from the Yale Bright Star Catalogue turned by the sidereal time, the moon with its phase and moonlight; crossings at Buøy, Stavanger: a tube split into ways graded as one tube network, joints are no portals, tubes kept under the ground; bridge decks keep the N100 headroom over roads under them; `-previewCrossings` survey; winter roads from date and place, grip only; all houses of a tile: no 220/440 caps, houses built and their colliders added in steps; time of day: SkyAndTime the one owner of the light, real sun, headlights in the custom shaders; banked bends: superelevation from radius and speed, one banked cross section for ribbon, carve and car, the car on its four wheel contacts; terrain never drawn over the road at the coarse clipmap rings: lowest band height around a vertex; lifelike moose, muskox on Dovrefjell; 2026-12-08: moose only, on the wildlife danger stretches, procedural; coarse terrain from the bundle with generated detail, 1 m tiles along the route; map data bundle asked before NVDB and Overpass; 2026-12-02: baked tracks phase 1: tiles captured into records and restored from them, frozen tiles; 2026-11-28: junction clusters as one surface, medians kept; junctions with true corner fillets and junction polygons, N302 markings: centre line by speed and sight, give-way lines, dashed edge line across mouths; speed cameras from NVDB with the 2026 fines and a road-webcam glimpse; traffic signals from NVDB: poles, heads and lamps on a simulated cycle; junctions from the map's shared nodes: the main road through, side roads cut on its edge, its shoulder left out exactly; road joins 2: pinned nodes stay on OSM, side road ends on the main road, round curves; 2026-11-22: roads joined: mitred joins, junction mouths, dashes across joins, loading view; OSM roads per road region, shown as a joined network; street lights from NVDB; 2026-11-20: road tunnels and avalanche galleries, overpass carve rule, ways meeting at a node; house footprint rings for the car, nearest-first sign colliders; tile seams and the streaming frame budget; fuller birch crowns; road signs; road edge fit, earthworks, road surface detail; WebGL 2 path 2026-11-16). Code: `Assets/_Rally/Runtime/World` (Rally.World) and `Assets/_Rally/Runtime/Roads` (Rally.Roads).
Tests: `Assets/_Rally/Tests/EditMode/World` (Rally.Tests.Edit).

## What has to be assigned in the editor

1. **Layers** (Project Settings → Tags and Layers): `Buildings`, `Trees`, `Props`, `Water`, `Actors`.
   The terrain has no collider — ground height comes from `IGround.HeightAt` (HeightGrid). Collision matrix:
   Actors ↔ Buildings/Trees/Props/Actors collide; Water is trigger-only.
   Houses get their colours, storeys and roof pitch from `HouseStyles.For` (seeded by the OSM id; tables in
   plan_20261202_norwegian_houses §3), kept per house in `BuildingSet.Styles`; bump `HouseStyles.Generator` (and the golden
   hash in `HouseStyleTests`) whenever a table or the pick changes. They are drawn with `Rally/House`
   (`Runtime/World/Resources/House/House.shader`, loaded by `TileWorld.HouseMaterial`; the style's vertex-colour material is the
   fallback): `Buildings.Build` writes metres along / up each face (UV0) and the face's code, trim, eaves, gable rise, storey
   height, window spacing, length and door (UV1, UV2), the shader draws the cladding, windows, door, plinth and roof covering.
   Where the bundle has layer `osmh` (2026-12-17, DOM test bundle only) the measured eaves, roof shape, pitch and ridge direction
   (`MeasuredRoof`, tag `rally:dom`) beat OSM `height`, `building:levels` and the guess; the storey height comes from
   `Facades.StoreyM` (owner 2026-12-20: ceil((h − 1) / 3) window rows on a wall h m tall, one window under a gable's apex), guarded by `-previewWindows` and `MeasuredRoofTests`.
   Where the bundle has layer `osmt` (2026-12-19; all of Norway in the bundle from 2026-12-20) Kartverket's building register type (`BuildingType`,
   tag `rally:bt`) picks the house kind, the floor band of blocks of flats and the old era of SEFRAK / listed buildings;
   `Facade.For` gives blocks and commercial buildings a shopfront, office ribbon windows or balconies (Rally/House, wall code
   + 1048576 × use), from OSM tags where there is no register type. Guarded by `BuildingTypeTests`.
   Group `canopy` (bake_canopy.py, same test bundle) sets the tree crown per 16 m cell from the measured canopy cover and carries the
   canopy height in the cover texel's R low 6 bits (`LandcoverSplat.Canopy`; Scatter.compute / ScatterJob scale trees by it).
   The walls start at the plinth foot (`BuildingSet.Plinths`): `Buildings.GroundUnderRing` samples the natural ground every 2 m round
   the footprint and, within 22 m of a road's flat band (earthwork + the coarse widen), that road's ditch / cut (`RoadBody.DeepDepth` + `CarveMargin` under the natural ground or
   the road), and the plinth reaches 0.4 m under the lowest of them, so a house on a slope or above a road's cut stands on a
   foundation wall with no gap (2026-12-16; it was one slope read at the centre from the carved grid, flat on a road's band).
   Survey: `PreviewShots -previewFloat` (`Editor/PreviewFloat.cs`, writes `float.txt`: houses whose plinth foot is > 0.3 m over the
   drawn ground anywhere round the ring; a steep class (relief > 3 m or > 30 %) with foundation walls > 3 m and walls sunk > 1.5 m;
   `-previewFloatAt LAT,LON` lists the houses within 60 m). The ring samples also take the coarse grid's four nodes round each point
   (a cliff's foot between samples). `Rally/House` draws a foundation more than 1 m under the floor as a natural stone wall in
   0.45 m courses (gråsteinsmur); a house on a cliff edge keeps its OSM place and stands on that wall.
   Phase C (2026-12-12, plan_20261212_houses): standing boards (tømmermannskledning) with shadowed seams, horizontal laps with
   grain, white corner boards, a water board over the plinth, verge boards under the gable's roof line, windows with a head
   board, a sill and 2–6 panes (`HouseStyles.PaneVariant`), panelled doors with a light and a step; the roof overhangs
   0.4–0.65 m on houses (`HouseStyles.OverhangM`; the slope's own corners moved out, the soffit drawn from the same corners
   wound the other way), fascia and verge boards in the trim colour, a chimney on older houses (`HouseStyle.Chimney`, 20
   vertices); weathering 0–3 by era and id (`HouseStyles.Weathering`: dirt over the plinth, streaks under the sills, a mossy
   roof). The collider stays the footprint (body ranges only, moved corners put back by `Builder.SolidPos`).
   Roofs: a near-rectangle is built as its box with a gable, an L/T outline keeps its walls under cross gables
   (`Buildings.RoofParts`), only flat styles (modern blocks, offices) or irregular outlines are flat.
   Close-ups: `PreviewShots -previewHouses` (the nearest house of each kind, logged with its style).
   Every house of a tile is built (plan_20261209_houses_trees H1): `OverpassSource.MaxBuildings` (6 000 footprints a tile, also
   for the bundle) and `Buildings.MaxPerTile` (3 500; past it only houses within `KeepNearRoadM` = 150 m of a road) are safety
   caps only. `Buildings.BuildSteps` builds in ~8 ms steps (`TileWorld` yields a frame between them); the MeshColliders are
   one per 512 m square (`BuildingSet.ColliderMeshes`, positions only, houses within `ColliderNearRoadM` = 60 m of a road)
   added by `Buildings.AddColliderSteps`; the drawn mesh (24 B vertices; a face's parameters once in a table texture, `World/HouseFaces.cs`) drops its CPU copy. Each tile logs
   `overlay: <tile> houses N of M footprints, … vertices, build … ms in … steps, colliders … ms`.
   Houses also keep their footprint rings (`BuildingSet.Rings`, metres from each `FootprintBox` centre): `TileWorld`
   implements `ISolidGround.FootprintPush` over the coarse tiles within 50 m of the car (`Footprints`), which the car uses
   where the wall mesh cannot judge (inside a house, past half way through a wall). `RefreshColliders` moves the tree pool
   at once after a teleport, and the street-light masts near the spot (`TileWorld.Lights`). Sign posts and masts take the
   prop pool nearest first; full pools are logged once.
2. **WorldStyle asset** (Create → Rally → World Style): assign
   - `TerrainMaterial`: a material on `Rally/TerrainClipmap` with `_Albedo` (alpha = height) / `_Normals` Texture2DArrays of
     9 slices in `LandcoverSplat.Layer*` order: grass, conifer floor, birch floor, field, rock, heath, bog, snow, sand/gravel.
     `SceneBuilder` generates them (`Editor/GroundTextures.cs`, 512² per slice, two 3 × 3 flipbook PNGs imported as arrays).
   - `Vegetation`: a VegetationSet (Create → Rally → Vegetation Set), 5 prototypes in this order:
     spruce, pine, birch, mountain birch, shrub; each with 3 LOD meshes, a billboard impostor and per-species LOD distances,
     materials on `Rally/Tree` (one normal, one with `_Billboard = 1` and the impostor atlas). `SceneBuilder` generates all of
     it (`Editor/TreeBuilder.cs`, see "Trees and ground from the overlays" below).
   - `ScatterShader`: `Scatter.compute`. The carve shader `Carve.compute` is passed to `new TileWorld(carveShader, style)`.
   - `LakeMaterial`, `RiverMaterial` (`_Flow = 1`), `SeaMaterial` (`_SwellAmp ≈ 0.25`): `Rally/Water` with a ripple normal map.
     The URP renderer needs **Depth Texture** on (depth fade) with the copy **after the opaques** (`m_CopyDepthMode: 0`: after the
     transparents the water read no depth whenever SSAO's prepass was off and drew nothing, 2026-12-12) and, for `_Planar = 1`, a
     presentation camera rendering into `_PlanarTex`.
   - `BuildingMaterial`: a lit material that uses vertex colours (URP Lit does not; use a Shader Graph with Vertex Color → Base Color, or URP "Particles/Lit").
   - `SkyMaterial`: `Rally/Sky`; add a `SkyBinder` component to any scene object and assign the same material (it only
     assigns the skybox and scrolls the clouds). `RenderSettings.sun` must be the directional light of
     `Rally.Presentation.SkyAndTime`, the one writer of the light (see "Time of day and the light" below).
   - `PostProfile`: the Volume profile of the scene's global Volume. `WorldStyleSO.Apply()` writes Bloom, ACES
     tonemapping, Vignette and Motion Blur into it. **SSAO** is a Renderer Feature: add "Screen Space Ambient Occlusion" to
     the URP renderer asset. Shadows: `Apply()` sets 4 cascades / 200 m on the active URP asset.
3. **URP asset**: WebGPU first; keep "Depth Texture" on for the water ("Opaque Texture" is off since 2026-11-19: nothing
   samples it); shadow cascades 4. SSAO runs at half resolution from the depth prepass (the trees have a DepthOnly pass
   but no DepthNormals pass, so a DepthNormals source left them out of the occlusion), Intensity 1, direct lighting 0.1
   (URP's 3 / 0.25 crushed shade to black). Only the SSAO shader variant is built (prefiltering), so it also runs when the
   pass is off (QUALITY MEDIUM/LOW, AUTO): custom shaders read it through `GetScreenSpaceAmbientOcclusion(uv)
   .indirectAmbientOcclusion` (1 when no SSAO ran), never the raw `SampleAmbientOcclusion` (black then; `SsaoReadTests`).

## Flow at runtime

`TileWorld.Update(carWorld, velocity, camera, dt)` once per frame → `TileScheduler` decides which 2048 m / 256 m tiles are wanted,
raises `TileNeeded(key)` for one tile per frame; the driver fetches through Rally.Geo and calls
`TileWorld.OnTileData(key, dtm, cover, features, latitude)` (or `FetchFailed`). The tile then: uploads its base heights,
builds the land-cover splat, lakes/rivers/houses, carves roads (`IRoadQuery.CollectCarveSegments`) and house pads,
reads the carve back into its `HeightGrid` (WebGPU) and queues its forest scatter (`TileWorld.ScatterNext`, one tile per
frame, so the repeated recarves of a tile while its neighbours' roads arrive collapse into one scatter). Roads: `RoadGraph.SetTile(key, roadGraphData, coarseGround)`
when a tile's ways arrive, then `TileWorld.RecarveWithin(bounds)`; `RibbonMesh.Build(lines, origin)` for the surface (written as plain floats, uploaded as 32-byte `RoadVertex`, which `Road.shader` unpacks; read a built mesh back with `RoadVertex.UVs`).

A tile can also be restored from a baked record (`TileWorld.OnTileBaked`, `TileWorld.Bake.cs`; baked tracks phase 1,
2026-12-02, not called by the game yet): heights, mask and splat come from the record, no stitch, no carve, no splat build,
and the tile is `Frozen` (never carved again). `TileWorld.CaptureTile` makes those chunks from a live tile.

### Roads: one surface for the car, the ribbon and the terrain (2026-11-19)
- The ribbon's heights are the run's graded profile + `ROAD_LIFT` + `SurfaceLift` — what `TileWorld.HeightAt` answers on
  the road — so the drawn road and the wheel contact agree to the millimetre, straight across the carriageway. (It used
  to sample the carved grid when the roads arrived: the 8 m coarse grid, so the later 1 m terrain cut through it.)
- The carve keeps the terrain under it: the flat band reaches `RoadConstants.CarveApron` (2 m, the finest clipmap
  triangle) past the shoulder; coarse tiles widen it by 1.5 cells and sink it by `CarveMargin` (bilinear 8 m texels).
- Plan line: `ProfileGrader.SmoothThrough` (Chaikin ×4 through junction nodes, nodes pulled back onto OSM) then
  `ResampleEven` every 5 m. Junctions: major roads are graded first; a joining road takes the major road's height within
  its flat band + `RoadGraph.JunctionFlat` and fades back over `JunctionRamp`; samples on the major carriageway are
  `Covered` and draw no ribbon. `RoadGraph.Nearest` ranks roads by distance past their flat band.
- Material: NVDB Vegdekke (type 241) per sample within 12 m, OSM `surface` / class as the fallback (`NvdbSource.FetchSurfaces`,
  `RoadGraph.SetTile(…, surfaces)`); `Rally/Road` draws asphalt (markings on roads 6 m and wider) or gravel.
- Known limits: a way graded in an earlier tile keeps its heights (a side road graded before its main road arrives does
  not conform); OSRM / demo stage lines (`StageRoute`) keep their own Chaikin; at a junction corner on a steep side road
  the side road's first ribbon quad can sit a few cm–15 cm off the main road's surface; bridges: see below.
- **The top drawn surface is the ground** (2026-12-12, owner: "the tyres go through the asphalt"). Where two drawn surfaces lie
  on each other the higher is seen, so `HeightAt` answers it: the markings overlays of pieces and clusters (decals 3 cm over the
  surface, opaque over the through carriageways) are junction surfaces too; inside a car park, square or path polygon a road's
  carriageway drawn higher wins (`JunctionPatch.Area`, `TileWorld.TopSurface`; not inside junction pieces, whose arms are not drawn
  there: `TileWorld.TopOverPieces` off). Survey: `PreviewShots -previewTyres` (every way every 1 m × 7 offsets and every polygon
  triangle, the drawn road raycast over the car's ground, classed by the surface hit, old and new rule side by side, cost per call).
  Drawn road > 5 cm over the car's ground: Lillehammer 55 892 → 33 132 points of 7.4 M, Oslo 523 518 → 236 480 of 24 M.
  Known limits: overlapping roads keep the nearest centre line (the road graph does not know where a carriageway is cut for a
  cluster or a tunnel mouth); decks and tunnel floors answer their own ribbon (deck p99 16 cm in Lillehammer, 32 cm in Oslo).

### Banked bends (2026-12-09)

Owner: "add banking, so that roads are smooth, also sloping turns allowing higher speed driving" (spec: the "Banked turns"
section of `.claude/skills/check-road-surface-norms`).

- **Cross slope per sample** (`Roads/Banking.cs`, run with the region network, `NetPiece.Bank` → `RoadSample.Bank`): the
  superelevation `RoadConstants.Superelevation(R, V)` = 0.6 × V² / (127 R) (V the OSM maxspeed, else the class default; R from
  the heading change over ±10 m of the centre line), 0 under 1 %, capped at 8 % (6 % at 50 km/h and under). Signed: rise per
  metre to the left of the direction along S, so every bend tilts towards its inside.
- **Run-off**: the bank reaches its target where the bend is and changes by at most `BankRate` 0.25 % per metre along the road
  (0 → 8 % over 32 m; S-bends twice that through zero), no step anywhere.
- **Flat** (0): at both ends of a network piece (a way end, a joint with the next way, a region border, so two pieces always
  agree), 30 m either side of a public junction node (12 m where only a track or service road meets it), on another road's
  carriageway, on bridges, in tunnels and galleries, and on roundabout rings.
- **One cross section** (`RoadConstants.BankHeight(bank, u, edge)`, u the signed lateral offset): the ribbon rows
  (`RibbonMesh.WriteStation`, the junction rows `SampleRows` / `RowsAt`, a mouth's rows on a main road `MainY`), the carve
  (`CarveSegment.BankA/BankB/CrossHalf`, `CarveJob`, `Carve.compute`: the tilted plane runs on through the 2 m apron so the
  terrain has no kink under the ribbon's edge; the earthwork starts from the banked band edge), and the car's ground
  (`TileWorld.HeightAt` through `RoadHit.Bank`). Markings are painted on the ribbon and tilt with it.
- **The car** (`CarSim`): the body rides on the mean of its four wheels' contacts, each the highest of three samples along the
  tyre's envelope (`ChassisGround`; it rode on the ground under its centre, so a 10 cm step under one wheel lifted it 10 cm,
  now 2.5 cm); the take-off test and the flight use the ground under the four wheel centres. In a turn towards the low side
  of a bank the grip-limited cornering takes `BankLateral` more: g ((μ + tan θ) / (1 − μ tan θ) − μ) (gravity across the slope
  already pushed the car inwards; the tyres take the rest); an adverse slope only gravity. `BankedBendTests`: R 60 m, flat
  92 km/h, banked 8 % 108 km/h, tilted outwards 90 km/h.
- **Not done (deviations from N100)**: no crown on straights (the carriageway is one flat quad between its edges; a crown
  needs a centre row in the ribbon, which 30-odd places of the junction code index by row); roundabouts are flat, not sloped
  outwards; a bend across a way joint or a region border loses its bank there (runs off to 0 and back). The legacy JS game is
  unchanged.
- **Take-offs checked** (2026-12-09): the live scripted free drive at Trollstigen logged `jump:` take-offs "on asphalt" at
  53–60 km/h; `PreviewShots -previewDrive … -previewJumpProbe` showed the car's centre already 0.2–0.4 m past the ribbon edge,
  moving outwards across the road at ~14.7 m/s (the free-drive driver circling, leaving the road over the drop beside it), not a
  surface defect. `-previewHairpin E,N [-previewNoBank]` drives a pure CarSim along ~2.9 km of the real road there at 30/50/60 km/h
  both ways, centre-ground car vs four-wheel car, banked vs flat road: 0 take-offs in every case; `HairpinTests` does the same on
  synthetic switchbacks (R 20 m, 9 %, 60 % hillside). A/B switches for tests: `CarSim.FourWheels`, `Banking.Enabled`.
- **Cost**: CarSim in the editor (Mono) 0.17–0.28 ms per frame with the four wheels against 0.09–0.16 ms with the centre ground
  (8 substeps): ~0.1 ms more per frame.
- Tests: `BankingTests` (superelevation vs R and V and the caps, a bend banked towards its inside with the run-off bounded,
  flat on straights and through a junction, the car's ground and the carve on the banked cross section), `BankedBendTests`,
  `RoadCoverTests` / `RoadEdgeFitTests` with the banked ribbon.

### Road widths: drawn as wide as they are (2026-11-25)

- **Width per 5 m sample** (`Rally.Roads.RoadWidths`, `RoadGraph.SetTileSteps`), first that applies:
  1. NVDB **838 Vegbredde, beregnet** — Dekkebredde (9537), else Kjørebanebredde (9800) + 0.5 m; else **583 Vegbredde, historisk**
     (5555 / 5556 + 0.5; NVDB's datakatalog: 583 only where 838 has nothing). Fetched in the surfaces lane with Vegdekke 241
     (`NvdbSource.FetchSurfaces`, same query box and GeoCache), indexed by `RoadWidthIndex`: the nearest width line within 12 m that
     runs along the road (≤ 30°; at a junction the crossing road's line is nearer), 838 before 583; footway objects (trafikantgruppe G)
     skipped. A **one-way** way beside a both-ways NVDB line (adskilte løp "Nei") is one of OSM's two halves: half the width when the
     line is ≥ 2.5 m off the way or the width is ≥ 1.6 × the way's own.
  2. OSM `width`, else `est_width` (kept since `RoadsVersion` 2: cached road regions `osmroads1:` are asked for again).
  3. The norm for class, `lanes` and one-way (N100 §C.3): trunk 9.0, primary 8.5, secondary 7.5, tertiary 6.5, ramps one 3.5 m lane
     (4.0), residential 4.5, unclassified / living street 4.0, service 3.5, track 3.25 m paved; lanes ≥ 2 → n × lane + shoulders;
     a ring at least 6 m.
  A running median over ±2 samples, rounded to 0.25 m; stretches shorter than 40 m take their neighbour's width. A run is cut where
  the width changes (as at a material change); the two runs are mitred and **taper** to their mean over 10 m (`RibbonMesh.WidthTaper`).
- The width is the ribbon's carriageway (`LaneSpec.Half` = paved / 2, 1.25–12 m); the asphalt's ragged edge lies about it. Following it:
  the gravel shoulder `RoadConstants.ShoulderOf(half)` (0.75 m on a lane … 1.5 m from 10 m), the cut-through `CutOf(half)`, the
  carve's flat band, bridge decks, tunnel tubes, the car's ground and on-road test, signs, lights, verges, the finish gate.
- Markings (`Rally/Road` mirrors the C#): two-lane from 6 m paved (`IsTwoLane`, N302 §5.3: centre and solid edge lines, wheel tracks
  per lane; residential and service streets unmarked since 2026-12-12, `RoadMarkings.UnmarkedBit`); the edge line 0.3–0.75 m inside the asphalt edge by the paved width (`EdgeInset`, N302 Table 5.3, capped under the 1 m
  inner ring of junction polygons); 0.15 m lines from 60 km/h on roads 7.5 m and wider (`RoadMarkings.Wide`).
- Junctions take two sides of one road of different widths (`RoadConstants.SameRoad`: within 1 m of half width, both one- or
  both two-lane) as a through pair, a joint or a continuation; each main-road piece's edge is its own width.
- **Narrow gaps paved** (`RibbonMesh.GapPaving`): two runs side by side (≤ 30°, ≤ 0.3 m height apart) whose carriageways are less than
  `GapPave` (3 m) apart get the strip between them paved, one layer over both (no line; the car's ground too). Wider gaps stay
  ground (medians, islands).
- A car in a tunnel reads the floor up to 1 m past the wall's outside (`TileWorld.TunnelRockReach`): the narrower tubes' 0.6 m walls
  were crossed in one 20 fps step at 100 km/h sideways and the car was put on the mountain.
- Known limits: NVDB covers national and county roads (≈ 20 % of the road metres in Drammen and Lillehammer); municipal and private
  roads keep the norm or the OSM tag. Split-carriageway clusters (Lillehammer Brufoss gate) are drawn as separate pieces, not one
  junction.

### Road network per region, fitted heights (2026-11-27)
`Roads/RoadNetwork.cs`, `Roads/NetworkFit.cs`, `Gameplay/RoadGround.cs`; plan `tasks/plan_20261127_road_network_heights.md`.
- **One network per OSM road region** (3 × 3 coarse tiles, the unit `RoadRegions` fetches), built once from the region's
  whole answer: nothing depends on which tiles are loaded or in which order. Every way is cut where its raw line crosses a
  region border; the region owns the pieces inside it, so every junction node is solved by one region with every way
  through it. Tiles (`RoadGraph.SetTileSteps`) only cut runs, segments and links from the networks of the 1–4 regions
  their padded box touches; a way's pieces that meet at a border are joined into one run. Networks are kept while a tile
  uses them plus `KeepNetworks` more (a rebuilt network is identical).
- **Plan and stations:** `SmoothPlan` per piece (pins and chain context from the region's topology); samples per section
  between anchors (shared nodes, border points, ends), ≤ 5 m: every shared node is a sample, exactly on the node.
  `RoadSample.S` is the raw OSM arc length (scaled within sections), the same whichever region computes it; `WayLength`
  is the raw length. `SmoothThrough` looks for a pinned vertex only near index k·2^rounds (a way looping back to one of
  its nodes was pinned at its later pass).
- **Heights:** `NetworkFit` minimises Σ w (h − ground)² + Σ λ(class)·(h″)² over all pieces of the region together, with
  one variable per shared OSM node (shared node heights are exact), λ from a cut-off wavelength per class
  (`RoadNetwork.CutoffM`: motorway 400 m … minor 200 m, track 160 m). Fixed: decks of tagged bridges and tubes (the
  existing deck / tube grading over the whole raw way, read at S), spans found from water (per-piece deck grading),
  border points (the way alone fitted over ±300 m of raw line). Junction plateaus, one way like the old conform: a sample on an outranking
  road's flat band, within 25 m of a node they share (or of its own way end), is pulled onto that road's height from a
  first fit without plateaus — only where that fit already has the two within 1.5 m (a road on another level next to a
  junction is not pulled) — and the network is fitted again; the outranking road never moves. Not beyond the flat band
  (6 m beyond it, an 8 m stub and a one-way pair at Drammen x_four were dragged 0.9 m under the ground), and not as a
  coupling both ways (a ring of couplings across Lillehammer's Jernbanetorget carried the E6 8 m under the ground). Grades are tied
  across way joints (2026-12-10, `ThroughJoints`, see Tunnels "Smooth portals"): one more second difference over a node where two
  pieces end and run on through it. Solved exactly: chains between separators by banded Cholesky, the separator system by LDLᵀ in minimum-degree
  order; in steps (8 ms + the frame's streaming budget).
- **Decks that share a node** (`RoadNetwork.JoinDecks`, 2026-12-31, on; `-previewDeckNodesOff`): a deck passes over whatever shares a node with it between its ends, but not over a deck of its own layer.
  Before the fit the lower of the two is raised to the higher one and comes down again at `DeckRamp` (5 %), on over the decks joined to it. While it still overlaps the deck it leaves (a slip road) it keeps that deck's height (`HeightBeside`). Not where another deck would then have less than
  `OverpassClearance` + `DeckThickness` over it. `DeckNodeSurvey` takes surveyed heights for such nodes; it is empty.
- **Ground:** `RoadGround` fetches the raw coarse DTM tiles (8 m, the world's own requests and cache entries) of the
  region's 3 × 3 tiles, the ring round them and every tile a tube or tagged bridge of the region passes; never stitched,
  a point read from the tile holding it. Water for the bridge rule: the DTM's sea only.
- Gone: `EaseOntoNodes`, `EaseOntoJunctions`, `FollowAtNodes`, regrade / dirty tiles / `Rebuild`, `known` / held ground,
  the roads' wait for the neighbours' DTMs. Tubes no longer follow the road: the road meets the tube at its portal height.
- **Tubes over regions** (2026-12-09, once for all of them since 2026-12-25): before a region's network is built, `Gameplay.NeighbourTubes` reads the answers of the regions its tubes reach into, those that
  their tubes reach into and so on (at most `Tunnels.ContextRegions` = 8 more), and passes their tubes and the roads at their nodes as `tubeContext`, with what the regions agree on about the tubes
  (`Roads.SharedTubes`, see "One floor across a region's border").
- Known limits: untagged water crossings see only the sea; a tube network reaching more than 8 other regions, or a region whose
  answer failed, is solved from what was read (its loose ends are portals, and two regions may then disagree at the border);
  a tagged bridge sees only the roads under it that its region's answer holds; a node exactly on a region border is pinned on
  one side; the fake sources make region answers from every tile's fake road.

### Junction clusters as one surface (2026-11-28)
`Roads/RibbonMesh.Union.cs`, `Roads/PolyTriangulator.cs`, `Assets/ThirdParty/Clipper2` (Clipper2 2.0.1, Boost licence); plan
`tasks/plan_20261128_junction_union.md`.
- **Which junctions**: where two drawn carriageways of different runs overlap (> 0.2 m) or lie side by side closer than `GapPave` (3 m),
  within 40 m of a junction node, and every node whose plan draws arms under another road (merges, clusters of pieces and their joining
  ways, crossings that cannot be cut). Not: the two one-way halves of a dual road beside each other (their mapped median stays), and
  driveways — service ways under 60 m and tracks of any length — beside or under a road: those stay ribbons (accesses side by side merge,
  as at a ring's entries).
  Nodes sharing a conflict's runs, a joining way, a node or a stretch are one cluster. Clean T/X junctions stay as they are.
- **Stretches and cuts**: each run of a cluster is taken from its member nodes, cuts and conflicts out to the first cross-section (1 m
  steps, ≤ 45 m) that — with the 3 m beyond — clears every other run of the cluster by 1.8 m; runs side by side that never part are cut
  together on one line across them (joint cut; gaps under 3 m within it paved up to the line). A run that ends at a joint with a run outside
  the cluster is cut at that joint's mitred cross-section. The ribbon ends exactly at a cut (`RowsAt` rows, a `Cut` with R = 0). A short
  access with its own cut at a member node keeps its ribbon from that cut, which is a cut of the outline. Not merged: a cluster with a
  bridge, tunnel or portal sample inside, a run end cut off by the tile's data, no clear cut, a cut that does not come out as one outline
  edge, or any part within 6 m of its tile's edge (only that tile ever draws it; across a border the templates stay).
- **Outline**: Clipper2 union of the stretches' carriageways, the member nodes' piece / mouth polygons (their norm fillets), the paved gaps
  between the runs (`GapPaving`: today's rule) and quads bridging two runs' ends at a joint; closed by 0.5 m (slivers under 1 m), each hole
  opened by 0.5 m (round island noses), holes under 2 m² paved; the exact union added back so the cut corners stay exact (< 1 mm).
- **Surface**: a 1 m band inside every kerb (UV0.x 0 → 1, so the edge line follows every kerb, fillet and median) and the core,
  triangulated (`PolyTriangulator`: ear clipping with hole bridging, Delaunay flips, inside edges ≤ 8 m; ≤ 2.5 m where the band cannot be
  built); UV0.x elsewhere the distance to the kerb (at most the half width); one marking code for the whole surface; the along coordinate
  weighted like the heights; normals up. Heights on the cuts the ribbon's rows, elsewhere the fitted runs' surface (each run weighted by
  exp(depth inside its carriageway / 1.5 m)); a kept driveway's mouth (its run from its cut to the node) adds its own heights, fading to
  nothing at the cluster's carriageways, so the surface ramps from the driveway's cut to the main road's edge as its mouth piece did. Shoulder and skirt rings along every kerb (into a hole at most 0.45 of its width; a ring
  that would fold is pulled in), ending on the ribbon's own rows at the cuts. One junction polygon: the car's ground and the kerb carve as
  before (`JunctionPatch`), plus carve lines across the inside every 4 m (the carve takes the nearest line's profile).
- **Markings**: overlays 3 cm over the surface: each through run's carriageway with the ribbon's own UVs (centre line runs on, same dash
  phase), stacked by rank. Its edge line only where the surface ends past it; across a road meeting it at an angle dashed (solid past an
  access); along a merging slip road dashed to the nose; between two marked carriageways where one merges into the other one dashed line (the
  higher-ranked road's); none beside another carriageway. Give-way / stop quads of the side arms (as
  `PieceDecals`).
- **Replaced inside a cluster**: the runs' ribbons, the member nodes' pieces, mouth polygons and decals, the paved gaps, and with them the
  depth layers there. Layers and gap paving stay for everything else (over/under, bridges, dual roads, driveways, clusters not merged).
- Survey: `PreviewJoins` flags joints whose centre lies on a merged surface (`merged` in joins.csv; "on a merged surface" in
  joins.txt): no ribbon ends meet there, so their "ribbon gap" probes measure kerbs and islands, not a seam.
- Build: in steps (finding, growing, Clipper, triangulation, heights, carve lines, overlays each yield at `StepMs`).

### Road edges, earthworks and the road surface (2026-11-19, second pass)
- **The terrain meets the ribbon edge.** The carve's flat band sits `RoadConstants.CarveLift` (ribbon lift − `EdgeTuck`)
  above the road line, so the terrain is 4 cm under the shoulder edge instead of 16 cm (which, with a vertical skirt and
  its shadow, read as a road floating on a dark line). `TileWorld.HeightAt` returns the ribbon on the road and the carve
  (+ the last 4 cm of the lift fading out) beyond it. Skirts now slope 0.5 m out and 0.55 m down into the ground
  (earth-coloured); the outer 0.45 m of the shoulder is clipped by noise in `Rally/Road`, so the edge breaks up into the verge.
- **Earthworks** (superseded for roads on 2026-12-13 by the road body below; pads and junction kerb lines still use it) (`RoadProfile.EarthworkWidth`, same rule in `CarveJob` and `Carve.compute`): past the flat band the carve
  runs to the natural ground over `FillRun` (2) m per metre of embankment or `CutRun` (1.25) m per metre of cutting, at
  least the class's shoulder blend, at most `MaxEarthwork` (10 m). A segment only claims cells its earthwork reaches;
  the nearest segment still wins a cell (ranking by distance past the flat band, as `RoadGraph.Nearest` does, was tried:
  it fixed the junction case below but let a wide road steal a narrow road's cells at grade-separated crossings).
- **Coarse clipmap rings** (4–16 m triangles) could not draw the band edge where it is: a triangle from a vertex on the
  band to one down the embankment sagged under the ribbon edge. In `TerrainClipmap` a vertex off the band (carve mask
  < 0.75) with a grid neighbour on it takes their height, so every triangle that holds the edge is flat at road height
  (`Clipmap.DrawnHeight` is the CPU twin used by the tests and `PreviewShots`). What remains is the ring's own
  resolution over a graded road: ≤ 8 cm at 64–128 m, ≤ 15 cm at 128–256 m, ≤ 30 cm beyond (test road with 10 % grades).
- **Nothing above the asphalt at any ring (2026-12-09).** The neighbours' *mean* put terrain over the road (owner,
  2026-12-08: "the terrain covers the roads some places"): it mixed in another road's band one cell away (a hillside road
  60 m higher: the 32 m ring 12 m over the road below) and, on a grade, band points a cell further up the road (a track in
  a cutting on a 1 m tile: 0.2 / 0.6 / 3.6 m over it at the 4 / 8 / 16 m rings, 64–512 m from the car). Roads graded on the
  bundle's smoother coarse ground run in cuttings against the 1 m DTM more often than before, which made it show. A vertex
  beside the band now takes the **lowest** band height among its six neighbours and the half-way points to them (quarter
  points from 64 m cells, so a band narrower than the cell is not stepped over): the error is all on the low side, hidden by
  the ribbon's 0.55 m skirt (≤ 25 / 50 / 80 cm under the edge at 64–128 / 128–256 / > 256 m on the test road). `RoadCoverTests`
  (coarse tile from the bundle fixture, hillside roads to ~20 %: nothing over the ribbon within 512 m, < 0.5 m at
  512–1024 m; 1 m tiles 3 m above the graded road: nothing over within 128 m). Left: from 64 m cells (beyond 1 km) two roads
  at very different heights within one cell (stacked hairpins) still share a triangle.
- **A lower road keeps the ground down (2026-12-27).** The carve gave each cell to the nearest line; a junction's kerb line (flat 7 m to either side) or a higher road took part of a slip road's lane beside it. After the nearest line every road
  on the ground (its band), kerb line (`CarveSegment.KerbKeep` 3.5 m) and path (its band) that covers the cell may lower it to its own height: `CarveSegment.Keeps` in `CarveJob` and `Carve.compute` (scratch `_Low`), `RoadGraph.LowestBand` in
  `TileWorld.HeightAt`. Beside a segment only (0.5 m past its ends), not where a tube wins the cell. `RibbonMesh.LowRoads` (an 8 m raster of the lowest road, one per build from a pool) takes the higher road's skirt down to that ground.
  Compare with `-previewNearestLine`. Left: a vertex ON a higher road's band is not lowered by the rings' rule above, so from the 8 m ring on ground still lies over the lower road.
- Measured with `PreviewShots -previewRoadDebug` (live, 59.6501, 6.34968, `road.txt` + the `edge fit:` log line).
- **A road is dry:** `TileWorld.WaterAt` returns no water on a carriageway or its shoulder. Measured against the carved
  road, roads graded near sea level sat under the 0.45 m sea plane and every OSM waterway crossing a road (culverts too)
  added 0.2–0.7 m: a hidden water brake (183 + 2 of 4143 live road points).
- Measured: edge samples floating > 10 cm, live within 600 m: 70.5 % → 30.3 % (2 m ring 99 % → 2 %, 4 m 79 → 12 %,
  8 m 76 → 14 %, 16 m 68 → 37 %).
- **Road surface**: `Editor/RoadTextures.cs` generates a 2-slice array (asphalt aggregate 2 m tile, crushed gravel 3 m tile,
  alpha = height) and its normal map, assigned by `SceneBuilder.RoadMaterials`; `Rally/Road` samples it in world XZ at two
  scales and angles (no stretching along bends, no repeat), with procedural darker rubbered wheel tracks, oil line,
  patches with sealed seams, ravelled edges onto a gravel shoulder and worn markings on asphalt; packed ruts with potholes,
  a lighter stony crown and edges, ochre/grey drift and damp patches on gravel. Normal detail fades over 25–115 m.
- Known limits: at a junction on a steep side road the side road's first quad off the main road sits up to ~15 cm off the
  main road's carve, so the main road's apron can show through it by up to ~12 cm on a 30 % side road (4 cm tuck instead of
  the old 16 cm lift); the coarse-only carve still sinks `CarveMargin` (0.3 m) under the band, so far away where no 1 m tile is
  loaded the ribbon edge stands ~0.3 m over the coarse terrain (under a pixel at that range).

### Road body: mound, fill and cut faces, ditches (2026-12-13, plan_20261212_embankment Phases 0–1)
Owner 2026-12-12: "make sure they are on a mound, filling in uneven ground and making the top surface smooth".
- **Mound** (`Core/RoadBody.Mound` → `RoadNetwork` fit target and border pins): main roads 0.5 m, tertiary / unclassified 0.4 m,
  tracks / gravel minor and service roads 0.3 m, town streets 0 (limit ≤ 50 km/h, residential, living street, driveways, parking
  aisles, paved service roads). Tags only (no kerb / sidewalk / lighting tags in the data). Decks and tubes keep their grading.
- **Body** (`Core/RoadBody`, `World/Shaders/RoadBody.hlsl`, used by `CarveJob`, `Carve.compute`, `TileWorld.HeightAt`): past the
  flat band (shoulder edge + 2 m apron, unchanged) the ground is clamped between a fill face (1:3 for 1.5 m of height, then 1:1.5)
  and a cut face (1:2, rock 5:1 within 30 m of a road tunnel), with a ditch on rural roads (owner 2026-12-14: its depth from the
  natural ground — shallow 0.5 m, 0.8 m bottom; deep 1.0 m / 0.5 m — at the toe of the fill face; in a cut at the band's foot, N200). Planar faces, no per-cell earthwork width; a face that has not met the ground 10 m past the band
  ends in a 5:1 wall. A segment claims a cell only where its body changes the ground; nearest still wins.
- **Ditch flags** (`RoadGraph.WayBody` / `BodyFlags`): on rural roads (those with a mound), not on a roundabout's inside, not within
  10 m of a bridge deck. `&ditch=off|shallow|deep` in the browser, `-previewDitch` / `-previewDitchAB` in the editor.
- Streams: a drawn river / stream (World/Water rivers, `RoadBody.Stream` carve segments after the roads, fine tiles only) keeps a road's
  face or blend down at the natural ground over its width + 1 m (`TileWorld.StreamBank`); the band (a culvert) is unchanged. The car's ground beside
  the ribbon (analytic, out to `CorridorReach`) does not know about streams.
- Railway beds and paths (`RibbonMesh` line areas) are Delaunay-flipped like other areas: ear clipping left end-to-end triangles.
- **Survey** `PreviewShots -previewEmbank [-previewEmbankSpots "NAME@LAT,LON;…"] [-previewDitchAB]` (`Editor/PreviewEmbank.cs`):
  terrain above the asphalt, slope roughness (e … e + 6 m), along roughness (e + 3 m), toe wander, fill / cut, mound on level ground,
  vertical curves vs N100 floors (`Core/ProfileCurvature`), CPU-vs-compute carve parity, carve time per tile, managed heap.
  Measured 2026-12-14, same six places before / after (fine tiles, compute carve): slope roughness p50 −29 … −61 % (Fv258 7.4 → 3.5 cm,
  Hedmarken 7.5 → 4.2, Eidfjord 7.1 → 4.3, Lillehammer 8.2 → 5.9, Steinberg 8.4 → 6.0, Måbødalen 9.5 → 3.7), along-road p50 −65 … −98 %;
  terrain above the asphalt unchanged (±1 %); p99 roughness and "not at the natural ground at e + 13 m" up (knees, end walls); tyres
  survey unchanged; CPU carve time per tile +15–17 % (Lillehammer coarse 19.4 → 22.6 ms; the plan's budget was +10 %).
- Not done (plan Phases 2–3): 3 % cross slope (the 6 cm crown stays), guardrails on fills > 2.5 m, junction kerbs and house pads on
  the body, gravel edge strip, rock faces on bare-rock land cover, the coarse widen / sink and the apron.

### Smooth along the road: no bumps mid-road (2026-12-14, `tasks/plan_20261214_road_bumps.md`)
Owner 2026-12-14: "roads are plane across and continuous in the speed/length direction. Currently there are bumps in the middle of roads".
- **Survey** `PreviewShots -previewProfile [-previewProfileRadius M]` (`Editor/PreviewProfile.cs`, combine with `-previewTyres`): every graded
  way within M m (2500) of the start every 0.5 m along the centre and the right lane's two wheel tracks; the car's ground (`HeightAt`), the drawn
  ribbon (raycast) and the graded line; d2 over 1 / 5 / 20 m, radius vs the N100 floor, steps, nine-point cross sections every 5 m; places
  mid-road / at shared nodes / at way ends, causes, ±40 m profile dumps with the nearest-road hit (`profile.txt`, `profile_bumps.csv`,
  `profile_spots.csv`). Runs on old checkouts too (own copies of the mound rule and the N100 table).
- Found: the road body's mound adds no bumps (the same counts ±2 % before and after it at eight places); the bumps were older readings and
  drawings of the road, now fixed:
  - **Past a run's end** (a run ends where NVDB's width or the surface changes, or at a tile's edge) `RoadGraph.Nearest` no longer gives the
    end point the flat-band head start (`Seg.RunA / RunB`, more than `Seg.RunPast` = 5 cm past it; on the joint both runs keep it): the wider
    run's end held the outer wheel track at its own height for ~3 m and then dropped it (up to 95 cm on Fv258, 52 cm on Messenlivegen).
  - **Bank run-off rounded** (`Banking.RunOffRound`, two exact moving means over 15 m; the envelope runs off 15 m further from flat samples so they
    stay exactly 0; the rate per metre is never raised): the corners of a linear run-off were kinks in each wheel track's grade.
  - **Ribbon stations where a quad cannot follow** (`RibbonMesh.Curves`, `TwistTolerance` 4 mm, ≤ 8 pieces on the chord, cross lines turned
    gradually): a segment whose bank changes, or whose cross lines turn on a grade, was drawn up to 2–7 cm off the car's ground at the middle.
- Open: heights are read at the projection onto the nearest 5 m segment, which steps across the inside of a bend sample on a grade (~2 cm on a
  12 % bend of R 40 m); reading them between the ribbon's cross lines was tried and made Lillehammer's wheel tracks worse, so it is not in.

### Bridges (2026-11-20)
Port of `legacy-js/src/bridges.js` (`Roads/Bridges.cs`, `Roads/BridgeMesh.cs`).
- **Which stretches:** a way tagged `bridge=*` (not `no` / `culvert`, not a tunnel) is a span end to end; any other way
  is one where it crosses water for ≥ 6 m with water on both sides 4 m past its cut-through and the DTM at water level
  (`Bridges.WetCore`; a causeway is land, a ford never a bridge, a 2.4 m stream a culvert). The water is
  `WaterProbe`: the tile's OSM lakes and rivers (underground waterways left out, `Waterway.IsUnderground`), the DTM's sea cells where a tile is
  loaded, and the lakes / rivers other tiles already built (`TileWorld.InMappedWater`). Each core is widened by one 5 m
  sample to the abutments on the banks; piers every ~30 m on spans over 24 m.
- **Profile** (`RoadGraph.SetTile`): the raw ground over a span is the straight line between the banks before the usual
  grading (pinned ends since 2026-11-20, so a tagged way's ends stay on its banks), junction easing never moves a span's interior and
  ignores a deck more than `PassOver` (2.5 m) above or below, then `Bridges.ApplyProfile`: a Hermite cubic between the
  abutments with the approach grades, a 2 % arch (≤ 1 m), and where needed a lift to 2.5 m over the water (over the sea
  plane at least) (until 2026-12-26 also 0.8 m over dry ground: `Bridges.LiftOverLand`, off), ramped out over 15–90 m and tapered to nothing at the way's own ends.
- **Carve:** a span is a `CarveSegment.DeckOnly` (out to `RoadConstants.DeckHalf`, reach + 10 m): it takes part in
  "nearest wins" but leaves the cells it wins natural, so nothing under a bridge is carved and an approach road's
  embankment stops where the deck is nearer (no end cap filling the river). Its footprint is 128 on the mask (no trees).
  Natural, but never above the deck (2026-12-12, `RoadProfile.UnderDeck`, CarveJob and Carve.compute): on the slab at most
  its underside, beyond it a cutting from the deck top back up to the ground (`CutRun`), never a fill. The networks are
  fitted on the bundle's 20 m DTM, which averages a river bank into the river, while the fine tiles draw the 1 m DTM:
  at Eidfjordelv bru (OSM 779068376, Eidfjord) the abutments were graded 3.6 / 3.3 m and the 1 m banks are 5.0 m, so the
  bank stood up to 1.3 m on the deck near its NE end. `BridgeAbutmentTests` (real ways, bundle cells and 1 m DTM).
- **Drawn:** the ribbon as before on top of `BridgeMesh` (one mesh per tile, house material, casts shadows): concrete
  slab `DeckThickness` 0.9 m out to `DeckHalf` = carriageway + shoulder + 0.6 m (the ribbon skirts end inside it),
  piers and abutment walls into the ground, never in the free room of another road (`RoadRoom`: band and shoulders, 0.2–4.5 m over it; a wall is cut there, a pier moves to the nearest free sample, `RoadSample.NoPier` keeping it off railways and paths, or is left out). **Railings** (`DeckRails`, 2026-12-27; owner: "Bridge at point is a mess", Ring 3 over
  Gjerdrums vei): one along each outer edge, on the deck's slope, and 12 m on past the abutment down into the ground, not
  across a side road; two decks beside each other (edges within 1.5 m, heights within 1 m) share one rail midway and the slab goes on
  to it; none where it would stand on a lane, nor on another road's shoulder within 1 m of its height; over a lower road's shoulder it stands at its own road's edge (`Fit`, which takes only the part in the way out of a piece: a notch where two arms part is closed; none over a lane less than 2 m under it), and it ends with the deck where the road is wider from there on. A paved deck is asphalt from railing to railing (`RoadMarkings.DeckBit` 1024 in
  the ribbon's marking code, `OnDeck` in Rally/Road): no gravel shoulder, no ragged edge.
- **The ground under a deck** (`DeckShadows`, 2026-12-27): the terrain model has many bridges in it (Ring 3: 121.2 m under the deck, 115.7 m to both sides).
  A road under a tagged bridge takes its ground from both sides of it (the deck's half width + 22 m), and has no mound there; the deck's headroom counts from the road's own line there (`LineUnder`). After the first fit a road
  that still leaves less than 4.7 m goes down as a whole (`RoadNetwork.DigTargets`, 3 m at most), with ramps of 50 m per metre along every road that goes on; near a fixed height only as far as a gentle ramp allows, for 3 m of room a steeper one.
  Three bridges keep the rules of before (`DeckShadows.AsBefore`). - A road meeting a deck is never `Covered`
  by it (its ribbon runs to the abutment).
- **Car:** `TileWorld` is an `ILayeredGround`: `CarController` sets `ReferenceY` to the car's height around its step.
  Within `DeckHalf` and no more than `DeckCatch` (1 m) under the deck top the ground is the deck (ribbon on the
  carriageway, slab to the rails), dry, with the road's surface; under it the river bed and its water. Other callers
  (NaN) get the deck. Rails and piers are a `MeshCollider` on layer Buildings (the rails a band from 0.5 m under the deck
  to 1.25 m over it, so a car in the river passes under them).
- **Quays:** no road is graded from ground under `RoadGraph.MinGradeGround` (sea plane + 0.5 m): shore and quay roads over
  the DTM's sea cells used to be drawn under the 0.45 m sea plane (183 of 4143 live road points at Sand).
- `PreviewShots -previewLook "LAT,LON;…"` shoots each spot across the nearest road from both sides, low down and along it.
- **Headroom over roads under a bridge** (2026-12-09, Stavanger: Pyntesund bru, OSM 1176299404, was graded 1.0–3.0 m over
  Smaleveien, Engøyklubben and a service road under it, and a car on the service road got the deck as its ground):
  `Bridges.UnderPasses` finds every drivable way crossing a tagged bridge in plan that does not meet it at one of its end nodes
  (a road sharing a node between the deck's ends passes under it, as in the fit), and `Bridges.KeepHeadroom` makes the deck at
  least a bump on its height there, `RoadConstants.OverpassClearance` (4.9 m, N100 fri høyde) + `DeckThickness` over the ground
  of that road, level over its width and ramped out over `Bridges.HeadroomRun` (40) m per metre of lift (20–150 m). Not tapered
  at the deck's ends: the approaches rise to it in the network fit. The road under it keeps its own grade; with the deck more
  than `PassOver` above it, its carve and the car's ground are its own. Measured at Buøy (`-previewCrossings`): 3.0 / 2.4 /
  1.0 m → 6.6 / 8.6 / 8.8 m. `TunnelTests.OverpassBridge_OnFlatGround_…`. Beyond that ramp the level falls at 4 %, or 2 % steeper than the deck itself, until the deck is back on its own height
  (2026-12-26: it was held level to the deck's end, and Fetsund bru's east end stood 11 m too high); an end up to `LevelDrop` (2 m) lower is still held level. A fixed end (a split, a tunnel mouth)
  of an ordinary deck is reached over the way from the nearest road under it at 5 %, or as steep as its headroom asks for (`Bridges.EaseToPins`); 10 % where that road is right at the end.
  A deck that climbs `ArchGrade` (4 %) or more has no arch.
- Known limits: a way is graded once, with the water known then (its own tile's OSM water and tiles already built);
  `HeightAt` without a reference height answers the deck (a camera or sign under a bridge sees the deck); a road under an
  overpass is carved under the deck (layer rule, see Tunnels); an ordinary deck is
  concrete whatever its real material (large ones: "Large bridges"); pace notes do not call bridges.

### Large bridges (2026-12-24, 2026-12-25)
Package 1 of `tasks/plan_20261223_tourist_sites.md` (owner: "The top 50 tourist destinations should be implemented with nice 3d rendering").
- **Which:** `Roads/BridgeTable.g.cs`, made by `bake/gen_bridges.py WORK` from NVDB 60 (Bru) and OSM: suspension and cable-stayed bridges from 60 m main span, arches and
  trusses from 40 m, haunched box girders from 100 m, the two floating bridges: 360 decks. OSM's `bridge:structure` is not in the bundle; NVDB's Byggverkstype gives the kind for all of them.
  `KNOWN` in the script holds what differs from the rules, each with its source.
- **The road on them** (`BridgeTable.Crown`, one line in `RoadNetwork.DeckProfile`): the surveyed heights (NVDB 60, 825, 640; a C2 cubic B-spline), ends included, so ribbon, carve,
  car ground and structure have one source. The old ends stood on the terrain model's ground at the abutments, metres too low beside water: Storseisundbrua climbed 12.8 % where the real one climbs 9.
  A pinned end (a tunnel mouth: `StructureJoins`; a split) keeps its height, the difference fades out over 40 m a metre, at most 45 % of the deck. A split inside a large bridge takes the survey (`InsideY`).
  A deck chain that goes on over 30 m past the bridge comes up to it there. On 48 mostly short ones the road stays as graded (`Form & 256`: too few surveyed points, or `WHOLE` in the script: Kvellandsbrua Østgående, Evanger V, Brattsund).
  `KEEP` (`Form & 512`, `1024`: one end stays as graded) is empty. A deck split less than 20 m from the bridge's end takes the survey (`NearLarge`); a deck beside the lanes on the same structure too (`BridgeTable.Beside`).
- **The roads up to them** (`RoadNetwork.BridgeApproaches`): within 160 m along every road that runs on from a deck's end, the ground the fit pulls towards lies within 6 % of that end's height
  (the terrain model has the real embankment half washed out).
  `RoadNetwork.ReachOf` finds the nodes within 160 m over roads and ordinary decks; decks end within the same slope there, and so does a tunnel's portal without a registered height, or with one no road
  could climb to (over 15 %, Mjønestunnelen behind Åstfjordbrua).
- **Structures** (`Roads/BridgeShapes.cs`, pure geometry on a `DeckAt`): portal or A towers, main cables as parabolas with the low point 2.4 m over the deck, backstays, hangers;
  pylons with fans of stays; girders span/18 deep over the piers and span/45 in the middle; arches under, half through or over the deck, trussed or solid, network hangers,
  masonry vaults; lattices under and trusses beside the deck; pontoons (Nordhordlandsbrua, Bergsøysundbrua); Gamle Bybro's two red gates. Tower tops: `KNOWN`, else span/10 over the road at midspan. Towers stand by the shore where the
  main span is as wide as the water (Kartverket DTM 10), else about the road's crest.
- **Nothing in the room over a road** (2026-12-25): with the drawn roads known (`IRoadQuery`), a cable, stay, hanger or lattice panel that would come within 5 m over any lane, the bridge's own, a ramp or a road below, is not
  drawn (`Site.Blocked`), backstays look for a steeper place, girders and beams under the slab stay clear of the headroom of roads below (`Site.Room`), a girder with no room at all is left out over those lanes and closed on both sides, piers move up to 8 m along the deck or go (`Site.Free`), arch ribs lift up to 2 m. Two carriageways on one structure: the edge is each carriageway's drawn outer edge, not the table's width.
- **Drawn** (`Roads/BridgeShapeLayer.cs`): from 9 km as a far shape made from the table alone (no tile needed), the full one within 1.8 km, built again on the drawn deck when its tiles are in
  (`SetDeck`). Solids use Rally/Sights, cables and bars Rally/Cable (`Roads/Resources/Bridges`): camera-facing, at least a pixel wide, alpha = real over drawn width, after the water. Towers over 60 m carry the red
  lights of Rally/SightGlow. Radii × 0.6 on phones' NEAR detail, × 0.7 when AUTO QUALITY has turned vegetation down. Legs and piers near the car are one MeshCollider, the drawn boxes.
- **A/B and survey:** `&bridges=0`; `PreviewShots -previewBridges` (bridges.txt: `foot_on_road`, `foot_in_house`, `in_car_space` = 0), `-previewBridgeSet cables|all|NAMES` (the same for the table's bridges all over
  the country from the bundle, 25 minutes for all, with grades of decks and approaches), `-previewBridgesOff`. Tests: `LargeBridgeTests`.

### Roads tagged as bridges by mistake (2026-12-25)
`OverpassSource.AddLine` drops the bridge tag of a way longer than any bridge (`CanBeBridge`: 2 000 m, small roads 550 m). In `RoadNetwork.DeckProfile` a deck over land that stands higher than the line between
its ends, with no water, road or railway under it, follows the ground (`Bridges.OverLand`), and so does any deck over 40 m from that line or with a height that is no number (`Bridges.Impossible`, logged).

### Piers of ordinary bridges (2026-12-25)
Owner: "this bridge is a suspension bridge so no pilars underneath. Try to work this out for other bridges in norway". `Bridges.MarkSpans` put a pier about every 30 m under every deck over 24 m.
- `bake/gen_bridge_piers.py WORK` → `Roads/Resources/Bridges/Piers.bytes` (35 kB, 4 085 OSM ways): NVDB 60's length and longest span ("Lengste spenn") give the number, ceil(length / longest span − 0.05) − 1,
  none where one span carries the bridge; the longest span lies over the water, railway or road it crosses (OSM; the sea from DTM 10). Ways OSM alone tags suspension, arch or cable-stayed: none.
- `Roads/BridgePiers.cs`: places are metres from the way's first node, so every region and tile that holds a part of the deck has the same ones. A pier on a road, railway or path below moves along or goes, as before. No facts: the old rule. In the bake the side spans' piers step out of what passes under them (at most 1.1 × the longest span apart), and one within a tenth of a span of the deck's end is the abutment: none.
- A long span has a girder under its slab (span / 22, at most 3.5 m), no deeper than the room over what is below.
- Of the 4 085 registered bridges with a longest span that the game draws, some 2 200 had a pier inside it, now none (`piers.json`, the 360 included). The number of spans is the register's also where the map draws the bridge longer.

### Structure joins: bridge → connector → tunnel (2026-12-18)
Owner at Hardangerbrua (Rv 13, OSM 71221277 + 718438249): "Tunnel has opening high above bridge" at both ends, and "the bridge
seems to be placed too low". The deck ran straight into Vallaviktunnelen (north) and Butunnelen (Bu, south) over 13 m and 15 m OSM
ways. Each structure took its own ground: the deck's ends the 20 m DTM at its end nodes (31.8 / 57.7 m, the cliff averaged with the
fjord), the tubes' portals the DTM at their nodes (50.3 / 69.4 m). The short ways climbed 18.5 / 11.7 m between them, so both portals
stood over the deck and the deck fell 26 m across the fjord. NVDB 69 surveyed the portals at 52.05 / 50.6 m.
- **Rule:** where a tunnel, bridge or overpass way meets its neighbour way, the structure's end (portal sill, deck end, abutment)
  sits at the shared node's road height. Along a chain bridge → connector → tunnel the heights are continuous, with no step at
  any shared node. A portal's opening is centred on the road, its sill at road level, its top at road + clearance.
- **Which joints** (`RoadNetwork.StructureJoins`): from each tagged deck's end node, a tube way's end reached at the node itself or
  over ways that are neither tube nor tagged bridge, through nodes where only two ways meet, within `RoadNetwork.JoinReach` (60 m).
  - A joint is decided only where the old heights are steep apart. The tube profiles are worked out once unpinned; the portal's
    height there and the deck's graded end (its headroom ramps included) must differ by more than `JoinGrade` (8 %) over the link,
    judged over at least `JoinMinRun` (5 m).
  - Elsewhere the fit joins them already: Vålerengtunnelen's 57 m ramps (1.9 / 2.8 m); Brynstunnelen, where judging from the ground
    pinned the overpass's deck ends 2 m low.
- **Joint height:**
  - NVDB 69's surveyed road height at the portal (`NvdbTubes.PortalHeight`: within 25 m, and within ground − 40 … ground + 5 m);
  - otherwise the lowest of the deck's end, the portal's ground and the portal's own height.

  The tube's portal is pinned to it (`Tunnels.NetworkProfiles` `pin`, the profiles worked out again), the deck's end takes it
  (`DeckProfile` y0 / y1), each connector way is fixed level at it. Within 60 m of a joined end the deck keeps its dry clearance
  only over ground under the joint height (there the DTM is the cliff smeared out over the water).
- **Data:**
  - Over the bundle, 217 bridge ends run into a portal (176 over a connector), with a median 6.7 m between the two DTM heights.
  - At the 113 that have NVDB heights, the deck end's DTM is a median 3.5 m off and the portal's 6.4 m.
  - NVDB 69 heights agree with nearby NVDB sign heights (median 0.00 m) and lie a median 6.5 m under the 20 m DTM at the portal
    point. The bundle's NVDB 67 runs have heights since the December bake, but `RoadStubs.Prune` drops them.
    `Tunnels.SeaFloors` (on, 2026-12-27) gives the tube networks that go under −35 m in the register their surveyed floor (Resources/Bridges/Tubes.bytes, made from NVDB 67) instead of −40 m: the first `MouthKeep` (100) m from
    every mouth keep the terrain's floor, from there it goes to the register's at `SeaGrade` (9.8 %) at most, never above the floor it had; between two mouths that grade does not join it stays as it was. The sea bed is not known:
    the register's floor is used as it is. 76 regions, 168 km of tube: two thirds of the length within 2 m of the register (1 % before); no road outside a tube moves; one height on both sides of every region border.
    `Tunnels.RegisterFloors` (off) takes the floors of all tubes from there, mouths too.
- **Surveyed heights** (2026-12-27; the mouths on since 2026-12-28, the others off; `-previewMouthsOff`, `-previewTubeSurvey`, `-previewDeckSurvey`):
  - tunnel floors from NVDB 67, 3 % at the mouth and at most 8 % from 50 m in; where no such road joins two mouths, the old floor;
  - `MouthHeights` (`Mouths.bytes`, bake/gen_mouth_heights.py): the mouth and the road outside at their surveyed height, faded into the terrain's within 200 m, so the mouth stands in a cutting. Left out by script (`bake/mouths_left_out.txt`) where a road broke a law more than before or ground came to hang over the tube's roof;
    made again when the road data, the terrain or the fit changes (bake/README.md). The file stays packed in memory, a way is unpacked when asked for;
  - `BridgeHeights` (`Heights.bytes`, bake/gen_bridge_heights.py): ordinary decks at their surveyed height, not where that leaves no room for what they cross; `RoadNetwork.HoldUnder` holds the road beneath
    where the headroom was counted from and digs it down by 3 m at most.
  - Checked with `unity/Tools/roadscan` over the whole country.
  - NVDB heights are used at joints only: given to every portal, they cut the approaches deeper into the 20 m DTM (pit holes +8 at
    Hardanger, +3 at Granvin).
- **Paths and railway beds near structures** (`RibbonMesh.Areas`):
  - A strip is pulled toward a road's height only as far as it could reach it from its own smoothed ground: `StripReachBase` 2 m +
    `StripReachGrade` 0.5 m per metre past the road's edge, fading over `StripReachRamp` 2 m. A cycleway on the hillside over
    Butunnelen's mouth (OSM 237168107) was dragged 23 m down to the road in the portal's cut and dug a 14–24 m pit.
  - A strip whose surface lies within `StripClose` 4.5 m of the lane keeps the road's height even so (fading to `StripFar` 8 m), when its smoothed ground is
    less than 5 m over the road (none from `StripCliff` 7 m): a path at the foot of a cliff (Bontelabo, Bergen, 2026-12-31).
  - A foot or cycle path (not a railway bed) lies level across: no point is farther from its middle line's height than `PathCrossFall` 10 % allows (`PathY`). Its own ground is shifted by what the road beside it lies over or under
    the raw terrain there, less `PathLeast` 0.5 m, all of it within `StripClose`, none at `AreaBlend` 20 m; not where the nearest road ends in a tunnel's mouth (2027-01-01, Lyderhornsveien).
  - A strip's outline is carved flat at its own half width + `StripKerbApron` (1 m), not the junction kerb's `RoadProfile.FilletFlat`
    (8.75 m): `JunctionPatch.KerbFlat`, `IJunctionSurfaces.NearestJunctionKerb(..., out flat)`, also for the car's ground in `TileWorld`.
    The wide flat had cut 20 m shelves into hills along paths (Bergen South).
- **Prune:** `RoadStubs.Prune` keeps `RoadGraphData.TubePortalMids` (NVDB 69's portal line middles with heights). NVDB's tube runs
  and portal positions are still dropped there, as since 2026-12-06. Carrying them moves drawn portals (`PortalAt`): Bergen TUBE_GAP
  17 → 3, but a 19 m pit at Sædalstunnelen. Left for the owner (tasks/todo.md).
- **Hardangerbrua now:** deck 52.05 m (Vallavik) → 52.4 m → 50.6 m (Bu), level links, portals at deck level.
- **A/B:**
  - `RoadNetwork.StructureJoinsOn`, `Tunnels.NvdbPortalHeights`, `RoadStubs.KeepNvdbTubes`, `RibbonMesh.StripReach`,
    `RibbonMesh.StripKerbOwnWidth`;
  - `PreviewShots -previewJoinsOff` switches off all of them (= before);
  - one switch each: `-previewNvdbPortalsOff`, `-previewKeepNvdbOff`, `-previewStripReachOff`, `-previewStripKerbOff`.
- **Survey** (`Editor/PreviewStructJoins.cs`, run by `-previewTunnels [R]` and `-previewAll`; `structjoins.txt`, `decks.txt`): for every
  tube portal, bridge end and overpass end within R, against each piece ending there:
  - `node_step` (> 0.05 m);
  - `grade_kink` (> 8 % between the structure's last 5 m and the neighbour's first 5 m);
  - `steep_connector` (a ≤ 60 m way between two structure ends climbing > 8 %);
  - `car_step` / `car_gap` (the car's ground every 0.5 m over ±15 m: a step > 0.1 m, or > 0.3 m off the graded road);
  - `portal_sill` (the car's ground 1 m inside and 1 m outside the drawn portal differ by > 0.1 m);
  - `portal_off_centre` (> 0.5 m);
  - `overlap` (another piece at the joint within 2 m of height);
  - per deck: `deck_sag` (> 1 m under the line between its ends), `deck_grade` (> 300 m long and > 5 %) and `deck_end_vs_nvdb`
    (> 1.5 m off an NVDB 69 portal within 40 m).

  `decks.txt` lists every deck over 300 m every ~25 m.
- **Results:**
  - Before → after over the 14 survey areas (CHANGES 2026-12-18): node_step 0; steep_connector Hardanger 2 → 0, Lærdal 1 → 0,
    Oslo 2 → 0.
  - Holes, trenches and TUBE_GAP equal or better, except one 4 m pit sample each at Butunnelen's other portals and at a Stavanger
    cycleway cut (tasks/todo.md).
  - Tests: `StructureJoinTests` (Hardangerbrua fixture from the local bundle: ways, NVDB 69 portals, terrain cells 6_821 / 6_822;
    a path on a terrace over a road).

### Split tubes: one tube mapped as two one-way halves (2026-12-19)
Owner at Nibetunnelen (Rv 523, Oanes, Rogaland; OSM 1157461612 east-bound + 35541441 west-bound, primary, 80 km/h): "There was a large
hole in the ground in tunnel, also entry seems to be somewhat blocked". NVDB 67 has one tube (113 m, T8); NVDB 838 one 8.3 m carriageway
(adskilte løp "Nei"); NVDB's tunnel lamps (87) put the road at 46.0 m at the west portal and 50.1 m at the east one. OSM maps it as two
one-way ways that leave Ryfylkevegen at one node in the west and end 8 m apart in the east. Three faults met there:
- **Widths:** the east-bound way, 3–4 m off NVDB's line, took half its width; the west-bound one, 2.2 m off it, took all 8.3 m (8.3 <
  `SplitRatio` 1.6 × its own 5.25 m). **Rule** (`RoadWidths.SplitLines`): a both-ways NVDB width line that one-way ways run along in both
  directions is a road OSM drew as two halves; every one-way way on it takes half its width, however close it runs to the line. A one-way
  street (one direction on its line) keeps the whole width; roundabout rings take no part (in the A/B Østensjøveien's ring at
  Jernbaneveien, Oslo, took half the approach's line). `RoadWidthIndex.Nearest` gives the line's direction there.
- **Blocked mouth:** `RoadNetwork.PortalAt` moved each half's portal in on its own (east-bound 20 m, west-bound 17 m: the 20 m DTM smears
  the cliff over the mouth), where the halves had diverged, and the wide west-bound tube's wall and face stood in the east-bound lane at the
  reported spot. **Rule** (`RoadNetwork.SharedMouthOnNode`): a portal node two tube ways share keeps the drawn portal on the node; both
  halves start from one point and one opening. Halving the width alone still left the two portals apart and the lane blocked (18 steps).
- **Hole:** the east portals took the 20 m DTM on the hill over the mouth (70.6 / 73.6 m: the node and the ground 10–30 m out both on the
  slope down to the road), so the 105 m tube climbed 22–24 % and its crown came out of the hill before the east mouth, where Rally/Tunnel
  clips the roof open (TUBE_GAP 6 there). **Rule** (`Tunnels.MaxGradeBetweenPortals`, `MaxPortalGrade` 10 %): no portal stands higher
  than another portal of its network plus 10 % of the distance along the tubes between them; a pinned portal (a structure joint) holds.
  Only portals where a road meets the tube count, both as the limit and as the limited (a dead end in the rock, a tube way whose
  continuation lies outside the region's context, neither moves nor pulls: lowered, Akslatunnelen's put Sjukehusgata onto Ellingsøytunnelen's
  crown), and only tube networks of at least `UnderpassMax` 60 m (a 6 m service tube in Teleplanlokket's mouth added two TUBE_GAPs).
  Over the bundle (Python model of the portal rule) 638 of 6205 road portals are lowered; at the 73 with an NVDB lamp or portal height
  within 30 m the median error falls from 11.6 m to 7.1 m (61 closer, 1 farther by more than 0.5 m). At 8 % Spiralen (Drammen, 10 %) would sink
  32 m and real 9–12 % tunnels move away from NVDB. Nibetunnelen now: 48.1 m → 58.6 m (NVDB 46.0 → 50.1 m).
- **A/B:** `PreviewShots -previewSplitTubeOff` switches off all three (= before); one each: `-previewSplitHalvesOff`,
  `-previewPortalGradeOff`, `-previewSharedMouthOff`. `NibeTunnelTests` (fixture `Tests/EditMode/World/Fixtures/Nibe`).
- **A/B results:**
  - Over the 15 standard areas + Nibe (`-previewAll -previewNoCompute`, `-previewSplitTubeOff` vs on; pairs re-run where the loaded area
    differed): Nibe TUBE_GAP 9 → 3 (the 3 left are Hølleslitunnelen's), PORTAL_OFF_COVER 1 → 0, trenches 15 → 14, the two tubes 0 m out
    of the hill (were 5 m each), east portals' car grade change 41.5 % / 22.2 % → 16.0 % / 9.3 %; holes equal or fewer everywhere (Oslo
    West 89 → 61, Ålesund 79 → 73, Drammen 80 → 71), TUBE_GAP and trenches equal elsewhere. Portal floors moved at Nibe, Drammen
    (Spiralen's top portal −1.9 m), Bergen (one, −0.3 m), Lærdal (Raubergtunnelen −2.6 m) and Oslo (four, ≤ 0.7 m); with the dead-end and
    underpass limits none moves at Ålesund, Oslo West or Kristiansand (the first runs without them lowered Akslatunnelen's dead end 22 m and
    put Sjukehusgata on Ellingsøytunnelen's crown, CROWN 0 → 1, and a 6 m service tube at Lysaker, TUBE_GAP +2).
  - Left: Nibe's approach trench +15 m (the east approaches cut into the hill to the lowered portals: the real road is at 50–52 m there);
    Spiralen's top portal car_gap 3.4 → 5.2 m (the car's ground off the graded road there before the change too); Nibe's east portals stay
    8 m over NVDB's lamps (58.6 m against 50.1 m: the cap only limits the climb; NVDB heights at every portal remain the owner's call,
    tasks/todo.md since 2026-12-18).

### Tunnels as Statens vegvesen has them (2026-12-23)
Owner: "Does veivesenet have tunnel info? Is this used in getting things right?" → "For tunnels do 1 2 and 3". NVDB 67 Tunnelløp (1 563 tubes) and 69
Tunnelportal (2 187) were in the bundle, but `RoadStubs.Prune` dropped them from nearly every region. `Geo/Signs/TubeTags.Apply` now writes what they say
onto the OSM tube ways when a region's roads come in (as the measured houses, `rally:dom`); the tags pass the prune, the tiles and the neighbour regions.
A way takes the run within 8 m and 30° beside most of it; walkers' tunnels (GS-, sykkeltunnel) are left out.
- **Name and length** (`rally:tunnel`, "Lærdalstunnelen|24509"): 1081 without what names one tube of several ("hovedløp", "løp mot Bergen", "pårampe",
  "nordgående", `CleanName`); where only the place is left ("Opera Ekeberg") and the OSM way has the tunnel's name, that. Length 1317, the longest tube of
  that name under one Tunnel (581); the line's own where it cannot be (Fåbergtunnelen: 2.9). Shown on the status line for 4 s on entering, once per visit
  (`EntryNames`, first of its kinds, no 100 m to settle), from 100 m. Named: 1 723 of 4 496 tube ways, 1 429 of 1 800 km. A name on the status line now
  waits while another message is there (a penalty, a room's).
- **Size** (`rally:tube`, "8.5;0"): 1977 Tunnelprofil is the tube's whole width at the road (N500; T8,5 = 8.5 m), 3897 a rectangle's. `LaneSpec.Tube` /
  `RoadHit.Tube` / `TunnelPiece.Tube` (`Core/TubeShape`, 4 bytes) carry it to everything that asked `RoadConstants.TunnelHalf` with the road's half width:
  mesh, colliders, terrain holes, carve, camera, car's ground, houses, signs. Registered tubes were 9.5–12 m wide before (T8,5: 11.1 m in the middle).
  - *The road gives way:* the carriageway ends 0.4 m before the wall (a T8,5 so has 3.2 m lanes and a metre to the wall, as N500), the shoulder at it.
    Where NVDB's road is more than 1 m wider than the profile (its smallest cross-section), the tube follows the road. The road outside narrows to the
    mouth (`RoadGraph.Mouth`: 0.2 m per metre, as wide as the tube for the last 5 m), so portal frames never stand on a shoulder.
  - *No wall's end in a lane:* a tube's walls open and close at most 0.05 m per metre (`Widen`), also where it goes on as a narrower tube way (`Onward`), and
    run on from piece to piece without a step (`TunnelMesh.Joint`); at
    splits `TubeRooms` rounds the wedge outside a bend, a wall's last bit under 0.6 m is not built, and where two tubes are nearer than a wall is thick
    its solid is thin. `-previewTunnels` counts WALL_ON_ROAD: a car at either edge and in the middle of the carriageway, every 2.5 m of every tube and 10 m
    out of its portals, that touches a tunnel's collider.
  - *No crack or hole in a tube's inside* (a wall that closes in is a run every 5 m, so joints are many): two runs that go on into each other end on one line
    (`TunnelMesh.Onward`; each square to itself, a crack opened on the outside of a bend); a flat roof under the next tube's floor is drawn (it counted as
    inside that tube), and the upper tube's shell ends at its floor instead of hanging from the lower one's ceiling. TUBE_GAP asks the drawn triangles where
    PhysX misses.
  - *Height:* the arch springs at 4.2 m and rises 0.45 × the half width as before; its area is the registered one (1367, medians: T5,5
    28.4 m² against 29.4, T8,5 48.5 against 49.7, T9,5 55.8 against 53.6).
  - *One tube as two one-way halves* (Nibetunnelen) and tubes with no profile (≈ 395 of 1 563) keep the width from the road.
- **Speed limits** (2026-12-27): NVDB 105 has no heights here. `Gameplay/TubeLimits.Mark` cuts the limit lines at the ends of the register's tunnel lines (67, from the tile's `RoadGraphData.TaggedFrom`) and
  marks what lies on them; `SpeedLimitRule.KmhAt(tube:)` asks the car's own level first, in a tunnel up to 30 m off (OSM's tubes lie beside the real ones), then any.
- **Boxes:** "Rektangulært tverrsnitt", Lokk and Senketunnel (135 tubes), and every tube network under 60 m that NVDB does not have (1 700 underpasses):
  vertical walls, a flat roof at 10883's height or 4.9 m, a 0.4 m slab, a portal frame 0.8 m over the roof. An underpass so needs 1–2 m less depth under
  its road; a long box keeps the floor the arch gave it (`Tunnels.NetworkProfiles`: raised with the roof, Bjørvika's ramps met other roads' levels). The terrain is cut open only to the slab's top, so grass lies on it. No trough walls: tried, but beside the game's sloped cuts (soil 1:2,
  rock 5:1 near a portal) they stood as loose blocks (Nygård); they need a vertical cut in the carve first.
- A tube across a region border in one tile kept neither its depth (daylight inside) nor its joints (a portal drawn in the rock): `RoadGraph.Joined`.
- A/B: `TubeTags.Shapes`, `-previewTubeShapesOff`.
- **Where the tube begins** (`rally:mouth`, "0;25": metres in from the way's ends, `TubeTags.MouthIn`): only where the tube's line (67) ends and one of its portals
  (69) stands at one place (≤ 8 m apart). A 69 point alone is no mouth: of the 223 lying more than 8 m inside an OSM tube, 89 belong to a tube
  that starts at OSM's end, and 43 are a point on a built portal as long as that (3097), many under 15–65 m of rock.
  NVDB says so clearly at 1 474 of the 2 800 mouths of registered tubes. `RoadNetwork.PortalAt` then:
  - puts the portal in at the surveyed mouth where the ground had no answer and nothing over two tube heights would be dug out on the way: 12 portals
    (Halsnøytunnelen 25 m, Botnatunnelen 45 m). 46 more have 12–65 m of the 20 m DTM's mountain there and stay at OSM's end;
  - brings a portal that the ground rule of 2026-12-16 had moved further into the mountain back out towards the surveyed mouth, while the ground covers
    the crown (`OutToSurvey`): 1 119 portals, 13 m on average. The drawn portals so stand 13 m from the surveyed mouth instead of 26.
  - The survey's PORTAL_OFF_COVER measures the distance to the ground rule's own point, so it rises with the second rule: that is what it does.
  - A/B: `TubeTags.Mouths` / `-previewTubeMouthsOff`; the second rule alone `RoadNetwork.OutToSurvey` / `-previewOutToSurveyOff`.

### Tubes smooth inside (2026-12-24)
Owner: "With regards to tunnels, make sure the inside is smooth an tubelike and no other graphics elements intersect the walls and space inside."
- **One surface from wall to wall** (`RibbonMesh`, `Rally/Road` `InTube`): in a tube the shoulder ends just behind the wall and is asphalt; the gravel, the ragged edge that
  noise cuts and the skirt are for roads in the open. (The sand-coloured, wavy strips along both walls were the ribbon's own gravel shoulder, not terrain.) The tube's own floor lies 10 cm
  under the road's edge and is only what is under it.
- **Round** (`TunnelMesh.Inward`): every face has the surface's own normals, the arch's round it and the bend's along it (a mitre at each cross-section), and the colour goes softly
  from the light walls to the darker crown. Boxes stay boxes.
- **Exact cuts** (`TunnelMesh.Patch.Cut`, `TubeRooms.Depth`): tubes that part or meet are one open room, and each face is cut along the line where it enters the other room. Before, a face
  with one corner in its own rock was drawn whole and hung into the lane, and one with all corners in the other room's rock margin left a hole. `Cut` asks every 0.7 m and finds the line by halving;
  `TubeRooms.Near` keeps it to the pieces that need it (about 1 ms each), and `BuildSteps` spreads them over frames.
- **One wall between two tubes** (`TubeWalls`): from where the carriageways are `NoseGap` (0.9 m) apart one 40 cm wall stands half way between them, from its nose on, until each has its own full width.
  `RoadPolyline.Walls` holds the walls per sample for the mesh, the solids, the rooms and the ribbon.
  It begins before the two floors part (`FloorGap`, 1 m) and stands 30 cm clear of either lane (`Clear`): one floor lay over the other road's edge line (Vålerenga, 59.90133, 10.78442).
- **Flat from wall to wall** (`RoadConstants.TubeLift`): in a tube the road has no shoulder slope, drawn or under the wheels, from 5 m inside the portal on. With it a wide road behind a narrow one
  began with a 6–12 cm edge across the tube (Vålerenga, 59.90130, 10.78329). Between two roads that part the asphalt meets half way (`TubeWalls`, the negative walls).
- **Houses act on their own level only** (`TileWorld.OffTheGround`): `FootprintPush` and `ClearView` know houses in plan view, without height. For a car in a tube or up on a deck they are off: a house on the
  hill pushed the car in the tunnel under it to a stop and pulled its camera into the car (Vålerenga, 59.90122, 10.78373). The houses' wall colliders stay.
  Without a level (`ReferenceY` NaN) the rules hold, so the chase camera asks at the car's height (`CameraRig.Level`): where two tubes cross it was held under the other one's roof (Vålerenga, 59.90163, 10.78256).
- **Closed ends** (`Cap`): where a run ends and the tube does not go on as wide, or at a nose, the cross-section is closed but for the rooms that go on there. It replaces the rings of 2026-12-09 and
  2026-12-12 (2.5 m wide whatever stood behind them).
- **Widths:** a rock tube's registered profile is the tube, whatever width NVDB has for the road (`TubeShape.Hall` is for boxes); a stretch of one lane in a wide tube has the road on either side of it
  (`RoadGraph.FillIn`, Festningstunnelen). Where a tube goes on as a wider one, the narrower part opens out to it at 0.05 m per metre (`OpenOut`, `TunnelMesh.Joint`); before, the wider one closed in,
  with its lanes. A tube's road takes no NVDB width more than 7 m from it (`RoadWidths.TubeReach`), and beside another tube it is no wider than leaves room for the wall, but as wide as its own class and
  lanes ask for (`LeaveRoom`).
- **Floors** (`Tunnels.ShareFloors`, `KeepApart`): while the lanes of two parting tubes touch they have one floor, the more important road's; then the other climbs or dives at 3 %. Tubes that cross
  without a junction keep a roof and a road between them: the lower one (OSM `layer`, else as they lie) goes down as deep as 8 % from the portals reaches, and what is still missing
  the upper one rises, as far as that grade and the ground over it allow. A/B `Tunnels.LevelSplits`.
- **The terrain** is cut from 0.35 m under the road in a tube, not from 0.25 m over it (`TileWorld.UpdateTunnelHoles`): ground a hand's breadth over the road showed as grass on it.
- **Decks, piers, signs:** a bridge deck over a tube is no thicker than there is room over its roof, and piers and abutments end on it (`BridgeMesh.RoofUnder`); a tunnel sign whose post would stand
  in the next tube's room is left out (`SignPlacement`).
- **No shell deep in the rock:** the outside of a tube is built only near portals and where the rock over it is thinner than `TileWorld.ThinRock`.
- **One floor across a region's border** (`Roads.SharedTubes`, `Gameplay.NeighbourTubes`; 2026-12-25): a tube network is worked out by every road region it passes, each for the pieces it draws. From its own
  answer alone each got another floor: it knew other bridges, other roads over the tube and other NVDB lines. So a network (tubes joined, or within `Tunnels.ContextNear` = 30 m) that lies in more than one
  region is **shared** when all its regions are known, and these are worked out once, for all of them: the registered profile, mouth and name (`TubeTags.Apply` over NVDB's lines together, `RoadGraphData.TaggedFrom`: `TubeRuns` is empty once `RoadStubs` has pruned an answer), the roads, railways
  and paths over each tube, which are drawn open, and the portals the bridges hold (`StructureJoins`): **the region a portal lies in decides**, for the tube, the bridge's end and the road between.
  A region uses this and not its own word, also about itself: that is why neither side nor the loading order shows. New input to `Tunnels.NetworkProfiles` must go through `SharedTubes` or the context.
  Only roads near those tubes are looked at, and every loop yields after 4 ms (`Pause`); the log says "about shared tubes: … ms in … pieces, longest … ms".
  `ShareFloors` follows a neighbour's floor only while that goes on steadily (`FloorGoesOn`): between two others a tube took the 4 m from one to the other in one step.
  Limit: a network over more than 9 regions, or with a region whose answer failed, is not shared: each region is on its own there, as before.
  Surveys: `-previewTubeNets FILE` (regions "I J") builds each region as the game does and writes the heights, width and shape of every tube piece it draws and 40 m each way of every portal, inside and outside; the same
  height and shape must come from both sides of a border (`borders`), a mouth must meet its road, and `-previewTubeOrder SEED` shuffles the regions: nothing may change. A run that was stopped goes on where it was. `-previewTubeBorders FILE` compares chosen
  crossings. Test: `TubeBorderTests`.
- **Signs in tubes** (2026-12-27, `SignPlacement`, `SignMesh.OnWall`): a plate whose road is a tube hangs on the wall's face (`SignPost.Wall`), the shared one between two tubes too (`RoadConstants.WallBetween`, one
  formula with `TubeWalls`); where two tubes are one room there is no wall and no plate. Across the road from 2 m up (914 from 0.5 m), clear of the edge line or drawn smaller; 570.2 always flat, 1.1 m up, V and H
  side by side. 570.1 and 914 take their hand from the wall, not from the register's letter. No posts and no colliders. Distances to exits are quads from one strip of digits (`SignDesign.Letters`): a face each needed
  three sign pages in a long tunnel. Faces and fittings are lit as the tunnel's wall (vertex alpha `SignMesh.InTube`, `FittingInTube`). `TubeSpeedPlates`: a 362 / 366 in a tube names the game's limit there; the log lists what was registered.
  `Geo/Signs/TubeObjects` (table by `bake/gen_tube_objects.py`: NVDB 500, 801, 209 in a tube: tied to it by the register and within 25 m of its line, or within 12 m; one within 30 m of its sign in the same tube is that sign's) gives the register's stations, exits
  and hydrants as plates, so they find road and wall as signs do. `TubeEquipment` adds what the rules fix by length where nothing is registered (stations by `TubeStationTable`, repeated limits);
  `SignPlacement.Fittings`: one cabinet or kiosk per station, one door per exit, none under a sign flat on the wall, a hydrant 1.75 m clear of them (`SignPost.Cabinet/Kiosk/Door/Valve`, `SignMesh.Fitting`).
  Never made up: exits, hydrants, no overtaking, bays, kilometres.
- **Survey** `-previewInside [R]` (`Editor/PreviewInside.cs`, inside.txt): the camera stands in every tube every 20 m, both ways, sees 50 m and never past a portal, and each view is rendered as the
  tubes alone, tubes and roads, and everything. HOLE (a ray leaves the tubes' common room), WALL_IN (a tunnel face over a carriageway), ROAD_IN (a ribbon over its road), FOREIGN (anything else,
  by kind) must be 0; STEP is a wall or roof that jumps more than 8 cm in half a metre. The line's CAR part drives a car's box along both
  lane edges and the middle of every tube, every metre, with houses' and trees' colliders loaded round it: STOP (any collider in its way, or the house rule) must be 0; BUMP is a step in its ground, EDGE one in
  the drawn asphalt. `-previewInsideAt FILE` takes the same pictures again. Tests: `TubeInsideTests`.

### Tunnels (2026-11-20)
`Roads/Tunnels.cs`, `Roads/TunnelMesh.cs`, `Resources/Tunnel/Tunnel.shader`; car / camera side in `TileWorld` and `CameraRig`.
- **Which ways:** `tunnel=yes` (any value but `no`, `culvert`, `building_passage`, `avalanche_protector`) is a tube end to
  end; `avalanche_protector` (rasoverbygg) is an open road with a gallery roof; `building_passage` stays an open road (the
  house over it is already left out by the road clearance rule); tunnels are no longer `Barred` (stages may use them,
  `RoadWalk.Score` × 0.15).
- **Profile:** a tube is the straight line between its two portals, under the sea (DTM 0) at least 40 m down or as deep
  as an 8 % descent from both portals reaches.
- **Underpasses** (2026-12-14, Nygård on the E18 at Gjerstad, owner: "the tunnel ... is laid too high and blocks the crossing road"): a road crossing
  over a tube without a shared node at its ends (`Bridges.UnderPasses` on the tube's line) keeps the tube's crown `Tunnels.UnderpassRoof` (0.6 m)
  under that road's ground there, reached at 8 % from it, portals included (the DTM bridges an underpass, so the ground at its portals is the
  embankment); the approaches come down to the portals in the network fit. A crossing road that only another region's answer holds counts too (`SharedTubes.Over`).
- **NVDB wins** (2026-12-14, `Tunnels.NetworkProfiles` + `NvdbTubes`, audit tasks/plan_20261214_tunnels_audit.md): with NVDB 67 Tunnelløp
  heights in the bundle (`RoadGraphData.TubeRuns`, `TubePortals` from NVDB 69; put together across regions in `SharedTubes`), each tube sample
  takes the run's height within 8 m / 30° (stacked tubes: the run nearest the previous sample's height); the rest of the floor is shifted by
  the interpolated difference; a vertex inside a run (> 15 m from a free run end, > 30 m from an NVDB 69 portal) is never a portal. Tube
  networks of only service / track ways ≥ 60 m with no NVDB run are left out (`Tunnels.DroppedTubes`: mines, private systems). Railways and
  paths over a tube count as crossings for `UnderpassRoof`. Boxes and portals (F3–F5): see "Tunnels as Statens vegvesen has them". Not done: the
  12 % sanity rule (F6). In the bundle of 2026-12-22, 1 531 of the 1 563 runs have heights, but `RoadStubs.Prune` still drops the runs, so the floors
  follow them only in regions where nothing is pruned.
- **Solids and duplicates** (2026-12-14): `Bridges.MarkSpans` moves piers off roads / rails / paths under the span (`PierOn`, `PierShift`,
  `PierEndGap`); `PowerLines.OffRoads` slides poles off road flat bands, `SharedPole` 3 m merges two lines' poles; `LightPlacement.SameMast`
  3 m, `SignPlacement.SamePost` 1 m (+ same plate once), `SignalPlacement.SamePole` 1.5 m / `SynthClear` 5 m, one head per kind and facing on a pole, a stack of points with more than `MaxPoleHeads` 4 vehicle heads at one spot is NVDB's placeholder and the plant gets one pole per arm (2026-12-16, Smestad; `-previewSignals`); at a junction (3+ incoming streets, `SignalPlacement.Approaches`) one vehicle pole per incoming street on its right at the stop line, a median one on a wide one-way approach, pedestrian poles by the stop lines, none on exit-only arms (`PerApproach`, `OnApproach` 15 m); NVDB's far-side pole across the junction facing an approach is kept, at most one, never made up (`FarSide`, `FarApart` 8 m; owner 2026-12-17); two vehicle poles < 8 m apart beside the same road, same side, same facing are one (`MergeSameApproach`, 2026-12-18); `RoadNetwork.DuplicateWays`
  draws a road mapped twice once.
- **One tube from several ways** (2026-12-09, `Tunnels.NetworkProfiles`): owner, at Buøy in Stavanger (seed 11f8d5f90a4b06d0):
  "the roads crossing are not at the same level". Hundvågtunnelen is mapped as a dozen tube ways (OSM 1176299262, 192602765,
  192602746, 1176299263, 163128936, 759462448, 788046731, 903276578 …) that meet each other under Buøy; each was graded alone,
  its two ends taken as portals on the ground, so the tube came up at every joint and its ribbon lay on the town, crossing Buøy
  ring (32728404 / 60147126, 0.04–0.4 m apart) and the streets over it without a shared node (a car on Buøy ring was given
  the tunnel floor; further north the tube ran 14–21 m *over* the streets). Now the tube ways of a region (plus `tubeContext`)
  are one graph: its vertices are the ways' ends and the nodes two tube ways share; a vertex is a **portal** where a way that is
  no tube meets it (or a dead end), at the ground as before, every other vertex a **joint** (no portal face, collar or terrain hole:
  `NetPiece.JointStart/JointEnd`, `RoadSample.Portal`). Joint heights: a Laplace solve (edge weights 1 / length),
  so a chain of ways is the straight line between its real portals and an underground junction the weighted mean of its
  lines. Then the floor goes down where that line is too high, as deep as an 8 % descent from the portals reaches
  (multi-source Dijkstra over the tube graph): under the sea to −40 m as before, and under land to `Tunnels.TubeCover` (5 m) of
  ground over the crown, so a street over a tube is never cut into it. Galleries: an end where only galleries meet is no
  portal either. A/B: `Tunnels.NetworkTubes` (`PreviewShots -previewOldTubes`). Measured at Buøy: Buøy ring 11.0 m over a
  tube at 11.0–11.4 m → tube at −31 m. Tests: `TunnelTests.TunnelSplitIntoWays_…`, `UndergroundJunction_…`, `Profile_…`. Ways are graded major first, longer first within a
  class, tubes last, so a portal takes the height of the road outside it (graded on its own bed). Since 2026-11-27 the
  region's network fit keeps the tube's profile fixed and the road meets it at the portal (see "Road network per region"). The DTM at a portal node runs up the rock face: a tube's own portal
  height is read from the ground 10–30 m outside it (unless that falls away: a gorge, a fjord), a road's ends from the
  ground 10–30 m inside (`EndGround`), and a way under 60 m that ends at a portal takes its other end's ground.
- **Crossing survey** (`PreviewShots -previewCrossings [R]`, `Editor/PreviewCrossings.cs`): every place within R m (1200) of the
  car where two pieces of the region networks cross in plan, as junction (a shared node: must meet within 1 cm), overpass (a
  deck or a tube: must keep the headroom), layer-only or no-node (a mapping gap), with both heights, the step and the car's ground
  on each, in `crossings.txt`.
- Known limits: near a real portal a tube cannot get deeper than 8 % from it: Hundvågtunnelen's ramps 192602763 / 903276579
  pass 1.8–2.1 m under Bangarvågsgata (629950193) ~30 m from their portal, and a car on that street there is given the tube's
  floor. (Two tubes crossing without a shared node: `Tunnels.KeepApart` since 2026-12-24.)
- **Carve:** tube segments are `CarveSegment.TunnelOnly` (out to the wall's outside, reach + 10 m): like a deck they win
  cells by "nearest wins" and leave them natural, so the mountain stays and the approach's cutting ends at the portal. A
  layer segment (deck or tunnel) only takes a cell from a ground road within `RoadConstants.PassOver` (2.5 m) of its height
  (CarveJob, Carve.compute with two more scratch textures; layer segments are carved last): a road under an overpass or
  over a tunnel is carved as usual.
- **Car and camera:** `TileWorld.TunnelAt` (`ILayeredGround`): inside a tube's plan out to its walls' outside, with the
  asker below the crown + 1 m (`ReferenceY`; NaN = inside, so a car placed or reset in a tunnel lands on its floor) and
  not past a portal (the bisector with the road outside), `HeightAt` is the tunnel floor (ribbon, then the terrace height
  out to the wall), `SurfaceAt` the road's, `WaterAt` dry; above the roof the mountain. The walls and portal faces are a
  `MeshCollider` on layer Buildings. The chase camera is pulled back into the tube when it leaves its plan and kept 0.5 m
  off the walls and under the arch (`CameraRig.KeepInTunnel`).
- **Drawn:** `TunnelMesh` per tile (segment by its middle's tile): floor under the ribbon, walls 4.2 m, an elliptic arch
  (crown 7.5 m on a two-lane road), the shell's outside, a lamp every 24 m, at each portal a 2.5 m collar and a concrete
  face; galleries a roof on a mountain-side wall and valley-side pillars. `Rally/Tunnel` lights faces by how far inside
  they are (vertex alpha, `Tunnels.InsideWeight`: 0 at a portal, 0.9 from 40 m in) with the lamp light instead of the sun
  (which reached the inside beyond the 200 m shadow distance); the ribbon does the same through its UV1.y.
- **Daylight inside** (2026-12-09, owner: "no sunlight inside them, only natural light"): the fade counts along the tube network
  from the nearest real portal (`Tunnels.NetworkProfiles` → `depth`, a Dijkstra from the portals; `NetPiece.Depth`,
  `RoadSample.Depth`, `RoadHit.Depth`), not from each OSM way's ends, which lit every joint like a portal (Hagantunnelen, Rv 4
  Nittedal: four tube ways and a ramp, a sunlit ring with sky-blue walls at each joint 300 m in). One sun factor,
  `RoadConstants.TunnelDaylight(depth)`: 1 at a portal and outside (NaN too), 0 from `TunnelDaylightReach` (40 m) in;
  `Tunnels.InsideWeight` = 0.9 × (1 − it); `TunnelSpot.Daylight` gives it for any point (TileWorld.TunnelAt). The car (URP Lit
  materials) gets it through `Gameplay/TunnelShade`: per car renderer the ambient probe is the lamps' warm light mixed with the
  sky's by the daylight at the car (`LightProbeUsage.CustomProvided`) and the sky reflection is scaled by it; the sun on the car
  is kept off by the tube's shadow. Outside nothing changes. Tests: `TunnelTests.InsideWeight_TubeSplitIntoWays_…`,
  `TunnelDaylight_OneOutside_ZeroDeepInside_NaNSafe`.
- **Houses** (2026-12-09, owner: "houses dont go into the tunnel hole", Hagaåstunnelen 60.3919, 5.7690: a house on the rock cut
  over the portal): `Buildings.InTunnel` drops a house whose footprint comes within a tube's walls + 1 m where the rock over the
  crown at its lowest corner is thinner than `TileWorld.ThinRock` (1 m + 2 × the wall height, the rule that opens the terrain
  for the tube), or into a portal's mouth (the face's width, `Buildings.PortalMouthM` = 15 m out along the approach). The 8 m
  road clearance no longer drops a house over a tube deep in the rock (only a ground road or a deck within 8 m does). Test:
  `TunnelTests.Houses_NotOverAShallowTubeNorInAPortalMouth_KeptOverADeepTube`.
- **No water inside** (2026-12-24, owner: "fix the tunnels in oslo , some are flooded w water"): the sea is one plane at 0.45 m under the camera, lakes are flat
  polygons, so a tube that dives under that level had it standing across the road (2.5 km of Operatunnelen and Bjørvikatunnelen; the car was dry, `TileWorld.WaterAt`).
  With the terrain holes `World/DryTubes` joins the 5 m pieces within 500 m that a water level can cut (the sea's first, then natural ground between floor and roof)
  to straight runs and sends the 56 nearest (1 m into the rock) as `_DryTubeA/_DryTubeB`; `Water.shader DryTubeClip` discards water inside them (only pixels in their bounding box run the
  loop). Survey: `-previewTunnels`, `wettubes.txt` ("not cleared" must be 0 m).
  Open roads too since 2027-01-01 (`DryTubes.Cuttings`): pieces under `LowRoad` (1 m over the sea's plane; `RoadGraph.LowSegmentsNear`) in dry ground get boxes as wide as the dry ground is, 24 m to a side, neighbours of one width in one. Sea is terrain
  between -0.6 and 0.45 m that goes on for 14 m; lower or narrower is a trough that the terrain model has itself. The car is dry there too (`TileWorld.WaterAt`, `DryCuttings`).
- **Terrain holes:** the clipmap is one height per point, so it runs down across a portal. `TileWorld.UpdateTunnelHoles`
  sends up to 48 tube pieces near the camera (where the rock over them is less than a cell's height above the crown, plus
  8 m out of each portal over the road) as `_TunnelA/_TunnelB`; `TerrainClipmap.shader TunnelClip` discards terrain pixels
  inside a piece between 0.25 m over its floor and 1 m over its crown in every pass (so light gets in at the mouth too).
  While the camera is outside every tube (`TileWorld.CameraInTube`, global `_TunnelCamInside`) only the mouths are cut (pieces
  within `PortalHoleIn` = 12 m of a portal, plus the approach), and the tube material (`_GroundClip`) hides every part of a
  tube above the natural ground, which `TunnelMesh` stores per vertex in UV0.x (galleries are a second submesh, never hidden).
  A shallow town tunnel or an underpass so stays under the surface instead of lying on it like a building (2026-12-06,
  Lillehammer: Mosoddentunnelen, Sorgendalstunnelen). Portal faces and galleries are lit as outside
  faces (vertex alpha 0); before 2026-12-06 they had alpha 1, which Rally/Tunnel draws as a glowing lamp. The shell's outside
  takes the inside weight (2026-12-09): where a tube narrows (a width change starts a new run) the narrower tube's outside faces
  the wider tube's inside. **Width steps** (2026-12-09): where a tube way's width changes the ribbon starts a new run with a
  narrower tube, and the ring between the two cross-sections was open; from the wider tube one looked out through it at the
  sky and the town, 100 m and 400 m into Hagantunnelen (the "sun in the tunnel" at noon, a dark-blue ring at dusk). A run end
  inside a way (not a portal, not a way end) now gets a lamp-lit cap `TunnelMesh.CapWidth` (2.5 m) out from its inside, facing
  the neighbouring run (hidden behind the neighbour's walls when that is as wide). Test:
  `TunnelTests.TubeNarrowsInsideAWay_TheStepBetweenTheCrossSectionsIsClosed`.
- **Wing walls** (2026-12-27, Tåsentunnelen's western mouth: sky and water through the ground beside the portal). Most of the country is drawn on the 8 m grid alone, where the terrain climbs from the road's
  cutting to the rock over up to a cell in front of the portal. It is cut out over the road, 10.5 m out, and through the cut's open sides one looked under the ground. `World/PortalWings` closes each side
  within 400 m of the camera with a concrete wall, as high as the drawn ground behind it (the higher of the 2 and 4 m rings) and only where the cut goes through ground: none on flat ground, none in another
  road's lane. The cut follows the road's own slope, and where a road runs up beside the mouth it ends at that road's edge (`PortalWings.MouthAt`: the cut's middle moves), so nothing is cut away under a road.
  Walls stand 0.15 m off the road's shoulder, go round the cut's outer end, and are left out where they would stand on a road or a path (`TileWorld.OnRoad`: in its width and shoulder, less than 4.5 m over it). Under
  the road's own surface the ground is cut from 0.6 m below it (`Mouth.UnderRoad`): its last centimetres showed as a green line across the lane.
- **Tubes whole and empty for who looks in** (2026-12-27; owner: "tunnels smooth and empty"). From outside only the first 12 m of a tube were cut free of terrain, and inside every 5 m piece took one of the 48 holes, so
  in a twin tunnel the ground stood across the tube 120 m ahead. Now the pieces are joined to straight runs (`DryTubes.Join`), and a camera on the road before a portal, lower than its face and within 250 m
  (`TileWorld.LooksIn`), has the tube as from inside. A foot or cycle path, car park or square over a tube whose roof stands out of the ground is not drawn on that stretch (`RibbonMesh.TubesInTheOpen`): it hung under the ceiling.
  Survey `-previewMouths [N]` (`mouths.txt`: open, left, beside, under, walls, touch; pictures of N mouths). Tests: `TunnelTests.ThePortalsCutIsClosedByWallsWhereItGoesThroughGround`, `TheCutEndsAtARoadBesideTheMouth`.
- **Split mouths and open mouths** (2026-12-12, owner: "Tunnel opening at lat 63.42808, lon 10.36625 is blocked, badly rendered";
  Steinbergtunnelen, Fv 706 at Ila, Trondheim). The two-way tube (OSM 23329938) splits 20–25 m inside into one-way tubes
  (617711518 out, 617711516 in) whose portals are 8 m apart; each tube is ~10 m wide, so they overlap to the portals. Every run
  drew its tube whole, so each tube's inner wall, arch and portal face stood in the other's lane, drawn and solid (the car was
  placed "inside a solid" and stopped at the split). `TunnelMesh.TubeRooms` indexes the tile's tube pieces (and each portal's
  mouth, `TunnelMesh.MouthOut` = 8 m out over its approach, as far as `PortalHoleOut` cuts the terrain: the out-tube runs 5 m past
  the in-tube's portal and its wall stood on the in-road); a face of a tube (inside wall or arch, shell outside, portal face) whose corners are all inside another run's
  room is not drawn, and a wall's or a face side's solid box inside one is not built: the overlap is one open room. Floor strips
  are kept. A/B: `TunnelMesh.SplitRooms`. The survey found such split mouths at many urban tunnels (Oslo: Bjørnegård-,
  Sandviksås-, Strandvei-, Sjølyst-, Grønli-, Operatunnelen, Teleplanlokket, Lysakerlokket). Second cause at the same mouth: the
  coarse DTM there is at road level and rises only 2 m in the first 20 m, so the crown stood 4–6 m over the ground; the terrain
  is cut open over the mouth (`PortalHoleIn`) while `_GroundClip` hid every part of the tube above the ground — an open trench
  with two slabs of portal face below the ground line. Now the mouth (tube pieces with an end within `TunnelMesh.MouthOpen` =
  12 m of a portal along the tubes, the collars and the faces) is never hidden (UV0.x = `NeverHidden`): a concrete
  cut-and-cover portal; deeper in, a tube above the ground stays hidden as before. Third: where the wider two-way tube ends at
  the joint and the narrower one-way tubes begin, the step between the cross-sections was open (a sky-blue slit along the crown):
  a run's end at a joint now gets a ring `CapWidth` in from its inside, minus what the tubes going on cover (probed just past the
  joint; a tube going on as wide hides it all). Fourth: NVDB's keep-right sign (404.1 + 906V, side M) on the nose between the
  carriageways was set off the nearest one by its flat band and landed in the other lane; a post that the setback puts inside
  another road's flat band (at about its height) is not built (`SignPlacement.OnOtherRoad`, 0.25 m). Tests:
  `TunnelSplitMouthTests.Steinberg_SplitMouth_BothLanesOpen_NoWallOrFaceAcrossThem`, `…_MedianSignOnTheNose_NotBuiltInTheOtherLane` (fixture `Fixtures/Portals/steinberg_ways.json`,
  DTM cells 32_859 / 33_859), `TunnelTests.TunnelMesh_TubeLampsPortalsAndSolidWalls_…` (mouth vertices never hidden,
  `MouthOpen` = `PortalHoleIn`).
- **Querying a tunnel** (the road arrow and the finish gate use it, as should anything drawn on the road): `world.TunnelAt(xz, out spot)` (or
  `(ground as ILayeredGround).TunnelAt`) with `ReferenceY` NaN (or the asker's height) gives `Floor` (the drivable surface),
  `Roof` (the arch's inside at that lateral offset), `Crown`, `Centre`/`Tangent` (world xz), `Lateral` and `Half` (wall face).
  Anything placed with `HeightAt` and NaN in a tube's plan sits on its floor (the stage line's `Y`); `RoadSample.Tunnel` /
  `RoadHit.Tunnel` / `RoadLink.Tunnel` and `RoadLayer.Tunnel` mark tunnel roads. Keep markers under `Roof` − their height.
- `PreviewShots -previewPoses "NAME|LAT,LON,UP|LAT,LON,UP;…"` (camera poses over the game's ground; logs the ground along
  the sight line, T = in a tunnel) and `-previewCarAt "NAME|LAT,LON,YAWDEG"` (car reset there, chase shot).
- **Smooth portals** (2026-12-10, owner at Vallaviktunnelen's Granvin portal, 60.533 N 6.735 E, Rv 13: "a huge jump in the
  road, make sure roads are smooth and continuous also when entering tunnels"; check-road-surface-norms). The tube (OSM
  23706553, its last 277 m) ends at a portal held at 55.97 m (the DTM's hillside 10–30 m out); the 20 m way out of it (23266676)
  fell to 48.21 m at the split into two carriageways (39 %, a 46 % grade change at the portal), the car read the tube's floor
  3 m over the road for 7 m past the mouth, and at 32 km/h it flew 0.6 s out of the portal (the browser's `jump:` log) or stalled
  on the ramp going in. A portal survey (Lærdal, Gudvanga, Flenja, Bakka, Hagan, Gullhammar) found a kink at every portal: either
  the road against the tube at the portal (13–29 %) or a V just inside it (8 % down and 8 % up, 16 % at 15–45 m in). Three
  causes, three fixes:
  - *No grade tie across way joints*: each piece was its own sequence in `NetworkFit`, so where one way ends and the next begins
    (a portal, a bridge end, a road split where its limit changes) the grades were free. `RoadNetwork.ThroughJoints`: where two
    pieces end at one node on one height and run on through it (outward directions within `RoadGraph.ChainMaxTurnDeg` = 60° of
    opposite) one more second difference joins them, with the gentler class's λ; a side road turning off is left as it was.
  - *Cover dips at portals*: the cover rule (5 m of rock over the crown) cannot hold at a portal's thin rock, so the floor dove
    at 8 % and came back. `Tunnels.VerticalCurves`: 50 lazy Jacobi sweeps (weights 1 / length) along the tube graph with the
    portals held, ≈ a Gaussian of σ 25 m on the kinks only (lines and harmonic joints stay): an 8 % corner becomes an R ≈ 800 m
    vertical curve, a dive's sag rises up to 0.8 m over the 8 % cone.
  - *A wide road's end cap*: `RoadGraph.Nearest` ranks segments by the distance past their flat band, so for 2 m past the end of
    the 9 m wide way the car read its end height over the 5.6 m wide carriageway going on (17 cm over the drawn surface).
    Past a way's end (`RoadSample.WayEnd`, `Seg.EndA/EndB`; not a tile cut, not a closed way) a segment gets no flat-band head start.
  After, at Granvin: no step (second difference ≤ 1.1 cm per 0.5 m), at most 2.2 % grade change per 5 m through the portal (was
  46.5 %), the road 55.97 → 55.23 m over the 20 m to the split, the car at 60 km/h both ways never off the ground; the same
  survey after (worst grade change per 5 m within 100 m of the portal, before → after): Lærdalstunnelen 16.0 → 1.1 / 1.0 %,
  Gudvangatunnelen 17.7 → 1.5 and 13.8 → 0.5 %, Bakkatunnelen 16.0 → 0.9 and 30.2 → 4.2 %, Hagantunnelen 29.2 → 1.7,
  12.8 → 1.3 and 16.0 → 0.9 %, Gullhammartunnelen 17.3 → 1.1 and 22.0 → 4.9 % (`Tests/EditMode/World` probe over
  ~/rally-bake, not kept). Tests: `TunnelPortalTests` (fixture `Tests/EditMode/World/Fixtures/Portals`: the bundle's ways
  within 1.5 km and its terrain cells 5_822 / 6_822). Known limit: the portal's height still comes from the coarse DTM over
  the mouth, so the road out of Vallaviktunnelen now descends at about 10 % from 40 m out to Granvin (the real portal is
  likely lower); a steep side road 70 m from Flenjatunnelen's portal keeps its 6.8 % kink (a junction, not the portal).
- Known limits: the profile is straight (real tunnels have a crest); the sea depth is assumed (the DTM has no
  bathymetry); signs and animals may stand in tunnels; a lake over a tunnel is not checked.

### Ways meeting at a node (2026-11-20)
- The grade's running mean no longer shrinks at a way's end (`ProfileGrader.SmoothRoadHeights` `pinEnds`: odd
  reflection about the end): an end stays at its (fitted) ground. The shrinking window had pulled ends 10 m above and
  below the ground on steep hillsides: a 20 m step where two ways met end to end at Sauda.
- Superseded 2026-11-27: ways meeting at a node share one height variable in the region's network fit (see "Road network
  per region, fitted heights"); the per-tile easing (`EaseOntoNodes`, `FollowAtNodes`, `Rebuild`) is gone.

### Streets closed to cars: a barrier, not a cut (2026-12-11)
- The game draws only the drivable OSM classes (`OverpassQuery.RoadClasses`): a street that goes on as a pedestrian piece,
  a construction site or a bus gate just stopped, its ribbon ending in the verge ("the road is cut", Universitetsgata at
  Pilestredet, Oslo, 59.91717, 10.73920: w884806335 and w221069101, both `highway=residential`, end 21 m apart; between them
  w1058275682 `highway=construction` + `construction=pedestrian`, the footway crossing w128896852 under construction, and
  Pilestredet itself `highway=construction`, Ring 1, `opening_date=2027-07-01`; no tram there — the nearest rails are in
  Kristian Augusts gate, ~90 m away).
- `Roads/RoadEnds.Find` (per tile, from the tile's road answer): a way end that no other way shares, where another such end
  lies straight ahead 1–40 m away and points back (both within 35°), is a street closed to cars. Not judged: service roads
  and tracks, bridges, tunnels, and ends on another road's flat band (a side road ending on a road without a shared node).
  A cul-de-sac with nothing facing it is left as it was.
- Each closed end gets a road barrier (`SignPlacement.ClosedEndBarrier`, drawn with the signs): a bar with N300 930
  Sperremarkering (`SignCatalog.Barrier`: red and white fields of equal width — Håndbok 050 del 2, 2014, p. 91, white
  allowed instead of fluorescent yellow-green where the barrier is unlikely to be hit), as wide as the drawn carriageway
  (3–7 m, to 0.5 m), 0.5 m inside the end, top at 1 m (`SignMesh.BarrierBottom`), on two posts, both faces painted.
  Collision capsules stand under the bar every 0.9 m, so the car stops at it. NVDB 930 plates still get no design.
- Known limits: a street that ends at a pedestrian zone with no drivable piece on the far side gets no barrier; a tile
  without NVDB signs places no barriers. Tests `Tests/EditMode/World/RoadEndTests.cs`.
- Since pedestrian streets are drawn (next section), a street that goes on as a pedestrian way is not a closed end: at
  Universitetsgata the south piece continues 4 m as Tullinpassasjen (w1058191592, `highway=pedestrian`) and the barrier stands
  at that stub's end; the gap over the construction site stays closed (`RoadTypeTests.UniversitetsgataGoesOnAsThePedestrianStub…`).

### More road types: pedestrian and bus streets, car parks, tram rails (2026-12-11, `tasks/road_types_20261211.md`)
- Data: the road query (`OverpassQuery.BuildRoads`, `RoadsVersion` 3, cache key `osmroads3:`) also asks for `pedestrian` and
  `busway` ways, `railway=tram` ways and `amenity=parking` / `highway=pedestrian` areas (ways and multipolygons). The bundle
  keeps them in a layer of their own, `roadx` (group `roads`, `bake/bake_osm.py`), read only where the manifest lists it, so
  an older build never sees them and an older bundle still answers. `OverpassSource.Parse` sorts the answer into
  `RoadGraphData.Ways` (streets), `.Rails` (tram tracks) and `.Areas` (`RoadArea`: car parks and squares; skipped:
  `parking=underground|multi-storey|rooftop`, buildings, `location=underground`, `layer≠0`).
- Pedestrian streets and busways are ordinary ways in the road pipeline (`ProfileGrader.RoadKinds`): graded, carved, joined
  with the existing junction pieces and unions, so a pedestrian street meets its streets with no gap, step or verge.
  Widths: pedestrian 6.5 m, busway two 3.25 m lanes, OSM `width` wins. A pedestrian street ranks under every street
  (`RoadGraph.ClassOf` 5), gets no give-way line, and is drawn plain: no lines, wheel tracks, oil line or patches
  (`RoadMarkings.PlainBit` 16 over the marking code); `surface=sett|paving_stones|cobblestone…` on any street adds
  `RoadMarkings.SettsBit` 32 (Rally/Road: a 0.20 × 0.10 m running-bond paver pattern in world XZ, joints fading with distance).
- Never a stage: `RoadGraph.IsBarred` bars pedestrian streets, busways and `motor_vehicle|motorcar|vehicle = no|private`
  (bus and taxi streets); all can be driven in free drive.
- Car parks and pedestrian squares (`Roads/RibbonMesh.Areas.cs`): written by the tile holding the area's middle, with its
  ribbon, as one more junction polygon: the outline less the carriageways crossing it (Clipper2), triangulated with its holes,
  edges and inside split to 3 m. Heights: on a carriageway edge the road's own drawn surface (the `TileWorld.HeightAt` ribbon
  formula), blending over 20 m to the natural ground smoothed over ±12 m; one layer over the runs it touches (it covers their
  gravel shoulders), under their junction pieces; plain asphalt (gravel when its surface is unpaved), a 0.75 m shoulder and a
  skirt outward. It is a `JunctionPatch`: the car's ground there, and its outline plus lines every 4 m across it are kerb
  lines, so the carve flattens the terrain under it and no tree stands on it. Left out: areas over 300 m across, or reaching
  past the tile's runs (60 m past the tile less half the blend). Log line `overlay: … areas: N car parks and squares drawn`.
- **Round and seen far off** (2026-12-27, `Roads/RailCurve.cs`, `Rally/Rail`): first the bundle's rounding (0.44 m north, 0.22 m east) is taken out with a fitted curve (`Fair`), then every corner is an arc. In Oslo, Bergen and
  Trondheim the drawn line lies 0.06 to 0.08 m from OSM's precise one on average, 0.44 m at most; ways that meet are one curve, a switch's branch grows out of its track. Trams' beds
  and the timetable's trains follow the same curve. The rails are strips of mitred cross sections with shared vertices, 24 bytes each: many in a bend, few on a straight. They have a shader of their own, because `Rally/Road`
  draws the ribbon at `Offset -1, -1`: something h m over it is hidden from about h x (focal length in pixels) on, 34 m for rails 3 cm high on a phone. `Rally/Rail` draws at `Offset -2, -2` and keeps a rail about a pixel
  wide, fainter by as much, so it neither ends nor flickers; sleepers fade at 60 to 110 m.
- Tram rails (`Roads/RailMesh.cs`): where a tram way runs on a drawn street, junction piece or area, two grooved rails
  (gauge 1.435 m: dark groove 4 cm, steel head 7 cm) 3 cm over the car's ground there (graded, never the streamed fine
  terrain), one vertex-coloured mesh per tile under the ribbon object (shown, hidden and dropped with it).
- Tracks never block a car (owner 2026-12-17, Solli plass, Oslo): the road wins wherever a track meets a car's surface. Rails lie
  flush (3 cm) on any paved polygon too (a junction piece, car park or square; before, a tram turning through a junction's corner
  stood 16 cm high on sleepers there); no railway or tram bed is drawn over this build's junction pieces or car parks
  (`RibbonMesh.DrivableUnder`); a busway keeps its own width instead of the NVDB width of the street it runs in (Henrik Ibsens gate:
  18 m of tram and bus lanes had covered both carriageways, closed to cars in learner mode and graded up to 0.5 m higher); where a bus /
  tram or pedestrian street still overlaps a car road, the car road answers on its carriageway (`TileWorld.GroundRoad`) and shoulder
  (`CarMayDrive`); a polygon open to cars wins over one closed to them (`RoadGraph.TopPatchAt`), and past a bridge deck's carriageway a
  ground road's carriageway at the deck's height wins over the slab top. Survey `-previewTrams [R]` (also in `-previewAll`, `Editor/PreviewTrams.cs`): closed / learner / raised / collider
  places on a car's surface along every track = 0; `-previewTramAt LAT,LON` adds a character map, `-previewTramCross` drives the car
  across, `-previewTramsOff` restores the old rules for a before/after. Tests: `TramStreetTests`.
- Phase 2 (same day): race tracks (`highway=raceway`, 12 m, one way, barred) are roads; cycle and foot paths (`cycleway`;
  `footway` / `path` designated for walkers or cyclists, not sidewalks or crossings; `RoadGraphData.Paths`) and railway beds
  (`rail`, `narrow_gauge`, `light_rail`, trams off their streets; no bridges, tunnels, yards, sidings or spurs) are strips
  written by the same area code (`RibbonMesh.LinePoly`, `LineAreasOf`): centre lines buffered (cycleway 3 m, footway 2.5 m,
  standard-gauge bed 3.4 m, narrow 2.8 m, tram 2.4 m), merged, less the carriageways (a tram bed less the street widened by
  1.5 m), clipped exactly to 512 m squares of the tile (edges on a square's side are cuts, not kerbs: no shoulder, no kerb
  line; both sides have the same heights). A path meets a road at its carriageway edge with one surface (a lowered kerb), is
  asphalt unless tagged otherwise and has no junction pieces; a bed is gravel. Level crossings: the bed stops at the
  carriageway, the road goes on whole and `RailMesh` lays the rails flush (3 cm) across it; on the bed the rails stand 16 cm
  up on sleepers every 0.6 m where the tile has at most 4 km of track (`RailMesh.SleeperMaxMetres`; a station or yard gets bed and
  rails only: Oslo S's 32 km of track as sleepers had been a million vertices).
  Link switches `&noareas` / `&nopaths` leave out the car parks and squares / the paths and railway beds (cost A/B).
- Cost guard (2026-12-11, measured in Oslo centre): a tile with more than 12 km of paths and railway lines in it (a city centre:
  Oslo's tiles carry 20–60 km) draws none of them (`RibbonMesh.MaxLineMetresPerTile`; the log says "too many: left out"); tram
  rails in its streets stay. A tile that owns more than 40 car parks and squares (`RibbonMesh.AreaBudgetPerTile`; Oslo's centre
  tiles own ~60–250) keeps every one that touches a drawn street (its own service aisle does not count), then the largest of the rest up to 40, and none under 150 m²
  (`AreaMinM2`; the log says "over the dense-tile budget"); villages and the countryside keep all of theirs (Lillehammer's four centre tiles, 46–112 each, are budgeted too). Strips are one polygon per line with no inside points and no Delaunay pass, the carriageway cut is one
  Clipper Difference (no Union), one height grid per build, area outlines split to 5 m and insides to 10 m. Oslo centre, dev build,
  old bundle vs new (final build with the car-park budget, 2026-12-11 night, A B B A B A): wasm heap 3.07–3.11 GB vs
  3.16–3.27 GB (median 3.20), a tile's roads drawn in 0.70–0.75 s vs 1.01–1.09 s (median). Not done: bridges and tunnels of paths and railways (gaps), crossing signs.
- `RoadGraph.JunctionSurfaceAt` now answers the highest polygon at a point (it was the first): where a car park lies over a
  junction piece's shoulder ring the car drives on the drawn car park.
- Memory (2026-12-12): `JunctionPatch` is indexed (`TriP` / `TriY` per corner, `Tri` three corners per triangle): three
  `double2` + heights per triangle had cost ~60 bytes a triangle, and Oslo centre's tiles hold 1.7 M (old bundle) / 1.9 M (new)
  ground-patch triangles (108 → 47 MB with the new bundle). The bundle's road layers are read straight into `RoadGraphData`
  (`BundleSource.RoadObjects` → `OverpassSource.ParseRoads`, same result as `Parse` of the element dictionaries; the element
  dictionaries are still built for `FetchRoadsJson` and the feature answers). The ribbon's flat normals are set through native
  mesh data, not `mesh.normals`. Measured: see `tasks/road_types_20261211.md` "Heap round".
- Tests `Tests/EditMode/World/RoadTypeTests.cs`: classification, barred links, pedestrian–street join, car park–access road
  join on a hillside, square at a pedestrian street's end, tram rails on a street (each join: the top surface every 0.1 m has
  no hole, no step over 1 cm, and the car's ground is that surface within 2 cm).

### Road look: snow poles, snowbanks, worn and wet asphalt (2026-12-12, `tasks/plan_20261212_roadlook.md`)
- **Snow poles (brøytestikker)**, `Roads/RoadsideWinter.Poles`, by Statens vegvesen håndbok R610 (2014) §5.3 "Brøytestikk": in pairs
  (both sides) at the gravel shoulder's outer edge (0.1 m ± 0.1 beyond the flat band: "along the road edge, so close in that one can
  normally drive out to the poles"), up to ~50 m apart on straights and ~25 m in curves of radius under 300 m (> 50/300 rad of turn
  over ± 25 m) — a 25 m lattice on the way's S from a per-way phase, every other one kept on lowland straights, all in bends and in
  the mountains (game choice; R610 leaves high mountain roads to their own instruction; the owner's ~40 m lies between); a white
  reflective band 10 cm high from 1 m up; plastic, 25 mm (drawn 3 cm square); 2.0 m tall, up to 3.5 m from 250 m under the tree
  line ("height suited to the local snow"). On every public road from trunk to unclassified above 40 km/h (by OSM `maxspeed`, else
  NVDB's zone, else the class default — so small rural roads without a tag get them) and on residential roads from 60 km/h; never
  motorways, service roads, tracks or roundabout rings; none on bridges, in tunnels or galleries, where the road lies on another
  one, within 6 m (along the way) of a node another way shares, on another road's flat band or a junction's drawn surface
  (mouth, fillets: `RoadGraph.JunctionSurfaceAt`), and within 25 m of a street light only on streets (residential, living street)
  and roads under 60 km/h — lit rural roads at 60 km/h and more keep their poles (owner 2026-12-12: poles wherever snow lies on the road). Season (`PoleSeason`, owner 2026-12-19): October to February, and only with snow
  on the ground there (`SnowCover.Ground` ≥ 0.3 at the car's place; before, R610's 15 September – 30 April, snow or not). A tile owns the poles whose foot is in it, so tile borders and later runs of a way put them in the same
  place every visit. The roadside log line gives the lattice and what thinned it per tile.
- **Winter maintenance class** (`Core/WinterRoads.ClassFor`, R610 §9.3 "Vinterdriftsklasser" DkA–DkE, chosen there by ÅDT; the game
  goes by class): motorways and trunk roads DkA (salted bare), primary roads DkB (bare wheel tracks, snow outside them), both only
  south of 65° N and below 700 m, else DkC; secondary roads DkC (bare in mild spells, ice at the season's ends, packed snow in the
  cold middle: the plain date-and-place model); every smaller road and every gravel road DkD (packed snow whenever snow lies on the
  road, ice on the oceanic coast). The grip uses it (`WinterRoads.At(…, cls)` with the class of the road under the car at its own
  level — the bridge deck it is up on, the tube it drives in, else the road on the ground within 15 m: `TileWorld.RoadUnder`,
  `GameController.WinterClassOf` via `RoadGraph.KindOf`; before 2026-12-17 only the ground layer was asked, so every deck and tube
  fell back to DkC and a salted trunk road was snow or ice on its bridges), so the HUD's BARE / PACKED SNOW / ICE and the tyre rules match the look;
  the ribbon carries it as `RoadMarkings.WinterBitA` / `WinterBitB` (128 / 256 over the marking code) for Rally/Road.
- **Snowbanks (brøytekanter)**, `RoadsideWinter.Banks`: stations along every plowed public road and street (not service roads,
  tracks, paths or pedestrian streets) every 5 m (`BankStep`) or 0.1 rad of turn, running on across run ends and way joins, with gaps
  at bridges, tunnels and galleries and at a drawn side road's or driveway's mouth (its flat half + 2 m, at most 9 m; 2026-12-16,
  the old 9 m gap at every shared node is gone; rules: `build-norwegian-weather` skill); main roads (trunk/primary/secondary, a two-lane tertiary) 0.9 m, others 0.6 m, with seeded lumps along S. The mesh is a
  six-vertex cross section from 0.3 m inside the flat band's edge (on the shoulder, clear of the carriageway) to 1.7 m outside
  it (its crest beyond the poles, where the plough leaves it), lying just under the ground; Rally/Roadside raises it by the season's ground cover at its height and fresh snow, so a TIME
  change grows or melts it without a rebuild. **Not solid**: no collider, the car drives through soft snow and can never be
  trapped (the carve, the ribbon and the car's ground are unchanged).
- `Roads/RoadsideWinterLayer` keeps per tile only the pole feet and bank stations (from `BuildRibbon`'s runs) and builds the
  meshes near the car (poles 900 m in their season, banks 700 m where the ground cover at the tile's highest road is ≥ 0.25),
  a few poles or one bank run at a time on the WorkBudget, as children of the tile's ribbon (shown, hidden and destroyed with it).
  A pole's foot takes the car's ground there unless it lies more than 1.5 m off the road's graded height (a 1 m tile still loading
  answers far off): then the road's height; the bank's outer foot likewise. The roadside log names the pole nearest the car.
  Rally/Roadside: orange poles with a white reflective band that lights up in the headlights (the sign faces' retro term),
  snow banks with a grey road face (grit and slush from the plough, more on main roads and in a thaw). No textures, no shadows cast.
- **Rally/Road in winter and in the wet** (globals from `GameController.RoadsideWinter`; per class as above): `_RoadWinter` is the road's snow
  window by height (`RoadsideWinter.RoadShaderParams`, the grip's `WinterRoads.SnowCover`, coast flag in w); `_RoadWeather` =
  (rain wetness — `CarPowder.Wetness` of the scene's precipitation above freezing, or `&wet=0..1` in the link; fresh snow while it
  snows; thaw, `RoadsideWinter.Thaw`: snow beside a bare road, more above freezing). Packed snow on the carriageway with darker,
  polished wheel tracks and a ridge between the lanes; ice (the coast, the season's ends) as a glaze with frost in patches; a
  snow fringe at the carriageway's edges; shoulders and skirts white as the ground beside them, slushy toward the road in a
  thaw; markings under snow; gravel roads packed white with two darker tyre tracks. Wet (rain, meltwater, ice): darker, a
  Fresnel reflection of the sky (the ambient probe mirrored) and the sun's glint; drying in patches (tracks first, edges last).
- **Wear**: each 40 m of a way has an age (hash of the stretch): old asphalt greyer, crack lines outside the wheel tracks and
  along the centre joint, transverse cracks now and then, sealed (black bitumen bands) on some stretches, crazing in the tracks
  of the oldest. **Stones**: the gravel shoulder and gravel roads show single ~7 cm stones (Voronoi, rock colours) within ~25 m.
- **Unmarked streets**: residential, living_street and service ways carry `RoadMarkings.UnmarkedBit` (64): no centre or edge
  lines whatever their width (a give-way or stop line from NVDB's signs stays). N302 marks by speed and width but leaves municipal
  streets to their owner; in Norway's OSM 4 856 residential ways say `lane_markings=no` and 22 `yes` (the bundle does not carry
  the tag). Tertiary and unclassified roads keep their N302 lines from 6 m paved.
- Rally/Road rounds the interpolated marking code before decoding its bits (a trunk road with no centre line has code 128 exactly;
  interpolated to 127.99998 every `fmod` test flipped per pixel and the asphalt drew as noisy setts — Mjøsa at Gjøvik, 2026-12-12).
  Poles stay ~1.5 px wide at any distance (Rally/Roadside moves their sides out past ~25 m). Debug: `&roaddbg=N` switches Rally/Road's
  parts off or shows its inputs (1 no stones, 2 no wear, 3 no winter / wet, 4–5 and 7 inputs as colours, 8 albedo, 9 no stones or
  crazing, 10 gravel / plain / setts flags, 11 the detail texture, 12 world xz); the roadside log line counts poles left out by a
  street light and by another road's surface.
- Tests `Tests/EditMode/World/RoadsideWinterTests.cs`.

### Road shine and puddles (2026-12-26, `tasks/plan_20261226_natural_look.md` R)
Rally/Road up to then was plain Lambert when dry (no shine at all) and one "wet" value in the rain. Method after furka.alexmichael.net and Strada (looked at, no code or
textures taken). `_RoadLook.x` (`GameController.RoadLook`, link `&roadlook=0`) switches back to the old look.
- **Dry**: a roughness per surface (bare aggregate 0.86, wheel tracks 0.80, oil line 0.68, newer patches 0.76, paint 0.68, bitumen seals 0.42, setts 0.66, gravel 0.95), a GGX
  sun highlight (`SunSpec`, F0 0.04; at 0.8 near the CIE road tables' glare at 1° for old asphalt) and the sky by its angle (`SkySpec`, Karis' fit of the split-sum
  table, on the ambient probe). The albedo is unchanged (mean 0.080 linear).
- **Film**: the wetness of before (`_RoadWeather.x`) still darkens; the film's roughness is 0.24–0.4, its sky the lakes' (`SkyMirror.hlsl`, shared with Rally/Water), and on PCs
  the land and its woods from four looks along the ray, laid over each other (`FilmLand`; everything in it must be smooth: a nearest hit or a first tree drew
  straight edges across the road). A winter road (salted, icy) mirrors the sky only, so its classes read as before.
- **Puddles**: `Core/RoadWater` — `Fill` by the weather (steady rain fills them in minutes, drizzle partly, 40 min to dry, held in frost, `_RoadWater.x`), `DepthMm` = the water's level over the
  hollows: ruts 7 mm, a kerb's gutter 7 mm, an open edge 3 mm, a noise of 4.3, 1.4 and 0.3 m, the lean of a banked road from the mesh normal (the low side gets the water; roads are
  otherwise flat across), none in the middle of the road (4 mm: a real road's crown; not on gravel), less from 1 % of grade and none at 4 %, and a noise over 55 m makes a worn stretch
  with many and a sound one with few (6 mm). The shader's `PuddleMm` is its twin (`RoadWaterTests` compares the numbers). The level sinks, so a puddle dries
  from its edge; the road stays damp round it. Open water is level, mirrors the sky, clouds and land (the lakes' `Mirror` march on PCs), with rings of raindrops within 24 m and
  a duller mirror beyond. Gravel: brown. Frost (`_RoadWater.z`): grey ice. A thaw fills them to half. None in tunnels (`inside`), on snow, on the shoulder.
- **Street lamps** in the wet road at night: `LightLayer.UpdateWetLamps` gives the 8 nearest ahead of the camera (`_WetLamps`); a highlight each (`LampShine`), PCs only.
- **Devices**: `_RoadLook.y` = 1 in DETAIL RANGE FULL while QUALITY has the water reflection on: land, clouds, rings, lamps. Else the sky's table only (one texture read).
- **Pictures**: `PreviewShots -previewPoses "…" -previewRoadLook "NAME=TIME,WEATHER,FILM,PUDDLES[:POSE,…];…"` (Editor/PreviewRoadLook.cs) shoots each pose before and after at the same moment.
  `&roaddbg=13`: puddles (R), film (G), cross fall (B).

## How far ahead tiles and overlays are fetched (2026-11-18)

- Two rings of 2 km coarse tiles: the **lead ring** (4.4 km around a point up to 2.8 km ahead of a moving car,
  as in the JS game) and the **view ring** around the car out to the visible horizon + 300 m. The horizon is
  where the fog leaves 2 % of the terrain colour (√ln 50 / fog density ≈ 5.65 km with the default fog), or the
  camera's far clip without fog; the view ring is capped at 7 km. Every coarse tile fetches its overlays (OSM
  roads and features, SR16 forest) right after its heights, so overlays follow the same rings.
- Ready tiles are dropped beyond max(view ring, 2.8 + 4.4 km) + 900 m, so a tile the lead ring wants is never
  dropped and fetched again (the JS keep radius of 5.3 km does that at speed). The coarse atlas holds 96 tiles.
- Everything fetched lands in the geodata cache (IndexedDB on the web, `persistentDataPath/rally-cache` in the
  editor), so a second drive through the same landscape reads from disk. The cache writes at most **32 GB** and
  never fills the disk past 90 %: in the editor and on desktop the disk's free space is read exactly; a web page
  cannot see the disk, so there the browser's quota is used and 10 % of it stays unused. The room is measured at
  start, every 5 minutes and after every 256 MB written; when it is used up, new data is not stored, and nothing is
  evicted (2026-12-11, `unity/README.md` "Local cache").
- A cached entry that cannot be what its type is (JSON not starting with `{`/`[`, a DTM tile without its TIFF header, an
  SR16 tile without its PNG signature) is dropped and fetched again (`GeoCache.Intact`): before 2026-12-06 the browser
  stored zeros or garbage for answers written while its heap was past 2 GB, and such a tile's NVDB lights, signs or road
  surfaces then never loaded.

## Streaming while driving (stream.js behaviour, verified 2026-11-16; seams and frame budget 2026-11-20)

- `TileScheduler.LedPoint` leads the load centre along the velocity (≤ LEAD_DISTANCE 2800 m, 3.5 s of travel);
  `GameController.Update` feeds `TileWorld.Update(carPos, car.State.Vel, …)` every frame, so the 4400 m ring stays
  ahead of a fast car and tiles beyond 5300 m are dropped behind it.
- Prefetch: `TileScheduler.SetPrefetchPath(points)` — in endless mode the next RoadWalk sector's centre line, on a
  normal (OSRM / demo) stage the stage line from the car to 2.5 km ahead, renewed every 200 m
  (`GameController.PrefetchStage`). The coarse tiles under it are queued by distance along it, ahead of ring tiles farther
  out, and are exempt from the distance drop, so the road ahead is carved before the car gets there. While a path is set
  the fine (1 m) tiles are the ones within `RouteFineBand` (300 m) of it, by distance along it, `RouteFineMaxLive` (32)
  held, and every other fine tile is dropped (see "Coarse terrain from the bundle" below).
- Frame budget (`Core/WorkBudget`, 5 ms of streaming work per frame while driving, a quarter of the frame at low frame
  rates, 50 ms while the car waits on loading / start screen / countdown; the web build has no worker threads, so work is
  cut into pieces rather than moved to jobs): the DEM resample runs in 32-row bands (projection on a 16-sample lattice),
  `GameController` applies tile results while the budget lasts (at least one per frame), a coarse overlay runs as steps
  (roads, ribbon, bridges, signs, splat, water, houses, the houses' collider, carve) that runs to the end once started
  (a tile's roads count as in — `RoadGraph.HasTile` — only when graded to the end; neighbours cut from a way graded
  again are set again), and re-carves go to a queue in
  `TileWorld` that carves the tiles nearest to the car first. One Overpass answer is parsed once per tile.
- Measuring: `FrameProbe` (Core) records every real frame and the sections of each frame over 33 ms; `PreviewShots
  -previewDrive SECONDS -previewGlide` drives the car along the stage line (free drive: along the road) at exactly
  `-previewDriveKmh` and writes `bench_detail.txt` (distribution, slow frames with what ran, streaming work per frame,
  how long before the car arrived each 1 m tile was ready).
- Tile borders (`PreviewShots -previewSeams` surveys them): every tile's DTM is its own WCS request, so a new tile takes
  the edges (and corners) of the neighbours of its kind that are already in and fades the difference out over 4 coarse /
  16 fine samples (`TileWorld.Stitch`) — shared edges are identical. A 1 m tile blends into the 8 m ground over 16 m at
  every outline no fine neighbour continues (heights, carve mask, verge tone; `TerrainGround.hlsl FineWeight`, CPU twin
  `TileWorld.FineWeight` for the car) and fades in over 0.5 s. A coarse tile collects road segments by the widened reach
  it carves them with, and carves house pads of its neighbours too; each stretch of ribbon is drawn by the tile that
  holds its middle; roads are graded once per road region from the raw coarse DTM (`RoadGround`), not from loaded tiles.
- The car waits only at the start (`IGround.IsLoaded` under the start pose). While a fine tile is loading the car drives
  on the 8 m ground; `GameController` still holds a fine tile whose edge is within 30 m of the car for up to 3 s
  (`FineTileHoldDistance`), and the fade-in makes the change gradual.
- `TileWorld.GetStats()` = loaded coarse / fine counts, pending (queued + loading) and the CPU height bytes, shown in
  the HUD status line like `streamStats()` in the JS.

## Coarse terrain from the bundle, 1 m along the route (2026-12-08)

- **Coarse tiles** (2048 m, 8 m samples) come from `Rally.Geo.BundleDem` (set up in `GameController.CreateSources` over the
  `KartverketDem`; saved-route downloads use the same over their pinning cache): the bundle's terrain cells (`dem/<i>_<j>.gtdm`,
  `bake/bake_terrain.py`: DTM 10 averaged to 401 × 401 heights 20.48 m apart per 8 km cell, 1 m steps; since 2026-12-09
  GTDM version 2, a per-cell least-squares predictor of 10 taps, zig-zag varints and deflate, 226 MB for Norway instead of
  329 MB; `GtdmCell` decodes version 2 and still version 1, planar predictor + int16, for cells cached from an older
  bundle; `BundleSource.DemCell` loads it through the GeoCache, the last 12 kept decoded). A
  tile is read bilinearly from the cell holding each sample (cells share their edges, so the surface is continuous). A
  covered cell without a file is open sea (0). A tile with a sample in a cell outside the bundle, no bundle, or a failed
  cell goes to the WCS as before; so do the 1 m tiles, unless the bundle's `fine` group has them (2026-12-22,
  `BundleSource.FineTile`, `FineBlock`: decoded in one step, doubled to 1 m in the next, ~4 ms in the editor). ~16 ms per tile in the editor (Mono),
  in 32-row bands within the frame budget.
- **Generated detail** (`BundleDem.Detail`, tunables as consts there): three octaves of integer-hashed gradient noise in
  world coordinates (40, 24, 16 m; finer would alias on 8 m samples), amplitude from the slope of the 20.48 m surface
  (central difference over ±16 m, read across cell edges): 0 below 3° (bog, lakes, fields), full 1.2 m from 35°, ridged
  (1 − 2|n|, mean removed) from 31° to 50°, none at or below 0.5 m (the sea) and faded in over the next 2 m. Everything is a
  function of the world position, so tile edges are identical (no stitch needed between bundle tiles) and `RoadGround`
  grades the roads on exactly the ground the world shows. Baked tracks of the old ground are not reused
  (`TrackBake.Generator` 2).
- **Which 1 m tiles are asked for** (2026-12-23, `GameController.FineGround.cs`, `TileScheduler.FineAllowed`): those the bundle's `fine` group
  holds, no others. Wanted tiles it lacks are skipped, their places go to tiles further ahead, and the bundle's 8 m ground stays; Kartverket
  is asked for 1 m tiles only when the game runs without a bundle.
- **1 m tiles** come from the bundle's `fine` group or the WCS. On a stage (`TileScheduler.SetPrefetchPath`, the line from the car 2.5 km+ ahead): every
  fine tile within `RouteFineBand` 300 m (rectangle distance) of the line, by metres along it to where the band first
  reaches the tile (ties by key, so the held set never flips), `RouteFineMaxLive` 32 held (every slice of the fine atlas,
  already allocated: a 600 m band is 3–5 tiles across, so 24 reached only ~1 km ahead, 32 reach ~1.5–2 km), and every
  other fine tile is dropped at once (behind the band, or a road off the route), so the slots go ahead. Free drive (no
  path) keeps fine.js: 100 m around the road points near the car, 24 held. `RouteTiles` (saved routes) lists the same
  300 m band.
- **Sea or not baked?** A covered cell without a terrain file is sea (0) only when no other group lists it; a cell with roads,
  OSM features or NVDB objects is land, so there a missing file means "not baked yet" and the tile asks the WCS. So a
  partial terrain bake (the `dem` group lists only the cells written) never turns land into sea.

## Far terrain: the mountains on the horizon (2026-12-11, `tasks/plan_20261211_far_horizon.md`)

- **Why**: the near clipmap ends at 4096 m, coarse tiles load to ≤ 7 km, the camera clipped at 12 km and the style's exp² fog
  (0.00035) left 2 % of a colour at 5.65 km. From Venabygdsfjellet (`?drive=61.637,10.0921`) Rondane (Rondslottet 2178 m,
  34 km, 1.3–2.1° above eye level at azimuth −33° … −12°, from the bundle's cells with curvature and refraction) was never drawn.
- **Data**: the bundle's far tiles (`bake/bake_terrain.py --far`, `far/<I>_<J>.gtdm`: GTDM v2, 64 km tiles of 401² heights
  163.84 m apart, box-averaged from the cells, ~9 MB for Norway, ≤ 9 tiles per view). Manifest group and stamp `far`
  (`bake_global.py`), zipped by `publish_data.sh`. `BundleSource.FarHeights(I, J)`: NaN in cells outside the bundle (abroad: no
  cliff down to "sea" at the border, nothing is drawn there), 0 for a covered tile without a file (sea); far keys are tiles,
  not cells, so they do not count as covered cells. A bundle without `far/` draws no far terrain and keeps the old fog.
- **World/FarTerrain**: a 768² RGHalf heightmap (125.8 km; G = glacier cover) around the car, addressed toroidally (sample g at texel g mod 768,
  wrap = repeat): when the car is 6 km from the window's centre the window re-centres and only the tiles that came into it are
  written (decoded tiles kept, 12 × 643 kB); the drawn reach is ≥ 56.9 km. Tiles decode through `ParseBudget`.
- **Drawn** by a second `Clipmap` (3 levels × 160 cells: 256 m to 20 km, 512 m to 41 km, 1024 m beyond) with
  `Resources/Far/TerrainFar.shader`: height minus the earth's curvature with refraction (d²·0.87 / 2R: 79 m at 34 km); normal
  from the heightmap at 163.84 m; colour from height, slope and latitude — forest canopy below the tree line
  (`LandcoverSplat.TreeLine` + the style's offset; the same tones as the near terrain's far canopy), the birch belt, olive heath,
  rock on steep and high ground, glaciers (the heightmap's G, `farice`), snow above the season's snow line (`_SnowLineM`,
  "Snow line and glaciers") and the season's snow (`SnowSeason.hlsl`; snowy forest stays dark), dark sea; sun + ambient, no shadows; URP exp² fog from the view depth and the near terrain's height fog.
  Where the fog leaves under 2 % of the colour (fog weather, low cloud) nothing is drawn, so the sky shows as before.
  Its pixels are discarded inside the near clipmap's square where a tile is loaded, so the near terrain always wins and its
  unloaded corners are filled. Depth / DepthNormals passes for SSAO and the ground fog.
- **Air** (`Core/FarView`): while the far terrain draws, clear weather is exp² 2.5e-5 (6 % at 10 km, 51 % at 34 km, 89 % at
  60 km) and the weather's haze adds to it (`style × scale × min(1, (scale − 1) / 2)`, √ of the sum of squares): fog (scale 3)
  is the old 0.00105 exactly, overcast low cloud hides the far peaks. The camera's far clip goes to 64 km. The tile view ring
  stays at the near clipmap's corner reach (5.8 km), so no more coarse tiles load than before.
- `&farview=0` in the link turns the far terrain and the clear air off (A/B in one build). Log lines `far terrain: on …`,
  `far terrain: window filled, N tiles in … s`; `&probe` section `.w.far`. Tests `FarViewTests`, `FarTerrainTests`, `FarTileTests`.

## Map data bundle (2026-12-08)

Every NVDB and Overpass fetch asks `Rally.Geo.BundleSource` first (`NvdbSource.FetchObjects`, `NvdbSpeedCameras.Objects`,
`OverpassSource.FetchRoads` (the road layers read straight into `RoadGraphData`, `ParseRoads`) / `FetchFeatures` / `FetchRoadsJson` / `FetchElementsJson`; the sources' `Bundle` field, set
by `GameController.CreateSources` / `CreateSpeedCameras` and, through the route's pinning cache, `PrefetchSourcesOver`).
The answer is null — ask the cache of live answers and the service, exactly as before — unless every 8 km cell under the
box is listed in `manifest.json` for the group (`nvdb`, `osm`, `roads`), the layer is baked (`nvdb<type>`; `osmb osml osmw
osmp` for the tile query, `roads` (+ `roadx` where listed) for the road-region query) and every cell and its dictionary
loaded (a cell's layer dictionaries are asked together, not one after the other). A listed cell
without the layer has no such objects (an empty answer, no request). So the live service is never asked for a box the
bundle answered, and the bundle is never mixed with a live answer in one box.

- **Shape:** NVDB objects get `id`, `geometri.wkt` (POINT / LINESTRING / MULTILINESTRING / POLYGON / MULTIPOLYGON Z,
  coordinates in shortest round-trip form), `egenskaper` (the baked property ids with their JSON-typed values),
  `lokasjon` (the speed cameras' whole stored one, else `stedfestinger[0]` with `sideposisjon` / `retning` and
  `vegsystemreferanser[0].strekning` with `trafikantgruppe` / `adskilte_løp` from the baked `_side` / `_dir` / `_tg` /
  `_al`), `relasjoner` (foreldre / barn with type id and ids). Overpass elements: ways with `bounds`, `geometry` and
  `tags`; multipolygon relations with `members` (role outer / inner, ref 0) — the road answer in the slim cached shape
  (type, id, tags, geometry). Sorted ways before relations by id, as Overpass sorts (the 6 000-footprint safety cap keeps the same ones).
- **Filter:** objects whose bounding box meets the box (EPSG:25833 for NVDB, lat/lon for OSM), each (type, id) once
  across cells. Cells for a lat/lon box: its UTM envelope + 20 m (a parallel bulges ~2 m along a 6 km edge at 70° N).
- **Precision:** NVDB 0.5 m in plan, 0.1 m in height; OSM 4e-6° (≤ 0.22 m). A 2D NVDB point (24 % of the sign plates,
  2026-12-08) comes back with the previous object's height (gtnd.py stores no "missing"); nothing reads a plate's height.
- **Cost:** a cell is inflated and decoded (flat arrays, no object per point) once, after `ParseBudget.Take` of 4× its
  packed size; the last 24 stay decoded. The answer is built as `Json.Parse` would give it, so no JSON text is made
  (`FetchRoadsJson` / `FetchElementsJson` still serialise it for their callers).
- **Where:** WebGL `../data/` from `Application.absoluteURL`, through the GeoCache (kind `bundle`, key = URL + `?v=` build
  stamp, so a re-bake is fetched anew); the manifest itself is asked each session (not cached). Editor and desktop:
  `BundleSource.DataOverride`, `RALLY_DATA` (directory, http(s) URL or `off`) or `~/rally-bake/data`, read from disk.

## Lakes in every tile they cover (2026-12-08)

A lake up to a coarse tile (2048 m) wide is built whole by the tile that holds its centroid, as in water.js: one flat polygon
at the 20th percentile of the ground on its outline and a 6 × 6 grid inside, + 0.25 m (`Water.LakeLevel`). A wider lake, or
one with a baked level, is clipped into every tile it covers (`Water.AddClipped`: Clipper2 `RectClip` to the tile's square,
so neighbouring parts meet without overlapping) and drawn there at one level: the bundle's `rally:level` + 0.25 m
(`Area.Level`, set by `bake_osm.py` for every water area wider than 2048 m from the DTM 10 and the bundle's terrain), else
the first tile's percentile kept by OSM id (`TileWorld.lakeLevels`; abroad, live Overpass). `TileWorld.WaterAt` and
`InMappedWater` ask the tile under the point and its 8 neighbours (`WaterNear`), so a small lake built by the neighbour is
water where it reaches into this tile.

Lakes mapped as relations with 50 km of shore or more (Jonsvatnet 52 km, Mjøsa 390 km, Femunden …; 255 in Norway) used
to be left out (the live query's `(if:length()<50000)`, mirrored by the bake), so they were drawn as grass. The bundle now
keeps them cut per 8 km cell and through their islands into hole-free pieces, each a relation with its own negative id
(`-(relation · 65536 + k)`, so the reader's dedup by id keeps every piece). The live query (abroad) keeps the limit.
Flowing water areas (`water=river|stream|canal|rapids`) that drop more than 2 m inside (10th to 90th percentile) have no
flat level: drawn at one they were slabs in the air over the valley below (Istra on Trollstigen, 88–696 m, 2026-12-09). The
bundle marks those wider than 2048 m `rally:sloped` (`Area.Sloped`), and `Water.Build` checks the smaller ones on a 6 × 6
grid of the tile's ground (`RunsDownhill`); both are drawn full width down the slope (`Water.AddSloped`, 2026-12-15:
Gudbrandsdalslågen at Øyer was tiny and dry when they were left to their centre-line ribbons). Lakes are never checked.

**Lake beds** (2026-12-09): the coarse ground (20 m cells, 1 m steps) rose above the water inside the outline along shores,
a brown strip of lake bed (Jonsvatnet). When a coarse tile's lakes are built, `TileWorld.BedSteps` lowers the base
heights of that tile, its 8 neighbours and the 1 m tiles in them to 0.5 m under the lake surface wherever a lake outline
of the 3 × 3 tiles holds the sample (`Water.LowerBeds`, scanlines), uploads the base slice and carves them again; a tile
arriving later is lowered with the lakes already built (`OnTileData`). The car then has 0.5 m of water there (roads stay
dry). Lake levels are kept by lake in `TileWorld.lakeLevels`, so a tile built again does not take its level from the
lowered ground.
Known limits: islands of lakes under 50 km of shore are still water (the parser keeps outer rings only).

**Lake ice** (2026-12-11, `tasks/plan_20261211_lake_ice.md`, unity/README.md "Frozen lakes"): `Core/LakeIce.MinFrozenHeight`
(date, latitude, coast) is the lowest frozen lake level; `GameController.LakeIce` hands it once a second to
`TileWorld.SetLakeIce` (with the snow window) and to the water shader (`_LakeIce.x`, `.y` = 1 once set). A lake that can
freeze (`Water.CanFreeze`: not mapped as flowing water, level above 1 m) at or above that level is ice:
`Water.FrozenLakeAt` finds it among the 3 × 3 tiles' lakes; `HeightAt` = max(ground, level − `Water.IceDrop` 0.15 m),
`WaterAt` dry, `SurfaceAt` `Ice` or `SnowyIce` (ground snow ≥ 0.5 at the lake's level). The point-in-lake answer is cached
per lake with the point's distance to the outline (`WaterBodies.Lake.Contains`; a piece of Mjøsa has thousands of points and
the car asks ~100 heights a frame). The lake mesh carries the flag in UV.x (1 = can freeze); `Rally/Water` lowers a frozen
lake by IceDrop and draws bare blue-grey ice the first month after the lake froze (`_LakeIce.zw`, `LakeIce.AgeParams`), then snow with
wind-swept streaks of ice from the season's snow at its height (`_SnowSeason`), lit like the ground, with no waves, foam or reflection march. Rivers and the sea never freeze. Known
limits: one freeze rule for every lake size (Mjøsa freezes over later than a pond, and some winters not at all); the bare
streaks are drawn only, the tyres get the lake's one surface; islands still count as lake (ice) where the parser dropped
them; the streak pattern is in floating-origin space and shifts at a rebase. Frozen lakes get no steam fog / frost smoke
(GroundFogField reads `TileWorld.FrozenLake`; 2026-12-11).

**Culverts and streams under roads** (2026-12-11): a waterway out of sight (`Waterway.IsUnderground`: `tunnel=*` but `no` —
culvert, yes, flooded, covered, pipe … — or `location=underground`) is no ribbon and no water for the car (`Water.Build`
skips it, as `WaterProbe` already did for bridges). `layer<0` alone is not enough (720 Norwegian waterways carry it without
a tunnel tag, a third of them rivers over 200 m long under a bridge). An untagged waterway crossing a road on the ground (not a
bridge deck, not a tube) is cut under it, an implied culvert (`Water.CutUnderRoads`): walked in 1 m steps near roads, a point
is under the road while the nearest ground road's centre line is within its flat band + the river's half width +
`CulvertMargin` (1 m), unless a deck is as near (the river under a short bridge shows). The cut pieces are what is drawn and
waded (`WaterBodies.Rivers`). Rivers built before their roads are cut again when those roads are drawn
(`TileWorld.RoadsDrawnWithin`, from the overlay, the tile and `RoadGraph.TilePad` around it; a tile is rebuilt only when its
pieces change). Lakes and riverbank areas are not cut: a causeway's road stands on its fill above the lake level, and the
car is dry on any carriageway and shoulder. Vikhammerelva under Malvikvegen (w1550884548 `tunnel=culvert layer=-1`) was
drawn across the junction (owner, 63.437226, 10.62665). `CulvertTests`. Known limits: no culvert mouth is drawn; a lake whose
level is above a road graded through it (a causeway too narrow for the 8 m DTM) still shows over the road; the 5 waterways
tagged only `location=underground` are underground live (Overpass) but not in the bundle (the bake keeps `tunnel` and `layer`).

## Continuous roads and one pause per data type (2026-11-22)

- **Survey:** `PreviewShots -previewContinuity` (Editor/PreviewContinuity.cs) waits until the overlay queue is idle, then walks
  every fetched drivable way of the tiles whose roads are in, every 2 m along its graded line, and raycasts the drawn
  ribbon: gaps, steps in the drawn surface, joints (ways graded apart at a shared node), tube ends and deck ends with
  neither road nor ground at the floor / deck height 3 m out, ways never drawn; tile seams flagged. Writes
  `continuity.csv`, `continuity.txt`, `continuity_spots.txt` and shots of the worst places (`-previewContSpots FILE`
  shoots a before run's places).
- **What made roads stop:** the Overpass parser stopped at the 440th house and dropped everything listed after it (by
  id), so new roads went missing in town tiles and stopped at the tile border (`OverpassSource.Parse` now only skips
  further houses); the ramps and slip roads (`*_link`) were never asked for (`OverpassQuery.RoadClasses`; a link has its
  road's class, one lane unless tagged, motorway / trunk links barred from stages like their roads; the cache key is
  `overpass2:` so answers cached without links are asked again); ways under ~6 m (connectors at tunnel mouths and
  junctions) were never drawn (`ProfileGrader.ResampleEven` keeps both ends, runs of two samples are drawn); and a way
  going on from another's end was not drawn over its first 5 m as if the other's ribbon covered it
  (`RoadGraph.UnderAnother`: a sample — and the middle of a segment — is left to another road only under one of that
  road's segments, within 0.3 m of its height, and only to a road that outranks it: class, then length, then id, so two
  ways graded in different orders cannot each leave the junction to the other). Also: a way that comes back to one of
  its own nodes takes one height there (one variable per node in the network fit); a way crossing a tile
  without a node in it is graded and drawn there (`Crosses`; a 1.2 km tunnel segment left 204 m of tube undrawn); and
  only one tile overlay steps at a time (a second could step alongside and have its roads set again halfway).
- **Overlay data per type** (`Gameplay/OverlayFetch.cs`): a coarse tile's OSM roads + features, SR16 forest and NVDB
  surfaces, signs and lights are fetched in separate lanes into a `TileOverlay`; whatever lands is applied at once
  (`GameController.QueueOverlay` / `OverlaySteps`, steps as before), but nothing of a tile before its roads have landed
  (at most `RoadsWait` 30 s, not while Overpass is paused; 2026-12-11: forest and houses applied before the roads were
  built again with them, 120–190 applies per Oslo start instead of 36). Roads wait once for NVDB's first surface answer (and
  are graded again if surfaces land later); signs and lights are placed when the roads are in; land cover, water and
  houses are built with whichever of forest and features is in, and again when the other lands. A type without an answer
  (sources return null) pauses only its own service — `ServiceBreakers` Overpass / NVDB / SR16 / DTM, 60 s — and asks
  again after the pause or 45 s; the others are neither delayed nor asked again. The HUD status line shows a paused
  service ("NVDB paused 42 s"); the LOG bar's progress line lists what the world still waits for, per type with tile
  counts and pauses (`waiting: terrain 24 · OSM roads 13 (paused 40 s) · NVDB signs 3 · forest 2`, first two + "+n" on a
  narrow screen; `OverlayFetch.Outstanding`), the log writes `stream: waiting for X: n tiles` / `stream: X all in` when a
  type starts / stops being waited for, and the start loader says "Waiting for OSM roads (Overpass busy, retry in 40 s)…".

- **Build while driving** (2026-11-28): the coarse tiles under the route ahead and their neighbours load by distance along
  the route, ahead of the far ring. Overlays are applied for the car's tile and its neighbours first, then the route, then
  the rest. Under the minimum lead the stream gets 12 ms a frame; when the ready road runs short a soft top speed (StreamGovernor,
2026-12-19; it replaced the LOADING AHEAD hold) keeps the car at what the stream keeps up with, never stopping it. An
overlay with only scenery left (land cover, water, houses, signs, lights, signals) waits while another tile's roads wait
to be drawn (`GameController.DeferredForRoads`). On the CPU
  path a coarse tile's carve runs in bands of 16 rows, and a tile's sign mesh is built 32 posts per step. See ARCHITECTURE
  "Unity adaptive streaming".
  Before, a tile awaited all six fetches in turn, and an Overpass answer that never came
  left the tile without roads for good.
- **Short dead ends left out** (`Roads/RoadStubs.cs`, 2026-12-06): a service road or track under 60 m with an end no other road
  meets (driveways, parking aisles, field entrances) is dropped from a region's answer before anything uses it, so the
  network, the tiles, routes and the car agree; only ways wholly inside the region are judged (their topology is complete).
- **Road regions** (`Gameplay/RoadRegions.cs`, 2026-11-22): OSM roads are one roads-only query (`out tags geom`, only the
  tags the game reads kept, cache `osmroads1:`) per region of 3 × 3 coarse tiles on a fixed grid, asked for as soon as a tile
  is requested; the tile's roads are the ways of the regions around it that reach its padded box, handed over only when
  the regions of the tile and all 8 neighbours are in. Map features stay one query per tile (`overpass4:`), after the
  roads; water multipolygons up to 50 km of outline are in it, their split outer ways joined into rings (2026-12-02). A tile
  cached under the version 3 query (`overpass3:`) is read from there with no Overpass request (only lakes mapped as relations are missing there). Overpass servers (`OverpassMirrors`): probed, then the fastest free one per query with its own slots (dresel 4,
  others 2), hedged after 3 × its usual time, paused on its own when failing or slower than 15 s.
- **Shown as a network:** overlays draw roads nearest the car first and before houses; a tile's ribbon, carve, bridges
  and tunnels stay hidden until every neighbour the scheduler wants has its roads drawn (at most 45 s), then show and
  stay. The start screen waits (≤ 15 s) for the start tile's roads to show. Survey: `PreviewShots -previewLoading
  [-previewFreshCache]` (snapshots every 5 s while loading: roads ending at a tile edge, floating ribbon, the car's roads).

## Joins, junction mouths and the loading view (2026-11-22)
- **Joins** (`RibbonMesh.Mitres`): where exactly two runs end at one point (two ways end to end, a change of surface) both
  end stations are cut along the bisector of the two directions and widened by 1/cos of the half turn: one surface, edge
  lines meeting. `RoadGraph.SmoothPlan` smooths a way together with up to `ChainContextM` (50 m) of the way that goes on
  from an end where two ways of one road (same class and width, turning < `ChainMaxTurnDeg` 60°) meet and nothing else
  passes; an edge longer than 40 m at the joint gets a node 20 m from it so long straight edges stay straight. Both ways
  see the same nodes around the joint, so both pass through it the same way in any tile.
- **Centre dashes**: `v·4` is the along coordinate, `RibbonMesh.AlongScale(WayLength)` stretches it to a whole number of
  12 m periods per way and `Rally/Road` centres a dash on every multiple of 12 (`DashShift`): every way end is a dash centre,
  so the dashes run on across joins and tile borders whichever way the ways run.
- **Mouths** (`RibbonMesh.Mouths`): where a run goes from drawn to `Covered` (a side road reaching a road that outranks it)
  its ribbon ends where its centre line crosses the main road's drawn carriageway edge; the end station's rows lie on that
  edge (the main road's height there), flared over `MouthRadius(kind)` (track 3, minor 5, secondary/tertiary 8,
  primary/trunk 10 m) with flare stations at 1, 0.6, 0.3, 0.12 × the radius; a flared row past the edge (an oblique road's
  acute side) slides back onto it. The main road's vertices get UV2 = (S − mouth centre) / half length per side;
  `Rally/Road` breaks the edge line and clips the shoulder and skirt where |UV2| < 1. Worked out per tile from the runs
  alone, so the two tiles at a border build the same mouths.
- **Pinned nodes stay put** (2026-11-23, `ProfileGrader.SmoothThrough`): every pinned node (junctions, joints) is pulled
  back onto OSM in four rounds and then set exactly; one after the other, a later pin within the 40 m fade moved an earlier
  one off its node again, so a way ended up to 2.5 m short of the next (a gap across the road).
- **Side road ends not marked covered** (2026-11-23, `RibbonMesh.EndsOnOtherRoads`): a way's end sample on the carriageway
  band of a run that outranks it (class, longer way, lower id), not on a bridge or in a tunnel, within 1.5 m of its height,
  counts as covered for `Mouths`, so a side road graded before the main road came in, or off its height, ends on the main
  road's edge too. Not where another way goes on from that end within 60° (`GoesOn`: a street split into ways at a crossing
  is the through road there).
- **Curves** (2026-11-23, `RibbonMesh.Curves`): where the road turns 10° or more at a sample (radius under ~30 m), up to 3 stations between two
  samples on the Catmull-Rom curve through them (a roundabout was a 15-gon of 5 m samples); not on a run's end segments
  nor near a mouth. The car's ground and the carve still follow the 5 m segments (≤ 0.3 m apart on a 12 m roundabout).
- **Loading view** (`GameController.ParkCamera`): until the car is placed the camera looks at the start pin from 110 m
  south and 45 m over the higher ground of the two (3 km up before the pin's ground is in). It used to sit 6 m over sea
  level, under the ground, where the terrain is not drawn from below.
- **Grading cost** (FrameProbe totals in `-previewLoading`, `loading_profile.txt`): `RoadGraph.Dependents` uses an index
  (`easedBy`) instead of scanning every graded way; `Nearest` / `UnderAnother` scan only the buckets a segment within reach
  can be in (`SegReach`); a tile's signs and lights wait while other tiles' roads wait (`GameController.AfterOtherRoads`).
- Known limits: a way graded in a tile that does not hold the way going on from its end (the joint outside the padded
  tile) is smoothed without it (the mitre still joins the ribbons); two mouths on one side of a road within ~5 m share
  the per-vertex UV2 badly. Since the junction table (next section) the `Covered`-driven mouths above are the fallback.

## Junctions from shared OSM nodes (2026-11-23, plan_20261122_smooth_crossings P1, P2)
- **Table** (`RoadJunctions.Find`): `RoadGraph` marks on every run the OSM nodes another way of the tile's data shares
  (`RoadPolyline.Nodes`: node key and S on the graded line, the node projected onto it). Every node with three or more
  arms (a way through it gives two, a way ending there one) within `Reach` (25 m) of the tile becomes a `RoadJunction`:
  arms with way, direction 3 m out, half width, class, height at the node. Data within `ArmReach` (30 m) only, keys
  sorted: the tiles at a border build the same junction (a tile's runs reach 60 m beyond it).
- **Kinds**: `Priority` when a through pair exists — two arms of one width turning < 60°, drawable unbroken (one way
  through the node, or two ways ending there: mitred), the pair whose better way ranks highest (class, longer way, lower
  id) — and no other arm has a better class or sits more than 0.3 m off its height. Otherwise `Fallback` with a reason
  (more than 6 arms, a bridge/tunnel/gallery/portal within 30 m, no through pair, a side arm outranks it, height step, a
  merge under 32°, a side arm too short or ending (joined to its next way) inside its cut, a row that cannot land on the main
  road's edge, the tile edge): drawn as before
  (mouths from `Covered`, `EndsOnOtherRoads`, the shader's `MouthKeep` taper), exactly (a test compares the meshes).
- **Fillets and mouth polygons** (P2, 2026-11-23, `RibbonMesh.Junctions.cs`): every side arm of a Priority node walks out from
  the node (`Walk`: its stations with every row as the ribbon draws them) to where its centre crosses the main road's
  carriageway edge (on the main road's pieces: the through arms' runs, and a run that continues one through a joint within
  reach). Each of its two corners is a **circle tangent to the side road's and the main road's carriageway edges**
  (`MouthCorner`: the offset lines intersected segment by segment, nearest the node; a circle that cuts a neighbouring segment of
  either edge — a side road on the inside of a bend — is rejected). Radius by the norms (`RoadMarkings.KerbRadius`, V121/N100: an
  access 4 m; ≤ 50 km/h a residential street 5 m, a collector/bus/main road 9 m; rural residential 9 m, every other rural
  junction the 2R-R-3R curve with R = 12 m as its single-arc equivalent, 16 m; a roundabout entry 12 m,
  `RoadMarkings.RingEntryRadius`), sharp (r = 0) below 3 m; smaller tries (×0.6, ×0.35, 0) when a corner does not fit.
- **The car drives on the fillets** (P3, 2026-11-24): each owned polygon's triangles and kerb line go to the road graph
  (`RibbonMesh.LastJunctionSurfaces` → `RoadGraph.SetJunctionSurfaces`, a `JunctionPatch` per node in 48 m cells, World's
  `IJunctionSurfaces`); `TileWorld.HeightAt`/`SurfaceAt` return the polygon's height and asphalt inside it, and its kerbs are
  carve segments (`RoadProfile.FilletFlat` 8.75 m flat — a two-lane road's band, since the nearest segment's profile wins and a point on a
  road nearer a kerb than its centre line must stay flat — `FilletShoulder`) so the terrain is cut under the whole fillet — no
  radius clamp any more.
  The side road's ribbon ends at a **cut** square to it past both tangent points and past the give-way line (≤ 25 m); its
  cross-section (`RowsAt`) is shared with the polygon. The **mouth polygon** runs along the main road's edge between the two
  tangent points, round the right fillet, out the side road's right edge to the cut, across, back and round the left fillet:
  kerb points with the ribbons' own shoulder and skirt rows at the seams (arcs: concentric shoulder and skirt; a sharp corner:
  fanned), an inner ring 1 m inside the kerb on marked (two-lane asphalt) roads, the inside ear-clipped; heights from the
  ribbons at the seams, between them along the fillets. A polygon that is not simple fails the try.
- **Crossing** nodes (no through pair: a Y, or a side arm outranking the straight pair) cut every arm past its two corners
  (fillets between neighbouring arms by angle; a straight kerb between their cuts where they open past 170°) and one polygon
  fills the node. A roundabout ring is always the through pair (its entries give way).
- **Main road**: a station at each tangent point (`RowsAt`, on the lines its quads are drawn along), its shoulder and skirt
  left out exactly between them (`Strip.Gaps`), UV2 the same stretch with the edge line's mode.
- **Depth layers** (2026-11-24, `RibbonMesh.AssignLayers`, Rally/Road): where two roads' surfaces lie on each other (a dual carriageway
  whose halves touch, a slip road, a road beside another, a side road under its main road) they are drawn one over the other
  instead of flickering: UV3.x is a layer, Rally/Road biases the depth by `LayerStep` (2.5e-7, two steps of a 24-bit depth buffer)
  per step, positions unchanged so seams stay closed. Runs that touch where drawn (carriageway and shoulder within reach, at most 1 m
  apart in height) are ordered by class, then a side arm under a road that is not, then id; each goes one level over the highest it
  touches, but within one rank a colour (a level no touching run of that rank has), at most 7 levels; +1 by heading (a way lying on itself out and back), junction polygons +2 over their main road.
  **Shoulders on another carriageway** (UV3.y): metres the shoulder lies inside another road's drawn carriageway (the lesser of just
  past the edge and just inside its outer line, ±2 m, `CoverDepth`; the edge row carries it too, so it is uniform across the
  shoulder); Rally/Road leaves the shoulder and skirt out where the value interpolated along the road is above 0, so the cut follows
  that road's edge between two stations (a 0/1 flag clipped whole quads past it: the joint gaps of the first version).
- **Merge** nodes (P4 as a layered taper, `JunctionKind.Merge`): a side arm within 32° of the main road (or running along it after the
  cut) is not cut and gets no polygon: it runs under the main road to the node, the main road's shoulder is left out where it lies on
  the side road's carriageway, and the main road's edge line on that side is dashed (an access: solid) over the side road's footprint
  from the node to the nose, where its carriageway leaves the main one (`MergeMouth`, up to 120 m); the side road's own edge line forms
  the gore's V from there. Such a mouth's mode carries `RibbonMesh.EdgeOnlyMode` (+3): only the edge line takes it, the main road's
  shoulder stays (it is left out only where it lies on the side road's carriageway). The same "under" drawing (square corners, no fillet) takes the arms that cannot be cut cleanly — a
  **cluster** arm with another junction node within 12 m along it (`JunctionArm.Butt`: its cut would cut into the other junction), no
  corner that fits, a side arm ending inside its cut, a polygon that stays non-simple, mouths that overlap even with sharp corners —
  and every arm of a Crossing that cannot be cut (a shallow fork, a crossing in a cluster: `RoadJunction.Under`). The node's reason
  says why (`Merge (cluster)`, `Priority (no corner)` where some arms still have fillets). An under-drawn arm that meets the main road
  at 32° or more and should give way (or has an NVDB plate) gets a quad across it 0.85–1.75 m before the main road's edge line, written
  as a junction polygon so Rally/Road paints the give-way triangles or the stop line (`GiveWayQuad`).
- **Junction templates** (2026-11-24, tasks/plan_20261124_junction_templates.md): a junction can be one **piece** (`JunctionKind.Piece`)
  from the N-arm generator (`PlanCrossing`): every arm, the main road's too, is cut at its set-back (the furthest tangent point of its two
  corners + 0.25 m, at least its half width + 1 m) and one polygon with a kerb arc of the per-corner norm radius between neighbouring arms
  owns the junction (shoulder and skirt rings, ear-clipped inside, the car's ground and carved as before). On a priority piece the main
  road's markings run on over it as an overlay (`PieceDecals`: its carriageway between the two through cuts with the ribbon's own UVs —
  centre line, edge line dashed across the side arms — 3 cm over the piece, sampled every 2.5 m, one depth layer up) and each side arm
  that gives way gets a quad 0.6 m inside its kerbs from 0.85 m before the main edge line to its cut (triangles or stop line, its centre
  line up to them). `RibbonMesh.AllPieces` makes every priority node a piece (else only those whose mouths cannot be cut); a piece whose
  cut stretch overlaps another junction's (nodes a few metres apart along one road) falls back to the mouth template
  (`ResolvePieceOverlaps`). **Clusters** (a node with another junction within 12 m along an arm, and every node joined to it by a
  way of at most 20 m): each node its own piece (`PlanMembers`), a joining way cut at the middle of its stretch (`NodePlan.CutAt`), the same
  station for both neighbours, so their pieces share that seam and keep their own markings; corners next to a joining arm must fit in half
  its stretch, else a straight kerb between the two cuts there (a median's nose); the joining ways' ribbons stay drawn one depth layer under the
  pieces, so the middle of a dual road's crossing that no piece reaches is paved. The one-polygon compound piece is gone (it paved the
  cluster as an empty plaza). **Merges** (a side arm under 32° to the main road) are **taper pieces**: the same generator, the corner
  between the slip road and the main road sharp at the nose (where their edges meet), every arm walked and cut out to it (up to
  `MaxMergeTrim` 60 m); the kerb lines make the gore's V and the main road's overlay dashes its edge line to the nose.
- **Fallback** (drawn as before: mouths from `Covered`): more than 6 arms, bridges/tunnels within 30 m, a height step over 0.3 m (a side
  road run under a lower main road would show through). The table lists nodes up to 45 m outside the tile so both tiles at a border
  see the same neighbours; every tile checks every polygon near it the same way and only the owner writes its mesh.
- **Corner radii per corner**: each fillet takes the largest radius up to the try's that fits there (an oblique side road keeps the
  norm's 16 m at its obtuse corner where the acute one cannot).
- **Markings (N302, `RoadMarkings`)**: UV1.x = half width + 16 × code (each station has one code; where it changes the station
  is written twice). Centre line by the limit (OSM `maxspeed`, else NVDB's zone when the tile's signs are in, else the class
  default): 3 m / 1 m at ≤ 50 km/h, 9/3 at 60, at ≥ 70 3/9 where the sight is ≥ L_ko (230/280/330 m) and 9/3 where it is shorter
  (`RoadGraph.SightFlags`, per graded way: the line of sight leaves a 5 m band round the road — a bend — or dips under the road —
  a crest, eye 1.1 m, target 0.6 m; lane-line stretches under 50 m dropped); none on one-way roads and roundabout rings
  (`junction=roundabout|circular`, or a closed way under 400 m); every pattern centred on the way ends. Lines 0.10 m, 0.15 m from
  60 km/h. The main road's edge line across a mouth (UV2 + 200 × mode): dashed 2 m / 2 m at a public side road, solid past a
  private access (`service`, `track`), broken on a roundabout. Junction polygons (UV1.y < 0): UV0.x = metres inside the kerb, so
  the edge line follows the fillets into the side road; UV2 = metres before the main road's edge line and along it from the side
  road's centre line: a paved two-lane side road and every paved roundabout entry gets give-way triangles (0.5 m base, 0.5 m
  apart, 0.6 m long, 1 m before the edge line, on the approach lane; the whole width on a one-way entry, none at an exit), the
  centre line ending 0.6 m behind them; `RibbonMesh.NodeControl` can ask for a stop line (0.5 m) or nothing (signals).
- **Curves**: rows that would cross the next station's (a hairpin tighter than the ribbon is wide) are held short of the bend's
  centre (`Folds`: |ΔP|² / |Δ(N·scale)·ΔP|, one limit over three stations); no superelevation (the owner keeps the flat profile).
- Survey: `-previewContinuity` writes `joins_junctions.csv` (per node: ways, arms, kind and reason, overlap and gap area
  within 12 m) and the mouths' first overlap distance; the hook `RibbonMesh.JunctionsBuilt` gives the editor each build's
  table and runs.
- **Roundabouts from their shape** (P5): ways chained end to start into a closed ring (≤ 8 ways, < 300 m) whose samples fit a
  circle (Kåsa least squares, RMS ≤ 1.5 m, R 6–80 m) are a ring even without `junction=roundabout` (older cached answers):
  no centre line, the ring is the through road, and its samples are projected onto the fitted circle (`RoadGraph.FindRings`,
  `OntoCircle`). No cache version bump.
- **Mouth values between two mouths**: past a mouth the main road's UV2 keeps the sign of the last value on that side, so the
  value interpolated along a quad no longer crosses 0 between two close mouths (a ring between two entries had its edge line
  broken and its shoulder cut).
- **Before a junction** (N302 §7.3): at ≥ 70 km/h the priority road's centre line is a warning line (9/3) within the stopping
  sight L_s (90/115/175/255 m at 70/80/90/100) of a node where public roads meet (`RoadGraph.PublicJunctions`, `BeforeJunctions`).
- **Stop and give-way from NVDB** (`GameController.ArmControl`, the `NodeControl` hook): a plate 204 (Stopp) 2–40 m up a side arm
  and within 12 m of its line gives a stop line, 202 a give-way line, when the tile's signs are already in; a one-lane side road
  gets the line across its whole width.
- **Build in steps**: `RibbonMesh.BuildSteps` yields every `StepMs` (10 ms): planning node by node, then the mesh run by run, then the
  junction polygons and the upload; each build has its own scratch (polygons, walks, grid, vertex and index buffers) swapped in for its
  steps (`Scratch`), so builds interleave safely; `Build` runs the same iterators in one call (same mesh).
- Known limits: overlapping roads are ordered, not merged into one outline (dual carriageways whose halves touch share their
  middle, the higher one's edge line on top); under-drawn arms have square corners; a merge's start leaves a small step where the
  side road's square end meets the main road's shoulder; OSM `highway=stop` nodes are not read (not in the cached answers); small
  shoulder slivers where an acute fillet meets the main road's shoulder; the depth bias makes a far road (300 m) win over what stands
  within ~0.5 m in front of it.

## Deviations from the JS worth knowing

- No separate corridor mesh: the clipmap draws the carved terrace directly, so `CARVE_MARGIN` (0.3 m) is not applied.
- Rim heights (`assignEdgeHeights`) are not ported: the terrace blends to the natural ground; single-lane roads use the
  1.5 m feather as their blend (`RoadProfile.ShoulderFor`).
- Water has no colliders; the car asks `WaterAt`.
- URP 17 has no height-fog Volume override; height fog is a terrain-shader uniform set from WorldStyle.
- Distance fog in a fragment shader takes the clip z from the world position (`ComputeFogFactor(TransformWorldToHClip(i.positionWS).z)`,
  as Tree.shader does): `SV_Position.z` there is window depth, and on WebGL 2 near terrain, roads, houses, water, verges,
  signs, tunnels, animals and road marks got no distance fog from it (fixed 2026-12-11).

## Trees and ground from the overlays (2026-11-19)

**Source**: the bundle's group `cover` (2026-12-22, `BundleSource.Cover`, `CoverCell`; 128 × 128 cells of 16 m per coarse tile, as the WMS gave, and the wood's top height, which sets the trees' size: each tree 0.77-1.23 of it, seeded by its place), NIBIO's WMS
where the bundle has no cell.

**Mapping** (`LandcoverSplat`, landcover.js `applySr16` / `fillForestDefaults` / `tintByCover`): SR16 `SRRTRESLAG` gives the
species (spruce → spruce, pine → pine, deciduous → birch) and `SRRKRONEDEK` the crown cover (how many trees that makes: "As dense as the map" below), wherever OSM says open,
forest or scrub; OSM `forest`/`wood` fills SR16 gaps (species from `leaf_type` or a 64 m stand hash 60/20/20, crown 0.55).
No trees on fields, meadows, water, bare rock/scree, roads (carve mask), drawn paths and railway beds (`PathMask`, 1.5 m clear); residential and built-up land get garden trees ("Trees outside the mapped forest"), bogs a few stunted pines, heath shrubs; toward the tree line conifers and birch become mountain birch, above
it only shrubs for 150 m. The tree line is a rule by latitude; where the map has a wood with a stand height it wins: small mountain birches grow there too.
One log line per tile: `overlay: <tile> N trees placed (spruce n, pine n, birch n, mountain birch n, shrub n)`.

**As dense as the map** (2026-12-23, `World/ForestCover`, `LandcoverSplat.Budget`; `tasks/plan_20261223_scenery_refresh.md`):
- **Trees per 16 m cell** = −ln(1 − cover) × 256 m² / one tree's crown area. Cover = crown × (0.6 + 0.25 × crown), the share of the ground
  Kartverket's 1 m surface model has under crowns where the map says that crown (0.95 → 0.80, 0.45 → 0.31). The crown area is the
  mesh's from above (`CrownArea`) at the stand's height, so a low wood gets more trees than a tall one; at most 24. It was 4.5 × crown for any size.
- **The tile's budget** (`VegetationQuality.ForestBudget`: 28 000, 16 000 with DETAIL RANGE NEAR (phones), 12 000 on LOW)
  is filled from the road outward: a cell gets min(1, k / (1 + d / 120 m)) of its trees, d its distance to the nearest road (`RoadDistance`:
  64 m squares, a chamfer, bilinear, so no steps), k as large as fits. Before: 12 000, 1 within 260 m of a road and 0.4 beyond, plus a wall of
  three times the trees within 32 m. The count is the cover texture's alpha (`ForestCover.Code`); both scatters only read it.
- **The dense wood near the car** (2026-12-31, `VegetationRenderer.Near.cs`, `VegetationQuality.NearWood`): the budget holds a seventh to a third of a closed wood's trees (Maridalen; a
  twelfth on phones), so the rest are planted round the car, in blocks of 128 m, one a frame at most, the nearest first: whole to 90 m on phones and 180 m on a PC, thinning to the tiles' trees at 180 and 350 m (frame time at phone size + 0.9 ms of 34; 130 / 260 m were + 1.3);
  70 and 140 m on LOW, so a slow device draws the reach in before the wood by the road thins. `LandcoverSplat.Budget` keeps the full count a cell in `TerrainTile.FullWood`; `ScatterJob.NearBlock` /
  Scatter.compute `ScatterBlock` plant numbers n(budget) to n(full) of the cell's lot, so no tree stands twice and none is missing. Every rule of the tile's trees holds (`Place`: roads, pads, paths, slopes).
  A tree's number for `TreeLod.Keep` is in its turn (`TreeLod.Yaw`): 0-0.5 a tile's, 0.5-1 the near wood's; one curve (`_TreeKeep`) thins the near ones first. `TreeIndex.SetNear`: the car hits them too. `&nearwood=0`, `=200` or `=90,200` (whole to, gone at) in a link compares.
- **As many crowns as one sees** (`ForestCover.Seen`): treetops a hectare = 2 043 x cover^0.98 x height^-0.60, counted in Kartverket's 1 m surface model on 16 948 plots of 64 m along roads (closed wood 16-20 m
  tall 283, 8-12 m 449). `PerCell` is capped there (broadleaf x 1.4, whose round crowns merge in the model; mountain birch and scrub not). A cell's trees are spread evenly (`Spread`, the R2 sequence), not at random.
- **Clearings under power lines** (`PathMask.AddPowerLines`): 28 m under a transmission line, 9 m under a local one.
- **Only tiles near the car hold trees** (`VegetationRenderer.Tiles` = 12, `Reach` = 1300 m to the tile; `TileWorld.ScatterNext` takes the nearest
  waiting tile, `MakeRoom` gives up the farthest). It was a place for each of the 96 coarse slices: 61 MB of instances on the GPU, 49 MB in
  the wasm heap, and a collision index of up to 470 000 trees. Now 12 MB on either path (phones 7).
- **Planted once, not at every carve**: a tile is planted at most every 1.5 s (`VegetationRenderer.Settle`), and the tree index, and through it the verge, hears of it only when
  the trees changed (`TreeSum`): the car's tile was planted up to 23 times while its neighbours loaded, and each time the verge built all plants near the car again.
- **Read back from a buffer of its own** (`CopyTile` in Scatter.compute): on WebGPU a read-back of part of a buffer ignored its offset, so every tile's list of trees was the first
  tile's (collisions, plants clear of the trunks, the log line). The tile and its count are copied to `tileCopy` and read from the start.
- **The CPU cull goes by blocks** (`TreeBlock`: the scatter writes the trees 128 m square by square; `TreeCullJob` skips a square out of range or view).
- **LOD by size** (`TreeLod.LodDistance`): a tree of scale 0.5 switches at half the distance (at most down to 45 %), so many small trees cost about the
  triangles the few big ones did.
- **Shape** (`Rally/Tree TreeShape`): a small tree is wider for its height (× scale^−`Spread`, at most 2), crowns are drawn up to 70 % wider from 700 m (`Far`).
- **Far woods in fewer trees** (`TreeLod.Keep` / `Draw`): from 120 m on each tree dissolves at its own distance (drawn from its yaw, the same in the CPU cull,
  the compute cull and the shader), down to 15 % of them at 700 m, where the crowns are the wider ones above. No ring, no pop.
- **Cheaper to draw**: the impostor quads end at the tree's top (a frame is twice as tall as wide, a mountain birch fills 43 % of it), and the instanced passes
  take one matrix per tree (`assumeuniformscaling`: half the instance data and batches on WebGL 2).
- **Slopes**: trees stand on ground up to 1.1 (48°) where the class is forest (0.62 = 32° elsewhere; it was 0.62 everywhere and left valley sides
  bare), and the baked rock layer gives way to the forest floor under crowns.
- **Mountain birch** takes the map's stand height (1.5–8 m) or 2.5 m at the tree line to 7 m 250 m under it. **Birch scrub** (`ForestCover.Scrub`: within 300 m of the
  tree line, fading out by 600 m): the stand 0.7 × the map's height and as closed as its crown figure, many-stemmed where that is under 6.5 m (measured round Karasjok). Birch groups are looser in a dense wood.
- Survey: `PreviewShots -previewForest -previewNoCompute` (`Editor/PreviewForest.cs`) writes each tile's scatter, `bake/forest_survey.py DIR` compares the drawn
  crowns with the map and the surface model; `-previewScenery "SUMMER;WINTER"` takes the same five views in both seasons.

**Trees outside the mapped forest** (2026-12-23, `LandcoverSplat.Outside.cs`): the forest map leaves gardens, cabin plots, stream banks and the
strips beside woods and roads empty; the surface model has trees over about 14.5 % of open ground beside a wood or a house, 12.5 % beside water,
15.5 % of residential and 9 % of built-up land (`OutsideCover`; open ground with nothing near gets 2 %, not the 4.5 % measured along roads, since many fields have no polygon in OSM; "beside" = within one 16 m cell, `Surroundings`: SR16 and OSM woods, building corners, water and
open waterways). `OutsideTrees` gives that share of the cells a crown of 0.5 by a noise fixed in UTM (48 m groups), 75 % deciduous (broadleaf in towns), 15 % spruce, 10 % pine, 8–19 m
high in the lowland, lower toward the tree line, none from 100 m under it (`OutsideTop`). A built-up cell with trees keeps its yard's ground but is open land to the
scatter. Fields, meadows, bogs, heath, rock and water get none. Roads, house pads and slopes keep them away as they do every tree.

**Mountain shrub belt** (2026-12-21, `ShrubBelt`, `ScatterJob.ScatterBelt` / Scatter.compute `ScatterBelt`, the same hash):
from 100 m under the local tree line to 100 m over it (1000–1200 m in the south, ~350–550 m round Tromsø; 25 m fade at both
edges) open land, forest and heath carry scattered clumps of shrubs, crown or not: a clump (radius 5 m) in 40 % of the 16 m
cells, about one plant per 50 m² over the belt, shrubs 0.6–0.8 m before the shader's ±25 % shape variety (0.45–1.0 m drawn),
about one in 30 a mountain birch 2.4–3.3 m (± 22 %). None on bare rock, bog, water, fields, meadows, built-up land, glaciers,
within 150 m under the snow line, on road / pad bands or steep faces. Only in the 260 m road corridor (a shrub is drawn to
350 m). It takes only the room the forest leaves in the tile's instance store, at least a tenth of it (`LandcoverSplat.Budget`'s `belt`
→ `TerrainTile.BeltScale`, log line `shrub belt thinned to N %`), so it never thins the forest; the corridor is a flag in the cover texture's
class channel (`LandcoverSplat.NearFlag`). Throttled with the vegetation: × `ShrubBelt.Share` = 1 on VEGETATION
HIGH, 0.4 on LOW (QUALITY LOW, or AUTO turning "dense vegetation" off on a slow machine; `RefreshForest` scatters again),
× the world's tree density.

**Ground**: two RGBA splat atlases (`_SplatAtlas` conifer floor / birch floor / field / rock, `_SplatAtlas2` heath / bog /
snow / sand), grass = remainder; the shader height-blends the layers by albedo alpha, anti-tiles with a rotated 0.29× second
sample (more of it with distance), adds slope rock (triplanar), snow above the snow line, glacier ice and the season's snow (`_SnowLineM`, `_SnowSeason`, "Snow line and glaciers", "Winter look"), a low-frequency macro colour variation and
per-plot field furrows, water streaks on rock faces, the far forest canopy and a heightmap sky visibility ("Landscape look"
below), and skips layers under 1 % (explicit-gradient samples, fine on GLES 3.0).

**Trees** (`Editor/TreeBuilder.cs`, everything procedural): Norway spruce 22 m (dense cone of drooping frond + hanging-curtain
cards to near the ground), Scots pine 19 m (bare lower 62 %, grey plated → orange flaky bark, flat umbrella of needle tufts),
birch 15 m (white bark, black lenticels, dark base, leaning; since 2026-12-10 the downy birch: steep branches with rising side shoots and
many core shoots, set with crossed pairs of short upright twig-spray cards whose atlas is a two-layer leaf mass, ~36 % alpha cover), mountain birch
6 m (3–4 twisted stems with short side branches, the same sprays: a full, wide bush), shrub 1.4 m (its own leaf atlas, the
pre-2026-11-20 birch sprays). LOD0 ≤ ~3.1k triangles (birch 2.6k), LOD1 ~300–900, LOD2 ~60–240, then an impostor: LOD0 rendered from 8
azimuths (16 since 2026-12-10) into a 4 × 4 atlas of albedo × AO and frame-space normals (`Editor/TreeBake.shader`; crossed quads when there is no
graphics device). Bark and foliage share one submesh, told apart by the vertex colour, so each (species, LOD) is still one draw
on both paths. `Rally → Rebuild Tree and Ground Art` regenerates the textures too. `Editor/PreviewShots.cs` saves look-dev
screenshots (`-executeMethod Rally.Editor.PreviewShots.Run [-previewLive] [-previewNoCompute] -previewOut DIR`, with a display;
`-previewTrees` adds the nearest birch / mountain birch from 30 m and 100 m, the densest birch stand at eye height and a studio
pair from 12 / 30 / 100 / 350 m at the LOD the renderer would pick). `TreeCrownTests` hold the birch crowns full.

**Drawing quality (2026-12-10, `tasks/trees_verge_realism_20261210.md` phase 1):**
- **No LOD pops**: in the last 10 % (at least 8 m) before each LOD switch a tree is put in both buckets (`TreeLod` in
  `TreeCullJob.cs`, the CPU twin of `Scatter.compute`'s Cull) and `Rally/Tree` keeps complementary dithered shares of its
  pixels (interleaved gradient noise per screen pixel, `_LodFade` per bucket from `VegetationRenderer.SetLodFade`), in the
  colour, depth and shadow passes alike; the impostor fades out the same way before the draw distance. Cost: the trees in
  the bands are drawn twice (a few % more instances).
- **Impostors**: 16 azimuths in a 4 × 4 atlas (512 × 1024; was 8 in 4 × 2), and the two frames either side of the view
  direction are blended by a dithered pick per pixel, so a passing stand no longer snaps between views.
- **Edges**: the cut-out alpha of foliage, impostors and verge plants grows a little with the mip level (`Foliage.hlsl`
  `RallyMipAlpha`, +12 % per mip; the importer already preserves coverage), and the game camera has **SMAA** (medium) on the
  realistic preset (`WorldStyleSO.Antialiasing`, `ApplyAntialiasing`; none on the retro preset).
- **Colour**: spruce lifted to a dark blue-green (it was near black), summer birch olive instead of lime (`TreeTextures`);
  a stand shade fixed in UTM (value noise of 512 and 256 m cells through `_VergeOrigin`, so it does not move on a rebase:
  ±hue, ±brightness per stand), the crown's core darker and bluer (vertex AO).
- **Leaf season** (`Core/LeafSeason`, `Shaders/LeafSeason.hlsl`, global `_LeafSeason` eased with `_SnowSeason` in
  `GameController.Snow`): the birch's autumn turn (mid-October on the south coast, late September at Lillehammer,
  mid-September in Troms; earlier with height), yellow over 30 days around it (`_AutumnColor`: birch golden, heath shrubs
  red-orange; trees a few days apart), leaves falling 20 days after it; leaf-out (mid-May south-east, late May Lillehammer,
  mid-June Troms) and a fresh light green for 25 days after. Deciduous trees are bare by this model or under snow cover
  (phase 2, below).
- **Birch shape**: the downy birch (*B. pubescens*) is the default form: shorter sprays pointing out and up, steeper
  branches, a narrower crown, more sprays in the core; the old hanging-streamer form is `Birch(lod, seed, pendula: true)`.
  `Rally → Rebuild Tree Art Only` (`TreeBuilder.RebuildTrees`, with a display) rebuilds the trees without the scene and ground art.

**Natural colours and plants lit with the ground (2026-12-26, `tasks/report_20261226_natural_colours.md`):**
- **Colours** measured against 27 ground photos (hue 106–118° for grass, birch and fields; the game had 134–163°, and verge blades with twice the chroma). `GroundTextures.Gain`
  sets each ground layer's mean (brightness from Sentinel-2, its bands converted to sRGB; `GroundPaletteTests`), `VergeTextures.Natural` moves painted leaves and blades to the same green,
  `VegetationRenderer.LeafGain` (`_LeafGain` in `Rally/Tree`) the leaves and needles of near trees and impostors alike; the far canopies in `TerrainClipmap` and `TerrainFar` follow.
  `Rally → Rebuild Ground Textures` makes only the ground layers again (runs without graphics).
- **Season and height** (`LeafSeason.hlsl`): grass drier in August, green again in September (`RallyLateSummer`); heath and bog turn rust two to three weeks before the birches (`RallyHeathAutumn`);
  open grass towards the tree line (from about half its height; 250 m lower on the coast) and above shows as heath, not lawn (`RallyAlpine`).
- **Daylight exposure** (`SceneLook.DayLift`, 0.6 stop): the land is lifted as a camera exposes it, sky, fog and haze held back by three quarters of it (`SkyHeld`), a third of it over snow, none after dusk.
- **Verge plants take the ground's hue** (`GroundTone.hlsl`: the layers' mean colours by the land cover at the root, with the terrain's own large-scale tones): 45 % close by, 85 % from 80 m, petals and
  straw heads keep theirs; far plants are lit by the ground's slope, roots are dark, and blades glow yellow-green with the sun behind them. Flowers: about 8 % of the tall band (it was half), in patches.
- **Crowns**: darker inside (vertex AO), light through the leaves apart from the light on them (yellow-green, needles little), leaf cards thinned as they turn edge-on (colour and depth alike).
- **Throttle** (`Core/NatureLook`, global `_NatureLess`): phones, and QUALITY from its snow-detail step on, leave out what reads the ground under every plant; `&naturelook=0` draws the old light (not the old textures).

**Forest (2026-12-10, `tasks/trees_verge_realism_20261210.md` phase 2):**
- **Vegetation level** (`World/VegetationQuality`; since 2026-12-10 the "dense vegetation" step of QUALITY in SETTINGS,
  `GameController.Quality`, `Core/QualityLadder`, which replaced the VEGETATION row and its touch-screen default).
  HIGH: the full tree budget, the forest floor, the grass sward and the plants bending from the car; LOW: the phase-1 forest
  (12 000-tree budget), verges to 12 m. A change applies at once (`TileWorld.RefreshForest`: budget and scatter
  again per loaded tile; `VergeLayer.InvalidateAll`). SMAA / FXAA is its own QUALITY step now.
- **Birch fringe along the roads** (T2; the wall of three times the trees within 32 m went on 2026-12-23, when the wood itself got its density): within
  16 m of a road or pad band 30 % of the conifers become birch (CPU: a 3-4 chamfer distance over the tile's 8 m mask grid, `ScatterJob.EdgeField`; GPU: two rings
  of 12 directions, `AtRoad` in `Scatter.compute`), on forest and open land only.
- **Crown occlusion** (F): `TreeBuilder.MeshBuilder.CrownAo` darkens foliage deep inside the crown (radius over the slice's
  hull, 12 height slices) and a little toward its bottom, in the vertex AO the shader and the impostor bake use.
- **Ground under the trees**: the terrain is darker by up to 24 % under closed crowns (the cover texture's crown, already
  fetched for the far canopy) out to 450–900 m where the canopy tone takes over.
- **Leaf season owns the trees' leaves**: deciduous trees drop their leaves by `LeafSeason` (20 days after the colour
  turn) and leaf out by it in spring, and are bare whenever snow lies (`SnowCover.Ground`); the winter window's widened
  `Leafless` (which stripped them in September and kept them bare into June on higher ground) now only drives the verge
  plants' dormancy and the terrain's straw grass. The far canopy's birch tone (`TerrainClipmap`, past 450 m) turns gold and
  then grey-brown with the same season; verge bushes turn yellow-orange.
- **Bare in winter, snow on the crowns** (2026-12-11, owner: "leaves still hanging on the trees in winter"): the old bare
  state kept 30 % of every leaf texel in 5-texel blocks and tinted every remaining leaf toward a pale purple-brown by the
  fractional bareness, so a bare birch still showed leaf-shaped clumps and a half-bare one (Venabygdsfjellet, 20 June, just
  before leaf-out) turned pale pink like blossom. The impostor's leaf test (absolute green) also missed dark, shaded leaves.
  Now `Core/TreeWinter.LeafOff` = max(leaf calendar, ground snow cover × 3): a deciduous tree is fully bare in winter or
  wherever a third of full snow cover lies, whichever comes first (shader twin `RallyLeafOff`, `LeafSeason.hlsl`). Where a
  leaf is gone every leaf texel is cut and the card draws procedural twigs instead (`Tree.shader TwigCover`: a main twig
  and 40° side twigs in the card's own texture space, anti-aliased, dithered to a fine dark red-brown haze far away); the
  impostor draws a 20 % dithered twig haze where its green texels were; trunks and the bark branches stay (white-grey
  birch). Conifers keep their needles and carry snow: `_TreeSnow`.x = `TreeWinter.SnowLoad` (0.85 on a dry winter day since 2026-12-12, was 0.7, 1
  while it snows by the forecast, less in a thaw from +0.5 °C and with rain, down to 0.3 by mid-April as the spring sun clears
  the crowns) × the ground cover at the tree's height, on the upper side and outer skin of the crown (crown normal's up,
  vertex AO, per-texel lumps with dark needles between them), for the 3D LODs and the impostors; bare deciduous twigs and branches a 40 % dusting. Same shader, same cost on HIGH and LOW.
- **Height fog** on trees and verge plants (`Foliage.hlsl RallyHeightFog`, `_RallyHeightFog` from `WorldStyleSO`), the
  terrain's valley / coastal haze (landscape item 8).

**Life and close-up (2026-12-10, `tasks/trees_verge_realism_20261210.md` phase 3):**
- **Gust wind** (`World/WindField`, `Foliage.hlsl RallyGust`, globals `_RallyWind` and `_RallyWindDrift` set every frame by
  `GameController.Vegetation`; 2026-12-23, `tasks/plan_20261223_wind_and_trout.md`): the mean wind is the weather's (`SkyAndTime`:
  MET Norway on a LIVE forecast, the WIND choice, else `Core/WindModel` from the place, height over the tree line, coast, hour, date
  and sky), times `WindModel.Lull` (0.4–1.6 over half a minute to a few minutes, the same for everyone), times the gust field: UTM-fixed value
  noise (64 m and 16 m) drifting downwind. The drift is added up frame by frame (`_RallyWindDrift`): speed × time made the whole field jump
  with every change of the wind. At a tree u = wind × (0.45 + 1.1 × gust): leaves and branch tips flutter from 0.8 m/s (all of it at 6),
  trunk and branches lean and swing with u² (hardly at 3, 1.6 × the sway at 12), a bare broadleaf tree half / a third of it; verge plants from
  0.8 m/s; flags hang still in folds in a calm and wave from 0.6 (`Resources/Flagpole`). Under ~0.5 m/s mean nothing moves at all
  (`WindAndGrassTests.NothingMovesInACalm…`). Without the global (editor previews) the old fixed sway. `Boats`: rocking follows
  `WindField.Strength` (0 up to 1 m/s).
- **Plants bend away from the car** (HIGH): `_RallyCar` is a capsule axle to axle, 1.6 m round; verge plants inside it lean
  away and are pressed down (herbs fully, bushes a third), and stand up again as the car leaves (no state: the bend follows
  the capsule).
- **Pine crowns** (`TreeBuilder.Pine`): flatter upper branches and two branches in five with needles only at the tip, so the
  crown has sky between its clumps.
- **Impostors**: the 16-view billboards stay. Overhead and from hills, the trees within 360 m are the 3D LODs and read as
  crowns; hemi-octahedral impostors (8 × 8 views with depth) would cost ~10–15 MB and a new baker for views few players see.

Fixed on the way: the tree draws used a default-initialised `RenderParams` (renderingLayerMask 0), so URP drew the trees only
into the shadow map; `Rally/Tree` takes its ambient from `_TreeAmbientUp/Down` (the ambient probe) instead of `SampleSH`,
which reads per-instance SH arrays under instancing.

**Variety (2026-12-12, `tasks/plan_20261212_trees.md`):**
- **Every tree its own shape, no extra meshes** (`World/TreeVariety`, `Rally/Tree` `TreeShape`): from a hash of where the tree
  stands in UTM (the same on both paths, in the colour, depth and shadow passes, and through a rebase), within its species'
  range (`_TreeShape`, `_TreeShape2`, `_TreeShape3`, set per bucket material by `VegetationRenderer`): height ±12–25 %, crown
  width ±22–30 % (the foot keeps its girth), a one-sided crown reaching up to 25–35 % further toward one side with a lean the
  same way, branch droop on the flexible tips (up to 0.7 m at 4 m on spruce: the hanging-branch kamgran; some hanging birches);
  pines by age: an old pine's bare stem stretched up to +32 % under a crown compressed by up to 32 % (flat-topped), a young
  one's crown lower and taller. The impostor quad has 8 rows (`TreeBuilder.QuadRows`), so the height remap, the height and
  width and the lean shape the far trees the same way. 0 extra draws, 0 memory. Cull boxes cover 28 m × scale.
- **Broadleaf prototype** (index 5, `VegetationSetSO.Broadleaf`; `TreeBuilder.Broadleaf`, 12 m: a grey trunk to a third of the
  height, 8 spreading, forking limbs and a round dome of leaf sprays; leaf atlas `FoliageAtlas.Broadleaf` — round aspen / grey
  alder leaves and compound rowan leaves; grey-green bark with dark diamond scars): since 2026-12-26 only on phones and in cemeteries.
- **The kinds** (2026-12-26, `tasks/plan_20261226_vegetation_types.md` group 1; prototypes 6–15: silver birch, aspen, rowan, goat willow, grey alder, oak, ash, maple, mountain spruce, twisted
  pine). `World/TreeHabitat` is the rule: the weight of each of 14 kinds at a place (wood of the forest map, zone, section, latitude, easting, height and metres under the tree line, slope to the
  south, moist ground, bog, yard); sources in `tasks/report_20261226_tree_habitats.md`, the shares are estimates. `World/TreeKinds.Table` works it out per tile (`TerrainTile.Kinds`, set with the
  climate) for wood × ground × slope × 80 m of height as running sums, and `ScatterJob` / `Scatter.compute` pick with one draw; 3 % of the conifers are rowans, a bog's pines the twisted ones. Phones
  (`VegetationRenderer.SixTrees`) get the nearest of the first six in the same table, so every device has the same trees at the same places. Moist ground: the cover's class byte + 4
  (`LandcoverSplat.MoistFlag`: open water or a river line within 32 m, a bog's edge; + 8 is the road corridor). `ForestCover.PerCell` divides by the row's mean crown (`TreeKinds.MeanCrown`), so an oak wood has fewer trees
  under the same cover. Autumn per kind: colour and months earlier or later (`VegetationRenderer.KindAutumn`, `_Early`); rowan berries red from August (`_Berries`).
  Meshes `Editor/TreeKindBuilder.cs` (a `Form` per kind), leaves and old bark `Editor/TreeKindTextures.cs` (one atlas of 2 × 4 cells for all, `_LeafCells`).
- **Draws** (2026-12-26, `World/TreeBuckets`): three meshes for each of the first six species (8192 places each), two for each kind (2048), and ONE draw for the far pictures of all species (32 768), 39
  in all; a species no loaded tile has is not drawn (`VegetationRenderer.present`), so a lowland wood has 30 (36 where mountain birch, shrub and all the lowland's kinds would meet). One a species and level would be 64. A kind goes from its second mesh straight to the picture (at
  150 m, small ones 110 m). The pictures: four species a row of 4 × 4 views of 64 × 128, baked at twice the size and averaged, on one quad of 1 × 1 m;
  what differs by species
  (size, shape, colours, season, switch distances) stands in arrays (`RallyFarKinds`, `VegetationRenderer.SetFarKinds`). On the CPU path a far tree carries its species in its matrix (m10).
  `-executeMethod Rally.Editor.TreeBuilder.RebuildTrees` bakes all trees (needs a display); `-previewTreeSheet "summer=TIME;autumn=TIME"` shoots every tree for review.
- **Heath to the shore in the north** (2026-12-26, owner: "in the north the alpine flora goes down to sealevel, not so many flowers and lush grass"; `World/HeathLine`). One number a place, 0..1, says how
  far the plants' line comes down from the latitude's tree line (300 m at least) to 150 m under the sea; `heathline.bytes`, 8 km grid from 65.7° N, straight lines between nodes, baked by
  `unity/Tools/bake_heathline.py` from the wood on the low ground (SR16) and the climate zones. The zones alone do not do it: Artsdatabanken has the outer coast of Finnmark in the north boreal zone
  like the Tana valley; the difference is that no wood stands there. Readers: the ground's layers (`LandcoverSplat.Build`, by the tile's corners), its colour near (`RallyAlpine`), under the plants
  (`GroundTone`) and far (`TerrainFar`) through `_HeathNodes` / `RallyHeathShare`, trees, shrub belt and boulders (`TerrainTile.PlantLine`), the verge (`VergeRules.RegionAt`). NOT readers, they keep
  `TerrainTile.TreeLine`: farm fields, houses, birds, sheep, snow poles. Fields, meadows, gardens, yards and woods stay green. Verge region `ArcticHeath`: thin low grass, crowberry, bearberry,
  lichen, dwarf birch, willow, cotton grass on bogs, a few low flowers (moss campion, mountain avens, bistort) in July; beyond 12 m `GroundHabitat` picks the plants.
  Its ground is a mosaic (`HeathMosaic.hlsl`, no texture of its own): patches of 2 to 20 m, a third evergreen crowberry, the rest sedge (ochre in September) and dwarf birch with bearberry (rust red, brown twigs when
  bare); the texture's pale lichen is capped, rock and gravel come from the layers there are. Willows and junipers creep (`VergeRules.Creep`); no churchyard avenues and no garden spruces where the share is over a half.
- **Phones carry none of it** (2026-12-27, the page under 1,000 MB): the ten kinds' meshes, leaves, old bark and the atlas of all sixteen (`far_sixteen.png`, 1024 × 2048) are `Settings/TreeKinds.asset`
  (`TreeKindsSO`), in the web build a file of its own beside the cars (`CarFiles.TreesId`, `CarBundles`), fetched on START where DETAIL RANGE is FULL (`GameController.TreeKinds.cs`, at most 8 s, then the
  six trees). `VegetationSet.asset` has the six and `far_six.png` (1024 × 1024). The kinds' materials are made at run time from the broadleaf's (`Join`), so the file has no shader. Measured outside
  Unity: site +2.2 MB (measured against the release of 27 December: the kinds' file 3.55 MB, the data file 1.3 MB smaller). `TreeKindsFileTests` hold the six free of the others' art. The web build packs such a file with
  LZ4, badly: a tree vertex is 32 bytes, not 64 (`TreeBuilder.Pack`), the far normal maps are at half size.
  **Mesh levels** (2026-12-27): the lower levels are as dark as the near tree (`LeafShade`), and those of birch, mountain birch and broadleaf as wide (`Visible`, `Fit`): they were up to 46 % wider, and the spruce turned light
  at 85 m. `TreeCrownTests` hold size and shade. The pines' lower levels are still a quarter wider.
  What a phone draws for them (2026-12-27): the nearest of the six (`TreeKinds.Nearest`: the birch for silver birch, the broadleaf for aspen to maple, spruce and pine for their mountain forms) at the
  kind's own height and crown width (`Taller`, `Wider`), leaf colour (`Leaf`) and autumn; no draw and no memory more, because every tree there carries its species in its matrix (`TreeCullJob.Six`, Rally/Tree
  `_BySpecies`). The twisted pine is the tall pine's mesh with a short crooked stem under a deep crown (`TreeKinds.Bent`, `_TreeShape2`). Not its own: branching, bark, leaf shape, berries. `-previewTreeSheet` with `&detail=near` shows them.
- **Stems** (2026-12-26): the bark tubes are wound inwards, and the shader's flip for back faces lit every stem from behind: black in the sun. No flip now (Rally/Tree, Hidden/Rally/TreeBake).
- **Lowland spruce** (2026-12-26): whorls closer together towards the top at LOD 0 and 1, and LOD 2 is overlapping steep skirts (148 triangles); before, both were discs with sky between. **Pine**: more branches at LOD 1 and 2.
- **Birch leaf masses** (2026-12-23, `FoliageAtlas.Birch`): each card is a few forking twigs ending in puffs of small leaves (it was one long twig with leaves on both
  sides: a fern at 40 m); bare cards have side twigs every 20 texels and 15 % mean cover far away (30 and 8 % before), the bare impostor 32 % (20 %).
- **Birches airy and in groups**: in the scatter a birch is drawn 70 % of the way toward a clump centre in its 16 m cell
  (2–4 together; not onto a road or a slope); in the shader a birch lacks up to 30 % of its leaf clusters all year (per tree),
  so its crown shows sky.

### Dead ends and small roads' surface (2026-12-26, owner: short dead ends and small country roads gravel, no look under a road's end)
- **Gravel** (`Roads/DeadEnds`, read in `RoadGraph.SetTileSteps`): the way tag `dead` in the bundle's `roads` layer, "1" or node ranges "i-j", with "<" / ">" where its start / end meets asphalt; baked by
  `bake/bake_surfaces.py` over the whole country at once (so the answer never depends on what is loaded, nor on a cell's edge). Order per 5 m sample: NVDB's registered surface, the `surface` tag, the mark, else asphalt (a track:
  gravel). Everything that asks the surface follows: style bits (no kerb, no lines, winter class DkD), links, grip, dust. Pieces under `MinSurfaceRun` at the end of a longer way keep the way's asphalt. `DeadEnds.Apron`: the asphalt runs on
  10 m into the mouth, without kerb and lines. Live Overpass answers and older bundles have no mark.
- How it is decided (the bake script's head has the order and the features): a gradient-boosted estimate learnt from tagged and registered roads, one answer per road. Checked with whole 40 km squares hidden: country roads 87 % right by km
  (21 % when all were asphalt), built-up 89 %. By NVDB's category the tagged country roads are gravel to 49 % (municipal), 83 % (private), 98 % (forest).
- **Ends closed** (`RibbonMesh.Ends`): a blind end (`MarkBlindEnds`: the way's own end on the ground, no other run ends there, not in a car park or square) gets the ribbon's cross section turned about the end point,
  the surface `TileWorld.HeightAt` and the carve have there (they go by the distance to the end point), at most `EndReach` 2.5 m out plus the shoulder, then a slope of `EndRamp` 3 m, 1:3; 28 vertices. It stops at another road's carriageway or junction piece (`CoverDepth`). Any other place where a run's quads begin or stop (a tile's border, a cut without a junction
  piece, a deck, a car park) a face `EndDrop` 3 m down, 0.55 m on a deck, with a triangle to the foot of either side's sloping skirt; 10 vertices. `KerbMesh` closes its strips' ends.
- **Edges closed** (owner 2026-12-26, "Road hanging air", Gamvik): Rally/Road leaves a ragged rim out of the shoulder's last 0.45 m; where the ground lies lower one saw between it and the skirt. The rim is whole
  where no fine terrain is in (`_RoadRim` = 1 - `TileWorld.FineCover` at the car: the coarse ground is carved some 0.4 m under every edge) and past 100 m; fine terrain is carved up to the edge.
  The skirts' feet, of roads, junction pieces, car parks and paths, follow falling natural ground 1 m under it, sloping up to a metre further out; at most 4 m down, 2 m for polygons (higher up those are on a bridge), not on bridges or in tubes. A path or car park beside a lower carriageway has a face down to it.
- Survey `PreviewShots -previewEnds [N]` (`-previewEndsOpen`: as before), 600 m round the start: open edges over 2 cm per road end (must be 0) and elsewhere, shoulder edges with a gap to the skirt (must be 0),
  vertices, and pictures of N ends from beyond, the side and along, summer and winter. `PreviewBands` (same run, bands.txt): m2 of shoulder on top of a paved carriageway within 300 m (goal 0);
  `-previewBandProbe lat,lon,lat,lon` lists every road surface along a line.
- **Junction polygons without a measure inside** (`RibbonMesh.Lined`: half width up to 3 m) have UV0.x = 0 all over; Rally/Road takes that as 1 m inside the kerb. Before 2026-12-27 it drew them as one ragged edge:
  gravel bands across the carriageway and dark spots.

### Sand and dirt (2026-12-26, `tasks/plan_20261226_natural_look.md` R6)
One pure rule, `Core/RoadGrit`, by date, place, height and maintenance class (`WinterRoads.ClassFor`), for the look, the grip and the dust; the same for every player in a room.
- **Spring** (`Spring` = `Had` × `Left` × `Across`): days since the melt = the date against the road's own snow window (`WinterRoads.SnowCover`, spring's `HeightDays`): Oslo 2 April, Lillehammer 12 April,
  Toten at 450 m 24 April, Hjerkinn 8 May. Full until 10 days after it in towns and on main roads and 15 on others, gone a week later. `Had`: none where the season is short (Stavanger). `Across`: a wheel track
  a fifth of the lane, edges and kerbs all, junctions and hills more; DkA / DkB (salted) at the edges only.
- **Winter**: `Sanded` on the snow and ice of DkC and DkD; `Dirt(SinceSnow)` greys the snow from 1.5 to 7.5 days after a snowfall, times `Busy` by class (trunk 1, town street 0.85, country road 0.5, gravel 0.3).
  `SinceSnow`: snow in the scene's weather makes it 0 (`freshSnow`); else a seeded day by region (150 km cells, blended), one in 7.7 days, oftener up high, rarer on the coast.
- **Drawn** by Rally/Road (`GritLeft`, `GritAcross`, `GritSanded`, `GritBusy`: twins, compared by `RoadGritTests`) and Rally/Roadside (the banks' road face to ~0.5 m up) from `_RoadGrit` (`GameController.RoadGrit`; the days since the
  melt come per height from `_RoadWinter`: 15 − 30 t). Salted roads: dry and salt-grey between the snowfalls. Single grains only near the camera on PCs.
- **Grip**: `TyreGrip.Apply(…, grit)`: on snow and ice up to +8 % and brakes +15 %, on dry asphalt −6 % and −8 %; the player by the front wheels' place, AI drivers by the wheel track at the player.
- **Dust**: `CarPowder.Look(…, grit)` on dry asphalt; `Vehicle/DustTrails` for the 6 nearest other cars within 110 m (2 on phones and at QUALITY without full traffic), sand and gravel, one particle system.
- `PreviewShots -previewRoadSand -previewRoadLook "NAME=TIME,WEATHER,FILM,PUDDLES,DAYS"`: pairs without and with it. `&sand=0`, `&snowed=DAYS`.

### Lit windows (2026-12-10)
After dark `Rally/House` lights a share of the windows: `Core/WindowLights.Share(local time, exposure EV)` (0 above EV 10.5, full below EV 8; by hour 0.22 at midnight, 0.06 at 03:00, 0.35 at 06:30, 0.60 at 20:00), set by `SkyAndTime` as the global `_WindowLights`. Each window is on when its own hash (column, storey, the face's length, wall colour and trim, rounded to whole steps so interpolation noise cannot make static inside a window) is under the share; colour warm bulb / cool LED / blue TV; emissive 0.12 before fog, brought up by the night's post exposure.

### Stave churches (2026-12-14, `tasks/plan_20261214_stave_churches.md`)

A building with `building=church` whose name matches `stav(kirke|kyrkje)` (not `tuft` / `museum`) is a stave church
(`StaveChurches.Matches`): `Buildings.BuildSteps` hands it to `AddStaveChurch` instead of the gabled-box extrusion. Its frame is the
footprint's dominant edge direction, the candidate nearer east–west unless that is clearly the short side, east = the larger
easting (`StaveChurches.Frame`); the record for its OSM way id (`StaveChurchTable`, metres in the church frame, a source per value)
is scaled onto the footprint (`Fit`, 0.7–1.3, a log line past 15 %), else `StaveChurches.Template`. `StaveChurchMeshes` builds three
meshes in the house vertex layout (LOD 0 all, LOD 1 without dragon heads, crests, crosses, LOD 2 the silhouette), drawn under the
tile's buildings object by a LODGroup (`StaveLodHeights` 0.12 / 0.03 / 0.002) with the house material; Rally/House draws shingles
for cladding code 7 (roof or wall) and the gallery arcade for window style 3. The car meets a 4 m wall collider round the footprint
(not the dragon heads); box, ring, style and carve pad as any house. Review: `-executeMethod Rally.Editor.PreviewStaveChurches.Run
-previewStaveChurches -previewOut DIR` (a view from the reference photo's direction, an orthographic south elevation, the LODs,
stats.json); sheets beside the references in `~/rally-bake/review/stavechurch/` (reference pictures in
`~/rally-bake/raw/stavechurch-refs/`, never shipped).

### Famous landmarks (2026-12-14, `tasks/plan_20261214_landmarks.md`)

27 landmarks look like themselves (the shop of Espa Bolleland since 2026-12-27; Nidarosdomen, Akershus, Ishavskatedralen, the Opera, Holmenkollbakken, Slottet, Rådhuset,
Stortinget, Nordkapp, Lindesnes, Stavanger domkirke, Bergenhus, Stegastein, Fredriksten, Vikingskipet, Røros kirke, Vardøhus,
Domkirkeodden, The Twist, Fram/Gjøa, since 2026-12-15 Munkholmen (kastell + walls) and the Olav Tryggvason column on Torvet, and since 2026-12-17 the Vigeland installation in Frognerparken (below); Bryggen, Stiftsgården, Eidsvollsbygningen and Kristiansten restyled). `LandmarkTable.All`
holds a `LandmarkSpec` per landmark, keyed by OSM type and id (`Landmarks.TypeOf`: a bundle/Overpass polygon tagged
`type=multipolygon` is a relation), anchored at the footprint's centroid in EPSG:25833. Parts are OSM `building:part` outlines
with height, min_height, roof shape/height (copied once from the extract into `LandmarkTable.Osm.g.cs`, ODbL), corrected by hand
(Nidaros spire 87 m, colours) with a source string per record. `Buildings.BuildSteps` hands a matched
building to `AddLandmark` before the 90 × 60 m clamp and the road/fjord/cliff skips (and past the tile's house cap); each part
stands on the ground at its own centroid (walls down to the lowest corner), roofs flat / gable / hipped / pyramid / skillion /
dome / onion (any outline gets an inset roof), LODs by part size. Bespoke shapes: `Inrun` (Holmenkollen), `Hull` (Vikingskipet),
`Twist`, `Tent` (Domkirkeodden glass), `Deck` (Stegastein, heading = steepest drop), `Globe` (Nordkapp ring frame),
`Lighthouse`, `Column` (Olav Tryggvason: steps, pedestal, shaft, a plain figure-sized stand-in for the statue); ramparts along OSM city-wall lines (`LandmarkWall`, with their own collider). Rally/House draws landmark materials
by + 262144 × code: 1 glass, 2 ribbed metal, 3 an empty niche grid (statues and reliefs are artworks and are not copied). Colliders:
a 4 m wall ring round the footprint; none for The Twist and Stegastein; no carve pad for the Opera, The Twist, Holmenkollen, the
points. Review: `-executeMethod Rally.Editor.PreviewLandmarks.Run -previewLandmarks -previewOut DIR`; sheets in
`~/rally-bake/review/landmarks/` beside the references in `~/rally-bake/raw/landmark-refs/` (never shipped). Nothing about the
landmarks is fetched at run time: the shapes ship in the code, footprints come with the cached map data.

Ruins, fortresses and rest stops (2026-12-31, `tasks/plan_20261231_ruins_and_toilets.md`; `LandmarkTable.Ruins.cs`, `Buildings.Landmark.Ruins.cs`): Margaretakirken, Steinvikholm, Kongsvinger festning,
Ureddplassen. `LandmarkRuin` is a free-standing broken wall (stepped crown, arched openings; a box for the collider, its doorways are for people), `LandmarkSweep` a bent concrete plate with a frosted
glass room, `LandmarkPaving` a terrace, `LandmarkPad` levelled ground, `LandmarkWall.Hold` a rampart without measured heights: its foot is the ground outside, its crown level with the ground inside.
`LandmarkSpec.Deep`: walls go down past the lowest ground within 64 m, the largest cell the ground is drawn in (not over a road tunnel: Akershus is without).

**Akershus festning and the Royal Palace with measured heights** (2026-12-27, `tasks/plan_20261227_akershus.md`): `LandmarkSpec.Asl` = every height is metres above the sea, read in Kartverket's
1 m surface and terrain models, so nothing depends on the 8 m ground the builder samples; such a record levels no pad. Records: `LandmarkTable.Fortress.cs` (castle, ramparts, Munks tårn, Det
dobbelte batteri) and `LandmarkTable.Palace.cs` (Slottet, Slottsplassen). `Buildings.Landmark.Masonry.cs` adds `StoneTo` (rough stone below, worn plaster above; Rally/House facade use 4),
crow-stepped gables (`Steps`), `LandmarkTurn` (tower caps, spires, vanes), `LandmarkOpenings` (rows of single windows, LOD0 only) and ramparts with a foot and a crown per point
(`LandmarkWall.Foot/Crown`, `LandmarkTable.Akershus.g.cs` from `bake/measure_landmarks.py --walls`): the face stands on OSM's line with the outside on its right and leans out 1:10. Gates are still cut by
`Buildings.OpenAtRoads`. A point record can level the ground round it (`Level`), have solid parts (`LandmarkPart.Solid`) and lie on a gravel square (`Square`, `Lawns`: ground cover only,
`LandcoverSplat.RasterizeSquares`).

**Vigelandsparken** (2026-12-17, `World/VigelandPark.cs`, `tasks/plan_20261217_vigeland.md`): a point record (`LandmarkShape.Park`)
with `LandmarkSpec.Reach` 800 m, so both coarse tiles its 850 m axis crosses get it from `Landmarks.PointsIn`; each builds the
elements whose root it holds. Data in `VigelandPark.Data.g.cs` (`bake/gen_vigeland.py`, OSM 2026-12-08: gate nodes, bridge,
fountain, plateau terraces, 121 artwork nodes, 376 `natural=tree`, park footways). Drawn in `Rally/Statues` (vertex colour in sRGB,
snow on up faces by the season, bare crowns in winter): the forms as a tile mesh under a LODGroup; the paths as a near mesh put on
the drawn ground per vertex; figures, groups and trees instanced from 10 shared models within 450 m (`VigelandPark.View`). Where the
game already has a deck on the axis (the pedestrian street over the bridge) the park's deck keeps to the walks beside it. Off roads
and paths: solids on a carriageway or shoulder are dropped, trees nudged out of path strips (≤ 1.2 m) or dropped, path strips stop
at the solid forms; the `vigeland:` log line counts what is left on roads / paths (must be 0). Colliders: pillars, gatehouses,
fountain centre, Monolith, Wheel.

**Torghatten's hole** (2026-12-18, `World/Torghatten.cs`, `tasks/plan_20261217_torghatten.md`). The record is a point
(`LandmarkShape.Arch`, no collider) at the centre of OSM w231514348, the footpath through the hole; the hole runs NE–SW. The terrain is
one height per point, so it cannot hold a hole. `Torghatten.AddHoles` puts three pieces first in `TileWorld.UpdateTunnelHoles` while
the rock is in the scene and the camera is within 4 km: the hole (160 m) and a forecourt at each end. Those pieces are the
road-tunnel cut entries of `TerrainClipmap.shader` TunnelClip, with a negative top. Such an entry discards only the rounded profile
|lat / half|³ + (height over floor / top)³ < 1, from 0.25 m over a base 1 m above the floor. The rock (`Rally/Rock`, ≤ 3 500 vertices,
2 164 on the bundle's ground) is made of rings every ≤ 4 m along the axis: arch, feet and floor, plus a step face at each true mouth.
It lies 0.3 m outside the cut where the ground meets it and is pushed up to 2.4 m out by noise elsewhere. It is never inside the cut,
so there is no gap. UV0 holds the natural ground and the part. The shader draws walls and roof up to the ground + a margin that grows
a little with the clipmap ring there (`Torghatten.ClipMargin`), and the floor only where the ground is 0.3 m over it. Both faces are
drawn. The forecourts exist because the bundle's 20 m DTM smooths the mouths' cliffs into slopes: they are 1.3 × the profile and run
out to where the ground across the profile is under the floor. `TorghattenTests` checks the twin of the shader cut and the ray
probes over the clipmap's drawn rings.
Since 2026-12-18 (`tasks/plan_20261218_torghatten_dtm1.md`) the coarse tiles round the hole take Kartverket's 1 m DTM
(`Torghatten.GroundPatch`, `Resources/Rock/TorghattenGround.bytes`: 640 × 640 m at 4 m, blended over the outer 48 m), applied in
`TileWorld.OnTileData` before the edges are stitched, so the tiles that share an edge agree. The hole's mouths, length and floor come
from that ground: the cliffs stand 100 m SW and 72 m NE of the centre, and the floor rises from 124 m to 145 m. From the 16 m ring
on (~250 m), Rally/Rock draws the whole tube, because those rings smear the sharp cliffs by tens of metres.

### Nature sites: named waterfalls, sharp cliffs, lookouts, VIEW (2026-12-24, `World/Nature/`, `tasks/plan_20261223_tourist_sites.md`)
`NatureLayer` draws what lies round the camera from three tables of `NatureSites`; `GameController.Nature.cs` runs it, `&nature=0` leaves it out.

**Falls** (`NatureSites.Data.g.cs`, `bake/bake_nature.py`): 15 falls, 27 arms: OSM's river line cut between two heights, moved up to 8 m to the
lowest ground (2 m heights where we have them, else DTM 10), with its width at the lip and foot (by eye from photographs). `FallMesh`
drapes the water on the drawn ground, column by column. Where the rock falls away faster than water can, it leaves the rock on a
parabola (`Leap`), so a cliff gets a free veil and a slope a cascade, with no word about it in the table. UV0.y holds the seconds the
water has travelled: `Rally/Fall`'s streaks speed up and stretch as it falls. Mist stands where the water lands and over the white
parts, with a rainbow opposite the sun; the rock beside it is wet. A mesh is built again when the ground under it changes (coarse, then
fine tiles). No water runs over a road on the ground; under a bridge it runs on. `Core/FallFlow` gives the water (May–June 1, late winter
~0.16, more in rain; Vøringsfossen and Mardalsfossen only in their regulated season) and the ice (hard frost in the cold months). The
nearest fall sounds (`CarAudio.FallRoar`), and at Låtefossen, Langfossen and Stigfossen its spray wets the road (`_RoadWeather.x`) and rains on the car
(`Precipitation.WithSpray`), never in frost. The simple falls of `SightLayer`, calm river surfaces, stream ribbons and trees keep out of their beds.

**Cliffs** (`NatureSites.Rocks`): eight squares of DTM 10 (`Resources/Nature/Ground.bytes`, 185 KB) where the bundle's 20 m heights round
the edges off. The coarse tiles take them (`NatureGround.Override`, as Torghatten's), and `CliffMesh` draws the steep parts as rock of
their own (`Rally/Cliff`, a right-triangulated network within 2–4 m of the heights), so an edge stays sharp from the fjord. Shapes no
height map holds are built in code: Preikestolen's pulpit, Trolltunga, Kjeragbolten between its walls. No square may hold a road (the bake checks).

**Depth pull**: clipmap rings far from the camera are off the true ground by tens of metres. Falls and cliffs keep their place on the
screen but give their depth as if 3–3.5 % of the distance nearer, so the terrain's rounded edge does not cover them.

**Lookouts** (`NatureSites.Lookouts`, `LookoutBuild`): walks and platforms from OSM's lines with railings, on posts, solid within 30 m
of the car, each piece left out where it would reach a road's shoulder; three buildings by their OSM footprint, which the houses then leave out
(`DrawsHouse`). `NatureLayer.SurveyLookouts` counts solids on roads: must be 0.

**VIEW** (`NatureSites.Views`, `GameController.View.cs`): the car stands in a bay and no stage clock runs: the VIEW button or I glides the camera over the
edge for 11 s; every key or tap returns. Views further than 450 m (Preikestolen, Trolltunga, Kjeragbolten, Besseggen) are cut to through black while the
world streams round them. Pictures: `PreviewShots.Run -previewViews NAME,NAME|ALL -previewSnaps "name|lat,lon,m a.s.l.|lat,lon,m a.s.l."`.

**Saltstraumen** (`Maelstrom`, `Core/Tide`): whirlpools and foam streaks on the strait that follow the moon's half-day tide and its springs and neaps. The
rhythm is real, the hours are not from a tide table (perhaps an hour off).

### The drawn ground: rings that go over, streams and falls that lie on it (2026-12-25)
The clipmap draws the ground in seven rings (cells 2 … 128 m). Their origins move on in steps of two cells, so a strip of ground at each ring's edge changed from the coarse to the fine shape in one frame (up to 15 m by Låtefossen,
146–198 of 1000 m driven with a jump over 0.5 m in steep valleys). Since 2026-12-25 a ring's outer vertices go over to the next ring's surface: `ClipMorph` 0 at 24 cells from the camera, 1 at 29.5
(a ring reaches at least 30); nothing within 48 m of the camera goes over, so the ground at the car is the 2 m ring as before. Phones (NEAR) get `MorphMode.Off`, the rings as before; `MorphMode.Rims` (only the edge vertices meet the outside ring: no slits, strips still jump) cost 14 % GPU time there. `&morph=0`, `edge`, `full` in the address choose, to compare. At a vertex the next ring's surface is the mean of two of its vertices (`ClipParentStep`). `Shaders/DrawnGround.hlsl` holds this and `DrawnGround(xz)`: the height the
rings draw at any point, for what must lie on the ground. Users: streams and rivers (Rally/Water, `_Flow`), the map's waterfalls (Rally/Waterfall). Not the boulders (too dear on phones) nor the trees. CPU twins:
`Clipmap.Morph`, `Clipmap.DrawnAt`; survey `-previewFalls`. The outermost ring goes over to the far terrain's 256 m triangles (`FarSurface`). Cost: the outside ring is worked out in full (13 to 25 samples a vertex) only on the ring's edge, by a road and in the 2 m ring, elsewhere
with 2 samples, 4 more for the normal. The shadow pass must draw the same ground (with edges only it may leave them out past 256 m): with plain heights far off, slopes by roads lay in shadows that are not there (2026-12-25).
Only the near ground's clipmap may say which rings there are (`Clipmap.ShareView`).
**Streams**: `Water.BuildMeshes` still lays the ribbons on the tile's base heights (bounds, triggers); the vertex shader sets the height again: flat across, but no higher than the ground on the downhill side, never over
its cap under a road (the vertex normal carries the way from the middle and the cap). Drawn to 1.3 km (rivers from 5 m wide: 3.5 km). Where it is steeper than ~20° the water turns white. A 16 m cell of a sloped river area
that falls more than 24° is drawn with the streams (`SteepCell`). Only where water runs into it from above (`Water.FallingWater`): the map's outline laps up
the rock beside a river too; and none that is joined to a named fall's bed (`NatureSites.SameFallM`).
**Waterfalls**: `SightRules.FallLine` finds the line (the mapped way, the nearest stream within 30 m, or the baked bearing), downhill, from the lip to the pool; under 3 m of drop there is none.
From the 16 m triangles on, a point on a road's own band looks half way to its neighbours for a lower road beside it (`Clipmap.BandGives`); `&farbands=0` in a link leaves only these look-ups out, to compare the frame time.

### Flagpoles and flag days (2026-12-12, `tasks/plan_20261212_flagpoles.md`)
About one detached house, farmhouse or cabin in ten has a flagpole in the yard; on Norway's official flag days the flag flies.
- **Who** (`World/Flagpoles.WantsPole`): 10 % of `HouseKind` Detached, Farmhouse and Cabin by a salted hash of the OSM id
  (never terraced rows, blocks, offices, shops, industry, barns, sheds, churches); fixed, so a friends room, a reload and a
  baked track see the same poles (`FlagpolesTests` pins the first ids).
- **Where** (`Flagpoles.Place`, after the Christmas spruces in `Buildings.Build`): tried at a front corner (±35° off the
  direction to the nearest road), then round the house in 30° steps; 3–10 m from the outline box (farms up to 14 m) and at
  least the flag's length + 0.5 m from its own house and from every other building box of the tile (sheds and garages
  too), clear of a road's shoulder by 2 m (driveways are service roads), of a garden spruce's crown by 1 m and of another
  pole's flag; slope ≤ 0.35, ground ≥ 0.8 m (not in water), not within 15 m of the tile's edge (the next tile's houses are
  unknown). A house without such a spot gets none (~90 % find one on suburban plots). The overlay log names the first few:
  `N flagpoles (M houses want one), first at (pole / nearest road)`.
- **Look** (`Resources/Flagpole/Flagpole.shader`, one mesh per tile, a child of the houses object, no reveal of its own —
  houses have none): a white tapered hexagonal pole 6–8 m (farms 8–12 m, 5.5 → 3.5 cm), a gilded knob; put on the drawn
  ground in the vertex shader (TerrainGround.hlsl, like the spruces). A collider of thin square prisms (8 cm half side)
  on a child on layer Props, so the car hits a pole.
- **The flag**: 0.3 × the pole's height long, 22:16, red #BA0C2F with a white-edged blue #00205B cross (6:1:2:1:12 lengthwise,
  6:1:2:1:6 across), drawn from the cloth's UV with a screen-width anti-aliased edge (no texture). The vertex shader lays the
  13 × 5 grid out from the pole's top downwind (`_RallyWind`, Foliage.hlsl `RallyGust`): nearly level in a breeze, slack
  and drooping in a calm, a travelling wave from hoist to fly, faster in more wind; both sides lit (thin cloth lets some
  light through). With `_FlagUp` = 0 the cloth collapses to a point at the top: the pole is bare. Never half-mast.
- **When** (`Core/FlagDays`, pure, tested; regjeringen.no "Norges flagg", checked 2026-12-12): 1 Jan, 21 Jan, 6 Feb
  (Samefolkets dag), 21 Feb, 1 May, 8 May, 17 May, 7 Jun, 4 Jul, 20 Jul, 29 Jul (Olsok), 19 Aug, 25 Dec, 1. påskedag and
  1. pinsedag (Gregorian computus) and the Storting election days (set by the government each time, a Monday in
  September: only the known 2013–2025 dates; add the next when it is set). A hearing of 19 Oct 2026 proposes dropping
  21 Feb after the change of monarch (`FlagDays.KingHaraldDay`). Hours: up at 08:00 (March–October) / 09:00
  (November–February), down at sunset (the sun's centre at −0.833°, `SunPosition`, the first sunset after the up time,
  to the half minute) but at the latest 21:00; Nordland, Troms and Finnmark (latitude ≥ 64.95°) November–February
  10:00–15:00, which covers the polar night; midnight sun: 21:00. By the game clock (`SkyAndTime.Utc` → Oslo time, the TIME
  picker's date and hour) at the start point; cached per date and 0.05°. `GameController` calls `Flagpoles.Sync` every
  frame (it sets `_FlagUp` only on a change). `&flag=1` / `&flag=0` force it, `&poles=0` creates no poles (A/B).
- **Cost**: a pole is 85 vertices (shaft 14, knob 6, cloth 13 × 5) and 8 collider vertices; one draw (+ shadow, depth) per
  house tile. Lillehammer's 32 tiles hold 572 poles (582 wanted, 3.5 % of 16 463 houses, at most 97 a tile), Oslo's 35 tiles
  2 671 (at most 231 a tile, ~20 000 vertices). Frame time and heap A/B (`&poles=0` vs `&flag=1`, ABBA, headless Chrome on the
  shared GTX 1060 with 8–9 Unity jobs running) showed no difference beyond run-to-run noise (Lillehammer mean 20.1 / 24.6 vs
  20.4 / 21.3 ms, heap 1.65 / 1.66 vs 1.68 / 1.65 GB; Oslo Tullinløkka mean 19.2 / 28.0 vs 32.3 / 23.9 ms, heap 3.81 / 3.50 vs
  3.44 / 3.46 GB): not resolvable on that machine. Being one small draw per tile it is not on the QUALITY ladder.

### Christmas lights (2026-12-11, `tasks/plan_20261211_christmas_lights.md`)
In the Norwegian Christmas season, after dark, some homes show lights in their windows and a few gardens a lit spruce.
- **Season** (`Core/ChristmasSeason`, pure, tested): 0 before the first Sunday of Advent (the Sunday 27 Nov – 3 Dec), half
  of the decorations up on it, all by Lucia (13 Dec), all to Epiphany (helligtrekongersdag, 6 Jan), none after
  tjugendedagen (13 Jan). Each house, window and tree has its own rank, so streets fill and empty gradually. They burn only
  after dark: `WindowLights.Darkness` (the lit windows' exposure gate, 0 above EV 10.5, 1 under EV 8), each light at its
  own point of the dusk. `SkyAndTime` sets the global `_Xmas` = (season, darkness). `&xmas=1` forces the season whatever
  the date, `&xmas=0` turns it off (the A/B for frame time).
- **Windows** (`Rally/House`): `ChristmasDecor.WindowVariant` (OSM id) puts a variant into the wall code (+2048 × v): 20 %
  of houses (detached, terraced, farmhouses; v 1–3) and every apartment block (v 4–7); offices, shops, barns, sheds,
  cabins and churches none. In a decorated house about one window in 4.5 holds a light, in a block one in 14 (each flat
  is a home). Either an **adventsstake** (seven warm bulbs rising to the middle on a triangle bridge on the sill) or, in
  35 %, an **adventsstjerne** (a five-point paper star hanging high, brightest at its heart); the room light behind dims.
  Each bulb is a Gaussian that widens with the pixel and keeps its energy, so far away the stake is a soft warm smudge,
  not shimmer. No geometry; the branch runs only for decorated windows.
- **Garden spruces** (`World/ChristmasDecor`, `Resources/GardenSpruce`): 8 % of detached houses and farmhouses want one;
  `PlaceSpruces` tries towards the nearest road first (a front garden, seen from the car), then round the house: the trunk
  3–10 m from the house's outline box, the crown clear of other house boxes by 1 m and of a road's shoulder by 1.5 m
  (driveways are service roads), slope under 0.35, not in the fjord, not within 15 m of the tile's edge (the next tile's
  houses are unknown there). 2–4 m tall, five whorl skirts; one mesh per tile, a child of the houses object, put on the drawn
  ground in the vertex shader (TerrainGround.hlsl, like the verge plants), active only in the season
  (`ChristmasDecor.Sync`, every frame). Bulbs are drawn in `Rally/GardenSpruce`'s fragment shader (a jittered grid over the
  skirts, warm white, coloured on a quarter of the trees, a slow slight twinkle; an even glow when the bulbs are under a
  few pixels); `Rally/GardenSprucePool` (submesh 1, Transparent−50, additive like the street lights' pools) puts a warm
  pool on the ground under each. Unlit and standing by day in the season, gone outside it. No colliders (they stand in
  gardens). The overlay log names the first few (`N garden spruces (Christmas season), first at (tree / nearest road)`).
- **Cost**: a tree is 259 vertices (trunk, five skirts, pool); Lillehammer's tiles hold 1–81 spruces (60 in the town tile),
  so at most ~21 000 vertices and two draws (plus one shadow draw) per visible house tile, none outside the season. The
  window branch runs only on decorated windows' pixels (seven Gaussians). A frame-time A/B (`&xmas=0`, ABBA, 3200×1800 at
  Lillehammer 15 Dec 18:00) could not resolve it on the agents' shared GTX 1060 (GPU at 67–99 %, medians 100–150 ms
  swinging with the other loads; the season-on runs were not slower).

### Landscape look (2026-12-10, `tasks/landscape_look_20261210.md`)

Shader-only changes (no new pass, no new texture; gameplay ground unchanged):

- **Water** (`Rally/Water`, `Settings/Lake|Sea|River.mat`): Norwegian colours (lakes dark green-brown, the sea and fjords
  deep green-blue; was turquoise), the body lit by the sun and the ambient probe (it used a fixed 0.35 and stayed bright
  at dusk), Schlick Fresnel (`_Fresnel` 5), thinner shore foam (`_FoamDepth` 0.2 on lakes and the sea). The reflection is
  the live scene instead of the baked noon cubemap: the sky from the scene fog colour at the horizon to a deeper zenith
  (`unity_FogColor`, so dusk, night and overcast follow `SkyAndTime`), and the **land around the water** found by
  marching the reflected ray over the coarse heightmap (`TerrainGround.hlsl` tables; 15 steps ×1.62 from 4 m to ~3.4 km,
  only where the Fresnel term is over 4 %, dithered per pixel, secant-refined, a near miss counted in part so ridges
  mirror with a soft edge): a dark shore green turning to grey rock with height, the season's snow, lit like the terrain
  and fogged over half the reflected path (the full scene fog made the mirrored mountains the colour of the sky).
  Cost: water pixels only, ≤ 30 texture fetches each (the march stops where no tile is loaded); A/B `&bench` on a
  water-filled view (Oslofjord) +11 ms on a GPU saturated by other work, town and fjord within noise (task file).
- **Terrain sky visibility** (`Rally/TerrainClipmap` vertex): in 8 directions the highest rise above the point's tangent
  plane at 24, 96 and 384 m → the occluded share of a cosine-weighted sky (sin² of the horizon angle); it scales the
  ambient. Valley floors, gullies, the foot of a cliff and fjord shores get less sky light; even slopes and ridges keep it.
  24 height fetches per vertex (~25k vertices), nothing per pixel; the same world point gets the same value on every ring.
- **Far forest canopy** (fragment): fading in from 450 m to the trees' 900 m draw distance and on beyond, the ground under
  forest takes a canopy tone (spruce / pine dark blue-green, birch lighter, mottled by stands) by the crown cover the scatter places trees from
  (`GroundCrown` = the cover texture's G, `LandcoverSplat.Decode`, ×2: from afar half-closed crowns hide the ground). Far forested hills read as forest and the tree mass
  does not end at a line. Off under season snow (the winter far-forest tone takes over).
- **Rock faces**: dark water streaks down steep rock (value noise stretched along the height, projected on the two
  vertical world planes and blended by the normal); a fjord wall is no longer one even grey.
- **Heath**: the heather layer two thirds of the way to an olive of the same brightness (it read as burnt moorland).
- **Meadow** (2026-12-12, scenery plan Phase E; `TerrainClipmap`, grass and, at half strength, fields; not on the verge
  terrace, not under snow): moisture patches of 32–64 m (lush, darker green where wet, straw-olive where dry, brown-olive sedge
  toward a bog), rare 10–20 m stony patches (grey stones of ~0.5 m in bare soil within 140 m, a soil tint beyond), and tussocks:
  a 1 m + 0.5 m value-noise bump field in the detail normal (analytic gradient, `VergeNoiseGrad`, within 90 m) with lighter
  tops and darker hollows. All in UTM-anchored noise (no texture, nothing moves on a rebase).

### Wind on the water (2026-12-23, `tasks/plan_20261223_wind_and_trout.md`)

`Rally/Water` until then named a ripple normal map that no material had (Unity's flat `bump`): every water was a plane mirror, which is why
the sea needed its own fixed roughness (2026-12-22). Now:

- **Ripples**: one 128 × 128 RGBA texture with mips (87 KB) made in code at start (`World/WaterRipples`): a seamless sum of 40 waves spread round
  downwind; slopes along and across the wind and the height, of unit variance. Sampled in the wind's frame at 1.7, 8.3 and 43 m a tile,
  each running downwind at its waves' speed.
- **The wind at a pixel** (`WaterWind`): the trees' gust field × the lake's size (UV.y of the lake mesh, `Water.SizeM`: a 100 m tarn gets 2/3) ×
  the lee: the ground at four distances upwind (40–270 m, moved a little by the gust) on the 8 m tiles, land 8 m higher for its trees, shelters to
  ~15 times its height, down to a quarter.
- **Roughness** `sigma` (the spread of the slopes, after Cox and Munk 1954: 0.055 + 0.0165 u, from u ≈ 1.3–2.6 m/s): below it the patch is a mirror, so in
  light air the gust field draws cat's paws. Rough water reflects less (N·V widened by sigma: a third at a low angle instead of 90 %) and higher
  in the sky, mirrors the land softer (a wider cone in the march) and spreads the sun's disc into glitter. The sea never goes under u = 2.2.
- **Whitecaps** from u ≈ 6.5 (Monahan and O'Muircheartaigh 1980: about 0.5 % at 8 m/s, 2 % at 12) on lakes wider than ~300 m and the sea, where the
  crests of the two larger wave tiles meet.
- **A calm lake** skips all of it (one uniform test): a flat mirror with millimetre-high undulations.
- **The mirror**: from 30 m out the march adds the woods to the 8 m ground where the cover texture has crowns (tops of 6–15 m; read only when the ray is
  within a tree's height of the ground) and goes on over the far terrain past the loaded tiles, to ~9 km. A ridge between two samples is found by halving the
  step (still water only). By day under an open sky the sky comes from the atmosphere's table (`WaterSky`) with the broken deck's clouds
  (`WaterClouds`) instead of one gradient from the fog colour.
- **Depth**: a lake's bed is the height model's water surface lowered by 0.5 m (`Water.LowerBeds`), so that deep counts as unknown = deep (as the sea's did).
- **Rivers** keep their flow: the same ripples running along the ribbon, whatever the wind.
- **Cost**: as the old water within 0.4 ms in every wind (GTX 1060, 1080p, a view full of water; the plan's review): the reflection march is the dear part and gets
  shorter on rough water (steps × 2.1 instead of × 1.72).
- Known limits: waves are drawn in the shading only (no moving geometry on lakes, no breakers at the shore); the lee does not know each tree; the
  gusts' places are each player's own, the wind's strength and direction are the room's.

## WebGL 2 (no compute) path

Chrome without WebGPU runs the build on WebGL 2 = GLES 3.0: no compute shaders, no SSBOs (StructuredBuffer), no
`#pragma target 4.5` (that is GLES 3.1 to Unity's GLES3 backend, so such a SubShader is "not supported on this GPU").
`Rally.Core.GpuCaps.Compute` is the one switch; every buffer and dispatch is gated on it (2026-11-16):

| | WebGPU / desktop (`GpuCaps.Compute`) | WebGL 2 fallback |
| --- | --- | --- |
| Tile tables `_CoarseSlices` / `_FineSlices` | dim × dim RFloat `Texture2D`, `LOAD_TEXTURE2D_LOD` in the vertex shader (both paths; `TileTable`) | same |
| Blending the 32-bit float heights | the device's filter with `float32-filterable`, else by hand (heights and carve masks) | the device's filter with `OES_texture_float_linear`, else by hand (heights; the masks are 8-bit): `GpuCaps.BlendsFloat`, `_HeightsByHand`, `AtlasHeight` / `AtlasMask`. Never read `_HeightsCoarse` / `_HeightsFine` with a plain filtered sample |
| Height / mask atlas | random-write RenderTexture arrays, `Carve.compute`, `AsyncGPUReadback` into the `HeightGrid` | RenderTexture arrays (`TileAtlas.BlitSlices`, also base, splat and cover); `CpuCarver` runs the Burst `CarveJob` on the grid and `TerrainTile.UploadHeights` blits the slice from its staging texture |
| Trees | `Scatter.compute` → instance buffer, GPU cull, `RenderMeshIndirect` (`_RALLY_INDIRECT`) | `ScatterJob` (Burst) → `RenderMeshInstanced` per (species, LOD) bucket from CPU-culled matrices; tint = position hash, snow from `_TreeSnowLine` |
| Car dents | `_Impacts` StructuredBuffer in `Rally/CarBody` | `CarDamageVisual` rewrites the mesh vertices |
| Shaders | `Rally/Tree`, `Rally/CarBody`: first SubShader, target 4.5 (`exclude_renderers gles3`) | second SubShader, target 3.5; `Rally/TerrainClipmap`, `Rally/Water` are target 3.5; `Rally/CRT` (default target) now derives its Bayer threshold arithmetically instead of indexing a const array, which some WebGL GLSL compilers reject with the same "not supported" message |

Checks: `SceneSmokeTests.DrivesOnTheNoComputeFallbackPath` sets `GpuCaps.ForceNoCompute` and drives the scene through the
fallback C# (the editor GPU still compiles the high-target shaders); `Rally → Build Web (WebGL 2 only, diagnostic)`
(`-executeMethod Rally.Editor.BuildWeb.BuildWebGL2Only`, output `Build/WebGL2`) builds with OpenGLES3 as the only API so the
log lists any shader that fails for GLES 3.0. Where `SystemInfo.copyTextureSupport` is `None` (WebGL 2) a slice goes up as a
`Graphics.Blit` of its staging texture into the render-texture array's slice with `Hidden/Rally/SliceCopy`
(`World/Resources/Atlas`: a full-precision texel fetch of the fragment's own pixel; Unity's default blit material moved the
terrain and its splat visibly — snow fields drawn as rock and lake water showing through on Sognefjellet): `Texture2DArray.Apply` re-sent
every slice (25 MB per coarse heights upload, ~100 MB per tile with its re-carves; 2026-12-09). Known cost of the fallback:
the carve and scatter run on the main thread (Burst, one tile per frame).

### Road signs (2026-11-19, fixed 2026-11-22)
- **Data:** `NvdbSource.FetchSigns(tile bounds)` — NVDB v4 type 96 Skiltplate (code e.g. `362.50`, `906V`, `713.H`, text,
  size, "Ansiktsside", sideposisjon, Plasseringskode = place on the post, point) and 105 Fartsgrense (polylines), every page through the GeoCache (`nvdb`).
  `GameController.FetchFeatures` asks it with the roads; `PlaceSigns` runs when the tile's roads are registered.
- **Placement (`SignPlacement`):** plates inside the tile, within 25 m of a road (`IRoadQuery.Nearest`); plates on one NVDB
  point share a post. The post stands `FlatHalf + 0.9 m` from the centre line (in the carve's flat apron), or at the real
  distance up to 2.5 m further, at the real position along the road. NVDB gives the plates of *both* sides of the road one
  point: a post is the plates at one point with one NVDB side; a second side at the same point stands across the road. Face direction: the metering direction is the OSM
  tangent when NVDB's side matches the plate's real side, else its reverse; "Trafikk i metreringsretning" faces against
  it, "mot" with it, "Parallelt mot/fra veg" across the road; unknown → right-hand rule. Stack order: NVDB's
  Plasseringskode (lowest on top) when every plate of the post has one, else the order NVDB's ordered posts have
  (`SignPlacement.Rank`: 729 street name, 1xx warnings, 202/204, 3xx prohibitions and speed limits, 206/208 priority road,
  4xx, 5xx, 6xx, 7xx, 9xx; it matches 1946 of 2007 ordered posts in Lillehammer, Drammen and Hitra, the old 2xx-first rule
  1636), each 8xx plate under the first main sign facing its way. Zone signs (366/368) show the number on the plate, else the lowest
  NVDB limit within 15 m (`ZoneKmhAt`). `SpeedChangePlates` adds a 362 for each direction
  where two speed-limit polylines meet with different limits and no real speed plate stands within 40 m.
- **Faces (`SignCatalog`, `SignCanvas`, `SignFont`, `SignAtlas`):** designs in millimetres of the real "middels" plates
  (Liten ⅔, Stor 4⁄3); shapes as signed distances (exact anti-aliasing); text from `Resources/Signs/SignFont.ttf` (DejaVu
  Sans Condensed Bold, Bitstream Vera licence) via `FontAsset.CreateFontAsset` (dynamic SDF, CPU-readable, works in the
  player). A face is painted once per design key and size (`SignAtlas.KeyOf`: the plate maps its millimetres onto the cell
  at 0.32 px/mm, so Liten, Middels and Stor are three cells) into a 2048² RGBA32 page (0.32 px/mm, 6 px gutter in the plate's edge
  colour, mips, 8× aniso) and shared; pages whose faces are all unused are recycled; at most 6 pages.
- **Mesh (`SignMesh`) and layer (`SignLayer`):** meshes of up to 128 neighbouring posts per tile, built when the car is
  within 1 km of the tile and its faces are painted (faces in 8-row bands, ≤ 4 ms of painting per frame, one mesh step per
  frame), destroyed beyond 1.5 km; posts are reseated only where `TileWorld.GroundChanged` reports new ground, and only the
  moved post's mesh is rebuilt. 8-sided posts (Ø 60 / 80 mm,
  sunk 0.5 m, dark cap), plates cut to their outline with face, aluminium back (or a second face when two-sided), rim and
  clamp brackets; lowest plate edge 1.5 m (0.6 m for marker-only posts), plates stacked from the top in levels (the
  Plasseringskode, or each face's order): plates back to back share a level, 6 cm apart, the post ends 2 cm over the top
  plate. Post feet from `TileWorld.HeightAt` (the car's ground); 24 feet per frame are compared with the ground in turn, and a
  tile whose foot is more than 5 cm off (roads graded again, a finer DTM) is built again (`SignLayer.Reseat`). Capsules from `PropColliderPool` for posts within 35 m. Shader `Rally/Sign` (Resources, so the build includes
  it): face texel or vertex colour, Lambert + SH, retroreflective lobe towards the sun, metal highlight, grime noise,
  shadow caster and depth passes.
- **Text:** NVDB's Tekst markup is read, not printed: @…@ symbols dropped (text between @ kept as a line), "@@" a line
  break, road numbers after / inside a 723 symbol or between $ / ¤ become shields, placeholders ("???", "xxxx") are not
  printed; limit plates read "6t" / "Høyde 4,4 meter" as "6 t" / "4,4 m".
- **Not drawn:** codes without a design (701/703/709 junction boards, 725 distance boards, 600/635 service boards, 75x cycle
  routes, U722 local signposting, 914 tunnel markers …); they are counted as "without a design" in the overlay log. 88 %
  of the 74 549 plates in the editor's cache have a design (was 76 %).
- **Survey tools:** `-executeMethod Rally.Editor.SignFacesSheet.Survey -signSurvey DIR` (every cached plate through the
  catalogue: plates.tsv and a face PNG per design); `-executeMethod Rally.Editor.SignFacesSheet.Plates -signSheet out.png`
  (every `SignCatalog.Samples` design in the three sizes through one atlas and `SignMesh`, as the game draws them, and
  out.txt with each plate's UV rectangle against its cell); `PreviewShots -previewSigns` (posts vs the ground, the busiest
  posts shot; `-previewSignAt "LAT,LON;…"` shoots the post nearest each point from each of its faces instead).

### Street lights (2026-11-22)
- **Data:** `NvdbSource.FetchLights(tile bounds + 40 m)` — NVDB v4 type 87 Belysningspunkt (point; 1874 Plassering, 1883
  Avstand fra vegkant, 1272 Bruksområde), 181 Lysmast (1338 Mastelengde synlig, 3895 Utligger, 10020 Utliggerarmens lengde;
  joined to its 87 by `relasjoner.foreldre`, else by position ≤ 0.5 m) and 86 Belysningsstrekning (line; 1714 Avstand
  innbyrdes, 1271 Bruksområde), `inkluder=geometri,egenskaper,relasjoner`, every page through the GeoCache (`nvdb`).
  Unreachable NVDB: no lights, a warning, never an error. Offline: `FakeSources.Lights` (a lit stretch + two masts per chunk).
  OSM `highway=street_lamp` is not used: the Overpass query asks for ways only.
- **Placement (`LightPlacement`):** a point stands at its place along the nearest ground road within 20 m, on its side,
  1 m (Avstand fra vegkant) beyond the road's flat band (carriageway + shoulder) or at its real distance up to 3 m further.
  A lit stretch gets a post every Avstand innbyrdes (default 40 m) on its right in its digitising direction, where no
  registered point is within half the spacing (tunnel stretches excepted). Dropped: lamps not on a mast (wall, rail, roof),
  points nearer a bridge deck or tunnel than a ground road, feet on any road's flat band, on a deck or in a tube
  (`TileWorld.TunnelAt`). Mast height from Mastelengde, else 10 m on two-lane roads and 8 m on the others; arm from Utligger
  (2 m without a length), else a 0.4 m bracket.
- **Mesh (`LightMesh`) and layer (`LightLayer`):** one mesh per tile built within 1 km of the car (one per frame), dropped
  beyond 1.5 km; Rally/Tunnel material (vertex colours: galvanised tapered mast Ø 180 → 100 mm sunk 0.5 m, arm rising 12 %,
  flat light grey LED head, warm emissive underside). Feet from `TileWorld.HeightAt`; a regrade of a tile's roads rebuilds
  the meshes over it (`Invalidate`). Capsules from `PropColliderPool` for masts within 35 m, also at once on a car placement.
- **At night (2026-12-09, plan_20261209 §2.3):** `LampSwitch` (pure) is the photocell: dark when the apparent sun is under
  −0.5° or `SceneState.Current.ExposureEv` < 8 (a clear sky about +0.7°; an overcast sky, whose exposure is lower, earlier;
  Tromsø's polar-night noon on, its midnight sun off). `LightLayer.UpdateGlow` runs the global glow `_StreetLampGlow` 0 → 1
  over 20 s of real time (and back at dawn), at once when the sun jumps more than 0.5° in a frame (TIME menu, a new stage);
  each mast switches at its own point of that run (`LampSwitch.MastAt`, a hash of its foot, in UV0.y of the head and UV0.z of
  its pool; a 1 s LED fade). The layer uses its own copy of the Rally/Tunnel material with `_StreetLamp` = 1: the LED panel is
  lit like the world by day (dull grey-white) and glows 4000 K warm white (`_StreetLampColor` × `_LampGlow`) at night; the
  tunnels', signals' and gate's lamps keep `_StreetLamp` = 0 and stay lit. **Light pools** (`LightMesh.BuildPools`,
  `Resources/Lights/LightPool.shader`): no real lights (WebGL forward: each is per-pixel cost); per mast an ellipse 1.1 ×
  mast height along the road and 0.65 × across, centred 1 m roadwards of the head, a 5 × 5 grid with every vertex 4 cm over
  `TileWorld.HeightAt` (the drawn ribbon with its slope, bank and crown), drawn with `Offset -2,-2` over the road's `-1,-1`.
  Additive (`Blend One One`): 0.05 (linear, before the night's post exposure) × (1 − r²)² × the mast's glow in 4000 K white,
  faded with the fog; all its maths is bounded (no divide, pow or normalize: no NaN to bloom). A multiplying blend (surface ×
  (1 + light)) left the pools invisible, the night road under them being nearly black. One extra mesh and draw per
  tile, its GameObject inactive while the glow is 0 (no draw by day). Bloom makes the heads' halo.

### Traffic signals (2026-11-23)
- **Data:** `NvdbSource.FetchSignals(tile bounds + 60 m)` (`Geo/Signs/NvdbSignals.cs`) — NVDB v4 type 89 Signalanlegg
  (1273 Bruksområde, 7570 Navn; point or short line), 90 Signalpunkt (point; 1875 Oppsettingsutstyr) and 91 Signalhode
  (1147 Type, 1958 Antall lamper; its point's coordinates), `inkluder=geometri,egenskaper,relasjoner`, pages through the
  GeoCache (`nvdb`); own overlay lane "NVDB traffic signals" (`OverlayData.Signals`, NVDB pause, "waiting: NVDB signals n").
  Heads join their point by `relasjoner.foreldre`, points their plant by either side of the relation. Head kinds from the
  code in the Type: 1080 main, 1082.1/.2/.3 arrows, 1084 bicycle, 1086 pedestrian, 1090 lane (not drawn), 1094 red
  stop-flash, 1098 amber flash; retired "Utgår_Pilsignal" as main. "Retning" is set on almost no head (2 of 800 in
  Drammen) and is not used. No timing exists in NVDB. OSM `highway=traffic_signals` is not used (the Overpass road query
  asks for ways only, and changing it would refetch every cached road).
- **Survey (2026-11-23):** Drammen 67 plants (31 junctions, 19 crossings, 12 tunnels …), 508 points, 800 heads; Oslo 511
  plants (198 junctions, 114 crossings, 11 lane-signal plants …), 4 112 points (2 790 without a plant, mostly lane signals
  on E-road gantries and in tunnels), 3 608 heads (1 301 lane signals, 589 main, 475 pedestrian, 169 red flash). Oslo's
  municipal plants: 327 of ~390 have no points or heads.
- **Placement (`Signals/SignalPlacement`):** a plant belongs to the tile its centre is in (the mean of its points, else of
  its geometry); a point without a plant within 30 m (`AdoptReach`) of a cycling plant registered without points belongs to
  the nearest such plant, the rest within 40 m of each other form one. **Controllers (2026-12-12):** cycling plants and
  point clusters whose centres are within 30 m (`JoinRadius`, single linkage) run as one: id = the lowest registered plant
  id (else the cluster's), one offset, one pair of groups, poles made up only when none of them has points; a plant of one
  pole faces its heads towards the controller's centre, a plant of several towards its own. Survey of the whole register
  (raw pages 2026-12-07): 11 382 of 26 074 points have no plant, 1 358 plants no points; of 2 387 cycling plants as placed
  before, 809 pairs lay < 15 m apart (one junction in pieces, each with its own offset: Trondheim Olav Tryggvasons gate,
  Oslo Kvadraturen, 23 one-head plants at Hafstadvegen in Førde). Kind: Tunnel / Jernbane / Utrykningsstasjon /
  Bru / Ferjekai → dark; a main, arrow, bicycle or pedestrian head → cycling; only red flash → dark; amber flash →
  flashing amber; lane signals only → not drawn. A pole stays where NVDB has it unless that is on a ground road's flat band
  (carriageway + shoulder): then it moves straight out to 0.6 m beyond it (up to 3 times for corners); none beyond 25 m of a
  road, none in a tunnel (`TileWorld.TunnelAt`). Gantry / half gantry / hung / wire mounts get an arm reaching over the
  near lane. Vehicle heads face the traffic approaching the plant's centre along the pole's nearest road (pole more than
  5 m from the centre along it), else (and at a pedestrian crossing) the traffic that keeps right past the pole; a
  pedestrian head faces across the road. Stop line: across that road through the centre-line point beside the pole,
  flat half width + 0.5 m to each side. Groups (`GroupAxes`): the stop lines' axes (a direction and its opposite are one,
  as doubled angles) split at the two widest gaps into two groups (one when all lie within 45°), group 0 the first line's;
  lines and vehicle heads take the nearest group axis; a pedestrian head the group other than its pole's vehicle heads
  (without any, other than the road beside it). A cycling plant without points gets one pole per road arm found every 10° at 16 m round its centre
  (a road running towards the centre), 12 m out (6 m at a crossing), on the right of the approaching traffic, with a main
  head (and a pedestrian head at a crossing). Points registered without heads get the plant kind's usual heads.
- **Cycle (`Signals/SignalCycle`):** per controller offset from its id (hash, 0–50 s): red+amber 1.5 s, green 18 s, amber
  3 s, red to 50 s; group 1 half a cycle later (2.5 s all-red). Flashing heads 0.5 s on / 0.5 s off (two-lamp red flash
  alternates). Dark plants show nothing unless `TrafficPlant.Flashing` / `SignalCycle.FlashAllDark`.
- **Mesh and layer (`SignalMesh`, `SignalLayer`):** per tile within 800 m of the car (one per frame; dropped beyond
  1.2 km) a body mesh (pole Ø 110 mm 3.6 m, gantry pole 6.2 m with arm; black 0.32 × 0.22 m housings, heads at 2.4 m,
  pedestrian heads at 1.75 m) and a lamp mesh (200 mm discs, arrow shapes on arrow heads), Rally/Tunnel material (lit
  lamps vertex alpha 1 = emissive). Every 0.1 s the lamps are set to their head's state; the colours are uploaded only
  when one changed. Pole capsules from `PropColliderPool` within 35 m (also on a car placement). Rebuilt over a regrade.
- **Red-light rule (`Signals/RedLightWatch`, `GameController.CheckRedLights`):** the car's step between frames against the
  stop lines of the plants within 80 m; see unity/README.md "Traffic lights" for the rule; +10 s via `GameFlow.OnRedLight`.
- **Offline:** `FakeSources.Signals` puts a signalled pedestrian crossing on the fake road 1200 m into each chunk.

### Roadworks (2026-12-25)
- **Sources of the rules:** Statens vegvesen, Håndbok N301 Arbeid på og ved veg (2012 edition, PDF): plan 2.03 (p. 158–159: distances 200 / 125–150 / 25–50 m, lane ≥ 3.5 m), 2.6.4 (one lane at most 3.5 m on a road of 6 m), 3.1.1.3 (yellow-green ground), 3.2.7 fig. 3.2.8
  (boards or cones at most 6 m apart at 50 km/h), 3.4.3 (shuttle lights: at most 60 km/h, 6 %, no junctions, sight 80 / 110 m, clearing time fig. 3.4.2, green and cycle fig. 3.4.3), 3.6.2.1 (no yellow flashers on the trailer beside working lights: ours are
  dark). Statens vegvesen's course sheet on shuttle lights (August 2026) has the same rules of thumb. The edition in force, N301:2024, is only on a page we could not read by machine: check the numbers against it when somebody has it open.
- **Site frame (`RoadworksSite`):** an axis on the road's centre line, the way the closed lane is driven, 5 m samples 200 m past both ends; `S` 0 at the works' start, `Lat` to the right. Free lane = 3.5 m from the left edge. `Over(s)` 0–1 leads a driver over (24 m) and back
  (25 m): the same line for traffic (`TrafficSim.Round`), the arrow and the race cars (`PathBuffer.Narrow`). `Closed(p)` is learner mode's kerb.
- **Which tile (`RoadworksRules.TileHasSite`):** a hash of (tile, week) that is the lowest of its 3 × 3 tiles, and a second one under the month's share. No road data in it, so phones (small road regions) and PCs agree.
- **Which place (`RoadworksPlanner`):** one candidate per road and 40 m map square, 200 m inside the tile, in seeded order weighted by road class (trunk and primary 3, secondary 2, tertiary 1); up to 80 are tried, one per step of the frame's work budget. The log says why none
  would do. Measured round Stange (41 tiles): 23 have a place, 86 of 179 km of roads down to tertiary are fit; with one tile in nine chosen that is a site per 34 km of such road in summer, per 200–300 km in
  winter. Round Alvdal, with more junctions, about half as many. Planning 13 ms a tile in the editor, 57 ms at worst, cut into steps.
- **Lights:** two `TrafficPlant`s (one per end, `Use` "Vegarbeid") with a `SignalTiming` of their own, set into `SignalLayer` under fine tile keys (NVDB's plants come under coarse ones), so everything that asks for plants gets them. Signs likewise in `SignLayer`.
- **Traffic (`TrafficSim.Works`):** a speed cap from the line on, a stop at the line while `inLane` has somebody coming, no spawning within 120 m, and a vehicle hit between the lights drives on after 20 s. An obstacle ahead is judged against the line round the works. Proven by an hour of simulated traffic
  each on three sites: about 200 vehicles each way, none meeting (`RoadworksTrafficTests`).
- **Drawn (`RoadworksView`):** one vertex-coloured mesh (Rally/Tunnel) for all that stands still, one in the sign atlas' material (one sheet, `SignCatalog.WorksSheet`: 906 left and right, cone, 930 fields) for boards and cones, three small meshes for the digger's house and arm. A thing that is hit has its
  corners in the mesh drawn together and flies as an object. The dug-up strip lies 3 cm over the asphalt: no hole. Within 900 m (450 m on the phone budget), boards, cones and arm within 320 m (180 m); shadows by QUALITY. Built again when the ground under it moved by more than 2 cm.
- **Tools:** `-previewWorks` with `&works=400`: the survey (`in_free_lane`, `posts_on_road`: both must be 0; how many tiles have a place, planning time) and 21 pictures. FrameProbe `.works`.

### Speed cameras (2026-11-23)

- **Data** (`Geo/Signs/NvdbSpeedCameras.cs`): per coarse tile NVDB 162 ATK-punkt and 823 Streknings-ATK
  (`inkluder=geometri,egenskaper,lokasjon,relasjoner`, GeoCache kind "nvdb"); the system's own lane
  (`SpeedCameraSystem.Ask`: NVDB pause shared with the other NVDB data, retry every 45 s, "NVDB speed cameras" in the
  waiting line once the start area is in — the start never waits for them).
- **Direction**: Kontrollretning (property 9527, "Med / Mot metreringsretning") relative to the object's own direction; the
  metering direction comes from one `vegnett/api/v4/veg?veglenkesekvens=<rel+0.0005>@<id>` lookup (cached), flipped when the
  stedfesting runs MOT its sequence. Checked on 37 boxes with their own geometry: 35 stand on the right of the traffic this
  gives. Without a lookup the box's side decides (it stands on the right of its traffic), else it measures both ways.
  Sections: the (MULTI)LINESTRING chained into one line, already in the object's direction (checked against the names of
  the 18 sections placed MOT), reversed for "Mot".
- **Placement** (`World/SpeedCameras/SpeedCameraPlacement.cs`, pure): the gate is the box's nearest point on a drawn road
  within 25 m (else dropped), across the road ± (flat half + 4 m); the pole on the right of the measured traffic at the box's
  own offset, at least 1.2 m beyond the flat band, at most 4 m more; not drawn in a tunnel or on a deck.
- **Mesh / layer**: `SpeedCameraMesh` (Rally/Tunnel vertex colours, one shared mesh in the site's frame, a separate emissive
  strobe disc), `SpeedCameraLayer` (a GameObject per box within 900 m, dropped beyond 1300 m, pole capsules within 35 m).
- **Rule** (`Gameplay/SpeedCameraRules.cs`, `SpeedCameraSystem.Check`): the car's frame step crossing a gate in its direction
  (a step over 40 m is a placement, not driving); the limit is NVDB 105 at the gate (`SignPlacement.KmhAt` on the tile's
  signs data, 0 = unknown → no fine); one fine per box per 3 s; end boxes of a section only time the section: entry at the
  line's first point, exit at its last, average = line length / time. Fines: `SpeedFines` (see unity/README.md).
- **Webcams** (`Geo/Webcams/WebcamList.cs`): `ogckart-sn1.atlas.vegvesen.no/datex_3_1/ows` `CctvSimple_v2` (GeoJSON, CORS `*`,
  ~920 cameras, 360 kB), cached per month (key + "#yyyy-MM"), asked first after a flash; the nearest camera with
  `videoOrImagesAvailable` within 50 km. Images (`kamera.atlas.vegvesen.no/api/images/<id>`) have no CORS: WebGL shows an
  `<img>` (`webcam.jslib`), the editor a texture (`SpeedCameraHud`).
- **Not yet**: the 556 "Automatisk trafikkontroll" warning plates (no design in SignCatalog yet), boxes on tunnel walls.

### Road verges: grass, wildflowers and bushes (2026-11-22)
- **Where (`Verges/VergeBuilder`):** a UTM-anchored lattice (herbs every 0.8 m, bushes every 3.2 m, jittered by a hash of
  the global index) in 64 m cells; each point is measured against every road on the ground near the cell
  (`IRoadQuery.CollectCarveSegments`): metres beyond the nearest drawn shoulder edge. Nothing on a carriageway or shoulder
  (+0.25 m), so junction mouths and driveways stay clear; nothing on a bridge deck or a tunnel's footprint, in a house box
  (+1 m), within 1 m of a sign post or light mast (bushes 2 m), on a tree trunk, on water, below 0.6 m (sea) or on slopes
  over 35°. Geometry is computed from the coarse tile's corner, so a plant does not depend on which cell built it.
- **What (`Verges/VergeRules`):** bands from the shoulder edge — mown grass 0–1.5 m, tall grass with flowers in patches (28–30 % of the band in drifts, about 8 % of its plants in flower in high season; half of them until 2026-12-26) to the
  palette's band (6 m; forest 3 m; built-up land: lawn to 6 m, nothing else), bushes 3–12 m in thickets (patch noise; dense
  at a forest edge, few beside fields, none on rock or built-up land). Bog: cotton grass, meadowsweet, dwarf birch. Within
  150 m under the snow line: no flowers (in winter the shader removes all plants under snow cover, see "Winter look"). Lupins weighted ×2 on two-lane roads, ×0.5 on minor roads (none on northern minor
  roads), none above 800 m.
- **Region (`Geo/Bioclimate`, `VergeRules.RegionFor`):** Artsdatabanken's "Bioklimatiske soner og seksjoner" (test version
  2026, Miljødirektoratet, NLOD 2.0) baked by `unity/Tools/bake_bioclimate.py` into `Geo/Resources/bioclimate.bytes`
  (1 km grid, EPSG:25833, 1.8 MB, byte = zone | section << 4; read from the map service's export with one renderer colour
  per class). The zone is corrected by the local height against the tile's tree line (above it alpine, more than 300 m
  under it north boreal at most). Seven palettes: lowland south/east (BN: cow parsley, lupins, cranesbill, vetch, clover,
  daisies; dog rose, raspberry, hazel), inland boreal (SB/MB: lupins, fireweed, buttercup, harebell; grey alder, willow,
  birch, juniper), north (NB or north of 65.5° N: fireweed, globe-flower, wood cranesbill, tyrihjelm, meadowsweet; birch,
  willow), oceanic west (O3, and O2 up to MB: foxglove, bracken, heather, lady's mantle; juniper, rowan, bog myrtle),
  continental (C1: dry grass, harebell, yarrow, sparse; juniper), low alpine (LA: heather, crowberry, bistort; dwarf birch)
  and middle/high alpine (sparse tufts, no bushes).
- **Drawing (`VergeMesh`, `VergeLayer`, `Resources/Verge/Verge.shader`):** one mesh and one renderer per cell: herbs within
  130 m, bushes within 260 m of the camera (nearest first, at most 3 a frame while `WorkBudget` lasts; dropped 40 m further out; a
  cell waits for its tile's overlay, `TileWorld.FeaturesIn`). Herbs are two crossed cards (60–120° apart, the picture
  either way round). Bushes are built from their seed (`VergePlant.Seed`, a hash of the lattice point; `VergeMesh.Bush`,
  2026-12-11, was a fixed star of three cards at 60° plus an inner one): 3–6 cards (~4.4 on average) at uneven yaws, each
  with its own width, height, tilt (to 24°, splayed outwards), offset from the root, mirroring and a ±10 % shade / warm–cool
  shift, and a lean of the whole plant. Multi-stemmed bushes (willow,
  hazel, raspberry, dog rose, dwarf birch, bog myrtle) splay widest; saplings (birch, grey alder, rowan) get 1–3 raised
  crown cards (the picture above its stem, raised and leaning out) over 2–3 full ones; juniper stays a near-upright column. All
  from `Resources/Verge/VergeAtlas.png` (8 × 8 cells of 128 px, painted by `Editor/VergeTextures`, menu Rally →
  Build Verge Atlas; mip coverage preserved). The vertex shader puts each plant on the drawn ground at its root
  (`TerrainGround.hlsl`), so re-carves and fine tiles need no rebuild; it thins the plants by rank with distance and
  shrinks them before they go; wind on the tops; the shader picks the fade range and wind by the vertex alpha (herb / bush); cells within 80 m cast shadows and the shadow pass collapses the herbs, so only bushes cast. Plain MeshRenderers: no compute, no
  instancing. The car drives through them. Rebuilt (`Invalidate`) when a tile's overlay is applied, a tile's roads are set
  again, or its trees arrive (`TreeIndex.TileAdded`). The coarse tiles keep their CPU cover copy on the compute path too
  (64 KB a tile).
- **Far away:** the terrain shader tints the verge terrace in the same drift noise with the three main flower colours of
  the palette at the camera (`_VergeFlowers`, `_VergeShare`, `_VergeOrigin`; `VergeRules.Drift` / `PatchPick` are the C#
  twins), from 90 m out. The flat band past the shoulder is painted half as gravel-grey as before.
- **Colour pass (2026-12-10, trees_verge_realism phase 1):** lupins mostly blue-violet as hagelupin is (pink cell weight
  0.3–0.45, 12 % pink in a blue stand; it was about half pink), fireweed and lupin colours at real chroma, palmate leaves under
  the lupin spikes; tall grass and alpine tufts ±25 % in height per plant, flowers × 0.65–1.25 (`VergeRules.HeightJitter`,
  `VergePlant.Stretch`), so a drift is not one height.
- **Forest floor and flowering (2026-12-10, phase 2):** at VEGETATION HIGH the bush pass reaches 40 m past the shoulder in
  forest (`VergeRules.Floor`, `VegetationQuality.FloorReach`): a mantle of saplings (birch, grey alder, willow, rowan) to
  20 m, then by the stand: spruce — bilberry and ferns where it is moist, pine — reindeer lichen, heather, crowberry,
  birch — ferns, bilberry, grass; thinner further in, none on rock, bog, built land or above the tree line (new atlas cells
  Bilberry, Fern, Lichen). Flowers bloom in their window (`VergeRules.FloweringWindow`: cow parsley late May–June, lupins
  June–July, fireweed July–August, heather August…, +2.5 days a degree north and +2 days per 100 m up; `Flowering`) and are
  tall green grass outside it; the scene's day comes from GameController once a second (`VergeLayer.SetDay`, a jump of
  three days or more rebuilds the herbs). Bush leaves olive instead of lime.
- **Grass field near the car (2026-12-10, phase 3, HIGH):** cells within 40 m of the camera get a second herb lattice
  half a step off the first, grass only (`VergeRules.FillGrass`; flowers there become the band's grass), ranked 0.75–0.83 so it is whole near the car and the
  shader thins it out between ~60 and ~76 m; a cell drops it again past 90 m (`VergeLayer.FillRadius / FillDrop`). The
  mown strip and tall band read as a sward instead of tufts on soil; the terrain's verge band under it is grass-green
  instead of earth. Fireweed flowers a week earlier (day 176–238 at 59° N).
- **Sward and flower clusters** (2026-12-12, scenery plan Phase E): grass heights × 0.72–1.28 by a 2 m tussock noise
  (`VergeRules.Tussock`, the mown strip a little), blade colours yellow-green ↔ blue-green in 8 m patches with one plant in
  eight a straw stem (`BladeTint`); flowers grow in 1–2 m clumps inside a drift (`Cluster` over 0.5) with grass between, and a
  few small clumps just outside it (over 0.72 within 1.5 × the drift share) instead of every point of a drift flowering.


### Shores, boulders, reeds, fences and power lines (2026-12-12, `tasks/plan_20261212_shores.md`)
- `World/Scenery/SceneryLayer` (made and updated by `GameController.Scenery.cs`, invalidated with the verges): 128 m cells
  within 300 m of the camera, built in small steps (`SceneryBuilder.Steps`: a few lattice rows, a batch of fence edges or one mesh a step) for at most `SceneryLayer.StepMs` = 1.5 ms a frame while the streaming budget lasts (`.scenery.build` in `&probe`), dropped
  40 m further out; each cell has up to four renderers (shore, props, wires, reeds). A cell waits for its coarse tile's
  overlay (`IVergeWorld.Ready`). `SceneryBuilder` reads `ISceneryWorld` = the verges' view plus `TileWorld.WaterAround`
  (lake outlines, the edges where a wide lake is cut at a tile border left out) and `TileWorld.FeaturesAt`.
- Nothing carries a ground height: every vertex has its root and its height over the ground, and the shaders
  (`Resources/Scenery/Shore`, `Props`, `Wire`) put it on the drawn ground (`TerrainGround.hlsl`), like the verge plants.
- **Shore** (`SceneryRules.LakeShore` / `SeaShore`): a 2 m grid patch over the band where a lake's outline is within 9 m or the
  ground is within 3.2 m of the sea plane in a cell with sea (and, there being no coastline, at most ~10–14 m inland taken as height over slope); wet band by height over the level (to +0.6 m, half a metre on
  under the water's edge), gravel rim by distance (to 6 m, up to 2.2 m over the level), rock where the slope is over ~20°
  and at the sea, seaweed in the tidal band (to 1.3 m). Alpha-blended at Transparent−60 (before the water), offset over the
  terrain, nothing on the road band, gone under the season's snow, faded out 210–300 m.
- **Boulders** (`BoulderChance`, `BoulderRadius`): one candidate per 4 m lattice point, kept by land cover (bare rock 9 %,
  heath 3 %, open fjell 4.5 %, forest 1.6 %, pasture 0.5 %, fields 0.12 %), × up to 3.5 on slopes to ~45°, fewer on cliffs,
  + 7 % in a shore's rim; 0.25–1.4 m, 1 % erratics of 1.6–2.6 m; ≤ 160 a cell; beyond the drawn shoulder by radius + 1.5 m,
  clear of trunks, posts and houses, not under water. Faceted icosahedra a third in the ground, moss on top in forest, snow
  on up-facing faces by `RallySnowCover` and above the snow line; small ones shrink into the ground first with distance.
- **Reeds** (`SceneryRules.Reed`): a 1.6 m lattice within 4 m of a calm lake's outline (no rivers, no sea), ground −0.5 … +0.2 m
  of the level, slope under ~8°, 50 m under the tree line, 3 m off roads, in 22 m / 7 m noise clumps: `TallGrass` cards
  stretched to ~1.4–2.4 m, reed-tinted, on an own `Rally/Verge` material (fade 150–255 m).
- **Fences**: borders of `meadow` (75 %) and `farmland` (40 %) areas by a hash of the OSM id, only posts within 45 m of a road
  edge and at least 1 m off it (a gap where a road crosses); posts every ≤ 3.2 m, two wires at 0.55 and 1.05 m; an edge two
  fields share is drawn once; mapped `barrier=fence` ways (`Features.Fences`, bundle layer osmp after a re-bake) anywhere.
- **Power lines** (`World/Scenery/PowerLines`, per coarse tile within 2.6 km, dropped past 3.3 km): a pole on every mapped
  vertex and evenly between where spans are longer than 70 m (minor_line: wooden H-pole 9 m, legs 2.2 m apart) or 380 m (line:
  galvanised portal tower 24 m, 16 m beam, V bracing); three conductors on the cross-arm, sag 2.5 % / 3 % of the span. A tile
  draws its own poles and the spans that start at them (each once). Fade 1.8–2.4 km. Built in steps too (`PowerLines.Steps`, then the pole and wire meshes a step each), in the same 1.5 ms.
- **Wires** (`Rally/Wire`): ribbons expanded in the vertex shader to at least 0.7 px with alpha = real width / drawn width (no
  shimmer); a span whose end has no ground loaded collapses.

### Cemeteries: trees, headstones, walks (2026-12-17, `tasks/plan_20261217_cemeteries.md`)
- Every `landuse=cemetery` and `amenity=grave_yard` (`OverpassSource` reads a churchyard as kind `cemetery`) stays mown grass in the
  land cover (Pasture: no wild scatter, no boulders, `SceneryBuilder.InCemetery`); what stands on it comes from
  `World/Scenery/Cemeteries` and the outline alone, so every tile, cell and client agrees. Frame: rows along the outline's longest
  edge; grave fields 30 × 22 m between 5 m walks.
- **Trees** (`Cemeteries.Trees`, `TileWorld.CemeteryTrees`): avenues on every second cross walk and every third long walk, every
  9 m both sides, one species an avenue; a row 2.5 m inside the boundary every 11 m; a large single tree in 30 % of the fields.
  Rows are lime / maple (65 %) or birch; now and then a single spruce. Off the roads (2.5 m beyond the shoulder), mapped paths (1.5 m) and houses
  (3 m). They go into the tile's tree store after the scatter (`VegetationRenderer.ScatterTile(tile, extra)`: `Scatter.compute`
  `AppendTrees`, `ScatterJob.Extra` on WebGL 2): on the ground, off the carve mask, culled, LODed, solid and seasonal like every tree.
- **Headstones** (`Cemeteries.Stones`, the scenery cells' "headstones" step): rows facing along the fields, 1.8 m plots, 3.2 m rows,
  85 % taken, a quarter family stones; 4 m inside the outline, 1.6 m from trunks, never on a walk, 1 m beyond a road's shoulder,
  0.6 m off a mapped path, 1.5 m from houses, trunks and posts, not in water or on slopes over 0.4. `SceneryLayer.DrawStones`
  draws them as one 32-vertex slab instanced from per-cell matrices (only cells within 300 m, ≤ 1 500 a cell, ≤ 8 000 drawn,
  3 000 on the phone budget or with QUALITY's dense vegetation off, 1 500 with both; nearest first, shadows within 140 m but not on
  the phone budget or without far shadows); `Rally/Headstones` puts each on the drawn ground, colours it by a hash of its size (grey and
  dark granite, black, red granite, pale marble), sinks it into the ground from 210 to 300 m, snow on its top by the season.
- The map data holds 642 of Norway's 2 397 cemeteries (`landuse=cemetery` outlines) and none of their OSM footways; the owner is content
  with those (2026-12-23). The walks between the fields are left open grass. The chapel is a building of the map like any other.
- Survey: `PreviewShots -previewCemetery` (stones and trees on a road, a path, in a house; stones outside the outline: all 0).

## Wildlife danger stretches, moose and muskox (2026-12-08, 2026-12-09)

NVDB 291 Viltfare is the road authority's list of stretches where wild animals often cross (Art 2221: Elg, Hjort, Rådyr,
Rein). Since 2026-12-08 the only animals in the game are **moose there** and **muskox on Dovrefjell** (the owner: the
brown, white and green capsules that slid across the roads are gone; deer, sheep, reindeer, people, dogs, cyclists and
tractors with them; 2026-12-09: "In the Dovre mountains area there should be possibility to see, run into muskox").

**Moose planning.** `GameController.AddSectorPlans` asks for the stretches along each new route sector
(`NvdbSource.FetchWildlife`, the map data bundle first) and marks the route every 25 m that lies within 40 m of one (any
species counts). `SpawnRules.Plan` walks each marked run and puts a moose at random gaps along it (the first within one
mean gap, then 150 m to 2 × mean − 150 m apart; mean 1000 / (`ActorDensity` × `ZoneDensity` 0.025) m, ≈ 20 km of stretch
at the default density 2; 2026-12-17, owner: "A typical 2 hour ride would show 1-2" on Dovrefjell — the E6 there runs 21 % on
stretches, so ~1.2 moose per 100 km, ~1.6 per 140 km; Gudbrandsdalen 5 %, ~0.3 per 100 km; until then 1.5, ~62 per 100 km). Each moose gets, all from the seeded RNG of the stage and sector (replays and the players of a room agree): its
side, how deep in the trees it waits (5-12 m), when it comes out (the car 45-160 m away), a bull with antlers or a cow, and
its move: **walks across** (30 %; bolts in leaps from a car closer than 25 m at more than 18 km/h), **bounds across** in
ballistic leaps (30 %), **trots to the edge and leaps into the road** (20 %, a 1.1 m high leap) or **walks in** (20 %); the
last two stand in the road 3-9 s, or until the car crawls up within 20 m under 11 km/h, then walk on (a fast car closer
than 25 m makes them bolt). Without the stretches (NVDB and the bundle unavailable) or without one along the sector: no
moose. A hit costs 20 s, slows the car and damages its front as a 500 kg knock (see "A struck animal" below).

**Muskox planning.** Independent of NVDB: `SpawnRules.InMuskoxArea` is a polygon in UTM 33 round the Dovrefjell range
(Dovrefjell–Sunndalsfjella national park and surroundings, where the herd brought from Greenland in 1932-53 lives, ~300
animals: Hjerkinn, Kongsvoll, Snøhetta, Grisungdalen, Grimsdalen; the E6 over the fjell and Rv29 east of Hjerkinn;
corners 62.17-62.50 N, 9.15-9.95 E). `SpawnRules.PlanMuskox` puts herds along the route inside it (one per ~500 km inside it on
average at density 2, `MuskoxDensity` 0.001 — about one E6 crossing of the 48 km in ten; owner 2026-12-17: "even more rare than
moose"; until then one every ~1.4 km; at least 500 m apart), from its own seeded RNG: 70 % a herd of 3-10 **grazing** 20-110 m from the
road (heads down; when the car comes within 130-220 m they bunch up round the herd's centre and turn to face it; a fast
car within 25 m sends them galloping off, away from the road), 18 % a herd of 3-8 **crossing** the road one after
another (0.6-1.4 s apart, a fast car makes them gallop), 12 % a **lone bull** that walks into the middle of the road and
stands there facing the car for 8-20 s. A hit costs 25 s, a 380 kg knock.

**The animals are code, not art.** `AnimalMesh` builds skinned meshes from smooth tubes (key cross-sections interpolated
with Catmull-Rom, shared ring vertices for smooth normals, two-bone weights across the joints), solid plates (antler
palms) and thin double-sided pieces (ears, dewlap). `MooseMesh` (~2.7-3k triangles, from the species' measurements):
~2.0 m at the withers, the shoulder hump ~0.2 m above the rump with the back sloping to the hips, a short deep body on
long legs (belly ~1.1 m up), narrow hips, a short thick neck carried level with the head below the withers, the long head
with the broad overhanging muzzle (the nose droops over the chin), the dewlap, long ears, a stub tail, and on bulls
palmate antlers spreading sideways (~1.6 m); coat blackish-brown on the back and mane, browner flanks, a greyer belly,
pale grey-brown stockings from the knees and hocks down, a lighter muzzle. `MuskoxMesh` (~2.7k triangles): ~1.4 m at the
shoulder (the hair to ~1.5 m), hunched with the head low, the dark-brown hair hanging as a skirt to ~0.3 m with a ragged
hem, the light saddle on the back, pale lower legs under the skirt, horns sweeping down along the cheeks and up and out,
on bulls joined by a heavy boss (cows: thinner horns, small boss), a pale muzzle. The shader `Rally/Fur`
(`Actors/Resources/Animals`) draws the vertex colours with hair streaks (value noise stretched along the hair, in the rest
position kept in UV0/UV1 so they stay on the coat; longer and stronger on the muskox), a soft wrap diffuse, the sun's
shadows, sky light and a dull sheen at grazing angles; the animals cast shadows. Bones (`AnimalRig`): body, neck and head,
upper and lower legs, two ears. `AnimalGait` poses them from the animal's speed and state: a lateral-sequence walk with
the head nodding, a diagonal trot, a rotary gallop (muskox), the moose's leap pose, standing with the head turned to the
car (or looking around), ear flicks, a muskox grazing with its muzzle in the grass; the body is lifted by forward
kinematics so the lowest hoof is on the ground (plus the leap height). `AnimalView` stands each animal on the ground under
its position, turns it towards its direction of travel and applies the pose (one `SkinnedMeshRenderer` and twelve bone
rotations per animal; four meshes shared by all). Check pictures: `Rally/Render Moose Previews`.

**A struck animal (2026-12-11).** Owner: "If an animal is hit (muskox, moose, raindeer etc) it should splat blood and die on
the ground." `CrossingActor` decides it on the hit (disc test as before): at **15 km/h or more** (`KillSpeed`) the animal is
**dead** (`ActorState.Dead`); slower, a nudge, it staggers a step along the car's travel and flees as before. A dead animal
is thrown along the car's velocity, out to the side it was struck on (0.3 rad for a square blow, up to 0.8 glancing), at
v·M/(M+m) with the car as 1 300 kg (capped at 14 m/s): a short hop (up to 0.4 m), then it tumbles and slides to rest
(friction 1 g) while it slews round a little — about 4 m at 30 km/h, 13 m at 60, 18 m at 100 for a moose; a 380 kg muskox
a little further. It falls over the first 0.7 s onto the side it is thrown to (`FallPhase`, `FallSide`), faster as it goes;
`AnimalGait` rolls the body bone to ±90° (`AnimalPose.Roll`), the legs go limp and splay, the head sinks to the ground, and
the lift comes from forward kinematics and the flank (`AnimalRig.SideRest`), so neither hooves nor body go through the
ground; `AnimalView` lies it flat on the slope (the ground normal from four heights). It **stays** until 1 500 m behind
the car (`ActorManager.DeadKeepBehind`) or a restart. Every live animal within 60 m of the death bolts or gallops straight
away from it (a muskox herd scatters). **The body is an obstacle** for the car the way the living animal was — the sim's
disc, not a PhysX collider (the car ignores the Actors layer so that hits are never counted twice): driving into it above
2 m/s raises one `ActorManager.Bump` per pass, and the car's springs kick, it keeps 88 % of its speed, the front takes a
light knock (a quarter of the animal's mass at half the speed) and the thud plays, with no time penalty. A wall would stop
a car dead on a body it cannot see in time; passing through would make it scenery. **Blood** (`Actors/AnimalBlood`): a
burst of 16-44 dark red droplets and four mist puffs at chest height, thrown along the car's travel (an instance of the
exhaust's `Rally/Smoke` material, ~0.75 s); a ragged splat on the ground where it was struck, stretched along the throw, and
a pool spreading under the body over 30 s once it lies still — `Rally/RoadMark` vertex-colour discs (three rings, a ragged
rim, the centre most opaque) laid on the ground's heights, darkening as they soak in over the first minute and fading out
between 2 and 6 minutes; at most 12, cleared on a restart. No gore and no parts. **Sound**: `CarAudio.Impact` plays the
thud (which an animal hit did not play before) with a short wet slap over it on a fatal hit. **Rooms**: the animals are
planned from the seed, but each client runs its own and only its own car touches them; a death is local, a friend's copy
of the animal lives on unless they hit it too. Nothing is sent. **The car** (owner 2026-12-11: hitting an animal should
slow the car and damage its front): a kill is a perfectly inelastic knock — the car keeps M/(M+m) of its speed
(`CarSim.ApplyAnimalHit`; a 1 180 kg Porsche keeps 70 % after a moose, 76 % after a muskox, a 2 100 kg pickup 81 %), a nudge
only 15 % of that loss; the front takes `CarDamage.Apply` with the animal's mass at the closing speed (radiator leak from
~30 km/h for a moose, the engine misfiring, lights and glass, a burst front tyre from ~85 km/h), but `CarDamage.ApplyAnimal`
leaves the engine at most at 0.9 and never sets it wrecked: an animal alone never retires the car (before 2026-12-11 the
hit took no speed off at all and a fast one on a hurt engine could wreck it). **Debug links**: `&moose` puts three moose standing in
the road at 250, 650 and 1 050 m of the stage, `&muskox` a bull in the road beside a grazing herd of five (at 300 m, or
1 450 m with `&moose`); they move at a twentieth of their speed, so a car driven straight at them hits them. Also fixed:
`AnimalView` set its local position under `TileWorld.Root` from the world-frame position, so after a FloatingOrigin
rebase (every 2 km) a live animal was drawn 2 km off; it now sets the world position. Tests:
`Tests/EditMode/Actors/ActorsTests.cs` (nudge, kill and throw, throw by speed and mass, fall side, bumps, herd scatter, the
dead pose).

## Reindeer (and Rudolph), bears and wolves (2026-12-11, plan_20261211_wildlife)

Owner: "Add a probability for seeing reindeers in the reindeer areas in norway. During december a few (5%) of these should
have a red shining nose(Rudulf). Similarly bears and wolfs should be possible to see in the corresponding areas. Bears are
not seen in winter." Three new kinds (`ActorKind.Reindeer`, `Bear`, `Wolf`) on the same contract as the moose and muskox:
`ActorSpec` row, seeded plans, the `CrossingActor` sim (they run on the ground: no leaps, a gallop across or away), a
procedural mesh, a gait style, and the hit path of "A struck animal" above.

**Official areas** (since 2026-12-11; `bake/bake_wildlife.py` → `data/wildlife/areas.gtwa`, ~0.3 MB, manifest group
`wildlife`, read by `Actors/WildlifeMap`; the game loads it before the first sector is planned, `CreateRoute`, and logs
`wildlife: areas from the bundle …`; each plan line ends with `bundle areas` or `built-in areas`). All open data (NLOD) via
Geonorge, simplified to 250 m and clipped to the mainland outline:
- reindeer herding: Landbruksdirektoratet's six Sámi reindeer herding areas (*Reindrift – Reinbeiteområde*; Finnmark = Vest-
  and Øst-Finnmark, Y and Z) plus the seasonal pastures south of them (tame-reindeer herding round Fram, Vågå, Lom, Filefjell,
  Trollheimen);
- the five seasonal pastures (*Reindrift – Årstidsbeite*: vår-, sommer-, høst-, høstvinter- and vinterbeite). With them a herd's
  season factor is 1 in the pasture of the month's season and 0.25 elsewhere in the herding area (`WildlifeRules.HerdSeason`),
  instead of the month factor: inland Finnmark (Karasjok, Kautokeino) is full in winter and a quarter in summer, the summer
  coast the other way round. Months (the data has no dates; the game's reading of the reindeer year): winter January–March,
  spring April–May, summer June–August, autumn September–October, autumn-winter November–December;
- wild reindeer: Miljødirektoratet's 24 wild reindeer areas (*Villreinområder*, function *leveområde*);
- bears: Miljødirektoratet's bear management areas (*Forvaltningsområder for rovdyr*, `bjorn_forvaltningsomrade`: the regional
  carnivore boards' priority / breeding areas) at the full rate, and within 30 km of them at 0.35 (bears roam out of them; a
  game choice). Rovbase observations are not used (no download or open licence for redistribution, see the plan);
- wolves: the wolf zone (`ulv_forvaltningsomrade`, ulvesonen).

**Built-in areas** (`Actors/WildlifeAreas`, used only when the bundle has no `wildlife` group: an older bundle, no bundle, the
editor without a data folder; simplified lat/lon polygons drawn from public knowledge, accurate to ~10-30 km):
- reindeer herding (semi-domestic, Landbruksdirektoratet's reinbeiteområder): everything north of a line from the Swedish
  border south of Femunden over Rendalen, Tolga, Holtålen, Oppdal–Trollheimen to the coast north of Kristiansund (Finnmark,
  Troms, Nordland, Trøndelag and the southern Sámi districts round Femunden); the coast and islands are not cut out;
- the Finnmark core (Finnmark county), where herds are most often on the road;
- wild reindeer (villreinområder): Hardangervidda, Setesdal Ryfylke, Setesdal Austhei, Nordfjella zone 2 (zone 1 was culled
  in 2017-18 for CWD), Ottadalen, Snøhetta, Rondane, Knutshø, Forollhogna;
- bears (regular presence): Pasvik/Sør-Varanger, inner Finnmark (Karasjok, Anárjohka, Tana inland), inner Troms and
  Nordland along the Swedish border, Nord-Trøndelag east (Lierne, Røyrvik), Hedmark east (Trysil, Engerdal, Åmot,
  Stor-Elvdal, Rendalen);
- the wolf zone (ulvesonen): eastern Østfold and Akershus and Hedmark along the Swedish border north to Elverum, Åmot and
  Trysil; a lone wanderer anywhere else in Norway at a very low rate.

**Rates** (`Actors/WildlifeRules`; encounters per 100 km of road at the default density 2, on an open road; a reindeer
encounter is a herd; 2026-12-17, owner: rare and real, "do this for all animals", until then ten to forty times higher): reindeer
**3** in Finnmark, **1** elsewhere in the herding areas, **0.4** in the wild reindeer areas
above ~900 m (a fifth below 700 m: they keep above the tree line); bears **0.03** in the bear regions (bundle: management areas, 0.42 in the 30 km fringe); wolves **0.02** in the
wolf zone, **0.0008** elsewhere. Times **season** — reindeer 1 from December to April, 0.9 in May, 0.5 in June–August (up on
the summer pastures), 0.8 in September–November (wild reindeer always; herds only without the bundle's pastures, see above); bears **0 in the den season**, latitude-adjusted
(`WildlifeRules.BearInDen`: in from ~5 November at 60° N to ~15 October at 70° N, out from ~15 April at 60° to ~5 May at
70°) — and **light** from the sun's elevation at the sector start (day > 6°, twilight −6…6°, night): reindeer 1 / 1.2 / 0.7,
bears 0.5 / 1.5 / 1, wolves 0.3 / 1.5 / 1.2. So at dusk in July a bear in Trysil is ~0.045 per 100 km, a wolf in Hedmark at
dusk ~0.03 (most players never see either), and in Finnmark's polar night a herd about every 50 km. Measured on real routes
(`Tests/EditMode/Actors/WildlifeRateTests`, `Fixtures/wildlife_routes.txt`; plan_20261217_animal_rates): E6 Alta–Karasjok in
January 3.6 herds per 100 km, Rv7 over Hardangervidda 0.17 (wild), Rv25 Elverum–Trysil at dusk in July bears 0.04, wolves 0.03. **Road type** does not matter (owner 2026-12-11: animals stray where they are distributed, independent of roads): a town street or a motorway inside an area sees them as often as a forest road; only tunnels drop a plan (`ActorManager.Accept`).

**Planning** (`WildlifeRules.Plan`, called from `GameController.PlanWildlife` for each sector beside the muskox): one pass at
25 m, each kind with its own seeded stream (adding a kind or an area never moves another kind's animals), a hazard that
accumulates at the local rate and spawns where it passes an exponential draw (a Poisson process along the road), at least
400 m (reindeer) / 3 km (bears, wolves) apart. The game time is read when the sector is planned (`Sky.Utc`, Norwegian
local time), so the players of a room with the same link and time meet the same animals.
- **Reindeer**: herds of 3–15; 45 % walk into the road and **stand on it** 8–25 s, spread across both lanes (they walk on
  when the car crawls up within 20 m, bolt from a fast car closer than 25 m), 35 % cross one by one, 20 % graze on the verge
  8–60 m off and bunch up to watch the car. A hit scatters the rest of the herd at a gallop.
- **Bear**: alone; 55 % ambles across, 30 % forages at the forest edge 18–45 m off and then watches the car (a fast car sends
  it galloping off), 15 % walks into the road and stands 4–10 s.
- **Wolf**: alone (60 %) or a pair; 60 % trot across, 20 % gallop across, 20 % stand at the verge 15–60 m off and watch, then run.

**Rudolph**: in December 5 % of the reindeer (each its own seeded draw, `WildlifeRules.Rudolph`) have a glowing red nose
— `AnimalView.AddRedNose` puts an emissive red ball on the tip of the muzzle and an additive halo round it that faces the
camera, both children of the head bone, using `Rally/AnimalGlow` (`Actors/Resources/Animals/Glow.shader`): the halo is
faint by day and bright at night (the window lights' darkness, `_Xmas.y`), and both pulse a little (~0.7 Hz). `&rudolph`
gives every reindeer the nose.

**Looks** (procedural like the moose; `AnimalMesh` tubes, vertex colours, `Rally/Fur`, 12 bones, ~1.5–2.5k triangles):
`ReindeerMesh` ~1.1 m at the shoulder, compact body, the neck carried forward with the pale shaggy mane, grey-brown back
and flanks, pale neck and belly, the white rump patch and tail, dark legs with a pale band over the big hooves, a dark
muzzle, curved antlers with a brow tine on **both sexes** (cows' 60 % the size); `BearMesh` ~1 m at the shoulder hump, a
heavy round body, big broad head with a lighter snout, small round ears, thick legs on plantigrade paws, dark brown with
grizzled paler tips over the back; `WolfMesh` ~0.8 m at the shoulder, slim with a deep chest and tucked waist, long legs,
pointed ears, long muzzle, bushy low tail; since 2026-12-12 a Scandinavian grey wolf (the first coat was too pale): a grizzled
grey-brown back under a dark saddle, tawny flanks, legs and ear backs, a cream belly, throat, cheeks and muzzle sides, a dark lip
line, nose and tail tip, all in soft gradients; the grizzle is `Rally/Fur`'s fine banded guard hairs (hair-thin streaks ~4 mm across and
~2.5 cm along, ±30 %, fading to an even tone once a pixel covers more than ~1.5 hairs), driven by the vertex alpha, which only the wolf sets (`AnimalMesh.Vert` keeps it, 0 on every other animal). Gaits
(`AnimalGait`): the reindeer walks, trots and gallops; the bear shuffles slowly (short strides, head low, the body rolling
side to side, `Style.Sway`); the wolf's travelling gait is the trot. **Hits**: reindeer 100 kg / +15 s, bear 200 kg / +25 s,
wolf 40 kg / +10 s (speed loss and front damage by the mass, as for the moose; blood stains scale with the mass).
**Debug links**: `&reindeer` (a herd of eight standing in the road; in December its leader is Rudolph), `&bear`, `&wolf`
(a pair), `&rudolph` (every reindeer red-nosed; adds the herd), standing in the road from 120 m (in sight of the start line), 400 m apart, after any `&moose` / `&muskox` animals.
Previews: `Rally/Render Moose Previews` also renders the three kinds and `rudolph_day` / `rudolph_night`. Tests:
`Tests/EditMode/Actors/WildlifeTests.cs` (areas, den season, reindeer season, light, Rudolph's 5 % in December only, planned
rates against the stated ones, seeding and independent streams, herd sizes, road factor and `Accept`, ground runners, hit
masses, feet on the ground, mesh sizes).

## Sheep, lynx and red foxes (2026-12-23, plan_20261217_more_mammals)

Owner: "The mammals would be nice to include". Three kinds at the end of `ActorKind` (`Sheep`, `Lynx`, `Fox`), on the same contract as
the reindeer: an `ActorSpec` row, a rate in `WildlifeRules`, a seeded stream each (so no other animal moved: `WildlifeRateTests`
pins the older kinds' plans on five real routes), a code mesh, a rig and a gait style.

| kind | per 100 km at factor 1 | where | when | light (day / dusk, dawn / night) | group |
|---|---|---|---|---|---|
| sheep | 4 | full from 250 m under the tree line, 0.2 from 550 m under it, ×0.3 in Finnmark, none in towns | 1 June – 15 September | 1 / 1 / 1 | 2–7 |
| lynx | 0.008 | below the tree line, ×0.2 above, none in towns | all year | 0.3 / 1.5 / 1.2 | 1 |
| red fox | 1.5 | everywhere, ×0.5 above the tree line | all year | 0.25 / 1.5 / 1.5 | 1 |

Measured (400 seeds, per 100 km): sheep in July 3.56 Dovrefjell, 2.45 Hardangervidda, 0.99 Finnmark, 0.87 Gudbrandsdalen and Trysil;
foxes at dusk 1.97–2.19, by day 0.29–0.33; lynx at dusk 0.012 on Rv25 to Trysil (bear 0.040, wolf 0.030 there).
Towns are the wildlife bundle's `places` and `districts` (`WildSite.Town`; without the bundle there are none). Lynx and foxes get the reserve factor,
sheep, being livestock, do not.

- **Sheep**: 45 % rest (`ActorMove.Rest`: half of the flock on the carriageway, the others on the verge; they get up over 1.2 s when the car
  is 25–60 m away, stand 4–12 s and walk off, at once if the car crawls up), 30 % walk in when the car is 250–340 m away and stand 8–20 s,
  25 % graze 6–15 m off. On the road only where `WildlifeRules.InSight` holds: from 100 m before the flock, both ways, the road does
  not leave the straight view by more than 6 m (a bend of ~200 m radius) and no crest hides something 0.4 m high; elsewhere the
  same flock lies or grazes on the verge. 63–75 % of the flocks on the test routes are on the road.
- **Lynx**: 60 % prowls across, 25 % bounds across, 15 % sits and watches. **Fox**: 55 % gallops, 35 % trots across, 10 % sits mousing.
- **Shy** (`ActorSpec.Shy`, these three only): still on its own verge when a fast car comes within 25 m, it runs back instead of across.
- **Where not** (`GameController.OpenGround`, at spawning): at a bridge, or where it would wait or walk to in water or a house; tunnels as for all.
- **Cost**: 1.9–2.1 k triangles each; at most 32 animals alive (16 on the phone budget), ×0.75 once QUALITY's half-birds step is
  taken (`QualityLadder.AnimalShare`); foxes are drawn within 160 m and lynx within 220 m of the car, ×0.6 on the phone budget or from
  that step on, where the three also have shadows within 40 m only. Sheep are drawn at any distance: they are the hazard.
- Hits: sheep 75 kg / +10 s, lynx 20 kg / +8 s, fox 7 kg / +5 s. Debug links `&sheep` (five lying in the road), `&lynx`, `&fox`.
- Pictures: `PreviewMoose.Run -mooseKinds sheep,lynx,fox` (studio; `-mooseSheet`: same camera for before / after) and
  `PreviewShots.Run -previewLive -previewMammals all` (beside a real road). Tests: `MammalTests`, `WildlifeRateTests`.

## How the mammals are drawn (2026-12-23, plan_20261223_mammals_look)

Owner: "Try to refresh all the mammals so they look more realistic". Replaces the "Looks" paragraphs of the sections above (sizes and colours there still hold).

- **One body** (`Actors/AnimalMesh`): smooth tubes through key cross-sections, as before, but a tube that joins the trunk (`Loft`'s `join`) is filleted into it: both
  surfaces swell by a polynomial smooth union, share normals and bone weights where they meet, and triangles inside the trunk are dropped. `Bulge` raises muscles and bones
  (or hollows). One painter per animal colours each vertex from its place, its normal and its part.
- **Looks** (`Actors/AnimalLooks`): `WinterCoat(kind, date)`, `AntlersOf(kind, male, month)` (none / velvet / hard), the shared hooves and paws, and the builder per
  kind (`MooseMesh.Make` … `FoxMesh.Make`). `AnimalView.Date` (the scene clock, once a second) decides at spawning.
- **Levels of detail** from the same description: near within 24 m, middle to 90 m, far beyond (10 % hysteresis); `AnimalView.Lite` (phone budget, or QUALITY's half-birds step): middle to
  40 m, then far, never near. An animal appears with the far mesh; the finer ones are built ahead, one in ten frames over all animals.
- **Skeleton** (`AnimalRig`): 13 bones, the head now on its own joint (bone 12, the ears on it), the hock higher than the knee and behind the hip.
- **Gait** (`AnimalGait`): a standing foot goes back exactly at the animal's speed (hip angle from the foot's place), the stride no longer than the legs allow; `AnimalPose.Drop` lets the shoulder blade
  and pelvis reach the foot down at both ends of the step. The head counters the neck's nod; `Grazing` solves neck and head so the muzzle meets the grass.
- **Coat** (`Rally/Fur`): UV0 = rest position × hair fineness, UV1 = hair length (2 = wool), spots or gloss, sideways, calm. Strands of noise lie back and down, tint and tilt the light, and fade
  out before they are smaller than a pixel.
- Pictures: `PreviewMoose.Run -mooseSheet` (September and January), `PreviewShots -previewMammals all`. Tests: `AnimalLooksTests`.

## Cyclists and pedestrians (2026-12-25)

Their own small sim beside the animals', because they live along the road and must never share the animals' blood (`AnimalBlood` is reached only through `CrossingActor`).

| Part | Job |
|---|---|
| `Actors/PeopleRules` | which roads, rates per km, hour / light / weather / season, the day's seed, stopping distance, sight line, caps and ranges. Pure |
| `Gameplay/PeopleRoads` | one person's way over the `RoadGraph` (`RoadPath`: the edge he keeps to, how far he can step aside, where the flat ground ends), clear of houses and water; null where he may not or cannot be |
| `Actors/RoadPerson` | the sim, positions in EPSG:25833: Go, Wait, Tumble, Down, Sit, Stand; the player's car is the only one that can hit |
| `Actors/PersonMesh`, `PersonPose`, `PersonView` | ten-bone person and four-bone bicycle from `AnimalMesh` tubes, two levels; poses as a pure function of the sim (feet on the ground, two-bone reach to pedals and grips); shared meshes by clothes |
| `Resources/People/People.shader` | vertex colours; alpha 0.5 reflective tape (headlights sent back as from a sign), 1 a lamp; dithered in over the last 25 m of `_PeopleDraw` |
| `Gameplay/GameController.People` | plans with the road sectors (`FreeDriveSectors`, now run on stages too), brings out, steps, hits |

- A candidate is planned at the highest rate (0.9 per km and kind) with a draw `Keep`; he comes out when the rate of the road, the houses about and the moment is above it. So the same candidates serve every hour and everybody in a room.
- Traffic: `TrafficSim.People`, `GoRound`: a lateral shift (`TrafficCar.Dodge`) once `MiddleFree`, until then they are a slow leader. RACE: `OpponentRace.People`, entries of the same list as the cars. LEARNER: `LearnerGuide.Avoid`, look-ahead only.
- Pictures: `Rally.Editor.PreviewPeople.Run -peopleOut DIR`; in the world `-previewQuery "?drive=…&people=near"`. Tests: `PeopleTests`, and one each in `TrafficSimTests`, `RaceTests`, `LearnerGuideTests`.

## Animals in free drive (2026-12-11, plan_20261211_free_drive_animals)

Owner: "Yes also in free drive". Free drive (`?drive=LAT,LON`, FREE DRIVE HERE) has no stage line (`RoadNetworkRoute`: no `S`,
`SampleAtDistance` is the start), so the animals are planned on the **road graph around the car** instead of along a route:
- **Sectors** (`Gameplay/FreeDriveSectors`, pure): every 0.5 s the car is placed on its junction-to-junction `RoadLink`
  (tracked from frame to frame; `RoadGraph.NearestLink(…, withBarred: true)` only when lost and a road is near, `AnyNear`: trunk roads like the E6 are `Barred` for stages but count here) and turned the way it faces; then a Dijkstra along the
  links ahead plans **2 km of the straightest road** and the **junctions' branches** (a branch costs 1200 m × (1 − cos turn) / 2
  more: a T junction's arms get ~1.4 km, a fork almost straight on nearly all of it), plus 100 m behind the car. Each link is
  cut into equal sectors of ~1 km along its canonical direction (from the smaller node key). **Tunnel links** are passed
  through but never planned. A sector nobody wants any more is **retired once 1.6 km away** — beyond the 1.5 km a dead animal
  is kept, so no sector is planned twice while one of its animals is about.
- **The same rules as a stage**: each new sector goes through the stage's own `PlanSector` (muskox range, reindeer / bear /
  wolf areas, seasons, light at planning, Rudolph, NVDB 291 stretches for the moose, `ActorDensity`) with the range
  `FreeSector.PlanFrom..PlanTo` (100 m before, 25 m past: the planners' own start/finish margins then cover exactly the
  sector), so the rate along the road is a stage's (EditMode, 1000 km, counted at the densities of the rates before 2026-12-17: reindeer herds 36.5 vs 35.4, moose 296 vs 299, muskox
  herds 71.7 vs 70.8 per 100 km). The road-type thinning (`Accept`: posted limit) and the hit, death, blood, bump and speed
  loss are the same code.
- **Seeded by the road**: sector key and seed are a hash of the OSM way and both junction keys (UTM to the cm; links are built
  per road region, so they do not depend on load order), plus the sector index — never the time, the visit or the link's
  seed. The same road gives the same animals either way round, on every visit and to everyone in a room (free drive is a room
  route: `?drive=`); the light and season are read when the sector is planned, as on a stage.
- **Spawning** (`ActorManager.AddPlaced`): free-drive plans carry their own world road point (shifted on rebases). One comes
  out when the car is **150–350 m** from it and it is not behind the car (it waits for a U-turn), never right beside the car;
  a live one is retired **450 m** away (dead: 1.5 km); a retired sector's waiting plans are dropped (`ForgetSector`). The
  cap is the stage's: what is within 350 m.
- **No tunnels**: `Accept` refuses a road point in a tunnel (stages too). Motorways are thinned by the posted limit as on a
  stage (reindeer 0.15, bears/wolves 0.1 at 100+ km/h), not banned: `RoadLink.Barred` also marks trunk roads like the E6.
- **No clock**: `GameFlow.OnHit` adds no penalty in free drive and the hit text drops "+N s"; damage, speed loss, blood and the
  bump are unchanged.
- **Debug links** `&moose` / `&muskox` / `&reindeer` / `&bear` / `&wolf` / `&rudolph` work in free drive: the stage's groups
  along the straightest road ahead of the start (`FreeDriveSectors.PathAhead`), the first from 200 m.
- `&bench` drives free drive too: `ScriptedDriver` steers along the nearest road's tangent the way the car faces.
Log lines: `free drive: N road sectors planned ahead (… km, … animals)`, the planners' `actors: … planned in sector k`, and
`actors: a reindeer comes out 349 m from the car (WalkAndStand)`. Tests: `Tests/EditMode/Gameplay/FreeDriveAnimalTests.cs`.

## Time of day and the light (2026-12-09, plan_20261209_seasons_daylight_weather phase 1)

- **Clock**: `TimeChoice` (Core/SceneTime.cs) is NOW (the real time), DAWN / NOON / DUSK / NIGHT of today (Oslo date) at the
  start point, or a chosen Oslo date and hour. The presets come from the sun itself (minute scan of the day): NOON its highest,
  NIGHT its lowest, DAWN / DUSK the morning and evening passage through −3° (half a degree inside the day's range where the
  sun never gets there: Tromsø's polar-night noon, the midnight sun). `SkyAndTime.Choose` resolves the choice at the start
  point and the clock then runs in real time (`Time.timeAsDouble`: it stops while the help pauses the game). Share link
  `&t=dusk` or `&t=2026-12-24T15:00` (Oslo time); without `t` the current choice is kept, a fresh link means NOW.
- **Sun**: `SunPosition.At(lat, lon, utc)` is the NOAA calculator (Meeus) with NOAA refraction; `OsloTime` is the EU summer
  time rule (last Sunday of March / October, 01:00 UTC; no `TimeZoneInfo`, unreliable in WebGL). Tests check it against
  MET Norway's sunrise API: Lillehammer 9 Dec noon 6.04°, sunrise azimuth 141°, Tromsø midnight sun 3.08°, polar night.
  Before this every stage was 15:00 in July from a month formula, with the light's azimuth mirrored (the sun stood in the
  north-east in the afternoon).
- **Look**: `SceneLook.Evaluate(sun, palette) → SceneState` (pure, Core/SceneLook.cs): sun colour thinned in green/blue along
  the Kasten-Young air mass (white at noon, gold at 5°, orange-red on the horizon), intensity 2.2 fading to 0 as the disc
  sets (−0.833°), shadows fading out under 2°; trilight ambient from the day colours ×0.08…1 and bluer at dusk (never under
  8 %: a dark forest is never black); fog = the day fog colour, a warm band from −8° to +15°, deep blue at night (no feedback
  on its own last value, which the old SkyBinder had); the sky shader's light keeps scattering through civil twilight and the
  stars fade in from −14° (`_SkyDay`, see "Night sky" below); an exposure value (noon 14, civil dusk ~5, night −1) drives a post exposure of up to
  +2.8 stops on SkyAndTime's own runtime Volume (`ColorAdjustments`, priority 10; the shared profile asset is not touched),
  the sky is taken down by half of it (`_SkyDim`) so the night sky stays dark; `_SceneDark` (1 − ambient share) fades the
  built-in day light of Rally/Water (its glow, the baked sky reflection, foam) and of the sign sheeting. Phases: day ≥ 6°, golden, civil (−0.833…−6°), nautical, astronomical, night.
- **One owner**: `SkyAndTime` writes the sun light (rotation, colour, intensity, shadow strength; off under the horizon),
  ambient (the trilight colours; the engine builds the ambient probe from them, in the player too), `RenderSettings.fogColor`, `_SunDir`/`_SunColor`/`_SkyDay` and the exposure every frame, and publishes
  `SceneState.Current`. The terrain's valley fog uses the scene fog colour (`unity_FogColor`) instead of its fixed day grey.
- **Headlights** (2026-12-10: "light up the road a couple of hundred meters"): `CarEffects` gives each car two spots at
  the front corners of its body box when the prefab has none (no shadows), set from `Core/HeadlightBeam` (every number in
  one place): dipped 80°, 150 m range, aimed 2.1° down (130 m and 2.5° until 2026-12-27); high beam (`HeadlightRule`: below exposure value 5, B turns it off)
  62°, 300 m, 0.6° down. Every world shader (Rally/Road, TerrainClipmap, Verge, Sign, House, Tree, Fur, Tunnel) adds them
  through `Shaders/AdditionalLights.hlsl` (Forward+ cluster loop or per-object lights), which shapes every *spot* light
  as a headlight instead of URP's 1/d² and Lambert: on the road the lamp sits 0.7 m up, the light comes in grazing
  (cos ≈ 0.7/d) and fell as 1/d³, gone by ~25 m. Now: half brightness at a third of the range, a softened grazing term
  (wrap 0.35), a smooth end from 70 % of the range, a cut above the beam axis (3°: the dipped beam stops at about the
  horizon), never brighter than at the car. The road is visible to about 100 m on dipped beam and 200 m on high beam,
  fading out by 300 m; sign faces send the light back from 200 m. `HeadlightBeam.Lit` is the C# twin of the shader
  (EditMode `HeadlightBeamTests`); `Publish` hands the shaping to the shaders as `_RallyHeadlight` / `_RallyHeadlightCut`.
  Point lights (exhaust flashes) keep the physical falloff. Car paint (URP Lit) keeps Unity's 1/d², equal to the world at
  `RefDistance` 20 m (brighter nearer, darker further). Rally/Water does not take them. The lamps are always "on"
  (Norwegian law) and their light shows while `SceneState.Current.HeadlightBeams` (exposure value under 9: the sun under
  about 2° on a clear day). A broken lamp stays dark (CarDamageVisual).
- **Check pictures**: `PreviewShots -previewTimes "NAME=TIME;…"` shoots the chase view, a look ahead from the bonnet and a
  wide view at each time (TIME as the TIME field takes it), logging sun, phase, exposure and beams.
- **Street lights** switch on at dusk and throw light pools on the road (see "Street lights", "At night").
- **Dipping** (2026-12-27, owner: "Make them tune down lights when approaching other vehicles"): `HeadlightRule.Meets` (300 m for who comes or crosses, 200 m for who is followed, within 60° of the nose; 15 % further to let go) and `BeamDip` (down at once, up
  after 1.2 s of empty road), one rule for the player (`CarEffects.Meeting`), the opponents, friends' cars (`GameController.CarLamps`) and the traffic (`TrafficSim.Beams`: eight vehicles a step look at the places the contact test has just worked out; dipped in
  streets up to 50 km/h). Seen from in front: `TrafficView.DippedAt` and `CarLamps.HeadLamp` make a dipped lamp a fifth to an eighth of before in the dark, as bright as before by day. Pictures: `PreviewShots -previewMeet` (a car at 200, 100, 50 and 20 m).
- Not yet (phase 1 item 4 and later phases): lit windows, seasons, rooms sharing the host's time.
- **Weather and clouds** (phase 2, clouds only; see README.md "Weather"): `WeatherChoice.Resolve(mode, forecast, utc, lat)` →
  `WeatherState` (cloud total and low / medium / high, fog, precipitation, temperature, wind); SkyAndTime eases it over ~2 s
  and passes it to `SceneLook.Evaluate(sun, palette, weather)`. `CloudLook.From` makes the sky's lower deck (low + 0.8 ×
  medium), cirrus (high), overcast (deck 0.75 → 0.97), stratus, grey bases and veil, and the light factors: with the blocking
  cover e = 1 − (1 − deck)(1 − 0.35 high): sun ×(1 − 0.9 e^1.5), shadows ×(1 − 0.85 e^1.5), ambient ×(1 − 0.3 e²) and greyed
  by 0.7 e, fog greyed and ×0.85 darker, exposure −1.5 e^1.5 stops, fog density ×(1 + 2 fog + 0.25 low). Rally/Sky draws the
  deck as one 5-octave FBM with a cover threshold (heaps with dark cores, softer and larger when stratus, filled flat when
  overcast, reaching the horizon) and the cirrus as a stretched 3-octave FBM above it; both lit by `_SunColor` (dusk colours,
  dark at night over a faint night floor). NaN guard: SafeNormalize for the view and sun directions, the colour clamped to
  0…64 before the sky dimming (a NaN sky pixel would bloom into a white blob).

- **Night sky** (2026-12-09): the stars and the moon are the real ones for the scene's moment and the start point.
  - *Stars*: the Yale Bright Star Catalogue (BSC5, Hoffleit & Warren 1991, NASA HEASARC's copy, public) to V 6.5, 8404 stars,
    baked by `bake/bake_stars.py` (positions J2000 moved to epoch 2026.0 by their proper motion, V, B−V; 6 bytes a star,
    brightest first) into `World/Resources/Sky/bsc5.bytes` (50 kB), read by `Core/StarCatalog`. `SkyFrame` (Core) has the
    mean sidereal time (IAU 1982), the precession J2000 → date (IAU 1976) and the rotation equator → world (+x east, +y up,
    +z north) by latitude; SkyAndTime sets `_StarRotation` (J2000 → world) every frame. `StarField` (made by SkyBinder, not
    saved with the scene) is one mesh of a quad per star (33.6k vertices, one draw call), drawn by `Rally/Stars` after the
    skybox (queue Transparent−499, additive, at the far plane so terrain hides it by depth): the vertex shader rotates the
    star, works out its air mass (extinction 0.25 mag per air mass, scintillation up to ±0.4 near the horizon), the limiting
    magnitude (6.5 in a dark sky, −1.5 at `_SkyDay` 1, 2 magnitudes brighter under a full moon) and the weather's cloud cover
    in its direction (`Shaders/SkyClouds.hlsl`, the same functions Rally/Sky draws the clouds with), and sizes the quad in
    pixels (Gaussian σ 0.55–1.8 px: a star's light moves smoothly between pixels when the camera turns, no popping). Brightness
    Pogson 10^(−0.4 (m − 1.5)) (capped at 4), colour from B−V (Ballesteros temperature, blackbody fit, halfway to white).
    Why not a cubemap: pixel-sized stars need several MB of texture and still alias; the mesh is 33.6k vertices (~1.3 MB on the GPU), one draw call; by day every star quad is culled in the
    vertex shader. Not measured with `?bench` yet.
  - *Milky Way*: in Rally/Sky, a band along the galactic equator (the pixel's direction turned back to J2000 by the transpose
    of `_StarRotation`), wider and brighter towards Sagittarius, mottled by a 3-octave FBM, with a hint of the Great Rift;
    only where the night sky shows (`_SkyDay` < 1), under the clouds, dimmed by the moon.
  - *Moon*: `MoonPosition.At(lat, lon, utc)` (Core) is Meeus ch. 47 cut to the 27 largest longitude / distance and 20 latitude
    terms (example 47.a: 0.001° in longitude, 0.005° in latitude, 35 km), made topocentric by subtracting the observer from
    the geocentric position in the horizontal frame (the ~1° parallax), with NOAA refraction; illuminated fraction, phase
    angle and the bright limb's position angle from Meeus ch. 48. Against JPL Horizons (Lillehammer, airless): 24 Dec 2026
    22:00 UTC az 132.61° el 47.29° k 98.76 %; 12 Dec 15:00 UTC az 193.69° el 4.95° k 11.0 %; all within 0.1°. Rally/Sky draws
    it as a sphere of the real angular radius lit by `_SunDir` (so the phase and the side of the bright limb come from the
    real sun), Lommel–Seeliger (the full moon a flat disc), eleven soft maria at their selenographic places turned to the
    celestial north, earthshine on the dark part of a crescent, reddening and dimming with the air mass, pale by day, a
    small aureole at night and a corona where thin cloud covers it (gone under a closed deck); `_Moon` = (direction, radius)
    and `_MoonLight` (phase × height × air mass, 0..1) from SkyAndTime.
  - *Moonlight*: `SceneLook.Evaluate(sun, moon, palette, weather)` adds `MoonLight` (Allen's phase law: a quarter moon is
    ~1/11 of the full; rising over the horizon; air mass), the night ambient lift (+0.07 of the day's at full moon high in a
    clear sky, × (1 − 0.7 cloud), only when the sun is under −6°…+6°; fog colour lifted too) and a key light: when
    `MoonIntensity` (0.06 × MoonLight × the cloud's direct factor) is stronger than the sun's, SkyAndTime turns the one
    directional light to the moon, cool (0.72, 0.82, 1.0), soft shadows fading in from 2° to 8° (`MoonLeads`). New moon: no
    change. The exposure is left alone, so the moon lifts the night instead of being exposed away.
  - Tests (`NightSkyTests`): Meeus 12.a/12.b sidereal time, rotation orthonormal, catalogue decode, Polaris / Vega / Arcturus
    against astropy within 0.1°, Meeus 47.a / 48.a, the moon against Horizons, the December 2026 new (9 Dec 00:50 UTC) and full
    moon (24 Dec 01:28 UTC), the bright limb towards the sun, NaN guards, moonlight in the look.
  - Not modelled: nutation and aberration (~0.006°), the moon's libration, planets.
  - *Northern lights* (2026-12-10, owner: "north of Trondheim, during winter months and clear skies, a chance of northern
    lights"; `tasks/aurora_20261210.md`). The rule is `Core/Aurora.cs` (pure, `AuroraTests`):
    `Aurora.For(utc, lat, lon, sunElevationDeg, cloudCover, seed, force)` → `AuroraState` (Strength, Activity, Chance,
    NightActive, NorthKm, PoleAzimuthDeg, Phase, Night).
    - *The night*: days since 2000-01-01 of the local evening (local solar time, switching at local noon) plus the seed; an
      integer hash gives one activity draw u per night, shared by every place (geomagnetic activity is global), so a reload and
      a friends room see the same night. A night is active where u < chance; the margin (chance − u)/0.12 sets how bright.
    - *Chance per night* = 0.75 × smoothstep(63.4°, 69.5°, lat) × season × (0.85 + 0.15 cos 4π(day − 80)/365.25)
      (the equinox peak, 0.7 at the solstices); season 1 within 100 days of 21 Dec (12 Sep – 31 Mar), 0 beyond 125 days.
      Over Oct–mid-Mar of three winters: Tromsø 65 % of nights, Bodø 43 %, Mosjøen ~22 %, Namsos 4 %, Trondheim and south 0.
    - *Through the night*: activity = margin × (0.3 + 0.35·swell + 0.75·burst), the swell a Gaussian (σ 3 h) on magnetic
      midnight (22:45 local solar time in Norway), three substorm bursts per night within ±3.5 h of it (rise ~10 min, decay
      e-fold 36 min, amplitude 0.4–1).
    - *Where*: the oval's latitude 72° − 5.5(1 − u)² − 0.7·burst (north of Tromsø on quiet nights, overhead there on middling
      ones, over Helgeland on the biggest); `NorthKm` = (oval − lat) × 111.2 km, towards magnetic north = the great-circle
      bearing to the geomagnetic pole (80.8° N 72.7° W, IGRF 2025; ≈ −25° from Tromsø).
    - *Seen*: × darkness (0 with the sun above −8°, nautical twilight being too bright; 1 below −14°, where the sky shader's
      night is complete, `_SkyDay` 0) × clear sky (1 − smoothstep(0.2, 0.85, CloudLook.Blocking): partly cloudy ~0.9,
      overcast 0). NORTHERN LIGHTS: ON (`&aurora=1`, GameController.Weather → `SkyAndTime.ForceAurora`; OFF is `0`) gives an active night with the biggest
      oval (darkness and cloud still apply); the stage log says `aurora: chance 0.56 tonight, active`.
    - *Light*: `SceneLook.Evaluate(…, aurora)` adds (0.004, 0.018, 0.009) × strength² to the sky ambient (half to the horizon,
      a fifth from the ground): nothing at normal activity, a faint green on snow in a strong burst. SkyAndTime also rebuilds
      the ambient probe on a green change now, and runs the aurora's clock (`_Aurora2.x`, 0.5–2× real time by strength²).
    - *Drawn* in Rally/Sky (same pass, `_Aurora` = strength, NorthKm, magnetic north azimuth, phase; skipped by a uniform
      branch when 0): two curtains, each a sheet along the magnetic latitude circle leaning with the field (inclination ~78°:
      0.21 km south per km up, so the rays converge on the magnetic zenith south of the zenith), the second fainter and
      70–100 km further north. One analytic crossing of the view ray per curtain gives the height (with the earth curving away)
      and the place along it: no ray march. Folds (two drifting waves and a noise, ±~70 km), rays (noise along the sheet, blended
      to their mean where a ray is finer than a pixel), brightness along the arc; profile: a sharp lower edge at 100–114 km, green
      fading over 50 km, rays of ragged length (each ends at its own 150–280 km), weak 630 nm red only above ~230 km, a thin magenta N2 fringe at 90–105 km (under the green, so it reads pink, not tan) only when strong, blue-violet
      on tops above the earth's shadow height in twilight; a soft green glow at the base. Linear green (0.10, 1, 0.25) ≈ sRGB
      #5cff8a. Brightness = 0.12 × strength^1.5 (a quiet arc about the Milky Way, a burst ~5× brighter), capped at 0.15 before
      `_SkyDim` (far under the bloom threshold 0.9: no halo), dithered (interleaved gradient noise) against banding; NaN-safe (divides clamped, final clamp).
      Before the haze and the clouds (which hide it); the stars (Rally/Stars, additive, later) shine through it. Cost: six
      value-noise lookups and ~60 ALU per sky pixel, only on aurora nights.

- **Winter roads** (2026-12-09): the scene date also decides, with the car's latitude, height and bioclimatic section,
  whether the road is BARE, PACKED SNOW or ICE (`Core/WinterRoads.cs`); for now that changes only the grip with the
  player's tyres (`Vehicle/TyreGrip.cs`, see README.md "Settings, winter roads and tyres").
- **Winter look** (2026-12-10, `Core/SnowCover.cs`): the same window (ground cap 145 days; a metre up lengthens it by `WinterRoads.HeightDays`, less in spring since 2026-12-26) as the shader global
  `_SnowSeason` (`World/Shaders/SnowSeason.hlsl`, set and eased by `Gameplay/GameController.Snow.cs`; t = min(x + y·h, z),
  cover = smoothstep(t), leafless = smoothstep(t + w)). TerrainClipmap puts season snow into the snow layer and scales the
  others by (1 − snow), patchy by UTM-anchored noise, none on slopes past ~45°, and darkens forest land past the trees' 900 m
  draw distance (crowns over the snow); Verge.shader collapses plants under snow
  (where the ground under the root is white, 2026-12-12; was a per-plant hash) and browns / halves them while dormant; the deciduous bushes and saplings stay, above the snow too,
  and lose their leaves with the trees (`RallyLeafOff`, 2026-12-11): an open fan of dark twigs from the root
  (`Verge.shader BushTwigs`) instead of a leafy or brown ball; the juniper (colour alpha 0.5 in `VergeMesh`) stays green; Tree.shader replaces the
  foliage of `_Deciduous` materials (birch, mountain birch, shrub; VegetationRenderer sets it on its copies) with twigs in
  every pass and puts the snow load (`_TreeSnow`, `Core/TreeWinter`) on the crowns (see Forest, "Bare in winter").
  Roads, roofs, lakes unchanged.
- **Snow cover, snow light, May melt** (2026-12-12, `tasks/plan_20261212_snow.md`; owner's winter screenshot: big hard-edged
  blotches over bright green grass, a green verge band): the season snow is `RallySnowPatch` (`SnowSeason.hlsl`, C# twin
  `SnowCover.Patch` / `PatchThreshold` / `PatchFavour`): a point is white once the cover beats its threshold, made of fine
  UTM-anchored noise (1.3 / 3.7 / 11 m, periodic at 8192 m, the fine octaves fading out by 200 m and the edge widening with
  distance) and the terrain's favour (north faces and hollows by the vertex sky visibility keep the snow, south faces and open
  ridges lose it first). From cover 0.8 every point is white (verges and fields too: the verge tint, gravel band and the
  macro colour blotches are off under snow); patches only in the melt and the first snow. Thaw: bare ground beside the snow
  is dead straw-olive grass, wet and darker, with small meltwater puddles on flat grass and fields within ~150 m that mirror
  the sky and the sun. Verge herbs, the grass sward and junipers go where the ground under their root is white (the same rule
  with the slope from two more height reads while the cover is patchy). TerrainFar uses the rule at its far limit.
  Snow light (`RallySnowLight`, in the terrain's own shading, not in post): albedo ≤ 0.8, a wrapped terminator, a little
  cold blue scattered light where the sun is blocked, the shade lit by a sky-blue version of the ambient (same luminance),
  a soft shoulder above 1 (no clipped white) and glints of world-anchored 5 cm facets within 35 m at a low sun. Tree snow
  takes the same blue shade. Spring melt: `WinterRoads.SpringDays` (14 days at 59° N, 1.5 fewer per degree, 0 from ~68° N)
  off the half-length after mid-February, ground and road alike, not where the mountain cap holds; the birches' leaf-out
  is where it was. Lillehammer's valley is bare by 5 May (was 35 % white, gone ~16 May), Oslo by mid-April, Lillehammer at
  450 m patchy on 5 May, Rondane and Sognefjellet white in mid-May, Tromsø unchanged. Conifers carry more snow:
  `TreeWinter.DryLoad` 0.85 (was 0.7), a full load factor on spruce and pine (was 0.9), ±25 % per tree, clumps of two sizes on
  the upper side; birches a dusting (0.45).
- **Snow line and glaciers** (2026-12-11, `Core/SnowLine.cs`, `tasks/plan_20261211_snow_line_glaciers.md`; owner: Norway's summer
  snow line is about 2000 m, Rondane is bare in July): the height above which the mountains are white, by date and latitude.
  Summer 2200 m up to 62 °N (above Rondane's 2178 m, under Jotunheimen's 2300–2469 m tops), 130 m lower per degree north
  (Troms ~1250 m, Finnmark ~1100 m, never under 1000 m). Through a southern year: 600 m in winter, 900 m mid-May, 1600 m by
  20 June, the summer line 10 July – late August, 1500 m by 20 September, 900 m mid-October, 600 m mid-November; the heights
  scale with the summer line, the north melts 1.5 days/° later and whitens as much earlier; smoothstep between the points.
  `GameController.Snow` eases it into the global `_SnowLineM` (+ `WorldStyle.SnowLineOffset`) and `TileWorld.SetSnowLine`.
  TerrainClipmap and TerrainFar draw snow above it with the same rule (`RallyLineSnow`, `SnowSeason.hlsl`: a ±80 m ragged edge
  in world noise, none on faces past ~45°); it replaced the clipmap material's fixed `_SnowLine` (tree line + 300 m at 61 °N
  all year: ~1350 m, so Rondane was white in July). The splat bakes snow only above the summer line (`LandcoverSplat.SnowLine`
  = `SnowLine.Summer`). The season's window (`_SnowSeason`) still whitens everything below in winter.
  Glaciers: OSM `natural=glacier` (ways and multipolygon relations; `glacier:type` icefield / snowfield are the same tag) is the
  land-cover class `Glacier` (priority 8, under water): baked full snow all year, no trees (SR16 forest under it included), no
  verge plants (`VergeRules.Bare`). The clipmap draws the baked snow weight as blue-white ice with stretched crevasse streaks and
  grey dirty ice in its outer metres where no fresh snow lies (steepest faces stay rock). The car drives on a glacier and above
  the snow line as on off-road snow: `ISnowGround.SnowAt` (TileWorld: the coarse tile's cover class, else the height over the
  line) raises CarPowder's cover (powder, no mud). Data: Overpass query version 5 (`overpass5:`; ways in `AreaNatural`,
  relations with the lakes' outline limit, so Jostedalsbreen comes only from the bundle); `bake_osm.py` puts glacier ways in
  `osml` and cuts glacier relations at the cell edges and through their nunataks (`huge_pieces`), since the game reads one outer
  ring per area. Far terrain: `bake/bake_farice.py` → `data/farice/<I>_<J>.gtdm` (the far grid, cover in percent, 82 tiles
  with a glacier, 406 kB), manifest group `farice` → `BundleSource.FarIce` → the far heightmap's G channel (RGHalf).
  `TrackBake.Generator` 3. Tests: `SnowLineTests`, `GlacierTests`.
  Since 2026-12-12 the bundle's glaciers are NVE's 2018–19 inventory (official, NLOD; `bake_osm.py --glaciers`,
  `bake_farice.py --nve`, `tasks/plan_20261212_nveglacier.md`, source and licence in `bake/README.md`): the same
  `natural=glacier` areas in `osml`, so no game change; OSM's older outlines (mostly N50, ~11 % larger, retreated tongues
  still white) stay only on Svalbard / Jan Mayen and in the live Overpass fallback where the bundle has no cell.

## Ground fog over lakes, bogs and valley floors (2026-12-11, `tasks/ground_fog_20261211.md`)

Owner: "When weather conditions permit, add a little fog over lakes, steppes, in valleys". Norway has no steppes; read as
open flat low ground: bogs (myr), wet meadows and fields on valley floors. Thin radiation and steam fog, a few metres to a
few tens of metres thick, lying in patches that drift slowly with the wind; atmosphere, not a visibility hazard.

- **When** (`Core/GroundFog.cs`, pure, `Tests/EditMode/Core/GroundFogTests.cs`): two amounts 0..1, the product of factors
  shown in the debug window. *Land* (radiation fog): calm (1 under 1.5 m/s, 0 from 4 m/s) × dry (no fog from 1 mm/h) ×
  humid (MET `relative_humidity` 70 → 95 %; 0.8 where unknown: climate, chosen skies) × clear (low cloud stops the ground
  cooling: ×0.15 under a closed low deck) × time (rising from 16:30 to 21:00 solar time, all night, gone by 13:00, and burnt
  off as the sun climbs from 5° to 18°) × season (late September 1, late March 0.3); MET's own `fog_area_fraction` counts
  too. *Water*: the land's fog, or steam fog when open water is 6–14 °C warmer than the air (water ~17 °C in mid-August,
  never under 4 °C; the air from the forecast, else a climate guess for the date and hour), wind up to ~6 m/s — autumn
  evenings and mornings over lakes, frost smoke over open water in a cold winter (the sea, fjords, rivers and lakes not yet
  frozen; a frozen lake has the land's fog only, see G below). `&fog=0..1`
  (`on`/`off`) forces both amounts for screenshots.
- **Where** (`World/GroundFogField.cs`, `Tests/EditMode/World/GroundFogFieldTests.cs`): a 256 × 256 RGBA half-float texture
  of 32 m texels (8 km) around the car, rebuilt when the car is 1 km from its centre or more coarse tiles have loaded (checked
  every 15 s; 8 rows a frame, then one filter a frame, then the upload: ~40 steps, the longest about 7–20 ms in a dev build), from the coarse tiles' untouched DTM and the cover class
  LandcoverSplat wrote. R land source: bog 1, field/pasture 0.7, open land 0.45, scrub 0.35, forest and housing 0.2, rock 0,
  and valley floors up to 0.85 (ground 5 → 60 m under the mean within ~640 m: cold air pools there); G water: OSM water and
  the sea (ground under 0.8 m), but not a frozen lake (`TileWorld.FrozenLake`, the car's lake-ice rule): that texel counts as
  open land (R 0.45, radiation fog over the snow), and the field rebuilds when `TileWorld.LakeIceFrom` moves 25 m or more; B the pool's base, the lowest ground within ~130 m smoothed (on a lake its surface), so the
  fog lies flat in a hollow and thins out up the sides; A the thickness scale, 5 m on flat ground to 24 m in a deep valley.
  Unloaded ground is no source.
- **How** (`Presentation/GroundFogPass.cs`, `Presentation/Resources/GroundFog/GroundFog.shader`): one full-screen triangle
  blended over the frame before post-processing, injected from script on each game camera (no renderer asset change),
  reading only the depth texture (no `ConfigureInput`: asking for depth again switched URP to a depth prepass with depth
  priming and lost road ribbons and walls), with the camera's own inverse view-projection and the fog colour passed in. Per pixel the view ray's optical depth through density(y) = 0.005/m × source × patch ×
  e^-(y − base)/H is integrated analytically over 4 segments, each with its own field sample, so a car inside a valley
  pool sees the fog around it and a view from above sees it lying on the lake. Water writes no depth: a ray that ends
  under the base (a lake bed) stops at the base. Patches are value noise in UTM (256 m and 64 m) drifting at half the wind
  speed (0.3–3 m/s), covering more ground as the amount rises; the colour is the scene's fog colour, a little lifted, plus
  the sun's light scattered forward (gold towards a dawn sun, dark at night). Capped at 80 % so the road ahead stays
  readable. Fades over ~3 s, off in tunnels; at amount 0 no field is built and no pass drawn.
- **Cost**: one full-screen pass with 4 field samples per pixel, only while there is fog. A/B in the browser at 2560×1440,
  HIGH, GTX 1060, ABBA with `&fog=1` / `&fog=0` at Otta: 54.2 / 55.3 ms vs 54.8 / 53.8 ms average frame — not measurable
  there (the frame was bound elsewhere), so under the ~1 ms threshold for a QUALITY step and none was added. The field build
  costs ~40–60 ms spread over ~43 frames (longest step 6–12 ms in a dev build) when the car moves 1 km or tiles arrive.
- **Checked** in the browser (dev build, isolated headless Chrome, GTX 1060, 2026-09-20 07:45, CLEAR): the valley pool at Otta,
  mist on Mjøsa from Gjøvik, a band over Fokstumyra; none at noon in July; none on an overcast 4 m/s dawn (debug window).

## Sky, air and grade (2026-12-12, `tasks/plan_20261212_sky.md`)

Scenery plan Phase A: a physically based sky and aerial perspective, cloud shadows, slope mist and a colour grade, all
screen-wide, one path for WebGPU and WebGL 2.

- **Atmosphere tables** (`Presentation/AtmosphereLuts.cs`, `Presentation/Resources/Atmosphere/AtmosphereLut.shader`, maths in
  `World/Shaders/AtmosphereCommon.hlsl`): Hillaire 2020 after sebh/UnrealEngineSkyAtmosphere (MIT, notice in the file):
  Rayleigh 8 km, Mie 1.2 km (g 0.8) scaled by the day's haze, ozone, ground albedo 0.3, the earth's shadow (twilight).
  Transmittance 256×64 and multiple scattering 32×32 (64 directions × 20 steps) are rebuilt when the haze moves by 0.02;
  the sky view 192×108 (30 steps) and an **aerial-perspective atlas** (1024×32: 32 distance slices to 80 km on a squared
  scale × 32 azimuths from the sun × 32 elevations, rgb in-scatter, a transmittance; 12 steps) every frame. All fragment
  blits (`Graphics.Blit`) into ARGBHalf textures — no compute, no 3-D render targets. The atlas is camera-centred (not
  frustum froxels), so it does not depend on the screen. SkyAndTime owns them (`UpdateAir`), for the camera's height.
  Sun illuminance: `SceneLook.NoonIntensity` × `SkyGain` 12 (matched to the old sky's green at a 45° sun; scratchpad
  prototype `sky/proto`). Globals `_AtmoTransmittance`, `_AtmoMultiScatter`, `_AtmoSkyView`, `_AtmoAerial`, `_AtmoParams`
  (camera km, haze, illuminance, ready), `_AtmoParams2` (reach, sun azimuth, sun cos zenith).
- **Sky** (`Rally/Sky`): the atmosphere from the sky-view LUT once `_AtmoParams.w` is 1 (the old 8×4 march stays as the
  fallback: editor, first frame, `&atmo=0`); sun disc, moon, Milky Way, aurora and both cloud layers unchanged; the painted
  horizon haze only under cloud (the LUT's horizon is hazy itself).
- **Air pass** (`Presentation/AtmospherePass.cs` = `AtmosphereRender`, `Resources/Atmosphere/Atmosphere.shader`): one
  full-screen triangle injected from script just before the ground fog (`BeforeRenderingPostProcessing − 1`), from the depth
  texture (no `ConfigureInput`), blend `One, SrcAlpha`:
  - *aerial perspective* on every surface (far terrain, near terrain, houses, trees, water): surface × T + in-scatter from
    the atlas; the in-scatter greys to the fog colour × (1 − T) under cloud (0.85 × blocking) and at night (1 − SkyDay);
    the weather's exp² fog (URP, in each shader) keeps its share in front. Rondane at 34 km is ~64 % of the horizon
    colour in blue and warm towards a low sun; a hill at 5 km takes ~14 %.
  - *cloud shadows*: the surface → sun ray meets the cloud base (`AirLook.CloudBaseM`: the lifting condensation level from
    the forecast, 500–2500 m over the camera's height, 1200 m when unknown) where a 256² tileable noise (`AirLook.CloudNoise`,
    fBm rank-equalised so a threshold of 1 − c covers the share c), fixed in UTM (period 16.4 km plus a rotated second scale) and
    drifting downwind at 1.5 × the surface wind, is thresholded by the sky's deck cover (`CloudLook.Deck`); the lit ground
    loses `AirLook.CloudShadow` (up to 0.5: none overcast, under a 2° sun, at night, in tunnels).
  - *slope mist* (`AirLook.SlopeMist`): a patchy band at the cloud base (150–900 m over the valley, ±50–120 m) when the air is
    near saturation (humidity 83 → 97 %), low cloud or rain about, wind under ~5–10 m/s, not in fog weather; the band
    integrated exactly along the ray (erf), its patchiness read where the ray crosses the band's middle (sky pixels to 8 km),
    capped at 75 %. `&mist=0..1` forces it.
- **Fog** (`Core/FarView.FogDensity(…, aerial)`): while the far terrain and the air pass draw, the URP exp² fog keeps only
  the weather's haze (0 on a clear day); without far tiles the style fog stays (it hides the world's end).
- **Grade** (`AirLook.Grade`, SkyAndTime's runtime Volume): URP split toning — highlights up to (0.60, 0.53, 0.42) at a low
  sun, ~(0.535, 0.51, 0.47) at noon, shade (0.45, 0.505, 0.57), both flatter under cloud, no warm at night; bloom threshold
  1.1 by day (snow and water glints, the sun), 0.8 at night (lamps), intensity the style's × (1 + 0.3 golden hour); a style
  without bloom keeps none. Tonemapping stays ACES (checked: shade not crushed, see the plan's review).
- `&atmo=0` turns all of it off (old sky, clear-air exp² fog): A/B in one build. Tests `AirLookTests`.

## Boats: marinas, harbours, sailboats and rowing boats (2026-12-16, `tasks/plan_20261216_boats.md`)

- Data: `Resources/Boats/Harbours.bytes` from `bake/bake_harbours.py` (OSM leisure=marina, seamark harbour categories marina /
  fishing, harbour=yes, leisure=slipway; man_made=pier lines and areas within 150 / 300 m; capacity). Read by `HarbourTable`.
  Proposed: the same records as layer `osmh` of the bundle's poi group at the next bake.
- `World/Boats`: `BoatRules` (sizes, season: May–Sep and no snow at sea level, weather gates, seeds), `BoatPlacement` (berths
  along piers, moorings, winter rows on cradles; sailing courses on the sea across the wind; rowing courses on still lakes ≥ 2 km²
  15–150 m from the shore; `Survey`, the independent check), `BoatMesh` (original low-poly models, tarps, cradle, pier deck),
  `BoatLayer` (one harbour a frame within 1.5 km, instanced draws per model within 900 m, max 600; ferry lines NVDB 770 via
  `AddFerryLane`), shader `Rally/Boats` (instanced, vertex colour, cull off). `GameController.Boats.cs` wires date, weather and
  the scene clock; made and updated with the sights.
- Guards: `BoatTests` (14); `-previewBoats` survey (boats.txt).

## Birds: crows, pigeons, sparrows, tits, gulls, eagles, kestrels, summer passerines and ducks (2026-12-17, `tasks/plan_20261217_birds.md`; 2026-12-23: the seasons' birds, below)

- `World/Birds/BirdRules` (pure): a 128 m cell's `BirdSite` (houses in the cell and footprint share of the 3×3 cells, OSM
  fields, crown cover, height, tree line, distance to the sea, water) → `BirdHabitat` (City: share ≥ 20 % and ≥ 20 houses
  around; Town: ≥ 12 houses around; Mountain: over the tree line without houses; Farm; Forest; Open; Water). Rates in groups
  per km² (summer daylight), Poisson per cell, one RallyRandom stream per species (cell seed × day):

  | | City | Town | Farm | Forest | Open | Mountain | Water |
  |---|---|---|---|---|---|---|---|
  | hooded crow (1–3, winter 1–5) | 3 | 4 | 4 | 0.4 | 1.5 | 0.15 | 0.5 |
  | pigeon (4–20) | 4 | – | – | – | – | – | – |
  | house sparrow (3–10), houses near only | 3 | 5 | 5 | – | – | – | – |
  | great tit (1–3), in trees | 5 | 10 | 4 | 3 | 1 | – | – |
  | gull (1–6; 2–10 by the sea) | sea ≤ 300 m: 14 (city 21); ≤ 1.5 km: 3; inland towns / farms in summer 0.3 |
  | kestrel (1), hovering, May–Sep | – | – | 0.1 | – | 0.08 | 0.05 | – |
  | chaffinch (1–3), Apr–Sep | 2 | 6 | 4 | 12 | 2 | – | – |
  | fieldfare (2–8), Apr–Oct | – | 3 | 5 | 1.5 | 3 | 0.5 | – |
  | white wagtail (1–2), Apr–Sep, +2 by the sea | 1 | 4 | 4 | – | 0.5 | – | – |
  | barn swallow (2–6), looping 2–8 m up, May–Sep | – | 1 | 4 | – | – | – | 1.5 (fresh) |
  | magpie (1–3), houses near only | 2 | 3 | 3 | – | – | – | – |
  | mallard (2–6, winter 4–15) | per km² of the cell's open fresh water 4, of sea 1 (9 samples per cell) |
  | common eider (3–15) | per km² of the cell's sea 5 |

  Crows ×1.5 within 300 m of the sea; winter (Nov–Mar): tits in the woods ×0.5, in gardens ×1.2, sparrows ×0.9, inland gulls 0,
  crows ×0.7 in groups of 1–5, inland north of 66° ×0.3; the summer visitors are gone (`Season`; the months in this table are the south's lowland, see below). Ducks sit on open water only
  (`IBirdWorld.OpenWater`: the sea, or a lake / river at least 0.3 m deep that `TileWorld.FrozenLake` does not freeze). `Activity`: 0 under −6° sun, 0.3–0.5 in twilight, songbirds and pigeons 0 from 23 to 04 local;
  `WeatherFactor`: > 2 mm/h halves them, fog or rain keeps eagles down. Eagles per 2 km cell and 30 min slot of the scene clock:
  white-tailed (sea ≤ 2.5 km, ground < 600 m) 0.02 north of 63°, 0.012 in the west, 0.004 further south, ×0.3 over a city;
  golden (sea > 2.5 km or north of 65°; ground ≥ 300 m or relief ≥ 250 m; never over a city) 0.006. A soaring eagle's circle
  (60–150 m, 80–250 m up) drifts in from ~1.5 km, circles for 15–20 min and drifts out (`EagleCentre`). Measured with the rules
  (`BirdTests`): 10 km of village in June passes ~34 crows, ~45 sparrows, ~27 tits, ~15 chaffinches, ~41 fieldfares, ~25 magpies within their draw range; 10 km of farmland ~1 kestrel; a km² of lake ~15 mallards, of coastal sea ~39 eiders; 2 km of city ~39 pigeons;
  an hour's drive on the Lofoten coast shows a white-tailed eagle in ~47 % of drives, on the Skagerrak ~11 %, an hour in the
  mountains a golden eagle in ~17 %, flat inland lowland never.
- `BirdLayer`: plans cells within 480 m (NEAR 350 m) nearest first, two a frame within the streaming budget (one every 0.25 s
  without), drops them 200 m further out; places each group (`Place`: ground clear of houses and water on the drawn top —
  the ground over a tunnel —, perched in the nearest real tree's crown from the TreeIndex, gulls on the sea at its level, flocks
  looping 12–30 m over their cell); ground flocks within `FlushM` of a moving car take off away from it and land 8–60 m on
  (clear of houses and water), half the crows on a carriageway hop to the verge. Draws with `Graphics.RenderMeshInstanced` per
  species and wing pose (`BirdModels`: original low-poly models, 106–154 vertices, real sizes; folded, up, glide, down; built on first use) with the
  boats' shader `Rally/Boats`, no shadows, no GameObjects or colliders; at most 160 birds (NEAR 70), each species within its
  reach (sparrow / tit 70 m, pigeon 180 m, crow 250 m, gull 350 m, eagles 1.2 km; NEAR ×0.75 but the eagles).
  `TileBirdWorld`: houses binned once per tile into 128 m cells (count, footprint area, box indices for the in-house test), the
  cover class and crown (LandcoverSplat), sea from the tile DTM (as the boats) and, beyond the loaded tiles, from Artsdatabanken's
  bioclimate grid (an unmapped cell beside an oceanic one), alpine zones for the eagles' mountains.
- `GameController.Birds.cs`: date, sun at the camera and weather once a second from the scene clock; made, updated and disposed
  with the sights; NEAR from the phone budget (`world.Scheduler.Budget < 1`). `&birds=0` off, `&birds=N` rates ×N.
- Guards: `BirdTests`; `-previewBirds` survey (birds.txt: in a house, in water, off the drawn ground, perched without a
  tree, pigeons outside a city, sparrows without houses, gulls where they have no rate, ducks / gulls not on open water, a species where or
  when it has no rate, the species of 2026-12-23 on a road, a flying loop through ground, bridge or roof, waxwings not in a broadleaf tree,
  eagles in the wrong place = 0; CPU, draw calls, memory) and close-ups `40_birds_*`, and `41_birds_*_15m` as the driver sees them.

### Farms: pastures, spring work, harvest (2026-12-25, `tasks/plan_20261225_farm_life.md`)

Owner: "In April may just after snow dissapears one should see tractors on some fields plowing. In September on should see them harvesting. Cows, horses should be in enclosed areas near farms."

- **Where** (`World/Farm/FarmPlanner`, pure, once per coarse tile within 700 m, in steps of 1 ms a frame): a mask of 8 m squares. Open to farming is OSM `farmland` / `meadow`, and, as
  most Norwegian fields are not in OSM, land within 650 m of a farm building (register 241 house for animals and fodder, 249 other farm building; OSM barn, cowshed, stable without a code) that no map
  names and that has no trees in the forest map. Closed: 13 m from the edge of a road's carriageway, tracks, paths, rails, streams, lakes, bog, mapped fences, houses (farm buildings 9 m,
  homes 24 m), power poles, sports grounds, runways, slopes over 0.2 (pasture 0.3), land with over 24 homes round it, the tile's edge. Only within 210 m of a road cars drive on.
- **Pastures**: beside the largest animal house of a yard, for 62 % of the farms in grass country and 30 % in the grain districts: up to 88 × 58 m for 3–11 cattle, 60 × 40 m for 1–4 horses. In the nearest
  free place within ~90 m, along the road or the barn's wall, never across a field's edge, the gate towards the barn. Fence (`FarmFence`, the scenery's shaders): wooden posts with two electric
  wires or sheep netting; for horses wooden rails (brown, some white) or white tape. Drawn, not solid, as the other field fences.
- **Fields** (`FarmField`): from points in a seeded order, a strip grown row by row (5 m) along the nearest track, road, stream or field edge, at most 320 × 210 m, its ends straightened: 48 rows with a from and a
  to. 0.6 ha at least; about 45 a tile round Lena on Toten. **Grain or grass** (`FarmRules.GrainShare`): a table of the grain districts (Østfold 0.8 … Toten 0.62, Innherred 0.6, Jæren 0.15, none in the
  west and the north) with the height grain grows to. The shares are general knowledge, not measured.
- **The year** (`FarmRules`, `FieldYear`, pure): spring work from the day the game's own snow (`SnowCover`) has under a tenth left there, not before 5 April, begun over 19 days (Jæren 5 April, Toten
  at 220 m about 1 May, Målselv in late May): 90 % of the grain land and 20 % of the grass is ploughed, and harrowed, sown and rolled the next working day (five times over with the same tool). Grain is golden from ten days before the
  harvest: 16 August by the Oslofjord, + 3 days a degree north, + 4 days per 100 m, begun over 20 days; the straw of 70 % is baled one to three days later. Last silage from 1 September (earlier in the north) over 20 days: mown, baled in white film the next working day.
  Bales lie 16 days.
- **Hours**: tractors from 7:30–9 to 18–20, combines from 10:30–11:30 to 19–20:30, one field in five until 22 with its lights on; one Sunday in ten; not on 1 and 17 May. Rain stops a combine, mower or baler
  at once, a plough over 1 mm/h: the machine stands where it was. A machine drives 65 % of its hours, in stretches of nine minutes (`FarmRules.Driven`).
- **The way** (`FieldPath`): up one row and down the next with a loop on the headland, at real speeds (plough 1.6 m/s and 1.2–1.6 m wide, harrow 2.2 m/s and 4 m, combine 0.95 m/s and 3.6 m);
  the place follows from the seconds of driving done, so from the clock: a friends room sees the same machine at the same spot. Counted with the rules at 13:00: 1.4 machines per 2 × 2 km on Toten in
  the first week of May, 0.6 on Jæren in mid April, 0.4–0.5 on Toten in September, 0.1–0.4 round Verdal, next to none round Voss.
- **Drawing**: one shared grid a field (48 × 33 points, `Farm/Field.shader` laid on the drawn ground), its numbers in uniforms: no texture, no terrain tile built again. Standing grain is a second shared
  grid with walls and a moving front (`Farm/Crop.shader`). Machines, bales, gulls and crows behind the plough: `FarmMesh`, instanced with the boats' material. Dust in the vertex shader (`Farm/Dust.shader`).
- **Animals** (`Actors/LivestockLayer`, `HerdMotion`, `CattleMesh`, `HorseMesh`): Norwegian Red, plain and pied, black and white, beef cattle with calves; fjord horse, Dole, warmbloods. A herd keeps to a loose grid
  that moves about the pasture, grazes, and in some seven-minute slots lies down; from the clock alone, never within 1.2 m of the fence. They look up when a car passes. Cattle are out from about 5 May to
  10 October (27 October on the south-west coast; later out and earlier in further north and up), horses all year (45 % in December to February). A click shows the name.
- **Limits**: 18 animals within 260 m (phone 8 within 170 m), 9 fields within 430 m (phone 4 within 260 m), 4 machines (phone 2); three quarters once QUALITY halves the birds, then no dust and no shadows.
- **Cost**: no texture and no mesh of its own per field; a field is 3,000 triangles (standing grain as many again), a tractor with its tool 2,000–2,600, a combine with the waiting trailer 5,300, a cow or horse 3,600 near, a third and an eighth
  of that further off. The web build's main thread: 0.08 ms a frame on average round Lena, single frames to 11 ms while an animal's mesh is made (one in ten frames; everything else first used is spread too). Probe sections `farms.update`,
  `.farms.plan`, `.farms.pick`, `.farms.herds`. The GPU's share has not been measured on a quiet machine.
- Debug: `&farm=0` off; `&farm=cows`, `&farm=horses`: every pasture has them whatever the date; `&farm=plough`, `harrow`, `combine`, `mow`, `bale`: that work on the fields within 260 m.
- Checks: `FarmTests`; `PreviewShots -previewFarm "2026-04-28T14:00;…"` (`farm.txt`: on a road, in a house, in water, overlaps, trees in a field, out of the fence, all 0; pictures `45_farm_*`).

### Trains by the timetable (2026-12-26, `World/Trains/`, `tasks/plan_20261226_trains.md`)

- **Tables** (`Resources/Trains`, bake/README.md): `Timetable.bytes` (`TrainTable`) and `Lines.bytes` (`RailLines`: 4,260 km of track in 2,255 links with heights, 1,036 level crossings). A **state** is link * 2 + direction;
  a pattern's way is a `TrainLeg` per run without turning (Sørtoget turns at Kristiansand).
- **Time**: `OsloTime.ToLocal(Sky.Utc)`; Sundays and public holidays run the Sunday timetable. A train at its last station goes on as the next one out from the same track if its kind of train fits (`TrainClock.Day`), else it
  stands 5 minutes; one that starts stands there 10 minutes before (less when another train needs the track).
- **Types** (`TrainSets`): `For(operator, line, night, far)` says which trains share a line's work; the seeded choice is the same for everybody. `TrainMesh` builds a car from rows along the body, a front lofted from stations
  (`FrontOf`) and flat pieces for windows, doors and stripes; the paint is in the vertices as sRGB. A new paint is a `TrainPaint`, a line in `LookOf` and, if it has stripes, a case in `Stripes`.
- **Meetings**: the timetable does not say where trains pass on a single line. The baker gives each track of a passing loop one direction (`rail_graph.loops`) and searches a plan (`dispatch`): every trip moved by
  half minutes, or waiting at a station or in a loop (`TrainWait`); late, it runs faster until it is on time again (`TrainTable.Work`, the same rule in the baker's `timeline`).
- **Paint**: `TrainSets.OldPaintToo` is the one switch for old and new paint side by side.
- **Tracks** (`Roads/RailTracks`): a way of OSM that `RailLines.Carries` gets the table's height for its bed (`RibbonMesh.AreaSurfaceY`, still pulled to a road it crosses), a deck with piers over its bridges (no pier on a road)
  and a mouth at its tunnels; sidings, crossovers and dense tiles are drawn when trains use them. Other railways are as before.
- **Level crossings** (`Roads/LevelCrossings`): put among the tile's signal plants by `PlaceSignals`; the plant is dark until a train comes. A RACE's opponents get the stop lines of closed crossings on the stage (`OpponentRace.Stops`, `RaceTraffic.StopAt`), as far as tiles are loaded, like red lights. NVDB's own plant at 37 of the crossings is left out: it has no stop lines and no red lamp.
- **The border's booms** (2026-12-27, `Roads/BorderBooms`, `GameController.Border.cs`): 176 rows in `Resources/Border/Crossings.txt` (`bake/make_border_crossings.py`: what counts as leaving Norway is described there). Within
  600 m of the eye (250 m on phones) a row's boom is placed on the drawn road (`Plan`: post right of the traffic out, or left where only that side is free; both ends off carriageway and shoulder of every road near by its drawn width, else farther back on the same way, else beyond the next lane: 0 of 174 on a road, counted 2026-12-28 with the live map data), 440 vertices for 9 m in the signs'
  material and sheet, with box colliders on the boom itself. `LevelCrossings.Cap` brakes LEARNER; `TrafficNet.Shut` leaves out the road from the last junction with another way on, both directions. Raised where the stage goes
  through it (`StageThrough`) and within 600 m with FOLLOW MY GPS.
- **Sound** (`Traffic/TrainPass`, `Core/TrainNoise`, through `MoreOutside` to `OutsideChoir`): heard whole with the engine off, faintly beside an idling one. The nearest point of the train sounds; loudness by distance, speed
  and length, dull from afar, the tone falls as it goes by. Electric sets are steel wheels, a Di 4 its engine and rail joints; a crossing's bell rings within 160 m until the barriers are down. To listen: `RALLY_TRAIN_WAV=<file>` with `TrainPassTests`.
- **Budget**: within 2 % of the frame (0.3 ms of 60 frames a second); not measured yet. `GameController.TrainLimits` by DETAIL RANGE and QUALITY's step (AUTO goes down the same ladder). Far cars are 60–420 triangles, near ones
  250–1,300; one draw call a car, near cars within the shadow distance one more per cascade.

  | | trains at most | drawn to | full cars to | shadows to | mirror and glint |
  |---|---|---|---|---|---|
  | FULL (PC), all on | 5 | 3,000 m | 260 m | 160 m | yes |
  | FULL, far shadows off (step 2) | 5 | 3,000 m | 260 m | 80 m | yes |
  | FULL, full traffic off (step 3) | 3 | 3,000 m | 120 m | 80 m | no |
  | FULL, far traffic off (step 9) | 3 | 1,000 m | 120 m | 80 m | no |
  | NEAR (phones, tablets), all on | 2 | 900 m | 110 m | 50 m | no |
  | NEAR, full traffic off (step 3) | 1 | 900 m | 60 m | 50 m | no |
  | NEAR, far traffic off (step 9) | 1 | 500 m | 60 m | 50 m | no |
  | either, shadows off (step 12) | as above | as above | as above | none | no |

  Barriers are drawn to 600 m, on phones 250 m. The places of all trains are looked up twice a second (0.2–0.3 ms on a PC), those near every frame; a car's mesh and about a kilometre of track are made a frame.
- **Memory**: no textures. The tables take 2.6 MB for the whole country, wherever one drives (tracks, ways and patterns 1.9, the index of the tracks 0.25, two days' trains 0.45; the 0.26 MB of files are let go once read). Meshes only where
  trains are drawn: a car 3–25 KB far and up to 84 KB near, a train 130–440 KB, at most 24 unused ones kept (all types together would be 5 MB); 30 s after the last train they and the track's heights are freed.
  Measured in the web build, wasm heap in use, against `&trains=0` (which still reads the tables, about 2 MB: the tracks need them). Hjerkinn and 11.5 km of rv29: 2 to 3 MB more on a PC, -3 to +8 at 393x852.
  Lillestrøm station at 393x852, nine pairs: 8 MB more on average, single pairs from 95 less to 73 more. On a PC, four pairs: 71 MB more on average. Neither is held by the trains: every store of the game is as large with as without
  them (`&memlog=parts`), their code allocates about 5 MB in all while loading (`&memlog=alloc`; roads and houses allocate over 1,000), and after a full collection the run with trains held 10 MB less once and 16 more once.
  The managed heap grows in steps of up to 190 MB, and which step it ends on depends on when it is collected.
  Sound: 0.9 MB of loops (`TrainNoise`) while one listens near a train with the engine off, freed with `OutsideChoir`'s.
- **Not done**: freight trains, catenary, doors that open, platforms; 79 pairs of trains on a weekday and 34 on a Sunday still stand in each other somewhere (a survey of every 10 s of daylight).
- Links: `&trains=0`, `&trains=<seconds>` (the next train here passes then). Tests: `TrainTests`, `TrainPassTests`.

### Trout (2026-12-23, `tasks/plan_20261223_wind_and_trout.md`)

- `World/Trout/TroutRules` (pure): `Activity` 0..1 = light (1 round sunset and sunrise, 0.12 at a high sun, more under cloud, 0.15 in the dark) × still
  (1 to 2.5 m/s of mean wind, 0 from 8) × dry (0 from 3 mm/h) × season (May to mid-September full, none November to March) × mild air; `Rise`: per 50 m
  cell and 12 s of the scene's clock a seeded chance (0.1 × activity), a place, a time, a size (22–45 cm), one in six a leap; `Pose`: the leap's arc, turn and bend.
- `TroutLayer`: asks the cells within 150 m of the camera (90 m and no drops once QUALITY has the water's reflection off), then the lake
  (`Water.FrozenLakeAt` from 30 m up: any lake, never the sea, a river or ice); hands the four strongest rings to the water shader
  (`_TroutRings`, nothing evaluated without one) and draws fish and drops instanced with the boats' material. `TroutMesh`: brown trout in code, ~200 triangles.
- Checks: `TroutTests`; `-previewWind … -previewTrout` shoots a leap frame by frame. Debug: `&trout=0`, a line in the debug window.

### Sea mammals (2026-12-23, `tasks/plan_20261223_sea_mammals_and_names.md`)

- `SeaMammalRules` (pure): a group per 1 km cell, species and 10 min slot of the scene's clock, by a seeded chance (`Rate`: latitude, longitude,
  month); `Pose` gives every member's place, act (roll, fluke, breach, head) and the age of its last breath from the clock alone, so a room agrees. Every
  surfacing lies whole inside the slot. Regions and rates are general knowledge set for a drive; change them in `Rate`.
- `SeaMammalLayer`: asks the 5 × 5 km of cells round the camera, two a frame. A group needs clear sea along its course (`Clear`: the species' distance to the shore,
  250 m to ferry lines and harbours), judged by the far heights, which every player has. The loaded tiles, bridge decks and boats only hide a group (`Blocked`). The game
  knows no sea depth: the distance to land stands for it. Skerries for seals come from the loaded tiles (`Skerry`: rock 0.55–2.6 m high, sea on 7 of 8 sides 70 m out).
- Of eight tries in a cell the clear one nearest to land is taken (`Shore`), and an animal is drawn larger with the distance (`SeaMammalRules.Seen`: true size to 20 body
  lengths, 1.7 times from 100), or no driver would see one.
- Drawn with the boats' instanced material, one batch a model, no shadows; blow and white water are flecks in one small mesh each. The water shader is
  not touched; `Swell` repeats its vertex swell on the CPU, **so change both together**.
- `&whales=0` off, `&whales=N` N times the rates, `&whales=review` one group of every kind on the nearest open water. The debug window and the log list the groups.

### Names on a click (2026-12-23, `tasks/plan_20261223_sea_mammals_and_names.md`)

- `Core/ClickTap`: a click is a press on the view let go within 0.4 s and 1.5 % (finger 4 %) of the screen's shorter side; a press over a control
  (`HudController.IsOverUi`) is the control's. One slot per finger, so a finger on GAS does not disturb a tap by another.
- `Core/AnimalPick`: every animal layer implements `IAnimalNames.Offer(pick)` and offers the animals it draws now, each with a function that says where it is
  later. Score = pixels outside its outline / reach + metres / 300. Asked on a click only. **A new layer joins in `GameController.AnimalLayers`.**
- `BirdLayer.Names.cs` poses the birds once more to answer and keeps no list per frame; names from `BirdNames.Of`. `Actors/AnimalNames` has the
  mammals' names. The trout answers for the fish and its rings.
- `GameController.AnimalNames.cs`: in sight = drawn ground along the line, `TileWorld.ClearView` for houses, at most 30 m of wood; the label is
  `HudController.ShowAnimal` (`.animalTag`), 4 s. The log says `animal: NAME, N m away`.
- A bird's offer also carries its species and sex (`AnimalFound.Bird`, `Sex`): MY BIRDS (2026-12-25, `unity/README.md`).

### The seasons' birds (2026-12-23, `tasks/plan_20261223_seasonal_birds.md`)

- Sixteen species at the end of `BirdSpecies` (own seeded streams, so the older ones' plans do not move) and two models that are never
  planned, `MallardHen` and `EiderHen` (`ModelOf`: half of a flock; all of it while the drakes moult, July to late September / mid
  October). Rates in groups per km² at full numbers:

  | | City | Town | Farm | Forest | Open | Mountain | Water / shore | When (59.5° N, sea level) |
  |---|---|---|---|---|---|---|---|---|
  | raven (1–2) | – | 0.05 | 0.1 | 0.1 | 0.15 | 0.1 | sea 0.05 | all year |
  | bullfinch (1–2, winter 2–6), 45 % on the ground | 0.4 | 1.2 | 0.5 | 0.25 | – | – | – | the winter rules; summer: forest 0.25, town 0.1 |
  | waxwing (10–35), in broadleaf trees, 40 % wheeling | 0.6 | 0.6 | 0.08 | – | – | – | – | 15 Oct–5 Nov … 5 Jan–20 Feb, the north 2 days earlier per degree and gone 6 |
  | snow bunting (8–30; fell 1–2) | – | – | 0.35 | – | 0.2 | 0.3 | – | lowland 7 Mar–20 Apr, 5 Oct–4 Dec, ×1.5 near the sea; fell in summer |
  | long-tailed duck (4–18) | – | – | – | – | – | – | sea 0.4 (60°) to 1.4 (66°) | 10 Oct–5 Nov … 10 Apr–10 May |
  | goldeneye (1–4, winter 3–10) | – | – | – | – | – | – | fresh 0.6; sea 0.5 in winter | all year |
  | arctic tern (2–7), in the air | – | shore 0.4 (60°) to 1.2 (64°) | same | same | same | same | same; northern and fell lakes 0.15 | 1–14 May … 28 Jul–25 Aug |
  | puffin (3–12) | – | – | – | – | – | – | sea 4 within 5 km of its cliffs, 0 from 20 km | 1–20 Apr … 28 Jul–20 Aug |
  | kittiwake (3–12) | at sea ≤ 300 m: 2.5 within 5 km of its cliffs and towns, else 0.2 over the sea north of 62° | | | | | | | 25 Feb–25 Mar … 10 Aug–10 Sep |
  | starling (1–4, flocks 12–40 from July at ×0.4) | 0.3 | 0.8 | 1.2 | – | 0.1 | – | – | 8–30 Mar … 25 Sep–31 Oct; Jæren ×1.3, 0.3 of them all winter |
  | lapwing (1–4, from July 4–15) | – | – | 0.08, coast 0.15, Jæren 0.6 | – | – | – | – | 8–28 Mar … 20 Jul–25 Sep |
  | curlew (1–2) | – | – | 0.1, coast 0.2 | – | coast 0.15 | – | – | 1–18 Apr … 10 Jul–5 Sep |
  | redwing (1–3, leaving 5–20 at ×0.5) | – | 0.5 | 0.5 | 1.2 | 0.5 | – | – | 1–20 Apr … 22 Sep–1 Nov |
  | swift (3–10), in the air | 1.2 | 0.6 | 0.05 | – | – | – | – | 12–25 May … 30 Jul–22 Aug; ×0.2 north of 66°, none from 69.5° |
  | black-throated diver (1–2) | – | – | – | – | – | – | lakes over 100 m a.s.l. 0.2 | 20 Apr–8 May … 1 Sep–5 Oct |
  | pink-footed goose (20–50), 40 % in a V | – | – | inner Trondheimsfjord 0.6, Vesterålen 0.4, west coast 0.15 | – | – | – | – | 12 Apr–20 May, 9 Sep–22 Oct; Vesterålen 2–28 May; west coast 19 Sep–6 Nov |

- **The map comes late** (2026-12-25, `BirdLayer`). A cell's site, an eagle cell's and the cached distance to the sea carry how many of the 25 tiles round them were in (`Seen`; a cell also at how many of its points the 1 m ground was, `SeenByCell`); when more are, they are read again
  (`Reread`, one cell and one eagle cell a frame). The seeds are the cell's, so a group that both sites plan is the same group and keeps its birds. A group with no place yet (no trees) waits and is tried again at 60 visits
  (`Waiting`). The survey line "running against fresh" compares the running layer with one planned from nothing: 0 is right. `-previewBirdsOnly`: the survey without pictures.
- **Bird watching sites** (2026-12-25, `BirdRules.Places.cs`): `Places` holds the 25 sites of `birdsites.json` (id, viewpoint, species), each species with twelve digits, one a month: its share of all
  bird records within 3 km that month (GBIF.org, 2010 to 2026; about 7 per mille a step, under a fifth of its best month left out). `PlanPlace`, called once at the end of `PlanCell`, adds groups from
  random numbers of its own, so the ordinary ones stay put; `PlaceRate` is the same as a rate and is part of `Rate`. Groups per km²: `PlaceStep` × the digit (eased from mid-month to mid-month, 0 in a
  month with a 0) × nearness (12 at the viewpoint: a duck is seen from the car to 100 m or so, a small bird to 50; 2 at 200 m, 1 at 500 m, 0.3 at 1.5 km) × `Room` (the share of the cell the species can use; the water and its edge count twice). `BirdGroup.Place` marks them, and each tries ten spots in its cell, the nearest to the viewpoint first: waders of a
  site are placed at the water. The digits do not go through `Season`: they are the place's own months. Not in the list: species without a model (ruff, bar-tailed godwit, Steller's eider, twite),
  and birds that cannot swim on that water in the game (grebes and small divers on the sea, scoters and cormorants on lakes). Tests: `BirdPlaceTests`; survey: `-previewBirds` says what the site added.
  Everywhere: when more birds are planned than may be drawn (`DrawCap`, unchanged), `BirdLayer.Draw(look:)` takes the groups in view first and then the others, nearest first in both.
- **Where and when the others live** (2026-12-25, `BirdRules.Range.cs`; the shares and rates stay in `BirdRules.cs`): parts of the country (`OuterWest`, `InnerNorth`, `Varanger`, `Taiga`, `Mild`) and `Winterers`, the migrants of which a
  part stays the winter on the mild coast. `Season` = the ramps of arrival and departure (`Travels`) or, if more, that part. In winter robin, wood pigeon, rock pipit, turnstone and redshank share the groups of tits, crows and gulls, as their
  summer hosts are gone. `BirdRangeTests` holds 148 species against a table by month and 15 parts of the country made from GBIF's counts (share of all bird records there and then): `x` must be there, `.` must be all but gone, `m` and `g` are
  known differences let be. A change that moves a bird out of its season fails there. Older numbers of single shares in this file may be a little off since then: the code is right.
- **Owls** (2026-12-25, `BirdRules.Owls.cs`; values after the hens). `OwlRegion(owl, lat, lon, sea)` is the one place for where an owl lives (0..1 by region, also for the voices); `EagleOwlGround` its land from the terrain:
  on the coast 0.3 on low ground to 1 on crags (70 m of relief within 300 m); inland at most 0.5, only with 70-140 m of relief within 300 m and 60-150 m of fall within 600 m, 50 m under the tree line
  (`BirdSite.SteepM` / `DropM`, 16 heights a cell). `RodentYear`: 0.25..1 over 3.75 years with the peaks of Hedmark (2007 ... 2022), the north set later by a guess. Rates in groups per km² before region and year: eagle owl 0.03, Ural owl 0.008,
  great grey 0.014 (was 0.07), Tengmalm's 0.05, long-eared 0.05 on farms, snowy 0.03 on the fell, pygmy 0.1, in winter 0.2 (was 0.16 and 0.35), hawk owl as before; the tawny and the short-eared owl keep their shares of crows
  and kestrels, times `OwlPart`; what they do not take stays the host's, so the other birds are where they were (`ThePlans...`). Compared with pairs: eagle owl 451-681, Ural owl about 20, great grey under 70 in 2015.
  Faces: `Form.Disc` with `Bands` (colours from the middle out), eyes on it (`Mark`, `EyeX`, `Shade`), `Brow` (crescents), `SideBars`, `BowTie`; up to 270 vertices an owl, 524 the great grey owl in flight (there is no far model of any bird; it is
  one rare bird at a time). `Out`: a `NightOwl` planned on the wing is out only with the sun under 2 degrees; `OwlActivity` 0.25 by day, 1 in the dusk, 0.6 in the dark. The figures, regions and sources are in the file. Never finds or nest places.
- **Females, fingers and flecks** (2026-12-25). 33 hens and `GreatNorthernDiverSummer` follow the 159 values that can be planned (`BirdRules.Planned`), models only. `BirdNames.HenOf` / `SpeciesOf` pair them;
  `BirdModels.Hens.cs` builds a hen from the male's `Form` in her own paint. `BirdRules.Female(species, member, group seed, date)` says who is one: `HenShare` 0.5 alternates (pairs), other shares are spread through the
  flock by the golden ratio; winter: goldeneye 0.6, scoters 0.4, blackbird 0.35, siskin, redpoll and crossbill 0.6 (but April to June), goosander and merganser 0.6 from October; songbirds 0.65 July to September
  (young birds look like hens), migrants 0.3 in April. `Eclipse`: when the drakes are brown. The shares are general knowledge, not counts. The plans did not move by a bit (`ThePlansAreAsTheyWereBeforeTheFemales`).
  `Form.Fingers` / `FingerLong`: feathers a side and their length (share of the half span; the wing ends before them, `Tip` wide), five vertices each; `Round`: a rounded end. `Flecks`: small triangles on breast and neck, squares on the
  closed wing. Legs are two crossed strips. At most 200 vertices still.
- **The 25 common birds** (2026-12-23, evening, `tasks/plan_20261223_common_birds.md`; values after `EiderHen`) are not planned beside the others but share their
  groups: `PlanCell` plans the hosts as before (`HostRate`), then `KinFor` turns a seeded share of a host's groups (`Share`: by habitat, latitude, height, season)
  into its neighbours, in the same place, with their own mode and flock size (`Kinship`):

  | host | shares its groups with (share at full numbers, south) |
  |---|---|
  | chaffinch | forest: willow warbler 0.26, robin 0.09, siskin 0.07, pied flycatcher 0.05, dunnock, wren, redstart 0.04, redpoll 0.02; gardens: willow warbler 0.18, robin 0.14, greenfinch 0.08, pied flycatcher 0.07; farms: willow warbler 0.25, yellowhammer 0.08. Toward the tree line and the north (`Boreal`): willow warbler 0.34, brambling 0.25, redpoll 0.13, bluethroat 0.05 |
  | great tit | gardens: blue tit 0.32, greenfinch 0.08; forest: willow tit 0.35 (north 0.7), goldcrest 0.22 (conifers), blue tit 0.1; winter also flocks of siskins and redpolls 0.015–0.06, blackbird 0.05 |
  | fieldfare | gardens: blackbird 0.4, wood pigeon 0.1; forest: blackbird 0.25, wood pigeon 0.15, song thrush 0.12; farms: wood pigeon 0.15, blackbird 0.12, bramblings in autumn 0.15; heath and bog: meadow pipit 0.4, wheatear 0.12, bluethroat 0.15 (tree line, north); fell: meadow pipit 0.6, wheatear 0.28 |
  | redwing | song thrush 0.35 in the forest, 0.2 elsewhere |
  | wagtail / swallow / brown ptarmigan | meadow pipit 0.15 and wheatear 0.2 on the coast / house martin 0.6 in towns, 0.2 on farms / meadow pipit 0.35 |
  | house sparrow / crow / city pigeon | yellowhammer 0.12 on farms / jackdaw 0.12–0.15 to Trøndelag / wood pigeon 0.12 |
  | herring gull (`Gull`) | by the sea: common gull 0.38 (winter 0.04–0.12), great black-backed gull 0.12; inland all common gulls |

  The 33 typical birds after them (`Guillemot` … `Redshank`, `tasks/plan_20261223_typical_birds.md`) share in the same way: crow (jay 0.28, Siberian jay 0.3, black woodpecker 0.12, hawk owl 0.06, cuckoo 0.05–0.06, osprey over
  lakes 0.1), great tit (great spotted woodpecker 0.03, crossbill, nuthatch 0.04), herring gull (black-headed gull 0.07–0.12, inland 0.4 of the common gulls; purple sandpiper 0.035 on winter shores; gannet; barnacle goose
  0.05 in Oslo), kittiwake (gannet 0.12 by its cliffs), eider (merganser 0.09, velvet scoter 0.08 in winter, black guillemot 0.02–0.1, guillemot 0.05 in winter, 0.2 by its cliffs), mallard (tufted duck 0.14, wigeon 0.06–0.16, goosander
  0.12, mute swan 0.1), whooper swan (mute swan 0.4), greylag goose (Canada goose 0.25, barnacle goose 0.4–0.45), oystercatcher (redshank 0.18, turnstone 0.04–0.14, shelduck 0.1), black-throated diver (red-throated 0.3–0.6), golden
  plover (dotterel 0.13, long-tailed skua 0.12), kestrel (rough-legged buzzard 0.55 on the fell, common buzzard 0.4 on the south's farms), raven (goshawk 0.12 in woods), fieldfare (ring ouzel 0.08–0.1 round the tree line).
  The 51 after them (`Razorbill` … `SpottedFlycatcher`, `tasks/plan_20261223_more_birds.md`; 150 species in all) share in the same way, some of them with hosts that shared nothing before:

  | host | shares its groups with (full numbers) |
  |---|---|
  | eider | razorbill 0.04 in winter, 0.12 by its cliffs; common scoter 0.05 / 0.01; winter: little auk 0.02–0.05, king eider to 0.12 (68–70° N), great northern diver 0.03 (Skagerrak 0.01) |
  | herring gull | lesser black-backed gull 0.1 in summer (north of 64° 0.03), glaucous gull 0.05 in winter from 69°, fulmar 0.01–0.04 over the outer sea, dunlin 0.04 on shores from late July to September |
  | cormorant / Arctic tern / kittiwake | shag 0.4 (Skagerrak 0.1) / common tern 0.45–0.65 to 60.5°, none from 67°, Arctic skua 0.12 from 63.5° / fulmar 0.08 by the cliffs |
  | mallard | lakes: teal 0.14; to 200 m a.s.l. in the south great crested grebe 0.1, coot 0.12, moorhen 0.05; 63.5–69° Slavonian grebe 0.08; fell and north red-necked phalarope 0.12 |
  | oystercatcher / greylag goose | ringed plover 0.12 / brent goose 0.3 on the west coast 18–31 May and 3–26 September |
  | willow ptarmigan (both dresses) / golden plover | rock ptarmigan to 0.4, from 100 m over the tree line, Lapland bunting 0.12 (summer) / dunlin 0.12 |
  | redwing on bogs | reed bunting 0.3, snipe 0.15, whinchat 0.15, yellow wagtail 0.12 (not in the west); woods: woodcock 0.03 |
  | black grouse, capercaillie | hazel grouse 0.35 in dense spruce, not in the west; woodcock 0.15 |
  | crow | rook 0.25 on farms round the inner Trondheimsfjord and Hedmarken, nutcracker 0.1, tawny owl 0.08, green woodpecker 0.06 (woods, south), great grey shrike 0.04 on northern bogs |
  | sparrow / magpie / pigeon | tree sparrow 0.2, goldfinch 0.05 / collared dove 0.03–0.06 within 3 km of the sea, sparrowhawk 0.015 / collared dove 0.04 |
  | chaffinch / great tit | blackcap 0.04–0.06, spotted flycatcher 0.05, linnet 0.06 on farms / crested tit 0.045, treecreeper 0.02, long-tailed tit 0.01–0.02 |
  | fieldfare / wagtail / swallow | farms: skylark 0.1, whinchat 0.04 / skylark 0.1, rock pipit 0.3 on open shores, yellow wagtail 0.05 / sand martin 0.1, over lakes 0.2 |
  | raven / kestrel | sparrowhawk 0.15–0.3, peregrine 0.05, coast 0.12 / short-eared owl 0.2 |
  | dipper / common sandpiper / curlew | grey wagtail 0.35 / greenshank to 0.25 in the north and up / whimbrel 0.05 (62°) to 0.6 (67°) |

  `Activity`: the woodcock and the tawny owl are out at dusk and dawn only (sun 2° to −8°, 1° to −10°). `OnTrunk`: the treecreeper sits on the bark and climbs. `BirdNames.Of`: the Norwegian and English
  name of every species (`SpeciesOf`: the white ptarmigan and the hens are models of one).
  The common sandpiper and the dipper alone have rates of their own (0.4 and 0.2 per km² at the edge of fresh water; the sandpiper also at the sea's). The total of a place and month is what it was, to the group; a group that
  stays the host's is where it was. `Rate` gives the rate of a species with what it gives and takes. Before a bird has come and after it has left, the group is the host's.
- Draw calls: on the coast +1–2.4 on average for the two more gulls (Vardø in June 9 → 11.4), +0–0.9 elsewhere. NEAR (the phone budget) draws the common gull with the
  herring gull's model at 0.75 of its size.
- All species have the rounded `BirdModels` since the evening of 2026-12-23 (owner: "go for the new bird look"); `BirdMesh` only turns them into meshes. Sizes, rates, seeds and
  behaviour of the older species did not change. New in the build: a bent neck (`NeckBow`), legs trailing in flight (`Trail`: heron, crane), a cocked tail, a wing bar.
- `BirdPose.Afloat`: gulls, geese, swans and cormorants on the water are drawn without legs.
- `Season(species, site, date)` (0–1, multiplies the rate) replaces the month table `InSeason`: `Stays` has the first arrivals, full
  numbers, first to leave and last gone at 59.5° N, shifted 2–3 days per degree north and per 100 m up (spring later, autumn earlier; the
  west coast south of Stad a week early in spring). It is exactly 1 in high summer: `TheOldSpeciesAreWhereTheyWereInHighSummerAndMidwinter`
  holds the older species' plans to the bit. Changed seasons of older species: kestrel, swallow, chaffinch, wagtail, fieldfare, greylag
  goose, oystercatcher, crane, golden plover (also flocks on fields in spring), the ptarmigan's white dress (to about 2 May and from 29 October at
  1000 m), `Winter` by place (November–March in the south's lowland, to 10 October–30 April), fieldfares in flocks of 5–20 while they leave.
- `Passage`: arrival to some weeks past full numbers, and the departure; geese and cranes then fly over in a V.
- Placement: the new species never stand on a road or deck (`IBirdWorld.OnRoad`) nor land there; perched waxwings only in a broadleaf tree
  (`Tree(…, broadleaf)`), none without one; perched birds in the outer crown (`OnTheCrown`), not hidden in it; the black-throated diver on lakes only (the red-throated at sea too since 2026-12-25); `ClearLoop` lifts every flying loop, the
  older species' too, over the ground, bridge decks and roofs it crosses, and terns and puffins fly only where their loop is open water.
- `Resnap` (a cell a frame) places a group again when the map under it has changed since it was planned (`Stale`): a tile scatters its trees
  anew when its houses and roads land, water and houses come in late; birds were left in the air, in water and flying through roofs
  (Oslo: 80 perched birds without a tree at ×8 rates; Vardø: 6 in water). A cell whose own water or height (> 20 m) has changed is planned
  again (Værøy was planned as open sea and stayed without land birds).
- `Draught`: how deep a model swims; ducks, diver, puffin and kittiwake have no legs (they showed through the water).
- Flight: `Cloud` species (starling, waxwing, tern, kittiwake, swift, lapwing) each go their own way about the flock's middle; terns drop to the water.
- `BirdModels` (the new species, and the mallard and eider again, drake and hen: their old heads floated off the body; colours are given as seen on the screen and turned to linear light, which the shader reads): six-sided rounded body and head painted ring by ring, bill, crest, forked / wedged / streamer tail, three-panel wings with
  their own under side: 106–142 vertices, 132–168 triangles, about 6 kB, built on first use. `MaxMeshes` 64 models in memory (before: up to 104,
  never dropped), the ones longest out of sight go first. Sheets: `Rally.Editor.PreviewBirdModels.Run -birdOut DIR`.
- `BuildMs`: once 0.7 ms of a frame has gone into building new models, the rest wait for the next frames (a flock appears a frame or two later), so arriving in a new place is no hitch.
- Cost: same cap (160, NEAR 70, half with QUALITY's full-birds step), same material; a flock of another kind is one draw call per pose. Simulated
  over 600 places each: +0–1 draw call on average (sea towns 6.5 → 7.5 in June), 95 % under 13, by a bird cliff 6 → 9.

### The birds' voices (2026-12-25)

- `World/Birds/BirdSong` (pure): per species how far it is heard, seconds between phrases, months of song and hours (`Day`, `Early`: also in the twilight and light nights, `Dusk`); `Ear` (engine off 1,
  idling 0.18, driving or in a tunnel 0), `Weather`, `Share` (dawn 1, evening 0.7, day 0.4; calls 0.2), `Gain` ((1 − d/range)²), `Begins` (one chance in each stretch of the scene clock, by the bird's
  seed: the same at any frame rate). `BirdLayer.Singers` lists the placed groups that are awake and in range, drawn or not. With them their unseen fellows: each cell is planned once more by the same rules, 4 times as many (`UnseenShare`), small birds only and only of the species placed near by.
- `World/Birds/OwlSong` (pure) and `BirdLayer.Owls`: for each km² and night (noon to noon) a seed says whether an owl of a kind sings there and where; `BirdRules.OwlRegion` × `RodentYear` × habitat (`Chance`), `Season`, `Hours`,
  `Calm` (clouds, rain, fog, wind), 7 min stretches of song and silence. Two new km² are looked at in a tick. A phone judges places beyond its map by the bioclimate zone. Never from finds or nests.
- `World/Birds/NightSong` (pure) and `BirdLayer.Night` (2026-12-26): seven birds that are heard and never drawn (`NightVoice`, not `BirdSpecies`): corncrake, spotted crake, water rail, grasshopper warbler, thrush
  nightingale, sedge warbler, nightjar. One place in each 128 m cell may hold one of each, drawn from the cell's seed and the night (noon to noon): `Most` × `Region` (eight rough parts of the country) × `Habitat` (the
  cover class there and at 16 points within 110 m: field, marsh, scrub, water; height, houses, pine or broadleaf wood). The map is asked only where the dice would allow a singer, 6 places a tick. OSM's `reedbed` tag is
  dropped in the bake, so reeds are marsh at the water's edge. `Season`, `Hours` (by the sun), `Singing` (bouts and pauses). Corncrake, spotted crake, grasshopper warbler and nightjar are loops that run through a
  whole bout, eased in and out over 1.5 s, at most 3 at once (NEAR 2). Never from finds or nests: another place every night. `&birds=50` brings many more. A survey over the map data gives, on a June night in all Norway, 213
  corncrakes, 42 spotted crakes, 159 water rails, 207 grasshopper warblers, 769 thrush nightingales, 15 200 sedge warblers and 1136 nightjars, near BirdLife Norge's numbers.
- `World/Birds/BirdChoir` plays: 5 voices (NEAR 3), 10 unpacked sounds (NEAR 5), four ticks a second and one new sound a tick; all let go after 20 s of driving. The web player's panner gives the
  direction (never wholly in one ear), the loudness is ours. A missing sound is silence. It plays a directional clip at pitch × rate / 44100, so the clips say 44,100 Hz and
  the pitch holds their own rate. Eight seconds after the engine stops the log says who is in hearing (`birdsong: listening`).
- Sounds: `World/Resources/Birdsong/<species>_song|_call.bytes`, the owls among them, made by `Tools/birdsong.py` from two lists of cuts (`birdsong_cuts.tsv`, `birdsong_night_cuts.tsv`; "loop" makes a seamless one): a rate byte, then blocks of 64 samples (step and predictor,
  4 bits a sample), decoded by `BirdSong.Decode`; 11 KB a second at 22 kHz. Not Unity's AudioClip import: that needs the browser's AAC decoder.
