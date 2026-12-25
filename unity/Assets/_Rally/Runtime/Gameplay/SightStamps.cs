using System;
using System.Collections.Generic;
using Rally.Core;
using Rally.Geo;

namespace Rally.Gameplay
{
    /// <summary>
    /// 50 SIGHTS (owner 2026-12-24) and 25 BIRD SITES (2026-12-25): the stamps, one for each sight the car has been within sight of, with the
    /// date and the car, kept on this device (localStorage <see cref="StorageKey"/> and <see cref="BirdSitesKey"/>; the route screen's lists read
    /// them there). The sights are the template's sights.json and birdsites.json: name, the place on the road they are seen from and how near it counts.
    /// </summary>
    public sealed class SightStamps
    {
        public const string StorageKey = "rally.sights", BirdSitesKey = "rally.birdsites";

        public readonly struct Sight
        {
            public readonly string Id, Name;
            public readonly LatLon See;
            public readonly double RadiusM;
            public Sight(string id, string name, LatLon see, double radiusM) { Id = id; Name = name; See = see; RadiusM = radiusM; }
        }

        public readonly List<Sight> Sights = new List<Sight>();
        readonly Dictionary<string, object> stamps;

        /// <param name="sightsJson">sights.json</param>
        /// <param name="stored">what <see cref="Stored"/> gave before; null or unreadable: no stamps yet</param>
        public SightStamps(string sightsJson, string stored)
        {
            foreach (var o in (List<object>)Json.Parse(sightsJson))
            {
                var s = (Dictionary<string, object>)o;
                var see = s.Arr("see");
                Sights.Add(new Sight(s.Str("id"), s.Str("name"), new LatLon((double)see[0], (double)see[1]), s.Num("r")));
            }
            try { stamps = Json.ParseObject(stored ?? "{}")?.Obj("s"); } catch (Exception) { }
            stamps ??= new Dictionary<string, object>();
        }

        public string Stored() => Json.Stringify(new Dictionary<string, object> { { "v", 1 }, { "s", stamps } });
        /// <summary>How many of the sights in the list have a stamp.</summary>
        public int Count => Sights.FindAll(s => stamps.ContainsKey(s.Id)).Count;

        /// <summary>Stamps the sights within sight of the car that had none; their names, or null when there is none.</summary>
        public string Pass(LatLon car, string date, string carName)
        {
            string names = null;
            foreach (var s in Sights)
            {
                if (stamps.ContainsKey(s.Id) || OsrmRouter.Haversine(car, s.See) > s.RadiusM) continue;
                stamps[s.Id] = new Dictionary<string, object> { { "d", date }, { "c", carName } };
                names = names == null ? s.Name : names + " and " + s.Name;
            }
            return names;
        }
    }
}
