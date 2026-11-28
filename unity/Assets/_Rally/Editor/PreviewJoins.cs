using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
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
    /// The join survey (part of <c>-previewContinuity</c>): how the drawn ribbons and their painted lines meet, measured on the
    /// shown ribbon meshes themselves (an own triangle index, so two ribbons of one mesh that overlap are both seen).
    /// <list type="bullet">
    /// <item><b>joint</b>: two ways meeting end to end at an OSM node (and <b>border</b>: a way crossing a coarse tile border,
    /// where two tile meshes meet). Across ±1.5 m along the road at five offsets: ribbon <b>gap</b> (no ribbon) and
    /// <b>overlap</b> (two ribbon surfaces within 0.15 m of height); the <b>edge lines</b>' side offset (from the u coordinate,
    /// as Rally/Road paints them, 0.3 m either side); the <b>centre dashes</b> (a dash or a gap straddling the node of the wrong
    /// length); the <b>height step</b>; a <b>line type change</b> (markings on one side only) that the map does not make.</item>
    /// <item><b>mouth</b>: a way ending on a road that outranks it (a T-junction or a crossing arm). Along the side road's
    /// centre and edges from the node out 20 m: <b>gap</b> past the main road's edge, <b>overlap</b> of two surfaces (z-fight),
    /// the side road's own surface (and lines) inside the main road's edge line, and whether the main road's edge line is
    /// painted across the mouth.</item>
    /// </list>
    /// <item><b>junction</b> (2026-11-23): every node of two or more ways that is not two ways end to end. On a 0.5 m grid within
    /// <see cref="JunctionProbeR"/> of the node: <b>overlap area</b> (two surfaces within 0.15 m of each other) and <b>gap area</b>
    /// (no surface within the carriageway of a way at the node); its kind (Priority / Fallback and why) from the junction table the
    /// ribbon built (<c>RibbonMesh.JunctionsBuilt</c>, read by reflection, so an older build is surveyed too: kind "n/a").</item>
    /// <item><b>P2 markings and fillets</b> (2026-11-23): give-way lines present on the side arms that should have one (N302 §7.3), the
    /// centre line pattern of every two-lane way against its limit (N302 Table 5.2), the main road's edge line across each mouth (dashed /
    /// solid / broken), and the kerb radii drawn (RoadJunction.Radii). Read through the UV scheme of the build: UV1.x = half + 16 × code
    /// and mouth modes on UV2 (<c>RibbonMesh.MouthModeStep</c>) when it has them, else the old one (one 3/9 pattern, every mouth broken).</item>
    /// Writes DIR/joins.txt, DIR/joins.csv, DIR/joins_junctions.csv and DIR/joins_spots.txt (a town junction, a T-junction on a main road, a joint in
    /// a bend, a tile border: the worst of each, shot as join_*); <c>-previewJoinSpots FILE</c> shoots those places instead.
    /// </summary>
    public static partial class PreviewShots
    {
        static string joinSpotsFile;

        sealed class RMesh { public double2[] P; public float[] Y; public Vector2[] Uv, Uv1, Uv2, Uv3; public int TarmacIdx; public int[] Tri; }
        struct RHit { public float Y, U, V, Half, ML, MR, Kerb, G, X, L; public bool Tarmac, Skirt, Jn, KeepL, KeepR, Union; public int M, T, Code, ModeL, ModeR; }
        /// <summary>The build has depth layers (UV3: RibbonMesh.AssignLayers) and clips shoulders lying on another carriageway.</summary>
        static bool layered;
        /// <summary>The build's UV scheme has marking codes and mouth modes (P2), else 0 (the old: one pattern, mouths broken).</summary>
        static float modeStep;
        const double JCell = 4;
        static List<RMesh> jMeshes;
        static Dictionary<long, List<(int m, int t)>> jGrid;
        static float dashShift;
        /// <summary>The junction tables the ribbon built, per tile (latest build wins): its own bounds and the list (RoadJunction objects).</summary>
        static readonly Dictionary<string, (Bounds25833? own, IList list)> jTables = new Dictionary<string, (Bounds25833?, IList)>();
        static readonly Dictionary<string, List<RoadPolyline>> jLines = new Dictionary<string, List<RoadPolyline>>();
        const double JunctionProbeR = 12;

        static void OnJunctions(Bounds25833? own, object list, object lines)
        {
            string k = own.HasValue ? FormattableString.Invariant($"{own.Value.MinE:0},{own.Value.MinN:0}") : "-";
            if (list is IList l) jTables[k] = (own, l);
            if (lines is List<RoadPolyline> rl) jLines[k] = rl;
        }

        /// <summary>The owning tile's runs within 45 m of a node, as text (a repro for an EditMode test).</summary>
        static void DumpRuns(StringBuilder sb, double2 p)
        {
            foreach (var kv in jTables)
            {
                if (!RibbonMesh.Owns(kv.Value.own, p) || !jLines.TryGetValue(kv.Key, out var lines)) continue;
                sb.Append(FormattableString.Invariant($"NODE {p.x:0.000} {p.y:0.000}\n"));
                foreach (var l in lines)
                {
                    bool near = false;
                    foreach (var q in l.Samples) if (math.distance(q.P, p) < 45) { near = true; break; }
                    if (!near) continue;
                    sb.Append(FormattableString.Invariant($"RUN {l.Id} {l.Kind} {l.Lanes.Half} {l.Lanes.Cut} {(l.Paved ? 1 : 0)} {l.WayLength:R}"));
                    // RoadPolyline.Nodes by reflection: the survey also runs on builds from before the junction table.
                    if (typeof(RoadPolyline).GetField("Nodes")?.GetValue(l) is IEnumerable nodes)
                        foreach (var t in nodes) sb.Append(FormattableString.Invariant($" N{Field(t, "Item1")}:{(float)Field(t, "Item2"):R}"));
                    sb.Append('\n');
                    foreach (var q in l.Samples)
                        sb.Append(FormattableString.Invariant($"S {q.P.x:R} {q.P.y:R} {q.RoadY:R} {q.S:R} {(q.Covered ? 1 : 0)}{(q.Bridge ? 1 : 0)}{(q.Tunnel ? 1 : 0)}{(q.Gallery ? 1 : 0)}{(q.Portal ? 1 : 0)}\n"));
                }
                return;
            }
        }

        /// <summary>Listen to RibbonMesh.JunctionsBuilt when the build has it (a delegate taking the bounds and the list).</summary>
        static void HookJunctions()
        {
            // Measuring the junction templates' two settings (plan_20261124_junction_templates §4): RALLY_ALL_PIECES=1.
            if (Environment.GetEnvironmentVariable("RALLY_ALL_PIECES") == "1") RibbonMesh.AllPieces = true;
            var f = typeof(RibbonMesh).GetField("JunctionsBuilt", BindingFlags.Public | BindingFlags.Static);
            if (f == null) return;
            f.SetValue(null, Delegate.CreateDelegate(f.FieldType, typeof(PreviewShots).GetMethod(nameof(OnJunctions), BindingFlags.NonPublic | BindingFlags.Static)));
        }

        static long JKey(double2 p) => ((long)math.floor(p.x / JCell) << 32) ^ (uint)(long)math.floor(p.y / JCell);

        static void IndexRibbons(Dictionary<TileKey, GameObject> gos)
        {
            jMeshes = new List<RMesh>(); jGrid = new Dictionary<long, List<(int, int)>>();
            foreach (var kv in gos)
            {
                if (kv.Value == null) continue;   // hidden ones too: a ribbon waiting for its carve is drawn a moment later
                var mesh = kv.Value.GetComponent<MeshFilter>()?.sharedMesh;
                if (mesh == null) continue;
                var v = mesh.vertices;
                var rm = new RMesh { P = new double2[v.Length], Y = new float[v.Length], Tri = mesh.triangles };
                var uv = new List<Vector2>(); mesh.GetUVs(0, uv); rm.Uv = uv.ToArray();
                var uv1 = new List<Vector2>(); mesh.GetUVs(1, uv1); rm.Uv1 = uv1.ToArray();
                var uv2 = new List<Vector2>(); mesh.GetUVs(2, uv2); rm.Uv2 = uv2.Count == v.Length ? uv2.ToArray() : null;
                var uv3 = new List<Vector2>(); mesh.GetUVs(3, uv3); rm.Uv3 = uv3.Count == v.Length ? uv3.ToArray() : null;
                if (rm.Uv3 != null) layered = true;
                rm.TarmacIdx = (int)mesh.GetSubMesh(0).indexCount;
                for (int i = 0; i < v.Length; i++) { rm.P[i] = new double2(kv.Key.Origin.E + v[i].x, kv.Key.Origin.N + v[i].z); rm.Y[i] = v[i].y; }
                int mi = jMeshes.Count; jMeshes.Add(rm);
                for (int t = 0; t + 2 < rm.Tri.Length; t += 3)
                {
                    double2 a = rm.P[rm.Tri[t]], b = rm.P[rm.Tri[t + 1]], c = rm.P[rm.Tri[t + 2]];
                    double2 lo = math.min(a, math.min(b, c)), hi = math.max(a, math.max(b, c));
                    for (double x = math.floor(lo.x / JCell) * JCell; x <= hi.x; x += JCell)
                        for (double y = math.floor(lo.y / JCell) * JCell; y <= hi.y; y += JCell)
                        {
                            long k = JKey(new double2(x + 0.5, y + 0.5));
                            if (!jGrid.TryGetValue(k, out var l)) jGrid[k] = l = new List<(int, int)>(8);
                            l.Add((mi, t));
                        }
                }
            }
            // Rally/Road's centre dash: a 3 m dash every 12 m of the along coordinate, shifted by RibbonMesh.DashShift when the build has it.
            var f = typeof(RibbonMesh).GetField("DashShift", BindingFlags.Public | BindingFlags.Static);
            dashShift = f != null ? Convert.ToSingle(f.GetValue(null)) : 0f;
            var ms = typeof(RibbonMesh).GetField("MouthModeStep", BindingFlags.Public | BindingFlags.Static);
            modeStep = ms != null ? Convert.ToSingle(ms.GetValue(null)) : 0f;
        }

        /// <summary>Every ribbon surface over the point (skirts flagged), with its attributes interpolated as the shader gets them.</summary>
        static List<RHit> HitsAt(double2 p, List<RHit> into)
        {
            into.Clear();
            if (!jGrid.TryGetValue(JKey(p), out var l)) return into;
            foreach (var (m, t) in l)
            {
                var rm = jMeshes[m];
                int i0 = rm.Tri[t], i1 = rm.Tri[t + 1], i2 = rm.Tri[t + 2];
                double2 a = rm.P[i0], b = rm.P[i1], c = rm.P[i2];
                double2 v0 = b - a, v1 = c - a, v2 = p - a;
                double den = v0.x * v1.y - v1.x * v0.y;
                if (math.abs(den) < 1e-9) continue;
                double w1 = (v2.x * v1.y - v1.x * v2.y) / den, w2 = (v0.x * v2.y - v2.x * v0.y) / den, w0 = 1 - w1 - w2;
                if (w0 < -1e-6 || w1 < -1e-6 || w2 < -1e-6) continue;
                float f0 = (float)w0, f1 = (float)w1, f2 = (float)w2;
                // UV1.x = half + 16 × code (one code per triangle); UV1.y < 0 a junction polygon (UV0.x = metres inside its kerb, UV2 its give-way
                // coordinates), as Rally/Road reads them.
                float x1 = rm.Uv1[i0].x; int code = modeStep > 0 ? (int)math.floor(x1 / 16 + 1e-4f) : 0;
                bool jn = modeStep > 0 && rm.Uv1[i0].y < 0;
                float u = rm.Uv[i0].x * f0 + rm.Uv[i1].x * f1 + rm.Uv[i2].x * f2;
                float m2x = rm.Uv2 != null ? rm.Uv2[i0].x * f0 + rm.Uv2[i1].x * f1 + rm.Uv2[i2].x * f2 : 99f;
                float m2y = rm.Uv2 != null ? rm.Uv2[i0].y * f0 + rm.Uv2[i1].y * f1 + rm.Uv2[i2].y * f2 : 99f;
                var h = new RHit
                {
                    Y = rm.Y[i0] * f0 + rm.Y[i1] * f1 + rm.Y[i2] * f2,
                    V = rm.Uv[i0].y * f0 + rm.Uv[i1].y * f1 + rm.Uv[i2].y * f2,
                    Half = math.max(1f, x1 - 16 * code), Code = code, Jn = jn,
                    Tarmac = t < rm.TarmacIdx, M = m, T = t,
                };
                h.U = jn ? 0.5f + (h.Half - u) / (2 * h.Half) : u;
                float cov = 0;
                if (rm.Uv3 != null) { h.L = rm.Uv3[i0].x * f0 + rm.Uv3[i1].x * f1 + rm.Uv3[i2].x * f2; cov = rm.Uv3[i0].y * f0 + rm.Uv3[i1].y * f1 + rm.Uv3[i2].y * f2; h.Union = math.abs(rm.Uv3[i0].y - RibbonMesh.UnionTag) < 0.01f; }
                h.Kerb = jn ? u : h.Half - math.abs((u - 0.5f) * 2 * h.Half);
                if (jn) { h.G = m2x; h.X = m2y; h.ML = h.MR = 99f; }
                else
                {
                    h.ModeL = modeStep > 0 ? (int)math.round(m2x / modeStep) : 0; h.ML = m2x - modeStep * h.ModeL;
                    h.ModeR = modeStep > 0 ? (int)math.round(m2y / modeStep) : 0; h.MR = m2y - modeStep * h.ModeR;
                    // Mode 3 and up (RibbonMesh.EdgeOnlyMode): the edge line's mode only, the shoulder stays.
                    if (h.ModeL >= 3) { h.ModeL -= 3; h.KeepL = true; }
                    if (h.ModeR >= 3) { h.ModeR -= 3; h.KeepR = true; }
                }
                float s = RoadConstants.ShoulderOf(h.Half) / (2 * h.Half);
                h.Skirt = h.U < -s - 1e-3f || h.U > 1 + s + 1e-3f;
                // Rally/Road leaves out the shoulder and skirt in a junction mouth on that side: not drawn.
                if (!jn && (h.U < 0 || h.U > 1) && !(h.U < 0.5f ? h.KeepL : h.KeepR) && math.abs(h.U < 0.5f ? h.ML : h.MR) < MouthKeepAt(math.abs(Across(h)) - h.Half)) continue;
                // A shoulder lying on another road's carriageway (UV3.y): not drawn.
                if (!jn && cov > 0f && math.abs(Across(h)) > h.Half + 0.02f) continue;
                // A point on an edge two triangles of one strip share is one surface, not two.
                bool same = false;
                foreach (var o in into) if (math.abs(o.Y - h.Y) < 1e-3f && math.abs(o.U - h.U) < 1e-3f && math.abs(o.V - h.V) < 1e-3f) { same = true; break; }
                if (!same) into.Add(h);
            }
            return into;
        }

        /// <summary>The top non-skirt surface within 1.5 m of <paramref name="y"/> (false when none).</summary>
        static bool Top(List<RHit> hits, float y, out RHit top)
        {
            top = default; bool any = false;
            foreach (var h in hits) if (!h.Skirt && math.abs(h.Y - y) < 1.5f && (!any || h.Y > top.Y)) { top = h; any = true; }
            return any;
        }

        /// <summary>Z-fight: two non-skirt surfaces that Rally/Road cannot order — within 2 cm of each other in one depth layer (a build with
        /// layers), else within 0.15 m (<see cref="Overlap"/>).</summary>
        static bool ZFight(List<RHit> hits, float y)
        {
            if (!layered) return Overlap(hits, y);
            for (int i = 0; i < hits.Count; i++)
                for (int j = i + 1; j < hits.Count; j++)
                    if (!hits[i].Skirt && !hits[j].Skirt && math.abs(hits[i].Y - y) < 1.5f && math.abs(hits[i].Y - hits[j].Y) < 0.02f && math.abs(hits[i].L - hits[j].L) < 0.5f) return true;
            return false;
        }

        /// <summary>Two non-skirt surfaces within 0.15 m of each other (coplanar ribbons; with depth layers one is drawn over the other).</summary>
        static bool Overlap(List<RHit> hits, float y)
        {
            for (int i = 0; i < hits.Count; i++)
                for (int j = i + 1; j < hits.Count; j++)
                    if (!hits[i].Skirt && !hits[j].Skirt && math.abs(hits[i].Y - y) < 1.5f && math.abs(hits[i].Y - hits[j].Y) < 0.15f) return true;
            return false;
        }

        static bool Marked(RHit h) => h.Tarmac && h.Half > 3;
        /// <summary>RibbonMesh.MouthKeep when the build has it (the shoulder left out in a mouth narrows away from the edge), else 1.</summary>
        static float MouthKeepAt(float e)
        {
            var m = typeof(RibbonMesh).GetMethod("MouthKeep", BindingFlags.Public | BindingFlags.Static);
            return m != null ? (float)m.Invoke(null, new object[] { e }) : 1f;
        }
        static float Across(RHit h) => (h.U - 0.5f) * 2 * h.Half;
        /// <summary>The edge line is painted here (not broken for a mouth on that side; dashed 2/2 in a give-way mouth: painted on its dashes).</summary>
        static bool EdgePainted(RHit h)
        {
            if (!Marked(h) || math.abs(math.abs(Across(h)) - (h.Half - 0.35f)) >= 0.08f) return false;
            if (h.Jn || math.abs(h.U < 0.5f ? h.ML : h.MR) >= 1f) return true;
            int mode = h.U < 0.5f ? h.ModeL : h.ModeR;
            return mode == 2 || mode == 1 && math.frac(h.V * 4 / 4f) < 0.5f;
        }
        /// <summary>The edge line's mode where it crosses a mouth on that side (0 broken, 1 dashed, 2 solid; the old build: 0), −1 outside one.</summary>
        static int EdgeMode(RHit h) => h.Jn || math.abs(h.U < 0.5f ? h.ML : h.MR) >= 1f ? -1 : (h.U < 0.5f ? h.ModeL : h.ModeR);
        static bool Dash(RHit h) => math.frac((h.V * 4 + dashShift) / 12f) < 0.25f;
        /// <summary>The centre line pattern drawn (RoadMarkings.CentreLine: 0 none, 1 3/1, 2 9/3, 3 3/9); the old build drew 3/9 on every marked road.</summary>
        static int Pattern(RHit h) => !Marked(h) || h.Jn ? 0 : modeStep > 0 ? (h.Code & 3) : 3;

        sealed class Join
        {
            public string Kind; public long A, B; public double2 P, Dir; public float Y;
            public float Gap, Over, EdgeOff = -1, DashErr = -1, Step; public bool TypeChange, MapChange, Bend, Seam; public float Turn;
            /// <summary>The joint lies on a merged junction surface (RibbonMesh.Union): no ribbon ends meet there.</summary>
            public bool Merged;
            // mouths
            public float MouthGap, MouthOver, SideInside; public bool EdgeAcross, MainMarked; public byte MainClass; public int Arms; public float MainTurn, OverAt = -1;
            public float Score; public string Why, GapWhy;
            public int EdgeMode = -2; public bool Access;
        }

        static string Tag(Rally.Geo.RoadWay w, string k) => w != null && w.Tags.TryGetValue(k, out var v) ? v : "";

        static void JoinReport(RoadGraph roads, Dictionary<long, Rally.Geo.RoadWay> raw, Func<double2, bool> surveyed, Func<double2, bool> seam)
        {
            IndexRibbons((Dictionary<TileKey, GameObject>)typeof(GameController).GetField("ribbons", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(game));
            var graded = (IDictionary)Field(roads, "graded");
            var nodeWays = (Dictionary<long, List<(long way, int sample)>>)Field(roads, "nodeWays");
            var hits = new List<RHit>();
            var list = new List<Join>();
            List<double2> Pts(long id) => (List<double2>)Field(graded[id], "Points");
            double[] Hs(long id) => (double[])Field(graded[id], "Heights");
            float Lift(long id) => RoadConstants.RoadLift + RoadConstants.SurfaceLift(0, raw.TryGetValue(id, out var w) ? (ProfileGrader.LaneSpecFor(w.Tags)?.Half ?? 2.25f) : 2.25f);
            float HalfOf(long id) => raw.TryGetValue(id, out var w) ? (ProfileGrader.LaneSpecFor(w.Tags)?.Half ?? 2.25f) : 2.25f;
            // The drawn half width of a way near a point: its run (of the tiles' lines) with a sample nearest the point (the width changes
            // along a way where NVDB says so); the way's own (tag / norm) width when no run is near.
            var wayRuns = new Dictionary<long, List<RoadPolyline>>();
            foreach (var tl in jLines.Values) foreach (var l in tl) { if (!wayRuns.TryGetValue(l.Id, out var rl)) wayRuns[l.Id] = rl = new List<RoadPolyline>(); rl.Add(l); }
            float HalfAt(long id, double2 q)
            {
                double best = 100; float h = HalfOf(id);
                if (wayRuns.TryGetValue(id, out var rl))
                    foreach (var l in rl) foreach (var smp in l.Samples) { double d = math.distancesq(smp.P, q); if (d < best) { best = d; h = l.Lanes.Half; } }
                return h;
            }
            // A point and direction along a polyline at distance d from one end (from the start when fromStart).
            double2 At(List<double2> pts, bool fromStart, double d, out double2 dir)
            {
                int n = pts.Count; double acc = 0;
                for (int k = 0; k + 1 < n; k++)
                {
                    int i = fromStart ? k : n - 1 - k, j = fromStart ? k + 1 : n - 2 - k;
                    double L = math.distance(pts[i], pts[j]);
                    if (acc + L >= d || k + 2 == n) { dir = math.normalizesafe(pts[j] - pts[i]); return pts[i] + dir * math.min(L, d - acc); }
                    acc += L;
                }
                dir = new double2(0, 1); return pts[0];
            }

            // ---- End-to-end joints and tile borders: A comes in along dirA to P, B leaves along dirB.
            void Measure(Join j, double2 p, double2 dirA, double2 dirB, float halfA, float halfB, float y)
            {
                double2 nA = new double2(-dirA.y, dirA.x), nB = new double2(-dirB.y, dirB.x);
                float half = math.min(halfA, halfB), outer = half + RoadConstants.ShoulderOf(half);
                double2 Pt(double x, double off) => x < 0 ? p + dirA * x + nA * off : p + dirB * x + nB * off;
                HitsAt(p, hits); foreach (var h in hits) if (h.Union) j.Merged = true;
                // Ribbon gap and overlap: the longest run of misses / double surfaces at five offsets, ±1.5 m along.
                foreach (var off in new[] { -(outer - 0.15), -half, 0.0, half, outer - 0.15 })
                {
                    float gapRun = 0, overRun = 0, g = 0, o = 0;
                    for (double x = -1.5; x <= 1.5 + 1e-9; x += 0.05)
                    {
                        HitsAt(Pt(x, off), hits);
                        if (!Top(hits, y, out _)) { g += 0.05f; gapRun = math.max(gapRun, g); if (g > 0.1f && j.GapWhy == null) { var w = new StringBuilder(FormattableString.Invariant($"x {x:0.00} off {off:0.00} y {y:0.00}:")); foreach (var h in hits) w.Append(FormattableString.Invariant($" [y{h.Y:0.000} u{h.U:0.000} v{h.V:0.00} half{h.Half:0.00}{(h.Skirt ? " skirt" : "")}]")); j.GapWhy = w.ToString(); } } else g = 0;
                        if (ZFight(hits, y)) { o += 0.05f; overRun = math.max(overRun, o); if (j.Why == null) { var w = new StringBuilder(FormattableString.Invariant($"x {x:0.00} off {off:0.00}:")); foreach (var h in hits) w.Append(FormattableString.Invariant($" [m{h.M} t{h.T} y{h.Y:0.000} u{h.U:0.000} v{h.V:0.00} half{h.Half:0.00}{(h.Skirt ? " skirt" : "")}]")); j.Why = w.ToString(); } } else o = 0;
                    }
                    j.Gap = math.max(j.Gap, gapRun); j.Over = math.max(j.Over, overRun);
                }
                // Height step: centre surface 0.3 m either side against the slope 1 m further out on each side.
                float Yc(double x) { HitsAt(Pt(x, 0), hits); return Top(hits, y, out var t) ? t.Y : float.NaN; }
                float a1 = Yc(-1.3), a0 = Yc(-0.3), b0 = Yc(0.3), b1 = Yc(1.3);
                if (!float.IsNaN(a1 + a0 + b0 + b1)) j.Step = math.abs((b0 - a0) - 0.5f * ((a0 - a1) + (b1 - b0)) * 0.6f);
                // Edge lines: their side offset across the node (lateral position from u at two offsets, 0.3 m either side).
                bool EdgeLines(double x, double2 n, out float l, out float r, out bool marked)
                {
                    l = r = 0; marked = false;
                    HitsAt(Pt(x, -1), hits); if (!Top(hits, y, out var h0)) return false;
                    HitsAt(Pt(x, 1), hits); if (!Top(hits, y, out var h1)) return false;
                    float a0x = Across(h0), slope = (Across(h1) - a0x) / 2f;
                    if (math.abs(math.abs(slope) - 1) > 0.25f) return false;
                    marked = Marked(h0) && Marked(h1);
                    float e = h0.Half - 0.35f;
                    l = (-e - a0x) / slope - 1; r = (e - a0x) / slope - 1;   // offsets (from the centre) where across = ∓e
                    if (l > r) (l, r) = (r, l);
                    return true;
                }
                if (EdgeLines(-0.3, nA, out var la, out var ra, out var ma) && EdgeLines(0.3, nB, out var lb, out var rb, out var mb))
                {
                    if (ma != mb) j.TypeChange = true;
                    else if (ma) j.EdgeOff = math.max(math.abs(la - lb), math.abs(ra - rb));
                    if (ma && mb)
                    {
                        // Centre dashes: the dash or gap that straddles the node must be one dash (3 m) or one gap (9 m) long, give or
                        // take the stretch either way's own pattern has (its along / metres), 0.3 m.
                        var on = new List<bool>(); var scale = new List<float>();
                        for (double x = -14; x <= 14 + 1e-9; x += 0.05)
                        {
                            HitsAt(Pt(x, 0), hits);
                            if (!Top(hits, y, out var h)) { on.Add(false); scale.Add(1); continue; }
                            on.Add(Dash(h)); scale.Add(1);
                        }
                        // Stretch either side: along metres per metre.
                        float Sc(double x0, double x1) { HitsAt(Pt(x0, 0), hits); Top(hits, y, out var h0); HitsAt(Pt(x1, 0), hits); Top(hits, y, out var h1); return math.abs((h1.V - h0.V) * 4 / (float)(x1 - x0)); }
                        float sA = Sc(-3, -1), sB = Sc(1, 3);
                        int mid = on.Count / 2, s0 = mid, s1 = mid;
                        while (s0 > 0 && on[s0 - 1] == on[mid]) s0--;
                        while (s1 < on.Count - 1 && on[s1 + 1] == on[mid]) s1++;
                        if (s0 > 0 && s1 < on.Count - 1 && sA > 0.3f && sB > 0.3f)
                        {
                            float run = (s1 - s0 + 1) * 0.05f, unit = on[mid] ? 3f : 9f;
                            float lo = unit / math.max(sA, sB) - 0.3f, hi = unit / math.min(sA, sB) + 0.3f;
                            j.DashErr = run < lo ? lo - run : run > hi ? run - hi : 0f;
                        }
                        else if (s0 == 0 && s1 == on.Count - 1) j.DashErr = 28;   // no dash at all over 28 m
                    }
                }
            }

            foreach (var kv in nodeWays)
            {
                if (kv.Value.Count != 2) continue;
                var (wa, sa) = kv.Value[0]; var (wb, sb) = kv.Value[1];
                if (wa == wb || !graded.Contains(wa) || !graded.Contains(wb) || !raw.TryGetValue(wa, out var ra) || !raw.TryGetValue(wb, out var rb)) continue;
                var pa = Pts(wa); var pb = Pts(wb);
                bool aEnd = sa == 0 || sa == pa.Count - 1, bEnd = sb == 0 || sb == pb.Count - 1;
                if (!aEnd || !bEnd) continue;
                var p = sa == 0 ? pa[0] : pa[pa.Count - 1];
                if (!surveyed(p)) continue;
                // A comes in: its far side first.
                At(pa, sa == 0, 2, out var outA); var dirA = -outA;
                At(pb, sb == 0, 2, out var dirB);
                float y = (float)Hs(wa)[sa] + Lift(wa);
                var j = new Join { Kind = "joint", A = wa, B = wb, P = p, Dir = dirA, Y = y, Seam = seam(p) };
                j.Turn = math.degrees((float)math.acos(math.clamp(math.dot(dirA, dirB), -1, 1)));
                j.Bend = j.Turn > 10;
                j.MapChange = Tag(ra, "highway") != Tag(rb, "highway") || Tag(ra, "lanes") != Tag(rb, "lanes") || Tag(ra, "surface") != Tag(rb, "surface") || Tag(ra, "bridge") != Tag(rb, "bridge") || Tag(ra, "tunnel") != Tag(rb, "tunnel");
                Measure(j, p, dirA, dirB, HalfAt(wa, p + dirA * -2.5), HalfAt(wb, p + dirB * 2.5), y);
                list.Add(j);
            }
            // Tile borders: every graded way where it crosses a coarse tile border.
            double S = TileScheduler.CoarseSize;
            foreach (var id in raw.Keys)
            {
                if (!graded.Contains(id)) continue;
                var pts = Pts(id); var hs = Hs(id);
                for (int i = 0; i + 1 < pts.Count; i++)
                {
                    double2 a = pts[i], b = pts[i + 1];
                    bool crossE = math.floor(a.x / S) != math.floor(b.x / S), crossN = math.floor(a.y / S) != math.floor(b.y / S);
                    if (!crossE && !crossN) continue;
                    double t = crossE ? (math.floor(math.max(a.x, b.x) / S) * S - a.x) / (b.x - a.x) : (math.floor(math.max(a.y, b.y) / S) * S - a.y) / (b.y - a.y);
                    var p = math.lerp(a, b, t);
                    if (!surveyed(p) || math.distance(p, pts[0]) < 3 || math.distance(p, pts[pts.Count - 1]) < 3) continue;
                    var d = math.normalizesafe(b - a);
                    float y = (float)math.lerp(hs[i], hs[i + 1], t) + Lift(id);
                    var j = new Join { Kind = "border", A = id, B = id, P = p, Dir = d, Y = y, Seam = true };
                    Measure(j, p, d, d, HalfAt(id, p), HalfAt(id, p), y);
                    list.Add(j);
                }
            }

            // The graded height (with the lift) of a way at distance d from one end.
            float YAlong(long id, bool fromStart, double d)
            {
                var pts = Pts(id); var hs = Hs(id); int n = pts.Count; double acc = 0;
                for (int k = 0; k + 1 < n; k++)
                {
                    int i = fromStart ? k : n - 1 - k, j2 = fromStart ? k + 1 : n - 2 - k;
                    double L = math.distance(pts[i], pts[j2]);
                    if (acc + L >= d || k + 2 == n) return (float)math.lerp(hs[i], hs[j2], L > 0 ? math.saturate((d - acc) / L) : 0) + Lift(id);
                    acc += L;
                }
                return (float)hs[0] + Lift(id);
            }

            // ---- Mouths: a way that ends on a road outranking it.
            byte Cls(long id) => raw.TryGetValue(id, out var w) ? RoadGraph.ClassOf(Tag(w, "highway")) : (byte)9;
            foreach (var kv in nodeWays)
            {
                if (kv.Value.Count < 2) continue;
                var arms = kv.Value;
                foreach (var (ws, ss) in arms)
                {
                    if (!graded.Contains(ws) || !raw.ContainsKey(ws)) continue;
                    var ps = Pts(ws);
                    if (ss != 0 && ss != ps.Count - 1) continue;
                    // The main road: the best-ranked other way there (class, then length), passing through or continued by another.
                    long main = 0; byte mc = 99; double ml = -1;
                    foreach (var (wm, sm) in arms)
                    {
                        if (wm == ws || !graded.Contains(wm) || !raw.TryGetValue(wm, out var rmw)) continue;
                        byte c = Cls(wm); double len = Pts(wm).Count;
                        if (c < mc || c == mc && len > ml) { main = wm; mc = c; ml = len; }
                    }
                    if (main == 0) continue;
                    byte sc = Cls(ws);
                    if (sc < mc || sc == mc && ps.Count > ml) continue;   // the side road outranks: it is the through road
                    var pm = Pts(main); int smi = -1;
                    foreach (var (wm, sm) in arms) if (wm == main) smi = sm;
                    bool through = smi > 0 && smi < pm.Count - 1;
                    if (!through)
                    {
                        // Continued by another way at the node (a main road split there): one of the other ends must not be the side road.
                        int ends = 0; foreach (var (wm, _) in arms) if (wm != ws) ends++;
                        if (ends < 2) continue;   // two ways end to end: a joint, not a mouth
                    }
                    var p = ss == 0 ? ps[0] : ps[ps.Count - 1];
                    if (!surveyed(p)) continue;
                    float halfS = HalfAt(ws, p), halfM = HalfAt(main, p);
                    float y = (float)Hs(main)[math.clamp(smi, 0, Hs(main).Length - 1)] + Lift(main);
                    // Every main-road way at the node: lateral distance from the main road (the nearest of them).
                    var mains = new List<List<double2>>();
                    foreach (var (wm, _) in arms) if (wm != ws && graded.Contains(wm) && Cls(wm) == mc && RoadConstants.SameRoad(HalfAt(wm, p), halfM)) mains.Add(Pts(wm));
                    double Lat(double2 q)
                    {
                        double best = double.MaxValue;
                        foreach (var l in mains)
                            for (int i = 0; i + 1 < l.Count; i++)
                            {
                                double2 ab = l[i + 1] - l[i]; double L2 = math.lengthsq(ab); if (L2 == 0) continue;
                                double tt = math.saturate(math.dot(q - l[i], ab) / L2);
                                best = math.min(best, math.distance(q, l[i] + ab * tt));
                            }
                        return best;
                    }
                    var j = new Join { Kind = "mouth", A = ws, B = main, P = p, Y = y, Seam = seam(p), MainClass = mc, Arms = arms.Count, MainMarked = false };
                    {
                        // How much the main road turns within 8 m either side of the node (a roundabout ring, a bend).
                        int k0 = math.clamp(smi, 0, pm.Count - 1), kb = math.max(0, k0 - 2), kf = math.min(pm.Count - 1, k0 + 2);
                        if (kf - k0 >= 1 && k0 - kb >= 1)
                            j.MainTurn = math.degrees((float)math.acos(math.clamp(math.dot(math.normalizesafe(pm[k0] - pm[kb]), math.normalizesafe(pm[kf] - pm[k0])), -1, 1)));
                    }
                    At(ps, ss == 0, 2, out var outDir); j.Dir = -outDir;
                    double2 nS = new double2(-outDir.y, outDir.x);
                    float edge = halfM - 0.35f;
                    foreach (var off in new[] { 0.0, -(halfS - 0.15), halfS - 0.15 })
                    {
                        float gapRun = 0, g = 0, overRun = 0, o = 0;
                        bool crossedEdge = false;
                        for (double d = 0; d <= 20; d += 0.05)
                        {
                            var q = At(ps, ss == 0, d, out var dd) + new double2(-dd.y, dd.x) * off;
                            y = YAlong(ws, ss == 0, d);
                            double lat = Lat(q);
                            if (lat > 30) break;
                            HitsAt(q, hits);
                            bool any = Top(hits, y, out var top);
                            if (ZFight(hits, y))
                            {
                                o += 0.05f; overRun = math.max(overRun, o);
                                if (o > 0.3f && j.Why == null)
                                {
                                    // Where the z-fight starts (metres out along the side road, at which offset) and what is there.
                                    j.OverAt = (float)d;
                                    var w = new StringBuilder(FormattableString.Invariant($"d {d:0.00} off {off:0.00} lat {lat:0.00}:"));
                                    foreach (var h in hits) w.Append(FormattableString.Invariant($" [m{h.M} y{h.Y:0.000} u{h.U:0.000} v{h.V:0.00} half{h.Half:0.00}{(h.Skirt ? " skirt" : "")}]"));
                                    j.Why = w.ToString();
                                }
                            }
                            else o = 0;
                            if (lat > halfM && !any) { g += 0.05f; gapRun = math.max(gapRun, g); } else g = 0;
                            if (off == 0 && any && lat < edge - 0.1)
                            {
                                // Inside the main road's edge line: is the top surface the side road's (its u says so)?
                                float uS = 0.5f, uM = (float)(0.5 + lat / (2 * halfM));
                                if (math.abs(top.U - uS) < math.min(math.abs(top.U - uM), math.abs(top.U - (1 - uM))) - 0.05f) j.SideInside += 0.05f;
                            }
                            if (off == 0 && !crossedEdge && lat >= edge)
                            {
                                crossedEdge = true;
                                // The main road's edge line where the side road's centre crosses it: painted on any surface there?
                                foreach (var h in hits) if (!h.Skirt && math.abs(h.Y - y) < 1.5f && Marked(h) && math.abs(h.Half - halfM) < 0.01f) j.MainMarked = true;
                                if (Top(hits, y, out var tp) && EdgePainted(tp)) j.EdgeAcross = true;
                                else foreach (var h in hits) if (!h.Skirt && math.abs(h.Y - (tp.Y)) < 0.15f && EdgePainted(h)) j.EdgeAcross = true;
                                foreach (var h in hits) if (!h.Skirt && !h.Jn && math.abs(h.Half - halfM) < 0.01f && math.abs(math.abs(Across(h)) - (halfM - 0.35f)) < 0.3f) j.EdgeMode = math.max(j.EdgeMode, EdgeMode(h));
                                j.Access = Tag(raw[ws], "highway") == "service" || Tag(raw[ws], "highway") == "track";
                            }
                        }
                        j.MouthGap = math.max(j.MouthGap, gapRun); j.MouthOver = math.max(j.MouthOver, overRun);
                    }
                    list.Add(j);
                }
            }

            // ---- Junctions: every node of two or more ways that is not two ways end to end.
            var kinds = new Dictionary<long, (string kind, string reason, int arms)>();
            var armText = new Dictionary<long, string>();
            // Every tile's verdict on a node (a node near a border is built by up to four tiles: they must agree).
            var verdicts = new Dictionary<long, HashSet<string>>();
            foreach (var (own, tl) in jTables.Values)
                foreach (var o in tl)
                {
                    long k = (long)Field(o, "Key");
                    if (!verdicts.TryGetValue(k, out var vs)) verdicts[k] = vs = new HashSet<string>();
                    // A tile that only sees the node beyond its reach does not build it (another tile does): not a verdict.
                    if ((string)Field(o, "Reason") == "beyond reach") continue;
                    vs.Add(Field(o, "Kind") + " " + (string)Field(o, "Reason"));
                }
            int disagree = 0; foreach (var vs in verdicts.Values) if (vs.Count > 1) disagree++;
            foreach (var (own, tl) in jTables.Values)
                foreach (var o in tl)
                {
                    var jp = (double2)Field(o, "P");
                    if (!RibbonMesh.Owns(own, jp)) continue;
                    kinds[(long)Field(o, "Key")] = (Field(o, "Kind").ToString(), (string)Field(o, "Reason"), ((ICollection)Field(o, "Arms")).Count);
                    var at = new StringBuilder();
                    foreach (var a in (IEnumerable)Field(o, "Arms"))
                        at.Append(FormattableString.Invariant($" {Field(a, "Way")}{((bool)Field(a, "Forward") ? "+" : "-")}{((bool)Field(a, "Through") ? "T" : "")}@{(float)Field(a, "S"):0.0}/h{(float)Field(a, "Half"):0.00}"));
                    armText[(long)Field(o, "Key")] = at.ToString();
                }
            var jrows = new List<(long key, double2 p, int ways, string kind, string reason, int arms, float over, float gap, byte cls, float zf)>();
            // What overlaps at junctions: the two top surfaces' parts (carriageway / shoulder) and whether they are one road's width.
            var pairKinds = new SortedDictionary<string, float>(StringComparer.Ordinal);
            string Part(RHit h) => h.U >= 0 && h.U <= 1 ? "carriageway" : "shoulder";
            var segs = new List<(double2 a, double2 b, float half)>();
            foreach (var kv in nodeWays)
            {
                if (kv.Value.Count < 2) continue;
                var ids = new List<long>(); int ends = 0; bool ok = true;
                foreach (var (w, smp) in kv.Value)
                {
                    if (!graded.Contains(w) || !raw.ContainsKey(w)) { ok = false; break; }
                    if (!ids.Contains(w)) ids.Add(w);
                    if (smp == 0 || smp == Pts(w).Count - 1) ends++;
                }
                if (!ok || ids.Count < 2 || kv.Value.Count == 2 && ends == 2) continue;   // a joint (two ways end to end)
                var p = new double2((kv.Key >> 32) / 100.0, (uint)(kv.Key & 0xffffffffL) / 100.0);
                if (!surveyed(p)) continue;
                long top = ids[0];
                foreach (var w in ids) if (Cls(w) < Cls(top) || Cls(w) == Cls(top) && Pts(w).Count > Pts(top).Count) top = w;
                int ts = 0; foreach (var (w, smp) in kv.Value) if (w == top) ts = smp;
                float y = (float)Hs(top)[ts] + Lift(top);
                segs.Clear();
                foreach (var w in ids)
                {
                    var pts = Pts(w); float h = HalfAt(w, p);
                    for (int i = 0; i + 1 < pts.Count; i++)
                        if (math.distance(pts[i], p) < JunctionProbeR + 8 || math.distance(pts[i + 1], p) < JunctionProbeR + 8) segs.Add((pts[i], pts[i + 1], h));
                }
                float over = 0, gap = 0, zf = 0;
                for (double dx = -JunctionProbeR; dx <= JunctionProbeR + 1e-9; dx += 0.5)
                    for (double dy = -JunctionProbeR; dy <= JunctionProbeR + 1e-9; dy += 0.5)
                    {
                        if (dx * dx + dy * dy > JunctionProbeR * JunctionProbeR) continue;
                        var q = p + new double2(dx, dy);
                        HitsAt(q, hits);
                        if (ZFight(hits, y)) zf += 0.25f;
                        if (Overlap(hits, y))
                        {
                            over += 0.25f;
                            for (int a1 = 0; a1 < hits.Count; a1++)
                                for (int b1 = a1 + 1; b1 < hits.Count; b1++)
                                {
                                    RHit ha = hits[a1], hb = hits[b1];
                                    if (ha.Skirt || hb.Skirt || math.abs(ha.Y - y) >= 1.5f || math.abs(ha.Y - hb.Y) >= 0.15f) continue;
                                    string pa = Part(ha), pb = Part(hb);
                                    string k = (string.CompareOrdinal(pa, pb) <= 0 ? pa + "/" + pb : pb + "/" + pa) + (ha.Half == hb.Half ? ", same width" : ", widths differ") + (ha.M == hb.M ? "" : ", two tiles");
                                    pairKinds.TryGetValue(k, out var v); pairKinds[k] = v + 0.25f;
                                    a1 = hits.Count; break;
                                }
                        }
                        bool inside = false;
                        foreach (var (a, b, h) in segs)
                        {
                            double2 ab = b - a; double l2 = math.lengthsq(ab); if (l2 < 1e-9) continue;
                            if (math.distance(q, a + ab * math.saturate(math.dot(q - a, ab) / l2)) < h - 0.15) { inside = true; break; }
                        }
                        if (inside && !Top(hits, y, out _)) gap += 0.25f;
                    }
                var (kind, reason, armsN) = kinds.TryGetValue(kv.Key, out var kk) ? kk : ("n/a", null, 0);
                jrows.Add((kv.Key, p, ids.Count, kind, reason, armsN, over, gap, Cls(top), zf));
            }

            // ---- P2: give-way lines, centre-line patterns, the edge line across mouths, kerb radii.
            int gwWant = 0, gwHave = 0, gwWrongArm = 0, gwStop = 0;
            var gwMissing = new StringBuilder();
            var radii = new List<float>(); var radiiByKind = new Dictionary<string, List<float>>();
            var gwSpots = new List<(double2 p, double2 dir, float y)>();
            foreach (var (own, tl) in jTables.Values)
                foreach (var o in tl)
                {
                    var jp = (double2)Field(o, "P");
                    if (!RibbonMesh.Owns(own, jp) || !surveyed(jp)) continue;
                    string kind = Field(o, "Kind").ToString();
                    if (o.GetType().GetField("Radii")?.GetValue(o) is List<float> rl)
                    {
                        radii.AddRange(rl);
                        if (!radiiByKind.TryGetValue(kind, out var lk)) radiiByKind[kind] = lk = new List<float>();
                        lk.AddRange(rl);
                    }
                    if (kind != "Priority") continue;
                    float halfM = 0; foreach (var a in (IEnumerable)Field(o, "Arms")) if ((bool)Field(a, "Through")) halfM = (float)Field(a, "Half");
                    var tlines = jLines.TryGetValue(FormattableString.Invariant($"{own.Value.MinE:0},{own.Value.MinN:0}"), out var ll0) ? ll0 : null;
                    foreach (var a in (IEnumerable)Field(o, "Arms"))
                    {
                        if ((bool)Field(a, "Through")) continue;
                        var line = tlines != null ? tlines[(int)Field(a, "Line")] : null;
                        if (line == null || !line.Paved || !RoadConstants.IsTwoLane(line.Lanes.Half) || line.Kind == "service" || line.Kind == "track") continue;
                        if (line.GetType().GetField("Oneway")?.GetValue(line) is int ow && ow * ((bool)Field(a, "Forward") ? 1 : -1) > 0) continue;   // an exit
                        gwWant++;
                        var dir = (double2)Field(a, "Dir"); var at = (double2)Field(a, "At");
                        var right = new double2(-dir.y, dir.x);   // the approach lane: the incoming driver's right is the arm's left looking out
                        bool have = false, wrong = false, stop = false;
                        for (double tt = halfM; tt < halfM + 12 && !have; tt += 0.05)
                            foreach (var lat in new[] { 0.5, 1.5, 2.5 })
                            {
                                HitsAt(at + dir * tt + right * lat, hits);
                                foreach (var h in hits)
                                {
                                    if (h.Jn && (h.Code & 3) == 1 && h.G > 1.05f && h.G < 1.55f && math.abs(math.frac(h.X) - 0.5f) < 0.1f) { have = true; if (h.X < 0) wrong = true; }
                                    if (h.Jn && (h.Code & 3) == 2 && h.G > 1.05f && h.G < 1.45f) { have = stop = true; if (h.X < 0 && (h.Code & 8) == 0) wrong = true; }   // NVDB 204
                                }
                            }
                        if (have) gwHave++;
                        else gwMissing.Append(FormattableString.Invariant($"GW-MISS {at.x:0.0} {at.y:0.0} way {line.Id} {line.Kind}\n"));
                        if (stop) gwStop++;
                        if (wrong) gwWrongArm++;
                        if (gwSpots.Count < 3 && have) gwSpots.Add((at + dir * (halfM + 3), -dir, (float)Field(a, "Y") + RoadConstants.RoadLift));
                    }
                }
            // Centre lines: every two-lane paved way, on its graded line every 20 m away from its ends and from junctions (30 m).
            var patOk = new SortedDictionary<string, (int ok, int n)>(StringComparer.Ordinal);
            var nodeNear = new HashSet<long>();
            foreach (var kv in nodeWays) if (kv.Value.Count >= 2) nodeNear.Add(kv.Key);
            foreach (var id in raw.Keys)
            {
                if (!graded.Contains(id)) continue;
                var w = raw[id];
                var spec = ProfileGrader.LaneSpecFor(w.Tags);
                if (spec == null || !ProfileGrader.IsPaved(w.Tags)) continue;
                int kmh = w.Maxspeed > 0 ? w.Maxspeed : RoadMarkings.DefaultKmh(Tag(w, "highway"));
                bool oneway = Tag(w, "oneway") == "yes" || Tag(w, "oneway") == "-1" || Tag(w, "junction") == "roundabout";
                var pts = Pts(id); var hs = Hs(id);
                double acc = 0;
                for (int i = 1; i < pts.Count; i++)
                {
                    acc += math.distance(pts[i], pts[i - 1]);
                    if (i % 4 != 0 || acc < 30 || i > pts.Count - 7 || !surveyed(pts[i])) continue;
                    float drawn = HalfAt(id, pts[i]);
                    if (!RoadConstants.IsTwoLane(drawn)) continue;
                    HitsAt(pts[i], hits);
                    if (!Top(hits, (float)hs[i] + Lift(id), out var top) || top.Jn || math.abs(top.Half - drawn) > 0.01f) continue;
                    int want = (int)RoadMarkings.Centre(kmh, false, oneway), got = Pattern(top);
                    bool ok = kmh >= 70 && !oneway ? got == 2 || got == 3 : got == want;
                    string key = oneway ? "one-way" : kmh <= 50 ? "<= 50 km/h" : kmh < 70 ? "60 km/h" : ">= 70 km/h";
                    patOk.TryGetValue(key, out var pv); patOk[key] = (pv.ok + (ok ? 1 : 0), pv.n + 1);
                }
            }

            // ---- Report.
            var inv = CultureInfo.InvariantCulture;
            var csv = new StringBuilder("kind,a,b,E,N,lat,lon,gap,overlap,edge_off,dash_err,step,type_change,map_change,turn,seam,mouth_gap,mouth_over,side_inside,edge_across,main_marked,main_class,arms,main_turn,over_at,merged\n");
            foreach (var j in list)
            {
                var ll = Proj.ToLatLon(new Utm33(j.P.x, j.P.y));
                csv.Append(string.Format(inv, "{0},{1},{2},{3:0.0},{4:0.0},{5:0.000000},{6:0.000000},{7:0.00},{8:0.00},{9:0.00},{10:0.00},{11:0.00},{12},{13},{14:0},{15},{16:0.00},{17:0.00},{18:0.00},{19},{20},{21},{22},{23:0},{24:0.0},{25}\n",
                    j.Kind, j.A, j.B, j.P.x, j.P.y, ll.Lat, ll.Lon, j.Gap, j.Over, j.EdgeOff, j.DashErr, j.Step, j.TypeChange ? 1 : 0, j.MapChange ? 1 : 0, j.Turn, j.Seam ? 1 : 0, j.MouthGap, j.MouthOver, j.SideInside, j.EdgeAcross ? 1 : 0, j.MainMarked ? 1 : 0, j.MainClass, j.Arms, j.MainTurn, j.OverAt, j.Merged ? 1 : 0));
            }
            File.WriteAllText(Path.Combine(outDir, "joins.csv"), csv.ToString());
            var why = new StringBuilder();
            int nw = 0;
            foreach (var j in list) if (j.Why != null && j.Turn < 3 && nw++ < 30) why.Append(FormattableString.Invariant($"{j.Kind} {j.A} {j.B} at {j.P.x:0.0} {j.P.y:0.0} turn {j.Turn:0} over {j.Over:0.00}: {j.Why}\n"));
            nw = 0;
            foreach (var j in list) if (j.GapWhy != null && j.Kind == "joint" && nw++ < 30) why.Append(FormattableString.Invariant($"GAP {j.Kind} {j.A} {j.B} at {j.P.x:0.0} {j.P.y:0.0} turn {j.Turn:0} gap {j.Gap:0.00}: {j.GapWhy}\n"));
            // Mouths with two surfaces, by the kind of their junction: where the overlap starts and what is there.
            var shown = new Dictionary<string, int>();
            var dump = new StringBuilder();
            foreach (var j in list)
            {
                if (j.Why == null || j.Kind != "mouth") continue;
                string jk = kinds.TryGetValue(RoadGraph.NodeKey(new Utm33(j.P.x, j.P.y)), out var kk) ? kk.kind : "none";
                string g = jk + (j.OverAt < 3 ? " near" : " out");
                shown.TryGetValue(g, out var c); if (c >= 400) continue; shown[g] = c + 1;
                why.Append(FormattableString.Invariant($"MOUTH {g} {j.A} on {j.B} at {j.P.x:0.0} {j.P.y:0.0} ways {j.Arms} over {j.MouthOver:0.00}: {j.Why}\n"));
                if (armText.TryGetValue(RoadGraph.NodeKey(new Utm33(j.P.x, j.P.y)), out var arms)) why.Append("   arms:").Append(arms).Append('\n');
                if (verdicts.TryGetValue(RoadGraph.NodeKey(new Utm33(j.P.x, j.P.y)), out var vv) && vv.Count > 1) why.Append("   tiles: ").Append(string.Join(" | ", vv)).Append('\n');
                if (jk == "Priority" && j.Arms == 2 && c < 6) DumpRuns(dump, j.P);
            }
            File.WriteAllText(Path.Combine(outDir, "joins_why.txt"), why.ToString());
            File.WriteAllText(Path.Combine(outDir, "joins_runs.txt"), dump.ToString());
            var rep = new StringBuilder($"# {DateTime.UtcNow:yyyy-MM-dd HH:mm} UTC  {(live ? "live " + query : "fake")}  joins (dash shift {dashShift})\n");
            foreach (var kind in new[] { "joint", "border" })
            {
                var l = list.FindAll(x => x.Kind == kind);
                int gap = l.FindAll(x => x.Gap > 0.1f).Count, over = l.FindAll(x => x.Over > 0.1f).Count, edgeOff = l.FindAll(x => x.EdgeOff > 0.1f).Count, marked = l.FindAll(x => x.EdgeOff >= 0).Count;
                int dash = l.FindAll(x => x.DashErr > 0.3f).Count, dashN = l.FindAll(x => x.DashErr >= 0).Count, step = l.FindAll(x => x.Step > 0.05f).Count;
                int type = l.FindAll(x => x.TypeChange && !x.MapChange).Count, typeMap = l.FindAll(x => x.TypeChange && x.MapChange).Count, bend = l.FindAll(x => x.Bend).Count;
                int bad = l.FindAll(x => x.Gap > 0.1f || x.Over > 0.1f || x.EdgeOff > 0.1f || x.DashErr > 0.3f || x.Step > 0.05f || x.TypeChange && !x.MapChange).Count;
                rep.Append(FormattableString.Invariant($"{kind}s: {l.Count} (in a bend > 10°: {bend}); not joined: {bad}; ribbon gap > 0.1 m: {gap}; overlap > 0.1 m: {over}; edge lines offset > 0.1 m: {edgeOff} of {marked} marked; centre dashes broken: {dash} of {dashN}; height step > 5 cm: {step}; line type change without the map: {type} (with the map: {typeMap})\n"));
                var ml = l.FindAll(x => x.Merged);
                rep.Append(FormattableString.Invariant($"  on a merged surface: {ml.Count}; ribbon gap > 0.1 m off them: {l.FindAll(x => !x.Merged && x.Gap > 0.1f).Count} (on them {ml.FindAll(x => x.Gap > 0.1f).Count}); overlap > 0.1 m off them: {l.FindAll(x => !x.Merged && x.Over > 0.1f).Count}\n"));
                var bendL = l.FindAll(x => x.Bend);
                if (kind == "joint" && bendL.Count > 0)
                    rep.Append(FormattableString.Invariant($"  in a bend: gap > 0.1 m {bendL.FindAll(x => x.Gap > 0.1f).Count}, overlap {bendL.FindAll(x => x.Over > 0.1f).Count}, edge offset {bendL.FindAll(x => x.EdgeOff > 0.1f).Count}; mean gap {Mean(bendL, x => x.Gap):0.00} m, mean overlap {Mean(bendL, x => x.Over):0.00} m\n"));
            }
            {
                var l = list.FindAll(x => x.Kind == "mouth");
                int gap = l.FindAll(x => x.MouthGap > 0.1f).Count, over = l.FindAll(x => x.MouthOver > 0.3f).Count, inside = l.FindAll(x => x.SideInside > 0.3f).Count;
                var marked = l.FindAll(x => x.MainMarked);
                int across = marked.FindAll(x => x.EdgeAcross).Count;
                int bad = l.FindAll(x => x.MouthGap > 0.1f || x.MouthOver > 0.3f || x.SideInside > 0.3f || x.EdgeAcross).Count;
                rep.Append(FormattableString.Invariant($"mouths: {l.Count} (on a marked main road {marked.Count}); not joined: {bad}; gap past the main edge > 0.1 m: {gap}; two surfaces (z-fight) > 0.3 m: {over}; side road's surface inside the main road's edge line > 0.3 m: {inside}; main edge line painted across the mouth: {across} of {marked.Count}\n"));
                // N302 §7.1: the priority road's edge line across a public side road dashed 2/2, past a private access solid.
                int pubN = marked.FindAll(x => !x.Access && x.EdgeMode >= -1).Count, pubDash = marked.FindAll(x => !x.Access && x.EdgeMode == 1).Count, pubBroken = marked.FindAll(x => !x.Access && x.EdgeMode == 0).Count;
                int accN = marked.FindAll(x => x.Access && x.EdgeMode >= -1).Count, accSolid = marked.FindAll(x => x.Access && (x.EdgeMode == 2 || x.EdgeMode == -1)).Count;
                rep.Append(FormattableString.Invariant($"  edge line across a mouth (N302 §7.1): public side roads {pubN}: dashed 2/2 {pubDash}, broken {pubBroken}; private accesses {accN}: solid {accSolid}\n"));
                rep.Append(FormattableString.Invariant($"  mean overlap {Mean(l, x => x.MouthOver):0.00} m, mean side surface inside {Mean(l, x => x.SideInside):0.00} m\n"));
                // The z-fight above counts two surfaces anywhere 20 m out along the side road (another junction, a dual carriageway); this
                // only where it starts within the junction (12 m of the node).
                rep.Append(FormattableString.Invariant($"  z-fight starting within 12 m of the node: {l.FindAll(x => x.MouthOver > 0.3f && x.OverAt >= 0 && x.OverAt < 12).Count}\n"));
                foreach (var (name, lo, hi) in new[] { ("2 (side road onto a through way)", 2, 2), ("3 (main road split at the node)", 3, 3), ("4-5", 4, 5), ("6+", 6, 99) })
                {
                    var g = l.FindAll(x => x.Arms >= lo && x.Arms <= hi);
                    rep.Append(FormattableString.Invariant($"  ways at the node {name}: {g.Count} mouths, z-fight > 0.3 m {g.FindAll(x => x.MouthOver > 0.3f).Count}, gap {g.FindAll(x => x.MouthGap > 0.1f).Count}, side inside {g.FindAll(x => x.SideInside > 0.3f).Count}\n"));
                }
            }
            {
                // Junctions: clean = under 0.5 m² of two surfaces and under 0.5 m² of carriageway without a surface within 12 m.
                var jcsv = new StringBuilder("key,E,N,lat,lon,ways,arms,kind,reason,overlap_area,gap_area,top_class,zfight_area\n");
                foreach (var r in jrows)
                {
                    var ll = Proj.ToLatLon(new Utm33(r.p.x, r.p.y));
                    jcsv.Append(string.Format(inv, "{0},{1:0.0},{2:0.0},{3:0.000000},{4:0.000000},{5},{6},{7},{8},{9:0.00},{10:0.00},{11},{12:0.00}\n", r.key, r.p.x, r.p.y, ll.Lat, ll.Lon, r.ways, r.arms, r.kind, r.reason?.Replace(',', ';') ?? "", r.over, r.gap, r.cls, r.zf));
                }
                File.WriteAllText(Path.Combine(outDir, "joins_junctions.csv"), jcsv.ToString());
                bool Clean((long key, double2 p, int ways, string kind, string reason, int arms, float over, float gap, byte cls, float zf) r) => r.over < 0.5f && r.gap < 0.5f;
                int clean = jrows.FindAll(r => Clean(r)).Count;
                float so = 0, sg = 0; foreach (var r in jrows) { so += r.over; sg += r.gap; }
                rep.Append(FormattableString.Invariant($"junction tables: {verdicts.Count} nodes, tiles disagreeing on {disagree}\n"));
                // Which verdicts disagree (a node one tile sees "beyond reach" or cut by its pad is not a fault of the other).
                var combos = new Dictionary<string, int>();
                foreach (var vs in verdicts.Values)
                {
                    if (vs.Count < 2) continue;
                    var l = new List<string>(vs); l.Sort(StringComparer.Ordinal);
                    string c = string.Join(" | ", l); combos[c] = combos.TryGetValue(c, out var cn) ? cn + 1 : 1;
                }
                var cl = new List<KeyValuePair<string, int>>(combos); cl.Sort((x, y) => y.Value.CompareTo(x.Value));
                for (int ci = 0; ci < cl.Count && ci < 8; ci++) rep.Append(FormattableString.Invariant($"  disagreeing {cl[ci].Value}: {cl[ci].Key}\n"));
                rep.Append(FormattableString.Invariant($"junctions: {jrows.Count}; clean (overlap and gap under 0.5 m² within {JunctionProbeR:0} m): {clean}; mean overlap area {(jrows.Count > 0 ? so / jrows.Count : 0):0.00} m², mean gap area {(jrows.Count > 0 ? sg / jrows.Count : 0):0.00} m²\n"));
                {
                    // With depth layers two surfaces lying on each other are drawn one over the other: what still flickers is the z-fight area.
                    float sz = 0; foreach (var r in jrows) sz += r.zf;
                    int zclean = jrows.FindAll(r => r.zf < 0.5f && r.gap < 0.5f).Count, zany = jrows.FindAll(r => r.zf >= 0.5f).Count;
                    rep.Append(FormattableString.Invariant($"  z-fight (same depth layer, within 2 cm): junctions with ≥ 0.5 m² {zany}; clean by z-fight and gap {zclean}; mean z-fight area {(jrows.Count > 0 ? sz / jrows.Count : 0):0.00} m²\n"));
                }
                var byKind = new SortedDictionary<string, (int n, int clean, float over, float gap)>(StringComparer.Ordinal);
                foreach (var r in jrows)
                {
                    string k = r.kind + (r.reason != null ? " (" + r.reason + ")" : "");
                    byKind.TryGetValue(k, out var v); byKind[k] = (v.n + 1, v.clean + (Clean(r) ? 1 : 0), v.over + r.over, v.gap + r.gap);
                }
                foreach (var kv in byKind) rep.Append(FormattableString.Invariant($"  {kv.Key}: {kv.Value.n}, clean {kv.Value.clean}, mean overlap {kv.Value.over / kv.Value.n:0.00} m², mean gap {kv.Value.gap / kv.Value.n:0.00} m²\n"));
                int fb = jrows.FindAll(r => r.kind == "Fallback").Count;
                rep.Append(FormattableString.Invariant($"  fallback rate {(jrows.Count > 0 ? 100.0 * fb / jrows.Count : 0):0.0} % ({fb} of {jrows.Count})\n"));
                foreach (var kv in pairKinds) rep.Append(FormattableString.Invariant($"  overlap {kv.Key}: {kv.Value:0} m²\n"));
                foreach (var (name, lo, hi) in new[] { ("2", 2, 2), ("3", 3, 3), ("4-5", 4, 5), ("6+", 6, 99) })
                {
                    var g = jrows.FindAll(r => r.ways >= lo && r.ways <= hi);
                    if (g.Count == 0) continue;
                    float go = 0; foreach (var r in g) go += r.over;
                    rep.Append(FormattableString.Invariant($"  ways at the node {name}: {g.Count}, clean {g.FindAll(r => Clean(r)).Count}, Priority {g.FindAll(r => r.kind == "Priority").Count}, mean overlap {go / g.Count:0.00} m²\n"));
                }
            }
            {
                File.WriteAllText(Path.Combine(outDir, "joins_giveway_missing.txt"), gwMissing.ToString());
                rep.Append(FormattableString.Invariant($"give-way lines (N302 §7.3, two-lane paved side arms of Priority nodes, not exits): {gwHave} of {gwWant} (stop lines from NVDB 204 among them: {gwStop}); on the wrong lane {gwWrongArm}\n"));
                foreach (var kv in patOk) rep.Append(FormattableString.Invariant($"centre line pattern (N302 Table 5.2) {kv.Key}: {kv.Value.ok} of {kv.Value.n} points right\n"));
                string Stats(List<float> l)
                {
                    if (l.Count == 0) return "none";
                    var s = new List<float>(l); s.Sort();
                    int sharp = s.FindAll(x => x <= 0).Count; var f = s.FindAll(x => x > 0);
                    if (f.Count == 0) return FormattableString.Invariant($"{s.Count} corners, all sharp");
                    float mean = 0; foreach (var x in f) mean += x; mean /= f.Count;
                    return FormattableString.Invariant($"{s.Count} corners, sharp {sharp}; fillets: mean {mean:0.0} m, median {f[f.Count / 2]:0.0}, p10 {f[f.Count / 10]:0.0}, p90 {f[f.Count * 9 / 10]:0.0}, max {f[f.Count - 1]:0.0}");
                }
                rep.Append("kerb radii: " + Stats(radii) + "\n");
                foreach (var kv in radiiByKind) rep.Append($"  {kv.Key}: {Stats(kv.Value)}\n");
            }
            // The four kinds for the before/after sheet: a town junction (most arms, residential), a T-junction on a main road
            // (class ≤ 3), a joint in a bend, a tile border — the worst of each.
            Join Worst(Predicate<Join> p, Func<Join, float> score)
            {
                Join best = null; float bs = -1;
                foreach (var j in list) if (p(j)) { float s = score(j); if (s > bs) { bs = s; best = j; } }
                return best;
            }
            var picks = new List<(string name, Join j)>
            {
                ("town_junction", Worst(j => j.Kind == "mouth" && j.Arms >= 4 && j.MainClass >= 4, j => j.MouthOver + j.SideInside + j.MouthGap + (j.EdgeAcross ? 2 : 0))),
                ("t_junction_main", Worst(j => j.Kind == "mouth" && j.MainClass <= 3 && j.MainMarked, j => j.MouthOver + j.SideInside + j.MouthGap + (j.EdgeAcross ? 2 : 0))),
                ("bend_joint", Worst(j => j.Kind == "joint" && j.Bend, j => j.Gap + j.Over + math.max(0, j.EdgeOff) + math.max(0, j.DashErr))),
                ("tile_edge", Worst(j => j.Kind == "border", j => j.Gap + j.Over + math.max(0, j.EdgeOff) + math.max(0, j.DashErr) + j.Step * 5)),
                // Junction kinds (2026-11-23): a T on a through way, a T on a main road split at the node, a crossing of four ways,
                // five or more, a side road onto a ring or tight bend (main turning > 25° within 8 m) — the worst of each.
                ("t_through", Worst(j => j.Kind == "mouth" && j.Arms == 2 && j.MainTurn < 15, j => j.MouthOver + j.SideInside + j.MouthGap + (j.EdgeAcross ? 2 : 0))),
                ("t_split_main", Worst(j => j.Kind == "mouth" && j.Arms == 3 && j.MainTurn < 15, j => j.MouthOver + j.SideInside + j.MouthGap + (j.EdgeAcross ? 2 : 0))),
                ("x_four", Worst(j => j.Kind == "mouth" && j.Arms == 4, j => j.MouthOver + j.SideInside + j.MouthGap + (j.EdgeAcross ? 2 : 0))),
                ("five_way", Worst(j => j.Kind == "mouth" && j.Arms >= 5, j => j.MouthOver + j.SideInside + j.MouthGap + (j.EdgeAcross ? 2 : 0))),
                ("ring_entry", Worst(j => j.Kind == "mouth" && j.MainTurn > 25, j => j.MouthOver + j.SideInside + j.MouthGap + (j.EdgeAcross ? 2 : 0))),
            };
            // P2 (2026-11-23): a crossing without a through road (a Y), a merge, a hairpin, a 50 zone and an 80 road, a give-way line.
            {
                Join Spot(double2 p, double2 dir, float y, string kind) => new Join { Kind = kind, P = p, Dir = dir, Y = y };
                (long key, double2 p, int ways, string kind, string reason, int arms, float over, float gap, byte cls, float zf) yRow = default; bool yAny = false;
                foreach (var r in jrows) if ((r.kind == "Crossing" || r.reason == "no through pair") && r.ways >= 3 && (!yAny || r.cls < yRow.cls)) { yRow = r; yAny = true; }
                if (yAny) picks.Add(("y_crossing", Spot(yRow.p, new double2(0, 1), 0, "y")));
                foreach (var r in jrows) if (r.reason != null && r.reason.StartsWith("merge") && r.cls <= 3) { picks.Add(("merge", Spot(r.p, new double2(0, 1), 0, "merge"))); break; }
                // The tightest bend of a two-lane way (turn over 20 m), a 50 km/h and an 80 km/h two-lane way's middle.
                double best = 0; (double2 p, double2 d, float y) hp = default, z50 = default, z80 = default; bool h50 = false, h80 = false;
                foreach (var id in raw.Keys)
                {
                    if (!graded.Contains(id)) continue;
                    var w = raw[id]; var spec = ProfileGrader.LaneSpecFor(w.Tags);
                    if (spec == null || !RoadConstants.IsTwoLane(HalfAt(id, Pts(id)[Pts(id).Count / 2]))) continue;
                    var pts = Pts(id); var hs = Hs(id);
                    for (int i = 4; i + 4 < pts.Count; i++)
                    {
                        if (!surveyed(pts[i])) continue;
                        double turn = math.acos(math.clamp(math.dot(math.normalizesafe(pts[i] - pts[i - 4]), math.normalizesafe(pts[i + 4] - pts[i])), -1, 1));
                        if (turn > best) { best = turn; hp = (pts[i], math.normalizesafe(pts[i + 1] - pts[i]), (float)hs[i] + Lift(id)); }
                    }
                    int mid = pts.Count / 2;
                    if (pts.Count > 30 && surveyed(pts[mid]))
                    {
                        if (w.Maxspeed == 50 && !h50) { z50 = (pts[mid], math.normalizesafe(pts[mid + 1] - pts[mid]), (float)hs[mid] + Lift(id)); h50 = true; }
                        if (w.Maxspeed == 80 && !h80) { z80 = (pts[mid], math.normalizesafe(pts[mid + 1] - pts[mid]), (float)hs[mid] + Lift(id)); h80 = true; }
                    }
                }
                if (best > 0) picks.Add(("hairpin", Spot(hp.p, hp.d, hp.y, "hairpin")));
                if (h50) picks.Add(("zone50", Spot(z50.p, z50.d, z50.y, "zone50")));
                if (h80) picks.Add(("road80", Spot(z80.p, z80.d, z80.y, "road80")));
                if (gwSpots.Count > 0) picks.Add(("give_way", Spot(gwSpots[0].p, gwSpots[0].dir, gwSpots[0].y, "give_way")));
            }
            var spots = new StringBuilder();
            foreach (var (name, j) in picks)
                if (j != null) spots.Append(string.Format(inv, "{0} {1:0.0} {2:0.0} {3:0.###} {4:0.###} {5:0.0} {6} {7}\n", name, j.P.x, j.P.y, j.Dir.x, j.Dir.y, j.Y, j.A, j.B));
            File.WriteAllText(Path.Combine(outDir, "joins_spots.txt"), spots.ToString());
            rep.Append("spots (name E N dirE dirN roadY a b):\n").Append(spots);
            File.WriteAllText(Path.Combine(outDir, "joins.txt"), rep.ToString());
            Debug.Log("PreviewShots joins:\n" + rep);
            JoinShots(joinSpotsFile != null && File.Exists(joinSpotsFile) ? File.ReadAllText(joinSpotsFile) : spots.ToString());
            jMeshes = null; jGrid = null; jTables.Clear(); jLines.Clear();
        }

        static float Mean(List<Join> l, Func<Join, float> f) { if (l.Count == 0) return 0; float s = 0; foreach (var j in l) s += f(j); return s / l.Count; }

        /// <summary>Two shots per join: low along the road from 14 m back, and from above at 16 m.</summary>
        static void JoinShots(string text)
        {
            var inv = CultureInfo.InvariantCulture;
            foreach (var line in text.Split('\n'))
            {
                var v = line.Trim().Split(' ');
                if (v.Length < 6) continue;
                var at = FloatingOrigin.ToWorldXZ(new Utm33(double.Parse(v[1], inv), double.Parse(v[2], inv)));
                var dir = math.normalizesafe(new float2(float.Parse(v[3], inv), float.Parse(v[4], inv)), new float2(0, 1));
                float y = float.Parse(v[5], inv);
                if (y == 0) y = world.HeightAt(at);   // a hand-made spot without the road height
                var side = new float2(dir.y, -dir.x);
                void LookY(float2 from, float fy, float2 to, float ty) { ClearLineup(); var pf = new Vector3(from.x, fy, from.y); cam.transform.position = pf; cam.transform.rotation = Quaternion.LookRotation(new Vector3(to.x, ty, to.y) - pf, Vector3.up); }
                // The driver's eye on a carriageway: the point 14 m back, moved onto the nearest road's carriageway (its right half) when it
                // lies off it (the spots' fixed direction, and roads drawn at their real width since 2026-11-25), at that road's height.
                var eye = at - dir * 14 + side * 1.5f; float eyeY = y;
                if (world.Roads != null && world.Roads.Nearest(FloatingOrigin.ToUtm(eye), 25, RoadLayer.Ground, out var eh))
                {
                    var c = FloatingOrigin.ToWorldXZ(new Utm33(eh.Point.x, eh.Point.y));
                    var off = eye - c; float d = math.length(off), keep = math.max(0f, eh.Half * 0.5f);
                    if (d > keep && d > 1e-3f) eye = c + off / d * keep;
                    eyeY = eh.RoadY + RoadConstants.RoadLift;
                }
                shots.Enqueue(($"join_{v[0]}_along", () => LookY(eye, eyeY + 2.2f, at + dir * 6, y)));
                shots.Enqueue(($"join_{v[0]}_above", () => LookY(at - dir * 9 + side * 4, y + 16f, at + dir * 1, y)));
            }
        }
    }
}
