using System;
using Rally.Core;
using Rally.Track;
using Rally.Vehicle;
using Unity.Mathematics;

namespace Rally.Opponents
{
    /// <summary>
    /// One AI car (plan §4): near the player it runs the same <see cref="CarSim.Step"/>, <see cref="CarSpec"/> and damage as the
    /// player's car with its own <see cref="CarState"/> and <see cref="RaceDriver"/> input; far away, or where the ground is not
    /// loaded, a kinematic progress model along its path: v grows with the car's acceleration (<see cref="Accel"/>, less the hill)
    /// up to the profile's speed, and the car moves <see cref="K"/>·v·dt along its racing line, K the calibrated physics/profile ratio. Handover keeps the place on the line
    /// and the speed. Houses push it out as they push the player (<see cref="ISolidGround.FootprintPush"/>, no PhysX). Pure: the
    /// game draws it (Gameplay/GameController.Opponents.cs) and the tests drive it on bare grounds.
    /// </summary>
    public sealed class OpponentCar
    {
        /// <summary>Physics within this distance of the player (m) when the ground there is loaded; kinematic beyond <see cref="FarMetres"/>.</summary>
        public const float NearMetres = 300f, FarMetres = 400f;
        /// <summary>Calibrated physics/profile ratio of the kinematic model (EditMode OpponentTests: kinematic vs physics within ±3 %).</summary>
        public const float DefaultK = 1.0f;

        public CarState State;
        public CarSpec Spec;
        public readonly PathBuffer Path;
        public readonly RaceDriver Driver = new RaceDriver();
        public SlideMode GripMode = SlideMode.Minimal;
        public float K = DefaultK;
        /// <summary>Metres along the stage line.</summary>
        public float S;
        /// <summary>The kinematic model's speed (m/s); in physics the car's own.</summary>
        public float KinSpeed;
        public bool Physics { get; private set; }
        public CarInput LastInput;

        // Survey counters (plan §8.2).
        public float OffroadMetres, StuckSeconds, Seconds;
        public int Handovers;
        float stuck;

        public OpponentCar(CarKind kind, StageRoute route, ulong seed = 7)
        {
            Spec = CarSpec.For(kind);
            State = CarState.Create(Spec, seed);
            Path = new PathBuffer(route) { Spec = Spec };
        }

        public float Speed => Physics ? State.Speed : KinSpeed;
        /// <summary>At the end of the stage line (its last 2.5 m sample).</summary>
        public bool Finished => S >= Path.Length - PathBuffer.Step;

        /// <summary>Near or far with hysteresis: physics within <see cref="NearMetres"/> on loaded ground, kinematic past <see cref="FarMetres"/> (or not loaded) when unseen.</summary>
        public static bool WantPhysics(bool now, float distance, bool loaded, bool seen)
        {
            if (!loaded) return false;
            if (!now) return distance <= NearMetres;
            return distance <= FarMetres || seen;
        }

        /// <summary>On the line at <paramref name="s"/>, standing (the grid), in physics when <paramref name="physics"/> and the ground is there.</summary>
        public void Place(float s, IGround ground, bool physics)
        {
            S = s;
            Path.Reset(s);
            Driver.Reset();
            KinSpeed = 0f;
            Physics = false;
            var p = Path.At(s);
            if (physics && ground != null && ground.IsLoaded(p.Line)) ToPhysics(ground);
            else PoseOnLine(p, ground, 0f);
        }

        /// <summary>One frame: change model if asked, then step it. <paramref name="frozen"/>: the countdown (standing, engine on).</summary>
        public void Step(float dt, IGround ground, IRoute route, bool physics, bool frozen)
        {
            Seconds += dt;
            if (physics && !Physics && ground != null && ground.IsLoaded(Path.At(S).Line)) { ToPhysics(ground); Handovers++; }
            else if (!physics && Physics) { ToKinematic(); Handovers++; }
            Path.Advance(S);
            if (Physics) StepPhysics(dt, ground, route, frozen);
            else StepKinematic(dt, ground, frozen);
        }

        void StepPhysics(float dt, IGround ground, IRoute route, bool frozen)
        {
            var layered = ground as ILayeredGround;
            if (layered != null) layered.ReferenceY = State.Pos.y;
            // Past the end of the line it stops (brake under half: a full brake at a standstill selects reverse).
            var input = Finished ? new CarInput { Brake = 0.45f, GripMode = GripMode, Tyres = Path.Tyres, Winter = Path.Winter }
                                 : Driver.Drive(State, Spec, Path, S, GripMode, dt);
            input.Frozen = frozen;
            LastInput = input;
            var before = State.Pos.xz;
            CarSim.Step(ref State, Spec, input, ground, route, ReadOnlySpan<WallBox>.Empty, dt);
            if (ground is ISolidGround solids) PushOutOfHouses(solids);
            if (layered != null) layered.ReferenceY = float.NaN;
            S = Path.NearestS(State.Pos.xz, S, out _);
            KinSpeed = State.Speed;
            float moved = math.distance(before, State.Pos.xz);
            if (!State.OnRoad) OffroadMetres += moved;
            stuck = !frozen && input.Throttle > 0.5f && State.Speed < 1f ? stuck + dt : 0f;
            if (stuck > 3f) StuckSeconds += dt;
        }

        void StepKinematic(float dt, IGround ground, bool frozen)
        {
            if (!frozen && !Finished)
            {
                var p0 = Path.At(S);
                var sm = TyreGrip.Apply(SurfaceModel.For(p0.Surface), p0.Surface, Path.Winter, Path.Tyres);
                // Hills as CarSim takes them (SlopeG along the slope); the car runs on the racing line, shorter than the stage line in a bend.
                float a = Accel(Spec, sm, Spec.GripBonus(p0.Surface), KinSpeed) - CarSim.SlopeG * p0.Grade * math.rsqrt(1f + p0.Grade * p0.Grade);
                KinSpeed = math.max(0f, math.min(KinSpeed + a * dt, Path.SpeedAt(S)));
                S = math.min(S + K * KinSpeed * dt / p0.Stretch, Path.Length);
            }
            PoseOnLine(Path.At(S), ground, dt);
        }

        /// <summary>Houses as solids in plan view, as CarController.PushOutOfHouses: out of a footprint the car is half a metre into.</summary>
        void PushOutOfHouses(ISolidGround solids)
        {
            var box = Spec.BodySize;
            var c = State.Pos.xz + CarSim.Forward(State.Yaw) * Spec.BodyZ;
            if (!solids.FootprintPush(c, State.Yaw, box.z * 0.5f, box.x * 0.5f, 0.5f, out var push)) return;
            float len = math.length(push);
            CarSim.ApplyWallHit(ref State, push / len, len);
            CarSim.SyncBodyVelocity(ref State);
            State.VisualPos.xz = State.Pos.xz;
        }

        /// <summary>Far → near: the car on the racing line at S, at the kinematic speed along it, in the gear that speed wants.</summary>
        void ToPhysics(IGround ground)
        {
            var p = Path.At(S);
            var layered = ground as ILayeredGround;
            if (layered != null) layered.ReferenceY = p.RoadY + 1f;
            CarSim.Reset(ref State, Spec, ground, p.Line, p.Yaw);
            if (layered != null) layered.ReferenceY = float.NaN;
            State.Vel = p.Tangent * KinSpeed;
            CarSim.SyncBodyVelocity(ref State);
            State.Gear = GearFor(Spec, KinSpeed);
            float rpm = math.clamp(KinSpeed / (2f * math.PI * Spec.WheelRadius) * 60f * math.abs(Spec.GearRatio(State.Gear)) * Spec.FinalDrive, Spec.Idle, Spec.Redline);
            State.Rpm = State.RoadRpm = rpm;
            Driver.Reset();
            Physics = true;
        }

        /// <summary>Near → far: keep the place along the line and the speed.</summary>
        void ToKinematic()
        {
            S = Path.NearestS(State.Pos.xz, S, out _);
            KinSpeed = math.max(0f, math.dot(State.Vel, Path.At(S).Tangent));
            Physics = false;
        }

        /// <summary>The drawn pose of a kinematic car: on the line, on the ground when it is loaded (the graded line height otherwise), level.</summary>
        void PoseOnLine(in PathPoint p, IGround ground, float dt)
        {
            float y = p.RoadY;
            if (ground != null && ground.IsLoaded(p.Line))
            {
                var layered = ground as ILayeredGround;
                if (layered != null) layered.ReferenceY = p.RoadY + 1f;
                y = ground.HeightAt(p.Line);
                if (layered != null) layered.ReferenceY = float.NaN;
            }
            State.Pos = new float3(p.Line.x, y, p.Line.y);
            State.Yaw = p.Yaw;
            State.Vel = p.Tangent * KinSpeed;
            State.VF = KinSpeed; State.VR = 0f; State.Speed = KinSpeed;
            State.VisualPos = State.Pos;
            State.VisualRotation = quaternion.RotateY(p.Yaw);
            State.WheelSpin += KinSpeed / math.max(0.1f, Spec.WheelRadius) * dt;
            State.RearSpin = State.WheelSpin;
        }

        /// <summary>The forward gear whose revs at <paramref name="v"/> sit between the box's shift points (the highest that pulls).</summary>
        public static int GearFor(in CarSpec spec, float v)
        {
            int gear = 1;
            for (int g = 1; g < spec.GearCount; g++)
            {
                float rpm = v / (2f * math.PI * spec.WheelRadius) * 60f * math.abs(spec.GearRatio(g)) * spec.FinalDrive;
                if (rpm >= spec.Downshift) gear = g;
            }
            return gear;
        }

        /// <summary>
        /// Full-throttle acceleration on flat ground at <paramref name="v"/> (m/s²): the best gear's wheel force (CarSim's torque
        /// curve and power limit) within the driven wheels' grip, less rolling, the linear loss and air drag, as CarSim's substep.
        /// </summary>
        public static float Accel(in CarSpec spec, in SurfaceModel surface, float bonus, float v)
        {
            float best = 0f;
            for (int g = 1; g < spec.GearCount; g++)
            {
                float ratio = math.abs(spec.GearRatio(g)) * spec.FinalDrive;
                float rpm = v / (2f * math.PI * spec.WheelRadius) * 60f * ratio;
                if (rpm > spec.Redline) continue;
                float f = math.min(CarSim.EngineTorque(spec, math.max(rpm, spec.Idle)) * ratio / spec.WheelRadius, spec.Power / math.max(v, 3f));
                best = math.max(best, f);
            }
            float a = math.min(best / spec.Mass, surface.Mu * bonus * spec.DriveLoad * CarSim.Gravity);
            return a - surface.Rolling - v * v * surface.Drag * spec.Aero - 0.02f * v;
        }

        /// <summary>Move every position by −<paramref name="delta"/> (FloatingOrigin.Rebased).</summary>
        public void Shift(float2 delta)
        {
            State.Pos.xz -= delta;
            State.VisualPos.xz -= delta;
            State.LastDry -= delta;
            Path.Shift(delta);
        }
    }
}
