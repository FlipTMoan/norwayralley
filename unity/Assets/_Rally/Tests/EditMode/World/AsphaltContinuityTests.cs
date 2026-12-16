using System.Collections.Generic;
using NUnit.Framework;
using Rally.Core;
using Rally.Geo;
using Rally.Roads;
using Rally.World;

namespace Rally.Tests.World
{
    /// <summary>
    /// Asphalt continuous (owner 2026-12-16, 63.43642 10.62738): one road's material changes only where the data has a real change of
    /// at least <see cref="RoadGraph.MinSurfaceRunM"/>; a shorter NVDB Vegdekke stretch of the other material is absorbed, so the
    /// ribbon never flickers tarmac / gravel / tarmac. Guarded on real places by <c>PreviewShots -previewAsphalt</c>.
    /// </summary>
    public class AsphaltContinuityTests
    {
        static float Flat(Utm33 p) => 100f;
        static readonly TileKey Key = new TileKey(TileKind.Coarse, 0, 0);

        static RoadSurfaceLine Line(Surface kind, params double[] en)
        {
            var l = new RoadSurfaceLine { Kind = kind };
            for (int i = 0; i + 1 < en.Length; i += 2) l.Points.Add(new Utm33(en[i], en[i + 1]));
            return l;
        }

        static List<RoadPolyline> Build(double gravelFrom, double gravelTo)
        {
            var w = new RoadWay { Id = 1 };
            w.Tags["highway"] = "residential";
            for (int n = 0; n <= 600; n += 50) w.Nodes.Add(new Utm33(500, n));
            var data = new RoadGraphData(); data.Ways.Add(w);
            var surfaces = new List<RoadSurfaceLine>
            {
                Line(Surface.Asphalt, 500, -10, 500, gravelFrom),
                Line(Surface.Gravel, 500, gravelFrom, 500, gravelTo),
                Line(Surface.Asphalt, 500, gravelTo, 500, 610),
            };
            return new RoadGraph().SetTile(Key, data, Flat, surfaces);
        }

        [TestCase(10)]
        [TestCase(30)]
        [TestCase(45)]
        public void ShortGravelStretch_IsAbsorbed(double len)
        {
            var lines = Build(300, 300 + len);
            Assert.AreEqual(1, lines.FindAll(l => l.Id == 1).Count, $"a {len} m gravel stretch is a flicker: one run");
            Assert.IsTrue(lines[0].Paved, "the road stays asphalt");
        }

        [Test]
        public void LongGravelStretch_IsKept()
        {
            var lines = Build(300, 400).FindAll(l => l.Id == 1);
            Assert.AreEqual(3, lines.Count, "a real 100 m gravel stretch: tarmac, gravel, tarmac");
            Assert.IsTrue(lines[0].Paved); Assert.IsFalse(lines[1].Paved); Assert.IsTrue(lines[2].Paved);
        }
    }
}
