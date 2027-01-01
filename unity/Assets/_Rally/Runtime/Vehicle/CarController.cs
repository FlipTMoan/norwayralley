using System;
using Rally.Core;
using Rally.Track;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Rally.Vehicle
{
    /// <summary>A hit against a Unity collider (building, tree, prop), for audio, damage and effects.</summary>
    public struct CollisionEvent
    {
        /// <summary>Push-out normal, world space.</summary>
        public float3 Normal;
        /// <summary>The same normal in car space (x right, z forward): front hits have z &lt; 0.</summary>
        public float3 NormalLocal;
        /// <summary>Closing speed into the obstacle (m/s).</summary>
        public float SpeedInto;
        public int Layer;
        /// <summary>A thin tree that snapped instead of stopping the car.</summary>
        public bool TreeSnapped;
        public Collider Other;
    }

    /// <summary>
    /// Binds the pure <see cref="CarSim"/> to the scene: reads the Input System, steps the sim against the
    /// world's <see cref="IGround"/> (the HeightGrid is the ground truth for tyres, there is no terrain
    /// collider), resolves overlaps with the world's colliders through PhysX (buildings, trees, props) with
    /// the JS wall rules, raises water trigger events, and copies the visual block onto the transforms.
    /// Body = this transform (the kinematic Rigidbody + BoxCollider sit here), wheels are four pivots
    /// (steer) each with a spin child, as in car.js:521.
    /// </summary>
    [RequireComponent(typeof(Rigidbody), typeof(BoxCollider))]
    public sealed class CarController : MonoBehaviour
    {
        [Header("Garage")]
        public CarKind Kind = CarKind.Porsche;
        public SlideMode GripMode = SlideMode.Minimal;
        /// <summary>The tyres (SETTINGS) and the winter road under the car (GameController.Settings.cs), handed to CarSim every frame.</summary>
        public Tyres Tyres;
        public WinterRoad Winter;
        public bool AutoShift = true;
        /// <summary>SETTINGS > JUMP (off by default, owner 2026-12-26): Space, gamepad A and the wheel's triangle jump only with it on.</summary>
        public bool JumpOn;
        /// <summary>Raised when Q/E switched the box to manual (false) so the HUD can say so; G toggles via GameController.</summary>
        public event Action<bool> GearboxChanged;
        [Tooltip("Countdown / finished: the car sits still (main.js frozen input).")]
        public bool Frozen;
        /// <summary>The player types in a text box (the quick TIME bar's): the keyboard does not drive, a typed space does not jump.</summary>
        [NonSerialized] public bool KeysOff;
        [Tooltip("Seed of the gravel wander dice, so replays agree.")]
        public uint Seed = 1;

        [Header("Model slots")]
        [Tooltip("Wheel pivots in car space: 0 front-left, 1 front-right, 2 rear-left, 3 rear-right. The pivot steers; its child spins.")]
        public Transform[] WheelPivots = new Transform[4];
        [Tooltip("Optional spin children of the pivots (same order). When empty the pivot itself spins.")]
        public Transform[] WheelSpins = new Transform[4];

        [Header("Physics layers")]
        [Tooltip("Buildings | Trees | Props: solid, resolved by overlap + ComputePenetration after each step.")]
        public LayerMask SolidLayers;
        [Tooltip("Trees: a capsule shorter than ThinTreeHeight (a shrub) snaps (event only); every real tree stops the car.")]
        public LayerMask TreeLayers;
        public LayerMask WaterLayers;
        public LayerMask ActorLayers;
        [Tooltip("Tree capsules shorter than this are shrubs: the car breaks through them. Used to be a 0.15 m trunk radius, which let small birches (0.18 m × scale) and mountain birches through while they were still drawn.")]
        public float ThinTreeHeight = 3f;

        /// <summary>Set by the world before the first frame.</summary>
        public IGround Ground;
        public IRoute Route;
        /// <summary>When set, drives instead of the keyboard (PlayMode tests, demos).</summary>
        public ScriptedDriver Driver;
        /// <summary>Changes the player's input before it drives the car (the smooth stop after the finish); null: as given.</summary>
        [NonSerialized] public Func<CarState, CarInput, CarInput> Override;

        /// <summary>Set while the game moves the car instead of driving it (GPS tracking, GameController.Gps.cs): where it is this frame, after dt; null leaves it where it stands. No physics, contacts, learner guide or input then (<see cref="CarMove"/>).</summary>
        [NonSerialized] public Func<float, CarTrack?> Moved;

        public CarSpec Spec;
        CarState state;
        CarInput lastInput;
        public ref CarState State => ref state;
        public CarInput LastInput => lastInput;
        public float Speed => state.Speed;
        public float SpeedKmh => state.SpeedKmh;
        public float Rpm => state.Rpm;
        public int Gear => state.Gear;
        public float Damage => state.Damage.Total;
        public bool Wrecked => state.Damage.Wrecked;

        public event Action<CollisionEvent> Collided;
        /// <summary>Gear changed (old, new): an upshift pops the exhaust.</summary>
        public event Action<int, int> Shifted;
        /// <summary>The body entered a Water trigger (world position), for the World's wake writer and the splash.</summary>
        public event Action<Vector3> OnWaterEnter;
        public event Action<Vector3> OnWaterLeave;

        Rigidbody rb;
        BoxCollider box;
        // Room for a dense spot (a forest edge by a house with a sign): 16 used to drop contacts silently.
        readonly Collider[] overlaps = new Collider[64];
        readonly RaycastHit[] castHits = new RaycastHit[64];
        readonly Collider[] startOverlaps = new Collider[64];
        int placedResets = -1;
        /// <summary>The car's house test reaches this deep (m) before the footprint push takes over from the wall mesh's own push-out.</summary>
        public const float FootprintDeep = 0.5f;
        /// <summary>A spin faster than this per frame (rad) is swept in steps, so a corner does not swing through a trunk or post.</summary>
        public const float YawStep = 15f * Mathf.Deg2Rad;
        bool jumpLatch, holdKey, holdTaps;
        /// <summary>Holding the speed (two taps on GAS, X, the left stick pressed).</summary>
        public readonly SpeedHold Hold = new SpeedHold();
        /// <summary>Seconds since the car last touched something solid.</summary>
        float sinceTouch;
        /// <summary>The keys' and touch buttons' steering, ramped (<see cref="RampKeySteer"/>).</summary>
        float keySteer;
        /// <summary>Set by the game: a steering wheel the browser does not map as a standard pad (the PlayStation/PC G923).</summary>
        [System.NonSerialized] public WheelInput Wheel;
        /// <summary>A steering wheel (a pad the browser does not map as standard) has been read this session: the welcome card explains the wheel.</summary>
        public bool WheelSeen { get; private set; }
        /// <summary>Seconds left in which nothing damages the car (set after RECOVER, Gameplay.Recovery.ShieldSeconds).</summary>
        [System.NonSerialized] public float Shield;
        /// <summary>
        /// Learner mode (the start screen's LEARNER, Core/LearnerGuide): null while off; while on, the game's question "may a car drive
        /// here?" (world XZ; unknown where the roads are not loaded). The guide then keeps the wheels on those surfaces, the car slides
        /// as little as it can (SLIDING 0) and shifts by itself (<see cref="AutoShift"/> and <see cref="GripMode"/>, the player's
        /// choices, stay as they are), and nothing damages it.
        /// </summary>
        [System.NonSerialized] public Func<float2, LearnerGround> Learner;
        /// <summary>
        /// Whether a car may stand at a world XZ (GameController: TileWorld.CarMayDrive, a road cars may use); null: anywhere. <see cref="Place"/>
        /// never moves a car that was placed on such ground onto ground that is not (owner 2026-12-14: start on the road, clear of houses).
        /// </summary>
        [System.NonSerialized] public Func<float2, bool> MayStand;
        /// <summary>
        /// The height of the road a car put at a point stands on (GameController: <c>StartSnap.Level</c>): a street running over a tube, not
        /// the tube floor (owner 2026-12-20, Tåsentunnelen); NaN or unset: the ground's own answer.
        /// </summary>
        [System.NonSerialized] public Func<float2, float> LevelAt;
        readonly LearnerGuide guide = new LearnerGuide();
        /// <summary>The learner guide's state (armed, its pull, the kerb's holds), for the debug window.</summary>
        public LearnerGuide Guide => guide;
        /// <summary>The box shifts by itself: the automatic box chosen, or learner mode.</summary>
        public bool Automatic => AutoShift || Learner != null;
        /// <summary>Nothing damages the car: just after a RECOVER, or in learner mode.</summary>
        bool Unhurt => Shield > 0f || Learner != null;
        /// <summary>What the wheel asks of the driver while learning its pedals ("WHEEL: press the GAS pedal fully"), "" otherwise.</summary>
        public string WheelPrompt { get; private set; } = "";
        readonly float[] padAxes = new float[BrowserPad.MaxAxes], padButtons = new float[BrowserPad.MaxButtons];
        readonly CarDiagnostics diag = new CarDiagnostics();
        /// <summary>Contact / sudden slow-down counters behind the "collision:" log lines.</summary>
        public CarDiagnostics Diagnostics => diag;

        void Awake()
        {
            Spec = CarSpec.For(Kind);
            state = CarState.Create(Spec, Seed);
            rb = GetComponent<Rigidbody>();
            rb.isKinematic = true;
            rb.useGravity = false;
            rb.interpolation = RigidbodyInterpolation.None;
            box = GetComponent<BoxCollider>();
            var size = Spec.BodySize;
            box.size = size;
            box.center = new Vector3(0f, size.y * 0.5f + 0.1f, Spec.BodyZ);
            // Actors report their own hits (disc test in Rally.Actors): never double count through PhysX.
            int actors = FirstLayer(ActorLayers);
            if (actors >= 0) Physics.IgnoreLayerCollision(gameObject.layer, actors, true);
        }

        static int FirstLayer(LayerMask mask)
        {
            for (int i = 0; i < 32; i++) if ((mask.value & (1 << i)) != 0) return i;
            return -1;
        }

        void OnEnable() { FloatingOrigin.Rebased += OnRebased; }
        void OnDisable() { FloatingOrigin.Rebased -= OnRebased; }

        void OnRebased(double2 delta)
        {
            var d = (float2)delta;
            state.Pos.xz -= d;
            state.VisualPos.xz -= d;
            state.LastDry -= d;
            ApplyPose();
        }

        /// <summary>car.js setRoute: new route, car on its start line.</summary>
        public void SetRoute(IRoute route)
        {
            Route = route;
            guide.Disarm();   // learner mode: on again once the car stands on a road
            Hold.Off(); Engine.Reset();
            if (Ground == null) return;
            if (route != null) { var p = route.StartPose(); CarSim.Reset(ref state, Spec, Ground, p.XZ, p.Yaw, LevelAt?.Invoke(p.XZ) ?? float.NaN); }
            else CarSim.Reset(ref state, Spec, Ground, route);
            Place(); ApplyPose();
        }

        public void ResetTo(float2 xz, float yaw) => ResetTo(xz, yaw, LevelAt?.Invoke(xz) ?? float.NaN);

        /// <summary>The car stopped at a pose on the road at <paramref name="level"/> (NaN: the ground's own answer; see <see cref="CarSim.Reset(ref CarState, in CarSpec, IGround, float2, float, float)"/>).</summary>
        public void ResetTo(float2 xz, float yaw, float level)
        {
            guide.Disarm();
            Hold.Off(); Engine.Reset();
            CarSim.Reset(ref state, Spec, Ground, xz, yaw, level);
            Place();
            ApplyPose();
        }

        /// <summary>Service park.</summary>
        public void Repair() => state.Damage.Repair();

        /// <summary>An external hit (an animal from Rally.Actors): same damage path as a wall.</summary>
        public void ApplyExternalHit(float3 normalWorld, float speedInto, float mass)
        {
            var local = math.mul(math.inverse(state.VisualRotation), normalWorld);
            if (!Unhurt) state.Damage.Apply(local, speedInto, mass);
            state.Crash = math.max(state.Crash, speedInto);
        }

        /// <summary>
        /// Another player's car (friends room, Rally.Net.CarContact): the speed change <paramref name="deltaV"/> (world x, z) and, when
        /// <paramref name="speedInto"/> &gt; 0, the damage of a hit from <paramref name="normalWorld"/> (pointing from the other car to
        /// this one) with the mass the damage model gets; learner mode and the recovery shield take the push but no damage.
        /// </summary>
        public void ApplyCarHit(float2 deltaV, float3 normalWorld, float speedInto, float mass)
        {
            CarHit(ref state, deltaV, normalWorld, speedInto, mass, Unhurt);
            // Hard enough, and it flies and rolls, in learner mode too (owner 2026-12-24); not just after a RECOVER.
            if (Shield <= 0f && CarTumble.TryStart(ref state, Spec, normalWorld.xz, math.length(deltaV), speedInto, Headroom)) { guide.Disarm(); Hold.Off(); }
        }

        /// <summary>What lies at the side of the road under a wheel (world xz): nothing (on the carriageway, off the road, on a bridge, in a tunnel), a gravel shoulder or a town street's kerb. Set by the game.</summary>
        [System.NonSerialized] public System.Func<float2, RoadVerge> EdgeAt;
        /// <summary>The sand on the road at a point 0..1 (Core/RoadGrit; GameController.RoadGrit): grip and dust. Null: none.</summary>
        [System.NonSerialized] public System.Func<float2, float> GritAt;
        /// <summary>Where a wheel stands on the map (0 and 1 the front ones).</summary>
        public float2 WheelXZ(int wheel) { var w = CarSim.WheelOffset(Spec, wheel); return state.Pos.xz + CarSim.Forward(state.Yaw) * w.y + CarSim.Right(state.Yaw) * w.x; }

        /// <summary>STOP / START ENGINE on the drift button while the car stands (<see cref="EngineSwitch"/>), and the event of a change (true: stopped).</summary>
        [System.NonSerialized] public EngineSwitch Engine;
        public event System.Action<bool> EngineSwitched;
        /// <summary>The engine is stopped: no engine sound, no exhaust; the view stays turned and the birds are heard.</summary>
        public bool EngineOff => Engine.Off;

        /// <summary>How high the car may be thrown (m): the room over it in a tunnel, set by the game.</summary>
        [System.NonSerialized] public float Headroom = 50f;

        /// <summary><see cref="ApplyCarHit"/> on a bare state (EditMode tests); <paramref name="unhurt"/>: learner mode or the shield.</summary>
        public static void CarHit(ref CarState s, float2 deltaV, float3 normalWorld, float speedInto, float mass, bool unhurt)
        {
            s.Vel += deltaV;
            CarSim.SyncBodyVelocity(ref s);
            if (speedInto <= 0f) return;
            var local = math.mul(math.inverse(s.VisualRotation), normalWorld);
            if (!unhurt && speedInto > 0.5f) s.Damage.Apply(local, speedInto, mass);
            s.Crash = math.max(s.Crash, speedInto);
        }

        /// <summary>Slide the car by <paramref name="delta"/> (world x, z) out of another player's car.</summary>
        public void PushOut(float2 delta)
        {
            state.Pos.xz += delta;
            state.VisualPos.xz += delta;
            ApplyPose();
        }

        /// <summary>Driving over something soft and heavy (a dead animal, Rally.Actors): the springs kick up and the car keeps <paramref name="keep"/> of its speed.</summary>
        public void Bump(float kick, float keep)
        {
            state.BounceVel += kick;
            state.Vel *= keep;
            CarSim.SyncBodyVelocity(ref state);
        }

        /// <summary>
        /// An animal struck (Rally.Actors, through GameController): front damage by its mass and the closing speed, never a
        /// wreck (<see cref="CarDamage.ApplyAnimal"/>), and the speed it takes off the car (<see cref="CarSim.ApplyAnimalHit"/>).
        /// Returns the share of speed kept.
        /// </summary>
        public float HitAnimal(float speedInto, float mass, bool fatal)
        {
            if (!Unhurt) state.Damage.ApplyAnimal(speedInto, mass);
            state.Crash = math.max(state.Crash, speedInto);
            return CarSim.ApplyAnimalHit(ref state, Spec.Mass, mass, fatal);
        }

        /// <summary>
        /// A cyclist or a pedestrian struck (GameController.People): a dent in the bodywork by the weight and the closing speed, nothing that hurts the engine, the
        /// radiator or a tyre, and the share of the speed the weight takes.
        /// </summary>
        public void HitPerson(float speedInto, float mass)
        {
            if (!Unhurt) state.Damage.Apply(float3.zero, speedInto, mass);   // no side: the body alone
            state.Crash = math.max(state.Crash, speedInto);
            CarSim.ApplyAnimalHit(ref state, Spec.Mass, mass, true);
        }

        void Update()
        {
            if (Ground == null) return;
            if (Time.timeScale == 0f) { ApplyPose(); return; }   // paused (the help screen); a car placed in this frame (the first drive's welcome card) still stands on its spot
            float dt = math.min(0.05f, math.max(0.0001f, Time.deltaTime)); // main.js:2137
            if (Shield > 0f) Shield -= dt;
            if (Moved != null)
            {
                guide.Disarm();   // learner mode, on or off: nothing pulls now, and handed back the car starts it afresh
                int gear = state.Gear;
                float real = math.clamp(Time.deltaTime, 0.0001f, 0.5f);   // the real car does not wait for a slow frame
                if (Moved(real) is CarTrack to) lastInput = CarMove.Step(ref state, Spec, Ground, to, real);
                if (state.Gear != gear) Shifted?.Invoke(gear, state.Gear);
                ApplyPose();
                return;
            }
            bool learner = Learner != null;
            state.AutoShift = Automatic;
            var input = Driver != null ? Driver.Drive(state, Route) : ReadInput(dt);
            input.Frozen = Frozen;
            if (Driver != null) Engine.Reset();
            else if (Engine.Step(ref input, state.Speed, Frozen || state.Tumbling, dt)) { Hold.Off(); EngineSwitched?.Invoke(Engine.Off); }
            if (Driver == null && !Engine.Off) input = Hold.Apply(state, input, holdTaps || holdKey, holdKey, dt);
            if (Override != null) { input = Override(state, input); input.Frozen = Frozen; }
            input.GripMode = learner ? SlideMode.Minimal : Driver != null ? Driver.GripMode : GripMode;
            input.Tyres = Tyres;
            input.Winter = Winter;
            input.Grit = GritAt == null ? 0f : 0.5f * (GritAt(WheelXZ(0)) + GritAt(WheelXZ(1)));   // under the front wheels
            int gearBefore = state.Gear;
            var before = state.Pos.xz;
            float yawBefore = state.Yaw;
            var visBefore = state.VisualPos;
            var rotBefore = state.VisualRotation;
            int resetsBefore = state.Resets;
            float damageBefore = state.Damage.Total;
            // On a bridge the ground answers for the car's own height: the deck while it is up there, the river bed under it.
            var layered = Ground as ILayeredGround;
            if (layered != null) layered.ReferenceY = state.Pos.y;
            // Learner mode (Core/LearnerGuide): the pull toward the road and a brake before a dead end go into the input; asked with the
            // car's own height set, so on a bridge the deck answers and under it the river bed.
            var damageKept = state.Damage;
            LearnerCar guideBefore = default;
            if (learner && !input.Frozen && !state.Tumbling) input = LearnerInput(guide, ref state, Spec, input, Learner, dt, out guideBefore);
            else if (!learner) guide.Disarm();
            lastInput = input;
            bool tumbled = state.Tumbling;
            CarSim.Step(ref state, Spec, input, Ground, Route, ReadOnlySpan<WallBox>.Empty, dt);
            if (tumbled && !state.Tumbling) Shield = math.max(Shield, 1.5f);   // back on its wheels: a moment to get out of the way
            if (learner && !input.Frozen && !tumbled && state.Resets == resetsBefore) LearnerKerb(guide, ref state, Spec, guideBefore, Learner, dt);
            float drove = math.length(state.Vel);   // before any wall
            // Colliders moved this frame (the tree pool, a FloatingOrigin rebase of the tile roots) reach PhysX queries only
            // at the next simulation step with autoSyncTransforms off: sync first, or the car tests stale positions.
            long solidsT0 = System.Diagnostics.Stopwatch.GetTimestamp();
            Physics.SyncTransforms();
            if (state.Resets != resetsBefore) { guide.Disarm(); Hold.Off(); Place(); }   // the sim fished the car out of deep water (CarSim sink recovery)
            else
            {
                SweepYaw(before, yawBefore, visBefore, rotBefore);
                SweepWalls(before);
            }
            touched = false;
            PushOutOfHouses(FootprintDeep);
            ResolveCollisions();
            if (learner && touched && !tumbled && !input.Frozen) LearnerWall(guideBefore, drove, dt);
            sinceTouch = touched ? 0f : sinceTouch + dt; Hold.Guided = learner && guide.Armed && sinceTouch > 3f;
            diag.SolidsTime(System.Diagnostics.Stopwatch.GetTimestamp() - solidsT0);
            if (learner) state.Damage = damageKept;   // learner mode: no damage (walls, houses, rough ground, an overheating engine)
            diag.Watch(ref state, input, Ground, dt, damageBefore);
            if (layered != null) layered.ReferenceY = float.NaN;
            if (state.Gear != gearBefore) Shifted?.Invoke(gearBefore, state.Gear);
            ApplyPose();
        }

        // ---- learner mode (Core/LearnerGuide), static so EditMode tests run the same steps on a bare CarSim (LearnerCarTests) ----

        /// <summary>The car as the learner guide sees it, with the curvature the driver's <paramref name="steer"/> asks for at this speed.</summary>
        public static LearnerCar GuideView(in CarState s, in CarSpec spec, float steer)
        {
            float lockAngle = CarSim.SteerAngle(spec, s.Speed, 1f);
            return new LearnerCar
            {
                Pos = s.Pos.xz, Yaw = s.Yaw, Vel = s.Vel, YawRate = s.YawVel,
                Curvature = math.tan(steer * lockAngle) / spec.Wheelbase, LockCurvature = math.tan(lockAngle) / spec.Wheelbase,
                FrontAxle = spec.FrontAxle, RearAxle = spec.FrontAxle - spec.Wheelbase, HalfTrack = spec.Track * 0.5f,
            };
        }

        /// <summary>
        /// Learner mode before the sim step: the guide's pull added to the steering, its brake (the throttle off) before a dead end, and
        /// the soft kerb's push and turn on the car itself (<see cref="LearnerAssist"/>). <paramref name="before"/>: the car as the kerb
        /// will compare it after the step.
        /// </summary>
        public static CarInput LearnerInput(LearnerGuide guide, ref CarState s, in CarSpec spec, CarInput input, Func<float2, LearnerGround> probe, float dt, out LearnerCar before)
        {
            guide.Braking = input.Brake > 0.05f || input.Handbrake;
            var assist = guide.Before(GuideView(s, spec, input.Steer), probe, dt);
            input.Steer = math.clamp(input.Steer + assist.Steer, -1f, 1f);
            if (assist.Brake > 0f) { input.Brake = math.max(input.Brake, assist.Brake); input.Throttle = 0f; }
            if (math.any(assist.Push != 0f)) s.Vel += assist.Push;
            if (math.any(assist.Shift != 0f)) { s.Pos.xz += assist.Shift; s.VisualPos.xz += assist.Shift; }   // the turn about the wheel nearest the edge, or a wheel eased back on
            if (assist.Turn != 0f)
            {
                s.Yaw = CarSim.WrapAngle(s.Yaw + assist.Turn);
                s.VisualRotation = math.mul(quaternion.RotateY(assist.Turn), s.VisualRotation);
                s.YawVel = 0f;
            }
            if (math.any(assist.Push != 0f) || assist.Turn != 0f) CarSim.SyncBodyVelocity(ref s);
            before = GuideView(s, spec, input.Steer);
            return input;
        }

        /// <summary>Learner mode after the sim step: the kerb (<see cref="LearnerGuide.Hold"/>) keeps the wheels on the drivable surface.</summary>
        public static bool LearnerKerb(LearnerGuide guide, ref CarState s, in CarSpec spec, in LearnerCar before, Func<float2, LearnerGround> probe, float dt)
        {
            var after = GuideView(s, spec, 0f);
            if (!guide.Hold(before, ref after, probe, dt)) return false;
            float dYaw = CarSim.WrapAngle(after.Yaw - s.Yaw);
            s.VisualPos.xz += after.Pos - s.Pos.xz;
            s.Pos.xz = after.Pos;
            if (dYaw != 0f) { s.Yaw = after.Yaw; s.VisualRotation = math.mul(quaternion.RotateY(dYaw), s.VisualRotation); }
            s.Vel = after.Vel;
            s.YawVel = after.YawRate;
            CarSim.SyncBodyVelocity(ref s);
            return true;
        }

        /// <summary>Seconds a held steering key takes to full lock: at walking pace, and from <see cref="KeySteerSpeed"/> (m/s) up.</summary>
        public const float KeySteerSlow = 0.1f, KeySteerFast = 0.4f, KeySteerSpeed = 25f;

        /// <summary>
        /// A key or touch button is on or off, which at speed is a sudden full lock, and that now unsettles the rear (CarSim's two-axle
        /// model, owner 2026-12-10). So a held key winds the lock on over <see cref="KeySteerSlow"/>–<see cref="KeySteerFast"/> s
        /// (longer the faster the car), and lets it off or swaps sides three times as fast, so a slide can be caught. A tap gives a
        /// part lock; a pad, a wheel or a scripted driver steer as they are.
        /// </summary>
        public static float RampKeySteer(float current, float target, float speed, float dt)
        {
            float rate = 1f / math.lerp(KeySteerSlow, KeySteerFast, math.saturate(speed / KeySteerSpeed));
            bool winding = math.abs(target) > math.abs(current) && target * current >= 0f;
            float step = (winding ? rate : 3f * rate) * dt;
            return current + math.clamp(target - current, -step, step);
        }

        /// <summary>Keyboard (WASD / arrows, Shift handbrake, Space jump (SETTINGS > JUMP), Q/E manual gears), gamepad and steering wheel (WheelInput, P relearns the pedals), main.js:1467.</summary>
        CarInput ReadInput(float dt)
        {
            var input = new CarInput();
            bool jumpHeld = false;
            float keys = 0f;   // keyboard and touch buttons: on or off, ramped below
            var kb = KeysOff ? null : Keyboard.current;
            if (kb != null)
            {
                if (kb.wKey.isPressed || kb.upArrowKey.isPressed) input.Throttle = 1f;
                if (kb.sKey.isPressed || kb.downArrowKey.isPressed) input.Brake = 1f;
                if (kb.aKey.isPressed || kb.leftArrowKey.isPressed) keys -= 1f;
                if (kb.dKey.isPressed || kb.rightArrowKey.isPressed) keys += 1f;
                input.Handbrake = kb.leftShiftKey.isPressed || kb.rightShiftKey.isPressed;
                jumpHeld = kb.spaceKey.isPressed;
                input.ShiftUp = kb.eKey.wasPressedThisFrame;
                input.ShiftDown = kb.qKey.wasPressedThisFrame;
            }
            var gp = Gamepad.current;
            if (gp != null)
            {
                input.Throttle = math.max(input.Throttle, gp.rightTrigger.ReadValue());
                input.Brake = math.max(input.Brake, gp.leftTrigger.ReadValue());
                float sx = gp.leftStick.x.ReadValue();
                if (math.abs(sx) > 0.1f) input.Steer += sx;
                input.Handbrake |= gp.buttonEast.isPressed;
                jumpHeld |= gp.buttonSouth.isPressed;
                input.ShiftUp |= gp.rightShoulder.wasPressedThisFrame;
                input.ShiftDown |= gp.leftShoulder.wasPressedThisFrame;
            }
            WheelPrompt = "";
            if (Wheel != null)
            {
                if (kb != null && kb.pKey.wasPressedThisFrame) Wheel.Relearn();
                // Standard-mapped pads are the Input System's Gamepad above; only an unmapped wheel is read here.
                if (BrowserPad.Read(out var padId, out bool standard, padAxes, out int nAxes, padButtons, out int nButtons) && !standard)
                {
                    WheelSeen = true;
                    var w = Wheel.Update(padId, padAxes, nAxes, padButtons, nButtons);
                    input.Throttle = math.max(input.Throttle, w.Throttle);
                    input.Brake = math.max(input.Brake, w.Brake);
                    input.Steer += w.Steer;
                    input.Handbrake |= w.Handbrake;
                    jumpHeld |= w.Jump;
                    input.ShiftUp |= w.ShiftUp;
                    input.ShiftDown |= w.ShiftDown;
                    WheelPrompt = w.Prompt;
                }
            }
            holdKey = kb != null && kb.xKey.wasPressedThisFrame || gp != null && gp.leftStickButton.wasPressedThisFrame;
            holdTaps = Hold.Taps(TouchInput.Throttle, dt);
            if (TouchInput.Throttle) input.Throttle = 1f;
            if (TouchInput.Brake) input.Brake = 1f;
            if (TouchInput.Left) keys -= 1f;
            if (TouchInput.Right) keys += 1f;
            keySteer = RampKeySteer(keySteer, math.clamp(keys, -1f, 1f), state.Speed, dt);
            input.Steer += keySteer;
            input.Steer += TouchInput.TiltSteer;   // tilt steering: analogue like the stick, no key ramp
            input.Handbrake |= TouchInput.Handbrake;
            // Learner mode shifts by itself: Q/E do nothing (and do not switch the player's box to manual).
            if (Learner != null) { input.ShiftUp = false; input.ShiftDown = false; }
            // main.js:1497/1504: a gear key switches an automatic box to manual, so Q/E always does what it says.
            if ((input.ShiftUp || input.ShiftDown) && AutoShift) { AutoShift = false; state.AutoShift = false; GearboxChanged?.Invoke(false); }
            // In the Unity frame +x is the car's right, so no negation of the keys (main.js:1575 needed one).
            input.Steer = math.clamp(input.Steer, -1f, 1f);
            input.Jump = JumpOn && jumpHeld && !jumpLatch; // main.js:1580 — one jump per press
            jumpLatch = jumpHeld;
            return input;
        }

        /// <summary>
        /// Continuous collision for the body box: the sim moved the car from <paramref name="from"/> to its new position
        /// in one go (up to 0.05 s of travel per frame); a box cast along that path finds the first solid it crosses, and
        /// the car is put just into it so <see cref="ResolveCollisions"/> pushes it out with the wall rule and the damage.
        /// Without it a car sliding sideways (1.7 m wide) at rally speed on a slow frame moved past a trunk's centre in one
        /// frame and the overlap test pushed it out on the far side: through the tree.
        /// </summary>
        void SweepWalls(float2 from)
        {
            if (SolidLayers.value == 0) return;
            float2 move = state.Pos.xz - from;
            float len = math.length(move);
            if (len < 0.05f) return;
            var rot = (Quaternion)state.VisualRotation;
            var offset = state.VisualPos.xz - state.Pos.xz;
            var start = new Vector3(from.x + offset.x, state.VisualPos.y, from.y + offset.y) + rot * box.center;
            var dir = new Vector3(move.x / len, 0f, move.y / len);
            int n = Physics.BoxCastNonAlloc(start, box.size * 0.5f, dir, castHits, rot, len, SolidLayers, QueryTriggerInteraction.Ignore);
            float best = float.PositiveInfinity;
            for (int i = 0; i < n; i++)
            {
                var h = castHits[i];
                if (h.collider == box || h.distance <= 0f || h.distance >= best || IsShrub(h.collider) || Passes(h.collider)) continue;   // distance 0: already overlapping, the overlap pass owns it
                if (math.abs(h.normal.y) > 0.7f) continue;   // the top of something: the ground model owns that
                best = h.distance;
            }
            if (float.IsPositiveInfinity(best)) return;
            float keep = math.min(len, best + 0.05f);   // 5 cm in, so the overlap pass sees the contact and its normal
            state.Pos.x = from.x + move.x / len * keep;
            state.Pos.z = from.y + move.y / len * keep;
            state.VisualPos.x = state.Pos.x + offset.x;
            state.VisualPos.z = state.Pos.z + offset.y;
        }

        /// <summary>
        /// Every placement goes through here (spawn, restart, new stage, ESC / MENU restart, multiplayer slot, sink recovery,
        /// any <see cref="ResetTo"/>): the pooled colliders are moved to the new spot first, and when the car box there overlaps
        /// a solid (a house footprint, a tree, a sign post, a bridge rail, a tunnel wall) the car goes to the nearest free spot along
        /// the road (2 m steps, both ways, up to 60 m). Each step follows the route's line (re-projected onto it, keeping the car's
        /// lateral offset and its angle to the road), so a bend does not lead it off the road; a car placed where <see cref="MayStand"/>
        /// says yes is only moved to spots where it says yes too. With nothing free it stays and the per-frame push-out frees it.
        /// </summary>
        void Place()
        {
            placedResets = state.Resets;
            if (Ground == null || box == null) return;
            (Ground as ISolidGround)?.RefreshColliders(state.Pos);
            Physics.SyncTransforms();
            var start = state.Pos.xz; float yaw = state.Yaw;
            float level = state.Pos.y;   // the level the car was put at: a free spot nearby on the same road, not the tube under it
            if (IsFree(start, yaw)) return;
            var along = CarSim.Forward(yaw);
            bool follow = false; float side = 0f, turn = 0f;
            if (Route != null)
            {
                var q = Route.Nearest(start, 60f);
                if (q.Hit) { along = q.Tangent; follow = q.Distance <= q.HalfWidth + 6f; side = q.Side; turn = CarSim.WrapAngle(yaw - q.Heading); }
            }
            bool keepOn = MayStand != null && MayStand(start);
            float2 ahead = start, back = start, aheadDir = along, backDir = along;
            for (int i = 1; i <= 60; i++)
            {
                bool fwd = (i & 1) == 1;
                var dir = fwd ? aheadDir : backDir;
                var p = (fwd ? ahead : back) + dir * (fwd ? 2f : -2f);
                float y = yaw;
                if (follow)
                {
                    var q = Route.Nearest(p, 15f);
                    if (q.Hit)
                    {
                        var t = math.dot(q.Tangent, dir) < 0f ? -q.Tangent : q.Tangent;   // the way's direction may flip at a joint
                        p = q.Point + new float2(-t.y, t.x) * side;                          // the left normal (−tz, tx), as RouteQuery.Side
                        y = CarSim.WrapAngle(math.atan2(t.x, t.y) + turn);
                        dir = t;
                    }
                }
                if (fwd) { ahead = p; aheadDir = dir; } else { back = p; backDir = dir; }
                if (!Ground.IsLoaded(p) || (keepOn && !MayStand(p)) || !IsFree(p, y)) continue;
                CarSim.Reset(ref state, Spec, Ground, p, y, level);
                placedResets = state.Resets;
                diag.Placed(start, p);
                return;
            }
        }

        /// <summary>The car box at a pose on the ground (10 cm clearance) touches no solid and no house footprint.</summary>
        public bool IsFree(float2 xz, float yaw)
        {
            const float clear = 0.1f;
            var rot = Quaternion.Euler(0f, yaw * Mathf.Rad2Deg, 0f);
            var pos = new Vector3(xz.x, Ground.HeightAt(xz), xz.y);
            if (Ground is ISolidGround solids)
            {
                var c = xz + CarSim.Forward(yaw) * box.center.z;
                if (solids.FootprintPush(c, yaw, box.size.z * 0.5f + clear, box.size.x * 0.5f + clear, 0f, out _)) return false;
            }
            if (SolidLayers.value == 0) return true;
            int n = Physics.OverlapBoxNonAlloc(pos + rot * box.center, box.size * 0.5f + Vector3.one * clear, overlaps, rot, SolidLayers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++) if (overlaps[i] != box && !IsShrub(overlaps[i])) return false;
            return true;
        }

        /// <summary>
        /// Houses as solids in plan view (<see cref="ISolidGround.FootprintPush"/>): a car deeper than <paramref name="minDepth"/> in a
        /// footprint — wholly inside a house that streamed in around it, or more than half way through a wall, where the wall
        /// mesh's nearest triangle would push it inward — is moved the shortest way out of the house, with the wall rule for its
        /// speed (no damage: the car did not hit it). Shallow contacts stay with <see cref="ResolveCollisions"/>.
        /// </summary>
        void PushOutOfHouses(float minDepth)
        {
            if (!(Ground is ISolidGround solids)) return;
            var c = state.Pos.xz + CarSim.Forward(state.Yaw) * box.center.z;
            if (!solids.FootprintPush(c, state.Yaw, box.size.z * 0.5f, box.size.x * 0.5f, minDepth, out var push)) return;
            float len = math.length(push);
            CarSim.ApplyWallHit(ref state, push / len, len); touched = true;
            CarSim.SyncBodyVelocity(ref state);
            state.VisualPos.xz = state.Pos.xz;
            diag.HousePush(len);
        }

        /// <summary>
        /// A spin of more than <see cref="YawStep"/> in one frame is checked in steps: the first intermediate pose (position and
        /// rotation interpolated) that touches a solid the car was not already touching stops the turn there (refined by
        /// bisection), so <see cref="ResolveCollisions"/> pushes the car out of a shallow contact instead of the corner having
        /// swung through a trunk or past a wall.
        /// </summary>
        void SweepYaw(float2 fromXZ, float fromYaw, float3 fromVis, quaternion fromRot)
        {
            if (SolidLayers.value == 0) return;
            float dYaw = CarSim.WrapAngle(state.Yaw - fromYaw);
            int steps = (int)math.ceil(math.abs(dYaw) / YawStep);
            if (steps < 2) return;
            var toXZ = state.Pos.xz; var toVis = state.VisualPos; var toRot = state.VisualRotation;
            var half = box.size * 0.5f;
            int already = Physics.OverlapBoxNonAlloc((Vector3)fromVis + (Quaternion)fromRot * box.center, half, startOverlaps, fromRot, SolidLayers, QueryTriggerInteraction.Ignore);
            bool Hits(float t)
            {
                var rot = (Quaternion)math.slerp(fromRot, toRot, t);
                var vis = (Vector3)math.lerp(fromVis, toVis, t);
                int n = Physics.OverlapBoxNonAlloc(vis + rot * box.center, half, overlaps, rot, SolidLayers, QueryTriggerInteraction.Ignore);
                for (int i = 0; i < n; i++)
                {
                    var o = overlaps[i];
                    if (o == box || IsShrub(o) || Passes(o)) continue;
                    bool old = false;
                    for (int j = 0; j < already && !old; j++) old = startOverlaps[j] == o;
                    if (!old) return true;
                }
                return false;
            }
            for (int k = 1; k < steps; k++)
            {
                float t = (float)k / steps;
                if (!Hits(t)) continue;
                float lo = (k - 1f) / steps, hi = t;
                for (int b = 0; b < 4; b++) { float mid = (lo + hi) * 0.5f; if (Hits(mid)) hi = mid; else lo = mid; }
                state.Yaw = fromYaw + dYaw * hi;
                state.Pos.xz = math.lerp(fromXZ, toXZ, hi);
                state.VisualPos = math.lerp(fromVis, toVis, hi);
                state.VisualRotation = math.slerp(fromRot, toRot, hi);
                state.YawVel *= 0.5f;
                CarSim.SyncBodyVelocity(ref state);
                return;
            }
        }

        bool touched;   // a wall, a railing or a house pushed the car this frame

        /// <summary>
        /// Learner mode: where the road goes on, a railing or a wall beside it turns the car along the road and leaves it its speed (owner 2026-12-26: "Make sure they do not stop the
        /// speed of the car"); leaning on Fetsund bru's railing at full gas took a car from 78 to 3 km/h.
        /// </summary>
        void LearnerWall(in LearnerCar was, float drove, float dt)
        {
            if (!guide.GoesOn(was.Pos, was.Vel, CarSim.Forward(was.Yaw), drove, dt, out var onward, out var aside)) return;
            state.Vel = onward;
            state.Pos.xz += aside; state.VisualPos.xz += aside;
            float to = CarSim.WrapAngle(math.atan2(onward.x, onward.y) + (math.dot(was.Vel, CarSim.Forward(was.Yaw)) < 0f ? math.PI : 0f) - state.Yaw);
            float turn = math.clamp(to, -3f * dt, 3f * dt);
            state.Yaw = CarSim.WrapAngle(state.Yaw + turn);
            state.VisualRotation = math.mul(quaternion.RotateY(turn), state.VisualRotation);
            state.YawVel = 0f; state.Crash = 0f;
            CarSim.SyncBodyVelocity(ref state);
        }

        /// <summary>Learner mode: a lamp post or a sign at the road's edge is driven through, not into (a post on a roundabout stopped the car for good).</summary>
        bool Passes(Collider c) => Learner != null && c is CapsuleCollider cap && cap.radius < 0.4f && c.gameObject.layer != 0 && (TreeLayers.value & (1 << c.gameObject.layer)) == 0;

        bool IsShrub(Collider c) => (TreeLayers.value & (1 << c.gameObject.layer)) != 0 && c is CapsuleCollider cap && cap.height < ThinTreeHeight;

        /// <summary>
        /// Walls through PhysX: overlap the body box with Buildings | Trees | Props, compute each penetration,
        /// push out along it with the JS wall rule (CarSim.ApplyWallHit) and feed the damage model. Thin trees
        /// snap (event only). Runs on the pose the sim just produced, before it is drawn.
        /// </summary>
        void ResolveCollisions()
        {
            if (SolidLayers.value == 0) return;
            var rot = (Quaternion)state.VisualRotation;
            var pos = (Vector3)state.VisualPos;
            var centre = pos + rot * box.center;
            int n = Physics.OverlapBoxNonAlloc(centre, box.size * 0.5f, overlaps, rot, SolidLayers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                var other = overlaps[i];
                if (other == box || Passes(other)) continue;
                if (!Physics.ComputePenetration(box, pos, rot, other, other.transform.position, other.transform.rotation, out Vector3 dir, out float dist)) continue;
                var horizontal = new float2(dir.x, dir.z);
                float len = math.length(horizontal);
                if (len < 1e-3f) continue; // standing on top of something: the ground model owns that
                var normal = horizontal / len;
                bool thin = IsShrub(other);
                var ev = new CollisionEvent
                {
                    Normal = new float3(normal.x, 0f, normal.y),
                    Layer = other.gameObject.layer,
                    Other = other,
                    TreeSnapped = thin,
                };
                if (thin)
                {
                    ev.SpeedInto = math.max(0f, -(state.Vel.x * normal.x + state.Vel.y * normal.y));
                    ev.NormalLocal = math.mul(math.inverse(state.VisualRotation), ev.Normal);
                    diag.Contact(state, other, ev.SpeedInto, dist, true);
                    Collided?.Invoke(ev);
                    continue;
                }
                float into = CarSim.ApplyWallHit(ref state, normal, dist * len); touched = true;
                CarSim.SyncBodyVelocity(ref state);
                state.VisualPos.xz = state.Pos.xz;
                pos = (Vector3)state.VisualPos;
                ev.SpeedInto = into;
                ev.NormalLocal = math.mul(math.inverse(state.VisualRotation), ev.Normal);
                if (into > 0.5f && !Unhurt) state.Damage.Apply(ev.NormalLocal, into, Spec.Mass);
                diag.Contact(state, other, into, dist, false);
                Collided?.Invoke(ev);
            }
        }

        void OnTriggerEnter(Collider other)
        {
            if ((WaterLayers.value & (1 << other.gameObject.layer)) != 0) OnWaterEnter?.Invoke(transform.position);
        }

        void OnTriggerExit(Collider other)
        {
            if ((WaterLayers.value & (1 << other.gameObject.layer)) != 0) OnWaterLeave?.Invoke(transform.position);
        }

        /// <summary>car.js:1348–1378: body pose from the visual block, wheels steered and spun.</summary>
        void ApplyPose() => Pose(transform, WheelPivots, WheelSpins, Spec, state);

        /// <summary>A car's drawn pose from its state: the body, the wheels' height, steering and spin, a flat tyre's lean. Static for a
        /// car drawn without a controller (an AI car's view, Gameplay/GameController.Opponents.cs).</summary>
        public static void Pose(Transform root, Transform[] wheelPivots, Transform[] wheelSpins, in CarSpec spec, in CarState state)
        {
            root.SetPositionAndRotation((Vector3)state.VisualPos, (Quaternion)state.VisualRotation);
            for (int i = 0; i < 4 && i < wheelPivots.Length; i++)
            {
                var pivot = wheelPivots[i];
                if (pivot == null) continue;
                var w = CarSim.WheelOffset(spec, i);
                pivot.localPosition = new Vector3(w.x, state.WheelY[i], w.y);
                bool front = CarSim.WheelIsFront(i);
                float spin = (front ? state.WheelSpin : state.RearSpin) * Mathf.Rad2Deg;
                var spinT = i < wheelSpins.Length ? wheelSpins[i] : null;
                // A flat tyre leans out and wobbles once a turn (CarSim already sank it by CarSim.FlatSink).
                float camber = state.Damage.Flat(i) ? -Mathf.Sign(w.x) * (8f + 5f * Mathf.Sin(spin * Mathf.Deg2Rad)) : 0f;
                if (spinT != null)
                {
                    pivot.localRotation = Quaternion.Euler(0f, front ? state.SteerVisual * Mathf.Rad2Deg : 0f, camber);
                    spinT.localRotation = Quaternion.Euler(spin, 0f, 0f);
                }
                else
                {
                    pivot.localRotation = Quaternion.Euler(0f, front ? state.SteerVisual * Mathf.Rad2Deg : 0f, camber) * Quaternion.Euler(spin, 0f, 0f);
                }
            }
        }
    }
}
