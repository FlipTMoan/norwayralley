# Tunnels from NVDB: name, real size, portals in place (2026-12-23)

_Updated 2026-12-23. Owner: "Does veivesenet have tunnel info? Is this used in getting things right?" and "For tunnels do 1 2 and 3".
Follows tasks/plan_20261214_tunnels_audit.md (F3, F4, F5)._

NVDB 67 Tunnelløp (1 563 in the bundle) and 69 Tunnelportal (2 187) are read already, but `RoadStubs.Prune` drops them from nearly every
region, so the game used only the portal heights at structure joins.

**One idea for all three:** when a road region's answer comes in, what NVDB says about a tube is written onto its OSM ways as `rally:` tags
(as the measured houses, `rally:dom`), or the way is split at the surveyed portal. The tags and ways then pass the prune, the tiles, the
neighbour regions and the network on their own.

- [x] **1 Names** (patch 1): 1081 cleaned + 1317 → tag `rally:tunnel`; `EntryNames` gets a tunnel kind; status line, 4 s, once per entry,
      from 100 m; waits while another message shows.
- [x] **2 Size and shape** (patch 2): 1977 / 3897 / 10883 / 1130 → tag `rally:tube` → `LaneSpec.Tube` → every place that asked
      `RoadConstants.TunnelHalf / TunnelCrown / TunnelRoofAt` with the road's half width. No profile: today's rule. Box: vertical walls,
      flat roof, portal frame. (Wing walls where the approach lies in a cut: built, looked like stray blocks, taken out.)
- [x] **3 Portals** (patch 3): the drawn portal at the end of NVDB's tube where a portal stands (`RoadNetwork.PortalAt`; first meant as a split way).
- [x] Before / after surveys at Lærdal, Eiksund, Hundvåg, Vallavik, Nibe, Oslo × 2, Kristiansand, Nygård, Stavanger, Granvin.
- [x] Tests, pictures, docs.

## Review (2026-12-23)

**Built differently from the plan:** portals are not split ways. `rally:mouth` says how far in the tube begins and `RoadNetwork.PortalAt` follows it. A
registered portal point alone (NVDB 69) is no proof: of 223 points 8 m or more inside an OSM tube, 132 belong to a tube that starts at OSM's end or lie on a
built portal. The mouth moves only where the registered tube's end and a portal agree. Trough walls are not built.

**Whole country:** a name on 1 723 of 4 496 OSM tube ways (1 429 of 1 800 km). A registered width on 1 272 ways (1 194 km): 1 180 arches, 92 boxes; 1 815
more are boxes by the road's width (nearly all unregistered underpasses under 60 m); 1 409 as before. Portals: 12 go in, 1 114 come out by 13 m on average, of
1 474 with a known mouth. Because a narrower arch is also lower, the older rule "where does the mountain begin" puts 54 portals further in than before
(27 m on average) and 470 further out (5 m).

**Surveys** (before > after; a range is several runs of the same old build):

| place | tube gaps | crown over ground | portal off cover | blocked | walls on road | holes | trenches |
|---|---|---|---|---|---|---|---|
| Lærdal | 2 > 0 | 0 > 0 | 0 > 0 | 0 > 0 | not counted > 0 | 0 > 0 | 7 > 6 |
| Eiksund | 1 > 0 | 0 > 0 | 0 > 1 | 0 > 0 | 0 > 0 | 23-26 > 21 | 6-7 > 6 |
| Hundvåg/Buøy | 2-8 > 3 | 0 > 0 | 0 > 1 | 0 > 0 | 14 > 6 | 17-18 > 14 | 1 > 2 |
| Stavanger | 5 > 4 | 0 > 0 | 0 > 4 | 0 > 0 | 4 > 0 | 18-23 > 20 | 10-12 > 10 |
| Vallavik/Hardangerbrua | 14 > 6 | 0 > 0 | 0 > 1 | 0 > 0 | 11 > 1 | 40 > 38 | 14 > 14 |
| Granvin | 3 > 2 | 0 > 0 | 0 > 0 | 0 > 0 | 0 > 0 | 14 > 0 | 12 > 5 |
| Nibe (Oanes) | 4 > 0 | 0 > 0 | 0 > 0 | 0 > 0 | 7 > 2 | 65 > 69 | 16 > 15 |
| Oslo Opera | 30-34 > 3 | 10 > 6 | 1 > 4 | 19-20 > 20 | 48-54 > 9 | 5-13 > 13 | 9-12 > 11 |
| Oslo Ekeberg/Vålerenga | 26 > 3 | 16 > 6 | 2 > 4 | 18 > 18 | 42-44 > 7 | 17 > 17 | 10-22 > 21 |
| Kristiansand | 0 > 0 | 2 > 2 | 0 > 0 | 0 > 0 | 0 > 0 | 9-14 > 14 | 35-48 > 42 |
| Nygård E18 | 0 > 0 | 0 > 0 | 0 > 0 | 0 > 0 | 0 > 0 | 26 > 4 | 7 > 0 |
| Halsnøy | 0 > 0 | 0 > 0 | 0 > 0 | 0 > 0 | 0 > 0 | 31 > 25 | 1 > 2 |
| Botnatunnelen | 4 > 4 | 0 > 0 | 0 > 0 | 0 > 0 | 0 > 0 | 17 > 17 | 6 > 6 |

- PORTAL_OFF_COVER measures the distance to the old ground rule, so a portal that comes out to its surveyed mouth counts. `-previewOutToSurveyOff` shows it.
- MISSING_SEP Oslo 12 > 15: ramps that cross 2.4 m over the main tube now cross at 1.3 m, as the lower box needs less depth. They touched before too.
- Pit counts depend on which tiles had loaded; Kristiansand's old build alone gave 9 and 14 holes, 40 000 and 93 000 samples.
- Halsnøy: one trench more, 9.9 m deep. That is the real cut in front of the real mouth, 25 m further in.
- Left: openings where Bjørvika's ramps part from the main tunnel at 2.5-5 m difference in height; the sea's surface drawn inside tubes under sea level (as before).

**Tests:** EditMode 1 805, 1 802 passed, 3 skipped, 0 failed. Patch 1 alone 1 784 of 1 788 (one failure: the test copy had no CHANGES.md), patches 1 + 2 1 799 of 1 802.
**Cost:** tunnel triangles +1 to +3 % (Eiksund 78 630 > 81 058); 4 bytes per road segment; WebGL 2 on this machine under load: 50 ms before, 47 ms after, no difference to be seen.
**Pictures looked at:** rock tube, box, underpass, moved portal, the name on screen (from the web build).
**Not checked:** WebGPU pictures, a phone, WINTER in the new tubes, a friends room.
