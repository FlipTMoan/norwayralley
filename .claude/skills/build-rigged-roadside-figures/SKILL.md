---
name: build-rigged-roadside-figures
description: Define and check the asset contract for skinned figures in Grand Tour Norway - moose, sheep, tipsy pedestrians, trolls, nisse, a co-driver - whether built in code (MooseMesh/MooseRig/MooseGait style) or imported (Humanoid FBX/GLB): pivot and scale, bones and sockets, actions, colliders on the Actors layer, LODs, WebGL budgets, licences. Use before adding or replacing any animated figure.
---

# Rigged figures by the road

One truthful package per figure, from source to the road. Decide first: **procedural** (code mesh + code gait, the
moose way: ~450 triangles, vertex colours, ten bones, no textures, FK feet on the ground) or **imported** (a CC0/CC BY
model, Unity Humanoid or Generic rig). Default to procedural for animals, crowds and far sights; imported only where a
face is seen up close (the co-driver).

## Contract (write it into the plan before building)

- Source and licence (CC0/CC BY only; `LICENSE.txt` beside imported files like `Art/Cars/<name>/`); generator and
  prompts if generated; the untouched master kept apart from the runtime copy (masters out of the repo if large).
- Model space +z forward, y up, feet at y = 0, metres; height checked next to the car and the 2 m moose.
- Bones: root → body → neck/head, limbs as real chains; ≤ 4 skin weights per vertex; same skeleton across LODs.
- Sockets: head (look at the car), hands (a bottle, a hat, porridge bowl), feet (ground contact), a sound point.
- Actions with stable ids and roles: idle, walk, run/trot, stagger, fall, sit, get-up, react (startled), plus kind
  extras (leap for moose, stone-freeze for trolls). Loop flags, in-place motion (the sim moves the root).
- Collider: a simple capsule/box on layer 12 Actors (`World/RallyLayers.cs`), not the mesh; contact is decided by the
  sim (`ActorManager`), never by the pose.
- Budget per figure on WebGL 2: triangles, one material, no per-frame allocation; one renderer per figure, shared mesh
  per variant (`MooseView` shares per bull/cow).

## Characters vs creatures

People (pedestrians, co-driver): clothes are part of the mesh unless swapping is planned (winter jacket, bunad for
17. mai as a variant mesh, respectfully correct). Creatures: no wardrobe; separate only parts that move on their own
(antlers, a troll's tail, a nisse's cap).

## Verify

EditMode tests for the pose function (feet on the ground through a gait cycle, joint limits) like the moose tests;
`PreviewShots` stills front/side/back at the chase-camera distance; every action played once; a LOD switch with no
socket jump; ten instances for frame time. Never call it shipped until the game spawns it.

## Project rules

Plan in `tasks/`; never commit large source zips (lessons 2026-11-16), never `git add -A`. Update docs, Credits,
CHANGES. More: `.claude/skills/README.md#project-rules`.

_Adapted from `build-rigged-game-assets` in MengTo/Skills, MIT © 2026 Meng To — see `.claude/skills/LICENSES/`._
