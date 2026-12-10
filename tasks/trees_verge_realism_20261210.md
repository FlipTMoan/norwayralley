# Plan: more realistic trees and roadside plants (2026-12-10)

Owner (2026-12-10): "The rendering of trees and roadside plants should be improved, making them more realistic, do a
search and make a plan for the most promising approaches." Research and plan only, no code changed. Related plans, not
repeated here: `plan_20261209_houses_trees.md` §2 (forest *structure*: T1 SR16 stand height, T2 dense road edge, T3
alder/aspen/rowan, T4 tree line by section, T6 gardens/seed trees) and `landscape_look_20261210.md` (far canopy past
900 m, done; #8 trees in the height fog, open). This plan is about how trees and plants are *drawn*, and slots T1/T2 in.

## 1. Current state: what looks fake and why

Screenshots (scratchpad = `/tmp/claude-1000/-home-pc-git-norwayralley/25af83f8-95f3-4924-b2e5-dc89686f7e40/scratchpad`):
`birch/after_final/live_gl2_04_forest_edge.png`, `live_gl2_02_hillside.png`, `live_gl2_15_birch_wood.png`,
`verges/flowers_final/vinje_e134_verge.png`, `verges/flowers_final/sotra_fv5234_verge.png`.

| # | What the driver sees | Why (code) |
|---|---|---|
| F1 | **Birches read as weeping willows / palms**: long hanging streamers off a few arms, crown see-through to the card structure | `TreeBuilder.Birch`: sprays `hangDir = h·0.2–0.55 + down·1` (B. pendula "streamers"); downy birch (*B. pubescens*), Norway's commonest, is upright-twiggy, and even silver birch is a dense oval crown at distance |
| F2 | **Lime / saturated green birch, near-black spruce**: two flat colours, no stand-to-stand variation | foliage albedo + `_Color`; tint is per instance (±15 %) only, no low-frequency (stand, slope, age) variation; no season except winter bareness |
| F3 | **Pixel-stair, shimmering leaf edges** (blocky crowns in every shot, worse in motion) | alpha-tested cards, **no anti-aliasing at all** (URP `m_MSAA: 1`, no FXAA/SMAA/TAA on the game camera); `mipMapsPreserveCoverage` is on but no mip-alpha sharpening in the shader |
| F4 | **Pops**: hard switch LOD0→1→2→impostor; impostor snaps between 8 azimuths (`round(az/2π·8)`) while driving past | `Tree.shader TreeToWorld` frame pick; `Scatter.compute Cull` / `TreeCullJob` put an instance in exactly one bucket |
| F5 | **Parkland, not forest**: scattered single trees on a lawn, every spruce the same 22 m, no understorey, no forest edge | ≤ 176 trees/ha then tile-scaled (T2), one height per species (T1); the forest floor is the terrain texture only; verges stop at 12 m |
| F6 | **Black hard shadows under crowns**, crowns not darker inside | crown AO only from vertex `r` (height); foliage ambient is a 2-colour up/down probe; no contact darkening at the trunk foot |
| F7 | **Verge: green tufts on bare soil in the mown strip; pure-magenta flower walls of one height** | herb lattice 0.8 m → separate tufts on a soil-coloured terrain band; flower kinds drawn at full chroma, one height per kind ×0.7–1.0, all in flower all summer (no phenology) |
| F8 | Everything moves in one sine; plants do not react to the car | `Tree.shader` / `Verge.shader` wind: per-tree phase sine, no gusts travelling across the landscape |

Things that already work and must be kept: one draw per (species, LOD) bucket on both paths, crown-volume normals on
the cards, translucency/back light, winter bareness (`SnowSeason.hlsl`), rank-ordered verge fade, ground-snapped verge
plants (`TerrainGround.hlsl`), bioclimate palettes (`VergeRules.Palettes`).

## 2. Candidate techniques (all WebGL-2 feasible unless noted)

| Technique | Realism gain | Frame time / memory | Effort | Risk | Sources |
|---|---|---|---|---|---|
| **A. Alpha-test AA**: mip-scaled alpha (`alpha *= 1 + mip·0.25`, Golus) + camera **SMAA/FXAA** (URP per-camera, realistic preset only); optional **MSAA 4× + AlphaToMask** with sharpened alpha `(a-cut)/fwidth(a)+0.5` on desktop | high (F3, every frame) | FXAA ~0.2–0.4 ms, SMAA ~0.6–1 ms at 1080p; MSAA 4× ≈ +100 MB GPU memory at 1080p HDR and bandwidth (avoid on phones) | S | MSAA on WebGL had a URP resolve bug, fixed in 6000.0.23 (we are on 6000.6.9); CRT preset must keep its look | [1] [2] [3] [4] |
| **B. Dithered LOD cross-fade** in the band before each switch: the cull puts the instance in *both* buckets, the shader clips with complementary screen-space noise (IGN / blue noise) from the distance, no per-instance data | high (F4) | +5–10 % tree instances drawn in bands; 0 memory | S–M | depth/shadow passes must clip identically (lesson 2026-11-19: depth vs colour) | [5] [6] |
| **C. Impostor frame blending**: 16 azimuths (4×4 atlas), blend the 2 nearest frames (dithered pick or 2 samples) | med–high (F4 far) | atlas 512² → 1024×512 per map; +1 sample | S | baker re-run; frame seams | [7] [8] |
| **D. Hemi-octahedral impostors with depth** (8×8 views over the upper hemisphere, 3-frame blend, depth for parallax / depth-offset / shadows) | med (hills, overhead cam, impostor shadows) | ~1024² × 3 maps per species (~10–15 MB compressed for 5 species); 3–6 samples/pixel | M | re-implement our own baker (no MIT URP baker found; Amplify is paid); reference: Godot impostors MIT | [7] [8] [9] [10] |
| **E. Colour and macro variation**: per-stand low-frequency world noise (hue/value), age/height tint, birch desaturated toward olive, spruce lifted to blue-green, gradient darker toward the crown core and base; season tint (spring light green, autumn yellow birch / orange aspen) from date and latitude | high (F2) | ALU only | S | colour targets must come from photos (reference loop) | [11] [12] |
| **F. Crown occlusion**: bake AO from crown depth (distance to hull / ray count) into vertex `r` instead of height; contact darkening ring on the ground under trees (terrain shader reads the cover crown or a tree-density mip) | med (F6) | bake time only; 1 fetch in terrain | S–M | terrain shader is owned by the landscape agent today | [11] [13] |
| **G. Species shape fixes in `TreeBuilder`**: downy birch (upright twigs, dense oval), silver birch only in BN/SB lowlands; spruce kamgran/børstegran/plategran forms (comb vs brush vs flat hanging branchlets, region mix); pine flat crown with sky holes; height/age variants via T1 | high (F1, F5) | 0 (same budgets) | M | rebake all art; keep tri budgets | [14] [15] |
| **H. Hierarchical wind** (Crysis main bend + detail bend) driven by one **scrolling 2D gust texture** shared by trees, verges, snow spray | med (F8) | 1 fetch per vertex | S–M | keep sway small at speed (motion sickness, reading) | [16] [17] [18] |
| **I. Verge grass as a continuous field**: near the car (≤ 30–40 m) instanced blade-clump cards on a denser lattice (0.3–0.4 m) in the mown and tall bands, wider and fewer with distance (Tsushima), fade to the terrain's own verge tint; terrain verge band grass-coloured not soil | high (F7) | +20–60 k verts in near cells (measure); WebGL 2 without compute: build in `VergeMesh` as now | M | vertex memory per cell (`VergeLayer` 52 B/vert) | [19] [20] |
| **J. Plant phenology**: flowering windows per kind by day-of-year, latitude and height (cow parsley late May–June, lupin June–July, fireweed July–Aug, meadowsweet July, heather Aug, grass seed-heads straw from Aug); plants out of flower drawn as green stems | high (F7, real Norway) | 0 (rules + atlas cells) | S | needs a "green / seed" atlas cell per kind | [21] [22] |
| **K. Car interaction**: verge plants within ~2 m of the wheels bend away (global array of 4 wheel positions in the vertex shader) | low–med (fun, near only) | ALU | S | — | [19] |
| **L. Imported CC0 tree models** (Sinnaeve fir/birch, Quaternius) | low–med: not Norwegian species shapes, high-poly, foreign style; our procedural route already fits the budget | big meshes, licence bookkeeping | M | conflicts with "every byte ours" | [23] [24] |
| **M. GPU-driven extras** (BatchRendererGroup, compute grass on WebGPU) | — (perf, not look) | WebGPU only; WebGL 2 needs the CPU twin anyway | M–L | Unity WebGPU indirect is experimental | [25] |

Rejected for now: TAA + hashed alpha (needs motion vectors for indirect draws, ghosting at speed); alpha blending
foliage (sorting); imported scanned foliage (Megascans is not CC0); planar grass "terrain detail" (Unity Terrain not
used here).

## 3. Norwegian realism notes (art direction for the phases)

- **Spruce (gran)**: narrow cone, W/H 0.22–0.32, branches to the ground on edge and free-standing trees, interior trees
  bare 0.3–0.5 H; forms: *kamgran* (comb: hanging branchlets, common inland/north), *børstegran* (brush), *plategran*
  (flat). Dark blue-green, not black; new shoots light green in June. Edge trees form a closed "wall" beside roads.
- **Scots pine (furu)**: straight bare stem, grey plated bark low, **orange-red flaky** high; flat-topped irregular crown
  with sky holes; grey-olive needles; on dry moraine, rock and bog (stunted).
- **Birch**: *downy birch* (B. pubescens) dominates — upright twigs, dense oval crown, greyish-white bark; *silver birch*
  (B. pendula, hanging twigs, black-fissured base) in southern and eastern lowlands only; *mountain birch* multi-stem,
  twisted, at the tree line. Leaves: light "mouse-ear" green mid-May (south) to mid-June (north/high), olive-green
  summer, **yellow** mid-Sept (north/high) to mid-Oct (south coast), bare Nov–Apr (done).
- **Forest edge along roads**: verge grass → 2–10 m of cleared scrub (birch, grey alder, willow, rowan saplings 1–3 m,
  cut every few years) → mantle of young birch/spruce → the stand wall. Understorey: bilberry/lingonberry and heather
  carpets, mosses, ferns in moist spruce, lichen white-grey on pine heath.
- **Roadside plants by season** (south-east lowland; later northward and upward): cow parsley (hundekjeks) white walls
  late May–June; lupin (hagelupin, invasive, along roads in all counties) mostly **blue-violet**, some pink/white,
  June–July; fireweed (geitrams) pink-purple July–Aug on cuttings and burns; meadowsweet (mjødurt) cream in damp ditches
  July; tall grass straw from August; heather purple Aug above the tree line and on the coast heaths.

## 4. Recommended phases

### Phase 1 — clean edges, no pops, right colours, a birch that reads as birch (biggest win, small cost)

Changes (all on both paths; shader parts after the landscape agent has released `Tree.shader` / `Verge.shader`):
1. **AA (A)**: `Tree.shader`, `Verge.shader`: mip-level alpha scale before `clip` (helper in a shared
   `FoliageAlpha.hlsl`). Camera: SMAA (or FXAA on the low tier) on the realistic preset in `WorldStyleSO` / `SceneLook`
   (not in Retro/CRT). MSAA 4× + `AlphaToMask On` behind a desktop-only quality flag as an experiment.
2. **LOD cross-fade (B)**: `Scatter.compute` Cull and `TreeCullJob`: within `FadeBand` (10 % of the switch distance,
   ≥ 8 m) before each switch emit the instance into both buckets; `Tree.shader`: `_LodIndex` per bucket material,
   fade from the distance and `_ProtoLod`, complementary IGN dither in colour, depth and shadow passes.
3. **Impostor frames (C)**: `TreeBuilder.Frames` 8 → 16 (4 × 4), dithered blend of the two nearest frames in
   `TreeToWorld` / `Surface`. Rebake (`Rally → Rebuild Tree and Ground Art`).
4. **Colours (E)**: retune foliage/bark tints and `TreeTextures` birch/spruce palettes against photos; add a 300–600 m
   world-noise stand tint (±hue, ±value) to the per-instance tint (`Tree.shader`), crown-core darkening from vertex AO;
   season tint (spring/autumn) through a `_LeafSeason` global next to `_SnowSeason` (C# in `Core/SnowCover` or a new
   `Core/LeafSeason`, date + latitude + height).
5. **Birch shape (G, part)**: `TreeBuilder.Birch`: downy form as the default (sprays shorter, more upright, more of them
   in the core; streamer form only for a silver-birch variant later), keep ≤ 3 k / 800 / 200 tris.
6. **Verge colour pass (F7, cheap part)**: flower tints toward real chroma (lupin blue-violet majority), ±25 % height
   jitter per plant, green stems/leaves visible under spikes (`VergeTextures`, `VergeRules.Kinds`).

Cost: ALU + ~0.3–1 ms post AA; +5–10 % tree instances in fade bands; impostor atlas ×2 (~+2–4 MB). Effort ~3–4 days.

Acceptance:
- Shots (PreviewShots and live web, WebGL 2 and WebGPU): Lillehammer forest road noon (`04_forest_edge`,
  `02_hillside`, `15_birch_wood` poses), Vinje E134 verge, Sotra fv5234 verge, Geiranger wide golden hour; before/after
  side by side; one **10 s drive-past video or 5-frame strip** at 80 km/h showing no LOD/impostor pops.
- Frame time: `?bench&...` 60 s at Lillehammer and Oslo (town) on WebGL 2 and WebGPU: p95 within +1 ms of baseline
  (benches on a quiet GPU, ±2 % noise per lessons 2026-11-20).
- Tests (EditMode): `TreeCullJobTests` — an instance in a fade band lands in both buckets, outside in exactly one; the
  GPU/CPU twins agree (existing pattern). `LeafSeason` — dates/latitudes give spring/summer/autumn/bare in the expected
  order and match the HLSL twin.

### Phase 2 — a forest, not a park (structure + shading depth)

1. **T1 + T2** from `plan_20261209_houses_trees.md` (SR16 stand height and stems/ha; dense 40–80 m road edge;
   capacity per path measured). This is the largest realism step after phase 1 and needs phase 1's cross-fade to hide
   the extra LOD traffic.
2. **Forest edge and understorey**: extend `VergeRules` bands past 12 m to a *forest-floor* band (12–40 m, near cells
   only) with bilberry/heather/fern/moss-patch cards and a scrub mantle (birch/alder/willow saplings) where the cover
   is forest; reuses `VergeMesh`/`VergeLayer`, no new draw path.
3. **Crown AO bake (F)**: `TreeBuilder` AO from crown depth (rays to the hull) into vertex `r`; impostor bake inherits it.
   Ground contact darkening under trees in the terrain shader (coordinate with the landscape agent).
4. **Spruce forms and pine crown (G)**: kamgran/børstegran variants by region (seeded per stand), pine with sky holes and
   flat top; spruce interior form (T7) on WebGPU only.
5. **Phenology (J)**: `VergeRules` flowering windows (pure, tested), "green" and "seed" atlas cells per flower kind.
6. **Height fog on trees** (landscape #8) if not already done.

Cost: T2 +2–8 k near instances (mostly LOD1–2/impostor); understorey +1 draw per near verge cell (already one per
cell — same mesh); ~0 for the rest. Effort ~1–1.5 weeks. Acceptance: the phase 1 shots plus Trysil/Elverum pine heath,
Saltdal (north), Hardangervidda edge; bench as above; tests for the forest-floor band rules and phenology.

### Phase 3 — life and close-up quality

1. **Grass field near the car (I)**: denser blade-clump lattice ≤ 40 m in the mown/tall bands, widened clumps with
   distance, terrain verge tint grass-green under it (with the landscape agent); LOD by cell distance.
2. **Gust wind field (H)**: one 256² scrolling noise texture (`Core` global, CPU twin for tests and sounds), Crysis-style
   main + detail bend in `Tree.shader`, the same field in `Verge.shader` so gusts roll across verges then trees.
3. **Car interaction (K)**: wheel positions as a global; plants within 2 m bend away and recover.
4. **Hemi-octahedral impostors with depth (D)** if phase 1's 16-azimuth billboards still look flat from hills and the
   overhead camera; impostor shadows from the depth map (lets far trees cast shadows cheaply, `FarShadows`).
5. **More species (T3)**: grey alder, aspen (autumn orange clones), rowan (red berries in autumn).

Cost: grass ≤ 1 ms GPU at 1080p (target; measure on a laptop iGPU), +vertex memory per near cell; impostors +10–15 MB.
Effort ~2 weeks. Acceptance: close-up verge shots at 1 m and 10 m, overhead camera over forest, 60 s bench p95
≤ baseline + 1.5 ms; phone width check (`build-mobile-driving` budgets).

## 5. Assets (none needed; owner approval required before any download)

The plan stays procedural (TreeBuilder / TreeTextures / VergeTextures). Optional *reference-only* downloads, to compare
silhouettes and colours, not shipped:
- Midge Sinnaeve tree sets (fir ×5 with 2048×3072 PBR textures, birch, others), FBX/.blend, CC0, ~100–500 MB,
  via CG Channel links [23].
- Quaternius "Textured Lowpoly Trees" (45 trees incl. birch/pine), FBX/OBJ/blend, CC0, ~20 MB, itch.io [24].
- EZ-Tree (dgreenheck), MIT code, browser generator — useful as a parameter reference for branch hierarchies, not as a
  dependency [26].
Photo references for colour targets: Wikimedia Commons (CC BY-SA, reference only, not shipped).

## 6. Sources

1. Ben Golus, "Anti-aliased Alpha Test: The Esoteric Alpha To Coverage" — https://bgolus.medium.com/anti-aliased-alpha-test-the-esoteric-alpha-to-coverage-8b177335ae4f
2. lisyarus, "Exploring ways to mipmap alpha-tested textures" — https://lisyarus.github.io/blog/posts/exploring-ways-to-mipmap-alpha-tested-textures.html
3. Unity manual, AlphaToMask — https://docs.unity3d.com/Manual/writing-shader-alpha-to-mask.html
4. Unity issue UUM-90459, URP MSAA on WebGL — https://issuetracker.unity3d.com/issues/scene-is-not-rendered-and-renderpass-errors-when-urp-msaa-is-enabled-in-the-webgl-player
5. Unity manual, LOD transitions / cross-fade — https://docs.unity3d.com/Manual/lod/lod-transitions-lod-group.html
6. Unity `BatchDrawCommandFlags.LODCrossFade` (dither factor per instance) — https://docs.unity3d.com/6000.0/Documentation/ScriptReference/Rendering.BatchDrawCommandFlags.LODCrossFade.html
7. Octahedral imposters (baking, 3-frame blending, parallax) — https://smailikhappy.github.io/posts/Octahedral_imposters/
8. arycama, "Imposter Baking and Rendering" — https://arycama.github.io/2024/10/05/Imposters.html
9. SIsilicon, Godot Octahedral Impostors (MIT; hemi/full, frame blending, depth) — https://github.com/SIsilicon/Godot-Octahedral-Impostors
10. "A forest of octahedral impostors" (three.js, web) — https://discourse.threejs.org/t/a-forest-of-octahedral-impostors/85735
11. T. Sousa, GPU Gems 3 ch. 16 "Vegetation Procedural Animation and Shading in Crysis" — https://developer.nvidia.com/gpugems/GPUGems3/gpugems3_ch16.html
12. J. van Muijden, "GPU-Based Procedural Placement in Horizon Zero Dawn" (GDC 2017; ecotopes drive colourisation) — https://www.guerrilla-games.com/read/gpu-based-procedural-placement-in-horizon-zero-dawn
13. Spherical / hull foliage normals and back-face handling (Polycount) — https://polycount.com/discussion/72325/tree-making-fast-technique/p2
14. SNL, "gran" (narrow pyramidal crown, needles to the ground when free-standing) — https://snl.no/gran
15. UiO, gran growth forms (hengegran/kamgran, børstegran, plategran) — https://www.mn.uio.no/ibv/tjenester/kunnskap/plantefys/botanikk/gran.html
16. GPU Gems 3 ch. 6 "GPU-Generated Procedural Wind Animations for Trees" — https://developer.nvidia.com/gpugems/GPUGems3/gpugems3_ch06.html
17. GPU Gems 1 ch. 7 "Rendering Countless Blades of Waving Grass" — https://developer.nvidia.com/gpugems/gpugems/part-i-natural-effects/chapter-7-rendering-countless-blades-waving-grass
18. E. Wohllaib, "Procedural Grass in Ghost of Tsushima" (GDC 2021; shared 2D wind noise) — https://gdcvault.com/play/1027214/
19. Unity Grass (Tsushima-style clumps, open reimplementation) — https://cainrademan.github.io/Unity-Grass/
20. GodotGrass (view-space widening, distance LOD) — https://github.com/2Retr0/GodotGrass
21. SNL, hagelupin — https://snl.no/hagelupin
22. Statsforvalteren Innlandet, hagelupin along roads — https://www.statsforvalteren.no/innlandet/miljo-og-klima/naturmangfold/fremmede-arter/fremmede-arter-med-store-forekomster-i-innlandet/hagelupin/
23. CG Channel, Midge Sinnaeve free CC0 tree models — https://www.cgchannel.com/2020/11/download-15-free-hi-res-tree-models-in-fbx-format/
24. Quaternius, Textured Lowpoly Trees (CC0) — https://quaternius.itch.io/textured-lowpoly-trees
25. Unity WebGPU limitations — https://docs.unity3d.com/Manual/WebGPU-limitations.html
26. EZ-Tree (MIT) — https://github.com/dgreenheck/ez-tree
27. NVIDIA, Hashed Alpha Testing (why not chosen: needs TAA) — https://research.nvidia.com/publication/hashed-alpha-testing

## 7. Open questions for the owner

- AA: accept SMAA on the realistic preset (~0.6–1 ms), or try MSAA 4× + alpha-to-coverage on desktop first?
- Phase 2 T2 raises tree counts near roads; OK to spend ~1–2 ms on WebGL 2 laptops for a real forest wall?
- Reference downloads in §5: approve any?

## Review

Owner decisions (2026-12-10, via the lead agent): SMAA (FXAA if SMAA fails on WebGL) on the realistic look only, no
alpha-to-coverage / MSAA now; phase 2's forest wall accepted at ~1–2 ms behind one VEGETATION quality setting.

### Phase 1 (2026-12-10) — done, not committed

- [x] **A. AA**: `Shaders/Foliage.hlsl` `RallyMipAlpha` (+12 % alpha per mip, capped at 6; the importer already preserves
  coverage, so kept small) in every pass of `Rally/Tree` (cards, impostor) and `Rally/Verge`, derivatives taken before any
  `clip`. `WorldStyleSO.Antialiasing` = SMAA medium on the game camera (`ApplyAntialiasing(Camera.main)` from `Apply`),
  `None` on the retro preset. SMAA works on WebGL 2: on the car's outline the hard steps (>60 levels) fell 459 → 350 and
  the soft ones rose 991 → 1294 in the same shot. MSAA / alpha-to-mask not done (owner).
- [x] **B. LOD cross-fade**: `TreeLod` (TreeCullJob.cs): band = max(8 m, 10 % of the switch); in the band the tree goes
  into its bucket and the next; `Scatter.compute` Cull is the GPU twin. `Rally/Tree` gets `_LodFade` per bucket
  (`VegetationRenderer.SetLodFade`) and keeps the interleaved-gradient-noise pixels in [low, high) in colour, depth and
  shadow passes; the impostor also fades out over the last 10 % before the draw distance. Tests: an instance in a band is
  in both buckets, outside in one; coverages of all LODs sum to 1 at every distance. Seen: a tree standing in a band shows a
  fine stipple in a still frame (the price of dithering without TAA).
- [x] **C. Impostors**: `TreeBuilder.Frames` 16 (4 × 4, atlas 512 × 1024, importer max size raised so it is not halved);
  the shader computes the two frames either side of the view and picks one per pixel by a second dither (gradients from
  the first frame). `TreeCrownTests` reads the 4 × 4 layout (birch crown cover min 0.52, mountain birch 0.41).
- [x] **E. Colours**: spruce atlas lifted to blue-green, birch olive (`TreeTextures`); stand shade from UTM value noise
  (512 / 256 m via `_VergeOrigin`, rebase-proof); crown core darker / bluer from vertex AO (×0.86–1). **Leaf season**:
  `Core/LeafSeason` (own phenology: autumn turn 288 − 3·(lat−58) − 4/100 m (+7 d coast), leaf-out 125 + 3.5·(lat−58) +
  4/100 m (−5 d coast); colour ramp 30 d, leaf fall 20 d after the turn, fresh green 25 d after leaf-out), `_LeafSeason`
  eased with `_SnowSeason` in `GameController.Snow`; `LeafSeason.hlsl` twin; bare = max(winter leafless, this). Birch
  `_AutumnColor` golden, shrub red-orange. The winter model's leafless still starts in early October at Lillehammer
  ~400 m, so autumn shots there show half-bare birches; the far canopy (terrain shader) stays green in autumn.
- [x] **G (part). Birch**: downy form default (short sprays out and up, steeper branches, rising side shoots, narrower
  crown, 18 core sprays); `pendula: true` keeps the old streamers. Triangles unchanged in budget (LOD0 2648, LOD1 898,
  LOD2 244). `TreeBuilder.RebuildTrees` (menu Rally → Rebuild Tree Art Only) rebuilds trees without the scene / ground art.
- [x] **F7 (cheap part). Verges**: lupin pink weight 1 → 0.3 (BN), 1.5 → 0.45 (SB/MB), mixed stands 30 % → 12 % pink;
  lupin / fireweed / far colours at real chroma; palmate leaves under the lupin spikes; `VergeRules.HeightJitter`
  (±25 % per plant on tall grass, flowers, tufts) through `VergePlant.Stretch`.
- [x] Tests: EditMode 804 / 804 (new: `LeafSeasonTests` ×3, `TreeCullJobTests` fade band ×2; `TreeCrownTests` updated to 4 × 4).
- Shots (isolated headless Chrome, dev build, 1600 × 900, WebGL 2): `scratchpad/trees1/shots/{before,after}_*` (first
  after build) and `scratchpad/trees1/final/before_*`, `final3/after_*` (final build); places: Lillehammer forest road
  61.155,10.52 (summer, 24 Sep, 2 Jun, 24 Dec, night 23:45), Vinje 59.62,7.99, Sotra 60.345,5.107, Geiranger golden hour.
  Browser shots wait for the car tile's `trees placed` + 20 s (lessons 2026-12-10). Final set: `final/before_*` vs
  `final4/after_*` (build 2) and `final5/after_*` (build 3, autumn colour); drive strips `strip/{before,after}_drive_d0..7`.
- What the shots show: birches olive and upright (no weeping-willow streamers) in summer at Lillehammer, Vinje and
  Geiranger; spruce a little lighter and bluer; verges with mixed heights and fewer, less neon pink spikes (inland the pink
  ones are mostly fireweed, which is pink); winter (24 Dec) and night with headlights unchanged in kind (bare birches,
  needles kept, verge plants gone under snow, plants lit in the beams); car and window outlines visibly smoother (SMAA).
  A tree in a cross-fade band shows a fine stipple in a still frame.
- **Not met / open**: (1) autumn yellow hardly shows at the Lillehammer forest road on 24 Sep / 1 Oct: the winter model's
  `SnowCover.Leafless` (snow window + 40 days) already thins the birches there in September, so they read as pinkish twigs
  with beige leaves; suggestion: let `LeafSeason` own deciduous autumn bareness (and the verge dormancy start) and keep
  `SnowCover` for snow, after agreeing it with the winter-look owner. (2) Frame time: see below; the absolute budget could
  not be checked. (3) WebGPU not tested (headless Chrome here runs ANGLE GL = WebGL 2 only). (4) Sotra had no trees /
  verges in any run (its live map features did not arrive). (5) The 2-s drive strips cannot prove "no pops" frame by frame;
  the cross-fade is proven by the tests (coverage sums to 1, both buckets in the band) and stills.
- **Frame time** (60 s `&bench&probe`, 1600 × 900, WebGL 2, ABBA with warm caches; the GPU was shared with another
  Chrome rendering continuously, so frames were ~75–85 ms instead of ~8 ms and only the relative change means anything):
  forest road 61.155,10.52 (Jul 13:00): avg 81.5 / 78.0 → 84.6 / 85.3 ms (+6.5 %), p95 145 / 147 → 163 / 163 ms (+12 %),
  trees drawn ~2030 → ~2100 (+3.5 %, the band duplicates); Geiranger village, golden hour: avg 73.9 / 71.9 → 74.8 / 72.5
  (+1 %), p95 135 / 138 → 138 / 139 (+1.5 %). CPU `.veg.render` 145 ms over the drive. The forest-road rise is GPU
  (SMAA's three full-screen passes and the double-drawn band trees on a contended GPU); re-bench on a quiet GPU before
  deciding, and if it holds, the cheapest lever is SMAA quality Low or FXAA on the VEGETATION LOW tier (phase 2).
- Kartverket's elevation WCS answered HTTP 500 / 404 from ~16:10 UTC, so later loads used profiles with the area cached.

### Phase 2 (2026-12-10) — done, not committed

Owner additions (via the lead): the VEGETATION setting, LeafSeason owning autumn, the far canopy following the leaf season,
olive verge bushes; the terrain shader was free for the ground items.

- [x] **VEGETATION** setting: `World/VegetationQuality` (pure: default LOW on touch / HIGH on desktop, parse / store, wall
  boost, wall budget, floor reach, AA mode), `GameController.Vegetation` (localStorage `rally.vegetation`, applies at once:
  `TileWorld.RefreshForest`, `VergeLayer.InvalidateAll`, `WorldStyleSO.ApplyAntialiasing`), SETTINGS row `vegetationBtn`
  (DISPLAY) + help text, start-screen summary. HIGH: wall, forest floor, SMAA; LOW: phase-1 forest, verges only, FXAA.
- [x] **T2 forest wall**: ×3 trees per cell within 32 m of a road / pad band, fading to ×1 at 64 m, forest / open land
  only, 24 a cell at most (was 8), a 30 % birch fringe within 16 m. Distance: chamfer field on the CPU path
  (`ScatterJob.EdgeField`), ring search in `Scatter.compute`. The forest keeps its 12 000-tree budget; the wall has its own
  (8 000 GPU / 4 000 WebGL 2, store 20 000 / 16 000) and is shrunk per tile to fit (`TerrainTile.WallBoost`). First version
  counted the wall in one budget and thinned the forest behind it to half (29 % vs 57 % at Lillehammer): split.
- [ ] **T1 stand height / stems from SR16**: not done — needs two more SR16 WMS layers per tile (`SRRHOYDEO`,
  `SRRTREANTALL`) and a cover-texture channel; Kartverket/NIBIO live services were failing all afternoon, so it could not be
  verified. Deferred to its own step.
- [x] **Forest floor and mantle** (`VergeRules.Floor`, bush pass to 40 m on HIGH): saplings 12–20 m, then bilberry / fern
  (spruce), lichen / heather / crowberry / bilberry (pine), fern / bilberry / grass (birch); new atlas cells Bilberry,
  Fern, Lichen.
- [x] **Crown AO** (`MeshBuilder.CrownAo`, 12 height slices, radius over hull): in the vertex AO and the impostors (the
  impostor bake now draws a fresh mesh: baking the saved asset after `CopySerialized` gave byte-identical impostors).
- [x] **Ground darker under crowns** (TerrainClipmap, up to −24 % by crown cover, out to the far canopy).
- [ ] **Spruce forms / pine sky holes (G)**: not done (time); the birch got its form in phase 1.
- [x] **Phenology** (`VergeRules.FloweringWindow` / `Flowering`, `VergeSite.Day/Northing`, `VergeLayer.SetDay`): out of
  season a flower drift is tall green grass. No new atlas cells (the plan's "green / seed" cells): green grass stands in.
- [x] **Height fog on trees and verges** (landscape #8): `Foliage.hlsl RallyHeightFog`, `_RallyHeightFog` from WorldStyleSO.
- [x] **Leaf season owns the trees' leaves** (autumn fall and spring leaf-out; snow cover keeps them bare); far birch canopy
  gold → grey-brown; verge bushes yellow-orange in autumn. `SnowCover.Leafless` now only drives verge dormancy and the
  terrain's straw grass.
- [x] **Olive verge bushes** (birch sapling, raspberry, rowan, hazel, dog rose in `VergeTextures`).
- [x] Tests: `ForestEdgeTests` (6: quality defaults / budgets, wall multiplier, scatter wall on HIGH only with the forest
  behind unchanged, wall budget never thins the forest, forest-floor rules, flowering windows). Full EditMode suite below.
- **Tests**: EditMode 829 / 829 (the build-1 run had one unrelated Burst-service gRPC error in `BuggyTests`, green on re-run).
- **Shots** (isolated headless Chrome, WebGL 2, 1600 × 900, dev builds; Kartverket's elevation WCS answered HTTP 500 all
  evening, so only Lillehammer forest road and Geiranger, cached in two browser profiles, could load): scratchpad
  `trees2/final/{high,low}_*`, `trees2/final4/high_*` (last build), `trees2/shots/a1h_*` (Sep 22 / Oct 12), contact sheets
  `trees2/art/final_sheet_a.png`, `final_sheet_b.png`, `a1_autumn.png`, `a4_june_july.png`; pre-phase-1 and phase-1
  references in `trees1/final/before_*`, `trees1/final4/after_*`. Seen: 22 Sep golden birches and yellow-orange verge
  bushes, 12 Oct bare birches (both were bare-pink in September before); more trees beside the road at Lillehammer on HIGH
  (14 513 trees in the car's tile vs 11 075, `forest wall ×3.00`); verge bushes olive; flowers follow the date (no fireweed
  yet on 15 Jul at ~650 m, white cow parsley / yarrow in Geiranger in August); night with headlights and 24 Dec unchanged
  in kind. The two cached places are mostly fields and open land, so the wall and the forest floor show less than they
  will on a real forest road (Elverum / Trysil could not load).
- **Frame time** (60 s `&bench&probe`, Lillehammer forest road, 15 Jul 13:00, WebGL 2, 1600 × 900, warm caches):
  - quiet GPU (after 20:00), order pre / HIGH / LOW / pre: 60 s avg 21.9 / 21.5 ms (pre-phase-1) → LOW 22.3 → HIGH 22.9;
    p95 51 / 49 → 53 → 55; once the trees are in (last 40 s) 19.3 → 19.8 (+0.5 ms) → 20.4 (+1.1 ms), p95 ~43.5 → 46 → 48;
    median 17 ms everywhere (the 60 fps cap). Trees drawn 2 030 → 2 095 (LOW, band duplicates) → 3 495 (HIGH, the wall).
  - loaded GPU (another Chrome at 100 %, ABBA, 2 runs each): forest road loaded-window avg 87.8 → LOW 94.8 (+8 %) → HIGH
    105.1 (+20 %); Geiranger village 73.9 → 76.1 (+3 %) → 79.3 (+7 %), p95 unchanged there.
  - CPU (`&probe` totals over the drive): `.scatter` 210 ms → 2 300 ms with the first wall (a ring search per cell on
    IL2CPP) → 395–450 ms with the chamfer field; `.veg.render` (WebGL 2 cull) ~600 → 670–1 070 ms on HIGH (more instances).
  - Verdict: HIGH costs ~1 ms in the frame on this desktop and ~20 % on a GPU that is already saturated; LOW stays within
    ~0.5 ms of the pre-phase-1 build. Touch devices default to LOW.
- Not done: T1 (SR16 stand height and stems), spruce forms / pine sky holes, spruce interior form (T7); "green / seed"
  atlas cells (green grass stands in for flowers out of season). Verge plants' spring dormancy (straw in early June on
  higher ground) still follows the winter window's `Leafless` — left to the winter-look owner.

### Phase 3 (2026-12-10) — done, not committed

- [x] **Grass field near the car (I)**, HIGH only: cells within 40 m of the camera get a second herb lattice half a step
  off the first (`VergeBuilder.Build(fill: true)`, `VergeRules.FillGrass`: grass only), fade ranks 0.75–0.83 so it is whole
  to ~60 m and gone by ~76 m; dropped again past 90 m. The terrain's verge band under it is grass-green instead of earth.
  First build used ranks 0.9–1, which the shader's rank fade (keep = (density − rank) × 6) never let grow to full size:
  fixed and pinned by a test.
- [x] **Gust wind field (H)**: `World/WindField` + `Foliage.hlsl RallyGust` (UTM-fixed value noise 64 / 16 m drifting
  downwind), `_RallyWind` from the weather's wind each frame (`GameController.Vegetation`); trees: main bend downwind with a
  swing plus the detail flutter, both × the gust; verges: the same field. Analytic noise instead of the plan's 256² texture
  (no texture fetch, no upload; the C# twin is exact).
- [x] **Car interaction (K)**, HIGH only: `_RallyCar` capsule (axle to axle, 1.6 m), verge plants lean away and are pressed
  down; stateless, so they stand up as soon as the car has passed (no slow spring-back).
- [ ] **Hemi-octahedral impostors (D)**: not done, by choice. Overhead (camera 1) and wide shots at Lillehammer and
  Geiranger (`trees3/art/overhead_p2.png`): within the overhead view the trees are the 3D LODs (to 360 m) and read as
  crowns; the billboards only show far out at low angles, where the 16 blended views hold. ~10–15 MB and a new baker
  for views few players see.
- [ ] **More species (T3: grey alder, aspen, rowan)**: not done — not cheap (a species is a new prototype: scatter mapping
  on both paths, 4 more buckets, builder, textures, impostor). They exist as verge saplings already.
- [x] **Leftovers**: pine crowns with sky gaps and a flatter top (two branches in five tufted only at the tip); fireweed a
  week earlier (176–238). Spruce forms (kamgran / børstegran / plategran) and T7 not done.
- [x] Tests: `WindAndGrassTests` (3: strength / direction, gusts fixed in the land and drifting downwind, fill = grass only
  with the right ranks); `VergeTests.LayerBuildsNearCellsWaitsForTheTileAndRebuildsOnInvalidate` counts the fill pass on
  HIGH. EditMode 832 / 832.
- Shots (`trees3/final/`, `trees3/art/`): `b2_low_high_crop.png` (the mown strip: sparse tufts on LOW, a denser sward on
  HIGH), `p2_vs_p3_chase.png` (fireweed back on 15 Jul), `drive_strip.png` (steering into the verge at ~45 km/h; motion
  blur makes the bending hard to judge in stills), `pine_cmp.png` (old / new pine impostor), plus Sep, night and Geiranger
  in `final/high_*`. Kartverket's WCS was still failing; cached Lillehammer / Geiranger only.
- Frame time (60 s `&bench&probe`, Lillehammer forest road, WebGL 2, 1600 × 900, ABBA phase 2 HIGH / phase 3 HIGH / LOW;
  the GPU carried a steady load from another Chrome, ~40 ms frames): phase 2 HIGH avg 39.1 / 39.0, p95 52 / 52 → phase 3
  HIGH 40.4 / 40.4 (+1.4 ms), p95 56 / 53; last 30 s 42.6 → 44.2. Phase 3 LOW 35.2 / 35.1, p95 50 / 47 (3.9 ms under phase-2
  HIGH). CPU: `.verge.build` 335 → 465 ms over the drive (the fill pass), `.veg.render` unchanged.
