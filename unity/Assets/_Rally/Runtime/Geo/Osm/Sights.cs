using System;
using System.Collections.Generic;
using System.Globalization;
using Rally.Core;

namespace Rally.Geo
{
    /// <summary>The OSM scenery things of the bundle's <c>poi</c> group (bake/bake_poi.py, tasks/plan_20261214_osm_features.md).</summary>
    public enum SightKind : byte { Viewpoint, Attraction, Turbine, Mast, Tower, Lighthouse, Dam, Waterfall, Cliff, BusStop }

    /// <summary>
    /// One object of the bundle layer <c>osmf</c>: a point (viewpoint, attraction, turbine, mast, tower, lighthouse, waterfall, bus stop)
    /// or a line (dam, cliff, a waterfall mapped as a way), in EPSG:25833. Kept on <see cref="Features.Sights"/>; the viewpoints are also
    /// the data for postcards and stamps later (tasks/plan_20261213_photos_postcards.md).
    /// </summary>
    public sealed class Sight
    {
        public long Id;
        public SightKind Kind;
        public List<Utm33> Points = new List<Utm33>();
        public string Name, TowerType;
        /// <summary>OSM <c>height</c> in metres; NaN when not tagged or unreadable.</summary>
        public float Height = float.NaN;
        /// <summary>Wind turbine <c>rotor:diameter</c> (m); NaN when not tagged.</summary>
        public float Rotor = float.NaN;
        /// <summary>Waterfall: the downstream bearing (degrees from grid north, bake_poi.py <c>rally:dir</c>); NaN when unknown.</summary>
        public float Dir = float.NaN;
        /// <summary>Bus stop: <c>shelter=yes</c>.</summary>
        public bool Shelter;
        /// <summary>Bus stop: a mapped <c>amenity=shelter</c> lies within 20 m (drawn from the map already: no second shelter).</summary>
        public bool ShelterMapped;
        /// <summary>Bus stop: <c>direction=forward|backward</c> (+1 / −1), 0 when not tagged.</summary>
        public int Direction;
        public bool IsLine => Points.Count > 1;
    }

    public static class SightParse
    {
        public static readonly Dictionary<string, SightKind> Kinds = new Dictionary<string, SightKind>
        {
            { "viewpoint", SightKind.Viewpoint }, { "attraction", SightKind.Attraction }, { "turbine", SightKind.Turbine }, { "mast", SightKind.Mast },
            { "tower", SightKind.Tower }, { "lighthouse", SightKind.Lighthouse }, { "dam", SightKind.Dam }, { "waterfall", SightKind.Waterfall },
            { "cliff", SightKind.Cliff }, { "bus_stop", SightKind.BusStop },
        };

        /// <summary>OSM <c>height</c> ("120", "120 m", "35,5"); NaN when it is not a number of metres (feet and other units are left out).</summary>
        public static float Metres(string v)
        {
            if (string.IsNullOrEmpty(v)) return float.NaN;
            v = v.Trim();
            if (v.EndsWith("m", StringComparison.Ordinal)) v = v.Substring(0, v.Length - 1).Trim();
            v = v.Replace(',', '.');
            return float.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out var h) && h > 0 && h < 1000 ? h : float.NaN;
        }

        /// <summary>
        /// The sights of decoded <c>osmf</c> objects (BundleSource.SightObjects). Points of a line kind (a dam or cliff node) and objects
        /// of an unknown kind are left out.
        /// </summary>
        public static List<Sight> From(List<(GtndLayer layer, int k)> objects)
        {
            var list = new List<Sight>(objects?.Count ?? 0);
            if (objects == null) return list;
            foreach (var (l, k) in objects)
            {
                string kind = null, name = null, height = null, rotor = null, dir = null, shelter = null, mapped = null, direction = null, ttype = null;
                for (int c = 0; c < l.Props.Length; c++)
                {
                    if (!(l.Attrs[c][k] is string v)) continue;
                    switch (l.Props[c])
                    {
                        case "rally:kind": kind = v; break;
                        case "name": name = v; break;
                        case "height": height = v; break;
                        case "rotor:diameter": rotor = v; break;
                        case "rally:dir": dir = v; break;
                        case "shelter": shelter = v; break;
                        case "rally:shelter": mapped = v; break;
                        case "direction": direction = v; break;
                        case "tower:type": ttype = v; break;
                    }
                }
                if (kind == null || !Kinds.TryGetValue(kind, out var sk)) continue;
                var s = new Sight { Id = l.Ids[k], Kind = sk, Name = name, TowerType = ttype, Height = Metres(height), Rotor = Metres(rotor),
                    Dir = float.TryParse(dir, NumberStyles.Float, CultureInfo.InvariantCulture, out var d) ? d : float.NaN,
                    Shelter = shelter == "yes", ShelterMapped = mapped == "mapped",
                    Direction = direction == "forward" ? 1 : direction == "backward" ? -1 : 0 };
                int p0 = l.PartStart[k];
                if (l.PartStart[k + 1] <= p0) continue;
                for (int i = l.PointStart[p0]; i < l.PointStart[p0 + 1]; i++) s.Points.Add(Proj.ToUtm(new LatLon(l.Y[i], l.X[i])));
                if (s.Points.Count == 0) continue;
                bool lineKind = sk == SightKind.Dam || sk == SightKind.Cliff;
                if (lineKind && s.Points.Count < 2) continue;
                list.Add(s);
            }
            return list;
        }
    }
}
