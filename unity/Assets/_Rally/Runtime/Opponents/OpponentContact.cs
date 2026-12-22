using Rally.Net;
using Rally.Vehicle;
using Unity.Mathematics;

namespace Rally.Opponents
{
    /// <summary>
    /// Contact with and between AI cars (plan §9 P1, §5.8): the same <see cref="CarContact"/> as friends' cars in a room, both sides
    /// owned here. Overlapping boxes are pushed apart by their mass shares (at most <see cref="CarContact.MaxPushPerFrame"/>); a new
    /// contact (<see cref="ContactBook"/>) gives both the impulse and the damage (<see cref="CarContact.DamageMass"/>), a lasting one
    /// takes each car's share of the closing speed, so a car pushes the other. Learner mode: the push, no damage.
    /// </summary>
    public static class OpponentContact
    {
        public static CarBox Box(in CarState s, in CarSpec spec)
            => new CarBox(s.Pos.xz + CarSim.Forward(s.Yaw) * spec.BodyZ, s.Yaw, spec.BodySize.x, spec.BodySize.z);

        /// <summary>What one contact does to car a (the other car takes the opposite).</summary>
        public struct Hit
        {
            /// <summary>a's push out (world xz), a's speed change, the normal from b to a, the closing speed, the damage mass; New: the contact's first frame.</summary>
            public float2 PushA, PushB, DvA, DvB, Normal;
            public float Closing, Mass;
            public bool New;
        }

        /// <summary>
        /// Two cars at (state, spec, velocity): false when apart. <paramref name="fresh"/>: the book says this pair's contact starts now.
        /// </summary>
        public static bool Resolve(in CarBox a, float2 va, float ma, in CarBox b, float2 vb, float mb, bool fresh, out Hit hit)
        {
            hit = default;
            if (!CarContact.Overlap(a, b, out var n, out float depth)) return false;
            float shareA = CarContact.PushShare(ma, mb);
            float push = math.min(depth, CarContact.MaxPushPerFrame);
            hit.Normal = n;
            hit.PushA = n * push * shareA;
            hit.PushB = -n * push * (1f - shareA);
            var j = CarContact.Impulse(n, va, vb, ma, mb, out float closing);
            hit.Closing = closing;
            hit.Mass = CarContact.DamageMass(ma, mb);
            hit.New = fresh && math.lengthsq(j) > 0f;
            if (hit.New) { hit.DvA = j / ma; hit.DvB = -j / mb; }
            else if (closing > 0f) { hit.DvA = n * closing * shareA; hit.DvB = -n * closing * (1f - shareA); }
            return true;
        }
    }
}
