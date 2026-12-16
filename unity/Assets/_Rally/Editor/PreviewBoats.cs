using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Rally.Core;
using Rally.World;
using UnityEngine;

namespace Rally.Editor
{
    /// <summary>
    /// <c>-previewBoats</c> (tasks/plan_20261216_boats.md; editor only, measuring): once the world has settled, every boat of every
    /// harbour the game built (World/Boats) through the independent check <see cref="BoatPlacement.Survey"/> (afloat over land,
    /// stored over water, on a road or shoulder, overlapping, on a ferry line: all must be 0), and per harbour its boats against its
    /// berths and OSM capacity, plus the boats under way. Writes DIR/boats.txt; then the usual shots (-previewPoses / -previewLook).
    /// </summary>
    public static partial class PreviewShots
    {
        static bool boatSurvey;

        static string BoatLL(Utm33 p) { var ll = Proj.ToLatLon(p); return FormattableString.Invariant($"{ll.Lat:0.00000},{ll.Lon:0.00000}"); }

        static void BoatAudit()
        {
            var sb = new StringBuilder();
            var layer = game.Boats;
            if (layer == null) { File.WriteAllText(Path.Combine(outDir, "boats.txt"), "boats: layer off\n"); return; }
            var boats = new List<Boat>();
            layer.AllBoats(boats);
            var report = new List<string>();
            var check = BoatPlacement.Survey(boats, new TileBoatWorld(world, null), layer.NearFerry, report);
            var harbours = new List<(Harbour h, int boats, BoatStats st)>();
            layer.Harbours(harbours);
            sb.AppendLine($"boats: {(layer.Summer ? "summer" : "winter")}, {harbours.Count} harbours, {layer.FerryLaneCount} ferry line parts");
            sb.AppendLine("survey: " + check);
            sb.AppendLine("placement: " + layer.Totals());
            int over = 0;
            foreach (var (h, n, st) in harbours)
            {
                bool overCap = h.Capacity > 0 && n > h.Capacity;
                if (overCap) over++;
                sb.AppendLine(FormattableString.Invariant($"harbour {h.Kind} {h.Id} at {BoatLL(h.Centre)}: {n} boats, {st.Berths} berths, capacity {(h.Capacity > 0 ? h.Capacity.ToString() : "-")}{(overCap ? " OVER" : "")}; {st}"));
            }
            sb.AppendLine($"harbours over capacity: {over}");
            int movingBad = 0;   // the boats under way, all at the same moment, at ten moments
            string movingLast = "-";
            for (int k = 0; k < 10; k++)
            {
                var moving = new List<Boat>();
                foreach (var c in layer.Courses)
                {
                    BoatPlacement.Pose(c, k * 97.0, out var pos, out float yaw);
                    moving.Add(new Boat { Kind = c.Kind, State = c.State, Pos = pos, Yaw = yaw, Y = c.Y });
                }
                var mc = BoatPlacement.Survey(moving, new TileBoatWorld(world, null), layer.NearFerry, report);
                movingBad += mc.OnLand + mc.OnRoad + mc.Overlap + mc.OnFerry;
                movingLast = mc.ToString();
            }
            sb.AppendLine($"under way: {layer.Courses.Count}; at ten moments: problems {movingBad} (last: {movingLast})");
            foreach (var c in layer.Courses) sb.AppendLine(FormattableString.Invariant($"  {c.Kind} {c.State} {BoatLL(c.A)} -> {BoatLL(c.B)} at {c.Speed:0.0} m/s, surface {c.Y:0.00}"));
            foreach (var r in report) sb.AppendLine(r);
            File.WriteAllText(Path.Combine(outDir, "boats.txt"), sb.ToString());
            Debug.Log("[boats] " + check + "; " + layer.Totals());
        }
    }
}
