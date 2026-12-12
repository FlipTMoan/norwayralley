using System;
using System.Threading;
using Rally.Core;
using Rally.Geo;
using UnityEngine;

namespace Rally.Gameplay
{
    /// <summary>
    /// The local cache as the player sees it (owner, 2026-12-11: cached data stays on the machine "unless versioning requires it or
    /// user asks for it"): the line under the start screen, the LOCAL CACHE rows of SETTINGS (CLEAR CACHE, KEEP MY ROUTES and
    /// CLEAR ALL CACHE, each pressed twice), the debug window's cache line, the browser's persistent-storage answer and the
    /// version sweep (Geo/Cache/CacheVersions) once a session.
    /// Persistent storage: asked when the first stage's sources are made (the first cache write), so the browser never clears the
    /// store under storage pressure. Chrome, Edge and Safari answer silently (Chrome grants it to sites used often or
    /// bookmarked; a refusal is asked again next session); Firefox shows a permission prompt, so it is asked only at the first
    /// SAVE ROUTE, when the player has chosen to keep something (IdbBackend.RequestPersistence).
    /// </summary>
    public sealed partial class GameController
    {
        /// <summary>The browser's persistent-storage answer: −3 not asked yet, −1 unsupported, 0 refused, 1 persistent, 2 not asked (Firefox).</summary>
        int persistState = -3;
        string cacheLine = "";
        CacheStats? lastCacheStats;
        string cacheArmed;
        float cacheArmedUntil;
        bool cacheSwept;
        string sweepNote = "";
        /// <summary>Seconds a first press of a CLEAR waits for the confirming second press.</summary>
        public const float CacheConfirmS = 5f;
        /// <summary>The version sweep starts this long after the first stage is ready, so it never competes with the start's loading.</summary>
        public const float SweepDelayS = 30f;

        static string PersistText(int state)
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            switch (state)
            {
                case 1: return "persistent";
                case 0: return "not persistent (the browser may clear it when the disk runs low)";
                case 2: return "not persistent yet (Firefox asks at the first SAVE ROUTE)";
                case -1: return "persistence not supported by this browser";
                default: return "persistence not asked yet";
            }
#else
            return "files on disk";
#endif
        }

        /// <summary>"6712 items, 903.4 MB (12.0 MB for MY ROUTES) · persistent", with FULL when new answers are not stored.</summary>
        static string CacheLine(CacheStats st, int persist)
            => $"{st.Entries} items, {st.Bytes / 1048576.0:0.0} MB" + (st.PinnedBytes > 0 ? $" ({st.PinnedBytes / 1048576.0:0.0} MB for MY ROUTES)" : "")
               + " · " + PersistText(persist)
               + (st.Full ? " · FULL: new map data is not stored, CLEAR frees room" : "");

        /// <summary>The start screen's cache line and the SETTINGS rows from the last counted <see cref="CacheStats"/> (counting walks the
        /// whole store, so a new persistence answer only re-words it).</summary>
        void ShowCacheLine()
        {
            if (Hud == null || lastCacheStats == null) return;
            cacheLine = CacheLine(lastCacheStats.Value, persistState);
            Hud.SetCacheInfo("Local cache: " + cacheLine);
            ShowCacheButtons();
        }

        /// <summary>The debug window's cache line.</summary>
        string CacheDebug()
        {
            string full = cache is GeoCache gc && gc.Full ? $"   FULL ({gc.FullWhy})" : "";
            return $"cache {(cacheLine.Length > 0 ? cacheLine : "-")}{full}{(sweepNote.Length > 0 ? "   sweep " + sweepNote : "")}\n";
        }

        /// <summary>
        /// A CLEAR was pressed: the footer's CLEAR (<c>cacheClear</c>, all) or a SETTINGS row (<c>cacheAllBtn</c>, <c>cacheKeepBtn</c>).
        /// The first press arms it (the button asks to be pressed again), a second press within <see cref="CacheConfirmS"/> clears.
        /// </summary>
        void CacheClearPressed(string which)
        {
            if (cacheArmed == which && Time.unscaledTime < cacheArmedUntil)
            {
                cacheArmed = null;
                ShowCacheButtons();
                if (which == "cacheKeepBtn") ClearCacheKeepRoutes(); else ClearCache();
                return;
            }
            cacheArmed = which;
            cacheArmedUntil = Time.unscaledTime + CacheConfirmS;
            ShowCacheButtons();
            DisarmLater(which);
        }

        async void DisarmLater(string which)
        {
            await FrameDelay(CacheConfirmS * 1000 + 100, CancellationToken.None);
            if (cacheArmed == which && Time.unscaledTime >= cacheArmedUntil) { cacheArmed = null; ShowCacheButtons(); }
        }

        void ShowCacheButtons()
        {
            if (Hud == null) return;
            Hud.SetSetting("cacheClear", cacheArmed == "cacheClear" ? "SURE? CLEAR ALL" : "CLEAR");
            Hud.SetSetting("cacheKeepBtn", cacheArmed == "cacheKeepBtn" ? "PRESS AGAIN: CLEAR, KEEP MY ROUTES" : "CLEAR CACHE, KEEP MY ROUTES",
                "Local cache: " + (cacheLine.Length > 0 ? cacheLine : "…") + ". Kept until you clear it; only entries of old data versions are removed on their own");
            Hud.SetSetting("cacheAllBtn", cacheArmed == "cacheAllBtn" ? "PRESS AGAIN: CLEAR ALL" : "CLEAR ALL CACHE",
                "also MY ROUTES' downloads (DRIVE downloads a route again)");
        }

        /// <summary>CLEAR CACHE, KEEP MY ROUTES (SETTINGS), confirmed: every entry no saved route pins goes.</summary>
        async void ClearCacheKeepRoutes()
        {
            if (!(cache is GeoCache gc)) return;
            try { await gc.ClearUnpinned(); }
            catch (Exception e) { RallyLog.Warn("cache: clear skipped (" + e.Message + ")"); }
            RetryPartialRoutes(true);   // a route not stored while the cache was full downloads again now that there is room
            await RefreshCacheInfo();
            ShowCacheButtons();
        }

        /// <summary>
        /// Once a session, <see cref="SweepDelayS"/> after the first stage is ready: entries of data versions no reader asks for any
        /// more (CacheVersions: old road-region versions, bundle files of an older folder stamp, past weather hours) are removed in
        /// batches between frames. A saved route that had pinned any of them downloads again (only what is missing is fetched).
        /// </summary>
        async void StartCacheSweep()
        {
            if (cacheSwept || fakeSources || !(cache is GeoCache gc)) return;
            cacheSwept = true;
            try
            {
                await FrameDelay(SweepDelayS * 1000, cts.Token);
                var stale = bundle != null ? await bundle.StaleRule() : null;
                var now = DateTime.UtcNow;
                var r = await gc.Sweep(e => CacheVersions.Obsolete(e, now) || (stale != null && e.Kind == "bundle" && stale(e.Key)),
                    "old data versions (road regions, bundle stamps, weather hours)", () => FrameDelay(50, cts.Token));
                sweepNote = r.Entries > 0 ? $"removed {r.Entries} old-version entries ({r.Bytes / 1048576.0:0.0} MB)" : "nothing old";
                if (r.Entries == 0) RallyLog.Info("cache: version sweep found nothing old");
                foreach (var id in r.Pins)
                {
                    var route = routes?.Get(id);
                    if (route == null) continue;
                    RallyLog.Info($"routes: \"{route.Name}\" had data of an older version; downloading what is missing");
                    StartDownload(route);
                }
                if (r.Entries > 0) _ = RefreshCacheInfo();
            }
            catch (OperationCanceledException) { cacheSwept = false; }
            catch (Exception e) { RallyLog.Info("cache: version sweep skipped (" + e.Message + ")"); }
        }
    }
}
