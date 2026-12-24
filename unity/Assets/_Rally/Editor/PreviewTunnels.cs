using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Rally.Core;
using Rally.Geo;
using Rally.Roads;
using Rally.World;
using Unity.Collections;
using Unity.Mathematics;
using UnityEngine;

namespace Rally.Editor
{
    /// <summary>
    /// <c>-previewTunnels [R]</c> (tunnel audit 2026-12-14, editor only, measuring): every tube and gallery piece of the region networks
    /// within R m (default 2500) of the car. Per piece: the tube's top (crown + shell) against the natural ground (BaseHeightAt, what the
    /// tube material hides against) and the drawn terrain (CarvedHeightAt), beyond the mouth zone (12 m); per portal: how far in the rock
    /// over the crown is reached, the ground at 0/5/10/20 m in, the walls' sides, the drawn terrain on the approach, the car's ground
    /// along approach + tube (steps, grade change), a ray into the mouth; per crossing of a tube with another piece (no shared node):
    /// both heights, the clearance, and whether a ray along the other road at its height hits the tube's colliders. Writes DIR/tubes.txt,
    /// DIR/portals.txt, DIR/tcross.txt, and the crossing audit (<see cref="CrossAudit"/>: CROWN, MISSING_SEP, ROAD_ON_ROAD, PIER_ON_ROAD,
    /// BLOCKED_BY_BRIDGE, LOW_HEADROOM, GRADE_STEP, UNSUPPORTED_SEP, DECK_LOW_OVER_RAIL/PATH, ROAD_IN_STREAM, TREE_IN_TUBE, TUBE_GAP, deck_steps)
    /// to DIR/cross.txt and DIR/trench.txt; with no -previewPoses the worst cases near the car become pose shots. Moved from a scratch
    /// tool into the project 2026-12-16 (owner).
    /// </summary>
    public static partial class PreviewShots
    {
        static float tunnelRadius;
        static int dryMost;   // the most DryTubes runs around one point of the survey
        const float MouthZone = 12f;

        static string LL(double2 p) { var ll = Proj.ToLatLon(new Utm33(p.x, p.y)); return FormattableString.Invariant($"{ll.Lat:0.000000},{ll.Lon:0.000000}"); }

        // Per-crossing check (2026-12-15): every crossing of two road pieces without a junction node near it, classified from the data
        // (tags, layers, the DTM's banks) and checked against what the game graded. Writes cross.txt; returns the summary line.
        static string CrossAudit(List<NetPiece> pieces, double2 c2, double R, string outDir)
        {
            float Nat(double2 p) => world.BaseHeightAt(new Utm33(p.x, p.y));
            int Layer(NetPiece pc) => pc.Raw?.Tags != null && pc.Raw.Tags.TryGetValue("layer", out var l) && int.TryParse(l, out var v) ? v : 0;
            const double cell = 40;
            var grid = new Dictionary<(int, int), List<(int pi, int i)>>();
            for (int pi = 0; pi < pieces.Count; pi++)
            {
                var pc = pieces[pi]; if (pc.Heights == null) continue;
                for (int i = 0; i + 1 < pc.Points.Count; i++)
                {
                    var a = pc.Points[i]; var b = pc.Points[i + 1];
                    for (int gx = (int)math.floor(math.min(a.x, b.x) / cell); gx <= (int)math.floor(math.max(a.x, b.x) / cell); gx++)
                        for (int gy = (int)math.floor(math.min(a.y, b.y) / cell); gy <= (int)math.floor(math.max(a.y, b.y) / cell); gy++)
                        { if (!grid.TryGetValue((gx, gy), out var l)) grid[(gx, gy)] = l = new List<(int, int)>(); l.Add((pi, i)); }
                }
            }
            var nodeSets = new Dictionary<long, HashSet<long>>();
            HashSet<long> NodesOf(NetPiece pc) { if (!nodeSets.TryGetValue(pc.Way, out var h)) { h = new HashSet<long>(); if (pc.Raw?.Nodes != null) foreach (var p in pc.Raw.Nodes) h.Add(RoadGraph.NodeKey(p)); nodeSets[pc.Way] = h; } return h; }
            // The DTM's banks: along the piece within 60 m either side of station (sample i + t) the ground stands 4 m over g.
            bool Banks(NetPiece pc, int i, double t, double g, double half)
            {
                var P = pc.Points; double2 at = math.lerp(P[i], P[i + 1], t);
                bool lo = false, hi = false; double d = 0; double2 prev = at;
                for (int k = i; k >= 0 && !lo && d <= 60; k--) { d += math.distance(prev, P[k]); prev = P[k]; if (d >= half && Nat(P[k]) >= g + 4) lo = true; }
                d = 0; prev = at;
                for (int k = i + 1; k < P.Count && !hi && d <= 60; k++) { d += math.distance(prev, P[k]); prev = P[k]; if (d >= half && Nat(P[k]) >= g + 4) hi = true; }
                return lo && hi;
            }
            var done = new HashSet<(long, long, long, long)>();
            var counts = new SortedDictionary<string, int>();
            var sb = new StringBuilder("# kind ll wayA hwA stateA hA wayB hwB stateB hB dh dataSep why\n");
            int total = 0;
            foreach (var kv in grid)
                foreach (var (pa, ia) in kv.Value)
                    foreach (var (pb, ib) in kv.Value)
                    {
                        var A = pieces[pa]; var B = pieces[pb];
                        if (A.Way >= B.Way) continue;
                        double2 a0 = A.Points[ia], da = A.Points[ia + 1] - a0, b0 = B.Points[ib], db = B.Points[ib + 1] - b0;
                        double den = da.x * db.y - da.y * db.x; if (math.abs(den) < 1e-9) continue;
                        double2 w = b0 - a0; double t = (w.x * db.y - w.y * db.x) / den, u = (w.x * da.y - w.y * da.x) / den;
                        if (t < 0 || t > 1 || u < 0 || u > 1) continue;
                        double2 at = a0 + da * t;
                        if (math.distance(at, c2) > R) continue;
                        if (!done.Add((A.Way, B.Way, (long)math.floor(at.x / 8), (long)math.floor(at.y / 8)))) continue;
                        // A junction: the two ways share a node within 25 m of the crossing.
                        var nb = NodesOf(B); bool junction = false;
                        if (A.Raw?.Nodes != null) foreach (var p in A.Raw.Nodes) if (nb.Contains(RoadGraph.NodeKey(p)) && math.distance(new double2(p.E, p.N), at) < 25) { junction = true; break; }
                        if (junction) continue;
                        total++;
                        double hA = math.lerp(A.Heights[ia], A.Heights[ia + 1], t), hB = math.lerp(B.Heights[ib], B.Heights[ib + 1], u);
                        string St(NetPiece pc, int i) => pc.Tunnel == TunnelKind.Tube ? "tube" : pc.Tunnel == TunnelKind.Gallery ? "gallery" : pc.Bridge[i] || pc.Bridge[i + 1] ? "deck" : "ground";
                        string sA = St(A, ia), sB = St(B, ib);
                        string why = "";
                        if (Bridges.IsBridgeTag(A.Raw.Tags) || Bridges.IsBridgeTag(B.Raw.Tags)) why += "bridge_tag+";
                        if (A.Tunnel != TunnelKind.None || B.Tunnel != TunnelKind.None) why += "tunnel_tag+";
                        if (Layer(A) != Layer(B)) why += "layer+";
                        if (Banks(A, ia, t, Nat(at), B.Spec.Half + 2)) why += "dtm_banks_A+";
                        if (Banks(B, ib, u, Nat(at), A.Spec.Half + 2)) why += "dtm_banks_B+";
                        bool sep = why.Length > 0;
                        double dh = math.abs(hA - hB);
                        bool aUp = hA > hB; var up = aUp ? A : B; var dn = aUp ? B : A; string sUp = aUp ? sA : sB, sDn = aUp ? sB : sA; double hUp = math.max(hA, hB), hDn = math.min(hA, hB);
                        string kind;
                        if (sep && dh < RoadConstants.PassOver) kind = "MISSING_SEP";
                        else if (sep && sDn == "tube" && sUp != "tube" && hUp - (hDn + RoadConstants.TunnelCrown(dn.Spec.Half, dn.Spec.Tube)) < 0.3) kind = "CROWN";
                        else if (sep && sUp == "deck" && sDn != "tube" && dh < RoadConstants.OverpassClearance - 0.4) kind = "LOW_HEADROOM";
                        else if (sep) kind = "ok_sep";
                        else if (dh < 0.3) kind = "ok_grade";
                        else if (dh < RoadConstants.PassOver) kind = "GRADE_STEP";
                        else kind = sUp == "deck" || sDn == "tube" ? "ok_sep_inferred" : "UNSUPPORTED_SEP";
                        counts[kind] = counts.TryGetValue(kind, out var c) ? c + 1 : 1;
                        string Hw(NetPiece pc) => pc.Raw.Tags.TryGetValue("highway", out var h) ? h : "-";
                        sb.Append(FormattableString.Invariant($"{kind} {LL(at)} {A.Way} {Hw(A)} {sA} {hA:0.00} {B.Way} {Hw(B)} {sB} {hB:0.00} {dh:0.00} {(sep ? 1 : 0)} {(why.Length > 0 ? why.TrimEnd('+') : "-")}\n"));
                    }
            // Roads on roads (2026-12-15): a sample of one road over another road's flat band (no junction node within 25 m) at 0.3 m to
            // the headroom apart: two surfaces on top of each other (the car drives on one, the other drawn over it). One line per pair.
            var rr = new HashSet<(long, long)>();
            foreach (var A in pieces)
            {
                if (A.Heights == null || A.Tunnel != TunnelKind.None) continue;
                float fa = RoadConstants.FlatHalf(A.Spec.Half);
                for (int i = 0; i < A.Points.Count; i++)
                {
                    var p = A.Points[i];
                    if (math.distance(p, c2) > R) continue;
                    if (!grid.TryGetValue(((int)math.floor(p.x / cell), (int)math.floor(p.y / cell)), out var gl)) continue;
                    foreach (var (pb, ib) in gl)
                    {
                        var B = pieces[pb];
                        if (B.Way == A.Way || B.Tunnel != TunnelKind.None || rr.Contains((math.min(A.Way, B.Way), math.max(A.Way, B.Way)))) continue;
                        var a0 = B.Points[ib]; var ab = B.Points[ib + 1] - a0; double l2 = math.lengthsq(ab); if (l2 < 1e-6) continue;
                        double u = math.saturate(math.dot(p - a0, ab) / l2);
                        if (math.distance(p, a0 + u * ab) > 0.5 * (fa + RoadConstants.FlatHalf(B.Spec.Half))) continue;
                        double dh = math.abs(A.Heights[i] - math.lerp(B.Heights[ib], B.Heights[ib + 1], u));
                        if (dh < 0.3 || dh > RoadConstants.OverpassClearance - 0.4) continue;
                        var nb = NodesOf(B); bool junction = false;
                        if (A.Raw?.Nodes != null) foreach (var q in A.Raw.Nodes) if (nb.Contains(RoadGraph.NodeKey(q)) && math.distance(new double2(q.E, q.N), p) < 25) { junction = true; break; }
                        if (junction) continue;
                        rr.Add((math.min(A.Way, B.Way), math.max(A.Way, B.Way)));
                        counts["ROAD_ON_ROAD"] = counts.TryGetValue("ROAD_ON_ROAD", out var c) ? c + 1 : 1;
                        string Hw(NetPiece pc) => pc.Raw.Tags.TryGetValue("highway", out var h) ? h : "-";
                        string St(NetPiece pc, int k) => pc.Bridge[k] ? "deck" : "ground";
                        sb.Append(FormattableString.Invariant($"ROAD_ON_ROAD {LL(p)} {A.Way} {Hw(A)} {St(A, i)} {A.Heights[i]:0.00} {B.Way} {Hw(B)} {St(B, ib)} {math.lerp(B.Heights[ib], B.Heights[ib + 1], u):0.00} {dh:0.00} - -\n"));
                        break;
                    }
                }
            }
            // Piers (2026-12-15): a pier wall of a deck (as BridgeMesh draws it) within PierClear of a lower road's flat band.
            foreach (var D in pieces)
            {
                if (D.Heights == null || D.Pier == null) continue;
                float W = RoadConstants.DeckHalf(D.Spec.Half) * 0.55f;
                for (int i = 1; i + 1 < D.Points.Count; i++)
                {
                    if (!D.Pier[i] || math.distance(D.Points[i], c2) > R) continue;
                    var t = math.normalizesafe(D.Points[i + 1] - D.Points[i - 1]);
                    var axes = typeof(NetPiece).GetField("PierAxis")?.GetValue(D) as double2[];   // (HEAD has no PierAxis: across the deck)
                    double2 ax = axes != null && math.lengthsq(axes[i]) > 0.5 ? axes[i] : new double2(-t.y, t.x);
                    var n = ax * (W / math.max(0.67, math.abs(ax.x * t.y - ax.y * t.x)));
                    var lo = math.min(D.Points[i] - n, D.Points[i] + n) - 20; var hi = math.max(D.Points[i] - n, D.Points[i] + n) + 20;
                    foreach (var O in pieces)
                    {
                        if (O == D || O.Way == D.Way || O.Heights == null || O.Max.x < lo.x || O.Min.x > hi.x || O.Max.y < lo.y || O.Min.y > hi.y) continue;
                        float fh = RoadConstants.FlatHalf(O.Spec.Half);
                        bool hit = false;
                        for (int k = 0; k + 1 < O.Points.Count && !hit; k++)
                            if (O.Heights[k] < D.Heights[i] - RoadConstants.PassOver && O.Tunnel == TunnelKind.None
                                && Bridges.SegmentDistance(D.Points[i] - n, D.Points[i] + n, O.Points[k], O.Points[k + 1]) < fh + 0.5) hit = true;
                        if (!hit) continue;
                        counts["PIER_ON_ROAD"] = counts.TryGetValue("PIER_ON_ROAD", out var c) ? c + 1 : 1;
                        string Hw(NetPiece pc) => pc.Raw.Tags.TryGetValue("highway", out var h) ? h : "-";
                        sb.Append(FormattableString.Invariant($"PIER_ON_ROAD {LL(D.Points[i])} {D.Way} {Hw(D)} deck {D.Heights[i]:0.00} {O.Way} {Hw(O)} ground - - - -\n"));
                        break;
                    }
                }
            }
            // Blocked roads (2026-12-15): a bridge solid (rail, kerb band, pier, abutment) in the drive space over a road's lanes
            // (0.5-1.6 m over the surface, on the centre line and at half the lane width either side). One per piece and 25 m.
            int bmask = 1 << RallyLayers.Buildings;
            foreach (var A in pieces)
            {
                if (A.Heights == null || A.Tunnel != TunnelKind.None) continue;
                double last = double.NegativeInfinity, run = 0;
                for (int i = 0; i < A.Points.Count; i++)
                {
                    if (i > 0) run += math.distance(A.Points[i], A.Points[i - 1]);
                    if (math.distance(A.Points[i], c2) > R || run - last < 25) continue;
                    var t = math.normalizesafe(A.Points[math.min(i + 1, A.Points.Count - 1)] - A.Points[math.max(i - 1, 0)]);
                    var nn = new double2(-t.y, t.x);
                    bool hit = false;
                    foreach (double off in new[] { -0.5, 0, 0.5 })
                    {
                        var q = A.Points[i] + nn * (off * A.Spec.Half);
                        var xz = FloatingOrigin.ToWorldXZ(new Utm33(q.x, q.y));
                        var c = new Vector3(xz.x, (float)A.Heights[i] + RoadConstants.RoadLift + 1.05f, xz.y);
                        foreach (var col in Physics.OverlapBox(c, new Vector3(0.25f, 0.55f, 0.25f), Quaternion.identity, bmask))
                            if (col.gameObject.name.StartsWith("Bridges")) { hit = true; break; }
                        if (hit) break;
                    }
                    if (!hit) continue;
                    last = run;
                    counts["BLOCKED_BY_BRIDGE"] = counts.TryGetValue("BLOCKED_BY_BRIDGE", out var cc) ? cc + 1 : 1;
                    string Hw(NetPiece pc) => pc.Raw.Tags.TryGetValue("highway", out var h) ? h : "-";
                    sb.Append(FormattableString.Invariant($"BLOCKED_BY_BRIDGE {LL(A.Points[i])} {A.Way} {Hw(A)} {(A.Bridge[i] ? "deck" : "ground")} {A.Heights[i]:0.00} - - - - - - -\n"));
                }
            }
            // Roads crossing railways, paths and streams (2026-12-15): lines from the road graph's inputs and the tiles' features
            // (reflection: both are private). Classified per crossing; failures: a road deck too low over a rail/path on the ground, a road
            // on the ground dug > 1.5 m into a stream's valley at the crossing (a culvert drawn as a trench).
            var lines = new List<(string kind, RoadWay w)>(); var seenL = new HashSet<long>();
            var inputs = typeof(RoadGraph).GetField("inputs", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)?.GetValue(world.Roads) as System.Collections.IDictionary;
            if (inputs != null)
                foreach (var v in inputs.Values)
                {
                    var data = v.GetType().GetField("Item1").GetValue(v) as RoadGraphData;
                    if (data == null) continue;
                    foreach (var w in data.Rails) if (w?.Nodes != null && seenL.Add(w.Id)) lines.Add((w.Tags != null && w.Tags.TryGetValue("railway", out var rk) && rk == "tram" ? "tram" : "rail", w));
                    foreach (var w in data.Paths) if (w?.Nodes != null && seenL.Add(w.Id)) lines.Add(("path", w));
                }
            var streams = new List<(bool culvert, List<Utm33> pts)>(); var seenS = new HashSet<(long, long)>();
            foreach (var tile in world.Tiles.Values)
            {
                var f = tile.UserData?.GetType().GetField("Features")?.GetValue(tile.UserData) as Features;
                if (f == null) continue;
                foreach (var ww in f.Waterways)
                    if (ww.Points.Count > 1 && seenS.Add(((long)ww.Points[0].E, (long)ww.Points[0].N))) streams.Add((ww.Culvert, ww.Points));
            }
            var oc = new SortedDictionary<string, int>();
            void Seg(string kind, bool lineBridge, bool lineTunnel, HashSet<long> lineNodes, double2 b0, double2 b1)
            {
                var lo = math.min(b0, b1); var hi = math.max(b0, b1);
                foreach (var A in pieces)
                {
                    if (A.Heights == null || A.Max.x < lo.x || A.Min.x > hi.x || A.Max.y < lo.y || A.Min.y > hi.y) continue;
                    for (int i = 0; i + 1 < A.Points.Count; i++)
                    {
                        double2 a0 = A.Points[i], da = A.Points[i + 1] - a0, db = b1 - b0;
                        double den = da.x * db.y - da.y * db.x; if (math.abs(den) < 1e-9) continue;
                        double2 w = b0 - a0; double t = (w.x * db.y - w.y * db.x) / den, u = (w.x * da.y - w.y * da.x) / den;
                        if (t < 0 || t > 1 || u < 0 || u > 1) continue;
                        double2 at = a0 + da * t;
                        if (math.distance(at, c2) > R) continue;
                        bool node = false;
                        if (lineNodes != null && A.Raw?.Nodes != null) foreach (var q in A.Raw.Nodes) if (lineNodes.Contains(RoadGraph.NodeKey(q)) && math.distance(new double2(q.E, q.N), at) < 3) { node = true; break; }
                        double h = math.lerp(A.Heights[i], A.Heights[i + 1], t), g = Nat(at);
                        string st = A.Tunnel == TunnelKind.Tube ? "tube" : A.Bridge[i] || A.Bridge[i + 1] ? "deck" : "ground";
                        string cls = $"{kind}:{(lineBridge ? "over" : lineTunnel ? "under" : node ? "level" : "cross")}:{st}";
                        oc[cls] = oc.TryGetValue(cls, out var c0) ? c0 + 1 : 1;
                        string fail = null;
                        if (st == "deck" && !lineBridge && !lineTunnel && (kind == "rail" || kind == "path") && h - g < (kind == "rail" ? 5.5 : 2.5)) fail = kind == "rail" ? "DECK_LOW_OVER_RAIL" : "DECK_LOW_OVER_PATH";
                        if (kind == "stream" && st == "ground" && h < g - 1.5)
                        {
                            // the stream's own bed is low: compare with the ground 12 m either side along the road
                            var tt = math.normalizesafe(da);
                            if (h < math.min(Nat(at - tt * 12), Nat(at + tt * 12)) - 1.5) fail = "ROAD_IN_STREAM";
                        }
                        if (fail == null) continue;
                        counts[fail] = counts.TryGetValue(fail, out var c1) ? c1 + 1 : 1;
                        sb.Append(FormattableString.Invariant($"{fail} {LL(at)} {A.Way} - {st} {h:0.00} {kind} - - {g:0.00} {h - g:0.00} - -\n"));
                    }
                }
            }
            foreach (var (kind, w) in lines)
            {
                var ln = new HashSet<long>(); foreach (var q in w.Nodes) ln.Add(RoadGraph.NodeKey(q));
                bool br = Bridges.IsBridgeTag(w.Tags), tu = w.Tags != null && w.Tags.TryGetValue("tunnel", out var tv) && tv != "no";
                for (int i = 0; i + 1 < w.Nodes.Count; i++) Seg(kind, br, tu, ln, new double2(w.Nodes[i].E, w.Nodes[i].N), new double2(w.Nodes[i + 1].E, w.Nodes[i + 1].N));
            }
            foreach (var (culvert, pts) in streams)
                for (int i = 0; i + 1 < pts.Count; i++) Seg("stream", false, culvert, null, new double2(pts[i].E, pts[i].N), new double2(pts[i + 1].E, pts[i + 1].N));
            var ocl = new StringBuilder("other_crossings:"); foreach (var kv in oc) ocl.Append($" {kv.Key} {kv.Value}");
            File.WriteAllText(Path.Combine(outDir, "cross_other.txt"), ocl.ToString() + "\n");
            // Tubes (2026-12-16): TREE_IN_TUBE, a tree's trunk or crown inside a tube's volume (out to its outer wall); TUBE_GAP, a ray
            // from inside a tube (>= 12 m from its portals) up, up-sideways or sideways that meets no tube mesh within 20 m (a hole).
            var treesQ = new NativeList<TreeHit>(65536, Allocator.Temp);
            world.Trees.Query(FloatingOrigin.ToWorldXZ(new Utm33(c2.x, c2.y)), (float)R, treesQ);
            var treeList = new List<TreeHit>(); foreach (var th in treesQ) treeList.Add(th); treesQ.Dispose();
            var probes = new List<GameObject>();
            const int ProbeLayer = 31;
            foreach (var mf in UnityEngine.Object.FindObjectsByType<MeshFilter>(FindObjectsSortMode.None))
            {
                if (!mf.gameObject.name.StartsWith("Tunnels") || !mf.gameObject.activeInHierarchy || mf.sharedMesh == null) continue;
                var go = new GameObject("TubeProbe") { layer = ProbeLayer };
                go.transform.SetParent(mf.transform, false);
                go.AddComponent<MeshCollider>().sharedMesh = mf.sharedMesh;
                probes.Add(go);
            }
            // TUBE_GAP (clip): tube vertices drawn hidden above the natural ground (Rally/Tunnel _GroundClip, camera outside): a vertex
            // over its ground cuts a hole in the shell. One per 10 m cell.
            var clipCells = new HashSet<(int, int)>();
            foreach (var mf in UnityEngine.Object.FindObjectsByType<MeshFilter>(FindObjectsSortMode.None))
            {
                if (!mf.gameObject.name.StartsWith("Tunnels") || !mf.gameObject.activeInHierarchy || mf.sharedMesh == null || !mf.sharedMesh.isReadable) continue;
                var vs = mf.sharedMesh.vertices; var uvs = new List<Vector2>(); mf.sharedMesh.GetUVs(0, uvs);
                for (int i = 0; i < vs.Length && i < uvs.Count; i++)
                {
                    if (uvs[i].x >= 1e5f || vs[i].y <= uvs[i].x + 0.05f) continue;
                    var wp = mf.transform.TransformPoint(vs[i]);
                    var u = FloatingOrigin.ToUtm(new float2(wp.x, wp.z));
                    if (math.distance(new double2(u.E, u.N), c2) > R) continue;
                    if (!clipCells.Add(((int)math.floor(u.E / 10), (int)math.floor(u.N / 10)))) continue;
                    counts["TUBE_GAP"] = counts.TryGetValue("TUBE_GAP", out var cg0) ? cg0 + 1 : 1;
                    sb.Append(FormattableString.Invariant($"TUBE_GAP {LL(new double2(u.E, u.N))} - - clip {vs[i].y:0.00} - - - {uvs[i].x:0.00} - - -\n"));
                }
            }
            Physics.SyncTransforms();
            bool back = Physics.queriesHitBackfaces; Physics.queriesHitBackfaces = true;
            foreach (var T in pieces)
            {
                if (T.Heights == null || T.Tunnel != TunnelKind.Tube) continue;
                float outer = RoadConstants.TunnelHalf(T.Spec.Half, T.Spec.Tube) + RoadConstants.TunnelWallThick, crown = RoadConstants.TunnelCrown(T.Spec.Half, T.Spec.Tube) + RoadConstants.TunnelWallThick;
                var tl = T.Min - outer - 12; var th2 = T.Max + outer + 12;
                foreach (var tr in treeList)
                {
                    if (tr.Position.x < tl.x || tr.Position.x > th2.x || tr.Position.y < tl.y || tr.Position.y > th2.y) continue;
                    for (int i = 0; i + 1 < T.Points.Count; i++)
                    {
                        var a0 = T.Points[i]; var ab = T.Points[i + 1] - a0; double l2 = math.lengthsq(ab); if (l2 < 1e-6) continue;
                        double u = math.saturate(math.dot(tr.Position - a0, ab) / l2);
                        double d = math.distance(tr.Position, a0 + u * ab);
                        double floor = math.lerp(T.Heights[i], T.Heights[i + 1], u), top = floor + crown;
                        bool trunk = d < outer + tr.Radius && tr.GroundY < top && tr.GroundY + tr.Height > floor;
                        double cr = tr.Height * 0.22;
                        bool crownIn = d < outer + cr && tr.GroundY + tr.Height * 0.4 < top && tr.GroundY + tr.Height > floor;
                        if (!trunk && !crownIn) continue;
                        if ((u <= 0 && i == 0 && T.StartsWayEnd) || (u >= 1 && i + 2 == T.Points.Count && T.EndsWayEnd)) continue;   // beyond the portal
                        counts["TREE_IN_TUBE"] = counts.TryGetValue("TREE_IN_TUBE", out var ct) ? ct + 1 : 1;
                        sb.Append(FormattableString.Invariant($"TREE_IN_TUBE {LL(tr.Position)} {T.Way} - tube {floor:0.00} tree - - {tr.GroundY:0.00} {d:0.0} {(trunk ? "trunk" : "crown")} -\n"));
                        break;
                    }
                }
                if (probes.Count == 0) continue;
                for (int i = 0; i < T.Points.Count; i++)
                {
                    if (T.Depth == null || T.Depth[i] < 12 || math.distance(T.Points[i], c2) > R) continue;
                    var t = math.normalizesafe(T.Points[math.min(i + 1, T.Points.Count - 1)] - T.Points[math.max(i - 1, 0)]);
                    var side = new Vector3((float)-t.y, 0, (float)t.x);
                    var xz = FloatingOrigin.ToWorldXZ(new Utm33(T.Points[i].x, T.Points[i].y));
                    var o = new Vector3(xz.x, (float)T.Heights[i] + 2.5f, xz.y);
                    // Only where this tile's tube is drawn (an inactive, not yet carved tile has no mesh: not a gap).
                    bool drawn = false;
                    foreach (var pg in probes) if (pg.transform.parent.GetComponent<MeshRenderer>().bounds.Contains(o)) { drawn = true; break; }
                    if (!drawn) continue;
                    foreach (var dir in new[] { Vector3.up, (Vector3.up + side).normalized, (Vector3.up - side).normalized, side, -side })
                        if (!Physics.Raycast(o, dir, 20f, 1 << ProbeLayer))
                        {
                            // PhysX misses long thin faces of the cooked mesh now and then: the triangles themselves decide (2026-12-23).
                            if (TubeFaces(probes).Hit(o, dir, 20f)) { counts["tube_gap_physics_only"] = counts.TryGetValue("tube_gap_physics_only", out var po) ? po + 1 : 1; continue; }
                            // Sideways into another tube (a branch or a split: one room): an opening, not a gap.
                            if (dir.y < 0.1f)
                            {
                                bool other = false;
                                for (float step = 6f; step <= 20f && !other; step += 4f)
                                {
                                    var q = FloatingOrigin.ToUtm(new float2(o.x + dir.x * step, o.z + dir.z * step));
                                    other = world.Roads.Nearest(q, 5, RoadLayer.Tunnel, out var oh) && oh.Id != T.Way;
                                }
                                if (other) continue;
                            }
                            counts["TUBE_GAP"] = counts.TryGetValue("TUBE_GAP", out var cg) ? cg + 1 : 1;
                            sb.Append(FormattableString.Invariant($"TUBE_GAP {LL(T.Points[i])} {T.Way} - tube {T.Heights[i]:0.00} - - - - {T.Depth[i]:0} {dir.x:0.0},{dir.y:0.0},{dir.z:0.0} -\n"));
                            break;
                        }
                }
            }
            Physics.queriesHitBackfaces = back;
            WallsOnRoad(c2, R, sb, counts);
            // Portals (2026-12-16): a drawn portal more than 10 m from where the ground first covers the crown by a tube height
            // (PORTAL_OFF_COVER, within 60 m of the portal), and metres of drawn tube whose crown stands out of the ground (tube_open_m).
            double openM = 0;
            var fOS = typeof(NetPiece).GetField("OpenStart"); var fOE = typeof(NetPiece).GetField("OpenEnd");
            foreach (var T in pieces)
            {
                if (T.Heights == null || T.Tunnel != TunnelKind.Tube || T.Depth == null) continue;
                int n = T.Points.Count, os = fOS != null ? (int)fOS.GetValue(T) : 0, oe = fOE != null ? (int)fOE.GetValue(T) : 0;
                double crown = RoadConstants.TunnelCrown(T.Spec.Half, T.Spec.Tube);
                double Cover(int i) => Nat(T.Points[i]) - (T.Heights[i] + crown);
                for (int i = os; i + 1 <= n - 1 - oe; i++)
                    if (math.distance(T.Points[i], c2) <= R && Cover(i) < 0 && Cover(i + 1) < 0) openM += math.distance(T.Points[i], T.Points[i + 1]);
                for (int e = 0; e < 2; e++)
                {
                    int p = e == 0 ? os : n - 1 - oe, dir = e == 0 ? 1 : -1;
                    bool portal = e == 0 ? (T.StartsWayEnd && !T.JointStart) : (T.EndsWayEnd && !T.JointEnd);
                    if (!portal || math.distance(T.Points[p], c2) > R) continue;
                    // the cover point: the first sample from the OSM end with a tube height of ground over the crown
                    int end = e == 0 ? 0 : n - 1, k = -1; double run = 0;
                    for (int i = end; i >= 0 && i < n && run <= 60; i += dir) { if (i != end) run += math.distance(T.Points[i], T.Points[i - dir]); if (Cover(i) >= crown) { k = i; break; } }
                    if (k < 0) continue;
                    double off = 0; for (int i = math.min(k, p); i < math.max(k, p); i++) off += math.distance(T.Points[i], T.Points[i + 1]);
                    if (off <= 10) continue;
                    counts["PORTAL_OFF_COVER"] = counts.TryGetValue("PORTAL_OFF_COVER", out var cp) ? cp + 1 : 1;
                    sb.Append(FormattableString.Invariant($"PORTAL_OFF_COVER {LL(T.Points[p])} {T.Way} - tube {T.Heights[p]:0.00} - - - {Cover(p):0.0} {off:0} - -\n"));
                }
            }
            counts["tube_open_m"] = (int)openM;
            foreach (var go in probes) UnityEngine.Object.DestroyImmediate(go);
            File.WriteAllText(Path.Combine(outDir, "cross.txt"), sb.ToString());
            var line = new StringBuilder(FormattableString.Invariant($"road_crossings {total} (no junction node within 25 m, within {R:0} m):"));
            foreach (var kv in counts) line.Append($" {kv.Key} {kv.Value}");
            return line.Append('\n').ToString();
        }

        /// <summary>The drawn tunnel meshes' triangles in 8 m squares, for exact rays (TUBE_GAP).</summary>
        sealed class FaceGrid
        {
            const float Cell = 8f, Tol = 1e-4f;   // a ray up the middle runs along the roof's ridge, the edge of two triangles
            readonly Dictionary<(int, int), List<Vector3>> cells = new Dictionary<(int, int), List<Vector3>>();
            public FaceGrid(List<GameObject> probes)
            {
                foreach (var go in probes)
                {
                    var mesh = go.GetComponent<MeshCollider>().sharedMesh; var v = mesh.vertices; var m = go.transform.localToWorldMatrix;
                    for (int i = 0; i < v.Length; i++) v[i] = m.MultiplyPoint3x4(v[i]);
                    var t = mesh.triangles;
                    for (int i = 0; i < t.Length; i += 3)
                    {
                        var c = (v[t[i]] + v[t[i + 1]] + v[t[i + 2]]) / 3; var key = ((int)math.floor(c.x / Cell), (int)math.floor(c.z / Cell));
                        if (!cells.TryGetValue(key, out var l)) cells[key] = l = new List<Vector3>();
                        l.Add(v[t[i]]); l.Add(v[t[i + 1]]); l.Add(v[t[i + 2]]);
                    }
                }
            }
            public bool Hit(Vector3 o, Vector3 dir, float reach) => !float.IsNaN(Near(o, dir, reach));
            /// <summary>The nearest face along the ray (m), NaN for none within <paramref name="reach"/>.</summary>
            public float Near(Vector3 o, Vector3 dir, float reach)
            {
                float best = float.NaN;
                int cx = (int)math.floor(o.x / Cell), cz = (int)math.floor(o.z / Cell), r = (int)math.ceil(reach / Cell);
                for (int x = cx - r; x <= cx + r; x++)
                    for (int z = cz - r; z <= cz + r; z++)
                    {
                        if (!cells.TryGetValue((x, z), out var l)) continue;
                        for (int i = 0; i < l.Count; i += 3)
                        {
                            Vector3 e1 = l[i + 1] - l[i], e2 = l[i + 2] - l[i], h = Vector3.Cross(dir, e2); float det = Vector3.Dot(e1, h);
                            if (math.abs(det) < 1e-9f) continue;
                            var s = o - l[i]; float u = Vector3.Dot(s, h) / det; if (u < -Tol || u > 1 + Tol) continue;
                            var q = Vector3.Cross(s, e1); float w = Vector3.Dot(dir, q) / det; if (w < -Tol || u + w > 1 + Tol) continue;
                            float t = Vector3.Dot(e2, q) / det; if (t > 0.01f && t < reach) best = reach = t;
                        }
                    }
                return best;
            }
        }
        static FaceGrid tubeFaces; static List<GameObject> tubeFacesOf;
        static FaceGrid TubeFaces(List<GameObject> probes) { if (tubeFacesOf != probes) { tubeFaces = new FaceGrid(probes); tubeFacesOf = probes; } return tubeFaces; }

        /// <summary>
        /// WALL_ON_ROAD (2026-12-23): a car (1.9 × 1.3 × 4 m) at either edge and in the middle of the carriageway, every 2.5 m of every tube within
        /// <paramref name="R"/> m and 10 m out of its portals, touches a tunnel's collider (wall, collar, portal frame).
        /// </summary>
        static void WallsOnRoad(double2 c2, double R, StringBuilder sb, SortedDictionary<string, int> counts)
        {
            Physics.SyncTransforms();
            var tubes = new List<TunnelPiece>();
            world.Roads.TunnelSegmentsNear(new Utm33(c2.x, c2.y), R, tubes);
            int asked = 0; counts["WALL_ON_ROAD"] = 0;
            void Ask(double2 p, double2 t, float y, float half, long way)
            {
                var xz = FloatingOrigin.ToWorldXZ(new Utm33(p.x, p.y));
                for (int side = -1; side <= 1; side++)
                {
                    float lat = side * math.max(0f, half - 0.95f);
                    var c = new Vector3(xz.x - (float)t.y * lat, y + 1f, xz.y + (float)t.x * lat);
                    asked++;
                    foreach (var h in Physics.OverlapBox(c, new Vector3(0.95f, 0.65f, 2f), Quaternion.LookRotation(new Vector3((float)t.x, 0, (float)t.y)), 1 << RallyLayers.Buildings))
                    {
                        if (!h.gameObject.name.StartsWith("Tunnels")) continue;
                        counts["WALL_ON_ROAD"]++;
                        var from = new Vector3(xz.x, y + 1f, xz.y); var right = new Vector3((float)-t.y, 0, (float)t.x);
                        float Ray(Vector3 d) => Physics.Raycast(from, d, out var rh, 12f, 1 << RallyLayers.Buildings) ? rh.distance : -1;
                        sb.Append(FormattableString.Invariant($"WALL_ON_ROAD {LL(p)} {way} - - {y:0.00} - - - {half:0.00} {side} {Ray(right):0.0},{Ray(-right):0.0} {h.gameObject.name.Replace(' ', '_')}\n"));
                        return;
                    }
                }
            }
            foreach (var q in tubes)
            {
                double len = math.distance(q.A, q.B); if (len < 0.1) continue;
                var t = (q.B - q.A) / len;
                world.Roads.Nearest(new Utm33((q.A.x + q.B.x) / 2, (q.A.y + q.B.y) / 2), 5, RoadLayer.Tunnel, out var own);
                for (double s = 0; s < len; s += 2.5) Ask(q.A + t * s, t, math.lerp(q.Ya, q.Yb, (float)(s / len)), q.Half, own.Id);
                for (int e = 0; e < 2; e++)
                {
                    if (!(e == 0 ? q.PortalA : q.PortalB)) continue;
                    var p = e == 0 ? q.A : q.B; var o = e == 0 ? -t : t; float y = e == 0 ? q.Ya : q.Yb;
                    for (double d = 1; d <= 10; d += 1.5)
                        if (world.Roads.Nearest(new Utm33(p.x + o.x * d, p.y + o.y * d), 3, RoadLayer.Ground, out var g) && math.abs(g.RoadY - y) < 1.5f) Ask(g.Point, g.Tangent, g.RoadY, g.Half, g.Id);
                }
            }
            counts["wall_probes"] = asked;
        }

        static void TunnelAudit()
        {
            var car = FloatingOrigin.ToUtm(((float3)UnityEngine.Object.FindAnyObjectByType<Rally.Vehicle.CarController>().transform.position).xz);
            double R = tunnelRadius;
            var c2 = new double2(car.E, car.N);
            var pieces = new List<NetPiece>();
            foreach (var rk in RegionKey.Touching(car.E - R, car.N - R, car.E + R, car.N + R))
            {
                var net = ((RoadGraph)world.Roads).NetworkOf(rk);
                if (net == null) { Debug.Log($"PreviewShots tunnels: no network for {rk}"); continue; }
                foreach (var pc in net.Pieces) if (pc.Max.x >= car.E - R && pc.Min.x <= car.E + R && pc.Max.y >= car.N - R && pc.Min.y <= car.N + R) pieces.Add(pc);
            }
            Physics.SyncTransforms();
            int mask = 1 << RallyLayers.Buildings;
            string Tag(NetPiece pc, string k) => pc.Raw?.Tags != null && pc.Raw.Tags.TryGetValue(k, out var v) ? v : "-";
            float Nat(double2 p) => world.BaseHeightAt(new Utm33(p.x, p.y));
            float Carved(double2 p) => world.CarvedHeightAt(new Utm33(p.x, p.y));
            float CarG(double2 p, double refY)
            {
                world.ReferenceY = (float)refY + 0.5f;
                float y = world.HeightAt(FloatingOrigin.ToWorldXZ(new Utm33(p.x, p.y)));
                world.ReferenceY = float.NaN;
                return y;
            }
            bool TubeHit(Vector3 a, Vector3 b, out float at)
            {
                at = float.NaN;
                var d = b - a; float len = d.magnitude;
                if (len < 1e-3f) return false;
                foreach (var h in Physics.RaycastAll(a, d / len, len, mask))
                    if (h.collider != null && h.collider.gameObject.name.StartsWith("Tunnels") && (float.IsNaN(at) || h.distance < at)) at = h.distance;
                return !float.IsNaN(at);
            }
            {   // canyon probe 2026-12-15: carved vs natural ground on a grid around the car, with the nearest road there
                var g = new StringBuilder("# e n nat carved car way layer dist roadY tunnel bridge\n");
                for (double dy = -200; dy <= 200; dy += 2)
                    for (double dx = -200; dx <= 200; dx += 2)
                    {
                        var q = new double2(car.E + dx, car.N + dy); var u = new Utm33(q.x, q.y);
                        float nat = Nat(q), cv = Carved(q), cg = world.HeightAt(FloatingOrigin.ToWorldXZ(u));
                        bool hit = world.Roads.Nearest(u, 40, out var rh);
                        g.Append(FormattableString.Invariant($"{q.x:0.0} {q.y:0.0} {nat:0.00} {cv:0.00} {cg:0.00} {(hit ? rh.Id : 0)} - {(hit ? rh.Distance : -1):0.0} {(hit ? rh.RoadY : 0):0.00} {(hit && rh.Tunnel ? 1 : 0)} {(hit && rh.Bridge ? 1 : 0)}\n"));
                    }
                File.WriteAllText(Path.Combine(outDir, "grid.txt"), g.ToString());
                var segs = new List<CarveSegment>(); var o = new Utm33(car.E - 200, car.N - 200);
                world.Roads.CollectCarveSegments(new Bounds25833(car.E - 200, car.N - 200, car.E + 200, car.N + 200), o, segs);
                var sg = new StringBuilder("# ax ay bx by ha hb half shoulder flags reach (local to car-200)\n");
                foreach (var sgm in segs) sg.Append(FormattableString.Invariant($"{sgm.A.x:0.0} {sgm.A.y:0.0} {sgm.B.x:0.0} {sgm.B.y:0.0} {sgm.Ha:0.00} {sgm.Hb:0.00} {sgm.HalfWidth:0.00} {sgm.Shoulder:0.00} {sgm.Flags} {sgm.Reach:0.0}\n"));
                File.WriteAllText(Path.Combine(outDir, "segs.txt"), sg.ToString());

            }
            bool AnyTunnelCollider = false;
            foreach (var mc in UnityEngine.Object.FindObjectsByType<MeshCollider>(FindObjectsSortMode.None)) if (mc.gameObject.name.StartsWith("Tunnels")) { AnyTunnelCollider = true; break; }

            var tubes = new List<NetPiece>();
            foreach (var pc in pieces) if (pc.Tunnel != TunnelKind.None && pc.Heights != null) tubes.Add(pc);
            // What the game would send with the camera in the tube, 2 m over its floor (DryTubes.Update), renewed every 100 m.
            var dry = new DryTubes(); var dryAt = new double3(double.MaxValue);
            bool Cleared(Utm33 p, float y)
            {
                if (math.distance(dryAt.xy, new double2(p.E, p.N)) > 100) { dryAt = new double3(p.E, p.N, y); dry.Update(world.Roads, FloatingOrigin.ToWorld(p, y + 2), world.BaseHeightAt); dryMost = math.max(dryMost, dry.Runs.Count); }
                for (int i = 0; i < math.min(DryTubes.Max, dry.Runs.Count); i++) if (DryTubes.Inside(dry.Runs[i], new double2(p.E, p.N), y)) return true;
                return false;
            }
            var wsb = new StringBuilder("# way name sea_m fresh_m lowest first\n");
            string wet = WetTubes(tubes, Cleared, wsb);
            wet += FormattableString.Invariant($", most runs at once {dryMost} of {DryTubes.Max}");
            wsb.Append(wet).Append('\n'); File.WriteAllText(Path.Combine(outDir, "wettubes.txt"), wsb.ToString());
            Debug.Log("PreviewShots " + wet);
            var tsb = new StringBuilder(FormattableString.Invariant($"# tunnel pieces within {R:0} m of {LL(c2)} ({tubes.Count} of {pieces.Count} pieces; colliders built: {AnyTunnelCollider})\n# way kind name highway layer len len_in open_nat thin_nat open_carved float_ribbon walls_open_mouth worst_cover worst_ll near_car\n"));
            var psb = new StringBuilder("# portal: way name ll dist_car floor top nat0 nat5 nat10 nat20 rock_at side_open_m approach_carved(-6m) car_step_max car_dgrade_max(5m) car_vs_drawn_max mouth_ray outside_way\n");
            var csb = new StringBuilder("# crossing: dist_car tube other other_highway other_state other_layer tube_layer ll depth floor top other_h clearance kind ray_hit\n");
            var poses = new List<(double score, string spec)>();
            var nameCount = new Dictionary<string, int>();
            string Pose(string nm) { nm = nm.Replace(' ', '_').Replace('|', '_').Replace(';', '_'); nameCount[nm] = nameCount.TryGetValue(nm, out var k) ? k + 1 : 0; return k > 0 ? nm + "_" + k : nm; }

            foreach (var pc in tubes)
            {
                bool tube = pc.Tunnel == TunnelKind.Tube;
                float half = pc.Spec.Half, top = RoadConstants.TunnelCrown(half, pc.Spec.Tube) + RoadConstants.TunnelWallThick;
                float side = RoadConstants.TunnelHalf(half, pc.Spec.Tube) + RoadConstants.TunnelWallThick;
                int n = pc.Points.Count;
                double L = 0, Lin = 0, open = 0, thin = 0, openC = 0, floatR = 0, wallsOpen = 0, worst = double.PositiveInfinity; double2 worstP = pc.Points[0];
                for (int i = 0; i + 1 < n; i++)
                {
                    double seg = math.distance(pc.Points[i], pc.Points[i + 1]);
                    L += seg;
                    double2 p = (pc.Points[i] + pc.Points[i + 1]) * 0.5; double fl = (pc.Heights[i] + pc.Heights[i + 1]) * 0.5;
                    float dep = pc.Depth != null ? (pc.Depth[i] + pc.Depth[i + 1]) * 0.5f : 999f;
                    float nat = Nat(p), cv = Carved(p);
                    double2 t = math.normalizesafe(pc.Points[i + 1] - pc.Points[i]); double2 nrm = new double2(-t.y, t.x);
                    if (dep < MouthZone)
                    {
                        // The mouth is drawn always: its walls in the open where the natural ground beside it is under the wall top.
                        float sl = Nat(p + nrm * side), sr = Nat(p - nrm * side);
                        if (math.min(sl, sr) < fl + RoadConstants.TunnelWall - 1) wallsOpen += seg;
                        continue;
                    }
                    Lin += seg;
                    double cov = nat - (fl + top);
                    if (cov < 0) open += seg;
                    if (cov < 1) thin += seg;
                    if (cv - (fl + top) < 0) openC += seg;
                    if (fl > nat + 0.5) floatR += seg;
                    if (cov < worst) { worst = cov; worstP = p; }
                }
                double dcar = math.distance(worstP, c2);
                tsb.Append(FormattableString.Invariant($"{pc.Way} {pc.Tunnel} \"{Tag(pc, "name")}\" {Tag(pc, "highway")} L{Tag(pc, "layer")} {L:0} {Lin:0} {open:0} {thin:0} {openC:0} {floatR:0} {wallsOpen:0} {(double.IsInfinity(worst) ? 0 : worst):0.0} {LL(worstP)} {dcar:0}\n"));
                if (open > 10 && dcar < 900) poses.Add((open, $"{Pose("open_" + pc.Way)}|{LL(worstP + new double2(25, 25))},12|{LL(worstP)},2"));

                // Portals: a tube piece's way end that is no joint (galleries: every end).
                for (int e = 0; e < 2; e++)
                {
                    bool atStart = e == 0;
                    bool end = atStart ? pc.StartsWayEnd && !pc.JointStart : pc.EndsWayEnd && !pc.JointEnd;
                    if (!end) continue;
                    int i0 = atStart ? 0 : n - 1, dir = atStart ? 1 : -1;
                    double2 P = pc.Points[i0];
                    double2 inDir = math.normalizesafe(pc.Points[i0 + dir] - P), nrm = new double2(-inDir.y, inDir.x);
                    double fl0 = pc.Heights[i0];
                    // Inward samples by distance.
                    var inPts = new List<(double s, double2 p, double h)>();
                    double s = 0; inPts.Add((0, P, fl0));
                    for (int i = i0 + dir; i >= 0 && i < n && s < 60; i += dir) { s += math.distance(pc.Points[i], pc.Points[i - dir]); inPts.Add((s, pc.Points[i], pc.Heights[i])); }
                    double NatIn(double at, out double fh)
                    {
                        fh = inPts[inPts.Count - 1].h;
                        for (int k = 1; k < inPts.Count; k++)
                            if (inPts[k].s >= at) { double f = (at - inPts[k - 1].s) / math.max(1e-6, inPts[k].s - inPts[k - 1].s); fh = math.lerp(inPts[k - 1].h, inPts[k].h, f); return Nat(math.lerp(inPts[k - 1].p, inPts[k].p, f)); }
                        return double.NaN;
                    }
                    double[] natAt = new double[4]; int[] ds = { 0, 5, 10, 20 };
                    for (int k = 0; k < 4; k++) { natAt[k] = NatIn(ds[k], out var fh); natAt[k] -= fh + top; }
                    double rockAt = double.NaN;
                    foreach (var (si, pi, hi) in inPts) if (Nat(pi) >= hi + top + 1) { rockAt = si; break; }
                    double sideOpen = 0;
                    for (int k = 1; k < inPts.Count && inPts[k].s <= 30; k++)
                    {
                        var (si, pi, hi) = inPts[k];
                        if (math.min(Nat(pi + nrm * side), Nat(pi - nrm * side)) < hi + RoadConstants.TunnelWall - 1) sideOpen += inPts[k].s - inPts[k - 1].s;
                    }
                    double2 ahead = P - inDir * 6;
                    double apC = Carved(ahead) - fl0;
                    // The outside piece: a non-tube piece with an end within 1 m of the portal.
                    NetPiece outP = null; bool outStart = false;
                    foreach (var q in pieces)
                    {
                        if (q == pc || q.Tunnel == TunnelKind.Tube && tube) continue;
                        if (math.distance(q.Points[0], P) < 1) { outP = q; outStart = true; break; }
                        if (math.distance(q.Points[q.Points.Count - 1], P) < 1) { outP = q; outStart = false; break; }
                    }
                    // Car's ground along: 40 m outside (outside piece, or the axis) then 40 m in, every 0.5 m.
                    var path = new List<(double2 p, double h)>();
                    if (outP != null)
                    {
                        int m = outP.Points.Count; var op = new List<(double2, double)>(); double so = 0;
                        for (int k = 0; k < m && so < 40; k++)
                        {
                            int ix = outStart ? k : m - 1 - k;
                            if (k > 0) so += math.distance(outP.Points[ix], outP.Points[outStart ? ix - 1 : ix + 1]);
                            op.Add((outP.Points[ix], outP.Heights[ix]));
                        }
                        op.Reverse(); path.AddRange(op);
                    }
                    else for (int k = 8; k >= 1; k--) path.Add((P - inDir * 5 * k, fl0));
                    foreach (var (si, pi, hi) in inPts) if (si > 0 && si <= 40) path.Add((pi, hi));
                    var dense = new List<(double2 p, double h)>();
                    for (int k = 0; k + 1 < path.Count; k++)
                    {
                        double l = math.distance(path[k].p, path[k + 1].p); int nk = math.max(1, (int)math.ceil(l / 0.5));
                        for (int j = 0; j < nk; j++) { double f = j / (double)nk; dense.Add((math.lerp(path[k].p, path[k + 1].p, f), math.lerp(path[k].h, path[k + 1].h, f))); }
                    }
                    if (path.Count > 0) dense.Add(path[path.Count - 1]);
                    var gy = new double[dense.Count];
                    double stepMax = 0, drawnMax = 0, dgMax = 0;
                    for (int k = 0; k < dense.Count; k++)
                    {
                        gy[k] = CarG(dense[k].p, dense[k].h);
                        drawnMax = math.max(drawnMax, math.abs(gy[k] - (dense[k].h + RoadConstants.RoadLift)));
                        if (k > 0) stepMax = math.max(stepMax, math.abs(gy[k] - gy[k - 1]));
                    }
                    for (int k = 10; k + 10 < dense.Count; k++) dgMax = math.max(dgMax, math.abs((gy[k + 10] - gy[k]) - (gy[k] - gy[k - 10])) / 5.0);
                    // A ray into the mouth at 1.5 m over the floor from 8 m outside to 15 m in: should never hit a solid.
                    var wa = FloatingOrigin.ToWorldXZ(new Utm33(P.x - inDir.x * 8, P.y - inDir.y * 8)); var wb = FloatingOrigin.ToWorldXZ(new Utm33(P.x + inDir.x * 15, P.y + inDir.y * 15));
                    bool rayHit = TubeHit(new Vector3(wa.x, (float)fl0 + 1.5f, wa.y), new Vector3(wb.x, (float)fl0 + 1.5f, wb.y), out float rayAt);
                    double dc = math.distance(P, c2);
                    psb.Append(FormattableString.Invariant($"{pc.Way} {pc.Tunnel} \"{Tag(pc, "name")}\" {LL(P)} {dc:0} {fl0:0.0} {fl0 + top:0.0} {natAt[0]:0.0} {natAt[1]:0.0} {natAt[2]:0.0} {natAt[3]:0.0} {(double.IsNaN(rockAt) ? "never" : rockAt.ToString("0"))} {sideOpen:0} {apC:0.0} {stepMax:0.00} {dgMax * 100:0.0}% {drawnMax:0.00} {(rayHit ? FormattableString.Invariant($"HIT@{rayAt:0.0}") : "-")} {(outP != null ? outP.Way.ToString() : "-")}\n"));
                    double bad = (double.IsNaN(rockAt) ? 60 : rockAt) + sideOpen + (rayHit ? 100 : 0) + stepMax * 50 + dgMax * 300;
                    if (dc < 900) poses.Add((bad, $"{Pose("portal_" + pc.Way + (atStart ? "a" : "b"))}|{LL(P - inDir * 35 + nrm * 8)},6|{LL(P)},3"));
                }
            }
            // Crossings: any piece crossing a tube / gallery piece in plan without a shared node near the crossing.
            foreach (var T in tubes)
                foreach (var O in pieces)
                {
                    if (O == T || O.Way == T.Way) continue;
                    if (O.Max.x < T.Min.x || O.Min.x > T.Max.x || O.Max.y < T.Min.y || O.Min.y > T.Max.y) continue;
                    if (O.Tunnel != TunnelKind.None && O.Way < T.Way) continue;   // two tubes: once
                    for (int i = 0; i + 1 < T.Points.Count; i++)
                        for (int j = 0; j + 1 < O.Points.Count; j++)
                        {
                            double2 a0 = T.Points[i], a1 = T.Points[i + 1], b0 = O.Points[j], b1 = O.Points[j + 1];
                            double2 da = a1 - a0, db = b1 - b0;
                            double den = da.x * db.y - da.y * db.x;
                            if (math.abs(den) < 1e-9) continue;
                            double2 w = b0 - a0;
                            double t = (w.x * db.y - w.y * db.x) / den, u = (w.x * da.y - w.y * da.x) / den;
                            if (t < 0 || t > 1 || u < 0 || u > 1) continue;
                            double2 at = a0 + da * t;
                            bool shared = false;
                            if (T.Shared != null && O.Shared != null)
                                foreach (var (na, sa) in T.Shared)
                                {
                                    if (math.distance(T.Points[sa], at) > 3) continue;
                                    foreach (var (nb, _) in O.Shared) if (nb == na) { shared = true; break; }
                                    if (shared) break;
                                }
                            if (shared) continue;
                            float half = T.Spec.Half, top = RoadConstants.TunnelCrown(half, T.Spec.Tube) + RoadConstants.TunnelWallThick;
                            double fl = math.lerp(T.Heights[i], T.Heights[i + 1], t), oh = math.lerp(O.Heights[j], O.Heights[j + 1], u);
                            float dep = T.Depth != null ? math.lerp(T.Depth[i], T.Depth[i + 1], (float)t) : -1;
                            string state = O.Tunnel == TunnelKind.Tube ? "tube" : O.Tunnel == TunnelKind.Gallery ? "gallery" : O.Bridge[j] ? "deck" : "ground";
                            double clear = oh >= fl ? oh - (fl + top) : fl - (oh + RoadConstants.TunnelCrown(O.Spec.Half, O.Spec.Tube));
                            string kind = oh >= fl + top - 0.3 ? (oh - (fl + top) < 1 ? "over-thin" : "over") : oh <= fl - 4.5 ? "under" : "THROUGH";
                            var dbn = math.normalizesafe(db);
                            var ra = FloatingOrigin.ToWorldXZ(new Utm33(at.x - dbn.x * 10, at.y - dbn.y * 10)); var rb2 = FloatingOrigin.ToWorldXZ(new Utm33(at.x + dbn.x * 10, at.y + dbn.y * 10));
                            bool hit = TubeHit(new Vector3(ra.x, (float)oh + 1f, ra.y), new Vector3(rb2.x, (float)oh + 1f, rb2.y), out float hitAt);
                            double dc = math.distance(at, c2);
                            csb.Append(FormattableString.Invariant($"{dc:0} {T.Way} {O.Way} {Tag(O, "highway")} {state} L{Tag(O, "layer")} L{Tag(T, "layer")} {LL(at)} {dep:0} {fl:0.0} {fl + top:0.0} {oh:0.0} {clear:0.0} {kind} {(hit ? FormattableString.Invariant($"HIT@{hitAt:0.0}") : "-")}\n"));
                            if ((kind == "THROUGH" || hit) && dc < 900) poses.Add((200, $"{Pose("cross_" + T.Way + "_" + O.Way)}|{LL(at - dbn * 30)},3|{LL(at)},2"));
                        }
                }
            {   // Trench survey (canyon fix 2026-12-15): ground roads near a portal graded under the natural ground, and deep carve anywhere.
                var portalsAt = new List<double2>();
                foreach (var pc in tubes)
                {
                    if (pc.Tunnel != TunnelKind.Tube) continue;
                    if (pc.StartsWayEnd && !pc.JointStart) portalsAt.Add(pc.Points[0]);
                    if (pc.EndsWayEnd && !pc.JointEnd) portalsAt.Add(pc.Points[pc.Points.Count - 1]);
                }
                double trenchM = 0, trenchMax = 0; double2 trenchAt = default; var trenchWays = new HashSet<long>();
                foreach (var pc in pieces)
                {
                    if (pc.Tunnel != TunnelKind.None || pc.Heights == null) continue;
                    for (int i = 0; i + 1 < pc.Points.Count; i++)
                    {
                        if (pc.Bridge != null && (pc.Bridge[i] || pc.Bridge[i + 1])) continue;
                        var p = (pc.Points[i] + pc.Points[i + 1]) * 0.5;
                        double dp = double.MaxValue; foreach (var q in portalsAt) dp = math.min(dp, math.distance(p, q));
                        if (dp < TunnelMesh.MouthOpen || dp > 100) continue;
                        double dig = Nat(p) - 0.5 * (pc.Heights[i] + pc.Heights[i + 1]);
                        if (dig <= 1.5) continue;
                        trenchM += math.distance(pc.Points[i], pc.Points[i + 1]); trenchWays.Add(pc.Way);
                        if (dig > trenchMax) { trenchMax = dig; trenchAt = p; }
                    }
                }
                int deep = 0; double2 deepAt = default; double deepMax = 0; var deepList = new StringBuilder();
                for (double dy = -600; dy <= 600; dy += 2)
                    for (double dx = -600; dx <= 600; dx += 2)
                    {
                        var q = new double2(car.E + dx, car.N + dy);
                        double dd = Nat(q) - Carved(q);
                        if (dd <= 6) continue;
                        if (world.Roads.TunnelSegmentCount > 0 && world.Roads.Nearest(new Utm33(q.x, q.y), 20, RoadLayer.Tunnel, out _)) continue;
                        deep++; if (dd > deepMax) { deepMax = dd; deepAt = q; }
                        deepList.Append(FormattableString.Invariant($"{q.x:0} {q.y:0} {dd:0.0}\n"));
                    }
                var tr = FormattableString.Invariant($"approach_trench_m {trenchM:0} (ground roads 12-100 m from {portalsAt.Count} portals graded > 1.5 m under the natural ground; worst {trenchMax:0.0} m at {LL(trenchAt)}; ways {string.Join(",", trenchWays)})\ndeep_carve_cells {deep} (2 m cells within 600 m carved > 6 m under the natural ground, no tube within 20 m; worst {deepMax:0.0} m at {LL(deepAt)})\n");
                // Deck steps (2026-12-15): consecutive samples on a bridge deck more than 12 % apart in height (a step at a joint).
                int dsteps = 0; double dmax = 0; double2 dAt = default; var dWays = new SortedSet<long>();
                foreach (var pc in pieces)
                {
                    if (pc.Heights == null || pc.Bridge == null) continue;
                    for (int i = 0; i + 1 < pc.Points.Count; i++)
                    {
                        if (!pc.Bridge[i] && !pc.Bridge[i + 1]) continue;
                        double ds = math.max(0.5, math.distance(pc.Points[i], pc.Points[i + 1])), dh = math.abs(pc.Heights[i + 1] - pc.Heights[i]);
                        if (dh / ds <= 0.12) continue;
                        dsteps++; dWays.Add(pc.Way); if (dh > dmax) { dmax = dh; dAt = pc.Points[i]; }
                    }
                }
                tr += FormattableString.Invariant($"deck_steps {dsteps} (bridge-deck sample pairs > 12 % apart; worst {dmax:0.0} m at {LL(dAt)}; ways {string.Join(",", dWays)})\n");
                File.WriteAllText(Path.Combine(outDir, "deep.txt"), deepList.ToString());
                tr += CrossAudit(pieces, c2, R, outDir);
                File.WriteAllText(Path.Combine(outDir, "trench.txt"), tr);
                Debug.Log("PreviewShots trench: " + tr);
            }
            File.WriteAllText(Path.Combine(outDir, "tubes.txt"), tsb.ToString());
            File.WriteAllText(Path.Combine(outDir, "portals.txt"), psb.ToString());
            File.WriteAllText(Path.Combine(outDir, "tcross.txt"), csb.ToString());
            try { StructJoinAudit(c2, R); } catch (Exception e) { Debug.Log($"PreviewShots structjoins: failed {e}"); }   // PreviewStructJoins.cs (2026-12-18)
            Debug.Log($"PreviewShots tunnels: {tubes.Count} tube/gallery pieces, colliders {AnyTunnelCollider}, {poses.Count} pose candidates");
            poses.AddRange(ObjectAudits());   // -previewDupes / -previewSolids (PreviewAll.cs)
            if (poseSpec == null && poses.Count > 0 && !allSurvey)
            {
                poses.Sort((a, b) => b.score.CompareTo(a.score));
                var sel = new List<string>();
                for (int k = 0; k < poses.Count && sel.Count < 14; k++) sel.Add(poses[k].spec);
                poseSpec = string.Join(";", sel);
                File.WriteAllText(Path.Combine(outDir, "poses.txt"), poseSpec.Replace(";", "\n"));
            }
        }
    }
}
