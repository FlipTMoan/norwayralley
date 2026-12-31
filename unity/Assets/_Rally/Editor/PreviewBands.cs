using System;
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
    /// Gravel on asphalt (2026-12-27, pale gravel bands right across Ring 3's carriageway, 59.95218,10.76111): on a half metre grid within 300 m of the start, the places where the topmost
    /// drawn road surface is a shoulder and a paved carriageway lies within 35 cm of it (drawn, at least 25 cm inside its edge; or a street's own by the road graph). Rally/Road's rules for what is left out (EdgeKeep) are followed. DIR/bands.txt: the area
    /// (goal 0) and the worst places. Runs with <c>-previewEnds</c>.
    /// </summary>
    public static partial class PreviewShots
    {
        const float BandR = 300f, BandStep = 0.5f;

        struct RoadTri { public float3 A, B, C; public float2 Ua, Ub, Uc, Ma, Mb, Mc; public float Ca, Cb, Cc, Half, Layer, Tag; public int Code; public bool Poly, Paved; }

        /// <summary>
        /// Is every road covered (Lienvegen, 60.66797,10.36868: "Gravel not continuous, there is grass at regular intervals")? Every way on the ground within 300 m is walked metre by metre at its middle and both
        /// wheel tracks: BARE where no road surface is drawn within 1.2 m of the car's ground, BURIED where the drawn ground lies over the road. DIR/cover.txt: the totals, gravel apart, and per way its stretches.
        /// </summary>
        static void CoverReport(List<RoadTri> tris, Dictionary<(int, int), List<int>> square)
        {
            var graded = (System.Collections.IDictionary)Field((RoadGraph)world.Roads, "graded"); var graph = (RoadGraph)world.Roads; var sb = new StringBuilder(); var lines = new List<(int bad, string text)>();
            int all = 0, bare = 0, buried = 0, gAll = 0, gBare = 0, gBuried = 0;
            foreach (System.Collections.DictionaryEntry e in graded)
            {
                long id = (long)e.Key; var pts = (List<double2>)Field(e.Value, "Points"); string marks = ""; int wBare = 0, wBuried = 0, n = 0; bool gravel = false; string first = null;
                for (int i = 0; i + 1 < pts.Count; i++)
                {
                    double L = math.distance(pts[i], pts[i + 1]); if (L < 1e-3) continue; var dir = (pts[i + 1] - pts[i]) / L; var nrm = new double2(-dir.y, dir.x);
                    for (double s = 0.5; s < L; s += 1)
                    {
                        var c = pts[i] + dir * s; var u = new Utm33(c.x, c.y); var xz = FloatingOrigin.ToWorldXZ(u); if (math.length(xz) > BandR) continue;
                        if (!graph.Nearest(u, 4, RoadLayer.Ground, out var h) || h.Id != id && graph.Nearest(u, 4, RoadLayer.Deck, out _)) continue;
                        gravel = h.Surface == Surface.Gravel; char mark = '.';
                        foreach (float f in new[] { 0f, -0.5f, 0.5f })
                        {
                            var q = xz + (float2)(nrm * h.Half * f); float car = world.HeightAt(q), top = float.NaN;
                            if (square.TryGetValue(((int)math.floor(q.x / 4), (int)math.floor(q.y / 4)), out var l)) foreach (int k in l)
                            {
                                var r = tris[k]; float area = Cross(r.B.xz - r.A.xz, r.C.xz - r.A.xz), wb = Cross(q - r.A.xz, r.C.xz - r.A.xz) / area, wc = Cross(r.B.xz - r.A.xz, q - r.A.xz) / area; if (wb < 0 || wc < 0 || wb + wc > 1) continue;
                                float y = r.A.y + wb * (r.B.y - r.A.y) + wc * (r.C.y - r.A.y); if (math.abs(y - car) < 1.2f && !(y <= top)) top = y;
                            }
                            n++; if (float.IsNaN(top)) { wBare++; mark = 'O'; } else if (world.CarvedHeightAt(FloatingOrigin.ToUtm(q)) > top - 0.01f) { wBuried++; if (mark == '.') mark = 'x'; }
                        }
                        if (mark != '.' && first == null) first = LLOf(xz);
                        marks += mark;
                    }
                }
                all += n; bare += wBare; buried += wBuried; if (gravel) { gAll += n; gBare += wBare; gBuried += wBuried; }
                if (wBare + wBuried > 0 || marks.Length > 0 && id == 506005296) lines.Add((id == 506005296 ? int.MaxValue : wBare + wBuried, FormattableString.Invariant($"  way {id} {graph.KindOf(id)} {(gravel ? "gravel" : "paved")} {marks.Length} m, bare {wBare}, buried {wBuried} of {n} points, first {first}\n      {marks}\n")));
            }
            sb.Append(FormattableString.Invariant($"road covered: {all} points; bare {bare}, buried {buried}; gravel {gAll}: bare {gBare}, buried {gBuried}; thinning {RibbonMesh.ThinStations}\n"));
            foreach (var l in lines.OrderByDescending(l => l.bad).Take(25)) sb.Append(l.text);
            File.WriteAllText(Path.Combine(outDir, "cover.txt"), sb.ToString()); Debug.Log("PreviewShots " + sb.ToString().Split('\n')[0]);
        }
        static string LLOf(float2 p) { var ll = Proj.ToLatLon(FloatingOrigin.ToUtm(p)); return FormattableString.Invariant($"{ll.Lat:0.00000},{ll.Lon:0.00000}"); }

        static bool PatchY(JunctionPatch jp, Utm33 p, out float y)
        {
            y = 0; if (jp?.Tri == null) return false; var q = new double2(p.E, p.N);
            for (int t = 0; t + 2 < jp.Tri.Length; t += 3)
            {
                double2 a = jp.TriP[jp.Tri[t]], u = jp.TriP[jp.Tri[t + 1]] - a, v = jp.TriP[jp.Tri[t + 2]] - a, w = q - a; double d = u.x * v.y - u.y * v.x; if (math.abs(d) < 1e-9) continue;
                double g = (w.x * v.y - w.y * v.x) / d, h = (u.x * w.y - u.y * w.x) / d; if (g < 0 || h < 0 || g + h > 1) continue;
                y = (float)(jp.TriY[jp.Tri[t]] * (1 - g - h) + jp.TriY[jp.Tri[t + 1]] * g + jp.TriY[jp.Tri[t + 2]] * h); return true;
            }
            return false;
        }

        static void BandReport()
        {
            var tris = new List<RoadTri>(); var square = new Dictionary<(int, int), List<int>>();
            foreach (var mf in UnityEngine.Object.FindObjectsByType<MeshFilter>(FindObjectsSortMode.None))
            {
                if (!mf.name.StartsWith("Ribbon") || mf.sharedMesh == null) continue;
                var m = mf.sharedMesh; var v = m.vertices; float3 o = mf.transform.position; var u0 = RoadVertex.UVs(m, 0); var u1 = RoadVertex.UVs(m, 1); var u2 = RoadVertex.UVs(m, 2); var u3 = RoadVertex.UVs(m, 3);
                for (int s = 0; s < m.subMeshCount; s++)
                {
                    bool paved = s == 0; var t = m.GetTriangles(s);
                    for (int i = 0; i < t.Length; i += 3)
                    {
                        int a = t[i], b = t[i + 1], c = t[i + 2]; float3 pa = (float3)v[a] + o, pb = (float3)v[b] + o, pc = (float3)v[c] + o;
                        if (math.lengthsq(pa.xz) > (BandR + 30) * (BandR + 30) || math.abs(Cross(pb.xz - pa.xz, pc.xz - pa.xz)) < 1e-6f) continue;
                        int code = (int)math.floor(u1[a].x / 16 + 1e-4f), n = tris.Count;
                        tris.Add(new RoadTri { A = pa, B = pb, C = pc, Ua = u0[a], Ub = u0[b], Uc = u0[c], Ma = u2[a], Mb = u2[b], Mc = u2[c], Ca = u3[a].y, Cb = u3[b].y, Cc = u3[c].y, Half = math.max(u1[a].x - 16 * code, 1), Layer = u3[a].x, Tag = u3[a].y, Code = code, Poly = u1[a].y < 0, Paved = paved });
                        float2 lo = math.min(pa.xz, math.min(pb.xz, pc.xz)), hi = math.max(pa.xz, math.max(pb.xz, pc.xz));
                        for (int x = (int)math.floor(lo.x / 4); x <= (int)math.floor(hi.x / 4); x++) for (int y = (int)math.floor(lo.y / 4); y <= (int)math.floor(hi.y / 4); y++)
                        { if (!square.TryGetValue((x, y), out var l)) square[(x, y)] = l = new List<int>(); l.Add(n); }
                    }
                }
            }
            var spots = new Dictionary<(int, int, string), (int n, float2 at)>(); int bad = 0, road = 0, across = 0, flat = 0; var graph = world.Roads as RoadGraph;
            for (float x = -BandR; x <= BandR; x += BandStep) for (float z = -BandR; z <= BandR; z += BandStep)
            {
                var q = new float2(x, z); if (math.lengthsq(q) > BandR * BandR || !square.TryGetValue(((int)math.floor(x / 4), (int)math.floor(z / 4)), out var l)) continue;
                // Every surface here; the shoulders and the paved carriageways of each level.
                float topY = float.MinValue; int top = -1; bool topShoulder = false; var lanes = new List<(float y, int i)>();
                var hits = new List<(float y, int i, float past)>();
                foreach (int i in l)
                {
                    var r = tris[i]; float area = Cross(r.B.xz - r.A.xz, r.C.xz - r.A.xz), wb = Cross(q - r.A.xz, r.C.xz - r.A.xz) / area, wc = Cross(r.B.xz - r.A.xz, q - r.A.xz) / area, wa = 1 - wb - wc;
                    if (wb < 0 || wc < 0 || wa < 0) continue;
                    var u = r.Ua * wa + r.Ub * wb + r.Uc * wc; float past = r.Poly ? -u.x : math.abs(u.x - 0.5f) * 2 * r.Half - r.Half;   // metres past the carriageway's edge
                    if (past > RoadConstants.ShoulderOf(r.Half) - 0.3f) continue;   // the ragged rim and the skirt
                    if (!r.Poly && past > 0)
                    {
                        if (past > 0.02f && r.Ca * wa + r.Cb * wb + r.Cc * wc > 0) continue;
                        var mo = r.Ma * wa + r.Mb * wb + r.Mc * wc; float mm = u.x < 0.5f ? mo.x : mo.y, mode = math.round(mm / 200); mm -= 200 * mode;
                        if (mode <= 2.5f && math.abs(mm) < 1 - 0.36f * math.sqrt(math.clamp(past, 0, 1.6f))) continue;
                    }
                    hits.Add((r.A.y * wa + r.B.y * wb + r.C.y * wc, i, past));
                }
                if (hits.Count == 0) continue;
                road++;
                foreach (var h in hits) if (h.past < -0.25f && tris[h.i].Paved) lanes.Add((h.y, h.i));
                foreach (var h in hits) { float y = h.y + tris[h.i].Layer * 1e-3f; if (y > topY) { topY = y; top = h.i; topShoulder = h.past > 0.05f; } }
                if (top >= 0 && tris[top].Poly && tris[top].Paved && hits.Any(h => h.i == top && math.abs(h.past) < 1e-3f)) flat++;
                if (top < 0 || !topShoulder) continue;
                // On a drawn paved carriageway, or where a paved road's own carriageway should be (two junction polygons that meet with a shoulder each).
                var under = lanes.Where(k => math.abs(k.y - topY) < 0.35f).ToList(); string on = null;
                if (under.Count > 0) on = Name(tris[under.OrderBy(k => math.abs(k.y - topY)).First().i]);
                else if (graph != null && graph.Nearest(FloatingOrigin.ToUtm(q), 16, RoadLayer.Ground, out var h) && h.Distance < h.Half - 0.4 && math.abs(h.RoadY + RoadConstants.RoadLift - topY) < 0.5f && (graph.KindOf(h.Id) is var kind) && kind != "track" && kind != "service") { on = $"NO ROAD DRAWN, way {h.Id} {kind}"; across++; }
                if (on == null) continue;
                bad++;
                var g = tris[top];
                string Name(RoadTri r) => (r.Poly ? $"polygon {r.Tag:0}" : "ribbon") + $" half {r.Half:0.0} layer {r.Layer:0}" + ((r.Code & RoadMarkings.KerbBit) != 0 ? " kerbed" : "") + (r.Paved ? "" : " gravel");
                var key = ((int)math.floor(x / 12), (int)math.floor(z / 12), Name(g) + " over " + on);
                spots[key] = spots.TryGetValue(key, out var was) ? (was.n + 1, was.at) : (1, q);
            }
            string LL(float2 p) { var ll = Proj.ToLatLon(FloatingOrigin.ToUtm(p)); return FormattableString.Invariant($"{ll.Lat:0.00000},{ll.Lon:0.00000}"); }
            CoverReport(tris, square);
            // -previewBandProbe lat,lon,lat,lon[;…]: every road surface along the line, a metre apart, and the junction and area polygons the car's ground knows there (DIR/probe.txt).
            string line = Arg(Environment.GetCommandLineArgs(), "-previewBandProbe");
            if (line != null)
            {
                var ps = new StringBuilder();
                foreach (string one in line.Split(';'))
                {
                    var w = one.Split(',').Select(x => double.Parse(x, System.Globalization.CultureInfo.InvariantCulture)).ToArray(); ps.Append($"== {one}\n");
                    float2 p0 = FloatingOrigin.ToWorldXZ(Proj.ToUtm(new LatLon(w[0], w[1]))), p1 = FloatingOrigin.ToWorldXZ(Proj.ToUtm(new LatLon(w[2], w[3]))); int n = (int)math.ceil(math.distance(p0, p1));
                    for (int k = 0; k <= n; k++)
                    {
                        var q = math.lerp(p0, p1, (float)k / n); ps.Append(FormattableString.Invariant($"{k} m {LL(q)}"));
                        if (graph != null && graph.Nearest(FloatingOrigin.ToUtm(q), 16, RoadLayer.Ground, out var h)) ps.Append(FormattableString.Invariant($" | way {h.Id} {graph.KindOf(h.Id)} {h.Distance:0.0} of {h.Half:0.0} m, y {h.RoadY:0.00}"));
                        ps.Append(FormattableString.Invariant($" | ground {world.CarvedHeightAt(FloatingOrigin.ToUtm(q)):0.00} | car {world.HeightAt(q):0.00}\n"));
                        foreach (var pt in (System.Collections.IEnumerable)Field(graph, "patchTiles")) foreach (var jp in (JunctionPatch[])Field(pt, "Patches")) if (PatchY(jp, FloatingOrigin.ToUtm(q), out float py)) ps.Append(FormattableString.Invariant($"      patch y {py:0.00} of tile {Field(pt, "Key")} at {jp.At.x:0.0},{jp.At.y:0.0} {(jp.Road ? "road-overlap " : "")}{(jp.Area ? "area " : "")}{(jp.NoCars ? "no-cars " : "")}triangles {jp.Tri.Length / 3}\n"));
                        if (!square.TryGetValue(((int)math.floor(q.x / 4), (int)math.floor(q.y / 4)), out var l)) continue;
                        foreach (int i in l)
                        {
                            var r = tris[i]; float area = Cross(r.B.xz - r.A.xz, r.C.xz - r.A.xz), wb = Cross(q - r.A.xz, r.C.xz - r.A.xz) / area, wc = Cross(r.B.xz - r.A.xz, q - r.A.xz) / area, wa = 1 - wb - wc;
                            if (wb < 0 || wc < 0 || wa < 0) continue;
                            var u = r.Ua * wa + r.Ub * wb + r.Uc * wc; var mo = r.Ma * wa + r.Mb * wb + r.Mc * wc;
                            ps.Append(FormattableString.Invariant($"      y {r.A.y * wa + r.B.y * wb + r.C.y * wc:0.00} {(r.Poly ? "polygon" : "ribbon")} tag {r.Tag:0.0} half {r.Half:0.0} layer {r.Layer:0} {(r.Paved ? "paved" : "GRAVEL")} code {r.Code} past edge {(r.Poly ? -u.x : math.abs(u.x - 0.5f) * 2 * r.Half - r.Half):0.00} cover {r.Ca * wa + r.Cb * wb + r.Cc * wc:0.00} mouth {mo.x:0.0} {mo.y:0.0}\n"));
                        }
                    }
                }
                File.WriteAllText(Path.Combine(outDir, "probe.txt"), ps.ToString());
            }
            float m2 = BandStep * BandStep;
            var sb = new StringBuilder(FormattableString.Invariant($"shoulder on a paved carriageway: {bad * m2:0} m2 ({across * m2:0} with no road drawn under it) in {spots.Keys.Select(k => (k.Item1, k.Item2)).Distinct().Count()} places, of {road * m2:0} m2 of road surface within {BandR:0} m; paved junction polygons without a measure inside {flat * m2:0} m2 (drawn as one ragged edge before 2026-12-27)\n"));
            foreach (var s in spots.OrderByDescending(s => s.Value.n).Take(60)) sb.Append(FormattableString.Invariant($"  {s.Value.n * m2:0.0} m2 at {LL(s.Value.at)} {s.Key.Item3}\n"));
            File.WriteAllText(Path.Combine(outDir, "bands.txt"), sb.ToString());
            Debug.Log("PreviewShots " + sb.ToString().Split('\n')[0]);
        }
    }
}
