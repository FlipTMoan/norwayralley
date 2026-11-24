using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using NUnit.Framework;
using Rally.Core;
using Rally.Geo;
using Rally.Roads;
using Rally.World;
using Unity.Mathematics;
using UnityEngine;
using static Rally.Tests.World.RoadJoinTests;

namespace Rally.Tests.World
{
    /// <summary>
    /// Smooth crossings P2 (plan_20261122_smooth_crossings, norms_20261123_vegvesen_roads): true corner fillets and junction polygons, and
    /// the N302 markings. P1 drew a side road's corners as its own ribbon flaring toward the main road's shoulder line, capped on the acute
    /// side (a bare wedge at oblique entries), with one centre line pattern everywhere and the main road's edge line broken at every mouth.
    /// </summary>
    public class JunctionMeshTests
    {
        static float Flat(Utm33 p) => 100f;
        static readonly TileKey Key = new TileKey(TileKind.Coarse, 0, 0);
        const float HalfM = RoadConstants.TwoLaneHalf, Sh = RoadConstants.RoadShoulder;
        const double Off = 0.0371;

        static RoadWay Way(long id, string kind, params double[] en)
        {
            var w = new RoadWay { Id = id };
            w.Tags["highway"] = kind;
            w.Tags["surface"] = "asphalt";
            for (int i = 0; i + 1 < en.Length; i += 2) w.Nodes.Add(new Utm33(en[i], en[i + 1]));
            return w;
        }

        static RoadGraphData Data(params RoadWay[] ways) { var d = new RoadGraphData(); d.Ways.AddRange(ways); return d; }

        /// <summary>A side road of <paramref name="sideKind"/> from the north at <paramref name="deg"/>° ending at (500, 500) on a secondary road
        /// west–east (one way through the node).</summary>
        static RoadGraphData Tee(string sideKind, double deg, string mainKind = "secondary")
        {
            var d = new double2(math.cos(math.radians(deg)), math.sin(math.radians(deg)));
            var far = new double2(500, 500) + d * 100; var mid = new double2(500, 500) + d * 50;
            return Data(Way(1, mainKind, 300, 500, 400, 500, 500, 500, 600, 500, 700, 500), Way(9, sideKind, far.x, far.y, mid.x, mid.y, 500, 500));
        }

        static Mesh Build(RoadGraphData d, string dump = null)
        {
            var mesh = RibbonMesh.Build(new RoadGraph().SetTile(Key, d, Flat), Key.Origin);
            if (dump != null) Dump(mesh, Key.Origin, dump);
            return mesh;
        }

        /// <summary>With RALLY_MESH_DUMP set: the mesh as text (vertices with UV0–2, triangles by sub-mesh) for a look from outside Unity.</summary>
        internal static void Dump(Mesh m, Utm33 origin, string name)
        {
            var dir = System.Environment.GetEnvironmentVariable("RALLY_MESH_DUMP");
            if (string.IsNullOrEmpty(dir) || m == null) return;
            Directory.CreateDirectory(dir);
            var sb = new StringBuilder();
            var v = m.vertices; var uv = new List<Vector2>(); var uv1 = new List<Vector2>(); var uv2 = new List<Vector2>();
            m.GetUVs(0, uv); m.GetUVs(1, uv1); m.GetUVs(2, uv2);
            for (int i = 0; i < v.Length; i++)
                sb.Append(string.Format(CultureInfo.InvariantCulture, "v {0:R} {1:R} {2:R} {3:R} {4:R} {5:R} {6:R} {7:R} {8:R}\n", origin.E + v[i].x, origin.N + v[i].z, v[i].y, uv[i].x, uv[i].y, uv1[i].x, uv1[i].y, uv2[i].x, uv2[i].y));
            for (int sm = 0; sm < m.subMeshCount; sm++) { var t = m.GetTriangles(sm); for (int i = 0; i < t.Length; i += 3) sb.Append($"t {t[i]} {t[i + 1]} {t[i + 2]} {sm}\n"); }
            File.WriteAllText(Path.Combine(dir, name + ".txt"), sb.ToString());
        }

        static int Count(Mesh m, double2 p) => At(m, Key.Origin, p).Count;

        /// <summary>Build, and the junction table the build planned with (kinds after planning: a node that cannot be cut is Fallback there).</summary>
        static Mesh BuildWithTable(List<RoadPolyline> lines, out List<RoadJunction> table)
        {
            List<RoadJunction> got = null;
            var old = RibbonMesh.JunctionsBuilt;
            RibbonMesh.JunctionsBuilt = (own, js, l) => got = js;
            try { var m = RibbonMesh.Build(lines, Key.Origin); table = got; return m; }
            finally { RibbonMesh.JunctionsBuilt = old; }
        }

        // ---- Fillets -----------------------------------------------------------------------------------------------------------

        /// <summary>
        /// A tertiary road meeting a secondary road at 90° and 60°: the corners are circles tangent to both carriageway edges with the norm's
        /// radius clamped to the carved band (rural junction: the 2R-R-3R curve's single-arc equivalent, 16 m, clamped to 6.8 m at 90°).
        /// On the arc's middle the kerb; 0.3 m in, the road; 0.3 m out, the shoulder; 2.3 m out (past the skirt), nothing.
        /// </summary>
        [TestCase(90.0)]
        [TestCase(60.0)]
        [TestCase(120.0)]
        public void Tee_CornersAreFilletsOfTheNormRadius(double deg)
        {
            var mesh = Build(Tee("tertiary", deg), $"tee_tertiary_{deg:0}");
            try
            {
                var d = new double2(math.cos(math.radians(deg)), math.sin(math.radians(deg)));
                foreach (int sg in new[] { 1, -1 })
                {
                    // Side road's edge on this side (sg = +1: its left looking out, toward −x for a road going north) and the main road's edge.
                    var nL = new double2(-d.y, d.x) * sg;
                    var tC = new double2(math.sign(nL.x), 0);            // along the main road's edge toward this corner
                    double theta = math.acos(math.dot(d, tC));          // the corner's angle
                    float r = math.min(RoadMarkings.KerbRadius("tertiary", 3, 2, 60), RoadMarkings.CarveMaxRadius(theta));
                    // The corner X of the two edges, the circle's centre on the bisector at r / sin(θ/2), the arc's middle r before it.
                    var xEdge = IntersectLines(new double2(500, 500) + nL * HalfM, d, new double2(500, 500 + HalfM), tC);
                    var bis = math.normalize(d + tC);
                    var c = xEdge + bis * (r / math.sin(theta / 2));
                    var mid = c - bis * r;
                    var hits = At(mesh, Key.Origin, mid - bis * 0.3);
                    Assert.AreEqual(1, hits.Count, $"{deg}° side {sg}: the road 0.3 m inside the fillet's middle (r {r:0.00})");
                    Assert.Less(math.abs(hits[0].Kerb - 0.3f), 0.12f, $"{deg}° side {sg}: 0.3 m inside the kerb there (kerb {hits[0].Kerb:0.00})");
                    var sh = At(mesh, Key.Origin, mid + bis * 0.3);
                    Assert.AreEqual(1, sh.Count, $"{deg}° side {sg}: the shoulder outside the kerb");
                    Assert.Less(sh[0].Kerb, 0f, "outside the kerb");
                    Assert.AreEqual(0, Count(mesh, mid + bis * (Sh + RibbonMesh.SkirtOut + 0.3)), $"{deg}° side {sg}: nothing past the skirt");
                }
            }
            finally { Object.DestroyImmediate(mesh); }
        }

        static double2 IntersectLines(double2 p, double2 dp, double2 q, double2 dq)
        {
            double den = dp.x * dq.y - dp.y * dq.x;
            double t = ((q.x - p.x) * dq.y - (q.y - p.y) * dq.x) / den;
            return p + dp * t;
        }

        /// <summary>
        /// One surface everywhere over a T (main carriageway and shoulder band ±25 m, the side road to 25 m out, both fillets), no hole at the
        /// cut or along the main road's edge (the seams), and the polygon's height continuous with both ribbons there.
        /// </summary>
        [TestCase("tertiary", 90.0)]
        [TestCase("tertiary", 60.0)]
        [TestCase("residential", 90.0)]
        [TestCase("residential", 55.0)]
        [TestCase("service", 75.0)]
        public void Tee_OneSurface_SeamsClosed(string sideKind, double deg)
        {
            var mesh = Build(Tee(sideKind, deg), $"tee_{sideKind}_{deg:0}");
            try
            {
                var d = new double2(math.cos(math.radians(deg)), math.sin(math.radians(deg)));
                var n = new double2(-d.y, d.x);
                float halfS = ProfileGrader.LaneSpecFor(new Dictionary<string, string> { ["highway"] = sideKind }).Value.Half;
                var bad = new List<string>();
                void Probe(double2 p, string what)
                {
                    var h = At(mesh, Key.Origin, p);
                    if (h.Count != 1) bad.Add($"{what} {h.Count}@({p.x - 500:0.00}, {p.y - 500:0.00})");
                }
                for (double y = -HalfM + 0.1 + Off; y <= HalfM + 0.5; y += 0.2)
                    for (double x = -25 + Off; x <= 25; x += 0.2) Probe(new double2(500 + x, 500 + y), "main");
                var xe = new double2(500, 500) + d * (HalfM / d.y);   // the side road's centre on the main road's edge
                for (double t = 0.1 + Off; t <= 25; t += 0.2)
                    for (double o = -halfS + 0.1 + Off; o <= halfS - 0.1; o += 0.3) Probe(xe + d * t + n * o, "side");
                Assert.IsEmpty(bad, $"{sideKind} {deg}°: one surface ({bad.Count}: {string.Join(" ", bad.GetRange(0, math.min(12, bad.Count)))})");
                // Heights: across the main road's edge and along the side road, 2 cm steps at most (the seams are shared rows).
                float last = float.NaN; double2 lastP = default;
                for (double t = -2; t <= 25; t += 0.05)
                {
                    var p = new double2(500, 500) + d * t;
                    var h = At(mesh, Key.Origin, p);
                    if (h.Count != 1) continue;
                    if (!float.IsNaN(last) && math.distance(p, lastP) < 0.06) Assert.Less(math.abs(h[0].Y - last), 0.02f, $"height step at {t:0.00} m along the side road");
                    last = h[0].Y; lastP = p;
                }
            }
            finally { Object.DestroyImmediate(mesh); }
        }

        /// <summary>Every triangle of a T's mesh faces up (Unity's front face, clockwise seen from above), the polygons' included.</summary>
        [Test]
        public void Tee_AllTrianglesFaceUp()
        {
            var mesh = Build(Tee("tertiary", 65));
            try
            {
                var v = mesh.vertices; var t = mesh.triangles; int down = 0;
                for (int i = 0; i < t.Length; i += 3) if (Vector3.Cross(v[t[i + 1]] - v[t[i]], v[t[i + 2]] - v[t[i]]).y < -1e-5f) down++;
                Assert.AreEqual(0, down, "triangles facing down");
            }
            finally { Object.DestroyImmediate(mesh); }
        }

        /// <summary>A Y without a through road (a tertiary road and two one-lane ones): a Crossing, all three arms cut, one polygon, three fillets.</summary>
        [Test]
        public void Wye_IsACrossing_OneSurfaceThreeFillets()
        {
            // A two-lane road and two one-lane ones: no pair of one width runs on within 60°.
            var arms = new (double deg, string kind, float half)[] { (90, "tertiary", HalfM), (225, "residential", RoadConstants.OneLaneHalf), (315, "residential", RoadConstants.OneLaneHalf) };
            var ways = new List<RoadWay>();
            for (int k = 0; k < 3; k++)
            {
                double a = math.radians(arms[k].deg);
                ways.Add(Way(20 + k, arms[k].kind, 500 + 120 * math.cos(a), 500 + 120 * math.sin(a), 500 + 60 * math.cos(a), 500 + 60 * math.sin(a), 500, 500));
            }
            var lines = new RoadGraph().SetTile(Key, Data(ways.ToArray()), Flat);
            Assert.AreEqual(JunctionKind.Crossing, RoadJunctions.Find(lines, null)[0].Kind, "classified");
            var mesh = BuildWithTable(lines, out var js);
            Dump(mesh, Key.Origin, "wye");
            try
            {
                Assert.AreEqual(JunctionKind.Crossing, js[0].Kind, "still a Crossing after planning: " + js[0].Reason);
                Assert.AreEqual(3, js[0].Radii.Count);
                foreach (var r in js[0].Radii) Assert.Greater(r, RibbonMesh.MinFillet, "a fillet at every corner");
                var bad = new List<string>();
                for (double x = -20 + Off; x <= 20; x += 0.25)
                    for (double y = -20 + Off; y <= 20; y += 0.25)
                    {
                        var p = new double2(500 + x, 500 + y);
                        int c = Count(mesh, p);
                        if (c > 1) bad.Add($"{c}@({x:0.00}, {y:0.00})");
                        bool onArm = false;
                        for (int k = 0; k < 3; k++)
                        {
                            var dk = new double2(math.cos(math.radians(arms[k].deg)), math.sin(math.radians(arms[k].deg)));
                            double along = math.dot(p - new double2(500, 500), dk), lat = math.abs(math.dot(p - new double2(500, 500), new double2(-dk.y, dk.x)));
                            if (along > -1 && lat < arms[k].half - 0.1) onArm = true;
                        }
                        if (onArm && c == 0) bad.Add($"hole@({x:0.00}, {y:0.00})");
                    }
                Assert.IsEmpty(bad, $"one surface over the Y ({bad.Count}: {string.Join(" ", bad.GetRange(0, math.min(12, bad.Count)))})");
                var centre = At(mesh, Key.Origin, new double2(500 + Off, 500 + Off));
                Assert.AreEqual(1, centre.Count);
                Assert.IsTrue(centre[0].Junction, "the node is the polygon's");
            }
            finally { Object.DestroyImmediate(mesh); }
        }

        // ---- Markings (N302) --------------------------------------------------------------------------------------------------

        [Test]
        public void Norms_CentreLineWidthsRadii()
        {
            Assert.AreEqual(CentreLine.Urban, RoadMarkings.Centre(50, false, false));
            Assert.AreEqual(CentreLine.Urban, RoadMarkings.Centre(30, true, false));
            Assert.AreEqual(CentreLine.Warning, RoadMarkings.Centre(60, false, false));
            Assert.AreEqual(CentreLine.Lane, RoadMarkings.Centre(80, false, false));
            Assert.AreEqual(CentreLine.Warning, RoadMarkings.Centre(80, true, false));
            Assert.AreEqual(CentreLine.None, RoadMarkings.Centre(80, false, true));
            Assert.IsFalse(RoadMarkings.Wide(50)); Assert.IsTrue(RoadMarkings.Wide(60));
            Assert.AreEqual(280f, RoadMarkings.Lko(80));
            Assert.AreEqual(4f, RoadMarkings.KerbRadius("service", 4, 2, 80));
            Assert.AreEqual(5f, RoadMarkings.KerbRadius("residential", 4, 3, 50));
            Assert.AreEqual(9f, RoadMarkings.KerbRadius("tertiary", 3, 2, 50));
            Assert.AreEqual(RoadMarkings.CompoundEquivalent, RoadMarkings.KerbRadius("tertiary", 3, 2, 80));
            Assert.AreEqual(6.83f, RoadMarkings.CarveMaxRadius(math.PI / 2), 0.01f);
            Assert.AreEqual(4f, RoadMarkings.CarveMaxRadius(math.PI / 3), 0.01f);
        }

        /// <summary>The centre line by the limit (N302 Table 5.2): 3/1 at 50, 9/3 at 60, 3/9 at 80 on a straight with long sight, 9/3 at 80 in a
        /// bend (sight under L_ko), none on a one-way road; 0.15 m lines from 60 km/h.</summary>
        [TestCase("50", null, 1, false)]
        [TestCase("60", null, 2, true)]
        [TestCase("80", null, 3, true)]
        [TestCase("80", "yes", 0, true)]
        public void Straight_CentreLineByTheLimit(string maxspeed, string oneway, int pattern, bool wide)
        {
            var w = Way(1, "secondary", 0, 500, 500, 500, 1000, 500, 1500, 500);
            w.Tags["maxspeed"] = maxspeed;
            if (oneway != null) w.Tags["oneway"] = oneway;
            var mesh = Build(Data(w));
            try
            {
                var s = At(mesh, Key.Origin, new double2(750 + Off, 500 + Off));
                Assert.AreEqual(1, s.Count);
                Assert.AreEqual(pattern, s[0].Code & 3, "centre line");
                Assert.AreEqual(wide, (s[0].Code & 4) != 0, "0.15 m lines");
            }
            finally { Object.DestroyImmediate(mesh); }
        }

        [Test]
        public void Bend_At80_WarningLineInTheBend_LaneLineOnTheStraight()
        {
            // A straight, then a 90° bend of radius ~150 m, then a straight.
            var pts = new List<double>();
            for (int i = 0; i <= 8; i++) { pts.Add(i * 100); pts.Add(500); }
            for (int k = 1; k <= 9; k++) { double a = -math.PI / 2 + k * math.PI / 18; pts.Add(800 + 150 * math.cos(a)); pts.Add(650 + 150 * math.sin(a)); }
            for (int i = 1; i <= 8; i++) { pts.Add(950); pts.Add(650 + i * 100); }
            var w = Way(1, "secondary", pts.ToArray());
            w.Tags["maxspeed"] = "80";
            var mesh = Build(Data(w));
            try
            {
                var mid = At(mesh, Key.Origin, new double2(800 + 150 * math.cos(-math.PI / 4) + Off, 650 + 150 * math.sin(-math.PI / 4) + Off));
                Assert.AreEqual(1, mid.Count);
                Assert.AreEqual((int)CentreLine.Warning, mid[0].Code & 3, "9/3 in the bend");
                var straight = At(mesh, Key.Origin, new double2(300 + Off, 500 + Off));
                Assert.AreEqual((int)CentreLine.Lane, straight[0].Code & 3, "3/9 400 m before it");
            }
            finally { Object.DestroyImmediate(mesh); }
        }

        /// <summary>The main road's edge line across a mouth: dashed 2/2 at a public side road, solid past a private access (N302 §7.1).</summary>
        [TestCase("residential", 1)]
        [TestCase("tertiary", 1)]
        [TestCase("service", 2)]
        public void Mouth_MainEdgeLineMode(string sideKind, int mode)
        {
            var mesh = Build(Tee(sideKind, 90));
            try
            {
                var s = At(mesh, Key.Origin, new double2(500 + Off, 500 + HalfM - 0.35));
                Assert.AreEqual(1, s.Count);
                bool neg = s[0].U < 0.5f;
                Assert.Less(math.abs(neg ? s[0].MouthNeg : s[0].MouthPos), 1f, "in the mouth");
                Assert.AreEqual(mode, neg ? s[0].ModeNeg : s[0].ModePos, "edge line mode");
                var away = At(mesh, Key.Origin, new double2(540, 500 + HalfM - 0.35))[0];
                Assert.GreaterOrEqual(math.abs(away.U < 0.5f ? away.MouthNeg : away.MouthPos), 1f, "40 m on: no mouth");
            }
            finally { Object.DestroyImmediate(mesh); }
        }

        /// <summary>
        /// A two-lane side road gives way (N302 §7.3): triangles 1.0–1.6 m before the main road's edge line on the approach lane (the driver's
        /// right), none on the other lane, and the centre line from behind them; the give-way coordinates are metres from the edge line.
        /// </summary>
        [TestCase(90.0)]
        [TestCase(65.0)]
        public void SideRoad_GiveWayLine_OnTheApproachLane(double deg)
        {
            var mesh = Build(Tee("tertiary", deg));
            try
            {
                var d = new double2(math.cos(math.radians(deg)), math.sin(math.radians(deg)));
                // On the side road's centre line, where it is 1.3 m (along the main road's normal) past the main road's edge line.
                double yLine = 500 + HalfM - RoadMarkings.EdgeInset;
                var onCentre = new double2(500, 500) + d * ((yLine + 1.3 - 500) / d.y);
                var s = At(mesh, Key.Origin, onCentre);
                Assert.AreEqual(1, s.Count);
                Assert.IsTrue(s[0].Junction, "the mouth polygon");
                Assert.AreEqual(1, s[0].Code & 3, "a give-way line");
                Assert.AreEqual(1.3f, s[0].G, 0.02f, "metres before the edge line");
                Assert.AreEqual(0f, s[0].X, 0.02f, "x' = 0 on the side road's centre line");
                // The driver comes south; the approach lane is on their right: west.
                var lane = At(mesh, Key.Origin, onCentre + new double2(-1.5, 0))[0];
                Assert.Greater(lane.X, 1f, "x' grows into the approach lane");
                var other = At(mesh, Key.Origin, onCentre + new double2(1.5, 0))[0];
                Assert.Less(other.X, -1f);
            }
            finally { Object.DestroyImmediate(mesh); }
        }

        [TestCase("service", 0)]
        [TestCase("residential", 0)]
        public void SideRoad_NoGiveWayLine_OnAccessesAndOneLaneRoads(string sideKind, int kind)
        {
            var mesh = Build(Tee(sideKind, 90));
            try
            {
                var s = At(mesh, Key.Origin, new double2(500 + Off, 500 + HalfM - 0.35 + 1.3));
                Assert.AreEqual(1, s.Count);
                Assert.AreEqual(kind, s[0].Code & 3);
            }
            finally { Object.DestroyImmediate(mesh); }
        }

        /// <summary>The control hook (traffic signals, NVDB stop signs): a stop line where it says stop, nothing at signals.</summary>
        [TestCase(JunctionControl.Stop, 2)]
        [TestCase(JunctionControl.Signal, 0)]
        public void SideRoad_ControlHook(JunctionControl ctl, int kind)
        {
            RibbonMesh.NodeControl = (key, arm) => ctl;
            try
            {
                var mesh = Build(Tee("tertiary", 90));
                try
                {
                    var s = At(mesh, Key.Origin, new double2(500 + Off, 500 + HalfM - 0.35 + 1.3));
                    Assert.AreEqual(kind, s[0].Code & 3);
                }
                finally { Object.DestroyImmediate(mesh); }
            }
            finally { RibbonMesh.NodeControl = null; }
        }

        // ---- Curves ------------------------------------------------------------------------------------------------------------

        /// <summary>A two-lane hairpin tighter than the ribbon is wide (centre radius ~6 m): the inner rows used to cross (triangles folded,
        /// facing down, the shoulder drawn twice); now they stop short of the bend's centre.</summary>
        [Test]
        public void Hairpin_RibbonDoesNotFold()
        {
            var pts = new List<double> { 300, 500, 400, 500, 480, 500 };
            for (int k = 0; k <= 12; k++) { double a = -math.PI / 2 + k * math.PI / 12; pts.Add(480 + 7 * math.cos(a)); pts.Add(507 + 7 * math.sin(a)); }
            pts.AddRange(new double[] { 400, 514, 300, 514 });
            var mesh = Build(Data(Way(1, "secondary", pts.ToArray())), "hairpin");
            try
            {
                var v = mesh.vertices; var t = mesh.triangles; int down = 0;
                for (int i = 0; i < t.Length; i += 3) if (Vector3.Cross(v[t[i + 1]] - v[t[i]], v[t[i + 2]] - v[t[i]]).y < -1e-4f) down++;
                Assert.AreEqual(0, down, "folded triangles (facing down)");
            }
            finally { Object.DestroyImmediate(mesh); }
        }

        // ---- Fallbacks ---------------------------------------------------------------------------------------------------------

        /// <summary>A slip road merging at 20° is left to the old mouths (P4), and that is reported.</summary>
        [Test]
        public void Merge_IsFallback()
        {
            var lines = new RoadGraph().SetTile(Key, Tee("tertiary", 20), Flat);
            var mesh = BuildWithTable(lines, out var js);
            try
            {
                Assert.AreEqual(JunctionKind.Fallback, js[0].Kind);
                StringAssert.Contains("merge", js[0].Reason);
            }
            finally { Object.DestroyImmediate(mesh); }
        }

        /// <summary>Clusters (plan §3.8): a side road that runs into another junction 4 m from the main road is drawn the old way (its cut
        /// would remove the other junction's road); driveways 8 m apart along a main road are not a cluster.</summary>
        [Test]
        public void Cluster_SideRoadIntoAnotherJunction_Fallback_DrivewaysAlongAMainRoad_Not()
        {
            // A residential road from the north ending on the secondary road, with a short street leaving it 4 m out.
            var data = Data(Way(1, "secondary", 300, 500, 400, 500, 500, 500, 600, 500, 700, 500),
                Way(9, "residential", 500, 600, 500, 509.25, 500, 500), Way(10, "residential", 509.25 - 4 + 4, 509.25, 560, 509.25));
            data.Ways[2].Nodes[0] = new Utm33(500, 509.25);
            var mesh = BuildWithTable(new RoadGraph().SetTile(Key, data, Flat), out var js);
            try
            {
                var t = js.Find(j => math.distance(j.P, new double2(500, 500)) < 0.1);
                Assert.IsNotNull(t);
                Assert.AreEqual(JunctionKind.Fallback, t.Kind);
                Assert.AreEqual("cluster", t.Reason);
            }
            finally { Object.DestroyImmediate(mesh); }
            // Two driveways 8 m apart, on either side of the main road.
            data = Data(Way(1, "secondary", 300, 500, 400, 500, 496, 500, 504, 500, 600, 500, 700, 500),
                Way(11, "service", 496, 560, 496, 530, 496, 500), Way(12, "service", 504, 440, 504, 470, 504, 500));
            mesh = BuildWithTable(new RoadGraph().SetTile(Key, data, Flat), out js);
            try
            {
                Assert.AreEqual(2, js.Count);
                foreach (var j in js) Assert.AreEqual(JunctionKind.Priority, j.Kind, j.Reason);
            }
            finally { Object.DestroyImmediate(mesh); }
        }

        [Test]
        public void SightFlags_StraightOpen_CrestShort()
        {
            var pts = new List<double2>(); var hs = new List<double>();
            for (int i = 0; i <= 200; i++) { pts.Add(new double2(i * 5, 0)); hs.Add(100 + (i > 80 && i < 120 ? 6 * math.sin((i - 80) * math.PI / 40) : 0)); }
            var f = RoadGraph.SightFlags(pts, hs.ToArray(), 80);
            Assert.IsFalse(f[20], "a straight with no crest within L_ko");
            Assert.IsTrue(f[100], "on a 6 m crest");
            Assert.IsTrue(f[70], "short of the crest");
        }
    }
}
