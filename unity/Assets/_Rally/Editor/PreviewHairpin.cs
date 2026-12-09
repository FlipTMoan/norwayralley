using System;
using System.Collections.Generic;
using System.Globalization;
using Rally.Core;
using Rally.Roads;
using Rally.Track;
using Rally.Vehicle;
using Unity.Mathematics;
using UnityEngine;

namespace Rally.Editor
{
    /// <summary>
    /// <c>-previewHairpin "E,N"</c>: the take-off probe on a real road (the Trollstigen hairpins of the 2026-12-09 live drive). Once the
    /// world is in, the road link nearest the point is made a stage line and a pure CarSim (the live world as its IGround) is driven
    /// along it by the ScriptedDriver at 30, 50 and 60 km/h, from both ends, with the four-wheel car and with the centre-ground car
    /// (CarSim.FourWheels); every take-off is logged with the surface, lift and the ground under the wheels. <c>-previewNoBank</c>
    /// builds the roads flat (Banking.Enabled false), for the other half of the A/B.
    /// </summary>
    public static partial class PreviewShots
    {
        static string hairpinProbe;

        static bool jumpProbe, probeWasGrounded = true;

        /// <summary><c>-previewJumpProbe</c> (with -previewDrive): at every take-off of the driven car, where it is against the road under it.</summary>
        static void JumpProbeTick()
        {
            var cc = UnityEngine.Object.FindAnyObjectByType<CarController>();
            if (cc == null) return;
            ref var st = ref cc.State;
            if (probeWasGrounded && !st.Grounded)
            {
                var u = FloatingOrigin.ToUtm(st.Pos.xz);
                var spec = cc.Spec;
                var fw = CarSim.Forward(st.Yaw); var rw = CarSim.Right(st.Yaw);
                var wy = new System.Text.StringBuilder();
                for (int w = 0; w < 4; w++) { var o = CarSim.WheelOffset(spec, w); wy.Append(FormattableString.Invariant($" {world.HeightAt(st.Pos.xz + fw * o.y + rw * o.x) - st.Pos.y:+0.00;-0.00}")); }
                string road = "no road within 30 m";
                if (world.Roads != null && world.Roads.Nearest(u, 30, out var q))
                {
                    var vel = st.Vel; float along = (float)math.dot((double2)vel, q.Tangent), across = (float)(vel.x * -q.Tangent.y + vel.y * q.Tangent.x) * q.Side;
                    road = FormattableString.Invariant($"{q.Distance:0.0} m from the centre (edge at {q.Half + RoadConstants.ShoulderOf(q.Half):0.0}), bank {q.Bank:0.000}, velocity along {along:0.0} / outwards {across:0.0} m/s");
                }
                Debug.Log(FormattableString.Invariant($"JumpProbe: take-off at E {u.E:0.0} N {u.N:0.0}, {st.SpeedKmh:0} km/h, lift {st.VerticalVel:0.00}, {st.SurfaceKind}, wheels vs body{wy}, road: {road}"));
            }
            probeWasGrounded = st.Grounded;
        }

        static void HairpinArgs(string[] args)
        {
            jumpProbe = Array.IndexOf(args, "-previewJumpProbe") >= 0;
            hairpinProbe = Arg(args, "-previewHairpin");
            if (Array.IndexOf(args, "-previewNoBank") >= 0) Banking.Enabled = false;
        }

        static void HairpinProbe()
        {
            var f = hairpinProbe.Split(',');
            var at = new Utm33(double.Parse(f[0], CultureInfo.InvariantCulture), double.Parse(f[1], CultureInfo.InvariantCulture));
            var g = world.Roads as RoadGraph;
            var link = g?.NearestLink(at, 40, out _);
            if (link == null) { Debug.Log("Hairpin probe: no road link near " + hairpinProbe); return; }
            // The link and the ones that continue it most straight on at each end, out to ~1.5 km each way (a stage down the hairpins).
            var chain = new List<double2>(link.Points);
            void Extend(bool forward)
            {
                long node = forward ? link.To : link.From; long cameBy = link.Id; double total = 0;
                var seen = new HashSet<RoadLink> { link };
                while (total < 1500)
                {
                    var next = g.LinksFrom(node);
                    if (next == null) break;
                    double2 endDir = forward ? chain[chain.Count - 1] - chain[chain.Count - 2] : chain[0] - chain[1];
                    RoadLink best = null; double bestDot = -2;
                    foreach (var l in next)
                    {
                        if (seen.Contains(l) || l.Points.Count < 2) continue;
                        double d = math.dot(math.normalizesafe(endDir), math.normalizesafe(l.Points[1] - l.Points[0]));
                        if (d > bestDot) { bestDot = d; best = l; }
                    }
                    if (best == null || bestDot < -0.2) break;
                    seen.Add(best);
                    var lp = best.Points;
                    if (forward) for (int i = 1; i < lp.Count; i++) chain.Add(lp[i]);
                    else for (int i = 1; i < lp.Count; i++) chain.Insert(0, lp[i]);
                    total += best.Length; node = best.To;
                }
            }
            Extend(true); Extend(false);
            var pts = new List<Utm33>();
            foreach (var p in chain) pts.Add(new Utm33(p.x, p.y));
            var spec = CarSpec.For(CarKind.Porsche);
            var sb = new System.Text.StringBuilder($"Hairpin probe at {hairpinProbe}: link {link.Id} {link.Length:0} m, stage {pts.Count} points, bank {(Banking.Enabled ? "on" : "off")}\n");
            foreach (bool reverse in new[] { false, true })
            {
                var line = new List<Utm33>(pts);
                if (reverse) line.Reverse();
                var route = StageRoute.Make(line, world, simplify: false, roadWidth: 3f, surface: Surface.Asphalt);
                foreach (bool four in new[] { false, true })
                    foreach (float kmh in new[] { 30f, 50f, 60f })
                    {
                        CarSim.FourWheels = four;
                        var st = CarState.Create(spec, 42);
                        var start = FloatingOrigin.ToWorldXZ(line[1]);
                        var dir = math.normalizesafe(FloatingOrigin.ToWorldXZ(line[3]) - start);
                        world.ReferenceY = float.NaN;
                        CarSim.Reset(ref st, spec, world, start, math.atan2(dir.x, dir.y));
                        st.VF = kmh / 3.6f * 0.5f;
                        var driver = new ScriptedDriver { TargetKmh = kmh };
                        int asphalt = 0, all = 0; float far = 0f;
                        var t0 = System.Diagnostics.Stopwatch.GetTimestamp(); int steps = 0;
                        for (int i = 0; i < 60 * 120; i++)
                        {
                            bool was = st.Grounded; var kind = st.SurfaceKind; bool on = st.OnRoad;
                            world.ReferenceY = st.Pos.y;
                            CarSim.Step(ref st, spec, driver.Drive(st, route), world, route, ReadOnlySpan<WallBox>.Empty, 1f / 60f);
                            steps++;
                            if (was && !st.Grounded)
                            {
                                all++; if (on && kind == Surface.Asphalt) asphalt++;
                                var u = FloatingOrigin.ToUtm(st.Pos.xz);
                                var fw = CarSim.Forward(st.Yaw); var rw = CarSim.Right(st.Yaw);
                                var wy = new System.Text.StringBuilder();
                                for (int w = 0; w < 4; w++) { var o = CarSim.WheelOffset(spec, w); wy.Append($" {world.HeightAt(st.Pos.xz + fw * o.y + rw * o.x) - st.Pos.y:+0.00;-0.00}"); }
                                bool onRoad = g.Nearest(u, 30, out var q);
                                sb.Append(FormattableString.Invariant($"  take-off {(four ? "4w" : "centre")} {kmh} km/h{(reverse ? " rev" : "")}: at E {u.E:0.0} N {u.N:0.0}, {st.SpeedKmh:0} km/h, lift {st.VerticalVel:0.00}, {kind}{(on ? " on road" : " off road")}, wheels vs body{wy}, road {(onRoad ? $"{q.Distance:0.0} m off centre, half {q.Half}, bank {q.Bank:0.000}, RoadY {q.RoadY:0.00}" : "none")}\n"));
                            }
                            var rq = route.Nearest(st.Pos.xz, 60f);
                            if (rq.Hit) far = math.max(far, rq.S);
                            if (rq.Hit && rq.S > route.Length - 10f) break;
                        }
                        double ms = (System.Diagnostics.Stopwatch.GetTimestamp() - t0) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
                        sb.Append(FormattableString.Invariant($"{(four ? "four wheels" : "centre ground")} {kmh} km/h{(reverse ? " reversed" : "")}: {asphalt} take-offs on asphalt, {all} in all, {far:0} of {route.Length:0} m, CarSim {ms / steps:0.000} ms per frame\n"));
                    }
            }
            CarSim.FourWheels = true;
            Debug.Log(sb.ToString());
        }
    }
}
