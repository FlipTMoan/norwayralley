# Roads on a built road body (embankment / cut / ditch) — plan, 2026-12-12

Owner, 2026-12-12 (verbatim): "to simplify, and improve rouads make sure they are on a mound, filling inn uneven groun and
making the top surface smooth for the asphalt etc".

Reading: every road stands on a built road body (vegkropp), as Norwegian roads do: a graded, smooth top (carriageway +
shoulders), an embankment (fylling) with planar side slopes down to the natural ground where the ground is lower, a cut
(skjæring) with a ditch (grøft) where it is higher, and the terrain under and beside the road shaped to that body, so DTM
bumps never show on or next to the asphalt. "To simplify": one cross-section function replaces the special cases that each
layer has today. Status: **Phases 0–1 built 2026-12-13** (review at the end); Phases 2–3 open. Skills: check-road-surface-norms,
site-norwegian-structures (and test-driving-game, optimize-web-frame-time for the checks).

Other agents have uncommitted edits in the same files (tyres: `TileWorld.HeightAt` top-surface rules, `IRoadOverlap`;
bridge: `RoadProfile.UnderDeck`; tunnel: `TunnelMesh`). Line numbers below are the working tree of 2026-12-12; start the
work only after those are committed, and rebase the plan's line references then.

---

## 1. The Norwegian norm cross section

Researched 2026-12-12 from Statens vegvesen full texts. Several are **hearing drafts** (N200 2017, N100 2017, N101 2020); the
editions in force (N200 2024, N100 2023, N101 2025) may differ in detail. Confidence: **sure** = read in the source text,
**likely** = indirect or a project example, **memory** = not found in the text. Verify against the editions in force before
quoting a number in the docs.

Sources: [A] N200 hearing draft 2017 (vegvesen.no …/17-45701-1-…/n200-horingsutgave.pdf); [B] draft circular "Krav til
utforming av grøfteprofil" 2017 (…/17-195157-1-nye-krav-til-utforming-av-grofteprofil/…pdf); [C] N101 hearing draft 2020
(…/20-71113-3-…/vedlegg-1-vegnormal-n101-trafikksikkert-sideterreng-og-vegsikringsutstyr.pdf); [D] N100 hearing draft 2017
(…/16-142136-23-n100-frist-20170315/n100-hoeringsutgave-a.pdf); [E] N100 change hearing 2022, app. 3 (H3 90/100 tables);
[F] Statens vegvesen N100 seminar slides 2025 (jernbanedirektoratet.no …/14-Veg-og-gateutforming.N100Thoralf.pdf).

| Item | Norm value | Source | Confidence | Game value proposed |
|---|---|---|---|---|
| Road body (overbygning) | asphalt 4–8 cm; total about 0.5–0.8 m without frost protection, ~1.4–1.6 m frost-protected (max 1.8 m at ÅDT 1501–8000, 2.4 m above 8000) | [A] Tab 511.1, 512.1; project PDFs | sure (draft) / likely | not modelled as layers: it is why the top stands above the ditch, see ditch depth |
| Road above terrain | no fixed minimum fill height; road level set from 200-year flood + climate margin | [D] §C.2 | sure | **owner decision 2026-12-12: 0.3–0.5 m mound even on flat land** (§3.2) |
| Fill slope, by material (steepest) | blasted rock 1:1.25, gravel 1:1.5, sand 1:2, moraine 1:2–1:3, silt 1:3 | [A] Tab 252.1 | sure (draft) | steepest face 1:1.5 |
| Fill slope, traffic safety (no guardrail) | 1:4–1:5 any height; 1:3–1:4 up to 4.0 / 3.0 / 2.0 m height at ≤60 / 70–80 / 90–110 km/h; 1:2–1:3 up to 2.0 / 1.5 m (not at ≥90); steeper than 1:2 → flatten or guardrail | [C] Tab 3.1, 3.2 | sure (draft) | 1:3 for the first 1.5 m of height, then 1:1.5 (a high fill would have a guardrail) |
| Slope foot | a slope steeper than 1:4 needs a 2 m foot at 1:4 or flatter | [C] §3.1.1 | sure (draft) | not modelled (phase-2 rounding at the toe) |
| No fixed rule fill slope vs height classes (≤1 / 1–3 / >3 m) | — | [C] Tab 3.2 is the nearest rule | — | — |
| Soil cut slope | gravel/sand 1:2, moraine 1:2.5, clay/silt 1:3, max 1:1.5; 1:2 or flatter when the ditch is deeper than 0.5 m with a 1:3 inner slope | [A] Tab 242.1, [C] §3.1.2 | sure | back slope 1:2 |
| Rock cut | near vertical (≈ 10:1 from memory; 4:1, 2:1 shown), catchment ditch (fanggrøft) ≈ 3–4 m wide for cuts under ~12 m, 5–10 m for 20–30 m | [B] Fig 2–4, [C] §3.1.2b | sure, except 10:1 (memory) | "rock" flag: 5:1 back slope, used at tunnel approaches |
| Deep open ditch | bottom 0.35 m below the forsterkningslag, bottom width ≥ 0.5 m; inner slope 1:3–1:5 (1:4 at 90 km/h); guardrail if steeper than 1:3 | [A] §406.1, [B] Tab 2, [C] §3.1.2 | sure | depth ≈ 1.0 m below the shoulder edge, bottom 0.5 m, inner 1:3 (inference from the layer depth) |
| Shallow ditch (closed drainage) | depth 0.5 m, bottom 0.8 m, slopes 1:3–1:5 (≤80 km/h), 1:4–1:5 (≥90) | [A] Tab 406.2 | sure | alternative: depth 0.5 m, bottom 0.8 m, inner 1:3/1:4 |
| Open vs closed drainage | ≥90 km/h closed; ≤80 km/h and ÅDT ≤1500 open | [B] Tab 1 | sure | ditch type by limit (if ditches are wanted) |
| Widths / shoulders | H1 9.0 m = 1.0 + 3.25 + 0.5 + 3.25 + 1.0; H2 12.5 m; H3 23 m with 1.5 m shoulders; Hø1/Hø2 7.5 m; local 6.5 m; one-lane 4.5 m; minor 3.5–4.5 m; ~0.5 m shoulders on 6.5–7.5 m roads | [D] Tab C.1–C.2, [F] Fig 3.1 | sure / likely (0.5 m) | unchanged: NVDB widths + `ShoulderOf` 0.75–1.5 m |
| Gravel strip outside the asphalt ("subbus") | 0.25 m | [F] slide 3, [D] §D.2.1 | likely | 0.25–0.5 m gravel shoulder, the start of the face |
| Cross slope | 3 % crowned (takfall), min resulting fall 2 %; shoulder at the lane's slope | [D] §C.2 | sure | today a 6 cm plateau crown (`RoadCrown`); 3 % is a separate, optional change (car physics) |
| Gravel shoulder 8 % | not found | — | unverified | not used |
| Crest / sag radius, max grade | 60 km/h (Hø2) 900–1200 / 600–700, 6 % (8 % if ÅDT < 4000); 80 km/h (Hø1) 2300–2800 / 1000–1100, 8 %; H1 80 km/h 2800–3800 / 1900–2100, 6 %; H3 90 km/h 5300 / 2600, 6 %; H3 100 km/h 7500 / 3100, 5 %; minor local roads 1100 / 400, 8 %; streets 50 km/h sag ≥ 400, 60 km/h sag ≥ 600 | [D] Tab C.3–C.9, B.2–B.3, [E], [F] | sure (ranges grow with the horizontal radius) | the survey's floor per design speed (§3.2); flag only, the real road may be steeper |

---

## 2. What the game does today (evidence)

All paths under `unity/Assets/_Rally/Runtime/`.

### 2.1 Vertical profile (the asphalt's long section)

- Network roads: `Roads/RoadNetwork.cs` fits all heights of a region at once with `NetworkFit` (least squares: ground
  weight 1/m, curvature penalty λ = (L/2π)⁴ with a cut-off wavelength L by class, `RoadNetwork.cs:106-107`: 400 m
  motorway … 160 m class 5, 200 m default; shared nodes one variable, junction plateaus tied `TieWeight` 2e5, decks and
  tubes fixed). After the fit every free height is clamped to `MinGradeGround` (sea + 0.5 m, `RoadNetwork.cs:451`) — a
  clamp after a smooth fit can leave a kink.
- Single ways / decks: `ProfileGrader.SmoothRoadHeights` — three passes of a ±60 m running mean on 5 m samples
  (`ProfileGrader.cs:18-20, 54-87`). Tube floors: `Tunnels.VerticalCurves` rounds kinks (≈ R 800 m for an 8 % corner,
  `Tunnels.cs:222-233`) — the only explicit vertical-curve rule in the code.
- The ground the network is fitted on is the bundle's 20.48 m DTM (`RoadGround`); the fine tiles draw the 1 m DTM. The two
  differ by up to ~1.5 m at a river bank (Eidfjordelv bru, `tasks/plan_20261212_bridge_abutment.md`) — every such
  difference must be absorbed by the carve beside the road.
- There is **no** max grade-change / crest-radius check per design speed; the fit's smoothness is a wavelength, not a
  radius. The asphalt itself is smooth along the road (5 m linear segments of a smooth fit); the bumps the owner sees are
  mostly the terrain shaped around it (2.2) and seams (junction pieces, decks, tubes — already covered by earlier fixes).

### 2.2 The carve band (the terrain under and beside the road)

- Segments: `Roads/RoadGraph.cs:1409-1458` `CollectCarveSegments`: flat band = `FlatHalf(half) + CarveApron` (carriageway
  + shoulder `ShoulderOf` 0.75–1.5 m + a 2 m flat apron, `Core/RoadConstants.cs:16, 71`), heights `Ya + RoadLift +
  CarveLift` (0.12 + 0.12), blend width `ShoulderFor(half, cut)` = max(CutOf − FlatHalf, Feather 1.5 m)
  (`World/RoadCarveData.cs:69`, `RoadConstants.cs:52`). Junction kerb lines are carved as if they were a 10.5 m road
  (`RoadProfile.FilletFlat/FilletShoulder`, `RoadCarveData.cs:55-61`; `RoadGraph.cs:1415-1431`).
- Profile beyond the band: `RoadProfile.Height` (`RoadCarveData.cs:102-108`) and its HLSL twin (`World/Carve.compute:60-65,
  111-116`): a **smoothstep** from road height to the natural ground over an earthwork width
  `EarthworkWidth = clamp(rise × FillRun 2 | −rise × CutRun 1.25, shoulder, 10 m)` (`RoadConstants.cs:87`).
- Where the bumps come from:
  1. **The earthwork width is computed from the ground at each cell** (`Carve.compute:111`, `CarveJob.cs:72-73`,
     `RoadCarveData.cs:105`): on noisy ground neighbouring cells get different widths and different S-curves, so the
     slope is rippled, the toe line wanders cell by cell, and the "embankment" has no straight crest or toe.
  2. **Smoothstep, not a plane**: the slope is flat at the band edge and 1.5× steeper mid-way; there is no shoulder
     break, no planar fill/cut face and no ditch. A 1:2 fill of 3 m is drawn as an S over 6 m.
  3. **Nothing beyond the band is levelled**: the blend lerps towards the ground *at that cell*, so every DTM feature
     (real ditches of the 1 m DTM next to an OSM line 1–3 m off the true road, fences, generated detail) shows through
     mid-slope.
  4. **Coarse tiles**: the bundle DEM gets generated detail up to ±1.2 m at 16–40 m wavelengths on slopes over ~3°
     (`Geo/Dem/BundleDem.cs:26-46`); the coarse carve widens the flat band by 1.5 cells (12 m) and sinks it by
     `CarveMargin` 0.3 m (`World/TileWorld.cs:855-865`) so bilinear 8 m texels do not poke through — a 12 m sunken
     trench beside every coarse-only road, then the S blend.
  5. **Fine ↔ coarse fade**: `TileWorld.Blended` lerps the fine carve into the (widened, sunk) coarse carve
     (`TileWorld.cs:1030-1036`), so the verge changes shape over the fade.
  6. **Nearest wins** (`Carve.compute:85-117`, `CarveJob.cs:52-78`): each cell takes the nearest segment's profile; at a
     crossing or between parallel roads the bisector is a crease. This rule is load-bearing (lessons 2026-11-19, 2026-11-20
     "give the other side a claimant") and is kept.
- Car's ground: `TileWorld.HeightAt` (`TileWorld.cs:1129-1171`) re-evaluates `RoadProfile.Height` beside the ribbon with
  the *blended base* and a narrower reach `CorridorReach` = max(cut, flat) + 1.5 m (`RoadConstants.cs:142`), then a second
  time for a nearer junction kerb; beyond it reads the carved grid. On coarse-only ground the analytic answer ignores the
  12 m widen / 0.3 m sink the drawn terrain has.
- Ribbon: `Roads/RibbonMesh.cs:45-48, 471-485, 752-754`: six rows (skirt, shoulder, edge, edge, shoulder, skirt); skirts
  0.5 m out and 0.55 m down, buried in the terrain; crown 6 cm as a plateau (`RoadConstants.SurfaceLift`, `RoadCrown`),
  bank by `RoadConstants.BankHeight` (shared with carve and car — the one existing "one formula everywhere").
- Clipmap: rings coarser than 2 m give a vertex off the band (mask < 0.75) the lowest band height around it
  (`World/Clipmap.cs:172-200`, shader twin `Shaders/TerrainClipmap.shader:73-110`), so far terrain is never over the road.
- Bridges: a deck is a layer segment; cells it wins keep natural ground, only cut down to the slab underside
  (`RoadProfile.UnderDeck`, `RoadCarveData.cs:117-118`, `Carve.compute:118-133`). Tunnels: same claim, the mountain stays.
- Dead or duplicate code found on the way: `RoadConstants.ProfileHeight` (corridor.js port with rim heights,
  `RoadConstants.cs:153-163`) is used only by the test fake `Tests/EditMode/Vehicle/TestRoads.cs:34`; `EarthworkWidth`
  exists twice (C# and HLSL) with no parity test (only the `#define` comments tie them).
- Who else reads the carve band geometry: `Verges/VergeBuilder.cs:79,108,115` and `Scenery/SceneryBuilder.cs:121,216`
  recover the shoulder edge as `HalfWidth − CarveApron`; `RoadNetwork.cs:774,790` (junction flat search) uses `CarveApron`;
  `Buildings.cs:417` pads are `CarveSegment`s with A == B, half width = footprint/2 + 1 m, blend 6 m.

---

## 3. Proposed design

### 3.1 One cross-section function: `Core/RoadBody.cs` (pure C#, Burst-safe, HLSL twin)

The body at lateral distance d from the centre line, for a road whose shoulder edge is at `e` (= `FlatHalf(half)`) and
whose terrace height there is `top` (today's `Ya + RoadLift + CarveLift` plus the bank):

- **Fill face** F(d): falls outward from `top` at 1:3 for the first 1.5 m of height (N101 safe slope), then 1:1.5
  (steepest gravel fill, N200) — a plane with one knee.
- **Cut face** C(d): the ditch then the back slope: from `top` down the inner slope 1:3 to the ditch bottom `top − D`,
  flat for `b` m, then up the back slope 1:2 (soil; 5:1 where the rock flag is set) — rising forever. **Ditch off**
  (D = 0, b = 0, the owner has not decided): C(d) = `top` out to the apron (2 m, as today), then the back slope.
  Ditch on: deep (D ≈ 1.0 m below the shoulder edge, b 0.5 m) or shallow (D 0.5 m, b 0.8 m), §1.
- **Height** = `clamp(ground, F(d), C(d))` = min(max(ground, F), C), and exactly `top` for d ≤ e.

Because the fill face is steeper than the ditch's inner slope, F ≤ C everywhere, so the clamp is well defined and
**continuous in both d and ground — no fill/cut decision, no per-cell width**. It gives, from one formula:
- road well above the ground → a planar embankment down to the natural ground (the ditch is "in the air" and vanishes);
- road on its 0.3–0.5 m mound over flat land (§3.2) → a 0.9–1.5 m wide 1:3 face down to the ground; with a ditch on,
  the face continues into a ditch cut below the ground, then the back slope (the normal rural section);
- road below the ground → ditch + back slope up to the ground (a cut);
- sidelong ground → fill on one side, cut on the other, each from the same formula.
Beyond the toe / top of cut the natural ground is untouched (it is real ground, not a defect). A small rounding at the
crest and toe (smooth min/max with k ≈ 0.5 m, faded to 0 at d = e so the band stays exact) avoids hard creases on the 1 m
grid; it is a phase-2 option, not required.

Parameters per segment, packed in the existing 48-byte `CarveSegment` (no struct growth): the global spec (slopes,
ditch depth/width, max reach) lives in `RoadBody` constants; `Flags` gets bits for **ditch left / ditch right** (off in
towns, on the inside of roundabout rings, beside kerbed streets, on bridge approaches' last metres), **pad** (house pad:
no ditch, fill/cut at 1:1.5) and **rock** (steep back slope near tunnel portals / on bare rock). `HalfWidth` becomes the
shoulder edge `e` (no more `+ CarveApron`), `Shoulder` becomes the per-segment max reach. One claim rule replaces
"`d > HalfWidth + EarthworkWidth` → skip": a segment claims a cell when its body differs from the ground there
(ground < F or ground > C) or d ≤ e. Nearest wins stays.

Reach: today max 10 m past the band (`MaxEarthwork`); the new faces drop 5.2 m in 10 m (4.5 m at 1:3, then 1:1.5), as
much as today's 1:2 (5 m), and a 1:2 cut rises 5 m. Keep the same reach in phase 1 (a body that does not meet the ground
within it ends in a steep face — rock cut / retaining-wall look; counted in the survey); raising it is a measured phase-3
decision (it grows the segments per cell of the CPU carve).

### 3.2 The profile: the mound, vertical curves, max grade change

**The mound (owner, 2026-12-12: "yes, roads should stand on a 0.3–0.5 m mound even on flat land").** The asphalt is raised,
not the terrain lowered: the fit's ground target becomes `ground + Mound(piece)` (one place: the `target` array in
`RoadNetwork.cs` ~380–396, and the single-way / border-pin graders `RoadNetwork.cs:617-651`, `ProfileGrader.SmoothRoadHeights`
callers). Every layer (ribbon, carve, car, markings, signs) follows from the graded height, so nothing else needs a lift.
- `Mound` by road: 0.5 m trunk / primary / secondary (and motorways), 0.4 m tertiary / unclassified, 0.3 m tracks, gravel
  and service roads outside towns, **0 m** for town streets (kerbed, sidewalks, NVDB street lights, residential /
  living_street inside built-up land) and pedestrian ways, links taking the mound of the road they join. Shared nodes are
  one variable, so the change between a 0.5 m main road and a 0 m street fades over the fit's wavelength by itself.
- Fixed heights stay fixed: decks and tubes are graded as today (a deck end meets an approach that wanted +0.5 m: the fit
  absorbs it over ~100 m; checked in the Eidfjord survey). Junction ties and `MinGradeGround` unchanged.
- In cuts and on sidelong ground the mound is irrelevant (the body takes over); on flat land it is what the player sees: a
  low bank with a 1:3 face, the ground never level with or above the shoulder.
- Relative to which ground: the fit's (bundle 20.48 m DTM). On 1 m tiles the real ground varies around it (and already
  contains the real road's own body), so the mound is ~0.4 m on average, not at every metre; the body faces absorb the rest.
- Houses, car parks, driveways: area polygons blend from the road edge to their smoothed ground over `AreaBlend`
  (`RibbonMesh.Areas.cs:33-43`), so a car park beside a mounded road gets a short ramp; driveways (service, 0.3 m outside
  towns) meet it at their shared node. Survey: steps at driveway mouths and car-park edges (tyres survey classes).

**Vertical curves.**

- Keep `NetworkFit` (it is exact, fast and every junction/deck/tube rule depends on it). Add a **measurement** first:
  per piece, the vertical-curve radius R = 1 / |second difference| over 5 m samples and the grade change per 10 m,
  against the N100 minimum crest / sag radius for the road's design speed (§1; speed from NVDB 105 or the class).
- Fix only where the survey shows a radius below the norm floor: the known kink sources are the `MinGradeGround` clamp
  after the fit (`RoadNetwork.cs:451`, move it into the fit as a fixed lower bound or round it like tubes), fixed deck /
  tube ends, region-border pins and junction ties. Reuse `Tunnels.VerticalCurves` (lazy Jacobi rounding) on those spots
  rather than a second smoother. Optional: per-class cut-off L from the norm radius (R ≈ (L / 2π)² / A for amplitude A;
  table in the test).
- Apart from the mound, the asphalt stays exactly the graded line: the body changes the ground, never the road.

### 3.3 Who uses the function

| Layer | Today | With `RoadBody` |
|---|---|---|
| CPU carve (`CarveJob`) | `RoadProfile.Height` + `EarthworkWidth` | `RoadBody.Height(seg, d, u, ground)`; claim rule as 3.1 |
| GPU carve (`Carve.compute`) | hand copy of the same | HLSL include `RoadBody.hlsl` generated from / mirrored by the C# constants; parity test (3.5) |
| Car's ground (`TileWorld.HeightAt`) | recomputes `RoadProfile.Height` (narrower reach) + kerb second pass | on the ribbon: unchanged (ribbon top). Off the ribbon: `RoadBody.Height` of the same nearest-wins winner, out to the full reach (or the carved grid where the tile is carved — decide by the RibbonGround survey) |
| Ribbon (`RibbonMesh`) | 6 rows, skirts 0.55 m down | unchanged rows; skirt drop stays (hides LOD gaps). Optional row on the gravel shoulder outside the asphalt at the body's shoulder slope |
| Junction pieces / areas | kerb lines carved as a 10.5 m road (`FilletFlat`) | kerb lines carved with the body spec, no ditch (pad-like), flat out to the same e as the roads they border (lesson 2026-11-24: "flat at least as far as the roads it borders") |
| Clipmap | lowest band height around a vertex (mask ≥ 0.75) | unchanged rule; the ditch is lower than the band, so it can only err low. Check the 4 m ring at a 1 m-deep ditch (skirt drop 0.55 m) |
| Verges / scenery | shoulder edge = `HalfWidth − CarveApron` | shoulder edge = `HalfWidth`; verge plants on the fill face / ditch back slope, not in the ditch bottom (optional) |

### 3.4 Meeting other things

- **Bridges** (Rv7/Fv5096 Eidfjord 60.4679, 7.0720): the deck keeps its claim and `UnderDeck` (never ground above the deck,
  never fill in the river). New: on the approach's last ~10 m the ditch bits are off and the fill face is 1:1.5 (the
  abutment cone, "kjegle"), so the embankment wraps the abutment instead of ending in the bisector step. The deck's
  own out-of-slab profile stays cut-only.
- **Tunnels** (Steinbergtunnelen 63.42808, 10.36625): the tunnel keeps its claim (mountain stays). The approach in a cut
  gets the rock flag within ~30 m of a portal (steep back slope = the portal's forskjæring) so the cut does not spread
  10 m wide over the portal collar. No change inside tubes.
- **Junctions**: nearest wins already gives the side road its flat band through the main road's ditch line (a culvert,
  stikkrenne, in reality); kerb lines carve flat, no ditch. Tied plateaus unchanged.
- **Roundabouts** (`RoadGraph.FindRings`): ditch bit off on the inside of the ring; the island stays the natural ground
  shaped by the ring's fill/cut faces.
- **Car parks, squares, paths** (`RibbonMesh.Areas`): their kerb lines carve flat (as junction kerbs); a road beside a car
  park has its ditch bit off on that side (the area polygon tells which side).
- **Town streets**: ditch bits off where the road has kerbs / sidewalks / street lights or is residential inside a
  built-up area (OSM `sidewalk`, `kerb`, NVDB lights, speed ≤ 50): flat apron (today's 2 m `CarveApron`) then the faces.
- **Houses**: pads keep nearest wins; pad flag = no ditch, faces 1:1.5. A house within a road's body reach keeps its pad
  where it is nearer; the survey counts pads cut by a ditch.
- **Trees**: the carve mask stays 255 band / 128 body / 0 natural; the body is wider than today on fills, so fewer trees
  right at the edge (real: a cleared zone). Tree colliders read the same mask.
- **Water / culverts**: a stream under the road (`RoadEdgeFitTests.AStreamUnderTheRoadIsNotWaterOnTheRoad`) — the ditch
  must not become water; ditches are carve only, not `Water` features.

### 3.5 GPU and CPU carve parity

- One source of numbers: `RoadBody` constants in C#; `Carve.compute` includes `RoadBody.hlsl`. An EditMode test reads
  the `.hlsl` text and asserts every `#define` equals its C# constant (cheap, runs headless).
- A behavioural parity check needs a GPU (lesson 2026-11-16: no compute under `-nographics`): a PreviewShots switch
  (`-previewCarveParity`, run with a display) carves the same tiles with both paths and reports max |Δh| per tile
  (target < 1 mm on the band, < 1 cm off it). Run it in phase 1 and before every release that touches the carve.
- The web build's WebGL 2 path is the CPU carve (`-previewNoCompute`); the surveys run both.

### 3.6 WebGL heap and frame budget

- No new textures, no struct growth (Flags bits), no per-cell allocation. The ALU per segment-cell test grows by a few
  min/max/mad — negligible on GPU; on the CPU carve (WebGL 2, bands of 16 rows, `TileWorld.CarveBand`) measure with
  `PreviewShots -previewStream -previewNoCompute -releaseCodeOptimization` before/after; budget: town tile carve total
  within +10 %, no step over the existing band budget.
- Reach unchanged in phase 1 → same bins (`CarveJob.BinStart`), same segment counts. A wider reach (phase 3) is the one
  change that costs: measure it alone.
- Removing the coarse 12 m widen + 0.3 m sink (if the survey allows, §4) reduces nothing in cost but changes the look.

---

## 4. What this lets us delete or simplify (and the risk)

| Item | Where | Replace by | Risk |
|---|---|---|---|
| `EarthworkWidth` ×2 (C#, HLSL), `FillRun`/`CutRun`/`MaxEarthwork`, smoothstep blend | `RoadCarveData.cs:77-108`, `Carve.compute:51-65,111-116`, `RoadConstants.cs:87` | `RoadBody` | Low–medium: the core change; guarded by RoadCover/RoadEdgeFit/RibbonGround tests and the live survey ("carved terrain above the ribbon" count, lesson 2026-11-19) |
| `CutOf`, `LaneSpec.Cut`, `ShoulderFor`, `Feather`, `CorridorReach` | `RoadConstants.cs:52,142`, `RoadCarveData.cs:69,121-136`, `RoadHit.Cut` | body spec (reach from the body) | Medium: `Cut` is threaded through RoadGraph, RoadHit, tests (19 uses); remove last, after the body is live |
| `RoadConstants.ProfileHeight` (dead outside a test fake) | `RoadConstants.cs:153-163`, `Tests/EditMode/Vehicle/TestRoads.cs` | `RoadBody.Height` in the fake | Low |
| Junction kerbs carved as a fake 10.5 m road (`FilletHalf/FilletFlat/FilletShoulder`) | `RoadCarveData.cs:53-61`, `RoadGraph.cs:1415-1431`, `TileWorld.cs:1166` | kerb segment with the body's pad spec, flat to the widest bordering road's e | Medium: lesson 2026-11-24 (kerb slope winning inside a road); keep flat ≥ the bordering roads' bands |
| HeightAt's second analytic pass for kerbs and the narrower `CorridorReach` | `TileWorld.cs:1147-1167` | one `RoadBody` call on the nearest-wins winner | Medium: car's ground must equal the drawn ground — RibbonGround / tyres survey before and after |
| `CarveApron` 2 m flat beyond the shoulder (rural roads) | `RoadConstants.cs:71`, 18 uses incl. Verges/Scenery | the ditch's inner slope (only goes down: cannot poke through) + a 0.5 m gravel shoulder; apron kept for ditch-less (town) sides | Medium: it exists for 2 m clipmap triangles in cuts; with a ditch the back slope starts ≥ 2 m out anyway — prove with RoadCoverTests on cuts |
| Coarse widen 1.5 cells + sink `CarveMargin` | `TileWorld.cs:855-865`, `RoadConstants.cs:23` | maybe nothing (body faces + clipmap lowest-band rule) | **High**: it fixed bilinear poke-through on coarse-only roads and a seam (lessons 2026-11-20). Only after a coarse-only RoadCover survey shows 0 pokes without it; otherwise keep |
| Skirts (`SkirtDrop`/`SkirtOut`) | `RibbonMesh.cs:45-48` | — keep | Not deleted: they hide LOD gaps and the ditch makes them more useful |
| RoadLift / RoadRibbonLift / CarveLift / EdgeTuck stack | `RoadConstants.cs:25-80` | could become one "terrace under ribbon" offset | High (DeckTop, KerbTerrace, TunnelFloor, shaders): out of scope, note only |

---

## 5. Phases

Each phase: before/after numbers from the same surveys (lesson 2026-11-19), EditMode suite green, run new tests against
the old code first (they must fail there), never `git add -A`, one Unity batchmode at a time (`flock ~/rally-bake/unity.lock`).

### Places to check (before and after, chase camera + from above, `PreviewShots -previewLook/-previewPoses`, dev web build `?drive=`)
- Eidfjordelv bru, Eidfjord: `60.4679, 7.0720` (bridge abutment, fine vs bundle DTM 1.5 m).
- Steinbergtunnelen, Trondheim: `63.42808, 10.36625` (split tube mouth by a roundabout).
- Lillehammer junction: `61.11415, 10.46053` (and the town grid `61.1153, 10.4663`).
- A rough rural gravel road: Gamle Strynefjellsvegen Fv258 around `61.93, 7.40` (gravel tourist route; confirm the point
  on the road from the bundle), plus a forest `highway=track` near Lillehammer picked from the bundle.
- A fjord-side shelf road (cut on one side, fill on the other): Rv7 along Eidfjord / Måbødalen near `60.44, 7.12` (pick on road).
- A flat farm road (ditches on flat land): Jæren or Hedmarken — e.g. near `60.79, 11.07` (pick on road).
- A roundabout (Ilevollen by Steinbergtunnelen) and a car park in Lillehammer.

### Phase 0 — measure (no behaviour change)
- [x] Survey `-previewEmbank` (new, in PreviewShots): along every drivable way of the loaded tiles every 1 m, cross
      sections at 0.5 m out to the reach: terrain above the asphalt (count), slope roughness = std of the 2nd difference
      of the terrain across d ∈ (e, e + 6 m), toe-line wander (std of the toe offset along 20 m), fill/cut heights,
      vertical-curve radius vs the N100 floor per design speed. Fine and coarse-only (`-previewNoCompute` too).
- [x] Before numbers + shots at all places above.
- [x] `RoadProfileCurvatureTests` (pure C#): radius / grade-change measure on fixtures from `Tests/EditMode/World/Fixtures`.

### Phase 1 — the mound and the body in the carve (CPU + GPU) and the car's ground
- [x] `Mound(piece)` in the fit target; `RoadMoundTests` (pure C#, `NetworkFit` on synthetic flat ground): a rural road
      on flat ground ends 0.3–0.5 m above it, a town street 0, a deck / tube end unchanged, a node between a 0.5 m road and
      a 0 m street has no kink above the class's grade-change bound; `RoadNetworkTests` updated.
- [x] `Core/RoadBody.cs` + `World/Shaders/RoadBody.hlsl`; `RoadBodyTests` (pure C#): band exact; continuity in d and in
      ground (no jump > 1 mm for a 1 mm change); F ≤ C for all specs; fill → 1:3 face with the knee at 1.5 m, then 1:1.5,
      meeting the ground; mound on flat ground (ditch off) → face from the edge to the ground 0.4 m lower over 1.2 m;
      ditch on → depth D, bottom b; cut → back slope 1:2 (rock 5:1); sidelong ground; reach cap. Ditch type a switch
      (`RoadBody.Ditch` off / shallow / deep, URL `&ditch=` for A/B shots) until the owner decides.
- [x] `CarveJob` + `Carve.compute` use it; claim rule as 3.1; Flags bits (ditch L/R, pad, rock); `CarveJobTests`
      updated (blend monotone → faces planar), new `DitchOnFlatGround`, `EmbankmentIsPlanar`, `NearestWinsStillAtACrossing`.
- [x] `RoadBodyHlslParityTests` (text): `#define`s = C# constants. `-previewCarveParity` run with a display.
- [x] `TileWorld.HeightAt` off the ribbon = `RoadBody` of the same winner; `RibbonGroundTests`, tyres survey unchanged.
- [x] (if ditches are on) Ditch bits: off in towns / kerbed / sidewalks / NVDB lights, ring insides, beside area polygons, last 10 m before
      a bridge deck; rock bit within 30 m of a portal. `RoadBodyFlagsTests` on synthetic graphs.
- [x] Re-run Phase 0 survey + shots; RoadCover / RoadEdgeFit / RibbonGround / BridgeAbutment / Culvert tests; Steinberg and
      Eidfjord fixtures (`Fixtures/Portals`, bridge abutment fixture).

### Phase 2 — junctions, pads, verges, cleanup
- [ ] Junction / area kerb lines with the body's flat spec; delete `FilletHalf/FilletFlat/FilletShoulder`;
      `RoadJunctionTests`, `JunctionMeshTests`, junction survey (`-previewCrossings`).
- [ ] House pads with the pad flag; `HouseMeshTests` / pads cut by a ditch = 0 in the survey (Lillehammer).
- [ ] Verges / scenery read the shoulder edge from `HalfWidth`; `VergeTests`, `SceneryTests`.
- [ ] Delete `RoadConstants.ProfileHeight`, `EarthworkWidth`, `FillRun/CutRun`; fake `TestRoads` uses `RoadBody`.
- [ ] Optional crest/toe rounding (smooth min/max); measure roughness gain vs cost.

### Phase 3 — profile and the remaining special cases (each one measured alone)
- [ ] Vertical curves: fix the measured spots below the N100 radius (clamp into the fit, rounding at fixed ends).
- [ ] Try without the coarse widen + sink (A/B switch); keep it unless coarse-only RoadCover shows 0 pokes.
- [ ] Try `CarveApron` → ditch on rural sides; RoadCover on cuts at the 2 m ring.
- [ ] Optional wider reach (15 m) for deep fills / cuts; measure CPU carve band times.
- [ ] Remove `CutOf` / `LaneSpec.Cut` / `CorridorReach` when nothing reads them.
- [ ] Docs: ARCHITECTURE (Roads / World rows, carve diagrams ~640–850), README / unity/README-world (roads section, norm
      deviations table), CHANGES, Help text if the look is mentioned; lessons.

### Acceptance (owner-visible)
- No terrain above the asphalt or shoulder anywhere in the surveys (fine, coarse-only, CPU and GPU carve).
- Rural roads stand 0.3–0.5 m over flat ground; planar fill and cut faces at the norm slopes (a ditch if the owner wants
  one), smooth toe lines; slope roughness down ≥ 50 %.
- Car's ground = drawn ground (tyres survey unchanged or better); no new jumps at the speed limit (`jump:` log).
- CPU carve time per tile within +10 %; no new heap use.

---

## 6. Open questions for the owner

Decided 2026-12-12 (via the coordinator): roads stand on a 0.3–0.5 m mound even on flat land — designed in §3.2.

1. **Ditches**: visible ditches beside rural roads? Options: none (mound and faces only — simplest, no
   roundabout / car-park / town exceptions needed), shallow (0.5 m deep, 0.8 m bottom: closed-drainage roads, ≥ 90 km/h)
   or deep (≈ 1 m below the shoulder edge, 0.5 m bottom: open drainage, small rural roads). A ditch is what most
   Norwegian country roads have, and it makes the car's run-off harder (a ditch catches a car). Recommendation: shallow
   on rural roads, none in towns; A/B shots with `&ditch=` before deciding.
2. **Mound size by road**: 0.5 m main roads, 0.4 m minor, 0.3 m tracks/gravel, 0 in towns — right? Should gravel tracks
   (rally roads) have a mound at all, or sit at ground level?
3. **Steep faces**: high fills use 1:1.5 below the first 1.5 m (real roads would have a guardrail). Add guardrails
   automatically where the fill is over ~2–3 m (N101), or leave that to NVDB guardrail data later?
4. **Rock cuts**: a near-vertical rock face only at tunnel approaches, or also on bare rock (landcover) along fjord
   roads? (Needs a rock texture on steep carve faces.)
5. **Cross slope**: change today's 6 cm plateau crown to the norm's 3 % takfall (the car would feel it slightly), or keep?
6. **Asphalt edge**: draw a 0.25–0.5 m gravel strip ("subbus") between the asphalt shoulder and the face?

## 7. Owner decisions (2026-12-12)
- Mound: roads stand on a raised body even on flat land: main 0.5 m, minor 0.4 m, gravel/tracks 0.3 m, town streets 0.
- Ditches: shallow (0.5 m) on rural roads, none in towns; check with `&ditch=` A/B shots.
- Cross slope: the N100 3 % slope replaces the 6 cm crown.
- Guardrails: added automatically on fills higher than about 2.5 m.
- Still to settle by default unless the owner objects: rock faces at tunnel approaches and on bare-rock land cover;
  a 0.25–0.5 m gravel edge strip between asphalt and slope.
- Timing: build after the 2026-12-12 round is published (the carve and ground files are in flight in that round).

## 8. Review — Phases 0 and 1 (2026-12-13)

Built in a private clone of HEAD 951e11e (EditMode suite and every survey run there, one lock job each), then copied into the tree.

**What was built**
- Phase 0: `Editor/PreviewEmbank.cs` (`-previewEmbank`, `-previewEmbankSpots`, `-previewDitch`, `-previewDitchAB`), `Core/ProfileCurvature`
  (radius, grade change per 10 m, N100 floor table, design speed), `RoadProfileCurvatureTests` (Vallavik fixture: sharpest crest
  2.29× the launch radius before the change).
- Phase 1: `Core/RoadBody` (faces, ditches, end wall, `Claims`, mound by kind, ditch switch) + `World/Shaders/RoadBody.hlsl`;
  `CarveJob` / `Carve.compute` carve segments with the `Body` bit with it; `RoadGraph.WayBody` / `BodyFlags` (rural ditches, ring
  insides, decks, rock by tunnels) into `CarveSegment.Flags` and `RoadHit.Body`; `TileWorld.HeightAt` beside the ribbon; the mound
  in `RoadNetwork` (fit target + border pins); `&ditch=` read by `RoadGraph`'s static constructor.
- Deviations from §3: the 2 m apron stays (the body starts at shoulder edge + apron; removing it is the Phase 3 item, and verges,
  scenery, the clipmap and the mask read it); pads and junction kerbs keep the old blend (no `Body` bit) until Phase 2; "town" is read
  from tags (limit ≤ 50, residential / living, driveways, paved service) — the data has no kerb / sidewalk / lighting tags; no ditch
  rule beside area polygons (the area's kerb line wins those cells by nearest-wins); the rock bit (§7 default) is on near tunnels
  only, not on bare-rock land cover; the 1:1.5 abutment cone at bridge ends is not done (ditch off only).
- Not done: the 3 % cross slope (§7) — the ribbon has no centre row (six rows: skirt, shoulder, edge, edge, shoulder, skirt), so a
  crown needs a seventh row through `RibbonMesh`, the junction walks / union / gaps code, the markings, `SurfaceLift` and the car,
  and a crown fade at every junction piece seam (else up to ~10 cm steps); planned as its own step. Guardrails on fills > 2.5 m
  (§7) — later phase; the survey counts the candidates (sides with fill > 2.5 m at e + 5 m).

**Numbers** (same survey before / after, compute carve, fine tiles; CPU carve identical to ±0.1 %; `scratchpad/embank/runs`):

| place | stations | terrain > asphalt >0 / >5 cm | slope rough p50 / p90 (cm) | along p50 / p90 (cm) | toe wander p50 / p90 (m) | not met at e+13 m |
|---|---|---|---|---|---|---|
| Eidfjord bridge | 13 502 | 742/472 → 745/472 | 7.12/17.7 → 4.32/14.7 | 3.23/18.2 → 0.30/13.5 | 1.12/3.07 → 1.16/3.33 | 4 880 → 5 383 |
| Steinberg | 21 204 | 1 463/952 → 1 463/957 | 8.42/26.3 → 5.97/24.7 | 4.58/30.5 → 1.29/27.1 | 2.15/4.06 → 2.13/4.07 | 10 531 → 11 450 |
| Lillehammer | 26 814 | 1 113/590 → 1 090/587 | 8.23/25.5 → 5.85/23.3 | 4.84/33.6 → 1.70/27.7 | 1.68/3.68 → 1.60/3.65 | 13 339 → 14 232 |
| Fv258 | 2 671 | 111/61 → 109/59 | 7.39/14.0 → 3.61/8.1 | 2.26/10.1 → 0.05/2.5 | 0.66/2.44 → 0.67/3.13 | 405 → 583 |
| Måbødalen Rv7 | 3 235 | 99/53 → 109/54 | 9.51/28.5 → 3.68/16.2 | 2.87/11.9 → 0.06/5.6 | 1.36/3.50 → 1.34/3.47 | 729 → 841 |
| Hedmarken | 8 005 | 615/406 → 613/408 | 7.50/13.6 → 4.29/8.3 | 2.43/9.8 → 0.11/4.6 | 1.62/3.67 → 1.60/3.70 | 1 016 → 1 199 |

- Coarse-only: terrain above the asphalt −1 … −16 % (Hedmarken 2 460 → 2 183 over 5 cm), roughness unchanged (the 8 m grid).
- Mound (asphalt centre over level natural ground, incl. the 0.34 m of lifts): main roads +0.46 … +0.51 m, minor +0.29 … +0.45 m,
  streets unchanged.
- Worse than before: slope roughness p99 (knees and the end walls), toe wander p90 at Eidfjord / Fv258, more sides whose carve has not
  met the ground at e + 13 m (the planar faces run out further than the old S, and end in the 5:1 wall at the reach). The ≥ 50 % roughness
  target is met at p50 on the rural places (Fv258, Måbødalen; Hedmarken −43 %), not in towns (−29 %).
- Vertical curves: samples under the N100 floor unchanged within ±5 %; sharpest crest vs launch radius unchanged.
- Carve time per tile (CPU carve = the WebGL 2 path, editor Burst, median of 3 carves of every loaded tile), mean coarse / fine:
  Lillehammer 19.5 / 10.7 → 20.6 / 11.3 ms (+5 %), Steinberg 38.5 / 10.6 → 41.0 / 11.3 ms (+6 %), Hedmarken 15.6 / 3.4 → 16.4 / 3.7
  (+5 %), Eidfjord 3.2 / 5.9 → 3.6 / 6.4 (+14 %, small tiles), Fv258 and Måbødalen ±5 %: within the plan's +10 % for town tiles.
  Managed heap across 3 carves of every tile: the same ~2 MB of transient garbage before and after (no new allocation); the
  48-byte `CarveSegment` is unchanged, no new textures. Browser heap not measured (no web build in this round).
- Ditch A/B (`22_*_ditch_Off/Shallow/Deep` at Fv258 and Hedmarken): hardly visible — Fv258 sits on a fill there, and on flat land the
  band stands ~0.65 m over the ground, so the shallow ditch (0.5 m under the band) does not reach below the ground (cross sections:
  `scratchpad/embank/cross_sections.png`). **Owner question:** measure the ditch depth from the natural ground (a visible 0.5 m ditch on
  farmland) instead of from the shoulder edge as N200 does?
- Car's ground: `TileWorld.HeightAt` beside the ribbon evaluates the same body (`RoadHit.Body`); the tyres survey was not re-run.
- GPU vs CPU carve parity (`-previewEmbank` on the compute path, same segments, fresh carve): max |Δh| 0.1–3.8 mm on the band and
  1.3–4.7 mm on the body at Eidfjord, Fv258, Måbødalen, Hedmarken; **up to 78 mm (band) / 31 mm (body) on coarse town tiles at
  Steinberg and Lillehammer** — not explained; whether it existed before the change was not measured (the HEAD parity run failed:
  disk full). Open.
- EditMode: 1131 tests (1106 + 25 new); 1130 pass. **Failing:** `RoadTypeTests.LevelCrossingKeepsTheRoadWholeAndTheRailsRunAcrossIt`
  — a rail vertex at local (508.8, 375.3), 125 m from the mounded road, 2.4 cm under the railway bed (allowed 2 cm); it passed before.
  Two RailMesh fixes (sleepers / rail feet seated on the bed) did not move the value and were reverted. Open.
- Seen in the shots: at the Lillehammer track the drawn stream ~10 m from the road is partly hidden after the change (the 1:3 fill
  face reaches 50 % further than the old 1:2 run plus the mound); not investigated.

## 9. Review — round 2 (2026-12-14: owner's ditch decision, open issues)

- **Ditch from the natural ground** (owner): shallow 0.5 m under the natural ground (0.8 m bottom), deep 1.0 m / 0.5 m, at the toe of the
  fill face; in a cut at the band's foot (N200). The two meet where the ground is level with the band (continuous; the height moves by at
  most 2.5 mm per mm of ground, 16 with a rock back slope). `RoadBody.Height` / `RoadBody.hlsl`, `RoadBody.Claims` (a quick test equal to
  "height ≠ ground", checked over 900 k cases). Cross sections `scratchpad/embank/cross_sections.png`. Hedmarken A/B
  (`scratchpad/embank/ditch_ab_final.png`): with the verge plants hidden the shallow and deep ditch are clear channels; in the game look the
  verge's tall herbs (8.5 m band) stand in them.
- **`RoadTypeTests.LevelCrossing…`** fixed at its cause: the railway bed (a line area) was ear-clipped without Delaunay flips, so triangles
  ran from one end of the bed to the other and spread the mounded road's height 125 m along it. Strips are Delaunay-flipped now.
- **GPU vs CPU parity** is not caused by the body: the same coarse town cell (Steinberg Coarse(133,3436) 156,245) differs by 7.7 cm on
  HEAD 6bad8b5, and HEAD has a 1.0 m band difference there that the body does not have (max band: HEAD 1000 mm, now 78 mm). Lillehammer body
  max 31 mm (HEAD 12 mm, the same fine cell differs on both). Rural places: ≤ 3.8 mm band, ≤ 4.7 mm body (Fv258 body 41 mm). Probably
  equal-distance ties decided differently by GPU and CPU float maths; not fixed (pre-existing).
- **"Stream" at the Lillehammer track:** not water — the OSM extract has no waterway within 100 m; it is a paved strip (a path or service
  way) that the track's fill face now covers in the middle. Not fixed: area / path polygons do not keep the carve down (their kerb lines carve
  with the old blend; Phase 2 "junction / area kerb lines with the body's flat spec"). Real drawn streams are handled: `RoadBody.Stream` segments
  (fine tiles) keep a face or blend at the natural ground over the stream + 1 m (`CarveJobTests.StreamBesideARoad…`).
- **Tyres survey** (`-previewTyres`, HEAD → now, top rule): Lillehammer all points >2 cm 66 052 → 66 282, >5 cm 26 796 → 27 088; Hedmarken
  41 705 → 38 432, 23 546 → 21 244: unchanged / better.
- **Survey (fine, compute)**, before → now: slope roughness p50 Eidfjord 7.12 → 4.28, Steinberg 8.42 → 6.01, Lillehammer 8.23 → 5.87, Fv258
  7.39 → 3.51, Måbødalen 9.51 → 3.72, Hedmarken 7.50 → 4.24 cm; along p50 −65…−98 %; terrain above the asphalt unchanged (±1 %); worse: p99
  roughness, toe wander p90 (Fv258 2.44 → 3.48 m), sides not at the natural ground at e + 13 m (+10…50 %).
- **CPU carve time per tile — over budget:** ABBA at Lillehammer: HEAD 19.4 / 10.8 ms (coarse / fine), now 22.6 / 12.4 ms (+16 % / +15 %);
  Steinberg +16 % / +14 %, Hedmarken +15 % / +17 % (budget +10 %). Streams cost +10 % on coarse tiles until they were limited to fine tiles;
  the rest is the body itself (round 1 measured +5 %). Open.
- EditMode: 1172 / 1172 green (HEAD 1144 + 28 new).
