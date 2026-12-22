# AI opponents: chase race on the route (A) and bumper tag in free drive (B) (plan, 2026-12-18)

Owner (2026-12-18): "Make a plan: Is there some way to make an artificial oponent car, which increases the fun of driving
the car. maybe n oponents, having to pass them? the opponents should have some sort of intelligence. I imagine two modes
A) chase along chosen route, and B) Bumper/Touch in free driving mode, trying to find the other cars and bump into all of
them one at a time."

This is a plan only. No code has been written. It is based on the code at main 7ecdeb7.

Skills used, by phase (§9): `author-real-road-stages`, `model-rally-cars`, `build-car-garage`, `build-roadside-actor-system`
(the contract only), `design-driving-hud`, `build-driving-audio`, `tune-driving-cameras`, `optimize-web-frame-time`,
`build-mobile-driving`, `test-driving-game`, `keep-game-changelog`.

Read `tasks/lessons.md` before building, in particular:
- 2026-12-10 (the fast sim harness: tune `CarSim` outside Unity in about 1 s a run, then confirm once in Unity);
- 2026-12-08 (a regression test must fail first);
- 2026-12-11/12 and 2026-12-16/17 (wasm heap: only the peak counts; measure past "game ready"; measure NEAR on a phone width);
- 2026-12-17 (animal rates: tune on real routes, not hand-made stretches);
- the `pkill -f`, shared-tree, clone-from-HEAD and `git add -A` notes.

## 0. Decisions in one screen

| Topic | Decision (recommended; owner questions in §10) |
|---|---|
| Mode A: RACE | On a stage (OSRM route, saved or tourist route, endless `RoadWalk`): N AI cars start on the grid ahead of you (`Net/StartGrid` slots, you last). You win by finishing first, so you have to pass them all. The stage clock, pace notes and finish gate stay as they are. |
| Mode B: TAG | In free drive: N AI cars drive around an arena of real roads around the start. The HUD points at one target at a time. Touching it tags it ("TAGGED 2/4"). The clock stops at the last tag. The AI runs away, uses junctions and side streets, and is held to a speed you can catch. |
| AI driver | One pure C# driver `RaceDriver` beside `Vehicle/ScriptedDriver`. It outputs `CarInput`, so it uses the same pedals and wheel as the player. It follows a racing line inside the drawn road width, with a speed profile from curvature × grip (surface, winter road, tyres) and braking points from look-ahead. It also has passing, blocking, avoidance, recovery and a seeded personality. |
| Physics | **Hybrid LOD (recommended).** Near the player (≤ 300 m, ground loaded), each AI car runs the same `CarSim.Step`, `CarSpec` and `CarDamage` as the player: same grip, same mistakes, same damage. Far away, or where the ground is not streamed, it runs a cheap kinematic progress model along its path, calibrated against the physics. The handover happens out of view. |
| Looks | The AI cars are the garage cars themselves (`CarKind`: Porsche, Volvo240, Ranger, …), instanced from the prefabs that `GhostCarView.Prefabs` already holds, so no new art. Each AI car gets its own paint and a name tag. |
| Contact | `Net/CarContact` (SAT box, impulse, push share, `ContactBook`) is reused unchanged, with the AI car as the "other car". Damage works the same as with friends in a race. In tag mode it is reduced (Q1). |
| Rooms | Not offered in a room until P3. In P3 the host simulates the AI and sends it on a new `opp` message. Guests draw the AI cars like ghosts and hit them with `CarContact`. A guest's bump goes to the host. A lock-step "deterministic per seed" copy on every client is rejected (§6.4). |
| Links | `&mode=race\|tag`, `&opp=N`, `&skill=easy\|normal\|hard`. The roster comes from the stage's seed, so the same link gives the same opponents. |
| Budgets | Phone (NEAR): N ≤ 3 with ≤ 2 under physics, ≤ 1.5 ms per frame, ≤ 3 MB heap. Desktop: N ≤ 7 with ≤ 4 under physics, ≤ 1.0 ms per frame, ≤ 15 MB. All these numbers are estimates until the P0 gate measures them (§7). |
| Code | A new assembly `Runtime/Opponents` (`Rally.Opponents`, pure, referencing Core, Track, Vehicle and Roads), plus wiring in `Gameplay/GameController.Opponents.cs` and tests in `Tests/EditMode/Opponents`. It is not an Actor kind (Actors stay animals, owner 2026-12-08). It copies the Actors contract: a pure sim, events out, a separate view. |

## 1. What exists today (grounding)

**The car.**
- `Vehicle/CarSim` is a pure static step: `CarSim.Step(ref CarState, in CarSpec, in CarInput, IGround, IRoute, ReadOnlySpan<WallBox>, dt)`. It substeps at 120 Hz (`SubstepDt`, `MaxSubsteps` 8).
- `CarController` binds it to the scene. Per frame it reads input, or the `Driver` when one is set (`ScriptedDriver.Drive(state, Route)`). It sets `ILayeredGround.ReferenceY` (bridges and tunnels), runs the learner guide, steps the sim, then does the PhysX solids (`SweepWalls`, `PushOutOfHouses`, `ResolveCollisions`).
- Several cars are possible because the sim is pure and holds no shared state.
- `CarSpec.For(CarKind)` covers 9 cars (Porsche, Buggy, Carrera, Turbo930, Volvo240, Ranger, Mv6, Baja, Type736), with `BodySize`, `BodyZ` and `Mass`.
- Grip: `CarSpec.Asphalt/Gravel/Offroad` surface models and `TyreGrip.Apply(surface, kind, WinterRoad, Tyres)`.
- Damage: `CarDamage` sits in `CarState`. `CarController.CarHit` is static, so it works on a bare state.
- `Recovery` (RECOVER, `PenaltySeconds` 5).

**Driving input.** `CarInput` holds Throttle, Brake, Steer, Handbrake, Tyres and Winter.
- `ScriptedDriver` does pure pursuit on an `IRoute` at a target km/h. `PreviewShots -previewDrive` uses it.
- Learner mode: `Core/LearnerGuide` steers along the arc and keeps the car on the drivable surface, and the kerb holds it there. `CarController.LearnerInput` and `LearnerKerb` are static.

**Roads.**
- `Roads/RoadGraph`: `RoadLink` has `From/To`, `Points`, `Heights`, `Length`, `Curvature`, `RoadClass`, `Paved`, `Barred` and `Tunnel`, read through `LinksFrom(node)`.
- One-way: `RoadGraph.OnewayOf` / `WayOneway(way)`. `RoadPolyline` carries `Kmh`, `Lanes`, `Oneway` and `Roundabout`. These are not yet on `RoadLink`; traffic P0 adds them (§6.1).
- Lookups: `Nearest(Utm33, limit, out RoadHit)` gives Point, Tangent, RoadY, Half, Surface, Bridge, Tunnel and Bank. `TileWorld.RoadUnder` and `CarMayDrive`.
- Phones: road regions of 1 coarse tile (≈ 2 km) and `KeepIdle` 0 (`GameController.PhoneBudget`). The graph exists only around the car.

**Stages.**
- `Track/StageRoute` samples carry E/N, S, Y/RoadY, `EdgeL/EdgeR` and Surface, so the road width is along the line.
- `Track/PaceNotes` (turns, severity), `Track/RoadWalk` (seeded endless stage, 5 km sectors, ferries barred), `Core/ProfileCurvature` (crests).
- `Gameplay/GameFlow`: Countdown, Racing, Finished, StageTime and penalties. `FinishGate`, `RoadArrow`.

**Free drive.** `Gameplay/FreeDriveSectors` (sectors keyed and seeded by way and junctions). `RoadGraphEdges` adapts the graph.

**Friends rooms.**
- `Net/Session`: `StateRateMs` 80; `SendBump`, `SendSky`, `SendGo`.
- `GhostTrack` interpolates. `GhostCarView` instantiates the garage prefab per peer, with `OnLabel` and `OnPaint`.
- `ClockSync`, `StartGrid` (`MaxSlots` 16, `Gap` 7 m), `TeamStatus` (the TEAM overlay: names, health, gaps).
- `GameController.CarContact`: `PeerBox`, push-out, impulse, `bump`.
- `GameController.MapCars` (car icons on the MAP).

**Actors.** `Actors/ActorManager.Live` (`CrossingActor`). Hits are tested against the player's disc only.

**Rules.**
- `World/Signals/RedLightWatch` + `SignalCycle.MustStop` (10 s penalty on stages, `GameFlow.RedLightPenaltySeconds`).
- Speed cameras fine in NOK only, with no time penalty (`SpeedCameraSystem`).

**Traffic plan** (`tasks/plan_20261212_traffic.md`, P0–P4 all open): kinematic IDM cars, `RoadLink` fields, `TrafficNet`, OBB contacts. It is not built yet.

**Phone memory** (`tasks/plan_20261216_phone_memory.md`): NEAR Oslo at 1.0–1.3 GB wasm heap against a 0.9 GB target. Every MB counts.

## 2. Goal and fun

### 2.1 Mode A: RACE ("chase along the chosen route")

What makes it fun:
- **Passing on real Norwegian roads is hard and readable.** You find a straight, a wider bit or a junction mouth, out-brake them into a hairpin, or tap a bumper.
- Opponents have **names and characters**. One is careful, one blocks, one is fast but makes mistakes. You learn them.
- A **visible goal**: "P4 → P1", with the gap ahead in seconds.
- **Short stages work**: 5–15 km takes 4–10 minutes.

The race:
- **Start.** Grid race from a standing start. The countdown is the existing `GameFlow` Countdown. N opponents take `StartGrid` slots 0..N-1 and you take slot N (last). The grid bends with the road, as `PlaceOnGrid` already does.
- **Position.** Everyone's progress is `S` along the stage line: `IRoute.Nearest(..).S` for you, the path S for the AI. Ties break by time at S.
- **Gaps.** Each car logs when it passed each 25 m mark (a ring of floats). The gap to the car ahead is that car's time at your S, minus now.
- **Finish.**
  - The `FinishGate` finish works as today.
  - Opponents finish by S ≥ length.
  - The result is a position table: place, name, car, time or DNF, gap.
  - When you finish ahead, the opponents still out there are run to the line in the kinematic model at once. Their times are labelled as projected ("≈").
  - When you finish last, the race ends at your finish. Every other result is already in.
- **Penalties.** Opponents get the same penalties the player gets (RECOVER 5 s, red light 10 s, §6.2). The table shows total time.
- **Endless stage.** The opponents follow the same `RoadWalk` line as it grows. The race has a set length: `&len=` km, or 10 km by default. The finish is placed on the walk at that S.
- **Score.** Finishing position. A best position per stage link is saved locally (`localStorage rally.race.best`). Top-10 times with opponents are a separate question (Q9).

### 2.2 Mode B: TAG ("bumper / touch in free drive")

What makes it fun:
- A **hunt**: read the map, guess where it will turn, cut through a side street, corner it in a dead end.
- **Short, replayable rounds**: 3–8 minutes in a town you know.
- **Catchable but cheeky**: it brakes late, ducks into a car park road, sits still behind a house, then bolts.

The round:
- **Arena.** A circle around the free-drive start:
  - radius 500 m on NEAR, so the whole arena stays inside the ≈ 1 km of streamed roads wherever you are in it;
  - radius 1 200 m on FULL.
  The boundary is drawn as a faint ring on the MAP and shown on the HUD as "EDGE" when you are near it. Roads leading out are allowed for the player, but the AI never takes them.
- **Targets.** N cars spawn on public roads in the arena, 200–450 m from you and out of view, seeded by the start. One target is active at a time:
  - its name tag is lit in its paint;
  - the HUD shows an arrow on the screen edge, the straight-line distance, and the road distance once known.
  - The other cars drive around as decoys. Touching them does nothing (Q2).
- **Tag.** Any `CarContact.Overlap` with the active target at a closing speed ≥ 1 m/s, or any overlap lasting 0.5 s.
  - The tagged car puts its hazard lights on, pulls over, stops and fades out after 10 s.
  - The HUD flashes "TAGGED 2/4 · 1:42".
- **End.** The last tag stops the clock and shows a result card: total time, split per target, the longest chase, damage. A best time per start link is saved locally.
- **Fail state.** None. A soft "GIVE UP" is on the menu. A round has a 15 min cap, then shows "TIME OUT 2/4".

### 2.3 Difficulty (`&skill=`, OPPONENTS row in SETTINGS)

| | EASY | NORMAL | HARD |
|---|---|---|---|
| Race: grip use (share of the profile's limit) | 0.80–0.86 | 0.86–0.93 | 0.92–0.97 |
| Race: mistakes per 10 bends | 1.0 | 0.5 | 0.2 |
| Race: blocking | never | one move per straight, aggressive drivers only | one move, any driver |
| Race: courtesy ("let by" after 6 s right behind on a straight) | yes | careful drivers only | no |
| Tag: speed cap | 45 km/h | 60 km/h | 75 km/h |
| Tag: flee look-ahead | 1 junction | 2 | 3, and it hides |
| Catch-up (§3.6) | on | on | off |

Default: NORMAL. Learner mode forces EASY behaviour for blocking and contact (§6.6).

### 2.4 HUD and screens (`design-driving-hud`, `build-mobile-driving`)

- **Race.**
  - A position chip "P3/5" in the upper left, beside the stage clock.
  - Under it, the gap ahead and behind ("+1.8 s ▲ NILS · −0.6 s ▼ KARI").
  - Name tags over cars within 150 m, reusing the ghost label (`GhostCarView.OnLabel`).
  - A list in the TEAM overlay style (`Net/TeamStatus`) on Y.
  - On a phone, the chip and one gap only.
- **Tag.**
  - A target arrow on the screen edge, pointing to the target in screen space and clamped to the safe area.
  - Distance in m, and the count "TARGET 2/4" with the target's name and paint.
  - A small radar (a disc 120 px, or 90 px on a phone) with blips within 600 m: the active target bright, decoys dim, north-up or heading-up as the camera is. It is drawn by a `VisualElement` `generateVisualContent`, with no texture.
- **MAP.** The opponents are added to `MapCars()` as icons in their paint. In tag mode, the arena ring is drawn there too.
- **Start screen.** A MODE row (FREE · RACE · TAG, with RACE shown only when a stage is chosen and TAG only for free drive), an OPPONENTS row (0–N), and a SKILL row. They follow the `StepSetting` pattern, keyboard, touch and pad.
- **End screens.** The race table, or the tag card. RESTART reruns with the same seed. NEW OPPONENTS reseeds.
- Every popup has the red X (memory: popup-red-close-cross).
- **Help.** A short "RACE AND TAG" paragraph.

## 3. The AI driver ("some sort of intelligence")

All of it is pure C#, in Rally.Opponents. The tests drive it in a bare `CarSim` (the lessons 2026-12-10 harness).

### 3.1 Path

- **Race.** The path is the stage line (`StageRoute.Samples`, or the `RoadWalk` line as it grows).
- **Tag.** The path is a chain of graph links chosen by the flee planner (§3.5). It is turned into the same sample form: E/N, S, RoadY and the half width from `RoadHit.Half` or NVDB.
- A `PathBuffer` (ring of samples every 2.5 m, about 1 km ahead) is shared by both modes. The racing line and speed profile are built in sectors of 500 m, sliced with `Core/WorkBudget`.

### 3.2 Racing line inside the road

- **Corridor.** For each sample, the corridor is [−EdgeL + m, EdgeR − m]:
  - m = car half width + margin;
  - margin = 0.5 m, or 0.3 m for an aggressive driver;
  - on a two-way road the AI may use the whole carriageway (it is a closed stage), so the corridor spans both lanes;
  - in tag mode, on public streets, it stays in the right half except to cut a bend (Q6).
- **Line.** Iterative relaxation (a few passes of "move each point toward the midpoint of its neighbours, clamp to the corridor"). This is a minimum-curvature approximation, O(n) per sector. Personality adds a bias: the late-apex share.
- **Height.** RoadY from the samples. The car's own ground comes from `IGround` when it is under physics.

### 3.3 Speed and braking

- **Curvature.** κ(s) of the racing line comes from three-point circles over ±6 m, smoothed.
- **Grip.** μ(s) = `TyreGrip.Apply(surfaceModel(sample.Surface), kind, winter, tyres).Mu × Peak`. The AI uses the player's tyre choice and the `WinterRoads` value the player gets at that place (fair and the same season).
- **Limit speed.** v_lim(s) = √(μ·g·skill / |κ|), capped by:
  - the car's top speed in its gear model (`CarSim.GearWheelSpeed` top gear);
  - the crest speed √(g·R_crest) from `ProfileCurvature`, so it does not fly off crests the player would;
  - `CarSim.GravelMaxSpeed` and the damage caps (`FlatSpeedCap`).
- **Braking points.** A backward pass with braking deceleration a_b = 0.85·μ·g·skill, and a forward pass with acceleration from the engine torque curve (`CarSim.EngineTorque`). This is the classic lap-time profile. Because it looks ahead the whole profile, braking starts early enough by construction.
- **Control.**
  - Throttle and brake from a PI on (v_profile(s + v·0.3 s) − v).
  - Steering by pure pursuit on the line, with look-ahead 6 m + 0.6 s·v, plus yaw-rate damping.
  - A slip guard: if |rear slip| > the spec's `SlipFull`·0.6, the throttle is eased.
  - Handbrake only for hairpins (`TurnSeverity.Hairpin`) on gravel, by personality.
- **Calibration test** (P0): on a real fixture stage, the AI at skill 1.0 laps within ±5 % of a reference. The reference is the best of `ScriptedDriver` tuned per bend, or a recorded human drive (see §8.1).

### 3.4 Traffic between cars: passing, blocking, avoidance

Each AI car looks at the cars within 80 m ahead and 40 m behind along its path: the player, other AI cars and (P3) ghosts, each as `CarBox` + velocity.

- **Following.** Keep time headway ≥ 0.4 s (aggressive) to 0.8 s (careful). This uses the IDM gap term from traffic plan §2.2, with the same formula but racing parameters.
- **Passing.** Start when all of these hold:
  - the car ahead is slower than our profile by > 3 km/h over the next 150 m;
  - the corridor beside it has ≥ car width + 0.6 m free on one side for the time the pass needs (closing speed and overlap length);
  - there is no bend with v_lim < our speed inside that span.
  The AI then picks that side as a lateral offset target, blended over 1.5 s. On a narrow one-lane road (Half < 2.6 m) the AI does not try. It waits for a wider bit or a junction mouth, or for a mistake by the car ahead.
- **Blocking** (only drivers with aggression > 0.5, never against a learner): one move toward the attacker's side when the attacker is within 10 m behind on a straight. It is held until the braking zone. There is no second move and no swerve under braking. This is the classic fair rule and it reads well.
- **Courtesy.** A careful driver at EASY/NORMAL who has the player right behind (< 12 m) for 6 s on a straight moves to the right half and lifts by 10 %.
- **Avoidance.**
  - A time-to-contact test against each box. If TTC < 1.2 s, brake and steer to the freer side.
  - A car that is already stopped or crashed ahead is an obstacle in the corridor.
  - AI cars never ram on purpose in race mode. In tag mode the AI only flees.
- **Animals.** Each `CrossingActor` in `ActorManager.Live` within the corridor ahead is an obstacle: brake to stop before it. Animals are tested against the player only today (the disc in `ActorManager.Update`). P3 decides whether AI cars can hit them (§6.3).

### 3.5 Tag mode: fleeing on the road graph

- **Flee field.** Every 1.5 s (sliced), a Dijkstra over the arena's links gives the road distance from the player's road position, D(node). The arena holds a few hundred to 3 000 nodes, so the cost is small and the arrays are reused.
- **Route choice.** At each junction (planned 1–3 junctions ahead, per skill) the target picks the outgoing link that maximises
  score = D(end node) + 40·(number of exits at the end node) − 200·(dead end within 150 m) − 400·(outside the arena) − 150·(towards the player's heading cone).
  Ties are broken by a seeded die, so it is not predictable to the metre. The die is never used again for anything else.
- **Rules.** It never takes a one-way street the wrong way or a barred, private or pedestrian link. This needs the traffic P0 `RoadLink` fields (§6.1). It may do a U-turn (a three-point turn with reverse) when the player blocks the link ahead.
- **Hiding** (NORMAL with a 30 % chance per opportunity, HARD always). When the target is not in the player's view (out of the camera frustum, or more than 250 m by road) and it passes a side street or a car park road (`highway=service`), it may pull in and stand with its lights off for 5–20 s. It bolts when D < 120 m.
- **Catchable.**
  - Its speed cap is set by skill (§2.3).
  - Its cornering uses grip ≤ 0.85.
  - "Tired": after 25 s with D < 80 m it slows by 15 % for 10 s, and the HUD says "KARI IS TIRING".
  - It cannot leave the arena, and the arena is finite.
- **Decoys.** They drive a calm loop: a seeded random walk on the arena's links at the speed limit. They do not flee unless the player comes within 30 m.

### 3.6 Mistakes, personality and catch-up

- **Personality.** A seeded profile per opponent: Skill (grip use), Aggression (headway, block, pass margin), Consistency (mistake rate) and Line (late-apex bias).
- **Roster.** About 12 fixed characters with names, a home region and a favourite car (Q7). For example, "Kari (Volvo 240, calm, never blocks)" or "Ola (Porsche 930, fast, makes mistakes)". The seed of the stage link picks N of them and the starting order.
- **Mistakes.** Per bend, with probability (1 − Consistency)·skillRate, one of:
  - brakes 8–15 m late, so it runs wide or slides;
  - misses the apex by 1 m;
  - in winter, a half spin.
  The real physics carries it out: the mistake is only an input change. The dice are seeded per (opponent, bend index), so the same stage with the same seed gives the same mistake chances.
- **Catch-up** (optional, honest, labelled in SETTINGS as "CATCH-UP ON"). On EASY/NORMAL:
  - an AI car more than 6 s behind the player gets up to +4 % grip use;
  - one more than 10 s ahead gets −4 %.
  It never changes the physics, never teleports and never gives speed over the car's top speed. It is off on HARD.

### 3.7 Recovery

- **Off the road.** Off means `TileWorld.RoadUnder` false and the wheels on Offroad for 2 s.
  - Steer back toward the nearest line point at reduced speed.
  - If it is stuck (v < 1 m/s with throttle for 3 s): reverse 1.5 s with the opposite lock, then go forward.
  - Still stuck after 2 tries, or in deep water (the `CarSim` sink reset): RECOVER with `Recovery.Pose`, only when out of the player's view and more than 60 m away. It costs `Recovery.PenaltySeconds` in race mode, the same rule as the player.
- **Wrecked** (`CarDamage.Wrecked`): DNF in race mode. In tag mode it counts as tagged.
- **Counters.** Every recovery is counted for the surveys: off-road metres, stuck events, recoveries.

## 4. Physics: same sim near, kinematic far (decided, LOD)

| | Near (≤ 300 m from the player, ground loaded) | Far (> 400 m, or not loaded, or more than the tier's physics slots) |
|---|---|---|
| Model | `CarSim.Step` with its own `CarState`, its `CarSpec`, `RaceDriver` input, the player's tyres and winter. `ILayeredGround.ReferenceY` is set per car around its step, as `CarController.Update` does. | s += v_profile(s)·k·dt along the path, where k is the calibrated physics/profile ratio for this car and skill (measured in P0, around 0.95). The mistake dice add the time a mistake would cost. |
| Solids | No PhysX. Houses through `ISolidGround.FootprintPush` (CPU, already used by the player's car), trees are ignored (the AI stays on roads), and car-to-car contact through `CarContact`. | None. |
| Drawn | The full prefab (LOD as the player's car). | Not drawn beyond 600 m. Between 300 and 600 m it is drawn at the kinematic pose. |

- **Handover.**
  - Far → near: when the car comes within 300 m of the player and its spot is loaded, it gets pose = path(s) + racing offset, velocity = v_profile, and a matching gear.
  - Near → far: beyond 400 m and out of the camera frustum.
  - The 100 m gap between the two thresholds stops it flicking back and forth.
- **Why hybrid.**
  - The fun near the player needs the real physics: slides, contact and damage that react like the player's own car.
  - Running physics for cars 2 km away costs CPU for nothing. Their ground may not even be loaded: in NEAR there is no `HeightGrid` there.
  - Kinematic everywhere would feel fake in a pass.
  - Physics everywhere breaks on phones and where the ground is not streamed.
- **The rejected alternatives.** "Physics everywhere" is fair but impossible beyond the streamed ground. "Kinematic everywhere, as traffic" is cheap but slides and contact would look scripted.

## 5. Interaction with existing systems

### 5.1 Code dependencies and reuse

- **Traffic plan.** Reuse, do not duplicate:
  - the `RoadLink` fields `Oneway`, `Kmh`, `Half`, `Lanes` and `Access` (traffic P0). Tag mode needs one-way and access, so this item is moved earlier and shared;
  - the IDM gap term as a small shared static (`Idm`), to live in Rally.Traffic or Core, whichever lands first;
  - OBB contact = `Net/CarContact`. Both plans use it; the traffic plan's own OBB test should call it too.
- **Traffic itself** (when built) treats AI opponents like the player: they are virtual leaders and obstacles. Opponents treat traffic cars as obstacles in the corridor. Traffic stays OFF on stages by default (owner 2026-12-12), so in race mode they rarely meet.

### 5.2 Traffic lights and rules

- **Race (a closed stage).** The AI follows the same rules the player is judged by.
  - It stops for a red when `SignalCycle.MustStop` says so and it can stop at ≤ 0.8 g. Otherwise it goes through and takes the same 10 s, through its own `RedLightWatch` instance.
  - It ignores speed limits, as the player may (cameras only fine in NOK).
- **Tag (public streets).** Lights are treated the same way. Speed is capped by the tag cap (§2.3) and never above limit × 1.3 (Q4).

### 5.3 Animals and moose

AI cars brake for live actors (§3.4). Animals keep reacting to the player only. Whether AI cars can hit animals (`ActorManager` testing extra discs, P3) is optional.

### 5.4 Ferries and tunnels

- **Ferries.** Race mode refuses a route with a ferry leg: P1 checks what `StageRoute` does with an OSRM ferry step today. In that case the start screen says "RACE: NOT ON ROUTES WITH A FERRY". The arena in tag mode never includes a ferry, since ferries are not links.
- **Tunnels and bridges.** The path is the graded line. Under physics, `ReferenceY` per car makes the tube floor and the deck answer, as for the player. Kinematic cars sit on RoadY. No handover happens inside a tunnel; it waits until the mouth.

### 5.5 Friends rooms (P3)

- Host-simulated. The host runs every AI car. Near or far is judged against the *nearest player*, using the peers' last poses. A car near a guest but far from the host runs kinematic on the host, which is smooth on the route line.
- The host sends `{t:'opp', cars:[{id, x,y,z, yaw,pitch,roll, speed, kind, paint, flags}]}` every `Session.StateRateMs` (80 ms) over ctl. Guests feed one `GhostTrack` per AI id and draw it with `GhostCarView`. Contact works as with friends: `PeerBox` becomes an `OpponentBox`, and the bump goes to the host with id `ai:N`.
- Tag ownership: the first contact that the host sees or receives wins, and the host announces `tag`.
- Bandwidth: about 4 × 110 B × 12.5 Hz ≈ 5.5 KB/s per guest.
- Check in P3 that legacy-js ignores an unknown `t` (it must, or the message is only sent to Unity peers).
- Until P3, the MODE row shows RACE and TAG as "NOT IN A ROOM YET".

### 5.6 Share links

- `&mode=race|tag`, `&opp=0..7`, `&skill=easy|normal|hard`. These go in `ShareLinks.State`, are read by the Unity game only, and JS clients ignore them.
- The roster seed comes from the stage key (`route=` string hash, or `drive=` rounded), so a shared link gives the same opponents, order, cars and personalities.

### 5.7 Learner mode

- The AI never blocks and never steers toward a learner. Its contact clearance is 2 m. Tag contact still counts, with no damage (`CarContact` already gives a learner no damage).
- Learner races are marked like learner runs (`GameFlow.LearnerRun`).

### 5.8 Damage

- **Race.** Full damage for both sides, as with friends (`CarContact.DamageMass`). AI cars carry `CarDamage`, so speed caps, flats and misfires slow them.
- **Tag.** Damage ×0.25 for both sides (Q1).

### 5.9 Same start and determinism

- **Same start on every device.** The grid and the arena come from the stage and start only. There is no device-dependent spawn. The phone tier lowers N; it never moves the start.
- **Seeded determinism.**
  - Seeded: roster, order, personalities, mistake dice, tag spawns and the flee tie-break dice (`RallyRandom`).
  - Not seeded: the physics outcome, which depends on frame dt and the player.
  - This matches how actors are seeded. Tests run at a fixed dt, so they are exactly repeatable.

## 6. Notes on the choices

1. **`RoadLink` fields first.** Tag mode on the graph needs one-way and access, or the AI drives the wrong way down Karl Johans gate's side streets. This is traffic P0's first item, and it is shared.
2. **Rules equal for both.** A race the AI wins by skipping the red lights the player is fined for would feel unfair.
3. **Animals.** The actor system's hit model is built around the player's disc. Giving it more cars is easy, but every planned rate was tuned for one car, so it is left optional.
4. **Rooms: why not deterministic per seed.** AI cars react to the players (blocking, contact, fleeing), and the physics depends on dt. Copies would drift apart within seconds, and contact would differ per client. The host already relays `bump`, sky and go, so one more host stream fits the design.

## 7. Budgets

### 7.1 Memory (phone at ~1.1–1.3 GB NEAR; target 0.9 GB)

| Item | Per opponent | N=3 phone | N=7 desktop |
|---|---|---|---|
| Car meshes and textures | 0: the garage prefabs are already referenced by `GhostCarView.Prefabs` in the scene, so they are loaded. Verify with `&memlog` A/B. | 0 | 0 |
| Instance: GameObjects and transforms, material instances for paint (MPB where the shader allows) | ~0.05 MB | 0.15 | 0.35 |
| `CarDamageVisual` damage mask RT 512² R8 | 0.25 MB. Phones: mask 128² (0.016 MB). | 0.05 | 1.75 |
| WebGL 2 dent mesh copy (`Instantiate(sharedMesh)`) | 1–5 MB, depending on the model; measure. Phones and WebGL 2: no dents on AI cars, only the paint mask. | 0 | ≤ 10 (WebGPU uses the buffer path: ~0) |
| Path, racing line, speed profile (1 km ring, 2.5 m step, 6 floats) | 0.01 MB, plus the stage-wide kinematic profile (50 km at 5 m × 8 B = 80 KB, shared) | 0.1 | 0.15 |
| Tag flee field (≤ 3 000 nodes × 3 arrays) | shared 0.05 MB | 0.05 | 0.05 |
| Engine voice: only the nearest opponent gets a full `EngineVoice`; the others are silent or get a cheap one-oscillator hum | ~0 heap | ~0 | ~0 |
| **Total** | | **≈ 0.4 MB (≤ 3 MB cap)** | **≈ 2–12 MB (≤ 15 MB cap)** |

The P1 gate is a `&memlog` A/B on the NEAR Oslo start at 414×896, OPPONENTS 0 vs 3, compared on the peak over 3 runs (lessons 2026-12-11/12, 2026-12-16).

### 7.2 CPU (estimates; measured in P0 with FrameProbe `.opp` and `.opp.view`)

- **`CarSim.Step` per car.** Each substep makes about 25 ground queries (`HeightAt`, `SurfaceAt`, `WaterAt` per wheel, plus `route.Nearest`). At 60 fps that is 2 substeps, and at 30 fps on a phone 4 substeps.
  - Estimate: 0.05–0.1 ms per car per frame on desktop wasm, and 0.15–0.3 ms on an Xclipse or A15-class phone. The 30 fps phone pays for 4 substeps.
- **`RaceDriver`** (pursuit, PI, neighbour scan with N ≤ 8): ≤ 0.02 ms per car.
- **Racing line and profile:** 500 m sectors sliced with `WorkBudget`, about 0.2 ms per sector, once per 500 m per car.
- **Kinematic car:** ~0.005 ms.
- **Flee field:** ≤ 0.5 ms per 1.5 s, sliced.
- **Draws:** each garage car costs about 5–15 draw calls plus shadow casters. Near cars are drawn as the player's. On phones, AI cars cast no shadows beyond 40 m.

| Tier | Max N | Physics slots | Frame budget (p95) |
|---|---|---|---|
| Phone / NEAR / QUALITY LOW | 3 | 2 | ≤ 1.5 ms |
| MEDIUM | 5 | 3 | ≤ 1.2 ms |
| HIGH / FULL desktop | 7 | 4 | ≤ 1.0 ms |

- If more cars are near than there are physics slots, the nearest get physics and the rest run kinematic until a slot frees. The kinematic pose is fine in a queue of cars at the same speed.
- `AdaptiveQuality` does not change N in the middle of a race. N is fixed at the start from the tier.

### 7.3 Leaving the streamed area (NEAR ≈ 1 km)

- **Race.** The stage line exists for the whole stage, so far cars run kinematic on it, beyond the loaded ground and graph. They are not drawn beyond 600 m. A far car ahead is shown as a gap in seconds only.
- **Tag.**
  - The arena (radius 500 m in NEAR) keeps every target within about 1 km of the player while the player is inside it.
  - If the player leaves the arena and the graph region holding a target is released (`KeepIdle` 0), the target stores its UTM pose and freezes ("waiting").
  - When the region is back, it snaps to the nearest road (`RoadGraph.Nearest`) and goes on.
  - The HUD says "BACK INTO THE ARENA" after 150 m outside.

## 8. Tests and surveys

### 8.1 Fixtures

- **Synthetic roads.** `Tests/EditMode/Vehicle/TestRoads.cs` style: a straight, R 25/50/100 m bends, a hairpin, an S-bend, a crest, a narrow one-lane road, gravel, and an ice section.
- **Real stages.** 3 short real stage lines saved as fixtures (`Tests/EditMode/Opponents/Fixtures/race_routes.txt`, like `Actors/Fixtures/wildlife_routes.txt`): a twisty gravel road, a fjord road with tunnels, and a mountain pass with hairpins (`author-real-road-stages` picks them).
- **Real arena.** 1 real graph: a `RoadGraph` built from a decoded bundle tile of a town centre (`Geo/Fixtures/Bundle` style), for tag mode. Fetch fixtures only with the owner's permission (lessons 2026-12-12) or build them from the bundle already in the repo.
- **Reference lap.** The stage time of `ScriptedDriver` tuned per bend at the profile's speeds, plus one recorded owner drive if offered.

### 8.2 Surveys

These go through `PreviewShots`, a new `-previewRace`, and `-previewTag N`.
- Scripted surveys run in the Editor on real streamed stages. They log:
  - AI time vs reference;
  - off-road metres (must be 0 at NORMAL on the fixtures);
  - stuck events (0);
  - recoveries;
  - AI–AI contacts (0 at EASY, logged at HARD);
  - contact count with a scripted player;
  - near/far handovers in view (0);
  - frame-time `.opp` average and p95.
- Shots: the grid, a pass, a block, a tag, the radar and the end screens, day and night, at desktop and phone widths. All are looked at, not only counted (lessons 2026-11-19).

## 9. Phases (vertical slices)

### P0: one AI car follows a route (gate: measured cost)

Skills: `author-real-road-stages`, `model-rally-cars`, `test-driving-game`, `optimize-web-frame-time`.

- [ ] `Rally.Opponents` assembly. `PathBuffer` (from `StageRoute` samples). `RacingLine` (corridor from EdgeL/EdgeR, relaxation). `SpeedProfile` (κ, μ from `TyreGrip`, crests, top speed, backward and forward pass).
- [ ] `RaceDriver` (pursuit, PI, slip guard), implementing the same `Drive(in CarState, …)` shape as `ScriptedDriver`.
- [ ] `OpponentCar`: own `CarState`, `CarSpec`, `CarSim.Step` with `ReferenceY`, and `FootprintPush`. The view is a garage prefab instance with its `CarController` disabled and the paint set.
- [ ] Kinematic far model + handover, and the k-factor calibration.
- [ ] `GameController.Opponents.cs`: `&opp=1` (debug only), update after the player's car, before `UpdateCarContact`, wrapped in FrameProbe `.opp`.
- [ ] Tests, each failing first on a stub:
  - the line stays inside the corridor;
  - the profile is ≤ √(μgR) at every sample;
  - it brakes before an R 25 m bend from 120 km/h with no corridor exit;
  - off-road 0 on synthetic roads and the 3 fixtures;
  - the lap is within ±5 % of the reference;
  - kinematic time vs physics time within ±3 % on each fixture;
  - the handover keeps position (< 0.5 m) and speed (< 1 km/h);
  - a crest is not taken faster than the player's take-off speed;
  - winter and ice: slower profile, still on the road;
  - same seed, fixed dt → identical trace.
- [ ] Gate: FrameProbe `.opp` per physics car on desktop and on a phone-width run, and the `&memlog` A/B. These numbers set the table in §7.2 before P1. If a phone car costs over 0.4 ms, drop to 1 physics slot on phones.
- Docs: CHANGES (a debug flag only).

### P1: Mode A RACE with N cars and passing

Skills: `author-real-road-stages`, `build-car-garage` (roster cars and paints), `design-driving-hud`, `build-mobile-driving`, `tune-driving-cameras` (none needed unless a near car blocks the chase view), `test-driving-game`.

- [x] Roster (12 characters, Q7), seeded pick, `StartGrid` grid with the player last, countdown. (2026-12-20)
- [ ] Neighbour scan, following, passing, blocking, courtesy, TTC avoidance, mistakes, catch-up, recovery, DNF.
  (2026-12-20: neighbour scan, following, passing, blocking, courtesy, DNF done; TTC is the following cap; mistakes, catch-up open; recovery done, by progress, 2026-12-22.)
- [x] Contact: `CarContact` against each AI car (an `OpponentBox` like `PeerBox`), impulses both ways, damage. (2026-12-20, `OpponentContact`)
- [ ] Rules: an AI `RedLightWatch` + stop decision, RECOVER penalty, finish, projected times.
  (2026-12-20: finish, projected times, RECOVER +5 s and the red-light penalty (+10 s, a `RedLightWatch` per car) done; the AI
  does not yet stop for a red, it pays for it.)
- [ ] HUD: position chip, gaps, name tags, list on Y, result table, MODE / OPPONENTS / SKILL rows, `&mode= &opp= &skill=`, MAP icons.
  (2026-12-20: position chip, gaps, result table (in the race box), name tags, the start screen's MODE / OPPONENTS / SKILL,
  `&mode= &opp= &skill=` (also in SHARE and the address bar) done; list on Y, MAP icons open.)
- [x] Endless stage with a race length. A ferry route gives the refusal message. (2026-12-20: `&len=` km, 10 by default, the
  km left in the race box; a stage with ≥ 400 m on an NVDB 770 ferry line refuses the race.)
- [ ] Tests:
  - N cars from the grid: no AI–AI overlap at the start or over 10 km (EASY);
  - the pass logic never starts a pass on a narrow road and completes one on a wide straight;
  - blocking makes one move only;
  - courtesy lets by;
  - position and gaps are correct on a scripted overtake;
  - projected finish times are within 3 % of a full physics run;
  - red-light stop or penalty;
  - stuck → reverse → recover, never in view;
  - learner: no blocking, 2 m clearance;
  - roster determinism.
- [ ] Surveys and browser:
  - `-previewRace` on the 3 fixtures: off-road 0, stuck 0, handovers in view 0;
  - web build at desktop and 414×896: `?bench&opp=3` vs `opp=0`, average and p95 within the §7.2 budget, heap A/B;
  - WebGL 2 and WebGPU.
- Docs: README (RACE), Help, unity/README "## Opponents", ARCHITECTURE (row + diagram, below), CHANGES.

### P2: Mode B TAG

Skills: `author-real-road-stages` (arena choice), `design-driving-hud` (arrow, radar), `build-driving-audio` (tag sound, horn), `test-driving-game`.

- [ ] Shared with traffic P0: the `RoadLink` fields `Oneway`, `Kmh`, `Half`, `Access` (if not yet landed).
- [ ] Arena (radius by DETAIL RANGE), spawns, decoys, the flee field, route choice, U-turn, hiding, speed cap, tiring, freeze/resume outside the loaded graph.
- [ ] Tag rules, reduced damage, round clock, result card, best time, 15 min cap.
- [ ] HUD: target arrow, radar, "TAGGED n/N", arena ring on the MAP and the EDGE hint.
- [ ] Tests on the synthetic grid and the real town graph:
  - the target never takes a one-way against its direction, a barred link, or a link outside the arena (10 000 simulated seconds);
  - a pursuer at the cap speed + 15 % catches each target within 5 min on NORMAL (scripted chaser);
  - hiding ends when D < 120 m;
  - freeze and resume when the region drops;
  - spawns never in view;
  - same seed → same spawns.
- [ ] Surveys: `-previewTag 4` in Oslo centre and one small town. The chase bot logs tags, time, stuck 0, wrong-way 0. Shots of the radar and arrow at both widths. Bench and heap as in P1.
- Docs: README, Help, CHANGES, ARCHITECTURE.

### P3: rooms and polish

Skills: `build-driving-audio`, `build-car-garage`, `design-driving-hud`, `optimize-web-frame-time`, `test-driving-game`, `keep-game-changelog`.

- [ ] Rooms: host simulation (near/far by nearest player), the `opp` ctl stream, guest ghosts for AI ids, bumps to the host, host-owned tags, a check that legacy-js ignores the message, and the result table for everyone.
- [ ] Audio: the nearest opponent's engine voice, horn in tag mode, a "tagged" cue.
- [ ] Optional: AI cars in the actor hit test; AI cars meet traffic (when traffic P1 exists); a top-10 split "with opponents" (Q9).
- [ ] Polish: liveries per character (Q3), the opponent cards on the start screen, a review sheet of the roster (`build-asset-review-sheets`).
- [ ] Tests: `OppPacket` encode/decode, guest interpolation, a bump to the host is applied once, tag ownership with two guests at once; a two-tab browser smoke test (no errors, contacts feel right at 100–200 ms).
- [ ] Docs: full README, ARCHITECTURE and Help pass; CHANGES; a lessons entry if anything went wrong.

### After each phase

- [ ] Review section in this file: ms average and p95 per tier, heap peaks, survey counts, shots looked at. Update CHANGES, README, Help and ARCHITECTURE. Run EditMode on a clone from HEAD with the shared files (lessons). Never `git add -A`.

### Architecture (for ARCHITECTURE.md)

```mermaid
flowchart LR
  SR[Track: StageRoute / RoadWalk line] --> PB[Opponents.PathBuffer]
  RG[Roads: RoadGraph + RoadLink oneway/access] --> FL[Opponents.FleePlanner<br/>Dijkstra flee field, hide spots]
  FL --> PB
  PB --> RL[RacingLine + SpeedProfile<br/>corridor, kappa, mu from TyreGrip]
  RL --> DRV[RaceDriver<br/>pursuit, PI, pass/block, TTC, mistakes]
  DRV -- CarInput --> SIM{near?}
  SIM -- yes --> CS[Vehicle.CarSim.Step<br/>own CarState/CarSpec/CarDamage]
  SIM -- no --> KIN[Kinematic progress<br/>s += k*v_profile*dt]
  CS --> OM[Opponents.OpponentManager<br/>positions, gaps, tags, events]
  KIN --> OM
  OM --> CC[Net.CarContact<br/>player and AI boxes]
  OM --> GC[Gameplay/GameController.Opponents.cs<br/>HUD, links, results, rooms]
  GC --> VIEW[garage prefab instances<br/>paint, name tags]
  GC -- host only --> NET[Net.Session ctl 'opp']
```

## 10. Questions for the owner (recommended defaults)

**Owner answer 2026-12-19: all 10 recommended defaults accepted as written below.**

1. **Contact and damage in TAG.** Recommended: a touch tags. Damage is ×0.25 for both sides, the push is the same as with friends, and learner mode has no damage.
2. **The wrong car in TAG.** Recommended: touching a decoy does nothing, with no penalty. Alternative: +5 s.
3. **Looks.** Recommended: the garage cars (no new art) with their own paint and big start numbers, one fixed colour per character. Real-team liveries are out (no brands). Should rescue or municipal schemes come later from `build-car-garage`?
4. **Speed limits.** Recommended:
   - RACE: no limits (a closed stage), but red lights count for the AI as for you;
   - TAG: the skill cap, never above limit × 1.3.
5. **Default N.** Recommended: RACE 3 (phones 3, desktop up to 7); TAG 4 (phones 3).
6. **Race or catch-and-pass.** Recommended: a grid race with you starting last (you must pass everyone to win). Alternative: a rally-style staggered start, with slower cars released 15 s apart ahead of you. That is easy to add later as a start option.
7. **Names and characters.** Recommended: 12 fictional Norwegian characters with a first name, a home place and a style (for example Kari from Voss, calm; Ola from Røros, fast but makes mistakes). No real drivers.
8. **Catch-up.** Recommended: on for EASY and NORMAL, off for HARD, and visible as a SETTINGS row.
9. **Top-10 / records.** Recommended: race and tag results go to local bests only. The top-10 stage times stay solo-only until P3.
10. **Rooms.** Recommended: RACE and TAG offered only solo until P3, then host-simulated shared opponents. Alternative: each player gets private opponents that the others do not see (not recommended).

## 11. Risks and alternatives

| Risk | Mitigation |
|---|---|
| Physics AI on phones costs more than estimated (4 substeps at 30 fps). | The P0 gate measures it. Fall back to 1 physics slot on phones, or run the AI sim at a fixed 60 Hz with 1 substep under physics only within 120 m. |
| AI leaves the road on real geometry (bad widths, junction patches, bridges). | The corridor comes from the drawn widths (`EdgeL/EdgeR`, `RoadHit.Half`). The surveys count off-road metres on 3 real stages. Recovery is the safety net. Spot reports are logged in `tasks/test_spots.md` and become general rules. |
| Passing on narrow Norwegian roads is almost impossible, so the race is frustrating. | Courtesy, mistakes, wider bits and junction mouths as pass spots, and the start order on EASY. The pass-spot count per stage is measured in the survey and tuned. |
| The kinematic model gives far cars unrealistic times. | It is calibrated against physics per car, skill and surface (P0 test ±3 %). Projected times are labelled "≈". |
| Tag targets get stuck in odd graph spots (dead ends, service roads that end in a field). | Dead-end penalty, `CarMayDrive` on every spawn and hide spot, the stuck counter in the survey, U-turn and recover. |
| Memory: WebGL 2 dent mesh copies per AI car. | No dents on AI cars on WebGL 2 and phones. The heap A/B is part of each phase gate. |
| Rooms: lag makes contact with AI cars feel off for guests. | The same 120 ms as with friends' cars, which is already accepted. The host decides tags. |
| Scope creep into a full racing game. | Each phase is playable alone. No drafting, no pit stops, no championship until asked. |

**Alternatives considered.**
- **Ghost replays of your own best run.** Cheap, but they are not "intelligence" and cannot be passed physically. They could be an extra later.
- **Traffic-style IDM cars as opponents.** Too tame, and they do not slide.
- **ML-trained drivers.** Not buildable or testable in this pipeline, and opaque. The profile + pursuit + rules driver is testable and easy to tune.

## Review

### P0 (2026-12-19)

Built as specified, with these notes where the plan and the code differed (the simplest design that fits the plan):
- **Corridor.** `RouteSample.EdgeL/EdgeR` are ground heights at the cut edges, not widths, and the stage line's own half width is
  the default 2.25 m. The corridor's half width comes from the drawn road (`RoadGraph.NearestCarRoad` → NVDB width) where the graph
  is loaded, else 2.25 m; the surface from the drawn road (`TileWorld.SurfaceAt`), else the line's (gravel).
- **FrameProbe names.** A `.name` section counts as nested inside another (FrameProbe), so the top-level section is `opp`, with
  `.opp.sim` and `.opp.view` inside it.
- **View.** The plan said "its CarController disabled"; it is removed instead (with audio, effects, exhaust, mud, damage visuals,
  colliders off): the editor tools find "the" car with `FindAnyObjectByType<CarController>`, and a disabled controller would still
  be found. The pose comes from `CarController.Pose`, now static.
- **Reference lap.** The reference is the speed profile's own lap time (the kinematic model at K = 1, a lap-time simulation), not a
  per-bend-tuned `ScriptedDriver`. With the hill and the racing line's length in the kinematic model, K came out 1.0: k* =
  physics/profile 0.991–1.018 over 3 cars × 3 real stage lines and 6 synthetic roads, so "lap within ±5 %" and "kinematic
  within ±3 %" compare the same pair of times (both hold: −1.7 … +0.9 %).
- **Winter.** The AI takes the player's tyres and the winter road where the player is.
- **Recovery** (reverse when stuck, RECOVER out of view) is P1 (plan §3.7); P0 counts stuck seconds (0 on every fixture).

Fast harness (editor Roslyn + mono, the lessons 2026-12-10 way), Volvo 240 / Porsche 911 / Ford Ranger at skill 0.9, 60 Hz:

| Road | Length | Physics | Profile | Kinematic K=1 | Off road | Air |
|---|---|---|---|---|---|---|
| Synthetic bends (R 100/50/25, hairpin R 12, S), gravel / asphalt / narrow 3.2 m / ice studded / packed snow winter | 1.8 km | 76.2 / 65.5 / 76.5 / 91.1 / 85.1 s | +0.9 / +0.2 / +0.9 / +0.4 / +0.2 % | = profile | 0 m | 0 |
| Crest R 40 m, ±15 % | 1.0 km | 34.0 s | +0.4 % | = profile | 0 m | 0 s (takes off from 65 km/h; it crests at ≤ 0.8 √(gR)) |
| Fv258 Strynefjellsvegen gravel | 4.7 km | 189.4 / 182.0 / 179.4 s | 0.0 / −0.3 / −0.1 % | | 0 m | 0 |
| Rv7 Eidfjorden, tunnels | 11.5 km | 302.0 / 292.5 / 314.3 s | −0.8 / −1.7 / −1.4 % | | 0 m | 0 |
| Fv63 Trollstigen, 11 hairpins | 6.6 km | 230.1 / 221.3 / 237.7 s | −1.0 / −1.7 / −1.2 % | | 0 m | 0 |

Each check failed first on a stub (harness `stubs.sh`): the line without its corridor clamp (33.9 m outside), the profile without
the braking envelope (into R 25 at 145 km/h, 54.8 m off the road; airborne 1.6 s on the crest), no crest limit (2.3 s in the air),
a handover without the speed (110 km/h lost). The off-road and finish checks failed on the first build (the "never finished" bug,
lessons 2026-12-19), the crest check on the first crest stencil (±10 m read a 12 m crest as R 48 m: 0.9 s in the air).

Unity (the opp0 clone, `-batchmode -nographics`): `Rally.Tests.Edit.Opponents` 24 / 24 passed; the full EditMode suite 1482
tests, 1481 passed, 0 failed, 1 skipped (`MeasuredRoofProbe.WriteTheProbe`, explicit as before). The editor drive with `&opp=1`
(`PreviewShots -previewDrive`) cannot run headless: it placed the AI car (`opp: placed at 14 m of 9.4 km (physics)`, the endless
stage at Lysefjorden) and then crashed on render targets under `-nographics`, as other agents' `-previewDrive` runs do there.

Web (`BuildDevReleaseLike` of the clone, served with the local bundle `~/rally-bake/data`, headless Chrome with SwiftShader;
demo stage `route=demo:58.7400,5.5500;58.7600,5.6200` at Jæren, because OSRM answered HTTP 500 and the endless start timed out
waiting for roads under SwiftShader; `&bench&probe&memlog`, 600 s a run). These are not phone numbers: SwiftShader drew ~1 frame a
second on a machine at load ~30, so every frame ran at the 50 ms step cap (6 CarSim substeps, more than a 30 fps phone's 4).

| Run (Android UA 414×896 unless noted) | wasm heap peak | AI car per frame: avg / median p95 / max | frames | model |
|---|---|---|---|---|
| A1 / A2 / A3 (no opponent) | 593 / 593 / 594 MB | — | — | — |
| B1 / B2 / B3 (`&opp=1`) | 610 / 578 / 579 MB | 0.85 / 0.80 / 8.9 · 0.84 / 1.20 / 7.5 · 1.30 / 2.80 / 10.7 ms | 90 / 100 / 72 | physics |
| B desktop UA 640×360 | 578 MB | 0.88 / 0.70 / 10.7 ms | 69 | physics |

- Heap: medians A 593 MB, B 579 MB; the spread follows how many road segments had streamed in (4.6 k–30.5 k), not the opponent.
  One AI car is below the heap's growth step; `&memlog` counts +44 GameObjects, +3 meshes, +2 materials (the prefab and the
  start numbers). The plan's ≈ 0.4 MB estimate stands; the P1 gate (OPPONENTS 0 vs 3 at NEAR Oslo) remains.
- CPU: about 0.14–0.2 ms per CarSim substep for the AI car in wasm here (driver and path included), i.e. ~0.3 ms a frame at 60 fps
  (2 substeps) and ~0.6 ms at 30 fps (4 substeps) on this CPU. The kinematic model never ran in the browser (the car stayed
  within 300 m at ~1 fps); in the harness it is a few µs. Off-road 0 m, stuck 0 s, no exceptions in any run.
- **Gate:** the phone frame-time gate is open: measure `?bench&probe&opp=1` (the `opp:` lines) on a real phone. If a physics car
  costs over 0.4 ms there, phones get 1 physics slot (the numbers above suggest that is likely on mid-range phones).
- Not looked at: screenshots of the AI car (paint, start numbers) — CDP's screenshot timed out under SwiftShader in every run, and
  PreviewShots needs a GPU. A look at the car is part of the real-device check.

### P1 (built 2026-12-20, brought onto main 679ba13 on 2026-12-22)

Built in the opp1 clone as a patch (not committed), in slices, each with EditMode tests. Off unless the link says `&opp=N`.

- **Slice 1, field and passing.** `Roster` (12 fictional characters: name, home, garage car, paint, pace, aggression,
  consistency; `Pick(seed, n)` a seeded Fisher–Yates; skill bands of §2.3), `OpponentRace` (the field from the stage's start
  rounded to 10 m; `StartGrid` slots ahead of the player, who is slot N where the stage put them), `RaceTraffic` (neighbour
  scan 80 m ahead; following by an IDM-style speed cap with 0.8 … 0.4 s headway; passing when faster by > 3 km/h, half ≥ 2.6 m,
  room beside and no slower bend within the pass; back to the line once clear), `RaceDriver` (`SpeedCap`, `LatTarget` blended at
  2 m/s, slower off its line on the inside of a bend). GameController runs N cars (max 7, 3 on NEAR), physics for the nearest
  4 (1 on NEAR: the P0 gate, ~0.6 ms a car at 30 fps over the 0.4 ms limit), the rest kinematic.
  Field test (4 cars, EASY, bends course 3.5 m half): 0 frames with two AI cars overlapping, 0 m off the road up to the line,
  6 order changes (passes). Narrow road (half 2.25 m): it follows, never passes, never touches. Wide (4.5 m): it passes.
- **Slice 2, contact.** `OpponentContact` (`CarContact` SAT, push by mass share, impulse, damage) for player–AI
  (GameController) and AI–AI (`OpponentRace.Collide`); a kinematic car takes the hit along its line; wrecked → DNF, off the
  road after 5 s standing.
- **Slice 3, HUD.** `RaceSplits` (time at each 25 m mark; the gap is now minus the car ahead's time at your S) and
  `OpponentRace.Around`; the race box under the pace-note arrow (top right): `P3/5`, `NILS +1.8 s`, `KARI -0.6 s`; on a
  phone the place and one gap, hidden while the quick bar is open there. At the finish the cars still out are run to the line
  in the kinematic model (`RunToLine`, shown `~`) and the result table stays in the box for 30 s and goes to the LOG.
- **Blocking and courtesy.** One move toward an attacker within 10 m behind on a straight (aggression > 0.5, not EASY, never
  against a learner), held to the end of the straight; a careful driver (aggression < 0.3, EASY/NORMAL) with the player within
  12 m for 6 s on a straight keeps right and lifts 10 % for 4 s.
- Tests: `Tests/EditMode/Opponents/RaceTests` (roster determinism, grid, narrow follow, wide pass, field, contact momentum,
  AI–AI impact once, kinematic hit, wreck, gaps, place on a scripted overtake, blocking one move / learner / EASY, courtesy /
  HARD, projected finish within 3 % of physics on Strynefjellsvegen, result table order).
- Later the same evening: `&mode=race` (3 cars) / `&mode=free`; learner 2 m clearance; stuck RECOVER out of view and > 60 m
  away with +5 s; name tags within 150 m (the nearest name only where cars bunch), kept off the HUD rows and the speedometer.
- Fixed (22:09): an AI car ran 26–36 m off the road at a sharp town corner (R 4 m, 90°). Measured: 59 km/h in, wide on the
  outside: the profile's smoothed circle (±7.5 m, 5-tap mean) under-read the short corner. Rule now in `SpeedProfile.Limits`:
  the curvature is the smoothed circle unless the line's real sharp turn is larger (`Turn`: the angle between the chords to the
  samples 1 and 2 either side over the length they span; it counts from 20°, full at 37°, so a country road's polyline kinks
  keep the circle; the sharpest of the sample and its neighbours, so the whole short corner is slow). The repro test is no
  longer Explicit: 52 km/h in, 0 m off the road; the P0 calibration tests unchanged.
- Night of 2026-12-20: the start screen's MODE / OPPONENTS / SKILL (saved in `rally.mode`, `rally.opp`, `rally.skill`; a
  link's keys win for the visit; SHARE and the address bar carry `&mode=race&opp=N&skill=`, or `&mode=free`, dropped 2026-12-22); Help text; the
  red-light penalty; the endless stage's race length (`&len=`); the ferry refusal; `-previewRace SECONDS` in PreviewShots
  ("race:" survey lines in bench.txt).
- 2026-12-22, merge: physics slots and draw range follow the phone budget and `QualityLadder` (`OpponentLimits`); road traffic off
  during a race (AI lines use the whole road; making both sides avoid each other head-on is left out); FREE not written in the
  address bar; refused in a friends room; RESTART repairs the field and clears its penalties (it carried DNFs over).
  Browser runs then showed what the log hid (0 m off the road was measured against the stage's own line): the line cuts hairpins by up
  to 13 m; now `RoadLine`. Also: braking distance to the car ahead, wide on narrow gravel, result table hidden and your time 0:00,
  dead ends (`StageSeed`, `RoadEnd`), stuck by progress. Shadows of AI cars only near. Numbers in the race_status of the merge.
- Open: list on Y, MAP icons, the AI stopping for reds, mistakes, catch-up, reversing out when stuck (today it is
  RECOVERed), the `-previewRace` survey runs, heap A/B, phone frame time.
