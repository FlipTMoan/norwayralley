---
name: tune-driving-cameras
description: Implement or tune the driving cameras of Grand Tour Norway (Unity CameraRig) and the legacy-js game - chase, driver's seat and overhead views, follow damping, look-ahead in slides, terrain/house/tunnel clearance, shake from rough ground and landings, touch/mouse view turning, and camera regression checks. Use when the view jitters, clips into hills or houses, loses the road on hairpins, or feels wrong at speed.
---

# Driving cameras

The camera serves the road ahead. Norway's roads are narrow, twisty, steep and walled by rock, houses and tunnel
tubes, so clearance matters as much as smoothness.

## Where it lives

- Unity: `Runtime/Presentation/CameraRig.cs` — keys `1` overhead, `2` chase, `3` driver's seat (`C` cycles), same as
  legacy-js `src/main.js`. Inputs the world sets every frame: ground clamp (`IGround.HeightAt` + 0.5 m), tunnel
  (`ILayeredGround.TunnelAt` keeps the eye inside the tube), houses (`TileWorld.ClearView` /
  `Footprints.ClearFraction` stops the eye in front of the first house), shake (surface roughness × speed, landings),
  `HudController.IsOverUi` (a press on a button never turns the view).
- The presented car pose drives the camera — never the previous physics tick (jitter in smooth turns).

## Rules

- One authoritative target (the car's presented transform); smooth position and look-at separately; a teleport
  (restart, floating-origin rebase every 2048 m) is a cut, not a burst of speed.
- Yaw follows with a damped rate so a spin reads as a spin; look a little ahead along velocity in a slide.
- Clamp pitch/zoom; on hairpins and switchbacks (Trollstigen, Lysebotn) keep the exit in frame rather than the
  car centred. Never hide geometry globally to clear the view — move the eye.
- Shake, landing kick and any cinematic (finish, speed-camera flash) are temporary layers over the base rig, with a
  reduced-motion setting that drops them.
- Driver's seat: the windscreen damage, dashboard and mirrors must not hide the road edge (snow poles, kantstolper).
- Touch: drag-to-look zones must not overlap ◀ ▶ BRAKE GAS DRIFT (`Core/TouchInput.cs`, `Hud.uxml touchControls`);
  give a reset.

## Verify

Fixed poses first (`PreviewShots -previewPoses "NAME|LAT,LON,UP|…"`, `-previewStage "NAME|WHERE|CAM;…"`), then drive:
a hairpin, a tunnel portal and the tube, an avalanche gallery, a narrow town street against a house wall, a bridge with
rails, a crest/jump (take-off and landing logged as `jump:`), a spin, a restart, a rebase. Check portrait and landscape
on a phone width. Compare frame time with the change on and off (`?bench`, F10). In the JS game, use the hidden-tab rAF
trick from memory/`tasks/lessons.md` (2026-11-13) and screenshots for framing only.

## Project rules

Plan in `tasks/`; read `tasks/lessons.md`. Update the controls table in `unity/README.md` / README.md and the in-game
Help (`Hud.uxml helpOverlay`) if keys change; CHANGES.md always. Never `git add -A`. More:
`.claude/skills/README.md#project-rules`.

_Adapted from `build-game-camera-controls` in MengTo/Skills, MIT © 2026 Meng To — see `.claude/skills/LICENSES/`._
