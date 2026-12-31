using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using Rally.Core;
using Rally.Gameplay;
using Rally.Roads;
using Rally.Vehicle;
using Rally.World;
using Unity.Mathematics;
using UnityEngine;

namespace Rally.Editor
{
    /// <summary>
    /// <c>-previewTyres</c> (owner 2026-12-12: "some places the tyres seem to go through the asphalt"): does the car's ground
    /// (<see cref="TileWorld.HeightAt"/>, what the wheels stand on) lie on the drawn road? Once the overlays are in, every drivable way of
    /// the loaded tiles is walked every 1 m at seven lateral offsets (both wheel tracks of each lane, the centre, the shoulders) and
    /// every junction / car-park polygon triangle is sampled; at each point the top drawn road surface (raycast on probe colliders of
    /// the ribbon meshes, from 1.5 m over the car's ground) is compared with the car's ground there. <b>sink</b> = drawn − ground:
    /// how far a tyre standing on the ground would be inside the drawn asphalt. Rows are classed by what answered the ground
    /// (tunnel, deck, patch, own road, another road). Writes DIR/tyres.txt (stats and the worst places) and DIR/tyres.csv (every
    /// point over 2 cm), then shoots the worst places with the car standing on them (19_tyre_*), each with its four tyre gaps logged.
    /// With <c>-previewDrive S</c> the drive also logs the car's own tyres every frame: the lowest point of each drawn tyre against
    /// the drawn road under it (<c>tyre gap</c>; negative = inside the asphalt), summarised as <c>PreviewShots tyres drive:</c>.
    /// </summary>
    public static partial class PreviewShots
    {
        static bool tyreSurvey;
        static long tyreCalls0 = -1; static int tyreFrame0;
        const int TyreLayer = 31;

        /// <summary>Probe colliders (a child per ribbon on <see cref="TyreLayer"/>) for every ribbon that has none yet; the ribbon keeps its layer.</summary>
        static void TyreColliders()
        {
            var ribbonGos = (Dictionary<TileKey, GameObject>)typeof(GameController).GetField("ribbons", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(game);
            foreach (var go in ribbonGos.Values)
            {
                if (go == null || go.transform.Find("TyreProbe") != null) continue;
                var mf = go.GetComponent<MeshFilter>();
                if (mf == null || mf.sharedMesh == null) continue;
                var probe = new GameObject("TyreProbe") { layer = TyreLayer };
                probe.transform.SetParent(go.transform, false);
                probe.AddComponent<MeshCollider>().sharedMesh = mf.sharedMesh;
            }
            Physics.SyncTransforms();
        }

        /// <summary>The top drawn road surface at a world xz between <paramref name="below"/> and <paramref name="top"/> (NaN: none).</summary>
        static float DrawnRoadY(float2 xz, float top, float below) => DrawnRoadY(xz, top, below, out _);

        /// <summary>As above, and what was hit: the ribbon mesh's UV3.y there (RibbonMesh: 9 area / path, 7 union, 8 overlay, 0 a piece, else a ribbon's cover).
        /// A ribbon's shoulder lying on another carriageway is not drawn (Rally/Road EdgeKeep: cover &gt; 0 past the carriageway): the ray goes on under it.</summary>
        static float DrawnRoadY(float2 xz, float top, float below, out string tag)
        {
            tag = "";
            var origin = new Vector3(xz.x, top, xz.y);
            for (int guard = 0; guard < 4; guard++)
            {
                if (!Physics.Raycast(origin, Vector3.down, out var hit, top - below, 1 << TyreLayer, QueryTriggerInteraction.Collide)) return float.NaN;
                var mc = hit.collider as MeshCollider;
                var m = mc != null ? mc.sharedMesh : null;
                if (m == null || hit.triangleIndex < 0) { lastDrawnHit = hit; return hit.point.y; }
                if (!meshUv.TryGetValue(m, out var uvs)) { meshUv[m] = uvs = (RoadVertex.UVs(m, 0), RoadVertex.UVs(m, 1), RoadVertex.UVs(m, 3), m.triangles); }
                var bc = hit.barycentricCoordinate; int t = hit.triangleIndex * 3;
                int a = uvs.tri[t], b = uvs.tri[t + 1], c = uvs.tri[t + 2];
                float Lerp(Vector2[] arr, bool y) => arr.Length == 0 ? 0 : (y ? arr[a].y * bc.x + arr[b].y * bc.y + arr[c].y * bc.z : arr[a].x * bc.x + arr[b].x * bc.y + arr[c].x * bc.z);
                float cover = Lerp(uvs.uv3, true), ux = Lerp(uvs.uv0, false);
                float tagv = uvs.uv3.Length > 0 ? uvs.uv3[a].y : 0;
                bool ribbon = math.abs(tagv - 9) > 0.01f && math.abs(tagv - 7) > 0.01f && math.abs(tagv - 8) > 0.01f && tagv != 0f;
                tag = !ribbon ? (math.abs(tagv - 9) < 0.01f ? "area" : math.abs(tagv - 7) < 0.01f ? "union" : math.abs(tagv - 8) < 0.01f ? "overlay" : "piece") : (ux < 0 || ux > 1 ? "shoulder" : "ribbon");
                float x1 = uvs.uv1.Length > 0 ? uvs.uv1[a].x : 0, half = x1 - 16 * math.floor(x1 / 16 + 1e-4f);
                lastDrawnPast = uvs.uv1.Length > 0 && uvs.uv1[a].y < 0 ? -ux : math.abs(ux - 0.5f) * 2 * half - half;   // metres past the carriageway's edge
                if (lastDrawnPast > RoadConstants.ShoulderOf(half) + 0.02f) tag = "skirt";
                // A ribbon shoulder over another carriageway: clipped by the shader, look under it.
                if (ribbon && (ux < 0 || ux > 1) && cover > 0) { origin = hit.point + Vector3.down * 0.002f; top = origin.y; continue; }
                lastDrawnHit = hit;
                return hit.point.y;
            }
            return float.NaN;
        }

        static RaycastHit lastDrawnHit;
        static float lastDrawnPast;
        static readonly Dictionary<Mesh, (Vector2[] uv0, Vector2[] uv1, Vector2[] uv3, int[] tri)> meshUv = new Dictionary<Mesh, (Vector2[], Vector2[], Vector2[], int[])>();

        /// <summary>What answers <see cref="TileWorld.HeightAt"/> at a point (the order of its branches).</summary>
        static string GroundSource(Utm33 p, long way)
        {
            var xz = FloatingOrigin.ToWorldXZ(p);
            if (world.TunnelAt(xz, out _)) return "tunnel";
            var roads = world.Roads;
            if (roads.BridgeSegmentCount > 0 && roads.Nearest(p, 16, RoadLayer.Deck, out var b) && b.Distance <= RoadConstants.DeckHalf(b.Half)
                && (float.IsNaN(world.ReferenceY) || world.ReferenceY >= RoadConstants.DeckTop(b.RoadY) - RoadConstants.DeckCatch)) return "deck";
            if (roads is IJunctionSurfaces js && js.JunctionSurfaceAt(p, out _, out _)) return "patch";
            if (roads.Nearest(p, 24, RoadLayer.Ground, out var q)) return q.Id == way ? "road" : "other";
            return "off";
        }

        sealed class TyreRow { public string Cls, Highway, Name; public long Way; public double2 P; public double2 Dir; public float F, Car, CarArea, CarNew, Drawn, RefY; public string Tag; public float Past; public float Sink => Drawn - Car; public float SinkArea => Drawn - CarArea; public float SinkNew => Drawn - CarNew; }

        static void TyreReport()
        {
            long calls = TileWorld.HeightCalls - tyreCalls0; int frames = Time.frameCount - tyreFrame0;
            TyreColliders();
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
            var middle = FloatingOrigin.ToUtm(((float3)UnityEngine.Object.FindAnyObjectByType<CarController>().transform.position).xz);
            bool Surveyed(double2 p)
            {
                if (math.cmax(math.abs(p - new double2(middle.E, middle.N))) > 1500) return false;   // 3 x 3 km round the start
                for (int dj = -1; dj <= 1; dj++)
                    for (int di = -1; di <= 1; di++)
                        if (!roads.HasTile(TileKey.At(TileKind.Coarse, new Utm33(p.x + di * 8, p.y + dj * 8)))) return false;
                return true;
            }
            var rows = new List<TyreRow>(); var laneSteps = new List<(float step, TyreRow at)>();
            int points = 0, noDrawn = 0;
            TyreRow Sample(double2 p, float refY, long way, string hw, string name, double2 dir, float f)
            {
                var xz = FloatingOrigin.ToWorldXZ(new Utm33(p.x, p.y));
                world.ReferenceY = refY;
                TileWorld.TopSurface = false;
                float car = world.HeightAt(xz);
                TileWorld.TopSurface = true; TileWorld.TopOverPieces = false;
                float carArea = world.HeightAt(xz);
                TileWorld.TopOverPieces = true;
                float carNew = world.HeightAt(xz);
                TileWorld.TopOverPieces = false;   // the game's setting
                string cls = GroundSource(new Utm33(p.x, p.y), way);
                world.ReferenceY = float.NaN;
                float drawn = DrawnRoadY(xz, math.max(car, carNew) + 1.5f, math.min(car, carNew) - 1.0f, out string tag);
                points++;
                if (float.IsNaN(drawn)) { noDrawn++; return null; }
                var r = new TyreRow { Cls = cls, Way = way, Highway = hw, Name = name, P = p, Dir = dir, F = f, Car = car, CarArea = carArea, CarNew = carNew, Drawn = drawn, RefY = refY, Tag = tag, Past = lastDrawnPast };
                rows.Add(r);
                return r;
            }
            float[] offsets = { -1.25f, -0.85f, -0.45f, 0f, 0.45f, 0.85f, 1.25f };   // × half; ±1.25 on the shoulder (clamped to it below)
            foreach (DictionaryEntry e in graded)
            {
                long id = (long)e.Key;
                if (!raw.TryGetValue(id, out var w)) continue;
                var spec = ProfileGrader.LaneSpecFor(w.Tags);
                if (spec == null) continue;
                float half = spec.Value.Half, sh = RoadConstants.ShoulderOf(half);
                var pts = (List<double2>)Field(e.Value, "Points");
                var hs = (double[])Field(e.Value, "Heights");
                var lastOff = new Dictionary<float, (float off, string tag, double2 p)>();
                string hw = w.Tags.TryGetValue("highway", out var h0) ? h0 : "", name = w.Tags.TryGetValue("name", out var nm) ? nm : "";
                for (int i = 0; i + 1 < pts.Count; i++)
                {
                    double L = math.distance(pts[i], pts[i + 1]);
                    if (L < 1e-3) continue;
                    var dir = (pts[i + 1] - pts[i]) / L; var nrm = new double2(-dir.y, dir.x);
                    for (double s = 0.5; s < L; s += 1.0)
                    {
                        double t = s / L;
                        var c = math.lerp(pts[i], pts[i + 1], t);
                        if (!Surveyed(c)) continue;
                        float y = (float)math.lerp(hs[i], hs[i + 1], t) + RoadConstants.RoadLift + RoadConstants.RoadRibbonLift + 0.3f;
                        foreach (var f in offsets)
                        {
                            double lat = math.abs(f) > 1f ? math.sign(f) * (half + 0.5 * sh) : f * half;
                            var row = Sample(c + nrm * lat, y, id, hw, name, dir, f);
                            // A step in a lane: the drawn road's height over the way's own grade jumps from one metre to the next, where the surface changes between the run and a junction's.
                            if (math.abs(f) > 1f) continue;
                            if (row == null) { lastOff.Remove(f); continue; }
                            float off = row.Drawn - y; bool junction = row.Tag == "piece" || row.Tag == "union" || row.Tag == "overlay";
                            if (lastOff.TryGetValue(f, out var was) && math.distance(was.p, row.P) < 2 && (was.tag == "ribbon") != (row.Tag == "ribbon") && (junction || was.tag == "piece" || was.tag == "union" || was.tag == "overlay") && math.abs(off - was.off) > 0.05f)
                                laneSteps.Add((math.abs(off - was.off), row));
                            lastOff[f] = (off, row.Tag, row.P);
                        }
                    }
                }
            }
            // Junction pieces: a point every half metre.
            var patches = (IDictionary)Field(roads, "patchesByTile");
            int patchTris = 0; var gridSeen = new HashSet<long>(LongKeys.Comparer);   // half metre squares, each once: an area, whatever the triangles
            foreach (DictionaryEntry e in patches)
                foreach (JunctionPatch jp in ((IEnumerable)e.Value).Cast<JunctionPatch>().Where(j => !j.Road))
                {
                    if (jp.Area) continue;   // car parks, paths and squares are no junction surface
                    for (int t = 0; t + 2 < jp.Tri.Length; t += 3)
                    {
                        double2 a = jp.TriP[jp.Tri[t]], b = jp.TriP[jp.Tri[t + 1]], c = jp.TriP[jp.Tri[t + 2]], ab = b - a, ac = c - a; double den = ab.x * ac.y - ab.y * ac.x;
                        if (math.abs(den) < 1e-9 || !Surveyed((a + b + c) / 3)) continue;
                        patchTris++;
                        float y = (jp.TriY[jp.Tri[t]] + jp.TriY[jp.Tri[t + 1]] + jp.TriY[jp.Tri[t + 2]]) / 3f + 0.3f;
                        double2 lo = math.min(a, math.min(b, c)), hi = math.max(a, math.max(b, c));
                        for (long gx = (long)math.ceil(lo.x * 2); gx <= hi.x * 2; gx++) for (long gy = (long)math.ceil(lo.y * 2); gy <= hi.y * 2; gy++)
                        {
                            var q = new double2(gx * 0.5, gy * 0.5); var d = q - a; double u = (d.x * ac.y - d.y * ac.x) / den, v = (ab.x * d.y - ab.y * d.x) / den;
                            if (u < 0 || v < 0 || u + v > 1 || !gridSeen.Add(((gx & 0x7fffffff) << 32) | (uint)gy)) continue;
                            Sample(q, y, 0, jp.Paved ? "patch-paved" : "patch-gravel", "", new double2(0, 1), float.NaN);
                        }
                    }
                }
            // Report.
            var inv = CultureInfo.InvariantCulture;
            var sb = new StringBuilder($"# {DateTime.UtcNow:yyyy-MM-dd HH:mm} UTC  {(live ? "live " + query : "fake")}\n");
            sb.Append(FormattableString.Invariant($"points {points}, drawn road found at {rows.Count} ({noDrawn} with no drawn road within -1.0..+1.5 m of the car's ground); patch triangles {patchTris}\n"));
            foreach (DictionaryEntry e in patches)
            {
                int tri = 0, corner = 0, all = 0; foreach (JunctionPatch jp in (IEnumerable)e.Value) { all += jp.Tri.Length / 3; if (jp.Road) { tri += jp.Tri.Length / 3; corner += jp.TriP.Length; } }
                if (tri > 0) sb.Append(FormattableString.Invariant($"overlaps handed to the car's ground, tile {e.Key}: {tri} triangles of {all}, {corner} corners, {(corner * 20 + tri * 12) / 1024} KB (without the cell index)\n"));
            }
            sb.Append("sink = drawn road - car's ground (m): + a tyre standing on the ground is inside the drawn asphalt, - it floats over it\n");
            float P(List<float> l, double q) { if (l.Count == 0) return 0; return l[math.min(l.Count - 1, (int)(q * l.Count))]; }
            foreach (var (cls, after) in new[] { "road", "other", "patch", "deck", "tunnel", "off", "all" }.SelectMany(c => new[] { (c, 0), (c, 1), (c, 2) }))
            {
                var l = rows.Where(r => cls == "all" || r.Cls == cls).Select(r => after == 2 ? r.SinkNew : after == 1 ? r.SinkArea : r.Sink).ToList();
                if (l.Count == 0) continue;
                l.Sort();
                int over2 = l.Count(v => v > 0.02f), over5 = l.Count(v => v > 0.05f), over10 = l.Count(v => v > 0.10f), under5 = l.Count(v => v < -0.05f);
                sb.Append(FormattableString.Invariant($"{cls,-6} {(after == 2 ? "top " : after == 1 ? "area" : "old ")} n {l.Count,8}  sink p50 {P(l, 0.5),6:0.000} p95 {P(l, 0.95),6:0.000} p99 {P(l, 0.99),6:0.000} p99.9 {P(l, 0.999),6:0.000} max {l[l.Count - 1],6:0.000}  >2cm {over2} >5cm {over5} >10cm {over10}  float>5cm {under5}\n"));
            }
            // The game's rule (area), the number that has to be 0: by what answers and what is drawn, then by way.
            var sunk = rows.Where(r => r.SinkArea > 0.05f).ToList();
            var onJunction = rows.Where(r => r.Way == 0).ToList();
            sb.Append(FormattableString.Invariant($"JUNCTION AREA (KeepThrough {RibbonMesh.KeepThrough}): {onJunction.Count * 0.25:0} m2, drawn over 5 cm above the car's ground {onJunction.Count(r => r.SinkArea > 0.05f) * 0.25:0} m2, over 20 cm {onJunction.Count(r => r.SinkArea > 0.2f) * 0.25:0} m2; triangles {patchTris}\n"));
            var drivenKinds = new HashSet<string> { "motorway", "trunk", "primary", "secondary", "tertiary", "motorway_link", "trunk_link", "primary_link", "secondary_link", "tertiary_link", "unclassified", "residential", "living_street" };
            var steps = laneSteps.Where(x => drivenKinds.Contains(x.at.Highway)).OrderByDescending(x => x.step).ToList(); var places = new List<TyreRow>();
            foreach (var x in steps) if (!places.Any(o => math.distance(o.P, x.at.P) < 8)) places.Add(x.at);
            sb.Append(FormattableString.Invariant($"LANE STEPS over 5 cm between a run and a junction surface, driven classes: {steps.Count} points in {places.Count} places, over 10 cm {steps.Count(x => x.step > 0.1f)}, over 20 cm {steps.Count(x => x.step > 0.2f)}\n"));
            foreach (var x in steps.Where(x => places.Contains(x.at)).Take(40)) { var ll = Proj.ToLatLon(new Utm33(x.at.P.x, x.at.P.y)); sb.Append(FormattableString.Invariant($"  lane step {x.step:0.00} m at {ll.Lat:0.000000},{ll.Lon:0.000000} way {x.at.Way} {x.at.Highway} {x.at.Name} f {x.at.F:0.00}\n")); }
            sb.Append(FormattableString.Invariant($"SUNK over 5 cm: {sunk.Count} of {rows.Count} points; along ways {sunk.Count(r => r.Way != 0)}, on polygons {sunk.Count(r => r.Way == 0)}; over 20 cm {sunk.Count(r => r.SinkArea > 0.2f)}\n"));
            foreach (var g in sunk.GroupBy(r => r.Cls + " under " + r.Tag).OrderByDescending(g => g.Count())) sb.Append(FormattableString.Invariant($"  sunk {g.Key,-22} {g.Count(),7}  worst {g.Max(r => r.SinkArea):0.00}\n"));
            foreach (var g in sunk.Where(r => r.Way != 0).GroupBy(r => r.Way).OrderByDescending(g => g.Max(r => r.SinkArea)).Take(40))
            {
                var w = g.OrderByDescending(r => r.SinkArea).First(); var ll = Proj.ToLatLon(new Utm33(w.P.x, w.P.y));
                sb.Append(FormattableString.Invariant($"  way {g.Key} {w.Highway} {w.Name}: {g.Count()} points, worst {w.SinkArea:0.00} m at {ll.Lat:0.000000},{ll.Lon:0.000000} f {w.F:0.00} {w.Cls} under {w.Tag}\n"));
            }
            // What was drawn above the car's ground (old rule), by kind of surface hit.
            foreach (var g in rows.Where(r => r.Sink > 0.02f).GroupBy(r => r.Cls + "/" + r.Tag).OrderByDescending(g => g.Count()))
                sb.Append(FormattableString.Invariant($"  sink>2cm {g.Key,-18} {g.Count(),8}  (area rule: {g.Count(r => r.SinkArea > 0.02f)}, top rule: {g.Count(r => r.SinkNew > 0.02f)}; floats >2cm area {g.Count(r => r.SinkArea < -0.02f)} top {g.Count(r => r.SinkNew < -0.02f)})\n"));
            sb.Append(FormattableString.Invariant($"  new floats >2cm (old within ±2 cm, the rule more than 2 cm over the drawn road): area rule {rows.Count(r => math.abs(r.Sink) <= 0.02f && r.SinkArea < -0.02f)}, top rule {rows.Count(r => math.abs(r.Sink) <= 0.02f && r.SinkNew < -0.02f)}; by class/tag (top rule):\n"));
            foreach (var g in rows.Where(r => math.abs(r.Sink) <= 0.02f && r.SinkNew < -0.02f).GroupBy(r => r.Cls + "/" + r.Tag).OrderByDescending(g => g.Count()))
                sb.Append(FormattableString.Invariant($"    {g.Key,-18} {g.Count(),8}\n"));
            // Cost of the rule: HeightAt on the sampled points, old vs area vs top (µs per call).
            {
                var pts = rows.Where((r, i) => i % math.max(1, rows.Count / 200000) == 0).Select(r => (FloatingOrigin.ToWorldXZ(new Utm33(r.P.x, r.P.y)), r.RefY)).ToList();
                double Time(bool top, bool pieces)
                {
                    TileWorld.TopSurface = top; TileWorld.TopOverPieces = pieces;
                    float sum = 0; var sw = System.Diagnostics.Stopwatch.StartNew();
                    for (int rep2 = 0; rep2 < 2; rep2++) foreach (var (xz, ry) in pts) { world.ReferenceY = ry; sum += world.HeightAt(xz); }
                    sw.Stop(); world.ReferenceY = float.NaN; TileWorld.TopSurface = true; TileWorld.TopOverPieces = false;
                    return sw.Elapsed.TotalMilliseconds * 1000.0 / (2.0 * pts.Count) + sum * 0;
                }
                Time(false, true);
                double tOld = Time(false, true), tArea = Time(true, false), tTop = Time(true, true), tOld2 = Time(false, true);
                sb.Append(FormattableString.Invariant($"  HeightAt cost on {pts.Count} road points: old {tOld:0.00} / {tOld2:0.00} µs, area rule {tArea:0.00} µs, top rule {tTop:0.00} µs per call; HeightAt calls per frame while the overlays streamed in: {(double)calls / math.max(1, frames):0} ({frames} frames)\n"));
            }
            // By lateral offset on the own road (is it the shoulder, a wheel track, the middle?).
            foreach (var f in offsets)
            {
                var l = rows.Where(r => r.Cls == "road" && r.F == f).Select(r => r.Sink).ToList();
                if (l.Count == 0) continue;
                l.Sort();
                sb.Append(FormattableString.Invariant($"  road f {f,5:0.00}: n {l.Count,7} p99 {P(l, 0.99):0.000} max {l[l.Count - 1]:0.000} >2cm {l.Count(v => v > 0.02f)}\n"));
            }
            // The worst places, one per 30 m: by the old rule, by the top-surface rule, and the top rule's floats.
            List<TyreRow> Worst(Func<TyreRow, float> key, int n)
            {
                var l = new List<TyreRow>();
                foreach (var r in rows.OrderByDescending(key))
                {
                    if (key(r) <= 0.02f || l.Count >= n) break;
                    if (l.Any(o => math.distance(o.P, r.P) < 30)) continue;
                    l.Add(r);
                }
                return l;
            }
            var worst = Worst(r => r.Sink, 30);
            void PrintList(string title, List<TyreRow> l)
            {
                sb.Append(title).Append(" (old area top cls tag lat,lon E N way highway name f car carTop drawn; the roads within 12 m: id class dist roadY):\n");
                foreach (var r in l)
                {
                    var ll = Proj.ToLatLon(new Utm33(r.P.x, r.P.y));
                    sb.Append(FormattableString.Invariant($"{r.Sink,6:0.000} {r.SinkArea,6:0.000} {r.SinkNew,6:0.000} {r.Cls,-6} {r.Tag,-8} {ll.Lat:0.000000},{ll.Lon:0.000000} {r.P.x:0.0} {r.P.y:0.0} way {r.Way} {r.Highway} \"{r.Name}\" f {r.F:0.00} car {r.Car:0.000} {r.CarNew:0.000} drawn {r.Drawn:0.000};"));
                    var u = new Utm33(r.P.x, r.P.y);
                    long excl = 0;
                    for (int k2 = 0; k2 < 3 && roads.Nearest(u, 12, RoadLayer.Ground, excl, out var q); k2++)
                    {
                        sb.Append(FormattableString.Invariant($" [{q.Id} {(raw.TryGetValue(q.Id, out var qw) ? qw.Kind : "?")} d {q.Distance:0.00} half {q.Half:0.00} y {q.RoadY + RoadConstants.RoadLift + RoadConstants.SurfaceLift((float)q.Distance, q.Half):0.000} bank {q.Bank:0.000}]"));
                        if (excl != 0) break;
                        excl = q.Id;
                    }
                    foreach (var layer in new[] { RoadLayer.Deck, RoadLayer.Tunnel })
                        if (roads.Nearest(u, 12, layer, out var q)) sb.Append(FormattableString.Invariant($" [{layer} {q.Id} d {q.Distance:0.00} y {q.RoadY + RoadConstants.RoadLift + RoadConstants.SurfaceLift((float)q.Distance, q.Half):0.000}]"));
                    if (roads is IJunctionSurfaces js && js.JunctionSurfaceAt(u, out float jy, out _)) sb.Append(FormattableString.Invariant($" [patch y {jy:0.000}]"));
                    sb.Append('\n');
                }
            }
            PrintList("worst places, old rule", worst);
            PrintList("worst places, top-surface rule", Worst(r => r.SinkNew, 20));
            PrintList("worst floats, area rule (car over the drawn road)", Worst(r => -r.SinkArea, 10));
            PrintList("worst floats, top-surface rule (car over the drawn road)", Worst(r => -r.SinkNew, 20));
            File.WriteAllText(Path.Combine(outDir, "tyres.txt"), sb.ToString());
            var overs = new Dictionary<string, (int n, float worst)>();
            // The road that is drawn over the car there: the near one whose own height fits.
            string Over(TyreRow r)
            {
                var u = new Utm33(r.P.x, r.P.y); long id = 0; string kind = "?"; float half = 0, dist = 0, best = 0.06f;
                void Try(RoadHit h) { float e = math.abs(h.RoadY + RoadConstants.RoadLift + RoadConstants.SurfaceLift((float)h.Distance, h.Half) - r.Drawn); if (h.Distance > h.Half + 2.5 || e > best) return; best = e; id = h.Id; kind = raw.TryGetValue(h.Id, out var w) ? w.Kind : "?"; half = h.Half; dist = (float)h.Distance; }
                foreach (var layer in new[] { RoadLayer.Ground, RoadLayer.Deck })
                    if (roads.Nearest(u, 20, layer, out var h1)) { Try(h1); if (roads.Nearest(u, 20, layer, h1.Id, out var h2)) Try(h2); }
                string key = $"{r.Cls} {(r.Way == 0 ? "patch" : r.Highway)} under {r.Tag} {kind}" + (id == r.Way && id != 0 ? " (itself)" : "");
                overs.TryGetValue(key, out var was); overs[key] = (was.n + 1, math.max(was.worst, r.SinkArea));
                return FormattableString.Invariant($"{id},{kind},{half:0.00},{dist:0.00},{lastPast(r):0.00}");
            }
            float lastPast(TyreRow r) => r.Past;
            var csv = new StringBuilder("cls,tag,way,highway,name,E,N,lat,lon,f,car,carTop,drawn,sink,sinkTop,over,overKind,overHalf,overD,past,carGame,sinkGame\n");   // car, sink: the rule before 12 Dec 2026; carTop: a switch that is off; carGame, sinkGame: what the game does
            foreach (var r in rows)
            {
                if (math.abs(r.Sink) <= 0.05f && math.abs(r.SinkNew) <= 0.05f && math.abs(r.SinkArea) <= 0.05f) continue;
                var ll = Proj.ToLatLon(new Utm33(r.P.x, r.P.y));
                csv.Append(string.Format(inv, "{0},{1},{2},{3},\"{4}\",{5:0.0},{6:0.0},{7:0.000000},{8:0.000000},{9:0.00},{10:0.000},{11:0.000},{12:0.000},{13:0.000},{14:0.000},{15},{16:0.000},{17:0.000}\n", r.Cls, r.Tag, r.Way, r.Highway, r.Name.Replace("\"", "'"), r.P.x, r.P.y, ll.Lat, ll.Lon, r.F, r.Car, r.CarNew, r.Drawn, r.Sink, r.SinkNew, Over(r), r.CarArea, r.SinkArea));
            }
            File.WriteAllText(Path.Combine(outDir, "tyres.csv"), csv.ToString());
            File.WriteAllText(Path.Combine(outDir, "tyres_over.txt"), string.Join("\n", overs.OrderByDescending(o => o.Value.n).Take(60).Select(o => FormattableString.Invariant($"{o.Value.n,7} worst {o.Value.worst:0.00}  {o.Key}"))));
            Debug.Log("PreviewShots tyres:\n" + sb);
            // Shots: the car standing on the worst places, seen low from the side at its wheels.
            var car = UnityEngine.Object.FindAnyObjectByType<CarController>();
            var rig = UnityEngine.Object.FindAnyObjectByType<Rally.Presentation.CameraRig>();
            int k = 0;
            // Shots at places of a typical defect (5–30 cm under the old rule; the deeper ones are mostly stacked structures), one per 200 m.
            var spots = new List<TyreRow>();
            var startCar = FloatingOrigin.ToUtm(((float3)UnityEngine.Object.FindAnyObjectByType<CarController>().transform.position).xz);
            bool Near(TyreRow w) => math.distance(w.P, new double2(startCar.E, startCar.N)) < 700;   // the world is drawn around the start
            foreach (var r in rows.Where(w => w.Sink > 0.05f && w.Sink < 0.3f && w.Way != 0 && Near(w)).OrderByDescending(w => w.Sink))
            {
                if (spots.Count >= 3) break;
                if (spots.Any(o => math.distance(o.P, r.P) < 200)) continue;
                spots.Add(r);
            }
            foreach (var r in rows.Where(w => w.Sink > 0.05f && w.Sink < 0.3f && w.Way == 0 && Near(w)).OrderByDescending(w => w.Sink))
            {
                if (spots.Count >= 5) break;
                if (spots.Any(o => math.distance(o.P, r.P) < 200)) continue;
                spots.Add(r);
            }
            foreach (var r in spots)
            {
                var at = FloatingOrigin.ToWorldXZ(new Utm33(r.P.x, r.P.y));
                var fwd = (float2)math.normalizesafe(r.Dir, new double2(0, 1));
                var side = new float2(fwd.y, -fwd.x);
                float yaw = math.atan2(fwd.x, fwd.y);
                // The car with its left front wheel on the point.
                var w = CarSim.WheelOffset(car.Spec, 0);
                var centre = at - fwd * w.y - side * w.x;
                int idx = k++;
                foreach (bool top in new[] { false, true })   // old rule, then the game's (TopOverPieces as set)
                {
                    string name = $"19_tyre_{idx:00}_{(top ? "top" : "old")}";
                    shots.Enqueue(($"skip_{name}_settle", () => { TileWorld.TopSurface = top; if (rig != null) rig.enabled = false; car.ResetTo(centre, yaw); }));
                    shots.Enqueue(($"skip_{name}_settle2", () => { }));
                    shots.Enqueue(($"{name}_side", () => { Look(at + side * 3.2f + fwd * 0.6f, 0.35f, at, 0.2f); var ll = Proj.ToLatLon(new Utm33(r.P.x, r.P.y)); Debug.Log(FormattableString.Invariant($"PreviewShots tyres: {name} at {ll.Lat:0.000000},{ll.Lon:0.000000} {r.Cls}/{r.Tag} {r.Sink:0.000} m sink (old rule), {r.SinkArea:0.000} (rule in the game): ") + TyreGaps(car)); }));
                    shots.Enqueue(($"{name}_chase", () => Look(centre - fwd * 6.5f, 1.4f, centre + fwd * 2f, 0.5f)));
                }
            }
        }

        /// <summary>The four drawn tyres' lowest points against the drawn road under them and the car's ground there ("gap" − = inside the asphalt).</summary>
        static string TyreGaps(CarController car)
        {
            var sb = new StringBuilder();
            for (int i = 0; i < 4; i++)
            {
                var g = TyreGap(car, i, out float ground);
                sb.Append(FormattableString.Invariant($" w{i} gap {g:0.000} (to ground {ground:0.000})"));
            }
            return sb.ToString();
        }

        /// <summary>One drawn tyre's lowest point (its biggest renderer's bounds) against the drawn road under it (NaN: no road there);
        /// <paramref name="toGround"/> the same against the car's ground.</summary>
        static float TyreGap(CarController car, int i, out float toGround)
        {
            toGround = float.NaN;
            var spin = car.WheelSpins != null && i < car.WheelSpins.Length && car.WheelSpins[i] != null ? car.WheelSpins[i] : car.WheelPivots[i];
            Renderer tyre = null;
            foreach (var r in spin.GetComponentsInChildren<Renderer>()) if (tyre == null || r.bounds.size.y > tyre.bounds.size.y) tyre = r;
            if (tyre == null) return float.NaN;
            var b = tyre.bounds;
            var xz = new float2(car.WheelPivots[i].position.x, car.WheelPivots[i].position.z);
            toGround = b.min.y - world.HeightAt(xz);
            float drawn = DrawnRoadY(xz, b.min.y + 0.6f, b.min.y - 0.6f);
            return float.IsNaN(drawn) ? float.NaN : b.min.y - drawn;
        }

        static readonly List<float> driveGaps = new List<float>(), driveGround = new List<float>();
        static readonly List<(float gap, float ground, Vector3 at, int wheel)> driveWorst = new List<(float, float, Vector3, int)>();
        static int driveFrames;

        /// <summary>-previewTyres with -previewDrive: every editor tick of the drive, the four tyres against the drawn road (on the road only).</summary>
        static void TyreDriveTick()
        {
            var car = UnityEngine.Object.FindAnyObjectByType<CarController>();
            if (car == null || !car.State.Grounded) return;
            if ((driveFrames++ & 31) == 0) TyreColliders();   // new ribbons stream in
            for (int i = 0; i < 4; i++)
            {
                float gap = TyreGap(car, i, out float ground);
                if (float.IsNaN(gap)) continue;
                driveGaps.Add(gap); driveGround.Add(ground);
                if (gap < -0.02f) driveWorst.Add((gap, ground, car.WheelPivots[i].position, i));
            }
        }

        static void TyreDriveReport()
        {
            if (driveGaps.Count == 0) { Debug.Log("PreviewShots tyres drive: no tyre over a drawn road"); return; }
            var g = new List<float>(driveGaps); g.Sort();
            var gr = new List<float>(driveGround); gr.Sort();
            float P(List<float> l, double q) => l[math.min(l.Count - 1, (int)(q * l.Count))];
            var sb = new StringBuilder(FormattableString.Invariant(
                $"PreviewShots tyres drive: {g.Count} tyre samples on drawn road; gap to drawn road min {g[0]:0.000} p0.1 {P(g, 0.001):0.000} p1 {P(g, 0.01):0.000} p50 {P(g, 0.5):0.000} p99 {P(g, 0.99):0.000}; under -2 cm {g.Count(v => v < -0.02f)}, -5 cm {g.Count(v => v < -0.05f)}; gap to the car's ground min {gr[0]:0.000} p50 {P(gr, 0.5):0.000}\n"));
            var taken = new List<Vector3>();
            foreach (var w in driveWorst.OrderBy(w => w.gap))
            {
                if (taken.Count >= 15) break;
                if (taken.Any(t => Vector3.Distance(t, w.at) < 30)) continue;
                taken.Add(w.at);
                var u = FloatingOrigin.ToUtm(new float2(w.at.x, w.at.z));
                var ll = Proj.ToLatLon(u);
                sb.Append(FormattableString.Invariant($"  {w.gap:0.000} (ground {w.ground:0.000}) wheel {w.wheel} at {ll.Lat:0.000000},{ll.Lon:0.000000} E {u.E:0.0} N {u.N:0.0}\n"));
            }
            File.WriteAllText(Path.Combine(outDir, "tyres_drive.txt"), sb.ToString());
            Debug.Log(sb.ToString());
        }
    }
}
