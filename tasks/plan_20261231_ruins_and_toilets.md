# Ruins, fortresses and the architects' rest stops on the tourist routes

_Started 2026-12-31. Owner, 2026-12-30: "add the famous turist toilets using an accurate render at the right place" and "famous ruins and fortresses . Ruins in maridalen, steinvikholmen , kongssvinger etc"._

## Group 1

| Place | OSM | Before | Now |
|---|---|---|---|
| Margaretakirken, Maridalen | w122080486 | nothing | the ruin: west wall and half the south wall about 4 m, the rest low |
| Steinvikholm slott | w342256673-79 | seven ordinary houses | two round towers with cone roofs, thick walls, the yard |
| Kongsvinger festning | w546540370, w603995208, six houses | houses without walls | the star of ramparts, the outer wall, houses in their own colours |
| Ureddplassen, Fv17 | w653077898 | an ordinary house | the concrete wave over frosted glass, terrace, marble benches, steps, memorial |

## Groups 2 and 3

| Place | OSM | Before | Now |
|---|---|---|---|
| Gulldassen, Ersfjordstranda | w560389190 | ordinary house | golden leaning triangle, 5.5 m |
| Hellåga, Fv17 | w598500283 | ordinary house | concrete wave under glass shingles, 9.6 m long, 3.3 m high |
| Flotane, Aurlandsfjellet | w701442050 | ordinary house | tilted concrete box, mirror glass to the south |
| Akkarvikodden, Lofoten | w199080264 | ordinary house | rusted steel, two peaks |
| Strømbu, Rondane | w932596388, w932592042 | two ordinary houses | concrete drum, terrace, turf slope |
| Tautra kloster | w342251858-61 | four ordinary houses | thick ragged walls |
| Lysekloster | w914439696-706, w1040823133 | not drawn | low walls, the cloister's arcade |

Not built: Hovedøya (only across the water), the new service building at Ersfjordstranda (2026, not in our map extract), Hereiane, Stegastein's toilet, Tyrvefjøra, Skjervsfossen, Selvika, Bukkekjerka (no
photo of the building looked at yet).

## How it is built

- Records in `LandmarkTable.Ruins.cs`; shapes in `Buildings.Landmark.Ruins.cs`: `LandmarkRuin` (a free-standing broken wall with doorways), `LandmarkSweep` (a bent plate with a glass room),
  `LandmarkPaving`, `LandmarkPad` (levelled ground), `LandmarkWall.Hold` (a rampart nobody measured for us: level with the ground it holds).
- Heights: Ureddplassen from Kartverket's DOM/DTM on this machine. The other three are outside the surface models kept here: published measures and photos, marked est. in `Src`.
- `LandmarkBody` (flat faces between corners) for the toilets, in `LandmarkTable.RestStops.cs`.
- No picture, model or file was fetched into the project.

## Photos compared with (looked at on the page, nothing kept)

- Margaretakirken: commons.wikimedia.org/wiki/File:Margaretakirken_Maridalen_Nordmarka_Oslo_Norway_(2022.06.12).jpg, File:Margaretakirken,_Maridalen_1.JPG
- Steinvikholm: commons.wikimedia.org/wiki/File:Steinvikholm_slottIMG_5980.jpg (from Steinvik), File:Steinvikholm_grunnplan.jpg (plan)
- Kongsvinger: commons.wikimedia.org/wiki/File:Kongsvinger_festning_arsenal.JPG, File:Kongsvinger_festning_provianthus.JPG, File:Kongsvinger_festning_IMG_8399.jpg
- Ureddplassen: nasjonaleturistveger.no (Helgelandskysten, Ureddplassen), hza.no/uredd
- Toilets: the architects' pages and the stops' own pages on nasjonaleturistveger.no (Ersfjordstranda, Hellåga, Flotane, Akkarvikodden, Strømbu)
- Tautra, Lysekloster: no.wikipedia.org/wiki/Tautra_kloster, /Lyse_kloster

## Review

- [x] 11 places, each seen in the game from the ground and from the air beside its photo (31 December, WebGL 2 look; not in the web build, not on a phone, not in WebGPU).
- [x] Tests: `RuinTests` (clear of the track and of the lay-by at Ureddplassen, walls solid, ramparts level with the ground inside, sizes, no tree or verge plant in a ruin), `LandmarkTests`.
- Mesh, all levels of detail: Lysekloster 169 KB, Tautra 119, Margaretakirken 64, Steinvikholm 58, Ureddplassen 39, Kongsvinger 31, Strømbu 27, Hellåga 23, Gulldassen 14, Akkarvikodden 4, Flotane 3; near by 22 to 1,632 triangles, far
  away 10 to 510. They are drawn with the houses' material and only while their tile is loaded; the quality ladder treats them as every other landmark.
- Heights est. at Margaretakirken, Steinvikholm, Kongsvinger, Tautra, Lysekloster, Gulldassen, Akkarvikodden.
- Margaretakirken's choir ends 1 m further west than OSM's outline: the track beside it is drawn wider than it is.
- [x] Kongsvinger: the arsenal with its hipped roof (`KongsvingerArsenal`; the yard's side est.).
- [ ] Kongsvinger: its ramparts are hard to see from the car park. The upper wall's passage is lower than the raised path in front of it.
- [x] Tautra: smaller stones.
- [x] Every wall's foot under the ground as it is drawn far away (`LandmarkSpec.Deep`, test `EveryFootIsUnderTheDrawnGround`).
- [ ] Ureddplassen: the steps to the shore.
- [x] Ramparts of Fredriksten and Vardøhus with measured heights (`bake/measure_landmarks.py --walls`), Munkholmen by `LandmarkWall.Hold`: a commit of its own; before and after looked at beside the photos on no.wikipedia.
- [ ] Hovedøya, Oscarsborg, Fredrikstad, Karljohansvern, Bukkekjerka, Selvika, Tyrvefjøra, Skjervsfossen, Hereiane, Stegastein's toilet.
