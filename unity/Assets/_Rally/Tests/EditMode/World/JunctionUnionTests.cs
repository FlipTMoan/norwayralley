using System.Collections.Generic;
using NUnit.Framework;
using Rally.Core;
using Rally.Geo;
using Rally.Roads;
using Rally.World;
using Unity.Mathematics;
using UnityEngine;

namespace Rally.Tests.World
{
    /// <summary>
    /// Junction clusters merged into one surface (tasks/plan_20261128_junction_union.md, RibbonMesh.Union): the union of the runs'
    /// carriageways and the junction pieces, closed, triangulated with its holes; cuts that are the ribbons' own cross-sections; the car's
    /// ground on the drawn triangles; the markings run on over it as overlays.
    /// </summary>
    public class JunctionUnionTests
    {
        static float Flat(Utm33 p) => 100f;
        static readonly TileKey Key = new TileKey(TileKind.Coarse, 0, 0);

        static RoadWay Way(long id, string kind, float width, bool oneway, params double[] en)
        {
            var w = new RoadWay { Id = id };
            w.Tags["highway"] = kind;
            w.Tags["surface"] = "asphalt";
            w.Tags["width"] = width.ToString(System.Globalization.CultureInfo.InvariantCulture);
            if (oneway) w.Tags["oneway"] = "yes";
            for (int i = 0; i + 1 < en.Length; i += 2) w.Nodes.Add(new Utm33(en[i], en[i + 1]));
            return w;
        }

        static RoadGraphData Data(params RoadWay[] ways) { var d = new RoadGraphData(); d.Ways.AddRange(ways); return d; }

        /// <summary>A split carriageway (two one-way primaries 7 m apart, 6 m wide each: their carriageways touch) crossed by a 7 m secondary:
        /// two nodes 7 m apart, a cluster of pieces whose joining way ran on under them.</summary>
        static RoadGraphData SplitCarriageway() => Data(
            Way(1, "primary", 6, true, 300, 500, 400, 500, 500, 500, 600, 500, 700, 500),
            Way(2, "primary", 6, true, 700, 507, 600, 507, 500, 507, 400, 507, 300, 507),
            Way(3, "secondary", 7, false, 500, 400, 500, 450, 500, 500, 500, 507, 500, 560, 500, 610));

        /// <summary>Three service ways 3.5 m wide, 5 m apart (1.5 m gaps), off a residential road (Drammen's ring entry, simplified).</summary>
        static RoadGraphData ThreeParallelWays() => Data(
            Way(10, "residential", 5, false, 350, 500, 450, 500, 490, 500, 495, 500, 500, 500, 550, 500, 650, 500),
            Way(11, "service", 3.5f, false, 490, 500, 490, 530, 490, 560),
            Way(12, "service", 3.5f, false, 495, 500, 495, 530, 495, 560),
            Way(13, "service", 3.5f, false, 500, 500, 500, 530, 500, 560));

        /// <summary>A split carriageway (two one-way primaries 11 m apart, 6 m wide: a median 5 m wide) crossed by two roads 20 m apart: four
        /// nodes in a cluster, the median between the crossings enclosed — an island, a hole of the merged surface.</summary>
        static RoadGraphData Island() => Data(
            Way(20, "primary", 6, true, 300, 500, 400, 500, 500, 500, 520, 500, 620, 500, 720, 500),
            Way(21, "primary", 6, true, 720, 511, 620, 511, 520, 511, 500, 511, 400, 511, 300, 511),
            Way(22, "secondary", 7, false, 500, 400, 500, 450, 500, 500, 500, 511, 500, 560, 500, 610),
            Way(23, "secondary", 7, false, 520, 400, 520, 450, 520, 500, 520, 511, 520, 560, 520, 610));

        sealed class Built { public Mesh Mesh; public List<RoadPolyline> Lines; public RoadGraph Roads; }
        static List<RoadJunction> table;

        static Built Build(RoadGraphData d, System.Func<Utm33, float> ground = null)
        {
            var roads = new RoadGraph();
            var lines = roads.SetTile(Key, d, ground ?? Flat);
            var old = RibbonMesh.JunctionsBuilt;
            RibbonMesh.JunctionsBuilt = (own, js, l) => table = js;
            Mesh mesh;
            try { mesh = RibbonMesh.Build(lines, Key.Origin); } finally { RibbonMesh.JunctionsBuilt = old; }
            roads.SetJunctionSurfaces(Key, RibbonMesh.LastJunctionSurfaces);
            JunctionMeshTests.Dump(mesh, Key.Origin, "union_" + d.Ways[0].Id);
            return new Built { Mesh = mesh, Lines = lines, Roads = roads };
        }

        struct Tri { public Vector3 A, B, C; public float TagA, U, LayerA; public bool Junction; }

        static List<Tri> Tris(Mesh m)
        {
            var v = m.vertices; var t = m.triangles; var uv = m.uv;
            var uv1 = new List<Vector2>(); m.GetUVs(1, uv1); var uv3 = new List<Vector2>(); m.GetUVs(3, uv3);
            var l = new List<Tri>(t.Length / 3);
            for (int i = 0; i < t.Length; i += 3)
                l.Add(new Tri
                {
                    A = v[t[i]], B = v[t[i + 1]], C = v[t[i + 2]], TagA = uv3[t[i]].y, LayerA = uv3[t[i]].x, Junction = uv1[t[i]].y < 0,
                    U = math.min(uv[t[i]].x, math.min(uv[t[i + 1]].x, uv[t[i + 2]].x)),
                });
            return l;
        }

        static bool IsBase(Tri t) => math.abs(t.TagA - RibbonMesh.UnionTag) < 0.01f;
        static bool IsOverlay(Tri t) => math.abs(t.TagA - RibbonMesh.OverlayTag) < 0.01f;

        /// <summary>Heights of every surface over p (local x, z), and which kind it is.</summary>
        static List<(float y, Tri t)> Over(List<Tri> tris, double2 p)
        {
            var l = new List<(float, Tri)>();
            foreach (var t in tris)
            {
                double2 a = new double2(t.A.x, t.A.z), b = new double2(t.B.x, t.B.z), c = new double2(t.C.x, t.C.z);
                double2 v0 = b - a, v1 = c - a, v2 = p - a;
                double den = v0.x * v1.y - v1.x * v0.y;
                if (math.abs(den) < 1e-12) continue;
                double w1 = (v2.x * v1.y - v1.x * v2.y) / den, w2 = (v0.x * v2.y - v2.x * v0.y) / den, w0 = 1 - w1 - w2;
                if (w0 < -1e-7 || w1 < -1e-7 || w2 < -1e-7) continue;
                l.Add(((float)(t.A.y * w0 + t.B.y * w1 + t.C.y * w2), t));
            }
            return l;
        }

        static double2 Local(double2 p) => p - new double2(Key.Origin.E, Key.Origin.N);

        static void Destroy(Built b) { if (b.Mesh != null) Object.DestroyImmediate(b.Mesh); }

        /// <summary>The last build's clusters and why each did not merge.</summary>
        static string Why()
        {
            var sb = new System.Text.StringBuilder();
            foreach (var (at, nodes, runs, fail) in RibbonMesh.LastUnions) sb.Append($"[{at} nodes {nodes} runs {runs}: {fail}] ");
            foreach (var kv in RibbonMesh.LastUnionWhy) sb.Append($"<seed {kv.Key}: {kv.Value}> ");
            if (table != null) foreach (var j in table) sb.Append($"{{{j.P} {j.Kind} {j.Reason} arms {j.Arms.Count}}} ");
            return sb.ToString();
        }

        /// <summary>Two slip roads side by side, 20 m from a trunk road's junction: hung on that junction where they lie at its height, not where they lie 8 m
        /// under it (58.14764, 7.98747: one surface from the trunk road down to the slip roads, 186 % steep).</summary>
        [Test]
        public void SlipRoadsWellBelowAJunction_AreNotMergedWithIt()
        {
            RoadGraphData Two() => Data(
                Way(30, "trunk", 8, false, 300, 500, 400, 500, 500, 500, 600, 500, 700, 500),
                Way(31, "secondary", 7, false, 500, 500, 500, 450, 500, 400),
                Way(32, "tertiary", 4, true, 300, 520, 400, 520, 500, 520, 600, 520, 700, 520),
                Way(33, "tertiary", 4, true, 300, 524.5, 400, 524.5, 500, 524.5, 600, 524.5, 700, 524.5));
            var b = Build(Two()); try { Assert.Greater(RibbonMesh.LastUnionWhy.Count, 0, "at one height: hung on the junction, as before"); } finally { Destroy(b); }
            b = Build(Two(), p => p.N > 512 ? 92f : 100f); try { Assert.AreEqual(0, RibbonMesh.LastUnionWhy.Count, "8 m lower: " + Why()); } finally { Destroy(b); }
        }

        // ---- The outline ----------------------------------------------------------------------------------------------------------

        static bool SegCross(double2 a, double2 b, double2 c, double2 d)
        {
            double O(double2 p, double2 q, double2 r) => (q.x - p.x) * (r.y - p.y) - (q.y - p.y) * (r.x - p.x);
            double o1 = O(a, b, c), o2 = O(a, b, d), o3 = O(c, d, a), o4 = O(c, d, b);
            return (o1 > 1e-9 && o2 < -1e-9 || o1 < -1e-9 && o2 > 1e-9) && (o3 > 1e-9 && o4 < -1e-9 || o3 < -1e-9 && o4 > 1e-9);
        }

        static double Area(double2[] r) { double a = 0; for (int i = 0; i < r.Length; i++) { var p = r[i]; var q = r[(i + 1) % r.Length]; a += p.x * q.y - q.x * p.y; } return a * 0.5; }

        /// <summary>Every merged outline is a valid polygon: no ring crosses itself or another, outer rings run counter-clockwise and holes
        /// clockwise; the island between the two forks is kept as a hole.</summary>
        [Test]
        public void Outline_IsValid_HolesKept()
        {
            foreach (var d in new[] { SplitCarriageway(), ThreeParallelWays(), Island() })
            {
                var b = Build(d);
                try
                {
                    var rings = RibbonMesh.LastUnionRings;
                    Assert.Greater(rings.Count, 0, $"case {d.Ways[0].Id}: merged ({Why()})");
                    for (int x = 0; x < rings.Count; x++)
                    {
                        var r = rings[x].ring;
                        Assert.GreaterOrEqual(r.Length, 3);
                        Assert.AreEqual(rings[x].hole, Area(r) < 0, $"case {d.Ways[0].Id} ring {x}: outer counter-clockwise, hole clockwise");
                        for (int y = x; y < rings.Count; y++)
                        {
                            var q = rings[y].ring;
                            for (int i = 0; i < r.Length; i++)
                                for (int k = 0; k < q.Length; k++)
                                {
                                    if (x == y && (k == i || k == (i + 1) % r.Length || (k + 1) % q.Length == i)) continue;
                                    Assert.IsFalse(SegCross(r[i], r[(i + 1) % r.Length], q[k], q[(k + 1) % q.Length]), $"case {d.Ways[0].Id}: rings {x}/{y} cross at {r[i]}");
                                }
                        }
                    }
                    if (d.Ways[0].Id == 20)
                    {
                        bool island = false;
                        foreach (var (r, hole) in rings) if (hole && -Area(r) > 15) island = true;
                        Assert.IsTrue(island, "the island between the forks is a hole");
                    }
                }
                finally { Destroy(b); }
            }
        }

        // ---- The cuts -------------------------------------------------------------------------------------------------------------

        /// <summary>Where a run leaves the merged surface, the surface's corner vertices are the ribbon's own end cross-section (rows 2 and 3)
        /// to under 1 mm, in place and height, and the ribbon has its vertices there too.</summary>
        [Test]
        public void Cuts_AreTheRibbonCrossSections()
        {
            foreach (var d in new[] { SplitCarriageway(), ThreeParallelWays(), Island() })
            {
                var b = Build(d);
                try
                {
                    var v = b.Mesh.vertices; var uv0 = b.Mesh.uv; var uv3 = new List<Vector2>(); b.Mesh.GetUVs(3, uv3);
                    Assert.Greater(RibbonMesh.LastUnionCuts.Count, 0, $"case {d.Ways[0].Id}: cut runs ({Why()})");
                    foreach (var (l, r, yl, yr) in RibbonMesh.LastUnionCuts)
                        foreach (var (p, y) in new[] { (l, yl), (r, yr) })
                        {
                            var lp = Local(p);
                            bool onBase = false, onRibbon = false;
                            for (int i = 0; i < v.Length; i++)
                            {
                                if (math.abs(v[i].x - lp.x) > 1e-3 || math.abs(v[i].z - lp.y) > 1e-3) continue;
                                if (math.abs(uv3[i].y - RibbonMesh.UnionTag) < 0.01f && uv0[i].x > -1e-3f) { onBase = true; Assert.AreEqual(y, v[i].y, 1e-3, $"case {d.Ways[0].Id}: the surface's corner height at {p}"); }
                                else if (math.abs(uv3[i].y - RibbonMesh.OverlayTag) > 0.01f && math.abs(v[i].y - y) < 1e-3) onRibbon = true;
                            }
                            Assert.IsTrue(onBase, $"case {d.Ways[0].Id}: a surface vertex at the cut corner {p}");
                            Assert.IsTrue(onRibbon, $"case {d.Ways[0].Id}: the ribbon ends at the cut corner {p}");
                        }
                }
                finally { Destroy(b); }
            }
        }

        // ---- The triangles --------------------------------------------------------------------------------------------------------

        /// <summary>Every triangle of the merged surface and its overlays faces up as the ribbon's do (Unity's front face), none is flat.</summary>
        [Test]
        public void Triangles_FaceUp()
        {
            foreach (var d in new[] { SplitCarriageway(), ThreeParallelWays(), Island() })
            {
                var b = Build(d);
                try
                {
                    var tris = Tris(b.Mesh);
                    int ribbonUp = 0, ribbonDown = 0, n = 0;
                    foreach (var t in tris)
                    {
                        float ny = Vector3.Cross(t.B - t.A, t.C - t.A).y;
                        if (!IsBase(t) && !IsOverlay(t)) { if (ny > 0) ribbonUp++; else if (ny < 0) ribbonDown++; continue; }
                        n++;
                        Assert.Greater(ny, 0f, $"case {d.Ways[0].Id}: a merged triangle faces up as the ribbon's ({t.A})");
                    }
                    Assert.Greater(n, 0);
                    Assert.Greater(ribbonUp, 10 * ribbonDown, "the ribbon's own triangles face up (the convention checked; a fold in a tight fork aside)");
                }
                finally { Destroy(b); }
            }
        }

        // ---- The car's ground -----------------------------------------------------------------------------------------------------

        /// <summary>On the merged surface the car's ground (the junction patches the road graph holds) is the drawn triangles' height to under
        /// 1 cm, on a 0.5 m grid over the whole surface.</summary>
        [Test]
        public void CarGround_IsTheDrawnSurface()
        {
            foreach (var d in new[] { SplitCarriageway(), ThreeParallelWays(), Island() })
            {
                var b = Build(d);
                try
                {
                    var tris = Tris(b.Mesh);
                    var baseTris = tris.FindAll(t => IsBase(t) && t.U >= -1e-3f);
                    var overTris = tris.FindAll(IsOverlay);
                    float2 lo = float.MaxValue, hi = float.MinValue;
                    foreach (var t in baseTris) foreach (var p in new[] { t.A, t.B, t.C }) { lo = math.min(lo, new float2(p.x, p.z)); hi = math.max(hi, new float2(p.x, p.z)); }
                    int n = 0;
                    for (double x = lo.x + 0.13; x <= hi.x; x += 0.5)
                        for (double z = lo.y + 0.17; z <= hi.y; z += 0.5)
                        {
                            var hits = Over(baseTris, new double2(x, z));
                            if (hits.Count == 0) continue;
                            n++;
                            Assert.IsTrue(b.Roads.JunctionSurfaceAt(new Utm33(Key.Origin.E + x, Key.Origin.N + z), out float y, out _), $"case {d.Ways[0].Id}: the car's ground is the surface at ({x:0.0}, {z:0.0})");
                            // The markings overlays (DecalLift over the surface, opaque) are the ground where they lie (tyres, 2026-12-12).
                            float top = hits[0].y;
                            foreach (var h in Over(overTris, new double2(x, z))) top = math.max(top, h.y);
                            Assert.AreEqual(top, y, 0.01, $"case {d.Ways[0].Id}: the car's ground at ({x:0.0}, {z:0.0})");
                        }
                    Assert.Greater(n, 50, $"case {d.Ways[0].Id}: merged ({Why()})");
                }
                finally { Destroy(b); }
            }
        }

        // ---- The markings ---------------------------------------------------------------------------------------------------------

        /// <summary>A through run's markings run on over the surface: at its cut the overlay starts on the ribbon's end cross-section (edge rows
        /// within 2 cm), with the ribbon's along coordinate there (the dash phase) and its marking code.</summary>
        [Test]
        public void Markings_ContinueAcrossTheCuts()
        {
            var b = Build(SplitCarriageway());
            try
            {
                var m = b.Mesh; var v = m.vertices; var uv = m.uv;
                var uv1 = new List<Vector2>(); m.GetUVs(1, uv1); var uv3 = new List<Vector2>(); m.GetUVs(3, uv3);
                int matched = 0;
                for (int i = 0; i < v.Length; i++)
                {
                    if (math.abs(uv3[i].y - RibbonMesh.OverlayTag) > 0.01f || uv1[i].y < 0) continue;   // the through runs' overlays
                    if (math.abs(uv[i].x) > 1e-3f && math.abs(uv[i].x - 1) > 1e-3f) continue;   // their edge rows
                    // A ribbon vertex of the same row at the same place: the run's end at its cut.
                    for (int k = 0; k < v.Length; k++)
                    {
                        if (k == i || math.abs(uv3[k].y - RibbonMesh.OverlayTag) < 0.01f || math.abs(uv3[k].y - RibbonMesh.UnionTag) < 0.01f || uv1[k].y < 0) continue;
                        if (math.abs(uv[k].x - uv[i].x) > 1e-3f) continue;
                        if (math.distance(new float2(v[k].x, v[k].z), new float2(v[i].x, v[i].z)) > 0.02f) continue;
                        Assert.AreEqual(uv[k].y, uv[i].y, 1e-3f, "the along coordinate (dash phase) runs on");
                        Assert.AreEqual(JunctionMeshTestsCode(uv1[k].x), JunctionMeshTestsCode(uv1[i].x), "the marking code runs on");
                        Assert.AreEqual(uv1[k].x - 16 * JunctionMeshTestsCode(uv1[k].x), uv1[i].x - 16 * JunctionMeshTestsCode(uv1[i].x), 1e-3f, "the half width");
                        matched++;
                    }
                }
                Assert.GreaterOrEqual(matched, 4, "both edge rows at both cuts of the through carriageway");
            }
            finally { Destroy(b); }
        }

        static int JunctionMeshTestsCode(float uv1x) => (int)math.floor(uv1x / 16 + 1e-4f);

        // ---- Medians ----------------------------------------------------------------------------------------------------------------

        /// <summary>
        /// A dual road (two one-way halves, a 4 m median between their carriageways) with side roads joining each half: the median is a
        /// mapped feature and stays ground — no merged surface is drawn on its middle line (shoulders may reach into it).
        /// </summary>
        [Test]
        public void DualRoad_MedianStays()
        {
            var d = Data(
                Way(30, "primary", 6, true, 300, 500, 400, 500, 500, 500, 600, 500, 700, 500),
                Way(31, "primary", 6, true, 700, 510, 600, 510, 500, 510, 400, 510, 300, 510),
                Way(32, "secondary", 7, false, 500, 610, 500, 560, 500, 510),
                Way(33, "secondary", 7, false, 520, 400, 520, 450, 520, 500));
            var b = Build(d);
            try
            {
                var tris = Tris(b.Mesh);
                for (double x = 460.13; x <= 560; x += 0.5)
                {
                    var paved = Over(tris, Local(new double2(x, 505))).FindAll(h => IsBase(h.t) && h.t.U >= -1e-3f);
                    Assert.AreEqual(0, paved.Count, $"median paved at x {x:0.0} ({Why()})");
                }
            }
            finally { Destroy(b); }
        }

        // ---- One surface ----------------------------------------------------------------------------------------------------------

        /// <summary>
        /// A split carriageway crossed by a road, and three service ways side by side: on the merged surface there is one surface — no ribbon,
        /// piece or paved gap under or over it (only the overlays, 3 cm up, a layer over) — and no hole where any of the carriageways is.
        /// </summary>
        [TestCase(1L)]
        [TestCase(10L)]
        public void Cluster_IsOneSurface(long which)
        {
            var d = which == 1 ? SplitCarriageway() : ThreeParallelWays();
            var b = Build(d);
            try
            {
                var tris = Tris(b.Mesh);
                var baseTris = tris.FindAll(t => IsBase(t) && t.U >= -1e-3f);
                Assert.Greater(baseTris.Count, 0, "merged");
                int n = 0;
                float2 lo = float.MaxValue, hi = float.MinValue;
                foreach (var t in baseTris) foreach (var p in new[] { t.A, t.B, t.C }) { lo = math.min(lo, new float2(p.x, p.z)); hi = math.max(hi, new float2(p.x, p.z)); }
                for (double x = lo.x + 0.13; x <= hi.x; x += 0.5)
                    for (double z = lo.y + 0.17; z <= hi.y; z += 0.5)
                    {
                        var p = new double2(x, z);
                        var hits = Over(tris, p);
                        var onBase = hits.FindAll(h => IsBase(h.t) && h.t.U >= -1e-3f);
                        if (onBase.Count == 0) continue;
                        n++;
                        Assert.AreEqual(1, onBase.Count, $"one surface at ({x:0.0}, {z:0.0}) ({Why()})");
                        foreach (var h in hits)
                        {
                            if (IsBase(h.t)) continue;
                            Assert.IsTrue(IsOverlay(h.t), $"nothing else drawn on the surface at ({x:0.0}, {z:0.0}): {h.t.TagA} layer {h.t.LayerA} y {h.y:0.000} vs {onBase[0].y:0.000} ({Why()})");
                            Assert.AreEqual(onBase[0].y + 0.03f, h.y, 0.02f, "an overlay 3 cm over it");
                        }
                    }
                Assert.Greater(n, 100);
                // No hole where a carriageway is: every centre-line sample of every run near the cluster has some surface.
                foreach (var l in b.Lines)
                    foreach (var q in l.Samples)
                    {
                        var lp = Local(q.P);
                        if (lp.x < lo.x || lp.x > hi.x || lp.y < lo.y || lp.y > hi.y) continue;
                        Assert.Greater(Over(tris, lp).Count, 0, $"a surface on way {l.Id} at {q.P}");
                    }
            }
            finally { Destroy(b); }
        }
    }
}
