# Analogue speedometer dial on the HUD — 2026-12-12

Owner (2026-12-12, target image in tasks/scenery_plan_20261211.md): a round dial bottom-left like a classic car instrument.

## Decisions
- Scale: 0..max with max = next 20 km/h above CarSpec.TopSpeed × 1.05 (clamped 120..300): 225 → 240, 260 → 280, 125 → 140.
  Numbers every 20 km/h (every 40 when the scale passes 240 or on the small touch dial), minor ticks every 10 (5 under 160).
- 270° sweep from lower left (0) to lower right (max), white ticks and numbers on a dark face, a chrome bezel, red needle
  with a hub; needle eased exponentially (k ≈ 10/s), so it never jumps; inner amber arc = engine speed 0..redline, the last 8 % red.
- Inside the dial: the digital km/h (large) and "km/h", the gear in a small box (R, 1..n, "3 M").
- Painter2D (generateVisualContent): a static face element (redrawn only on resize/scale change) and a needle layer redrawn
  every frame; numbers are Labels (no text in Painter2D, no textures).
- Setting: SPEEDOMETER: DIAL / DIGITAL in SETTINGS > DISPLAY, default DIAL, localStorage rally.speedo.
- Share links: not carried. Links carry stage/car/drive choices (car, tyres, time, weather, camera, gearbox, sliding);
  device preferences (quality, sound) are read but never written, and no HUD choice is in a link, so this stays local.
- Layout (panel is 1280×720 scale-with-screen, so 1600×900 and 1280×720 are the same logical layout):
  desktop: dial 176 px bottom-left, the 362 sign to its right, then surface / winter hint, CAR health at the right;
  LOG bar moved above the dial. Touch landscape: dial 120 px centred at the bottom between the thumb clusters, status /
  slow-reason / repair raised above it. Touch portrait (narrow): the thumb buttons fill the width (measured), so the
  dial stands centred just above them, the status lines above the dial.
- Pure logic in Core/SpeedDial.cs (scale, label step, angle, easing, setting parse) with EditMode tests; view in UI/SpeedDialView.cs.

## Tasks
- [x] Core/SpeedDial.cs + tests
- [x] UI/SpeedDialView.cs (face, needle, labels)
- [x] Hud.uxml (speedo wrapper, setting row), Hud.uss (dial rules), HudController (create view, mode, touch class, taps)
- [x] GameController.Settings (row, load/save), HudFrame.TopSpeed
- [x] Clone build, shots at 1600×900, 1280×720, phone landscape and portrait (touch emulation), DIGITAL fallback
- [x] Frame time / heap check, full EditMode suite
- [x] Docs: Help, unity/README.md, CHANGES.md, ARCHITECTURE.md

## Review
- EditMode (clone = HEAD + only these edits): 1012/1012 passed, 5 new in SpeedDialTests. Dev builds clean (no missing
  scripts, no CS errors); ProjectSettings untouched.
- Browser, isolated headless Chrome (CDP 9493), WebGL 2: 1600x900 and 1280x720 (same logical layout) at Lillehammer and
  Oslo Tullinløkka in January: dial bottom left, 362 sign (30 / 50) right of it, ASPHALT and the blue winter hint after it,
  CAR 100% bottom right, no overlaps; SETTINGS shows SPEEDOMETER: DIAL with its note; DIGITAL = the old row unchanged.
  Phone landscape 844x390 (touch): dial centred between the thumb buttons. Phone portrait 390x844 (touch): the first try
  (dial in a gap right of the steering buttons) overlapped BRAKE - the buttons fill the width; fixed: dial centred above them.
- Frame time A/B at Tullinløkka, same build, DIAL vs DIGITAL, 2 runs each: median 50.0 / 50.0 vs 49.9 / 50.1 ms (vsync-
  quantised headless GPU; no measurable cost: one small Painter2D needle mesh per frame). Heap 3.10 / 3.10 vs 3.21 / 2.89 GB.
- Shots: scratchpad/speedo/shots/ (osl_dial_1_drive2.png, osl_digital_1_drive2.png, d1600_dial_settings.png,
  v2_d1280_dial_drive2.png, v2_phL_dial_drive2.png, v2_phP_dial_drive2.png).
- The clone has HEAD's LOG bar (bottom left, overlapping touch buttons in landscape); the LOG-bar agent's bottom-centre bar
  and its `.dialMode.touch .logMini` rule live in the shared tree and were not in this build.
