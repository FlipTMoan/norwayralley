using Unity.Mathematics;

namespace Rally.Actors
{
    /// <summary>
    /// Procedural animation for the four-legged actors. Walk: lateral sequence (hind, fore on the same side, then the other
    /// side), with the head nodding twice a stride. Trot: diagonal pairs. Gallop (muskox, on the ground): a rotary gallop
    /// with the body rocking. Leap (moose bounds): stretched at take-off and landing, legs folded in the air, from
    /// <see cref="CrossingActor.LeapPhase"/>. Standing: looks at the car (or around), flicks an ear now and then; a muskox
    /// grazes with its head down until it is alerted. Dead (<see cref="CrossingActor.FallPhase"/>): it rolls onto its side,
    /// faster as it goes, legs limp, the head sinking to the ground, the body resting on its flank. The stride advances with the distance covered so hooves do not skate,
    /// and the body is lifted by forward kinematics so the lowest hoof is on the ground (plus the leap height). Poses ease
    /// into each other. Pure C#: the view applies the pose.
    /// </summary>
    public sealed class AnimalGait
    {
        public struct Style
        {
            public float WalkStride, TrotFrom, TrotStride, GallopFrom, GallopStride;
            public float WalkAmp, TrotAmp, GallopAmp, WalkFold, TrotFold, GallopFold;
            public float Carriage;    // neck pitch when moving (positive: head lower)
            public float Graze;       // neck pitch with the muzzle in the grass
            public float Sway;        // body roll at a walk (rad): the bear's rolling shuffle
        }

        public static readonly Style MooseStyle = new Style
        {
            WalkStride = 1.9f, TrotFrom = 2.5f, TrotStride = 3.0f, GallopFrom = 99f, GallopStride = 4f,
            WalkAmp = 0.3f, TrotAmp = 0.42f, GallopAmp = 0.5f, WalkFold = 0.9f, TrotFold = 1.2f, GallopFold = 1.3f,
            Carriage = 0.08f, Graze = 0.6f,
        };

        public static readonly Style MuskoxStyle = new Style
        {
            WalkStride = 1.0f, TrotFrom = 1.7f, TrotStride = 1.5f, GallopFrom = 3.2f, GallopStride = 2.3f,
            WalkAmp = 0.3f, TrotAmp = 0.4f, GallopAmp = 0.55f, WalkFold = 0.8f, TrotFold = 1.0f, GallopFold = 1.2f,
            Carriage = 0.05f, Graze = 0.62f,
        };

        public static readonly Style ReindeerStyle = new Style
        {
            WalkStride = 1.25f, TrotFrom = 1.8f, TrotStride = 1.8f, GallopFrom = 4.5f, GallopStride = 2.8f,
            WalkAmp = 0.3f, TrotAmp = 0.4f, GallopAmp = 0.55f, WalkFold = 0.9f, TrotFold = 1.1f, GallopFold = 1.3f,
            Carriage = 0.1f, Graze = 0.75f,
        };

        /// <summary>A slow, shuffling walk: short strides, low swing, the head low and the body rolling from side to side.</summary>
        public static readonly Style BearStyle = new Style
        {
            WalkStride = 0.95f, TrotFrom = 2.2f, TrotStride = 1.5f, GallopFrom = 3.5f, GallopStride = 2.4f,
            WalkAmp = 0.24f, TrotAmp = 0.35f, GallopAmp = 0.55f, WalkFold = 0.7f, TrotFold = 0.9f, GallopFold = 1.2f,
            Carriage = 0.14f, Graze = 0.55f, Sway = 0.05f,
        };

        /// <summary>The wolf's travelling gait is the trot (from 1.6 m/s): long, level, tireless.</summary>
        public static readonly Style WolfStyle = new Style
        {
            WalkStride = 0.85f, TrotFrom = 1.6f, TrotStride = 1.7f, GallopFrom = 5.5f, GallopStride = 2.8f,
            WalkAmp = 0.3f, TrotAmp = 0.42f, GallopAmp = 0.6f, WalkFold = 0.9f, TrotFold = 1.1f, GallopFold = 1.3f,
            Carriage = 0.06f, Graze = 0.6f,
        };

        /// <summary>Roe deer: a light, high-stepping walk; bounds in leaps when it runs (from the 2026-12-17 mammals clone).</summary>
        public static readonly Style RoeDeerStyle = new Style
        {
            WalkStride = 0.8f, TrotFrom = 1.6f, TrotStride = 1.3f, GallopFrom = 4f, GallopStride = 2.2f,
            WalkAmp = 0.3f, TrotAmp = 0.42f, GallopAmp = 0.55f, WalkFold = 1.0f, TrotFold = 1.2f, GallopFold = 1.3f,
            Carriage = 0.04f, Graze = 0.85f,
        };

        /// <summary>Red deer: a long, easy stride; gallops with the head up (from the 2026-12-17 mammals clone).</summary>
        public static readonly Style RedDeerStyle = new Style
        {
            WalkStride = 1.3f, TrotFrom = 2.0f, TrotStride = 2.0f, GallopFrom = 4.5f, GallopStride = 3.0f,
            WalkAmp = 0.3f, TrotAmp = 0.42f, GallopAmp = 0.55f, WalkFold = 0.9f, TrotFold = 1.1f, GallopFold = 1.3f,
            Carriage = 0.05f, Graze = 0.75f,
        };

        static readonly float4 WalkOffset = new float4(0.25f, 0.75f, 0f, 0.5f);      // LF RF LH RH
        static readonly float4 TrotOffset = new float4(0f, 0.5f, 0.5f, 0f);          // LF with RH, RF with LH
        static readonly float4 GallopOffset = new float4(0.55f, 0.65f, 0.05f, 0.15f); // hinds, then fores
        static readonly float4 KneeSign = new float4(1f, 1f, -1f, -1f);              // the knee folds the foot back, the hock forward

        readonly AnimalRig rig;
        readonly Style style;
        public float Cycle;   // 0..1 through the stride
        float time, earTimer, earFlick;
        int earSide;
        uint rand;
        AnimalPose pose;
        float4 limp;
        bool started;

        public AnimalGait(AnimalRig rig, Style style, uint seed = 1)
        {
            this.rig = rig; this.style = style;
            rand = seed == 0 ? 0x9E3779B9u : seed;
            earTimer = 1f + 4f * Next();
        }

        public static AnimalGait For(ActorKind kind, uint seed = 1) => new AnimalGait(AnimalRig.For(kind), kind switch
        {
            ActorKind.Muskox => MuskoxStyle, ActorKind.Reindeer => ReindeerStyle, ActorKind.Bear => BearStyle, ActorKind.Wolf => WolfStyle,
            ActorKind.RoeDeer => RoeDeerStyle, ActorKind.RedDeer => RedDeerStyle, _ => MooseStyle,
        }, seed);

        float Next() { rand ^= rand << 13; rand ^= rand >> 17; rand ^= rand << 5; return (rand & 0xFFFFFF) / 16777216f; }

        /// <param name="lookYaw">rad from the body's heading towards what it watches (the car); 0 = nothing</param>
        /// <param name="graze">head down in the grass (standing only)</param>
        /// <param name="fall">0..1 through the fall onto its side when dead, −1 alive</param>
        /// <param name="fallSide">+1 falls onto its left side, −1 its right</param>
        public AnimalPose Step(float dt, float speed, float height, float leapPhase, float lookYaw = 0f, bool graze = false, float fall = -1f, float fallSide = 1f)
        {
            time += dt;
            var target = new AnimalPose();
            if (fall >= 0f)
            {
                if (limp.x == 0f) limp = new float4(Next(), Next(), Next(), Next()) - 0.5f;   // each body lies a little differently
                float e = fall * fall;
                target.Roll = fallSide * math.PI * 0.5f * e;
                target.Hip = new float4(-0.3f, -0.15f, 0.3f, 0.15f) + 0.3f * limp;      // fores forward, hinds back, splayed
                target.Knee = KneeSign * new float4(0.4f, 0.25f, 0.3f, 0.2f) * (1f + limp.wzyx);
                target.NeckPitch = -0.15f;                                               // the neck stretched out
                target.NeckYaw = -fallSide * 0.3f * e;                                   // on its side the head sinks to the ground
                target.Ear = new float2(0.35f, 0.35f);
            }
            else if (leapPhase >= 0f)
            {
                float arc = math.sin(math.PI * leapPhase);
                target.Hip = new float4(-0.25f - 0.3f * arc, -0.25f - 0.3f * arc, 0.25f + 0.35f * arc, 0.25f + 0.35f * arc);
                target.Knee = new float4(1.4f * arc, 1.4f * arc, -0.9f * arc, -0.9f * arc);
                target.Pitch = -0.1f * math.sin(2f * math.PI * leapPhase);   // nose up rising, down falling
                target.NeckPitch = -0.12f;
                target.Ear = new float2(0.5f, 0.5f);                          // laid back
            }
            else if (speed > 0.05f)
            {
                bool gallop = speed >= style.GallopFrom, trot = !gallop && speed >= style.TrotFrom;
                float stride = gallop ? style.GallopStride : trot ? style.TrotStride : style.WalkStride;
                Cycle = math.frac(Cycle + speed * dt / stride);
                float4 offset = gallop ? GallopOffset : trot ? TrotOffset : WalkOffset;
                float amp = gallop ? style.GallopAmp : trot ? style.TrotAmp : style.WalkAmp;
                float fold = gallop ? style.GallopFold : trot ? style.TrotFold : style.WalkFold;
                float4 phi = 2f * math.PI * (Cycle + offset);
                float4 swing = math.saturate((math.cos(phi) - 0.15f) / 0.85f);   // the foot travels forward: lift it
                target.Hip = -amp * math.sin(phi);
                target.Knee = KneeSign * fold * swing * swing;
                float nod = gallop ? 0.12f * math.sin(2f * math.PI * Cycle) : 0.05f * math.sin(4f * math.PI * Cycle);
                target.NeckPitch = style.Carriage + nod;
                if (gallop) target.Pitch = 0.07f * math.sin(2f * math.PI * Cycle + 1f);
                else if (!trot) target.Roll = style.Sway * math.sin(2f * math.PI * Cycle);
                if (!gallop) target.NeckYaw = 0.6f * math.clamp(lookYaw, -1f, 1f) * (trot ? 0.3f : 1f);
                target.Ear = gallop ? new float2(0.4f, 0.4f) : Flick();
            }
            else
            {
                if (graze)
                {
                    target.NeckPitch = style.Graze + 0.05f * math.sin(time * 0.8f);
                    target.NeckYaw = 0.15f * math.sin(time * 0.3f);
                }
                else
                {
                    target.NeckPitch = -0.02f + 0.03f * math.sin(time * 0.9f);
                    target.NeckYaw = lookYaw != 0f ? math.clamp(lookYaw, -1.1f, 1.1f) : 0.35f * math.sin(time * 0.45f);
                }
                target.Ear = Flick();
            }
            if (!started) { pose = target; started = true; }
            else
            {
                float k = 1f - math.exp(-dt * 14f), kh = 1f - math.exp(-dt * 4f);   // the head turns slower than the legs move
                pose.Hip = math.lerp(pose.Hip, target.Hip, k);
                pose.Knee = math.lerp(pose.Knee, target.Knee, k);
                pose.Pitch = math.lerp(pose.Pitch, target.Pitch, k);
                pose.NeckPitch = math.lerp(pose.NeckPitch, target.NeckPitch, kh);
                pose.NeckYaw = math.lerp(pose.NeckYaw, target.NeckYaw, kh);
                pose.Ear = math.lerp(pose.Ear, target.Ear, 1f - math.exp(-dt * 25f));
            }
            pose.Roll = target.Roll;   // follows the fall exactly: the lift below depends on it
            pose.Lift = 0f;
            float lowest = float.MaxValue;
            for (int leg = 0; leg < 4; leg++) lowest = math.min(lowest, rig.Foot(pose, leg).y);
            pose.Lift = height - lowest;
            // Rolled over, the flank meets the ground before the hooves would: the body rests on it.
            if (fall >= 0f) pose.Lift = math.max(pose.Lift, height + (rig.SideRest - rig.BodyPivot.y) * math.abs(math.sin(pose.Roll)));
            return pose;

            float2 Flick()
            {
                // Now and then one ear flicks back for a quarter of a second (flies).
                earTimer -= dt;
                if (earTimer <= 0f) { earFlick = 0.25f; earSide = Next() < 0.5f ? 0 : 1; earTimer = 2f + 5f * Next(); }
                if (earFlick <= 0f) return float2.zero;
                earFlick -= dt;
                return earSide == 0 ? new float2(0.7f, 0f) : new float2(0f, 0.7f);
            }
        }
    }
}
