# Research: open-source car games and related tech, what to adapt (2026-12-09)

Owner's request (2026-12-09): "Have a look at github for similar car games, find inspirations which we can adapt for
drive feel, manoeuvrability, scene generation speed, compression of landscapes etc."

**Method.** GitHub searches (`gh search repos`, `gh api`) plus a few web lookups; source read where it mattered
(files listed per project below). Nothing downloaded was run. Licences checked through the GitHub API on 2026-12-09
(the API's SPDX id; where it said NOASSERTION/none, the licence file was read). One measurement was made on our own data
(terrain codec lab, section 5). Anything not checked against code or docs is marked **(unverified)**.
No game code was changed.

## 0. Where we are (baseline, for the comparisons below)

| Area | What we do now | Files |
|---|---|---|
| Car model | Pure arcade-sim, port of car.js: one "body" point, 1-DOF bounce spring on the ground height **at the car's centre**, ballistic take-off when a free path with the averaged ground vertical speed clears the ground ahead (0.3 s look, 0.25 m), slip-angle lateral curve `sin(C·atan(K·slip))` (a reduced Pacejka shape), yaw from a bicycle model capped by grip, one μ for the whole car | `unity/Assets/_Rally/Runtime/Vehicle/CarSim.cs` (Step ~l.334–785, SampleWheels l.816, UpdateVisual l.839) |
| Steering | Input ±1 (keyboard binary), `s.Steer` damped at 12 /s towards the input at every speed; wheel angle 0.6 rad → 0.08 rad linearly to 50 m/s; no separate return rate, no counter-steer help | `CarSim.cs` l.339–340, l.577; `CarController.cs` l.209–264 |
| Bumps / jumps | GroundVy averaged over one wheelbase of travel (fix of 2026-12-08, `GroundVyLambda`); wheels sampled only for contact count and visual compression | `CarSim.cs` l.66, l.727–745 |
| Camera | Exponential follow (`ChaseDamp` 6), look-ahead 0.3, FOV gain with speed, Perlin shake | `Presentation/CameraRig.cs` |
| Streaming | 2 km coarse / 256 m fine tiles, 5 ms/frame work budget in pieces (one C# thread), road regions 3×3 tiles, adaptive start buffer, LOADING AHEAD hold | `World/TileWorld.cs`, `World/TileScheduler.cs`, `Core/WorkBudget.cs`, `Gameplay/StartBuffer`, ARCHITECTURE.md §"Unity adaptive streaming" |
| Terrain render | Geometry clipmap with vertex displacement from a texture array, compute carve (Burst `CarveJob` fallback on WebGL 2), GPU scatter of trees (Burst `ScatterJob`/`TreeCullJob` fallback), trees have 3 LODs + billboard | `World/Clipmap.cs`, `World/Carve.compute`, `World/CarveJob.cs`, `World/ScatterJob.cs`, `World/VegetationSetSO.cs` |
| Data | GTND cells 8 km (columns, 0.5 m, deflate-raw), GTDM terrain 401² @ 20.48 m, 1 m steps, planar predictor, int16, deflate (~51 kB/cell, 327 MB for 6 472 cells) | `bake/gtnd.py`, `bake/bake_terrain.py`, `Geo/Bundle/GtndCell.cs`, `GtdmCell.cs` |
| Decompression | Managed `DeflateStream` on the main thread | `GtndCell.cs` l.60, `GtdmCell.cs` l.41 |
| Roads | Catmull-Rom ribbons, graded profile (Gaussian σ 60 m + earthworks), junction polygons with fillets, crossfall only at junctions | `Roads/ProfileGrader.cs`, `Roads/RibbonMesh*.cs`, ARCHITECTURE.md §"Ground truth" |
| Web build | `webGLThreadsSupport: 0` (no threads) | `unity/ProjectSettings/ProjectSettings.asset` l.580 |

## 1. Most relevant projects

Licence column: **P** = permissive (MIT/BSD/ISC/Apache/zlib), code may be adapted with the notice kept; **G** = GPL/AGPL,
**ideas only, don't copy code**; **N** = no licence file, **ideas only**.

| Project | Link | Licence | Worth learning |
|---|---|---|---|
| MGame + Mlib (gre-42) | https://github.com/gre-42/MGame, https://github.com/gre-42/Mlib | P (MIT) | The closest relative: a rally game built from OSM, desktop + Android + web. Offline OSM → scene pipeline (`Mlib/Osm_Loader/Osm_Map_Resource/*`: street Steiner points, terrain triangulated with streets as constraints, bridge piers, trees from forest outlines), Pacejka magic formula (`Mlib/Physics/Collision/Pacejkas_Magic_Formula.hpp`), pace notes from recorded drives (`pacenotes/recording_to_pacenotes.py`). Note: Mlib vendors Shewchuk's *Triangle*, which has its own non-commercial licence (unverified for Mlib's copy) |
| Jolt Physics, vehicle | https://github.com/jrouwe/JoltPhysics (`Jolt/Physics/Vehicle/*`) | P (MIT) | Per-wheel suspension as frequency (1.5 Hz) + damping ratio (0.5) instead of k/c; anti-roll bars (`VehicleAntiRollBar`); max pitch/roll cone; wheel-vs-ground tests by ray, **sphere cast or cylinder cast** (`VehicleCollisionTester.h`: a cast wheel rolls over steps a ray falls into); friction curves vs slip ratio / slip angle; limited-slip diff; "based on Marco Monster's Car Physics for Games" |
| ArcadeCarPhysics (Sergey Makeev) | https://github.com/SergeyMakeev/ArcadeCarPhysics (`Assets/Scripts/ArcadeCar.cs`) | P (MIT) | Unity arcade car: **speed curves for steer limit, steer speed and steer return speed** (l.177–187, 546–586), anti-roll force per axle, downforce curve, flight stabilisation (from SuperTuxKart), slippery tyres after landing / on brake / handbrake |
| Randomation Vehicle Physics | https://github.com/JustInvoke/Randomation-Vehicle-Physics (`Vehicle Control/VehicleAssist.cs`, `SteeringControl.cs`) | P (MIT, file "MIT LICENSE.txt"; GitHub shows none) | Drift **spin assist** with auto drift angle, **straighten assist** (small slide, no steer → yaw torque back to the velocity), drift push, roll-over assist, angular drag right after a jump, fall-speed limit |
| Godot-Advanced-Vehicle (Dechode) | https://github.com/Dechode/Godot-Advanced-Vehicle (`tire_models/brush_tire_model.gd`, `pacejka_tire_model.gd`, `wheel_suspension.gd`) | P (MIT) | Three swappable tyre models (curve, **brush**, Pacejka) with load sensitivity, wear and temperature; separate bump / rebound damping; anti-roll from the opposite wheel's compression |
| SuperTuxKart `btKart` | https://github.com/supertuxkart/stk-code (`src/physics/btKart.cpp`) | G (GPL-3) | Ideas: **downward impulse ∝ speed while all four wheels are down** (l.493–499, keeps karts on bumpy tracks), flight straightening torque (l.436–460), suspension "cushioning" |
| Stunt Rally 3 / VDrift | https://github.com/stuntrally/stuntrally3, https://github.com/VDrift/vdrift | G (GPL-3) | Ideas: full sim with Pacejka tyres, rally surfaces, track editor; the reference for "what a sim rally needs" |
| Rigs of Rods | https://github.com/RigsOfRods/rigs-of-rods | G (GPL-3) | Ideas: soft-body (node-beam) vehicles as in BeamNG; far beyond our budget on one wasm thread |
| Hill Pass Trail | https://github.com/MatikaneMeika/Hillpasstrail | G (AGPL-3) | Ideas: single-file WebGL2 endless mountain rally, "bicycle + Pacejka-lite tyres, longitudinal weight transfer, **self-aligning caster assist**", Frenet-frame road, ring-buffer streaming, kinematic braking-distance pace notes (README claims, code not read) |
| pmndrs/racing-game | https://github.com/pmndrs/racing-game | P (MIT) | three.js + cannon raycast vehicle; small, readable reference for the JS game |
| cannon-es RaycastVehicle | https://github.com/pmndrs/cannon-es | P (MIT) | Bullet-style raycast vehicle in JS (suspension stiffness, damping compression/relaxation, max suspension force) |
| Rapier vehicle controller | https://github.com/dimforge/rapier | P (Apache-2.0) | `DynamicRayCastVehicleController`; Rust/wasm, usable from JS (legacy-js) |
| Project Chrono | https://github.com/projectchrono/chrono | P (BSD-3) | Reference tyre models (TMeasy, Fiala, Pac89/02) for checking curves; too heavy to embed |
| Tobalation GDCustomRaycastVehicle | https://github.com/Tobalation/GDCustomRaycastVehicle | P (MIT) | Minimal raycast vehicle, sphere-cast wheels variant |
| carphysics2d (spacejack) | https://github.com/spacejack/carphysics2d | P (MIT) | Marco Monster's 2D car with weight transfer in ~300 lines of JS: closest to our 2D-plus-bounce model |
| Martini / Delatin (Mapbox) | https://github.com/mapbox/martini, https://github.com/mapbox/delatin | P (ISC) | Heightfield → error-bounded mesh in ms (RTIN needs 2^k+1 grids; Delatin any grid) |
| meshoptimizer | https://github.com/zeux/meshoptimizer | P (MIT) | Vertex/index codecs + filters, simplifier, tiny JS/wasm decoder (`js/meshopt_decoder.*`); the glTF `EXT_meshopt_compression` codec |
| LERC (Esri) | https://github.com/Esri/lerc | P (Apache-2.0) | Raster codec with a max-error bound; decoders in C++, JS, **C#** (`OtherLanguages/CSharp`), Python |
| fzstd | https://github.com/101arrowz/fzstd | P (MIT) | 8 kB pure-JS zstd decoder |
| Cesium / quantized-mesh / cesium-unity | https://github.com/CesiumGS/cesium, https://github.com/CesiumGS/quantized-mesh, https://github.com/CesiumGS/cesium-unity | P (Apache-2.0; quantized-mesh spec repo has no licence file) | 3D Tiles / HLOD streaming, quantized-mesh terrain (zig-zag delta 16-bit vertices, skirts). cesium-unity web support **(unverified; believed not to target WebGL)** |
| CDLOD (Strugar) | https://github.com/fstrugar/CDLOD | P (MIT) | Continuous distance-dependent LOD with vertex morphing (no popping between rings) |
| bevy_terrain | https://github.com/kurtkuehnert/bevy_terrain | P (Apache-2.0) | Uniform distance-dependent LOD, terrain data in a tiled texture atlas, GPU-only; same family as our clipmap |
| Streets GL | https://github.com/StrandedKitty/streets-gl | P (MIT) | OSM 3D in the browser: tile building in **web workers** (`src/app/world/worker/*`, `MapWorkerSystem.ts`), terrain rings (`TerrainRing.ts`), road/building "usage" mask → SDF to flatten terrain (`TerrainUsageSDF*`) |
| osm2streets | https://github.com/a-b-street/osm2streets | P (Apache-2.0) | OSM → roads with lanes + intersection polygons where each road meets the polygon perpendicularly; good cross-check for our junction pieces |
| OSM2World | https://github.com/tordanik/OSM2World | P (MIT per GitHub) | OSM → 3D models offline (roads, junctions, kerbs, street furniture) |
| Clothoids (Bertolazzi) | https://github.com/ebertolazzi/Clothoids | P (BSD-style, `license.txt`) | G1 clothoid fitting/splines: road-design curves (Norwegian N100 uses clothoid transitions — unverified detail) |
| SebLague Path-Creator | https://github.com/SebLague/Path-Creator | P (MIT) | Bezier path → road mesh in Unity, normals/banking along path |
| coi-serviceworker | https://github.com/gzuidhof/coi-serviceworker | P (MIT) | Makes a page cross-origin isolated (SharedArrayBuffer) on hosts that cannot set headers, e.g. GitHub Pages |
| Octahedral impostors | https://github.com/wojtekpil/Godot-Octahedral-Impostors, https://github.com/agargaro/octahedral-impostor | P (MIT) | Better far LOD than our single camera-facing billboard (trees, houses) |
| N, ideas only | SimpleRaycastVehicle-Unity, raycast-vehicle-engine (three.js) | N | Simple raycast vehicles; nothing we lack |
| Closed / articles, ideas only | slowroads.io, Edy's Vehicle Physics, Racer (Ruud van Gaal), BeamNG, Marco Monster "Car Physics for Games", Brian Beckman "Physics of Racing" | — | Background reading; nothing to copy |

## 2. Drive feel and manoeuvrability

| Technique | Source | Us now | Expected gain | Effort | Risk |
|---|---|---|---|---|---|
| **Speed-dependent steer rate and a faster return to centre** (three curves: limit, steer speed, return speed) | ArcadeCar.cs l.177–187, 546–586; RVP SteeringControl | One rate (12 /s) both ways at all speeds; limit only via MaxSteerLow/High | Keyboard steering that is quick at low speed, calm at 150 km/h, and straightens fast when the key is released: the "twitchy then lazy" feel goes | S | Low; a tuning pass per car. Keep pads/wheels on the direct path (they already give analogue input) |
| **Counter-steer / straighten assist**: when sliding and the player steers against the slide (or releases), add yaw rate towards the velocity direction; auto drift angle from steer magnitude | RVP `VehicleAssist.ApplySpinAssist` (`straightenAssist`, `autoSteerDrift`); Hill Pass Trail "self-aligning caster assist" (idea) | The bicycle model's target yaw comes from steer only; at speed the wheel angle is ≤ 0.08 rad, so catching a gravel slide is slow on a keyboard | Slides become catchable; gravel feels "rally" rather than "ice". Can be a per-GripMode amount (off in the sim mode) | S | Over-assist feels on rails; gate by mode and surface |
| **Self-aligning torque** (brush model Mz): front grip pulls the steering back as slip grows | Godot-Advanced-Vehicle `brush_tire_model.gd` | none | Natural centring for wheels (FFB) and for the assist above | M | Only matters with the force-feedback wheel; keyboard gains via the assist instead |
| **Load transfer into grip**: per-axle normal load from accel/brake (h/L) and lateral (h/track), grip ∝ load with load sensitivity | carphysics2d, Jolt WheeledVehicleController, Godot-Advanced-Vehicle `update_load_sensitivity` | Weight transfer is visual only (UpdateVisual l.875); one μ for the car | Lift-off oversteer and trail-braking into bends, understeer on power for the 4WDs — the core rally technique | M | Retuning all 8 cars; must stay stable at 8×1/120 s substeps (it is algebraic, so fine) |
| **Surface-dependent tyre curves** (peak slip, fall-off, μ for asphalt/gravel/snow/ice) | Jolt `mLateralFriction` LinearCurve; VDrift/Stunt Rally surfaces (idea) | Already `SurfaceModel` (Mu, Peak, SlipK, Loose); fine | Low (we have it) | — | — |
| **Pacejka magic formula** in full (B, C, D, E, combined slip) | Mlib `Pacejkas_Magic_Formula.hpp`, Chrono, Godot-Advanced-Vehicle | Reduced shape `sin(C·atan(K·slip))` = MF without E and without combined slip | Small: the reduced form already gives the peak-and-fall-off; combined slip (braking while turning) is the useful part | M | Many parameters, little visible gain over the current curve; do combined slip only |
| **Slippery tyres after landing / while braking hard** | ArcadeCar `afterFlightSlipperyK`, `brakeSlipperyK` | none | Landings feel heavier; locking the brakes into a bend pushes wide | S | Low |
| Camera: critically damped spring (position and yaw separately), chase yaw follows velocity during slides, short pitch kick on landings | ArcadeCar `CameraCar.cs`, common practice (Cinemachine-like damping) | `CameraRig`: one exponential damp for the follow point, look-ahead 0.3 | Slides read better on screen (you see where the car goes), less "camera nailed to the bumper" | S | Motion sickness if overdone; keep the current mode as default first |

## 3. Jumps and suspension ("the car flies off tiny bumps")

What others do: every raycast vehicle (Bullet `btRaycastVehicle`, cannon-es, Jolt, ArcadeCar, RVP, STK) has **four
suspension contacts**, each a spring-damper with limited travel, and the chassis is airborne only when the wheels have
run out of droop. A short bump compresses one wheel's spring and the body sees a filtered, distributed force. Jolt can
cast a **sphere or cylinder** per wheel so the tyre's round shape rides over a step that a ray drops into. STK pushes
the kart down with an impulse proportional to speed while all four wheels touch.

Our model (CarSim l.664–785): the body rides on the ground height at **one point** (the centre), `GroundVy` is the
time-derivative of that point's height averaged over one wheelbase, and take-off is predicted by a ballistic test
against that one-point surface. Yesterday's fix (averaging) treats the symptom; the root cause is that a single point
sees every seam, carve edge or tile step at full size.

| Technique | Source | Expected gain | Effort | Risk |
|---|---|---|---|---|
| **Chassis ground from four tyre-envelope contacts**: per wheel, the max of 3 ground samples over the contact length (≈ ±0.6 R along the heading, the tyre "envelope"); chassis height = mean of the four (or a plane fit, which also gives pitch/roll); `GroundVy` and the take-off test use that chassis ground, and the take-off test requires the free path to clear all four wheels' ground | Jolt cast cylinder/sphere testers; tyre envelope / "tandem cam" models in vehicle dynamics (unverified reference: Schmeitz, MF-Swift) | A 10 cm step under one wheel moves the chassis ground by ≤ 2.5 cm, over the time the wheelbase crosses it; seams stop launching cars without a lambda tuned to speed; pitch/roll come from the same samples as the physics (UpdateVisual already samples wheels) | S–M | 4–12 `HeightAt` per substep instead of 1 (×8 substeps: measure; `HeightAt` is a grid lookup). Crests must still launch: test with the existing JumpTests and the 2026-12-08 seam case |
| **Per-wheel spring-dampers** (frequency ~1.5 Hz, damping ratio ~0.5, separate bump/rebound) driving body heave, pitch and roll as 3 DOF | Jolt `mSuspensionSpring`, Godot-Advanced-Vehicle `wheel_suspension.gd`, cannon-es | Real body motion over ruts; load per wheel for the grip model above; take-off emerges (all wheels fully extended) instead of a predicted look-ahead | M–L | The ported car.js tuning (bounce, travel, landing) is replaced; large retune; keep as a phase after the envelope step |
| **Downforce ∝ speed while all wheels are down** (or a speed-scaled extra gravity) | STK btKart l.493–499; ArcadeCar/RVP downforce curves | A cheap guard against residual launches at 150+ km/h | S | Hides real crests if too strong; scale only with wheels down and cap |
| **Air control and landing**: angular drag right after take-off, flight straightening to the ground normal, slippery tyres for ~1 s after landing | RVP `angularDragOnJump`, ArcadeCar flight stabilisation (from STK) | Controlled-looking jumps on real crests | S | Low |

## 4. Scene generation speed and streaming

| Technique | Source | Us now | Expected gain | Effort | Risk |
|---|---|---|---|---|---|
| **Burst jobs on worker threads in the web build**: Unity 6.x Web supports "Burst-compiled C# multithreading" via the job system when "Enable Native C/C++ Multithreading" is on; managed C# threads are still not supported. Needs COOP `same-origin`, COEP `require-corp`, CORP headers (SharedArrayBuffer) | Unity manual "Introduction to Web multithreading" (6000.6), https://docs.unity.com/en-us/engine/current/manual/platform-specific/webgl/develop/web-multithreading/intro | `webGLThreadsSupport: 0`; `CarveJob`, `ScatterJob`, `TreeCullJob` already are Burst jobs but run on the main thread on WebGL | The CPU carve (WebGL 2 path) and scatter leave the frame; the 5 ms budget then covers the rest | M | GitHub Pages cannot set headers → `coi-serviceworker` (MIT) reloads the page under a service worker that adds them. COEP blocks cross-origin resources without CORS/CORP: Leaflet map tiles, the webcam glimpse, any `<img>` from another origin need `crossorigin` (or COEP `credentialless`, Chromium/Firefox only, unverified for Safari). Live APIs (Overpass, NVDB, Kartverket) are fetched with CORS already. Measure memory: threads need a shared, fixed-maximum heap (unverified for Unity 6.6) |
| **Inflate in the browser, off the wasm thread**: `DecompressionStream('deflate-raw')` in the jslib before the bytes are handed to C# | Browser API (MDN); the JS game used it until 2026-12-08 | Managed `DeflateStream` on the main thread (`GtndCell.cs` l.60, `GtdmCell.cs` l.41, `BakeFormat`) | Inflate leaves the frame budget; the browser runs it natively and asynchronously | S–M | Two code paths (editor keeps DeflateStream). Measure first: `FrameProbe` sections for bundle decode |
| **Move per-tile road work into the offline bake**: graded heights per road vertex, junction polygons, carve segments per 8 km cell, so a tile only uploads | MGame/Mlib (all OSM processing offline), OSM2World, Cesium 3D Tiles (pre-tiled HLOD) | Grading, junctions, ribbons, carve are built at runtime per road region; the start buffer is set by "road work per tile" (ARCHITECTURE §adaptive streaming) | The biggest single lever on the start time and LOADING AHEAD holds; also identical roads every visit | L | The grader/junction code is C#; the bake is Python. Either run the C# headless (a .NET console over `Rally.Roads`, which depends on Unity.Mathematics — unverified whether it builds outside Unity) or port. Bundle grows. Baked tracks phase 1 (`World/BakeFormat.cs`) already has the record format for per-tile results |
| **Web workers for parsing/building** | Streets GL `MapWorkerSystem.ts` (N workers, tile queue per worker) | none (one thread) | For legacy-js only (Unity cannot run C# in a JS worker) | M | — |
| Pre-loading by route (already done) | — | `TileScheduler.SetPrefetchPath`, StartBuffer | — | — | — |

## 5. Terrain and data compression

**Measured on our own bundle (2026-12-09, 300 random GTDM cells, script in the session scratchpad `lab/dem_lab.py`,
same heights, lossless):**

| Variant (all lossless, same 1 m heights) | kB / cell | vs now | Decoder needed |
|---|---|---|---|
| **now**: planar predictor, int16 LE, deflate-raw 9 | 49.7 | 100 % | deflate (have) |
| planar, zig-zag, byte planes (low bytes then high bytes), deflate | 43.1 | 86.8 % | deflate (have) |
| **planar, zig-zag, uvarint, deflate** | **42.4** | **85.5 %** | deflate (have) |
| MED (JPEG-LS median edge) predictor, zig-zag, uvarint, deflate | 44.8 | 90.2 % | deflate (have) |
| MED, zig-zag, byte planes, deflate | 45.4 | 91.5 % | deflate (have) |
| planar, int16, brotli 11 | 43.4 | 87.4 % | brotli |
| MED, zig-zag, uvarint, zstd 19 | 41.7 | 83.9 % | zstd |
| MED, zig-zag, uvarint, xz 9e | 41.4 | 83.4 % | xz |
| MED, zig-zag, uvarint, brotli 11 | 40.2 | 80.9 % | brotli |

The current files average 49.7 kB, so the re-encoded baseline matches the bundle. **Zig-zag + varint (the same
coding GTND already uses) cuts the terrain by ~14.5 % (≈ 327 → 280 MB for Norway) with deflate only**; a new codec
buys at most another 5 %. The planar predictor beats MED on this 20 m data. The int16 high byte (mostly 0x00/0xFF
alternating with sign) is what deflate handled badly.

| Technique | Source | Us now | Expected gain | Effort | Risk |
|---|---|---|---|---|---|
| **Zig-zag + uvarint residuals** for GTDM (keep planar predictor and deflate) | zig-zag/varint as in our GTND and quantized-mesh; MED from JPEG-LS (LOCO-I) tested, worse here | planar predictor, int16 LE, deflate | −14.5 % measured (~47 MB for Norway) | S | A new GTDM version: both readers (`GtdmCell.cs`, `bake_terrain.decode`) and `verify_bundle.py` |
| **LERC** with a max-error bound (e.g. 0.5 m) instead of fixed 1 m quanta | Esri/lerc (Apache-2.0, C# decoder) | fixed quantum | Unmeasured for our data **(unverified)**; LERC shines on float rasters with an error bound, we already quantise | M | A third-party decoder in the wasm build |
| zstd / brotli instead of deflate | fzstd (MIT), brotli | deflate (decision of 2026-12-08: no extra decoder) | see table: small on terrain | M | Decoders in both games; brotli in `DecompressionStream` is in WebKit and Firefox 147, Chrome status **unverified** |
| **Coarse-to-fine pyramid** in one cell (80 m level + residuals) | quantized-mesh/CDLOD tile pyramids, LERC multi-level (idea) | none ("a cell is ~50 kB") | Far terrain (horizon, section 7) reads only the top level | M | Size grows a little; only worth it with a horizon ring |
| Linear referencing for NVDB line layers (one geometry + intervals) | already planned (plan_20261208 §5) | — | −30 MB | M | as planned |
| Meshes: meshopt codec for any baked meshes (houses, bridges) | meshoptimizer (MIT) | none baked | Only if meshes are baked offline (section 4) | M | — |

## 6. Road generation

| Technique | Source | Us now | Expected gain | Effort | Risk |
|---|---|---|---|---|---|
| **Superelevation (banking) in bends** from the radius and the speed limit (N100-like table: e.g. 3–8 % on rural roads, unverified figures) | Path-Creator (normals along path), road design practice; NVDB 639/640 curvature already in the bundle | Crossfall only at junctions (ARCHITECTURE "Ground truth" l.1–10) | Bends feel like real Norwegian roads; banked bends carry more speed — a drive-feel gain as much as a visual one | M | Carve and ribbon must use the same plane (they already share `roadY + bank·offset`); junction surfaces must blend |
| **Clothoid transitions / surveyed radii** (NVDB 639) instead of Catmull-Rom through OSM nodes | Clothoids (BSD-style), already in plan_20261208 §4 | Catmull-Rom (`RibbonMesh.Curves`) | Constant-radius bends → steady steering, readable pace notes | M | OSM geometry and NVDB stretches must be matched (curvature 639 is per NVDB link) |
| Intersection polygons where each arm meets the polygon perpendicularly | osm2streets (Apache-2.0) | Fillets + mouths (`RibbonMesh.Junctions.cs`) | Cross-check only; ours is already richer for driving | S (as a test oracle) | — |
| Terrain flattening under roads from a rasterised mask + SDF in the shader | Streets GL `TerrainUsageSDF*` | CPU/compute carve against segments | Faster carve on the compute path **(unverified gain)**; ours also drives the car's ground, so a pure shader trick is not enough | M | Two sources of truth (car vs render) — avoid |
| Constrained triangulation of terrain with roads as edges | Mlib Osm_Loader (Steiner points) | Grid + carve | Exact road edges in the terrain mesh | L | Does not fit the clipmap; no |

## 7. Rendering performance

| Technique | Source | Us now | Expected gain | Effort | Risk |
|---|---|---|---|---|---|
| **Horizon ring from the bundle**: one low-res terrain (80–160 m) out to 30–50 km from the GTDM cells, under the clipmap, fog pushed out | Streets GL `TerrainRing.ts`, CDLOD morphing (MIT), bevy_terrain | View ring capped at 7 km, fog horizon ≈ 5.65 km (README-world "How far ahead") | Fjords and mountains on the skyline: the biggest visual gain for Norway; data is local and small (a 401² cell decimated to 51² is 2.6 k heights) | M | Seams/blend with the clipmap's outer ring; draw order with water; memory (a 50 km radius is ~120 cells) |
| Octahedral impostors for far trees/houses | wojtekpil/Godot-Octahedral-Impostors, agargaro/octahedral-impostor (MIT) | single billboard LOD3 (`VegetationSetSO`) | Better far forests from above (camera at height) | M | Atlas memory; current billboards may be enough |
| Martini/Delatin error-bounded meshes | Mapbox (ISC) | — | legacy-js terrain chunks only (fewer triangles on flat land) | M | Unity uses the clipmap, no gain there |
| GPU-driven rendering (Unity 6 GPU Resident Drawer / BatchRendererGroup) | Unity docs | trees already `RenderMeshIndirect` on WebGPU | Houses and signs **(unverified on WebGPU web builds)** | M | Platform support uncertain |

## 8. Ranked top 10 for Grand Tour Norway

1. **Chassis ground from four tyre-envelope contacts (fixes the bump launches at the root).** In `CarSim.Step`, replace
   the centre sample `groundY = ground.HeightAt(s.Pos.xz)` with a chassis ground made from the four wheel positions
   (`WheelWorld`), each the max of three samples over the tyre's contact length; the mean (later a plane fit) becomes
   `groundY`, `GroundVy` is taken from it, and the take-off test checks the free path against all four contact grounds.
   Keep `GroundVyLambda` but expect to relax it. Tests: the existing JumpTests (old code fails), a 10 cm seam at 100 km/h
   must not fly, a real crest at speed must, landing behaviour unchanged; time the extra `HeightAt` calls in `FrameProbe`.
   Port to car.js after. Effort S–M; risk: crest launches slightly later (by design), cost per substep.

2. **Steering curves and a counter-steer/straighten assist.** Replace the single `Damp(…, 12f…)` with a rate that falls
   with speed and a separate, faster return-to-centre rate (ArcadeCar's three curves), only for digital input (keyboard,
   touch); pads/wheels keep their direct mapping. Add RVP-style assists inside the yaw step: when sliding with steer
   against the slide or released, blend `targetYawVel` towards the yaw that aligns the body with the velocity, scaled
   by a per-`GripMode` factor (0 in the most sim mode). Test on the existing preview drives and a gravel slalom; one
   tuning pass per car. Effort S; risk: "on rails" if too strong.

3. **Inflate bundle cells in the browser.** In the jslib that fetches `../data/` cells, run `DecompressionStream('deflate-raw')`
   on each layer block before handing bytes to C#, or hand C# the inflated layer table; the editor keeps `DeflateStream`.
   First add `FrameProbe` sections around `GtndCell`/`GtdmCell` decode to measure what this saves on a cold start.
   Effort S–M; risk: a second code path (cover with the fixture tests through both).

4. **Turn on Burst multithreading in the web build.** Enable "Native C/C++ Multithreading" (Unity 6.6 runs Burst jobs on
   workers), add `coi-serviceworker` to the WebGL template so GitHub Pages pages become cross-origin isolated, add
   `crossorigin` to Leaflet and other cross-origin images, then schedule `CarveJob`, `ScatterJob`, `TreeCullJob` as real
   parallel jobs (complete next frame instead of at once). Measure with `PreviewShots -previewStream` before and after,
   on Chrome, Firefox and Safari. Effort M; risks: header side effects on third-party resources, memory model, browsers
   without SharedArrayBuffer (keep the single-thread build as fallback).

5. **Load transfer into grip.** Compute front/rear normal load from longitudinal acceleration (h/L) each substep and give
   each axle its own lateral force from the existing slip curve with a load-sensitive μ (Godot-Advanced-Vehicle's
   load sensitivity); yaw then follows from the axle force difference instead of only the bicycle cap. Gives lift-off
   oversteer and trail-braking. Do it behind a flag per car, compare on the `-previewMinor` drives and the gravel stages.
   Effort M; risk: retune of 8 cars, behaviour change players will notice (good or bad).

6. **Banked bends.** Use NVDB curvature (639) where matched, else the spline's radius, to give each road sample a
   crossfall from a design table (radius × speed limit, capped, unverified N100 numbers to be checked against Statens
   vegvesen handbook N100); the carve, ribbon and car ground already share `roadY + bank·offset`, so the change is in
   `ProfileGrader`/the bank field plus the junction blend. Effort M; risk: junction surfaces and bridges (keep decks flat).

7. **Horizon ring from the bundle.** A single far terrain mesh (e.g. 128 m spacing, 40 km radius) built from GTDM cells
   (read every 6th sample), drawn under the clipmap with a morph/blend at the clipmap's outer edge, lake levels from
   `rally:level`, sea at 0; push the fog out. Effort M; risk: seams and memory, check the WebGL 2 path.

8. **Camera feel.** In `CameraRig`, split follow damping into position, height and yaw, make yaw follow the velocity
   direction blended with the car's heading while sliding, and add a short spring kick on `LandingImpact`. Keep the
   old values selectable until the owner prefers the new one. Effort S; risk: taste.

9. **GTDM v2 codec: zig-zag + varint residuals (measured −14.5 %, ~47 MB).** Keep the planar predictor and deflate, store
   the residuals as zig-zag uvarints like GTND (no new decoder; the lab shows brotli/zstd would add only ~5 % more),
   bump the GTDM version, update `bake_terrain.py`, `GtdmCell.cs`, `verify_bundle.py`, republish the `dem/`
   part only (the manifest stamps make the games refetch just that folder). Varint decode is a sequential byte loop, cheap next to the inflate. Effort S; risk: low (gain as measured).

10. **Bake road geometry offline (long-term).** Grade roads and build junction polygons per 8 km cell in the bake, stored
   as a new GTND layer (vertex heights, bank, junction polygons); the game skips grading where the layer exists and
   falls back to the live path elsewhere. Start with a feasibility spike: can `Rally.Roads` (pure C# + Unity.Mathematics)
   run in a .NET console? If yes, the bake calls it; if no, this stays a phase of baked tracks. Effort L; risk: two
   pipelines to keep identical, bundle size.

Not ranked but worth noting: per-wheel 3-DOF suspension (after #1 and #5), full Pacejka with combined slip, octahedral
impostors, LERC — each either small gain for the game or large effort.

## 9. Unverified points

- Chrome support for `DecompressionStream('brotli')` (WebKit and Firefox 147 have it per MDN/Bugzilla).
- Unity 6.6 Web multithreading memory limits and Safari behaviour; whether COEP `credentialless` is enough for our
  third-party images.
- cesium-unity on WebGL; GPU Resident Drawer on WebGPU web builds.
- Mlib's copy of Triangle and its licence terms.
- N100 superelevation figures and clothoid use; tyre envelope literature reference (Schmeitz / MF-Swift).
- LERC size on our terrain (not measured).
- Hill Pass Trail features are from its README, code not read.

## Sources

- Unity manual, Web multithreading: https://docs.unity.com/en-us/engine/current/manual/platform-specific/webgl/develop/web-multithreading/intro
- Unity `PlayerSettings.WebGL.threadsSupport`: https://docs.unity3d.com/ScriptReference/PlayerSettings.WebGL-threadsSupport.html
- DecompressionStream brotli: https://caniuse.com/mdn-api_decompressionstream_decompressionstream_brotli, https://bugzilla.mozilla.org/show_bug.cgi?id=1921583
- Marco Monster, Car Physics for Games (mirror linked from Jolt): https://www.asawicki.info/Mirror/Car%20Physics%20for%20Games/Car%20Physics%20for%20Games.html
- Repositories as linked in section 1 (licences read from the GitHub API on 2026-12-09).
