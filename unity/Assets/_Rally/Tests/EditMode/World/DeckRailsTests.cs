using System.Collections.Generic;
using NUnit.Framework;
using Rally.Core;
using Rally.Roads;
using Rally.World;
using Unity.Mathematics;

namespace Rally.Tests.World
{
    /// <summary>Railings of bridges (Runtime/Roads/DeckRails; owner 2026-12-26, Ring 3 over Gjerdrums vei).</summary>
    public class DeckRailsTests
    {
        const float Half = 3.4f; static readonly float W = RoadConstants.DeckHalf(Half);

        static RoadPolyline Road(long id, double x, double from, double to, double deckFrom, double deckTo, float slope = 0, bool south = false)
        {
            var l = new RoadPolyline { Id = id, Lanes = new LaneSpec(Half, 0), Paved = true, Oneway = 1, Samples = new List<RoadSample>() };
            int n = (int)((to - from) / 5);
            for (int k = 0; k <= n; k++) { double y = south ? to - k * 5 : from + k * 5; l.Samples.Add(new RoadSample { P = new double2(x, y), RoadY = 100 + slope * (float)y, S = k * 5, Bridge = y >= deckFrom && y <= deckTo }); }
            return l;
        }
        static List<DeckRails.Piece> Of(List<RoadPolyline> lines, int i) { var r = new DeckRails(lines, default).Of(i, BridgeMesh.Spans(lines[i].Samples)[0], true, true); r.RemoveAll(p => !p.Drawn); return r; }

        [Test]
        public void OneRailAlongEachEdge_OnPastTheAbutment_DownIntoTheGround()
        {
            var r = Of(new List<RoadPolyline> { Road(1, 0, -50, 100, 0, 50, 0.08f) }, 0);
            foreach (int side in new[] { -1, 1 })
            {
                var l = r.FindAll(p => math.sign(p.A.x) == side); float lo = float.MaxValue, hi = float.MinValue; foreach (var p in l) { lo = math.min(lo, math.min(p.A.y, p.B.y)); hi = math.max(hi, math.max(p.A.y, p.B.y)); }
                Assert.AreEqual(-DeckRails.Past, lo, 0.01); Assert.AreEqual(50 + DeckRails.Past, hi, 0.01); Assert.AreEqual(2, l.FindAll(p => p.Hb == 0).Count, "both ends go down");
                foreach (var p in l) { Assert.AreEqual(W - 0.12f, math.abs(p.A.x), 0.01); Assert.AreEqual(RoadConstants.DeckTop(100 + 0.08f * p.A.y), p.Ya, 0.01, "on the slope, no steps"); Assert.AreEqual(RoadConstants.DeckTop(100 + 0.08f * p.B.y), p.Yb, 0.01); }
            }
        }

        [Test]
        public void TwoDecksOfOneBridge_ShareOneRailBetweenThem_TheSlabReachesIt()
        {
            foreach (double apart in new[] { 2.0 * W - 0.2, 2.0 * W + 0.2, 2.0 * W + 1.2 })
            {
                var lines = new List<RoadPolyline> { Road(1, 0, -50, 100, 0, 50), Road(2, apart, -50, 100, 0, 50, 0, true) };
                var a = Of(lines, 0); var b = Of(lines, 1); a.AddRange(b);
                var between = a.FindAll(p => p.OnDeck && p.A.x > 1 && p.A.x < apart - 1); Assert.AreEqual(10, between.Count, $"one rail between them, {apart:0.0} m apart");
                foreach (var p in between) { Assert.IsTrue(p.Shared); Assert.AreEqual(apart / 2, p.A.x, 0.01); Assert.AreEqual(math.max(0, apart / 2 - W), p.Fill, 0.01); }
                Assert.AreEqual(10, a.FindAll(p => p.OnDeck && p.A.x < 0).Count); Assert.AreEqual(10, a.FindAll(p => p.OnDeck && p.A.x > apart).Count);
            }
        }

        [Test]
        public void ADeckAFewMetresLonger_HasNoStubOfItsOwnRailBetweenThem()
        {
            var lines = new List<RoadPolyline> { Road(1, 0, -50, 100, 0, 50), Road(2, 2 * W + 0.2, -50, 100, -5, 50) }; var b = Of(lines, 1);
            Assert.AreEqual(0, b.FindAll(p => p.A.x < W && !p.Shared).Count); Assert.AreEqual(11, b.FindAll(p => p.OnDeck && p.A.x > 2 * W).Count, "the outer edge has all of it");
        }

        /// <summary>A narrow slip road that has just left lies within the main deck: the main deck keeps its rail on that side (Drammen, 59.62282, 10.19574: each left it to the other).</summary>
        [Test]
        public void ADeckWithinAnother_DoesNotTakeItsRail()
        {
            foreach (double off in new[] { 0.8, 1.5 })
            {
                var main = Road(1, 0, -50, 100, 0, 50); var slip = Road(2, off, -50, 100, 0, 50); main.Lanes = new LaneSpec(Half + 3, 0);
                var alone = Of(new List<RoadPolyline> { main }, 0).FindAll(p => p.OnDeck).Count; var lines = new List<RoadPolyline> { main, slip };
                Assert.Greater(alone, 10); Assert.AreEqual(alone, Of(lines, 0).FindAll(p => p.OnDeck).Count, $"both rails of the main deck, slip road {off} m off its middle"); Assert.AreEqual(0, Of(lines, 1).FindAll(p => p.OnDeck).Count, "none on the lane");
            }
        }

        [Test]
        public void DecksApart_OrAtOtherHeights_KeepTheirOwn()
        {
            var lines = new List<RoadPolyline> { Road(1, 0, -50, 100, 0, 50), Road(2, 2 * W + 3, -50, 100, 0, 50) }; Assert.AreEqual(20, Of(lines, 0).FindAll(p => p.OnDeck && !p.Shared).Count);
            var high = Road(2, 2 * W + 0.2, -50, 100, 0, 50); for (int i = 0; i < high.Samples.Count; i++) { var s = high.Samples[i]; s.RoadY += 6; high.Samples[i] = s; }
            lines[1] = high; Assert.AreEqual(20, Of(lines, 0).FindAll(p => p.OnDeck && !p.Shared).Count);
        }

        [Test]
        public void ANarrowRoad_ThatJoinsOnTheDeckOrJustPastIt_IsNotBlocked()
        {
            foreach (float at in new[] { 21f, 22.5f, 24f, 52f, 53.5f, 57f, 59f })   // on the deck (0-50) and past its end, wherever the samples lie
            {
                var side = new RoadPolyline { Id = 9, Lanes = new LaneSpec(1.25f, 0), Samples = new List<RoadSample>() }; for (int k = 0; k <= 6; k++) side.Samples.Add(new RoadSample { P = new double2(k * 5, at), RoadY = 100, S = k * 5 });
                foreach (var p in Of(new List<RoadPolyline> { Road(1, 0, -50, 100, 0, 50), side }, 0)) if (p.A.x > 0) Assert.IsFalse(math.min(p.A.y, p.B.y) < at && math.max(p.A.y, p.B.y) > at && math.min(p.Ha, p.Hb) > 0, $"a rail across the road at {at}");
            }
        }

        [Test]
        public void AWiderStretchOfTheSameRoad_TakesNoRailAway()
        {
            var a = Road(1, 0, 0, 20, 0, 20); var b = Road(1, 0, 20, 50, 20, 50); b.Lanes = new LaneSpec(6.5f, 0); var c = Road(2, 0, -60, 0, 999, 999); c.Lanes = new LaneSpec(6.5f, 0);
            Assert.AreEqual(8, Of(new List<RoadPolyline> { a, b, c }, 0).FindAll(p => p.OnDeck).Count);
        }

        [Test]
        public void TwoDecksInARow_HaveOneRailOverTheRoadBetweenThem()
        {
            var lines = new List<RoadPolyline> { Road(1, 0, 0, 50, 0, 50), Road(2, 0, 50, 65, 999, 999), Road(3, 0, 65, 100, 65, 100) };
            var a = Of(lines, 0); a.AddRange(Of(lines, 2)); var gap = a.FindAll(p => !p.OnDeck && math.min(p.A.y, p.B.y) > 49 && math.max(p.A.y, p.B.y) < 66);
            Assert.AreEqual(6, gap.Count, "three pieces on each side, once"); foreach (var p in gap) { Assert.AreEqual(1, p.Ha); Assert.AreEqual(1, p.Hb); }
        }

        [Test]
        public void TheRailGoesOnOverTheNextWay_ButNotAcrossASideRoad()
        {
            var deck = Road(1, 0, 0, 50, 0, 50); var on = Road(2, 0, 50, 150, 999, 999); var lines = new List<RoadPolyline> { deck, on };
            Assert.AreEqual(2, Of(lines, 0).FindAll(p => !p.OnDeck && p.Hb == 0).Count, "on along the next way, both sides (no road before the deck)");
            var side = new RoadPolyline { Id = 3, Lanes = new LaneSpec(Half, 0), Samples = new List<RoadSample>() }; for (int k = 0; k <= 8; k++) side.Samples.Add(new RoadSample { P = new double2(k * 5, 57), RoadY = 100, S = k * 5 });
            lines.Add(side); foreach (var p in Of(lines, 0)) if (!p.OnDeck && p.A.x > 0) Assert.Less(p.B.y, 57 - RoadConstants.FlatHalf(Half));
        }
    }
}
