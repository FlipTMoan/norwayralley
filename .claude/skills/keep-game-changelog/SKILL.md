---
name: keep-game-changelog
description: Keep CHANGES.md and the player-visible version/"what's new" of Grand Tour Norway and legacy-js truthful - one entry per real change, dated, tied to what was actually published (unity-web and data-bundle releases, Pages deploys). Use after any change worth logging, when adding an in-game version or what's-new screen, or when reconstructing what shipped.
---

# Changelog and versions

CHANGES.md is the record the owner reads; the in-game Help and the JS start screen's VERSION row are what players see.
Neither may claim something that did not ship.

## CHANGES.md conventions (as the file does today)

- Top line `_Updated YYYY-MM-DD (short list of today's headlines)_`, then `## YYYY-MM-DD` sections, newest first, with
  `### Unity: …` / `### JS: …` / `### Bundle: …` headings and short paragraphs in plain words: what the player sees,
  the cause, the fix, the class/file in backticks, the test that guards it, the owner's quote when it triggered it.
- Every major change, feature or larger fix gets an entry (CLAUDE.md §10); minor changes too (§2.3). No "various fixes".
- Do not rewrite history without evidence.

## Versions tied to releases

- A player-visible version = one published release (a `unity-web` zip upload, a Pages deploy of legacy-js, a
  `data-bundle` with its manifest build stamp), not a commit. Several commits shipped together are one version.
- If an in-game version or what's-new screen is added: one structured ledger (date, title, player-facing lines,
  release asset id, commit), newest first; the shown version derived from the newest entry; the commit filled in at
  build time or on the next release (a commit cannot contain its own hash). Keep source hashes out of player text.
- UI: open from the start screen / Help (`Hud.uxml helpOverlay`, `HudController.HelpVisible`) as a menu state; one
  close path for X, CLOSE, `Esc`, `H`/`F1`, gamepad back; focus returns to the opener; scrolls on a phone with the
  close button visible. legacy-js: next to the VERSION row in `index.html`.

## Release check

Before calling a version released: the publish script finished, Pages run succeeded, the live game shows the
expected version and newest entry, no console errors (see `ship-grand-tour`). Then date the CHANGES entry.

## Tests

Ledger: unique ordered versions, non-empty dates/titles/lines, newest = shown version. UI: open/close paths, focus,
small screen.

## Project rules

Docs updated with dates (README, ARCHITECTURE, CHANGES). Never `git add -A`; commit/push only when asked. More:
`.claude/skills/README.md#project-rules`.

_Adapted from `build-game-changelog` in MengTo/Skills, MIT © 2026 Meng To — see `.claude/skills/LICENSES/`._
