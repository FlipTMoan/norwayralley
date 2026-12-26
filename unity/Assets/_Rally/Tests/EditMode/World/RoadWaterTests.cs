using System.IO;
using NUnit.Framework;
using Rally.Core;
using Unity.Mathematics;
using UnityEngine;

namespace Rally.Tests.Edit
{
    /// <summary>Where puddles may lie on a road, how they fill and dry (Core/RoadWater), and that Rally/Road uses the same numbers.</summary>
    public class RoadWaterTests
    {
        const float Mean = 0.5f;
        static float Depth(float fill, float rut = 0f, float edge = 0f, bool kerbed = false, float fall = 0f, float out01 = 0.5f, float grade = 0f, float noise = Mean, float place = 1f)
            => RoadWater.DepthMm(fill, rut, edge, kerbed, fall, out01, grade, noise, place);

        [Test]
        public void RainFillsThePuddlesAndTheyOutlastTheRain()
        {
            float f = 0f;
            for (int i = 0; i < 600; i++) f = RoadWater.Fill(f, 2f, 10f, 1f);
            Assert.Greater(f, 0.95f, "ten minutes of steady rain");
            float drizzle = 0f;
            for (int i = 0; i < 3600; i++) drizzle = RoadWater.Fill(drizzle, 0.4f, 10f, 1f);
            Assert.That(drizzle, Is.InRange(0.1f, 0.4f), "drizzle never fills them");
            float after = f;
            for (int i = 0; i < 600; i++) after = RoadWater.Fill(after, 0f, 10f, 1f);
            Assert.That(after, Is.InRange(0.5f, 0.9f), "ten minutes after the rain they are still there");
            for (int i = 0; i < 3000; i++) after = RoadWater.Fill(after, 0f, 10f, 1f);
            Assert.AreEqual(0f, after, 1e-4f, "an hour later the road is dry");
            Assert.AreEqual(0f, RoadWater.Fill(0f, 0f, 10f, 10f), "a dry day");
            Assert.AreEqual(0.6f, RoadWater.Fill(0.6f, 0f, -5f, 600f), 1e-5f, "frost holds them");
            Assert.AreEqual(0.6f, RoadWater.Fill(0.6f, 0f, float.NaN, 0f), 1e-5f);
            Assert.AreEqual(1f, RoadWater.Frozen(-5f)); Assert.AreEqual(0f, RoadWater.Frozen(1f)); Assert.AreEqual(0f, RoadWater.Frozen(float.NaN));
        }

        [Test]
        public void NoneOnADryRoadWhateverTheHollow()
        {
            for (float noise = 0f; noise <= 0.85f; noise += 0.05f) Assert.Less(Depth(0f, 1f, 0f, false, 0f, 0.5f, 0f, noise), 0f, $"noise {noise}");   // (the noise is under 0.85 on all but 1 % of the road)
        }

        [Test]
        public void DeepestInTheRutsAndByTheKerbOnTheLowSide()
        {
            Assert.Greater(Depth(1f, rut: 1f), Depth(1f), "a wheel track");
            Assert.Greater(Depth(1f, edge: 1f, kerbed: true, out01: 1f), Depth(1f, edge: 1f, out01: 1f), "a kerb holds the water, an open edge lets it off");
            float low = Depth(1f, edge: 1f, kerbed: true, fall: 0.05f, out01: 1f), high = Depth(1f, edge: 1f, kerbed: true, fall: -0.05f, out01: 1f);
            Assert.Greater(low, high + 8f, "a banked road: by the low kerb, none by the high one");
            Assert.Less(high, 0f);
            for (float noise = 0f; noise <= 0.85f; noise += 0.05f) Assert.Less(Depth(1f, out01: 0f, noise: math.min(noise, 0.85f)), Depth(1f, out01: 0.5f, noise: noise) - 4f, "the middle of the road drains");
            Assert.Less(Depth(1f, out01: 0f, noise: 0.85f), 0f, "none on the crown");
            Assert.Less(Depth(1f, rut: 1f, noise: 0.75f, place: 0f), Depth(1f, rut: 1f, noise: 0.75f) - 8f, "a sound stretch has far fewer than a worn one");
        }

        [Test]
        public void WaterRunsOffAHill()
        {
            Assert.Greater(Depth(1f, rut: 1f, noise: 0.62f), 0f, "a level road");
            for (float noise = 0f; noise <= 0.85f; noise += 0.05f) Assert.Less(Depth(1f, rut: 1f, noise: noise, grade: 0.04f), 0f, $"none on a steep stretch, noise {noise}");
            Assert.AreEqual(Depth(1f, grade: 0.06f), Depth(1f, grade: -0.06f), 1e-5f, "up or down alike");
        }

        [Test]
        public void DriesFromTheEdgesInward()
        {
            // Along a rut the hollows vary: the width of road under water only shrinks as the fill falls, and what is left lies where it was deepest.
            float Edge(float fill) { for (float n = 0f; n <= 1f; n += 0.001f) if (Depth(fill, rut: 1f, noise: n) > 0f) return n; return 2f; }
            float before = 0f;
            for (float fill = 1f; fill > 0.05f; fill -= 0.05f) { float e = Edge(fill); Assert.GreaterOrEqual(e, before, $"fill {fill}"); before = e; }
        }

        [Test]
        public void TheShaderHasTheSameNumbers()
        {
            string s = File.ReadAllText(Path.Combine(Application.dataPath, "_Rally/Runtime/World/Shaders/Road.shader"));
            int a = s.IndexOf("float PuddleMm(");
            Assert.Greater(a, 0);
            string body = s.Substring(a, s.IndexOf('}', a) - a);
            string N(float v) => v.ToString(System.Globalization.CultureInfo.InvariantCulture);
            foreach (var part in new[]
            {
                $"return {N(RoadWater.FullMm)} - {N(RoadWater.FullMm - RoadWater.EmptyMm)} * (1 - fill) * (1 - fill)", $"+ {N(RoadWater.RutMm)} * rut *", $"? {N(RoadWater.KerbMm)} : {N(RoadWater.EdgeMm)}) * edge",
                $"+ {N(RoadWater.LeanMm)} * low * out01", $"* {N(RoadWater.NoiseMm)} - {N(RoadWater.GradeMm)} * smoothstep({N(RoadWater.GradeFrom)}, {N(RoadWater.GradeTo)}, abs(grade))",
                $"- {N(RoadWater.CrownMm)} * (1 - smoothstep(0, 0.35, out01)) - {N(RoadWater.SoundMm)} * (1 - smoothstep(0.35, 0.65, place))",
            }) StringAssert.Contains(part, body);
        }
    }
}
