# Adaptive streaming: a measured start buffer, build-while-driving, smooth frames (2026-11-28)

User: "we would like to build the route as we drive. based on initial area around the start point estimate how much
should be downloaded and prebuilt so that game runs smoothly. But when game is up and running tiles and extensions should
be built while user drives" + "it is important that roads are drawn around the car" + "make game run smoothly!"
(targets while racing at full speed: no frame > 33 ms, p99 < 20 ms, no visible stalls).

## What is there (read 2026-11-28)
- Downloads are effectively all parallel: `TileWorld.Update` dequeues one tile per frame and `OnTileNeeded` is an async
  fetch per tile, so the whole ring (~50 coarse tiles) is requested within a second. The bottleneck while driving is the
  main-thread queue (`results`: ground uploads, then overlays one at a time, `OverlaySteps`) at `WorkBudget` 5 ms/frame.
- Overlays are sorted "roads pending first, then nearest the car" — not along the route; the prefetch path (stage 2500 m
  ahead / next endless sector) sorts behind every ring tile (`PrefetchPenalty`).
- A tile's roads show only when every wanted neighbour has drawn roads (`RoadRegions.Showable`): the route needs a
  3-tile-wide corridor drawn.
- Loading waits for a fixed start area: start tile ground, roads of tiles within 1000 m (≤ 20 s), start tile shown (≤ 15 s);
  then route, car, Intro. No measurement of rates; nothing checks the road ahead while driving.

## Model (keep it simple)
- Rates measured live (`StreamRates`, pure C#): per data type the latency of each answer (DTM 8 m, DTM 1 m, Overpass road
  region, other overlays); streaming main-thread work per frame; coarse tiles whose roads got shown → work per tile `W` (ms)
  and wall time per tile; frame time without the streaming work (render). Warm cache: latencies are tiny, `W` dominates.
- While driving the stream gets `b` ms of a `f` ms frame (WorkBudget's racing rule) → build time per tile
  `Tb = W·f/b`; download interval `Td` (≈ latency / parallel lanes); tile interval `T = max(Tb, Td)`; route metres per tile `Lt`
  (the route's own tiles, ×3 for the corridor Showable needs → measured from the route itself) → `R = Lt / T` m/s.
- Speed profile `V(s)`: min(car top speed, cap by surface / width where the road is known), stage line ahead (endless: the
  known sectors, free drive: a straight line at top speed over a horizon).
- Minimum lead `Lmin = V·(latency + Tb) + margin` (the next tile must be readied before the car reaches it).
- Start buffer `B = max over s of [ min(L, s + Lmin(s)) − R·t(s) ]`, `t(s) = ∫ ds/V` (frontier B + R·t must stay ≥ car + Lmin
  over the stage or the horizon), clamped to [Lmin, stage length]. Pure function `StartBuffer.Estimate` + EditMode tests.

## Steps
- [x] Survey tool `-previewStream` (editor only): time to start screen, START ENGINE at once, glide 200 km/h along the
      line 120 s; per frame ready distance ahead (ground, roads shown), tiles within 300 m of the car without roads,
      near-misses (< 300 m), frame p50/p95/p99/max + 10 worst frames with FrameProbe sections. (`FrameProbe.SpikeMs` settable.)
- [x] Baseline runs at HEAD: Drammen and Lillehammer endless (`?seed=1;lat,lon`), editor.
- [x] `StartBuffer` pure estimator + EditMode tests (R ≥ V → Lmin; R < V → deficit; stage end clamps; zero rate; profile).
- [x] `StreamRates` measurement (downloads per type, work per tile, render ms) + EditMode test of its arithmetic.
- [x] Loading: after the route exists, wait for the buffer (route tiles within B with ground + roads shown, and the tiles
      around the car) instead of nothing; LOG bar "START 1.8 km ahead · 64%"; keep the route-choice waits only where the route
      needs them.
- [x] Priority while driving: coarse tiles under the route (and their corridor) by distance along the route instead of
      behind the ring; overlays: around the car → route corridor by route distance → rest by distance.
- [x] Behind: ready distance < Lmin → streaming budget raised (logged once per episode); ready distance < hold distance
      (the car would reach unready road within ~2 s) → "LOADING AHEAD" hold (car frozen, clock paused), logged with why.
- [x] Smoothness: from the baseline worst frames, fix the dominating source(s) surgically, measured before/after.
- [x] After runs (same surveys), EditMode + PlayMode in the clone, WebDev build check in Chrome (own port) if possible.
- [x] Docs drafts (CHANGES, ARCHITECTURE section + mermaid, README help for the LOG bar, lessons), patch + new files in land/.

## Deviations found while doing it
- The editor's GPU carve is not what WebGL 2 runs: every survey uses `-previewNoCompute` (the CPU carve, as WebGL 2) and
  `-releaseCodeOptimization`. The GPU was ~87 % busy with another process (Chrome) during all runs.
- The survey's line position: `route.Nearest` jumps where an endless line comes back on itself; the glide's own s is used.
- Work per tile: "work between two tiles done" counted the whole ring's work for the first tile (44 s/tile). Now only the
  work on the way to drawn roads (ground, overlay steps before the roads are drawn, carves) is counted, averaged over the
  last 8 tiles with drawn roads.
- The car is placed after the buffer is met (the loading view stays over the pin; LoadingViewTests).
- Smoothness: the spikes were the CPU carve of a coarse tile (120–570 ms, one step), placing a town tile's signs
  (zone speed asked for every plate: 0.3–0.7 s), the sign mesh of a town tile (0.2–0.5 s, built again on every reseat),
  the splat (170–280 ms). Carve in bands, zone speed only for zone plates, sign mesh in steps, splat in two steps.

## Review
Editor, `PreviewShots -previewStream -releaseCodeOptimization -previewNoCompute`, live data on a warm cache, endless `?seed=1`, START ENGINE at once,
glide at 200 km/h for 120 s. The GPU was ~87 % busy with another process throughout.

| | Drammen before | Drammen after | Lillehammer before | Lillehammer after |
|---|---|---|---|---|
| start screen after play | 38.1 s | 52.8 s | 38.1 s | 34.9 s |
| frames on undrawn road / near-misses (< 300 m) | 91 / 1 | 0 / 0 | 0 / 0 | 0 / 0 |
| frames p50 / p95 / p99 / max (ms) | 9.4 / 63 / 333 / 930 | 8.4 / 13 / 50 / 216 | 9.1 / 26 / 219 / 1028 | 8.0 / 14 / 76 / 213 |
| frames > 33 ms / > 50 ms | 388 / 336 of 5 740 | 314 / 120 of 12 316 | 350 / 291 of 7 508 | 315 / 205 of 11 796 |
| behind episodes / holds | – | 0 / 0 | – | 0 / 0 |

Not met: the targets of no frame > 33 ms and p99 < 20 ms (editor). What is left over 33 ms is sign face painting (Drammen 195 of 314
frames; the editor paints ~20× slower than IL2CPP), the splat build (60–130 ms), verge cells, carve bands in towns (12–30 ms), and the overlay road
steps. WebDev build: built, boots in Chrome, LOG bar shows `START x km ahead · n%`. The tab was hidden and throttled, so no
WebGL frame numbers. EditMode 513/513, PlayMode 37/37.
