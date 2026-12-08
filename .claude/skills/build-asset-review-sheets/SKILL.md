---
name: build-asset-review-sheets
description: Make truthful review sheets for Grand Tour Norway's assets - each car, house style, sign face, tree, verge plant, moose or creature shown as a reference picture beside its live in-game render, with provenance (imported, procedural, editor-generated) and the exact source. Use when adding or changing an asset, preparing an owner review, or checking that a sheet matches what the game really draws.
---

# Asset review sheets

A review pair is a picture of what the asset should be beside what the game actually draws, labelled honestly.

## Workflow

1. **Repository truth first**: find the runtime source — an imported model in `Art/Cars/<name>/` (with `LICENSE.txt`),
   a procedural factory (`MooseMesh`, `Buildings.cs` + `HouseStyles`, `SignMesh`, `TreeBuilder`), or an editor-made
   texture (`SignFacesSheet`, `TreeTextures`, `VergeTextures`, `GroundTextures`). Never call a declared-but-missing
   file an asset.
2. **Reference**: a photo or official drawing that you may use for review (owner's own photos, Statens vegvesen N-300
   sign drawings, Wikimedia Commons with licence noted — rate-limited, fetch single pages, lessons 2026-11-20). Kept
   out of the shipped build unless licensed.
3. **Live render**: from the game's own code path — `PreviewShots` modes (`-previewHouses`, `-previewDamage`,
   `-previewSignalFlash`, `-previewLook`), `Editor/SignFacesSheet.cs` for sign faces, the car chooser pictures from
   `CarGarageBuilder`. Ground at the contact (wheels, hooves), framed from measured bounds, the game's light.
4. **Sheet**: pairs in a grid, each labelled with id, source kind (imported / procedural / editor-generated /
   generated 2D), source path or factory, licence/credit, date. Save outside `Assets/` (e.g. a preview output dir) unless
   the owner wants it committed.
5. **Check**: the label matches the code; the live half really is the game's render; no missing or broken images; the
   sheet is readable on a phone if shared as an artifact.

## Report

Per asset: reference source + licence, runtime source + kind, the render command, what differs and whether it matters
from the driver's seat.

## Project rules

Sheets are evidence for the plan's review section. Never `git add -A`. More: `.claude/skills/README.md#project-rules`.

_Adapted from `build-vesperfall-review-assets` in MengTo/Skills, MIT © 2026 Meng To — see `.claude/skills/LICENSES/`._
