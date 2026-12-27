using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Rally.Core;
using Rally.Geo;
using Rally.Roads;
using Rally.World;
using Unity.Mathematics;

namespace Rally.Tests.World
{
    /// <summary>The laws every generated road is held to (owner 2026-12-26; tasks/plan_20261226_road_laws.md): each finds its fault, once, and a good road breaks none.</summary>
    public class RoadLawsTests
    {
        const double E = 260000, N = 6650000;

        /// <summary>A way from x0 to x1 along the east axis at y, its height a function of x, a sample every 5 m.</summary>
        static NetPiece Road(long id, string highway, double x0, double x1, System.Func<double, double> h, double y = 0, bool deck = false, bool oneway = false, string reference = null, TunnelKind tunnel = TunnelKind.None)
        {
            int n = (int)math.round(math.abs(x1 - x0) / 5) + 1; var raw = new RoadWay { Id = id }; raw.Tags["highway"] = highway; if (deck) raw.Tags["bridge"] = "yes"; if (oneway) raw.Tags["oneway"] = "yes"; if (reference != null) raw.Tags["ref"] = reference;
            raw.Nodes.Add(new Utm33(E + x0, N + y)); raw.Nodes.Add(new Utm33(E + x1, N + y));
            var p = new NetPiece { Way = id, Raw = raw, Points = new List<double2>(), Heights = new double[n], S = new float[n], Bridge = new bool[n], Covered = new bool[n], StartsWayEnd = true, EndsWayEnd = true, Tunnel = tunnel, Spec = new LaneSpec(3.5f, 0) };
            for (int i = 0; i < n; i++) { double x = math.lerp(x0, x1, i / (n - 1.0)); p.Points.Add(new double2(E + x, N + y)); p.Heights[i] = h(x); p.S[i] = (float)math.abs(x - x0); p.Bridge[i] = deck; }
            return p;
        }

        static List<RoadLaws.Fault> Of(RoadLaws.Law law, params NetPiece[] pieces) => RoadLaws.Check(pieces).FindAll(f => f.Law == law);

        [Test]
        public void ALevelRoad_BreaksNoLaw() => Assert.IsEmpty(RoadLaws.Check(new[] { Road(1, "trunk", 0, 200, x => 10), Road(2, "trunk", 200, 400, x => 10 + 0.05 * (x - 200)), Road(3, "residential", 0, 100, x => 0.18 * x, 80) }));

        [Test]
        public void ASteepStretch_IsOneFault_WhereItIsSteepest_ByTheRoadsRank()
        {
            var f = Of(RoadLaws.Law.Slope, Road(1, "trunk", 0, 400, x => x < 100 ? 0 : x < 200 ? 0.12 * (x - 100) : 12));
            Assert.AreEqual(1, f.Count); Assert.AreEqual(0.12, f[0].Value, 1e-3); Assert.AreEqual(RoadLaws.Rank.Main, f[0].Rank); Assert.That(f[0].At.x - E, Is.InRange(100, 200)); Assert.That(f[0].Length, Is.InRange(70, 100));
            Assert.IsEmpty(Of(RoadLaws.Law.Slope, Road(1, "primary", 0, 400, x => 0.12 * x)), "a county road may be that steep");
        }

        [Test]
        public void AHump_IsABreak_AcrossTheJointsOfShortDecks()
        {
            // Ring 3 over Gjerdrums vei: 5 m up and down again round a deck of 20 m, three ways.
            double H(double x) => x < 60 || x > 180 ? 0 : x < 110 ? 0.1 * (x - 60) : x < 130 ? 5 : 5 - 0.1 * (x - 130);
            var f = Of(RoadLaws.Law.Break, Road(1, "trunk", 0, 110, H), Road(2, "trunk", 110, 130, H, deck: true), Road(3, "trunk", 130, 300, H));
            Assert.GreaterOrEqual(f.Count, 3); Assert.IsTrue(f.Exists(x => x.Place == RoadLaws.Place.Bridge)); Assert.IsTrue(f.TrueForAll(x => x.Value <= 0.101));
        }

        [Test]
        public void AStepAtAJoint_IsFound()
        {
            var f = Of(RoadLaws.Law.Step, Road(1, "secondary", 0, 100, x => 5), Road(2, "secondary", 100, 200, x => 5.4)); Assert.AreEqual(1, f.Count); Assert.AreEqual(0.4, f[0].Value, 1e-6);
        }

        [Test]
        public void TwinCarriageways_ClimbTogether_AndLieInOnePlaneOnABridge()
        {
            NetPiece A(System.Func<double, double> h, bool deck = false) => Road(1, "motorway", 0, 300, h, 0, deck, true, "E 6"); NetPiece B(System.Func<double, double> h, bool deck = false) => Road(2, "motorway", 300, 0, h, 11, deck, true, "E 6");
            Assert.IsEmpty(RoadLaws.Check(new[] { A(x => 0.03 * x), B(x => 0.03 * x + 1) }), "a metre higher all along is allowed");
            Assert.AreEqual(1, Of(RoadLaws.Law.Twin, A(x => 0.03 * x), B(x => 0)).Count, "one climbs, the other does not");
            Assert.AreEqual(1, Of(RoadLaws.Law.OnePlane, A(x => 5, true), B(x => 6, true)).Count, "two heights on one bridge");
            Assert.IsEmpty(Of(RoadLaws.Law.Twin, A(x => 0.03 * x), Road(3, "motorway", 300, 0, x => 0, 11, false, true, "E 18")), "another road");
        }

        [Test]
        public void ADeckTooLowOverARoad_IsFound_NotOverOneItMeets()
        {
            NetPiece Under(double h) { var p = Road(5, "tertiary", 0, 0, x => h); p.Points.Clear(); p.Raw.Nodes.Clear(); p.Heights = new[] { h, h }; p.S = new[] { 0f, 80f }; p.Bridge = new bool[2]; p.Covered = new bool[2]; p.Points.Add(new double2(E + 52, N - 40)); p.Points.Add(new double2(E + 52, N + 40)); p.Raw.Nodes.Add(new Utm33(E + 52, N - 40)); p.Raw.Nodes.Add(new Utm33(E + 52, N + 40)); return p; }
            var deck = Road(1, "trunk", 0, 100, x => 10, deck: true);
            Assert.AreEqual(1, Of(RoadLaws.Law.Clearance, deck, Under(6)).Count); Assert.IsEmpty(Of(RoadLaws.Law.Clearance, deck, Under(4)));
        }

        [Test]
        public void UnderADeck_TheGroundIsWhatItIsBeside_NotTheBridgeInTheTerrainModel()
        {
            // Ring 3 over Gjerdrums vei: 115.7 m to both sides, 121.2 m where the model has the bridge; the road underneath is split 15 m from it.
            float Model(Utm33 p) => math.abs(p.N - N) < 20 && math.abs(p.E - E) < 60 ? 121.2f : (float)(115.7 + 0.01 * (p.N - N));
            RoadWay Way(long id, string kind, bool deck, params (double x, double y)[] at) { var w = new RoadWay { Id = id }; w.Tags["highway"] = kind; if (deck) w.Tags["bridge"] = "yes"; foreach (var (x, y) in at) w.Nodes.Add(new Utm33(E + x, N + y)); return w; }
            var ring = Way(1, "trunk", true, (-10, 0), (10, 0)); var under = Way(2, "residential", false, (0, -15), (0, 200)); var on = Way(3, "residential", false, (0, -200), (0, -15));
            var ends = new Dictionary<long, List<(RoadWay way, bool start)>>(); foreach (var w in new[] { ring, under, on }) foreach (bool s in new[] { true, false }) { long k = RoadGraph.NodeKey(w.Nodes[s ? 0 : w.Nodes.Count - 1]); if (!ends.TryGetValue(k, out var l)) ends[k] = l = new List<(RoadWay, bool)>(); l.Add((w, s)); }
            var shadows = new DeckShadows(new[] { (ring, 5.1), (under, 4.0), (on, 4.0) }, ends, Model);
            Assert.AreEqual(115.7, shadows.At(under, 15, 121.2), 0.05, "under the deck"); Assert.AreEqual(115.7, shadows.At(under, 0, 0.0, 121.2), 0.35, "where the road is split");
            Assert.AreEqual(114, shadows.At(under, 15, 114), 1e-9, "never higher than the model"); Assert.AreEqual(118, shadows.At(under, 150, 118), 1e-9, "elsewhere as the model has it"); Assert.AreEqual(121.2, shadows.At(ring, 10, 121.2), 1e-9, "the deck keeps its own");
        }

        [Test]
        public void RoadsSideBySide_ThatOverlap_AreOneSurface()
        {
NetPiece P(long way, byte cls, double y, double h, double slant) { var p = Road(way, "service", 0, 100, _ => h, y); p.Class = cls; if (slant != 0) for (int i = 0; i < p.Points.Count; i++) p.Points[i] += new double2(0, slant * (i / (p.Points.Count - 1.0) - 0.5)); return p; }
            List<RoadLaws.Fault> Of(params NetPiece[] p) => RoadLaws.Check(p).FindAll(f => f.Law == RoadLaws.Law.Abreast);
            var one = Of(P(1, 2, 0, 100, 0), P(2, 7, 4, 101.1, 0)); Assert.AreEqual(1, one.Count, "a bus lane 1.1 m over the street it runs on (Henrik Ibsens gate)"); Assert.AreEqual(2, one[0].Way, "the lesser road's"); Assert.AreEqual(1.1, one[0].Value, 1e-6);
            Assert.IsEmpty(Of(P(1, 2, 0, 100, 0), P(2, 7, 4, 100.15, 0)), "even enough"); Assert.IsEmpty(Of(P(1, 2, 0, 100, 0), P(2, 7, 9, 101.1, 0)), "beside each other with a verge or a wall between");
            Assert.IsEmpty(Of(P(1, 2, 0, 100, 0), P(2, 7, 4, 106, 0)), "one passes over the other"); Assert.IsEmpty(Of(P(1, 2, 0, 100, 0), P(2, 7, 0, 101.1, 160)), "they cross");
        }

        [Test]
        public void ASlipRoad_YieldsToItsMainRoad_ThoughItIsLonger()
        {
            var main = Road(1, "trunk", 0, 100, _ => 10); var slip = Road(2, "trunk_link", 0, 130, _ => 12); main.Class = slip.Class = 1; main.RawLength = 100; slip.RawLength = 130;
            Assert.IsTrue(RoadNetwork.Leads(main, slip)); Assert.IsFalse(RoadNetwork.Leads(slip, main));
            var deck = Road(3, "trunk_link", 0, 50, _ => 12, 0, true); deck.Class = 1; Assert.IsTrue(RoadNetwork.Leads(deck, main), "a bridge cannot move");
        }

        [Test]
        public void Ranks_ByTheMapsClasses()
        {
            RoadLaws.Rank R(string h) => RoadLaws.RankOf(new Dictionary<string, string> { ["highway"] = h });
            Assert.AreEqual(RoadLaws.Rank.Main, R("trunk")); Assert.AreEqual(RoadLaws.Rank.County, R("secondary")); Assert.AreEqual(RoadLaws.Rank.Local, R("tertiary")); Assert.AreEqual(RoadLaws.Rank.Private, R("track")); Assert.AreEqual(RoadLaws.Rank.Ramp, R("trunk_link"));
            Assert.IsTrue(RoadLaws.MaxSlope(RoadLaws.Rank.Main) < RoadLaws.MaxSlope(RoadLaws.Rank.County));
        }
    }
}
