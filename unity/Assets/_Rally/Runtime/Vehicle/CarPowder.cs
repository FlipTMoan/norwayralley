using Rally.Core;
using Unity.Mathematics;
using UnityEngine;

namespace Rally.Vehicle
{
    /// <summary>The side of a road under a wheel (<see cref="CarController.EdgeAt"/>).</summary>
    public enum RoadVerge : byte { None, Shoulder, Kerb }

    /// <summary>
    /// Snow powder and gravel dust raised by the rear wheels (tasks/snow_spray_20261210.md): two small world-space particle
    /// systems at the rear contact patches, built here at runtime (CarEffects adds this component; no prefab or asset edits)
    /// with the exhaust's soft Rally/Smoke material, so the puffs are lit by the sun and the sky and fogged like the scene.
    /// What they throw is decided by the pure <see cref="Look"/>: white powder on a packed-snow road, thin wisps on ice and
    /// a big cloud off road in deep cover (<see cref="SnowCover"/> at the car, from the shaders' <c>_SnowSeason</c>, and on glaciers and
    /// above the snow line, <see cref="ISnowGround"/>); a tan
    /// dust trail on dry gravel and dry ground that hangs longer; nothing on bare asphalt, in water, or on wet ground
    /// (<see cref="Wetness"/> from the scene weather's precipitation). Both grow with speed and much more with wheelspin,
    /// sliding, the handbrake and braking. Budget: <see cref="MaxParticles"/> per wheel, no collisions, nothing emitted beyond
    /// <see cref="CullDistance"/> from the camera, a screen-size cap so a puff past the chase camera never fills the view.
    /// </summary>
    [RequireComponent(typeof(CarController))]
    public sealed class CarPowder : MonoBehaviour
    {
        public enum Kind : byte { None, Snow, Dust }

        public const int MaxParticles = 180;
        /// <summary>Particles per second per wheel, at most.</summary>
        public const float MaxRate = 60f;
        public const float CullDistance = 120f;
        /// <summary>Largest particle on screen (fraction of the viewport): keeps the chase view clear.</summary>
        public const float MaxScreenSize = 0.14f;
        /// <summary>Seconds for wet ground to dry once the rain stops (e-folding), and to wet once it starts.</summary>
        public const float DrySeconds = 900f, WetSeconds = 60f;

        /// <summary>What each rear wheel throws.</summary>
        public struct PowderLook
        {
            public Kind Kind;
            public float Rate;      // particles per second per wheel
            public float Size;      // start size, metres
            public float Life;      // seconds
            public float Speed;     // throw speed relative to the car, m/s
            public float Alpha;     // start opacity
        }

        /// <summary>
        /// How much snow lies where the wheels roll, 0..1: a packed-snow road 0.45, an icy road 0.15, a bare road 0;
        /// off road the ground's cover (<paramref name="cover"/>, SnowCover) from 0.25 (patchy, nothing) to 0.9 (deep, 1).
        /// </summary>
        public static float SnowDepth(bool onRoad, WinterRoad winter, float cover)
        {
            if (onRoad) return winter == WinterRoad.PackedSnow ? 0.45f : winter == WinterRoad.Ice ? 0.15f : 0f;
            return math.smoothstep(0.25f, 0.9f, cover);
        }

        /// <summary>Snow on a frozen lake: a thin wind-packed layer (more than an icy road, less than packed snow).</summary>
        public const float LakeSnowDepth = 0.3f;

        /// <summary><see cref="SnowDepth(bool, WinterRoad, float)"/> where the car is: on lake ice its own (snow on it: <see cref="LakeSnowDepth"/>, bare: none).</summary>
        public static float SnowDepth(in CarState s, float cover)
            => s.SurfaceKind == Surface.SnowyIce ? LakeSnowDepth : s.SurfaceKind == Surface.Ice ? 0f : SnowDepth(s.OnRoad, s.Winter, cover);

        /// <summary>How hard the tyres stir the ground beyond rolling, 0..2: wheelspin, lateral slip, a drift, the handbrake, braking.</summary>
        public static float Kick(in CarState s, float brake)
        {
            float k = math.saturate(math.abs(s.WheelSlip) / 5f) + math.saturate(math.abs(s.VR) / 6f)
                    + (s.Drifting ? 0.5f : 0f) + (s.HandbrakeOn && s.Speed > 3f ? 0.5f : 0f)
                    + 0.6f * math.saturate(brake) * math.saturate(s.Speed / 15f);
            return math.min(k, 2f);
        }

        /// <summary>
        /// The emission mapping for the rear wheels. <paramref name="cover"/> = the ground's snow cover at the car 0..1,
        /// <paramref name="brake"/> = brake pedal 0..1, <paramref name="wetness"/> 0 dry … 1 wet (<see cref="Wetness"/>),
        /// <paramref name="tempC"/> = air temperature (NaN unknown; below 0 °C bare ground is frozen and dusts little).
        /// Snow wins over dust; nothing airborne, in water or on bare asphalt but for the sand the winter left there (<paramref name="grit"/> 0..1, Core/RoadGrit).
        /// </summary>
        public static PowderLook Look(in CarState s, float cover, float brake, float wetness, float tempC, float grit = 0f)
        {
            if (!s.Grounded || s.WaterDepth > 0.05f) return default;
            float kick = Kick(s, brake);
            float depth = SnowDepth(s, cover);
            if (depth > 0f)
            {
                float stir = math.saturate((s.Speed - 1.5f) / 28f) + 0.8f * kick;
                float rate = math.min(MaxRate, 70f * depth * stir);
                if (rate < 0.5f) return default;
                return new PowderLook
                {
                    Kind = Kind.Snow, Rate = rate,
                    Size = 0.3f + 0.7f * depth + 0.25f * math.min(stir, 1.5f),
                    Life = 1f + 1.6f * depth + 0.4f * math.min(kick, 1f),
                    Speed = math.min(1.5f + 0.12f * s.Speed + 0.6f * math.abs(s.WheelSlip), 9f),
                    Alpha = 0.18f + 0.27f * depth,
                };
            }
            var surface = TyreGrip.Apply(SurfaceModel.For(s.SurfaceKind), s.SurfaceKind, s.Winter, s.Tyres);
            bool sandy = s.OnRoad && s.SurfaceKind == Surface.Asphalt && s.Winter == WinterRoad.Bare && grit > 0.05f;
            if (!surface.Dust && !sandy) return default;
            float dry = 1f - math.saturate(wetness);
            if (!float.IsNaN(tempC) && tempC < 0f) dry *= 0.35f;   // frozen bare ground
            float motion = math.saturate((s.Speed - 3f) / 25f);
            float amount = (sandy ? 0.8f * grit : s.SurfaceKind == Surface.Gravel ? 1f : 0.6f) * dry * (motion + 0.7f * kick);
            float dust = math.min(MaxRate, 70f * amount);
            if (dust < 0.5f) return default;
            return new PowderLook
            {
                Kind = Kind.Dust, Rate = dust,
                Size = 0.8f + 0.8f * motion + 0.3f * math.min(kick, 1f),
                Life = math.min(2f + 2.5f * motion + 0.5f * kick, 5f),
                Speed = math.min(1.5f + 0.1f * s.Speed + 0.4f * math.abs(s.WheelSlip), 6f),
                Alpha = (0.22f + 0.15f * motion) * math.max(dry, 0.5f) * (sandy ? 0.6f + 0.4f * grit : 1f),
            };
        }

        /// <summary>
        /// A rear wheel out on the side of a road (owner 2026-12-25: "when car is on edge of road show dust when no snow on ground in dry conditions and snow
        /// flurry when snow on edge of road"): the snow that lies beside the road, whatever is left on the road itself; else a gravel shoulder's dust. At a
        /// street's kerb only the snow.
        /// </summary>
        public static PowderLook EdgeLook(in CarState s, RoadVerge edge, float cover, float brake, float wetness, float tempC, float grit = 0f)
        {
            var road = Look(s, cover, brake, wetness, tempC, grit);
            if (edge == RoadVerge.None || !s.OnRoad || s.SurfaceKind == Surface.Ice || s.SurfaceKind == Surface.SnowyIce) return road;
            var side = s;
            if (SnowDepth(false, WinterRoad.Bare, cover) > 0f) { side.OnRoad = false; side.SurfaceKind = Surface.Offroad; }
            else if (edge == RoadVerge.Shoulder && s.SurfaceKind == Surface.Asphalt) side.SurfaceKind = Surface.Gravel;
            else return road;
            var look = Look(side, cover, brake, wetness, tempC);
            return look.Rate > road.Rate ? look : road;
        }

        /// <summary>
        /// Wetness of the ground one step on: towards 1 while it rains (≥ 0.1 mm/h, over <see cref="WetSeconds"/>), drying
        /// towards 0 over <see cref="DrySeconds"/> once it stops.
        /// </summary>
        public static float Wetness(float prev, float precipMmH, float dt)
        {
            float target = math.saturate((precipMmH - 0.05f) / 0.45f);
            float tau = target > prev ? WetSeconds : DrySeconds;
            return math.lerp(prev, target, 1f - math.exp(-math.max(dt, 0f) / tau));
        }

        static readonly Color SnowColour = new Color(0.92f, 0.96f, 1f, 1f);   // the shader lights it: white in the sun, sky-grey in shade
        public static readonly Color DustColour = new Color(0.66f, 0.6f, 0.51f, 1f);   // grey-beige as crushed rock; a warm tan came out orange (26 Dec 2026)
        static readonly int SnowSeasonId = Shader.PropertyToID("_SnowSeason");
        static readonly int BrightId = Shader.PropertyToID("_Bright"), SunWeightId = Shader.PropertyToID("_SunWeight");
        /// <summary>Light of the shared powder material (Rally/Smoke's _Bright, _SunWeight): paler than exhaust smoke and
        /// mostly sky-lit, so powder in a shaded street is blue-white like the snow there, not lit brown by a low sun.</summary>
        const float Bright = 1.5f, SunWeight = 0.4f;
        public static Material PowderMaterial => powderMat;
        static Material powderMat;   // one instance of the exhaust material for every car

        /// <summary>True while the rear wheels are on snow (CarMud then throws no mud or stones).</summary>
        public bool OnSnow { get; private set; }
        public PowderLook Current { get; private set; }

        CarController car;
        readonly ParticleSystem[] wheels = new ParticleSystem[2];
        Kind shown = (Kind)255;
        float wetness = -1f, nextLog;

        void Awake() { car = GetComponent<CarController>(); }

        /// <summary>Built in Start: CarController's Spec (wheel positions) is set in its Awake.</summary>
        void Start()
        {
            if (Application.absoluteURL.Contains("nopowder")) { enabled = false; return; }   // A/B switch for frame-time checks
            Material mat = null;
            var ex = GetComponent<CarExhaust>();
            if (ex != null) foreach (var p in ex.Pipes) if (p != null && p.TryGetComponent<ParticleSystemRenderer>(out var pr) && pr.sharedMaterial != null) { mat = pr.sharedMaterial; break; }
            if (mat == null) { Debug.LogWarning($"CarPowder {name}: no exhaust material, no snow or dust"); enabled = false; return; }
            if (powderMat == null) { powderMat = new Material(mat) { name = "Powder" }; powderMat.SetFloat(BrightId, Bright); powderMat.SetFloat(SunWeightId, SunWeight); }
            mat = powderMat;
            for (int i = 0; i < 2; i++) wheels[i] = Build(i == 0 ? "Powder_RL" : "Powder_RR", 2 + i, mat);
        }

        ParticleSystem Build(string label, int wheel, Material mat)
        {
            var go = new GameObject(label);
            go.layer = gameObject.layer;
            go.transform.SetParent(transform, false);
            var w = CarSim.WheelOffset(car.Spec, wheel);
            go.transform.localPosition = new Vector3(w.x, 0.15f, w.y - car.Spec.WheelRadius * 0.6f);
            go.transform.localRotation = Quaternion.LookRotation(new Vector3(0f, 0.35f, -1f));
            var p = go.AddComponent<ParticleSystem>();
            p.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = p.main;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = MaxParticles;
            main.playOnAwake = true;
            main.loop = true;
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, math.PI * 2f);
            var em = p.emission; em.rateOverTime = 0f;
            var shape = p.shape; shape.enabled = true; shape.shapeType = ParticleSystemShapeType.Cone; shape.angle = 28f; shape.radius = 0.15f;
            var inherit = p.inheritVelocity; inherit.enabled = true; inherit.mode = ParticleSystemInheritVelocityMode.Initial; inherit.curve = 0.55f;
            var drag = p.limitVelocityOverLifetime; drag.enabled = true; drag.drag = 1.8f; drag.multiplyDragByParticleSize = false;
            var force = p.forceOverLifetime; force.enabled = true; force.space = ParticleSystemSimulationSpace.World;
            force.x = 0.3f; force.z = 0.15f;   // a light breeze
            var col = p.colorOverLifetime; col.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                      new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.1f), new GradientAlphaKey(0.55f, 0.55f), new GradientAlphaKey(0f, 1f) });
            col.color = g;
            var rot = p.rotationOverLifetime; rot.enabled = true; rot.z = new ParticleSystem.MinMaxCurve(-0.6f, 0.6f);
            var coll = p.collision; coll.enabled = false;
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = mat;
            r.renderMode = ParticleSystemRenderMode.Billboard;
            r.sortMode = ParticleSystemSortMode.None;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            r.maxParticleSize = MaxScreenSize;
            p.Play();
            return p;
        }

        float2 WheelXZ(in CarState s, int wheel)
        {
            var w = CarSim.WheelOffset(car.Spec, wheel);
            return s.Pos.xz + CarSim.Forward(s.Yaw) * w.y + CarSim.Right(s.Yaw) * w.x;
        }

        float Grit(in CarState s, int wheel) => car.GritAt != null && s.OnRoad ? car.GritAt(WheelXZ(s, wheel)) : 0f;

        void OnEnable() { FloatingOrigin.Rebased += OnRebased; }
        void OnDisable() { FloatingOrigin.Rebased -= OnRebased; }
        void OnRebased(double2 delta) { foreach (var p in wheels) if (p != null) p.Clear(); }

        /// <summary>Per-kind behaviour: snow settles a little and grows ×3, dust hangs and spreads ×4. Set only when the kind changes.</summary>
        void Show(Kind kind)
        {
            shown = kind;
            if (kind == Kind.None) return;   // keep the look while the particles in the air die out
            bool snow = kind == Kind.Snow;
            foreach (var p in wheels)
            {
                var main = p.main;
                main.gravityModifier = snow ? 0.04f : -0.01f;   // dust rises a little and hangs
                var size = p.sizeOverLifetime; size.enabled = true;
                size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 0.6f, 1f, snow ? 3f : 4f));
            }
        }

        void Update()
        {
            ref var s = ref car.State;
            float dt = Time.deltaTime;
            var weather = SceneState.Current.Weather;
            wetness = wetness < 0f ? math.saturate((weather.PrecipMmH - 0.05f) / 0.45f) : Wetness(wetness, weather.PrecipMmH, dt);
            var cam = Camera.main;
            bool seen = cam == null || (cam.transform.position - transform.position).sqrMagnitude < CullDistance * CullDistance;
            float4 season = (Vector4)Shader.GetGlobalVector(SnowSeasonId);
            float cover = SnowCover.CoverFromParams(season, s.Pos.y);
            if (car.Ground is ISnowGround snowGround) cover = math.max(cover, snowGround.SnowAt(s.Pos.xz));   // glaciers, above the snow line
            OnSnow = s.Grounded && SnowDepth(s, cover) > 0.05f;
            float brake = car.Frozen ? 0f : car.LastInput.Brake;
            var look = seen && !car.Frozen ? Look(s, cover, brake, wetness, weather.TempC, Grit(s, 2)) : default;
            // Each rear wheel by itself: one on the road's side throws that side's snow or dust.
            var side0 = look; var side1 = look;
            if (seen && !car.Frozen && car.EdgeAt != null && s.OnRoad && s.Grounded && s.Speed > 3f)
            {
                side0 = EdgeLook(s, car.EdgeAt(WheelXZ(s, 2)), cover, brake, wetness, weather.TempC, Grit(s, 2));
                side1 = EdgeLook(s, car.EdgeAt(WheelXZ(s, 3)), cover, brake, wetness, weather.TempC, Grit(s, 3));
                look = side1.Rate > side0.Rate ? side1 : side0;
            }
            Current = look;
            if (look.Kind != shown)
            {
                if (Time.time >= nextLog)   // a trace for the browser checks, at most every 2 s
                {
                    nextLog = Time.time + 2f;
                    Debug.Log($"powder: {look.Kind} rate {look.Rate:0} size {look.Size:0.00} life {look.Life:0.0} (cover {cover:0.00}, {s.SurfaceKind}{(s.OnRoad ? " road " + s.Winter : " off road")}, wet {wetness:0.00}, alive {wheels[0].particleCount + wheels[1].particleCount})");
                }
                Show(look.Kind);
            }
            // Thrown back relative to the way the wheels turn: up and back forwards, up and forwards in reverse.
            float dir = s.VF + s.WheelSlip < 0f ? -1f : 1f;
            var want = Quaternion.LookRotation(new Vector3(0f, 0.35f, -dir));
            for (int i = 0; i < 2; i++)
            {
                var p = wheels[i];
                look = i == 0 ? side0 : side1;
                var em = p.emission; em.rateOverTime = look.Rate;
                if (look.Kind == Kind.None) continue;
                var colour = look.Kind == Kind.Dust ? DustColour : SnowColour;
                colour.a = look.Alpha;
                var main = p.main;
                main.startColor = colour;
                main.startSize = new ParticleSystem.MinMaxCurve(look.Size * 0.7f, look.Size * 1.2f);
                main.startLifetime = new ParticleSystem.MinMaxCurve(look.Life * 0.6f, look.Life);
                main.startSpeed = new ParticleSystem.MinMaxCurve(look.Speed * 0.5f, look.Speed);
                var t = p.transform;
                if (t.localRotation != want) t.localRotation = want;
            }
        }
    }
}
