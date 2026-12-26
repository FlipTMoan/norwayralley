using Rally.Core;
using Unity.Mathematics;

namespace Rally.Vehicle
{
    /// <summary>Where the game puts the car in a frame (<see cref="CarController.Moved"/>): world x and z, yaw, m/s.</summary>
    public struct CarTrack
    {
        public float2 XZ;
        public float Yaw, Speed;
        /// <summary>The height of the road it is on (a deck, a tube, the street over it); NaN off the roads.</summary>
        public float Level;
        /// <summary>What it stands on is a road of the map.</summary>
        public bool OnRoad;
    }

    /// <summary>
    /// A car that is moved, not driven (GPS tracking mode, tasks/plan_20261226_gps_tracking.md): it is put where the game says, on the drawn ground, and everything
    /// that shows and sounds follows from the way it moves: the wheels turn by the speed, the front ones stand as the bend asks, the box
    /// shifts, gas and brake (engine sound, brake lamps) come from the speed's change. No forces, no contacts, no damage. Pure, for tests.
    /// </summary>
    public static class CarMove
    {
        /// <summary>Over deeper water than this (m) it stands on the water (aboard a ferry), level.</summary>
        const float Afloat = 0.3f;

        public static CarInput Step(ref CarState s, in CarSpec spec, IGround ground, in CarTrack to, float dt)
        {
            float turn = CarSim.WrapAngle(to.Yaw - s.Yaw) / dt, accel = (to.Speed - s.VF) / dt;
            s.Pos.xz = to.XZ;
            s.Yaw = to.Yaw;
            s.YawVel = CarSim.Damp(s.YawVel, math.clamp(turn, -2f, 2f), 6f, dt);
            s.Vel = CarSim.Forward(s.Yaw) * to.Speed;
            s.VF = to.Speed; s.VR = 0f; s.Speed = to.Speed;
            s.Distance += to.Speed * dt;
            s.Grounded = true; s.Tumbling = s.Drifting = s.HandbrakeOn = s.WrongWay = s.Spraying = false;
            s.AirTime = s.VerticalVel = s.GroundVy = s.Bounce = s.BounceVel = s.WheelSlip = s.TyreLimit = s.RollLoad = s.RollLoadVel = s.Crash = s.Splash = s.WaterDepth = s.SunkTime = 0f;
            s.HasPrevGroundY = false;
            s.SteerAngle = to.Speed > 0.5f ? math.clamp(math.atan(spec.Wheelbase * s.YawVel / math.max(to.Speed, 3f)), -0.6f, 0.6f) : CarSim.Damp(s.SteerAngle, 0f, 1f, dt);
            // Gas to hold the speed against air and road, more to gain some; the foot off, then the brake, to lose some.
            float push = accel + 0.1f + to.Speed * 0.012f;
            var input = new CarInput { Cruise = true, Steer = s.SteerAngle / 0.6f, Throttle = to.Speed < 0.3f ? 0f : math.saturate(push / 3f), Brake = accel < -0.8f || to.Speed < 0.1f ? math.saturate(-accel / 6f) * 0.45f + 0.12f : 0f };
            // The change of a frame is rough: the feet move slower than that.
            input.Throttle = s.Throttle = to.Speed < 0.3f ? 0f : CarSim.Damp(s.Throttle, input.Throttle, 4f, dt);
            s.AutoShift = true;
            if (s.Gear == CarSim.Reverse) s.Gear = 1;
            var health = s.Damage;
            CarSim.UpdateDrivetrain(ref s, spec, new CarInput { Cruise = true, Throttle = input.Throttle }, dt);
            s.Damage = health;   // nothing wears it

            if (!ground.IsLoaded(s.Pos.xz))
            {
                if (!float.IsNaN(to.Level)) s.Pos.y = to.Level;   // the road's own height until the ground is in
                Level(ref s, spec);
                return input;
            }
            var layered = ground as ILayeredGround;
            float was = layered?.ReferenceY ?? 0f;
            if (layered != null) layered.ReferenceY = float.IsNaN(to.Level) ? float.NaN : to.Level + 1f;
            try
            {
                var here = ground.SurfaceAt(s.Pos.xz);
                s.OnRoad = to.OnRoad || here == Surface.Asphalt || here == Surface.Gravel;
                s.SurfaceKind = here == Surface.Asphalt || here == Surface.Gravel || CarSim.IsLakeIce(here) ? here : s.OnRoad ? Surface.Asphalt : Surface.Offroad;
                var water = to.OnRoad ? WaterSample.Dry : ground.WaterAt(s.Pos.xz);
                if (water.Depth > Afloat) { s.Pos.y = water.SurfaceY; s.SurfaceKind = Surface.Asphalt; Level(ref s, spec); return input; }
                s.Pos.y = CarSim.ChassisGround(s, spec, ground);
                CarSim.UpdateVisual(ref s, spec, ground, dt);
            }
            finally { if (layered != null) layered.ReferenceY = was; }
            return input;
        }

        /// <summary>Level, on its wheels, with nothing to read the ground from.</summary>
        static void Level(ref CarState s, in CarSpec spec)
        {
            s.Pitch = s.Roll = s.BodyPitch = s.BodyRoll = 0f;
            s.WheelY = spec.WheelRadius;
            s.VisualPos = s.Pos;
            s.VisualRotation = quaternion.RotateY(s.Yaw);
        }
    }
}
