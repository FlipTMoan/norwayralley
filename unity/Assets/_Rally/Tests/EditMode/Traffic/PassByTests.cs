using System;
using System.IO;
using NUnit.Framework;
using Rally.Core;
using Rally.Traffic;
using Rally.World;
using Unity.Mathematics;

namespace Rally.Tests.Edit.Traffic
{
    /// <summary>The hum of passing cars (owner 2026-12-26: "should be heard when engine is off"; Rally.Traffic.PassBy).</summary>
    public class PassByTests
    {
        [Test]
        public void ItIsHeardWithTheEngineOffAndHardlyOverTheCarsOwn()
        {
            Assert.AreEqual(1f, OutsideSound.Ear(true, 0f)); Assert.Less(OutsideSound.Ear(false, 0f), 0.35f); Assert.Greater(OutsideSound.Ear(false, 0f), 0f);
            Assert.AreEqual(0f, OutsideSound.Ear(false, 20f)); Assert.Greater(OutsideSound.Ear(true, 3f), 0.9f, "rolling with the engine off");
        }

        [Test]
        public void LouderNearerFasterAndHeavierSilentFarOffAndStanding()
        {
            float near = PassBy.Level(5f, 22f, 1500f);
            Assert.Greater(near, 0.5f); Assert.Greater(near, 3f * PassBy.Level(40f, 22f, 1500f)); Assert.Greater(PassBy.Level(40f, 22f, 1500f), 0.05f, "heard at 40 m");
            Assert.Greater(near, 1.8f * PassBy.Level(5f, 11f, 1500f)); Assert.Greater(PassBy.Level(20f, 22f, 12000f), 1.3f * PassBy.Level(20f, 22f, 1500f));
            Assert.AreEqual(0f, PassBy.Level(5f, 0f, 1500f)); Assert.AreEqual(0f, PassBy.Level(PassBy.Reach, 30f, 1500f));
            for (float d = 0f; d < 300f; d += 1f) { Assert.LessOrEqual(PassBy.Level(d, 40f, 20000f), 1f); Assert.LessOrEqual(PassBy.Level(d + 1f, 22f, 1500f), PassBy.Level(d, 22f, 1500f) + 1e-6f); }
        }

        [Test]
        public void TheToneFallsAsItGoesByAndDullsFarOff()
        {
            Assert.Greater(PassBy.Pitch(22f, 22f), 1.1f * PassBy.Pitch(22f, -22f)); Assert.Greater(PassBy.Pitch(30f, 0f), PassBy.Pitch(12f, 0f));
            Assert.AreEqual(1f, PassBy.Bright(5f)); Assert.AreEqual(0f, PassBy.Bright(200f));
        }

        [Test]
        public void APlaneIsLoudUnderATakeOffAndARumbleHighUpAndItsSoundComesLate()
        {
            Assert.Greater(AirSound.Level(500f, 1f), 0.9f); Assert.Greater(AirSound.Level(2500f, 1f), 0.2f); Assert.Less(AirSound.Level(10500f, 0.6f), 0.06f); Assert.Greater(AirSound.Level(10500f, 0.6f), 0.01f);
            Assert.AreEqual(0f, AirSound.Level(AirSound.Reach, 1f)); Assert.AreEqual(0f, AirSound.Bright(5000f)); Assert.AreEqual(1f, AirSound.Bright(300f));
            Assert.Greater(AirSound.Pitch(80f), 1.2f); Assert.Less(AirSound.Pitch(-80f), 0.85f); Assert.AreEqual(3f, AirSound.Delay(990f), 0.01f);
        }

        [Test]
        public void TheLoopHasNoSeamAndTheFarOneNoHighTones()
        {
            var near = OutsideSound.Loop(OutsideKind.Tyres, false); var far = OutsideSound.Loop(OutsideKind.Tyres, true);
            float Step(float[] x) { double s = 0; for (int i = 1; i < x.Length; i++) s += math.abs(x[i] - x[i - 1]); return (float)(s / (x.Length - 1)); }
            foreach (var x in new[] { near, far })
            {
                double e = 0; foreach (var v in x) e += v * v;
                Assert.AreEqual(0.2f, (float)Math.Sqrt(e / x.Length), 0.01f); Assert.Less(math.abs(x[0] - x[x.Length - 1]), 6f * Step(x), "the end runs into the start");
            }
            int bytes = 0; foreach (OutsideKind k in Enum.GetValues(typeof(OutsideKind))) foreach (bool d in new[] { false, true }) bytes += 4 * OutsideSound.Loop(k, d).Length;
            Assert.Less(bytes, 2 * 1024 * 1024, "all loops in memory");
            // A preview to listen to (RALLY_PASS_WAV): a car at 80 km/h 5 m off, a lorry at 70, a car at 45 across the street 14 m off, one at 100 on a road 60 m away; then a plane taking off over the road.
            var path = Environment.GetEnvironmentVariable("RALLY_PASS_WAV"); if (string.IsNullOrEmpty(path)) return;
            float At(float[] x, float i) { int k = (int)i; return math.lerp(x[k], x[(k + 1) % x.Length], i - k); }
            const int R = 44100; var l = new System.Collections.Generic.List<short>();
            foreach (var (kmh, side, mass) in new[] { (80f, 5f, 1500f), (70f, 6f, 14000f), (45f, 14f, 1500f), (100f, 60f, 1500f) })
            {
                float v = kmh / 3.6f, a = 0f, b = 0f, T = 9f;
                for (int i = 0; i < (int)(T * R); i++)
                {
                    float x = (i / (float)R - T / 2f) * v, d = math.sqrt(x * x + side * side), level = 0.9f * PassBy.Level(d, v, mass), w = PassBy.Bright(d), p = PassBy.Pitch(v, -v * x / d), pan = 0.5f + 0.425f * x / d;
                    a = (a + 0.5f * p) % near.Length; b = (b + 0.25f * p) % far.Length;
                    float y = 1.9f * level * (math.sqrt(w) * At(near, a) + math.sqrt(1f - w) * At(far, b));
                    l.Add((short)(math.clamp(y * math.sqrt(1f - pan) * 1.4f, -1f, 1f) * 32000)); l.Add((short)(math.clamp(y * math.sqrt(pan) * 1.4f, -1f, 1f) * 32000));
                }
            }
            var jn = OutsideSound.Loop(OutsideKind.Jet, false); var jf = OutsideSound.Loop(OutsideKind.Jet, true);   // a take-off 450 m over the road at 80 m/s
            {
                float a = 0f, b = 0f, v = 80f, T = 34f;
                for (int i = 0; i < (int)(T * R); i++)
                {
                    float x = (i / (float)R - 12f) * v, d = math.sqrt(x * x + 450f * 450f), level = 0.9f * AirSound.Level(d, 1f) * math.saturate(i / (float)R) * math.saturate(T - i / (float)R), w = AirSound.Bright(d), p = AirSound.Pitch(-v * x / d), pan = 0.5f + 0.3f * x / d;
                    a = (a + 0.25f * p) % jn.Length; b = (b + 0.25f * p) % jf.Length;
                    float y = 1.9f * level * (math.sqrt(w) * At(jn, a) + math.sqrt(1f - w) * At(jf, b));
                    l.Add((short)(math.clamp(y * math.sqrt(1f - pan) * 1.4f, -1f, 1f) * 32000)); l.Add((short)(math.clamp(y * math.sqrt(pan) * 1.4f, -1f, 1f) * 32000));
                }
            }
            using (var o = new BinaryWriter(File.Create(path)))
            {
                int n = l.Count * 2;
                o.Write(System.Text.Encoding.ASCII.GetBytes("RIFF")); o.Write(36 + n); o.Write(System.Text.Encoding.ASCII.GetBytes("WAVEfmt ")); o.Write(16); o.Write((short)1); o.Write((short)2); o.Write(R); o.Write(R * 4); o.Write((short)4); o.Write((short)16);
                o.Write(System.Text.Encoding.ASCII.GetBytes("data")); o.Write(n); foreach (var s in l) o.Write(s);
            }
        }
    }
}
