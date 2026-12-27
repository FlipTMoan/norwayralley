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

        /// <summary>One straight road along N = <see cref="RoadN"/> across the tile (what <see cref="Buildings.Build"/> asks of the roads).</summary>
        sealed class LineRoad : IRoadQuery
        {
            public const double RoadN = 1024;
            public int Version => 0;
            public bool Nearest(Utm33 p, double limit, out RoadHit hit)
            {
                double d = math.abs(p.N - RoadN);
                hit = new RoadHit { Distance = d, Point = new double2(p.E, RoadN), Tangent = new double2(1, 0) };
                return d <= limit;
            }
            public bool Nearest(Utm33 p, double limit, RoadLayer layer, out RoadHit hit) => Nearest(p, limit, out hit);
            public bool AnyNear(Utm33 p, double limit) => math.abs(p.N - RoadN) <= limit;
            public int BridgeSegmentCount => 0;
            public int TunnelSegmentCount => 0;
            public void TunnelSegmentsNear(Utm33 p, double radius, List<TunnelPiece> output) { }
            public void CollectCarveSegments(Bounds25833 b, Utm33 origin, List<CarveSegment> output) { }
            public void PointsNear(Utm33 p, double radius, List<Utm33> output) { }
            public double CellSize => 48;
        }

        /// <summary>
        /// A town tile: <paramref name="count"/> houses of 10 × 8 m (ids from 1, OSM order) on a square grid <paramref name="pitch"/> m
        /// apart over coarse tile (0, 0), none within 8 m of <see cref="LineRoad"/>. Fana holds 3 128 buildings a tile, Lillehammer 2 584.
        /// </summary>
        static Features Town(int count, float pitch)
        {
            var f = new Features();
            int perRow = (int)(TileScheduler.CoarseSize / pitch);
            for (int k = 0; k < count; k++)
            {
                double e = pitch * (k % perRow + 0.5), n = pitch * (k / perRow + 0.5);
                if (math.abs(n - LineRoad.RoadN) < 9) n += 9 * math.sign(n - LineRoad.RoadN + 0.1);
                var b = new Building { Id = k + 1 };
                foreach (var d in new[] { new double2(-5, -4), new double2(5, -4), new double2(5, 4), new double2(-5, 4) }) b.Polygon.Add(new Utm33(e + d.x, n + d.y));
                f.Buildings.Add(b);
            }
            return f;
        }

        /// <summary>A MeshCollider on the mesh, as <see cref="Buildings.CreateTileObject"/> adds it (the bake happens here).</summary>
        static void Bake(Mesh m)
        {
            var go = new GameObject("bake");
            go.AddComponent<MeshCollider>().sharedMesh = m;
            Object.DestroyImmediate(go);
        }

        static int Solid(BuildingSet set) { int n = 0; foreach (var m in set.ColliderMeshes) n += m.vertexCount; return n; }
        static int SolidTriangles(BuildingSet set) { int n = 0; foreach (var m in set.ColliderMeshes) n += m.triangles.Length / 3; return n; }

        [Test]
        public void CollidersSitOnAChildWithoutTheDrawnMesh()
        {
            // A MeshCollider added next to a MeshFilter first takes that mesh; in a player the drawn mesh is no longer readable
            // ("CollisionMeshData couldn't be created ... Mesh name "Buildings"", once per collider square: browser check 2026-12-09).
            FloatingOrigin.Set(new Utm33(0, 0));
            var set = Buildings.Build(Town(400, 34f), new TileKey(TileKind.Coarse, 0, 0), _ => 10f, _ => 0f, null);
            var parent = new GameObject("tile");
            try
            {
                var go = Buildings.CreateTileObject(set, null, parent.transform, float3.zero);
                Assert.Greater(set.ColliderMeshes.Count, 0);
                Assert.IsEmpty(go.GetComponents<MeshCollider>(), "no collider next to the drawn mesh's MeshFilter");
                // (the flagpoles' thin prisms hang under the houses too, on layer Props: World/Flagpoles)
                var colliders = System.Array.FindAll(go.GetComponentsInChildren<MeshCollider>(), c => c.sharedMesh != set.PoleCollider);
                Assert.AreEqual(set.ColliderMeshes.Count, colliders.Length);
                foreach (var c in colliders)
                {
                    Assert.IsNull(c.GetComponent<MeshFilter>());
                    Assert.AreNotSame(set.Mesh, c.sharedMesh);
                    Assert.AreEqual(RallyLayers.Buildings, c.gameObject.layer);
                }
            }
            finally { Object.DestroyImmediate(parent); set.DestroyMeshes(); }
        }

        [Test]
        public void ATownTileKeepsEveryHouse()
        {
            // plan_20261209_houses_trees H1: 220 a tile (by OSM id) showed 7–12 % of a town's houses.
            FloatingOrigin.Set(new Utm33(0, 0));
            var town = Town(3200, 34f);
            var key = new TileKey(TileKind.Coarse, 0, 0);
            var sw = System.Diagnostics.Stopwatch.StartNew();
            var set = Buildings.Build(town, key, _ => 10f, _ => 0f, new LineRoad());
            double buildMs = sw.Elapsed.TotalMilliseconds;
            Assert.AreEqual(3200, set.Count, "every house in the tile");
            double colliderMs = 0, worstBakeMs = 0;
            foreach (var m in set.ColliderMeshes) { sw.Restart(); Bake(m); colliderMs += sw.Elapsed.TotalMilliseconds; worstBakeMs = math.max(worstBakeMs, sw.Elapsed.TotalMilliseconds); }
            var all = Buildings.Build(town, key, _ => 10f, _ => 0f, null);   // every house in the colliders (no roads given)
            double allMs = 0, worstAllMs = 0;
            foreach (var m in all.ColliderMeshes) { sw.Restart(); Bake(m); allMs += sw.Elapsed.TotalMilliseconds; worstAllMs = math.max(worstAllMs, sw.Elapsed.TotalMilliseconds); }
            long vertexBytes = (long)set.Mesh.vertexCount * set.Mesh.GetVertexBufferStride(0);
            Debug.Log($"HouseMeshTests: 3 200 houses: build {buildMs:F0} ms, {set.Mesh.vertexCount} vertices ({vertexBytes / 1e6:F1} MB, {set.Mesh.GetVertexBufferStride(0)} B each), {set.Mesh.triangles.Length / 3} triangles; " +
                      $"colliders {Solid(set)} vertices in {set.ColliderMeshes.Count}, bake {colliderMs:F0} ms (all houses: {all.ColliderMeshes.Count} colliders, bake {allMs:F0} ms, the longest {worstAllMs:F1} ms)");
            Assert.Less(vertexBytes, 8_000_000, "house vertex data of a town tile under 8 MB (plan §1.4)");
            int chimneys = 0; foreach (var st in all.Styles) if (st.Has(HouseStyle.Chimney)) chimneys++;
            Assert.AreEqual(3200 * 14, SolidTriangles(all), "without roads every house's body is solid: 14 triangles a box with a gable roof (the overhang's underside and chimneys are drawn only)");
            Assert.Less(Solid(all), (all.Mesh.vertexCount - 20 * chimneys) / 2, "a corner of the collider is one vertex, not one per face");
            Assert.LessOrEqual(all.ColliderMeshes.Count, 16, "one collider per 512 m square");
            // The colliders hold just the houses within 60 m of the road: 2 rows of 34 m either side, 4 of 54.
            float share = SolidTriangles(set) / (float)SolidTriangles(all);
            Assert.That(share, Is.InRange(0.04f, 0.15f), "collider share of the triangles");
            foreach (var m in set.ColliderMeshes)
                foreach (var v in m.vertices) Assert.Less(math.abs(v.z - LineRoad.RoadN), Buildings.ColliderNearRoadM + 6f, "collider houses lie near the road");
            // In steps (TileWorld yields a frame between them): the same houses, no step much over its budget.
            BuildingSet stepped = null;
            var steps = Buildings.BuildSteps(town, key, _ => 10f, _ => 0f, new LineRoad(), x => stepped = x, 4);
            int n = 0; double worst = 0;
            for (bool more = true; more; n++)
            {
                sw.Restart();
                more = steps.MoveNext();
                worst = math.max(worst, sw.Elapsed.TotalMilliseconds);
            }
            Debug.Log($"HouseMeshTests: 3 200 houses in {n} steps of ≤ 4 ms, the longest {worst:F1} ms (the last makes the mesh)");
            Assert.Greater(n, 3, "built over several frames");
            Assert.AreEqual(set.Count, stepped.Count);
            Assert.AreEqual(set.Mesh.vertexCount, stepped.Mesh.vertexCount);
            all.DestroyMeshes(); set.DestroyMeshes(); stepped.DestroyMeshes();
        }

        [Test]
        public void PastTheCapTheHousesNearTheRoadStay()
        {
            FloatingOrigin.Set(new Utm33(0, 0));
            var town = Town(5300, 28f);
            var set = Buildings.Build(town, new TileKey(TileKind.Coarse, 0, 0), _ => 10f, _ => 0f, new LineRoad());
            int nearTown = 0;
            foreach (var b in town.Buildings) if (math.abs(b.Polygon[0].N + 4 - LineRoad.RoadN) <= Buildings.KeepNearRoadM) nearTown++;
            int nearKept = 0;
            foreach (var box in set.Boxes) if (math.abs(box.Centre.y - LineRoad.RoadN) <= Buildings.KeepNearRoadM) nearKept++;
            Assert.AreEqual(Buildings.MaxPerTile, set.Count, "capped");
            Assert.AreEqual(nearTown, nearKept, "every house within 150 m of the road kept");
            set.DestroyMeshes();
        }
    }
}
