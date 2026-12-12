# Terrain over the deck at a bridge end (Eidfjordelv bru) — 2026-12-12

Owner: "At bridge by lat 60.4679 lon 7.0720 the ground goes above, on top of road."

## Findings

- The bridge: OSM 779068376 "Eidfjordelv bru" (Fv 5096 Simadalsvegen, bridge=yes, layer=1, 2 nodes, 88.6 m) over the
  Eio in Eidfjord village; the owner's point is its NE abutment (node at 60.467944, 7.072044), where Elvavegen
  (233555605) and a service road (233555609) join 5–8 m on.
- Reproduced in the release build (`?drive=60.4679,7.0720`): a grass wedge across the deck at the NE abutment, out past
  both rails, the car standing in it.
- Ground along the bridge line: Kartverket 1 m DTM (the fine tiles) 5.0 m on both banks; the bundle's 20.48 m DTM
  (coarse tiles, and `RoadGround`, which the road networks are fitted on) 3.6 m and 3.3 m at the abutments (the bank
  averaged into the river). The deck ends are graded on that ground, ~1.5 m under the real bank.
- A roads's own carve cuts the fine terrain down to its grade, but a cell a bridge deck wins (CarveJob / Carve.compute
  "nearest wins", `CarveSegment.DeckOnly`) keeps the natural ground: within ~6 m of the abutment the real bank stood up
  to 1.3 m over the deck. Any difference between the ground a deck is graded on and the ground drawn under it shows.

## Plan

- [x] Identify the bridge, its ways and the two DTMs at the spot; screenshot (release build) before.
- [x] EditMode test from the real data: the ways within 1 km (bundle of 2026-12-12), the bundle's terrain cells 7_821 and
      8_821, and the 1 m DTM around the NE abutment (Kartverket WCS, 129 × 129 m) as the fine tile; fails before the fix.
- [x] Fix at the root of the carve rule: a cell a deck wins keeps its natural ground, but never above the deck — under
      its slab at most the slab's underside, beyond it a cutting back up to the natural ground (CutRun), as an abutment
      set into a bank. Never fills. Same rule in CarveJob, Carve.compute and `RoadProfile.UnderDeck`.
- [x] Full EditMode suite; dev build; after shots both directions; other bridges (Rv7 Måbødalen, Rv13, E16 Lærdal).
- [x] CHANGES.md, unity/README-world.md, ARCHITECTURE (if the carve rule is described), lessons.

## Not done (open)

- The networks are still fitted on the 20 m bundle DTM, so roads at river banks sit up to ~1.5 m under the real 1 m
  bank (in a shallow cutting). Grading on the 1 m DTM where it is loaded would change every road's height with
  streaming (the reason RoadGround reads only coarse tiles); not attempted.

## Review (2026-12-12)

- `BridgeAbutmentTests` on HEAD's carve: terrain up to **1.49 m over the deck top** (s = 86.5 m, NE abutment); with the fix (final run: 14 / 14 with BridgeTests and CarveJobTests)
  −0.05 m (never above the deck), at most 0.01 m over the slab's underside inside the slab, 642 of 3972 deck cells cut.
- Full EditMode suite with the fix (clone of the tree at 20:12 UTC): 1092 / 1099; the 7 failures were this test's first
  premise check (misplaced, rewritten and rerun) and 6 car-ground tests (JunctionUnion, RibbonGround ×2, TunnelPortal,
  TyreGround ×2) that the tyres agent's in-progress TileWorld.HeightAt work moves; none has a bridge deck.
- Dev build (Build/WebDev, no "error CS" / missing scripts), shots in /tmp/claude-1000/-home-pc-git-norwayralley/25af83f8-95f3-4924-b2e5-dc89686f7e40/scratchpad/bridge7:
  Eidfjordelv bru before_rel_chase2 / before_rel_swbound_chase2 / before_rel_swseat_chase2 / before2_rel_neseat_chase2 →
  after_dev_chase2 / after_dev_swbound_chase2 / after_dev_swseat_chase2 / after_dev_neseat_chase2; Veig bru (Rv 7) and
  Seltabrui (E 16) had the same mound before and none after; Bergsbrui (E 16) and Seimsbrui (Rv 13) unchanged.
- Cost: one min() and at most one smoothstep per deck cell in the carve (CPU and compute); no new memory.
