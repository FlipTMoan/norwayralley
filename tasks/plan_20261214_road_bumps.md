# Bumps in the middle of roads — plan and review, 2026-12-14

Owner (2026-12-14, verbatim): "remember that it is important that roads are plane across and continious in the speed/length
direction. Currently there are bumps in the middle of roads in the speed direction."

Owner (2026-12-14, via the coordinator, same round): "The tunnel at lat 58.88529 lon 9.22207 is laid too high and blocks the
crossing road." (section 6)

Skills: check-road-surface-norms (mandatory), test-driving-game, optimize-web-frame-time.

## 1. Method

- [x] A survey of the long section the car drives on and the one that is drawn: `Editor/PreviewProfile.cs`, `-previewProfile
      [-previewProfileRadius M]` (default 2500 m around the start). Every graded way is walked every 0.5 m along three lines (centre,
      the right lane's two wheel tracks at lane centre ∓ 0.78 m); per point the car's ground (`TileWorld.HeightAt`), the drawn road
      (raycast on probe colliders of the ribbon meshes, as `-previewTyres`), what answered the ground and the way's graded height.
      Metrics per line: d2 = h(s+w) − 2h(s) + h(s−w) over spans 1 / 5 / 20 m, the radius from the 20 m span against the N100 floor
      for the design speed, steps (a 0.5 m difference > 2 cm off its neighbours' mean), and every 5 m a nine-point cross section's
      deviation from its best line. Stations are classed mid-road / within 15 m of a shared node / within 15 m of the way's end, and
      by road group. Places listed three ways (car's ground anywhere; car's ground mid-road on the own road only; drawn road
      mid-road), one per 30 m, with a cause (surface that answered, graded line + what is near, bank run-off, drawn ≠ car) and a dump
      of ±40 m of the profile with the nearest-road hit at every point. Self-contained (its own mound rule and N100 table) so it runs
      on the code from before the road body too.
- [x] Places (live data, 13:00 August, clear): Lillehammer (town and rural), Hedmarken farm roads, Måbødalen Rv7, Eidfjord, Fv258
      gravel, Oslo streets (Grünerløkka), Steinberg (Trondheim), E6 at Moelv.
- [x] Code states: OLD = ddf6f9d (before the road body / mound), HEAD = 73c222e, FIX = this round. One private clone, Assets swapped.

## 2. Findings (HEAD, before the fixes)

See section 5 for the tables. Causes of the bumps mid-road, by evidence:

1. **The car's ground held at a run's end past a width change** (the big ones: 15–80 cm in a wheel track mid-road, e.g.
   Messenlivegen 52 cm, Kvamsdalsvegen 80 cm). A way is drawn in runs, split where NVDB's width (or the surface) changes.
   `RoadGraph.Nearest` ranks segments by distance minus the flat half width; past the wider run's end the clamped end point kept
   that head start and beat the narrower run's own carriageway at the outer wheel track, so the car's ground stood at the end's
   height for ~3 m and then fell by the grade times that. The drawn road does not do this (drawn ≠ car by the same amount). Not
   new: widths per sample since 2026-11-25.
2. **Bank run-off corners in the wheel tracks** (the commonest on rural roads, 1.5–3 cm): the run-off rotated the cross section at a
   constant 0.25 %/m that started and stopped at a corner; a wheel 2.5 m off the centre line got a 0.6 % kink in its grade at each.
   Not new: banking since 2026-12-09.
3. **The drawn carriageway twisted between stations** (drawn only, 2–6 cm zig-zag): the ribbon has no centre row; one quad per 5 m
   sample spans the carriageway, and where the bank changes the two triangles cannot follow the twist (half × ΔBank / 2 off at
   the middle). Not new.
4. **The mound** (road body, 9a33579): steps where the mound changes between ways are smoothed by the network fit's curvature
   term (a 0.5 m step fades with R ≥ 8 000 m, RoadMoundTests); the survey finds a handful of "way joint, mound step" places per
   area (section 5), not a main cause.
5. Junction pieces, other roads and decks under the wheel tracks at way ends are listed separately (not mid-road): they are the
   line leaving its road at a junction or a parallel road, not a bump on the road.

## 3. Fixes

- [x] `RoadGraph.Seg.RunA / RunB` (a run's end where the way goes on in another run): more than `Seg.RunPast` (5 cm) past it no
      flat-band head start (`Nearest`), as for a way's end since 2026-12-10; on the joint itself both runs keep it (a first version
      without the margin let the segment 5 m before the joint win there: a 45 cm step caught by the test). Test
      `RoadBumpTests.WidthChangeOnAHill_WheelTracksFollowTheRoad_NoPlateauNoStep`.
- [x] `Banking.Compute`: the run-off's corners rounded by two exact moving means over 15 m (`RunOffRound`); the envelope runs off
      from 15 m further out so every flat sample stays exactly 0 and the rate per metre is never raised. Test
      `RoadBumpTests.BankRunOff_WheelTracksHaveNoKink`; `BankingTests` unchanged.
- [x] `RibbonMesh.Curves`: a segment whose bank changes, or whose cross lines turn on a grade (Vingarvegen, 12 % in a bend: ±7 cm),
      gets stations on its chord (cross lines turned gradually) until the quad's error is under 4 mm (`TwistTolerance`, at most 8
      pieces). Test `RoadBumpTests.BankRunOff_DrawnCarriagewayFollowsTheCarsGround`.
- [ ] Tried and taken out: heights read between the ribbon's cross lines instead of at the projection onto the nearest segment
      (`RoadGraph.AlongT`). It removed the 2 cm steps on a synthetic 12 % helix of R 40 m, but in Lillehammer (A/B switch, same run)
      the car's mid-road wheel-track points over 2 cm went 7 085 → 16 087 (more small kinks where the selected segment and the cross
      lines disagree). Open issue.
- [x] Underpasses (section 6).

## 4. Verification

- [x] EditMode suite (FIX): 1202 / 1202 green. The five new tests run on HEAD with the new test files: 5 / 5 fail (as they should).
- [x] Survey FIX vs HEAD vs OLD at all eight places (§5); tyres at all eight, road body (`-previewEmbank`) and continuity at Lillehammer
      and Hedmarken, HEAD vs FIX (§7).
- [ ] Browser: dev builds of HEAD and FIX made; a scripted drive on Fv258 (`scratchpad/bumps/drive.py`, learner mode) never got going in
      either build — the roads there did not stream in headless Chrome within 4 min ("start buffer not met", car held). No `jump:` numbers.

## 5. Tables

Runs: `scratchpad/bumps/runs/{old,head,fix}_PLACE/profile.txt` (+ `profile_bumps.csv`, `profile_spots.csv`, `tyres.txt`). "mid-road" =
more than 15 m from a node shared with another way and from the way's ends, on the own road; points on three lines every 0.5 m.

| place | run | car mid-road: |d2 5m|>2cm / >5cm / steps>2cm / max cm | drawn mid-road: >2cm / >5cm / max | graded mid: >2cm | car all: >2cm / >5cm | R20<N100 car mid crest/sag | places (car mid / drawn mid / car all) | cross-section >2cm car/drawn |
|---|---|---|---|---|---|---|---|---|
| lill | old | 9352 / 1899 / 2125 / 788.9 (of 876525) | 94705 / 4891 / 817.0 | 1685 | 92637 / 48275 | 11511 / 3138 | 340 / 813 / 1465 | 2413 / 1626 |
| lill | head | 9450 / 1933 / 2119 / 788.8 (of 876058) | 94775 / 4908 / 817.0 | 1713 | 92818 / 48236 | 11641 / 3257 | 342 / 815 / 1465 | 2401 / 1610 |
| lill | fix | 7085 / 1001 / 1502 / 742.0 (of 877363) | 19999 / 2219 / 687.5 | 1722 | 89000 / 46844 | 10927 / 3081 | 432 / 545 / 1592 | 2391 / 1552 |
| hedm | old | 2437 / 422 / 424 / 48.0 (of 413220) | 33365 / 1179 / 45.4 | 338 | 12470 / 4680 | 17293 / 5396 | 435 / 1165 / 633 | 2212 / 2376 |
| hedm | head | 2436 / 438 / 427 / 48.6 (of 413041) | 33353 / 1204 / 43.5 | 335 | 12494 / 4741 | 17486 / 5269 | 437 / 1169 / 644 | 2217 / 2381 |
| hedm | fix | 1182 / 93 / 91 / 13.4 (of 413041) | 2411 / 205 / 43.3 | 335 | 10959 / 4334 | 15340 / 3727 | 124 / 268 / 364 | 2203 / 2364 |
| maabo | old | 1425 / 541 / 624 / 81.6 (of 100417) | 19093 / 1846 / 29.2 | 144 | 4090 / 1871 | 1691 / 213 | 168 / 370 / 215 | 402 / 387 |
| maabo | head | 1420 / 538 / 622 / 79.7 (of 100390) | 19058 / 1845 / 29.3 | 139 | 4049 / 1825 | 1693 / 210 | 168 / 369 / 215 | 402 / 385 |
| maabo | fix | 943 / 288 / 506 / 40.8 (of 100390) | 6220 / 1465 / 25.3 | 139 | 3474 / 1540 | 1472 / 117 | 107 / 176 / 154 | 398 / 356 |
| eidf | old | 1858 / 653 / 584 / 45.6 (of 143131) | 18604 / 1394 / 33.8 | 273 | 8642 / 3757 | 2811 / 601 | 230 / 482 / 323 | 1382 / 1268 |
| eidf | head | 1886 / 652 / 583 / 45.6 (of 143116) | 18608 / 1387 / 33.8 | 281 | 8645 / 3741 | 2874 / 633 | 232 / 482 / 327 | 1340 / 1258 |
| eidf | fix | 1081 / 292 / 373 / 40.8 (of 143116) | 4242 / 1030 / 28.6 | 281 | 7635 / 3322 | 2173 / 439 | 104 / 168 / 213 | 1333 / 1255 |
| fv258 | old | 2693 / 1696 / 1046 / 95.7 (of 36774) | 7360 / 1306 / 71.5 | 49 | 3063 / 1950 | 5460 / 2002 | 125 / 135 / 128 | 1217 / 276 |
| fv258 | head | 2699 / 1692 / 1050 / 95.7 (of 36774) | 7341 / 1305 / 71.5 | 49 | 3078 / 1951 | 5565 / 2015 | 126 / 135 / 129 | 1217 / 276 |
| fv258 | fix | 1269 / 633 / 548 / 48.6 (of 36774) | 3242 / 989 / 54.7 | 49 | 1647 / 891 | 4151 / 1192 | 91 / 112 / 93 | 1217 / 275 |
| oslo | old | 11122 / 3215 / 2281 / 1540.0 (of 1253228) | 103032 / 10088 / 1421.7 | 1698 | 172468 / 76609 | 12183 / 6150 | 155 / 262 / 1925 | 5566 / 3718 |
| oslo | head | 11165 / 3252 / 2291 / 1543.6 (of 1253319) | 103116 / 10140 / 1431.9 | 1699 | 172597 / 76571 | 12398 / 6142 | 155 / 265 / 1924 | 5592 / 3717 |
| oslo | fix | 6518 / 1622 / 1354 / 1440.3 (of 1253694) | 12894 / 1705 / 1430.0 | 1737 | 165651 / 73997 | 9309 / 5723 | 148 / 187 / 2127 | 5541 / 3590 |
| stein | old | 6608 / 1476 / 1414 / 611.4 (of 746103) | 64608 / 3686 / 133.1 | 1484 | 68554 / 32105 | 8456 / 1346 | 416 / 1298 / 1413 | 1913 / 1195 |
| stein | head | 6686 / 1512 / 1414 / 611.4 (of 747022) | 64722 / 3704 / 157.4 | 1494 | 68789 / 32188 | 8510 / 1386 | 417 / 1303 / 1411 | 1913 / 1212 |
| stein | fix | 4788 / 859 / 1002 / 484.0 (of 747022) | 13374 / 2017 / 157.3 | 1501 | 66380 / 31433 | 7851 / 1227 | 521 / 753 / 1551 | 1869 / 1137 |
| e6 | old | 4089 / 831 / 894 / 616.7 (of 469396) | 54206 / 2743 / 596.1 | 474 | 34957 / 15946 | 9059 / 2402 | 388 / 1400 / 871 | 2054 / 1684 |
| e6 | head | 4088 / 812 / 891 / 616.7 (of 468420) | 53999 / 2721 / 626.7 | 490 | 35118 / 15924 | 9304 / 2391 | 384 / 1396 / 868 | 2056 / 1685 |
| e6 | fix | 2732 / 311 / 618 / 655.6 (of 468565) | 8485 / 727 / 50.2 | 552 | 33256 / 15098 | 8779 / 2101 | 350 / 559 / 841 | 2029 / 1611 |

Mid-road bump places (car's ground, |d2 5 m| > 2 cm, one per 30 m) matched by position (10 m): OLD → HEAD (what the mound added)

| place | old places | head places | in head only (new) | in old only (gone) |
|---|---|---|---|---|
| lill | 1243 | 1243 | 9 | 10 |
| hedm | 365 | 359 | 2 | 9 |
| maabo | 170 | 170 | 1 | 1 |
| eidf | 213 | 213 | 0 | 1 |
| fv258 | 172 | 172 | 0 | 0 |
| oslo | 1387 | 1386 | 11 | 11 |
| stein | 885 | 892 | 11 | 7 |
| e6 | 630 | 623 | 10 | 15 |

HEAD → FIX

| place | head places | fix places | in fix only (new) | in head only (gone) |
|---|---|---|---|---|
| lill | 1243 | 871 | 23 | 398 |
| hedm | 359 | 114 | 2 | 244 |
| maabo | 170 | 125 | 0 | 47 |
| eidf | 213 | 126 | 1 | 91 |
| fv258 | 172 | 122 | 0 | 38 |
| oslo | 1386 | 766 | 21 | 656 |
| stein | 892 | 566 | 9 | 334 |
| e6 | 623 | 357 | 22 | 287 |


## 6. The underpass at Nygård (E18, Gjerstad) — owner: "the tunnel ... is laid too high and blocks the crossing road"

- Data: the map bundle has service way 387747347 (17 m) as `tunnel=yes layer=-1` (the 2026-12-08 OSM extract shows it untagged); it crosses
  both E18 carriageways (442136231, 533444224) without a shared node; its ends join service roads down from Gamle Sørlandske (north) and
  to the south. The "Nygård 2" bridge ways the coordinator found are 600 m east and not involved.
- Cause: `Tunnels.NetworkProfiles` set each portal to the ground there; the DTM bridges an underpass, so both portals were on the E18
  embankment / the high ground north of it and the tube floor lay 100.1–100.5 m, 1.5 m under the E18 (101.6 m) with a 5.8 m crown:
  the tube box stood through the road (`scratchpad/bumps/runs/nyg_head/live_18_svcN.png`).
- Fix: roads crossing over a tube without sharing its end nodes (`Bridges.UnderPasses` on the tube's line, the grid now built when the region
  has a tube too) cap the tube's floor at their ground − crown − `Tunnels.UnderpassRoof` (0.6 m) over their width, spread at 8 %, portals
  included; the approaches meet the lowered portals in the network fit. After: floor 94.2–94.5 m, 7.3 m under the E18
  (`runs/nyg_fix/crossings.txt`, `live_18_svcN.png`: a proper underpass in a cut). Test `TunnelTests.Underpass_UnderAnEmbankmentRoad_…`
  (fixture: embankment with rising ground north of it; fails on HEAD by 3 m of crown).
- Side effect (continuity survey, Lillehammer): "portal" places 1 → 4 (sum 5.4 → 25.3 m): short service underpasses whose portals now
  sit up to 6.9 m under the ground at the portal (the approach comes down in a cut). Correct for an underpass, but it is a steeper
  approach; not looked at in shots. Limit: a crossing road held only by another region's answer is not seen (README).
- Note: another agent's job (`scratchpad/tunnels`, `-previewTunnels`) surveyed the same spot during this round.

## 7. Review

- The mound is not the cause (OLD vs HEAD ±2 %, new places 0–11 per area against as many gone). The bumps mid-road were older: the
  run-end head start (the big ones, 15–95 cm), linear run-off corners (most of the 1.5–3 cm ones on rural roads), and the ribbon's
  twisted / turned quads (drawn only).
- After the fixes (§5): car's ground mid-road |d2 5 m| > 5 cm −43 … −79 %, > 2 cm −25 … −53 %, steps −29 … −79 %, max 95.7 → 48.6 cm on
  Fv258; drawn mid-road > 2 cm −56 … −93 %; places (car mid-road, > 2 cm) gone 38–656 per area, new 0–23.
- Tyres (top rule, all points): > 2 cm 12–40 % fewer at every place; > 5 cm −2 … −39 % except Lillehammer +1.4 %, Måbødalen +4 %, Eidfjord
  +2.5 % (not looked into). Road body (`-previewEmbank`, fine): slope roughness p50 unchanged (Lillehammer 5.87 / 5.87, Hedmarken 4.24 / 4.22);
  terrain above the asphalt > 5 cm Lillehammer 587 → 614, Hedmarken 408 → 376. Continuity: Lillehammer steps 71 → 59, steep 800 → 801,
  portal 1 → 4 (§6); Hedmarken steps 1 → 0, else equal.
- Ribbon size: Lillehammer survey area 2 709 179 vertices on OLD and on FIX — identical, so the `RibbonMesh.Curves` twist stations did
  not fire in the live tiles (they do in the EditMode fixture, which fails on HEAD with 3.3 cm and passes); the drawn road's improvement
  comes from the rounded run-off and the run-end fix. Not explained yet — open.
- Open: (1) heights at the projection jump across the inside of a bend sample on a grade (§3, tried and taken out); (2) junction pieces and
  other roads under a wheel track at way ends (listed apart, not mid-road); (3) the graded line's own vertical-curve radius under the
  N100 floor is unchanged (the fit is a wavelength, not a radius; plan_20261212_embankment); (4) browser drive check not done.
