using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Rally.Core;
using Rally.Geo;
using Rally.Roads;
using Unity.Mathematics;
using UnityEngine;

namespace Rally.Editor
{
    /// <summary>
    /// <c>-previewCrossings [R]</c> (check-road-surface-norms, 2026-12-09): every place within R m (default 1200) of the car where two
    /// road pieces of the region networks cross in plan. Per crossing: the two OSM ways (class, bridge / tunnel / layer), whether
    /// they share a node there (an at-grade junction: both surfaces must meet within 1 cm), the two fitted centre-line heights and
    /// their difference, and the ground the car gets on each (<c>HeightAt</c> with the reference height on that road). Grade-
    /// separated crossings (a deck or a tube) must keep the clearance between the roads; a crossing
    /// without a shared node on one layer is listed as a mapping gap. Writes DIR/crossings.txt; the worst of each kind in the log.
    /// </summary>
    public static partial class PreviewShots
    {
        static float crossingRadius;

        static void CrossingReport()
        {
            var car = FloatingOrigin.ToUtm(((float3)UnityEngine.Object.FindAnyObjectByType<Rally.Vehicle.CarController>().transform.position).xz);
            double R = crossingRadius;
            var pieces = new List<NetPiece>();
            foreach (var rk in RegionKey.Touching(car.E - R, car.N - R, car.E + R, car.N + R))
            {
                var net = ((RoadGraph)world.Roads).NetworkOf(rk);
                if (net == null) { Debug.Log($"PreviewShots crossings: no network for {rk}"); continue; }
                foreach (var pc in net.Pieces) if (pc.Max.x >= car.E - R && pc.Min.x <= car.E + R && pc.Max.y >= car.N - R && pc.Min.y <= car.N + R) pieces.Add(pc);
            }
            const double Cell = 25;
            var grid = new Dictionary<(int, int), List<(int p, int i)>>();
            for (int p = 0; p < pieces.Count; p++)
                for (int i = 0; i + 1 < pieces[p].Points.Count; i++)
                {
                    double2 a = pieces[p].Points[i], b = pieces[p].Points[i + 1];
                    for (int gx = (int)math.floor(math.min(a.x, b.x) / Cell); gx <= (int)math.floor(math.max(a.x, b.x) / Cell); gx++)
                        for (int gy = (int)math.floor(math.min(a.y, b.y) / Cell); gy <= (int)math.floor(math.max(a.y, b.y) / Cell); gy++)
                        {
                            if (!grid.TryGetValue((gx, gy), out var l)) grid[(gx, gy)] = l = new List<(int, int)>();
                            l.Add((p, i));
                        }
                }
            string Tag(NetPiece pc, string k) => pc.Raw?.Tags != null && pc.Raw.Tags.TryGetValue(k, out var v) ? v : "-";
            string Desc(NetPiece pc, int i) => FormattableString.Invariant($"{pc.Way} {Tag(pc, "highway")} L{Tag(pc, "layer")} {(pc.Bridge[i] ? "deck" : pc.Tunnel == TunnelKind.Tube ? "tube" : "ground")}");
            var seen = new HashSet<(long, long, long, long)>();
            var rows = new List<(double dist, string kind, double dh, string line)>();
            var layered = world as ILayeredGround;
            foreach (var cell in grid.Values)
                for (int x = 0; x < cell.Count; x++)
                    for (int y = x + 1; y < cell.Count; y++)
                    {
                        var (pa, ia) = cell[x]; var (pb, ib) = cell[y];
                        var A = pieces[pa]; var B = pieces[pb];
                        if (A.Way == B.Way) continue;
                        double2 a0 = A.Points[ia], a1 = A.Points[ia + 1], b0 = B.Points[ib], b1 = B.Points[ib + 1];
                        double2 da = a1 - a0, db = b1 - b0;
                        double den = da.x * db.y - da.y * db.x;
                        if (math.abs(den) < 1e-9) continue;
                        double2 w = b0 - a0;
                        double t = (w.x * db.y - w.y * db.x) / den, u = (w.x * da.y - w.y * da.x) / den;
                        if (t < 0 || t > 1 || u < 0 || u > 1) continue;
                        var key = (math.min(A.Way, B.Way), math.max(A.Way, B.Way), (long)math.round((a0.x + da.x * t) * 2), (long)math.round((a0.y + da.y * t) * 2));
                        if (!seen.Add(key)) continue;
                        double2 at = a0 + da * t;
                        double dist = math.distance(at, new double2(car.E, car.N));
                        if (dist > R) continue;
                        double ha = math.lerp(A.Heights[ia], A.Heights[ia + 1], t), hb = math.lerp(B.Heights[ib], B.Heights[ib + 1], u);
                        // A shared OSM node within 3 m of the crossing: an at-grade junction.
                        bool shared = false;
                        if (A.Shared != null && B.Shared != null)
                            foreach (var (na, sa) in A.Shared)
                            {
                                if (math.distance(A.Points[sa], at) > 3) continue;
                                foreach (var (nb, _) in B.Shared) if (nb == na) { shared = true; break; }
                                if (shared) break;
                            }
                        bool sepA = A.Bridge[ia] || A.Tunnel == TunnelKind.Tube, sepB = B.Bridge[ib] || B.Tunnel == TunnelKind.Tube;
                        string kind = shared ? "junction" : sepA || sepB ? "overpass" : Tag(A, "layer") != Tag(B, "layer") ? "layer-only" : "no-node";
                        var xz = FloatingOrigin.ToWorldXZ(new Utm33(at.x, at.y));
                        world.ReferenceY = (float)ha + 0.5f; float ga = world.HeightAt(xz);
                        world.ReferenceY = (float)hb + 0.5f; float gb = world.HeightAt(xz);
                        world.ReferenceY = float.NaN;
                        var ll = Proj.ToLatLon(new Utm33(at.x, at.y));
                        rows.Add((dist, kind, math.abs(ha - hb), FormattableString.Invariant(
                            $"{dist,6:0} {kind,-10} {ll.Lat:0.000000},{ll.Lon:0.000000}  A {Desc(A, ia),-34} B {Desc(B, ib),-34} hA {ha,7:0.00} hB {hb,7:0.00} |dh| {math.abs(ha - hb),6:0.00}  carA {ga,7:0.00} carB {gb,7:0.00}")));
                    }
            rows.Sort((p, q) => p.dist.CompareTo(q.dist));
            var sb = new StringBuilder(FormattableString.Invariant($"# crossings within {R:0} m of {car.E:0.0},{car.N:0.0} ({pieces.Count} pieces); |dh| = centre-line heights; car = HeightAt with the reference on that road\n"));
            foreach (var r in rows) sb.Append(r.line).Append('\n');
            File.WriteAllText(Path.Combine(outDir, "crossings.txt"), sb.ToString());
            foreach (var kind in new[] { "junction", "overpass", "layer-only", "no-node" })
            {
                int n = 0; double worst = 0, least = double.PositiveInfinity;
                foreach (var r in rows) if (r.kind == kind) { n++; worst = math.max(worst, r.dh); least = math.min(least, r.dh); }
                Debug.Log(FormattableString.Invariant($"PreviewShots crossings: {kind} {n}, |dh| max {worst:0.000} m, min {(n > 0 ? least : 0):0.000} m"));
            }
        }
    }
}
