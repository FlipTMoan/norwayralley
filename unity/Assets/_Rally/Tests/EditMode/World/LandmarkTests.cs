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
            Assert.AreEqual(32, LandmarkTable.All.Length, "the owner's list of 24 (plan §2) as records; Bergenhus and Fram are two each, Bryggen, "
                + "Stiftsgården, Eidsvoll and Kristiansten are restyled houses; 2026-12-15 Munkholmen (kastell + walls) and the Olav Tryggvason column; "
                + "2026-12-17 Vigelandsparken and Torghatten; 2026-12-27 Munks tårn, Det dobbelte batteri and Slottsplassen");
            foreach (var s in LandmarkTable.All)
            {
                Assert.IsTrue(slugs.Add(s.Slug), s.Slug);
                Assert.IsFalse(string.IsNullOrEmpty(s.Src), s.Slug + ": sources");
                if (s.IsPoint) Assert.IsTrue(s.Shape != LandmarkShape.None || s.Walls.Length > 0 || s.Parts.Length > 0, s.Slug + ": a point record draws something");
                else
                {
                    Assert.IsTrue(keys.Add((s.Type, s.Id)), s.Slug + ": one record per OSM object");
                    StringAssert.Contains("OSM", s.Src, s.Slug + ": the footprint is a source");
                    Assert.IsNotNull(s.Footprint, s.Slug);
                    Assert.IsTrue(s.Parts.Length > 0 || s.Shape != LandmarkShape.None, s.Slug);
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
            Assert.Less(bytes, 500_000, "the fortress, all levels of detail");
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

        /// <summary>
        /// The drawn ramparts and the real streets round them (OSM, 0.4 m): no part of a wall, from the foot that leans out to the back of its crown, stands on or hangs over Akershusstranda or Kongens
        /// gate; the gate road (59.90666, 10.73787) goes through with room on both sides.
        /// </summary>
        [Test]
        public void TheRampartsStandClearOfAkershusstrandaAndTheGateIsOpen()
        {
            var ways = new (long id, string kind, float half, int[] at)[]   // metres from E 261000, N 6648000
            {
                (4252516, "unclassified", 3.5f, new[] { 550, 1079, 555, 1031, 556, 1010, 549, 872, 550, 853, 547, 815, 553, 762, 562, 720, 583, 627, 586, 619, 593, 600, 604, 582, 618, 565, 635, 550, 652, 538, 676, 517, 698, 492 }),
                (437868327, "unclassified", 3.5f, new[] { 698, 492, 702, 486, 713, 469, 719, 454, 735, 417, 743, 405, 749, 399, 756, 394, 769, 386, 779, 381, 788, 378 }),
                (314295814, "trunk", 3.5f, new[] { 875, 376, 883, 381, 887, 384, 893, 393, 902, 407, 934, 465, 945, 482 }),
                (124903468, "unclassified", 3.5f, new[] { 844, 879, 775, 761, 756, 728, 747, 708, 740, 690, 734, 669, 728, 639, 727, 630, 719, 530, 717, 513, 712, 503, 698, 492 }),   // Kongens gate
                (131444632, "service", 2.5f, new[] { 711, 689, 706, 691, 700, 694, 683, 647, 677, 632, 667, 625, 636, 621 }),   // the gate road
            };
            var d = new RoadGraphData();
            foreach (var (id, kind, half, at) in ways)
            {
                var w = new RoadWay { Id = id }; w.Tags["highway"] = kind; w.Tags["width"] = (2 * half).ToString(System.Globalization.CultureInfo.InvariantCulture);
                for (int i = 0; i < at.Length; i += 2) w.Nodes.Add(new Utm33(261000 + at[i], 6648000 + at[i + 1]));
                d.Ways.Add(w);
            }
            var roads = new RoadGraph(); roads.SetTile(TileKey.At(TileKind.Coarse, new Utm33(261700, 6648700)), d, _ => 5f);
            var spec = Get("akershus-festning"); var walls = Buildings.OpenAtRoads(spec.Walls, spec.Anchor, _ => 5f, roads);
            float Clear(float2 q, int way)
            {
                float best = float.MaxValue; var at = ways[way].at; var p = (float2)(spec.Anchor - new double2(261000, 6648000)) + q;
                for (int i = 0; i + 3 < at.Length; i += 2) { float2 a = new float2(at[i], at[i + 1]), b = new float2(at[i + 2], at[i + 3]) - a; best = math.min(best, math.distance(p, a + b * math.saturate(math.dot(p - a, b) / math.lengthsq(b)))); }
                return best - ways[way].half;
            }
            float street = float.MaxValue, gate = float.MaxValue; int near = 0;
            foreach (var w in walls)
                for (int i = 0; i + 1 < w.Line.Length; i++)
                {
                    float2 a = w.Line[i], b = w.Line[i + 1], u = math.normalizesafe(b - a), right = new float2(u.y, -u.x);
                    for (float t = 0; t <= 1; t += 0.5f / math.max(math.distance(a, b), 0.5f))
                    {
                        float lean = 0.1f * math.lerp(w.Crown[i] - w.Foot[i], w.Crown[i + 1] - w.Foot[i + 1], t); var c = math.lerp(a, b, t);
                        foreach (var q in new[] { c + right * lean, c, c - right * w.Top })
                        {
                            for (int k = 0; k < 4; k++) street = math.min(street, Clear(q, k));
                            float g = Clear(q, 4); gate = math.min(gate, g); if (g < 12) near++;
                        }
                    }
                }
            Assert.Greater(street, 2.5f, "Akershusstranda and Kongens gate, with their kerbs");
            Assert.Greater(gate, 0f, "the gate road");
            Assert.Greater(near, 20, "the rampart goes on beside the gate");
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
    }
}
