using Unity.Mathematics;

namespace Rally.Actors
{
    /// <summary>
    /// The joint angles of an animal skeleton (<see cref="AnimalRig"/>) for one frame. Angles are rotations about the bone's
    /// x axis in Unity's sense (positive tips the body's nose down and swings a hanging leg's foot backwards); legs are
    /// ordered left front, right front, left hind, right hind; ears left, right (positive folds an ear back).
    /// </summary>
    public struct AnimalPose
    {
        public float Lift;       // m the body rides above its rest height (the leap height plus the gait's bob)
        public float Pitch;      // body
        public float Roll;       // body about its forward axis (positive lifts the right side: lying on its left side at +π/2)
        public float NeckPitch, NeckYaw;
        public float HeadPitch, HeadYaw;   // on the neck: a grazing head hangs from a lowered neck, a watching one turns further
        public float4 Hip, Knee;
        public float4 Drop;      // m a leg reaches out of the shoulder or hip along itself (the shoulder blade swings: a planted foot stays down at both ends of its step)
        public float2 Ear;
    }

    /// <summary>
    /// An animal's skeleton in model space (+z forward, y up, hooves at y = 0 standing): the pivots its mesh is skinned to
    /// and the forward kinematics the gait uses to keep the hooves on the ground. Bones: 0 body, 1 neck, 2..5 upper legs, 6..9 lower
    /// legs (LF, RF, LH, RH), 10..11 ears, 12 head (a child of the neck, 2026-12-23; the ears are its children). The hock stands higher
    /// than the knee and behind the hip, as on the animals; the foot stands under it.
    /// </summary>
    public sealed class AnimalRig
    {
        public const int Bones = 13, Head = 12;
        public readonly float3 BodyPivot, NeckPivot, HeadPivot, Muzzle;
        public readonly float3[] HipPivot, EarPivot;
        public readonly float KneeHeight, HockHeight;   // the front knee and the hock above the ground; the lower legs are this long
        public readonly float HockBack;     // the hock this far behind the hip joint
        public readonly float SideRest;     // the body bone's height lying on its side (half the body's width)
        public readonly float LieHeight;    // the body bone's height lying down on its belly, legs folded (sheep resting on the road)

        /// <summary>How far (rad) the neck can go down to the grass.</summary>
        public float MaxGraze = 1.75f;

        public AnimalRig(float3 body, float3 neck, float3 head, float3 fore, float3 hind, float knee, float hock, float hockBack, float3 ear, float3 muzzle, float sideRest, float lieHeight = 0f)
        {
            float3 M(float3 p) => new float3(-p.x, p.y, p.z);
            BodyPivot = body; NeckPivot = neck; HeadPivot = head; Muzzle = muzzle; HipPivot = new[] { M(fore), fore, M(hind), hind }; EarPivot = new[] { M(ear), ear };
            KneeHeight = knee; HockHeight = hock; HockBack = hockBack; SideRest = sideRest;
            LieHeight = lieHeight > 0f ? lieHeight : sideRest;
        }

        /// <summary>The body bone's rotation for a pose: pitch, then the roll about the forward axis.</summary>
        public static quaternion BodyRotation(in AnimalPose p) => math.mul(quaternion.RotateZ(p.Roll), quaternion.RotateX(p.Pitch));

        /// <summary>Moose: ~2.0 m at the withers, long legs (knees at 0.62 m, hocks at 0.74), a short deep body.</summary>
        public static readonly AnimalRig Moose = new AnimalRig(new float3(0f, 1.45f, 0f), new float3(0f, 1.66f, 0.84f), new float3(0f, 1.76f, 1.3f),
            new float3(0.17f, 1.2f, 0.52f), new float3(0.15f, 1.27f, -0.7f), 0.62f, 0.74f, 0.13f, new float3(0.09f, 1.86f, 1.32f), new float3(0f, 1.24f, 2.02f), 0.33f);

        /// <summary>Muskox: ~1.4 m at the shoulder (hair to ~1.5), short legs (knees at 0.34 m), the head carried low.</summary>
        public static readonly AnimalRig Muskox = new AnimalRig(new float3(0f, 0.95f, 0f), new float3(0f, 1.0f, 0.66f), new float3(0f, 0.95f, 0.92f),
            new float3(0.2f, 0.72f, 0.44f), new float3(0.2f, 0.75f, -0.56f), 0.34f, 0.4f, 0.08f, new float3(0.16f, 0.98f, 0.92f), new float3(0f, 0.52f, 1.26f), 0.42f);

        /// <summary>Reindeer: ~1.1 m at the shoulder, knees at 0.36 m, the neck carried forward and the head a little low.</summary>
        public static readonly AnimalRig Reindeer = new AnimalRig(new float3(0f, 0.86f, 0f), new float3(0f, 0.98f, 0.46f), new float3(0f, 1.1f, 0.76f),
            new float3(0.12f, 0.7f, 0.34f), new float3(0.11f, 0.74f, -0.44f), 0.34f, 0.42f, 0.09f, new float3(0.06f, 1.16f, 0.77f), new float3(0f, 0.93f, 1.09f), 0.25f);

        /// <summary>Brown bear: ~1 m at the shoulder hump, thick legs, the big head carried low; it walks on its whole soles (the heel, not a hock, at 0.24 m).</summary>
        public static readonly AnimalRig Bear = new AnimalRig(new float3(0f, 0.7f, 0f), new float3(0f, 0.76f, 0.52f), new float3(0f, 0.76f, 0.8f),
            new float3(0.18f, 0.6f, 0.4f), new float3(0.17f, 0.62f, -0.48f), 0.27f, 0.25f, 0.03f, new float3(0.12f, 0.88f, 0.82f), new float3(0f, 0.61f, 1.16f), 0.33f);

        /// <summary>Wolf: ~0.8 m at the shoulder, long slim legs (wrists at 0.2 m, hocks at 0.26), the head carried level.</summary>
        public static readonly AnimalRig Wolf = new AnimalRig(new float3(0f, 0.62f, 0f), new float3(0f, 0.68f, 0.36f), new float3(0f, 0.8f, 0.56f),
            new float3(0.08f, 0.5f, 0.3f), new float3(0.075f, 0.54f, -0.34f), 0.2f, 0.24f, 0.09f, new float3(0.05f, 0.87f, 0.575f), new float3(0f, 0.73f, 0.83f), 0.16f);

        /// <summary>Roe deer: ~0.7 m at the shoulder, slim on long thin legs (hocks at 0.33 m), the neck and head carried high.</summary>
        public static readonly AnimalRig RoeDeer = new AnimalRig(new float3(0f, 0.6f, 0f), new float3(0f, 0.66f, 0.26f), new float3(0f, 0.93f, 0.43f),
            new float3(0.06f, 0.47f, 0.23f), new float3(0.06f, 0.53f, -0.24f), 0.26f, 0.33f, 0.08f, new float3(0.035f, 0.97f, 0.42f), new float3(0f, 0.85f, 0.63f), 0.13f);

        /// <summary>Red deer: ~1.2 m at the shoulder, long legs (knees at 0.42 m, hocks at 0.52), the neck carried up.</summary>
        public static readonly AnimalRig RedDeer = new AnimalRig(new float3(0f, 1.0f, 0f), new float3(0f, 1.1f, 0.46f), new float3(0f, 1.52f, 0.76f),
            new float3(0.12f, 0.8f, 0.4f), new float3(0.11f, 0.87f, -0.46f), 0.42f, 0.52f, 0.12f, new float3(0.055f, 1.59f, 0.76f), new float3(0f, 1.36f, 1.12f), 0.23f);

        /// <summary>Sheep (Norwegian white): ~0.7 m at the withers in full wool, short legs (knees at 0.2 m), the head carried forward.</summary>
        public static readonly AnimalRig Sheep = new AnimalRig(new float3(0f, 0.55f, 0f), new float3(0f, 0.6f, 0.3f), new float3(0f, 0.77f, 0.46f),
            new float3(0.1f, 0.42f, 0.24f), new float3(0.1f, 0.44f, -0.28f), 0.2f, 0.24f, 0.05f, new float3(0.05f, 0.8f, 0.47f), new float3(0f, 0.66f, 0.7f), 0.24f, 0.235f);

        /// <summary>Lynx: ~0.6 m at the shoulder, long legs (the hind longer: the rump stands higher), big paws, the head level.</summary>
        public static readonly AnimalRig Lynx = new AnimalRig(new float3(0f, 0.48f, 0f), new float3(0f, 0.53f, 0.27f), new float3(0f, 0.61f, 0.41f),
            new float3(0.07f, 0.4f, 0.23f), new float3(0.075f, 0.46f, -0.25f), 0.16f, 0.2f, 0.08f, new float3(0.045f, 0.69f, 0.42f), new float3(0f, 0.575f, 0.555f), 0.12f);

        /// <summary>Red fox: ~0.4 m at the shoulder, slim legs (wrists at 0.1 m), the head level, the big brush behind.</summary>
        public static readonly AnimalRig Fox = new AnimalRig(new float3(0f, 0.32f, 0f), new float3(0f, 0.35f, 0.19f), new float3(0f, 0.43f, 0.3f),
            new float3(0.042f, 0.26f, 0.16f), new float3(0.042f, 0.28f, -0.18f), 0.1f, 0.125f, 0.05f, new float3(0.03f, 0.465f, 0.3f), new float3(0f, 0.4f, 0.45f), 0.08f);

        /// <summary>A cow (Norwegian Red): ~1.35 m at the withers, short legs (knees at 0.4 m), the head carried level with the back (2026-12-25, Livestock).</summary>
        public static readonly AnimalRig Cow = new AnimalRig(new float3(0f, 1.0f, 0f), new float3(0f, 0.98f, 0.42f), new float3(0f, 1.24f, 0.98f),
            new float3(0.17f, 0.82f, 0.46f), new float3(0.17f, 0.88f, -0.66f), 0.38f, 0.5f, 0.12f, new float3(0.1f, 1.315f, 0.99f), new float3(0f, 0.95f, 1.42f), 0.36f, 0.4f) { MaxGraze = 2.1f };

        /// <summary>A horse: ~1.5 m at the withers, long legs (knees at 0.46 m, hocks at 0.58), the neck carried up at 45°.</summary>
        public static readonly AnimalRig Horse = new AnimalRig(new float3(0f, 1.1f, 0f), new float3(0f, 1.15f, 0.36f), new float3(0f, 1.66f, 0.95f),
            new float3(0.15f, 0.94f, 0.44f), new float3(0.15f, 1.0f, -0.6f), 0.46f, 0.58f, 0.13f, new float3(0.05f, 1.76f, 0.97f), new float3(0f, 1.37f, 1.42f), 0.3f, 0.34f) { MaxGraze = 2.4f };

        public static AnimalRig For(ActorKind kind) => kind switch
        {
            ActorKind.Muskox => Muskox, ActorKind.Reindeer => Reindeer, ActorKind.Bear => Bear, ActorKind.Wolf => Wolf,
            ActorKind.RoeDeer => RoeDeer, ActorKind.RedDeer => RedDeer,
            ActorKind.Sheep => Sheep, ActorKind.Lynx => Lynx, ActorKind.Fox => Fox, _ => Moose,
        };

        public float3 KneePivot(int leg) => leg < 2 ? new float3(HipPivot[leg].x, KneeHeight, HipPivot[leg].z) : new float3(HipPivot[leg].x, HockHeight, HipPivot[leg].z - HockBack);

        /// <summary>Rest position of bone i (its pivot), for the bind poses.</summary>
        public float3 Pivot(int bone) => bone == 0 ? BodyPivot : bone == 1 ? NeckPivot : bone < 6 ? HipPivot[bone - 2] : bone < 10 ? KneePivot(bone - 6) : bone == Head ? HeadPivot : EarPivot[bone - 10];

        /// <summary>Rest position of bone i's parent (the model origin for the body).</summary>
        public float3 ParentPivot(int bone) => bone == 0 ? float3.zero : bone < 6 ? BodyPivot : bone < 10 ? HipPivot[bone - 6] : bone == Head ? NeckPivot : HeadPivot;

        /// <summary>Where a hoof is in model space for a pose: body, then upper leg, then lower leg, as the bone transforms nest.</summary>
        public float3 Foot(in AnimalPose p, int leg)
        {
            var body = BodyRotation(p);
            var upper = math.mul(body, quaternion.RotateX(p.Hip[leg]));
            var lower = math.mul(upper, quaternion.RotateX(p.Knee[leg]));
            float3 hip = BodyPivot + new float3(0f, p.Lift, 0f) + math.mul(body, HipAt(p, leg) - BodyPivot);
            float3 k = KneePivot(leg);
            return hip + math.mul(upper, k - HipPivot[leg]) + math.mul(lower, new float3(0f, -k.y, 0f));
        }

        /// <summary>The hip or shoulder joint in the body's space: reached out along the leg by <see cref="AnimalPose.Drop"/>.</summary>
        public float3 HipAt(in AnimalPose p, int leg) => HipPivot[leg] + math.mul(quaternion.RotateX(p.Hip[leg]), new float3(0f, -p.Drop[leg], 0f));

        public static quaternion NeckRotation(in AnimalPose p) => math.mul(quaternion.RotateY(p.NeckYaw), quaternion.RotateX(p.NeckPitch));
        public static quaternion HeadRotation(in AnimalPose p) => math.mul(quaternion.RotateY(p.HeadYaw), quaternion.RotateX(p.HeadPitch));

        /// <summary>A point of the head in model space for a pose, e.g. the muzzle, to check grazing.</summary>
        public float3 HeadPoint(in AnimalPose p, float3 rest)
        {
            var body = BodyRotation(p);
            var neck = math.mul(body, NeckRotation(p));
            float3 n = BodyPivot + new float3(0f, p.Lift, 0f) + math.mul(body, NeckPivot - BodyPivot);
            return n + math.mul(neck, HeadPivot - NeckPivot) + math.mul(math.mul(neck, HeadRotation(p)), rest - HeadPivot);
        }
    }
}
