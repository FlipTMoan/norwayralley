using Rally.Core;
using Rally.Geo;
using Rally.World;
using Unity.Mathematics;

namespace Rally.Gameplay
{
    /// <summary>
    /// Outdoor sports areas (World/Sports, tasks/plan_20261217_sports_areas.md): pitches, tracks, rinks and stadiums from the bundle's osms
    /// layer, drawn on the ground near the camera with their boards, floodlight masts and stands; ice in winter by the season's snow window
    /// (GameController.Snow). Made with the sights, updated around the camera. Debug: <c>&amp;sports=0</c> leaves the layer out (frame-time A/B).
    /// </summary>
    public sealed partial class GameController
    {
        SportsLayer sports;

        void CreateSports()
        {
            sports?.Dispose();
            sports = null;
            if (!SportsLayer.Enabled || ("&" + BrowserDom.UrlParams().TrimStart('?') + "&").Contains("&sports=0&")) { RallyLog.Info("sports: off (&sports=0)"); return; }
            sports = new SportsLayer(world.Root, new TileSportsWorld(world));
        }

        void UpdateSports(float3 cameraPos)
        {
            if (sports == null) return;
            long t0 = FrameProbe.Start();
            sports.SetSeason(snowSeason);   // GameController.Snow.cs: the window the shaders have
            sports.Update(FloatingOrigin.ToUtm(cameraPos));
            FrameProbe.Stop("sports.update", t0);
        }

        void DisposeSports() { sports?.Dispose(); sports = null; }

        /// <summary>The sports layer (review shots, surveys); null when off.</summary>
        public SportsLayer Sports => sports;
    }
}
