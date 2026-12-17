# Plan 2026-12-16 — Unity: the big ferries to Denmark and Germany

Owner: "Draw also the main ferries to Denmark and Germany. Make them follow the route table."

## Which lines run today (checked 2026-12-16)

| Line | Operator | Runs? | Timetable source |
|---|---|---|---|
| Oslo–Kiel | Color Line | yes, daily, 2 ships | operator's published pattern (not open data): Oslo 14:00 → Kiel 10:00, Kiel 14:00 → Oslo 10:00 |
| Oslo–Copenhagen | DFDS | yes, daily, 2 ships | DFDS terminal page (Oslo 16:30 → Copenhagen 10:00, schedule shown for Jan 2026); northbound arrival 09:45 assumed |
| Larvik–Hirtshals | Color Line (SuperSpeed 1 and 2) | yes, 4 a day each way | **unverified pattern**: Larvik 08:00, 12:45, 17:35, 22:15 (openferry.com, undated), Hirtshals 12:50 and 22:30 (directferries, Apr 2025), 08:00 and 17:30 inferred from the two-ship rotation; 3 h 45 |
| Bergen–Stavanger (Risavika)–Hirtshals–Kristiansand | Fjord Line | yes, daily, 2 ships | **Entur** national timetable (NeTEx, Journey Planner v3, NLOD): FJL:ServiceJourney:BGO-KRS-1400 (354 days) and KRS-BGO-1430 (261 days) |
| Kristiansand–Hirtshals | Fjord Line | yes, inside the Bergen ship's rotation (14:30 → 18:15, 19:15 → 23:00); extra summer sailings (FJL KRS-HIR 0630/0900/1300/1730/1945, May–Sep) not modelled | Entur |
| Kristiansand–Hirtshals | Color Line | **not found**: no Color Line sailing from Kristiansand in any source today (both SuperSpeeds now on Larvik). Left out | — |
| Oslo–Frederikshavn | Stena Line | **not confirmed** running (no timetable found; the route was cut in 2020). Left out until checked | — |
| Langesund–Hirtshals | Fjord Line | **not running** (no sailings in Entur, Fjord Line's lines in Entur are only Bergen/Stavanger/Kristiansand/Hirtshals). Left out | — |

Entur has **only Fjord Line** of these operators (8 lines, transportSubmode `internationalCarFerry`). Color Line,
DFDS and Stena are not in Entur's data and publish no open timetable.

### Data decisions (owner to confirm)
- No bulk download and nothing new in the bundle. The timetable is a **small reviewed pattern written in code**
  (`Runtime/Core/SeaFerries.cs`, the `MakeShips` table), with its sources named there and here.
- **Flagged:** the Color Line Larvik–Hirtshals times and the DFDS northbound arrival are a published pattern read from
  third-party pages, not an official timetable. Check them against colorline.com / dfds.com before trusting them.
- Option (needs approval): fetch Fjord Line's sailings live from Entur Journey Planner (`ET-Client-Name`, CORS open,
  NLOD, ~5 KB a query, one query per line per day) instead of the written pattern. Not done: the pattern already
  matches Entur's main daily journeys and stays the same for every client of a room.
- Sea paths: from Kartverket DTM 10 in the bundle (sea = height 0, already credited): a least-cost path over 50 m
  sea cells, cost rising within ~120 m of land, simplified with a clearance check (scratch tool, not in the repo;
  the clearance per vertex is kept in the data and narrows the starboard lane offset). Minimum clearance: Oslofjord
  ~200 m (Drøbak sound), Kristiansand ~160 m, Bergen–Risavika ~100 m near Risavika. Danish/German waters (no DTM):
  hand-drawn points in open water (Kattegat, Great Belt, Øresund, Kiel fjord), never near the player.
- Quays: Entur/NSR stop places (Hjortneskaia NSR:StopPlace:57960, Vippetangen 59222, Kiel 57961, Hirtshals 57958 and
  63632, Kristiansand, Risavika, Bergen Jektevik from Fjord Line's passing times); Larvik and Copenhagen from maps.

## Steps

### Step 1 — routes, paths, ships on schedule  [done 2026-12-16]
- [x] `Core/SeaFerries`: quays, sea paths, 8 ships as calling cycles (period 1–2 days from Mon 2026-12-14, Oslo wall
  clock), position from the clock alone: docked bow-to-quay between arrival and departure, slow 2.5 km harbour reach,
  even speed between, starboard lane offset (300 m in open water, else ≤ 40 % of the room to land, none at the quay).
- [x] Tests `SeaFerriesTests`: at the quay at every call (winter and summer time), sailing half way with a plausible
  speed, Color Line leaves Oslo at 14:00, ships ≥ 100 m apart (hull to hull) over 4 days, same clock same place.

### Step 2 — models and lights  [done 2026-12-16]
- [x] `Presentation/SeaFerryView` + `Resources/Ships/Ship.shader`, `ShipGlow.shader`: one original low-poly cruise
  ferry template (hull with dark boot band and bow-visor seam, 3 stepped superstructure blocks, bridge wings, window
  bands lit at night, lifeboats, raked funnel, mast, two-leaf stern car-deck door), scaled to 170–224 m; wake and bow
  waves by speed; masthead/stern white, port red, starboard green and deck lights by night. No liveries, logos or names.
- [x] Drawn only within 30 km (nearest 6), two draws per ship, static meshes (no per-frame vertex work).
- [x] `&ferries=0` hides them; debug window line.

### Step 3 — later (not started)
- [ ] Summer extra sailings (Fjord Line Kristiansand–Hirtshals) with date ranges.
- [ ] Owner check of the flagged pattern; Stena Oslo–Frederikshavn if it runs.
- [ ] Moored quay geometry (terminal buildings, linkspans) at the terminals; ferry horn on departure (build-driving-audio).
- [ ] LOD: a 12-box far version beyond ~8 km if frame time asks for it (now ~1.1 k vertices a ship).

## 2026-12-17 — owner: fetch live, bundle current times as fallback
- [x] Fjord Line live from Entur Journey Planner v3 (`Geo/Ferries/EnturFerries.cs`): one GraphQL POST per scene day (~1.5 kB,
  header `ET-Client-Name: grandtournorway`, CORS open), cached in the GeoCache (kind `ferries`, key `entur-fjl#<date>`), applied
  by `SeaFerries.SetFjordLine`; any failure or unexpected shape keeps the bundled table. The log says which source is in use.
- [x] Bundled table, each line's source and check date (also in `SeaFerries.cs`):
  - Fjord Line: Entur, checked 2026-12-16 (journeys BGO-KRS-1400, KRS-BGO-1430). Verified.
  - Color Line Oslo–Kiel: colorline.com/kiel-oslo, checked 2026-12-16: daily 14:00 → 10:00 both ways. Verified.
  - DFDS Oslo–Copenhagen: 16:30 departure from dfds.com's Oslo terminal page (Jan 2026 week); arrivals 10:00 / 09:45 **not verified**
    (DFDS's timetable pages load data dynamically; the route is not on their English timetable page).
  - Color Line Larvik–Hirtshals: crossing 3 h 45 verified on colorline.com/denmark-norway; departure times **not verified**
    (operator timetable is dynamic).
  - Color Line Kristiansand–Hirtshals: colorline.com still lists the route (3 h 15) on 2026-12-16, but no times could be read:
    **still left out**; add when times are confirmed.
