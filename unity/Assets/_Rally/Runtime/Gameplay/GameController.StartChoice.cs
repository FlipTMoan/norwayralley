using System;
using System.Threading.Tasks;
using Rally.Core;
using Rally.Geo;
using Rally.World;
using UnityEngine;

namespace Rally.Gameplay
{
    /// <summary>
    /// Nothing loads before START ENGINE (owner 2026-12-19, <see cref="StartChoice"/>, tasks/plan_20261219_slow_start.md): the page opens
    /// on the start screen over a generated picture (World/StartBackdrop), with no location asked and no map data fetched. START ENGINE
    /// loads what was chosen: a route (a link's <c>route=</c> / <c>seed=</c>, or one picked on CHOOSE ROUTE, a saved or tourist route), a
    /// spot (<c>drive=</c>, <c>at=</c>, FREE DRIVE HERE on the map), or else free drive where the browser says the player is (asked at that
    /// moment; refused, outside Norway or no answer in 15 s: Karl Johans gate, Oslo). The countdown follows once the start is ready.
    /// A drive the phone dropped, <c>?bench</c>, <c>&amp;qsweep</c> and editor runs load at once (<see cref="StartChoice.LoadsAtOnce"/>);
    /// a friends room's stage loads when the room sends it.
    /// </summary>
    public sealed partial class GameController
    {
        /// <summary>The query START ENGINE will load (null once a stage load started).</summary>
        string pendingQuery;
        Texture2D backdrop;

        /// <summary>Boot: the start screen over the generated picture, nothing loaded; what START will load on its info line.</summary>
        void WaitForStart(string query)
        {
            Pend(query ?? "");
            ApplyLinkState(pendingQuery);   // GameController.Share.cs: the link's car, gearbox, sliding, camera, sound on the start screen; a room link asks now
            var where = StartChoice.Of(pendingQuery);
            int w = Mathf.Max(64, Screen.width), h = Mathf.Max(64, Screen.height);
            float scale = Mathf.Min(1f, StartBackdrop.MaxSide / (float)Mathf.Max(w, h));
            backdrop = StartBackdrop.Texture(Mathf.Max(32, Mathf.RoundToInt(w * scale)), Mathf.Max(32, Mathf.RoundToInt(h * scale)));
            Hud?.SetBackdrop(backdrop);
            ShowLastView();   // GameController.LastView.cs: the previous drive's view replaces it once read (owner 2026-12-19)
            // The opaque picture covers the screen until the world is ready: the main camera rests meanwhile, so a stage load after
            // START gets the frames the hidden world's rendering took (&loadview keeps it on: an A/B switch).
            if (Hud != null && MainCamera != null && !pendingQuery.Contains("loadview")) { MainCamera.enabled = false; cameraRests = true; }
            RallyLog.Info($"start: waiting for START ENGINE, nothing loaded yet (it loads {StartChoice.Words(where)})");
            BrowserDom.LoaderText("Ready: press START ENGINE");
            BrowserDom.LoaderHide();
        }

        /// <summary>A route or spot picked on CHOOSE ROUTE before anything loaded: START ENGINE loads it.</summary>
        bool ChooseForStart(string query)
        {
            if (pendingQuery == null) return false;
            Pend(query);
            Say(status, 4f);
            RallyLog.Info($"start: {StartChoice.Words(StartChoice.Of(query))} chosen, loads at START ENGINE");
            return true;
        }

        /// <summary>The choice START will load: the link (the address bar and the map follow it) and the start screen's line.</summary>
        void Pend(string query)
        {
            pendingQuery = query;
            link = ShareLinks.Parse(query) ?? new ShareLinks.Link(ShareLinks.Kind.Free, DefaultStart, default, "driving", 0);
            anchor = Proj.ToUtm(link.A);
            startHere = ShareLinks.StartsHere(query);
            status = gpsAsked ? "START ENGINE FOLLOWS YOUR GPS" : StartChoice.Prompt(StartChoice.Of(query));   // &track=gps (GameController.Gps.cs)
        }

        /// <summary>
        /// A setting changed on the start screen before anything loaded: START loads the link again, whose old value must not come back (owner 2026-12-24:
        /// a Renault 5 in the address bar stayed the car whatever was chosen). The key goes from the pending link; <paramref name="value"/> puts the new one in.
        /// </summary>
        void SettingChosen(string key, string value = null)
        {
            if (pendingQuery != null) pendingQuery = ShareLinks.With(pendingQuery, key, value);
        }

        /// <summary>
        /// A stage load ended in an error (the route servers silent, no road by a pin): the start screen says so and START ENGINE loads
        /// the same choice again. Until 2026-12-24 the load only stopped: "ROUTING" stayed on the screen for ever and START ENGINE waited for it.
        /// </summary>
        void LoadFailed(string query, Exception e)
        {
            loadWait = null;
            waitingForBuffer = false;
            flow.Reload();   // forgets a START ENGINE pressed while it loaded
            Pend(query);
            retryLoad = true;
            status = StartChoice.Failed(e);
            BrowserDom.LoaderText(status);
        }

        /// <summary>The last load failed: START ENGINE tries it again, in a friends room too.</summary>
        bool retryLoad;

        /// <summary>START ENGINE with nothing loaded: load the choice (asking where the player is first when nothing was chosen), then drive.</summary>
        async void LoadChosenStart()
        {
            string query = pendingQuery;
            pendingQuery = null;
            bool retry = retryLoad;
            retryLoad = false;
            var where = StartChoice.Of(query);
            RallyLog.Info($"start: START ENGINE pressed, loading {StartChoice.Words(where)}");
            if (session != null && !session.Closed && !session.IsHost && !retry)
            {
                RallyLog.Info("start: in a friends room, its stage loads when the host sends it");
                flow.StartEngine();
                return;
            }
            try
            {
                if (where == StartChoice.Where.Here)
                {
                    int gen = loadGeneration;
                    var p = await AskWhereNow(gen);
                    if (gen != loadGeneration) return;   // a stage was picked meanwhile
                    if (p != null) await LoadHere(p.Value, query);
                    else await LoadFromQuery(query, go: true);
                }
                else await LoadFromQuery(query, go: true);
                if (session != null && !session.Closed && session.IsHost && world != null && !(hereFix && !hereSettled)) session.SendRoute(RoomRoute());
            }
            catch (OperationCanceledException) { }
            catch (Exception e) { RallyLog.Error("start: the stage failed: " + e); }
        }

        /// <summary>The main camera rests behind the picture (not with &amp;loadview).</summary>
        bool cameraRests;
        int hiddenDraws, worldMask;
        float nextHidden;
        /// <summary>Seconds between two pictures drawn behind the start picture: the first ones (<see cref="HiddenMask"/>), then the growing world.</summary>
        const float HiddenFirstS = 0.3f, HiddenEveryS = 0.7f;

        /// <summary>
        /// DETAIL RANGE NEAR, every frame: while the picture covers the screen the resting camera draws the growing world now and then. WebGL makes
        /// each shader at its first use, and with a camera that rested all through the load that was every one of them in the first picture:
        /// 2.6 s on a desktop, 14 s in WebKit with nothing cached, a frozen game on a phone (2026-12-24). The first drawings hold little each
        /// (<see cref="HiddenMask"/>), the later ones the world as far as it is in.
        /// </summary>
        void DrawBehindPicture()
        {
            if (!cameraRests || backdrop == null || MainCamera == null || !nearDetail) return;
            bool draw = world != null && world.IsLoaded(Unity.Mathematics.float2.zero) && Time.unscaledTime >= nextHidden;
            if (draw)
            {
                if (hiddenDraws == 0) { Style?.ApplyAntialiasing(MainCamera); worldMask = MainCamera.cullingMask; }
                MainCamera.cullingMask = HiddenMask(hiddenDraws, worldMask);
                hiddenDraws++;
                nextHidden = Time.unscaledTime + (HiddenMask(hiddenDraws, worldMask) == worldMask ? HiddenEveryS : HiddenFirstS);
            }
            MainCamera.enabled = draw;
        }

        /// <summary>What the <paramref name="n"/>th hidden drawing holds: nothing but the sky (post-processing alone), then one layer at a time, then all.</summary>
        public static int HiddenMask(int n, int world)
        {
            if (n == 0) return 0;
            int[] layers = { RallyLayers.Buildings, RallyLayers.Water, RallyLayers.Props, 0 };   // 0: Default, the terrain, roads and trees
            return n <= layers.Length ? world & (1 << layers[n - 1]) : world;
        }

        /// <summary>The car stands: one more picture behind the start picture, with the car in it, before that goes.</summary>
        async Task DrawnWithTheCar()
        {
            if (hiddenDraws == 0) return;
            int before = hiddenDraws = Mathf.Max(hiddenDraws, 8);   // past the first ones: the whole world
            nextHidden = 0f;
            await WaitUntil(() => hiddenDraws > before, 5f);
            await Task.Yield();
        }

        /// <summary>The world is ready: the picture goes (the start screen now lies over the world).</summary>
        void DropBackdrop()
        {
            if (backdrop == null) return;
            if (hiddenDraws > 0 && MainCamera != null) MainCamera.cullingMask = worldMask;
            cameraRests = false;
            if (MainCamera != null && !MainCamera.enabled)
            {
                MainCamera.enabled = true;
                Style?.ApplyAntialiasing(MainCamera);   // WorldStyleSO.Apply in CreateWorld found no Camera.main while it rested
            }
            Hud?.SetBackdrop(null);
            Destroy(backdrop);
            backdrop = null;
        }
    }
}
