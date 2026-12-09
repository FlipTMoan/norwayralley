using System;
using System.IO;
using NUnit.Framework;
using Rally.Core;
using UnityEngine;

namespace Rally.Tests.Edit.Core
{
    /// <summary>
    /// The real night sky: sidereal time, the star catalogue and its rotation into the world, the moon's place and phase, and
    /// the moonlight in the look. Reference values: Meeus, Astronomical Algorithms (2nd ed.) worked examples; JPL Horizons
    /// (observer table, airless, fetched 2026-12-09) for the moon; astropy 7.0 (AltAz without refraction) for Vega, Arcturus,
    /// Polaris and the December 2026 new and full moon.
    /// </summary>
    public class NightSkyTests
    {
        const double Lil = 61.12, LilLon = 10.47;
        static readonly DateTime Utc0 = new DateTime(2000, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        static DateTime Utc(int y, int mo, int d, int h, int mi, int s = 0) => new DateTime(y, mo, d, h, mi, s, DateTimeKind.Utc);

        static Star[] stars;
        static Star[] Stars => stars ??= StarCatalog.Decode(File.ReadAllBytes("Assets/_Rally/Runtime/World/Resources/Sky/bsc5.bytes"));

        static Star Nearest(double ra, double dec)
        {
            var want = SkyFrame.Equatorial(ra, dec);
            Star best = default; double bestDot = -2;
            foreach (var s in Stars) { double d = SkyFrame.Equatorial(s.Ra, s.Dec).Dot(want); if (d > bestDot) { bestDot = d; best = s; } }
            return best;
        }

        static void StarAltAz(Star s, double lat, double lon, DateTime utc, out double alt, out double az) =>
            SkyFrame.AltAz(SkyFrame.Apply(SkyFrame.J2000ToWorld(lat, lon, utc), SkyFrame.Equatorial(s.Ra, s.Dec)), out alt, out az);

        static double AngleDiff(double a, double b) => Math.Abs((a - b + 540) % 360 - 180);

        // ---- sidereal time and the rotation ----

        [Test]
        public void GreenwichSiderealTimeMatchesMeeus()
        {
            // Meeus example 12.b: 1987 April 10, 19:21:00 UT → 8h34m57.0896s = 128.7378734°.
            Assert.AreEqual(128.7378734, SkyFrame.GmstDeg(Utc(1987, 4, 10, 19, 21)), 0.001);
            // Example 12.a: 0h UT the same day → 13h10m46.3668s = 197.693195°.
            Assert.AreEqual(197.693195, SkyFrame.GmstDeg(Utc(1987, 4, 10, 0, 0)), 0.001);
            Assert.AreEqual(SkyFrame.GmstDeg(Utc(1987, 4, 10, 0, 0)) + 10.47, SkyFrame.LstDeg(Utc(1987, 4, 10, 0, 0), 10.47), 1e-9);
        }

        [Test]
        public void StarRotationIsOrthonormal()
        {
            foreach (var t in new[] { Utc(2026, 12, 9, 22, 0), Utc(2026, 6, 21, 0, 45), Utc(2031, 3, 1, 12, 0) })
                foreach (double lat in new[] { 58.0, 61.12, 71.0, 90.0 })
                {
                    var m = SkyFrame.J2000ToWorld(lat, 10, t);
                    for (int i = 0; i < 3; i++)
                        for (int j = 0; j < 3; j++)
                        {
                            double d = m[i * 3] * m[j * 3] + m[i * 3 + 1] * m[j * 3 + 1] + m[i * 3 + 2] * m[j * 3 + 2];
                            Assert.AreEqual(i == j ? 1 : 0, d, 1e-9, $"rows {i},{j} at {lat}");
                        }
                    double det = m[0] * (m[4] * m[8] - m[5] * m[7]) - m[1] * (m[3] * m[8] - m[5] * m[6]) + m[2] * (m[3] * m[7] - m[4] * m[6]);
                    // Unity's world (+x east, +y up, +z north) is left-handed, the equatorial frame right-handed: one mirror, no more.
                    Assert.AreEqual(-1, det, 1e-9, "an orthogonal map into the left-handed world");
                    var u = SkyFrame.StarRotation(lat, 10, t);
                    Assert.AreEqual((float)m[5], u.m12, 1e-6f, "the Unity matrix is the same, row-major");
                }
        }

        // ---- the catalogue ----

        [Test]
        public void CatalogueDecodes()
        {
            Assert.AreEqual(8404, Stars.Length, "BSC5 to V 6.5");
            var sirius = Stars[0];   // brightest first
            Assert.AreEqual(-1.46, sirius.Mag, 0.03);
            Assert.AreEqual(101.29, sirius.Ra, 0.02);
            Assert.AreEqual(-16.72, sirius.Dec, 0.02);
            var vega = Nearest(279.2347, 38.7837);
            Assert.AreEqual(0.03, vega.Mag, 0.03);
            Assert.AreEqual(0.0, vega.BV, 0.03);
            for (int i = 1; i < Stars.Length; i++) Assert.LessOrEqual(Stars[i - 1].Mag, Stars[i].Mag);
            Assert.LessOrEqual(Stars[Stars.Length - 1].Mag, 6.5f);
            Assert.AreEqual(0, StarCatalog.Decode(new byte[] { 1, 2, 3 }).Length, "junk gives no stars");
            Assert.AreEqual(0, StarCatalog.Decode(null).Length);
        }

        [Test]
        public void StarColoursRunFromBlueWhiteToOrange()
        {
            var rigel = StarCatalog.Colour(-0.03f);
            var betelgeuse = StarCatalog.Colour(1.85f);
            Assert.Greater(rigel.b, rigel.r, "hot stars bluish");
            Assert.Greater(betelgeuse.r, betelgeuse.b + 0.3f, "cool stars orange");
            foreach (float bv in new[] { -2f, -0.4f, 0f, 0.65f, 1.2f, 2f, 5f, float.NaN })
            {
                var c = StarCatalog.Colour(bv);
                Assert.IsTrue(c.r >= 0 && c.r <= 1 && c.g >= 0 && c.g <= 1 && c.b >= 0 && c.b <= 1, $"B-V {bv}: {c}");
            }
        }

        // ---- stars in the sky of a place (astropy, no refraction) ----

        [Test]
        public void PolarisStandsAtTheLatitudeInTheNorth()
        {
            var polaris = Nearest(37.95, 89.26);
            Assert.AreEqual(1.97, polaris.Mag, 0.1);
            StarAltAz(polaris, 59.91, 10.75, Utc(2026, 12, 9, 22, 0), out double alt, out double az);
            Assert.AreEqual(60.515, alt, 0.1);
            Assert.AreEqual(359.734, az, 0.2);
            StarAltAz(polaris, 59.91, 10.75, Utc(2026, 12, 10, 4, 0), out alt, out az);
            Assert.AreEqual(59.771, alt, 0.1);
            Assert.AreEqual(358.798, az, 0.2);
            for (int h = 0; h < 24; h++)
            {
                StarAltAz(polaris, Lil, LilLon, Utc(2026, 12, 9, h, 0), out alt, out az);
                Assert.AreEqual(Lil, alt, 0.8, $"{h}h");   // Polaris is 0.66° off the pole
                Assert.Less(AngleDiff(az, 0), 1.6);
            }
        }

        [Test]
        public void VegaAndArcturusMatchTheAlmanac()
        {
            StarAltAz(Nearest(279.2347, 38.7837), Lil, LilLon, Utc(2026, 12, 9, 18, 0), out double alt, out double az);
            Assert.AreEqual(38.122, alt, 0.1, "Vega in the west on a December evening");
            Assert.AreEqual(283.110, az, 0.1);
            StarAltAz(Nearest(213.9153, 19.1824), Lil, LilLon, Utc(2026, 12, 10, 5, 0), out alt, out az);
            Assert.AreEqual(35.473, alt, 0.1, "Arcturus in the east before dawn");
            Assert.AreEqual(117.547, az, 0.1);
        }

        // ---- the moon ----

        [Test]
        public void MoonSeriesMatchesMeeusExample()
        {
            // Example 47.a, 1992 April 12 0h TD (JDE 2448724.5): λ 133.162655°, β −3.229126°, Δ 368409.7 km (full series).
            MoonPosition.Ecliptic(2448724.5, out double lambda, out double beta, out double dist);
            Assert.AreEqual(133.162655, lambda, 0.01);
            Assert.AreEqual(-3.229126, beta, 0.01);
            Assert.AreEqual(368409.7, dist, 50);
            // Example 48.a, the same moment: k = 0.6786, bright limb χ = 285.0°.
            var m = MoonPosition.At(0, 0, Utc(1992, 4, 11, 23, 59, 2));   // 0h TD − ΔT 58 s
            Assert.AreEqual(0.6786, m.Illuminated, 0.002);
            Assert.AreEqual(285.0, m.BrightLimb, 0.5);
        }

        [Test]
        public void MoonMatchesJplHorizons()
        {
            // Lillehammer (10.47° E, 61.12° N, 200 m), airless apparent azimuth / elevation and illuminated fraction.
            var full = MoonPosition.At(Lil, LilLon, Utc(2026, 12, 24, 22, 0));
            Assert.AreEqual(132.610, full.Azimuth, 0.3);
            Assert.AreEqual(47.289, full.Elevation, 0.3);
            Assert.AreEqual(0.98764, full.Illuminated, 0.005);
            var crescent = MoonPosition.At(Lil, LilLon, Utc(2026, 12, 12, 15, 0));
            Assert.AreEqual(193.692, crescent.Azimuth, 0.3);
            Assert.AreEqual(4.945, crescent.Elevation, 0.3);
            Assert.AreEqual(0.11012, crescent.Illuminated, 0.005);
            Assert.Greater(crescent.Apparent, crescent.Elevation, "refraction lifts it");
            Assert.AreEqual(0.2864, full.Radius, 0.005, "0.57° across: near perigee, and 5000 km nearer than the earth's centre at 47°");
        }

        [Test]
        public void NewAndFullMoonOfDecember2026()
        {
            // astropy: new moon 2026-12-09 00:50 UTC, full moon 2026-12-24 01:28 UTC (ecliptic longitudes equal / opposite).
            var newMoon = MoonPosition.At(Lil, LilLon, Utc(2026, 12, 9, 0, 50));
            Assert.Less(newMoon.Illuminated, 0.002);
            Assert.Less(newMoon.Illuminated, MoonPosition.At(Lil, LilLon, Utc(2026, 12, 8, 21, 0)).Illuminated);
            Assert.Less(newMoon.Illuminated, MoonPosition.At(Lil, LilLon, Utc(2026, 12, 9, 5, 0)).Illuminated);
            var fullMoon = MoonPosition.At(Lil, LilLon, Utc(2026, 12, 24, 1, 28));
            Assert.Greater(fullMoon.Illuminated, 0.998);
            Assert.Greater(fullMoon.Illuminated, MoonPosition.At(Lil, LilLon, Utc(2026, 12, 23, 21, 0)).Illuminated);
            Assert.Greater(fullMoon.Illuminated, MoonPosition.At(Lil, LilLon, Utc(2026, 12, 24, 6, 0)).Illuminated);
            for (int h = 0; h < 24 * 60; h += 7)
            {
                var m = MoonPosition.At(Lil, LilLon, Utc(2026, 12, 1, 0, 0).AddHours(h));
                Assert.IsTrue(m.Illuminated >= 0 && m.Illuminated <= 1, $"{h} h: {m.Illuminated}");
            }
        }

        [Test]
        public void BrightLimbFacesTheSun()
        {
            // The limb Meeus' χ names (position angle from celestial north through east) is where the sun is, seen from the moon
            // on the sky: the same direction the sky shader lights the moon's sphere from.
            var start = Utc(2026, 12, 1, 0, 0);
            for (int h = 5; h < 24 * 30; h += 37)
            {
                var t = start.AddHours(h);
                var m = MoonPosition.At(Lil, LilLon, t);
                if (m.Elongation < 10 || m.Elongation > 170) continue;   // near new and full the angle is ill-defined
                var sun = SunPosition.At(Lil, LilLon, t);
                Vector3 mw = SceneLook.Direction((float)m.Elevation, (float)m.Azimuth), sw = SceneLook.Direction((float)sun.Elevation, (float)sun.Azimuth);
                var pole = new Vector3(0, Mathf.Sin((float)Lil * Mathf.Deg2Rad), Mathf.Cos((float)Lil * Mathf.Deg2Rad));
                Vector3 tn = (pole - mw * Vector3.Dot(pole, mw)).normalized, te = Vector3.Cross(mw, tn);   // north, east on the sky
                // East on the sky at the moon: the direction of increasing right ascension (to the left when facing south). In the
                // left-handed world Cross(pole, m) points west (checked on the meridian: pole (0, sin φ, cos φ) × south = −x).
                if (Vector3.Dot(te, Vector3.Cross(mw, pole)) < 0) te = -te;
                Vector3 ts = sw - mw * Vector3.Dot(sw, mw);
                double pa = (Math.Atan2(Vector3.Dot(ts, te), Vector3.Dot(ts, tn)) * 180 / Math.PI + 360) % 360;
                // χ is geocentric, the world directions topocentric: the ~1° parallax turns the angle by up to 1°/sin(elongation).
                double tol = 1 + 1 / Math.Sin(m.Elongation * Math.PI / 180);
                Assert.Less(AngleDiff(pa, m.BrightLimb), tol, $"{t:u}: χ {m.BrightLimb:0.0} vs sun at {pa:0.0}");
            }
        }

        [Test]
        public void MoonGuardsAndPoles()
        {
            foreach (double lat in new[] { -90.0, 0.0, 90.0 })
            {
                var m = MoonPosition.At(lat, 0, Utc(2026, 12, 24, 0, 0));
                foreach (double v in new[] { m.Elevation, m.Apparent, m.Azimuth, m.Illuminated, m.BrightLimb, m.Radius })
                    Assert.IsFalse(double.IsNaN(v) || double.IsInfinity(v), $"lat {lat}");
            }
            var nan = new Moon(double.NaN, double.NaN, double.NaN, 0, 0, double.NaN, double.NaN, double.NaN, double.NaN, 0, double.NaN);
            var s = SceneLook.Evaluate(new Sun(-30, -30, 0, -23), nan, DayPalette.Default, WeatherState.Layers(0, 0, 0, 0, WeatherSource.Chosen, 0));
            Assert.AreEqual(0f, s.MoonLight);
            Assert.IsFalse(s.MoonLeads);
            foreach (float v in new[] { s.AmbientSky.r, s.AmbientSky.b, s.FogColor.g, s.MoonIntensity, s.MoonShadow })
                Assert.IsFalse(float.IsNaN(v) || float.IsInfinity(v));
        }

        // ---- moonlight in the look ----

        static SceneState Night(Moon moon, float cloud = 0f) =>
            SceneLook.Evaluate(new Sun(-30, -30, 0, -23), moon, DayPalette.Default, WeatherState.Layers(cloud, cloud, 0, 0, WeatherSource.Chosen, 0));

        static Moon MoonAt(double el, double phaseAngle) => new Moon(el, el, 180, 0, 0, 384400, 180 - phaseAngle, phaseAngle, (1 + Math.Cos(phaseAngle * Math.PI / 180)) / 2, 0, 0.26);

        [Test]
        public void FullMoonLightsTheNightNewMoonDoesNot()
        {
            var dark = Night(Moon.None);
            var newMoon = Night(MoonAt(40, 178));
            var full = Night(MoonAt(40, 2));
            var quarter = Night(MoonAt(40, 90));
            Assert.AreEqual(dark.AmbientSky.b, newMoon.AmbientSky.b, 0.002f, "new moon: no change");
            Assert.IsFalse(newMoon.MoonLeads);
            Assert.Greater(full.AmbientSky.b, dark.AmbientSky.b * 1.5f, "full moon high: a noticeably brighter night");
            Assert.Less(full.AmbientSky.b, 0.3f * DayPalette.Default.AmbientSky.b, "but nowhere near day");
            Assert.IsTrue(full.MoonLeads, "the moon takes the directional light at night");
            Assert.AreEqual(SceneLook.MoonKey, full.MoonIntensity, 0.01f);
            Assert.Less(quarter.MoonLight, 0.15f * full.MoonLight, "a quarter moon is ~1/11 of the full");
            Assert.Less(Night(MoonAt(2, 2)).MoonLight, 0.5f * full.MoonLight, "low moon dimmed by the air mass");
            Assert.AreEqual(0f, Night(MoonAt(-5, 2)).MoonLight, 1e-6, "set moon: no light");
            Assert.Less(Night(MoonAt(40, 2), 1f).MoonIntensity, 0.15f * full.MoonIntensity, "overcast hides it");
            Assert.AreEqual(full.ExposureEv, dark.ExposureEv, 1e-5, "exposure as before: the moon lifts the night");
        }

        [Test]
        public void DayLookIgnoresTheMoon()
        {
            var weather = WeatherState.Layers(0, 0, 0, 0, WeatherSource.Chosen, 0);
            var with = SceneLook.Evaluate(new Sun(30, 30, 180, 0), MoonAt(30, 2), DayPalette.Default, weather);
            var without = SceneLook.Evaluate(new Sun(30, 30, 180, 0), DayPalette.Default, weather);
            Assert.IsFalse(with.MoonLeads);
            Assert.AreEqual(without.AmbientSky.b, with.AmbientSky.b, 1e-5);
            Assert.AreEqual(without.FogColor.g, with.FogColor.g, 1e-4);
        }
    }
}
