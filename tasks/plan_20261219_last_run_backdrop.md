# Start screen shows a view from the last drive (2026-12-19)

Owner: "The background image on the initial screen should be an image from the last previous run in the game".
Skills: design-driving-hud (start screen), optimize-web-frame-time (capture cost), test-driving-game (EditMode + GPU browser,
parallel checks per memory). Keeps "nothing loads before START": the picture is read from the browser's own IndexedDB, no network.

## Design (simplest that works)

- **What is kept:** one JPEG (≤ 960 px on the long side, quality 80, ~60–150 KB) of the main camera's view **without the HUD**
  (the camera rendered into a RenderTexture; UI Toolkit is not in it). Stored in the existing IndexedDB `rally-cache` under key
  `ui:lastview`, kind `backdrop` (the version sweep keeps unknown keys; CLEAR in SETTINGS removes it → the generated picture again).
- **When it is taken** (`LastViewRule`, pure, tested): while racing / driving, the car on the ground at ≥ 30 km/h, the camera not
  in a tunnel, no stream cap (scenery ready), the game not paused; first after 20 s of driving, then every 45 s (newest wins), and
  once at a stage finish. So the picture is the last good moment of the previous drive.
- **Shown:** at boot the generated fjord picture first (instant, as now); the stored view is read in the background and replaces it
  when it decodes (`Texture2D.LoadImage`); a missing or broken entry keeps the generated one. Log `start: backdrop from the last
  drive (taken …)` or `start: backdrop generated (no last drive stored)`.
- Editor: the same through `FileBackend` (no change of behaviour there).

## Tasks

- [x] `Gameplay/LastViewRule.cs` (pure: when to capture) + `Gameplay/GameController.LastView.cs` (capture, store, load)
- [x] Hook: `WaitForStart` loads it; the frame update asks the rule; Phase.Finished captures once
- [x] EditMode `LastViewRuleTests` (7)
- [x] Clone (HEAD 0253ec1 + this change): EditMode 1 540 tests, 1 539 passed, 1 skipped, 0 failed; web build; GPU browser (headless
  Chrome, WebGL 2, GTX 1060): drive at Torghatten kept two views (960×475, 74 / 55 KB, 32 / 21 ms), 0 console errors; a fresh open
  showed `start: backdrop from the last drive` and the picture (road by the water, birds, no HUD). A plain reload resumes the drive
  (the 2026-12-16 resume) and stands on the world, as before.
- [x] Docs: CHANGES, README, unity/README, ARCHITECTURE, Help (start screen line)

## Also in this round (owner 2026-12-19)

- [x] Tunnel engine sound: "When driving in tunnels the engine sound should be deeper and loader" — `EngineMix.TunnelMix` (65 % of the
  outside voice onto the low-passed cabin layers, ×1.7 ≈ +4.6 dB, eased over 0.35 s), `CarAudio.InTunnel` from `world.CameraInTube`;
  no new clips (no runtime filters on the web). Test in `EngineVoiceTests`.
- [ ] Arrow "glitch to the right and left": not reproduced in 1920×1080 GPU captures (live, Torghatten, 146–192 km/h); asked the
  owner for a screenshot / device.

## Review

- Both features built and checked; not committed or published yet (waiting for the owner). Tunnel sound checked by test only
  (headless Chrome cannot be listened to).
