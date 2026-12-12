# Plan 2026-12-11: graphical TIME picker (date and time popup)

Owner: "make the data selector graphical, a popup with winter, summer spring and fall indicated with month names and time
appropriately". "Data selector" = the TIME setting (date and time of day).

## Design
- Popup `timeOverlay` (Hud.uxml, built in code by `UI/TimePickerView.cs`), opened from the TIME row in SETTINGS and a TIME
  button on the start screen. Anchored at the bottom with a light backdrop so the scene above previews the choice.
- Season band: four season groups (WINTER Dec-Feb blue + snowflake, SPRING Mar-May green + sprout, SUMMER Jun-Aug yellow +
  sun, AUTUMN Sep-Nov orange-red + leaf; icons drawn with Painter2D), three month cells each. One row of 12 on wide screens,
  2 x 2 on narrow (portrait).
- Day: a slider 1..days of the month.
- Time of day: a 24 h strip (drag/click/keys), coloured by the sun's elevation for that date and place (night, twilight,
  day), the elevation curve, the horizon, sunrise/sunset ticks; caption SUNRISE hh:mm · SUNSET hh:mm, MIDNIGHT SUN or
  POLAR NIGHT. Oslo time, 24 h.
- Quick picks NOW, DAWN, NOON, DUSK, NIGHT, MIDDAY. On today's date they are the old presets (t=dusk); on another date
  the preset's moment on that date (t=YYYY-MM-DDTHH:MM).
- Summary: "15 FEBRUARY 2027 · 12:00 · WINTER · SUN 14° · SNOW".
- Live preview: each change calls ChooseTime at once (sun position + snow/leaf targets; cheap). Log line on release only.
- Keys: UP/DOWN row, LEFT/RIGHT change, Enter/A apply quick pick, Esc/B/X close (back to SETTINGS when opened there).
- Pure logic `Core/TimePicker.cs`: SeasonOf(month), names, Compose(date, minute) -> TimeChoice, SunDay (samples, sunrise,
  sunset, polar night / midnight sun), Summary. EditMode tests.

## Steps
- [x] Core/TimePicker.cs + tests
- [x] UI/TimePickerView.cs (season band, day slider, time strip, quick picks, summary, nav)
- [x] Hud.uxml/uss: overlay, start-screen TIME button, TIME row opens the popup
- [x] GameController.Time.cs wiring; HandleKeys guards
- [x] Docs: unity/README TIME, Help, CHANGES
- [x] EditMode suite in the lock; dev build; browser shots (1600x900, 390x844, winter snow, Tromsø midnight sun)

## Review
- Build 1 (private clone, in the lock): EditMode 974/975 (the one failure CacheKeepTests, the cache agent's work in
  progress; all 7 TimePickerTests passed); dev build OK. Browser (headless Chrome, Pages layout, port 8611/CDP 9611):
  - Lillehammer `t=2026-07-15T12:00` → popup → RIGHT ×7 to February: the log shows each month live, the winter road
    turns PACKED SNOW in December, the scene goes white (shots/lil_1summer.png vs lil_5winter.png).
  - Phone 390×844 portrait: fits, seasons 2 × 2 (shots/phone_2popup.png).
  - Tromsø `t=2026-06-21T00:30`: strip light all day, MIDNIGHT SUN caption, low northern sun in the scene.
  - Found: RIGHT from DECEMBER went to January of the same year; the panel let the load check show through; the typed
    field's text was pale on white. Fixed: TimePicker.StepMonth / NearestMonth (+1 test), opaque panel, field colours.
- Build 2 (private clone, in the lock, 15:47-16:05 UTC): EditMode 990/990 passed (8 TimePickerTests); dev build OK. Browser:
  NOVEMBER → RIGHT ×3 → 15 FEBRUARY 2027 (year steps on), a mouse click on the strip at 18:00 → 2027-02-15 18:00, dusk
  scene with lit windows; panel opaque, typed field readable; phone portrait again (shots/b2_1popup_feb_dusk.png,
  shots/phone2_popup.png). Shared ProjectSettings / URP asset equal to HEAD after the runs.
- Live vs APPLY: live. A pick costs one sun position and SkyAndTime.Choose; the snow / leaf / lake-ice targets are
  recomputed once (UpdateWinter on the next frame) and eased over ~3 s; the sun's day for the strip (~1.4 ms) only when
  the date or place changes. Nothing reloads, so there is no APPLY button.
- Open: TimeChoice.Next() (the old button cycle) is now unused by the game but kept with its test; no year control in
  the popup (LEFT / RIGHT across December, NearestMonth, or the typed field reach other years); not checked on a real phone.
