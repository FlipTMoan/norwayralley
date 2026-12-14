using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using Rally.Core;
using Rally.Gameplay;
using Rally.Roads;
using Rally.World;
using Unity.Mathematics;
using UnityEngine;

namespace Rally.Editor
{
    /// <summary>
    /// <c>-previewProfile [-previewProfileRadius M]</c> (owner 2026-12-14: "roads are plane across and continuous in the speed/length
    /// direction. Currently there are bumps in the middle of roads"; plan_20261214_road_bumps): the long section the car drives on and the
    /// one that is drawn. Once the overlays are in, every graded way within M m (default 2500) of the start is walked every 0.5 m along
    /// three lines: the centre line and the two wheel tracks of the right-hand lane (lane centre ∓ 0.78 m). At each point the car's ground
    /// (<see cref="TileWorld.HeightAt"/>), the drawn road (raycast on probe colliders of the ribbon meshes, as <c>-previewTyres</c>), what
    /// answered the ground (road, another road, a junction piece, a deck, a tunnel) and the way's own graded centre height are kept. Per
    /// line, for the car's ground, the drawn road and the graded line alone:
    /// <list type="bullet">
    /// <item><b>d2(span)</b> = h(s + span/2) − 2 h(s) + h(s − span/2) for spans 1, 5 and 20 m (a bump: d2 over 5 m of 2 cm is a
    /// vertical acceleration of 1.6 m/s² at 80 km/h);</item>
    /// <item><b>radius</b> from the 20 m span (R = 100 / |d2|) against the N100 crest / sag floor for the road's design speed;</item>
    /// <item><b>steps</b>: a 0.5 m difference more than 2 cm off the mean of its two neighbours;</item>
    /// <item><b>cross section</b> every 5 m: nine points over the carriageway, the largest deviation from their best straight line
    /// (the designed section is a plane: cross slope or bank).</item>
    /// </list>
    /// Stations are classed by place along the way (mid-road; within 15 m of a node shared with another way; within 15 m of the way's
    /// end, a joint) and by road group. The worst 50 places (one per 30 m, by the car's d2 over 5 m on any line) are listed with a cause:
    /// the surface that answered (piece, deck, another road), drawn ≠ car, the graded line itself (and what is near: a way joint and the
    /// mound either side, a region border, a shared node, a bridge end, the sea-level clamp) or the cross slope (bank). Writes
    /// DIR/profile.txt, DIR/profile_bumps.csv (every point with the car's |d2 5 m| over 2 cm) and DIR/profile_spots.csv (±40 m of every
    /// line around each listed place, for plots), and shoots the listed places within 700 m of the start (17_bump_NN_low / _above).
    /// Self-contained (its own copy of the mound rule and the N100 table), so it also runs on a checkout from before the road body.
    /// </summary>
    public static partial class PreviewShots
    {
        static bool profileSurvey;
        static double profileRadius = 2500;

        static void ProfileArgs(string[] args)
        {
            profileSurvey = Array.IndexOf(args, "-previewProfile") >= 0;
            if (double.TryParse(Arg(args, "-previewProfileRadius"), NumberStyles.Float, CultureInfo.InvariantCulture, out var r)) profileRadius = r;
        }

        // ---- the rules the survey judges by (copies: the survey runs on old checkouts too) ----

        /// <summary>The road body's mound by tags (Core/RoadBody.Mound of 2026-12-14): main 0.5, minor 0.4, track / gravel 0.3, town 0.</summary>
        static float MoundRule(Rally.Geo.RoadWay w)
        {
            string hw = w?.Kind;
            if (string.IsNullOrEmpty(hw)) return 0f;
            int ms = w.Maxspeed;
            if (ms > 0 && ms <= 50) return 0f;
            string sf = w.Surface;
            bool unpaved = sf == "unpaved" || sf == "gravel" || sf == "fine_gravel" || sf == "compacted" || sf == "dirt" || sf == "earth" || sf == "ground"
                || sf == "grass" || sf == "sand" || sf == "mud" || sf == "pebblestone" || sf == "rock" || sf == "woodchips" || sf == "grass_paver";
            switch (hw)
            {
                case "motorway": case "motorway_link": case "trunk": case "trunk_link": case "primary": case "primary_link": case "secondary": case "secondary_link": return 0.5f;
                case "tertiary": case "tertiary_link": case "unclassified": return unpaved ? 0.3f : 0.4f;
                case "track": case "road": return 0.3f;
                case "service": { string sv = w.Tag("service"); return sv == "driveway" || sv == "parking_aisle" || sv == "drive-through" ? 0f : unpaved ? 0.3f : 0f; }
                default: return 0f;
            }
        }

        static int DesignKmhOf(string hw, int maxspeed)
        {
            if (maxspeed > 0) return maxspeed;
            switch (hw)
            {
                case "motorway": case "motorway_link": return 110;
                case "trunk": case "trunk_link": return 90;
                case "primary": case "primary_link": case "secondary": case "secondary_link": return 80;
                case "tertiary": case "tertiary_link": case "unclassified": return 60;
                case "track": return 40;
                case "service": return 30;
                default: return 50;
            }
        }

        static void FloorOf(int kmh, out double crest, out double sag)
        {
            if (kmh <= 50) { crest = 600; sag = 400; }
            else if (kmh <= 60) { crest = 900; sag = 600; }
            else if (kmh <= 70) { crest = 1600; sag = 800; }
            else if (kmh <= 80) { crest = 2300; sag = 1000; }
            else if (kmh <= 90) { crest = 5300; sag = 2600; }
            else { crest = 7500; sag = 3100; }
        }

        // ---- statistics ----

        const float PStep = 0.5f;
        static readonly int[] PSpan = { 2, 10, 40 };   // samples per span (1, 5, 20 m)
        static readonly string[] PSurf = { "car", "drawn", "graded" };
        static readonly string[] PLoc = { "mid", "node", "joint" };

        sealed class PStat
        {
            public long Points;
            public readonly long[] D1 = new long[3], D5 = new long[4], Floor = new long[2], Steps = new long[1];
            public float Max5;
            public readonly List<float> Abs5 = new List<float>();
        }

        sealed class PSpot
        {
            public long Way; public string Hw, Name; public int Kmh, Line, List; public double2 P, Dir; public float S, Score, ScoreDrawn, CarAt, Graded5, Bank5, DrawnDiff; public string Src, Cause, Near;
            public float[] Car, Drawn, Grad; public byte[] Cls; public int K0; public double2[] Pos; public float RefY0;
        }

        static readonly string[] PGroup = { "main", "minor", "street", "track/service" };
        static int GroupIdx(string hw, int maxspeed)
        {
            switch (hw)
            {
                case "residential": case "living_street": case "pedestrian": return 2;
                case "motorway": case "trunk": case "primary": case "secondary":
                case "motorway_link": case "trunk_link": case "primary_link": case "secondary_link": return maxspeed > 0 && maxspeed <= 50 ? 2 : 0;
                case "tertiary": case "tertiary_link": case "unclassified": return maxspeed > 0 && maxspeed <= 50 ? 2 : 1;
                default: return maxspeed > 0 && maxspeed <= 50 ? 2 : 3;
            }
        }
        static int PKey(int surf, int group, int loc, int cls) => ((surf * 4 + group) * 3 + loc) * 6 + cls;

        static string ClsName(byte c) => c switch { 0 => "road", 1 => "other", 2 => "patch", 3 => "deck", 4 => "tunnel", 5 => "off", _ => "?" };
        static byte ClsCode(string s) => s switch { "road" => 0, "other" => 1, "patch" => 2, "deck" => 3, "tunnel" => 4, _ => 5 };

        static void ProfileReport()
        {
            var inv = CultureInfo.InvariantCulture;
            TyreColliders();
            var roads = (RoadGraph)world.Roads;
            var graded = (IDictionary)Field(roads, "graded");
            var inputs = (IDictionary)Field(roads, "inputs");
            var nodeWays = (IDictionary)Field(roads, "nodeWays");
            var raw = new Dictionary<long, Rally.Geo.RoadWay>();
            foreach (DictionaryEntry e in inputs)
            {
                if (!roads.HasTile((TileKey)e.Key)) continue;
                var data = (Rally.Geo.RoadGraphData)e.Value.GetType().GetField("Item1").GetValue(e.Value);
                if (data?.Ways == null) continue;
                foreach (var w in data.Ways) raw[w.Id] = w;
            }
            var carT = UnityEngine.Object.FindAnyObjectByType<Rally.Vehicle.CarController>().transform;
            var start = FloatingOrigin.ToUtm(((float3)carT.position).xz);
            var start2 = new double2(start.E, start.N);
            bool Surveyed(double2 p)
            {
                if (math.distance(p, start2) > profileRadius) return false;
                for (int dj = -1; dj <= 1; dj++)
                    for (int di = -1; di <= 1; di++)
                        if (!roads.HasTile(TileKey.At(TileKind.Coarse, new Utm33(p.x + di * 8, p.y + dj * 8)))) return false;
                return true;
            }
            // Way ends: node key → the ways ending there (for the joint's partners and their mound).
            var endWays = new Dictionary<long, List<long>>();
            foreach (DictionaryEntry e in graded)
            {
                long id = (long)e.Key;
                if (!raw.TryGetValue(id, out var w) || w.Nodes == null || w.Nodes.Count < 2) continue;
                foreach (var k in new[] { RoadGraph.NodeKey(w.Nodes[0]), RoadGraph.NodeKey(w.Nodes[w.Nodes.Count - 1]) })
                {
                    if (!endWays.TryGetValue(k, out var l)) endWays[k] = l = new List<long>(2);
                    l.Add(id);
                }
            }
            double regionSize = RegionKey.Size;
            var stats = new PStat[3 * 4 * 3 * 6];
            for (int i = 0; i < stats.Length; i++) stats[i] = new PStat();
            var spots = new List<PSpot>();
            var bumpCsv = new StringBuilder("surface,line,lat,lon,E,N,way,highway,kmh,loc,group,cls,d2_1,d2_5,d2_20,R20,floor\n");
            var xsCar = new List<float>(); var xsDrawn = new List<float>(); long xsN = 0, xsCar2 = 0, xsDrawn2 = 0;
            var xsWorst = new List<(float v, double2 p, long way, string hw, string surf)>();
            var sw = System.Diagnostics.Stopwatch.StartNew();
            long stationsAll = 0;
            float[] across = new float[9]; float[] acrossD = new float[9];
            foreach (DictionaryEntry e in graded)
            {
                long id = (long)e.Key;
                if (!raw.TryGetValue(id, out var w)) continue;
                var spec = ProfileGrader.LaneSpecFor(w.Tags);
                if (spec == null) continue;
                var pts = (List<double2>)Field(e.Value, "Points");
                var hs = (double[])Field(e.Value, "Heights");
                var bridge = (bool[])Field(e.Value, "Bridge");
                var gnodes = (List<(long node, int sample)>)Field(e.Value, "Nodes");
                if (pts == null || hs == null || pts.Count < 2) continue;
                bool any = false;
                foreach (var p in pts) if (math.distance(p, start2) < profileRadius) { any = true; break; }
                if (!any) continue;
                string hw = w.Kind ?? "", name = w.Name ?? "";
                int group = GroupIdx(hw, w.Maxspeed);
                int kmh = DesignKmhOf(hw, w.Maxspeed);
                FloorOf(kmh, out double crest, out double sag);
                float half = spec.Value.Half;
                int n = pts.Count;
                var st = new double[n];
                for (int i = 1; i < n; i++) st[i] = st[i - 1] + math.distance(pts[i], pts[i - 1]);
                double L = st[n - 1];
                int ns = (int)math.floor(L / PStep) + 1;
                if (ns < 5) continue;
                // Shared nodes (another way there) by station.
                var sharedS = new List<double>();
                if (gnodes != null)
                    foreach (var (node, smp) in gnodes)
                        if (smp >= 0 && smp < n && nodeWays.Contains(node) && ((IList)nodeWays[node]).Count > 1) sharedS.Add(st[smp]);
                sharedS.Sort();
                float laneC = half >= 2.6f ? -half * 0.5f : 0f;
                float[] us = { 0f, laneC + 0.78f, laneC - 0.78f };
                var car = new float[3][]; var drawn = new float[3][]; var cls = new byte[3][];
                for (int j = 0; j < 3; j++) { car[j] = new float[ns]; drawn[j] = new float[ns]; cls[j] = new byte[ns]; }
                var grad = new float[ns]; var cpos = new double2[ns]; var cdir = new double2[ns]; var bankAt = new float[ns]; var brAt = new bool[ns];
                int seg = 0;
                for (int k = 0; k < ns; k++)
                {
                    double s = math.min(k * PStep, L);
                    while (seg + 2 < n && st[seg + 1] < s) seg++;
                    double sl = st[seg + 1] - st[seg];
                    double t = sl > 1e-9 ? math.saturate((s - st[seg]) / sl) : 0;
                    var c = math.lerp(pts[seg], pts[seg + 1], t);
                    var dir = sl > 1e-9 ? (pts[seg + 1] - pts[seg]) / sl : new double2(0, 1);
                    var nrm = new double2(-dir.y, dir.x);
                    cpos[k] = c; cdir[k] = dir;
                    grad[k] = (float)math.lerp(hs[seg], hs[seg + 1], t);
                    brAt[k] = bridge != null && (bridge[seg] || bridge[seg + 1]);
                    bankAt[k] = float.NaN;
                    if (!Surveyed(c)) { for (int j = 0; j < 3; j++) { car[j][k] = drawn[j][k] = float.NaN; cls[j][k] = 5; } continue; }
                    stationsAll++;
                    if (roads.Nearest(new Utm33(c.x, c.y), 2, out var hc) && hc.Id == id) bankAt[k] = hc.Bank;
                    float refY = grad[k] + RoadConstants.RoadLift + RoadConstants.RoadRibbonLift + 0.3f;
                    for (int j = 0; j < 3; j++)
                    {
                        var p = c + nrm * us[j];
                        var pu = new Utm33(p.x, p.y);
                        var xz = FloatingOrigin.ToWorldXZ(pu);
                        world.ReferenceY = refY;
                        float cy = world.HeightAt(xz);
                        cls[j][k] = ClsCode(GroundSource(pu, id));
                        world.ReferenceY = float.NaN;
                        car[j][k] = cy;
                        drawn[j][k] = DrawnRoadY(xz, cy + 0.6f, cy - 1.0f);
                    }
                    // Cross section every 5 m: nine points over the carriageway, deviation from their best line.
                    if (k % 10 == 5 && cls[0][k] == 0)
                    {
                        bool okC = true, okD = true;
                        for (int q = 0; q < 9; q++)
                        {
                            float u = (q - 4) / 4f * half * 0.95f;
                            var p = c + nrm * u;
                            var xz = FloatingOrigin.ToWorldXZ(new Utm33(p.x, p.y));
                            world.ReferenceY = refY;
                            across[q] = world.HeightAt(xz);
                            world.ReferenceY = float.NaN;
                            acrossD[q] = DrawnRoadY(xz, across[q] + 0.6f, across[q] - 1.0f);
                            if (float.IsNaN(acrossD[q])) okD = false;
                            if (float.IsNaN(across[q])) okC = false;
                        }
                        float Dev(float[] y)
                        {
                            double sx = 0, sy = 0, sxx = 0, sxy = 0;
                            for (int q = 0; q < 9; q++) { double x = q - 4; sx += x; sy += y[q]; sxx += x * x; sxy += x * y[q]; }
                            double b = (9 * sxy - sx * sy) / (9 * sxx - sx * sx), a = (sy - b * sx) / 9;
                            double m = 0; for (int q = 0; q < 9; q++) m = math.max(m, math.abs(y[q] - (a + b * (q - 4))));
                            return (float)m;
                        }
                        xsN++;
                        if (okC) { float d = Dev(across); xsCar.Add(d); if (d > 0.02f) { xsCar2++; xsWorst.Add((d, c, id, hw, "car")); } }
                        if (okD) { float d = Dev(acrossD); xsDrawn.Add(d); if (d > 0.02f) { xsDrawn2++; xsWorst.Add((d, c, id, hw, "drawn")); } }
                    }
                }
                // Place along the way per station.
                var loc = new byte[ns];
                {
                    int si = 0;
                    for (int k = 0; k < ns; k++)
                    {
                        double s = k * PStep;
                        while (si + 1 < sharedS.Count && sharedS[si + 1] <= s) si++;
                        double dn = double.PositiveInfinity;
                        if (sharedS.Count > 0) { dn = math.abs(sharedS[si] - s); if (si + 1 < sharedS.Count) dn = math.min(dn, math.abs(sharedS[si + 1] - s)); }
                        double de = math.min(s, L - s);
                        loc[k] = (byte)(de <= 15 ? 2 : dn <= 15 ? 1 : 0);
                    }
                }
                // Metrics per line and surface.
                for (int j = 0; j < 3; j++)
                    for (int sf = 0; sf < 3; sf++)
                    {
                        var y = sf == 0 ? car[j] : sf == 1 ? drawn[j] : grad;
                        if (sf == 2 && j > 0) continue;   // the graded line is the centre's
                        for (int k = 0; k < ns; k++)
                        {
                            if (float.IsNaN(car[0][k]) || float.IsNaN(y[k])) continue;
                            var S = stats[PKey(sf, group, loc[k], cls[j][k])];
                            S.Points++;
                            float d1 = D2(y, k, PSpan[0]), d5 = D2(y, k, PSpan[1]), d20 = D2(y, k, PSpan[2]);
                            if (!float.IsNaN(d1)) { float a = math.abs(d1); if (a > 0.005f) S.D1[0]++; if (a > 0.01f) S.D1[1]++; if (a > 0.02f) S.D1[2]++; }
                            if (!float.IsNaN(d5))
                            {
                                float a = math.abs(d5);
                                if (a > 0.01f) S.D5[0]++; if (a > 0.02f) S.D5[1]++; if (a > 0.05f) S.D5[2]++; if (a > 0.10f) S.D5[3]++;
                                S.Max5 = math.max(S.Max5, a);
                                if ((k & 3) == 0) S.Abs5.Add(a);
                            }
                            double r20 = float.IsNaN(d20) || math.abs(d20) < 1e-9 ? double.PositiveInfinity : 100.0 / d20;   // + sag, − crest
                            bool under = r20 < 0 ? -r20 < crest : r20 < sag;
                            if (!float.IsNaN(d20) && under) S.Floor[r20 < 0 ? 0 : 1]++;
                            if (k >= 1 && k + 2 < ns && !float.IsNaN(y[k - 1]) && !float.IsNaN(y[k + 1]) && !float.IsNaN(y[k + 2]))
                            {
                                float dPrev = y[k] - y[k - 1], dHere = y[k + 1] - y[k], dNext = y[k + 2] - y[k + 1];
                                if (math.abs(dHere - 0.5f * (dPrev + dNext)) > 0.02f) S.Steps[0]++;
                            }
                            if (sf < 2 && !float.IsNaN(d5) && math.abs(d5) > 0.02f)
                            {
                                var p = cpos[k] + new double2(-cdir[k].y, cdir[k].x) * us[j];
                                var ll = Proj.ToLatLon(new Utm33(p.x, p.y));
                                bumpCsv.Append(string.Format(inv, "{0},{1},{2:0.000000},{3:0.000000},{4:0.0},{5:0.0},{6},{7},{8},{9},{10},{11},{12:0.0000},{13:0.0000},{14:0.0000},{15:0},{16:0}\n",
                                    PSurf[sf], j, ll.Lat, ll.Lon, p.x, p.y, id, hw, kmh, PLoc[loc[k]], PGroup[group], ClsName(cls[j][k]), d1, d5, d20, r20, r20 < 0 ? crest : sag));
                            }
                        }
                    }
                // Spot candidates: the car's d2 over 5 m on any line.
                for (int k = 0; k < ns; k++)
                for (int list = 0; list < 3; list++)
                {
                    // 0: the car's ground anywhere; 1: the car's ground mid-road on the own road (no other surface within ±5 m); 2: the drawn road, mid-road.
                    if (list > 0 && loc[k] != 0) continue;
                    int bj = -1; float best = 0.015f;
                    for (int j = 0; j < 3; j++)
                    {
                        if (list > 0) { bool own = true; for (int q = math.max(0, k - 10); q <= math.min(ns - 1, k + 10) && own; q++) own = cls[j][q] == 0; if (!own) continue; }
                        float d5 = D2(list == 2 ? drawn[j] : car[j], k, PSpan[1]);
                        if (!float.IsNaN(d5) && math.abs(d5) > best) { best = math.abs(d5); bj = j; }
                    }
                    if (bj < 0) continue;
                    int w0 = math.max(0, k - 80), w1 = math.min(ns - 1, k + 80);
                    var spt = new PSpot
                    {
                        List = list, Way = id, Hw = hw, Name = name, Kmh = kmh, Line = bj, P = cpos[k], Dir = cdir[k], S = k * PStep, Score = best,
                        ScoreDrawn = math.abs(D2(drawn[bj], k, PSpan[1])), CarAt = math.abs(D2(car[bj], k, PSpan[1])), K0 = k - w0,
                        Car = car[bj].Skip(w0).Take(w1 - w0 + 1).ToArray(), Drawn = drawn[bj].Skip(w0).Take(w1 - w0 + 1).ToArray(),
                        Grad = grad.Skip(w0).Take(w1 - w0 + 1).ToArray(), Cls = cls[bj].Skip(w0).Take(w1 - w0 + 1).ToArray(),
                    };
                    spt.Pos = new double2[w1 - w0 + 1];
                    for (int q = w0; q <= w1; q++) spt.Pos[q - w0] = cpos[q] + new double2(-cdir[q].y, cdir[q].x) * us[bj];
                    // Cause.
                    float g5 = D2(grad, k, PSpan[1]);
                    spt.Graded5 = g5;
                    var srcs = new HashSet<string>();
                    float dd = 0;
                    for (int q = math.max(0, k - 10); q <= math.min(ns - 1, k + 10); q++)
                    {
                        srcs.Add(ClsName(cls[bj][q]));
                        if (!float.IsNaN(drawn[bj][q]) && !float.IsNaN(car[bj][q])) dd = math.max(dd, math.abs(drawn[bj][q] - car[bj][q]));
                    }
                    spt.DrawnDiff = dd;
                    spt.Src = string.Join("+", srcs.OrderBy(x => x));
                    float bank5 = float.NaN;
                    if (k >= 5 && k + 5 < ns && !float.IsNaN(bankAt[k - 5]) && !float.IsNaN(bankAt[k]) && !float.IsNaN(bankAt[k + 5]))
                        bank5 = (bankAt[k + 5] - 2 * bankAt[k] + bankAt[k - 5]) * us[bj];
                    spt.Bank5 = bank5;
                    double s0 = k * PStep, dEnd = math.min(s0, L - s0);
                    var near = new StringBuilder();
                    float myMound = MoundRule(w);
                    if (dEnd <= 40)
                    {
                        var endNode = RoadGraph.NodeKey(s0 < L - s0 ? w.Nodes[0] : w.Nodes[w.Nodes.Count - 1]);
                        near.Append(FormattableString.Invariant($"way end {dEnd:0} m (mound {myMound:0.0}"));
                        if (endWays.TryGetValue(endNode, out var partners))
                            foreach (var o in partners) if (o != id && raw.TryGetValue(o, out var ow)) near.Append(FormattableString.Invariant($"; {o} {ow.Kind} {(ow.Maxspeed > 0 ? ow.Maxspeed.ToString() : "-")} mound {MoundRule(ow):0.0}"));
                        near.Append(") ");
                    }
                    double dShared = double.PositiveInfinity;
                    foreach (var x in sharedS) dShared = math.min(dShared, math.abs(x - s0));
                    if (dShared <= 40) near.Append(FormattableString.Invariant($"shared node {dShared:0} m; "));
                    double bx = cpos[k].x / regionSize, by = cpos[k].y / regionSize;
                    double dBorder = math.min(math.abs(bx - math.round(bx)), math.abs(by - math.round(by))) * regionSize;
                    if (dBorder <= 40) near.Append(FormattableString.Invariant($"region border {dBorder:0} m; "));
                    double dBridge = double.PositiveInfinity;
                    for (int q = math.max(0, k - 80); q <= math.min(ns - 1, k + 80); q++) if (brAt[q]) dBridge = math.min(dBridge, math.abs(q - k) * PStep);
                    if (dBridge <= 40) near.Append(FormattableString.Invariant($"bridge {dBridge:0} m; "));
                    if (grad[k] <= RoadGraph.MinGradeGround + 0.05f) near.Append("sea clamp; ");
                    spt.Near = near.ToString().Trim();
                    bool moundStep = false;
                    if (dEnd <= 40 && endWays.TryGetValue(RoadGraph.NodeKey(s0 < L - s0 ? w.Nodes[0] : w.Nodes[w.Nodes.Count - 1]), out var ps))
                        foreach (var o in ps) if (o != id && raw.TryGetValue(o, out var ow) && math.abs(MoundRule(ow) - myMound) > 0.05f) moundStep = true;
                    string fitWhere = dEnd <= 30 ? (moundStep ? "way joint, mound step" : "way joint") : dBorder <= 30 ? "region border" : dShared <= 30 ? "shared node" : dBridge <= 30 ? "bridge end" : "mid-profile";
                    float dBank = float.NaN;
                    if (k >= 10 && k + 10 < ns && !float.IsNaN(bankAt[k - 10]) && !float.IsNaN(bankAt[k + 10])) dBank = math.abs(bankAt[k + 10] - bankAt[k - 10]) / 10f;   // per metre
                    if (list == 2)
                        spt.Cause = spt.CarAt >= 0.6f * best ? "drawn follows the car's ground" : !float.IsNaN(dBank) && dBank > 0.0005f ? FormattableString.Invariant($"drawn only: bank run-off (quad twist); {dBank * 1000:0.0} ‰/m") : "drawn only: other";
                    else if (srcs.Any(x => x != "road")) spt.Cause = "ground source " + spt.Src;
                    else if (!float.IsNaN(g5) && math.abs(g5) >= 0.6f * best) spt.Cause = "graded line: " + fitWhere;
                    else if (!float.IsNaN(bank5) && math.abs(bank5) >= 0.4f * best) spt.Cause = "bank (cross slope run-off)";
                    else spt.Cause = "graded+bank mix: " + fitWhere;
                    if (dd > 0.02f) spt.Cause += "; drawn≠car " + dd.ToString("0.000", inv);
                    spots.Add(spt);
                }
                if (spots.Count > 60000) { spots.Sort((a, b) => b.Score.CompareTo(a.Score)); spots.RemoveRange(30000, spots.Count - 30000); }
            }
            double surveyS = sw.Elapsed.TotalSeconds;
            // ---- report
            float P(List<float> l, double q) { if (l.Count == 0) return float.NaN; return l[math.min(l.Count - 1, (int)(q * l.Count))]; }
            long ribbonVerts = 0, ribbonTris = 0; int ribbonMeshes = 0;
            foreach (var go in ((Dictionary<TileKey, GameObject>)typeof(GameController).GetField("ribbons", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).GetValue(game)).Values)
            {
                var mf = go != null ? go.GetComponent<MeshFilter>() : null;
                if (mf == null || mf.sharedMesh == null) continue;
                ribbonMeshes++; ribbonVerts += mf.sharedMesh.vertexCount;
                for (int smi = 0; smi < mf.sharedMesh.subMeshCount; smi++) ribbonTris += mf.sharedMesh.GetIndexCount(smi) / 3;
            }
            var sb = new StringBuilder($"# {DateTime.UtcNow:yyyy-MM-dd HH:mm} UTC  {(live ? "live " + query : "fake")}  profile survey radius {profileRadius:0} m, {stationsAll} stations ({stationsAll * PStep / 1000:0.0} km of way) in {surveyS:0} s; ribbon meshes {ribbonMeshes}: {ribbonVerts} vertices, {ribbonTris} triangles\n");
            sb.Append("d2(span) = h(s+span/2) - 2h(s) + h(s-span/2); lines: centre and the right lane's two wheel tracks; car = TileWorld.HeightAt, drawn = ribbon raycast, graded = the way's graded centre line\n");
            sb.Append("key surface|group|loc|cls: points  |d2 1m|>0.5/1/2cm  |d2 5m|>1/2/5/10cm (p99, max)  R20 under N100 floor crest/sag  steps>2cm\n");
            for (int sf = 0; sf < 3; sf++)
            {
                void Line(string label, Func<int, int, int, bool> pick)
                {
                    var L = new List<PStat>();
                    for (int g = 0; g < 4; g++) for (int lc = 0; lc < 3; lc++) for (int c = 0; c < 6; c++) if (pick(g, lc, c)) L.Add(stats[PKey(sf, g, lc, c)]);
                    long pts = L.Sum(x => x.Points);
                    if (pts == 0) return;
                    var abs = L.SelectMany(x => x.Abs5).ToList(); abs.Sort();
                    sb.Append(FormattableString.Invariant($"{label,-44} {pts,9}  d1 {L.Sum(x => x.D1[0]),7} {L.Sum(x => x.D1[1]),6} {L.Sum(x => x.D1[2]),6}  d5 {L.Sum(x => x.D5[0]),7} {L.Sum(x => x.D5[1]),6} {L.Sum(x => x.D5[2]),6} {L.Sum(x => x.D5[3]),5} (p99 {P(abs, 0.99) * 100:0.00} cm, max {L.Max(x => x.Max5) * 100:0.0} cm)  floor {L.Sum(x => x.Floor[0]),7} {L.Sum(x => x.Floor[1]),7}  steps {L.Sum(x => x.Steps[0]),6}\n"));
                }
                string surf = PSurf[sf];
                Line($"{surf} ALL", (g, lc, c) => true);
                for (int l = 0; l < 3; l++) { int ll = l; Line($"{surf} loc={PLoc[l]}", (g, lc, c) => lc == ll); }
                for (int c0 = 0; c0 < 5; c0++) { int cc = c0; Line($"{surf} cls={ClsName((byte)c0)}", (g, lc, c) => c == cc); }
                for (int g0 = 0; g0 < 4; g0++) { int gg = g0; Line($"{surf} group={PGroup[g0]}", (g, lc, c) => g == gg); }
                for (int g0 = 0; g0 < 4; g0++) { int gg = g0; Line($"{surf} group={PGroup[g0]} loc=mid cls=road", (g, lc, c) => g == gg && lc == 0 && c == 0); }
            }
            xsCar.Sort(); xsDrawn.Sort();
            sb.Append(FormattableString.Invariant($"cross section (9 points over 0.95 x the carriageway, every 5 m on the own road; max deviation from the best line): stations {xsN}; car n {xsCar.Count} p50 {P(xsCar, 0.5) * 100:0.00} p99 {P(xsCar, 0.99) * 100:0.00} max {(xsCar.Count > 0 ? xsCar[xsCar.Count - 1] * 100 : 0):0.0} cm >2cm {xsCar2}; drawn n {xsDrawn.Count} p50 {P(xsDrawn, 0.5) * 100:0.00} p99 {P(xsDrawn, 0.99) * 100:0.00} max {(xsDrawn.Count > 0 ? xsDrawn[xsDrawn.Count - 1] * 100 : 0):0.0} cm >2cm {xsDrawn2}\n"));
            // Per list: causes over the places (one per 30 m), then the worst 50.
            spots.Sort((a, b) => b.Score.CompareTo(a.Score));
            var lists = new List<PSpot>[3];
            string[] listName = { "car's ground, anywhere on the way", "car's ground, MID-ROAD on the own road only", "drawn road, MID-ROAD on the own road only" };
            for (int li = 0; li < 3; li++)
            {
                var taken = new List<PSpot>();
                foreach (var s in spots) { if (s.List != li) continue; if (taken.Any(o => math.distance(o.P, s.P) < 30)) continue; taken.Add(s); }
                lists[li] = taken;
                sb.Append($"== {listName[li]}: places with |d2 5m| > 1.5 cm on any line, one per 30 m: {taken.Count}; by cause:\n");
                foreach (var g in taken.GroupBy(s => s.Cause.Split(';')[0]).OrderByDescending(g => g.Count()))
                    sb.Append(FormattableString.Invariant($"  {g.Count(),5}  (>3 cm {g.Count(s => s.Score > 0.03f),4}, >5 cm {g.Count(s => s.Score > 0.05f),4})  {g.Key}\n"));
                sb.Append("  worst 50 (score d2 5m, car d2 5m, drawn d2 5m, graded d2 5m, bank part, lat,lon, way, highway kmh, line, cause | near):\n");
                var l50 = taken.Take(50).ToList();
                for (int i = 0; i < l50.Count; i++)
                {
                    var s = l50[i];
                    var ll = Proj.ToLatLon(new Utm33(s.P.x, s.P.y));
                    sb.Append(FormattableString.Invariant($"  {li}.{i,-2} {s.Score * 100,6:0.0} {s.CarAt * 100,6:0.0} {s.ScoreDrawn * 100,6:0.0} {s.Graded5 * 100,6:0.0} {s.Bank5 * 100,6:0.0} cm  {ll.Lat:0.000000},{ll.Lon:0.000000} way {s.Way} {s.Hw} \"{s.Name}\" {s.Kmh} s {s.S:0} line {s.Line}  {s.Cause} | {s.Near}\n"));
                }
            }
            var list50 = lists[1].Take(50).Concat(lists[2].Take(30)).Concat(lists[0].Take(20)).ToList();
            xsWorst.Sort((a, b) => b.v.CompareTo(a.v));
            sb.Append("worst cross sections:\n");
            var xt = new List<double2>();
            foreach (var x in xsWorst) { if (xt.Count >= 12) break; if (xt.Any(o => math.distance(o, x.p) < 30)) continue; xt.Add(x.p); var ll = Proj.ToLatLon(new Utm33(x.p.x, x.p.y)); sb.Append(FormattableString.Invariant($"  {x.v * 100:0.0} cm {x.surf} {ll.Lat:0.000000},{ll.Lon:0.000000} way {x.way} {x.hw}\n")); }
            File.WriteAllText(Path.Combine(outDir, "profile.txt"), sb.ToString());
            File.WriteAllText(Path.Combine(outDir, "profile_bumps.csv"), bumpCsv.ToString());
            var sp = new StringBuilder("spot,list,i,s,car,drawn,graded,cls,hitId,hitD,hitHalf,hitY,hitBank,hitPx,hitPy,side\n");
            for (int i = 0; i < list50.Count; i++)
            {
                var s = list50[i];
                for (int q = 0; q < s.Car.Length; q++)
                {
                    // What the car's ground stood on there: the nearest ground road's hit (TileWorld.HeightAt's GroundRoad).
                    string hitS = ",,,,,,,";
                    if (s.Pos != null && roads.Nearest(new Utm33(s.Pos[q].x, s.Pos[q].y), 24, RoadLayer.Ground, out var hq))
                        hitS = string.Format(inv, "{0},{1:0.000},{2:0.00},{3:0.0000},{4:0.0000},{5:0.00},{6:0.00},{7}", hq.Id, hq.Distance, hq.Half, hq.RoadY, hq.Bank, hq.Point.x - s.Pos[q].x, hq.Point.y - s.Pos[q].y, hq.Side);
                    sp.Append(string.Format(inv, "{0},{1},{2},{3:0.0},{4:0.0000},{5:0.0000},{6:0.0000},{7},{8}\n", i, s.List, q, (q - s.K0) * PStep, s.Car[q], s.Drawn[q], s.Grad[q], ClsName(s.Cls[q]), hitS));
                }
            }
            File.WriteAllText(Path.Combine(outDir, "profile_spots.csv"), sp.ToString());
            Debug.Log("PreviewShots profile:\n" + sb);
            // Shots of the listed places near the start: low along the road (a bump shows against the far road) and from above.
            var rig = UnityEngine.Object.FindAnyObjectByType<Rally.Presentation.CameraRig>();
            int shotN = 0;
            for (int i = 0; i < list50.Count && shotN < 10; i++)
            {
                var s = list50[i];
                if (math.distance(s.P, start2) > 700) continue;
                shotN++;
                var at = FloatingOrigin.ToWorldXZ(new Utm33(s.P.x, s.P.y));
                var fwd = (float2)math.normalizesafe(s.Dir, new double2(0, 1));
                var side = new float2(fwd.y, -fwd.x);
                int idx = i;
                shots.Enqueue(($"17_bump_{idx:00}_low", () => { if (rig != null) rig.enabled = false; Look(at - fwd * 30f, 0.9f, at + fwd * 15f, 0.1f); }));
                shots.Enqueue(($"17_bump_{idx:00}_side", () => Look(at + side * 18f, 0.6f, at, 0.2f)));
            }
        }

        /// <summary>h(k + m) − 2 h(k) + h(k − m) (NaN when any is missing or out of range).</summary>
        static float D2(float[] y, int k, int span)
        {
            int m = span / 2;
            if (k - m < 0 || k + m >= y.Length) return float.NaN;
            float a = y[k - m], b = y[k], c = y[k + m];
            return float.IsNaN(a) || float.IsNaN(b) || float.IsNaN(c) ? float.NaN : a - 2 * b + c;
        }
    }
}
