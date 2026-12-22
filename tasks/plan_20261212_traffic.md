# Road traffic: AI-driven cars, vans, buses and trucks (plan, 2026-12-12)

Owner (2026-12-12): "Maybe an idea to start planning additional traffic, autonomously (simple AI) driven cars along the
roads. These cars should follow the rules etc correctly. The type of car should be common personal cars. Make the plan,
decide cars, busses and trucks."

This is a plan only. No code has been written yet. It follows the project skills `model-rally-cars`, `plan-game-assets`,
`build-roadside-actor-system`, `optimize-web-frame-time`, `design-pub-night-encounters` (the seeding rules) and
`test-driving-game`. Before building, read `tasks/lessons.md`, in particular: 2026-11-19 (a counter is not a picture),
2026-12-08 (a regression test must fail first), 2026-12-11/12 (wasm heap: only the peak counts), and the `pkill -f` and
shared-tree notes.

## 0. Decisions in one screen

| Topic | Decision |
|---|---|
| What | Light traffic near the player, made of 8 car body types, 2 van types, 3 bus types and 5 truck types. All are generic look-alikes by body type, with no brands. |
| How the vehicles are made | Procedural low-poly meshes in C#, generated from one parameter sheet per body type (the same approach as `World/Buildings.cs` houses and `Actors/*Mesh.cs`). There are no imported models, so there are no brand or licence questions. |
| AI | Pure C# and deterministic. Vehicles follow lanes on the existing `RoadGraph` links. Speed comes from IDM (Intelligent Driver Model) car following plus a speed profile per link (posted limit, curve speed, winter). Junction rules come from a per-approach table built from `RoadJunctions` + NVDB signs 202/204/206 + `TrafficPlant` stop lines. |
| Physics | All AI vehicles are kinematic: no Rigidbody, no PhysX. Contact with the player is an oriented-box test in the traffic sim, the same pattern as the Actors disc test (`Vehicle/CarController.cs:130`). |
| Where traffic appears | Only in a ring around the player: vehicles spawn 400–1200 m away and out of view, and are retired at 1500 m (600 m behind the car). Density is set by road class, then by NVDB ÅDT once it is baked (P3), and scaled by hour, weekday and holiday. |
| Setting | TRAFFIC OFF / LOW / NORMAL in SETTINGS, `&traffic=off|low|normal` in links, stored in localStorage `rally.traffic`. Free drive defaults to NORMAL. Stages default to OFF (a rally stage is a closed road); the owner can change this (Q1). |
| Friends rooms | Traffic is **local per client**: it is seeded, but it is not synced (see §3.4). AI vehicles treat ghost cars as obstacles. Nothing changes on the wire. |
| Budgets (NORMAL) | CPU ≤ 1.0 ms/frame (sim + draw submission, FrameProbe `.traffic`). ≤ 32 live vehicles. ≤ 30 draw calls. ≤ 60 k triangles drawn. 1 shared 512² atlas. Heap ≤ 16 MB peak in total. |
| Code location | A new assembly `Runtime/Traffic` (`Rally.Traffic`) holds the pure sim, the rules and the mesh factory. Wiring lives in `Gameplay/GameController.Traffic.cs`. Tests go in `Tests/EditMode/Traffic`. |

## 1. Vehicle roster

### 1.1 What the data says (fetched 2026-12-12; sources listed)

- **Passenger car fleet**, SSB *bilreg*, 31 Dec 2025: 2 944 403 cars. Diesel 32.3 %, battery electric 32.1 %, petrol
  23.0 %, plug-in hybrid 7.1 %, hybrid 5.5 %. On 4 Dec 2025 OFV said that EVs had passed diesel in the fleet. The
  biggest brands in the fleet are VW, Toyota, Volvo and Mercedes. Average age is about 11 years (SNL, 2023).
  <https://www.ssb.no/transport-og-reiseliv/statistikker/bilreg>,
  <https://kommunikasjon.ntb.no/pressemelding/18741352/historisk-skifte-flere-elbiler-enn-dieselbiler-i-personbilparken>,
  <https://www.ssb.no/transport-og-reiseliv/faktaside/bil-og-transport>, <https://snl.no/personbiler_i_Norge>
- **New cars**: in 2024, 88.9 % were battery electric. The top sellers were Model Y, Model 3, EX30, ID.4, bZ4X, Enyaq,
  Ariya, ID.3, Yaris (hybrid) and Q4 e-tron. In 2025, 95.9 % were battery electric (99.3 % among private buyers). The top
  sellers were Model Y (27 621, a single-year record), ID.4, bZ4X, ID.7, Model 3, ID.3, EX40, EX30, Enyaq and Ariya.
  January–November 2026 was about 98 % electric.
  <https://www.motor1.com/news/746127/norway-2024-best-selling-cars/>,
  <https://kommunikasjon.ntb.no/pressemelding/18763598/2025-ble-et-elektrisk-jubelar>,
  <https://kommunikasjon.ntb.no/pressemelding/19160113/historisk-sterk-november-desember-blir-avgjorende-for-om-2026-blir-et-nytt-rekordar>
- **Other vehicles**, SSB 2025: 522 951 vans (86 % diesel), 65 528 lorries, 14 613 buses. Shares of vehicle-km in 2025:
  passenger cars 78.1 %, vans and small lorries 16.2 %, heavy lorries and road tractors 4.4 %, buses 1.3 %.
  <https://www.ssb.no/en/klreg>
- **Plates**: two letters + five digits (10000–99999 for cars), black on reflective white, with a blue EU band and "N".
  EVs use the E-series (EL, EK, EV, EB, … EP since 2025). Green plates mean *varebil klasse 2*.
  <https://www.vegvesen.no/en/vehicles/own-and-maintain/number-plates/number-plate-series/>, <https://snl.no/Norske_bilkjennetegn>
- **Not verified** (so these are estimates, labelled as such below): body-type shares, the most common models in the
  whole fleet, the heavy-vehicle share by road class, and how that share varies by hour or weekday. Trafikkdata.no
  hourly counts by length class could calibrate these later (an optional P3 task).

Because new cars drive more km than old ones, traffic is newer than the fleet. **Estimate**: about 40 % of the cars on
the road in 2026 are EVs (the fleet is 32 %).

### 1.2 The roster

These are generic look-alikes defined by body type. The silhouette carries the identity: wheelbase, overhangs, roofline
and lamp signature (`model-rally-cars`). There are no badges, grilles copied from a brand, brand names or liveries of
real operators.

**Passenger cars.** The shares are within passenger cars, and they are estimates built from §1.1.

| Id | Body type (reads like…) | Share | EL plates | L × W × H m, wheelbase |
|---|---|---|---|---|
| C1 | EV crossover, mid size (Model Y / ID.4 / bZ4X / Enyaq / Ariya class) | 28 % | 100 % | 4.75 × 1.92 × 1.62, 2.89 |
| C2 | EV fastback saloon (Model 3 / ID.7 class) | 7 % | 100 % | 4.72 × 1.85 × 1.44, 2.88 |
| C3 | Compact hatch (Golf / Yaris / Corolla / ID.3 / Leaf class) | 22 % | 45 % | 4.28 × 1.79 × 1.48, 2.65 |
| C4 | Estate, a Norwegian staple (V60/V70 / Octavia / Passat class; mostly diesel) | 20 % | 10 % | 4.80 × 1.85 × 1.48, 2.82 |
| C5 | Mid SUV, ICE or hybrid (RAV4 / XC60 / Tiguan class) | 13 % | 20 % | 4.65 × 1.88 × 1.68, 2.70 |
| C6 | Large 7-seat SUV (XC90 / Land Cruiser class) | 4 % | 10 % | 4.95 × 1.95 × 1.78, 2.98 |
| C7 | Double-cab pickup (Hilux / Ranger class) | 3 % | 0 % | 5.30 × 1.86 × 1.80, 3.10 |
| C8 | Older boxy saloon or estate (1990s–2000s) | 3 % | 0 % | 4.70 × 1.75 × 1.45, 2.75 |

Overall that is about 46 % EL plates, slightly above the 40 % estimate because EVs drive more. Lamp signatures differ
by type: a full-width light bar on C1/C2, separate lamps on C3–C8. EVs have a closed front, ICE cars a grille opening.

**Body colours** (estimate, typical for Norway): white 25, grey 20, black 18, silver 12, blue 12, red 6, green 3,
other 4.

**Vans** (16 % of light traffic by vehicle-km, SSB):

| Id | Type | Share of vans | Notes |
|---|---|---|---|
| V1 | Small van (Caddy / Berlingo class) | 40 % | 70 % white. Green plates on 50 % (estimate: varebil klasse 2). 15 % EL. |
| V2 | Large van (Transit / Sprinter class, high roof) | 60 % | 75 % white. Generic tradesman livery (one colour band, no text) on 20 %. Green plates on 40 %. 10 % EL. |

**Buses** (1.3 % of vehicle-km):

| Id | Type | Where and when | Length |
|---|---|---|---|
| B1 | City bus, 12 m low floor, 2–3 doors | Town streets (`place=town/city` and class 1–4 inside built-up areas) | 12.0 |
| B2 | Regional / express coach, high floor | Class 0–2 between towns | 13.5 |
| B3 | School bus (midibus with a "SKOLEBUSS" plate) | Rural class 2–4, Mon–Fri 07:00–08:30 and 13:00–15:30, outside school holidays (about 20 Jun – 18 Aug, Christmas, Easter via `FlagDays.EasterSunday`) | 9.0 |

Bus liveries are generic flat colours: red, green, or white with a blue band. No operator's livery is copied. The
destination display is a lit amber strip with no text at LOD1, and a generic place name of the region at LOD0 (P3, the
same font pipeline as signs).

**Trucks** (4.4 % of vehicle-km):

| Id | Type | Share of trucks | Where |
|---|---|---|---|
| T1 | Rigid distribution truck, box body (tipper variant 25 % of T1) | 40 % | Everywhere class 0–3; towns |
| T2 | Tractor + curtainside semi-trailer, 16.5 m | 35 % | Class 0–2 |
| T3 | Timber truck + trailer, loaded or empty, up to 24 m (red cab common, generic) | 15 % | Rural class 1–4 with forest nearby (SR16 forest share of the tile ≥ 30 %, via `Geo/Landcover/Sr16Source`) |
| T4 | Fuel tanker semi, plain white or silver | 5 % | Class 0–2 |
| T5 | Snow plough: rigid truck, front blade + side wing, orange beacons | special | Only when `WinterRoads` says snow or ice and the weather is snowing, or on a cover day. About 1 per 20 km of class 0–2 road. Speed 40–50 km/h. |

Farm tractors are left to the `build-norwegian-farm-life` plan. They are not in this roster.

### 1.3 Shares by road and time (estimates; calibrate in P3 with NVDB ÅDT "andel lange kjøretøy")

| Road | Cars | Vans | Buses | Trucks |
|---|---|---|---|---|
| Class 0 (E-roads, trunk, motorway) | 76 % | 13 % | 1.5 % | 9.5 % |
| Class 1–2 (primary / secondary) | 80 % | 13 % | 1.5 % | 5.5 % |
| Class 3–4 rural | 83 % | 13 % | 1 % (school bus windows) | 3 % (timber) |
| Town streets | 80 % | 14 % | 3 % (city bus) | 3 % |

Across the day, the truck share doubles from 22:00 to 05:00, buses mostly stop from 00:30 to 05:30, and vans fall away
at weekends.

**Traffic volume by hour** (an estimated Norwegian weekday curve, as % of the day per hour): 00–05: 0.5–1 %; 06: 3 %;
07–08: 7–8 %; 09–14: 5–6 %; 15–16: 8–9 %; 17–19: 6→4 %; 20–23: 3→1.5 %. Saturday is flatter, with a peak of 6 % at
11–14. Sunday and public holidays (`Core/FlagDays`, Easter) use the Saturday curve × 0.85 until 12:00. The time comes
from the scene clock (`Core/SceneTime`, the TIME picker), not the wall clock.

### 1.4 How the vehicles are made: procedural, decided

The choice was between **procedural C# low-poly** and **imported CC0/CC BY models**. Procedural wins:

- **No trademarks.** A generic body built from parameters can't copy a protected design. Imported "car kit" models are
  either brand look-alikes or a stylised look that doesn't match the game.
- **Small heap and few textures.** A mesh is a few KB, built once per type at start. There is one shared atlas and no
  normal maps.
- **Same style as the houses and animals.** Seeded, named parts, and LODs from the same profile.
- **Iteration.** A change is one number in the sheet.

The approach:

- `Traffic/VehicleSheet.cs` holds one row per type: length, width, height, wheelbase, front and rear overhang, wheel
  radius, ground clearance, bonnet height and slope, windscreen rake, roof length, tail type (hatch, notch, estate, box,
  bed), lamp layout, body segments (cab + box, tractor + trailer), mass, max acceleration and comfortable deceleration.
- `Traffic/VehicleMesh.cs` builds the body as a lofted side profile (about 10 stations) × a cross-section with a rounded
  shoulder, plus wheel arches cut as wedges. Glass is a separate submesh, using the dark tint region of the atlas. Lamps
  and the plate are quads mapped to the atlas. Wheels are one shared mesh (12-sided tyre + rim disc) drawn instanced.
- The material is `Traffic/Shaders/TrafficBody.shader` (URP Lit-like, simple): base colour per instance, lamp emission
  per instance (head, tail, brake, indicator, beacon), wet and snow darkening from the existing globals, and fog like
  `Rally/House`. It samples **one** texture (the atlas). Shadow caster only on LOD0.
- **The atlas** is 512² and generated by the editor (`Editor/TrafficTextures.cs`, like `TreeTextures.cs`). It holds:
  window tint, grille and mesh, tyre sidewall, rim, lamp lenses, the plate blank (white with EU band, the green van
  plate), 16 generic plates, and "SKOLEBUSS"/"BUSS" boards.

**Plates** are generic and never a real registration. They use the real pattern ("EL", "EP" or a district-letter pair,
plus five digits) but the digits always start with 0 (`EL 0 4127`). The car number range is 10000–99999, so a leading 0
can't be a real car plate. EVs get E-series prefixes and the rest get ordinary letter pairs. Plates can only be read at
LOD0 (< 25 m).

**Triangle budgets**:

| | LOD0 (< 60 m) | LOD1 (60–300 m) | LOD2 (300–1000 m) |
|---|---|---|---|
| Car or van | ≤ 1 200 tris + 4 instanced wheels (~120 each) | ≤ 350, wheels baked in | ≤ 40 (box + lamp quads) |
| Bus or truck (per segment) | ≤ 2 500 + wheels | ≤ 600 | ≤ 60 |

Beyond 1000 m, vehicles are only drawn as lamp points at night (an instanced quad), or not at all by day.

**Draw calls**: one `Graphics.DrawMeshInstanced` per (type, LOD, submesh) actually present, with a `MaterialPropertyBlock`
array for paint and lamps. This works on both WebGL 2 and WebGPU. Indirect/BRG is not needed at ≤ 32 vehicles. Wheels
are one draw. Expect about 15–25 draws at NORMAL.

**Textures**: one atlas in the traffic shader. The URP shadow and additional-light textures come on top. That is well
under the 16-texture WebGPU limit (`tasks/research_terrain_webgpu_20261211.md`).

**Heap**: the type meshes are about 18 types × 3 LODs ≈ 0.5 MB. Vehicle state is preallocated arrays of 64 (≈ 64 KB).
The atlas is 1 MB with mips. Junction and approach tables per loaded region are ≈ 1–3 MB. The total is well under
16 MB, with no per-frame allocation. Oslo is already at about 3.3 GB of the 4 GB cap, so this budget is a hard limit.

**Review**: build a review sheet per type (`build-asset-review-sheets`): a reference side photo of the *class* (from a
licensed source, or just the dimensions table) beside the live render, from chase distance, oncoming, and at dusk with
lamps.

## 2. Driving AI

### 2.1 The road data the AI uses (from the code)

- **Topology**: `Roads/RoadGraph.cs` `RoadLink` (junction to junction: `From/To` node keys, `Points`, `Heights`,
  `Length`, `RoadClass`, `Barred`, `Tunnel`) through `LinksFrom(node)` (`RoadGraph.cs:1222`). Both directions of every
  way are added today (`RoadGraph.cs:1209-1213`), even for one-way streets.
  **P0 change**: add to `RoadLink` the fields `Oneway` (from `OnewayOf`, `:762`), `Roundabout`, `Kmh` (OSM `maxspeed`),
  `Half` (the NVDB width the ribbon uses, `LaneSpec.Half`), `Lanes` (OSM `lanes`, already parsed in
  `Roads/RoadWidths.cs:106`) and `Access`. Then the traffic layer can drop links that run against a one-way (the stage
  walk is unaffected because it reads the same fields).
- **Access**: `IsBarred` (`RoadGraph.cs:404`) lumps motorways and trunks together with private, pedestrian and busway.
  Traffic must use motorways and trunks, buses must also use busways, and no vehicle may use private or pedestrian
  links. So `Access` becomes a small enum (`Public`, `Motorway`, `PsvOnly`, `Private`, `Closed`) computed beside
  `Barred` (`Barred` stays unchanged).
- **Lane centre**: right-hand traffic.
  - Two-way road: lane *i* (from the right edge) has offset = −(Half − (i + 0.5)·w) along the left normal (−tz, tx)
    (`RoadHit.Side` convention), with lane width w = Half / lanesPerDir (2.5–3.5 m). When `Lanes` is unknown it is 1 per
    direction.
  - One-way road: lanes spread across the full width.
  - Roundabout ring: one lane, 0.4·Half from the outer edge.
- **Height**: from `RoadLink.Heights` (graded carriageway). Pitch comes from the slope, and roll follows the
  `Banking`/`RoadSample.Bank` only at LOD0 (P2). Bridges and tunnels are already in the graded line.
- **Speed limit**: NVDB 105 polylines (`SpeedLimitSegment`, the same lookup as `Gameplay/SpeedLimitRule.KmhAt`, the
  zone fallback `SignPlacement.ZoneKmhAt`), then OSM `Kmh`, then `RoadMarkings.DefaultKmh(kind)`. It is sampled once per
  25 m into a per-link profile when the first vehicle enters the link, and cached per link with an LRU.
- **Curvature**: computed from the link's own points (the turn angle over ±15 m gives the radius). NVDB 639 is not
  needed.
- **Junctions**: `Roads/RoadJunctions.cs`:
  - `JunctionKind.Priority` with `JunctionArm.Through` = the main road guessed from the geometry.
  - `Crossing` = an uncontrolled junction with no through road.
  - `Merge` = slip road.
  - `RoadGraph.FindRings` = roundabouts.
- **Signs**: NVDB 96 plates (`Geo/Sources/ISignSource.cs` `SignPlate`, Number + Facing + Side + Position): 202 Vikeplikt
  (give way), 204 Stopp, 206 Forkjørsveg (priority road), 208 End of priority road. They are matched to an arm when they
  are within 30 m of the node, on that arm, and facing traffic going toward the node (reuse
  `SignPlacement.FaceDirection`).
- **Signals**: `World/Signals/SignalPlacement.cs` `TrafficPlant.Lines` (`StopLine` Point/Dir/Half/Group) and
  `SignalCycle.MustStop` / `Vehicle(...)` on the `SignalLayer.Clock`. Another agent is fixing light sync right now
  (`tasks/plan_20261212_signal_sync.md`: one controller per junction, groups from stop-line axes). Traffic **reads only
  `TrafficPlant.Lines` + `SignalCycle`**, so it gets the fix automatically. P2 must wait until that work lands.
- **Pedestrian crossings and speed bumps**: NVDB 174 Gangfelt and 103 Fartsdemper are already downloaded
  (`bake/download_nvdb.py`), but nothing reads them at runtime yet. They are read through
  `BundleSource.NvdbObjects(type, bounds)` (`Geo/Bundle/BundleSource.cs:473`).
- **Bus stops**: NVDB 47 Trafikklomme (lay-by, bus stop) and 25 Leskur are already downloaded, but not read yet (P3).
- **Ferries**: ferry routes are not links (`RoadWalk.cs:17`). Ferjekai 64 is downloaded.

All of this is built per loaded region into a `TrafficNet`: directed lane links and an approach-rule table keyed by
(way, direction, node). It is rebuilt only when `RoadGraph.Version` changes, sliced across frames with
`Core/WorkBudget`, and released with its region (`RoadGraph.KeepNetworks = 6`).

### 2.2 Longitudinal control: IDM, deterministic

`a = a_max · [1 − (v/v0)^4 − (s*/s)^2]`, with `s* = s0 + v·T + v·Δv / (2√(a_max·b))`.

- **v0** (target speed) is the minimum of:
  - the posted limit × the driver factor (seeded per vehicle: 0.95–1.08; trucks and buses 0.9–1.0, and ≤ 80 km/h, or
    ≤ 60 for trucks over 3.5 t where the limit is higher);
  - the curve speed √(a_lat·R), with a_lat 2.0 m/s² for cars and 1.3 for heavy vehicles;
  - the winter and weather factor: `WinterRoads` PackedSnow 0.85, Ice 0.75, rain 0.95. The limit is applied
    *ahead* by a look-ahead brake to the next lower point in the profile at comfortable deceleration b.
- **T** (headway): 2.0 s (the 2-second rule), 2.5 s in rain and 3.0 s on snow or ice (seeded ±0.3). s0 = 2 m (cars) or
  3 m (heavy).
- **Acceleration and braking**: a_max is 1.5 m/s² for cars, 2.0 for EVs, 0.8 for trucks and buses. b is 2.0
  (comfortable). Emergency braking is capped at 8 m/s² (cars) or 6 m/s² (heavy).
- **Leader**: the nearest vehicle ahead in the same lane, on this link and the next 2 links of its planned path. Each
  lane link keeps its vehicles in an S-sorted list. The player and ghost cars are inserted as virtual vehicles when they
  are within 1.2 lane widths of the lane centre and heading within 60° of the lane (an oncoming player is handled in
  §2.6).
- **Stop targets**: the virtual "leader" can be a stop line or a junction entry. It is a standing obstacle at the
  line, so one formula handles red lights, give way and stop signs.

### 2.3 Path choice and lanes

- At each node the vehicle picks the next lane link with a seeded weighted choice. Straight on the same or a higher
  class is favoured: weight ∝ class factor × straightness. Banned choices: a U-turn, a one-way against its direction,
  `Private`/`Closed` links, `Motorway` for buses on local service, and class 4 links for semi-trailers or tankers.
- The path is planned 2 links ahead, so turn signals start about 3 s before the node.
- Dead ends: the vehicle stops at the end (lights off, "parked"), then despawns when it is out of view.
- Multi-lane (P4): keep right. Change lanes left to pass a slower leader when the gap allows (MOBIL-lite: gain > 0.2
  m/s², and the safe-gap rule for the new follower), then return right.

### 2.4 Junction rules (P2), per approach (way, direction, node)

| Approach rule | From | Behaviour |
|---|---|---|
| `Signal` | a `StopLine` of a plant within 60 m of the node, on this lane (dot(Dir, heading) > 0.7, lateral ≤ Half) | Stop line = obstacle while `SignalCycle.MustStop(plant, group, t, grace 0)`. On amber: stop if v²/(2·3 m/s²) < the distance to the line, else go. Red+amber = stop (Norwegian rule, already in `MustStop`). |
| `Stop` | sign 204 on the arm | Full stop (v < 0.3 m/s for 1 s) at the line, then gap acceptance as for give way. |
| `GiveWay` | sign 202, a non-Through arm of a `Priority` node, a `Merge` side arm, or a roundabout entry | Slow to ≤ 20 km/h (≤ 15 at roundabouts) 15 m before the node, and enter only if no conflicting priority vehicle (or the player) reaches the conflict point within the critical gap (4.0 s straight or right, 5.0 s left turn; 3.5 s at roundabouts). |
| `Priority` | sign 206 / Through arm / on the ring | Go. Still brake for any obstacle physically in the path (the player running a give way). |
| `RightHand` (høyreregelen) | `JunctionKind.Crossing` with no signs or signals | Yield to vehicles approaching from the right (arm direction rotated clockwise relative to own heading: cross(own, other) < 0 in E-N), within 5 s of the node. **Deadlock** (all arms occupied, everyone waiting > 2 s): the vehicle with the lowest id goes, which is the usual Norwegian negotiation. |
| Left turn on a priority road | own Through arm turning left | Yields to oncoming traffic (rule 2.4 of the trafikkregler): oncoming ETA to the conflict point > 4 s. |

When a sign disagrees with the geometry, the sign wins. A junction box lock (one vehicle per conflicting path inside the
node radius) is the safety net that prevents overlap whatever the rules say. P1 uses only this lock.

**Roundabouts**: enter after giving way to ring traffic arriving from the left (in right-hand traffic, ring traffic
comes from the left). Indicate right before your exit. Never stop on the ring.

**Pedestrian crossings** (NVDB 174): the game has no pedestrians yet. A signal crossing is a `Signal` approach (plants
with `Use == "Gangfelt"`, already cycling). A plain crossing does nothing until pedestrian actors exist
(`design-drunkard-brawls`); then it becomes a `GiveWay` to pedestrians. **Speed bumps** (103): v0 = 30 km/h for ±10 m.

**Headlights**: always on (dipped beams are required in Norway day and night), as emissive lamps. At night on HIGH only,
the 2 nearest oncoming vehicles get a real spot light through the existing `AdditionalLights.hlsl` shaping
(`Core/HeadlightBeam.cs`). The others have glare quads only. Brake lights follow a < −0.5 m/s². Turn signals follow
§2.3. Hazard lights come on when stopped after a crash.

**Tunnels**: no lane changes, no stopping except in a queue, limits from the data. A `Tunnel` plant (dark or flashing)
is already handled by `MustStop`. Vehicles never spawn or despawn inside a tunnel within 300 m of the player.

**Ferries**: vehicles that reach a Ferjekai road end stop in a queue and park (P4: a static queue of 3–8 vehicles in
the lanes at quays). Traffic never boards.

**Animals**: a live `CrossingActor` (`Actors/ActorManager.Live`) within the lane ±1 m is a standing obstacle, so the
vehicle stops. Animals react only to the player, as today. AI vehicles never hit animals: they brake with the
emergency cap, and the obstacle is known from the moment the animal spawns. Planned animal encounters stay tied to the
player.

**Winter**: handled by v0, T and b (above). The plough (T5) drives at 40–50 km/h, so queues form behind it, which is
realistic.

### 2.5 Kinematics

The state is (lane link, s, lateral offset d, v). Position = polyline(s) + leftNormal·d, stored in `Utm33` (double) and
converted to the floating origin only for drawing (`Core/FloatingOrigin`; the pure sim never sees the rebase).

Heading comes from the tangent at s + 0.5·wheelbase, so the front axle leads. Lane changes use a lateral cosine ramp
over 4 s. Trailers (T2, T3, T4) follow the hitch with a simple tractrix (`yaw_t += v/L_t · sin(yaw_c − yaw_t)·dt`), so
they cut in at bends.

### 2.6 Reacting to the player

- **Player ahead in the lane**: the player is the IDM leader.
- **Player cutting in or stopped in the road**: the player is an obstacle, and the vehicle brakes up to the emergency
  cap. If even that cannot avoid contact, contact happens: there is no teleporting.
- **Player oncoming in the vehicle's lane**: if the time to meet is < 4 s, brake and shift up to 0.8 m toward the right
  edge, and sound the horn (an audio hook id for `build-driving-audio`).
- **Player at a junction** (when the player has right of way): the AI treats the player like any conflicting vehicle,
  using the player's position and velocity.
- **Rear-ended by the player**: see collisions below.
- **AI vehicles never deliberately ram anything, and never reverse.**

**Collisions** use a 2D OBB SAT test between the player's body box (`CarSpec.BodySize`) and each vehicle within 30 m:

- **Player side**: `CarController.ApplyExternalHit(normal, closingSpeed, mass)` does the damage (the existing path).
  A new `CarController.HitVehicle(...)`, alongside `HitAnimal` (`CarController.cs:187`), does a 2D impulse exchange by
  mass (car 1 800 kg, van 2 500, bus 15 000, truck 18 000–40 000) with restitution 0.15. A bus or truck stops the
  player.
- **AI side**: the vehicle gets the opposite impulse, enters `Crashed` (slides with friction 0.7 g and yaw spin, then
  stops with hazard lights on, plus a damage tint at LOD0). It despawns once out of view for 20 s. Vehicles behind
  queue; from P4 they pass it.
- **Events**: `TrafficHit` once per contact pair (cooldown 2 s), for audio, the camera shake, the LOG bar and `GameFlow`.
- **Penalty**: in free drive, damage only. On a stage with traffic on, the proposal is **no extra time penalty**: the
  damage, the lost speed and the queue are the penalty (Q1).
- AI-vs-AI contact can't happen by construction (IDM + the junction lock). A test asserts no overlap.

## 3. Spawning and density

### 3.1 Ring

- Spawn candidates are lane links in the loaded network (`RoadGraph.HasTile`) within 400–1200 m of the player along
  the road, or 250–1200 m when the spot is behind the camera (dot < −0.2) or in a tunnel the player is not in.
- Never within 250 m in view.
- Retire at > 1500 m, or > 600 m behind and out of view.
- At start (the end of loading) and after a teleport or RECOVER, the ring is filled at equilibrium density at once,
  including vehicles near the player but out of view, so the world doesn't start empty.

### 3.2 Density

Target per lane-direction is k = q / v. q = ÅDT × hour share / 2 directions. ÅDT comes from NVDB 540 when baked (P3),
else from the class default:

| Class | Default ÅDT | k at noon (veh/km/direction) |
|---|---|---|
| 0 | 12 000 | ~4 |
| 1 | 4 000 | ~1.5 |
| 2 | 1 500 | ~0.6 |
| 3 | 600 | ~0.25 |
| 4 | 150 | ~0.06 |
| Town streets (inside `place` polygons, class 3–4) | ×3 | |

Caps on live vehicles:

| Setting | Cap | Notes |
|---|---|---|
| NORMAL | 32 | |
| LOW | 12 | |
| OFF | 0 | |

When the cap binds, the nearest links win. A spawner keeps each link's count near k·length with seeded Poisson
arrivals at the link's entry that is farther from the player.

**P3 bake change**: add NVDB **540 Trafikkmengde** (ÅDT, total; ÅDT, andel lange kjøretøy; År gjeldende for) to
`bake/download_nvdb.py` `TYPES` and the bundle. The heavy share per road then replaces the §1.3 table where known.
Property ids must be checked against the NVDB catalogue before baking, and this needs a data-bundle republish (Q2).

### 3.3 Seeding

Each spawn's identity (type, colour, plate, driver factor, headway, route weights) comes from `RallyRandom` seeded by
(link canonical key as in `Gameplay/FreeDriveSectors` `FreeSector.Key`, arrival index, a 60 s game-clock bucket). The
same road at the same game time gets the same mix (tests, replays, `?bench` repeatability). The *sim* is deterministic
given the same inputs.

### 3.4 Friends rooms: local traffic, decided

Traffic is not synced:

1. Each client streams its own road regions and runs signals on its own `Time.timeAsDouble` (`SignalLayer.Clock`), so
   the inputs already differ.
2. AI reacts to the local player, and sees others only as ghosts 120 ms late (`Net/GhostCarView`).
3. Syncing about 30 vehicles × peers at 80 ms would multiply the `Session.StateRateMs` traffic and break
   byte-compatibility with JS clients.

Instead:

- AI vehicles treat ghosts as obstacles and leaders, so a friend is never driven through.
- The seeding makes the mix and the places look alike.
- The setting is per client and is not sent on the wire.

This is stated in the Help text ("traffic is your own; friends see their own").

### 3.5 Stages

A stage is a closed road, so the default is TRAFFIC OFF on stages. When it is on:

- Spawn only off the stage route plus on the route *ahead*.
- No oncoming traffic on the route on stages until P4. The stage route `StageRoute` is known, and the route's
  `RoadLink`s are flagged.
- The endless `RoadWalk` uses the same rule.
- `&traffic=` goes into share links like `&tyres=`.

## 4. Architecture

```mermaid
flowchart LR
  RG[Rally.Roads RoadGraph / RoadLink+fields / RoadJunctions] --> TN[Traffic.TrafficNet<br/>lane links, approach rules, profiles]
  SG[Rally.World SignalLayer.Plants + SignalCycle] --> TN
  SN[NVDB 96 signs, 105 limits, 174, 103, 47 via BundleSource] --> TN
  TN --> SIM[Traffic.TrafficSim<br/>pure C#: spawn ring, IDM, junction rules, LOD rates, OBB contacts]
  CAR[Vehicle.CarController pose/vel] --> SIM
  ACT[Actors.ActorManager.Live] --> SIM
  GH[Net ghosts] --> SIM
  SIM -- TrafficHit --> GC[Gameplay/GameController.Traffic.cs<br/>damage, audio, LOG, setting, URL]
  SIM --> VIEW[Traffic.TrafficView<br/>DrawMeshInstanced per type/LOD, MPB paint+lamps, spot lights]
  VIEW --> MESH[Traffic.VehicleMesh + VehicleSheet<br/>procedural, built once]
```

- **Assembly** `Rally.Traffic` (`Runtime/Traffic/`) references Core, Geo, Roads, World and Unity.Mathematics. It does
  not reference Actors or Net: live animals and ghosts are passed in as plain `Obstacle` structs by Gameplay. Gameplay
  references Traffic. Traffic is not an Actor kind (Actors stay animal-only, as the owner set on 2026-12-08), but it
  copies the Actors contract: a pure sim with no Unity objects, events out, and a separate view.
- **Files** (planned):

  | File | Contents |
  |---|---|
  | `VehicleSheet.cs` | roster rows |
  | `VehicleMesh.cs` | factory |
  | `TrafficNet.cs` | lane graph and profiles |
  | `ApproachRules.cs` | the sign, junction and signal mapping |
  | `Idm.cs` | IDM model |
  | `JunctionGate.cs` | gap acceptance, høyreregel, lock |
  | `TrafficSpawner.cs` | ring, density, seeding |
  | `TrafficSim.cs` | owner, LOD rates, contacts |
  | `TrafficView.cs` | MonoBehaviour, drawing, lights |
  | `Shaders/TrafficBody.shader` | body shader |
  | `Editor/TrafficTextures.cs` | atlas |
  | `Gameplay/GameController.Traffic.cs` | setting, URL, wiring, hit handling |
  | `Tests/EditMode/Traffic/*` | tests |

- **Update order**: after `CarController.Update` (the player pose), in the same place `actors.Update` runs
  (`Gameplay/GameController.cs` around `:1300/:1463`), wrapped in `FrameProbe` `.traffic` / `.traffic.draw`.
- **LOD update rates**:

  | Distance | Updates |
  |---|---|
  | < 250 m | every frame (IDM + rules + contacts) |
  | 250–800 m | 10 Hz, with the pose interpolated for drawing |
  | > 800 m | 2 Hz, rules simplified (signals still obeyed; gap acceptance replaced by the lock) |

  Contacts are tested only within 30 m.
- **Jobs and Burst**: not in P1. 32 vehicles of scalar math cost far under 0.3 ms. The web build is single-threaded,
  so jobs would gain nothing (`optimize-web-frame-time`). The data is kept in struct arrays (SoA-friendly) so Burst can
  be added later if measurements ask for it.
- **QUALITY**: traffic count is a gameplay setting (TRAFFIC), not part of the `QualityLadder`
  (`Core/AdaptiveQuality.cs`). The view reads the ladder: when `FullResolution` is off, LOD distances shrink by 40 % and
  the AI spot lights go. When `Shadows` is off, traffic casts no shadows. A new `QualityFeature.Traffic` step is added
  only if `&qsweep` measures traffic over 1 ms. That changes the ladder order and its tests, so it is decided with numbers.
- **Frame budget at NORMAL** on the reference machine (GTX 1060, 2560×1440, WebGPU), as measured by `?bench` + `?probe`:
  CPU sim ≤ 0.6 ms and draw submission ≤ 0.4 ms (≤ 1.0 ms in total, p95 ≤ 1.5 ms), GPU delta ≤ 1 ms by day. WebGL 2 is
  checked too.
- **Memory** (§1.4): ≤ 16 MB peak in total. MemoryProbe and an A/B heap run in Oslo (Tullinløkka, per lessons
  2026-12-11/12: split managed from native, compare peaks over 3 runs) with TRAFFIC OFF vs NORMAL.
- **RedLightWatch** stays the player's rule. AI has its own `MustStop` use. RedLightWatch is not given AI positions.
- **ActorManager**: unchanged. Gameplay passes `Live` animals to the traffic sim as obstacles.

## 5. Phases

### P0: data and assets groundwork
- [x] `RoadLink` gets `Oneway`, `Roundabout`, `Kmh`, `Half`, `Lanes`, `Access` (`RoadGraph.cs:1209`). RoadGraph tests
      cover the one-way direction on both link copies, roundabout ring links, a busway as `PsvOnly`, and the E6 as
      `Motorway`, not `Closed`.
- [x] `TrafficNet`: directed lane links per loaded region, sliced by `WorkBudget`, released with the region. Tests:
      one-way never offered against direction, a lane offset on the right side (E-N), rebuild on `RoadGraph.Version`.
- [ ] (partly: sheet, mesh, shader, lineup done; LOD0 bodies ≤ 1 200 triangles added 2026-12-21 evening; atlas and review sheet open) `VehicleSheet` + `VehicleMesh` + `TrafficTextures` atlas + `TrafficBody.shader`. PreviewShots
      `-previewTraffic` lineup (all 18 types, side and front, day and dusk). Asset review sheet
      (`build-asset-review-sheets`). Triangle and heap counts logged.
- Verify: the EditMode suite is green; the lineup has been looked at; no brand cues (owner looks at the sheet).
- Risk: link field changes touch the stage walk. Mitigation: the walk reads `Barred` as before. Run RoadWalk tests.

### P1: cars on the road (no rules beyond following and limits)
- [x] `Idm`, the speed profile (limit → OSM → class default; curve speed; winter and wet), following, stop at dead ends.
- [x] Spawner ring + density by class and hour + seeding + cap; equilibrium fill at start; despawn out of view.
- [x] Junctions: path choice + the junction box lock only (no overlap, no priority logic yet); turn signals.
- [x] (seen in the web build 2026-12-20, E6 by Lillehammer, after the material-asset fix) View: C1–C8 + V1–V2, LOD0–2, instanced draws, paint and lamps (headlights always, brake, indicators).
- [x] (ghosts: `AddGhostObstacles`, leaders and obstacles, no contacts; two-tab room smoke not run) Player and ghosts as leaders and obstacles, OBB contacts, `TrafficHit`, `CarController.HitVehicle`, Crashed state.
- [x] (row shown, default OFF; `&traffic=`, `rally.traffic`, unity/README, ARCHITECTURE, CHANGES, Help paragraph) TRAFFIC OFF/LOW/NORMAL row (`GameController.Settings` `StepSetting`, `Hud.uxml` row), `&traffic=`,
      `rally.traffic`, Help text, unity/README "## Traffic", ARCHITECTURE (Traffic row + diagram), CHANGES.
- Tests:
  - IDM steady following gap within 10 % of s0 + vT.
  - Never above the limit × factor.
  - R = 50 m bend speed ≤ √(2·50) + 5 %.
  - No spawn in view < 250 m.
  - Retire > 1500 m.
  - Same seed gives the same spawns.
  - Rebase-safe.
  - A player cut-in gives deceleration ≤ the cap and no overlap when avoidable.
  - Contact raises one event.
  - Crashed vehicles stop.
  - 1 000 simulated seconds of 32 vehicles: no AI-AI overlap, no NaN.
  - Each test fails first on a stub.
- Browser:
  - E6 north of Gardermoen and Lillehammer town (`?drive=`), Jørpeland (59.025, 6.05).
  - Day, dusk and night shots that have been looked at.
  - `?bench&traffic=normal` vs `off`: average and p95, `.traffic` probe ≤ 1 ms.
  - Heap A/B in Oslo.
  - WebGL 2 and a phone width.
- Risk: the junction lock alone looks odd at busy crossings, and cars may stand in queues. This is accepted for P1 and
  fixed in P2.

### P2: rules (needs `plan_20261212_signal_sync` landed)
- [ ] `ApproachRules` from `RoadJunctions` kinds + NVDB 202/204/206/208 sign matching + plant stop lines. Conflicts:
      the sign wins over the geometry.
- [ ] (partly, 2026-12-21 evening: signals done — stop at red, red+amber and a dark plant's red flash, amber only when the stop is comfortable, no box held while waiting; the rest open) Signals (amber decision, red+amber = stop), stop signs (full stop), give way, priority road, left turn yielding
      to oncoming, høyreregel with the deadlock breaker, roundabouts (yield to the ring, signal at the exit).
- [ ] (partly, 2026-12-21 evening: animals as obstacles done — the live actors within 600 m are leaders) Speed bumps (103), signal pedestrian crossings, animals as obstacles, tunnel rules, winter and wet headway.
- [ ] The AI yields to the player when the player has right of way, and brakes when the player takes it wrongly.
- Tests (fixtures from real places, like the signal-sync plan):
  - Trondheim Olav Tryggvasons gate signal chain: no vehicle crosses a line while `MustStop`.
  - A Priority T-junction from a RoadGraph fixture.
  - A 4-way uncontrolled crossing: right-hand order and deadlock resolution < 5 s.
  - A roundabout from a FindRings fixture: entering never cuts a ring vehicle within 3.5 s.
  - A stop sign: v = 0 reached.
  - Moose in the lane: stop with no contact.
- Browser: Lillehammer lights at two moments, a roundabout, a give-way at a rural T-junction; a short video or shot
  sequence; frame numbers re-run.
- Risk: the geometric Through guess is wrong where signs are missing → a wrong yield. Mitigation: the lock is still the
  safety net, and wrong cases are logged (`traffic: rule conflict` once per node).

### P3: buses and trucks
- [ ] B1–B3, T1–T5 meshes (multi-segment, trailer tractrix), heavy acceleration and deceleration, truck limits, route
      class bans.
- [ ] Bus stops: NVDB 47 Trafikklomme (+ 25 Leskur) → stop points per lane link. City and regional buses pull in,
      indicate, dwell 15–30 s, pull out. Cars behind wait. The bus stop sign 512 is already drawn.
- [ ] School bus windows; timber trucks by SR16 forest share; tankers; plough in snow (beacons, slow, queue).
- [ ] Bake NVDB 540 ÅDT (+ heavy share) into the bundle (`bake/download_nvdb.py`, `bake_nvdb.py`, `verify_bundle.py`;
      republish the data bundle only when the owner asks, `ship-grand-tour`). Density and shares read it, with class
      defaults as the fallback.
- Tests: bus dwell and release, a trailer stays within the lane +0.8 m on R = 25 m, trucks are not routed on class 4
  (except timber), school bus only in its window, the plough only in snow, ÅDT density within ±20 % of the target over
  1 h of sim.
- Browser: a town with a bus stop, the E6 at night (truck share), a forest road with a timber truck, winter with the
  plough; frame and heap re-run (heavy LOD0 triangles).
- Risk: long vehicles at tight junctions overrun kerbs. Mitigation: heavy vehicles avoid class 4 and tight turns
  (R < 12 m) in path choice.

### P4: multi-lane, overtaking, parked cars, ferry queues
- [ ] Multi-lane keep-right and passing (MOBIL-lite) on motorways and 2+1 roads.
- [ ] Overtaking on 2-lane rural roads only where the centre line allows it (the N302 sight flags already computed by
      `RoadGraph.SightFlags` / `RoadMarkings`), with oncoming gap ≥ 12 s and v_leader < 0.85·v0. Never in tunnels or
      near junctions.
- [ ] Parked cars: static instances along residential streets and in OSM `amenity=parking` areas (already in the
      bundle's roadx, `OverpassQuery.cs:68`). Seeded per area, near the player only, no sim cost. Plus queues at
      Ferjekai 64.
- [ ] Crashed or stopped vehicles are passed when the oncoming lane is clear.
- Tests: passing completes with no oncoming conflict; no overtake on a solid line; parked cars never on a carriageway
  lane; the ferry queue is stable.
- Browser and bench as before, plus friends-room smoke (two tabs: no errors, ghosts respected).

### After each phase
- [ ] Review section in this file (numbers: ms avg/p95, draws, triangles, heap peak; shots looked at), CHANGES, README,
      Help, ARCHITECTURE, lessons if something went wrong. Never `git add -A`.

## 6. Open questions for the owner
1. **Stages**: should TRAFFIC default to OFF on stages (a closed road) and NORMAL in free drive? If traffic is on during
   a stage, is damage plus lost time enough, or should there be an extra time penalty for hitting traffic?
2. **ÅDT**: may we add NVDB 540 (Trafikkmengde) to the bake and the data bundle in P3? That needs a data-bundle
   republish.
3. **Friends rooms**: is local, per-client traffic acceptable? Friends would not see each other's AI cars in the same
   places.

**Owner answers (2026-12-12):**
1. TRAFFIC defaults to OFF on stages. When it is on, damage plus lost time is enough; no extra time penalty.
2. Yes: add NVDB 540 traffic counts (ÅDT) to the bake and data bundle; one data-bundle republish.
3. Yes: local, per-client traffic is fine in friends rooms.

## Review (P0 and the first P1 slice, 2026-12-20 night)

Built in a clone (`/home/pc/rally-bake/work/traffic1`), not committed. Skills used: model-rally-cars (silhouette, lamp
signature, no brands), build-roadside-actor-system (pure sim + events + separate view, Actors untouched),
optimize-web-frame-time (WorkBudget slices, no per-frame allocation, FrameProbe sections), test-driving-game (tests that fail
first, lineup pictures), design-driving-hud (the SETTINGS row), author-real-road-stages (stages keep traffic off by default).

- **RoadLink fields** as §2.1 says (`Oneway` per copy: +1 / −1 / 0; rings and motorways one-way; `Access` = `RoadGraph.AccessOf`).
  `Barred` unchanged. Found and fixed on the way: the two halves of a roundabout ring with one arm node besides its start had one
  link key, so the second half was missing from the link graph (the ring test failed with 2 links instead of 4 before the fix).
- **TrafficNet** covers the whole loaded link graph (one net, not one per region: the graph already holds only loaded tiles and
  drops them with their regions), rebuilt in WorkBudget slices on `RoadGraph.Version` (at most every 3 s in the game), swapped in
  at the end; vehicles are remapped by (road link, lane).
- **Assets**: C1–C8 and V1–V2 procedural bodies, ≤ 350 triangles each (LOD0 = LOD1, under LOD1's budget), LOD2 box ≤ 40, one
  12-sided wheel. Parts are vertex colours; the 512² atlas (plate digits, grille texture, boards) is not built yet.
- **Sim**: IDM + per-lane profile (limit → NVDB zone hook → class default; curve speed), ring spawn/retire, class density × hour
  curve, cap, seeded identity, path choice, one box lock per node, dead ends park, the player as leader and obstacle, OBB
  contacts → `ApplyCarHit` by masses, crashed vehicles stop with hazards. Lane centres blend over 6 m either side of a node.
- Numbers, pictures and browser checks: see `/tmp/claude-1000/s/870006005099/scratchpad/traffic_status.md` until they are
  copied here.
- Open: atlas and review sheet, ghosts as obstacles, the Help text and unhiding the row after the browser checks (E6 Gardermoen,
  Lillehammer, Jørpeland; day/dusk/night; `?bench&traffic=normal` vs off; heap A/B in Oslo; WebGL 2 and a phone width).

### Review update 2026-12-20 21:40 UTC
- Browser (own web build, headless Chrome on the GTX 1060, WebGL 2, Lillehammer and E6): 0 errors; 32 vehicles live, lane graph
  14 k lanes, sim + draw submission 0.15–0.2 ms avg, p95 ≤ 0.7 ms; a player contact is logged once. **Vehicles are not visible**
  although the nearest is 17 m away: the instanced draw does not show in the web build (lineup in the editor does). First fix tried
  (RenderParams camera null like the boats) is not built yet. Default stays OFF until a vehicle is seen.
- First frame of a region's lane-graph build took 23 ms once (sliced build needs a smaller first slice).

### Review update 2026-12-20 22:20 UTC
- Cause of the invisible vehicles: the body material was made at runtime (`new Material(shader)`); with GraphicsSettings
  instancing stripping "Strip Unused" the build kept no instancing variants, so RenderMeshInstanced drew nothing (a plain
  RenderMesh of the same mesh and material showed). Fixed with the asset `Resources/Traffic/TrafficBody.mat` (instancing on).
  Vehicles now show in the web build (E6 drive: cars, a van passing in the oncoming lane, tail lamps lit). Boats, birds and the
  Vigeland statues use the same runtime-material pattern (not checked).
- Spawner: in towns, where the cap fills nearer than 1200 m, vehicles spawn only as far as it fills (SpawnRadius) and retire
  300 m beyond it. Vehicles slow to the turn's curve speed at nodes (TurnV).
- Full EditMode suite 1586 / 1585 passed / 1 skipped. Traffic stays OFF by default (owner's call to switch on).

### Review update 2026-12-21 evening (P2 slice: bodies, town density, signals, animals)
- Built in a clone (`/home/pc/rally-bake/work/traffic2`), not committed. Skills: model-rally-cars, optimize-web-frame-time,
  test-driving-game, build-norwegian-driving-towns.
- LOD0 bodies (`VehicleMesh.Near`) 320–364 triangles (budget 1 200), LOD1 124–152, LOD2 18, wheel 64; all meshes 0.5 MB.
  LOD0 within 60 m (30 m phone / full traffic off). Lineup looked at: smoother shoulders, B-pillars, mirrors, dark wheel wells;
  still a simple low-poly style.
- Town streets (OSM limit ≤ 50, class ≥ 1) ×3 density. Signals: stop at red / red+amber / dark red flash, amber only when a
  comfortable stop is possible, no box held while waiting. Live animals within 600 m are leaders.
- Full EditMode suite 1663 run, 1660 passed, 0 failed (3 skipped).
- Browser (own web build, WebGL 2, headless GTX 1060, two runs in parallel so the AUTO ladder dropped to half traffic):
  Kirkeveien 16:30 day and dark, 0 errors; 32 live within ~10 s of the lane graph, nearest 28–56 m, traffic 0.35–0.8 ms avg,
  p95 ≤ 2.1 ms. In the pictures only a few cars show (one with lit lamps at a side street); a car in view on the street is
  not yet the rule. The "E6" point (60.2550, 11.1520) was not on the E6 (live 0–6): no E6 verdict this round.
- Open: priority / give way / stop signs / roundabouts, a junction fixture for signals in a real town, E6 and phone runs, ON-by-default call.

### Review update 2026-12-22 (bodies; owner: "look more realistic")
- New: `VehicleShape` (the surface), `VehicleSkin` (one painted texture per type instead of the planned shared atlas: each type is its own
  draw anyway, and a type that never comes near is never painted), `VehicleMesh` (four levels of one surface), `Rally/TrafficBody` (clear
  coat, dirt). The imported CC BY cars in `Art/Cars` were not used: they are the player's cars, brands, and far over the budget.
- Triangles near / body / mid / far: 1 260-1 420 / 268-300 / 132-144 / 30-32, wheel 240 (phone 48).
- Browser (own web build, WebGL 2, headless GTX 1060, `&bench&probe&traffic=normal`, E6 by Gardermoen 60.15685, 11.15076, old / new, two runs
  each, nothing else of ours running): desktop HIGH 39.3 and 75.1 / 37.8 and 48.6 ms (the machine's own spread is far larger than the traffic),
  phone emulation 16.8 and 17.1 / 17.2 and 16.9 ms; drawing the traffic 0.05 / 0.06 ms a frame on the phone path. 0 console errors.
- One full screen (2 Mpx) of the body shader alone, a GLSL copy without shadows, WebGL timer: before 0.10 ms, new 0.17 ms, `_Plain` 0.10 ms.
- The E6 point of the earlier rounds (60.2550, 11.1520) is a gravel road. On the E6 itself 32 of 32 are live within seconds, 13-200 m away; stand
  still in the lane and a queue forms behind you: turn the view with the mouse to look at it.
- Found there: every car stood 22 cm in the asphalt (`TrafficView.RoadTop`), in all builds before.
- Open: one plate number per type, no pitch on slopes and no bank in bends (the sim gives a flat pose), no driver, buses and trucks (P3).
