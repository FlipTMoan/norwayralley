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
    /// Building heights and roofs from Kartverket's surface model (tasks/plan_20261217_building_heights.md, 2026-12-17): the bundle's
    /// measurement (tag rally:dom) beats OSM height, levels and the guess when trusted; a trusted roof sets the shape, the pitch and
    /// the ridge's direction; and every house keeps to the owner's window rule (at most one row per 3 m of wall height).
    /// </summary>
    public class MeasuredRoofTests
    {
        // 12 × 8 m, the long axis along east.
        static readonly double2[] Box = { new double2(100, 100), new double2(112, 100), new double2(112, 108), new double2(100, 108) };

        static BuildingSet Build(Dictionary<string, string> tags, long id = 7, double2[] ring = null)
        {
            FloatingOrigin.Set(new Utm33(0, 0));
            var f = new Features();
            var b = new Building { Id = id, Tags = tags };
            foreach (var p in ring ?? Box) b.Polygon.Add(new Utm33(p.x, p.y));
            f.Buildings.Add(b);
            return Buildings.Build(f, new TileKey(TileKind.Coarse, 0, 0), _ => 10f, _ => 0f, null);
        }

        static Dictionary<string, string> Tags(string dom = null, string height = null, string levels = null)
        {
            var t = new Dictionary<string, string> { { "building", "house" } };
            if (dom != null) t[MeasuredRoof.Tag] = dom;
            if (height != null) t["height"] = height;
            if (levels != null) t["building:levels"] = levels;
            return t;
        }

        /// <summary>The roof's highest vertices (within 2 cm of the top), in tile metres (x east, z north).</summary>
        static List<Vector3> Ridge(BuildingSet set)
        {
            var v = set.Mesh.vertices; float top = float.MinValue;
            foreach (var p in v) top = math.max(top, p.y);
            var r = new List<Vector3>();
            foreach (var p in v) if (p.y > top - 0.02f) r.Add(p);
            return r;
        }

        static float Spread(List<Vector3> pts, int axis)
        {
            float lo = float.MaxValue, hi = float.MinValue;
            foreach (var p in pts) { lo = math.min(lo, p[axis]); hi = math.max(hi, p[axis]); }
            return hi - lo;
        }

        [Test]
        public void TheTagParsesAndAnythingElseIsUntrusted()
        {
            var m = MeasuredRoof.Of(Tags("24 36 1 45 34 2"));
            Assert.AreEqual(6f, m.Eaves); Assert.AreEqual(9f, m.Ridge); Assert.AreEqual(MeasuredRoof.Gable, m.Shape);
            Assert.AreEqual(90f, m.AngleDeg); Assert.AreEqual(34f, m.Pitch); Assert.IsTrue(m.Roof); Assert.IsTrue(m.Across);
            Assert.IsFalse(MeasuredRoof.Of(Tags()).Heights, "no tag");
            Assert.IsFalse(MeasuredRoof.Of(Tags("24 36 1 45 34")).Heights, "five fields");
            Assert.IsFalse(MeasuredRoof.Of(Tags("24 36 9 45 34 2")).Heights, "unknown shape");
            Assert.IsFalse(MeasuredRoof.Of(Tags("24 36 1 45 34 0")).Heights, "conf 0");
            Assert.IsTrue(MeasuredRoof.Of(Tags("24 36 4 0 0 1")).Heights, "a complex roof: heights only");
            Assert.IsFalse(MeasuredRoof.Of(Tags("24 36 4 0 0 1")).Roof);
            Assert.AreEqual("rally:dom", BundleSource.MeasuredTag);
        }

        [Test]
        public void HeightPriorityIsMeasuredThenOsmHeightThenLevelsThenTheGuess()
        {
            // Flat roofs, so the top is the eaves plus the 0.3 m lip: measured 6 m beats height 20 m (eaves 16) and 4 levels (11.6).
            float Top(BuildingSet s) => Ridge(s)[0].y - 10f;
            Assert.AreEqual(6.3f, Top(Build(Tags("24 24 0 0 1 2", "20", "4"))), 0.01f, "measured");
            Assert.AreEqual(6.3f, Top(Build(Tags("24 24 0 0 1 1", "20", "4"))), 0.01f, "measured, conf 1: heights trusted");
            // An untrusted measurement (conf 0) changes nothing: OSM height × 0.8, then levels × 2.9 m.
            var withBad = Build(Tags("24 24 0 0 1 0", "20", "4")); var without = Build(Tags(null, "20", "4"));
            CollectionAssert.AreEqual(without.Mesh.vertices, withBad.Mesh.vertices, "conf 0 builds the house as without the tag");
            Assert.AreEqual(without.Boxes[0].Height, withBad.Boxes[0].Height);
            Assert.Greater(without.Boxes[0].Height, 15.9f, "OSM height 20 m → eaves 16 m");
            // OSM height (eaves 16 m) beats 4 levels (11.6 m): same style, same roof, 4.4 m taller.
            Assert.AreEqual(16f - 11.6f, without.Boxes[0].Height - Build(Tags(null, null, "4")).Boxes[0].Height, 0.01f);
        }

        [Test]
        public void AMeasuredGableAcrossTheLongAxisTurnsTheRidge()
        {
            // Ridge along the long axis (east): its top vertices spread 12 m east (plus the verge overhang), none north.
            var along = Ridge(Build(Tags("20 31 1 0 35 2")));
            Assert.Greater(Spread(along, 0), 11.9f); Assert.Less(Spread(along, 2), 0.01f);
            // 90° from it: the ridge runs north, 8 m.
            var across = Ridge(Build(Tags("20 31 1 45 35 2")));
            Assert.Less(Spread(across, 0), 0.01f); Assert.Greater(Spread(across, 2), 7.9f);
            // Pitch from the measurement: 35° over a 4 m half span ≈ 2.8 m rise (across: 6 m half span ≈ 4.2 m).
            Assert.AreEqual(10f + 5f + 4f * math.tan(math.radians(35)), along[0].y, 0.05f);
            Assert.AreEqual(10f + 5f + 6f * math.tan(math.radians(35)), across[0].y, 0.05f);
        }

        [Test]
        public void AMeasuredHipShortensTheRidgeAndAShedRisesToItsHighSide()
        {
            var hip = Ridge(Build(Tags("20 28 2 0 30 2")));
            Assert.AreEqual(4f, Spread(hip, 0), 0.05f, "12 m less 4 m at each end (half the 8 m span at the same pitch)");
            Assert.Less(Spread(hip, 2), 0.01f);
            // Shed sloping down to 90° from the long axis (north): the high side is the south wall, z = 100.
            var shed = Ridge(Build(Tags("12 18 3 45 15 2")));
            foreach (var p in shed) Assert.AreEqual(100f, p.z, 0.01f);
            Assert.AreEqual(10f + 3f + 8f * math.tan(math.radians(15)), shed[0].y, 0.05f, "the full 8 m span at 15°");
            var down = Ridge(Build(Tags("12 18 3 135 15 2")));   // down to 270°: south; high side north
            foreach (var p in down) Assert.AreEqual(108f, p.z, 0.01f);
        }

        [Test]
        public void AMeasuredFlatRoofIsFlatAndAComplexOneKeepsTheStylesShape()
        {
            var flat = Build(Tags("20 21 0 0 1 2"));
            Assert.AreEqual(RoofShape.Flat, flat.Styles[0].Shape);
            var guessed = Build(Tags());
            var complex = Build(Tags("20 30 4 0 0 1"));
            Assert.AreEqual(guessed.Styles[0].Shape, complex.Styles[0].Shape, "complex: the current style logic");
            bool eavesAt5 = false;
            foreach (var p in complex.Mesh.vertices) eavesAt5 |= math.abs(p.y - 15f) < 0.01f;
            Assert.IsTrue(eavesAt5, "the walls end at the measured 5 m eaves");
            Assert.AreEqual(32, complex.Styles[0].PitchDeg, 1, "pitch from ridge − eaves (2.5 m) over the 4 m half width");
        }

        [Test]
        public void WindowRowsNeverExceedOnePer3mOfWall()
        {
            for (float e = 1f; e <= 80f; e += 0.05f)
                for (float r = 0f; r <= 8f; r += 0.25f)
                {
                    float s = Facades.StoreyM(e, r);
                    Assert.GreaterOrEqual(s, 3f);
                    for (float t = e; t <= e + r + 1e-3f; t += 0.1f)
                        Assert.LessOrEqual(Facades.Rows(t, s), Facades.MaxRows(t), $"eaves {e} rise {r}: face {t} m, storey {s}");
                }
            Assert.AreEqual(3, Facades.Rows(9f, Facades.StoreyM(9f)), "9 m of wall: 3 rows");
            Assert.AreEqual(1, Facades.Rows(5.8f, Facades.StoreyM(5.8f)), "5.8 m: one row (owner rule)");
            Assert.AreEqual(2, Facades.Rows(6.5f, Facades.StoreyM(6.5f)));
            Assert.AreEqual(1, Facades.MaxRows(2.5f), "at least one");
        }

        [Test]
        public void EveryBuiltFaceKeepsTheWindowRule()
        {
            var faces = new List<(float top, float storey)>();
            Buildings.WindowFaces = faces;
            try
            {
                foreach (var dom in new[] { null, "23 36 1 0 35 2", "40 40 0 0 1 2", "12 18 3 45 15 2", "20 28 2 0 30 2", "70 90 4 0 0 1" })
                    for (long id = 1; id <= 40; id++)
                    {
                        Build(Tags(dom, null, id % 5 == 0 ? (id / 5).ToString() : null), id);
                        Build(Tags(dom), id, new[] { new double2(100, 100), new double2(114, 100), new double2(114, 105), new double2(107, 105), new double2(107, 110), new double2(100, 110) });
                    }
            }
            finally { Buildings.WindowFaces = null; }
            Assert.Greater(faces.Count, 1000);
            int bad = 0;
            foreach (var (top, storey) in faces) if (Facades.Rows(top, storey) > Facades.MaxRows(top)) bad++;
            Assert.AreEqual(0, bad, "faces with more window rows than one per 3 m");
        }
    }
}
