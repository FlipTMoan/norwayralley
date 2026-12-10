using Rally.Core;
using UnityEngine;

namespace Rally.Vehicle
{
    /// <summary>
    /// The car's particle and light effects, driven from <see cref="CarState"/> (the port of car.js
    /// updateDust / emitSplash / emitSpray on URP particle systems): dust or tyre smoke, water spray and the
    /// entry splash, an exhaust pop on upshifts, skid marks, brake lights and headlights after dark.
    /// Prefab slots: Dust / Spray / Exhaust particle systems (world-space simulation), two rear TrailRenderers
    /// for skid marks, the brake-light renderer (emissive material), two headlight spot lights (made here when the prefab
    /// has none: dipped beams, always on by Norwegian law, whose light only shows when <see cref="SceneState"/> says it is dark).
    /// The Dust and Spray slots are empty in the car prefabs: the wheels' snow powder and gravel dust come from
    /// <see cref="CarPowder"/> (added here at runtime), mud, stones, tyre smoke and water from <see cref="CarMud"/>.
    /// </summary>
    [RequireComponent(typeof(CarController))]
    public sealed class CarEffects : MonoBehaviour
    {
        public ParticleSystem Dust, Spray, Exhaust;
        public TrailRenderer SkidRearLeft, SkidRearRight;
        public Renderer BrakeLights;
        public Light HeadlightL, HeadlightR;
        public CarDamageVisual DamageVisual;
        CarExhaust exhaust;
        [Tooltip("car.js:1525 — gravel plume / tyre smoke on asphalt.")]
        public Color DustGravel = new Color(0.81f, 0.76f, 0.63f), DustSmoke = new Color(0.85f, 0.85f, 0.84f);
        [Tooltip("Lateral slip (m/s) above which the rear tyres draw marks.")]
        public float SkidSlip = 2.0f;
        /// <summary>The player's B key: false turns the automatic high beam off (dipped only), for every car.</summary>
        public static bool HighBeamAllowed = true;
        HeadlightRule.Beam beam = HeadlightRule.Beam.Off;

        static readonly int EmissionId = Shader.PropertyToID("_EmissionColor");
        CarController car;
        MaterialPropertyBlock block;
        bool brakeLit;

        void Awake()
        {
            car = GetComponent<CarController>();
            block = new MaterialPropertyBlock();
            car.Shifted += OnShifted;
            car.Collided += OnCollided;
            if (DamageVisual == null) DamageVisual = GetComponent<CarDamageVisual>();
            exhaust = GetComponent<CarExhaust>();
            if (!TryGetComponent<CarPowder>(out _)) gameObject.AddComponent<CarPowder>();   // snow powder and gravel dust from the rear wheels
        }

        void Start()
        {
            HeadlightBeam.Publish();
            if (HeadlightL == null) HeadlightL = Lamp("HeadlightL", -1);
            if (HeadlightR == null) HeadlightR = Lamp("HeadlightR", 1);
            if (DamageVisual != null) { if (DamageVisual.HeadlightL == null) DamageVisual.HeadlightL = HeadlightL; if (DamageVisual.HeadlightR == null) DamageVisual.HeadlightR = HeadlightR; }
        }

        /// <summary>A dipped-beam spot at a front corner of the body box: aimed a little down and out, no shadows (WebGL budget).</summary>
        Light Lamp(string name, int side)
        {
            var b = car.Spec.Body;
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            go.transform.localPosition = new Vector3(side * b.x * 0.33f, 0.1f + b.y * 0.42f, car.Spec.BodyZ + b.z * 0.5f - 0.05f);
            var l = go.AddComponent<Light>();
            l.type = LightType.Spot;
            SetBeam(l, HeadlightRule.Beam.Dipped, side);
            l.color = new Color(1f, 0.95f, 0.86f);
            l.shadows = LightShadows.None;
            l.enabled = false;
            return l;
        }

        /// <summary>Dipped: wide and aimed a little down; high: further, narrower and level (numbers in <see cref="HeadlightBeam"/>).</summary>
        static void SetBeam(Light l, HeadlightRule.Beam b, int side)
        {
            if (l == null) return;
            var s = b == HeadlightRule.Beam.High ? HeadlightBeam.High : HeadlightBeam.Dipped;
            l.intensity = s.Intensity; l.range = s.Range;
            l.spotAngle = s.SpotAngle; l.innerSpotAngle = s.InnerAngle;
            l.transform.localRotation = Quaternion.Euler(s.Pitch, side * s.Toe, 0f);
        }

        void OnDestroy()
        {
            if (car == null) return;
            car.Shifted -= OnShifted;
            car.Collided -= OnCollided;
        }

        void Update()
        {
            ref var s = ref car.State;
            float speed = s.Speed;

            if (Dust != null)
            {
                var em = Dust.emission;
                em.rateOverTime = CarSim.WantDust(s) ? 40f + speed * 3f : 0f;
                var main = Dust.main;
                main.startColor = SurfaceModel.For(s.SurfaceKind).Dust ? DustGravel : DustSmoke;
            }
            if (Spray != null)
            {
                var em = Spray.emission;
                em.rateOverTime = s.Spraying ? 60f + speed * 6f : 0f;
                if (s.Splash > 0f) Spray.Emit(Mathf.RoundToInt(40f + 120f * s.Splash)); // car.js:1458
            }
            bool skid = s.Grounded && (Mathf.Abs(s.VR) > SkidSlip || (s.HandbrakeOn && speed > 3f));
            if (SkidRearLeft != null) SkidRearLeft.emitting = skid;
            if (SkidRearRight != null) SkidRearRight.emitting = skid;

            bool braking = car.LastInput.Brake > 0.1f && !car.Frozen;
            if (BrakeLights != null && braking != brakeLit)
            {
                brakeLit = braking;
                BrakeLights.GetPropertyBlock(block);
                block.SetColor(EmissionId, braking ? new Color(1f, 0.15f, 0.1f) * 4f : Color.black);
                BrakeLights.SetPropertyBlock(block);
            }

            var want = HeadlightRule.For(SceneState.Current.ExposureEv, HighBeamAllowed);
            if (!SceneState.Current.HeadlightBeams) want = HeadlightRule.Beam.Off;
            if (want != beam) { beam = want; SetBeam(HeadlightL, beam, -1); SetBeam(HeadlightR, beam, 1); }
            bool dark = beam != HeadlightRule.Beam.Off;
            if (HeadlightL != null) HeadlightL.enabled = dark && s.Damage.LightsL < 0.6f;
            if (HeadlightR != null) HeadlightR.enabled = dark && s.Damage.LightsR < 0.6f;

            if (DamageVisual != null) { DamageVisual.Apply(s.Damage); DamageVisual.Rims(s, car.Spec, Time.deltaTime); }
        }

        void OnShifted(int from, int to)
        {
            if (to <= from) return;
            if (exhaust != null) exhaust.Puff(5, 0.3f, 0.55f, 0.35f);   // a short darker puff from every pipe
            else if (Exhaust != null) Exhaust.Emit(6);
        }

        void OnCollided(CollisionEvent ev)
        {
            if (DamageVisual != null) DamageVisual.OnImpact(ev, car.Spec);
        }

        /// <summary>Damage hook (0..1): crumple blend shape through CarDamageVisual when the model has one.</summary>
        public void SetDamage(float damage)
        {
            if (DamageVisual != null) DamageVisual.SetCrumple(damage);
        }
    }
}
