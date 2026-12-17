using System.Collections.Generic;
using System;

namespace Rally.Core
{
    /// <summary>Where one international ferry is at a moment (<see cref="SeaFerries.Pose"/>).</summary>
    public struct ShipPose
    {
        public short Ship;
        /// <summary>The ship's middle, already moved to the starboard side of the lane.</summary>
        public Utm33 Pos;
        /// <summary>Heading (unit, east and north).</summary>
        public float DirE, DirN;
        public float SpeedMs, LengthM;
        public bool Docked;
        /// <summary>The quay it lies at (docked) or sails to.</summary>
        public byte Quay;
        public float DistM;
    }

    /// <summary>
    /// The big car ferries between Norway and Denmark/Germany (tasks/plan_20261216_intl_ferries.md), sailing their real lanes on a
    /// fixed timetable. Each ship runs a cycle of calls (quay, arrival, departure; Oslo wall-clock minutes from the cycle's first
    /// midnight) repeated every <c>PeriodDays</c> from 2026-12-14; a daily line has two ships half a cycle apart. Between calls a
    /// ship follows its sea path (generated over Kartverket DTM 10 sea cells, ≥ ~150 m from land in Norway; hand-drawn in Danish
    /// and German waters), keeps to starboard (300 m in open water where the measured room is ≥ 400 m, else 40 % of the room to land, none at the quay), slow for the first
    /// and last 2.5 km. At a call it lies with its bow at the quay. Pure: a position follows from the clock alone, so every
    /// client of a friends room sees the same ships.
    /// Sources: Fjord Line from Entur's national timetable (NeTEx / Journey Planner, NLOD, read 2026-12-16); Color Line
    /// Oslo–Kiel and Larvik–Hirtshals, DFDS Oslo–Copenhagen from the operators' published sailing pattern (not open data,
    /// a reviewed pattern; see the plan). No operator livery or name is drawn.
    /// </summary>
    public static class SeaFerries
    {
        /// <summary>Ships farther than this are not drawn.</summary>
        public const float RadiusM = 30000f;
        public const int MaxDrawn = 6;
        /// <summary>Speed in the harbour reach (~8 kn) and its length at each end.</summary>
        public const float PortSpeedMs = 4f, PortReachM = 2500f;
        /// <summary>Starboard offset of the lane at most (m) and as a share of the room to land.</summary>
        public const float LaneOffsetM = 300f, LaneShare = 0.4f, TaperM = 1500f;

        public enum Q : byte { OslC, OslD, Kiel, Cph, Lar, HirC, Krs, HirF, Bgo, Svg }

        /// <summary>Quay names and the operator lines (data and credits only; never drawn).</summary>
        public static readonly string[] QuayNames =
        {
            "Oslo Hjortneskaia", "Oslo Vippetangen (DFDS)", "Kiel Norwegenkai", "Copenhagen DFDS terminal", "Larvik Color Line terminal",
            "Hirtshals Color Line terminal", "Kristiansand ferry terminal", "Hirtshals Fjord Line terminal", "Bergen Jektevik", "Risavika (Stavanger)",
        };

        sealed class SeaPath
        {
            public readonly Q From, To;
            public readonly double[] LatLonClear;
            public Utm33[] P; public double[] S; public float[] Clear;
            public SeaPath(Q from, Q to, double[] latLonClear) { From = from; To = to; LatLonClear = latLonClear; }
            public double Length => S[S.Length - 1];
        }

        static readonly SeaPath[] Paths =
        {
            new SeaPath(Q.OslC, Q.Kiel, new double[] { 59.90850, 10.70930, 0, 59.90273, 10.70708, 286, 59.89412, 10.69119, 260, 59.80761, 10.55065, 400, 59.72530, 10.56338, 393, 59.71504, 10.57899, 400, 59.69699, 10.59027, 263, 59.67579, 10.61528, 311, 59.55015, 10.62280, 400, 59.41604, 10.56604, 400, 58.96861, 10.63158, 400, 58.95000, 10.60000, 400, 58.40000, 10.75000, 400, 57.90000, 10.95000, 400, 57.30000, 11.40000, 400, 56.95000, 11.30000, 400, 56.40000, 11.20000, 400, 56.05000, 11.05000, 400, 55.75000, 10.95000, 400, 55.55000, 10.98000, 400, 55.33000, 11.02000, 400, 55.15000, 10.95000, 400, 54.95000, 10.85000, 400, 54.75000, 10.55000, 400, 54.55000, 10.32000, 400, 54.42000, 10.20000, 400, 54.31700, 10.13940, 0 }),   // OslC_Kiel
            new SeaPath(Q.OslD, Q.Cph, new double[] { 59.90300, 10.74250, 0, 59.89933, 10.74063, 221, 59.90258, 10.71605, 356, 59.87227, 10.64215, 400, 59.76425, 10.54484, 400, 59.72405, 10.56622, 305, 59.71370, 10.57917, 400, 59.69699, 10.59027, 263, 59.67579, 10.61528, 311, 59.55015, 10.62280, 400, 59.41604, 10.56604, 400, 58.96861, 10.63158, 400, 58.95000, 10.60000, 400, 58.40000, 10.80000, 400, 57.90000, 10.95000, 400, 57.30000, 11.50000, 400, 56.90000, 11.85000, 400, 56.40000, 12.20000, 400, 56.12000, 12.58000, 400, 56.03000, 12.65000, 400, 55.88000, 12.72000, 400, 55.75000, 12.66000, 400, 55.69930, 12.60500, 0 }),   // OslD_Cph
            new SeaPath(Q.Lar, Q.HirC, new double[] { 59.04700, 10.03700, 0, 59.02938, 10.03867, 400, 58.96140, 10.08417, 400, 58.85000, 10.10000, 400, 57.62000, 9.95500, 400, 57.60150, 9.96400, 150, 57.59290, 9.96840, 0 }),   // Lar_HirC
            new SeaPath(Q.Krs, Q.HirF, new double[] { 58.14430, 7.98580, 0, 58.13273, 7.98979, 400, 58.11903, 8.02741, 400, 58.00277, 8.10954, 400, 57.95000, 8.15000, 400, 57.70000, 9.80000, 400, 57.62000, 9.96200, 400, 57.60100, 9.97200, 150, 57.59480, 9.97960, 0 }),   // Krs_HirF
            new SeaPath(Q.Bgo, Q.Svg, new double[] { 60.39220, 5.30820, 0, 60.40232, 5.23271, 512, 60.37346, 5.16579, 224, 60.33994, 5.17488, 260, 60.33424, 5.19304, 242, 60.30730, 5.19572, 400, 60.27512, 5.17921, 400, 60.25256, 5.15327, 400, 60.21628, 5.17626, 400, 60.18429, 5.16956, 400, 60.14317, 5.01321, 400, 60.01849, 4.93083, 400, 59.33520, 5.08159, 400, 59.09843, 5.19291, 400, 59.02246, 5.40836, 400, 58.99851, 5.45818, 400, 58.97461, 5.50162, 400, 58.95207, 5.54881, 400, 58.93027, 5.56951, 244, 58.92168, 5.58550, 102, 58.92080, 5.58330, 0 }),   // Bgo_Svg
            new SeaPath(Q.Svg, Q.HirF, new double[] { 58.92080, 5.58330, 0, 58.92584, 5.58085, 216, 58.93027, 5.56739, 331, 58.91743, 5.54034, 400, 58.89654, 5.47798, 400, 58.80000, 5.30000, 400, 58.40000, 5.30000, 400, 57.95000, 6.40000, 400, 57.75000, 7.20000, 400, 57.66000, 9.55000, 400, 57.62500, 9.95800, 400, 57.60100, 9.97200, 150, 57.59480, 9.97960, 0 }),   // Svg_HirF
            new SeaPath(Q.Krs, Q.Svg, new double[] { 58.14430, 7.98580, 0, 58.13273, 7.98979, 400, 58.11903, 8.02741, 400, 58.00277, 8.10954, 400, 57.95000, 8.15000, 400, 57.85000, 7.40000, 400, 57.95000, 6.40000, 400, 58.40000, 5.30000, 400, 58.80000, 5.30000, 400, 58.89654, 5.47798, 400, 58.91743, 5.54034, 400, 58.93027, 5.56739, 331, 58.92584, 5.58085, 216, 58.92080, 5.58330, 0 }),   // Krs_Svg
        };

        readonly struct Call
        {
            public readonly Q Quay; public readonly int Arr, Dep;   // minutes from the cycle's first local midnight
            public Call(Q quay, int arr, int dep) { Quay = quay; Arr = arr; Dep = dep; }
        }

        sealed class Ship
        {
            public readonly string Line; public readonly float LengthM; public readonly int PeriodDays, PhaseDays;
            public Call[] Calls;   // the last call is the first one again, a period later (Fjord Line: replaced by the live timetable)
            public Ship(string line, float lengthM, int periodDays, int phaseDays, params Call[] calls)
            { Line = line; LengthM = lengthM; PeriodDays = periodDays; PhaseDays = phaseDays; Calls = calls; }
        }

        static int M(int day, int h, int m) => day * 1440 + h * 60 + m;
        static Call C(Q q, int arr, int dep) => new Call(q, arr, dep);

        // Calls of one cycle, the bundled fallback; each line's source and check date:
        // - Fjord Line Bergen–Risavika–Hirtshals–Kristiansand: Entur national timetable (NLOD), FJL:ServiceJourney:BGO-KRS-1400 and
        //   KRS-BGO-1430, checked 2026-12-16 (daily all year). Replaced at run time by the live Entur answer (SetFjordLine).
        // - Color Line Oslo–Kiel: colorline.com/kiel-oslo, checked 2026-12-16: daily 14:00 both ways, arrival 10:00 next day.
        // - DFDS Oslo–Copenhagen: dfds.com Oslo terminal page (16:30 departure, shown for Jan 2026), checked 2026-12-16; the 10:00 /
        //   09:45 arrivals are NOT verified (DFDS's timetable pages load their data dynamically).
        // - Color Line Larvik–Hirtshals: crossing 3 h 45 from colorline.com/denmark-norway, checked 2026-12-16; the departure times are
        //   NOT verified on the operator's page (dynamic): openferry.com (undated) and directferries (Apr 2025).
        static Ship[] MakeShips()
        {
            Call[] kiel = { C(Q.OslC, M(0, 10, 0), M(0, 14, 0)), C(Q.Kiel, M(1, 10, 0), M(1, 14, 0)), C(Q.OslC, M(2, 10, 0), M(2, 14, 0)) };
            Call[] dfds = { C(Q.OslD, M(0, 9, 45), M(0, 16, 30)), C(Q.Cph, M(1, 10, 0), M(1, 16, 30)), C(Q.OslD, M(2, 9, 45), M(2, 16, 30)) };
            Call[] larA = { C(Q.Lar, M(0, 2, 15), M(0, 8, 0)), C(Q.HirC, M(0, 11, 45), M(0, 12, 50)), C(Q.Lar, M(0, 16, 35), M(0, 17, 35)),
                            C(Q.HirC, M(0, 21, 20), M(0, 22, 30)), C(Q.Lar, M(1, 2, 15), M(1, 8, 0)) };
            Call[] larB = { C(Q.Lar, M(0, 11, 45), M(0, 12, 45)), C(Q.HirC, M(0, 16, 30), M(0, 17, 30)), C(Q.Lar, M(0, 21, 15), M(0, 22, 15)),
                            C(Q.HirC, M(1, 2, 0), M(1, 8, 0)), C(Q.Lar, M(1, 11, 45), M(1, 12, 45)) };
            Call[] fjl = { C(Q.Bgo, M(0, 13, 0), M(0, 14, 0)), C(Q.Svg, M(0, 19, 30), M(0, 20, 30)), C(Q.HirF, M(1, 8, 0), M(1, 9, 30)),
                           C(Q.Krs, M(1, 13, 25), M(1, 14, 30)), C(Q.HirF, M(1, 18, 15), M(1, 19, 15)), C(Q.Krs, M(1, 23, 0), M(1, 23, 15)),
                           C(Q.Svg, M(2, 7, 0), M(2, 7, 30)), C(Q.Bgo, M(2, 13, 0), M(2, 14, 0)) };
            return new[]
            {
                new Ship("Color Line Oslo–Kiel", 224f, 2, 0, kiel), new Ship("Color Line Oslo–Kiel", 224f, 2, 1, kiel),
                new Ship("DFDS Oslo–Copenhagen", 170f, 2, 0, dfds), new Ship("DFDS Oslo–Copenhagen", 170f, 2, 1, dfds),
                new Ship("Color Line Larvik–Hirtshals", 212f, 1, 0, larA), new Ship("Color Line Larvik–Hirtshals", 212f, 1, 0, larB),
                new Ship("Fjord Line Bergen–Stavanger–Hirtshals–Kristiansand", 170f, 2, 0, fjl),
                new Ship("Fjord Line Bergen–Stavanger–Hirtshals–Kristiansand", 170f, 2, 1, fjl),
            };
        }

        static readonly Ship[] Ships = MakeShips();
        static readonly Call[] FjordLineBundled = Ships[6].Calls;

        /// <summary>Where the Fjord Line times come from now (logged): the bundled table or the live Entur timetable.</summary>
        public static string FjordLineSource { get; private set; } = "bundled table (Entur, checked 2026-12-16)";

        /// <summary>
        /// The Fjord Line rotation from one day's two Entur journeys: <paramref name="south"/> Bergen → … → Kristiansand and
        /// <paramref name="north"/> Kristiansand → … → Bergen (quay, arrival and departure minutes after that journey's local
        /// midnight, day offsets included). A ship sails south on day 0 and north on day 1. False (and nothing changed) when the
        /// journeys do not make a 2-day Bergen-to-Bergen cycle on the known quays.
        /// </summary>
        public static bool SetFjordLine(Q[] southQ, int[] southArr, int[] southDep, Q[] northQ, int[] northArr, int[] northDep, string source)
        {
            int ns = southQ.Length, nn = northQ.Length;
            if (ns < 2 || nn < 2 || southQ[0] != Q.Bgo || northQ[nn - 1] != Q.Bgo || southQ[ns - 1] != Q.Krs || northQ[0] != Q.Krs) return false;
            var c = new System.Collections.Generic.List<Call>();
            c.Add(C(Q.Bgo, northArr[nn - 1] + 1440 - 2880, southDep[0]));
            for (int i = 1; i < ns - 1; i++) c.Add(C(southQ[i], southArr[i], southDep[i]));
            c.Add(C(Q.Krs, southArr[ns - 1], northDep[0] + 1440));
            for (int i = 1; i < nn - 1; i++) c.Add(C(northQ[i], northArr[i] + 1440, northDep[i] + 1440));
            c.Add(C(Q.Bgo, northArr[nn - 1] + 1440, southDep[0] + 2880));
            for (int i = 0; i < c.Count; i++)
            {
                if (c[i].Arr > c[i].Dep) return false;
                if (i > 0 && c[i].Arr <= c[i - 1].Dep) return false;
            }
            for (int i = 1; i < c.Count; i++)
                if (!HasPath(c[i - 1].Quay, c[i].Quay)) return false;
            var calls = c.ToArray();
            Ships[6].Calls = calls; Ships[7].Calls = calls;
            FjordLineSource = source;
            return true;
        }

        /// <summary>Back to the bundled Fjord Line table (tests).</summary>
        public static void ResetFjordLine() { Ships[6].Calls = FjordLineBundled; Ships[7].Calls = FjordLineBundled; FjordLineSource = "bundled table (Entur, checked 2026-12-16)"; }

        static bool HasPath(Q a, Q b)
        {
            foreach (var p in Paths) if ((p.From == a && p.To == b) || (p.From == b && p.To == a)) return true;
            return false;
        }

        /// <summary>The quay of an NSR stop place id (Entur), or false.</summary>
        public static bool QuayOfNsr(string id, out Q q)
        {
            switch (id)
            {
                case "NSR:StopPlace:64572": q = Q.Bgo; return true;
                case "NSR:StopPlace:62026": q = Q.Svg; return true;
                case "NSR:StopPlace:63632": q = Q.HirF; return true;
                case "NSR:StopPlace:57959": q = Q.Krs; return true;
                case "NSR:StopPlace:57958": q = Q.HirC; return true;
                case "NSR:StopPlace:57960": q = Q.OslC; return true;
                case "NSR:StopPlace:57961": q = Q.Kiel; return true;
                default: q = Q.Bgo; return false;
            }
        }
        /// <summary>Each international sea path as a UTM line (Boats keep clear of these lanes).</summary>
        public static IEnumerable<IReadOnlyList<Utm33>> Lanes() { Ensure(); foreach (var p in Paths) yield return p.P; }

        public static int ShipCount => Ships.Length;
        public static string LineOf(int ship) => Ships[ship].Line;
        public static float LengthOf(int ship) => Ships[ship].LengthM;

        /// <summary>The cycles' day 0: Monday 2026-12-14 (local).</summary>
        static readonly DateTime Epoch = new DateTime(2026, 12, 14, 0, 0, 0, DateTimeKind.Unspecified);

        static bool ready;
        static void Ensure()
        {
            if (ready) return;
            foreach (var p in Paths)
            {
                int n = p.LatLonClear.Length / 3;
                p.P = new Utm33[n]; p.S = new double[n]; p.Clear = new float[n];
                for (int i = 0; i < n; i++)
                {
                    p.P[i] = Proj.ToUtm(new LatLon(p.LatLonClear[3 * i], p.LatLonClear[3 * i + 1]));
                    p.Clear[i] = (float)p.LatLonClear[3 * i + 2];
                    if (i > 0) { double de = p.P[i].E - p.P[i - 1].E, dn = p.P[i].N - p.P[i - 1].N; p.S[i] = p.S[i - 1] + Math.Sqrt(de * de + dn * dn); }
                }
            }
            ready = true;
        }

        static SeaPath Find(Q a, Q b, out bool reversed)
        {
            foreach (var p in Paths)
            {
                if (p.From == a && p.To == b) { reversed = false; return p; }
                if (p.From == b && p.To == a) { reversed = true; return p; }
            }
            throw new InvalidOperationException($"no sea path {a}–{b}");
        }

        /// <summary>A quay's position (the end of its path).</summary>
        public static Utm33 QuayAt(Q q)
        {
            Ensure();
            foreach (var p in Paths)
            {
                if (p.From == q) return p.P[0];
                if (p.To == q) return p.P[p.P.Length - 1];
            }
            throw new ArgumentException(q.ToString());
        }

        /// <summary>Wall-clock minutes (Oslo) since the epoch's local midnight.</summary>
        public static double LocalMinutes(double t)
        {
            var local = OsloTime.ToLocal(new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddSeconds(t));
            return (local - Epoch).TotalMinutes;
        }

        /// <summary>
        /// Where <paramref name="ship"/> is at <paramref name="t"/> (seconds since the Unix epoch, UTC: <see cref="AirTraffic.Seconds"/>).
        /// </summary>
        public static ShipPose Pose(int ship, double t)
        {
            Ensure();
            var s = Ships[ship];
            double period = s.PeriodDays * 1440.0;
            double m = LocalMinutes(t) - s.PhaseDays * 1440.0;
            m -= Math.Floor(m / period) * period;   // 0 .. period
            var calls = s.Calls;
            // Before the first call's departure the ship is still at the end of the last cycle, i.e. at the first quay.
            if (m < calls[0].Dep) m += period;
            var pose = new ShipPose { Ship = (short)ship, LengthM = s.LengthM };
            for (int i = 0; i < calls.Length - 1; i++)
            {
                var c = calls[i]; var nx = calls[i + 1];
                if (m < c.Dep) { Dock(s, calls[i - 1 < 0 ? 0 : i - 1].Quay, c.Quay, ref pose); return pose; }
                if (m < nx.Arr)
                {
                    Sail(s, c.Quay, nx.Quay, (m - c.Dep) * 60.0, (nx.Arr - c.Dep) * 60.0, ref pose);
                    return pose;
                }
            }
            int last = calls.Length - 1;
            Dock(s, calls[last - 1].Quay, calls[last].Quay, ref pose);
            return pose;
        }

        /// <summary>Lying at <paramref name="at"/>, arrived from <paramref name="from"/>: bow at the quay, middle half a length out.</summary>
        static void Dock(Ship s, Q from, Q at, ref ShipPose pose)
        {
            var p = Find(from, at, out bool rev);
            double len = p.Length;
            At(p, rev, len - s.LengthM * 0.5, out pose.Pos, out pose.DirE, out pose.DirN);
            pose.Docked = true; pose.SpeedMs = 0f; pose.Quay = (byte)at;
        }

        static void Sail(Ship s, Q from, Q to, double sec, double dur, ref ShipPose pose)
        {
            var p = Find(from, to, out bool rev);
            double half = s.LengthM * 0.5;
            double run = Math.Max(1, p.Length - 2 * half);
            double d = Travelled(sec, dur, run, out float v);
            At(p, rev, half + d, out pose.Pos, out pose.DirE, out pose.DirN);
            pose.Docked = false; pose.SpeedMs = v; pose.Quay = (byte)to;
        }

        /// <summary>Distance run after <paramref name="sec"/> of <paramref name="dur"/> over <paramref name="run"/> metres: slow
        /// (<see cref="PortSpeedMs"/>) through the harbour reach at each end, an even speed between; even all the way if the
        /// crossing is too short for that.</summary>
        public static double Travelled(double sec, double dur, double run, out float speed)
        {
            double r = Math.Min(PortReachM, run / 4), tr = r / PortSpeedMs;
            double vm = (run - 2 * r) / Math.Max(dur - 2 * tr, 1);
            if (dur <= 2 * tr || vm < PortSpeedMs)
            {
                speed = (float)(run / Math.Max(dur, 1));
                return Math.Max(0, Math.Min(run, run * sec / Math.Max(dur, 1)));
            }
            sec = Math.Max(0, Math.Min(dur, sec));
            if (sec < tr) { speed = PortSpeedMs; return sec * PortSpeedMs; }
            if (sec > dur - tr) { speed = PortSpeedMs; return run - (dur - sec) * PortSpeedMs; }
            speed = (float)vm;
            return r + (sec - tr) * vm;
        }

        /// <summary>The lane at <paramref name="s"/> metres along the path in the direction of travel: the path point moved to
        /// starboard, and the heading.</summary>
        static void At(SeaPath p, bool rev, double s, out Utm33 pos, out float dirE, out float dirN)
        {
            double len = p.Length;
            s = Math.Max(0, Math.Min(len, s));
            double sp = rev ? len - s : s;
            int i = 1;
            while (i < p.S.Length - 1 && p.S[i] < sp) i++;
            double seg = p.S[i] - p.S[i - 1], u = seg > 0 ? (sp - p.S[i - 1]) / seg : 0;
            var a = p.P[i - 1]; var b = p.P[i];
            double e = a.E + (b.E - a.E) * u, n = a.N + (b.N - a.N) * u;
            double de = (b.E - a.E) / Math.Max(seg, 1e-6), dn = (b.N - a.N) / Math.Max(seg, 1e-6);
            if (rev) { de = -de; dn = -dn; }
            float clear = (float)(p.Clear[i - 1] + (p.Clear[i] - p.Clear[i - 1]) * u);
            double ends = Math.Min(s, len - s);
            double off = (clear >= 399f ? LaneOffsetM : Math.Min(LaneOffsetM, LaneShare * clear)) * Math.Min(1.0, ends / TaperM);
            pos = new Utm33(e + dn * off, n - de * off);   // starboard = (dn, -de)
            dirE = (float)de; dirN = (float)dn;
        }

        /// <summary>The ships within <paramref name="radiusM"/> of <paramref name="at"/>, nearest first, at most <c>into.Length</c>.</summary>
        public static int Near(double t, Utm33 at, float radiusM, ShipPose[] into)
        {
            int n = 0;
            for (int i = 0; i < Ships.Length; i++)
            {
                var p = Pose(i, t);
                double de = p.Pos.E - at.E, dn = p.Pos.N - at.N;
                p.DistM = (float)Math.Sqrt(de * de + dn * dn);
                if (p.DistM > radiusM) continue;
                int cap = into.Length;
                if (n == cap && p.DistM >= into[cap - 1].DistM) continue;
                int k = n < cap ? n : cap - 1;
                while (k > 0 && into[k - 1].DistM > p.DistM) { into[k] = into[k - 1]; k--; }
                into[k] = p;
                if (n < cap) n++;
            }
            return n;
        }

        /// <summary>Departures of a ship from its calls in one cycle (for tests and the debug line): quay and local minute.</summary>
        public static int CallCount(int ship) => Ships[ship].Calls.Length;
        public static void CallAt(int ship, int i, out Q quay, out int arrMin, out int depMin, out int periodDays, out int phaseDays)
        {
            var s = Ships[ship]; var c = s.Calls[i];
            quay = c.Quay; arrMin = c.Arr; depMin = c.Dep; periodDays = s.PeriodDays; phaseDays = s.PhaseDays;
        }

        /// <summary>Seconds (UTC epoch) of an Oslo wall-clock minute counted from the cycles' epoch.</summary>
        public static double SecondsOfLocal(double localMinutes)
            => AirTraffic.Seconds(OsloTime.ToUtc(Epoch.AddMinutes(localMinutes)));
    }
}
