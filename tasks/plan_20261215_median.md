# Paired carriageways and the median barrier — 2026-12-15

Owner: "the two lanes at lat 61.24540 lon 10.43634 seem to be at very different height, make sure road is smooth. Also if there is a
mid-divider make sure it is rendered in the app."

## Findings
- Spot: E6 (trunk, motorroad=yes) at Granrudmoen as two one-way ways, OSM 93654169 (north) and 196249837 (south), centre lines
  6.0–6.5 m apart. DTM 1 m: the real carriageways lie within 0.2 m of each other. Game (fixture probe): north 0.50–0.58 m above south
  for 400 m. Root cause: RoadNetwork fitted each way to its own ground with nothing tying the two across the median (junction ties
  only pull a lower-ranked road onto a higher one; equal-ranked carriageways never tie).
- Median barrier: NVDB 5 Rekkverk, Bruksområde Midtdeler: 6.8 km steel pipe rail on this E6 stretch. Not in the data bundle (NVDB type
  5 is not downloaded). OSM has no barrier ways there.

## Done
- [x] RoadNetwork.Pairs.cs: pairing (PairedWays, opposite traffic, ≤ 30 m), tie to the pair's mean within PairAllowance
  (2 % over the lanes + 1:4 over the median ground), applied in the second fit; junction ties lean on the paired heights.
- [x] MedianBarrier.cs + GameController.Median.cs: default steel rail on motorway / motorroad pairs, collider on Buildings.
- [x] PreviewPairs.cs (-previewPairs [-previewPairsOff]): the survey.
- [x] MedianPairTests (fixture Fixtures/Median/granrudmoen: bundle ways, NVDB 838 widths, DTM 10 cells).
- [x] Owner's go 2026-12-15: NVDB 5 Midtdeler downloaded (2 155 objects, 3 pages, 2.27 MB gz; `~/rally-bake/work-median/raw/nvdb/5`),
  baked as layer nvdb5 into the test bundle `~/rally-bake/work-median/data` (other groups hard-linked from the live bundle, nvdb cells
  re-joined, manifest groups/stamps/sources updated by hand: bake_global.py samples only 100 cells for the layer list and needs the
  raw pages of 777/770/343). 168 nvdb cells carry nvdb5. verify_bundle.py: all OK except "roads: layer roads in the road cells"
  (35 roadx-only cells, the same files as the live bundle).
- [x] NvdbSource.FetchSurfaces: barriers from the bundle only (RoadSurfaceLine.Rail, RailsKnown); MedianBarrier.FromData (midway between
  paired carriageways, centre line of a two-way road, steel / concrete); default rule only where the tile has no barrier data.
- [ ] Publish: bake type 5 into the real bundle (download_nvdb with the egenskap filter, bake_nvdb --types 5, bake_global) and release.

## Coverage and steps, round 2 (2026-12-16)
- Why per NVDB point (4 m), before → after: Granrudmoen NoRoom 1171 → 0, drawn 1 829 → 6 927 m of 7 772; Nygård 1 064 → 5 092 of 5 276;
  Oslo 136 → 647 of 1 421 (148 points in tunnels); Bergen 211 → 630 of 2 299 (271 in tunnels, 104 next to a carriageway without a pair);
  Bergen south 243 → 998 of 1 353; Stavanger 8 837 → 8 598 of 12 568 (278 without a pair, 102 near other roads). No point was outside the
  loaded tiles: load coverage was not a cause; the 12 m reach dropped 27 points (Stavanger).
- Steps: the worst ones were tubes of different tunnels (Ålesund 76 m: Akslatunnelen / Ellingsøytunnelen), a tube beside an open ramp
  (Oslo, Bjørvika) and Nygårdstunnelen's tubes on layers -1 / -2; the survey leaves out tubes and other layers (counted apart: Oslo 356,
  Bergen 362, Ålesund 56). Open, same-layer steps: Oslo 29 (max 2.15 m), Bergen 7, Bergen south 6, Stavanger 3, spot 4; others 0.
- [ ] Open: carriageways without a pair (Stavanger, Bergen), the remaining Oslo open steps; the car-ground maxima (16.8 m Oslo, 36.8 m
  Bergen south) are the car's ground answering another stacked road, not the grade.
