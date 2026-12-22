# Plan 2026-12-21 — Unity: petrol stations and shop signs from OSM

Owner (2026-12-21): "Get information about shops and gas stations and render those accordingly."
Extends `plan_20261122_ferries_fuel.md` Phase F3 (scenery part; the fuel gauge stays there, not started).

## Data (counted in the 2026-12-08 Geofabrik extract, `~/rally-bake/raw/osm/norway-latest.osm.pbf`)

| What | Nodes | Areas (ways / relations) | Named |
|---|---|---|---|
| `amenity=fuel` | 2 219 | 166 (132 of them tagged `building`) | 2 040 nodes |
| `amenity=charging_station` | 2 839 | 58 | — |
| `shop=*` | 21 704 | 1 713 (1 351 are building outlines) | 20 735 nodes, 1 386 areas |

Top shop values: supermarket 4 042, clothes 1 691, hairdresser 1 433, car_repair 1 116, car 926, trade 754, kiosk 598,
convenience 576, bakery 488, mall 463. Mapped forecourt canopies (`building=roof`) are drawn already (Buildings.Canopy, 2026-12-15).

## How it reaches the game
- [x] **A bundle group of its own, `shop`** (layer `shop`, `bake/bake_shops.py`, like `poi`): every object a point with the few
  tags the game reads — `rally:kind` (fuel | charging | shop), `shop`, `name`, `brand`, `opening_hours`, `fuel:diesel`,
  `fuel:octane_95`, `fuel:HVO100`, `automated`, `car_wash`; a fuel area also keeps its outline (polygon). An area's point is its
  representative point (inside the outline, so inside the shop's building). The osm group, its stamp and the live road query
  stay as they are (lesson: changing the live query re-downloads every cached region). No live Overpass path: without the group
  there are no stations or signs, never an error.
- [x] `bake_global.py` knows the group (manifest, stamps, dictionary table).

## Rendering (P1)
- [x] **Petrol station** (`World/Shops`, `ShopLayer`, within `NearRadius`): where no `building=roof` canopy is mapped within the
  station, a generated canopy (14 × 9 m, 4.6 m clear) beside the nearest road, along it, beyond its shoulder; posts, a lit white
  canopy band (glows after dark); 2 pump islands under every canopy (mapped or generated); a price pylon at the road edge with the
  station's NAME as plain text and generic fuel rows (no logos, no brand colours: one neutral dark-grey / white style).
- [x] **EV chargers** where mapped: a charging pillar.
- [x] **Shop signs**: a building holding a mapped shop (node inside, or the building outline itself tagged) gets a shopfront
  (FacadeUse.ShopFront, also over the register's type) and a sign plate with the shop's NAME on the fascia of the wall facing the
  nearest road (one per shop, at most 3 per building); signs glow after dark.
- [ ] P2: opening hours (lit only when open), supermarket car parks (OSM `amenity=parking` is drawn already), a shop box at a
  station without a mapped building, forecourt paving, canopy downlights.

## Placement rules
- [x] Nothing solid on a road or its shoulder (`SightRules.ClearOfRoads`): canopy posts, pumps, pylon and chargers are checked one
  by one; a generated canopy whose posts cannot all stand clear, or that would stand in a house, is not drawn (counted).
- [x] No duplicates: a mapped canopy is used, never a second; one station per 40 m (a node and an area of the same station); one
  sign per name per building.
- [x] Survey counts (log line per tile + EditMode tests): solids on roads 0, generated canopies in houses 0, duplicate stations 0.

## Performance (owner rule: every feature scales with the device and the AUTO ladder)
- [x] Built per coarse tile within `NearRadius` (600 m desktop) × `RadiusScale` (phones / NEAR 0.5), one tile a frame within the
  streaming budget; at most `MaxSignsPerTile` (250; phones 94) shop signs, nearest to the tile's roads first.
- [x] Text faces share the road signs' atlas (painted in bands, `SignAtlas`), one face per distinct name.
- [x] Debug `&shops=0` leaves the layer out (frame-time A/B).

## Tests, docs
- [x] EditMode: parsing (`ShopParse`), building match, no-road rule, canopy placement, budget scaling, sign faces.
- [x] Help (town section), unity/README.md, ARCHITECTURE.md, CHANGES.md, bake/README.md; credits: OSM (ODbL) already credited.
- [ ] Browser: a station on E6/E18 and a high street (Bogstadveien, Storgata Lillehammer), day and night, 0 console errors.

## Open questions (owner)
1. Prices on the pylon: generic seeded prices, or fuel types only (no numbers)?
2. Signs lit after dark for every shop, or only while open by `opening_hours` (P2)?
3. Publish the `shop` group (≈ 1–2 MB) with the next data bundle?

## Owner answers (2026-12-21 evening) — done in the same change
- [x] Pylon: fuel types only (95, DIESEL, HVO100, EL when a charger is mapped within 40 m), no prices.
- [x] Signs lit by `opening_hours` (open: lit; closed: dim; unknown: lit every night). Shop windows: not yet (they follow the town's window lights).
- [x] Generated canopies: paved forecourt from the shoulder's edge, cells only clear of roads and houses; kiosk where no house within 30 m.
- [ ] Publish the `shop` group together with the feature (allowed).
