using NUnit.Framework;
using Rally.Core;
using Rally.Geo;
using Rally.Roads;
using Rally.World;
using Unity.Mathematics;
using UnityEngine;

namespace Rally.Tests.World
{
    /// <summary>The packed road vertex (Roads/RoadVertex): every value comes back within its stated error, and the exact ones exactly.</summary>
    public class RoadVertexTests
    {
        static void Trip(float3 n, float2 uv, float2 uv1, float2 uv2, float2 uv3, out float3 n2, out float2 a, out float2 b, out float2 c, out float2 d)
        {
            var v = RoadVertex.Pack(new float3(1234.567f, 89.0123f, -987.654f), n, uv, uv1, uv2, uv3);
            Assert.AreEqual(1234.567f, v.Pos.x); Assert.AreEqual(89.0123f, v.Pos.y); Assert.AreEqual(-987.654f, v.Pos.z);
            v.Unpack(out n2, out a, out b, out c, out d);
        }

        [Test]
        public void ThirtyTwoBytes()
        {
            Assert.AreEqual(RoadVertex.Stride, System.Runtime.InteropServices.Marshal.SizeOf<RoadVertex>());
        }

        [Test]
        public void EveryMarkingCodeWithEveryHalfWidth()
        {
            for (int code = 0; code <= RoadVertex.CodeMost; code++)
                for (float half = 1f; half < 15.9f; half += 0.37f)
                {
                    Trip(new float3(0, 1, 0), 0, new float2(half + 16 * code, 0), 0, 0, out _, out _, out var b, out _, out _);
                    int back = (int)math.floor(b.x / 16 + 1e-4f);
                    Assert.AreEqual(code, back); Assert.AreEqual(half, b.x - 16 * back, RoadVertex.HalfErr + 0.002f, "the float's own step at 32,000 is 2 mm");
                }
            Trip(new float3(0, 1, 0), 0, new float2(3, 0), 0, 0, out _, out _, out var two, out _, out _);
            Assert.AreEqual(3f, two.x, "two lanes from 3 m: exact");
        }

        [Test]
        public void AlongTheRoadIsExact()
        {
            foreach (float v in new[] { 0f, 0.375f, 250.123f, 12345.678f, 60001.5f })
            {
                Trip(new float3(0, 1, 0), new float2(0.5f, v), 0, 0, 0, out _, out var a, out _, out _, out _);
                Assert.AreEqual(v, a.y); Assert.AreEqual(0.5f, a.x);
            }
            foreach (float u in new[] { -1f, 0f, 1f, 2f }) { Trip(new float3(0, 1, 0), new float2(u, 0), 0, 0, 0, out _, out var a, out _, out _, out _); Assert.AreEqual(u, a.x); }
        }

        [Test]
        public void MouthsKeepTheirModeAndEnd()
        {
            for (int mode = 0; mode <= 5; mode++)
                foreach (float m in new[] { -99f, -60f, -1.05f, -1f, -0.64f, 0f, 0.3333f, 0.999f, 1f, 1.05f, 60f, 99f })
                {
                    Trip(new float3(0, 1, 0), 0, new float2(3, 0), new float2(m + 200 * mode, 99), 0, out _, out _, out _, out var c, out _);
                    Assert.AreEqual(mode, (int)math.round(c.x / 200)); Assert.AreEqual(m, c.x - 200 * mode, (math.abs(m) <= 1.25f ? RoadVertex.MouthErr : RoadVertex.MouthFarErr) + 1e-4f);
                    Assert.AreEqual(math.abs(m) < 1, math.abs(c.x - 200 * mode) < 1, $"inside a mouth or not: {m}");
                    Assert.AreEqual(99, c.y, RoadVertex.MouthFarErr + 1e-4f);
                }
        }

        [Test]
        public void JunctionPiecesInMetres()
        {
            foreach (float g in new[] { -99f, -40.3f, -15.999f, -0.123f, 0f, 0.6f, 3.21f, 16f, 16.01f, 120.7f, 260f })
            {
                Trip(new float3(0, 1, 0), new float2(g, 0), new float2(3.5f + 16 * 9, -1), new float2(g, -g), new float2(7, 9), out _, out var a, out var b, out var c, out var d);
                float err = (math.abs(g) <= 16 ? RoadVertex.NearErr : RoadVertex.FarErr) + 1e-5f;
                Assert.AreEqual(g, a.x, err); Assert.AreEqual(g, c.x, err); Assert.AreEqual(-g, c.y, err);
                Assert.AreEqual(-1, b.y); Assert.AreEqual(3.5f + 16 * 9, b.x); Assert.AreEqual(7, d.x); Assert.AreEqual(9, d.y);
            }
        }

        [Test]
        public void TunnelLightLayerAndCover()
        {
            for (float i = 0; i <= 0.9f; i += 0.0007f)
            {
                Trip(new float3(0, 1, 0), 0, new float2(4, i), 0, 0, out _, out _, out var b, out _, out _);
                Assert.AreEqual(i, b.y, RoadVertex.InsideErr); Assert.AreEqual(i > 0, b.y > 0.002f);
            }
            for (int layer = 0; layer <= RoadVertex.LayerMost; layer++) { Trip(new float3(0, 1, 0), 0, 3, 0, new float2(layer, 0), out _, out _, out _, out _, out var d); Assert.AreEqual(layer, d.x); Assert.AreEqual(0, d.y); }
            for (float c = -2; c <= 2; c += 0.0013f)
            {
                Trip(new float3(0, 1, 0), 0, 3, 0, new float2(0, c), out _, out _, out _, out _, out var d);
                Assert.AreEqual(c, d.y, RoadVertex.CoverErr + 1e-5f); Assert.AreEqual(c > 0, d.y > 0, "the same side of the other road's edge");
            }
            foreach (int tag in new[] { 7, 8, 9 }) { Trip(new float3(0, 1, 0), 0, 3, 0, new float2(0, tag), out _, out _, out _, out _, out var d); Assert.AreEqual(tag, d.y); }
        }

        [Test]
        public void NormalsWithinTwoHundredthsOfADegree()
        {
            var rnd = new Unity.Mathematics.Random(7);
            for (int k = 0; k < 2000; k++)
            {
                var n = math.normalize(new float3(rnd.NextFloat(-1, 1), rnd.NextFloat(0.2f, 1), rnd.NextFloat(-1, 1)));
                Trip(n, 0, 3, 0, 0, out var back, out _, out _, out _, out _);
                Assert.Less(math.degrees(2 * math.asin(math.distance(n, back) / 2)), 0.02f);
            }
        }

        /// <summary>The normals RibbonMesh computes are the ones Mesh.RecalculateNormals gave (a junction on a 10 % slope), within half a degree.</summary>
        [Test]
        public void NormalsAsUnitysOwn()
        {
            var key = new TileKey(TileKind.Coarse, 0, 0);
            var mesh = RibbonMesh.Build(new RoadGraph().SetTile(key, RoadJunctionTests.Tee(true, 65), p => 100f + (float)(p.E - key.Origin.E) * 0.1f), key.Origin); var plain = new Mesh { indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            try
            {
                Assert.AreEqual(RoadVertex.Stride, mesh.GetVertexBufferStride(0));
                plain.vertices = mesh.vertices; plain.triangles = mesh.triangles; plain.RecalculateNormals();
                var a = RoadVertex.Normals(mesh); var b = plain.normals; float worst = 0; int sloped = 0;
                for (int i = 0; i < a.Length; i++)
                {
                    if (a[i].y > 0.99999f) continue;   // a merged part: up
                    sloped++; if (b[i] != Vector3.zero) worst = Mathf.Max(worst, Vector3.Angle(a[i], b[i]));
                }
                Assert.Greater(sloped, 20); Assert.Less(worst, 0.5f);
            }
            finally { Object.DestroyImmediate(mesh); Object.DestroyImmediate(plain); }
        }
    }
}
