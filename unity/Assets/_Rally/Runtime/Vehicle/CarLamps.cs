using System.Collections.Generic;
using Rally.Core;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;

namespace Rally.Vehicle
{
    /// <summary>
    /// The lamps of a garage car seen from outside (owner 2026-12-26): head and tail lamps always lit (Norwegian law), brake lamps, a
    /// reversing lamp, a glow round them in the dark and a red shine on the road behind. One renderer a car with the mesh of
    /// <see cref="CarLampTable"/> and one shared material (Rally/CarLamps). <see cref="Fit"/> puts them on a car when it is made
    /// (the player's, an opponent's, a friend's: GameController.CarLamps), <see cref="Show"/> says what is lit. The light on the road ahead is
    /// not made here (CarEffects' two spot lights).
    /// </summary>
    public sealed class CarLamps : MonoBehaviour
    {
        static readonly int RearId = Shader.PropertyToID("_CarLampRear"), FrontId = Shader.PropertyToID("_CarLampFront"), PlainId = Shader.PropertyToID("_CarLampPlain");
        static readonly Dictionary<CarKind, Mesh> meshes = new Dictionary<CarKind, Mesh>();
        static readonly HashSet<string> told = new HashSet<string>();
        static Material material;

        /// <summary>A head lamp is dark from this much damage on (as its beam: CarEffects).</summary>
        public const float BrokenAt = 0.6f;
        /// <summary>The high beam's brightness, and the dipped one's by day and in the dark: at night the road beside a meeting car must be seen (owner 2026-12-27).</summary>
        const float HighBeam = 1.4f, DippedDay = 1f, DippedDark = 0.13f;

        /// <summary>What a car does without pedals to ask (opponents, friends): <see cref="CarLampSense"/>.</summary>
        public CarLampSense Sense;
        /// <summary>His beam lever (HeadlightRule), for the cars nobody's pedals are known of.</summary>
        public BeamDip Dip;
        MeshRenderer lamps;
        MaterialPropertyBlock block;
        Vector4 rear, front;

        /// <summary>The lamps on a car (its root at the ground, nose to +z); null for a car without any in the table. <paramref name="whose"/>: for the log, once each.</summary>
        public static CarLamps Fit(GameObject car, CarKind kind, string whose)
        {
            var mesh = MeshFor(kind);
            bool first = told.Add(whose);
            if (mesh == null) { if (first) RallyLog.Warn($"car lamps: none for {whose} ({kind})"); return null; }
            if (material == null) material = new Material(Resources.Load<Shader>("CarLamps/CarLamps")) { name = "Car lamps" };
            var go = new GameObject("Lamps") { layer = car.layer };
            go.transform.SetParent(car.transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = material;
            r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false;
            r.lightProbeUsage = LightProbeUsage.Off; r.reflectionProbeUsage = ReflectionProbeUsage.Off;
            var l = car.AddComponent<CarLamps>();
            l.lamps = r; l.block = new MaterialPropertyBlock();
            l.Show(1f, 1f, false, false, 0f, 0f, 0f, true);
            if (first) RallyLog.Info($"car lamps: on for {whose} ({kind}, {CarLampTable.For(kind).Length} a side)");
            return l;
        }

        static Mesh MeshFor(CarKind kind)
        {
            if (meshes.TryGetValue(kind, out var m) && m != null) return m;
            var table = CarLampTable.For(kind);
            if (table.Length == 0) return null;
            return meshes[kind] = CarLampTable.Build(table, CarLampTable.Decode(Resources.Load<TextAsset>(CarLampTable.ShapesPath).bytes, kind));
        }

        /// <summary>Phones and QUALITY without full traffic: small glows, and no shine on the road (<see cref="Show"/> asks).</summary>
        public static bool Plain
        {
            get => plain;
            set { plain = value; if (material != null) material.SetFloat(PlainId, value ? 1f : 0f); }
        }
        static bool plain;

        /// <summary>A head lamp's brightness from its damage (0 broken), the beam and how dark it is there (0..1).</summary>
        public static float HeadLamp(float damage, bool highBeam, float dark = 0f) => damage >= BrokenAt ? 0f : highBeam ? HighBeam : math.lerp(DippedDay, DippedDark, math.round(math.saturate(dark) * 16f) / 16f);

        /// <summary>What is lit this frame: the head lamps (<see cref="HeadLamp"/>), the brake and reversing lamps; how dark it is where the car is and the mist there (0..1); how wet the road under it is (0..1, 0 also in the air): the red shine lies on a wet road, and behind a braking car on any.</summary>
        /// <param name="grounded">On its wheels.</param>
        public void Show(float headLeft, float headRight, bool brake, bool reverse, float dark, float mist, float wet, bool grounded)
        {
            // In steps: the block is only written when something changed.
            var r = new Vector4(1f, brake ? 1f : 0f, reverse ? 1f : 0f, math.round(math.saturate(dark) * 32f) / 32f);
            var f = new Vector4(headLeft, headRight, !grounded || plain ? 0f : brake ? 1f : math.round(math.saturate(wet) * 8f) / 8f, math.round(math.saturate(mist) * 16f) / 16f);
            if (r == rear && f == front) return;
            rear = r; front = f;
            block.SetVector(RearId, r); block.SetVector(FrontId, f);
            lamps.SetPropertyBlock(block);
        }

        /// <summary>The player's brake lamps from the pedals: in reverse gear the brake pedal is the gas and the gas brakes.</summary>
        public static bool Braking(in CarState s, in CarInput pedals, bool frozen)
            => !frozen && (s.Gear == CarSim.Reverse && s.VF < 0.4f ? s.VF < -0.4f && pedals.Throttle > 0.1f : pedals.Brake > 0.1f);

        /// <summary>The player's reversing lamp: in reverse gear and going back, or the pedal down for it (the box stays in reverse after a stop).</summary>
        public static bool Reversing(in CarState s, in CarInput pedals) => s.Gear == CarSim.Reverse && (s.VF < -0.2f || (s.VF < 0.4f && pedals.Brake > 0.1f));
    }

    /// <summary>The brake and reversing lamps of a car known only by its speed along its nose (m/s, minus: backwards): lit from a firm slowing down, on until it ends or, standing, until the car moves off.</summary>
    public struct CarLampSense
    {
        /// <summary>m/s² of slowing down that lights the brake lamps, and under which they go out; a car rolling out loses 1 to 2.</summary>
        public const float On = 2.5f, Off = 1.2f;
        const float SmoothS = 0.15f, Moving = 0.5f, Jump = 40f;
        float was, slowing;
        bool known;
        public bool Brake { get; private set; }
        public bool Reverse { get; private set; }

        public void Step(float speed, float dt)
        {
            if (!known) { known = true; was = speed; }
            if (dt <= 0f) return;
            float a = (math.abs(was) - math.abs(speed)) / dt;
            was = speed;
            if (math.abs(a) > Jump) return;   // placed anew, not braked
            slowing = math.lerp(slowing, a, 1f - math.exp(-dt / SmoothS));
            if (math.abs(speed) > Moving) Brake = slowing > (Brake ? Off : On);
            else if (slowing < -0.3f) Brake = false;
            Reverse = speed < (Reverse ? -0.2f : -Moving);
        }
    }
}
