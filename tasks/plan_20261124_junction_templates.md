# Junction templates: one parametric piece per junction (2026-11-24)

_Updated 2026-11-24. Base: d60858b (crossings close-out). Owner request: "make various templated, smooth transitions at crossings, not
use bent road segments. X, T junctions etc parameterized by angles and widths so they can fit at junctions."_

## 1. Where we are
- **Priority T/X** (≈ 78 % of nodes): the main road's ribbon runs through; each side arm is cut at a set-back past its two fillets and a
  **mouth polygon** (`MouthPolygon`) fills between the cut and the main road's edge. This is already a template parameterised by the arm
  angles, the widths and the per-corner norm radii, and every seam is shared exactly (cut station, main tangent stations).
- **Crossing** (no through pair): every arm cut, one polygon (`CrossPolygon`) fills the node — the N-arm generator already exists.
- **Everything else is drawn by bending/overlaying ribbons** (the "under" mode of the P4/P6 round + depth layers): merges (785 in
  Lillehammer), clusters (339), Priority nodes whose mouths could not be cut (≈ 400), Crossings that could not be cut, roundabout
  entries that fail. These are the ones that look like bent road segments; Drammen w08 (two dual carriageways crossing) is the worst.

## 2. Design

### 2.1 The piece
One `JunctionPiece` per node (per cluster, §2.5), built from its arms:

| arm parameter | from |
|---|---|
| heading at the node, tangent at the cut | `JunctionArm.Dir`, the arm's walk (`WalkOut`) |
| half width, lanes, paved | `RoadPolyline.Lanes`, `Paved` |
| class, through/priority, one-way, speed | `RoadGraph.ClassOf`, `Classify`, `Oneway`, `KmhOf` |
| end height | the arm's cut station (`RowsAt`) |

Output, one mesh owned by the node's tile:
- the carriageway polygon: per pair of neighbouring arms (by angle) a kerb **arc of the per-corner norm radius** (`KerbRadius`, the largest
  that fits, per corner), a straight kerb where two arms open past 170°, the arms' cut seams;
- the kerb → shoulder → skirt rings outside the kerbs (as now);
- markings inside: edge lines along the kerbs (as now); on a **priority** piece the main road's centre line and edge lines through it
  (dashed 2/2 across a public side arm, solid past an access) and give-way / stop lines on the side arms; none inside an equal crossing
  (N302 §7.1 rule 1);
- its height surface: the seam heights (exact, shared with the ribbons) and the kerb heights between, ear-clipped (as now); a least-squares
  plane through the arm end heights is the check (residual > 0.3 m: height step → fallback). The triangles are the car's ground and the
  kerbs are carved (P3: `JunctionPatch`, `IJunctionSurfaces`).

### 2.2 Set-back and cuts
Each arm, **including the through arms of a priority piece**, ends at a square cut at `max(tangent points of its two corners) + 0.25 m`,
at least its half width + 1 m (≥ ~ one road width over the pair). Inside the set-back the arm's own walk rows are used (they follow the
arm's bends, so no straightening is needed; a cut beyond `MaxTrim` 25 m fails the template). The ribbon ends on the cut station, whose
rows are the piece's seam vertices (same positions, heights; the ribbon's UVs at the seam are its own, the piece's marking coordinates
continue them: §2.3).

### 2.3 Markings on a priority piece
The ear-clipped piece has few interior vertices, so per-vertex give-way coordinates of two side arms would interpolate across the main
carriageway. Instead:
- the piece's surface carries kerb-relative UVs only (edge lines along kerbs, as now);
- a **marking overlay** on the main carriageway between the two through cuts: the main road's stations there, rows on its carriageway
  edges, heights from the piece's own triangles (+5 mm), ribbon UVs (centre-line code and along coordinate continuous with the ribbon
  outside; UV2 mouths over the side arms: dashed / solid / broken), one depth layer over the piece;
- a **give-way quad** per side arm that gives way (the `GiveWayQuad` of the close-out round, heights from the piece).
This keeps the shader's two marking paths (ribbon, junction) unchanged.

### 2.4 Templates
All from the N-arm generator unless noted:
- **T / X / Y / N-way, priority or equal** — the generator; priority adds the overlay and the give-way quads.
- **Merge / diverge** (< 32°): a taper piece — the slip road's outer edge joins the main road's edge along a long arc (radius from the
  angle and the nose distance), the inner edges meet at the nose, the gore is a kerbed triangle with the V of edge lines; set-back = the
  nose + margin (up to 120 m).
- **Roundabout**: the ring stays a ribbon (fitted circle, P5); each entry/exit is a priority piece on the ring (the generator with the
  ring as through pair). Flared entries = the norm entry radius (12 m) per corner.
- **Clusters** (§2.5): one compound piece.

### 2.5 Clusters
Two junction nodes are one cluster when they are joined by a way shorter than the sum of their set-backs (≈ 2 × 12 m, capped at 30 m):
dual carriageways, split roundabout entries, dog-legs. The compound piece's arms are the external ways (every arm not on a joining way);
the joining ways are inside the piece and not drawn. The outline: arms by angle around the cluster's centroid, corners between
neighbours as for one node; a **median** (the area enclosed by joining ways that is not carriageway, e.g. between two carriageways of a dual
road) becomes a hole with a kerbed island ring when it is wider than 2 m, else paved. Heights as §2.1. Acceptance: Drammen w08.

### 2.6 Fallbacks
Kept only where a piece cannot be built: a height step > 0.3 m (plane residual), bridges/tunnels/galleries within reach, a non-simple
piece, a cut past `MaxTrim`. Fallback draws as today (under-mode + depth layers). Counted in the survey by reason.

### 2.7 Deletions (when the templates cover their cases)
`Mouths` / `EndsOnOtherRoads` flared old mouths and `MouthKeep` (once nothing falls back to them), `MergeMouth` / `EdgeOnlyMode` (merges
become taper pieces), the cover depth (UV3.y) and its Near lists (no shoulders on other carriageways once overlaps are pieces), the
mouth search per station. Depth layers stay for the fallbacks only.

## 3. Phases
- [x] **P1 – the N-arm piece for every node that today runs "under"** (2026-11-24, see Review) (Priority nodes whose mouths cannot be cut, equal crossings that
  cannot be cut, Crossings in a cluster): per-corner radii in the generator, set-back minimum, the piece for priority nodes with the
  marking overlay and give-way quads, survey kind `Piece`. Priority T/X that cut cleanly keep their mouth polygons (see §4).
  Interim note: Drammen t_junction_main, x_four, w08 before/after.
- [x] **P2 – merges as taper pieces** (gore, V lines) (2026-11-24, round 3; `MergeMouth` / `EdgeOnlyMode` kept for fallbacks).
- [x] **P3 – clusters as compound pieces** (Drammen w08) (2026-11-24; butt arms kept for groups whose piece fails).
- [ ] **P4 – roundabout entries as pieces**, the ring a ribbon.
- [ ] **P5 – deletions** (cover depth, old mouths for anything but fallbacks), perf (target ≤ pre-P2 52 / 48 ms top-8).
- [ ] Docs, lessons, suites, WebDev.

## 4. A deviation to agree on
Cutting the main road of a priority T/X that already cuts cleanly (≈ 78 % of nodes) and redrawing the same carriageway as part of the
piece changes nothing visible (the mouth polygon already owns the side road's area, seams are exact by construction) and costs build
time. P1 therefore keeps those as they are and uses the full piece where the mouth template fails; the main road is cut wherever a
piece is built. If the owner wants every node as a full piece anyway, it is a switch in `PlanJunctions` once the overlay exists.

## 5. Tests and survey
- EditMode: an X of equal roads (one piece, no marking inside), a T whose side mouths overlap (driveways 4 m apart) as one priority piece
  with the centre line through and a give-way line on the public arm; seams closed (no gap / overlap at the cuts); the piece is the car's
  ground; a cluster of two nodes 8 m apart as one piece (P3); a 20° merge as a taper with the V (P2).
- Survey: kinds Priority / Piece / Crossing / Merge / Fallback with reasons; z-fight, gaps, joints as before; the acceptance spots
  (Drammen w08, t_junction_main, x_four, ring_entry; Lillehammer w00, w04, w16 and the trunk roundabout; the 20 worst per town), top-down
  and driver's eye.

## Review (2026-11-24, after d60858b)
**Done.** P1: the N-arm generator with per-corner radii and the set-back minimum, used for priority nodes whose mouths fail (default) or
for all (`AllPieces`); priority pieces get the main road's markings as an overlay (3 cm over the piece, sampled every 2.5 m) and give-way
quads 0.6 m inside the kerbs up to the cut. P3: clusters as compound pieces (`PlanClusters`, `PlanCompound`; straight kerbs where
neighbouring arms' edges do not meet). Pieces whose cut stretch overlaps another junction's go back to the mouth template
(`ResolvePieceOverlaps`; found from a dump of the live meshes: three neighbouring pieces stacked).

**Measured both settings** (Drammen, live; Lillehammer similar):
| | pieces where mouths fail (default) | all pieces |
|---|---|---|
| same-layer z-fight per junction | 0.81 m² | 0.80 m² |
| z-fight mouths | 688 | 819 |
| build total top-8 (Lillehammer / Drammen) | 118.9 / 105.8 ms | 146.9 / 132.2 ms |
| worst frame step (Lillehammer / Drammen) | 75.6 / 63.5 ms | 100.7 / 88.2 ms |
**Recommendation: default (pieces where mouths fail + compound clusters)** until the build is split over more frames: all pieces gives
the cleanest T/X (the main road's markings run on, kerb lines curve into the side road) but costs +28 ms and breaks the frame budget
(planning every node's full piece: ~2.2 s per corpus pass against ~1.6). Neither setting meets the frame budget (62 ms) yet.

**Survey** (HEAD a14cf4e → now, default): z-fight mouths 3295 → 596 / 3564 → 685 / 325 → 43 / 159 → 21; fallback 23.1 → 0.5 % /
19.4 → 0.7 / 14.1 → 0.1 / 21.1 → 1.3; clean junctions 2781 → 2882 / 4279 → 4364 / 651 → 662 / 248 → 252; joint gaps 67 → 60 /
139 → 166 / 20 → 20 / 6 → 10. Kinds (Lillehammer): Priority 5 586, Piece 843 (704 in clusters), Merge 1 069, Crossing 42, Fallback 38.

**Open.** P2 merges as taper pieces and P4 roundabout entries as pieces not done; compound pieces carry no markings (w08, x_four, w04
are clean but plain: no centre line through, no give-way), and straight kerbs between far-apart arms can pave too much (Lillehammer w04);
overlapping dual carriageways (halves closer than their drawn widths) fail the compound and stay "under"; the deletions of §2.7 not done;
build time up ~15 ms over d60858b (clusters, converted pieces, decals) and the worst frame step over budget.

## Review round 2 (2026-11-24, after 4aa8163)
**Done.** Clusters: a piece per node with the joining ways cut at their middle (shared seam, `PlanMembers`, `NodePlan.CutAt`), markings
kept (overlay, give-way; none on joining arms); the compound piece only where those do not fit, with straight kerbs only across a median
between parallel halves. Build in time-budgeted steps (`BuildSteps` → `PlanIt` / `PlanJunctionsIt` / `MakeMeshIt`, `StepMs` 10 ms) with a
per-build `Scratch` swapped in per step.

**Measured.** Worst step (corpus top-8) Lillehammer 27.3 ms, Drammen 21.5 ms (d60858b: 58.6) — met. Total top-8: default 123.5 / 110.0 ms,
all pieces 142.5 / 127.4 ms (d60858b 103) — **not met**; all pieces therefore not the default, and P5 not done. Survey (a14cf4e → now):
z-fight mouths 3295 → 610 / 3564 → 650 / 325 → 40 / 159 → 15; fallback 0.5 / 0.7 / 0.1 / 1.3 %; joint gaps 67 → 60 / 139 → 164 /
20 → 20 / 6 → 10.

**Acceptance shots** (tasks: scratchpad r7/acceptance_*.png): x_four and Lillehammer w04 now read as junctions with their markings (no
paved hull); Drammen w08 is still the compound plaza (its nodes' corners do not fit in half of the short joining ways), the grass wedges at
w08 (left) and w16 are still there; P2 merges not done; Drammen joint gaps still +25.

## Review round 3 (2026-11-24, after d1b8eea)
**Done.** Cluster corners that do not fit in half a short joining way (even sharp) get a straight kerb between the two cuts (a median's nose)
and the joining ways' ribbons stay drawn under the pieces (one layer down): Drammen w08 reads as a dual-carriageway crossing (kerbed median
islands, each carriageway's lines). The one-polygon compound piece is deleted. P2: taper pieces for merges (sharp corner at the nose, arms
cut out to it, ≤ 60 m). One overlap pass for the tried pieces (it was per node: quadratic, a 60 ms block).

**Measured.** Worst step (corpus top-8) 16.8 / 17.1 ms (Lillehammer / Drammen); total 116.1 / 105.1 ms (d60858b 103). All pieces: worst
step 20.4 / 18.3 ms, total 140.0 / 127.3 ms; it looks equal or slightly better (t_junction_main: kerb lines into the side road) but is
**not the default**: with it 28 World tests fail — most count the marking overlay as a second surface (to migrate), one is a real
mismatch (RibbonGroundTests: the car's ground 20 cm over the drawn surface at a crossing). P5 not done (fallbacks still use the mouth
template and the under mode).

**Survey** (a14cf4e → now): z-fight mouths 3295 → 795 / 3564 → 869 / 325 → 60 / 159 → 32 (up from round 2's 610 / 650 / 40 / 15:
the taper pieces and chamfers add overlap; not yet analysed); same-layer z-fight per junction 1.04 / 0.99 / 0.71 / 0.53 m² (round 2:
0.77 / 0.74 / 0.45 / 0.28); fallback 0.5 / 0.7 / 0.1 / 1.3 %; joint gaps 67 → 60 / 139 → 161 / 20 → 20 / 6 → 10.

**Open.** x_four's east side (an 8 m joining way to a split into one-way branches: corners there sharp, shoulders protruding — the
"slab"); the grass wedges at w16 and w08 (left) and the grey-green ones at w04 not addressed; the z-fight increase of this round; Drammen
joint gaps +22; all pieces as default and P5.

