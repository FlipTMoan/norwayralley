using System.Collections.Generic;
using NUnit.Framework;
using Rally.Core;
using Rally.Geo;
using Rally.Roads;
using Rally.World;
using Unity.Mathematics;

namespace Rally.Tests.World
{
    /// <summary>Town streets get kerbs, not a gravel shoulder (owner 2026-12-17): which streets, the style bit, and the drawn kerb (KerbMesh).</summary>
    public class KerbTests
    {
        static Dictionary<string, string> T(params string[] kv) { var d = new Dictionary<string, string>(); for (int i = 0; i + 1 < kv.Length; i += 2) d[kv[i]] = kv[i + 1]; return d; }

        [Test]
        public void TownStreetsByClassLimitOrSidewalk()
        {
            Assert.IsTrue(RoadMarkings.IsTownStreet(T("highway", "residential")));
            Assert.IsTrue(RoadMarkings.IsTownStreet(T("highway", "service")));
            Assert.IsTrue(RoadMarkings.IsTownStreet(T("highway", "living_street")));
            Assert.IsTrue(RoadMarkings.IsTownStreet(T("highway", "unclassified")));
            Assert.IsTrue(RoadMarkings.IsTownStreet(T("highway", "tertiary", "maxspeed", "50")), "a 50 zone");
            Assert.IsFalse(RoadMarkings.IsTownStreet(T("highway", "tertiary", "maxspeed", "80")), "a rural road");
            Assert.IsFalse(RoadMarkings.IsTownStreet(T("highway", "primary")), "no limit, no sidewalk: rural");
            Assert.IsTrue(RoadMarkings.IsTownStreet(T("highway", "secondary", "sidewalk", "both")));
            Assert.IsFalse(RoadMarkings.IsTownStreet(T("highway", "secondary", "sidewalk", "no")));
            Assert.IsFalse(RoadMarkings.IsTownStreet(T("highway", "track", "maxspeed", "30")), "a track has no kerb");
            Assert.IsFalse(RoadMarkings.IsTownStreet(T("highway", "pedestrian")), "a pedestrian street is paved wall to wall");
        }

        [Test]
        public void KerbBitOnPavedTownStreetsOnly()
        {
            Assert.AreNotEqual(0, RoadMarkings.StyleOf(T("highway", "residential"), true) & RoadMarkings.KerbBit);
            Assert.AreEqual(0, RoadMarkings.StyleOf(T("highway", "residential"), false) & RoadMarkings.KerbBit, "a gravel street: no kerb");
            Assert.AreEqual(0, RoadMarkings.StyleOf(T("highway", "tertiary", "maxspeed", "80"), true) & RoadMarkings.KerbBit);
            Assert.Greater(RoadMarkings.KerbBit, RoadMarkings.WinterBitB, "above the winter bits Rally/Road reads modulo 512");
        }

        static RoadPolyline Street(bool paved = true, string kind = "residential", int n = 21)
        {
            var sm = new List<RoadSample>();
            for (int i = 0; i < n; i++) sm.Add(new RoadSample { P = new double2(1000 + i * 5, 2000), RoadY = 10, S = i * 5 });
            var tags = T("highway", kind);
            return new RoadPolyline { Id = 1, Kind = kind, Lanes = LaneSpec.OfWidth(6), Paved = paved, Samples = sm, Length = (n - 1) * 5, Tags = tags, Style = RoadMarkings.StyleOf(tags, paved) };
        }

        static readonly Bounds25833 All = new Bounds25833(0, 0, 4000, 4000);

        [Test]
        public void KerbIsOneStripASideWithAStationPerSample()
        {
            // 100 m, 21 samples: 21 stations × 6 vertices × 2 sides (the 1 m pieces as separate quads were 2 400; 4.7 M vertices on 4 Oslo tiles).
            var mesh = KerbMesh.Build(new List<RoadPolyline> { Street() }, new Utm33(1000, 2000), All, null, out float m);
            Assert.AreEqual(100, m, 0.01);
            Assert.AreEqual(21 * 6 * 2 + 2 * 2 * 4, mesh.vertexCount, "and a face at each end of each side");
            Assert.AreEqual(20 * 3 * 2 * 6 + 2 * 2 * 6, mesh.triangles.Length, "two triangles a face a 5 m stretch");
            // A mouth splits the strip: its stations are its ends, the open metres are not drawn.
            KerbMesh.OpenFn mouth = (p, way) => p.y > 2000 && p.x > 1040 && p.x < 1050;
            var opened = KerbMesh.Build(new List<RoadPolyline> { Street() }, new Utm33(1000, 2000), All, mouth, out float om);
            Assert.AreEqual(95, om, 0.01);
            foreach (var v in opened.vertices)
                if (v.z > 0) Assert.IsFalse(v.x > 40.001f && v.x < 49.999f, "nothing drawn in the mouth");
            KerbMesh.Legacy = true;
            try { Assert.AreEqual(100 * 12 * 2, KerbMesh.Build(new List<RoadPolyline> { Street() }, new Utm33(1000, 2000), All, null, out _).vertexCount, "the old build, for before/after"); }
            finally { KerbMesh.Legacy = false; }
        }

        [Test]
        public void KerbStandsAtTheCarriagewayEdgeOnBothSides()
        {
            var mesh = KerbMesh.Build(new List<RoadPolyline> { Street() }, new Utm33(1000, 2000), All, null, out float m);
            Assert.IsNotNull(mesh);
            Assert.AreEqual(100, m, 0.01, "100 m of street kerbed");
            var b = mesh.bounds;
            float top = 10 + RoadConstants.RoadLift + RoadConstants.SurfaceLift(3, 3) + RoadConstants.KerbRise;
            Assert.AreEqual(top, b.max.y, 0.02, "the kerb's top is KerbRise over the road");
            Assert.AreEqual(3 + RoadConstants.KerbWidth, b.max.z, 1e-3, "out to the carriageway + kerb");
            Assert.AreEqual(-(3 + RoadConstants.KerbWidth), b.min.z, 1e-3);
            foreach (var v in mesh.vertices) Assert.GreaterOrEqual(math.abs(v.z), 3 - 1e-3, "never on the carriageway");
        }

        [Test]
        public void KerbOpensAtMouthsAndIsLeftOutOnBridgesAndCoveredSamples()
        {
            // A side road / driveway at 40–50 m on the left: the opener says another surface is there.
            KerbMesh.OpenFn mouth = (p, way) => p.y > 2000 && p.x >= 1040 && p.x <= 1050;
            KerbMesh.Build(new List<RoadPolyline> { Street() }, new Utm33(1000, 2000), All, mouth, out float open);
            Assert.AreEqual(95, open, 0.01, "10 m open on one side: (100 + 90) / 2");
            var st = Street();
            for (int i = 10; i <= 12; i++) { var s = st.Samples[i]; s.Covered = true; st.Samples[i] = s; }
            KerbMesh.Build(new List<RoadPolyline> { st }, new Utm33(1000, 2000), All, null, out float covered);
            Assert.AreEqual(80, covered, 0.01, "no kerb on the 4 segments touching a junction's covered samples");
            Assert.IsNull(KerbMesh.Build(new List<RoadPolyline> { Street(paved: false) }, new Utm33(1000, 2000), All, null, out _), "a gravel street has no kerb");
            Assert.IsNull(KerbMesh.Build(new List<RoadPolyline> { Street(kind: "primary") }, new Utm33(1000, 2000), All, null, out _), "a rural road keeps its shoulder");
        }

        [Test]
        public void EachKerbPieceIsDrawnByOneTile()
        {
            var line = new List<RoadPolyline> { Street() };
            KerbMesh.Build(line, new Utm33(1000, 2000), new Bounds25833(0, 0, 1050, 4000), null, out float a);
            KerbMesh.Build(line, new Utm33(1000, 2000), new Bounds25833(1050, 0, 4000, 4000), null, out float b);
            Assert.AreEqual(100, a + b, 0.01, "no kerb twice at a tile seam");
        }
    }
}
