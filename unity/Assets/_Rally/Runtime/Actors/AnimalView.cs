using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;

namespace Rally.Actors
{
    /// <summary>
    /// Shows one <see cref="CrossingActor"/> as its skinned animal (<see cref="MooseMesh"/> / <see cref="MuskoxMesh"/>, one
    /// mesh per species and sex, shared): stands it on the ground under its position, turns it to its direction of travel
    /// and poses its twelve bones every frame from <see cref="AnimalGait"/> (walk, trot, gallop, leap, standing, grazing,
    /// watching the car; dead on its side, lying flat on the slope). Rally/Fur material; casts shadows. One renderer and a dozen
    /// rotations per animal. Placed by world position: its parent (TileWorld.Root) moves at a FloatingOrigin rebase while the
    /// sim shifts <see cref="CrossingActor.Pos"/> itself.
    /// </summary>
    public sealed class AnimalView : MonoBehaviour
    {
        static readonly Mesh[] meshes = new Mesh[2 * System.Enum.GetValues(typeof(ActorKind)).Length];   // per kind (ActorKind order): cow, bull
        static Material material, noseMaterial, haloMaterial;
        static Mesh noseMesh, haloMesh;

        public CrossingActor Actor;
        public System.Func<float2, float> GroundHeight;
        AnimalRig rig;
        AnimalGait gait;
        Transform body, neck;
        readonly Transform[] upper = new Transform[4], lower = new Transform[4], ears = new Transform[2];
        float yaw;

        /// <summary>The shared mesh of a species and sex (built on first use).</summary>
        public static Mesh MeshFor(ActorKind kind, bool bull)
        {
            int i = (int)kind * 2 + (bull ? 1 : 0);
            if (meshes[i] == null) meshes[i] = kind switch
            {
                ActorKind.Muskox => MuskoxMesh.Build(bull), ActorKind.Reindeer => ReindeerMesh.Build(bull),
                ActorKind.Bear => BearMesh.Build(bull), ActorKind.Wolf => WolfMesh.Build(bull),
                ActorKind.RoeDeer => DeerMesh.BuildRoe(bull), ActorKind.RedDeer => DeerMesh.BuildRed(bull), _ => MooseMesh.Build(bull),
            };
            return meshes[i];
        }

        /// <summary>An animal for the actor under <paramref name="parent"/>, on <paramref name="layer"/>.</summary>
        public static AnimalView Create(CrossingActor actor, Transform parent, System.Func<float2, float> groundHeight, int layer)
        {
            if (material == null) material = new Material(Resources.Load<Shader>("Animals/Fur")) { name = "Fur" };
            var kind = actor.Spec.Kind;
            bool bull = actor.Plan.Bull;
            var go = new GameObject($"{kind} ({(bull ? "bull" : "cow")})") { layer = layer };
            go.transform.SetParent(parent, false);
            // Cows are smaller; a little size variation per animal.
            float size = (bull ? 1f : kind == ActorKind.RedDeer ? 0.88f : 0.92f) * (0.96f + 0.08f * math.frac(actor.Plan.S * 0.618f + actor.Plan.Member * 0.37f));
            go.transform.localScale = Vector3.one * size;
            var view = go.AddComponent<AnimalView>();
            view.Actor = actor;
            view.GroundHeight = groundHeight;
            view.yaw = actor.Heading;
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
            for (int leg = 0; leg < 4; leg++)
            {
                view.upper[leg] = Bone("Upper" + leg, 2 + leg, view.body);
                view.lower[leg] = Bone("Lower" + leg, 6 + leg, view.upper[leg]);
            }
            view.ears[0] = Bone("EarL", 10, view.neck);
            view.ears[1] = Bone("EarR", 11, view.neck);
            var smr = go.AddComponent<SkinnedMeshRenderer>();
            smr.sharedMesh = MeshFor(kind, bull);
            smr.sharedMaterial = material;
            smr.bones = bones;
            smr.rootBone = view.body;
            smr.quality = SkinQuality.Bone2;
            smr.shadowCastingMode = ShadowCastingMode.On;
            smr.localBounds = new Bounds(new Vector3(0f, 0.2f, 0.4f), new Vector3(3f, 5f, 4f));   // around the body bone, room for leaps
            if (actor.Plan.RedNose && kind == ActorKind.Reindeer) AddRedNose(view.neck, ReindeerMesh.Nose - view.rig.NeckPivot, layer);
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
            // Watch the car while it is near (the head turns, the body does not).
            float2 toCar = Actor.CarPos - Actor.Pos;
            float look = 0f;
            if (!Actor.Dead && math.lengthsq(toCar) < 150f * 150f && math.lengthsq(toCar) > 1f)
            {
                look = math.atan2(toCar.x, toCar.y) - yaw;
                look = math.atan2(math.sin(look), math.cos(look));
                if (math.abs(look) > 2f) look = 0f;   // behind it: no owl necks
            }
            ApplyPose(gait.Step(dt, Actor.Speed, Actor.Height, Actor.LeapPhase, look, Actor.Grazing, Actor.FallPhase, Actor.FallSide));
        }

        /// <summary>Sets the bones to a pose (also the editor's preview, Editor/PreviewMoose).</summary>
        public void ApplyPose(in AnimalPose p)
        {
            body.localPosition = (Vector3)(rig.BodyPivot + new float3(0f, p.Lift, 0f));
            body.localRotation = AnimalRig.BodyRotation(p);
            neck.localRotation = math.mul(quaternion.RotateY(p.NeckYaw), quaternion.RotateX(p.NeckPitch));
            for (int leg = 0; leg < 4; leg++)
            {
                upper[leg].localRotation = quaternion.RotateX(p.Hip[leg]);
                lower[leg].localRotation = quaternion.RotateX(p.Knee[leg]);
            }
            ears[0].localRotation = quaternion.RotateY(-p.Ear.x);   // the tip swings back
            ears[1].localRotation = quaternion.RotateY(p.Ear.y);
        }
    }
}
