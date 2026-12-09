namespace Rally.Core
{
    /// <summary>
    /// Dipped and high beam (owner 2026-12-09: "at night make the car's own light stronger - langlys"). Dipped beams
    /// (nærlys) show once it is dark enough (<see cref="SceneLook.BeamsBelowEv"/>); the high beam (fjernlys/langlys) comes on
    /// by itself when it is properly dark, deep dusk and night, unless the player turned it off (B).
    /// </summary>
    public static class HeadlightRule
    {
        /// <summary>The high beam comes on under this scene brightness (EV): past civil dusk; overcast reaches it sooner.</summary>
        public const float HighBelowEv = 5f;

        public enum Beam : byte { Off, Dipped, High }

        public static Beam For(float exposureEv, bool highBeamAllowed)
        {
            if (!(exposureEv < SceneLook.BeamsBelowEv)) return Beam.Off;   // also NaN: no beams
            return highBeamAllowed && exposureEv < HighBelowEv ? Beam.High : Beam.Dipped;
        }
    }
}
