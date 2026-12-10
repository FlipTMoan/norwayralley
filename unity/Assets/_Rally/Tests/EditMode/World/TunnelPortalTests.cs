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
using Rally.Vehicle;
using Rally.World;
using Unity.Mathematics;
using UnityEngine;

namespace Rally.Tests.World
{
    /// <summary>
    /// A real tunnel mouth, smooth (check-road-surface-norms; owner 2026-12-10: "the tunnel opening at lat 60.533 lon 6.735 has a
    /// huge jump in the road, make sure roads are smooth and continuous also when entering tunnels"). Vallaviktunnelen (Rv 13), its
    /// Granvin portal: OSM 23706553 (the tube's last 277 m) meets 23266676 (20 m of road to a split into two carriageways). The
    /// fixture holds the map's ways within 1.5 km and the tubes (Fixtures/Portals/vallavik_ways.json, from the data bundle of
    /// 2026-12-09) and the bundle's terrain cells 5_822 and 6_822 (Kartverket DTM 10, 20.48 m); the road network, the tile and
    /// the car's ground are built as in the game (CPU carve path). Before the fix the road fell 7.8 m in the 20 m out of the
    /// portal (39 %, a 46 % grade change at the portal) and the tube dipped 1 m in its first 12 m (8 % down, 8 % up).
    /// </summary>
    public class TunnelPortalTests
    {
        static string Dir => Path.Combine(Application.dataPath, "_Rally/Tests/EditMode/World/Fixtures/Portals");
        /// <summary>The portal node (EPSG:25833).</summary>
        static readonly Utm33 Portal = new Utm33(47256.01, 6739269.07);
        const float LimitKmh = 60f;   // maxspeed on both sides of the portal
        /// <summary>A crest launches the car where v²·κ passes g; half of that at the limit, as grade change over a 5 m window.</summary>
        static float KinkMax(float kmh) { float v = kmh / 3.6f; return 5f * 0.5f * 9.81f / (v * v); }
        /// <summary>No step: the second difference of the surface over 0.5 m (a step shows as itself, a kink as half its grade change).</summary>
        const float StepMax = 0.02f;

        sealed class NoDem : IDemSource
        {
            public System.Threading.Tasks.Task<HeightGrid> Fetch(Bounds25833 b, float cellM, CancellationToken ct, ProgressCallback progress = null)
                => throw new InvalidOperationException("the fixture's terrain cells answer every tile: " + b);
        }

        [SetUp] public void NoFrame() => WorkBudget.Reset();

        static RoadGraphData Ways()
        {
            var data = new RoadGraphData();
            foreach (var o in (List<object>)Json.Parse(File.ReadAllText(Path.Combine(Dir, "vallavik_ways.json"))))
            {
                var d = (Dictionary<string, object>)o;
                var w = new RoadWay { Id = d.Long("id") };
                foreach (var kv in d.Obj("tags")) w.Tags[kv.Key] = (string)kv.Value;
                foreach (var p in d.Arr("nodes")) { var xy = (List<object>)p; w.Nodes.Add(new Utm33((double)xy[0], (double)xy[1])); }
                data.Ways.Add(w);
            }
            return data;
        }

        sealed class Site : IDisposable
        {
            public TileWorld World; public RoadGraph Roads; public List<RoadPolyline> Lines; public RoadNetwork Net;
            public readonly Dictionary<TileKey, HeightGrid> Grids = new Dictionary<TileKey, HeightGrid>();
            public void Dispose() { World?.Dispose(); foreach (var g in Grids.Values) g?.Dispose(); }
        }

        /// <summary>The portal's coarse tile with its roads graded and carved; the networks fitted on the fixture's terrain.</summary>
        static Site Build()
        {
            var site = new Site();
            var data = Ways();
            var dem = new BundleDem(BundleSource.InDirectory(Path.Combine(Dir, "data")), new NoDem());
            var key = TileKey.At(TileKind.Coarse, Portal);
            var want = new List<TileKey> { key };
            foreach (var r in RoadGraph.RegionsFor(key)) want.AddRange(RoadGraph.GroundTilesFor(r, data));
            foreach (var k in want) if (!site.Grids.ContainsKey(k)) site.Grids[k] = dem.Fetch(k.Bounds, k.CellM, CancellationToken.None).Sync();
            float Ground(Utm33 p) => site.Grids.TryGetValue(TileKey.At(TileKind.Coarse, p), out var g) ? g.Sample(p) : 0f;
            FloatingOrigin.Set(key.Origin);
            site.World = new TileWorld(null, null);
            site.Roads = new RoadGraph();
            site.Lines = site.Roads.SetTile(key, data, Ground);
            site.World.Roads = site.Roads;
            site.World.Scheduler.Update(Portal, double2.zero, null);
            site.World.OnTileData(key, site.Grids[key].Heights, null, null, 60.53);
            site.Net = site.Roads.NetworkOf(RegionKey.Of(new double2(Portal.E, Portal.N)));
            return site;
        }

        // ---- the line through a portal: the tube inwards, the road outwards (the straightest way on at each joint) ----------------

        static Dictionary<long, List<(NetPiece pc, bool start)>> EndsByNode(RoadNetwork net)
        {
            var ends = new Dictionary<long, List<(NetPiece, bool)>>();
            void Add(long k, NetPiece pc, bool start) { if (!ends.TryGetValue(k, out var l)) ends[k] = l = new List<(NetPiece, bool)>(); l.Add((pc, start)); }
            foreach (var pc in net.Pieces)
            {
                if (pc.StartsWayEnd) Add(RoadGraph.NodeKey(pc.Raw.Nodes[0]), pc, true);
                if (pc.EndsWayEnd) Add(RoadGraph.NodeKey(pc.Raw.Nodes[pc.Raw.Nodes.Count - 1]), pc, false);
            }
            return ends;
        }

        static double2 EndDir(NetPiece pc, bool start) { var q = pc.Points; return math.normalizesafe(start ? q[1] - q[0] : q[q.Count - 2] - q[q.Count - 1]); }

        /// <summary>From a piece's end into it and on through way joints, up to <paramref name="metres"/>: (point, fitted height).</summary>
        static List<(double2 p, double h)> Walk(NetPiece pc, bool fromStart, double metres, Dictionary<long, List<(NetPiece pc, bool start)>> ends)
        {
            var list = new List<(double2, double)>();
            double run = 0; var seen = new HashSet<NetPiece>();
            while (pc != null && seen.Add(pc))
            {
                int n = pc.Points.Count;
                for (int k = list.Count > 0 ? 1 : 0; k < n; k++)
                {
                    int i = fromStart ? k : n - 1 - k;
                    if (list.Count > 0) run += math.distance(pc.Points[i], list[list.Count - 1].Item1);
                    list.Add((pc.Points[i], pc.Heights[i]));
                    if (run > metres) return list;
                }
                bool atStart = !fromStart;
                if (!(atStart ? pc.StartsWayEnd : pc.EndsWayEnd) || !ends.TryGetValue(RoadGraph.NodeKey(atStart ? pc.Raw.Nodes[0] : pc.Raw.Nodes[pc.Raw.Nodes.Count - 1]), out var meet)) break;
                var arrive = -EndDir(pc, atStart);
                NetPiece next = null; bool nextStart = false; double best = 0.5;
                foreach (var m in meet)
                {
                    if (m.pc == pc) continue;
                    double dot = math.dot(EndDir(m.pc, m.start), arrive);
                    if (dot > best) { best = dot; next = m.pc; nextStart = m.start; }
                }
                pc = next; fromStart = nextStart;
            }
            return list;
        }

        /// <summary>Every real portal of the network (a tube's way end that is no joint): the line through it, from inside to outside, and the portal's index.</summary>
        static List<(string name, List<(double2 p, double h)> line, int portal)> Portals(RoadNetwork net, double metres)
        {
            var ends = EndsByNode(net);
            var result = new List<(string, List<(double2, double)>, int)>();
            foreach (var pc in net.Pieces)
            {
                if (pc.Tunnel != TunnelKind.Tube) continue;
                for (int e = 0; e < 2; e++)
                {
                    bool start = e == 0;
                    if (start ? !pc.StartsWayEnd || pc.JointStart : !pc.EndsWayEnd || pc.JointEnd) continue;
                    var inside = Walk(pc, start, metres, ends);
                    inside.Reverse();
                    var line = new List<(double2, double)>(inside);
                    if (ends.TryGetValue(RoadGraph.NodeKey(start ? pc.Raw.Nodes[0] : pc.Raw.Nodes[pc.Raw.Nodes.Count - 1]), out var meet))
                    {
                        var outward = -EndDir(pc, start);
                        NetPiece road = null; bool roadStart = false; double best = 0.5;
                        foreach (var m in meet)
                        {
                            if (m.pc == pc) continue;
                            double dot = math.dot(EndDir(m.pc, m.start), outward);
                            if (dot > best) { best = dot; road = m.pc; roadStart = m.start; }
                        }
                        if (road != null) { var outside = Walk(road, roadStart, metres, ends); for (int i = 1; i < outside.Count; i++) line.Add(outside[i]); }
                    }
                    result.Add(($"{pc.Raw.Tag("name")} ({pc.Way} {(start ? "start" : "end")})", line, inside.Count - 1));
                }
            }
            return result;
        }

        static double[] Stations(List<(double2 p, double h)> line, int origin)
        {
            var s = new double[line.Count];
            for (int i = 1; i < line.Count; i++) s[i] = s[i - 1] + math.distance(line[i].p, line[i - 1].p);
            double s0 = s[origin];
            for (int i = 0; i < s.Length; i++) s[i] -= s0;
            return s;
        }

        /// <summary>The line resampled every <paramref name="step"/> m between stations <paramref name="from"/> and <paramref name="to"/> (positions only).</summary>
        static List<double2> Dense(List<(double2 p, double h)> line, double[] s, double from, double to, double step)
        {
            var pts = new List<double2>();
            int k = 0;
            for (double x = from; x <= to + 1e-9; x += step)
            {
                while (k + 2 < s.Length && s[k + 1] < x) k++;
                double t = math.saturate((x - s[k]) / math.max(1e-9, s[k + 1] - s[k]));
                pts.Add(math.lerp(line[k].p, line[k + 1].p, t));
            }
            return pts;
        }

        // ---- the tests ---------------------------------------------------------------------------------------------------------

        /// <summary>
        /// The fitted profile through every portal of the region (Vallaviktunnelen and Gullhammartunnelen at Granvin), 100 m each
        /// side: one height at the portal (the tube and the road share it) and no grade change between neighbouring samples beyond
        /// what a car at the 60 km/h limit holds to the ground.
        /// </summary>
        [Test]
        public void EveryPortal_ProfileThroughIt_NoStepNoKink()
        {
            using var site = Build();
            var portals = Portals(site.Net, 100);
            Assert.GreaterOrEqual(portals.Count, 3, "Vallaviktunnelen's portal and Gullhammartunnelen's two");
            var sb = new StringBuilder();
            double worstAll = 0;
            foreach (var (name, line, portal) in portals)
            {
                var s = Stations(line, portal);
                double worst = 0, worstAt = 0;
                for (int i = 1; i + 1 < line.Count; i++)
                {
                    double l1 = s[i] - s[i - 1], l2 = s[i + 1] - s[i];
                    if (l1 < 1 || l2 < 1) continue;
                    // Grade change across a sample, scaled to a 5 m window (samples are ~5 m apart).
                    double dg = math.abs((line[i + 1].h - line[i].h) / l2 - (line[i].h - line[i - 1].h) / l1) * 5 / math.max(5, (l1 + l2) / 2);
                    if (dg > worst) { worst = dg; worstAt = s[i]; }
                }
                worstAll = math.max(worstAll, worst);
                sb.Append(FormattableString.Invariant($"{name}: portal {line[portal].h:0.00} m, worst grade change {worst * 100:0.0} % at {worstAt:+0;-0} m; "));
            }
            Debug.Log("TunnelPortal profiles: " + sb);
            Assert.Less(worstAll, KinkMax(LimitKmh), "grade change per 5 m through a portal: " + sb);
        }

        /// <summary>
        /// The car's ground along the lane through Vallaviktunnelen's Granvin portal, every 0.5 m from 150 m outside to 150 m inside:
        /// no step (second difference under 2 cm), no kink beyond the limit's take-off bound over 5 m, and the ground is the drawn
        /// surface (the ribbon, or the junction piece where one is drawn).
        /// </summary>
        [Test]
        public void Vallavik_CarGroundThroughThePortal_SmoothAndTheDrawnSurface()
        {
            using var site = Build();
            var (_, line, portal) = Portals(site.Net, 200).Find(q => math.distance(q.line[q.portal].p, new double2(Portal.E, Portal.N)) < 1);
            Assert.IsNotNull(line, "the Granvin portal of Vallaviktunnelen");
            var s = Stations(line, portal);
            var pts = Dense(line, s, -150, 150, 0.5);
            var h = new float[pts.Count];
            var world = site.World;
            float prev = float.NaN;
            var js = site.Roads as IJunctionSurfaces;
            float worstDrawn = 0; double drawnAt = 0;
            for (int i = 0; i < pts.Count; i++)
            {
                var u = new Utm33(pts[i].x, pts[i].y);
                world.ReferenceY = float.IsNaN(prev) ? float.NaN : prev + 0.5f;
                h[i] = prev = world.HeightAt(FloatingOrigin.ToWorldXZ(u));
                float drawn = js != null && js.JunctionSurfaceAt(u, out float jy, out _) ? jy : Ribbon(site.Lines, pts[i], h[i]);
                if (!float.IsNaN(drawn) && math.abs(drawn - h[i]) > worstDrawn) { worstDrawn = math.abs(drawn - h[i]); drawnAt = -150 + 0.5 * i; }
            }
            world.ReferenceY = float.NaN;
            float worstStep = 0, worstKink = 0; double stepAt = 0, kinkAt = 0;
            for (int i = 1; i + 1 < h.Length; i++)
            {
                float d2 = math.abs(h[i + 1] - 2 * h[i] + h[i - 1]);
                if (d2 > worstStep) { worstStep = d2; stepAt = -150 + 0.5 * i; }
                if (i >= 10 && i + 10 < h.Length)
                {
                    float k = math.abs((h[i + 10] - h[i]) / 5f - (h[i] - h[i - 10]) / 5f);
                    if (k > worstKink) { worstKink = k; kinkAt = -150 + 0.5 * i; }
                }
            }
            string report = FormattableString.Invariant($"step {worstStep * 100:0.0} cm at {stepAt:+0.0;-0.0} m, grade change {worstKink * 100:0.0} % per 5 m at {kinkAt:+0.0;-0.0} m, car vs drawn {worstDrawn * 100:0.0} cm at {drawnAt:+0.0;-0.0} m (− inside the tube); portal {h[300]:0.00} m, 20 m out {h[340]:0.00} m, 20 m in {h[260]:0.00} m");
            Debug.Log("TunnelPortal Vallavik car ground: " + report);
            Assert.Less(worstStep, StepMax, "no step: " + report);
            Assert.Less(worstKink, KinkMax(LimitKmh), "no kink: " + report);
            Assert.Less(worstDrawn, 0.02f, "the car drives on the drawn surface: " + report);
        }

        /// <summary>The ribbon's surface over a point (the nearest run within 3 m), NaN when none.</summary>
        static float Ribbon(List<RoadPolyline> lines, double2 p, float near)
        {
            float best = float.NaN; double bestD = 3;
            foreach (var l in lines)
            {
                var sm = l.Samples;
                for (int i = 0; i + 1 < sm.Count; i++)
                {
                    double2 a = sm[i].P, b = sm[i + 1].P, ab = b - a;
                    double t = math.saturate(math.dot(p - a, ab) / math.max(1e-9, math.lengthsq(ab)));
                    var q = a + ab * t;
                    double d = math.distance(p, q);
                    if (d >= bestD) continue;
                    float y = math.lerp(sm[i].RoadY, sm[i + 1].RoadY, (float)t);
                    if (math.abs(y - near) > RoadConstants.PassOver) continue;   // another layer (a road over the tube)
                    float half = l.Lanes.Half, edge = RoadConstants.FlatHalf(half);
                    double2 dir = math.normalizesafe(ab); float side = (float)(dir.x * (p - q).y - dir.y * (p - q).x);
                    float bank = math.lerp(sm[i].Bank, sm[i + 1].Bank, (float)t);
                    bestD = d;
                    best = y + RoadConstants.RoadLift + RoadConstants.SurfaceLift((float)d, half) + RoadConstants.BankHeight(bank, side, edge);
                }
            }
            return best;
        }

        /// <summary>
        /// The car itself at the 60 km/h limit, both ways through the Granvin portal (into the tube from 150 m out, and out of it from
        /// 150 m in), steering along the lane: it never leaves the ground (the 39 % drop out of the portal threw it 0.5 s into the air).
        /// </summary>
        [Test]
        public void Vallavik_CarAtTheLimit_ThroughThePortalBothWays_NoTakeOff()
        {
            using var site = Build();
            var (_, line, portal) = Portals(site.Net, 200).Find(q => math.distance(q.line[q.portal].p, new double2(Portal.E, Portal.N)) < 1);
            Assert.IsNotNull(line, "the Granvin portal of Vallaviktunnelen");
            var s = Stations(line, portal);
            var inward = Dense(line, s, -170, 170, 1);
            inward.Reverse();   // from outside to inside
            var outward = Dense(line, s, -170, 170, 1);
            var sb = new StringBuilder(); float worst = 0;
            foreach (var (label, path) in new[] { ("into the tube", inward), ("out of the tube", outward) })
            {
                var (air, takeoffs, travelled) = Drive(site.World, path, LimitKmh);
                sb.Append(FormattableString.Invariant($"{label}: longest flight {air:0.00} s, {takeoffs} take-offs over {travelled:0} m; "));
                Assert.Greater(travelled, 290, $"{label}: the car got through ({sb})");
                worst = math.max(worst, air);
            }
            Debug.Log("TunnelPortal Vallavik drive: " + sb);
            Assert.Less(worst, 0.05f, "no take-off at the limit: " + sb);
        }

        /// <summary>A pursuit drive along <paramref name="path"/> (UTM, 1 m apart) at <paramref name="kmh"/>: longest flight, take-offs, metres along the path.</summary>
        static (float air, int takeoffs, float travelled) Drive(TileWorld world, List<double2> path, float kmh)
        {
            var w = new List<float2>(path.Count);
            foreach (var p in path) w.Add(FloatingOrigin.ToWorldXZ(new Utm33(p.x, p.y)));
            var spec = CarSpec.For(CarKind.Porsche);
            var st = CarState.Create(spec, 42);
            float2 d0 = w[11] - w[1];
            CarSim.Reset(ref st, spec, world, w[1], math.atan2(d0.x, d0.y));
            st.VF = kmh / 3.6f;
            int k = 1, takeoffs = 0; float flight = 0, longest = 0; bool was = true;
            for (int f = 0; f < 60 * 60 && k < w.Count - 25; f++)
            {
                while (k + 1 < w.Count && math.distancesq(w[k + 1], st.Pos.xz) < math.distancesq(w[k], st.Pos.xz)) k++;
                var to = w[math.min(w.Count - 1, k + 12)] - st.Pos.xz;
                var input = ScriptedDriver.Cruise(st.SpeedKmh, kmh);
                input.Steer = math.clamp(CarSim.WrapAngle(math.atan2(to.x, to.y) - st.Yaw) * 1.5f, -1f, 1f);
                if (st.SpeedKmh > kmh + 5) input.Brake = 0.3f;
                world.ReferenceY = st.Pos.y;
                CarSim.Step(ref st, spec, input, world, null, ReadOnlySpan<WallBox>.Empty, 1f / 60f);
                if (!st.Grounded) { flight += 1f / 60f; longest = math.max(longest, flight); } else flight = 0;
                if (was && !st.Grounded) takeoffs++;
                was = st.Grounded;
            }
            world.ReferenceY = float.NaN;
            return (longest, takeoffs, k);
        }
    }
}
