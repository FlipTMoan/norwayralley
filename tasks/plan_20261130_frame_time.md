# Frame time while driving (2026-11-30)

Goal: cut steady-state and spike frame time while racing; measured with the stream survey before and after (editor numbers).

## Plan
- [x] Baseline survey in a clone at 8b185eb (Drammen, Lillehammer; `PreviewShots -previewStream -releaseCodeOptimization -previewNoCompute`).
- [x] Probe every call in `TileWorld.Update`; find the ~4 ms `world.update` that no probe accounted for.
- [x] Fix: water wake idle on dry land; road points / fine tiles only when they change; overlay waits not stepped again in a frame.
- [x] Sign faces: decided against the pre-painted asset after measuring (text faces 59 % / 87 % of the paint time); faces painted in
      bands of rows instead (pixel-identical, test), one atlas page uploaded per frame, pages filled in place.
- [x] Sign reseat on `TileWorld.GroundChanged` only; sign meshes in chunks of ≤ 128 posts; only the moved chunk rebuilt.
- [x] Markers: the cost was `HeightAt` (deck / tunnel scans, junction triangle buckets) — indexed by layer and 8 m cells.
- [x] Next spikes: carve bands (column bins), splat (scanline raster, `AnyNear`), sign placement (grids).
- [x] EditMode + PlayMode in the clone; after survey; comparison sheet of banded vs one-pass faces.

## Review
Editor, `PreviewShots -previewStream -releaseCodeOptimization -previewNoCompute`, live data on a warm cache, endless `?seed=1`,
glide at 200 km/h for 120 s. Before = 8b185eb in the same clone and session; after = this change.

| | Drammen before | Drammen after | Lillehammer before | Lillehammer after |
|---|---|---|---|---|
| start screen after play | 55.3 s | 23.2 s | 34.8 s | 18.1 s |
| racing frames sampled | 12 407 | 48 721 | 11 777 | 49 620 |
| frame mean / p50 / p95 / p99 / max (ms) | 9.7 / 8.4 / 13.0 / 48.6 / 215 | 2.5 / 1.9 / 4.1 / 15.2 / 165 | 10.2 / 8.0 / 14.4 / 76.8 / 200 | 2.4 / 1.8 / 3.5 / 17.6 / 167 |
| frames > 33 ms / > 50 ms | 295 / 117 | 201 / 100 | 321 / 214 | 226 / 97 |
| share > 33 ms | 2.4 % | 0.41 % | 2.7 % | 0.46 % |
| world.update / signs.update / markers (ms a frame) | 4.71 / 1.46 / 0.78 | 0.33 / 0.28 / 0.32 | 5.08 / 1.32 / 0.48 | 0.39 / 0.19 / 0.25 |
| overlay steps while racing (apply.coarse calls) | 67 | 637 | 367 664 (spinning) | 700 |

Met: p99 under 20 ms in both. Not met: no frame over 33 ms. What is left over 33 ms is streaming work that is still one
piece: carve bands in town (`.carve.coarse`, 50 / 62 frames), the splat, ribbon and water overlay steps, verge cells, the
road network fit. Because the start now comes 32 s / 17 s sooner, much of the town's overlay work that used to run behind the
loading screen runs while racing (Drammen: 67 → 637 overlay steps in the drive), so the spike counts are not like for like.
