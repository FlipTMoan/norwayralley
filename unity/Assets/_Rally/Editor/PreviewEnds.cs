using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Rally.Core;
using Rally.Gameplay;
using Rally.Geo;
using Rally.Presentation;
using Rally.Roads;
using Rally.World;
using Unity.Mathematics;
using UnityEngine;

namespace Rally.Editor
{
    /// <summary>
    /// <c>-previewEnds [N]</c> (2026-12-26, owner: "at en of road make sure we dont see underneath rendered planes"): every open edge of the drawn roads, car parks and paths (an edge with one
    /// triangle) of the loaded tiles. An edge stands open where the drawn ground 5 cm outside it lies more than 2 cm lower and no other drawn surface goes on there. Counted per road end (an
    /// open edge within the road's band of an end of a run) and, apart, along the sides. DIR/ends.txt: the numbers, the worst places. Then N ends (10) are shot from beyond, low down and
    /// from the side: the steepest, the others spread over the kinds. <c>-previewEndsOpen</c>: the ends as before (A/B).
    /// </summary>
    public static partial class PreviewShots
    {
        static bool endSurvey;
        static int endShots = 10;
        const float EndSurveyM = 600f;   // a town within 1200 m takes a quarter of an hour

        static void EndSurveyArgs(string[] args)
        {
            endSurvey = Array.IndexOf(args, "-previewEnds") >= 0;
            if (Array.IndexOf(args, "-previewThinOff") >= 0) RibbonMesh.ThinStations = false;
            if (Array.IndexOf(args, "-previewThroughOn") >= 0) RibbonMesh.KeepThrough = true;   // A/B: a crossing's surface follows the through road (off in the game)
            RibbonMesh.CloseEnds = Array.IndexOf(args, "-previewEndsOpen") < 0;
            if (!endSurvey) return;
            if (int.TryParse(Arg(args, "-previewEnds"), out int n)) endShots = n;
            RibbonMesh.EndsRecord = new List<(long, double2, double2, float, bool)>();
        }

        static float Cross(float2 a, float2 b) => a.x * b.y - a.y * b.x;

        static void EndReport(CameraRig rig)
        {
            var watch = System.Diagnostics.Stopwatch.StartNew();
            var ends = new List<(long way, double2 at, double2 outward, float half, bool round)>();
            var seen = new HashSet<(long, long, long)>();
            foreach (var e in RibbonMesh.EndsRecord) if (seen.Add((e.way, (long)math.round(e.at.x * 10), (long)math.round(e.at.y * 10)))) ends.Add(e);   // a tile built twice
            ends.RemoveAll(e => math.length(FloatingOrigin.ToWorldXZ(new Utm33(e.at.x, e.at.y))) > EndSurveyM);
            const double cell = 16;
            var near = new Dictionary<(int, int), List<int>>();
            for (int i = 0; i < ends.Count; i++) { var k = ((int)math.floor(ends[i].at.x / cell), (int)math.floor(ends[i].at.y / cell)); if (!near.TryGetValue(k, out var l)) near[k] = l = new List<int>(); l.Add(i); }
            var gapAt = new float[ends.Count]; var edgeAt = new string[ends.Count];
            long verts = 0, tris = 0, edges = 0; int side = 0, deck = 0; float sideWorst = 0;
            var sides = new List<(float gap, double2 p, string tag)>();
            int rims = 0, slits = 0; var slitAt = new List<(float gap, double2 p)>();   // the shoulder's edge, and where its ragged rim stands over lower ground: one sees between it and the skirt
            // The drawn roads as probes: their triangles by 4 m squares (colliders of a town's meshes take a quarter of an hour to make).
            var tops = new List<(float3 a, float3 b, float3 c)>(); var square = new Dictionary<(int, int), List<int>>();
            foreach (var mf in UnityEngine.Object.FindObjectsByType<MeshFilter>(FindObjectsSortMode.None))
            {
                if (!mf.name.StartsWith("Ribbon") || mf.sharedMesh == null) continue;
                var m = mf.sharedMesh; var v = m.vertices; float3 o = mf.transform.position; var t = m.triangles;
                for (int i = 0; i < t.Length; i += 3)
                {
                    float3 a = (float3)v[t[i]] + o, b = (float3)v[t[i + 1]] + o, c = (float3)v[t[i + 2]] + o;
                    float2 lo = math.min(a.xz, math.min(b.xz, c.xz)), hi = math.max(a.xz, math.max(b.xz, c.xz));
                    if (math.lengthsq(a.xz) > (EndSurveyM + 50) * (EndSurveyM + 50) || math.abs(Cross(b.xz - a.xz, c.xz - a.xz)) < 1e-6f) continue;
                    int n = tops.Count; tops.Add((a, b, c));
                    for (int x = (int)math.floor(lo.x / 4); x <= (int)math.floor(hi.x / 4); x++) for (int y = (int)math.floor(lo.y / 4); y <= (int)math.floor(hi.y / 4); y++)
                    { if (!square.TryGetValue((x, y), out var l)) square[(x, y)] = l = new List<int>(); l.Add(n); }
                }
            }
            bool Drawn(float2 q, float top, float below)
            {
                if (!square.TryGetValue(((int)math.floor(q.x / 4), (int)math.floor(q.y / 4)), out var l)) return false;
                foreach (int i in l)
                {
                    var (a, b, c) = tops[i]; float area = Cross(b.xz - a.xz, c.xz - a.xz);
                    float wb = Cross(q - a.xz, c.xz - a.xz) / area, wc = Cross(b.xz - a.xz, q - a.xz) / area;
                    if (wb < 0 || wc < 0 || wb + wc > 1) continue;
                    float y = a.y + wb * (b.y - a.y) + wc * (c.y - a.y);
                    if (y <= top && y >= below) return true;
                }
                return false;
            }
            float TopAt(float2 q, float top, float below)
            {
                float best = float.NaN; if (!square.TryGetValue(((int)math.floor(q.x / 4), (int)math.floor(q.y / 4)), out var l)) return best;
                foreach (int i in l)
                {
                    var (a, b, c) = tops[i]; float area = Cross(b.xz - a.xz, c.xz - a.xz), wb = Cross(q - a.xz, c.xz - a.xz) / area, wc = Cross(b.xz - a.xz, q - a.xz) / area;
                    if (wb < 0 || wc < 0 || wb + wc > 1) continue;
                    float y = a.y + wb * (b.y - a.y) + wc * (c.y - a.y); if (y <= top && y >= below && !(y <= best)) best = y;
                }
                return best;
            }
            // Steps across a road: the surface 20 cm before a cut end against the one 20 cm past it.
            var steps = new List<(float step, int i)>();
            for (int i = 0; i < ends.Count; i++)
            {
                if (ends[i].round) continue;
                var at = FloatingOrigin.ToWorldXZ(new Utm33(ends[i].at.x, ends[i].at.y)); var d = (float2)ends[i].outward; float road = float.NaN;
                if ((world.Roads as RoadGraph)?.Nearest(new Utm33(ends[i].at.x, ends[i].at.y), 16, RoadLayer.Any, out var h) == true) road = h.RoadY;
                float here = TopAt(at - d * 0.2f, road + 1.5f, road - 1.5f), past = TopAt(at + d * 0.2f, here + 1.2f, here - 1.2f);
                if (!float.IsNaN(here) && !float.IsNaN(past) && math.abs(past - here) > 0.05f) steps.Add((past - here, i));
            }
            Debug.Log(FormattableString.Invariant($"PreviewShots {tops.Count} road triangles sorted after {watch.Elapsed.TotalSeconds:0} s"));
            foreach (var mf in UnityEngine.Object.FindObjectsByType<MeshFilter>(FindObjectsSortMode.None))
            {
                if (!mf.name.StartsWith("Ribbon") || mf.sharedMesh == null) continue;
                if (mf.GetComponent<Renderer>().bounds.SqrDistance(new Vector3(0, mf.GetComponent<Renderer>().bounds.center.y, 0)) > EndSurveyM * EndSurveyM) continue;   // the tiles round the start
                var m = mf.sharedMesh; var v = m.vertices; var uv3 = new List<Vector2>(); m.GetUVs(3, uv3); var o = mf.transform.position;
                verts += v.Length;
                var uv0 = m.uv; var uv1 = new List<Vector2>(); m.GetUVs(1, uv1);
                for (int i = 0; i < v.Length; i++)
                {
                    float half = uv1[i].x % 16; int code = (int)(uv1[i].x / 16);
                    if (uv1[i].y != 0 || (code & RoadMarkings.KerbBit) != 0 || uv3[i].y > 0 || math.abs(math.abs(uv0[i].x - 0.5f) * 2 * half - half - RoadConstants.ShoulderOf(half)) > 0.02f) continue;
                    var w = v[i] + o; var out2 = math.normalizesafe(((float3)w).xz - (i + 1 < v.Length && uv0[i].x < 0 ? ((float3)(v[i + 1] + o)).xz : ((float3)(v[i - 1] + o)).xz));
                    if (math.lengthsq(((float3)w).xz) > EndSurveyM * EndSurveyM) continue;
                    rims++;
                    var u = FloatingOrigin.ToUtm(((float3)w).xz + out2 * 0.1f); float lower = w.y - world.CarvedHeightAt(u);
                    if (lower < 0.15f || Shader.GetGlobalFloat("_RoadRim") > 0.6f || math.length(((float3)w).xz) > 100f) continue;
                    slits++; slitAt.Add((lower, new double2(u.E, u.N)));
                }
                var ids = new Dictionary<(int, int, int), int>(v.Length); var id = new int[v.Length];
                for (int i = 0; i < v.Length; i++) { var k = ((int)math.round(v[i].x * 200), (int)math.round(v[i].y * 200), (int)math.round(v[i].z * 200)); if (!ids.TryGetValue(k, out id[i])) ids[k] = id[i] = ids.Count; }
                var once = new Dictionary<long, (int n, int a, int b, int c)>(LongKeys.Comparer);
                for (int s = 0; s < m.subMeshCount; s++)
                {
                    var t = m.GetTriangles(s); tris += t.Length / 3;
                    for (int i = 0; i < t.Length; i += 3)
                        for (int k = 0; k < 3; k++)
                        {
                            int a = t[i + k], b = t[i + (k + 1) % 3], c = t[i + (k + 2) % 3]; if (id[a] == id[b]) continue;
                            long key = id[a] < id[b] ? ((long)id[a] << 32) | (uint)id[b] : ((long)id[b] << 32) | (uint)id[a];
                            once[key] = once.TryGetValue(key, out var e) ? (e.n + 1, e.a, e.b, e.c) : (1, a, b, c);
                        }
                }
                foreach (var e in once.Values)
                {
                    if (e.n != 1) continue;
                    edges++;
                    Vector3 pa = v[e.a] + o, pb = v[e.b] + o, pc = v[e.c] + o;
                    var ab = math.normalizesafe(((float3)(pb - pa)).xz); var outw = new float2(ab.y, -ab.x);
                    if (math.dot(outw, ((float3)(pc - pa)).xz) > 0) outw = -outw;
                    float gap = 0; float2 at = default; float y = 0;
                    if (math.lengthsq(((float3)pa).xz) > EndSurveyM * EndSurveyM) continue;
                    foreach (float f in new[] { 0.15f, 0.5f, 0.85f })
                    {
                        var p = Vector3.Lerp(pa, pb, f); var q = ((float3)p).xz + outw * 0.05f;
                        float ground = world.CarvedHeightAt(FloatingOrigin.ToUtm(q)), g = p.y - ground;
                        if (g <= 0.02f || g <= gap) continue;
                        if (Drawn(q, p.y + 0.3f, p.y - 0.05f)) continue;   // another surface goes on there (at most 5 cm lower)
                        gap = g; at = q; y = p.y;
                    }
                    if (gap <= 0) continue;
                    var u = FloatingOrigin.ToUtm(at); var up = new double2(u.E, u.N);
                    if ((world.Roads as RoadGraph)?.Nearest(u, 16, RoadLayer.Deck, out var over) == true && over.Distance < RoadConstants.DeckHalf(over.Half) + 1.5) { deck++; continue; }   // a bridge: its slab and beams are drawn under the edge
                    int best = -1; double bd = double.MaxValue; int cx = (int)math.floor(up.x / cell), cy = (int)math.floor(up.y / cell);
                    for (int dx = -1; dx <= 1; dx++) for (int dy = -1; dy <= 1; dy++)
                        if (near.TryGetValue((cx + dx, cy + dy), out var l)) foreach (int i in l) { double d = math.distance(ends[i].at, up); if (d < RoadConstants.FlatHalf(ends[i].half) + (ends[i].round ? RibbonMesh.EndRamp + 1.2 : 0.7) && d < bd && math.dot(up - ends[i].at, ends[i].outward) > -0.6) { bd = d; best = i; } }
                    string Tag(int i) => uv3.Count > 0 ? uv3[i].y.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) : "";
                    string Along(Vector3 w) { var d = ((float3)w).xz - FloatingOrigin.ToWorldXZ(new Utm33(ends[best].at.x, ends[best].at.y)); var e2 = (float2)ends[best].outward; return FormattableString.Invariant($"({math.dot(d, e2):0.00} out {Cross(e2, d):0.00} left {w.y - world.CarvedHeightAt(FloatingOrigin.ToUtm(((float3)w).xz)):0.00} up)"); }
                    if (best >= 0) { if (gap > gapAt[best]) { gapAt[best] = gap; edgeAt[best] = $"{Along(pa)} {Along(pb)} third {Along(pc)} tags {Tag(e.a)} {Tag(e.b)} {Tag(e.c)}"; } }
                    else { side++; sideWorst = math.max(sideWorst, gap); sides.Add((gap, up, Tag(e.a) + Why(at, y, pa, pb, pc))); }
                }
            }
            // What the ground is there: natural and carved, how steep the face is, the nearest road and its distance.
            string Why(float2 q, float y, Vector3 a, Vector3 b, Vector3 c)
            {
                var u = FloatingOrigin.ToUtm(q); var n = Vector3.Cross(b - a, c - a).normalized; string by = "";
                if ((world.Roads as RoadGraph)?.Nearest(u, 30, out var h) == true) by = FormattableString.Invariant($", nearest way {h.Id} {h.Distance:0.0} m off, its road {y - h.RoadY:0.0} m under");
                return FormattableString.Invariant($", natural ground {y - world.BaseHeightAt(u):0.0} m under, carved {y - world.CarvedHeightAt(u):0.0}, face {math.abs(n.y):0.00}{by}");
            }
            string LL(double2 p) { var ll = Proj.ToLatLon(new Utm33(p.x, p.y)); return FormattableString.Invariant($"{ll.Lat:0.00000},{ll.Lon:0.00000}"); }
            int blind = ends.Count(e => e.round), open = gapAt.Count(g => g > 0.02f), openBlind = 0;
            for (int i = 0; i < ends.Count; i++) if (ends[i].round && gapAt[i] > 0.02f) openBlind++;
            var sb = new StringBuilder();
            sb.Append(FormattableString.Invariant($"ends: {ends.Count} ({blind} blind), open over 2 cm: {open} ({openBlind} blind); open edges elsewhere (sides, junctions, car parks, paths): {side} of {edges}, worst {sideWorst:0.00} m; on bridges {deck}; shoulder edges {rims}, with a gap to the skirt {slits}; ribbons {verts} vertices {tris} triangles; closed {(RibbonMesh.CloseEnds ? "yes" : "no")}\n"));
            sb.Append(FormattableString.Invariant($"steps over 5 cm across a road at a cut end: {steps.Count}, worst {(steps.Count == 0 ? 0 : steps.Max(s => math.abs(s.step))):0.00} m\n"));
            foreach (var s in steps.OrderByDescending(s => math.abs(s.step)).Take(30)) sb.Append(FormattableString.Invariant($"  step {s.step:0.00} m at {LL(ends[s.i].at)} way {ends[s.i].way} {(world.Roads as RoadGraph)?.KindOf(ends[s.i].way)} half {ends[s.i].half:0.0}\n"));
            foreach (int i in Enumerable.Range(0, ends.Count).Where(i => gapAt[i] > 0.02f).OrderByDescending(i => gapAt[i]).Take(60))
                sb.Append(FormattableString.Invariant($"  end {gapAt[i]:0.00} m at {LL(ends[i].at)} way {ends[i].way} {(world.Roads as RoadGraph)?.KindOf(ends[i].way)} half {ends[i].half:0.0} {(ends[i].round ? "blind" : "cut")} edge {edgeAt[i]}\n"));
            foreach (var s in sides.OrderByDescending(s => s.gap).Take(40)) sb.Append(FormattableString.Invariant($"  edge {s.gap:0.00} m at {LL(s.p)} tag {s.tag}\n"));
            foreach (var s in slitAt.OrderByDescending(s => s.gap).Take(20)) sb.Append(FormattableString.Invariant($"  rim {s.gap:0.00} m over the ground at {LL(s.p)}\n"));
            File.WriteAllText(Path.Combine(outDir, "ends.txt"), sb.ToString());
            Debug.Log(FormattableString.Invariant($"PreviewShots survey {watch.Elapsed.TotalSeconds:0} s"));
            Debug.Log("PreviewShots " + sb.ToString().Split('\n')[0]);

            BandReport();   // PreviewBands.cs
            // A graphics chip that cannot blend 32-bit float textures (no OES_texture_float_linear) reads the ground's heights at the nearest 8 m point: imitated.
            if (Array.IndexOf(Environment.GetCommandLineArgs(), "-previewPointHeights") >= 0) { Rally.Core.GpuCaps.BlendsFloat = Array.IndexOf(Environment.GetCommandLineArgs(), "-previewByHand") < 0; Shader.SetGlobalFloat("_HeightsByHand", Rally.Core.GpuCaps.BlendsFloat ? 0 : 1); world.CoarseAtlas.Heights.filterMode = FilterMode.Point; world.FineAtlas.Heights.filterMode = FilterMode.Point; }

            // The pictures: the ground 8 m past the end against the end's own height says how steep it is there.
            var list = new List<(int i, float fall)>();
            for (int i = 0; i < ends.Count; i++)
            {
                if (!ends[i].round) continue;
                var e = ends[i]; var past = e.at + e.outward * 9;
                float a = world.CarvedHeightAt(new Utm33(e.at.x, e.at.y)), b = world.CarvedHeightAt(new Utm33(past.x, past.y));
                if (!float.IsNaN(a) && !float.IsNaN(b) && math.distance(FloatingOrigin.ToWorldXZ(new Utm33(e.at.x, e.at.y)), ((float3)cam.transform.position).xz) < 900) list.Add((i, a - b));
            }
            var pick = list.OrderByDescending(x => x.fall).Take(endShots / 2).ToList();
            var rest = list.Where(x => !pick.Contains(x)).OrderBy(x => math.hash(new int2(x.i, 7))).Take(endShots - pick.Count);
            var chosen = pick.Concat(rest).ToList();
            foreach (string season in new[] { "", "winter_" })
            {
            int n = 0;
            if (season != "") for (int w = 0; w < 16; w++) { bool set = w == 0; shots.Enqueue(("skip", () => { if (set) game.Sky.Choose(TimeChoice.Parse("2027-01-20T12:00").Value); if (rig != null) rig.enabled = false; })); }
            foreach (var (i, fall) in chosen)
            {
                var e = ends[i]; int k = n++;
                var at = FloatingOrigin.ToWorldXZ(new Utm33(e.at.x, e.at.y)); var dir = (float2)e.outward; var sd = new float2(dir.y, -dir.x);
                Debug.Log(FormattableString.Invariant($"PreviewShots end {k}: {LL(e.at)} way {e.way} {(world.Roads as RoadGraph)?.KindOf(e.way)} half {e.half:0.0} the ground falls {fall:0.0} m in 9 m"));
                void Shot(string name, float2 from, float up, bool plants = false)
                {
                    void Pose() { foreach (var go in UnityEngine.Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Exclude, FindObjectsSortMode.None)) if (go.name.StartsWith("Verge ")) go.enabled = plants; Look(from, up, at, 0.1f); }
                    for (int w = 0; w < 4; w++) shots.Enqueue(("skip", () => { if (rig != null) rig.enabled = false; Pose(); }));
                    shots.Enqueue(($"22_{season}end{k:00}_{name}", Pose));
                }
                Shot("beyond", at + dir * (e.half + 7f) + sd * 1.5f, 0.45f);
                Shot("side", at + dir * 2f + sd * (e.half + 5.5f), 0.7f);
                Shot("along", at - dir * 9f, 1.4f, true);   // the only one with the roadside's plants: they hide the end from low down
            }
            }
            if (roadLookSpec != null) RoadLookShots(rig);   // PreviewRoadLook.cs, in the same start
        }
    }
}
