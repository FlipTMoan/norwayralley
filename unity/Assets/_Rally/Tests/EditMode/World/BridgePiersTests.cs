using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Rally.Core;
using Rally.Roads;
using Unity.Mathematics;
using UnityEngine;

namespace Rally.Tests.World
{
    /// <summary>Piers from the register's longest span (Roads/BridgePiers, owner 2026-12-25).</summary>
    public class BridgePiersTests
    {
        static float[] Samples(float from, float to) { var l = new List<float>(); for (float s = from; s < to; s += 5) l.Add(s); l.Add(to); return l.ToArray(); }
        static List<float> Placed(float[] s, bool[] p) => s.Where((_, i) => p[i]).ToList();

        [Test]
        public void PiersStandWhereTheRegisterHasThem_NotEvery30Metres()
        {
            var s = Samples(0, 200); var core = Enumerable.Repeat(true, s.Length).ToArray(); var bridge = new bool[s.Length]; var pier = new bool[s.Length];
            Bridges.MarkSpans(s.Select(x => (double)x).ToArray(), core, bridge, pier); Assert.AreEqual(6, pier.Count(x => x), "the old rule");
            BridgePiers.Place(new BridgePiers.Entry(100, false, new[] { 50f, 150f }), s, pier); CollectionAssert.AreEqual(new[] { 50f, 150f }, Placed(s, pier));
            BridgePiers.Place(new BridgePiers.Entry(200, false, new float[0]), s, pier); Assert.IsEmpty(Placed(s, pier), "one span: none");
        }

        [Test]
        public void ADeckInTwoRegions_HasTheSamePiers()
        {
            var e = new BridgePiers.Entry(60, true, new[] { 48f, 108f, 160f }); var all = new HashSet<float>();
            foreach (var s in new[] { Samples(0, 97.5f), Samples(97.5f, 200) }) { var pier = new bool[s.Length]; BridgePiers.Place(e, s, pier); foreach (float x in Placed(s, pier)) Assert.IsTrue(all.Add(x), "twice"); }
            Assert.AreEqual(3, all.Count); foreach (float at in e.At) Assert.IsTrue(all.Any(x => math.abs(x - at) <= 2.6f), at + " m");
        }

        [Test]
        public void APierOnARoadMovesAlong_OrGoes()
        {
            var s = Samples(0, 120); var pier = new bool[s.Length]; var e = new BridgePiers.Entry(60, true, new[] { 60f });
            BridgePiers.Place(e, s, pier, i => s[i] > 52 && s[i] < 71); var at = Placed(s, pier); Assert.AreEqual(1, at.Count); Assert.IsTrue(at[0] <= 52 || at[0] >= 71); Assert.Less(math.abs(at[0] - 60), 12);
            BridgePiers.Place(e, s, pier, i => true); Assert.IsEmpty(Placed(s, pier));
        }

        [Test]
        public void ALongSpanHasADeepGirder_WithinTheRoomUnderIt()
        {
            var e = new BridgePiers.Entry(66, false, new float[0]); Assert.AreEqual(3f, BridgePiers.Girder(e, 30, 5), 1e-4f, "span / 22 high over the water");
            Assert.AreEqual(1.4f, BridgePiers.Girder(e, 9, 5), 1e-4f, "low over a river");
            Assert.AreEqual(RoadConstants.DeckThickness, BridgePiers.Girder(new BridgePiers.Entry(66, true, new float[0]), 11, 5), 1e-4f, "over a road: the slab alone");
            Assert.AreEqual(RoadConstants.DeckThickness, BridgePiers.Girder(new BridgePiers.Entry(0, false, new float[0]), 30, 5), 1e-4f, "a small suspension bridge");
        }

        /// <summary>The baked file reads to its end and is sorted out: no bridge of BridgeTable's, every pier on its way.</summary>
        [Test]
        public void TheFile_IsWhole()
        {
            var t = Resources.Load<TextAsset>("Bridges/Piers"); Assert.IsNotNull(t); var d = BridgePiers.Read(t.bytes); Assert.Greater(d.Count, 3000); Assert.Less(t.bytes.Length, 100000);
            Assert.Greater(d.Values.Count(e => e.At.Length == 0), 700, "one span carries the bridge: no pier"); foreach (var e in d.Values) for (int i = 1; i < e.At.Length; i++) Assert.Greater(e.At[i], e.At[i - 1]);
        }
    }
}
