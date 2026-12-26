# Which trees stand where: sources for World/TreeHabitat (2026-12-26)

Owner: "Work out more common tree and vegetation types in Norway. Render them in characteristic ways and include them accordingly in the right biotipes."
Plan: `tasks/plan_20261226_vegetation_types.md`, group 1. Read through web searches on 26 December 2026 (search summaries of the pages below, the pages themselves not opened one by one).
The ranges are the sources'. The shares inside a range are ESTIMATES (no count was found or used); a survey against the forest inventory is still to be done.

| Kind | What the sources say | Source |
|---|---|---|
| Silver birch | Lowland of southern Norway north to Trøndelag, to about 900 m; scattered in Saltdal and Pasvik; missing on the west coast | nibio.no (Bjørk), snl.no/hengebjørk |
| Downy birch | The whole country, dry or moist wood and bog; the leading tree of mountain birch woods and of the broadleaf woods in the west and north | snl.no/bjørk, snl.no/boreal_lauvskog |
| Aspen | The whole country to Gamvik; to 1200 m in the south; many on dry slopes; gold, red in strong sun | snl.no/osp; colours: mn.uio.no (Høstfarger) |
| Rowan | The whole country, to 1500 m in Hemsedal and 500 m in the north; red in autumn | snl.no/rogn; mn.uio.no |
| Goat willow | The whole country but the northernmost and inland Finnmark; to almost 1200 m in the south | snl.no/selje, nibio.no (Selje) |
| Grey alder | River banks, flood plains, unstable slopes; the whole country but the warmest woods of Sørlandet and the far north of Finnmark; to 1100 m; drops its leaves green | snl.no/gråor, nibio.no (Or, Oreskog); mn.uio.no |
| Oak | Oslofjord to Nordmøre along the coast (Smøla), inland to Ringsaker; needs about 12.6 °C June to September, so south and west slopes; a belt of oak woods from Grimstad towards Rogaland below 150 m; brown in autumn | snl.no/eik, nibio.no (Eik), snl.no/Den_nemorale_løvskogssonen |
| Ash | The coast north to Sogn og Fjordane, scattered to Trøndelag; inland to Mjøsa and Randsfjorden; ash dieback in the whole range since 2008 | nibio.no (Ask) |
| Maple | Wild from Lista to the Swedish border, north to Alvdal and Fåberg; spreading in the west; red to yellow in autumn. Planted further north: see below | nibio.no (Lønn), snl.no/spisslønn |
| Spruce | Østlandet, Trøndelag and Helgeland; Voss in the west, planted elsewhere there; very few north of the Arctic Circle. WHERE it stands is SR16's; the rule only changes its form | nibio.no (Gran), snl.no/gran |
| Pine | All counties; its limit about 1000 m in the east, 400-500 m in the west, 300-400 m in the north. WHERE it stands is SR16's | snl.no/furu |

Checked by a second round of searches (summaries again):
- Low pines on the outer west coast: "often poor, small-grown and sparse" there, richer in valleys and on slopes (Miljødirektoratet report M750 on coastal pine woods). That they are twisted: general knowledge.
- Maple by houses: planted, and gone wild in places, in the west and round Trondheim, common in avenues (snl.no/spisslønn). North of that the tree of gardens is sycamore (platanlønn), gone wild
  north to Troms (Statsforvalteren's fact sheets); in the game the maple stands for both, by houses to about 67-68 degrees north.
From general knowledge still, NO source found: the narrow mountain form of spruce, less aspen on wet ground, more rowan by houses.
Not yet in: black alder (coast to Trøndelag, seldom over 300 m), hazel (to 500-600 m, coast to Steigen), elm (to Beiarn), lime, beech, bird cherry, sitka, larch: groups 2 to 4.
Maps: `TreeHabitat` on the climate grid with real heights, one per kind (plantkinds-runs/map/maps.jpg).

# Group 2: low plants of woods, heaths and bogs (World/GroundHabitat, rule and tests only, not in the game)

The plants are drawn already (verge layer: heather, crowberry, bilberry, lichen, fern, juniper, willow, dwarf birch, cotton grass). What is wrong is where: `VergeRules.Floor` goes by the forest map's
species alone (35 % reindeer lichen in every pine wood) and open heath has no plants beyond 12 m from the road. Read as search summaries, not page by page; the shares are ESTIMATES.

| Plant | What the sources say | Source |
|---|---|---|
| Reindeer lichens | Poor ground in the mountains and in open conifer woods, pine above all; also strong in the coast heath. Plants of lichen pine woods lean to the inland and the east (said of their fungi) | snl.no/reinlav; NINA report 1042 |
| Bilberry | The commonest forest type of Norway, 23 % of the forest; spruce leads it, pine and downy birch outside the spruce's range | snl.no/blåbærskog |
| Heather, coast heath | A belt along the coast from Hvaler to Lofoten, most in the outermost section (O3); needs grazing and burning | NIBIO (kudos.dfo.no), Geonorge product sheet |
| Dwarf birch | Most of the country, on bogs in the lowland and on firm ground in the mountains; less common outermost on the south-west coast; also in the willow thickets | snl.no/dvergbjørk, snl.no/Planteliv_i_Norge |

No source found, general knowledge: height limits of bilberry, crowberry, juniper and willow; crowberry's larger share in the north; heather 300 m as the coast heath's upper limit.

# Mountain heath down to the shore in the north (World/HeathLine)

Owner, 26 December 2026: "Note that in the north the alpine flora goes down to sealevel, not so many flowers and lush grass".

What the data on this machine says, on the low ground (under the latitude's tree line - 100 m) round the places named for it:

| Place | Wood (SR16) within 6 km | Climate zone at the shore | Share of heath, 0-1 |
|---|---|---|---|
| Nordkapp, Honningsvåg, Hamningberg, Vardø | 0 % | north boreal | 1.00 |
| Berlevåg, Kjøllefjord, Sørøya | 1-2 % | north boreal (Hasvik: middle) | 1.00 |
| Lofoten outer end (Reine) | 5 % | middle boreal | 0.71 |
| Andøya | 3-11 % | middle boreal | 0.53-0.59 |
| Kvaløya, outer side | 4 % | middle boreal | 0.48 |
| Værøy | 1 % | south boreal | 0.38 |
| Senja, outer side (five places) | 23-31 % | middle and north boreal | 0.00-0.02 |
| Tromsø, Lakselv, Tana valley, Alta | 31-40 % | middle / north boreal | 0.00-0.04 |
| Inner Lyngen, Målselv, Karasjok, Bardu | 63-80 % | middle boreal | 0.00 |
| Jæren, Lista, Smøla, Hitra, Dovre, Bergen | - | - | 0 (the grid starts at 65.7 N) |

- The climate zones alone do NOT give it: Artsdatabanken's grid has no alpine zone at sea level in Finnmark; Vardø and the Tana valley are both north boreal. The wood tells them apart.
- Senja's outer side was expected to be partly heath; the forest map has birch wood down to its bays, so it stays green up to the tree line. To be looked at by someone who knows the place.
- The weights of the zones (north 1, middle 0.45, south 0.2) and the plants' shares are ESTIMATES.

Sources (search summaries, pages not opened one by one): crowberry heath is monitored as a habitat on Kvaløya by Hammerfest (NINA report 210); Varangerhalvøya partly in a low arctic climate, some 70 % of the national
park bare stone (snl.no/Varangerhalvøya_nasjonalpark, visitnorway.com); the tree line in Finnmark is diffuse (forest survey, core.ac.uk/285987259). No page found that says in so many words that mountain plants reach the
shore, or which: the owner's word. No map of lime in the game, so the mountain avens stands a little everywhere, not on Varanger, Porsanger and Magerøya in particular. Not drawn: cloudberry, purple saxifrage.

The game's own rules counted along 2.4 km of road side on open ground at each place, 15 July (plantkinds-runs/north/survey.sh; not a picture, not a frame time):

| | Grass, first 6 m | Flowers a m2 | Heath plants beyond the mown strip | Plants a metre of road side | Ground drawn as heath | 16 m cells by water with trees no map has |
|---|---|---|---|---|---|---|
| Gamvik (71.07198, 28.24512), before | 56 cm | 0.03 | 0 % | 21 | 0 % | 34 %, 11.7 m tall |
| Gamvik, after | 21 cm | 0.01 | 57 % | 6 | 90 % | 0 (gardens 4 %, 3.2 m) |
| Nine other places of the Finnmark coast, after | 21 cm | 0.00-0.02 | 54-57 % | 6 | 90 % | 0 (gardens 4-5 %, 3.2 m) |
| Reine, after | 41 cm | 0.02 | 37 % | 10 | 67 % | 0 |
| Andenes / Bleik / Kvaløya, after | 48 / 55 / 55 cm | 0.03 | 23 / 4 / 6 % | 12 / 19 / 18 | 49 / 15 / 20 % | 0 / 7 / 9 % |
| Tromsø, Målselv, Bardu, Bodø, Senja | as before | | | | | |
| Alta, Tana, Karasjok, Lyngen, Lakselv | 36 -> 56 cm | 0.00 -> 0.04-0.06 | 0 | 8-9 -> 21 | as before | as before |
| Jæren, Lista, Bergen, Smøla, Hitra, Dovre, Dombås | the same in every column | | | | | |

- The trees in the owner's picture from Gamvik: no map has them (SR16 has no wood within 3 km). `LandcoverSplat.OutsideTrees` makes up groves by houses, shores and woods wherever the ground is 250 m under the
  tree line, a quarter of them spruce and pine. On the heath there are none now, but a few low birches by houses. North of Saltfjellet it makes up no spruce any more, and pine only beside a wood.
- Alta, Tana and the other inner places get MORE plants than now: they had the dry, thin verge of Gudbrandsdalen, by their climate section. As many as Tromsø has.
