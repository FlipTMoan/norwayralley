# Plan: Norway's famous landmarks with their real look (2026-12-14)

> Owner (2026-12-14): "the most famous other landmarks in Norway should be rendered in a way resembling actual look:
> Ishavskatedralen, Nidarosdomen, Akershus festning etc."

Status: **Phase A (choose, research, plan) done; nothing downloaded, no code touched.** Phase B waits for the owner's answers
(§10) and approval of the download list (§11). Follows `tasks/plan_20261214_stave_churches.md` (same approach: a record
per OSM building keyed by id, fitted to the footprint, one shared house material, LODs, review sheets). Older related plan:
`tasks/plan_20261120_landmarks.md` (landmark *points* for a photo camera; a different feature, and it can reuse §2's list).
Skills: plan-game-assets, build-norwegian-driving-towns, site-norwegian-structures, build-asset-review-sheets, test-driving-game.

Sources used: the OSM extract of 2026-12-08 (`~/rally-bake/work/osm/norway.gpkg`), with heights taken from its
`building:part` ways; Store norske leksikon (SNL); Wikipedia no/en (WP); lokalhistoriewiki (LHW); Bymuseet i Bergen;
nasjonaleturistveger.no; arkitekturguide.uit.no; Riksantikvaren; Forsvarsbygg; visitnorway; archdaily/designboom (for The
Twist); Lovdata (åndsverkloven § 31). Facts were read, not copied. "nf" means not found and "est." means an estimate with its
basis given.

## 1. Findings from the data that shape the design

1. **Most landmarks are already mapped in 3D in OSM.** Their `building:part` ways carry `height`, `min_height`,
   `roof:shape` and `roof:height`: Nidarosdomen has 167 parts (nave 35 m, central spire to 82 m, west towers 36 m),
   Ishavskatedralen 11 stacked panels (17.5 → 35 m in 2.5 m steps), Akershus slott 41 parts (towers 31 m with spires to
   36 m), the Opera 29, Holmenkollbakken 23 (the in-run tower stacked 10 → 60 m), Stortinget 9, Rådhuset 12, Stavanger
   domkirke 12, Bergenhus 12, Slottet 5 (as relations) and Fram 3. **The bundle drops all of them.** `bake_osm.py` reads
   only polygons with `building`, and GDAL puts closed `building:part` ways in the *lines* layer. So the game sees only
   the outline, drawn as a generic gabled or flat box (flat once it is longer than 90 m or wider than 60 m: lengths are
   clamped in `Buildings.cs`).
2. **Ids:** `Building.Id` is the raw OSM id, and relations get `tags["type"]="multipolygon"`. Three landmarks are
   relations: Ishavskatedralen (r21003810), Akershus slott (r13931023) and Slottet (r12267199). A record key must therefore
   be (type, id), not the id alone as the stave-church table uses.
3. **Walls are lines.** Akershus, Fredriksten and Vardøhus are mapped as areas (`historic=fortress/fort`, no building)
   plus `barrier=city_wall` or `retaining_wall` lines. The bake keeps only `barrier=fence`, so the ramparts exist nowhere
   in the game today.
4. **Point-only landmarks:** the Lindesnes lighthouse tower, the Nordkapp globe and the Stegastein platform have no
   building polygon in the extract (they are OSM nodes or not mapped). They need coordinate records.
5. Houses within 8 m of a road centre are skipped, as are those in the fjord (ground < 0.8 m) or on a cliff (slope
   > 0.6). The Twist spans a river, so the house pad carve must not flatten the riverbed under it.
6. Bridges (Tromsøbrua, Storseisundet) are road decks built by `Roads/Bridges.cs` + `BridgeMesh.cs`, with no structure
   styles (arch, cantilever). They are left out of this plan (§10 Q5).

## 2. The list (24 landmarks, ranked)

Ranking = fame (national symbol, postcard, UNESCO, tourist numbers) × visibility from a drivable road × how much a real
shape gains over today's box. The owner's three come first.

| Rank | Landmark | Place | Why |
|---|---|---|---|
| 1 | **Nidarosdomen** | Trondheim | National sanctuary, coronation church; its silhouette (west front, green spire) identifies Trondheim; a 102 m building that is a flat box today |
| 2 | **Akershus festning + slott** | Oslo | The owner's pick; the fjord-front castle with two spired towers on grassy bastions, seen from Akershusstranda, Kongens gate and E18 |
| 3 | **Ishavskatedralen** | Tromsø | The owner's pick; the most photographed modern church in Norway; at the east end of Tromsøbrua (E8 approach) |
| 4 | Operahuset | Oslo | National symbol since 2008; a white sloping roof seen from Dronning Eufemias gate and E18 Bjørvika |
| 5 | Holmenkollbakken | Oslo | Seen from half of Oslo; a cantilevered steel in-run 64 m high above Holmenkollveien |
| 6 | Bryggen | Bergen | UNESCO; the row of coloured wharf gables along the street Bryggen |
| 7 | Det kongelige slott | Oslo | The end of Karl Johan; Parkveien and Drammensveien pass it |
| 8 | Oslo rådhus | Oslo | Two red brick towers (63/66 m) on the harbour, the Nobel venue |
| 9 | Stortinget | Oslo | Parliament; Karl Johan/Akersgata; yellow brick with its round hall |
| 10 | Nordkapphallen + globe | Nordkapp | The end of E69, the goal of every road trip north |
| 11 | Lindesnes fyr | Lindesnes | Mainland's southern tip, the other end of the "Lindesnes–Nordkapp" trip; end of fv. 460 |
| 12 | Stavanger domkirke | Stavanger | Norway's best-kept medieval cathedral, beside Breiavatnet in the city centre |
| 13 | Håkonshallen + Rosenkrantztårnet | Bergen | Bergenhus on Vågen, at the north end of Bryggen |
| 14 | Stegastein | Aurland | The icon of the National Tourist Routes; the deck juts out at the roadside of fv. 243 |
| 15 | Fredriksten festning | Halden | Above Halden town and the E6 approach; Karl XII's death in 1718 |
| 16 | Vikingskipet | Hamar | The 250 m upturned hull from the 1994 Olympics, clearly visible from E6 |
| 17 | Røros kirke (Bergstadens Ziir) | Røros | UNESCO mining town; the white stone church with a tower above the town (Rv 30) |
| 18 | Kristiansten festning | Trondheim | The white donjon on the hill above Bakklandet |
| 19 | Stiftsgården | Trondheim | Scandinavia's largest wooden palace, a 58 m yellow facade right on Munkegata |
| 20 | Vardøhus festning | Vardø | The world's northernmost fortress, an 8-pointed star; at the end of E75 |
| 21 | Eidsvollsbygningen | Eidsvoll | Where the constitution was written in 1814 |
| 22 | Domkirkeodden (glass shelter) | Hamar | A faceted glass "tent" over the cathedral ruins by Mjøsa (Strandvegen) |
| 23 | The Twist (Kistefos) | Jevnaker | A modern icon (BIG, 2019) bridging the Randselva by Rv 35 |
| 24 | Frammuseet (+ Gjøa) | Oslo, Bygdøy | The A-frame polar ship halls on Bygdøynesveien |

**Reserves** (not in the 24; the owner may swap them in): MUNCH (Oslo 2021, 60 m leaning top; w545260792), Vemork power
station (Rjukan, w158866790/w705846147, 48 × 10 m stone hall on a ledge by fv. 37), Gamle Bybro (Trondheim, the red
portal; a pedestrian bridge, w5105781), Fløibanen lower station (w165297871, too small to read from a car), Tromsøbrua and
Storseisundbrua (bridges: §10 Q5).

## 3. Per-landmark records

Columns: OSM = what the generator matches (type + id), footprint = minimum rotated rectangle L × W in EPSG:25833 and the
long-axis azimuth; "Parts" = the OSM `building:part` heights (OSM, ODbL); dimensions with source; colour/material;
features the driver must see; approach (§4 tiers S / P / B); legal (§5).

### 3.1 The owner's three

**Nidarosdomen**: w417245741 `building=cathedral`, 63.4269 N 10.3969 E; footprint 102 × 51 m, az 92°, n = 299.
- Parts (OSM): nave "Skibet" 42 × 13 m, height 35 m with a 12 m copper gable roof; choir "Koret" 28 × 15, 32 m (roof 10);
  north and south transepts 16–17 × 14, 26 m (roof 10); aisles 41–42 × 5, 15 m, copper skillion; central tower
  "Hovedtårnet" 14 × 14, 38 m, with the copper spire part (12 × 12, min 38 → 82 m); west towers 8 × 7, 36 m, stone top;
  west front screen 41 × 1–2 m, 23 m; octagon/east chapel 12 × 12, 36 m pyramid (roof 18); chapels 11–15 m.
- Dimensions: 102 × 50 m including the transepts; nave 40 × 23 m; octagon 18 m across; **spire top 87 m (measured 2016;
  earlier 91 m)** (SNL, WP no). OSM's 82 m differs by 5 m → use 87 m (SNL) and log the OSM value.
- Colour: soapstone/greenschist grey-green (OSM `building:colour` #c3c0b9); green copper roofs (WP no).
- Features: wide screen-like west front between two square towers (rose window as a dark disc); slim green spire over the
  crossing; long nave with buttresses and lower aisle roofs; transept gables; polygonal octagon at the east end.
- Approach: **P**, with about 20 parts built from the OSM parts and SNL numbers; west front = a flat screen with a niche
  grid (shader code). LOD0 ≤ 5 k triangles (the exception the owner allowed).
- Legal: the building is free (§ 31); the ~76 west-front statues are 20th-century artworks (Leirdal, Schiøll, Fredriksen,
  Vaa, Rasmussen, Raknes …) → **plain niches only, no figures**.
- Seen from Bispegata/Kongsgårdsgata and the Elgeseter bridge approach (check the streets in OSM in Phase B).

**Akershus festning + slott**: slott r13931023 (relation, `building=castle`, stone) 117 × 54 m, az 166°, 59.9067 N
10.7362 E; fortress area r12391390 533 × 249 m (`historic=fortress`, not a building); walls = 10 `barrier=city_wall` lines
(main 670 m, others 18–290 m, `material=stone`).
- Parts (OSM): the castle stands on a 10 m stone plinth (rock + base part `height=10`, so the wings have `min_height=10`);
  Nordfløyen 31 m (gable, tiles), Sydfløyen 24 m (hipped), Romeriksfløyen 24 m, Fruerstue-/Fadebursfløyen 19 m,
  Skriverstuefløyen 22 m; **Blåtårnet** and **Romeriketårnet** 6 × 6 m, 31 m, with copper pyramid spires to 36 m; two
  copper domes to 32 m; Vågehalstårnet 19 m flat (green copper); Jomfrutårnet 9 × 9, 18 m with a tiled pyramid.
- Dimensions: no wall or tower heights are published (WP no, LHW); OSM part heights are the best numbers we have. The
  fortress is about 170 daa (WP no).
- Colour: grey stone, the upper brick wings rendered light (OSM `building:colour` #ffcb7e on some wings, roof tiles red;
  confirm from photos); copper green spires and domes; grass on the bastion tops.
- Features: grey castle block on the rock above the fjord; two slim spired towers; steep tiled roofs; low angled
  bastions with grass tops along Akershusstranda.
- Approach: **P** for the castle (about 15 parts); **B wall builder** for the bastions (a stone-faced earth wall along
  each city_wall line, sloped face, grass top, height est. 6–8 m from photos; the lines are copied into the record, so no
  re-bake is needed; §10 Q4). The other ~70 buildings in the area stay ordinary houses with a colour override (**S**):
  Kavaleristallen, Halmlageret, Store provianthus and others carry `roof:material=roof_tiles`. LOD0 ≤ 4 k for the castle
  and ≤ 2 k for the walls.
- Legal: medieval/Renaissance, free; the modern memorials in the grounds (e.g. the national memorial) are not modelled.

**Ishavskatedralen (Tromsdalen kirke)**: r21003810 (relation) `building=church`, 69.6480 N 18.9875 E; footprint 53 × 29 m,
az 140°, n = 57.
- Parts (OSM): **11 gabled panels**, each about 4 m deep along the axis, widths 13 → 29 m, ridges at 17.5, 20, 20, 22.5,
  22.5, 25, 25, 27.5, 30, 32.5, 35 m (`roof:shape=gabled`, `roof:orientation=across`, eave at 1 m, so the roof reaches the
  ground); a 5 m entrance block.
- Dimensions: west front **35 m** (WP no); 1964–65, Jan Inge Hovig (1920–1977) (SNL).
- Colour: aluminium cladding, white to pearl grey (WP no / LHW); glazing strips between the stepped panels; a tall glazed
  triangle on the west gable with a cross.
- Features: stepped A-frames rising toward the west front; white against the mountain; glass in the steps.
- Approach: **P** (11 A-prisms from the OSM parts, offset in height and width, plus glass strips and the gable glass,
  using the House shader's glass/window code). LOD0 about 400 triangles.
- Legal: building, free (§ 31). **The east glass mosaic "Kristi gjenkomst" by Victor Sparre (1919–2008) is an artwork**
  → a neutral tinted pane only.
- Seen from Tromsøbrua and the E8 through Tromsdalen.

### 3.2 The others

| # | Landmark (OSM) | Footprint / parts (OSM) | Dimensions (source) | Colour / material | Features to show | Approach | Legal note |
|---|---|---|---|---|---|---|---|
| 4 | **Operahuset** w810259696 `civic`, `roof:shape=skillion`; 59.9075 10.7527 | 228 × 122, az 112°; parts: foyer glass 129 × 120, 20 m (skillion to the water); stage block 106 × 64, 23 m; fly tower 30 × 24, **35 m** flat; 25 m and 15–18 m blocks | 207 × 110 m; **fly tower 54 m** (WP no; probably over a different datum, so measure with the DTM in Phase B); foyer glass 15 m | White Carrara marble roof, white aluminium fly tower, glass foyer | Large white planes sloping into the fjord; a white box tower off-centre; tall glass wall under a cantilevered edge | **B**: sloping planes from the OSM parts (a skillion surface per part, edges to the water level) + a fly tower box | Snøhetta, building, free. **Not**: "She Lies" (Bonvicini) in the basin; the fly-tower cladding relief (Løvaas & Wagle) → plain panels |
| 5 | **Holmenkollbakken** w173145217 `man_made=ski_jump`, steel; 59.9645 10.6660 | 170 × 75, az 125°; in-run tower parts stacked 10→14→…→60 m (16 × 11 m steps of 4 m); 3 stands 82–139 m long, 8 m, concrete skillion | **64 m** superstructure, in-run 97 m, 36° max (WP en) | Steel, light grey wind screen (photos to confirm) | One continuous cantilevered in-run ending in a tall tip; the landing slope into the arena; stands | **B**: in-run = a tapered box swept along a profile from the OSM tower parts; stands P | JDS 2010, a structure, free. **Not**: the King Olav V statue (Annasif Døhlen) |
| 6 | **Bryggen** area r7176196 (197 × 47) + ~12 front buildings, e.g. w331274532 81 × 11, w331274524 67 × 10, w331274604 66 × 9, w331274530 56 × 10 (3–4 levels), az 49° | Long narrow strips running back from the quay; the gable is at the harbour end | 2–3 storeys, one window in the gable (Bergen kommune, SNL); front row rebuilt after 1702, the north half copied in 1980 (SNL); gable heights nf → est. eaves 9–11 m, steep pitch about 55° | Red, ochre, white, brown panelling (photos); dark tiled roofs | A row of steep gables facing Vågen in mixed colours; hoist beams in the gable tops | **S+**: buildings inside the Bryggen polygon get a "wharf gable" style (gable toward the quay, panel, colour per id from the photo palette, a hoist beam) | Medieval/1702 buildings, free. **Not**: the Snorre statue (Vigeland), the carved head at Svensgården |
| 7 | **Det kongelige slott** r12267199 (relation) `palace`; 59.9171 10.7274 | 101 × 74, az 34°; parts (relations): base 8 m; main wing 101 × 28, 25 m hipped (roof 3); side wings 41 × 15, 16 m, copper roofs; portico 26 × 19, 25 m gabled | Main wing 100.8 × 24.1, 23 m; wings 40.7 × 14.3, 16 m; 6 Ionic columns (WP no) | Rendered brick, cream/yellowish (colour nf in the text sources → from photos); low roofs | Long low neoclassical block with the central pediment and columns; even window rows | **P** (4 parts + portico columns as 6 octagonal prisms) | 1849, free. **Not**: the Karl Johan statue (Bergslien; public domain but a sculpture, out of scope) |
| 8 | **Oslo rådhus** w24900009 `public`, `height=66`, brick; 59.9120 10.7337 | 82 × 63, az 29°; parts: 2 towers 32 × 16 (20 levels), central block 61 × 50, 27 m, hall roof 27.4 m | **Towers 63 m (west) and 66 m (east), tops level** (WP no); 1931–50, Arneberg (d. 1961) & Poulsson (d. 1958) | Red brick (#841F27 OSM); flat tops | Two massive flat-topped brick towers with vertical window bands; low block between | **P** (towers, block, window-band shader) | Building, free. **Not**: the astronomical clock, reliefs (Werenskiold), sculptures (Grimeland, Grimdalen, Schiøll, Storm, Vaa, Nome) → plain brick |
| 9 | **Stortinget** w29132806 `public`, brick; 59.9130 10.7401 | 67 × 62, az 123°; parts: wings 18–20 m with copper hipped/gabled roofs; round hall 27 × 27, 22 m pyramidal; 21 × 21, 20 m | Dimensions nf (WP); 1866, Langlet (1824–1898) | Yellow brick, grey brick details, granite base (WP no) | Semicircular hall block toward Eidsvolls plass; symmetrical wings; round-arched windows | **P** (half-cylinder hall from the round part + wings) | Free. **Not**: the granite lions (Borch) |
| 10 | **Nordkapphallen** w29378511 `retail` 95 × 44, az 84°; **globe**: point 71.17100 N 25.78300 E (Wikidata) | Hall outline only; no heights | Hall 1958 (Cappelen & Rodahl), round restaurant 1990 (UiT arkitekturguide); globe 1978, steel rings, on a stepped base; size nf → est. about 3 m sphere on a 4–5 m pillar (photos) | Concrete, stone, slate; the round part's cone roof with a white sphere; globe steel grey | Low stone hall; the cone with the white ball; the skeletal globe at the cliff edge | Hall **P**; globe **B** (lat/long rings as thin tori, about 600 triangles) by coordinate | Hall free. Globe: a monument/structure without a known designer → §10 Q2. **Not**: "Children of the Earth" reliefs, "Mother and child" sculpture |
| 11 | **Lindesnes fyr**: tower = point 57.9825 N 7.0467 E (WP); keeper's house w435877512, ruins w279619945–49 | No tower polygon | **16.1 m cast-iron tower, 1915**, light 50.1 m above the sea (WP en, LHW); diameter nf → est. 4 m | White tower, red lantern; granite base | A short white tower with a red top on bare rock | **P** by coordinate (8-gon tower, gallery, lantern, cap: about 250 triangles); the keeper's houses stay houses with white paint | 1915, free |
| 12 | **Stavanger domkirke** w31763779 `cathedral`, stone; 58.9696 5.7334 | 66 × 22, az ≈ E–W; parts: nave 64 × 12, 19 m (roof 6); aisles 31 × 21, 10 m; **east towers 8 × 7, 26 m with 10 m copper pyramids**; turrets 15–17 m | Nave 25.8 × 18 m, choir 20.5 × 8 m (WP no); spires 1746 | Grey soapstone/greenschist; **black slate roof** (WP no; OSM says grey tiles: photo decides) | Gothic east gable with a big window between two slim pyramid towers; long nave roof | **P** | Medieval, free. **Not**: Sparre's choir glass (interior anyway) |
| 13 | **Håkonshallen** w26249100 `civic`, `height=25`, `roof:height=9`, stone; **Rosenkrantztårnet** w487618640 21 × 14; 60.3997 5.3175 | Hall 43 × 28 (OSM outline includes the stair annex); tower parts 21 × 14, 22 m + 19 × 12 to 28 m gable, onion turret to 26 m | Hall 37 × 16.4 m, 3 storeys, inner hall 17 m to the ridge (LHW, Bymuseet); tower height nf (OSM 28 m) | Grey rubble stone, soapstone dressings; dark roof | Tall plain hall with very steep stepped gables; the tower with parapet, onion-domed stair turret and spire | **P** (both) | Medieval, rebuilt 1950s–60s, free. **Not**: the Rosenkrantz arms (plain shape) |
| 14 | **Stegastein**: point 60.90836 N 7.21279 E (nasjonaleturistveger) | Not in the extract | Deck **30 m out**, glass end, 650 m above the fjord (NTR); width nf → est. 4 m; Saunders & Wilhelmsen 2006 | Laminated pine deck (warm brown), steel, glass end | A deck that bends down off the road bend, held in mid-air | **B** by coordinate + heading (from the road and DTM, checked against photos): a curved slab and a steel frame (about 300 triangles) | Architecture, free (§ 31 byggverk) |
| 15 | **Fredriksten festning** area w228874452 (280 × 156) + `city_wall` lines 544/300/210/153 m and retaining walls; 59.1197 11.3968 | Buildings inside: civic (60 × 37, 70 × 31 …), Øvre magasin, Østre kurtine | 1661–1701 (SNL); wall heights nf → est. from photos | Grey stone walls; white/ochre buildings | Long grey walls following the cliff above Halden; bell tower; white barracks | Walls **B** (same wall builder as Akershus); buildings **S** | Free. **Not**: the 1938 Karl XII monument |
| 16 | **Vikingskipet** w28287844 `sports_centre`; 60.7930 11.1010 | 256 × 105, az 29° | **250 × 110 m, 36 m high**, glulam (visitnorway); Torp + Biong & Biong 1992 | Dark grey/blue-grey roof (photos) | A huge upturned hull with pointed ends and clinker-like ribs; very low sides | **B**: a lofted hull (about 16 ribs × 10 segments, about 700 triangles) | Building, free |
| 17 | **Røros kirke** w165624467 `church`; 62.5774 11.3878 | 51 × 30, az 172° | 1784, Neumann/Aspaas (SNL); tower height nf (one snippet says 50 m → measure from photos) | **Whitewashed stone, dark quoins; tarred-shingle mansard roof** (WP no) | A big white church with black corners and a tall stepped tower with a lantern above the low town | **P** (octagonal body, mansard, 3-stage tower) | Free |
| 18 | **Kristiansten**: Donjon w17693566 `height=20`, hipped, stone roof, plaster; area w10243780 172 × 118; 63.4270 10.4110 | 17 × 15 | Donjon 17 × 12.5 m, 3–4 storeys (LHW, Forsvarsbygg) | **White plaster**, grey roof | A white tower on the hill | **S** (white, hipped, height 20 from the tag); ramparts optional (no wall lines in OSM) | Free |
| 19 | **Stiftsgården** w87313159 `civic`, 2 levels, hipped, wood; 63.4316 10.3951 | 59 × 45 (U-plan), az 173° | **58 m** facade (WP en; LHW 56 m), 2 storeys of about 4.3 m (LHW) | **Yellow ochre, grey details; black glazed tiles** (LHW, SNL) | A long yellow wooden facade straight on the street, regular windows, dark steep hipped roof | **S** (colours, roof, eave 9.5 m) | Free |
| 20 | **Vardøhus** area w653561700 99 × 99 + `retaining_wall` lines (431, 283, 102 …); 9 small buildings w683424037–45; 70.3721 31.0953 | — | 1734–38, 8-pointed star, about 25 daa (LHW, SNL); "low" walls → est. 3 m | Grass ramparts; timber buildings (colours from photos) | Low grassy star rampart, small buildings, the flagpole | Walls **B** (wall builder, grass); buildings **S** | Free |
| 21 | **Eidsvollsbygningen** w125813296 `civic`; 60.3008 11.1710 | 29 × 25 | 2 storeys on a high cellar, hipped roof, nearly square (Riksantikvaren forskrift); colour nf → photos | (photos) | A square manor with a hipped roof and a centre section | **S** | Free |
| 22 | **Domkirkeodden vernebygg** w83524057 `civic`, `building:material=glass`; 60.7922 11.0386 | 72 × 42, az 65° | 2 600 m², 1 675 panes of glass on steel (WP no, Pilkington); height nf → photos; Lund & Slaatto 1998 | Glass, thin steel, grey ruins inside | A faceted glass tent with a ridge following the old nave, two glass slopes to a concrete base | **B**: faceted roof (about 200 triangles), glass shader code | Architecture, free (Kjell Lund d. 2013 does not matter for § 31) |
| 23 | **The Twist** w947867299 `civic`; 60.2217 10.3638 | 109 × 19, az 172° (includes the landings) | **60 m span, 90° twist**, aluminium panels 40 cm wide (WP no, designboom); heights nf → photos | Silver aluminium ribs | A silver ribbed bar across the river turning from wide-low to tall-narrow | **B**: lofted twisted box (about 24 sections) + rib stripes; **no pad carve** (river) | BIG 2019, free. **Not**: the Kistefos sculpture park works |
| 24 | **Frammuseet** w128980495 + Gjøa bygget w360595435; 59.9033 10.6995 | 58 × 26 (part 50 × 26, `height=26`, `roof:height=26`, copper gable); Gjøa 54 × 20, 19 m all roof | A-frame, 1936 Bjarne Tøien; Gjøa building 2013 "similar in shape and colour" (frammuseum.no) | Copper/dark roof down to the ground, glass gable | Two steep A-frame halls side by side | **S** (roof from the ground, pitch from the tags) | Free |

## 4. Generator design (Phase B)

Same shape as the stave churches (`StaveChurches.cs` / `StaveChurchTable.cs` / `Buildings.StaveChurch.cs`):

- **`LandmarkSpec` table** (`Runtime/World/LandmarkTable.cs`, pure C#): one record per landmark, keyed by **(OsmType, Id)**.
  It holds the frame size (L × W along/across the footprint axis), a list of **parts** in the landmark's own frame and
  colours (RGB + House shader codes), with `Src` on every value group (SNL, WP, OSM-part ids, "ref NN" photo/drawing,
  est.). Point landmarks carry a lat/lon (→ EPSG:25833) and a heading instead of an id.
- **Three tiers:**
  - **S: style override.** The record replaces `HouseStyles.For` results for that id (wall colour, cladding, roof
    shape/cover/colour, eave height, pitch, "roof from ground", Bryggen "wharf gable"). It uses the existing house
    extrusion, costs about 0 extra triangles, and needs a small hook in `Buildings.Build` before the style lookup.
  - **P: parts.** A shared builder `LandmarkMesh` emits primitives: box, gable/hipped/pyramid/skillion/mansard roof,
    n-gon prism (8/12), cone/spire, dome/onion (lathe), A-prism, column row, plus the shader codes (window bands, niche
    grid, rose window disc, glass). Parts can be written by hand or **generated once from the OSM `building:part` ways**
    by a small offline script (`bake/landmark_parts.py`, reading the gpkg) that prints C# records for review. Generated
    records are ODbL-derived data like the bundle and are credited the same way. The landmark is fitted to the game's
    footprint with `Frame`/`Fit` as for the churches; parts outside the footprint ring (spires) are allowed.
  - **B: bespoke builders** (one function each, in `Buildings.Landmark*.cs`): `StackedAFrames` (Ishavskatedralen, also
    usable as P), `SlopedPlanes` (Opera), `SweptInrun` (Holmenkollen), `LoftedHull` (Vikingskipet), `TwistedBar` (The
    Twist), `FacetTent` (Domkirkeodden), `CantileverDeck` (Stegastein), `RingGlobe` (Nordkapp), **`RampartWall`**
    (Akershus, Fredriksten, Vardøhus: a sloped stone face + grass top along polylines copied from OSM `city_wall` /
    `retaining_wall`; no re-bake, §10 Q4).
- **Placement and siting** (site-norwegian-structures): the hook sits beside the stave-church one in `Buildings.Build`
  (after the road/fjord/cliff checks), with a landmark exception to the 90 × 60 m clamp. The carve pad + plinth work as
  for houses, except **no pad** for The Twist (river), Stegastein (cliff) and the Opera (fjord edge: the planes end at
  the water level). Point landmarks are placed by the tile that holds their coordinate (a small list checked per tile,
  ≤ 3 in Norway). Akershus slott keeps its 10 m rock plinth from the OSM base part.
- **LODs:** like the stave churches: LOD0 (all), LOD1 (no columns/turrets/crosses/dome detail), LOD2 (silhouette). The
  screen heights are re-tuned for big buildings: Nidaros and Holmenkollen should show LOD2 from 3–5 km.
- **Budgets (WebGL 2):** LOD0 ≤ 2–3 k triangles each, except **Nidarosdomen ≤ 5 k** and **Akershus (castle ≤ 4 k + walls ≤ 2 k)**
  as the owner allowed; LOD1 ≤ 40 %, LOD2 ≤ 400. **One material** (the shared Rally/House material + new shader codes:
  glass, niche grid, window band, copper patina, marble), no new textures. At most about 6 in view at once (central
  Oslo: Akershus, Rådhus, Slottet, Stortinget, Opera, Holmenkollen far away).
- **Colliders:** the wall ring of the footprint up to 4 m, as for the stave churches (the car meets walls, not spires),
  plus the wall builder's own box chain for ramparts. Stegastein and The Twist get none (out of the car's reach).

## 5. Legal check (åndsverkloven § 31, read on Lovdata 2026-12-14)

§ 31: "Byggverk kan fritt avbildes." **Buildings may be freely depicted, also commercially and also as the main motif.**
For other works permanently in a public place (sculptures, reliefs, mosaics), depiction is allowed **except when the work
is clearly the main motif and the copy is used commercially**. A 3D copy of a sculpture placed in a game falls into that
exception. Trademarks and logos are a separate matter (trademark law), so avoid them.

Conclusions:
- **All 24 chosen objects are buildings or built structures → OK as simplified 3D depictions**, including the modern ones
  (Ishavskatedralen 1965, Rådhuset 1950, Vikingskipet 1992, Domkirkeodden 1998, Stegastein 2006, Opera 2008, Holmenkollen
  2010, The Twist 2019). Medieval and older works have no copyright anyway.
- **Excluded (artworks, not copied):** Nidaros west-front statues; Ishavskatedralen's east mosaic (Sparre); "She Lies" and
  the fly-tower relief at the Opera; Rådhuset's clock, reliefs and sculptures; the Stortinget lions; the King Olav statue
  at Holmenkollen; the Snorre statue at Bryggen; the Nordkapp reliefs and "Mother and child"; Kistefos park works; the
  Karl XII monument at Fredriksten; the Karl Johan statue. No logos, signs or names on buildings (e.g. no "MUNCH" lettering
  if the reserve is used).
- **One to confirm: the Nordkapp globe (1978).** The official site calls it a "monument"; no designer was found. A
  skeleton of meridian and parallel rings is a simple functional shape, but it could be read as a sculpture → §10 Q2.
- Reference photos stay reference-only (never shipped or committed); they carry no licence risk to the game.

## 6. Review sheets (build-asset-review-sheets)

Per landmark: the reference photo (credited: author, licence, Commons link) beside the in-game render from the **same
view** (camera heading and elevation estimated from the photo and recorded in the record), plus an orthographic
elevation beside the drawing where there is one (Nidaros, Stavanger, Eidsvoll), plus the LOD strip. Labelled "procedural,
`LandmarkMesh` + `LandmarkTable` <id>, tier S/P/B". Saved in `~/rally-bake/review/landmarks/<landmark>.jpg` + `index.jpg`
(outside `Assets/`), shared with the owner privately. Pass: the silhouette reads right at 100–500 m (towers, spire,
roof planes). Before using any downloaded reference, **look at a contact sheet first** (lessons 2026-12-14: 7 of 54 stave
references picked from metadata were wrong views), and look at every replacement as well.

## 7. Credits (owner rule: every source credited; README "Credits", Phase B)

- "Landmark shapes and measurements: Store norske leksikon (snl.no), Wikipedia, lokalhistoriewiki.no, Bymuseet i Bergen,
  Riksantikvaren, Forsvarsbygg, Nasjonale turistveger, UiT arkitekturguide, visitnorway, frammuseum.no, ArchDaily /
  designboom (The Twist); building heights and parts from OpenStreetMap `building:part` data © OpenStreetMap contributors,
  ODbL."
- "Landmark reference photographs and drawings (not shipped; used to model the buildings): Wikimedia Commons — Holger Uwe
  Schmitt, Diego Delso, Tomasz Sienicki, Falk2, Jma, Virtual-Pano, Øyvind Holmstad, René Bongard, Ssu, Ralf Roletschek,
  Макс Вальтер, W. Bulach, Andreas Haldorsen, gcardinal, Bair175, Dwxn, Alberto-g-rovi, Palickap, Ad Meskens, Svein-Magne
  Tunli (tunliweb.no), Mathieu Marquer, Jarvin, Joachim Frich (PD), Arj, larsjuh, Zairon, Jensens (PD), Timo Noko,
  Frankemann, Jeanie Mackinder, Rasmus Olsen, Mahlum (PD), Geir Hval, Jan-Tore Egge, Pudelek (Marcin Szala), Superchilum,
  Kjetil Bjørnsrud, Daniela_N, Wolfgang Pehlemann, Fabio Liggeri, Herbert wie, Leonhard Lenz (CC0), Guntars Mednis,
  Tulipasylvestris, Superbass, TomasEE; Riksantikvaren archive drawings (public domain); plus the uploaders of
  'Bryggen, Bergen3.JPG' and 'Fredriksten fortress Norway seen from Halden harbor.jpg' (to be read from the file pages
  on download); licences as listed in tasks/plan_20261214_landmarks.md §11."

## 8. Phases

- [x] **A. Choose, research, plan** (this file). Nothing downloaded, no code touched.
- [ ] **A2. Owner:** answer §10, approve the 57 downloads (≈ 19.7 MB) or a subset.
- [ ] **B1.** Download (one at a time, ≥ 2 s apart, generic User-Agent, `df -h /` first) to `~/rally-bake/raw/landmark-refs/<landmark>/`
  with a `SOURCE.txt` per folder; contact sheet → swap wrong views; colours and missing heights from the photos/DTM.
- [ ] **B2.** `LandmarkTable` + `LandmarkMesh` (tier P) + tier S hook + the (type, id) key; generate parts from OSM
  (`bake/landmark_parts.py`, output reviewed by hand); the owner's three first: Nidaros, Akershus slott, Ishavskatedralen.
- [ ] **B3.** Bespoke builders (tier B): RampartWall, SlopedPlanes, SweptInrun, LoftedHull, TwistedBar, FacetTent,
  CantileverDeck, RingGlobe; point placement.
- [ ] **B4.** EditMode tests (keys incl. relations, budgets measured first then bounded, footprint fit, no pad for the
  river/cliff ones, collider = ring), `-previewLandmarks`, review sheets, owner review.
- [ ] **B5.** In-game checks with `?drive=` share links (Trondheim, Oslo sentrum, Tromsø E8, Bergen Bryggen, Hamar E6, Halden,
  E69 Nordkapp, fv. 460 Lindesnes, fv. 243 Stegastein); noon and dusk; frame time in central Oslo before/after; docs
  (unity/README-world.md, ARCHITECTURE, CHANGES, README credits, Help if landmarks are named), lessons.

## 9. Risks

- OSM part heights differ from published numbers (Nidaros spire 82 vs 87 m; Opera fly tower 35 vs 54 m). Rule: use the
  published number when its datum is clear, else measure the DTM/DOM difference; log both in `Src`.
- Big footprints straddle tiles: the tile holding the centroid owns the landmark (as for houses), so the LOD bounds must
  cover the whole object.
- Central Oslo draw calls: up to 6 landmarks × 1 LODGroup each; the frame-time check is required.
- The wall lines copied into code go stale if OSM changes. That is acceptable (the landmarks rarely move) and is noted in `Src`.

## 10. Questions for the owner

1. **The list**: OK with these 24 and that order? Swap in any reserve (MUNCH, Vemork, Gamle Bybro)?
2. **Nordkapp globe**: model it (a simple ring skeleton, designer unknown) or leave only the hall? (Legal: likely fine as a
   simple monument, but it is the one object that might count as a sculpture.)
3. **OSM building parts**: OK to generate the part records from OSM `building:part` (ODbL, credited) into the code
   table, rather than writing all of them by hand? (A later, larger option: bake `building:part` into the bundle for *all*
   of Norway's 3D-mapped buildings. That would need a re-bake and a data-bundle release.)
4. **Fortress walls**: copy the few `city_wall` lines into the records (no re-bake; recommended), or extend the bake's fence
   filter to `barrier=city_wall` for all of Norway (re-bake + publish)?
5. **Bridges** (Tromsøbrua cantilever, Storseisundet's curved deck, Hardangerbrua's pylons): a separate bridge-styles plan,
   or out of scope?
6. **Downloads**: approve all 57 files (≈ 19.7 MB), or only ranks 1–13 (34 files, 11 648 433 bytes ≈ 11.6 MB)?

## 11. Reference images to download (awaiting approval — **nothing downloaded**)

Target: `~/rally-bake/raw/landmark-refs/<landmark>/` (one folder per landmark; reference-only, never shipped, never
committed). Picks: the Wikidata main image (P18) where it is a full exterior, plus category files chosen from Commons
metadata (title, licence, size, quality assessment). One CC SA 1.0 pick (Oslo rådhus2.jpg) was replaced because that
licence is not on the allowed list. URLs are the 1280 px Commons thumbnails; sizes are from an HTTP HEAD (Content-Length)
on 2026-12-14 (Commons API: 32 requests spaced 4–5 s apart; HEADs 1.5 s apart; no 429). Licences: CC BY / CC BY-SA
(2.0–4.0, incl. 1.0 fi, 2.5, 3.0 no/de), CC0, public domain. Weak spots to check on the contact sheet: Stiftsgården has
only 1 file (its category came back empty); "Fram Museum 01.jpg" may be an interior; "Løvebakken.jpg" may be a close view.

**57 files, 19 731 068 bytes (≈ 19.7 MB).**

| # | Landmark (folder) | Kind | Commons file page | 1280 px file URL | Size (bytes) | Licence | Author / credit |
|---|---|---|---|---|---|---|---|
| 1 | nidarosdomen | photo | [Die Nidaros Kathedrale in Trondheim. 05.jpg](https://commons.wikimedia.org/wiki/File:Die_Nidaros_Kathedrale_in_Trondheim._05.jpg) | https://thumb.wikimedia.org/wikipedia/commons/thumb/7/7a/Die_Nidaros_Kathedrale_in_Trondheim._05.jpg/1280px-Die_Nidaros_Kathedrale_in_Trondheim._05.jpg?utm_source=commons.wikimedia.org&utm_campaign=imageinfo&utm_content=thumbnail | 630,344 | CC BY-SA 4.0 | Holger Uwe Schmitt |
| 2 | nidarosdomen | photo | [Catedral de Nidaros, Trondheim, Noruega, 2019-09-06, DD 103.jpg](https://commons.wikimedia.org/wiki/File:Catedral_de_Nidaros,_Trondheim,_Noruega,_2019-09-06,_DD_103.jpg) | https://thumb.wikimedia.org/wikipedia/commons/thumb/e/e0/Catedral_de_Nidaros%2C_Trondheim%2C_Noruega%2C_2019-09-06%2C_DD_103.jpg/1280px-Catedral_de_Nidaros%2C_Trondheim%2C_Noruega%2C_2019-09-06%2C_DD_103.jpg?utm_source=commons.wikimedia.org&utm_campaign=imageinfo&utm_content=thumbnail | 1,053,823 | CC BY-SA 4.0 | Diego Delso |
| 3 | nidarosdomen | drawing | [Nidaros domkirke - an10071203213014.jpg](https://commons.wikimedia.org/wiki/File:Nidaros_domkirke_-_an10071203213014.jpg) | https://thumb.wikimedia.org/wikipedia/commons/thumb/0/06/Nidaros_domkirke_-_an10071203213014.jpg/1280px-Nidaros_domkirke_-_an10071203213014.jpg?utm_source=commons.wikimedia.org&utm_campaign=imageinfo&utm_content=thumbnail | 261,212 | Public domain | Unknown author (Riksantikvaren archive) |
| 4 | akershus | photo | [OSLO-NO-02 05 ubt.jpeg](https://commons.wikimedia.org/wiki/File:OSLO-NO-02_05_ubt.jpeg) | https://upload.wikimedia.org/wikipedia/commons/8/8a/OSLO-NO-02_05_ubt.jpeg?utm_source=commons.wikimedia.org&utm_campaign=imageinfo&utm_content=original | 196,423 | CC BY 2.5 | Tomasz Sienicki |
| 5 | akershus | photo | [I12 095 Akershus Festning.jpg](https://commons.wikimedia.org/wiki/File:I12_095_Akershus_Festning.jpg) | https://thumb.wikimedia.org/wikipedia/commons/thumb/5/59/I12_095_Akershus_Festning.jpg/1280px-I12_095_Akershus_Festning.jpg?utm_source=commons.wikimedia.org&utm_campaign=imageinfo&utm_content=thumbnail | 343,999 | CC BY-SA 4.0 | Falk2 |
| 6 | akershus | photo | ["Am Ufer des Oslofjords liegt die Festung Akershus" 01.jpg](https://commons.wikimedia.org/wiki/File:%22Am_Ufer_des_Oslofjords_liegt_die_Festung_Akershus%22_01.jpg) | https://thumb.wikimedia.org/wikipedia/commons/thumb/7/78/%22Am_Ufer_des_Oslofjords_liegt_die_Festung_Akershus%22_01.jpg/1280px-%22Am_Ufer_des_Oslofjords_liegt_die_Festung_Akershus%22_01.jpg?utm_source=commons.wikimedia.org&utm_campaign=imageinfo&utm_content=thumbnail | 491,121 | CC BY-SA 4.0 | Holger Uwe Schmitt |
| 7 | ishavskatedralen | photo | [Arctic Cathedral.JPG](https://commons.wikimedia.org/wiki/File:Arctic_Cathedral.JPG) | https://thumb.wikimedia.org/wikipedia/commons/thumb/8/87/Arctic_Cathedral.JPG/1280px-Arctic_Cathedral.JPG?utm_source=commons.wikimedia.org&utm_campaign=imageinfo&utm_content=thumbnail | 222,905 | CC BY-SA 4.0 | Jma |
| 8 | ishavskatedralen | photo | [Catedral del ártico, Tromsø, Noruega, 2019-09-04, DD 33.jpg](https://commons.wikimedia.org/wiki/File:Catedral_del_%C3%A1rtico,_Troms%C3%B8,_Noruega,_2019-09-04,_DD_33.jpg) | https://thumb.wikimedia.org/wikipedia/commons/thumb/a/a1/Catedral_del_%C3%A1rtico%2C_Troms%C3%B8%2C_Noruega%2C_2019-09-04%2C_DD_33.jpg/1280px-Catedral_del_%C3%A1rtico%2C_Troms%C3%B8%2C_Noruega%2C_2019-09-04%2C_DD_33.jpg?utm_source=commons.wikimedia.org&utm_campaign=imageinfo&utm_content=thumbnail | 392,940 | CC BY-SA 4.0 | Diego Delso |
| 9 | ishavskatedralen | photo | [09512 Tromsdalen church and bridge - Tromso, Norway - V-P.jpg](https://commons.wikimedia.org/wiki/File:09512_Tromsdalen_church_and_bridge_-_Tromso,_Norway_-_V-P.jpg) | https://thumb.wikimedia.org/wikipedia/commons/thumb/e/e2/09512_Tromsdalen_church_and_bridge_-_Tromso%2C_Norway_-_V-P.jpg/1280px-09512_Tromsdalen_church_and_bridge_-_Tromso%2C_Norway_-_V-P.jpg?utm_source=commons.wikimedia.org&utm_campaign=imageinfo&utm_content=thumbnail | 250,283 | CC BY-SA 4.0 | Virtual-Pano |
| 10 | operahuset | photo | [Bjørvika Oslo Opera house 10.JPG](https://commons.wikimedia.org/wiki/File:Bj%C3%B8rvika_Oslo_Opera_house_10.JPG) | https://thumb.wikimedia.org/wikipedia/commons/thumb/1/19/Bj%C3%B8rvika_Oslo_Opera_house_10.JPG/1280px-Bj%C3%B8rvika_Oslo_Opera_house_10.JPG?utm_source=commons.wikimedia.org&utm_campaign=imageinfo&utm_content=thumbnail | 298,984 | CC BY-SA 3.0 | Øyvind Holmstad |
| 11 | operahuset | photo | [Opera House Oslo - panoramio.jpg](https://commons.wikimedia.org/wiki/File:Opera_House_Oslo_-_panoramio.jpg) | https://thumb.wikimedia.org/wikipedia/commons/thumb/b/bd/Opera_House_Oslo_-_panoramio.jpg/1280px-Opera_House_Oslo_-_panoramio.jpg?utm_source=commons.wikimedia.org&utm_campaign=imageinfo&utm_content=thumbnail | 236,668 | CC BY-SA 3.0 | René Bongard |
| 12 | operahuset | photo | [Kirsten Flagstads plass med Operaen bak, Oslo.jpg](https://commons.wikimedia.org/wiki/File:Kirsten_Flagstads_plass_med_Operaen_bak,_Oslo.jpg) | https://thumb.wikimedia.org/wikipedia/commons/thumb/e/e9/Kirsten_Flagstads_plass_med_Operaen_bak%2C_Oslo.jpg/1280px-Kirsten_Flagstads_plass_med_Operaen_bak%2C_Oslo.jpg?utm_source=commons.wikimedia.org&utm_campaign=imageinfo&utm_content=thumbnail | 294,820 | CC BY-SA 4.0 | Ssu |
| 13 | holmenkollbakken | photo | [19-08-25-Oslo Holmenkollenbakken-RalfR.jpg](https://commons.wikimedia.org/wiki/File:19-08-25-Oslo_Holmenkollenbakken-RalfR.jpg) | https://thumb.wikimedia.org/wikipedia/commons/thumb/e/ee/19-08-25-Oslo_Holmenkollenbakken-RalfR.jpg/1280px-19-08-25-Oslo_Holmenkollenbakken-RalfR.jpg?utm_source=commons.wikimedia.org&utm_campaign=imageinfo&utm_content=thumbnail | 408,894 | CC BY-SA 1.0 fi | Ralf Roletschek |
| 14 | holmenkollbakken | photo | [3 The Holmenkollen ski jump.JPG](https://commons.wikimedia.org/wiki/File:3_The_Holmenkollen_ski_jump.JPG) | https://thumb.wikimedia.org/wikipedia/commons/thumb/d/d4/3_The_Holmenkollen_ski_jump.JPG/1280px-3_The_Holmenkollen_ski_jump.JPG?utm_source=commons.wikimedia.org&utm_campaign=imageinfo&utm_content=thumbnail | 199,846 | CC BY-SA 3.0 | Макс Вальтер |
| 15 | slottet | photo | [00 7737 Royal Palace, Oslo.jpg](https://commons.wikimedia.org/wiki/File:00_7737_Royal_Palace,_Oslo.jpg) | https://thumb.wikimedia.org/wikipedia/commons/thumb/f/fc/00_7737_Royal_Palace%2C_Oslo.jpg/1280px-00_7737_Royal_Palace%2C_Oslo.jpg?utm_source=commons.wikimedia.org&utm_campaign=imageinfo&utm_content=thumbnail | 310,987 | CC BY-SA 4.0 | W. Bulach |
| 16 | slottet | photo | [Slottet i Oslo 1.jpg](https://commons.wikimedia.org/wiki/File:Slottet_i_Oslo_1.jpg) | https://thumb.wikimedia.org/wikipedia/commons/thumb/b/b4/Slottet_i_Oslo_1.jpg/1280px-Slottet_i_Oslo_1.jpg?utm_source=commons.wikimedia.org&utm_campaign=imageinfo&utm_content=thumbnail | 206,077 | CC BY-SA 4.0 | Andreas Haldorsen |
| 17 | stortinget | photo | [Stortinget, Oslo, Norway (cropped).jpg](https://commons.wikimedia.org/wiki/File:Stortinget,_Oslo,_Norway_(cropped).jpg) | https://thumb.wikimedia.org/wikipedia/commons/thumb/d/d0/Stortinget%2C_Oslo%2C_Norway_%28cropped%29.jpg/1280px-Stortinget%2C_Oslo%2C_Norway_%28cropped%29.jpg?utm_source=commons.wikimedia.org&utm_campaign=imageinfo&utm_content=thumbnail | 278,288 | CC BY 2.0 | gcardinal from Norway |
| 18 | stortinget | photo | [Løvebakken.jpg](https://commons.wikimedia.org/wiki/File:L%C3%B8vebakken.jpg) | https://thumb.wikimedia.org/wikipedia/commons/thumb/6/6f/L%C3%B8vebakken.jpg/1280px-L%C3%B8vebakken.jpg?utm_source=commons.wikimedia.org&utm_campaign=imageinfo&utm_content=thumbnail | 247,022 | CC0 | Bair175 |
| 19 | radhuset | photo | [20240810 190337 Oslo City Hall 01.jpg](https://commons.wikimedia.org/wiki/File:20240810_190337_Oslo_City_Hall_01.jpg) | https://thumb.wikimedia.org/wikipedia/commons/thumb/d/da/20240810_190337_Oslo_City_Hall_01.jpg/1280px-20240810_190337_Oslo_City_Hall_01.jpg?utm_source=commons.wikimedia.org&utm_campaign=imageinfo&utm_content=thumbnail | 335,824 | CC BY-SA 4.0 | Dwxn |
| 20 | radhuset | photo | [00 7681 Oslo City Hall.jpg](https://commons.wikimedia.org/wiki/File:00_7681_Oslo_City_Hall.jpg) | https://thumb.wikimedia.org/wikipedia/commons/thumb/1/1f/00_7681_Oslo_City_Hall.jpg/1280px-00_7681_Oslo_City_Hall.jpg?utm_source=commons.wikimedia.org&utm_campaign=imageinfo&utm_content=thumbnail | 458,234 | CC BY-SA 4.0 | W. Bulach |
| 21 | bryggen | photo | [Bryggen, Bergen3.JPG](https://commons.wikimedia.org/wiki/File:Bryggen,_Bergen3.JPG) | https://thumb.wikimedia.org/wikipedia/commons/thumb/e/e4/Bryggen%2C_Bergen3.JPG/1280px-Bryggen%2C_Bergen3.JPG?utm_source=commons.wikimedia.org&utm_campaign=imageinfo&utm_content=thumbnail | 304,463 | CC BY-SA 2.5 | (see file page) |
| 22 | bryggen | photo | [Barrio de Bryggen 01.jpg](https://commons.wikimedia.org/wiki/File:Barrio_de_Bryggen_01.jpg) | https://thumb.wikimedia.org/wikipedia/commons/thumb/9/96/Barrio_de_Bryggen_01.jpg/1280px-Barrio_de_Bryggen_01.jpg?utm_source=commons.wikimedia.org&utm_campaign=imageinfo&utm_content=thumbnail | 440,836 | CC BY 4.0 | Alberto-g-rovi |
| 23 | bryggen | photo | [Bergen, Bryggen (01).jpg](https://commons.wikimedia.org/wiki/File:Bergen,_Bryggen_(01).jpg) | https://thumb.wikimedia.org/wikipedia/commons/thumb/1/19/Bergen%2C_Bryggen_%2801%29.jpg/1280px-Bergen%2C_Bryggen_%2801%29.jpg?utm_source=commons.wikimedia.org&utm_campaign=imageinfo&utm_content=thumbnail | 274,407 | CC BY-SA 4.0 | Palickap |
| 24 | bergenhus | photo | [Håkonshallen, Bergen, Noruega, 2019-09-08, DD 05.jpg](https://commons.wikimedia.org/wiki/File:H%C3%A5konshallen,_Bergen,_Noruega,_2019-09-08,_DD_05.jpg) | https://thumb.wikimedia.org/wikipedia/commons/thumb/4/4b/H%C3%A5konshallen%2C_Bergen%2C_Noruega%2C_2019-09-08%2C_DD_05.jpg/1280px-H%C3%A5konshallen%2C_Bergen%2C_Noruega%2C_2019-09-08%2C_DD_05.jpg?utm_source=commons.wikimedia.org&utm_campaign=imageinfo&utm_content=thumbnail | 460,825 | CC BY-SA 4.0 | Diego Delso |
| 25 | bergenhus | photo | [Bergen Rosenkrantztarnet 02.jpg](https://commons.wikimedia.org/wiki/File:Bergen_Rosenkrantztarnet_02.jpg) | https://thumb.wikimedia.org/wikipedia/commons/thumb/0/05/Bergen_Rosenkrantztarnet_02.jpg/1280px-Bergen_Rosenkrantztarnet_02.jpg?utm_source=commons.wikimedia.org&utm_campaign=imageinfo&utm_content=thumbnail | 186,603 | CC BY-SA 4.0 | Ad Meskens |
| 26 | bergenhus | photo | [Haakons Hall Rosenkrantztårnet tunliweb.jpg](https://commons.wikimedia.org/wiki/File:Haakons_Hall_Rosenkrantzt%C3%A5rnet_tunliweb.jpg) | https://thumb.wikimedia.org/wikipedia/commons/thumb/f/f3/Haakons_Hall_Rosenkrantzt%C3%A5rnet_tunliweb.jpg/1280px-Haakons_Hall_Rosenkrantzt%C3%A5rnet_tunliweb.jpg?utm_source=commons.wikimedia.org&utm_campaign=imageinfo&utm_content=thumbnail | 260,149 | CC BY-SA 4.0 | Svein-Magne Tunli - tunliweb.no |
| 27 | stavanger-domkirke | photo | [Stavanger domkirke IMG 5880.jpg](https://commons.wikimedia.org/wiki/File:Stavanger_domkirke_IMG_5880.jpg) | https://thumb.wikimedia.org/wikipedia/commons/thumb/2/25/Stavanger_domkirke_IMG_5880.jpg/1280px-Stavanger_domkirke_IMG_5880.jpg?utm_source=commons.wikimedia.org&utm_campaign=imageinfo&utm_content=thumbnail | 335,604 | CC BY-SA 2.0 | Mathieu Marquer from Paris, FRANCE |
| 28 | stavanger-domkirke | photo | [Domkirken Stavanger.jpg](https://commons.wikimedia.org/wiki/File:Domkirken_Stavanger.jpg) | https://thumb.wikimedia.org/wikipedia/commons/thumb/d/d5/Domkirken_Stavanger.jpg/1280px-Domkirken_Stavanger.jpg?utm_source=commons.wikimedia.org&utm_campaign=imageinfo&utm_content=thumbnail | 305,709 | CC BY-SA 3.0 no | Jarvin |
| 29 | stavanger-domkirke | drawing | [Norge fremstillet i Tegninger - no-nb digibok 2008112511001-141 cropped.jpg](https://commons.wikimedia.org/wiki/File:Norge_fremstillet_i_Tegninger_-_no-nb_digibok_2008112511001-141_cropped.jpg) | https://thumb.wikimedia.org/wikipedia/commons/thumb/9/96/Norge_fremstillet_i_Tegninger_-_no-nb_digibok_2008112511001-141_cropped.jpg/1280px-Norge_fremstillet_i_Tegninger_-_no-nb_digibok_2008112511001-141_cropped.jpg?utm_source=commons.wikimedia.org&utm_campaign=imageinfo&utm_content=thumbnail | 352,825 | Public domain | Joachim Frich |
| 30 | kristiansten | photo | [Kristiansten festning Trondheim 2005-08-14.jpg](https://commons.wikimedia.org/wiki/File:Kristiansten_festning_Trondheim_2005-08-14.jpg) | https://thumb.wikimedia.org/wikipedia/commons/thumb/8/8d/Kristiansten_festning_Trondheim_2005-08-14.jpg/1280px-Kristiansten_festning_Trondheim_2005-08-14.jpg?utm_source=commons.wikimedia.org&utm_campaign=imageinfo&utm_content=thumbnail | 292,741 | CC BY-SA 3.0 | User:Arj |
| 31 | kristiansten | photo | [Donjonen (6890112512).jpg](https://commons.wikimedia.org/wiki/File:Donjonen_(6890112512).jpg) | https://thumb.wikimedia.org/wikipedia/commons/thumb/0/04/Donjonen_%286890112512%29.jpg/1280px-Donjonen_%286890112512%29.jpg?utm_source=commons.wikimedia.org&utm_campaign=imageinfo&utm_content=thumbnail | 142,325 | CC BY 2.0 | larsjuh |
| 32 | fredriksten | photo | [Fredriksten fortress Norway seen from Halden harbor.jpg](https://commons.wikimedia.org/wiki/File:Fredriksten_fortress_Norway_seen_from_Halden_harbor.jpg) | https://upload.wikimedia.org/wikipedia/commons/0/03/Fredriksten_fortress_Norway_seen_from_Halden_harbor.jpg?utm_source=commons.wikimedia.org&utm_campaign=imageinfo&utm_content=original | 354,817 | CC BY-SA 3.0 | (see file page) |
| 33 | fredriksten | photo | [Festung Frederiksten 02.JPG](https://commons.wikimedia.org/wiki/File:Festung_Frederiksten_02.JPG) | https://thumb.wikimedia.org/wikipedia/commons/thumb/7/76/Festung_Frederiksten_02.JPG/1280px-Festung_Frederiksten_02.JPG?utm_source=commons.wikimedia.org&utm_campaign=imageinfo&utm_content=thumbnail | 497,704 | CC BY-SA 3.0 | Zairon |
| 34 | stiftsgarden | photo | [Stiftsgaarden Trondheim.jpg](https://commons.wikimedia.org/wiki/File:Stiftsgaarden_Trondheim.jpg) | https://upload.wikimedia.org/wikipedia/commons/a/a7/Stiftsgaarden_Trondheim.jpg?utm_source=commons.wikimedia.org&utm_campaign=imageinfo&utm_content=original | 709,425 | Public domain | User:Jensens |
| 35 | vardohus | photo | [Vardøhus fortress in Vardø seen from air.jpg](https://commons.wikimedia.org/wiki/File:Vard%C3%B8hus_fortress_in_Vard%C3%B8_seen_from_air.jpg) | https://thumb.wikimedia.org/wikipedia/commons/thumb/c/cb/Vard%C3%B8hus_fortress_in_Vard%C3%B8_seen_from_air.jpg/1280px-Vard%C3%B8hus_fortress_in_Vard%C3%B8_seen_from_air.jpg?utm_source=commons.wikimedia.org&utm_campaign=imageinfo&utm_content=thumbnail | 296,443 | CC BY-SA 2.0 | Timo Noko |
| 36 | vardohus | photo | [Kite Aerial Pictures from Vardö, Norway. Vardøhus Festning Fortress (built 1737) 2013-08-17 by Timo Noko.jpg](https://commons.wikimedia.org/wiki/File:Kite_Aerial_Pictures_from_Vard%C3%B6,_Norway._Vard%C3%B8hus_Festning_Fortress_(built_1737)_2013-08-17_by_Timo_Noko.jpg) | https://thumb.wikimedia.org/wikipedia/commons/thumb/e/ef/Kite_Aerial_Pictures_from_Vard%C3%B6%2C_Norway._Vard%C3%B8hus_Festning_Fortress_%28built_1737%29_2013-08-17_by_Timo_Noko.jpg/1280px-Kite_Aerial_Pictures_from_Vard%C3%B6%2C_Norway._Vard%C3%B8hus_Festning_Fortress_%28built_1737%29_2013-08-17_by_Timo_Noko.jpg?utm_source=commons.wikimedia.org&utm_campaign=imageinfo&utm_content=thumbnail | 323,369 | CC BY-SA 2.0 | Timo Noko |
| 37 | vardohus | photo | [Commander's residence at Vardøhus fortress.jpg](https://commons.wikimedia.org/wiki/File:Commander%27s_residence_at_Vard%C3%B8hus_fortress.jpg) | https://thumb.wikimedia.org/wikipedia/commons/thumb/3/39/Commander%27s_residence_at_Vard%C3%B8hus_fortress.jpg/1280px-Commander%27s_residence_at_Vard%C3%B8hus_fortress.jpg?utm_source=commons.wikimedia.org&utm_campaign=imageinfo&utm_content=thumbnail | 355,898 | CC BY-SA 4.0 | Frankemann |
| 38 | vikingskipet | photo | [Vikingskipet profile.jpg](https://commons.wikimedia.org/wiki/File:Vikingskipet_profile.jpg) | https://thumb.wikimedia.org/wikipedia/commons/thumb/3/3c/Vikingskipet_profile.jpg/1280px-Vikingskipet_profile.jpg?utm_source=commons.wikimedia.org&utm_campaign=imageinfo&utm_content=thumbnail | 116,397 | CC BY 2.0 | Jeanie Mackinder from Canberra, Australia |
| 39 | vikingskipet | photo | [Vikingskipet exterior.jpg](https://commons.wikimedia.org/wiki/File:Vikingskipet_exterior.jpg) | https://thumb.wikimedia.org/wikipedia/commons/thumb/1/12/Vikingskipet_exterior.jpg/1280px-Vikingskipet_exterior.jpg?utm_source=commons.wikimedia.org&utm_campaign=imageinfo&utm_content=thumbnail | 177,678 | CC BY-SA 2.0 | Rasmus Olsen from Norway |
| 40 | roros-kirke | photo | [Roeros church.jpg](https://commons.wikimedia.org/wiki/File:Roeros_church.jpg) | https://upload.wikimedia.org/wikipedia/commons/4/4c/Roeros_church.jpg?utm_source=commons.wikimedia.org&utm_campaign=imageinfo&utm_content=original | 402,337 | Public domain | User:Mahlum |
| 41 | roros-kirke | photo | [Bergstaden Røros Røros kirke Bergstadens Ziir Hyttklokka Trøndelag Norway (2022.08.04).jpg](https://commons.wikimedia.org/wiki/File:Bergstaden_R%C3%B8ros_R%C3%B8ros_kirke_Bergstadens_Ziir_Hyttklokka_Tr%C3%B8ndelag_Norway_(2022.08.04).jpg) | https://thumb.wikimedia.org/wikipedia/commons/thumb/c/c7/Bergstaden_R%C3%B8ros_R%C3%B8ros_kirke_Bergstadens_Ziir_Hyttklokka_Tr%C3%B8ndelag_Norway_%282022.08.04%29.jpg/1280px-Bergstaden_R%C3%B8ros_R%C3%B8ros_kirke_Bergstadens_Ziir_Hyttklokka_Tr%C3%B8ndelag_Norway_%282022.08.04%29.jpg?utm_source=commons.wikimedia.org&utm_campaign=imageinfo&utm_content=thumbnail | 421,561 | CC BY-SA 4.0 | Geir Hval (www.MacWhale.eu) |
| 42 | the-twist | photo | [The Twist II.jpg](https://commons.wikimedia.org/wiki/File:The_Twist_II.jpg) | https://thumb.wikimedia.org/wikipedia/commons/thumb/1/1f/The_Twist_II.jpg/1280px-The_Twist_II.jpg?utm_source=commons.wikimedia.org&utm_campaign=imageinfo&utm_content=thumbnail | 377,912 | CC BY-SA 4.0 | Jan-Tore Egge |
| 43 | the-twist | photo | [The Twist I.jpg](https://commons.wikimedia.org/wiki/File:The_Twist_I.jpg) | https://thumb.wikimedia.org/wikipedia/commons/thumb/1/1b/The_Twist_I.jpg/1280px-The_Twist_I.jpg?utm_source=commons.wikimedia.org&utm_campaign=imageinfo&utm_content=thumbnail | 256,412 | CC BY-SA 4.0 | Jan-Tore Egge |
| 44 | frammuseet | photo | [Fram Museum in Oslo.JPG](https://commons.wikimedia.org/wiki/File:Fram_Museum_in_Oslo.JPG) | https://thumb.wikimedia.org/wikipedia/commons/thumb/2/29/Fram_Museum_in_Oslo.JPG/1280px-Fram_Museum_in_Oslo.JPG?utm_source=commons.wikimedia.org&utm_campaign=imageinfo&utm_content=thumbnail | 289,082 | CC BY-SA 4.0 | Pudelek (Marcin Szala) |
| 45 | frammuseet | photo | [Fram Museum 01.jpg](https://commons.wikimedia.org/wiki/File:Fram_Museum_01.jpg) | https://thumb.wikimedia.org/wikipedia/commons/thumb/a/a3/Fram_Museum_01.jpg/1280px-Fram_Museum_01.jpg?utm_source=commons.wikimedia.org&utm_campaign=imageinfo&utm_content=thumbnail | 624,165 | CC BY-SA 4.0 | Superchilum |
| 46 | eidsvollsbygningen | photo | [Eidsvollsbygninen.jpg](https://commons.wikimedia.org/wiki/File:Eidsvollsbygninen.jpg) | https://thumb.wikimedia.org/wikipedia/commons/thumb/f/ff/Eidsvollsbygninen.jpg/1280px-Eidsvollsbygninen.jpg?utm_source=commons.wikimedia.org&utm_campaign=imageinfo&utm_content=thumbnail | 244,237 | CC BY 2.5 | Kjetil Bjørnsrud |
| 47 | eidsvollsbygningen | photo | [Eidsvollsbygningen 2014.jpg](https://commons.wikimedia.org/wiki/File:Eidsvollsbygningen_2014.jpg) | https://thumb.wikimedia.org/wikipedia/commons/thumb/0/0a/Eidsvollsbygningen_2014.jpg/1280px-Eidsvollsbygningen_2014.jpg?utm_source=commons.wikimedia.org&utm_campaign=imageinfo&utm_content=thumbnail | 221,462 | CC BY-SA 2.0 | Daniela_N from Skopje, Macedonia |
| 48 | eidsvollsbygningen | drawing | [EIDSVOLLSBYGNINGEN - an10071111242003.jpg](https://commons.wikimedia.org/wiki/File:EIDSVOLLSBYGNINGEN_-_an10071111242003.jpg) | https://thumb.wikimedia.org/wikipedia/commons/thumb/d/df/EIDSVOLLSBYGNINGEN_-_an10071111242003.jpg/1280px-EIDSVOLLSBYGNINGEN_-_an10071111242003.jpg?utm_source=commons.wikimedia.org&utm_campaign=imageinfo&utm_content=thumbnail | 335,225 | Public domain | Unknown author (Riksantikvaren archive) |
| 49 | lindesnes-fyr | photo | [4 Lindesnes Fyr von Westen Lichthöhe 50 m ü NHN Leuchtturm aus Gusseisen 1915 Linse 1854 Rw 19 sm Foto Wolfgang Pehlemann IMG 9543.jpg](https://commons.wikimedia.org/wiki/File:4_Lindesnes_Fyr_von_Westen_Lichth%C3%B6he_50_m_%C3%BC_NHN_Leuchtturm_aus_Gusseisen_1915_Linse_1854_Rw_19_sm_Foto_Wolfgang_Pehlemann_IMG_9543.jpg) | https://thumb.wikimedia.org/wikipedia/commons/thumb/8/8b/4_Lindesnes_Fyr_von_Westen_Lichth%C3%B6he_50_m_%C3%BC_NHN_Leuchtturm_aus_Gusseisen_1915_Linse_1854_Rw_19_sm_Foto_Wolfgang_Pehlemann_IMG_9543.jpg/1280px-4_Lindesnes_Fyr_von_Westen_Lichth%C3%B6he_50_m_%C3%BC_NHN_Leuchtturm_aus_Gusseisen_1915_Linse_1854_Rw_19_sm_Foto_Wolfgang_Pehlemann_IMG_9543.jpg?utm_source=commons.wikimedia.org&utm_campaign=imageinfo&utm_content=thumbnail | 269,323 | CC BY-SA 3.0 de | Wolfgang Pehlemann |
| 50 | lindesnes-fyr | photo | [Lindesnes 20151012 153540.jpg](https://commons.wikimedia.org/wiki/File:Lindesnes_20151012_153540.jpg) | https://thumb.wikimedia.org/wikipedia/commons/thumb/5/57/Lindesnes_20151012_153540.jpg/1280px-Lindesnes_20151012_153540.jpg?utm_source=commons.wikimedia.org&utm_campaign=imageinfo&utm_content=thumbnail | 253,991 | CC BY 2.0 | Fabio Liggeri from Italia |
| 51 | nordkapp | photo | [0 Nordkapphallen Norway.jpg](https://commons.wikimedia.org/wiki/File:0_Nordkapphallen_Norway.jpg) | https://thumb.wikimedia.org/wikipedia/commons/thumb/b/b8/0_Nordkapphallen_Norway.jpg/1280px-0_Nordkapphallen_Norway.jpg?utm_source=commons.wikimedia.org&utm_campaign=imageinfo&utm_content=thumbnail | 435,930 | CC BY-SA 4.0 | Herbert wie |
| 52 | nordkapp | photo | [Nordkapphallen Nordkapp 2022-09-11 01.jpg](https://commons.wikimedia.org/wiki/File:Nordkapphallen_Nordkapp_2022-09-11_01.jpg) | https://thumb.wikimedia.org/wikipedia/commons/thumb/a/aa/Nordkapphallen_Nordkapp_2022-09-11_01.jpg/1280px-Nordkapphallen_Nordkapp_2022-09-11_01.jpg?utm_source=commons.wikimedia.org&utm_campaign=imageinfo&utm_content=thumbnail | 357,737 | CC0 | Leonhard Lenz |
| 53 | nordkapp | photo | [Cabo Norte, Noruega, 2019-09-03, DD 17.jpg](https://commons.wikimedia.org/wiki/File:Cabo_Norte,_Noruega,_2019-09-03,_DD_17.jpg) | https://thumb.wikimedia.org/wikipedia/commons/thumb/e/ee/Cabo_Norte%2C_Noruega%2C_2019-09-03%2C_DD_17.jpg/1280px-Cabo_Norte%2C_Noruega%2C_2019-09-03%2C_DD_17.jpg?utm_source=commons.wikimedia.org&utm_campaign=imageinfo&utm_content=thumbnail | 291,337 | CC BY-SA 4.0 | Diego Delso |
| 54 | domkirkeodden | photo | [Vernebygget Domkirkeodden Hamar 2022a.jpg](https://commons.wikimedia.org/wiki/File:Vernebygget_Domkirkeodden_Hamar_2022a.jpg) | https://thumb.wikimedia.org/wikipedia/commons/thumb/f/fa/Vernebygget_Domkirkeodden_Hamar_2022a.jpg/1280px-Vernebygget_Domkirkeodden_Hamar_2022a.jpg?utm_source=commons.wikimedia.org&utm_campaign=imageinfo&utm_content=thumbnail | 595,935 | CC BY-SA 4.0 | Tulipasylvestris |
| 55 | domkirkeodden | photo | [Hamardomen - panoramio.jpg](https://commons.wikimedia.org/wiki/File:Hamardomen_-_panoramio.jpg) | https://thumb.wikimedia.org/wikipedia/commons/thumb/8/8c/Hamardomen_-_panoramio.jpg/1280px-Hamardomen_-_panoramio.jpg?utm_source=commons.wikimedia.org&utm_campaign=imageinfo&utm_content=thumbnail | 442,360 | CC BY-SA 3.0 | Guntars Mednis |
| 56 | stegastein | photo | [2023-07-05-Stegastein-6849.jpg](https://commons.wikimedia.org/wiki/File:2023-07-05-Stegastein-6849.jpg) | https://thumb.wikimedia.org/wikipedia/commons/thumb/f/f5/2023-07-05-Stegastein-6849.jpg/1280px-2023-07-05-Stegastein-6849.jpg?utm_source=commons.wikimedia.org&utm_campaign=imageinfo&utm_content=thumbnail | 342,017 | CC BY-SA 4.0 | Superbass |
| 57 | stegastein | photo | [Stegastein viewpoint - panoramio.jpg](https://commons.wikimedia.org/wiki/File:Stegastein_viewpoint_-_panoramio.jpg) | https://thumb.wikimedia.org/wikipedia/commons/thumb/6/64/Stegastein_viewpoint_-_panoramio.jpg/1280px-Stegastein_viewpoint_-_panoramio.jpg?utm_source=commons.wikimedia.org&utm_campaign=imageinfo&utm_content=thumbnail | 263,133 | CC BY 3.0 | TomasEE |

Download rules for Phase B (after approval): one sequential pass with a generic User-Agent, ≥ 2 s between files, each file
into its landmark folder with a `SOURCE.txt` (file page URL, author, licence, date fetched); check `df -h /` first; then a
contact sheet, and swap wrong views from the same category (record the swaps here, as in the stave-church plan §10).

## 12. Phase B — built 2026-12-14 (owner approved the list, all 57 downloads, OSM parts and walls in the code, the Nordkapp ring globe)

**Downloads.** 57 files one at a time (2.5 s apart, generic User-Agent) to `~/rally-bake/raw/landmark-refs/<landmark>/` with a
`SOURCE.txt` each; sizes matched the HEAD values. Contact sheet checked; **swaps** (same category; old file in `<landmark>/_replaced/`):
1. #18 `Løvebakken.jpg` (a close-up of a lion sculpture) → `Storting day.jpg` (Shyamal L., CC BY-SA 4.0, 364 317 B).
2. #29 `Norge fremstillet i Tegninger … -141 cropped.jpg` (a distant town view) → `Stavanger Dom St. Svithun Chor 1.JPG` (Zairon, CC BY-SA 3.0, 441 936 B).
3. #57 `Stegastein viewpoint - panoramio.jpg` (deck seen from on top) → `Stegastein viewpoint (17413960063).jpg` (Markus Trienke, CC BY-SA 2.0, 614 816 B).
4. #45 `Fram Museum 01.jpg` (an interior) moved aside without replacement: the 12 candidates checked had no exterior.
Weak but kept: #03 (a drawing of one Nidaros tower), #48 (an Eidsvoll landscape print), #54–55 (Domkirkeodden from inside).
Swap candidates were looked at as 330 px previews (12 files, ~0.3 MB) before choosing. Kept set ≈ 21.2 MB on disk.

**Built** (`Runtime/World/Landmarks.cs`, `LandmarkTable.cs`, `LandmarkTable.Osm.g.cs` (generated once from the gpkg, 155 parts, 43 wall
lines), `Buildings.Landmark.cs`; hooks in `Buildings.cs`; `Resources/House/House.shader` landmark materials (+262144 × 1 glass,
2 ribbed metal, 3 niche grid); `Editor/PreviewLandmarks.cs`; `Tests/EditMode/World/LandmarkTests.cs`): see unity/README-world.md
"Famous landmarks". 24 records (18 keyed by OSM way/relation, 6 point/wall records) + 4 restyled houses (Bryggen's 17 front buildings,
Stiftsgården, Eidsvollsbygningen, Kristiansten's donjon).

**Triangles (LOD0/1/2, measured by the preview):** Nidarosdomen 956/653/482, Akershus castle 415/347/305, walls 869/869/554,
Ishavskatedralen 164, Opera 189, Holmenkollbakken 292/252/236, Slottet 118, Rådhuset 98, Stortinget 202, Nordkapphallen 257,
globe 1 536/960/352, Lindesnes 102, Stavanger 110, Håkonshallen 58, Rosenkrantztårnet 135, Stegastein 90, Fredriksten walls 404,
Vikingskipet 482, Røros 166, Vardøhus walls 630, Domkirkeodden 89, The Twist 130, Fram 42, Gjøa 14 — all far under the budget.
Tops: Nidaros 87 m, Ishav 35, Rådhus 66, Holmenkollen 62, Lindesnes 16.7, Vikingskipet 36.

**Tests:** `LandmarkTests` 8/8 passed (in the private clone of HEAD + these files; Unity 6000.6.9f1). Full EditMode suite not run
(the shared tree did not compile for another agent's Roads change in progress).

**Caching (owner 2026-12-14):** nothing about the landmarks is fetched at run time: the shapes, heights, walls and points ship in
the code; the footprints that trigger them are the ordinary OSM buildings already in the bundle / GeoCache path. No new request
exists to repeat on a second visit (grep of the four files: no web request, no Overpass, no cache access).

**Review sheets:** `~/rally-bake/review/landmarks/<slug>.jpg` + `index.jpg` (reference photos beside the render from the estimated
same direction, the view from above, LOD1/2, triangle counts and credits).

**Open:** no live-game shots yet (`-previewLive` at Trondheim, Oslo, Tromsø); stone too light on Nidaros (OSM colour); Slottet's
columns and roof slope not modelled; Holmenkollen's in-run and Stegastein's heading need real terrain; Nordkapphallen's round part and
sphere position estimated; Akershus 10 m base rule and the Opera fly-tower height (35 vs 54 m) to check against the DTM; Bryggen's
gables only as good as the house generator's gables.

## 13. Review 2026-12-15 — known issues fixed, in-game check from the road

**Fixed (LandmarkTable.cs, Buildings.Landmark.cs, Landmarks.cs):** Nidarosdomen walls and stone roofs in soapstone `0x80867c`
(refs 01–02; OSM's `0xc3c0b9` was too light). Slottet: six columns (r 0.65 m, 8 → 19 m) under the portico's pediment (it floated over
an empty 11 m gap), wings flat → hipped 2.5 m, the main wing's 8-corner outline → one 100.6 × 25.4 m block (the generic inset roof
folded in on the concave outline). Opera: every roof `0xf2f0ea` (the glass-walled slope to the fjord had a dark-grey roof), fly tower
35 → 36 m (≈ 1.8 × the 20 m stage roof in ref 12; the 54 m figure taken to include the stage basement — unverified, no DSM checked).

**In-game check** (`PreviewShots -previewLive -previewQuery "?drive=…&t=2026-06-20T13:00" -previewPoses`, 16 runs in one lock job,
each `timeout -k 60 480`, all finished): per landmark a camera on the nearest suitable OSM road (not tunnel/bridge; distance ≈ 2.2 ×
size, 70–300 m, near the reference bearing; `scratchpad/lm2/poses.py`) at 1.3 m (driver) and 3.2 m (chase), plus a 3/4 view from
above. Sheets: `~/rally-bake/review/landmarks-20261215/live/<slug>.jpg` + `index.jpg`; flat-ground sheets after the fixes:
`~/rally-bake/review/landmarks-20261215/flat/`.
Found and fixed: **Holmenkollbakken** — each stacked part stood on its own ground, but the ground under the stack falls 33 m
(DTM 1, 370 → 337 m), so the tower hung as a near-level staircase over the hill; now `LandmarkSpec.OneBase` (all parts and the in-run
from the ground at the anchor, 366 m → top ≈ 426 m; the real top is about 417 m asl, from memory, not checked). **Nordkapphallen** —
the sphere started at the cone's apex and hovered over it from the road; its drum now starts at 10.5 m where the cone is 5.5 m wide.
Seen and left: no landmark floating or sunk otherwise, no duplicate house drawn inside any of them, none on a road. From the road many
are hidden by houses or hills (Røros, Nordkapp, Vardøhus, Fredriksten, Domkirkeodden) — true to the place. The Twist stands over
gravel without a visible river (water data, not the landmark); Fredriksten's view from above was blocked by the hill.
Re-check after the fix (`~/rally-bake/review/landmarks-20261215/live-recheck/`): Nordkapphallen's sphere now sits on its cone.
Holmenkollen's stack now climbs to ≈ 426 m instead of ending ≈ 397 m, but it still reads as stepped 4 m slabs over the slope:
that is the OSM model (14 stacked parts) — the real in-run is a cantilever and does stand in the air; a closed in-run body
(a continuous underside down to the tower foot) is left open for the owner to decide.
**Tests:** LandmarkTests + `KnownFixesStay`; full EditMode suite 1249/1249 (before) and again after the Holmenkollen/Nordkapp change (see below).

## 14. Added 2026-12-15 — Munkholmen and the Olav Tryggvason column (owner request)

- **Munkholmen** (`munkholmen`, OSM w88196557 + `munkholmen-festning`, point record with the city_wall outline w88196568): the
  OSM building:part ways Ringmuren (crescent ring wall) and Kanontårnet (round tower, r ≈ 10.3 m, roof:shape pyramidal) copied into
  `LandmarkTable.Osm.g.cs` (appended, same gpkg). No heights are mapped or published (no.wiki/en.wiki checked): ring wall 7 m
  (flat, roofed, sod-green), tower 14 m + 3 m pyramid = 17 m, grey stone — all **est.**; rampart 4 m est. The outline lies
  wholly on the islet w15954621 (checked in the gpkg); no OSM house inside the kastell (nothing to hide); WWII bunkers on the
  island stay houses (two touch the rampart line, left as is). No road on the island (footways only).
- **Olav Tryggvason column** (`olav-tryggvason`, point at OSM n78348 → 270337.90, 7041816.00): new `LandmarkShape.Column`,
  18 m in all (OSM height=18; no.wiki "18 meter"; en.wiki's "18 m statue on an obelisk" read as the whole monument): two
  octagonal steps, square pedestal to 4.5 m, round shaft to 14 m, capital, then a plain bronze-green figure-sized stand-in to
  18 m — the statue (Wilhelm Rasmussen, d. 1965) is an artwork and is **not copied** (§5). Proportions est. Collider: the point
  record's 3 m octagon; nearest street (pedestrian Munkegata/Kongens gate) 11 m away, so nothing on a road.
- Triangles LOD0/1/2: Munkholmen 268/268/268, walls 58/58/34, column 218/132/88.
- **No reference photos** were downloaded (would need approval); sheets show the live game only:
  `~/rally-bake/review/landmarks-20261215/live/munkholmen.jpg`, `olav-tryggvason.jpg` (island pier view, Brattøra quay 1.5 km,
  Torvet 45 m, 3/4 views). Seen: the column stands in Torvet's paved circle, on the ground; Munkholmen sits on the island top,
  inside its walls, not floating or in the water; from Brattøra it is a small shape on the islet, true to the distance.
- Open for the owner: approve 2–3 reference photos (Munkholmen from the fjord, the column) to check the estimated heights/colours.

**Tests (2026-12-15, §14):** full EditMode suite 1253/1253 in the clone (LandmarkTests + `TheTrondheimLandmarksStandOnTheirSites`; the Nidaros tile test now counts the Olav column that shares its tile).
