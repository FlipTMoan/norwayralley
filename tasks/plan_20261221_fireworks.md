# New Year fireworks — plan 2026-12-21

Owner (2026-12-21): "make and implement a plan for new years fireworks: 1-2 days before and after new years eve there should be
random fireworks going off here and there. But from 20:00 until 01:00 on new years eve it ramps up a lot. With a 5 minutes
climax at 00:00." Times are Norwegian local (Europe/Oslo; the window is in winter time, UTC+1, no DST step).

Realism note: in Norway private fireworks are legal only on 31 Dec 18:00–02:00 (forskrift om håndtering av eksplosjonsfarlig
stoff; many towns ban them in the centre and have a public show at midnight instead). The owner's design (sparse launches on
29–30 Dec and 1–2 Jan too) wins; the sparse days are kept low so the night of 31 Dec stands out.

## Design

**When — `Fireworks.Rate(local)`**, launches per house per hour (`BaseRate` = 0.06 at 1.0):
- 29 Dec × 0.35, 30 Dec × 0.6, 31 Dec × 1, 1 Jan × 0.6, 2 Jan × 0.3; none on other days. Times the hour of the day: mostly in
  the dark evening (17–24 h full, a little by day, almost none 02–09).
- 31 Dec 20:00 → 1 Jan 03:00 the New Year curve replaces it: 20:00 ×1, 22:00 ×3, 23:00 ×6, 23:30 ×12, 23:50 ×25, 23:58 ×40,
  **00:00–00:05 ×150 (the climax)**, 00:10 ×30, 00:20 ×15, 00:40 ×6, 01:00 ×2.5, 02:00 ×0.8, 03:00 → the sparse 1 Jan.
- Public shows in city centres (Oslo, Bergen, Trondheim, Stavanger, Tromsø, Kristiansand, Drammen, Bodø, Ålesund, Fredrikstad;
  approximate harbour / fortress sites): 00:00–00:10, ~2 big shells a second, bursts 150–250 m up, seen up to 15 km.

**Where — real data.** 128 m cells within 2.5 km of the camera (NEAR detail range: 1.2 km) with their OSM/FKB houses (the
birds' house grid, TileBirdWorld.HouseCell): a cell's expected launches = rate × houses × slot. Site = a hashed point in the
cell, off any house (2 m), on the drawn ground, not on the sea. No houses (forest, mountain, sea) → no fireworks. Cells whose
tile is not loaded give nothing.

**What.** Rockets (rising head with a sparkling tail, 1.3–2.4 s, burst 50–110 m up) bursting as peony, chrysanthemum (trails,
gold → colour), willow (gold, long hanging trails), crackle (a cloud of flickering white pops) — colours from a palette
(red, green, blue, gold, silver-white, purple, orange). Cakes ("kaker"/batteries): 15–40 low shots over 10–30 s, small bursts
30–60 m up. Each burst: a short flash, a smoke puff drifting with the wind (20–40 s). A faint point light at the nearest big
burst (≤ 600 m) lights the scene for a moment, at night only.

**Visibility.** Glow × darkness (WindowLights.Darkness of the scene's exposure): by day only smoke and faint flashes. Fog and
precipitation shorten the visibility (exp fall-off with distance); a low deck/fog caps the burst height (bursts above it hidden).

**Sound** (CarAudio, the game's mix and mute): bang per burst, crackle for crackle bursts, thump per cake shot; delayed by
distance / 343 m/s, level by distance; a low rumble loop under the climax scaled by the bursts heard. Nothing until the first
gesture (Started).

**Deterministic.** Every launch comes from an integer hash of the 1 s slot of the scene clock (UTC) and the cell (or the show),
so a friends room (same scene time) sees the same launches at the same places. On a clock jump the last 6 s are replayed so
shells already in the air appear. The device budget thins launches by hash (a phone sees a subset of the desktop's).

**Performance.** One dynamic mesh, one material (Resources/Fireworks/Fireworks.shader, plain vertex/fragment, WebGL 2 safe, no
instancing, no GameObject per burst): 4 vertices per particle holding its start, velocity, birth, life, drag; the vertex shader
moves it analytically (drag toward the wind + gravity), so the CPU writes a burst once (SetVertexBufferData, a range) and never
touches it again. Ring buffer of particles: desktop 8192, NEAR 2048, × (1 − 0.07 × QUALITY step, ≥ 0.4); sparks per burst ×0.6
on NEAR; launches thinned by hash when the expected live particles exceed the ring, far ones (> 500 m) first. Off season: the GameObject is inactive.

**Switches.** `&fireworks=0` hides them (A/B), `&fireworks=N` multiplies the rates (0.1–50, review). Test a moment with the
existing `&t=2026-12-31T23:59`.

## Steps

- [x] Core/Fireworks.cs: Rate (sparse days, hour factor, New Year curve, climax), Shows + ShowRate, Launch planning per cell /
      slot (Poisson from hashes), launch details (kind, colours, ascent), Ballistic (CPU twin of the shader), budget, thinning,
      visibility, cloud cap, sound delay and level, query switch.
- [x] Tests/EditMode/Core/FireworksTests.cs: curve (dates, ramp monotone 20:00→00:00, climax 00:00–00:05 the maximum, taper to
      01:00, none 28 Dec / 3 Jan), Oslo winter offset (23:59 local = 22:59 UTC), determinism (same slot/cell → same launches;
      another slot differs), placement (no houses → none; counts scale with houses), budget by device and step, thinning keeps a
      subset, ballistic matches the closed form, shows only round midnight, query parsing.
- [x] Presentation/FireworksView.cs + Resources/Fireworks/Fireworks.shader: ring mesh, spawn, uniforms (now, origin, wind,
      glow, visibility, cloud cap), flash light, sound queue, debug line.
- [x] Gameplay/GameController.Fireworks.cs: create with the link, ground adapter over TileBirdWorld, NEAR + QUALITY step per
      frame, sounds into CarAudio; CarAudio: bang / crackle / thump clips and the rumble loop.
- [x] Help (Hud.uxml, time section), unity/README.md, ARCHITECTURE.md, CHANGES.md.
- [x] Full EditMode suite; web build; browser shots Oslo 2026-12-31 21:00, 23:59, 00:02 (clear), console errors 0, frame cost.

## Follow-up (coordinator 2026-12-21 evening: the climax was too sparse)

- [x] Steeper ramp: 22:00 ×5, 23:00 ×15, 23:30 ×25, 23:50 ×40, 23:58 ×60, climax ×150, 00:10 ×50, 00:30 ×20, 01:00 ×4.
- [x] Within 1.5 km ×3 on New Year's night, ×2 in front of the camera / ×0.6 behind (Fireworks.CellBoost); stars per burst by
      distance (StarScale); rockets a little higher; desktop ring 16384.
- [x] Distant bursts: one procedural sprite each (shader kind 5) for cells past 1.5 km and for 70 towns out to 25 km (12 km NEAR),
      their own ring (15 %), faint delayed pops.

## Review (2026-12-21)

- EditMode full suite 1573 / 1572 passed / 1 skipped; FireworksTests 12/12. Web build OK (Rally/Fireworks compiles for gles3 and webgpu).
- Bugs found on the way: launch times rounded to 128 s (`slot + float` in float; test caught it); stars drawn but not visible
  (the uniforms went per-material without a UnityPerMaterial block: now Shader.SetGlobalVector); cakes reserved all their future
  shots and clogged the ring (shots are now written a second before they fire); the budget thinned near and far alike, so from a
  street almost nothing showed over the roofs (now near-first, ThinSplit); smoke glowed white at night (now nearly dark).
- Browser (headless Chrome, GTX 1060, Nordstrand 59.8640,10.7880, clear): 00:00/00:02 climax — near bursts over the roofs (peony,
  chrysanthemum, willow, crackle), one every few seconds in a given view; 21:00 — nothing in the view in 20 s (×2 rate);
  13:00 — nothing seen (×0.2, day). 0 console errors. Frame time not measurable on this machine (fireworks=0: 124 ms, on: 99 ms).
- Open: the climax may read sparse from a street (geometry: far bursts hide behind roofs); no distant sky glow beyond 2.5 km.


### Follow-up verification (2026-12-21 ~18:05 UTC)
- EditMode suite: 1575 total, 1574 passed, 0 failed, 1 skipped. Web build OK.
- Browser (Nordstrand, 6 shots each, 0 console errors): 00:02 has 2–5 bursts in every frame (ring full, a few launches dropped as budgeted); 23:30 has about 1 burst per frame (a burst every couple of seconds); 00:30 has 1–2 per frame.
- Wide view from the Ekeberg viewpoint (59.903,10.764) at 00:01: distant sprite bursts along the city skyline plus mid-range bursts. They are small at 3–8 km, as in reality.
