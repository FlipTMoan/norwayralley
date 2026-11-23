# Norms 2026-11-23: Statens vegvesen road design values for the road renderer

Updated 2026-11-23. This is research only. No code was changed.

Owner's request: "Make sure curves and crossings are properly handled now. Look for dmv/vegvesenet guides to crossings
etc and implement that well."

This document has three parts:
- **§A**: the values from the Norwegian norms, with the handbook section for each.
- **§B**: per parameter, what the game does now, the gap to the norm, and what to change.
- **§C**: a compact table the implementation can use directly.

Line numbers are at HEAD `f345be5`. `RibbonMesh.cs` is being edited in the working tree right now (its length changed
from 1196 to 676 and back while I read it), so re-check the `RibbonMesh` lines before editing.
`Road.shader`, `RoadConstants.cs`, `RoadGraph.cs`, `ProfileGrader.cs` and `RoadJunctions.cs` match HEAD.

## Sources

The current editions are digital only: N100:2023, N302:2025 and N-V121:2023, at `store.vegnorm.vegvesen.no`. Their
viewer is a JavaScript app, and the PDFs need a download ticket. I therefore used the last PDF editions that
vegvesen.no still hosts. N-V121:2023 says its technical content is unchanged from the 2014 V121 ("Det faglige
innholdet er ellers som i veiledningen datert juni 2014").

| id | document | URL | used for |
|---|---|---|---|
| **N100** | Håndbok N100 *Veg- og gateutforming*, 2019 edition (PDF dated 04.12.19) | https://www.vegvesen.no/globalassets/fag/handboker/n100-veg-og-gateutforming-041219.pdf | dimensioning classes, cross-sections, curve tables, junctions, roundabouts, curve widening |
| **V121** | Håndbok V121 *Geometrisk utforming av veg- og gatekryss*, 2014 (technical content 2013) | https://www.vegvesen.no/globalassets/fag/handboker/hb-v121.pdf | corner radii by design vehicle, 2R-R-3R, islands, turn lanes, roundabout entries and aprons |
| **N302** | Håndbok N302 *Vegoppmerking*, 2015 | https://www.vegvesen.no/globalassets/fag/handboker/hb-n302.pdf (2015 hearing draft: https://www.vegvesen.no/globalassets/fag/horinger/2015/2015012037-001-n302-frist-20150401/handbok-n302-vegoppmerking-hoeringsutgave-jan-2015.pdf) | line types, dimensions, colours, junction and roundabout marking rules |
| **V120** | Håndbok V120 *Premisser for geometrisk utforming av veger*, May 2019 | https://www.vegvesen.no/globalassets/fag/handboker/hb-v120-mai-2019.pdf | min-radius formula, side friction, superelevation, clothoid formula, crown |
| N100 changelogs | October 2022 and October 2023 | https://www.vegvesen.no/globalassets/fag/handboker/vedlegg-til-hb-n100/endringslogg-n100-oktober-2023.pdf | checked for changes: they mostly affect the motorway classes (renamed H2/H3, ÅDT bands, speed 90–110); one 2022 entry re-states curve widening; I found no change to the values below |
| current editions | N100:2023, N302:2025, N-V121:2023 | https://store.vegnorm.vegvesen.no/n100_2023 · /n302 · /n-v121 | not readable without JavaScript; not used |

**Caveat:** the N100 class names changed from 2022. The motorway classes are now H2/H3, where 2019 had H5/H3. H1, Hø1, Hø2
and L1/L2 are kept, but I did not verify their cross-sections against N100:2023. All values below are from the
editions above. Values marked **(secondary)** are not from a vegvesen document.

---

## A. The norms

### A1. Cross-sections by road class (N100 2019 §C.3 Table C.1–C.3, §C.4, §B.3.2, §B.6)

| class (N100) | typical OSM | ÅDT | speed km/h | total width m | lane m | shoulder m (paved, outside the edge line) | note |
|---|---|---|---|---|---|---|---|
| H3 (4-lane motorway) | motorway | >12 000 | 110 | 23 | 2×(3.5+3.5) | 2.75 outer, 0.75 inner | central barrier 2 m |
| H5 (4-lane, 2019; H2 from 2022) | trunk, 4-lane | 6–12 000 | 90 | 12.5 | 3.5 | 1.5, inner 0.5 | central barrier 1.5 m |
| **H1** | trunk/primary, 2-lane | <6 000 | 80 (90) | **9.0** | **3.25** | **1.0** | 0.5 m reinforced centre marking (FM) |
| **Hø1** | primary/secondary | <4 000 | 80 | **7.5** | **3.0** | **0.75** | 1-lane variant 4.0 m when ÅDT < 500 |
| **Hø2** | secondary/tertiary through towns | <12 000 | 60 | 7.5 | 3.0 | 0.75 | |
| **L1** (local road) | tertiary/unclassified | <1 500 | 80/60 | 7.5, or **6.5** (2.75 + 0.5) in costly terrain; **4.0** one-lane | 3.0 / 2.75 | 0.75 / 0.5 | 2-lane above ÅDT ≈ 500 |
| **L2** (minor local road) | unclassified/service, rural | <300 | 50 | **3.5–4.5 including shoulders** | one lane | 0.5 | |
| main street | residential/tertiary, urban | – | ≤ 40 / 50–60 | 2 × lane + 0.25 kerb clearance each side | 3.0 at ≤ 40, 3.25 at 50–60 and on bus/freight streets | – | width between kerbs ≥ 4.5 two-way, ≥ 3.5 one-way |
| main residential street | residential | – | 30/40 | carriageway **5.5–6.0** (6.0 with buses) | – | – | §B.6 |
| other residential street | residential, living_street | – | 30 | **3.5–4.5** | – | – | §B.6 |
| ramp | *_link | – | – | lane 3.5, right shoulder 1.5, left shoulder 0.5 | 3.5 | 1.5 / 0.5 | §D.1.3.1 |

- **Crown and crossfall** (V120 §4.1.1): on the straight, a 2-lane road has a roof crown (*takfall*) of **3 %** each
  way. A 1-lane road normally falls to one side. In a curve the whole carriageway falls to one side (superelevation,
  §A6). The tables say to use one-sided fall when R < 2500 m.
- **Kerbs** (N100 §D.4), for if kerbs are ever modelled:
  - a kerb against a footway shows 12 cm at ≥ 50 km/h and 10 cm at ≤ 40 km/h;
  - an overrunnable apron (roundabout, truck apron) has a ≤ 4 cm kerb and a 3–4 % slope;
  - a dropped kerb at a crossing or driveway shows 2 cm.

### A2. Corner radii (hjørneavrunding / kantsteinsradius)

- **Driveways and minor accesses** (N100 §D.1.4.1, V121 §3.13):
  - ÅDT < 50 (fewer than 10 homes): a single circle, **R = 4 m**;
  - ÅDT > 50, or many trucks, with ÅDT on the main road < 2 000: a single circle, **R = 9 m**;
  - otherwise build it as a junction.
- **Rural junctions** (V121 §3.4, twice): "Utenom tettbygd strøk benyttes normalt tredelt kurve (2R – R – 3R), med
  **R = 12 m**." N100 §D.1 says that on national main roads the corner should be **2R-R-3R**, sized for the
  semi-trailer (VT). Any extra swept area for the modular truck (MVT) is an overrunnable apron.
- **The 2R-R-3R construction** (V121 Fig. 1.4), for a 90° corner:
  - an arc of radius **2R over 17.5°**, then **R over 50°**, then **3R over 22.5°**;
  - the 2R end is at the edge of the road the vehicle turns off, and the 3R end is on the road it turns into (as drawn
    in Fig. 1.4).
  - For other corner angles, change the middle arc's sweep (my extrapolation; the norm shows only 90°).
- **Streets** (N100 §B.8, V121 §1.3 and §3.11): "stram utforming med krappe kantsteinsradier". Prefer a single circle
  where there are many pedestrians.
  - V121 Fig. 3.25 shows an urban T between two 5.5 m streets with **R = 4** (passenger car (P), driving mode B) and
    **R = 9** (P mode A; truck (L) and bus (B) mode C).
  - Bus streets: R = 9 with 2R-R-3R.
- **Which radius a design vehicle needs** (V121 Tables 1.2–1.5; right-angled, unchannelised, 10 cm steering margin).
  Rows are the corner radius, columns the carriageway width of the primary road; each cell is the best driving mode
  when the secondary road is about as wide as the primary road.

  | vehicle | R 4 single | R 6 single | R 6 2R-R-3R | R 9 single | R 9 2R-R-3R | R 12 single | R 12 2R-R-3R |
  |---|---|---|---|---|---|---|---|
  | P (car) | A from 5.5 m | A | A from 4.5 m | – | – | – | – |
  | L (truck) | C, B only at 8.5 m | C/B | B from 6.5 m | B from 5.5 | B; A at 8.5 | B | **A from 6.5 m** |
  | B (bus) | – | C, B at 8.5 | B from 7.0 | C/B | B from 5.5 | B | B; A at 8.5 |
  | VT (semi) | – | C from 7.0 | C, B at 7.0 | C, B at 7.0 | **B from 6.5** | B | B; A at 8.5 |

  Driving modes (N100 §E.2):
  - A: the vehicle stays in its own lane;
  - B: it may use the opposing lane of the road it turns into;
  - C: it may use the whole carriageway of both roads.
- **Junction angle** (N100 §D.1.1.1, V121 §3.1): the secondary road should meet the primary road at nearly 90°.
  Angles under 70° or over 110° should be avoided. V121 Fig. 3.2: the secondary road's last **~20 m** before the
  primary road's edge is the "standardisert utforming", straight and near-perpendicular.
- **Secondary road profile at the junction** (N100 §D.1.1.1, V121 Fig. 3.3):
  - grade ≤ **3 %** toward the main road's edge, over a length ≥ the design vehicle's length;
  - its longitudinal grade meets the main road's cross slope, with a break of ≤ 5 %;
  - the main road's superelevation through a junction is ≤ **6 %**;
  - vertical radius on the approach ≥ 400 m on a crest and ≥ 250 m in a sag;
  - joining on the outside of a curve: the first 2 m fall outward at ≥ 2 %.

### A3. Islands, turn lanes, tapers (N100 §D.1.1, V121 §3.2–3.7)

- **Splitter island in the side road** (*dråpeøy*, V121 §3.2, Fig. 3.5):
  - normal at junctions with national main roads, not used at street junctions;
  - widest at 1/3 of its length: **1.5 m** minimum, **2 m** where pedestrians cross;
  - length about **10 m**;
  - nose **2–5 m** back from the main road's carriageway edge, end radii **0.5 m**;
  - a hatched area of ≥ 5 m behind it;
  - side-road lanes beside the island: ≥ 4 m entering and ≥ 5 m leaving.
- **Left-turn lane** (N100 §D.1.1.3, Table D.1): taper length L2 = **15 m** at 50/60 km/h and **25 m** at 70–90 km/h.
  The parallel length L1 comes from a model; the example in V121 gives 43 m at 60 km/h. The lane is ≥ 3 m wide, the
  same as the through lane. It is kerbed at 50/60 km/h and marked at 80/90 km/h.
- **Parallel right-turn lane with a triangle island** (N100 Table D.2, V121 Table 3.2), with the corner as 2R-R-3R,
  R = 12:

  | km/h | L1 | L2 | L3 |
  |---|---|---|---|
  | 50 | 20–60 | 10 | ≥ 35 |
  | 60 | 20–60 | 20 | ≥ 35 |
  | 80 | 100 | 30 | ≥ 35 |
  | 90 | 120 | 40 | ≥ 35 |

- **Wedge-shaped right-turn lane** (V121 Table 3.3): wedge length **35 m** at 30–60 km/h and **60 m** above 60 km/h.
- **Passing bay** (*passeringslomme*, N100 §D.1.1.7): the road widens by 3–3.5 m on the right over ≥ 30 m.
- **Grade-separated junctions** (N100 §D.1.3):
  - deceleration and acceleration lanes are parallel, as wide as the through lane, with a 1.5 m shoulder (lengths
    from a model);
  - ≥ 100 m between speed-change lanes;
  - weaving sections ≥ 300 m (200 m at ≤ 60 km/h, 700 m at 110 km/h);
  - the cross-slope difference between the through lane and the speed-change lane is ≤ 5 %.
- **Ramp speed by radius** (V121 Table 5.1), with e = 8 %:

  | R m | 50 | 60 | 70 | 80 | 90 | 100 | 125 | 150 | 175 | 200 | 225 | 250 |
  |---|---|---|---|---|---|---|---|---|---|---|---|---|
  | km/h | 46 | 49 | 52 | 55 | 58 | 60 | 65 | 70 | 73 | 75 | 76 | 80 |

### A4. Roundabouts (N100 §D.1.2, V121 ch. 4)

- **Outer diameter**:
  - mini-roundabout < 25 m (the whole island overrunnable);
  - 2-lane roads ≥ **30 m**, and ≥ **40 m** on main roads;
  - 4-lane roads ≥ **45 m**.
  - One lane on entry, ring and exit is the norm on 2-lane roads.
- **Circulating width** (N100 Fig. D.10 = V121 Fig. 4.8, minimum for driving mode A; I read these off the plot):

  | outer Ø m | 25 | 30 | 35 | 40 | 45 | 50 | 60 |
  |---|---|---|---|---|---|---|---|
  | truck (L) | 5.9 | 5.0 | 4.6 | 4.3 | 4.1 | 3.9 | 3.7 |
  | bus | 8.0 | 7.0 | 6.2 | 5.6 | 5.2 | 4.8 | 4.4 |
  | semi (VT) | 10.0 | 8.3 | 7.2 | 6.5 | 6.0 | 5.7 | 5.1 |

  Inner island Ø = outer Ø − 2 × circulating width.
- **Truck apron** on the central island:
  - **1–2 m** wide, needed where the minimum circulating width is used;
  - a kerb of **≤ 4 cm**;
  - slope 7–10 % up toward the island centre (V121), but **3–4 %** in N100 2019 §D.1.2.1. N100 is the norm, so use
    3–4 %.
- **Cross slope** in the ring ≤ **3 %** (V121). Grade ≤ 3 % through the roundabout and on the entry for one vehicle
  length.
- **Entries**:
  - one lane, **≤ 5 m** wide at the give-way line;
  - widened at **1:10** on the right, starting at the splitter island;
  - two-lane entries: each lane ≤ 4 m.
  - Entry radius from the splitter island **R ≤ 50 m** (V121 Fig. 4.13–4.15).
  - With one entry lane, the splitter island's line projects to 1/3 (slow) to 2/3 (faster) of the way from the
    central island's centre to its edge.
- **Exits**: the normal exit width is **6 m** with one circulating lane.
- **Splitter islands** (*deleøy*):
  - on every arm, ≥ **10 m** long (≥ 30 m at high approach speed);
  - ≥ 2 m wide where a crossing goes through, extending ≥ 2 m past it;
  - crossings ≥ 5 m (5–10 m) from the give-way line;
  - types: parallel (urban), triangular, or trumpet (large roundabouts, kerb R ≤ 50 m).
- **Deflection** (N100 §D.1.2.4): the path radius through the roundabout is Rk < 80 m (< 50 m straight ahead, and
  < 30 m for right turns with many pedestrians).
- **Speed and sight** (Table D.5 / V121 Table 4.1):

  | path radius m | ≤ 15 | 20 | 30 | 40 | 50 | 60 | 70 | 80 |
  |---|---|---|---|---|---|---|---|---|
  | speed km/h | 25 | 30 | 35 | 40 | 45 | 50 | 55 | 60 |

  The outer 6 m of the central island is kept below 0.5 m (sight).
- **Entry and exit kerb radii as numbers**: not found in N100 or V121, which only say "check with swept paths".
  **(secondary, general practice, not verified)**: entry kerb radius 10–20 m and exit radius 15–40 m are typical
  (e.g. UK DMRB CD 116). Do not treat these as Norwegian norm values.

### A5. Markings (N302 2015)

- **Colour** (§2.2, skiltforskriften §21.3):
  - **yellow** for every line between opposing traffic (centre lines), regardless of any physical divider;
  - **yellow** left edge line on one-way ramps and one-way streets;
  - **yellow** line round a non-overrunnable roundabout island (§7.4);
  - **white** for everything else (edge lines, lane lines between same-direction lanes, give-way, stop, crossings).
- **Line width** (§3.1):
  - **0.10 m** for centre, lane and edge lines;
  - **0.15 m** at ≥ 60 km/h with lanes ≥ 3.25 m and paved width ≥ 7.5 m;
  - motorway edge lines at ≥ 90 km/h: 0.30 m;
  - ramp edge lines: 0.15 m.
- **Line length and gap** (Table 3.1), as A = line / B = gap / C = width, in metres:

  | line | ≤ 50 km/h | 60–80 km/h | ≥ 90 km/h |
  |---|---|---|---|
  | 1000 *kjørefeltlinje* (lane line; "you may overtake") | 1 / 3 / 0.10 | **3 / 9** / 0.10 (0.15¹) | 3 / 9 / 0.15 |
  | 1002 *varsellinje* (warning line; "sight too short") | **3 / 1** / 0.10 ("T", the urban line) | **9 / 3** / 0.10 (0.15¹) | 9 / 3 / 0.15 |
  | 1004 *sperrelinje* (no crossing) | solid 0.10 | solid 0.10 (0.15¹) | solid 0.15 |
  | 1006.x combined lines (lane+solid, warning+solid, double solid) | 0.10 | 0.10 (0.15¹) | 0.15 |
  | 1010 *ledelinje* (guide line through a junction) | 1 / 1 / 0.10 | 1 / 1 / 0.10–0.15 | 1 / 1 / 0.15 |
  | 1012.1 solid edge line | 0.10 | 0.10 (0.15¹) | 0.15 (motorway 0.30) |
  | 1012.2 dashed edge line (narrow 2-way roads) | 3 / 3 / 0.10 | 3 / 3 / 0.10 | – |
  | edge line dashed past a priority junction or a larger access | 2 / 2 / same width | 2 / 2 | 2 / 2 |

  ¹ on 2-lane roads with lanes ≥ 3.25 m and paved width ≥ 7.5 m.
  Combined lines are a "3-line compact" system, symmetric about the theoretical centre line (Fig. 3.1).
- **Which centre line** (§5.3, Tables 4.1, 4.2, 5.2):
  - paved width < 6 m: a 1-lane road, with no centre line and dashed edge lines (3/3). The edge line may be left out at
    ≤ 50 km/h where there is a kerb and street lighting.
  - paved width ≥ 6 m: a 2-lane road, with solid edge lines.
  - **≤ 60 km/h**: the centre line is a *varsellinje*: 3/1 at ≤ 50, 9/3 at 60.
  - **≥ 70 km/h**: a *kjørefeltlinje* (3/9) where the sight ahead is ≥ L_ko, otherwise a *varsellinje* (9/3). This is
    decided per direction; where only one direction is short, use the combined line 1006.1.

    | speed km/h | 70 | 80 | 90 |
    |---|---|---|---|
    | L_ko m | 230 | 280 | 330 |

    Sight is measured along the centre line, from eye height 1.1 m to headlights at 0.6 m.
  - A stretch of *kjørefeltlinje* shorter than 50 m between combined lines is dropped (the combined lines run on).
  - **Sperrelinje** (solid):
    - never at ≤ 50 km/h;
    - as a centre line only in a combined or double line;
    - used restrictively: before islands and obstructions (> 50 km/h), before crossings at 60 km/h, at hidden dips or
      narrowings, and optionally in curves where traffic must keep right;
    - paved width ≥ 7.5 m;
    - broken at accesses where left turns are allowed (a ~3 m gap at small ones).
  - Stopping sight L_s (Table 4.1):

    | speed km/h | 50 | 60 | 70 | 80 | 90 | 100 |
    |---|---|---|---|---|---|---|
    | L_s m | 55 | 70 | 90 | 115 | 175 | 255 |

  - **Before a junction**, the priority road's centre line is a *varsellinje* over ≥ L_s (§7.3).
  - **Two lanes narrowing to one**: the centre line ends ≥ L_s before the narrowing as a *varsellinje*, and the edge
    lines turn dashed from that point (§5.4).
- **Edge line position** (Table 5.1, §5.5):
  - the line centre is ≥ **0.25 m** from the asphalt edge or kerb;
  - on roads built to the norm, the line follows the normal profile, including curve widening;
  - lane widths are measured centre to centre of the bounding lines.
  - Recommended layout on existing roads (Table 5.3):

    | paved width m | shoulder m | lane m |
    |---|---|---|
    | 6.0–6.5 | 0.25–0.5 | 2.75–3.0 |
    | 7.0–7.5 | 0.5–0.75 | 3.0–3.25 |
    | 8.0–8.5 | 0.75–1.0 | 3.25 |

- **Junctions** (§7.1, the main rules, Fig. 7.1):
  1. **Uncontrolled junction (right before left, *høyreregulert*)**: edge lines go round the corner fillets into the
     crossing road (≥ 10 m in, even if that road has none). Every other longitudinal line is broken in the shared
     area, so the junction must not suggest a priority road.
  2. **Give-way junction (*vikepliktsregulert*)**:
     - the **centre line runs unbroken on the priority road**, except a *sperrelinje*, which is broken in the
       junction area;
     - on the side road the centre line ends at the give-way or stop line;
     - the priority road's **edge lines are dashed 2 m / 2 m across the junction**.
  3. **Roundabout**: edge lines as in the uncontrolled junction, going round the corner fillets "to the nearest exit".
     Every other line ends at the give-way lines, with nothing inside them except guide lines.
  4. **Signals**: like the roundabout, ending at the stop lines.
  5. **Past private accesses (*avkjørsler*)**: all lines continue. Edge lines stay **solid past ordinary accesses** and
     are dashed 2/2 past larger ones (car parks, service areas, large businesses).
- **Give-way line** (*vikelinje* 1022, Table 3.2, rendered and read off the 2015 draft's Table 3.2):
  - **white triangles 0.50 m wide at the base, 0.50 m apart, 0.60 m long**, tips toward the approaching driver;
  - halved on separate cycle tracks;
  - placed **~1 m before the priority road's (dashed) edge line and parallel to it** (§7.3);
  - on a skewed approach, each triangle is turned to point at the driver;
  - at a roundabout, parallel to the ring's outer edge, as close to the ring as possible (§7.4).
- **Stop line** (1020): solid white, **0.50 m** wide at a stop sign (0.25 m at signals), ~1 m before the priority
  road's edge line. "STOPP" text ~10 m before it.
- **Give-way symbol** (1036): optional, 50–100 m before the give-way line.
- **Pedestrian crossing** (1024):
  - bars 0.50 m wide with 0.50 m gaps;
  - bar length (the crossing's width) ≥ 3 m at ≤ 50 km/h, ≥ 4 m at 60 km/h, ≤ 10 m.
- **Roundabout lanes** (§7.4): where an entry is widened to two lanes, the lane line is a *varsellinje* 3/1; lanes are
  ≥ 2.6 m at the give-way line. Lane lines approaching a junction are *varsellinje* 3/1 over the last 15–30 m,
  whatever the speed.

### A6. Curves (N100 Tables C.3–C.10 and §B.2; V120 §2.8, §2.16, §3.1, §4.1)

- **Minimum radius**: R_min = V² / (127 (e_max + f_k)), with:
  - e_max = 0.08 on open road, 0.06 through junctions;
  - side friction f_k (V120 Table 2.7, safety factor 1.0):

    | km/h | 40 | 50 | 60 | 70 | 80 | 90 | 100 | 110 |
    |---|---|---|---|---|---|---|---|---|
    | f_k | 0.249 | 0.224 | 0.195 | 0.182 | 0.157 | 0.131 | 0.108 | 0.079 |

- **Design minimum radii** (N100):

  | class | minimum radius m |
  |---|---|
  | H3 | 800 |
  | H5 | 400 |
  | H1 | 250 |
  | Hø1 / L1 (80) | 225 |
  | Hø2 (60) | 125 |
  | L2 | 60 |
  | streets ≤ 40 km/h | 40 |
  | streets at 50 km/h | 60 |
  | streets at 60 km/h | 125 |

  The primary road's minimum radius through a junction is 450 (H1), 400 (Hø1, T) and 200 (Hø2).
  These apply to new roads; real OSM roads are older and tighter, so use them only for classification and warnings,
  never to straighten real geometry.
- **Superelevation e(R)** (N100 Tables C.7 Hø1 and C.9 Hø2; V120 Fig. 2.8 shows the same curve for main roads):

  | R m | ≤ 300 | 350 | 400 | 450 | 500 | 550 | 600 | 700 | 800 | 900 | ≥ 1000 |
  |---|---|---|---|---|---|---|---|---|---|---|---|
  | e % | **8.0** | 7.6 | 7.3 | 6.9 | 6.5 | 6.2 | 5.8 | 5.1 | 4.4 | 3.7 | **3.0** |

  - From R ≈ 2500 m up, the roof crown (±3 %) is used instead of a one-sided fall.
  - Within the e table, use one-sided 3 % up to 2500 m.
  - Linear fit for 300 ≤ R ≤ 1000: **e = 8 − 5 (R − 300) / 700 %**.
  - Max **6 %** through junctions.
  - Max 3 % in a roundabout ring.
  - Ramps may go higher, up to a resulting fall ≤ 12 %.
- **Transition (clothoid)**:
  - A_min = √(R_min · L_o,min);
  - L_o,min = b · V · e_max / (3.6 · v_vf), with wheel track b = 1.65 m and relative vertical speed v_vf = 0.05 m/s,
    so **L_o = 9.17 · V · e** (V in km/h, e as a fraction):

    | V km/h | 50 | 60 | 80 | 90 |
    |---|---|---|---|---|
    | L_o at e = 8 % (m) | 37 | 44 | 59 | 66 |

  - Superelevation is built up linearly along the clothoid, reaching full e where the circle starts.
  - Before the clothoid, the outer lane is first turned from the crown (−3 %) to 0 % (V120 §4.1.3).
  - Table minimum clothoids: H1 125 m, Hø1 115 m, Hø2 75 m (parameter A, in m).
- **Curve widening** (N100 §E.3, Table E.2, 2-lane road, total extra width in m), split **equally over both lanes**:

  | R m | 20 | 30 | 40 | 50 | 70 | 100 | 125 | 150 | 200 | 250 | 300 | 400 | 500 |
  |---|---|---|---|---|---|---|---|---|---|---|---|---|---|
  | modular truck | 9.0 | 5.7 | 4.3 | 3.4 | 2.5 | 1.8 | 1.5 | 1.2 | 1.0 | 0.8 | 0.7 | 0.5 | 0.5 |
  | semi (VT) | 6.0 | 4.0 | 3.0 | 2.5 | 1.8 | 1.3 | 1.1 | 0.9 | 0.7 | 0.6 | 0.5 | 0.4 | 0.4 |
  | bus | 5.4 | 3.6 | 2.7 | 2.1 | 1.5 | 1.2 | 1.0 | 0.8 | 0.7 | 0.6 | 0.5 | 0.4 | 0.3 |

  - It is applied when R ≤ 500 m.
  - It is reduced by the lane width over 3.25 m: 2 × 3.5 m lanes give 0.5 m less.
  - Edge lines follow the widening (N302 Table 5.1).
- **Centre line in curves**:
  - the centre line becomes a **varsellinje (9/3)** wherever the sight ahead is < L_ko (§A5);
  - a solid line in curves is optional ("kan"), never at ≤ 50 km/h, and only as a combined or double line.
  - Horizontal sight past an obstacle at lateral distance B from the lane centre is L ≈ √(8 R B) (V120 §3.1.2:
    R_min = L_s² / (8B)).
  - With B ≈ 5 m (forest edge 2–3 m past the shoulder), the radius below which the line must be a varsellinje is:

    | speed km/h | 70 | 80 | 90 |
    |---|---|---|---|
    | R m | 1 320 | 1 960 | 2 720 |

    So on a typical forested rural road at 80 km/h nearly every curve gets a varsellinje and the straights get the
    3/9 line, which is what one sees in Norway. Crests limit sight too: use the graded profile with eye 1.1 m and
    target 0.6 m.

---

## B. Mapping onto the code: now vs norm vs change

Severity: **H** = clearly wrong or visible everywhere; **M** = visible at junctions or curves; **L** = detail.

### B1. Widths (H, but a gameplay decision)

- **Now**: two lane specs only, by class.
  - `RoadConstants.cs:29-30`: two-lane carriageway **10.5 m** (half 5.25) plus a 1.5 m shoulder each side, 13.5 m in
    all. One-lane carriageway 4.5 m.
  - Two-lane is used for motorway/trunk/primary/secondary/tertiary or `lanes ≥ 2`
    (`ProfileGrader.cs:25,32-38`, `RoadCarveData.cs:48-50`).
  - The OSM `width` tag is not used for roads.
  - Every *one-way* carriageway of a dual carriageway, ramp or roundabout ring tagged `lanes=2` or of a two-lane class
    gets 10.5 m too. The P1 review notes "two 10.5 m ribbons 4.5 m apart".
- **Norm**: 2-lane roads are 6.0 m (L1 6.5 / Hø 7.5 total) to 6.5 m (H1) between edge lines, plus 0.5–1.0 m paved
  shoulders. Streets are 5.5–6.5 m, 1-lane roads 3.0–4.0 m (§A1). The game's 10.5 m is **1.6–1.75× a Norwegian
  2-lane road**. With markings at `halfW − 0.35` the lanes come out 4.9 m wide, which reads as a motorway.
- **Change** (needs an owner decision, because the car, carve, bridges, tunnels, track distance and route width all
  key off `LaneSpec.Half`). Options:
  - (a) **Norm-true widths per class**:

    | OSM class | half m | shoulder m |
    |---|---|---|
    | trunk/primary | 3.5 (between edge-line centres 7.0 incl. 0.5 FM) | 1.0 |
    | secondary/tertiary | 3.0 | 0.75 |
    | unclassified 2-lane | 2.75 | 0.5 |
    | 1-lane / residential | 1.75–2.0 | 0.5 |
    | service/track | 1.5–1.75 | 0.25–0.5 |
    | *_link | 1.75 | right 1.5 / left 0.5 |
    | one-way carriageway (`oneway=yes`, `lanes` n) | n × 3.5 / 2 | |
    | ring | circulating width from §A4 / 2 | |

    This needs `RoadShoulder` per class instead of the constant at `RoadConstants.cs:14`.
  - (b) Keep a gameplay width but **scale it from the norm** (e.g. ×1.25), so the classes differ and the ratios look
    right.
  - (c) Keep 10.5 m and only fix the markings.

  In any case, **one-way ways must not use the two-way spec**: use `oneway` (already fetched, `OverpassQuery.cs:45`)
  in `LaneSpecFor`.

### B2. Centre line pattern by speed (H)

- **Now**: one pattern everywhere. `Road.shader:193` draws a 3 m dash with a 9 m gap, only when `halfW > 3`
  (`:189`), in yellow (`:196`). `RibbonMesh.cs:50` has `DashPeriod = 12`, `DashShift = 1.5`, and `AlongScale`
  (`RibbonMesh.cs:63`) aligns the dashes to way ends.
- **Norm** (§A5):
  - ≤ 50 km/h (all towns): **3 m line / 1 m gap** (nearly solid);
  - 60 km/h: **9/3**;
  - ≥ 70 km/h: 3/9 only where the sight is ≥ 230/280/330 m, otherwise 9/3;
  - one-way carriageways and roundabout rings: **no** centre line.

  3/9 is the *least* common line in towns.
- **Change**:
  - Carry a speed on `RoadPolyline` (`RoadGraph.cs:24-38`): OSM `maxspeed` first (it is in `RoadTags`), then NVDB
    type 105. There is `SignPlacement.ZoneKmhAt` (`World/Signs/SignPlacement.cs:177`), but NVDB arrives later as an
    overlay. Last, a default: 80 rural, 50 for residential/urban, 30 for living_street.
  - Carry a per-sample line type (lane line / warning line / none) in a UV channel. UV1.x already holds the half
    width; pack the type into UV1.x's sign or a 4th UV.
  - The periods are 4 (3/1) and 12 (3/9, 9/3), both divisors of `DashPeriod` = 12. So **`AlongScale`'s way-end
    alignment keeps working unchanged**. Only the shift changes: a 9 m line centred on a way end needs a 4.5 m shift,
    a 3 m line 1.5 m.
- **Sight test for 3/9 vs 9/3** (in `RoadGraph`, once per graded way):
  1. From each sample, march ahead until the chord to the far sample leaves a band of B ≈ 5 m around the polyline
     (horizontal), or the eye line (1.1 m) to a target at 0.6 m passes under the graded height (crest).
  2. If either direction is short of L_ko, use 9/3.
  3. Merge stretches of 3/9 shorter than 50 m.
  4. Within L_s (55–175 m) of a Priority junction on the main road, use 9/3.

### B3. Line widths, position, colour (M)

- **Now**:
  - centre `Band(across, 0.08)` is **0.16 m** wide (`Road.shader:194`);
  - edge line `Band(side − (halfW − 0.35), 0.08)` is **0.16 m**, centred 0.35 m inside the carriageway edge
    (`Road.shader:195`);
  - asphalt runs on to a ragged edge 0.2–0.45 m past `halfW` (`:166`), so the line centre is 0.55–0.8 m from the
    asphalt edge.
  - Colours: centre (0.80, 0.62, 0.12) yellow, edge (0.78, 0.78, 0.76) white. **Correct.**
- **Norm**:
  - width 0.10 m, or 0.15 m at ≥ 60 km/h on roads with lanes ≥ 3.25 m and paved width ≥ 7.5 m;
  - the edge line centre sits at the lane edge, ≥ 0.25 m inside the asphalt edge;
  - the paved shoulder is outside it (0.5–1.0 m).
- **Change**:
  - band half-widths 0.05 / 0.075 by speed and width (from the speed channel of B2);
  - put the edge line at the lane edge, with the asphalt edge at `edge line + shoulder`. With norm widths (B1a),
    `halfW` = lane edge and the paved shoulder is the class shoulder.
  - Left edge line on one-way roads and ramps: yellow.

### B4. Edge line across junctions and accesses (M)

- **Now**: the main road's edge line is **removed** across every mouth: `InMouth`, `Road.shader:56,195`, with the UV2
  interval set by `PlanJunctions`/`Mouths` in `RibbonMesh`. This includes private driveways
  (`highway=service` / `track`).
- **Norm**:
  - give-way junction: the priority road's edge line is **dashed 2 m / 2 m** across the mouth, same width;
  - ordinary private access: the edge line stays **solid**, with no break at all;
  - larger access: dashed 2/2;
  - uncontrolled junction and roundabout: the edge line goes round the corner fillet into the side road
    (P2's "edge line follows the kerb" is exactly that).
- **Change**:
  - In the shader, inside |UV2| < 1, multiply the edge line by `step(frac(along / 4), 0.5)` (2 on, 2 off) instead of
    0.
  - For side runs of kind `service` (`service=driveway`, not fetched) or `track`, draw no UV2 break at all. The shoulder
    gap is still needed for the geometry.
  - Optional: let the junction carry the kind of control (all Priority nodes are give-way; equal-rank Crossing nodes
    are uncontrolled), so P2's fillet edge line is drawn only on Crossing/Ring nodes and on side arms.

### B5. Side road end: centre line, give-way line (M)

- **Now**: the side road's centre dash runs to its cut on the main road's edge. There is no give-way or stop line;
  plan P6 lists it as optional.
- **Norm**:
  - the side road's centre line ends at the give-way line;
  - the give-way line is white triangles 0.50 m base, 0.50 m apart, 0.60 m long, **~1 m before the main road's edge
    line and parallel to it**, tips toward the driver;
  - on minor accesses, nothing.
- **Change**:
  - The plan's §3.4 idea (UV2 "distance to cut" on minor arms) fits. The cut station is already on the main road's
    edge, so the triangles occupy cut − (1.0 … 1.6 m) along the side arm, across its carriageway only.
  - The triangle test in the shader, with x = across, y = metres before the line (0..0.6):
    `frac((x + 0.25) / 1.0) < 0.5 · (1 − y / 0.6)` scaled, centred so the pattern is symmetric about the side road's
    centre.
  - Stop the centre dash ≥ 1 m before the triangles: N302 ends the centre line *at* the give-way line; use a gap of
    about 1 m for looks.
  - Do this only on paved side roads that have a centre line (two-lane), plus all roundabout entries. Norwegian
    single-lane side roads often have triangles too, but optional.

### B6. Corner radii (M)

- **Now**: `MouthRadius` (`RibbonMesh.cs:66-75`) takes the radius from the *side road's* class: trunk/primary 10,
  secondary/tertiary 8, minor 5, track 3. It is shrunk for oblique entries (`RibbonMesh.cs:789`, factor
  saturate((sin θ − 0.5) / 0.4)). Plan §3.3 clamps the radius by the carve band, r ≤ 2.0 / (1 − sin(θ/2)): 6.8 m at 90°.
- **Norm** (§A2): the radius depends on the design vehicle and the setting, mostly on the **main road** for rural
  junctions:

  | side road | R m |
  |---|---|
  | driveway / track (avkjørsel, ÅDT < 50) | **4** |
  | busier access, or one with trucks | 9 |
  | urban residential street | 4–6 |
  | urban bus or collector street | 9 (2R-R-3R) |
  | rural junction on a main road (primary/secondary/tertiary main road) | **2R-R-3R with R = 12**: arcs of 24 / 12 / 36 m over 17.5° / 50° / 22.5° |

- **Change** (the table in §C has the values):
  - `MouthRadius(side, main, urban)`: track/service → 4; residential/living_street/unclassified in town → 6; side
    road ≥ tertiary in town → 9; any junction on a rural road ≥ tertiary → compound 12.
  - "Urban" = speed ≤ 50 from B2.
  - The 3 m track radius is below the norm's smallest driveway radius (4 m). The 10 m primary radius is too small
    for a rural main road: its compound curve's outermost point lies about as far out as a ~15–18 m single arc
    (my estimate).
  - **This collides with the carve clamp (6.8 m at 90°)**. Plan P3 (carve the fillets) is a prerequisite for
    norm-sized rural corners. Until then, clamp and accept smaller rural corners.
  - The compound curve is a drop-in for P2's arc fillet: build three tangent arcs instead of one. The offsets of arcs
    stay arcs, so the closed-form construction of plan §3.3 still works.

### B7. Junction angle and the side road's last 20 m (L–M)

- **Now**: arms of any angle are accepted. Merges under 32° are Fallback (`MergeCos 0.85`, `RibbonMesh.cs:1053`). The
  side road follows OSM to the node.
- **Norm**: 70–110°. The side road's last ~20 m is straight and near-perpendicular.
- **Change** (optional, visual): in `SmoothPlan` (`RoadGraph.cs:579`), for a side way ending on a higher-ranked road
  at an angle < 70°, bend its last ~20 m toward the main road's normal. Do not move the node; rotate the approach
  tangent and let Chaikin fill it in. This makes real skewed junctions look like the standard layout and gives the
  fillet construction friendlier angles. Do not do this for merges < 32°: those are slip roads (P4).

### B8. Side road profile at junctions (L)

- **Now**: within `FlatHalf + CarveApron + JunctionFlat (6 m)` the side road takes the main road's height. A 25 m
  smoothstep (`RoadGraph.cs:101`, `EaseOntoJunctions` `:1100-1140`) then takes it back to its own grade. The main
  road's height comes from the centre line, with no cross slope (`MainY`).
- **Norm**: ≤ 3 % over ≥ one vehicle length (about 12–19 m), and a break against the main road's *cross slope*
  ≤ 5 %.
- **Change**:
  - Check that the 25 m smoothstep never exceeds about 3–5 % near the edge. The smoothstep's peak slope is
    1.5 · Δh / 25, so Δh > 0.5–0.8 m exceeds it; then lengthen the ramp.
  - If superelevation (B10) is added, the side road must meet the main road's **tilted plane** (`MainY` must include
    the cross slope at the edge), and through-junction e must be capped at 6 %.

### B9. Roundabouts (M)

- **Now**: there is no ring detection (plan P5). The `junction` tag is not fetched. A ring way of a two-lane class is
  drawn 10.5 m wide **with a yellow centre dash**. Entries use the generic mouth.
- **Norm** (§A4, §A5):
  - outer Ø ≥ 30 m (≥ 40 m on main roads);
  - circulating width 4.3–6.5 m at Ø 40 (truck L to semi VT; use about 5–6 m);
  - truck apron 1–2 m;
  - **no centre line in the ring**: white edge line outside, optional yellow line at the island;
  - give-way triangles on every entry, parallel to the ring;
  - edge lines go round the corner fillets to the next exit;
  - entry lane ≤ 5 m at the give-way line, exit 6 m, splitter island ≥ 10 m.
- **Change** (with plan P5):
  - Ring ways become one-way with half = circulating width / 2, taken from the fitted radius. With outer
    Ø = 2·(r_fit + w/2), take w from the truck (L) or bus row of the Fig. D.10 table (§C).
  - No centre line on ring samples, and an optional yellow island line at `−halfW + 0.35`.
  - Entries get a give-way line (B5) at the ring's outer edge.
  - Entry and exit fillets: no Norwegian numbers (§A4). Use R ≈ 12–15 entry and ≈ 15–20 exit as a visual choice,
    clamped by the space to the next arm.
  - A truck apron is optional: a 1.5 m band inside the ring's inner edge, cobble or concrete colour.
  - Fetching `junction=roundabout` needs `RoadTags` plus a cache version bump (plan §3.7).

### B10. Superelevation and crown (M, cross-layer)

- **Now**: the cross-section is symmetric.
  - Every row's height is `Y + RoadLift + SurfaceLift(|offset|, half)` (`RibbonMesh.cs:213` and `:944`), with
    `SurfaceLift` at `RoadConstants.cs:123-129`.
  - The crown is a fixed 0.06 m (`RoadConstants.cs:26`): about 1.1 % on the 5.25 m half, and it lies in the lift
    term, not as a slope.
  - Normals are flat up (`Normal = (0,1,0)`). The carve, `TileWorld.HeightAt` (`World/TileWorld.cs:778`) and the car
    assume this profile.
  - **No banking in curves.**
- **Norm**: crown ±3 % on straights; one-sided e(R) in curves (8 % at R ≤ 300 down to 3 % at R ≥ 1000; one-sided up
  to R 2500); built up linearly over L_o = 9.17·V·e (37–66 m); max 6 % in junctions, 3 % in roundabouts.
- **Change**, if wanted, as a separate project:
  1. Per sample, compute the signed curvature from the plan line over a ~20–30 m window, since 5 m samples are noisy.
  2. Get e(R) from the table and the speed, then smooth e along S with a window of L_o, so the ramps come out
     linear-ish.
  3. Add `e · offset` (signed toward the inside of the curve) to the row heights in `RibbonMesh`.
  4. Add the same term in `RoadConstants.ProfileHeight` / `RoadProfile.Height` (the carve) and in
     `TileWorld.HeightAt` / `IGround`, so the car still rides on the drawn surface (the one-surface rule).
  5. Cap e at 6 % within ~30 m of a junction node and 3 % on rings.
  6. Junction meshes (P2) then take their plane from the banked main road (B8).

  The crown can stay as is, or become a true 3 % roof slope (`TwoLaneHalf · 0.03` = 0.16 m at the edge, more than the
  0.06 m now). Gravel roads likewise. This is the biggest physics-visible change in this list, so measure handling
  before and after.

### B11. Curve widening (L, only if B1a)

- **Now**: none. The width is constant along a run.
- **Norm**: Table E.2, from R ≤ 500. For a 3.0–3.25 m lane road on the VT row: +0.4 m at R 400–500, +1.3 m at R 100,
  +2.5 m at R 50, +4 m at R 30. It is split over both lanes.
- **Change**: with the 10.5 m width it is moot, so skip it. With norm widths, scale each station's half width by
  +ΔW(R)/2 from the curvature of B10, ramped over the same L_o. `Station.Scale` in `RibbonMesh` could carry it, but it
  must reach the carve and `HeightAt` too.

### B12. Curve geometry and minimum radius (L)

- **Now**: the plan line is Chaikin ×4 (`RoadGraph.cs:98`, `ProfileGrader.cs:113-170`), a quadratic B-spline limit
  with pinned nodes. The ribbon adds stations where the turn is > 10° per sample (`RibbonMesh.cs:1126-1180`). The
  min-radius table is not used anywhere.
- **Norm**: design minimum radii by class (§A6) and clothoid transitions. Real roads are below these values often.
- **Change**: none needed for looks. Chaikin already gives continuous tangents and a stepwise curvature ramp. Use the
  radius only to drive e(R), widening, line type and, optionally, curve warning signs.

### B13. Taper and merge lengths (P4)

- **Now**: merges under 32° are Fallback. Plan §3.5 proposes `MaxMergeTrim` = 60 m.
- **Norm**: wedge lengths 35 m (≤ 60 km/h) and 60 m (> 60 km/h); parallel speed-change lanes have L2 tapers of 15–40 m
  (§A3); left-turn taper 15 / 25 m.
- **Change**: `MaxMergeTrim` 60 m matches the norm's wedge at > 60 km/h. Use 35 m at ≤ 60 km/h. The gore "V" is
  white edge lines meeting at the nose.

### B14. Splitter islands (L, optional)

- **Now**: none, and none are in OSM unless they are mapped as separate ways (which are then dual ways).
- **Norm**: only at national main road junctions and at roundabouts: 10 m long, 1.5–2 m wide, 2–5 m back, R 0.5 ends.
- **Change**: skip. OSM usually maps such islands by splitting the side road into two one-way ways, which the
  cluster phase (P6) will see. Their presence is a hint that the junction is channelised (the centre line becomes a
  solid line before the island at ≥ 60 km/h).

---

## C. Implementation table

```text
# Markings (N302 2015 §3.1 Table 3.1, §2.2, §7)
colour.centre         = yellow   colour.edge = white   colour.oneway_left_edge = yellow   colour.ring_island_line = yellow
width.line            = 0.10 m ; 0.15 m if speed>=60 && lane>=3.25 && paved>=7.5 ; motorway edge (>=90) 0.30
centre.<=50           = varsellinje T  3 on / 1 off   (period 4)
centre.60             = varsellinje    9 on / 3 off   (period 12)
centre.>=70 sight ok  = kjørefeltlinje 3 on / 9 off   (period 12)   sight ok: L_ko 70:230 80:280 90:330 m (eye 1.1, target 0.6)
centre.>=70 short     = varsellinje    9 on / 3 off
centre.min_lane_line  = 50 m (shorter 3/9 pieces dropped)
centre.before_junction= varsellinje over L_s  (50:55 60:70 70:90 80:115 90:175 100:255 m)
centre.none           = paved < 6 m (1-lane), oneway carriageways, roundabout rings, inside uncontrolled/roundabout/signal junctions
sperrelinje           = never <=50; only combined/double; optional in curves; skip for the game
edge.solid            = 2-lane roads; centre >= 0.25 m from asphalt edge; at lane edge
edge.dashed_1lane     = 3 on / 3 off (paved < 6 m); optional at <=50 with kerb + lighting
edge.across_priority_junction = 2 on / 2 off
edge.across_driveway  = unbroken (solid)
edge.uncontrolled/roundabout = follows corner fillet into side road (>= 10 m)
giveway.triangle      = base 0.50, gap 0.50, length 0.60, white, tips to driver, 1.0 m before main edge line, parallel to it
stop.line             = 0.50 m wide (0.25 at signals), 1.0 m before main edge line
crossing.bars         = 0.50 on / 0.50 off, length 3 m (<=50) / 4 m (60), max 10 m

# Cross-section (N100 2019 Table C.3, §C.4, §B.3.2, §B.6, §D.1.3.1)
#   half = lane edge from centre;  sh = paved shoulder outside edge line
trunk/primary 2-lane (H1)   half 3.50 (incl. 0.25 = half of 0.5 FM)  sh 1.00   speed 80
secondary/tertiary (Hø1/2)  half 3.00                                 sh 0.75   speed 80 / 60
unclassified 2-lane (L1)    half 2.75                                 sh 0.50   speed 80/60
unclassified 1-lane, L2     half 1.75 (3.5 m)                         sh 0.50   speed 50–80
residential (urban)         half 2.75–3.0 (5.5–6 m)  or 1.75–2.25 (3.5–4.5 m)   kerb clearance 0.25
living_street               3.5–4.5 m total
link (ramp)                 lane 3.50, right sh 1.5, left sh 0.5
oneway carriageway          lanes × 3.5 (3.25 urban)
crown                       3 % each way on straights (V120 §4.1.1)
current game                half 5.25 / 2.25, sh 1.5  (RoadConstants.cs:14,29-30)

# Corner radii (V121 §1.3 Tables 1.2–1.5, §3.4, §3.11, §3.13; N100 §D.1, §D.1.4.1)
driveway/track/service      R 4 single circle
busy access / trucks        R 9 single
urban residential corner    R 4–6 single  (R 6 = car mode A)
urban bus/collector corner  R 9, 2R-R-3R
rural junction (main road)  2R-R-3R, R = 12: arcs 24 m/17.5°, 12 m/50°, 36 m/22.5° (90° corner; middle arc absorbs other angles)
angle limits                70°–110° preferred; side road straight & near-perpendicular last ~20 m
side road grade             <= 3 % over >= vehicle length; break vs main cross slope <= 5 %; main e <= 6 % in junction

# Tapers (N100 Tables D.1, D.2; V121 Table 3.3)
left-turn taper L2          15 m (50/60), 25 m (70–90); lane >= 3.0 m
right-turn L1/L2/L3         50: 20–60/10/>=35  60: 20–60/20/>=35  80: 100/30/>=35  90: 120/40/>=35
wedge right-turn            35 m (30–60 km/h), 60 m (>60)
passing bay                 +3–3.5 m over >= 30 m
speed-change lanes          width = through lane, shoulder 1.5; >= 100 m between; weaving >= 300 m (200 at <=60)

# Roundabouts (N100 §D.1.2, V121 ch. 4)
outer diameter              mini < 25; 2-lane >= 30; main road >= 40; 4-lane >= 45
circulating width (L / bus / VT) at outer Ø
   Ø25: 5.9/8.0/10.0  Ø30: 5.0/7.0/8.3  Ø35: 4.6/6.2/7.2  Ø40: 4.3/5.6/6.5  Ø45: 4.1/5.2/6.0  Ø50: 3.9/4.8/5.7  Ø60: 3.7/4.4/5.1
truck apron                 1–2 m wide, kerb <= 4 cm, slope 3–4 % (N100)
ring cross slope            <= 3 %
entry                       1 lane, <= 5 m at give-way line, widening 1:10 from splitter island; entry radius from island <= 50 m
exit                        6 m wide (1 circulating lane)
splitter island             >= 10 m long (>= 30 m at high speed), >= 2 m wide at a crossing
entry/exit kerb radii       NOT in N100/V121; (secondary) entry 10–20 m, exit 15–40 m
markings                    no centre line in ring; edge lines round fillets to next exit; give-way triangles parallel to ring; optional yellow island line

# Curves (N100 Tables C.3–C.10, §B.2, §E.3; V120 §2.8, §2.16, §3.1, §4.1)
R_min = V² / (127 (e + f_k)),  e_max 0.08 (0.06 in junctions)
f_k                         40:.249 50:.224 60:.195 70:.182 80:.157 90:.131 100:.108 110:.079
design R_min                H3 800, H5 400, H1 250, Hø1/L1 225, Hø2 125, L2 60, street 40/60/125 (<=40/50/60)
superelevation e(R) %       <=300: 8.0, 350: 7.6, 400: 7.3, 450: 6.9, 500: 6.5, 550: 6.2, 600: 5.8, 700: 5.1, 800: 4.4, 900: 3.7, >=1000: 3.0, crown (±3 %) from R >= 2500
   fit                      e = 8 − 5 (R − 300)/700   for 300 <= R <= 1000
build-up length L_o         = 9.17 · V · e  (b 1.65 m, v_vf 0.05 m/s) → 37/44/59/66 m at 50/60/80/90 km/h, e 8 %
A_min                       sqrt(R_min · L_o); tables: H1 125, Hø1 115, Hø2 75
curve widening (2-lane, total m, VT row)  R20 6.0  R30 4.0  R40 3.0  R50 2.5  R70 1.8  R100 1.3  R125 1.1  R150 0.9  R200 0.7  R250 0.6  R300 0.5  R400–500 0.4
   minus (lane − 3.25) × 2; split equally; only R <= 500
sight radius for varsellinje (B ≈ 5 m): R < L_ko² / 40 → 70:1320  80:1960  90:2720 m
```

## D. Suggested order (if the owner wants it)

1. **B2 + B3**, the markings by speed: line type from speed and sight, widths 0.10/0.15. This is cheap: a speed field,
   one UV and the shader, and `AlongScale` stays. It is the most visible improvement in towns.
2. **B4 + B5**, junction markings: a dashed 2/2 edge line across give-way mouths, a solid edge line past driveways,
   give-way triangles, and the side road's centre line ending at them. This fits P2's UV scheme.
3. **B6**, radii by setting, with P3 (carve the fillets) to allow R = 12 compound corners in the country.
4. **B9**, roundabouts with P5: ring width from §A4, no centre line, entries with give-way lines.
5. **B1**, widths: an owner decision; it affects driving.
6. **B10/B11**, banking and widening: cross-layer (carve, `HeightAt`, car), the largest change. Only if wanted.
