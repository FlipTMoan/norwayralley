# HUD ideas from coastlinedrive.com — 2026-12-10

Owner approved three ideas: speed-limit sign on the HUD, RECOVER, first-drive welcome card.

## Decisions
- **Speed sign**: NVDB 105 (Fartsgrense) polylines of the coarse tile under the car (`overlays[...].Signs.SpeedLimits`,
  already loaded for speed cameras and road markings). Pure `SpeedLimitRule`: nearest polyline within 12 m, a
  heading tie-break at junctions (score = distance + 6 m × (1 − |cos|)), a 0.5 s hold before a change, hidden off the
  road / unknown (after 1.5 s without an answer). Asked 5× a second. Over the limit by more than 5 km/h: the ring
  pulses slowly (class toggle every 0.6 s).
- **RECOVER**: key **Backspace** (T is the spare wheel, R restart), gamepad **View/Select**, HUD button RECOVER in the
  top row (MENU / MAP / ? / RECOVER; touch too). Pure `Recovery.Pose`: on a stage the stage line's nearest point
  and direction, else the car's last on-road heading; snapped to the road graph's centre line, right-hand lane
  centre (half/2 right of travel) on two-lane roads, centre on one-lane ones; zero velocity (CarSim.Reset),
  `Place()` frees it from solids; 2 s shield (no damage). Stage racing: +5 s penalty (`GameFlow.RecoverPenaltySeconds`).
  Only while racing, not during a repair or a LOADING AHEAD hold, at most every 2 s.
  `RecoverHint`: off the road or in water and under 1.5 m/s for 4 s while racing → "STUCK? RECOVER (key)" and the
  button lit. (The sim keeps the car upright, so there is no roof case.)
- **Welcome card**: first START ENGINE countdown with no `rally.welcomed` in localStorage; pauses like Help;
  goal + controls for the input (`WelcomeCard.Pick`: wheel > gamepad > touch > keyboard); DRIVE, any key, any pad
  button or a tap closes (keys ignored for 0.4 s after opening); HELP has a WELCOME button to see it again.

## Added mid-task (owner via coordinator): tools icon on roadside repairs
- `UI/ToolsIcon.cs`: wrench crossed with a screwdriver, Painter2D vectors in the text colour; on CHANGE WHEEL / PATCH
  RADIATOR and (40 px, amber) in a box beside the repair under way with `RoadsideRepair.WorkText` (TYRE / RADIATOR …) and the bar.

## Steps
- [x] Read lessons, skills, code (keys, HUD, NVDB limits, road queries, CarSim.Reset/Place)
- [x] Pure C#: SpeedLimitRule, Recovery (+ RecoverHint), WelcomeCard; GameFlow.OnRecover
- [x] EditMode tests for each
- [x] GameController.Assist.cs partial (sign, recover, hint, welcome) + small hooks in GameController.cs
- [x] Hud.uxml / Hud.uss / HudController.cs: sign, RECOVER button, welcome card, help rows
- [x] CarController shield (no damage while > 0)
- [x] Docs: Help, unity/README.md controls, CHANGES.md
- [x] Full EditMode suite (795/795); two dev builds; isolated headless Chrome screenshots

## Review
- EditMode: 795/795 green (13 new in HudAssistTests). Dev builds served from scratchpad copies (ports 8743/8744).
- Browser (isolated headless Chrome): 50 sign on Uelands gate, Oslo; 80 on Rv4 (Lunner); log `speed sign: 80 km/h`,
  `60`, `hidden` off the road. RECOVER from forest/grass off Rv4 and at Sundvollen (E16): right-hand lane, facing along
  the road, 0 km/h, sign back. STUCK? RECOVER (BACKSPACE) + lit button after 4 s stopped off road. Welcome card for
  keyboard (desktop) and touch (844×390 phone emulation, card says CONTROLS - TOUCH). Repair buttons with the tools icon
  and the working box (desktop and phone).
- Not shown in a shot: recovering out of a lake (scripted keys never reached the water at Sundvollen); the water case
  is the same code path (stuck = off road or water > 0.3 m), and the sim's own 2.5 s deep-water rescue stays.
