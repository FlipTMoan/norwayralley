using System.Globalization;
using Rally.Core;
using Rally.Geo;
using Rally.World;
using Unity.Mathematics;
using UnityEngine;

namespace Rally.Gameplay
{
    /// <summary>
    /// Shift+K (owner 2026-12-14): the 3D terrain map (pcmoan70.github.io/3d_terrain) in a new tab at the car's spot and the
    /// game's day of the year. The link is kept current once a second (BrowserDom.SetTerrainMapUrl); the page opens it inside
    /// the key press (dom.jslib), so the browser does not block it as a pop-up. The rest of the link is the owner's view.
    /// </summary>
    public sealed partial class GameController
    {
        const string TerrainMapBase = "https://pcmoan70.github.io/3d_terrain/";
        const string TerrainMapRest = "&r=1000&res=n&r1=1000&tod=730&v=1=lyObj;0=lyContours;s=basemap:esri;h=slope~0|face~0.1.2.6;c=0,1944,900,0,44,0";
        float terrainMapNext;
        string terrainMapLast;

        /// <summary>The terrain map link for a position and day of the year (1–366).</summary>
        public static string TerrainMapUrl(double lat, double lon, int day) =>
            TerrainMapBase + "?lat=" + lat.ToString("0.00000", CultureInfo.InvariantCulture) + "&lon=" + lon.ToString("0.00000", CultureInfo.InvariantCulture)
            + TerrainMapRest.Substring(0, TerrainMapRest.IndexOf("&tod", System.StringComparison.Ordinal))
            + "&day=" + day.ToString(CultureInfo.InvariantCulture) + TerrainMapRest.Substring(TerrainMapRest.IndexOf("&tod", System.StringComparison.Ordinal));

        void UpdateTerrainMapLink()
        {
            if (Time.unscaledTime < terrainMapNext || car == null || Sky == null) return;
            terrainMapNext = Time.unscaledTime + 1f;
            var ll = Proj.ToLatLon(FloatingOrigin.ToUtm(car.State.Pos));
            string url = TerrainMapUrl(ll.Lat, ll.Lon, OsloTime.ToLocal(Sky.Utc).DayOfYear);
            if (url == terrainMapLast) return;
            terrainMapLast = url;
            BrowserDom.SetTerrainMapUrl(url);
        }
    }
}
