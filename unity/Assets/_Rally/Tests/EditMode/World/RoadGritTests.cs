using System;
using System.Globalization;
using System.IO;
using NUnit.Framework;
using Rally.Core;
using Rally.Vehicle;
using Unity.Mathematics;
using UnityEngine;

namespace Rally.Tests.Edit
{
    /// <summary>Sand and dirt on the roads (Core/RoadGrit, owner 2026-12-26): when, where and how much; what the wheels feel and raise; the shader's numbers.</summary>
    public class RoadGritTests
    {
        static DateTime D(int m, int d) => new DateTime(2026, m, d);
        const double TotenLat = 60.65; const float TotenM = 450f;
        static float Toten(int m, int d, WinterClass cls = WinterClass.DkD, bool town = false, float track = 0f, float edge = 0f, float junction = 0f, float grade = 0f, bool path = false)
            => RoadGrit.Spring(D(m, d), TotenLat, TotenM, false, cls, town, track, edge, junction, grade, path);

        [Test]
        public void TheSandLiesTwoToThreeWeeksAfterTheMeltAtThePlace()
        {
            float days = RoadGrit.DaysSinceMelt(D(4, 28), TotenLat, TotenM, false);
            Assert.That(days, Is.InRange(0f, 8f), "Toten at 450 m: bare a few days before 28 April");
            Assert.Greater(Toten(4, 28, edge: 1f), 0.9f, "28 April");
            Assert.Less(Toten(5, 15, edge: 1f), 0.35f, "15 May: nearly swept");
            Assert.AreEqual(0f, Toten(5, 25, edge: 1f), 1e-4f, "25 May: swept");
            Assert.AreEqual(0f, Toten(8, 1, edge: 1f), 1e-4f, "summer");
            Assert.AreEqual(0f, Toten(11, 1, edge: 1f), 1e-4f, "autumn: none before the winter");
            Assert.Greater(RoadGrit.DaysSinceMelt(D(4, 28), 59.9, 20f, false), days + 15f, "Oslo melts weeks before");
            // At every place it is there for two to three weeks.
            foreach (var (lat, h) in new[] { (59.9, 20f), (61.1, 130f), (60.65, 450f), (62.2, 950f), (69.6, 10f) })
            {
                int there = 0;
                for (var d = D(2, 16); d < D(8, 1); d = d.AddDays(1)) if (RoadGrit.Left(RoadGrit.DaysSinceMelt(d, lat, h, false), RoadGrit.SweepLast) > 0.5f && RoadGrit.DaysSinceMelt(d, lat, h, false) >= 0f) there++;
                Assert.That(there, Is.InRange(14, 21), $"{lat} {h} m");
            }
        }

        [Test]
        public void TownsAndMainRoadsAreSweptFirst()
        {
            Assert.Less(Toten(5, 9, town: true, edge: 1f), Toten(5, 9, edge: 1f) - 0.3f);
            Assert.AreEqual(RoadGrit.SweepFirst, RoadGrit.SweepDays(false, WinterClass.DkA)); Assert.AreEqual(RoadGrit.SweepLast, RoadGrit.SweepDays(false, WinterClass.DkC));
        }

        [Test]
        public void LeastInTheTracksMostAtEdgesJunctionsHillsAndPaths()
        {
            float lane = Toten(4, 28), track = Toten(4, 28, track: 1f);
            Assert.Less(track, 0.12f); Assert.Greater(lane, 3f * track);
            Assert.Greater(Toten(4, 28, edge: 1f), lane); Assert.Greater(Toten(4, 28, junction: 1f), lane); Assert.Greater(Toten(4, 28, grade: 0.08f), lane); Assert.Greater(Toten(4, 28, path: true), lane);
            Assert.AreEqual(1f, RoadGrit.Track(1.875f + 0.85f, 3.75f), 1e-4f, "a wheel track of a 7.5 m road"); Assert.AreEqual(0f, RoadGrit.Track(1.875f, 3.75f), 1e-4f, "between them");
            Assert.AreEqual(1f, RoadGrit.Edge(3.7f, 3.75f), 1e-4f); Assert.AreEqual(0f, RoadGrit.Edge(2f, 3.75f), 1e-4f);
        }

        [Test]
        public void SaltedRoadsOnlyAtTheEdgesAndNoneWithoutWinter()
        {
            Assert.AreEqual(0f, Toten(4, 28, WinterClass.DkA)); Assert.AreEqual(0f, Toten(4, 28, WinterClass.DkB, track: 1f, edge: 0f));
            Assert.That(Toten(4, 28, WinterClass.DkA, edge: 1f), Is.InRange(0.3f, 0.7f));
            Assert.Less(RoadGrit.Had(58.97, 20f, true), 0.1f, "Stavanger"); Assert.AreEqual(1f, RoadGrit.Had(59.9, 20f, false), 0.01f, "Oslo");
        }

        [Test]
        public void SnowGreysOverAWeek()
        {
            Assert.AreEqual(0f, RoadGrit.Dirt(0f)); Assert.AreEqual(0f, RoadGrit.Dirt(1.5f)); Assert.That(RoadGrit.Dirt(4.5f), Is.InRange(0.3f, 0.7f)); Assert.AreEqual(1f, RoadGrit.Dirt(8f));
            Assert.Greater(RoadGrit.Busy(WinterClass.DkA, false, true), RoadGrit.Busy(WinterClass.DkD, true, true)); Assert.Greater(RoadGrit.Busy(WinterClass.DkD, true, true), RoadGrit.Busy(WinterClass.DkD, false, true));
            Assert.Greater(RoadGrit.Busy(WinterClass.DkD, false, true), RoadGrit.Busy(WinterClass.DkD, false, false), "a forest road stays whitest");
            Assert.Greater(RoadGrit.Sanded(0f, 0f, 0f, 1f), RoadGrit.Sanded(0f, 0f, 0f, 0f)); Assert.Greater(RoadGrit.Sanded(0f, 0f, 0.08f, 1f), RoadGrit.Sanded(0f, 0f, 0f, 1f));
        }

        [Test]
        public void SnowfallIsTheSameForAllAndSmoothOverTheMap()
        {
            var at = new Utm33(262000, 6780000);
            float sum = 0f; int n = 0, today = 0;
            for (var d = new DateTime(2026, 11, 15); d < new DateTime(2034, 3, 1); d = d.AddDays(1))
            {
                float a = RoadGrit.SinceSnow(d, at, 100f, false);
                Assert.AreEqual(a, RoadGrit.SinceSnow(d.AddHours(15), at, 100f, false), "the calendar day decides");
                Assert.That(a, Is.InRange(0f, (float)RoadGrit.LookBack));
                Assert.LessOrEqual(RoadGrit.SinceSnow(d, at, 900f, false), a); Assert.GreaterOrEqual(RoadGrit.SinceSnow(d, at, 100f, true), a);
                Assert.Less(math.abs(RoadGrit.SinceSnow(d, new Utm33(at.E + 100, at.N), 100f, false) - a), 0.1f, "no jump on the road");
                sum += a; n++; if (a < 1.5f) today++;
            }
            Assert.That(sum / n, Is.InRange(4f, 9f), "mean days since a snowfall"); Assert.Greater(today, n / 40);
            Assert.AreEqual(14f, RoadGrit.FromQuery("?drive=61,10&snowed=14").Value); Assert.IsNull(RoadGrit.FromQuery("?drive=61,10"));
        }

        [Test]
        public void ALittleGripOnSnowALittleLessOnDryAsphalt()
        {
            foreach (var road in new[] { WinterRoad.PackedSnow, WinterRoad.Ice })
            {
                var plain = TyreGrip.Apply(SurfaceModel.Asphalt, Surface.Asphalt, road, Tyres.Winter); var sanded = TyreGrip.Apply(SurfaceModel.Asphalt, Surface.Asphalt, road, Tyres.Winter, 1f);
                Assert.That(sanded.Mu / plain.Mu, Is.InRange(1.03f, 1.12f)); Assert.That(sanded.Brake / plain.Brake, Is.InRange(1.05f, 1.2f));
            }
            var dry = TyreGrip.Apply(SurfaceModel.Asphalt, Surface.Asphalt, WinterRoad.Bare, Tyres.Summer); var gritty = TyreGrip.Apply(SurfaceModel.Asphalt, Surface.Asphalt, WinterRoad.Bare, Tyres.Summer, 1f);
            Assert.That(gritty.Mu / dry.Mu, Is.InRange(0.9f, 0.98f)); Assert.Less(gritty.Brake, dry.Brake);
            var gravel = TyreGrip.Apply(SurfaceModel.For(Surface.Gravel), Surface.Gravel, WinterRoad.Bare, Tyres.Summer, 1f);
            Assert.AreEqual(SurfaceModel.For(Surface.Gravel).Mu, gravel.Mu, 1e-6f, "gravel is as it was");
            Assert.AreEqual(dry.Mu, TyreGrip.Apply(SurfaceModel.Asphalt, Surface.Asphalt, WinterRoad.Bare, Tyres.Summer, 0f).Mu);
        }

        [Test]
        public void DryDustFromSandNoneWhenWetOrSwept()
        {
            CarPowder.PowderLook Look(float grit, float wet = 0f, float speed = 22f) => CarPowder.Look(new CarState { Grounded = true, OnRoad = true, SurfaceKind = Surface.Asphalt, Speed = speed, VF = speed }, 0f, 0f, wet, 10f, grit);
            Assert.AreEqual(CarPowder.Kind.None, Look(0f).Kind); Assert.AreEqual(CarPowder.Kind.Dust, Look(0.5f).Kind); Assert.AreEqual(CarPowder.Kind.None, Look(0.5f, 1f).Kind, "wet");
            Assert.Greater(Look(1f).Rate, Look(0.3f).Rate); Assert.Greater(Look(0.5f, 0f, 28f).Rate, Look(0.5f, 0f, 12f).Rate);
        }

        [Test]
        public void TheShaderHasTheSameNumbers()
        {
            string s = File.ReadAllText(Path.Combine(Application.dataPath, "_Rally/Runtime/World/Shaders/Road.shader"));
            string N(float v) => v.ToString(CultureInfo.InvariantCulture);
            foreach (var part in new[]
            {
                "smoothstep(-10, -2, days) * (1 - smoothstep(sweep - 4, sweep + 3, days))", "if (path) return 0.8;", "0.6 * edge * (1 - 0.9 * track)", "saturate(0.42 + 0.33 * junction + 0.25 * smoothstep(0.03, 0.07, abs(grade)))",
                "lerp(lane * (1 - 0.8 * track), 1, edge)", "(0.55 + 0.3 * junction + 0.3 * smoothstep(0.03, 0.07, abs(grade))) * lerp(0.35, 1, dirt) * (1 - 0.3 * track)", "wcls > 2.5 ? 0.8 : wcls > 1.5 ? 0.95 : wcls > 0.5 ? 1 : !paved ? 0.3 : town ? 0.85 : 0.5",
                $"kerbed || saltedRoad ? {N(RoadGrit.SweepFirst)} : {N(RoadGrit.SweepLast)}", "1 - smoothstep(0.1, 0.9, i.halfW - side)",
            }) StringAssert.Contains(part, s);
            // The days since the melt out of the road's snow window, as the shader has them.
            foreach (var (lat, h) in new[] { (59.9, 20f), (60.65, 450f), (69.6, 10f) })
                foreach (var date in new[] { D(4, 10), D(4, 28), D(5, 15) })
                {
                    var p = Rally.Roads.RoadsideWinter.RoadShaderParams(date, lat, false);
                    Assert.AreEqual(RoadGrit.DaysSinceMelt(date, lat, h, false), 15f - 30f * math.min(p.x + p.y * h, p.z), 0.05f, $"{date:d MMM} {lat}");
                }
        }
    }
}
