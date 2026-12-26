using Unity.Mathematics;

namespace Rally.Actors
{
    /// <summary>
    /// The bones of a person at a moment (<see cref="PersonMesh.Pivots"/>): the body's shift and turn, each other bone's turn in its parent. A pure
    /// function of the sim's state: walking (feet that swing as far as he goes), riding (feet on the pedals and hands on the grips by two-bone
    /// reaching), standing, tumbling, lying, sitting up, getting up.
    /// </summary>
    public struct PersonPose
    {
        public float3 Lift;                   // the body bone from its rest place
        public quaternion Body, Head;
        public float2x4 Arm, Leg;             // per side (0 left, 1 right): x upper, y lower turn about the side axis (+ back); arm c1: outwards
        /// <summary>The cranks and the wheels (rad), the bicycle's lean.</summary>
        public float Crank, Wheel, Lean;

        /// <summary>Metres a walker goes in one full stride (two steps); m a cyclist rolls per turn of the cranks.</summary>
        public const float Stride = 1.45f, Development = 4.6f;
        const float RideLean = 0.62f;

        /// <summary>Two bones of length <paramref name="a"/>, <paramref name="b"/> reaching <paramref name="to"/> (y up, z ahead) from their joint: the turns (about +x) of the first
        /// from straight down and of the second in the first; <paramref name="bend"/> +1 a knee (ahead), −1 an elbow (back).</summary>
        public static float2 Reach(float2 to, float a, float b, float bend)
        {
            float d = math.clamp(math.length(to), math.abs(a - b) + 0.01f, a + b - 0.002f);
            float dir = math.atan2(to.y, -to.x);   // forward from down
            float at = math.acos(math.clamp((a * a + d * d - b * b) / (2f * a * d), -1f, 1f)), inner = math.acos(math.clamp((a * a + b * b - d * d) / (2f * a * b), -1f, 1f));
            return new float2(-(dir + bend * at), bend * (math.PI - inner));
        }

        static float2 YZ(float3 p) => p.yz;

        /// <summary>A point of the body in the person's space, by the pose's body bone.</summary>
        public float3 OnBody(float3 rest) => PersonMesh.Pivots[0] + Lift + math.mul(Body, rest - PersonMesh.Pivots[0]);

        void LimbTo(int side, bool leg, float3 target, float lean)
        {
            float3 joint = OnBody(PersonMesh.Pivots[(leg ? 6 : 2) + side]);
            var r = Reach(YZ(target) - YZ(joint), leg ? PersonMesh.Thigh : PersonMesh.UpperArm, leg ? PersonMesh.Shin : PersonMesh.Forearm, leg ? 1f : -1f);
            r.x -= lean;   // the body's own turn is under it
            if (leg) Leg[side] = r; else Arm[side] = r;
        }

        public static PersonPose Riding(float gone, float speed, float wobble, float t, float look, bool standing)
        {
            var p = Rest();
            p.Wheel = gone / PersonMesh.WheelR;
            p.Crank = standing ? 0.3f : 2f * math.PI * gone / Development;
            p.Lean = standing ? -0.09f : 0.16f * wobble * math.sin(t * 9f);
            // The hips on the saddle, leaning to the grips.
            p.Lift = PersonMesh.Seat + new float3(0f, 0.075f, 0.02f) - PersonMesh.Pivots[0];
            p.Body = quaternion.RotateX(RideLean);
            for (int s = 0; s < 2; s++)
            {
                float a = p.Crank + (s == 0 ? 0f : math.PI);
                float3 pedal = PersonMesh.Crank + new float3(0f, math.cos(a), math.sin(a)) * PersonMesh.CrankR + new float3(0f, 0.03f, -0.03f);
                if (standing && s == 0) pedal = new float3(0f, 0f, 0.05f);   // a foot on the ground
                p.LimbTo(s, true, pedal, RideLean);
                p.LimbTo(s, false, PersonMesh.Grip + new float3(0f, 0.04f, -0.03f), RideLean);
            }
            p.Head = math.mul(quaternion.RotateX(-RideLean * 0.85f), quaternion.RotateY(math.clamp(look, -1.3f, 1.3f)));
            return p;
        }

        public static PersonPose Walking(float gone, float speed, float look)
        {
            var p = Rest();
            float k = math.saturate(speed / RoadPerson.WalkMs), ph = 2f * math.PI * gone / Stride, sole = 1f;
            p.Body = math.mul(quaternion.RotateY(0.07f * k * math.sin(ph)), quaternion.RotateX(0.04f * k));
            for (int s = 0; s < 2; s++)
            {
                float a = ph + (s == 0 ? 0f : math.PI), swing = math.sin(a);
                float knee = 0.10f * k + 0.85f * k * math.pow(math.max(0f, math.cos(a)), 2f);   // bent while it swings forward
                p.Leg[s] = new float2(-0.42f * k * swing - knee * 0.35f, knee);
                p.Arm[s] = new float2(0.45f * k * swing, -0.18f - 0.22f * k);
                sole = math.min(sole, PersonMesh.Pivots[6].y - PersonMesh.Thigh * math.cos(p.Leg[s].x) - PersonMesh.Shin * math.cos(p.Leg[s].x + knee));
            }
            p.Lift = new float3(0.012f * k * math.sin(ph), -sole, 0f);   // the lower foot is on the ground
            p.Head = quaternion.RotateY(math.clamp(look, -1.3f, 1.3f));
            return p;
        }

        /// <summary>
        /// Knocked over onto the verge, <paramref name="u"/> 0..1: down on his back in the first third, then rolling once over along the ground, away from the road (his right:
        /// a walker faces the traffic on the left edge, a cyclist rides on the right). Never head over heels (owner 2026-12-25: "The pedestrian is upside down?").
        /// </summary>
        public static PersonPose Tumbling(float u)
        {
            var p = Rest(); var end = Sitting(0f);
            u = math.saturate(u);
            float down = math.smoothstep(0f, 0.35f, u), roll = 2f * math.PI * math.smoothstep(0.25f, 0.95f, u), rest = math.smoothstep(0.75f, 1f, u);
            p.Lift = new float3(0f, LyingY * down + 0.12f * math.abs(math.sin(roll)), 0f);   // on his side he is a little higher
            p.Body = math.mul(quaternion.RotateX(-0.5f * math.PI * down), quaternion.RotateY(roll));
            for (int s = 0; s < 2; s++)
            {
                p.Leg[s] = math.lerp(new float2(-0.35f, 0.6f + 0.2f * s) * down, end.Leg[s], rest);   // knees a little bent, arms close
                p.Arm[s] = math.lerp(new float2(-0.5f, -1.2f) * down, end.Arm[s], rest);
            }
            return p;
        }

        const float LyingY = -0.80f, SittingY = -0.80f;

        /// <summary>On his back, one knee up; then (<paramref name="up"/> 0..1) sitting with his hands behind him.</summary>
        public static PersonPose Sitting(float up)
        {
            up = math.smoothstep(0f, 1f, up);
            var p = Rest();
            float lie = -0.5f * math.PI * (1f - up) - 0.15f * up;
            p.Lift = new float3(0f, math.lerp(LyingY, SittingY, up), 0f);
            p.Body = quaternion.RotateX(lie);
            for (int s = 0; s < 2; s++)
            {
                float bend = s == 0 ? 0.9f : 0.35f;
                p.Leg[s] = new float2(-0.5f * math.PI - lie - bend * 0.55f, bend);
                p.Arm[s] = math.lerp(new float2(0.25f, -0.35f), new float2(0.75f, -0.1f), up);
            }
            p.Head = quaternion.RotateX(math.lerp(0f, 0.25f, up));
            return p;
        }

        /// <summary>From sitting to his feet, <paramref name="u"/> 0..1, and then standing.</summary>
        public static PersonPose GettingUp(float u, float look)
        {
            u = math.smoothstep(0f, 1f, u);
            var a = Sitting(1f); var b = Walking(0f, 0f, look);
            var p = b;
            p.Lift = math.lerp(a.Lift, b.Lift, u) + new float3(0f, 0f, 0.12f * math.sin(math.PI * u));
            p.Body = math.slerp(quaternion.RotateX(math.lerp(-0.15f, 0.55f, math.saturate(2f * u))), quaternion.identity, math.saturate(2f * u - 1f));
            for (int s = 0; s < 2; s++)
            {
                // The feet stay on the ground: the legs reach from the hips down.
                float3 foot = new float3(0f, 0f, math.lerp(0.45f, 0f, math.saturate(1.6f * u)));
                float lean = u < 0.5f ? math.lerp(-0.15f, 0.55f, 2f * u) : math.lerp(0.55f, 0f, 2f * u - 1f);
                p.LimbTo(s, true, foot, lean);
                p.Arm[s] = math.lerp(a.Arm[s], b.Arm[s], u);
            }
            return p;
        }

        static PersonPose Rest() => new PersonPose { Body = quaternion.identity, Head = quaternion.identity };

        /// <summary>The shovel at <paramref name="t"/> s of digging (person's space): the upper hand's grip and the blade. Down into the gravel, up, thrown aside, back.</summary>
        public static (float3 grip, float3 blade) Shovel(float t)
        {
            float u = t / 3.4f % 1f, down = math.smoothstep(0f, 0.22f, u) - math.smoothstep(0.3f, 0.48f, u), toss = math.smoothstep(0.5f, 0.66f, u) - math.smoothstep(0.76f, 0.98f, u);
            var grip = new float3(-0.17f, 1.12f - 0.16f * down, 0.26f - 0.04f * down);
            var to = math.normalize(new float3(0.30f + 0.35f * toss, -0.60f - 0.22f * down + 0.22f * toss, 0.52f - 0.12f * toss));
            return (grip, grip + to * ShovelLength);
        }
        public const float ShovelLength = 1.22f;

        /// <summary>A roadworker at his place: digging (both hands on the shaft), pointing now and then, or hands on his hips.</summary>
        public static PersonPose Working(PersonWork work, float t, float look)
        {
            var p = Walking(0f, 0f, look);
            if (work == PersonWork.Dig)
            {
                var (grip, blade) = Shovel(t);
                float bend = math.saturate((1.14f - grip.y) * 3f), lean = 0.16f + 0.26f * bend, side = math.saturate(blade.x - 0.45f);
                p.Body = math.mul(quaternion.RotateY(0.5f * side), quaternion.RotateX(lean));
                p.Lift += new float3(0f, -0.05f * bend, -0.08f);
                for (int s = 0; s < 2; s++) p.LimbTo(s, true, new float3(0f, 0.02f, s == 0 ? 0.20f : -0.12f), 0f);
                p.LimbTo(0, false, grip, lean); p.LimbTo(1, false, math.lerp(grip, blade, 0.45f), lean);
                p.Head = math.mul(quaternion.RotateX(0.28f), quaternion.RotateY(math.clamp(look, -1.3f, 1.3f)));
                return p;
            }
            float u = t / 9f % 1f, point = work == PersonWork.Direct ? math.smoothstep(0.1f, 0.18f, u) - math.smoothstep(0.42f, 0.5f, u) : 0f;
            float wave = point * 0.18f * math.sin(t * 5f);
            p.Arm[1] = math.lerp(new float2(0.35f, -1.35f), new float2(-1.45f + wave, -0.12f), point);
            p.Arm[0] = new float2(0.35f, -1.35f);   // a hand on the hip
            p.Head = math.mul(quaternion.RotateX(0.05f), quaternion.RotateY(math.clamp(look + 0.35f * math.sin(t * 0.7f) * (1f - point), -1.3f, 1.3f)));
            return p;
        }

        /// <summary>The pose for a person now.</summary>
        public static PersonPose Of(RoadPerson a)
        {
            if (a.Work != PersonWork.None && a.OnFeet && a.Speed < 0.05f) return Working(a.Work, a.T, a.Look);
            switch (a.State)
            {
                case PersonState.Tumble: return Tumbling(a.T / RoadPerson.TumbleS);
                case PersonState.Down: return Sitting(0f);
                case PersonState.Sit: return Sitting(a.T / 1.2f);
                case PersonState.Stand: return GettingUp(a.T / 1.6f, a.Look);
            }
            if (a.Kind == PersonKind.Cyclist) return Riding(a.Gone, a.Speed, a.Wobble, a.T, a.Look, a.State == PersonState.Wait);
            return Walking(a.Gone, a.Speed, a.Look);
        }
    }
}
