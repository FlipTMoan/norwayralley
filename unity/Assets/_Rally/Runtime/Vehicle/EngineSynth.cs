using System;

namespace Rally.Vehicle
{
    /// <summary>
    /// Bakes an <see cref="EngineVoice"/> into short seamless loops, once per car (Unity's web player has no runtime filters
    /// or PCM streaming, so <see cref="CarAudio"/> only pitches and fades them). Pure C#, no UnityEngine: the EditMode tests
    /// and an offline renderer use the same code.
    ///
    /// Per car <see cref="Points"/> rpm points (geometric from idle to 0.9 × redline), each with three loops of a whole number
    /// of engine cycles (~0.45 s): on load heard from outside (exhaust body + rasp + intake + clatter), on load in the cabin
    /// (exhaust muffled by the bulkhead, intake and clatter louder) and off load (weak, uneven overrun pulses, darker). The
    /// pulse train is placed at the exact firing angles, then shaped by the voice's formants; each loop is filtered twice
    /// round (the second pass starts from the first pass's state), so it joins without a click. Plus the turbo whine loop,
    /// the blow-off / wastegate one-shot and backfire pops where the voice has them.
    /// </summary>
    public static class EngineSynth
    {
        public const int Rate = 22050;
        public const int Points = 4;
        public const float LoopSeconds = 0.45f;
        public const float TargetRms = 0.22f;

        public sealed class Layer
        {
            /// <summary>The loop's exact rpm (whole engine cycles in the loop): pitch = rpm / Rpm.</summary>
            public float Rpm;
            public float[] OnExt, OnCab, Off;
        }

        /// <summary>The rpm points of the layers: geometric from idle to 0.9 × redline.</summary>
        public static float[] LayerRpms(EngineVoice v)
        {
            var r = new float[Points];
            float top = v.RedlineRpm * 0.9f, ratio = top / v.IdleRpm;
            for (int i = 0; i < Points; i++) r[i] = v.IdleRpm * (float)Math.Pow(ratio, i / (double)(Points - 1));
            return r;
        }

        public static Layer[] BakeAll(EngineVoice v)
        {
            var rpms = LayerRpms(v);
            var layers = new Layer[Points];
            for (int i = 0; i < Points; i++) layers[i] = BakeLayer(v, rpms[i], i);
            return layers;
        }

        public static Layer BakeLayer(EngineVoice v, float rpm, int index)
        {
            var rng = new Rng(v.Seed * 7919UL + (ulong)index * 104729UL + 1UL);
            int n = v.FiringDeg.Length;
            double cycle = Rate * 120.0 / rpm;                      // samples per engine cycle (two crank turns)
            int k = Math.Max(1, (int)Math.Round(LoopSeconds * Rate / cycle));
            int len = (int)Math.Round(k * cycle);
            double cyc = len / (double)k;
            float exactRpm = (float)(k * Rate * 120.0 / len);

            var exc = new float[len]; var excOff = new float[len];
            var intakeImp = new float[len]; var tickImp = new float[len];
            double interval = cyc / n;
            for (int c = 0; c < k; c++)
                for (int i = 0; i < n; i++)
                {
                    double pos = (c * 720.0 + v.FiringDeg[i] + v.Jitter * 8.0 * rng.Gauss()) / 720.0 * cyc;
                    float on = v.PulseGain[i] * Math.Max(0.2f, 1f + v.Jitter * rng.Gauss());
                    float weak = v.PulseGain[i] * 0.35f * Math.Max(0f, 1f + v.Overrun * 1.2f * (rng.Next() * 2f - 1f));
                    if (rng.Next() < v.Overrun * 0.12f) weak *= 2.5f;   // an overrun burble
                    Splat(exc, pos, on); Splat(excOff, pos, weak);
                    Splat(intakeImp, pos + 0.5 * interval, 1f);
                    Splat(tickImp, pos + 0.25 * interval, 1f); Splat(tickImp, pos + 0.62 * interval, 0.8f);
                }

            var noise = new float[len];
            for (int i = 0; i < len; i++) noise[i] = rng.Next() * 2f - 1f;

            // On load.
            var body = Unit(Biquad.Lowpass(v.BodyHz, v.BodyQ).ZeroPhase(exc));
            var rasp = Unit(Biquad.Bandpass(v.RaspHz, v.RaspQ).ZeroPhase(Add(exc, Mul(noise, Env(exc, 0.0015f)), 0.5f)));
            var intake = Unit(Run(Mul(Shift(noise, len / 3), Env(intakeImp, 0.004f)), Biquad.Bandpass(v.IntakeHz, 1.0f)));
            var tick = Unit(Run(Mul(Shift(noise, len / 2), Env(tickImp, 0.0005f)), Biquad.Bandpass(v.ClatterHz, 2.5f)));
            var knock = v.Knock > 0f ? Unit(Run(Mul(Shift(noise, len / 5), Env(exc, 0.0004f)), Biquad.Bandpass(2200f, 1.0f))) : new float[len];
            var whine = new float[len];
            if (v.Whine > 0f)
            {
                double cyclesInLoop = v.WhineOrder * 2.0 * k;       // whole crank-locked cycles in the loop
                for (int i = 0; i < len; i++) whine[i] = (float)Math.Sin(2.0 * Math.PI * cyclesInLoop * i / len);
            }

            var onExt = new float[len]; var exhaust = new float[len];
            for (int i = 0; i < len; i++)
            {
                exhaust[i] = body[i] + rasp[i] * v.Rasp;
                onExt[i] = exhaust[i] + intake[i] * v.Intake * 0.7f + tick[i] * v.Clatter * 0.5f + knock[i] * v.Knock * 0.6f + whine[i] * v.Whine;
            }
            // Cabin: the bulkhead takes the exhaust's top off; intake, valve train and whine are nearer.
            var muffled = Unit(Biquad.Lowpass(380f, 0.7f).ZeroPhase(exhaust));
            var onCab = new float[len];
            for (int i = 0; i < len; i++)
                onCab[i] = muffled[i] + intake[i] * v.Intake * 0.6f + tick[i] * v.Clatter * 0.4f + knock[i] * v.Knock * 0.4f + whine[i] * v.Whine;

            // Off load: weak, uneven pulses, little intake, darker.
            var bodyOff = Unit(Biquad.Lowpass(v.BodyHz, v.BodyQ).ZeroPhase(excOff));
            var raspOff = Unit(Biquad.Bandpass(v.RaspHz * 0.8f, v.RaspQ).ZeroPhase(Add(excOff, Mul(noise, Env(excOff, 0.002f)), 0.8f)));
            var off = new float[len];
            for (int i = 0; i < len; i++)
                off[i] = bodyOff[i] + raspOff[i] * v.Rasp * 0.6f + intake[i] * v.Intake * 0.3f + tick[i] * v.Clatter * 0.8f + whine[i] * v.Whine;
            off = Biquad.Lowpass(2500f, 0.7f).ZeroPhase(off);

            return new Layer { Rpm = exactRpm, OnExt = Finish(onExt), OnCab = Finish(onCab), Off = Finish(off) };
        }

        /// <summary>Turbo whine loop (0.5 s, a whole number of cycles): the shaft's tone, its octave and a little hiss.</summary>
        public static float[] TurboWhine(EngineVoice v)
        {
            if (v.Turbo == TurboSound.None) return null;
            int len = Rate / 2;
            var rng = new Rng(v.Seed + 17UL);
            double f = Math.Round(v.TurboHz / 2.0) * 2.0;
            var noise = new float[len];
            for (int i = 0; i < len; i++) noise[i] = rng.Next() * 2f - 1f;
            var hiss = Unit(Run(noise, Biquad.Bandpass((float)Math.Min(f * 2.0, 9000.0), 1.5f)));
            var x = new float[len];
            for (int i = 0; i < len; i++)
            {
                double t = (double)i / Rate;
                x[i] = (float)(Math.Sin(2 * Math.PI * f * t) + 0.25 * Math.Sin(2 * Math.PI * 2 * f * t)) + hiss[i] * 0.35f;
            }
            return Finish(x, 0.2f);
        }

        /// <summary>
        /// The lift-off turbo one-shot: a blow-off "pssh" (BlowOff) or the 930's wastegate / compressor-surge flutter
        /// (Wastegate); null for none and for the diesel.
        /// </summary>
        public static float[] TurboRelease(EngineVoice v)
        {
            if (v.Turbo != TurboSound.BlowOff && v.Turbo != TurboSound.Wastegate) return null;
            bool flutter = v.Turbo == TurboSound.Wastegate;
            int len = (int)(Rate * (flutter ? 0.55f : 0.5f));
            var rng = new Rng(v.Seed + 29UL);
            var noise = new float[len];
            for (int i = 0; i < len; i++) noise[i] = rng.Next() * 2f - 1f;
            var hi = Unit(Biquad.Bandpass(flutter ? 1100f : 2600f, flutter ? 1.2f : 0.8f).Once(noise));
            var lo = Unit(Biquad.Bandpass(flutter ? 2400f : 1200f, 1.2f).Once(noise));
            var x = new float[len];
            double phase = 0;
            for (int i = 0; i < len; i++)
            {
                float t = (float)i / Rate;
                float attack = Math.Min(1f, t / (flutter ? 0.01f : 0.006f));
                if (flutter)
                {
                    phase += (24.0 - 12.0 * t / 0.55) / Rate;         // "stu-tu-tu" slowing from 24 to 12 Hz
                    float mod = 0.5f + 0.5f * (float)Math.Sin(2 * Math.PI * phase);
                    x[i] = attack * (float)Math.Exp(-t * 4.5f) * (hi[i] * mod * mod + lo[i] * 0.3f);
                }
                else x[i] = attack * ((float)Math.Exp(-t * 8f) * hi[i] + (float)Math.Exp(-t * 5f) * lo[i] * 0.5f);
            }
            return Peak(x, 0.8f);
        }

        /// <summary>A backfire pop (variant 0..2): a low boom ringing in the pipe and a sharp crack.</summary>
        public static float[] Pop(EngineVoice v, int variant)
        {
            int len = (int)(Rate * 0.2f);
            var rng = new Rng(v.Seed + 41UL + (ulong)variant);
            var imp = new float[len]; imp[0] = 1f; imp[1] = -0.6f;
            var boom = Unit(Biquad.Lowpass(200f + 70f * variant, 1.6f).Once(imp));
            var crackNoise = new float[len];
            for (int i = 0; i < len; i++) crackNoise[i] = (rng.Next() * 2f - 1f) * (float)Math.Exp(-i / (Rate * (0.005f + 0.002f * variant)));
            var crack = Unit(Biquad.Bandpass(1500f + 450f * variant, 0.9f).Once(crackNoise));
            var x = new float[len];
            for (int i = 0; i < len; i++) x[i] = (boom[i] + crack[i] * 0.8f) * (float)Math.Exp(-(double)i / (Rate * 0.06));
            return Peak(x, 0.9f);
        }

        // ---- the offline renderer (same mix as CarAudio) --------------------------------------------------------

        /// <summary>
        /// Plays the baked layers like CarAudio's AudioSources do (looped, pitched by rpm / layer rpm, faded by
        /// <see cref="EngineMix"/>) over a linear rpm sweep: for the offline spectra and the tests.
        /// </summary>
        public static float[] RenderSweep(EngineVoice v, Layer[] layers, float rpmFrom, float rpmTo, float seconds, float throttle, bool cabin)
        {
            int len = (int)(seconds * Rate);
            var x = new float[len];
            var pts = new float[layers.Length];
            for (int i = 0; i < layers.Length; i++) pts[i] = layers[i].Rpm;
            var w = new float[layers.Length];
            var pos = new double[layers.Length];
            for (int s = 0; s < len; s++)
            {
                float rpm = rpmFrom + (rpmTo - rpmFrom) * s / Math.Max(1, len - 1);
                float revs = (rpm - v.IdleRpm) / (v.RedlineRpm - v.IdleRpm);
                EngineMix.RpmWeights(pts, rpm, w);
                float load = EngineMix.Load(throttle, revs);
                float on = (float)Math.Sqrt(load), off = (float)Math.Sqrt(1f - load) * EngineMix.OffLevel;
                float sum = 0f;
                for (int i = 0; i < layers.Length; i++)
                {
                    var L = layers[i];
                    int n = L.OnExt.Length;
                    if (w[i] > 0f)
                    {
                        int a = (int)pos[i]; float f = (float)(pos[i] - a); int b = (a + 1) % n;
                        var main = cabin ? L.OnCab : L.OnExt;
                        float onS = main[a] + (main[b] - main[a]) * f, offS = L.Off[a] + (L.Off[b] - L.Off[a]) * f;
                        sum += w[i] * (on * onS + off * offS);
                    }
                    pos[i] += rpm / L.Rpm;
                    if (pos[i] >= n) pos[i] -= n;
                }
                x[s] = sum * EngineMix.Level(throttle, revs);
            }
            return x;
        }

        // ---- helpers -----------------------------------------------------------------------------------------

        /// <summary>A unit impulse at a fractional position, split over two samples, wrapped round the loop.</summary>
        static void Splat(float[] x, double pos, float a)
        {
            int n = x.Length;
            pos %= n; if (pos < 0) pos += n;
            int i = (int)pos; float f = (float)(pos - i);
            x[i % n] += a * (1f - f); x[(i + 1) % n] += a * f;
        }

        /// <summary>A decaying envelope following the impulses (time constant tau seconds), periodic round the loop.</summary>
        static float[] Env(float[] imp, float tau)
        {
            int n = imp.Length; var e = new float[n];
            float a = (float)Math.Exp(-1.0 / (tau * Rate)), y = 0f;
            for (int pass = 0; pass < 2; pass++)
                for (int i = 0; i < n; i++) { y = y * a + Math.Abs(imp[i]); e[i] = y; }
            return e;
        }

        static float[] Run(float[] x, Biquad f) => f.Loop(x);
        static float[] Mul(float[] a, float[] b) { var r = new float[a.Length]; for (int i = 0; i < a.Length; i++) r[i] = a[i] * b[i]; return r; }
        static float[] Add(float[] a, float[] b, float gb) { var r = new float[a.Length]; for (int i = 0; i < a.Length; i++) r[i] = a[i] + b[i] * gb; return r; }
        static float[] Shift(float[] a, int by) { int n = a.Length; var r = new float[n]; for (int i = 0; i < n; i++) r[i] = a[(i + by) % n]; return r; }

        public static float Rms(float[] x) { double s = 0; foreach (var v in x) s += v * v; return x.Length > 0 ? (float)Math.Sqrt(s / x.Length) : 0f; }

        static float[] Unit(float[] x)
        {
            float r = Rms(x);
            if (r > 1e-9f) for (int i = 0; i < x.Length; i++) x[i] /= r;
            return x;
        }

        /// <summary>Remove DC, normalise to <paramref name="rms"/>, soft-limit the peaks.</summary>
        static float[] Finish(float[] x, float rms = TargetRms)
        {
            double mean = 0; foreach (var v in x) mean += v; mean /= x.Length;
            for (int i = 0; i < x.Length; i++) x[i] -= (float)mean;
            Unit(x);
            for (int i = 0; i < x.Length; i++) x[i] = (float)Math.Tanh(x[i] * rms);
            return x;
        }

        static float[] Peak(float[] x, float peak)
        {
            float m = 0f; foreach (var v in x) m = Math.Max(m, Math.Abs(v));
            if (m > 0f) for (int i = 0; i < x.Length; i++) x[i] *= peak / m;
            return x;
        }

        /// <summary>xorshift64*; Gauss by the sum of three uniforms.</summary>
        struct Rng
        {
            ulong s;
            public Rng(ulong seed) { s = seed == 0 ? 0x9E3779B97F4A7C15UL : seed; }
            public float Next() { s ^= s >> 12; s ^= s << 25; s ^= s >> 27; return ((s * 0x2545F4914F6CDD1DUL) >> 40) * (1f / 16777216f); }
            public float Gauss() => (Next() + Next() + Next() - 1.5f) * 2f;
        }

        /// <summary>RBJ cookbook biquad.</summary>
        struct Biquad
        {
            float b0, b1, b2, a1, a2;

            public static Biquad Lowpass(float freq, float q)
            {
                double w0 = 2 * Math.PI * Math.Min(freq, Rate * 0.45f) / Rate, cs = Math.Cos(w0), alpha = Math.Sin(w0) / (2 * q), a0 = 1 + alpha;
                return new Biquad { b0 = (float)((1 - cs) / 2 / a0), b1 = (float)((1 - cs) / a0), b2 = (float)((1 - cs) / 2 / a0), a1 = (float)(-2 * cs / a0), a2 = (float)((1 - alpha) / a0) };
            }

            public static Biquad Bandpass(float freq, float q)
            {
                double w0 = 2 * Math.PI * Math.Min(freq, Rate * 0.45f) / Rate, cs = Math.Cos(w0), alpha = Math.Sin(w0) / (2 * q), a0 = 1 + alpha;
                return new Biquad { b0 = (float)(alpha / a0), b1 = 0f, b2 = (float)(-alpha / a0), a1 = (float)(-2 * cs / a0), a2 = (float)((1 - alpha) / a0) };
            }

            /// <summary>Filter a loop seamlessly: a first pass round it to settle the state, then the kept pass.</summary>
            public float[] Loop(float[] x)
            {
                var y = new float[x.Length];
                float x1 = 0f, x2 = 0f, y1 = 0f, y2 = 0f;
                for (int pass = 0; pass < 2; pass++)
                    for (int i = 0; i < x.Length; i++)
                    {
                        float x0 = x[i];
                        float y0 = b0 * x0 + b1 * x1 + b2 * x2 - a1 * y1 - a2 * y2;
                        x2 = x1; x1 = x0; y2 = y1; y1 = y0;
                        y[i] = y0;
                    }
                return y;
            }

            /// <summary>
            /// Forward then backward round the loop: no phase shift, so the pulses of every rpm layer stay where they were
            /// placed and layers pitched to the same rpm add up in phase while cross-fading (|H|² response).
            /// </summary>
            public float[] ZeroPhase(float[] x)
            {
                var y = Loop(x);
                Array.Reverse(y);
                y = Loop(y);
                Array.Reverse(y);
                return y;
            }

            /// <summary>One pass from rest (one-shots).</summary>
            public float[] Once(float[] x)
            {
                var y = new float[x.Length];
                float x1 = 0f, x2 = 0f, y1 = 0f, y2 = 0f;
                for (int i = 0; i < x.Length; i++)
                {
                    float x0 = x[i];
                    float y0 = b0 * x0 + b1 * x1 + b2 * x2 - a1 * y1 - a2 * y2;
                    x2 = x1; x1 = x0; y2 = y1; y1 = y0;
                    y[i] = y0;
                }
                return y;
            }
        }
    }

    /// <summary>How the baked engine layers are faded (pure: CarAudio and the offline renderer share it).</summary>
    public static class EngineMix
    {
        /// <summary>Off-load layers sit a little under the on-load ones.</summary>
        public const float OffLevel = 0.7f;

        /// <summary>
        /// Linear cross-fade (in log rpm) between the two rpm points around <paramref name="rpm"/>; the ends hold. Linear, not
        /// equal-power: the layers' pulses are phase-aligned (zero-phase filters, every loop starts on a firing), so the
        /// harmonics add coherently.
        /// </summary>
        public static void RpmWeights(float[] points, float rpm, float[] w)
        {
            int n = points.Length;
            for (int i = 0; i < n; i++) w[i] = 0f;
            if (rpm <= points[0]) { w[0] = 1f; return; }
            if (rpm >= points[n - 1]) { w[n - 1] = 1f; return; }
            int k = 0;
            while (k < n - 2 && rpm >= points[k + 1]) k++;
            float t = (float)(Math.Log(rpm / points[k]) / Math.Log(points[k + 1] / points[k]));
            w[k] = 1f - t; w[k + 1] = t;
        }

        /// <summary>Engine load 0..1 from the throttle; a closed throttle at idle still burns fuel to keep it running.</summary>
        public static float Load(float throttle, float revs01)
        {
            float idle = 0.4f * Math.Max(0f, 1f - revs01 * 4f);
            float l = Math.Max(throttle, idle);
            return l < 0f ? 0f : l > 1f ? 1f : l;
        }

        /// <summary>Overall engine level (before the master volume): louder with throttle and revs (audio.js:105 was 0.10 + 0.12 × throttle).</summary>
        public static float Level(float throttle, float revs01) => 0.10f + 0.12f * throttle + 0.06f * Math.Max(0f, Math.Min(1f, revs01));

        /// <summary>In a tunnel the engine is louder (×<see cref="TunnelGain"/>, ~+4.6 dB) and deeper (owner 2026-12-19).</summary>
        public const float TunnelGain = 1.7f;
        /// <summary>The share of the outside voice moved to the low-passed cabin voice in a tunnel: the bright top goes, the low note stays.</summary>
        public const float TunnelDeep = 0.65f;

        /// <summary>
        /// The on-load voices' weights and the engine's gain for the cabin view (<paramref name="cabin01"/>) and the camera's share of
        /// being in a tunnel (<paramref name="tunnel01"/>). The web player has no runtime audio filters, so "deeper" moves weight onto the
        /// baked low-passed cabin layers; ext + cab is always 1.
        /// </summary>
        public static void TunnelMix(float cabin01, float tunnel01, out float ext, out float cab, out float gain)
        {
            float c = Math.Max(0f, Math.Min(1f, cabin01)), t = Math.Max(0f, Math.Min(1f, tunnel01));
            float deep = TunnelDeep * t;
            ext = (1f - c) * (1f - deep);
            cab = 1f - ext;
            gain = 1f + (TunnelGain - 1f) * t;
        }
    }
}
