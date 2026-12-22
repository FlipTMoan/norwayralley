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
        public float4 Hip, Knee;
        public float2 Ear;
    }

    /// <summary>
    /// An animal's skeleton in model space (+z forward, y up, hooves at y = 0 standing): the pivots its mesh is skinned to
    /// and the forward kinematics the gait uses to keep the hooves on the ground. Bones: 0 body, 1 neck and head,
    /// 2..5 upper legs, 6..9 lower legs (LF, RF, LH, RH), 10..11 ears (children of the neck).
    /// </summary>
    public sealed class AnimalRig
    {
        public const int Bones = 12;
        public readonly float3 BodyPivot, NeckPivot;
        public readonly float3[] HipPivot, EarPivot;
        public readonly float KneeHeight;   // knee (front) and hock (hind) above the ground; the lower leg is this long
        public readonly float SideRest;     // the body bone's height lying on its side (half the body's width)

        public AnimalRig(float3 body, float3 neck, float3[] hips, float knee, float3[] ears, float sideRest)
        {
            BodyPivot = body; NeckPivot = neck; HipPivot = hips; KneeHeight = knee; EarPivot = ears; SideRest = sideRest;
        }

        /// <summary>The body bone's rotation for a pose: pitch, then the roll about the forward axis.</summary>
        public static quaternion BodyRotation(in AnimalPose p) => math.mul(quaternion.RotateZ(p.Roll), quaternion.RotateX(p.Pitch));

        /// <summary>Moose: ~2.0 m at the withers, long legs (knees at 0.62 m), short deep body.</summary>
        public static readonly AnimalRig Moose = new AnimalRig(new float3(0f, 1.45f, 0f), new float3(0f, 1.66f, 0.84f),
            new[] { new float3(-0.19f, 1.2f, 0.56f), new float3(0.19f, 1.2f, 0.56f), new float3(-0.16f, 1.25f, -0.72f), new float3(0.16f, 1.25f, -0.72f) },
            0.62f, new[] { new float3(-0.09f, 1.8f, 1.44f), new float3(0.09f, 1.8f, 1.44f) }, 0.38f);

        /// <summary>Muskox: ~1.4 m at the shoulder (hair to ~1.5), short legs (knees at 0.36 m), head carried low.</summary>
        public static readonly AnimalRig Muskox = new AnimalRig(new float3(0f, 0.95f, 0f), new float3(0f, 1.0f, 0.66f),
            new[] { new float3(-0.2f, 0.72f, 0.46f), new float3(0.2f, 0.72f, 0.46f), new float3(-0.2f, 0.75f, -0.58f), new float3(0.2f, 0.75f, -0.58f) },
            0.36f, new[] { new float3(-0.14f, 1.0f, 0.98f), new float3(0.14f, 1.0f, 0.98f) }, 0.46f);

        /// <summary>Reindeer: ~1.1 m at the shoulder, knees at 0.36 m, the neck carried forward and the head a little low.</summary>
        public static readonly AnimalRig Reindeer = new AnimalRig(new float3(0f, 0.86f, 0f), new float3(0f, 0.98f, 0.48f),
            new[] { new float3(-0.12f, 0.72f, 0.36f), new float3(0.12f, 0.72f, 0.36f), new float3(-0.11f, 0.75f, -0.44f), new float3(0.11f, 0.75f, -0.44f) },
            0.36f, new[] { new float3(-0.065f, 1.13f, 0.79f), new float3(0.065f, 1.13f, 0.79f) }, 0.28f);

        /// <summary>Brown bear: ~1 m at the shoulder hump, short thick legs (knees at 0.3 m), the big head carried low.</summary>
        public static readonly AnimalRig Bear = new AnimalRig(new float3(0f, 0.7f, 0f), new float3(0f, 0.78f, 0.55f),
            new[] { new float3(-0.19f, 0.6f, 0.42f), new float3(0.19f, 0.6f, 0.42f), new float3(-0.18f, 0.62f, -0.5f), new float3(0.18f, 0.62f, -0.5f) },
            0.3f, new[] { new float3(-0.12f, 0.87f, 0.79f), new float3(0.12f, 0.87f, 0.79f) }, 0.36f);

        /// <summary>Wolf: ~0.8 m at the shoulder, long slim legs (knees at 0.24 m), the head carried level.</summary>
        public static readonly AnimalRig Wolf = new AnimalRig(new float3(0f, 0.62f, 0f), new float3(0f, 0.68f, 0.38f),
            new[] { new float3(-0.08f, 0.52f, 0.3f), new float3(0.08f, 0.52f, 0.3f), new float3(-0.075f, 0.55f, -0.36f), new float3(0.075f, 0.55f, -0.36f) },
            0.24f, new[] { new float3(-0.055f, 0.85f, 0.585f), new float3(0.055f, 0.85f, 0.585f) }, 0.17f);

        /// <summary>Roe deer: ~0.7 m at the shoulder, slim on long thin legs (hocks at 0.28 m), the neck and head carried high (from the 2026-12-17 mammals clone).</summary>
        public static readonly AnimalRig RoeDeer = new AnimalRig(new float3(0f, 0.6f, 0f), new float3(0f, 0.68f, 0.28f),
            new[] { new float3(-0.065f, 0.5f, 0.24f), new float3(0.065f, 0.5f, 0.24f), new float3(-0.065f, 0.53f, -0.27f), new float3(0.065f, 0.53f, -0.27f) },
            0.28f, new[] { new float3(-0.04f, 0.95f, 0.47f), new float3(0.04f, 0.95f, 0.47f) }, 0.14f);

        /// <summary>Red deer: ~1.2 m at the shoulder, long legs (knees at 0.45 m), the neck carried up (from the 2026-12-17 mammals clone).</summary>
        public static readonly AnimalRig RedDeer = new AnimalRig(new float3(0f, 1.0f, 0f), new float3(0f, 1.12f, 0.48f),
            new[] { new float3(-0.13f, 0.85f, 0.42f), new float3(0.13f, 0.85f, 0.42f), new float3(-0.12f, 0.88f, -0.5f), new float3(0.12f, 0.88f, -0.5f) },
            0.45f, new[] { new float3(-0.07f, 1.56f, 0.8f), new float3(0.07f, 1.56f, 0.8f) }, 0.26f);

        public static AnimalRig For(ActorKind kind) => kind switch
        {
            ActorKind.Muskox => Muskox, ActorKind.Reindeer => Reindeer, ActorKind.Bear => Bear, ActorKind.Wolf => Wolf,
            ActorKind.RoeDeer => RoeDeer, ActorKind.RedDeer => RedDeer, _ => Moose,
        };

        public float3 KneePivot(int leg) => new float3(HipPivot[leg].x, KneeHeight, HipPivot[leg].z);

        /// <summary>Rest position of bone i (its pivot), for the bind poses.</summary>
        public float3 Pivot(int bone) => bone == 0 ? BodyPivot : bone == 1 ? NeckPivot : bone < 6 ? HipPivot[bone - 2] : bone < 10 ? KneePivot(bone - 6) : EarPivot[bone - 10];

        /// <summary>Rest position of bone i's parent (the model origin for the body).</summary>
        public float3 ParentPivot(int bone) => bone == 0 ? float3.zero : bone < 6 ? BodyPivot : bone < 10 ? HipPivot[bone - 6] : NeckPivot;

        /// <summary>Where a hoof is in model space for a pose: body, then upper leg, then lower leg, as the bone transforms nest.</summary>
        public float3 Foot(in AnimalPose p, int leg)
        {
            var body = BodyRotation(p);
            var upper = math.mul(body, quaternion.RotateX(p.Hip[leg]));
            var lower = math.mul(upper, quaternion.RotateX(p.Knee[leg]));
            float3 hip = BodyPivot + new float3(0f, p.Lift, 0f) + math.mul(body, HipPivot[leg] - BodyPivot);
            float3 knee = hip + math.mul(upper, KneePivot(leg) - HipPivot[leg]);
            return knee + math.mul(lower, new float3(0f, -KneeHeight, 0f));
        }

        /// <summary>A point of the head (neck bone) in model space for a pose, e.g. the muzzle, to check grazing.</summary>
        public float3 HeadPoint(in AnimalPose p, float3 rest)
        {
            var body = BodyRotation(p);
            var neck = math.mul(body, math.mul(quaternion.RotateY(p.NeckYaw), quaternion.RotateX(p.NeckPitch)));
            float3 n = BodyPivot + new float3(0f, p.Lift, 0f) + math.mul(body, NeckPivot - BodyPivot);
            return n + math.mul(neck, rest - NeckPivot);
        }
    }
}
