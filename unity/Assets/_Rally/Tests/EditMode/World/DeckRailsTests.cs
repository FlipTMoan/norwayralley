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
        static List<DeckRails.Piece> Of(List<RoadPolyline> lines, int i) { var rails = new DeckRails(lines, default); var r = rails.Of(i, BridgeMesh.Spans(lines[i].Samples)[0], true, true); r.RemoveAll(p => !p.Drawn); rails.Free(); return r; }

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
                static float Metres(List<DeckRails.Piece> l) { float m = 0; foreach (var p in l) if (p.OnDeck) m += math.distance(p.A, p.B); return m; }
                float alone = Metres(Fitted(new List<RoadPolyline> { main }, 0)); var lines = new List<RoadPolyline> { main, slip };
                Assert.AreEqual(100, alone, 1f); Assert.AreEqual(alone, Metres(Fitted(lines, 0)), 1f, $"both rails of the main deck, slip road {off} m off its middle"); Assert.AreEqual(0, Metres(Fitted(lines, 1)), 0.5f, "none on the lane");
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
                var both = new List<RoadPolyline> { Road(1, 0, -50, 100, 0, 50), side }; foreach (var p in Fitted(both, 0)) if (p.A.x > 0) Assert.IsFalse(math.min(p.A.y, p.B.y) < at && math.max(p.A.y, p.B.y) > at && math.min(p.Ha, p.Hb) > 0, $"a rail across the road at {at}");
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

        /// <summary>Owner's rule, 28 Dec 2026: on another road's shoulder a rail stands only where the surfaces are more than a metre apart, and then at its own road's edge.</summary>
        [TestCase(0f, false)] [TestCase(-0.9f, false)] [TestCase(0.9f, false)] [TestCase(-1.2f, true)] [TestCase(-6f, true)]
        public void OnAnotherRoadsShoulder_OnlyWhereItKeepsACarUp(float lower, bool stands)
        {
            // The other road's shoulder reaches a little under the first deck's rail.
            var other = Road(2, W + RoadConstants.FlatHalf(Half) - 0.3f, -50, 100, 999, 999); for (int i = 0; i < other.Samples.Count; i++) { var q = other.Samples[i]; q.RoadY += lower; other.Samples[i] = q; }
            var lines = new List<RoadPolyline> { Road(1, 0, -50, 100, 0, 50), other }; var room = new RoadRoom(lines, default); int right = 0, left = 0;
            foreach (var piece in Of(lines, 0))
            {
                if (!piece.OnDeck) continue; var parts = new List<DeckRails.Piece>(); DeckRails.Fit(piece, room, Half, parts); bool fits = parts.Count > 0; var p = fits ? parts[0] : piece;
                if (p.A.x < 0) { left++; Assert.IsTrue(fits); Assert.AreEqual(piece.A.x, p.A.x, "nothing on that side"); continue; }
                Assert.AreEqual(stands, fits); if (!fits) continue; right++;
                Assert.AreEqual(RoadConstants.FlatHalf(Half), p.A.x, 0.01f, "at its own road's edge"); Assert.AreEqual(RoadConstants.FlatHalf(Half), p.B.x, 0.01f);
            }
            room.Free();
            Assert.AreEqual(10, left); Assert.AreEqual(stands ? 10 : 0, right);
        }

        /// <summary>Kristiansand, 58.14764, 7.98747: from the bridge's end on the road is 5 m wider; the rail ran slanting over its asphalt to the new edge.</summary>
        [Test]
        public void WhereTheRoadIsWiderFromTheBridgesEndOn_TheRailEndsWithTheDeck()
        {
            var on = Road(2, 0, 50, 150, 999, 999); on.Lanes = new LaneSpec(Half + 2.6f, 0);
            foreach (var p in Of(new List<RoadPolyline> { Road(1, 0, 0, 50, 0, 50), on }, 0)) Assert.LessOrEqual(math.max(p.A.y, p.B.y), 50.01f);
        }

        /// <summary>59.90954, 10.81230, its real points: a path comes round to itself 8 m past the bridge; the rail stood across it.</summary>
        [Test]
        public void PastTheBridge_TheRailStandsInNoLaneOfItsOwnRoad()
        {
            RoadPolyline Path(long id, bool bridge, params double[] xy)
            {
                var l = new RoadPolyline { Id = id, Lanes = new LaneSpec(1.75f, 0), Samples = new List<RoadSample>() }; for (int k = 0; k < xy.Length; k += 2) l.Samples.Add(new RoadSample { P = new double2(xy[k], xy[k + 1]), RoadY = 88, S = k * 2.5f, Bridge = bridge }); return l;
            }
            var deck = Path(1, true, 6.2, 1.8, 9.3, 5.7, 11.1, 10.4, 9.8, 15.2, 7.8, 19.7);
            var on = Path(2, false, -0.4, -3.5, -2.2, 1.1, -4.6, 5.5, -8.7, 8.3, -13.4, 9.9, -18.4, 10.1, -22.6, 7.8, -22.9, 3.0, -19.6, -0.6, -14.9, -2.3, -10.0, -3.2, -5.0, -3.6, -0.4, -3.5, 3.7, -0.8, 6.2, 1.8);
            int past = 0;
            foreach (var p in Fitted(new List<RoadPolyline> { deck, on }, 0))
            {
                if (p.OnDeck) continue; past++;
                for (float f = 0; f <= 1; f += 0.1f) for (int k = 0; k + 1 < on.Samples.Count; k++)
                    { var q = math.lerp(p.A, p.B, f); float2 a = (float2)on.Samples[k].P, ab = (float2)on.Samples[k + 1].P - a; Assert.Greater(math.distance(q, a + ab * math.saturate(math.dot(q - a, ab) / math.lengthsq(ab))), 1.75f, $"{q}"); }
            }
            Assert.Greater(past, 0, "the outer side has its rail");
        }

        /// <summary>The E18 at Drammen, 59.62215, 10.19512: a slip road's deck lies 1.4 to 2 m over the motorway's right lane; its railing stood in that lane.</summary>
        [TestCase(1.4f, false)] [TestCase(1.9f, false)] [TestCase(2.5f, true)]
        public void OverAnotherRoadsLane_OnlyWellAboveItsCars(float lower, bool stands)
        {
            var other = Road(2, W + 1, -50, 100, 999, 999); for (int i = 0; i < other.Samples.Count; i++) { var q = other.Samples[i]; q.RoadY -= lower; other.Samples[i] = q; }
            var rails = Fitted(new List<RoadPolyline> { Road(1, 0, -50, 100, 0, 50), other }, 0);
            Assert.AreEqual(10, rails.FindAll(p => p.OnDeck && p.A.x < 0).Count); Assert.AreEqual(stands ? 10 : 0, rails.FindAll(p => p.OnDeck && p.A.x > 0).Count);
        }

        /// <summary>59.90345, 10.78325: the road after a bridge was narrower than the bridge; the rail went on in the deck's line, beside the road in the air.</summary>
        [Test]
        public void PastTheBridge_TheRailGoesOverToANarrowerRoadsEdge()
        {
            var on = Road(2, 0, 50, 150, 999, 999); on.Lanes = new LaneSpec(Half - 2, 0); float edge = RoadConstants.DeckHalf(Half - 2) - 0.12f;
            var past = Fitted(new List<RoadPolyline> { Road(1, 0, 0, 50, 0, 50), on }, 0).FindAll(p => !p.OnDeck && p.A.y > 49 && p.A.x > 0); Assert.Greater(past.Count, 1);
            Assert.AreEqual(W - 0.12f, past[0].A.x, 0.01f); Assert.AreEqual(edge, past[0].B.x, 0.01f); for (int k = 1; k < past.Count; k++) { Assert.AreEqual(edge, past[k].A.x, 0.01f); Assert.AreEqual(edge, past[k].B.x, 0.01f); }
        }

        /// <summary>Nylandsveien 59.91240, 10.75766: a ramp leaves a ring where two of the ring's ways meet at an angle; a piece of the ramp's railing stood in the wedge between their ends, 0.9 m inside the ring's lane, and a car hit it
        /// at 42 km/h.</summary>
        [TestCase(20f)] [TestCase(35f)] [TestCase(50f)]
        public void InTheWedgeWhereTwoWaysMeetAtAnAngle_NoRailStandsInTheLane(float degrees)
        {
            float2 on = new float2(-math.sin(math.radians(degrees)), math.cos(math.radians(degrees)));   // the ring comes from the south and turns left at (0, 0); the ramp goes on to the north-east, its left rail passes the wedge
            RoadPolyline Arm(long id, float2 a, float2 d, int n, float half) { var l = new RoadPolyline { Id = id, Lanes = new LaneSpec(half, 0), Samples = new List<RoadSample>() }; for (int k = 0; k <= n; k++) l.Samples.Add(new RoadSample { P = a + d * (k * 5f), RoadY = 100, S = k * 5, Bridge = true }); return l; }
            var lines = new List<RoadPolyline> { Arm(1, new float2(0, -40), new float2(0, 1), 8, Half), Arm(2, 0, on, 8, Half), Arm(3, new float2(4, -2), new float2(math.sin(0.3f), math.cos(0.3f)), 8, 2.25f) };
            int asked = 0;
            for (int li = 0; li < 3; li++)
                foreach (var p in Fitted(lines, li))
                    for (float f = 0; f <= 1; f += 0.1f)
                    {
                        float2 q = math.lerp(p.A, p.B, f); if (math.length(q) > Half || q.y < 0 || math.dot(q, on) > 0) continue;
                        asked++; if (li == 2) Assert.Fail($"a railing of the ramp {math.length(q):0.0} m from the ring's joint, its lane is {Half} m wide");
                    }
            Assert.AreEqual(0, asked);
        }

        /// <summary>The railings as they are drawn: <see cref="DeckRails.Of"/>, then <see cref="DeckRails.Fit"/>.</summary>
        static List<DeckRails.Piece> Fitted(List<RoadPolyline> lines, int me)
        {
            var room = new RoadRoom(lines, default); var fits = new List<DeckRails.Piece>(); foreach (var p in Of(lines, me)) if (p.Drawn) DeckRails.Fit(p, room, lines[p.Along].Lanes.Half, fits); room.Free(); return fits;
        }

        /// <summary>Nylandsveien 59.91235, 10.75838: where two arms of a bridge part, a railing piece that touched the other arm was left out whole and a car fell 5.6 m through the notch. Every half metre of a deck's edge that no
        /// other road carries has a railing.</summary>
        [TestCase(10f)] [TestCase(15f)] [TestCase(20f)] [TestCase(26f)] [TestCase(30f)] [TestCase(35f)] [TestCase(40f)] [TestCase(45f)] [TestCase(50f)] [TestCase(60f)]
        public void WhereTwoArmsPart_TheNotchIsClosed(float degrees)
        {
            var arm = new RoadPolyline { Id = 2, Lanes = new LaneSpec(Half, 0), Samples = new List<RoadSample>() }; float2 way = new float2(math.sin(math.radians(degrees)), math.cos(math.radians(degrees)));
            for (int k = 0; k <= 16; k++) arm.Samples.Add(new RoadSample { P = new double2(way.x * k * 5, way.y * k * 5), RoadY = 100, S = k * 5, Bridge = true });
            var lines = new List<RoadPolyline> { Road(1, 0, -80, 80, -80, 80), arm }; var room = new RoadRoom(lines, default); var rails = Fitted(lines, 0); rails.AddRange(Fitted(lines, 1)); int asked = 0;
            for (int li = 0; li < 2; li++)
            {
                var s = lines[li].Samples; float2 a = (float2)s[0].P, d = math.normalize((float2)(s[s.Count - 1].P - s[0].P)), n = new float2(d.y, -d.x) * (li == 0 ? 1 : -1);   // the edges towards each other
                for (float at = li == 0 ? 80 : 0; at < (li == 0 ? 158 : 78); at += 0.5f)
                {
                    var edge = a + d * at + n * W; if (room.Apart(edge, 100, li, -1) <= DeckRails.Level) continue; asked++; float best = 99;
                    foreach (var p in rails) { var ab = p.B - p.A; best = math.min(best, math.distance(edge, p.A + ab * math.saturate(math.dot(edge - p.A, ab) / math.lengthsq(ab)))); }
                    Assert.Less(best, 1.3f, $"road {li + 1}, {at} m along");
                }
            }
            Assert.Greater(asked, 20);
            foreach (var p in rails) for (float f = 0; f <= 1; f += 0.25f) Assert.Greater(room.Apart(math.lerp(p.A, p.B, f), 100, p.Line, -1), DeckRails.Level, "none on the other arm");
            room.Free();
        }
    }
}
