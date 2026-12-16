using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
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
    /// <c>-previewAsphalt</c> (owner 2026-12-16: "make sure asphalt is continuous", 63.43642 10.62738): once the overlays are in, every
    /// drivable way of the loaded tiles is walked every 1 m on its centre line and both wheel tracks (±0.45 × half) and the drawn road
    /// is read there (raycast on the ribbon probes of <c>-previewTyres</c>). Counts <b>gaps</b> (no drawn road within −1.0..+0.6 m of the
    /// graded line, outside tunnels), <b>short material runs</b> (along one way, a stretch of tarmac or gravel shorter than
    /// <see cref="MinMaterialRunM"/> between two of the other material, read from the sub-mesh drawn on the way's own ribbon) and
    /// <b>terrain above the road</b> (the carved ground, <see cref="TileWorld.CarvedHeightAt"/>, over 2 cm above the drawn road). Writes
    /// DIR/asphalt.txt with the counts, the worst places, and for the ways within 300 m of the start their material runs with the
    /// sources (NVDB Vegdekke nearest line, OSM tag).
    /// </summary>
    public static partial class PreviewShots
    {
        static bool asphaltSurvey;
        /// <summary>A material run shorter than this between two runs of the other material is a flicker, not a real change (owner 2026-12-16).</summary>
        const float MinMaterialRunM = 50f;

        static void AsphaltReport()
        {
            TyreColliders();
            var roads = (RoadGraph)world.Roads;
            var graded = (IDictionary)Field(roads, "graded");
            var inputs = (IDictionary)Field(roads, "inputs");
            var raw = new Dictionary<long, RoadWay>();
            foreach (DictionaryEntry e in inputs)
            {
                if (!roads.HasTile((TileKey)e.Key)) continue;
                var data = (RoadGraphData)e.Value.GetType().GetField("Item1").GetValue(e.Value);
                if (data?.Ways == null) continue;
                foreach (var w in data.Ways) raw[w.Id] = w;
            }
            bool Surveyed(double2 p)
            {
                for (int dj = -1; dj <= 1; dj++)
                    for (int di = -1; di <= 1; di++)
                        if (!roads.HasTile(TileKey.At(TileKind.Coarse, new Utm33(p.x + di * 8, p.y + dj * 8)))) return false;
                return true;
            }
            var car0 = FloatingOrigin.ToUtm(((float3)UnityEngine.Object.FindAnyObjectByType<Rally.Vehicle.CarController>().transform.position).xz);
            var start = new double2(car0.E, car0.N);
            var sb = new StringBuilder($"# {DateTime.UtcNow:yyyy-MM-dd HH:mm} UTC  {(live ? "live " + query : "fake")}  asphalt continuity survey\n");
            var spot = new StringBuilder();
            long points = 0, gaps = 0, above = 0, tunnelPts = 0, ownPts = 0;
            int ways = 0, flips = 0, shortRuns = 0; double metres = 0;
            var gapList = new List<(double2 p, long way, string hw, float f)>();
            var aboveList = new List<(double2 p, long way, float d)>();
            var shortList = new List<(double2 p, long way, string hw, bool paved, float len)>();
            float[] offsets = { -0.45f, 0f, 0.45f };
            foreach (DictionaryEntry e in graded)
            {
                long id = (long)e.Key;
                if (!raw.TryGetValue(id, out var w)) continue;
                var spec = ProfileGrader.LaneSpecFor(w.Tags);
                if (spec == null) continue;
                float half = spec.Value.Half;
                var pts = (List<double2>)Field(e.Value, "Points");
                var hs = (double[])Field(e.Value, "Heights");
                string hw = w.Tags.TryGetValue("highway", out var h0) ? h0 : "";
                bool near = pts.Any(p => math.distance(p, start) < 300);
                // The drawn material along the way, one entry per metre on the way's own ribbon (-1: not read there).
                var mat = new List<(double s, double2 p, int m)>();
                double s0 = 0; bool any = false;
                for (int i = 0; i + 1 < pts.Count; i++)
                {
                    double L = math.distance(pts[i], pts[i + 1]);
                    if (L < 1e-3) continue;
                    var dir = (pts[i + 1] - pts[i]) / L; var nrm = new double2(-dir.y, dir.x);
                    for (double s = 0.5; s < L; s += 1.0)
                    {
                        var c = math.lerp(pts[i], pts[i + 1], s / L);
                        if (!Surveyed(c)) { mat.Add((s0 + s, c, -1)); continue; }
                        any = true;
                        var xzc = FloatingOrigin.ToWorldXZ(new Utm33(c.x, c.y));
                        if (world.TunnelAt(xzc, out _)) { tunnelPts++; mat.Add((s0 + s, c, -1)); continue; }
                        float y = (float)math.lerp(hs[i], hs[i + 1], s / L) + RoadConstants.RoadLift + RoadConstants.RoadRibbonLift;
                        int m = -1;
                        foreach (var f in offsets)
                        {
                            var q = c + nrm * (f * half);
                            var xz = FloatingOrigin.ToWorldXZ(new Utm33(q.x, q.y));
                            float drawn = DrawnRoadY(xz, y + 0.6f, y - 1.0f, out string tag);
                            points++;
                            if (float.IsNaN(drawn)) { gaps++; gapList.Add((q, id, hw, f)); continue; }
                            float carved = world.CarvedHeightAt(new Utm33(q.x, q.y));
                            if (carved > drawn + 0.02f) { above++; aboveList.Add((q, id, carved - drawn)); }
                            if (f == 0f && (tag == "ribbon" || tag == "shoulder") && roads.Nearest(new Utm33(c.x, c.y), 6, RoadLayer.Ground, out var nh) && nh.Id == id)
                            { ownPts++; m = DrawnSubMesh(); }
                        }
                        mat.Add((s0 + s, c, m));
                    }
                    s0 += L;
                }
                if (!any) continue;
                ways++; metres += s0;
                // Runs of one material (unread metres are skipped, not breaks).
                var runs = new List<(int m, double a, double b, double2 p)>();
                foreach (var (s, p, m) in mat)
                {
                    if (m < 0) continue;
                    if (runs.Count > 0 && runs[runs.Count - 1].m == m) { var r = runs[runs.Count - 1]; runs[runs.Count - 1] = (m, r.a, s, r.p); }
                    else runs.Add((m, s, s, p));
                }
                flips += math.max(0, runs.Count - 1);
                for (int k = 1; k + 1 < runs.Count; k++)
                    if (runs[k].b - runs[k].a + 1 < MinMaterialRunM) { shortRuns++; shortList.Add((runs[k].p, id, hw, runs[k].m == 0, (float)(runs[k].b - runs[k].a + 1))); }
                if (near)
                {
                    bool osmPaved = ProfileGrader.IsPaved(w.Tags);
                    w.Tags.TryGetValue("surface", out var surf);
                    spot.Append($"way {id} {hw} \"{(w.Tags.TryGetValue("name", out var nm) ? nm : "")}\" surface={surf ?? "-"} osmPaved {osmPaved} length {s0:0} m; drawn runs:");
                    foreach (var r in runs) spot.Append(FormattableString.Invariant($" {(r.m == 0 ? "T" : "G")} {r.a:0}-{r.b:0}"));
                    // The NVDB Vegdekke answer along it (every 5 m: A asphalt, G gravel, . none within 12 m), from each tile's surfaces.
                    var lines = new List<RoadSurfaceLine>();
                    foreach (DictionaryEntry t in inputs) { var sl = roads.SurfacesFor((TileKey)t.Key); if (sl != null) lines.AddRange(sl); }
                    var idx = new RoadSurfaceIndex(lines.Distinct().ToList());
                    spot.Append("\n   nvdb every 5 m: ");
                    double acc = 0;
                    for (int i = 0; i + 1 < pts.Count; i++)
                    {
                        double L = math.distance(pts[i], pts[i + 1]);
                        for (double s = 0; s < L; s += 5)
                        {
                            var k2 = idx.Nearest(math.lerp(pts[i], pts[i + 1], s / L));
                            spot.Append(k2 == null ? '.' : k2 == Surface.Asphalt ? 'A' : 'G');
                        }
                        acc += L;
                    }
                    spot.Append('\n');
                }
            }
            sb.Append(FormattableString.Invariant($"ways {ways}, {metres / 1000:0.0} km, points {points} (centre + wheel tracks every 1 m), in tunnels skipped {tunnelPts}\n"));
            sb.Append(FormattableString.Invariant($"gaps (no drawn road under the line) {gaps}  ({1000.0 * gaps / math.max(1, metres):0.00} per km)\n"));
            sb.Append(FormattableString.Invariant($"material flips {flips}; short runs (< {MinMaterialRunM:0} m between the other material) {shortRuns}; own-ribbon reads {ownPts}\n"));
            sb.Append(FormattableString.Invariant($"terrain above the drawn road (> 2 cm) {above}\n"));
            void Worst<T>(string title, List<T> l, Func<T, double2> p, Func<T, string> txt, int n = 25)
            {
                sb.Append(title).Append(":\n");
                var kept = new List<double2>();
                foreach (var x in l)
                {
                    if (kept.Count >= n) break;
                    if (kept.Any(o => math.distance(o, p(x)) < 30)) continue;
                    kept.Add(p(x));
                    var ll = Proj.ToLatLon(new Utm33(p(x).x, p(x).y));
                    sb.Append(FormattableString.Invariant($"  {ll.Lat:0.000000},{ll.Lon:0.000000} ")).Append(txt(x)).Append('\n');
                }
            }
            Worst("short material runs", shortList.OrderBy(x => x.len).ToList(), x => x.p, x => FormattableString.Invariant($"way {x.way} {x.hw} {(x.paved ? "tarmac" : "gravel")} {x.len:0} m"));
            Worst("gaps", gapList, x => x.p, x => FormattableString.Invariant($"way {x.way} {x.hw} f {x.f:0.00}"));
            Worst("terrain above", aboveList.OrderByDescending(x => x.d).ToList(), x => x.p, x => FormattableString.Invariant($"way {x.way} {x.d:0.000} m"));
            Worst("gaps within 300 m of the start", gapList.Where(x => math.distance(x.p, start) < 300).ToList(), x => x.p, x => FormattableString.Invariant($"way {x.way} {x.hw} f {x.f:0.00}"), 60);
            Worst("terrain above within 300 m of the start", aboveList.Where(x => math.distance(x.p, start) < 300).OrderByDescending(x => x.d).ToList(), x => x.p, x => FormattableString.Invariant($"way {x.way} {x.d:0.000} m"), 60);
            // The junctions within 60 m of the start: kind, why a fallback, arms; and the runs there (a repro for a test).
            sb.Append("\njunctions within 60 m of the start:\n");
            foreach (var (own, tl) in jTables.Values)
                foreach (var o in tl)
                {
                    var jp = (double2)Field(o, "P");
                    if (math.distance(jp, start) > 60 || !RibbonMesh.Owns(own, jp)) continue;
                    sb.Append(FormattableString.Invariant($"  node {Field(o, "Key")} at {jp.x - start.x:0.0},{jp.y - start.y:0.0} {Field(o, "Kind")} reason {(string)Field(o, "Reason") ?? "-"} arms"));
                    foreach (var a in (IEnumerable)Field(o, "Arms")) sb.Append(FormattableString.Invariant($" {Field(a, "Way")}{((bool)Field(a, "Forward") ? "+" : "-")}{((bool)Field(a, "Through") ? "T" : "")}/h{(float)Field(a, "Half"):0.00}"));
                    sb.Append('\n');
                    DumpRuns(sb, jp);
                }
            sb.Append("\nways within 300 m of the start (T tarmac, G gravel runs in m along the way):\n").Append(spot);
            File.WriteAllText(Path.Combine(outDir, "asphalt.txt"), sb.ToString());
            Debug.Log("PreviewShots asphalt:\n" + sb);
        }

        /// <summary>The sub-mesh (0 tarmac, 1 gravel) of the triangle <see cref="DrawnRoadY"/> hit last.</summary>
        static int DrawnSubMesh()
        {
            var mc = lastDrawnHit.collider as MeshCollider;
            if (mc == null || mc.sharedMesh == null || lastDrawnHit.triangleIndex < 0) return -1;
            var m = mc.sharedMesh; int idx = lastDrawnHit.triangleIndex * 3;
            for (int k = 0; k < m.subMeshCount; k++) { var d = m.GetSubMesh(k); if (idx >= d.indexStart && idx < d.indexStart + d.indexCount) return k; }
            return -1;
        }
    }
}
