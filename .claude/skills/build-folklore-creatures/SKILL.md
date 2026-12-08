---
name: build-folklore-creatures
description: Add Norwegian folklore creatures to Grand Tour Norway as roadside sights and light encounters - trolls by the road and under bridges that turn to stone at sunrise, huldra at the forest edge, nøkken in lakes, draugen at sea, the nisse on farms - placed from real data and tied to the sun. Use for creature design, placement rules, their rigs and behaviour, and keeping them respectful of the folklore.
---

# Trolls and other folk by the road

These are **sights and gentle encounters**, not monsters to fight: a troll watching from a scree slope, one under an
old stone bridge, a nisse by a red barn at Christmas, a shape in the lake mist. Read real sources first (Asbjørnsen
and Moe's folk tales, Norsk Folkemuseum, Store norske leksikon) and write the rule each creature follows into the
plan, with the source. New actor kinds need owner approval (Actors are moose-only since 2026-12-08).

## Creatures and their real-data homes

| Creature | Folklore rule to honour | Placement from data | Behaviour in game |
|---|---|---|---|
| Troll | lives in mountains, dreads sunlight, turns to stone at sunrise | scree/steep ground above the road from the DTM slope; under bridges (`Roads/Bridges.cs` spans over water/valleys) | watches, steps back; at sun elevation > 0 (`Presentation/SkyAndTime.cs`) it freezes into a rock that stays (a seeded boulder) |
| Huldra | beautiful woman with a cow's tail, at the forest edge, lures | SR16 forest edge near summer farms (`Sr16Source`, OSM `place=farm`, setrer) | seen from behind among trees, gone when the car stops |
| Nøkken | shape-shifter in lakes and rivers, a white horse by the water | OSM lakes/rivers (`World/Water.cs`, `TileWorld.WaterAt`), at dusk and mist | eyes/ripples, a white horse on the shore that wades out |
| Draugen | drowned fisherman, half a boat, at sea | sea along the coast road, storm/dusk | a half-boat silhouette offshore; no contact |
| Nisse (gardsnisse) | small, grey clothes, red cap, guards the farm, wants porridge at Christmas | farms (OSM `building=farm/barn`) | by the barn door in December; a bowl of porridge by the stabbur |

## Four layers (same as `build-roadside-actor-system`)

Spec (facts, size, where/when, provenance) → Rig (bones, sockets: head to look at the car, feet) → Runtime (state,
timers, seeded by stage seed + place) → View (poses, stone-turning shader blend, sound hooks). The view never decides
anything; turning to stone is a sim state driven by the sun elevation so every client sees the same.

## Look and scale

Original designs, inspired by the tradition (big nose, moss and lichen, birch and stone textures, slow heavy
movement), not copies of Kittelsen or Werenskiold paintings. Trolls 3–8 m (bigger ones only as far sights), nisse
under 1 m. Silhouettes readable at 100 m in Norwegian low light; low-poly code meshes like `MooseMesh` fit the WebGL
budget.

## Verify

Seeded fixtures for each state (watch, retreat, stone at sunrise, stays stone after reload), sunrise at 59° N and at
70° N in June (midnight sun: never sets — decide what trolls do) and December (polar night). Drive past each at speed,
look at shots, measure frame time. Tone check with the owner.

## Project rules

Plan in `tasks/`; read `tasks/lessons.md`. Update docs, Help, CHANGES, Credits for any source material. Never
`git add -A`. More: `.claude/skills/README.md#project-rules`.

_Adapted from `build-game-monster-system` in MengTo/Skills, MIT © 2026 Meng To — see `.claude/skills/LICENSES/`._
