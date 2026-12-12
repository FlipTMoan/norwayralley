# Frozen lakes and tyres on lake ice (2026-12-11)

Owner: "when driving on ice covered lakes with spiked tires, winter tires and summertires let the car act accordingly.
studded: high speed, good control moderate breaking distance, winter tires: high speed, slides a lot and long break
stretch, summer tires: almost no traction, low speed sliding a lot"

## Findings (before)
- Lakes were never drivable: `TileWorld.WaterAt` gives every OSM lake its depth (bed lowered 0.5 m under the level by
  `Water.LowerBeds`), the car wades with water drag, sinks past `SinkDepth` and is fished out after `SinkTime`. No season.
- Surfaces: `Core.Surface` Asphalt/Gravel/Offroad/Water; winter grip only on roads (`TyreGrip.For(WinterRoad, Tyres)`, road ICE
  studded 0.52/0.30, winter 0.42/0.21, summer 0.24/0.06 grip/brake multipliers; 80→0 in 34 / 46 / 111 m, game-kind).

## Design
- [x] **Freeze rule** `Core/LakeIce.cs` (pure): safe ice from a freeze-up day to a break-up day, linear in latitude and
  height: freeze 27 Dec at 59° N / 0 m inland, 3 days earlier per degree north and 4.5 days per 100 m; break-up 10 April,
  as much later; the oceanic coast (O2/O3) 45 days shorter at each end; never before 13 Sep or after 29 Jun. For one
  date/latitude/coast the rule is "lake level ≥ a height" (`MinFrozenHeight`), one float for the world and the shader.
  Never: the sea and fjords (separate), rivers (ribbons), flowing-water areas (river/stream/canal/rapids), lakes at
  ≤ 1 m (brackish, joined to the sea). The forecast temperature is not used (air now ≠ weeks of frost; the snow and
  the winter road use the same climate model).
- [x] **World**: `WaterBodies.Lake.Freezable`; `TileWorld.SetLakeIce(minHeight, snowParams)` once a second from
  GameController.Snow; on a frozen lake `WaterAt` is dry, `HeightAt` = max(ground, level − `Water.IceDrop`), `SurfaceAt`
  = `Surface.Ice` (bare) or `Surface.SnowyIce` (ground snow ≥ 0.5 at the lake's level). Point-in-lake cached per lake by
  distance to the shore (Mjøsa pieces have thousands of points; the car asks ~100 heights a frame).
- [x] **Physics**: lake ice is smooth (no rough-ground speed limit, drag, wear) but still off the stage (the off-road
  penalty stays). `SurfaceModel.LakeIce` + `TyreGrip` lake-ice multipliers per tyre (bare / snow-covered); brakes from
  real μ (studded ~0.28, friction ~0.17, summer ~0.07 on bare ice), grip for drive/turning a little kinder so studs and
  friction tyres still reach top speed.
- [x] **Look**: `Rally/Water` lakes: UV.x = freezable flag; frozen = flag & level ≥ `_LakeIce.x`: snow with blue-grey
  wind-swept ice patches (snow amount from `_SnowSeason`), lowered by IceDrop, no waves, no reflection march.
- [x] **Effects/sound**: powder on snowy ice (thin layer), nothing on bare ice; no mud/dust; gravel noise pitched up
  (hiss on ice, crunch on snow).
- [x] **HUD/debug**: surface "LAKE ICE" / "SNOW ON LAKE ICE" (small method).
- [x] **Tests**: freeze rule, stopping distances per tyre, lateral ordering, top speed, wheelspin-limited summer tyres,
  frozen lake in the world (dry, solid, surface).
- [x] Docs: unity/README.md, unity/README-world.md, CHANGES.md, Help if tyre advice changes.

## Review
- EditMode 903/905 (failures: FarTileTests, another agent's untracked file). Lake-ice numbers measured in Unity: 80→0 bare ice
  studded 90.1 / winter 134.9 / summer 320.1 m, snowy 69.3 / 95.3 / 198.5 m; top 218 / 206 / 59 km/h; path turn 7.7 / 5.2 / 0.4°.
- Not done when handed back: dev build queued on the Unity lock (scratchpad/lakeice/build_dev.sh → scratchpad/lakeice/web),
  browser screenshot and per-tyre drive on Mjøsa (at=61.07,10.445,0, t=2027-02-15T12:00) with scratchpad/lakeice/icedrive.py.
