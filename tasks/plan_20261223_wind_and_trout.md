# Plan 2026-12-23: wind on water and trees, and trout in the lakes

Owner (2026-12-23): "Mountain lakes should have the odd trout jumping now and then. Also wind conditions should be simulated, leafs moving when
wind and lakes wavy also. When no wind lakes are shiny blank, and trees still."
Kept from before (owner 2026-12-22): "it looks like the fjords are frozen": the sea never looks like ice or one wide mirror.

Skills: build-norwegian-weather, create-driving-vfx, optimize-web-frame-time, design-driving-hud, keep-game-changelog, test-driving-game.
No downloads, no new data source.

## Found first
- `Rally/Water` named a ripple normal map no material had (Unity's flat `bump`): every lake, river and fjord was a plane mirror.
- `WindField.Strength` never went under 0.15 and the wind was clamped to at least 1 m/s: trees swayed in a dead calm.
- The gust field's place was speed × time: any change of the wind moved the whole field by hundreds of metres; the flags' wave had the same fault.
- Every fixed weather choice had one wind for all places and hours (2–5 m/s).

## Built
1. [x] One wind: `Core/WindModel` (mean from place, height over the tree line, coast, hour, date, sky; lulls over minutes), MET's on a LIVE forecast; WIND: AUTO / CALM /
   BREEZE / STRONG (quick WEATHER bar's second row, SETTINGS row, `rally.wind`, `&wind=`, the room's sky `wi`); debug window line.
2. [x] Water by wind (`Water.shader`, `World/WaterRipples`, `Water.SizeM`): mirror, cat's paws, ripples, small waves, whitecaps; lake size and lee.
3. [x] Trees, verges, flags still in a calm; leaves, then branches, then trunks (`Foliage.hlsl`); boats rock with the wind.
4. [x] Trout (`World/Trout`, `GameController.Trout`): rises with rings (water shader), one in six a leap with a splash.

## Review (2026-12-23)
- EditMode suite: 1831 passed, 0 failed, 3 skipped (as before); after carrying the work over to 35d17d4 (new birds, lake snow) 1836 / 0 / 3. New: `WindModelTests` 5, `TroutTests` 6, five in `WindAndGrassTests`; link and room tests extended.
- The model's wind (four years of days, unit test output): clear July nights in Gudbrandsdalen 0.7 m/s, calm (under 1) 79 % of the time; afternoons 3.0;
  overcast October valley 2.4, coast 5.3, fell 5.5 (highest 5.7 / 13 / 15); rain in the valley 4.3; fog 0.7.
- Pictures (`-previewWind`, editor, 0.2 / 2 / 5 / 12 m/s): Vangsmjøse by day, at 22:00 and overcast, a tarn with trees at Vang, Bygdin, the Hardanger fjord at Utne in July
  and January, Eidfjord. In a calm the outline of the trees against the sky did not change in half a second; what still changes in the crowns is the edge of
  their shadows as the sun moves (as before this work). From 2 m/s the leaves flutter, at 12 the whole crowns move.
- A leap frame by frame (50 ms): out nose first, over at the top, on its side into the water, 0.7 s; drops and rings at both ends.
- HUD: the WEATHER bar with the WIND row at 1280×800, two phone portraits and a landscape; the red X inside.
- Shaders compiled for GLES 3.0 (WebGL 2) and WebGPU: Water (12 textures), Tree, Verge, Flagpole.
- Frame cost, water-filled views of Vangsmjøse at 1920×1080, all on, GTX 1060, editor, new / old water shader in turn (new, old, old, new; other work on the machine):
  calm 20.3 / 20.7 ms, light air 20.5 / 20.3, breeze 20.7 / 20.5, strong 19.5 / 19.8; from 14 m up the same within 0.4. The old water is a copy of the base's shader.
- Browser (headless Chrome on the GPU, `&qsweep`, the whole build against the base c974d64, base / new / new / base): WebGL 2 at Vang median 26, 20, 20, 25 ms; WebGPU at the
  Atlantic road 14 and 13 ms (one pair). Read it as "not worse": other jobs ran beside it. WebGL 2 pictures: calm and strong from the WIND row, a frozen lake as before.
- That web build is from 16:48 UTC; after it only `Water.shader` changed (the colour and light of the mirrored land). The final shader ran in the editor and compiles for both web targets, but was not in a
  browser. WebGPU was timed, not seen (headless Chrome gives blank pictures of it). Not tried: a phone, a friends room with two browsers, a LIVE forecast, a drive waiting for a trout (the pictures place one).
- The mirror shows plain land, woods, snow and mountains; not houses, boats, roads or single trees.
- Not done: sound of wind or splash; breaking waves on the shore; moving geometry on lakes.
