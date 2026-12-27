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
    /// Tram rails never block a car (owner 2026-12-17, Solli plass in Oslo: "tram rails in the street like this should not block the cars"):
    /// where a track crosses a surface a car drives on — a carriageway, a junction piece, a car park — the road wins. No railway or tram bed
    /// (gravel, closed to cars in learner mode) is drawn over it, the car's ground there is the road's own surface, and the rails lie flush
    /// in it (<see cref="RailMesh.Lift"/> over it, never on sleepers <see cref="RailMesh.RailTop"/> high). Each case is also run with the
    /// old rule (<see cref="RibbonMesh.RoadWinsOverBeds"/> false) to show it finds the defect.
    /// </summary>
    public class TramStreetTests
    {
        static readonly TileKey Key = new TileKey(TileKind.Coarse, 0, 0);
        static float Flat(Utm33 p) => 100f;

        static RoadWay Way(long id, string kind, float width, params double[] en)
        {
            var w = new RoadWay { Id = id };
            w.Tags["highway"] = kind;
            if (width > 0) w.Tags["width"] = width.ToString(System.Globalization.CultureInfo.InvariantCulture);
            for (int i = 0; i + 1 < en.Length; i += 2) w.Nodes.Add(new Utm33(en[i], en[i + 1]));
            return w;
        }

        static RoadWay Tram(long id, params double[] en)
        {
            var w = new RoadWay { Id = id }; w.Tags["railway"] = "tram";
            for (int i = 0; i + 1 < en.Length; i += 2) w.Nodes.Add(new Utm33(en[i], en[i + 1]));
            return w;
        }

        static RoadArea Parking(long id, params double[] en)
        {
            var a = new RoadArea { Id = id, Kind = "parking" }; a.Tags["amenity"] = "parking";
            for (int i = 0; i + 1 < en.Length; i += 2) a.Outer.Add(new Utm33(en[i], en[i + 1]));
            a.Outer.Add(a.Outer[0]);
            return a;
        }

        /// <summary>The drivable polygons (junction pieces, car parks) the build wrote, and the polygons closed to cars (beds, paths).</summary>
        static (List<JunctionPatch> open, List<JunctionPatch> closed) Patches()
        {
            var open = new List<JunctionPatch>(); var closed = new List<JunctionPatch>();
            foreach (var jp in RibbonMesh.LastJunctionSurfaces) (jp.NoCars ? closed : open).Add(jp);
            return (open, closed);
        }

        static bool Inside(JunctionPatch jp, double2 p, out float y)
        {
            y = 0;
            for (int t = 0; t + 2 < jp.Tri.Length; t += 3)
            {
                double2 a = jp.TriP[jp.Tri[t]], v0 = jp.TriP[jp.Tri[t + 1]] - a, v1 = jp.TriP[jp.Tri[t + 2]] - a, v2 = p - a;
                double den = v0.x * v1.y - v1.x * v0.y;
                if (math.abs(den) < 1e-12) continue;
                double w1 = (v2.x * v1.y - v1.x * v2.y) / den, w2 = (v0.x * v2.y - v2.x * v0.y) / den, w0 = 1 - w1 - w2;
                if (w0 < -1e-9 || w1 < -1e-9 || w2 < -1e-9) continue;
                y = (float)(w0 * jp.TriY[jp.Tri[t]] + w1 * jp.TriY[jp.Tri[t + 1]] + w2 * jp.TriY[jp.Tri[t + 2]]);
                return true;
            }
            return false;
        }

        /// <summary>
        /// Builds the tile and walks the track every 0.25 m, both rails and the middle: at each point inside a drivable polygon of the build,
        /// the polygon on top (RoadGraph.PatchAt) must be open to cars and the car's ground (RoadGraph.JunctionSurfaceAt) the drivable one's
        /// height within 3 cm; the rails over it lie within <see cref="RailMesh.Lift"/> + 2 cm of it. Returns the defects and the points tested.
        /// </summary>
        static (int defects, int tested, string first) Walk(RoadGraphData d, RoadWay tram)
        {
            var roads = new RoadGraph();
            var lines = roads.SetTile(Key, d, Flat);
            var mesh = RibbonMesh.Build(lines, Key.Origin, Key.Bounds, null, d.Areas, Flat, RibbonMesh.LineAreasOf(d));
            var (open, _) = Patches();
            roads.SetJunctionSurfaces(Key, RibbonMesh.LastJunctionSurfaces);
            var rails = RailMesh.Build(d.Rails, Key.Origin, Key.Bounds, (double2 p, out bool st) => RailMesh.SurfaceY(roads, p, out st), out _);
            int defects = 0, tested = 0; string first = null;
            try
            {
                for (int i = 0; i + 1 < tram.Nodes.Count; i++)
                {
                    double2 a = new double2(tram.Nodes[i].E, tram.Nodes[i].N), b = new double2(tram.Nodes[i + 1].E, tram.Nodes[i + 1].N);
                    double len = math.distance(a, b); double2 t = (b - a) / len, n = new double2(-t.y, t.x);
                    for (double s = 0; s <= len; s += 0.25)
                        foreach (double off in new[] { 0, -RailMesh.Gauge * 0.5, RailMesh.Gauge * 0.5 })
                        {
                            var p = a + t * s + n * off;
                            float drivable = float.NaN;
                            foreach (var jp in open) if (Inside(jp, p, out float y) && (float.IsNaN(drivable) || y > drivable)) drivable = y;
                            if (float.IsNaN(drivable)) continue;
                            tested++;
                            var u = new Utm33(p.x, p.y);
                            roads.PatchAt(u, out bool closed);
                            roads.JunctionSurfaceAt(u, out float car, out _);
                            string why = closed ? "a polygon closed to cars on top" : math.abs(car - drivable) > 0.03f ? $"car's ground {car - drivable:+0.000;-0.000} m off the road" : null;
                            if (why != null) { defects++; first ??= $"({p.x:0.00}, {p.y:0.00}): {why}"; }
                        }
                }
                if (rails != null)
                    foreach (var v in rails.vertices)
                    {
                        var p = new double2(v.x + Key.Origin.E, v.z + Key.Origin.N);
                        float drivable = float.NaN;
                        foreach (var jp in open) if (Inside(jp, p, out float y) && (float.IsNaN(drivable) || y > drivable)) drivable = y;
                        if (float.IsNaN(drivable)) continue;
                        tested++;
                        if (v.y - drivable > RailMesh.Lift + 0.02f) { defects++; first ??= $"rail vertex at ({p.x:0.00}, {p.y:0.00}) {v.y - drivable:0.000} m over the road"; }
                    }
            }
            finally
            {
                if (mesh != null) Object.DestroyImmediate(mesh);
                if (rails != null) Object.DestroyImmediate(rails);
            }
            return (defects, tested, first);
        }

        static void RoadWins(RoadGraphData d, RoadWay tram, string what)
        {
            try
            {
                RibbonMesh.RoadWinsOverBeds = false;
                var before = Walk(d, tram);
                Assert.Greater(before.tested, 20, what + ": the track crosses a drivable polygon");
                Assert.Greater(before.defects, 0, what + ": the old rule drew the bed over it (the test sees the defect)");
                RibbonMesh.RoadWinsOverBeds = true;
                var after = Walk(d, tram);
                Assert.Greater(after.tested, 20);
                Assert.AreEqual(0, after.defects, $"{what}: {after.first} ({after.defects} of {after.tested} points)");
            }
            finally { RibbonMesh.RoadWinsOverBeds = true; }
        }

        [Test]
        public void TramAcrossACarPark_LeavesItWholeAndTheRailsFlush()
        {
            var d = new RoadGraphData();
            d.Ways.Add(Way(1, "residential", 6, 300, 500, 400, 500, 500, 500, 600, 500, 700, 500));
            d.Areas.Add(Parking(10, 460, 504, 545, 504, 545, 560, 460, 560));
            var tram = Tram(50, 430, 530, 470, 531, 540, 533, 580, 534);
            d.Rails.Add(tram);
            RoadWins(d, tram, "a tram line across a car park");
        }

        /// <summary>A path and a pedestrian square drawn over a junction piece or car park, up to 0.4 m higher, swallowed the car's wheels (Oslo centre, 2026-12-27).</summary>
        [TestCase(true)] [TestCase(false)]
        public void PathsAndSquaresLeaveCarParksWhole(bool square)
        {
            if (!RibbonMesh.PathsLeaveRoadsWhole) Assert.Ignore("switched off until it is cheap (RibbonMesh.PathsLeaveRoadsWhole)");
            var d = new RoadGraphData();
            d.Ways.Add(Way(1, "residential", 6, 300, 500, 400, 500, 500, 500, 600, 500, 700, 500));
            d.Areas.Add(Parking(10, 460, 504, 545, 504, 545, 560, 460, 560));
            if (square) { var a = new RoadArea { Id = 11, Kind = "pedestrian" }; a.Tags["highway"] = "pedestrian"; foreach (var (e, n) in new[] { (520.0, 520.0), (580.0, 520.0), (580.0, 575.0), (520.0, 575.0), (520.0, 520.0) }) a.Outer.Add(new Utm33(e, n)); d.Areas.Add(a); }
            else { var w = new RoadWay { Id = 60 }; w.Tags["highway"] = "footway"; foreach (var (e, n) in new[] { (430.0, 530.0), (500.0, 532.0), (580.0, 534.0) }) w.Nodes.Add(new Utm33(e, n)); d.Paths.Add(w); }
            int Over()
            {
                Object.DestroyImmediate(RibbonMesh.Build(new RoadGraph().SetTile(Key, d, Flat), Key.Origin, Key.Bounds, null, d.Areas, Flat, RibbonMesh.LineAreasOf(d)));
                var (open, closed) = Patches(); int over = 0;
                Assert.Greater(open.Count, 0); Assert.Greater(closed.Count, 0, "the path or square is there");
                foreach (var c in closed) for (int t = 0; t + 2 < c.Tri.Length; t += 3)
                {
                    var g = (c.TriP[c.Tri[t]] + c.TriP[c.Tri[t + 1]] + c.TriP[c.Tri[t + 2]]) / 3;
                    foreach (var o in open) if (Inside(o, g, out _)) { over++; break; }
                }
                return over;
            }
            try { RibbonMesh.RoadWinsOverBeds = false; Assert.Greater(Over(), 0, "before: drawn over it"); RibbonMesh.RoadWinsOverBeds = true; Assert.AreEqual(0, Over()); }
            finally { RibbonMesh.RoadWinsOverBeds = true; }
        }

        [Test]
        public void TramTurningThroughAJunctionCorner_LeavesThePieceWholeAndTheRailsFlush()
        {
            // A wide crossing (two 12 m streets): the tram turns from the west arm into the south arm on a 20 m curve through the junction's
            // south-west corner, outside both streets' bands where the curve cuts the corner's kerb fillet.
            var d = new RoadGraphData();
            d.Ways.Add(Way(1, "primary", 12, 300, 500, 500, 500, 700, 500));
            d.Ways.Add(Way(2, "primary", 12, 500, 300, 500, 500, 500, 700));
            var pts = new List<double> { 300, 497 };
            for (int k = 0; k <= 12; k++)
            {
                double ang = math.PI / 2 * k / 12;   // a quarter circle round (470, 467), radius 30: from (470, 497) to (500, 467)
                pts.Add(470 + 30 * math.sin(ang)); pts.Add(467 + 30 * math.cos(ang));
            }
            pts.Add(497); pts.Add(300);
            var tram = Tram(51, pts.ToArray());
            d.Rails.Add(tram);
            RoadWins(d, tram, "a tram turning through a junction corner");
        }
    }
}
