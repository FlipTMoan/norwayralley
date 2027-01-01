using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Rally.Core;
using Rally.Geo;
using Rally.Roads;
using Rally.Vehicle;
using Rally.World;
using Unity.Collections;
using Unity.Mathematics;
using UnityEngine;

namespace Rally.Tests.World
{
    /// <summary>
    /// Tunnels and bridges from the map (plan tasks/plan_20261120_world.md J): a <c>tunnel=yes</c> way through a ridge is a
    /// straight tube between its portals, the mountain over it stays, the car drives on its floor and inside it, the terrain is
    /// cut open only at the portals, it comes out the same in any load order across a tile border; an overpass bridge over a
    /// road leaves the road under it carved and drivable; a valley bridge stands on piers. CPU carve path, no scene.
    /// </summary>
    public class TunnelTests
    {
        const double RoadE = 1100, RidgeN = 1000;
        const int N = TileScheduler.Samples;

        static Dictionary<string, string> T(params string[] kv) { var d = new Dictionary<string, string>(); for (int i = 0; i < kv.Length; i += 2) d[kv[i]] = kv[i + 1]; return d; }

        /// <summary>A 100 m high east–west ridge on a plain at 50 m: 51.8 m at N 760 and 1240, 150 m on the crest.</summary>
        static float Ridge(double e, double n) { double x = (n - RidgeN) / 120; return (float)(50 + 100 * math.exp(-x * x)); }

        static RoadWay Way(long id, double n0, double n1, string tunnel = null, string highway = "secondary", double e = RoadE, double step = 10)
        {
            var w = new RoadWay { Id = id };
            w.Tags["highway"] = highway;
            if (tunnel != null) { w.Tags["tunnel"] = tunnel; w.Tags["layer"] = "-1"; }
            double dir = n1 >= n0 ? 1 : -1;
            for (double n = n0; dir * (n1 - n) > 1e-6; n += dir * step) w.Nodes.Add(new Utm33(e, n));
            w.Nodes.Add(new Utm33(e, n1));   // ways that meet share their end node
            return w;
        }

        static void Load(TileWorld world, TileKey key, Func<double, double, float> ground)
        {
            var dtm = new NativeArray<float>(N * N, Allocator.Temp);
            for (int row = 0; row < N; row++)
                for (int col = 0; col < N; col++)
                    dtm[row * N + col] = ground(key.Origin.E + col * key.CellM, key.Origin.N + row * key.CellM);
            world.OnTileData(key, dtm, null, null, 60.0);
            dtm.Dispose();
        }

        /// <summary>One coarse tile of <paramref name="ground"/> with the ways on it, graded and carved as GameController does (CPU path).</summary>
        static (TileWorld world, RoadGraph graph, List<RoadPolyline> lines, TileKey key) MakeWorld(Func<double, double, float> ground, params RoadWay[] ways)
        {
            FloatingOrigin.Set(new Utm33(0, 0));
            var world = new TileWorld(null, null);
            var graph = new RoadGraph();
            world.Roads = graph;
            var focus = new Utm33(RoadE, RidgeN);
            world.Scheduler.Update(focus, double2.zero, null);
            var key = TileKey.At(TileKind.Coarse, focus);
            Load(world, key, ground);
            var data = new RoadGraphData(); data.Ways.AddRange(ways);
            var probe = new WaterProbe(null, p => world.BaseHeightAt(p), p => world.IsLoaded(FloatingOrigin.ToWorldXZ(p)), world.InMappedWater);
            var lines = graph.SetTile(key, data, p => ground(p.E, p.N), null, probe.Wet);   // the region's natural ground (RoadGround)
            world.RecarveWithin(key.Bounds);
            return (world, graph, lines, key);
        }

        static (TileWorld, RoadGraph, List<RoadPolyline>, TileKey) RidgeWorld()
            => MakeWorld(Ridge, Way(1, 400, 760), Way(2, 760, 1240, "yes"), Way(3, 1240, 1600));

        static float2 At(double n, double e = RoadE) => new float2((float)e, (float)n);

        [Test]
        public void TunnelTags_YesIsATube_AvalancheProtectorAGallery_PassageCulvertNoAreNot()
        {
            Assert.AreEqual(TunnelKind.Tube, Tunnels.KindOf(T("highway", "primary", "tunnel", "yes", "layer", "-1")));
            Assert.AreEqual(TunnelKind.Gallery, Tunnels.KindOf(T("tunnel", "avalanche_protector")));
            Assert.AreEqual(TunnelKind.None, Tunnels.KindOf(T("tunnel", "building_passage")));
            Assert.AreEqual(TunnelKind.None, Tunnels.KindOf(T("tunnel", "covered")), "a roof over a road in the open (Ringebu 2026-12-15)");
            Assert.AreEqual(TunnelKind.None, Tunnels.KindOf(T("tunnel", "culvert")));
            Assert.AreEqual(TunnelKind.None, Tunnels.KindOf(T("tunnel", "no")));
            Assert.AreEqual(TunnelKind.None, Tunnels.KindOf(T("highway", "primary")));
            Assert.IsFalse(RoadGraph.IsBarred(T("highway", "primary", "tunnel", "yes")), "stages may go through tunnels now");
        }

        [Test]
        public void Profile_StraightBetweenThePortals_DipsUnderTheSeaAtEightPercent()
        {
            // One 4 km tube way from a portal at 20 m to one at 60 m, a fjord (DTM 0) from 500 m to 3500 m, high land elsewhere.
            var w = new RoadWay { Id = 1 }; w.Tags["highway"] = "secondary"; w.Tags["tunnel"] = "yes";
            for (int i = 0; i <= 800; i++) w.Nodes.Add(new Utm33(0, i * 5));
            static float G(Utm33 p) => p.N <= 0 ? 20f : p.N >= 4000 ? 60f : p.N >= 500 && p.N <= 3500 ? 0f : 500f;
            var joints = new HashSet<long>();
            var (st, h, _) = Tunnels.NetworkProfiles(new[] { w }, _ => false, G, RoadGraph.MinGradeGround, joints)[1];
            Assert.AreEqual(801, st.Length);
            Assert.AreEqual(0, joints.Count, "a lone tube has two portals and no joint");
            Assert.AreEqual(20, h[0], 1e-9, "portals stay");
            Assert.AreEqual(60, h[800], 1e-9);
            // The vertical curves (Tunnels.VerticalCurves, 2026-12-10) round the sags where the 8 % descents meet the −40 m floor: up
            // to 8 % × σ / √(2π) ≈ 0.8 m over the corner (σ ≈ 25 m), nothing away from it.
            for (int i = 100; i <= 700; i++) Assert.LessOrEqual(h[i], math.max(-Tunnels.SubseaDepth, math.max(20 - 0.08 * st[i], 60 - 0.08 * (4000 - st[i]))) + 0.85, $"under the fjord at {st[i]} m");
            Assert.AreEqual(-Tunnels.SubseaDepth, h[400], 1e-9, "the full depth in the middle");
            Assert.AreEqual(20 - 0.08 * 500, h[100], 1e-9, "as deep as 8 % from the portal gets at the shore");
            for (int i = 1; i < st.Length; i++) Assert.LessOrEqual(math.abs(h[i] - h[i - 1]) / 5, 0.08 + 1e-9, "no steeper than 8 %");
            Assert.AreEqual(20 + 40 * st[1] / 4000 - 0.45, h[1], 1e-9, "under the high land the 8 % descent to the shore, not the land's cover rule");
        }

        /// <summary>
        /// A tunnel the register has deep under the sea (Nordkapptunnelen, way 5054610, down to −175 m) goes to its surveyed floor, not to −40 m; its first 100 m from either mouth stay as they were, so nothing changes at the mouths.
        /// </summary>
        [Test]
        public void UnderTheSea_TheSurveyedFloor_TheMouthsAsBefore()
        {
            var w = new RoadWay { Id = 5054610 }; w.Tags["highway"] = "trunk"; w.Tags["tunnel"] = "yes"; const int n = 418; for (int i = 0; i <= n; i++) w.Nodes.Add(new Utm33(0, i * 5));
            static float G(Utm33 p) => p.N >= 300 && p.N <= 1800 ? 0f : 20f; Assert.IsTrue(Rally.Roads.BridgeHeights.Tube(5054610, out var known), "the register's floor is in the table"); Assert.Less(System.Linq.Enumerable.Min(known.h), -150);
            double[] Floor(bool on) { bool was = Tunnels.SeaFloors; Tunnels.SeaFloors = on; try { return Tunnels.NetworkProfiles(new[] { w }, _ => false, G, RoadGraph.MinGradeGround, new HashSet<long>())[5054610].Item2; } finally { Tunnels.SeaFloors = was; } }
            var off = Floor(false); var now = Floor(true); double low = 0;
            for (int i = 0; i <= n; i++)
            {
                if (math.min(i, n - i) * 5 <= 60) Assert.AreEqual(off[i], now[i], 0.1, $"the mouth, {i * 5} m in"); Assert.LessOrEqual(now[i], off[i] + 0.3, "not above the floor it had"); low = math.min(low, now[i]);
                if (i > 0) Assert.LessOrEqual(math.abs(now[i] - now[i - 1]) / 5, Tunnels.SeaGrade + 1e-3, $"no steeper than such tunnels are built, at {i * 5} m");
            }
            Assert.AreEqual(-Tunnels.SubseaDepth, System.Linq.Enumerable.Min(off), 1, "before: the model's depth"); Assert.Less(low, -65, "as deep as the grade from the mouths reaches");
        }

        /// <summary>Two one-way tubes 4 m apart, their mouths under ground 1.8 m apart in height (62.50418, 6.12156): one floor, no step for a car at the edge of its lane; tubes 14 m apart, a wall between them, keep theirs.</summary>
        [Test]
        public void TwinTubesHaveOneFloor()
        {
            double Apart(double e, bool on)
            {
                var ways = new List<RoadWay>(); foreach (var (id, x) in new[] { (1L, 0.0), (2L, e) }) { var w = new RoadWay { Id = id }; w.Tags["highway"] = "trunk"; w.Tags["tunnel"] = "yes"; w.Tags["oneway"] = "yes"; w.Tags["lanes"] = "1"; for (int i = 0; i <= 80; i++) w.Nodes.Add(new Utm33(x, i * 5)); ways.Add(w); }
                bool was = Tunnels.TwinFloors; Tunnels.TwinFloors = on;
                try
                {
                    var p = Tunnels.NetworkProfiles(ways, _ => false, q => (q.N > 20 && q.N < 380 ? 60f : 20f) + (q.E > e / 2 ? 1.8f : 0f), RoadGraph.MinGradeGround, new HashSet<long>());
                    double most = 0; for (int i = 0; i < p[1].Item2.Length; i++) most = math.max(most, math.abs(p[1].Item2[i] - p[2].Item2[i])); return most;
                }
                finally { Tunnels.TwinFloors = was; }
            }
            Assert.Greater(Apart(4, false), 1.5, "before"); Assert.Less(Apart(4, true), 0.1, "one floor, the mouths too"); Assert.AreEqual(Apart(14, false), Apart(14, true), 1e-6, "with a wall between them each its own");
        }

        /// <summary>
        /// Ål, Hallingdal (owner 2026-12-15, 60.69710, 9.00057: "looks like a canyon along the road"): a 9 m underpass under Bergensbanen
        /// whose road out crosses Eiklesvegen and the hillside rises 10–30 m past its portal. The line through the ground out there, read
        /// at the portal, fell 4.5 m under the ground at the portal; the portal took it, and the roads meeting it were cut down to it.
        /// The ground outside is never read under the lowest ground sampled out there.
        /// </summary>
        [Test]
        public void ShortTube_GroundRisingPastThePortal_PortalStaysOnItsGround()
        {
            var w = new RoadWay { Id = 1 }; w.Tags["highway"] = "service"; w.Tags["tunnel"] = "yes";
            for (int i = 0; i <= 2; i++) w.Nodes.Add(new Utm33(0, i * 5));
            // Level at 100 m to N 25, then a hillside at 1 : 2 (the line through 10–30 m out reads 97 m at the portal).
            static float G(Utm33 p) => p.N <= 25 ? 100f : 100f + 0.5f * (float)(p.N - 25);
            var (_, h, _) = Tunnels.NetworkProfiles(new[] { w }, _ => true, G, RoadGraph.MinGradeGround, new HashSet<long>())[1];
            Assert.AreEqual(100, h[0], 1e-6, "the portal on the level side");
            Assert.AreEqual(100, h[h.Length - 1], 1e-6, "the portal under the hillside stays on its ground, not 3 m under it");
        }

        /// <summary>
        /// Ål, Hallingdal (owner 2026-12-15: "looks like a canyon along the road"): a 9 m <c>tunnel=yes</c> service way under Bergensbanen,
        /// where the DTM shows the track 1 m over the road. The tube's roof under the track sank its portals 3.5 m and the roads meeting
        /// them were cut down into a trench. With no embankment over it the underpass is drawn open, crossing the track at grade; a
        /// railway on an embankment keeps its tube.
        /// </summary>
        [Test]
        public void UnderpassUnderARailway_OnFlatGround_DrawnOpen_OnAnEmbankment_KeepsItsTube()
        {
            foreach (bool embankment in new[] { false, true })
            {
                Func<double, double, float> ground = (e, n) => embankment ? 100f + 7f * (float)math.saturate((11 - math.abs(n - 1000)) / 6) : 100f;
                FloatingOrigin.Set(new Utm33(0, 0));
                var world = new TileWorld(null, null);
                var graph = new RoadGraph();
                world.Roads = graph;
                var focus = new Utm33(RoadE, RidgeN);
                world.Scheduler.Update(focus, double2.zero, null);
                var key = TileKey.At(TileKind.Coarse, focus);
                Load(world, key, ground);
                try
                {
                    var data = new RoadGraphData();
                    data.Ways.AddRange(new[] { Way(21, 700, 985, highway: "service"), Way(22, 985, 1015, "yes", "service", step: 15), Way(23, 1015, 1300, highway: "service") });
                    var rail = new RoadWay { Id = 40 }; rail.Tags["railway"] = "rail";
                    for (double e = RoadE - 300; e <= RoadE + 300; e += 20) rail.Nodes.Add(new Utm33(e + 7, 1000));
                    data.Rails.Add(rail);
                    graph.SetTile(key, data, p => ground(p.E, p.N), null, null);
                    bool tube = graph.Nearest(new Utm33(RoadE, 1000), 3, RoadLayer.Tunnel, out _);
                    Assert.AreEqual(embankment, tube, embankment ? "under the embankment: a tube" : "on flat ground: no tube under the track");
                    if (!embankment)
                    {
                        for (double n = 900; n <= 1100; n += 10)
                        {
                            Assert.IsTrue(graph.Nearest(new Utm33(RoadE, n), 3, RoadLayer.Ground, out var r), $"the road at N {n}");
                            Assert.AreEqual(100, r.RoadY, 0.6, $"the road on its ground at N {n}, no trench");
                        }
                    }
                }
                finally { world.Dispose(); }
            }
        }

        [Test]
        public void TunnelThroughARidge_MountainStays_FloorIsTheStraightPortalLine_CarInsideOnTheFloor()
        {
            var (world, graph, lines, key) = RidgeWorld();
            try
            {
                Assert.Greater(graph.TunnelSegmentCount, 80, "the tube is registered");
                var mid = new Utm33(RoadE, RidgeN);
                Assert.IsTrue(graph.Nearest(mid, 3, RoadLayer.Tunnel, out var tn) && tn.Tunnel, "a tunnel under the crest");
                Assert.IsFalse(graph.Nearest(mid, 3, RoadLayer.Ground, out _), "and no road on the ground there");
                float y0 = Ridge(RoadE, 760), y1 = Ridge(RoadE, 1240);
                Assert.AreEqual((y0 + y1) / 2, tn.RoadY, 0.3, "the floor is the straight line between the portals, not the mountain");
                // The mountain over the tube is not carved: natural ground on the crest and over the tube near the portals.
                foreach (double n in new[] { 850.0, 1000.0, 1150.0 })
                    Assert.AreEqual(Ridge(RoadE, n), world.CarvedHeightAt(new Utm33(RoadE, n)), 0.05, $"terrain over the tunnel at N {n}");
                Assert.AreEqual(0f, world.CarveMaskAt(mid), 0.01, "the crest is not masked (trees may grow on it)");
                // The car's ground: the tunnel floor inside, the mountain for an asker above the roof.
                float floor = tn.RoadY + RoadConstants.RoadLift + RoadConstants.RoadRibbonLift + RoadConstants.RoadCrown;
                Assert.AreEqual(floor, world.HeightAt(At(RidgeN)), 1e-3, "placed in the tunnel (no reference height): on the floor");
                world.ReferenceY = floor + 0.4f;
                Assert.AreEqual(floor, world.HeightAt(At(RidgeN)), 1e-3, "a car in the tube");
                Assert.AreEqual(Surface.Asphalt, world.SurfaceAt(At(RidgeN)));
                Assert.AreEqual(0f, world.WaterAt(At(RidgeN)).Depth);
                Assert.IsTrue(world.TunnelAt(At(RidgeN), out var spot));
                Assert.AreEqual(floor, spot.Floor, 1e-3);
                Assert.AreEqual(tn.RoadY + RoadConstants.TunnelCrown(tn.Half), spot.Crown, 1e-3);
                Assert.AreEqual(RoadConstants.TunnelHalf(tn.Half), spot.Half, 1e-4);
                world.ReferenceY = Ridge(RoadE, RidgeN) + 1f;
                Assert.AreEqual(Ridge(RoadE, RidgeN), world.HeightAt(At(RidgeN)), 0.05, "a car on the crest stands on the mountain");
                Assert.IsFalse(world.TunnelAt(At(RidgeN), out _));
                world.ReferenceY = float.NaN;
                Assert.IsFalse(world.TunnelAt(At(RidgeN, RoadE + 40), out _), "beside the tube: the mountain");
                // No step where the open road meets the portal, nor across the portal plane on the floor.
                foreach (double n in new[] { 760.0, 1240.0 })
                {
                    float a = world.HeightAt(At(n - 0.3)), b = world.HeightAt(At(n + 0.3));
                    Assert.AreEqual(a, b, 0.05, $"no step at the portal N={n}");
                }
                // Carve input: every tube segment is a TunnelOnly claim.
                var segs = new List<CarveSegment>();
                graph.CollectCarveSegments(key.Bounds, key.Origin, segs);
                int tunnelOnly = 0;
                foreach (var c in segs) if ((c.Flags & CarveSegment.TunnelOnly) != 0) tunnelOnly++;
                Assert.AreEqual(graph.TunnelSegmentCount, tunnelOnly);
                // Stage walks may use the tunnel, flagged.
                Assert.IsTrue(graph.NearestLink(mid, 5, out _)?.Tunnel ?? false, "the tunnel's link is drivable (not barred) and flagged");
            }
            finally { world.Dispose(); }
        }

        [Test]
        public void CarDrivesThroughTheTunnel_OnTheFloor_InsideTheTube()
        {
            var (world, graph, _, _) = RidgeWorld();
            try
            {
                var spec = CarSpec.For(CarKind.Porsche);
                var s = CarState.Create(spec, 42);
                CarSim.Reset(ref s, spec, world, At(600), 0f);
                int inTube = 0; float worstGap = 0f, worstSide = 0f;
                for (int i = 0; i < 60 * 120 && s.Pos.z < 1400; i++)
                {
                    world.ReferenceY = s.Pos.y;   // as CarController does
                    CarSim.Step(ref s, spec, new CarInput { Throttle = 0.6f }, world, null, ReadOnlySpan<WallBox>.Empty, 1f / 60f);
                    if (world.TunnelAt(s.Pos.xz, out var spot))
                    {
                        inTube++;
                        worstGap = math.max(worstGap, math.abs(s.Pos.y - spot.Floor));
                        worstSide = math.max(worstSide, math.abs(spot.Lateral));
                    }
                }
                world.ReferenceY = float.NaN;
                Assert.Greater(s.Pos.z, 1400, "through the ridge and out");
                Assert.Greater(inTube, 300, "frames in the tube");
                Assert.Less(worstGap, 0.6f, "on the tunnel floor all the way, never up on the mountain");
                Assert.Less(worstSide, 2f, "and in the middle of the tube");
            }
            finally { world.Dispose(); }
        }

        [Test]
        public void TunnelMesh_TubeLampsPortalsAndSolidWalls_TerrainCutOnlyAtThePortals()
        {
            var (world, graph, lines, key) = RidgeWorld();
            try
            {
                var draw = TunnelMesh.Build(lines, key.Origin, p => world.BaseHeightAt(p), out var solid);
                Assert.IsNotNull(draw, "the tube is drawn");
                Assert.IsNotNull(solid, "its walls are solid");
                graph.Nearest(new Utm33(RoadE, RidgeN), 3, RoadLayer.Tunnel, out var tn);
                float crown = tn.RoadY + RoadConstants.TunnelCrown(tn.Half);
                Assert.Greater(draw.bounds.max.y, crown, "roof (and portal faces) above the crown");
                Assert.Less(draw.bounds.size.x, 2 * (RoadConstants.TunnelHalf(tn.Half) + TunnelMesh.FaceWidth) + 1, "no wider than the portal faces");
                var colours = new List<UnityEngine.Color32>(); draw.GetColors(colours);
                int lamps = 0, deep = 0;
                foreach (var c in colours) { if (c.a == 255) lamps++; else if (c.a > 200) deep++; }
                Assert.Greater(lamps, 24 * 15, "a lamp every 24 m (24 vertices each)");
                Assert.Greater(deep, 0, "inside faces deep in the tube are lamp-lit, not sun-lit");
                // 2026-12-06: each vertex carries the natural ground over it (Rally/Tunnel hides what is above it from outside).
                var uv = new List<UnityEngine.Vector2>(); draw.GetUVs(0, uv);
                var verts = draw.vertices;
                Assert.AreEqual(verts.Length, uv.Count);
                // 2026-12-12: the mouths (collars, faces, tube pieces within TunnelMesh.MouthOpen of a portal) are never hidden: the
                // terrain is cut open over them (TileWorld.PortalHoleIn).
                int mouthVerts = 0, groundVerts = 0;
                for (int i = 0; i < verts.Length; i++)
                {
                    if (uv[i].x == TunnelMesh.NeverHidden) { mouthVerts++; continue; }
                    if (groundVerts++ % 97 == 0) Assert.AreEqual(world.BaseHeightAt(new Utm33(key.Origin.E + verts[i].x, key.Origin.N + verts[i].z)), uv[i].x, 1e-3f);
                }
                Assert.Greater(mouthVerts, 0, "the mouths are never hidden");
                Assert.Greater(groundVerts, mouthVerts, "the rest of the tube carries the ground over it");
                Assert.AreEqual(TileWorld.PortalHoleIn, TunnelMesh.MouthOpen, "the tube is drawn whole exactly where the terrain is cut open at a mouth");
                Assert.AreEqual(TileWorld.PortalHoleOut, TunnelMesh.MouthOut, "a portal's room reaches as far out as the terrain is cut over its approach");
                UnityEngine.Object.DestroyImmediate(draw); UnityEngine.Object.DestroyImmediate(solid);

                // The terrain holes: only where the rock over the tube is thin (near the portals), none under the crest.
                world.UpdateTunnelHoles(new float3((float)RoadE, 60f, 700f));
                int near = world.TunnelHoleCount;
                Assert.Greater(near, 4, "pieces near the portals are cut");
                Assert.Less(near, graph.TunnelSegmentCount / 2, "the deep middle is not");
                Assert.IsFalse(world.CameraInTube);
                // In the tube (on its floor under the ridge) every thin-rock piece is cut, not only the mouths.
                var inside = FloatingOrigin.ToWorld(new Utm33(RoadE, RidgeN), tn.RoadY + 2f);
                world.UpdateTunnelHoles(new float3(inside.x, inside.y, inside.z));
                Assert.IsTrue(world.CameraInTube);
                Assert.Greater(world.TunnelHoleCount, 0);   // (fewer than from outside: the pieces are joined to runs)
                // A tube that is not on screen: no hole for it, or one sees through the hill (Ekeberg, 2026-12-27). It comes on screen: its holes at once, not with the next half-second's turn.
                int whole = world.TunnelHoleCount; bool shown = false; world.TubeDrawn = _ => shown; world.TubesChanged(); Assert.AreEqual(0, world.TunnelHoleCount, "not drawn: not cut");
                shown = true; world.TubesChanged(); Assert.AreEqual(whole, world.TunnelHoleCount, "drawn: cut in the same frame"); Assert.IsTrue(world.CameraInTube);
            }
            finally { world.Dispose(); }
        }

        /// <summary>
        /// Owner's rule: no holes in the ground. On the 8 m grid the terrain climbs to the rock over up to a cell in front of a portal; it is cut open over the road there, and beside the portal one looked
        /// in under the ground at sky and water (Tåsentunnelen, 2026-12-27). A wall stands wherever the cut goes through ground, as high as it, and nowhere else.
        /// </summary>
        [Test]
        public void ThePortalsCutIsClosedByWallsWhereItGoesThroughGround([Values(2f, 4f)] float cell)
        {
            // Portals at the foot of 20 m cliffs, half a cell (4 m) from the grid's lines: the last carved line and the first natural one lie on either side.
            static float Cliffs(double e, double n) => (float)(50 + 20 * math.saturate(math.min(n - 764, 1236 - n) / 2));
            var (world, _, _, _) = MakeWorld(Cliffs, Way(1, 404, 764), Way(2, 764, 1236, "yes", step: 8), Way(3, 1236, 1596));
            try
            {
                world.UpdateTunnelHoles(new float3((float)RoadE, 60f, 1000f));
                Assert.AreEqual(2, world.Mouths.Count, "both ends of the tube");
                float Carved(float2 q) => world.CarvedHeightAt(FloatingOrigin.ToUtm(q)); float Mask(float2 q) => world.CarveMaskAt(FloatingOrigin.ToUtm(q));
                var wall = new List<(float2 at, float road, float top)>(); int walls = 0, none = 0;
                foreach (var m in world.Mouths)
                    for (int side = -1; side <= 1; side += 2)
                    {
                        PortalWings.Points(m, side, Carved, Mask, wall);
                        Assert.AreEqual(TileWorld.TunnelHoleOverlap, math.dot(wall[0].at - m.At, m.Dir), 1e-3f, "it starts at the collar"); Assert.AreEqual(PortalWings.Out, math.dot(wall[wall.Count - 1].at - m.At, m.Dir), 0.01f, "and ends where the cut does");
                        foreach (var (at, road, top) in wall)
                        {
                            float g = Clipmap.DrawnHeight(at, cell, Carved, Mask);
                            if (float.IsNaN(top)) { none++; Assert.LessOrEqual(g, road + m.Cut, "no wall, no ground cut"); }
                            else { walls++; Assert.GreaterOrEqual(top, math.min(g, road + m.Top) - 0.01f, "as high as the ground it stands in"); }
                        }
                    }
                // The walls' mesh as the tube's shader reads it: never hidden by the ground, normals of length one.
                var drawn = world.Wings.Drawn; Assert.IsNotNull(drawn); Assert.Greater(drawn.vertexCount, 0); var over = new List<UnityEngine.Vector2>(); drawn.GetUVs(0, over); Assert.AreEqual(drawn.vertexCount, over.Count);
                foreach (var u in over) Assert.AreEqual(TunnelMesh.NeverHidden, u.x); foreach (var nr in drawn.normals) Assert.AreEqual(1f, nr.magnitude, 0.02f);
                // A tube that is not on screen (its tile's roads come later, or not at all on a phone): no hole for it, or one sees through the hill.
                Assert.Greater(world.TunnelHoleCount, 0); world.TubeDrawn = _ => false; world.HolesAgain(); world.UpdateTunnelHoles(new float3((float)RoadE, 60f, 1000f));
                Assert.AreEqual(0, world.TunnelHoleCount); Assert.AreEqual(0, world.Mouths.Count); world.TubeDrawn = _ => true; world.HolesAgain(); world.UpdateTunnelHoles(new float3((float)RoadE, 60f, 1000f)); Assert.AreEqual(2, world.Mouths.Count);
                Assert.Greater(walls, 3, "ground is cut here (else this shows nothing)"); Assert.Greater(none, 3, "and further out there is none");
            }
            finally { world.Dispose(); }
        }

        /// <summary>A slip road 6 m up runs beside the mouth (Tåsentunnelen): the cut ends at its edge, nothing is cut away under a road, and on the other side it is as wide as the tube.</summary>
        [Test]
        public void TheCutEndsAtARoadBesideTheMouth()
        {
            var ramp = new RoadHit { Id = 2, RoadY = 56, Half = 2.5f, Tangent = new double2(0, 1) }; var own = new RoadHit { Id = 1, RoadY = 50, Half = 3.5f, Tangent = new double2(0, 1) };
            FloatingOrigin.Set(new Utm33(0, 0));
            var m = PortalWings.MouthAt(new TwoRoads { Own = own, OwnE = 0, Other = ramp, OtherE = 8 }, new float2(0, 100), new float2(0, -1), 50, 5.5f, RoadConstants.FlatHalf(3.5f), 7);
            float edge = 8 - RoadConstants.FlatHalf(2.5f);   // the way out is south: east is its left
            Assert.AreEqual(math.max(edge, RoadConstants.FlatHalf(3.5f)), m.Left, 0.01f); Assert.AreEqual(math.max(5.5f, RoadConstants.FlatHalf(3.5f) + PortalWings.Clear), m.Right, 0.01f); Assert.Less(m.Left, 5.5f);
            var (a, h) = m.RoadHole; Assert.AreEqual((m.Left - m.Right) / 2, a.x, 0.01f, "the cut's middle moves away from the ramp"); Assert.AreEqual((m.Left + m.Right) / 2, h.z, 0.01f); Assert.AreEqual(5.5f, m.MouthHole.b.z);
            // A road wider than the tube: the walls stand off its shoulders.
            var wide = PortalWings.MouthAt(new TwoRoads { Own = new RoadHit { Id = 1, RoadY = 50, Half = 5.5f, Tangent = new double2(0, 1) }, OwnE = 0, Other = ramp, OtherE = 50 }, new float2(0, 100), new float2(0, -1), 50, 5.5f, 5.5f, 7);
            Assert.AreEqual(RoadConstants.FlatHalf(5.5f) + PortalWings.Clear, wide.Left, 0.01f); Assert.AreEqual(wide.Left, wide.Right, 0.01f);
        }

        /// <summary>Who stands on the road before a portal, lower than its face, sees into the tube: it is whole for him. Not from above, from beside, or from behind.</summary>
        [Test]
        public void ADriverBeforeThePortalLooksIntoTheTube()
        {
            FloatingOrigin.Set(new Utm33(0, 0)); var pieces = new List<TunnelPiece> { new TunnelPiece { A = new double2(0, 100), B = new double2(0, 105), Ya = 50, Yb = 50, Half = 3.5f, PortalA = true } };
            bool At(float x, float y, float z) => TileWorld.LooksIn(new float3(x, y, z), pieces);
            Assert.IsTrue(At(0, 51.5f, 60)); Assert.IsTrue(At(2, 52, -100)); Assert.IsFalse(At(0, 62, 60), "from a hill he would see the shells of all tubes round about"); Assert.IsFalse(At(60, 51.5f, 60));
            Assert.IsTrue(At(0, 50 + 0.045f * 120 + 2.5f, -20), "down a road that falls to the mouth (Økerntunnelen)"); Assert.IsFalse(At(0, 85, -20), "not from a hill that far off either");
            Assert.IsFalse(At(0, 51.5f, 130), "behind the portal, on the mountain's side"); Assert.IsFalse(At(0, 51.5f, -200), "too far");
        }

        /// <summary>Two straight roads north, at <see cref="OwnE"/> and <see cref="OtherE"/>.</summary>
        sealed class TwoRoads : IRoadQuery
        {
            public RoadHit Own, Other; public double OwnE, OtherE;
            public bool Nearest(Utm33 p, double limit, RoadLayer layer, out RoadHit hit)
            {
                double a = math.abs(p.E - OwnE), b = math.abs(p.E - OtherE); hit = a <= b ? Own : Other; hit.Distance = math.min(a, b); hit.Point = new double2(a <= b ? OwnE : OtherE, p.N); return hit.Distance <= limit;
            }
            public bool Nearest(Utm33 p, double limit, out RoadHit hit) => Nearest(p, limit, RoadLayer.Any, out hit);
            public bool AnyNear(Utm33 p, double limit) => true; public int BridgeSegmentCount => 0; public int TunnelSegmentCount => 0; public int Version => 0;
            public void TunnelSegmentsNear(Utm33 p, double radius, List<TunnelPiece> output) { }
            public double CellSize => 48; public void CollectCarveSegments(Bounds25833 bounds, Utm33 origin, List<CarveSegment> output) { } public void PointsNear(Utm33 p, double radius, List<Utm33> output) { }
        }

        /// <summary>
        /// From inside, a tube under low ground is open all the way: the shader takes 48 holes, and one for every 5 m piece gave out part of the way in; from there on grass stood across the road
        /// (Tåsentunnelen, 2026-12-28).
        /// </summary>
        [Test]
        public void ALongTubeUnderLowGroundIsOpenToItsEnd()
        {
            var (world, graph, _, _) = MakeWorld((e, n) => (float)(50 + 4 * math.saturate(math.min(n - 504, 1496 - n) / 20)), Way(1, 404, 504), Way(2, 504, 1496, "yes", step: 8), Way(3, 1496, 1596));
            try
            {
                Assert.Greater(graph.TunnelSegmentCount, TileWorld.MaxTunnelHoles, "more pieces than holes (else this shows nothing)");
                float3 At(double n, float up) { Assert.IsTrue(graph.Nearest(new Utm33(RoadE, n), 16, RoadLayer.Tunnel, out var h)); return FloatingOrigin.ToWorld(new Utm33(RoadE, n), h.RoadY + up); }
                world.UpdateTunnelHoles(At(540, 2)); Assert.IsTrue(world.CameraInTube); Assert.LessOrEqual(world.TunnelHoleCount, TileWorld.MaxTunnelHoles);
                for (double n = 520; n < 1490; n += 10) Assert.IsTrue(world.GroundCut(At(n, 2)), $"ground across the tube {n - 540:0} m ahead");
            }
            finally { world.Dispose(); }
        }

        [Test]
        public void TunnelAcrossATileBorder_AnyLoadOrder_SameFloorSameGround([Values(0, 1, 2, 3)] int order)
        {
            // A 1.2 km tunnel under a ridge on the border between two coarse tiles (N 2048).
            double ridgeN = 2048, e0 = 1100;
            Func<double, double, float> ground = (e, n) => { double x = (n - ridgeN) / 300; return (float)(80 + 30 * math.sin(e / 400) + 250 * math.exp(-x * x)); };
            var keys = new[] { new TileKey(TileKind.Coarse, 0, 0), new TileKey(TileKind.Coarse, 0, 1) };
            RoadGraphData Data()
            {
                var d = new RoadGraphData();
                d.Ways.Add(Way(1, 600, 1448, e: e0)); d.Ways.Add(Way(2, 1448, 2648, "yes", e: e0)); d.Ways.Add(Way(3, 2648, 3500, e: e0));
                return d;
            }
            var orders = new[] { "D0 D1 R0 R1", "D1 R1 D0 R0", "D0 R0 D1 R1", "D1 D0 R1 R0" };
            (float[] floor, float[][] carved) Run(string events)
            {
                FloatingOrigin.Set(new Utm33(0, 0));
                var world = new TileWorld(null, null);
                try
                {
                    world.Scheduler.Update(new Utm33(e0, ridgeN), double2.zero, null);
                    var roads = new RoadGraph(); world.Roads = roads;
                    foreach (var ev in events.Split(' '))
                    {
                        int k = ev[1] - '0';
                        if (ev[0] == 'D') { Load(world, keys[k], ground); continue; }
                        // The region network reads the region's own natural ground (RoadGround), not the tiles loaded so far.
                        roads.SetTile(keys[k], Data(), p => ground(p.E, p.N));
                        world.RecarveWithin(new Bounds25833(-500, -500, 3000, 5000));
                    }
                    var floor = new List<float>();
                    for (double n = 1300; n <= 2800; n += 25) floor.Add(world.HeightAt(At(n, e0)));
                    return (floor.ToArray(), new[] { world.Tiles[keys[0]].Grid.Heights.ToArray(), world.Tiles[keys[1]].Grid.Heights.ToArray() });
                }
                finally { world.Dispose(); }
            }
            var (refFloor, refCarved) = Run(orders[0]);
            var (floorGot, carvedGot) = Run(orders[order]);
            for (int i = 0; i < refFloor.Length; i++) Assert.AreEqual(refFloor[i], floorGot[i], 0.05, $"order '{orders[order]}': floor at N {1300 + 25 * i}");
            for (int t = 0; t < 2; t++)
                for (int k = 0; k < refCarved[t].Length; k++)
                    Assert.AreEqual(refCarved[t][k], carvedGot[t][k], 0.05, $"order '{orders[order]}', tile {keys[t]}: carved sample {k}");
            // And it is a tube: straight between the portals, under the 330 m crest.
            float p0 = ground(e0, 1448), p1 = ground(e0, 2648);
            int crest = (int)((2048 - 1300) / 25);
            Assert.AreEqual((p0 + p1) / 2, refFloor[crest], 1.0, "the floor under the crest is the portal line");
        }

        [Test]
        public void OverpassBridge_RoadUnderItCarvedAndDrivable_DeckDrivableOverIt()
        {
            // An east–west road at 100 m crosses under a north–south bridge whose approaches run on 6 m embankments.
            // The DTM under the bridge dips 1.5 m below the road (as bridge-free DTMs often do): the road there must be carved.
            const double crossN = 1000;
            Func<double, double, float> ground = (e, n) =>
            {
                double dx = math.abs(e - RoadE), dn = math.abs(n - crossN);
                if (dx < 15 && dn < 20) return 98.5f;                                                   // the dip under the bridge
                if (dx < 12 && dn >= 30) return (float)(100 + 6 * (1 - math.saturate((dn - 30) / 200)));   // the embankments
                return 100f;
            };
            var under = new RoadWay { Id = 10 }; under.Tags["highway"] = "secondary";
            for (double e = RoadE - 400; e <= RoadE + 400; e += 10) under.Nodes.Add(new Utm33(e, crossN));
            var southApp = Way(11, 600, 970); var bridge = Way(12, 970, 1030); bridge.Tags["bridge"] = "yes"; bridge.Tags["layer"] = "1";
            var northApp = Way(13, 1030, 1400);
            var (world, graph, _, _) = MakeWorld(ground, under, southApp, bridge, northApp);
            try
            {
                var x = new Utm33(RoadE, crossN);
                Assert.IsTrue(graph.Nearest(x, 3, RoadLayer.Deck, out var deck) && deck.Id == 12, "the bridge deck over the road");
                Assert.IsTrue(graph.Nearest(new Utm33(RoadE + 8, crossN), 3, RoadLayer.Ground, out var road) && road.Id == 10, "the road under it");
                Assert.Greater(deck.RoadY - road.RoadY, RoadConstants.PassOver, "the deck passes over the road (no junction)");
                Assert.AreEqual(road.RoadY, 100, 0.6, "the road keeps its own grade under the bridge");
                // Under the deck the road is carved (a road at a different height takes nothing from the bridge's claim).
                Assert.IsTrue(graph.Nearest(new Utm33(RoadE - 2, crossN + 4), 6, RoadLayer.Ground, out var roadW));
                float carved = world.CarvedHeightAt(new Utm33(RoadE - 2, crossN + 4));   // on the road, nearer the deck's centre line than the road's (old code: the deck's claim, natural)
                // (A coarse-only tile: its carve sits CarveMargin under the road's terrace.)
                Assert.AreEqual(roadW.RoadY + RoadConstants.RoadLift + RoadConstants.CarveLift - RoadConstants.CarveMargin, carved, 0.1, "the road's flat band under the deck, not the 1.5 m dip");
                // A car on the road under the bridge drives on the road; a car on the deck on the deck.
                Assert.IsTrue(graph.Nearest(new Utm33(RoadE - 2, crossN + 4), 6, RoadLayer.Ground, out var road2));
                world.ReferenceY = road2.RoadY + 0.5f;
                Assert.AreEqual(road2.RoadY + RoadConstants.RoadLift + RoadConstants.RoadRibbonLift + RoadConstants.RoadCrown, world.HeightAt(At(crossN + 4, RoadE - 2)), 0.05, "under the deck: the road");
                world.ReferenceY = deck.RoadY + 0.5f;
                Assert.AreEqual(deck.RoadY + RoadConstants.RoadLift + RoadConstants.RoadRibbonLift + RoadConstants.RoadCrown, world.HeightAt(At(crossN)), 0.05, "on the deck: the deck");
                world.ReferenceY = float.NaN;
            }
            finally { world.Dispose(); }
        }

        [Test]
        public void ValleyBridge_StraightBankToBank_OnPiers_ValleyNotCarved()
        {
            // A tagged bridge over a dry 30 m deep, 200 m wide valley.
            Func<double, double, float> ground = (e, n) => { double d = math.abs(n - RidgeN); return (float)(d < 80 ? 70 : d < 100 ? 70 + (d - 80) * 1.5 : 100); };
            var bridge = Way(2, 890, 1110); bridge.Tags["bridge"] = "viaduct";
            var (world, graph, lines, key) = MakeWorld(ground, Way(1, 500, 890), bridge, Way(3, 1110, 1500));
            try
            {
                Assert.IsTrue(graph.Nearest(new Utm33(RoadE, RidgeN), 3, RoadLayer.Deck, out var deck));
                Assert.AreEqual(101, deck.RoadY, 1.5, "the deck runs bank to bank (plus its arch), not down into the valley");
                Assert.AreEqual(70, world.CarvedHeightAt(new Utm33(RoadE, RidgeN)), 0.05, "the valley floor under it is not carved");
                var draw = BridgeMesh.Build(lines, key.Origin, p => world.BaseHeightAt(p), out var solid, key.Bounds);
                Assert.IsNotNull(draw);
                Assert.Less(draw.bounds.min.y, 71f, "piers stand on the valley floor");
                UnityEngine.Object.DestroyImmediate(draw); if (solid != null) UnityEngine.Object.DestroyImmediate(solid);
            }
            finally { world.Dispose(); }
        }
            /// <summary>The floor of the tube ways <paramref name="ids"/> at N <paramref name="n"/> (linear between their samples), and whether a portal sample lies within 1 m.</summary>
        static (float y, bool portal) FloorAt(List<RoadPolyline> lines, double n, double e = RoadE, params long[] ids)
        {
            float best = float.NaN; double bestD = double.PositiveInfinity; bool portal = false;
            foreach (var l in lines)
            {
                if (Array.IndexOf(ids, l.Id) < 0) continue;
                var s = l.Samples;
                for (int i = 0; i < s.Count; i++)
                {
                    if (math.distance(s[i].P, new double2(e, n)) < 1 && s[i].Portal) portal = true;
                    if (i + 1 >= s.Count) continue;
                    double2 a = s[i].P, b = s[i + 1].P, ab = b - a;
                    double t = math.saturate(math.dot(new double2(e, n) - a, ab) / math.max(1e-9, math.lengthsq(ab)));
                    double d = math.distance(a + ab * t, new double2(e, n));
                    if (d < bestD) { bestD = d; best = math.lerp(s[i].RoadY, s[i + 1].RoadY, (float)t); }
                }
            }
            return (best, portal);
        }

        /// <summary>
        /// Stavanger, Buøy (seed 11f8d5f90a4b06d0, 2026-12-09): Hundvågtunnelen is mapped as a dozen tube ways that meet under
        /// Buøy (OSM 1176299262 / 192602765 at a node 20 m from Buøy ring, the underground junction with 163128936 / 759462448 /
        /// 1176299263). Each way was graded alone, its ends taken as portals on the ground, so the "tunnel" came up to the surface
        /// at every joint and crossed Buøy ring and the streets over it at their level without a junction. A tube split into
        /// ways is one tube: no portal where only tubes meet, the floor the straight line between the real portals (the same as
        /// the unsplit way), and a street crossing over the joint keeps the mountain between it and the tube.
        /// </summary>
        [Test]
        public void TunnelSplitIntoWays_IsOneTube_NoPortalAtTheJoint_StreetOverItKeepsItsLevel()
        {
            var (w1, _, single, _) = RidgeWorld();
            w1.Dispose();
            // The same tube in two ways meeting under the crest, and a street along the crest over the joint (no shared node).
            var street = new RoadWay { Id = 9 }; street.Tags["highway"] = "residential";
            for (double e = RoadE - 300; e <= RoadE + 300 + 1e-6; e += 10) street.Nodes.Add(new Utm33(e, RidgeN + 7));
            var (world, graph, lines, _) = MakeWorld(Ridge, Way(1, 400, 760), Way(2, 760, 1000, "yes"), Way(4, 1000, 1240, "yes"), Way(3, 1240, 1600), street);
            try
            {
                foreach (double n in new[] { 780.0, 900.0, 995.0, 1000.0, 1005.0, 1100.0, 1220.0 })
                {
                    float one = FloorAt(single, n, RoadE, 2).y, two = FloorAt(lines, n, RoadE, 2, 4).y;
                    Assert.AreEqual(one, two, 0.01f, $"the split tube's floor at N {n} is the unsplit tube's");
                }
                var (joint, portal) = FloorAt(lines, RidgeN, RoadE, 2, 4);
                Assert.IsFalse(portal, "no portal where two tube ways meet");
                Assert.Less(joint, Ridge(RoadE, RidgeN) - 50, "the joint is deep under the crest, not on it");
                Assert.IsTrue(graph.Nearest(new Utm33(RoadE, RidgeN + 7), 3, RoadLayer.Ground, out var over) && over.Id == 9, "the street over the joint");
                Assert.Greater(over.RoadY - joint, RoadConstants.TunnelCrown(over.Half) + 4, "the street passes high over the tube");
                Assert.AreEqual(Ridge(RoadE, RidgeN + 7), over.RoadY, 1.0, "and keeps the crest's level (not pulled to the tube)");
                // The tube's carve claim stays natural all along, the joint too.
                Assert.AreEqual(Ridge(RoadE, 900), world.CarvedHeightAt(new Utm33(RoadE, 900)), 0.05, "terrain over the tube");
            }
            finally { world.Dispose(); }
        }

        /// <summary>
        /// An underground junction (Buøy's: three tube ways meeting at one node with no road above): one floor height at the
        /// node, the weighted mean of the straight lines from the three real portals (a Laplace solve on the tube graph), no portal
        /// there, and under the sea the joint goes down with the tube instead of coming back up to the straight line.
        /// </summary>
        [Test]
        public void UndergroundJunction_ThreeTubes_OneFloorHeight_NoPortal_SubseaJointStaysDeep()
        {
            // A dome 100 m high on a plain at 50 m; the three tubes leave it south, north and east, 300 m from the junction.
            static float Dome(double e, double n) { double r2 = ((e - RoadE) * (e - RoadE) + (n - RidgeN) * (n - RidgeN)) / (200.0 * 200.0); return (float)(50 + 100 * math.exp(-r2)); }
            var east = new RoadWay { Id = 6 }; east.Tags["highway"] = "secondary"; east.Tags["tunnel"] = "yes"; east.Tags["layer"] = "-1";
            for (double e = RoadE; e <= RoadE + 300 + 1e-6; e += 10) east.Nodes.Add(new Utm33(e, RidgeN));
            var eastOut = new RoadWay { Id = 7 }; eastOut.Tags["highway"] = "secondary";
            for (double e = RoadE + 300; e <= RoadE + 600 + 1e-6; e += 10) eastOut.Nodes.Add(new Utm33(e, RidgeN));
            var (world, _, lines, _) = MakeWorld(Dome, Way(1, 400, 700), Way(2, 700, 1000, "yes"), Way(4, 1000, 1300, "yes"), Way(3, 1300, 1600), east, eastOut);
            try
            {
                float ys = FloorAt(lines, 1000 - 0.01, RoadE, 2).y, yn = FloorAt(lines, 1000 + 0.01, RoadE, 4).y, ye = FloorAt(lines, RidgeN, RoadE + 0.01, 6).y;
                Assert.AreEqual(ys, yn, 0.01f, "south and north tubes meet at one height");
                Assert.AreEqual(ys, ye, 0.01f, "the east tube too");
                Assert.IsFalse(FloorAt(lines, RidgeN, RoadE, 2, 4, 6).portal, "no portal at the underground junction");
                float ps = FloorAt(lines, 700, RoadE, 2).y, pn = FloorAt(lines, 1300, RoadE, 4).y, pe = FloorAt(lines, RidgeN, RoadE + 300, 6).y;
                Assert.AreEqual((ps + pn + pe) / 3, ys, 0.05f, "equal lengths: the mean of the three portals");
                Assert.Less(ys, Dome(RoadE, RidgeN) - 80, "deep under the dome");
            }
            finally { world.Dispose(); }
            // Under a fjord: land at 20 m north and south, sea (DTM 0) from N 800 to 1400, the tube split at N 1100 mid-fjord.
            static float Fjord(double e, double n) => n > 800 && n < 1400 ? 0f : 20f;
            var (w2, _, split, _) = MakeWorld(Fjord, Way(1, 400, 600), Way(2, 600, 1100, "yes"), Way(4, 1100, 1600, "yes"), Way(3, 1600, 1800));
            var (w3, _, whole, _) = MakeWorld(Fjord, Way(1, 400, 600), Way(2, 600, 1600, "yes"), Way(3, 1600, 1800));
            try
            {
                foreach (double n in new[] { 700.0, 900.0, 1050.0, 1100.0, 1150.0, 1300.0, 1500.0 })
                    Assert.AreEqual(FloorAt(whole, n, RoadE, 2).y, FloorAt(split, n, RoadE, 2, 4).y, 0.01f, $"split under the fjord: the whole tube's floor at N {n}");
                Assert.Less(FloorAt(split, 1100, RoadE, 2, 4).y, -15f, "the joint mid-fjord as deep as 8 % from both portals gets (not back up at the portals' line)");
            }
            finally { w2.Dispose(); w3.Dispose(); }
        }
            /// <summary>
        /// Stavanger, Buøy (2026-12-09): Pyntesund bru (OSM 1176299404, bridge=yes layer=2) was graded from the DTM alone, 1.0–3.0 m
        /// over Smaleveien, Engøyklubben and a service road passing under it (no shared node), so the car on the service road got
        /// the deck as its ground. A tagged bridge over a road keeps the norm headroom (<see cref="RoadConstants.OverpassClearance"/>
        /// under the slab, N100) over it: the deck is lifted there with ramps, and the approaches rise to it in the network fit;
        /// the road under it keeps its own grade and its carve, and a car on it drives on it.
        /// </summary>
        [Test]
        public void OverpassBridge_OnFlatGround_DeckKeepsTheHeadroomOverTheRoadUnderIt_RoadKeepsItsLevel()
        {
            const double crossN = 1000;
            Func<double, double, float> flat = (e, n) => 100f;   // no embankments in the DTM: the deck alone would lie 1 m over the road
            var under = new RoadWay { Id = 10 }; under.Tags["highway"] = "service";
            for (double e = RoadE - 400; e <= RoadE + 400; e += 10) under.Nodes.Add(new Utm33(e, crossN));
            var southApp = Way(11, 500, 960); var bridge = Way(12, 960, 1040); bridge.Tags["bridge"] = "yes"; bridge.Tags["layer"] = "2";
            var northApp = Way(13, 1040, 1500);
            var (world, graph, lines, _) = MakeWorld(flat, under, southApp, bridge, northApp);
            try
            {
                var x = new Utm33(RoadE, crossN);
                Assert.IsTrue(graph.Nearest(x, 3, RoadLayer.Deck, out var deck) && deck.Id == 12, "the bridge deck over the road");
                Assert.IsTrue(graph.Nearest(new Utm33(RoadE + 8, crossN), 3, RoadLayer.Ground, out var road) && road.Id == 10, "the road under it");
                Assert.GreaterOrEqual(deck.RoadY - road.RoadY, RoadConstants.OverpassClearance + RoadConstants.DeckThickness - 0.05f, "the norm headroom under the slab");
                Assert.AreEqual(100, road.RoadY, 0.3, "the road under the bridge keeps its level (not lifted to the deck)");
                // No step and no ramp steeper than 8 % from the approaches onto the deck.
                foreach (var l in lines)
                {
                    if (l.Id < 11 || l.Id > 13) continue;
                    for (int i = 1; i < l.Samples.Count; i++)
                    {
                        float ds = l.Samples[i].S - l.Samples[i - 1].S;
                        if (ds > 0.5f) Assert.LessOrEqual(math.abs(l.Samples[i].RoadY - l.Samples[i - 1].RoadY) / ds, 0.08f, $"grade on way {l.Id} at S {l.Samples[i].S}: " + string.Join(" ", l.Samples.ConvertAll(q => $"{q.S:0}:{q.RoadY:0.00}")));
                    }
                }
                float southEnd = lines.Find(l => l.Id == 11).Samples[^1].RoadY, deckStart = lines.Find(l => l.Id == 12).Samples[0].RoadY;
                Assert.AreEqual(deckStart, southEnd, 0.01f, "the approach meets the deck end");
                // The car on the road under the deck drives on the road; on the deck on the deck.
                world.ReferenceY = road.RoadY + 0.5f;
                Assert.AreEqual(road.RoadY + RoadConstants.RoadLift + RoadConstants.RoadRibbonLift + RoadConstants.RoadCrown, world.HeightAt(At(crossN, RoadE + 3)), 0.05, "under the deck: the road");
                world.ReferenceY = deck.RoadY + 0.5f;
                Assert.AreEqual(deck.RoadY + RoadConstants.RoadLift + RoadConstants.RoadRibbonLift + RoadConstants.RoadCrown, world.HeightAt(At(crossN)), 0.05, "on the deck: the deck");
                world.ReferenceY = float.NaN;
                // The road under it is carved to its own band under the deck (the deck is far above: no claim on it).
                Assert.AreEqual(road.RoadY + RoadConstants.RoadLift + RoadConstants.CarveLift - RoadConstants.CarveMargin, world.CarvedHeightAt(new Utm33(RoadE - 2, crossN + 2)), 0.1, "the road's band under the deck");
            }
            finally { world.Dispose(); }
        }


        /// <summary>
        /// Nygård, E18 at Gjerstad (owner 2026-12-14: "the tunnel ... is laid too high and blocks the crossing road"): a service road passes
        /// under the E18's two carriageways through a 24 m <c>tunnel=yes layer=-1</c> way whose ends lie on the embankment (the DTM bridges
        /// the underpass, as laser DTMs do). The tube took its portals' ground and stood 1.5 m under the E18, its roof through the road.
        /// A road crossing over a tube without a shared node keeps the tube's crown <see cref="Tunnels.UnderpassRoof"/> under it; the
        /// portals move down with it, the approaches meet them with no step, and the E18 keeps its level.
        /// </summary>
        [Test]
        public void Underpass_UnderAnEmbankmentRoad_RoofStaysUnderTheRoad_PortalsDown_E18KeepsItsLevel()
        {
            // A 5.5 m embankment (top 101.5 m for |n − 1000| < 12) across a plain at 96 m to the south and rising ground at 100 m to the north
            // (Nygård: the service road comes down from Gamle Sørlandske), so the ground outside the north portal is high too.
            Func<double, double, float> bank = (e, n) => (float)(n >= 1000 ? 100 + 1.5 * math.saturate((1022 - n) / 10) : 96 + 5.5 * math.saturate((n - 978) / 10));
            RoadWay Trunk(long id, double n)
            {
                var w = new RoadWay { Id = id }; w.Tags["highway"] = "trunk";
                for (double e = RoadE - 400; e <= RoadE + 400; e += 10) w.Nodes.Add(new Utm33(e + 3, n));   // nodes off the service road's line
                return w;
            }
            var south = Way(21, 700, 988, highway: "service"); var tube = Way(22, 988, 1012, "yes", "service", step: 12); var north = Way(23, 1012, 1300, highway: "service");
            var (world, graph, lines, _) = MakeWorld(bank, Trunk(31, 995), Trunk(32, 1005), south, tube, north);
            try
            {
                foreach (double n in new[] { 995.0, 1005.0 })
                {
                    Assert.IsTrue(graph.Nearest(new Utm33(RoadE, n), 3, RoadLayer.Tunnel, out var t) && t.Id == 22, $"the tube at N {n}");
                    Assert.IsTrue(graph.Nearest(new Utm33(RoadE + 20, n), 3, RoadLayer.Ground, out var r) && (r.Id == 31 || r.Id == 32), $"the E18 at N {n}");
                    float roof = t.RoadY + RoadConstants.TunnelCrown(t.Half);
                    Assert.LessOrEqual(roof, r.RoadY - Tunnels.UnderpassRoof + 0.05, $"the tube's crown under the E18 at N {n}: floor {t.RoadY:0.00}, E18 {r.RoadY:0.00}");
                    Assert.AreEqual(102.0, r.RoadY, 0.3, "the E18 keeps its level on the embankment (+ its mound)");
                }
                float southEnd = lines.FindLast(l => l.Id == 21).Samples[^1].RoadY, tubeStart = lines.Find(l => l.Id == 22).Samples[0].RoadY;
                float northStart = lines.Find(l => l.Id == 23).Samples[0].RoadY, tubeEnd = lines.Find(l => l.Id == 22).Samples[^1].RoadY;
                Assert.AreEqual(tubeStart, southEnd, 0.01f, "the south approach meets the portal");
                Assert.AreEqual(tubeEnd, northStart, 0.01f, "the north approach meets the portal");
                Assert.Less(tubeStart, 98f, "the south portal is down at the underpass, not on the embankment");
                Assert.Less(tubeEnd, 98f, "the north portal too, under the rising ground there (the approach comes down to it)");
            }
            finally { world.Dispose(); }
        }

        /// <summary>
        /// Lillehammer, the E6 over the Mesna junction (owner 2026-12-15: "bridge ... should be at road level"): the deck is four
        /// <c>bridge=yes</c> ways end to end and a ramp passes under one of them. Graded way by way, that way was lifted for headroom and its
        /// neighbours stayed on the ground: a 4.6 m step at each joint. The chain is one deck: no step anywhere along it.
        /// </summary>
        [Test]
        public void BridgeSplitIntoWays_OverARoad_IsOneDeck_NoStepAtTheJoints()
        {
            Func<double, double, float> flat = (e, n) => 100f;
            var under = new RoadWay { Id = 10 }; under.Tags["highway"] = "trunk_link";
            for (double e = RoadE - 300; e <= RoadE + 300; e += 10) under.Nodes.Add(new Utm33(e + 3, 1000));
            var south = Way(11, 600, 960, highway: "trunk"); var north = Way(15, 1040, 1400, highway: "trunk");
            var b1 = Way(12, 960, 990, highway: "trunk"); var b2 = Way(13, 1010, 990, highway: "trunk"); var b3 = Way(14, 1010, 1040, highway: "trunk");
            foreach (var b in new[] { b1, b2, b3 }) { b.Tags["bridge"] = "yes"; b.Tags["layer"] = "1"; }
            var (world, graph, _, _) = MakeWorld(flat, under, south, b1, b2, b3, north);
            try
            {
                Assert.IsTrue(graph.Nearest(new Utm33(RoadE, 1000), 3, RoadLayer.Deck, out var deck) && deck.Id == 13, "the middle deck way over the ramp");
                Assert.Greater(deck.RoadY - 100, RoadConstants.PassOver, "the deck passes over the ramp");
                float prev = float.NaN;
                for (double n = 961; n <= 1039; n += 1)
                {
                    Assert.IsTrue(graph.Nearest(new Utm33(RoadE, n), 3, RoadLayer.Deck, out var d), $"the deck at N {n}");
                    if (!float.IsNaN(prev)) Assert.Less(math.abs(d.RoadY - prev), 0.3f, $"no step along the deck at N {n} (way {d.Id}): {prev:0.00} -> {d.RoadY:0.00}");
                    prev = d.RoadY;
                }
            }
            finally { world.Dispose(); }
        }

        /// <summary>
        /// Oslo, Ring 3 Storoveien at Sinsen (owner 2026-12-20: "Huge bump in road", tasks/test_spots.md): one bridge way ends where the
        /// trunk and a slip road both start, all three on the bridge. Graded way by way, the deck over the road under it was lifted for
        /// headroom and the trunk beyond came down to the ground at the shared node: the car met a 70 % ramp in the last metres. Every deck
        /// at a split on the bridge ends at the split's one height (the highest of their own ends, RoadNetwork.DeckSplit).
        /// </summary>
        [Test]
        public void BridgeSplittingOnTheDeck_OverARoad_NoStepThroughTheSplit_BranchStartsAtTheDeck()
        {
            Func<double, double, float> flat = (e, n) => 100f;
            var under = new RoadWay { Id = 10 }; under.Tags["highway"] = "trunk_link";
            for (double e = RoadE - 300; e <= RoadE + 300; e += 10) under.Nodes.Add(new Utm33(e + 3, 1000));
            var south = Way(11, 600, 960, highway: "trunk"); var north = Way(15, 1040, 1400, highway: "trunk");
            var b1 = Way(12, 960, 990, highway: "trunk"); var b2 = Way(13, 990, 1010, highway: "trunk"); var b3 = Way(14, 1010, 1040, highway: "trunk");
            // The slip road leaves the split 20° to the east, on the bridge for 80 m, then on the ground.
            double2 dir = new double2(math.sin(math.radians(20)), math.cos(math.radians(20)));
            var link = new RoadWay { Id = 16 }; link.Tags["highway"] = "trunk_link";
            for (double d = 0; d <= 80 + 1e-6; d += 10) link.Nodes.Add(new Utm33(RoadE + dir.x * d, 1010 + dir.y * d));
            var linkOn = new RoadWay { Id = 17 }; linkOn.Tags["highway"] = "trunk_link";
            for (double d = 80; d <= 380 + 1e-6; d += 10) linkOn.Nodes.Add(new Utm33(RoadE + dir.x * d, 1010 + dir.y * d));
            foreach (var b in new[] { b1, b2, b3, link }) { b.Tags["bridge"] = "yes"; b.Tags["layer"] = "1"; }
            var (world, graph, lines, _) = MakeWorld(flat, under, south, b1, b2, b3, north, link, linkOn);
            try
            {
                Assert.IsTrue(graph.Nearest(new Utm33(RoadE, 1000), 3, RoadLayer.Deck, out var deck) && deck.Id == 13, "the deck way over the ramp");
                Assert.Greater(deck.RoadY - 100, RoadConstants.PassOver, "the deck passes over the ramp");
                float prev = float.NaN;
                for (double n = 961; n <= 1039; n += 1)
                {
                    Assert.IsTrue(graph.Nearest(new Utm33(RoadE, n), 1.5, RoadLayer.Deck, out var d), $"the deck at N {n}");
                    if (!float.IsNaN(prev)) Assert.Less(math.abs(d.RoadY - prev), 0.3f, $"no step along the deck at N {n} (way {d.Id}): {prev:0.00} -> {d.RoadY:0.00}");
                    prev = d.RoadY;
                }
                float split = lines.Find(l => l.Id == 13).Samples[^1].RoadY;
                Assert.AreEqual(split, lines.Find(l => l.Id == 14).Samples[0].RoadY, 0.05f, "the trunk goes on from the deck's end");
                var ls = lines.Find(l => l.Id == 16).Samples;
                Assert.AreEqual(split, ls[0].RoadY, 0.05f, "the slip road starts at the deck's height");
                for (int i = 1; i < ls.Count; i++)
                {
                    float ds = math.max(0.1f, ls[i].S - ls[i - 1].S);
                    // At the split it runs on level with the deck; further on it comes down to the ground at its far end (an 80 m deck).
                    Assert.Less(math.abs(ls[i].RoadY - ls[i - 1].RoadY) / ds, ls[i].S <= 20 ? 0.08f : 0.15f, $"the slip road's deck has no ramp at {ls[i].S:0.0} m: {ls[i - 1].RoadY:0.00} -> {ls[i].RoadY:0.00}");
                }
            }
            finally { world.Dispose(); }
        }

        /// <summary>
        /// Oslo, Nylandsveien over the tracks at Oslo S (2026-12-20, found surveying the Storoveien report): two splits on the bridge
        /// 8 m apart, the first at the end of a deck lifted over a road, the second where only low decks meet. Each split at its own
        /// highest deck end put them 4–6 m apart: the 8 m deck between them was a ramp. A lower split is raised to within
        /// <see cref="RoadNetwork.SplitGrade"/> of a higher one along the decks between them.
        /// </summary>
        [Test]
        public void TwoSplitsOnTheBridgeCloseTogether_TheShortDeckBetweenThemIsNoRamp()
        {
            Func<double, double, float> flat = (e, n) => 100f;
            var under = new RoadWay { Id = 10 }; under.Tags["highway"] = "trunk_link";
            for (double e = RoadE - 300; e <= RoadE + 300; e += 10) under.Nodes.Add(new Utm33(e + 3, 1000));
            var south = Way(11, 600, 960, highway: "trunk"); var north = Way(15, 1100, 1400, highway: "trunk");
            var b1 = Way(12, 960, 1010, highway: "trunk"); var b2 = Way(13, 1010, 1018, highway: "trunk", step: 8); var b3 = Way(14, 1018, 1100, highway: "trunk");
            RoadWay Slip(long id, double n0, double side, double from, double to)
            {
                var w = new RoadWay { Id = id }; w.Tags["highway"] = "trunk_link";
                double2 dir = new double2(side * math.sin(math.radians(20)), math.cos(math.radians(20)));
                for (double d = from; d <= to + 1e-6; d += 10) w.Nodes.Add(new Utm33(RoadE + dir.x * d, n0 + dir.y * d));
                return w;
            }
            var s1 = Slip(16, 1010, 1, 0, 80); var s1On = Slip(17, 1010, 1, 80, 380);
            var s2 = Slip(18, 1018, -1, 0, 80); var s2On = Slip(19, 1018, -1, 80, 380);
            foreach (var b in new[] { b1, b2, b3, s1, s2 }) { b.Tags["bridge"] = "yes"; b.Tags["layer"] = "1"; }
            var (world, graph, lines, _) = MakeWorld(flat, under, south, b1, b2, b3, north, s1, s1On, s2, s2On);
            try
            {
                Assert.IsTrue(graph.Nearest(new Utm33(RoadE, 1000), 3, RoadLayer.Deck, out var deck) && deck.Id == 12, "the deck over the ramp");
                Assert.Greater(deck.RoadY - 100, RoadConstants.PassOver, "the deck passes over the ramp");
                float y1 = lines.Find(l => l.Id == 13).Samples[0].RoadY, y2 = lines.Find(l => l.Id == 13).Samples[^1].RoadY;
                Assert.Less(math.abs(y1 - y2), 8 * 0.08f, $"the 8 m deck between the splits: {y1:0.00} -> {y2:0.00}");
                Assert.AreEqual(y1, lines.Find(l => l.Id == 12).Samples[^1].RoadY, 0.05f, "the deck over the ramp ends at the first split");
                Assert.AreEqual(y1, lines.Find(l => l.Id == 16).Samples[0].RoadY, 0.05f, "the first slip road starts there too");
                Assert.AreEqual(y2, lines.Find(l => l.Id == 14).Samples[0].RoadY, 0.05f, "the deck beyond starts at the second split");
                Assert.AreEqual(y2, lines.Find(l => l.Id == 18).Samples[0].RoadY, 0.05f, "the second slip road starts there too");
            }
            finally { world.Dispose(); }
        }

        /// <summary>
        /// Lillehammer, a service road under the E6 (owner 2026-12-15: "a problem with the pipe under the road"): the tube's roof is set
        /// <see cref="Tunnels.UnderpassRoof"/> under the E6's natural ground, but the E6 is a smooth trunk that runs 1.5 m under a short
        /// hump of its ground there, and the crown stood through the carriageway. The road over the tube keeps over the crown.
        /// </summary>
        [Test]
        public void Underpass_UnderATrunkFittedUnderItsHump_RoadStaysOverTheCrown()
        {
            // A plain at 96 m; the trunk's ground (|n − 1000| < 8) humps 3 m over ±25 m of the service road's line.
            Func<double, double, float> ground = (e, n) => (float)(96 + (math.abs(n - 1000) < 8 ? 3 * math.saturate((25 - math.abs(e - RoadE)) / 15) : 0));
            var trunk = new RoadWay { Id = 31 }; trunk.Tags["highway"] = "trunk";
            for (double e = RoadE - 400; e <= RoadE + 400; e += 10) trunk.Nodes.Add(new Utm33(e + 3, 1000));
            var south = Way(21, 700, 990, highway: "service"); var tube = Way(22, 990, 1010, "yes", "service", step: 10); var north = Way(23, 1010, 1300, highway: "service");
            var (world, graph, _, _) = MakeWorld(ground, trunk, south, tube, north);
            try
            {
                Assert.IsTrue(graph.Nearest(new Utm33(RoadE, 1000), 3, RoadLayer.Tunnel, out var t) && t.Id == 22, "the tube");
                foreach (double de in new[] { -3.0, 0, 3 })
                {
                    Assert.IsTrue(graph.Nearest(new Utm33(RoadE + de, 1000), 3, RoadLayer.Ground, out var r) && r.Id == 31, "the trunk");
                    float roof = t.RoadY + RoadConstants.TunnelCrown(t.Half);
                    Assert.LessOrEqual(roof, r.RoadY - Tunnels.UnderpassRoof + 0.05, $"the tube's crown under the trunk at E {de}: floor {t.RoadY:0.00}, trunk {r.RoadY:0.00}");
                }
            }
            finally { world.Dispose(); }
        }

        /// <summary>
        /// Lillehammer (owner 2026-12-15: "the two roads crossing ... should get a bridge"): the E6 crosses a local road on a way with no
        /// bridge tag and no shared node; the DTM has the E6's embankments 4–6 m over the local road and a gap where the bridge was left
        /// out. The E6 gets a deck over the gap with headroom, the local road keeps its ground. The same crossing on flat ground (an
        /// at-grade crossing mapped without its node) stays on the ground.
        /// </summary>
        [Test]
        public void UntaggedRoadOverARoad_GroundShowsTheBanks_GetsADeck_FlatGroundStaysAtGrade()
        {
            RoadWay Local()
            {
                var w = new RoadWay { Id = 40 }; w.Tags["highway"] = "unclassified";
                for (double e = RoadE - 300; e <= RoadE + 300; e += 10) w.Nodes.Add(new Utm33(e + 3, 1000));
                return w;
            }
            // Banks 5.5 m high from 25 m off the local road, the gap between them at 100 m.
            Func<double, double, float> banks = (e, n) => (float)(100 + (math.abs(e - RoadE) < 12 ? 5.5 * math.saturate((math.abs(n - 1000) - 20) / 8) : 0));
            var (world, graph, _, _) = MakeWorld(banks, Local(), Way(41, 700, 1300, highway: "trunk"));
            try
            {
                Assert.IsTrue(graph.Nearest(new Utm33(RoadE, 1000), 3, RoadLayer.Deck, out var deck) && deck.Id == 41, "the trunk on a deck over the local road");
                Assert.IsTrue(graph.Nearest(new Utm33(RoadE + 30, 1000), 3, RoadLayer.Ground, out var road) && road.Id == 40, "the local road");
                Assert.Greater(deck.RoadY - road.RoadY, RoadConstants.OverpassClearance, $"headroom: deck {deck.RoadY:0.00}, road {road.RoadY:0.00}");
            }
            finally { world.Dispose(); }
            Func<double, double, float> flat = (e, n) => 100f;
            (world, graph, _, _) = MakeWorld(flat, Local(), Way(41, 700, 1300, highway: "trunk"));
            try { Assert.IsFalse(graph.Nearest(new Utm33(RoadE, 1000), 3, RoadLayer.Deck, out _), "flat ground: no deck"); }
            finally { world.Dispose(); }
        }

        /// <summary>
        /// Lillehammer, Gudbrandsdalsvegen over the E6 at 25° (owner 2026-12-15: "bridge pylons in middle of road", "two roads on top of
        /// each other"): along the shallow crossing the E6's band lies under the deck over ~30 m, but the deck kept its headroom only
        /// over the E6's lane width across it and came down onto the E6 beside the crossing; piers stood across the deck, into the E6.
        /// The deck keeps its headroom wherever the E6 lies under it, and no pier wall stands on the E6's band (walls run along it).
        /// </summary>
        [Test]
        public void BridgeOverARoadAtAShallowAngle_HeadroomOverTheWholeOverlap_NoPierOnTheRoad()
        {
            Func<double, double, float> flat = (e, n) => 100f;
            // The E6: through (RoadE, 1000) heading 25° off the bridge (north).
            double2 dir = new double2(math.sin(math.radians(25)), math.cos(math.radians(25)));
            var e6 = new RoadWay { Id = 50 }; e6.Tags["highway"] = "trunk";
            for (double d = -300; d <= 300; d += 10) e6.Nodes.Add(new Utm33(RoadE + dir.x * d + 0.3, 1000 + dir.y * d));
            var b = Way(52, 900, 1100, highway: "secondary"); b.Tags["bridge"] = "yes"; b.Tags["layer"] = "1";
            var (world, graph, lines, _) = MakeWorld(flat, e6, Way(51, 600, 900, highway: "secondary"), b, Way(53, 1100, 1400, highway: "secondary"));
            try
            {
                var e6Line = lines.Find(l => l.Id == 50); var deckLine = lines.Find(l => l.Id == 52);
                float flatHalf = RoadConstants.FlatHalf(e6Line.Lanes.Half), deckHalf = RoadConstants.DeckHalf(deckLine.Lanes.Half);
                foreach (var s in deckLine.Samples)
                {
                    // The E6's centre line distance from this deck sample.
                    double2 rel = s.P - new double2(RoadE, 1000); double off = math.abs(rel.x * dir.y - rel.y * dir.x);
                    if (off < flatHalf + deckHalf - 0.5)
                        Assert.Greater(s.RoadY - 100.5f, RoadConstants.OverpassClearance - 0.3f, $"headroom over the E6 at N {s.P.y:0} ({off:0.0} m off its line): deck {s.RoadY:0.00}");
                    if (!s.Pier) continue;
                    var t = new double2(0, 1);
                    var ax = math.lengthsq(s.PierAxis) > 0.5f ? (double2)s.PierAxis : new double2(-1, 0);
                    double len = Bridges.PierLength(ax, t, deckHalf * 0.55);
                    var c = new double2(RoadE, 1000);
                    Assert.Greater(Bridges.SegmentDistance(s.P - ax * len, s.P + ax * len, c - dir * 300, c + dir * 300), flatHalf, $"pier at N {s.P.y:0} on the E6's band");
                }
            }
            finally { world.Dispose(); }
        }

        /// <summary>
        /// Lillehammer, Industrigata (2026-12-15): a 20 m <c>tunnel=yes layer=-1</c> street under Rv 213's <c>bridge=yes layer=1</c> decks:
        /// both tags map one structure. The tube was graded 1.4 m under the deck (no headroom). A short tube under a tagged bridge is drawn
        /// open and the deck keeps its headroom over it.
        /// </summary>
        [Test]
        public void ShortTubeUnderATaggedBridge_DrawnOpen_DeckKeepsHeadroom()
        {
            Func<double, double, float> flat = (e, n) => 100f;
            RoadWay EW(long id, double e0, double e1, string tunnel = null)
            {
                var w = new RoadWay { Id = id }; w.Tags["highway"] = "unclassified";
                if (tunnel != null) { w.Tags["tunnel"] = tunnel; w.Tags["layer"] = "-1"; }
                for (double e = e0; e <= e1 + 1e-6; e += 10) w.Nodes.Add(new Utm33(e, 1000.5));
                return w;
            }
            var west = EW(60, RoadE - 300, RoadE - 10); var tube = EW(61, RoadE - 10, RoadE + 10, "yes"); var east = EW(62, RoadE + 10, RoadE + 300);
            var b = Way(64, 980, 1020, highway: "primary"); b.Tags["bridge"] = "yes"; b.Tags["layer"] = "1";
            var (world, graph, _, _) = MakeWorld(flat, west, tube, east, Way(63, 600, 980, highway: "primary"), b, Way(65, 1020, 1400, highway: "primary"));
            try
            {
                Assert.IsFalse(graph.Nearest(new Utm33(RoadE + 5, 1000.5), 3, RoadLayer.Tunnel, out _), "no tube under the bridge");
                Assert.IsTrue(graph.Nearest(new Utm33(RoadE + 5, 1000.5), 3, RoadLayer.Ground, out var road) && road.Id == 61, "the street, open");
                Assert.IsTrue(graph.Nearest(new Utm33(RoadE, 1000.5), 3, RoadLayer.Deck, out var deck) && deck.Id == 64, "the deck");
                Assert.Greater(deck.RoadY - road.RoadY, RoadConstants.OverpassClearance - 0.3f, $"headroom: deck {deck.RoadY:0.00}, street {road.RoadY:0.00}");
            }
            finally { world.Dispose(); }
        }

        /// <summary>
        /// Mosoddentunnelen, E6 at Lillehammer (owner 2026-12-16: "a hole in the roof" at the mouth, "trees come through the tunnel wall"):
        /// past the portal the ground stood under the crown for 20 m. The tube was hidden above the ground beyond <see cref="TunnelMesh.MouthOpen"/>
        /// (a hole in the roof), and trees grew on the low ground beside it through its walls. A tube is drawn whole wherever the ground
        /// does not cover its crown, and no tree stands within <see cref="CarveSegment.TunnelTreeMargin"/> of its outer wall there.
        /// </summary>
        [Test]
        public void TubeOutOfTheGround_NoHoleInTheShell_NoTreesAgainstItsWalls()
        {
            Func<double, double, float> flat = (e, n) => 100f;
            var (world, graph, lines, key) = MakeWorld(flat, Way(1, 600, 900), Way(2, 900, 1100, "yes"), Way(3, 1100, 1400));
            try
            {
                var mesh = TunnelMesh.Build(lines, key.Origin, p => 100f, out var solid, key.Bounds);
                Assert.IsNotNull(mesh, "the tube is drawn");
                var vs = mesh.vertices; var uv = new List<Vector2>(); mesh.GetUVs(0, uv);
                int clipped = 0;
                for (int i = 0; i < vs.Length; i++) if (uv[i].x < TunnelMesh.NeverHidden && vs[i].y > uv[i].x + 0.05f) clipped++;
                Assert.AreEqual(0, clipped, "no tube vertex hidden above the ground (a hole in the shell)");
                UnityEngine.Object.DestroyImmediate(mesh); if (solid != null) UnityEngine.Object.DestroyImmediate(solid);
                Assert.IsTrue(graph.Nearest(new Utm33(RoadE, 1000), 3, RoadLayer.Tunnel, out var t), "the tube");
                float outer = RoadConstants.TunnelHalf(t.Half) + RoadConstants.TunnelWallThick;
                foreach (double off in new[] { outer + 1, outer + 3 })
                    Assert.Greater(world.CarveMaskAt(new Utm33(RoadE + off, 1000)), 0.25f, $"no trees {off - outer:0} m out from the wall (carve mask)");
            }
            finally { world.Dispose(); }
        }

        /// <summary>
        /// Åtunnelen, E10 in Lofoten (owner 2026-12-16: "needs to be more aligned with the mountain"): the OSM tube begins on flat ground
        /// before the slope, and its portal stood proud of the hillside. The drawn portal moves in to where the ground stands a tube
        /// height over the crown (RoadNetwork.PortalAt); the stretch before it is an open road in a cut at the tube floor's height.
        /// </summary>
        [Test]
        public void TubeStartingBeforeTheSlope_PortalMovesToTheCoverPoint_OpenCutBeforeIt()
        {
            // Flat at 100 m up to N 945, then a slope rising 0.6 m per metre to a plateau at 160 m.
            Func<double, double, float> slope = (e, n) => (float)(100 + math.clamp((n - 945) * 0.6, 0, 60));
            var (world, graph, _, _) = MakeWorld(slope, Way(1, 600, 930), Way(2, 930, 1300, "yes"));
            try
            {
                Assert.IsTrue(graph.Nearest(new Utm33(RoadE, 940), 3, RoadLayer.Ground, out var cut) && cut.Id == 2, "before the slope the tube way is an open road");
                Assert.IsFalse(graph.Nearest(new Utm33(RoadE, 940), 3, RoadLayer.Tunnel, out _), "no tube there");
                Assert.IsTrue(graph.Nearest(new Utm33(RoadE, 1050), 3, RoadLayer.Tunnel, out var t) && t.Id == 2, "in the mountain: the tube");
                // The portal is where a tube height of ground stands over the crown: within one sample spacing of that point.
                double crown = RoadConstants.TunnelCrown(t.Half);
                for (double n = 930; n < 1050; n += 1)
                {
                    if (!graph.Nearest(new Utm33(RoadE, n), 3, RoadLayer.Tunnel, out var q)) continue;
                    Assert.GreaterOrEqual(slope(RoadE, n) - (q.RoadY + crown), crown - 4, $"the first tube metre (N {n}) is under about a tube height of ground");
                    break;
                }
            }
            finally { world.Dispose(); }
        }

        /// <summary>The inside weight (Tunnels.InsideWeight) of the nearest tube sample's segment to (e, n), interpolated as the ribbon does.</summary>
        static float WeightAt(List<RoadPolyline> lines, double n, double e = RoadE, params long[] ids)
        {
            float best = float.NaN; double bestD = double.PositiveInfinity;
            foreach (var l in lines)
            {
                if (Array.IndexOf(ids, l.Id) < 0) continue;
                var s = l.Samples;
                for (int i = 0; i + 1 < s.Count; i++)
                {
                    double2 a = s[i].P, b = s[i + 1].P, ab = b - a;
                    double t = math.saturate(math.dot(new double2(e, n) - a, ab) / math.max(1e-9, math.lengthsq(ab)));
                    double d = math.distance(a + ab * t, new double2(e, n));
                    if (d < bestD) { bestD = d; best = math.lerp(Tunnels.InsideWeight(s[i]), Tunnels.InsideWeight(s[i + 1]), (float)t); }
                }
            }
            return best;
        }

        /// <summary>
        /// Hagantunnelen (Rv 4, Nittedal, 2026-12-09) is four tube ways and a ramp; the daylight fade counted from each way's own
        /// ends, so every joint was lit like a portal (sun and sky on the walls, a bright ring deep in the tunnel). The inside weight
        /// counts along the tube network from the nearest real portal: the split tube's weights are the unsplit tube's, 0 at a
        /// portal, 0.9 (lamps only) from 40 m in and at the joint; the car's daylight (TunnelSpot.Daylight) likewise.
        /// </summary>
        [Test]
        public void InsideWeight_TubeSplitIntoWays_NoDaylightAtTheJoint_LampsOnlyDeepInside()
        {
            var (w1, _, single, _) = RidgeWorld();
            w1.Dispose();
            var (world, _, lines, key) = MakeWorld(Ridge, Way(1, 400, 760), Way(2, 760, 1000, "yes"), Way(4, 1000, 1240, "yes"), Way(3, 1240, 1600));
            try
            {
                // The drawn tube around the joint: every face (inside and the shell's outside, which faces the inside where the
                // tube narrows) lamp-lit, none lit by the sun and the sky.
                var draw = TunnelMesh.Build(lines, key.Origin, p => world.BaseHeightAt(p), out var solid);
                var colours = new List<UnityEngine.Color32>(); draw.GetColors(colours);
                var verts = draw.vertices;
                int near = 0;
                for (int i = 0; i < verts.Length; i++)
                {
                    double n = key.Origin.N + verts[i].z;
                    if (n < 960 || n > 1040) continue;
                    near++;
                    Assert.GreaterOrEqual(colours[i].a, 229, $"vertex at N {n:0.0}, E {key.Origin.E + verts[i].x:0.0}: lamp-lit");
                }
                Assert.Greater(near, 100, "the tube around the joint is drawn");
                UnityEngine.Object.DestroyImmediate(draw); UnityEngine.Object.DestroyImmediate(solid);
                foreach (double n in new[] { 760.0, 770.0, 780.0, 790.0, 800.0, 900.0, 990.0, 1000.0, 1010.0, 1100.0, 1210.0, 1230.0, 1240.0 })
                    Assert.AreEqual(WeightAt(single, n, RoadE, 2), WeightAt(lines, n, RoadE, 2, 4), 0.02f, $"the split tube's weight at N {n} is the unsplit tube's");
                Assert.AreEqual(0f, WeightAt(lines, 760, RoadE, 2, 4), 0.01f, "a portal: daylight");
                Assert.AreEqual(0.45f, WeightAt(lines, 780, RoadE, 2, 4), 0.03f, "20 m in: half way");
                foreach (double n in new[] { 800.0, 900.0, 995.0, 1000.0, 1005.0, 1100.0, 1200.0 })
                    Assert.AreEqual(0.9f, WeightAt(lines, n, RoadE, 2, 4), 1e-3f, $"lamps only at N {n} (the joint at N 1000 too)");
                Assert.IsTrue(world.TunnelAt(FloatingOrigin.ToWorldXZ(new Utm33(RoadE, 1000)), out var joint));
                Assert.AreEqual(0f, joint.Daylight, 1e-3f, "no daylight for the car at the joint");
                Assert.IsTrue(world.TunnelAt(FloatingOrigin.ToWorldXZ(new Utm33(RoadE, 770)), out var mouth));
                Assert.AreEqual(0.75f, mouth.Daylight, 0.03f, "10 m in: three quarters");
                Assert.IsFalse(world.TunnelAt(FloatingOrigin.ToWorldXZ(new Utm33(RoadE, 600)), out var outside));
                Assert.AreEqual(1f, outside.Daylight, "outside: full daylight");
            }
            finally { world.Dispose(); }
        }

        /// <summary>The sun factor in a tube: 1 at a portal and outside, 0 deep inside, NaN-safe; the car's ambient follows it.</summary>
        [Test]
        public void TunnelDaylight_OneOutside_ZeroDeepInside_NaNSafe()
        {
            Assert.AreEqual(1f, RoadConstants.TunnelDaylight(0f));
            Assert.AreEqual(1f, RoadConstants.TunnelDaylight(-5f), "negative: not in a tube");
            Assert.AreEqual(0.5f, RoadConstants.TunnelDaylight(RoadConstants.TunnelDaylightReach / 2), 1e-5f);
            Assert.AreEqual(0f, RoadConstants.TunnelDaylight(RoadConstants.TunnelDaylightReach));
            Assert.AreEqual(0f, RoadConstants.TunnelDaylight(5000f));
            Assert.AreEqual(0f, RoadConstants.TunnelDaylight(float.PositiveInfinity));
            Assert.AreEqual(1f, RoadConstants.TunnelDaylight(float.NaN));
            var spot = new TunnelSpot { Floor = 10f, Crown = 17f, Daylight = 0f };
            Assert.AreEqual(0f, Rally.Gameplay.TunnelShade.DaylightAt(true, spot, 11f), "a car deep in the tube");
            Assert.AreEqual(1f, Rally.Gameplay.TunnelShade.DaylightAt(true, spot, 40f), "over the tube (on the mountain)");
            Assert.AreEqual(1f, Rally.Gameplay.TunnelShade.DaylightAt(false, spot, 11f), "no tube");
            Assert.AreEqual(1f, Rally.Gameplay.TunnelShade.DaylightAt(true, spot, float.NaN), "no height");
            Assert.AreEqual(1f, Rally.Gameplay.TunnelShade.DaylightAt(true, new TunnelSpot { Floor = 10f, Crown = 17f, Daylight = float.NaN }, 11f));
            var sky = new UnityEngine.Rendering.SphericalHarmonicsL2(); sky.AddAmbientLight(new UnityEngine.Color(0.4f, 0.6f, 1.0f));
            var dark = Rally.Gameplay.TunnelShade.Ambient(sky, 0f); var day = Rally.Gameplay.TunnelShade.Ambient(sky, 1f);
            Assert.AreEqual(sky[2, 0], day[2, 0], 1e-5f, "outside: the sky's probe");
            Assert.Less(dark[2, 0], dark[0, 0], "deep inside: the warm lamp light, not the blue sky");
        }

        /// <summary>
        /// Houses and tunnels (owner 2026-12-09, Hagaåstunnelen: a house in the rock cut over the portal, Hagantunnelen): no house
        /// footprint over a tube where the rock over its crown is thinner than TileWorld.ThinRock, nor in a portal's mouth (its face's
        /// width, 15 m out along the approach), even with its centre 9 m off the road; a house over the tube deep under the crest
        /// (centre 3 m off it) and the houses beside the approach farther out stay.
        /// </summary>
        [Test]
        public void Houses_NotOverAShallowTubeNorInAPortalMouth_KeptOverADeepTube()
        {
            var (world, graph, _, key) = RidgeWorld();
            try
            {
                var f = new Features();
                void House(long id, double e, double n, double halfE, double halfN)
                {
                    var b = new Building { Id = id };
                    b.Tags["building"] = "house";
                    foreach (var (de, dn) in new[] { (-1, -1), (1, -1), (1, 1), (-1, 1) }) b.Polygon.Add(new Utm33(e + de * halfE, n + dn * halfN));
                    f.Buildings.Add(b);
                }
                House(1, RoadE + 2, 795, 6, 5);     // over the tube 35 m in: the tube runs out of the ground here
                House(2, RoadE + 9, 752, 5, 4);     // beside the portal: centre 9 m off the road, footprint in the mouth
                House(3, RoadE + 3, 1000, 5, 4);    // over the tube under the crest (~90 m of rock): stays
                House(4, RoadE + 60, 795, 5, 4);    // off to the side: stays
                House(5, RoadE + 14, 700, 4, 4);    // beside the approach 60 m out: stays
                float Slope(Utm33 p) => (float)math.abs((Ridge(p.E, p.N + 1) - Ridge(p.E, p.N - 1)) / 2);
                var set = Buildings.Build(f, key, p => Ridge(p.E, p.N), Slope, graph);
                var kept = new HashSet<int>();
                foreach (var box in set.Boxes)
                    for (int k = 0; k < f.Buildings.Count; k++)
                    {
                        var poly = f.Buildings[k].Polygon;
                        double ce = (poly[0].E + poly[2].E) / 2, cn = (poly[0].N + poly[2].N) / 2;
                        if (math.distance(box.Centre, new double2(ce, cn)) < 1) kept.Add(k + 1);
                    }
                Assert.IsFalse(kept.Contains(1), "no house over the shallow tube");
                Assert.IsFalse(kept.Contains(2), "no house in the portal's mouth");
                Assert.IsTrue(kept.Contains(3), "the house over the deep tube stays");
                Assert.IsTrue(kept.Contains(4), "the house off to the side stays");
                Assert.IsTrue(kept.Contains(5), "the house beside the approach farther out stays");
            }
            finally { world.Dispose(); }
        }

        /// <summary>
        /// Hagantunnelen (2026-12-09): where a tube way's width changes the ribbon starts a new run, and the narrower run's tube
        /// left the ring between the two cross-sections open: from the wider tube one saw the sky and the town through it. A run
        /// end inside a way gets a lamp-lit cap from the narrower tube's inside outwards, facing the wider tube.
        /// </summary>
        [Test]
        public void TubeNarrowsInsideAWay_TheStepBetweenTheCrossSectionsIsClosed()
        {
            FloatingOrigin.Set(new Utm33(0, 0));
            RoadPolyline Run(double n0, double n1, float paved)
            {
                var l = new RoadPolyline { Id = 7, Name = "t", Kind = "primary", Lanes = LaneSpec.OfWidth(paved), Paved = true, WayLength = 1000, Samples = new List<RoadSample>() };
                for (double n = n0; n <= n1 + 1e-6; n += 5)
                    l.Samples.Add(new RoadSample { P = new double2(RoadE, n), RoadY = 50, S = (float)(n - 400), Tunnel = true, Depth = 200 });
                l.Length = (float)(n1 - n0);
                return l;
            }
            var wide = Run(900, 1000, 9f); var narrow = Run(1000, 1100, 6f);
            var origin = new Utm33(0, 0);
            var draw = TunnelMesh.Build(new List<RoadPolyline> { wide, narrow }, origin, _ => 0f, out var solid);
            try
            {
                float wn = RoadConstants.TunnelHalf(narrow.Lanes.Half), ww = RoadConstants.TunnelHalf(wide.Lanes.Half);
                Assert.Greater(ww, wn + 0.5f, "the fixture narrows");
                // Since 2026-12-24 the narrower one opens out to the wider one's walls over its first piece: a wall there, lamp-lit, and no face across.
                var verts = draw.vertices; var colours = new List<UnityEngine.Color32>(); draw.GetColors(colours);
                int wall = 0;
                for (int i = 0; i < verts.Length; i++)
                {
                    float lat = math.abs(verts[i].x - (float)RoadE);
                    if (math.abs(verts[i].z - 1000f) > 0.05f || verts[i].y > 50 + RoadConstants.TunnelWall || verts[i].y < 51 || lat > ww + 0.1f) continue;
                    wall++; Assert.AreEqual(ww, lat, 0.05f, "both runs meet at the wider one's wall"); Assert.GreaterOrEqual(colours[i].a, 229, "lamp-lit");
                }
                Assert.Greater(wall, 0, "the walls run on through the joint");
            }
            finally { UnityEngine.Object.DestroyImmediate(draw); UnityEngine.Object.DestroyImmediate(solid); }
        }

        /// <summary>
        /// Tåsentunnelen (owner 2026-12-20): the exit ramp up to Bergrådveien passes 5 m from a street tube's portal, 4 m over its floor,
        /// and the portal face's side stood on the ramp's carriageway: the car stuck on it. A portal's collar wall and face side over
        /// another road's carriageway are left out (no structures on roads); the other side's stay. The tube's own road going on out of the portal as
        /// another OSM way, even wider than the tube, cuts nothing.
        /// </summary>
        [Test]
        public void APortalsFaceSideOverAnotherRoadIsLeftOut()
        {
            FloatingOrigin.Set(new Utm33(0, 0));
            var tube = new RoadPolyline { Id = 7, Name = "t", Kind = "primary", Lanes = LaneSpec.OfWidth(6f), Paved = true, WayLength = 1000, Samples = new List<RoadSample>() };
            for (double n = 1000; n <= 1100; n += 5)
                tube.Samples.Add(new RoadSample { P = new double2(RoadE, n), RoadY = 50, S = (float)(n - 1000), Tunnel = true, Portal = n == 1000, Depth = 20 });
            tube.Length = 100;
            float W = RoadConstants.TunnelHalf(tube.Lanes.Half), sideLat = W + TunnelMesh.FaceWidth / 2;
            var ramp = new RoadPolyline { Id = 8, Name = "r", Kind = "primary_link", Lanes = LaneSpec.OfWidth(6f), Paved = true, WayLength = 200, Samples = new List<RoadSample>() };
            for (double n = 900; n <= 1100; n += 5)
                ramp.Samples.Add(new RoadSample { P = new double2(RoadE + sideLat, n), RoadY = 54, S = (float)(n - 900) });
            ramp.Length = 200;
            int Near(Mesh m, int side)
            {
                int c = 0;
                foreach (var v in m.vertices)
                {
                    float lat = (v.x - (float)RoadE) * side;
                    if (v.z < 999f && v.z > 996f && lat > W - 0.2f && lat < W + TunnelMesh.FaceWidth + 0.2f) c++;   // south of the portal, past the 0.3 m overlap of the first wall piece
                }
                return c;
            }
            var origin = new Utm33(0, 0);
            var d0 = TunnelMesh.Build(new List<RoadPolyline> { tube }, origin, _ => 0f, out var s0);
            var d1 = TunnelMesh.Build(new List<RoadPolyline> { tube, ramp }, origin, _ => 0f, out var s1);
            // The tube's own road going on out of the portal as another OSM way, wider than the tube (a way split at the portal node).
            var onward = new RoadPolyline { Id = 9, Name = "t", Kind = "primary", Lanes = LaneSpec.OfWidth(14f), Paved = true, WayLength = 100, Samples = new List<RoadSample>() };
            for (double n = 1000; n >= 900; n -= 5) onward.Samples.Add(new RoadSample { P = new double2(RoadE, n), RoadY = 50, S = (float)(1000 - n) });
            onward.Length = 100;
            Assert.Greater(RoadConstants.FlatHalf(onward.Lanes.Half), W, "the fixture's onward road is wider than the tube");
            var d2 = TunnelMesh.Build(new List<RoadPolyline> { tube, onward }, origin, _ => 0f, out var s2);
            try
            {
                Assert.Greater(Near(s0, 1), 0, "without the ramp: the face side and collar wall stand east of the portal");
                Assert.AreEqual(0, Near(s1, 1), "on the ramp's carriageway: no solid");
                Assert.AreEqual(Near(s0, -1), Near(s1, -1), "the west side stays");
                Assert.AreEqual(Near(s0, 1), Near(s2, 1), "the tube's own road going on as another, wider way cuts nothing (east)");
                Assert.AreEqual(Near(s0, -1), Near(s2, -1), "nor west");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(d0); UnityEngine.Object.DestroyImmediate(s0); UnityEngine.Object.DestroyImmediate(d1); UnityEngine.Object.DestroyImmediate(s1);
                UnityEngine.Object.DestroyImmediate(d2); UnityEngine.Object.DestroyImmediate(s2);
            }
        }
    }
}
