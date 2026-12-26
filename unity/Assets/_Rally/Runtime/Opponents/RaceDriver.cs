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
        /// <summary>The throttle is eased from this far off its line (m) and shut <see cref="WideSpan"/> m farther out.</summary>
        public float WideFrom = 0.4f, WideSpan = 0.6f, WideSlow = 0.1f, EdgeRoom = 0.35f;
        float integ;

        /// <summary>Among other cars (<see cref="RaceTraffic"/>): the highest speed it may go now (m/s, the following rule).</summary>
        public float SpeedCap = float.PositiveInfinity;
        /// <summary>Where to be sideways (m right of the centre line; NaN: the racing line), and the car being passed (−1 none).</summary>
        public float LatTarget = float.NaN;
        public int PassOf = -1;
        /// <summary>Blocking: a move under way and one used on this straight; courtesy: seconds with the player close behind, seconds left giving way.</summary>
        public bool Blocking, BlockUsed;
        public float Courtesy, Yield, YieldSpeed;
        /// <summary>The car's sideways shift from the racing line now (m), moved toward the target at <see cref="LatRate"/> m/s.</summary>
        public float Extra;
        public const float LatRate = 2f;

        public void Reset() => integ = 0f;

        /// <summary>A new start: no cap, the racing line, no pass, no shift.</summary>
        public void Clear() { integ = 0f; SpeedCap = float.PositiveInfinity; LatTarget = float.NaN; PassOf = -1; Extra = 0f; Blocking = BlockUsed = false; Courtesy = Yield = 0f; }

        /// <summary>Move <see cref="Extra"/> toward the lateral target at <paramref name="s"/> (both models call it once a frame).</summary>
        public void Blend(PathBuffer path, float s, float dt)
        {
            var p = path.At(s);
            float want = float.IsNaN(LatTarget) ? 0f : LatTarget - p.Offset;
            Extra += math.clamp(want - Extra, -LatRate * dt, LatRate * dt);
        }

        /// <summary>The steering point at <paramref name="p"/>: the racing line shifted by <see cref="Extra"/>, inside the corridor.</summary>
        public float2 Aim(PathBuffer path, in PathPoint p)
        {
            float lim = math.max(0f, p.Half - path.CarHalf - path.Margin);
            float off = math.clamp(p.Offset + Extra, -lim, lim);
            return p.Centre + new float2(p.Tangent.y, -p.Tangent.x) * off;
        }

        /// <summary>One frame of input for a car at stage metre <paramref name="s"/> on <paramref name="path"/>.</summary>
        public CarInput Drive(in CarState st, in CarSpec spec, PathBuffer path, float s, SlideMode mode, float dt)
        {
            var input = new CarInput { GripMode = mode, Tyres = path.Tyres, Winter = path.Winter, Grit = path.Grit };
            float v = math.max(0f, st.VF);
            var here = path.At(s);
            var (mu, brk) = SpeedProfile.Grip(spec, here.Surface, path.Winter, path.Tyres, path.Grit);

            // Speed: the profile a moment ahead.
            float look = 1f + v * LookTime;
            float vt = math.min(path.SpeedAt(s + look), SpeedCap);
            if (math.abs(Extra) > 0.2f)
            {
                // Off the racing line (passing, the grid) the bend is tighter on the inside: its limit there, braked for over 40 m.
                float a = 0.5f * mu * CarSim.Gravity * path.Skill;
                for (float d = 0f; d <= 40f; d += 5f)
                {
                    float kb = math.abs(path.At(s + d).Kappa);
                    if (kb < 1e-3f) continue;
                    float r = math.max(4f, 1f / kb - math.abs(Extra));
                    float vb = SpeedProfile.BendLimit(1f / r, mu, path.Skill);
                    vt = math.min(vt, math.sqrt(vb * vb + 2f * a * math.max(0f, d - look)));
                }
            }
            // Running wide (0 on its line … 1): less throttle and near the road's edge a little brake, so the tyres turn it back before
            // the road's edge (a powerful car spun its wheels straight on out of a bend on narrow gravel, 2.5 m off the centre; browser 2026-12-22).
            var right = new float2(here.Tangent.y, -here.Tangent.x);
            float wide = math.saturate((math.abs(math.dot(st.Pos.xz - Aim(path, here), right)) - WideFrom) / WideSpan);
            float room = here.Half - path.CarHalf - math.abs(math.dot(st.Pos.xz - here.Centre, right));   // to the road's edge
            if (v > 8f && room < EdgeRoom) vt = math.min(vt, v * (1f - WideSlow * math.saturate((EdgeRoom - room) / WideSpan)));
            float e = vt - v;
            if (e < -0.3f)
            {
                integ = 0f;
                float need = (v * v - vt * vt) / (2f * look)            // m/s² down to vt over the look,
                           + OverBrake * math.max(0f, v - math.min(here.Speed, SpeedCap));   // and harder while already over the profile here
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

            if (v > 8f) input.Throttle *= 1f - wide;

            // Steering: pure pursuit on the racing line.
            // In a tight bend a long look cuts the corner: no further than MaxLookRadii radii of the bend ahead.
            float ld = SteerLook + SteerLookTime * v;
            float k = math.max(math.abs(here.Kappa), math.abs(path.At(s + ld * 0.5f).Kappa));
            ld = math.clamp(MaxLookRadii / math.max(k, 1e-4f), MinLook, ld);
            var target = Aim(path, path.At(s + ld));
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
