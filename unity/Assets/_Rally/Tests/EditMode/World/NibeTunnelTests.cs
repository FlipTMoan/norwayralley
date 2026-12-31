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
    /// A one-tube tunnel mapped as two one-way ways, on a hillside the 20 m DTM smears over its mouth (owner 2026-12-19 at 58.92511,
    /// 6.09261: "There was a large hole in the ground in tunnel, also entry seems to be somewhat blocked"). Nibetunnelen (Rv 523, Oanes,
    /// Rogaland; NVDB 67: one tube, 113 m, T8) is OSM 1157461612 (east-bound) and 35541441 (west-bound): they share the west portal node
    /// with Ryfylkevegen (199131224) and end 8 m apart at the east, on 1157461611 and 35541442. NVDB 838 registers the one carriageway
    /// at 8.3 m (adskilte løp "Nei"); NVDB's tunnel lamps (87) put the road at 46.0 m at the west portal and 50.1 m at the east one.
    /// Before: the east-bound way took half the width (3–4 m off NVDB's line), the west-bound one all of it (2.2 m off the line, 8.3 m
    /// under 1.6 × its own 5.25 m), so its 5.9 m-half tube held the other lane; and the east portals took the DTM on the hill over the
    /// mouth (70.6 / 73.6 m), so the tube climbed 22–24 % and its crown came out of the hill before the east mouth.
    /// Fixture (Fixtures/Nibe, from the local data bundle of 2026-12-12, nothing downloaded): the bundle's road ways within 800 m, NVDB 838
    /// / 583 width lines within 500 m and terrain cell -2_801; network, tile and tunnel mesh built as in the game.
    /// </summary>
    public class NibeTunnelTests
    {
        static string Dir => Path.Combine(Application.dataPath, "_Rally/Tests/EditMode/World/Fixtures/Nibe");
        static readonly Utm33 Spot = new Utm33(-11890.22, 6565898.67);
        static readonly Utm33 WestNode = new Utm33(-11907.139, 6565900.266);
        const long East = 1157461612, West = 35541441, WestRoad = 199131224, EastOut = 1157461611, WestIn = 35541442;
        const double NvdbWest = 46.0, NvdbEast = 50.1;

        sealed class NoDem : IDemSource
        {
            public System.Threading.Tasks.Task<HeightGrid> Fetch(Bounds25833 b, float cellM, CancellationToken ct, ProgressCallback progress = null)
                => throw new InvalidOperationException("the fixture's terrain cells answer every tile: " + b);
        }

        [SetUp] public void NoFrame() => WorkBudget.Reset();

        static RoadGraphData Ways()
        {
            var data = new RoadGraphData();
            foreach (var o in (List<object>)Json.Parse(File.ReadAllText(Path.Combine(Dir, "nibe_ways.json"))))
            {
                var d = (Dictionary<string, object>)o;
                var w = new RoadWay { Id = d.Long("id") };
                foreach (var kv in d.Obj("tags")) w.Tags[kv.Key] = (string)kv.Value;
                foreach (var p in d.Arr("nodes")) { var xy = (List<object>)p; w.Nodes.Add(new Utm33((double)xy[0], (double)xy[1])); }
                data.Ways.Add(w);
            }
            return data;
        }

        /// <summary>NVDB 838 / 583 width lines as the game reads them from the bundle (paved width; both ways where adskilte løp is "Nei").</summary>
        static List<RoadSurfaceLine> Widths()
        {
            var list = new List<RoadSurfaceLine>();
            foreach (var o in (List<object>)Json.Parse(File.ReadAllText(Path.Combine(Dir, "nibe_widths.json"))))
            {
                var d = (Dictionary<string, object>)o;
                var l = new RoadSurfaceLine { Width = (float)(double)d["width"], WidthType = (int)d.Long("type"), BothWays = (bool)d["bothWays"] };
                foreach (var p in d.Arr("points")) { var xy = (List<object>)p; l.Points.Add(new Utm33((double)xy[0], (double)xy[1])); }
                list.Add(l);
            }
            return list;
        }

        sealed class Built : IDisposable
        {
            public TileWorld World; public List<RoadPolyline> Lines; public TileKey Key; public Mesh Draw, Solid; public List<HeightGrid> Grids;
            public void Dispose()
            {
                if (Draw != null) UnityEngine.Object.DestroyImmediate(Draw);
                if (Solid != null) UnityEngine.Object.DestroyImmediate(Solid);
                World?.Dispose(); foreach (var g in Grids) g?.Dispose();
            }
        }

        /// <summary>The coarse tile at the tunnel with its roads graded and NVDB's widths; its tunnel mesh and solids. The switches set as given while building.</summary>
        static Built Build(bool partners = true, bool gradeCap = true, bool sharedMouth = true)
        {
            bool w0 = TubeWalls.On; TubeWalls.On = partners;   // (room for the wall between two tubes narrows them too, since 2026-12-24)
            bool p0 = RoadWidths.SplitPartners, g0 = Tunnels.MaxGradeBetweenPortals, m0 = RoadNetwork.SharedMouthOnNode;
            RoadWidths.SplitPartners = partners; Tunnels.MaxGradeBetweenPortals = gradeCap; RoadNetwork.SharedMouthOnNode = sharedMouth;
            bool h0 = MouthHeights.On; MouthHeights.On &= partners && gradeCap && sharedMouth;   // surveyed mouths (2026-12-31) cure the old faults by themselves: only in "now"
            try
            {
                var data = Ways();
                var dem = new BundleDem(BundleSource.InDirectory(Path.Combine(Dir, "data")), new NoDem());
                var key = TileKey.At(TileKind.Coarse, Spot);
                var want = new List<TileKey> { key };
                foreach (var r in RoadGraph.RegionsFor(key)) want.AddRange(RoadGraph.GroundTilesFor(r, data));
                var grids = new Dictionary<TileKey, HeightGrid>();
                foreach (var k in want) if (!grids.ContainsKey(k)) grids[k] = dem.Fetch(k.Bounds, k.CellM, CancellationToken.None).Sync();
                float Ground(Utm33 p) => grids.TryGetValue(TileKey.At(TileKind.Coarse, p), out var g) ? g.Sample(p) : 0f;
                FloatingOrigin.Set(key.Origin);
                var world = new TileWorld(null, null);
                var roads = new RoadGraph();
                var lines = roads.SetTile(key, data, Ground, Widths());
                world.Roads = roads;
                world.Scheduler.Update(Spot, double2.zero, null);
                world.OnTileData(key, grids[key].Heights, null, null, 58.93);
                var draw = TunnelMesh.Build(lines, key.Origin, p => world.BaseHeightAt(p), out var solid, key.Bounds);
                return new Built { World = world, Lines = lines, Key = key, Draw = draw, Solid = solid, Grids = new List<HeightGrid>(grids.Values) };
            }
            finally { TubeWalls.On = w0; RoadWidths.SplitPartners = p0; Tunnels.MaxGradeBetweenPortals = g0; RoadNetwork.SharedMouthOnNode = m0; MouthHeights.On = h0; }
        }

        static List<RoadSample> TubeSamples(List<RoadPolyline> lines, long way)
        {
            var runs = lines.FindAll(x => x.Id == way);
            Assert.Greater(runs.Count, 0, $"way {way} is in the tile");
            runs.Sort((x, y) => x.Samples[0].S.CompareTo(y.Samples[0].S));
            var s = new List<RoadSample>();
            foreach (var l in runs) foreach (var q in l.Samples) if (s.Count == 0 || q.S > s[s.Count - 1].S + 1e-3f) s.Add(q);
            return s;
        }

        static float HalfOf(List<RoadPolyline> lines, long way)
        {
            float h = 0; foreach (var l in lines.FindAll(x => x.Id == way)) h = math.max(h, l.Lanes.Half);
            return h;
        }

        /// <summary>
        /// Both one-way ways are halves of NVDB's one 8.3 m carriageway: each is drawn about 4.15 m wide (the west-bound one 2.2 m off NVDB's line,
        /// 8.3 m under 1.6 × its own norm width, took all 8.3 m before, RoadWidths.SplitLines).
        /// </summary>
        [Test]
        public void Nibe_TwoOneWayHalvesOfOneCarriageway_EachHalfTheWidth()
        {
            float east0, west0;
            using (var b = Build(partners: false)) { east0 = HalfOf(b.Lines, East); west0 = HalfOf(b.Lines, West); }
            using (var b = Build())
            {
                float east = HalfOf(b.Lines, East), west = HalfOf(b.Lines, West);
                Debug.Log(FormattableString.Invariant($"NibeTunnel widths: before east half {east0:0.00} west half {west0:0.00}; now east {east:0.00} west {west:0.00}"));
                Assert.Greater(west0, 3.5f, "the fixture reproduces the full-width west-bound way without the partner rule");
                Assert.AreEqual(2.125f, east, 0.13f, "east-bound: half of 8.3 m");
                Assert.AreEqual(2.125f, west, 0.13f, "west-bound: half of 8.3 m as well");
            }
        }

        /// <summary>
        /// The floor climbs at most 10 % from portal to portal (Tunnels.MaxGradeBetweenPortals) and its crown stays under the hill away from
        /// the mouths (no tube out of the ground, where Rally/Tunnel clips the roof open). Before, the east portals took the hillside's 70.6 /
        /// 73.6 m: 22–24 % for 105 m. The east portals come closer to NVDB's 50.1 m; the west portal stays where the ground put it.
        /// </summary>
        [Test]
        public void Nibe_FloorAtMost10PercentPortalToPortal_CrownUnderTheHill()
        {
            double eastPortal0;
            using (var b = Build(gradeCap: false)) { var s = TubeSamples(b.Lines, East); eastPortal0 = s[s.Count - 1].RoadY; }
            using (var b = Build())
            {
                var sb = new StringBuilder();
                foreach (var way in new[] { East, West })
                {
                    var s = TubeSamples(b.Lines, way);
                    double lo = double.MaxValue, hi = double.MinValue, L = s[s.Count - 1].S - s[0].S;
                    foreach (var q in s) { lo = math.min(lo, q.RoadY); hi = math.max(hi, q.RoadY); }
                    sb.Append(FormattableString.Invariant($"{way}: {s[0].RoadY:0.0} → {s[s.Count - 1].RoadY:0.0} m over {L:0} m; "));
                    Assert.LessOrEqual(hi - lo, Tunnels.MaxPortalGrade * L + 0.3, $"way {way}: no more than 10 % portal to portal ({sb})");
                    int open = 0; double worst = double.MaxValue;
                    foreach (var q in s)
                    {
                        if (!q.Tunnel || q.Depth <= TunnelMesh.MouthOpen) continue;
                        float half = HalfOf(b.Lines, way);
                        double cover = b.World.BaseHeightAt(new Utm33(q.P.x, q.P.y)) - (q.RoadY + RoadConstants.TunnelCrown(half) + RoadConstants.TunnelWallThick);
                        worst = math.min(worst, cover);
                        if (cover < 0) open++;
                    }
                    sb.Append(FormattableString.Invariant($"least cover {worst:0.0} m; "));
                    Assert.AreEqual(0, open, $"way {way}: tube samples out of the hill past the mouths ({sb})");
                }
                var e = TubeSamples(b.Lines, East);
                Debug.Log(FormattableString.Invariant($"NibeTunnel profile: east portal before {eastPortal0:0.0} m, now {e[e.Count - 1].RoadY:0.0} m (NVDB {NvdbEast}); {sb}"));
                Assert.Greater(eastPortal0, NvdbEast + 15, "the fixture reproduces the east portal on the hillside without the cap");
                Assert.Less(e[e.Count - 1].RoadY, eastPortal0 - 10, "the east portal comes down toward the road");
                Assert.AreEqual(NvdbWest, e[0].RoadY, 3.0, "the west portal stays near NVDB's height");
            }
        }

        /// <summary>
        /// Both lanes through the west mouth (the halves split at the portal node; RoadNetwork.SharedMouthOnNode keeps both portals on it), within 40 m of the west portal node along each way (outside and inside): a car-sized box swept along the lane touches no
        /// tunnel solid and a sight line along it 1 m and 3 m up meets no drawn tunnel face (the other half's portal face or wall across it).
        /// </summary>
        [Test]
        public void Nibe_WestMouth_BothLanesOpen()
        {
            var (blocked0, sight0, r0) = Measure(false);
            var (blocked, sight, r) = Measure(true);
            var (blocked1, sight1, r1) = Measure(true, sharedMouth: false);
            Debug.Log($"NibeTunnel west mouth: before {blocked0} blocked steps, {sight0} sight hits ({r0}); halves and cap but portals moved apart {blocked1} / {sight1} ({r1}); now {blocked} blocked, {sight} sight hits ({r})");
            Assert.Greater(blocked0 + sight0, 0, "the fixture reproduces the blocked mouth: " + r0);
            Assert.Greater(blocked1 + sight1, 0, "halving the width alone leaves the two portals apart, the mouth still blocked: " + r1);
            Assert.AreEqual(0, blocked, "no tunnel solid on either lane: " + r);
            Assert.AreEqual(0, sight, "no drawn tunnel face across either lane: " + r);
        }

        static (int blocked, int sight, string report) Measure(bool fixes, bool sharedMouth = true)
        {
            using var b = Build(fixes, fixes, fixes && sharedMouth);
            var go = new GameObject("nibe draw"); var gs = new GameObject("nibe solid");
            try
            {
                Assert.IsNotNull(b.Draw, "the tunnel is drawn"); Assert.IsNotNull(b.Solid, "and solid");
                go.transform.position = FloatingOrigin.ToWorld(b.Key.Origin, 0); gs.transform.position = go.transform.position;
                go.AddComponent<MeshCollider>().sharedMesh = b.Draw;
                gs.AddComponent<MeshCollider>().sharedMesh = b.Solid;
                Physics.SyncTransforms();
                Physics.queriesHitBackfaces = true;
                var sb = new StringBuilder(); int blocked = 0, sight = 0;
                float reach = math.max(0f, math.min(HalfOf(b.Lines, East), HalfOf(b.Lines, West)) - 0.9f);
                var wn = FloatingOrigin.ToWorldXZ(WestNode);
                foreach (var (label, ways) in new[] { ("east-bound", new[] { WestRoad, East, EastOut }), ("west-bound", new[] { WestIn, West, WestRoad }) })
                {
                    var path = LanePath(b.Lines, ways);
                    for (int i = 0; i + 1 < path.Count; i++)
                    {
                        float3 a = path[i], c = path[i + 1];
                        if (math.distance(a.xz, wn) > 40f) continue;
                        var fwd = math.normalizesafe(c - a);
                        if (math.lengthsq(fwd.xz) < 1e-6f) continue;
                        var rot = Quaternion.LookRotation(new Vector3(fwd.x, 0, fwd.z));
                        var half = new Vector3(0.9f, 0.5f, 2.2f);
                        var right = math.normalizesafe(new float3(fwd.z, 0, -fwd.x));
                        bool hit = false;
                        foreach (float lat in new[] { -reach, 0f, reach })
                        {
                            var centre = (Vector3)(a + right * lat + new float3(0, 0.9f, 0));
                            foreach (var col in Physics.OverlapBox(centre, half, rot, ~0, QueryTriggerInteraction.Ignore))
                                if (col.gameObject == gs) { hit = true; break; }
                            if (hit) { if (blocked++ < 3) sb.Append(FormattableString.Invariant($"{label}: solid at {Where(a)} {lat:+0.0;-0.0} m; ")); break; }
                        }
                        foreach (float h in new[] { 1f, 3f })
                        {
                            var o = (Vector3)(a + new float3(0, h, 0)); var d = (Vector3)(c - a);
                            foreach (var rh in Physics.RaycastAll(o, d.normalized, d.magnitude))
                                if (rh.collider.gameObject == go) { if (sight++ < 3) sb.Append($"{label}: drawn face across the lane {h} m up at {Where(a)}; "); break; }
                        }
                    }
                }
                sb.Append(FormattableString.Invariant($"halves east {HalfOf(b.Lines, East):0.00} west {HalfOf(b.Lines, West):0.00}"));
                return (blocked, sight, sb.ToString());
            }
            finally
            {
                Physics.queriesHitBackfaces = false;
                UnityEngine.Object.DestroyImmediate(go); UnityEngine.Object.DestroyImmediate(gs);
            }
        }

        /// <summary>The lane path along the given ways in order (each way's line oriented to continue the last), every 0.5 m, on the graded road.</summary>
        static List<float3> LanePath(List<RoadPolyline> lines, params long[] ways)
        {
            var parts = new List<List<float3>>();
            foreach (var id in ways)
            {
                var s = new List<float3>();
                foreach (var q in TubeSamples(lines, id)) { var w = FloatingOrigin.ToWorld(new Utm33(q.P.x, q.P.y), q.RoadY + RoadConstants.RoadLift); s.Add(new float3(w.x, w.y, w.z)); }
                parts.Add(s);
            }
            float D(float3 p, List<float3> l) => math.min(math.distancesq(p.xz, l[0].xz), math.distancesq(p.xz, l[l.Count - 1].xz));
            if (D(parts[0][0], parts[1]) < D(parts[0][parts[0].Count - 1], parts[1])) parts[0].Reverse();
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

        static string Where(float3 w)
        {
            var u = FloatingOrigin.ToUtm(w.xz); var ll = Proj.ToLatLon(u);
            return FormattableString.Invariant($"{ll.Lat:0.00000},{ll.Lon:0.00000} y {w.y:0.0}");
        }
    }
}
