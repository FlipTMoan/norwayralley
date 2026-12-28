using System.Collections.Generic;
using NUnit.Framework;
using Rally.Core;
using Rally.Geo;
using Rally.Roads;
using Rally.World;
using Unity.Mathematics;
using UnityEngine;

namespace Rally.Tests.World
{
    /// <summary>A far tile's roads on phones (FarRoadMesh): where the full surface lies, facing up, and much smaller.</summary>
    public class FarRoadMeshTests
    {
        static readonly TileKey Key = new TileKey(TileKind.Coarse, 0, 0);

        [Test]
        public void TheStripsLieOnTheRoads_AndAreMuchSmaller()
        {
            var d = new RoadGraphData(); long id = 1;
            void Way(string kind, System.Func<double, Utm33> at, string surface = "asphalt") { var w = new RoadWay { Id = id++, Nodes = new List<Utm33>() }; for (int i = 0; i <= 40; i++) w.Nodes.Add(at(i / 40.0)); w.Tags["highway"] = kind; w.Tags["surface"] = surface; d.Ways.Add(w); }
            Way("secondary", t => new Utm33(100 + 1800 * t, 600 + 120 * math.sin(t * 9))); Way("residential", t => new Utm33(1000, 100 + 1700 * t)); Way("track", t => new Utm33(300 + 40 * math.sin(t * 6), 100 + 1500 * t), "gravel");
            Way("secondary", t => new Utm33(1500 + 1500 * t, 1500));   // out of the tile
            var g = new RoadGraph(); var lines = g.SetTile(Key, d, p => (float)(120 + 20 * math.sin(p.E / 200)));
            Mesh far = null; for (var e = FarRoadMesh.BuildSteps(lines, Key.Origin, Key.Bounds, m => far = m); e.MoveNext();) { }
            var full = RibbonMesh.Build(lines, Key.Origin, Key.Bounds);
            Assert.IsNotNull(far); Assert.AreEqual(2, far.subMeshCount); Assert.Greater(far.GetIndexCount(0), 0); Assert.Greater(far.GetIndexCount(1), 0, "the gravel track");
            Assert.AreEqual(RoadVertex.Stride, far.GetVertexBufferStride(0), "Rally/Road reads the packed vertex, in the far strips too");
            foreach (var u in RoadVertex.UVs(far, 0)) Assert.IsTrue(u.x == 0 || u.x == 1, "from edge to edge");
            foreach (var u in RoadVertex.UVs(far, 2)) Assert.AreEqual(RibbonMesh.NoMouth, u.x, 0.06f, "no mouth");
            Assert.Less(far.vertexCount * 8, full.vertexCount, "an eighth of the full surface at most");
            var v = far.vertices; var t3 = far.triangles;
            foreach (var p in v)
            {
                Assert.IsTrue(g.Nearest(new Utm33(Key.Origin.E + p.x, Key.Origin.N + p.z), 12, RoadLayer.Ground, out var h), $"no road at {p}");
                Assert.LessOrEqual(h.Distance, h.Half + 0.3, $"outside its road at {p}"); Assert.AreEqual(h.RoadY, p.y, 0.4f, $"off its height at {p}");
            }
            for (int i = 0; i < t3.Length; i += 3) Assert.Greater(Vector3.Cross(v[t3[i + 1]] - v[t3[i]], v[t3[i + 2]] - v[t3[i]]).y, 0, "faces up");
            Assert.Less(far.bounds.max.x, Key.SizeM + 70, "the neighbour draws what is in the neighbour");
            Object.DestroyImmediate(far); Object.DestroyImmediate(full);
        }
    }
}
