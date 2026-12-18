using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Rally.Core;
using Rally.Geo;
using Rally.Roads;
using Rally.World;
using Unity.Mathematics;
using UnityEngine;

namespace Rally.Editor
{
    /// <summary>
    /// <c>-previewKerbs</c> (2026-12-18, kerb memory on phones; editor only, measuring): every kerb strip the tiles drew (KerbMesh.Record,
    /// on from the start of the run), walked every metre along its middle line. Counts
    /// <list type="bullet">
    /// <item>on a road: kerb metres on another road's carriageway (more than 0.1 m inside its half width);</item>
    /// <item>duplicates: kerb metres drawn twice (strips of two different ways or sides within 0.2 m; one way's strips meeting at a bend are one kerb);</item>
    /// <item>gaps: breaks of 0.3–1.5 m between two strips of the same way and side (a lone open metre, not a mouth).</item>
    /// </list>
    /// and the kerb meshes' vertices and bytes. Writes DIR/kerbs.txt.
    /// </summary>
    public static partial class PreviewShots
    {
        static bool kerbSurvey;

        static void KerbAudit()
        {
            var runs = KerbMesh.Record ?? new List<(long, int, List<double2>)>();
            var roads = world.Roads as RoadGraph;
            double metres = 0; int onRoad = 0, dupes = 0, gaps = 0;
            var grid = new Dictionary<long, List<(int run, double2 p)>>();
            long Cell(double2 p) => ((long)math.floor(p.x / 0.5) << 32) ^ (long)(uint)(int)math.floor(p.y / 0.5);
            var sb = new StringBuilder();
            for (int r = 0; r < runs.Count; r++)
            {
                var (way, side, line) = runs[r];
                for (int i = 0; i + 1 < line.Count; i++)
                {
                    double len = math.distance(line[i], line[i + 1]);
                    int n = math.max(1, (int)math.ceil(len));
                    for (int k = 0; k < n; k++)
                    {
                        var p = math.lerp(line[i], line[i + 1], (k + 0.5) / n); metres += len / n;
                        if (roads != null && roads.Nearest(new Utm33(p.x, p.y), 20, RoadLayer.Ground, way, out var h) && h.Distance < h.Half - 0.1)
                        {
                            if (onRoad++ < 50) { var ll = Proj.ToLatLon(new Utm33(p.x, p.y)); sb.Append(FormattableString.Invariant($"on-road {ll.Lat:0.000000},{ll.Lon:0.000000} way {way} on {h.Id} {h.Distance:0.00} m from its middle (half {h.Half:0.00})\n")); }
                        }
                        long dupWay = 0; bool dup = false;
                        for (int dx = -1; dx <= 1 && !dup; dx++)
                            for (int dy = -1; dy <= 1 && !dup; dy++)
                                if (grid.TryGetValue(Cell(p + new double2(dx * 0.5, dy * 0.5)), out var l))
                                    foreach (var (or, q) in l) if (or != r && (runs[or].way != way || runs[or].side != side) && math.distance(p, q) < 0.2) { dup = true; dupWay = runs[or].way; break; }
                        if (dup && dupes++ < 50) { var ll = Proj.ToLatLon(new Utm33(p.x, p.y)); sb.Append(FormattableString.Invariant($"duplicate {ll.Lat:0.000000},{ll.Lon:0.000000} way {way} side {side} with way {dupWay}\n")); }
                        long c = Cell(p);
                        if (!grid.TryGetValue(c, out var cl)) grid[c] = cl = new List<(int, double2)>();
                        cl.Add((r, p));
                    }
                }
            }
            // Gaps: a strip's end within 0.3–1.5 m of another strip's start on the same way and side.
            var starts = new Dictionary<(long, int), List<double2>>();
            foreach (var (way, side, line) in runs) { if (!starts.TryGetValue((way, side), out var l)) starts[(way, side)] = l = new List<double2>(); l.Add(line[0]); l.Add(line[line.Count - 1]); }
            foreach (var kv in starts)
            {
                var l = kv.Value;
                for (int i = 1; i < l.Count; i += 2)
                    for (int j = 0; j < l.Count; j += 2)
                    {
                        if (j == i - 1) continue;
                        double d = math.distance(l[i], l[j]);
                        // under 0.3 m: the same station seen with two segments' normals at a bend, not a gap
                        if (d > 0.3 && d < 1.5) { if (gaps++ < 50) { var ll = Proj.ToLatLon(new Utm33(l[i].x, l[i].y)); sb.Append(FormattableString.Invariant($"gap {ll.Lat:0.000000},{ll.Lon:0.000000} way {kv.Key.Item1} {d:0.00} m\n")); } }
                    }
            }
            long verts = 0, bytes = 0; int meshes = 0;
            foreach (var m in Resources.FindObjectsOfTypeAll<Mesh>())
                if (m.name == "Kerbs") { meshes++; verts += m.vertexCount; bytes += UnityEngine.Profiling.Profiler.GetRuntimeMemorySizeLong(m); }
            string head = FormattableString.Invariant($"# kerb audit: strips {runs.Count}, kerb {metres / 1000:0.0} km (both sides), on a road {onRoad} m, duplicates {dupes} m, gaps {gaps}; meshes {meshes}, {verts} vertices ({(verts / math.max(metres, 1)):0.0} a kerb metre), {bytes >> 20} MB\n");
            Debug.Log("PreviewShots kerbs: " + head.Trim());
            File.WriteAllText(Path.Combine(outDir, "kerbs.txt"), head + sb);
        }
    }
}
