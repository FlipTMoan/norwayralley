using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;

namespace Rally.Actors
{
    /// <summary>
    /// Shows one <see cref="CrossingActor"/> as its skinned animal (<see cref="AnimalLooks"/>: the shared mesh of its species, sex, seasonal coat, antlers
    /// and level of detail): stands it on the ground under its position, turns it to its direction of travel
    /// and poses its thirteen bones every frame from <see cref="AnimalGait"/> (walk, trot, gallop, leap, standing, grazing,
    /// watching the car; dead on its side, lying flat on the slope). Rally/Fur material; casts shadows. One renderer and a dozen
    /// rotations per animal. Placed by world position: its parent (TileWorld.Root) moves at a FloatingOrigin rebase while the
    /// sim shifts <see cref="CrossingActor.Pos"/> itself. The small animals (sheep, lynx, fox) are throttled by the device: lynx and
    /// foxes are drawn within <see cref="ActorSpec.DrawM"/> of the car only, and with <see cref="Lite"/> at 0.6 of it and all three
    /// with shadows only within <see cref="LiteShadowM"/>. A sheep on the road is drawn on every machine.
    /// Levels of detail (2026-12-23): the near mesh within <see cref="NearM"/>, the next to <see cref="MidM"/>, a coarse one beyond; with <see cref="Lite"/>
    /// never the near one. They are built one at a time while the animal is still far off.
    /// </summary>
    public sealed class AnimalView : MonoBehaviour
    {
        public const float NearM = 24f, MidM = 90f, LiteMidM = 40f;
        static readonly System.Collections.Generic.Dictionary<int, Mesh> meshes = new System.Collections.Generic.Dictionary<int, Mesh>();
        static int lastBuilt;
        /// <summary>The local date the animals dress for (GameController.LimitAnimals): the coat and the antlers of an animal that appears.</summary>
        public static System.DateTime Date = new System.DateTime(2026, 9, 1);
        static Material material, noseMaterial, haloMaterial;
        static Mesh noseMesh, haloMesh;

        /// <summary>The phone budget / NEAR detail range, or QUALITY's half-birds step (GameController.LimitAnimals): the small animals cost less.</summary>
        public static bool Lite;
        public const float LiteShadowM = 40f;

        public CrossingActor Actor;
        public System.Func<float2, float> GroundHeight;
        AnimalRig rig;
        AnimalGait gait;
        Transform body, neck, head;
        bool bull, winter;
        Antlers antlers;
        int lod = -1, warmed;
        SkinnedMeshRenderer skin;
        readonly Transform[] upper = new Transform[4], lower = new Transform[4], ears = new Transform[2];
        float yaw;

        /// <summary>The shared near mesh of a species and sex in its September looks.</summary>
        public static Mesh MeshFor(ActorKind kind, bool bull) => MeshFor(kind, bull, false, AnimalLooks.AntlersOf(kind, bull, 9), 0);

        /// <summary>The shared mesh of a species, sex, coat, antlers and level of detail (built on first use).</summary>
        public static Mesh MeshFor(ActorKind kind, bool bull, bool winter, Antlers antlers, int lod)
        {
            int key = (((int)kind * 2 + (bull ? 1 : 0)) * 2 + (winter ? 1 : 0)) * 16 + (int)antlers * 4 + lod;
            if (!meshes.TryGetValue(key, out var mesh) || mesh == null) { meshes[key] = mesh = AnimalLooks.Build(kind, bull, winter, antlers, lod); lastBuilt = Time.frameCount; }
            return mesh;
        }

        /// <summary>The level of detail <paramref name="d"/> m from the car; <paramref name="now"/> (the present level, −1 none) keeps it over the first 10 % past its edge. Pure, for tests.</summary>
        public static int LodAt(float d, bool lite, int now)
        {
            float near = lite ? 0f : NearM, mid = lite ? LiteMidM : MidM;
            if (now == 0) near *= 1.1f; else if (now == 1) mid *= 1.1f;
            return d < near ? 0 : d < mid ? 1 : 2;
        }

        /// <summary>An animal for the actor under <paramref name="parent"/>, on <paramref name="layer"/>.</summary>
        public static AnimalView Create(CrossingActor actor, Transform parent, System.Func<float2, float> groundHeight, int layer)
        {
            if (material == null) material = new Material(Resources.Load<Shader>("Animals/Fur")) { name = "Fur" };
            var kind = actor.Spec.Kind;
            bool bull = actor.Plan.Bull;
            var go = new GameObject($"{kind} ({(bull ? "bull" : "cow")})") { layer = layer };
            go.transform.SetParent(parent, false);
            // Cows are smaller (lambs a good deal: Bull is a grown sheep); a little size variation per animal.
            float size = (bull ? 1f : kind == ActorKind.Sheep ? 0.62f : kind == ActorKind.RedDeer ? 0.88f : 0.92f) * (0.96f + 0.08f * math.frac(actor.Plan.S * 0.618f + actor.Plan.Member * 0.37f));
            go.transform.localScale = Vector3.one * size;
            var view = go.AddComponent<AnimalView>();
            view.Actor = actor;
            view.GroundHeight = groundHeight;
            view.yaw = actor.Heading;
            view.bull = bull; view.winter = AnimalLooks.WinterCoat(kind, Date);
            view.antlers = actor.Plan.RedNose ? Antlers.Hard : AnimalLooks.AntlersOf(kind, bull, Date.Month);   // Rudolph keeps his
            view.rig = AnimalRig.For(kind);
            view.gait = AnimalGait.For(kind, (uint)(actor.Plan.S * 131f) + (uint)actor.Plan.Member * 7919u + 1u);

            var bones = new Transform[AnimalRig.Bones];
            Transform Bone(string name, int i, Transform under)
            {
                var t = new GameObject(name).transform;
                t.SetParent(under, false);
                t.localPosition = (Vector3)(view.rig.Pivot(i) - view.rig.ParentPivot(i));
                bones[i] = t;
                return t;
            }
            view.body = Bone("Body", 0, go.transform);
            view.neck = Bone("Neck", 1, view.body);
            view.head = Bone("Head", AnimalRig.Head, view.neck);
            for (int leg = 0; leg < 4; leg++)
            {
                view.upper[leg] = Bone("Upper" + leg, 2 + leg, view.body);
                view.lower[leg] = Bone("Lower" + leg, 6 + leg, view.upper[leg]);
            }
            view.ears[0] = Bone("EarL", 10, view.head);
            view.ears[1] = Bone("EarR", 11, view.head);
            var smr = view.skin = go.AddComponent<SkinnedMeshRenderer>();
            smr.sharedMesh = MeshFor(kind, bull, view.winter, view.antlers, 2);
            smr.sharedMaterial = material;
            smr.bones = bones;
            smr.rootBone = view.body;
            smr.quality = SkinQuality.Bone2;
            smr.shadowCastingMode = ShadowCastingMode.On;
            smr.localBounds = new Bounds(new Vector3(0f, 0.2f, 0.4f), new Vector3(3f, 5f, 4f));   // around the body bone, room for leaps
            if (actor.Plan.RedNose && kind == ActorKind.Reindeer) AddRedNose(view.head, ReindeerMesh.Nose - view.rig.HeadPivot, layer);
            view.LateUpdate();
            return view;
        }

        /// <summary>
        /// Rudolph (WildlifeRules.Rudolph): an emissive red ball on the nose and an additive halo round it that faces the camera,
        /// faint by day, bright in the dark and pulsing a little (Resources/Animals/Glow.shader reads the darkness from _Xmas.y).
        /// Children of the head bone, so they follow the head; no shadows.
        /// </summary>
        static void AddRedNose(Transform head, float3 at, int layer)
        {
            var glow = Resources.Load<Shader>("Animals/Glow");
            if (noseMaterial == null)
            {
                noseMaterial = new Material(glow) { name = "Rudolph nose" };
                haloMaterial = new Material(glow) { name = "Rudolph halo", renderQueue = (int)RenderQueue.Transparent };
                haloMaterial.SetFloat("_Halo", 1f);
                haloMaterial.SetFloat("_SrcBlend", (float)BlendMode.One);
                haloMaterial.SetFloat("_DstBlend", (float)BlendMode.One);
                haloMaterial.SetFloat("_ZWrite", 0f);
                noseMesh = Ball(8, 6);
                haloMesh = new Mesh { name = "Rudolph halo", vertices = new[] { new Vector3(-1, -1, 0), new Vector3(1, -1, 0), new Vector3(1, 1, 0), new Vector3(-1, 1, 0) }, triangles = new[] { 0, 2, 1, 0, 3, 2 } };
                haloMesh.bounds = new Bounds(Vector3.zero, Vector3.one * 2f);   // it faces the camera in the vertex shader
            }
            Part("Rudolph nose", noseMesh, noseMaterial, Vector3.one * 0.075f);
            Part("Rudolph glow", haloMesh, haloMaterial, Vector3.one);

            void Part(string name, Mesh mesh, Material mat, Vector3 scale)
            {
                var go = new GameObject(name) { layer = layer };
                go.transform.SetParent(head, false);
                go.transform.localPosition = (Vector3)(at + new float3(0f, 0f, 0.012f));
                go.transform.localScale = scale;
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterial = mat;
                mr.shadowCastingMode = ShadowCastingMode.Off;
                mr.receiveShadows = false;
            }
        }

        /// <summary>A unit-diameter ball (latitude/longitude rings).</summary>
        static Mesh Ball(int around, int rings)
        {
            var v = new System.Collections.Generic.List<Vector3>();
            var t = new System.Collections.Generic.List<int>();
            for (int r = 0; r <= rings; r++)
                for (int a = 0; a <= around; a++)
                {
                    float th = math.PI * r / rings, ph = 2f * math.PI * a / around;
                    v.Add(0.5f * new Vector3(math.sin(th) * math.cos(ph), math.cos(th), math.sin(th) * math.sin(ph)));
                }
            for (int r = 0; r < rings; r++)
                for (int a = 0; a < around; a++)
                {
                    int i = r * (around + 1) + a, j = i + around + 1;
                    t.Add(i); t.Add(i + 1); t.Add(j);
                    t.Add(i + 1); t.Add(j + 1); t.Add(j);
                }
            var m = new Mesh { name = "Rudolph nose" };
            m.SetVertices(v); m.SetTriangles(t, 0); m.RecalculateNormals(); m.RecalculateBounds();
            return m;
        }

        void LateUpdate()
        {
            if (Actor == null) return;
            float dt = Time.deltaTime;
            float y = GroundHeight != null ? GroundHeight(Actor.Pos) : 0f;
            transform.position = new Vector3(Actor.Pos.x, y, Actor.Pos.y);
            // Turn towards the heading over a fraction of a second rather than snapping (a dead body slews with the sim).
            float d = math.atan2(math.sin(Actor.Heading - yaw), math.cos(Actor.Heading - yaw));
            yaw += Actor.Dead ? d : d * math.saturate(dt * (Actor.Spec.Kind == ActorKind.Muskox ? 3f : 6f));
            var heading = Quaternion.Euler(0f, yaw * Mathf.Rad2Deg, 0f);
            // A body lies flat on the slope (the ground's normal from four heights a metre round it); the living stand upright.
            if (Actor.Dead && GroundHeight != null)
            {
                float2 p = Actor.Pos;
                float dx = GroundHeight(p + new float2(1f, 0f)) - GroundHeight(p - new float2(1f, 0f));
                float dz = GroundHeight(p + new float2(0f, 1f)) - GroundHeight(p - new float2(0f, 1f));
                var normal = new Vector3(-dx, 2f, -dz).normalized;
                heading = Quaternion.FromToRotation(Vector3.up, normal) * heading;
            }
            transform.rotation = heading;
            if (Actor.Spec.Shy && !Throttle()) return;
            Detail(math.distance(Actor.CarPos, Actor.Pos));
            // Watch the car while it is near (the head turns, the body does not).
            float2 toCar = Actor.CarPos - Actor.Pos;
            float look = 0f;
            if (!Actor.Dead && math.lengthsq(toCar) < 150f * 150f && math.lengthsq(toCar) > 1f)
            {
                look = math.atan2(toCar.x, toCar.y) - yaw;
                look = math.atan2(math.sin(look), math.cos(look));
                if (math.abs(look) > 2f) look = 0f;   // behind it: no owl necks
            }
            ApplyPose(gait.Step(dt, Actor.Speed, Actor.Height, Actor.LeapPhase, look, Actor.Grazing, Actor.FallPhase, Actor.FallSide, Actor.LiePhase));
        }

        /// <summary>
        /// The mesh for the distance; the finer ones are built ahead, one in ten frames over all animals (a few ms each), so an animal
        /// coming near does not wait for its near mesh.
        /// </summary>
        void Detail(float d)
        {
            var kind = Actor.Spec.Kind;
            int finest = Lite ? 1 : 0;
            if (warmed < 2 - finest && Time.frameCount - lastBuilt > 10) { warmed++; MeshFor(kind, bull, winter, antlers, 2 - warmed); }
            int want = math.max(LodAt(d, Lite, lod), 2 - warmed);
            if (want == lod) return;
            lod = want;
            skin.sharedMesh = MeshFor(kind, bull, winter, antlers, lod);
        }

        /// <summary>For the name on a click (AnimalNames): whether it is drawn, and the middle of its body.</summary>
        public bool Drawn => skin != null && skin.enabled;
        public float3 Middle => (float3)transform.position + new float3(0f, Actor.Spec.Radius + Actor.Height, 0f);

        /// <summary>For the editor's pictures: the mesh of one level, whatever the distance.</summary>
        public void ShowLod(int level) { warmed = 2; lod = level; skin.sharedMesh = MeshFor(Actor.Spec.Kind, bull, winter, antlers, level); }

        /// <summary>A small animal's renderer and shadow by its distance from the car; false: too far to be seen, nothing to pose.</summary>
        bool Throttle()
        {
            float d = math.distance(Actor.CarPos, Actor.Pos);
            skin.enabled = InReach(Actor.Spec, d, Lite);
            skin.shadowCastingMode = !Lite || d < LiteShadowM ? ShadowCastingMode.On : ShadowCastingMode.Off;
            return skin.enabled;
        }

        /// <summary>Whether an animal <paramref name="d"/> m from the car is drawn. Pure, for tests.</summary>
        public static bool InReach(ActorSpec spec, float d, bool lite) => d < spec.DrawM * (lite ? 0.6f : 1f);

        /// <summary>Sets the bones to a pose (also the editor's preview, Editor/PreviewMoose).</summary>
        public void ApplyPose(in AnimalPose p)
        {
            body.localPosition = (Vector3)(rig.BodyPivot + new float3(0f, p.Lift, 0f));
            body.localRotation = AnimalRig.BodyRotation(p);
            neck.localRotation = AnimalRig.NeckRotation(p);
            head.localRotation = AnimalRig.HeadRotation(p);
            for (int leg = 0; leg < 4; leg++)
            {
                upper[leg].localPosition = (Vector3)(rig.HipAt(p, leg) - rig.BodyPivot);
                upper[leg].localRotation = quaternion.RotateX(p.Hip[leg]);
                lower[leg].localRotation = quaternion.RotateX(p.Knee[leg]);
            }
            ears[0].localRotation = quaternion.RotateY(-p.Ear.x);   // the tip swings back
            ears[1].localRotation = quaternion.RotateY(p.Ear.y);
        }
    }
}
