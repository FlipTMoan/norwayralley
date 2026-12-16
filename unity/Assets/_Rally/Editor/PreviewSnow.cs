using System;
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
    /// <c>-previewSnow</c> (snow audit 2026-12-15, editor only, measuring): "car body below drawn snow surface". Every built Snowbanks mesh is
    /// sampled (every drawn triangle's corners, edge midpoints and centre) with the Rally/Roadside vertex lift at its worst
    /// (full cover × fresh snow 1.35 × lumps 1.25); a sample on a drivable surface (a road's flat band, a junction's surface or a car park, a
    /// deck) whose drawn snow stands 5 cm to 2.5 m over the car's ground there counts (higher: another level over a lower road, counted apart). Snow poles standing more than 10 cm inside a drivable surface count too (R610: their foot at the shoulder's edge).
    /// Writes DIR/snow.txt (counts + worst spots).
    /// </summary>
    public static partial class PreviewShots
    {
        static bool snowSurvey, snowShots;
        const float SnowOverhead = 2.5f, PoleEdge = 0.1f, SnowTol = 0.05f, SnowWorstA = 1.35f, SnowWorstLumps = 1.25f, SnowBankSink = 0.06f;

        static long SnowCell(Vector3 w) { var u = FloatingOrigin.ToUtm(new float2(w.x, w.z)); return ((long)Math.Floor(u.E) << 32) ^ (long)(uint)(int)Math.Floor(u.N); }
        static long SnowCell(double e, double n) => ((long)Math.Floor(e) << 32) ^ (long)(uint)(int)Math.Floor(n);

        /// <summary>
        /// Bank continuity (owner 2026-12-16: "the piles run along the roads, but not blocking exits/side roads"): along every road that
        /// takes a bank (not service/track/paths, not plain-marked, not on bridges or in tunnels) within <see cref="SnowContRadius"/> m of
        /// the car, every 2 m on both sides, is there raised bank from the band's edge to 3 m out? A side without
        /// one is explained by a mouth when another road's band or a junction surface / car park or a deck lies within 8 m, or a bridge,
        /// tunnel or the way's end within 10 m; else it is an unexplained gap. Also the layer's own count of flat station sides by reason.
        /// </summary>
        const float SnowContRadius = 350f;
        static string BankContinuity(RoadGraph roads, System.Collections.Generic.HashSet<long> raised, StringBuilder sb)
        {
            if (raised.Count == 0) return "# bank continuity: no banks built\n";
            var car = FloatingOrigin.ToUtm(((float3)UnityEngine.Object.FindAnyObjectByType<Rally.Vehicle.CarController>().transform.position).xz);
            double R = SnowContRadius; int total = 0, covered = 0, explained = 0, unexplained = 0, logged = 0;
            bool Raised(double e, double n)
            {
                for (int dx = -1; dx <= 1; dx++) for (int dz = -1; dz <= 1; dz++) if (raised.Contains(SnowCell(e + dx * 1.0, n + dz * 1.0))) return true;
                return false;
            }
            bool Mouth(double2 p, long way)
            {
                for (int k = 0; k < 16; k++)
                {
                    double ang = k * Math.PI / 8; double r = (k & 1) == 0 ? 8 : 4;
                    var q = new Utm33(p.x + r * Math.Cos(ang), p.y + r * Math.Sin(ang));
                    if (roads.JunctionSurfaceAt(q, out _, out _)) return true;
                }
                var at = new Utm33(p.x, p.y);
                if (roads.Nearest(at, 30, RoadLayer.Ground, way, out var o) && o.Distance < RoadConstants.FlatHalf(o.Half) + 8) return true;
                if (roads.JunctionSurfaceAt(at, out _, out _)) return true;
                return roads.BridgeSegmentCount > 0 && roads.Nearest(at, 30, RoadLayer.Deck, out var d) && d.Distance < RoadConstants.DeckHalf(d.Half) + 8;
            }
            var seen = new System.Collections.Generic.HashSet<(long, int)>();
            foreach (var rk in RegionKey.Touching(car.E - R, car.N - R, car.E + R, car.N + R))
            {
                var net = roads.NetworkOf(rk);
                if (net == null) continue;
                foreach (var pc in net.Pieces)
                {
                    if (pc.Tunnel != TunnelKind.None || pc.Raw == null || pc.Points == null || pc.Points.Count < 2 || !seen.Add((pc.Way, pc.Part))) continue;
                    string kind = pc.Raw.Tag("highway"), surf = pc.Raw.Tag("surface");
                    bool paved = surf == null || surf == "asphalt" || surf == "paved" || surf == "concrete";
                    if (!RoadsideWinter.WantsBank(kind) || (RoadMarkings.StyleOf(pc.Raw.Tags, paved) & RoadMarkings.PlainBit) != 0) continue;
                    float flat = RoadConstants.FlatHalf(pc.Spec.Half);
                    double along = 0;
                    for (int i = 0; i + 1 < pc.Points.Count; i++)
                    {
                        var p0 = pc.Points[i]; var p1 = pc.Points[i + 1];
                        double seg = math.distance(p0, p1); if (seg < 1e-3) continue;
                        var t = (p1 - p0) / seg; var nl = new double2(-t.y, t.x);
                        for (double u = 0; u < seg; u += 2)
                        {
                            var c = p0 + t * u; double sAt = along + u;
                            if (math.distance(c, new double2(car.E, car.N)) > R) continue;
                            bool nearEnd = sAt < 10 || pc.RawLength - sAt < 10;
                            bool nearBridge = false;
                            for (int j = Math.Max(0, i - 3); j < Math.Min(pc.Points.Count, i + 5); j++)
                                if ((pc.Bridge != null && pc.Bridge[j] || pc.Covered != null && pc.Covered[j]) && math.distance(pc.Points[j], c) < 12) nearBridge = true;
                            for (int side = -1; side <= 1; side += 2)
                            {
                                var crest = c + nl * side * (flat + 0.8);
                                total++;
                                bool any = false;   // raised bank anywhere from the band's edge to 3 m out (the network's half width and the ribbon's differ a little)
                                for (double off = -0.5; off <= 3.0 && !any; off += 0.5) { var q = c + nl * side * (flat + off); any = Raised(q.x, q.y); }
                                if (any) { covered++; continue; }
                                if (nearEnd || nearBridge || Mouth(crest, pc.Way)) { explained++; continue; }
                                unexplained++;
                                if (logged++ < 300) { var ll = Proj.ToLatLon(new Utm33(crest.x, crest.y)); sb.Append(FormattableString.Invariant($"gap {ll.Lat:0.000000},{ll.Lon:0.000000} way {pc.Way} {kind} side {side}\n")); }
                            }
                        }
                        along += seg;
                    }
                }
            }
            string why = "";
            var stF = typeof(RoadsideWinterLayer).GetField("StationLog");
            if (stF != null && stF.GetValue(null) is System.Collections.Generic.List<(double2 p, int state)> stl)
                foreach (var (fp, fw) in stl)
                    if (math.distance(fp, new double2(car.E, car.N)) < R) { var ll = Proj.ToLatLon(new Utm33(fp.x, fp.y)); sb.Append(FormattableString.Invariant($"station {ll.Lat:0.000000},{ll.Lon:0.000000} state {fw}\n")); }
            var skipF = typeof(RoadsideWinter).GetField("SkipLog");
            if (skipF != null && skipF.GetValue(null) is System.Collections.Generic.List<(double2 p, int why)> sl)
                foreach (var (fp, fw) in sl)
                    if (fw > 0 && math.distance(fp, new double2(car.E, car.N)) < R) { var ll = Proj.ToLatLon(new Utm33(fp.x, fp.y)); sb.Append(FormattableString.Invariant($"skip {ll.Lat:0.000000},{ll.Lon:0.000000} why {fw}\n")); }
            var logF = typeof(RoadsideWinterLayer).GetField("FlatLog");
            if (logF != null && logF.GetValue(null) is System.Collections.Generic.List<(double2 p, int why)> fl)
                foreach (var (fp, fw) in fl)
                    if (math.distance(fp, new double2(car.E, car.N)) < R) { var ll = Proj.ToLatLon(new Utm33(fp.x, fp.y)); sb.Append(FormattableString.Invariant($"flat {ll.Lat:0.000000},{ll.Lon:0.000000} why {fw}\n")); }
            var f = typeof(RoadsideWinterLayer).GetField("FlatWhy");
            if (f != null)
            {
                var w = (int[])f.GetValue(null);
                int sides = (int)typeof(RoadsideWinterLayer).GetField("SideStations").GetValue(null), flatS = (int)typeof(RoadsideWinterLayer).GetField("FlatSides").GetValue(null);
                why = FormattableString.Invariant($"; layer: {sides} station sides, {flatS} flat (first reason: other road {w[1]}, own road {w[2]}, junction/car park {w[3]}, deck {w[4]})");
            }
            return FormattableString.Invariant($"# bank continuity within {R:0} m: {total} side samples (2 m), covered {100.0 * covered / Math.Max(total, 1):0.0} %, gaps at a mouth/bridge/end {explained}, unexplained gaps {unexplained} ({unexplained * 2} m){why}\n");
        }

        /// <summary>At the start of a -previewSnow run: the layer logs every point that leaves a bank station flat (when the layer has the log).</summary>
        static void SnowStart()
        {
            var f = typeof(RoadsideWinterLayer).GetField("FlatLog");
            if (f != null) f.SetValue(null, new System.Collections.Generic.List<(double2 p, int why)>());
            var st = typeof(RoadsideWinterLayer).GetField("StationLog");
            if (st != null) st.SetValue(null, new System.Collections.Generic.List<(double2 p, int state)>());
            var g = typeof(RoadsideWinter).GetField("SkipLog");
            if (g != null) g.SetValue(null, new System.Collections.Generic.List<(double2 p, int why)>());
        }

        static void SnowAudit()
        {
            var roads = (RoadGraph)world.Roads;
            bool Drivable(Utm33 at, float inside = 0f)
            {
                if (roads.Nearest(at, 30, RoadLayer.Ground, out var g) && g.Distance < RoadConstants.FlatHalf(g.Half) - inside) return true;
                if (inside <= 0 ? roads.JunctionSurfaceAt(at, out _, out _) : JunctionAround(at, inside)) return true;
                return roads.BridgeSegmentCount > 0 && roads.Nearest(at, 30, RoadLayer.Deck, out var d) && d.Distance < RoadConstants.DeckHalf(d.Half);
            }
            // On a junction's surface by more than r: the points r away all round are on it too (a pole on the fillet's edge, the shoulder line, is not).
            bool JunctionAround(Utm33 at, float r)
            {
                for (int k = 0; k < 8; k++)
                {
                    double a = k * Math.PI / 4;
                    if (!roads.JunctionSurfaceAt(new Utm33(at.E + r * Math.Cos(a), at.N + r * Math.Sin(a)), out _, out _)) return false;
                }
                return true;
            }
            var raisedCells = new System.Collections.Generic.HashSet<long>();
            int samples = 0, under = 0, overhead = 0, poles = 0, poleOn = 0, meshes = 0; float worst = 0; string worstLL = "-";
            var sb = new StringBuilder();
            foreach (var mf in UnityEngine.Object.FindObjectsByType<MeshFilter>(FindObjectsSortMode.None))
            {
                if (mf.sharedMesh == null) continue;
                var nm = mf.gameObject.name;
                var v = mf.sharedMesh.vertices; var uv = mf.sharedMesh.uv;
                if (nm == "Snow poles")
                {
                    for (int k = 0; k + 19 < v.Length; k += 20) { poles++; var w = mf.transform.TransformPoint(v[k]); var pu = FloatingOrigin.ToUtm(new float2(w.x, w.z)); if (Drivable(pu, PoleEdge)) { poleOn++; var pl = Proj.ToLatLon(pu); string pw = roads.Nearest(pu, 30, RoadLayer.Ground, out var ph) ? FormattableString.Invariant($"road {ph.Id} {roads.KindOf(ph.Id)} d {ph.Distance:0.00} flat {RoadConstants.FlatHalf(ph.Half):0.00}") : "no road"; sb.Append(FormattableString.Invariant($"pole {pl.Lat:0.000000},{pl.Lon:0.000000} {pw} junction {roads.JunctionSurfaceAt(pu, out _, out _)}\n")); } }
                    continue;
                }
                if (nm != "Snowbanks") continue;
                meshes++;
                Vector3 Drawn(int k) { var w = mf.transform.TransformPoint(v[k]); w.y += uv[k].x * (SnowBankSink + uv[k].y * SnowWorstA * SnowWorstLumps); return w; }
                void Sample(Vector3 p)
                {
                    samples++;
                    var at = FloatingOrigin.ToUtm(new float2(p.x, p.z));
                    if (!Drivable(at)) return;
                    world.ReferenceY = p.y + 0.5f;   // the surface the car would stand on there (a deck over the valley, not the valley)
                    float g = world.HeightAt(new float2(p.x, p.z));
                    world.ReferenceY = float.NaN;
                    float h = p.y - g;
                    if (float.IsNaN(g) || h <= SnowTol) return;
                    if (h > SnowOverhead) { overhead++; return; }   // a level above (an embankment over a road): not snow on the car's surface
                    under++;
                    var ll = Proj.ToLatLon(at);
                    if (h > worst) { worst = h; worstLL = FormattableString.Invariant($"{ll.Lat:0.000000},{ll.Lon:0.000000}"); }
                    if (under <= 400)
                    {
                        // why it is drivable: the nearest ground road (id, kind, distance / flat half), a junction surface, a deck
                        string why = roads.Nearest(at, 30, RoadLayer.Ground, out var gh) ? FormattableString.Invariant($"road {gh.Id} {roads.KindOf(gh.Id)} d {gh.Distance:0.00} flat {RoadConstants.FlatHalf(gh.Half):0.00}") : "no road";
                        bool jn = roads.JunctionSurfaceAt(at, out _, out _);
                        sb.Append(FormattableString.Invariant($"under {ll.Lat:0.000000},{ll.Lon:0.000000} snow_above_ground {h:0.00} drawn {p.y:0.00} ground {g:0.00} {why} junction {jn}\n"));
                    }
                }
                // Every drawn triangle: its corners, edge midpoints and centre (rows the layer left without a skin are not drawn).
                var tri = mf.sharedMesh.triangles;
                for (int k = 0; k + 2 < tri.Length; k += 3)
                {
                    Vector3 a = Drawn(tri[k]), b2 = Drawn(tri[k + 1]), c = Drawn(tri[k + 2]);
                    if (uv[tri[k]].x * uv[tri[k]].y + uv[tri[k + 1]].x * uv[tri[k + 1]].y + uv[tri[k + 2]].x * uv[tri[k + 2]].y > 0.3f)
                        raisedCells.Add(SnowCell((a + b2 + c) / 3f));
                    Sample(a); Sample(b2); Sample(c);
                    Sample((a + b2) * 0.5f); Sample((b2 + c) * 0.5f); Sample((a + c) * 0.5f); Sample((a + b2 + c) / 3f);
                }
            }
            string cont = BankContinuity(roads, raisedCells, sb);
            string head = FormattableString.Invariant($"# snow audit: bank meshes {meshes}, samples {samples}, car_under_drawn_snow {under}, worst {worst:0.00} m at {worstLL}, more than {SnowOverhead:0.0} m over a lower road (another level, counted apart) {overhead}; snow poles {poles}, on a drivable surface {poleOn}\n") + cont;
            Debug.Log("PreviewShots snow: " + head.Trim());
            File.WriteAllText(Path.Combine(outDir, "snow.txt"), head + sb);
        }
    }
}
