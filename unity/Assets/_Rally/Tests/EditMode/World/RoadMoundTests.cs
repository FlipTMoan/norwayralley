using System;
using System.Collections.Generic;
using NUnit.Framework;
using Rally.Core;
using Rally.Geo;
using Rally.Roads;
using Rally.World;
using Unity.Mathematics;

namespace Rally.Tests.World
{
    /// <summary>
    /// The mound and the body's flags on synthetic road graphs (plan_20261212_embankment Phase 1; owner 2026-12-12: roads stand on a
    /// 0.3–0.5 m mound even on flat land, town streets on none; shallow ditches on rural roads only): the network fit's target is the
    /// ground plus the mound, decks keep their own grading, a mounded road fades into a town street with no kink, and the carve input
    /// carries the ditch bits for rural roads (not on a ring's inside, not by a bridge deck) and the rock bit by a tunnel.
    /// </summary>
    public class RoadMoundTests
    {
        static float Flat(Utm33 p) => 100f;

        static RoadWay Straight(long id, string kind, double e0, double n0, double e1, double n1, double step = 20)
        {
            var w = new RoadWay { Id = id };
            w.Tags["highway"] = kind;
            int k = math.max(1, (int)math.ceil(math.distance(new double2(e0, n0), new double2(e1, n1)) / step));
            for (int i = 0; i <= k; i++) w.Nodes.Add(new Utm33(math.lerp(e0, e1, i / (double)k), math.lerp(n0, n1, i / (double)k)));
            return w;
        }

        static RoadGraphData Data(params RoadWay[] ways) { var d = new RoadGraphData(); d.Ways.AddRange(ways); return d; }
        static readonly TileKey Key = new TileKey(TileKind.Coarse, 0, 0);

        [SetUp] public void NoFrame() => WorkBudget.Reset();

        /// <summary>The fitted height of way <paramref name="id"/> nearest the point.</summary>
        static float RoadYNear(List<RoadPolyline> lines, long id, double2 p)
        {
            float y = float.NaN; double best = double.MaxValue;
            foreach (var l in lines) if (l.Id == id) foreach (var q in l.Samples) { double d = math.distance(q.P, p); if (d < best) { best = d; y = q.RoadY; } }
            return y;
        }

        [Test]
        public void FlatGround_RuralRoadsStandOnTheirMound_TownStreetsOnTheGround()
        {
            var lines = new RoadGraph().SetTile(Key, Data(
                Straight(1, "secondary", 100, 400, 1900, 400), Straight(2, "tertiary", 100, 800, 1900, 800), Straight(3, "track", 100, 1200, 1900, 1200),
                Straight(4, "residential", 100, 1600, 1900, 1600)), Flat);
            Assert.AreEqual(100.5f, RoadYNear(lines, 1, new double2(1000, 400)), 0.02f, "a main road: 0.5 m");
            Assert.AreEqual(100.4f, RoadYNear(lines, 2, new double2(1000, 800)), 0.02f, "a minor road: 0.4 m");
            Assert.AreEqual(100.3f, RoadYNear(lines, 3, new double2(1000, 1200)), 0.02f, "a track: 0.3 m");
            Assert.AreEqual(100.0f, RoadYNear(lines, 4, new double2(1000, 1600)), 0.02f, "a town street: on the ground");
            Assert.AreEqual(100.5f, RoadYNear(lines, 1, new double2(100, 400)), 0.05f, "the mound reaches the way's end too");
        }

        [Test]
        public void MoundedRoadIntoATownStreet_FadesWithNoKink()
        {
            // A secondary road (0.5 m) going on as a residential street (0 m) at a shared node at E 1000, both straight.
            var lines = new RoadGraph().SetTile(Key, Data(Straight(1, "secondary", 100, 1000, 1000, 1000), Straight(2, "residential", 1000, 1000, 1900, 1000)), Flat);
            var st = new List<double>(); var h = new List<double>();
            for (double e = 600; e <= 1400; e += 5)
            {
                float y = e <= 1000 ? RoadYNear(lines, 1, new double2(e, 1000)) : RoadYNear(lines, 2, new double2(e, 1000));
                st.Add(e); h.Add(y);
            }
            Assert.AreEqual(100.5f, (float)h[0], 0.05f, "400 m before the node: on the mound");
            Assert.AreEqual(100.0f, (float)h[h.Count - 1], 0.05f, "400 m after: on the ground");
            ProfileCurvature.N100Floor(50, out double crest, out double sag);
            double worst = double.PositiveInfinity, worstDg = 0;
            for (int i = 1; i + 1 < st.Count; i++)
            {
                double r = math.abs(ProfileCurvature.Radius(st[i - 1], h[i - 1], st[i], h[i], st[i + 1], h[i + 1]));
                worst = math.min(worst, r);
                double dg = ProfileCurvature.GradeChange(st, h, st[i]);
                if (!double.IsNaN(dg)) worstDg = math.max(worstDg, math.abs(dg));
            }
            Assert.Greater(worst, sag, "no curve sharper than N100's floor at 50 km/h");
            Assert.Less(worstDg, 0.01, "under 1 % grade change per 10 m");
        }

        [Test]
        public void BridgeDeck_KeepsItsGrading_TheApproachesRiseToTheirMound()
        {
            // As RoadNetworkTests.BridgeDeck: a tagged bridge between two secondary approaches over a valley. The deck is fixed (its own
            // grading, no mound); the approaches meet its ends and stand 0.5 m over the ground away from it.
            static float Valley(Utm33 p) { double x = (p.E - 1000) / 60; return (float)(200 + 0.02 * p.E - 30 * math.exp(-x * x)); }
            var west = Straight(1, "secondary", 200, 1500, 900, 1500);
            var deck = Straight(2, "secondary", 900, 1500, 1100, 1500, 50); deck.Tags["bridge"] = "yes"; deck.Tags["layer"] = "1";
            var east = Straight(3, "secondary", 1100, 1500, 1800, 1500);
            var lines = new RoadGraph().SetTile(Key, Data(west, deck, east), Valley);
            var withMound = lines.Find(l => l.Id == 2);
            Assert.IsNotNull(withMound);
            Assert.AreEqual(withMound.Samples[0].RoadY, RoadYNear(lines, 1, new double2(900, 1500)), 1e-3f, "the west approach meets the deck");
            float far = RoadYNear(lines, 1, new double2(400, 1500));
            Assert.AreEqual(Valley(new Utm33(400, 1500)) + 0.5f, far, 0.1f, "500 m from the deck: on its mound");
        }

        // ---- the body's flags in the carve input -------------------------------------------------------------------------------------

        static List<CarveSegment> Carve(RoadGraph g)
        {
            var output = new List<CarveSegment>();
            g.CollectCarveSegments(Key.Bounds, Key.Origin, output);
            return output;
        }

        /// <summary>The carve segments whose middle lies within <paramref name="r"/> m of a point (tile-local).</summary>
        static List<CarveSegment> Near(List<CarveSegment> segs, float2 p, float r)
        {
            var l = new List<CarveSegment>();
            foreach (var s in segs) if (math.distance((s.A + s.B) * 0.5f, p) <= r) l.Add(s);
            return l;
        }

        [Test]
        public void RuralRoadsHaveDitches_TownStreetsNone_AndTheSwitch()
        {
            var g = new RoadGraph();
            g.SetTile(Key, Data(Straight(1, "secondary", 100, 400, 1900, 400), Straight(4, "residential", 100, 1600, 1900, 1600)), Flat);
            var old = RoadBody.Ditch;
            try
            {
                RoadBody.Ditch = DitchKind.Shallow;
                var segs = Carve(g);
                foreach (var s in Near(segs, new float2(1000, 400), 30)) Assert.AreEqual(RoadBody.Body | RoadBody.Ditches, s.Flags, "a rural road: both ditches");
                foreach (var s in Near(segs, new float2(1000, 1600), 30)) Assert.AreEqual(RoadBody.Body, s.Flags, "a town street: the body, no ditch");
                Assert.IsTrue(g.Nearest(new Utm33(1000, 403), 10, out var hit) && hit.Body == (RoadBody.Body | RoadBody.Ditches), "the car's ground reads the same flags");
                RoadBody.Ditch = DitchKind.Deep;
                foreach (var s in Near(Carve(g), new float2(1000, 400), 30)) Assert.AreEqual(RoadBody.Body | RoadBody.Ditches | RoadBody.Deep, s.Flags, "deep");
                RoadBody.Ditch = DitchKind.Off;
                foreach (var s in Near(Carve(g), new float2(1000, 400), 30)) Assert.AreEqual(RoadBody.Body, s.Flags, "off");
                Assert.IsTrue(g.Nearest(new Utm33(1000, 403), 10, out hit) && hit.Body == RoadBody.Body, "the car's ground follows the switch");
            }
            finally { RoadBody.Ditch = old; }
        }

        [Test]
        public void Roundabout_NoDitchOnTheInside()
        {
            // A rural roundabout (primary, tagged, counter-clockwise as Norway drives it): the island side (left) has no ditch.
            var ring = new RoadWay { Id = 7 };
            ring.Tags["highway"] = "primary"; ring.Tags["junction"] = "roundabout";
            for (int i = 0; i <= 24; i++) { double a = 2 * math.PI * (i % 24) / 24; ring.Nodes.Add(new Utm33(1000 + 25 * math.cos(a), 1000 + 25 * math.sin(a))); }
            var g = new RoadGraph();
            g.SetTile(Key, Data(ring), Flat);
            var segs = Near(Carve(g), new float2(1000, 1000), 30);
            Assert.Greater(segs.Count, 6, "the ring was carved");
            foreach (var s in segs)
            {
                Assert.AreEqual(0u, s.Flags & RoadBody.DitchLeft, "no ditch on the island side");
                Assert.AreNotEqual(0u, s.Flags & RoadBody.DitchRight, "a ditch outside the ring");
            }
        }

        [Test]
        public void NoDitchByABridgeDeck_RockByATunnel()
        {
            var west = Straight(1, "secondary", 200, 1000, 900, 1000);
            var deck = Straight(2, "secondary", 900, 1000, 1000, 1000, 50); deck.Tags["bridge"] = "yes"; deck.Tags["layer"] = "1";
            var east = Straight(3, "secondary", 1000, 1000, 1700, 1000);
            var g = new RoadGraph();
            g.SetTile(Key, Data(west, deck, east), Flat);
            var segs = Carve(g);
            foreach (var s in Near(segs, new float2(895, 1000), 4)) if ((s.Flags & CarveSegment.Layer) == 0) Assert.AreEqual(0u, s.Flags & RoadBody.Ditches, "the approach's last metres: no ditch");
            foreach (var s in Near(segs, new float2(600, 1000), 10)) Assert.AreEqual(RoadBody.Body | RoadBody.Ditches, s.Flags, "300 m from the deck: the ditch");
            // A road tunnel at the road's height: the approach's cut is rock within 30 m of it.
            var a = Straight(11, "secondary", 200, 1600, 900, 1600);
            var tube = Straight(12, "secondary", 900, 1600, 1300, 1600, 50); tube.Tags["tunnel"] = "yes"; tube.Tags["layer"] = "-1";
            var g2 = new RoadGraph();
            g2.SetTile(Key, Data(a, tube), Flat);
            var segs2 = Carve(g2);
            int rock = 0;
            foreach (var s in Near(segs2, new float2(890, 1600), 8)) if ((s.Flags & CarveSegment.Layer) == 0) { Assert.AreNotEqual(0u, s.Flags & RoadBody.Rock, "by the portal: rock"); rock++; }
            Assert.Greater(rock, 0, "the approach was carved by the portal");
            foreach (var s in Near(segs2, new float2(600, 1600), 10)) Assert.AreEqual(0u, s.Flags & RoadBody.Rock, "300 m from the portal: soil");
        }
    }
}
