# Tilt steering on phones (owner 2026-12-13)

> "For mobile (small devices w level sensor or equivalent), make an option for using phone level for turning. Gas and
> braking should then be circles gas on right side and brake in left side"

## Design
- SETTINGS > STEERING: BUTTONS (default) / TILT, localStorage `rally.steer`; `&steer=tilt|buttons` for this visit (read,
  never written; a change in SETTINGS drops it from the address bar, like `&quality=`). The row shows only on a touch
  device whose motion sensor has answered (a deviceorientation event with values) or that asks for permission (iOS).
- Core/TiltSteer (pure): device orientation (beta, gamma) + screen angle (0/90/180/270) -> roll of the screen's
  horizontal axis (asin of gravity along it, + = right edge down) -> steer −1..1: 2° deadzone, full lock 25°,
  first-order smoothing at 30/s (~33 ms), neutral = the first reading after a re-centre.
- Plugins/WebGL/tilt.jslib + Vehicle/BrowserTilt: one deviceorientation listener; iOS `requestPermission()` on the next
  tap (touchend/click capture listener) after TILT is chosen or at load with TILT stored (START ENGINE is that tap).
- GameController.Tilt.cs: per frame reads the sensor, feeds `TouchInput.TiltSteer` (CarController adds it to Steer like
  the gamepad stick: analogue, no key ramp). Re-centre when the race starts (GO) and on a tap on the speedometer.
  Fallback to BUTTONS (this visit) with a LOG line: permission denied, or no reading at all within 3 s (a still phone may send only changes, so a reading of any age counts).
- HUD: `.tilt` on the HUD root hides ◀ ▶ BRAKE GAS DRIFT and shows big BRAKE (left edge) + DRIFT (beside it) and big GAS
  (right edge). Dial / LOG rules (.touch .narrow .dialMode .menu) unchanged; the dial sits in the free middle.

## Steps
- [x] Core/TiltSteer.cs + EditMode tests (roll per screen angle, deadzone, full lock, calibration, smoothing, setting parse)
- [x] tilt.jslib + BrowserTilt.cs
- [x] TouchInput.TiltSteer, CarController adds it
- [x] GameController.Tilt.cs, Settings row, link param, phase re-centre, fallback + LOG
- [x] Hud.uxml (row + tilt pedals + Help), Hud.uss (.tilt), HudController (TiltMode, SetSettingShown, SpeedoTapped)
- [x] WelcomeCard touch rows for TILT
- [x] typecheck, EditMode suite + dev build in own clone (one lock job)
- [x] headless Chrome: 390x844, 844x390 TILT start + drive, steer left/right via DeviceOrientation override; BUTTONS unchanged
- [x] docs: Help, unity/README.md, CHANGES.md, ARCHITECTURE.md

## Review
- EditMode 1106/1106 (TiltSteerTests 7 new, HudAssistTests extended). Dev build in the clone scratchpad/tilt/proj.
- Headless Chrome (CDP DeviceOrientation override, touch emulation, DPR 2): portrait 390x844 and landscape 844x390 (screen
  angle 90): tilt right → steer +0.57 / +0.78 and the heading turns right; left → −; neutral → 0. GAS held by touch on the big
  circle. BUTTONS (`&steer=buttons`): the same pose changes do not steer; layout identical to the 2026-12-12 speedo shots.
  iOS-like (`requestPermission` → denied, no readings): asked once on a tap, then "TILT off, back to BUTTONS - motion access
  was refused" in the LOG and the BUTTONS layout.
- Found on the way: Chrome now has `DeviceOrientationEvent.requestPermission` too, and its emulation sends a reading only on a
  change. First version waited for a tap on Chrome and timed out a still phone; now it always listens, asks only when no
  reading has come, and any reading counts.
- Not verified on a real phone (iOS Safari permission prompt, Android sensor rate and https-only events).
