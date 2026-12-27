using Unity.Mathematics;

namespace Rally.Core
{
    /// <summary>
    /// Dipped and high beam (owner 2026-12-09: "at night make the car's own light stronger - langlys"). Dipped beams
    /// (nærlys) show once it is dark enough (<see cref="SceneLook.BeamsBelowEv"/>); the high beam (fjernlys/langlys) comes on
    /// by itself when it is properly dark, deep dusk and night, unless the player turned it off (B) or a vehicle is met or followed
    /// (<see cref="Meets"/>, <see cref="BeamDip"/>; owner 2026-12-27: "Make them tune down lights when approaching other vehicles"). The same rule for
    /// the player, the traffic, the opponents and friends' cars.
    /// </summary>
    public static class HeadlightRule
    {
        /// <summary>The high beam comes on under this scene brightness (EV): past civil dusk; overcast reaches it sooner.</summary>
        public const float HighBelowEv = 5f;
        /// <summary>Dipped within this of a vehicle coming the other way or crossing, and of one driven up on from behind (m).</summary>
        public const float DipAt = 300f, BehindAt = 200f;
        /// <summary>Once dipped it stays so until the other is this much further off than it was dipped at.</summary>
        public const float Release = 1.15f;

        public enum Beam : byte { Off, Dipped, High }

        /// <param name="meeting">A vehicle is met or followed (<see cref="BeamDip.Dipped"/>).</param>
        public static Beam For(float exposureEv, bool highBeamAllowed, bool meeting = false)
        {
            if (!(exposureEv < SceneLook.BeamsBelowEv)) return Beam.Off;   // also NaN: no beams
            return highBeamAllowed && !meeting && exposureEv < HighBelowEv ? Beam.High : Beam.Dipped;
        }

        /// <summary>Whether a driver has to dip for another vehicle: it is ahead, where the high beam would reach its driver, or just beside.</summary>
        /// <param name="to">From this car to the other (m).</param>
        /// <param name="forward">This car's way, and <paramref name="otherForward"/> the other's (unit).</param>
        /// <param name="dipped">Dipped already (<see cref="Release"/>).</param>
        public static bool Meets(float2 to, float2 forward, float2 otherForward, bool dipped)
        {
            float d2 = math.lengthsq(to), reach = (math.dot(forward, otherForward) > 0.3f ? BehindAt : DipAt) * (dipped ? Release : 1f);
            if (d2 > reach * reach) return false;
            float ahead = math.dot(to, forward);
            return ahead > 0f && ahead * ahead > 0.25f * d2;   // within 60° of the nose: past it, or on the road beside, it is no longer blinded
        }
    }

    /// <summary>One driver's beam lever: down at once for another vehicle, up again when the road has been empty for a moment.</summary>
    public struct BeamDip
    {
        /// <summary>Seconds of empty road before the high beam comes back.</summary>
        public const float ClearS = 1.2f;
        float busy;
        public bool Dipped => busy > 0f;

        /// <summary><paramref name="meets"/>: <see cref="HeadlightRule.Meets"/> any vehicle now. Returns whether to dip.</summary>
        public bool Step(bool meets, float dt)
        {
            busy = meets ? ClearS : math.max(0f, busy - dt);
            return Dipped;
        }
    }
}
