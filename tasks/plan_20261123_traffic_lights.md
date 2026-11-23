# Traffic lights from NVDB — plan (2026-11-23)

User: "Is there any info on traffic lights in the Norwegian database? If so: render them at correct places, and penalize
driving on red etc."

## Data (surveyed 2026-11-23, Drammen 3301 + Oslo 0301, NVDB API Les v4)
- 89 Signalanlegg (plant): Bruksområde (Vegkryss, Gangfelt, Tunnel, Kjørefeltsignal, Gult blinksignal, Jernbane,
  Utrykningsstasjon, Skyttelsignalanlegg …), geometry LINESTRING/POINT, children 90 (relasjoner.barn).
- 90 Signalpunkt (pole): POINT, Oppsettingsutstyr (Egen stolpe, Helportal, Halvportal, Lysmast, Skiltpunkt, Vegg, tak …),
  parent 89, children 91.
- 91 Signalhode (head): Type (1080 main 3-light, 1082.x arrows, 1086 pedestrian, 1094 red stop-flash, 1098 amber flash,
  1090 lane signal …), Antall lamper; geometry = the pole's point; Retning almost never set (2/800 Drammen).
- Gaps: Oslo municipal (K) plants: ~330 of ~390 have no points/heads registered (only the plant geometry). Oslo has 2790
  of 4112 points without a plant (mostly lane signals on E-road gantries/tunnels). No signal timing anywhere → simulate.

## Decisions
- Separate overlay lane "NVDB traffic signals" (OverlayData.Signals): 89 + 90 + 91 per tile bbox (+ margin), GeoCache,
  NVDB breaker, "waiting for" entry. Plant owned by the tile its centre is in.
- No OSM fallback (the road query is ways-only and its cache key would change → all cached roads refetched; not cheap).
  Instead: a plant without registered points gets synthesized poles: one per road arm found around its centre, on the
  right of the approaching traffic.
- Facing (no Retning): vehicle heads face the traffic approaching the plant centre on the nearest road (junction) or, near
  the centre / crossings, the traffic that keeps right past the pole. Pedestrian heads face across the road.
- Cycle: per plant deterministic offset (id hash); two conflicting groups by approach axis; 50 s cycle: red+amber 1.5 s,
  green 18 s, amber 3 s, red; groups half a cycle apart (2.5 s all-red). Pedestrian heads green with the parallel group.
- Dark plants (Tunnel, Jernbane, Utrykningsstasjon, or only red-flash heads): dark; red flash only when switched on
  (TrafficSignals.FlashAll / per plant, test hook) — tunnels flash only for incidents in reality. Amber-flash heads flash.
- Lane signals (1090), bus/bike/2-light heads: lane signals skipped; others drawn with dark lamps, no rule.
- Violation: crossing a main head's stop line (across the road at the pole, along its approach) at ≥ 1 m/s while it
  shows red or red+amber, more than 0.5 s after amber turned red; one penalty per plant per 8 s. +10 s
  (GameFlow.RedLightPenaltySeconds), HUD "RAN A RED LIGHT +10s" (HUD is English only) + short red flash; count shown
  at the finish.

## Steps
- [x] Data classes + NvdbSource.FetchSignals/Parse (89/90/91), fixtures from Drammen
- [x] OverlayFetch lane + Outstanding + GameController wiring (fetch, place, tile drop, dispose)
- [x] SignalPlacement (pure): plants → poles/heads/stop lines, grouping, synthesized poles, snap beside the road
- [x] SignalCycle (pure): states per plant/group/time; dark/flash
- [x] SignalMesh + SignalLayer: per-tile static mesh + lamp mesh (colours updated on change), colliders
- [x] RedLightRule (pure) + GameFlow penalty + HUD message/flash + finish count
- [x] FakeSources.Signals (offline scene)
- [x] EditMode tests: parse fixtures, grouping, cycle determinism/conflicts, violation incl. grace/creep
- [x] PlayMode test: through red +10 s, through green nothing
- [x] Shots Drammen / Oslo junction + tunnel red flash; bench before/after
- [x] Docs: CHANGES, ARCHITECTURE, unity/README.md, Help text, unity/README-world.md, lessons
- [x] WebDev build

## Review

- **Built.** New lane "NVDB traffic signals" (89/90/91, tile + 60 m, GeoCache, NVDB breaker, waiting entry);
  `Geo/Signs/NvdbSignals.cs` (parse + resolve), `World/Signals/` (SignalPlacement, SignalCycle, SignalMesh, SignalLayer,
  RedLightWatch), `GameFlow.OnRedLight` (+10 s, count), GameController wiring (fetch, place, drop, dispose, per-frame
  check, finish status), HUD red flash + message, Help text, `FakeSources.Signals`, `PreviewShots -previewSignalFlash`.
- **Placement numbers** (live, after the shoulder fallback): Drammen centre tile 40 plants / 194 poles, 10 points dropped
  "on a road" (was 30 before the shoulder fallback); Oslo Bjørvika tile 129 plants / 723 poles (194 made up for plants
  without points), 97 on a road, 191 lane-signal points skipped.
- **Bench** (Drammen, `-previewBench`, live, warm cache; A/B with the signals source switched off by a temporary line):
  60 s drive avg 15.24 / 15.26 ms off vs 15.22 / 15.41 ms on (≤ +1 %); +12 draws, +2 SetPass, +70 k triangles; pose
  numbers noisy both ways (other agents' runs between).
- **Tests.** EditMode `TrafficSignalTests` (12) + OverlayFetch signals lane; PlayMode `TrafficSignalPlayTests` (3).
- **Shots** (scratchpad/traffic-lights/shots*, Drammen Engene, a Drammen tunnel plant with the red flash, Oslo Dronning
  Eufemias gate). First Oslo run had no roads (Overpass paused): retaken.
- **Mistakes:** pkill -f killed my own shell (lessons); a waiter needing 15–25 s of quiet starved behind another agent's
  back-to-back runs; the flash lamp rule lit a 3-light head's green; PlayMode drive too short (6 s → 10 s); gantry arms up to
  20 m for poles far from their road (capped at 8 m).
- **Open:** OSM traffic_signals not used; facing is inferred (no Retning) — heads on one pole all face one way; arrow
  heads follow their group (no protected turn phase); verge plants do not keep clear of signal poles; cycle is fixed,
  not traffic-actuated; red+amber counts as stop; ~10–15 % of town poles still dropped where drawn roads overlap.
