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

## Open point, 2026-12-27: speed signs in tunnels that name another limit than the game

The signs registered in tunnels are drawn since 2026-12-27. Of the 730 speed signs (362, 366) in them that could be compared, and some zone signs, 226 name another limit than the zone the game holds there (NVDB 105 in the
bundle rel11-data, asked 20 m past the sign as the player's display asks). In the game such a sign shows the game's limit (`TubeSpeedPlates`; owner told: a sign in a tunnel matches the display).
To find out: is the sign or the zone wrong? If the zones are, the limits are at fault on the display, for the cameras and for traffic too. Not checked against anything yet; nothing was fetched.

- **65 at places with several limits registered within 6 m** (Lørentunnelen has 50, 60, 70 and 80 at one point): variable signs, each step registered. No fault, I think.
- **161 where only one limit is registered**: these are the ones to look at. 60 against 80 is the most common (30), then 50 against 80 (27), 30 against 80 (18), 30 against 70 (17). A 30 in a tunnel with 70 or 80 looks like
  roadworks or a variable sign too; 60 and 50 against 80 may be real (a limit lowered inside the tunnel that the zone does not have), or old signs.
- First step: the zone's own dates and the tunnel's variable limit in NVDB for the ten tunnels with the most signs below; a download, so the owner's yes first.

### Only one limit registered (161)

| tunnel | on the sign > in the game (signs) | first at | plates (NVDB 96) |
|---|---|---|---|
| Tåsentunnelen løp mot Smestad | 30 > 70 (6), 40 > 70 (1) | 59.95346, 10.75619 | 1014931291 1014929812 1014771498 1014770922 1014720768 1014719476 1014711929 |
| Storehaugtunnelen | 50 > 80 (4), 70 > 80 (2) | 61.00688, 6.53939 | 1025159521 1025159896 1025159880 1025159808 1025159370 1025159453 |
| Bragernestunnelen (Rundkjøring - Brakerøya) | 50 > 70 (2), 70 > 50 (2) | 59.74898, 10.19059 | 1021155971 1021155759 1021155750 1021155726 |
| Karmøytunnelen, Mjåsund løp | 60 > 80 (4) | 59.31316, 5.36621 | 485495620 485495616 485495533 485495531 |
| Opera Ekeberg hovedløp mot Sentrum | 30 > 70 (3), 40 > 70 (1) | 59.90027, 10.77398 | 1014923366 1014768454 1007351006 1014922965 |
| Stordalstunnelen | 50 > 70 (2), 70 > 80 (2) | 62.41808, 6.94990 | 80609485 80609479 80609456 80609447 |
| Eiganestunnelen hovedløp mot Stavanger | 30 > 80 (2), 40 > 80 (1) | 58.96940, 5.71504 | 592569963 529373719 79634175 |
| Elgskauåstunnelen hovedløp | 60 > 80 (3) | 59.72306, 10.44637 | 919447517 919447494 919447493 |
| Hesjedalstunnelen | 50 > 80 (1), 70 > 80 (2) | 60.70107, 5.76902 | 271185655 271185653 271185643 |
| Knappetunnelen mot Bergen | 30 > 80 (3) | 60.33331, 5.26405 | 1027405661 1027405098 1027405091 |
| Lørentunnelen løp mot Ryen | 30 > 70 (3) | 59.93517, 10.79168 | 1022443383 1014948865 1022443410 |
| Sentrumstangenten | 30 > 70 (2), 50 > 70 (1) | 69.65068, 18.94522 | 1022450486 1022450484 275199906 |
| Tyssedaltunnelen hovedløp | 50 > 80 (3) | 60.11282, 6.56018 | 255878566 255878563 255878555 |
| Vallaviktunnelen | 60 > 80 (3) | 60.48501, 6.82250 | 644044318 644044316 644044314 |
| Vangstunnelen hovedløp | 30 > 80 (1), 50 > 80 (2) | 60.62884, 6.40203 | 530261678 480891587 1016505288 |
| Amlatunnelen | 70 > 80 (2) | 61.16584, 7.33332 | 79122948 79122946 |
| Bakkatunnelen | 50 > 80 (2) | 60.88718, 6.84401 | 401619292 276258295 |
| Butunnelen | 60 > 80 (2) | 60.46495, 6.82363 | 633839727 633839725 |
| Byfjordtunnelen hovedløp | 40 > 80 (2) | 59.02322, 5.61361 | 1015021056 1013968621 |
| Damsgårdtunnelen rampe vest | 50 > 60 (2) | 60.38242, 5.31402 | 547854915 82504254 |
| Damsgårdtunnelen rampe øst | 30 > 60 (1), 50 > 60 (1) | 60.38132, 5.31256 | 1027523095 1027359224 |
| Dyrkorntunnelen | 50 > 80 (2) | 62.42487, 6.94445 | 80666072 80666070 |
| Finnøytunnelen | 60 > 80 (2) | 59.11847, 5.79712 | 249816450 249816447 |
| Fløyfjellstunnelen Sør | 30 > 80 (2) | 60.38984, 5.34088 | 1027221742 1027221727 |
| Folgefonntunnelen | 60 > 80 (2) | 60.09229, 6.51960 | 82392370 82392361 |
| Frafjordtunnelen | 40 > 80 (1), 50 > 80 (1) | 58.83745, 6.28216 | 1022280273 1022280325 |
| Frøyatunnelen | 30 > 80 (1), 50 > 80 (1) | 63.69570, 8.80932 | 1014001184 1013985070 |
| Hamborgstrømtunnelen (Rosenkranztgt - rundkjøring) | 40 > 60 (2) | 59.74865, 10.18393 | 748835307 748835292 |
| Hamnøytunnelen hovedløp | 50 > 80 (2) | 67.95132, 13.13602 | 489813310 489813309 |
| Karmøytunnelen, Håvik løp | 60 > 80 (2) | 59.31460, 5.35924 | 485495700 485495697 |
| Krakeviktunnelen | 60 > 80 (2) | 61.87248, 5.30368 | 79050832 79050829 |
| Leiratunnelen | 50 > 80 (2) | 62.11155, 6.56497 | 317127592 317127591 |
| Masfjordtunnelen | 50 > 80 (2) | 60.87016, 5.58903 | 1011010192 1011010191 |
| Matrebergtunnelen hovedløp | 60 > 80 (2) | 60.87918, 5.58307 | 1015277568 1015277563 |
| Midttun Miljøtunnelen | 70 > 50 (2) | 60.31480, 5.35720 | 551731425 82354604 |
| Modalentunnelen | 70 > 80 (2) | 60.78608, 5.83762 | 271185921 271185918 |
| Natvall miljøtunnel nordgående | 30 > 110 (2) | 59.15217, 10.18168 | 1017722690 1017721899 |
| Naustbukttunnelen | 50 > 80 (2) | 61.30186, 7.79373 | 271545513 271545510 |
| Nishammartunnelen mot Otterstein | 60 > 80 (2) | 61.37264, 5.40454 | 1025154894 1025154821 |
| Nordkapptunnelen hovedløp | 60 > 80 (2) | 70.89502, 25.67864 | 92710492 92710488 |
| Okslatunnelen hovedløp | 70 > 80 (2) | 60.12176, 6.55838 | 82449292 82449286 |
| Opera Bjørvika hovedløp mot Drammen | 30 > 50 (1), 30 > 70 (1) | 59.90391, 10.75786 | 1015255598 1014934096 |
| Påkjøring Hannevika | 60 > 70 (2) | 58.13460, 7.95945 | 364633510 364633509 |
| Råtunnelen løp mot Bergen | 30 > 80 (2) | 60.29740, 5.31793 | 1027702566 1021014698 |
| Rælingstunnelen løp mot Lillestrøm | 30 > 80 (2) | 59.94281, 11.02647 | 882096179 882073318 |
| Skansentunnelen hovedløp | 30 > 60 (2) | 63.43137, 10.37362 | 567273989 567273987 |
| Stavenestunnelen hovedløp | 70 > 80 (2) | 60.45523, 5.67251 | 571568082 571568080 |
| Strømsåstunnelen hovedløp | 50 > 70 (2) | 59.72864, 10.21580 | 1019779645 1019779632 |
| Tåsentunnelen løp mot Sinsen | 40 > 70 (2) | 59.95246, 10.74933 | 1014910373 1014709410 |
| Vågsbygdporten vestgående | 70 > 50 (1), 70 > 60 (1) | 58.13497, 7.95960 | 591324512 591324544 |
| Atlanterhavstunnelen | 50 > 80 (1) | 63.12604, 7.72100 | 237508089 |
| Blindheimstunnelen hovedløp | 50 > 70 (1) | 62.44760, 6.35772 | 813320761 |
| Blåkollen tunnel rampe fra Oslo | 90 > 60 (1) | 59.93647, 10.99233 | 1019733650 |
| Eiganestunnelen hovedløp mot Bergen | 30 > 80 (1) | 58.96937, 5.71587 | 529373714 |
| Eiganestunnelen pårampe mot Bergen | 40 > 60 (1) | 58.96697, 5.72394 | 592569651 |
| Espatunnelen løp mot Hamar | 50 > 110 (1) | 60.57532, 11.27084 | 88548451 |
| Hagaåstunnelen | 60 > 80 (1) | 60.38017, 5.78293 | 963877180 |
| Haukelandtunnelen | 30 > 40 (1) | 60.37506, 5.35910 | 1027631397 |
| Hundvågtunnelen avrampe mot Buøy | 30 > 80 (1) | 58.98866, 5.73278 | 920230350 |
| Hundvågtunnelen hovedløp mot Stavanger | 30 > 80 (1) | 58.97698, 5.74357 | 1014233448 |
| Kobbskartunnelen hovedløp | 70 > 80 (1) | 67.68860, 15.84686 | 271191675 |
| Kolltveittunnelen | 50 > 70 (1) | 60.34963, 5.09612 | 234419973 |
| Kongsbergtunnelen løp mot Drammen | 30 > 90 (1) | 59.65951, 9.67552 | 1006188038 |
| Kulvert Verksallmen. | 30 > 50 (1) | 58.97016, 5.74787 | 914780634 |
| Langfosstunnelen hovedløp | 50 > 80 (1) | 59.84381, 6.33280 | 267884815 |
| Middagsfjelltunnelen hovedløp | 70 > 80 (1) | 67.59640, 15.94156 | 271191798 |
| Nygårdtunnelen rampe vest | 50 > 60 (1) | 60.38553, 5.31989 | 578482385 |
| Opera Bjørvika avrampe fra Stockholm til Børsen | 40 > 70 (1) | 59.90699, 10.74536 | 1009484513 |
| Opera Festning pårampe fra Dr. Mauds gt til Stockholm | 30 > 50 (1) | 59.91170, 10.72664 | 1014755529 |
| Opera Svartdal løp til Ekebergtunnelen | 40 > 70 (1) | 59.90040, 10.79505 | 1014763430 |
| Opera Svartdal løp til Ryen | 30 > 70 (1) | 59.90084, 10.78574 | 1007350945 |
| Opera Svartdal pårampe fra Ekebergtun. til Ryen | 30 > 70 (1) | 59.90128, 10.78298 | 1007350954 |
| Opera Svartdal pårampe fra Lodalen til Ryen | 70 > 50 (1) | 59.90229, 10.78237 | 965058592 |
| Ryfylketunnelen hovedløp mot Røldal | 30 > 80 (1) | 59.05530, 5.91912 | 1018112047 |
| Ryfylketunnelen hovedløp mot Stavanger | 30 > 80 (1) | 59.05541, 5.91923 | 1018112044 |
| Skardalstunnelen hovedløp | 60 > 80 (1) | 69.51344, 20.64660 | 91692405 |
| Skrøotunnelen | 60 > 80 (1) | 62.76829, 8.32110 | 957889939 |
| Stanatunnelen hovedløp | 50 > 80 (1) | 60.13657, 6.56555 | 82449175 |
| Strindheimtunnelen mot Stjørdal | 60 > 50 (1) | 63.43709, 10.41695 | 573107128 |
| Sætretunnelen hovedløp | 70 > 50 (1) | 60.45782, 5.43337 | 1018100492 |
| Søgnetunnelen, løp mot Mandal | 30 > 110 (1) | 58.10278, 7.76152 | 788318605 |
| Teleplanlokket løp fra Fornebu | 60 > 80 (1) | 59.90862, 10.62800 | 84057932 |
| Vassumtunnelen løp mot Drammen | 70 > 60 (1) | 59.70790, 10.73493 | 816857038 |
| Vågsbygdporten østgående | 50 > 70 (1) | 58.13962, 7.96473 | 376544834 |
| Åstunnelen - Nordgående | 60 > 110 (1) | 63.61055, 11.06552 | 211511418 |

### Several limits at the place (65)

| tunnel | on the sign > in the game (signs) | first at | plates (NVDB 96) |
|---|---|---|---|
| Lørentunnelen løp mot Smestad | 50 > 70 (7), 60 > 70 (8), 80 > 70 (8) | 59.93549, 10.79132 | 578637876 578637874 578637873 578637872 578637870 578637869 578637845 578637843 578637842 578637840 578637838 578637837 578637830 578637828 578637798 578637794 578637791 578637797 578637795 578637790 578637835 578637833 578637832 |
| Lørentunnelen løp mot Ryen | 50 > 70 (4), 60 > 70 (4), 80 > 70 (4) | 59.93441, 10.79509 | 578637866 578637864 578637863 578637862 578637860 578637859 578637820 578637819 578637817 578637825 578637824 578637818 |
| Langnestunnelen | 50 > 70 (4), 70 > 50 (4) | 69.65835, 18.94688 | 163604524 163604523 163604519 163604518 163604769 163604768 163604764 163604763 |
| Honningsvågtunnelen hovedløp | 60 > 70 (2), 70 > 60 (2) | 70.97851, 25.83026 | 92847811 92722249 92847809 92722248 |
| Håratunnelen hovedløp | 60 > 70 (2), 70 > 60 (2) | 59.82599, 6.73415 | 255877748 255877747 255877745 255877744 |
| Oppljostunnelen hovedløp | 50 > 70 (2), 70 > 50 (2) | 62.00257, 7.37327 | 1018009868 601301176 1018009867 601301178 |
| Sentrumstangenten | 50 > 70 (2), 70 > 50 (1) | 69.65591, 18.94970 | 91533025 91533027 91533023 |
| Austadtunnelen hovedløp | 70 > 80 (1), 80 > 70 (1) | 58.30083, 6.67979 | 619202839 619202838 |
| Damsgårdtunnelen øst | 30 > 80 (1), 50 > 70 (1) | 60.38086, 5.30223 | 218550400 218550397 |
| Flekkerøytunnelen | 50 > 70 (1), 70 > 50 (1) | 58.09402, 7.97169 | 1024507550 1024507554 |
| Opera Festning hovedløp mot Stockholm | 50 > 70 (1) | 59.90654, 10.74262 | 1012959298 |
