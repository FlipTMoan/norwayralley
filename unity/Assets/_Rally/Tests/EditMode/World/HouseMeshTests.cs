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
    /// footprint with small notches gets a pitched roof (it was flat), an L-shaped one keeps its outline, and the door sits
    /// on a wall clear of its corners.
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
        public void AnLShapedHouseKeepsItsOutline()
        {
            var set = Build(3, LShape);
            Assert.AreEqual(6, set.Rings[0].Length);
            float eaves = HouseStyles.EavesFor(set.Styles[0]);
            Assert.AreEqual(10f + eaves + 0.3f, Top(set.Mesh), 0.01f, "flat roof with its lip");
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
