using System;

namespace Rally.Core
{
    /// <summary>Where the moon is and how much of it is lit, in degrees: topocentric elevation (geometric and with refraction),
    /// azimuth clockwise from north, geocentric right ascension / declination of date, distance, the elongation from the sun,
    /// the phase angle, the illuminated fraction 0..1, the position angle of the bright limb (from celestial north through east,
    /// Meeus 48.5) and the angular radius.</summary>
    public readonly struct Moon
    {
        public readonly double Elevation, Apparent, Azimuth, Ra, Dec, DistanceKm, Elongation, PhaseAngle, Illuminated, BrightLimb, Radius;
        public Moon(double elevation, double apparent, double azimuth, double ra, double dec, double distanceKm, double elongation,
                    double phaseAngle, double illuminated, double brightLimb, double radius)
        {
            Elevation = elevation; Apparent = apparent; Azimuth = azimuth; Ra = ra; Dec = dec; DistanceKm = distanceKm; Elongation = elongation;
            PhaseAngle = phaseAngle; Illuminated = illuminated; BrightLimb = brightLimb; Radius = radius;
        }

        /// <summary>No moon: under the horizon and new (what the look takes when nobody asked for the moon).</summary>
        public static Moon None => new Moon(-90, -90, 0, 0, 0, 384400, 0, 180, 0, 0, 0.26);

        /// <summary>The moon's brightness relative to the full moon at this phase angle (Allen's phase law: a quarter moon is ~1/11 of full).</summary>
        public double PhaseBrightness => Math.Pow(10, -0.4 * (0.026 * Math.Abs(PhaseAngle) + 4e-9 * Math.Pow(PhaseAngle, 4)));
    }

    /// <summary>
    /// The moon from a short version of Meeus' lunar theory (ch. 47: the 26 largest longitude and distance terms and 20 latitude
    /// terms, about 0.05° against the full series), made topocentric by subtracting the observer's place (the ~1° parallax), with
    /// the NOAA refraction of <see cref="SunPosition.Refraction"/>. The phase follows Meeus ch. 48. Checked against JPL Horizons.
    /// </summary>
    public static class MoonPosition
    {
        const double Rad = Math.PI / 180, Deg = 180 / Math.PI;
        const double EarthRadiusKm = 6378.14, SunKm = 149597870.7, MoonRadiusKm = 1737.4;
        /// <summary>Terrestrial minus universal time around 2026 (s): the theory runs on TT.</summary>
        const double DeltaT = 69.2;

        // D, M, M', F, Σl (1e-6°), Σr (1e-3 km)
        static readonly double[,] LR =
        {
            { 0, 0, 1, 0, 6288774, -20905355 }, { 2, 0, -1, 0, 1274027, -3699111 }, { 2, 0, 0, 0, 658314, -2955968 },
            { 0, 0, 2, 0, 213618, -569925 }, { 0, 1, 0, 0, -185116, 48888 }, { 0, 0, 0, 2, -114332, -3149 },
            { 2, 0, -2, 0, 58793, 246158 }, { 2, -1, -1, 0, 57066, -152138 }, { 2, 0, 1, 0, 53322, -170733 },
            { 2, -1, 0, 0, 45758, -204586 }, { 0, 1, -1, 0, -40923, -129620 }, { 1, 0, 0, 0, -34720, 108743 },
            { 0, 1, 1, 0, -30383, 104755 }, { 2, 0, 0, -2, 15327, 10321 }, { 0, 0, 1, 2, -12528, 0 },
            { 0, 0, 1, -2, 10980, 79661 }, { 4, 0, -1, 0, 10675, -34782 }, { 0, 0, 3, 0, 10034, -23210 },
            { 4, 0, -2, 0, 8548, -21636 }, { 2, 1, -1, 0, -7888, 24208 }, { 2, 1, 0, 0, -6766, 30824 },
            { 1, 0, -1, 0, -5163, -8379 }, { 1, 1, 0, 0, 4987, -16675 }, { 2, -1, 1, 0, 4036, -12831 },
            { 2, 0, 2, 0, 3994, -10445 }, { 4, 0, 0, 0, 3861, -11650 }, { 2, 0, -3, 0, 3665, 14403 },
        };
        // D, M, M', F, Σb (1e-6°)
        static readonly double[,] B =
        {
            { 0, 0, 0, 1, 5128122 }, { 0, 0, 1, 1, 280602 }, { 0, 0, 1, -1, 277693 }, { 2, 0, 0, -1, 173237 },
            { 2, 0, -1, 1, 55413 }, { 2, 0, -1, -1, 46271 }, { 2, 0, 0, 1, 32573 }, { 0, 0, 2, 1, 17198 },
            { 2, 0, 1, -1, 9266 }, { 0, 0, 2, -1, 8822 }, { 2, -1, 0, -1, 8216 }, { 2, 0, -2, -1, 4324 },
            { 2, 0, 1, 1, 4200 }, { 2, 1, 0, -1, -3359 }, { 2, -1, -1, 1, 2463 }, { 2, -1, 0, 1, 2211 },
            { 2, -1, -1, -1, 2065 }, { 0, 1, -1, -1, -1870 }, { 4, 0, -1, -1, 1828 }, { 0, 1, 0, 1, -1794 },
        };

        /// <summary>Geocentric ecliptic longitude and latitude (degrees, mean equinox of date) and distance (km) at a Julian
        /// ephemeris day (Meeus example 47.a, 1992-04-12 0h TD: 133.162655°, −3.229126°, 368409.7 km).</summary>
        public static void Ecliptic(double jde, out double lambda, out double beta, out double distanceKm)
        {
            double t = (jde - 2451545.0) / 36525.0;
            double lp = 218.3164477 + 481267.88123421 * t - 0.0015786 * t * t;
            double d = 297.8501921 + 445267.1114034 * t - 0.0018819 * t * t;
            double m = 357.5291092 + 35999.0502909 * t - 0.0001536 * t * t;
            double mp = 134.9633964 + 477198.8675055 * t + 0.0087414 * t * t;
            double f = 93.2720950 + 483202.0175233 * t - 0.0036539 * t * t;
            double e = 1 - 0.002516 * t - 0.0000074 * t * t;
            double a1 = 119.75 + 131.849 * t, a2 = 53.09 + 479264.290 * t, a3 = 313.45 + 481266.484 * t;
            double sl = 0, sr = 0, sb = 0;
            for (int i = 0; i < LR.GetLength(0); i++)
            {
                double arg = (LR[i, 0] * d + LR[i, 1] * m + LR[i, 2] * mp + LR[i, 3] * f) * Rad;
                double ek = Math.Abs(LR[i, 1]) == 1 ? e : Math.Abs(LR[i, 1]) == 2 ? e * e : 1;
                sl += LR[i, 4] * ek * Math.Sin(arg);
                sr += LR[i, 5] * ek * Math.Cos(arg);
            }
            for (int i = 0; i < B.GetLength(0); i++)
            {
                double arg = (B[i, 0] * d + B[i, 1] * m + B[i, 2] * mp + B[i, 3] * f) * Rad;
                double ek = Math.Abs(B[i, 1]) == 1 ? e : Math.Abs(B[i, 1]) == 2 ? e * e : 1;
                sb += B[i, 4] * ek * Math.Sin(arg);
            }
            sl += 3958 * Math.Sin(a1 * Rad) + 1962 * Math.Sin((lp - f) * Rad) + 318 * Math.Sin(a2 * Rad);
            sb += -2235 * Math.Sin(lp * Rad) + 382 * Math.Sin(a3 * Rad) + 175 * Math.Sin((a1 - f) * Rad) + 175 * Math.Sin((a1 + f) * Rad)
                  + 127 * Math.Sin((lp - mp) * Rad) - 115 * Math.Sin((lp + mp) * Rad);
            lambda = SkyFrame.Mod(lp + sl / 1e6, 360);
            beta = sb / 1e6;
            distanceKm = 385000.56 + sr / 1000;
        }

        public static Moon At(double lat, double lon, DateTime utc)
        {
            double jd = SkyFrame.JulianDay(utc), jde = jd + DeltaT / 86400;
            Ecliptic(jde, out double lambda, out double beta, out double dist);
            double t = (jde - 2451545.0) / 36525.0;
            double eps = (23.4392911 - 0.0130042 * t) * Rad;
            ToEquatorial(lambda, beta, eps, out double ra, out double dec);

            // The sun (apparent longitude, of date) for the elongation, phase angle and bright limb.
            double sunLon = SunPosition.ApparentLongitude(t, out _, out _, out _, out _);
            ToEquatorial(sunLon, 0, eps, out double sra, out double sdec);
            double cosPsi = Math.Cos(beta * Rad) * Math.Cos((lambda - sunLon) * Rad);
            double psi = Math.Acos(Math.Max(-1, Math.Min(1, cosPsi)));
            double phase = Math.Atan2(SunKm * Math.Sin(psi), dist - SunKm * Math.Cos(psi));
            double k = (1 + Math.Cos(phase)) / 2;
            double dra = (sra - ra) * Rad;
            double chi = SkyFrame.Mod(Math.Atan2(Math.Cos(sdec * Rad) * Math.Sin(dra),
                Math.Sin(sdec * Rad) * Math.Cos(dec * Rad) - Math.Cos(sdec * Rad) * Math.Sin(dec * Rad) * Math.Cos(dra)) * Deg, 360);

            // Topocentric: the moon's place seen from the observer EarthRadiusKm up from the earth's centre (horizontal frame).
            var h = SkyFrame.Horizontal(SkyFrame.LstDeg(utc, lon), lat);
            var geo = SkyFrame.Apply(h, SkyFrame.Equatorial(ra, dec)) * dist;
            var topo = geo - new Vec3d(0, EarthRadiusKm, 0);
            SkyFrame.AltAz(topo, out double el, out double az);
            double radius = Math.Asin(MoonRadiusKm / Math.Max(topo.Length, MoonRadiusKm * 2)) * Deg;
            return new Moon(el, el + SunPosition.Refraction(el), az, ra, dec, dist, psi * Deg, phase * Deg, k, chi, radius);
        }

        static void ToEquatorial(double lambda, double beta, double eps, out double ra, out double dec)
        {
            double l = lambda * Rad, b = beta * Rad;
            ra = SkyFrame.Mod(Math.Atan2(Math.Sin(l) * Math.Cos(eps) - Math.Tan(b) * Math.Sin(eps), Math.Cos(l)) * Deg, 360);
            dec = Math.Asin(Math.Max(-1, Math.Min(1, Math.Sin(b) * Math.Cos(eps) + Math.Cos(b) * Math.Sin(eps) * Math.Sin(l)))) * Deg;
        }
    }
}
