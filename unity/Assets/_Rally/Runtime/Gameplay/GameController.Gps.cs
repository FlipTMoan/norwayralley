using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Rally.Core;
using Rally.Geo;
using Rally.Roads;
using Rally.Vehicle;
using Rally.World;
using Unity.Mathematics;
using UnityEngine;

namespace Rally.Gameplay
{
    /// <summary>
    /// GPS tracking mode (owner 2026-12-26: "Add a tracking mode where game uses GPS to place car at the right spot in right direction w bcontinous tracking";
    /// tasks/plan_20261226_gps_tracking.md): FOLLOW MY GPS on the start screen, or START ENGINE on a <c>&amp;track=gps</c> link, for a passenger with a phone or tablet in a real
    /// car. The device's positions (geo.jslib) go through <see cref="GpsFollower"/>, which gives a pose on the road for every frame; the car is
    /// put there (<see cref="CarController.Moved"/>), with no physics, contacts, animals, fines, roadworks or clock. STOP FOLLOWING hands over the wheel right there.
    /// Privacy: the position is used on this page only. It is not in the address bar, the LOG (0.01° at most), SHARE or a friends' room (refused while the mode is on);
    /// what it fetches is the map pieces every drive there fetches.
    /// </summary>
    public sealed partial class GameController
    {
        /// <summary>A leap longer than this (m) loads the place as a new start (another valley's map, weather and sun); a shorter one goes there in the dark.</summary>
        const double GpsReloadM = 5000;
        const float GpsFadeS = 0.3f, GpsDarkMostS = 20f;

        bool gpsOn, gpsAsked;
        int gpsTurn, gpsState;
        GpsFollower gps;
        RoadGraph gpsRoads;
        GpsFix gpsLast; bool gpsHas;
        /// <summary>The car is on its way to where the real one is: 1 the picture goes dark, 2 it is there, and the ground and roads load.</summary>
        int gpsLeap;
        bool gpsLoading;
        float gpsDark, gpsWaited, gpsAheadAt, gpsLogAt;
        double gpsFrame;
        int gpsCame, gpsDropped;
        GpsPose gpsPose;
        readonly List<double2> gpsAhead = new List<double2>();

        /// <summary>The device's position moves the car (tests, tools).</summary>
        public bool FollowingGps => gpsOn;

        void WireGps()
        {
            gpsAsked = GpsFromQuery(BrowserDom.UrlParams());
            Hud.GpsClicked += () => { if (gpsOn) StopGps("STOPPED FOLLOWING: YOU DRIVE NOW"); else FollowGps(); };
        }

        /// <summary>The link's <c>&amp;track=gps</c>. Pure, for tests.</summary>
        public static bool GpsFromQuery(string query) => Array.IndexOf((query ?? "").TrimStart('?').Split('&'), "track=gps") >= 0;

        /// <summary>FOLLOW MY GPS: the browser asks the player now; with the first position the world there loads (unless it is loaded), and the car follows.</summary>
        async void FollowGps()
        {
            if (session != null && !session.Closed) { Say("LEAVE THE FRIENDS ROOM FIRST", 5f); return; }
            int turn = ++gpsTurn;
            gpsOn = true; gpsHas = false; gps = null; gpsRoads = null; gpsLeap = 0; gpsLoading = false; gpsState = -1; gpsCame = gpsDropped = 0; gpsPose = default;
            BrowserDom.GpsWatch(true);
            Hud?.SetGps(true);
            if (world == null) status = "WAITING FOR GPS";
            RallyLog.Info("gps: FOLLOW MY GPS, asking the browser");
            float asked = Time.realtimeSinceStartup;
            // A rough first position is no use for the road, but after a while it does for the map.
            await WaitUntil(() => turn != gpsTurn || gpsHas && (gpsLast.Accuracy <= GpsFilter.WorstAccuracy || Time.realtimeSinceStartup - asked > 12f));
            if (turn != gpsTurn) return;
            var here = Proj.ToLatLon(new Utm33(gpsLast.P.x, gpsLast.P.y));
            RallyLog.Info(FormattableString.Invariant($"gps: first position after {Time.realtimeSinceStartup - asked:0.0} s, near {here.Lat:0.00}, {here.Lon:0.00}, accuracy about {gpsLast.Accuracy:0} m"));
            var mask = await NorwayMask();
            if (turn != gpsTurn) return;
            if (!(mask != null ? LocatedStart.Covered(here, mask) : LocatedStart.Covered(here, NorwayOutline.Rings, LocatedStart.OutlineBuffer))) { StopGps("OUTSIDE NORWAY: NO ROADS HERE"); return; }
            Say("FOR PASSENGERS, NOT FOR THE DRIVER", 7f);
            if (car != null && route != null && route.Free && math.distance(gpsLast.P, CarAt()) < GpsReloadM)
            {
                startHere = hereFix = hereSettled = true;   // from now on the player's own place: not in the address bar or the LOG (GameController.StartHere.cs)
                StartEngine();
            }
            else await LoadAtGps(turn);
        }

        double2 CarAt() { var u = FloatingOrigin.ToUtm(car.State.Pos); return new double2(u.E, u.N); }

        /// <summary>The world loaded where the device is, as free drive from there (GameController.StartHere.cs), the engine on as soon as it is in.</summary>
        async Task LoadAtGps(int turn)
        {
            gpsLoading = true;
            try { await LoadHere(Proj.ToLatLon(new Utm33(gpsLast.P.x, gpsLast.P.y)), ShareLinks.Compose(link, ShareState(false), false)); }
            catch (OperationCanceledException) { }
            catch (Exception e) { RallyLog.Error("gps: the place did not load: " + e.Message); if (turn == gpsTurn) StopGps(null); }
            finally { if (turn == gpsTurn) gpsLoading = false; }
        }

        /// <summary>The mode off: the watch ended, the screen may sleep, and the car is the player's, rolling as it was.</summary>
        void StopGps(string say)
        {
            if (!gpsOn) return;
            gpsOn = gpsAsked = gpsLoading = false; gpsTurn++;
            BrowserDom.GpsWatch(false);
            BrowserDom.UrlReplace(ShareLinks.Without(BrowserDom.UrlParams(), "track"));
            if (car != null)
            {
                car.Moved = null;
                car.Shield = Recovery.ShieldSeconds;
                if (gpsLeap == 2) car.ResetTo(car.State.Pos.xz, car.State.Yaw);
            }
            if (gpsDark > 0f) { gpsDark = 0f; Hud?.SetViewFade(0f); }
            gpsLeap = 0; gps = null; gpsRoads = null;
            world?.Scheduler.SetPrefetchPath(new List<Utm33>());
            worksRead = false;        // the made-up roadworks again, on the tiles that come (GameController.Roadworks.cs)
            ResetFreeWildlife();
            Hud?.SetGps(false);
            if (world == null && pendingQuery != null) status = StartChoice.Prompt(StartChoice.Of(pendingQuery));
            if (say != null) Say(say, 5f);
            RallyLog.Info("gps: off" + (say != null ? " (" + say.ToLowerInvariant() + ")" : ""));
        }

        /// <summary>Update, every frame: the positions that have come, and a car that is there taken over.</summary>
        void UpdateGps()
        {
            if (!gpsOn) return;
            int state = BrowserDom.GpsState();
            if (state != gpsState)
            {
                gpsState = state;
                if (state == 3) { StopGps("NO PERMISSION FOR YOUR POSITION"); return; }
                if (state == 4) { StopGps("NO GPS IN THIS BROWSER"); return; }
                if (state == 5) RallyLog.Info("gps: the device has no position now");
            }
            if (roads != null && gpsRoads != roads)
            {
                gpsRoads = roads;
                gps = new GpsFollower(roads);
                if (gpsHas) gps.Take(gpsLast);
            }
            while (BrowserDom.GpsNext())
            {
                var at = new LatLon(BrowserDom.GpsValue(1), BrowserDom.GpsValue(2));
                var u = Proj.ToUtm(at);
                double v = BrowserDom.GpsValue(4);
                gpsLast = new GpsFix { Time = BrowserDom.GpsValue(0), P = new double2(u.E, u.N), Accuracy = BrowserDom.GpsValue(3), Speed = v >= 0 ? v : double.NaN, Course = Way(at, BrowserDom.GpsValue(5)), Facing = Way(at, BrowserDom.GpsValue(6)) };
                gpsHas = true; gpsCame++;
                if (gps != null && !gps.Take(gpsLast)) gpsDropped++;
            }
            if (car == null) return;
            if (car.Moved == null)
            {
                car.Moved = MoveByGps;
                car.Repair(); car.Hold.Off(); car.Engine.Reset();
                gpsLeap = 1; gpsFrame = 0;
                actors?.Clear(); ClearPeople();
                worksRead = true; worksOn = false; ForgetWorks();   // no made-up roadworks across the real car's way
            }
            if (flow.Phase == Phase.Countdown) flow.Update(flow.Countdown);   // nobody to count down for
            if (gps != null && Time.unscaledTime >= gpsAheadAt)
            {
                gpsAheadAt = Time.unscaledTime + 2f;
                gps.Ahead(2500, 40, gpsAhead);
                var path = new List<Utm33>(gpsAhead.Count);
                foreach (var p in gpsAhead) path.Add(new Utm33(p.x, p.y));
                world?.Scheduler.SetPrefetchPath(path);
            }
            if (Time.unscaledTime < gpsLogAt) return;
            gpsLogAt = Time.unscaledTime + 30f;
            RallyLog.Info(FormattableString.Invariant($"gps: {gpsCame} positions, {gpsDropped} not used, accuracy {gpsLast.Accuracy:0} m; the car {(gpsPose.OnRoad ? gpsPose.Tunnel ? "in a tunnel" : "on a road" : "off the roads")} at {gpsPose.Speed * 3.6f:0} km/h"));
        }

        /// <summary>A course from true north (degrees, negative: unknown) as a way in the map's grid.</summary>
        static double2 Way(LatLon at, double degrees)
        {
            if (!(degrees >= 0)) return double2.zero;
            float yaw = ShareLinks.GridYaw(at, degrees);
            return new double2(math.sin(yaw), math.cos(yaw));
        }

        /// <summary>CarController.Moved: where the car is this frame. After a leap the picture goes dark, the place loads round the car, and it lights up again.</summary>
        CarTrack? MoveByGps(float frame)
        {
            if (gps == null || gpsLoading && flow.Phase == Phase.Loading) return null;
            double now = BrowserDom.GpsNow();
            float dt = gpsFrame > 0 ? (float)math.clamp(now - gpsFrame, 0, 0.5) : frame;
            gpsFrame = now;
            gpsPose = gps.Update(now, dt);
            if (!gpsPose.Valid) return null;
            var u = new Utm33(gpsPose.P.x, gpsPose.P.y);
            var to = new CarTrack { XZ = FloatingOrigin.ToWorldXZ(u), Yaw = gpsPose.Yaw, Speed = gpsPose.Speed, Level = gpsPose.OnRoad ? gpsPose.RoadY : float.NaN, OnRoad = gpsPose.OnRoad };
            if (gpsPose.Jump && gpsLeap == 0) gpsLeap = 1;
            if (gpsLeap == 0)
            {
                if (gpsDark > 0f) { gpsDark = Mathf.MoveTowards(gpsDark, 0f, dt / GpsFadeS); Hud?.SetViewFade(gpsDark); }
                return to;
            }
            if (gpsLeap == 1)
            {
                double far = math.distance(gpsPose.P, CarAt());
                if (far < 3) { gpsLeap = 0; return to; }   // it stands there already
                gpsDark = Mathf.MoveTowards(gpsDark, 1f, dt / GpsFadeS);
                Hud?.SetViewFade(gpsDark);
                if (gpsDark < 1f) return null;
                if (far > GpsReloadM && !gpsLoading) { RallyLog.Info(FormattableString.Invariant($"gps: {far / 1000:0} km away, loading there")); gpsDark = 0f; Hud?.SetViewFade(0f); _ = LoadAtGps(gpsTurn); return null; }
                RallyLog.Info(FormattableString.Invariant($"gps: the car put {far:0} m away"));
                gpsLeap = 2; gpsWaited = 0f;
                car.ResetTo(to.XZ, to.Yaw, to.Level);
                return to;
            }
            gpsWaited += dt;
            bool there = world.IsLoaded(to.XZ) && TileReady(TileKey.At(TileKind.Coarse, u));
            if (gpsWaited > 0.8f && there || gpsWaited > GpsDarkMostS) gpsLeap = 0;
            return to;
        }

        /// <summary>HOST, JOIN: no room gets the device's place.</summary>
        bool RoomRefusedByGps()
        {
            if (gpsOn) Say("STOP FOLLOWING YOUR GPS FIRST", 5f);
            return gpsOn;
        }

        /// <summary>The status line while following: what is wrong with the signal, else null.</summary>
        string GpsLine()
        {
            if (!gpsOn || gpsLoading) return null;
            if (!gpsHas) return gpsState == 5 ? "NO GPS SIGNAL YET" : "WAITING FOR GPS";
            if (gpsLeap == 2 && gpsWaited > 1f) return "LOADING THE ROAD";
            double silent = gps?.Silent(BrowserDom.GpsNow()) ?? 0;
            if (gpsPose.Tunnel && silent > 4) return "TUNNEL: GOING ON WITHOUT GPS";
            if (gpsLast.Accuracy > GpsFilter.WorstAccuracy) return FormattableString.Invariant($"WEAK GPS SIGNAL: {math.min(gpsLast.Accuracy, 9999):0} M");
            return silent > 20 ? "NO GPS SIGNAL" : silent > 5 || gpsLast.Accuracy > 50 ? "WEAK GPS SIGNAL" : null;
        }
    }
}
