# Plan: Norway's stave churches as real landmarks (2026-12-14)

> Owner (2026-12-14): "Try to find images of the stave churches and make decent copies of those for the app."

Status: **Phase A (references) done, nothing downloaded.** Phase B (the generator) waits for the owner's approval of the
download list in §7. Skills: plan-game-assets (licence, provenance), build-norwegian-driving-towns, site-norwegian-structures,
build-asset-review-sheets, test-driving-game. Related: `tasks/plan_20261213_data_sources.md` §2.5/§2.6 (stave church row of
the shapes table), `tasks/plan_20261209_houses_trees.md` H5.

## 1. What the data holds (OSM extract of 2026-12-08, `~/rally-bake/work/osm/norway.gpkg`)

Query: `multipolygons where name like '%tavkirke%' or name like '%tavkyrkje%'` → 42 polygons. **33 are buildings
(`building=church`)**: the 28 medieval stave churches (Gol counted at its museum site in Oslo, Garmo at Maihaugen,
Haltdalen at Sverresborg), Fantoft (rebuilt 1997), Gol nye stavkyrkje (1994 copy at Gol), and 3 modern ones (Beiarn,
Flaaten, Hindrem). The earlier count of 32 (data-sources plan) missed one spelling; the generator must match both
`stavkirke` and `stavkyrkje`, case-insensitive.

**Not buildings, must be excluded** (same names): churchyard/site areas Fantoft r8902129, Flesberg r10417834, Røldal
r20668522, Hopperstad w997003559; Heddal w608319923 is a car park; Grinaker *stavkirketuft* (ruin), Borgund *stavkyrkje
museum* (visitor centre, `building=commercial`), Volbu *Stavkirkemuseum*, Lothepus "stavkirke" (`building=yes`).
→ Trigger rule: `building=church` **and** name matches `stav(kirke|kyrkje)` **and** not `tuft|museum`. The bundle keeps
`name` for building polygons (`bake/bake_osm.py` POLY_TAGS) and `Building.Id` is the OSM way id, so a spec table keyed by
way id works without a re-bake.

Footprint numbers below: minimum rotated rectangle of the OSM polygon in EPSG:25833 (L × W, metres; includes the gallery
(svalgang), apse and porches where the mapper drew them), `az` = azimuth of the long axis (0–180°), `n` = polygon corners.

## 2. Sources for dimensions and types

- **SNL** — Store norske leksikon, article per church (snl.no/<Name>_stavkirke; licence "begrenset": facts read, no text
  copied). Main source for plan dimensions and features (SNL in the tables).
- **Wikipedia** (en/no) — plan dimensions for Kvernes, Rødven, Reinli, Grip, Kaupanger, Røldal, Nore, Haltdalen;
  Heddal 20 m long and 26 m high (no). (WP)
- **norgeskirker.no** (NIKU "Norges kirker") — Borgund 1686 survey (nave 13 × 11 alen, choir 9 × 6 alen), Nore details. (NK)
- **Riksantikvaren / Fortidsminneforeningen measured drawings on Wikimedia Commons**, public domain (Schirmer 1861,
  G. A. Bull, P. A. Blix, J. Meyer, H. Thorsen, P. Hansen): elevations and sections with scale bars → **heights are
  measured from these in Phase B** (scaled by the footprint length/width). Text sources give few heights.
- Commons photos (CC BY / CC BY-SA / CC0 / PD) for colours, roof tiers, turret shape and proportions.
- Dietrichson's *De norske stavkirker* (1892): its plates on Commons cover mostly lost churches (Stedje, Hafslo, Aardal,
  Gransherad …); not needed for the standing ones, which have better measured drawings.

Height columns marked **[draw]** are to be measured from the listed drawing/photo in Phase B; values given are from text
sources only. "Type" uses the usual Norwegian typology: *midtromskirke* (raised central nave on free-standing posts,
roofs in tiers), *midtmastkirke* (central mast carrying the turret), *enskipet* (single-nave, no internal posts), *Møre type*
(single nave with intermediate wall staves, no gallery), *langkirke* (nave and choir the same width).

## 3. The churches

### 3.1 The twelve major ones (2–3 references each)

| Church (OSM) | Where | Footprint L×W, az, n | Type | Dimensions (source) | Distinctive features for the model |
|---|---|---|---|---|---|
| **Borgund** w557505485 | Lærdal 61.0472, 7.8123 | 16.5 × 11.1, 81°, 34 | Midtromskirke, "Sogn/Borgund type", the archetype; timber felled 1180/81 | Nave ~8.2 × 6.9 m, choir ~5.6 × 3.8 m (1686 survey, NK); heights [draw: Schirmer 1861 north facade] | **7 roof levels** (gallery lean-to, aisle lean-to, steep nave gable, turret 2 stages, spire 2 stages) (SNL); pierced ridge crests with **dragon heads** on nave and turret gables; **apse with cylindrical tower + conical cap**; **svalgang** all round with parapet and dwarf arcade, closed round the apse; all shingled (spon), tarred black-brown; crosses on the gables; separate stave belfry (støpul) south-west — not in this scope |
| **Heddal** w436431376 | Notodden 59.5796, 9.1763 | 25.2 × 17.5, 98°, 26 | Large midtromskirke, nave + choir both raised; "Telemark type" | ~20 m long, ~8 m wide without galleries (SNL); **26 m high** (WP no); spire top ~25 m over ground (SNL) | **Three turrets**: nave turret (tallest), choir turret, apse tower with conical roof + spire — the stepped skyline is the signature; gallery all round with dwarf arcades, gabled porch in west and south; tiered shingle roofs; tarred dark brown |
| **Urnes** w441801479 | Luster 61.2981, 7.3226 | 16.2 × 7.8, 102°, 15 | Midtromskirke, nave and choir each with raised centre and aisles on all four sides (SNL); UNESCO | Raised centre roof ~2 m above the aisle roofs (WP en); heights [draw: Bull langsnitt] | Two stepped blocks (nave, lower choir), small turret (c. 1704) on the nave ridge; open gallery only at the west door; famous carved north wall panels and portal (shader detail only); shingled roofs, tarred walls; no dragon heads |
| **Hopperstad** w465155871 | Vik 61.0775, 6.5690 | 18.5 × 10.6, 101°, 16 | Midtromskirke (nave and choir raised) | Central posts ~8 m high (WP no); heights [draw: Bull langsnitt] | Borgund-like after Blix's 1880s restoration: tiered roofs, turret, ridge crests with **dragon heads**, **apse with tower cap**, gallery all round with gabled porches (skruv) over west and south doors, open in the west, parapet on the sides, closed round the apse (SNL) |
| **Lom** w199728286 | Lom 61.8398, 8.5661 | 24.7 × 21.3, 106°, 30 | Midtromskirke, cross-shaped since 1634 (transepts + sacristy) | Nave ~12 × 8.4 m, choir ~6.4 × 5.3 m (SNL) | Tall slender spire on a central ridge turret (1634); **dragon heads** on the gables (copies); apse with conical roof; tarred walls with **large red-painted cross windows**; galleries gone |
| **Gol** w161661199 | Norsk Folkemuseum, Bygdøy, Oslo 59.9080, 10.6834 | 16.8 × 11.9, 60°, 26 | Midtromskirke, reconstructed 1884 on Borgund's model | Heights [draw: Hansteen 1888 south facade] | Borgund look: gallery with pointed gables on three sides, aisle lean-to, nave gable roof, two-stage turret with spire, apse with round tower cap on a tall cylinder, dragon heads on nave and turret (SNL); note it stands in Oslo, not in Gol |
| **Ringebu** w557779921 | Ringebu 61.5094, 10.1729 | 29.3 × 18.5, 116°, 24 | Midtromskirke rebuilt 1630–31 as a cross church | (no plan numbers found; drawings) | **Big tower with spire over the crossing** (1631; red-painted, photos to confirm), the earlier spire was 20 m taller (SNL); transepts and long choir; galleries, apse and dragon heads all gone |
| **Kaupanger** w557505494 | Sogndal 61.1842, 7.2334 | 21.8 × 11.0, 107°, 16 | Midtromskirke (long, many posts) with a narrower choir | Nave ~13 × 7.5 m after the medieval extension (WP en, SNL 10.2→13.6 m) | Looks like an ordinary long church outside: **horizontal tarred cladding**, small-pane windows, **turret over the west entrance ringed by small pinnacles** (SNL), no gallery, no dragons |
| **Hegge** w557779960 | Øystre Slidre 61.1577, 9.0237 | 29.2 × 10.3, 108°, 18 | Midtromskirke rebuilt c. 1800–40 (walls moved out to the gallery line, nave lengthened west) | (drawings/photos) | **Basilica profile** (raised middle roof over lower side roofs), standing panel, small-pane windows, a **strong turret with a pointed spire** (SNL) |
| **Torpo** w558315245 | Ål 60.6640, 8.7084 | 11.2 × 9.4, 71°, 12 | Midtromskirke, aisles on all four sides; choir and apse demolished 1880 → only the nave stands | Raised centre ~4.6 m wide (WP no); heights [draw: Bull langsnitt/tverrsnitt] | **Short, tall body centred on a strong turret with a slate-clad spire** (SNL); tiered roofs (aisle lean-to + steep gable); shingled; tarred |
| **Uvdal** w220941602 | Nore og Uvdal 60.2652, 8.8348 | 18.0 × 11.6, 100°, 14 | Midtmastkirke, cross-shaped after 1720s transepts | Original nave ~5 × 6.2 m (SNL) | **Slim square turret with a blunt pyramid roof** over the crossing; **turned spires (dreide spir) on every gable**; tarred standing panel; small round windows |
| **Røldal** w557505375 | Ullensvang 59.8308, 6.8227 | 21.6 × 9.9, 92°, 12 | Single nave (enskipet), nave lengthened 5 m in the 1840s | Nave 7.8 (+5) × 6.5–6.7 m, choir ~4.4–4.5 × 4.7 m (SNL, WP no) | **Strong turret over the west entrance**; a **low lean-to roof round nave and choir** like an echoed gallery (SNL); colour to confirm from photos |

### 3.2 The others (1 reference each)

| Church (OSM) | Where | Footprint L×W, az, n | Type | Dimensions (source) | Distinctive features |
|---|---|---|---|---|---|
| Høyjord w48127019 | Sandefjord 59.3674, 10.1211 | 28.9 × 10.3, 99°, 20 | Midtmastkirke (turret on the mast, rebuilt 1950s) | Nave ~8.5 × 10.4, choir ~5.0 × 5.7 m (SNL) | Powerful turret with a high spire mid-ridge; new west porch with open gallery; footprint length looks long — check the polygon |
| Reinli w557779779 | Sør-Aurdal 60.8314, 9.4931 | 18.9 × 8.9, 88°, 23 | Langkirke (nave = choir width), no raised nave | ~11.5 × 5.6 m excl. apse (SNL, WP en) | Enclosed gallery all round, **slate roof** (also on the gallery), two-storey porch (skruv) with pointed gables in the west, apse same width, slender spire mid-ridge (c. 1720) |
| Nore w546328493 | Nore og Uvdal 60.1646, 9.0103 | 16.5 × 14.1, 114°, 14 | Midtmastkirke (~8 m mast), cross-shaped | Nave ~5 × 6.4 m, choir ~2.3 × 2.3 m (SNL, WP no) | Turned spires on all four gables; turret over the crossing (1730, like Rollag); tarred standing panel; log sacristy north |
| Rollag w324221606 | Rollag 60.0211, 9.2732 | 21.5 × 12.1, 78°, 22 | Single nave, short stave transepts 1690s | Original ~5.2 × 8 m (SNL) | **Octagonal turret with conical cap over the crossing**; tarred, golden brown (once red) |
| Flesberg w558315310 | Flesberg 59.8627, 9.4331 | 24.6 × 21.3, 140°, 22 | Former midtromskirke, cross church from 1735 | West arm 7.8 × 6.2 m (SNL) | Dark tarred walls, **white barge boards and windows, red turret** on the nave ridge in the west (not over the crossing) (SNL); MRR az unreliable (cross plan) |
| Hedalen w557779785 | Sør-Aurdal 60.6225, 9.6908 | 25.0 × 17.7, 76°, 33 | Single nave, cross church 1699 | Nave ~5.3 × 6.2 m (SNL) | **Gallery intact** (closed, slit windows); two-storey west porch (skruv); **turret with high spire over the crossing** (1740); low, tarred |
| Lomen w436646350 | Vestre Slidre 61.1349, 8.9239 | 18.2 × 9.5, 97°, 12 | Midtromskirke on 4 posts | Nave ~7.1 × 6.0 m (SNL) | **Steep slate roof with bellcast eaves**, turret with pointed cap, tarred walls, leaded small-pane windows |
| Høre w557779782 | Vang 61.1532, 8.8049 | 22.9 × 10.0, 100°, 16 | Midtromskirke rebuilt 1823 as a basilica | Original nave ~7.3 × 6.2 m (SNL) | Raised middle nave + side aisles; turret with pointed octagonal cap, spire, weather vane; the old turret is the churchyard gate |
| Øye w557779845 | Vang 61.1679, 8.4000 | 14.7 × 8.4, 90°, 18 | Single nave (4 posts, maybe tower-bearing), re-erected 1935–65 | (photos) | Galleries all round with a large west porch and a gable at the south door; narrower, lower choir with apse |
| Undredal w557505454 | Aurland 60.9509, 7.1024 | 14.9 × 5.0, 109°, 8 | Single nave; Norway's smallest parish church | Nave inside 7.15 × 3.75 m (SNL) | Turret over the **west gable** (top of a built-in belfry), west porch; painted (white) horizontal panel — confirm from photo |
| Garmo w537756645 | Maihaugen, Lillehammer 61.1109, 10.4764 | 16.8 × 12.6, 67°, 17 | Reconstructed 1920–21, cross plan | (photos) | Turret (1690 type) with pointed spire over the crossing; shingled roof and spire; pierced ridge crests; **dragon heads on the east and west gables** |
| Fantoft w381357658 | Bergen 60.3393, 5.3533 | 16.2 × 9.1, 124°, 22 | Midtromskirke (Fortun church, moved 1883, burnt 1992, rebuilt 1997) | (photos) | Borgund-like: gallery, tiered roofs, dragon heads, turret; no west tower or choir from Fortun |
| Grip w258896669 | Kristiansund 63.2197, 7.5939 | 14.7 × 9.0, 77°, 10 | Møre type, single nave | ~12 × 6.5 m, ~6 m high (SNL, WP en) | Turret over the west gable, small narrower sacristy east; no gallery; colour to confirm from photo |
| Haltdalen w170168535 | Sverresborg museum, Trondheim 63.4179, 10.3551 | 10.3 × 5.3, 85°, 8 | Single nave, tiny | Nave ~4.8 × 5.8, choir ~2.9 × 3.4 m (SNL, WP no) | Plain steep gables like a small stone church: no gallery, no turret, no dragons |
| Rødven w557722756 | Rauma 62.6242, 7.4937 | 16.6 × 9.6, 86°, 12 | Møre type, single nave | Nave ~9 × 6.4 m, choir 4.5 m long, same width (SNL, WP) | Horizontal tarred panel, slender spire turret over the west part of the nave, slanting wall props |
| Kvernes w557722496 | Averøy 63.0055, 7.7219 | 27.8 × 15.4, 94°, 20 | Møre type with intermediate staves | Nave 16 × 7.5 m, choir 7 × 7.5 m (WP en/no) | **Turret with an onion dome** (løkkuppel, 1810); tiled/stone roof (takstein); slanting buttresses; colour to confirm |
| Eidsborg w558305495 | Tokke 59.4646, 8.0220 | 17.5 × 8.6, 110°, 20 | Single nave, small; long later choir | Original nave ~6.3 × 5.3 m (SNL, WP en) | **Shingled walls** (scale-like skin), gallery on three sides with a projecting porch, two-storey turret with a tall slender spire (1727) |
| Gol nye w683260383 | Gol 60.6979, 8.9477 | 17.5 × 12.1, 80°, 35 | Copy of Gol (1994) | — | Same spec as Gol |
| Beiarn w400146512 | Beiarn 66.9991, 14.7348 | 10.5 × 6.5, 108°, 12 | Modern (no data) | — | Generic small template |
| Flaaten w566757684 | Notodden 59.6046, 9.2753 | 8.3 × 5.3, 104°, 8 | Modern, private | — | Generic small template |
| Hindrem w817356260 | Indre Fosen 63.5905, 10.4168 | 10.6 × 6.0, 42°, 8 | Modern | — | Generic small template |

**Colour and material in common:** walls of vertical planks (or later horizontal panel) and shingles tarred dark
brown to near black, turning golden brown in the sun (Rollag); roofs of pine shingles (spon) in pointed or rounded rows,
also black-brown; a few with slate (Reinli, Lomen, Torpo spire) or tile (Kvernes); crosses on gable tips; red accents only
where noted (Lom windows, Ringebu tower, Flesberg turret). Orientation: all medieval ones have the choir/apse in the east;
the footprint's long axis gives the axis, the narrower end (choir/apse) picks east of the two ends.

## 4. Modelling approach (Phase B, after approval)

1. **`StaveChurchSpec` data table** (`Runtime/World/StaveChurches.cs`, pure C#): one record per OSM way id with the
   parts in metres along the church axis: nave (length, width, aisle width, aisle eave height, raised-centre eave
   height, roof pitch), choir (same fields), apse (radius, wall height, tower cap height) or none, gallery (width, eave
   height, sides N/S/W/E, open/parapet/closed, porch gables), turrets (position along the axis, plan square/octagon,
   stages with heights, spire height and shape: pyramid / octagonal / onion / blunt pyramid), transepts (depth,
   width), dragon-head count per gable, turned gable spires, materials (wall: tarred plank / horizontal panel / shingle
   / white paint; roof: shingle / slate / tile; accent colour). Each value carries its source tag (SNL / WP / drawing
   file / photo / est.). **Generic templates** (Borgund-lite, single-nave, Møre) for the modern ones and any match without
   a record, scaled to the footprint (data-sources plan row "Stave church").
2. **Fit to the footprint:** the spec is in the church's frame; the generator scales lengths to the OSM footprint
   (MRR, axis from the long edge, east = narrower end, checked against az near 90°; cross plans use the nave arm) and
   reports a mismatch > 15 % in the log (a mapped churchyard or a wrong polygon).
3. **Mesh generator** (`StaveChurchMesh`, same vertex layout as `Buildings` so one material): sill beams (a dark
   plinth band), plank walls (shader), aisle lean-to roofs, clerestory walls, steep nave/choir gable roofs (~55–60°),
   gallery with lean-to roof and an **arcade band** (shader-cut dark arches; real geometry only at LOD0 for the west
   porch), porch gables, apse (12-gon) with conical roof and round tower cap, turrets with louvred stage panels and
   spires, **low-poly dragon heads** (an extruded, tapering S-curve neck with an open jaw: ~60 tris each, mirrored per
   gable), pierced ridge crests (alpha-cut quads or a dark shader strip), crosses (two boxes), turned spires (6-gon
   lathe). **Shader:** `House.shader` gets a *shingle* roof code (pointed scale rows, ~0.6 m courses, the tar colour with
   sun-bleached variation) and a *tarred plank* wall code (vertical boards, darker sills); no new texture assets.
4. **Budget (WebGL 2):** LOD0 ≤ 8 k tris (Borgund/Heddal; ≤ 4 k for small ones), LOD1 ≤ 1.5 k (no dragons, crests,
   arcades), LOD2 = the silhouette (tiers + turret, ~300); one LODGroup per church on its tile, shared house material,
   no extra textures; ≤ 33 in all of Norway, rarely two in view.
5. **Placement and siting** (site-norwegian-structures): `Buildings.Build` keeps the church's pad (carve), plinth and
   footprint box; for a matched church it skips the generic gabled-box extrusion and spawns the stave church object at
   the footprint centre, yawed to the axis. Collider = the existing footprint box/MeshCollider rings (walls, not dragon
   heads). Check on a slope (Urnes and Hopperstad stand on hillsides): plinth taller downhill, no gap under the sills.
6. **Proof:** EditMode tests — trigger rule (33 matches from a fixture of the 42 names, excluded areas/ruins/museums),
   spec sanity (every record's way id, nave ≤ footprint), orientation (apse at the east end), mesh closed and within
   LOD budgets, collider equals footprint; PreviewShots `-previewStaveChurches` (one framed shot per church).

## 5. Review and verification (build-asset-review-sheets, test-driving-game)

- **Review sheet per church:** the reference photo (credited: author, licence, Commons link) beside the in-game render
  from the **same view** (camera heading and elevation estimated from the photo, recorded in the spec), plus a second
  pair with the measured drawing beside an orthographic render at the same scale for proportions; labelled
  "procedural, `StaveChurchMesh` + `StaveChurchSpec` <id>". Saved outside `Assets/` (e.g. `~/rally-bake/review/stavechurch/`),
  shared privately with the owner. Pass: silhouette (number of tiers, turret shape, apse) reads the same at 50–150 m.
- **In the game:** share links `?drive=` at Borgund (E16), Heddal (E134), Lom, Urnes (Fv 331), Hopperstad, Ringebu,
  Kaupanger, Torpo (Rv 7); noon and dusk; drive past at the limit; the car hits the walls, not the dragon heads; no
  floating plinth; frame time at Borgund before/after (should not move).
- Full EditMode run green; WebGL 2 build checked in Chrome at Borgund and Heddal.

## 6. Licences and credits

- Reference images are **reference-only**: not shipped, not in the repo, not in the data bundle. The game ships only code
  (procedural meshes) built from measurements and observation. The buildings themselves are medieval (no copyright);
  Norway's freedom of panorama (åndsverkloven § 31) covers depicting the modern replicas.
- Credits are optional for references, but the README "Credits" gets these lines (Phase B):
  - "Stave church shapes and measurements: Store norske leksikon (snl.no), Wikipedia, Norges kirker (NIKU,
    norgeskirker.no); measured drawings by H. M. Schirmer, G. A. Bull, P. A. Blix, Chr. Christie, H. Thorsen, P. Hansen,
    W. Hansteen (Riksantikvaren / Fortidsminneforeningen archives, public domain, via Wikimedia Commons)."
  - "Stave church reference photographs (not shipped; used to model the churches): Wikimedia Commons — mendhak,
    Bjørn Erik Pedersen, Micha L. Rieser, Bjoertvedt, Superbass, DeServian1431, W. Bulach, kallerna, Roede (scan of
    W. Hansteen's 1888 drawing), Victuallers, Osloby2002, Christian David, Øyvind Holmstad, The Soul Driver, Erik den
    yngre, Eric Spenle, Rüdiger Stehn, Elena Giglia, BjoernEisbaer, Concierge.2C, Daniel Mietchen (CC0), DimiTalen (PD),
    Wolfmann, Trond Strandsberg, Tulipasylvestris, Zweisteinle, Giorgio Galeotti, Havardtl, Edmundo Sáez, Henny Stokseth,
    Diego Delso, Peter John Acklam, Municipal Archives of Trondheim, Nik, DXR, Henrik Dvergsdal, Bjørn Christian
    Tørrissen, Marius Vassnes; CC BY-SA as listed in tasks/plan_20261214_stave_churches.md §7."
  - "Stave church locations and footprints: © OpenStreetMap contributors, ODbL" (already covered by the buildings line).

## 7. Reference images to download (awaiting approval — **nothing downloaded**)

Target: `~/rally-bake/raw/stavechurch-refs/<church>/` (one folder per church; reference-only, never shipped, never
committed). URLs are the 1280 px Commons thumbnails; sizes from an HTTP HEAD (Content-Length) on 2026-12-14. Picks were
made from Commons metadata only (title, description, licence, size) — a pick that turns out to be the wrong view is
replaced in Phase B from the same category. 9 measured drawings (public domain except the 1888 Gol facade scan) + 45
photos. The three modern churches (Beiarn, Flaaten, Hindrem) have no Commons category: no reference, generic template.

**54 files, 21 849 903 bytes (≈ 21.8 MB).**

| # | Church (folder) | Kind | Commons file page | 1280 px file URL | Size (bytes) | Licence | Author / credit |
|---|---|---|---|---|---|---|---|
| 1 | borgund | drawing | [Borgund stavkyrkje 1 - RADT 286 01 0010.jpg](https://commons.wikimedia.org/wiki/File:Borgund_stavkyrkje_1_-_RADT_286_01_0010.jpg) | https://thumb.wikimedia.org/wikipedia/commons/thumb/9/99/Borgund_stavkyrkje_1_-_RADT_286_01_0010.jpg/1280px-Borgund_stavkyrkje_1_-_RADT_286_01_0010.jpg?utm_source=commons.wikimedia.org&utm_campaign=imageinfo&utm_content=thumbnail | 436,642 | Public domain | Herman Major Schirmer |
| 2 | borgund | photo | [2018 Borgund Stave Church.jpg](https://commons.wikimedia.org/wiki/File:2018_Borgund_Stave_Church.jpg) | https://thumb.wikimedia.org/wikipedia/commons/thumb/7/73/2018_Borgund_Stave_Church.jpg/1280px-2018_Borgund_Stave_Church.jpg?utm_source=commons.wikimedia.org&utm_campaign=imageinfo&utm_content=thumbnail | 868,868 | CC BY-SA 2.0 | mendhak |
| 3 | borgund | photo | [Borgund stave church exterior 20230926-1.jpg](https://commons.wikimedia.org/wiki/File:Borgund_stave_church_exterior_20230926-1.jpg) | https://thumb.wikimedia.org/wikipedia/commons/thumb/4/47/Borgund_stave_church_exterior_20230926-1.jpg/1280px-Borgund_stave_church_exterior_20230926-1.jpg?utm_source=commons.wikimedia.org&utm_campaign=imageinfo&utm_content=thumbnail | 375,553 | CC BY-SA 4.0 | Bjørn Erik Pedersen |
| 4 | heddal | drawing | [HEDDAL STAVKIRKE - an10071202168048.jpg](https://commons.wikimedia.org/wiki/File:HEDDAL_STAVKIRKE_-_an10071202168048.jpg) | https://thumb.wikimedia.org/wikipedia/commons/thumb/c/c8/HEDDAL_STAVKIRKE_-_an10071202168048.jpg/1280px-HEDDAL_STAVKIRKE_-_an10071202168048.jpg?utm_source=commons.wikimedia.org&utm_campaign=imageinfo&utm_content=thumbnail | 230,846 | Public domain | P. Hansen |
| 5 | heddal | photo | [Stavechurch-heddal.jpg](https://commons.wikimedia.org/wiki/File:Stavechurch-heddal.jpg) | https://thumb.wikimedia.org/wikipedia/commons/thumb/d/d5/Stavechurch-heddal.jpg/1280px-Stavechurch-heddal.jpg?utm_source=commons.wikimedia.org&utm_campaign=imageinfo&utm_content=thumbnail | 444,859 | Attribution | Micha L. Rieser |
| 6 | heddal | photo | [Heddal stavkirke RK 84513 IMG 9876.JPG](https://commons.wikimedia.org/wiki/File:Heddal_stavkirke_RK_84513_IMG_9876.JPG) | https://thumb.wikimedia.org/wikipedia/commons/thumb/0/02/Heddal_stavkirke_RK_84513_IMG_9876.JPG/1280px-Heddal_stavkirke_RK_84513_IMG_9876.JPG?utm_source=commons.wikimedia.org&utm_campaign=imageinfo&utm_content=thumbnail | 564,161 | CC BY-SA 4.0 | Bjoertvedt |
| 7 | urnes | drawing | [URNES STAVKIRKE - an10071204164094.jpg](https://commons.wikimedia.org/wiki/File:URNES_STAVKIRKE_-_an10071204164094.jpg) | https://thumb.wikimedia.org/wikipedia/commons/thumb/1/19/URNES_STAVKIRKE_-_an10071204164094.jpg/1280px-URNES_STAVKIRKE_-_an10071204164094.jpg?utm_source=commons.wikimedia.org&utm_campaign=imageinfo&utm_content=thumbnail | 176,284 | Public domain | Georg Andreas Bull |
| 8 | urnes | photo | [2023-07-04-Stabkirche Urnes-6781.jpg](https://commons.wikimedia.org/wiki/File:2023-07-04-Stabkirche_Urnes-6781.jpg) | https://thumb.wikimedia.org/wikipedia/commons/thumb/4/4c/2023-07-04-Stabkirche_Urnes-6781.jpg/1280px-2023-07-04-Stabkirche_Urnes-6781.jpg?utm_source=commons.wikimedia.org&utm_campaign=imageinfo&utm_content=thumbnail | 905,768 | CC BY-SA 4.0 | Superbass |
| 9 | urnes | photo | [Urnes Stave Church from north.jpg](https://commons.wikimedia.org/wiki/File:Urnes_Stave_Church_from_north.jpg) | https://thumb.wikimedia.org/wikipedia/commons/thumb/a/aa/Urnes_Stave_Church_from_north.jpg/1280px-Urnes_Stave_Church_from_north.jpg?utm_source=commons.wikimedia.org&utm_campaign=imageinfo&utm_content=thumbnail | 431,338 | CC BY-SA 4.0 | Bjørn Erik Pedersen |
| 10 | hopperstad | drawing | [HOPPERSTAD STAVKIRKE - an10071203193025.jpg](https://commons.wikimedia.org/wiki/File:HOPPERSTAD_STAVKIRKE_-_an10071203193025.jpg) | https://thumb.wikimedia.org/wikipedia/commons/thumb/3/3e/HOPPERSTAD_STAVKIRKE_-_an10071203193025.jpg/1280px-HOPPERSTAD_STAVKIRKE_-_an10071203193025.jpg?utm_source=commons.wikimedia.org&utm_campaign=imageinfo&utm_content=thumbnail | 191,687 | Public domain | Georg Andreas Bull |
| 11 | hopperstad | photo | [Hopperstad stavkirke, 2016-1.jpg](https://commons.wikimedia.org/wiki/File:Hopperstad_stavkirke,_2016-1.jpg) | https://thumb.wikimedia.org/wikipedia/commons/thumb/0/08/Hopperstad_stavkirke%2C_2016-1.jpg/1280px-Hopperstad_stavkirke%2C_2016-1.jpg?utm_source=commons.wikimedia.org&utm_campaign=imageinfo&utm_content=thumbnail | 458,833 | CC BY-SA 4.0 | Bjørn Erik Pedersen |
| 12 | hopperstad | photo | [Hopperstad Stave Church.JPG](https://commons.wikimedia.org/wiki/File:Hopperstad_Stave_Church.JPG) | https://thumb.wikimedia.org/wikipedia/commons/thumb/1/14/Hopperstad_Stave_Church.JPG/1280px-Hopperstad_Stave_Church.JPG?utm_source=commons.wikimedia.org&utm_campaign=imageinfo&utm_content=thumbnail | 437,280 | CC BY-SA 4.0 | DeServian1431 |
| 13 | lom | drawing | [LOM STAVKIRKE - an10071112097012.jpg](https://commons.wikimedia.org/wiki/File:LOM_STAVKIRKE_-_an10071112097012.jpg) | https://thumb.wikimedia.org/wikipedia/commons/thumb/e/e8/LOM_STAVKIRKE_-_an10071112097012.jpg/1280px-LOM_STAVKIRKE_-_an10071112097012.jpg?utm_source=commons.wikimedia.org&utm_campaign=imageinfo&utm_content=thumbnail | 419,892 | Public domain | Christian Christie |
| 14 | lom | photo | [00 1210 Lom Stave Church - Norway.jpg](https://commons.wikimedia.org/wiki/File:00_1210_Lom_Stave_Church_-_Norway.jpg) | https://thumb.wikimedia.org/wikipedia/commons/thumb/e/ee/00_1210_Lom_Stave_Church_-_Norway.jpg/1280px-00_1210_Lom_Stave_Church_-_Norway.jpg?utm_source=commons.wikimedia.org&utm_campaign=imageinfo&utm_content=thumbnail | 498,854 | CC BY-SA 4.0 | W. Bulach |
| 15 | lom | photo | [Lom stavkirke 2017.jpg](https://commons.wikimedia.org/wiki/File:Lom_stavkirke_2017.jpg) | https://thumb.wikimedia.org/wikipedia/commons/thumb/c/c4/Lom_stavkirke_2017.jpg/1280px-Lom_stavkirke_2017.jpg?utm_source=commons.wikimedia.org&utm_campaign=imageinfo&utm_content=thumbnail | 227,423 | CC BY-SA 3.0 | kallerna |
| 16 | gol | drawing | [Fasade sør Gol stavkirke.jpg](https://commons.wikimedia.org/wiki/File:Fasade_s%C3%B8r_Gol_stavkirke.jpg) | https://thumb.wikimedia.org/wikipedia/commons/thumb/3/39/Fasade_s%C3%B8r_Gol_stavkirke.jpg/1280px-Fasade_s%C3%B8r_Gol_stavkirke.jpg?utm_source=commons.wikimedia.org&utm_campaign=imageinfo&utm_content=thumbnail | 621,118 | CC BY-SA 4.0 | Roede |
| 17 | gol | photo | [Gol Stave Church 2024.jpg](https://commons.wikimedia.org/wiki/File:Gol_Stave_Church_2024.jpg) | https://thumb.wikimedia.org/wikipedia/commons/thumb/1/12/Gol_Stave_Church_2024.jpg/1280px-Gol_Stave_Church_2024.jpg?utm_source=commons.wikimedia.org&utm_campaign=imageinfo&utm_content=thumbnail | 668,125 | CC BY-SA 4.0 | Victuallers |
| 18 | gol | photo | [Folkemuseet på Bygdøy.jpg](https://commons.wikimedia.org/wiki/File:Folkemuseet_p%C3%A5_Bygd%C3%B8y.jpg) | https://thumb.wikimedia.org/wikipedia/commons/thumb/d/db/Folkemuseet_p%C3%A5_Bygd%C3%B8y.jpg/1280px-Folkemuseet_p%C3%A5_Bygd%C3%B8y.jpg?utm_source=commons.wikimedia.org&utm_campaign=imageinfo&utm_content=thumbnail | 302,269 | CC BY-SA 3.0 no | Osloby2002 |
| 19 | ringebu | drawing | [RINGEBU STAVKIRKE - an10161705030060.jpg](https://commons.wikimedia.org/wiki/File:RINGEBU_STAVKIRKE_-_an10161705030060.jpg) | https://thumb.wikimedia.org/wikipedia/commons/thumb/0/0d/RINGEBU_STAVKIRKE_-_an10161705030060.jpg/1280px-RINGEBU_STAVKIRKE_-_an10161705030060.jpg?utm_source=commons.wikimedia.org&utm_campaign=imageinfo&utm_content=thumbnail | 186,804 | Public domain | Håkon Thorsen |
| 20 | ringebu | photo | [Ringebu Stave Church.jpg](https://commons.wikimedia.org/wiki/File:Ringebu_Stave_Church.jpg) | https://thumb.wikimedia.org/wikipedia/commons/thumb/2/2e/Ringebu_Stave_Church.jpg/1280px-Ringebu_Stave_Church.jpg?utm_source=commons.wikimedia.org&utm_campaign=imageinfo&utm_content=thumbnail | 445,825 | CC BY-SA 4.0 | Christian David |
| 21 | ringebu | photo | [PermaLiv Ringebu stavkyrkje 18-04-22 8.jpg](https://commons.wikimedia.org/wiki/File:PermaLiv_Ringebu_stavkyrkje_18-04-22_8.jpg) | https://thumb.wikimedia.org/wikipedia/commons/thumb/4/42/PermaLiv_Ringebu_stavkyrkje_18-04-22_8.jpg/1280px-PermaLiv_Ringebu_stavkyrkje_18-04-22_8.jpg?utm_source=commons.wikimedia.org&utm_campaign=imageinfo&utm_content=thumbnail | 649,969 | CC BY-SA 4.0 | Øyvind Holmstad |
| 22 | kaupanger | drawing | [KAUPANGER STAVKIRKE - an10071203190128.jpg](https://commons.wikimedia.org/wiki/File:KAUPANGER_STAVKIRKE_-_an10071203190128.jpg) | https://thumb.wikimedia.org/wikipedia/commons/thumb/b/b8/KAUPANGER_STAVKIRKE_-_an10071203190128.jpg/1280px-KAUPANGER_STAVKIRKE_-_an10071203190128.jpg?utm_source=commons.wikimedia.org&utm_campaign=imageinfo&utm_content=thumbnail | 158,348 | Public domain | Georg Andreas Bull / Christian Christie |
| 23 | kaupanger | photo | [Kaupanger stavkyrkje 2018 take5.jpg](https://commons.wikimedia.org/wiki/File:Kaupanger_stavkyrkje_2018_take5.jpg) | https://thumb.wikimedia.org/wikipedia/commons/thumb/5/57/Kaupanger_stavkyrkje_2018_take5.jpg/1280px-Kaupanger_stavkyrkje_2018_take5.jpg?utm_source=commons.wikimedia.org&utm_campaign=imageinfo&utm_content=thumbnail | 565,540 | CC BY-SA 4.0 | Bjørn Erik Pedersen |
| 24 | kaupanger | photo | [00 3418 Kaupanger stave church, Sogndal.jpg](https://commons.wikimedia.org/wiki/File:00_3418_Kaupanger_stave_church,_Sogndal.jpg) | https://thumb.wikimedia.org/wikipedia/commons/thumb/6/64/00_3418_Kaupanger_stave_church%2C_Sogndal.jpg/1280px-00_3418_Kaupanger_stave_church%2C_Sogndal.jpg?utm_source=commons.wikimedia.org&utm_campaign=imageinfo&utm_content=thumbnail | 443,428 | CC BY-SA 4.0 | W. Bulach |
| 25 | hegge | photo | [Hegge stavkirke i Øystre Slidre.JPG](https://commons.wikimedia.org/wiki/File:Hegge_stavkirke_i_%C3%98ystre_Slidre.JPG) | https://thumb.wikimedia.org/wikipedia/commons/thumb/b/bd/Hegge_stavkirke_i_%C3%98ystre_Slidre.JPG/1280px-Hegge_stavkirke_i_%C3%98ystre_Slidre.JPG?utm_source=commons.wikimedia.org&utm_campaign=imageinfo&utm_content=thumbnail | 249,837 | CC BY-SA 3.0 | Øyvind Holmstad |
| 26 | hegge | photo | [Hegge stavkirke 18072022.jpg](https://commons.wikimedia.org/wiki/File:Hegge_stavkirke_18072022.jpg) | https://thumb.wikimedia.org/wikipedia/commons/thumb/6/62/Hegge_stavkirke_18072022.jpg/1280px-Hegge_stavkirke_18072022.jpg?utm_source=commons.wikimedia.org&utm_campaign=imageinfo&utm_content=thumbnail | 355,466 | CC BY-SA 4.0 | The Soul Driver |
| 27 | hegge | photo | [HeggeStavkirkeAvstand.jpg](https://commons.wikimedia.org/wiki/File:HeggeStavkirkeAvstand.jpg) | https://thumb.wikimedia.org/wikipedia/commons/thumb/2/24/HeggeStavkirkeAvstand.jpg/1280px-HeggeStavkirkeAvstand.jpg?utm_source=commons.wikimedia.org&utm_campaign=imageinfo&utm_content=thumbnail | 147,197 | CC BY-SA 4.0 | Erik den yngre |
| 28 | torpo | drawing | [TORPO STAVKIRKE - an10071112050011.jpg](https://commons.wikimedia.org/wiki/File:TORPO_STAVKIRKE_-_an10071112050011.jpg) | https://thumb.wikimedia.org/wikipedia/commons/thumb/a/a0/TORPO_STAVKIRKE_-_an10071112050011.jpg/1280px-TORPO_STAVKIRKE_-_an10071112050011.jpg?utm_source=commons.wikimedia.org&utm_campaign=imageinfo&utm_content=thumbnail | 226,462 | Public domain | Georg Andreas Bull / Christian Christie |
| 29 | torpo | photo | [Eglise en bois, stavkirke - panoramio.jpg](https://commons.wikimedia.org/wiki/File:Eglise_en_bois,_stavkirke_-_panoramio.jpg) | https://thumb.wikimedia.org/wikipedia/commons/thumb/6/64/Eglise_en_bois%2C_stavkirke_-_panoramio.jpg/1280px-Eglise_en_bois%2C_stavkirke_-_panoramio.jpg?utm_source=commons.wikimedia.org&utm_campaign=imageinfo&utm_content=thumbnail | 737,297 | CC BY 3.0 | Eric Spenle |
| 30 | torpo | photo | [Norwegen 1998 (026) Stabkirche Torpo (33546343042).jpg](https://commons.wikimedia.org/wiki/File:Norwegen_1998_(026)_Stabkirche_Torpo_(33546343042).jpg) | https://thumb.wikimedia.org/wikipedia/commons/thumb/f/f8/Norwegen_1998_%28026%29_Stabkirche_Torpo_%2833546343042%29.jpg/1280px-Norwegen_1998_%28026%29_Stabkirche_Torpo_%2833546343042%29.jpg?utm_source=commons.wikimedia.org&utm_campaign=imageinfo&utm_content=thumbnail | 462,055 | CC BY-SA 2.0 | Rüdiger Stehn from Kiel, Deutschland |
| 31 | uvdal | photo | [Uvdal stavkirke 20150723 200136.jpg](https://commons.wikimedia.org/wiki/File:Uvdal_stavkirke_20150723_200136.jpg) | https://thumb.wikimedia.org/wikipedia/commons/thumb/2/2f/Uvdal_stavkirke_20150723_200136.jpg/1280px-Uvdal_stavkirke_20150723_200136.jpg?utm_source=commons.wikimedia.org&utm_campaign=imageinfo&utm_content=thumbnail | 313,857 | CC BY 2.0 | Elena Giglia from Torino, Italia |
| 32 | uvdal | photo | [Uvdal stavkirke from northeast.jpg](https://commons.wikimedia.org/wiki/File:Uvdal_stavkirke_from_northeast.jpg) | https://thumb.wikimedia.org/wikipedia/commons/thumb/1/14/Uvdal_stavkirke_from_northeast.jpg/1280px-Uvdal_stavkirke_from_northeast.jpg?utm_source=commons.wikimedia.org&utm_campaign=imageinfo&utm_content=thumbnail | 414,244 | CC BY-SA 3.0 no | BjoernEisbaer |
| 33 | uvdal | photo | [Uvdal stavkirke - Exterieur 01.JPG](https://commons.wikimedia.org/wiki/File:Uvdal_stavkirke_-_Exterieur_01.JPG) | https://thumb.wikimedia.org/wikipedia/commons/thumb/3/33/Uvdal_stavkirke_-_Exterieur_01.JPG/1280px-Uvdal_stavkirke_-_Exterieur_01.JPG?utm_source=commons.wikimedia.org&utm_campaign=imageinfo&utm_content=thumbnail | 359,307 | CC BY-SA 3.0 no | Concierge.2C |
| 34 | roldal | photo | [Røldal Stavkyrkje (37993).jpg](https://commons.wikimedia.org/wiki/File:R%C3%B8ldal_Stavkyrkje_(37993).jpg) | https://thumb.wikimedia.org/wikipedia/commons/thumb/0/05/R%C3%B8ldal_Stavkyrkje_%2837993%29.jpg/1280px-R%C3%B8ldal_Stavkyrkje_%2837993%29.jpg?utm_source=commons.wikimedia.org&utm_campaign=imageinfo&utm_content=thumbnail | 384,738 | CC0 | Daniel Mietchen |
| 35 | roldal | photo | [Staafkerk Røldal.jpg](https://commons.wikimedia.org/wiki/File:Staafkerk_R%C3%B8ldal.jpg) | https://thumb.wikimedia.org/wikipedia/commons/thumb/3/38/Staafkerk_R%C3%B8ldal.jpg/1280px-Staafkerk_R%C3%B8ldal.jpg?utm_source=commons.wikimedia.org&utm_campaign=imageinfo&utm_content=thumbnail | 376,934 | Public domain | DimiTalen |
| 36 | roldal | photo | [RØLDAL STAVKYRKJE stavkirke kirke 13th century wooden stave church Ullensvang Norway Building Slate roof Winter Snow April Sunny Valley Houses Mountains Kirkegård Gravminner cemetery etc 2022-04-08 Fortegnet Distorted compressed pan.jpg](https://commons.wikimedia.org/wiki/File:R%C3%98LDAL_STAVKYRKJE_stavkirke_kirke_13th_century_wooden_stave_church_Ullensvang_Norway_Building_Slate_roof_Winter_Snow_April_Sunny_Valley_Houses_Mountains_Kirkeg%C3%A5rd_Gravminner_cemetery_etc_2022-04-08_Fortegnet_Distorted_compressed_pan.jpg) | https://thumb.wikimedia.org/wikipedia/commons/thumb/b/bf/R%C3%98LDAL_STAVKYRKJE_stavkirke_kirke_13th_century_wooden_stave_church_Ullensvang_Norway_Building_Slate_roof_Winter_Snow_April_Sunny_Valley_Houses_Mountains_Kirkeg%C3%A5rd_Gravminner_cemetery_etc_2022-04-08_Fortegnet_Distorted_compressed_pan.jpg/1280px-thumbnail.jpg?utm_source=commons.wikimedia.org&utm_campaign=imageinfo&utm_content=thumbnail | 128,374 | CC BY-SA 4.0 | Wolfmann |
| 37 | hoyjord | photo | [Høyjord stavkirke TRS.jpg](https://commons.wikimedia.org/wiki/File:H%C3%B8yjord_stavkirke_TRS.jpg) | https://thumb.wikimedia.org/wikipedia/commons/thumb/0/0a/H%C3%B8yjord_stavkirke_TRS.jpg/1280px-H%C3%B8yjord_stavkirke_TRS.jpg?utm_source=commons.wikimedia.org&utm_campaign=imageinfo&utm_content=thumbnail | 398,169 | CC BY-SA 3.0 | Trond Strandsberg |
| 38 | reinli | photo | [Reinli stavkirke 2022a.jpg](https://commons.wikimedia.org/wiki/File:Reinli_stavkirke_2022a.jpg) | https://thumb.wikimedia.org/wikipedia/commons/thumb/a/aa/Reinli_stavkirke_2022a.jpg/1280px-Reinli_stavkirke_2022a.jpg?utm_source=commons.wikimedia.org&utm_campaign=imageinfo&utm_content=thumbnail | 352,999 | CC BY-SA 4.0 | Tulipasylvestris |
| 39 | nore | photo | [Nore stavkirke 1.jpg](https://commons.wikimedia.org/wiki/File:Nore_stavkirke_1.jpg) | https://thumb.wikimedia.org/wikipedia/commons/thumb/8/87/Nore_stavkirke_1.jpg/1280px-Nore_stavkirke_1.jpg?utm_source=commons.wikimedia.org&utm_campaign=imageinfo&utm_content=thumbnail | 398,489 | CC BY-SA 4.0 | Zweisteinle |
| 40 | rollag | photo | [Rollag stavkirke TRS 1.jpg](https://commons.wikimedia.org/wiki/File:Rollag_stavkirke_TRS_1.jpg) | https://thumb.wikimedia.org/wikipedia/commons/thumb/9/95/Rollag_stavkirke_TRS_1.jpg/1280px-Rollag_stavkirke_TRS_1.jpg?utm_source=commons.wikimedia.org&utm_campaign=imageinfo&utm_content=thumbnail | 321,542 | CC BY-SA 3.0 | Trond Strandsberg |
| 41 | flesberg | photo | [Flesberg stavkirke TRS 1.jpg](https://commons.wikimedia.org/wiki/File:Flesberg_stavkirke_TRS_1.jpg) | https://thumb.wikimedia.org/wikipedia/commons/thumb/6/65/Flesberg_stavkirke_TRS_1.jpg/1280px-Flesberg_stavkirke_TRS_1.jpg?utm_source=commons.wikimedia.org&utm_campaign=imageinfo&utm_content=thumbnail | 278,734 | CC BY-SA 3.0 | Trond Strandsberg |
| 42 | hedalen | photo | [Hedalen Stave Church - Sør-Aurdal, Innlandet, Norway - Ca. June 12, 1989.jpg](https://commons.wikimedia.org/wiki/File:Hedalen_Stave_Church_-_S%C3%B8r-Aurdal,_Innlandet,_Norway_-_Ca._June_12,_1989.jpg) | https://thumb.wikimedia.org/wikipedia/commons/thumb/9/96/Hedalen_Stave_Church_-_S%C3%B8r-Aurdal%2C_Innlandet%2C_Norway_-_Ca._June_12%2C_1989.jpg/1280px-Hedalen_Stave_Church_-_S%C3%B8r-Aurdal%2C_Innlandet%2C_Norway_-_Ca._June_12%2C_1989.jpg?utm_source=commons.wikimedia.org&utm_campaign=imageinfo&utm_content=thumbnail | 616,209 | CC BY-SA 4.0 | Giorgio Galeotti |
| 43 | lomen | photo | [Lomen stave church.jpg](https://commons.wikimedia.org/wiki/File:Lomen_stave_church.jpg) | https://thumb.wikimedia.org/wikipedia/commons/thumb/2/23/Lomen_stave_church.jpg/1280px-Lomen_stave_church.jpg?utm_source=commons.wikimedia.org&utm_campaign=imageinfo&utm_content=thumbnail | 370,503 | CC BY-SA 4.0 | Havardtl |
| 44 | oye | photo | [Oye stave church.jpg](https://commons.wikimedia.org/wiki/File:Oye_stave_church.jpg) | https://thumb.wikimedia.org/wikipedia/commons/thumb/d/dd/Oye_stave_church.jpg/1280px-Oye_stave_church.jpg?utm_source=commons.wikimedia.org&utm_campaign=imageinfo&utm_content=thumbnail | 475,370 | CC BY-SA 4.0 | Edmundo Sáez |
| 45 | undredal | photo | [Undredal stavkirke-2016.jpg](https://commons.wikimedia.org/wiki/File:Undredal_stavkirke-2016.jpg) | https://thumb.wikimedia.org/wikipedia/commons/thumb/e/e3/Undredal_stavkirke-2016.jpg/1280px-Undredal_stavkirke-2016.jpg?utm_source=commons.wikimedia.org&utm_campaign=imageinfo&utm_content=thumbnail | 303,144 | CC BY-SA 4.0 | Henny stokseth |
| 46 | garmo | photo | [Stavkirke på Maihaugen.JPG](https://commons.wikimedia.org/wiki/File:Stavkirke_p%C3%A5_Maihaugen.JPG) | https://thumb.wikimedia.org/wikipedia/commons/thumb/3/3a/Stavkirke_p%C3%A5_Maihaugen.JPG/1280px-Stavkirke_p%C3%A5_Maihaugen.JPG?utm_source=commons.wikimedia.org&utm_campaign=imageinfo&utm_content=thumbnail | 487,744 | CC BY-SA 3.0 | Øyvind Holmstad |
| 47 | fantoft | photo | [Fantoft stavkirke, Bergen, Noruega, 2019-09-08, DD 91.jpg](https://commons.wikimedia.org/wiki/File:Fantoft_stavkirke,_Bergen,_Noruega,_2019-09-08,_DD_91.jpg) | https://thumb.wikimedia.org/wikipedia/commons/thumb/0/05/Fantoft_stavkirke%2C_Bergen%2C_Noruega%2C_2019-09-08%2C_DD_91.jpg/1280px-Fantoft_stavkirke%2C_Bergen%2C_Noruega%2C_2019-09-08%2C_DD_91.jpg?utm_source=commons.wikimedia.org&utm_campaign=imageinfo&utm_content=thumbnail | 441,120 | CC BY-SA 4.0 | Diego Delso |
| 48 | grip | photo | [Grip-Stave-church-Norway.jpg](https://commons.wikimedia.org/wiki/File:Grip-Stave-church-Norway.jpg) | https://thumb.wikimedia.org/wikipedia/commons/thumb/f/f0/Grip-Stave-church-Norway.jpg/1280px-Grip-Stave-church-Norway.jpg?utm_source=commons.wikimedia.org&utm_campaign=imageinfo&utm_content=thumbnail | 341,504 | CC BY-SA 3.0 | Peter John Acklam |
| 49 | haltdalen | photo | [Haltdalen Stavkirke (ca. 1955) (8134718102).jpg](https://commons.wikimedia.org/wiki/File:Haltdalen_Stavkirke_(ca._1955)_(8134718102).jpg) | https://thumb.wikimedia.org/wikipedia/commons/thumb/3/30/Haltdalen_Stavkirke_%28ca._1955%29_%288134718102%29.jpg/1280px-Haltdalen_Stavkirke_%28ca._1955%29_%288134718102%29.jpg?utm_source=commons.wikimedia.org&utm_campaign=imageinfo&utm_content=thumbnail | 463,224 | CC BY 2.0 | Municipal Archives of Trondheim from Trondheim, Norway |
| 50 | rodven | photo | [Rødven stave church.jpg](https://commons.wikimedia.org/wiki/File:R%C3%B8dven_stave_church.jpg) | https://thumb.wikimedia.org/wikipedia/commons/thumb/6/6b/R%C3%B8dven_stave_church.jpg/1280px-R%C3%B8dven_stave_church.jpg?utm_source=commons.wikimedia.org&utm_campaign=imageinfo&utm_content=thumbnail | 481,939 | CC BY-SA 2.0 | Nik |
| 51 | kvernes | photo | [Kvernes Stavkyrkje, Averøy, South view 20150604 1.jpg](https://commons.wikimedia.org/wiki/File:Kvernes_Stavkyrkje,_Aver%C3%B8y,_South_view_20150604_1.jpg) | https://thumb.wikimedia.org/wikipedia/commons/thumb/2/27/Kvernes_Stavkyrkje%2C_Aver%C3%B8y%2C_South_view_20150604_1.jpg/1280px-Kvernes_Stavkyrkje%2C_Aver%C3%B8y%2C_South_view_20150604_1.jpg?utm_source=commons.wikimedia.org&utm_campaign=imageinfo&utm_content=thumbnail | 315,271 | CC BY-SA 4.0 | DXR |
| 52 | eidsborg | photo | [Eidsborg stavkirke i Tokke.jpg](https://commons.wikimedia.org/wiki/File:Eidsborg_stavkirke_i_Tokke.jpg) | https://thumb.wikimedia.org/wikipedia/commons/thumb/0/0b/Eidsborg_stavkirke_i_Tokke.jpg/1280px-Eidsborg_stavkirke_i_Tokke.jpg?utm_source=commons.wikimedia.org&utm_campaign=imageinfo&utm_content=thumbnail | 314,634 | CC BY-SA 3.0 | Henrik Dvergsdal |
| 53 | hore | photo | [Hoere-Stave-Church-2020.jpg](https://commons.wikimedia.org/wiki/File:Hoere-Stave-Church-2020.jpg) | https://thumb.wikimedia.org/wikipedia/commons/thumb/5/5f/Hoere-Stave-Church-2020.jpg/1280px-Hoere-Stave-Church-2020.jpg?utm_source=commons.wikimedia.org&utm_campaign=imageinfo&utm_content=thumbnail | 344,289 | CC BY-SA 4.0 | Bjørn Christian Tørrissen |
| 54 | gol-nye | photo | [Gol nye stavkirke.jpg](https://commons.wikimedia.org/wiki/File:Gol_nye_stavkirke.jpg) | https://thumb.wikimedia.org/wikipedia/commons/thumb/9/9a/Gol_nye_stavkirke.jpg/1280px-Gol_nye_stavkirke.jpg?utm_source=commons.wikimedia.org&utm_campaign=imageinfo&utm_content=thumbnail | 279,537 | CC BY-SA 4.0 | Marius Vassnes |

Download rules for Phase B (after approval): one sequential pass with a generic User-Agent, ≥ 2 s between files (Commons
rate-limits — we hit HTTP 429 on the API during this research), each file into its own church folder with a
`SOURCE.txt` (file page URL, author, licence, date fetched); check `df -h /` first (lessons 2026-12-14).

## 8. Phases

- [x] **A. References** (this plan): church list, types, dimensions with sources, modelling and review approach,
  download list with sizes. Nothing downloaded, no code touched.
- [ ] **A2. Owner:** approve the 54 downloads (≈ 21.8 MB) or a subset (e.g. only the 12 major churches: 36 files).
- [ ] **B1.** Download to `~/rally-bake/raw/stavechurch-refs/`; measure heights from the drawings; fill `StaveChurchSpec`
  records (sources per value); confirm colours from photos.
- [ ] **B2.** `StaveChurchMesh` + shader codes (shingle, tarred plank), LODs, trigger rule and placement in `Buildings`,
  EditMode tests, `-previewStaveChurches`.
- [ ] **B3.** Review sheets (12 major churches first, then the rest), owner review, fixes.
- [ ] **B4.** In-game drive checks, frame time, docs (unity/README-world.md, ARCHITECTURE, CHANGES, README credits, Help if
  the landmarks are mentioned), lessons.

## 9. Open questions for the owner

1. Approve all 54 reference downloads, or only the 12 major churches (36 files, ≈ 15 MB)?
2. Should Gol at Bygdøy (Oslo) and Garmo (Maihaugen) and Haltdalen (Sverresborg) be modelled where they stand today
   (museum sites) — yes by default, since that is where OSM puts them.
3. Dragon heads and crests are the most expensive detail (LOD0 only); OK to leave them out of LOD1?

## 10. Phase B — done 2026-12-14 (owner approved all 54 downloads; museum churches modelled where OSM puts them)

**Downloads.** All 54 files fetched one at a time (2.5 s apart, generic User-Agent) to `~/rally-bake/raw/stavechurch-refs/<church>/`
with a `SOURCE.txt` per folder; sizes matched the HEAD values. **Swaps (wrong views; same category, similar licence/size; the
replaced file moved to `<church>/_replaced/`, both listed in SOURCE.txt):**
1. #03 Borgund: `Borgund stave church exterior 20230926-1.jpg` (a close-up of the turret panel) → `Borgund stave church 20230926.jpg`
   (Bjørn Erik Pedersen, CC BY-SA 4.0, 386 514 B).
2. #19 Ringebu drawing: `RINGEBU STAVKIRKE - an10161705030060.jpg` (a small outbuilding) → `RINGEBU STAVKIRKE - an10161705030062.jpg`
   (H. Thorsen, long section, public domain, 528 647 B).
3. #21 Ringebu: `PermaLiv Ringebu stavkyrkje 18-04-22 8.jpg` (a window close-up) → `Ringebu Stavkyrkje 11 (7873256268).jpg` (also a
   window close-up) → `Norwegen 1998 (777) Ringebu stavkirke (50582047838).jpg` (Rüdiger Stehn, CC BY-SA 2.0, 323 324 B).
4. #27 Hegge: `HeggeStavkirkeAvstand.jpg` (church a speck in a landscape) → `Hegge Kirke (Valdres) - no-nb digifoto … 22958.jpg`
   (a photo negative) → `Øystre Slidre - no-nb digifoto 20160303 00032 NB MIT FNR 07065.jpg` (National Library, public domain, 227 483 B).
5. #50 Rødven: `Rødven stave church.jpg` (a wall close-up) → `2007 06 10 Rodven stavkirke.jpg` (Frode Inge Helland, CC BY 2.5, 418 831 B).
Kept set: 54 files, 21 893 240 bytes; with the 7 replaced files the folder holds 24 440 992 bytes.

**Built** (files: `Runtime/World/StaveChurches.cs`, `StaveChurchTable.cs`, `Buildings.StaveChurch.cs`; `Buildings.cs` partial +
the hand-off + LOD objects; `Resources/House/House.shader` shingle (cladding 7) and arcade (window style 3);
`Editor/PreviewStaveChurches.cs`; `Tests/EditMode/World/StaveChurchTests.cs`): see unity/README-world.md "Stave churches".
- Budget: LOD0 40–362 triangles (Borgund-type 362), LOD1 28–186, LOD2 28–150; one LODGroup (3 renderers, 1 draw call
  at a time) per church, shared house material, no texture; ≤ 33 in Norway. Heights: Borgund 22.2 m (drawing 21), Heddal 25.7 m (26).
- Tests: full EditMode suite 1161: 1160 passed, the one failure was the new LOD-budget test's own bound (Urnes, a small church,
  has 122 triangles; Undredal 40); bounds fixed and `StaveChurchTests` re-run 7/7.
- In the live game (`PreviewShots -previewLive -previewPoses`): Borgund, Heddal, Urnes and Lom stand on their real footprints
  (shots in the agent scratchpad `stave/runs/r1_game_*`).
- Review sheets (reference photo beside the same-direction render, measured drawing beside the orthographic south elevation,
  LODs; credits on each): `~/rally-bake/review/stavechurch/<church>.jpg` and `index.jpg`.

**Open (for the owner's review):** heights other than Borgund/Heddal are estimates from photos; Kvernes' turret too small,
Høyjord's roof too light, Lom's spire should be golden, Uvdal/Nore's transepts and turned spires read weakly, the gallery and
west porch are boxes (no open arcade geometry), Rødven's wall props and Kvernes' buttresses are not modelled; a church within 8 m
of a road centre is skipped like any house (not checked for all 33); the three modern ones use the template.

**Credits** added to README "Credits" (§6, final list after the swaps).
