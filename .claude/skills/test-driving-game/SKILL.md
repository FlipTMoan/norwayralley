---
name: test-driving-game
description: Test Grand Tour Norway and legacy-js end to end - Unity EditMode/PlayMode tests, legacy-js npm tests, PreviewShots images, the web build in Chrome (hidden-tab tricks), share-link fixtures, friends rooms, phones, console and frame time. Use before calling any change done, for regressions, release verification, or when a bug report needs reproducing.
---

# Testing the driving game

A green build is not gameplay proof, and a counter is not a picture (lessons 2026-11-19: trees "drawn" for days but
invisible). Combine deterministic tests, looked-at images and a short real drive.

## Deterministic layers

- **Unity EditMode** (`unity/Assets/_Rally/Tests/EditMode`, `Rally.Tests.Edit`; Geo, World, Roads, Track, Vehicle,
  Actors, Gameplay, Net): no network, fakes from `Geo/Fake/FakeSources.cs`, fixtures from the bakers' own code
  (`Tests/EditMode/Geo/Fixtures/Bundle/make_fixtures.py`, run with `python3 -I`).
  `$UNITY -batchmode -nographics -projectPath unity -runTests -testPlatform EditMode -testResults results.xml`
- **Unity PlayMode** (`Tests/PlayMode`): needs a real GPU — no `-nographics`, `DISPLAY=:0` (lessons 2026-11-16).
  `LogAssert.NoUnexpectedReceived()` fails on warnings: fix the warning.
- **legacy-js**: `cd legacy-js && npm test` (physics, roads, water, signs, share links…).
- **A new regression test must fail on the unfixed code first** (lessons 2026-12-08), with the defect where the game
  has it (on the finished road surface, not on base terrain).
- Seeded everything (`RallyRandom`, stage seeds): rooms and replays must meet the same world.

## Fixtures for hard states

Share links: `?seed=…`, `?route=osrm:LAT,LON;LAT,LON;PROFILE`, `?drive=LAT,LON`; `?bench`; `?debug=1`; `?log=debug`;
editor `PreviewShots` modes (`-previewLook`, `-previewPoses`, `-previewStage`, `-previewHouses`, `-previewDamage`,
`-previewSignalFlash`, `-previewStream`, `-previewNoCompute`; `-executeMethod Rally.Editor.PreviewShots.Run … -previewOut DIR`,
with a display). Good spots: Preikestolen/Lysefjorden, Jørpeland (59.025, 6.05), Lillehammer town tiles, a tunnel and
a bridge, a wildlife stretch for moose, a town with traffic lights and a speed camera.

## In the browser

- Unity: serve a *copied* checked build (`unity/Build/Web` or `WebDev`, `python3 -m http.server`); WebGPU vs WebGL 2
  (`navigator.gpu`); console clean; LOG bar; load check (`Gameplay/LoadCheck.cs`).
- legacy-js in the Claude-in-Chrome tab: it is hidden, so rAF stalls — override `requestAnimationFrame`, step with fake
  timestamps, use `window.__rally`; `vite preview --port 4199`; trust `getBoundingClientRect()` over stale DOM shots.
- Before typing into a Unity page, check the DOM state (lessons 2026-11-20). Rooms: two tabs over PeerJS.
- Phones: device emulation for layout, a real phone for touch/heat/memory.

## Report

Steps, expected vs actual, severity, device/viewport/GPU path, the shortest proof (a shot, a log line, a test name).
Separate new regressions from baseline. Close servers, Unity instances and tabs you started (find the pid without
`pkill -f` matching your own shell — lessons 2026-12-08).

## Project rules

When the owner is satisfied, freeze behaviour in tests (CLAUDE.md §5.1). Record the review in the plan. Never
`git add -A`. More: `.claude/skills/README.md#project-rules`.

_Adapted from `test-playable-web-games` in MengTo/Skills, MIT © 2026 Meng To — see `.claude/skills/LICENSES/`._
