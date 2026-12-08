---
name: rig-and-animate-roadside-figures
description: Rig and animate the figures of Grand Tour Norway - idle, walk, stagger, fall, sit and get up for pedestrians; lumber, look and freeze-to-stone for trolls; walk/trot/leap for animals - either with an external auto-rigger (Mixamo-style skeleton into Unity Humanoid) or as code gaits like MooseGait, within the WebGL budget. Use when a model needs to move.
---

# Rigging and animating roadside figures

## Pick the route

| Route | Use when | Notes |
|---|---|---|
| Code gait (`Actors/MooseGait.cs` + `MooseRig`) | animals, crowds, trolls seen from the road | a pose function of (state, phase); FK keeps feet down; zero asset weight; testable in EditMode |
| Auto-rig a generated/imported humanoid (Mixamo-style, Tripo/Meshy rig) | a person seen close (co-driver, a pub-goer at the kerb) | owner's yes and price first; retopologise before rigging dense meshes; export FBX for Unity |
| Hand rig in Blender | anything the auto-rigger fails on (a troll's long arms, a tail) | record the source file and licence |

## Clips the game needs

Pedestrians: idle, sway, walk, stagger, fall, sit, get-up, startled step-back, wave. Trolls: idle (breathing), lumber,
look at the car, freeze (to stone, then hold). Animals: walk, trot, leap, graze, stand. All **in place**: the actor
sim moves the root (`CrossingActor`-style), so a clip never carries the body off its simulated position; check each
clip's hips against idle so changes do not jump.

## Into Unity

Import FBX as Humanoid (people) or Generic (creatures); one Animator controller per kind with states named like the
sim's states; the view sets the state and a normalised phase from the sim — animation never decides contact. Crowd
cost on WebGL 2: few bones, `SkinnedMeshRenderer` quality 2 bones for far figures, cull animation off-screen, share
meshes and controllers; or stay with code poses on one shared mesh like `MooseView`.

## Check

Feet on the ground through walk and stagger on a slope (`IGround` heights), no sliding, no tearing at armpits/knees in
fall and sit, every clip loops or ends where it should, switching mid-clip at a restart, ten figures for frame time.
EditMode tests for code gaits; `PreviewShots` stills for imported ones.

## Project rules

Plan in `tasks/`; provenance and licences beside the files; never `git add -A`. Update docs and CHANGES. More:
`.claude/skills/README.md#project-rules`.

_Adapted from `image-to-rigged-character` in MengTo/Skills, MIT © 2026 Meng To — see `.claude/skills/LICENSES/`._
