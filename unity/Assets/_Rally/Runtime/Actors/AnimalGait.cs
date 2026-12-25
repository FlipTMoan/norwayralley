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
            public float Sway;        // body roll at a walk (rad): the bear's rolling shuffle
        }

        public static readonly Style MooseStyle = new Style
        {
            WalkStride = 1.9f, TrotFrom = 2.5f, TrotStride = 3.0f, GallopFrom = 99f, GallopStride = 4f,
            WalkAmp = 0.3f, TrotAmp = 0.42f, GallopAmp = 0.5f, WalkFold = 0.9f, TrotFold = 1.2f, GallopFold = 1.3f,
            Carriage = 0.08f,
        };

        public static readonly Style MuskoxStyle = new Style
        {
            WalkStride = 1.0f, TrotFrom = 1.7f, TrotStride = 1.5f, GallopFrom = 3.2f, GallopStride = 2.3f,
            WalkAmp = 0.3f, TrotAmp = 0.4f, GallopAmp = 0.55f, WalkFold = 0.8f, TrotFold = 1.0f, GallopFold = 1.2f,
            Carriage = 0.05f,
        };

        public static readonly Style ReindeerStyle = new Style
        {
            WalkStride = 1.25f, TrotFrom = 1.8f, TrotStride = 1.8f, GallopFrom = 4.5f, GallopStride = 2.8f,
            WalkAmp = 0.3f, TrotAmp = 0.4f, GallopAmp = 0.55f, WalkFold = 0.9f, TrotFold = 1.1f, GallopFold = 1.3f,
            Carriage = 0.1f,
        };

        /// <summary>A slow, shuffling walk: short strides, low swing, the head low and the body rolling from side to side.</summary>
        public static readonly Style BearStyle = new Style
        {
            WalkStride = 0.95f, TrotFrom = 2.2f, TrotStride = 1.5f, GallopFrom = 3.5f, GallopStride = 2.4f,
            WalkAmp = 0.24f, TrotAmp = 0.35f, GallopAmp = 0.55f, WalkFold = 0.7f, TrotFold = 0.9f, GallopFold = 1.2f,
            Carriage = 0.14f, Sway = 0.05f,
        };

        /// <summary>The wolf's travelling gait is the trot (from 1.6 m/s): long, level, tireless.</summary>
        public static readonly Style WolfStyle = new Style
        {
            WalkStride = 0.85f, TrotFrom = 1.6f, TrotStride = 1.7f, GallopFrom = 5.5f, GallopStride = 2.8f,
            WalkAmp = 0.3f, TrotAmp = 0.42f, GallopAmp = 0.6f, WalkFold = 0.9f, TrotFold = 1.1f, GallopFold = 1.3f,
            Carriage = 0.06f,
        };

        /// <summary>Roe deer: a light, high-stepping walk; bounds in leaps when it runs (from the 2026-12-17 mammals clone).</summary>
        public static readonly Style RoeDeerStyle = new Style
        {
            WalkStride = 0.8f, TrotFrom = 1.6f, TrotStride = 1.3f, GallopFrom = 4f, GallopStride = 2.2f,
            WalkAmp = 0.3f, TrotAmp = 0.42f, GallopAmp = 0.55f, WalkFold = 1.0f, TrotFold = 1.2f, GallopFold = 1.3f,
            Carriage = 0.04f,
        };

        /// <summary>Red deer: a long, easy stride; gallops with the head up (from the 2026-12-17 mammals clone).</summary>
        public static readonly Style RedDeerStyle = new Style
        {
            WalkStride = 1.3f, TrotFrom = 2.0f, TrotStride = 2.0f, GallopFrom = 4.5f, GallopStride = 3.0f,
            WalkAmp = 0.3f, TrotAmp = 0.42f, GallopAmp = 0.55f, WalkFold = 0.9f, TrotFold = 1.1f, GallopFold = 1.3f,
            Carriage = 0.05f,
        };

        /// <summary>Sheep: short quick steps, the head carried low and forward, a stiff little canter when chased.</summary>
        public static readonly Style SheepStyle = new Style
        {
            WalkStride = 0.7f, TrotFrom = 1.3f, TrotStride = 1.1f, GallopFrom = 2.8f, GallopStride = 1.6f,
            WalkAmp = 0.3f, TrotAmp = 0.4f, GallopAmp = 0.55f, WalkFold = 0.8f, TrotFold = 1.0f, GallopFold = 1.2f,
            Carriage = 0.12f,
        };

        /// <summary>Lynx: a slow, soft prowl with the head low, long bounds when it runs.</summary>
        public static readonly Style LynxStyle = new Style
        {
            WalkStride = 0.75f, TrotFrom = 1.8f, TrotStride = 1.3f, GallopFrom = 4f, GallopStride = 2.4f,
            WalkAmp = 0.28f, TrotAmp = 0.4f, GallopAmp = 0.6f, WalkFold = 0.9f, TrotFold = 1.1f, GallopFold = 1.3f,
            Carriage = 0.1f,
        };

        /// <summary>Red fox: trots (from 1.2 m/s) in a light, straight line; gallops low when it hurries.</summary>
        public static readonly Style FoxStyle = new Style
        {
            WalkStride = 0.5f, TrotFrom = 1.2f, TrotStride = 1.0f, GallopFrom = 4.5f, GallopStride = 1.6f,
            WalkAmp = 0.3f, TrotAmp = 0.42f, GallopAmp = 0.6f, WalkFold = 0.9f, TrotFold = 1.1f, GallopFold = 1.3f,
            Carriage = 0.06f,
        };

        /// <summary>Cattle: a slow, heavy walk with the head nodding; a clumsy trot (2026-12-25).</summary>
        public static readonly Style CowStyle = new Style
        {
            WalkStride = 1.35f, TrotFrom = 1.9f, TrotStride = 1.9f, GallopFrom = 4f, GallopStride = 2.8f,
            WalkAmp = 0.28f, TrotAmp = 0.38f, GallopAmp = 0.5f, WalkFold = 0.75f, TrotFold = 0.95f, GallopFold = 1.2f,
            Carriage = 0.08f, Sway = 0.02f,
        };

        /// <summary>A horse: a long, even walk, the head nodding.</summary>
        public static readonly Style HorseStyle = new Style
        {
            WalkStride = 1.7f, TrotFrom = 2.3f, TrotStride = 2.6f, GallopFrom = 5f, GallopStride = 4f,
            WalkAmp = 0.3f, TrotAmp = 0.42f, GallopAmp = 0.55f, WalkFold = 0.95f, TrotFold = 1.2f, GallopFold = 1.3f,
            Carriage = 0.22f,
        };

        static readonly float4 WalkOffset = new float4(0.25f, 0.75f, 0f, 0.5f);      // LF RF LH RH
        static readonly float4 TrotOffset = new float4(0f, 0.5f, 0.5f, 0f);          // LF with RH, RF with LH
        static readonly float4 GallopOffset = new float4(0.55f, 0.65f, 0.05f, 0.15f); // hinds, then fores
        static readonly float4 KneeSign = new float4(1f, 1f, -1f, -1f);              // the knee folds the foot back, the hock forward
        // Lying on the belly: the upper legs forward under the body, the lower legs folded back under them (fores and hinds alike).
        static readonly float4 LieHip = new float4(-1.25f, -1.05f, -1.35f, -1.35f), LieKnee = new float4(2.75f, 2.6f, 2.85f, 2.85f);

        readonly AnimalRig rig;
        readonly Style style;
        public float Cycle;   // 0..1 through the stride
        float time, earTimer, earFlick;
        int earSide;
        uint rand;
        AnimalPose pose;
        float4 limp;
        bool started, wasGallop, wasTrot;
        float settle;               // s in the present gait
        readonly bool[] stands = new bool[4];
        readonly float2 graze0;     // neck and head pitch with the muzzle in the grass

        public AnimalGait(AnimalRig rig, Style style, uint seed = 1)
        {
            this.rig = rig; this.style = style;
            rand = seed == 0 ? 0x9E3779B9u : seed;
            earTimer = 1f + 4f * Next();
            graze0 = Grazing(rig);
        }

        public static AnimalGait For(ActorKind kind, uint seed = 1) => new AnimalGait(AnimalRig.For(kind), kind switch
        {
            ActorKind.Muskox => MuskoxStyle, ActorKind.Reindeer => ReindeerStyle, ActorKind.Bear => BearStyle, ActorKind.Wolf => WolfStyle,
            ActorKind.RoeDeer => RoeDeerStyle, ActorKind.RedDeer => RedDeerStyle,
            ActorKind.Sheep => SheepStyle, ActorKind.Lynx => LynxStyle, ActorKind.Fox => FoxStyle, _ => MooseStyle,
        }, seed);

        /// <summary>The neck's and the head's pitch that bring the muzzle down to the grass with the face steep: the neck as far as it must and can.</summary>
        static float2 Grazing(AnimalRig rig)
        {
            float3 face = rig.Muzzle - rig.HeadPivot, neck = rig.HeadPivot - rig.NeckPivot;
            float len = math.length(face), steep = 1.2f, facing = math.atan2(-face.y, face.z), a = 0f;
            for (; a < rig.MaxGraze; a += 0.02f)
                if (rig.NeckPivot.y + math.mul(quaternion.RotateX(a), neck).y - len * math.sin(steep) < 0.05f) break;
            return new float2(a, steep - facing - a);
        }

        float Next() { rand ^= rand << 13; rand ^= rand >> 17; rand ^= rand << 5; return (rand & 0xFFFFFF) / 16777216f; }

        /// <param name="lookYaw">rad from the body's heading towards what it watches (the car); 0 = nothing</param>
        /// <param name="graze">head down in the grass (standing only)</param>
        /// <param name="fall">0..1 through the fall onto its side when dead, −1 alive</param>
        /// <param name="fallSide">+1 falls onto its left side, −1 its right</param>
        /// <param name="lie">1 lying on its belly with the legs folded (a sheep resting on the road), 0 standing; between: getting up</param>
        public AnimalPose Step(float dt, float speed, float height, float leapPhase, float lookYaw = 0f, bool graze = false, float fall = -1f, float fallSide = 1f, float lie = 0f)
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
                target.NeckYaw = -fallSide * 0.2f * e;                                   // on its side the head sinks to the ground
                target.HeadYaw = -fallSide * 0.12f * e;
                target.Ear = new float2(0.35f, 0.35f);
            }
            else if (leapPhase >= 0f)
            {
                float arc = math.sin(math.PI * leapPhase);
                target.Hip = new float4(-0.25f - 0.3f * arc, -0.25f - 0.3f * arc, 0.25f + 0.35f * arc, 0.25f + 0.35f * arc);
                target.Knee = new float4(1.4f * arc, 1.4f * arc, -0.9f * arc, -0.9f * arc);
                target.Pitch = -0.1f * math.sin(2f * math.PI * leapPhase);   // nose up rising, down falling
                target.NeckPitch = -0.12f; target.HeadPitch = 0.1f;
                target.Ear = new float2(0.5f, 0.5f);                          // laid back
            }
            else if (speed > 0.05f)
            {
                bool gallop = speed >= style.GallopFrom, trot = !gallop && speed >= style.TrotFrom;
                float amp = gallop ? style.GallopAmp : trot ? style.TrotAmp : style.WalkAmp;
                float fold = gallop ? style.GallopFold : trot ? style.TrotFold : style.WalkFold;
                float down = gallop ? 0.3f : trot ? 0.46f : 0.62f;                 // the share of the stride a foot stands
                float leg0 = rig.HipPivot[0].y, reach = 2f * leg0 * math.sin(amp + 0.1f);
                // A foot on the ground goes back exactly as fast as the animal goes forward: the stride is no longer than the legs can stand it.
                float stride = gallop ? style.GallopStride : math.min(trot ? style.TrotStride : style.WalkStride, reach / down);
                if (gallop != wasGallop || trot != wasTrot) { settle = 0f; wasGallop = gallop; wasTrot = trot; }
                settle += dt;
                Cycle = math.frac(Cycle + speed * dt / stride);
                float4 offset = gallop ? GallopOffset : trot ? TrotOffset : WalkOffset;
                float sweep = math.min(stride * down, reach);
                for (int leg = 0; leg < 4; leg++)
                {
                    float t = math.frac(Cycle + offset[leg]), z, bend = 0f;
                    if (t < down) z = sweep * (0.5f - t / down);
                    else
                    {
                        float u = (t - down) / (1f - down);
                        z = sweep * (u - math.sin(2f * math.PI * u) / (2f * math.PI) - 0.5f);
                        bend = math.sin(math.PI * math.pow(u, 0.8f));
                    }
                    target.Hip[leg] = -math.asin(math.clamp(z / rig.HipPivot[leg].y, -0.9f, 0.9f)) - (leg < 2 ? 0.25f : 0.12f) * fold * bend;
                    target.Knee[leg] = KneeSign[leg] * fold * bend * (leg < 2 ? 1f : 0.55f);
                    stands[leg] = t < down;
                }
                // The neck nods with the stride; the head stays level against it.
                float nod = gallop ? 0.12f * math.sin(2f * math.PI * Cycle) : trot ? 0.02f * math.sin(4f * math.PI * Cycle) : 0.07f * math.sin(4f * math.PI * Cycle);
                target.NeckPitch = style.Carriage + nod;
                target.HeadPitch = -0.75f * nod - 0.4f * style.Carriage;
                if (gallop) target.Pitch = 0.08f * math.sin(2f * math.PI * Cycle + 1f);
                else if (!trot) target.Roll = style.Sway * math.sin(2f * math.PI * Cycle);
                if (!gallop) { float look = 0.6f * math.clamp(lookYaw, -1f, 1f) * (trot ? 0.3f : 1f); target.NeckYaw = 0.5f * look; target.HeadYaw = 0.5f * look; }
                target.Ear = gallop ? new float2(0.4f, 0.4f) : Flick();
            }
            else
            {
                if (graze)
                {
                    // The neck lowered and the face hanging from it, muzzle in the grass, now and then a step of the head to the side.
                    target.NeckPitch = graze0.x + 0.03f * math.sin(time * 0.8f);
                    target.HeadPitch = graze0.y + 0.06f * math.sin(time * 2.1f);
                    target.Pitch = 0.05f;
                    target.NeckYaw = 0.18f * math.sin(time * 0.3f);
                }
                else
                {
                    target.NeckPitch = -0.02f + 0.03f * math.sin(time * 0.9f);
                    float look = lookYaw != 0f ? math.clamp(lookYaw, -1.1f, 1.1f) : 0.35f * math.sin(time * 0.45f);
                    target.NeckYaw = 0.5f * look; target.HeadYaw = 0.5f * look;                        // the bend shared between neck and head
                    target.HeadPitch = 0.04f * math.sin(time * 0.6f);
                }
                target.Ear = Flick();
                if (lie > 0f)
                {
                    // Lying down: legs folded under, the head up (chewing the cud, watching); getting up unfolds them.
                    target.Hip = math.lerp(target.Hip, LieHip, lie);
                    target.Knee = math.lerp(target.Knee, LieKnee, lie);
                    target.NeckPitch = math.lerp(target.NeckPitch, -0.1f, lie);
                }
            }
            if (!started) { pose = target; started = true; }
            else
            {
                bool strides = fall < 0f && leapPhase < 0f && speed > 0.05f;
                if (!strides) settle = 0f;
                float k = settle > 0.35f ? 1f : 1f - math.exp(-dt * 14f), kh = 1f - math.exp(-dt * 4f);   // eased into a new gait, then exact; the head turns slower than the legs move
                pose.Hip = math.lerp(pose.Hip, target.Hip, k);
                pose.Knee = math.lerp(pose.Knee, target.Knee, k);
                pose.Pitch = math.lerp(pose.Pitch, target.Pitch, k);
                float kn = strides ? 1f - math.exp(-dt * 12f) : kh;
                pose.NeckPitch = math.lerp(pose.NeckPitch, target.NeckPitch, kn);
                pose.HeadPitch = math.lerp(pose.HeadPitch, target.HeadPitch, kn);
                pose.NeckYaw = math.lerp(pose.NeckYaw, target.NeckYaw, kh);
                pose.HeadYaw = math.lerp(pose.HeadYaw, target.HeadYaw, kh);
                pose.Ear = math.lerp(pose.Ear, target.Ear, 1f - math.exp(-dt * 25f));
            }
            pose.Roll = target.Roll;   // follows the fall exactly: the lift below depends on it
            pose.Lift = 0f; pose.Drop = 0f;
            float lowest = float.MaxValue;
            float4 y = default;
            for (int leg = 0; leg < 4; leg++) { y[leg] = rig.Foot(pose, leg).y; lowest = math.min(lowest, y[leg]); }
            pose.Lift = height - lowest;
            // A standing foot at the ends of its step would hang over the ground: the shoulder blade and the pelvis swing it down.
            if (fall < 0f && leapPhase < 0f && lie <= 0f)
                for (int leg = 0; leg < 4; leg++)
                    if (speed <= 0.05f || stands[leg]) pose.Drop[leg] = math.min(y[leg] - lowest, 0.09f * rig.HipPivot[leg].y) / math.max(0.6f, math.cos(pose.Hip[leg]));
            // Rolled over, the flank meets the ground before the hooves would: the body rests on it.
            if (fall >= 0f) pose.Lift = math.max(pose.Lift, height + (rig.SideRest - rig.BodyPivot.y) * math.abs(math.sin(pose.Roll)));
            // Lying on its belly: the body down on the ground (the folded legs under it), rising as it gets up.
            else if (lie > 0f && leapPhase < 0f && speed <= 0.05f) pose.Lift = math.lerp(pose.Lift, height + rig.LieHeight - rig.BodyPivot.y, math.smoothstep(0f, 1f, lie));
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
