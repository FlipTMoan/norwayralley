# Scenery improvement plan (2026-12-11)

Owner's request: "Current image from game with a suggested rendering improvement. make a plan to improve the scenery."
Reference: owner's in-game screenshot vs a painted/AI target of the same view (a street by a lake, red barn, white wooden houses, mountains).

## What the target has that the game lacks (ranked by visual weight)

| # | Gap | In the game today | In the target |
|---|-----|-------------------|---------------|
| 1 | Light and atmosphere | flat light, black shade (bug), plain sky, no depth | warm low sun, soft sky light in shade, clouds, mist on slopes, blue haze on far hills |
| 2 | Horizon | town ends in a flat skyline | snow-capped mountains and fjord beyond |
| 3 | Water | flat blue slab with a hard, straight edge on brown ground | reflective lake, rocky shore, wet dark rim, reeds |
| 4 | Houses | flat coloured boxes, painted-on windows, no eaves | vertical wooden cladding, white trim, framed and mullioned windows, roof overhang, slate/metal roofs, weathering |
| 5 | Road | uniform asphalt, crisp lines | worn and patched asphalt, cracks, wet patches, dashed centre line, gravel shoulder with stones, red/orange snow poles (brøytestikker) |
| 6 | Ground and verges | uniform brown/green fields, cross-card grass | meadow with tussocks, rocks, mixed grass heights, flower clusters |
| 7 | Trees | round blobs and identical cones | mixed spruce, pine and birch with varied shapes |
| 8 | Colour grading | neutral, slightly grey | filmic tonemap, gentle warm/cool split, a little bloom |

## Already in progress or queued (the current batch, not yet published)

- Black shadows / missing sky light: fix in progress (ambient probe, SSAO retune). Biggest single gain for #1.
- Far terrain to ~60 km (Rondane), seasonal snow line, glaciers: done, needs the map-data bake. Covers #2.
- Ground fog over lakes and valleys: in progress. Part of #1.
- Varied verge bushes and saplings (no more 4-card stars), winter trees with snow: in progress. Part of #6/#7.
- Queued after the batch: Hillaire sky + aerial perspective (blue haze, warm low sun), better snow lighting (`tasks/research_terrain_webgpu_20261211.md`). Covers #1.

## New work, in phases (after the current batch ships)

### Phase A: light, sky and grade (largest effect, all screen-wide)
- [x] Hillaire atmosphere and aerial perspective (queued; see research report).
- [x] Clouds: a cheap 2D cloud layer driven by the MET forecast cloud cover, with cloud shadows sweeping the ground (one noise texture, no volumetrics). Low mist bands on mountain slopes in humid weather (ties into ground fog).
- [x] Colour grade: URP ACES/Neutral tonemap check, a small warm-highlight / cool-shadow split, mild bloom on sun-lit water and snow; per time of day from SkyAndTime. Verify against the black-shadow fix so shade stays readable.

### Phase B: water and shores
- [ ] Shore blend: wet dark band and gravel/rock rim where water meets land (distance to water edge in the terrain shader; the water polygons already exist), so lakes stop ending in a hard line on brown ground.
- [ ] Rocks along shores and in fields: instanced low-poly boulders scattered by slope, landcover and distance to water (same scatter as trees).
- [ ] Reeds/sedge at calm shallow lake edges (verge-plant style cards, summer only).
- [ ] Water reflection: check the land-march reflection reaches near shores and houses; brighten the Fresnel sky at low sun.

### Phase C: houses that read as Norwegian wood
- [x] House.shader: vertical board cladding (stående panel) with shadowed seams, white corner boards and trim, framed windows with mullions (2–6 panes) and sills; door frames.
- [x] Geometry: roof overhang (eaves 0.4–0.6 m) and gable trim on pitched roofs; slate, corrugated metal and tile roof materials by style; a chimney on older houses.
- [x] Weathering: a little dirt at the base and streaks under windows, by age/style hash.
- Keep it in the shader where possible (one material, no extra textures beyond the WebGPU 16-texture cap).
- _Done 2026-12-12 (plan_20261212_houses): overhang without new vertices, soffit by reversed winding, chimney 20 vertices, collider unchanged; roof coverings per style already existed and are unchanged._

### Phase D: road character
- [ ] Road.shader: wear in the wheel tracks, patch repairs and crack lines (procedural, seeded per segment), damp darker patches after rain (wetness exists for grip).
- [ ] Centre line: check the Norwegian marking rules already in RoadMarkings (dashed yellow centre on two-way roads above a width); the screenshot street has none, verify that this is right for its class and width.
- [ ] Gravel shoulder with visible stones (detail texture) instead of a flat beige band.
- [ ] Brøytestikker: red/orange snow poles on both sides of rural and mountain roads every ~25–50 m, taller in the mountains, from about October to May (seasonal), instanced. Very characteristic of Norwegian roads.

### Phase E: ground, meadow and trees
- [ ] Meadow ground: break up fields with tussock/height variation in the detail normal, colour patches by moisture (bog greener/browner), stony patches.
- [ ] Grass sward: mix of heights and blade colours, flower clusters (existing verge plants) grouped rather than evenly spread.
- [ ] Trees: continue the varied-shape work (in progress) for the near trees; check that town trees (round blobs) use the varied broadleaf model.
- [ ] Use measured colours from aerial/satellite photos for the palette (on hold by the owner: licence check first).

### Phase F: winter scenery (owner's second screenshot, 2026-12-11: rural road in winter)
What it shows:
- Snow lies in big blotches with hard edges over bright green grass; in proper winter the ground should be an even white cover, patchy only in thaw, and the patches should follow terrain (hollows, shade, north faces), not a large noise pattern.
- The verge band along the road stays bright green grass with no snow at all.
- Deciduous tree crowns look pink-white, like blossom, instead of bare grey-brown birch twigs; others are dense round brown balls.
- No plowed snowbanks (brøytekanter) and no snow poles along the road.

Work:
- [ ] Snow cover: in full winter (season snow ≥ ~0.8) an even cover everywhere including verges and fields; patchiness only during melt and first snow, driven by terrain (slope, aspect, sky visibility, height) with small-scale noise, soft edges. Grass under snow hidden (the sward and green verge band off when snow covers).
- [ ] Brøytekanter: low white snowbanks along both road edges in winter, higher on main roads and after snowfall; road shoulders white or grey-slushy, the carriageway dark or packed white per the winter-road state (WinterRoads already has BARE / SNOW / ICE).
- [ ] Brøytestikker: the snow poles from Phase D, season October–May.
- [ ] Bare trees: in progress with the winter-trees agent (pink crowns and brown balls reported to it); check the result against this screenshot.

The owner's target for the same view (late winter / thaw) adds:
- Patchy snow that is fine-grained and follows the ground: white in hollows and on fields, bare brown-olive tussocks and dead grass poking through, wet dark ground and small meltwater puddles; no large smooth blobs.
- Tyre tracks and slush in the snow on the gravel road; the asphalt wet and dark with cracks; white snow on the shoulders.
- Fences (wooden posts and wire) along fields, power poles with lines, scattered boulders with snow on top.
- Airy bare birches in groups, dark spruces with a little snow, all with varied shapes.
- An overcast-but-bright sky with broken clouds, distant snowy mountains (far terrain + snow line), soft light, no black shade.
- An analogue speedometer dial on the HUD (owner preference to confirm; HUD work, not scenery).

Extra items from the target:
- [ ] Field fences: wooden posts with wire along farmland edges (OSM `barrier=fence` where mapped; otherwise along field borders from landuse=farmland), instanced posts, a line mesh for wire.
- [ ] Power lines: poles and sagging wires along OSM `power=line|minor_line` (already in the query) — check whether they are drawn; if not, draw them.
- [ ] Boulders (Phase B) with a snow cap in winter.
- [ ] Gravel roads in winter: packed snow with two darker tyre tracks.
- [ ] Wet asphalt look during thaw (darker, faint sky reflection).

## Cost and checks
- Every item: frame-time measured in the browser (Oslo dense, a valley, a fjord) before and after; anything over ~1 ms joins the QUALITY ladder.
- WebGPU 16-texture limit per shader: pack masks into existing textures.
- Reference spots for before/after shots: the owner's street (this screenshot), Lillehammer town, Geiranger/Hellesylt (fjord), Lofoten (coast), Sognefjellet (mountain).

## Suggested order
1. Ship the current batch (shadows fix, far mountains, fog, snow line, glaciers, varied plants).
2. Phase A (sky, clouds, grade): biggest change to every frame.
3. Phase C (houses) and Phase D (road, snow poles): what the driver looks at most.
4. Phase B (shores, rocks).
5. Phase E (meadow, palette).

## Review
(to be filled in as phases complete)
- 2026-12-12 Phase A done: tasks/plan_20261212_sky.md (Hillaire sky + aerial perspective pass, cloud shadows, slope mist, split toning/bloom).
