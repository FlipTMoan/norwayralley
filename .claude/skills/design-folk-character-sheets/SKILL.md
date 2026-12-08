---
name: design-folk-character-sheets
description: Design original Norwegian characters for Grand Tour Norway - tipsy pub-goers, a bygdefest crowd, trolls, nisse, huldra, a rally co-driver - from a written brief to concepts and a clean turnaround sheet with front and back views that image-to-3D tools or a code model can be built from. Use before modelling any person or creature.
---

# Character sheets for Norwegian folk

A sheet is the cheapest place to fix a character. Path: **brief → concepts → turnaround sheet → front/back views →
check**. Shorten it when the owner already has a design; say what was skipped.

## References and the brief

Look at real things, write what you like **in words**: Norsk Folkemuseum costume and farm photos, old Norwegian
work clothes (anorak, lusekofte knitwear, gummistøvler, sixpence cap), rally overalls of the 1980s. Never feed
someone's art into a generator and never ask for an existing character or a named artist's style. Theodor
Kittelsen's trolls are public domain (he died 1914), but design your own: inspiration, not tracing.
Bunad is regional and personal — use a generic festive outfit, or a researched, correct one, never a caricature.

Brief headings: who (name, age, job, two personality words, one line of story); silhouette and proportions (realistic
≈ 1:7.5, stylised ≈ 1:5; trolls huge-headed and heavy); face and hair (nothing across the face); outfit piece by piece
with colour and material; 3–5 colours, 3–5 materials; for 3D: A-pose, empty hands, no loose straps or flying scarves.

Tone: the pub-goers are cheerful, a bit rumpled, harmless — no stereotyping of real groups or places.

## Concepts and the turnaround

Four full-body concepts in one run on plain light grey with soft even light; pick one and say why. Turnaround from
the picked concept: front, three-quarter (name the direction), profile (name the facing), back; same scale and
baseline; arms ~30° from the body; flat diffuse light, no shadows, matte; no text or swatches. Then single front and
back views at 2:3 for image-to-3D.

## Check before any 3D spend

Arms clear of the body, items on the same side in every view, no hair over the face, no baked shadows. Ask a fresh
reviewer to check against the list. Price every paid image run first and wait for the owner's yes; keep every prompt
and the real cost beside the result (in `tasks/` or a scratch folder, not in game assets unless used).

## Hand-off

Front and back views go to `image-to-3d-folklore-figure` / `rig-and-animate-roadside-figures`, or the sheet guides
a procedural code mesh (`build-rigged-roadside-figures`).

## Project rules

Plan in `tasks/`; generated images only where the tool's terms allow use in an open-source game — record them. Never
`git add -A`. More: `.claude/skills/README.md#project-rules`.

_Adapted from `character-turnaround-sheet` in MengTo/Skills, MIT © 2026 Meng To — see `.claude/skills/LICENSES/`._
