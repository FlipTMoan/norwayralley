using System;
using NUnit.Framework;
using Rally.Core;
using Rally.Track;
using Rally.Vehicle;
using Unity.Mathematics;

namespace Rally.Tests.Edit.Vehicle
{
    /// <summary>
    /// Turning circle and the grip limit (owner 2026-12-10: "the turn radius of the cars should be improved, but when turning too
    /// abruptly sideways sliding occurs"). Before, a hard cap held every car on every surface to the same 1.1·μ·g of yaw whatever the
    /// steering did, so a sudden full lock at speed turned exactly like a gradual one and never slid on asphalt. Now (CarSim two-axle
    /// model) a gradual input holds the line, a sudden one at speed overwhelms the rear tyres (more the higher the sliding level), and
    /// letting go recovers on levels 0–2. Measured on an open asphalt pad, so the car never runs off a test strip mid-turn.
    /// </summary>
    public class SteeringTests
    {
        /// <summary>A flat pad of one surface everywhere, with a long straight route so the sim counts it as road.</summary>
        class Pad : IGround
        {
            public Surface Surface = Surface.Asphalt;
            public virtual float HeightAt(float2 xz) => 100f;
            public Surface SurfaceAt(float2 xz) => Surface;
            public WaterSample WaterAt(float2 xz) => WaterSample.Dry;
            public bool IsLoaded(float2 xz) => true;
        }

        static StageRoute route;
        static StageRoute Route => route ??= StageRoute.Make(new[] { new Utm33(0, -3000), new Utm33(0, 3000) }, new Pad(), roadWidth: 8f, surface: Surface.Asphalt);

        static void Step(ref CarState s, in CarSpec spec, Pad pad, CarInput input, SlideMode mode, float dt)
        {
            input.GripMode = mode;
            CarSim.Step(ref s, spec, input, pad, Route, ReadOnlySpan<WallBox>.Empty, dt);
        }

        static CarState Rolling(in CarSpec spec, Pad pad, float kmh, SlideMode mode, float dt)
        {
            var s = CarState.Create(spec, 42);
            CarSim.Reset(ref s, spec, pad, float2.zero, 0f);
            s.VF = kmh / 3.6f;
            for (int i = 0; i < 30; i++) Step(ref s, spec, pad, ScriptedDriver.Cruise(s.SpeedKmh, kmh), mode, dt);
            return s;
        }

        struct Turn { public float PeakSlip, EndSlip, Kmh; }

        /// <summary>
        /// Full lock at <paramref name="kmh"/> on cruise control, reached in <paramref name="ramp"/> s and held for
        /// <paramref name="hold"/> s, then straight ahead until 3.5 s: the peak body slip angle (deg), the one at the end, the speed.
        /// </summary>
        static Turn FullLock(CarKind kind, float kmh, float ramp, SlideMode mode, float hold = 99f, float dt = 1f / 60f, Surface surface = Surface.Asphalt)
        {
            var spec = CarSpec.For(kind);
            var pad = new Pad { Surface = surface };
            var s = Rolling(spec, pad, kmh, mode, dt);
            float peak = 0f, slip = 0f;
            for (float t = 0f; t < 3.5f; t += dt)
            {
                var input = ScriptedDriver.Cruise(s.SpeedKmh, kmh);
                input.Steer = t < hold ? math.saturate(t / ramp) : 0f;
                Step(ref s, spec, pad, input, mode, dt);
                slip = math.degrees(math.atan2(math.abs(s.VR), math.abs(s.VF)));
                peak = math.max(peak, slip);
            }
            return new Turn { PeakSlip = peak, EndSlip = slip, Kmh = s.SpeedKmh };
        }

        /// <summary>Kerb-to-kerb turning circle (m): the outer front wheel's path at walking pace and full lock, plus a tyre's width.</summary>
        static float KerbToKerb(CarKind kind)
        {
            var spec = CarSpec.For(kind);
            var pad = new Pad();
            var s = Rolling(spec, pad, 5f, SlideMode.Minimal, 1f / 60f);
            float2 lo = 1e9f, hi = -1e9f;
            for (int i = 0; i < 60 * 30; i++)
            {
                var input = ScriptedDriver.Cruise(s.SpeedKmh, 5f);
                input.Steer = 1f;
                Step(ref s, spec, pad, input, SlideMode.Minimal, 1f / 60f);
                var w = CarSim.WheelOffset(spec, 0);   // front left: the outer wheel turning right
                var p = s.Pos.xz + CarSim.Forward(s.Yaw) * w.y + CarSim.Right(s.Yaw) * w.x;
                if (i > 60 * 12) { lo = math.min(lo, p); hi = math.max(hi, p); }
            }
            return 0.5f * ((hi.x - lo.x) + (hi.y - lo.y)) + 0.2f;
        }

        [Test]
        public void ACrossFallDoesNotTurnTheCar()
        {
            // The rear's extra grip on the lower levels must not make it stiffer at small slip, or a 2.5 % cross-fall turned the nose
            // downhill (1.3°, 5 m off line in 400 m with the wheel straight); the old model held the yaw at the steering's 0.
            var spec = CarSpec.For(CarKind.Porsche);
            var pad = new Tilted { Tilt = 0.025f };
            var s = CarState.Create(spec, 42);
            CarSim.Reset(ref s, spec, pad, float2.zero, 0f);
            for (int i = 0; i < 60 * 40 && s.Pos.z < 400f; i++) Step(ref s, spec, pad, new CarInput { Throttle = 0.7f }, SlideMode.Minimal, 1f / 60f);
            Assert.Greater(s.Pos.z, 399f);
            Assert.Less(math.abs(s.Pos.x), 1f, $"{s.Pos.x:F2} m off line after 400 m (0.85 m before the two-axle model)");
            Assert.Less(math.abs(math.degrees(s.Yaw)), 0.2f, $"heading {math.degrees(s.Yaw):F2}°");
        }

        sealed class Tilted : Pad { public float Tilt; public override float HeightAt(float2 xz) => 100f + Tilt * xz.x; }

        /// <summary>The car's path radius (m) after 10 s at full lock on cruise control at <paramref name="kmh"/>.</summary>
        static float PathRadius(CarKind kind, float kmh)
        {
            var spec = CarSpec.For(kind);
            var pad = new Pad();
            var s = Rolling(spec, pad, kmh, SlideMode.Minimal, 1f / 60f);
            for (int i = 0; i < 60 * 10; i++)
            {
                var input = ScriptedDriver.Cruise(s.SpeedKmh, kmh);
                input.Steer = 1f;
                Step(ref s, spec, pad, input, SlideMode.Minimal, 1f / 60f);
            }
            return s.Speed / math.max(1e-3f, math.abs(s.YawVel));
        }

        [Test]
        public void TurningCircleAtWalkingPaceIsTheRealCarsOrTighter()
        {
            string log = "";
            foreach (var k in Garage.Choosable) log += $"{k} {KerbToKerb(k):F1} m  ";
            UnityEngine.Debug.Log("Kerb to kerb: " + log);
            Assert.Less(KerbToKerb(CarKind.Volvo240), 10.2f, "the 240's real 9.9 m: " + log);
            Assert.Less(KerbToKerb(CarKind.Ranger), 13.2f, "the Ranger's real 12.7 m: " + log);
            Assert.Less(KerbToKerb(CarKind.Carrera), 10.95f, "a 911 3.2 turns in 10.95 m: " + log);
            foreach (var k in Garage.Choosable) Assert.Greater(KerbToKerb(k), 7.5f, "no car turns on the spot: " + log);
        }

        [Test]
        public void FullLockAtTownSpeedTurnsTight()
        {
            // Before: 3.8 m at 20 km/h (the lock shrank with speed alone), 6.0 m at 30 km/h, 10.7 m at 40 km/h.
            float r20 = PathRadius(CarKind.Carrera, 20f), r30 = PathRadius(CarKind.Carrera, 30f), r40 = PathRadius(CarKind.Carrera, 40f);
            string m = $"Carrera full lock: {r20:F1} m at 20, {r30:F1} m at 30, {r40:F1} m at 40 km/h";
            UnityEngine.Debug.Log(m);
            Assert.Less(r20, 3.4f, m);
            Assert.Less(r30, 6.6f, m);
            Assert.Less(r40, 10.8f, m);
        }

        [Test]
        public void ASuddenFullLockAtSpeedSlidesAGradualOneHoldsTheLine()
        {
            string log = "";
            float prev = 0f;
            for (int level = 0; level < 4; level++)
            {
                var mode = (SlideMode)level;
                var sudden = FullLock(CarKind.Carrera, 90f, 0.05f, mode);
                var gradual = FullLock(CarKind.Carrera, 90f, 1f, mode);
                var caught = FullLock(CarKind.Carrera, 90f, 0.05f, mode, hold: 0.6f);
                log += $"L{level}: sudden {sudden.PeakSlip:F1}° gradual {gradual.PeakSlip:F1}° let go {caught.EndSlip:F1}°  ";
                Assert.Greater(sudden.PeakSlip, gradual.PeakSlip * 1.6f, "a sudden full lock slides well beyond a gradual one: " + log);
                Assert.GreaterOrEqual(sudden.PeakSlip, prev * 0.98f, "each level slides at least as much as the one below: " + log);
                prev = sudden.PeakSlip;
                if (level < 3) Assert.Less(gradual.PeakSlip, 8f, "gradual: the car holds its line: " + log);
                if (level < 3) Assert.Less(caught.EndSlip, 1f, "let go of the wheel and the slide is over: " + log);
            }
            UnityEngine.Debug.Log("Step steer at 90 km/h: " + log);
            Assert.Greater(FullLock(CarKind.Carrera, 90f, 0.05f, SlideMode.Minimal).PeakSlip, 5f, "even level 0 slides when thrown: " + log);
            Assert.Greater(FullLock(CarKind.Carrera, 90f, 0.05f, SlideMode.Medium).PeakSlip, 12f, "level 2: the tail comes round: " + log);
            Assert.Greater(FullLock(CarKind.Carrera, 90f, 0.05f, SlideMode.Loose).PeakSlip, 60f, "level 3: a real slide: " + log);
        }

        [Test]
        public void TheSlideIsTheSameAt30And144FramesASecond()
        {
            foreach (var mode in new[] { SlideMode.Minimal, SlideMode.Medium })
            {
                float slow = FullLock(CarKind.Volvo240, 90f, 0.05f, mode, dt: 1f / 30f).PeakSlip;
                float fast = FullLock(CarKind.Volvo240, 90f, 0.05f, mode, dt: 1f / 144f).PeakSlip;
                Assert.AreEqual(fast, slow, 0.1f * fast + 0.2f, $"{mode}: {slow:F1}° at 30 Hz vs {fast:F1}° at 144 Hz");
            }
        }

        [Test]
        public void AHeldKeyWindsTheLockOnSlowerAtSpeedAndLetsGoFast()
        {
            int Frames(float speed, float from, float to)
            {
                float v = from; int n = 0;
                while (math.abs(v - to) > 1e-4f && n < 1000) { v = CarController.RampKeySteer(v, to, speed, 1f / 60f); n++; }
                return n;
            }
            Assert.AreEqual(6, Frames(0f, 0f, 1f), 1, "full lock in 0.1 s at walking pace");
            Assert.AreEqual(24, Frames(25f, 0f, 1f), 1, "0.4 s at 90 km/h");
            Assert.AreEqual(8, Frames(25f, 1f, 0f), 1, "let go three times as fast");
            Assert.AreEqual(8 + 24, Frames(25f, 1f, -1f), 1, "swap sides: back to the centre fast, then wound on as usual");
            Assert.AreEqual(0.25f, CarController.RampKeySteer(0f, 1f, 25f, 0.1f), 1e-4f, "a 0.1 s tap at 90 km/h: a quarter lock");
        }
    }
}
