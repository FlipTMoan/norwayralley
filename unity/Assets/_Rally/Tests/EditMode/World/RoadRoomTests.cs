using System;
using System.Collections.Generic;
using NUnit.Framework;
using Rally.Core;
using Rally.Roads;
using Rally.World;
using Unity.Mathematics;
using UnityEngine;

namespace Rally.Tests.World
{
    /// <summary>What a bridge stands on is never in a road's way (Runtime/Roads/RoadRoom; Kværner in Oslo, 59.90345, 10.78325: a deck's end wall across the E6).</summary>
    public class RoadRoomTests
    {
        const float Half = 3.5f; static readonly float Edge = RoadConstants.FlatHalf(Half);

        static RoadPolyline Road(long id, double2 from, double2 to, float y, double deckFrom = 1, double deckTo = 0, double pier = -1)
        {
            var l = new RoadPolyline { Id = id, Lanes = new LaneSpec(Half, 0), Paved = true, Samples = new List<RoadSample>() }; double len = math.distance(from, to); int n = (int)math.round(len / 5);
            for (int k = 0; k <= n; k++) { double s = len * k / n; l.Samples.Add(new RoadSample { P = math.lerp(from, to, k / (double)n), RoadY = y, S = (float)s, Bridge = s >= deckFrom && s <= deckTo, Pier = math.abs(s - pier) < 0.1, WayEnd = k == 0 || k == n }); }
            return l;
        }

        [Test]
        public void AWallAcrossARoadIsCutToWhatStandsBesideIt()
        {
            var room = new RoadRoom(new List<RoadPolyline> { Road(1, new double2(0, -50), new double2(0, 50), 10) }, default); var l = new List<float2>();
            room.Clear(new float2(0, 0), new float2(1, 0), 12, 0.5f, 5, 13, l);   // 12 m to each side, over the road's surface
            Assert.AreEqual(2, l.Count); Assert.AreEqual(-12, l[0].x, 1e-3); Assert.AreEqual(12, l[1].y, 1e-3);
            Assert.That(-l[0].y, Is.InRange(Edge + 0.5f, Edge + 0.8f)); Assert.That(l[1].x, Is.InRange(Edge + 0.5f, Edge + 0.8f));
            room.Clear(new float2(0, 0), new float2(1, 0), 12, 0.5f, 5, 10.1f, l); Assert.AreEqual(1, l.Count, "under the road: its own bed");
            room.Clear(new float2(0, 0), new float2(1, 0), 12, 0.5f, 14.6f, 18, l); Assert.AreEqual(1, l.Count, "higher than any lorry");
            room.Clear(new float2(0, 0), new float2(1, 0), 3, 0.5f, 5, 13, l); Assert.AreEqual(0, l.Count, "wholly in the road");
            room.Free();
        }

        /// <summary>A deck 3 to 12 m over a road that passes under its end and one that passes under its middle: nothing solid but the deck's own rails in either's way.</summary>
        [TestCase(3f)] [TestCase(6f)] [TestCase(12f)]
        public void ABridgesWallsAndPiersLeaveTheRoadsUnderItFree(float over)
        {
            var deck = Road(1, new double2(0, 0), new double2(80, 0), 10 + over, 0, 80, 40);
            var lines = new List<RoadPolyline> { deck, Road(2, new double2(2, -60), new double2(2, 60), 10), Road(3, new double2(41, -60), new double2(41, 60), 10) };
            var draw = BridgeMesh.Build(lines, default, p => 9.5f, out var solid);
            try
            {
                float top = RoadConstants.DeckTop(10 + over); int walls = 0;
                foreach (var m in new[] { draw, solid })
                {
                    var v = m.vertices; var t = m.triangles;
                    for (int i = 0; i < t.Length; i += 3)
                    {
                        Vector3 a = v[t[i]], b = v[t[i + 1]], c = v[t[i + 2]]; float lo = Mathf.Min(a.y, b.y, c.y); if (lo > top - RoadConstants.DeckThickness - 0.01f) continue;   // the slab and what stands on it
                        walls++;
                        foreach (float x in new[] { 2f, 41f }) Assert.IsFalse(Mathf.Min(a.x, b.x, c.x) < x + Edge && Mathf.Max(a.x, b.x, c.x) > x - Edge, $"something stands in the road at {x} m: {a} {b} {c}");
                    }
                }
                Assert.Greater(walls, 0, "the other end still has its wall");
            }
            finally { UnityEngine.Object.DestroyImmediate(draw); UnityEngine.Object.DestroyImmediate(solid); }
        }

        /// <summary>A pier planned on a road stands beside it instead, where the ground under the deck is free (not on a railway: NoPier); with no free place near there is none.</summary>
        [Test]
        public void APierOnARoadMovesToTheNearestFreePlace()
        {
            float Pier(Action<RoadPolyline> change, out bool any)
            {
                var deck = Road(1, new double2(0, 0), new double2(80, 0), 22, 0, 80, 40); change(deck);
                var draw = BridgeMesh.Build(new List<RoadPolyline> { deck, Road(2, new double2(41, -60), new double2(41, 60), 10) }, default, p => 9.5f, out var solid);
                try { float lo = float.MaxValue, hi = float.MinValue; foreach (var v in solid.vertices) if (v.y < 15 && v.x > 5 && v.x < 75) { lo = Mathf.Min(lo, v.x); hi = Mathf.Max(hi, v.x); } any = hi > lo; return (lo + hi) / 2; }
                finally { UnityEngine.Object.DestroyImmediate(draw); UnityEngine.Object.DestroyImmediate(solid); }
            }
            void No(RoadPolyline deck, float from, float to) { for (int i = 0; i < deck.Samples.Count; i++) { var q = deck.Samples[i]; if (q.S >= from && q.S <= to) { q.NoPier = true; deck.Samples[i] = q; } } }
            float x = Pier(_ => { }, out bool any); Assert.IsTrue(any); Assert.AreEqual(35, x, 0.01f, "the first sample clear of the road's shoulder");
            x = Pier(d => No(d, 24, 37), out any); Assert.IsTrue(any); Assert.AreEqual(50, x, 0.01f, "a railway on that side: the other one");
            Pier(d => No(d, 0, 80), out any); Assert.IsFalse(any, "nowhere free: a longer span");
        }

        /// <summary>A lower road along the deck's edge takes every place a whole pier could move to: what stands clear of it is drawn, not a deck of 80 m on nothing.</summary>
        [Test]
        public void ARoadAlongTheDeckLeavesANarrowerPier()
        {
            var deck = Road(1, new double2(0, 0), new double2(80, 0), 22, 0, 80, 40); const float beside = 6.5f;
            var draw = BridgeMesh.Build(new List<RoadPolyline> { deck, Road(2, new double2(-40, beside), new double2(120, beside), 10) }, default, p => 9.5f, out var solid);
            try
            {
                float lo = float.MaxValue, hi = float.MinValue; foreach (var v in solid.vertices) if (v.y < 15 && v.x > 5 && v.x < 75) { lo = Mathf.Min(lo, v.z); hi = Mathf.Max(hi, v.z); Assert.AreEqual(40, v.x, 0.71f); }
                Assert.Greater(hi - lo, 2f, "a pier stands"); Assert.Less(hi, beside - Edge, "clear of the road's shoulder");
            }
            finally { UnityEngine.Object.DestroyImmediate(draw); UnityEngine.Object.DestroyImmediate(solid); }
        }

        [Test]
        public void ASlipRoadBesideTheEndTakesOnlyItsPartOfTheWall()
        {
            var deck = Road(1, new double2(0, 0), new double2(60, 0), 16, 0, 60); float w = RoadConstants.DeckHalf(Half);
            var lines = new List<RoadPolyline> { deck, Road(2, new double2(-40, w + 1), new double2(40, w + 1), 10) };   // along the deck, half under its edge
            var draw = BridgeMesh.Build(lines, default, p => 9.5f, out var solid);
            try
            {
                float low = float.MaxValue, high = float.MinValue; float under = RoadConstants.DeckTop(16) - RoadConstants.DeckThickness - 0.01f;
                foreach (var p in solid.vertices) if (p.y < under && p.x < 1) { low = Mathf.Min(low, p.z); high = Mathf.Max(high, p.z); }
                Assert.AreEqual(-w, low, 0.01f, "the wall stands on the free side"); Assert.Less(high, w + 1 - Edge, "and ends before the slip road's shoulder"); Assert.Greater(high, 0);
            }
            finally { UnityEngine.Object.DestroyImmediate(draw); UnityEngine.Object.DestroyImmediate(solid); }
        }
    }
}
