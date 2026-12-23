using System;
using System.Collections.Generic;
using NUnit.Framework;
using Rally.Vehicle;

namespace Rally.Tests.Edit.Vehicle
{
    /// <summary>
    /// The per-car engine voices (EngineVoice / EngineSynth / EngineMix): every car has its own believable recipe, the turbo
    /// cars a turbo, the baked loops hold whole engine cycles and join without a click, the firing order is what you hear,
    /// and the cross-fade weights are sane.
    /// </summary>
    public class EngineVoiceTests
    {
        static IEnumerable<CarKind> AllKinds => (CarKind[])Enum.GetValues(typeof(CarKind));

        [Test]
        public void InATunnelTheEngineIsDeeperAndLouder()
        {
            EngineMix.TunnelMix(0f, 0f, out float ext0, out float cab0, out float g0);
            Assert.AreEqual(1f, ext0, 1e-5f); Assert.AreEqual(0f, cab0, 1e-5f); Assert.AreEqual(1f, g0, 1e-5f);   // outside: as before
            EngineMix.TunnelMix(0f, 1f, out float ext1, out float cab1, out float g1);
            Assert.Greater(cab1, 0.5f, "deeper: most of the outside voice moves to the low-passed layers");
            Assert.AreEqual(1f, ext1 + cab1, 1e-5f, "no level change from the timbre shift itself");
            Assert.AreEqual(EngineMix.TunnelGain, g1, 1e-5f);
            Assert.Greater(20f * Math.Log10(g1), 4f, "louder by more than 4 dB");
            EngineMix.TunnelMix(1f, 1f, out float extC, out float cabC, out _);
            Assert.AreEqual(0f, extC, 1e-5f); Assert.AreEqual(1f, cabC, 1e-5f);   // the cabin view stays the cabin voice
            float last = 1f;
            for (float t = 0f; t <= 1.0001f; t += 0.1f)
            {
                EngineMix.TunnelMix(0f, t, out float e, out _, out float g);
                Assert.LessOrEqual(e, last + 1e-6f, "the walls close in smoothly"); last = e;
                Assert.GreaterOrEqual(g, 1f);
            }
        }

        [Test]
        public void EveryCarHasItsOwnVoice()
        {
            foreach (var k in AllKinds)
            {
                var v = EngineVoice.For(k);
                Assert.AreEqual(k, v.Kind, $"{k}: voice for another car");
                Assert.AreEqual(v.Cylinders, v.FiringDeg.Length, $"{k}: one firing per cylinder per cycle");
                Assert.AreEqual(v.Cylinders, v.PulseGain.Length, k.ToString());
                for (int i = 0; i < v.FiringDeg.Length; i++)
                {
                    Assert.That(v.FiringDeg[i], Is.InRange(0f, 719.9f), k.ToString());
                    if (i > 0) Assert.Greater(v.FiringDeg[i], v.FiringDeg[i - 1], $"{k}: firing angles in order");
                }
                Assert.IsFalse(string.IsNullOrEmpty(v.Engine), k.ToString());
            }
        }

        [Test]
        public void FiringFrequencyIsBelievableAtIdleAndRedline()
        {
            foreach (var k in AllKinds)
            {
                var v = EngineVoice.For(k);
                Assert.That(v.IdleRpm, Is.InRange(600f, 1200f), $"{k} idle rpm");
                Assert.That(v.RedlineRpm, Is.InRange(4000f, 9500f), $"{k} redline rpm");
                Assert.That(v.FiringHz(v.IdleRpm), Is.InRange(20f, 95f), $"{k} firing at idle");
                Assert.That(v.FiringHz(v.RedlineRpm), Is.InRange(150f, 900f), $"{k} firing at the redline");
                // The sim's range maps onto the sounding range (the JS 911 revs to 12 000 in the game, sounds to 7 200).
                var spec = CarSpec.For(k);
                Assert.AreEqual(v.IdleRpm, v.SoundRpm(spec.Idle, spec.Idle, spec.Redline), 0.5f, k.ToString());
                Assert.AreEqual(v.RedlineRpm, v.SoundRpm(spec.Redline, spec.Idle, spec.Redline), 0.5f, k.ToString());
            }
            Assert.AreEqual(4000f * 6f / 120f, EngineVoice.Carrera.FiringHz(4000f), 1e-3f, "flat-six: 3 firings per turn");
        }

        [Test]
        public void TurboCarsHaveATurboLayer()
        {
            foreach (var k in AllKinds)
            {
                var v = EngineVoice.For(k);
                if (CarSpec.For(k).TurboLag > 0f)
                {
                    Assert.AreNotEqual(TurboSound.None, v.Turbo, $"{k} has a turbo in the sim");
                    Assert.IsNotNull(EngineSynth.TurboWhine(v), $"{k} turbo whine");
                    Assert.IsNotNull(EngineSynth.TurboRelease(v), $"{k} blow-off / wastegate");
                    Assert.Greater(v.TurboGain, 0f, k.ToString());
                }
                if (v.Turbo == TurboSound.None) Assert.IsNull(EngineSynth.TurboWhine(v), $"{k}: no turbo, no whine");
            }
            Assert.AreEqual(TurboSound.Wastegate, EngineVoice.Turbo930.Turbo);
            Assert.AreEqual(TurboSound.BlowOff, EngineVoice.Volvo240.Turbo);
            Assert.AreEqual(TurboSound.Diesel, EngineVoice.Ranger.Turbo, "the Ranger's 3.2 is a turbo-diesel");
            Assert.Greater(EngineVoice.Mv6.Pops, 0.5f, "the Group B car pops on lift-off");
        }

        [Test]
        public void NoTwoCarsShareTheSameRecipe()
        {
            var seen = new Dictionary<string, CarKind>();
            foreach (var k in AllKinds)
            {
                var v = EngineVoice.For(k);
                string key = $"{v.Layout}|{v.IdleRpm}|{v.RedlineRpm}|{v.BodyHz}|{v.RaspHz}|{v.Rasp}|{v.IntakeHz}|{v.Intake}|{v.ClatterHz}|{v.Clatter}|{v.Turbo}";
                Assert.IsFalse(seen.ContainsKey(key), $"{k} sounds like {(seen.ContainsKey(key) ? seen[key].ToString() : "")}");
                seen[key] = k;
            }
            Assert.AreEqual(EngineLayout.FlatSix, EngineVoice.Carrera.Layout);
            Assert.AreEqual(EngineLayout.InlineFour, EngineVoice.Volvo240.Layout);
            Assert.AreEqual(EngineLayout.VSixNinety, EngineVoice.Mv6.Layout);
            Assert.AreEqual(EngineLayout.VwFlatFour, EngineVoice.Baja.Layout);
            Assert.AreEqual(EngineLayout.VTwelve, EngineVoice.AventadorSvj.Layout);
            Assert.AreEqual(EngineLayout.InlineFive, EngineVoice.QuattroS1.Layout);
            Assert.AreEqual(EngineLayout.FlatTwelve, EngineVoice.Testarossa.Layout);
            Assert.AreEqual(EngineLayout.VSixDino, EngineVoice.Stratos.Layout);
        }

        [Test]
        public void BakedLoopsHoldWholeCyclesAndJoinWithoutAClick()
        {
            int total = 0;
            foreach (var v in new[] { EngineVoice.Volvo240, EngineVoice.Mv6, EngineVoice.Baja })
            {
                var layers = EngineSynth.BakeAll(v);
                Assert.AreEqual(EngineSynth.Points, layers.Length);
                for (int i = 0; i < layers.Length; i++)
                {
                    var L = layers[i];
                    double cycles = L.Rpm * L.OnExt.Length / (EngineSynth.Rate * 120.0);
                    Assert.AreEqual(Math.Round(cycles), cycles, 1e-3, $"{v.Kind} layer {i}: whole engine cycles");
                    Assert.That(L.OnExt.Length / (float)EngineSynth.Rate, Is.InRange(0.3f, 0.65f), "loop length");
                    if (i > 0) Assert.Greater(L.Rpm, layers[i - 1].Rpm);
                    foreach (var clip in new[] { L.OnExt, L.OnCab, L.Off })
                    {
                        Assert.AreEqual(L.OnExt.Length, clip.Length);
                        float maxStep = 0f, peak = 0f;
                        for (int s = 1; s < clip.Length; s++) { maxStep = Math.Max(maxStep, Math.Abs(clip[s] - clip[s - 1])); peak = Math.Max(peak, Math.Abs(clip[s])); }
                        float seam = Math.Abs(clip[0] - clip[clip.Length - 1]);
                        Assert.LessOrEqual(seam, maxStep + 1e-4f, $"{v.Kind} layer {i}: the loop's seam is no bigger than a step inside it");
                        Assert.LessOrEqual(peak, 1f);
                        Assert.That(EngineSynth.Rms(clip), Is.InRange(0.1f, 0.3f), "normalised");
                    }
                    total += 3 * L.OnExt.Length;
                }
            }
            Assert.Less(total / 3, 200000, "bounded memory per car (samples)");
        }

        [Test]
        public void TheFiringOrderIsWhatYouHear()
        {
            foreach (var v in new[] { EngineVoice.Carrera, EngineVoice.Volvo240, EngineVoice.Ranger, EngineVoice.Renault5, EngineVoice.QuattroS1, EngineVoice.Testarossa, EngineVoice.Stratos })
            {
                var layers = EngineSynth.BakeAll(v);
                const float rpm = 3000f;
                var x = EngineSynth.RenderSweep(v, layers, rpm, rpm, 1f, 1f, false);
                float fire = v.FiringHz(rpm), half = rpm / 120f;
                float atFire = Dft(x, fire), best = 0f;
                for (int k = 1; half * k < 1500f; k++) best = Math.Max(best, Dft(x, half * k));
                Assert.GreaterOrEqual(atFire, 0.5f * best, $"{v.Kind}: the firing frequency is among the strongest partials");
                Assert.Less(Dft(x, fire * 1.23f), 0.2f * atFire, $"{v.Kind}: between the orders it is quiet");
            }
        }

        [Test]
        public void TheV12FiresEvery60DegreesAndScreamsOnItsSixthOrder()
        {
            var v = EngineVoice.AventadorSvj;
            for (int i = 0; i < 12; i++) Assert.AreEqual(i * 60f, v.FiringDeg[i], 1e-3f, "even firing");
            Assert.Greater(v.Pops, 0.5f, "crackle on lift-off");
            var layers = EngineSynth.BakeAll(v);
            foreach (var rpm in new[] { 4000f, 6500f, 8500f })
            {
                var x = EngineSynth.RenderSweep(v, layers, rpm, rpm, 1f, 1f, false);
                float turn = rpm / 60f, sixth = Dft(x, 6f * turn), third = Dft(x, 3f * turn);
                foreach (var o in new[] { 0.5f, 1f, 1.5f, 2f, 3f, 4.5f, 9f, 12f, 18f }) Assert.Less(Dft(x, o * turn), sixth, $"order {o} at {rpm}");
                foreach (var o in new[] { 0.5f, 1.5f, 2f, 4.5f }) Assert.Less(Dft(x, o * turn), third, $"the banks' third order over order {o} at {rpm}");
            }
        }

        /// <summary>Two twelves, one firing order: the flat-twelve has to stay deep and round where the Lamborghini screams.</summary>
        [Test]
        public void TheFlatTwelveIsRounderThanTheV12()
        {
            float Centroid(EngineVoice v)
            {
                float rpm = v.RedlineRpm * 0.9f, turn = rpm / 60f; double e = 0, ef = 0;
                var x = EngineSynth.RenderSweep(v, EngineSynth.BakeAll(v), rpm, rpm, 1f, 1f, false);
                for (int o = 1; o * turn < 6000f; o++) { double a = Dft(x, o * turn); e += a * a; ef += a * a * o * turn; }
                return (float)(ef / e);
            }
            float flat = Centroid(EngineVoice.Testarossa), vee = Centroid(EngineVoice.AventadorSvj);
            Assert.Less(flat, vee * 0.7f, $"Testarossa {flat:F0} Hz, Aventador {vee:F0} Hz");
        }

        [Test]
        public void CrossFadeWeights()
        {
            var pts = new[] { 900f, 1700f, 3200f, 6100f };
            var w = new float[4];
            EngineMix.RpmWeights(pts, 800f, w); Assert.AreEqual(1f, w[0]);
            EngineMix.RpmWeights(pts, 7000f, w); Assert.AreEqual(1f, w[3]);
            foreach (var r in new[] { 1000f, 2500f, 3200f, 5000f })
            {
                EngineMix.RpmWeights(pts, r, w);
                Assert.AreEqual(1f, w[0] + w[1] + w[2] + w[3], 1e-4f, $"weights at {r}");
            }
            Assert.Greater(EngineMix.Load(0f, 0f), 0.2f, "an idling engine is lightly loaded");
            Assert.AreEqual(0f, EngineMix.Load(0f, 0.6f), "a closed throttle high in the revs is overrun");
            Assert.Greater(EngineMix.Level(1f, 1f), EngineMix.Level(0f, 0f));
        }

        static float Dft(float[] x, float f)
        {
            double re = 0, im = 0, w = 2 * Math.PI * f / EngineSynth.Rate;
            for (int i = 0; i < x.Length; i++)
            {
                double win = 0.5 - 0.5 * Math.Cos(2 * Math.PI * i / (x.Length - 1));
                re += x[i] * win * Math.Cos(w * i); im += x[i] * win * Math.Sin(w * i);
            }
            return (float)Math.Sqrt(re * re + im * im);
        }
    }
}
