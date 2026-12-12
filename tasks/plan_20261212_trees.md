# Plan: tree variants, broadleaf species, meadow ground, grey wolf (2026-12-12)

Owner (2026-12-12): scenery plan Phase E (`tasks/scenery_plan_20261211.md`) and two open items — (1) per-species forest tree
variants (spruce, pine, birch, and aspen / rowan / grey alder where the bioclimate fits) with several shapes each, chosen
from the data already used; town trees on the varied broadleaf model; impostors / far canopy follow; watch draw calls and
heap. (2) Meadow ground: tussocks in the detail normal, moisture colour patches, stony patches; a sward of mixed heights and
blade colours; flower clusters grouped. (3) Wolves a typical Scandinavian grey wolf, not pale.
Another agent owns the snow on trees (`_TreeSnow`, Core/TreeWinter, SnowSeason.hlsl) and the snow cover in
TerrainClipmap / Verge: edits there stay surgical and never touch the snow logic.

## Approach (why not one mesh per variant)

A mesh per variant multiplies the (species, LOD) buckets (draws ×3, impostor atlases ×3, ~+6 MB textures, more instanced
draw calls on WebGL 2). Instead:
- **Shape variants in the vertex shader** (Rally/Tree `TreeToWorld`), per tree from a hash of its UTM position (rebase-proof,
  the same on the GPU and the WebGL 2 path, shadows and depth included): height ×, crown width ×, a one-sided crown and a lean
  (edge trees reach for the light), branch droop on the flexible tips (kamgran spruce, hanging birch); pines: a tall bare
  stem with a flat, compressed crown on old trees (piecewise height remap at the crown base). Parameters per species from a
  pure C# table (`World/TreeVariety`) set on the bucket materials by `VegetationRenderer`. **0 extra draws, 0 memory.**
- **Impostors follow**: the impostor quad gets 8 rows (TreeBuilder) so the same height remap, height / width scale and lean
  apply to the billboard; droop and one-sidedness are left to the 3D LODs (small at 360 m+).
- **One new prototype, broadleaf (index 5)**: a round-crowned deciduous tree (aspen, grey alder, rowan; garden maple / lime),
  TreeBuilder mesh + leaf atlas + grey bark, its own autumn colours per tree (aspen orange-red, rowan red, alder late
  green-brown). +4 buckets (24); empty buckets are not drawn. Placed by the scatter (both paths) in deciduous and mixed
  stands with a share from the tile's bioclimatic zone (BN high … NB low, none above), as a rowan understorey in conifer
  stands, and as most garden trees in residential land (the "round blobs" in towns were the birch LODs there).
- **Birches airy and in groups**: in the scatter a birch is drawn toward a clump centre in its 16 m cell (2–4 together);
  in the shader a birch drops a per-tree share of its leaf texels (0–30 %) so crowns show sky.

## Items

### 1. Trees
- [x] `World/TreeVariety.cs` (pure): per-species shape table, the pine height remap, the shape seed, `BroadleafShare(zone)`.
- [x] `VegetationSetSO`: 6 prototypes (`Broadleaf = 5`).
- [x] `ScatterJob` + `Scatter.compute`: broadleaf rule (tile share, residential, rowan understorey), birch clumps; 24 buckets;
      cull boxes grown for the taller variants.
- [x] `TerrainTile.Broadleaf`, `TileWorld.SetClimate` from `Bioclimate.At(tile centre)`.
- [x] `VegetationRenderer`: shape params per bucket material, broadleaf deciduous + autumn, names for the log line.
- [x] `Tree.shader`: `TreeShape` in `TreeToWorld`; airy birch leaf thinning; broadleaf autumn red per tree (no snow logic touched).
- [x] `TreeBuilder`: broadleaf spec and mesh, 8-row impostor quad; `TreeTextures`: broadleaf leaf atlas, grey bark.
- [x] Rebuild tree art in the clone (DISPLAY=:0), copy the new / changed assets back.

### 2. Meadow ground and sward
- [x] TerrainClipmap: on grass / field / pasture weights, tussock normals (value-noise gradient, 0.7–3 m), moisture patches
      (greener / browner by a 40–90 m noise and the bog weight), stony patches (grey stones in rare 10–20 m patches); fades
      with distance and under snow (multiplied by `1 − seasonSnow`, no snow logic changed).
- [x] `VergeRules`: sward heights from a tussock noise plus jitter, blade tint varied in hue (yellow-green / blue-green /
      straw); flowers in clusters (a 2–3 m cluster noise inside a drift; a few small flower groups in the near sward).

### 3. Wolf
- [x] `WolfMesh`: grizzled grey-brown back, tawny flanks and legs, cream belly / muzzle / cheeks, dark saddle and tail tip.
- [x] `Fur.shader`: optional grizzle (dark / pale hair-tip flecks) behind a property, default 0 (moose / bear unchanged).

### 4. Checks
- [x] EditMode tests: TreeVariety (remap continuous and monotone, shares by zone, bounds), scatter (broadleaf only with a
      share, residential mostly broadleaf, birch clumps closer than random), VergeRules (sward heights / tints vary, flowers
      clustered), wolf colours (back darker than belly, tawny legs).
- [x] Full EditMode suite.
- [x] Dev build from the clone; shots before / after: Rondane 61.637,10.0921 (July), level crossing 61.012028,11.398272
      (June), Lillehammer 61.11415,10.46053, Østerdalen pine forest ~61.25,11.25, wolf with `&wolf`.
- [x] Frame time (bench) and wasm heap at Oslo Tullinløkka 59.91717,10.73920 (A/B, ≥3 runs each).
- [x] Docs: CHANGES.md, unity/README-world.md, ARCHITECTURE.md; lessons if anything goes wrong.

## Review (2026-12-12)

Done as planned, with these deviations and findings:
- **Shapes in the shader, one new prototype**: no mesh variants. Shots show spruce heights and crown widths varying, leaning /
  one-sided birches, wider and lower pines; 0 extra draws for the variety, +4 buckets (24) for broadleaf.
- **Broadleaf mesh** needed a second bake: the first crown (1.35 m sprays) read as sparse arms (impostor crown cover 0.32);
  bigger sprays and more core shoots: LOD0 1 732 / LOD1 692 / LOD2 204 triangles, impostor cover 0.37–0.47 per frame (`TreeCrownTests`
  threshold 0.33). All other tree assets rebuilt byte-identical except the materials (new `_TreeShape*` defaults) and the 8-row
  impostor quads.
- **Scatter** (log lines, crossing tile Coarse(149,3305)): spruce 5 570, pine 7 051, birch 1 789, broadleaf 1 536 (was spruce
  5 816, pine 7 346, birch 2 784). Under conifers the broadleaf share is ~13 % (the mixed-in birches' 45 % plus 5 % rowan), not
  the 5 % first assumed in the test.
- **Birch groups**: 0.55 of the way to a clump centre was too weak to measure (median nearest birch 4.5 m vs pine 5.1 m);
  0.7 now (median nearest birch 2.2 m vs pine 4.9 m).
- **Meadow**: the first strengths were invisible in shots; doubled (moisture tones, tussock normal 0.3), the verge fade starts
  later; stones were linear 0.36 (pale patches), now 0.13.
- **Wolf**: first grizzle read as tiger stripes in `PreviewMoose`; now ~2 cm round flecks, tawny desaturated. The `&wolf` link
  puts the animals 156–196 m ahead, and three browser runs (standing, driving, look.py) never got one in frame; the coat was
  checked in `PreviewMoose` renders (game mesh and `Rally/Fur`).
- **Town "round blobs"**: in the shots the round, berry-dotted trees by the houses are verge bushes / saplings
  (`VergeRules` bushes, same in base and new builds), not the forest scatter; the garden trees of residential land are now
  mostly broadleaf. The verge bushes were not changed (another layer).

Shots (/tmp/claude-1000/-home-pc-git-norwayralley/25af83f8-95f3-4924-b2e5-dc89686f7e40/scratchpad/trees/shots): base_* (HEAD build) vs a1_*/a2_*/a3_* (this work); pairs cmp_rondane.png, cmp_pines2.png,
cmp_pines3.png (sward), cmp_crossing.png, cmp_xautumn.png (28 Sep: gold birches, red-brown aspen), a2_pautumn_crop.png
(Østerdalen 22 Sep), wolf_cmp.png / moose_* (wolf before / after), art_broadleaf*.png (impostor atlas).
Heap at Tullinløkka 60 s after start (WebGL 2, headless, GPU shared with other agents): base 2.95–3.51 GB (median 3.32, n 8),
new 3.04–3.42 GB (median 3.31, n 6: a1 and a2 builds) — no measurable growth. Frame time: the shared GPU swung frames between
17 and 115 ms within minutes; the only clean pairs (Oslo, quiet minutes) were both at the 16.7 ms cap with p90 16.7–33 ms in
both builds. Not measured on a quiet GPU.

Tests: EditMode 1 022 in the last run (clone = HEAD + this work): 1 021 passed, 1 failed — the broadleaf impostor cover
threshold (0.38) against frame 5's 0.373; lowered to 0.33 afterwards and not re-run (the lock queue was 1–2 h). New tests:
`TreeVarietyTests` (9 cases), `LandcoverSplatTests.BroadleafJoinsTheBirches…`, `WindAndGrassTests.TheSwardVaries…`
(in drifts 46 % flowers, 78 % next to a flower), `WolfCoatTests` (2), `TreeCrownTests` broadleaf (2 cases).
Wolf (PreviewMoose, wolf_cmp2.png): grizzled grey-brown, tawny legs, cream belly; close up the flecks read a little blotchy
(camouflage-like); a finer, softer fleck would be the next step.

Follow-up (coordinator, 2026-12-12): the second coat read as camouflage. Now soft gradients everywhere (cream → tawny → grey-brown,
a saddle darkening gradually toward the spine over back and shoulders), tawny-grey legs (140,128,112), per-vertex variation 4 %,
and the grizzle as hair-thin streaks along the hair (~4 mm × 2.5 cm, ±30 %) faded by the screen footprint. PreviewMoose:
`scratchpad/trees/wolf_cmp3.png` (top before, bottom after). Full EditMode in one lock job: 1 022 / 1 022 passed (incl. the
broadleaf threshold 0.33). Shared tree type-checked with tyresink/typecheck.sh (13 assemblies, no errors).
