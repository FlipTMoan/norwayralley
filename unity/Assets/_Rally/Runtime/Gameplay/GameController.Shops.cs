using Rally.Core;
using Rally.Geo;
using Rally.World;
using Unity.Mathematics;

namespace Rally.Gameplay
{
    /// <summary>
    /// Petrol stations, EV chargers and shop signs from OSM (World/Shops, tasks/plan_20261221_shops_fuel.md), from the bundle's shop group.
    /// Made with the sights, updated around the camera; the radius halves on phones / NEAR and shrinks when the AUTO ladder lightens the
    /// vegetation. Debug: <c>&amp;shops=0</c> leaves the layer out (frame-time A/B in one build).
    /// </summary>
    public sealed partial class GameController
    {
        ShopLayer shops;

        void CreateShops()
        {
            shops?.Dispose();
            shops = null;
            if (("&" + BrowserDom.UrlParams().TrimStart('?') + "&").Contains("&shops=0&")) { RallyLog.Info("shops: off (&shops=0)"); return; }
            if (signs == null) return;   // the names are painted into the road signs' atlas
            shops = new ShopLayer(world.Root, new TileShopWorld(world, signs, lights), signs.Atlas, world.PropColliders);
        }

        void UpdateShops(float3 cameraPos, float3 carPos)
        {
            if (shops == null) return;
            long t0 = FrameProbe.Start();
            shops.RadiusScale = (nearDetail ? 0.5f : 1f) * (QualityLadder.IsOn(QualityFeature.Vegetation) ? 1f : 0.6f);
            if (Sky != null) shops.Local = Rally.Core.OsloTime.ToLocal(Sky.Utc);   // shop signs lit by their opening hours
            shops.Update(FloatingOrigin.ToUtm(cameraPos));
            shops.UpdateColliders(carPos);   // pumps, posts, pylons and chargers near the car are solid (layer Props)
            FrameProbe.Stop("shops.update", t0);
        }

        void DisposeShops() { shops?.Dispose(); shops = null; }

        /// <summary>The shops layer (review shots, tests); null when off.</summary>
        public ShopLayer Shops => shops;
    }
}
