using System.Collections.Generic;
using NUnit.Framework;
using Rally.Core;
using Rally.Geo;
using Rally.World;
using Unity.Mathematics;
using UnityEngine;

namespace Rally.Tests.World
{
    /// <summary>
    /// Norway's stave churches (plan_20261214_stave_churches): which OSM buildings are one, the records (one per way id, inside their
    /// footprint, sourced), the church frame (nave axis, east), the meshes' LOD budgets and shape, and the church on a tile.
    /// </summary>
    public class StaveChurchTests
    {
        static Dictionary<string, string> Tags(string building, string name)
        {
            var t = new Dictionary<string, string>();
            if (building != null) t["building"] = building;
            if (name != null) t["name"] = name;
            return t;
        }

        [Test]
        public void TheTriggerRuleTakesChurchBuildingsOnly()
        {
            // The 33 OSM buildings use both spellings; the same names also sit on churchyards, sites, a car park, a ruin and museums.
            Assert.IsTrue(StaveChurches.Matches(Tags("church", "Borgund stavkyrkje")));
            Assert.IsTrue(StaveChurches.Matches(Tags("church", "Heddal stavkyrkje")));
            Assert.IsTrue(StaveChurches.Matches(Tags("church", "Gol nye stavkirke")));
            Assert.IsTrue(StaveChurches.Matches(Tags("church", "Hopperstad Stavkyrkje")));
            Assert.IsFalse(StaveChurches.Matches(Tags(null, "Røldal stavkirke")), "the churchyard wall area");
            Assert.IsFalse(StaveChurches.Matches(Tags(null, "Heddal stavkirke")), "the car park");
            Assert.IsFalse(StaveChurches.Matches(Tags(null, "Grinaker stavkirketuft")), "a ruin site");
            Assert.IsFalse(StaveChurches.Matches(Tags("commercial", "Borgund stavkyrkje museum")), "the visitor centre");
            Assert.IsFalse(StaveChurches.Matches(Tags("church", "Borgund stavkyrkje museum")), "a museum, even if tagged church");
            Assert.IsFalse(StaveChurches.Matches(Tags("civic", "Stavkirkemuseum")));
            Assert.IsFalse(StaveChurches.Matches(Tags("yes", "Lothepus \"stavkirke\"")));
            Assert.IsFalse(StaveChurches.Matches(Tags("church", "Borgund kyrkje")), "the new church next door");
            Assert.IsFalse(StaveChurches.Matches(null));
        }

        [Test]
        public void EveryRecordIsSourcedAndFitsItsFootprint()
        {
            var ways = new HashSet<long>();
            foreach (var s in StaveChurchTable.All)
            {
                Assert.IsTrue(ways.Add(s.Way), $"{s.Name}: one record per way");
                Assert.IsFalse(string.IsNullOrEmpty(s.Src), $"{s.Name}: sources");
                StringAssert.Contains("OSM", s.Src, $"{s.Name}: the footprint is a source");
                Assert.IsTrue(s.Nave.Valid || s.Choir.Valid, s.Name);
                foreach (var b in new[] { s.Nave, s.Choir, s.Transept })
                {
                    if (!b.Valid) continue;
                    Assert.That(b.X0, Is.GreaterThanOrEqualTo(-0.5f), s.Name);
                    Assert.That(b.X1, Is.LessThanOrEqualTo(s.Length + 0.01f), s.Name);
                    Assert.That(b.Width, Is.LessThanOrEqualTo((b.AcrossAxis ? s.Width : s.Width) + 0.01f), s.Name);
                    Assert.That(b.Eave, Is.InRange(2f, 12f), s.Name);
                    Assert.That(b.Pitch, Is.InRange(30f, 70f), s.Name);
                }
                foreach (var t in s.Turrets) Assert.That(t.X, Is.InRange(0f, s.Length), s.Name);
                if (s.Choir.Valid && s.Nave.Valid) Assert.LessOrEqual(s.Choir.Eave, s.Nave.Eave + 0.7f, $"{s.Name}: the choir is not the taller body");
            }
            Assert.AreEqual(30, ways.Count, "28 medieval churches (Gol at Bygdøy, Garmo at Maihaugen, Haltdalen at Sverresborg), Fantoft, Gol nye");
            Assert.IsNotNull(StaveChurches.For(557505485), "Borgund");
            Assert.IsNull(StaveChurches.For(400146512), "Beiarn (modern): the template");
        }

        static List<float2> Rect(float az, float length, float width)
        {
            float a = math.radians(az);
            var u = new float2(math.sin(a), math.cos(a)); var v = new float2(-u.y, u.x);
            return new List<float2> { -u * length / 2 - v * width / 2, u * length / 2 - v * width / 2, u * length / 2 + v * width / 2, -u * length / 2 + v * width / 2 };
        }

        [Test]
        public void TheFrameRunsAlongTheNaveWithTheChoirEast()
        {
            foreach (var az in new[] { 60f, 81f, 98f, 124f, 140f })
            {
                StaveChurches.Frame(Rect(az, 16, 10), out var c, out var axis, out var l, out var w);
                Assert.Greater(axis.x, 0, $"{az}: east is the end with the larger easting");
                Assert.AreEqual(16, l, 0.05f, $"{az}"); Assert.AreEqual(10, w, 0.05f, $"{az}");
                float got = math.degrees(math.atan2(axis.x, axis.y));
                Assert.AreEqual(az, got, 0.5f, "azimuth of the axis");
            }
            // Hindrem (42°): the east–west candidate is the short side, so the nave runs the other way.
            StaveChurches.Frame(Rect(42, 10.6f, 6f), out _, out var ax2, out var l2, out var w2);
            Assert.AreEqual(10.6f, l2, 0.05f); Assert.AreEqual(6f, w2, 0.05f);
            Assert.AreEqual(42, math.degrees(math.atan2(ax2.x, ax2.y)), 0.5f);
            // A cross plan (Lom-like): the nave, not the diagonal of its bounding box.
            var cross = new List<float2> { new float2(0, -4), new float2(10, -4), new float2(10, -10), new float2(16, -10), new float2(16, -4), new float2(27, -4),
                                           new float2(27, 4), new float2(16, 4), new float2(16, 10), new float2(10, 10), new float2(10, 4), new float2(0, 4) };
            StaveChurches.Frame(cross, out _, out var ax3, out var l3, out var w3);
            Assert.AreEqual(1, ax3.x, 1e-3f); Assert.AreEqual(27, l3, 0.05f); Assert.AreEqual(20, w3, 0.05f);
        }

        static float MaxY(Mesh m) { float y = float.MinValue; foreach (var v in m.vertices) y = math.max(y, v.y); return y; }

        [Test]
        public void EveryChurchMeetsItsLodBudgets()
        {
            foreach (var s in StaveChurchTable.All)
            {
                var p = Buildings.StaveChurchMeshes(s, float2.zero, new float2(1, 0), new float2(1, 1), 100f, 0.5f);
                try
                {
                    Assert.That(p.Triangles[0], Is.InRange(30, 8000), $"{s.Name} LOD0");
                    Assert.Less(p.Triangles[1], p.Triangles[0] + 1, $"{s.Name} LOD1 ≤ LOD0");
                    Assert.That(p.Triangles[2], Is.InRange(20, 1200), $"{s.Name} LOD2");
                    Assert.LessOrEqual(p.Triangles[2], p.Triangles[1], $"{s.Name} LOD2 ≤ LOD1 (a plain church has nothing more to drop)");
                    if (s.Dragons > 0 || s.ApseR > 0 || s.Crests || s.Crosses) Assert.Less(p.Triangles[2], p.Triangles[0], $"{s.Name}: LOD2 drops the carvings, crosses or apse tower");
                    foreach (var m in p.Lods) Assert.AreEqual(m.vertexCount, m.vertices.Length);
                    Assert.Greater(p.Top, 4f, s.Name);
                }
                finally { foreach (var m in p.Lods) Object.DestroyImmediate(m); }
            }
        }

        [Test]
        public void BorgundAndHeddalStandAsTallAsMeasured()
        {
            // Borgund: spire top ~21 m (Schirmer 1861 drawing scaled by the footprint); Heddal: 26 m (WP no), spire ~25 m over the ground (SNL).
            var b = Buildings.StaveChurchMeshes(StaveChurches.For(557505485), float2.zero, new float2(1, 0), new float2(1, 1), 0f, 0.5f);
            var h = Buildings.StaveChurchMeshes(StaveChurches.For(436431376), float2.zero, new float2(1, 0), new float2(1, 1), 0f, 0.5f);
            try
            {
                Assert.AreEqual(21f, MaxY(b.Lods[0]), 2.0f, "Borgund");
                Assert.AreEqual(26f, MaxY(h.Lods[0]), 2.5f, "Heddal");
                // The spire stands west of the middle (turret mid-nave), the apse at the east end is low.
                Vector3 top = Vector3.zero; float east = float.MinValue, eastY = 0;
                foreach (var v in b.Lods[0].vertices) { if (v.y > top.y) top = v; if (v.x > east) { east = v.x; eastY = v.y; } }
                Assert.Less(top.x, 0, "Borgund's spire is west of the footprint's middle");
                Assert.Greater(east, 7.0f, "the apse reaches the east end");
                Assert.Less(eastY, 7f, "and is low there");
            }
            finally { foreach (var m in b.Lods) Object.DestroyImmediate(m); foreach (var m in h.Lods) Object.DestroyImmediate(m); }
        }

        // Borgund's OSM outline (way 557505485) in its church frame, metres: west porch, gallery, side porches, choir, round apse end.
        static readonly double2[] BorgundOutline =
        {
            new double2(5.55, 5.53), new double2(4.57, 5.46), new double2(4.59, 4.52), new double2(1.28, 4.52), new double2(1.26, 1.63), new double2(0.03, 1.62),
            new double2(0.0, 0.93), new double2(0.0, -1.5), new double2(1.08, -1.45), new double2(1.08, -4.46), new double2(4.71, -4.54), new double2(4.73, -5.48),
            new double2(5.47, -5.45), new double2(6.18, -5.53), new double2(7.65, -5.48), new double2(7.63, -4.55), new double2(11.21, -4.61), new double2(11.18, -3.1),
            new double2(14.73, -3.05), new double2(14.75, -2.59), new double2(15.82, -1.96), new double2(16.29, -1.28), new double2(16.5, -0.53), new double2(16.5, 0.29),
            new double2(16.41, 0.77), new double2(15.76, 1.88), new double2(15.25, 2.25), new double2(14.68, 2.41), new double2(14.72, 2.98), new double2(11.3, 3.0),
            new double2(11.32, 4.27), new double2(7.74, 4.34), new double2(7.73, 5.5), new double2(6.36, 5.42),
        };

        static BuildingSet BuildOne(long id, string building, string name, float az = 81)
        {
            FloatingOrigin.Set(new Utm33(0, 0));
            var f = new Features();
            var b = new Building { Id = id };
            b.Tags["building"] = building; b.Tags["name"] = name;
            float a = math.radians(az);
            var u = new double2(math.sin(a), math.cos(a)); var v = new double2(-u.y, u.x);
            foreach (var p in BorgundOutline) { var q = new double2(500, 500) + u * (p.x - 8.25) + v * p.y; b.Polygon.Add(new Utm33(q.x, q.y)); }
            f.Buildings.Add(b);
            return Buildings.Build(f, new TileKey(TileKind.Coarse, 0, 0), _ => 10f, _ => 0f, null);
        }

        [Test]
        public void BorgundOnATileIsAStaveChurchWithBoxPadAndCollider()
        {
            var set = BuildOne(557505485, "church", "Borgund stavkyrkje");
            try
            {
                Assert.AreEqual(1, set.Count);
                Assert.AreEqual(1, set.StaveChurches.Count, "drawn as a stave church");
                Assert.IsTrue(set.StaveChurches[0].FromTable);
                Assert.IsNull(set.Mesh, "not also as a generic church box");
                Assert.AreEqual(1, set.Boxes.Count); Assert.AreEqual(1, set.Pads.Count); Assert.AreEqual(1, set.Rings.Count);
                Assert.AreEqual(16.5f, set.Boxes[0].HalfLength * 2, 0.2f);
                Assert.Greater(set.Boxes[0].Height, 18f, "the box reaches the spire");
                Assert.GreaterOrEqual(set.ColliderMeshes.Count, 1, "a wall collider round the footprint");
                // The spire stands within the footprint (the record is fitted, not offset).
                Vector3 top = Vector3.zero;
                foreach (var v in set.StaveChurches[0].Lods[0].vertices) if (v.y > top.y) top = v;
                Assert.Less(math.distance(new float2(top.x, top.z), new float2(500, 500)), 8.3f);
            }
            finally { set.DestroyMeshes(); }
        }

        [Test]
        public void AnUnknownStaveChurchGetsTheTemplateAndOtherNamesStayHouses()
        {
            var t = BuildOne(400146512, "church", "Beiarn stavkirke");
            var h = BuildOne(1418004896, "yes", "Lothepus \"stavkirke\"");
            try
            {
                Assert.AreEqual(1, t.StaveChurches.Count);
                Assert.IsFalse(t.StaveChurches[0].FromTable, "template");
                Assert.Greater(t.StaveChurches[0].Triangles[0], 100);
                Assert.AreEqual(0, h.StaveChurches.Count, "building=yes is no church");
                Assert.IsNotNull(h.Mesh, "an ordinary house");
            }
            finally { t.DestroyMeshes(); h.DestroyMeshes(); }
        }
    }
}
