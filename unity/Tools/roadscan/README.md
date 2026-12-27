# Road scan (2026-12-27)

The game's own road network for the whole country, built outside Unity and checked against `Runtime/Roads/RoadLaws.cs` (tasks/plan_20261226_road_laws.md). About 12 minutes on 4 processes. The scripts carry the paths of the machine they were written on (SSD2, `bridges1-runs/scan`): change them at the top.

| Script | What it does |
|---|---|
| `build.sh TAG TREE` | compiles a checkout's `_Rally/Runtime` without Unity's own calls into `bin/TAG`; `PATCH=x.py` tries a change in that copy only |
| `run.sh TAG LIST [N]` | the scan (`all.txt`: 10 021 regions, `try.txt`: 4) into `out/TAG` |
| `border.py TAG` | heights of one way in the two regions it is cut between |
| `reg.py`, `law7.py TAG` | the surveyed heights (NVDB 825, 640) and the generated ones against them |
| `report.py TAG [OLD]` | faults per law, road class and place, the 20 worst places; with OLD side by side |
| `private.py [Private]`, `holes.py`, `sizeD.py` | steep private roads against the 1 m terrain; regions the bundle cannot answer; the size of surveyed heights as data |

`baseline_live.txt`: the counts of the live game of 2026-12-26 (4bd3a6a2). No count may rise without a named reason.
