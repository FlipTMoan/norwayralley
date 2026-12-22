# Heights on our own site: terrain, forest, buildings (plan, 2026-12-22)

Owner (2026-12-22): "The log is showing we are downloading height dtm files larger than 500kb from source. Why? We want to precompute
height data for trees, buildings etc. Good compressed format and leave that on pages." and "Always keep to the 1gb limit."

Why today: the 1 m ground round the car is asked live from Kartverket's WCS as an uncompressed Float32 GeoTIFF, 330-590 kB for a 256 m
tile; ~24 tiles a start. The same tile in our own coding: ~18 kB at 1 m / 10 cm, ~5 kB at 2 m / 20 cm (25 tiles at one place, zlib).

## Budget (site 829 MB on 2026-12-22, limit 1000 MB, reserve >= 30 MB)

| Layer | Detail | Size | From | Removes for the player |
|---|---|---|---|---|
| Terrain `fine` | 2 m / 20 cm, 256 m tiles along the 18 tourist routes, the default start and the town centres | <= 60 MB | Kartverket DTM 1 m, ~2 GB asked at 2 m | the 330-590 kB tiles there |
| Forest `cover` | 32 m: species + crown cover (SR16) | ~71 MB (55-89, 50 cells) | NIBIO, ~0.3 GB | ~82 requests a start |
| Buildings `osmh` | eaves, ridge, roof shape per house | ~12 MB (3.6 B a house, Vestfold) | Kartverket DOM - DTM: ~37 GB, 1.8 M requests, ~5 days | nothing live (guessed heights today) |
| Tree heights | measured canopy | 150-300 MB at 32 m: does NOT fit; height from SR16's own raster to be looked at in step 2 | | |

Sum ~143 MB -> ~972 MB. If a layer comes out bigger, terrain shrinks (fewer routes) - never over 970 MB.

## Steps
- [ ] 1. Terrain: `bake/bake_fine.py` + `BundleDem` reads group `fine` before Kartverket; pilot area; quality against the 1 m tiles
      (road profile, embankments, tile joints with 1 m neighbours); credits unchanged (Kartverket CC BY 4.0).
- [ ] 2. Forest: `bake/bake_cover.py` + `Sr16Source` reads the bundle first (data-delivery plan, phase 1). Look for a tree height in SR16.
- [ ] 3. Buildings: `bake_building_heights_stream.py` exists. All of Norway needs Kartverket's bulk export or their OK first (its
      quota answer: "Overforbruk over lang tid"); until then county by county, towns first.
- [ ] 4. Publish data: `bake/site_size.sh` first; the old build must still start on the new bundle.
