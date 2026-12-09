using Unity.Mathematics;

namespace Rally.Actors
{
    public enum ActorState : byte { Idle, Cross, Bound, Stand, Graze, Hit, Done }

    /// <summary>
    /// A pure-C# animal by the road. It waits on its verge (a moose hidden in the trees, a muskox herd grazing on the open
    /// fjell) until the car is <see cref="SpawnPlan.Trigger"/> m away (plus its <see cref="SpawnPlan.Delay"/>), then does
    /// what its plan says (<see cref="ActorMove"/>): walks across, bounds across in leaps (moose), trots to the edge and leaps
    /// into the road, walks in and stands, or (a grazing muskox herd) bunches up round its centre and faces the car. A fast
    /// car close by makes it flee: a moose bounds across, a muskox gallops across or away from the road. Leaps are
    /// ballistic: <see cref="Height"/> follows a parabola from take-off to landing (g = 9.81). No NavMesh: straight lines.
    /// </summary>
    public sealed class CrossingActor
    {
        public const float Gravity = 9.81f;
        public const float BoundApex = 0.6f;     // m, a stride of the moose's bounding gallop
        public const float BigLeapApex = 1.1f;   // m, the moose's leap over the ditch into the road
        public const float TrotSpeed = 4f;       // m/s, a moose to the take-off point
        public const float PanicDistance = 25f;  // m: a car this close and faster than 5 m/s makes it flee

        public readonly ActorSpec Spec;
        public readonly SpawnPlan Plan;
        public RoadPoint Road;              // where the crossing line meets the road
        public ActorState State = ActorState.Idle;
        public float2 Pos;                  // planar world position
        public float Height;                // m above the ground (leaps)
        public float Heading;               // rad, car yaw sense
        public float Speed;                 // m/s over the ground, for the animation
        public float HitSpeed;              // car speed at impact, for the penalty
        public float2 CarPos;               // the car at the last update (the animal watches it)
        /// <summary>0..1 through the current leap, −1 on the ground.</summary>
        public float LeapPhase => inLeap ? math.saturate(leapT / leapDur) : -1f;
        /// <summary>Head down in the grass: a muskox herd before it is alerted.</summary>
        public bool Grazing => State == ActorState.Idle && Plan.Move == ActorMove.Graze;

        float2 end, target;
        float2 leapFrom, leapTo;
        float leapT, leapDur, leapApex, moveSpeed, timer;
        bool inLeap, hitOnce, triggered;
        int after;                          // on arrival: 0 done, 1 stand, 2 big leap into the road, then stand, 3 graze (face the car)

        bool Muskox => Spec.Kind == ActorKind.Muskox;
        float2 Fwd => Road.Forward;
        float2 Away => Road.Left * Plan.Side;   // from the road towards its own side

        public CrossingActor(ActorSpec spec, SpawnPlan plan, RoadPoint road)
        {
            Spec = spec; Plan = plan; Road = road;
            var start = road.Xz + road.Forward * plan.Along + road.Left * plan.Side * (road.HalfWidth + plan.Offset);
            end = road.Xz + road.Forward * plan.Along - road.Left * plan.Side * (road.HalfWidth + (spec.Kind == ActorKind.Muskox ? 8f : 5f));
            Pos = start;
            Heading = plan.Move == ActorMove.Graze ? plan.Facing : math.atan2(end.x - start.x, end.y - start.y);
        }

        float2 Across(float fraction) => Road.Xz + Fwd * Plan.Along + Away * Road.HalfWidth * fraction;   // +1 its own edge, −1 the far edge

        /// <summary>Where a grazing herd member stands when the herd bunches up: round the herd's centre, by member.</summary>
        float2 BunchPoint()
        {
            float2 centre = Road.Xz + Away * (Road.HalfWidth + Plan.Herd);
            if (Plan.Member == 0) return centre;
            float r = 1.4f * math.sqrt(Plan.Member), a = Plan.Member * 2.4f;
            return centre + Fwd * (r * math.cos(a)) + Away * (r * math.sin(a));
        }

        /// <summary>Advance by dt given the car's planar position and speed (m/s). Returns true on a new hit.</summary>
        public bool Update(float dt, float2 car, float carSpeed, float carRadius)
        {
            CarPos = car;
            float dist = math.distance(car, Pos);
            bool panic = dist < PanicDistance && carSpeed > 5f;
            switch (State)
            {
                case ActorState.Idle:
                    if (!triggered && dist < Plan.Trigger) { triggered = true; timer = Plan.Delay; }
                    if (triggered) { timer -= dt; if (timer <= 0f) Begin(); }
                    break;
                case ActorState.Cross:
                    if (panic && after != 2 && moveSpeed < Spec.RunSpeed * 0.9f) { Flee(); break; }
                    Speed = moveSpeed;
                    if (MoveTowards(target, moveSpeed, dt)) Arrive();
                    break;
                case ActorState.Bound:
                    StepLeap(dt);
                    break;
                case ActorState.Stand:
                    Speed = 0;
                    timer -= dt;
                    if (panic && dist > 8f) Flee();                                           // bolts from a fast car
                    else if (timer <= 0 || (carSpeed < 3f && dist < 20f)) WalkTo(end, Spec.WalkSpeed * Plan.SpeedFactor, 0);
                    break;
                case ActorState.Graze:
                    // The herd bunches up and faces the car; a fast car close by sends it galloping off, away from the road.
                    if (panic) { WalkTo(Pos + Away * 35f, Spec.RunSpeed * Plan.SpeedFactor, 0); break; }
                    Speed = 0;
                    Heading = math.atan2(car.x - Pos.x, car.y - Pos.y);
                    break;
                case ActorState.Hit:
                    Speed = 0;
                    timer -= dt;
                    if (timer <= 0) Flee();                                                    // off the road after the knock
                    return false;
                case ActorState.Done:
                    Speed = 0;
                    return false;
            }
            if (!hitOnce && dist < Spec.Radius + carRadius)
            {
                hitOnce = true;
                State = ActorState.Hit; HitSpeed = carSpeed; Speed = 0; Height = 0; inLeap = false; timer = 1.5f;
                return true;
            }
            return false;
        }

        void Begin()
        {
            float walk = Spec.WalkSpeed * Plan.SpeedFactor;
            switch (Plan.Move)
            {
                case ActorMove.Walk: WalkTo(end, walk, 0); break;
                case ActorMove.Bound: if (Muskox) WalkTo(end, Spec.RunSpeed * Plan.SpeedFactor, 0); else BoundTo(end, 0); break;
                case ActorMove.LeapAndStand: WalkTo(Across(1f) + Away * 1.5f, TrotSpeed * Plan.SpeedFactor, 2); break;
                case ActorMove.WalkAndStand: WalkTo(Across(Muskox ? 0f : -0.3f), walk, 1); break;
                case ActorMove.Graze: WalkTo(BunchPoint(), walk * 1.3f, 3); break;
            }
        }

        /// <summary>Away from a fast car: a moose bounds across, a muskox gallops across (or, grazing, away from the road).</summary>
        void Flee()
        {
            if (Muskox) WalkTo(Plan.Move == ActorMove.Graze ? Pos + Away * 35f : end, Spec.RunSpeed * Plan.SpeedFactor, 0);
            else BoundTo(end, 0);
        }

        void WalkTo(float2 to, float speed, int then) { State = ActorState.Cross; target = to; moveSpeed = speed; after = then; inLeap = false; Height = 0; }

        void BoundTo(float2 to, int then)
        {
            State = ActorState.Bound; target = to; after = then;
            moveSpeed = Spec.RunSpeed * Plan.SpeedFactor;
            StartLeap(BoundApex, false);
        }

        void Arrive()
        {
            if (after == 2) { State = ActorState.Bound; target = Across(0.25f); after = 1; StartLeap(BigLeapApex, true); }
            else if (after == 1)
            {
                State = ActorState.Stand; timer = Plan.StandTime; Speed = 0;
                if (Muskox) Heading = math.atan2(CarPos.x - Pos.x, CarPos.y - Pos.y);   // a muskox bull faces the car down
            }
            else if (after == 3) { State = ActorState.Graze; Speed = 0; }
            else { State = ActorState.Done; Speed = 0; }
        }

        /// <summary>
        /// The next leap towards the target. Bounding: leaps at the run speed, as many as fit evenly (each with the apex its
        /// flight time gives). Single: one leap of the given apex all the way, its speed from the flight time.
        /// </summary>
        void StartLeap(float apex, bool single)
        {
            float remaining = math.distance(Pos, target);
            if (remaining < 0.05f) { inLeap = false; Height = 0; Arrive(); return; }
            float dur = math.sqrt(8f * apex / Gravity);
            float len = remaining;
            if (!single)
            {
                int n = math.max(1, (int)math.round(remaining / (moveSpeed * dur)));
                len = remaining / n;
                dur = len / moveSpeed;
                apex = Gravity * dur * dur / 8f;
            }
            leapFrom = Pos; leapTo = Pos + (target - Pos) / remaining * len;
            leapT = 0; leapDur = dur; leapApex = apex; inLeap = true;
            Heading = math.atan2(target.x - Pos.x, target.y - Pos.y);
            Speed = len / dur;
        }

        void StepLeap(float dt)
        {
            if (!inLeap) { StartLeap(BoundApex, false); return; }
            leapT += dt;
            float p = math.saturate(leapT / leapDur);
            Pos = math.lerp(leapFrom, leapTo, p);
            Height = 4f * leapApex * p * (1f - p);
            if (p < 1f) return;
            Height = 0; inLeap = false;
            if (math.distance(Pos, target) < 0.05f) Arrive();
            else StartLeap(BoundApex, false);
        }

        /// <summary>FloatingOrigin rebase: every world-frame point moves by −delta (the manager calls this for its live actors).</summary>
        public void Shift(float2 delta)
        {
            Pos -= delta; end -= delta; target -= delta; leapFrom -= delta; leapTo -= delta; CarPos -= delta;
            Road = new RoadPoint(Road.Xz - delta, Road.Heading, Road.HalfWidth);
        }

        /// <summary>True while it stands within the carriageway.</summary>
        public bool OnRoad => math.abs(math.dot(Pos - Road.Xz, Road.Left)) <= Road.HalfWidth;

        bool MoveTowards(float2 to, float speed, float dt)
        {
            float2 d = to - Pos;
            float len = math.length(d);
            if (len < 0.05f) return true;
            float step = math.min(len, speed * dt);
            Pos += d / len * step;
            Heading = math.atan2(d.x, d.y);
            return step >= len;
        }
    }
}
