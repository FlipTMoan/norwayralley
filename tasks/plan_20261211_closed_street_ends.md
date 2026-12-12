# Plan 2026-12-11 — "The road is cut" at Universitetsgata / Pilestredet, Oslo

Owner: "The road is cut at lat 59.91717, lon 10.73920." Coordinator: check the tram hypothesis first.

## Findings
- [x] Reproduced in a dev build (`?drive=59.91701,10.73904`): the ribbon stops in the verge, traffic lights beyond.
- [x] OSM (norway-latest 2026-12-07, the bundle's source): Universitetsgata is two drivable pieces, w884806335 and w221069101
      (`highway=residential`), ending 21 m apart. Between them: w1058191592 `highway=pedestrian` (Tullinpassasjen),
      w1058275682 `highway=construction` + `construction=pedestrian` (Universitetsgata, check_date 2026-08-19), w128896852
      `construction=footway` crossing, and Pilestredet w4265968 / w466968347 / w1058275681 `highway=construction`
      (`construction=trunk`, Ring 1, `opening_date=2027-07-01`). Not drivable now: the real street is closed to cars here.
- [x] Tram: no. The nearest `railway=tram` / `embedded_rails=tram` ways (Kristian Augusts gate w178853330, Nordre streng
      w569421518) are ~87–90 m away. Not a tile/region cut, not a failed join, not RoadStubs (residential), not a tunnel flag.

## Fix
- [x] `Roads/RoadEnds.Find`: facing dead ends 1–40 m apart (35°), not on another road's flat band; no access/bridge/tunnel.
- [x] `SignCatalog.Barrier` (930 Sperremarkering, Håndbok 050 del 2 p. 91: red + white fields of equal width), 
      `SignPlacement.ClosedEndBarrier` (carriageway width, 0.5 m inside the end, two-sided), `SignMesh` bar top at 1 m and
      collision capsules every 0.9 m under it; `GameController.PlaceSigns` adds them per tile.
- [x] EditMode `RoadEndTests` (3) from the real ways; fails with the detection switched off.
- [x] Full EditMode suite: 902/904; the 2 failures are FarTileTests (another agent's untracked far-horizon work).
- [x] Browser before/after at the spot (isolated headless Chrome, Pages layout, summer noon, same start pose).
- [x] Docs: README-world, CHANGES.

## Review
- Detection on the Oslo tiles around the spot: 2–9 barriers per coarse tile (log "barriers at streets closed to cars").
- Before: /tmp/claude-1000/-home-pc-git-norwayralley/25af83f8-95f3-4924-b2e5-dc89686f7e40/scratchpad/cut/before_summer_chase2.png (ribbon ends in grass). After: /tmp/claude-1000/-home-pc-git-norwayralley/25af83f8-95f3-4924-b2e5-dc89686f7e40/scratchpad/cut/after2_chase3.png (barrier across the end, a
  second one on the far piece), /tmp/claude-1000/-home-pc-git-norwayralley/25af83f8-95f3-4924-b2e5-dc89686f7e40/scratchpad/cut/after3_drive2.png (driven into it: the car stops, damage 70 %).
- Probe: with Find returning nothing, the two detection tests fail (old.xml); the barrier-mesh test passes either way.
- Open: a street that ends at a pedestrian zone with no drivable piece beyond gets no barrier (pedestrian ways are not
  loaded); barriers come with the tile's signs (after the roads, ~1 min later on a slow start); headless runs dropped
  shadows (QUALITY AUTO), so the after shots are lit differently.
