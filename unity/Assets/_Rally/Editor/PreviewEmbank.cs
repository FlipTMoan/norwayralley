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
    /// <c>-previewEmbank</c> (plan_20261212_embankment Phase 0: "roads on a built road body"): what the terrain does under and beside
    /// the roads, measured the same way before and after a carve change. Once the overlays are in, every drivable way of the loaded
    /// tiles is walked every 1 m (stations off junction pieces, decks and tunnels), and at each station:
    /// <list type="bullet">
    /// <item><b>terrain above the asphalt</b>: the carved ground (<see cref="TileWorld.CarvedHeightAt"/>, the CPU copy of the drawn
    /// height grid, fine blended into coarse) against the car's ground (<see cref="TileWorld.HeightAt"/>, the ribbon) at seven points
    /// across the carriageway and shoulders, where the station's own road answers the car's ground;</item>
    /// <item>a cross section each side every 0.5 m from the shoulder edge e out past the carve's reach (cut short where another road
    /// is nearer): <b>slope roughness</b> = RMS of the second difference of the carved ground over d ∈ (e, e + 6 m) (cm),
    /// <b>along roughness</b> = the second difference along the road at e + 3 m, <b>toe</b> = the first offset past e where the carve
    /// meets the natural ground (±2 cm) and its <b>wander</b> = its std over 20 m, <b>fill / cut</b> = the terrace height over the
    /// natural ground at e + 5 m, <b>unfinished</b> = sides whose carve has not met the natural ground at e + 13 m;</item>
    /// <item><b>mound</b> on flat ground: the asphalt at the centre over the natural ground there, where the ground is level both
    /// sides (by road kind);</item>
    /// <item><b>vertical curves</b> of every graded way (Core/ProfileCurvature): samples under the N100 crest / sag floor for the
    /// design speed, the grade change per 10 m, and the sharpest crest against the radius a car at the design speed takes off on.</item>
    /// </list>
    /// Each station is classed by the fine tile's weight there (fine, blend, coarse-only). Then every loaded tile is carved again three
    /// times, timed (per tile and kind; with <c>-previewNoCompute</c> the CPU carve, else the compute dispatch), with the managed heap
    /// before and after. Writes DIR/embank.txt and DIR/embank_worst.csv. <c>-previewEmbankSpots "NAME@LAT,LON;…"</c> shoots each spot
    /// (snapped to the nearest road): 21_NAME_chase (behind, along the road), _above (from 35 m up) and _side (low, across both
    /// faces). <c>-previewDitchAB</c> then shoots the first spot again with RoadBody.Ditch Off, Shallow and Deep (22_NAME_ditch_*),
    /// carving everything again for each; <c>-previewDitch off|shallow|deep</c> sets it for the whole run. Both read RoadBody by
    /// reflection, so the tool also runs on a checkout from before it (the "before" survey).
    /// </summary>
    public static partial class PreviewShots
    {
        static bool embankSurvey, embankDitchAB;
        static string embankSpots, embankDitch;
        static double embankSettleAt;

        static void EmbankArgs(string[] args)
        {
            embankSurvey = Array.IndexOf(args, "-previewEmbank") >= 0;
            embankDitchAB = Array.IndexOf(args, "-previewDitchAB") >= 0;
            embankSpots = Arg(args, "-previewEmbankSpots");
            embankDitch = Arg(args, "-previewDitch");
            if (embankDitch != null) SetDitch(embankDitch);
            if (Array.IndexOf(args, "-previewNoStreams") >= 0) typeof(TileWorld).GetField("CarveStreams")?.SetValue(null, false);   // A/B: carve time without them
        }

        /// <summary>Rally.Core.RoadBody.Ditch by name (reflection: absent before the road body existed). False when there is none.</summary>
        static bool SetDitch(string mode)
        {
            var t = Type.GetType("Rally.Core.RoadBody, Rally.Core");
            var f = t?.GetField("Ditch");
            if (f == null) { Debug.Log("PreviewShots embank: no RoadBody.Ditch in this build"); return false; }
            f.SetValue(null, Enum.Parse(f.FieldType, mode, ignoreCase: true));
            Debug.Log($"PreviewShots embank: RoadBody.Ditch = {f.GetValue(null)}");
            return true;
        }

        /// <summary>The overlays are in: a few seconds more for the compute carve's readbacks to reach the CPU copies.</summary>
        static bool EmbankSettled(double now)
        {
            if (embankSettleAt == 0) embankSettleAt = now + 5;
            return now >= embankSettleAt;
        }

        sealed class EmbStats
        {
            public int Stations, Points, Above0, Above2, Above5, Sides, Unfinished, Truncated;
            public float AboveMax;
            public readonly List<float> Rough = new List<float>(), Along = new List<float>(), ToeStd = new List<float>(), FillCut = new List<float>();
        }

        sealed class EmbWorst { public string Kind; public double2 P; public float V; public long Way; public string Hw, Name; }

        static string RoadGroup(string hw, int maxspeed)
        {
            switch (hw)
            {
                case "residential": case "living_street": case "pedestrian": return "street";
                case "motorway": case "trunk": case "primary": case "secondary":
                case "motorway_link": case "trunk_link": case "primary_link": case "secondary_link": return maxspeed > 0 && maxspeed <= 50 ? "street" : "main";
                case "tertiary": case "tertiary_link": case "unclassified": return maxspeed > 0 && maxspeed <= 50 ? "street" : "minor";
                default: return maxspeed > 0 && maxspeed <= 50 ? "street" : "track/service";
            }
        }

        static void EmbankReport()
        {
            var inv = CultureInfo.InvariantCulture;
            var roads = (RoadGraph)world.Roads;
            var graded = (IDictionary)Field(roads, "graded");
            var inputs = (IDictionary)Field(roads, "inputs");
            var raw = new Dictionary<long, Rally.Geo.RoadWay>();
            foreach (DictionaryEntry e in inputs)
            {
                if (!roads.HasTile((TileKey)e.Key)) continue;
                var data = (Rally.Geo.RoadGraphData)e.Value.GetType().GetField("Item1").GetValue(e.Value);
                if (data?.Ways == null) continue;
                foreach (var w in data.Ways) raw[w.Id] = w;
            }
            bool Surveyed(double2 p)
            {
                for (int dj = -1; dj <= 1; dj++)
                    for (int di = -1; di <= 1; di++)
                        if (!roads.HasTile(TileKey.At(TileKind.Coarse, new Utm33(p.x + di * 16, p.y + dj * 16)))) return false;
                return true;
            }
            string Category(Utm33 p)
            {
                if (world.Tiles.TryGetValue(TileKey.At(TileKind.Fine, p), out var f) && f.HasHeights)
                {
                    float w = world.FineWeight(f, p);
                    return w >= 0.999f ? "fine" : w <= 0.001f ? "coarse" : "blend";
                }
                return "coarse";
            }
            var stats = new Dictionary<string, EmbStats> { ["fine"] = new EmbStats(), ["blend"] = new EmbStats(), ["coarse"] = new EmbStats() };
            var mound = new Dictionary<string, List<float>>();
            var worst = new List<EmbWorst>();
            var js = roads as IJunctionSurfaces;
            const float Step = 0.5f; const int K = 26;   // e .. e + 13 m: the band's apron (2 m), the carve's reach (10 m) and one more metre
            var h = new float[2, K + 1]; var g = new float[2, K + 1]; var len = new int[2];
            float[] lat = { -1f, -0.5f, 0f, 0.5f, 1f };   // × half; plus the two shoulder edges
            var sw = System.Diagnostics.Stopwatch.StartNew();
            // Vertical curves per way, by road group.
            var vc = new Dictionary<string, (int samples, int crests, int sags, List<float> dg, double worstRatio, string worst)>();
            foreach (DictionaryEntry e in graded)
            {
                long id = (long)e.Key;
                if (!raw.TryGetValue(id, out var w)) continue;
                var spec = ProfileGrader.LaneSpecFor(w.Tags);
                if (spec == null) continue;
                string hw = w.Kind ?? "", name = w.Name ?? "", group = RoadGroup(hw, w.Maxspeed);
                var pts = (List<double2>)Field(e.Value, "Points");
                var hs = (double[])Field(e.Value, "Heights");
                var bridge = (bool[])Field(e.Value, "Bridge");
                var tunnel = Field(e.Value, "Tunnel").ToString();
                if (pts == null || hs == null || pts.Count < 2) continue;
                // ---- the long section
                if (tunnel == "None" && pts.Count >= 3)
                {
                    var st = new double[pts.Count];
                    for (int i = 1; i < pts.Count; i++) st[i] = st[i - 1] + math.distance(pts[i], pts[i - 1]);
                    int kmh = ProfileCurvature.DesignKmh(hw, w.Maxspeed);
                    var r = ProfileCurvature.Radii(st, hs, kmh, out int cu, out int su);
                    if (!vc.TryGetValue(group, out var a)) a = (0, 0, 0, new List<float>(), double.PositiveInfinity, "");
                    a.samples += pts.Count; a.crests += cu; a.sags += su;
                    double v = kmh / 3.6, launch = v * v / 9.81;
                    for (int i = 1; i + 1 < pts.Count; i++)
                    {
                        if (bridge != null && bridge[i]) continue;
                        double dg = ProfileCurvature.GradeChange(st, hs, st[i]);
                        if (!double.IsNaN(dg)) a.dg.Add((float)math.abs(dg));
                        if (r[i] < 0 && -r[i] / launch < a.worstRatio)
                        {
                            var ll = Proj.ToLatLon(new Utm33(pts[i].x, pts[i].y));
                            a.worstRatio = -r[i] / launch;
                            a.worst = FormattableString.Invariant($"{ll.Lat:0.000000},{ll.Lon:0.000000} way {id} {hw} \"{name}\" {kmh} km/h crest R {-r[i]:0} m (launch {launch:0} m)");
                        }
                    }
                    vc[group] = a;
                }
                if (tunnel != "None") continue;
                // ---- the cross sections
                var toes = new List<float>[] { new List<float>(), new List<float>() };
                for (int i = 0; i + 1 < pts.Count; i++)
                {
                    if (bridge != null && (bridge[i] || bridge[i + 1])) continue;
                    double L = math.distance(pts[i], pts[i + 1]);
                    if (L < 1e-3) continue;
                    var dir = (pts[i + 1] - pts[i]) / L; var nrm = new double2(-dir.y, dir.x);
                    float prev1L = float.NaN, prev2L = float.NaN, prev1R = float.NaN, prev2R = float.NaN;
                    for (double s = 0.5; s < L; s += 1.0)
                    {
                        var c = math.lerp(pts[i], pts[i + 1], s / L);
                        var cu = new Utm33(c.x, c.y);
                        if (!Surveyed(c)) continue;
                        if (!roads.Nearest(cu, 3, RoadLayer.Ground, out var q) || q.Id != id) continue;   // another road's band (a junction, a parallel way)
                        if (js != null && js.JunctionSurfaceAt(cu, out _, out _)) continue;
                        if (roads.BridgeSegmentCount > 0 && roads.Nearest(cu, 20, RoadLayer.Deck, out _)) continue;
                        if (roads.TunnelSegmentCount > 0 && roads.Nearest(cu, 20, RoadLayer.Tunnel, out _)) continue;
                        string cat = Category(cu);
                        var S = stats[cat];
                        S.Stations++;
                        float half = q.Half, sh = RoadConstants.ShoulderOf(half), e0 = half + sh;
                        float terrace = q.RoadY + RoadConstants.RoadLift + RoadConstants.CarveLift;
                        // Terrain above the asphalt: seven points across the paved width and the shoulders.
                        for (int k = 0; k < lat.Length + 2; k++)
                        {
                            double off = k < lat.Length ? lat[k] * half : (k == lat.Length ? -1 : 1) * (e0 - 0.05f);
                            var p = c + nrm * off;
                            var pu = new Utm33(p.x, p.y);
                            if (GroundSource(pu, id) != "road") continue;
                            var xz = FloatingOrigin.ToWorldXZ(pu);
                            float asphalt = world.HeightAt(xz), terrain = world.CarvedHeightAt(pu), above = terrain - asphalt;
                            S.Points++;
                            if (above > 0f) S.Above0++;
                            if (above > 0.02f) S.Above2++;
                            if (above > 0.05f) { S.Above5++; worst.Add(new EmbWorst { Kind = "above", P = p, V = above, Way = id, Hw = hw, Name = name }); }
                            S.AboveMax = math.max(S.AboveMax, above);
                        }
                        // Mound on level ground (both sides within 0.2 m of the centre's natural ground out to e + 3 m).
                        {
                            float gc = world.BaseHeightAt(cu), asphaltC = world.HeightAt(FloatingOrigin.ToWorldXZ(cu));
                            bool level = true;
                            foreach (int sd in new[] { -1, 1 })
                                foreach (float d in new[] { e0, e0 + 3f })
                                {
                                    var p = c + nrm * (sd * d);
                                    if (math.abs(world.BaseHeightAt(new Utm33(p.x, p.y)) - gc) > 0.2f) level = false;
                                }
                            if (level && cat != "blend")
                            {
                                string mk = group + "/" + cat;
                                if (!mound.TryGetValue(mk, out var ml)) mound[mk] = ml = new List<float>();
                                ml.Add(asphaltC - gc);
                            }
                        }
                        // The cross section each side.
                        for (int sd = 0; sd < 2; sd++)
                        {
                            double sign = sd == 0 ? 1 : -1;   // 0: left of the way's direction
                            len[sd] = K + 1;
                            for (int k = 0; k <= K; k++)
                            {
                                float d = e0 + k * Step;
                                var p = c + nrm * (sign * d);
                                var pu = new Utm33(p.x, p.y);
                                if (k > 0 && (k & 3) == 0)
                                {
                                    if (roads.Nearest(pu, d, RoadLayer.Ground, out var o) && o.Id != id && o.Distance < d - 0.5) { len[sd] = k; break; }
                                    if (js != null && js.JunctionSurfaceAt(pu, out _, out _)) { len[sd] = k; break; }
                                }
                                h[sd, k] = world.CarvedHeightAt(pu);
                                g[sd, k] = world.BaseHeightAt(pu);
                            }
                            S.Sides++;
                            if (len[sd] <= K) S.Truncated++;
                            if (len[sd] > 12)
                            {
                                double sum = 0; int n = 0;
                                for (int k = 1; k <= 11; k++) { float d2 = h[sd, k + 1] - 2 * h[sd, k] + h[sd, k - 1]; sum += d2 * d2; n++; }
                                S.Rough.Add((float)math.sqrt(sum / n) * 100f);
                            }
                            float toe = float.NaN;
                            for (int k = 0; k < len[sd]; k++) if (math.abs(h[sd, k] - g[sd, k]) < 0.02f) { toe = k * Step; break; }
                            toes[sd].Add(toe);
                            if (float.IsNaN(toe) && len[sd] == K + 1) { S.Unfinished++; worst.Add(new EmbWorst { Kind = "unfinished", P = c + nrm * (sign * (e0 + K * Step)), V = h[sd, K] - g[sd, K], Way = id, Hw = hw, Name = name }); }
                            if (len[sd] > 10) S.FillCut.Add(terrace - g[sd, 10]);
                            if (len[sd] > 6)
                            {
                                float h6 = h[sd, 6];
                                ref float p1 = ref (sd == 0 ? ref prev1L : ref prev1R), p2 = ref (sd == 0 ? ref prev2L : ref prev2R);
                                if (!float.IsNaN(p1) && !float.IsNaN(p2)) S.Along.Add(math.abs(h6 - 2 * p1 + p2) * 100f);
                                p2 = p1; p1 = h6;
                            }
                            else { if (sd == 0) prev1L = prev2L = float.NaN; else prev1R = prev2R = float.NaN; }
                        }
                    }
                }
                // Toe wander: std of the toe offset over 20 consecutive stations (at least 15 with a toe).
                for (int sd = 0; sd < 2; sd++)
                {
                    var l = toes[sd];
                    for (int a0 = 0; a0 + 20 <= l.Count; a0 += 20)
                    {
                        var win = l.GetRange(a0, 20).Where(v => !float.IsNaN(v)).ToList();
                        if (win.Count < 15) continue;
                        float m = win.Average();
                        float std = (float)math.sqrt(win.Sum(v => (v - m) * (v - m)) / win.Count);
                        // the category of the window's first station is not kept; wander is reported for all stations together
                        stats["fine"].ToeStd.Add(std);
                    }
                }
            }
            // Terrain over the drawn junction pieces, car parks, squares and paths (JunctionPatch triangles: three points each, toward the
            // corners from the centroid): the carved ground against the polygon's own height there.
            var areaOver = new Dictionary<string, (int n, int o2, int o5, float max)>();
            var areaWorst = new List<EmbWorst>();
            foreach (DictionaryEntry e in (IDictionary)Field(roads, "patchesByTile"))
                foreach (JunctionPatch jp in (IEnumerable)e.Value)
                    for (int t = 0; t + 2 < jp.Tri.Length; t += 3)
                    {
                        int ia = jp.Tri[t], ib = jp.Tri[t + 1], ic = jp.Tri[t + 2];
                        var g0 = (jp.TriP[ia] + jp.TriP[ib] + jp.TriP[ic]) / 3; float y0 = (jp.TriY[ia] + jp.TriY[ib] + jp.TriY[ic]) / 3f;
                        if (!Surveyed(g0)) continue;
                        bool nearRoad = roads.Nearest(new Utm33(g0.x, g0.y), 15, RoadLayer.Ground, out _);
                        string key = (jp.Area ? "area/path" : "piece") + (nearRoad ? " ≤15 m from a road" : " farther");
                        if (!areaOver.TryGetValue(key, out var a)) a = (0, 0, 0, 0f);
                        foreach (var (pt, py) in new[] { (g0, y0), (math.lerp(g0, jp.TriP[ia], 0.7), math.lerp(y0, jp.TriY[ia], 0.7f)), (math.lerp(g0, jp.TriP[ib], 0.7), math.lerp(y0, jp.TriY[ib], 0.7f)), (math.lerp(g0, jp.TriP[ic], 0.7), math.lerp(y0, jp.TriY[ic], 0.7f)) })
                        {
                            float over = world.CarvedHeightAt(new Utm33(pt.x, pt.y)) - py;
                            a.n++; if (over > 0.02f) a.o2++; if (over > 0.05f) { a.o5++; if (jp.Area) areaWorst.Add(new EmbWorst { Kind = "terrain over area", P = pt, V = over, Hw = "", Name = "" }); }
                            a.max = math.max(a.max, over);
                        }
                        areaOver[key] = a;
                    }
            double surveyMs = sw.Elapsed.TotalMilliseconds;
            // ---- report
            float P(List<float> l, double qq) { if (l.Count == 0) return float.NaN; return l[math.min(l.Count - 1, (int)(qq * l.Count))]; }
            var sb = new StringBuilder($"# {DateTime.UtcNow:yyyy-MM-dd HH:mm} UTC  {(live ? "live " + query : "fake")}  {(noCompute ? "CPU carve (no compute, the WebGL 2 path)" : "compute carve")}  ditch {DitchName()}\n");
            sb.Append(FormattableString.Invariant($"survey {surveyMs / 1000:0.0} s; terrain = TileWorld.CarvedHeightAt (CPU copy of the drawn grid), asphalt = TileWorld.HeightAt (the car's ground), natural = BaseHeightAt\n"));
            foreach (var cat in new[] { "fine", "blend", "coarse" })
            {
                var S = stats[cat];
                S.Rough.Sort(); S.Along.Sort(); S.FillCut.Sort();
                sb.Append(FormattableString.Invariant($"[{cat}] stations {S.Stations}  terrain above asphalt: points {S.Points}  >0 {S.Above0}  >2cm {S.Above2}  >5cm {S.Above5}  max {S.AboveMax:0.000} m\n"));
                sb.Append(FormattableString.Invariant($"[{cat}]   slope roughness (cm, RMS 2nd diff over e..e+6 m at 0.5 m) n {S.Rough.Count} p50 {P(S.Rough, 0.5):0.00} p90 {P(S.Rough, 0.9):0.00} p99 {P(S.Rough, 0.99):0.00}; along e+3 m (cm, |2nd diff| at 1 m) n {S.Along.Count} p50 {P(S.Along, 0.5):0.00} p90 {P(S.Along, 0.9):0.00} p99 {P(S.Along, 0.99):0.00}\n"));
                int fill05 = S.FillCut.Count(v => v > 0.5f), fill15 = S.FillCut.Count(v => v > 1.5f), fill25 = S.FillCut.Count(v => v > 2.5f), cut05 = S.FillCut.Count(v => v < -0.5f), cut15 = S.FillCut.Count(v => v < -1.5f);
                sb.Append(FormattableString.Invariant($"[{cat}]   fill/cut at e+5 m (terrace - natural) sides {S.FillCut.Count}: p5 {P(S.FillCut, 0.05):0.00} p50 {P(S.FillCut, 0.5):0.00} p95 {P(S.FillCut, 0.95):0.00}; fill >0.5 {fill05} >1.5 {fill15} >2.5 {fill25} (guardrail); cut >0.5 {cut05} >1.5 {cut15}; sides {S.Sides}, cut short by another road {S.Truncated}, carve not at the natural ground at e+13 m {S.Unfinished}\n"));
            }
            {
                var t = stats["fine"].ToeStd; t.Sort();
                sb.Append(FormattableString.Invariant($"toe wander (m, std of the toe offset over 20 m, all categories) windows {t.Count} p50 {P(t, 0.5):0.000} p90 {P(t, 0.9):0.000} p99 {P(t, 0.99):0.000}\n"));
            }
            foreach (var kv in mound.OrderBy(k => k.Key))
            {
                var l = kv.Value; l.Sort();
                sb.Append(FormattableString.Invariant($"mound (asphalt centre over natural ground, level ground) {kv.Key,-20} n {l.Count,7} p10 {P(l, 0.1):0.000} p50 {P(l, 0.5):0.000} p90 {P(l, 0.9):0.000}\n"));
            }
            foreach (var kv in vc.OrderBy(k => k.Key))
            {
                var a = kv.Value; a.dg.Sort();
                sb.Append(FormattableString.Invariant($"vertical curves {kv.Key,-14} samples {a.samples,7}  under N100 floor: crest {a.crests} sag {a.sags}  |grade change per 10 m| p50 {P(a.dg, 0.5) * 100:0.00} % p99 {P(a.dg, 0.99) * 100:0.00} % max {(a.dg.Count > 0 ? a.dg[a.dg.Count - 1] * 100 : float.NaN):0.00} %; sharpest crest {a.worstRatio:0.00}× the launch radius: {a.worst}\n"));
            }
            foreach (var kv in areaOver.OrderBy(k => k.Key))
                sb.Append(FormattableString.Invariant($"terrain over drawn polygons ({kv.Key}): points {kv.Value.n} >2cm {kv.Value.o2} >5cm {kv.Value.o5} max {kv.Value.max:0.000} m\n"));
            worst.AddRange(areaWorst.OrderByDescending(w => w.V).Take(200));
            // Worst places (one per 30 m).
            foreach (var kind in new[] { "above", "unfinished", "terrain over area" })
            {
                var taken = new List<EmbWorst>();
                foreach (var w in worst.Where(x => x.Kind == kind).OrderByDescending(x => math.abs(x.V)))
                {
                    if (taken.Count >= 15) break;
                    if (taken.Any(o => math.distance(o.P, w.P) < 30)) continue;
                    taken.Add(w);
                }
                sb.Append($"worst {kind}:\n");
                foreach (var w in taken)
                {
                    var ll = Proj.ToLatLon(new Utm33(w.P.x, w.P.y));
                    sb.Append(FormattableString.Invariant($"  {w.V,7:0.000} {ll.Lat:0.000000},{ll.Lon:0.000000} way {w.Way} {w.Hw} \"{w.Name}\"\n"));
                }
            }
            // ---- carve time per tile and heap; then (compute path) every tile carved again, its readback awaited, and the compute carve
            // compared with the CPU carve of the same input (the HLSL twin): appended to embank.txt by the shot queue.
            sb.Append(CarveTiming());
            File.WriteAllText(Path.Combine(outDir, "embank.txt"), sb.ToString());
            var csv = new StringBuilder("kind,value,lat,lon,way,highway,name\n");
            foreach (var w in worst) { var ll = Proj.ToLatLon(new Utm33(w.P.x, w.P.y)); csv.Append(string.Format(inv, "{0},{1:0.000},{2:0.000000},{3:0.000000},{4},{5},\"{6}\"\n", w.Kind, w.V, ll.Lat, ll.Lon, w.Way, w.Hw, w.Name.Replace("\"", "'"))); }
            File.WriteAllText(Path.Combine(outDir, "embank_worst.csv"), csv.ToString());
            Debug.Log("PreviewShots embank:\n" + sb);
            if (!noCompute)
            {
                for (int k = 0; k < 10; k++) shots.Enqueue(($"skip_parity_wait{k}", () => { }));   // ~6 s for the readbacks of the carves just timed
                shots.Enqueue(("skip_parity", () =>
                {
                    string line = CarveParity();
                    File.AppendAllText(Path.Combine(outDir, "embank.txt"), line);
                    Debug.Log("PreviewShots embank: " + line);
                }));
            }
            EmbankShots();
        }

        static string DitchName()
        {
            var f = Type.GetType("Rally.Core.RoadBody, Rally.Core")?.GetField("Ditch");
            return f == null ? "(no road body)" : f.GetValue(null).ToString();
        }

        /// <summary>
        /// The plan's -previewCarveParity, part of this survey on the compute path: every loaded tile whose CPU copy holds the compute carve's
        /// result is carved again by the CPU job (CarveJob) from the same base heights and the same segments (TileWorld.CollectSegments), and
        /// the two are compared: the largest |Δh| on the flat band (mask 255), on the body / blend (128) and elsewhere.
        /// </summary>
        static string CarveParity()
        {
            var collect = typeof(TileWorld).GetMethod("CollectSegments", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            if (collect == null) return "carve parity: no TileWorld.CollectSegments\n";
            float band = 0, body = 0, rest = 0; int tiles = 0, cells = 0; string worst = "";
            foreach (var t in world.Tiles.Values)
            {
                if (!t.HasHeights || t.Frozen || !t.CpuInSync) continue;
                var args = new object[] { t, default(Unity.Collections.NativeArray<CarveSegment>) };
                int count = (int)collect.Invoke(world, args);
                var segs = (Unity.Collections.NativeArray<CarveSegment>)args[1];
                int n = t.Grid.N;
                var h = new Unity.Collections.NativeArray<float>(n * n, Unity.Collections.Allocator.TempJob);
                var m = new Unity.Collections.NativeArray<byte>(n * n, Unity.Collections.Allocator.TempJob);
                try
                {
                    Unity.Jobs.IJobParallelForExtensions.Schedule(new CarveJob { N = n, CellM = t.Key.CellM, Base = t.Base, Segments = segs, SegmentCount = count, Heights = h, Mask = m }, n, 16).Complete();
                    var gpu = t.Grid.Heights;
                    for (int i = 0; i < n * n; i++)
                    {
                        float dh = math.abs(gpu[i] - h[i]);
                        if (m[i] == 255) band = math.max(band, dh); else if (m[i] == 128) body = math.max(body, dh); else rest = math.max(rest, dh);
                        if (dh > 0.01f && worst.Length < 400) worst += FormattableString.Invariant($" {t.Key} cell {i % n},{i / n} gpu {gpu[i]:0.000} cpu {h[i]:0.000} mask {m[i]};");
                    }
                    tiles++; cells += n * n;
                }
                finally { h.Dispose(); m.Dispose(); if (segs.IsCreated) segs.Dispose(); }
            }
            return FormattableString.Invariant($"carve parity (compute vs CPU job, same input): tiles {tiles} cells {cells}: max |dh| band {band * 1000:0.000} mm, body/blend {body * 1000:0.000} mm, elsewhere {rest * 1000:0.000} mm{(worst.Length > 0 ? "; over 1 cm:" + worst : "")}\n");
        }

        /// <summary>Every loaded tile carved again three times, each carve timed; the median per tile by kind, and the managed heap.</summary>
        static string CarveTiming()
        {
            var tiles = world.Tiles.Values.Where(t => t.HasHeights && !t.Frozen).ToList();
            var times = new Dictionary<TileKind, List<double>> { [TileKind.Coarse] = new List<double>(), [TileKind.Fine] = new List<double>() };
            long heap0 = UnityEngine.Profiling.Profiler.GetMonoUsedSizeLong(), gc0 = GC.GetTotalMemory(false);
            int collections0 = GC.CollectionCount(0);
            var per = new Dictionary<TerrainTile, List<double>>();
            for (int rep = 0; rep < 3; rep++)
                foreach (var t in tiles)
                {
                    var sw = System.Diagnostics.Stopwatch.StartNew();
                    world.Carve(t);
                    sw.Stop();
                    if (!per.TryGetValue(t, out var l)) per[t] = l = new List<double>();
                    l.Add(sw.Elapsed.TotalMilliseconds);
                }
            long gc1 = GC.GetTotalMemory(false), heap1 = UnityEngine.Profiling.Profiler.GetMonoUsedSizeLong();
            foreach (var kv in per) { kv.Value.Sort(); times[kv.Key.Key.Kind].Add(kv.Value[1]); }
            var sb = new StringBuilder();
            foreach (var kind in new[] { TileKind.Coarse, TileKind.Fine })
            {
                var l = times[kind]; l.Sort();
                if (l.Count == 0) continue;
                sb.Append(FormattableString.Invariant($"carve per tile ({kind}, {(noCompute ? "CPU" : "compute dispatch")}, median of 3, editor): tiles {l.Count} mean {l.Average():0.00} ms p50 {l[l.Count / 2]:0.00} max {l[l.Count - 1]:0.00} ms total {l.Sum():0} ms\n"));
            }
            sb.Append(FormattableString.Invariant($"managed heap around 3 carves of {tiles.Count} tiles: GC.GetTotalMemory {gc0 / 1048576.0:0.0} -> {gc1 / 1048576.0:0.0} MB, mono used {heap0 / 1048576.0:0.0} -> {heap1 / 1048576.0:0.0} MB, gen0 collections {GC.CollectionCount(0) - collections0}\n"));
            return sb.ToString();
        }

        /// <summary>Show or hide the verge plants' cell renderers (GameController.verges, by reflection): the ditch shapes without the herbs in them.</summary>
        static void Verges(bool on)
        {
            var layer = typeof(GameController).GetField("verges", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)?.GetValue(game);
            if (layer == null) return;
            var cells = layer.GetType().GetField("cells", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)?.GetValue(layer) as IDictionary;
            if (cells == null) return;
            foreach (var c in cells.Values)
            {
                var r = c.GetType().GetField("Renderer")?.GetValue(c) as Renderer;
                if (r != null) r.enabled = on;
            }
        }

        static void EmbankShots()
        {
            if (embankSpots == null) return;
            var inv = CultureInfo.InvariantCulture;
            var rig = UnityEngine.Object.FindAnyObjectByType<Rally.Presentation.CameraRig>();
            bool first = true;
            foreach (var spec in embankSpots.Split(';'))
            {
                var part = spec.Split('@');
                if (part.Length != 2) continue;
                var ll = part[1].Split(',');
                var utm = Proj.ToUtm(new LatLon(double.Parse(ll[0], inv), double.Parse(ll[1], inv)));
                string name = part[0];
                float2 at = FloatingOrigin.ToWorldXZ(utm), dir = new float2(0, 1);
                float ditchOff = 9f;   // metres from the centre line to the middle of a shallow ditch on flat land (band edge + toe + half the ditch)
                if (world.Roads.Nearest(utm, 60, RoadLayer.Ground, out var q))
                {
                    at = FloatingOrigin.ToWorldXZ(new Utm33(q.Point.x, q.Point.y)); dir = math.normalizesafe((float2)q.Tangent);
                    ditchOff = RoadConstants.FlatHalf(q.Half) + RoadConstants.CarveApron + 1.5f + 1.9f;
                }
                float2 side = new float2(dir.y, -dir.x);
                void Three(string prefix)
                {
                    shots.Enqueue(($"{prefix}_chase", () => { if (rig != null) rig.enabled = false; Look(at - dir * 14f, 2.4f, at + dir * 25f, 0.2f); }));
                    shots.Enqueue(($"{prefix}_above", () => Look(at - dir * 6f, 35f, at, 0f)));
                    shots.Enqueue(($"{prefix}_side", () => Look(at + side * 16f - dir * 4f, 1.3f, at - side * 6f + dir * 4f, 0f)));
                }
                Three($"21_{name}");
                if (first && embankDitchAB)
                {
                    foreach (var mode in new[] { "Off", "Shallow", "Deep" })
                    {
                        string m = mode;
                        shots.Enqueue(($"skip_22_{name}_ditch_{m}", () =>
                        {
                            if (SetDitch(m)) { world.RecarveWithin(new Bounds25833(-1e9, -1e9, 1e9, 1e9)); Debug.Log($"PreviewShots embank: every tile carved again with ditch {m}"); }
                        }));
                        shots.Enqueue(($"skip_22_{name}_ditch_{m}_wait", () => { }));
                        Three($"22_{name}_ditch_{m}");
                        // Along the ditch from low down (the herbs of the verge stand in it in the game), then the same with the verge plants hidden.
                        shots.Enqueue(($"22_{name}_ditch_{m}_along", () => Look(at + side * ditchOff - dir * 14f, 0.9f, at + side * ditchOff + dir * 25f, -0.4f)));
                        shots.Enqueue(($"22_{name}_ditch_{m}_along_noverge", () => { Verges(false); Look(at + side * ditchOff - dir * 14f, 0.9f, at + side * ditchOff + dir * 25f, -0.4f); }));
                        shots.Enqueue(($"22_{name}_ditch_{m}_side_noverge", () => Look(at + side * 16f - dir * 4f, 1.3f, at - side * 6f + dir * 4f, 0f)));
                        shots.Enqueue(($"skip_22_{name}_ditch_{m}_verges_back", () => Verges(true)));
                    }
                    if (embankDitch != null) shots.Enqueue(("skip_22_restore", () => { SetDitch(embankDitch); world.RecarveWithin(new Bounds25833(-1e9, -1e9, 1e9, 1e9)); }));
                }
                first = false;
            }
        }
    }
}
