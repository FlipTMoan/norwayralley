#!/usr/bin/env bash
# Publish the Unity web build made on this PC to GitHub Pages, without a Unity licence on GitHub.
#   1. builds unity/Build/Web (Rally > Build Web: Brotli with decompression fallback, so Pages needs no special headers)
#      unless --no-build is given,
#   2. uploads it as unity-web.zip to the GitHub release "unity-web", replacing the previous one,
#   3. starts .github/workflows/pages.yml, which serves it at /norwayralley/unity/.
# Needs: Unity 6000.6.9f1 in ~/Unity/Hub, zip, and gh logged in with push rights.
set -euo pipefail
cd "$(dirname "$0")/.."
UNITY=~/Unity/Hub/Editor/6000.6.9f1/Editor/Unity
if [ "${1:-}" != "--no-build" ]; then
  "$UNITY" -batchmode -nographics -projectPath . -executeMethod Rally.Editor.BuildWeb.BuildFromMenu -quit -logFile Logs/publish-web.log
  grep "Web build:" Logs/publish-web.log
fi
[ -f Build/Web/index.html ] || { echo "no Build/Web/index.html" >&2; exit 1; }
# Every build file index.html names must be there: a build started elsewhere can empty Build/Web/Build and leave
# index.html behind (2026-12-09: Pages got index.html alone and hung on its loading screen).
missing=$(grep -o '[0-9a-f]\{32\}\.[a-z.]*' Build/Web/index.html | sort -u | while read -r f; do [ -f "Build/Web/Build/$f" ] || echo "$f"; done)
[ -n "$(grep -o '[0-9a-f]\{32\}\.loader\.js' Build/Web/index.html)" ] && [ -z "$missing" ] || { echo "Build/Web is incomplete (missing: ${missing:-loader}); rebuild" >&2; exit 1; }
bash ../bake/site_size.sh --web Build/Web
tmp=$(mktemp -d); trap 'rm -rf "$tmp"' EXIT
(cd Build/Web && zip -qr "$tmp/unity-web.zip" .)
# The previous build's files stay one more publish (2026-12-19): every Pages deploy replaces the whole site, and a phone that kept
# the old index.html asked for its wasm, got a 404 page and hung at "loading 90 %". Only the files the previous index.html names,
# so nothing piles up. (A page of this template or newer reloads itself for the new build first: index.html checks version.json.)
mkdir -p "$tmp/prev" "$tmp/keep/Build"
if gh release download unity-web --pattern unity-web.zip --dir "$tmp/prev" >/dev/null 2>&1 \
   && (cd "$tmp/prev" && unzip -qo unity-web.zip index.html 'Build/*'); then
  for f in $(grep -o '[0-9a-f]\{32\}\.[a-z.]*' "$tmp/prev/index.html" | sort -u); do
    [ -f "Build/Web/Build/$f" ] || [ ! -f "$tmp/prev/Build/$f" ] || cp "$tmp/prev/Build/$f" "$tmp/keep/Build/"
  done
  # The previous build's car files (cars/files.txt names its own, 2026-12-23): a page still open on it fetches a car when one is chosen.
  if unzip -qo "$tmp/prev/unity-web.zip" 'cars/*' -d "$tmp/prev" 2>/dev/null; then
    mkdir -p "$tmp/keep/Build" "$tmp/keep/cars"
    while read -r f; do [ -f "Build/Web/cars/$f" ] || cp "$tmp/prev/cars/$f" "$tmp/keep/cars/"; done < "$tmp/prev/cars/files.txt"
  fi
  [ -z "$(ls -A "$tmp/keep/Build")" ] || { (cd "$tmp/keep" && zip -qr "$tmp/unity-web.zip" .); echo "kept the previous build's files: $(ls "$tmp/keep/Build" | tr '\n' ' ')"; }
fi
commit=$(git rev-parse --short HEAD)
notes="Unity web build of $commit, made locally $(date -u +%Y-%m-%dT%H:%MZ). Pages serves it at /norwayralley/unity/."
if gh release view unity-web >/dev/null 2>&1; then
  gh release upload unity-web "$tmp/unity-web.zip" --clobber
  gh release edit unity-web --notes "$notes"
else
  gh release create unity-web "$tmp/unity-web.zip" --title "Unity web build (Pages)" --notes "$notes" --prerelease
fi
gh workflow run pages.yml --ref main
echo "published $commit; Pages is deploying (gh run list --workflow pages.yml)"
