using Rally.Core;
using Rally.Geo;
using Rally.World;
using Unity.Mathematics;

namespace Rally.Gameplay
{
    /// <summary>
    /// The OSM sights (World/Sights, tasks/plan_20261214_osm_features.md): wind turbines, masts, towers, lighthouses, dams, waterfalls,
    /// bus stops and brown signs to viewpoints, from the bundle's poi group. Made with the scenery, updated around the camera.
    /// Debug: <c>&amp;sights=0</c> leaves the layer out (frame-time A/B in one build).
    /// </summary>
    public sealed partial class GameController
    {
        SightLayer sights;
        WindParks windParks;   // the turbines beyond the loaded map data

        void CreateSights()
        {
            sights?.Dispose();
            sights = null;
            windParks?.Dispose(); windParks = null;
            CreateBoats();   // GameController.Boats.cs
            CreateBridgeShapes();   // GameController.BridgeShapes.cs
            CreateShips();   // GameController.Ships.cs
            CreateBirds();   // GameController.Birds.cs
            CreateTrout();   // GameController.Trout.cs
            CreateSeaMammals();   // GameController.SeaMammals.cs
            CreateSports();   // GameController.Sports.cs
            CreateShops();   // GameController.Shops.cs
            CreateFarms();   // GameController.Farm.cs
            CreateNature();   // GameController.Nature.cs
            CreateParkedCars();   // GameController.ParkedCars.cs
            if (("&" + BrowserDom.UrlParams().TrimStart('?') + "&").Contains("&sights=0&")) { RallyLog.Info("sights: off (&sights=0)"); return; }
            sights = new SightLayer(world.Root, new TileSightWorld(world, signs, lights), world.PropColliders);
            windParks = new WindParks(world.Root, sights, world.Far, sights.Solid, sights.Glow, nearDetail);
        }

        void UpdateSights(float3 cameraPos, float3 carPos)
        {
            UpdateBoats(cameraPos);   // GameController.Boats.cs
            UpdateBridgeShapes(cameraPos, carPos);   // GameController.BridgeShapes.cs
            UpdateShips(cameraPos);   // GameController.Ships.cs
            UpdateBirds(cameraPos, carPos);   // GameController.Birds.cs
            UpdateTrout(cameraPos);   // GameController.Trout.cs
            UpdateSeaMammals(cameraPos);   // GameController.SeaMammals.cs
            UpdateSports(cameraPos);   // GameController.Sports.cs
            UpdateShops(cameraPos, carPos);   // GameController.Shops.cs
            UpdateFarms(cameraPos, carPos);   // GameController.Farm.cs
            UpdateNature(cameraPos, carPos);   // GameController.Nature.cs
            UpdateParkedCars(cameraPos);   // GameController.ParkedCars.cs
            if (sights == null) return;
            long t0 = FrameProbe.Start();
            sights.Update(FloatingOrigin.ToUtm(cameraPos));
            windParks?.Update(FloatingOrigin.ToUtm(cameraPos));
            sights.UpdateColliders(carPos);   // signs and shelters near the car are solid (layer Props)
            FrameProbe.Stop("sights.update", t0);
        }

        void DisposeSights() { sights?.Dispose(); sights = null; windParks?.Dispose(); windParks = null; DisposeBoats(); DisposeShips(); DisposeBirds(); DisposeTrout(); DisposeSeaMammals(); DisposeSports(); DisposeShops(); DisposeFarms(); DisposeBridgeShapes(); DisposeNature(); DisposeParkedCars(); }

        /// <summary>The sights layer (review shots, tests); null when off.</summary>
        public SightLayer Sights => sights;
    }
}
