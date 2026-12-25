using System;
using System.Collections.Generic;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;

namespace Rally.Actors
{
    /// <summary>
    /// Shows one <see cref="RoadPerson"/>: the skinned person (<see cref="PersonMesh"/>) posed from the sim (<see cref="PersonPose"/>) and, for a cyclist, the
    /// bicycle with its turning wheels and cranks, on the ground the car drives on. Shared meshes per clothes and level of detail, one material. Nearer
    /// than <see cref="NearM"/> the fine mesh (never with <see cref="Lite"/>), shadows within <see cref="ShadowM"/>, drawn within <see cref="DrawM"/> of the camera: the
    /// shader dithers him in over the last metres (_PeopleDraw), so nobody pops up.
    /// </summary>
    public sealed class PersonView : MonoBehaviour
    {
        public const float NearM = 35f, ShadowM = 70f, LiteShadowM = 25f;
        /// <summary>The phone budget or a lower QUALITY step (GameController.People): coarse meshes, shadows close by only.</summary>
        public static bool Lite;
        public static float DrawM = 260f;
        static readonly int DrawId = Shader.PropertyToID("_PeopleDraw");
        static readonly Dictionary<int, Mesh> meshes = new Dictionary<int, Mesh>();
        static Material material;

        public RoadPerson Person;
        /// <summary>The person's own space (feet, facing +z): a tool goes under it.</summary>
        public Transform Body => skin.transform;
        /// <summary>Drawn at this distance (a tool follows it).</summary>
        public bool Shown => skin.enabled;
        /// <summary>EPSG:25833 → world x, z; the ground's height there for somebody on a road at a graded height.</summary>
        public Func<double2, float2> ToWorld;
        public Func<float2, float, float> Ground;
        PersonLook look;
        readonly Transform[] bones = new Transform[PersonMesh.Bones];
        Transform bike;
        readonly Transform[] bikeBones = new Transform[4];
        SkinnedMeshRenderer skin, bikeSkin;
        int lod = -1;
        float y = float.NaN, bikeY = float.NaN, pitch, lie;

        /// <summary>The range the shader fades people in at (GameController.People, when it changes).</summary>
        public static void SetDrawM(float m) { DrawM = m; Shader.SetGlobalFloat(DrawId, m); }

        static Mesh MeshOf(in PersonLook l, bool bicycle, int lod)
        {
            int key = (l.Key * 2 + (bicycle ? 1 : 0)) * 2 + lod;
            if (meshes.TryGetValue(key, out var m) && m != null) return m;
            m = bicycle ? PersonMesh.BuildBike(l.Bike, lod) : PersonMesh.Build(l, lod);
            m.UploadMeshData(true);
            return meshes[key] = m;
        }

        /// <summary>The range is a shader global: set before anybody is drawn.</summary>
        public static Material Mat => material != null ? material : material = new Material(Resources.Load<Shader>("People/People")) { name = "People" };

        public static PersonView Create(RoadPerson person, in PersonLook look, Transform parent, Func<double2, float2> toWorld, Func<float2, float, float> ground, int layer)
        {
            var go = new GameObject(person.Kind == PersonKind.Cyclist ? "Cyclist" : "Walker") { layer = layer };
            go.transform.SetParent(parent, false);
            var v = go.AddComponent<PersonView>();
            v.Person = person; v.look = look; v.ToWorld = toWorld; v.Ground = ground;
            var body = new GameObject("Person") { layer = layer }.transform;
            body.SetParent(go.transform, false);
            body.localScale = Vector3.one * SizeOf(look);
            v.skin = Rig(body, PersonMesh.Pivots, PersonMesh.Parents, v.bones, new Bounds(new Vector3(0f, 0f, 0f), new Vector3(2.4f, 2.8f, 2.4f)));
            if (person.Kind == PersonKind.Cyclist)
            {
                v.bike = new GameObject("Bicycle") { layer = layer }.transform;
                v.bike.SetParent(go.transform, false);
                v.bikeSkin = Rig(v.bike, PersonMesh.BikePivots, new[] { -1, 0, 0, 0 }, v.bikeBones, new Bounds(new Vector3(0f, 0.5f, 0f), new Vector3(1.6f, 2.2f, 2.4f)));
            }
            v.LateUpdate();
            return v;
        }

        public static SkinnedMeshRenderer Rig(Transform root, float3[] pivots, int[] parents, Transform[] bones, Bounds bounds)
        {
            for (int i = 0; i < pivots.Length; i++)
            {
                var t = new GameObject("Bone" + i).transform;
                t.SetParent(parents[i] < 0 ? root : bones[parents[i]], false);
                t.localPosition = (Vector3)(pivots[i] - (parents[i] < 0 ? float3.zero : pivots[parents[i]]));
                bones[i] = t;
            }
            var s = root.gameObject.AddComponent<SkinnedMeshRenderer>();
            s.sharedMaterial = Mat; s.bones = bones; s.rootBone = bones[0]; s.quality = SkinQuality.Bone2; s.localBounds = bounds;
            return s;
        }

        void LateUpdate()
        {
            if (Person == null) return;
            var p = Person;
            float2 at = ToWorld(p.Pos);
            var cam = Camera.main;
            float d = cam != null ? Vector3.Distance(cam.transform.position, new Vector3(at.x, float.IsNaN(y) ? cam.transform.position.y : y, at.y)) : 0f;
            bool show = d < DrawM;
            if (skin.enabled != show) { skin.enabled = show; if (bikeSkin != null) bikeSkin.enabled = show; }
            if (!show && !float.IsNaN(y)) return;
            Detail(d);
            float dt = Time.deltaTime, ground = Ground(at, p.Level);
            y = float.IsNaN(y) || math.abs(ground - y) > 1f ? ground : math.lerp(y, ground, math.saturate(12f * dt));
            var pose = PersonPose.Of(p);
            float yaw = p.Heading;
            bool riding = bike != null && p.OnFeet;
            var root = Quaternion.Euler(0f, yaw * Mathf.Rad2Deg, 0f);
            if (riding)
            {
                float2 f = new float2(math.sin(yaw), math.cos(yaw)) * 0.5f;
                pitch = math.lerp(pitch, math.atan(Ground(at - f, p.Level) - Ground(at + f, p.Level)), math.saturate(8f * dt));
                root *= Quaternion.Euler(pitch * Mathf.Rad2Deg, 0f, -pose.Lean * Mathf.Rad2Deg);
            }
            var body = skin.transform;
            body.SetPositionAndRotation(new Vector3(at.x, y + p.Height, at.y), root);
            Apply(bones, pose);
            if (bike == null) return;
            if (riding) bike.SetPositionAndRotation(body.position, root);
            else
            {
                // Off it: the bicycle slides out and lies on its side.
                float2 b = ToWorld(p.BikePos);
                float by = Ground(b, p.Level);
                bikeY = float.IsNaN(bikeY) ? y : math.lerp(bikeY, by, math.saturate(12f * dt));
                lie = math.min(1f, lie + dt / 0.6f);
                bike.SetPositionAndRotation(new Vector3(b.x, bikeY + 0.06f * lie, b.y), Quaternion.Euler(0f, p.BikeHeading * Mathf.Rad2Deg + 25f * lie, 82f * lie));
            }
            ApplyBike(bikeBones, pose);
        }

        void Detail(float d)
        {
            int want = Lite || d > NearM * (lod == 0 ? 1.1f : 1f) ? 1 : 0;
            if (want != lod)
            {
                lod = want;
                skin.sharedMesh = MeshOf(look, false, lod);
                if (bikeSkin != null) bikeSkin.sharedMesh = MeshOf(look, true, lod);
            }
            var shadow = d < (Lite ? LiteShadowM : ShadowM) ? ShadowCastingMode.On : ShadowCastingMode.Off;
            if (skin.shadowCastingMode == shadow) return;
            skin.shadowCastingMode = shadow;
            if (bikeSkin != null) bikeSkin.shadowCastingMode = shadow;
        }

        /// <summary>A walker's own height; a rider is drawn at one size, so the bicycle fits everybody.</summary>
        public static float SizeOf(in PersonLook l) => l.Cyclist ? 1f : l.Height / PersonMesh.Tall;

        /// <summary>The bones to a pose (also the editor's pictures).</summary>
        public static void Apply(Transform[] bones, in PersonPose p)
        {
            bones[0].localPosition = (Vector3)(PersonMesh.Pivots[0] + p.Lift);
            bones[0].localRotation = p.Body;
            bones[1].localRotation = p.Head;
            for (int s = 0; s < 2; s++)
            {
                bones[2 + s].localRotation = math.mul(quaternion.RotateZ(s == 0 ? -0.05f : 0.05f), quaternion.RotateX(p.Arm[s].x));
                bones[4 + s].localRotation = quaternion.RotateX(p.Arm[s].y);
                bones[6 + s].localRotation = quaternion.RotateX(p.Leg[s].x);
                bones[8 + s].localRotation = quaternion.RotateX(p.Leg[s].y);
            }
        }

        public static void ApplyBike(Transform[] bones, in PersonPose p)
        {
            bones[1].localRotation = bones[2].localRotation = quaternion.RotateX(p.Wheel);
            bones[3].localRotation = quaternion.RotateX(p.Crank);
        }
    }
}
