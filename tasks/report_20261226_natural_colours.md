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
4. **The ACES curve is not the hue's cause** (shift under 1°), but it takes 5–14 L off dark greens and adds 3–5 chroma.

Not proven: the plant spectra are typical published shapes typed in, not measured in Norway; photos are white-balanced and graded by phones (their hue
agrees between eight photographers' pictures within about ±6°).
