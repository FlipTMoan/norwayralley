# Landscape and nature look — assessment and first fixes (2026-12-10)

Owner (2026-12-10): "see if there are some improvements to making landscapes and nature rendered better".
Skills: texture-norwegian-landscapes, optimize-web-frame-time, style-retro-norway-look, animate-streamed-world-reveal,
test-driving-game. Visual only: no change to IGround / gameplay ground, SceneLook / SkyAndTime / Sky.shader untouched
(another agent works there).

## How the pictures were taken

- Baseline = the dev build in `unity/Build/WebDev` of 12:57 (HEAD 093d561 + the uncommitted aurora / HUD work of that
  moment), copied under the lock to `scratchpad/land/base`, served on :8531.
- Isolated headless Chrome (`--headless=new --enable-gpu --use-angle=gl`, own profile dir, CDP port 9583), script
  `scratchpad/land/shots.py` + `places.sh`: per place load `?seed=beef;LAT,LON&t=…&w=few`, wait for "start buffer met",
  Enter, chase shot after 7 s, then 7 wheel notches out (wide shot).
- Places (2026-08-20): Geiranger 62.10,7.20 · Lofoten 68.2,13.9 · Hardangervidda 60.3,7.5 · Lillehammer forest road
  61.155,10.52 · Jæren 58.75,5.65 · Oslofjord 59.85,10.60; noon 13:30 and golden hour (19:45–21:00 by place); plus
  Lillehammer 24 Dec 12:30 (winter), Lillehammer 23:45 (night), Hardangervidda 20 Feb (winter).
- Shots: `/tmp/claude-1000/-home-pc-git-norwayralley/25af83f8-95f3-4924-b2e5-dc89686f7e40/scratchpad/land/shots/base_<place>_<time>_{chase,wide}.png`
  (contact sheets `sheet_b*.png` in the same folder).
- Pitfall met: CDP port 9471 was also used by another agent's harness, which drove my Chrome to its own Tromsø link
  (`drive=69.6496,18.9560&t=2026-01-25T21:20`) mid-run. Use a port nobody else's script names, and check the
  `stage: loading` line of every shot matches the link asked for.

## What reads worst (baseline)

1. **Water is tropical turquoise and ignores the time of day.** Shallow colour (0.25, 0.62, 0.66) at α 0.55 over the
   bright ground, a constant 0.35 "ambient" plus 0.65 × sun (2.2 at noon) on the body, and the reflection is the baked
   noon-sky cubemap. Oslofjord and Lofoten look Caribbean; at golden hour the water is the brightest thing in a dark
   landscape (`base_lofo_gold_*`, `base_oslof_gold_wide`). Real Norwegian water is dark (humic lakes brown-black, fjords
   deep green-blue) and mirrors its shores and mountains, which the game never shows. A white foam ring circles every
   island on a calm fjord (`base_oslof_noon_wide`).
2. **Steep rock faces are one flat grey** (Geiranger, Lofoten walls): the triplanar rock texture tiles at 8 m, there is
   no large-scale variation, and a wall facing away from the sun is ambient only, so it reads as a smeared grey plane
   (`base_geir_noon_*`). Real fjord walls have dark water streaks, paler bands and ledges.
3. **Forest ends at the 900 m tree draw distance.** Past it, forested hills are the forest-floor texture (×0.8): a green
   meadow tone. Hillsides read bald, the tree mass stops at a line (`base_geir_noon_wide`: trees in clumps up to a line,
   bare green above; Lillehammer hills in `base_lhm_noon_*` before the overlays came in). The winter look already
   darkens far forest under snow; summer had nothing.
4. **No large-scale occlusion on the terrain.** SSAO is screen-space and only works near; valley floors, gullies, the
   foot of a cliff and fjord shores get the same sky light as an open ridge, so in shade (overcast, north faces, golden
   hour) the relief goes flat.
5. **Mountain heath reads as burnt moorland** (Hardangervidda, `base_hvid_noon_*`): dark purple-brown with pink specks;
   in summer it is olive / straw with pale lichen.
6. Smaller: Jæren farmland is one even green (plot crop tints ±8 % only, no grain fields); bright lime-green birches at
   noon; trees do not take the terrain's height fog (coastal haze band) so coastal hills behind trees look inconsistent;
   distant terrain fades only into the scene fog colour (no altitude-dependent aerial perspective); tree impostors pop
   at their LOD switch at some angles; dark facetted triangles on coarse rings in low sun.

## Ranked (visible gain / cost / frame time)

| # | Change | Gain | Cost | Frame time |
|---|---|---|---|---|
| 1 | Water: Norwegian colours, lit by sun + ambient probe, live sky (scene fog colour → zenith) and the **shores and mountains mirrored** by marching the reflected ray over the coarse heightmap (14 steps, dithered, secant refine) | very high on every coast/lake/fjord, all times of day | shader + 3 materials | water pixels only: ≤ 28 fetches/pixel |
| 2 | Far forest canopy: ground under trees fades 450–900 m to a spruce/birch canopy tone by the cover texture's crown | high (every forested view) | shader | 1 fetch + ALU on far pixels |
| 3 | Sky visibility from the heightmap in the terrain vertex shader (8 directions × 24/96/384 m, relative to the tangent plane) on the ambient | high in mountains, fjords, valleys | shader | ~600k vertex fetches, nothing per pixel |
| 4 | Rock faces: water streaks and bands along the fall line | high at fjords / Lofoten / Trollstigen | shader | ALU, rock pixels only |
| 5 | Heath to olive / straw | medium (mountain plateaus) | shader | 1 line |
| 6 | Calmer shore foam | medium (coast) | materials | none |
| 7 | Field patchwork (grain, mown, fallow per plot) | medium (Jæren, Østlandet) | shader | ALU |
| 8 | Trees take the height fog (global `_HeightFog`) | low–medium (coast) | WorldStyleSO + Tree.shader | ALU |
| 9 | Altitude-aware aerial perspective (bluer, lighter far mountains, warm towards the sun) | medium | needs SceneLook (fog colours) — proposal only | ALU |
| 10 | Screen-space reflections / planar reflection | high on water | full-screen copy or second camera | too costly for the web now |

## Implemented (phase 2)

- [x] 1 water (Water.shader, Lake/Sea/River.mat): colours, sun + ambient-probe lighting, Schlick Fresnel, live sky from
  `unity_FogColor`, heightmap-marched land reflection (15 steps ×1.62, Fresnel-gated, soft near misses, fog over half the
  reflected path), thinner foam on lakes and the sea
- [x] 2 far canopy (TerrainClipmap.shader, TerrainGround.hlsl `GroundCrown`)
- [x] 3 sky visibility (TerrainClipmap.shader vertex, forward pass only)
- [x] 4 rock streaks (TerrainClipmap.shader; second version: biplanar, short — the first, along the contour, read as wood grain)
- [x] 5 heath tint (TerrainClipmap.shader)
- [x] 6 shore foam (materials)
- [x] verify: before/after shots, winter + night, EditMode suite, A/B bench (see Review)

## Review

- **Shots** (isolated headless Chrome, `scratchpad/land/shots/`): `base_*` = 12:57 build, `a4_*` / `a5_*` = with these changes
  (also other agents' work of the afternoon); contact sheets `final_1..5.png`. Water: turquoise → dark slate / green-blue
  with the sky of the moment (Oslofjord, Lofoten, Lillehammer river), Lofoten at golden hour mirrors the warm sky instead
  of glowing cyan; a debug build (`a3d_*`, hits red / sky blue) showed the march hitting the far shores and mountains.
  Geiranger walls streaked; Hardangervidda heath less red. Winter (Lillehammer 24 Dec, Hardangervidda Feb, Lofoten 28 Dec)
  and night (Lillehammer 23:45, headlights) unchanged. Some pairs differ in what had loaded (trees / verges / houses arrive
  20–40 s after START in these runs) — compare the LOG line.
- **Frame time** (isolated A/B: two dev builds back to back in one lock hold, identical wasm, only my 6 files differ;
  `&bench` 60 s, 1600×900, WebGL 2 via ANGLE-GL; the GTX 1060 was at 99–100 % from other agents' Chromes the whole time,
  so absolute numbers are 5–10× a quiet GPU and noisy ±10 ms):
  | place | without | with |
  |---|---|---|
  | Lillehammer town | 130.4 | 131.1 (one round; the second round's town runs did not start) |
  | Oslofjord coast (mostly water) | 66.4 / 63.8 | 74.2 / 78.5 (**+11 ms avg, ~+17 %**) |
  | Geiranger fjord | 83.3 / 73.1 | 75.8 / 76.2 (noise) |
  The vertex sky visibility, canopy and rock terms do not show above noise; the water march does on a water-filled view.
  It was cut once already (22 → 15 steps, Fresnel gate, stop outside loaded tiles) before this A/B.
- **EditMode**: 795 / 795 after build 4; final tree 823 passed, 1 skipped, 0 failed (824, 16:21 UTC).
- Bench pitfall: the new first-drive welcome card pauses the game, so `&bench` never starts on a fresh profile
  (`welcome: card shown` and no `bench: driving`); the A/B pre-set `localStorage rally.welcomed=1`.

## Next

1. Water march quality knob: 15 → 8 steps (or off) on a low tier / phones, or march only where `reflDir.y < 0.3`; measure on
   a quiet GPU first — the +11 ms here is on a saturated GPU.
2. Aerial perspective by altitude (bluer, lighter far mountains; warm towards the sun) — needs SceneLook's fog colours
   (proposal: SceneLook publishes `_FogHorizon` / `_FogZenith` and a haze scale height; the terrain, tree and water shaders
   blend by optical depth instead of URP's flat exp² only).
3. Trees take the terrain's height fog (global `_HeightFog`), so coastal haze does not stop at the tree line.
4. Field patchwork for Jæren / Østlandet (grain, mown, fallow per plot), stone walls as dark lines.
5. Mirror the snow line and the forest canopy in the water (the land colour is still one dark green → grey ramp).
