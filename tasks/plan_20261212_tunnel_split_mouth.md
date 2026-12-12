# Tunnel mouth blocked at Steinbergtunnelen (Trondheim) — 2026-12-12

Owner: "Tunnel opening at lat 63.42808, lon 10.36625 is blocked, badly rendered..."

## Findings
- Spot = Steinbergtunnelen (Fv 706), Ila mouth by the Ilevollen roundabout. OSM: two-way tube 23329938 ends ~25 m inside at a
  node where it splits into one-way tubes 617711518 (out, 20 m to its portal) and 617711516 (in, 17 m); portals 8 m apart,
  each tube ~9–10 m wide inside → the two tubes overlap from the split to the portals.
- Before shot: the car is placed "inside a solid" (log), a concrete wall stands across the lane at the split.
- Root cause: `TunnelMesh.Build` draws every run's tube whole. The inner wall (drawn + solid box), the arch and the portal face
  (+ its solid side box) of each tube stand inside the other tube's lane.

## Plan
- [x] Identify ways / nodes / portals from the bundle (scratchpad tun/near1212.py)
- [x] Before shots (chase, both directions, drive in)
- [x] Fix in `TunnelMesh`: `TubeRooms` index of all tube pieces (+ portal collars) of the tile's runs; a quad of a tube
      (inside wall/arch, shell outside, portal face) with all corners inside another run's room is not drawn; a wall's /
      a face side's solid box inside another room is not built. A/B switch `TunnelMesh.SplitRooms`.
- [x] EditMode test from real data (Fixtures/Portals/steinberg_ways.json + DTM cells 32_859, 33_859): sweep a car box and
      sight lines along both lanes; before (switch off) blocked, after clear.
- [ ] After build + shots; other mouths: Vallaviktunnelen (Granvin), another Trondheim tunnel, an Oslo tunnel at a junction
- [ ] Full EditMode suite
- [ ] CHANGES.md, unity/README-world.md, lessons
