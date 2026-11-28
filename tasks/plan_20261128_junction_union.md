# Junction clusters as one merged surface (union) — plan 2026-11-28

Base: 489c09b. Concept: §6 of Unity_Road_Generation_Plan.md (union/repair of the outline, triangulation with holes, mouths fixed
to the ribbon cross-sections, interior heights fitted, markings continued).

## Problem
Junction clusters (split carriageways, ramp clusters, Lillehammer Brufoss gate w04, Drammen ring_entry, w08) are drawn as pieces,
mouths, under-drawn arms and ribbons that overlap; depth layers (UV3.x, `AssignLayers`) and gap paving (`RibbonMesh.Gaps.cs`) hide it.
The car's ground (first junction patch hit) and the drawn top surface differ where they overlap: PreviewShots |ribbon − car| > 5 cm
went 119 → 319 (Drammen), 693 → 1084 (Lillehammer) in 489c09b.

## Design (one new build step after the existing planning; the existing templates stay the inputs)
1. **Clusters** (`RibbonMesh.Union.cs`): conflicts = two drawn carriageways of different runs overlapping (> 0.2 m) or closer than
   `GapPave` side by side, near (≤ 40 m) a non-Fallback junction node; plus every node of a `PlanClusters` group, every node with
   under-drawn (merge / converted / UnderAll) arms and every piece's KeepDrawn ways. Union-find over nodes ↔ conflicts.
2. **Absorbed stretches**: per run, the hull of its conflicting segments and its member nodes' cut stretches, extended along the run
   until its carriageway is ≥ `rc` + 0.3 m clear of every other footprint of the cluster (≤ 40 m more); a stretch reaching a run end
   that another run continues pulls that run in. No bridge / tunnel / portal sample in a stretch (else the cluster is left as it is).
   Cuts at the ends: `RowsAt` cross-sections (the ribbon ends exactly there).
3. **Outline** (Clipper2 2.0.1, `Assets/ThirdParty/Clipper2`, mm integer coordinates): union of the stretches' carriageway polygons
   and the member nodes' piece / mouth polygons (their kerb outlines: norm fillets kept); closing with `rc` = GapPave/2 = 1.5 m
   (gaps < 3 m paved as today, island noses rounded); holes < 6 m² filled; simplified (1 cm). Every cut edge must come out as one
   edge between its two exact corner points (snapped, < 1 mm), else the cluster falls back.
4. **Triangulation** (`PolyTriangulator.cs`, own code, no dependency): band = outline minus its 1 m inset (inset reaching across the
   cut edges), core = the inset; ear clipping with hole bridging, Lawson flips to Delaunay, interior edges split to ≤ 5 m; outline
   edges split to ≤ 4 m first; band/core boundary vertices made identical (conformed). Triangles face up (checked).
5. **Heights**: cut-edge vertices exactly the ribbon's rows (linear along the cut); every other vertex from the cluster's runs
   (fitted network heights, RoadNetwork/NetworkFit): per run the surface height at the point (graded Y at its projection + lift),
   weighted by exp(inside / 0.5 m). The car's ground = these triangles (one `JunctionPatch` per cluster, kerbs for the carve).
6. **UVs / markings**: base vertices as junction polygons (UV1.y < 0): UV0.x = metres inside the kerb (kerb = outline minus cut
   edges; 0..1 band, so the edge line follows every kerb and island), half and line width of the nearest run. Overlays (one layer up,
   3 cm over the base): (a) each through run's carriageway over its absorbed stretch with the ribbon's own UVs (centre line, edge
   lines; the edge line dashed — solid past an access — where the paved outline goes on past its edge, found geometrically);
   (b) give-way / stop quads for the side arms of member nodes that give way (codes as `PieceDecals`).
   Shoulder + skirt rings along every kerb (outer and holes, hole rings narrowed to fit), ends on the ribbon's own rows at the cuts.
7. **Replaced**: the members' piece / mouth polygons and decals, the absorbed ribbons (undrawn, cut), the gap quads inside, and the
   depth layers there (nothing left to order). Kept: layers and gap paving elsewhere, bridges / tunnels, clean T/X junctions.

## Steps
- [x] Clipper2 2.0.1 vendored (tag Clipper2_2.0.1, commit 21ebba05), asmdef, licence (Boost 1.0 — not MIT), type-check
- [x] PolyTriangulator + offline console tests (holes, collinear, touching, flips, refine)
- [x] Union step: clusters, stretches, outline, cut snapping, fallback reasons
- [x] Triangulate, heights, UVs, shoulders, patch, emit; undraw / cut / drop replaced parts
- [x] Overlays: through runs, give-way quads
- [x] EditMode tests (outline valid, mouth cross-sections, faces up, car ground = surface, markings continuous, split carriageway and
      three parallel ways → one surface without overlap); full EditMode + PlayMode
- [x] Bench (top-8 worst step ≤ 20.7 / 22.0 ms), live survey both towns (spots22), road check, sheets (489c09b | new | map)
- [x] Docs drafts (CHANGES, ARCHITECTURE mermaid, README-world), lessons entry, patch

## Risks
- Cluster consistency across tile borders (each tile computes the clusters from its own runs, the owner of the lowest node emits).
- Build time: Clipper + triangulation per cluster, yielded between clusters.
- Over-paving: closing radius fills narrow medians (< 3 m), as gap paving does today.

## Changes against the plan (as built)
- Clusters are merged only when they lie wholly inside one tile (6 m from its edges): the first live run had 40–58 m gaps where two
  tiles decided differently about a cluster across their border.
- Closing 1.5 m (as GapPave) plus the paved-gap quads between the runs; holes opened by 1.5 m (round noses); the exact union added back
  after the closing so every cut stays exact.
- Joint cuts on one line across runs side by side that never part; within one cut, gaps under GapPave paved up to the line.
- Overlays stacked by road rank; give-way / stop quads as `PieceDecals` (joining ways by `CutAt`).
- Interior carve lines every 4 m (the carve's "nearest wins" let road profiles fall to the ground under wide merged surfaces).
- Extra yields in the old "emit" and layers steps (they were the slowest steps already).

## Review (2026-11-28)
- EditMode 501/501, PlayMode 37/37; new `JunctionUnionTests` (7).
- Survey (489c09b → now, Drammen / Lillehammer): junction z-fight 1844 → 923 / 1543 → 734, mouth z-fight 400 → 170 / 274 → 115, mouth
  gaps 749 → 666 / 1182 → 1043, surface steps 148 → 118 / 180 → 114, ribbon vs car > 5 cm 319 → 230 / 1084 → 648, give-way lines
  unchanged. Worse: joint gaps 129 → 162 / 46 → 58.
- Open: Drammen's ribbon-vs-car points are now mostly on plain ribbons at ordinary priority junctions and joints (not merged clusters);
  w04's stop line / give-way triangles need a marking-rule decision (one-lane one-way arms get no line by `RoadMarkings.Control`);
  notches in merged outlines at joints.

## Fix round after the sheet review (2026-11-28)
Review found: medians paved, marking clutter, darker mottled texture on merged surfaces, a driveway turned into a slab (Drammen x2),
joint gaps up. Changes:
- [x] Medians: closing 1.5 → 0.5 m (only slivers under ~1 m; the paved gaps stay as today's `GapPaving` rule), hole opening 1.5 → 0.5 m,
  holes paved only under 2 m²; the two one-way halves of a dual road (same class, opposite ways, side by side) never start a cluster.
- [x] Markings: through runs' edge line only where the surface ends past it (dashed across an angled road, solid past an access, dashed
  along a merging slip road to the nose); none beside another carriageway. Marking rules themselves unchanged.
- [x] Texture: UV0.x is the true kerb distance; inside edges ≤ 2.5 m where the kerb band cannot be built (else the shader's ravelled edge
  covered whole triangles); one marking code per surface; the along coordinate blended like the heights; normals set up.
- [x] Driveways: short accesses (service / track < 60 m) never start a cluster beside or under a road and stay ribbons; accesses side by
  side still merge (ring entry). A kept access's own cut is a soft outline cut (kerb if the outline covers it).
- [x] Joint gaps: quads bridging two runs' end rows at a joint; a run ending at a joint with a run outside the cluster cut at its mitred
  end rows; paved gaps crossing a cut trimmed to it.
- [x] Speed: paved-gap loops limited to the cluster's box; kerb edges split at 3.5 m.
- [x] Markings: a through run lying mostly inside a higher-ranked marked run's carriageway draws no overlay of its own.

### Review of the fix round (2026-11-28)
- Sheets: medians kept at Drammen x3/x4/x5 and Lillehammer x3. Drammen x2 is plain ribbons again. Clutter is gone at Drammen x4/x5 and
  at Lillehammer w04/w16. w04 and ring_entry are each one surface, and their texture now matches the ribbons.
- Survey (489c09b → now, Drammen / Lillehammer):
  - better: junction z-fight 1844 → 1126 / 1543 → 992; mouth z-fight 400 → 194 / 274 → 181; ribbon vs car > 5 cm 319 → 264 /
    1084 → 814
  - worse: joint gaps 129 → 177 / 46 → 67; continuity gaps 13 → 16 / 8 → 20; surface steps 148 → 177 / 180 → 223
- Open:
  - Joint gaps: 74 new, 5 fixed; the new gaps are 0.15–3 m and not yet located against the merged clusters.
  - Lillehammer x2: rows of dashed edge lines where tertiary_links merge into two adjacent one-way primaries.
  - w04 stop / give-way: a decision for the user.

## Round 3 (2026-11-28)
- [x] Located every new joint gap, continuity gap and surface step against the merged outlines, dumped from the build (`RIBBON_RINGS`
  in the bench tool).
  - Joint gaps: 55 / 22 lie on joints now on a merged surface (probes along the way's shoulder line land on kerbs and islands). The
    survey now flags these (`merged`), and off them the count fell to 124 / 44.
  - Continuity gaps and steps: all were on service or track ways at their edge into a merged surface. A kept driveway's mouth is now a
    height source (fading out at the cluster's carriageways): gaps 10 / 7, steps 131 / 154.
- [x] Lillehammer x3: two `track` ways beside the E6, drawn 9.5 m wide (the E6's NVDB width), started a merge, and the gap between them
  became an island. Tracks now count as driveways whatever their length.
- [x] Drammen x3 slab: caused by the round-2 rule that skips a run lying inside a higher-ranked one (it removed a carriageway's
  overlay). The rule is removed.
- [x] Lillehammer x2: the dark dash-like smudges were the shader's edge ravel on the overlays' edges inside the paved area; there is now
  no ravel inside a mouth. Between two marked carriageways where one merges into the other, only the higher-ranked one draws the edge
  line. Two dashed lane lines remain, one per one-way carriageway (each road's own).
- [x] Give-way lines: the decal now takes the main road's direction from its nearest segment, as `GiveWayQuad` does (a ring curves):
  98 / 110 and 28 / 34, as 489c09b.
- Tried and reverted: overlays for one-lane through runs too (z-fight and ribbon-vs-car got worse).
