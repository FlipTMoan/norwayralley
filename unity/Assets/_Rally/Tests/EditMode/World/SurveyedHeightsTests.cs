using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using Rally.Roads;

namespace Rally.Tests.World
{
    /// <summary>The surveyed heights of bridges and tunnel mouths (bake/gen_bridge_heights.py, gen_mouth_heights.py; tasks/plan_20261226_road_laws.md).</summary>
    public class SurveyedHeightsTests
    {
        static string Folder([System.Runtime.CompilerServices.CallerFilePath] string here = "") => Path.Combine(Path.GetDirectoryName(here), "../../../Runtime/Roads/Resources/Bridges/");

        [Test]
        public void Bridges_ReadIdsStationsAndHeights_BelowZeroToo()
        {
            // way 300: (0 m, 12.3 m), (10 m, 11.8 m); way 301: (0, -0.5)
            var d = BridgeHeights.Read(new byte[] { (byte)'B', (byte)'H', (byte)'I', (byte)'1', 2, 0, 0, 0, 0xAC, 2, 2, 0, 0xF6, 1, 20, 9, 1, 1, 0, 9 });
            Assert.AreEqual(2, d.Count); Assert.AreEqual(new[] { 0.0, 10.0 }, d[300].s); Assert.AreEqual(12.3, d[300].h[0], 1e-9); Assert.AreEqual(11.8, d[300].h[1], 1e-9); Assert.AreEqual(-0.5, d[301].h[0], 1e-9);
        }

        [Test]
        public void TheShippedTables_AreWholeAndLikeRoads()
        {
            var b = BridgeHeights.Read(File.ReadAllBytes(Folder() + "Heights.bytes")); Assert.Greater(b.Count, 10000);
            foreach (var (id, (s, h)) in b) for (int i = 0; i < s.Length; i++) { Assert.That(h[i], Is.InRange(-5, 1500), "way " + id); if (i > 0) Assert.Greater(s[i], s[i - 1], "way " + id); }
            MouthHeights.Read(File.ReadAllBytes(Folder() + "Mouths.bytes"), out var tubes, out var roads); Assert.Greater(tubes.Count, 1500); Assert.Greater(roads.Count, 3000);
            // What the game asks way by way from the packed files is what they hold.
            bool on = MouthHeights.On; MouthHeights.On = true;
            try
            {
                int asked = 0; foreach (var kv in tubes) { var (a, z) = kv.Value; Assert.AreEqual(a, MouthHeights.Mouth(kv.Key, true), 1e-4); Assert.AreEqual(z, MouthHeights.Mouth(kv.Key, false), 1e-4); }
                foreach (var kv in roads) for (int i = 0; i < kv.Value.s.Length; i++, asked++) Assert.AreEqual(500 + (kv.Value.h[i] - 500) * kv.Value.w[i], MouthHeights.At(kv.Key, kv.Value.s[i], 500), 1e-2);
                Assert.Greater(asked, 10000);
            }
            finally { MouthHeights.On = on; }
            var floors = BridgeHeights.Read(File.ReadAllBytes(Folder() + "Tubes.bytes")); foreach (var kv in floors) { Assert.IsTrue(BridgeHeights.Tube(kv.Key, out var t)); CollectionAssert.AreEqual(kv.Value.s, t.s); CollectionAssert.AreEqual(kv.Value.h, t.h); }
            foreach (var (id, (s, h, w)) in roads) for (int i = 0; i < s.Length; i++) { Assert.That(h[i], Is.InRange(-50f, 1500f), "way " + id); Assert.That(w[i], Is.InRange(0f, 1f)); if (i > 0) Assert.Greater(s[i], s[i - 1], "way " + id); }
        }

        [Test]
        public void SwitchedOff_NothingChanges()
        {
            bool m = MouthHeights.On, b = BridgeHeights.On; MouthHeights.On = BridgeHeights.On = false;
            try { Assert.AreEqual(42.0, MouthHeights.At(4677221, 5, 42.0)); Assert.IsNaN(MouthHeights.Mouth(4677221, true)); Assert.IsFalse(BridgeHeights.For(33784320, out _)); }
            finally { MouthHeights.On = m; BridgeHeights.On = b; }
        }
    }
}
