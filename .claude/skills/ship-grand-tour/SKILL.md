---
name: ship-grand-tour
description: Release Grand Tour Norway and legacy-js to GitHub Pages - legacy-js via pages.yml on push, the Unity web build via unity/Tools/publish-web.sh (release unity-web), the map data bundle and terrain via bake/publish_data.sh (release data-bundle) - and prove the deployed game works. Use only when the owner asks to publish, deploy, release or push.
---

# Shipping

Only when the owner asks. Release a verified build, then prove the **deployed** game, not the local one.

## How this repo ships

| What | How | Lands at |
|---|---|---|
| legacy-js | push to `main` → `.github/workflows/pages.yml`: `npm ci && npm test && npm run build` in `legacy-js/` | `https://fliptmoan.github.io/norwayralley/` |
| Unity web build | `unity/Tools/publish-web.sh` (builds `unity/Build/Web`, or `--no-build`), uploads `unity-web.zip` to release `unity-web`, starts `pages.yml` | `/norwayralley/unity/` |
| Map data bundle + terrain | `bake/publish_data.sh` → release `data-bundle` (includes `dem/`) | `/norwayralley/data/` (`../data/` from the Unity page) |

Unity CI (`unity.yml`) has no licence secret yet and skips; Pages serves the last published zip. Brotli without
`Content-Encoding` works only through the build's decompression fallback (keep it on in `Editor/BuildWeb.cs`).

## Sequence

1. Confirm exactly what goes out: `git status`, stage **explicit paths only** (never `git add -A`, lessons
   2026-11-16), `git diff --cached --stat | tail` and no file > 5 MB, no zips.
2. Tests: Unity EditMode, `npm test`, a PlayMode/browser drive of the build you will publish.
3. The build to publish must have booted and driven in Chrome without console errors; experiments live in
   `Build/WebDev` and are never copied over `Build/Web` (lessons 2026-11-19).
4. Commit (attribution lines as the session asks), push when asked, run the publish script(s).
5. Watch the Pages run (`gh run watch`), then open the live URLs.

## Production proof

Live page loads on WebGPU and on WebGL 2; the bundle line in the LOG (`bundle: … built …`, not `bundle: off`);
START ENGINE, choose a route, drive a minute; signs, houses, trees, terrain appear; Help opens; no console errors;
a phone width; the JS game's VERSION row links to the Unity build. Report deployed state separately from local.

## Finish

Note the commit, release asset names and time, and the previous asset as the rollback target, in CHANGES.md and the
plan review. Close local servers and tabs you started.

## Project rules

Docs dated and current before a release (README, ARCHITECTURE, CHANGES, unity README, Help). More:
`.claude/skills/README.md#project-rules`.

_Adapted from `ship-web-games` in MengTo/Skills, MIT © 2026 Meng To — see `.claude/skills/LICENSES/`._
