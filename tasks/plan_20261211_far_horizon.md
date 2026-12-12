# Far mountains on the horizon — 2026-12-11

Owner: "at lat 61.637 lon 10.0921 the rondane peaks should be shown in the horizon towards the north. Currently they are not shown".

## Reproduction and expected view

- `?drive=61.637,10.0921&t=2026-06-20T13:00&w=clear` (Venabygdsfjellet, Rv27, car at 914 m, heading 7°): the horizon is a flat
  fog line; no mountains (shot `scratchpad/horizon/before_rondane.png`).
- Expected skyline from the bundle's 20.48 m cells with curvature and refraction (k = 0.13), `scratchpad/horizon/panorama.py`:
  Rondane (Rondslottet 2178 m, 34 km) stands 1.3–2.1° above eye level at azimuth −33° … −12° (NNW), 22–37 km away. Due north
  the skyline is nearer hills at 6–10 km (2.1–2.8°; Høgronden at 1.85° hides behind them). Everything the game draws today
  ends at 4.1 km (clipmap) and is 98 % fog at 5.65 km.

## Root cause (three limits, any one hides Rondane)

1. The terrain ends at **4096 m**: `Clipmap` 7 levels × 64 cells × 2 m; coarse tiles load to ≤ 7 km (`TileScheduler.MaxViewRadius`).
2. **Fog**: URP exp² density 0.00035 (`WorldStyle.asset`, × weather in `SkyAndTime`) leaves 2 % of a colour at 5.65 km,
   0 % at 30 km (e^-110).
3. **Far clip** 12 km (`Rally.unity` camera).
No missing bundle cell (27_839, 28_838, 29_839 exist); no shader fade.

## Design

- **Data**: the lab's far tiles (`bake_terrain.py --far`, tasks/lab_20261209_landscape.md §2): `far/<I>_<J>.gtdm`, 64 km, 401² at
  163.84 m, 9 MB for Norway, ≤ 9 tiles per view. Manifest group + stamp `far` (`bake_global.py`), zipped by `publish_data.sh`.
  `BundleSource.FarHeights(I, J)`: heights, NaN where the 8 km cell is not covered (abroad); null without a `far` group.
- **World/FarTerrain.cs**: a 768² RHalf heightmap (125.8 km) addressed toroidally around the car (wrap = repeat: moving the
  window rewrites only the tiles that entered), moved when the car is 6 km off its centre; tiles decoded off the frame budget
  (`ParseBudget`), a small LRU of decoded tiles. Drawn with a second `Clipmap` (3 levels × 160 cells from 256 m: 256 m to
  20 km, 512 m to 41 km, 1024 m beyond, ~65k vertices) and its own light shader `Rally/TerrainFar`: height + earth curvature
  (refraction k 0.13), colour from height/slope/latitude (forest below the tree line, heath, rock, snow above the snow line and
  the season's snow, sea), sun + ambient, URP fog + the terrain's height fog. Discards where the near clipmap draws (inside its
  square where a tile is loaded), so it also fills unloaded holes. No shadows. Depth passes for SSAO/ground fog.
- **Fog**: clear-weather fog thinned to an aerial perspective (exp² 2.5e-5: 51 % at 34 km, 6 % at 10 km); weather fog keeps
  today's density (`Core/FarView.FogDensity`). Only when the far terrain is on (bundle has `far/`), otherwise as before.
- **Far clip** raised to the far reach while it is on; the tile view ring stays capped at the near clipmap's reach (no more
  coarse tiles than today).
- `&farview=0` turns it all off (A/B in one build).

## Steps

- [x] bake: far group/stamp in `bake_global.py`, `far` in `publish_data.sh`; build `far/` into a private overlay of the bundle
- [x] `BundleSource.FarHeights` (+ manifest: far tiles are not cells)
- [x] `Core/FarView.cs` (pure: fog, window maths) + EditMode tests
- [x] `World/FarTerrain.cs` + `TerrainFar.shader`; TileWorld hook; GameController creation, fog, far clip, horizon cap
- [ ] EditMode suite in the lock; dev build; browser shots Rondane + Sognefjellet before/after; frame time + memory
- [x] QUALITY step only if > 1 ms — not added: CPU < 0.07 ms/frame, GPU not measurable on the shared GPU (see review)
- [x] Docs: README-world.md, ARCHITECTURE.md, CHANGES.md

## Review

- **Shots** (`scratchpad/horizon/`): `before_rondane.png` / `after_rondane.png`, zoom `cmp_rondane_zoom.png` — Rondane's snowy
  massif at azimuth −35° … −12° where the panorama (`pano_rondane.png`) puts it, far olive ridges ahead; Sognefjellet
  `cmp_sogn_drag.png` (far snow massif above the left skyline); `winter_fog.png` (March: white peaks; `w=fog`: see below).
- **Load**: 9 far tiles, 807 kB at Venabygdsfjellet, window filled 0.9–1.4 s after `far terrain: on`.
- **CPU**: `&bench&probe` 60 s: `.w.far` 0.0 ms in every slow frame and under the 105 ms totals cut-off (< 0.07 ms/frame).
- **GPU**: not measurable here: the GPU was 80–100 % busy from other agents; 1600×900 is capped at 33.3 ms both ways
  (4 runs ABBA, no drops), 2560×1440 alternating runs swung 55–97 ms either way. ~65k far vertices (5 fetches each), the
  horizon band's pixels ~10 fetches. To re-measure on a quiet GPU before adding a QUALITY step.
- **Memory**: GPU 1.2 MB heightmap + ~2–3 MB ring meshes; CPU 1.2 MB texels + ≤ 3.9 MB decoded tiles.
- **Found on the way**: `w=fog` drew the fully fogged far range as a grey silhouette (fog colour ≠ sky) → far pixels with
  < 2 % colour left are discarded. TerrainClipmap / Road compute fog from SV_Position.z in the fragment: no distance fog on
  WebGL 2 (lessons 2026-12-11) — not changed here (other agents' shaders).
