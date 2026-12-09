# Plan: more realistic houses and trees (2026-12-09)

_Status: research and design done, prototypes in the scratchpad. No game code changed. Implementation waits until Unity is
free (other agents hold the Unity lock)._

Owner (2026-12-09): "while Unity is busy, work toward more realistic houses and trees."

Source paths are under `unity/Assets/_Rally/` unless they start with `tasks/`, `bake/` or `legacy-js/`. Tags: **[S]** a
published source (§7), **[M]** measured here (OSM extract, the bundle, NIBIO WMS), **[P]** the photo survey in
`tasks/plan_20261202_norwegian_houses.md` §3, **[E]** my estimate, to check against shots.

---

## 0. Summary: the top changes

**Houses**, ranked by what the driver would notice:
1. **Show all the houses (H1).** A coarse tile (2048 m) keeps at most 220 buildings (`Buildings.MaxPerTile`), and the
   parser stops at 440 (`OverpassSource.MaxBuildings`, applied to the bundle too). Both pick by OSM id, so the cut is
   arbitrary. Real tiles hold 1 258–3 128 buildings **[M]**, so towns and suburbs show **7–12 %** of their houses, scattered
   at random. Fix: a higher cap, houses nearest the road first, and a cheap far LOD. Effort M.
2. **Eaves and verge overhangs with a fascia (H2).** Today the roof starts at the wall line, so there is no overhang, no
   shadow line under the eaves and no roof edge. That shadow line is the strongest single cue for a "house" silhouette at
   50–80 km/h. Effort S.
3. **Build the roof shapes the style already picks (H3).** `HouseStyles.For` picks hipped, gambrel and skillion roofs, but
   `Buildings.Build` builds every pitched roof as a gable. The `Chimney`, `Dormer` and `Balcony` flags are set and never
   drawn. Effort M.
4. **Farm tun and naust (H4).** Infer the farmhouse, the stabbur and the barn's låvebru and high grunnmur from neighbours,
   since only 2 buildings in Norway are tagged `stabbur` **[M]**. Turn the 104 389 boathouses **[M]** to face the water.
   Effort M.
5. **Churches read as churches (H5).** Add a west tower and spire, and add the missing `building=religious` (3 729 in
   Norway **[M]**) to the church family. Effort S–M.
6. **Region and era profiles (H6).** Gjenreisning houses in Finnmark and Nord-Troms, the trønderlån proportions and plinth
   height by era. Garages take their house's colour. Effort S.

**Trees**, ranked the same way:
1. **Stand height and density from SR16 (T1).** Read `SRRHOYDEO` (dominant height) and `SRRTREANTALL` (stems/ha) next to
   the two layers we read now. Then young stands and clearcuts are low and mature forest is tall. Today every spruce is
   22 m × 0.64–1.38. Effort M.
2. **A denser forest edge along the road (T2).** The scatter gives at most about 4.5 trees per 16 m cell at full crown
   cover (176/ha), then scales the whole tile down to 12 000 trees. Real mature stands have 600–1 500 stems/ha **[S]**.
   Fill a 40–80 m band beside the drawn road at the real density and thin it behind. Effort M.
3. **More deciduous species (T3).** Add grey alder along streams and on lowland field edges, aspen in clones, rowan as
   scattered single trees, and broadleaves (oak, ash, maple, hazel) in the boreonemoral zone (`Bioclimate` BN). Effort M.
4. **Tree line by coast and continentality (T4).** Use the existing `Bioclimate` section instead of latitude alone.
   Effort S.
5. **Forest canopy on far ridges (T5).** Past the 900 m draw distance, raise the drawn terrain by canopy height × cover
   in the clipmap vertex shader, render only. Effort M.
6. **Gardens, seed trees, clearcut slash, birch avenues (T6).** Effort S–M each.

The prototypes (§3) are in
`/tmp/claude-1000/-home-pc-git-norwayralley/25af83f8-95f3-4924-b2e5-dc89686f7e40/scratchpad/houses-trees/`:
`gen.py`, nine OBJ files, nine PNGs, `sheet.png`, and `tools/density.py` for the per-tile building counts.

---

## 1. Houses

### 1.1 What makes a building read as Norwegian from a car

At driving speed the driver reads, in this order: **silhouette** (proportion, roof pitch, overhang, chimney), **wall
colour against the roof**, **white trim lines** (corner boards, window surrounds, eaves board), **the plinth**, then the
window rhythm. Boards and sash bars only register near or when stopped.

| Type | Where | Footprint and storeys | Roof | Walls and trim | Plinth and extras | Sources |
|---|---|---|---|---|---|---|
| **Sørlandshus** (white clapboard coast town) | Agder coast: Lillesand, Grimstad, Arendal, Mandal | 8–12 × 6–8 m, 1½–2 storeys, eaves low (4.5–5.5 m), tight street rows with gable or eaves to the street | gable 35–45°, red or orange clay tile (Sørlandet red tile 44 % [P]) | white 85 % [P], horizontal boards, white trim | low stone plinth 0.3–0.5 m; small eaves 0.2–0.35 m; empire doorway | [P], [S1] |
| **Vestlandshus** | Rogaland–Møre, steep plots | narrow 7–9 m deep, 1½ storeys with a wall dormer (ark/kvist) on the long side | gable 35–45°, slate (Vestlandet slate 20 % [P]) or dark tile | white or light, horizontal boards | **tall plinth on the downhill side (1–2 m)**, basement doors in it | [P], [E] |
| **Naust / sjøhus / rorbu** | shore everywhere; rorbu in Lofoten | naust 4–6 × 8–12 m, one low storey (eaves 2–2.8 m), **gable end to the water**, rows of 3–10 | gable 35–45°, slate, turf or corrugated sheet | tarred dark, red or unpainted boards, vertical | stone walls on the lower part, a big gable door; rorbu on posts over the water | [E], OSM `building=boathouse` 104 389 [M] |
| **Trønderlån** | Trøndelag, Nordmøre, (Nordland "nordlandslån") | **long and narrow**: 14–22 × 6–7 m (L/D ≥ 2.5), **2 full storeys**, one room deep; lower and shorter on the exposed coast, higher and longer inland | gable 28–35° [E], dark tile or slate, small chimney(s) on the ridge | white, horizontal boards, white trim, 7–10 even window bays | plinth 0.5–0.8 m, a porch (gang) with its own small gable at the middle of the long side | [S2] |
| **Gjenreisningshus** (post-war rebuild) | Finnmark, Nord-Troms (1945–60) | compact 8 × 7.5 m, **1½ storeys** on a **high grunnmur (~1 m, cellar)**, built from a small set of type drawings | steep gable ~40–45° [E], dark | pastel and strong colours (green, yellow, blue, white) [E], horizontal boards | one central chimney | [S3], [S4], [S5] |
| **Farm tun** | farm valleys everywhere | farmhouse (våningshus) 1½–2 storeys, white (60 % [S NIBIO via P]) or yellow; **låve** 25–40 × 12–15 m; **stabbur** 4–6 × 4–6 m; a few outbuildings round a yard | låve gable 35–40° (gambrel ~10 %), grey metal / dark tile / red tile / eternit; stabbur steep 35–45°, overhang 0.5 m | låve red 77 % [P] with white corner boards and door frames; stabbur tarred brown or red | **låve: high stone/concrete grunnmur (the fjøs below, 2–3 m) and a låvebru (earth ramp + bridge) to the loft, usually on the uphill side**; stabbur on posts (stabber, 0.6–0.9 m) with the upper storey jutting 0.3–0.6 m all round, a free stair | [S6], [S7], [P] |
| **Feltbebyggelse** (1960–90 estates) | every town edge | 1½-storey type houses or split levels, 10–12 × 8–9 m, often a basement storey (sokkel) | gable 22–30° (1950–80 62 % 26–35° [P]), dark concrete tile | white, brown stain (1970s), light grey; trim white or dark | **visible plinth 0.6–1.2 m** where there is a basement; a carport or garage in the same colour | [P], [E] |
| **New houses (2000+)** | everywhere | 2 storeys, boxy, often skillion or low-pitched | ≤ 25° 30 %, skillion common on terraces | grey 50 %, natural wood 17 %, black 3 % [P]; trim same as wall 50 % | low plinth 0.3 m, large panes | [P] |
| **Town centre** | Oslo, Bergen, Trondheim, Stavanger and every county town | 3–5 storey blocks on the street line, ground-floor shops; 1880–1930 brick and stucco (pusset) in the big cities, wooden 2-storey rows in smaller towns | hipped or gable, dark; mansards in the cities; flat roofs on post-war blocks | stucco white/ochre/grey, brick red; shop fronts with large glass | no plinth on the street; balconies on blocks | [P], [E] |
| **Churches** | every parish | **long church** (langkirke) 20–35 × 10–14 m with a **west tower and spire** (20–45 m), or an octagonal church with a central tower; stone churches in towns; stave churches are rare landmarks | steep 45–55°, slate or dark | white (85 % [P]) wooden, or stone/brick | high plinth, tall windows | [P], [E] |
| **Cabins (hytter)** | above the tree line, by water | 6–10 × 5–7 m, 1 storey; clusters | gable 22–30°, turf 30 %, dark | dark brown or black stain, natural wood | on posts or a low stone base on slopes | [P] |

**Measurable parameters (the design targets):**
- Storey height 2.6–2.8 m. Eaves ≤ 8 m and ridge ≤ 9 m for houses (PBL) [S, plan_20261202].
- Overhang: eaves 0.3–0.5 m on 99 % of detached houses [P], 0.5–0.8 m on sveitserstil and barns [E]. Verge (gable)
  0.15–0.35 m [E]. None on 83 % of large apartment blocks [P].
- Pitch ranges by era as in `HouseStyles.DetachedPitchByEra` (pre-1950 81 % at 36–45°, 1950–80 62 % at 26–35°) [P].
  Gjenreisning ~45° [E], trønderlån 28–35° [E], barn 35–40°, stabbur 35–45° [E].
- Window rhythm: one bay per 2.5 m (1950–80) or 3.2 m (2000+) [P, already `WindowSpacing`]. Trønderlån has 7–10 even
  bays across 2 storeys. Gable-end windows are fewer and smaller.
- Corner boards 0.12–0.15 m white. Fascia (eaves board) 0.18–0.25 m. Window surround 0.09 m (shader already).
- Plinth (grunnmur): 0.3–0.5 m on slab houses, 0.6–1.2 m with a basement (1950–90 and gjenreisning), 2–3 m on barns
  (fjøs), downhill side more [P, E].
- Chimney: 36 % of pre-2000 detached [P]. Brick or rendered, 0.6–0.8 m square, 0.8–1.2 m above the ridge, near the
  ridge [E].
- Colours by era and region: already in `HouseStyles.HomeWallByEra` × `WallRegionX10` [P]. Missing: gjenreisning pastels,
  garages following their house.

### 1.2 What data drives them

| Data | Availability **[M]** | Use |
|---|---|---|
| OSM `building=*` | 4 191 139 building polygons in Norway (extract of 2026-12-08). Top values: house 1 098 057, garage 871 332, cabin 472 153, shed 279 592, barn 209 099, farm_auxiliary 204 741, yes 182 925, farm 145 858, terrace 132 020, semidetached_house 116 856, **boathouse 104 389**, apartments 77 122, garages 64 987, warehouse 39 365, …, **religious 3 729**, church 2 034, chapel 1 033, cathedral 12, **stabbur 2** | kind (`Buildings.FamilyFor`, `HouseStyles.KindFor`) |
| `building:levels` | 216 383 (5.2 %) | storeys (already used) |
| `roof:shape` | 38 618 (0.9 %): gabled 29 818, flat 3 735, hipped 3 090, skillion 632, half-hipped 440, pyramidal 263, saltbox 214, gambrel 92 | **not read yet**: baked in the bundle (`bake_osm.py POLY_TAGS roof_shape`), arriving in `poly.Tags` |
| `start_date` | 5 915 (0.14 %) | era (used) |
| `height` | 10 588 (0.25 %) | eaves (used) |
| `roof:colour`, `building:colour` | 5 779, 5 998 | **not read yet**: in the bundle, use when present |
| Buildings per 2048 m coarse tile (bundle `osmb`, `tools/density.py`) | Bergen Fana suburb 3 128 (house 1 166, garage 871, shed 338, terrace 223); Lillehammer centre 2 584; Lillesand 1 767; Vågåmo 1 258; Honningsvåg 583; Stjørdal farm land 175 (barn 45, house 41, farm_auxiliary 32, farm 26) | the cap in H1 |
| Matrikkelen (Kartverket cadastre: building type code, year built, storeys) | **Not open**: building-level data are restricted (licensed through Kartverket/Geonorge for public bodies and approved users) **[E, unverified for 2026]**. The open Geonorge "FKB-Bygning" and "Bygningspunkt" products carry the building type code (bygningstype, e.g. 111 detached house, 241 barn/driftsbygning) but no year **[E, to verify]** | phase 6 candidate: bake the bygningstype per footprint, which would beat inference for farmhouses, barns, naust and churches |
| SSB building statistics (Bygningsmassen, table 06513 and others) | open, per municipality: counts by type and year-built class | per-municipality era priors instead of the national shares (phase 6) |
| Kartverket DOM (surface model) | open, already planned (plan_20261202 phase 4, **not done**) | eaves, ridge and ridge direction |
| Region from coordinates | `HouseStyles.RegionAt` (lat/lon boxes, per tile centre); `Geo/Bioclimate` (1 km grid, zones/sections) | add a Finnmark/Nord-Troms sub-region for gjenreisning (lat ≥ 68.8 and lon ≥ 16.5, or the Troms+Finnmark county box) |

### 1.3 What the game does now (code)

- **Kind:** `Buildings.FamilyFor` (`Runtime/World/Buildings.cs:54`) maps tags to church / barn / shed / boathouse / cabin /
  block / big / house. `HouseStyles.KindFor` (`HouseStyles.cs:93`) maps the family to `HouseKind`. `religious` is missing
  from `ChurchTags`, so it falls to the area rules. `boathouse` becomes `Shed` (65 % gable, 30 % skillion, 5 % flat) with
  no orientation rule. `farm` is the only way to get a `Farmhouse`, and 1.1 M houses on farms are tagged `house`.
- **Style:** `HouseStyles.For` (`HouseStyles.cs:122`) picks colours, era, shape, pitch, covering, windows, cladding,
  storeys and the flags from the survey tables, seeded by the OSM id. It is good and tested (`HouseStyleTests`, golden
  hash, `Generator = 2`).
- **Geometry:** `Buildings.Build` (`Buildings.cs:134`):
  - walls are one quad per footprint edge, from `h − sink` (sink = 0.4 + slope × size/2) to the eaves;
  - **roofs**: a box gable, or cross gables over ≤ 6 rectangles (`RoofParts`), or flat. `style.Shape` is only checked for
    `Flat`. Hipped, Gambrel and Skillion are drawn as gables;
  - **the roof slopes start at the wall top (`P(from)` at `y1`), with no overhang, no thickness, no fascia, no soffit**;
  - **no chimney, dormer or balcony geometry**: `HouseStyle.Has(Chimney/Dormer/Balcony)` is never read in `Buildings.cs`.
- **Shader:** `Resources/House/House.shader` draws boards, brick, logs, render, panels, roof coverings (tile, slate,
  standing seam, membrane, eternit, turf), corner boards and fascia band, windows per storey with sash bars and sky
  reflection, the door, and a fixed plinth of 0.4 m (`plinth = … uv.y − 0.4`). Detail fades with distance. No lit
  windows at dusk.
- **Budget:** one merged mesh, one draw (plus shadows) and one MeshCollider per coarse tile. Vertex 60 B
  (pos 12, normal 12, colour 4, uv 8, P1 16, P2 8). A gable box is 14 triangles. ≤ 220 houses per tile is about 3–6 k
  triangles per tile.
- **The cap:** `Buildings.MaxPerTile = 220` (`Buildings.cs:43`, `break` at `:145`) and `OverpassSource.MaxBuildings = 440`
  (`Geo/Osm/OverpassSource.cs:18`, `:203`; the bundle path keeps the same order, `Bundle/BundleSource.cs:372`). Both keep
  the first N **by OSM id**.

### 1.4 Ranked changes (houses)

Budget targets for WebGL 2 (GLES 3.0), per coarse tile: **≤ 2 draws for houses (near + far LOD) plus shadows, ≤ 150 k
house triangles in the densest tile, ≤ 8 MB of house vertex data per tile**, and the `.ov.buildings` step within its
WorkBudget slices (measure, then split into iterators like `RibbonMesh.BuildSteps` if needed).

| # | Change | Why | Effort | Tris/house | Per-tile cost |
|---|---|---|---|---|---|
| **H1** | **Show the houses.** Drop `MaxBuildings` at parse time (keep a 6 000 safety cap). In `Buildings.Build` sort by distance to the nearest drawn road (`roads.Nearest`), take all within 150 m of a road and the rest up to a tile cap of ~3 500. Build **two meshes per tile**: *near* (full: overhangs, chimneys, parts) and *far* (box + plain gable, no overhang/chimney, buildings < 25 m² dropped), switched by tile distance (near ≤ 1.2 km). **MeshCollider only on the near mesh's houses within 60 m of a road**; the rest rely on `Footprints.PushOutOfSet` (already active within 50 m of the car). Vertex slimming 60 → 44 B: normal as `SNorm8×4`, UV0 as `half2`, P1 keeps float4 (trim RGB24 needs it), P2 half4 | Towns show 7–12 % of their buildings today [M]: the biggest realism gap | M | near ~40–60, far 14 | Fana: 3 128 × ~50 ≈ 156 k tris near; far ≈ 35 k; vertex ≈ 3 128 × ~100 verts × 44 B ≈ 13.8 MB near → **must** split near/far or cap near at ~2 000 (8.8 MB). Rural tiles: no change |
| **H2** | **Overhangs, fascia, soffit.** In `Slope()` move the eaves line out by `over_e` along the wall's outward normal and down by `over_e·tanθ`, extend the ridge ends by `over_g`; add the soffit (underside), fascia and verge boards in the trim colour (house material mode 0 with trim = wall code, or a new mode 3 "trim" for flat trim colour). Overhang from the style: 0.35–0.5 m houses, 0.5–0.7 m barns and sveitserstil, 0.1 m blocks, 0 flat roofs (new `HouseStyle.OverhangCm`, `Generator` 3) | The shadow line under the eaves and the thick roof edge are what make a box read as a house from 100 m | S | +12 per gable part (16 vs 4) | +2.6 k per 220 houses |
| **H3a** | **Hipped / half-hipped / pyramidal** on box footprints: ridge shortened by `span/2` at each end (hipped) or the top third (half-hipped), with hip triangles in the roof covering. Skillion: one slope from the high long wall, walls follow. Gambrel (barns): two pitches per side (60° lower third, 25° upper) | The style already picks them (detached 6 % hipped, pre-1950 apartments 30–50 % hipped, terraces 30 % skillion, barns 10 % gambrel); today all are gables. Pre-1950 town blocks and villas need hips | M | hip 6, skillion 6, gambrel 8 (vs gable 4) + overhang | small |
| **H3b** | **Chimney** (10 tris, a box from 1.2 m under the ridge to 0.9 m over it, brick/render code) when `Has(Chimney)`, at a seeded position along the ridge (0.3–0.7 of its length). **Dormer / ark** (14–18 tris) when `Has(Dormer)`: a small gable on one long slope, front flush with the wall (Vestlandet ark style) | Chimneys are 36 % of pre-2000 houses and visible on the skyline | S–M | +10 / +16 | ~+1 k per 220 |
| **H3c** | **OSM `roof:shape`, `roof:colour`, `building:colour`** override the pick when present (0.9 % / 0.14 % / 0.14 % of buildings [M], but they cluster in towns where mappers are active) | Cheap correctness | S | 0 | 0 |
| **H4a** | **Farm tun inference** (pure function over the tile's buildings, after the parse): a `house`/`yes` within 80 m of a `barn`/`farm_auxiliary` ≥ 150 m² → `Farmhouse`; a `farm_auxiliary`/`shed`/`storage`/`yes` of 12–40 m², near-square (aspect ≤ 1.4) within 60 m of that farmhouse → **`Stabbur`** (new `HouseKind`, 30–40 % of tun get one [E]); the biggest `barn`/`farm_auxiliary` of the tun (≥ 200 m²) → **barn with grunnmur 2.6 m and a låvebru** on its uphill long side (ramp length from the slope: `max(3, 2.6 − uphill drop)` m, 7 m wide) | A farm reads by red barn + white house + stabbur; the låvebru and high fjøs plinth are the barn's signature (site-norwegian-structures skill) | M | stabbur ~90 (posts 4-sided, 6 posts), låvebru +8 | rural tiles only: tens of farms |
| **H4b** | **Naust:** `boathouse` within 40 m of water/sea (the tile's water polygons, ground < 3 m) → ridge **perpendicular to the shore** (gable to the water), eaves 2.4 m, gable 40°, colour red / tar-black / grey wood, a big door on the water gable (shader door on a gable: `doorU` on the short edge). Rows keep their OSM footprints | 104 k naust line the fjords and the coast roads | S | 30 | small |
| **H5** | **Churches:** `religious` into `ChurchTags`; for `Church` kind with footprint ≥ 150 m² and L/D ≥ 1.6, a **west tower** (square, D/3 side, to eaves + 6 m) with a **spire** (pyramid, 8–15 m) on the short side away from the road's far end (no orientation data: west end = the end with smaller easting × cos of the axis, i.e. the western one). Octagons stay as the footprint with a pyramidal roof (H3a). Tall windows (shader: storey 4.5 m) | A church is the one landmark in every village, and today it is a white box | S–M | +40 | 1 per village |
| **H6a** | **Region and era profiles:** new sub-region Finnmark/Nord-Troms → era prior 1945–60 boosted (houses pre-1950 → 5 %, 1950–80 → 60 %), 1½ storeys 70 %, pitch 40–45°, plinth 1.0 m, pastel wall weights (green, yellow, blue, white). Trøndelag farmhouses: L/D ≥ 2.2 → 2 storeys 85 %, pitch 28–35°, 8+ bays. Sørlandet: red tile ×4 (exists), low eaves | The north and Trøndelag look like Østlandet today | S | 0 | 0 |
| **H6b** | **Plinth height as a style parameter** (UV or P2.w reuse): 0.3 m (2000+), 0.6–1.2 m (1950–90 with basement 50 % [E]), 1.0 m gjenreisning, 2.6 m barns; downhill sink as now | Norway's visible grunnmur [P 97 %] varies a lot; 0.4 m fixed is flat-looking | S | 0 | 0 |
| **H6c** | **Garages and sheds take the colour of the nearest house within 30 m** (70 %, plan_20261202 §3.1 [E]); else the table | 871 k garages are the second most common building [M]: random colours next to their house look wrong | S | 0 | 0 |
| H7 | Lit windows at dusk and night (a hash per window, 30–60 % lit, warm 2700 K, `SkyAndTime` drives a global) | Rooflines readable in the long winter dusk (towns skill) | S | 0 | shader only |
| H8 | Verandas and balconies (`Has(Balcony)`): a slab + posts on the long side (houses) or slabs per storey (blocks) | Verandas are very Norwegian, but small at speed | M | +20–30 | later |
| H9 | Shop fronts: `retail`/`commercial` in town centres with ground-floor large glass and a fascia sign band (shader) | Town centres | S | 0 | shader only |
| H10 | DOM eaves and ridge (plan_20261202 phase 4) | Real heights and ridge direction | L | 0 | network |

---

## 2. Trees and forest

### 2.1 Species by region and altitude, and their silhouettes

- **National shares (volume):** spruce 44 %, pine 31 %, deciduous 25 % (SSB Landsskogtakseringen 2024/2025) [S8]. By
  area the deciduous share is much higher in the north and west: Troms has 88 % deciduous-dominated forest (77 points of
  it birch); Sogn og Fjordane 53 % deciduous, 31 % pine, 14 % spruce (NIBIO county reports, via [S9]; exact report
  unverified).
- **Zones** (Artsdatabanken bioclimatic zones, already in `Geo/Bioclimate`: BN boreonemoral, SB south boreal, MB middle
  boreal, NB north boreal, LA/MA/HA alpine):
  - **BN** (Oslofjord, south coast, inner Vestlandet fjords): spruce/pine with **oak, ash, maple, lime, hazel, elm**
    mixed in, especially on south slopes and along fields;
  - **SB/MB**: spruce on good, moist soil and valley sides, **pine on dry, poor ground** (ridges, sand terraces, rock),
    birch on clearcuts and field edges, **grey alder along streams and on abandoned fields**, aspen in clones, rowan
    scattered;
  - **NB**: thinning spruce/pine, birch rising;
  - **the tree line is mountain birch** (fjellbjørk, *B. pubescens* ssp. *czerepanovii*), reaching ~1 300 m in
    Jotunheimen/Dovre and falling toward the coast and the north, to sea level in the far north. The forest line is
    20–30 m below the tree line. Birch needs a tetraterm ≥ 7.5 °C, aspen 7.6, alder and rowan 7.7, which is why birch
    forms the limit [S10].
  - **The outer coast** (sections O3/O2) has treeless coastal heather (lynghei) and wind-shaped low pine and birch. SR16
    mostly shows it as no forest already.
- **Silhouettes** (ratios are design targets [E], checked against the allometry literature [S11]):

| Species | Mature height | Crown width / height | Crown base | Shape cues | Bark |
|---|---|---|---|---|---|
| Norway spruce | 20–30 m (H40 site class 14–23) | **0.22–0.32** (boreal narrow form; wider 0.35 in the south and open ground) | edge trees almost to the ground; interior 0.3–0.5 H | narrow cone, drooping branch tips, layered skirts, a sharp leader | grey-brown |
| Scots pine | 15–25 m | 0.30–0.45 open, 0.25 in a stand | **0.55–0.70 H** | bare straight or slightly bent stem, **high flat or rounded umbrella** of clumped tufts | grey plated at the base, **orange flaky above** |
| Birch (downy/silver) | 12–20 m | 0.40–0.55 | 0.3–0.4 H | oval crown, **drooping twigs**, often 2 leaders, light see-through crown | **white with black lenticels, dark fissured base** |
| Mountain birch | 2–8 m | ≥ 0.8 | low, multi-stem | twisted, multi-stem bush-tree | grey-white |
| Aspen | 15–25 m | 0.25–0.35 | 0.5 H | narrow, high, rounded crown, in **clones** of 10–100 stems; trembling leaves | **grey-green smooth** |
| Grey alder | 6–15 m | 0.4 | low, multi-stem | rounded, dark green, dense along streams, rows on field edges | grey smooth |
| Rowan | 5–12 m | 0.5–0.6 | low | small rounded crown, red berry clusters in autumn, single trees in birch/spruce | grey |
| Oak / ash / maple (BN) | 15–25 m | 0.6–0.8 | low | broad domed crowns | dark |

- **Size distributions:** within a stand, heights ≈ normal around the stand's mean height with a CV of 0.15–0.25, plus
  an understorey of small spruce in old spruce stands [E]. SR16 dominant height (the mean of the 100 largest trees per
  ha) is the top of the distribution: draw `H = Hdom × (0.75 + 0.25·u) × N(1, 0.12)`, clamp ≥ 1 m [E].
- **Forest edges:** edge spruce keep live branches to the ground (a wall of green). Birch, rowan and alder fringe the
  edge. Bushes are handled already by verges (`Verges/VergeRules`: bushes thicker at a forest edge).
- **Clearcuts:** SR16 height 0–4 m with low crown cover. They show slash, stumps, a few **seed trees** (frøtrær: 50–100
  pines/ha left in pine clearcuts) and dense young birch. Young spruce plantations are 2 m spacing (2 500/ha) in loose
  rows [E].
- **Planted rows:** shelter-belt spruce on farms (Jæren and Trøndelag coast), birch avenues (alléer) on farm drives,
  spruce hedges. Small, but they read as "farm" from the road.
- **Gardens:** birch, rowan, apple/cherry, spruce and thuja hedges, 1–4 trees per house plot, never between the house
  and its driveway [E].

### 2.2 What SR16 provides (and what we read)

NIBIO SR16 is a 16 × 16 m national raster, from laser scanning or image matching against national forest inventory
plots, updated every 5–7 years [S12]. The WMS `https://wms.nibio.no/cgi-bin/sr16` serves (GetCapabilities, read
2026-12-09) [M]:

| Layer | Meaning (product sheet [S12]) | Read today? | Use |
|---|---|---|---|
| `SRRTRESLAG` | dominant species: spruce / pine / deciduous | **yes** (`Geo/Landcover/Sr16Source.cs:41`) | species |
| `SRRKRONEDEK` | crown cover | **yes** (`:42`) | density |
| **`SRRHOYDEO`** | dominant height (mean of the 100 largest trees/ha), dm | no | **tree height (T1)** |
| `SRRHOYDEM` | basal-area-weighted mean height, dm | no | alternative to O |
| **`SRRTREANTALL`** (`_ge8/_ge10/_ge16`) | stems/ha (DBH > 5 cm; ≥ 8/10/16 cm) | no | **density, young vs old (T2)** |
| `SRRBONITET` | H40 site index | no | spruce vs pine tie-break, height cap |
| `SRRDIAMMIDDEL`, `SRRGRFLATE`, `SRRVOLMB/UB`, `SRRBMO/BMU`, `SRRLAI` | diameter, basal area, volume, biomass, LAI | no | LAI → crown opacity (later) |

The WMS paints classed colour ramps, which we decode like `Sr16Colours` does. Legends fetched [M]:
- `SRRHOYDEO`: 0–20, 20–40, …, 140–160, 160–170, > 170 dm, i.e. 2 m steps to 17 m. **Mature stands saturate at
  "> 17 m"**, so above it take the species height × the bonitet factor.
- `SRRTREANTALL`: 200 stems/ha steps to > 2 200.

GetFeatureInfo answers in text but gave no value at the test point, so the ramp is the route. **Cost:** two more PNG
requests per coarse tile (the same size as today's two), cached by `GeoCache` like the others, and pinned by saved routes.
SR16 is **not in the bundle** (no `sr16` in `bake/`), so all four layers come live. Baking SR16 into the bundle is
phase 6.

### 2.3 What the game does now (code)

- **Cover → texture:** `LandcoverSplat.Build` (`Runtime/World/LandcoverSplat.cs:57`) writes species (0–3), crown and
  class per 16 m cell. OSM forest fills SR16 gaps (60/20/20 stand hash). There are thin garden trees on residential land
  and stunted bog pines. Tree line `1100 − 75·(lat − 61)` clamped to 300–1200 m (`:50`), so it does **not** fall toward
  the coast.
- **Density:** `ScatterJob.Execute` (`ScatterJob.cs:92`): expected = crown × `TreesPerCell` 4.5 × density × budget,
  ≤ 8 per cell. `LandcoverSplat.Budget` (`:99`) weights 1 within 260 m of a road and 0.4 elsewhere, then scales the
  tile to `VegetationRenderer.Capacity` 12 000 (`VegetationRenderer.cs:26`). That is at most 176 trees/ha at full cover
  near roads before tile scaling, against 600–1 500 real stems/ha.
- **Species:** 5 prototypes, spruce / pine / birch / mountain birch / shrub (`VegetationSetSO.cs:32`).
  `ScatterJob.Prototype` (`:75`): SR16 deciduous is always birch, 12 % mixed stands, mountain birch toward the tree line,
  shrubs above it.
- **Size:** `scale = (0.75 + 0.45u) × (0.85 + 0.25·crown) × scaleMul` (`ScatterJob.cs:116`) on fixed heights (spruce 22,
  pine 19, birch 15, mountain birch 6, shrub 1.4 m; `Editor/TreeBuilder.cs:45–53`). So **every stand has the same
  height range**, young or old.
- **Meshes and LOD:** procedural cards and tubes (`Editor/TreeBuilder.cs`): LOD0 ≤ ~3.1 k tris (birch 2.6 k), LOD1
  ~300–900, LOD2 ~60–240, then an 8-azimuth billboard impostor (4 × 2 atlas, `Editor/TreeBake.shader`). LOD switches
  70/170/360 m, draw distance 900 m (`VegetationRenderer.DrawDistance`). Shadows from LOD0–1 only. WebGPU uses
  `Scatter.compute` + `RenderMeshIndirect`; WebGL 2 uses `ScatterJob` + `TreeCullJob` + `RenderMeshInstanced` per
  (species, LOD) bucket. That is 5 × 4 = 20 buckets, ≤ 20 draws + shadow draws.
- **Beyond 900 m:** only the terrain's conifer/birch floor colour. Ridges have no tree silhouettes.

### 2.4 Ranked changes (trees)

Budget targets for WebGL 2: **≤ 32 tree draws per frame (species × LOD buckets) + shadows; ≤ 1.5 M tree triangles
visible (measure with `FrameProbe`); the instance struct unchanged (pos, scale, yaw, species, tint, snow = 32 B)**
unless a change says otherwise.

| # | Change | Why | Effort | Cost |
|---|---|---|---|---|
| **T1** | **Stand height (and stem count) from SR16.** `Sr16Source` also fetches `SRRHOYDEO` and `SRRTREANTALL`; `Sr16Colours.ClassifyHeight/ClassifyStems` decode the ramps; `CoverRaster` gets `Height` (dm/2) and `Stems` bytes. The cover texture needs one more channel: put the height in the alpha and move the budget into the B channel's spare bits (class × 25 uses 0..225), or add a second small R8 texture. `ScatterJob`/`Scatter.compute`: `scale = Hstand/Hproto × (0.75 + 0.25u) × N(1, 0.12)`, clamped 0.08–1.4. "> 17 m" → the species height × (0.85 + 0.3·bonitet factor) [E]. Young stands (< 4 m) switch spruce/pine to dense young birch with 40 % probability [E] | Clearcuts, young plantations and old forest look different from the road; this is the most visible forest fact we ignore | M | +2 WMS PNGs per tile, no draw cost |
| **T2** | **Dense road edge.** Within the first 40 m of the drawn road edge (carve mask distance, which exists), expected trees per cell = `min(stems/ha from SR16 or 900·crown, 1 500) × 256 m²/10⁴`, i.e. up to ~25 per 16 m cell (raise `MaxPerCell` 8 → 24 for edge cells); 40–80 m fades to today's density; behind it ×0.4 as now. Capacity 12 000 → 20 000 on WebGPU, 14 000 on WebGL 2 (measure). The edge row uses the "edge" flag → spruce with crown to the ground (already the mesh), birch/rowan/alder fringe 30 % | The forest wall beside the road is what the driver sees. Today the road edge is parkland (≤ 176/ha, then tile-scaled) | M | +2–8 k instances near; most land in LOD1–2/impostor; measure |
| **T3** | **More deciduous species:** grey alder (multi-stem 10 m), aspen (narrow 18 m, clones of 10–60 within 30 m), rowan (8 m, singles), broadleaf (oak/maple/ash generic 18 m, BN only). Pick for SR16 "deciduous": birch 60 %, grey alder 15 % (or 70 % within 30 m of a waterway or on field edges below 300 m), aspen 12 % (clone hash), rowan 8 %, broadleaf 5 % (BN: 25 %) [E]. +4 prototypes × 4 LODs = +16 buckets: **WebGL 2 cap, so merge**: rowan and alder share one "small deciduous" mesh with two tints; broadleaf only on WebGPU at first | Birch-only deciduous forest is monotonous; alder lines streams, aspen clones colour autumn slopes | M | +8–12 draws; TreeBuilder art |
| **T4** | **Tree line from bioclimate:** `TreeLine(lat) + Δsection`: C1 (continental) +150 m, OC 0, O1 −100, O2 −200, O3 −350 [E, tune to SNL: 1 300 m in Jotunheimen/Dovre, sea level in the far north]; clamp 0–1 350 | Coastal mountains show forest too high today | S | 0 |
| **T5** | **Far canopy:** beyond 900 m (and from 700 m, cross-faded under the impostors), the clipmap vertex shader raises the drawn terrain by `canopy = Hstand × crown × 0.8` and darkens it with the species colour. Render only: `IGround.HeightAt` stays bare ground. Gives ridgelines their notched spruce edge | Norway's skylines are forested ridges; today they are smooth beyond 900 m | M | 0 draws; one texture fetch in the clipmap VS (cover is already in the atlas) |
| **T6a** | **Seed trees and clearcut slash:** SR16 height < 3 m inside pine forest → 50–80 pines/ha at full height (a few per cell), and a "slash" ground tint in the splat | A typical Norwegian roadside sight | S | few instances |
| **T6b** | **Gardens:** per house (from `BuildingSet`), 0–3 trees on its plot 4–12 m from the walls, not on the side facing the nearest road within 6 m (the driveway); species birch 35, rowan 20, fruit 20 (small deciduous mesh, blossom tint in spring), spruce 15, broadleaf 10 (BN). Replace the residential thin scatter | Suburbs look bald or randomly treed | S–M | ≤ 1 per house on average |
| **T6c** | **Rows:** birch avenue along a farm drive (OSM `highway=service` ending at a farm tun, 30 % [E]), spruce shelter belts on Jæren/Trøndelag coast field edges (OSM `barrier=hedge`/`natural=tree_row` when present) | Farm reading | S | few |
| T7 | Spruce interior form: a second spruce mesh with a crown base at 0.4 H for interior stand trees (> 30 m from any edge) | Light under old spruce | M | +4 buckets (WebGPU only) |
| T8 | Octahedral impostors (research file: wojtekpil / agargaro, MIT) instead of the 8-azimuth billboard | Better from above (hills); the current billboard may be enough at road height | M | atlas memory |

---

## 3. Prototypes (no Unity)

`python3 -I gen.py` (numpy + Pillow; 2 s) in
`/tmp/claude-1000/-home-pc-git-norwayralley/25af83f8-95f3-4924-b2e5-dc89686f7e40/scratchpad/houses-trees/` writes
`<name>.obj` (vertex colours as `v x y z r g b`, so Blender and MeshLab show them), `<name>.png` (a small numpy z-buffer
rasterizer, Lambert) and `sheet.png` (3 × 3 contact sheet). Each triangle is tagged **MESH** (what `Buildings.cs` or
`TreeBuilder.cs` would put in the mesh) or **SHADER** (plinth band, corner boards, windows, doors: drawn by `Rally/House`,
modelled here only so the preview reads).

| Model | MESH tris | SHADER-detail tris (preview only) | Size x × y × z (m) | Maps onto |
|---|---|---|---|---|
| trønderlån (18 × 6.6 m, 2 storeys, 32°, overhang 0.45/0.30, chimney, porch) | 52 | 142 | 18.6 × 9.4 × 9.1 | `Buildings.Build` box gable + H2 overhang slab (16) + H3b chimney (10) + porch part (via `RoofParts` if mapped as part of the footprint; otherwise not built) |
| barn (30 × 13 m, grunnmur 2.6 m, 38°, låvebru) | 44 | 66 | 30.8 × 12.9 × 22.5 | box gable + overhang + H4a låvebru (8) + H6b plinth parameter |
| stabbur (posts, jutting upper storey, 40°, stair) | 134 | 2 | 6.3 × 6.9 × 6.0 | new `HouseKind.Stabbur` (H4a). In Unity: posts as 4-sided boxes without top/bottom (6 × 8), storeys as 2 boxes (20), roof + gables (18), stair as one ramp (4) ≈ **90** |
| naust (9 × 5 m, 40°, gable door) | 30 | 52 | 9.3 × 5.1 × 5.5 | box gable + overhang; H4b orientation; the door is shader (`doorU` on a gable edge) |
| gjenreisning (8.4 × 7.4 m, 1½ storeys, grunnmur 1.1 m, 45°) | 40 | 64 | 8.9 × 9.7 × 8.1 | box gable + overhang + chimney; H6a profile |
| spruce (22 m, W/H 0.28, 11 tiers) | 164 | — | 6.4 × 22 × 6.4 | the **LOD2 silhouette** target (TreeBuilder LOD2 60–240): tiered skirts read as spruce at 170–360 m better than a plain cone |
| pine (19 m, stem to 0.62 H, 8 flat clusters) | 302 | — | 8.6 × 19.5 × 8.6 | LOD2 shape guide (reduce to ~200 by 5 clusters × 5 segments); the high flat umbrella is the cue |
| birch (15 m, white stem, dark base, 13 drooping clusters) | 302 | — | 7.4 × 14.3 × 9.1 | LOD2 shape guide (reduce to ~200). Our LOD0/1 cards already do the drooping sprays |
| aspen (17 m, narrow high crown) | 192 | — | 6.7 × 17.8 × 6.2 | new prototype for T3 |

**Reading:** the house mesh grows from 14 to ~40–55 triangles with overhangs and a chimney. Even at 2 000 near houses
that is ~100 k triangles in one draw, fine for WebGL 2. The costs to watch are vertex memory (vertex slimming, near/far
split) and the MeshCollider bake (collider subset), not triangles. For trees, the prototypes are silhouette proxies at
LOD2 budget. The near LODs stay TreeBuilder's cards. What carries over is the proportions (W/H, crown base, cluster
layout), which `TreeBuilder.Spruce/Pine/Birch` can take as constants, and the new aspen/alder species.

Not done: glTF export (OBJ suffices for a look in Blender), a three.js viewer (no headless browser here), and the shader
look (boards, window glass), which needs Unity.

---

## 4. Phased implementation (when Unity is free)

Every phase: EditMode tests green (`Tests/EditMode/World`), `PreviewShots` before/after on fixed spots, a WebGL 2 build
checked in Chrome (no console errors, frame time from `FrameProbe`), and docs updated: `unity/README-world.md` (Houses,
"Trees and ground from the overlays"), ARCHITECTURE.md, CHANGES.md, and Help if any visible option changes. Bump
`HouseStyles.Generator` and the golden hash in `HouseStyleTests` whenever the pick changes. Reference spots
(build-norwegian-driving-towns skill): **Lillesand** 58.249,8.378 (Sørlandet town); **Lillehammer** 61.115,10.466 (town +
farm valley); **Stjørdal farm land** 63.47,11.05 (trønderlån and barns); **Bergen Fana** 60.33,5.35 (dense suburb, naust);
**Honningsvåg** 70.98,25.97 (gjenreisning); **Dovrefjell** E6 (tree line); a Gudbrandsdalen clearcut.

**Phase 1: houses, show them all, with overhangs (H1, H2, H3c; S–M).**
- [x] `OverpassSource`/`BundleSource`: no 440 cap (6 000 safety); `Buildings.Build`: order by road distance, near/far
      meshes, collider subset, vertex 44 B. _(2026-12-09: done except near/far meshes. `MaxPerTile` 3 500, past it the
      houses within 150 m of a road first (a two-class order: `AnyNear` is cheaper than a nearest search); collider subset
      within 60 m of a road, as 512 m squares added over frames; vertex 48 B (P1 stays float4); the drawn mesh drops its
      CPU copy.)_
- [ ] Overhang slab, fascia, soffit (`HouseStyle.OverhangCm`); `roof:shape`, `roof:colour`, `building:colour` override.
      _(Not done 2026-12-09: with every house shown a town tile is already ~180 000 vertices; overhang + fascia + soffit
      would add ~60 % more. Do it together with a far LOD.)_
- [x] Tests: `HouseMeshTests`: a Fana fixture tile (from the bundle, ~3 000 buildings) keeps every building within
      150 m of a road; near mesh ≤ 8 MB, far mesh drops < 25 m²; overhang: the roof's eaves line lies `over_e` outside
      the wall and `over_e·tanθ` below the eaves; faces out (winding test as in `HouseFaceTests`); `roof:shape=hipped`
      gives a hipped roof. _(2026-12-09: the H1 part: a synthetic town tile of 3 200 houses keeps every one (4.6 MB at
      48 B), 5 300 houses keep the cap and every house within 150 m of the road, collider squares hold only the houses
      near the road, `BuildSteps` gives the same set in steps of ≤ 8 ms. Overhang/roof:shape tests wait for H2/H3c.)_
- [x] Measure `.ov.buildings` and the collider bake on Fana in the editor and in WebGL 2. If > 1 frame slice, cut
      `Build` into an iterator (`BuildSteps` pattern). _(2026-12-09, editor only: a Fana tile is 120–210 ms of building
      and 50–80 ms of collider bake; now `Buildings.BuildSteps` (~8 ms steps) and `AddColliderSteps`. WebGL 2 not
      measured yet.)_
- [x] Shots: `-previewHouses` + an overview of Fana and Lillehammer from 60 m height. Count rendered houses vs OSM.
      _(2026-12-09: Fana tile (-16,3284) 2 622 of 3 128 OSM buildings drawn (was ≤ 220), Lillehammer (124,3312) 2 216 of
      2 584. `-previewHouses` close-ups not rerun.)_

**Phase 2: roof shapes and chimneys (H3a, H3b; M).**
- [ ] Hipped, half-hipped, pyramidal, skillion, gambrel on box footprints; chimneys; dormers.
- [ ] Tests: each shape is watertight (edges paired), roof covering mode on hip triangles, chimney above the ridge and
      inside the footprint, the shape shares over 10 000 ids match the table (no more "picked but drawn as gable").

**Phase 3: farms, naust, churches, region profiles (H4, H5, H6; M).**
- [ ] Tun inference (pure function `FarmTun.Classify(BuildingSet input)`), `HouseKind.Stabbur`, låvebru on the uphill
      side, barn grunnmur; naust orientation from water; church tower + spire; `religious`; Finnmark/Nord-Troms profile;
      plinth parameter; garage colour from its house.
- [ ] Tests: fixture tun (house + barn + 25 m² shed) → Farmhouse / Barn with låvebru uphill / Stabbur; a naust beside
      a sea polygon has its ridge within 20° of the shore normal; a church gets a tower at its west end; Honningsvåg
      shares (1½ storeys ≥ 60 %).
- [ ] Shots at Stjørdal, Fana shore, Honningsvåg; drive past each in WebGL 2.

**Phase 4: trees, SR16 height and stems, dense road edge, tree line (T1, T2, T4; M).**
- [ ] `Sr16Source` + `Sr16Colours` for `SRRHOYDEO`, `SRRTREANTALL` (ramps from the legends, §2.2); `CoverRaster`
      height/stems; cover texture channel layout; `ScatterJob` and `Scatter.compute` in step (the CPU twin must give the
      same instances: the existing CPU/GPU scatter parity test); edge band; `Capacity` per path; tree line by section.
- [ ] Tests: `Sr16Tests`: ramp decode of every legend swatch; `LandcoverSplatTests`: a 2 m stand gives trees ≤ 3 m,
      a "> 17 m" spruce stand 18–26 m; edge band density ≥ 4× the interior in a fixture; O3 tree line 350 m below C1 at
      the same latitude; scatter parity CPU vs compute.
- [ ] Shots: a Gudbrandsdalen clearcut next to old spruce (the height step must show), E6 Dovrefjell tree line, a
      forest road from the chase camera. `FrameProbe` tree time and triangle count in WebGL 2 (target in §2.4).

**Phase 5: more species, gardens, far canopy (T3, T5, T6; M).**
- [ ] `TreeBuilder`: aspen, small deciduous (alder/rowan/fruit by tint), broadleaf (WebGPU first); bucket count check on
      WebGL 2 (≤ 32 draws); garden trees from `BuildingSet`; seed trees; birch avenues; far canopy in
      `TerrainClipmap`/`TerrainGround.hlsl` (render-only, `HeightAt` unchanged).
- [ ] Tests: species shares for SR16 deciduous over a fixture (± 3 %); alder within 30 m of waterways ≥ 50 %; no garden
      tree within 6 m of the road-facing wall; `IGround.HeightAt` unchanged under the canopy (a test that it ignores
      canopy); `TreeCrownTests` extended to the new species.
- [ ] Shots: an autumn aspen slope, a suburb, a skyline from a valley floor (canopy notches visible).

**Phase 6 (data, optional): bake SR16 (4 layers) and FKB-Bygning/SSB priors into the bundle.**
- [ ] `bake/bake_sr16.py` (WMS → 16 m bytes per 8 km cell, the ramps decoded offline), licence check (NIBIO: NLOD/CC BY
      4.0 [verify]); FKB `bygningstype` per footprint if open; per-municipality era priors from SSB.

---

## 5. Risks and open questions

- **Vertex memory and collider bake in town tiles (H1)** are the real limit, not triangles. Mitigation: near/far meshes,
  collider subset, 44 B vertices. Measure before raising the cap further.
- **The cover texture layout (T1)** is shared by `Scatter.compute`, `ScatterJob`, `LandcoverSplat.Budget` and the tests.
  Change all four in one step, with a parity test.
- **SR16 WMS ramps** saturate at > 17 m. Image-matched areas (not laser) are noisier. Two more requests per tile hit a
  service that `ServiceBreakers` already pauses on failure. Degrade to today's behaviour when the layers are missing.
- **WebGL 2 bucket count:** every new species × 4 LODs is +4 draws (+ shadows). Merge small species into a shared mesh
  with tints, and keep broadleaf WebGPU-only until measured.
- **Inference errors (tun, naust, church west end)** are visible but cheap to tune. Keep them pure functions with
  fixtures and log one line per tile (`overlay: <tile> houses n (farm tun n, stabbur n, naust n, church n)`).
- **Owner taste:** the survey rule still applies (lessons 2026-12-03). Judge the rendered share in overview shots, not
  the table.
- Open: is Matrikkelen/FKB-Bygning `bygningstype` usable under an open licence in 2026? (Unverified; it would replace most
  of the inference.)

---

## 6. Review
_(to fill in per phase)_

**Phase 1, H1 (2026-12-09).** Every house of a tile is drawn. Measured in the editor (GTX 1060, live bundle):
- Fana tile (-16,3284): 2 622 houses drawn of 3 128 OSM buildings (was ≤ 220); Lillehammer (124,3312): 2 216 of 2 584.
  The rest are within 8 m of a road, in the sea, on slopes > 0.6 or under 2 × 1.5 m (unchanged rules).
- The densest tile (Fana -16,3283): 3 296 houses, 180 755 vertices (8.7 MB at 48 B), built in 24 steps (202 ms in
  all), colliders 16 squares in 5 frames (76 ms in all, longest step 42 ms, which still needs a look: the renderer
  creation with the CPU-copy drop, or one dense square).
- "Within 60 m of a road" keeps 99 % of a town's houses in the colliders: suburbs are dense with roads. The time split,
  not the filter, removed the spike.
- Bench at Fana (`-previewBench`, before = HEAD house code in the same tree): triangles 5.5 M → 6.6–7.1 M a frame
  (+20–26 %, with shadows), draws unchanged, average frame 14.5 → 14.6 ms at the chase pose, 13.9 → 15.1 ms over the 60 s
  drive. WebGL 2 not measured.
- Not done: near/far meshes (a far LOD for distant town tiles would cut the triangles and the house vertices:
  41 tiles around Fana hold 48 686 houses, 2.56 M vertices ≈ 123 MB of GPU vertex data), H2 overhangs, H3c tag overrides.

---

## 7. Sources

- [S1] Survey and published facts in `tasks/plan_20261202_norwegian_houses.md` §3 (photo survey of 620 buildings, NIBIO
  3Q, SSB, PBL, Jotun): shares marked [P].
- [S2] Lokalhistoriewiki, "Trønderlån": long, narrow, usually two-storey; taller and longer inland, lower on the exposed
  coast; Trøndelag, Nordmøre, Nord-Østerdalen, Romsdal, Nordland, Jämtland. https://lokalhistoriewiki.no/wiki/Trønderlån
- [S3] Norsk Folkemuseum, "Reconstruction houses from Finnmark".
  https://norskfolkemuseum.no/en/reconstruction-houses-from-finnmark
- [S4] SINTEF project Gjenreist, English summary. https://www.sintef.no/projectweb/gjenreist/english-summary/; Marit
  Reiersen, "Gjenreisingsarkitekturen". https://www.sintef.no/globalassets/project/gjenreist/gjenreisingsarkitekturen_marit-reiersen.pdf
- [S5] Nordnorge.com, "Reconstruction architecture defines North Troms and Finnmark".
  https://nordnorge.com/en/artikkel/reconstruction-architecture-defines-north-troms-and-finnmark/; UiT Northern Homes,
  "Heritage and history" (standardised type designs). https://uit.no/project/northernhomes/heritage
- [S6] Lokalhistoriewiki, "Stabbur": two storeys on posts, inner stair, grain above and meat below.
  https://lokalhistoriewiki.no/wiki/Stabbur; "Stolpehus" https://lokalhistoriewiki.no/wiki/Stolpehus. Sizes from sales
  listings: 3.8 × 4.7 to 5.5 × 5.6 m, wall height 3.0–3.5 m, ridge ~5.7 m without posts (finn.no listings, Dec 2026).
- [S7] Skill `.claude/skills/build-norwegian-driving-towns/SKILL.md` and `site-norwegian-structures/SKILL.md` (barn ramp,
  church tower, plinth on slopes).
- [S8] SSB, Landsskogtakseringen (standing volume: spruce 44 %, pine 31 %, deciduous 25 %).
  https://www.ssb.no/jord-skog-jakt-og-fiskeri/statistikker/lst
- [S9] NIBIO county reports on forest state (Troms 88 % deciduous-dominated, Sogn og Fjordane 53 %), via search
  summaries; e.g. NIBIO rapport 2022/8/62
  https://inte.statsforvalteren.no/contentassets/0931d58b61344a4496769c7d09d8f9e4/nibio_rapport_2022_8_62.pdf
  (exact county figures to re-check in the report).
- [S10] Store norske leksikon: "fjellbjørkeskog" https://snl.no/fjellbjørkeskog, "tregrense" https://snl.no/tregrense,
  "skoggrense" https://snl.no/skoggrense (1 300 m in Jotunheimen/Dovre; sea level in the far north; tetraterm limits
  for birch, aspen, alder, rowan; the forest line 20–30 m under the tree line).
- [S11] Crown allometry of Norway spruce along an elevation gradient in central Norway (crown radius ~ H^0.77–0.89).
  https://www.mdpi.com/1999-4907/11/11/1231; narrow-crowned spruce, Silva Fennica https://silvafennica.fi/pdf/247.
- [S12] NIBIO SR16 product sheet (attributes, units, method, update cycle).
  https://dokument.geonorge.no/produktark/sr16/20230508/sr16-produktark-20230508.pdf; WMS GetCapabilities
  https://wms.nibio.no/cgi-bin/sr16?request=getcapabilities&service=wms; legends via `GetLegendGraphic` for `SRRHOYDEO`
  and `SRRTREANTALL` (fetched 2026-12-09).
- [M] Measured here on 2026-12-09: building tag counts from `~/rally-bake/work/osm/norway.gpkg` (OSM extract of
  2026-12-08, `sqlite3` on `multipolygons`); buildings per 2048 m tile from the bundle cells `~/rally-bake/data/osm/*.gtnd`
  (`tools/density.py`, `bake/gtnd.py`).
- Rendering references from `tasks/research_20261209_car_games.md`: octahedral impostors (wojtekpil/Godot-Octahedral-Impostors,
  agargaro/octahedral-impostor, MIT), Streets GL (OSM buildings in the browser, MIT), OSM2World (roof shapes from
  `roof:shape`, MIT).
