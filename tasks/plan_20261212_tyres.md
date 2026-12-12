# Tyres through the asphalt (owner report 2026-12-12)

"Some places the tires seem to go through the asphalt, make sure they dont." No places given.

## Plan
- [x] Read the car ground (TileWorld.HeightAt), the wheel visual (CarSim.UpdateVisual, CarController.ApplyPose), the prefab wheel fit (CarGarageBuilder), Road.shader offsets
- [x] Probe 1 (EditMode, `TyreContactTests`): every car prefab's tyres at rest, lowest point vs ground
- [x] Probe 2 (`PreviewShots -previewTyres`, Editor/PreviewTyres.cs): every drivable way of the loaded tiles every 1 m × 7 lateral offsets + every junction / area polygon triangle: drawn road (raycast on ribbon probe colliders) − car's ground; classes tunnel / deck / patch / own road / other road; worst places + shots with the car on them
- [ ] Probe 3 (hung at the countdown in its first run; not pursued) (`-previewTyres -previewDrive S`): the car's own four drawn tyres vs the drawn road every frame of a drive
- [x] Run before: Lillehammer, Oslo Karl Johan, a mountain road, a roundabout
- [x] Root cause(s), fix, EditMode regression test failing before the fix
- [x] Run after, compare; dev web build, close shots at the wheels
- [x] Full EditMode suite; CHANGES.md, README-world / README, lessons

## Review

Root causes (TileWorld.HeightAt not the top drawn surface): markings decals over pieces/clusters not the car's ground; car-park /
path polygons winning under carriageways; nearest centre line winning over a higher road alongside. Fixed in HeightAt
(decals registered as JunctionPatches, JunctionPatch.Area; a rule for overlapping roads was tried and dropped: TunnelPortalTests). Rule (a) over junction pieces (TopOverPieces)
measured and left off: it floated the car over 0.5 M Oslo points. Numbers: CHANGES.md 2026-12-12 "tyres stand on the drawn road".
Open: deck and tunnel tails; the drive probe.
