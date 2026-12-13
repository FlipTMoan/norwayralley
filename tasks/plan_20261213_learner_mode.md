# Learner mode (owner 2026-12-13)

_Plan written 2026-12-13. Owner: "Add a learner mode where car is forced to stay on roads"._

## Owner's answers
1. **Soft guide**: near a road edge the steering is pulled back gently, and a firm sideways stop keeps the wheels on the drivable
   surface (an invisible soft kerb): no crash, no bounce, no invisible wall far from the road, no auto-steer.
2. **Gentler car** while on: sliding 0, automatic gearbox, no damage (walls, houses, animals). The saved SLIDING / GEARBOX choices
   are not overwritten; they apply again when LEARNER is off.
3. **No time penalties** while on (red lights, off road, animals, RECOVER, repairs). The clock runs. A speed camera may flash.
4. **Any drivable road counts**: every road, street, track, car park, bridge and tunnel a car may use; not fields, forest, water,
   paths / cycleways / footways, railway beds, pedestrian streets and squares, busways. Not limited to the stage line.
5. **Start screen**: LEARNER: OFF / ON next to SETTINGS / SHARE / ? HELP; localStorage `rally.learner`; `&learner=1|0` sets it for
   one visit (read, never written, dropped from the address bar when toggled); an L badge on the HUD while driving. Changed only
   on the start screen.

## Design
- [x] **What is drivable** reuses the world's own ground queries (`TileWorld.SurfaceAt`'s order: tunnel, deck, ground road out to
  half width + shoulder, junction / area polygons). New: `TileWorld.CarMayDrive(xz)`; `IDrivableRoads` (World, implemented by
  `RoadGraph`; a separate small interface so no test fake of `IRoadQuery` breaks): `CarWay(way)` (not `highway=pedestrian` /
  `busway`) and `PatchAt(p, out closedToCars)`. Junction polygons carry a new `JunctionPatch.NoCars` flag, set for paths,
  railway beds (`RibbonMesh` line polygons) and every paved area but car parks (pedestrian squares). No new road index.
- [x] **Loaded or not**: a probe point whose coarse tile is not ready (ground + roads shown, `GameController.TileReady`) answers
  *unknown*, which the guide treats as free: no push into undrawn road, no block at a tile border while streaming.
- [x] **Core/LearnerGuide.cs** (pure, EditMode-tested with analytic grounds):
  - *Armed* once a wheel stands on known drivable ground and none on blocked ground; every placement (start, `&at=`, R, RECOVER,
    new stage, sink recovery) disarms it. A start off the road: the guide waits until the car reaches a road (no teleport, no
    pull from afar; RECOVER puts it on one).
  - *Steer* (before the sim step): the leading wheels (front forward, rear reversing) are followed along the car's current arc
    (yaw rate / speed) for ~1 s of travel (4-30 m); if a wheel would leave the drivable surface, the arcs bent a little either way
    are tried and the steering is pulled (at most 0.5 of full lock, eased) toward the one that stays on longer, more the sooner
    the edge comes. Nothing under 1.5 m/s. Hysteresis on the side. A dead end (both bends no better) with the edge inside the
    braking distance: a gentle brake assist (forward only, so it never reverses the car).
  - *Kerb* (after the step): a wheel that was not on blocked ground before the step and is after it: the step is bisected back
    to the last pose where it is not (position and yaw), the edge's inward normal is probed around the wheel, the rest of the
    step slides along the edge, the outward velocity is removed (never added: no launch, no bounce) and the yaw rate halved.
- [x] **CarController**: `Learner` (null = off; the game sets the ground probe), steer bias / brake into the input, kerb after
  `CarSim.Step` (before walls), sliding 0 and automatic box while on (Q/E do not switch to manual), damage snapshot restored
  after the frame (walls, houses, animals, rough-ground wear), disarm on every placement.
- [x] **GameFlow.Learner**: one gate for every penalty (red light, off road, animals, RECOVER, repairs); the status messages
  say no `+N s` while on.
- [x] **UI**: `learnerBtn` in the start screen's options row (LEARNER: OFF / ON, filled when on), a learner badge (red L on white +
  LEARNER) under the clock while driving; settings summary, gearbox / sliding notes say LEARNER overrides them.
- [x] **Links**: `&learner=1|0` (also on/off) read by `LearnerGuide.FromQuery`, never written by the game, dropped on toggle.
- [x] Help (Hud.uxml), unity/README.md (controls, links table, a section), CHANGES.md, ARCHITECTURE.md.

## Edge cases
- Streaming (unknown → free), junction mouths and roundabouts (a polygon union; the arc test follows the car's own turn, so a
  turn into a side road is not fought), car parks (drivable polygons), bridges / tunnels (the car's height picks deck or river,
  tube or mountain: probes run with the car's `ReferenceY` set), reversing (rear wheels lead, steering sign from the curvature),
  very low speed (no steer pull, the kerb still holds), RECOVER / R (disarm, re-arm on the road), rooms (local car only).
- Fixed step: `CarSim.Step` substeps at 1/120 s inside a frame; the guide runs once per frame, its easing is per second, so 30 and
  60 fps behave alike (tested).

## Verification
- EditMode: `Core/LearnerGuideTests` (straight road: hard steer off at 50 km/h stays on; 30 vs 60 fps; T-junction turn not
  fought; dead end brakes; unknown ground = free; disarmed start off road; reversing), `Vehicle/LearnerCarTests` (CarSim + guide
  on a FlatGround band: on vs off), `Gameplay` flow penalties, link parsing.
- Browser (dev build): drive=61.11415,10.46053 at ~50 km/h hard steer off, LEARNER ON vs OFF (lateral offset, surface);
  Oslo junction drive=59.91620,10.73900; screenshots start screen 1280×800 and 390×844, badge while driving.

## Review (2026-12-14)

**Done** as planned, with three changes found by measuring:
- The first kerb (cut the step at the edge, take the outward speed away) stopped a car nose-first at the edge (181-530 m/s² in one
  frame, the car pointing 90° into the field). Added the soft kerb before the edge (`Cushion`: outward speed taken over the last
  ~0.35 s, the car turned along the edge at 60°/s about the wheel nearest it) and the hold's own turn (≤ 120°/s). Now 47 of 50 km/h
  kept, peak ~20 m/s², ≤ 2° yaw per frame.
- A wheel left exactly on the boundary was found just past it the next frame (float rounding) and then ignored for good: a 5 mm
  margin inside the edge and a "just past the edge" return path (≤ 1.5 m/s back in).
- In the browser, full lock at 13-17 km/h toward a kerb in Oslo was braked to a standstill as a "dead end": the dead-end test now also
  tries straight on and full lock either way, and the brake works from ~22 km/h only (`FullLockIntoTheKerbAtLowSpeedIsGuidedNotBrakedToAStop`,
  fails on the old code: 2.4 km/h).

**Verification**
- EditMode: 1144 / 1144 (clone of the tree, 2026-12-13 22:5x UTC): `LearnerGuideTests` 9, `LearnerCarTests` 15, `LearnerFlowTests` 2,
  `StartScreenTests` +1. The sim scenarios were tuned first in a `dotnet` harness on csc-built Rally.Core / Track / Vehicle.
- Browser (dev build, headless Chrome, `&learnerlog`): Messenlivegen (primary, 61.10115,10.50501, heading 298) at ~55 km/h, GAS + RIGHT
  held 5 s: OFF → OFF ROAD at +2.5 s, 0/4 wheels on a car surface, 27 m off the centre line; ON → 4/4 wheels throughout, the car's
  centre 4.45-4.49 m from the centre line against a 5.41 m edge (half + shoulder), never OFF ROAD, 43-60 kerb holds, pull −0.50.
  The brief's `drive=61.11415,10.46053` lands on a service road by an industrial yard: same picture (OFF: 0/4 wheels, OFF ROAD, into a
  barn, 13 % damage; ON: 4/4 wheels along the yard's paved edge). Oslo, Kristian Augusts gate → Universitetsgata (`&at=59.916342,
  10.738881,300`): the right turn into Universitetsgata made with LEARNER ON, 4/4 wheels; a turn started 8 m early met the kerb and
  stopped there (soft kerb), then went on with GAS.
- Screenshots: start screen 1280×800 and 390×844 (LOG bar, HOST A ROOM, JOIN clear), driving with the L LEARNER badge (desktop
  under the clock, phone under the MENU row).

**Open**
- The guide's probes are not timed in the browser (`&probe` has no section for them); worst case ~100 ground queries a frame at an edge.
- RECOVER may put the car on a pedestrian street (it uses any road): the guide then waits until the car reaches a car road.
- Only the highway class decides cars-only (pedestrian, busway); `motor_vehicle=no` / `access=no` tracks still count as drivable.
- Held against the edge the car settles with a few-mm (60 fps) / few-cm (30 fps) wobble; no visible jitter in the shots.
