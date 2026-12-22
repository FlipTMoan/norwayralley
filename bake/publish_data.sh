#!/usr/bin/env bash
# Publish the baked map data (~/rally-bake/data, see bake/README.md) to GitHub Pages:
#   1. zips it as data-bundle.zip (the cells are deflated already; zip stores them),
#   2. uploads it to the GitHub release "data-bundle", replacing the previous zip,
#   3. starts .github/workflows/pages.yml, which unpacks it to /norwayralley/data/ (read by the Unity version as ../data/).
# Needs: zip, gh logged in with push rights. Never in git: the bundle is ~740 MB with the terrain (dem/). Only the Unity version reads it; the JS game asks the live services.
set -euo pipefail
DATA="${1:-$HOME/rally-bake/data}"
[ -f "$DATA/manifest.json" ] || { echo "no $DATA/manifest.json (run bake/bake_global.py)" >&2; exit 1; }
bash "$(dirname "$0")/site_size.sh" --data "$DATA"
tmp=$(mktemp -d); trap 'rm -rf "$tmp"' EXIT
(cd "$DATA" && zip -qr -0 "$tmp/data-bundle.zip" manifest.json dict nvdb osm roads poi global dem far farice farwater fine cover wildlife shop 2>/dev/null || (cd "$DATA" && zip -qr -0 "$tmp/data-bundle.zip" .))
[ ! -f "$DATA/manifest.bin" ] || (cd "$DATA" && zip -q -0 "$tmp/data-bundle.zip" manifest.bin)   # binary manifest (2026-12-17; dict/*.gtsd ride in dict)
size=$(du -h "$tmp/data-bundle.zip" | cut -f1)
built=$(python3 -I -c "import json,sys; print(json.load(open(sys.argv[1]))['built'])" "$DATA/manifest.json")
notes="Map data bundle built $built ($size). Pages serves it at /norwayralley/data/. NVDB (NLOD), OSM © OpenStreetMap contributors (ODbL), wildlife areas Landbruksdirektoratet / Miljødirektoratet (NLOD), glaciers NVE (NLOD), forest SR16 © NIBIO (NLOD)."
cd "$(dirname "$0")/.."
if gh release view data-bundle >/dev/null 2>&1; then
  gh release upload data-bundle "$tmp/data-bundle.zip" --clobber
  gh release edit data-bundle --notes "$notes"
else
  gh release create data-bundle "$tmp/data-bundle.zip" --title "Map data bundle (Pages)" --notes "$notes" --prerelease
fi
gh workflow run pages.yml --ref main
echo "published data bundle ($size); Pages is deploying"
