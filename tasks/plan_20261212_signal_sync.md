# Traffic lights out of sync at multi-signal junctions (2026-12-12)

Owner: "Some places there are several traffic lights, but their color state is out of sync."

## Findings (NVDB raw pages 89/90/91, whole country, game grouping emulated in Python)
- 44 % of all Signalpunkt (11 382 of 26 074) have no plant relation; the game clusters them (40 m) into plants of their own
  (id = -first point id). 1 358 plants have no points; the game synthesizes poles for them.
- Of 2 387 cycling game plants, 809 pairs have centres < 15 m apart, 1 197 < 30 m: one junction = several game plants,
  each with its own hashed offset -> heads of one approach show different colours.
  - Pattern A (Oslo, Trondheim): a plant registered without points + an orphan cluster of the real poles at the same
    junction -> real poles AND made-up poles, two offsets (e.g. Trondheim Olav Tryggvasons gate x Kjøpmannsgata).
  - Pattern B (Førde 61.4525,5.8434): one plant per pole/head, 23 plants at one junction.
  - Pattern C: plant with some points + orphan points of the same junction (O.T. gate x Nordre gate).
- Group assignment: 45° bins against the first stop line's axis; fragile for skewed/curved roads.

## Plan
- [x] Analyse real data, pick examples
- [x] SignalPlacement: orphan poles within AdoptReach (30 m) of a cycling plant registered without points become its
      poles (added after the Oslo check: a 40 m orphan cluster spanning two junctions)
- [x] SignalPlacement: cycling units (registered plant with points, orphan cluster, pointless plant) within
      JoinRadius (30 m, single linkage on unit centres) become one controller: one id (lowest registered plant id, else
      lowest unit id), one offset; made-up poles only when no member has real points; facing per member (its own centre
      when it has >= 2 points, else the controller's); per-member Use for defaults/crossing rule
- [x] Groups: the vehicle stop-line axes split into two by the two widest gaps of their doubled angles (one group when
      they span <= 45°); lines and vehicle heads by nearest group axis; pedestrian heads the group other than the road
      they cross. No green wave (closely spaced junctions within 30 m share one controller and run in phase).
- [x] EditMode tests from real data (Trondheim Olav Tryggvasons gate chain, Førde): heads facing the same approach agree
      at all t; conflicting approaches never both green; same result for another tile's (shifted margin) fetch
- [x] Run EditMode suite; dev build; screenshots at two moments
- [x] Docs: CHANGES.md, unity/README.md traffic light section

## Review
- Harness (csc-built Rally.World/Roads, mono) on real fixtures, old -> new: same-approach heads out of step
  Trondheim 50/109 -> 0/73, Førde 30/32 -> 0/27, Oslo Kvadraturen 182/441 -> 0/215; crossing approaches green together
  32 -> 0, 47 -> 0, 258 -> 5 (two separately registered junctions 45 m apart, independent controllers); made-up poles
  14 -> 0, 7 -> 0, 80 -> 0. Tile fetches (tile + 60 m) give the same controllers as the whole street.
- EditMode (HEAD clone + only these changes; the shared tree did not compile at 17:03 UTC because of another agent's
  IRoadQuery change): 1010/1011, the one failure my own ambiguous bent-road test geometry (fixed, 90°/100°), then
  TrafficSignalTests 17/17. Dev build clean (no missing scripts, no CS errors).
- Browser: Førde before = heads facing one approach disagree (green/red, amber/red, red/amber); after = agree at 4
  moments. Trondheim O. T. gate x Søndre gate after: heads agree, pedestrians green only while the approach is red.
