using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;
using NUnit.Framework;
using Rally.Core;
using Rally.Geo;
using Rally.Roads;
using Rally.Tests.Geo;
using Rally.World;
using Unity.Mathematics;
using UnityEngine;

namespace Rally.Tests.World
{
    /// <summary>
    /// A tunnel mouth where the carriageway splits in two inside the mountain (owner 2026-12-12: "Tunnel opening at lat 63.42808,
    /// lon 10.36625 is blocked, badly rendered"). Steinbergtunnelen (Fv 706, Trondheim), its Ila mouth: the two-way tube OSM 23329938
    /// ends 25 m inside at a node where it splits into the one-way tubes 617711518 (out, to its portal at the roundabout) and
    /// 617711516 (in); their portals are 8 m apart and each tube is 9 m wide, so the tubes overlap all the way out. Each tube's inner
    /// wall, arch and portal face stood in the other one's lane (drawn, and solid on layer Buildings): the car was placed "inside a
    /// solid" and stopped. The fixture holds the bundle's ways within 600 m and the whole tube (Fixtures/Portals/steinberg_ways.json,
    /// data bundle of 2026-12-12) and its terrain cells 32_859 and 33_859 (Kartverket DTM 10); network, tile and tunnel mesh are
    /// built as in the game.
    /// </summary>
    public class TunnelSplitMouthTests
    {
        static string Dir => Path.Combine(Application.dataPath, "_Rally/Tests/EditMode/World/Fixtures/Portals");
        static readonly Utm33 Spot = new Utm33(268883.56, 7041651.00);
        const long Trunk = 23329938, Out = 617711518, OutRoad = 23327227, In = 617711516, InRoad = 617711517;

        sealed class NoDem : IDemSource
        {
            public System.Threading.Tasks.Task<HeightGrid> Fetch(Bounds25833 b, float cellM, CancellationToken ct, ProgressCallback progress = null)
                => throw new InvalidOperationException("the fixture's terrain cells answer every tile: " + b);
        }

        [SetUp] public void NoFrame() => WorkBudget.Reset();

        static RoadGraphData Ways()
        {
            var data = new RoadGraphData();
            foreach (var o in (List<object>)Json.Parse(File.ReadAllText(Path.Combine(Dir, "steinberg_ways.json"))))
            {
                var d = (Dictionary<string, object>)o;
                var w = new RoadWay { Id = d.Long("id") };
                foreach (var kv in d.Obj("tags")) w.Tags[kv.Key] = (string)kv.Value;
                foreach (var p in d.Arr("nodes")) { var xy = (List<object>)p; w.Nodes.Add(new Utm33((double)xy[0], (double)xy[1])); }
                data.Ways.Add(w);
            }
            return data;
        }

        /// <summary>
        /// NVDB's road widths there, as the game reads them from the bundle (838 computed widths first, a 583 width under them): the
        /// carriageways are not separate in NVDB (adskilte løp "Nei"), so each one-way tube takes half of the 7.2 m.
        /// </summary>
        static List<RoadSurfaceLine> Widths()
        {
            RoadSurfaceLine W(float width, int type, params double[] xy)
            {
                var l = new RoadSurfaceLine { Width = width, WidthType = type, BothWays = true };
                for (int i = 0; i + 1 < xy.Length; i += 2) l.Points.Add(new Utm33(xy[i], xy[i + 1]));
                return l;
            }
            return new List<RoadSurfaceLine>
            {
                W(7.21f, 838, 268907.0, 7041651.5, 268843.5, 7041637.0),                                                 // 1027302502
                W(7.05f, 838, 268843.5, 7041637.0, 268806.5, 7041628.5, 268786.0, 7041621.5, 268749.5, 7041604.5),     // 1027302503
                W(8.0f, 583, 268907.0, 7041651.5, 268806.5, 7041628.5, 268786.0, 7041621.5, 268749.5, 7041604.5),      // 242003345
            };
        }

        /// <summary>The coarse tile at the mouth with its roads graded; its tunnel mesh and solids as GameObjects with colliders.</summary>
        static (TileWorld world, List<RoadPolyline> lines, TileKey key, Mesh draw, Mesh solid, List<HeightGrid> grids) Build(bool nvdbWidths = true)
        {
            var data = Ways();
            var dem = new BundleDem(BundleSource.InDirectory(Path.Combine(Dir, "steinberg")), new NoDem());
            var key = TileKey.At(TileKind.Coarse, Spot);
            var want = new List<TileKey> { key };
            foreach (var r in RoadGraph.RegionsFor(key)) want.AddRange(RoadGraph.GroundTilesFor(r, data));
            var grids = new Dictionary<TileKey, HeightGrid>();
            foreach (var k in want) if (!grids.ContainsKey(k)) grids[k] = dem.Fetch(k.Bounds, k.CellM, CancellationToken.None).Sync();
            float Ground(Utm33 p) => grids.TryGetValue(TileKey.At(TileKind.Coarse, p), out var g) ? g.Sample(p) : 0f;
            FloatingOrigin.Set(key.Origin);
            var world = new TileWorld(null, null);
            var roads = new RoadGraph();
            var lines = roads.SetTile(key, data, Ground, nvdbWidths ? Widths() : null);
            world.Roads = roads;
            world.Scheduler.Update(Spot, double2.zero, null);
            world.OnTileData(key, grids[key].Heights, null, null, 63.43);
            var draw = TunnelMesh.Build(lines, key.Origin, p => world.BaseHeightAt(p), out var solid, key.Bounds);
            return (world, lines, key, draw, solid, new List<HeightGrid>(grids.Values));
        }

        /// <summary>The lane path along the given ways in order (their runs' samples, each way's line oriented to continue the last), every 0.5 m: world point on the graded road.</summary>
        static List<float3> LanePath(List<RoadPolyline> lines, TileKey key, params long[] ways)
        {
            var parts = new List<List<float3>>();
            foreach (var id in ways)
            {
                var runs = lines.FindAll(x => x.Id == id);
                Assert.Greater(runs.Count, 0, $"way {id} is in the tile");
                runs.Sort((x, y) => x.Samples[0].S.CompareTo(y.Samples[0].S));
                var s = new List<float3>();
                foreach (var l in runs)
                    foreach (var q in l.Samples) { var w = FloatingOrigin.ToWorld(new Utm33(q.P.x, q.P.y), q.RoadY + RoadConstants.RoadLift); s.Add(new float3(w.x, w.y, w.z)); }
                parts.Add(s);
            }
            // Orient each way to continue the previous one (the first towards the second).
            float D(float3 p, List<float3> l) => math.min(math.distancesq(p.xz, l[0].xz), math.distancesq(p.xz, l[l.Count - 1].xz));
            if (parts.Count > 1 && D(parts[0][0], parts[1]) < D(parts[0][parts[0].Count - 1], parts[1])) parts[0].Reverse();
            var pts = new List<float3>(parts[0]);
            for (int k = 1; k < parts.Count; k++)
            {
                var s = parts[k];
                if (math.distancesq(s[s.Count - 1].xz, pts[pts.Count - 1].xz) < math.distancesq(s[0].xz, pts[pts.Count - 1].xz)) s.Reverse();
                pts.AddRange(s);
            }
            var dense = new List<float3> { pts[0] };
            for (int i = 1; i < pts.Count; i++)
            {
                float len = math.distance(pts[i].xz, pts[i - 1].xz);
                for (float d = 0.5f; d <= len; d += 0.5f) dense.Add(math.lerp(pts[i - 1], pts[i], d / len));
            }
            return dense;
        }

        /// <summary>
        /// Both lanes through the split mouth, from 20 m inside the two-way tube along each one-way tube and 10 m out onto the road
        /// past its portal: a car-sized box swept along the lane touches no tunnel solid, and a sight line along it at 1 m and 3 m
        /// meets no drawn tunnel face (no wall, arch or portal face of the other tube across it). The tubes stay drawn and solid
        /// where nothing else is: walls on both outer sides.
        /// </summary>
        [Test]
        public void Steinberg_SplitMouth_BothLanesOpen_NoWallOrFaceAcrossThem()
        {
            // With the OSM norm widths (9 m each) and with NVDB's (half of 7.2 m each), as the game has one or the other.
            foreach (bool nvdb in new[] { false, true })
            {
                string widths = nvdb ? "NVDB widths" : "OSM widths";
                var (blocked0, sight0, report0) = Measure(false, nvdb);
                var (blocked, sight, report) = Measure(true, nvdb);
                Debug.Log($"TunnelSplitMouth Steinberg ({widths}): before {blocked0} blocked steps, {sight0} sight hits ({report0}); now {blocked} blocked, {sight} sight hits ({report})");
                if (!nvdb) Assert.Greater(blocked0, 0, "the fixture reproduces the blocked mouth with every tube drawn whole: " + report0);
                Assert.AreEqual(0, blocked, $"{widths}: no tunnel solid on either carriageway: " + report);
                Assert.AreEqual(0, sight, $"{widths}: no drawn tunnel face across either lane: " + report);
            }
        }

        /// <summary>
        /// NVDB's keep-right sign 404.1 with its 906V marker (ids 218544474 / 218544479, side M, on the nose between the two one-way
        /// carriageways at E 268894.5 N 7041648.0) was set off the nearest carriageway by its flat band and stood in the middle of the
        /// other lane (the car hit it driving out). No island is drawn there, so no post is built; a plate beside one road still is.
        /// </summary>
        [Test]
        public void Steinberg_MedianSignOnTheNose_NotBuiltInTheOtherLane()
        {
            // The OSM norm widths (9 m each): the setback from one carriageway reaches the middle of the other.
            var (world, lines, key, draw, solid, grids) = Build(nvdbWidths: false);
            try
            {
                SignPlate Plate(long id, string code, Utm33 at) => new SignPlate { Id = id, Number = code, Code = code, Position = at, Side = RoadSide.Unknown, Facing = SignFacing.With, Height = double.NaN };
                var nose = new Utm33(268894.5, 7041648.0);
                var plates = new List<SignPlate> { Plate(218544474, "404.1", nose), Plate(218544479, "906V", nose) };
                var posts = SignPlacement.Place(plates, world.Roads, _ => new SignDesign { Key = "test" }, key.Bounds, out int skipped, out _);
                foreach (var post in posts)
                    Assert.IsFalse(world.Roads.Nearest(post.Position, 10, out var hit) && hit.Distance < RoadConstants.FlatHalf(hit.Half),
                        $"post {post.Id} stands on a carriageway at {post.Position.E:0.0},{post.Position.N:0.0}");
                Assert.AreEqual(0, posts.Count, "the nose sign has no island to stand on");
                Assert.AreEqual(2, skipped);
                // A plate beside the out-road's outer (south) edge is still built.
                var beside = SignPlacement.Place(new List<SignPlate> { Plate(1, "202", new Utm33(268905.0, 7041640.0)) }, world.Roads, _ => new SignDesign { Key = "test" }, key.Bounds, out _, out _);
                Assert.AreEqual(1, beside.Count, "a plate on the outer side keeps its post");
            }
            finally
            {
                if (draw != null) UnityEngine.Object.DestroyImmediate(draw);
                if (solid != null) UnityEngine.Object.DestroyImmediate(solid);
                world.Dispose(); foreach (var g in grids) g?.Dispose();
            }
        }

        /// <summary>The two lanes' sweep (see the test) with <see cref="TunnelMesh.SplitRooms"/> set to <paramref name="rooms"/>: blocked steps, sight hits, where.</summary>
        static (int blocked, int sight, string report) Measure(bool rooms, bool nvdbWidths)
        {
            bool was = TunnelMesh.SplitRooms; TunnelMesh.SplitRooms = rooms;
            var (world, lines, key, draw, solid, grids) = Build(nvdbWidths);
            TunnelMesh.SplitRooms = was;
            var go = new GameObject("split mouth draw"); var gs = new GameObject("split mouth solid");
            try
            {
                Assert.IsNotNull(draw, "the tunnel is drawn"); Assert.IsNotNull(solid, "and solid");
                go.transform.position = FloatingOrigin.ToWorld(key.Origin, 0); gs.transform.position = go.transform.position;
                go.AddComponent<MeshCollider>().sharedMesh = draw;
                gs.AddComponent<MeshCollider>().sharedMesh = solid;
                Physics.SyncTransforms();
                Physics.queriesHitBackfaces = true;   // a face across the lane counts whichever way it looks
                var sb = new StringBuilder(); int blocked = 0, sight = 0;
                float reach = float.MaxValue;
                foreach (var id in new[] { Trunk, Out, In, OutRoad, InRoad }) foreach (var l in lines.FindAll(x => x.Id == id)) reach = math.min(reach, l.Lanes.Half - 0.9f);
                reach = math.max(0f, reach);
                foreach (var (label, ways) in new[] { ("out", new[] { Trunk, Out, OutRoad }), ("in", new[] { InRoad, In, Trunk }) })
                {
                    var path = LanePath(lines, key, ways);
                    // From 20 m inside the two-way tube (out) / to 20 m into it (in).
                    int n = path.Count, from = label == "out" ? math.max(0, IndexFromJoint(path, lines, key, -20)) : 0, to = label == "out" ? n - 1 : math.min(n - 1, IndexFromJoint(path, lines, key, 20));
                    for (int i = from; i < to; i++)
                    {
                        float3 a = path[i], b = path[i + 1];
                        var fwd = math.normalizesafe(b - a);
                        if (math.lengthsq(fwd.xz) < 1e-6f) continue;
                        var rot = Quaternion.LookRotation(new Vector3(fwd.x, 0, fwd.z));
                        // Anywhere on the drawn carriageway: the car's side up to the narrowest carriageway's edge.
                        var half = new Vector3(0.9f, 0.5f, 2.2f);
                        var right = math.normalizesafe(new float3(fwd.z, 0, -fwd.x));
                        bool hit = false;
                        foreach (float lat in new[] { -reach, 0f, reach })
                        {
                            var centre = (Vector3)(a + right * lat + new float3(0, 0.9f, 0));
                            foreach (var c in Physics.OverlapBox(centre, half, rot, ~0, QueryTriggerInteraction.Ignore))
                                if (c.gameObject == gs) { hit = true; break; }
                            if (hit) { if (blocked++ < 3) sb.Append(FormattableString.Invariant($"{label}: solid at {Where(a)} {lat:+0.0;-0.0} m; ")); break; }
                        }
                        foreach (float h in new[] { 1f, 3f })
                        {
                            var o = (Vector3)(a + new float3(0, h, 0)); var d = (Vector3)(b - a);
                            foreach (var rh in Physics.RaycastAll(o, d.normalized, d.magnitude))
                                if (rh.collider.gameObject == go) { if (sight++ < 3) sb.Append($"{label}: drawn face across the lane {h} m up at {Where(a)}; "); break; }
                        }
                    }
                }
                sb.Append(FormattableString.Invariant($"car box out to ±{reach:0.00} m; "));
                foreach (var id in new[] { Trunk, Out, In })
                {
                    var l = lines.Find(x => x.Id == id);
                    if (l != null) sb.Append(FormattableString.Invariant($"way {id} half {l.Lanes.Half:0.00} tube {RoadConstants.TunnelHalf(l.Lanes.Half):0.00}; "));
                }
                return (blocked, sight, sb.ToString());
            }
            finally
            {
                Physics.queriesHitBackfaces = false;
                UnityEngine.Object.DestroyImmediate(go); UnityEngine.Object.DestroyImmediate(gs);
                if (draw != null) UnityEngine.Object.DestroyImmediate(draw);
                if (solid != null) UnityEngine.Object.DestroyImmediate(solid);
                world.Dispose(); foreach (var g in grids) g?.Dispose();
            }
        }

        /// <summary>The index on <paramref name="path"/> <paramref name="metres"/> from the split node (the trunk's end shared with both one-way tubes): − towards the trunk's start side as walked.</summary>
        static int IndexFromJoint(List<float3> path, List<RoadPolyline> lines, TileKey key, float metres)
        {
            var trunk = lines.Find(x => x.Id == Trunk);
            var outTube = lines.Find(x => x.Id == Out);
            // The joint: the trunk end nearest the one-way tube.
            var o = outTube.Samples[0].P; var e0 = trunk.Samples[0].P; var e1 = trunk.Samples[trunk.Samples.Count - 1].P;
            var j = math.distancesq(e0, o) < math.distancesq(e1, o) ? e0 : e1;
            var jw = FloatingOrigin.ToWorldXZ(new Utm33(j.x, j.y));
            int best = 0; float bd = float.MaxValue;
            for (int i = 0; i < path.Count; i++) { float d = math.distancesq(path[i].xz, jw); if (d < bd) { bd = d; best = i; } }
            return best + (int)math.round(metres / 0.5f);
        }

        static string Where(float3 w)
        {
            var u = FloatingOrigin.ToUtm(w.xz); var ll = Proj.ToLatLon(u);
            return FormattableString.Invariant($"{ll.Lat:0.00000},{ll.Lon:0.00000} y {w.y:0.0}");
        }
    }
}
