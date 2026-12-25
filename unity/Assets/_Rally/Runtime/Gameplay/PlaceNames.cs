using System;
using System.Collections.Generic;
using System.Globalization;
using Rally.Core;
using UnityEngine;

namespace Rally.Gameplay
{
    /// <summary>
    /// The nearest village, town, city or city district to a point, for the start screen's route button (owner 2026-12-22: "If it is
    /// an unnamed location show the name of closest village from map data"). A small table in the build
    /// (Resources/PlaceNames.txt, OpenStreetMap place nodes, bake/bake_place_names.py), not the data bundle: nothing of the map
    /// loads before START ENGINE.
    /// </summary>
    public static class PlaceNames
    {
        public readonly struct Place
        {
            public readonly string Name; public readonly double Lat, Lon;
            public Place(string name, double lat, double lon) { Name = name; Lat = lat; Lon = lon; }
        }

        static List<Place> all;

        /// <summary>The nearest place's name, as mapped ("Grünerløkka").</summary>
        public static string Nearest(LatLon p) => Nearest(p, out _);

        /// <summary>The nearest place's name and how far off it is (km).</summary>
        public static string Nearest(LatLon p, out double km)
        {
            if (all == null)
            {
                var asset = Resources.Load<TextAsset>("PlaceNames");
                all = Parse(asset != null ? asset.text : "");
                if (asset != null) Resources.UnloadAsset(asset);
            }
            return Nearest(all, p, out km);
        }

        /// <summary>The name of the place nearest to a point; null for an empty list.</summary>
        public static string Nearest(List<Place> places, LatLon p) => Nearest(places, p, out _);

        public static string Nearest(List<Place> places, LatLon p, out double km)
        {
            double k = Math.Cos(p.Lat * Math.PI / 180.0), best = double.MaxValue;   // degrees of longitude shrink northwards
            string name = null;
            foreach (var q in places)
            {
                double dy = q.Lat - p.Lat, dx = (q.Lon - p.Lon) * k, d = dx * dx + dy * dy;
                if (d < best) { best = d; name = q.Name; }
            }
            km = Math.Sqrt(best) * 111.2;
            return name;
        }

        /// <summary>One place a line: name, latitude, longitude, tab separated; # starts a comment.</summary>
        public static List<Place> Parse(string text)
        {
            var list = new List<Place>();
            foreach (var line in text.Split('\n'))
            {
                if (line.Length == 0 || line[0] == '#') continue;
                var f = line.Split('\t');
                list.Add(new Place(f[0], double.Parse(f[1], CultureInfo.InvariantCulture), double.Parse(f[2], CultureInfo.InvariantCulture)));
            }
            return list;
        }
    }
}
