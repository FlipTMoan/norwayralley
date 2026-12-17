# Plan 2026-12-14 — Sidewalks (fortau) with kerbs in towns

Updated: 2026-12-14. Status: **research and design done, nothing built. Waiting for the owner's answers (§9).** Build only after the
road-bump fix that is running now in the road code has landed (it touches the same carve and ribbon files).

**2026-12-17 (owner approved, built):** town streets (`RoadMarkings.IsTownStreet`) get a kerb at the **carriageway edge**
(`Roads/KerbMesh.cs`, 0.15 m wide, 0.12 m high, drawn only: the car's ground stays flush) and the shoulder band beyond it is drawn as
pavement (Rally/Road, `RoadMarkings.KerbBit`). This answers Q5 the "real kerb-to-kerb" way without narrowing the band or the carve. A
sidewalk built by this plan starts at that kerb (move §4.1's kerb from F to the carriageway edge). OSM `sidewalk*` tags count in the
town-street test but are not in the bundle yet (Phase 4).

## 1. The request and how I read it

Owner, 2026-12-14, verbatim: *"In cities make sure there are sidewalks between road edge and houses when width is les than 5 meters.
Are there some database for sidewalks, then use that."*

My reading: in towns, where the strip between the drawn road edge and the house fronts is **narrower than 5 m**, that strip
should be a paved **sidewalk (fortau)** behind a raised **kerb (kantstein)**, not grass, verge plants or bare terrain. Where a
database says there is a sidewalk, use its position, side, width and surface. Where there is no data, use the 5 m rule.

Other readings the owner may have meant (asked in §9, Q1):
- (b) "width" = **road** width under 5 m, i.e. put sidewalks along narrow streets. I think (a) is meant, because of "between road edge and
  houses".
- (c) "less than 5 m" sets the **sidewalk's width** (fill the gap up to 5 m). I assume (a), and that the sidewalk then fills the gap up to
  the house wall (Q2).

## 2. Data findings

### 2.1 NVDB 48 Fortau: the main source. It is already in our bundle.

- **Already downloaded and baked.** The raw pages were downloaded on 2026-12-08 (`~/rally-bake/raw/nvdb/48`, 75 pages, 26 MB gz,
  `download_nvdb.py` already lists type 48). `bake_nvdb.py` bakes every finished type, so **layer `nvdb48` is in the published data
  bundle**: the manifest lists it, it is 1.8 MB in 1,425 cells, and `dict/nvdb48.json` exists. `plan_20261208_bundled_data.md` says
  "not yet baked", but that is out of date: the layer is baked, and **no game code reads it yet**. **No download and no re-bake are
  needed.**
- **Licence:** NLOD (Statens vegvesen). This is the same source as the other NVDB layers, and it is already credited in the README table,
  in Credits and on the start screen ("road data Statens vegvesen (NLOD)").
- **Counts** (raw data from 2026-12-08; live `statistikk` on 2026-12-14 says 58,138):

| | value |
|---|---|
| objects | 58,045; **4,893 km** of road-located length (`lokasjon.lengde`). The API's `statistikk.lengde` says 15,947 km; that is probably summed another way, so I use my own sum. |
| by road category (km) | kommunal **2,627**, fylke **1,854**, europa 180, riks 180, private 52 |
| own geometry (`egengeometri`) | **85 %** (49,155). The other 15 % have only the road centre line plus a side. |
| side (`sideposisjon`) | H 48 %, V 47 %, M 2 %, none 2 % |
| `Bredde, gjennomsnitt` | filled on 59 %; p5 1.0, p25 2.0, **median 2.2**, p75 2.8, p95 3.5 m |
| `Belegning` (surface) | Asfalt 90 %; Betong heller 3 %; Betong 1 %; Betongstein, Brostein, Grus, Granitt under 1 % each |
| also present | Punkthinder / Bredde punkthinder (narrowings) 4 %; Varmekabler (heated) |
| per municipality (live) | Oslo 8,378 objects; Trondheim 5,561; Bergen 3,573; Stavanger 1,462; Drammen 483; Lillehammer 535 |

- **What the line is.** The NVDB product specification for Fortau (v2.43, 2025-12-03, §4.2.2) says: *"Geometrien til fortau registreres
  som for FKB, der kantstein møter vegdekkekant"*. So the own geometry is the **kerb line** at the asphalt edge, and the sidewalk runs
  outward from it by `Bredde`. It is placed on the road it belongs to ("stedfestes på vegtrasénivå til vegen som administrativt eier
  fortauet"). As a cross-check I matched 17,779 sidewalks to NVDB 838 widths: the line lies a median 0.5–1.0 m outside half the
  `Dekkebredde`. That fits the kerb line, given how rough 838 is in towns.
- **Norm values in the same specification (from N100):** every sidewalk has a walking zone (ferdselssone) of **at least 2.0 m** and a
  kerb zone of **at least 0.5 m** measured from the outer kerb edge, so **2.5 m** at least. Older N100 and municipal road norms say the
  same: "fortau min 2,5 m". Real data is often narrower (median 2.2 m).
- **Related NVDB types.** I counted these live with tiny `statistikk` calls. None is downloaded.
  - **9 Kantstein** (kerb): 170,094 objects (Oslo 27,007; Trondheim 7,117; Bergen 9,094; Lillehammer 918). In a 500-object sample from
    Lillehammer: Materialtype on almost all of them (Granitt 45 %, the rest Betong); `Høyde over vegdekke` on only 8 % (mostly 15–16 cm);
    `Kantsteinsprofil` on 18 % (Liten fas; Holdeplasskantstein at bus stops). This would be useful for kerb material, but it is not needed.
    It is optional and needs your approval: an NVDB API bake like the others, about 170 pages and about 75 MB raw, under 6 MB baked.
  - **10 Nedsenka kantstein** (lowered kerb, points): 57,754 objects. This is optional too.
  - **49 Trafikkøy** (traffic island): 21,070 objects. Not part of this plan.
  - **174 Gangfelt** (pedestrian crossing): already in the bundle. Use it for the lowered kerb at crossings.
  - "Gang-/sykkelveg" is not an object type. It is road network with trafikantgruppe G, which we draw from OSM paths already. NVDB
    says a sidewalk along a cycle path is placed on the cycle path, not on the car road.

### 2.2 OpenStreetMap

- **Tags present in Norway** (`~/rally-bake/work/osm/norway.gpkg`, extract from 2026-12-07): 32,275 `footway=sidewalk` ways, about 22,600
  car roads with `sidewalk*` tags, and only **435** with a `sidewalk:*:width` tag. **`kerb=*` nodes are not in our extract at all**: the
  GeoPackage has only lines and multipolygons, no points.
- **What the bake keeps today:** nothing about sidewalks. `ROAD_TAGS` / `ROAD_TAGS_X` (`bake/bake_osm.py`) and `OverpassQuery.RoadTags`
  have no `sidewalk*` key, and `is_path` and the live query leave out `footway=sidewalk` ways on purpose. This is also why `RoadBody.Mound`
  says "the map data has no kerb, sidewalk or lighting tags".
- OSM is useful only as a **side flag** where NVDB has nothing (§2.3): `sidewalk=both|left|right|no|separate`. Width tags are almost never
  there. Keeping these tags would mean adding 4 keys to the roads layer and bumping `RoadsVersion`. That is a Phase 4 option.

### 2.3 Survey in four town boxes

Scripts: `scratchpad/sidewalk/clip.py` and `survey.py` (in this session's scratchpad). Road widths are approximated from the road class
or the OSM `width` tag, so treat the numbers as estimates.

| Town box | km² | car streets km | NVDB 48 kerb lines km | OSM `footway=sidewalk` km | street length with OSM `sidewalk*` tag |
|---|---|---|---|---|---|
| Oslo (10.68–10.82 E, 59.89–59.95 N) | 52.4 | 572 | **556** | 554 | 52 % |
| Trondheim (10.36–10.44, 63.40–63.44) | 17.8 | 227 | **207** | 107 | 31 % |
| Bergen (5.29–5.36, 60.37–60.41) | 17.3 | 155 | **59** | 67 | 37 % |
| Lillehammer (10.44–10.49, 61.10–61.13) | 9.0 | 88 | **34** | 35 | 4 % |

The 5 m rule, measured: I sampled every 10 m along each side of town streets and cast a ray from the drawn edge to the nearest building
within 25 m.

| Town | side length with a house < 5 m from the edge | …of that: NVDB sidewalk | OSM only | **no data** |
|---|---|---|---|---|
| Oslo | 15 % | 74 % | 6 % | **20 %** |
| Trondheim | 10 % | 33 % | 16 % | **51 %** |
| Bergen | 28 % | 7 % | 37 % | **56 %** |
| Lillehammer | 10 % | 3 % | 23 % | **75 %** |

**Conclusion.** NVDB alone covers central Oslo well and Trondheim partly. Bergen's and Lillehammer's municipal streets are mostly not
registered. So the owner's 5 m rule is needed: it will make most of the sidewalks outside Oslo, which is what was asked for.

## 3. Norm values used (cite; check the current N100 before relying on a number)

| Item | Value | Source |
|---|---|---|
| Sidewalk width | ≥ 2.5 m (2.0 m walking zone + 0.5 m kerb zone); data median 2.2 m | NVDB 48 product specification §4.2.1 (N100 illustration); municipal road norms quoting N100 |
| Kerb height (visible) | **12 cm** at ≥ 50 km/h, **10 cm** at ≤ 40 km/h; bus stop kerb 16–18 cm | N100 §D.4 (`tasks/norms_20261123_vegvesen_roads.md` l.60–63); NVDB 9 sample: 15–16 cm common |
| Lowered kerb (crossing, driveway) | **2 cm** (municipal norms: 2–3 cm) | N100 §D.4; Larvik kommune N100 summary |
| Kerb stone | about 15 cm wide on top, granite or concrete | NVDB 9 Materialtype; common practice |
| Cross slope of the sidewalk | about 2 % towards the kerb (check in N100 / N200) | practice; check |
| Edge line in kerbed streets | optional at ≤ 50 with kerb and lighting | N302 (norms file l.223) |

## 4. Design

### 4.1 One idea: the sidewalk is part of the road's cross section

NVDB defines the sidewalk as "Del av vegen". So the sidewalk is built as **a per-side band of the road itself**, not as a separate object
that fights the road for the ground. This matters for the carve: with "nearest wins", a separate sidewalk segment would be nearer than the
road's centre line for cells inside the road's outer metre, and it would lift the road edge by the kerb height. Lesson 2026-11-24 warned
about exactly this: "any extra segment kind must be flat at least as far as the roads it borders, or it wins".

Per road sample and side the graph keeps a `SidewalkSide { Width, KerbRise, Surface, Source (Nvdb | Osm | Inferred) }`. Width 0 means
no sidewalk.

Cross section on a side that has a sidewalk (u = offset from the centre line; F = `FlatHalf`, the ribbon edge):

```
 road band (as today, untouched)   | kerb |  sidewalk top                 | back face
 0 ........................... F   | F..F+0.15 | F+0.15 ... F+w           | down to ground / house pad / RoadBody faces
 height: unchanged                 | +KerbRise | +KerbRise + 2 % × distance towards the kerb
```

- **The road surface does not change** (owner's flatness rule: plane across, continuous along). The carriageway, shoulder, crown, bank
  and markings are exactly as today. The kerb's foot is on the ribbon edge. Test: with sidewalks on and off, `HeightAt` on carriageway
  plus shoulder is identical.
- **Kerb at the drawn ribbon edge**, not at NVDB's own line position. Our ribbon edge comes from NVDB 838 widths plus the shoulder, and
  these do not match FKB to the metre. Gluing the kerb to what we draw avoids gaps and overlaps. NVDB decides **where along the road**,
  **which side**, **how wide** and **what surface**. The side comes from which side of the drawn road the kerb line lies on; for the 15 %
  without own geometry, from `sideposisjon` (H/V) and `retning`.
- **The carve:** `CarveSegment` gains per-side sidewalk widths and the kerb rise. The flat band on that side is at the sidewalk height
  (minus `EdgeTuck`, as for the ribbon) out to F + w, and `RoadBody`'s faces start from there. On sides without a sidewalk nothing changes.
  The same formula goes into `CarveJob`, `Carve.compute` / `RoadBody.hlsl` and `TileWorld.HeightAt`, kept equal by the parity tests.
  `Stride` grows from 48 bytes (to 56 or 64), which touches the GPU struct layout. This is the riskiest part and why it waits for the bump
  fix.
- **The car's ground:** on the sidewalk `HeightAt` is the sidewalk top. The kerb is a **steep ramp over the kerb stone's 0.15 m width**,
  not a vertical step. The car can mount it slowly and gets a jolt at speed. The wheel force already has a kerb cue for rises above 4 cm.
  Check with the JumpTests / `GroundVyLambda`: no launch below about 30 km/h across a 12 cm kerb. No wall collider.
- **Learner mode:** the sidewalk is blocked already (`CarMayDrive` allows only the band plus shoulder). It must stay blocked, except at
  lowered kerbs at driveways, which are drivable because the driveway is a car way.
- **Mesh:** one sidewalk mesh per tile, built with the ribbon rows (same samples, same heights). Per sample and side: kerb face (2
  vertices), kerb top (2), sidewalk top (2) and a back skirt (2), so 8 vertices. Materials: granite or concrete kerb (vertex colour), and
  an asphalt top a shade lighter than the road, or concrete slabs / cobbles from `Belegning`, in one material with a vertex code.
  Estimate for central Oslo: about 11 km of sidewalk per km², so about 45 km per 2 km coarse tile. At the ribbon's sample spacing (about 4 m
  on average) that is about 90k vertices and **one draw call per tile**. Build it only for tiles in the near ring (like the verge layer);
  far tiles keep today's look. Frame-time budget check per `optimize-web-frame-time`.
- **Bridges and tunnels:** no sidewalk in phase 1–3, even where NVDB has one, because the decks have their own 25 cm kerb and rail.
  Phase 4: widen the deck on that side.

### 4.2 Data path (NVDB 48, then OSM side flags)

1. `NvdbSource.FetchSidewalks(bounds)` with `FetchObjects(48, …)`: the bundle first, then the API (the same pattern as `FetchSurfaces`).
   The parser `ParseSidewalk` reads the kerb line (or the road line plus side), `2241` width (default **2.5 m**, clamped 1.0–5.0; 0 or
   negative means default), `5637` surface, and the `_side` / `_dir` values that are already kept in the bundle.
2. `RoadGraph` matches each line to the drawn road whose ribbon edge is within 3 m of it (same layer: ground). It projects the start and
   end to arc length and fills `SidewalkSide` on the samples in between. This is the same flow as `RoadWidths.PerSample` for 838.
   Lines that match no drawn road (unmatched, or on a cycle path) are dropped and counted in the log.
3. NVDB **wins** for every road stretch that has any NVDB 48. On a stretch where NVDB has a sidewalk on one side only, the other side is
   not inferred: NVDB is complete per stretch when it is registered at all. (Q4)
4. Phase 4, optional: OSM `sidewalk=left|right|both` gives the side where NVDB has nothing, at 2.5 m width. `sidewalk=no|separate` turns
   inference off on that side.

### 4.3 Inference path (the owner's 5 m rule) for streets without data

- **Town street:** the road body's town definition (`RoadBody.Mound(...) == 0`: limit ≤ 50, residential / living street, tertiary /
  unclassified at ≤ 50), **and** built-up ground (`LandcoverSplat.Built` or `Residential`, as `VergeRules.Built`), **and** not a service road,
  driveway, track, bridge or tunnel. Pedestrian streets are already all paved.
- **The gap**, per sample and side: distance from the ribbon edge (F) along the normal to the nearest **drawn** house wall within 25 m.
  "Drawn" means the same keep rule as `Buildings.BuildSteps` (the 8 m centre rule, `MaxPerTile`, `KeepNearRoadM`, tunnels), so the
  sidewalk never runs to a house that is not there. The same predicate is shared, not copied.
- **Rule:**
  - gap < **1.0 m**: no sidewalk. The house stands at the road, as in old narrow streets (Bergen, Sørland towns). Asphalt runs to the
    wall. (Q3)
  - 1.0 m ≤ gap < **5 m**: a sidewalk **filling the gap to the house wall**. It is cut to the footprint, so it never goes inside a house.
    (Q2: or a 2.5 m sidewalk and leave the rest as today.)
  - gap ≥ 5 m, or no house: as today. No sidewalk without data.
- **Smoothing:** runs shorter than 8 m are dropped and gaps shorter than 6 m are filled, so the kerb does not flicker in and out between
  houses. The width changes along the road by at most 1 m per 5 m (a soft taper at the back edge, never at the kerb).
- **Order and determinism:** houses arrive after the road graph. The inference therefore runs in the tile's building step, beside the
  house pads that feed the carve today. It writes `SidewalkSide` for the samples of that tile and asks for a re-carve, as the pads do. To
  keep a street the same across a tile seam, the gap is measured against the footprints within 25 m of the sample whatever tile they
  belong to. The bundle cells give footprints with a margin; checking this is the Phase 0 spike. The result is a pure function of the
  footprints and the road, and it is tested across seams.

### 4.4 Junctions, driveways, crossings, stops

- **Junctions (Phase 3):** the sidewalk follows the junction piece's corner kerb arc (`JunctionPatch.KerbP`), offset outward by w, and
  joins the two arms' sidewalks around the corner. In Phase 2 the sidewalk ends at the piece's seam with a short lowered end ramp, which is
  where a pedestrian crossing would be anyway.
- **Driveways** (OSM `service=driveway` meeting the street): the kerb is lowered to 2 cm over the driveway width + 1 m with 1 m tapers,
  and the sidewalk continues across. This is Norwegian practice.
- **Crossings** (NVDB 174, in the bundle): the kerb is lowered to 2 cm on both sides over the crossing's width (default 3 m).
- **Bus stops** (Phase 4): bus stop kerb 16–18 cm where NVDB 487 / 9 says so.

### 4.5 What else moves

- **Verges, trees, boulders:** nothing grows on a sidewalk. The verge band starts at the back edge (`VergeBuilder` / `ScatterJob` mask from
  the road's per-side width). Today built-up land already gets only a 6 m mown strip.
- **Street lights and signs:** posts stand **on** the sidewalk, 0.5–1 m from the kerb (N100 kerb zone / furnishing zone), with their foot
  at the sidewalk top. They stay where they are today (`FlatHalf + 1 m`), but their base height comes from the sidewalk. Fences and power
  lines are unchanged.
- **House pads:** the pad's smoothstep blend (6 m) meets the sidewalk's back face. The sidewalk band has priority, so a pad never lifts or
  sinks the sidewalk. Where the house floor and the sidewalk differ (Bergen slopes), the back face is a short step or retaining edge, as on
  real streets.
- **Markings:** unchanged. N302 allows no edge line at ≤ 50 with kerb and lighting, which is a later option.
- **Ribbon shoulder:** on a kerbed side the ribbon's shoulder is drawn as plain asphalt (no ravelled gravel edge), because a kerb stands
  there. Option for later (Q5): narrow the shoulder to the norm's 0.25 m kerb clearance on kerbed sides, so the street has its real width.
  That changes road width, carve and car ground, so it is deliberately not in this plan's first phases.
- **Switch for A/B:** `&sidewalk=off|data|all` (default `all`) for shots and frame-time comparisons, the same pattern as `&ditch=`.

## 5. Phases

### Phase 0 — decisions and spike (no shared-tree edits)
- [ ] Owner answers §9.
- [ ] Check NVDB's kerb line against Norgeskart orthophoto / FKB on 3 streets (Oslo Thereses gate, Trondheim Kongens gate, Lillehammer
      Storgata).
- [ ] Spike in the scratchpad: can the building step see the footprints across a tile seam (margin)? Measure the inference's ms per
      tile in Oslo and Bergen.
- [ ] Plot the combined cross section (road band, kerb, sidewalk, back face, RoadBody faces, ditch off) on flat, uphill-side and
      downhill-side ground before building (lesson 2026-12-13: plot the combined section first).

### Phase 1 — data path (NVDB 48)
- [ ] `ParseSidewalk` + `FetchSidewalks` (bundle, API fallback) + tests on real objects (own geometry, without own geometry, H/V,
      width defaults, surfaces).
- [ ] `RoadGraph`: match to drawn roads, `SidewalkSide` per sample and side, log of matched and unmatched km per tile.

### Phase 2 — the built sidewalk
- [ ] `CarveSegment` per-side band (+ stride), `RoadBody` / `CarveJob` / `Carve.compute` / `TileWorld.HeightAt` + parity tests.
- [ ] Car ground: kerb ramp, sidewalk top; learner mode blocked; JumpTests across the kerb at 10 / 30 / 50 km/h.
- [ ] Sidewalk mesh (kerb, top, back skirt) per near tile; materials by surface; plain-asphalt shoulder on kerbed sides.
- [ ] Verges, trees and boulders off the sidewalk; light and sign bases on the sidewalk top.
- [ ] End ramps at junction seams; `&sidewalk=` switch.

### Phase 3 — inference and corners
- [ ] Town predicate, gap measurement against drawn houses, rule §4.3, smoothing, cut at footprints; seam determinism tests.
- [ ] Corner wraps along the junction kerb arcs; lowered kerbs at driveways and NVDB 174 crossings.

### Phase 4 — options (each one only if the owner wants it)
- [ ] OSM `sidewalk*` tags in the roads layer (`ROAD_TAGS_X`, `OverpassQuery.RoadTags`, `RoadsVersion` 4; re-bake roads).
- [ ] NVDB 9 Kantstein (material, height) and 10 Nedsenka kantstein: an API bake (needs approval, about 75 MB raw).
- [ ] Bus stop kerbs; sidewalks on bridges; real kerb-to-kerb width (narrow shoulder, Q5).

### Phase 5 — docs and checks
- [ ] README "Data sources" row: add "sidewalks (fortau)" to the NVDB row (and the OSM row if Phase 4's tags are used); Credits
      NVDB line: add `Fortau` 48 (and 9/10 if baked). The start-screen credits line ("road data Statens vegvesen (NLOD)",
      `Hud.uxml`) already covers it, and stays as it is unless a new source is added.
- [ ] Help text (learner mode: "sidewalks are not drivable"), CHANGES.md, ARCHITECTURE.md (road cross-section diagram),
      `unity/README-world.md` roads section, `RoadBody.Mound` comment ("no sidewalk tags" is no longer true),
      `plan_20261208_bundled_data.md` (48 is baked).
- [ ] Review sheet (`build-asset-review-sheets`): kerb and sidewalk beside photo references of a Norwegian town street.

## 6. Tests and surveys

- **Unit:** the parser; matching and side; width defaults and clamps; the cross-section formula (kerb ramp, 2 % fall, back face);
  `HeightAt` CPU = GPU (parity); the inference rule on synthetic streets (gap 0.5 / 3 / 4.9 / 5.1 m; house cut-out; smoothing).
- **Road unchanged:** with `sidewalk=off` and `all`, the road surface (carriageway + shoulder) samples are bit-identical on Oslo and Bergen
  tiles. RoadCover, RoadContinuity and JunctionMesh pass unchanged.
- **Nothing above the sidewalk:** no terrain, verge, tree or pad above the sidewalk top inside its band, on coarse and fine tiles, during
  and after streaming (check 4 of `check-road-surface-norms`).
- **Kerb continuity:** along each sidewalk the kerb top's step between neighbouring samples is under 2 cm, apart from the deliberate
  lowered-kerb tapers. No gap between the kerb foot and the ribbon edge (under 1 cm). No sidewalk inside a house footprint.
- **Coverage survey** (same method as §2.3, in-game version): % of town side length with a house < 5 m from the edge that has a sidewalk.
  Goal **≥ 95 %**, the rest being gaps < 1 m and runs under 8 m. Report it per source (NVDB / inferred).
- **Car:** JumpTests across a 12 cm kerb; learner mode never lets a wheel onto a sidewalk; drive Oslo, Trondheim, Bergen and Lillehammer
  streets in the browser at the limit and look at the `jump:` log.
- **Frame time:** central Oslo and Bergen, `sidewalk=off` vs `all`, in the web build: the extra draw calls (1 per near tile),
  vertices, build ms per tile, and the 95th-percentile frame time within budget.

## 7. Downloads

**None needed.** NVDB 48 is already in the published bundle. The only optional download is NVDB 9 Kantstein (and 10), Phase 4: an API bake
with `download_nvdb.py` (polite, 2 workers, generic X-Client), about 170 + 58 pages and about 100 MB raw in `~/rally-bake/raw`, under
8 MB baked. It needs your approval first. Disk had 258 GB free on 2026-12-14.

## 8. Risks

- `CarveSegment` stride and GPU layout change while another agent works on road bumps: wait until that lands, then rebase.
- Houses arrive after roads: the inference forces a re-carve of town tiles (as pads do). Watch for streaming hitches (`WorkBudget`).
- The kerb at the ribbon edge makes town streets as wide as drawn today, which is 1.5–3 m wider than reality because of the shoulder
  (Q5).
- Very steep town streets (Bergen): the sidewalk follows the road's long profile, and its back face can be tall next to sloping plots.

## 9. Questions for the owner

1. **Reading:** "width less than 5 m" = the gap from the road edge to the house front (my reading), not the road's width?
2. **Fill:** where the gap is under 5 m, should the sidewalk **fill the whole gap to the wall** (my default), or be a standard 2.5 m
   sidewalk with the rest left as today?
3. **Very narrow gaps:** under 1 m, should we draw no sidewalk (the house at the asphalt, as in old towns), or always at least a narrow
   sidewalk?
4. **Data vs rule:** where NVDB registers a sidewalk on only one side, should the 5 m rule still add one on the other side? I propose
   no: NVDB wins per stretch.
5. **Real street width:** keep the kerb at today's drawn edge (safe, no road change), or later narrow the shoulder on kerbed sides to the
   real kerb-to-kerb width?
6. **Optional data:** bake NVDB 9 Kantstein / 10 Nedsenka kantstein (about 100 MB raw API download) for kerb material and lowered
   kerbs, and keep OSM `sidewalk*` tags? Both are optional; the plan works without them.
7. **Can the car drive up on the sidewalk** (slowly, with a jolt) in normal mode? I propose yes, with no wall; learner mode keeps it
   blocked.

## 10. Owner decisions (2026-12-14)
1. "Make sure all sidewalks in the NVDB are drawn." — the NVDB 48 data path is the priority and must cover every NVDB
   sidewalk (all 58 k objects, with or without own geometry; side-only ones placed on their side of the road); the 5 m
   inference fills streets without data.
2. Width: **fill the gap to the house wall** where the gap is under 5 m (no sidewalk under 1 m — house at the asphalt).
3. Kerb at **today's drawn road edge** (road surface untouched); narrowing to the real kerb-to-kerb width is a later step.
4. The car **may mount the kerb slowly, with a jolt** (wheel-force knock); learner mode keeps it off.
Defaults kept (owner did not object): Q4 no inferred sidewalk opposite a one-sided NVDB one; Q6 optional NVDB 9/10 kerb
bake and OSM sidewalk tags not now.
Timing: build after the road-bump fix lands (carve segment layout change).
