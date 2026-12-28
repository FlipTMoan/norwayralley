# Handover: drivability, 27 Dec 2026

_Written 2026-12-27, evening (UTC). Owner: "Make drivability improvements." and "Yes slow cars in learner."_

## Where it is

- Branch `drivability6` (worktree /media/pc/SSD2/rally-build/drive1c), code head 41e96d29, merged into cand6 as 674b7f32 (which also has `KeepThrough = false`).
- Unity: full suite on 73de9950 3,016 passed, 0 failed, 4 skipped; the LEARNER and tunnel-sign tests on 41e96d29 100 of 100.
- The survey outside Unity: `unity/Tools/drivescan` (README there). Outputs: /media/pc/SSD2/rally-build/drive1-runs/out, builds in .../bin.

## What it does now

| Fault | Fix | Test |
|---|---|---|
| LEARNER drove into cars ahead and head-on into others | `LearnerBends.Behind`, `Meets`, `Astray`; `GameController.TrafficCapAhead` | `LearnerBendsTests` |
| A junction or car park on a bridge was the ground of the road below | `TileWorld.Over` (`OverHead` = 2 m), `RoadGraph.TopPatchAt(below)` | `TyreGroundTests.AJunctionUpOnABridge...` |
| Slot across the lane where a road meets its bridge or tunnel | `RoadGraph.EndReach` = 0.75 m | `RoadGraphTests.ABridgesJointHasNoSlot...` |
| Mountain in the lane at tunnel mouths and over stacked tunnels | `TileWorld.RoadOutside`, `TubeAtLevel`, `ITubeLevels.NearestAtLevel` | `TunnelSignTests` (three) |
| LEARNER's car stood at a notch with its speed on the clock | `LearnerGuide.AlongRoad` with the line read ahead | `LearnerCarTests.ACarAtSpeedNeverStandsStill...` |

## Numbers

Against the released bends (LEARNER, 38 places, 151 drives, about 205 km a line, no traffic; * = more than chance), own lane off:

| per km | touch, 20 fps | gas held, 60 fps |
|---|---|---|
| left the road | 0.06 -> 0.02* | 0.19 -> 0.21 |
| sudden loss of speed | 0.14 -> 0.07* | 0.04 -> 0.04 |
| jolts | 1.56 -> 1.08* | 1.40 -> 1.14* |
| standing at a road's end | 0.03 -> 0.04 | 0.03 -> 0.06* |

(Touch on 674b7f32, gas on 41e96d29.) Traffic, gas held, 40 drives, 41 km, on 674b7f32: hits 57 -> 11, over 60 km/h 34 -> 2, over 120 km/h 17 -> 0, stands blocked 26 -> 5.

- Tunnels, 1,866 km: places where the car would not stand on the road 461 -> 65, more than 2.5 m off 353 -> 7. 88 regions have no road data in the bundle (53 on Svalbard, Bjørnøya and Jan Mayen, 35 on the outer coast and the border).
- Junctions up on a bridge over a road for cars: 36 of 414 -> 9, all about 2 to 2.3 m; 16 more could not be checked.

## Open, in this order

1. **Own lane**: `LearnerBends.OwnLane` is off until the owner has answered. Off, the car is left of the middle of a two-way road 29 % of the time with the gas held, on about 8 %.
2. **Nose to nose after a hit** (5 of 40 drives with traffic): the other car should back off along its lane, about 3 s after it is touched with the player's gas held; taken away with a fade only when it cannot move, never with a car or a
   person behind it; friends' cars and RACE opponents are not touched. In `TrafficSim`: a hit car stays `Crashed` for good (`Drive`, except in roadworks), and `Move` holds V at 0 or more, so backing off needs a signed speed there. The
   check runs only for a car that is touching (`Pushes`), so it should cost next to nothing; not measured. The end of the lane behind it (`S` < 0) needs a stop.
3. **Standing at a road's end**: Stavanger 58.9659, 5.7228 most often (the street ends for cars there), then Lillehammer 61.1115, 10.4623 and Bergen 60.3936, 5.3268. Idea of the coordinator: LEARNER turns back instead of standing.
4. **Tunnel steps of 1 to 3.4 m**, 65 places: /media/pc/SSD2/rally-build/drive1-runs/tunnel_steps_20261227.txt. The roads' own heights at the eight opened; for the bridges helper.
5. **Junctions about 2 to 2.3 m over a road's height**, 9 places, still count as its ground (`OverHead`): 58.14764, 7.98747 is the largest. Not looked at one by one.
6. Not looked at: tilt and touch steering on a real phone, the cameras, winter beyond the survey's five places.

7. **The white glare**: fixed in `BridgeMesh.Buf.Quad` (a face whose first triangle is a point had the normal 0). Not built and not run in Unity yet; no test of its own yet: two decks whose gap closes, no drawn normal 0. The same
   `normalizesafe(cross(b - a, c - a))` stands in TunnelMesh, SightMesh, FarmMesh, ShipMesh and BoatMesh: look whether they can get such a face. The browser tools: /media/pc/SSD2/rally-build/drive1-runs/gl.sh, gl_nan.sh, glare.py.

## Traps

- `flock` is not first come first served; the suite takes 40 to 50 minutes on a busy machine.
- One changed frame sends a drive another way: compare tables over all places, not single drives. drammen/1 starts off the road and circles; it alone moved "left the road" from 0.23 to 0.35.
- Do not change the tree while its web build runs. `awk` needs `LC_ALL=C` here (decimal comma).
