using System.Collections.Generic;
using Rally.Core;
using Rally.Geo;

namespace Rally.World
{
    /// <summary>What the near scenery (SceneryLayer, tasks/plan_20261212_shores.md) reads besides the verges' view: lakes and map features.</summary>
    public sealed partial class TileWorld
    {
        /// <summary>The parked cars in a box as circles (x, y, radius): nothing grows there; set by the game (GameController.ParkedCars.cs).</summary>
        public System.Action<Bounds25833, List<Unity.Mathematics.double3>> ParkedIn;

        /// <summary>The water of the coarse tile under a point and of its 8 neighbours (a reused list: read it before the next call).</summary>
        public IReadOnlyList<WaterBodies> WaterAround(Utm33 p) => WaterNear(p);

        /// <summary>The map features of the coarse tile under a point, once its overlay's features step ran; null before.</summary>
        public Features FeaturesAt(Utm33 p)
        {
            var t = TileFor(TileKind.Coarse, p);
            return t != null && t.UserData is TileView v && v.FeaturesIn ? v.Features : null;
        }
    }
}
