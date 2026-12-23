using System;
using System.Collections.Generic;
using NUnit.Framework;
using Rally.Core;
using Rally.World;
using Unity.Mathematics;

namespace Rally.Tests.World
{
    /// <summary>Trout on the lakes (tasks/plan_20261223_wind_and_trout.md): "the odd trout jumping now and then" (owner 2026-12-23).</summary>
    public class TroutTests
    {
        static readonly DateTime July = new DateTime(2026, 7, 15), October = new DateTime(2026, 10, 10), December = new DateTime(2026, 12, 20);
        static WeatherState Sky(float cloud = 0f, float rain = 0f, float temp = 14f) => new WeatherState { Cloud = cloud, PrecipMmH = rain, TempC = temp, WindMs = 1f };

        [Test]
        public void MostAtDuskOnACalmMildEveningNoneInWindRainOrWinter()
        {
            float dusk = TroutRules.Activity(Sky(), 1f, 1f, July), noon = TroutRules.Activity(Sky(), 45f, 1f, July);
            Assert.Greater(dusk, 0.9f); Assert.Less(noon, 0.2f); Assert.Greater(noon, 0f, "now and then at midday too");
            Assert.Greater(TroutRules.Activity(Sky(1f), 45f, 1f, July), noon, "a grey day is better than a bright one");
            Assert.AreEqual(0f, TroutRules.Activity(Sky(), 1f, 9f, July), "strong wind");
            Assert.AreEqual(0f, TroutRules.Activity(Sky(1f, 4f), 1f, 1f, July), "heavy rain");
            Assert.AreEqual(0f, TroutRules.Activity(Sky(), 1f, 1f, December), "winter");
            Assert.Less(TroutRules.Activity(Sky(0f, 0f, 4f), 1f, 1f, October), 0.5f * dusk, "cold autumn water");
            Assert.AreEqual(0f, TroutRules.Activity(Sky(1f, 1f, -2f), 1f, 1f, July), "snowfall");
            Assert.Less(TroutRules.Activity(Sky(), -15f, 1f, July), 0.3f, "a dark night");
        }

        /// <summary>Counted over ten hours within 150 m on a lake that fills half the circle: one now and then, not a fountain.</summary>
        [Test]
        public void ARiseNowAndThenAndALeapMoreRarely()
        {
            foreach (var (activity, lo, hi) in new[] { (5f, 6.0, 14.0), (1f, 1.0, 3.0), (0.15f, 0.1, 0.6) })
            {
                int rises = 0, leaps = 0;
                for (long s = 0; s < 3000; s++)
                    for (long y = -3; y < 3; y++)
                        for (long x = 0; x < 3; x++)
                            if (TroutRules.Rise(x, y, s, activity, out var r)) { rises++; if (r.Leap) leaps++; }
                double perMinute = rises / 600.0;
                TestContext.WriteLine($"activity {activity}: {perMinute:0.0} rises a minute within 150 m, {leaps} of {rises} leaps");
                Assert.That(perMinute, Is.InRange(lo, hi));
                Assert.That(leaps / (double)rises, Is.InRange(0.08, 0.26));
            }
        }

        [Test]
        public void TheRateIsDrawnFromOneToFiveAMinute()
        {
            float lo = 9f, hi = 0f;
            for (int i = 0; i < 500; i++) { float r = TroutLayer.PerMinute(); lo = math.min(lo, r); hi = math.max(hi, r); }
            Assert.That(lo, Is.InRange(1f, 1.3f)); Assert.That(hi, Is.InRange(4.7f, 5f));
        }

        [Test]
        public void SeededPerCellAndTimeInsideThem()
        {
            var seen = new HashSet<double>();
            for (long s = 100; s < 4100; s++)
            {
                if (!TroutRules.Rise(5200, 135000, s, 1f, out var r)) continue;
                Assert.IsTrue(TroutRules.Rise(5200, 135000, s, 1f, out var again)); Assert.AreEqual(r.T, again.T); Assert.AreEqual(r.At.E, again.At.E);
                Assert.That(r.T, Is.InRange(s * 12.0, (s + 1) * 12.0));
                Assert.That(r.At.E, Is.InRange(5200 * 50.0, 5201 * 50.0)); Assert.That(r.At.N, Is.InRange(135000 * 50.0, 135001 * 50.0));
                Assert.That(r.Length, Is.InRange(0.2f, 0.46f));
                seen.Add(r.T);
                // A quieter time keeps a part of the same fish: the chance is a threshold, so friends whose activity differs a hair see the same.
                if (TroutRules.Rise(5200, 135000, s, 0.5f, out var half)) Assert.AreEqual(r.T, half.T);
            }
            Assert.Greater(seen.Count, 50);
        }

        [Test]
        public void ALeapClearsTheWaterTurnsAndFallsBack()
        {
            var r = new TroutRise { Leap = true, Length = 0.35f, Heading = 1f, Roll = 1f };
            float air = TroutRules.AirTime(r), top = 0;
            Assert.That(air, Is.InRange(0.5f, 0.85f));
            Assert.IsFalse(TroutRules.Pose(r, -0.2f, out _, out _, out _)); Assert.IsFalse(TroutRules.Pose(r, air + 0.2f, out _, out _, out _));
            for (float t = 0; t <= air; t += 0.01f)
            {
                Assert.IsTrue(TroutRules.Pose(r, t, out var at, out _, out _));
                top = math.max(top, at.y);
            }
            Assert.Greater(top, 0.35f, "the whole fish clears the water"); Assert.Less(top, 0.8f);
            TroutRules.Pose(r, 0f, out _, out var up, out _); TroutRules.Pose(r, air, out var end, out var down, out _);
            Assert.Greater(math.mul(up, new float3(0, 0, 1)).y, 0.7f, "it leaves nose first"); Assert.Less(math.mul(down, new float3(0, 0, 1)).y, -0.5f, "and falls back nose first");
            Assert.Less(math.mul(down, new float3(0, 1, 0)).y, 0.4f, "on its side"); Assert.AreEqual(0f, end.y, 0.02f);
        }

        [Test]
        public void RingsWidenAndDieOut()
        {
            Assert.IsTrue(TroutRules.Ring(1f, 1f, out float r1, out float s1)); Assert.IsTrue(TroutRules.Ring(3f, 1f, out float r3, out float s3));
            Assert.Greater(r3, r1 + 0.8f); Assert.Less(s3, s1 * 0.5f);
            Assert.IsFalse(TroutRules.Ring(6f, 1f, out _, out _)); Assert.IsFalse(TroutRules.Ring(-0.1f, 1f, out _, out _));
        }

        [Test]
        public void TheModelIsSmallAndTheWaterIsALake()
        {
            var m = TroutMesh.Build(1f);
            int tris = m.triangles.Length / 3;
            Assert.That(tris, Is.InRange(100, 260));
            Assert.AreEqual(1f, m.bounds.size.z, 0.05f, "1 m long: scaled to the fish");
            foreach (var n in m.normals) Assert.AreEqual(1f, n.magnitude, 0.01f);
            UnityEngine.Object.DestroyImmediate(m);
            var ring = new List<float2> { new float2(0, 0), new float2(100, 0), new float2(100, 100), new float2(0, 100) };
            var bodies = new WaterBodies { Origin = new Utm33(0, 0) };
            bodies.Lakes.Add(new WaterBodies.Lake { Ring = ring, Level = 900f, Min = 0, Max = 100 });
            Assert.IsTrue(Water.FrozenLakeAt(new[] { bodies }, new Utm33(50, 50), 30f, out float level)); Assert.AreEqual(900f, level);
            Assert.IsFalse(Water.FrozenLakeAt(new[] { bodies }, new Utm33(150, 50), 30f, out _));
            bodies.Lakes[0].Flowing = true;
            Assert.IsFalse(Water.FrozenLakeAt(new[] { bodies }, new Utm33(50, 50), 30f, out _), "a river's wide water is not a lake");
        }
    }
}
