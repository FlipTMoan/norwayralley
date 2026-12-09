using System;
using UnityEngine;

namespace Rally.Core
{
    /// <summary>
    /// The turning sky: Julian day, Greenwich and local mean sidereal time (IAU 1982, Meeus ch. 12), the precession of the
    /// equator from J2000 to the date (IAU 1976, Meeus ch. 21) and the rotation from equatorial coordinates to the Unity world of
    /// a place (+x east, +y up, +z north; left-handed, so that map has determinant −1). Nutation and aberration (~0.006° each)
    /// are left out. Matrices are row-major
    /// double[9]; <see cref="StarRotation"/> is the J2000 → world matrix the sky shaders get (SkyAndTime sets it).
    /// </summary>
    public static class SkyFrame
    {
        const double Rad = Math.PI / 180;

        public static double JulianDay(DateTime utc)
        {
            if (utc.Kind == DateTimeKind.Local) utc = utc.ToUniversalTime();
            return (utc - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalDays + 2440587.5;
        }

        /// <summary>Greenwich mean sidereal time in degrees 0..360 (UTC taken as UT1: under a second).</summary>
        public static double GmstDeg(DateTime utc)
        {
            double d = JulianDay(utc) - 2451545.0, t = d / 36525.0;
            return Mod(280.46061837 + 360.98564736629 * d + t * t * (0.000387933 - t / 38710000.0), 360);
        }

        /// <summary>Local mean sidereal time in degrees (longitude east positive).</summary>
        public static double LstDeg(DateTime utc, double lonDeg) => Mod(GmstDeg(utc) + lonDeg, 360);

        /// <summary>Precession J2000 → mean equator and equinox of the date (row-major).</summary>
        public static double[] Precession(DateTime utc)
        {
            double t = (JulianDay(utc) - 2451545.0) / 36525.0;
            double zeta = (2306.2181 * t + 0.30188 * t * t + 0.017998 * t * t * t) / 3600 * Rad;
            double z = (2306.2181 * t + 1.09468 * t * t + 0.018203 * t * t * t) / 3600 * Rad;
            double th = (2004.3109 * t - 0.42665 * t * t - 0.041833 * t * t * t) / 3600 * Rad;
            double cz = Math.Cos(zeta), sz = Math.Sin(zeta), cZ = Math.Cos(z), sZ = Math.Sin(z), ct = Math.Cos(th), st = Math.Sin(th);
            return new[]
            {
                cz * ct * cZ - sz * sZ, -sz * ct * cZ - cz * sZ, -st * cZ,
                cz * ct * sZ + sz * cZ, -sz * ct * sZ + cz * cZ, -st * sZ,
                cz * st,                -sz * st,                ct,
            };
        }

        /// <summary>Equator of date → world (+x east, +y up, +z north) for a local sidereal time and latitude (row-major).</summary>
        public static double[] Horizontal(double lstDeg, double latDeg)
        {
            double ct = Math.Cos(lstDeg * Rad), st = Math.Sin(lstDeg * Rad), cp = Math.Cos(latDeg * Rad), sp = Math.Sin(latDeg * Rad);
            return new[]
            {
                -st,      ct,       0,
                cp * ct,  cp * st,  sp,
                -sp * ct, -sp * st, cp,
            };
        }

        /// <summary>J2000 equatorial → world at a place and moment: <see cref="Horizontal"/> × <see cref="Precession"/>.</summary>
        public static double[] J2000ToWorld(double latDeg, double lonDeg, DateTime utc) => Mul(Horizontal(LstDeg(utc, lonDeg), latDeg), Precession(utc));

        /// <summary>The same as a Unity matrix (rotation only) for the shaders: mul(_StarRotation, j2000Dir) is the world direction.</summary>
        public static Matrix4x4 StarRotation(double latDeg, double lonDeg, DateTime utc)
        {
            var r = J2000ToWorld(latDeg, lonDeg, utc);
            var m = Matrix4x4.identity;
            for (int i = 0; i < 3; i++)
                for (int j = 0; j < 3; j++) m[i, j] = (float)r[i * 3 + j];
            return m;
        }

        /// <summary>Unit vector of a right ascension and declination (degrees): x to the equinox, z to the pole.</summary>
        public static Vec3d Equatorial(double raDeg, double decDeg)
        {
            double cd = Math.Cos(decDeg * Rad);
            return new Vec3d(cd * Math.Cos(raDeg * Rad), cd * Math.Sin(raDeg * Rad), Math.Sin(decDeg * Rad));
        }

        public static Vec3d Apply(double[] m, Vec3d v) =>
            new Vec3d(m[0] * v.X + m[1] * v.Y + m[2] * v.Z, m[3] * v.X + m[4] * v.Y + m[5] * v.Z, m[6] * v.X + m[7] * v.Y + m[8] * v.Z);

        public static double[] Mul(double[] a, double[] b)
        {
            var r = new double[9];
            for (int i = 0; i < 3; i++)
                for (int j = 0; j < 3; j++) r[i * 3 + j] = a[i * 3] * b[j] + a[i * 3 + 1] * b[3 + j] + a[i * 3 + 2] * b[6 + j];
            return r;
        }

        /// <summary>Elevation (degrees over the horizon) and azimuth (clockwise from north) of a world direction.</summary>
        public static void AltAz(Vec3d w, out double altDeg, out double azDeg)
        {
            double len = Math.Sqrt(w.X * w.X + w.Y * w.Y + w.Z * w.Z);
            if (!(len > 0)) { altDeg = 0; azDeg = 0; return; }
            altDeg = Math.Asin(Math.Max(-1, Math.Min(1, w.Y / len))) / Rad;
            azDeg = Mod(Math.Atan2(w.X, w.Z) / Rad, 360);
        }

        internal static double Mod(double x, double m) { x %= m; return x < 0 ? x + m : x; }
    }

    /// <summary>A double-precision 3-vector for the sky's coordinate work.</summary>
    public readonly struct Vec3d
    {
        public readonly double X, Y, Z;
        public Vec3d(double x, double y, double z) { X = x; Y = y; Z = z; }
        public static Vec3d operator -(Vec3d a, Vec3d b) => new Vec3d(a.X - b.X, a.Y - b.Y, a.Z - b.Z);
        public static Vec3d operator *(Vec3d a, double k) => new Vec3d(a.X * k, a.Y * k, a.Z * k);
        public double Dot(Vec3d b) => X * b.X + Y * b.Y + Z * b.Z;
        public double Length => Math.Sqrt(Dot(this));
        public Vec3d Normalized { get { double l = Length; return l > 0 ? this * (1 / l) : new Vec3d(0, 1, 0); } }
    }
}
