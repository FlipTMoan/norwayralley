# Landscape lab: compressing and drawing the terrain (2026-12-09)

_Updated 2026-12-09._ Owner's ask: while Unity is busy, measure how to store the bundle's terrain smaller, how to draw
distant mountains (30–50 km), how true the stored terrain is, and how strong the generated detail should be. Python/CLI
only, no Unity runs. Follows up items 7 (horizon ring) and 9 (GTDM v2) of
[research_20261209_car_games.md](research_20261209_car_games.md).

## Summary

| # | Finding | Gain / number |
|---|---|---|
| 1 | **GTDM v2: per-cell least-squares predictor (10 taps) + zig-zag varint + deflate with `Z_RLE`**. Still plain deflate-raw, and the decoder is about 30 lines | **329.0 → 225.6 MB for Norway (−31.4 %)**, measured on all 6471 cells, every cell decodes exactly. Planar + varint (item 9) gives only −14.5 %. Brotli on top would save about 4 % more. The JS decode takes 8 ms per cell instead of 2–3 ms |
| 2 | **Far terrain: ship a grid, not a mesh.** One GTDM v2 file per 64 km tile, 401² at 163.84 m (and optionally 801² at 81.92 m for 5.6–16 km) | **9.0 MB for Norway** (163.84 m), median 69 kB per tile; 27.3 MB at 81.92 m. A 50 km view needs 4–9 tiles (0.3–0.7 MB) |
| 2b | Martini/RTIN meshes cut triangles 3–6× at 5–10 m error but are not smaller to ship than the grid at the error the far ring needs. Build them at runtime in JS if triangle count matters | see table |
| 3 | The 20.48 m cells: RMS 2.6 m against DTM 10 (median cell 1.8 m) and 2.1 m against Kartverket 1 m. Far levels: 5.5 m (81.92) and 9.7 m (163.84) | RMS under 1 px beyond ~2.5 km (cells), ~5 km (81.92) and ~9 km (163.84) at 60° FOV, 1080p |
| 4 | **Generated detail is 3–20× too weak.** The real sub-20 m relief has RMS ≈ **1.79·s^0.58** (s = slope, rise/run). Today's `BundleDem.Detail` gives 0.03 m RMS at 8° where the real relief is 0.59 m, and 0.49 m at 35° where it is 1.35 m | Rule: `amp = min(4 m, 4.5·s^0.58)`, faded in from slope 0.01 to 0.05 |

The bake can already write both formats, and the current default output is unchanged:
`python3 -I bake/bake_terrain.py --format 2` writes v2 cells, `--far` builds `far/`, and `--self-test` covers v1, v2 and
far. All of this is described below.

## Method

- **Sample:** 400 random cells of the 6471 terrain cells (`random.Random(20261209)`). Classes from each cell's
  20.48 m heights: *coastal* = ≥ 5 % sea and relief (p95 − p5 of land) < 300 m; *fjord* = ≥ 5 % sea and relief ≥ 300 m;
  *mountain* = relief ≥ 300 m or median > 900 m; *flat* = relief < 60 m; *hills* = the rest. Norway has 949 coastal,
  1061 fjord, 2863 mountain, 1572 hills and 26 flat cells; the sample has 62 / 63 / 175 / 99 / 1.
- **DTM 10:** the source windows for the same 400 cells (cell + 40 m, cut from `work/dem/dtm10.vrt`).
  **1 m truth:** 17 patches of 1024 m × 1024 m (4 per class, 1 flat) from the Kartverket WCS
  (`nhm_dtm_topo_25833`), fetched one at a time with a 2 s pause.
- **Far levels:** all 145 tiles of 64 km, built from the cells.
  **RTIN:** 571 crops of 257² at 20.48 m (5.2 km) and 960 crops of 257² at 81.92 m (21 km).
- **Decode cost:** Node 24 (V8), which is a fair stand-in for both games' decoders.
- Scripts and raw results are in
  `/tmp/claude-1000/-home-pc-git-norwayralley/25af83f8-95f3-4924-b2e5-dc89686f7e40/scratchpad/landscape-lab/`
  (`coding.py`, `coding2.py`, `strat*.py`, `far.py`, `martini.mjs`, `quality.py`, `onem.py`, `fit_detail.py`, `gtdm2.mjs`,
  `full_v2.py`, `out/*.json`). Only scratch files were written there.

## 1. Terrain coding (lossless, 1 m steps)

Sizes are on the 400-cell sample relative to today's files (51.3 kB per cell; Norway 329.0 MB in 6471 files).
`deflate` means zlib level 9, memLevel 9, raw.

| Predictor / serialisation | deflate | deflate `Z_FILTERED` | deflate `Z_RLE` | brotli 11 | zstd 19 |
|---|---|---|---|---|---|
| planar / int16 (today) | 0 % | −0.4 % | | −12.7 % | −9.2 % |
| planar / int16 byte planes | +23.1 % | | | | |
| planar / zig-zag uint16 planes | −12.9 % | −16.8 % | −21.3 % ¹ | −26.5 % | −24.8 % |
| **planar / zig-zag varint** (research item 9) | −14.5 % | −18.2 % | −22.3 % ¹ | −26.5 % | −24.8 % |
| left only / varint | +8.1 % | | | | |
| Paeth (PNG) / varint | −1.6 % | | | | |
| (a+b)/2 / varint | −7.6 % | | | | |
| MED (LOCO-I) / varint | −9.6 % | −11.7 % | | −18.9 % | −15.9 % |
| 2nd order (2a−aa + 2b−bb)/2 / varint | −8.2 % | | | | |
| 2-level pyramid, linear (40.96 m level + 3 residual bands) / varint | −5.9 % | | | | |
| 2-level pyramid, cubic / varint | −10.1 % | −16.0 % | | −25.4 % | −20.1 % |
| LS 4 taps per cell / varint | −16.0 % ² | | | | |
| LS 6 taps, one global weight set / varint | −22.0 % | | | | |
| LS 6 taps per cell / varint | −22.5 % | −25.1 % ³ | −29.4 % ³ | −33.9 % | −32.1 % |
| row-only LS 10 taps (rows before only, vectorisable) / varint | −19.0 % ² | | | | |
| **LS 10 taps per cell / varint** | −24.2 % | −26.6 % ³ | **−30.9 %** ³ | −35.5 % | −34.0 % |

¹ 60 cells. ² 80 cells. ³ 120 cells. A deflate memLevel below 9 is slightly worse (ml 8 −0.1 pp, ml 6 −0.8 pp).

**What works.** Terrain at 20.48 m is smooth to second order. The plane through three neighbours (planar) leaves
curvature, and a least-squares fit over 6–10 causal neighbours, done per cell, removes much of it. It beats every fixed
predictor; the pyramid loses because its detail bands are noisier than a causal predictor's residuals. Varints beat
int16 and byte planes. The surprise is that **deflate's LZ77 hurts these residuals**: `Z_RLE` (matches at distance 1
only) gets another 6–9 pp, and it is the encoder's choice alone, so it needs nothing from the decoder. Brotli adds
only ~4–5 pp on top of LS10 + `Z_RLE`, and it is not available natively in Unity's class libraries or in every browser's
`DecompressionStream`. Zstd likewise adds only a few pp. So: deflate.

**The whole country with the bake's encoder** (`bake_terrain.encode2`: LS10, shift 6, `Z_RLE` or default, whichever
is smaller; full v1 → v2 → v1 round trip, 0 failures in 6471 cells):

| Class | cells | v1 kB/cell | v2 kB/cell | change |
|---|---|---|---|---|
| coastal | 949 | 23.9 | 15.5 | −35.0 % |
| fjord | 1061 | 51.4 | 33.5 | −34.8 % |
| mountain | 2863 | 61.4 | 42.2 | −31.3 % |
| hills | 1572 | 47.9 | 34.3 | −28.3 % |
| flat | 26 | 27.9 | 21.8 | −22.0 % |
| **Norway** | **6471** | **50.8** | **34.9** | **329.0 → 225.6 MB, −31.4 %** |

Five cells grew by 4.9 kB in total (worst `46_817`, +12.6 %, coastal). It is not worth a planar fallback in the encoder.

**Decode cost** (V8, 40–100 cells, including the conversion to `Float32Array`; the machine was loaded):

| Format | kB/cell | decode ms/cell | of which inflate |
|---|---|---|---|
| v1 planar int16 | 50.4 | 2.0–2.7 | 0.7 |
| planar varint | 41.2 | 2.7 | 0.4 |
| pyramid cubic varint | 43.4 | 6.7 | 0.4 |
| **v2 LS10 varint (generic tap loop)** | **34.8** | **8.2–10.4** | 0.6 |
| Python reference (`bake_terrain.decode`, row-vectorised) | | 111 | |

The extra ~6 ms per cell is the 10 multiply-adds per sample, which are sequential along a row. A cell is decoded once
and kept (Unity keeps 12). In Unity, put the decode in the same banded budget as `BundleDem`, or on a worker thread;
in JS, use a Web Worker. Six taps would cost ~40 % less work for 1.5 pp more size. The format carries its taps, so the
bake can switch without touching the decoders.

## 2. Far terrain (view 30–50 km)

**Levels.** Built from the cells: the 20.48 m surface is area-averaged over a box one far spacing wide (trapezoid taps)
and sampled every 4th sample (81.92 m) or every 8th (163.84 m). Over a 64 km tile (8 × 8 cells, edges shared) that
gives 801² or **401²**, so at 163.84 m a far tile is the same shape as a cell. Building from the cells needs no access
to the raw data. Building from DTM 10 would be equivalent within the 1 m step.

| Level | Norway, planar varint | Norway, **v2** | brotli (planar) | 2 m step (planar) | per tile, v2 median / max |
|---|---|---|---|---|---|
| 81.92 m, 801² per 64 km | 32.4 MB | **27.3 MB** | 28.9 MB | 26.4 MB | 203 / 384 kB |
| 163.84 m, 401² per 64 km | 10.1 MB | **9.0 MB** | 9.4 MB | 8.6 MB | 69 / 120 kB |

There are 145 tiles of 64 km. LS gains less here (−16 % and −11 %) because the coarse grid is rougher relative to its spacing.
One file for all of Norway (9 MB) would be too much for the JS game's start, so use 64 km tiles. A 50 km radius
touches 4–9 tiles: 0.3–0.7 MB at 163.84 m, or 1–2 MB at 81.92 m.

**RTIN (Martini) on the same data.** Triangles per km² for a maximum vertical error e against the grid. A mesh's bytes
are the split bits plus each new vertex's height as a residual from its hypotenuse's mean (deflated varints). "% grid"
compares that with the planar-varint grid of the same crop.

From the 20.48 m cells (the grid has 2403 points/km², ~4800 triangles/km²):

| Class | e 0.5 m | e 1 m | e 2 m | e 5 m | e 10 m |
|---|---|---|---|---|---|
| coastal | 1301 tri (125 %) | 963 (103 %) | 602 (71 %) | 230 (31 %) | 88 (13 %) |
| fjord | 2041 (130 %) | 1531 (109 %) | 963 (76 %) | 395 (36 %) | 169 (17 %) |
| mountain | 2620 (130 %) | 1806 (101 %) | 1040 (65 %) | 386 (27 %) | 157 (13 %) |
| hills | 2007 (121 %) | 1250 (85 %) | 664 (50 %) | 215 (19 %) | 75 (7 %) |
| flat (10 crops) | 1108 (96 %) | 495 (49 %) | 208 (23 %) | 50 (7 %) | 13 (2 %) |
| all | 2135 (126 %) | 1445 (96 %) | 827 (61 %) | 301 (25 %) | 118 (11 %) |

From the 81.92 m level (the grid has 150 points/km², ~300 triangles/km²):

| Class | e 0.5 m | e 1 m | e 2 m | e 5 m | e 10 m |
|---|---|---|---|---|---|
| coastal | 103 (121 %) | 88 (112 %) | 71 (97 %) | 43 (67 %) | 24 (40 %) |
| fjord | 164 (121 %) | 152 (119 %) | 132 (112 %) | 94 (90 %) | 59 (63 %) |
| mountain | 247 (122 %) | 223 (118 %) | 185 (108 %) | 116 (78 %) | 64 (48 %) |
| hills | 217 (125 %) | 181 (114 %) | 132 (92 %) | 66 (52 %) | 30 (26 %) |
| all | 199 (122 %) | 179 (118 %) | 148 (106 %) | 94 (77 %) | 53 (49 %) |

Cost in JS per 257² grid: error map 3–4 ms, mesh extraction 3–9 ms.

**Verdict.**
- **Data.** Shipping a mesh only wins when its error is large compared with the spacing it replaces. Against the
  163.84 m grid (~14 B/km² in v2), no mesh is smaller: a mesh from the 20.48 m cells at e = 10 m is ~76 B/km², and one
  from the 81.92 m level at e = 10 m is ~34 B/km². So ship the grid.
- **Unity.** Its clipmap/heightmap path wants a grid anyway.
- **JS.** If a far mesh must be cheap in the JS game, run Martini on the decoded 81.92 m (or 163.84 m) grid at load
  time with e ≈ 5–10 m. That gives 50–100 triangles/km² instead of 300, with a known error bound, for ~10 ms per
  21 km block.

## 3. Quality

**Against DTM 10** (all DTM 10 points of the 400 cells that are not open sea). Pooled RMS over the cells, the mean of the
cells' 99th percentile, and the worst single point:

| Class | 20.48 cells: RMS / p99 / max | 81.92: RMS / p99 / max | 163.84: RMS / p99 / max |
|---|---|---|---|
| coastal | 2.30 / 7.0 / 212 | 4.62 / 14.1 / 195 | 7.91 / 22.9 / 234 |
| fjord | 3.77 / 12.1 / 170 | 6.35 / 21.5 / 154 | 11.63 / 38.2 / 176 |
| mountain | 2.77 / 8.3 / 177 | 6.43 / 16.8 / 674 | 11.14 / 34.0 / 790 |
| hills | 1.35 / 4.0 / 78 | 3.43 / 7.5 / 281 | 5.87 / 17.0 / 338 |
| flat (1 cell) | 0.44 / 1.6 / 5 | 0.92 / 3.4 / 12 | 1.61 / 5.7 / 14 |
| **all** | **2.62 / 7.6 / 212** (median cell 1.82 m) | **5.54 / 14.8 / 674** (median 3.74 m) | **9.69 / 28.7 / 790** (median 6.48 m) |

The bias is 0.00 m: averaging is unbiased overall. It does lower summits and fill gullies, which matters for skylines.
The 1 m step adds 0.29 m RMS. The worst points are vertical cliffs (a 20 m box across a 70° wall). The far levels'
600–800 m maxima are at the **national border**: cells abroad are not in the bundle and count as 0, so the
average drags the last Norwegian kilometres down. That is a real problem for the far ring (see the recommendations).

**Against Kartverket 1 m** (17 patches of 1024 m; mean of the patch RMS / worst point): DTM 10 0.78 / 33 m, 20.48 cells
2.13 / 32 m, 81.92 3.78 / 56 m, 163.84 6.56 / 76 m. DTM 10 itself is within 0.1–0.6 m of the 1 m truth on land without
cliffs, and 1–2.8 m on steep coasts and fjords.

**How visible.** One pixel at 60° vertical FOV and 1080 lines is `d · 2 tan 30° / 1080` = **1.07 m at 1 km, 5.35 m at
5 km, 21.4 m at 20 km, 42.8 m at 40 km**. The pooled RMS (p99) in pixels:

| Level | 1 km | 5 km | 20 km | 40 km |
|---|---|---|---|---|
| 20.48 cells | 2.5 (7.1) | 0.49 (1.4) | 0.12 (0.36) | 0.06 (0.18) |
| 81.92 m | 5.2 (13.9) | 1.0 (2.8) | 0.26 (0.69) | 0.13 (0.35) |
| 163.84 m | 9.1 (26.8) | 1.8 (5.4) | 0.45 (1.3) | 0.23 (0.67) |

So the cells are right for the near ring, which the 1 m tiles replace along the route anyway. 81.92 m is under a pixel
from ~5–6 km, which is where the fog horizon is today (5.65 km). 163.84 m has its RMS under half a pixel and its p99 at ~1.3 px
from ~20 km. Ring plan: cells (coarse tiles) to the fog horizon, 81.92 m out to ~16 km, then 163.84 m out to 50 km.
Alternatively, 163.84 m alone from 5.6 km is acceptable if a 2 px RMS wobble at the inner edge is hidden by the
morph/blend.

## 4. Generated detail (`BundleDem.Detail`)

This is the sub-20 m relief in DTM 10: DTM 10 minus its own 20 m box average (read bilinearly), as RMS. It is binned by
the slope of the 20 m surface (central difference over ±20 m, as `BundleDem` uses ±16 m). The data is 400 cells and
~225 M points. `BundleDem`'s unit noise was measured with a numpy port of its `Gradient`/`Hash`: std **0.40** plain,
0.47 fully ridged, so detail RMS = 0.40 · amp.

| Slope s | ° | Real RMS (all) | coastal | fjord | mountain | hills | Fit 1.79·s^0.58 | **Today** | Proposed |
|---|---|---|---|---|---|---|---|---|---|
| 0.010 | 1 | 0.08 | 0.12 | 0.10 | 0.08 | 0.08 | 0.12 | 0.00 | 0.00 |
| 0.032 | 2 | 0.23 | 0.29 | 0.29 | 0.25 | 0.20 | 0.24 | 0.00 | 0.13 |
| 0.071 | 4 | 0.39 | 0.52 | 0.47 | 0.39 | 0.35 | 0.38 | 0.00 | 0.38 |
| 0.141 | 8 | 0.59 | 0.83 | 0.68 | 0.55 | 0.58 | 0.57 | 0.03 | 0.57 |
| 0.245 | 14 | 0.79 | 1.13 | 0.85 | 0.72 | 0.85 | 0.79 | 0.10 | 0.79 |
| 0.367 | 20 | 0.97 | 1.40 | 1.00 | 0.87 | 1.11 | 1.00 | 0.23 | 1.00 |
| 0.520 | 27 | 1.14 | 1.71 | 1.14 | 1.04 | 1.41 | 1.22 | 0.39 | 1.22 |
| 0.693 | 35 | 1.35 | 2.06 | 1.33 | 1.28 | 1.80 | 1.44 | 0.49 | 1.44 |
| 0.894 | 42 | 1.96 | 2.68 | 1.94 | 1.90 | 2.42 | 1.67 | 0.52 | 1.60 |
| 1.225 | 51 | 3.12 | 3.91 | 3.15 | 3.06 | 3.48 | 2.01 | 0.56 | 1.60 |
| 1.73 | 60 | 7.62 | – | 6.98 | 6.70 | 6.33 | 2.46 | 0.56 | 1.60 |

With the 1 m truth, the sub-20 m relief is ~18 % larger again (pooled std 2.53 m against 2.15 m seen by DTM 10). Most
of that is below 10 m wavelength, which the 8 m samples of the coarse tiles cannot show, so DTM 10 is the right target.

**Fitted rule** (weighted log-log fit, slopes 0.02–0.8):

```
rms(s) = 1.79 · s^0.58  m           (s = rise/run of the 20.48 m surface)
amp(s) = min(4.0, 4.5 · s^0.58) · smoothstep(0.01, 0.05, s)        (amp = rms / 0.40)
```

Keep the sea/shore rule (none at ≤ 0.5 m, ramp over 2 m) and the ridging on steep slopes. In `BundleDem` that means:
replace `MaxAmplitudeM · SmoothStep(SlopeFlat, SlopeFull, slope)` with
`Math.Min(4f, 4.5f · MathF.Pow(slope, 0.58f)) · SmoothStep(0.01f, 0.05f, slope)`. That is `MaxAmplitudeM` 4 and a new
`AmplitudeGain` 4.5 / `AmplitudeExponent` 0.58, and `SlopeFlat` becomes 0.01, faded in to 0.05.

Optional: coastal ground (h < ~30 m: smooth rock and skerries) is ~1.4× rougher at the same slope, so multiply by 1.4
there. Cliffs above 45° are not noise-like, so cap the amplitude rather than following the data.

Caveats:
- The car drives on the 1 m tiles along the route, so this changes looks off the route, plus any free drive on coarse
  tiles. Roads are carved, so their grade is unaffected.
- The owner chose 1.2 m for playability earlier. This rule makes 8–20° hillsides visibly lumpier, by 0.6–1.0 m RMS
  instead of ~0.1 m. Bump launches on free drive need watching, so treat this as a taste call with numbers.
- Changing `Detail` invalidates baked tracks again (`TrackBake.Generator`).

## Proposed formats

### GTDM version 2 (cells and far tiles)

```
"GTDM" | u16 version = 2 | u16 n | f32 spacing (m) | f32 quantum (m)            (16 bytes, little endian, as v1)
u8 K | u8 S                                                                     (tap count, fixed-point shift)
K × (i8 dr, i8 dc, i16 w)                                                       (taps: row offset, column offset, weight)
deflate-raw block: n·n zig-zag uvarints, row-major from the south-west sample (as GTND: (r << 1) ^ (r >> 31), 7 bits per
                   byte, low group first, high bit = more)
```

Each value is the height in quanta minus its prediction:
- inside (row ≥ 2, 2 ≤ col ≤ n−3, n ≥ 5): `(Σ w_k · v[row+dr_k, col+dc_k] + 2^(S−1)) >> S`. This is an arithmetic
  (floor) shift on int32.
- elsewhere, the v1 planar rule: first sample 0; first row = left; first column = below; otherwise left + below −
  below-left.

The taps lie in the two rows before or to the left: −2 ≤ dr ≤ 0, |dc| ≤ 2, and dc < 0 when dr = 0. The bake writes
K = 10, S = 6: (0,−1) (−1,0) (−1,−1) (−1,1) (0,−2) (−2,0) (−1,−2) (−1,2) (−2,−1) (−2,1), with per-cell least-squares
weights rounded to 1/64 and summing to 64, so flat ground and sea predict exactly.

The header is 58 bytes. Heights stay ≥ 0 with a 1 m step. Sums stay far inside int32 (|w| < 2^15, h < 2^12, K = 10).

### Far tiles

- `far/<I>_<J>.gtdm`, I = ⌊i / 8⌋, J = ⌊j / 8⌋, covering E ∈ [65536 I, 65536 (I+1)].
- The file is the same GTDM v2 with n = 401, spacing 163.84; sample (r, c) is at E = 65536 I + 163.84 c, N = 65536 J +
  163.84 r. Edges are shared with the neighbouring tiles, as for the cells.
- Heights are the cells' 20.48 m surface, box-averaged over 163.84 m.
- A tile is written when any of its cells has a terrain file. A missing tile is sea, or abroad.
- Optional mid level: `mid/<I>_<J>.gtdm`, the same with n = 801 and spacing 81.92 (27 MB for Norway). Only add it if
  the 163.84 m inner edge shows.
- Manifest: a `far` folder stamp and group, like `dem`.

## What the decoders need

- **Unity `GtdmCell`:**
  - Accept version 2: read K, S and the taps; inflate as today.
  - Then one loop per sample: read the uvarint, un-zig-zag, then predict. Inside, accumulate `w[t] * v[i + off[t]]` with
    `off = dr·n + dc`; elsewhere use the planar rule. The JS version is `decodeGtdm` in the lab's `gtdm2.mjs` (~30
    lines). Keep the v1 path until the bundle is republished.
  - `N` and `Spacing` already come from the header, so the same class reads far tiles.
- **Unity far ring (new):**
  - `BundleSource.FarCell(I, J)` from `far/`, through the GeoCache.
  - One far mesh or heightmap of ~100 km × 100 km around the car (at 163.84 m, 600² samples), drawn under the clipmap.
    Morph it at the clipmap's outer ring. Lakes come from `rally:level`, sea at 0. Push the fog out.
  - WebGL 2 path: a plain mesh in 4 × 4 chunks, rebuilt when the car crosses ~16 km.
- **JS game:**
  - It has no GTDM reader yet (`legacy-js/src` reads GeoTIFF / the WCS). Port `decodeGtdm` with
    `DecompressionStream('deflate-raw')` instead of `zlib`, decoding in a Web Worker.
  - The far ring: a three.js mesh from the 163.84 m grid, or a Martini mesh of it at e ≈ 5–10 m.
- **Bake / verify:**
  - `bake_terrain.decode` reads both versions, so `verify_bundle.py` and `bake_osm.py` work unchanged on v2 cells.
    Python decodes v2 in ~0.1 s per cell, so verifying all 6471 cells takes ~11 min on one core.
  - Republish only `dem/` (and `far/`); the stamps make the games refetch just those folders.

## Done in `bake/bake_terrain.py` (default output unchanged)

- `encode2(h, spacing)` / `decode()` for versions 1 and 2. `--format 2` writes v2 cells (the default stays 1).
- `far_tile(dem, I, J)` and `--far`: builds `far/<I>_<J>.gtdm` (v2, 163.84 m) from `dem/`. It took 129 s for Norway
  (145 tiles, 9.0 MB) on this machine.
- `--self-test` covers:
  - v1 and v2 round trips;
  - tiny grids (n 2–9);
  - sea;
  - a steep grid with multi-byte varints;
  - the far tile of nothing.
- Checked on real data:
  - all 6471 cells v1 → v2 → decode, with exact heights;
  - far tile `1_103` equal to the lab's level;
  - the JS decoder matches the Python one on 40 cells.

## Recommendations, in order

1. **Switch the cells to GTDM v2** (bake `--format 2`, `GtdmCell` v2 path, republish `dem/`): −103 MB (−31 %) for every
   download of the bundle and every cached cell. Effort S. Risk: the decode is ~3× slower, but only ~8 ms per cell, so
   keep it off the main frame.
2. **Far ring from `far/` at 163.84 m** (9 MB for Norway, < 1 MB per view): the skyline of fjords and mountains out to
   50 km. Effort M (Unity ring + morph; JS mesh). Abroad is 0 today, so add a low-res source for Sweden, Finland and
   Russia before relying on it near the border: Copernicus GLO-90 is free with attribution, and ~1 MB at 163.84 m for the
   border strip. Otherwise the ring shows a cliff down to "sea" at the border (e.g. Røros, Finnmark).
3. **Retune `BundleDem.Detail`** with the fitted rule (one-line change of the amplitude), then look at it in the editor
   at 8–20° slopes and drive a free road. Bump `TrackBake.Generator`.
4. Do not ship RTIN meshes. If the JS far ring needs fewer triangles, run Martini at load time (e = 5–10 m).
5. Brotli or zstd only if both games gain a native decoder and GitHub Pages can serve them: ~4 pp more. Not worth it now.
