using Rally.Core;
using Rally.Geo;
using Rally.World;
using Unity.Mathematics;

namespace Rally.Gameplay
{
    /// <summary>
    /// Fishing boats and freight ships (World/Ships, tasks/plan_20261221_ships.md): generated traffic on the fjords and the sea,
    /// in water the far terrain's heights show as sea, on the scene clock (a friends room shares it). Made with the sights, found
    /// and drawn around the camera; NEAR detail has half the budget. Debug: <c>&amp;ships=0</c> leaves them out, <c>&amp;ships=review</c>
    /// puts one of every kind side by side on the nearest open water (review shots).
    /// </summary>
    public sealed partial class GameController
    {
        ShipLayer ships;

        void CreateShips()
        {
            DisposeShips();
            if (("&" + BrowserDom.UrlParams().TrimStart('?') + "&").Contains("&ships=0&")) { RallyLog.Info("ships: off (&ships=0)"); return; }
            var w = world;
            ships = new ShipLayer((e, n) => w.Far != null ? w.Far.HeightAt(e, n) : float.NaN,
                p => { float g = w.BaseHeightAt(p); return !float.IsNaN(g) && g >= 0.1f; });
            ships.Review = ("&" + BrowserDom.UrlParams().TrimStart('?') + "&").Contains("&ships=review&");
            RallyLog.Info((ships.Review ? "ships: review — one of every kind on the nearest open water" : "ships: generated fishing boats and freight ships") + (w.Far == null ? " (no far terrain: none until it loads)" : ""));
        }

        void UpdateShips(float3 cameraPos)
        {
            if (ships == null || Sky == null) return;
            long t0 = FrameProbe.Start();
            var utc = Sky.Utc;
            double t = AirTraffic.Seconds(utc);
            ships.NearDetail = nearDetail;
            ships.SetWeather(Sky.Weather);
            ships.Update(FloatingOrigin.ToUtm(cameraPos), t, OsloTime.ToLocal(utc).Month);
            ships.Draw(cameraPos, t);
            FrameProbe.Stop("ships.update", t0);
        }

        void DisposeShips() { ships?.Dispose(); ships = null; }

        /// <summary>The ships layer (review shots, surveys); null when off.</summary>
        public ShipLayer Ships => ships;

        /// <summary>The debug window's ships line.</summary>
        string ShipsDebug() => ships != null && Sky != null ? ships.Describe(AirTraffic.Seconds(Sky.Utc)) : "";
    }
}
