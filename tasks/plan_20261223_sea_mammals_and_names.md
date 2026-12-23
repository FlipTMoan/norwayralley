# Names on the animals, and whales and seals in the sea (2026-12-23)

Owner 2026-12-23: "the user should be able to click on birds and mammals and see their name. Also add whales, and orcas etc".

## A. Click an animal, see its name

- [x] `Core/AnimalPick.cs`: `IAnimalNames.Offer(AnimalPick)`, the one interface of every animal layer; the pick keeps the candidates near the
  clicked point and gives the best one that is in sight. Score: pixels outside the animal's outline / reach + metres / 300, so the nearer animal wins
  unless the click is clearly on the farther one. Reach: 4.5 % of the screen's shorter side with the mouse, 11 % with a finger.
- [x] `Core/ClickTap.cs` (pure): a click is a press on the view (not on a button, menu or popup) let go within 0.4 s and less than 1.5 % (finger
  4 %) of the shorter side away. A drag stays the camera's, a held finger a pedal's. One slot per finger.
- [x] Layers: birds (`BirdLayer.Names.cs`: asked by posing the birds once more, no list kept per frame), trout, actors
  (`Actors/AnimalNames.cs`: names of the mammals), later the sea mammals.
- [x] In sight: heights along the line (hills), houses (`TileWorld.ClearView`), more than 30 m of wood in the way.
- [x] Label: `HudController.ShowAnimal`, 4 s with a fade, follows the animal, dark chip with white text; a new click replaces it; nothing per frame
  while none shows. Not in the menu, not while a popup pauses the game.
- [x] Bird names: `BirdNames.Of` of the species work (worktree birds5) is joined in the one line `BirdLayer.NamesOf`.
- [x] Tests, Help line, docs, web check with a synthetic click and a tap, desktop and phone size.

## B. Sea mammals

Numbers from general knowledge (Norwegian field guides, whale watching practice), not from a data set. **They are chosen, not counted.** Real densities
would mean almost never seeing one from a road, so rates are set for a drive: about one sighting in 10-20 minutes along the right coast in the right
season, porpoises and seals more often, the rare ones once in some hours.

| Species | Where | Months | From the shore (first plan) | Group |
|---|---|---|---|---|
| spekkhogger, killer whale | whole coast rarely; fjords of northern Troms after herring | all year; Oct-Jan in the north | 150 m | 3-9, 1-2 tall male fins |
| knølhval, humpback | northern Troms fjords; Vesterålen to Finnmark | Oct-Jan; few in summer | 200 m | 1-3 |
| vågehval, minke | whole coast north of Stad, fewer south | May-Sep | 200 m | 1 |
| spermhval, sperm whale | off Andenes and Vesterålen | all year, most May-Sep | 900 m | 1 |
| finnhval, fin whale | outer coast, Vesterålen to Finnmark | Jun-Sep, Nov-Jan | 700 m | 1-2 |
| grindhval, pilot whale | outer coast from Møre north | Jul-Nov | 300 m | 6-12 |
| nise, harbour porpoise | everywhere, fjords too | all year | 60 m | 1-3 |
| kvitnos, white-beaked dolphin | outer coast from Stad north | all year, most in summer | 200 m | 4-8 |
| steinkobbe, harbour seal | whole coast, sheltered | all year | hauled out on skerries, heads in the water | 1-6 |
| havert, grey seal | outer coast, Rogaland to Finnmark | all year | outer skerries | 1-5 |

- [x] `World/SeaMammals/SeaMammalRules.cs` (pure): a visit per 1 km cell, species and 10 min slot of the scene's clock, seeded; the course, the members,
  the surfacings (blow, roll, fluke, breach) all functions of the clock, so a room sees the same.
- [x] Kept off: lakes (the sea only), shallow shores (the distance above), ferry lines 250 m, harbours 250 m, bridges 80 m. The game knows no sea
  depth, the distance to land stands for it. None at wind over 11 m/s.
- [x] `SeaMammalMesh.cs` (code, near a few hundred triangles, far under 100), `SeaMammalLayer.cs` with the boats' instanced material; blow and foam as
  flecks in one small mesh each. The water shader is not touched.
- [x] Device: reach and members by the QUALITY ladder and the phone budget; no cell work inland (no sea near: one check a second).
- [x] `&whales=0` / `&whales=N`. Names through part A's interface. No sound (later: the blow).
- [x] Tests, pictures, Help, docs.
- [ ] Frame time in the browser at the coast and inland on a quiet machine (`&bench` with `&whales=0`, 1 and 30).
- [ ] Pictures of killer whales, humpbacks' flukes and seals on a skerry in the web build.

### Rates as chosen (2026-12-23)

Counted by a simulated drive at 60 km/h along a straight coast, 30 m from the shore (`SeaMammalRules.Rate`), sightings an hour:

| Place, month | Whales and dolphins | Porpoises | Seals in the water |
|---|---|---|---|
| Skjervøy, December | 7.3 (killer whales 3.3, humpbacks 3.6) | 0.9 | 1.4 |
| Andenes, July | 6.7 (sperm whales 4.7) | 0.9 | 1.4 |
| Andenes, December | 3.9 | 0.9 | 1.4 |
| Atlanterhavsveien, July | 1.4 | 0.9 | 1.4 |
| Bergen, March | 0.1 | 0.9 | 1.4 |

A real coast has fewer: bays, islands and ferry lines take cells away. The blow is drawn a third higher than real, and an animal up to 1.7 times larger from 100 body
lengths away (first web pictures 2026-12-23: ten animals drawn, none to be seen; a whale of 8 m at 600 m is 7 pixels long and half a pixel high).
The distances to the shore in the table above became smaller for the same reason: killer whale 90 m, humpback, minke and dolphin 110 m, pilot
whale 140 m, fin whale 350 m, sperm whale 450 m (really far out at sea), porpoise 45 m, seals 30-35 m.

## Review (2026-12-23)

- EditMode suite 1922: 1919 passed, 0 failed, 3 skipped (before the last change, to the flecks of the blow).
- **To see in the next web build:** the flecks of the blow and the spray were black from the shaded side; they are small closed solids lit from above now. Checked in a render
  outside Unity only.
- Web build in headless Chrome, WebGL 2: clicks named gulls, fieldfares, a raven, wolves (driver's seat, 103 m) and pilot whales (95-131 m); a drag and a
  long press named nothing. Phone size: taps named birds while another finger held GAS, and the car kept its throttle.
- Found there: Chrome gives one tap after another the same finger id, so a tap is told by the time it began; an animal behind a low crest did not answer
  although its back showed; whales at their true size could not be seen from the road.
- Cost of the sea mammals outside Unity: 0.1 us a frame inland, 1-3 us at the coast, no garbage. **Frame time in the browser is not measured:** other
  jobs held the machine at 7-17 fps with and without them.
- Not checked: a real phone, Safari, a friends room, a ferry, killer whales and seals in a web picture.
