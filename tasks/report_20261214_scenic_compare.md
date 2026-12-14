# Photo vs render: 27 Norwegian scenic views (2026-12-14)

Owner request 2026-12-14: download scenic photos of Norway, render the same views in the game, align and compare them, and
write a short plan of improvements. Everything below comes from run 2 (`~/rally-bake/review/scenic/run2/`). Run 1 used the
same photos with an older pose rule; it is kept for reference. The photos are local reference only: never shipped or
committed, each sheet credits its photo.

## How it works (and how far to trust it)
1. **Photos**: 27 ground-level photos from Wikimedia Commons (8.9 MB, CC BY 2.0/4.0 and CC BY-SA 3.0/4.0), each in
   `~/rally-bake/raw/scenic-refs/<view>/` with `SOURCE.txt` (page, author, licence, camera position and heading, date, camera,
   focal length). One crowded Ørnesvingen photo was replaced after a contact-sheet check (`scenic-refs-rejected/`).
2. **Pose** (`pose.py`): the photo's sky line (dynamic programming over a sky likelihood) is fitted with the camera's DTM
   horizon (Kartverket DTM10, 10 m near, 40 m to 58 km, earth curvature and refraction k = 0.13 as `FarTerrain`), searching
   heading 360°, pitch and FOV (from the EXIF 35 mm focal length when uncropped). The camera is moved off its spot (±100 m,
   then ±250 m) only when that fits far better.
3. **Render** (`Editor/PreviewScenic.cs`): one batch-mode run for all views on the live data path
   (`?drive=…&t=<photo's local time>&w=<clear/partly/overcast>&planes=0&quality=high`): the car is moved to the spot and
   hidden, streaming waits idle, then the frame at the photo's size and FOV plus a magenta "mask" frame (sky, atmosphere,
   fog and post off) for the render's own sky line. 27 views in 14 minutes.
4. **Compare** (`compare.py`, `aggregate.py`): a small residual shift from the sky lines (median 0.4°), regions by DTM ray
   cast (sky, water, near < 300 m, mid 0.3–3 km, far 3–15 km, distant > 15 km); per region Lab mean differences, the same
   with the exposure difference removed (`dL_rel`), Canny edge density, contrast, green and snow fractions; lightness vs
   distance (haze), snow and green lines by height. A sheet per view: photo | render | overlay | ΔE map | regions | numbers.

**Alignment** (checked by eye): **15 usable** (alesund_aksla, aurland_stegastein, bergen_bryggen_winter,
geiranger_ornesvingen, hardangerfjord_oksen, hardangervidda_rv7, hedmarken_fv1752, lyngen_march, naeroydalen_e16,
oppheimsvatnet_may, reine_storvalen, roros_kjerkgata, sorfjord_rv13, trollstigen_road, tromso_winter); **7 partial** — far view
right, near field wrong (atlanterhavsvegen, geiranger_village and lysefjorden where the camera was moved; reine_reinebringen,
ringsaker_farmland, sognefjellet_fv55, trollstigen_platform with a metadata-only pose); **5 failed**
(hardangervidda_skiftesjoen wrong pitch on a flat sky line; naeroyfjorden_boat photo from the ferry, camera in forest;
senja_bergsbotn lookout platform with forest in the game; strynefjellet_july_snow and valdresflye_april ambiguous sky line).

Where the alignment held, terrain shape and distance are **right**: median sky-line error 0.37° render vs photo and 0.15°
render vs DTM over 17 views. The terrain is not the problem.

Limits: Commons headings are often wrong (11 views differ > 60° from the fit; where the description names a direction the
fit agrees). Phone photos are auto-exposed / HDR, so part of the exposure gap is the camera. An EXIF time in the camera's
home time zone shifts the sun (lyngen_march may be one). Colour classes are simple Lab thresholds (snow/green fractions are
indicative). Game objects at viewpoints can block the view (senja, geiranger_village).

## Top 10 improvements (ranked by views affected × severity)
| # | Finding (evidence) | Likely cause | Plan | Effort |
|---|---|---|---|---|
| 1 | **Overcast and low-sun scenes far too dark**: lightness −37 to −58 L in naeroydalen_e16 (overcast), oppheimsvatnet_may, roros_kjerkgata, hardangervidda_rv7, tromso_winter, geiranger_village, trollstigen_platform, naeroyfjorden_boat, strynefjellet_july_snow; clear midday views within ±8 (oksen +6, sorfjord +8, reine +7). | `Presentation/SkyAndTime.cs` exposure assumes sunlight; overcast sky light and dusk / polar-twilight ambient too low; no adaptation. | Exposure target by weather and sun height (clamped eye adaptation or +1.5…+2.5 EV for overcast and twilight), raise the overcast ambient/sky term; re-run the 9 views until dL within ±10. | M (2–3 d) |
| 2 | **Mountainsides 0.3–15 km have no surface detail**: mid-band edge density 0.03 vs 0.35 (trollstigen_road), 0.004 vs 0.29 (oksen), 0.016 vs 0.34 (ornesvingen), 0.025 vs 0.32 (naeroydalen); < 0.6× the photo in 21 of 24 views. | Far terrain coloured only by height/slope/latitude at 163.84 m; past the trees' 900 m draw distance the clipmap has only splat colour; no macro normal or relief shading. | Relief shading from the DTM (cavity darkening, ridge lightening, slope streaks on steep rock, both clipmaps) and a canopy texture for SR16 forest beyond tree range. | M–L (4–6 d) |
| 3 | **Clear sky pale cyan, not blue**: sky b* +12…+41 vs photo (oksen +41, sorfjord +31, skiftesjoen +31, senja +32, storvalen +26, bergen +20, hedmarken +16, ringsaker +15, lysefjorden +12); half the photo's contrast. | Rayleigh / ozone / multi-scattering balance in `AtmosphereLuts` / the atmosphere pass and sky material, after tonemapping and the split-tone grade. | Tune zenith colour and saturation against these photos (Δb within ±8), then check dusk and night unchanged (`-previewTimes`). | S–M (1–2 d) |
| 4 | **White fog on fjords and caps peaks in clear weather**: a white band hides the far shore in sorfjord_rv13 (May 10:41, clear; far dL_rel +12), also hardangerfjord_oksen, reine_reinebringen, aurland_stegastein. | `Core/GroundFog.cs` fires on clear calm spring mornings; slope mist (`AirLook`) adds. | Rarer, patchier fjord fog (seeded probability), cap height and density, never over the far shore at noon; `&fog=0` for review runs. | S (1 d) |
| 5 | **Sea pale, flat and patchy** with blocky light rectangles (reine_reinebringen, aurland_stegastein); water 0.47× photo contrast, 0.38× edges; grey where photos are deep blue-green. | Probably terrain / far-terrain colour at sea level where a tile has no water polygon, or the shore band in `Water.shader`; weak sky reflection. | Debug colour per surface to see what is drawn; fill the sea from the coastline / far-tile sea mask; depth colour, Fresnel sky reflection, small-wave normals. | M (2–4 d) |
| 6 | **Bare rock and alpine heath drawn as lush grass**: green fraction 0.95 vs 0.02 near, 0.74 vs 0.01 mid at trollstigen_road (~850 m, 62.4°N); sorfjord 0.84 vs 0.32; lysefjorden granite 0.46 vs 0.24; reine 1.0 vs 0. | Open land defaults to grass; `LandcoverSplat.TreeLine` ignores the coast (real tree line ~500–700 m); no bare rock / heath class. | A rock / heath / scree class (AR50 "åpen fastmark" or N50 — AR5 is restricted, see the data-sources plan), slope and height above a coast-corrected tree line; grey-green heath and rock on steep ground. | M–L (3–5 d) |
| 7 | **Summer birch / broadleaf slopes dark and dull**: green 0.86 vs 0.04 (aurland near), 0.81 vs 0.11 (naeroydalen), 0.67 vs 0.05 (naeroyfjorden mid), 0.72 vs 0.30 (ornesvingen), 0.70 vs 0.22 (alesund), 0.69 vs 0.19 (rv7), 0.56 vs 0.01 (sognefjellet). Partly item 1. | Forest ground and far forest coloured like dark conifer canopy; SR16 deciduous share does not lighten / green the slope; birch foliage too dark at distance. | After item 1: canopy colour from the SR16 species mix (birch / broadleaf lighter yellow-green, spruce darker); check summer and autumn hue in `TreeTextures` / impostors. | S–M (1–2 d) |
| 8 | **Early-summer snow missing on western mountains**: snow 0.18 vs 0 at sognefjellet (8 July, ~1400 m), 0.25 vs 0 at strynefjellet (2 July), 0.25 vs 0 at lyngen (March, mid); where drawn, a flat sheet (sorfjord, sognefjellet). | `Core/SnowLine.cs` is one smooth line by date and latitude, no maritime, aspect or hollow term. | Residual snow patches by winter accumulation (lower in the west), north aspect and hollows; snow banks along mountain roads in June–July; edges broken by curvature and rock. | M (2–3 d) |
| 9 | **Foreground wrong for the region**: tall verge grass where photos show rock, heath or short grass (trollstigen_road, sorfjord_rv13, hardangervidda_rv7); spruce in birch country (lyngen_march, senja_bergsbotn); trees covering lookouts (senja, geiranger_village). | One tall-grass verge band; species from SR16 without a northern / coastal birch-only rule; nothing keeps OSM `tourism=viewpoint` clear. | Shorter verges above the tree line and on rock; species by bioclimatic section (Troms / Finnmark coast birch only unless SR16 says spruce); keep viewpoints and platforms free of scatter. | S–M (1–2 d) |
| 10 | **Towns grey, winter snow in the wrong place**: Røros' painted houses as grey boxes (mid dL_rel +17, very low chroma); Bryggen's gables generic; Bergen 10 January: hillside solid white, street bare (photo: dark forested hill, snow banks by the street). | `HouseStyles` regional palette; snow not thinned under forest / on steep ground; no ploughed banks in streets. | Røros and Bryggen palettes; thin snow under forest and on steep ground; ploughed snow banks in towns. | S–M (1–2 d) |

Not an issue: sky-line geometry (terrain shape and distance) within ~0.4° wherever the pose held.

## Re-running it (track progress)
Tools in `~/rally-bake/review/scenic/tools/`. Re-render the same 27 poses and compare with run 2:
```
POSES_FROM=~/rally-bake/review/scenic/run2 BASE_RUN=~/rally-bake/review/scenic/run2 \
  bash ~/rally-bake/review/scenic/tools/run.sh ~/rally-bake/review/scenic/run3
```
It copies the poses, renders under `flock ~/rally-bake/unity.lock` (`SCENIC_PROJ=<a Unity clone>` if the scratch clone is
gone), then writes `run3/sheets/*.jpg`, `run3/index.html`, `run3/summary.csv` and `run3/aggregate.md` with run 2 as a
baseline column. Without `POSES_FROM` the poses are re-fitted from the photos (~15 min, DTM10 crops cached in
`~/rally-bake/work/scenic/dem`). New views: edit `picks.tsv` and run `fetch_photos.py` after asking the owner. Render ~14 min.

## Sheet index (`~/rally-bake/review/scenic/run2/sheets/<view>.jpg`, all in `run2/index.html`)
| view | date, time | pose | use |
|---|---|---|---|
| alesund_aksla | 2025-07-28 15:25 | metadata | usable |
| atlanterhavsvegen | 2025-07-26 20:47 | fair, moved 250 m | partial |
| aurland_stegastein | 2022-07-08 12:07 | fair | usable |
| bergen_bryggen_winter | 2025-01-10 12:11 | fair | usable |
| geiranger_ornesvingen | 2013-06-16 11:42 | fair | usable |
| geiranger_village | 2025-07-17 22:22 | fair, moved 350 m | partial |
| hardangerfjord_oksen | 2026-05-01 10:29 | good | usable |
| hardangervidda_rv7 | 2020-07-31 18:27 | good | usable |
| hardangervidda_skiftesjoen | 2026-08-25 12:49 | fair (wrong pitch) | failed |
| hedmarken_fv1752 | 2020-07-31 12:13 | metadata | usable |
| lyngen_march | 2012-03-06 16:47 | fair | usable |
| lysefjorden_preikestolen | 2019-07-25 17:26 | fair, moved 140 m | partial |
| naeroydalen_e16 | 2020-08-04 12:48 | fair | usable |
| naeroyfjorden_boat | 2019-08-11 15:49 | metadata | failed |
| oppheimsvatnet_may | 2025-05-03 17:20 | fair | usable |
| reine_reinebringen | 2023-06-06 15:31 | metadata | partial |
| reine_storvalen | 2025-07-21 18:14 | fair | usable |
| ringsaker_farmland | 2024-08-01 19:55 | fair | partial |
| roros_kjerkgata | 2023-07-15 13:02 | metadata | usable |
| senja_bergsbotn | 2011-07-09 10:49 | fair | failed |
| sognefjellet_fv55 | 2022-07-08 16:54 | metadata | partial |
| sorfjord_rv13 | 2025-05-04 10:41 | fair | usable |
| strynefjellet_july_snow | 2015-07-02 10:09 | poor | failed |
| trollstigen_platform | 2014-08-14 14:54 | metadata | partial |
| trollstigen_road | 2025-08-31 13:07 | good | usable |
| tromso_winter | 2026-01-22 10:00 | metadata | usable |
| valdresflye_april | 2023-04-05 12:46 | poor | failed |
