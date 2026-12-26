using System.Collections.Generic;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;

namespace Rally.Actors
{
    /// <summary>
    /// One cow or horse of a pasture on the screen: the shared skinned mesh of its look (<see cref="CattleMesh"/>, <see cref="HorseMesh"/>; the same levels of
    /// detail as <see cref="AnimalView"/>), thirteen bones posed by <see cref="AnimalGait"/>. Pooled by <see cref="LivestockLayer"/>: it takes on another
    /// animal of another look without a new object. No Update of its own.
    /// </summary>
    public sealed class LivestockView
    {
        static readonly Dictionary<int, Mesh> meshes = new Dictionary<int, Mesh>();
        static Material material;
        static int lastBuilt;

        public readonly GameObject Go;
        readonly Transform body, neck, head;
        readonly Transform[] upper = new Transform[4], lower = new Transform[4], ears = new Transform[2];
        readonly SkinnedMeshRenderer skin;
        AnimalRig rig;
        AnimalGait gait;
        LivestockLook look;
        bool winter;
        int lod = -1;
        float yaw, tilt, watch, owed;
        static int made;
        readonly int number = made++;
        public bool Shown => Go.activeSelf;

        public static bool IsCow(LivestockLook look) => look <= LivestockLook.BeefCow;

        /// <summary>The shared mesh of a look and level (built on first use; the CPU copy stays, as the skin is computed there on WebGL 2).</summary>
        public static Mesh MeshFor(LivestockLook look, bool winter, int lod)
        {
            winter &= !IsCow(look);
            int key = ((int)look * 2 + (winter ? 1 : 0)) * 4 + lod;
            if (!meshes.TryGetValue(key, out var mesh) || mesh == null)
            {
                AnimalMesh.Painter paint;
                var m = IsCow(look) ? CattleMesh.Make(look, lod, out paint) : HorseMesh.Make(look, winter, lod, out paint);
                meshes[key] = mesh = m.Finish($"{look}{(winter ? " winter" : "")} LOD{lod}", RigOf(look), paint);
                lastBuilt = Time.frameCount;
            }
            return mesh;
        }

        /// <summary>Whether an animal of a look can appear now: its coarse mesh is there, or none was built in the last frames.</summary>
        public static bool CanTake(LivestockLook look, bool winter) => meshes.TryGetValue(((int)look * 2 + (winter && !IsCow(look) ? 1 : 0)) * 4 + 2, out var m) && m != null || Time.frameCount - lastBuilt >= 4;

        public static AnimalRig RigOf(LivestockLook look) => IsCow(look) ? AnimalRig.Cow : AnimalRig.Horse;

        public LivestockView(Transform parent, int layer)
        {
            if (material == null) material = new Material(Resources.Load<Shader>("Animals/Fur")) { name = "Livestock fur" };
            Go = new GameObject("Livestock") { layer = layer };
            Go.transform.SetParent(parent, false);
            var bones = new Transform[AnimalRig.Bones];
            Transform Bone(string name, int i, Transform under) { var t = new GameObject(name).transform; t.SetParent(under, false); bones[i] = t; return t; }
            body = Bone("Body", 0, Go.transform); neck = Bone("Neck", 1, body); head = Bone("Head", AnimalRig.Head, neck);
            for (int leg = 0; leg < 4; leg++) { upper[leg] = Bone("Upper" + leg, 2 + leg, body); lower[leg] = Bone("Lower" + leg, 6 + leg, upper[leg]); }
            ears[0] = Bone("EarL", 10, head); ears[1] = Bone("EarR", 11, head);
            skin = Go.AddComponent<SkinnedMeshRenderer>();
            skin.sharedMaterial = material; skin.bones = bones; skin.rootBone = body; skin.quality = SkinQuality.Bone2;
            skin.localBounds = new Bounds(new Vector3(0f, 0f, 0.2f), new Vector3(2.4f, 3f, 4f));
            Go.SetActive(false);
        }

        /// <summary>Takes on an animal.</summary>
        public void Take(LivestockLook look, bool winter, float size, float yaw, uint seed)
        {
            this.look = look; this.winter = winter; this.yaw = yaw; rig = RigOf(look); lod = 2; skin.sharedMesh = MeshFor(look, winter, 2); owed = 0f; watch = 0f;
            gait = new AnimalGait(rig, IsCow(look) ? AnimalGait.CowStyle : AnimalGait.HorseStyle, seed | 1u);
            Go.transform.localScale = Vector3.one * size;
            neck.localPosition = (Vector3)(rig.NeckPivot - rig.BodyPivot); head.localPosition = (Vector3)(rig.HeadPivot - rig.NeckPivot);
            for (int leg = 0; leg < 4; leg++) lower[leg].localPosition = (Vector3)(rig.KneePivot(leg) - rig.HipPivot[leg]);
            for (int e = 0; e < 2; e++) ears[e].localPosition = (Vector3)(rig.EarPivot[e] - rig.HeadPivot);
            Go.SetActive(true);
        }

        public void Drop() { if (Go.activeSelf) Go.SetActive(false); }
        public void Destroy() { if (Application.isPlaying) Object.Destroy(Go); else Object.DestroyImmediate(Go); }

        /// <summary>The middle of its body (the name on a click).</summary>
        public float3 Middle => (float3)Go.transform.position + new float3(0f, rig.BodyPivot.y * Go.transform.localScale.x, 0f);
        public float Yaw => yaw;

        /// <summary>
        /// Stands it on the ground and poses it. <paramref name="slope"/>: the ground's rise a metre along its heading; <paramref name="car"/>: the car's place when it is
        /// one to look at. Far animals are posed every third frame only.
        /// </summary>
        public void Step(float dt, float3 at, in HerdPose p, System.Func<float2, float> ground, float2 car, bool carPasses, float distance, bool lite, bool shadows, bool snap)
        {
            Detail(distance, lite, false);
            skin.shadowCastingMode = shadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
            float speed = math.length(p.Velocity);
            if (speed > 0.05f)
            {
                float d = math.atan2(p.Velocity.x, p.Velocity.y) - yaw; d = math.atan2(math.sin(d), math.cos(d));
                yaw += snap ? d : d * math.saturate(dt * 2.5f);
            }
            var forward = new float2(math.sin(yaw), math.cos(yaw)) * 0.6f;
            float rise = (ground(at.xz + forward) - ground(at.xz - forward)) / 1.2f;
            if (!(math.abs(rise) < 0.6f)) rise = 0f;
            tilt = snap ? rise : math.lerp(tilt, rise, math.saturate(dt * 4f));
            Go.transform.SetPositionAndRotation(at, Quaternion.Euler(-math.degrees(math.atan(tilt)), math.degrees(yaw), 0f));
            owed += dt;
            if (!snap && distance > 110f && (Time.frameCount + number) % 3 != 0) return;
            // A car passes: it lifts its head and looks for a few seconds after.
            watch = carPasses ? 2.5f : math.max(0f, watch - owed);
            float look = 0f;
            if (watch > 0f) { look = math.atan2(car.x - at.x, car.y - at.z) - yaw; look = math.atan2(math.sin(look), math.cos(look)); if (math.abs(look) > 2.2f) look = 0.01f; }
            Pose(gait.Step(owed, speed, 0f, -1f, look, p.Grazing && watch <= 0f, -1f, 1f, math.smoothstep(0f, 1f, p.Lying)));
            owed = 0f;
        }

        void Detail(float distance, bool lite, bool now)
        {
            int want = AnimalView.LodAt(distance, lite, lod);
            if (want == lod) return;
            // One new mesh in ten frames: a finer one that is not built yet waits, the coarser one shows.
            if (!now && Time.frameCount - lastBuilt < 10 && !meshes.ContainsKey(((int)look * 2 + (winter && !IsCow(look) ? 1 : 0)) * 4 + want)) return;
            lod = want; skin.sharedMesh = MeshFor(look, winter, lod);
        }

        void Pose(in AnimalPose p)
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
            ears[0].localRotation = quaternion.RotateY(-p.Ear.x);
            ears[1].localRotation = quaternion.RotateY(p.Ear.y);
        }
    }
}
