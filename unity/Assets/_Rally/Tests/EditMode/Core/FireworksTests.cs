using System;
using System.Collections.Generic;
using NUnit.Framework;
using Rally.Core;
using UnityEngine;

namespace Rally.Tests.Edit.Core
{
    /// <summary>New Year fireworks (Core/Fireworks, tasks/plan_20261221_fireworks.md): the curve, the climax, the Oslo offset,
    /// determinism, placement on allowed land, the device budget.</summary>
    public class FireworksTests
    {
        static DateTime L(int y, int mo, int d, int h, int mi, int s = 0) => new DateTime(y, mo, d, h, mi, s);

        [Test]
        public void SeasonIsTwentyNinthDecemberToSecondJanuary()
        {
            Assert.AreEqual(0f, Fireworks.Shape(L(2026, 12, 28, 21, 0)));
            Assert.AreEqual(0f, Fireworks.Shape(L(2027, 1, 3, 21, 0)));
            Assert.AreEqual(0f, Fireworks.Shape(L(2026, 7, 1, 23, 0)));
            foreach (var d in new[] { L(2026, 12, 29, 21, 0), L(2026, 12, 30, 21, 0), L(2026, 12, 31, 19, 0), L(2027, 1, 1, 21, 0), L(2027, 1, 2, 21, 0) })
                Assert.Greater(Fireworks.Shape(d), 0f, d.ToString("s"));
            // Sparse: the eve of the 30th more than the 29th, the 2nd less than the 1st; evenings more than mornings.
            Assert.Greater(Fireworks.Shape(L(2026, 12, 30, 21, 0)), Fireworks.Shape(L(2026, 12, 29, 21, 0)));
            Assert.Greater(Fireworks.Shape(L(2027, 1, 1, 21, 0)), Fireworks.Shape(L(2027, 1, 2, 21, 0)));
            Assert.Greater(Fireworks.Shape(L(2026, 12, 30, 21, 0)), 10f * Fireworks.Shape(L(2026, 12, 30, 7, 0)));
            Assert.LessOrEqual(Fireworks.Shape(L(2026, 12, 30, 21, 0)), 1f, "the sparse days stay sparse");
        }

        [Test]
        public void NewYearRampsFromEightToMidnightWithAFiveMinuteClimax()
        {
            // Rising from 20:00 to midnight, never falling on the way.
            float last = 0f;
            for (var t = L(2026, 12, 31, 20, 0); t < L(2027, 1, 1, 0, 0); t = t.AddMinutes(1))
            {
                float s = Fireworks.Shape(t);
                Assert.GreaterOrEqual(s, last - 1e-4f, t.ToString("s"));
                last = s;
            }
            Assert.Greater(Fireworks.Shape(L(2026, 12, 31, 23, 0)), 4f * Fireworks.Shape(L(2026, 12, 31, 20, 0)), "it ramps up a lot");
            // The climax 00:00–00:05 is the maximum of the season, flat, and well above the minutes either side.
            float climax = Fireworks.Shape(L(2027, 1, 1, 0, 0));
            for (int s = 0; s < 300; s += 10) Assert.AreEqual(climax, Fireworks.Shape(L(2027, 1, 1, 0, 0).AddSeconds(s)), 1e-3f);
            Assert.Greater(climax, 2f * Fireworks.Shape(L(2026, 12, 31, 23, 58)));
            Assert.Greater(climax, 2.5f * Fireworks.Shape(L(2027, 1, 1, 0, 10)));
            Assert.GreaterOrEqual(Fireworks.Shape(L(2026, 12, 31, 23, 0)), 10f, "by 23:00 it is busy (coordinator 2026-12-21)");
            Assert.IsTrue(Fireworks.IsClimax(L(2027, 1, 1, 0, 0)));
            Assert.IsTrue(Fireworks.IsClimax(L(2027, 1, 1, 0, 4, 59)));
            Assert.IsFalse(Fireworks.IsClimax(L(2027, 1, 1, 0, 5)));
            Assert.IsFalse(Fireworks.IsClimax(L(2026, 12, 31, 23, 59, 59)));
            for (var t = L(2026, 12, 29, 0, 0); t < L(2027, 1, 3, 0, 0); t = t.AddMinutes(7))
                Assert.LessOrEqual(Fireworks.Shape(t), climax, t.ToString("s"));
            // Tapering after the climax to 01:00, then sparse again.
            last = float.MaxValue;
            for (var t = L(2027, 1, 1, 0, 5); t <= L(2027, 1, 1, 3, 0); t = t.AddMinutes(1))
            {
                float s = Fireworks.Shape(t);
                Assert.LessOrEqual(s, last + 1e-4f, t.ToString("s"));
                last = s;
            }
            Assert.Greater(Fireworks.Shape(L(2027, 1, 1, 0, 30)), Fireworks.Shape(L(2027, 1, 1, 1, 0)));
            Assert.Greater(Fireworks.Shape(L(2027, 1, 1, 1, 0)), Fireworks.Shape(L(2027, 1, 1, 21, 0)), "01:00 still above a sparse evening");
            Assert.AreEqual(Fireworks.DayFactor(L(2027, 1, 1, 4, 0)) * Fireworks.HourFactor(4f), Fireworks.Shape(L(2027, 1, 1, 4, 0)), 1e-6f);
        }

        [Test]
        public void TheCurveIsContinuous()
        {
            for (var t = L(2026, 12, 31, 19, 0); t < L(2027, 1, 1, 4, 0); t = t.AddSeconds(30))
            {
                float a = Fireworks.Shape(t), b = Fireworks.Shape(t.AddSeconds(30));
                bool intoClimax = t.AddSeconds(30) > L(2026, 12, 31, 23, 58) && t < L(2027, 1, 1, 0, 0);
                bool outOfClimax = t >= L(2027, 1, 1, 0, 5) && t < L(2027, 1, 1, 0, 10);
                Assert.Less(Mathf.Abs(a - b), intoClimax || outOfClimax ? 30f : 2.5f, t.ToString("s"));
            }
        }

        [Test]
        public void ClimaxIsOsloMidnightInWinterTime()
        {
            // 2026-12-31T23:00Z is 00:00 in Oslo (CET, UTC+1, no summer time in winter).
            var utc = new DateTime(2026, 12, 31, 23, 0, 0, DateTimeKind.Utc);
            Assert.AreEqual(1, OsloTime.OffsetHours(utc));
            Assert.AreEqual(Fireworks.BaseRate * 150f, Fireworks.Rate(utc), 1e-4f);
            Assert.AreEqual(Fireworks.BaseRate * 150f, Fireworks.Rate(utc.AddMinutes(4)), 1e-4f);
            Assert.Less(Fireworks.Rate(utc.AddMinutes(-60)), Fireworks.Rate(utc) / 5f, "22:00Z is 23:00 in Oslo, an hour before the climax");
            Assert.AreEqual(0f, Fireworks.ShowRate(OsloTime.ToLocal(utc.AddMinutes(-1))));
            Assert.Greater(Fireworks.ShowRate(OsloTime.ToLocal(utc)), 0f);
            Assert.AreEqual(0f, Fireworks.ShowRate(OsloTime.ToLocal(utc.AddMinutes(10))));
            Assert.AreEqual(2f * Fireworks.Rate(utc), Fireworks.Rate(utc, 2f), 1e-4f, "the link's density multiplies");
        }

        [Test]
        public void LaunchesAreTheSameForEveryClientAndDifferBySlotAndCell()
        {
            var a = new FireworkLaunch[64]; var b = new FireworkLaunch[64];
            float r = Fireworks.BaseRate * 150f;
            for (long s = 1798758000; s < 1798758300; s++)
            {
                int na = Fireworks.PlanCell(4680, 52230, s, 40, r, 1f, a, 0);
                int nb = Fireworks.PlanCell(4680, 52230, s, 40, r, 1f, b, 0);
                Assert.AreEqual(na, nb);
                for (int i = 0; i < na; i++)
                {
                    Assert.AreEqual(a[i].T, b[i].T); Assert.AreEqual(a[i].Seed, b[i].Seed); Assert.AreEqual(a[i].Kind, b[i].Kind);
                    Assert.That(a[i].T, Is.InRange((double)s, s + 1.0));
                    Assert.That(a[i].U, Is.InRange(0f, 1f)); Assert.AreEqual(4680, a[i].Cx); Assert.AreEqual(52230, a[i].Cy);
                }
            }
            // Over five minutes of climax a 40-house cell fires ~30 times, each launch with its own seed.
            var seeds = new HashSet<uint>();
            int total = 0;
            for (long s = 1798758000; s < 1798758300; s++)
            {
                int n = Fireworks.PlanCell(4680, 52230, s, 40, r, 1f, a, 0);
                total += n;
                for (int i = 0; i < n; i++) seeds.Add(a[i].Seed);
            }
            Assert.That(total, Is.InRange(15, 50));
            Assert.AreEqual(total, seeds.Count, "every launch its own seed");
        }

        [Test]
        public void NoHousesNoFireworksAndMoreHousesMore()
        {
            var into = new FireworkLaunch[64];
            float r = Fireworks.BaseRate * 150f;
            int none = 0, few = 0, many = 0;
            for (long s = 0; s < 3600; s++)
            {
                none += Fireworks.PlanCell(10, 10, s, 0, r, 1f, into, 0);
                few += Fireworks.PlanCell(10, 10, s, 5, r, 1f, into, 0);
                many += Fireworks.PlanCell(10, 10, s, 50, r, 1f, into, 0);
            }
            Assert.AreEqual(0, none);
            // Expected 9 per house-hour: 45 and 450.
            Assert.That(few, Is.InRange(25, 70));
            Assert.That(many, Is.InRange(380, 520));
        }

        sealed class FakeGround : IFireworkGround
        {
            public Func<Utm33, bool> Block = _ => false;
            public bool Houses(long cx, long cy, out int count) { count = 10; return true; }
            public float Ground(Utm33 p) => 42f;
            public bool Blocked(Utm33 p) => Block(p);
        }

        [Test]
        public void SitesStayOffHousesAndWater()
        {
            var into = new FireworkLaunch[64];
            var g = new FakeGround { Block = p => p.E - 128 * 100 < 64 };   // the west half of the cell is "a house / the sea"
            int placed = 0, refused = 0;
            for (long s = 0; s < 20000 && placed < 200; s++)
            {
                int n = Fireworks.PlanCell(100, 200, s, 30, 5f, 1f, into, 0);
                for (int i = 0; i < n; i++)
                {
                    if (Fireworks.Site(into[i], g, out var site, out float y))
                    {
                        placed++;
                        Assert.IsFalse(g.Blocked(site));
                        Assert.AreEqual(42f, y);
                        Assert.That(site.E, Is.InRange(128.0 * 100, 128.0 * 101)); Assert.That(site.N, Is.InRange(128.0 * 200, 128.0 * 201));
                    }
                    else refused++;
                }
            }
            Assert.AreEqual(200, placed);
            Assert.Greater(refused, 0, "a launch whose both points are blocked does not go up");
            var all = new FakeGround { Block = _ => true };
            Assert.IsFalse(Fireworks.Site(into[0], all, out _, out _));
            Assert.IsFalse(Fireworks.Site(into[0], null, out _, out _));
        }

        [Test]
        public void BudgetFollowsDeviceAndQualityStep()
        {
            Assert.AreEqual(Fireworks.FullParticles, Fireworks.Particles(false, 0));
            Assert.AreEqual(Fireworks.NearParticles, Fireworks.Particles(true, 0));
            Assert.Less(Fireworks.Particles(true, 0), Fireworks.Particles(false, 0));
            for (int s = 1; s <= QualityLadder.Steps; s++)
            {
                Assert.Less(Fireworks.Particles(false, s), Fireworks.Particles(false, s - 1));
                Assert.LessOrEqual(Fireworks.SparkScale(false, s), Fireworks.SparkScale(false, s - 1));
            }
            Assert.GreaterOrEqual(Fireworks.Particles(false, QualityLadder.Steps), (int)(Fireworks.MinShare * Fireworks.FullParticles) - 1);
            Assert.Less(Fireworks.SparkScale(true, 0), Fireworks.SparkScale(false, 0));
            // Thinning: nothing while it fits, a share when it does not, and it keeps a subset of the full plan.
            Fireworks.ThinSplit(0f, 100f, 1f, 2048, out _, out float thin);
            Assert.That(thin, Is.InRange(0.01f, 0.2f));
            var full = new FireworkLaunch[64]; var part = new FireworkLaunch[64];
            for (long s = 0; s < 600; s++)
            {
                int nf = Fireworks.PlanCell(7, 8, s, 60, 9f, 1f, full, 0), np = Fireworks.PlanCell(7, 8, s, 60, 9f, 0.5f, part, 0);
                Assert.LessOrEqual(np, nf);
                for (int i = 0; i < np; i++) Assert.IsTrue(Array.Exists(full, f => f.Seed == part[i].Seed), "a thinned plan is a subset");
            }
        }

        [Test]
        public void TheBudgetIsSpentNearFirst()
        {
            Fireworks.ThinSplit(0.1f, 0.2f, 1f, 8192, out float n, out float f);
            Assert.AreEqual(1f, n); Assert.AreEqual(1f, f, "it all fits");
            Fireworks.ThinSplit(2f, 30f, 1f, 8192, out n, out f);
            Assert.AreEqual(1f, n, "the near launches all go up");
            Assert.That(f, Is.InRange(0.05f, 0.5f));
            Assert.LessOrEqual((2f + 30f * f) * Fireworks.ParticleSecondsPerLaunch, 0.8f * 8192 + 1f, "and the total fits the ring");
            Fireworks.ThinSplit(30f, 30f, 1f, 2048, out n, out f);
            Assert.Less(n, 1f); Assert.AreEqual(0f, f, "a phone in the middle of town: only near ones, thinned");
        }

        [Test]
        public void NearAndInFrontFireMoreOnNewYearsNight()
        {
            float climax = 150f, sparse = 0.6f;
            Assert.AreEqual(6f, Fireworks.CellBoost(800f, 0.9f, climax), 1e-5f, "near, in front, New Year: ×3 ×2");
            Assert.AreEqual(1.8f, Fireworks.CellBoost(800f, -0.9f, climax), 1e-5f, "behind: ×3 ×0.6");
            Assert.AreEqual(3f, Fireworks.CellBoost(100f, -1f, climax), 1e-5f, "overhead: all round");
            Assert.AreEqual(2f, Fireworks.CellBoost(2000f, 0.9f, climax), 1e-5f, "past 1.5 km: no near boost");
            Assert.AreEqual(2f, Fireworks.CellBoost(800f, 0.9f, sparse), 1e-5f, "a sparse day: no near boost");
            Assert.AreEqual(1f, Fireworks.StarScale(100f)); Assert.AreEqual(0.35f, Fireworks.StarScale(5000f), 1e-5f);
            Assert.Less(Fireworks.LaunchCost(1200f, 1f), Fireworks.LaunchCost(200f, 1f));
        }

        [Test]
        public void TownsFireDistantBurstsByTheirSize()
        {
            foreach (var t in Fireworks.Towns)
            {
                Assert.That(t.Lat, Is.InRange(57.9, 71.2), t.Name); Assert.That(t.Lon, Is.InRange(4.5, 31.2), t.Name);
                Assert.Greater(t.People, 0, t.Name);
            }
            int oslo = Array.FindIndex(Fireworks.Towns, t => t.Name == "Oslo"), roros = Array.FindIndex(Fireworks.Towns, t => t.Name == "Røros");
            var into = new FireworkLaunch[64];
            int big = 0, small = 0;
            float r = Fireworks.BaseRate * 150f;
            for (long s = 0; s < 300; s++)
            {
                int nb = Fireworks.PlanTown(oslo, s, r, 0.01f, into, 0);
                for (int i = 0; i < nb; i++) { Assert.AreEqual(-2 - oslo, into[i].Show); Assert.That(into[i].T, Is.InRange((double)s, s + 1.0)); }
                big += nb;
                small += Fireworks.PlanTown(roros, s, r, 0.01f, into, 0);
                Assert.AreEqual(nb, Fireworks.PlanTown(oslo, s, r, 0.01f, into, 0), "the same for every client");
            }
            Assert.Greater(big, 50 * Math.Max(small, 1) / 10, "Oslo fires far more than Røros");
            Assert.AreEqual(0, Fireworks.PlanTown(oslo, 5, 0f, 1f, into, 0));
        }

        [Test]
        public void BallisticMatchesItsDifferentialEquation()
        {
            var v0 = new Vector3(3f, 55f, -2f); var wind = new Vector3(4f, 0f, 1f);
            const float k = 0.25f, g = 9.8f;
            // Integrate dv/dt = -k (v - wind) - g in small steps.
            Vector3 p = Vector3.zero, v = v0;
            const float dt = 0.0005f;
            for (float t = 0; t < 2f - 1e-6f; t += dt)
            {
                var a = -k * (v - wind) + Vector3.down * g;
                v += a * dt; p += v * dt;
            }
            var q = Fireworks.Ballistic(v0, k, g, wind, 2f);
            Assert.Less((p - q).magnitude, 0.1f, $"{p} vs {q}");
            Assert.Greater(q.y, 50f, "a rocket bursts well above the houses");
            Assert.AreEqual(Vector3.zero, Fireworks.Ballistic(v0, k, g, wind, 0f));
        }

        [Test]
        public void WeatherSoundAndLink()
        {
            var clear = WeatherState.Layers(0f, 0f, 0f, 0f, WeatherSource.Chosen);
            var fog = WeatherState.Layers(0.9f, 0f, 0f, 0.9f, WeatherSource.Chosen);
            var rain = clear; rain.PrecipMmH = 4f;
            Assert.Greater(Fireworks.VisibilityM(clear), 10f * Fireworks.VisibilityM(fog));
            Assert.Less(Fireworks.VisibilityM(rain), Fireworks.VisibilityM(clear) / 2f);
            Assert.Less(Fireworks.CloudBaseM(fog), 120f, "fog hides the bursts");
            Assert.Greater(Fireworks.CloudBaseM(clear), 10000f);
            Assert.AreEqual(1f, Fireworks.SoundDelayS(343f), 1e-4f);
            Assert.Greater(Fireworks.SoundGain(100f, 1f), Fireworks.SoundGain(1000f, 1f));
            Assert.AreEqual(0f, Fireworks.SoundGain(Fireworks.HearM + 1f, 2f));
            Assert.AreEqual(1f, Fireworks.DensityByQuery("?drive=59.9,10.7"));
            Assert.AreEqual(0f, Fireworks.DensityByQuery("?drive=59.9,10.7&fireworks=0"));
            Assert.AreEqual(0f, Fireworks.DensityByQuery("fireworks=off"));
            Assert.AreEqual(3f, Fireworks.DensityByQuery("a=1&fireworks=3&t=2026-12-31T23:59"));
            Assert.AreEqual(50f, Fireworks.DensityByQuery("fireworks=500"));
        }

        [Test]
        public void ShowsAreInNorwayAndFireOnlyAroundMidnight()
        {
            foreach (var s in Fireworks.Shows)
            {
                Assert.That(s.Lat, Is.InRange(57.9, 71.2), s.Name);
                Assert.That(s.Lon, Is.InRange(4.5, 31.2), s.Name);
            }
            var into = new FireworkLaunch[64];
            int n = 0;
            for (long s = 0; s < 600; s++) n += Fireworks.PlanShow(0, s, 2f, 1f, into, 0);
            Assert.That(n, Is.InRange(1000, 1400));
            Assert.AreEqual(0f, Fireworks.ShowRate(L(2026, 12, 31, 23, 59)));
            Assert.AreEqual(5f, Fireworks.ShowRate(L(2027, 1, 1, 0, 9, 30)));
            Assert.AreEqual(0f, Fireworks.ShowRate(L(2027, 1, 2, 0, 1)));
        }
    }
}
