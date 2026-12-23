using System.Collections.Generic;
using System.Threading.Tasks;
using Rally.Core;
using Rally.Geo;
using Rally.World;

namespace Rally.Gameplay
{
    /// <summary>
    /// Which 1 m ground the game asks for (owner 2026-12-22 of terrain fetched live: "werent these supposed to be cached on pages."). The map data holds it
    /// within 100 m of the baked roads, the scheduler wants 300 m beside a stage and every road near the car in free drive, and each tile
    /// the data lacks was a 576 KB answer from Kartverket (9 on the E6, 25 on a 4 km stage). Now a tile the data holds always loads; one it
    /// lacks only where the road being driven has no baked ground of its own: on a stage within 100 m of the line, in free drive while the
    /// tile under the car is not in the data either. Elsewhere the 8 m ground of the map data stays.
    /// </summary>
    public sealed partial class GameController
    {
        /// <summary>Fine tiles the map data holds (true) or lacks (false); null while it is being looked up.</summary>
        readonly Dictionary<TileKey, bool?> fineHeld = new Dictionary<TileKey, bool?>();
        const int FineHeldMax = 4000;

        void WireFineGround()
        {
            fineHeld.Clear();
            world.Scheduler.FineAllowed = dem is BundleDem ? FineAllowed : null;
        }

        bool FineAllowed(TileKey key)
        {
            bool? held = FineHeld(key);
            if (held != false) return held == true;   // being looked up: the next frames ask again
            if (world.Scheduler.OnRoute) return world.Scheduler.BesideRoute(key);
            return FineHeld(TileKey.At(TileKind.Fine, fineFocus)) == false;
        }

        Utm33 fineFocus;

        bool? FineHeld(TileKey key)
        {
            if (fineHeld.TryGetValue(key, out var held)) return held;
            if (fineHeld.Count >= FineHeldMax) fineHeld.Clear();
            fineHeld[key] = null;
            _ = LookUp(key, (BundleDem)dem);
            return fineHeld.TryGetValue(key, out held) ? held : null;
        }

        async Task LookUp(TileKey key, BundleDem from)
        {
            bool has = await from.HasFine(key.Bounds);
            if (ReferenceEquals(from, dem)) fineHeld[key] = has;
        }
    }
}
