using System;
using Rally.Core;
using Unity.Mathematics;

namespace Rally.World
{
    /// <summary>
    /// The coastal express (tasks/plan_20261221_ships.md, owner 2026-12-21): a generic coastal passenger ship (white with a dark hull,
    /// no line's name or colours) on the real Bergen–Kirkenes route, calling at the 34 real ports (<see cref="PortNames"/>) on an
    /// estimated daily timetable: one ship leaves Bergen northbound every evening at <see cref="BergenDepart"/> and one leaves
    /// Kirkenes southbound every day at <see cref="KirkenesDepart"/> (Oslo local time), and a round trip takes
    /// <see cref="CycleDays"/> days, so <see cref="Ships"/> ships sail the route one day apart. The route
    /// (<c>CoastalRoute.g.cs</c>) is baked by bake/bake_coastal_route.py over the bundle's far heights. Between calls a ship keeps
    /// one speed per direction, set so it keeps the timetable; at a call it lies still for the port's <see cref="DwellMinutes"/>.
    /// Pure and deterministic: the same clock gives the same ships for everyone.
    /// </summary>
    public static partial class CoastalExpress
    {
        public const int CycleDays = 11, Ships = 11;
        public const float LengthM = 135f;
        /// <summary>Oslo local time of the daily departures (minutes after midnight).</summary>
        public const int BergenDepart = 20 * 60 + 30, KirkenesDepart = 12 * 60 + 30;
        /// <summary>Hours after leaving Bergen: arrival in Kirkenes (day 6, 09:00), departure from Kirkenes (day 6, 12:30), back in
        /// Bergen (day 11, 14:30); the next trip leaves Bergen at 264 h (day 11, 20:30).</summary>
        public const double KirkenesArriveH = 132.5, KirkenesDepartH = 136, BergenArriveH = 258;

        /// <summary>Time alongside at each port (minutes), the same both ways; the ends are set by the timetable.</summary>
        public static readonly int[] DwellMinutes =
        {
            0, 15, 15, 15, 45, 30, 30, 180, 15, 15, 15, 15, 15, 90, 30, 60, 15, 15, 15, 45, 15, 180, 15, 15, 60, 15, 120, 15, 15, 15, 15, 30, 30, 0,
        };

        static double2[] pts;    // the route in UTM 33
        static double[] s;       // distance along the route at each point (m)
        static double[] portS;   // distance along the route of each port
        static double[] north, south;   // per port: hours after leaving Bergen of [2i] arrival, [2i+1] departure (south: from Kirkenes)
        public static double LengthMeters { get { Build(); return s[s.Length - 1]; } }

        static void Build()
        {
            if (pts != null) return;
            int n = RouteLatLonPort.Length / 3, ports = PortNames.Length;
            var p = new double2[n]; var d = new double[n]; var ps = new double[ports];
            for (int i = 0; i < n; i++)
            {
                var u = Proj.ToUtm(new LatLon(RouteLatLonPort[3 * i], RouteLatLonPort[3 * i + 1]));
                p[i] = new double2(u.E, u.N);
                d[i] = i == 0 ? 0 : d[i - 1] + math.distance(p[i - 1], p[i]);
                int port = (int)RouteLatLonPort[3 * i + 2];
                if (port >= 0) ps[port] = d[i];
            }
            north = Times(ps, 0, KirkenesArriveH, false);
            south = Times(ps, KirkenesDepartH, BergenArriveH, true);
            s = d; portS = ps; pts = p;
        }

        /// <summary>Arrival and departure hours at each port (index by port, 0 = Bergen) for one direction: a constant speed between
        /// calls that fits the sailing time left after the calls.</summary>
        static double[] Times(double[] ps, double leaveH, double arriveH, bool back)
        {
            int m = ps.Length;
            double dwell = 0;
            for (int i = 1; i < m - 1; i++) dwell += DwellMinutes[i] / 60.0;
            double speed = (ps[m - 1] - ps[0]) / (arriveH - leaveH - dwell);   // m per hour
            var t = new double[2 * m];
            double h = leaveH;
            for (int k = 0; k < m; k++)
            {
                int i = back ? m - 1 - k : k;
                if (k > 0) h += Math.Abs(ps[i] - ps[back ? i + 1 : i - 1]) / speed;
                t[2 * i] = h;
                if (k > 0 && k < m - 1) h += DwellMinutes[i] / 60.0;
                t[2 * i + 1] = h;
            }
            return t;
        }

        /// <summary>Arrival/departure (hours after leaving Bergen) at <paramref name="port"/> northbound or southbound.</summary>
        public static (double arrive, double depart) Call(int port, bool southbound)
        {
            Build();
            var t = southbound ? south : north;
            return (t[2 * port], t[2 * port + 1]);
        }

        /// <summary>Hours since ship <paramref name="ship"/> (0 = the one that left Bergen most recently) left Bergen, at
        /// <paramref name="t"/> (s, UTC epoch). Ship k left k days before ship 0.</summary>
        public static double TripHours(double t, int ship)
        {
            var utc = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddSeconds(t);
            double local = t + OsloTime.OffsetHours(utc) * 3600.0;
            double sinceDepart = ((local - BergenDepart * 60.0) % 86400.0 + 86400.0) % 86400.0;
            return sinceDepart / 3600.0 + 24.0 * ship;
        }

        /// <summary>Where along the route (m from Bergen) a ship is <paramref name="h"/> hours into its trip, its speed (m/s) and
        /// whether it sails south.</summary>
        public static double Along(double h, out float speedMs, out bool southbound)
        {
            Build();
            southbound = h >= KirkenesArriveH;
            var t = southbound ? south : north;
            int m = portS.Length;
            speedMs = 0f;
            if (!southbound)
            {
                for (int i = 0; i < m - 1; i++)
                {
                    if (h < t[2 * i + 1]) return portS[i];   // alongside
                    if (h < t[2 * (i + 1)]) { double f = (h - t[2 * i + 1]) / (t[2 * (i + 1)] - t[2 * i + 1]); speedMs = (float)((portS[i + 1] - portS[i]) / ((t[2 * (i + 1)] - t[2 * i + 1]) * 3600)); return portS[i] + f * (portS[i + 1] - portS[i]); }
                }
                return portS[m - 1];
            }
            for (int i = m - 1; i > 0; i--)
            {
                if (h < t[2 * i + 1]) return portS[i];
                if (h < t[2 * (i - 1)]) { double f = (h - t[2 * i + 1]) / (t[2 * (i - 1)] - t[2 * i + 1]); speedMs = (float)((portS[i] - portS[i - 1]) / ((t[2 * (i - 1)] - t[2 * i + 1]) * 3600)); return portS[i] - f * (portS[i] - portS[i - 1]); }
            }
            return portS[0];   // in Bergen until the next trip
        }

        /// <summary>The point and heading (unit E, N; the way the ship faces) at <paramref name="along"/> m from Bergen.</summary>
        public static double2 At(double along, bool southbound, out double2 dir)
        {
            Build();
            int lo = 0, hi = s.Length - 1;
            along = math.clamp(along, 0, s[hi]);
            while (hi - lo > 1) { int mid = (lo + hi) >> 1; if (s[mid] <= along) lo = mid; else hi = mid; }
            double seg = s[hi] - s[lo];
            dir = seg > 0 ? (pts[hi] - pts[lo]) / seg : new double2(0, 1);
            if (southbound) dir = -dir;
            return seg > 0 ? math.lerp(pts[lo], pts[hi], (along - s[lo]) / seg) : pts[lo];
        }

        /// <summary>Poses ship <c>v.Cell</c> (0…<see cref="Ships"/>−1) at <paramref name="t"/>.</summary>
        public static void Pose(ref Vessel v, double t)
        {
            double along = Along(TripHours(t, (int)v.Cell), out v.SpeedMs, out v.Back);
            var p = At(along, v.Back, out var d);
            v.Pos = new Utm33(p.x, p.y);
            v.DirE = (float)d.x; v.DirN = (float)d.y;
            v.Rise = 1f;
        }

        /// <summary>The coastal express ships within <paramref name="radiusM"/> of <paramref name="at"/> at <paramref name="t"/>.</summary>
        public static int Near(double t, Utm33 at, float radiusM, Span<Vessel> into)
        {
            int n = 0;
            for (int k = 0; k < Ships && n < into.Length; k++)
            {
                var v = new Vessel { Kind = ShipKind.Express, Cell = k, LengthM = LengthM, Seed = (uint)(k * 2654435761u) };
                Pose(ref v, t);
                v.DistM = (float)math.distance(new double2(v.Pos.E, v.Pos.N), new double2(at.E, at.N));
                if (v.DistM <= radiusM) into[n++] = v;
            }
            return n;
        }
    }
}
