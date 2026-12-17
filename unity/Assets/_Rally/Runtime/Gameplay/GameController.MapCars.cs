using System;
using System.Collections.Generic;
using Rally.Core;
using Rally.Geo;
using Rally.Vehicle;
using Unity.Mathematics;
using UnityEngine;

namespace Rally.Gameplay
{
    /// <summary>
    /// The car on CHOOSE ROUTE (owner 2026-12-17: "when the user clicks MAP while driving, a small car icon should indicate where
    /// the user is"): while a stage or drive runs, the map gets the car's in-game position and heading, and in a room the
    /// friends' cars in their grid paint. Only the game's own position, never the device's GPS; it goes to the page's map and
    /// nowhere else (no address bar, no storage).
    /// </summary>
    public sealed partial class GameController
    {
        float nextMapCars;
        readonly List<(Vector3 pos, Vector3 fwd, int paint)> mapFriends = new List<(Vector3, Vector3, int)>();

        /// <summary>A stage or drive is running (counting down, driving, finished, or paused mid-drive on the start screen).</summary>
        bool Driving => car != null && (flow.Phase == Phase.Countdown || flow.Phase == Phase.Racing || flow.Phase == Phase.Finished || flow.Paused);

        /// <summary>{ me: {lat, lon, heading}?, friends: [{lat, lon, heading, color}] } for the route map; null when not driving.</summary>
        Dictionary<string, object> MapCars()
        {
            if (!Driving) return null;
            ref var s = ref car.State;
            var f = CarSim.Forward(s.Yaw);
            var o = new Dictionary<string, object> { { "me", MapCar(s.Pos, new float3(f.x, 0f, f.y)) } };
            var friends = new List<object>();
            if (session != null && !session.Closed && Ghosts != null)
            {
                Ghosts.Shown(mapFriends);
                foreach (var g in mapFriends)
                {
                    var c = MapCar(g.pos, g.fwd);
                    c["color"] = "#" + g.paint.ToString("x6");
                    friends.Add(c);
                }
            }
            o["friends"] = friends;
            return o;
        }

        /// <summary>A car at a world position facing fwd: WGS84 and the heading in degrees clockwise from true north.</summary>
        static Dictionary<string, object> MapCar(float3 pos, float3 fwd)
        {
            fwd.y = 0f;
            var here = Proj.ToLatLon(FloatingOrigin.ToUtm(pos));
            var ahead = Proj.ToLatLon(FloatingOrigin.ToUtm(pos + math.normalizesafe(fwd) * 20f));
            double heading = Math.Atan2((ahead.Lon - here.Lon) * Math.Cos(here.Lat * Math.PI / 180.0), ahead.Lat - here.Lat) * 180.0 / Math.PI;
            return new Dictionary<string, object> { { "lat", Math.Round(here.Lat, 6) }, { "lon", Math.Round(here.Lon, 6) }, { "heading", Math.Round(heading, 1) } };
        }

        /// <summary>While the route map is open: the cars twice a second (a room's friends keep driving).</summary>
        void UpdateMapCars()
        {
            if (!mapOpen || Time.unscaledTime < nextMapCars) return;
            nextMapCars = Time.unscaledTime + 0.5f;
            BrowserDom.MapSetCars(Json.Stringify(MapCars()));
        }
    }
}
