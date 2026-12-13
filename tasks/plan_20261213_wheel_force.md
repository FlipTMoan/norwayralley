# Steering-wheel force feedback and recentring (2026-12-13)

Owner: "the steering wheel should have force feedback and recentering". Wheel: **Logitech G923 for PlayStation/PC**
(USB 046d:c266 / c267). Unity 6 WebGL / WebGPU game in the browser.

## Facts and sources

- The Gamepad API (pad.jslib, `Vehicle/WheelInput`) reads the wheel but has no force feedback (only rumble). Force feedback needs
  **WebHID** (`navigator.hid`): Chrome and Edge on a desktop only. The device chooser (`requestDevice`) needs a user gesture.
- **Ids** (new-lg4ff `hid-ids.h`): `USB_DEVICE_ID_LOGITECH_G923_WHEEL 0xc266` (PC mode), `USB_DEVICE_ID_LOGITECH_G923_PS_WHEEL
  0xc267` (PlayStation mode, what the wheel boots as per the logitech-trueforce-linux-driver wiki). The Xbox G923 (c26d / c26e)
  speaks HID++ and is not handled here (the mainline kernel only knows the Xbox id).
- **Mode** (new-lg4ff `hid-lg4ff.c`): the PS-mode wheel is switched to the G923 PC mode with `f8 09 07 01 01 00 00` on **report id
  0x30** (`lg4ff_mode_switch_30_g923`, "Switch mode to G923 with detach"); it then re-enumerates as c266. In PC mode the wheel takes
  Logitech's **classic G29-style 7-byte commands** (the trueforce wiki: "the G923 PS uses the classic command set on its input
  interface"; it "does not speak 0x8123", i.e. not HID++ force feedback).
- **Commands** (mainline `drivers/hid/hid-lg4ff.c`, the same in new-lg4ff), all 7 bytes, the device's first output report:
  - autocenter spring, `lg4ff_set_autocenter_default(magnitude 0..0xffff)`: 0 → `f5 00 00 00 00 00 00` (off); else
    `a = 0x0c·m, b = 0x80·m` (m ≤ 0xaaaa) or `a = 0x0c·0xaaaa + 0x06·(m − 0xaaaa), b = 0x80·0xaaaa + 0xff·(m − 0xaaaa)`;
    `a >>= 1` (every wheel but the MOMO); send `fe 0d a/0xaaaa a/0xaaaa b/0xaaaa 00 00`, then `14 00 00 00 00 00 00` (on).
  - constant force, `lg4ff_play` FF_CONSTANT: `x = level + 0x80` clamped 0..255; `x == 0x80` → `13 00 00 00 00 00 00` (slot off);
    else `11 08 x 80 00 00 00`.
  - stop all: `f3 00 00 00 00 00 00` (new-lg4ff `lg4ff_stop_effects`; the high nibble is the slot mask, 3 = stop).
- **Direction** of the constant force (which of 0x00 / 0xff pulls the wheel right) is not stated in either driver; the game
  sends + (right) as x > 0x80 and `&wheelflip=1` (stored in `rally.wheelforce.flip`) turns it round. **Unverified without the wheel.**
- Report id / length in PC mode are not stated either: the jslib takes the output report from `device.collections` that is 7 bytes
  long (else the first one) and pads to its length.

Sources (read on the web, nothing downloaded):
- https://raw.githubusercontent.com/torvalds/linux/master/drivers/hid/hid-lg4ff.c (lg4ff_play, lg4ff_set_autocenter_default, lg4ff_set_range_g25)
- https://raw.githubusercontent.com/torvalds/linux/master/drivers/hid/hid-ids.h (no c266 / c267 in mainline)
- https://github.com/berarma/new-lg4ff — README (G923 PS4/PC c267 / c266 supported), `hid-lg4ff.c` (mode switch, slots, f3), `hid-ids.h`
- https://github.com/mescon/logitech-trueforce-linux-driver/wiki/G923 and …/wiki/Protocol-Specification (boots as c267, classic commands, no 0x8123)

## Design

- [x] `Core/WheelForceModel` (pure, EditMode `WheelForceModelTests`): spring 0.15 parked → 1 from ~90 km/h × the level's cap;
  self-aligning torque `x·e^((1−x²)/2)` of x = front slip / peak (peak 0.09 rad asphalt, later on loose ground) × surface factor
  (gravel 0.75, off road 0.6, ice 0.15) × a fade-in 2–10 m/s; texture (two sines, 6–18 Hz, gravel 0.5 / off road 1, none on
  asphalt); jolts (−1..1, decay 80 ms); stopped / not driving / airborne: no pull, the safe spring (0.3); caps LIGHT 25 %,
  NORMAL 40 %, STRONG 60 % force (springs 30 / 45 / 60 %); smoothing 40 ms (torque), 250 ms (spring).
- [x] Inputs read, physics untouched: `CarState.Speed`, the front slip `atan2(VR + FrontAxle·YawVel, VF) − SteerAngle` (CarSim's own
  formula), `SurfaceKind`, `Grounded`, `Crash` (m/s into a wall, /12), `LandingImpact` on touch-down, a front wheel's compression
  rising > 4 cm in a frame (kerb, pothole; the side hit kicks first). `Resets` and the countdown reset the model.
- [x] `Plugins/WebGL/ffb.jslib`: state 0 no WebHID, 1 no wheel, 2 choosing, 3 connected, 4 switched mode, 5 open failed.
  `getDevices()` at start (a granted G923 opens by itself), `connect` / `disconnect` events, `requestDevice` filtered to exactly
  046d:c266 and 046d:c267 (the Unifying receiver 046d:c52b on this machine is never touched). CONNECT calls `requestDevice` at
  once (Chrome keeps the click's transient activation for the frame Unity handles it in); refused for want of a gesture → the
  chooser opens on the next click / tap / key (capture listener, like tilt.jslib). Sends: one job at a time, the next one ~16.7 ms per report later (≤ ~60 reports/s; a spring's two reports go together),
  only on change (spring in 1/64 steps), spring and force take turns. Safe (pause from C#, `visibilitychange` hidden, `pagehide`,
  `beforeunload`): `f3` + the safe spring at once, and nothing more until visible and driven again.
- [x] `Vehicle/BrowserWheelForce` (DllImports, no-ops outside WebGL), `GameController.WheelForce` (rows, per-frame update; paused
  `Time.timeScale == 0` → Safe(0.3) once; OFF → Safe(0): stop and spring off).
- [x] SETTINGS > CONTROLS rows `wheelForceBtn` (WHEEL FORCE: level, localStorage `rally.wheelforce`, default NORMAL) and
  `wheelConnectBtn` (shown while WebHID exists and no wheel is connected). Both hidden without WebHID unless the Gamepad API saw a
  wheel (then the note says Chrome / Edge on a computer).
- [x] Docs: Help (P row, O row), unity/README.md (CONTROLS paragraph, `&wheelflip=` row), CHANGES.md, ARCHITECTURE.md (+ mermaid).

Shared files touched (small, late): `GameController.Settings.cs` (3 calls), `GameController.cs` (1 call), `Hud.uxml` (2 rows,
help text). Not touched: index.html, dom.jslib, CarController, CarSim.

## Owner's test checklist on the real G923 (Chrome or Edge on the PC)

1. Plug in the G923 (PS/PC switch on the wheel at PS if it has one; G HUB may stay closed). Open the game, SETTINGS (O) >
   CONTROLS: **CONNECT WHEEL FORCE** → the browser lists "G923 …" → pick it, Connect. Console (F12): `wheel force: connected …
   (046d:c266), report id N, 7 bytes`. If it says `PlayStation mode … switch to PC mode sent`, the wheel resets: press **CONNECT
   WHEEL FORCE AGAIN** and pick it again (then P to learn the pedals if asked).
2. Start screen, wheel turned to ~90° and let go: it should return to straight, moderately (safe spring).
3. Drive slowly (< 20 km/h): the wheel is light. At 90+ km/h on asphalt it is firm and centres strongly.
4. A long right-hand bend at speed: the wheel should pull **back to the left** (towards straight). **If it pushes further into
   the bend** (wheel runs to full lock by itself): the direction is wrong — reload with `&wheelflip=1` once (stored), check again.
5. Provoke understeer (too fast into a tight bend): the wheel should go noticeably lighter while the fronts slide.
6. Gravel road and off road: a fine buzz/shake; none on asphalt. Ice in winter (`&t=2027-01-20T12:00` on a frozen lake): very light.
7. Hit a wall / land a jump / run over a kerb: a short knock.
8. Open Help (H) or SETTINGS (O) while cornering: every pull stops at once, the wheel just centres. Switch tab (Ctrl+Tab) while
   cornering: the same. Close the tab mid-bend: the wheel must not keep pulling (only the moderate centring).
9. WHEEL FORCE: LIGHT / NORMAL / STRONG feel lighter / stronger; OFF: the wheel goes completely limp (spring off too).
10. Reload the page: the wheel is connected without asking again (console `connected`), level as chosen.
11. Unplug the wheel while driving: no error, the rows show CONNECT again; plug it back: connected again without the chooser.
12. If nothing happens at all: copy the console's `wheel force:` lines (and `send failed:` if any) to me.

## Review (2026-12-13)

- EditMode (own clone, dev-build job): 1143 / 1143 passed, `WheelForceModelTests` 11/11 among them (also run beforehand in a dotnet harness).
- Dev build in an isolated headless Chrome with the fake `navigator.hid` (scratchpad `wheelffb/ffbgame.py`, 1280×800): a granted
  c266 opens at load (`f3`, spring 0.3); SETTINGS shows WHEEL FORCE (NORMAL → STRONG → NORMAL logged and stored), CONNECT hidden
  once connected; with no wheel granted CONNECT WHEEL FORCE shows, Enter on it opens the chooser once (filters c266 / c267) and
  connects; without WebHID both rows are hidden and nothing throws. Countdown: no reports (spring already 0.3). Driving 11.6 s:
  168 reports (14.5/s), the spring stepping up with speed, small aligning forces; Help → `f3` + spring 0.3 at once and nothing
  while paused; hidden tab and `pagehide` the same. No page exceptions from the game (one UnityCache warning of the local server).
- ffb.jslib in an isolated headless Chrome with a fake `navigator.hid` (scratchpad `wheelffb/ffbunit.py`, 43 checks): bytes for
  springs 0…1, forces −1…+1, stop, mode switch equal to an independent Python port of the lg4ff formulas; 2 s of changing forces
  with a Set every ~1 ms → ~50 reports/s, never two within 16.9 ms; unchanged values → one report; hidden tab, pause and
  `pagehide` → `f3` + spring at once, nothing while hidden; no WebHID → state 0, no exceptions; only c266 / c267 opened.
- Unverified without hardware: the force's direction, whether the PC-mode output report has a report id other than 0, whether
  Chrome keeps the permission across the PS → PC mode switch, how strong 40 % feels, and whether sends issued in `pagehide`
  reach the wheel before the page dies (if the browser or the tab crashes, the last constant force stays on the wheel until it
  is replugged or another program resets it — the classic protocol has no timeout).
