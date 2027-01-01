using System.Collections.Generic;
using System.Text;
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
    /// More OSM road types (tasks/road_types_20261211.md, phase 1): pedestrian streets and busways drawn and joined like streets but never part
    /// of a stage, car parks and pedestrian squares as paved areas that are the car's ground, tram rails on the streets they run in. The joins
    /// are measured on the built surface: the top surface every 0.1 m along a probe line has no hole and no step, and the car's ground there is
    /// that surface.
    /// </summary>
    public class RoadTypeTests
    {
        static readonly TileKey Key = new TileKey(TileKind.Coarse, 0, 0);
        static float Flat(Utm33 p) => 100f;
        /// <summary>Ground rising 5 % to the north of N = 500 (a car park on a hillside above its road).</summary>
        static float Slope(Utm33 p) => 100f + 0.05f * (float)math.max(0, p.N - 500);

        static RoadWay Way(long id, string kind, float width, params double[] en)
        {
            var w = new RoadWay { Id = id };
            w.Tags["highway"] = kind;
            if (width > 0) w.Tags["width"] = width.ToString(System.Globalization.CultureInfo.InvariantCulture);
            for (int i = 0; i + 1 < en.Length; i += 2) w.Nodes.Add(new Utm33(en[i], en[i + 1]));
            return w;
        }

        static RoadArea Area(long id, string kind, params double[] en)
        {
            var a = new RoadArea { Id = id, Kind = kind };
            if (kind == "parking") a.Tags["amenity"] = "parking"; else { a.Tags["highway"] = kind; a.Tags["area"] = "yes"; }
            for (int i = 0; i + 1 < en.Length; i += 2) a.Outer.Add(new Utm33(en[i], en[i + 1]));
            a.Outer.Add(a.Outer[0]);
            return a;
        }

        sealed class Built { public Mesh Mesh; public RoadGraph Roads; public List<RoadPolyline> Lines; public List<(Vector3 a, Vector3 b, Vector3 c, float layer, float tag)> Tris; }

        static Built Build(RoadGraphData d, System.Func<Utm33, float> ground) => Build(d, ground, Key, null);

        static Built Build(RoadGraphData d, System.Func<Utm33, float> ground, TileKey key, RoadGraph shared)
        {
            var roads = shared ?? new RoadGraph();
            var lines = roads.SetTile(key, d, ground);
            var mesh = RibbonMesh.Build(lines, key.Origin, key.Bounds, null, d.Areas, ground, RibbonMesh.LineAreasOf(d));
            roads.SetJunctionSurfaces(key, RibbonMesh.LastJunctionSurfaces);
            var tris = new List<(Vector3, Vector3, Vector3, float, float)>();
            if (mesh != null)
            {
                var v = mesh.vertices; var t = mesh.triangles; var uv3 = RoadVertex.UVs(mesh, 3);
                var off = new Vector3((float)(key.Origin.E - Key.Origin.E), 0, (float)(key.Origin.N - Key.Origin.N));   // all in Key's frame
                for (int i = 0; i < t.Length; i += 3) tris.Add((v[t[i]] + off, v[t[i + 1]] + off, v[t[i + 2]] + off, uv3[t[i]].x, uv3[t[i]].y));
            }
            return new Built { Mesh = mesh, Roads = roads, Lines = lines, Tris = tris };
        }

        /// <summary>The top drawn surface over p (EPSG:25833): the highest; within 3 mm of it (as good as coplanar: the depth bias decides) the higher
        /// depth layer. NaN: nothing drawn.</summary>
        static float Top(Built b, double2 p, out float tag)
        {
            float best = float.NaN, bestLayer = float.MinValue; tag = -1;
            var q = p - new double2(Key.Origin.E, Key.Origin.N);
            foreach (var (A, B, C, layer, tg) in b.Tris)
            {
                double2 a = new double2(A.x, A.z), v0 = new double2(B.x, B.z) - a, v1 = new double2(C.x, C.z) - a, v2 = q - a;
                double den = v0.x * v1.y - v1.x * v0.y;
                if (math.abs(den) < 1e-12) continue;
                double w1 = (v2.x * v1.y - v1.x * v2.y) / den, w2 = (v0.x * v2.y - v2.x * v0.y) / den, w0 = 1 - w1 - w2;
                if (w0 < -1e-7 || w1 < -1e-7 || w2 < -1e-7) continue;
                float y = (float)(A.y * w0 + B.y * w1 + C.y * w2);
                if (float.IsNaN(best) || y > best + 0.003f || math.abs(y - best) <= 0.003f && layer > bestLayer) { best = y; bestLayer = layer; tag = tg; }
            }
            return best;
        }

        /// <summary>Every drawn surface over p: height, depth layer, UV3.y tag (the failure reports).</summary>
        static string Hits(Built b, double2 p)
        {
            var sb = new StringBuilder();
            var q = p - new double2(Key.Origin.E, Key.Origin.N);
            foreach (var (A, B, C, layer, tg) in b.Tris)
            {
                double2 a = new double2(A.x, A.z), v0 = new double2(B.x, B.z) - a, v1 = new double2(C.x, C.z) - a, v2 = q - a;
                double den = v0.x * v1.y - v1.x * v0.y;
                if (math.abs(den) < 1e-12) continue;
                double w1 = (v2.x * v1.y - v1.x * v2.y) / den, w2 = (v0.x * v2.y - v2.x * v0.y) / den, w0 = 1 - w1 - w2;
                if (w0 < -1e-7 || w1 < -1e-7 || w2 < -1e-7) continue;
                sb.Append($"{A.y * w0 + B.y * w1 + C.y * w2:0.000}/L{layer:0}/T{tg:0} ");
            }
            return sb.ToString();
        }

        /// <summary>The car's ground as TileWorld.HeightAt answers on roads: a junction polygon or area, else the ribbon's surface; NaN off the roads.</summary>
        static float CarGround(RoadGraph roads, double2 p)
        {
            var u = new Utm33(p.x, p.y);
            if (roads.JunctionSurfaceAt(u, out float jy, out _)) return jy;
            if (roads.Nearest(u, 24, RoadLayer.Ground, out var q) && q.Distance <= RoadConstants.FlatHalf(q.Half))
            {
                float d = (float)q.Distance;
                return q.RoadY + RoadConstants.RoadLift + RoadConstants.BankHeight(q.Bank, d * q.Side, RoadConstants.FlatHalf(q.Half)) + RoadConstants.SurfaceLift(d, q.Half);
            }
            return float.NaN;
        }

        /// <summary>Along a → b every 0.1 m: something is drawn, the top surface has no step (a jump of more than 1 cm off the line through
        /// the two samples before: a slope or a gentle kink passes, a step does not), and the car's ground is that surface within 2 cm. The
        /// failures, as text (empty: none).</summary>
        static string Continuity(Built b, double2 a, double2 c, int maxReport = 6)
        {
            var sb = new StringBuilder(); int n = 0;
            double len = math.distance(a, c);
            float prev = float.NaN, prev2 = float.NaN;
            for (double s = 0; s <= len; s += 0.1)
            {
                var p = math.lerp(a, c, s / len);
                float top = Top(b, p, out _), car = CarGround(b.Roads, p);
                string why = null;
                if (float.IsNaN(top)) why = "nothing drawn";
                else if (!float.IsNaN(prev) && !float.IsNaN(prev2) && math.abs(top - (2 * prev - prev2)) > 0.01f) why = $"step {top - (2 * prev - prev2):0.000} m";
                else if (float.IsNaN(car) || math.abs(car - top) > 0.02f) why = $"car's ground {car:0.000} vs drawn {top:0.000}";
                if (why != null && n++ < maxReport) sb.Append($"({p.x:0.0}, {p.y:0.0}): {why} [{Hits(b, p)}]; ");
                prev2 = prev; prev = top;
            }
            return sb.ToString();
        }

        /// <summary>A probe's failures in full (NUnit cuts a long expected/actual string short).</summary>
        static void NoDefect(string found, string what) { if (found.Length > 0) Assert.Fail(what + ": " + found); }

        static void Destroy(Built b) { if (b.Mesh != null) Object.DestroyImmediate(b.Mesh); }

        // ---- Classification ------------------------------------------------------------------------------------------------------

        static string El(string type, long id, string tags, string geom) => $"{{\"type\":\"{type}\",\"id\":{id},\"tags\":{{{tags}}},{geom}}}";
        static string Geom(params double[] latlon)
        {
            var sb = new StringBuilder("\"geometry\":[");
            for (int i = 0; i + 1 < latlon.Length; i += 2) sb.Append(i > 0 ? "," : "").Append($"{{\"lat\":{latlon[i].ToString(System.Globalization.CultureInfo.InvariantCulture)},\"lon\":{latlon[i + 1].ToString(System.Globalization.CultureInfo.InvariantCulture)}}}");
            return sb.Append(']').ToString();
        }

        [Test]
        public void ParseSortsStreetsRailsAndPavedAreas()
        {
            string sq = Geom(59.9100, 10.7400, 59.9100, 10.7410, 59.9105, 10.7410, 59.9105, 10.7400, 59.9100, 10.7400);
            string json = "[" + string.Join(",",
                El("way", 1, "\"highway\":\"pedestrian\",\"name\":\"Karl Johans gate\"", Geom(59.9130, 10.7400, 59.9131, 10.7450)),
                El("way", 2, "\"highway\":\"busway\"", Geom(59.9120, 10.7400, 59.9121, 10.7450)),
                El("way", 3, "\"railway\":\"tram\"", Geom(59.9110, 10.7400, 59.9111, 10.7450)),
                El("way", 4, "\"amenity\":\"parking\",\"surface\":\"asphalt\"", sq),
                El("way", 5, "\"amenity\":\"parking\",\"parking\":\"underground\"", sq),
                El("way", 6, "\"amenity\":\"parking\",\"building\":\"parking\"", sq),
                El("way", 7, "\"highway\":\"pedestrian\",\"area\":\"yes\"", sq),
                El("way", 8, "\"amenity\":\"parking\",\"layer\":\"-1\"", sq),
                "{\"type\":\"relation\",\"id\":9,\"tags\":{\"amenity\":\"parking\",\"type\":\"multipolygon\"},\"members\":[" +
                    "{\"type\":\"way\",\"ref\":0,\"role\":\"outer\"," + Geom(59.9200, 10.7400, 59.9200, 10.7420, 59.9210, 10.7420) + "}," +
                    "{\"type\":\"way\",\"ref\":0,\"role\":\"outer\"," + Geom(59.9210, 10.7420, 59.9210, 10.7400, 59.9200, 10.7400) + "}," +
                    "{\"type\":\"way\",\"ref\":0,\"role\":\"inner\"," + Geom(59.9204, 10.7408, 59.9204, 10.7412, 59.9206, 10.7412, 59.9206, 10.7408, 59.9204, 10.7408) + "}]}") + "]";
            var roads = OverpassSource.Parse(Json.Parse(json) as List<object>).Roads;
            CollectionAssert.AreEquivalent(new long[] { 1, 2 }, roads.Ways.ConvertAll(w => w.Id), "the pedestrian street and the busway are roads");
            Assert.AreEqual(1, roads.Rails.Count); Assert.AreEqual(3, roads.Rails[0].Id);
            var areas = roads.Areas.ConvertAll(a => a.Id);
            CollectionAssert.AreEquivalent(new long[] { 4, 7, -(9 * 64) }, areas, "car park, square, multipolygon car park; not underground, a parking house or below ground level");
            var mp = roads.Areas.Find(a => a.Id == -(9 * 64));
            Assert.AreEqual(1, mp.Holes.Count, "the multipolygon's island is its hole");
            Assert.AreEqual("pedestrian", roads.Areas.Find(a => a.Id == 7).Kind);
            Assert.AreEqual("parking", roads.Areas.Find(a => a.Id == 4).Kind);
        }

        [Test]
        public void NewKindsAreDrawnWithTheirWidthsAndStyles()
        {
            var ped = Way(1, "pedestrian", 0, 0, 0, 100, 0);
            var bus = Way(2, "busway", 0, 0, 0, 100, 0);
            Assert.IsNotNull(ProfileGrader.LaneSpecFor(ped.Tags)); Assert.IsNotNull(ProfileGrader.LaneSpecFor(bus.Tags));
            Assert.AreEqual(6.5f, RoadWidths.OfTags(ped.Tags, out _), 1e-4, "a 6 m gågate with its edges");
            Assert.AreEqual(7f, RoadWidths.OfTags(bus.Tags, out _), 1e-4, "two 3.25 m bus lanes");
            Assert.AreEqual(RoadMarkings.PlainBit, RoadMarkings.StyleOf(ped.Tags, true));
            ped.Tags["surface"] = "paving_stones";
            Assert.AreEqual(RoadMarkings.PlainBit | RoadMarkings.SettsBit, RoadMarkings.StyleOf(ped.Tags, true));
            Assert.AreEqual(0, RoadMarkings.StyleOf(bus.Tags, true), "a busway keeps its markings");
            var res = Way(3, "residential", 0, 0, 0, 100, 0); res.Tags["surface"] = "sett";
            Assert.AreEqual(RoadMarkings.SettsBit | RoadMarkings.UnmarkedBit | RoadMarkings.KerbBit, RoadMarkings.StyleOf(res.Tags, true), "a cobbled residential street: setts, unmarked as every residential street (plan_20261212_roadlook), kerbed as a town street");
            Assert.AreEqual(JunctionControl.None, RoadMarkings.Control("pedestrian", true, true, false), "no give-way line across a pedestrian street");
            Assert.AreEqual(5, RoadGraph.ClassOf("pedestrian"), "under every street in junction rank");
        }

        [Test]
        public void StreetsClosedToCarsAreNeverPartOfAStage()
        {
            Dictionary<string, string> T(params string[] kv) { var d = new Dictionary<string, string>(); for (int i = 0; i + 1 < kv.Length; i += 2) d[kv[i]] = kv[i + 1]; return d; }
            Assert.IsTrue(RoadGraph.IsBarred(T("highway", "pedestrian")));
            Assert.IsTrue(RoadGraph.IsBarred(T("highway", "busway")));
            Assert.IsTrue(RoadGraph.IsBarred(T("highway", "residential", "motor_vehicle", "no", "bus", "yes")), "a bus street");
            Assert.IsTrue(RoadGraph.IsBarred(T("highway", "service", "motorcar", "private")));
            Assert.IsTrue(RoadGraph.IsBarred(T("highway", "unclassified", "vehicle", "no", "psv", "designated")));
            Assert.IsFalse(RoadGraph.IsBarred(T("highway", "residential", "motor_vehicle", "destination")));
            Assert.IsFalse(RoadGraph.IsBarred(T("highway", "residential", "bus", "yes")));
            // In the graph: the pedestrian street's links are barred (RoadWalk skips them), the street's are not.
            var d = new RoadGraphData();
            d.Ways.Add(Way(1, "residential", 0, 300, 500, 500, 500, 700, 500));
            d.Ways.Add(Way(2, "pedestrian", 0, 500, 500, 500, 600, 500, 700));
            var g = new RoadGraph();
            g.SetTile(Key, d, Flat);
            var links = g.LinksFrom(RoadGraph.NodeKey(new Utm33(500, 500)));
            Assert.IsNotNull(links);
            bool sawPed = false, sawStreet = false;
            foreach (var l in links)
            {
                if (l.Id == 2) { sawPed = true; Assert.IsTrue(l.Barred, "pedestrian link barred"); }
                if (l.Id == 1) { sawStreet = true; Assert.IsFalse(l.Barred, "street link open"); }
            }
            Assert.IsTrue(sawPed && sawStreet);
        }

        // ---- Joins ---------------------------------------------------------------------------------------------------------------

        [Test]
        public void PedestrianStreetJoinsItsStreetWithoutAGapOrStep()
        {
            var d = new RoadGraphData();
            d.Ways.Add(Way(1, "residential", 7, 300, 500, 400, 500, 500, 500, 600, 500, 700, 500));
            d.Ways.Add(Way(2, "pedestrian", 0, 500, 500, 500, 560, 500, 640));
            var b = Build(d, Flat);
            try
            {
                Assert.IsNotNull(b.Mesh);
                NoDefect(Continuity(b, new double2(500, 497.5), new double2(500, 600)), "up the pedestrian street from the street");
                NoDefect(Continuity(b, new double2(497.5, 498), new double2(497.5, 560)), "along its left half");
                NoDefect(Continuity(b, new double2(502.5, 498), new double2(502.5, 560)), "along its right half");
                NoDefect(Continuity(b, new double2(470, 500), new double2(530, 500)), "along the street past it");
                // The pedestrian ribbon carries the plain style (no lines), the street's does not.
                var uv1 = RoadVertex.UVs(b.Mesh, 1); var v = b.Mesh.vertices;
                bool plainPed = false, plainStreet = false;
                for (int i = 0; i < v.Length; i++)
                {
                    int code = (int)math.floor(uv1[i].x / 16 + 1e-4f);
                    var p = new double2(v[i].x + Key.Origin.E, v[i].z + Key.Origin.N);
                    if (p.y > 580 && math.abs(p.x - 500) < 5) plainPed |= (code & RoadMarkings.PlainBit) != 0;
                    if (math.abs(p.y - 500) < 3 && math.abs(p.x - 350) < 20) plainStreet |= (code & RoadMarkings.PlainBit) != 0;
                }
                var codes = new SortedSet<int>(); for (int i = 0; i < v.Length; i++) { var p = new double2(v[i].x + Key.Origin.E, v[i].z + Key.Origin.N); if (p.y > 580 && math.abs(p.x - 500) < 5) codes.Add((int)math.floor(uv1[i].x / 16 + 1e-4f)); }
                Assert.IsTrue(plainPed, "the pedestrian street is drawn plain; codes there: " + string.Join(",", codes) + "; lines: " + string.Join(", ", b.Lines.ConvertAll(l => l.Id + ":" + l.Kind + ":" + l.Style))); Assert.IsFalse(plainStreet, "the street keeps its lines");
            }
            finally { Destroy(b); }
        }

        [Test]
        public void CarParkJoinsItsAccessRoadWithoutAStepAndIsTheCarsGround()
        {
            var d = new RoadGraphData();
            d.Ways.Add(Way(1, "residential", 6, 300, 500, 400, 500, 500, 500, 600, 500, 700, 500));
            d.Ways.Add(Way(2, "service", 4, 500, 500, 500, 520, 500, 545));   // the aisle into it
            // The car park reaches over the road's edge (OSM car parks often do): the road's carriageway is cut out of it.
            d.Areas.Add(Area(10, "parking", 460, 501, 545, 501, 545, 560, 460, 560));
            var b = Build(d, Slope);
            try
            {
                Assert.IsNotNull(b.Mesh);
                Assert.AreEqual(1, RibbonMesh.LastAreas, "the car park is drawn");
                var area = RibbonMesh.LastJunctionSurfaces.Find(j => math.distance(j.At, RibbonMesh.AreaAnchor(d.Areas[0])) < 1e-6);
                Assert.IsNotNull(area, "and is a ground patch");
                Assert.Greater(area.KerbP.Length, 5, "its outline and the carve lines across it");
                Assert.IsFalse(b.Roads.JunctionSurfaceAt(new Utm33(480, 500), out _, out _), "the road's carriageway is cut out of it");
                Assert.IsTrue(b.Roads.JunctionSurfaceAt(new Utm33(480, 530), out float y530, out _));
                Assert.Greater(y530, 100.5f, "it rises with the hillside away from the road");
                foreach (double x in new[] { 470.0, 485, 515, 530 })
                    NoDefect(Continuity(b, new double2(x, 499), new double2(x, 555)), $"from the road up the car park at E {x}");
                NoDefect(Continuity(b, new double2(462, 530), new double2(543, 530)), "across the car park and its aisle");
                NoDefect(Continuity(b, new double2(462, 503.5), new double2(543, 503.5)), "along the road's edge");
                // Drawn one layer over the road (its edge covers the road's gravel shoulder), tagged as an area.
                float tag; Top(b, new double2(480, 530), out tag);
                Assert.AreEqual(RibbonMesh.AreaTag, tag, 1e-3);
                // A flat part's normals are straight up on the sloped car park too (set as native data, not through mesh.normals).
                var uv3 = RoadVertex.UVs(b.Mesh, 3);
                var normals = RoadVertex.Normals(b.Mesh);
                int up = 0;
                for (int i = 0; i < uv3.Length; i++) if (Mathf.Abs(uv3[i].y - RibbonMesh.AreaTag) < 1e-3f) { Assert.AreEqual(Vector3.up, normals[i], $"area vertex {i}"); up++; }
                Assert.Greater(up, 0);
            }
            finally { Destroy(b); }
        }

        [Test]
        public void PedestrianSquareMeetsTheStreetsAroundIt()
        {
            var d = new RoadGraphData();
            d.Ways.Add(Way(1, "residential", 7, 300, 500, 500, 500, 700, 500));
            d.Ways.Add(Way(2, "pedestrian", 0, 500, 500, 500, 540));
            d.Areas.Add(Area(11, "pedestrian", 480, 540, 520, 540, 520, 580, 480, 580));   // the square at the street's end
            var b = Build(d, Flat);
            try
            {
                Assert.AreEqual(1, RibbonMesh.LastAreas);
                NoDefect(Continuity(b, new double2(500, 496), new double2(500, 578)), "from the street up the pedestrian street onto the square");
            }
            finally { Destroy(b); }
        }

        [Test]
        public void TramRailsLieOnTheStreetTheyRunIn()
        {
            var d = new RoadGraphData();
            d.Ways.Add(Way(1, "secondary", 10, 300, 500, 500, 500, 700, 500));
            var tram = new RoadWay { Id = 50 }; tram.Tags["railway"] = "tram";
            foreach (var (e, n) in new[] { (320.0, 501.0), (680.0, 501.0), (690.0, 560.0), (690.0, 700.0) }) tram.Nodes.Add(new Utm33(e, n));
            d.Rails.Add(tram);
            var b = Build(d, Flat);
            Mesh rails = null;
            try
            {
                rails = RailMesh.Build(d.Rails, Key.Origin, Key.Bounds, (double2 p, out bool st) => RailMesh.SurfaceY(b.Roads, p, out st), out float metres);
                Assert.IsNotNull(rails);
                Assert.AreEqual(560, metres, 8, "the 360 m in the street and the 200 m on its own bed past it");
                var v = rails.vertices; int checkedV = 0;
                foreach (var q in v)
                {
                    var p = new double2(q.x + Key.Origin.E, q.z + Key.Origin.N);
                    if (p.x > 670) continue;   // the bend off the street onto the bed
                    float top = Top(b, p, out _);
                    Assert.IsFalse(float.IsNaN(top));
                    Assert.AreEqual(top + RailMesh.Lift, q.y, 0.02f, "in the street: flush, just over it");
                    checkedV++;
                }
                Assert.Greater(checkedV, 100);
                Assert.IsFalse(b.Roads.JunctionSurfaceAt(new Utm33(500, 501), out _, out _), "no tram bed in the street");
                Assert.IsTrue(b.Roads.JunctionSurfaceAt(new Utm33(690, 650), out _, out _), "its bed where it leaves the street");
                var off = new RoadGraphData(); off.Rails.Add(tram);
                var empty = new RoadGraph(); empty.SetTile(Key, new RoadGraphData(), Flat);
                Assert.IsNull(RailMesh.Build(off.Rails, Key.Origin, Key.Bounds, (double2 p, out bool st) => RailMesh.SurfaceY(empty, p, out st), out _), "no street: no rails");
            }
            finally { Destroy(b); if (rails != null) Object.DestroyImmediate(rails); }
        }

        // ---- Phase 2: paths, railways, race tracks -------------------------------------------------------------------------------

        static RoadWay Rail(long id, string kind, params double[] en)
        {
            var w = new RoadWay { Id = id }; w.Tags["railway"] = kind;
            for (int i = 0; i + 1 < en.Length; i += 2) w.Nodes.Add(new Utm33(en[i], en[i + 1]));
            return w;
        }

        [Test]
        public void ParseSortsPathsRailwaysAndRaceTracks()
        {
            string json = "[" + string.Join(",",
                El("way", 1, "\"highway\":\"cycleway\",\"foot\":\"designated\"", Geom(59.9130, 10.7400, 59.9131, 10.7450)),
                El("way", 2, "\"railway\":\"rail\",\"gauge\":\"1435\"", Geom(59.9120, 10.7400, 59.9121, 10.7450)),
                El("way", 3, "\"highway\":\"raceway\"", Geom(59.9110, 10.7400, 59.9111, 10.7450))) + "]";
            var roads = OverpassSource.Parse(Json.Parse(json) as List<object>).Roads;
            CollectionAssert.AreEqual(new long[] { 1 }, roads.Paths.ConvertAll(w => w.Id), "a gang- og sykkelvei is a path strip, not a road");
            CollectionAssert.AreEqual(new long[] { 2 }, roads.Rails.ConvertAll(w => w.Id));
            CollectionAssert.AreEqual(new long[] { 3 }, roads.Ways.ConvertAll(w => w.Id), "a race track is a road");
            var race = roads.Ways[0];
            Assert.IsTrue(RoadGraph.IsBarred(race.Tags), "never part of a stage");
            Assert.AreEqual(1, RoadGraph.OnewayOf(race), "driven one way: no centre line");
            Assert.AreEqual(12f, RoadWidths.OfTags(race.Tags, out _), 1e-4);
            var la = RibbonMesh.LineAreasOf(roads);
            Assert.AreEqual(2, la.Count);
            Assert.AreEqual(RibbonMesh.CyclewayWidth, la.Find(l => l.Id == 1).Width);
            Assert.IsFalse(la.Find(l => l.Id == 2).Paved, "a railway bed is gravel");
            roads.Rails[0].Tags["service"] = "siding"; roads.Paths[0].Tags["bridge"] = "yes";
            Assert.AreEqual(0, RibbonMesh.LineAreasOf(roads).Count, "sidings and bridges are left out");
        }

        [Test]
        public void CyclePathMeetsTheRoadItCrossesWithoutAStep()
        {
            var d = new RoadGraphData();
            d.Ways.Add(Way(1, "secondary", 8, 300, 500, 500, 500, 700, 500));
            var cyc = Way(20, "cycleway", 0, 420, 600, 420, 560, 450, 520, 450, 480, 450, 420); d.Ways.Remove(cyc);
            d.Paths.Add(cyc);
            var b = Build(d, Slope);
            try
            {
                Assert.Greater(RibbonMesh.LastLineParts, 0, "the path polygon (one per 512 m square it reaches)");
                NoDefect(Continuity(b, new double2(450, 430), new double2(450, 515)), "along the path, across the road");
                NoDefect(Continuity(b, new double2(447, 524), new double2(422.5, 556.7)), "up the path on the hillside");
                NoDefect(Continuity(b, new double2(420, 563), new double2(420, 595)), "and on up it");
                Assert.IsTrue(b.Roads.JunctionSurfaceAt(new Utm33(450, 470), out _, out var surf));
                Assert.AreEqual(Surface.Asphalt, surf);
            }
            finally { Destroy(b); }
        }

        [Test]
        public void AStreetOverTheEdgeOfALowerSquareIsHandedToTheCarsGround()
        {
            // The junction of two pedestrian streets 1.2 m under the street beside it, reaching to its edge (Strandkaien, Bergen).
            float Quay(Utm33 p) => p.N > 505.5 ? 100.7f : 100f;
            var d = new RoadGraphData();
            d.Ways.Add(Way(1, "secondary", 7, 300, 510, 500, 510, 700, 510));
            d.Ways.Add(Way(2, "pedestrian", 8, 400, 501, 500, 501, 600, 501));
            d.Ways.Add(Way(3, "pedestrian", 8, 500, 410, 500, 501, 500, 504.5));
            var b = Build(d, Quay);
            try
            {
                Assert.IsTrue(b.Roads.OverlapTop(new Utm33(500, 507.5), out float y), "the street's own quads beside the junction");
                Assert.AreEqual(101.54f, y, 0.1f);
                Assert.IsFalse(b.Roads.OverlapTop(new Utm33(450, 507.5), out _), "none where the lower street is a drawn ribbon");
            }
            finally { Destroy(b); }
        }

        [Test]
        public void RoadsBesideEachOtherAreComparedAcrossACellsBorder()
        {
            // The street and the square above, but with a border of the 16 m grid (N 496) between them, and without one.
            foreach (double n in new[] { 491.0, 501.0 })
            {
                float Quay(Utm33 p) => p.N > n + 4.5 ? 100.7f : 100f;
                var d = new RoadGraphData();
                d.Ways.Add(Way(1, "secondary", 7, 300, n + 9, 500, n + 9, 700, n + 9));
                d.Ways.Add(Way(2, "pedestrian", 8, 400, n, 500, n, 600, n));
                d.Ways.Add(Way(3, "pedestrian", 8, 500, n - 91, 500, n, 500, n + 3.5));
                var b = Build(d, Quay);
                try { Assert.IsTrue(b.Roads.OverlapTop(new Utm33(500, n + 6.5), out _), $"the street's quads, the square at N {n}"); }
                finally { Destroy(b); }
            }
        }

        [Test]
        public void ARoadsSideReachesDownToAFallingRampBesideIt()
        {
            // A street 6 m wide on level ground and a ramp beside it that falls 7 m in 100: several pieces of the ramp lie in one cell of the look-up, and only the lowest is kept there (Bjørvika, 59.90597, 10.74419).
            float Ground(Utm33 p) => p.N > 496 ? 106f : 106f - 0.07f * (float)math.clamp(p.E - 420, 0, 100);
            var d = new RoadGraphData();
            d.Ways.Add(Way(1, "secondary", 7, 300, 500, 500, 500, 700, 500));
            d.Ways.Add(Way(2, "service", 4, 400, 492.5, 500, 492.5, 540, 492.5));
            var b = Build(d, Ground);
            try
            {
                RoadPolyline ramp = null; foreach (var l in b.Lines) if (l.Id == 2) ramp = l;
                float RampY(double e) { for (int i = 0; i + 1 < ramp.Samples.Count; i++) if (ramp.Samples[i + 1].P.x >= e) return math.lerp(ramp.Samples[i].RoadY, ramp.Samples[i + 1].RoadY, (float)((e - ramp.Samples[i].P.x) / (ramp.Samples[i + 1].P.x - ramp.Samples[i].P.x))); return float.NaN; }
                var foot = new Dictionary<int, float>();
                foreach (var v in b.Mesh.vertices)
                {
                    double e = Key.Origin.E + v.x, n = Key.Origin.N + v.z; if (e < 455 || e > 515 || n < 494.65 || n > 495.6) continue;
                    int k = (int)math.round(e * 2); foot[k] = foot.TryGetValue(k, out var y) ? math.min(y, v.y) : v.y;
                }
                Assert.Greater(foot.Count, 4, "the street's southern side");
                foreach (var f in foot) Assert.Less(f.Value, RampY(f.Key / 2.0) + 0.3f, $"the side ends in the air over the ramp at E {f.Key / 2.0}");
            }
            finally { Destroy(b); }
        }

        [Test]
        public void APathLiesLevelAcrossWhereTheRoadBesideItGoesDown()
        {
            // The road lies 4 m in the ground; the path runs along it, its inner edge in reach of the road's height, its outer one on the old ground.
            var d = new RoadGraphData();
            d.Ways.Add(Way(1, "secondary", 8, 300, 510, 500, 510, 700, 510));
            d.Paths.Add(Way(20, "cycleway", 0, 400, 499.5, 500, 499.5, 600, 499.5));
            float Old(Utm33 p) => math.abs(p.N - 510) < 2 ? 100f : 104f;
            float Across(bool level)
            {
                RibbonMesh.PathsLevel = level; var b = Build(d, Old); float most = 0;
                try
                {
                    for (double e = 420; e < 580; e += 7)
                        if (b.Roads.JunctionSurfaceAt(new Utm33(e, 498.2), out float y0, out _) && b.Roads.JunctionSurfaceAt(new Utm33(e, 500.8), out float y1, out _)) most = math.max(most, math.abs(y1 - y0) / 2.6f);
                    Assert.Greater(most, 0f, "the path is there"); return most;
                }
                finally { RibbonMesh.PathsLevel = true; Destroy(b); }
            }
            Assert.Greater(Across(false), 0.2f, "before: a slanting sheet (else this shows nothing)");
            Assert.LessOrEqual(Across(true), 0.11f);
        }

        [Test]
        public void APathBesideARoadAtTheFootOfACliffKeepsTheRoadsHeight()
        {
            // The terrain's grid has the rock high up where the path runs (Bontelabo, Bergen).
            float rock = 12;   // some 5 m where the ground is evened out for the path
            float Cliff(Utm33 p) => 100f + rock * (float)math.saturate((p.N - 505) / 2);
            var d = new RoadGraphData();
            d.Ways.Add(Way(1, "secondary", 8, 300, 500, 500, 500, 700, 500));
            d.Paths.Add(Way(20, "cycleway", 0, 400, 507, 500, 507, 600, 507));
            var b = Build(d, Cliff);
            try
            {
                Assert.IsTrue(b.Roads.JunctionSurfaceAt(new Utm33(500, 507), out float y, out _), "the path is drawn");
                Assert.Less(y, 101.1f, "level with the road beside it");
            }
            finally { Destroy(b); }
            rock = 24;
            b = Build(d, Cliff);
            try { Assert.IsTrue(b.Roads.JunctionSurfaceAt(new Utm33(500, 507), out float y, out _)); Assert.Greater(y, 109f, "10 m up it runs on a wall, or over a tunnel's mouth"); }
            finally { Destroy(b); }
        }

        [Test]
        public void LevelCrossingKeepsTheRoadWholeAndTheRailsRunAcrossIt()
        {
            var d = new RoadGraphData();
            d.Ways.Add(Way(1, "secondary", 8, 300, 500, 500, 500, 700, 500));
            d.Rails.Add(Rail(30, "rail", 510, 300, 505, 500, 500, 700));
            var b = Build(d, Flat);
            Mesh tracks = null;
            try
            {
                Assert.Greater(RibbonMesh.LastLineParts, 0, "the bed");
                Assert.IsFalse(b.Roads.JunctionSurfaceAt(new Utm33(505, 500), out _, out _), "no bed on the road");
                Assert.IsTrue(b.Roads.JunctionSurfaceAt(new Utm33(507.5, 400), out _, out var bed));
                Assert.AreEqual(Surface.Gravel, bed);
                NoDefect(Continuity(b, new double2(470, 499), new double2(540, 499)), "along the road over the crossing");
                NoDefect(Continuity(b, new double2(507.5, 420), new double2(503, 580)), "along the railway, over the road");
                tracks = RailMesh.Build(d.Rails, Key.Origin, Key.Bounds, (double2 p, out bool st) => RailMesh.SurfaceY(b.Roads, p, out st), out float metres);
                Assert.AreEqual(400, metres, 3, "rails all along: on the bed and across the road");
                int flush = 0, raised = 0;
                // (all along the strips: they have few vertices on a straight)
                var at = tracks.vertices; var tri = tracks.GetTriangles(1); var points = new List<Vector3>(); for (int k = 0; k < tri.Length; k++) { Vector3 e = at[tri[k]], f = at[tri[k % 3 == 2 ? k - 2 : k + 1]]; int n = Mathf.CeilToInt(Vector3.Distance(e, f)); for (int j = 0; j <= n; j++) points.Add(Vector3.Lerp(e, f, j / (float)Mathf.Max(1, n))); }
                foreach (var q in points)
                {
                    var p = new double2(q.x + Key.Origin.E, q.z + Key.Origin.N);
                    float top = Top(b, p, out _);
                    if (float.IsNaN(top)) continue;
                    float over = q.y - top;
                    if (math.abs(p.y - 500) < 2.5) { Assert.Less(over, RailMesh.Lift + 0.02f, "flush on the road"); flush++; }
                    else if (math.abs(p.y - 500) > 10) { Assert.LessOrEqual(over, RailMesh.RailTop + 0.02f); Assert.GreaterOrEqual(over, -0.02f); raised++; }
                }
                Assert.Greater(flush, 10); Assert.Greater(raised, 100);
            }
            finally { Destroy(b); if (tracks != null) Object.DestroyImmediate(tracks); }
        }

        /// <summary>
        /// Ål, Hallingdal 2026-12-15: a railway bed next to a coarse tile whose ground was not read yet blended its lattice ground with 0 m
        /// there (RoadGround answered 0, the sea), its kerbs sank towards sea level and the carve dug a pit 90 m deep beside the road. Ground
        /// that is not known (NaN) is left out of the blend, not read as 0 m.
        /// </summary>
        [Test]
        public void RailwayBedBesideGroundNotReadYet_StaysOnTheKnownGround()
        {
            var d = new RoadGraphData();
            d.Ways.Add(Way(1, "residential", 5, 200, 800, 200, 1200));   // a road to give the tile a ribbon
            d.Rails.Add(Rail(32, "rail", 300, 1012, 500, 1012, 700, 1012));   // 12 m into it: lattice corners there know no ground
            System.Func<Utm33, float> notRead = p => p.N >= 1000 ? float.NaN : 100f;   // north of N 1000: a coarse tile not in yet
            var roads = new RoadGraph();
            var lines = roads.SetTile(Key, d, Flat);
            var mesh = RibbonMesh.Build(lines, Key.Origin, Key.Bounds, null, d.Areas, notRead, RibbonMesh.LineAreasOf(d));
            roads.SetJunctionSurfaces(Key, RibbonMesh.LastJunctionSurfaces);
            try
            {
                int n = 0;
                for (double e = 320; e <= 680; e += 10)
                    if (roads.JunctionSurfaceAt(new Utm33(e, 1012), out float y, out _))
                    {
                        Assert.AreEqual(100.2, y, 0.4, $"the bed at E {e} on the nearest known ground (+ its lift), not towards 0 m");
                        n++;
                    }
                Assert.Greater(n, 30, "the bed is drawn");
            }
            finally { if (mesh != null) Object.DestroyImmediate(mesh); }
        }

        [Test]
        public void ARailwayBedMeetsItselfAcrossATileBorder()
        {
            var west = new TileKey(TileKind.Coarse, 0, 0); var east = new TileKey(TileKind.Coarse, 1, 0);
            double border = east.Bounds.MinE;
            var d = new RoadGraphData();
            d.Rails.Add(Rail(31, "rail", border - 400, 1000, border - 100, 1040, border + 100, 1080, border + 400, 1100));
            d.Ways.Add(Way(2, "residential", 5, border - 300, 900, border - 300, 1200));   // a road to give each tile a ribbon
            d.Ways.Add(Way(3, "residential", 5, border + 300, 900, border + 300, 1200));
            var shared = new RoadGraph();
            var bw = Build(d, Slope2, west, shared);
            var be = Build(d, Slope2, east, shared);
            try
            {
                var both = new Built { Roads = shared, Tris = new List<(Vector3, Vector3, Vector3, float, float)>(bw.Tris) };
                both.Tris.AddRange(be.Tris);
                // Across the border along the bed's centre: no hole, no step where the two tiles' parts meet.
                NoDefect(Continuity(both, new double2(border - 30, 1054), new double2(border + 30, 1066)), "along the bed across the border");
                foreach (double dn in new[] { -1.2, 0, 1.2 })
                {
                    var p = new double2(border, 1060 + dn);
                    Assert.AreEqual(Top(bw, p - new double2(0.01, 0), out _), Top(be, p + new double2(0.01, 0), out _), 0.005, "both tiles' parts at one height on the border");
                }
            }
            finally { Destroy(bw); Destroy(be); }
        }

        /// <summary>Ground rising 4 % to the east (a railway across a hillside).</summary>
        static float Slope2(Utm33 p) => 100f + 0.04f * (float)(p.E - 1500);

        /// <summary>Universitetsgata at Pilestredet (RoadEndTests) with the 4 m pedestrian stub w1058191592 that the road answer now carries: the
        /// south piece goes on as the stub, so the barrier stands at the stub's end; the gap over the construction site stays closed.</summary>
        [Test]
        public void ADenseTileKeepsItsRoadsideAndLargestCarParksAndDropsTinyOnes()
        {
            var own = new Bounds25833(0, 0, 2048, 2048);
            System.Func<double, double, double, RoadArea> sq = (e, n, side) => Area((long)(e * 10000 + n), "parking", e, n, e + side, n, e + side, n + side, e, n + side);
            // A small town: every area is kept, however small.
            var few = new List<RoadArea> { sq(100, 100, 5), sq(300, 300, 20) };
            Assert.AreEqual(2, RibbonMesh.BudgetAreas(few, own, a => false, out int none).Count);
            Assert.AreEqual(0, none);
            // A dense tile: tiny ones go, the roadside ones stay, the largest backyard ones fill the budget.
            var many = new List<RoadArea>();
            var roadside = sq(10, 10, 13);                                  // 169 m², touches a road
            many.Add(roadside);
            many.Add(sq(40, 10, 10));                                       // 100 m²: too small
            for (int i = 0; i < RibbonMesh.AreaBudgetPerTile + 10; i++) many.Add(sq(100 + i * 30, 500, 13 + i * 0.5));
            var elsewhere = sq(3000, 3000, 30);                             // another tile owns it: passes through
            many.Add(elsewhere);
            var kept = RibbonMesh.BudgetAreas(many, own, a => a == roadside, out int dropped);
            Assert.Contains(roadside, kept);
            Assert.Contains(elsewhere, kept);
            Assert.AreEqual(RibbonMesh.AreaBudgetPerTile + 1, kept.Count, "the budget plus the area another tile owns");
            Assert.AreEqual(1 + 11, dropped, "the tiny one and the smallest backyard ones");
            Assert.IsFalse(kept.Exists(a => RibbonMesh.AreaM2(a) < RibbonMesh.AreaMinM2));
            Assert.Contains(many[many.Count - 2], kept, "the largest backyard one");
            Assert.IsFalse(kept.Contains(many[2]), "the smallest backyard one");
        }

        [Test]
        public void UniversitetsgataGoesOnAsThePedestrianStubAndIsClosedAtItsEnd()
        {
            var d = new RoadGraphData();
            void W(long id, string kind, params (double e, double n)[] pts) { var w = new RoadWay { Id = id }; w.Tags["highway"] = kind; foreach (var p in pts) w.Nodes.Add(new Utm33(p.e, p.n)); d.Ways.Add(w); }
            W(884806335, "residential", (261809.06, 6649779.59), (261809.94, 6649780.99), (261812.15, 6649784.52), (261830.51, 6649811.54),
                (261845.47, 6649833.55), (261847.59, 6649836.69), (261859.91, 6649855.49));
            W(221069101, "residential", (261912.49, 6649932.82), (261909.14, 6649928.08), (261908.73, 6649927.48), (261879.19, 6649884.20), (261871.64, 6649872.77));
            // w1058191592 (Tullinpassasjen, highway=pedestrian): from the south piece's end 4 m on (norway-latest 2026-12-07, EPSG:25833).
            var end = new double2(261859.91, 6649855.49);
            var dir = math.normalize(new double2(11.73, 17.28));
            var stubEnd = end + dir * 4.0;
            W(1058191592, "pedestrian", (end.x, end.y), (stubEnd.x, stubEnd.y));
            var ends = RoadEnds.Find(d, new Bounds25833(260000, 6648000, 264000, 6652000));
            Assert.IsFalse(ends.Exists(e => e.Way == 884806335), "the south piece goes on: not a closed end");
            var stub = ends.Find(e => e.Way == 1058191592);
            Assert.AreEqual(stubEnd.x, stub.At.E, 1e-6, "the barrier moves to the stub's end");
            Assert.IsTrue(ends.Exists(e => e.Way == 221069101), "the north piece's end stays closed");
        }
    }
}
