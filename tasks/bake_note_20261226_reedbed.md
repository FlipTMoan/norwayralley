# For the next bake: keep the reed beds' tag

_26 December 2026. Nothing is baked yet._

**Why.** OSM maps reed beds as `natural=wetland` + `wetland=reedbed`. `bake_osm.py` reads the `wetland` tag, but `slim_bundle.py` drops it (`DROPPED_TAGS`), because nothing read it. So the game cannot tell a reed bed
from a bog, and the water rail and the sedge warbler (`World/Birds/NightSong.cs`) sing from any mapped marsh at the water's edge.

**The change in the bake** (`bake/slim_bundle.py`):

- [ ] Take `"wetland"` off the `osmw` and `osml` lines of `DROPPED_TAGS`.
- [ ] To keep it small, keep the value `reedbed` only: blank every other value of that column (bog, marsh, swamp ... stay plain `natural=wetland`).
- [ ] Put the size before and after in `bake/README.md` ("Slimming"). Not measured yet. The whole site must stay under 1 GB.

**The change in the game, after that bake:**

- [ ] The reader is there: `OverpassSource.Parse` fills `Area.Wetland` when the tag is in the bundle.
- [ ] `IBirdWorld` needs "is this a reed bed" (point in one of the tile's `reedbed` areas), and `NightSite` a share of reeds among its 16 points.
- [ ] `NightSong.Habitat`: reed bed near water = 1 for the water rail, other marsh at the water less; the sedge warbler the same way. Old bundles have no tag: then the rule of today.
- [ ] Set `NightSong.Most` for the two again with the survey over the map data (national numbers: water rail 70-170 pairs, sedge warbler 10 000-30 000).

A reed bed that OSM does not map stays unknown; how many Norwegian ones are mapped has not been counted.
