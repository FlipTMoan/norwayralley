# Banked turns and the car on four wheel contacts (2026-12-09)

Owner: "make sure to add banking, so that roads are smooth. also sloping turns allowing higher speed driving".
Spec: `.claude/skills/check-road-surface-norms/SKILL.md`, "Banked turns"; research_20261209_car_games.md item 1.

## Plan

- [x] One cross section: `RoadConstants.Superelevation(R, V)` (0.6 V²/127R, 1 % floor, caps 8 % / 6 % at ≤ 50 km/h) and
      `RoadConstants.BankHeight(bank, u, edge)`.
- [x] Bank per network piece (`Roads/Banking.cs`, after the sight flags): radius from the heading change over ±10 m, run-off
      by max-plus dilation at `BankRate` 0.25 %/m, capped by the distance to flat points (piece ends, public junctions ±30 m,
      access mouths ±12 m, covered samples, bridges, tunnels, rings). `NetPiece.Bank` → `RoadSample.Bank` → `Seg.Ba/Bb` →
      `RoadHit.Bank`.
- [x] Ribbon rows (`WriteStation`), junction rows (`SampleRows`, `RowsAt`), mouth rows on the main road (`MainY`).
- [x] Carve: `CarveSegment.BankA/BankB/CrossHalf` (stride 48), `RoadProfile.BankedY`, `CarveJob`, `Carve.compute`; the plane runs on
      through the apron.
- [x] Car's ground: `TileWorld.HeightAt`.
- [x] CarSim: `ChassisGround` (four tyre envelopes), take-off and flight on the four wheel centres, `BankLateral` in the yaw cap and
      the tyre's lateral force.
- [x] Tests: `BankingTests`, `BankedBendTests`, `RoadCoverTests` / `RoadEdgeFitTests` / `RibbonGroundTests` with the banked ribbon,
      `JumpTests` unchanged and passing.
- [x] Docs: unity/README-world.md "Banked bends", ARCHITECTURE.md.

## Not done (deviations)

- No crown on straights: the ribbon has no centre row (6 rows, indexed by row in ~30 places of the junction code).
- Roundabouts flat, not sloped outwards.
- A bend across a way joint or a region border runs off to 0 there and back (pieces are banked one by one).

## Review

- EditMode 636 / 636. `BankedBendTests` (R 60 m): flat 92 km/h, banked 8 % 108, adverse 8 % 90. A 10 cm step under one wheel
  lifts the body ≤ 3 cm (was the full 10 cm with the centre sample).
- RoadEdgeFit at the 16 m ring (256–512 m): on the low side of a 1 % bank the terrain can sit up to ~7 cm over the ribbon edge
  (bank × cell); bounded at 10 cm in the test.

## Follow-up: the Trollstigen take-offs (2026-12-09)

- `-previewJumpProbe`: the two "asphalt" take-offs of the live free drive had the car 2.7 / 2.9 m from the centre of a road whose
  edge is at 2.5 m, moving outwards at 14.7 / 14.6 m/s (along the road −1.5 / −8.0): the scripted free-drive driver crossing the road
  and leaving it over the drop. Not a surface defect.
- `-previewHairpin 122169,6946374` (2.9 km of the real road, 30/50/60 km/h, both ways) and `HairpinTests` (synthetic switchbacks):
  0 take-offs on asphalt for flat/centre and banked/four-wheel alike.
- CarSim cost in the editor: +~0.1 ms per frame.
