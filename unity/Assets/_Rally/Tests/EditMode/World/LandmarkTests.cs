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
            Assert.AreEqual(30, LandmarkTable.All.Length, "the shop of Espa Bolleland (2026-12-27); the owner's list of 24 (plan §2) as records; Bergenhus and Fram are two each, Bryggen, "
                + "Stiftsgården, Eidsvoll and Kristiansten are restyled houses; 2026-12-15 Munkholmen (kastell + walls) and the Olav Tryggvason column; "
                + "2026-12-17 Vigelandsparken and Torghatten");
            foreach (var s in LandmarkTable.All)
            {
                Assert.IsTrue(slugs.Add(s.Slug), s.Slug);
                Assert.IsFalse(string.IsNullOrEmpty(s.Src), s.Slug + ": sources");
                if (s.IsPoint) Assert.IsTrue(s.Shape != LandmarkShape.None || s.Walls.Length > 0, s.Slug + ": a point record draws something");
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
                ("slottet", 25f, 0.5f),             // OSM: main wing and portico 25 m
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
            // 2026-12-15 review: Nidaros in grey-green soapstone (not OSM's light grey), Slottet's pediment on six columns and its
            // wings under hipped roofs, the Opera's roof white.
            foreach (var p in Get("nidarosdomen").Parts) Assert.AreNotEqual(0xc3c0b9u, p.Wall, "Nidaros wall colour");
            int cols = 0, flat = 0;
            foreach (var p in Get("slottet").Parts)
            {
                if (p.MinH == 8f && p.H == 19f && p.Ring.Length == 8) cols++;
                else if (p.Roof == LandmarkRoof.Flat && p.MinH > 7) flat++;
            }
            Assert.AreEqual(6, cols, "Slottet columns");
            Assert.AreEqual(0, flat, "Slottet wings hipped");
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
                    int max = s.Slug == "nidarosdomen" ? 5000 : s.Slug == "akershus" ? 4000 : s.Slug == "akershus-festning" ? 2000 : 3000;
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

        [Test]
        public void FortressWallsFollowTheGroundAndAreSolid()
        {
            var walls = Get("akershus-festning");
            var key = TileKey.At(TileKind.Coarse, new Utm33(walls.Anchor.x, walls.Anchor.y));
            var anchor = (float2)(walls.Anchor - new double2(key.Origin.E, key.Origin.N));
            var col = Buildings.LandmarkWallCollider(walls, anchor, p => 5f);
            var p0 = Buildings.LandmarkMeshes(walls, anchor, p => 5f, null);
            try
            {
                Assert.IsNotNull(col);
                Assert.AreEqual(5f + 7f, p0.Top, 0.05f, "7 m over the ground");
                Assert.Greater(col.triangles.Length / 3, 100);
            }
            finally { Free(p0); Object.DestroyImmediate(col); }
        }
    }
}
