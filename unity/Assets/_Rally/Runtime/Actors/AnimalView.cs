using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;

namespace Rally.Actors
{
    /// <summary>
    /// Shows one <see cref="CrossingActor"/> as its skinned animal (<see cref="MooseMesh"/> / <see cref="MuskoxMesh"/>, one
    /// mesh per species and sex, shared): stands it on the ground under its position, turns it to its direction of travel
    /// and poses its twelve bones every frame from <see cref="AnimalGait"/> (walk, trot, gallop, leap, standing, grazing,
    /// watching the car). Rally/Fur material; casts shadows. One renderer and a dozen rotations per animal.
    /// </summary>
    public sealed class AnimalView : MonoBehaviour
    {
        static readonly Mesh[] meshes = new Mesh[4];   // moose cow, moose bull, muskox cow, muskox bull
        static Material material;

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
            int i = (kind == ActorKind.Muskox ? 2 : 0) + (bull ? 1 : 0);
            if (meshes[i] == null) meshes[i] = kind == ActorKind.Muskox ? MuskoxMesh.Build(bull) : MooseMesh.Build(bull);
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
            float size = (bull ? 1f : 0.92f) * (0.96f + 0.08f * math.frac(actor.Plan.S * 0.618f + actor.Plan.Member * 0.37f));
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
            view.LateUpdate();
            return view;
        }

        void LateUpdate()
        {
            if (Actor == null) return;
            float dt = Time.deltaTime;
            float y = GroundHeight != null ? GroundHeight(Actor.Pos) : 0f;
            transform.localPosition = new Vector3(Actor.Pos.x, y, Actor.Pos.y);
            // Turn towards the heading over a fraction of a second rather than snapping.
            float d = math.atan2(math.sin(Actor.Heading - yaw), math.cos(Actor.Heading - yaw));
            yaw += d * math.saturate(dt * (Actor.Spec.Kind == ActorKind.Muskox ? 3f : 6f));
            transform.localRotation = Quaternion.Euler(0f, yaw * Mathf.Rad2Deg, 0f);
            // Watch the car while it is near (the head turns, the body does not).
            float2 toCar = Actor.CarPos - Actor.Pos;
            float look = 0f;
            if (math.lengthsq(toCar) < 150f * 150f && math.lengthsq(toCar) > 1f)
            {
                look = math.atan2(toCar.x, toCar.y) - yaw;
                look = math.atan2(math.sin(look), math.cos(look));
                if (math.abs(look) > 2f) look = 0f;   // behind it: no owl necks
            }
            ApplyPose(gait.Step(dt, Actor.Speed, Actor.Height, Actor.LeapPhase, look, Actor.Grazing));
        }

        /// <summary>Sets the bones to a pose (also the editor's preview, Editor/PreviewMoose).</summary>
        public void ApplyPose(in AnimalPose p)
        {
            body.localPosition = (Vector3)(rig.BodyPivot + new float3(0f, p.Lift, 0f));
            body.localRotation = quaternion.RotateX(p.Pitch);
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
