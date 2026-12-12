# Flagpoles and flag days — plan 2026-12-12

Owner (2026-12-12): "Some houses should have flagpoles (10%). And a Norwegian flag should be flown on Norwegian flag-days."

## Facts (checked 2026-12-12, regjeringen.no "Norges flagg" (UD), id449230, and the hearing id3179055)
- Official flag days (forskrift om bruk av statsflagget § 4): 1 Jan, 21 Jan (Princess Ingrid Alexandra), 6 Feb (Samefolkets dag),
  21 Feb (King Harald V), 1 May, 8 May (Frigjøringsdagen), 17 May (Grunnlovsdagen), 7 Jun (Unionsoppløsningen), 4 Jul (Queen Sonja),
  20 Jul (Crown Prince Haakon), 29 Jul (Olsok), **19 Aug** (Crown Princess Mette-Marit — the brief said 21 Aug, the regulation says 19),
  25 Dec, 1. påskedag, 1. pinsedag, the day of a Storting election.
- Hearing of 19 Oct 2026 (deadline 1 Dec 2026, after "tronskiftet høsten 2026") proposes dropping King Harald V's birthday (21 Feb)
  and renaming 8 May "Frigjørings- og veterandagen". Not in force yet: 21 Feb kept, one constant to drop when decided.
- Storting election day: by law a Monday in September, set by the government each time (not derivable). Known dates
  2013-09-09, 2017-09-11, 2021-09-13, 2025-09-08 in a table; future elections (2029) left out until set.
- Flag hours: from 08:00 (March–October) / 09:00 (November–February); down at sunset, at the latest 21:00. Nordland, Troms and
  Finnmark November–February: 10:00–15:00 (covers the polar night).
- Flag 22:16; red, white-edged blue cross; lengthwise 6:1:2:1:12, across 6:1:2:1:6.

## Design
- [x] `Core/FlagDays.cs` (pure): `IsFlagDay(date)`, `EasterSunday(year)` (anonymous Gregorian), `FlagHours(date, lat, lon)` (up,
      down local, or none), `FlagUp(local, lat, lon)` (cached per day/place), `Override` from `&flag=1|0`. Sunset = first time after
      the up time the sun's centre drops below −0.833° (SunPosition), scanned in 5-min steps and bisected; no sunset (midnight sun)
      → 21:00; sun below the horizon the whole window → no flag (cannot happen south of the Nordland rule's 65°N line).
      Nordland/Troms/Finnmark approximated as latitude ≥ 64.95 (HouseStyles.RegionAt's NordNorge line).
- [x] `World/Flagpoles.cs`: `WantsPole(id, kind)` 10 % of Detached / Farmhouse / Cabin by a salted hash of the OSM id; `Place(...)`
      in the yard 3–10 m from the house (farms up to 14), clear of other buildings by the flag's length, of the road shoulder (driveways
      are service roads) by 2 m, of the garden spruces, not on steep ground or in water or the tile's 15 m edge band; height 6–8 m
      (farms 8–12 m), flag 0.3 × height long. Mesh per tile (pole, knob, flag grid), child of the houses object; MeshCollider of thin
      prisms on layer Props. `Sync(up)` sets `_FlagUp`.
- [x] `Resources/Flagpole/Flagpole.shader`: pole + knob on the drawn ground (TerrainGround.hlsl, as GardenSpruce); the flag drawn
      procedurally from UV (exact proportions, AA by fwidth), waving in the gust field (Foliage.hlsl RallyGust, `_RallyWind`); hidden
      (collapsed) when `_FlagUp` = 0. Shadow + depth passes.
- [x] Hooks (small): Buildings.cs (BuildingSet fields, want list, place/build, create object, destroy), TileWorld.cs log line,
      GameController.cs (Sync line, &flag= override).
- [x] Tests: FlagDaysTests (Easter 2019–2038, list, election table, hours Oslo/Lillehammer/Tromsø, sunset cap, override), FlagpolesTests
      (share 10 %, stable, kinds, placement clearances, town tile mesh).
- [x] Browser: Lillehammer 17 May 12:00 (flags), an ordinary day (bare), 17 May 22:45 (none); frame time + heap A/B (`&flag=0`
      vs `&flag=1`, and a build without poles is not needed: poles are static geometry — compare against HEAD-like baseline build).
- [x] Docs: CHANGES.md, unity/README-world.md, ARCHITECTURE.md, Help text.

## Review (2026-12-12)
- Built as designed. Lillehammer: 572 poles on 32 tiles (582 houses wanted one, 98 % placed; 3.5 % of all 16 463 houses, since
  only detached houses, farmhouses and cabins qualify); Oslo 2 671 on 35 tiles (max 231 a tile).
- EditMode (clone, run 2): 1074 tests, 1072 passed; the 2 failures are other agents' work in progress (TyreContactTests,
  TreeCrownTests broadleaf impostor). New: FlagDaysTests 5, FlagpolesTests 4, all pass. Run 1 also failed
  HouseMeshTests.CollidersSitOnAChildWithoutTheDrawnMesh (it counted the poles' collider): test filters the pole collider now.
- Browser (dev build, WebGPU; WebGL 2 checked once): flags on 17 May 12:00, bare on 18 May 12:00, bare on 17 May 22:45.
  The first build's calm flag hung folded along the pole and read as no flag: minimum lift raised to 0.45 (~40° droop in a calm).
- Frame time / heap A/B (`&poles=0` vs `&flag=1`, ABBA, 15 s rAF windows): not resolvable on the shared GTX 1060 with 8–9 Unity
  jobs running (see README-world "Flagpoles and flag days"). Not on the QUALITY ladder: one draw per house tile.
- Open: Storting election dates after 2025 must be added when set (2029); 21 Feb to drop if the hearing's proposal is adopted;
  the north rule uses latitude 64.95° as the Nordland border (a few Trøndelag hamlets north of it get 10–15 in winter); the
  flag colour does not get snow or wet looks; poles have no reveal (houses have none either).
