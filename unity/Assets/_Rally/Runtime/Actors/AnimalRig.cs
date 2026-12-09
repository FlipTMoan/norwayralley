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

        public AnimalRig(float3 body, float3 neck, float3[] hips, float knee, float3[] ears)
        {
            BodyPivot = body; NeckPivot = neck; HipPivot = hips; KneeHeight = knee; EarPivot = ears;
        }

        /// <summary>Moose: ~2.0 m at the withers, long legs (knees at 0.62 m), short deep body.</summary>
        public static readonly AnimalRig Moose = new AnimalRig(new float3(0f, 1.45f, 0f), new float3(0f, 1.66f, 0.84f),
            new[] { new float3(-0.19f, 1.2f, 0.56f), new float3(0.19f, 1.2f, 0.56f), new float3(-0.16f, 1.25f, -0.72f), new float3(0.16f, 1.25f, -0.72f) },
            0.62f, new[] { new float3(-0.09f, 1.8f, 1.44f), new float3(0.09f, 1.8f, 1.44f) });

        /// <summary>Muskox: ~1.4 m at the shoulder (hair to ~1.5), short legs (knees at 0.36 m), head carried low.</summary>
        public static readonly AnimalRig Muskox = new AnimalRig(new float3(0f, 0.95f, 0f), new float3(0f, 1.0f, 0.66f),
            new[] { new float3(-0.2f, 0.72f, 0.46f), new float3(0.2f, 0.72f, 0.46f), new float3(-0.2f, 0.75f, -0.58f), new float3(0.2f, 0.75f, -0.58f) },
            0.36f, new[] { new float3(-0.14f, 1.0f, 0.98f), new float3(0.14f, 1.0f, 0.98f) });

        public static AnimalRig For(ActorKind kind) => kind == ActorKind.Muskox ? Muskox : Moose;

        public float3 KneePivot(int leg) => new float3(HipPivot[leg].x, KneeHeight, HipPivot[leg].z);

        /// <summary>Rest position of bone i (its pivot), for the bind poses.</summary>
        public float3 Pivot(int bone) => bone == 0 ? BodyPivot : bone == 1 ? NeckPivot : bone < 6 ? HipPivot[bone - 2] : bone < 10 ? KneePivot(bone - 6) : EarPivot[bone - 10];

        /// <summary>Rest position of bone i's parent (the model origin for the body).</summary>
        public float3 ParentPivot(int bone) => bone == 0 ? float3.zero : bone < 6 ? BodyPivot : bone < 10 ? HipPivot[bone - 6] : NeckPivot;

        /// <summary>Where a hoof is in model space for a pose: body, then upper leg, then lower leg, as the bone transforms nest.</summary>
        public float3 Foot(in AnimalPose p, int leg)
        {
            var body = quaternion.RotateX(p.Pitch);
            var upper = math.mul(body, quaternion.RotateX(p.Hip[leg]));
            var lower = math.mul(upper, quaternion.RotateX(p.Knee[leg]));
            float3 hip = BodyPivot + new float3(0f, p.Lift, 0f) + math.mul(body, HipPivot[leg] - BodyPivot);
            float3 knee = hip + math.mul(upper, KneePivot(leg) - HipPivot[leg]);
            return knee + math.mul(lower, new float3(0f, -KneeHeight, 0f));
        }

        /// <summary>A point of the head (neck bone) in model space for a pose, e.g. the muzzle, to check grazing.</summary>
        public float3 HeadPoint(in AnimalPose p, float3 rest)
        {
            var body = quaternion.RotateX(p.Pitch);
            var neck = math.mul(body, math.mul(quaternion.RotateY(p.NeckYaw), quaternion.RotateX(p.NeckPitch)));
            float3 n = BodyPivot + new float3(0f, p.Lift, 0f) + math.mul(body, NeckPivot - BodyPivot);
            return n + math.mul(neck, rest - NeckPivot);
        }
    }
}
