# Plan 2026-12-12: lakes in front of glaciers drawn without water

Bug: Bondhusvatnet (r5180208, 60.09 N 6.28 E) and Nigardsbrevatnet (r5845303, 61.67 N 7.23 E) show a dry brown lake bed.

- [x] Read lessons (Kasfjordvatnet, Jonsvatnet/Mjøsa, NVE glacier "lake that comes and goes")
- [x] Bundle data: both lakes are multipolygon relations (osmw) with islands, one outer ring, < 2048 m (no baked level),
      triangulation of the outer ring fine (Python port of Geometry2D.EarClip), level from the bundle DEM ~ shore height
- [x] Reproduce in a dev build (shores clone build): Nigardsbrevatnet dry
- [x] Find the runtime cause: F10 with the car in the lake says water 0.50 m (the lake exists); dry only after QUALITY AUTO
      turned SSAO off; `&quality=high` wet, `&quality=medium` dry, Mjøsa dry at MEDIUM too. RallyURP_Renderer.asset
      `m_CopyDepthMode: 1` (AfterTransparents): Water.shader (transparent, `SampleSceneDepth`) read no depth without SSAO's prepass
- [x] Fix at the root: `m_CopyDepthMode: 0` (AfterOpaques) in the asset and in SceneBuilder.CreatePipeline
- [x] EditMode tests `LakeWaterDrawnTests` (renderer setting; real Nigardsbrevatnet fixture data_nigard: water, level, mesh, 3 load orders)
- [x] Dev build in own clone (clean); after shots at MEDIUM: Nigardsbrevatnet, Bondhusvatnet, Mjøsa, Fantesteinsvatnet all water
- [x] Full EditMode suite: 1096, 1085 passed; my 4 real-data tests failed on a fixture without covered neighbour cells (fixed,
      rerun 29/29); the other 7 failures are in other agents' areas (bridge, ribbon ground, signals, tree crown, tunnel, tyre ground)
- [x] CHANGES.md, lessons, README-world

## Review
Root cause was a renderer setting (copy depth after transparents), not the lake data. One-line asset fix + SceneBuilder.
