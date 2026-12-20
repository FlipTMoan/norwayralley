using System;
using System.Collections.Generic;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Rally.Core;
using Rally.Geo;
using Rally.Roads;
using Rally.World;
using UnityEngine;

namespace Rally.Gameplay
{
    /// <summary>
    /// MY ROUTES (plan_20261122 Parts 1 and 2): saving routes, driving them from their stored line, renaming and deleting
    /// them, and keeping each route's 3D world downloaded and pinned in the cache (<see cref="RoutePrefetch"/>).
    /// </summary>
    public sealed partial class GameController
    {
        SavedRouteList routes;
        readonly RoutePrefetch prefetch = new RoutePrefetch();
        readonly Dictionary<string, (CancellationTokenSource cancel, Task run)> downloads = new Dictionary<string, (CancellationTokenSource, Task)>();
        bool fakeSources, downloadsResumed;
        /// <summary>navigator.storage.persist(): null not asked yet, false refused (the browser may clear the downloads).</summary>
        bool? persisted;
        /// <summary>Set by a GENERATE made from START / FINISH place names: the stage's route is saved under this name.</summary>
        string saveAsName;
        /// <summary>The roads the two map pins snapped to (names for a pin route saved with SAVE ROUTE).</summary>
        readonly string[] pinRoads = new string[2];
        float routesSavedAt = float.NegativeInfinity;

        /// <summary>The saved routes (for tests and tools).</summary>
        public SavedRouteList SavedRoutes => routes;
        /// <summary>The download of a saved route still running, or null (for tests and tools).</summary>
        public Task DownloadOf(string id) => downloads.TryGetValue(id, out var d) ? d.run : null;

        List<NvdbSource.TouristRoute> touristRoutes;

        /// <summary>
        /// NATIONAL TOURIST ROUTES on the route screen (CHOOSE ROUTE; NVDB 777, the bundle's global file or one NVDB request): loaded once, as soon
        /// as the first stage has its NVDB source; DRIVE makes a stage from one end of the route to the other (OSRM, like a route
        /// from place names). Offline or with NVDB down the list stays hidden.
        /// </summary>
        async void LoadTouristRoutes()
        {
            // Frames, not Task.Delay: that needs a timer thread, and the web build has none (the list never came, 2026-12-08).
            float giveUp = Time.realtimeSinceStartup + 60f;
            while (surfaceSource == null && Time.realtimeSinceStartup < giveUp) await Task.Yield();
            if (surfaceSource == null) return;
            try
            {
                using var cts = new CancellationTokenSource(NvdbSource.TimeoutMs * 3);
                touristRoutes = await surfaceSource.FetchTouristRoutes(cts.Token);
                var rows = new List<object>();
                foreach (var r in touristRoutes)
                    rows.Add(new Dictionary<string, object> { { "id", r.Id.ToString(System.Globalization.CultureInfo.InvariantCulture) }, { "name", r.Name }, { "info", FormattableString.Invariant($"{r.LengthKm:0} km of road") }, { "line", TouristLine(r) },
                        { "a", Point(r.A) }, { "b", Point(r.B) } });   // the stage's ends: DRIVE goes a → b, ⇄ b → a
                BrowserDom.MapSetTourist(Json.Stringify(rows));
                RallyLog.Info($"routes: {touristRoutes.Count} national tourist routes");
            }
            catch (Exception e) { RallyLog.Info($"routes: national tourist routes unavailable ({e.Message})"); }
        }

        static List<object> Point(LatLon p) => new List<object> { Math.Round(p.Lat, 5), Math.Round(p.Lon, 5) };

        /// <summary>A tourist route's parts as [[[lat, lon], …], …] (5 decimals, about 1 m) for the route screen: a click on its row shows it on the map.</summary>
        static List<object> TouristLine(NvdbSource.TouristRoute r)
        {
            var parts = new List<object>();
            foreach (var part in r.Line ?? new List<List<LatLon>>()) parts.Add(LinePoints(part));
            return parts;
        }

        /// <summary>A line as [[lat, lon], …] (5 decimals, about 1 m) for the route screen; null gives an empty list.</summary>
        public static List<object> LinePoints(IReadOnlyList<LatLon> line)
        {
            var pts = new List<object>(line?.Count ?? 0);
            if (line != null) foreach (var p in line) pts.Add(Point(p));
            return pts;
        }

        /// <summary>DRIVE on a tourist route: from its end a to b, or from b to a when <paramref name="reverse"/> (⇄ on the route screen).</summary>
        async void DriveTouristRoute(string id, bool reverse)
        {
            var r = touristRoutes?.Find(t => t.Id.ToString(System.Globalization.CultureInfo.InvariantCulture) == id);
            if (r == null) return;
            RallyLog.Info($"routes: national tourist route \"{r.Name}\" ({r.LengthKm:0} km){(reverse ? " driven the other way" : "")}");
            await LoadStage(ShareLinks.Osrm(r.A, r.B, "driving", reverse));
        }

        void InitRoutes()
        {
            routes = new SavedRouteList(BrowserDom.LocalGet, BrowserDom.LocalSet);
            routes.Changed += ShowRoutes;
            routes.Changed += MyRoutesChanged;   // GameController.RouteShare.cs: a room hears of a new, renamed or deleted route
            prefetch.Breakers = () => breakers;
            prefetch.Busy = () => world != null && world.GetStats().Pending > 0;   // driving's tiles first
            prefetch.Make = PrefetchSourcesOver;
            prefetch.Delay = FrameDelay;   // counted in frames like WaitUntil: no timer behind it
            ShowRoutes();
        }

        /// <summary>Wait <paramref name="ms"/> of real time a frame at a time (Task.Yield resumes on the next frame).</summary>
        static async Task FrameDelay(double ms, CancellationToken ct)
        {
            float until = Time.realtimeSinceStartup + (float)(ms / 1000);
            while (Time.realtimeSinceStartup < until) { ct.ThrowIfCancellationRequested(); await Task.Yield(); }
        }

        /// <summary>The route name typed under the map (trimmed, at most 60 characters), or null when none was typed.</summary>
        public static string TypedName(string typed)
        {
            typed = typed?.Trim();
            if (string.IsNullOrEmpty(typed)) return null;
            return typed.Length > 60 ? typed.Substring(0, 60).TrimEnd() : typed;
        }

        /// <summary>"Lillehammer → Geilo" when both place boxes hold a name, else null (a pin route).</summary>
        static string NamedRoute(List<object> names)
        {
            if (names == null || names.Count < 2 || !(names[0] is string a) || !(names[1] is string b)) return null;
            a = a.Trim(); b = b.Trim();
            return a.Length > 0 && b.Length > 0 ? a + " → " + b : null;
        }

        /// <summary>
        /// The OSRM stage's line: a saved route's stored line when the link is one (no router, so it works offline), else
        /// OSRM; every other OSRM stage is saved to MY ROUTES here once it is routed (its place names, tourist route name or two ends).
        /// </summary>
        async Task<List<LatLon>> StageLine()
        {
            string name = saveAsName;
            saveAsName = null;
            bool reversed = false;
            var saved = link.Kind == ShareLinks.Kind.Osrm ? routes?.FindEitherWay(link.A, link.B, link.Profile, out reversed) : null;
            if (saved != null)
            {
                var line = await SavedLine(saved);
                if (reversed) line?.Reverse();   // ⇄: the same road from the other end
                if (line != null && line.Count >= 2) { RallyLog.Info($"routes: \"{saved.Name}\" drives its saved line{(reversed ? " the other way" : "")} ({line.Count} points, no router)"); return line; }
            }
            var result = await router.Route(link.A, link.B, Profile(link.Profile), cts.Token);
            // Every built route is kept on the device (owner 2026-12-20: "Make sure routes etc are cached on local device when built.
            // This should be indicated in list"; chose "into MY ROUTES"): one from map pins, a National Tourist Route or a shared link
            // goes into MY ROUTES under its tourist route name or its two ends, and its 3D world downloads; the row shows cached %.
            if (routes != null && link.Kind == ShareLinks.Kind.Osrm && result.Coordinates != null && result.Coordinates.Count >= 2)
                await SaveRoute(name ?? RouteNameNow(), link.A, link.B, link.Profile, result.Coordinates, result.DistanceM);
            return result.Coordinates;
        }

        async Task<List<LatLon>> SavedLine(SavedRoute r)
        {
            if (cache == null) return null;
            var bytes = await cache.Fetch(SavedRouteList.GeometryKey(r.Id), () => Task.FromResult<byte[]>(null), "route");
            return bytes == null ? null : Polyline.Decode(Encoding.UTF8.GetString(bytes));
        }

        static double LineLength(IReadOnlyList<LatLon> line)
        {
            double m = 0;
            for (int i = 1; i < line.Count; i++) m += OsrmRouter.Haversine(line[i - 1], line[i]);
            return m;
        }

        /// <summary>Keep a route in MY ROUTES (its line as a pinned cache entry) and start downloading its 3D world.</summary>
        async Task<SavedRoute> SaveRoute(string name, LatLon a, LatLon b, string profile, List<LatLon> line, double lengthM)
        {
            bool first = routes.Routes.Count == 0;
            var r = routes.Add(name, a, b, profile, lengthM > 0 ? lengthM : LineLength(line), DateTime.UtcNow);
            if (cache is GeoCache gc)
            {
                string key = SavedRouteList.GeometryKey(r.Id);
                var text = Encoding.UTF8.GetBytes(Polyline.Encode(line));
                await gc.Fetch(key, () => Task.FromResult(text), "route");
                await gc.Pin(key, r.Id);
            }
            RallyLog.Info($"routes: saved \"{r.Name}\" ({r.LengthM / 1000:0.0} km, {line.Count} points)");
            if (first) AskPersistence();
            StartDownload(r);
            return r;
        }

        /// <summary>
        /// The first saved route asks the browser to keep the store (navigator.storage.persist()), now in every browser: Firefox,
        /// which prompts for it, was not asked at the session start (GameController.Cache.cs). The answer shows in MY ROUTES.
        /// </summary>
        void AskPersistence()
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            if (persisted != true) IdbBackend.RequestPersistence(true, OnPersistence);
#else
            persisted = true;   // files on disk: nothing clears them behind our back
#endif
        }

        /// <summary>1 persistent, 0 refused, 2 not asked (Firefox at the session start), −1 unsupported (IdbBackend.RequestPersistence).</summary>
        void OnPersistence(int state)
        {
            persistState = state;
            persisted = state == 1 ? true : state == 0 ? false : (bool?)null;
            ShowRoutes();
            ShowCacheLine();   // GameController.Cache.cs: the last counted size with the new answer (no second walk of the store)
        }

        /// <summary>Map SAVE ROUTE: route the two pins and keep the route, without leaving the map.</summary>
        async Task SaveRouteFromMap(LatLon a, LatLon b, string profile, List<object> names, string typedName = null)
        {
            var l = ShareLinks.Parse(ShareLinks.Osrm(a, b, profile)).Value;   // the share link's rounding, so DRIVE finds it again
            BrowserDom.MapStatus("Routing the route to save it…");
            var result = await router.Route(l.A, l.B, Profile(profile), cts.Token);
            string name = typedName ?? NamedRoute(names)
                ?? $"{pinRoads[0] ?? Pair(l.A)} → {pinRoads[1] ?? Pair(l.B)}";
            var r = await SaveRoute(name, l.A, l.B, profile, result.Coordinates, result.DistanceM);
            BrowserDom.MapStatus($"Saved “{r.Name}” in MY ROUTES. Its 3D world downloads in the background.");
        }

        static string Pair(LatLon p) => FormattableString.Invariant($"{p.Lat:0.000},{p.Lon:0.000}");

        /// <summary>DRIVE on a MY ROUTES row; <paramref name="reverse"/> (⇄) drives it from its finish to its start, on its saved line read backwards.</summary>
        async void DriveSavedRoute(string id, bool reverse)
        {
            var r = routes.Get(id);
            if (r == null) return;
            RallyLog.Info($"routes: drive \"{r.Name}\"{(reverse ? " the other way" : "")}");
            await LoadStage(ShareLinks.Osrm(r.A, r.B, r.Profile, reverse));
            if (!r.Downloaded) StartDownload(r);
        }

        void RenameSavedRoute(string id, string name)
        {
            if (routes.Rename(id, name)) RallyLog.Info($"routes: renamed to \"{routes.Get(id).Name}\"");
        }

        /// <summary>
        /// DELETE (after its YES in the row): the row goes at once, the download is stopped (a load it shares with driving
        /// may still finish, but pins nothing more) and the route's pins go; its data stays as plain LRU entries.
        /// </summary>
        async void DeleteSavedRoute(string id)
        {
            var r = routes.Get(id);
            if (r == null) return;
            if (downloads.TryGetValue(id, out var d)) d.cancel.Cancel();
            routes.Delete(id);
            if (cache is GeoCache gc) await gc.Unpin(id);
            RallyLog.Info($"routes: deleted \"{r.Name}\"; its {r.Bytes / 1048576.0:0.0} MB stay in the cache as normal entries");
            _ = RefreshCacheInfo();
        }

        void StartDownload(SavedRoute r)
        {
            if (fakeSources || !(cache is GeoCache) || downloads.ContainsKey(r.Id) || routes.Get(r.Id) == null) return;
            var cancel = CancellationTokenSource.CreateLinkedTokenSource(cts.Token);
            var run = Download(r, cancel.Token);
            if (!run.IsCompleted) downloads[r.Id] = (cancel, run);
        }

        async Task Download(SavedRoute r, CancellationToken ct)
        {
            await Task.Yield();   // registered in downloads first
            try
            {
                var line = await SavedLine(r);
                if (line == null) { RallyLog.Warn($"routes: \"{r.Name}\" has no saved line in the cache; it downloads when driven again"); r.Status = "cleared"; return; }
                var tiles = RouteTiles.Along(line.ConvertAll(Proj.ToUtm));
                RallyLog.Info($"routes: downloading \"{r.Name}\": fine {tiles.Fine.Count} · coarse {tiles.Coarse.Count} tiles");
                await prefetch.Run(r, tiles, (GeoCache)cache, () => RouteProgress(), ct);
            }
            catch (OperationCanceledException) { if (r.Status == "downloading") r.Status = "partial"; }
            catch (Exception e) { RallyLog.Warn($"routes: download of \"{r.Name}\" stopped: {e.Message}"); r.Status = "partial"; }
            finally
            {
                downloads.Remove(r.Id);
                if (routes.Get(r.Id) != null) routes.Save();
                _ = RefreshCacheInfo();
            }
        }

        /// <summary>A tile landed: the list (and its progress) is written and shown at most once a second.</summary>
        void RouteProgress()
        {
            if (Time.unscaledTime - routesSavedAt < 1f) return;
            routesSavedAt = Time.unscaledTime;
            routes.Save();
        }

        /// <summary>A download left half done by a reload carries on once the first stage is up, and a partial one asks for its missing tiles again.</summary>
        void ResumeDownloads()
        {
            if (downloadsResumed) return;
            downloadsResumed = true;
            nextRouteRetry = Time.unscaledTime + RouteRetryS;
            foreach (var r in routes.Routes.ToArray()) if (r.Status == "downloading" || r.Status == "partial") StartDownload(r);
        }

        /// <summary>How often a partial route asks for its missing tiles again (s).</summary>
        public const float RouteRetryS = 600f;
        float nextRouteRetry = float.PositiveInfinity;

        /// <summary>
        /// Partial routes fetch their missing tiles again (only those: SavedRoute.Missing), every <see cref="RouteRetryS"/> s from
        /// ShowProgress, or at once (<paramref name="now"/>, the load check's RETRY).
        /// </summary>
        void RetryPartialRoutes(bool now)
        {
            if (routes == null || (!now && Time.unscaledTime < nextRouteRetry)) return;
            nextRouteRetry = Time.unscaledTime + RouteRetryS;
            foreach (var r in routes.Routes.ToArray())
            {
                if (r.Status == "partial") { RallyLog.Info($"routes: \"{r.Name}\" asks for its {r.Missing.Count} missing tiles again"); StartDownload(r); }
                else if (r.Status == "notstored" && cache is GeoCache g && !g.Full) { RallyLog.Info($"routes: \"{r.Name}\" was not stored (cache full); the cache has room now, downloading it again"); StartDownload(r); }
            }
        }

        /// <summary>The player emptied the cache (CLEAR): the downloads and their pins are gone; DRIVE downloads a route again.</summary>
        void OnCacheCleared()
        {
            foreach (var d in downloads.Values) d.cancel.Cancel();
            foreach (var r in routes.Routes) { r.Status = "cleared"; r.FineDone = r.CoarseDone = 0; r.Bytes = 0; }
            routes.Save();
        }

        void ShowRoutes()
        {
            if (routes == null) return;
            string note = persisted == false ? "downloads may be cleared by the browser (storage not made persistent)" : "";
            var json = new List<object>();
            foreach (var r in routes.Routes) json.Add(RouteRow(r));
            BrowserDom.MapSetRoutes(Json.Stringify(json), note);
        }

        /// <summary>A MY ROUTES row for the route screen: id, name, info and its ends a, b ([lat, lon]; DRIVE goes a → b, ⇄ b → a).</summary>
        public static Dictionary<string, object> RouteRow(SavedRoute r) =>
            new Dictionary<string, object> { { "id", r.Id }, { "name", r.Name }, { "info", r.Info() }, { "a", Point(r.A) }, { "b", Point(r.B) }, { "cached", r.Downloaded } };   // cached: ✓ in the list (all of it kept, drives offline)

        /// <summary>A click on a MY ROUTES row: its saved line from the cache goes to the map ("[]" when the cache lost it: the map draws a straight hint).</summary>
        async void ShowSavedLine(string id)
        {
            var r = routes?.Get(id);
            if (r == null) return;
            List<LatLon> line = null;
            try { line = await SavedLine(r); }
            catch (Exception e) { RallyLog.Warn($"routes: line of \"{r.Name}\" unreadable: {e.Message}"); }
            BrowserDom.MapRouteLine(id, Json.Stringify(LinePoints(line)));
        }

        /// <summary>The live sources again, over one download's pinning view of the cache, with driving's query boxes.</summary>
        PrefetchSources PrefetchSourcesOver(IGeoCache c)
        {
            var baked = bundle?.Over(c);   // the bundle's cells pinned for the route like the live answers
            var overpass = new OverpassSource(c, overpassMirrors ??= new OverpassMirrors()) { Contains = cache is GeoCache gc ? gc.Contains : (Func<string, Task<bool>>)null, Bundle = baked };   // the same mirrors and slots as driving
            var demSource = new BundleDem(baked, new KartverketDem(c));   // coarse tiles from the bundle (its cells pinned), the 1 m band from the WCS
            var sr16 = new Sr16Source(c);
            var nvdb = new NvdbSource(c) { Bundle = baked };
            var cameras = new NvdbSpeedCameras(c) { Bundle = baked };
            return new PrefetchSources
            {
                Dem = async (key, ct) =>
                {
                    var grid = await demSource.Fetch(key.Bounds, key.CellM, ct);
                    bool ok = grid != null && grid.N == TileScheduler.Samples;
                    grid?.Dispose();
                    return ok;
                },
                RoadRegion = async (r, ct) => await overpass.FetchRoadsJson(LatLonBounds.Of(r.Bounds), ct) != null,
                OldTile = (b, ct) => overpass.HasOldTile(b),
                Roads = overpass.FetchRoads, Features = overpass.FetchFeatures, Cover = sr16.FetchCover,
                Surfaces = nvdb.FetchSurfaces, Signs = nvdb.FetchSigns, Lights = nvdb.FetchLights, Signals = nvdb.FetchSignals,
                SpeedCameras = async (b, ct) => await cameras.Fetch(b, ct) != null,
                SurfaceBounds = RoadGraph.SurfaceQueryBounds, LightBounds = LightQueryBounds, SignalBounds = SignalQueryBounds,
            };
        }
    }
}
