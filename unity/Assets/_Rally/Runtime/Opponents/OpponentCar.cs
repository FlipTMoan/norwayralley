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
        /// <summary>Seconds a house has pushed this car out so far (surveys).</summary>
        public float HouseSeconds;
        float stuck, reached;
        /// <summary>Seconds without progress though free to go.</summary>
        public float StuckFor => stuck;

        public OpponentCar(CarKind kind, StageRoute route, ulong seed = 7)
        {
            Spec = CarSpec.For(kind);
            State = CarState.Create(Spec, seed);
            Path = new PathBuffer(route) { Spec = Spec };
        }

        public float Speed => Physics ? State.Speed : KinSpeed;
        /// <summary>The race's finish line on the stage (m; infinite: the stage's own end). An endless stage has no end: the race length sets it.</summary>
        public float FinishAt = float.PositiveInfinity;

        /// <summary>At the finish line, or without one at the end of the stage line (its last 2.5 m sample).</summary>
        public bool Finished => float.IsPositiveInfinity(FinishAt) ? S >= Path.Length - PathBuffer.Step : S >= FinishAt;

        /// <summary>Near or far with hysteresis: physics within <see cref="NearMetres"/> on loaded ground, kinematic past <see cref="FarMetres"/> (or not loaded) when unseen.</summary>
        public static bool WantPhysics(bool now, float distance, bool loaded, bool seen)
        {
            if (!loaded) return false;
            if (!now) return distance <= NearMetres;
            return distance <= FarMetres || seen;
        }

        /// <summary>
        /// On the line at <paramref name="s"/>, standing (the grid), in physics when <paramref name="physics"/> and the ground is there;
        /// <paramref name="side"/> m right of the centre line when given (a grid slot), blending to the racing line once it drives.
        /// </summary>
        public void Place(float s, IGround ground, bool physics, float side = float.NaN)
        {
            S = reached = s;
            stuck = 0f;
            Path.Reset(s);
            Path.LevelNear(s);
            Driver.Clear();
            LastUtm = new double2(double.NaN, double.NaN);   // a placement crosses no stop line
            if (!float.IsNaN(side)) Driver.Extra = side - Path.At(s).Offset;
            KinSpeed = 0f;
            Physics = false;
            var p = Path.At(s);
            if (physics && ground != null && ground.IsLoaded(p.Line)) ToPhysics(ground);
            else PoseOnLine(p, ground, 0f);
        }

        /// <summary>A new race (the grid, RESTART): repaired, no penalties, the counters at 0.</summary>
        public void StartOver()
        {
            State.Damage.Repair();
            Penalty = OffroadMetres = StuckSeconds = Seconds = HouseSeconds = stuck = wreckStill = 0f;
            Recoveries = RedLights = Handovers = 0;
        }

        /// <summary>One frame: change model if asked, then step it. <paramref name="frozen"/>: the countdown (standing, engine on).</summary>
        public void Step(float dt, IGround ground, IRoute route, bool physics, bool frozen)
        {
            Seconds += dt;
            wreckStill = Dnf && Speed < 0.5f ? wreckStill + dt : 0f;
            Path.Advance(S);
            Path.LevelNear(S);   // before a change of model: it is put on the road at that height
            if (physics && !Physics && ground != null && ground.IsLoaded(Path.At(S).Line)) { ToPhysics(ground); Handovers++; }
            else if (!physics && Physics) { ToKinematic(); Handovers++; }
            if (!frozen) Driver.Blend(Path, S, dt);
            if (Physics) StepPhysics(dt, ground, route, frozen);
            else StepKinematic(dt, ground, frozen);
        }

        void StepPhysics(float dt, IGround ground, IRoute route, bool frozen)
        {
            var layered = ground as ILayeredGround;
            if (layered != null) layered.ReferenceY = State.Pos.y;
            // Past the end of the line it stops (brake under half: a full brake at a standstill selects reverse).
            var input = Finished || Dnf ? new CarInput { Brake = 0.45f, GripMode = GripMode, Tyres = Path.Tyres, Winter = Path.Winter, Grit = Path.Grit }
                                 : Driver.Drive(State, Spec, Path, S, GripMode, dt);
            input.Frozen = frozen;
            LastInput = input;
            var before = State.Pos.xz;
            CarSim.Step(ref State, Spec, input, ground, route, ReadOnlySpan<WallBox>.Empty, dt);
            if (ground is ISolidGround solids && PushOutOfHouses(solids)) HouseSeconds += dt;
            if (layered != null) layered.ReferenceY = float.NaN;
            S = Path.NearestS(State.Pos.xz, S, out _);
            KinSpeed = State.Speed;
            float moved = math.distance(before, State.Pos.xz);
            // CarSim counts the stage line's own strip as road too (as for the player); the AI's metres off the road are off the drawn one.
            var under = Path.SurfaceAt != null ? Path.SurfaceAt(State.Pos.xz) : Surface.Asphalt;
            if (!State.OnRoad || (under != Surface.Asphalt && under != Surface.Gravel)) OffroadMetres += moved;
            // Stuck: free to go and not 2 m further along the line. By progress, not by speed or pedal: a car pushing against a house
            // creeps and spins its wheels (browser 2026-12-22). Held by another car ahead (the speed cap) it waits, that is not stuck.
            if (S > reached + 2f || S < reached - 25f) { reached = S; stuck = 0f; }
            else if (!frozen && !Finished && !Dnf && Driver.SpeedCap > 1.5f) stuck += dt;
            if (stuck > StuckRecoverSeconds) StuckSeconds += dt;
        }

        void StepKinematic(float dt, IGround ground, bool frozen)
        {
            if (!frozen && !Finished && !Dnf)
            {
                var p0 = Path.At(S);
                var sm = TyreGrip.Apply(SurfaceModel.For(p0.Surface), p0.Surface, Path.Winter, Path.Tyres, Path.Grit);
                // Hills as CarSim takes them (SlopeG along the slope); the car runs on the racing line, shorter than the stage line in a bend.
                float a = Accel(Spec, sm, Spec.GripBonus(p0.Surface), KinSpeed) - CarSim.SlopeG * p0.Grade * math.rsqrt(1f + p0.Grade * p0.Grade);
                KinSpeed = math.max(0f, math.min(KinSpeed + a * dt, math.min(Path.SpeedAt(S), Driver.SpeedCap)));
                S = math.min(S + K * KinSpeed * dt / p0.Stretch, Path.Length);
            }
            PoseOnLine(Path.At(S), ground, dt);
        }

        /// <summary>Houses as solids in plan view, as CarController.PushOutOfHouses: out of a footprint the car is half a metre into.</summary>
        bool PushOutOfHouses(ISolidGround solids)
        {
            var box = Spec.BodySize;
            var c = State.Pos.xz + CarSim.Forward(State.Yaw) * Spec.BodyZ;
            if (!solids.FootprintPush(c, State.Yaw, box.z * 0.5f, box.x * 0.5f, 0.5f, out var push)) return false;
            float len = math.length(push);
            CarSim.ApplyWallHit(ref State, push / len, len);
            CarSim.SyncBodyVelocity(ref State);
            State.VisualPos.xz = State.Pos.xz;
            return true;
        }

        /// <summary>Far → near: the car on the racing line at S, at the kinematic speed along it, in the gear that speed wants.</summary>
        void ToPhysics(IGround ground)
        {
            var p = Path.At(S);
            var layered = ground as ILayeredGround;
            if (layered != null) layered.ReferenceY = p.RoadY + 1f;
            CarSim.Reset(ref State, Spec, ground, Driver.Aim(Path, p), p.Yaw);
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
            var p = Path.At(S);
            KinSpeed = math.max(0f, math.dot(State.Vel, p.Tangent));
            Driver.Extra = math.dot(State.Pos.xz - p.Centre, new float2(p.Tangent.y, -p.Tangent.x)) - p.Offset;   // keep its place sideways too
            Physics = false;
        }

        /// <summary>The drawn pose of a kinematic car: on the line, on the ground when it is loaded (the graded line height otherwise), level.</summary>
        void PoseOnLine(in PathPoint p, IGround ground, float dt)
        {
            float y = p.RoadY;
            var xz = Driver.Aim(Path, p);
            if (ground != null && ground.IsLoaded(xz))
            {
                var layered = ground as ILayeredGround;
                if (layered != null) layered.ReferenceY = p.RoadY + 1f;
                y = ground.HeightAt(xz);
                if (layered != null) layered.ReferenceY = float.NaN;
            }
            State.Pos = new float3(xz.x, y, xz.y);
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

        /// <summary>Free to go without progress for this long (s) asks for a RECOVER (plan §3.7), which costs <see cref="RecoverPenalty"/> s as the player's does.</summary>
        public const float StuckRecoverSeconds = 4f, RecoverPenalty = 5f;
        /// <summary>Stuck this long (s) it is recovered in the player's view too: it would block the road for the rest of the race.</summary>
        public const float StuckInViewSeconds = 10f;
        /// <summary>A red light run costs this as it costs the player (GameFlow.RedLightPenaltySeconds; plan §6.2: the rules equal for both).</summary>
        public const float RedLightPenalty = 10f;
        /// <summary>Penalty seconds so far (RECOVER, red lights), how many times it was put back, red lights run.</summary>
        public float Penalty;
        public int Recoveries, RedLights;
        /// <summary>Where the car was last frame (UTM E, N; NaN: not yet) for the red-light rule, which the game checks (it has the signals).</summary>
        public double2 LastUtm = new double2(double.NaN, double.NaN);

        /// <summary>The game saw this car cross a stop line on red: the player's penalty.</summary>
        public void RanRedLight() { Penalty += RedLightPenalty; RedLights++; }
        /// <summary>Stuck under physics: the game recovers it when it is out of the player's view and far enough (<see cref="Recover"/>).</summary>
        public bool WantsRecover => Physics && !Out && stuck > StuckRecoverSeconds;

        /// <summary>RECOVER: back on its line 5 m on, standing, with the penalty.</summary>
        public void Recover(IGround ground)
        {
            Place(math.min(S + 5f, Path.Length - PathBuffer.Step), ground, true);
            stuck = 0f;
            Penalty += RecoverPenalty;
            Recoveries++;
        }

        /// <summary>Wrecked (<see cref="CarDamage.Wrecked"/>): out of the race (DNF).</summary>
        public bool Dnf => State.Damage.Wrecked;
        /// <summary>A wreck that has stood still for <see cref="WreckClearSeconds"/> is taken off the road (DNF, no longer drawn or solid).</summary>
        public bool Retired => Dnf && wreckStill >= WreckClearSeconds;
        /// <summary>Out of the race: past the line, or a wreck taken off the road.</summary>
        public bool Out => Finished || Retired;
        public const float WreckClearSeconds = 5f;
        float wreckStill;

        /// <summary>
        /// A contact (<see cref="OpponentContact"/>): pushed by <paramref name="push"/>, the speed changed by <paramref name="dv"/>, and
        /// on a new contact the damage. Under physics the car's own state takes it as the player's does (<see cref="CarController.CarHit"/>);
        /// a kinematic car keeps its place on the line: the push moves it sideways, the speed change along the line.
        /// </summary>
        public void TakeHit(float2 push, float2 dv, float2 normal, float closing, float mass, bool damage)
        {
            if (Physics)
            {
                State.Pos.xz += push;
                State.VisualPos.xz += push;
                CarController.CarHit(ref State, dv, new float3(normal.x, 0f, normal.y), damage ? closing : 0f, mass, false);
                return;
            }
            var p = Path.At(S);
            Driver.Extra += math.dot(push, new float2(p.Tangent.y, -p.Tangent.x));
            KinSpeed = math.max(0f, KinSpeed + math.dot(dv, p.Tangent));
            if (damage && closing > 0.5f) State.Damage.Apply(math.mul(math.inverse(State.VisualRotation), new float3(normal.x, 0f, normal.y)), closing, mass);
        }

        /// <summary>
        /// Projected finish (plan §2.1): when the player finishes ahead, the car runs on to the line at once in the kinematic model
        /// (calibrated against the physics, P0: within ±3 %). Returns the seconds it took; the car stands at the line after.
        /// </summary>
        public float RunToLine(float dt = 0.1f)
        {
            if (Physics) ToKinematic();
            Driver.SpeedCap = float.PositiveInfinity;
            Driver.LatTarget = float.NaN;
            float t = 0f, startS = S;
            for (; !Finished && !Dnf && t < 7200f && S < Path.Length - PathBuffer.Step; t += dt)
            {
                Path.Advance(S);
                StepKinematic(dt, null, false);
            }
            // An endless stage not built as far as the finish yet: the rest at this car's average so far.
            if (!Finished && !Dnf && t > 0f && S > startS) t += (FinishAt - S) * t / (S - startS);
            return t;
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
