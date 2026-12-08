---
name: build-stage-editor
description: Build a private stage editor for Grand Tour Norway - a paused director view over the real world to draft stage start/finish, checkpoints, spectator spots, roadside events (moose, brawlers, trolls) and camera poses, exported as share links, baked tracks or a reviewed data file, never mutating the data bundle or live services. Use for editor/director tooling, placement overlays or authoring curated stages.
---

# Stage editor (director view)

The world's truth is the data (Kartverket, OSM, NVDB, the bundle) and the seeded generators. An editor drafts
*additions* on top of it and exports them as a proposal; it never edits the world data.

## Authority boundary

`production source (bundle, live services, seeds, tour data) → editor document → local draft → validated export →
reviewed integration in a commit`.
- Derive the editor document from production: the stage line (`Track/StageRoute.cs`), RoadWalk seed, tourist route,
  actor plans (`Actors/SpawnRules.cs`), signs/lights/signals as read-only overlays with their NVDB/OSM ids.
- Exports in formats the game already reads: share links (`Gameplay/ShareLinks.cs`), saved routes
  (`SavedRoutes.cs`), baked tracks (`TrackBake.cs`), or a small versioned JSON for curated tours/events reviewed in a
  PR. The bundle is rebuilt only by `bake/` scripts.

## The editor document

Small, serialisable, versioned: stage id, seed, start/finish stations (metres along the line), checkpoints, event
placements (kind, station, side, timing), camera poses (`PreviewShots -previewPoses` format, so editor poses double as
review shots). Stable ids; no Unity objects inside.

## Tools

Where: an editor window (`Assets/_Rally/Editor/`) first — no runtime cost, no security surface. A runtime overlay
only behind `?debug=1` and never in rooms. Features: outliner by layer, select/snap to the stage line and the drawn
shoulder (`RoadNetwork.Nearest`), inspector, undo/redo, local draft import/export, reset to production. Overlays:
wildlife stretches (NVDB 291), pub areas, tunnel/bridge spans, speed limits.

## Validate before export

Placements on the drawn road side they claim, not in tunnels or on bridges unless allowed, start/finish on straights,
stations inside the stage, seeds reproduce the same plan, the exported link loads the same stage in a fresh browser and
in a JS client where the format is shared.

## Project rules

Plan first (`tasks/plan_<yyyymmdd>_stage_editor.md`); export is a proposal until integrated, tested and committed.
Update unity README, CHANGES. Never `git add -A`. More: `.claude/skills/README.md#project-rules`.

_Adapted from `build-game-map-editor` in MengTo/Skills, MIT © 2026 Meng To — see `.claude/skills/LICENSES/`._
