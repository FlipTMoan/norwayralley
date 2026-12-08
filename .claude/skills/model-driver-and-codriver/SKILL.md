---
name: model-driver-and-codriver
description: Create the driver and co-driver of Grand Tour Norway - seen in the driver's-seat view and through the windows in chase view, the co-driver reading the pace notes - as original characters that hold up at cabin distance within the WebGL budget. Use for designing, generating or importing the people in the car, their poses on the seats, hands on the wheel, and the co-driver's reading animation.
---

# Driver and co-driver

What makes them read as real is not the triangle count: a good concept, a few good maps, the game's own light (low
Norwegian sun, dusk, the dashboard), and a natural seated pose. They are seen at 0.5–1.5 m in the driver's seat view
(`CameraRig` view 3) and as silhouettes through the glass in chase view.

## Steps

1. **Design original people** (`design-folk-character-sheets`): a rally driver and a co-driver with notes, 1980s
   Norwegian rally gear or plain modern clothes; no real drivers, no team liveries or sponsor logos.
2. **Choose the route** and get the owner's yes before any paid tool (Meshy, Tripo, …): price first, record the cost.
   Check the tool's terms allow redistribution in a public repo; otherwise build a low-poly code mesh like
   `Actors/MooseMesh.cs`. Only CC0/CC BY imports (rules in `unity/docs/car-models.md`).
3. **Fit the seat**: sizes from the car's hard points (`Vehicle/CarSpec.cs`, the model's seat and wheel positions);
   hips on the seat, feet at the pedals, hands on the rim at a quarter to three. One steering value drives the wheel
   and the hands (see `model-rally-cars`); solve elbows toward a pole.
4. **Co-driver**: head down to the notes and up to the road, a hand gesture on hairpins, timed from the pace notes
   (`Track/PaceNotes.cs`, the HUD `turnBox`); a voice is a separate audio task (`build-driving-audio`).
5. **Damage and impacts**: a nod on landings (`jump:` events), a brace on a crash; no injury shown.

## Budget and checks

Low triangle count per person in the cabin (the car body already costs), one material each, shared across cars; not
drawn when the camera is far. Shots: driver's-seat view at full lock both ways, chase view by day and at dusk, every
car (the seat differs per model). Check hands on the rim, no arm through the door, no head through the roof (the
Baja Bug and Ranger sit differently), and frame time with and without them.

## Project rules

Plan in `tasks/`; licences in a `LICENSE.txt` beside imported files and README Credits; never commit source zips,
never `git add -A`. Update unity README (Cars), CHANGES. More: `.claude/skills/README.md#project-rules`.

_Adapted from `game-dev-character-model` in MengTo/Skills, MIT © 2026 Meng To — see `.claude/skills/LICENSES/`._
