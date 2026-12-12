# Research: terrain rendering code for Norwegian terrain on WebGPU / WASM — 2026-12-11

Owner: "Do some reasearch on github, finding useful terrain rendering code matching norwegian terrain using WebGPU/WEBASM".

Research only: no code changed, nothing cloned or run. READMEs, docs and blog posts were read on the web (WebSearch / WebFetch).
Star counts are what the GitHub page showed on 2026-12-11. GitHub pages often hide the last-commit date; "activity"
says what could be seen. A **licence marked "verify"** was not read from a LICENSE file.

## What we already have (baseline, so we don't research what exists)

- **Near ground**: geometry clipmap, 7 levels × 64 cells × 2 m (to 4 096 m). Heights come from a texture-array tile
  atlas (1 m WCS tiles along the route, 8 m coarse tiles from the 20.48 m bundle). Carve runs in compute (Burst job on WebGL 2).
  `TerrainClipmap.shader` / `TerrainGround.hlsl`: splats, snow line, tree line, sky visibility per vertex (8 directions
  × 3 radii), far forest canopy tone, rock streaks, URP shadows.
- **Generated detail**: `BundleDem.Detail`, 3 octaves of gradient noise (40/24/16 m), amplitude from slope, ridged on
  31–50° slopes.
- **Far terrain** (today's plan): `FarTerrain` + `Rally/TerrainFar` draw 164 m far tiles on a second clipmap (256/512/1024 m
  rings, to ~57 km). Height includes earth curvature + refraction; colour from height/slope/latitude/season. **No shadows.**
  Clear-air **exp² fog** (2.5e-5) is the only aerial perspective.
- **Sky**: `Sky.shader`, a per-pixel single-scattering sky (Rayleigh + Mie). Terrain and sky don't share an atmosphere
  model: the terrain uses URP fog colour and density from `SkyAndTime`.
- **Vegetation**: `Scatter.compute` → GPU cull → `RenderMeshIndirect` on WebGPU, Burst + `RenderMeshInstanced` on
  WebGL 2. Impostors exist; hemi-octahedral impostors were judged "not needed / not cheap" (phase-3 plan).
- **Budget**: `TerrainClipmap` already binds ~11 textures (9 arrays/tables in `TerrainGround.hlsl` + albedo + normal
  arrays), plus URP's shadow map, SSAO and others. **WebGPU caps sampled textures per shader stage at 16** (Unity docs
  name the terrain as the usual victim). Any new texture we add to the near terrain shader must be packed or replace one.

## 1. WebGPU terrain renderers (LOD)

| Name | URL | Licence | Activity | Stack | Useful for us | Effort |
|---|---|---|---|---|---|---|
| **snowflow_demo** (Noniv) | github.com/Noniv/snowflow_demo | MIT | 634★, 1 commit (code dump) | Babylon.js + hand-written WGSL, WebGPU only | One-mesh nested-ring clipmap, 8 rings, 333k tris, one draw call. Vertices hold only grid index + ring; placement and morph are in the VS (same idea as ours). Its value is the **snow material**: wrapped diffuse, blue back-scatter subsurface term, GGX sparkle, SH ambient with a snow bounce, triplanar on steep faces, layered macro + detail normals. That fits Norwegian snow fields under a low sun. | Port shader parts |
| **terrain_renderer / bevy_terrain** (Kurt Kühnert) | github.com/kurtkuehnert/terrain_renderer | MIT or Apache-2.0 (code); thesis CC BY 4.0 | 234★; screenshots 2022 | Rust, Bevy (wgpu) | Master's thesis: "UDLOD" GPU quadtree with VS morph, plus a **chunked clipmap** that pages multi-resolution data with trilinear filtering between levels and **degrades gracefully where data is missing**. This is the reference for filling our 4–20 km gap: today the far clipmap draws 164 m data on 256 m rings right behind the 4 km near edge. | Idea / read thesis; code reusable (permissive) but Rust |
| **Terra** (fintelia) | github.com/fintelia/terra → codeberg.org/fintelia/terra | Apache-2.0 | 574★, GitHub archived 2026-06, lives on Codeberg | Rust, wgpu (no wasm claim) | Sphere-mapped CDLOD; streams coarse real tiles, then adds **fractal detail in compute** ("incremental generation"). The same pattern as our `BundleDem.Detail`, done on the GPU. | Idea |
| **procedural-terrain** (jo56) | github.com/jo56/procedural-terrain | verify | small | Rust → WASM, WGSL compute | Chunk streaming with compute heightmaps in the browser. Procedural only. | Idea |
| **World42** (Babylon forum "Real Scale Planet") | forum.babylonjs.com/t/wip-real-scale-planet/56910 | verify | active 2025 | Babylon.js, WebGL2 → WebGPU | Moved from CPU CDLOD in workers to **GPU CBT** (concurrent binary trees) on WebGPU, with floating origin. Interesting, but our clipmap is already GPU-resident. | Idea |
| **tschie/terrain-cdlod, terrain-linear-quadtree-level-differences** | github.com/tschie | verify | old | JS/WebGL | Compact readable CDLOD and seam demos. | Idea |
| **Highvale** (three.js forum) | discourse.threejs.org/t/…/95701 | no repo seen | 2026 | three.js WebGPU | Coarse quadtree far view to 4 km, **masked in the VS where near chunks draw**, detail fade at the seam. We already do this (TerrainFar discards where near draws). Confirms the approach. | Idea |
| **GPU Gems 2 ch. 2** (Asirvatham & Hoppe) | developer.nvidia.com/gpugems/gpugems2/…chapter-2 | book code, no OSS licence | classic | HLSL | Origin of our clipmap. Its **transition-region blend** (morph heights and normals over the last ~10 % of each ring) is worth checking against our ring seams. | Idea |

**Unity-specific**: no open-source Unity WebGPU terrain clipmap was found. Unity's own WebGPU demos aren't terrain.
`xshazwar/mountains-beyond-mountains` (MIT, 21★) is a Unity terrain package: 20 km with 3 LODs, indirect instanced draw,
compute frustum culling. It doesn't document WebGPU or its LOD scheme, so it's an idea at most; we're already past it.

## 2. Large real-world terrain on the web

| Name | URL | Licence | Activity | Stack | Useful for us | Effort |
|---|---|---|---|---|---|---|
| **CesiumJS** | github.com/CesiumGS/cesium | Apache-2.0 (verify file) | very active | WebGL 2 | Quantized-mesh terrain. **Ground atmosphere**: from afar it lights the terrain; near the ground it becomes fog that blends the atmosphere colour into the horizon terrain (2015/2018/2022 blog posts). `GlobeFS.glsl` shows how a production engine ties terrain fog to the sky model. | Idea / port small GLSL (Apache OK) |
| **takram three-geospatial** (`@takram/three-atmosphere`) | github.com/takram-design-engineering/three-geospatial | MIT | 1.8k★, 3 356 commits, active | three.js, WebGPU/TSL done for atmosphere | **Bruneton precomputed scattering** with an aerial-perspective post effect over the depth buffer, for geospatial scenes. Has both WebGL and WebGPU LUT generators (`AtmosphereLUTTexturesWebGL.ts` / `…WebGPU.ts`). The best web reference for "distant mountains in real air". | Port shader (MIT) |
| **Giro3D** | gitlab.com/giro3d/giro3d | MIT | 6k commits, active since 2020 | TypeScript, three.js, WebGL | Successor of iTowns. DEM from WMTS / GeoTIFF, hillshading, high-res terrain. Useful only as a reference for reading GeoTIFF/WCS in the browser. | Idea |
| **iTowns** | github.com/iTowns/itowns | CeCILL-B + MIT dual | active | JS, three.js | WMS/WMTS elevation, same family as Giro3D. | Idea |
| **deck.gl TerrainLayer / loaders.gl terrain** | github.com/visgl/deck.gl, @loaders.gl/terrain | MIT; Martini/Delatin ISC | active | WebGL/WebGPU (luma.gl) | **Martini (RTIN) / Delatin** meshing of DEM tiles with an error bound. Only matters if we ever want CPU-side simplified meshes, e.g. collision or far meshes. The clipmap doesn't need it. | Idea / reuse (ISC) |
| **MapLibre GL JS** | github.com/maplibre/maplibre-gl-js | BSD-3-Clause (verify) | very active | WebGL 2 | raster-DEM terrain, **multidirectional hillshade**, sky + horizon fog blend. Their hillshade shader is a cheap stylised slope shading for far terrain. | Idea |
| **rreusser "Denali" + "Line-Sweep Terrain Lighting"** | rreusser.github.io/notebooks/…; source github.com/rreusser/notebooks | **no licence stated → idea only** | 2025–26 | hand-written WebGPU | A real-DEM viewer with single-scattering atmosphere. The line-sweep notebook computes **horizon-based sun shadows and sky AO on DEM tiles**, O(n) per sweep direction, seam-free by pre-warming each tile with horizons from coarser parent tiles. A coarse outer ring catches distant ridges when the **sun is low**. The author moved the work from WebGPU compute to a CPU worker pool because compute contended with the UI. | Idea (no licence) |
| **NervLand TerrainView7** | dev.to/the_lone_engineer/… | no repo / licence | 2024–25 | C++ → Emscripten, WebGPU, WGSL | Proland-derived planet terrain in WASM: compute-generated tiles in a texture-array atlas, Bruneton atmosphere in WGSL. Proof that our architecture plus a real atmosphere runs in a browser. | Idea |

**Norwegian / Kartverket-specific**:
- **jarped/wxs.threejs** (github.com/jarped/wxs.threejs, MIT, 39★, ~2016; Kartverket labs): three.js terrain straight from
  Kartverket WCS/WMS. Same data path as our WCS 1 m tiles; nothing newer to learn. Data terms: CC BY 4.0 / Geodata law.
- **bryik/aframe-terrain-model-component**: Bjørn Sandvik's Jotunheimen DEM (Kartverket data) in three.js/A-Frame, with
  the GDAL → binary heightmap recipe. Historical.
- No Kartverket quantized-mesh tileset, no Geonorge + Cesium project and no "norge 3D" WebGPU project found.
  `kartverket/kartverket.vectortiles` is vector tiles only. **Nobody has published a better Norwegian web terrain
  pipeline than our bundle**; the useful finds are techniques.

## 3. Shading techniques worth porting

### 3a. Atmospheric scattering / aerial perspective (highest value for "vast distant mountains")

| Name | URL | Licence | Activity | Stack | Notes |
|---|---|---|---|---|---|
| **sebh/UnrealEngineSkyAtmosphere** | github.com/sebh/UnrealEngineSkyAtmosphere | **MIT** | 878★ | **HLSL**, D3D11 | Hillaire 2020 reference code: transmittance LUT, multiple-scattering LUT, sky-view LUT, **aerial-perspective froxel volume** (`RenderSkyRayMarching.hlsl`). HLSL, so it drops into Unity shaders with little translation. |
| **jolifantobambla/webgpu-sky-atmosphere** | github.com/jolifantobambla/webgpu-sky-atmosphere | MIT | 38★, 125 commits | WebGPU / WGSL | Complete Hillaire in WebGPU: compute and raster paths, aerial-perspective volume, a depth-buffer hybrid (LUT far, ray-march near), injectable shadow function. Proves the LUT sizes run in a browser. |
| **SecondHalfGames/sebh-atmosphere-wgpu** | github.com/SecondHalfGames/sebh-atmosphere-wgpu | MIT | 13★, WIP | wgpu / WGSL | Direct WGSL port of sebh's shaders (Y-up). |
| **Bruneton precomputed_atmospheric_scattering** | ebruneton.github.io/precomputed_atmospheric_scattering | BSD-3 | stable | GLSL/C++ | Heavier precompute (4D LUT); Hillaire is cheaper and dynamic, a better fit. |
| **takram three-atmosphere** | see §2 | MIT | active | three.js TSL | Bruneton on the web with aerial perspective on depth. |

Why it matches Norway: from Venabygdsfjellet, Rondane stands 22–37 km away under a sun that is low much of the year.
Real air turns distant ridges blue-grey and lifts their black level, and colours them warm at a low sun. A low sun
behind the viewer gives strong in-scatter. Exp² fog with one colour gives none of this: today a 34 km peak is 51 %
fog colour regardless of sun direction.

### 3b. Terrain shadowing (horizon maps): the far terrain has no shadows

- **Horizon mapping** (Max 1988; tutorial dasilvagf.github.io/posts/2020/08/fun-with-horizon-maps): store the
  horizon elevation angle in N azimuths per texel. Sun visible ⇔ sun elevation > horizon angle in the sun's azimuth.
- **Fourier-compressed horizon maps** (HPG 2025, DLR, implemented in CosmoScout VR, MIT): many azimuths compressed into a few
  coefficients. That is overkill for us; 8–16 azimuths at 164 m are ~100–200 kB per far tile.
- **Line-sweep** (rreusser, above): an O(n) way to compute them, seam-free with parent-tile pre-warm. **Idea only, no licence.**
- **Snyder & Nowrouzezahrai 2008**: soft shadows from horizon wedges in SH. Idea.

Why it matches Norway: at 61–70° N the winter sun stays under ~6–20°. Valleys and fjords 30 km away lie in mountain
shadow for most of the day. Without shadows, far terrain is lit like noon, and a big part of the "Norwegian" read is lost.
We already compute sky visibility per vertex (3 radii × 8 directions); a horizon map is its sun-direction twin.

### 3c. Procedural detail on top of a DEM

| Name | URL | Licence | Notes |
|---|---|---|---|
| **runevision "Fast and Gorgeous Erosion Filter"** (Rune Skovbo Johansen, 2026) | blog.runevision.com/2026/03/, Shadertoy wXcfWn | **MPL-2.0** (file-level copyleft: we may use it in a closed game, but the file we copy and modify stays MPL and its source must be offered; keep it in its own `.hlsl`/`.cs` file with the notice) | A filter, not a simulation: slope-aligned gully stripes per cell, several octaves, each octave following the slope the previous ones changed, faded on peaks and valleys. "Can be applied on top of any height function": it needs the height and its gradient, which `BundleDem.Detail` already computes (central difference over ±16 m). Evaluated per point, so it suits GPU work and chunked generation, and keeps our "tile edges identical" rule. |
| **lpmitchell/AdvancedTerrainErosion** | github.com/lpmitchell/AdvancedTerrainErosion | MPL-2.0 | Burst-compatible C# port, one file, UPM package. The API generates from coordinates plus built-in noise, so we'd need to feed it our DEM gradient (read the source). Fits `BundleDem` (Burst). |
| **Jens-Maier/erosionFilter** | github.com/Jens-Maier/erosionFilter | verify | Unity Shader Graph version (for the far shader's normals). |
| Clay John / Fewes erosion noise Shadertoys | shadertoy.com/view/MtGcWh, 7ljcRW | **runevision's gist port says CC BY-NC-SA 3.0 → unusable** | Use the MPL version only. |
| Grenier et al. 2024 "Real-time terrain enhancement with controlled procedural patterns" | diglib.eg.org/handle/10.1111/cgf14992 | paper | Idea: cascaded erosion patterns on a low-res DEM in real time. |

Why it matches Norway: fjord walls and valley sides at 20 m (bundle) and 164 m (far) are smooth slopes. The real ones are cut by
gullies, avalanche tracks and scree cones. Today's ridged noise reads as bumps; slope-following gullies read as erosion.

### 3d. Snow by slope / height / aspect; rock and scree from slope; triplanar

- **snowflow_demo** (MIT, above): the snow BRDF and triplanar normals.
- **Terrain3D** (TokisanGames/Terrain3D, MIT, 5.2k★, Godot C++): its `shader_design.md` documents height-based blending
  between 32 layers with **texture detiling** (random rotation and offset per cell). Detiling is a cheap fix for repeated rock
  and heath far away. Port the idea or the shader (MIT).
- **unitycoder/TerrainHeightBlend-Shader**: Unity height blend (licence: verify). We probably already do the equivalent.
- **Aspect**: no repo found that does aspect-based snow. It is simple to add ourselves: snow line lowered by ~100–300 m on
  north-facing slopes (dot(normal, north) and the sun's yearly path), lingering snow in hollows (sky-visibility term low
  plus height). Plain rule, no code to borrow.
- **Scree**: rock above ~35–40°; scree (grey, rough, lighter) at the slope's foot where slope falls to 25–35° below a
  steep cell. Needs the slope uphill, not only the local slope: one extra height fetch along the gradient.

### 3e. Normal maps from DEM; far impostors

- Normals: we already take far normals from the 164 m heightmap. **Sobel / 3×3** gives smoother normals than a 2-tap
  difference. Combining the erosion filter's analytic gradient (3c) with the DEM normal gives detail with no texture.
- Horizon / far impostors: Highvale and our TerrainFar already do the "far ring masked by near" trick. A **skyline
  panorama** impostor (cube of the far terrain rendered once per km of driving) is not needed while the far clipmap
  costs < 0.1 ms CPU.

## 4. Vegetation at scale in the browser

| Name | URL | Licence | Activity | Stack | Useful for us | Effort |
|---|---|---|---|---|---|---|
| **nanite-webgpu** (Scthe) | github.com/Scthe/nanite-webgpu | MIT | 1.1k★ | WebGPU / WGSL | Per-instance frustum and **occlusion culling against a Hi-Z pyramid of last frame's depth**. Billboard impostors from 12 views around the up axis, dither-blended, with diffuse + normal so they light at runtime. Notes on WebGPU limits: no early-z, 128 MB storage buffer default, no 64-bit atomics. **Hi-Z occlusion fits fjord valleys**: a hillside hides most of the forest behind it, and we cull by frustum only. | Port shader (culling compute) |
| **agargaro/octahedral-impostor** | github.com/agargaro/octahedral-impostor | MIT | 73★, "wip" | three.js | Octahedral impostor forest (three.js forum "A forest of octahedral impostors"). | Idea |
| **Godot Octahedral Impostors** (SIsilicon / wojtekpil) | github.com/SIsilicon/Godot-Octahedral-Impostors | MIT (per Godot asset library; verify) | 2020 | Godot shader | Readable bake and runtime for octahedral impostors, if we revisit them. | Port shader |
| Cinevva "terrain-aware occlusion culling" | app.cinevva.com/blog/2026-05-19-terrain-occlusion-culling | blog | 2026 | WebGPU | Occludes vegetation by the **heightfield itself** (march the terrain between camera and instance). Cheaper than Hi-Z and needs no depth pyramid. We already have the coarse heights in the scatter compute. | Idea |
| Chrome "large scene rendering" guide | developer.chrome.com/docs/…/large-scene-rendering | doc | 2026 | WebGPU | Compute + indirect pays only when visibility changes a lot per frame; for static instances, WebGPU isn't faster. | Advice |
| Proland forest (Bruneton & Neyret 2012) | proland.inrialpes.fr | **conflicting: GPLv3/commercial vs BSD-3 mirror → treat as unusable** | research | C++/GL | The paper's forest lighting model (view-dependent opacity and self-shadowing of canopy "z-fields") is the best idea source for far conifer canopy. | Idea only |

## 5. Unity 6 WebGPU specifics (docs.unity.com WebGPU limitations, 6.3–6.6)

- **16 sampled textures per shader stage**: Unity names terrain as the common victim. Our TerrainClipmap is close (see
  baseline). New inputs (horizon map, AP LUT) must be packed into existing arrays or bound in a different stage
  (vertex vs fragment count separately).
- **Compute**: `RWStructuredBuffer` only (no `RWBuffer`). Barriers only in uniform control flow (compile error otherwise).
  No async compute, no wave intrinsics, no int64, no native 16-bit.
- **Storage textures**: `RHalf` and `RGBA8` **cannot be read-write storage**; `RFloat` can. Write-only storage is broadly
  supported. AP/sky-view LUTs written by compute must be RGBA16F/RGBA32F write-only, or rendered with a blit (also the
  WebGL 2 path).
- **No synchronous readback**: use `AsyncGPUReadback` (we already do).
- No cubemap arrays, no dynamic resolution. **Compatibility mode** on older devices lowers limits further.
- **Indirect draws**: a 2025 forum report has `RenderPrimitivesIndexedIndirect` fed by compute producing **zero draws** on
  WebGPU (unresolved). Our `RenderMeshIndirect` works, so keep that API and test after Unity upgrades.
- **GPU Resident Drawer** needs Forward+ and compute. No source confirms it on WebGPU, so don't count on it for scattered props.
- Unity Terrain + detail meshes failed to render on WebGPU (issue tracker, 6000.0/6000.1). That is one more reason we're right
  to use our own clipmap instead of `UnityEngine.Terrain`.

## Unusable for copying (licence)

- rreusser notebooks (no licence stated): ideas only.
- Clay John / Fewes erosion Shadertoys as ported in runevision's gist: CC BY-NC-SA 3.0 (non-commercial).
- Proland: licence statements conflict (GPLv3/commercial vs BSD-3 mirror). Treat as GPL.
- NervLand TerrainView7, Highvale: no public code.
- GPU Gems 2 sample code: book code, no OSS licence. Idea only (the paper is the reference anyway).
- Anything marked "verify" above: read the LICENSE file before copying a line.

## Top 5 recommendations (ranked)

### 1. Hillaire aerial perspective for the far and near terrain: sebh/UnrealEngineSkyAtmosphere (MIT, HLSL)
- **What**: port the transmittance LUT, multiple-scattering LUT, sky-view LUT and the **aerial-perspective volume**
  (32×32×32 froxels) from `RenderSkyRayMarching.hlsl`. jolifantobambla/webgpu-sky-atmosphere (MIT) is the WebGPU
  sanity check for sizes and passes.
- **Where**: a new `Core`/`Presentation` pass owned by `SkyAndTime` (it already writes sun, fog and sky globals). `Sky.shader`
  samples the sky-view LUT instead of ray-marching per pixel. `Rally/TerrainFar` replaces exp² clear-air fog with
  `L = L_surface · T + inscatter` from the AP volume. `TerrainClipmap`, Road and Tree do the same beyond ~1 km, or at least
  the far terrain and the sky first. Weather fog stays as a multiplier on top (`FarView.FogDensity`).
- **WebGPU/WebGL 2**: the LUTs are small and can be made by fragment blits (no compute needed), so one path serves both.
  Recompute only when the sun or weather changes (sky-view: per frame at 192×108, ~0.1 ms class).
  Mind the 16-texture limit: the AP volume is one 3D texture; in TerrainClipmap it may need to replace the URP fog path.
- **Why Norway**: a 20–60 km skyline under a low sun. It is also the only physically tied way to make Rondane blue, warm at
  sunset, and bright with a low sun behind the camera.
- **Effort**: port a shader (medium, ~1–2 days + tuning). Copying is allowed (MIT; keep the notice).

### 2. Horizon-map shadows on the far terrain (idea from rreusser line-sweep / horizon mapping; our own code)
- **What**: per far tile, 8 (or 16) horizon elevation angles per 164 m texel, in RGBA8 × 2. Bake in
  `bake/bake_terrain.py --far` (Python/numpy; the tile plus a 1-tile apron from neighbours, so the sweep is seam-free like
  rreusser's parent pre-warm). An alternative: compute at decode time in `FarTerrain` (Burst) into a second toroidal texture.
- **Where**: `Rally/TerrainFar`: sun term × smoothstep(sunElev − horizon(azimuth)), interpolating the two nearest azimuths.
  Optionally the near clipmap's far rings (> 1 km, beyond URP shadow distance) sample the same map. The sky-visibility
  term we compute per vertex can then also come from it (fewer fetches).
- **Why Norway**: winter sun at 5–20° makes long mountain shadows across fjords and valleys. This is the most "Norwegian"
  light cue the far terrain lacks today.
- **Effort**: idea only, written by us (rreusser has no licence). ~1 day bake + shader. Data ~+2× far tile size
  (compressible), or zero download if computed at decode.

### 3. Erosion filter detail on the bundle DEM: runevision filter / lpmitchell AdvancedTerrainErosion (MPL-2.0)
- **What**: replace or augment the ridged octave in `BundleDem.Detail` with the erosion filter, driven by the 20.48 m
  surface's height and its gradient (we already compute it), faded by the same slope mask (0 below 3°, full from 35°).
  The same function, evaluated in `TerrainFar.shader` only for normals (no geometry), gives the far walls gully shading.
- **Where**: `Geo/Dem/BundleDem.cs` (Burst) for geometry, so the car, `RoadGround` and colliders see the same ground.
  Bump `TrackBake.Generator`. Normal-only in `TerrainFar`. Keep the ported code in its own file with the MPL notice.
- **Why Norway**: steep fjord walls and valley sides at 20 m look like smooth blankets. Gullies, avalanche tracks and
  ridged spurs are what read as "Norwegian mountain".
- **Effort**: reuse code (Burst C# exists), but its API generates from noise, so adapt it to take our gradient.
  **Licence: MPL-2.0 is usable** (file-level copyleft, compatible with a closed game) but must stay a separate MPL file.
  Check `THIRD_PARTY_NOTICES.md` in the repo first. Road grading interacts with it: test with check-road-surface-norms.

### 4. Snow material and aspect-aware snow: snowflow_demo (MIT, WGSL)
- **What**: port the snow BRDF (wrapped diffuse, blue back-scatter, GGX sparkle with view-dependent facets, SH ambient with
  snow bounce) and triplanar snow normals on steep faces into `SnowSeason.hlsl` (shared by TerrainClipmap and TerrainFar).
  Add our own **aspect rule**: snow line lower on north faces, lingering snow where sky visibility is low (hollows, north
  cirques) into June/July. Use **Terrain3D-style detiling** (MIT idea) for rock and heath at distance.
- **Where**: `World/Shaders/SnowSeason.hlsl`, `TerrainGround.hlsl` snow line (`LandcoverSplat.SnowLine`), `TerrainFar.shader`.
- **Why Norway**: half the year is snow, and the low sun makes snow's back-scatter and sparkle the dominant look. Summer
  snow patches on north faces are a defining sight on Sognefjellet, Valdresflya and Rondane.
- **Effort**: port shader (small to medium). No new textures (analytic), so it is safe for the 16-texture limit.

### 5. Hi-Z or heightfield occlusion culling for trees: nanite-webgpu (MIT) culling + the Cinevva terrain-occlusion idea
- **What**: in `Scatter.compute`'s cull step, drop instances hidden behind terrain. Option A: march the coarse heightmap
  from the camera to the instance (a few fetches; no new pass; Cinevva idea). Option B: a Hi-Z pyramid of last frame's
  depth, as in nanite-webgpu's culling shader (MIT, WGSL → HLSL).
- **Where**: `World/Scatter.compute` (WebGPU path only, gated by `GpuCaps.Compute`). WebGL 2 keeps CPU frustum culling.
- **Why Norway**: in valleys and along fjords most of the forest within the tree draw distance is behind a ridge or the
  opposite valley wall is half hidden. That could free budget for the denser spruce/birch wall without a QUALITY step.
- **Effort**: option A is idea-only and small. Option B is porting a shader plus a depth-pyramid pass (medium). Measure
  first with `optimize-web-frame-time` (`&bench&probe`). Worth doing only if trees are a measured GPU cost.

**Honourable mention**: **Kühnert's chunked clipmap** (thesis, MIT/Apache). It's the design reference if we add a
mid-resolution level, e.g. 41 m from the bundle cells, between the near clipmap's 4 km edge and the far terrain. Today
164 m data on 256 m rings starts right at 4 km and makes the 4–15 km band blobby. It's an architectural idea, not code to copy.

## Sources

- Unity WebGPU limitations: https://docs.unity.com/en-us/engine/current/manual/platform-specific/webgl/develop/graphics/web-gpu/limitations
- Unity 6.3 WebGPU limitations (16 textures, terrain): https://docs.unity3d.com/6000.3/Documentation/Manual/WebGPU-limitations.html
- Indirect draw zero draws report: https://discussions.unity.com/t/webgpu-render-primitives-not-working/1703361
- Terrain + detail mesh WebGPU issue: https://issuetracker.unity3d.com/issues/webgl-player-fails-to-render-scene-when-terrain-with-detail-mesh-is-added-and-webgpu-graphics-api-is-used
- GPU Resident Drawer requirements: https://docs.unity3d.com/6000.3/Documentation/Manual/urp/gpu-resident-drawer.html
- snowflow_demo: https://github.com/Noniv/snowflow_demo
- terrain_renderer: https://github.com/kurtkuehnert/terrain_renderer
- Terra: https://github.com/fintelia/terra
- jo56/procedural-terrain: https://awesome.ecosyste.ms/projects/github.com%2Fjo56%2Fprocedural-terrain
- World42 / Real Scale Planet: https://forum.babylonjs.com/t/wip-real-scale-planet/56910
- tschie CDLOD: https://github.com/tschie/terrain-cdlod
- Highvale: https://discourse.threejs.org/t/highvale-a-voxel-survival-game-on-three-js-webgpu-playable-in-the-browser/95701
- GPU Gems 2 ch. 2: https://developer.nvidia.com/gpugems/gpugems2/part-i-geometric-complexity/chapter-2-terrain-rendering-using-gpu-based-geometry
- mountains-beyond-mountains: https://github.com/xshazwar/mountains-beyond-mountains
- Cesium fog / ground atmosphere: https://cesium.com/blog/2015/11/12/fog/, https://cesium.com/blog/2022/05/26/improved-atmosphere-in-cesiumjs/
- three-geospatial: https://github.com/takram-design-engineering/three-geospatial
- Giro3D: https://gitlab.com/giro3d/giro3d ; iTowns: https://github.com/iTowns/itowns
- deck.gl TerrainLayer: https://deck.gl/docs/api-reference/geo-layers/terrain-layer ; Martini: https://npmjs.com/package/@mapbox/martini
- MapLibre terrain / hillshade: https://maplibre.org/maplibre-gl-js/docs/examples/3d-terrain/
- rreusser Denali: https://rreusser.github.io/notebooks/denali/ ; line-sweep: https://rreusser.github.io/notebooks/line-sweep-terrain-lighting/
- TerrainView7: https://dev.to/the_lone_engineer/terrainview7-full-scale-planet-rendering-in-webgpu-emscripten-now-with-precomputed-atmospheric-18ik
- wxs.threejs: https://github.com/jarped/wxs.threejs ; aframe-terrain-model-component: https://github.com/bryik/aframe-terrain-model-component
- sebh atmosphere: https://github.com/sebh/UnrealEngineSkyAtmosphere ; WebGPU port: https://github.com/jolifantobambla/webgpu-sky-atmosphere ; wgpu port: https://github.com/SecondHalfGames/sebh-atmosphere-wgpu
- Bruneton: https://ebruneton.github.io/precomputed_atmospheric_scattering
- Horizon maps: https://dasilvagf.github.io/posts/2020/08/fun-with-horizon-maps ; Fourier horizon maps: https://diglib.eg.org/items/5c49e826-6f07-448c-be0e-b98c36f46202/full
- Erosion filter: https://blog.runevision.com/2026/03/ ; Burst port: https://github.com/lpmitchell/AdvancedTerrainErosion ; gist: https://gist.github.com/runevision/c867c458f06284ad4c0f8aa3b974bc59
- Grenier et al. 2024: https://diglib.eg.org/handle/10.1111/cgf14992
- Terrain3D: https://github.com/TokisanGames/Terrain3D
- nanite-webgpu: https://github.com/Scthe/nanite-webgpu
- octahedral impostors: https://github.com/agargaro/octahedral-impostor ; https://github.com/SIsilicon/Godot-Octahedral-Impostors
- Terrain occlusion culling: https://app.cinevva.com/blog/2026-05-19-terrain-occlusion-culling
- Proland licence: https://proland.inrialpes.fr/download.html
