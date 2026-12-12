# Plan 2026-12-11 — reindeer (and Rudolph), bears and wolves

Owner (verbatim): "Add a probability for seeing reindeers in the reindeer areas in norway. During december a few (5%) of
these should have a red shining nose(Rudulf). Similarly bears and wolfs should be possible to see in the corresponding
areas. Bears are not seen in winter."

## Findings before building
- Actor kinds were Moose and Muskox only. "Moose, deer and reindeer cross three times as often" in CHANGES refers to the
  NVDB 291 wildlife stretches (any species: Elg, Hjort, Rein, Rådyr) that plan *moose*; no deer or reindeer kind existed.
- Local data: no reindeer/bear/wolf area files in `~/rally-bake/raw` or the bundle. NVDB 291 has only 8 stretches with
  species "Rein" (83 km, nationwide): far too few to be "the reindeer areas". So the areas are hand-made simplified
  polygons in code (`Actors/WildlifeAreas.cs`), from public knowledge (sources below). No download made.
- Plans must be deterministic (friends rooms): inputs are the route, the seed, the sector and the game time at planning.

## Design
- `ActorKind` += Reindeer, Bear, Wolf; `ActorSpec` rows (mass 100 / 200 / 40 kg; penalty 15 / 25 / 10 s).
- `WildlifeAreas` (pure): lat/lon polygons — reindeer herding (semi-domestic), Finnmark core, wild reindeer areas,
  bear regions, the wolf zone; `WildlifeRules` (pure): rates per 100 km, season (reindeer by month, bear den season by
  latitude), time of day (sun elevation), road factor (posted limit), Rudolph.
- `SpawnRules.PlanWild`: one pass over the sector at 25 m, per kind an exponential "hazard" accumulator with its own
  seeded fork (adding a kind never shifts another), min gaps; herds of 3–15 reindeer, 1 bear, 1–2 wolves.
- Road type: each plan carries `Keep` (0..1); `ActorManager.Accept` drops it at spawn when `Keep` > the road factor of
  the posted limit there (NVDB 105 via the loaded signs; unknown limit = 1).
- Meshes (AnimalMesh tubes, fur shader, 12-bone AnimalRig): ReindeerMesh, BearMesh, WolfMesh + gait styles.
- Rudolph: `SpawnPlan.RedNose`, December and the animal's own draw < 5 % (`&rudolph` forces it); the view adds an
  emissive red sphere and an additive halo on the head bone (Rally/AnimalGlow), brighter in the dark, pulsing.
- Hits: unchanged path (ActorHit mass → CarSim speed loss, CarDamage, penalty, blood); herd scatter via ActorManager.
- Debug links `&reindeer`, `&bear`, `&wolf`, `&rudolph`.

## Tasks
- [x] ActorKind/Spec, CrossingActor ground-mover generalisation (no leaping for the new kinds), SpawnPlan fields
- [x] WildlifeAreas + WildlifeRules + PlanWild
- [x] Meshes, rigs, gaits; AnimalView mesh cache; Rudolph nose and halo; glow shader
- [x] GameController: plan in AddSectorPlans, Accept filter, debug links
- [x] EditMode tests: areas, seasons, Rudolph, rates/determinism, masses, gait feet
- [x] PreviewMoose: pictures of the new kinds
- [x] Dev build (WebDev) and browser shots: Karasjok herd, Rudolph at night, Trysil bear, Hedmark wolf at dusk
- [x] Docs: README-world, unity/README, Help, ARCHITECTURE, CHANGES

## Data to download (asked, not fetched)
Not downloaded (owner rule: ask first). What would replace the hand-drawn polygons, all via Geonorge (kartkatalog.geonorge.no)
or the agencies' map services, open licences (NLOD / CC BY 4.0); sizes are estimates for a national download:
- **Reindrift – reinbeiteområder and reinbeitedistrikter** (Landbruksdirektoratet; Geonorge "Reindrift - Reinbeitedistrikt",
  also "Årstidsbeite" for seasonal pastures — spring/summer/autumn/winter): GML/SOSI/FGDB, ~10–50 MB. Gives the true herding
  boundary, the districts, and seasonal pastures (better than the month factor).
- **Villreinområder** (Miljødirektoratet / Norsk villreinsenter; Geonorge "Villrein - leveområder" / Naturbase): shapefile or
  GML, ~5–20 MB. The 24 wild reindeer areas with their real edges (and the CWD zone history).
- **Rovviltregioner and ulvesonen** (Miljødirektoratet; Geonorge "Forvaltningsregioner for rovvilt", "Ulvesone"): ~1–5 MB.
- **Rovbase observations** (Miljødirektoratet, rovbase.no: bear and wolf DNA samples, dead animals, confirmed damage),
  CSV export per species/year, ~5–20 MB. A density grid from it would weight bears and wolves by where they really are seen.
The bake would turn them into small simplified polygons in the bundle (a few kB each), read by WildlifeAreas instead of the
code polygons.

## Official area data (2026-12-11, second part)
Owner (verbatim): "Yes download the official distribution data".

### Downloads (anonymous, generic User-Agent, no e-mail or account; `~/rally-bake/raw/wildlife/<name>/`, one folder each)
| Dataset | URL | Size | Licence | Used |
|---|---|---|---|---|
| Reindrift – Reinbeiteområde (Landbruksdirektoratet) | https://kart8.nibio.no/uttak_Download/reindrift/0000_25833_reindrift-reinbeiteomrade_shp.zip | 6.5 MB | NLOD 1.0 | yes: herding, Finnmark = areas Y, Z |
| Reindrift – Reinbeitedistrikt | …/reindrift/0000_25833_reindrift-reinbeitedistrikt_shp.zip | 7.3 MB | NLOD 1.0 | no (districts add nothing to the rates) |
| Reindrift – Årstidsbeite: vår-, sommer-, høst-, høstvinter-, vinterbeite | …/reindrift/0000_25833_reindrift-{varbeite,sommerbeite,hostbeite,hostvinterbeite,vinterbeite}_shp.zip | 6.1 / 5.6 / 4.2 / 3.7 / 10.2 MB | NLOD 1.0 | yes: herd season factor; their area south of the Sámi area joins the herding layer (tag T) |
| Villreinområder (Miljødirektoratet) | https://pgisnedlasting.blob.core.windows.net/data/nedlasting/villrein/GEOJSON/4326/villrein_0000_norge_4326_GEOJSON.zip | 5.1 MB | NLOD 2.0 (source "Miljødirektoratet") | yes: the 24 leveområder |
| Forvaltningsområder for rovdyr (Miljødirektoratet) | https://kart.miljodirektoratet.no/geoserver/forvaltningsomrader_rovdyr/ows?service=WFS&version=1.0.0&request=GetFeature&typeName=gaupe_forvaltningsomrade,bjorn_forvaltningsomrade,jerv_forvaltningsomrade,ulv_forvaltningsomrade&outputformat=SHAPE-ZIP&format_options=filename:rovdyr_forvaltningsomrader.zip | 3.8 MB | NLOD 1.0 | yes: bear areas (+30 km roaming fringe), the wolf zone |
| Rovbase observations | rovbase.no (web app only) | — | none named for redistribution | **skipped**: no export, no open licence found, mixed NO/SE records |
Downloaded 2026-12-11 18:34–18:36 UTC; sha256 prefixes in bake/README.md ("Wildlife area downloads"). No separate
rovviltregioner dataset exists on Geonorge (the region is an attribute of the bear areas).

### Tasks
- [x] Find, check licences, download, extract into fresh folders (`~/rally-bake/work/wildlife/<name>/`)
- [x] `bake/bake_wildlife.py` → `areas.gtwa` 299 kB (250 m, 1 km² minimum, mainland outline, 0.5° × 1° pieces); group
      `wildlife` in `bake_global.py` (manifest, stamps, attribution), `publish_data.sh` zips it
- [x] `Actors/WildlifeMap` (reader), `WildlifeAreas.Data` + fallback, `BearShare`, pastures (`PastureOf`, `HerdSeason`),
      `BundleSource.WildlifeAreas()`, `GameController.LoadWildlifeAreas` awaited in `CreateRoute`
- [x] Tests `WildlifeDataTests`; old `WildlifeTests` pinned to the hand-drawn areas (SetUp)
- [x] Scratch data root (symlinks + `wildlife/`), the lead bakes the real one: `python3 -I bake/bake_wildlife.py` then
      `python3 -I bake/bake_global.py`
- [x] Unity suite in the lock, dev build, browser check (Karasjok stage plans reindeer from the bundle areas)

### Review (official data)
- EditMode in the shared tree inside the lock (19:18 UTC): 1005/1005 passed, the 5 new `WildlifeDataTests` included (the
  baked-file test ran against the scratch bake via `RALLY_WILDLIFE`, not skipped); old `WildlifeTests` green on the fallback.
- Dev build (`BuildDevFromMenu` → Build/WebDev, copied out): Result Success, no `is missing or no valid script`;
  ProjectSettings and the URP global settings equal HEAD afterwards.
- Browser (headless Chrome, Pages layout, scratch data root as `data/`): `wildlife: areas from the bundle (292 kB: herding
  643, pastures 607/423, wild reindeer 146, bear 47, wolf 40 pieces)`; OSRM stage Karasjok→Lakselv
  (`?route=osrm:69.47100,25.50500;70.05000,24.97000;driving`): January `178 reindeer in 22 herds … bundle areas`, July
  `94 reindeer in 12 herds … bundle areas`.
- Open: the lead's combined bake into `~/rally-bake/data` (bake_wildlife.py, then bake_global.py) and publishing.
- [x] Docs: README-world, README Credits, Hud credits and Help, index.html footer, CHANGES, bake/README

### Findings
- The data, not the code, decides some places the hand-drawn polygons had in: Karasjok and Kautokeino villages are holes
  in the pastures (0.8 km), Røros town is 8.9 km outside the Sámi herding area, Kongsvinger town 0.1 km outside the wolf
  zone, and the wolf zone takes in Oslo municipality. Kautokeino–Alta crosses only 5 % winter pasture (the Alta valley is
  spring and autumn land); the raw data agrees (3 of 51 points).
- The first bake ran > 8 min (overlaying five raw pasture layers, 1.7 M corners); pre-simplifying each at 50 m first: 80 s.
- Mean planned rate along the straight line Karasjok–Lakselv: 21 herds per 100 km in January, 14 in July, 28 in September.

## Review (2026-12-11)
- EditMode: 20 new tests in `Tests/EditMode/Actors/WildlifeTests.cs`, all green in two full runs (962/965 and 984/989; the
  failures were other agents' in-progress CacheKeep, Culvert, RoadGraph and RoadType tests). Existing actor and animal-hit
  tests are green.
- Planned rates against the stated ones (seeded, 40-300 sectors of 100 km): reindeer 29.9 per 100 km in Finnmark in winter
  and 15.2 in summer, bears 1.89 in Trysil at dusk in July, wolves 1.30 in the zone at dusk, Rudolph 5.2 % in December.
  A real OSRM stage Karasjok-Lakselv (74 km of E6) planned 27 herds (230 reindeer) in March and no bears.
- Previews (PreviewMoose): looked at; a second pass reshaped the bear (round skull, stop, short snout, round rump), the
  wolf (skull and stop, deeper chest, grey legs) and the reindeer (deeper body, shorter head), and softened the Rudolph halo
  (a red disc at first, now a faint glow round a bright core).
- Browser (dev build in the Pages layout, OSRM stages, `&bench`): a herd standing on the E6 at Karasjok, then hit and
  scattered (each 100 kg reindeer took ~4-5 km/h and +15 s); red-nosed reindeer on the road at night in December under the
  northern lights; a bear in Trysil in July (70 -> 60 km/h, +25 s); two wolves at dusk near Elverum (-2 km/h each, +10 s).
- Found: `?drive=` free drive plans no animals at all (stage-only, as for moose), and the debug animals at fixed s are
  easiest to see from an OSRM stage. Debug groups of the new kinds now stand at 120 m from the start.
- Not done: no real area data (see "Data to download"); animals in free drive; a planned-time light factor that follows
  the clock along a long stage (it is the light at the sector start).

## Change 2026-12-11 (owner: "Animals should stray where they are distributed independent of roads")
- [x] Road factor removed: `WildlifeRules.RoadFactor` / `ShowsOn` and `SpawnPlan.Keep` gone; `ActorManager.Accept` only refuses
  tunnels. Towns and motorways inside an area see reindeer, bears and wolves as often as forest roads. Test
  `TheRoadKindDoesNotThinThem` replaces `TownsAndMotorwaysSeeFewer`. Moose stay on the NVDB wildlife stretches (that is
  their distribution data), muskox in the Dovrefjell range.
