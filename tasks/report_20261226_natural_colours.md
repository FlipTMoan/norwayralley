# Why the greens looked wrong, and what they are now (2026-12-26)

Owner: "Color of grass etc needs to be more natural." Plan: `tasks/plan_20261226_natural_look.md` (A, N2, N5).

## The cause
Measured before any number was changed; display colours as CIELab lightness L, chroma C and hue h (90 = yellow, 120 = grass green, 160 = teal).

| Where | Game before (computed: sun and sky of a clear day, tone curve, grade) | Photos (the 27 scenic references, same materials) |
|---|---|---|
| Meadow, verge ground | L 33, C 21, h 141 | verge in July: h 113–114, C 26–30, L 45–50; verge in May h 106; fields h 112–119 (overcast, lush: 130), C 24–30 |
| Field | L 40, C 19, h 142 | as above |
| Verge blades and leaves | L 50, C 57, h 130 | as above |
| Birch canopy | far h 159, C 18; near h 128, C 43 | h 111–118, C 18–35 |
| Spruce | near h 156, far h 163 | (hazy) h 123 |
| Mountain heath | h 119 in every month | July h 108; end of August h 72–83 (rust and straw) |

1. **The satellite's bands were read as screen colours.** The calibration of 14 Dec set the ground to Sentinel-2's red, green and blue as if they were
   linear sRGB. They are 665, 560 and 490 nm: 665 nm is where chlorophyll absorbs most, and sRGB's red is seen mostly at 600–620 nm; 490 nm is greener than
   sRGB's blue. For typical plant spectra (CIE 1931, D65) the red is 1.3–1.6 × too low and the blue 1.4–1.5 × too high (soil: right red, blue 1.35 × too high).
   That is the blue gain of 2.0–2.2 and the grey-teal grass. Converted, grass has red 0.92 and blue 0.29 of its green: the photos' hue, found independently.
2. **The plants on that ground had the opposite error**: verge and leaf pictures painted by eye with twice the chroma of a real verge. Grey-teal lawn under
   emerald tufts: neither natural, and they never met.
3. **The grade adds to it**: the split toning's blue shadows turn dark greens another 5–16° towards teal (dark canopies most).
4. **The ACES curve is not the hue's cause** (shift under 1°), but it takes 5–14 L off dark greens and adds 3–5 chroma. URP's Neutral curve was tried in pictures: right
   brightness, but flat and hazy; kept ACES.
5. **The land was exposed too dark by day**: against photos of the same materials in the same light grass, asphalt and heath were 15–25 L too dark, the sky was right.
6. **The ground was darker than the plants on it**, also in full sun, for three reasons: the terrain was lit as a flat matt board (plain cosine) and the plants with a wrapped one (at a sun
   40° up 0.64 against 0.78, on a slope turned away 0 against 0.2); the blades were painted 1.7 × brighter than the layer under them; and the layer's brightness came from a satellite
   that looks straight down on the soil and shade between the blades, while a driver looks along the grass and sees its lit sides.

Not proven: the plant spectra are typical published shapes typed in, not measured in Norway; photos are white-balanced and graded by phones (the hues of
sunlit summer grass and birch lie between 106 and 119° in all of them; a lush field under cloud has 130°).

## What was done
- Ground layers: `GroundTextures.Gain`; means (linear) grass 0.072/0.086/0.026, field 0.084/0.114/0.033, birch floor 0.080/0.093/0.027, conifer floor 0.071/0.075/0.022, bog 0.089/0.076/0.042,
  heath a third brighter. Far canopies conifer 0.034/0.044/0.019, birch 0.060/0.077/0.026. Rock, snow and gravel unchanged. The brightness is the calibration's of 14 Dec; only the hue moved.
- Verge pictures (`VergeTextures.Natural`), leaves and needles (`VegetationRenderer.LeafGain`) to the same greens, juniper and willow grey-green as before.
- The ground is lit as a sward (`RallySwardSun`, `RallySwardGraze` in `LeafSeason.hlsl`): the plants' own wrapped cosine, and up to 45 % brighter seen along the ground, 0 from above.
- Variation: fresh greens in June and July, most on the coast and in the north (`_GrassFresh`), drier inland and in August, rust on heath and bog from late August, fields from plot to plot, blades from plant to plant.
- Daylight 0.6 stop up for the land, sky and haze held.

## Split toning: left alone (the coordinator asked what it does)
Taken off the finished pictures by calculation (`naturelook-runs/work/splittest.py`), at the new brightness:

| | now | without it |
|---|---|---|
| Lawn, noon | h 112 | h 109 |
| Lawn, dusk (nearly black) | h 142 | h 130 |
| Asphalt, noon | neutral (C 0.7) | slightly brown (C 2.3) |
| Road, dusk | blue-grey, C 6.2 | greyer, C 3.3 |
| Snow in low sun | C 4.3 warm | C 3.1 |
| Snow in shade, winter road | C 2.7–3.7 | C 3.5–4.5 |
| Sky | – | no visible change |

It costs grass 3° of hue by day and gives neutral asphalt and a blue dusk in return: not worth a change now that the land is brighter.
