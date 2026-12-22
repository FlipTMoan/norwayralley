using System;
using NUnit.Framework;
using Rally.Core;

namespace Rally.Tests.Edit.Core
{
    /// <summary>
    /// Generated planes (Core/AirTraffic, tasks/plan_20261214_planes.md): the same sky for the same moment, few planes (0–3 on
    /// average over southern Norway by day, fewer in the north and at night, never more than six), plausible heights (low near
    /// the airports, 9–12 km at cruise), and the contrail rule (cold air, an open sky, short or long by the moisture aloft).
    /// </summary>
    public class AirTrafficTests
    {
        static readonly LatLon Oslo = new LatLon(59.91, 10.75), Gardermoen = new LatLon(60.1939, 11.1004), Lillehammer = new LatLon(61.11, 10.47),
            Hardangervidda = new LatLon(60.2, 7.5), Tromso = new LatLon(69.65, 18.96), Finnmark = new LatLon(70.0, 25.0), Lofoten = new LatLon(68.2, 13.6);

        static double T(int y, int mo, int d, int h, int mi = 0) => AirTraffic.Seconds(new DateTime(y, mo, d, h, mi, 0, DateTimeKind.Utc));

        /// <summary>Planes within 80 km and at least 3° over the horizon (as seen from 300 m), on average over the sampled moments.</summary>
        static float MeanVisible(LatLon at, int fromUtcHour, int toUtcHour, out int max)
        {
            var u = Proj.ToUtm(at);
            var buf = new Flight[AirTraffic.MaxDrawn];
            int sum = 0, n = 0; max = 0;
            for (int day = 1; day <= 14; day++)
                for (int h = fromUtcHour; h < toUtcHour; h++)
                    for (int m = 0; m < 60; m += 10)
                    {
                        double t = T(2026, 6, day, h, m);
                        int c = AirTraffic.Airborne(t, u, 80000f, buf), seen = 0;
                        for (int i = 0; i < c; i++)
                        {
                            Assert.That(AirTraffic.Pose(buf[i], t, out _, out float alt, out _, out _), Is.True, "only airborne flights are returned");
                            if (AirTraffic.ElevationDeg(buf[i].DistM, alt, 300f) >= 3f) seen++;
                        }
                        sum += seen; n++; max = Math.Max(max, seen);
                    }
            return (float)sum / n;
        }

        [Test]
        public void FewPlanes_MoreInTheSouthThanTheNorth()
        {
            // 06–20 UTC in June: 08–22 in Oslo, the day's traffic.
            float oslo = MeanVisible(Oslo, 6, 20, out int maxOslo), gm = MeanVisible(Gardermoen, 6, 20, out _), lh = MeanVisible(Lillehammer, 6, 20, out _);
            float vidda = MeanVisible(Hardangervidda, 6, 20, out _), tos = MeanVisible(Tromso, 6, 20, out _), fin = MeanVisible(Finnmark, 6, 20, out _);
            float lof = MeanVisible(Lofoten, 6, 20, out _);
            TestContext.WriteLine($"planes in view by day: Oslo {oslo:0.00} (max {maxOslo}), Gardermoen {gm:0.00}, Lillehammer {lh:0.00}, Hardangervidda {vidda:0.00}, Tromsø {tos:0.00}, Finnmark {fin:0.00}, Lofoten {lof:0.00}");
            Assert.That(oslo, Is.InRange(0.7f, 3f));
            Assert.That(gm, Is.InRange(0.7f, 3f));
            Assert.That(lh, Is.InRange(0.3f, 3f));
            Assert.That(vidda, Is.InRange(0.3f, 3f));
            Assert.That(maxOslo, Is.LessThanOrEqualTo(AirTraffic.MaxDrawn));
            Assert.That(tos, Is.LessThan(oslo * 0.6f), "fewer in the far north");
            Assert.That(fin, Is.LessThan(oslo * 0.6f));
            Assert.That(lof, Is.LessThan(oslo * 0.6f));
        }

        [Test]
        public void Night_FewerThanDay()
        {
            float day = MeanVisible(Oslo, 8, 14, out _), night = MeanVisible(Oslo, 0, 3, out _);   // 02–05 Oslo summer time
            TestContext.WriteLine($"Oslo by day {day:0.00}, at night {night:0.00}");
            Assert.That(night, Is.LessThan(day * 0.5f));
        }

        [Test]
        public void SameMoment_SameSky_NearestFirst()
        {
            var u = Proj.ToUtm(Lillehammer);
            var a = new Flight[AirTraffic.MaxDrawn]; var b = new Flight[AirTraffic.MaxDrawn];
            int busy = 0;
            for (int h = 6; h < 20; h++)
            {
                double t = T(2026, 12, 14, h, 17);
                int na = AirTraffic.Airborne(t, u, AirTraffic.RadiusM, a), nb = AirTraffic.Airborne(t, u, AirTraffic.RadiusM, b);
                Assert.That(nb, Is.EqualTo(na));
                for (int i = 0; i < na; i++)
                {
                    Assert.That(b[i].Route, Is.EqualTo(a[i].Route));
                    Assert.That(b[i].Depart, Is.EqualTo(a[i].Depart));
                    Assert.That(b[i].Seed, Is.EqualTo(a[i].Seed));
                    if (i > 0) Assert.That(a[i].DistM, Is.GreaterThanOrEqualTo(a[i - 1].DistM), "nearest first");
                    Assert.That(a[i].DistM, Is.LessThanOrEqualTo(AirTraffic.RadiusM));
                }
                if (na > 0) busy++;
            }
            Assert.That(busy, Is.GreaterThan(3), "Lillehammer sees planes on most daytime hours");
        }

        [Test]
        public void Heights_LowNearAirports_CruiseBetween()
        {
            var buf = new Flight[AirTraffic.MaxDrawn];
            var gm = Proj.ToUtm(Gardermoen);
            int nearChecked = 0, farChecked = 0;
            for (int day = 1; day <= 10; day++)
                for (int h = 6; h < 20; h++)
                {
                    double t = T(2026, 6, day, h, 30);
                    int n = AirTraffic.Airborne(t, gm, 30000f, buf);
                    for (int i = 0; i < n; i++)
                    {
                        AirTraffic.Pose(buf[i], t, out _, out float alt, out _, out _);
                        Assert.That(alt, Is.LessThanOrEqualTo(AirTraffic.FieldM + 30500f * AirTraffic.ClimbPerM), "within 30 km of Gardermoen: climbing or descending");
                        nearChecked++;
                    }
                    // Jotunheimen: far from airports (the nearest, Ålesund, ~156 km: within 50 km of here a plane is > 100 km from it).
                    n = AirTraffic.Airborne(t, Proj.ToUtm(new LatLon(61.6, 8.3)), 50000f, buf);
                    for (int i = 0; i < n; i++)
                    {
                        AirTraffic.Pose(buf[i], t, out _, out float alt, out _, out _);
                        Assert.That(alt, Is.InRange(7000f, 12200f), "far from airports: at or near cruise");
                        farChecked++;
                    }
                }
            Assert.That(nearChecked, Is.GreaterThan(20));
            Assert.That(farChecked, Is.GreaterThan(5));
        }

        [Test]
        public void Pose_MovesAtGroundSpeed_AndEndsAtTheAirports()
        {
            var buf = new Flight[AirTraffic.MaxDrawn];
            double t = T(2026, 6, 3, 10);
            int n = AirTraffic.Airborne(t, Proj.ToUtm(Lillehammer), AirTraffic.RadiusM, buf);
            Assert.That(n, Is.GreaterThan(0));
            var f = buf[0];
            AirTraffic.Pose(f, t, out var p0, out _, out float de, out float dn);
            AirTraffic.Pose(f, t + 10, out var p1, out _, out _, out _);
            double moved = Math.Sqrt((p1.E - p0.E) * (p1.E - p0.E) + (p1.N - p0.N) * (p1.N - p0.N));
            Assert.That(moved, Is.EqualTo(AirTraffic.SpeedMs * 10).Within(1.0));
            Assert.That((p1.E - p0.E) * de + (p1.N - p0.N) * dn, Is.GreaterThan(0), "heading points along the travel");
            Assert.That(AirTraffic.Pose(f, f.Depart - 1, out _, out _, out _, out _), Is.False, "not before take-off");
        }

        [Test]
        public void Contrail_FormsOnlyInColdAir()
        {
            Assert.That(ContrailRule.Forms(10500f, float.NaN), Is.True, "cruise, standard atmosphere: −53 °C");
            Assert.That(ContrailRule.Forms(5000f, float.NaN), Is.False, "on the climb: −17.5 °C");
            Assert.That(ContrailRule.Forms(9000f, 30f), Is.False, "a hot day at 9 km: −28.5 °C");
            Assert.That(ContrailRule.Forms(6500f, -10f), Is.True, "a cold winter day forms trails lower");
            Assert.That(ContrailRule.AirTempC(15000f, 15f), Is.EqualTo(ContrailRule.AirTempC(11000f, 15f)), "constant above the tropopause");
        }

        [Test]
        public void Contrail_OnlyUnderAnOpenSky()
        {
            Assert.That(ContrailRule.SkyAllows(WeatherChoice.Preset(WeatherMode.Clear)), Is.True);
            Assert.That(ContrailRule.SkyAllows(WeatherChoice.Preset(WeatherMode.Few)), Is.True);
            Assert.That(ContrailRule.SkyAllows(WeatherChoice.Preset(WeatherMode.Overcast)), Is.False);
            Assert.That(ContrailRule.SkyAllows(WeatherChoice.Preset(WeatherMode.Fog)), Is.False);
        }

        [Test]
        public void Contrail_LongerWithMoistureAloft_AndAMixOtherwise()
        {
            var dry = WeatherChoice.Preset(WeatherMode.Clear);
            var cirrus = WeatherState.Layers(0.05f, 0f, 0.5f, 0f, WeatherSource.Forecast);
            cirrus.Humidity = 0.85f;
            Assert.That(ContrailRule.LongChance(cirrus), Is.GreaterThan(ContrailRule.LongChance(dry) + 0.3f));
            int longs = 0, n = 400;
            for (uint s = 1; s <= n; s++)
            {
                float life = ContrailRule.LifeS(AirTraffic.Hash(s, 3, 0, 1), ContrailRule.LongChance(dry), out bool lng);
                Assert.That(life, lng ? Is.InRange(180f, 600f) : Is.InRange(8f, 38f));
                if (lng) longs++;
            }
            TestContext.WriteLine($"clear preset: {longs} of {n} trails long");
            Assert.That(longs, Is.InRange(n / 5, n / 2), "a seeded mix of short and long trails");
        }

        [Test]
        public void Contrail_Shape_FormsBehindThePlane_WidensAndFades()
        {
            ContrailRule.Shape(0f, 300f, true, out float w0, out float a0);
            ContrailRule.Shape(20f, 300f, true, out float w1, out float a1);
            ContrailRule.Shape(250f, 300f, true, out float w2, out float a2);
            ContrailRule.Shape(300f, 300f, true, out _, out float a3);
            Assert.That(a0, Is.EqualTo(0f), "a gap right behind the engines");
            Assert.That(a1, Is.GreaterThan(0.2f));
            Assert.That(a2, Is.InRange(0.001f, a1));
            Assert.That(a3, Is.EqualTo(0f));
            Assert.That(w1, Is.GreaterThan(w0));
            Assert.That(w2, Is.GreaterThan(w1 * 5f), "a long trail spreads into a band");
        }

        [Test]
        public void Link_Planes()
        {
            Assert.That(AirTraffic.ModeByQuery(null), Is.EqualTo(PlanesMode.Generated));
            Assert.That(AirTraffic.ModeByQuery("?seed=beef&planes=0"), Is.EqualTo(PlanesMode.Off));
            Assert.That(AirTraffic.ModeByQuery("?planes=1"), Is.EqualTo(PlanesMode.Generated));
            Assert.That(AirTraffic.ModeByQuery("?w=clear&planes=live"), Is.EqualTo(PlanesMode.Live));
            Assert.That(AirTraffic.ModeByQuery("?airplanes=0"), Is.EqualTo(PlanesMode.Generated), "only the planes parameter");
        }
    }
}
