---
name: plan-game-assets
description: Choose how each visual asset of Grand Tour Norway is made and delivered - imported CC BY/CC0 models, procedural meshes built in C# (houses, moose, ribbons, signs), editor-generated textures (ProcTex, GroundTextures, SignFacesSheet, TreeTextures, VergeTextures), real data, generated 2D UI art - with licence, provenance and WebGL budget recorded. Use before adding or replacing any model, texture, icon or image.
---

# Asset pipeline

Pick the representation that serves the driver, iteration speed and the web budget. This project leans procedural:
the world is generated from data, so most "assets" are code.

## Decide per asset

| Need | Preferred form | Examples here |
|---|---|---|
| Things that come from data (roads, terrain, houses, signs, lights) | procedural meshes in C#, seeded by id | `Roads/RibbonMesh*.cs`, `World/Buildings.cs`, `World/Signs/SignMesh.cs`, `Lights/LightMesh.cs` |
| Repeated surfaces (ground, road, bark, leaves, verge plants, sign faces) | editor-generated textures, committed outputs | `Editor/ProcTex.cs`, `GroundTextures.cs`, `RoadTextures.cs`, `TreeTextures.cs`, `VergeTextures.cs`, `SignFacesSheet.cs`, `TreeBuilder.cs` + `TreeBake.shader` |
| Creatures with simple motion | procedural skinned mesh + code gait | `Actors/MooseMesh.cs`, `MooseGait.cs` |
| Hero vehicles | imported CC BY 4.0 / CC0 glTF/GLB with `LICENSE.txt` | `Art/Cars/<name>/`, `unity/docs/car-models.md` |
| UI pictures, logos, card art | 2D images at display density, generated or authored | car pictures from `Editor/CarGarageBuilder.cs` |
| Reference only | photos/concepts guide shape and colour; never shipped unless licensed | house survey in `tasks/plan_20261202_norwegian_houses.md` |

Norwegian design facts (sign faces N-300, markings N302, colours, house shares) come from sources recorded in the
plan, checked before drawing (lessons 2026-11-20).

## Build the runtime asset

- Imported: normalise axes (+Y up, +Z forward), scale in metres, pivot on the ground, materials to the project's URP
  shaders, colliders as simple boxes; strip what the web does not need.
- Procedural: a factory with named parts, stable seeds, shared materials, destroyed by its owner (memory rules in
  ARCHITECTURE), one mesh per near tile for repeated props.
- Textures: power-of-two, mipmapped, linear vs sRGB right (a sRGB R8 warning fails PlayMode tests), atlas shared.
- Never commit archives; keep big source files out of the repo; check `git diff --cached --stat` for files > 5 MB.

## Verify in the game

Real camera distance, Norwegian low sun and dusk, WebGL 2 path, a phone; draw calls, triangles, texture memory and
frame time measured; a shot you looked at.

## Record provenance

For each runtime asset: imported / procedural / editor-generated / generated 2D / reference-only, source URL,
author, licence, modifications; credits in README "Credits" and `Garage.cs` for cars. AI-generated images: record
tool and prompt, check the tool's output terms, and say it is generated.

## Project rules

Plan in `tasks/`; never `git add -A` (lessons 2026-11-16). More: `.claude/skills/README.md#project-rules`.

_Adapted from `build-hybrid-game-assets` in MengTo/Skills, MIT © 2026 Meng To — see `.claude/skills/LICENSES/`._
