using System;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using Rally.Core;
using Rally.Traffic;
using Unity.Mathematics;

namespace Rally.Tests.Edit.Traffic
{
    /// <summary>Trains heard with the engine off (owner 2026-12-26; Rally.Traffic.TrainPass, Core/TrainNoise).</summary>
    public class TrainPassTests
    {
        [Test]
        public void LoudNearAndFastALineNotAPointAndNothingFarOff()
        {
            float near = TrainPass.Level(12f, 25f, 105f, false); Assert.Greater(near, 0.4f); Assert.Greater(near, 1.6f * TrainPass.Level(12f, 12f, 105f, false)); Assert.AreEqual(0f, TrainPass.Level(12f, 0f, 105f, false));
            Assert.Greater(TrainPass.Level(60f, 25f, 200f, false), 1.3f * TrainPass.Level(60f, 25f, 40f, false), "a long train falls off slower"); Assert.Greater(TrainPass.Level(20f, 0f, 147f, true), 0.05f, "a diesel engine at a station");
            Assert.That(TrainPass.Level(600f, 25f, 196f, false), Is.InRange(0.01f, 0.12f), "the night train far off"); Assert.AreEqual(0f, TrainPass.Level(TrainPass.Reach, 60f, 211f, false));
            for (float d = 0; d < 1900; d += 3) { Assert.LessOrEqual(TrainPass.Level(d, 58f, 211f, false), 1f); Assert.LessOrEqual(TrainPass.Level(d + 3, 30f, 105f, false), TrainPass.Level(d, 30f, 105f, false) + 1e-6f); }
            Assert.Greater(TrainPass.Pitch(35f, 35f), 1.15f * TrainPass.Pitch(35f, -35f)); Assert.AreEqual(1f, TrainPass.Bright(10f)); Assert.AreEqual(0f, TrainPass.Bright(500f)); Assert.Less(TrainPass.Bell(8f), 0.25f); Assert.AreEqual(0f, TrainPass.Bell(200f));
        }

        static float[] Loop(OutsideKind k, bool far) => OutsideSound.Loop(k, far);

        [Test]
        public void TheLoopsHaveNoSeamAndTheFarOnesFewHighTones()
        {
            float Step(float[] x) { double s = 0; for (int i = 1; i < x.Length; i++) s += math.abs(x[i] - x[i - 1]); return (float)(s / (x.Length - 1)); }
            foreach (var kind in new[] { OutsideKind.Train, OutsideKind.Diesel, OutsideKind.Bell })
            {
                var near = Loop(kind, false); var far = Loop(kind, true); if (kind != OutsideKind.Bell) Assert.Greater(Step(near), 1.8f * Step(far), kind.ToString());
                foreach (var x in new[] { near, far })
                {
                    double e = 0; foreach (var v in x) { Assert.IsFalse(float.IsNaN(v)); e += v * v; }
                    Assert.AreEqual(0.2f, (float)Math.Sqrt(e / x.Length), 0.02f); if (kind != OutsideKind.Bell) Assert.Less(math.abs(x[0] - x[x.Length - 1]), 7f * Step(x), "the end runs into the start");
                }
            }
            var path = Environment.GetEnvironmentVariable("RALLY_TRAIN_WAV"); if (!string.IsNullOrEmpty(path)) Preview(path);
        }

        /// <summary>To listen to: a local train at 80 km/h 15 m off, a fast one at 200 km/h 40 m off, the night train at 90 km/h 600 m off, a diesel train through a station at 40 km/h 6 m off; a second of quiet between.</summary>
        static void Preview(string path)
        {
            float At(float[] x, float i) { int k = (int)i; return math.lerp(x[k], x[(k + 1) % x.Length], i - k); }
            const int R = 44100; var l = new List<short>(); var loops = new Dictionary<(OutsideKind, bool), float[]>(); float[] Of(OutsideKind k, bool far) { if (!loops.TryGetValue((k, far), out var x)) loops[(k, far)] = x = Loop(k, far); return x; }
            foreach (var (kmh, side, length, diesel, T) in new[] { (80f, 15f, 86f, false, 16f), (200f, 40f, 108f, false, 14f), (90f, 600f, 196f, false, 20f), (40f, 6f, 147f, true, 30f) })
            {
                float v = kmh / 3.6f, a = 0f, b = 0f; var near = Of(diesel ? OutsideKind.Diesel : OutsideKind.Train, false); var far = Of(diesel ? OutsideKind.Diesel : OutsideKind.Train, true);
                for (int i = 0; i < (int)(T * R); i++)
                {
                    float t = i / (float)R, mid = (t - T / 2f) * v, x = mid - math.clamp(mid, -length / 2f, length / 2f), d = math.sqrt(x * x + side * side), level = 0.9f * TrainPass.Level(d, v, length, diesel) * math.saturate(t * 2f) * math.saturate((T - t) * 2f),
                        w = TrainPass.Bright(d), p = TrainPass.Pitch(v, -v * x / d), pan = 0.5f + 0.425f * x / d;
                    a = (a + 0.5f * p) % near.Length; b = (b + 0.25f * p) % far.Length; float y = 1.9f * level * (math.sqrt(w) * At(near, a) + math.sqrt(1f - w) * At(far, b));
                    l.Add((short)(math.clamp(y * math.sqrt(1f - pan) * 1.4f, -1f, 1f) * 32000)); l.Add((short)(math.clamp(y * math.sqrt(pan) * 1.4f, -1f, 1f) * 32000));
                }
                for (int i = 0; i < 2 * R; i++) l.Add(0);
            }
            using var o = new BinaryWriter(File.Create(path)); int n = l.Count * 2; var A = System.Text.Encoding.ASCII;
            o.Write(A.GetBytes("RIFF")); o.Write(36 + n); o.Write(A.GetBytes("WAVEfmt ")); o.Write(16); o.Write((short)1); o.Write((short)2); o.Write(R); o.Write(R * 4); o.Write((short)4); o.Write((short)16); o.Write(A.GetBytes("data")); o.Write(n); foreach (var s in l) o.Write(s);
        }
    }
}
