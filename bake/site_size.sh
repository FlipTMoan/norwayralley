#!/usr/bin/env bash
# The whole GitHub Pages site must stay under 1 GB (owner 2026-12-22: "Always keep to the 1gb limit"; Pages' own limit too).
# Adds up what the next deploy would serve and fails when it is too much; run by publish_data.sh and publish-web.sh before they
# upload anything (pages.yml checks the real site again before it deploys).
#   bash bake/site_size.sh [--data DIR] [--web DIR]     what is not given is taken from its GitHub release
set -euo pipefail
LIMIT=1000000000
JS=10000000        # the JS game and the front page (~8 MB)
data="" web=""
while [ $# -gt 0 ]; do case "$1" in --data) data=$2; shift 2;; --web) web=$2; shift 2;; *) echo "unknown $1" >&2; exit 2;; esac; done
asset() { gh release view "$1" --json assets -q ".assets[]|select(.name==\"$2\")|.size" 2>/dev/null || true; }
if [ -n "$data" ]; then d=$(du -sbL "$data" | cut -f1); else d=$(asset data-bundle data-bundle.zip); fi   # the zip is stored, not packed
if [ -n "$web" ]; then w=$(( $(du -sbL "$web" | cut -f1) * 2 )); else w=$(asset unity-web unity-web.zip); fi  # x 2: the previous build's files stay one more publish
d=${d:-0}; w=${w:-0}; sum=$((d + w + JS))
printf 'site size: map data %d MB + game %d MB + JS game %d MB = %d MB of %d MB\n' $((d/1000000)) $((w/1000000)) $((JS/1000000)) $((sum/1000000)) $((LIMIT/1000000))
[ "$sum" -lt "$LIMIT" ] || { echo "over the 1 GB limit of GitHub Pages: nothing published" >&2; exit 1; }
