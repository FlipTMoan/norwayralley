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
        public void KerbIsOneStripASideWithStationsOnlyWhereNeeded()
        {
            // 100 m, 21 samples on a straight, level street: 3 stations (at most 12 samples apart) × 6 vertices × 2 sides (one a sample was 252,
            // the 1 m pieces as separate quads 2 400; 4.7 M vertices on 4 Oslo tiles).
            var mesh = KerbMesh.Build(new List<RoadPolyline> { Street() }, new Utm33(1000, 2000), All, null, out float m);
            Assert.AreEqual(100, m, 0.01);
            Assert.AreEqual(3 * 6 * 2 + 2 * 2 * 4, mesh.vertexCount, "and a face at each end of each side");
            Assert.AreEqual(2 * 3 * 2 * 6 + 2 * 2 * 6, mesh.triangles.Length, "two triangles a face a stretch");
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
        public void ThinnedKerbFollowsBendsAndHumps()
        {
            // A street that bends (radius 60 m) after 50 m and goes over a hump: every sample's kerb top still lies within 1.5 cm of the drawn strip.
            var st = Street(n: 31); double2 at = new double2(1000, 2000); double head = 0;
            for (int i = 0; i < 31; i++)
            {
                var q = st.Samples[i]; q.P = at; q.RoadY = 10 + 0.5f * math.exp(-math.square((i - 20) / 3f)); st.Samples[i] = q;
                if (i >= 10) head += 5.0 / 60; at += 5 * new double2(math.cos(head), math.sin(head));
            }
            var mesh = KerbMesh.Build(new List<RoadPolyline> { st }, new Utm33(1000, 2000), All, null, out _);
            Assert.Less(mesh.vertexCount, 31 * 6 * 2, "the straight start has fewer stations");
            var v = mesh.vertices; var t = mesh.triangles;
            for (int i = 1; i < 30; i++)
            {
                var c = st.Samples[i]; double2 dir = math.normalize(st.Samples[i + 1].P - st.Samples[i - 1].P);
                var e = c.P - new double2(1000, 2000) + new double2(-dir.y, dir.x) * (3 + RoadConstants.KerbWidth * 0.5);
                float want = c.RoadY + RoadConstants.RoadLift + RoadConstants.SurfaceLift(3, 3) + RoadConstants.KerbRise, best = 1e9f;
                for (int k = 0; k < t.Length; k += 3)
                {
                    float2 a2 = new float2(v[t[k]].x, v[t[k]].z), b2 = new float2(v[t[k + 1]].x, v[t[k + 1]].z), c2 = new float2(v[t[k + 2]].x, v[t[k + 2]].z), p = (float2)e;
                    float den = (b2.y - c2.y) * (a2.x - c2.x) + (c2.x - b2.x) * (a2.y - c2.y);
                    if (math.abs(den) < 1e-9f) continue;
                    float u = ((b2.y - c2.y) * (p.x - c2.x) + (c2.x - b2.x) * (p.y - c2.y)) / den, w = ((c2.y - a2.y) * (p.x - c2.x) + (a2.x - c2.x) * (p.y - c2.y)) / den;
                    if (u < -1e-3f || w < -1e-3f || u + w > 1.001f) continue;
                    best = math.min(best, math.abs(u * v[t[k]].y + w * v[t[k + 1]].y + (1 - u - w) * v[t[k + 2]].y - want));
                }
                Assert.Less(best, 0.015f, $"sample {i}: the kerb is where it was");
            }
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
