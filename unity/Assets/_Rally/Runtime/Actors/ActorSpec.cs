using Unity.Mathematics;

namespace Rally.Actors
{
    /// <summary>
    /// What crosses the road: moose on the wildlife danger stretches (owner 2026-12-08: "the brown, white and green round
    /// thingies that slide across the roads should be removed. instead make moose jump and walk into road at random times in
    /// the wildlife zones") and muskox in Dovrefjell (owner 2026-12-09: "In the Dovre mountains area there should be
    /// possibility to see, run into muskox"), and reindeer, bears and wolves in their own areas (owner 2026-12-11: "Add a
    /// probability for seeing reindeers in the reindeer areas in norway … Similarly bears and wolfs", WildlifeAreas); sheep, lynx and red
    /// foxes (owner 2026-12-17: "We need all the mentioned animals", 2026-12-23: "The mammals would be nice to include").
    /// </summary>
    public enum ActorKind : byte { Moose, Muskox, Reindeer, Bear, Wolf, RoeDeer, RedDeer, Sheep, Lynx, Fox }   // new kinds at the end: the value seeds each kind's planning stream

    /// <summary>
    /// Everything a crossing actor needs per kind. Speeds are real-world walking/galloping speeds; the penalty is seconds
    /// added to the stage time on a hit (plus damage in Rally.Gameplay, from the mass).
    /// </summary>
    public sealed class ActorSpec
    {
        public ActorKind Kind;
        public float Radius;          // collision disc, m
        public float WalkSpeed;       // m/s while crossing calmly
        public float RunSpeed;        // m/s when galloping / bounding
        public float PenaltySeconds;
        public float Mass;            // kg, used for the car's speed loss on a hit

        /// <summary>
        /// Turns back from a fast car: still on its own verge when the car comes within <see cref="CrossingActor.PanicDistance"/>, it
        /// runs back away from the road instead of across (sheep, lynx, fox: never onto the carriageway in the car's last second).
        /// </summary>
        public bool Shy;
        /// <summary>Drawn within this many metres of the car (AnimalView): a fox is under 3 pixels high beyond it. Sheep, the hazard on the road, and the big animals always.</summary>
        public float DrawM = float.PositiveInfinity;

        /// <summary>A bull of ~500 kg, 2 m at the withers; walks ~1.6 m/s, bounds at ~8 m/s.</summary>
        public static readonly ActorSpec Moose = new ActorSpec { Kind = ActorKind.Moose, Radius = 1.1f, WalkSpeed = 1.6f, RunSpeed = 8f, PenaltySeconds = 20f, Mass = 500f };
        /// <summary>~300-400 kg, 1.4 m at the shoulder, low and solid; a stocky walk, a short gallop when spooked.</summary>
        public static readonly ActorSpec Muskox = new ActorSpec { Kind = ActorKind.Muskox, Radius = 1.0f, WalkSpeed = 1.1f, RunSpeed = 6.5f, PenaltySeconds = 25f, Mass = 380f };

        /// <summary>A reindeer: ~1.1 m at the shoulder, ~100 kg; walks ~1.3 m/s, gallops at ~10 m/s.</summary>
        public static readonly ActorSpec Reindeer = new ActorSpec { Kind = ActorKind.Reindeer, Radius = 0.7f, WalkSpeed = 1.3f, RunSpeed = 10f, PenaltySeconds = 15f, Mass = 100f };
        /// <summary>A brown bear: ~1 m at the shoulder, ~200 kg; a slow shuffling walk (~1.1 m/s), a gallop of ~11 m/s.</summary>
        public static readonly ActorSpec Bear = new ActorSpec { Kind = ActorKind.Bear, Radius = 0.9f, WalkSpeed = 1.1f, RunSpeed = 11f, PenaltySeconds = 25f, Mass = 200f };
        /// <summary>A wolf: ~0.8 m at the shoulder, ~40 kg; trots at ~2.4 m/s (its travelling gait), gallops at ~12 m/s.</summary>
        public static readonly ActorSpec Wolf = new ActorSpec { Kind = ActorKind.Wolf, Radius = 0.55f, WalkSpeed = 2.4f, RunSpeed = 12f, PenaltySeconds = 10f, Mass = 40f };

        /// <summary>A roe deer: ~0.7 m at the shoulder, ~25 kg; walks ~1.2 m/s, bounds away at ~11 m/s (2026-12-21).</summary>
        public static readonly ActorSpec RoeDeer = new ActorSpec { Kind = ActorKind.RoeDeer, Radius = 0.45f, WalkSpeed = 1.2f, RunSpeed = 11f, PenaltySeconds = 8f, Mass = 25f };
        /// <summary>A red deer: ~1.2 m at the shoulder, hinds ~80 kg, stags up to ~180 kg; walks ~1.4 m/s, gallops at ~12 m/s (2026-12-21).</summary>
        public static readonly ActorSpec RedDeer = new ActorSpec { Kind = ActorKind.RedDeer, Radius = 0.7f, WalkSpeed = 1.4f, RunSpeed = 12f, PenaltySeconds = 15f, Mass = 130f };

        /// <summary>A Norwegian white ewe: ~0.7 m at the withers, ~75 kg; ambles at ~0.8 m/s, runs at ~5 m/s (2026-12-23, as the next two).</summary>
        public static readonly ActorSpec Sheep = new ActorSpec { Kind = ActorKind.Sheep, Shy = true, Radius = 0.55f, WalkSpeed = 0.8f, RunSpeed = 5f, PenaltySeconds = 10f, Mass = 75f };
        /// <summary>A lynx: ~0.6 m at the shoulder, ~20 kg; a slow prowl (~1.2 m/s), bounds at ~12 m/s.</summary>
        public static readonly ActorSpec Lynx = new ActorSpec { Kind = ActorKind.Lynx, Shy = true, DrawM = 220f, Radius = 0.4f, WalkSpeed = 1.2f, RunSpeed = 12f, PenaltySeconds = 8f, Mass = 20f };
        /// <summary>A red fox: ~0.4 m at the shoulder, ~7 kg; trots at ~2 m/s (its travelling gait), gallops at ~10 m/s.</summary>
        public static readonly ActorSpec Fox = new ActorSpec { Kind = ActorKind.Fox, Shy = true, DrawM = 160f, Radius = 0.3f, WalkSpeed = 2f, RunSpeed = 10f, PenaltySeconds = 5f, Mass = 7f };

        public static ActorSpec For(ActorKind kind) => kind switch
        {
            ActorKind.Muskox => Muskox, ActorKind.Reindeer => Reindeer, ActorKind.Bear => Bear, ActorKind.Wolf => Wolf,
            ActorKind.RoeDeer => RoeDeer, ActorKind.RedDeer => RedDeer,
            ActorKind.Sheep => Sheep, ActorKind.Lynx => Lynx, ActorKind.Fox => Fox, _ => Moose,
        };

        /// <summary>Moose bound across in leaps; every other kind runs on the ground (gallops across or away).</summary>
        public bool Leaps => Kind == ActorKind.Moose || Kind == ActorKind.RoeDeer;
    }

    /// <summary>A point on the route the actors use: planar position, heading (rad, car yaw sense) and road half width.</summary>
    public readonly struct RoadPoint
    {
        public readonly float2 Xz;
        public readonly float Heading;
        public readonly float HalfWidth;
        public RoadPoint(float2 xz, float heading, float halfWidth) { Xz = xz; Heading = heading; HalfWidth = halfWidth; }
        /// <summary>Unit vector to the road's left, matching the car's right() = (cos yaw, −sin yaw) in car.js.</summary>
        public float2 Left => new float2(-math.cos(Heading), math.sin(Heading));
        public float2 Forward => new float2(math.sin(Heading), math.cos(Heading));
    }
}
