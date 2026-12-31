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
    /// <summary>The roundabout at Schweigaards gate, Oslo (59.91196, 10.75609): a ring of 21 m in eight ways with six arms. No asphalt lies across its island.</summary>
    public class RoundaboutMeshTests
    {
        static readonly TileKey Key = new TileKey(TileKind.Coarse, 0, 0);

        static RoadWay Way(long id, string kind, bool ring, float width, params double[] en)
        {
            var w = new RoadWay { Id = id }; w.Tags["highway"] = kind; w.Tags["surface"] = "asphalt"; w.Tags["maxspeed"] = "50"; w.Tags["oneway"] = "yes"; w.Tags["width"] = width.ToString(System.Globalization.CultureInfo.InvariantCulture);
            if (ring) w.Tags["junction"] = "roundabout";
            for (int i = 0; i + 1 < en.Length; i += 2) w.Nodes.Add(new Utm33(500 + en[i], 500 + en[i + 1])); return w;
        }

        static RoadGraphData Oslo()
        {
            var d = new RoadGraphData();
            d.Ways.Add(Way(1, "secondary", true, 7.5f, -15.3, -7.1, -17.5, -11.6, -17.0, -17.7));
            d.Ways.Add(Way(2, "secondary", true, 7.5f, -17.0, -17.7, -14.2, -21.9, -9.9, -24.3, -4.1, -24.4));
            d.Ways.Add(Way(3, "secondary", true, 7.5f, -4.1, -24.4, 0.3, -22.0, 3.2, -17.9, 3.8, -11.9));
            d.Ways.Add(Way(4, "secondary", true, 9.25f, 3.8, -11.9, 1.4, -6.8));
            d.Ways.Add(Way(5, "secondary", true, 8.25f, 1.4, -6.8, -0.2, -5.3));
            d.Ways.Add(Way(6, "secondary", true, 8.25f, -0.2, -5.3, -4.7, -3.2, -7.3, -3.0));
            d.Ways.Add(Way(7, "secondary", true, 8.25f, -7.3, -3.0, -8.2, -3.1));
            d.Ways.Add(Way(8, "secondary", true, 8.25f, -8.2, -3.1, -12.8, -4.8, -15.3, -7.1));
            d.Ways.Add(Way(11, "secondary", false, 8.75f, -15.3, -7.1, -29.7, -2.7, -60, 7));
            d.Ways.Add(Way(12, "secondary", false, 8.75f, -60, 0, -27.6, -13.0, -17.0, -17.7));
            d.Ways.Add(Way(13, "secondary", false, 7f, -4.1, -24.4, 10.0, -29.3, 40, -40));
            d.Ways.Add(Way(14, "secondary", false, 10.5f, 40, -40, 18.5, -24.0, 3.8, -11.9));
            d.Ways.Add(Way(15, "residential", false, 5.25f, 1.4, -6.8, 5.1, 8.6, 7.4, 16.1, 12, 40));
            d.Ways.Add(Way(16, "residential", false, 2.5f, 1.1, 40, 1.1, 18.2, -7.3, -3.0));
            return d;
        }

        /// <summary>Square metres of the mesh, seen from above, within <paramref name="r"/> m of a point.</summary>
        static float Inside(Mesh mesh, double2 c, float r, out string which)
        {
            var v = mesh.vertices; var uv1 = new List<Vector4>(); mesh.GetUVs(1, uv1); float sum = 0; var by = new SortedDictionary<string, float>();
            for (int sub = 0; sub < mesh.subMeshCount; sub++)
            {
                var t = mesh.GetTriangles(sub);
                for (int i = 0; i < t.Length; i += 3)
                {
                    float2 a = new float2(v[t[i]].x, v[t[i]].z), b = new float2(v[t[i + 1]].x, v[t[i + 1]].z), d = new float2(v[t[i + 2]].x, v[t[i + 2]].z), m = (float2)c; float area = math.abs((b.x - a.x) * (d.y - a.y) - (b.y - a.y) * (d.x - a.x)) / 2; if (area < 1e-4f) continue;
                    int hit = 0; for (int p = 0; p < 10; p++) for (int q = 0; q < 10 - p; q++) if (math.distance(a + (b - a) * ((p + 0.33f) / 10) + (d - a) * ((q + 0.33f) / 10), m) < r) hit++;
                    if (hit == 0) continue; float s = area * hit / 55f; sum += s;
                    string k = t[i] < RibbonMesh.LastRunVerts ? "run" : t[i] < RibbonMesh.LastRunVerts + RibbonMesh.LastJunctionVerts ? "junction" : "union or area"; by.TryGetValue(k, out float was); by[k] = was + s;
                }
            }
            which = ""; foreach (var kv in by) which += $"{kv.Key} {kv.Value:0.0} m2; "; return sum;
        }

        [Test]
        public void NoAsphaltAcrossTheIsland()
        {
            var lines = new RoadGraph().SetTile(Key, Oslo(), p => 100f); var c = new double2(500 - 6.9, 500 - 13.7) - new double2(Key.Origin.E, Key.Origin.N); var said = new List<string>();
            foreach (var l in lines) said.Add($"way {l.Id} ring {l.Roundabout} half {l.Lanes.Half}");
            foreach (var j in RoadJunctions.Find(lines, null)) said.Add($"node {j.P.x - 500:0.0},{j.P.y - 500:0.0} {j.Kind} {j.Reason} arms {j.Arms.Count} through {j.Arms.FindAll(a => a.Through).Count}");
            bool u = RibbonMesh.UnionJunctions, k = RibbonMesh.KeepThrough, t = RibbonMesh.ThinStations, e = RibbonMesh.CloseEnds; float normal = 0;
            try
            {
                for (int off = 0; off < 5; off++)
                {
                    RibbonMesh.UnionJunctions = u && off != 1; RibbonMesh.KeepThrough = k && off != 2; RibbonMesh.ThinStations = t && off != 3; RibbonMesh.CloseEnds = e && off != 4;
                    var mesh = RibbonMesh.Build(lines, Key.Origin); try { float s = Inside(mesh, c, 4.5f, out var which); if (off == 0) normal = s; said.Add($"{(off == 0 ? "as it is" : off == 1 ? "no unions" : off == 2 ? "no through shape" : off == 3 ? "no thinning" : "no ends")}: {s:0.0} m2 in the island: {which}"); } finally { Object.DestroyImmediate(mesh); }
                }
            }
            finally { RibbonMesh.UnionJunctions = u; RibbonMesh.KeepThrough = k; RibbonMesh.ThinStations = t; RibbonMesh.CloseEnds = e; }
            Assert.Less(normal, 0.5f, string.Join("\n", said));
        }
    }
}
