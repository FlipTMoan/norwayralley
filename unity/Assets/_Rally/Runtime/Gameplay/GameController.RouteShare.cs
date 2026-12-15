using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading.Tasks;
using Rally.Core;
using Rally.Geo;
using Rally.Net;

namespace Rally.Gameplay
{
    /// <summary>
    /// MY ROUTES shared in a room (tasks/plan_20261215_route_sync.md): every player sends their saved routes' names and ends
    /// (<c>routes</c>, Net/RouteShare) when someone joins and when the list changes; CHOOSE ROUTE shows the friends' routes
    /// (FRIENDS' ROUTES, each route once, none already in MY ROUTES) with DRIVE and KEEP (saved into MY ROUTES). In memory for
    /// the room session only; renames and deletes stay on each player's own list.
    /// </summary>
    public sealed partial class GameController
    {
        readonly FriendRoutes friendRoutes = new FriendRoutes();
        /// <summary>What was last sent: names and keys of MY ROUTES (download progress does not resend).</summary>
        string routesSent;
        List<SharedRoute> friendRows = new List<SharedRoute>();

        static SharedRoute Shared(SavedRoute r) => new SharedRoute { Name = r.Name, Profile = r.Profile, A = r.A, B = r.B, LengthM = r.LengthM };

        /// <summary>Our MY ROUTES to the room (on every join).</summary>
        void SendMyRoutes()
        {
            if (session == null || session.Closed || routes == null) return;
            var list = routes.Routes.ConvertAll(Shared);
            session.SendRoutes(RouteShare.Message(playerId, playerName, list));
            routesSent = Signature();
        }

        string Signature()
        {
            var sb = new System.Text.StringBuilder();
            foreach (var r in routes.Routes) sb.Append(r.Name).Append('|').Append(Shared(r).Key).Append('\n');
            return sb.ToString();
        }

        /// <summary>routes.Changed: a new, renamed or deleted route goes to the room; the friends' rows drop what is now ours.</summary>
        void MyRoutesChanged()
        {
            if (session != null && !session.Closed && Signature() != routesSent) SendMyRoutes();
            ShowFriendRoutes();
        }

        void OnRoutesReceived(Dictionary<string, object> msg)
        {
            var read = RouteShare.Read(msg);
            if (read == null) { RallyLog.Warn("routes: a friend's routes without a sender id, dropped"); return; }
            var (id, from, list, dropped) = read.Value;
            if (id == playerId) return;
            if (dropped > 0) RallyLog.Warn($"routes: {dropped} route{(dropped > 1 ? "s" : "")} from {from} out of bounds, dropped");
            if (!friendRoutes.Set(id, list)) return;
            RallyLog.Info($"routes: {from} shares {list.Count} route{(list.Count == 1 ? "" : "s")}");
            ShowFriendRoutes();
        }

        /// <summary>The FRIENDS' ROUTES rows on the route screen (none outside a room).</summary>
        void ShowFriendRoutes()
        {
            bool inRoom = session != null && !session.Closed;
            friendRows = inRoom ? friendRoutes.Rows(r => routes?.FindEitherWay(r.A, r.B, r.Profile, out _) != null) : new List<SharedRoute>();
            var json = new List<object>();
            foreach (var r in friendRows)
                json.Add(new Dictionary<string, object>
                {
                    { "id", r.Key }, { "name", r.Name }, { "info", string.Format(CultureInfo.InvariantCulture, "from {0} · {1:0.0} km", r.Friend, r.LengthM / 1000) },
                    { "a", Point(r.A) }, { "b", Point(r.B) },
                });
            BrowserDom.MapSetFriends(Json.Stringify(json));
        }

        /// <summary>DRIVE (routed between its ends, like a route from place names) or KEEP (saved into MY ROUTES) on a friend's route.</summary>
        async Task FriendRouteAction(string action, string id, bool reverse)
        {
            var r = friendRows.Find(x => x.Key == id);
            if (r == null) return;
            if (action == "drive")
            {
                CloseMap();
                RallyLog.Info($"routes: drive {r.Friend}'s \"{r.Name}\"{(reverse ? " the other way" : "")}");
                await LoadStage(ShareLinks.Osrm(r.A, r.B, r.Profile, reverse));
            }
            else if (action == "keep")
            {
                var l = ShareLinks.Parse(ShareLinks.Osrm(r.A, r.B, r.Profile)).Value;   // the share link's rounding, so DRIVE finds it again
                BrowserDom.MapStatus($"Routing “{r.Name}” to keep it…");
                var result = await router.Route(l.A, l.B, Profile(r.Profile), cts.Token);
                var saved = await SaveRoute(r.Name, l.A, l.B, r.Profile, result.Coordinates, result.DistanceM);
                BrowserDom.MapStatus($"Kept “{saved.Name}” from {r.Friend} in MY ROUTES. Its 3D world downloads in the background.");
            }
        }
    }
}
