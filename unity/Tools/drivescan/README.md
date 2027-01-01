# Drivability survey (2026-12-27)

Scripted drivers on the game's own roads, ground and car, outside Unity: the runtime of a checkout compiled without Unity's own calls (as `Tools/roadscan`), the road graph, junction surfaces and heights as the
game builds them, `CarSim`, `LearnerGuide` and the RACE's driver as they are. LEARNER's questions to the world are cut out of `GameController.Learner.cs` by `strip.py`.

**Not in it:** houses, posts, trees and traffic (no PhysX), the camera, real touch and tilt, the 1 m ground, frame hitches. Railings and tunnel walls are a simple edge (`Rail`). What it finds is checked in the browser.

| File | What it does |
|---|---|
| `build.sh TAG [TREE]` | compiles a checkout (default this one) into `$RUNS/bin/TAG` |
| `run.sh TAG OUT [place,place]` | drives `places.txt` (38 routes) from four fixed starts each, 50 s a run |
| `report.py OUT [NEW] [-v] [-e]` | events per km with the spread (bootstrap over the runs, 90 %), two runs side by side; per place; the places |
| `tubes.sh TAG OUT [N]` | every road tunnel of the country: where a car at the road's height would not stand on the road |
| `TUBES_KIND=bridge tubes.sh TAG OUT [N]` | the same on every road bridge |
| `over.sh TAG OUT [N]` | junctions up on a bridge near a lower road; `OVER_CHECK=file run.sh` then measures them |
| `BEDS=lat,lon;… run.sh TAG OUT` | the drawn ground of the 8 m tiles there: metres of lane under it, metres of road edge over a metre above it (`BEDS_LIST=1`: where) |
| `BARRIERS=lat,lon;… run.sh TAG OUT` | central barriers as drawn: metres in a roundabout, in another road's lanes, in their own carriageway's, and hanging (no road within 0.6 m of their foot's height) (`BARRIERS_LIST=1`: where; `HEIGHTS=folder`: with solved road heights) |
| `OVERHANG=lat,lon;… run.sh TAG OUT` | metres of carriageway edge over the lanes of a lower open road beside it, with the registered widths (`OVERHANG_LIST=1`: where) |
| `SKY=lat,lon,heading run.sh TAG OUT` | what of bridges and tubes stands over the horizon there; `SKY_ROADS=1` the roads round it, `SKY_LINES=1` the carve lines, `SKY_GROUND=8` a map of the carved ground (`SKY_WHOLE=1`: with the junctions) |
| `SPOT=lat,lon run.sh TAG OUT` | the roads of each layer at a point and the ground round it |

`DRIVE_FROM=lat,lon,heading`: every run starts there. Drivers (`DRIVE_WHO`): `gas` (LEARNER, full gas, no steering), `touch` (LEARNER, the touch buttons along the route, never lifts), `free` (the same without LEARNER, slows for bends), `race` (an opponent). `DRIVE_FPS=60,20`.
`DRIVE_TRACE=1` writes every frame, `DRIVE_MAP=E,N,heading` the map of where LEARNER may drive. `DRIVE_LIST=places_traffic.txt DRIVE_TRAFFIC=1`: with the game's traffic (`hit`); `DRIVE_OWNLANE=1`: `LearnerBends.OwnLane` on.

A run also counts `wrong` (s left of the middle) of `two` (s on two-way roads), `verge` (s with an outer wheel over the lane's edge) and the same on roads under 4.6 m (`narrow`, `nverge`).

Events: `left` the car's middle off the road (`out`: at walking pace, as LEARNER allows for turning round); `stuck` / `stuckend` three seconds under 5 km/h with the gas down where the road goes on / ends; `lost` six seconds off the road; `speedlost` 40 % of the speed gone in half a second;
`slide` over 26 degrees sideways; `yaw` a turn that begins within 0.05 s (1.2 rad/s); `shift` the car moved over 0.35 m more than its speed; `jolt` over 25 m/s2 up or down; `rail` a railing or tunnel wall touched.
One changed frame sends a run another way, so single places say little: compare the totals and their spread.

The scripts carry the paths of the machine they were written on (SSD2).
