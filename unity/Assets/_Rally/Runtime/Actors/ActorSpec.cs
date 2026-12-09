using Unity.Mathematics;

namespace Rally.Actors
{
    /// <summary>
    /// What crosses the road: moose on the wildlife danger stretches (owner 2026-12-08: "the brown, white and green round
    /// thingies that slide across the roads should be removed. instead make moose jump and walk into road at random times in
    /// the wildlife zones") and muskox in Dovrefjell (owner 2026-12-09: "In the Dovre mountains area there should be
    /// possibility to see, run into muskox").
    /// </summary>
    public enum ActorKind : byte { Moose, Muskox }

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

        /// <summary>A bull of ~500 kg, 2 m at the withers; walks ~1.6 m/s, bounds at ~8 m/s.</summary>
        public static readonly ActorSpec Moose = new ActorSpec { Kind = ActorKind.Moose, Radius = 1.1f, WalkSpeed = 1.6f, RunSpeed = 8f, PenaltySeconds = 20f, Mass = 500f };
        /// <summary>~300-400 kg, 1.4 m at the shoulder, low and solid; a stocky walk, a short gallop when spooked.</summary>
        public static readonly ActorSpec Muskox = new ActorSpec { Kind = ActorKind.Muskox, Radius = 1.0f, WalkSpeed = 1.1f, RunSpeed = 6.5f, PenaltySeconds = 25f, Mass = 380f };

        public static ActorSpec For(ActorKind kind) => kind == ActorKind.Muskox ? Muskox : Moose;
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
