using UnityEngine;

namespace Rally.Core
{
    /// <summary>
    /// How much of the plants' light of 2026-12-26 is drawn (Rally/Verge and Rally/Tree, the global <c>_NatureLess</c>): 0 all of it (also when unset), 1 without what
    /// reads the ground under every plant (phones, and QUALITY from its snow-detail step on), 2 none (<c>&amp;naturelook=0</c>, to compare; the colours of the textures stay).
    /// </summary>
    public static class NatureLook
    {
        public static bool Off, Phone;
        static readonly int LessId = Shader.PropertyToID("_NatureLess");

        public static int Less(int qualityStep) => Off ? 2 : Phone || !QualityLadder.IsOn(QualityFeature.SnowDetail, qualityStep) ? 1 : 0;
        public static void Apply() => Shader.SetGlobalFloat(LessId, Less(QualityLadder.Current));
    }
}
