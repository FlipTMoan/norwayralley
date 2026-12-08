# Project skills: Grand Tour Norway

_Updated 2026-12-09._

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
