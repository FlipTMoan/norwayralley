using Unity.Mathematics;

namespace Rally.Actors
{
    public enum ActorState : byte { Idle, Cross, Bound, Stand, Graze, Hit, Done, Dead }

    /// <summary>
    /// A pure-C# animal by the road. It waits on its verge (a moose hidden in the trees, a muskox herd grazing on the open
    /// fjell) until the car is <see cref="SpawnPlan.Trigger"/> m away (plus its <see cref="SpawnPlan.Delay"/>), then does
    /// what its plan says (<see cref="ActorMove"/>): walks across, bounds across in leaps (moose), trots to the edge and leaps
    /// into the road, walks in and stands, or (a grazing muskox herd) bunches up round its centre and faces the car. A fast
    /// car close by makes it flee: a moose bounds across, a muskox gallops across or away from the road. Leaps are
    /// ballistic: <see cref="Height"/> follows a parabola from take-off to landing (g = 9.81). No NavMesh: straight lines.
    /// Struck at <see cref="KillSpeed"/> or more it dies (owner 2026-12-11: "it should splat blood and die on the ground"):
    /// thrown along the car's travel, deflected to the side it was struck on, a short hop, a slide to rest, falling onto its
    /// side over <see cref="FallTime"/>; it then lies there (<see cref="Resting"/>) and a car driving into it gets one
    /// <see cref="Bumped"/> per pass. Slower, a nudge: it staggers a step and flees. <see cref="Scatter"/> sends it away from
    /// a herd member's death. Sheep may rest (<see cref="ActorMove.Rest"/>): lying on the road or the verge from the moment
    /// they appear, they get up (<see cref="GetUpTime"/>) when the car comes within the trigger; one on the road then stands its
    /// ground (a fast car does not make it bolt: slow down) and walks off after a while or when the car crawls up, one on the verge
    /// watches. The shy kinds (<see cref="ActorSpec.Shy"/>) turn back from a fast car rather than cross in front of it.
    /// </summary>
    public sealed class CrossingActor
    {
        public const float Gravity = 9.81f;
        public const float BoundApex = 0.6f;     // m, a stride of the moose's bounding gallop
        public const float BigLeapApex = 1.1f;   // m, the moose's leap over the ditch into the road
        public const float TrotSpeed = 4f;       // m/s, a moose to the take-off point
        public const float PanicDistance = 25f;  // m: a car this close and faster than 5 m/s makes it flee
        public const float KillSpeed = 15f / 3.6f; // m/s: struck at this or faster it dies; slower it staggers and flees
        public const float CarMass = 1300f;      // kg, a rally car with crew, for the throw (momentum shared on impact)
        public const float MaxThrow = 14f;       // m/s, the fastest a body is thrown (~18 m all told)
        public const float ThrowApex = 0.4f;     // m, the hop of a body thrown at 15 m/s or more
        public const float SlideFriction = 1f;   // a body tumbling and sliding on the ground (× g)
        public const float FallTime = 0.7f;      // s from the blow to lying on its side
        public const float BumpSpeed = 2f;       // m/s: a car driving into the body faster than this feels it
        public const float GetUpTime = 1.2f;     // s a resting sheep takes to get up

        public readonly ActorSpec Spec;
        public readonly SpawnPlan Plan;
        public RoadPoint Road;              // where the crossing line meets the road
        public ActorState State = ActorState.Idle;
        public float2 Pos;                  // planar world position
        public float Height;                // m above the ground (leaps)
        public float Heading;               // rad, car yaw sense
        public float Speed;                 // m/s over the ground, for the animation
        public float HitSpeed;              // car speed at impact (or at the last bump into the body)
        public bool Dead => State == ActorState.Dead;
        /// <summary>0..1 through the fall onto its side, −1 alive.</summary>
        public float FallPhase => Dead ? math.saturate(fallT / FallTime) : -1f;
        /// <summary>The side it falls onto: +1 its left side (the right side up), −1 its right side.</summary>
        public float FallSide = 1f;
        /// <summary>Dead, fallen and no longer sliding: lying where it will stay.</summary>
        public bool Resting { get; private set; }
        /// <summary>True on the update a car drove into the resting body (once per pass).</summary>
        public bool Bumped { get; private set; }
        /// <summary>Where the car struck it (planar), for the blood.</summary>
        public float2 HitPoint { get; private set; }
        public float2 CarPos;               // the car at the last update (the animal watches it)
        /// <summary>0..1 through the current leap, −1 on the ground.</summary>
        public float LeapPhase => inLeap ? math.saturate(leapT / leapDur) : -1f;
        /// <summary>Head down in the grass: a muskox herd before it is alerted.</summary>
        public bool Grazing => State == ActorState.Idle && Plan.Move == ActorMove.Graze;
        /// <summary>1 lying down (a resting sheep before the car comes), falling to 0 as it gets up; 0 on its feet.</summary>
        public float LiePhase => State == ActorState.Idle && Plan.Move == ActorMove.Rest ? 1f : State == ActorState.Stand ? rise / GetUpTime : 0f;

        float2 end, target;
        float2 leapFrom, leapTo;
        float leapT, leapDur, leapApex, moveSpeed, timer;
        bool inLeap, hitOnce, triggered, bumpArmed;
        float2 throwVel;                    // dead: sliding velocity; hit: the stagger push
        float fallT, hopT, hopDur, hopApex, spin;
        float rise;                         // s left getting up (Rest)
        bool turnedBack;                    // a shy kind ran back from a fast car
        int after;                          // on arrival: 0 done, 1 stand, 2 big leap into the road, then stand, 3 graze (face the car)

        bool Muskox => Spec.Kind == ActorKind.Muskox;
        float2 Fwd => Road.Forward;
        float2 Away => Road.Left * Plan.Side;   // from the road towards its own side

        public CrossingActor(ActorSpec spec, SpawnPlan plan, RoadPoint road)
        {
            Spec = spec; Plan = plan; Road = road;
            var start = WaitsAt(plan, road);
            end = CrossesTo(spec, plan, road);
            Pos = start;
            Heading = plan.Move == ActorMove.Graze || plan.Move == ActorMove.Rest ? plan.Facing : math.atan2(end.x - start.x, end.y - start.y);
        }

        /// <summary>Where a plan's animal waits: on its verge, or (a sheep resting on the carriageway, Offset 0) at its <see cref="SpawnPlan.Lane"/>.</summary>
        public static float2 WaitsAt(in SpawnPlan plan, in RoadPoint road) => road.Xz + road.Forward * plan.Along
            + road.Left * plan.Side * (plan.Move == ActorMove.Rest && plan.Offset <= 0f ? road.HalfWidth * plan.Lane : road.HalfWidth + plan.Offset);

        /// <summary>Where it walks off to, across the road.</summary>
        public static float2 CrossesTo(ActorSpec spec, in SpawnPlan plan, in RoadPoint road) => road.Xz + road.Forward * plan.Along
            - road.Left * plan.Side * (road.HalfWidth + (spec.Kind == ActorKind.Muskox ? 8f : spec.Leaps ? 5f : 6f));

        float2 Across(float fraction) => Road.Xz + Fwd * Plan.Along + Away * Road.HalfWidth * fraction;   // +1 its own edge, −1 the far edge

        /// <summary>Where a grazing herd member stands when the herd bunches up: round the herd's centre, by member.</summary>
        float2 BunchPoint()
        {
            float2 centre = Road.Xz + Away * (Road.HalfWidth + Plan.Herd);
            if (Plan.Member == 0) return centre;
            float r = 1.4f * math.sqrt(Plan.Member), a = Plan.Member * 2.4f;
            return centre + Fwd * (r * math.cos(a)) + Away * (r * math.sin(a));
        }

        /// <summary>
        /// Advance by dt given the car's planar position, speed (m/s) and velocity (its direction throws a struck animal;
        /// zero: away from the car). Returns true on a new hit.
        /// </summary>
        public bool Update(float dt, float2 car, float carSpeed, float carRadius, float2 carVel = default)
        {
            CarPos = car;
            Bumped = false;
            if (State == ActorState.Dead) { StepDead(dt, car, carSpeed, carRadius); return false; }
            float dist = math.distance(car, Pos);
            bool panic = dist < PanicDistance && carSpeed > 5f;
            // Shy kinds still on their own verge turn back from a fast car instead of crossing in front of it.
            if (Spec.Shy && panic && !turnedBack && State == ActorState.Cross && math.dot(Pos - Road.Xz, Away) > Road.HalfWidth)
            {
                turnedBack = true;
                WalkTo(Pos + Away * 30f, Spec.RunSpeed * Plan.SpeedFactor, 0);
            }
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
                    if (rise > 0f)
                    {
                        // Getting up: nothing else until it is on its feet; one that rested on the verge then watches the car.
                        rise = math.max(0f, rise - dt);
                        if (rise == 0f && Plan.Offset > 0f) State = ActorState.Graze;
                        break;
                    }
                    timer -= dt;
                    if (panic && dist > 8f && Plan.Move != ActorMove.Rest) Flee();            // bolts from a fast car (a sheep just up stays put)
                    else if (timer <= 0 || (carSpeed < 3f && dist < 20f)) WalkTo(end, Spec.WalkSpeed * Plan.SpeedFactor, 0);
                    break;
                case ActorState.Graze:
                    // The herd bunches up and faces the car; a fast car close by sends it galloping off, away from the road.
                    if (panic) { WalkTo(Pos + Away * 35f, Spec.RunSpeed * Plan.SpeedFactor, 0); break; }
                    Speed = 0;
                    Heading = math.atan2(car.x - Pos.x, car.y - Pos.y);
                    break;
                case ActorState.Hit:
                    // Staggers a step from the nudge, then off the road.
                    Pos += throwVel * dt;
                    throwVel *= math.exp(-dt * 5f);
                    Speed = math.length(throwVel);
                    timer -= dt;
                    if (timer <= 0) Flee();
                    return false;
                case ActorState.Done:
                    Speed = 0;
                    return false;
            }
            if (!hitOnce && dist < Spec.Radius + carRadius)
            {
                hitOnce = true;
                HitSpeed = carSpeed; Speed = 0; Height = 0; inLeap = false;
                HitPoint = Pos + math.normalizesafe(car - Pos) * Spec.Radius * 0.6f;
                float2 dir = math.lengthsq(carVel) > 0.01f ? math.normalize(carVel) : math.normalizesafe(Pos - car, Fwd);
                if (carSpeed >= KillSpeed) Die(dir, car);
                else { State = ActorState.Hit; timer = 0.6f; throwVel = dir * math.min(2.5f, carSpeed * 0.6f); }
                return true;
            }
            return false;
        }

        /// <summary>
        /// Struck dead: the car shares its momentum with the body (v·M/(M+m), capped at <see cref="MaxThrow"/>), throwing it
        /// along its travel and out to the side it was struck on (0.3 rad for a square blow, up to 0.8 glancing); it falls onto
        /// the side away from the throw.
        /// </summary>
        void Die(float2 dir, float2 car)
        {
            State = ActorState.Dead; Speed = 0;
            float2 right = new float2(dir.y, -dir.x);                       // the car's right (RoadPoint convention)
            float side = math.dot(Pos - car, right);
            float s = side >= 0f ? 1f : -1f;
            float off = math.saturate(math.abs(side) / Spec.Radius);
            float a = -s * (0.3f + 0.5f * off);                             // positive turns dir to the left
            float2 d = new float2(dir.x * math.cos(a) - dir.y * math.sin(a), dir.x * math.sin(a) + dir.y * math.cos(a));
            float v = math.min(MaxThrow, HitSpeed * CarMass / (CarMass + Spec.Mass));
            throwVel = d * v;
            hopApex = ThrowApex * math.saturate(v / 15f);
            hopDur = math.sqrt(8f * hopApex / Gravity); hopT = 0f; fallT = 0f;
            spin = s * (0.8f + 0.06f * v);                                  // rad/s, the body slews round as it slides
            float2 animalRight = new float2(math.cos(Heading), -math.sin(Heading));
            FallSide = math.dot(d, animalRight) >= 0f ? -1f : 1f;           // thrown to its right: lands on its right side
        }

        void StepDead(float dt, float2 car, float carSpeed, float carRadius)
        {
            Speed = 0;
            fallT += dt;
            if (hopT < hopDur) { hopT += dt; float p = math.saturate(hopT / hopDur); Height = 4f * hopApex * p * (1f - p); }
            else Height = 0f;
            float v = math.length(throwVel);
            if (v > 0f)
            {
                float nv = math.max(0f, v - (Height > 0f ? 0.5f : SlideFriction * Gravity) * dt);
                Pos += throwVel / v * (0.5f * (v + nv) * dt);
                Heading += spin * dt * math.saturate(v / 4f);
                throwVel *= nv / v;
            }
            Resting = math.lengthsq(throwVel) == 0f && fallT >= FallTime && Height == 0f;
            if (!Resting) return;
            // The body is an obstacle: one bump each time the car drives into it.
            bool over = math.distance(car, Pos) < Spec.Radius + carRadius;
            if (!over) bumpArmed = true;
            else if (bumpArmed && carSpeed > BumpSpeed) { bumpArmed = false; Bumped = true; HitSpeed = carSpeed; }
        }

        /// <summary>A herd member died at <paramref name="from"/>: bolt (moose) or gallop (every other kind) straight away from it.</summary>
        public void Scatter(float2 from)
        {
            if (State == ActorState.Dead || State == ActorState.Hit) return;
            triggered = true;
            var to = Pos + math.normalizesafe(Pos - from, Away) * 40f;
            if (!Spec.Leaps) WalkTo(to, Spec.RunSpeed * Plan.SpeedFactor, 0); else BoundTo(to, 0);
        }

        void Begin()
        {
            float walk = Spec.WalkSpeed * Plan.SpeedFactor;
            switch (Plan.Move)
            {
                case ActorMove.Walk: WalkTo(end, walk, 0); break;
                case ActorMove.Bound: if (!Spec.Leaps) WalkTo(end, Spec.RunSpeed * Plan.SpeedFactor, 0); else BoundTo(end, 0); break;
                case ActorMove.LeapAndStand: WalkTo(Across(1f) + Away * 1.5f, TrotSpeed * Plan.SpeedFactor, 2); break;
                case ActorMove.WalkAndStand: WalkTo(Across(Muskox ? 0f : Spec.Leaps ? -0.3f : Plan.Lane), walk, 1); break;
                case ActorMove.Graze: WalkTo(BunchPoint(), walk * 1.3f, 3); break;
                case ActorMove.Rest: State = ActorState.Stand; timer = Plan.StandTime; rise = GetUpTime; Speed = 0f; break;
            }
        }

        /// <summary>Away from a fast car: a moose bounds across, the others gallop across (or, grazing / watching, away from the road).</summary>
        void Flee()
        {
            if (!Spec.Leaps) WalkTo(Plan.Move == ActorMove.Graze ? Pos + Away * 35f : end, Spec.RunSpeed * Plan.SpeedFactor, 0);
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
            Pos -= delta; end -= delta; target -= delta; leapFrom -= delta; leapTo -= delta; CarPos -= delta; HitPoint -= delta;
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
