# NVE glacier outlines in the bundle — 2026-12-12

Owner 2026-12-12: use NVE's official glacier inventory for glaciers in the bundle (osml land cover and far-tile `farice/`)
in place of / beside OSM natural=glacier. Summer snow line stays 2200 m. Follows tasks/plan_20261211_snow_line_glaciers.md.

## Source (verified 2026-12-12)
- Geonorge "Breer i Norge" (uuid ef3e36ad-6914-432e-a0e0-4ff8e091a423): NVE, licence **NLOD** (data.norge.no/nlod/no/1.0),
  distributions: NVE's download page and the REST service kart.nve.no/enterprise/rest/services/Bre2/MapServer.
- The newest outlines are the 2018–19 Sentinel-2 inventory (Andreassen et al. 2022, J. Glaciol., doi 10.1017/jog.2022.20):
  6 743 glacier units, 2 327 km² (layer 9 Breflate, produktid 2018_2019); layer 15 Bre = the same ice joined across ice divides.
- The zip copy in Nasjonalt Vitenarkiv (doi 10.58059/vh1m-h762, GlacierAreaOutline_NO_2018_2019_N.zip, 8.1 MB) is
  **CC BY-NC-SA 4.0** — not the open licence the owner asked for, so not used. NVE's nedlasting.nve.no/gis (NLOD) mails a link
  to an e-mail address (personal info) — not used. Taken instead: one paged query of the NLOD REST service (Esri JSON,
  EPSG:25833, full precision), stored as it came.

## Plan
- [x] Download Bre2 layer 15 (Bre) once into ~/rally-bake/raw/nve-glacier/ (pages of 2000, generic UA), sha256
- [x] ogr2ogr → ~/rally-bake/work/nve-glacier/bre_2018_2019/bre.gpkg; sanity check count / area
- [x] Compare with OSM natural=glacier (Jostedalsbreen, Folgefonna, Svartisen, Hardangerjøkulen, Jotunheimen cirques, Lyngen)
- [x] Decide; implement in bake_osm.py (osml: natural=glacier from NVE instead of OSM, same tags/layer → old builds unaffected,
      no new layer, no manifest/Unity change) and bake_farice.py (--nve)
- [x] Bake into scratch data root (~/rally-bake/data-nveglacier, symlinks + own osm/ farice/ dict/ manifest), never ~/rally-bake/data
- [x] Browser: Nigardsbreen 61.68,7.20, Folgefonna 60.03,6.33, Juvasshytta 61.68,8.31 in July; before (data) / after (scratch)
- [x] Docs: bake/README.md (source, URL, sha256, licence, attribution), publish_data.sh notes, bake_global.py attribution,
      CHANGES.md, unity/README-world.md

## Review
- Downloaded once: 4 Esri JSON pages, 36 064 554 B, 6 217 glaciers / 2 328.6 km² (sha256 in ~/rally-bake/raw/nve-glacier/SHA256SUMS,
  bake/README.md); GeoPackage ~/rally-bake/work/nve-glacier/bre_2018_2019/bre.gpkg (18 MB).
- Coverage (OSM / NVE / both km²): mainland 2 598 / 2 329 / 2 216; Jostedalsbreen 609 / 575 / 566; Folgefonna 160 / 159 / 156;
  Svartisen 297 / 274 / 273; Hardangerjøkulen 69 / 62 / 62; Jotunheimen 175 / 159 / 154; Lyngen 77 / 74 / 69. OSM-only is mostly
  retreated margins and tongues; 3 002 NVE glaciers (69 km²) meet no OSM glacier. Decision: NVE replaces OSM for osml and farice
  on the mainland; OSM kept on Svalbard / Jan Mayen (NVE does not map them; the extract has osml cells there).
- Format: same layer osml, same tags (natural=glacier, type=multipolygon, name), pieces per cell as huge_pieces; no new layer or
  manifest group, so no Unity change and old builds read it. Manifest: attribution + sources.nveglacier (strings only).
- Scratch bake ~/rally-bake/data-nveglacier (osm/, farice/, dict/, manifest own; the rest symlinked): osml 10 108 NVE pieces,
  group osm 6 993 cells 254.6 MB (was 254.8), farice 80 tiles 420 kB (was 82 / 406 kB: Svalbard tiles kept, 5 small OSM-only
  mainland tiles gone, 3 new). Non-glacier osml objects equal in 392 sampled cells up to one 4e-6° quantum (cell origin moved).
- Browser (roadtypes dev build copy, July 13:00 clear): Juvasshytta: the car's spot was on OSM's Juvfonne outline (snow), with
  NVE it is on bare rock beside the ice; Nigardsbreen / Bondhus: same view (glacier distant). Lake drawing at Bondhusvatnet and
  Nigardsbrevatnet is non-deterministic on both bundles (lessons) — open issue, not this change.
- Not run: Unity EditMode suite (no C# change). To ship: re-bake osm/ (`bake_osm.py --glaciers …`, ~25 min for osml) and
  farice/ (`--nve`), bake_global.py, publish_data.sh — owner's call.
