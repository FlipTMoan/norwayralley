using System;
using NUnit.Framework;
using Rally.Core;
using Rally.Track;
using Rally.Vehicle;
using Unity.Mathematics;

namespace Rally.Tests.Edit.Vehicle
{
    /// <summary>
    /// Learner mode with the real car sim (owner 2026-12-13, tasks/plan_20261213_learner_mode.md): the steps CarController runs
    /// (<see cref="CarController.LearnerInput"/> before <see cref="CarSim.Step"/>, <see cref="CarController.LearnerKerb"/> after it) on
    /// a flat asphalt road drawn out to |x| = 4.5 m, the keys' steering ramp as in the game. On: the wheels stay on the road at 50 and
    /// 90 km/h with the wheel held hard over, at 60 and 30 frames a second, without a jolt or a jitter, and a turn into a side road is
    /// not fought; off: the same input leaves the road.
    /// </summary>
    public class LearnerCarTests
    {
        const float Edge = 4.5f;

        sealed class RoadGround : IGround
        {
            public Func<float2, bool> On;
            public float HeightAt(float2 xz) => 100f;
            public Surface SurfaceAt(float2 xz) => On(xz) ? Surface.Asphalt : Surface.Offroad;
            public WaterSample WaterAt(float2 xz) => WaterSample.Dry;
            public bool IsLoaded(float2 xz) => true;
        }

        static bool Straight(float2 p) => math.abs(p.x) <= Edge;
        /// <summary>The main road along +z ends at z = 4.5; a side road crosses it along x (|z| ≤ 4.5).</summary>
        static bool Tee(float2 p) => (math.abs(p.x) <= Edge && p.y <= Edge) || (math.abs(p.y) <= Edge && p.x >= -60f);

        struct Result
        {
            public float MaxWheelOut;     // the largest distance (m) any wheel went past the road (0: never)
            public int FramesOff;         // frames with a wheel off the road
            public float MinKmh, EndKmh, MaxPull, MaxYawStepDeg, MaxAccel;
            public int Holds, LateralFlips;   // frames the kerb held a wheel; sideways reversals of a centimetre or more a frame
            public float2 End; public float EndYawDeg;
        }

        static Result Drive(bool learner, float dt, Func<float2, bool> on, float2 start, float kmh, Func<float, CarState, float> keys, float seconds, bool reverse = false, LearnerGuide.RoadOn road = null, LearnerBends ahead = null)
        {
            var ground = new RoadGround { On = on };
            var route = StageRoute.Make(new[] { new Utm33(0, -5000), new Utm33(0, 5000) }, new FlatGround { Height = _ => 100f }, roadWidth: 7f, surface: Surface.Asphalt);
            var spec = CarSpec.For(CarKind.Porsche);
            var s = CarState.Create(spec, 42);
            CarSim.Reset(ref s, spec, ground, start, 0f);
            for (int i = 0; i < 60 * 20 && s.SpeedKmh < kmh - 0.5f; i++)   // up to speed on the road's middle, no guide yet
                CarSim.Step(ref s, spec, new CarInput { Throttle = 1f }, ground, route, ReadOnlySpan<WallBox>.Empty, 1f / 60f);
            var guide = new LearnerGuide { Road = road, Ahead = ahead };
            Func<float2, LearnerGround> probe = p => on(p) ? LearnerGround.Drivable : LearnerGround.Blocked;
            var r = new Result { MinKmh = s.SpeedKmh };
            float key = 0f, prevX = s.Pos.x, prevDx = 0f, prevYaw = s.Yaw; var prevV = s.Vel;
            int frame = 0;
            for (float t = 0f; t < seconds; t += dt, frame++)
            {
                key = CarController.RampKeySteer(key, keys(t, s), s.Speed, dt);
                var input = new CarInput { Throttle = s.SpeedKmh < kmh ? 0.6f : 0f, Steer = key, GripMode = SlideMode.Minimal };
                if (reverse) { input.Throttle = 0f; input.Brake = 1f; }
                LearnerCar before = default;
                if (learner) input = CarController.LearnerInput(guide, ref s, spec, input, probe, dt, out before);
                r.MaxPull = math.max(r.MaxPull, math.abs(guide.Bias));
                CarSim.Step(ref s, spec, input, ground, route, ReadOnlySpan<WallBox>.Empty, dt);
                if (learner && CarController.LearnerKerb(guide, ref s, spec, before, probe, dt)) r.Holds++;
                bool off = false;
                for (int w = 0; w < 4; w++)
                {
                    var p = LearnerGuide.Wheel(CarController.GuideView(s, spec, 0f), s.Pos.xz, s.Yaw, w);
                    if (!on(p)) { off = true; r.MaxWheelOut = math.max(r.MaxWheelOut, math.abs(p.x) - Edge); }
                }
                if (off) r.FramesOff++;
                r.MinKmh = math.min(r.MinKmh, s.SpeedKmh);
                if (frame > 2) r.MaxAccel = math.max(r.MaxAccel, math.length(s.Vel - prevV) / dt);
                r.MaxYawStepDeg = math.max(r.MaxYawStepDeg, math.degrees(math.abs(CarSim.WrapAngle(s.Yaw - prevYaw))));
                float dx = s.Pos.x - prevX;
                if (dx * prevDx < 0f && math.abs(dx - prevDx) > 0.01f) r.LateralFlips++;   // a swing of a centimetre or more (held at the edge it settles within millimetres)
                prevDx = dx; prevX = s.Pos.x; prevYaw = s.Yaw; prevV = s.Vel;
            }
            r.EndKmh = s.SpeedKmh; r.End = s.Pos.xz; r.EndYawDeg = math.degrees(s.Yaw);
            return r;
        }

        /// <summary>
        /// A narrow street (4.6 m, its shoulder 0.8 m) with a car parked every 40 m on the right, its side 0.35 m off the carriageway, the wheel held to the right: with the parked cars as ground that is not there
        /// (GameController.UnderParkedCar) none is touched and the speed is kept; with the look-ahead alone, as until 27 Dec 2026, they are.
        /// </summary>
        [Test]
        public void ParkedCarsOnANarrowStreetAreNotTouched([Values(50f, 90f, 130f)] float kmh, [Values(0.15f, 0.5f, 1f)] float hold)
        {
            const float Half = 2.3f, Flat = 3.1f, Side = Half + 0.35f, Every = 40f, HalfLong = 2.4f, HalfWide = 0.93f;
            bool Street(float2 p) => math.abs(p.x) <= Flat;
            float Off(float z) => z - Every * math.round(z / Every);
            bool Beside(float2 p, float along, float across) => math.abs(Off(p.y)) < HalfLong + along && p.x > Side - across && p.x < Side + 2f * HalfWide + across;
            (int touches, float slowest) Go(bool held)
            {
                Func<float2, bool> on = p => Street(p) && !(held && Beside(p, 1.2f, 0.45f));
                var ground = new RoadGround { On = Street };
                var route = StageRoute.Make(new[] { new Utm33(0, -5000), new Utm33(0, 5000) }, new FlatGround { Height = _ => 100f }, roadWidth: 7f, surface: Surface.Asphalt);
                var spec = CarSpec.For(CarKind.Porsche); var s = CarState.Create(spec, 42); const float Dt = 1f / 60f;
                CarSim.Reset(ref s, spec, ground, new float2(-1f, -4000f), 0f);
                for (int i = 0; i < 60 * 40 && s.SpeedKmh < kmh - 0.5f; i++) CarSim.Step(ref s, spec, new CarInput { Throttle = 1f }, ground, route, ReadOnlySpan<WallBox>.Empty, Dt);
                var guide = new LearnerGuide { Avoid = p => Beside(p, 2.5f, 0.4f) };
                Func<float2, LearnerGround> probe = p => on(p) ? LearnerGround.Drivable : LearnerGround.Blocked;
                float key = 0f, slowest = s.SpeedKmh; int touches = 0; bool was = false;
                for (int i = 0; i < 60 * 12; i++)
                {
                    key = CarController.RampKeySteer(key, i > 30 ? hold : 0f, s.Speed, Dt);
                    var input = CarController.LearnerInput(guide, ref s, spec, new CarInput { Throttle = s.SpeedKmh < kmh ? 0.6f : 0f, Steer = key, GripMode = SlideMode.Minimal }, probe, Dt, out var before);
                    CarSim.Step(ref s, spec, input, ground, route, ReadOnlySpan<WallBox>.Empty, Dt);
                    CarController.LearnerKerb(guide, ref s, spec, before, probe, Dt);
                    var f = CarSim.Forward(s.Yaw); var middle = s.Pos.xz + f * spec.BodyZ; float z = middle.y - Off(middle.y);
                    bool touch = Rally.Traffic.Obb.Overlap(new double2(Side + HalfWide, z), new double2(0, 1), HalfLong, HalfWide, (double2)middle, (double2)f, spec.BodySize.z * 0.5f, spec.BodySize.x * 0.5f, out _);
                    if (touch && !was) touches++;
                    was = touch; slowest = math.min(slowest, s.SpeedKmh);
                }
                return (touches, slowest);
            }
            var before27 = Go(false); var now = Go(true);
            Console.WriteLine($"{kmh} km/h, wheel {hold}: touches {before27.touches} -> {now.touches}, slowest {before27.slowest:0} -> {now.slowest:0} km/h");
            Assert.AreEqual(0, now.touches); Assert.Greater(now.slowest, (hold < 1f ? 0.75f : 0.3f) * kmh, "past them, not behind them; slower only with the wheel hard over at them");
        }

        [Test]
        public void HardOverAtSpeedStaysOnTheRoad([Values(50f, 90f)] float kmh, [Values(60, 30)] int fps, [Values(1f, -1f)] float side)
        {
            float dt = 1f / fps;
            var off = Drive(false, dt, Straight, new float2(0f, -4000f), kmh, (t, s) => t > 0.5f ? side : 0f, 6f);
            Assert.Greater(off.MaxWheelOut, 10f, "learner OFF: the car leaves the road");
            var on = Drive(true, dt, Straight, new float2(0f, -4000f), kmh, (t, s) => t > 0.5f ? side : 0f, 6f);
            Assert.AreEqual(0, on.FramesOff, $"learner ON: every wheel stays on the road (out by up to {on.MaxWheelOut:0.00} m)");
            Assert.Greater(on.Holds, 0, "the kerb held the car against the held wheel");
            Assert.Greater(on.MaxPull, 0.3f, "and the steering was pulled back");
            Assert.Greater(on.MinKmh, kmh * 0.85f, "no crash: the car rolls on along the edge");
            Assert.Less(on.MaxAccel, 25f, "no jolt (m/s²)");
            Assert.Less(on.MaxYawStepDeg, 3f, "no sudden swing of the car");
            Assert.LessOrEqual(on.LateralFlips, 2, "no jitter against the edge (it settles within a few centimetres)");
        }

        [Test]
        public void LettingGoBringsTheCarBackWithoutWeaving([Values(60, 30)] int fps)
        {
            var r = Drive(true, 1f / fps, Straight, new float2(0f, -4000f), 70f, (t, s) => t > 0.5f && t < 2f ? 1f : 0f, 8f);
            Assert.AreEqual(0, r.FramesOff);
            Assert.Less(math.abs(r.End.x), 3.6f, "back on the road, wheels inside the edge");
            Assert.LessOrEqual(r.LateralFlips, 2, "one swing back at most, no weaving");
            Assert.Greater(r.EndKmh, 60f);
        }

        [Test]
        public void ATurnIntoASideRoadIsNotFought()
        {
            float Keys(float t, CarState s) => s.Pos.z > -6f && s.Yaw < 1.45f ? 1f : 0f;   // full right lock 6 m before the side road
            var off = Drive(false, 1f / 60f, Tee, new float2(-1.8f, -100f), 30f, Keys, 12f);
            var on = Drive(true, 1f / 60f, Tee, new float2(-1.8f, -100f), 30f, Keys, 12f);
            Assert.AreEqual(0, off.FramesOff, "the turn itself stays on the junction");
            Assert.AreEqual(0f, on.MaxPull, 1e-4f, "learner ON: no pull against it");
            Assert.AreEqual(0, on.Holds);
            Assert.AreEqual(off.End.x, on.End.x, 0.01f, "the same path as with learner OFF");
            Assert.AreEqual(off.End.y, on.End.y, 0.01f);
        }

        [Test]
        public void ADeadEndIsMetOnTheRoad()
        {
            var off = Drive(false, 1f / 60f, Tee, new float2(-1.8f, -150f), 50f, (t, s) => 0f, 12f);
            Assert.Greater(off.FramesOff, 0, "learner OFF: straight on over the end of the road");
            var on = Drive(true, 1f / 60f, Tee, new float2(-1.8f, -150f), 50f, (t, s) => 0f, 12f);
            Assert.AreEqual(0, on.FramesOff, "learner ON: braked and led into the road across the end");
            Assert.Less(on.EndKmh, 45f);
            Assert.Less(on.MaxYawStepDeg, 3.5f, "turned along the end of the road, not swung round");
        }

        [Test]
        public void ABendWithoutSteeringIsFollowed()
        {
            // Straight to z = 0, then a right bend of 80 m radius.
            bool Bend(float2 p) => p.y < 0f ? math.abs(p.x) <= Edge : math.abs(math.distance(p, new float2(80f, 0f)) - 80f) <= Edge;
            var off = Drive(false, 1f / 60f, Bend, new float2(0f, -150f), 60f, (t, s) => 0f, 12f);
            Assert.Greater(off.FramesOff, 0, "learner OFF: straight on off the bend");
            var on = Drive(true, 1f / 60f, Bend, new float2(0f, -150f), 60f, (t, s) => 0f, 12f);
            Assert.AreEqual(0, on.FramesOff, "learner ON: pulled round the bend");
            Assert.Greater(on.End.x, 20f, "and on round it");
        }

        [Test]
        public void FullLockIntoTheKerbAtLowSpeedIsGuidedNotBrakedToAStop()
        {
            // Browser check 2026-12-13 (Oslo): full lock at 17 km/h toward the kerb was braked to a standstill as a "dead end";
            // straight on is free, so the guide pulls toward it and the car rolls on.
            var on = Drive(true, 1f / 60f, Straight, new float2(0f, -4000f), 17f, (t, s) => t > 0.3f ? 1f : 0f, 6f);
            Assert.AreEqual(0, on.FramesOff);
            Assert.Greater(on.MinKmh, 8f, "never stopped");
        }

        /// <summary>The straight road with the mouth of a side road to the right every 70 m, <paramref name="half"/> m half wide, leaving at <paramref name="deg"/>, its corners rounded by 3 m.</summary>
        static Func<float2, bool> Mouths(float half, float deg)
        {
            float lean = 1f / math.tan(math.radians(deg)), hw = half / math.sin(math.radians(deg));
            return p =>
            {
                if (p.x <= Edge) return p.x >= -Edge;
                float o = p.x - Edge, q = p.y - o * lean;
                q -= 70f * math.floor(q / 70f + 0.5f);
                return math.abs(q) <= hw + (o < 3f ? 3f - math.sqrt(9f - (3f - o) * (3f - o)) : 0f);
            };
        }

        /// <summary>
        /// Owner 2026-12-25: "In learner mode roadsides are a bit sticky. Make sure car is not stopped by it". A light steer to the side along a road with
        /// side roads: the car stood still at the far corner of a mouth (0 km/h in 4 of these before), or lost half its speed. Now it is led past or into the side road.
        /// </summary>
        [Test]
        public void TheMouthsOfSideRoadsDoNotStopTheCar()
        {
            foreach (float deg in new[] { 60f, 90f, 120f })
                foreach (float half in new[] { 2.4f, 4f })
                    foreach (float kmh in new[] { 50f, 80f, 120f })
                        foreach (float steer in new[] { 0.05f, 0.1f, 0.2f, 0.4f })
                        {
                            var r = Drive(true, 1f / 60f, Mouths(half, deg), new float2(0f, -4000f), kmh, (t, s) => t > 0.5f ? steer : 0f, 12f);
                            string at = $"side roads at {deg}°, {2 * half} m wide, {kmh} km/h, steer {steer}: least {r.MinKmh:0} km/h";
                            Assert.AreEqual(0, r.FramesOff, at);
                            Assert.Greater(r.MinKmh, math.min(0.3f * kmh, kmh - 25f), at);
                        }
        }

        [Test]
        public void TheEndOfARoadTakesTheSpeed()
        {
            var on = Drive(true, 1f / 60f, p => math.abs(p.x) <= Edge && p.y <= 0f, new float2(-1.8f, -150f), 50f, (t, s) => 0f, 14f);
            Assert.AreEqual(0, on.FramesOff); Assert.Less(on.MinKmh, 15f, "no way on: down to walking pace before it may turn round");
            Assert.Less(on.MaxYawStepDeg, 3.5f, "and not swung round");
        }

        static float Dice(int i, int k) { uint h = (uint)(i * 374761393 + k * 668265263); h = (h ^ (h >> 13)) * 1274126177u; h ^= h >> 16; return (h & 0xffffff) / 16777216f; }

        /// <summary>A road as drawn from the map: every 12 m each side steps in or out by up to <paramref name="step"/> m, notches <paramref name="notch"/> m long and up to 1 m deep, side roads.</summary>
        static Func<float2, bool> Rough(int seed, float step, float notch, bool mouths) => p =>
        {
            int side = p.x < 0f ? 1 : 0, cell = (int)math.floor(p.y / 12f), at = (int)math.floor(p.y / 9f);
            float o = math.abs(p.x), w = Edge + step * (Dice(cell, seed * 7 + side) - 0.5f) * 2f;
            if (notch > 0f && Dice(at, seed * 7 + 3 + side) < 0.6f)
            {
                float from = at * 9f + Dice(at, seed * 7 + 5) * (9f - notch);
                if (p.y >= from && p.y < from + notch) w -= Dice(at, seed * 7 + 6);
            }
            if (mouths && side == 0 && math.abs(p.y - 65f * math.floor(p.y / 65f + 0.5f)) < 3f) return o < 400f;
            return o <= w;
        };

        /// <summary>
        /// The real cause of the "sticky" roadsides (owner 2026-12-25): edges with notches and steps in width. Steering to one side and the other along such
        /// roads the car was next to standing in 9 % of the frames; now in well under 1 %, and it keeps its speed.
        /// </summary>
        [Test]
        public void RoughEdgesDoNotHoldTheCar()
        {
            int frames = 0, slow = 0; float kept = 0f; int n = 0;
            foreach (var (step, notch, mouths) in new[] { (0.4f, 0f, false), (1f, 0f, false), (0f, 0.4f, false), (0f, 1.5f, false), (0.6f, 0.8f, true) })
                foreach (float kmh in new[] { 40f, 80f, 150f })
                    foreach (float steer in new[] { 0.15f, 0.4f, 1f })
                        for (int seed = 1; seed <= 2; seed++)
                        {
                            float sum = 0f; int f = 0;
                            Drive(true, 1f / 60f, Rough(seed, step, notch, mouths), new float2(0f, -4000f), kmh, (t, s) =>
                            {
                                f++; sum += s.SpeedKmh; if (s.SpeedKmh < 12f) slow++;
                                int part = (int)(t / 3f) % 3;
                                return t < 0.5f || part == 1 ? 0f : part == 0 ? steer : -steer;
                            }, 18f);
                            frames += f; kept += sum / f / kmh; n++;
                        }
            Assert.Less(slow, 0.01f * frames, $"{slow} of {frames} frames under 12 km/h");
            Assert.Greater(kept / n, 0.92f, "the share of the speed kept");
        }

        /// <summary>A gentle bend to the right (radius <paramref name="r"/> m from z = 0) whose left edge steps in by <paramref name="step"/> m every 60 m and back out 30 m on.</summary>
        static Func<float2, bool> SteppedBend(float r, float step) => p =>
        {
            float o = p.y < 0f ? p.x : r - math.distance(p, new float2(r, 0f)), way = p.y < 0f ? p.y : r * math.atan2(p.y, r - p.x);
            return o <= Edge && o >= -(Edge - (way - 60f * math.floor(way / 60f) < 30f ? step : 0f));
        };

        /// <summary>
        /// 26 Dec 2026, by Digernestunnelen: with no steering at 174 km/h into a gentle bend the car lost 127 km/h in a third of a second where a cycle path
        /// begins beside the road (the edge steps in), and then dragged along the edge to 9 km/h at full throttle.
        /// </summary>
        [Test]
        public void AnEdgeThatStepsInOnABendTakesLittleSpeed([Values(60, 30, 12)] int fps)
        {
            var log = new System.Text.StringBuilder(); bool ok = true;
            foreach (float r in new[] { 400f, 900f }) foreach (float step in new[] { 0f, 0.25f, 0.6f }) foreach (float kmh in new[] { 60f, 110f, 170f })
            {
                var d = Drive(true, 1f / fps, SteppedBend(r, step), new float2(0f, -1500f), kmh, (t, s) => 0f, 1500f / (kmh / 3.6f) + 14f);
                bool good = d.MinKmh > 0.7f * kmh && d.EndKmh > 0.8f * kmh; ok &= good;
                log.AppendLine($"{fps} fps, radius {r}, step {step}, {kmh} km/h: least {d.MinKmh:0}, end {d.EndKmh:0}, holds {d.Holds}, off {d.FramesOff}{(good ? "" : "  <<<")}");
            }
            Assert.IsTrue(ok, log.ToString());
        }

        /// <summary>
        /// Round a bend without steering at 170 km/h along an edge with notches (0.8 m long, up to 1 m deep) and steps: in 26 of 72 such runs a frame took over a fifth
        /// of the speed, once nearly all of it (the look-ahead tested every 1.2 m and stepped over a notch; then no bend cleared it). Now the car is eased past it.
        /// </summary>
        [Test]
        public void NotchesAtHighSpeedArePassed()
        {
            int runs = 0, bad = 0;
            foreach (int fps in new[] { 30, 12 }) foreach (float notch in new[] { 0.4f, 0.8f }) for (int seed = 1; seed <= 4; seed++) foreach (float r in new[] { 500f, -500f, 1200f })
            {
                var rough = Rough(seed, 0.3f, notch, false); float R = math.abs(r), sg = math.sign(r), prev = 0f, least = 1f;
                Func<float2, bool> on = p => { p.x *= sg; float o = p.y < 0f ? p.x : R - math.distance(p, new float2(R, 0f)), way = p.y < 0f ? p.y : R * math.atan2(p.y, R - p.x); return rough(new float2(o * sg, way)); };
                Drive(true, 1f / fps, on, new float2(0f, -1500f), 170f, (t, s) => { if (prev > 0f && s.SpeedKmh > 0f) least = math.min(least, s.SpeedKmh / prev); prev = s.SpeedKmh; return 0f; }, 44f);
                runs++; if (least < 0.8f) bad++;
            }
            Assert.LessOrEqual(bad, 1, $"runs of {runs} with a frame that took over a fifth of the speed");
        }

        /// <summary>
        /// Owner 26 Dec 2026: "in learner mode the roadsides are still stopping the car. Make sure they do not stop the speed of the car". Where the road goes on, no edge takes the
        /// speed: notches a metre deep, steps, side roads, a road that narrows at once, at all speeds, steered into the side or let go in a bend.
        /// </summary>
        [Test]
        public void WhileTheRoadGoesOnItsSidesNeverTakeTheSpeed()
        {
            bool Way(float2 at, float2 vel, out float2 along, out float2 mid) { along = new float2(0, vel.y < 0 ? -1 : 1); mid = new float2(-at.x, 0); return math.abs(vel.y) > 0.25f * math.length(vel); }
            var roads = new (string name, Func<float2, bool> on)[] { ("notches", Rough(1, 0.3f, 0.8f, false)), ("long notches", Rough(3, 0f, 3f, false)), ("side roads", Rough(2, 0.6f, 0.8f, true)), ("narrows", p => math.abs(p.x) <= (p.y % 80f + 80f) % 80f / 80f * 1.5f + 3f) };
            var log = new System.Text.StringBuilder(); bool ok = true;
            foreach (var (name, on) in roads) foreach (int fps in new[] { 60, 12 }) foreach (float kmh in new[] { 30f, 80f, 170f }) foreach (float steer in new[] { 0.1f, 0.4f, 1f, -0.4f })
            {
                float before = 0f, worst = 1f;
                var d = Drive(true, 1f / fps, on, new float2(0f, -1500f), kmh, (t, s) => { if (t > 1f && before > 0f) worst = math.min(worst, s.SpeedKmh / before); before = s.SpeedKmh; return t > 0.5f ? steer : 0f; }, 16f, road: Way);
                bool good = worst > 0.9f && d.MinKmh > 0.7f * kmh; ok &= good;   // (the rest is the tyres: full lock held at the side scrubs)
                if (!good) log.AppendLine($"{name}, {fps} fps, {kmh} km/h, steer {steer}: a frame kept {worst:0.00}, least {d.MinKmh:0}, end {d.EndKmh:0} km/h, holds {d.Holds}, out {d.MaxWheelOut:0.0} m");
            }
            Assert.IsTrue(ok, log.ToString());
        }

        /// <summary>
        /// 27 Dec 2026 (Tools/drivescan, Storgata and Fetsund): held at a notch in the edge the car kept 70 km/h on the clock while its place was cut back in every frame: it stood still for up to half a second, then went on.
        /// While the road goes on it makes the way its speed says.
        /// </summary>
        [Test]
        public void ACarAtSpeedNeverStandsStillAtTheEdge([Values(false, true)] bool ends)
        {
            bool Way(float2 at, float2 vel, out float2 along, out float2 mid) { along = new float2(0, vel.y < 0 ? -1 : 1); mid = new float2(-at.x, 0); return !ends && math.abs(vel.y) > 0.25f * math.length(vel); }
            var line = ends ? new LearnerBends() : null;   // the road under the car ends there, the line read ahead goes on
            var log = new System.Text.StringBuilder(); int stood = 0, runs = 0;
            foreach (int fps in new[] { 60, 20 }) foreach (float notch in new[] { 0f, 0.8f, 1.5f, 3f }) for (int seed = 1; seed <= 6; seed++) foreach (float kmh in new[] { 50f, 70f, 110f }) foreach (float steer in new[] { 0.4f, 1f, -0.4f, -1f })
            {
                float2 was = 0f; float speed = 0f, still = 0f, worst = 0f; bool first = true;
                Drive(true, 1f / fps, Rough(seed, notch == 0f ? 1f : 0.3f, notch, seed > 3), new float2(0f, -1500f), kmh, (t, s) =>
                {
                    if (ends) { line.Clear(); for (int i = 0; i < 10; i++) line.Add(new float2(0f, s.Pos.z + i * LearnerBends.Step), new float2(0f, 1f), 5.5f); }
                    if (!first) { bool stands = speed > 12f && s.Speed > 12f && math.distance(s.Pos.xz, was) < 0.3f * math.min(speed, s.Speed) / fps; still = stands ? still + 1f / fps : 0f; worst = math.max(worst, still); }
                    first = false; was = s.Pos.xz; speed = s.Speed; return t > 0.5f ? steer : 0f;
                }, 10f, road: Way, ahead: line);
                runs++; if (worst > 0.07f) { stood++; log.AppendLine($"{fps} fps, notch {notch}, seed {seed}, {kmh} km/h, steer {steer}: stood {worst:0.00} s"); }
            }
            // Where the road under it ends the car goes on only while its middle stays on the road (never over the inside of a hairpin): steered hard into a step in the edge it may stand (155 runs before, 2 now).
            Assert.LessOrEqual(stood, ends ? 2 : 0, $"of {runs} runs\n{log}");
        }

        /// <summary>
        /// 27 Dec 2026 (Tools/drivescan): led round a corner of the edge, the car's way was turned by up to 80 degrees in one frame and the car itself was not: it went on sideways for two seconds, turning, and came to
        /// a stop facing back (5 to 15 times in 150 s in Oslo). Its place still follows the road at once; its way and the car come round together.
        /// </summary>
        [Test]
        public void TheEdgeNeverThrowsTheCarSideways()
        {
            bool Way(float2 at, float2 vel, out float2 along, out float2 mid) { along = new float2(0, vel.y < 0 ? -1 : 1); mid = new float2(-at.x, 0); return math.abs(vel.y) > 0.25f * math.length(vel); }
            var log = new System.Text.StringBuilder(); int thrown = 0, runs = 0;
            foreach (int fps in new[] { 60, 20 }) foreach (float notch in new[] { 0f, 1.5f, 3f }) for (int seed = 1; seed <= 6; seed++) foreach (float kmh in new[] { 50f, 80f, 120f }) foreach (float steer in new[] { 0.4f, -0.4f, 0.1f })
            {
                float worst = 0f;
                Drive(true, 1f / fps, Rough(seed, notch == 0f ? 1f : 0.3f, notch, seed > 3), new float2(0f, -1500f), kmh, (t, s) => { if (t > 0.5f && s.Speed > 8f) worst = math.max(worst, math.degrees(math.abs(math.atan2(s.VR, math.abs(s.VF))))); return t > 0.5f ? steer : 0f; }, 10f, road: Way);
                runs++; if (worst > 25f) { thrown++; log.AppendLine($"{fps} fps, notch {notch}, seed {seed}, {kmh} km/h, steer {steer}: {worst:0} deg sideways"); }
            }
            Assert.AreEqual(0, thrown, $"of {runs} runs\n{log}");
        }

        /// <summary>26 Dec 2026, Fetsund: leaning on the bridge's railing at full gas took the car from 78 to 3 km/h; into a roundabout at 87 km/h it goes round at 40.</summary>
        [Test]
        public void ARailingLeavesTheSpeedAndARoundaboutTakesItTo40()
        {
            var guide = new LearnerGuide { Road = (float2 at, float2 vel, out float2 along, out float2 mid) => { along = new float2(0, 1); mid = new float2(-at.x, 0); return at.y < 1000f; } };
            float2 z = new float2(0, 1), at = new float2(4, 0), v = new float2(2, 21); float dt = 1f / 60f;
            Assert.IsFalse(guide.GoesOn(0f, new float2(0, 20), z, 20f, dt, out _, out _), "not armed: a car put down in the wild");
            var car = CarController.GuideView(CarState.Create(CarSpec.For(CarKind.Porsche), 1), CarSpec.For(CarKind.Porsche), 0f);
            guide.Before(car, _ => LearnerGround.Drivable, dt);
            Assert.IsTrue(guide.GoesOn(at, v, z, 5f, dt, out var on, out var aside)); Assert.AreEqual(math.length(v), math.length(on), 0.01f); Assert.Less(on.x, 0f, "a little away from the railing"); Assert.Less(aside.x, 0f);
            Assert.IsTrue(guide.GoesOn(at, v, z, 25f, dt, out on, out _)); Assert.AreEqual(25f, math.length(on), 0.01f, "the engine pulls: it goes faster along the railing");
            Assert.IsTrue(guide.GoesOn(at, new float2(24, 1), z, 24f, dt, out on, out _)); Assert.AreEqual(11f, math.length(on), 0.01f, "into the ring");
            bool Pinned(float2 p) { bool led = false; for (int i = 0; i < 100 && !led; i++) led = guide.GoesOn(p, 0f, z, 0.1f, dt, out on, out _); return led; }
            Assert.IsFalse(guide.GoesOn(at, 0f, z, 0.1f, dt, out on, out _), "at walking pace the driver turns round there"); Assert.IsTrue(Pinned(at)); Assert.Greater(on.y, 0f, "a car that stands against a wall comes off it");
            Assert.IsFalse(guide.GoesOn(new float2(4, 2000), new float2(0, 20), z, 20f, dt, out _, out _), "the road ends: a wall there stops it");
            Assert.IsTrue(Pinned(new float2(4, 2000)), "but never pins it");
            guide.Braking = true; Assert.IsTrue(guide.GoesOn(at, v, z, 5f, dt, out on, out _)); Assert.AreEqual(5f, math.length(on), 0.01f, "the driver brakes");
        }

        /// <summary>
        /// Owner 26 Dec 2026: "In learner mode allow driving outside roads at below 5km/h for turning car around etc". Full lock at 4 km/h goes round over the roadside; with the gas down out there it
        /// stays at 5 km/h; back on the road it drives as before; at 30 km/h the roadside holds; it does not go into water.
        /// </summary>
        [Test]
        public void AtWalkingPaceTheCarMayLeaveTheRoadToTurnRound([Values(60, 15)] int fps, [Values(false, true)] bool water)
        {
            float dt = 1f / fps; var spec = CarSpec.For(CarKind.Porsche); var ground = new RoadGround { On = Straight };
            var route = StageRoute.Make(new[] { new Utm33(0, -5000), new Utm33(0, 5000) }, new FlatGround { Height = _ => 100f }, roadWidth: 7f, surface: Surface.Asphalt);
            var guide = new LearnerGuide { Road = (float2 at, float2 vel, out float2 along, out float2 mid) => { along = new float2(0, vel.y < 0 ? -1 : 1); mid = new float2(-at.x, 0); return math.abs(vel.y) > 0.25f * math.length(vel); } };
            if (water) guide.MayLeave = p => math.abs(p.x) < Edge + 0.3f;
            Func<float2, LearnerGround> probe = p => Straight(p) ? LearnerGround.Drivable : LearnerGround.Blocked;
            var s = CarState.Create(spec, 7); CarSim.Reset(ref s, spec, ground, new float2(1.5f, 0f), 0f);
            float outMost = 0f, fastOut = 0f; bool wasOut = false;
            void Run(float seconds, float kmh, float steer)
            {
                for (float t = 0f; t < seconds; t += dt)
                {
                    var input = new CarInput { Throttle = s.SpeedKmh < kmh ? 0.5f : 0f, Steer = steer, GripMode = SlideMode.Minimal };
                    input = CarController.LearnerInput(guide, ref s, spec, input, probe, dt, out var before);
                    CarSim.Step(ref s, spec, input, ground, route, ReadOnlySpan<WallBox>.Empty, dt);
                    CarController.LearnerKerb(guide, ref s, spec, before, probe, dt);
                    for (int w = 0; w < 4; w++) outMost = math.max(outMost, math.abs(LearnerGuide.Wheel(CarController.GuideView(s, spec, 0f), s.Pos.xz, s.Yaw, w).x) - Edge);
                    if (guide.Out) { wasOut = true; fastOut = math.max(fastOut, s.SpeedKmh); }
                }
            }
            Run(12f, 4f, 1f);
            if (water) { Assert.Less(outMost, 0.35f, "no wheel into the water"); return; }
            Assert.IsTrue(wasOut, "it may go off the road"); Assert.Greater(outMost, 0.8f);
            Run(4f, 60f, 0f);
            Assert.LessOrEqual(fastOut, 5.1f, "off the road no faster than 5 km/h, however much gas");
            // Back on: put on the road's middle by the driver, it speeds up and the roadside holds again.
            CarSim.Reset(ref s, spec, ground, new float2(0f, 50f), 0f); guide.Disarm(); outMost = 0f; wasOut = false;
            Run(5f, 40f, 0f); Assert.Greater(s.SpeedKmh, 35f); Run(5f, 40f, 0.5f);
            Assert.IsFalse(wasOut, "at 40 km/h the roadside holds"); Assert.Less(outMost, 0.6f);
        }

        /// <summary>
        /// 31 Dec 2026, the bridge on Nylandsveien (59.91235, 10.75838): full gas towards a deck that is suddenly 3 m narrower. Over a drop it brakes and no wheel goes over the edge; on the ground it does
        /// not slow for the roadside. A bridge in an even bend slows it nowhere.
        /// </summary>
        [Test]
        public void BeforeAnEdgeThatFallsAwayItBrakes([Values(60, 20)] int fps, [Values("notch", "ground", "bend")] string what)
        {
            const float Notch = 60f, R = 150f; float dt = 1f / fps; var spec = CarSpec.For(CarKind.Porsche); bool bend = what == "bend";
            Func<float2, bool> on = p => bend ? p.y < 0f ? math.abs(p.x) <= Edge : math.abs(math.distance(p, new float2(R, 0f)) - R) <= Edge : p.x >= -Edge && p.x <= (p.y < Notch ? Edge : Edge - 3f);
            var ground = new RoadGround { On = on }; Func<float2, LearnerGround> probe = p => on(p) ? LearnerGround.Drivable : LearnerGround.Blocked;
            var route = StageRoute.Make(new[] { new Utm33(0, -5000), new Utm33(0, 5000) }, new FlatGround { Height = _ => 100f }, roadWidth: 7f, surface: Surface.Asphalt);
            var guide = new LearnerGuide { Falls = p => what != "ground" && !on(p) }; int braked = 0; float over = 0f;
            guide.Road = (float2 at, float2 vel, out float2 along, out float2 mid) =>
            {
                along = new float2(0, 1); mid = new float2(-at.x, 0);
                if (bend && at.y > 0f) { var o = at - new float2(R, 0f); float d = math.length(o); along = new float2(o.y, -o.x) / d; mid = o / d * (R - d); }
                return true;
            };
            var s = CarState.Create(spec, 7); CarSim.Reset(ref s, spec, ground, new float2(bend ? 0f : Edge - 1.1f, bend ? -40f : 0f), 0f); s.Vel = new float2(0f, bend ? 22f : 16f); CarSim.SyncBodyVelocity(ref s);
            for (float t = 0f; t < 8f && (bend || s.Pos.z < Notch + 40f); t += dt)
            {
                var input = CarController.LearnerInput(guide, ref s, spec, new CarInput { Throttle = bend && s.SpeedKmh > 90f ? 0f : 1f, GripMode = SlideMode.Minimal }, probe, dt, out var before); if (guide.Brake > 0f) braked++;   // (the bend's own limit is LearnerBends')
                CarSim.Step(ref s, spec, input, ground, route, ReadOnlySpan<WallBox>.Empty, dt); CarController.LearnerKerb(guide, ref s, spec, before, probe, dt);
                for (int w = 0; w < 4; w++) { var at = LearnerGuide.Wheel(CarController.GuideView(s, spec, 0f), s.Pos.xz, s.Yaw, w); if (!on(at)) over = math.max(over, 0.01f + math.distance(at, math.clamp(at, new float2(-Edge, -1000f), new float2(at.y < Notch ? Edge : Edge - 3f, 1000f)))); }
            }
            if (what == "notch") { Assert.Greater(braked, 0, "it brakes"); Assert.Greater(s.Pos.z, Notch + 5f, "and goes on"); Assert.Less(over, 0.15f, "no wheel over the edge"); }
            else { Assert.AreEqual(0, braked); Assert.Greater(s.SpeedKmh, 60f); }
        }

        /// <summary>
        /// 27 Dec 2026 (Tools/drivescan): full gas and no steering to a street corner of 12 m radius from 100 km/h. Without the road ahead the roadside throws the car round; with it
        /// (<see cref="LearnerBends"/>) it slows late, is steered round on its tyres, and is on its way again. A bend of 400 m radius costs it nothing.
        /// </summary>
        [Test]
        public void AStreetCornerIsDrivenRoundAndAGentleBendAtFullGas([Values(60, 20)] int fps, [Values(1f, -1f)] float hand, [Values(12f, 400f)] float R)
        {
            float dt = 1f / fps, arc = math.min(math.PI / 2f, 300f / R);
            // North to the origin, round by the angle arc (hand 1: to the right), then straight on.
            (float2 at, float2 along) Middle(float w)
            {
                float a = math.clamp(w / R, 0f, arc), past = math.max(0f, w - R * arc), before = math.min(0f, w); var d = new float2(math.sin(a), math.cos(a));
                var p = new float2(R - R * math.cos(a), R * math.sin(a) + before) + d * past; return (new float2(p.x * hand, p.y), new float2(d.x * hand, d.y));
            }
            float Way(float2 p)
            {
                var q = new float2(p.x * hand, p.y); if (q.y < 0f) return q.y; float a = math.atan2(q.y, R - q.x); if (a >= 0f && a <= arc) return R * a;
                return R * arc + math.max(0f, math.dot(q - new float2(R - R * math.cos(arc), R * math.sin(arc)), new float2(math.sin(arc), math.cos(arc))));
            }
            bool On(float2 p) => math.distance(p, Middle(Way(p)).at) <= Edge;
            (float slip, float off, float least, float way) Go(bool ahead)
            {
                var ground = new RoadGround { On = On }; var spec = CarSpec.For(CarKind.Porsche); var s = CarState.Create(spec, 7);
                var route = StageRoute.Make(new[] { new Utm33(0, -5000), new Utm33(0, 5000) }, new FlatGround { Height = _ => 100f }, roadWidth: 7f, surface: Surface.Asphalt);
                CarSim.Reset(ref s, spec, ground, new float2(1.5f, -160f), 0f); s.Vel = new float2(0f, 28f); CarSim.SyncBodyVelocity(ref s); s.Speed = 28f;
                bool Road(float2 at, float2 vel, out float2 along, out float2 mid) { var m = Middle(Way(at)); along = m.along; mid = m.at - at; return true; }
                var line = new LearnerBends(); var guide = new LearnerGuide { Road = Road, Ahead = ahead ? line : null }; Func<float2, LearnerGround> probe = p => On(p) ? LearnerGround.Drivable : LearnerGround.Blocked;
                float slip = 0f, off = 0f, least = 999f, look = 0f;
                for (float t = 0f; t < 14f; t += dt)
                {
                    if (ahead && (look -= dt) <= 0f)
                    {
                        look = 0.1f; line.Clear(); float w = Way(s.Pos.xz); for (int i = 0; i < LearnerBends.Points; i++) { var m = Middle(w + i * LearnerBends.Step); line.Add(m.at, m.along, Edge); }
                        float cap = line.Cap(LearnerBends.GripShare * 11.6f, LearnerBends.Plan); s.Governor = cap < 80f ? cap : 0f; s.GovernorPull = LearnerBends.Brake;
                    }
                    var input = CarController.LearnerInput(guide, ref s, spec, new CarInput { Throttle = 1f, GripMode = SlideMode.Minimal }, probe, dt, out var before);
                    CarSim.Step(ref s, spec, input, ground, route, ReadOnlySpan<WallBox>.Empty, dt); CarController.LearnerKerb(guide, ref s, spec, before, probe, dt);
                    if (s.Speed > 4f) slip = math.max(slip, math.degrees(math.abs(math.atan2(s.VR, math.abs(s.VF))))); least = math.min(least, s.SpeedKmh);
                    for (int i = 0; i < 4; i++) { var p = LearnerGuide.Wheel(CarController.GuideView(s, spec, 0f), s.Pos.xz, s.Yaw, i); off = math.max(off, math.distance(p, Middle(Way(p)).at) - Edge); }
                }
                return (slip, off, least, Way(s.Pos.xz));
            }
            var was = Go(false); var now = Go(true);
            string how = $"slip {now.slip:0} deg (without {was.slip:0}), a wheel {now.off:0.00} m off (without {was.off:0.00}), least {now.least:0} km/h (without {was.least:0}), {now.way:0} m on (without {was.way:0})";
            Assert.Less(now.slip, 12f, how); Assert.Less(now.off, 0.1f, how);
            if (R > 100f) Assert.Greater(now.least, 99f, how); else { Assert.Greater(now.least, 28f, how); Assert.Greater(now.way, 120f, how); }
        }

        /// <summary>A car that set off with a wheel on the verge along the road is moved in and drives on, not held at 5 km/h.</summary>
        [Test]
        public void HalfOffTheRoadItComesBackOnAndSpeedsUp()
        {
            float dt = 1f / 60f; var spec = CarSpec.For(CarKind.Porsche); var ground = new RoadGround { On = Straight };
            var route = StageRoute.Make(new[] { new Utm33(0, -5000), new Utm33(0, 5000) }, new FlatGround { Height = _ => 100f }, roadWidth: 7f, surface: Surface.Asphalt);
            var guide = new LearnerGuide { Road = (float2 at, float2 vel, out float2 along, out float2 mid) => { along = new float2(0, vel.y < 0 ? -1 : 1); mid = new float2(-at.x, 0); return true; } };
            Func<float2, LearnerGround> probe = p => Straight(p) ? LearnerGround.Drivable : LearnerGround.Blocked;
            var s = CarState.Create(spec, 7); CarSim.Reset(ref s, spec, ground, new float2(Edge - 1.1f, 0f), 0f);
            void Run(float seconds, float kmh, float steer)
            {
                for (float t = 0f; t < seconds; t += dt)
                {
                    var input = new CarInput { Throttle = s.SpeedKmh < kmh ? 0.5f : 0f, Brake = s.SpeedKmh > kmh + 1f ? 0.5f : 0f, Steer = steer, GripMode = SlideMode.Minimal };
                    input = CarController.LearnerInput(guide, ref s, spec, input, probe, dt, out var before);
                    CarSim.Step(ref s, spec, input, ground, route, ReadOnlySpan<WallBox>.Empty, dt);
                    CarController.LearnerKerb(guide, ref s, spec, before, probe, dt);
                }
            }
            for (int i = 0; i < 40 && !guide.Out; i++) Run(0.25f, 4f, 0.4f);
            Assert.IsTrue(guide.Out);
            Run(8f, 50f, 0f);
            Assert.IsFalse(guide.Out); Assert.Greater(s.SpeedKmh, 30f);
        }

        [Test]
        public void ReversingStaysOnTheRoad()
        {
            var off = Drive(false, 1f / 60f, Straight, new float2(0f, -4000f), 0f, (t, s) => t > 1.5f ? 1f : 0f, 8f, reverse: true);
            Assert.Greater(off.MaxWheelOut, 10f);
            var on = Drive(true, 1f / 60f, Straight, new float2(0f, -4000f), 0f, (t, s) => t > 1.5f ? 1f : 0f, 8f, reverse: true);
            Assert.AreEqual(0, on.FramesOff, "the rear wheels lead and stay on");
            Assert.Less(on.MaxYawStepDeg, 3f);
        }
    }
}
