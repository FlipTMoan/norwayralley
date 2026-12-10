using System.IO;
using NUnit.Framework;
using Rally.Core;
using UnityEngine;

namespace Rally.Tests.Edit.Core
{
    /// <summary>The headlights light the road a couple of hundred metres (owner 2026-12-10): the falloff of HeadlightBeam.Lit,
    /// the C# twin of the spot path in AdditionalLights.hlsl, on a level road seen from a lamp 0.7 m up.</summary>
    public class HeadlightBeamTests
    {
        const float LampHeight = 0.7f;

        /// <summary>Light × intensity on the road straight ahead at distance d (left lamp, beam toed 1-2° out: close enough).</summary>
        static float Road(in HeadlightBeam.Setting beam, float d) =>
            beam.Intensity * HeadlightBeam.Lit(new Vector3(0, LampHeight, 0), HeadlightBeam.Forward(beam, -1), beam, new Vector3(0, 0, d), Vector3.up);

        /// <summary>The old beam (URP: 1/d² × Lambert, 170 at 200 m range) on the same road: at 20 m it was the last faint light.</summary>
        static float OldHighRoad(float d)
        {
            float d2 = d * d + LampHeight * LampHeight, f = d2 / (200f * 200f), smooth = Mathf.Clamp01(1 - f * f);
            return 170f * smooth * smooth / d2 * (LampHeight / Mathf.Sqrt(d2));
        }

        [Test]
        public void HighBeamLightsTheRoadToTwoHundredMetresAndFadesOut()
        {
            var h = HeadlightBeam.High;
            float r10 = Road(h, 10f);
            Assert.Greater(Road(h, 50f) / r10, 0.55f, "50 m");
            Assert.Greater(Road(h, 100f) / r10, 0.3f, "100 m");
            float r200 = Road(h, 200f) / r10;
            Assert.That(r200, Is.InRange(0.1f, 0.35f), "200 m: lit, but fainter");
            Assert.Greater(Road(h, 200f), 1.5f * OldHighRoad(20f), "200 m now brighter than the old beam's edge at 20 m");
            Assert.Less(Road(h, 260f), Road(h, 200f) * 0.6f, "fading past 200 m");
            Assert.AreEqual(0f, Road(h, h.Range + 1f), 1e-6f, "nothing past the range");
        }

        [Test]
        public void NoBlowOutNearTheCar()
        {
            foreach (var b in new[] { HeadlightBeam.Dipped, HeadlightBeam.High })
            {
                float r10 = Road(b, 10f);
                for (float d = 2f; d < 10f; d += 0.5f) Assert.Less(Road(b, d), 1.6f * r10, $"{d} m");
                Assert.Less(r10, 2f * OldHighRoad(10f), "10 m about as bright as before, not glaring");
            }
        }

        [Test]
        public void DippedReachesAboutNinetyMetresShorterThanHigh()
        {
            var lo = HeadlightBeam.Dipped; var hi = HeadlightBeam.High;
            float r10 = Road(lo, 10f);
            Assert.Greater(Road(lo, 60f) / r10, 0.15f, "60 m");
            Assert.Greater(Road(lo, 90f), OldHighRoad(20f), "90 m still visible");
            Assert.Less(Road(lo, 90f) / r10, 0.2f, "90 m faint");
            Assert.AreEqual(0f, Road(lo, lo.Range + 1f), 1e-6f, "dark past the range");
            foreach (float d in new[] { 50f, 100f, 150f })
                Assert.Greater(Road(hi, d), 2f * Road(lo, d), $"high beam much brighter at {d} m");
        }

        [Test]
        public void DippedStopsAtTheHorizonHighReachesAbove()
        {
            var lo = HeadlightBeam.Dipped; var hi = HeadlightBeam.High;
            // a wall facing the car, 40 m ahead, 3 m above the lamp (a house's upper floor, a tree crown)
            var p = new Vector3(0, LampHeight + 3f, 40f); var n = Vector3.back;
            float dip = lo.Intensity * HeadlightBeam.Lit(new Vector3(0, LampHeight, 0), HeadlightBeam.Forward(lo, -1), lo, p, n);
            float high = hi.Intensity * HeadlightBeam.Lit(new Vector3(0, LampHeight, 0), HeadlightBeam.Forward(hi, -1), hi, p, n);
            Assert.Greater(high, 2f * dip);
        }

        [Test]
        public void FaceOnAtRefDistanceMatchesUnityFalloffForCarPaint()
        {
            var h = HeadlightBeam.High; var lamp = new Vector3(0, LampHeight, 0); var f = HeadlightBeam.Forward(h, 0);
            float d = HeadlightBeam.RefDistance;
            float lit = HeadlightBeam.Lit(lamp, f, h, lamp + f * d, -f);
            Assert.AreEqual(1f / (d * d), lit, 0.1f / (d * d));   // URP Lit: 1/d² (window ~1, cone 1, Lambert 1)
        }

        [Test]
        public void ShaderReadsTheSameParameters()
        {
            var v = HeadlightBeam.ShaderParams;
            Assert.AreEqual(1f / (HeadlightBeam.RefDistance * HeadlightBeam.RefDistance), v.w, 1e-9f);
            Assert.AreEqual(HeadlightBeam.Wrap, v.z);
            string hlsl = File.ReadAllText("Assets/_Rally/Runtime/World/Shaders/AdditionalLights.hlsl");
            StringAssert.Contains("float4 _RallyHeadlight;", hlsl);
            StringAssert.Contains("float _RallyHeadlightCut;", hlsl);
        }
    }
}
