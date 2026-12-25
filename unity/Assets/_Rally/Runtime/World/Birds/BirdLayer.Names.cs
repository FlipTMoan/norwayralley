using Rally.Core;
using Unity.Mathematics;

namespace Rally.World
{
    /// <summary>The birds' answer to a click (Core/AnimalPick): the birds of the last frame are posed once more and offered, nothing is kept per frame.</summary>
    public sealed partial class BirdLayer : IAnimalNames
    {
        AnimalPick asked;
        float3 lastEye, lastLook;
        double lastSeconds;
        BirdTime lastTime;

        /// <summary>The Norwegian and the English name of a species.</summary>
        public static (string no, string en) NamesOf(BirdSpecies s) => BirdNames.Of(s);

        public void Offer(AnimalPick pick)
        {
            asked = pick;
            try { Draw(lastEye, lastSeconds, lastTime, null, false, lastLook); }
            finally { asked = null; }
        }

        /// <summary>A bird posed while a click is answered; it is followed by posing it alone.</summary>
        void Offer(Group g, int k, float3 at)
        {
            var sp = g.G.Species;
            if (!asked.Near(at, BirdRules.Length(sp) * 0.5f, out float score)) return;
            var (no, en) = NamesOf(sp);
            char sex = ' ';
            if (BirdRules.Female(sp, k, g.G.Seed, date)) { sex = 'f'; no += " (hunn)"; en += " (female)"; }
            else if (BirdNames.HenOf(sp) != sp && BirdRules.ModelOf(sp, k, g.G.Seed, date) == sp) sex = 'm';   // a drake in his brown late-summer dress: not told
            asked.Take(score, no, en, at, () => PoseMember(g, ref g.M[k], (float)(lastSeconds % 100000.0), out var p, out _, out _) ? p : (float3?)null, (int)BirdNames.SpeciesOf(sp), sex);
        }

        /// <summary>A soaring eagle; followed as the nearest one drawn.</summary>
        void OfferEagle(BirdSpecies sp, float3 at)
        {
            if (!asked.Near(at, BirdRules.Span(sp) * 0.5f, out float score)) return;
            var (no, en) = NamesOf(sp);
            asked.Take(score, no, en, at, () =>
            {
                float best = 60f * 60f; float3? to = null;
                foreach (var e in EaglesDrawn) { float d = math.distancesq(e, at); if (d < best) { best = d; to = e; } }
                if (to.HasValue) at = to.Value;
                return to;
            }, (int)BirdNames.SpeciesOf(sp));
        }
    }
}
