# Project skills: Grand Tour Norway

_Updated 2026-12-19 (one tube as two one-way halves rule); earlier 2026-12-18 (structure joins rule); earlier 2026-12-16 (Rendering rules index added; rules given one canonical home)._

These are Claude Code skills for this repository (`.claude/skills/<name>/SKILL.md`). Each one is a short, practical
guide for one kind of work on the game. It covers Unity 6 (URP, UI Toolkit) first and legacy-js where that matters,
and it is built on the real Norwegian data and the files and classes where the work happens. Claude loads a skill when
its description matches the task. You can also ask for one by name (`/build-norwegian-driving-towns`).

All 42 skills in MengTo/Skills `agent-skills/game-development` were adapted (owner, 2026-12-08: "adapt them ALL to
the Norwegian setting"). Two pairs were merged, which makes 40 skills. Combat skills became comedic late-night
brawlers to drive around (no gore). Monster skills became trolls and other Norwegian folklore. Gameplay-system skills
became road-trip features. Character skills became the people and creatures by the road and in the car. A skill that
proposes a new feature (actors, food stops, weather, the tour) gives the approach only. Building one needs the
owner's approval and a plan in `tasks/` first.

## Skills

### World and rendering

| Skill | Use it when | Adapted from |
|---|---|---|
| check-road-surface-norms | road surface smooth and true to N100/N302 at crossings, junctions, turns; measurable checks | own (owner, 2026-12-09) |
| `build-norwegian-driving-towns` | towns, villages, farms, churches, kerbs and road furniture look generic or un-Norwegian from the car | build-japanese-driving-towns (+ reference loop of build-retrofuturistic-3d-worlds) |
| `texture-norwegian-landscapes` | ground surfaces, biome edges, tree line, snow line, shores, verges | texture-3d-game-landscapes |
| `site-norwegian-structures` | houses on slopes, bridges, tunnels, avalanche galleries, quays: footprint, carve, ground and collider must agree | site-3d-game-structures |
| `build-norwegian-weather` | rain on the glass, wet roads, fog, snow, seasons, MET Norway (Yr) forecasts | build-lens-raindrops (+ weather part of texture-3d-game-landscapes) |
| `build-norwegian-farm-life` | farmland by season, hesjer and bales, setrer, sheep on mountain roads, cattle grids | build-game-farming |
| `build-coastal-fishing-life` | harbours, rorbuer, naust, stockfish racks, fish farms, an optional fishing stop | build-game-fishing |
| `animate-streamed-world-reveal` | pop-in of streamed tiles, houses and trees; roadwork sites | animate-3d-construction |
| `build-laser-scan-reveal` | a lidar-style point-cloud sweep over the real DTM on loading views or route previews | build-point-cloud-scan |
| `style-retro-norway-look` | the Retro and Realistic presets, post-processing, the 1980s rally look, the reference loop | build-retrofuturistic-3d-worlds |
| `build-realistic-car-cabin` | the driver's-seat view, glass, interior light; lit windows of homes and kiosks at night | build-ultra-realistic-game-interiors |

### Car, camera, HUD, sound, effects

| Skill | Use it when | Adapted from |
|---|---|---|
| `model-rally-cars` | adding or fitting cars (CC BY/CC0 imports, CarSpec, procedural JS cars, future traffic) | model-procedural-3d-cars |
| `build-car-garage` | car chooser, liveries, wheels, saved loadouts | build-custom-car-garages |
| `tune-driving-cameras` | chase, driver's-seat and overhead cameras; clearance in tunnels and near houses; shake | build-game-camera-controls |
| `design-driving-hud` | any HUD or overlay: speed, pace notes, maps registered to real coordinates, glass panels, Help | build-wayfinder-hud + design-glass-game-hud |
| `build-driving-audio` | engine, surfaces, cattle grids, tunnels, cues, mix, web audio unlock | build-game-audio-feedback + author-game-foley |
| `create-driving-vfx` | dust, mud, spray, snow, exhaust, sparks, flashes | create-game-vfx |
| `build-headlight-troll-ward` | first-person cabin controls; flash the high beams to turn a troll to stone | build-first-person-spellblade |

### People, creatures and street life

| Skill | Use it when | Adapted from |
|---|---|---|
| `build-roadside-actor-system` | data-driven actor kinds (moose, revellers, trolls, sheep) on the Runtime/Actors pattern | build-threejs-enemy-systems |
| `design-drunkard-brawls` | the moves and timing of comedic late-night scuffles that the driver must avoid | design-action-combat |
| `tune-drunkard-behaviour` | the state machine of revellers: sway, shove, stumble into the road, sit down | tune-enemy-ai |
| `design-pub-night-encounters` | where and when street-life encounters happen (pubs, bygdefest, 17. mai), pacing and caps | design-game-encounters |
| `build-folklore-creatures` | trolls, huldra, nøkken, draugen and nisse as roadside sights | build-game-monster-system |
| `build-rigged-roadside-figures` | the asset contract for skinned actors (rigs, sockets, colliders, LOD) | build-rigged-game-assets |
| `rig-and-animate-roadside-figures` | rigging and animating idle, walk, stagger and fall | image-to-rigged-character |
| `design-folk-character-sheets` | briefs and turnarounds for revellers, trolls, nisse, huldra and the co-driver | character-turnaround-sheet |
| `image-to-3d-folklore-figure` | turning an approved concept into a model with image-to-3D tools | image-to-3d-character |
| `model-driver-and-codriver` | the driver and co-driver in the cabin | game-dev-character-model |
| `build-driver-selector` | choosing a driver or co-driver next to the car chooser | build-3d-character-selector |

### Stages, progression and tools

| Skill | Use it when | Adapted from |
|---|---|---|
| `author-real-road-stages` | stages on real roads: OSRM, RoadWalk, tourist routes, pace notes, start and finish | author-game-levels |
| `build-grand-tour-roadtrip` | a tour of Norway in legs, with progress, saves and continue | build-isometric-arpg |
| `build-roadtrip-collectibles` | stamps, a sign album, towns, ferries, troll figurines | build-game-inventory |
| `build-roadside-food-stops` | petrol-station kiosks, veikro, waffles, seasonal food as optional stops | build-game-cooking |
| `build-stage-editor` | a private director view to draft stages and events, exported as share links or baked tracks | build-game-map-editor |
| `plan-game-assets` | choosing between imported, procedural and editor-generated assets, with licences and provenance | build-hybrid-game-assets |
| `build-asset-review-sheets` | reference vs in-game render pairs for owner reviews | build-vesperfall-review-assets |

### Quality and release

| Skill | Use it when | Adapted from |
|---|---|---|
| `optimize-web-frame-time` | low fps, hitches, GC, heap growth, slow loads (WebGPU, WebGL 2, phones) | optimize-threejs-games |
| `build-mobile-driving` | touch, phone layouts, safe areas, power and memory | build-mobile-threejs-games |
| `test-driving-game` | EditMode and PlayMode tests, npm test, PreviewShots, the browser, rooms, phones | test-playable-web-games |
| `ship-grand-tour` | publishing: Pages, the `unity-web` and `data-bundle` releases, checking the live game (only when asked) | ship-web-games |
| `keep-game-changelog` | CHANGES.md entries, versions tied to releases, an in-game "what's new" | build-game-changelog |

## Rendering rules index

One line per rendering or placement rule: its one canonical home (other skills only link to it) and what guards it. The newest
owner rule and the current code win; older wording elsewhere is history. Spot reports and their guards: [`tasks/test_spots.md`](../../tasks/test_spots.md)
(owner 2026-12-16: every spot report becomes a general rule, checked at similar spots). Survey areas: the 13 of
`tasks/plan_20261214_tunnels_audit.md` §2.

| Rule | Canonical home | Guarded by |
|---|---|---|
| Roads plane across (flat: no crown; roundabouts flat, owner 2026-12-16), continuous along: no bumps, steps, kinks, twist steps (owner 2026-12-14) | check-road-surface-norms "Measurable smooth" | `-previewProfile`; RoadCover / RoadContinuity / RoadJoin tests; `jump:` log |
| Road cover true to N100 / N302 at crossings, mouths, turns; banked bends (owner 2026-12-09) | check-road-surface-norms | `-previewCrossings` (meet within 1 cm); `BankedBendTests`; JunctionMesh tests |
| Asphalt continuous: no gaps under the lanes, material changes only on a real change ≥ 50 m, no terrain above the road (owner 2026-12-16) | check-road-surface-norms | `-previewAsphalt`; `AsphaltContinuityTests` |
| Road widths from NVDB 583 / 838, then OSM, then norm by class; no re-widening (owner 2026-11-25) | check-road-surface-norms (norms table) | RoadWidth tests |
| Paired carriageways graded together, median barrier | check-road-surface-norms; README-world | `-previewPairs`; `MedianPairTests` |
| Nothing above the asphalt; tyres on the top drawn surface | check-road-surface-norms | RoadCoverTests; `-previewTyres` |
| Tracks never block a car: rails flush on any paved surface, no bed over a junction or car park, busways their own width, a car road answers on its carriageway (owner 2026-12-17) | check-road-surface-norms "Tracks in and across streets" | `-previewTrams` closed / learner / raised / collider = 0; `TramStreetTests` |
| Tunnels natural: tube only underground, closed, portals meet the hill, no trees in tubes | site-norwegian-structures | `-previewTunnels` (crossing audit TUBE_GAP / TREE_IN_TUBE, tube-in-open) = 0; TunnelTests |
| Tubes smooth inside: asphalt from wall to wall, round and closed, one wall between two tubes side by side, one floor while the lanes touch, a roof and a road between tubes that cross, nothing else inside (owner 2026-12-24) | site-norwegian-structures | `-previewInside`: HOLE, WALL_IN, ROAD_IN, FOREIGN, STEEP, STOP = 0, and a drive through in the browser; TubeInsideTests |
| Bridges: one deck per chain; every deck at a split on the bridge ends at the split's one height, splits within 5 % of each other along the decks between them (`DeckSplit`, `SplitHeights`); headroom 4.9 m (`OverpassClearance`), road over a tube ≥ crown + 0.6 m | site-norwegian-structures | `-previewCrossings`; `-previewTunnels` CROWN / MISSING_SEP / LOW_HEADROOM / deck_steps = 0; Bridge tests |
| Structures join at one height: bridge / overpass / tunnel ends at the shared node's road height, no step along bridge → connector → tunnel, portal centred with its sill at road level (owner 2026-12-18, Hardangerbrua) | site-norwegian-structures "Structures join at one height" | `-previewTunnels` / `-previewAll` structjoins.txt counts = 0; `StructureJoinTests` |
| One tube mapped as two one-way halves is one tube: half NVDB's width each, one portal on a shared node, no portal over another + 10 % of the distance (owner 2026-12-19, Nibetunnelen) | site-norwegian-structures "One tube, two one-way halves" | `NibeTunnelTests`; `-previewTunnels` TUBE_GAP / portals.txt; A/B `-previewSplitTubeOff` |
| No structures on roads or shoulders (pylons, piers, posts, masts, trees) (owner 2026-12-14) | site-norwegian-structures | `-previewTunnels` PIER_ON_ROAD / BLOCKED_BY_BRIDGE = 0; `-previewSolids` count = 0 |
| No duplicate objects (roads: > 50 % of a way within another's band over > 10 m, paired carriageways kept (owner 2026-12-16); masts 3 m, sign posts 1 m, signal poles 1.5 m, one head per kind and facing, one vehicle pole per incoming street on its right plus NVDB's far-side one, sights 25 m, one bus-stop sign a stop side: none within 12 m of another on its side or 25 m of an NVDB 512 there (2026-12-18)) (owner 2026-12-14, signals 2026-12-16) | site-norwegian-structures | `-previewDupes` per kind = 0; `-previewSignals`; `DuplicateWaysTests` |
| House plinth reaches 0.4 m under the lowest ground round the footprint, incl. a road's ditch / cut (owner 2026-12-16) | site-norwegian-structures | `-previewFloat` (> 0.3 m gap) = 0; `HouseSiteTests` |
| Cemeteries (`landuse=cemetery`, `amenity=grave_yard`) look Norwegian: mown grass, tree avenues and a boundary row (tree system), instanced headstone rows near the camera; no stone or tree on a road, path or in a house (owner 2026-12-17) | build-norwegian-driving-towns | `-previewCemetery` on-road / on-path / in-house / outside = 0; `CemeteryTests` |
| Town look: house styles, churches, road furniture vocabulary | build-norwegian-driving-towns | PreviewShots `-previewLook`; HouseStyle tests |
| Outdoor sports areas drawn (pitches, tracks, rinks, stadiums; ice in winter), flat on the drawn ground, never on a road band, masts / boards / stands off roads (owner 2026-12-17) | build-norwegian-driving-towns | `-previewSports` missing = 0, on_road = 0, props_on_road = 0; `SportsTests` |
| No holes: unknown height NaN never 0, carves covered, no seam gaps (owner 2026-12-15) | texture-norwegian-landscapes "No holes" | `-previewPits` (> 3 m) target 0 |
| Rivers running down a valley drawn full width (`Water.AddSloped`) | texture-norwegian-landscapes "No holes" | river area survey; WaterTests `…FullWidthDownTheSlope` |
| Ground, biomes, tree / snow line from data, world-fixed | texture-norwegian-landscapes | PreviewShots; `-previewNoCompute` |
| Car never under snow: ≤ 5 cm drawn snow on drivable surfaces (owner 2026-12-15) | build-norwegian-weather "Snow on and beside the road" | `-previewSnow` car_under_drawn_snow = 0; RoadsideWinterTests |
| Snowbanks and poles off road + shoulder; banks run on, open only at mouths, junctions, car parks, decks, tubes (owner 2026-12-16) | build-norwegian-weather "Snow on and beside the road" | `-previewSnow` poles on drivable = 0, bank continuity; `BanksRunOnAcrossAWayJoin…` |
| Weather, precipitation, fog, seasons readable, never hiding signs / road / moose | build-norwegian-weather | renders; Weather / Precipitation tests |
| Retro and Realistic presets show the same world; preset is data | style-retro-norway-look | both presets on five spots |
| Reveals end in exactly the playable state; colliders before the car arrives | animate-streamed-world-reveal | final frame vs pre-loaded tile; `-previewStream` |
| Decorative work cut before anything the driver needs | optimize-web-frame-time | `?bench`, FrameProbe |
| Every popup has a red X close button, visible on a phone (owner 2026-12-15) | design-driving-hud | desktop and phone check |

Every guard above is a repo switch of `PreviewShots` (`unity/Assets/_Rally/Editor`, owner 2026-12-16). The crossing audit
(`-previewTunnels`: CROWN, MISSING_SEP, ROAD_ON_ROAD, PIER_ON_ROAD, BLOCKED_BY_BRIDGE, LOW_HEADROOM, GRADE_STEP, UNSUPPORTED_SEP,
DECK_LOW_OVER_RAIL/PATH, ROAD_IN_STREAM, deck_steps, TREE_IN_TUBE, TUBE_GAP), the solids count (`-previewSolids`) and the
near-duplicate survey per kind (`-previewDupes`) moved there from scratch tools. `-previewAll` runs them with `-previewPits`,
`-previewFloat`, `-previewBoats`, `-previewSignals`, `-previewAsphalt` and `-previewTrams` and writes one table (`summary.txt`);
`unity/Tools/surveys.sh AREA...` runs it for the 13 standard areas and the spots of `tasks/test_spots.md` (`-previewSnow` apart:
January).

## Project rules

Every skill ends with a short version of these rules. The full rules are in `/home/pc/CLAUDE.md` and `tasks/lessons.md`.

- Read `tasks/lessons.md` before you start. Write non-trivial work as a plan in `tasks/plan_<yyyymmdd>_<topic>.md`
  with checkable items and a review section. After a mistake or a correction, add a lesson.
- Check design facts against a source before drawing them, and record the source. Examples are N-300 sign faces,
  N302 markings, house colour shares and folklore rules.
- Proof means a test plus a picture you have looked at (PreviewShots, the browser), plus a drive in the build. A new
  regression test must fail on the old code first.
- Docs change with behaviour: README.md, ARCHITECTURE.md, `unity/README.md`, `unity/README-world.md`, CHANGES.md
  (dated) and the in-game Help (`Hud.uxml helpOverlay`).
- Stage explicit paths and never `git add -A`. Commit or push only when the owner asks. Check
  `git diff --cached --stat` for large files.
- Experimental Unity builds go to `unity/Build/WebDev`. Only a build that has been checked goes to `Build/Web`.
  Publishing uses the release assets (`unity/Tools/publish-web.sh`, `bake/publish_data.sh`).
- Downloaded data is untrusted. Keep it in its own directory and read it with `python3 -I`.
- Data credits go in README "Credits": Kartverket, NVDB/Statens vegvesen (NLOD), OSM (ODbL), NIBIO SR16,
  Artsdatabanken, and MET Norway if it is used.

## Attribution and licence

The skills are adapted from **MengTo/Skills** (<https://github.com/MengTo/Skills>), folder
`agent-skills/game-development`, at commit `6f5ed48224e2ae56f5f9b18cbbd804dbfc233076` (read 2026-12-08). That
repository is under the MIT License, © 2026 Meng To. Eight skill folders have their own `LICENSE` file:
animate-3d-construction, author-game-foley, build-game-cooking, build-game-farming, build-game-fishing,
design-glass-game-hud, site-3d-game-structures and texture-3d-game-landscapes. Each of those files is identical to the
root MIT licence (same text, same checksum). The full notice is kept in
[`LICENSES/MengTo-Skills-MIT.txt`](LICENSES/MengTo-Skills-MIT.txt), as the licence requires.

Only the instruction text was adapted and rewritten for this game. No upstream scripts, shaders, images or videos
were copied into this repository. Where an idea came from an upstream asset (for example the raindrop shaders), the
skill links to it and asks for a new HLSL port. The changes are the Norwegian setting, the real project files, data
sources and conventions, and the new subjects listed above.
