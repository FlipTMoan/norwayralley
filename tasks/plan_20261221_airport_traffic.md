# Plan 2026-12-21 — take-offs and landings at the big airports (estimated timetable)

Owner 2026-12-21: "Consider planes taking off and landing at the major airports, try to use actual landing/takeoff times."
Builds on tasks/plan_20261214_planes.md (generated en-route flights, Core/AirTraffic + Presentation/AirTrafficView).
Skills: test-driving-game, optimize-web-frame-time; credit rule (.claude/skills/README.md).

## Decision (owner, 2026-12-21): estimated times, no flight-data service
"Just estimate the flight times and use that, do not bother avinor." A first version read Avinor's public flight-data
feed behind `&planes=live`. It worked, but Avinor asks for no direct calls from players' browsers. That version was removed
the same day: no fetch, cache, parser, tests or credits remain. Every airport uses the generated timetable.
`&planes=live` keeps its earlier meaning: it is accepted and flies the generated planes.

## Airports and runways (Core/AirportTraffic, a checked table)
OSL (01L/19R, 01R/19L), BGO 17/35, TRD 09/27, SVG 18/36, BOO 07/25, TOS 18/36, KRS 03/21, AES 06/24.
- Runway ends come from OSM `aeroway=runway` (Overpass, openstreetmap.fr mirror, 2026-12-21: way end points incl. the end
  pieces; SVG 10/28 left out).
- Field elevation (AIP, ft → m) is only a fallback: the view samples the drawn ground under the runway.
- Direction: land and take off into the wind (the MET forecast's surface wind at the start point, the sky's weather) when it
  blows > 2.5 m/s along the runway; else a fixed per-airport preference (an assumption, not a statistic).
- OSL: land on the right runway (01R / 19R), take off from the left (01L / 19L) (segregated mode, from the published noise
  rules and charts). At night (22–05:30) it prefers landing 19R / take-off 01L.

## A flight → a path (pure, piecewise constant acceleration)
- Every movement is a generated flight with an end at the airport, timed at its 60 km crossing (`AirTraffic.EdgeMovements`),
  so the sky stays continuous. **Dedupe**: generated flights with an end at a drawn airport are not drawn inside 60 km of it.
- Arrival: entry 60 km out toward the origin (4.1 km up, the generated climb line there) → final approach fix 18 km out on
  the extended centreline (3° glide: 943 m over the field) → touchdown 400 m past the threshold (70 m/s) → landing roll to
  15 m/s over 1.5 km → slowing to taxi speed, then gone.
- Departure: lined up 40 s on the threshold → roll 0 → 80 m/s in 1.5 km → lift-off → 8 % climb on the runway heading for
  10 km → towards the destination, to 60 km out at 4.1 km.
- Size: wide-body (×1.75) on the long-haul gates, else a narrow-body. Pitch: nose up in the climb, a little on the
  approach, level on the ground.
- KRS and AES get their own generated routes, sized to their traffic as estimated (about 30 and 40 movements a day):
  - KRS to OSL, BGO, CPH and the North Sea gate.
  - AES to OSL, BGO, TRD, CPH and the North Sea gate.
- When: only for the airport within 40 km of the camera.
- Friends room: the same hash on every client, so everyone sees the same planes.

## View (AirTrafficView + Planes.shader)
- Up to 3 near movements on top of the 6 en-route planes (one mesh, one draw call).
- A near plane (< 2 km above the field and inside the camera's far plane) is drawn at its true depth: runways, hills and
  houses hide it properly, with no sky-dome clouds or horizon fade. Others stay at the far plane as before.
- The body is scaled; on the ground it sits on the sampled ground.
- Lights: the six navigation lights plus two landing lights. The landing lights are bright when the plane points at the
  viewer, below 3 km, and seen by day too.
- Sound: not done (optional).
- Quality ladder: near movements 3, 2 once dense vegetation is off, 1 with shadows off (≤ 9 × 158 vertices).

## Steps
- [x] Core/AirportTraffic.cs: runway table, path + pose, runway choice; AirTraffic.EdgeMovements and the dedupe mask
      (AirTraffic.Airborne skips masked ends); KRS and AES routes.
- [x] GameController wiring (ground sampler).
- [x] AirTrafficView + Planes.shader: near slots, true depth, scale, pitch, landing lights; debug line.
- [x] EditMode tests (poses, runway choice, dedupe, generated continuity, traffic per airport).
- [x] Avinor removed (owner decision above); suite, web build, browser check at Gardermoen; docs.

## Open questions (owner)
1. A SETTINGS row for planes (OFF / ON)?
2. Engine sound of low planes near the airport: wanted?
3. Draw the runways and aprons (OSM aeroway) so the jets do not land on a snowfield?
