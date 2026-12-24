using System;
using System.Collections.Generic;
using System.Globalization;
using Rally.Core;
using Rally.Geo;
using UnityEngine;

namespace Rally.Gameplay
{
    /// <summary>
    /// The National Tourist Routes' stages (owner 2026-12-24), made in advance by bake/make_tourist_routes.py: ids, names and ends in the
    /// build (Resources/TouristRoutes.txt), each stage's driving line in a small file beside the page (tourist/ID.txt), fetched when it is
    /// driven. The route screen's list is the page's own (tourist/routes.json). A route with ferries has a stage between each two quays.
    /// </summary>
    public static class TouristStages
    {
        public sealed class Stage
        {
            /// <summary>NVDB's route id and the stage's number: "401503414-2".</summary>
            public string Id;
            public string Name;
            public LatLon A, B;
        }

        static List<Stage> all;
        public static List<Stage> All => all ??= Parse(Resources.Load<TextAsset>("TouristRoutes")?.text ?? "");

        /// <summary>One stage a line: id, name, start and finish (lat, lon), tab separated; # starts a comment.</summary>
        public static List<Stage> Parse(string text)
        {
            var list = new List<Stage>();
            foreach (var line in text.Split('\n'))
            {
                if (line.Length == 0 || line[0] == '#') continue;
                var f = line.Split('\t');
                double N(int i) => double.Parse(f[i], CultureInfo.InvariantCulture);
                list.Add(new Stage { Id = f[0], Name = f[1], A = new LatLon(N(2), N(3)), B = new LatLon(N(4), N(5)) });
            }
            return list;
        }

        public static Stage Get(string id) => All.Find(s => s.Id == id);

        /// <summary>The stage with exactly these ends, driven from its start or (<paramref name="reversed"/>) from its finish; else null.</summary>
        public static Stage Between(LatLon a, LatLon b, out bool reversed)
        {
            reversed = false;
            foreach (var s in All)
            {
                if (Same(s.A, a) && Same(s.B, b)) return s;
                if (Same(s.B, a) && Same(s.A, b)) { reversed = true; return s; }
            }
            return null;
        }

        static bool Same(LatLon p, LatLon q) => Math.Abs(p.Lat - q.Lat) < 1e-5 && Math.Abs(p.Lon - q.Lon) < 1e-5;

        /// <summary>The driving line of a stage's file: its first line there, its second line back (one-way streets differ); null when it is neither.</summary>
        public static List<LatLon> Line(string file, bool reversed)
        {
            var lines = file.Split('\n');
            var line = lines.Length > 1 ? Polyline.Decode(lines[reversed ? 1 : 0]) : null;
            return line != null && line.Count >= 2 ? line : null;
        }
    }
}
