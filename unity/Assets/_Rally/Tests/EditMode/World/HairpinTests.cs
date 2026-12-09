using System.Collections.Generic;
using NUnit.Framework;
using Rally.Core;
using Rally.Geo;
using Rally.Roads;
using Rally.Track;
using Rally.Vehicle;
using Rally.World;
using Unity.Collections;
using Unity.Mathematics;

namespace Rally.Tests.World
{
    /// <summary>
    /// Trollstigen-like switchbacks (the live drive of 2026-12-09 took off on asphalt at 53–60 km/h in the lower hairpins, E 122169 N 6946374):
    /// three legs 40 m apart joined by a right-hand and a left-hand hairpin of R 20 m, descending 9 % all the way, graded, banked and carved
    /// into real tiles (CPU path) and driven by the ScriptedDriver along the line through the world's own ground (TileWorld as IGround).
    /// Counted: take-offs while on asphalt, with and without the banked road / four-wheel car (Banking.Enabled, CarSim.FourWheels).
    /// </summary>
    public class HairpinTests
    {
        const double E0 = 1000, N0 = 900;
        const float Grade = 0.09f, R = 20f, Leg = 120f, Slope = 0.6f;

        static List<double2> Line()
        {
            var p = new List<double2>();
            for (double n = 0; n < Leg; n += 2) p.Add(new double2(0, n));
            for (int k = 0; k <= 32; k++) { double a = math.PI - k * math.PI / 32; p.Add(new double2(R + R * math.cos(a), Leg + R * math.sin(a))); }
            for (double n = Leg - 2; n > 0; n -= 2) p.Add(new double2(2 * R, n));
            for (int k = 0; k <= 32; k++) { double a = math.PI + k * math.PI / 32; p.Add(new double2(3 * R + R * math.cos(a), R * math.sin(a))); }
            for (double n = 2; n <= Leg; n += 2) p.Add(new double2(4 * R, n));
            for (int i = 0; i < p.Count; i++) p[i] += new double2(E0, N0);
            return p;
        }

        /// <summary>The hillside: 9 % down along the line from its start (the station of the nearest point of the line), a steep bank between legs.</summary>
        static System.Func<Utm33, float> Ground(List<double2> line)
        {
            var st = new double[line.Count];
            for (int i = 1; i < line.Count; i++) st[i] = st[i - 1] + math.distance(line[i], line[i - 1]);
            return u =>
            {
                var q = new double2(u.E, u.N); double best = double.MaxValue, s = 0, across = 0;
                for (int i = 0; i + 1 < line.Count; i++)
                {
                    var ab = line[i + 1] - line[i]; double l2 = math.lengthsq(ab);
                    double t = l2 > 0 ? math.saturate(math.dot(q - line[i], ab) / l2) : 0;
                    var c = line[i] + ab * t;
                    double d = math.distancesq(q, c);
                    if (d < best) { best = d; s = math.lerp(st[i], st[i + 1], t); across = q.x - c.x; }
                }
                // The hillside falls to the east across the road (Slope): cuttings on the uphill side, embankments on the downhill side.
                return (float)(600 - Grade * s - Slope * across);
            };
        }

        static void Load(TileWorld world, TileKey key, System.Func<Utm33, float> ground)
        {
            int n = TileScheduler.Samples;
            var dtm = new NativeArray<float>(n * n, Allocator.Temp);
            for (int r = 0; r < n; r++)
                for (int c = 0; c < n; c++)
                {
                    var u = new Utm33(key.Origin.E + c * key.CellM, key.Origin.N + r * key.CellM);
                    // Far from the line the hillside is the line's start height less the distance (cheap: only near tiles matter).
                    dtm[r * n + c] = math.abs(u.E - E0 - 2 * R) < 200 && math.abs(u.N - N0 - Leg / 2) < 200 ? ground(u) : 600f;
                }
            world.OnTileData(key, dtm, null, null, 62.4);
            dtm.Dispose();
        }

        /// <summary>Drive the switchbacks at <paramref name="kmh"/>; take-offs on asphalt (on the road) and the furthest station reached.</summary>
        static (int asphalt, int all, float metres) Drive(float kmh, bool banked, bool fourWheels)
        {
            bool oldBank = Banking.Enabled, oldWheels = CarSim.FourWheels;
            Banking.Enabled = banked; CarSim.FourWheels = fourWheels;
            FloatingOrigin.Set(new Utm33(0, 0));
            var world = new TileWorld(null, null);
            try
            {
                var line = Line();
                var ground = Ground(line);
                var way = new RoadWay { Id = 1 }; way.Tags["highway"] = "tertiary"; way.Tags["surface"] = "asphalt";
                foreach (var p in line) way.Nodes.Add(new Utm33(p.x, p.y));
                var data = new RoadGraphData(); data.Ways.Add(TestWidths.Legacy(way));
                var roads = new RoadGraph();
                var key = TileKey.At(TileKind.Coarse, new Utm33(E0, N0));
                var lines = roads.SetTile(key, data, ground);
                world.Roads = roads;
                var pts = new List<Utm33>();
                foreach (var l in lines) foreach (var s in l.Samples) pts.Add(new Utm33(s.P.x, s.P.y));
                world.Scheduler.Update(new Utm33(E0, N0), double2.zero, pts);
                Load(world, key, ground);
                foreach (var k in new List<TileKey>(world.Tiles.Keys)) if (k.Kind == TileKind.Fine) Load(world, k, ground);

                var routePts = new List<Utm33>();
                foreach (var p in line) routePts.Add(new Utm33(p.x, p.y));
                var route = StageRoute.Make(routePts, world, simplify: false, roadWidth: 5.25f, surface: Surface.Asphalt);
                var spec = CarSpec.For(CarKind.Porsche);
                var st = CarState.Create(spec, 42);
                CarSim.Reset(ref st, spec, world, new float2((float)line[5].x, (float)line[5].y), 0f);
                st.VF = kmh / 3.6f;
                var driver = new ScriptedDriver { TargetKmh = kmh };
                int asphalt = 0, all = 0; float far = 0f;
                for (int i = 0; i < 60 * 40; i++)
                {
                    bool was = st.Grounded; var kind = st.SurfaceKind; bool on = st.OnRoad;
                    CarSim.Step(ref st, spec, driver.Drive(st, route), world, route, System.ReadOnlySpan<WallBox>.Empty, 1f / 60f);
                    if (was && !st.Grounded) { all++; if (on && kind == Surface.Asphalt) asphalt++; }
                    var q = route.Nearest(st.Pos.xz, 60f);
                    if (q.Hit) far = math.max(far, q.S);
                    if (q.Hit && q.S > route.Length - 15f) break;
                }
                return (asphalt, all, far);
            }
            finally { world.Dispose(); Banking.Enabled = oldBank; CarSim.FourWheels = oldWheels; }
        }

        [Test]
        public void SwitchbacksAtTheLimitDoNotThrowTheCarOffTheAsphalt()
        {
            var sb = new System.Text.StringBuilder();
            int worst = 0;
            foreach (float kmh in new[] { 30f, 50f, 60f })
            {
                var head = Drive(kmh, false, false);
                var mine = Drive(kmh, true, true);
                sb.Append($" {kmh} km/h: flat road + centre ground {head.asphalt} on asphalt / {head.all} take-offs ({head.metres:0} m),"
                    + $" banked + four wheels {mine.asphalt} / {mine.all} ({mine.metres:0} m);");
                worst = math.max(worst, mine.asphalt);
            }
            UnityEngine.Debug.Log("Hairpins:" + sb);
            Assert.AreEqual(0, worst, "no take-off on asphalt at or below the limit:" + sb);
        }
    }
}
