# Names on the animals, and whales and seals in the sea (2026-12-23)

Owner 2026-12-23: "the user should be able to click on birds and mammals and see their name. Also add whales, and orcas etc".

## A. Click an animal, see its name

- [ ] `Core/AnimalPick.cs`: `IAnimalNames.Offer(AnimalPick)`, the one interface of every animal layer; the pick keeps the candidates near the
  clicked point and gives the best one that is in sight. Score: pixels outside the animal's outline / reach + metres / 300, so the nearer animal wins
  unless the click is clearly on the farther one. Reach: 4.5 % of the screen's shorter side with the mouse, 11 % with a finger.
- [ ] `Core/ClickTap.cs` (pure): a click is a press on the view (not on a button, menu or popup) let go within 0.4 s and less than 1.5 % (finger
  4 %) of the shorter side away. A drag stays the camera's, a held finger a pedal's. One slot per finger.
- [ ] Layers: birds (`BirdLayer.Names.cs`: asked by posing the birds once more, no list kept per frame), trout, actors
  (`Actors/AnimalNames.cs`: names of the mammals), later the sea mammals.
- [ ] In sight: heights along the line (hills), houses (`TileWorld.ClearView`), more than 30 m of wood in the way.
- [ ] Label: `HudController.ShowAnimal`, 4 s with a fade, follows the animal, dark chip with white text; a new click replaces it; nothing per frame
  while none shows. Not in the menu, not while a popup pauses the game.
- [ ] Bird names: `BirdNames.Of` of the species work (worktree birds5) is joined in the one line `BirdLayer.NamesOf`.
- [ ] Tests, Help line, docs, web check with a synthetic click and a tap, desktop and phone size.

## B. Sea mammals

Numbers from general knowledge (Norwegian field guides, whale watching practice), not from a data set. **They are chosen, not counted.** Real densities
would mean almost never seeing one from a road, so rates are set for a drive: about one sighting in 10-20 minutes along the right coast in the right
season, porpoises and seals more often, the rare ones once in some hours.

| Species | Where | Months | From the shore | Group |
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

- [ ] `World/SeaMammals/SeaMammalRules.cs` (pure): a visit per 1 km cell, species and 10 min slot of the scene's clock, seeded; the course, the members,
  the surfacings (blow, roll, fluke, breach) all functions of the clock, so a room sees the same.
- [ ] Kept off: lakes (the sea only), shallow shores (the distance above), ferry lines 250 m, harbours 250 m, bridges 80 m. The game knows no sea
  depth, the distance to land stands for it. None at wind over 11 m/s.
- [ ] `SeaMammalMesh.cs` (code, near a few hundred triangles, far under 100), `SeaMammalLayer.cs` with the boats' instanced material; blow and foam as
  flecks in one small mesh each. The water shader is not touched.
- [ ] Device: reach and members by the QUALITY ladder and the phone budget; no cell work inland (no sea near: one check a second).
- [ ] `&whales=0` / `&whales=N`. Names through part A's interface. No sound (later: the blow).
- [ ] Tests, pictures, Help, docs, frame time.
