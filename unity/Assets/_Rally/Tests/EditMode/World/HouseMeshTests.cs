using System.Collections.Generic;
using NUnit.Framework;
using Rally.Core;
using Rally.Geo;
using Rally.World;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;

namespace Rally.Tests.World
{
    /// <summary>
    /// Norwegian houses phase 2 (plan_20261202_norwegian_houses): the house mesh carries Rally/House's UVs, a near-rectangular
    /// footprint with small notches gets a pitched roof (it was flat), an L or T keeps its walls under cross gables, and the
    /// door sits on a wall clear of its corners.
    /// </summary>
    public class HouseMeshTests
    {
        static BuildingSet Build(long id, params double2[] ring)
        {
            FloatingOrigin.Set(new Utm33(0, 0));
            var f = new Features();
            var b = new Building { Id = id };
            foreach (var p in ring) b.Polygon.Add(new Utm33(p.x, p.y));
            f.Buildings.Add(b);
            return Buildings.Build(f, new TileKey(TileKind.Coarse, 0, 0), _ => 10f, _ => 0f, null);
        }

        // 12 × 8 m with a 1 × 0.5 m notch: eight corners, 99 % of its box.
        static readonly double2[] Notched = { new double2(100, 100), new double2(112, 100), new double2(112, 108), new double2(106, 108), new double2(106, 107.5), new double2(105, 107.5), new double2(105, 108), new double2(100, 108) };
        // An L: 14 × 10 m with a 7 × 5 m bite, 75 % of its box.
        static readonly double2[] LShape = { new double2(100, 100), new double2(114, 100), new double2(114, 105), new double2(107, 105), new double2(107, 110), new double2(100, 110) };

        static float Top(Mesh m) { float y = float.MinValue; foreach (var v in m.vertices) y = math.max(y, v.y); return y; }

        [Test]
        public void ANotchedHouseGetsAPitchedRoof()
        {
            for (long id = 1; id <= 20; id++)
            {
                var set = Build(id, Notched);
                Assert.AreEqual(1, set.Count);
                Assert.AreNotEqual(RoofShape.Flat, set.Styles[0].Shape, "detached houses are never flat in the tables");
                float eaves = HouseStyles.EavesFor(set.Styles[0]);
                Assert.Greater(Top(set.Mesh), 10f + eaves + 0.5f, $"id {id}: a ridge over the eaves");
                Assert.AreEqual(4, set.Rings[0].Length, "built as its oriented box");
            }
        }

        [Test]
        public void AnLShapedHouseKeepsItsOutlineUnderCrossGables()
        {
            // Owner 2026-12-03: "most roofs should not be horizontal in Norway, only modern buildings and offices".
            var set = Build(3, LShape);
            Assert.AreEqual(6, set.Rings[0].Length, "the walls follow the L");
            float eaves = HouseStyles.EavesFor(set.Styles[0]);
            Assert.Greater(Top(set.Mesh), 10f + eaves + 0.5f, "pitched, not flat");
        }

        static List<Buildings.RoofPart> Parts(params double2[] ring)
        {
            var r = new List<float2>(); foreach (var p in ring) r.Add((float2)p);
            if (Geometry2D.SignedArea2(r) < 0) r.Reverse();
            var c = Geometry2D.Centroid(r);
            var parts = new List<Buildings.RoofPart>();
            Buildings.RoofParts(r, c, new float2(1, 0), new float2(0, 1), math.abs(Geometry2D.SignedArea2(r)) * 0.5f, parts, new List<float2>(), new List<float>(), new List<float>());
            return parts;
        }

        [Test]
        public void FootprintsSplitIntoGables()
        {
            Assert.AreEqual(2, Parts(LShape).Count, "an L is two gables");
            var t = Parts(new double2(0, 0), new double2(20, 0), new double2(20, 6), new double2(13, 6), new double2(13, 14), new double2(7, 14), new double2(7, 6), new double2(0, 6));
            Assert.That(t.Count, Is.InRange(2, 3), "a T is two or three gables");
            foreach (var part in Parts(LShape))
                Assert.GreaterOrEqual(math.distance(part.P0, part.P1) + 1e-3f, math.distance(part.P1, part.P2), "each ridge runs along its part's longer side");
            // A round tower (16 corners) is no set of rectangles: flat.
            var round = new double2[16];
            for (int i = 0; i < 16; i++) round[i] = new double2(math.cos(i * math.PI / 8) * 8, math.sin(i * math.PI / 8) * 8);
            Assert.AreEqual(0, Parts(round).Count);
        }

        [Test]
        public void TheMeshCarriesTheHouseShadersData()
        {
            var m = Build(5, Notched).Mesh;
            Assert.IsTrue(m.HasVertexAttribute(VertexAttribute.TexCoord0));
            Assert.IsTrue(m.HasVertexAttribute(VertexAttribute.TexCoord1));
            Assert.IsTrue(m.HasVertexAttribute(VertexAttribute.TexCoord2));
            var uv0 = new List<Vector2>(); var uv1 = new List<Vector4>(); var uv2 = new List<Vector4>();
            m.GetUVs(0, uv0); m.GetUVs(1, uv1); m.GetUVs(2, uv2);
            var n = m.normals;
            int doors = 0;
            for (int i = 0; i < n.Length; i++)
            {
                if (math.abs(n[i].y) > 0.01f) continue;   // walls only
                float len = uv2[i].z, door = uv2[i].w;
                Assert.That(uv0[i].x, Is.InRange(-0.01f, len + 0.02f), "u runs along the wall");
                Assert.AreEqual(0, (int)math.round(uv1[i].x) % 4, "wall mode");
                if (door >= 0) { doors++; Assert.That(door, Is.InRange(1.19f, len - 1.19f), "the door clears the corners"); }
            }
            Assert.Greater(doors, 0, "a house has a door");
        }
    }
}
