# Plan 2026-12-17: the brake does nothing on a bridge (Knarrlagsundet bru)

Owner report: "On the bridge lat 63.66298 lon 9.09120, the car only goes forward even if i press the brake button".

## The spot
- OSM way 24917474 "Knarrlagsundet bru", Fv 6448 (Ulvøyveien), `bridge=yes layer=1 width=3.5`, a single 2-node way of ~190 m
  (63.662592, 9.090952 → 63.664264, 9.091836, heading ~13°). NVDB 60: Knarrlagsund bru, arch bridge (Buebru), concrete, 1965,
  181 m; NVDB 838 Vegbredde 3.98 m, 583 lanes 4.2 / 3.4. Over a tidal sound.

## Steps
- [x] Identify the bridge in the bundle (osm/roads cell 25_863, nvdb layers).
- [x] Probe: `PreviewShots -previewBrake [R] [-previewBrakeAt …]` (Editor/PreviewBrake.cs): the car on each car-road deck at 50 km/h,
      touch BRAKE held (the button's own path), metres to stand, airborne share, reverse after the stop. Baseline at the spot.
- [x] Find the cause from the trace (grounded? ground height under the car? input? learner?).
- [x] Fix as a general rule; regression EditMode test that fails on HEAD.
- [x] Survey before/after: the spot (3 km) and the standard areas with bridges.
- [x] Full EditMode suite in the clone.
- [x] Docs: CHANGES.md, tasks/test_spots.md, lessons.

## Review
- Summer (20 Aug, HEAD): 6/6 brake runs at the spot stopped in 5.2–5.5 m, never airborne, no contacts, learner idle: no deck, collider or
  input defect. Winter (16 Dec, HEAD): road ICE, summer tyres: stops 10 m / 15 m / 33 m / never (3 runs): the owner's summer-on-ice
  brake (0.016) against a 2 % downhill. Not changed (owner's decision).
- Class bug: `WinterClassAt` asked RoadLayer.Ground only; decks and tubes fell back to DkC. Fix: `TileWorld.RoadUnder` (tube, deck,
  ground at the asker's height) used by `GameController.WinterClassOf`; A/B `LayeredWinterClass` / `-previewBrakeOff`.
- Survey 20 Jan 2027 12:00, trd + bergen (52 valid deck runs, 40 skipped: not on a deck at start): winter_class_mismatch 5+31 → 0+0,
  brake_fail 4+27 → 2+5. Tests: `WinterRoadLayerTests` 2/2 fail on the old rule, pass on the new; full EditMode 1383/1383.
- The first survey (before the deck check) counted bogus runs: see lessons 2026-12-17.
