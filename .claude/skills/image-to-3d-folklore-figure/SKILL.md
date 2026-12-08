---
name: image-to-3d-folklore-figure
description: Turn an approved concept of a troll, nisse, huldra, pub-goer or co-driver into a textured 3D model for Grand Tour Norway through an image-to-3D tool, then into a light Unity runtime copy that stands on the real ground at the right scale. Use when a figure starts as an image; say plainly that the result is a reconstruction.
---

# From an approved image to a runtime figure

## Before generating

- An approved front (and back) view from `design-folk-character-sheets`; the figure's role and two features that
  read at a distance (a troll's moss-covered nose and a birch growing from its head; a nisse's red cap and grey wool).
- Owner's yes and the price for every paid run (Tripo, Meshy, …). Read the tool's terms: the output must be allowed in
  a public MIT/CC BY repo and a free web game. Record tool, model version, settings, prompts, credits and date in the
  plan.
- The result is a **reconstruction** of a picture, not a scanned or authored model; say so in the credits/plan.

## Master and runtime copy

1. Generate a textured master; inspect it all round (under arms, between legs, behind the cap): welded limbs,
   duplicate parts, holes. Keep the master out of the game assets (large; a scratch folder or a release asset).
2. Make the runtime copy: reduce to the budget (a far troll can be a few thousand triangles; a nisse by the barn less),
   textures at the size they are seen (512–1024), one material; or bake the colours to vertex colours and use the
   project's vertex-colour shaders like the moose.
3. Import into Unity: metres, +z forward, y up, pivot at the feet; scale against the car (4–5 m) and a 2 m moose;
   trolls 3–8 m; check sRGB base colour vs linear normal/roughness maps.
4. Ground it on the real terrain via `IGround.HeightAt` at several foot points; on a slope the feet, not the bounding
   box, touch.

## Verify in the game

Through the real spawner, not a viewer: front, profile, back at the chase-camera distance, at noon and in low winter
light (`SkyAndTime`), WebGPU and WebGL 2. Measure frame time and memory with several on screen. A figure that only
looks good in a turntable is not done.

## Project rules

Plan in `tasks/`; `LICENSE.txt`/provenance beside the files, README Credits; never commit masters or zips, never
`git add -A`. More: `.claude/skills/README.md#project-rules`.

_Adapted from `image-to-3d-character` in MengTo/Skills, MIT © 2026 Meng To — see `.claude/skills/LICENSES/`._
