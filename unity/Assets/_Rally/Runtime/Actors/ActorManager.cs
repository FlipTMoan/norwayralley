using System;
using System.Collections.Generic;
using Unity.Mathematics;

namespace Rally.Actors
{
    /// <summary>A hit the gameplay layer turns into a time penalty, damage and a speed loss.</summary>
    public readonly struct ActorHit
    {
        public readonly ActorKind Kind;
        public readonly float CarSpeed;
        public readonly float PenaltySeconds;
        public readonly float Mass;
        /// <summary>Struck at <see cref="CrossingActor.KillSpeed"/> or more: the animal is dead (blood, a body on the road).</summary>
        public readonly bool Fatal;
        public readonly CrossingActor Actor;
        public ActorHit(ActorKind kind, float carSpeed, float penalty, float mass, bool fatal = false, CrossingActor actor = null)
        { Kind = kind; CarSpeed = carSpeed; PenaltySeconds = penalty; Mass = mass; Fatal = fatal; Actor = actor; }
    }

    /// <summary>
    /// Owns the planned encounters of the loaded sectors and the live actors near the car. Spawns an actor
    /// when the car is <see cref="SpawnAhead"/> m before its crossing point (out of sight), updates it every
    /// frame, retires it <see cref="DespawnBehind"/> m behind. Views (the moose mesh, its animation) attach through
    /// <see cref="Spawned"/>/<see cref="Retired"/>; the manager itself never touches Unity objects. A fatal hit sends every
    /// live animal within <see cref="ScatterRadius"/> away from it; a dead animal stays until <see cref="DeadKeepBehind"/> m
    /// behind (or a restart) and reports <see cref="Bump"/> when the car drives into it. Free drive has no route distance: its
    /// plans come with their own road point (<see cref="AddPlaced"/>) and spawn by straight distance instead.
    /// </summary>
    public sealed class ActorManager
    {
        public const float SpawnAhead = 350f;
        /// <summary>
        /// At most this many animals (bodies included) live at once (2026-12-21: deer grazing beside the road made animals common); a
        /// plan that comes up while the cap is full is dropped. Each is a skinned renderer and a dozen bones: GameController.LimitAnimals
        /// sets it by the device and the QUALITY ladder (<see cref="LiveCap"/>).
        /// </summary>
        public int MaxLive = DefaultMaxLive;
        /// <summary>The cap on a full machine and on the phone budget / NEAR detail range (40 and 20 until 2026-12-23).</summary>
        public const int DefaultMaxLive = 32, PhoneMaxLive = 16;
        /// <summary>The cap for a device at a QUALITY step's <paramref name="share"/> (QualityLadder.AnimalShare). Pure, for tests.</summary>
        public static int LiveCap(bool phone, float share) => (int)math.ceil((phone ? PhoneMaxLive : DefaultMaxLive) * share);
        /// <summary>Plans dropped at the cap (log).</summary>
        public int DroppedAtCap { get; private set; }
        public const float DespawnBehind = 80f;
        public const float NearMissDistance = 3f;
        public const float ScatterRadius = 60f;
        public const float DeadKeepBehind = 1500f;
        /// <summary>Free drive: a placed plan spawns between this and <see cref="SpawnAhead"/> m from the car (never right beside it).</summary>
        public const float FreeSpawnNear = 150f;
        /// <summary>Free drive: a live animal of a placed plan is retired this far from the car (dead: <see cref="DeadKeepBehind"/>).</summary>
        public const float FreeRetire = 450f;

        readonly List<SpawnPlan> pending = new List<SpawnPlan>();
        readonly List<CrossingActor> live = new List<CrossingActor>();
        struct Placed { public SpawnPlan Plan; public RoadPoint Road; public long Sector; }
        readonly List<Placed> placed = new List<Placed>();
        readonly HashSet<CrossingActor> loose = new HashSet<CrossingActor>();   // spawned from placed plans: retired by distance
        readonly Func<float, RoadPoint> roadAt;

        public IReadOnlyList<CrossingActor> Live => live;
        /// <summary>Placed plans (free drive) waiting for the car.</summary>
        public int PlacedCount => placed.Count;
        public event Action<CrossingActor> Spawned;
        public event Action<CrossingActor> Retired;
        public event Action<ActorHit> Hit;
        public event Action<CrossingActor> NearMiss;
        /// <summary>The car drove into a dead animal lying on the ground (once per pass).</summary>
        public event Action<CrossingActor> Bump;

        /// <summary>
        /// Asked once per plan as it comes within <see cref="SpawnAhead"/>, with the road point it would stand by: false drops it
        /// (a tunnel, only known once the tiles near the car are in). Null: every plan spawns.
        /// </summary>
        public Func<SpawnPlan, RoadPoint, bool> Accept;

        public ActorManager(Func<float, RoadPoint> roadAt) { this.roadAt = roadAt; }

        public void AddPlans(IEnumerable<SpawnPlan> plans)
        {
            pending.AddRange(plans);
            // By distance, a herd by member: under the cap every player drops the same members.
            pending.Sort((a, b) => a.S != b.S ? a.S.CompareTo(b.S) : a.Kind != b.Kind ? a.Kind.CompareTo(b.Kind) : a.Member.CompareTo(b.Member));
        }

        /// <summary>
        /// Free drive: plans of one road sector with their own road point (<paramref name="roadAt"/> of each plan's S, world frame now).
        /// One spawns when the car is <see cref="FreeSpawnNear"/>..<see cref="SpawnAhead"/> m from it and it is not behind the car,
        /// and is retired <see cref="FreeRetire"/> m away; <see cref="ForgetSector"/> drops the sector's plans still waiting.
        /// </summary>
        public void AddPlaced(long sector, IEnumerable<SpawnPlan> plans, Func<float, RoadPoint> roadAt)
        {
            foreach (var p in plans) placed.Add(new Placed { Plan = p, Road = roadAt(p.S), Sector = sector });
        }

        /// <summary>Free drive: the plans of a retired sector that never came within reach.</summary>
        public void ForgetSector(long sector) => placed.RemoveAll(p => p.Sector == sector);

        /// <summary>Drop plans behind the car (sectors recycled by the infinite generator).</summary>
        public void ForgetBefore(float s) => pending.RemoveAll(p => p.S < s);

        /// <param name="carForward">unit, the way the car faces (free drive: placed plans behind it wait); default: from the velocity only</param>
        public void Update(float dt, float carS, float2 carXz, float carSpeed, float carRadius, float2 carVel = default, float2 carForward = default)
        {
            // Spawn everything whose crossing point is within reach ahead.
            while (pending.Count > 0 && pending[0].S - carS < SpawnAhead)
            {
                var plan = pending[0]; pending.RemoveAt(0);
                if (plan.S < carS - 10f) continue;              // already passed (teleport, restart)
                var road = roadAt(plan.S);
                if (Accept != null && !Accept(plan, road)) continue;  // not on this kind of road (a tunnel, a town, a motorway)
                if (live.Count >= MaxLive) { DroppedAtCap++; continue; }
                Spawn(plan, road);
            }
            if (placed.Count > 0) SpawnPlaced(carXz, math.lengthsq(carVel) > 4f ? math.normalize(carVel) : carForward);
            for (int i = live.Count - 1; i >= 0; i--)
            {
                var a = live[i];
                bool wasNear = a.State == ActorState.Cross || a.State == ActorState.Bound;
                if (a.Update(dt, carXz, carSpeed, carRadius, carVel))
                {
                    if (a.Dead) foreach (var o in live) if (o != a && math.distance(o.Pos, a.Pos) < ScatterRadius) o.Scatter(a.Pos);
                    Hit?.Invoke(new ActorHit(a.Spec.Kind, a.HitSpeed, a.Spec.PenaltySeconds, a.Spec.Mass, a.Dead, a));
                }
                else if (a.Bumped) Bump?.Invoke(a);
                else if (wasNear && a.State == ActorState.Done && math.distance(carXz, a.Pos) < NearMissDistance + a.Spec.Radius + carRadius)
                    NearMiss?.Invoke(a);
                bool gone = loose.Contains(a)
                    ? math.distance(a.Road.Xz, carXz) > (a.Dead ? DeadKeepBehind : FreeRetire)
                    : a.Plan.S < carS - (a.Dead ? DeadKeepBehind : DespawnBehind);
                if (gone)
                {
                    live.RemoveAt(i);
                    loose.Remove(a);
                    Retired?.Invoke(a);
                }
            }
        }

        CrossingActor Spawn(in SpawnPlan plan, in RoadPoint road)
        {
            var actor = new CrossingActor(ActorSpec.For(plan.Kind), plan, road);
            live.Add(actor);
            Spawned?.Invoke(actor);
            return actor;
        }

        /// <summary>Placed plans within reach: not nearer than <see cref="FreeSpawnNear"/> (it would appear beside the car), not behind it.</summary>
        void SpawnPlaced(float2 carXz, float2 forward)
        {
            for (int i = 0; i < placed.Count; i++)
            {
                var pl = placed[i];
                float2 to = pl.Road.Xz - carXz;
                float d = math.length(to);
                if (d >= SpawnAhead || d < FreeSpawnNear) continue;
                if (math.dot(to, forward) < -0.3f * d) continue;   // behind the car: waits in case it turns round
                placed.RemoveAt(i--);
                if (Accept != null && !Accept(pl.Plan, pl.Road)) continue;
                if (live.Count >= MaxLive) { DroppedAtCap++; continue; }
                loose.Add(Spawn(pl.Plan, pl.Road));
            }
        }

        /// <summary>After a FloatingOrigin rebase (delta = old → new origin): live actors and placed plans' road points move by −delta; route plans are distances and need nothing.</summary>
        public void Shift(float2 delta)
        {
            foreach (var a in live) a.Shift(delta);
            for (int i = 0; i < placed.Count; i++) { var p = placed[i]; p.Road = new RoadPoint(p.Road.Xz - delta, p.Road.Heading, p.Road.HalfWidth); placed[i] = p; }
        }

        public void Clear()
        {
            foreach (var a in live) Retired?.Invoke(a);
            live.Clear(); pending.Clear(); placed.Clear(); loose.Clear();
        }
    }
}
