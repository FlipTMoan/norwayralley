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
    /// The Vigeland installation (World/VigelandPark, tasks/plan_20261217_vigeland.md): one point record over two coarse tiles, every
    /// element built once by the tile that holds it, within the vertex budget, faces wound outward, nothing solid on a road or a path.
    /// </summary>
    public class VigelandParkTests
    {
        static LandmarkSpec Park()
        {
            foreach (var s in LandmarkTable.All) if (s.Slug == "vigelandsparken") return s;
            Assert.Fail("no record");
            return null;
        }

        static TileKey Home => TileKey.At(TileKind.Coarse, new Utm33(Park().Anchor.x, Park().Anchor.y));
        static TileKey[] Tiles => new[] { new TileKey(TileKind.Coarse, Home.I - 1, Home.J), Home };

        /// <summary>A straight road through <see cref="P0"/> across the axis (through the fountain), half width 3.5 m.</summary>
        sealed class CrossRoad : IRoadQuery
        {
            public double2 P0, Dir;
            public int Version => 0;
            public bool Nearest(Utm33 p, double limit, out RoadHit hit)
            {
                var q = new double2(p.E, p.N) - P0;
                double along = math.dot(q, Dir), d = math.length(q - Dir * along);
                hit = new RoadHit { Distance = d, Point = P0 + Dir * along, Tangent = Dir, Half = 3.5f };
                return d <= limit;
            }
            public bool Nearest(Utm33 p, double limit, RoadLayer layer, out RoadHit hit) => Nearest(p, limit, out hit);
            public bool AnyNear(Utm33 p, double limit) => Nearest(p, limit, out _);
            public int BridgeSegmentCount => 0;
            public int TunnelSegmentCount => 0;
            public void TunnelSegmentsNear(Utm33 p, double radius, List<TunnelPiece> output) { }
            public void CollectCarveSegments(Bounds25833 b, Utm33 origin, List<CarveSegment> output) { }
            public void PointsNear(Utm33 p, double radius, List<Utm33> output) { }
            public double CellSize => 48;
        }

        static List<BuildingSet> BuildAll(IRoadQuery roads, out VigelandPark.Stats sum, out List<StaveChurchPiece> pieces)
        {
            FloatingOrigin.Set(new Utm33(0, 0));
            var sets = new List<BuildingSet>(); sum = new VigelandPark.Stats(); pieces = new List<StaveChurchPiece>();
            foreach (var key in Tiles)
            {
                var set = Buildings.Build(new Features(), key, _ => 10f, _ => 0f, roads);
                sets.Add(set);
                foreach (var p in set.Landmarks) if (p.Park != null) { pieces.Add(p); sum.Add(p.Park.Stats); }
            }
            return sets;
        }

        [Test]
        public void TheParkIsOnePointRecordReachingOverTwoTiles()
        {
            var s = Park();
            Assert.AreEqual(LandmarkShape.Park, s.Shape);
            var l = new List<LandmarkSpec>();
            foreach (var key in Tiles)
            {
                l.Clear(); Landmarks.PointsIn(new double2(key.Origin.E, key.Origin.N), key.SizeM, l);
                Assert.Contains(s, l, "both tiles the axis crosses build their part");
            }
            l.Clear(); var far = new TileKey(TileKind.Coarse, Home.I + 2, Home.J);
            Landmarks.PointsIn(new double2(far.Origin.E, far.Origin.N), far.SizeM, l);
            CollectionAssert.DoesNotContain(l, s);
            Assert.IsTrue(Landmarks.Hidden('w', 807787567), "the fountain's centre outline is not also a house");
            // The anchor is the owner's point (59.92497 N 10.70788 E), within 30 m of the gate's centre; the Monolith 582 m along the axis.
            Assert.Less(math.length(VigelandData.Gate), 30f);
            Assert.AreEqual(1f, math.length(VigelandData.Axis), 1e-4f);
            Assert.AreEqual(582f, math.dot(VigelandData.Monolith - VigelandData.Gate, VigelandData.Axis), 2f);
        }

        [Test]
        public void EveryElementIsBuiltOnceWithinTheBudget()
        {
            var sets = BuildAll(null, out var st, out var pieces);
            try
            {
                Debug.Log("vigeland test: " + st);
                Assert.AreEqual(2, pieces.Count, "a part on each tile");
                Assert.AreEqual(57 + 8 + 20 + 36, st.Figures, "every mapped figure and group once (bridge, children, fountain, plateau)");
                Assert.AreEqual(376, st.Trees + st.TreesDropped, "every mapped tree once");
                Assert.LessOrEqual(st.TreesDropped, 20, "trees are nudged off the paths, few dropped");
                Assert.AreEqual(8 + 2 + 1 + 1 + 1 + 1, st.Forms, "8 pillars, 2 gatehouses, bridge, fountain, plateau, wheel");
                Assert.Greater(st.PathRuns, 150);
                Assert.Greater(VigelandPark.PathPiecesCut, 0, "no path strip through the gate's pillars or under the Monolith");
                // Phone budget (owner 2026-12-17: a few thousand vertices; figures and trees instanced).
                Assert.LessOrEqual(st.FormVertices, 4000, "forms");
                Assert.LessOrEqual(st.PathVertices, 3000, "paths");
                int models = 0;
                for (int m = 0; m < VigelandPark.ModelCount; m++) { int v = VigelandPark.ModelVertices((VigelandPark.Model)m); Assert.LessOrEqual(v, 450, ((VigelandPark.Model)m).ToString()); models += v; }
                Assert.LessOrEqual(models, 2600, "the shared models");
                // The Monolith: 17 m over the top step (seven steps of 0.42 m over a 0.3 m platform), on ground 10.
                float top = float.MinValue; foreach (var p in pieces) top = math.max(top, p.Top);
                Assert.AreEqual(10f + 0.3f + 0.42f * 6 + 17f, top, 0.05f);
                Assert.AreEqual(0, st.OnRoads); Assert.AreEqual(0, st.OnPaths);
            }
            finally { foreach (var s in sets) s.DestroyMeshes(); }
        }

        [Test]
        public void NothingSolidStandsOnARoadOrAPath()
        {
            // A road across the axis through the fountain: what it would carry is left out, nothing left reaches it or a path.
            var at = Park().Anchor + (double2)VigelandData.FountainCentre;
            var a = VigelandData.Axis;
            var road = new CrossRoad { P0 = at, Dir = new double2(-a.y, a.x) };
            var sets = BuildAll(road, out var st, out _);
            try
            {
                Assert.Greater(st.RoadDropped, 0, "the fountain and figures on the road are dropped");
                Assert.AreEqual(0, st.OnRoads, "survey: solids on roads");
                Assert.AreEqual(0, st.OnPaths, "survey: solids on paths");
                Assert.Greater(st.PathsOnRoads, 0, "path pieces under the road are not drawn twice");
            }
            finally { foreach (var s in sets) s.DestroyMeshes(); }
        }

        [Test]
        public void FacesPointOutwardAndPathsSitOnTheGround()
        {
            var sets = BuildAll(null, out _, out var pieces);
            try
            {
                int bad = 0, all = 0;
                void Check(Mesh m)
                {
                    var v = m.vertices; var n = m.normals; var t = m.triangles;
                    for (int i = 0; i < t.Length; i += 3)
                    {
                        Vector3 c = Vector3.Cross(v[t[i + 1]] - v[t[i]], v[t[i + 2]] - v[t[i]]);
                        if (c.sqrMagnitude < 1e-8f) continue;
                        all++;
                        if (Vector3.Dot(c, n[t[i]] + n[t[i + 1]] + n[t[i + 2]]) <= 0) bad++;
                    }
                }
                foreach (var p in pieces) { if (p.Lods[0] != null) Check(p.Lods[0]); if (p.Lods[1] != null) Check(p.Lods[1]); }
                for (int m = 0; m < VigelandPark.ModelCount; m++) Check(VigelandPark.ModelMesh((VigelandPark.Model)m));
                Assert.Greater(all, 1000);
                Assert.LessOrEqual(bad, all / 100, "fronts wound along the normals (Unity: front where cross(v1 − v0, v2 − v0) points)");
                foreach (var p in pieces)
                {
                    if (p.Lods[1] == null) continue;
                    var uv = new List<Vector4>(); p.Lods[1].GetUVs(0, uv); var pos = p.Lods[1].vertices;
                    for (int i = 0; i < uv.Count; i++)
                    {
                        Assert.AreEqual(1f, uv[i].w, "a path vertex: on the drawn ground at its own root");
                        Assert.AreEqual(pos[i].x, uv[i].x, 1e-3f); Assert.AreEqual(pos[i].z, uv[i].y, 1e-3f); Assert.AreEqual(10f, uv[i].z, 1e-3f);
                    }
                }
            }
            finally { foreach (var s in sets) s.DestroyMeshes(); }
        }

        [Test]
        public void TheGroupsStandOnThePlateauSteps()
        {
            Assert.AreEqual(0.3f + 0.42f * 6, VigelandPark.StepTop(VigelandData.Monolith, out int top), 1e-4f);
            Assert.AreEqual(VigelandPark.Steps - 1, top);
            VigelandPark.PlateauFrame(out var outer, out var inner);
            Assert.That(outer.x, Is.InRange(15f, 25f), "OSM r5325527: a square of about 37 m on the axis (51 m across its corners on the grid)");
            Assert.That(inner.x, Is.InRange(4f, 12f), "OSM r5325526: the top square");
            var g = VigelandData.GraniteGroups; int steps = 0;
            int onSteps = 0;
            for (int i = 0; i < g.Length / 2; i++) { VigelandPark.StepTop(new float2(g[2 * i], g[2 * i + 1]), out int k); if (k > 0) onSteps++; steps |= 1 << k; }
            Assert.GreaterOrEqual(onSteps, 30, "the groups stand on the steps, not the outer platform");
            Assert.Greater(math.countbits(steps), 1, "the groups radiate over several steps");
        }
    }
}
