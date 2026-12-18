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
    /// The structure join survey (owner 2026-12-18, Hardangerbrua: "tunnel has opening high above bridge", "the bridge seems to be placed
    /// too low"; part of <c>-previewTunnels [R]</c> and so of <c>-previewAll</c>). Rule: where a tunnel, bridge or overpass way meets its
    /// neighbour way, the structure's end (portal sill, deck end, abutment) sits at the shared node's road height, heights along a chain
    /// bridge → connector → tunnel are continuous, and a portal's opening is centred on the road with its sill at road level.
    /// For every tube portal, bridge end and overpass end of the region networks within R m of the car (a way end of a tube that is no
    /// tube joint; a way end of a deck sample that is no deck joint), against each piece ending at the same point:
    /// <list type="bullet">
    /// <item><b>node_step</b>: the structure's height and the neighbour's at the shared node differ by more than <see cref="JStep"/>;</item>
    /// <item><b>grade_kink</b>: the grade over the last 5 m of the structure and the first 5 m of the neighbour differ by more than <see cref="JKink"/>;</item>
    /// <item><b>steep_connector</b>: the neighbour is a way of at most <see cref="RoadNetwork.JoinReach"/> m whose other end is another
    /// structure's end, and it climbs more than <see cref="JKink"/> between them (Hardangerbrua: 13 m way, 18.5 m up to the portal);</item>
    /// <item><b>car_step</b> / <b>car_gap</b>: the car's ground (TileWorld.HeightAt at the road's height) every 0.5 m from 15 m outside to
    /// 15 m inside along the axis: a step over <see cref="JCarStep"/> between neighbours, or more than <see cref="JGap"/> off the graded road;</item>
    /// <item><b>portal_sill</b>: at a tube's drawn portal (where TunnelMesh puts the collar: the first tube sample past RoadNetwork.PortalAt's open
    /// stretch) the car's ground 1 m inside (the tube floor) and 1 m outside (the road) differ by more than <see cref="JCarStep"/>; <b>portal_off_centre</b>: the opening's centre more
    /// than <see cref="JCentre"/> across from the road outside (the neighbour's centre line, or the tube's own open stretch);</item>
    /// <item><b>overlap</b>: another piece (no node at the joint) passes within its flat half of the joint at less than 2 m of height;</item>
    /// <item>per deck (tagged bridge chains joined end to end): <b>deck_sag</b> (a sample more than <see cref="JSag"/> under the straight line
    /// between its ends: a deck is level or arches up), <b>deck_grade</b> (longer than 300 m and its ends more than 5 % apart in grade),
    /// <b>deck_end_vs_nvdb</b> (a deck end within 40 m of an NVDB 69 portal with a surveyed height more than <see cref="JNvdb"/> off it).</item>
    /// </list>
    /// Writes DIR/structjoins.txt (counts as "# count NAME: N", then one line per end) and DIR/decks.txt (the profile of every deck
    /// longer than 300 m every ~25 m: station, deck height, natural ground).
    /// </summary>
    public static partial class PreviewShots
    {
        const double JStep = 0.05, JKink = 0.08, JCarStep = 0.10, JGap = 0.3, JCentre = 0.5, JSag = 1.0, JNvdb = 1.5;

        static void StructJoinAudit(double2 c2, double R)
        {
            var pieces = new List<NetPiece>(); var nvdbPortals = new List<double3>();
            foreach (var rk in RegionKey.Touching(c2.x - R - 100, c2.y - R - 100, c2.x + R + 100, c2.y + R + 100))
            {
                var net = ((RoadGraph)world.Roads).NetworkOf(rk);
                if (net == null) continue;
                if (net.NvdbPortals != null) nvdbPortals.AddRange(net.NvdbPortals);
                foreach (var pc in net.Pieces) if (pc.Max.x >= c2.x - R - 100 && pc.Min.x <= c2.x + R + 100 && pc.Max.y >= c2.y - R - 100 && pc.Min.y <= c2.y + R + 100) pieces.Add(pc);
            }
            float Nat(double2 p) => world.BaseHeightAt(new Utm33(p.x, p.y));
            float CarG(double2 p, double refY)
            {
                world.ReferenceY = (float)refY + 0.5f;
                float y = world.HeightAt(FloatingOrigin.ToWorldXZ(new Utm33(p.x, p.y)));
                world.ReferenceY = float.NaN;
                return y;
            }
            var live = new List<NetPiece>();
            foreach (var pc in pieces) if (pc.Heights != null && pc.Points.Count >= 2) live.Add(pc);
            // Piece ends on a 0.5 m grid.
            long EK(double2 p) => ((long)math.round(p.x * 2) << 32) ^ (uint)(long)math.round(p.y * 2);
            var ends = new Dictionary<long, List<(NetPiece pc, bool start)>>();
            foreach (var pc in live)
                foreach (var (p, st) in new[] { (pc.Points[0], true), (pc.Points[pc.Points.Count - 1], false) })
                {
                    if (!ends.TryGetValue(EK(p), out var l)) ends[EK(p)] = l = new List<(NetPiece, bool)>(3);
                    l.Add((pc, st));
                }
            List<(NetPiece pc, bool start)> EndsAt(double2 p) => ends.TryGetValue(EK(p), out var l) ? l : new List<(NetPiece, bool)>();
            bool IsTubeEnd(NetPiece pc, bool start) => pc.Tunnel == TunnelKind.Tube && (start ? pc.StartsWayEnd && !pc.JointStart : pc.EndsWayEnd && !pc.JointEnd);
            bool IsDeckEnd(NetPiece pc, bool start)
            {
                if (pc.Tunnel == TunnelKind.Tube || !(start ? pc.StartsWayEnd : pc.EndsWayEnd)) return false;
                int i = start ? 0 : pc.Points.Count - 1, j = start ? 1 : pc.Points.Count - 2;
                return pc.Bridge[i] && pc.Bridge[j];
            }
            bool StructEnd(NetPiece pc, bool start) => IsTubeEnd(pc, start) || IsDeckEnd(pc, start);
            // A deck over another road (no shared node): an overpass; else a bridge.
            var overCache = new Dictionary<NetPiece, bool>();
            bool Overpass(NetPiece d)
            {
                if (overCache.TryGetValue(d, out var r)) return r;
                var mine = new HashSet<long>();
                if (d.Nodes != null) foreach (var (k, _) in d.Nodes) mine.Add(k);
                r = false;
                foreach (var q in live)
                {
                    if (r) break;
                    if (q == d || q.Tunnel == TunnelKind.Tube || q.Max.x < d.Min.x || q.Min.x > d.Max.x || q.Max.y < d.Min.y || q.Min.y > d.Max.y) continue;
                    bool shares = false;
                    if (q.Nodes != null) foreach (var (k, _) in q.Nodes) if (mine.Contains(k)) { shares = true; break; }
                    if (shares) continue;
                    for (int i = 0; i + 1 < d.Points.Count && !r; i++)
                        if (d.Bridge[i] && d.Bridge[i + 1])
                            for (int j = 0; j + 1 < q.Points.Count && !r; j++)
                                if (!q.Bridge[j] && Bridges.SegmentDistance(d.Points[i], d.Points[i + 1], q.Points[j], q.Points[j + 1]) < 1e-6) r = true;
                }
                return overCache[d] = r;
            }
            // Height and plan along a piece from an end, outwards (ordered list of (distance, point, height)).
            List<(double s, double2 p, double h)> Walk(NetPiece pc, bool fromStart, double reach)
            {
                var l = new List<(double, double2, double)>(); int n = pc.Points.Count; double s = 0;
                for (int k = 0; k < n; k++)
                {
                    int i = fromStart ? k : n - 1 - k;
                    if (k > 0) s += math.distance(pc.Points[i], pc.Points[fromStart ? i - 1 : i + 1]);
                    l.Add((s, pc.Points[i], pc.Heights[i]));
                    if (s >= reach) break;
                }
                return l;
            }
            double GradeOver(List<(double s, double2 p, double h)> w, double d)
            {
                for (int k = 1; k < w.Count; k++) if (w[k].s >= d - 1e-6 || k == w.Count - 1) return (w[k].h - w[0].h) / math.max(0.5, w[k].s);
                return 0;
            }
            double2 At(List<(double s, double2 p, double h)> w, double d, out double h)
            {
                for (int k = 1; k < w.Count; k++)
                    if (w[k].s >= d) { double f = (d - w[k - 1].s) / math.max(1e-9, w[k].s - w[k - 1].s); h = math.lerp(w[k - 1].h, w[k].h, f); return math.lerp(w[k - 1].p, w[k].p, f); }
                h = w[w.Count - 1].h; return w[w.Count - 1].p;
            }
            double LineDist(NetPiece pc, double2 p)
            {
                double best = double.PositiveInfinity;
                for (int i = 0; i + 1 < pc.Points.Count; i++)
                {
                    var a = pc.Points[i]; var ab = pc.Points[i + 1] - a; double l2 = math.lengthsq(ab);
                    double t = l2 > 1e-12 ? math.saturate(math.dot(p - a, ab) / l2) : 0;
                    best = math.min(best, math.distance(p, a + t * ab));
                }
                return best;
            }
            var counts = new SortedDictionary<string, int>
            {
                ["ends checked"] = 0, ["node_step"] = 0, ["grade_kink"] = 0, ["steep_connector"] = 0, ["car_step"] = 0, ["car_gap"] = 0,
                ["portal_sill"] = 0, ["portal_off_centre"] = 0, ["overlap"] = 0, ["deck_sag"] = 0, ["deck_grade"] = 0, ["deck_end_vs_nvdb"] = 0,
            };
            var sb = new StringBuilder("# kind way name ll dist_car neighbour node_step grade_struct grade_nb kink connector(len dh grade) car_step_max car_off_max portal_sill portal_centre overlap flags\n");
            var seenConn = new HashSet<long>();
            foreach (var pc in live)
                for (int e = 0; e < 2; e++)
                {
                    bool start = e == 0;
                    if (!StructEnd(pc, start)) continue;
                    int n = pc.Points.Count, i0 = start ? 0 : n - 1;
                    double2 P = pc.Points[i0];
                    double dcar = math.distance(P, c2);
                    if (dcar > R) continue;
                    bool tube = pc.Tunnel == TunnelKind.Tube;
                    string kind = tube ? "tube" : Overpass(pc) ? "overpass" : "bridge";
                    var inside = Walk(pc, start, 40);
                    foreach (var (nb, nbStart) in EndsAt(P))
                    {
                        if (nb == pc || StructEnd(nb, nbStart) && (tube ? nb.Tunnel == TunnelKind.Tube : nb.Tunnel != TunnelKind.Tube)) continue;   // a joint of the same structure
                        counts["ends checked"]++;
                        var flags = new List<string>();
                        var outside = Walk(nb, nbStart, 40);
                        double step = math.abs(inside[0].h - outside[0].h);
                        if (step > JStep) { counts["node_step"]++; flags.Add("node_step"); }
                        // Grades outward: the structure's (from 5 m in, out to the joint) and the neighbour's (from the joint out 5 m).
                        double gS = -GradeOver(inside, 5), gN = GradeOver(outside, 5);
                        double kink = math.abs(gN - gS);
                        if (kink > JKink) { counts["grade_kink"]++; flags.Add("grade_kink"); }
                        // A short connector to another structure's end.
                        string conn = "-";
                        if (!StructEnd(nb, nbStart) && nb.WayLength <= RoadNetwork.JoinReach && nb.StartsWayEnd && nb.EndsWayEnd)
                        {
                            double2 far = nbStart ? nb.Points[nb.Points.Count - 1] : nb.Points[0];
                            foreach (var (o, oStart) in EndsAt(far))
                                if (o != nb && o != pc && StructEnd(o, oStart))
                                {
                                    double hFar = oStart ? o.Heights[0] : o.Heights[o.Points.Count - 1];
                                    double dh = hFar - inside[0].h, len = nb.WayLength, g = math.abs(dh) / math.max(1, len);
                                    conn = FormattableString.Invariant($"{len:0.0}m/{dh:+0.0;-0.0}m/{g * 100:0}%");
                                    if (g > JKink && seenConn.Add(nb.Way)) { counts["steep_connector"]++; flags.Add("steep_connector"); }
                                    break;
                                }
                        }
                        // The car's ground along the axis: 15 m outside (neighbour) to 15 m inside (structure), every 0.5 m.
                        double stepMax = 0, offMax = 0, prev = double.NaN;
                        for (double d = -15; d <= 15 + 1e-6; d += 0.5)
                        {
                            var q = d < 0 ? At(outside, -d, out var hq) : At(inside, d, out hq);
                            if (d < 0 && -d > outside[outside.Count - 1].s || d > 0 && d > inside[inside.Count - 1].s) { prev = double.NaN; continue; }
                            double cg = CarG(q, hq);
                            offMax = math.max(offMax, math.abs(cg - hq - RoadConstants.RoadLift) - 0.1);
                            if (!double.IsNaN(prev)) stepMax = math.max(stepMax, math.abs(cg - prev));
                            prev = cg;
                        }
                        if (stepMax > JCarStep) { counts["car_step"]++; flags.Add("car_step"); }
                        if (offMax > JGap) { counts["car_gap"]++; flags.Add("car_gap"); }
                        // The drawn portal: past the open stretch (PortalAt), where TunnelMesh puts the collar.
                        string sill = "-", centre = "-";
                        if (tube)
                        {
                            int open = start ? pc.OpenStart : pc.OpenEnd;
                            int ip = start ? open : n - 1 - open;
                            double2 pp = pc.Points[ip]; double hp = pc.Heights[ip];
                            double2 outDir = math.normalizesafe(pc.Points[ip] - pc.Points[math.clamp(ip + (start ? 1 : -1), 0, n - 1)]);
                            double2 q2 = pp + outDir * 2;
                            // The car's ground 1 m either side of the drawn portal (inside: the tube floor, TileWorld.TunnelAt).
                            int iIn = math.clamp(ip + (start ? 1 : -1), 0, n - 1);
                            double hIn = math.lerp(hp, pc.Heights[iIn], 1 / math.max(1, math.distance(pc.Points[iIn], pp)));
                            double2 pIn = pp - outDir * 1, pOut = pp + outDir * 1;
                            double ds = CarG(pIn, hIn) - CarG(pOut, hp - (hIn - hp));
                            sill = FormattableString.Invariant($"{ds:+0.00;-0.00}");
                            if (math.abs(ds) > JCarStep) { counts["portal_sill"]++; flags.Add("portal_sill"); }
                            // The road outside the opening: the tube's own open stretch, else the neighbour's centre line.
                            double dc = open > 0 ? 0 : LineDist(nb, q2);
                            centre = FormattableString.Invariant($"{dc:0.00}");
                            if (dc > JCentre) { counts["portal_off_centre"]++; flags.Add("portal_off_centre"); }
                        }
                        // Another surface stacked at the joint.
                        int over = 0;
                        foreach (var q in live)
                        {
                            if (q == pc || q == nb || q.Max.x < P.x - 30 || q.Min.x > P.x + 30 || q.Max.y < P.y - 30 || q.Min.y > P.y + 30) continue;
                            if (EndsAt(P).Exists(x => x.pc == q)) continue;
                            bool shares = false;
                            if (q.Nodes != null && pc.Nodes != null)
                                foreach (var (k, smp) in q.Nodes) if (math.distance(q.Points[smp], P) < 0.5) { shares = true; break; }
                            if (shares) continue;
                            for (int j = 0; j + 1 < q.Points.Count; j++)
                            {
                                var a = q.Points[j]; var ab = q.Points[j + 1] - a; double l2 = math.lengthsq(ab);
                                double t = l2 > 1e-12 ? math.saturate(math.dot(P - a, ab) / l2) : 0;
                                if (math.distance(P, a + t * ab) > RoadConstants.FlatHalf(q.Spec.Half)) continue;
                                if (math.abs(math.lerp(q.Heights[j], q.Heights[j + 1], t) - inside[0].h) < 2) { over++; break; }
                            }
                        }
                        if (over > 0) { counts["overlap"]++; flags.Add("overlap"); }
                        string name = pc.Raw?.Tags != null && pc.Raw.Tags.TryGetValue("name", out var nm) ? nm.Replace(' ', '_') : "-";
                        sb.Append(FormattableString.Invariant($"{kind} {pc.Way} {name} {LL(P)} {dcar:0} {nb.Way} {step:0.00} {gS * 100:0.0}% {gN * 100:0.0}% {kink * 100:0.0}% {conn} {stepMax:0.00} {offMax:0.00} {sill} {centre} {over} {(flags.Count > 0 ? string.Join(",", flags) : "ok")}\n"));
                    }
                }
            // Decks: tagged-bridge pieces chained end to end (deck samples at both ends), walked from a free end.
            var dsb = new StringBuilder("# deck profiles (decks over 300 m): way ll station deck_h natural_ground\n");
            var decks = new List<NetPiece>();
            foreach (var pc in live) if (pc.Tunnel == TunnelKind.None && pc.Bridge[0] && pc.Bridge[pc.Points.Count - 1]) decks.Add(pc);
            var used = new HashSet<NetPiece>();
            bool DeckAt(NetPiece q, bool st) => q.Tunnel == TunnelKind.None && q.Bridge[st ? 0 : q.Points.Count - 1] && q.Bridge[st ? math.min(1, q.Points.Count - 1) : math.max(0, q.Points.Count - 2)];
            foreach (var d0 in decks)
            {
                if (used.Contains(d0)) continue;
                // Find a free end of d0's chain: walk back from d0's start.
                NetPiece cur = d0; bool curStart = true; var guard = 0;
                while (guard++ < 64)
                {
                    var p = curStart ? cur.Points[0] : cur.Points[cur.Points.Count - 1];
                    var nx = EndsAt(p).Find(x => x.pc != cur && DeckAt(x.pc, x.start));
                    if (nx.pc == null || nx.pc == d0) break;
                    cur = nx.pc; curStart = !nx.start;
                }
                // Walk forward from (cur, its free end) collecting (point, height).
                var prof = new List<(double2 p, double h)>();
                bool fromStart = curStart; guard = 0;
                while (cur != null && guard++ < 64 && used.Add(cur))
                {
                    var w = Walk(cur, fromStart, double.PositiveInfinity);
                    for (int k = prof.Count == 0 ? 0 : 1; k < w.Count; k++) prof.Add((w[k].p, w[k].h));
                    var endP = prof[prof.Count - 1].p;
                    var nx = EndsAt(endP).Find(x => x.pc != cur && !used.Contains(x.pc) && DeckAt(x.pc, x.start));
                    cur = nx.pc; fromStart = nx.start;
                }
                if (prof.Count < 2) continue;
                if (math.distance(prof[0].p, c2) > R && math.distance(prof[prof.Count - 1].p, c2) > R) continue;
                var st = new double[prof.Count];
                for (int k = 1; k < prof.Count; k++) st[k] = st[k - 1] + math.distance(prof[k].p, prof[k - 1].p);
                double L = st[prof.Count - 1], y0 = prof[0].h, y1 = prof[prof.Count - 1].h, sag = 0; double2 sagAt = prof[0].p;
                for (int k = 0; k < prof.Count; k++) { double c = math.lerp(y0, y1, st[k] / math.max(1e-9, L)) - prof[k].h; if (c > sag) { sag = c; sagAt = prof[k].p; } }
                string dname = d0.Raw?.Tags != null && d0.Raw.Tags.TryGetValue("name", out var dn) ? dn.Replace(' ', '_') : "-";
                var dflags = new List<string>();
                if (sag > JSag) { counts["deck_sag"]++; dflags.Add(FormattableString.Invariant($"deck_sag {sag:0.0} m at {LL(sagAt)}")); }
                if (L > 300 && math.abs(y1 - y0) / L > 0.05) { counts["deck_grade"]++; dflags.Add(FormattableString.Invariant($"deck_grade {(y1 - y0) / L * 100:0.0}%")); }
                if (nvdbPortals != null)
                    foreach (var (pe, he) in new[] { (prof[0].p, y0), (prof[prof.Count - 1].p, y1) })
                    {
                        double best = 40, z = double.NaN;
                        foreach (var q in nvdbPortals) { double dd = math.distance(q.xy, pe); if (dd < best) { best = dd; z = q.z; } }
                        if (!double.IsNaN(z) && math.abs(he - z) > JNvdb) { counts["deck_end_vs_nvdb"]++; dflags.Add(FormattableString.Invariant($"deck_end_vs_nvdb {he:0.0} vs {z:0.0} at {LL(pe)}")); }
                    }
                sb.Append(FormattableString.Invariant($"deck {d0.Way} {dname} {LL(prof[0].p)}..{LL(prof[prof.Count - 1].p)} len {L:0} ends {y0:0.0}/{y1:0.0} min {MinH(prof):0.0} max {MaxH(prof):0.0} sag {sag:0.0} {(dflags.Count > 0 ? string.Join("; ", dflags) : "ok")}\n"));
                if (L > 300)
                {
                    double next = 0;
                    for (int k = 0; k < prof.Count; k++)
                        if (st[k] >= next || k == prof.Count - 1) { dsb.Append(FormattableString.Invariant($"{d0.Way} {LL(prof[k].p)} {st[k]:0} {prof[k].h:0.00} {Nat(prof[k].p):0.00}\n")); next = st[k] + 25; }
                }
            }
            var head = new StringBuilder(FormattableString.Invariant($"# structure joins within {R:0} m of {LL(c2)} (thresholds: step {JStep} m, kink/connector {JKink * 100:0} %, car step {JCarStep} m, gap {JGap} m, centre {JCentre} m, sag {JSag} m, nvdb {JNvdb} m)\n"));
            foreach (var kv in counts) head.Append($"# count {kv.Key}: {kv.Value}\n");
            File.WriteAllText(Path.Combine(outDir, "structjoins.txt"), head.ToString() + sb);
            File.WriteAllText(Path.Combine(outDir, "decks.txt"), dsb.ToString());
            Debug.Log("PreviewShots structjoins:\n" + head);
        }

        static double MinH(List<(double2 p, double h)> l) { double m = double.PositiveInfinity; foreach (var x in l) m = math.min(m, x.h); return m; }
        static double MaxH(List<(double2 p, double h)> l) { double m = double.NegativeInfinity; foreach (var x in l) m = math.max(m, x.h); return m; }
    }
}
