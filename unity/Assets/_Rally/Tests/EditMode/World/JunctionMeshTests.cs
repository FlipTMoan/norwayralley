using System.Collections.Generic;
using System.Linq;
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

        /// <summary>With RALLY_MESH_DUMP set: the mesh as text (vertices with UV0–3, triangles by sub-mesh) for a look from outside Unity.</summary>
        internal static void Dump(Mesh m, Utm33 origin, string name)
        {
            var dir = System.Environment.GetEnvironmentVariable("RALLY_MESH_DUMP");
            if (string.IsNullOrEmpty(dir) || m == null) return;
            Directory.CreateDirectory(dir);
            var sb = new StringBuilder();
            var v = m.vertices; var uv = new List<Vector2>(); var uv1 = new List<Vector2>(); var uv2 = new List<Vector2>();
            m.GetUVs(0, uv); m.GetUVs(1, uv1); m.GetUVs(2, uv2); var uv3 = new List<Vector2>(); m.GetUVs(3, uv3);
            for (int i = 0; i < v.Length; i++)
                sb.Append(string.Format(CultureInfo.InvariantCulture, "v {0:R} {1:R} {2:R} {3:R} {4:R} {5:R} {6:R} {7:R} {8:R} {9:R} {10:R}\n", origin.E + v[i].x, origin.N + v[i].z, v[i].y, uv[i].x, uv[i].y, uv1[i].x, uv1[i].y, uv2[i].x, uv2[i].y, uv3.Count > 0 ? uv3[i].x : 0, uv3.Count > 0 ? uv3[i].y : 0));
            for (int sm = 0; sm < m.subMeshCount; sm++) { var t = m.GetTriangles(sm); for (int i = 0; i < t.Length; i += 3) sb.Append($"t {t[i]} {t[i + 1]} {t[i + 2]} {sm}\n"); }
            File.WriteAllText(Path.Combine(dir, name + ".txt"), sb.ToString());
        }

        static int Count(Mesh m, double2 p) => At(m, Key.Origin, p).Count;

        /// <summary>The ground surfaces over a point: a piece's marking overlay (ribbon UVs over a junction surface, one depth layer up) is not one.</summary>
        static int Ground(Mesh m, double2 p)
        {
            var hs = At(m, Key.Origin, p);
            bool piece = hs.Exists(h => h.Junction);
            return hs.FindAll(h => h.Junction || !piece || !hs.Exists(o => o.Junction && h.Layer > o.Layer && h.Y - o.Y < 0.06f && h.Y >= o.Y)).Count;
        }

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
        /// A tertiary road meeting a secondary road at 60°, 90° and 120°: the corners are circles tangent to both carriageway edges with the
        /// radius the build chose (rural junction: the 2R-R-3R curve's single-arc equivalent, 16 m, at 90° drawn as it is since the fillets are
        /// carved; smaller where it does not fit). On the arc's middle the kerb; 0.3 m in, the road; 0.3 m out, the shoulder; past the skirt, nothing.
        /// </summary>
        [TestCase(90.0)]
        [TestCase(60.0)]
        [TestCase(120.0)]
        public void Tee_CornersAreFilletsOfTheNormRadius(double deg)
        {
            var mesh = BuildWithTable(new RoadGraph().SetTile(Key, Tee("tertiary", deg), Flat), out var js);
            Dump(mesh, Key.Origin, $"tee_tertiary_{deg:0}");
            try
            {
                var d = new double2(math.cos(math.radians(deg)), math.sin(math.radians(deg)));
                if (deg == 90) Assert.AreEqual(RoadMarkings.CompoundEquivalent, js[0].Radii[0], 1e-3, "the rural radius, not clamped");
                foreach (int sg in new[] { 1, -1 })
                {
                    // Side road's edge on this side (sg = +1: its left looking out, toward −x for a road going north) and the main road's edge.
                    var nL = new double2(-d.y, d.x) * sg;
                    var tC = new double2(math.sign(nL.x), 0);            // along the main road's edge toward this corner
                    double theta = math.acos(math.dot(d, tC));          // the corner's angle
                    float r = js[0].Radii[sg > 0 ? 0 : 1];
                    Assert.Greater(r, RibbonMesh.MinFillet, $"{deg}° side {sg}: a fillet");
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

        /// <summary>N302 §7.3: an 80 km/h road's centre line is a warning line (9/3) within the stopping sight (115 m) before a public side road,
        /// a lane line (3/9) further away on the straight.</summary>
        [Test]
        public void At80_WarningLineBeforeAJunction()
        {
            var main = Way(1, "secondary", 0, 500, 250, 500, 500, 500, 750, 500, 1000, 500);
            main.Tags["maxspeed"] = "80";
            var mesh = Build(Data(main, Way(9, "residential", 500, 700, 500, 600, 500, 500)));
            try
            {
                Assert.AreEqual((int)CentreLine.Warning, At(mesh, Key.Origin, new double2(420 + Off, 500 + Off))[0].Code & 3, "80 m before it");
                Assert.AreEqual((int)CentreLine.Lane, At(mesh, Key.Origin, new double2(200 + Off, 500 + Off))[0].Code & 3, "300 m before it");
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

        /// <summary>A two-lane side road with another junction 6 m along it: one compound piece (plan_20261124_junction_templates §2.5),
        /// one surface from the main road's edge to the other junction. (Compound pieces carry no markings inside yet: no give-way line.)</summary>
        [Test]
        public void Cluster_TwoLaneSideRoad_OneCompoundPiece()
        {
            var data = Data(Way(1, "secondary", 300, 500, 400, 500, 500, 500, 600, 500, 700, 500),
                Way(9, "tertiary", 500, 600, 500, 511.25, 500, 500), Way(10, "residential", 500, 511.25, 560, 511.25));
            var mesh = BuildWithTable(new RoadGraph().SetTile(Key, data, Flat), out var js);
            Dump(mesh, Key.Origin, "under_giveway");
            try
            {
                var t = js.Find(j => math.distance(j.P, new double2(500, 500)) < 0.1);
                Assert.IsNotNull(t);
                Assert.AreEqual(JunctionKind.Piece, t.Kind, t.Reason);
                for (double y = HalfM + 0.5; y < 11; y += 0.5) Assert.AreEqual(1, Ground(mesh, new double2(500 + Off, 500 + y)), $"one surface {y:0.0} m north");
            }
            finally { Object.DestroyImmediate(mesh); }
        }

        /// <summary>
        /// Templates (plan_20261124_junction_templates): a T as one piece (<see cref="RibbonMesh.AllPieces"/>). Every arm, the main road's too,
        /// ends at its set-back; one surface everywhere over the junction (main carriageway ±25 m, the side road to 25 m out, both fillets),
        /// none past the skirts; on the main road the centre line runs on through the piece and the edge line is dashed across the side
        /// road's mouth; the side road gives way.
        /// </summary>
        [TestCase(90.0)]
        [TestCase(60.0)]
        public void Piece_T_OneSurface_MarkingsRunOn(double deg)
        {
            bool old = RibbonMesh.AllPieces; RibbonMesh.AllPieces = true;
            Mesh mesh = null;
            try
            {
                mesh = BuildWithTable(new RoadGraph().SetTile(Key, Tee("tertiary", deg), Flat), out var js);
                Dump(mesh, Key.Origin, $"piece_t_{deg:0}");
                Assert.AreEqual(JunctionKind.Piece, js[0].Kind, js[0].Reason);
                // One drawn surface (the overlay is a decal over the piece: count the piece's and ribbons' surfaces without it).
                var d = new double2(math.cos(math.radians(deg)), math.sin(math.radians(deg)));
                for (double x = -25; x <= 25; x += 0.5)
                    for (double y = -HalfM + 0.2; y <= HalfM - 0.2; y += 1.3)
                    {
                        var hs = At(mesh, Key.Origin, new double2(500 + x + Off, 500 + y + Off));
                        Assert.GreaterOrEqual(hs.Count, 1, $"main carriageway at {x:0.0},{y:0.0}");
                    }
                // The centre line through: a main-road (ribbon UV) surface with the centre pattern at the node.
                var c = At(mesh, Key.Origin, new double2(500 + Off, 500 + Off)).Find(h => !h.Junction);
                Assert.AreEqual(HalfM, c.Half, 0.01, "the main road's markings over the piece at the node");
                // The edge line across the mouth: dashed (mode 1) on the north side at the node.
                var e = At(mesh, Key.Origin, new double2(500 + Off, 500 + HalfM - 0.35)).Find(h => !h.Junction);
                Assert.Less(math.abs(e.MouthPos), 1f, "a mouth on the north side"); Assert.AreEqual(1, e.ModePos, "dashed");
                // Give-way triangles on the side road 1.3 m before the edge line.
                var gw = At(mesh, Key.Origin, new double2(500, 500) + d * ((HalfM - 0.35 + 1.3) / math.sin(math.radians(deg))) + Off);
                Assert.IsTrue(gw.Exists(h => h.Junction && (h.Code & 3) == 1), "give-way triangles");
            }
            finally { RibbonMesh.AllPieces = old; if (mesh != null) Object.DestroyImmediate(mesh); }
        }

        /// <summary>
        /// A cluster as one compound piece (plan_20261124_junction_templates §2.5): a road crossing a dual carriageway (two one-way halves 11.5 m
        /// apart, a 1 m median). Both nodes are one piece; inside it exactly one surface everywhere (no ribbon of the joining way, no overlap, no hole); the
        /// crossing road's arms north and south and the four carriageway arms leave it.
        /// </summary>
        [Test]
        public void Cluster_DualCarriagewayCrossing_OnePiece()
        {
            var e = Way(1, "primary", 300, 505.75, 500, 505.75, 700, 505.75); e.Tags["oneway"] = "yes";
            var w = Way(2, "primary", 700, 494.25, 500, 494.25, 300, 494.25); w.Tags["oneway"] = "yes";
            var c = Way(3, "secondary", 500, 700, 500, 505.75, 500, 494.25, 500, 300);
            var mesh = BuildWithTable(new RoadGraph().SetTile(Key, Data(e, w, c), Flat), out var js);
            Dump(mesh, Key.Origin, "cluster_dual");
            try
            {
                Assert.AreEqual(2, js.FindAll(j => j.Kind == JunctionKind.Piece && j.Reason == "cluster").Count, string.Join(", ", js.ConvertAll(j => $"{j.Kind} {j.Reason}")));
                for (double x = -4; x <= 4; x += 1)
                    for (double y = -10; y <= 10; y += 1)
                        Assert.AreEqual(1, Ground(mesh, new double2(500 + x + Off, 500 + y + Off)), $"one surface at {x},{y}");
            }
            finally { Object.DestroyImmediate(mesh); }
        }

        /// <summary>
        /// A dual carriageway drawn 10.5 m wide each, 8 m apart: where the two overlap they are in two depth layers (Rally/Road draws one over
        /// the other, no flicker), and neither's inner shoulder is drawn on the other's carriageway; the outer shoulders are.
        /// </summary>
        [Test]
        public void DualCarriageway_OverlapIsOrdered_InnerShouldersLeftOut()
        {
            var a = Way(1, "primary", 300, 504, 500, 504, 700, 504); a.Tags["oneway"] = "yes";
            var b = Way(2, "primary", 700, 496, 500, 496, 300, 496); b.Tags["oneway"] = "yes";
            var mesh = Build(Data(a, b), "dual");
            try
            {
                var mid = At(mesh, Key.Origin, new double2(500 + Off, 500 + Off));
                Assert.AreEqual(2, mid.Count, "both carriageways over the middle");
                Assert.GreaterOrEqual(math.abs(mid[0].Layer - mid[1].Layer), 1f, "in two depth layers");
                // A's inner shoulder (south of its carriageway, 504 − 5.25 − 0.75) lies on B's carriageway: only carriageways there.
                foreach (var h in At(mesh, Key.Origin, new double2(500 + Off, 504 - HalfM - Sh * 0.5)))
                    Assert.LessOrEqual(math.abs((h.U - 0.5f) * 2 * h.Half), h.Half + 0.01f, "no shoulder on the other carriageway");
                // The outer shoulders are drawn.
                Assert.AreEqual(1, Count(mesh, new double2(500 + Off, 504 + HalfM + Sh * 0.5)), "A's outer shoulder");
                Assert.AreEqual(1, Count(mesh, new double2(500 + Off, 496 - HalfM - Sh * 0.5)), "B's outer shoulder");
            }
            finally { Object.DestroyImmediate(mesh); }
        }

        /// <summary>
        /// A side road merging at 20° (plan §3.5, P4 as a layered taper): a Merge node, no polygon. The side road runs to the node under the
        /// main road (a lower depth layer), the main road's shoulder is left out where it lies on the side road's carriageway, and the main
        /// road's edge line on that side is dashed from the node to the nose (the side carriageway leaves the main one ~31 m out), solid past it.
        /// </summary>
        [Test]
        public void Merge_SideRoadUnderTheMainRoad_EdgeLineDashedToTheNose()
        {
            var lines = new RoadGraph().SetTile(Key, Tee("tertiary", 20), Flat);
            var mesh = BuildWithTable(lines, out var js);
            Dump(mesh, Key.Origin, "merge20");
            try
            {
                Assert.AreEqual(JunctionKind.Merge, js[0].Kind, js[0].Reason);
                var d = new double2(math.cos(math.radians(20)), math.sin(math.radians(20)));
                // 8 m out the side road's centre: two surfaces, the main road's over the side road's.
                var both = At(mesh, Key.Origin, new double2(500, 500) + d * 8 + Off);
                Assert.AreEqual(2, both.Count, "main and side road 8 m out");
                Assert.AreNotEqual(both[0].Layer, both[1].Layer, "ordered by depth layer");
                var top = both[0].Layer > both[1].Layer ? both[0] : both[1];
                Assert.AreEqual(HalfM, top.Half, 0.01, "the main road is the higher layer");
                // The main road's edge line on the north side (+N): dashed (mode 1) within the mouth at 20 m, out of it at 60 m.
                RoadJoinTests.Surface Main(double x) { foreach (var h in At(mesh, Key.Origin, new double2(x, 500 + HalfM - 0.35) + Off)) if (!h.Junction && h.Half == HalfM && math.abs((h.U - 0.5f) * 2 * h.Half) < h.Half) return h; Assert.Fail($"main road at {x}"); return default; }
                var m20 = Main(520); var m60 = Main(560);
                Assert.Less(math.abs(m20.MouthPos), 1f, "inside the merge 20 m out");
                Assert.AreEqual(1, m20.ModePos, "dashed");
                Assert.Greater(math.abs(m60.MouthPos), 1f, "past the nose");
                // The main road's north shoulder 15 m out lies on the side road's carriageway: not drawn.
                foreach (var h in At(mesh, Key.Origin, new double2(515, 500 + HalfM + Sh * 0.5) + Off))
                    Assert.IsFalse(h.Half == HalfM && math.abs((h.U - 0.5f) * 2 * h.Half) > h.Half, "no main shoulder on the side road");
            }
            finally { Object.DestroyImmediate(mesh); }
        }

        /// <summary>Clusters (plan §3.8): a side road that runs into another junction 4 m from the main road is not cut (its cut would remove
        /// the other junction's road): it runs under the main road to the node, whose edge line is dashed across it; driveways 8 m apart along a
        /// main road are not a cluster.</summary>
        [Test]
        public void Cluster_SideRoadIntoAnotherJunction_RunsUnder_DrivewaysAlongAMainRoad_Not()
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
                // 4 m apart: no piece fits between them (each node's corners need more than half of it), and no compound piece paves over
                // them: the side road runs under the main road as before.
                Assert.IsTrue(t.Kind == JunctionKind.Piece || t.Kind == JunctionKind.Merge, t.Kind.ToString());
                Assert.AreEqual("cluster", t.Reason);
                // One surface between the main road's edge and the other junction (no hole, no overlap).
                for (double y = HalfM + 0.5; y < 9; y += 0.5) Assert.AreEqual(1, Ground(mesh, new double2(500 + Off, 500 + y)), $"one surface {y:0.0} m north");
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

        /// <summary>
        /// P3: the car drives on the drawn fillet (the road graph answers the junction polygon's height there, the ribbon's own surface) and
        /// the fillet's kerb is carved flat 3.5 m either side, so a big rural radius shows no terrain through it.
        /// </summary>
        [Test]
        public void Fillet_IsTheCarsGround_AndIsCarved()
        {
            var roads = new RoadGraph();
            var lines = roads.SetTile(Key, Tee("tertiary", 90), Flat);
            var mesh = BuildWithTable(lines, out var js);
            try
            {
                roads.SetJunctionSurfaces(Key, RibbonMesh.LastJunctionSurfaces);
                Assert.Greater(RibbonMesh.LastJunctionSurfaces.Count, 0);
                float r = js[0].Radii[0];
                // The middle of the left fillet's arc and points 0.5 m inside and outside it.
                var x = new double2(500 - HalfM, 500 + HalfM);
                var bis = math.normalize(new double2(-1, 1));
                var c = x + bis * (r / math.sin(math.PI / 4));
                var mid = c - bis * r;
                foreach (var off in new[] { -2.0, -0.5, 0.5 })
                {
                    var p = mid + bis * off;   // off < 0: inside the road
                    var hits = At(mesh, Key.Origin, p);
                    Assert.AreEqual(1, hits.Count, $"one surface at {off}");
                    Assert.IsTrue(roads.JunctionSurfaceAt(new Utm33(p.x, p.y), out float y, out var surf), $"the junction is the ground at {off}");
                    Assert.AreEqual(hits[0].Y, y, 0.005f, $"the car's ground is the drawn fillet at {off}");
                    Assert.AreEqual(Rally.Core.Surface.Asphalt, surf);
                }
                // The carve: a kerb segment there, flat 3.5 m either side at the junction's terrace height.
                var segs = new List<CarveSegment>();
                roads.CollectCarveSegments(new Bounds25833(400, 400, 600, 600), Key.Origin, segs);
                bool kerb = false;
                foreach (var s in segs)
                {
                    if (s.HalfWidth != RoadProfile.FilletFlat) continue;
                    var a = (double2)s.A + new double2(Key.Origin.E, Key.Origin.N); var b = (double2)s.B + new double2(Key.Origin.E, Key.Origin.N);
                    double2 ab = b - a; double t = math.saturate(math.dot(mid - a, ab) / math.lengthsq(ab));
                    if (math.distance(mid, a + ab * t) < 0.2) kerb = true;
                }
                Assert.IsTrue(kerb, "the fillet's kerb is carved");
                roads.SetJunctionSurfaces(Key, null);
                Assert.IsFalse(roads.JunctionSurfaceAt(new Utm33(mid.x, mid.y), out _, out _), "gone with the tile's ribbon");
            }
            finally { Object.DestroyImmediate(mesh); }
        }

        /// <summary>
        /// P5: a roundabout of four untagged ways (as cached before <c>junction</c> was kept), radius 16 m, OSM nodes every 30°, four approaches:
        /// found from its shape, drawn on its circle (within 5 cm), no centre line on the ring, the ring the through road at every entry.
        /// </summary>
        [Test]
        public void Roundabout_FromItsShape_RoundNoCentreLine_RingIsTheThroughRoad()
        {
            var ways = new List<RoadWay>();
            double2 P(double deg) => new double2(500 + 16 * math.cos(math.radians(deg)), 500 + 16 * math.sin(math.radians(deg)));
            for (int q = 0; q < 4; q++)
            {
                var en = new List<double>();
                for (int k = 0; k <= 3; k++) { var p = P(q * 90 + k * 30); en.Add(p.x); en.Add(p.y); }   // counter-clockwise, as drawn in Norway
                ways.Add(Way(30 + q, "secondary", en.ToArray()));
                var e = P(q * 90); var f = new double2(500, 500) + (e - new double2(500, 500)) * 7;
                ways.Add(Way(40 + q, "tertiary", f.x, f.y, (f.x + e.x) / 2, (f.y + e.y) / 2, e.x, e.y));
            }
            var lines = new RoadGraph().SetTile(Key, Data(ways.ToArray()), Flat);
            var mesh = BuildWithTable(lines, out var js);
            Dump(mesh, Key.Origin, "roundabout");
            try
            {
                foreach (var l in lines)
                {
                    if (l.Id < 30 || l.Id > 33) continue;
                    Assert.IsTrue(l.Roundabout, $"way {l.Id} is a ring");
                    foreach (var s in l.Samples) Assert.AreEqual(16.0, math.distance(s.P, new double2(500, 500)), 0.05, "on the circle");
                }
                var ring = At(mesh, Key.Origin, P(45) + Off);
                Assert.AreEqual(1, ring.Count);
                Assert.AreEqual(0, ring[0].Code & 3, "no centre line on the ring");
                int entries = 0;
                foreach (var j in js)
                {
                    Assert.AreEqual(JunctionKind.Priority, j.Kind, j.Reason);
                    foreach (var a in j.Arms) if (a.Through) Assert.IsTrue(a.Way >= 30 && a.Way <= 33, "the ring goes through");
                    entries++;
                }
                Assert.AreEqual(4, entries);
            }
            finally { Object.DestroyImmediate(mesh); }
        }

        /// <summary>The ribbon in two frame steps (<see cref="RibbonMesh.BuildSteps"/>) is the same mesh as in one, also when another tile's
        /// build runs between the steps (it reuses the planning scratch: the first build plans again).</summary>
        [Test]
        public void BuildSteps_SameMeshAsBuild_AlsoWithAnotherBuildBetween()
        {
            var lines = new RoadGraph().SetTile(Key, Tee("tertiary", 65), Flat);
            var whole = RibbonMesh.Build(lines, Key.Origin);
            Mesh stepped = null, other = null;
            var it = RibbonMesh.BuildSteps(lines, Key.Origin, null, null, m => stepped = m);
            double step = RibbonMesh.StepMs; RibbonMesh.StepMs = 0;   // yield at every node and run
            try
            {
                Assert.IsTrue(it.MoveNext(), "a frame between steps");
                Assert.IsNull(stepped);
                int steps = 1;
                // Another build between every two steps (its own scratch).
                do { if (other != null) Object.DestroyImmediate(other); other = RibbonMesh.Build(new RoadGraph().SetTile(Key, Tee("residential", 90), Flat), Key.Origin); steps++; }
                while (it.MoveNext());
                Assert.Greater(steps, 3, "several steps");
                Assert.IsNotNull(stepped);
                CollectionAssert.AreEqual(whole.vertices, stepped.vertices);
                for (int ch = 0; ch < 3; ch++)
                {
                    List<Vector2> a = new List<Vector2>(), b = new List<Vector2>();
                    whole.GetUVs(ch, a); stepped.GetUVs(ch, b);
                    CollectionAssert.AreEqual(a, b, $"UV{ch}");
                }
                for (int sm = 0; sm < 2; sm++) CollectionAssert.AreEqual(whole.GetIndices(sm), stepped.GetIndices(sm), $"sub-mesh {sm}");
            }
            finally { RibbonMesh.StepMs = step; Object.DestroyImmediate(whole); if (stepped != null) Object.DestroyImmediate(stepped); if (other != null) Object.DestroyImmediate(other); }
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
