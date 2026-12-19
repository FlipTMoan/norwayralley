# Plan: birds (2026-12-17)

Owner: "Additional animals: there should be birds, crows, golden and white tailed eagles (near coast), tits, sparrows and
pidgeons in cities." Ambient scenery birds, not road hazards. Skills used: build-roadside-actor-system (rules class + seeded
tests, but *not* the ActorManager: birds are scenery, no colliders, no SpawnRules / WildlifeRules edits),
rig-and-animate-roadside-figures (code gait: wing poses, hop, take-off), plan-game-assets (procedural meshes, no imports),
optimize-web-frame-time (instancing, caps, FrameProbe), test-driving-game (EditMode + PreviewShots). No sound in this round
(build-driving-audio not needed).

## Species, where and when

| Species | Norwegian | Where (data) | Groups | Season | Time of day |
|---|---|---|---|---|---|
| Hooded crow | kråke | everywhere near people: towns, farmland, shores; few in forest, very few above the tree line | 1–3 (winter 2–7) | all year; inland north (≥ 66 °N, > 20 km from the sea) ×0.3 in winter | sun ≥ −6° |
| Feral pigeon | bydue | city cells only: footprint share ≥ 20 % over the 3×3 cells (384 m) and ≥ 20 houses there | 4–20 | all year | sun ≥ −6°, local 04–23 |
| House sparrow | gråspurv | built-up only: houses in the cell or ≥ 3 around (towns, villages, farmyards) | 3–10 | all year (winter ×0.9) | songbird: sun ≥ −6°, local 04–23 |
| Great tit | kjøttmeis | gardens (town, city, farm) and woods below the tree line, perched in real trees (TreeIndex) | 1–3 | all year; winter woods ×0.5, gardens ×1.2 (feeders) | songbird |
| Gull | måke | ≤ 300 m from the sea (on the water, on shores and quays, gliding), fewer ≤ 1.5 km; a few inland in towns/farms in summer only | 1–6 (2–10 by the sea) | inland gulls leave in winter (the only "migrant" rule); coast ×0.8 | sun ≥ −6° |
| White-tailed eagle | havørn | 2 km cells with the sea within 2.5 km and ground < 600 m | 1 (10 % a pair) | all year | sun ≥ 0° (soaring), fog / heavy rain ×0.2 |
| Golden eagle | kongeørn | 2 km cells inland (sea > 2.5 km; north of 65° also coastal mountains) with ground ≥ 300 m or relief ≥ 250 m; none over cities | 1 | all year | as above |

Data: OSM landuse through the cover class of the coarse tile (LandcoverSplat: Built, Residential, Field, Pasture, Water …),
house footprints (BuildingSet boxes, binned once per tile into 128 m cells: count and footprint share), SR16 crown cover, the
tile's tree line, DTM height (tile base height, far terrain beyond), the sea (DTM 0 and not a lake/river, as the boats).
The scene date (winter look) and the sun (SunPosition) and weather (Sky.Weather) from the game clock.

## Owner's second list (2026-12-17, via the coordinator)

"In summer maybe some kestrel and generally more birdlife passerines, ducks etc": kestrel (tårnfalk, May–Sep, hovering over
open farmland, verges and moorland, uncommon); more summer passerines — chaffinch (bokfink), fieldfare (gråtrost), white wagtail
(linerle, on roads and farmyards), barn swallow (låvesvale, over farms and water) — and the magpie (skjære, all year near
houses); ducks on open water — mallard (stokkand) all year on lakes, rivers and sheltered sea, common eider (ærfugl) on the
coast — sitting on the surface, never on a frozen lake. Same budget: the same mesh builder (one ~60–90 vertex model per species
and pose, built on first use), the same cap on birds drawn and draw calls only for what is in view.

## Rates (groups per km², summer daylight), per 128 m cell = rate × 0.0164 km², Poisson

| Species | Group | City | Town | Farm | Forest | Open | Mountain | Water | Season |
|---|---|---|---|---|---|---|---|---|---|
| Hooded crow | 1–3 (winter 1–5) | 3 | 4 | 4 | 0.4 | 1.5 | 0.15 | 0.5 | all year; winter ×0.7 (bigger groups), inland north ×0.3; ×1.5 within 300 m of the sea |
| Pigeon | 4–20 | 4 | – | – | – | – | – | – | all year |
| House sparrow | 3–10 | 3 | 5 | 5 (houses near) | – | – | – | – | all year, winter ×0.9 |
| Great tit | 1–3 | 5 | 10 | 4 | 3 | 1 | – | – | all year; winter woods ×0.5, gardens ×1.2 |
| Gull | 1–6 (2–10 by the sea) | sea ≤ 300 m: 21 | sea ≤ 300 m: 14; ≤ 1.5 km: 3; inland town / farm 0.3 | | | | | | inland only Apr–Oct; coast ×0.8 in winter |
| Kestrel | 1 | – | – | 0.1 | – | 0.08 | 0.05 | – | May–Sep |
| Chaffinch | 1–3 | 2 | 6 | 4 | 12 | 2 | – | – | Apr–Sep |
| Fieldfare | 2–8 | – | 3 | 5 | 1.5 | 3 | 0.5 | – | Apr–Oct |
| White wagtail | 1–2 | 1 | 4 | 4 | – | 0.5 | – | – | Apr–Sep; +2 within 300 m of the sea |
| Barn swallow | 2–6 | – | 1 | 4 | – | – | – | 1.5 (fresh water) | May–Sep |
| Magpie | 1–3 | 2 | 3 | 3 (houses near) | – | – | – | – | all year |
| Mallard | 2–6 (winter 4–15) | per km² of the cell's open fresh water 4, of sea 1 | | | | | | | all year, never on ice |
| Common eider | 3–15 | per km² of the cell's sea 5 | | | | | | | all year |

Eagles per 2 km cell and 30 min slot of the scene clock: white-tailed 0.02 north of 63°, 0.012 in the west (59.5–63°), 0.004
further south, ×0.3 over a city; golden 0.006. Measured with the rules (dotnet harness = `BirdTests`): 10 km of village in June
passes ~34 crows, ~45 sparrows, ~27 tits, ~15 chaffinches, ~41 fieldfares, ~8 wagtails, ~10 swallows, ~25 magpies within their
draw range (January: ~43 crows, ~32 sparrows, ~32 tits, ~24 magpies, no migrants); 10 km of farmland ~1 kestrel, ~68
fieldfares, ~41 swallows; 10 km of forest ~31 chaffinches; a km² of lake ~15 mallards, of coastal sea ~39 eiders; an hour's
coastal drive north of 63° shows a white-tailed eagle in ~47 % of drives, an hour in the mountains a golden eagle in ~17 %.

## Rendering and cost

- One procedural low-poly mesh per species and wing pose (folded, up, glide, down; ~30–60 vertices), vertex colours, drawn
  with the existing `Rally/Boats` shader (lit, fog, instanced) by `Graphics.RenderMeshInstanced` per (species, pose): no
  GameObjects, no colliders, no shadows. Flap = pose by time; hop / peck = matrix bob.
- Plan cells (128 m) within 480 m (NEAR 350 m), one or two a frame within the streaming budget; draw radius per species
  (sparrow / tit 70 m, pigeon 180 m, crow 250 m, gull 350 m, eagles 1.2 km); at most 160 birds drawn (NEAR 70), nearest
  cells first.
- Budget: < 0.3 ms per frame CPU (update + draw), ≤ 12 draw calls typical, < 0.5 MB managed.
- Determinism: cell, day and species seed a RallyRandom (RallyRandom(hash).Fork(species)); members, flight loops and eagle
  slots from the scene clock, so a friends room sees the same birds at the same places. Take-off from the car is local.

## Behaviour

- Ground flocks (crow, pigeon, sparrow, gull) peck and hop; when the car comes near (crow 35 m, gull 25, pigeon 12,
  sparrow 10) they take off away from it and land 30–60 m on; crows on the carriageway hop off to the verge instead (half).
- Perched (tits; half the sparrows; some crows) sit in a real tree's crown (TreeIndex), else on the ground or not at all.
- Flying (crow, pigeon flocks, gulls) loop round their cell at 10–35 m; eagles soar in wide banked circles 80–250 m over the
  ground and drift in and out of their cell over the slot (no pop-in near the camera).

## Tasks

- [x] Read lessons, skills README, boats / wildlife code
- [x] `World/Birds/BirdRules.cs` (pure: habitat, rates, season, activity, plans, eagles, seeds)
- [x] `World/Birds/BirdMesh.cs` (models, poses), `World/Birds/BirdLayer.cs` (cells, placement, flush, draw; TileBirdWorld)
- [x] `Gameplay/GameController.Birds.cs` + 3 one-line hooks in GameController.Sights.cs; `&birds=0` off, `&birds=N` density ×N (review)
- [x] EditMode `Tests/EditMode/World/BirdTests.cs`: eagles' places, pigeons / sparrows built-up only, no songbirds at night,
      rate bands, determinism, meshes
- [x] `Editor/PreviewBirds.cs` (`-previewBirds`: counts per species, placement checks, timing, close-up shots) + 2 hooks in PreviewShots.cs
- [x] Own clone, full EditMode suite (2026-12-19, on HEAD fc07628 + birds + Torghatten DTM 1: 1 532 tests, 1 531 passed, 1 skipped, 0 failed)
- [ ] Shots Oslo, Lofoten, mountains
- [x] Docs: CHANGES.md, README, ARCHITECTURE.md, unity/README-world.md, Help text if it lists animals

## Review

- 2026-12-19: committed on top of fc07628 (the working tree had been laid over an older HEAD; birds re-applied alone, cemeteries left
  uncommitted). EditMode suite green; the review shots are still to do.
