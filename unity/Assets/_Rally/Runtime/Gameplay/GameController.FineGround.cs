using System.Collections.Generic;
using System.Threading.Tasks;
using Rally.Core;
using Rally.Geo;
using Rally.World;

namespace Rally.Gameplay
{
    /// <summary>
    /// Which 1 m ground the game asks for (owner 2026-12-22 of terrain fetched live: "werent these supposed to be cached on pages."; 2026-12-23,
    /// after 34 tiles of 576 KB from Kartverket along Rv7 in Hallingdal: "we are still loading height tiles from geonorge? shouldn this be done
    /// with?"). Only what the map data holds. Where it holds none, the map data's own 8 m ground stays; Kartverket is never asked for 1 m tiles
    /// while there is map data (without a bundle the game asks for everything live, as before).
    /// </summary>
    public sealed partial class GameController
    {
        /// <summary>Fine tiles the map data holds (true) or lacks (false); null while it is being looked up.</summary>
        readonly Dictionary<TileKey, bool?> fineHeld = new Dictionary<TileKey, bool?>();
        const int FineHeldMax = 4000;

        void WireFineGround()
        {
            fineHeld.Clear();
            world.Scheduler.FineAllowed = dem is BundleDem && bundle != null ? key => FineHeld(key) == true : null;
        }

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
