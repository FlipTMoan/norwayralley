using System.Collections.Generic;
using NUnit.Framework;
using Rally.Core;
using Rally.Geo;
using Rally.Roads;
using Rally.World;
using Unity.Collections;
using Unity.Mathematics;
using UnityEngine;

namespace Rally.Tests.World
{
    /// <summary>
    /// Norway's famous landmarks (plan_20261214_landmarks): records keyed by (OSM type, id) and sourced, the triangle budgets, heights
    /// against the published numbers, the house-style overrides (tier S), and a landmark or a point record on its tile.
    /// </summary>
    public class LandmarkTests
    {
        static LandmarkSpec Get(string slug)
        {
            foreach (var s in LandmarkTable.All) if (s.Slug == slug) return s;
            Assert.Fail("no record " + slug);
            return null;
        }

        static StaveChurchPiece Mesh(LandmarkSpec s) => Buildings.LandmarkMeshes(s, float2.zero, _ => 0f, s.Footprint);

        static void Free(StaveChurchPiece p) { foreach (var m in p.Lods) if (m != null) Object.DestroyImmediate(m); }

        [Test]
        public void EveryRecordIsKeyedOnceSourcedAndHasAShape()
        {
            var keys = new HashSet<(char, long)>(); var slugs = new HashSet<string>();
            Assert.AreEqual(44, LandmarkTable.All.Length, "eleven ruins, fortresses and rest stops (2026-12-31); the shop of Espa Bolleland (2026-12-27); the owner's list of 24 (plan §2) as records; Bergenhus and Fram are two each, Bryggen, "
                + "Stiftsgården, Eidsvoll and Kristiansten are restyled houses; 2026-12-15 Munkholmen (kastell + walls) and the Olav Tryggvason column; "
                + "2026-12-17 Vigelandsparken and Torghatten; 2026-12-27 Munks tårn, Det dobbelte batteri and Slottsplassen");
            foreach (var s in LandmarkTable.All)
            {
                Assert.IsTrue(slugs.Add(s.Slug), s.Slug);
                Assert.IsFalse(string.IsNullOrEmpty(s.Src), s.Slug + ": sources");
                if (s.IsPoint) Assert.IsTrue(s.Shape != LandmarkShape.None || s.Walls.Length > 0 || s.Parts.Length > 0 || s.Ruins.Length > 0, s.Slug + ": a point record draws something");
                else
                {
                    Assert.IsTrue(keys.Add((s.Type, s.Id)), s.Slug + ": one record per OSM object");
                    StringAssert.Contains("OSM", s.Src, s.Slug + ": the footprint is a source");
                    Assert.IsNotNull(s.Footprint, s.Slug);
                    Assert.IsTrue(s.Parts.Length > 0 || s.Bodies.Length > 0 || s.Sweeps.Length > 0 || s.Shape != LandmarkShape.None, s.Slug);
                }
                foreach (var p in s.Parts)
                {
                    Assert.GreaterOrEqual(p.Ring.Length, 3, s.Slug);
                    Assert.Greater(p.H, p.MinH, s.Slug);
                    Assert.LessOrEqual(p.RoofH, p.H - p.MinH + 0.01f, s.Slug);
                }
                // Anchors in Norway's EPSG:25833 range.
                Assert.That(s.Anchor.x, Is.InRange(-100000, 1150000), s.Slug);
                Assert.That(s.Anchor.y, Is.InRange(6400000, 7950000), s.Slug);
            }
        }

        [Test]
        public void RelationsAndWaysAreDifferentKeys()
        {
            Assert.IsNotNull(Landmarks.For('r', 21003810), "Ishavskatedralen is a relation");
            Assert.IsNull(Landmarks.For('w', 21003810), "a way with the same number is something else");
            Assert.IsNotNull(Landmarks.For('w', 417245741), "Nidarosdomen");
            Assert.AreEqual('r', Landmarks.TypeOf(new Dictionary<string, string> { ["type"] = "multipolygon" }));
            Assert.AreEqual('w', Landmarks.TypeOf(new Dictionary<string, string> { ["building"] = "church" }));
            Assert.AreEqual('w', Landmarks.TypeOf(null));
            Assert.IsTrue(Landmarks.Hidden('w', 165340938), "a building drawn as part of Holmenkollbakken");
            Assert.IsFalse(Landmarks.Hidden('r', 165340938));
        }

        [Test]
        public void TheRestyledHousesTakeTheirRealColours()
        {
            var s = new HouseStyle { Wall = HouseStyles.Blue, Roof = HouseStyles.Membrane, Shape = RoofShape.Flat };
            Assert.IsTrue(Landmarks.Restyle('w', 87313159, ref s), "Stiftsgården");
            Assert.AreEqual(HouseStyles.Ochre, s.Wall); Assert.AreEqual(RoofShape.Hipped, s.Shape);
            var b = new HouseStyle();
            Assert.IsTrue(Landmarks.Restyle('w', 331274541, ref b), "a Bryggen gable");
            Assert.AreEqual(RoofShape.Gable, b.Shape);
            var o = new HouseStyle { Wall = HouseStyles.Blue };
            Assert.IsFalse(Landmarks.Restyle('w', 1, ref o));
            Assert.IsFalse(Landmarks.Restyle('r', 87313159, ref o), "only ways");
            Assert.AreEqual(HouseStyles.Blue, o.Wall);
        }

        [Test]
        public void HeightsMatchThePublishedNumbers()
        {
            var cases = new (string slug, float top, float tol)[]
            {
                ("nidarosdomen", 87f, 0.5f),        // SNL: spire 87 m (2016)
                ("ishavskatedralen", 35f, 0.5f),    // WP no: 35 m
                ("radhuset", 66f, 0.5f),            // WP no: east tower 66 m
                ("holmenkollbakken", 60f, 6f),      // OSM tower 60 m, WP en 64 m superstructure
                ("lindesnes-fyr", 16.7f, 0.5f),     // WP en: 16.1 m tower + the finial
                ("vikingskipet", 36f, 1f),          // visitnorway: 36 m
                ("frammuseet", 26f, 0.5f),          // OSM 26 m A-frame
                ("operahuset", 36f, 0.5f),          // fly tower: 1.8 × the 20 m stage roof in ref 12
                ("slottet", 72f, 0.5f),             // metres above the sea (Asl): the flagpole; the walls: ThePalaceIsMeasured
                ("slottsplassen", 39.8f, 0.05f),    // DOM: the monument
                ("olav-tryggvason", 18f, 0.05f),    // OSM n78348 height 18, no.wiki: 18 m with the statue
                ("munkholmen", 17f, 0.05f),         // est.: tower 14 m + 3 m pyramidal roof
            };
            foreach (var (slug, top, tol) in cases)
            {
                var p = Mesh(Get(slug));
                try { Assert.AreEqual(top, p.Top, tol, slug); }
                finally { Free(p); }
            }
        }

        [Test]
        public void KnownFixesStay()
        {
            // 2026-12-15 review: Nidaros in grey-green soapstone (not OSM's light grey), Slottet's pediment on six columns, the Opera's roof white.
            foreach (var p in Get("nidarosdomen").Parts) Assert.AreNotEqual(0xc3c0b9u, p.Wall, "Nidaros wall colour");
            int cols = 0;
            foreach (var p in Get("slottet").Parts) if (p.Ring.Length == 8) { cols++; Assert.AreEqual(44.3f, p.MinH); Assert.AreEqual(54.9f, p.H); }
            Assert.AreEqual(6, cols, "Slottet columns, from the balcony to the entablature");
            foreach (var p in Get("operahuset").Parts) Assert.AreEqual(0xf2f0eau, p.RoofRgb, "Opera roof");
            // In-game check: Holmenkollen's stack from one base (not a staircase hanging over the hill); Nordkapphallen's sphere on
            // its cone, not above the apex.
            Assert.IsTrue(Get("holmenkollbakken").OneBase, "Holmenkollen one base");
            foreach (var p in Get("nordkapphallen").Parts) if (p.Roof == LandmarkRoof.Dome) Assert.Less(p.MinH, 13f, "sphere drum on the cone");
        }

        [Test]
        public void EveryLandmarkStaysInItsTriangleBudget()
        {
            // plan §4: LOD0 ≤ 3 k each, Nidarosdomen ≤ 5 k, Akershus castle ≤ 4 k and walls ≤ 2 k; LODs never grow.
            foreach (var s in LandmarkTable.All)
            {
                if (s.Shape == LandmarkShape.Park || s.Shape == LandmarkShape.Arch) continue;   // their own budgets: VigelandParkTests, TorghattenTests
                var p = Mesh(s);
                try
                {
                    int max = s.Slug == "nidarosdomen" ? 5000 : s.Slug == "akershus" ? 4000 : s.Slug == "akershus-festning" ? 1500 : 3000;
                    Assert.Greater(p.Triangles[0], 10, s.Slug + ": draws something");
                    Assert.LessOrEqual(p.Triangles[0], max, s.Slug + " LOD0");
                    Assert.LessOrEqual(p.Triangles[1], p.Triangles[0], s.Slug + " LOD1");
                    Assert.LessOrEqual(p.Triangles[2], p.Triangles[1], s.Slug + " LOD2");
                }
                finally { Free(p); }
            }
        }

        static Building Footprint(LandmarkSpec s, double2 shift)
        {
            var b = new Building { Id = s.Id };
            b.Tags["building"] = "yes";
            if (s.Type == 'r') b.Tags["type"] = "multipolygon";
            foreach (var p in s.Footprint) b.Polygon.Add(new Utm33(s.Anchor.x + p.x + shift.x, s.Anchor.y + p.y + shift.y));
            return b;
        }

        [Test]
        public void ALandmarkOnItsTileReplacesTheHouseWithBoxColliderAndPad()
        {
            FloatingOrigin.Set(new Utm33(0, 0));
            var nid = Get("nidarosdomen"); var twist = Get("the-twist");
            foreach (var s in new[] { nid, twist })
            {
                var key = TileKey.At(TileKind.Coarse, new Utm33(s.Anchor.x, s.Anchor.y));
                var f = new Features();
                f.Buildings.Add(Footprint(s, 0));
                var ws = new Building { Id = s.Id };   // the same number as a way, if it were one: an ordinary house elsewhere
                foreach (var p in s.Footprint) ws.Polygon.Add(new Utm33(s.Anchor.x + p.x * 0.1 + 300, s.Anchor.y + p.y * 0.1));
                ws.Tags["building"] = "house";
                if (s.Type == 'w') ws = null;
                if (ws != null) f.Buildings.Add(ws);
                var set = Buildings.Build(f, key, _ => 10f, _ => 0f, null);
                try
                {
                    var points = new List<LandmarkSpec>();   // a point record on the same tile (the Olav column by Nidaros) is drawn too
                    Landmarks.PointsIn(new double2(key.Origin.E, key.Origin.N), key.SizeM, points);
                    Assert.AreEqual(1 + points.Count, set.Landmarks.Count, s.Slug);
                    Assert.AreEqual(s == twist ? 0 : 1, set.Pads.Count, s.Slug + ": no pad over the river");
                    Assert.GreaterOrEqual(set.Boxes.Count, 1, s.Slug);
                    Assert.AreEqual((s.NoCollider ? 0 : 1) + points.Count, set.ColliderMeshes.Count, s.Slug + ": the wall collider round the footprint (+ the point's own)");
                    Assert.IsNull(set.Mesh, s.Slug + ": not also a generic box");
                    var b = set.Landmarks[0].Lods[0].bounds;
                    var c = (float2)(s.Anchor - new double2(key.Origin.E, key.Origin.N));
                    Assert.Less(math.distance(new float2(b.center.x, b.center.z), c), 40f, s.Slug + ": drawn where the footprint is");
                }
                finally { set.DestroyMeshes(); }
            }
        }

        [Test]
        public void APointRecordIsBuiltOnceByTheTileHoldingItsAnchor()
        {
            FloatingOrigin.Set(new Utm33(0, 0));
            var fyr = Get("lindesnes-fyr");
            var key = TileKey.At(TileKind.Coarse, new Utm33(fyr.Anchor.x, fyr.Anchor.y));
            var next = new TileKey(TileKind.Coarse, key.I + 1, key.J);
            var a = Buildings.Build(new Features(), key, _ => 20f, _ => 0f, null);
            var b = Buildings.Build(new Features(), next, _ => 20f, _ => 0f, null);
            try
            {
                Assert.AreEqual(1, a.Landmarks.Count, "on an empty tile too");
                Assert.AreEqual(0, b.Landmarks.Count);
                Assert.AreEqual(16.7f + 20f, a.Landmarks[0].Top, 0.6f, "on the ground");
                Assert.AreEqual(1, a.ColliderMeshes.Count, "a small collider round the tower");
            }
            finally { a.DestroyMeshes(); b.DestroyMeshes(); }
        }

        [Test]
        public void TheTrondheimLandmarksStandOnTheirSites()
        {
            // 2026-12-15: the Olav Tryggvason column on its tile, on the ground, with the small collider round its steps; Munkholmen's
            // kastell keyed by its OSM way, its walls on the island (the outline's corners all within 75 m of the anchor (the islet is 480 × 200 m), 20 m of the kastell).
            FloatingOrigin.Set(new Utm33(0, 0));
            var olav = Get("olav-tryggvason");
            var key = TileKey.At(TileKind.Coarse, new Utm33(olav.Anchor.x, olav.Anchor.y));
            var set = Buildings.Build(new Features(), key, _ => 12f, _ => 0f, null);
            try
            {
                Assert.AreEqual(1, set.Landmarks.Count, "the column");
                Assert.AreEqual(12f + 18f, set.Landmarks[0].Top, 0.05f, "18 m over Torvet");
                Assert.AreEqual(1, set.ColliderMeshes.Count, "solid at its base");
                Assert.AreEqual(0, set.Pads.Count, "no carve under a point");
            }
            finally { set.DestroyMeshes(); }
            Assert.AreSame(Get("munkholmen"), Landmarks.For('w', 88196557));
            var walls = Get("munkholmen-festning");
            Assert.AreEqual(1, walls.Walls.Length);
            var kastell = (float2)(Get("munkholmen").Anchor - walls.Anchor);
            foreach (var p in walls.Walls[0].Line) Assert.Less(math.length(p), 75f, "on the islet");
            Assert.Less(math.length(kastell), 20f, "the walls round the kastell");
        }

        /// <summary>Akershus, 59.90666, 10.73787 (2026-12-24): the gate road ran into an unbroken rampart. It is open where a car road crosses it, and only there.</summary>
        [Test]
        public void ARampartIsOpenWhereACarRoadGoesThrough()
        {
            RoadWay Way(long id, string kind, double e0, double n0, double e1, double n1)
            {
                var w = new RoadWay { Id = id }; w.Tags["highway"] = kind; w.Tags["width"] = "6";
                for (int i = 0; i <= 10; i++) w.Nodes.Add(new Utm33(math.lerp(e0, e1, i / 10.0), math.lerp(n0, n1, i / 10.0)));
                return w;
            }
            // The rampart runs east from E 1000 to E 1100 on N 1000, 7 m wide at its foot: a street through it at E 1050, one along its foot, a footpath through it at E 1080.
            var d = new RoadGraphData(); d.Ways.AddRange(new[] { Way(1, "residential", 1050, 900, 1050, 1100), Way(2, "residential", 1000, 1007, 1030, 1007), Way(3, "footway", 1080, 950, 1080, 1050) });
            var roads = new RoadGraph(); roads.SetTile(TileKey.At(TileKind.Coarse, new Utm33(1050, 1000)), d, _ => 20f);
            var wall = new[] { new LandmarkWall { Line = new[] { new float2(0, 0), new float2(100, 0) }, Height = 7, Base = 7, Top = 3 } };
            var open = Buildings.OpenAtRoads(wall, new double2(1000, 1000), _ => 20f, roads);
            Assert.AreEqual(2, open.Length, "one gate");
            Assert.AreEqual(0f, open[0].Line[0].x, 0.01f); Assert.AreEqual(100f, open[1].Line[open[1].Line.Length - 1].x, 0.01f, "the ends stay");
            float left = 50 - open[0].Line[open[0].Line.Length - 1].x, right = open[1].Line[0].x - 50;
            Assert.That(left, Is.InRange(3f + Buildings.GateClearM, 5f)); Assert.That(right, Is.InRange(3f + Buildings.GateClearM, 5f));
            Assert.AreSame(wall, Buildings.OpenAtRoads(wall, new double2(1000, 1000), _ => 20f, null), "no roads known: as drawn before");
        }

        /// <summary>Akershus (2026-12-27): the ramparts have measured feet and crowns; they hold the ground behind them instead of standing 7 m over it on both sides, and never hang over the ground outside.</summary>
        [Test]
        public void FortressWallsHaveTheirMeasuredHeightsAndAreSolid()
        {
            var walls = Get("akershus-festning");
            Assert.AreEqual(29, walls.Walls.Length);
            foreach (var w in walls.Walls)
            {
                Assert.AreEqual(w.Line.Length, w.Foot.Length); Assert.AreEqual(w.Line.Length, w.Crown.Length);
                for (int i = 0; i < w.Line.Length; i++) { Assert.Greater(w.Crown[i], w.Foot[i], "a crown over its foot"); Assert.That(w.Foot[i], Is.InRange(2f, 30f)); Assert.That(w.Crown[i] - w.Foot[i], Is.LessThan(20f)); }
            }
            // The ground outside drawn 3 m lower than measured (an 8 m grid at the cliff): the face goes on down to it.
            var p0 = Buildings.LandmarkMeshes(walls, 0, _ => 0f, null);
            var col = Buildings.LandmarkWallCollider(walls, 0, _ => 0f);
            try
            {
                Assert.AreEqual(31f, p0.Top, 1.5f, "the upper rampart, metres above the sea");
                Assert.LessOrEqual(p0.Lods[0].bounds.min.y, -0.9f, "no gap under a wall");
                Assert.IsNotNull(col); Assert.Greater(col.triangles.Length / 3, 500);
            }
            finally { Free(p0); Object.DestroyImmediate(col); }
        }

        /// <summary>A gate cut into a measured rampart: the pieces keep the heights they had along the wall.</summary>
        [Test]
        public void AMeasuredRampartKeepsItsHeightsAtAGate()
        {
            var way = new RoadWay { Id = 1 }; way.Tags["highway"] = "service"; way.Tags["width"] = "6";
            for (int i = 0; i <= 10; i++) way.Nodes.Add(new Utm33(1050, 900 + 20 * i));
            var d = new RoadGraphData(); d.Ways.Add(way);
            var roads = new RoadGraph(); roads.SetTile(TileKey.At(TileKind.Coarse, new Utm33(1050, 1000)), d, _ => 20f);
            var wall = new[] { new LandmarkWall { Line = new[] { new float2(0, 0), new float2(100, 0) }, Height = 0, Base = 1.5f, Top = 1.8f, Foot = new[] { 10f, 20f }, Crown = new[] { 20f, 30f } } };
            var open = Buildings.OpenAtRoads(wall, new double2(1000, 1000), _ => 20f, roads);
            Assert.AreEqual(2, open.Length, "one gate");
            Assert.AreEqual(20f, open[0].Crown[0], 0.01f); Assert.AreEqual(30f, open[1].Crown[1], 0.01f);
            foreach (var w in open) for (int i = 0; i < 2; i++) { Assert.AreEqual(10 + w.Line[i].x / 10, w.Foot[i], 0.02f); Assert.AreEqual(20 + w.Line[i].x / 10, w.Crown[i], 0.02f); }
        }

        /// <summary>Akershus castle, Munks tårn and Det dobbelte batteri: measured tops, every standing part reaches the ground however low it is drawn, windows on their walls, and the cost.</summary>
        [Test]
        public void TheCastleIsMeasuredStandsOnTheGroundAndStaysSmall()
        {
            long bytes = 0;
            foreach (var (slug, top) in new[] { ("akershus", 60.5f), ("munks-tarn", 26.4f), ("det-dobbelte-batteri", 35.2f), ("akershus-festning", 31f) })
            {
                var s = Get(slug); Assert.IsTrue(s.Asl, slug);
                var p = Buildings.LandmarkMeshes(s, 0, _ => 2f, s.Footprint);
                try
                {
                    Assert.AreEqual(top, p.Top, slug == "akershus-festning" ? 1.5f : 0.05f, slug);
                    foreach (var m in p.Lods) bytes += m.vertexCount * 48L + m.GetIndexCount(0) * 4L;
                    if (s.Parts.Length > 0) Assert.LessOrEqual(p.Lods[0].bounds.min.y, 1.6f, slug + ": down to the ground");
                }
                finally { Free(p); }
                // Openings lie on a wall of a part, inside its height.
                foreach (var o in s.Openings)
                {
                    var c = (o.A + o.B) * 0.5f; bool on = false;
                    foreach (var part in s.Parts)
                        for (int i = 0; i < part.Ring.Length && !on; i++)
                        {
                            float2 a = part.Ring[i], b = part.Ring[(i + 1) % part.Ring.Length], q = b - a; float t = math.dot(c - a, q) / math.lengthsq(q);
                            on = t > 0 && t < 1 && math.distance(a + q * t, c) < 0.35f && o.Y > part.MinH && o.Y + o.H < part.H;
                        }
                    Assert.IsTrue(on, $"{slug}: an opening at {c.x:0.0},{c.y:0.0} is on no wall");
                }
            }
            Assert.Less(bytes, 440_000, "the fortress, all levels of detail");
            Debug.Log($"Akershus: {bytes} bytes");
        }

        /// <summary>Slottet (2026-12-27): measured heights, windows on its walls, the palace and its square inside their budget; the monument stands clear of the front, the stairs on its middle line.</summary>
        [Test]
        public void ThePalaceIsMeasuredAndStaysSmall()
        {
            var s = Get("slottet"); var sq = Get("slottsplassen"); long bytes = 0;
            foreach (var x in new[] { s, sq })
            {
                Assert.IsTrue(x.Asl);
                var p = Buildings.LandmarkMeshes(x, 0, _ => 30f, x.Footprint);
                try { foreach (var m in p.Lods) bytes += m.vertexCount * 48L + m.GetIndexCount(0) * 4L; Assert.LessOrEqual(p.Lods[0].bounds.min.y, 33.1f, "down to the ground"); }
                finally { Free(p); }
            }
            Assert.Less(bytes, 180_000, "the palace and its square, all levels of detail");
            Debug.Log($"Slottet: {bytes} bytes");
            float wall = 0; int windows = 0;
            foreach (var p in s.Parts) if (p.Ring.Length == 4 && p.MinH == 44.3f) wall = math.max(wall, p.H);
            Assert.AreEqual(59.5f, wall, "the main wing's parapet (DOM), 25 m over the ground in front");
            foreach (var o in s.Openings) windows += o.N;
            Assert.Greater(windows, 200);
        }

        /// <summary>The service roads in and through the fortress (OSM, 0.3 m; metres from E 261000, N 6648000), the bridge and the short passages under the gatehouses as plain roads. All of them, to tell a gate from a dead end: the graph leaves out the last
        /// metres of a road that ends, so a way cut off in a test at a gate would prove nothing.</summary>
        static readonly string[] FortressRoads =
        {
            "24876016: 697.0 961.8 694.5 957.5 692.6 955.8 683.3 954.6 672.2 956.7 665.3 960.3 658.4 965.2 645.3 977.6 606.6 1018.1 603.6 1020.5 599.0 1021.3 597.3 1020.0 596.0 1017.4 595.3 1013.5 593.9 995.2 592.5 982.8 592.9 972.5 595.4 955.0 594.9 946.9 590.9 917.3 588.3 912.1 574.9 901.3 574.3 899.6 574.4 897.8",
            "24883681: 656.4 989.4 658.6 992.9 658.5 994.7 657.7 996.5 648.4 1007.8 636.4 1021.1 634.1 1022.6 629.0 1023.4 626.2 1022.6 612.5 1015.0",
            "24883687: 640.3 904.3 636.8 908.1 634.5 911.3 632.7 915.0 631.9 922.2 632.6 931.1 632.4 934.7 631.5 938.3 629.3 942.5 626.8 944.9 624.4 946.4 619.8 947.1",
            "24883769: 710.6 689.3 748.8 673.5",
            "24883770: 748.8 673.5 829.7 639.7",
            "68425248: 797.1 906.2 775.4 869.2",
            "131444630: 699.7 693.6 680.8 738.6 679.7 742.2 679.7 745.8 681.1 752.9 686.1 765.5 694.3 780.6 696.2 786.3 697.6 793.4 706.1 863.4 705.2 870.1 703.2 877.4 699.3 883.5 693.2 889.7 686.3 893.7 673.5 896.3 656.5 897.0 648.0 894.8 643.6 892.0 635.9 832.2 631.3 788.7",
            "131444632: 705.6 691.4 699.7 693.6 694.9 679.2 683.2 646.9 676.6 632.1 673.2 627.4 667.0 625.1 636.2 621.3",
            "131495512: 613.9 869.8 617.2 924.5 620.7 958.2",
            "396465421: 697.0 961.8 693.7 966.5 673.9 979.4 672.5 981.7 672.2 983.9 673.0 987.0 689.0 1021.7",
            "732262828: 608.3 828.6 621.6 829.5",
            "776370945: 723.1 859.2 741.2 854.4 751.0 850.2 760.2 845.6 766.6 841.2 770.6 836.4 772.4 832.8 773.2 827.8 773.5 822.9 772.0 814.0 769.7 809.3 766.7 804.5 761.6 798.6 742.6 778.8 738.0 772.9 735.0 767.7",
            "776370952: 592.6 700.5 592.9 686.6 594.5 674.0 596.5 663.2 603.3 640.0 604.7 636.7 609.2 630.2 612.8 626.8 623.5 621.7 628.8 620.9 633.1 621.1",
            "783779150: 808.4 451.6 789.4 445.7 777.1 439.8 768.7 437.7 760.4 437.8 754.5 440.8 749.0 446.1 746.0 452.5 740.4 476.6",
            "131444633: 705.6 691.4 710.6 689.3", "906864672: 633.1 621.1 634.6 621.0", "394213406: 605.0 829.7 608.3 828.6",
            "883403746: 1004.7 699.9 981.0 658.5",
            "892799837: 568.5 820.0 566.4 816.1 546.6 815.2",
            "904552997: 591.8 739.0 592.5 701.9",
            "906864671: 634.6 621.0 636.2 621.3 638.7 607.3",
            "913114958: 552.0 929.2 561.4 925.4 575.8 915.1 577.2 912.8",
            "915823101: 735.0 767.7 717.7 725.5 699.7 693.6",
            "921611561: 645.3 977.6 656.4 989.4",
            "921611562: 612.5 1015.0 610.6 1013.8",
            "922060658: 632.6 798.0 630.2 798.6",
            "922066932: 574.4 897.8 585.1 882.4 586.1 880.1 578.9 855.5 581.6 846.4 581.7 843.7 578.5 829.6",
            "922066934: 620.8 823.3 621.6 829.5 621.6 833.1 616.1 858.9 613.6 865.8 613.9 869.8",
            "1263963911: 756.8 654.2 750.3 640.3 748.0 625.7 745.8 597.7 737.4 520.1 738.9 494.1 740.4 476.6",
            "1457452475: 585.9 1037.8 592.2 1009.7 594.6 980.5 595.1 937.1",
            "1457452476: 613.1 961.8 594.5 962.6",
            "1457452477: 608.7 980.4 618.4 936.9 620.1 900.2 618.6 877.1 607.2 801.0 608.2 791.5 609.1 774.0",
            "1457452478: 679.7 968.3 646.7 978.0 638.4 975.4 631.6 970.9 615.5 950.1",
        };
        static readonly (long id, string kind, int[] at)[] FortressStreets =   // 0.4 m
        {
            (4252516, "unclassified", new[] { 550, 1079, 555, 1031, 556, 1010, 549, 872, 550, 853, 547, 815, 553, 762, 562, 720, 583, 627, 586, 619, 593, 600, 604, 582, 618, 565, 635, 550, 652, 538, 676, 517, 698, 492 }),   // Akershusstranda
            (437868327, "unclassified", new[] { 698, 492, 702, 486, 713, 469, 719, 454, 735, 417, 743, 405, 749, 399, 756, 394, 769, 386, 779, 381, 788, 378 }),
            (314295814, "trunk", new[] { 875, 376, 883, 381, 887, 384, 893, 393, 902, 407, 934, 465, 945, 482 }),
            (124903468, "unclassified", new[] { 844, 879, 775, 761, 756, 728, 747, 708, 740, 690, 734, 669, 728, 639, 727, 630, 719, 530, 717, 513, 712, 503, 698, 492 }),   // Kongens gate
        };

        static LandmarkWall[] OpenRamparts(LandmarkSpec spec, out RoadGraph roads)
        {
            var d = new RoadGraphData();
            RoadWay Way(long id, string kind) { var w = new RoadWay { Id = id }; w.Tags["highway"] = kind; d.Ways.Add(w); return w; }
            foreach (var (id, kind, at) in FortressStreets) { var w = Way(id, kind); w.Tags["width"] = "7"; for (int i = 0; i < at.Length; i += 2) w.Nodes.Add(new Utm33(261000 + at[i], 6648000 + at[i + 1])); }
            foreach (var row in FortressRoads)
            {
                int c = row.IndexOf(':'); var at = row.Substring(c + 2).Split(' '); var w = Way(long.Parse(row.Substring(0, c)), "service");
                double N(int i) => double.Parse(at[i], System.Globalization.CultureInfo.InvariantCulture);
                for (int i = 0; i < at.Length; i += 2) w.Nodes.Add(new Utm33(261000 + N(i), 6648000 + N(i + 1)));
            }
            roads = new RoadGraph(); roads.SetTile(TileKey.At(TileKind.Coarse, new Utm33(261700, 6648700)), d, _ => 5f);
            return Buildings.OpenAtRoads(spec.Walls, spec.Anchor, _ => 5f, roads);
        }

        /// <summary>How far a point is outside the nearest carriageway drawn on the ground (m; below 0: on it).</summary>
        static float ClearOfRoads(RoadGraph roads, double2 p) => roads.Nearest(new Utm33(p.x, p.y), 40, RoadLayer.Ground, out var h) && !h.Bridge ? (float)h.Distance - h.Half : 40f;

        /// <summary>
        /// The drawn ramparts and the real roads round and through them: no part of a wall, from the foot that leans out to the back of its crown, stands on a carriageway or hangs over Akershusstranda
        /// or Kongens gate; the gates (the bridge road at 59.90666, 10.73787, and the one by Munks tårn) are open over the wall's whole thickness, and the rampart goes on beside them.
        /// </summary>
        [Test]
        public void TheRampartsStandClearOfAkershusstrandaAndTheGateIsOpen()
        {
            var spec = Get("akershus-festning"); var walls = OpenRamparts(spec, out var roads);
            float street = float.MaxValue, road = float.MaxValue; string where = "", wayside = ""; var gates = new[] { new double2(261706.5, 6648691), new double2(261635.5, 6648621) }; var beside = new int[2]; var inGate = new float[] { 99, 99 };
            foreach (var w in walls)
                for (int i = 0; i + 1 < w.Line.Length; i++)
                {
                    float2 a = w.Line[i], b = w.Line[i + 1], u = math.normalizesafe(b - a), right = new float2(u.y, -u.x);
                    for (float t = 0; t <= 1; t += 0.4f / math.max(math.distance(a, b), 0.4f))
                    {
                        float lean = 0.1f * math.lerp(w.Crown[i] - w.Foot[i], w.Crown[i + 1] - w.Foot[i + 1], t);
                        for (int q = 0; q <= 8; q++)
                        {
                            var p = spec.Anchor + (double2)(math.lerp(a, b, t) + right * math.lerp(lean, -w.Top, q / 8f));
                            foreach (var (id, _, at) in FortressStreets)
                                for (int k = 0; k + 3 < at.Length; k += 2)
                                {
                                    var s0 = new double2(261000 + at[k], 6648000 + at[k + 1]); var s1 = new double2(261000 + at[k + 2], 6648000 + at[k + 3]) - s0;
                                    float d = (float)math.distance(p, s0 + s1 * math.saturate(math.dot(p - s0, s1) / math.lengthsq(s1))) - 3.5f; if (d < street) { street = d; wayside = $"way {id}, E {p.x:0.0} N {p.y:0.0}"; }
                                }
                            float c = ClearOfRoads(roads, p); if (c < road) { road = c; where = $"E {p.x:0.0} N {p.y:0.0}"; }
                            for (int g = 0; g < 2; g++) { float gd = (float)math.distance(p, gates[g]); inGate[g] = math.min(inGate[g], gd); if (gd < 14) beside[g]++; }
                        }
                    }
                }
            float Metres(LandmarkWall[] ws) { float m = 0; foreach (var w in ws) for (int i = 0; i + 1 < w.Line.Length; i++) m += math.distance(w.Line[i], w.Line[i + 1]); return m; }
            Assert.Greater(Metres(walls) / Metres(spec.Walls), 0.93f, "only the gates are open");
            Assert.Greater(street, 2.5f, "Akershusstranda and Kongens gate, with their kerbs: " + wayside);
            Assert.Greater(road, 0.2f, "a wall on a carriageway: " + where);
            for (int g = 0; g < 2; g++) { Assert.Greater(inGate[g], 1.5f, "gate " + g); Assert.Greater(beside[g], 20, "the rampart goes on beside gate " + g); }
        }

        /// <summary>What stops the car is open there too: the solid of the ramparts, every point of its faces.</summary>
        [Test]
        public void TheRampartsColliderIsOpenAtTheGates()
        {
            var spec = Get("akershus-festning"); var walls = OpenRamparts(spec, out var roads); float road = float.MaxValue; string where = "";
            Assert.IsTrue(Buildings.LandmarkWallFaces(spec.With(walls), 0, _ => 0f, out var v, out var t));   // what LandmarkWallCollider makes its mesh of
            for (int k = 0; k < t.Length; k += 3)
                for (int i = 0; i < 3; i++)
                {
                    float3 a = v[t[k + i]], b = v[t[k + (i + 1) % 3]]; int n = math.max(1, (int)math.ceil(math.distance(a, b) / 0.4f));
                    for (int j = 0; j <= n; j++) { var q = math.lerp(a, b, j / (float)n); var p = spec.Anchor + new double2(q.x, q.z); float c = ClearOfRoads(roads, p); if (c < road) { road = c; where = $"E {p.x:0.0} N {p.y:0.0}"; } }
                }
            Assert.Greater(road, 0f, "solid on a carriageway: " + where);
        }

        /// <summary>A long landmark's pad follows its footprint (2026-12-27): it does not level the ground a building's length out beside it.</summary>
        [Test]
        public void ALandmarksPadFollowsItsFootprint()
        {
            FloatingOrigin.Set(new Utm33(0, 0));
            var s = Get("nidarosdomen"); var key = TileKey.At(TileKind.Coarse, new Utm33(s.Anchor.x, s.Anchor.y)); var f = new Features(); f.Buildings.Add(Footprint(s, 0));
            var set = Buildings.Build(f, key, _ => 10f, _ => 0f, null);
            try
            {
                var pad = set.Pads[0]; var box = set.Boxes[0]; float half = pad.HalfWidth + pad.Shoulder;
                Assert.LessOrEqual(half, box.HalfWidth + 8f, "beside the building"); Assert.LessOrEqual(math.distance(pad.A, pad.B) / 2 + half, box.HalfLength + box.HalfWidth + 8f, "past its ends");
                foreach (var q in s.Footprint)
                {
                    var p = q + (float2)(s.Anchor - new double2(key.Origin.E, key.Origin.N)); var ab = pad.B - pad.A; float t = math.saturate(math.dot(p - pad.A, ab) / math.max(math.lengthsq(ab), 1e-6f));
                    Assert.Less(math.distance(p, pad.A + ab * t), pad.HalfWidth + 3f, "under all of it");
                }
            }
            finally { set.DestroyMeshes(); }
        }

        /// <summary>Slottsplassen is gravel, a colour of the ground and nothing on it: the car stands on the terrain there as everywhere, with no step at the edge. The mapped lawn in it stays grass.</summary>
        [Test]
        public void TheSquareIsGravelGroundAndItsLawnsStay()
        {
            var sq = Get("slottsplassen"); const int n = 65, res = 64;
            var origin = new Utm33(sq.Anchor.x - 256, sq.Anchor.y - 256);
            var f = new Features(); var lawn = new Area { Kind = "grass" };   // OSM w24934233, the slope beside the stairs, as a box
            lawn.Rings.Add(new List<Utm33> { origin + new double2(280, 246), origin + new double2(300, 246), origin + new double2(300, 270), origin + new double2(280, 270) }); f.Areas.Add(lawn);
            using var grid = new HeightGrid(n, 8f, origin);
            for (int k = 0; k < n * n; k++) grid.Heights[k] = 30f;
            NativeArray<Color32> C() => new NativeArray<Color32>(res * res, Allocator.Temp);
            NativeArray<Color32> splat = C(), splat2 = C(), cover = C();
            LandcoverSplat.Build(null, f, grid, 59.9, res, splat, splat2, cover);
            Color32 Ground(float x, float y) => splat2[(int)((y + 256) / 8) * res + (int)((x + 256) / 8)];
            foreach (var p in new[] { new float2(4, 4), new float2(-40, 30), new float2(-60, -30) })   // beside the monument, before the front
            {
                Assert.Greater(Ground(p.x, p.y).a, 230, "gravel"); var (_, crown, cls) = LandcoverSplat.Decode(cover[(int)((p.y + 256) / 8) * res + (int)((p.x + 256) / 8)]);
                Assert.AreEqual(0f, crown, "no trees"); Assert.AreEqual(LandcoverSplat.Built, cls);
            }
            Assert.Less(Ground(34, 2).a, 30, "the lawn by the stairs"); Assert.Less(Ground(150, 150).a, 30, "the park");
            Assert.AreEqual(0, sq.Walls.Length); foreach (var part in sq.Parts) foreach (var q in part.Ring) Assert.Less(math.length(q), 45f, "nothing built out on the square but the monument and the terrace's edge");
        }

        /// <summary>The monument, the stairs and the balustrades stand clear of the ways over Slottsplassen (OSM, pedestrian streets drawn 6 m wide).</summary>
        [Test]
        public void NothingOnTheSquareStandsOnItsWays()
        {
            var ways = new[] { new[] { 287, 901, 223, 811 }, new[] { 255, 857, 229, 874 }, new[] { 375, 775, 364, 776, 285, 796, 223, 811 }, new[] { 251, 933, 270, 921, 275, 916, 370, 787, 375, 775, 385, 769 } };   // metres from E 261000, N 6649000
            var sq = Get("slottsplassen"); var off = (float2)(sq.Anchor - new double2(261000, 6649000)); float best = float.MaxValue; string where = "";
            var points = new List<float2>(); foreach (var p in sq.Parts) for (int i = 0; i < p.Ring.Length; i++) for (int j = 0; j < 8; j++) points.Add(math.lerp(p.Ring[i], p.Ring[(i + 1) % p.Ring.Length], j / 8f)); foreach (var t in sq.Turns) points.Add(t.C);
            foreach (var q in points)
                foreach (var w in ways)
                    for (int k = 0; k + 3 < w.Length; k += 2)
                    {
                        float2 a = new float2(w[k], w[k + 1]), d = new float2(w[k + 2], w[k + 3]) - a, p = q + off; float m = math.distance(p, a + d * math.saturate(math.dot(p - a, d) / math.lengthsq(d))) - 3f;
                        if (m < best) { best = m; where = $"E {p.x + 261000:0} N {p.y + 6649000:0}"; }
                    }
            Assert.Greater(best, 2f, "beside the way at " + where);
        }

        /// <summary>The balustrades, the stairs' piers and the monument stop the car and nothing else on the square does; the ways over it are gravel as the square is.</summary>
        [Test]
        public void TheSquaresStoneIsSolidAndItsWaysAreGravel()
        {
            var sq = Get("slottsplassen"); Assert.IsTrue(Buildings.PartsFaces(sq, 0, _ => 30f, out var pos, out var tris)); int solid = 0;
            foreach (var p in sq.Parts) if (p.Solid) { solid++; if (p.H < 35f) Assert.LessOrEqual(p.MinH, 29.4f, "from the ground (the pedestal: from its step)"); if (p.MinH > 26f) Assert.GreaterOrEqual(p.H, 30.9f, "over a bumper"); }
            Assert.AreEqual(9 + 2 + 6 + 2, solid, "nine steps, two piers, six lengths of balustrade, the monument's step and pedestal"); Assert.AreEqual(solid * 24, tris.Count);
            for (int k = 0; k < tris.Count; k += 3)   // every face looks out of its part
            {
                float3 a = pos[tris[k]], b = pos[tris[k + 1]], c = pos[tris[k + 2]]; int part = tris[k] / 16, n = 0; float3 mid = 0;
                for (int i = part * 16; i < part * 16 + 16; i++) { mid += (float3)pos[i]; n++; }
                Assert.Greater(math.dot(math.cross(b - a, c - a), a - mid / n), 0f, "part " + part);
            }
            foreach (var p in pos) if (math.length(new float2(p.x, p.z)) < 25f) Assert.Less(math.length(new float2(p.x, p.z)), 4.2f, "clear between the monument and the balustrades");
            Assert.IsFalse(ProfileGrader.IsPaved(new Dictionary<string, string> { ["highway"] = "pedestrian", ["surface"] = "chipseal" }));
            Assert.IsTrue(ProfileGrader.IsPaved(new Dictionary<string, string> { ["highway"] = "residential", ["surface"] = "chipseal" }));
        }
    }
}
