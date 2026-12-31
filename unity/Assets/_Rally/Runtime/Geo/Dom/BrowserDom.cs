using System.Runtime.InteropServices;

namespace Rally.Geo
{
    /// <summary>
    /// The C# side of <c>Plugins/WebGL/dom.jslib</c>: the page URL (share links), localStorage, the
    /// clipboard, the loader overlay and the route screen (CHOOSE ROUTE: Leaflet map, place search, MY ROUTES, tourist routes) the template provides as <c>window.rallyMap</c>.
    /// Outside the web build every call is a harmless no-op (the URL is empty, storage is in memory), so the
    /// editor runs the same code path with a query string from the inspector.
    /// </summary>
    public static class BrowserDom
    {
#if UNITY_WEBGL && !UNITY_EDITOR
        [DllImport("__Internal")] static extern string RallyUrlParams();
        [DllImport("__Internal")] static extern void RallySetTerrainMapUrl(string url);
        [DllImport("__Internal")] static extern void RallyUrlReplace(string query);
        [DllImport("__Internal")] static extern string RallyLocalGet(string key);
        [DllImport("__Internal")] static extern void RallyLocalSet(string key, string value);
        [DllImport("__Internal")] static extern void RallyClipboardWrite(string text);
        [DllImport("__Internal")] static extern int RallyCanShare();
        [DllImport("__Internal")] static extern void RallyShare(string title, string text, string url);
        [DllImport("__Internal")] static extern void RallySetTitle(string title);
        [DllImport("__Internal")] static extern void RallyMapOpen(string optionsJson);
        [DllImport("__Internal")] static extern void RallyMapClose();
        [DllImport("__Internal")] static extern void RallyMapStatus(string text);
        [DllImport("__Internal")] static extern void RallyMapSetPin(int which, double lat, double lon);
        [DllImport("__Internal")] static extern void RallyMapSetRoute(string json);
        [DllImport("__Internal")] static extern void RallyMapSetRoutes(string json, string note);
        [DllImport("__Internal")] static extern void RallyMapSetFriends(string json);
        [DllImport("__Internal")] static extern void RallyMapRouteLine(string id, string json);
        [DllImport("__Internal")] static extern void RallyMapSetCars(string json);
        [DllImport("__Internal")] static extern void RallyMiniOpen();
        [DllImport("__Internal")] static extern void RallyMiniClose();
        [DllImport("__Internal")] static extern int RallyTouchUi();
        [DllImport("__Internal")] static extern void RallyMiniUpdate(double lat, double lon, double heading);
        [DllImport("__Internal")] static extern void RallyMiniSetRoute(string json);
        [DllImport("__Internal")] static extern void RallyLoaderText(string text);
        [DllImport("__Internal")] static extern void RallyLoaderHide();
        [DllImport("__Internal")] static extern string RallyPageInfo();
        [DllImport("__Internal")] static extern string RallyMadeText(int all);
        [DllImport("__Internal")] static extern double RallyHeapBytes();
        [DllImport("__Internal")] static extern string RallyMiniRect();
        [DllImport("__Internal")] static extern void RallyGeoStart(int timeoutMs, int maxAgeMs);
        [DllImport("__Internal")] static extern int RallyGeoState();
        [DllImport("__Internal")] static extern double RallyGeoTake(int i);
        [DllImport("__Internal")] static extern void RallyGpsWatch(int on);
        [DllImport("__Internal")] static extern int RallyGpsState();
        [DllImport("__Internal")] static extern int RallyGpsNext();
        [DllImport("__Internal")] static extern double RallyGpsValue(int i);
        [DllImport("__Internal")] static extern double RallyGpsNow();

        /// <summary>location.search without the '?' (empty outside the browser).</summary>
        public static string UrlParams() => RallyUrlParams() ?? "";
        public static void UrlReplace(string query) => RallyUrlReplace((query ?? "").TrimStart('?'));   // the jslib adds the "?" itself
        public static string LocalGet(string key) => RallyLocalGet(key);
        public static void LocalSet(string key, string value) => RallyLocalSet(key, value ?? "");
        public static void ClipboardWrite(string text) => RallyClipboardWrite(text ?? "");
        /// <summary>A phone or tablet with a share sheet (navigator.share); a PC copies instead.</summary>
        public static bool CanShare => RallyCanShare() != 0;
        /// <summary>Open the share sheet with a text and a link; false where there is none. When the browser refuses it, the page copies the link.</summary>
        public static bool Share(string title, string text, string url)
        {
            if (!CanShare) return false;
            RallyShare(title ?? "", text ?? "", url ?? "");
            return true;
        }
        public static void SetTitle(string title) => RallySetTitle(title ?? "");
        public static void MapOpen(string optionsJson) => RallyMapOpen(optionsJson ?? "{}");
        public static void MapClose() => RallyMapClose();
        public static void MapStatus(string text) => RallyMapStatus(text ?? "");
        public static void MapSetPin(int which, double lat, double lon) => RallyMapSetPin(which, lat, lon);
        public static void MapSetRoute(string json) => RallyMapSetRoute(json ?? "[]");
        /// <summary>MY ROUTES on the route screen: [{ id, name, info }] JSON and a note line.</summary>
        public static void MapSetRoutes(string json, string note) => RallyMapSetRoutes(json ?? "[]", note ?? "");
        /// <summary>FRIENDS' ROUTES on the route screen (a room's shared MY ROUTES): [{ id, name, info, a, b }] JSON.</summary>
        public static void MapSetFriends(string json) => RallyMapSetFriends(json ?? "[]");
        /// <summary>A MY ROUTES row's saved line, asked for by a click on the row: [[lat, lon], …] JSON ("[]" = not in the cache).</summary>
        public static void MapRouteLine(string id, string json) => RallyMapRouteLine(id ?? "", json ?? "[]");
        /// <summary>The car icons on the route screen: { me: {lat, lon, heading}, friends: [{lat, lon, heading, color}] } JSON ("null" = none). In-game positions only.</summary>
        public static void MapSetCars(string json) => RallyMapSetCars(json ?? "null");
        /// <summary>The position map (K): a small OSM window following the car (template: window.rallyMini).</summary>
        public static void MiniOpen() => RallyMiniOpen();
        public static void MiniClose() => RallyMiniClose();
        /// <summary>Show the on-screen touch controls: a touch-first device (phone, tablet) or a finger has touched the page.</summary>
        public static bool TouchUi() => RallyTouchUi() != 0;
        /// <summary>The car on the position map: WGS84 position and heading in degrees clockwise from north.</summary>
        public static void MiniUpdate(double lat, double lon, double heading) => RallyMiniUpdate(lat, lon, heading);
        public static void MiniSetRoute(string json) => RallyMiniSetRoute(json ?? "[]");
        public static void LoaderText(string text) => RallyLoaderText(text ?? "");
        public static void LoaderHide() => RallyLoaderHide();
        /// <summary>Shift+K opens this link (the 3D terrain map at the car); kept current by GameController.</summary>
        public static void SetTerrainMapUrl(string url) => RallySetTerrainMapUrl(url ?? "");
        /// <summary>The debug window's fixed facts: "page\tbuild\tuserAgent" (page without its query; build from index.html).</summary>
        public static string PageInfo() => RallyPageInfo() ?? "";
        /// <summary>What the page made outside the game's memory since the start (WebGLTemplates lib/made.js), in one line or every origin on a line of its own; "" outside the browser.</summary>
        public static string MadeText(bool all) => RallyMadeText(all ? 1 : 0) ?? "";
        /// <summary>The wasm heap in bytes (0 outside the browser).</summary>
        public static double HeapBytes() => RallyHeapBytes();
        /// <summary>The open position map as "left,top,right,bottom" fractions of the canvas; "" when closed.</summary>
        public static string MiniRect() => RallyMiniRect() ?? "";
        /// <summary>Ask the browser once for the player's position (geo.jslib; low accuracy, <paramref name="maxAgeMs"/> old is fine).</summary>
        public static void GeoStart(int timeoutMs, int maxAgeMs) => RallyGeoStart(timeoutMs, maxAgeMs);
        /// <summary>The answer so far (Core.LocatedStart.Fix: 0 waiting, 1 position, 2 denied, 3 unavailable, 4 timeout, 5 error; 6 taken); with 1 the
        /// position, which the page forgets once taken.</summary>
        public static int GeoRead(out double lat, out double lon, out double accuracy)
        {
            int s = RallyGeoState();
            lat = lon = accuracy = 0;
            if (s == 1) { lat = RallyGeoTake(0); lon = RallyGeoTake(1); accuracy = RallyGeoTake(2); }
            return s;
        }
        /// <summary>GPS tracking mode (geo.jslib): the device's positions as they come, and the screen kept awake; the browser asks the player when it is turned on.</summary>
        public static void GpsWatch(bool on) => RallyGpsWatch(on ? 1 : 0);
        /// <summary>0 off, 1 waiting for the first position, 2 positions come, 3 denied, 4 no geolocation in this browser, 5 no position now.</summary>
        public static int GpsState() => RallyGpsState();
        /// <summary>The next position that has come, if any; read it with <see cref="GpsValue"/>.</summary>
        public static bool GpsNext() => RallyGpsNext() != 0;
        /// <summary>0 time (s, <see cref="GpsNow"/>'s clock), 1 latitude, 2 longitude, 3 accuracy (m), 4 speed (m/s), 5 course, 6 the way the screen's back looks (degrees from north); −1 unknown.</summary>
        public static double GpsValue(int i) => RallyGpsValue(i);
        public static double GpsNow() => RallyGpsNow();
#else
        static readonly System.Collections.Generic.Dictionary<string, string> local = new System.Collections.Generic.Dictionary<string, string>();
        public static string UrlParams() => "";
        public static void UrlReplace(string query) { }
        public static string LocalGet(string key) => local.TryGetValue(key, out var v) ? v : null;
        public static void LocalSet(string key, string value) => local[key] = value;
        public static void ClipboardWrite(string text) => UnityEngine.GUIUtility.systemCopyBuffer = text;
        public static bool CanShare => false;
        public static bool Share(string title, string text, string url) => false;
        public static void SetTitle(string title) { }
        public static void MapOpen(string optionsJson) { }
        public static void MapClose() { }
        public static void MapStatus(string text) { }
        public static void MapSetPin(int which, double lat, double lon) { }
        public static void MapSetRoute(string json) { }
        public static void MapSetRoutes(string json, string note) { }
        public static void MapSetFriends(string json) { }
        public static void MapRouteLine(string id, string json) { }
        public static void MapSetCars(string json) { }
        public static void MiniOpen() { }
        public static void MiniClose() { }
        public static bool TouchUi() => false;   // the editor is a desktop
        public static void MiniUpdate(double lat, double lon, double heading) { }
        public static void MiniSetRoute(string json) { }
        public static void LoaderText(string text) { }
        public static void LoaderHide() { }
        public static void SetTerrainMapUrl(string url) { }
        public static string PageInfo() => "";
        public static string MadeText(bool all) => "";
        public static double HeapBytes() => 0;
        public static string MiniRect() => "";
        public static void GeoStart(int timeoutMs, int maxAgeMs) { }
        public static int GeoRead(out double lat, out double lon, out double accuracy) { lat = lon = accuracy = 0; return 3; }   // no browser: unavailable
        public static void GpsWatch(bool on) { }
        public static int GpsState() => 4;
        public static bool GpsNext() => false;
        public static double GpsValue(int i) => -1;
        public static double GpsNow() => UnityEngine.Time.realtimeSinceStartupAsDouble;
#endif
    }
}
