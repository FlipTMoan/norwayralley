using System.Collections.Generic;
using NUnit.Framework;
using Rally.Core;
using Rally.Geo;
using Rally.World;
using Unity.Mathematics;
using UnityEngine;

namespace Rally.Tests.World
{
    /// <summary>
    /// Houses that read as Norwegian wood (scenery plan Phase C, plan_20261212_houses): the roof overhangs the walls in its own plane,
    /// its underside is drawn by the same corners wound the other way, older houses get a chimney, and none of it reaches the
    /// collider, which stays the house's footprint. The face code carries the weathering and pane layout without disturbing the
    /// Christmas variant.
    /// </summary>
    public class HouseDetailTests
    {
        // A 12 × 8 m box: ridge along x (E), eaves on the south (N = 100) and north (N = 108) walls.
        static readonly double2[] Box = { new double2(100, 100), new double2(112, 100), new double2(112, 108), new double2(100, 108) };
        const float Ground = 10f;

        static BuildingSet Build(long id)
        {
            FloatingOrigin.Set(new Utm33(0, 0));
            var f = new Features();
            var b = new Building { Id = id };
            foreach (var p in Box) b.Polygon.Add(new Utm33(p.x, p.y));
            f.Buildings.Add(b);
            return Buildings.Build(f, new TileKey(TileKind.Coarse, 0, 0), _ => Ground, _ => 0f, null);
        }

        static float Code(Vector4 uv1) => math.round(uv1.x);
        static int Mode(Vector4 uv1) => (int)Code(uv1) % 4;

        static (float rise, float tan) Roof(in HouseStyle s)
        {
            float rise = math.clamp(4f * math.tan(math.radians(s.PitchDeg)), 0.3f, 8f);   // half the 8 m span
            return (rise, rise / 4f);
        }

        [Test]
        public void TheRoofOverhangsTheWallsInItsOwnPlane()
        {
            for (long id = 1; id <= 12; id++)
            {
                var set = Build(id);
                var st = set.Styles[0];
                float over = HouseStyles.OverhangM(st, id);
                Assert.That(over, Is.InRange(0.4f, 0.65f), "a detached house's eaves stand out 0.4–0.65 m");
                var (rise, tan) = Roof(st);
                float eavesY = Ground + HouseStyles.EavesFor(st);
                var m = set.Mesh; var pos = m.vertices; var uv1 = new List<Vector4>(); set.Faces.Read(m, uv1, null);
                float minX = float.MaxValue, maxX = float.MinValue, minZ = float.MaxValue, maxZ = float.MinValue, low = float.MaxValue;
                for (int i = 0; i < pos.Length; i++)
                {
                    if (Mode(uv1[i]) != 1) continue;
                    minX = math.min(minX, pos[i].x); maxX = math.max(maxX, pos[i].x); minZ = math.min(minZ, pos[i].z); maxZ = math.max(maxZ, pos[i].z);
                    low = math.min(low, pos[i].y);
                }
                Assert.AreEqual(100f - over, minZ, 1e-3f, $"id {id}: the south eaves {over:F2} m out");
                Assert.AreEqual(108f + over, maxZ, 1e-3f, "the north eaves");
                Assert.AreEqual(100f - over, minX, 1e-3f, "the west verge");
                Assert.AreEqual(112f + over, maxX, 1e-3f, "the east verge");
                Assert.AreEqual(eavesY - over * tan, low, 2e-3f, "the eaves' edge lies in the roof plane, over × tanθ below the eaves");
            }
        }

        [Test]
        public void TheOverhangsUndersideFacesDown()
        {
            var set = Build(5);
            var m = set.Mesh; var pos = m.vertices; var tris = m.triangles; var uv1 = new List<Vector4>(); set.Faces.Read(m, uv1, null);
            int up = 0, down = 0;
            for (int t = 0; t < tris.Length; t += 3)
            {
                if (Mode(uv1[tris[t]]) != 1) continue;
                var n = Vector3.Cross(pos[tris[t + 1]] - pos[tris[t]], pos[tris[t + 2]] - pos[tris[t]]);
                if (n.y > 0) up++; else down++;
            }
            Assert.AreEqual(4, up, "two slopes, two triangles each");
            Assert.AreEqual(4, down, "and the same triangles wound the other way (the soffit)");
        }

        [Test]
        public void TheColliderKeepsTheFootprint()
        {
            for (long id = 1; id <= 30; id++)
            {
                var set = Build(id);
                Assert.AreEqual(1, set.ColliderMeshes.Count);
                var st = set.Styles[0];
                var (rise, _) = Roof(st);
                float ridge = Ground + HouseStyles.EavesFor(st) + rise;
                var col = set.ColliderMeshes[0];
                foreach (var p in col.vertices)
                {
                    Assert.That(p.x, Is.InRange(100f - 1e-3f, 112f + 1e-3f), $"id {id}: collider inside the footprint (x)");
                    Assert.That(p.z, Is.InRange(100f - 1e-3f, 108f + 1e-3f), $"id {id}: collider inside the footprint (z)");
                    Assert.LessOrEqual(p.y, ridge + 1e-3f, "no chimney in the collider");
                }
                Assert.AreEqual(10, col.vertexCount, "four corners at the foot, four at the eaves, two ridge ends: each once");
                Assert.AreEqual(3 * (4 * 2 + 2 * 2 + 2), col.triangles.Length, "no underside triangles in the collider");
            }
        }

        [Test]
        public void OlderHousesGetAChimneyOverTheRidge()
        {
            int with = 0, without = 0;
            for (long id = 1; id <= 80; id++)
            {
                var set = Build(id);
                var st = set.Styles[0];
                var (rise, _) = Roof(st);
                float ridge = Ground + HouseStyles.EavesFor(st) + rise;
                float top = float.MinValue; foreach (var p in set.Mesh.vertices) top = math.max(top, p.y);
                if (st.Has(HouseStyle.Chimney))
                {
                    with++;
                    Assert.AreNotEqual(HouseEra.From2000, st.Era, "chimneys on older houses");
                    Assert.AreEqual(50, set.Mesh.vertexCount, "the house's 30 vertices and the chimney's 20");
                    Assert.That(top - ridge, Is.InRange(0.6f - 1e-3f, 0.9f + 1e-3f), $"id {id}: 0.6–0.9 m over the ridge");
                }
                else
                {
                    without++;
                    Assert.AreEqual(30, set.Mesh.vertexCount, "no chimney: no new vertices (the overhang moves the roof's own corners)");
                    Assert.AreEqual(ridge, top, 1e-3f);
                }
            }
            Assert.Greater(with, 10); Assert.Greater(without, 30);
        }

        [Test]
        public void TheFaceCodeCarriesWeatheringAndPanesBesideTheChristmasVariant()
        {
            for (long id = 1; id <= 40; id++)
            {
                var set = Build(id);
                var st = set.Styles[0];
                var uv1 = new List<Vector4>(); set.Faces.Read(set.Mesh, uv1, null);
                int walls = 0;
                foreach (var p in uv1)
                {
                    int code = (int)Code(p);
                    int mode = code % 4;
                    if (mode == 1) Assert.AreEqual(HouseStyles.Weathering(st, id), code / 16384 % 4, "the roof's weathering");
                    if (mode != 0 || p.y == 0) continue;   // the chimney's sides are walls without trim
                    walls++;
                    Assert.AreEqual((int)st.Cladding, code / 4 % 8);
                    Assert.AreEqual((int)st.Window, code / 32 % 4);
                    Assert.AreEqual(ChristmasDecor.WindowVariant(id, st.Kind), code / 2048 % 8, "the Christmas variant reads as before");
                    Assert.AreEqual(HouseStyles.Weathering(st, id), code / 16384 % 4);
                    Assert.AreEqual(HouseStyles.PaneVariant(id), code / 65536 % 4);
                }
                Assert.Greater(walls, 0);
            }
        }

        [Test]
        public void WeatheringFollowsAge()
        {
            int Mean(HouseEra era)
            {
                int sum = 0;
                for (long id = 1; id <= 400; id++) sum += HouseStyles.Weathering(new HouseStyle { Kind = HouseKind.Detached, Era = era }, id);
                return sum;
            }
            Assert.Greater(Mean(HouseEra.Pre1950), Mean(HouseEra.From1950));
            Assert.Greater(Mean(HouseEra.From1980), Mean(HouseEra.From2000));
            for (long id = 1; id <= 400; id++)
            {
                Assert.That(HouseStyles.Weathering(new HouseStyle { Kind = HouseKind.Barn, Era = HouseEra.Pre1950 }, id), Is.InRange(0, 3));
                Assert.AreEqual(0f, HouseStyles.OverhangM(new HouseStyle { Shape = RoofShape.Flat }, id), "flat roofs have no overhang");
            }
        }
    }
}
