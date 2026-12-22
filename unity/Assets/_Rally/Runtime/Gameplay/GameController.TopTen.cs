using System;
using System.Collections.Generic;
using System.Globalization;
using Rally.Core;
using Rally.Geo;
using Rally.Net;
using Rally.UI;
using Rally.Vehicle;
using UnityEngine;

namespace Rally.Gameplay
{
    /// <summary>
    /// The route top 10, merged between friends (tasks/plan_20261213_route_top10.md). A route stage with a fixed start and
    /// finish (START / FINISH, MY ROUTES, a National Tourist Route; the way driven counts) keeps the ten best drivers on this device
    /// (localStorage <c>rally.top10</c>, Core/TopTen, Net/TopTenCodec), one best run per player id (<c>rally.playerId</c>, made once)
    /// under the SETTINGS > NAME (<c>rally.name</c>). A finish that is not a retirement counts; RECOVER is allowed (it costs time).
    /// A run with LEARNER on at any moment is a learner run: only this player's single best one per route is kept, marked L, never
    /// replacing a normal best and never sent to or taken from friends. In a room every player sends the room route's normal list
    /// on join, after a finish and after a route change (<c>top10</c>); everyone merges and saves. Endless and free drive have no list.
    /// </summary>
    public sealed partial class GameController
    {
        TopTenStore top10;
        string playerId, playerName, top10Armed;
        float top10ArmedUntil;

        /// <summary>WireSettings: the saved lists, the player id and name, the panel's events, and the run's learner flag.</summary>
        void WireTopTen()
        {
            top10 = TopTenCodec.Load(BrowserDom.LocalGet("rally.top10"));
            playerId = BrowserDom.LocalGet("rally.playerId");
            if (string.IsNullOrEmpty(playerId) || playerId.Length > 40)
            {
                playerId = Guid.NewGuid().ToString("N").Substring(0, 16);
                BrowserDom.LocalSet("rally.playerId", playerId);
            }
            playerName = TopTen.CleanName(BrowserDom.LocalGet("rally.name")) ?? RoomCodes.MakeCallsign();
            Hud.SetName(playerName);
            Hud.NameTyped += OnNameTyped;
            Hud.TopTenRouteClicked += key => ShowRouteTopTen(key, null, true);
            Hud.TopTenBackClicked += ShowTopTenIndex;
            flow.PhaseChanged += OnTopTenPhase;
            WireFinishCard();
        }

        void OnNameTyped(string typed)
        {
            var name = TopTen.CleanName(typed);
            if (name == null || name == playerName) { Hud.SetName(playerName); return; }
            playerName = name;
            BrowserDom.LocalSet("rally.name", name);
            if (session != null) session.Name = name;
            Hud.SetName(name);
            RallyLog.Info($"top10: name {name}");
        }

        /// <summary>The key of the route being driven, null on endless and free drive.</summary>
        string RouteKeyNow()
        {
            if (flow.FreeDrive || stage == null || (link.Kind != ShareLinks.Kind.Osrm && link.Kind != ShareLinks.Kind.Demo)) return null;
            return TopTen.RouteKey(link.Kind == ShareLinks.Kind.Demo ? "demo" : link.Profile, link.A.Lat, link.A.Lon, link.B.Lat, link.B.Lon);
        }

        /// <summary>The route's name: the MY ROUTES name, the National Tourist Route's name, else its two ends.</summary>
        string RouteNameNow()
        {
            if (link.Kind == ShareLinks.Kind.Osrm && routes?.FindEitherWay(link.A, link.B, link.Profile, out bool reversed) is SavedRoute saved)
                return reversed ? saved.Name + " (reversed)" : saved.Name;
            if (touristRoutes != null)
                foreach (var t in touristRoutes)
                {
                    if (Near(t.A, link.A) && Near(t.B, link.B)) return t.Name;
                    if (Near(t.B, link.A) && Near(t.A, link.B)) return t.Name + " (reversed)";
                }
            return string.Format(CultureInfo.InvariantCulture, "{0:0.000}, {1:0.000} → {2:0.000}, {3:0.000}", link.A.Lat, link.A.Lon, link.B.Lat, link.B.Lon);
        }

        static bool Near(LatLon a, LatLon b) => Math.Abs(a.Lat - b.Lat) < 1e-5 && Math.Abs(a.Lon - b.Lon) < 1e-5;

        void OnTopTenPhase(Phase p)
        {
            OnFinishCardPhase(p);   // GameController.FinishCard.cs: over the line, TopTenFinish and the time card
            Hud?.SetRouteName(NamedRouteNow());   // upper left while driving (owner 2026-12-16)
        }

        /// <summary>A named route's name (MY ROUTES or a National Tourist Route), else null: an unnamed stage shows nothing.</summary>
        string NamedRouteNow()
        {
            if (RouteKeyNow() == null) return null;
            string n = RouteNameNow();
            return n.Contains("→") ? null : n;
        }

        string startTitleShown = "";
        float startTitleNext;

        /// <summary>
        /// The start screen's title: a named route chosen (MY ROUTES or a National Tourist Route, loaded or only picked for START) puts
        /// its name in place of NORWAY under GRAND TOUR (owner 2026-12-20); anything else shows NORWAY.
        /// </summary>
        void UpdateStartTitle()
        {
            if (UnityEngine.Time.unscaledTime < startTitleNext) return;   // twice a second: the name lookup builds a string
            startTitleNext = UnityEngine.Time.unscaledTime + 0.5f;
            ShowRouteButton();
            string n = null;
            if (link.Kind == ShareLinks.Kind.Osrm || link.Kind == ShareLinks.Kind.Demo)
            {
                n = RouteNameNow();
                if (n.Contains("→")) n = null;
            }
            n ??= "";
            if (n == startTitleShown) return;
            startTitleShown = n;
            Hud?.SetStartTitle(n);
        }

        /// <summary>The name given on CHOOSE ROUTE to the start picked there (a searched place, a typed or place-made route name), and that start.</summary>
        string pickedName;
        LatLon pickedAt;
        string routeButtonShown;

        /// <summary>The route button says what is chosen (<see cref="StartChoice.ButtonText"/>): its name, else the nearest places'.</summary>
        void ShowRouteButton()
        {
            // A link with only at= (a spot without drive=) leaves link at the default start: its own position counts.
            var spot = pendingQuery != null && ShareLinks.Parse(pendingQuery) == null ? ShareLinks.ParseState(pendingQuery).At : null;
            var from = spot?.Pos ?? link.A;
            bool ends = link.Kind == ShareLinks.Kind.Osrm || link.Kind == ShareLinks.Kind.Demo;
            var where = startHere ? StartChoice.Where.Here : link.Kind == ShareLinks.Kind.Free ? StartChoice.Where.Spot : StartChoice.Where.Route;
            string key = FormattableString.Invariant($"{where} {from.Lat} {from.Lon} {link.B.Lat} {link.B.Lon} {pickedName} {routes?.Routes.Count} {touristRoutes?.Count}");
            if (key == routeButtonShown) return;
            routeButtonShown = key;
            string name = ends ? RouteNameNow() : null;
            if (name != null && name.Contains("→") && name.Contains(link.A.Lat.ToString("0.000", CultureInfo.InvariantCulture))) name = null;   // only its two coordinates
            if (name == null && pickedName != null && Near(pickedAt, from)) name = pickedName;
            Hud?.SetRouteButton(StartChoice.ButtonText(where, name, PlaceNames.Nearest(from), ends ? PlaceNames.Nearest(link.B) : null));
        }

        void SaveTopTen()
        {
            if (top10.ReadOnly) return;   // a newer game's save: left as it is
            top10.Trim();
            BrowserDom.LocalSet("rally.top10", TopTenCodec.Save(top10));
        }

        /// <summary>A finished run onto the route's list; the time card's TOP 10 shows it.</summary>
        void TopTenFinish()
        {
            string key = RouteKeyNow();
            if (key == null) return;
            var route = top10.Get(key, RouteNameNow());
            route.Last = NowMs();
            var e = new TopTenEntry
            {
                Name = playerName, Player = playerId, TimeMs = Math.Round(flow.TotalTime * 1000), Car = car != null ? Garage.Info(car.Kind).Name : "",
                Tyres = WinterRoads.ToQuery(tyres), Date = NowMs(), Version = Application.version, Learner = flow.LearnerRun,
                Splits = record.Splits.Length == 0 || Array.Exists(record.Splits, float.IsNaN) ? null : Array.ConvertAll(record.Splits, t => (double)Math.Round(t * 1000)),
            };
            int place = TopTen.Add(route, e);
            SaveTopTen();
            RallyLog.Info($"top10: {route.Name} {HudController.Clock(flow.TotalTime)}{(flow.LearnerRun ? " (learner)" : "")} → {(place >= 0 ? (flow.LearnerRun ? "learner best" : $"place {place + 1}") : "no change")}");
            string summary;
            if (flow.LearnerRun) summary = place >= 0 ? "NEW LEARNER BEST · learner runs show with L and stay on this device" : "LEARNER RUN · not faster than your learner best";
            else
            {
                int at = route.Entries.FindIndex(x => x.Player == playerId);
                summary = place >= 0 ? $"NEW BEST · #{place + 1} OF {route.Entries.Count}" : at >= 0 ? $"NOT YOUR BEST · YOU ARE #{at + 1} OF {route.Entries.Count}" : "NOT IN THE TOP 10";
            }
            finishSummary = $"FINISHED {HudController.Clock(flow.TotalTime)} · {summary}";   // TOP 10 on the time card
            if (!flow.LearnerRun) SendTopTen();
        }

        static double NowMs() => (DateTime.UtcNow - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalMilliseconds;

        /// <summary>A route's list in the panel (the finish screen, or from the index with BACK).</summary>
        void ShowRouteTopTen(string key, string summary, bool back)
        {
            if (Hud == null || !top10.Routes.TryGetValue(key, out var route)) return;
            var rows = new List<HudController.TopTenRow>();
            foreach (var (place, e) in TopTen.Rows(route, playerId))
            {
                var d = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddMilliseconds(e.Date).ToLocalTime();
                rows.Add(new HudController.TopTenRow
                {
                    Place = place > 0 ? place.ToString(CultureInfo.InvariantCulture) : "", Name = e.Name, Time = HudController.Clock((float)(e.TimeMs / 1000)),
                    Car = e.Car, Date = d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), Learner = e.Learner, Mine = e.Player == playerId,
                });
            }
            if (summary == null)
            {
                int at = route.Entries.FindIndex(x => x.Player == playerId);
                summary = at >= 0 ? $"YOU ARE #{at + 1} OF {route.Entries.Count}" : "";
            }
            Hud.SettingsVisible = false;
            Hud.ShowTopTen("TOP 10 · " + route.Name, summary, rows, back);
        }

        /// <summary>SETTINGS > TOP 10 LISTS: every route with a list, newest driven first.</summary>
        void ShowTopTenIndex()
        {
            var keys = new List<string>(top10.Routes.Keys);
            keys.Sort((a, b) => top10.Routes[b].Last.CompareTo(top10.Routes[a].Last));
            var items = new List<(string, string)>();
            foreach (var k in keys)
            {
                var r = top10.Routes[k];
                if (r.Entries.Count == 0 && r.Learner == null) continue;
                string text = r.Name;
                if (r.Entries.Count > 0) text += $"   {HudController.Clock((float)(r.Entries[0].TimeMs / 1000))} {r.Entries[0].Name}";
                int at = r.Entries.FindIndex(x => x.Player == playerId);
                if (at >= 0) text += $"   you #{at + 1}";
                else if (r.Learner != null) text += "   you: L only";
                items.Add((k, text));
            }
            Hud.SettingsVisible = false;
            Hud.ShowTopTenIndex(items);
        }

        /// <summary>SETTINGS rows: TOP 10 LISTS opens the index, CLEAR TOP 10 LISTS (press twice) empties them.</summary>
        void StepTopTen(string name)
        {
            if (name == "top10Btn") { ShowTopTenIndex(); return; }
            if (top10Armed == name && Time.unscaledTime < top10ArmedUntil)
            {
                top10Armed = null;
                top10.Routes.Clear();
                top10.ReadOnly = false;   // cleared on purpose: this game's format from now on
                SaveTopTen();
                RallyLog.Info("top10: all lists cleared (settings)");
                return;
            }
            top10Armed = name;
            top10ArmedUntil = Time.unscaledTime + 4f;
        }

        /// <summary>The SETTINGS notes of the TOP 10 rows.</summary>
        void RefreshTopTenSettings()
        {
            if (top10 == null) return;   // before WireTopTen
            int n = 0; foreach (var r in top10.Routes.Values) if (r.Entries.Count > 0 || r.Learner != null) n++;
            Hud.SetSetting("top10Btn", null, n == 0 ? "no lists yet" : $"{n} route{(n > 1 ? "s" : "")}");
            bool armed = top10Armed == "top10ClearBtn" && Time.unscaledTime < top10ArmedUntil;
            Hud.SetSetting("top10ClearBtn", armed ? "PRESS AGAIN TO CLEAR" : "CLEAR TOP 10 LISTS", armed ? "every list on this device goes" : "");
            Hud.SetName(playerName);
        }

        /// <summary>The room route's normal list to the room (on join, after a finish, after a route change). Learner runs stay here.</summary>
        void SendTopTen()
        {
            string key = RouteKeyNow();
            if (session == null || session.Closed || key == null || !top10.Routes.TryGetValue(key, out var route) || route.Entries.Count == 0) return;
            session.SendTopTen(TopTenCodec.Message(key, route));
        }

        /// <summary>A friend's list: merged into ours (bounds checked; the room route's length when it is ours) and saved.</summary>
        void OnTopTenReceived(Dictionary<string, object> msg)
        {
            var read = TopTenCodec.Read(msg);
            if (read == null) { RallyLog.Warn("top10: a message without a route key, dropped"); return; }
            var (key, name, entries) = read.Value;
            double routeM = key == RouteKeyNow() && stage != null ? stage.Length : 0;
            var route = top10.Get(key, string.IsNullOrEmpty(name) ? "Route from a friend" : name);
            var merged = TopTen.Merge(route.Entries, entries, routeM);
            int dropped = 0; foreach (var e in entries) if (!TopTen.Valid(e, routeM)) dropped++;
            if (dropped > 0) RallyLog.Warn($"top10: {dropped} entr{(dropped > 1 ? "ies" : "y")} from a friend out of bounds, dropped");
            bool changed = merged.Count != route.Entries.Count;
            for (int i = 0; !changed && i < merged.Count; i++) changed = TopTen.Compare(merged[i], route.Entries[i]) != 0;
            if (!changed) return;
            route.Entries.Clear(); route.Entries.AddRange(merged);
            SaveTopTen();
            RallyLog.Info($"top10: merged a friend's list for {route.Name} ({route.Entries.Count} drivers)");
        }
    }
}
