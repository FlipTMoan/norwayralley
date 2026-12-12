# Plan 2026-12-11 — animals in free drive

Owner (verbatim): "Yes also in free drive". Moose, muskox, reindeer (with Rudolph), bears and wolves also in FREE DRIVE
(`?drive=lat,lon`, FREE DRIVE HERE); until now only stages (OSRM, tourist routes, endless `?seed=`) planned actors.

## Findings before building
- Free drive's route is `RoadNetworkRoute`: no line, `S` = 0 and `SampleAtDistance` = the start pose, so every s-based
  part of the actor layer (ActorManager spawn/retire by route s, `Accept` via `route.SampleAtDistance`, the planners'
  `WildSiteAt` / `InMuskoxArea` / moose stretches) cannot work there. `CrossingActor` itself is world-space (one RoadPoint).
- The road graph already has junction-to-junction `RoadLink`s (both directions, graded 5 m points, way id, node keys from
  UTM to the cm, built per road region so they do not depend on load order): a stable identity for seeding.
- `GameFlow.OnHit` adds the penalty in free drive too (the HUD shows "+25s"); the hit text says "+25s".
- Rooms: free drive is a room route too (`CurrentQuery` sends `?drive=`); `link.Seed` is 0 for drive links.
- "No animals on motorways, as on stages": stages do not ban them, they thin reindeer/bears/wolves by the posted limit
  (WildlifeRules.RoadFactor, ≥ 100 km/h: 0.15 / 0.1). `RoadLink.Barred` also marks trunk roads (E6 at Karasjok), so it
  cannot be used to skip motorways. Tunnels: nothing on stages stops an animal in a tunnel.
- `&bench`'s ScriptedDriver steers to `SampleAtDistance` (the start pose in free drive): it cannot follow a free road.

## Design
- `Gameplay/FreeDriveSectors` (pure): finds the car's link (tracked, NearestLink only when lost), the direction it drives,
  and a Dijkstra along the links ahead: 2 km of the straightest path, branches cost a turn penalty (1200 m × (1−cos)/2), so a
  T junction's arms get ~1.4 km. Each link is cut into equal sectors of ~1 km along its canonical direction (from the smaller
  node key). Sector key and seed = hash(way id, both node keys) (+ index): no time, no visit, no link seed. Sectors not
  wanted any more are retired once 1.6 km away (beyond the 1.5 km a dead animal is kept, so nothing is planned twice).
  Tunnel links are passed through but not planned.
- Planning: the stage planners unchanged (SpawnRules.Plan / PlanMuskox, WildlifeRules.Plan, NVDB 291 for moose), called
  through one `PlanSector(seed, sector, s0, s1, pose, add)` for stages and free sectors; a free sector passes s0 − 100 and
  s1 + 50 − 25 so the planners' own margins cover exactly [s0, s1) (rates equal to a stage on the same road).
- `ActorManager.AddPlaced(sector, plans, roadAt)`: plans with their own world road point; spawned when the car is 150–350 m
  away and the point is not behind it; retired 450 m away (dead: 1500 m); `ForgetSector`; points shifted on rebase.
  `Accept(plan, road)` (was `Accept(plan)` + route lookup), and tunnels refused there for stages and free drive.
- Debug links in free drive: the same groups along the straightest path ahead of the start, from 200 m (150 m rule).
- Penalties: `GameFlow.OnHit` adds no time in free drive; the hit text drops "+Ns". Damage, speed loss, blood, bump unchanged.
- ScriptedDriver in free drive: steers along the nearest road's tangent the way the car faces (`&bench` works there).

## Tasks
- [x] FreeDriveSectors + ActorManager placed plans + Accept(plan, road)
- [x] GameController: PlanSector shared, free-drive update, debug animals, restart, penalty text; GameFlow.OnHit
- [x] ScriptedDriver free-road steering
- [x] EditMode tests: deterministic per link, ahead/retired, rates = stage rates, no tunnel spawns, placed spawn rules, no penalty
- [x] Out-of-Unity compile, full suite in the lock, dev build (WebDev), browser: Karasjok winter, an Innlandet moose stretch
- [x] Docs: unity/README-world.md, unity/README.md, Help, CHANGES.md, lessons

## Review
- EditMode: 9 new tests (`Tests/EditMode/Gameplay/FreeDriveAnimalTests.cs`); full suite in the lock twice, 1004/1005 passed,
  0 failed, 1 skipped; no "missing or no valid script" in the test or build logs. Free vs stage rates over 1000 km: reindeer
  herds 36.5 vs 35.4, moose 296 vs 299, muskox herds 71.7 vs 70.8 per 100 km.
- Found in the browser: `RoadGraph.NearestLink` skips `Barred` links, and trunk roads (the E6) are Barred: nothing was planned
  on the E6 until it got an opt-in `withBarred` (second lock slot). Also gated with `AnyNear` so a car off the roads does not
  scan every link twice a second.
- Browser (dev build in WebDev, Pages layout, headless Chrome, `&bench`): E6 north of Karasjok in January — natural herds
  planned per sector, two came out 350 m ahead, one hit (66 → 61 km/h, "HIT REINDEER" with no "+15s", no red penalty);
  the same start on two visits (January noon, 20 December 15:00) planned the same herds (6 and 12 reindeer; the December one
  with a Rudolph); `&reindeer` in free drive: 8 reindeer placed from 200 m on the road ahead, met and hit; Innlandet NVDB moose
  stretch (60.897, 10.072, June dusk): 14 moose planned, four came out 350 m ahead (not caught on the fixed-delay shots).
- Not done / open: motorways are thinned by the posted limit as on stages, not banned; a moose screenshot; a friends room in
  free drive not driven with two clients (same seed rule, so same plans given the same time).

