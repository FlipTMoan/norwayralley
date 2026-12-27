# Akershus slott og festning, and the Royal Palace, as the real places

_Started 2026-12-27. Owner, 2026-12-26: "Castle in oslo need to be more realistic". Seen from the car: Akershusstranda, Kongens gate, Myntgata, Rådhusplassen, across the harbour; for the
palace Karl Johans gate, Henrik Ibsens gate, Parkveien, Wergelandsveien._

## What was wrong (before, largest first)

Akershus
1. The ramparts stood 7 m over the ground on both sides of their line. The real ones hold the ground behind them: outside 5–15 m high, inside level with the grass. On the cliff over
   Akershusstranda they rose as dark slabs over the castle.
2. The castle was plain house walls: no windows, no brick, no stone. Real: rough stone below, worn ochre plaster and brick above, small windows, tall arched ones in the south wing.
3. The two spires: boxes with a pyramid. Real: a green copper spire (Romerikstårnet, north) and a pale lantern with a lead spire (Blåtårnet, south), 55 m over the sea.
4. The north wing's crow-stepped brick gables with the round window: a plain gable.
5. The terrain under the castle was levelled in a circle of 59 m (the house pad), out over the ramparts and the cliff.
6. Munks tårn (round, green cone) and Det dobbelte batteri (stone, timber-framed storey, red tiles) were ordinary houses.
- The brief's "stump of Vågehals": the tower was torn down in the 1600s, only its foundation is marked in the courtyard (no.wikipedia). Not visible from any road; not built.

The palace
1. Windows only in the lowest 8 m: the two main storeys were blank. 2. No portico base, cornice, string course. 3. Hipped roofs; real: flat behind a parapet. 4. Slottsplassen empty: no
monument, stairs, balustrade.

## How it is built

- `LandmarkSpec.Asl`: heights in metres above the sea, read in Kartverket's 1 m DOM/DTM (raw/dom1, raw/dtm2 on this machine, CC BY 4.0). The plan stays OSM's (`LandmarkTable.Osm.g.cs`).
- `LandmarkTable.Fortress.cs`, `LandmarkTable.Palace.cs` (records), `LandmarkTable.Akershus.g.cs` (ramparts: foot and crown per point, `bake/measure_landmarks.py --walls`),
  `Buildings.Landmark.Masonry.cs` (stone and plaster walls, stepped gables, turned caps and spires, single windows, ramparts), Rally/House facade use 4 (rough stone, worn plaster).
- Spires, windows and colours: refs 04–06 and 15–16 (`~/rally-bake/raw/landmark-refs`, reference only). Refs 05 and 06 were fitted with a camera to eight measured corners of the castle; the
  spires' heights from the two agree within 0.6 m.
- Estimated, no photo: the windows of the castle's north, north-east and east walls; the bays of the palace's ends, court side and wings; the flagpole's height.

## Review (2026-12-27)

- [x] Akershus: ramparts, castle, spires, Munks tårn, Det dobbelte batteri. 422 KB for all levels of detail (370 before), 4 meshes instead of 2.
- [x] The palace and Slottsplassen. 171 KB (59 before), 2 meshes instead of 1.
- [x] Checked in the web build (WebGL 2): the roads round the fortress, both gates driven through, phone size, the square driven over, the monument driven into. Not seen in WebGPU.
- The gates: a measured wall opens wherever any of its body, from the leaning foot to the back of the crown, would stand on a carriageway (`Buildings.OpenAtRoads`).
- A long landmark's ground is levelled along it (Stortinget, Rådhuset, Nidarosdomen, Vikingskipet, Ishavskatedralen looked at). Ordinary houses and stave churches still get a circle.
- [ ] The main gate's road dives 4 m between the bridge and the passage (OSM 131444633): the road code's, older than this work.
- [x] The stones on a wall gave way to a plain grey 40–70 m away, and one could see where: they now stay until a stone is two pixels, the joints fading first.
- [ ] Slottsplassen: the ways over it are a little warmer in colour than the square, and where the way bends round its lower end a fold in the ground shows. The road's gravel and the ground's are two
  textures; one square drawn whole needs `RibbonMesh.Areas` to draw an area that reaches past its tile.
- [ ] Skarpenords kruttårn and the other old houses inside are still ordinary houses.
- Cost of Rally/House with the old masonry in it, measured on a GTX 1060 (OpenGL, 24 walls over a 2532 x 1170 picture, median of 10): an ordinary boarded house 150.5 -> 153.1 ms, a rendered block 148.2 ->
  150.2 ms, so 1.4-1.7 % more for every house wall; the stones further out add nothing to that. An old stone wall costs 147.5 ms, no more than a house. Not measured on a phone.
- The stairs on Slottsplassen are solid; seen only in the test, no car has driven into them or down them.
