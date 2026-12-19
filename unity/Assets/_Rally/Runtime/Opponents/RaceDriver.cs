using Rally.Vehicle;
using Unity.Mathematics;

namespace Rally.Opponents
{
    /// <summary>
    /// The AI driver (plan §3.3): the same pedals and wheel as the player (<see cref="CarInput"/>), like <see cref="ScriptedDriver"/>
    /// but on a racing line with a speed profile. Throttle and brake follow the profile a little ahead (v·<see cref="LookTime"/>): a PI
    /// on the speed error, and the brake pedal the deceleration down to that speed asks for, so a car on the braking envelope brakes
    /// at the profile's share (harder when already too fast). Steering is pure pursuit on the line (<see cref="SteerLook"/> m +
    /// <see cref="SteerLookTime"/>·v ahead, shorter in tight bends),
    /// turned into a wheel angle with the car's own lock at this speed (<see cref="CarSim.SteerAngle"/>), plus yaw-rate damping. A slip
    /// guard eases the throttle while the car slides or its wheels spin. Pure: tests drive it in a bare CarSim.
    /// </summary>
    public sealed class RaceDriver
    {
        public float LookTime = 0.3f;
        public float SteerLook = 4f;
        public float SteerLookTime = 0.5f;
        /// <summary>Steering input per rad/s of yaw-rate error.</summary>
        public float YawDamp = 0.25f;
        public float Kp = 0.8f, Ki = 0.4f;
        /// <summary>Extra braking (m/s² per m/s) while faster than the profile allows where the car is.</summary>
        public float OverBrake = 4f;
        /// <summary>The steering look-ahead stays within this many radii of the bend, and at least <see cref="MinLook"/> m.</summary>
        public float MaxLookRadii = 0.7f, MinLook = 3f;
        float integ;

        public void Reset() => integ = 0f;

        /// <summary>One frame of input for a car at stage metre <paramref name="s"/> on <paramref name="path"/>.</summary>
        public CarInput Drive(in CarState st, in CarSpec spec, PathBuffer path, float s, SlideMode mode, float dt)
        {
            var input = new CarInput { GripMode = mode, Tyres = path.Tyres, Winter = path.Winter };
            float v = math.max(0f, st.VF);
            var here = path.At(s);
            var (mu, brk) = SpeedProfile.Grip(spec, here.Surface, path.Winter, path.Tyres);

            // Speed: the profile a moment ahead.
            float look = 1f + v * LookTime;
            float vt = path.SpeedAt(s + look);
            float e = vt - v;
            if (e < -0.3f)
            {
                integ = 0f;
                float need = (v * v - vt * vt) / (2f * look)            // m/s² down to vt over the look,
                           + OverBrake * math.max(0f, v - here.Speed);   // and harder while already over the profile here
                input.Brake = math.saturate(need / math.max(0.5f, 21f * brk));
            }
            else
            {
                integ = math.clamp(integ + Ki * e * dt, 0f, 0.5f);
                input.Throttle = math.saturate(Kp * e + integ);
            }
            // Slip guard: a sliding car or spinning wheels get less throttle.
            float slide = math.abs(st.VR) / math.max(3f, math.abs(st.VF));
            if (slide > 0.12f) input.Throttle *= 0.4f;
            if (math.abs(st.WheelSlip) > CarSim.SlipFull * 0.6f) input.Throttle *= 0.6f;

            // Steering: pure pursuit on the racing line.
            // In a tight bend a long look cuts the corner: no further than MaxLookRadii radii of the bend ahead.
            float ld = SteerLook + SteerLookTime * v;
            float k = math.max(math.abs(here.Kappa), math.abs(path.At(s + ld * 0.5f).Kappa));
            ld = math.clamp(MaxLookRadii / math.max(k, 1e-4f), MinLook, ld);
            var target = path.At(s + ld).Line;
            var to = target - st.Pos.xz;
            float x = math.dot(to, CarSim.Right(st.Yaw)), z = math.dot(to, CarSim.Forward(st.Yaw));
            float d2 = math.max(1f, x * x + z * z);
            float kappa = 2f * x / d2;                                  // + right, as the steer
            float loose = SurfaceModel.For(here.Surface).Loose * GripMode.For(mode).Loose;
            float lockAngle = CarSim.SteerAngle(spec, v, mu * CarSim.AxleGrip * (1f + CarSim.LooseSteer * loose));
            float steer = math.atan(kappa * spec.Wheelbase) / math.max(0.01f, lockAngle);
            steer += YawDamp * (kappa * v - st.YawVel);
            input.Steer = math.clamp(steer, -1f, 1f);
            return input;
        }
    }
}
