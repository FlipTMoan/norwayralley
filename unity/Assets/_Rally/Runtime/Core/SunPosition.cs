using System;

namespace Rally.Core
{
    /// <summary>Where the sun is, in degrees: elevation over the horizon (geometric centre and as the eye sees it,
    /// with refraction), azimuth clockwise from north, declination.</summary>
    public readonly struct Sun
    {
        public readonly double Elevation, Apparent, Azimuth, Declination;
        public Sun(double elevation, double apparent, double azimuth, double declination)
        { Elevation = elevation; Apparent = apparent; Azimuth = azimuth; Declination = declination; }
    }

    /// <summary>Light phases from the sun's apparent elevation (golden: the disc is up but low).</summary>
    public enum DayPhase : byte { Night, Astronomical, Nautical, Civil, Golden, Day }

    /// <summary>
    /// The NOAA solar calculator (Meeus, about 0.01° between 1800 and 2100) for any place and UTC moment, with the
    /// NOAA refraction term. Port of tasks/proto/scene_state.py sun_position(); checked there against MET Norway's
    /// sunrise API (Lillehammer noon 6.04°, Tromsø midnight sun 3.08°).
    /// </summary>
    public static class SunPosition
    {
        const double Rad = Math.PI / 180, Deg = 180 / Math.PI;

        public static Sun At(double lat, double lon, DateTime utc)
        {
            if (utc.Kind == DateTimeKind.Local) utc = utc.ToUniversalTime();
            double t = (SkyFrame.JulianDay(utc) - 2451545.0) / 36525.0;
            double appLong = ApparentLongitude(t, out double l0, out double m, out double e, out double omega);
            double mr = m * Rad;
            double eps0 = 23 + (26 + (21.448 - t * (46.815 + t * (0.00059 - t * 0.001813))) / 60) / 60;
            double eps = eps0 + 0.00256 * Math.Cos(omega * Rad);
            double decl = Math.Asin(Math.Sin(eps * Rad) * Math.Sin(appLong * Rad)) * Deg;
            double y = Math.Tan(eps * Rad / 2); y *= y;
            double l0r = l0 * Rad;
            double eot = 4 * Deg * (y * Math.Sin(2 * l0r) - 2 * e * Math.Sin(mr) + 4 * e * y * Math.Sin(mr) * Math.Cos(2 * l0r)
                                    - 0.5 * y * y * Math.Sin(4 * l0r) - 1.25 * e * e * Math.Sin(2 * mr));   // minutes
            double minutes = utc.TimeOfDay.TotalMinutes;
            double ha = Mod(minutes + eot + 4 * lon, 1440) / 4 - 180;
            double latr = lat * Rad, dr = decl * Rad, har = ha * Rad;
            double cosz = Math.Sin(latr) * Math.Sin(dr) + Math.Cos(latr) * Math.Cos(dr) * Math.Cos(har);
            double el = 90 - Math.Acos(Math.Max(-1, Math.Min(1, cosz))) * Deg;
            double az = Mod(Math.Atan2(Math.Sin(har), Math.Cos(har) * Math.Sin(latr) - Math.Tan(dr) * Math.Cos(latr)) * Deg + 180, 360);
            return new Sun(el, el + Refraction(el), az, decl);
        }

        /// <summary>The sun's apparent ecliptic longitude (degrees, of date) at <paramref name="t"/> Julian centuries from J2000,
        /// with the mean longitude, mean anomaly, orbit eccentricity and the node the formulas above need (the moon's phase uses it too).</summary>
        public static double ApparentLongitude(double t, out double l0, out double m, out double e, out double omega)
        {
            l0 = Mod(280.46646 + t * (36000.76983 + 0.0003032 * t), 360);
            m = 357.52911 + t * (35999.05029 - 0.0001537 * t);
            e = 0.016708634 - t * (0.000042037 + 0.0000001267 * t);
            double mr = m * Rad;
            double c = Math.Sin(mr) * (1.914602 - t * (0.004817 + 0.000014 * t)) + Math.Sin(2 * mr) * (0.019993 - 0.000101 * t)
                       + Math.Sin(3 * mr) * 0.000289;
            omega = 125.04 - 1934.136 * t;
            return l0 + c - 0.00569 - 0.00478 * Math.Sin(omega * Rad);
        }

        /// <summary>NOAA's atmospheric refraction (degrees) at a geometric elevation: about 0.5° at the horizon.</summary>
        public static double Refraction(double el)
        {
            if (el > 85) return 0;
            if (el > 5) { double te = Math.Tan(el * Rad); return (58.1 / te - 0.07 / (te * te * te) + 0.000086 / Math.Pow(te, 5)) / 3600; }
            if (el > -0.575) return (1735 + el * (-518.2 + el * (103.4 + el * (-12.79 + el * 0.711)))) / 3600;
            return -20.772 / Math.Tan(el * Rad) / 3600;
        }

        /// <summary>Day ≥ 6°, golden 6…−0.833° (the disc up but low), civil to −6°, nautical to −12°, astronomical to −18°, night.</summary>
        public static DayPhase PhaseOf(double apparent)
        {
            if (apparent >= 6) return DayPhase.Day;
            if (apparent >= -0.833) return DayPhase.Golden;
            if (apparent >= -6) return DayPhase.Civil;
            if (apparent >= -12) return DayPhase.Nautical;
            if (apparent >= -18) return DayPhase.Astronomical;
            return DayPhase.Night;
        }

        static double Mod(double x, double m) { x %= m; return x < 0 ? x + m : x; }
    }
}
