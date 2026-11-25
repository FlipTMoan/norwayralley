# Bézier junctions: one smooth patch per junction (2026-11-24)

_Updated 2026-11-24. Base: 72695eb (junction templates round 3). Owner request: "The crossings should be created as simple 3d bezier
surfaces, with road-markings etc smoothly drawn around corners etc"._

## 1. Why
Junction pieces today are flat **ear-clipped polygons** (kerb ring + 1 m inner ring + ear clipping) with circular fillets. Their markings
come from a **decal overlay** (the main road's carriageway re-drawn 3 cm over the piece, sampled every 2.5 m) and **give-way quads**; nodes
whose piece fails use the **mouth template** (the main ribbon runs through, the side road's mouth polygon sits on its edge), merges and
failed mouths run **under** the main road (EdgeOnlyMode, cover depth, depth layers). Consequences: non-planar slivers from ear clipping,
same-layer z-fight (~1 m² per junction), decals that sink into creases, many code paths, a car ground that is not what is drawn (the
RibbonGroundTests 20 cm), ~1 900 lines in `RibbonMesh.Junctions.cs`.

## 2. Design

### 2.1 Boundary (per junction, arms in counter-clockwise order)
- **Mouths**: every arm ends at a square cut at its set-back (`PlanCrossing` as now: past both corners' tangent points + 0.25 m, at least
  half + 1 m; a cluster's joining way at the middle of its stretch; tapers up to 60 m). The cut station's rows are the seam, shared exactly
  with the arm's ribbon.
- **Chains**: between arm k's left cut point L_k and arm k+1's right cut point R_{k+1}: the arm's own edge (walk rows) to the tangent point,
  the **corner curve**, the next arm's edge out to its cut.
- **Corner curve** = one cubic Bézier from T_A (on A's edge, heading in) to T_B (on B's edge, heading out), tangent to both edges, its
  ends where the norm radius circle (`RoadMarkings.KerbRadius`, the 2R-R-3R single-arc equivalent; `ArmCorner` finds them) touches.
  Handles h = α·(4/3)·tan(θ/4)·R (θ the turn). α = 1 is the circle; we use α = 1.15: the curvature is lower at the ends and higher in
  the middle (≈ 1.7 R at the ends, 0.8 R in the middle at 90°), the character of the 2R-R-3R compound without moving the tangent points.
- **Gap > 170°** (the far side of a T): a Bézier L_k → R_{k+1} tangent to both edges (handles chord / 3): follows a bending main road.
- **Sharp corners** (r = 0: taper noses, corners that do not fit): the apex point; the shoulder ring fans round it.
- **Merges / diverges**: the corner between a slip road and its main road under 32° is the sharp nose (gore); arms cut out past it
  (taper, ≤ 60 m): a long thin patch.
- **Clusters / medians**: a piece per node with the joining ways cut at their middle (shared seam, `PlanMembers`); a median between two
  carriageways is the outside of the two pieces, its noses are the corner curves (or sharp corners) of the pieces next to it. This is the
  "island noses as holes" of the request realised without holes in one patch: each node keeps its own frame for markings, and the patch
  topology stays a disc.

### 2.2 Surface: a fan of Coons patches
- Corner midpoints M_k (the Bézier at t = ½, the apex of a sharp corner, the middle of a straight chain) and a centre O (the node;
  the mean of the M_k and cut centres when the node does not see every sector) split the region into one **sector per arm**: bottom = the
  cut R_k → L_k, sides = half chains R_k → M_{k−1} and L_k → M_k, top = the two **spokes** M_{k−1} → O → M_k.
- Each sector is a **bilinearly blended Coons patch** P(u, v) = (1−v)B(u) + vT(u) + (1−u)D0(v) + uD1(v) − bilinear(corners), sampled on a
  regular (nu + 1) × (nv + 1) parameter grid: columns at the kerb, **1 m in from each kerb** (the kerb line at 0.35 m is interpolated from
  an exact distance), then ~4 m steps to the spoke (the same column fractions on every spoke: shared vertices); rows evenly by a
  curvature-weighted kerb measure (length + 4 m per radian turned: a corner every ~1 m, a straight kerb every ~2 m). Sizes were cut from
  ~370 to ~190 vertices per junction for the build budget.
  Boundary rows/columns are written from the same arrays the neighbours use (spokes, chain samples, cut rows): watertight bit for bit.
  Two triangles per cell, never ear clipping. A folded cell (signed area ≤ 0) → retry with the other centre → fail (fallback).
- **Heights**: h(p) = Σ w_k H_k(p) / Σ w_k with H_k the arm's ribbon plane at its cut
  (H_k(p) = Y_cut + g_k · (p − C_k)·T_k: Y_cut the carriageway surface at the cut (lift included; the ribbon is flat across), g_k its
  grade outward, T_k ⟂ the cut) and w_k = 1 / d_k(p)³, d_k the distance to the cut segment (Shepard, power 3). On cut k, h = H_k (same
  height as the ribbon); w_j / w_k = O(d_k³) so ∇h = ∇H_k there: **C¹ (hence G1) with every ribbon at its mouth, longitudinally and across**
  (the ribbon has no cross-slope; no banking added). Cut vertices take the cut rows' heights exactly. Power 2 was tried first: C¹ in
  theory, but the first ~2 m facet next to a cut was 0.5 % off the ribbon's grade; power 3 flattens the blend next to the cut.
- **Through road** (a priority piece): its two arms are replaced by one term H_T: the cubic Hermite profile along the through Bézier from
  cut A's height and grade to cut B's, level across, weighted 1 / dist(p, its carriageway band)³ (inside the band it *is* the surface).
  Without it the main road's planes (6 % along, level across) averaged with the side road's (level across *it*) and the main road's grade
  wobbled 4–8 % inside the junction; with it the main road keeps its grade exactly and the side road ramps onto it (the vertical transition
  a level-across main road forces).
- **One height function**: the grid vertices are h; the car's ground (`JunctionPatch` triangles, `JunctionSurfaceAt`) is the emitted
  triangles themselves; the carve's kerb lines are the chain samples with h. Drawn = driven by construction.
- **Height step**: nodes whose arms differ by > 0.3 m at the node are Fallback already (`RoadJunctions.Classify`).

### 2.3 Markings drawn in the patch's own coordinates (no decals)
Per vertex (Rally/Road junction path, UV1.y < 0):
| channel | meaning |
|---|---|
| UV0.x | metres inside the nearest kerb (0 on it, −1.5 shoulder edge, −2 skirt): kerb edge lines at 0.35 follow the Béziers |
| UV0.y | the **through road's along coordinate** (ribbon v, continued by arc length on the through Bézier: dash phase continuous) |
| UV1.x | half + 16 × code: bits 0–1 give-way / stop, 2 wide lines, 3 full width, 4–5 the through centre-line pattern, 6–7 / 8–9 the edge-line mode across mouths on the left / right of the through road |
| UV1.y | −1 − \|m\|: m = (along − mouth centre) / half length of the mouth span on the vertex's side (the through edge line takes the mode where \|m\| < 1) |
| UV2 | give-way coordinates (g, x) of the sector's side arm (as before) |
| UV3.y | **a** = signed metres from the through road's centre Bézier (99: none) |
- Priority road: a cubic Bézier from cut A's centre to cut B's centre tangent to both ribbons; the centre line (pattern from the ribbon,
  N302 by speed) at a = 0, the edge lines at |a| = half − 0.35 **only inside the mouth spans** (dashed 2/2 across public side roads, solid
  across accesses: N302 §7.1), elsewhere the kerb line is the edge line.
- Dash phase: along = ribbon v at cut A, by arc length to the node, then in B's frame (both ends of a way sit on a dash centre:
  `AlongScale`), so the pattern is continuous at both seams.
- Give-way triangles / stop lines at the mouths (UV2 per side-arm sector; spoke vertices are duplicated per sector so each sector keeps
  its code). Equal crossings: kerb lines only (N302 §7.1 rule 1).
- **Why no z-fight**: the markings are the patch's own fragments (procedural in Rally/Road from per-vertex coordinates), not a second
  surface: nothing to order. The decal overlay, its 3 cm lift and its depth layer go.

### 2.4 Shoulders and kerbs
A ring per chain: kerb → shoulder (1.5 m out along the chain's outward normal, 6 cm down) → skirt (0.5 m, 0.55 m down); its end
vertices are the cut rows (shoulder, skirt) so it joins the arms' shoulders exactly; it fans round sharp corners.

### 2.5 One code path
(As built.) `PlanJunctionsIt`: every non-Fallback node (and the "beyond reach" neighbours, for consistent shared cuts) → `PlanCrossing`
(geometry and checks only) → `SharedCuts` (≤ 3 rounds) → nodes still overlapping Fallback → the owner re-runs `PlanCrossing` with
`write: true` (each patch written once; walks and corner fits are cached per node). An arm's cut is also capped 0.5 m short of its run's end
(a way that ends, or goes on as another run); where no corner fits even sharp, a straight kerb (a median's nose); two arms under 32° apart
anywhere make a taper (sharp nose). The old cluster machinery (`Butt`, `Under`, `PlanClusters`, `PlanMembers`, `KeepDrawn`) is replaced by
the shared cuts. A patch is drawn one depth layer over every run under its box (a driveway's old flared mouth ending in it).
- `PlanCrossing` + the patch for every junction kind: T/X/Y/N (priority or equal), tapers, roundabout entries (the ring is the through
  pair), cluster members. Priority nodes are always pieces (`AllPieces` goes).
- Nodes whose pieces overlap along a shared run (driveways a few metres apart) are planned as members with a shared cut at the middle
  (as clusters); still failing → Fallback ("pieces overlap").
- Fallback (old Covered mouths, depth layers): bridges/tunnels, height steps, and what still fails (counted by reason).

### 2.6 Deleted
Mouth template (`PlanNode`, `SideArm`, `PlanMouth`, `MouthCorner`, `MouthPolygon`, `RunsAlong`), `MergeMouth` / EdgeOnlyMode / converted
"under" arms, `PieceDecals` / `GiveWayQuad` / decal helpers, `FinishPolygon` / `EarClip` / `ArcKerb` (piece path), main-road `Gaps` /
`Inserts`, `JunctionKind.Piece`, `AllPieces`. Kept: depth layers and cover depth for what is not a junction (roads lying along each
other, fallbacks).

## 3. Phases
- [x] P0 plan (this file).
- [x] P1 the patch builder (`RibbonMesh.Patch.cs`) in `PlanCrossing`; shader junction path (through lines, modes); synthetic T / X / Y /
  merge / dual-carriageway dumps rendered offline.
- [x] P2 interim notes to main (two; second after the coordinator's review).
- [x] P3 every priority node a piece, overlap → shared cuts; deletions.
- [~] P4 survey, perf, iterate; tests (done in the clone); docs drafted; **not landed** (coordinator's decision pending): no copy into the
  shared tree, no WebDev rebuild.

## 4. Tests
- G1 at mouths: finite-difference slope of the car's ground across the cut (inside vs outside) within 1 %; heights equal at the seam.
- HeightAt = drawn mesh at every patch vertex and cell centre (≤ 1 mm) with the surfaces registered (RibbonGroundTests registers them as
  GameController does; its junction bound tightened).
- No holes / no same-surface overlap: sample grid over the junction, exactly one surface everywhere on the carriageway.
- Markings continuous across the mouth: the edge line / centre line coordinates (a, along) equal the ribbon's (across, along) at the cut.
- Dash phase continuity: along at both cuts ≡ the ribbon's (mod the 12 m pattern).

## 5. Acceptance
Spots: Drammen w08, t_junction_main, x_four, ring_entry; Lillehammer w00, w04, w16, w19 (trunk roundabout), merge; the 20 worst per town.
Sheets a14cf4e | 72695eb | new (top-down, driver's eye). Survey: z-fight, holes, joint gaps, fallback rate, give-way lines vs 72695eb.
Perf: worst frame step ≤ 20 ms, total per busy tile ≤ ~116 ms.

## Review (2026-11-25)
**State.** Built and iterated in a private clone (`scratchpad/bezier/clone`), **not landed** in the shared tree (coordinator: leave it in
the clone pending the user's decision). Clone: EditMode 476/476, PlayMode 37/37. Doc sections drafted in `scratchpad/bezier/docs_draft`.
`RibbonMesh.Junctions.cs` 1 902 → 615 lines + `RibbonMesh.Patch.cs` 917 (−370 net).

**Done.** Bézier kerbs (handles 1.15 × circle), Coons sectors on a grid with ring fallbacks for folded sectors, Shepard (power 3) +
through-road Hermite heights (C¹ at every cut; tests: G1 at the seams, HeightAt = drawn ≤ 1 mm, one surface, markings and dash phase
continuous), markings in the patch's own coordinates measured on the ribbons' centre line (bridged by a cubic at the node), road shading
(tracks, oil, repairs) in the patch, shoulder ring with cover clips (other roads, own carriageway, earlier chain), tapers under 50°,
shared cuts for neighbours (replacing clusters), one-pass write, a patch one layer over every run under it. Deleted: mouth template,
MergeMouth / EdgeOnlyMode, under arms, decals / GiveWayQuad, FinishPolygon / EarClip, cluster Butt / Under / PlanMembers, Piece kind,
AllPieces. Kept: depth layers and cover depth (still used by runs lying along each other and by fallbacks).

**Survey** (72695eb → new; Drammen / Lillehammer): mean overlap per junction 24.9 → 7.2 / 26.5 → 7.3 m²; mean same-layer z-fight 0.99 →
0.90 / 1.04 → 1.04 m²; junctions with z-fight ≥ 0.5 m² 2 938 → 3 957 / 2 981 → 3 889; mouths z-fight 869 → 3 316 / 795 → 2 864; holes
1.70 → 1.70 / 2.86 → 3.02 m²; joint gaps 161 → 174 / 60 → 64; fallback 0.7 → 3.4 % / 0.5 → 4.9 %; give-way lines 85/101 → 85/113 /
34/47 → 43/53; tiles disagreeing 174 → 362 / 144 → 331.
**Perf** (corpus top-8): total 105.1 → 207.0 ms (Drammen), 116.1 → 234.3 ms (Lillehammer); worst step 17.1 → 24.5 / 16.8 → 26.1 ms.
**Not met.**
- Perf, on both the total and the worst step.
- Mouth z-fight, mostly the patch's own shoulder ring.
- Fallbacks: dense ramp clusters whose shared cuts cross. These need a compound patch per cluster, and they lose their give-way lines
  (Lillehammer w00, w04, w16).
- Lillehammer w00 regressed.
- The grass hole at Drammen w08.
- The ring_entry split entry (folds).
- A residual centre-line mismatch in the live game at t_junction_main / x_four. The speed-zone path is ruled out by construction:
  both use KmhOf with the same zone function in one build. The diagonal through line was fixed.
