# Memory research: techniques vs Grand Tour Norway — 2026-12-17

This is analysis only: no code was changed and nothing was measured for this note. The baseline comes from
`plan_20261216_phone_memory.md` (rounds 4–7) and `memory_impact_20261217.md`.

**Baseline.** The wasm heap is 1.15–1.3 GB in NEAR and about 1.9 GB in FULL; the target is ≤ 0.9 GB. Mono uses
400–460 MB but holds about 700 MB reserved after the start-up burst (t 20–32 s). Native memory is about 540 MB:
PhysX, house collider meshes, textures and so on. The road graph is 190–215 MB. Roughly
**wasm ≈ mono reserved + native reserved + ~120 MB**.
Current player settings (`ProjectSettings.asset`):
- `webGLInitialMemorySize: 256`
- `webGLMemoryGrowthMode: 2` (geometric), with step 0.2 and cap 96 MB
- `webGLMaximumMemorySize: 4096`
- `webWasm2023: 1`

## 1. Summary of findings

**A. The WebAssembly heap and Unity WebGL**
- **A wasm `Memory` can grow but cannot shrink.** The spec has `memory.grow` and no shrink, so the heap is a
  high-water mark. Any peak, whether managed or native, is paid for the rest of the session. Sources:
  [WebAssembly spec – memory.grow](https://webassembly.github.io/spec/core/exec/instructions.html#xref-syntax-instructions-syntax-instr-memory-mathsf-memory-grow),
  [Unity manual – WebGL memory](https://docs.unity3d.com/6000.0/Documentation/Manual/webgl-memory.html).
- **Unity's growth modes are None, Linear and Geometric.** Geometric is the recommended default. The initial size
  defaults to 32 MB. The manual warns that a resize can fail when no contiguous block is free, and advises keeping
  the heap small.
  [initialMemorySize](https://docs.unity3d.com/ScriptReference/PlayerSettings.WebGL-initialMemorySize.html),
  [memoryGrowthMode](https://docs.unity3d.com/ScriptReference/PlayerSettings.WebGL-memoryGrowthMode.html),
  [geometric cap](https://docs.unity3d.com/ScriptReference/PlayerSettings.WebGL-memoryGeometricGrowthCap.html).
- **Each growth step briefly needs old + new buffer.** Growing copies or remaps the buffer, which is why a large
  step near the top is risky on iOS. With our cap of 96 MB, overshoot is at most about 96 MB above need.
- **Managed heap on WebGL.** Unity uses Boehm GC, which is non-moving and does not compact. Incremental GC is not
  supported on WebGL. The collector can only run when no managed code is on the stack, which in practice means
  between frames. Freed Boehm blocks stay reserved and are reused for later allocations, but they are never
  returned to the wasm heap. Fragmentation from large arrays (LOH-like objects) keeps reserved > used.
  Sources: [Unity manual – managed memory / GC](https://docs.unity3d.com/6000.0/Documentation/Manual/performance-garbage-collector.html),
  [incremental GC (not on WebGL)](https://docs.unity3d.com/6000.0/Documentation/Manual/performance-incremental-garbage-collection.html).
  **Consequence for us:** the ~700 MB reserved during t 20–32 s is permanent. Only allocating less *at the same
  time* lowers it. Freeing sooner within a frame does not help, because collection waits for the frame boundary.
  `List<T>.TrimExcess` helps live data, not the reservation (Unity manual above).
- **Native allocations (meshes, PhysX, textures) live in the same heap.** The CPU copy of a mesh is inside the
  wasm heap. The GPU copy is not: it lives in the browser's GPU process, but on iOS that still counts toward the
  same jetsam budget.

**B. iOS Safari limits**
- **The kill limit is pressure-based, not a fixed number.** A WebKit developer confirmed a tab reload was a jetsam
  kill. Developers report about 1–1.5 GB in practice on 4–6 GB iPhones. WebKit's compiled wasm code also counts,
  and Safari keeps it across reloads.
  [WebKit bug 300782](https://bugs.webkit.org/show_bug.cgi?id=300782),
  [WebKit bug 291677](https://bugs.webkit.org/show_bug.cgi?id=291677),
  [Apple forum – browser memory limit on iOS](https://developer.apple.com/forums/thread/741624),
  [Unity forum – iOS WebGL crash](https://discussions.unity.com/t/webgl-memory-increment-issue-and-crash-on-ios/894771).
- **Canvas resolution.** The backbuffer and render targets scale with dpr². At 1.5 dpr instead of 3, render
  targets shrink 4×, which is already done.
- **WebGPU vs WebGL2.** Neither has an explicit memory advantage. WebGPU lets the engine free buffers
  deterministically, while WebGL2 keeps shadow copies in some drivers. The total is dominated by our wasm heap
  either way.

**C. Streaming and LOD**
- **World partition, HLOD and impostors.** Load only the cells within a radius. Far cells become merged proxy
  meshes or impostors. Data, not just drawing, is unloaded by distance.
  [UE World Partition](https://dev.epicgames.com/documentation/en-us/unreal-engine/world-partition-in-unreal-engine),
  [HLOD](https://dev.epicgames.com/documentation/en-us/unreal-engine/hierarchical-level-of-detail-in-unreal-engine).
- **Quadtree / ring streaming with a fixed budget.** Cesium uses a `maximumScreenSpaceError` together with a
  `cacheBytes` / `maximumCacheOverflowBytes` cap, and evicts least-recently-used tiles. Mapbox GL keeps a bounded
  tile cache and evicts tiles outside the view.
  [Cesium3DTileset cacheBytes](https://cesium.com/learn/cesiumjs/ref-doc/Cesium3DTileset.html),
  [Mapbox GL maxTileCacheSize](https://docs.mapbox.com/mapbox-gl-js/api/map/).
  **The lesson is a hard byte budget plus LRU, not a radius.**

**D. Data layout**
- **Struct-of-arrays and blittable `NativeArray`s instead of managed object graphs.** This removes per-object
  headers (12–16 B + pointer per object under Boehm), the GC scan cost and fragmentation. `NativeArray` memory is
  native, freed deterministically with `Dispose`, and not subject to Boehm reservation.
  [Unity NativeArray](https://docs.unity3d.com/ScriptReference/Unity.Collections.NativeArray_1.html).
  Full ECS/DOTS is not needed; the layout is what matters.
- **Zero-copy formats (FlatBuffers) and parsing into flat arrays.** Instead of `Dictionary<string,object>` JSON
  trees, read fields in place from the downloaded `byte[]`.
  [FlatBuffers](https://flatbuffers.dev/).
- **Quantised vertices.** Use 16-bit positions relative to a chunk origin, octahedral normals and half UVs,
  through `VertexAttributeFormat.SNorm16/Float16` in `Mesh.SetVertexBufferParams`. This takes 32–48 B down to
  12–20 B per vertex. [Unity VertexAttributeDescriptor](https://docs.unity3d.com/ScriptReference/Rendering.VertexAttributeDescriptor.html),
  [octahedral normals (Cigolle et al. 2014)](https://jcgt.org/published/0003/02/01/).
- **16-bit index buffers.** These halve index memory for meshes with fewer than 65 k vertices. We have 21 places
  that use `UInt32`.

**E. Instancing and procedural geometry**
- **GPU instancing / `Graphics.RenderMeshInstanced` / indirect draws.** One mesh plus per-instance matrices replaces
  unique copies. [RenderMeshInstanced](https://docs.unity3d.com/ScriptReference/Graphics.RenderMeshInstanced.html).
- **Geometry built in the shader.** Roads can be drawn as a spline sampled in the vertex shader, and signs as
  instanced quads with an atlas index. This is used in terrain and road tools such as Horizon's road tech and
  Cesium's polylines. It costs us collision and grading parity, because the car's ground must still match.

**F. GPU-only meshes and colliders**
- **`Mesh.UploadMeshData(true)`** frees the CPU copy after upload. It is already used in 18 places, and ribbon CPU
  copies have been released. [UploadMeshData](https://docs.unity3d.com/ScriptReference/Mesh.UploadMeshData.html).
- **`Mesh.AllocateWritableMeshData` / `MeshData`** writes vertices straight into native buffers, with no managed
  `List<Vector3>` / `Vector3[]` staging, so the build creates no Boehm garbage.
  [Mesh.MeshData](https://docs.unity3d.com/ScriptReference/Mesh.MeshData.html).
- **Primitive colliders.** Box or convex colliders for houses, and a heightfield or ground query for terrain,
  instead of readable MeshColliders. A MeshCollider keeps a readable mesh plus the PhysX BVH, roughly 1.5–2× the
  vertex data. [Unity – collider types](https://docs.unity3d.com/6000.0/Documentation/Manual/collider-types-introduction.html).

**G. Allocation strategy**
- **Pools and `ArrayPool<T>.Shared` for build scratch, pre-sizing, and avoiding large one-off arrays** (≥ 85 kB
  LOH-like objects that fragment Boehm). Reuse one scratch buffer per builder rather than allocating per tile.
  [ArrayPool](https://learn.microsoft.com/dotnet/api/system.buffers.arraypool-1),
  [Unity – reduce GC allocations](https://docs.unity3d.com/6000.0/Documentation/Manual/performance-reduce-garbage-collection.html).
- **Spread the build over frames, with a per-frame byte budget.** On WebGL the GC only runs at frame boundaries,
  so N builds in one frame or one burst cost N× scratch. Each build needs a frame boundary after it so its garbage
  can be collected before the next. "One network at a time" did not help in round 7. That suggests the scratch is
  not the dominant cost; the peak is probably live results of many tiles at once plus parse trees.

**H. Textures**
- **Compressed formats.** ASTC is available on iOS through WebGL `WEBGL_compressed_texture_astc` and on WebGPU via
  `texture-compression-astc`. ETC2 is native in WebGL2. Basis/KTX2 transcodes to whatever the device supports.
  This gives 4–8× less GPU memory than RGBA32. Unity WebGL can build ASTC (iOS) and DXT (desktop) variants.
  [Unity – WebGL texture compression](https://docs.unity3d.com/6000.0/Documentation/Manual/webgl-texture-compression.html),
  [KTX2/Basis](https://github.com/KhronosGroup/KTX-Software).
- **Mip streaming.** This keeps only the needed mips. It is limited on WebGL, and most of our textures are small
  procedural ones.

**I. Decode on demand**
- **Keep tile data compressed or flat, decode it to build meshes, then drop the decoded form.** This is how Mapbox
  works: vector tiles are protobufs parsed into buckets on workers, and the raw data is dropped.
  [Mapbox vector tile spec](https://github.com/mapbox/vector-tile-spec).
  On single-thread WebGL it only lowers the peak if fewer tiles are decoded *concurrently* (see lessons.md round 7).

## 2. Applicability table

Savings are rough phone (NEAR) estimates. "H" means wasm heap, "G" means GPU / jetsam only.

| Technique | Applies | Where in our code | Est. saving (basis) | Effort | Risk |
|---|---|---|---|---|---|
| Find and cut the t 20–32 s allocation burst (cap concurrent tile/region work per frame, byte budget) | yes | TileScheduler, RoadRegions, RoadNetwork build, BundleSource parse | 150–300 H (mono reserved 700 vs used 400–460: the gap is the burst) | M | M: slower first-time visual fill |
| Road graph to struct-of-arrays / NativeArray (Seg, patches, nodeWays) | yes | RoadNetwork, RoadGraph, junction patches | 60–120 H (graph 190–215 MB; object headers, refs, `List` slack; round 4 estimated 20–30 for the Seg/patch cut alone) | L | M–H: wide refactor, grading parity |
| Bundle parse to flat arrays / binary, no JSON dict trees | yes | Geo/Json, BundleSource | 20–60 H, mainly peak (bundle 23–61 MB live; the parse tree is transient) | M | M |
| `MeshData` API for ribbon/house/sign builds (no managed staging lists) | yes | RibbonMesh, Buildings, SceneryMesh, SignLayer | 30–80 H peak (road-mesh scratch 54 MB in census) | M | L |
| `ArrayPool` / reused scratch per builder | yes | same builders, HeightGrid samples | 20–50 H peak | S–M | L |
| Primitive colliders for houses (box/convex) instead of readable MeshColliders | yes | Buildings (1.5 M verts readable before the near-only change) | 30–80 H | M | M: car fit at odd footprints |
| Quantised vertex formats (half/SNorm16 positions, oct normals) | partly | RibbonMesh, Buildings, Clipmap | 10–40 G; H only where meshes stay readable (colliders need float) | M | M: precision on long chunks |
| 16-bit index buffers where < 65 k vertices | yes | 21 `IndexFormat.UInt32` sites | 2–10 G/H | S | L |
| GPU instancing for repeated props (poles, posts, signs, trees) | partly | SignLayer, Flagpoles, scenery | 5–20 G | M | L |
| Roads drawn from splines in a vertex shader | no (for now) | RibbonMesh | would save G, but colliders and grading need CPU geometry anyway | L | H |
| Hard byte budget + LRU for tiles/networks (Cesium style) | yes | TileScheduler, RoadRegions caches | bounds FULL (1.9 GB) and long drives; 0 at start | M | L–M |
| HLOD / impostors for far houses and towns | partly | FarTerrain, Buildings | 5–20; far terrain is already a 164 m texture | M | L |
| Texture compression ASTC/ETC2 (or KTX2) | partly | imported car/tree textures, sign atlases; procedural textures are RGBA | 10–40 G (sign atlas pages 21 MB each before round 4) | S–M | L; procedural `Texture2D` can be compressed at runtime with `Compress()` (DXT only, not ASTC) |
| ECS/DOTS conversion | no | — | layout gains are available without it | L | H |
| Lower `webGLInitialMemorySize` / growth settings | partly | ProjectSettings | 0–96 H (overshoot only) | S | L |
| Lower `webGLMaximumMemorySize` (e.g. 2048) | partly | ProjectSettings | 0 resident; smaller virtual reservation; fails cleanly sooner | S | L–M |
| Canvas dpr cap | done | index.html (iOS 1.5) | already taken | — | — |

## 3. Recommended order

1. **Measure the burst, then flatten it.** The 700 MB mono reservation equals the peak and cannot be given back.
   Log `mono used/reserved` and native every 0.5–1 s for t 0–40 s and tag it with what is building (FrameProbe /
   memlog). Then put a per-frame **allocation budget** on tile parse + region network + mesh builds, with a frame
   boundary between heavy jobs so the GC can run. Each heavy job's result should be compacted (`TrimExcess`, arrays)
   before the next starts. Note that "one network at a time" alone did not help. Expect a 150–300 MB cut of the
   heap. **This is the item most likely to reach 0.9 GB.**
2. **Make no managed staging in mesh builds.** Move RibbonMesh, Buildings and SceneryMesh to `Mesh.MeshData`, or
   to one pooled scratch per builder through `ArrayPool`. This lowers the burst, and the native buffers are freed
   deterministically.
3. **Parse the bundle into flat arrays.** Use binary or a streaming reader with no `Dictionary` trees, and free the
   raw `byte[]` after the build. This lowers both peak and live.
4. **Move the road graph to struct-of-arrays** (Seg, patches, nodeWays as parallel arrays or NativeArrays). It is
   the largest live block at 190–215 MB, and could save 60–120 MB.
5. **Use box or convex colliders for houses** (the footprint is already known through FootprintPush), and drop the
   readable house meshes. Native memory goes down with no Boehm involvement.
6. **Set hard byte budgets with LRU eviction** for tiles, region networks and meshes, so FULL and long drives stay
   bounded and the heap is not pushed up later.
7. **Quick, cheap wins:** 16-bit indices where possible; ASTC for imported textures on iOS; instancing for poles
   and posts.
8. **Unity settings (S, low risk):**
   - `webGLMemoryGeometricGrowthCap` 96 → 32–48 MB. This trims the overshoot of the final step, saving up to about
     50–60 MB at the measured size.
   - Optionally, `webGLMaximumMemorySize` 4096 → 2048 for iOS. It fails clearly instead of being jetsammed later,
     and lowers the virtual reservation, but it does **not** lower resident memory.
   - `webGLInitialMemorySize` 256 can stay. Pages that are never touched are not resident, and a larger initial
     heap avoids early copy-grow peaks. **Do not raise it** to "pre-reserve", because on iOS that becomes resident
     when touched.

## 4. Myths and non-applicable items

- **"Calling `GC.Collect()` shrinks the heap."** It does not. On WebGL neither Boehm nor wasm memory is returned.
  A collect only makes room for reuse. A forced collect between heavy jobs *can* lower the next peak, but at a
  frame boundary only.
- **"Incremental GC will fix the spikes."** It is not supported on WebGL.
- **"Freeing data right after use inside the same frame lowers the peak."** It does not, because collection waits
  for the frame end. Stagger the work over frames instead.
- **"Gating decode/prune lowers the peak."** It does not on single-thread WebGL (lessons.md, round 7). Only fewer
  concurrent live intermediates help.
- **"A bigger initial memory prevents growth crashes."** The ceiling is the same, and it may just make the memory
  resident sooner on iOS.
- **"WebGPU uses less memory than WebGL2."** There is no reliable evidence; heap size dominates either way.
- **"Full ECS/DOTS is needed."** It is not. Data layout gives the gains, and DOTS on WebGL is single-threaded
  anyway (no Burst jobs in parallel).
- **"Mip/texture streaming will fix it."** It will not. Textures are a minor share of the heap; GPU-side gains help
  jetsam a little.
- **"Draw roads in the vertex shader."** This saves GPU memory, but the car's ground, colliders and grading still
  need CPU geometry, so it is not worth it here.
- **"There is a fixed iOS limit, such as 1.5 GB."** The limit is pressure-based, so aim lower (≤ 0.9 GB) and test
  on a real device with other tabs open.

Sources: see links inline. Unity manual and ScriptReference (6000.x), WebKit Bugzilla, Apple developer forums,
Cesium, Mapbox, Epic documentation, Khronos KTX, FlatBuffers, JCGT.
