using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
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
    /// <c>-previewPairs [-previewPairsRadius M]</c> (owner 2026-12-15, the E6 at Granrudmoen: "the two lanes seem to be at very different
    /// height"): every graded one-way way within M m (default 2500) paired with its other carriageway (<see cref="RoadNetwork.PairedWays"/>,
    /// opposite traffic, centre lines within <see cref="RoadNetwork.PairMaxGap"/> m) is walked every 5 m; at each station the graded height
    /// of both centre lines and the car's ground there are compared with what one norm cross section allows
    /// (<see cref="RoadNetwork.PairAllowance"/>). Counts stations, steps over 0.3 m beyond the allowance (graded and car), the largest,
    /// and the median barrier metres the tiles drew (<see cref="MedianBarrier"/>) against the paired metres on barrier roads. Writes
    /// DIR/pairs.txt and DIR/pairs.csv (every station).
    /// </summary>
    public static partial class PreviewShots
    {
        static bool pairSurvey;
        static double pairRadius = 2500;

        static void PairArgs(string[] args)
        {
            pairSurvey = Array.IndexOf(args, "-previewPairs") >= 0;
            if (Array.IndexOf(args, "-previewPairsOff") >= 0) { RoadNetwork.PairGrading = false; MedianBarrier.Enabled = false; }   // the "before" of an A/B
            if (double.TryParse(Arg(args, "-previewPairsRadius"), NumberStyles.Float, CultureInfo.InvariantCulture, out var r)) pairRadius = r;
        }

        static void PairReport()
        {
            var inv = CultureInfo.InvariantCulture;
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
            var carT = UnityEngine.Object.FindAnyObjectByType<Rally.Vehicle.CarController>().transform;
            var st = FloatingOrigin.ToUtm(((float3)carT.position).xz); var start = new double2(st.E, st.N);
            var ways = new List<(long id, RoadWay w, List<double2> p, double[] h, bool[] br, int one, float half, bool tun)>();
            foreach (DictionaryEntry e in graded)
            {
                long id = (long)e.Key;
                if (!raw.TryGetValue(id, out var w)) continue;
                int one = RoadGraph.OnewayOf(w);
                var spec = ProfileGrader.LaneSpecFor(w.Tags);
                var pts = (List<double2>)Field(e.Value, "Points"); var hs = (double[])Field(e.Value, "Heights"); var br = (bool[])Field(e.Value, "Bridge");
                if (one == 0 || spec == null || pts == null || hs == null || pts.Count < 2 || RoadGraph.IsRoundabout(w)) continue;
                ways.Add((id, w, pts, hs, br, one, spec.Value.Half, (TunnelKind)Field(e.Value, "Tunnel") != TunnelKind.None));
            }
            double minCos = math.cos(math.radians(RoadNetwork.PairMaxTurnDeg));
            var csv = new StringBuilder("lat,lon,way,other,gap,allow,dh_graded,dh_car,step_graded,step_car,barrier_road,tunnel\n");
            int stations = 0, stepG = 0, stepC = 0, stepTun = 0; double maxG = 0, maxC = 0, pairedBarrierM = 0; string worst = "";
            foreach (var A in ways)
                for (int i = 0; i < A.p.Count; i++)
                {
                    var p = A.p[i];
                    if (math.distance(p, start) > pairRadius || A.br != null && A.br[i]) continue;
                    var dir = RoadNetwork.TrafficDir(A.p, i, A.one);
                    double bestD = double.PositiveInfinity, bh = 0; double2 foot = default; float bHalf = 0; long bId = 0; bool bTun = false; string bLayer = null;
                    foreach (var B in ways)
                    {
                        if (B.id == A.id || !RoadNetwork.PairedWays(A.w.Tags, B.w.Tags)) continue;
                        for (int k = 0; k + 1 < B.p.Count; k++)
                        {
                            var a = B.p[k]; var ab = B.p[k + 1] - a; double l2 = math.lengthsq(ab); if (l2 < 1e-9) continue;
                            if (math.abs(a.x - p.x) > 60 || math.abs(a.y - p.y) > 60) continue;
                            if (math.dot(dir, ab / math.sqrt(l2) * B.one) > -minCos) continue;
                            double tr = math.dot(p - a, ab) / l2; if (tr < -0.01 || tr > 1.01) continue;
                            if (B.br != null && (B.br[k] || B.br[k + 1])) continue;
                            double t = math.saturate(tr); var c = a + ab * t; double d = math.distance(c, p);
                            if (d < bestD) { bestD = d; bh = math.lerp(B.h[k], B.h[k + 1], t); foot = c; bHalf = B.half; bId = B.id; bTun = B.tun; bLayer = B.w.Tag("layer"); }
                        }
                    }
                    if (bestD > RoadNetwork.PairMaxGap || A.id > bId) continue;   // each pair once
                    stations++;
                    double allow = RoadNetwork.PairAllowance(bestD, A.half, bHalf);
                    double dg = math.abs(A.h[i] - bh);
                    float ca = world.HeightAt(FloatingOrigin.ToWorldXZ(new Utm33(p.x, p.y))), cb = world.HeightAt(FloatingOrigin.ToWorldXZ(new Utm33(foot.x, foot.y)));
                    double dc = math.abs(ca - cb);
                    double sg = dg - allow, sc = dc - allow;
                    bool apart = A.tun || bTun || (A.w.Tag("layer") ?? "0") != (bLayer ?? "0");   // tubes and stacked ways: not graded together
                    if (sg > 0.3) { if (apart) stepTun++; else stepG++; }
                    if (sc > 0.3 && !apart) stepC++;
                    bool barrierRoad = MedianBarrier.BarrierRoad(A.w.Tags);
                    if (barrierRoad) pairedBarrierM += 5;
                    var ll = Proj.ToLatLon(new Utm33(p.x, p.y));
                    if (!apart && sg > maxG) { maxG = sg; worst = string.Format(inv, "{0:0.00000},{1:0.00000} way {2}/{3}", ll.Lat, ll.Lon, A.id, bId); }
                    if (!apart) maxC = math.max(maxC, sc);
                    csv.AppendLine(string.Format(inv, "{0:0.000000},{1:0.000000},{2},{3},{4:0.0},{5:0.00},{6:0.00},{7:0.00},{8:0.00},{9:0.00},{10},{11}", ll.Lat, ll.Lon, A.id, bId, bestD, allow, dg, dc, sg, sc, barrierRoad ? 1 : 0, A.tun || bTun ? 1 : 0));
                }
            // Barrier metres within the radius: NVDB's registered central barriers (the tiles' surface answers, each line once) and the drawn ones.
            double nvdbM = 0, drawnR = 0; bool known = false;
            var seenRails = new HashSet<string>();
            foreach (DictionaryEntry e in inputs)
            {
                var surf = roads.SurfacesFor((TileKey)e.Key);
                if (surf == null) continue;
                foreach (var l in surf)
                {
                    if (l.Rail == RoadSurfaceLine.RailsKnown) known = true;
                    if (l.Rail <= 0 || l.Points.Count < 2) continue;
                    if (!seenRails.Add(string.Format(inv, "{0:0.0},{1:0.0},{2}", l.Points[0].E, l.Points[0].N, l.Points.Count))) continue;
                    for (int i = 0; i + 1 < l.Points.Count; i++)
                    {
                        var a = new double2(l.Points[i].E, l.Points[i].N); var b = new double2(l.Points[i + 1].E, l.Points[i + 1].N);
                        if (math.distance((a + b) / 2, start) <= pairRadius) nvdbM += math.distance(a, b);
                    }
                }
            }
            var segs = (IDictionary)Field(game, "medianSegments");
            var seenSegs = new HashSet<string>();
            foreach (DictionaryEntry e in segs)
                foreach (var (a, b) in (List<(double2 a, double2 b)>)e.Value)
                    if (math.distance((a + b) / 2, start) <= pairRadius && seenSegs.Add(string.Format(inv, "{0:0.0},{1:0.0}", a.x + b.x, a.y + b.y))) drawnR += math.distance(a, b);
            // Why each registered barrier point (every 4 m within the radius) is drawn or not.
            var why = new Dictionary<string, int>();
            var tileLines = (IDictionary)Field(game, "medianLines");
            double whyCos = math.cos(math.radians(RoadNetwork.PairMaxTurnDeg));
            var whyCsv = new StringBuilder("lat,lon,reason\n");
            var seenPts = new HashSet<string>();
            foreach (DictionaryEntry e in inputs)
            {
                var surf = roads.SurfacesFor((TileKey)e.Key);
                if (surf == null) continue;
                foreach (var l in surf)
                {
                    if (l.Rail <= 0) continue;
                    for (int i = 0; i + 1 < l.Points.Count; i++)
                    {
                        var a = new double2(l.Points[i].E, l.Points[i].N); var b = new double2(l.Points[i + 1].E, l.Points[i + 1].N);
                        int n = math.max(1, (int)math.ceil(math.distance(a, b) / MedianBarrier.DataStep));
                        for (int k = 0; k < n; k++)
                        {
                            var q = math.lerp(a, b, k / (double)n);
                            if (math.distance(q, start) > pairRadius || !seenPts.Add(string.Format(inv, "{0:0},{1:0}", q.x, q.y))) continue;
                            var tk = TileKey.At(TileKind.Coarse, new Utm33(q.x, q.y));
                            string r = tileLines.Contains(tk) ? MedianBarrier.Why((List<RoadPolyline>)tileLines[tk], q, whyCos, out _, out _).ToString() : "NotLoaded";
                            why[r] = (why.TryGetValue(r, out var c) ? c : 0) + 1;
                            var qll = Proj.ToLatLon(new Utm33(q.x, q.y));
                            whyCsv.AppendLine(string.Format(inv, "{0:0.000000},{1:0.000000},{2}", qll.Lat, qll.Lon, r));
                        }
                    }
                }
            }
            var whyText = new StringBuilder("barrier points (4 m):");
            foreach (var kv in why) whyText.Append(' ').Append(kv.Key).Append(' ').Append(kv.Value);
            File.WriteAllText(Path.Combine(outDir, "pairs_why.csv"), whyCsv.ToString());
            int objs = 0;
            foreach (var mf in UnityEngine.Object.FindObjectsByType<MeshFilter>(FindObjectsInactive.Include))
                if (mf.gameObject.name.StartsWith("Median ")) objs++;
            var rep = string.Format(inv, "pairs: stations {0} (5 m, within {1:0} m), step_graded>0.3 {2} (max {3:0.00} m at {4}), step_car>0.3 {5} (max {6:0.00} m); paired metres on barrier roads ~{7:0}; median objects {8}; barrier m within the radius: drawn {9:0}, NVDB Midtdeler {10:0} ({11})\n",
                stations, pairRadius, stepG, maxG, worst, stepC, maxC, pairedBarrierM, objs, drawnR, nvdbM, known ? "bundle has barrier data" : "no barrier data: default rule");
            Directory.CreateDirectory(outDir);
            rep += whyText + string.Format(inv, "\nsteps>0.3 left out (a tube on either side or another layer): {0}\n", stepTun);
            File.WriteAllText(Path.Combine(outDir, "pairs.txt"), rep);
            File.WriteAllText(Path.Combine(outDir, "pairs.csv"), csv.ToString());
            Debug.Log("PreviewShots " + rep);
        }
    }
}
