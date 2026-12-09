using System.Collections.Generic;
using NUnit.Framework;
using Rally.Core;
using Rally.Track;
using Rally.Vehicle;
using Unity.Mathematics;

namespace Rally.Tests.Edit.Vehicle
{
    /// <summary>
    /// The car on banked bends and small steps (owner 2026-12-09: "sloping turns allowing higher speed driving"; research_20261209_car_games
    /// item 1): on a bend banked towards its inside the same car holds a higher speed before it slides out than on the flat bend, and the
    /// body rides on its four wheels, so a 10 cm step under one wheel lifts it a quarter as much (it followed the ground under its centre).
    /// </summary>
    public class BankedBendTests
    {
        const float R = 60f;

        /// <summary>A ring road round the origin, radius <see cref="R"/>, its cross section tilted by <see cref="Tan"/> (outside higher).</summary>
        sealed class Ring : IGround
        {
            public float Tan;
            public float HeightAt(float2 xz) => 100f + Tan * math.clamp(math.length(xz) - R, -20f, 20f);
            public Surface SurfaceAt(float2 xz) => Surface.Asphalt;
            public WaterSample WaterAt(float2 xz) => WaterSample.Dry;
            public bool IsLoaded(float2 xz) => true;
        }

        /// <summary>
        /// Drive clockwise round the ring at <paramref name="kmh"/> (cruise control, a steering controller on the line): true when the car
        /// stays within 3 m of the line for 8 s after settling.
        /// </summary>
        static bool Holds(float tan, float kmh) => Holds(tan, kmh, out _);

        static bool Holds(float tan, float kmh, out int takeoffs)
        {
            takeoffs = 0;
            var ground = new Ring { Tan = tan };
            var pts = new List<Utm33>();
            for (int k = 0; k <= 120; k++) { double a = math.PI - k * 2 * math.PI / 120; pts.Add(new Utm33(R * math.cos(a), R * math.sin(a))); }
            var route = StageRoute.Make(pts, ground, simplify: false, roadWidth: 8f, surface: Surface.Asphalt);
            var spec = CarSpec.For(CarKind.Porsche);
            var s = CarState.Create(spec, 42);
            CarSim.Reset(ref s, spec, ground, new float2(-R, 0f), 0f);
            s.VF = kmh / 3.6f;
            for (int i = 0; i < 60 * 11; i++)
            {
                var p = s.Pos.xz; float r = math.length(p);
                var t = new float2(p.y, -p.x) / math.max(r, 1e-3f);   // clockwise tangent
                var f = CarSim.Forward(s.Yaw); var rt = CarSim.Right(s.Yaw);
                float angle = math.atan2(math.dot(t, rt), math.dot(t, f));
                float steer = math.clamp(0.25f + 0.25f * (r - R) + 2.5f * angle, -1f, 1f);
                var input = ScriptedDriver.Cruise(s.SpeedKmh, kmh);
                input.Steer = steer;
                input.GripMode = SlideMode.Minimal;
                bool was = s.Grounded;
                CarSim.Step(ref s, spec, input, ground, route, System.ReadOnlySpan<WallBox>.Empty, 1f / 60f);
                if (was && !s.Grounded) takeoffs++;
                if (i > 60 * 3 && math.abs(math.length(s.Pos.xz) - R) > 3f) return false;
            }
            return math.abs(s.SpeedKmh - kmh) < 8f;
        }

        static float MaxKmh(float tan)
        {
            float best = 0f;
            for (float kmh = 40f; kmh <= 160f; kmh += 2f) { if (Holds(tan, kmh)) best = kmh; else if (best > 0f) break; }
            return best;
        }

        [Test]
        public void ABankedBendHoldsAHigherSpeedThanAFlatOne()
        {
            float flat = MaxKmh(0f), banked = MaxKmh(0.08f), adverse = MaxKmh(-0.08f);
            string report = $"R {R} m: flat {flat} km/h, banked 8 % {banked} km/h, adverse 8 % {adverse} km/h";
            UnityEngine.Debug.Log("BankedBend: " + report);
            Assert.Greater(flat, 40f, report);
            Assert.GreaterOrEqual(banked, flat + 4f, "banked towards the inside: faster: " + report);
            Assert.Less(adverse, banked, "tilted outwards: slower than banked: " + report);
            Assert.IsTrue(Holds(0.08f, banked, out int jumps));
            Assert.AreEqual(0, jumps, "the banked bend at its limit never lifts the car off the ground");
        }

        [Test]
        public void AStepUnderOneWheelLiftsTheBodyAQuarterAsMuch()
        {
            // 10 cm high, 1 m long, under the left wheels and the car's centre line (x −2 … +0.1), the right wheels beside it.
            float Bump(float2 xz) => xz.x > -2f && xz.x < 0.1f && xz.y > 0f && xz.y < 1f ? 0.1f : 0f;
            var ground = Worlds.Road(_ => 100f, 1200f, new Utm33(0, -500), new Utm33(0, 500), 3.4f, Surface.Asphalt);
            ground.Bumps = Bump;
            var car = new TestCar(ground);
            car.Reset(0f, -40f, 0f);
            car.S.VF = 50f / 3.6f;
            float baseY = float.NaN, peak = 0f;
            for (int i = 0; i < 60 * 8 && car.S.Pos.z < 20f; i++)
            {
                car.Update(1f / 60f, ScriptedDriver.Cruise(car.S.SpeedKmh, 50f));
                if (car.S.Pos.z > -15f && car.S.Pos.z < -5f) baseY = car.S.Pos.y;
                if (car.S.Pos.z > -3f && !float.IsNaN(baseY)) peak = math.max(peak, car.S.Pos.y - baseY);
            }
            Assert.IsFalse(float.IsNaN(baseY));
            Assert.LessOrEqual(peak, 0.03f, $"body lift over a 10 cm step under one wheel: {peak:F3} m");
            Assert.Greater(peak, 0.01f, $"but it is felt: {peak:F3} m");
        }
    }
}
