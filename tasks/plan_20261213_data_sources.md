# Plan: new data sources: animals, snow, land cover, house types, churches (2026-12-13)

_Written 2026-12-13/14 (research only: no code changed, no dataset downloaded). Probes: single-point or metadata requests
of a few KB, generic User-Agent `GrandTourNorway/1.0 (+https://github.com/fliptmoan/norwayralley)`, no e-mail, no account._

## 0. Owner decisions (2026-12-13)

> "Hjorteviltregisteret for the moose, deer etc activity near roads, use seNorge for snow depth, AR5 and NiN instead of
> the OSM for fields, bogs etc. use Matrikkelen for house types, and make churches with spires, farmhouses, garage etc
> should be realistic - also Riksantikvaren for stave churches etc seem like good extensions. The live data such as
> weather and snow should be fetched live, if servers down estimate is ok. The other data should be cached locally."

Rule from this: **weather (MET, already live) and snow (seNorge) are fetched live** with today's model as the fallback;
**everything else is baked into the data bundle** (`bake/`, `~/rally-bake/data`, GitHub release `data-bundle`) and
cached in the browser like the existing cells (GeoCache / IndexedDB, per-folder stamps in `manifest.json`).

Skills to follow when building: texture-norwegian-landscapes, build-norwegian-farm-life (land cover);
build-norwegian-driving-towns, site-norwegian-structures, plan-game-assets, build-asset-review-sheets (houses,
churches); build-roadside-actor-system (animals); build-norwegian-weather (snow); test-driving-game, keep-game-changelog,
ship-grand-tour (publishing, only on the owner's word).

## 1. Verdicts at a glance

| # | Source | Verdict | Why |
|---|---|---|---|
| 1 | **Hjorteviltregisteret** (fallvilt) | **Partly**: data open to view, **licence not stated** | Points with species, cause, date and hour are publicly served (probed); no licence or reuse terms anywhere. Ask Landbruksdirektoratet before putting them in the bundle. SSB table 03501 (per municipality, CC BY 4.0) is open now as a coarse fallback. |
| 2 | **seNorge snow depth** | **Usable, live** | MET's THREDDS serves NVE's seNorge 1 km grids with `Access-Control-Allow-Origin: *`; 1958 to a few days ahead. NVE's GridTimeSeries API answers but sends **no CORS header** (not usable from the browser). Licence to confirm (MET/NVE default CC BY 4.0 / NLOD). |
| 3a | **NIBIO FKB-AR5** | **Not open** | Geonorge: "Norge digitalt begrenset", Norge digitalt-lisens, "Nedlasting av data begrenset til Norge Digitalt avtaleparter". The AR5 WMS answers with CORS `*`, but its capabilities say "Copyright Geovekst". It cannot go into a public bundle without NIBIO/Geovekst permission. |
| 3b | **NIBIO AR50** | **Usable (coarser)** | Open, NLOD; nationwide, 1:20 000 to 1:100 000, including mountains (satellite-mapped above the tree line). |
| 3c | **NiN nature types on land** (Miljødirektoratet) | **Partly** | Open, NLOD 2.0, but these are mapped **localities** (prioritised nature types), not wall-to-wall cover. They refine bog / hay meadow / coastal heath where mapped. |
| 4 | **Matrikkelen – Bygningspunkt** (Kartverket) | **Usable** | Open, **CC BY 4.0**: one point per building with `bygningstype` and status (no year, no footprint). |
| 4b | **Kirkebygg – forenklet** (Barne- og familiedepartementet / Kirkebyggdatabasen) | **Usable** | Open, "No conditions apply": 2 289 churches and chapels with name, main material, protection status and capacity. |
| 5 | **Riksantikvaren** (Freda bygninger, SEFRAK) | **Partly: written permission needed** | Tagged NLOD 2.0, but the same records say Askeladden data is protected under Åndsverkloven § 43, and "videreformidlet på ikke-kommersiell basis … må alltid skriftlig tillatelse fra Riksantikvaren innhentes først". The 32 stave churches are already in our OSM extract (ODbL, named, `heritage`), so no permission is needed for them. |
| 6 | Realistic shapes | **Code work, no data blocker** | Today a church is a white gabled box; plan H5 (tower + spire) was never built. |

**CORS results (probed 2026-12-13 ~22:50 UTC, `Origin: https://fliptmoan.github.io`):**

| Endpoint | Result |
|---|---|
| `https://thredds.met.no/thredds/dodsC/senorge/seNorge_snow/sd/sd_2026.nc.ascii?…` (OPeNDAP) | 200, **`Access-Control-Allow-Origin: *`**, 958 B for one point × 22 days, 0.2 s |
| `https://thredds.met.no/thredds/wms/senorge/seNorge_snow/sd/sd_latest.nc` (WMS) | 200, **`Access-Control-Allow-Origin: *`** |
| `https://gts.nve.no/api/GridTimeSeries/{E}/{N}/{from}/{to}/sd.json` | 200 JSON, **no ACAO header**; `OPTIONS` → 404. Browser: blocked. (Same as plan_20261209 §4.5.) |
| `https://wms.nibio.no/cgi-bin/ar5` / `ar5forvaltning2` | 200, ACAO `*`, but the licence blocks AR5 (3a). `ar5forvaltning2` "AR5flater" is a yellow hatch with no classes (useless). |
| `https://hjorteviltregisteret.no/FallviltInnsyn/GetKartData/filter?…` | 200 JSON, no ACAO, CSP `connect-src 'self'`. Baked only. |

**Bundle growth (estimates; measure on a random sample of cells first, per lesson 2026-12-08):** Matrikkel + church tags
+2–4 MB; fallvilt points +0.5–1.5 MB; AR50 class raster 10–25 MB (vector would be 30–60 MB); NiN localities 5–15 MB;
Riksantikvaren tags < 0.5 MB. **Total ≈ +20–45 MB** on today's bundle (~455 MB of map data; 709 MB on disk with terrain).
seNorge adds **0 MB** (live).

## 2. Sources in detail

### 2.1 Hjorteviltregisteret: animals killed or hit near roads (fallvilt)

**Provider.** Hjorteviltregisteret is owned by **Landbruksdirektoratet** and run by **Naturdata** ("Naturdata driv
Hjorteviltregisteret på oppdrag frå Landbruksdirektoratet"; "Dataa i registeret er tilgjengelege for alle",
hjorteviltregisteret.no/om). It feeds SSB's statistics.

**Licence.** **None stated** on the site, in the FAQ or in Geonorge (no "fallvilt" dataset in the Geonorge catalogue,
none on data.norge.no). "Available to everyone" is not a reuse licence. **We may not redistribute the points in the
bundle until Landbruksdirektoratet confirms a licence (ideally NLOD 2.0).** Open question Q1 (§5).
Open fallback: **SSB table 03501** "Registrert avgang av hjortevilt utenom ordinær jakt (K)", per municipality,
1987/88–2025/26, SSB licence **CC BY 4.0** (statistics, not positions). The density proxy, table 03432 "Felte elg, etter
alder og kjønn (K)", is open on the same terms.

**Access (probed).** The public map at `/FallviltInnsyn/Kart` calls
`GET https://hjorteviltregisteret.no/FallviltInnsyn/GetKartData/filter?fromDate=YYYY-MM-DD&toDate=YYYY-MM-DD&arter=…&arsaker=…&kjonn=1,2,3&alderskategorier=1,2,3,4&utfall=1,…,7`
and gets back GeoJSON-like JSON. One day of moose hit by vehicles (2026-12-01) gave 7 records, ~2 KB:
`{"id":1353923,"artid":1,"art":"Elg","kjonn":…,"alder":…,"arsak":"Påkjørt av motorkjøretøy","utfall":"Observert – antatt uskadd","dato":"2026-12-01T17:30:00+01:00","kommune":"Hamar","funnsted":"Rv 25 Vang Auto mot Løten","geometry":"POINT (11.260793 60.8277)"}`.
- Code lists (`/FallviltInnsyn/GetArter`, `GetArsaker`, `GetUtfall`): species 1 elg, 2 hjort, 3 villrein, 4 rådyr,
  7 villsvin, 9 havørn, 11 kongeørn, 12 oter, 13 grevling, 14 rødrev, 16 hjortedyr ikke artsbestemt; cause 1 hit by a
  motor vehicle, 2 hit by a train, 3–7 other; outcome 1–7, where 5 means "observed, assumed unhurt" (a near miss we
  also want: it is still a crossing).
- Positions are points in WGS84 at the reporter's accuracy (often to the metre). The time of day is included, which is
  valuable for dusk/dawn peaks.
- Coverage: all of Norway; reporting through the register since 2007/08; updated continuously.
- Size: not measured (no bulk export). Estimate: 10–15 k cervid records a year (SSB: roughly 2 k moose, 2 k red deer,
  5–7 k roe deer, 1–2 k reindeer mostly on railways) → ten years ≈ 130 k records ≈ **40–80 MB of JSON** in ~120 monthly
  requests. The answer limit per request is unknown; ask month by month.
- Personal data: `funnsted` (free text, sometimes an address), `strekkode` and `kommune` are **dropped at download time**.
  We keep only species, cause, outcome, local date/hour and the position.

**Bake (after Q1 is answered yes).** New `bake/download_fallvilt.py` (polite: 1 request every 3 s, generic UA,
resumable per month; one failing month is logged and skipped, never stopping the batch, per lesson 2026-12-08) →
`~/rally-bake/raw/fallvilt/YYYY-MM.json.gz`. New `bake/bake_fallvilt.py` keeps cervids (1, 2, 3, 4, 16) with
cause 1 (road; cause 2 rail is kept apart for reindeer on the Nordland line) within 200 m of a drivable OSM road (`roads`
group), and writes a GTND group **`fallvilt`**, layer `fv`: points in EPSG:25833, q 5 m, props `sp` (species), `y`
(year), `m` (month), `h` (hour), `o` (outcome). Existing `GtndCell` decodes it with no format change.
**Size ≈ 0.5–1.5 MB.** Until then, an SSB-only step: `bake_global.py` adds a per-municipality rate table
(`global/hjortevilt.json`, ~30 KB: road casualties per species per year / km of road, from 03501 + NVDB/OSM road length).

**Game.** Today moose come only on NVDB 291 wildlife-danger stretches (`Actors/SpawnRules.Plan`, `inZone(s)` → bool,
1.2 k stretches nationwide). New pure class `Actors/WildlifeRates`: from the `fv` points within 300 m of the route, a
per-species rate per km (1.5 km kernel), × a month factor (national histogram per species: moose peak Dec–Feb) × an hour
factor (dusk and dawn), floored by the NVDB 291 stretches (they stay as signed hotspots). `SpawnRules.Plan` takes
`Func<float, float> rate` in place of the bool (the bool path becomes `s => inZone(s) ? 1 : 0`, so seeds and old tests keep
their meaning). Species: moose and reindeer exist (`ActorKind`). **Red deer (hjort, Vestlandet) and roe deer (rådyr) are
new kinds** and need the owner's yes and their own plan (build-roadside-actor-system: honest placeholder first). Until
then their rate only adds moose where moose live (Hedmark, Trøndelag) and does nothing elsewhere.

**Proof.** EditMode: `WildlifeRatesTests` (fixture cell with points along a straight road → expected rate profile; month
and hour factors; NVDB floor); `SpawnRules` determinism (same seed, same plan). Survey: planned animals per 100 km on 10
fixed routes before and after (Trysil, Rv 3 Østerdalen, E6 Dovre, E39 Sogn, E16 Valdres, Saltfjellet rail-side road …),
next to the fallvilt counts on the same stretches. One browser shot at a fallvilt hotspot at dusk in January.

**Risks.** Licence (Q1). Reporting bias (more reports near towns and on main roads). Harvesting load on a small
service: monthly requests only, at night, once.

### 2.2 seNorge snow depth: live

**Provider and dataset.** seNorge is NVE's service with MET Norway and Statens vegvesen. The snow model is NVE's "SeNorge
SnowModel v 2.0.1 forced by seNorge_2018_v22.09" (dataset attribute `institution "NVE"`, `references "http://www.xgeo.no/"`),
published by **MET Norway on THREDDS**: `senorge/seNorge_snow/{sd,swe,fsw,sdfsw,qsw,qtt,lwc,ski}/` with one NetCDF a year
(`sd_1958.nc` … `sd_2026.nc`, plus `sd_latest.nc`; `sd_2026.nc` 233 MB, rewritten nightly, last 2026-12-13T22:15Z).
Grid: **EPSG:25833 (UTM 33, WGS84), 1 km, 1195 × 1550 cells**, x −74 500 … 1 119 500, y 6 450 500 … 7 999 500 (cell
centres, ascending), `snow_depth` float32 in **cm**, daily, `time` in seconds since 1900-01-01 (index = day of year − 1).
Coverage: the mainland, 1958-01-01 to **today + ~3 days** (MET-forecast-driven). **Trap:** the year file has 356 slots
on 2026-12-13, and days after the forecast end are **0.0, not NaN** (Dec 17–22 read 0.0 at Oslo while GTS forecast
3–14 cm). The game must not read past today + 2.

**Licence.** Not stated in the file. MET's default for its data is **NLOD 2.0 and CC BY 4.0** ("Credit should be given
to The Norwegian Meteorological Institute, shortened MET Norway"; met.no/en/free-meteorological-data/Licensing-and-crediting);
NVE's API data is NLOD. Credit both: "Snow depth: seNorge (NVE and MET Norway)". Q2: the owner (or we, by reading
further docs) confirms the terms before release. Nothing is redistributed (live fetch, browser cache only).

**Live access.** OPeNDAP subset, plain GET, no headers of ours (a browser cannot set User-Agent; a custom header would
trigger a CORS preflight):
`https://thredds.met.no/thredds/dodsC/senorge/seNorge_snow/sd/sd_<YYYY>.nc.ascii?snow_depth[<doy-1>][<j0>:1:<j1>][<i0>:1:<i1>]`
with `i = (E + 74500) / 1000`, `j = (N − 6450500) / 1000`. **One 64 × 64 km window for one day: 27.5 KB ASCII, 17.7 KB
binary (`.dods`), 0.09–0.15 s** (measured). No rate limits are published for thredds.met.no. Etiquette: ≤ 1 request per
window per day per player, cached. NVE GridTimeSeries (no CORS) is out. A nightly GitHub Action copying a national grid to
Pages (plan_20261209 §4.5) is the fallback **only if** THREDDS CORS ever goes away (needs the owner's yes).

**C# side.**
- `Geo/Weather/SenorgeSnow.cs` (beside `MetForecast.cs`, same pattern): `Url(date, windowCentre)`, `Parse(text)` →
  `SnowGrid` (64 × 64 cm values, origin); `CachedSource` kind `"snow"`; key = file year + day + window (past days never
  change, so they are kept like bundle files; today/tomorrow are kept 6 h); `CircuitBreaker` 60 s; `TimeoutMs` 15 000.
- Date rule: Oslo date ≤ today + 2 and ≥ 1958-01-01, otherwise the model; a 404 on `sd_<YYYY>.nc` in the first days of
  January falls back to the model.
- **Use without touching the shaders:** the terrain, verge and tree shaders already take the snow window as one float4
  (`Core/SnowCover.ShaderParams`, cover linear in height). New pure `Core/SnowFit.Fit(grid, heights)` fits that window's
  (x, y, z) to the grid: cover per seNorge cell = smoothstep(1 cm → 15 cm of depth) against the cell's height (from the
  bundle terrain, `BundleDem`, at the cell centre). `GameController.Snow.SetSnowSeason` takes the fitted window as its
  target when a grid is there, else `SnowCover.ShaderParams` (today's behaviour, unchanged). Easing stays.
  A later step, not in round 1: a 64 × 64 texture of real depth for per-pixel cover.
- The window moves when the car is more than 24 km from its centre (free drive): ~6–10 requests on a 300 km drive.
- Winter road (`WinterRoads`): round 1 leaves it on the model; round 1b caps it with the data (no snow on the road where
  seNorge says < 1 cm in the cells along the road).
- Friends rooms: every client fetches the same URL. A client whose fetch fails uses the model and may look different;
  acceptable (log it). Optional later: the host sends the fitted float4 in the room state.
- DEBUG window line: `snow: seNorge 2026-12-13 (E, N) mean 12 cm, fit x y z | model`; URL `&snow=model` forces the
  model for A/B.

**Proof.** EditMode: `SenorgeSnowTests` (URL index maths at the grid corners; ASCII parse of a recorded answer: **the
fixture needs the owner's yes**, 27 KB, see the downloads list; NaN cells = sea; the date rule); `SnowFitTests` (a
synthetic grid made from known params is fitted back within tolerance; all-zero grid → no snow; deep snow → full
cover). Browser: Lillehammer 2026-12-09 (the model said full snow, seNorge ~0 cm: plan_20261209's own example), Oslo
2026-12-16, Finse in May, a 1970 date; the network log shows one THREDDS request per window; offline (blocked host) →
the model, no error.

**Risks.** THREDDS has no SLA (the fallback covers it). The trailing-zero trap (date rule plus a test). 1 km cells smear
valley floors against slopes; the fit is by height, so it keeps the snow line.

### 2.3 Land cover: AR5, AR50 and NiN in place of OSM land use

**AR5 is not open.** FKB-AR5 (Geovekst, Geonorge 166382b4-82d6-4ea9-a68e-6fd0c87bf788): access "Norge digitalt
begrenset", licence "Norge digitalt-lisens", "Nedlasting av data begrenset til Norge Digitalt avtaleparter"; data.norge.no
"Restricted access". The WMS `wms.nibio.no/cgi-bin/ar5` is reachable (CORS `*`, layers Arealtype, Treslag, Grunnforhold
…) but says "Copyright Geovekst". Harvesting it into a public bundle is not allowed; a live display like SR16 would also
need permission. Q3: ask NIBIO whether a game may use AR5 (bundle or live WMS). Note: most of OSM's Norwegian land use was
imported from AR5/N50 years ago (legacy-js/src/landcover.js), so OSM fields are already close to AR5 in the lowlands.

**AR50 (usable).** "Arealressurskart – AR50", NIBIO, Geonorge 4bc2d1e0-f693-4bf2-820d-c11830d849a3, **NLOD**
(data.norge.no/nlod/no/1.0), "Åpne data". Nationwide, 1:20 000–1:100 000; below the tree line a generalised AR5, above it
interpreted from satellite images, so it covers the mountains that OSM leaves blank. Classes (to verify in the file):
arealtype (built, agriculture, forest, open firm ground "snaumark", bog "myr", glacier, water), tree species, forest site
class and ground conditions (thin soil / bedrock / boulders: our bare rock). Update: irregular (file 2025-03-31).
Download: `https://kart8.nibio.no/uttak_Download/ar50/0000_25833_ar50_gdb.zip`, **827 568 769 bytes**, EPSG:25833, FGDB
(per-municipality zips also exist). WFS `https://wfs.nibio.no/cgi-bin/ar50_2` (layer `ms:AR50`) for checks.

**NiN nature types (partly).** "Naturtyper på land (NiN)", Miljødirektoratet, Geonorge eb48dd19-03da-41e1-afd9-7ebc3079265c,
**NLOD 2.0**, "Miljødirektoratet skal oppgis som kilde ved viderebruk". Localities mapped under the Miljødirektoratet
instruction (red-listed nature types and key ecosystem functions: bogs, hay meadows "slåttemark", coastal heath, calcareous
pine forest …). Not wall-to-wall. Download:
`https://pgisnedlasting.blob.core.windows.net/data/nedlasting/naturtyper_nin/FILEGDB/25833/naturtyper_nin_0000_norge_25833_FILEGDB.zip`,
**137 100 559 bytes** (2026-12-08). Also open, CC BY 4.0 but too coarse for ground: "Naturtyper i Norge – Landskap"
(Artsdatabanken). Not planned.

**Bake.** `bake/bake_ar50.py`: FGDB → per-cell **class raster** (32 m, 256 × 256 a cell, 1 byte: our `LandcoverSplat`
classes + a rock flag from ground conditions + species), deflate → group **`ar50`**, files `ar50/<i>_<j>.gtlc` (a new
tiny format: magic, version, 256² bytes deflated; format in the script's docstring, Unity reader beside `GtdmCell`).
**Estimate 10–25 MB** (2–5 KB a cell; measure on 50 random cells first). `bake/bake_nin.py`: NiN polygons simplified 2 m →
GTND layer `nin` in a group `nin` (props: the main nature type code and name) → **5–15 MB**.

**Game.** `World/LandcoverSplat` rasterises today SR16 (live WMS, forest) + OSM polygons (`Features.Areas`, priorities in
`OsmCover`). New order (owner: "instead of OSM"): **AR50 is the base everywhere**; OSM wins only where it is finer and
AR50 cannot be (water, built-up land, roads, farmyard, and fields smaller than AR50's minimum area inside AR50 agriculture
or built-up); NVE glaciers stay; NiN localities override (bog types tint the bog layer, slåttemark adds the flower verge,
coastal heath → heath). SR16 keeps the trees. The tile asks the AR50 cell like `BundleDem` asks a terrain cell (cached);
no AR50 cell → today's OSM path.
**Proof.** `LandcoverSplatTests`: AR50 bog under an OSM meadow stays meadow only where OSM is finer; AR50 snaumark +
bedrock → Rock; NiN slåttemark → field + flower weight. Survey: per-class area of 20 random tiles, OSM-only vs AR50 base
(expect: much less "Open" above the tree line, more bog in Finnmark and on Hardangervidda). Shots: Hardangervidda Rv 7,
Finnmarksvidda E6, Jæren (fields, where OSM must still win), Valdres.
**Risks.** AR50 is coarse (50–100 m edges): lowland field edges would get worse if it replaced OSM there, hence the
rule above. 828 MB download. Without AR5 the owner's "AR5 instead of OSM" holds only above the tree line and for bogs.

### 2.4 Matrikkelen: building types

**Dataset.** "Matrikkelen – Bygningspunkt", Kartverket, Geonorge 24d7e9d1-87f6-45a0-b38e-3447f8d7f9a1, **CC BY 4.0**,
"Åpne data", updated continuously. Contents: a representative point, **bygningstype** (3-digit code), building number,
current status, ids (no footprint, no year, no storeys). Download (nationwide, EPSG:25833):
`https://nedlasting.geonorge.no/geonorge/Basisdata/MatrikkelenBygning/FGDB/Basisdata_0000_Norge_25833_MatrikkelenBygning_FGDB.zip`,
**589 958 414 bytes** (GML 604 271 786). The WFS (`wfs.geonorge.no/skwms1/wfs.matrikkelen-bygningspunkt`) timed out (504)
on a 3-feature probe, so use the file.
Attribution (Kartverket's usual for CC BY): "© Kartverket" / "Inneholder data fra Kartverket (Matrikkelen), CC BY 4.0".

**Kirkebygg – forenklet** (Barne- og familiedepartementet; from KA's Kirkebyggdatabasen via Ordna eiendom), Geonorge
eea87664-d936-478e-897a-c38ca7c478a0, "No conditions apply", every 14 days, 2 289 buildings. Schema
(KirkebyggForenklet.xsd): `bygningsnavn`, `bygningskode`, `bygningsgruppe`, `vernestatus`, `godkjentKapasitet`,
`hovedmateriale`, `posisjon`, kommune/fylke, owner. Download:
`https://nedlasting.geonorge.no/geonorge/Befolkning/KirkebyggEnkel/GPKG/Befolkning_0000_Norge_25833_KirkebyggEnkel_GPKG.zip`,
**314 117 bytes**.

**Bake.** `bake_osm.py --matrikkel <gpkg> --kirkebygg <gpkg>` (like `--glaciers`): when writing layer `osmb`, every
footprint gets
- `rally:bt` = the bygningstype of the point(s) inside it (several: church > dwelling > farm > garage; none: the nearest
  point within 3 m), statuses "demolished/lapsed" dropped;
- for churches, `rally:church` = `material;capacity;protected` from Kirkebygg (point in or within 15 m).
Same layer, new tags, so older game builds ignore them (no manifest change). **+2–4 MB** (≈ 100 code values through the
layer dictionary). The bake log prints the share of footprints with a code and a confusion table of OSM `building=*` against
bygningstype (the survey).

**Game.** `Buildings.FamilyFor` / `HouseStyles.KindFor` read `rally:bt` first and fall back to OSM tags and the area rules.
Mapping (codes to verify against the SOSI code list "Bygningstype" on download): 111–112 detached; **113 våningshus →
Farmhouse**; 121–124 two-family; 131–136 terraced; 141–146 apartments; **161–163 fritidsbolig, 171 seterhus/sel/rorbu,
172 koie → Cabin**; **181–182 garasje/uthus → new `HouseKind.Garage`** (or Shed with a garage flag); **183 naust/båthus
→ boathouse**; **241 hus for dyr/landbruk, 249 → Barn**; 243 veksthus → greenhouse (glass look later); 3xx/5xx →
Commercial; 61x school → SmallApartments shape, civic colours; **671 kirke → Church**; 672 bedehus, 673 gravkapell → small
church without a spire. `HouseStyles.Generator` → 3 (cached style records are rebuilt).
**Proof.** `HouseStylesTests`: every code maps to one kind (table test); a fixture cell with `rally:bt` changes the kind;
cache generator bump. Survey: kind shares per region before/after (Stjørdal, Fana, Røros, Lofoten); confusion table
reviewed by the owner on a build-asset-review-sheets page.
**Risks.** Large garages/barns mapped as one OSM polygon over several matrikkel points; a farmhouse point inside an OSM
"house" with a barn under one roof; Matrikkel points without an OSM footprint (not drawn in round 1).

### 2.5 Riksantikvaren: protected buildings, stave churches

**Datasets.** "Kulturminner – Freda bygninger" (a4bfd879-…, weekly; protected buildings and churches including
"listeførte" churches; **1 511 614 bytes** FGDB:
`https://nedlasting.geonorge.no/geonorge/Kulturminner/Fredabygninger/FGDB/Kulturminner_0000_Norge_25833_Fredabygninger_FGDB.zip`;
also OGC API Features `https://api.ra.no/KulturminnerFredaBygninger`), "Kulturminner – SEFRAK-bygninger" (93f06149-…,
pre-1900 buildings, would mark old farmhouses and storehouses (stabbur); **29 170 757 bytes**:
`…/Kulturminner/Sefrakbygninger/FGDB/Kulturminner_0000_Norge_25833_Sefrakbygninger_FGDB.zip`), "Kulturmiljøer" (3.7 MB,
not needed).
**Licence.** The records say NLOD 2.0 **and** "Informasjon og data fra Askeladden er enerettslig beskyttet etter
Åndsverkloven § 43 første ledd. Det er ikke tillatt å videreselge … Hvis data fra Askeladden blir inkludert i kommersielle
produkter, eller videreformidlet på ikke-kommersiell basis må advarslene ovenfor inkluderes. I slike tilfeller må alltid
skriftlig tillatelse fra Riksantikvaren innhentes først." → **Do not bundle until Riksantikvaren gives written permission
(Q4).** (OSM reports having such permission for its imports.)
**Without permission (round 1):** stave churches from **our OSM extract** (32 footprints named "… stavkirke", building=church,
many with `heritage`, `building:material=wood`); medieval stone churches from Kirkebygg (`hovedmateriale` stone,
`vernestatus`) + OSM `heritage` (981 of 6 808 church/chapel/religious footprints) + 1 451 with a Kirkebyggdatabasen
reference. That covers the landmark need.
**With permission (later):** tag `osmb` footprints with `rally:ra` (protected: yes; SEFRAK function code: stabbur, loft,
våningshus, løe …) → **< 0.5 MB**.

### 2.6 Realistic shapes driven by the types

Today (Buildings.cs, HouseStyles.cs, House.shader; plans 20261209_houses_trees and 20261212_houses): real footprints
extruded; gable along the longest edge; roof shapes Gable/Hipped/Skillion/Flat/Gambrel; overhang, trim, windows, chimney,
weathering; kinds Detached … Barn, Cabin, Shed, Commercial, Church. A church is a white wooden gabled box (no tower).
Phase 3 of plan_20261209 (tun, låvebru, naust, church tower, H4–H6) is open.
**The minimum new shapes** (pure layout functions first, with fixtures, then meshes; site-norwegian-structures for the
plinth/carve/collider; review sheet for each):

| Shape | Trigger | Geometry (minimum) | Budget |
|---|---|---|---|
| **Long church with west tower + spire** | Church, footprint L/W ≥ 1.6 | nave from the footprint; square tower (W/3, to eaves + 6 m) at the west end, or at the footprint's small square protrusion if it has one; octagonal or square spire 8–15 m; lower chancel where the footprint narrows at the east | +400 tris |
| **Cross church** | Church, cross-shaped footprint (12 corners, two crossing gables) | two crossing gable roofs; tower over the crossing with spire | +500 |
| **Octagonal church** | Church, 8 near-equal corners | pyramidal roof + small central lantern spire | +200 |
| **Stave church** | OSM name contains "stavkirke" (32) | one procedural mesh scaled to the footprint: 2–3 stacked roofs, roof ridge turret, dark tarred wood, shingle roof, (dragon heads later) | ~3 k, 32 in Norway |
| **Stone church** | Kirkebygg material stone/brick, or `building:material=stone` | same layouts with grey stone wall material, smaller windows | 0 (material) |
| **Chapel / bedehus** | 672/673 or small church | gable box, small ridge turret | +60 |
| **Farmhouse** | 113 | 2 storeys, steep gable; Trøndelag: long narrow trønderlån (L/W ≥ 2.5); white/ochre | 0 (rules) |
| **Barn** | 241/249 | red, high gable or gambrel; **låvebru** earth ramp on the uphill long side (carve pad + collider) | +150 |
| **Garage** | 181/182 | 1 storey, low gable or flat; a garage door on the gable facing the nearest road (shader door variant) | 0 |
| **Cabin** | 161–172 | small, dark brown/red log or panel, turf or dark roof | 0 (rules) |
| **Naust** | 183 | narrow gable end facing the water (H6) | 0 (rules) |

**Proof.** EditMode: layout tests (tower at the west end; tower in the protrusion; cross detection; octagon; watertight
meshes with paired edges; the collider equals the drawn walls); `-previewHouses` close-ups; a review sheet (each shape
beside a reference photo, credited); browser shots at Røros (church), Heddal / Borgund / Lom (stave), Stjørdal (farms),
Fana (garages, naust), at noon and dusk. Frame time: a town tile before/after.

## 3. Phases (value and risk order)

- [ ] **P0: permissions and approvals (no code).** Owner approves the downloads in §6 one by one. Owner sends (we draft
  the text; never the owner's address from us): Q1 Landbruksdirektoratet/Naturdata (fallvilt reuse licence), Q4
  Riksantikvaren (written permission for the Freda/SEFRAK tags in a free game bundle), optionally Q3 NIBIO (AR5 for a
  game). Q2: confirm the seNorge licence and credit line.
- [ ] **P1: seNorge live snow (M).** No download, no licence blocker, the biggest visible change in winter.
  `SenorgeSnow`, `SnowFit`, `SetSnowSeason` target; tests; browser A/B (`&snow=model`).
- [ ] **P2: Matrikkel + Kirkebygg kinds (S–M).** Downloads 3 and 4; `bake_osm.py --matrikkel --kirkebygg`; KindFor
  mapping; survey and confusion table; re-bake `osm` only.
- [ ] **P3: realistic shapes (M–L).** Churches (long/cross/octagonal + tower/spire, stone), stave churches from OSM,
  farmhouse/barn låvebru/garage/cabin rules; review sheet; shots.
- [ ] **P4: animals near roads (M).** First the SSB 03501 rate table (open now); the fallvilt points after Q1 → downloads
  6/7; `WildlifeRates`; `SpawnRules` rate function; survey. Red/roe deer kinds: separate plan after the owner's yes.
- [ ] **P5: AR50 + NiN land cover (M–L).** Download 1 (+2); sample 50 cells → size; `bake_ar50.py` / `bake_nin.py`;
  `LandcoverSplat` order; survey and shots. Lowest gain per MB in the lowlands; high in the mountains.
- [ ] **P6: Riksantikvaren tags (S),** after Q4: downloads 5 (+8); `rally:ra`; stabbur/old-house looks.

Each phase: EditMode suite green, a browser check, CHANGES.md, README (Credits), unity/README.md (data section),
bake/README.md (download table with bytes and sha256, as for wildlife/NVE), ARCHITECTURE.md, Help credits text; publish
only on the owner's word (ship-grand-tour).

## 4. Credits / attribution updates

README "Credits", `manifest.json` `attribution`, `publish_data.sh` release notes, the start-screen credits line and the Help
screen's data credits (unity/README.md: "the start screen carries the credits"):
- **Snow depth:** "Snow depth: seNorge (NVE and MET Norway), thredds.met.no, CC BY 4.0" (exact wording after Q2).
- **Building types:** "Building types: © Kartverket, Matrikkelen – Bygningspunkt, CC BY 4.0."
- **Churches:** "Churches: Kirkebygg – forenklet (Barne- og familiedepartementet / Kirkebyggdatabasen), open data."
- **Land cover:** "Arealressurskart AR50 © NIBIO, NLOD." and "Naturtyper på land (NiN): Miljødirektoratet, NLOD 2.0."
- **Animals:** "Wildlife casualties: Hjorteviltregisteret (Landbruksdirektoratet)" with the licence they name (Q1);
  "Statistics Norway (SSB), table 03501, CC BY 4.0."
- **Cultural heritage (after Q4):** "Kulturminnedata: Riksantikvaren (Askeladden), NLOD 2.0, used by permission" plus the
  warning text the records require.
- Unchanged and still true: OSM (ODbL) for footprints, stave-church outlines and land use where it wins.

## 5. Open questions

- **Q1** Landbruksdirektoratet: may the fallvilt points (position, species, date, hour, outcome; no place text) be
  redistributed in a free game's data bundle, and under which licence?
- **Q2** seNorge on thredds.met.no: licence and credit line (CC BY 4.0 / NLOD; "NVE and MET Norway")?
- **Q3** (optional) NIBIO: may a game show AR5 live or in a bundle? Without it, AR5 is out and AR50 is the plan.
- **Q4** Riksantikvaren: written permission for derived tags (protected yes/no, SEFRAK function) in the bundle?
- **Q5** Owner: AR50 as the base outside built-up land (the recommended rule), or AR50 only where OSM has nothing?
- **Q6** Owner: red deer and roe deer as new animal kinds (they are most of the fallvilt in the west and south)?

## 6. Downloads for owner approval

Nothing below has been downloaded. Sizes are from HTTP HEAD (2026-12-13) unless marked as an estimate.

| # | File | Source URL | Size | Phase |
|---|---|---|---|---|
| 1 | `0000_25833_ar50_gdb.zip` (AR50, all Norway, UTM 33) | `https://kart8.nibio.no/uttak_Download/ar50/0000_25833_ar50_gdb.zip` | 827 568 769 B (828 MB) | P5 |
| 2 | `naturtyper_nin_0000_norge_25833_FILEGDB.zip` | `https://pgisnedlasting.blob.core.windows.net/data/nedlasting/naturtyper_nin/FILEGDB/25833/naturtyper_nin_0000_norge_25833_FILEGDB.zip` | 137 100 559 B (137 MB) | P5 |
| 3 | `Basisdata_0000_Norge_25833_MatrikkelenBygning_FGDB.zip` | `https://nedlasting.geonorge.no/geonorge/Basisdata/MatrikkelenBygning/FGDB/Basisdata_0000_Norge_25833_MatrikkelenBygning_FGDB.zip` | 589 958 414 B (590 MB) | P2 |
| 4 | `Befolkning_0000_Norge_25833_KirkebyggEnkel_GPKG.zip` | `https://nedlasting.geonorge.no/geonorge/Befolkning/KirkebyggEnkel/GPKG/Befolkning_0000_Norge_25833_KirkebyggEnkel_GPKG.zip` | 314 117 B | P2 |
| 5 | `Kulturminner_0000_Norge_25833_Fredabygninger_FGDB.zip` (after Q4) | `https://nedlasting.geonorge.no/geonorge/Kulturminner/Fredabygninger/FGDB/Kulturminner_0000_Norge_25833_Fredabygninger_FGDB.zip` | 1 511 614 B | P6 |
| 6 | SSB table 03501 (and 03432) as JSON-stat, per municipality | `https://data.ssb.no/api/pxwebapi/v2/tables/03501/data?…` | < 1 MB (estimate) | P4 |
| 7 | Fallvilt records 2016–2026, ~120 monthly requests (after Q1) | `https://hjorteviltregisteret.no/FallviltInnsyn/GetKartData/filter?fromDate=…&toDate=…&arter=1,2,3,4,16&arsaker=1,2&…` | 40–80 MB JSON (estimate) | P4 |
| 8 | `Kulturminner_0000_Norge_25833_Sefrakbygninger_FGDB.zip` (optional, after Q4) | `https://nedlasting.geonorge.no/geonorge/Kulturminner/Sefrakbygninger/FGDB/Kulturminner_0000_Norge_25833_Sefrakbygninger_FGDB.zip` | 29 170 757 B (29 MB) | P6 |
| 9 | Test fixture: one seNorge window (64 × 64 km, one day, ASCII) | `https://thredds.met.no/thredds/dodsC/senorge/seNorge_snow/sd/sd_2026.nc.ascii?snow_depth[346][300:1:363][300:1:363]` | 27 543 B | P1 |

Not recommended (listed for completeness): Kartverket N50 Kartdata FGDB (CC BY 4.0, open land cover incl. bog and fields,
`…/Basisdata/N50Kartdata/FGDB/Basisdata_0000_Norge_25833_N50Kartdata_FGDB.zip`, 4 078 485 642 B): 5× AR50's size for
similar content (OSM land use largely came from it). FKB-AR5: restricted, not downloadable.
