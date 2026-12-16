# Tunnels, galleries and over/under crossings — audit (2026-12-14)

_Updated 2026-12-14. Sections: 1 method · 2 summary · 3 worst 40 · 4 causes · 5 fixes · 6 tests · 7 questions · 8 solids on roads (pylons, bridge legs, posts) · 9 near-duplicates. Audit only: no runtime code changed, nothing committed. Fix phase to start after the road-bumps work lands._

Owner (2026-12-14): "in general make sure tunnels and roads work correctly, no tunnel walls out in the open, things should be
natural". Earlier the same day: the tunnel at 58.88529, 9.22207 "is laid too high and blocks crossing road" (Nygård, E18
Gjerstad; the road-bumps agent is fixing that spot — `Tunnels.UnderpassRoof` in its uncommitted work — listed here as case #1).

## 1. Method

Three measurements (§8 solids on roads and §9 near-duplicates were added at the coordinator's request with the same method), HEAD 73c222e (the bumps agent's uncommitted `Tunnels.cs` / `RoadNetwork.cs` changes are **not**
in any number below).

1. **Norway-wide data survey** (`py/extract.py`, `py/survey.py`, `py/analyse2.py`, `py/cause.py`, `py/rr.py`, `py/gal.py`, `py/bp.py`
   in the scratchpad folder `tunnels/`; Python, read only). Every OSM line with a tunnel / covered tag from the extract
   (`~/rally-bake/work/osm/norway.gpkg`, 43 551 lines) and every highway / railway / waterway line near one (792 k lines). The
   game's road tubes (`Tunnels.KindOf` = Tube on a `ProfileGrader.RoadKinds` way: 4 577 ways, 3 622 tube networks, 1 802 km)
   are graded **the way `Tunnels.NetworkProfiles` does** (tube graph, portals where a non-tube drivable way meets or at a dead
   end, portal height from the ground 10–30 m outside, Laplace joints, straight lines, the `TubeCover` 5 m dive at 8 %; vertical
   curves left out) on DTM 10 (bilinear) instead of the game's 8 m coarse tiles, with the game's crown
   (`RoadConstants.TunnelCrown` + 0.6 m shell, ≈ 6.4–7.0 m over the floor). Compared with **NVDB 67 Tunnelløp** (road centre
   line *with the road height Z*, 1 564 objects, `Type tunnelløp` Berg / Lokk / Løsmasse / Berg-løsmasse / Senketunnel) and
   **NVDB 69 Tunnelportal** (points) — both already in `~/rally-bake/raw/nvdb` and in the published bundle (`nvdb67`, `nvdb69`,
   `nvdb581`) but **not read by the game**. Check of the model: where the real tube is a plain line (Fosskolltunnelen, E18) the
   modelled floor is within 0.2–1.3 m of NVDB's Z all along.
2. **Game survey in the editor** (`-previewTunnels [R]`, new editor-only file `Editor/PreviewTunnels.cs` + a 2-line hook in
   `PreviewShots.cs`, in the clone `tunnels/proj` only). In each area, every tube / gallery piece of the region networks within
   2.5 km of the start: the tube top against the natural ground the tube shader hides against (`BaseHeightAt`) and the drawn
   terrain (`CarvedHeightAt`) beyond the 12 m mouth zone; per portal the rock reach, the walls' sides in the open, the drawn
   terrain on the approach, the car's ground every 0.5 m from 40 m outside to 40 m in (steps, grade change), a ray into the
   mouth against the tunnel colliders; per crossing of a tube with another network piece both heights, the clearance and a ray
   along the other road against the tunnel colliders; plus the existing `-previewCrossings 1500`; pose shots of the worst cases.
   Areas (13): Nygård (58.88529, 9.22207), Trondheim Ila (63.42808, 10.36625), Oslo Bjørvika (59.9070, 10.7560), Bergen centre
   (60.3880, 5.3300), Bergen Fana/Sandsli (60.2930, 5.3000), Ålesund (62.4700, 6.1600), Granvin (60.5330, 6.7350), Lærdal (61.0990, 7.4800),
   Lofoten Reine (67.9300, 13.0900), Stavanger Hinna (58.9200, 5.7300), Oslo west (59.9071, 10.6166), Kristiansand (58.0935, 7.6228),
   Drammen (59.7479, 10.1905); each run ≈ 2–3 min.
3. **Browser looks** (headless Chrome, one profile, ports 4263 / 9563, the 2026-12-14 dev build `starthere/web3` ≈ HEAD):
   `?drive=…&at=LAT,LON,HEADING&t=2026-08-20T13:00&w=clear`, START ENGINE, chase view. Shots in `tunnels/shots_web/`.

Paths: `S = /tmp/claude-1000/-home-pc-git-norwayralley/25af83f8-95f3-4924-b2e5-dc89686f7e40/scratchpad/tunnels` (survey CSVs in
`S/out/`, game runs in `S/runs/`, browser shots in `S/shots_web/`).

## 2. Summary table (before any fix)

Norway-wide, data survey (the game's tube model on DTM 10, compared with NVDB). "NVDB" = tube ways with NVDB 67 along ≥ 50 % of them
(public road tunnels); "road" = other road classes not in NVDB (mostly underpasses, municipal and private tunnels); "svc" = service /
track not in NVDB (mines, power stations, farm underpasses). Mouth zone = the first 12 m from a portal (drawn always).

| Class | NVDB | road | svc | Main cause |
|---|---|---|---|---|
| Tube ways / km | 1 877 / 1 427 | 975 / 193 | 1 725 / 181 | — |
| **A** tube above the DTM beyond the mouth zone: ways with ≥ 10 m (total m) | 229 (8 227) | 145 (4 281) | 421 (48 865) | RC4, RC2, RC5, RC6 |
| **B** portal (tube network ≥ 60 m) with no rock over the crown + 1 m within 60 m / within 25–60 m | 124 / 203 | 169 / 41 | 475 / 91 | RC2, RC3 |
| **C** OSM tube starts 15–400 m before NVDB's portal / OSM portal inside NVDB's tube | 153 / 25 | 32 / 5 | 1 / 1 | RC3 |
| **D** through-crossings: a line on the ground crosses the tube below its top — road (mouth / inside) | 65 / 119 | 416 / 97 | 716 / 203 | RC1, RC2, RC4 |
| D — railway (mouth / inside) | 13 / 24 | 145 / 41 | 157 / 60 | RC1, RC7 |
| D — path (mouth / inside) | 61 / 82 | 72 / 27 | 132 / 86 | RC1, RC7 |
| D — stream (mouth / inside) | 6 / 0 | 10 / 5 | 14 / 30 | RC7 |
| **E** modelled floor > 3 m over / under NVDB's road height (ways) | 846 / 414 | 40 / 15 | 15 / 4 | RC4, RC5 |
| **F** dead-end portals (no road meets) | 6 | 11 | 301 | RC5, RC6 |
| Tube networks < 60 m (underpasses) / of them with something through them | 84 in NVDB of 1 877 / 1 189 (road 927, rail 211, path 156, stream 19) | | | RC1 |
| Tube ways with a grade > 15 % in the modelled floor | 40 | 107 | 528 | RC5 |

Through-crossings by cause (`py/cause.py`, all kinds): **X3** tube network < 60 m not in NVDB (underpasses) 1 787; **X4** longer,
not in NVDB 516; **X2a** NVDB's road height would fit a 4.6 m box but not the game's 6.4–7 m arch 165; **X1** the game's floor too
high, NVDB's would clear 119; **X2b** NVDB tube under the other line too (lids, or the 8 m match picked another tube) 95.

Other kinds: `avalanche_protector` 120 road ways (54 on a hillside, 62 gentle, 4 flat: fine); `tunnel=covered` 65 road ways built as
rock tubes in flat towns; `building_passage` 692 road ways, 664 under a building footprint (house dropped); road-over-road crossings
with neither a bridge nor a tunnel tag: 101 without a shared node, 64 only a layer apart (vs 4 155 with a bridge tag); portal height
vs NVDB Z: 2 192 of 2 513 matched portals within 5 m.

Per area (same data; area boxes in `py/analyse.py`):

| Area | tube ways | km | ways with ≥10 m tube above DTM (m) | portals (nets ≥ 60 m) without rock in 60 m | through-crossings road / rail / path |
|---|---|---|---|---|---|
| Oslo | 326 | 54.5 | 106 (5340) | 81 / 204 | 116 / 90 / 111 |
| Bergen | 175 | 59.6 | 32 (786) | 22 / 148 | 63 / 14 / 32 |
| Trondheim | 64 | 12.4 | 16 (686) | 16 / 39 | 20 / 8 / 13 |
| Sunnmore | 64 | 32.5 | 5 (529) | 4 / 48 | 17 / 0 / 17 |
| Hardanger | 99 | 61.4 | 12 (1505) | 6 / 101 | 14 / 3 / 6 |
| Lofoten | 20 | 9.7 | 3 (70) | 0 / 27 | 0 / 0 / 0 |
| Laerdal | 33 | 32.2 | 2 (905) | 2 / 36 | 5 / 0 / 0 |
| Stavanger | 166 | 79.7 | 39 (1952) | 38 / 94 | 53 / 2 / 59 |
| Gjerstad | 20 | 1.2 | 0 (0) | 0 / 6 | 16 / 0 / 0 |
| other | 3610 | 1458.3 | 580 (50877) | 376 / 3063 | 1312 / 323 / 222 |

Game survey in the editor (HEAD in the clone, 13 areas, `-previewTunnels 2500 -previewCrossings 1500`, `S/runs/j*_*/`; 373 tube pieces, 102 km of tube, 367 portals, 785 tube crossings). Columns are the run areas (nyg = Nygård, trd = Trondheim Ila, oslo = Bjørvika, aal = Ålesund, bergen = centre, bergs = Fana / Sandsli, drammen, granvin = Vallavik, krs = Kristiansand E18/E39, laerdal, lofoten = Reine, osloW = Lysaker / Stabekk, stav = Stavanger Hinna).

| measure | j1_nyg | j1_oslo | j1_trd | j2_aal | j2_bergen | j2_bergs | j2_drammen | j2_granvin | j2_krs | j2_laerdal | j2_lofoten | j2_osloW | j2_stav | all |
|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|
| crossings THROUGH the tube | 4 | 40 | 9 | 7 | 21 | 27 | 7 | 0 | 4 | 0 | 0 | 35 | 7 | 161 |
| crossings survey: layer-only | 0 | 7 | 0 | 0 | 0 | 0 | 1 | 0 | 0 | 0 | 0 | 0 | 0 | 8 |
| crossings survey: no-node | 0 | 1 | 1 | 0 | 1 | 0 | 0 | 0 | 0 | 0 | 0 | 1 | 1 | 5 |
| crossings: ray along the other road hits the tunnel collider | 4 | 19 | 6 | 2 | 11 | 10 | 4 | 0 | 1 | 0 | 0 | 14 | 4 | 75 |
| floating ribbon m | 0 | 541 | 0 | 381 | 0 | 0 | 0 | 40 | 85 | 0 | 0 | 0 | 0 | 1047 |
| m beyond mouth | 0 | 22152 | 3075 | 7758 | 17152 | 15084 | 9295 | 6886 | 115 | 4218 | 2892 | 8299 | 1938 | 98864 |
| mouth walls in the open m | 40 | 920 | 219 | 60 | 291 | 291 | 272 | 32 | 148 | 32 | 46 | 594 | 227 | 3172 |
| open m (top > drawn terrain) | 0 | 2983 | 622 | 504 | 492 | 825 | 487 | 106 | 105 | 30 | 20 | 1921 | 768 | 8863 |
| open m (top > natural ground) | 0 | 3069 | 627 | 494 | 633 | 700 | 437 | 106 | 115 | 30 | 15 | 1686 | 768 | 8680 |
| pieces Gallery | 0 | 0 | 0 | 0 | 0 | 0 | 0 | 1 | 0 | 0 | 0 | 0 | 0 | 1 |
| pieces Tube | 2 | 126 | 25 | 19 | 46 | 34 | 32 | 4 | 8 | 2 | 5 | 52 | 18 | 373 |
| portals | 4 | 102 | 24 | 10 | 40 | 34 | 30 | 5 | 16 | 3 | 6 | 67 | 26 | 367 |
| portals with an outside road | 3 | 74 | 23 | 9 | 38 | 31 | 28 | 5 | 16 | 3 | 4 | 64 | 25 | 323 |
| portals: car-ground step > 5 cm | 0 | 38 | 1 | 3 | 23 | 6 | 7 | 1 | 9 | 3 | 1 | 23 | 5 | 120 |
| portals: grade change > 5 %/5 m | 0 | 27 | 0 | 2 | 11 | 3 | 4 | 0 | 4 | 2 | 1 | 17 | 0 | 71 |
| portals: no rock within 60 m | 4 | 83 | 22 | 4 | 20 | 17 | 24 | 3 | 16 | 0 | 0 | 51 | 16 | 260 |
| portals: ray into the mouth hits a solid | 0 | 2 | 1 | 0 | 1 | 0 | 0 | 0 | 0 | 0 | 0 | 1 | 0 | 5 |
| portals: rock only 25-60 m in | 0 | 10 | 1 | 4 | 14 | 12 | 3 | 0 | 0 | 2 | 1 | 6 | 5 | 58 |
| portals: wall sides in the open >= 10 m of 30 | 4 | 80 | 20 | 5 | 17 | 23 | 26 | 5 | 14 | 2 | 2 | 42 | 19 | 259 |
| tube crossings | 4 | 245 | 32 | 34 | 114 | 126 | 84 | 2 | 5 | 0 | 0 | 123 | 16 | 785 |
| tube m | 40 | 23121 | 3314 | 7858 | 17529 | 15441 | 9597 | 6918 | 263 | 4250 | 2962 | 9000 | 2204 | 102497 |

Reading it: *open m* = tube beyond the 12 m mouth whose top (crown + shell) is above the natural ground — hidden by `_GroundClip` while the camera is outside, but its walls stay solid and its floor ribbon floats where it is above the ground (*floating ribbon m*); *mouth walls in the open* = the always-drawn mouth with the ground beside it under the wall top (the free-standing arch look); *ray hits the tunnel collider* = a car on the crossing road runs into an invisible or visible tunnel wall (75 crossings in 13 areas). The portal continuity numbers (*car-ground step > 5 cm*, 120) come from the car's ground along the outside road and 40 m into the tube; the biggest (Operatunnelen 14 m) is a wrong pairing of the outside piece at a split mouth — the shot `j1_oslo/live_18_portal_204032605a.png` looks right — so this column needs a manual check per portal in the fix phase before it is used as a gate (the Vallavik / Lærdal portal tests stay the gate).


## 3. The worst 40

Ranked by what a driver sees on a road that matters (class weight × size of the defect; `out/worst.csv` has all 9 000+ rows),
de-duplicated within ~400 m and picked to cover every cause. Ids: OSM way ids (tube / other line). Shots: `W:` browser shot in
`S/shots_web/`, `G:` editor pose shot in `S/runs/<area>/` (where the game survey reached it).

| # | Place (lat, lon) | OSM ids | Class | Measured | Cause | Shot |
|---|---|---|---|---|---|---|
| 1 | Nygård underpass under E18, Gjerstad (58.88529, 9.22207) | 387747347 / E18 442136231, 533444224 | D road | 17 m service tube, layer −1; arch across both E18 lanes | RC1 (bumps agent fixing) | W: nyg_e18.png; G: j1_nyg/live_18_cross_387747347_442136231.png (ray along the E18 hits the tube's collider at 6.3 m) |
| 2 | Stabekklokket E18, Bærum (59.90712, 10.61658) | 110458354 | A, B | 200 m of 425 m above the DTM; arched portal free in a field; floor 4.8 m over NVDB (Lokk) | RC2, RC4 | W: stabekk_w.png (game survey j2_osloW: 190 m above the natural ground) |
| 3 | Råtunnelen × Fanavegen, Bergen (60.28921, 5.32563) | 1108387261 / 179733411 | B, D | portal arch stands on flat ground beside Fanavegen; Fanavegen 3.7 m under the tube top 4 m from the portal | RC3, RC2 | W: raa_fana.png |
| 4 | Hansjordnestunnelen, Tromsø (69.65818, 18.95546) | 152867211, 11710150 | A, F | "portal" at 62 m where NVDB's road is at 8 m: tube climbs 50 m to the surface, 260 m above the DTM | RC5 (underground junction as portal) | — |
| 5 | Hagatunnelen Rv 50 + adit (60.85287, 7.30107) | 5023177, 549710302 | A, E | adit "portal" at 863 m pulls the main tube 60 m over NVDB; adit floor up to 190 m above the valley | RC5 | — |
| 6 | Ørebekktunnelen × trunk, Fredrikstad (59.23132, 10.91057) | 743137122 / 693450859 | D road | trunk at 4.3 m, tube top 10.4 m, 12 m in; NVDB floor 0.2 m (game 3.3) | RC4, RC2 | — |
| 7 | Røyselandsveien under E18, Kristiansand (58.09350, 7.62285) | 1008936384 / 754713668 | D road | motorway 7.3 m under the tube top | RC1 | G: j2_krs/live_18_cross_1008936384_754713668.png |
| 8 | Lienvegen under Bergensbanen, Hallingdal (60.54892, 8.24455) | 708230679 / 560212785 | D rail | 8 m tube, railway through its arch | RC1, RC7 | — |
| 9 | Kristiansandsveien under E39 (58.09542, 7.63141) | 754713568 / 754713662 | D road | motorway 6.1 m under the top | RC1 | G: j2_krs/live_18_cross_754713568_754713662.png |
| 10 | Markabygdvegen under trunk, Stjørdal (63.42181, 10.61887) | 1167884030 / 1579726949 | D road | 15 m tube, trunk 7.5 m under the top | RC1 | — |
| 11 | Hovengtunnelen, Porsgrunn (59.14755, 9.66115) | 596947486 | A | 165 of 360 m above the DTM (Løsmasse) | RC2 | — |
| 12 | Langsteinvegen under E6, Stjørdal (63.55213, 10.95318) | 1580704517 / 942255836 | D road | 52 m tube, motorway 6.7 m under the top | RC1 | — |
| 13 | Sandnesheitunnelen E39 (58.04309, 7.50175) | 839116127 | A, B | 135 m above the DTM, floor 13.4 m over NVDB, portal without rock | RC4 | — |
| 14 | Hofstadtunnelen × old railway (63.25609, 10.28279) | 889950367 / 631626953 | D rail | abandoned railway through the mouth | RC7 | — |
| 15 | Morstadkrysset, Gardermoen (60.34720, 10.57441) | 843975771 / 267101340 | D road | secondary road 6.6 m under the top, 9 m in | RC1 | — |
| 16 | Øyesletta, Flekkefjord (58.27775, 6.87904) | 137962698 | A | 155 of 390 m above the DTM (cover −12.6 m), not in NVDB | RC4, RC3 | — |
| 17 | Hinnasvingene, Stavanger (58.92698, 5.73429) | 544262337 | A | 140 of 410 m above the DTM | RC4 | G: j2_stav/live_18_open_544262337.png |
| 18 | Alvøveien under Sotraveien (60.36984, 5.19437) | 4724542 / 365196572 | D road | trunk 5.8 m under the top | RC1 | — |
| 19 | Råtunnelen × Fritz C. Riebers veg, Bergen (60.30553, 5.32720) | 1108387268 / 179733439 | D road | ramp 5.4 m under the top, 6 m in; floor 2.1 m over NVDB | RC2, RC4 | — |
| 20 | Ilsviktunnelen × razed railway, Trondheim (63.43154, 10.36561) | 15235411 / 1074450701 | D rail | a *razed* railway line through the mouth (data: should not be built at all); game: the tube 205 m above the ground with a house on it | RC7, RC2 | G: j1_trd/live_18_open_15235411.png |
| 21 | Brelandsveien under Sørlandsbanen (58.20848, 7.66873) | 501583386 / 250050846 | D rail | 6 m tube, railway 6.7 m under the top | RC1, RC7 | — |
| 22 | Flyplassvegen × Sandslikrysset, Bergen (60.29075, 5.28629) | 1102908041 / 882460366 | D road, C | portal 32 m before NVDB's; road 5 m under the top | RC3 | G: j2_bergs/live_18_cross_1102908041_882460366.png |
| 23 | Fangbergsvegen under Dovrebanen (60.89688, 10.87610) | 27587051 / 272691216 | D rail | 7 m tube | RC1, RC7 | — |
| 24 | Framnestunnelen, Oslo (59.91019, 10.71026) | 5094552 | A, B | whole 100 m above the DTM, Lokk, floor 3.3 m over NVDB | RC2 | — |
| 25 | Nogvafjordtunnelen shore, Ålesund (62.66003, 6.30168) | 503269064 | A, E | sub-sea floor −40 m vs NVDB −134 m; 120 m above the DTM on the shore | RC4 | — |
| 26 | Fjellhamarveien under Hovedbanen (59.94085, 10.98206) | 26565634 / 612793691 | D rail | 27 m tube | RC1, RC7 | — |
| 27 | Mindelokket, Bergen (60.36210, 5.34336) | 26175942 / 4079177 | D road | street on the lid 3.8 m under the top | RC2 | — |
| 28 | Skjoldneslokket E39, Bergen (60.31474, 5.33322) | 744891157 | A | game: 165 of 210 m above the natural ground (lid) | RC2 | j2_bergs/tubes.txt |
| 29 | Vollebergtunnelen E18 (58.11869, 7.84958) | 534272429 | A | 90 m above the DTM, floor 11 m over NVDB | RC4 | — |
| 30 | Vesttunnelen, Bærum (59.88935, 10.52183) | 12717125, 12717118 | A, F | whole 131 m above the DTM (Lokk, 9.7 m over NVDB), dead-end portal | RC2, RC5 | — |
| 31 | Vålerengtunnelen × Gjøvikbanen, Oslo (59.90544, 10.78536) | 4377392 / 94626573 | D rail | railway 3.5 m under the top 5 m in | RC2, RC7 | — |
| 32 | Bragernestunnelen × Rosenkrantzgata, Drammen (59.74793, 10.19047) | 24365898 / 134754582 | D road, F | floor 6 m over NVDB; dead-end portal; street 6.3 m under the top (hidden in the browser look) | RC4, RC5 | W: bragernes_x.png |
| 33 | Kreftings gate under railway, Drammen (59.74160, 10.19578) | 107730470 / 1307497236 | D rail | railway 4.2 m under the top | RC1, RC7 | G: j2_drammen/live_18_portal_107730470a.png |
| 34 | Strindheimtunnelen, Trondheim (63.43432, 10.46029) | 290040377 | C | OSM tube starts 233 m before NVDB's portal | RC3 | — |
| 35 | Storsprekko, Fv 17 (65.23605, 13.33914) | 857826656 | B | 82 m Løsmasse tube, no rock either end | RC2 | — |
| 36 | Skansentunnelen, Trondheim (63.43259, 10.38202) | 27601948 | A | game: 150 of 480 m above the natural ground | RC4, RC2 | j1_trd/tubes.txt |
| 37 | Bukkestenshøgdatunnelen E18 (59.94307, 10.40647) | 259888892 | A, B | 85 m above the DTM, portal without rock | RC3, RC4 | — |
| 38 | Mine galleries, Porsgrunn (59.11740, 9.74593) | 291887060 + 6 adits | A | 1.75 km of a 2.8 km service gallery above the DTM | RC6 | — |
| 39 | Service tube under Ålesund centre (62.47347, 6.16182) | 771721856 | A | game: 162 of 162 m above the natural ground (cover −21 m), its ribbon floating | RC5, RC6 | G: j2_aal/live_18_open_771721856.png |
| 40 | Building passages, Oslo centre (59.91197, 10.75218) | 467248312, 655426930, 655426931 | RC8 | road under a house: the house is removed | RC8 | — |

## 4. Root causes (grouped)

**RC1 — Short underpasses graded and drawn as mountain tubes** (the Nygård case). 1 877 of the 3 622 tube networks are shorter than
60 m (mostly not in NVDB: underpasses under road and rail embankments, farm and forest underpasses). `NetworkProfiles` pins both
portals to the ground outside (the lower road), the 8 % dive cannot get anywhere in 5–30 m, the whole tube lies inside the 12 m mouth
zone (`TunnelMesh.MouthOpen`), so the full arched tube (crown + shell ≈ 6.4–7 m), 2.5 m collars and concrete faces are always drawn
and solid. The road or railway above is graded on the DTM, which is its real height ≈ 5–7 m over the lower road: it runs through the
tube's upper half. **1 189 short networks have a road (927), railway (211), path (156) or stream (19) through them.** Browser look
`shots_web/nyg_e18.png`: a concrete box across both lanes of the E18. The bumps agent's WIP (`Tunnels.UnderpassRoof` 0.6 m, crossings
from `Bridges.UnderPasses`) pushes the floor down under crossing *roads*; it does not see railways or paths (not in the road
network), keeps the 7 m arch, and lowers the portals, so the lower road dips into a trench (a bump-survey risk).

**RC2 — Cut-and-cover tunnels and lids built like rock tubes.** NVDB types *Lokk* (85 objects) and *Løsmasse* (100), and OSM
`tunnel=covered` (65 road ways, treated as Tube), sit in flat ground with 0–2 m of cover over a 4.5–5 m clear height. The game's
arch is 1.5–2.5 m taller, and its floor is a straight line between portals while the real road dips under the lid (Stabekklokket
4.8 m, Vesttunnelen 9.7 m, Framnestunnelen 3.3 m over NVDB). 74 such NVDB tube ways have ≥ 10 m of tube above the DTM beyond the mouth
(3.6 km). The rock-tube portal (collar + arched face) then stands as a free arch in a field (`shots_web/stabekk_w.png`).

**RC3 — Portals in open, flat ground.** The drawn mouth (collar, face and first 12 m, never hidden) needs a hillside. At
545 of the 3 766 portals of tube networks ≥ 60 m (174 on roads that are not service / track; 321 more reach rock only 25–60 m in) the DTM never rises to the crown + 1 m within 60 m (RC2 lids, town tunnels, portals at a
junction in a cut). Two data causes add to it: the OSM tunnel tag starting before the NVDB portal (186 portals 15–400 m, 32 of them
≥ 30 m: Strindheimtunnelen 233 m, Sandetunnelen 115 m, Søråstunnelen 87 m, Eikåstunnelen 85 m), and the portal's road cut not being
deep enough because the approach is graded on the ground and the tube is pinned to the ground outside. Browser look
`shots_web/raa_fana.png` (Råtunnelen, Bergen: the arched portal stands beside Fanavegen on open ground).

**RC4 — The tube profile is a model, not the real road.** Straight lines between portals + 5 m cover at 8 % from the portals.
Against NVDB 67's road heights: of 1 877 NVDB tube ways the modelled floor is > 3 m too high on 846 (45 %), > 10 m on 284 networks,
> 3 m too low on 414 (sub-sea tunnels: real −100…−290 m vs the game's −40 m, harmless). Where a too-high floor runs under low
ground the tube leaves the hill (229 NVDB ways, 8.2 km beyond the mouths) or a street over it is cut (X1: 119 through-crossings that
the NVDB height would clear). Grades: 1 807 of 1 877 NVDB tube ways stay ≤ 10 %; 40 exceed 15 % (none of them real).

**RC5 — Fake portals and dead ends.** A vertex is a portal when *any* non-tube drivable way passes it: an untagged connector inside
the mountain (Tromsø's underground junctions: Hansjordnestunnelen's portal at 62 m where NVDB's road is at 8 m — the tube climbs 50 m to
the surface), a service adit (Hagatunnelen Rv 50: a `highway=service` tube way climbs to a "portal" at 863 m, dragging the main tube's
joint 60 m above NVDB and running 190 m in the air above the valley), and dead ends inside the rock (power-station access tunnels,
caverns, unfinished mapping: 318 dead-end portals, 301 of them service). Portal heights against NVDB Z: 2 192 of 2 513 matched portals
within 5 m, 321 off by more (some of those are a twin or a deeper tube matched by the 8 m search). 675 tube ways get a grade > 15 %
(528 service).

**RC6 — Mines, military and power-station tunnel systems** (`service` / `track` tubes not in NVDB: 1 725 ways, 181 km): many adits at
different heights pin the gallery; they hold 80 % of the tube length in the open (48.9 of 61.4 km). Not a driving road; a decision.

**RC7 — Crossing kinds the network does not see.** Railways (rail beds, `roadx`), paths and streams are not in `RoadNetwork`, so no
tube rule looks at them: through-crossings by rail 440, by paths 460, by water 65 (all sizes). Layer tags are not read: tubes
crossing tubes without a shared node keep no separation (README known limit); road-over-road crossings with no bridge or tunnel tag
at all are rare (Norway-wide 101 without a node, 64 only a layer apart; `py/rr.py`).

**RC8 — `building_passage` drops the house.** 664 of the 692 road ways tagged `tunnel=building_passage` lie under a building
footprint; the road stays open (right) but the building is removed by the road-clearance rule, leaving a gap in a town's street
front. `covered=yes` roads (564) get nothing (acceptable).

**RC9 — Galleries are mostly fine.** 120 `avalanche_protector` ways: 54 lean on a hillside rising > 6 m within 15 m, 62 on a gentle
slope, 4 on flat ground (Reinhornheitunnelen, Svandalsflonatunnelen — snow sheds, closed on both sides in reality). No gallery
crossing problems found.

## 5. Proposed fixes (in order; each with its risk)

**F1 — Tube floors from NVDB 67 where NVDB has the tube (RC4, part of RC2/RC5).** The bundle already ships `nvdb67` (road centre line
with Z per tube run) — 85 % of the tube length (1 523 of 1 802 km) is covered. In `RoadNetwork.BuildSteps` read the region's
`nvdb67` lines, match each OSM tube sample to the nearest run within ~8 m whose direction agrees (± 30°; twin tubes and ramps lie
10–30 m apart, stacked tubes — Tromsø, Hundvåg — differ in Z: pick the run whose Z is continuous with the neighbouring samples), and
use its Z (+ the road lift) as the fixed floor; blend to the model over the samples without a match; keep the portal ties to the DTM
graded approach over ~30 m with the existing `VerticalCurves` (so the bump survey stays flat). Skip Z = −999999 / missing Z (16 lines).
*Risk:* wrong run picked under junctions (gate with a survey: modelled − NVDB per sample, a jump > 2 m in 5 m = reject the match);
NVDB Z at a portal 1–3 m off the DTM-graded road → a ramp at the portal (gate with the portal continuity survey below).

**F2 — Portals only where the tube meets daylight (RC5).** A vertex is a portal when a non-tube way meets it *and* (a) no NVDB 67
run continues through it (the vertex lies more than ~15 m inside a run from its ends), and (b) the DTM there is not more than
crown + 5 m above the floor the network would give without that vertex as a portal. Otherwise it is a joint (closed cap if a dead
end). Untagged short connectors inside a tube network (both ends on tube vertices, < 100 m, no NVDB road outside) are treated as tube
for grading. *Risk:* a real portal at a junction in a deep cut (Bergen, Oslo) flagged as joint → use NVDB 69 portal points as a
whitelist (2 212 portals have one within 60 m).

**F3 — Underpasses as box culverts (RC1, RC7).** A tube network shorter than ~60 m that something crosses (road, rail, path, stream
— read the `roadx` rail beds and the paths too, not only `RoadNetwork` pieces) becomes an *underpass*: a flat-roofed box (clear
height 4.5 m, NVDB "Høyde" when there is one; 0.5 m slab), floor from the lower road's own grading (no portal pinning to the
embankment), the crossing line's carve/body bridges the slab (treat the slab top like a deck top for `CarveJob` "pass over" and for
the upper road's car ground), wing walls instead of the arched collar, never hidden above ground. Coordinate with the bumps agent's
`UnderpassRoof` — keep the "roof under the crossing road" rule, add rail/paths, and replace the arch by the box so the floor needs to
drop 2 m less. *Risk:* the lower road's grade at a short underpass changes (bump survey); the upper road over the slab must not get a
hump (deck ties as in Bridges).

**F4 — Cut-and-cover portals and lids (RC2, RC3).** For NVDB *Lokk* / *Løsmasse* / *Rektangulært tverrsnitt* runs, OSM
`tunnel=covered`, and any portal whose DTM does not reach crown + 1 m within 20 m: a rectangular cross-section (NVDB Høyde + slab)
and a "trough" portal — retaining walls along the approach whose top follows the natural ground, the box's roof at ground level, no
free-standing arch. Additionally hide collar/face parts above natural ground + 0.5 m outside `PortalHoleIn` (today `NeverHidden`).
*Risk:* the Steinberg rule pair (`MouthOpen` = `PortalHoleIn`) — keep their equality and the split-mouth tests; town shots.

**F5 — Portal position (RC3).** Where an NVDB 69 portal point lies 15–400 m inside the OSM tube way (186 portals), draw the portal
there: the OSM stretch outside becomes an open road in a rock cut (the embankment plan's rock flag within 30 m of a portal). Without
NVDB, move the drawn portal inward to the first sample with crown + 1 m of rock if that is within 40 m. *Risk:* the approach is a
ground road in a cut, graded by the fit; portal continuity must stay ≤ the Vallavik numbers.

**F6 — Grades and dead ends sanity rule.** After F1/F2, no tube sample may exceed 12 % grade or stand with its top above the natural
ground beyond the mouth zone; where the model would (no NVDB), lower by spreading at up to 12 % instead of 8 %, and log it. Service
tunnels not in NVDB with `access=no/private` (RC6): owner decision (drop, or grade with this rule only).

**F7 — `building_passage` (RC8).** Keep the building and cut a passage: drop only the footprint part within the road's flat band +
0.5 m up to 4.2 m, keep the floors above as an overhang (or a box with the road through it). *Risk:* house mesh / collider code
(`Buildings.cs`), out of the tunnel code; separate small plan.

Not proposed: reading OSM `layer` for ordering (the remaining layer-only crossings are few, 64 Norway-wide); gallery changes (RC9).

## 6. Tests and surveys that prove the fix phase

- **Before/after, same scripts**: `py/survey.py` + `py/analyse2.py` (data model, Norway-wide; extend with F1/F2 rules so it models the
  new game) and the editor `-previewTunnels 2500 -previewCrossings 1500` in the 13 areas of §2 (`S/job.sh`; copy
  `Editor/PreviewTunnels.cs` into the tree as part of the fix phase). Targets: tube beyond mouth above the natural ground → 0 on NVDB
  tubes; through-crossings with a ray hit on a tunnel collider → 0; portals with walls in the open → only cut-and-cover portals with
  trough walls; portal continuity (car's ground 40 m out → 40 m in) max step ≤ 2 cm per 0.5 m and grade change ≤ the Vallavik
  numbers (README "Smooth portals": ≤ 4.9 % per 5 m).
- **Must not worsen the road flatness / bump surveys** (owner rule): run the bumps agent's `-previewProfile -previewTyres` places
  (lill, hedm, maabo, eidf, fv258, oslo, stein, e6, nyg) before and after; no new step > 5 cm, p99 unchanged ± 1 cm.
- **EditMode fixtures from the bundle** (cells as `Fixtures/Portals`): Nygård E18 underpass (box roof ≥ 0.5 m under the E18 surface, a
  car box along both E18 lanes hits nothing); a rail underpass (Bergensbanen at Lienvegen, 60.54892, 8.24455); Stabekklokket (no tube
  or collar vertex above natural ground + 0.5 m outside the trough; floor within 1 m of NVDB Z); Hagatunnelen + its adit (main floor
  within 2 m of NVDB Z, no sample above the ground); Tromsø Hansjordnes junction (no portal at the underground node); Råtunnelen x
  Fanavegen (ray along Fanavegen clear); keep `TunnelSplitMouthTests` (Steinberg) and `TunnelPortalTests` (Vallavik, Lærdal, Gudvanga)
  green. Each new test run once on HEAD first to see it fail (lessons 2026-11-19/20).
- **Browser looks** of the same spots (`S/look.py NAME LAT LON HEADING`): nyg_e18, stabekk_w, raa_fana, bragernes_x — before shots exist.

## 7. Questions for the owner

1. **NVDB tunnel heights as the truth (F1)?** The bundle already carries them (`nvdb67`); the game would follow the real road inside
   85 % of the tube length instead of a straight line. Any objection to NVDB winning over OSM where they disagree (also for the
   portal position, F5)?
2. **Underpasses (F3):** a square concrete box culvert (kulvert) with a flat roof and wing walls, ~4.5 m clear, instead of the
   arched mountain tunnel — OK? Where the DTM has the underpass filled in, the lower road may need a short dip to fit under.
3. **Cut-and-cover / lids (F4):** a rectangular tunnel and a portal between retaining walls (trough), roof at ground level — OK?
4. **Mines, military and power-station tunnels** (`service` tubes not in NVDB, 181 km, 80 % of the "tube in the open" length):
   leave them out of the game, or keep them graded by the strict "never above ground" rule?
5. **`building_passage` (F7):** keep the house and open a passage under it (today the whole house is removed) — wanted now, or later?
6. Order: F1 + F2 first (largest effect, few visuals), then F3 (the Nygård class, together with the bumps agent's
   `UnderpassRoof`), then F4/F5, then F6/F7?
7. OSM roads mapped twice (§9): drop the duplicate in the game or keep both and report it upstream?
8. Power lines sharing towers (§9): one tower carrying both lines — OK?

## 8. Solids on the road: pylons, bridge legs and other posts (owner 2026-12-14: "pylons and bridge legs must not stand in middle of roads")

Added to the audit at the coordinator's request; same rules (measured only).

**Method.** (a) Norway-wide data model (`py/legs.py`) of the two solid kinds the game places by a rule with no road check:
power poles (`World/Scenery/PowerLines.Poles`: a pole on every mapped vertex of an OSM `power=line` / `minor_line` and evenly between,
`SceneryRules.LineSpan` 380 m / `MinorSpan` 70 m) and bridge piers (`Bridges.MarkSpans`: on a span > 24 m, floor(L / 30 m) piers spread
evenly, `PierSpacing`); each foot tested against every ground road (game road kinds, not bridge / tunnel; norm width / 2 + shoulder =
the flat band) and ground railway (2.5 m half). (b) Game survey in the editor (`Editor/PreviewSolids.cs`, runs with
`-previewTunnels`): within 1 km of the start, a temporary MeshCollider on every drawn mesh of the solid kinds (Power, Bridges, Lamps,
Signals, Signs, SpeedCamera, Flagpoles, Buildings, StaveChurch, garden spruces, scenery props), a 0.35 m sphere swept down from 3 m to
0.15 m over the car's ground at every 1 m × 0.7 m sample of every ground / deck road piece where `TileWorld.CarMayDrive` is true; trees
from the tree index (trunk where `CarMayDrive`); per object the worst sample in `S/runs/<area>/solids.txt`. (c) Browser looks.

**Counts, Norway-wide data model (before any fix):**

| Kind | placed | foot on a road's flat band | foot within the band + its own half size | cause |
|---|---|---|---|---|
| Minor-line poles (wooden H-poles) | 431 253 | 9 409 | 16 153 (road 16 117, rail 36) | 9 936 on a mapped OSM vertex, 6 181 interpolated (70 m spacing) |
| Transmission towers | 227 602 | 2 242 | 8 405 (road 8 270, rail 135) | 7 799 on a mapped vertex, 471 interpolated (380 m spacing) |
| Bridge piers (tagged bridges) | 18 875 | 1 879 | 2 147 (road 1 798, rail 349) | a span over a road gets its pier at mid-span: *on* the road below (41 exactly on its centre line) |

On motorway–secondary roads: towers 1 090, poles 2 988, piers 1 226 (trunk 394, motorway 282, secondary 194).
Browser looks: `shots_web/pier_rv4.png` (Rv 4 at 60.68601, 10.61013: the single pier of the 37 m bridge 19387942 in the middle of
trunk 839797378 — confirmed), `shots_web/pole_prim.png` (60.63300, 11.23379: an H-pole of minor line 208738118 standing on primary road
411757863 — confirmed), `shots_web/pylon_prim.png` (60.03482, 11.33001: tower of line 260225952 by primary 852511137; the car was put
on a side road, not conclusive).

Game survey in the 13 areas (4.65 M drivable samples):

| Solid on drivable ground (objects) | count |
|---|---|
| bridge pier / abutment / rail on a road below or beside (the legs) | 62 |
| bridge rail / edge beam inside a deck way's flat band | 594 |
| bridge deck surface above the car's ground on a deck (overlapping decks of neighbouring ways) | 241 |
| bridge deck lower than 2.2 m over a road | 4 |
| buildings standing on a road (mostly service ways / driveways into garages and passages) | 95 |
| buildings overhead < 2.2 m (eaves, passages) | 62 |
| signal heads / arms lower than 2.2 m over a lane | 54 |
| signals / signs standing on a road | 1 / 5 |
| lamps overhead < 2.2 m | 1 |
| trees with the trunk on drivable ground (mostly car parks and junction polygons) | 835 |
| power poles / towers | 0 hit — poles had been built in only 6 of 13 areas when the survey ran (the scenery layer loads late); use the data model |

**Causes.**
- *S1 Piers by spacing alone:* `MarkSpans` never looks below the deck; `Bridges.UnderPasses` (2026-12-09) keeps the deck's headroom over
  a road under it but not the pier off it. A bridge over a road is often one span bank to bank — exactly the case where the even spacing
  puts the only pier over the road's centre.
- *S2 Poles on mapped vertices:* OSM power lines often have a vertex where they cross a road, and towers are wide (portal beam 16 m);
  the pole is built on the vertex whatever is there.
- *S3 Interpolated poles:* the evenly spread poles (70 m / 380 m) land on whatever lies between two mapped vertices.
- *S4 NVDB-placed posts (lamps, signals, signs, speed cameras):* set back from the *nearest* road's flat band (`LightPlacement.FromEdge`,
  `SignPlacement.OnOtherRoad` for signs since 2026-12-12); few left on roads (6), but signal heads hang too low over lanes (54).
- *S5 Bridge decks:* rails of one way inside the flat band of a neighbouring way on a shared deck, and overlapping decks at interchanges
  (Bjørvika, Nygårdstangen) — the car can hit a rail that stands on the drivable band.
- *S6 Trees and houses:* trees scattered off the carve mask but onto car parks / junction polygons; houses kept beside service ways that
  run into them (garages, passages, RC8).

**Proposed fixes (target after the fix phase: 0 in the data model and in the game survey).**
- F-S1 piers: after `MarkSpans`, test each pier foot (pier width + 1 m) against the flat bands of every road / railway / waterway under the
  span (the `underGrid` `RoadNetwork` already builds for `UnderPasses`; add rail beds from `roadx`); move a pier along the span to the
  nearest free station (≥ 8 m from the abutments); if none within ± 40 % of the spacing, drop it (one longer span — real overpasses over a
  two-lane road are single-span); a median ≥ 3 m may take a pier. *Risk:* none for the car's ground; a long pierless span may look thin.
- F-S2/S3 poles: in `PowerLines.Poles`, test each pole (tower legs' footprint, H-pole 1.2 m) against the road flat bands + 1 m (the
  `IRoadQuery.Nearest` the signs use); slide it along the line to the nearest free spot within ± 25 % of the span (a mapped vertex too: the
  line keeps its crossing, not the pole) and keep the wire ends on the moved poles. *Risk:* PowerLines runs per tile in steps; road data
  must be in first (order the layers, or re-place when roads arrive).
- F-S4: one shared "not on any road's flat band, not lower than 4.6 m over a lane" check for every post kind (lamps, signals, speed
  cameras, flagpoles, sign posts), generalising `SignPlacement.OnOtherRoad`; shift to the verge or drop; signal heads over a lane at ≥ 4.6 m.
- F-S5: deck rails only on a deck's outer edges, not between ways sharing a deck; check overlapping decks (bridges sub-plan).
- F-S6: trees not on car parks / junction polygons (the scatter mask should include `JunctionPatch` areas); houses: RC8 / F7.
- Tests: EditMode tests from bundle data (the Rv 4 pier at 60.68601, 10.61013; the H-pole at 60.63300, 11.23379; a tower at a
  primary road) asserting no foot within a flat band + 0.5 m; `py/legs.py` and the editor survey (`solids.txt`) re-run in all 13 areas
  must report 0 legs / poles / posts on roads.

## 9. Near-duplicates: roads, street lights, signs, signals (owner 2026-12-14: "make sure there are no duplicate roads, streetlights, signs etc.")

Added at the coordinator's request; same rules (measured only).

**Method.** (a) Editor survey `Editor/PreviewDupes.cs` (runs with `-previewTunnels`; third job `S/runs/j3_*`, same 13 areas, within
1.5 km of each start): the placed objects read from the game's own layers by reflection (`LightLayer`, `SignLayer`, `SignalLayer`,
`SpeedCameraSystem` → `SpeedCameraLayer`), pairs of one kind closer than a kind radius — street-light masts < 3 m, sign posts < 1 m,
plates with the same sign code < 2 m, signal poles < 1.5 m, speed cameras < 10 m; tile objects drawn twice (two active GameObjects with
the same name under World: a placer run twice); road pieces of different ways lying on each other (parallel within 10°, centre lines
closer than half the mean half-width — more than 50 % of the width — over > 10 m, heights within 2.5 m). Per pair a line in
`S/runs/j3_<area>/dupes.txt`, shots `live_18_dupe_*.png`. (b) Norway-wide in the source data (`py/dupes.py`, `out/dupes_data.csv`).

**Game survey (13 areas):**

| Kind | placed | pairs closer than the radius | of them at the same spot (< 5 cm) | cause |
|---|---|---|---|---|
| Street-light masts (< 3 m) | 5 675 | 316 NVDB + NVDB, 1 filled + filled | 8 | two NVDB 87 points 0.5–3 m apart survive `LightPlacement.SameMast` (0.5 m): often an old and a newer registration of one lamp (ids 371193552 / 1026045372, Ålesund) or two heads of one double mast; the 40 m filler never doubled an NVDB mast |
| Sign posts (< 1 m) | 15 277 | 249 | 24 | two NVDB 96 points of one physical post 0.6–1 m apart (just over `SignPlacement.SamePost` 0.6 m), and posts at the same spot in two tiles / chunks |
| Plates with the same code (< 2 m) | 21 890 | 869 on one post, 275 on two posts | 885 | on one post mostly legitimate back-to-back plates (both directions) — but 3× "713" on one post (Ålesund 80706929-31) is a real triple; two posts at one spot carrying the same plate (Bergen 362.60 "60 km/h", posts 82537793 / 82537799, 0.00 m) = a duplicated post |
| Signal poles (< 1.5 m) | 1 911 | 215 | 127 | one NVDB plant's points (90) for several heads at one pole made into several poles, and a made-up plant (negative id) beside a registered one (Ålesund -963381534 / 831853308) |
| Speed cameras (< 10 m) | 1 | 0 | 0 | (few in the areas; Norway-wide NVDB 162: 5 pairs < 10 m of 233) |
| Tile objects drawn twice | — | 1 (`Signs Coarse(22,3397)` ×2, Ålesund) | — | the sign placer ran twice for one tile (re-stream / re-carve) without destroying the first |
| Roads on roads (> 50 % of the width, > 10 m) | — | 40 | — | 28 are a link merging into / diverging from its carriageway (expected, drawn as taper pieces); 12 unexplained: Ålesund trunk 25301428 / 789283349 over 612 m and 479666893 / 789283321-322 over 107–177 m (two mappings of Rv 658 by the tunnel), Bergen Fana trunk 179733428 / 195841973 over 122 m, Oslo service 24876016 / 1457452475 over 63 m, Oslo secondary 133801578 / 410093641, Trondheim primary 445395223 / 445395224, pedestrian pairs in Bergen and Oslo |

Not covered by the game survey: flagpoles (generated one per house, a duplicate is unlikely), pylons (scenery loads late; data
below), bridges (decks overlapping: see §8, 241 deck-on-deck hits).

**Norway-wide source data:** NVDB 87 light points: 684 605, pairs 0.5–3 m apart 255 413 — 242 774 in tunnels (not built by the game),
7 958 hanging / on walls, **4 681 on masts**; NVDB 96 plates with the same number and facing 0.6–2 m apart: **2 747**; NVDB 90 signal points
< 1.5 m: 10 566 (8 175 at one spot: several heads per pole); NVDB 162 speed cameras < 10 m: 5; OSM power poles of two different lines
< 3 m: **35 041** (30 785 on one shared vertex — two lines meeting at a tower, or two circuits on shared towers: the game builds a tower
for each line on the same spot).

Shots: `S/runs/j3_stav/live_18_dupe_street_light_0.png` (Stavanger, NVDB 589041167 / 824374601 0.5 m apart: two masts side by side),
`S/runs/j3_krs/live_18_dupe_road_1.png` (motorway link on the motorway at a merge — expected), sign plate shots in `j3_bergen`,
`j3_drammen`, `j3_trd`, `j3_oslo` (`live_18_dupe_sign_plate_same_code_*.png`).

**Proposed fixes (target after the fix phase: 0 unexplained pairs).**
- One dedupe rule at placement, a radius per kind, in each placer (not a post-pass): masts 3 m (keep the newer NVDB id or the one with a
  Lysmast; a double-arm mast is one mast with two arms), sign posts 1 m (merge plates onto one post, drop a plate whose code and facing
  already hang there), signal poles 1.5 m (one pole per position, all heads on it; a made-up plant never within 5 m of a registered one),
  power towers 3 m across lines (one tower carries both lines' conductors), speed cameras 10 m.
- Placers keyed by tile: before building a tile's objects, destroy the previous build of that key (the `Signs Coarse(22,3397)` ×2 case) —
  check `SignLayer.SetTile` / `LightLayer.SetTile` / scenery for the re-stream path.
- Roads: a merge allow-list (one of the pair a `*_link`, or ways sharing an end node); for the rest, drop the shorter of two ways that lie
  on each other over > 50 % of their width for > 20 m at one height (an OSM duplicate), log it; owner question below.
- Tests: the survey (`dupes.txt`) per area before / after with the same radii; EditMode tests on the cases above (Ålesund lamps, Bergen
  plates, Ålesund signal plant, one road pair).
- Question: OSM roads mapped twice (Ålesund Rv 658) — drop the duplicate in the game, or report it upstream (OSM) and keep both?

## 10. Owner decisions (2026-12-14)
1. **NVDB wins**: tube floors from NVDB 67's surveyed heights and portals from NVDB 69 where they exist; OSM only where
   NVDB has nothing (F1, F5).
2. **Underpasses (< 60 m, a road/railway/path above) as box culverts** with the upper road kept at its height; **lokk /
   cut-and-cover tunnels with a trough portal** sunk in a cut (F3, F4).
3. **Mines and private service tunnel systems: dropped** (not drawn); a dead-end track at a mine mouth ends at a simple
   portal in the hillside. Public road tunnels and their own service tunnels stay.
4. **building_passage: the road wins and the house goes** (as today) — F7 not wanted.
Defaults kept (owner did not object): fix order F1/F2 first; a road mapped twice in OSM → draw one, log the other;
one tower carrying two power lines is fine (dedupe poles of different lines within 3 m into one tower).
Also in the fix round (owner rules): 0 solids on drivable surfaces (§8), 0 unexplained near-duplicates (§9), and the
road flatness / bump surveys must not get worse. Timing: after the road-bump fix lands.

## 11. Fix round review (2026-12-14/15)

Done (uncommitted): F1 NVDB 67 floors (`NvdbTubes`, `Tunnels.ApplyNvdb`), F2 no portal inside a surveyed run, mines / private service
tube systems dropped (`Tunnels.DroppedTubes`), rails and paths over underpasses (RC7), piers off roads/rails/paths (`Bridges.MarkSpans`
+ `PierOn`), poles off roads + one tower for two lines (`PowerLines.OffRoads`, `SharedPole`), dedupe radii (masts 3 m, posts 1 m + same
plate once, signal poles 1.5 m, made-up pole 5 m), OSM roads mapped twice drawn once (`RoadNetwork.DuplicateWays`). Bake: `bake_nvdb.py`
keeps Z on type 67; test bundle `~/rally-bake/work-tunnels/data` (published data + nvdb67 with heights only), not published.

Game survey, 13 areas, HEAD 3059a11 (published bundle) → fix (work-tunnels bundle): crossings through a tube 119 → 91, ray along the
other road hits a tunnel collider 19 → 9, open m (top > natural ground) 7138 → 4867 (osloW/Stabekk 1516 → 942, Bjørvika 2495 → 1276),
floating ribbon m 305 → 130, mouth walls in the open 2137 → 1408, portals without rock in 60 m 237 → 195, portal car-ground steps > 5 cm
106 → 85, street-light pairs < 3 m 281 → 68, signal poles < 1.5 m 215 → 1, sign posts < 1 m 245 → 211, roads on roads 40 → 36; solids:
pier/abutment hits 53 → 52, trees on drivable ground 835 → 830 (no fix for trees). Profile / tyres / continuity (bumps places): unchanged
at Lillehammer, Hedmarken, Måbødalen, Eidfjord, Fv258; Oslo slightly better; E6 Moelv slightly worse (car |d2 5m| > 2 cm 33 256 → 33 360,
p99 9.78 → 9.90 cm), Lillehammer one portal step 6.90 → 7.54 m (not looked into).

Not done: F3 box-culvert and F4 trough meshes, F5 portal moved to NVDB 69, F6 12 % rule, deck rails on shared decks (S5), trees on car
parks (S6), buildings on roads (Buildings.cs: shared file, not edited), a simple portal at a dropped mine's mouth, browser shots.

## 12. Second fix round review (2026-12-15)

Survey base: commit 8bff1da + this round (scratchpad `tunnels/sync2.sh`), work-tunnels bundle, same 13 areas. Survey split: bridge hits on
a ground road are now "PIER inside the band" vs "abutment / rail within 0.5 m of the band edge" (py/game2.py).

| measure | 8bff1da | now |
|---|---|---|
| bridge PIER on a ground road (inside the band) | 23 | 24 |
| bridge abutment / rail at a ground road's band edge | 29 | 30 |
| sign posts < 1 m apart | 211 | **2** |
| street-light pairs < 3 m (re-survey after the post-setback dedupe) | 68 | **2** |
| signs standing on a road | 6 | 6 |
| signs overhead (2.2–3 m) | 6 | 5 |
| signals overhead (2.2–3 m) | 55 | 54 |
| trees on drivable ground | 830 | 830 |
| deck rails in a deck shoulder | 598 | 591 |
| roads on roads | 36 | 36 |
| E6 Moelv car p99 | 9.90 cm | 9.90 cm |
| Lillehammer continuity | unchanged | unchanged |

Cause of the sign-post pairs: posts were grouped by NVDB's raw point, but stand where the setback puts them; two points 1–3 m apart at
different distances from the road land on one shoulder spot. Fix: also group by the standing spot (`SignPlacement.PlaceSteps`).
Wide-plate setback (`ClearWidePlates`) and signal heads stepping away from the road (`SignalMesh`) did not move the sign / signal counts:
those hits are not explained yet (next: look at each hit's mesh part in the shots, the 0.35 m probe radius at the band edge).

Not done (left in the plan): trees on car parks / junction patches (needs the patches in the carve mask, CPU `CarveJob` and the compute
carve), deck rails on shared decks, roads on roads, piers (22 % of hits are piers inside the band), the E6 Moelv / Lillehammer regressions
of the last round (not looked into), F3 box culverts / F4 trough portals (not cheap).

## 13. Canyon at Ål review (2026-12-15)

Owner: "the train tunnels, and other tunnels are rendered wrong, eg 60.69710, 9.00057 looks like a canyon along the road".
Causes (grid probe of carved vs natural ground + carve segments, scratchpad `canyon/`):
1. A 9 m `tunnel=yes` service way (565118766) under Bergensbanen, DTM over it 0.9 m above its portals. RC7 kept the tube's crown 0.6 m
   under the track, so both portals sank ~3.5 m and Eiklesvegen and two service roads were graded down to them (cut faces 3–5 m, 150 m).
   Fix: `RoadNetwork.OpenUnderpasses` — a lone tube way < 60 m under a railway/path with ground over it < `Tunnels.UnderpassBank` (1.5 m)
   over its lower portal is drawn open (`Tunnels.Opened`, crossing at grade). Tracks on embankments and roads over (Nygård) unchanged.
2. A pit 90 m deep beside the road: the railway bed's kerbs blended lattice ground with 0 m where a coarse tile's road ground was not read
   (`RoadGround.HeightAt` answers 0). Fix: `RoadGround.HeightOrNaN` for the area build, `SmoothGround` bilinear over known corners only.
3. `RoadGraph.OutsideGround` read under the ground where it rises past a portal (194.4 vs 198.8 m here); clamped to the lowest sample.

Survey (work-tunnels bundle, HEAD 49e4e7b vs fix; `trench.txt` from the survey tool): approach trench m (ground roads 12–100 m from a
portal graded > 1.5 m under the natural ground) 13 areas + Ål 12 804 → 11 539, Ål spot 720 → **0**; deep carve cells (> 6 m) 17 267 → 17 007,
Ål 198 → 15; tube ways 323 → 312 (11 opened). No area got worse. The remaining trench metres are not 0: most are city ramps and roads
under decks where the DTM is above the road — the metric needs a filter before it can be a 0-gate (not done).
Tests: `TunnelTests.ShortTube_GroundRisingPastThePortal_PortalStaysOnItsGround`, `UnderpassUnderARailway_OnFlatGround_DrawnOpen_OnAnEmbankment_KeepsItsTube`,
`RoadTypeTests.RailwayBedBesideGroundNotReadYet_StaysOnTheKnownGround`. No data re-bake needed.

## 14. Lillehammer crossings review (2026-12-15)

Owner spots: pipe under the E6 (61.09189, 10.43352), E6 bridge "should be at road level" (61.11643, 10.44596), untagged crossing
"should get a bridge" (61.14674, 10.41354), piers in the road / two roads on top of each other (61.15621, 10.41110), Tromsa bru
blocked (61.45330, 10.18460), "strange tunnel element" at Circle K Ringebu (61.52920, 10.14504).
Causes and fixes (RoadNetwork, Bridges, BridgeMesh, RoadGraph, Tunnels):
1. Tube roof set from the over-road's natural ground; the trunk fit ran 1.5 m under it → `UnderpassCrowns` lifts the over-road's
   fitted samples to crown + UnderpassRoof (second fit, like ties). (A cap of tubes under tagged decks was tried and dropped:
   it pulled the Stabekk lid floor off NVDB's surveyed height.)
2. Deck split into 4 ways graded per way (KeepHeadroom on one way only) → `DeckChain` grades end-to-end bridge ways as one deck.
3. Shallow crossings: headroom reach now covers the deck's own width (`UnderPasses(..., selfHalf)`, decks only); pier walls turn
   parallel to the road under the span (`Bridges.PierAxis/PierLength`, `RoadSample.PierAxis`, drawn by BridgeMesh); pier test
   uses the drawn width; untagged spans (water, DryCore) now avoid roads under them too.
4. Overlapping decks: kerbs/rails skipped where they stand on another road at its height (BridgeMesh `OnOtherRoad`).
5. `tunnel=covered` → open road (Tunnels.KindOf).
6. `DryCore` (untagged road over a road where the ground has banks ≥ 3 m within 80 m) — fires in the test, not at spot 3: the
   region's road ground there is smoothed (banks 2.5 m over 80 m; the 1 m DTM shows 5–6 m). Open: needs the fine DTM.
Per-crossing check (scratchpad `pipe/tools/PreviewTunnels.cs` CrossAudit → cross.txt): every road–road crossing without a junction
node within 25 m classified from tags/layers/DTM banks: MISSING_SEP, CROWN, LOW_HEADROOM, GRADE_STEP, UNSUPPORTED_SEP; plus
ROAD_ON_ROAD (surfaces 0.3 m–headroom apart over each other's band), PIER_ON_ROAD, BLOCKED_BY_BRIDGE (physics overlap of the
Bridges colliders in the drive space), deck_steps. Not covered: road–rail/path/stream crossings.
Small area (4 runs, R 3 km, ~10×10 km round Lillehammer, live bundle), HEAD c341718 → fix: CROWN 4 → 0, ROAD_ON_ROAD 7 → 5,
deck step 3.5 m (Mesna) → gone, MISSING_SEP 2 → 2 (a tube under a tagged deck at 61.1300, 10.4449: open),
GRADE_STEP 2 / UNSUPPORTED_SEP 1 unchanged (spot 3). Tromsa bru BLOCKED_BY_BRIDGE 13 → 0. Ringebu tube in the open 20 m → 0.
The 13-area run with the crossing check is not done yet. No data re-bake needed.
Tests: TunnelTests `BridgeSplitIntoWays_OverARoad_IsOneDeck_NoStepAtTheJoints`, `Underpass_UnderATrunkFittedUnderItsHump_RoadStaysOverTheCrown`,
`UntaggedRoadOverARoad_GroundShowsTheBanks_GetsADeck_FlatGroundStaysAtGrade`, `BridgeOverARoadAtAShallowAngle_HeadroomOverTheWholeOverlap_NoPierOnTheRoad`,
covered in `TunnelTags_…`; BridgeTests `OverlappingDecks_NoRailOrKerbOnTheOtherDecksLanes`. EditMode: World 556/556 after the last change
(full suite 1277/1278 before it; the one failure, Stabekklokket, fixed by that change).

## 15. Crossings round 2 review (2026-12-16)

Clone synced to the shared tree (median pairs, river, precipitation, red X). Full EditMode suite: 1316/1316 (Stabekklokket passes).
1. Spot 3 (61.14674, 10.41354): no code fix. The bundle holds the E6's old temporary way 1382270815; current OSM has rebuilt the
   E6 there and this crossing no longer exists. The network's ground is the coarse 8 m DTM (fine DTM would make networks depend on
   load order), where the banks are only ~2.5 m. Needs an OSM re-bake.
2. Industrigata (`tunnel=yes`) under Rv 213's `bridge=yes` decks: a short tube under a tagged deck is drawn open
   (`OpenUnderpasses` / `UnderADeck`), the deck keeps its headroom over it. MISSING_SEP there 2 → 0, the decks' BLOCKED 8 → 0.
3. Check now covers road–rail/tram/path/stream crossings (cross_other.txt): DECK_LOW_OVER_RAIL / _PATH, ROAD_IN_STREAM. Fix found by
   it: decks keep headroom over railways (not trams) in `UnderPasses`.
4. `building=roof` → `Buildings.Canopy`: flat slab on posts (min_height or 4.6 m clear), posts off road bands, posts solid,
   no footprint ring (the car is not pushed out from under it).
5. Also: a dead-end way's loose end on another road ties up to `TieEndStep` 3 m (driveway at 61.0993, 10.5030: ROAD_ON_ROAD gone);
   no abutment wall at a run cut inside a deck (`BridgeMesh` `Cut`, the wall across the E6 at 61.1564, 10.4109); pier walls ≤ 1.5 × foot.
Small area (live, R 3 km × 4): only the spot-3 cluster (7 lines, one local road vs the old E6 alignment) and 1 ROAD_IN_STREAM
(61.161271, 10.409610, a driveway 2.1 m under the DTM by a ditch; not triaged) remain.
13 areas + Ål (work-tunnels bundle), HEAD c341718 vs shared tree (incl. other agents' work): BLOCKED_BY_BRIDGE 231 → 41,
CROWN 68 → 24, ROAD_ON_ROAD 129 → 101, PIER_ON_ROAD 10 → 7, MISSING_SEP 21 → 20, LOW_HEADROOM 8 → 7, DECK_LOW_OVER_PATH 32 → 24,
deck_steps 363 → 221, approach trench 11 624 → 10 987 m; GRADE_STEP 11 → 12, ROAD_IN_STREAM 7 → 7, UNSUPPORTED_SEP 4 → 4.
DECK_LOW_OVER_RAIL 197 → 3 is not comparable (the before run counted trams). deep_carve_cells 16 692 → 17 694 is run-to-run noise
plus others' work: Trondheim gave 576 and 890 for the same HEAD code; Kristiansand HEAD+my patch 3 841 vs HEAD 3 837.
