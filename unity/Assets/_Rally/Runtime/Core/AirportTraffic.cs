using System;
using System.Globalization;
using UnityEngine;

namespace Rally.Core
{
    /// <summary>A landing or a take-off at one of <see cref="AirportTraffic"/>'s airports.</summary>
    public enum MoveKind : byte { Arrival, Departure }

    /// <summary>
    /// One take-off or landing of a generated flight (tasks/plan_20261221_airport_traffic.md). <see cref="T"/>: the moment it
    /// crosses <see cref="AirportTraffic.EdgeM"/> from the airport (seconds since the Unix epoch, UTC), so it joins its
    /// en-route part without a jump.
    /// <see cref="BearingDeg"/>: grid bearing from the airport towards the other end. <see cref="Scale"/>: size against a
    /// narrow-body (wide-body 1.75, regional 0.8).
    /// </summary>
    public struct Movement
    {
        public byte Airport;
        public MoveKind Kind;
        public double T;
        public float BearingDeg;
        public float Scale;
        public uint Seed;
        public float DistM;
    }

    /// <summary>
    /// Take-offs and landings at the big Norwegian airports (tasks/plan_20261221_airport_traffic.md): a checked runway table
    /// (OSM aeroway=runway end points, 2026-12-21), the active runway (into the wind, else a fixed preference; Gardermoen lands
    /// on the right runway and takes off from the left, opposite directions at night), the path of a landing (entry 60 km out
    /// → final approach fix 18 km out on the 3° glide → touchdown → roll) and of a take-off (lined up → roll → 8 % climb on the
    /// runway heading → towards the destination), timed by the generated timetable of <see cref="AirTraffic"/>. Pure; <see cref="Pose"/> does not allocate.
    /// </summary>
    public static class AirportTraffic
    {
        /// <summary>How far out a movement starts (arrival) or ends (departure); generated flights are not drawn inside it.</summary>
        public const float EdgeM = 60000f;
        /// <summary>Height (m above sea level) at <see cref="EdgeM"/>: the generated climb line there (AirTraffic.FieldM + ClimbPerM × 60 km).</summary>
        public const float EdgeAltM = AirTraffic.FieldM + AirTraffic.ClimbPerM * EdgeM;
        /// <summary>The camera nearer than this to an airport: its movements are drawn.</summary>
        public const float NearM = 40000f;
        /// <summary>Movements drawn at most (the nearest), before the quality ladder (<see cref="MaxNear"/>).</summary>
        public const int MaxMovements = 3;
        /// <summary>Glide slope tangent (3°), final approach fix distance before touchdown, touchdown past the threshold.</summary>
        public const float GlideTan = 0.0524f, FafM = 18000f, TouchdownM = 400f;
        /// <summary>Approach speed at touchdown, lift-off speed (m/s).</summary>
        public const float TouchdownMs = 70f, LiftoffMs = 80f;
        /// <summary>Lined up on the threshold before the roll (s); take-off roll length; climb gradient on the runway heading and its length.</summary>
        public const float LineUpS = 40f, RollM = 1500f, ClimbGrad = 0.08f, ClimbOutM = 10000f;
        /// <summary>Wind along the runway (m/s) above which the runway is chosen into the wind; calmer: the airport's preference.</summary>
        public const float WindPickMs = 2.5f;

        readonly struct Ap
        {
            public readonly string Iata, Icao;
            public readonly double Lat, Lon;   // reference point (as AirTraffic's places)
            public readonly int Place;          // AirTraffic place index
            public readonly float ElevM;        // aerodrome elevation (AIP), the fallback for the runway's ground
            public readonly int PrefFlow;       // calm wind: 0 = the first designator's direction, 1 = the reverse
            public readonly int Rwy0, Rwy1;     // runway indices (Rwy1 = Rwy0 unless two)
            public Ap(string iata, string icao, double lat, double lon, int place, float elevM, int pref, int r0, int r1)
            { Iata = iata; Icao = icao; Lat = lat; Lon = lon; Place = place; ElevM = elevM; PrefFlow = pref; Rwy0 = r0; Rwy1 = r1; }
        }

        readonly struct Rw
        {
            public readonly string Name;
            public readonly int Airport;
            public readonly double LatA, LonA, LatB, LonB;   // the two ends (either order: the first designator's threshold is found from the heading)
            public Rw(string name, int ap, double la, double oa, double lb, double ob) { Name = name; Airport = ap; LatA = la; LonA = oa; LatB = lb; LonB = ob; }
        }

        // Aerodrome reference points as in AirTraffic (where shared); elevations from the AIP (ft → m, rounded).
        static readonly Ap[] Airports =
        {
            new Ap("OSL", "ENGM", 60.1939, 11.1004, 0, 208f, 1, 0, 1),
            new Ap("BGO", "ENBR", 60.2934, 5.2181, 1, 52f, 0, 2, 2),
            new Ap("TRD", "ENVA", 63.4578, 10.9240, 2, 17f, 0, 3, 3),
            new Ap("SVG", "ENZV", 58.8767, 5.6378, 3, 9f, 0, 4, 4),
            new Ap("TOS", "ENTC", 69.6833, 18.9189, 4, 9f, 0, 5, 5),
            new Ap("BOO", "ENBO", 67.2692, 14.3653, 5, 13f, 0, 6, 6),
            new Ap("KRS", "ENCN", 58.2042, 8.0854, 14, 17f, 1, 7, 7),
            new Ap("AES", "ENAL", 62.5625, 6.1197, 15, 21f, 1, 8, 8),
        };

        // Runway end points: OSM aeroway=runway ways (overpass.openstreetmap.fr, 2026-12-21), the whole length incl. the end
        // pieces where OSM splits them (lengths within ~1 % of the AIP's), Stavanger's main 18/36 only (10/28 left out).
        static readonly Rw[] Runways =
        {
            new Rw("01L/19R", 0, 60.18501, 11.07373, 60.21605, 11.09165),
            new Rw("01R/19L", 0, 60.20121, 11.12248, 60.17576, 11.10778),
            new Rw("17/35", 1, 60.30662, 5.21369, 60.28016, 5.22259),
            new Rw("09/27", 2, 63.45755, 10.94654, 63.45766, 10.88653),
            new Rw("18/36", 3, 58.87077, 5.63805, 58.89315, 5.63730),
            new Rw("18/36", 4, 69.69376, 18.92591, 69.67237, 18.91162),
            new Rw("07/25", 5, 67.26660, 14.33408, 67.27189, 14.39740),
            new Rw("03/21", 6, 58.19671, 8.07541, 58.21168, 8.09527),
            new Rw("06/24", 7, 62.55593, 6.08984, 62.56481, 6.13049),
        };

        public static int AirportCount => Airports.Length;
        public static string Iata(int ap) => Airports[ap].Iata;
        public static int Place(int ap) => Airports[ap].Place;
        /// <summary>The aerodrome elevation (AIP), m above sea level.</summary>
        public static float FieldElevM(int ap) => Airports[ap].ElevM;
        public static int RunwayCount => Runways.Length;
        public static int RunwayAirport(int rw) => Runways[rw].Airport;

        // Derived once: each runway's first-designator threshold (Thr1), the other end (Thr2), length, unit direction Thr1 → Thr2.
        static Utm33[] thr1, thr2, arp;
        static double[] rwLen;
        static float[] elev1, elev2;

        static void Init()
        {
            if (thr1 != null) return;
            int n = Runways.Length;
            var t1 = new Utm33[n]; var t2 = new Utm33[n]; var len = new double[n]; var e1 = new float[n]; var e2 = new float[n];
            for (int i = 0; i < n; i++)
            {
                var r = Runways[i];
                var a = Proj.ToUtm(new LatLon(r.LatA, r.LonA)); var b = Proj.ToUtm(new LatLon(r.LatB, r.LonB));
                // The first designator (e.g. 01 of 01L/19R) is flown towards its magnetic heading ×10: its threshold is the end the
                // other end lies ahead of (within 90°; declination of a few degrees does not matter here).
                int des = int.Parse(r.Name.Substring(0, 2), CultureInfo.InvariantCulture);
                double brg = Math.Atan2(b.E - a.E, b.N - a.N) * 180 / Math.PI;
                double diff = Math.Abs(Mathf.DeltaAngle((float)brg, des * 10f));
                if (diff <= 90) { t1[i] = a; t2[i] = b; } else { t1[i] = b; t2[i] = a; }
                len[i] = Math.Sqrt((b.E - a.E) * (b.E - a.E) + (b.N - a.N) * (b.N - a.N));
                e1[i] = e2[i] = Airports[r.Airport].ElevM;
            }
            var ar = new Utm33[Airports.Length];
            for (int i = 0; i < ar.Length; i++) ar[i] = Proj.ToUtm(new LatLon(Airports[i].Lat, Airports[i].Lon));
            arp = ar; rwLen = len; elev1 = e1; elev2 = e2; thr2 = t2; thr1 = t1;
        }

        public static Utm33 Reference(int ap) { Init(); return arp[ap]; }

        /// <summary>A runway's two thresholds: the first designator's (e.g. 01L) and the other (19R).</summary>
        public static void RunwayEnds(int rw, out Utm33 first, out Utm33 second) { Init(); first = thr1[rw]; second = thr2[rw]; }

        /// <summary>The ground at a runway's two ends (m above sea level, as drawn: the view samples it); NaN keeps the AIP elevation.</summary>
        public static void SetGround(int rw, float atFirst, float atSecond)
        {
            Init();
            if (!float.IsNaN(atFirst) && atFirst > -50f) elev1[rw] = atFirst;
            if (!float.IsNaN(atSecond) && atSecond > -50f) elev2[rw] = atSecond;
        }

        /// <summary>The airport (index) whose reference point is nearest <paramref name="at"/> within <paramref name="radiusM"/>, else -1.</summary>
        public static int Nearest(Utm33 at, float radiusM)
        {
            Init();
            int best = -1; double bd = radiusM;
            for (int i = 0; i < arp.Length; i++)
            {
                double d = Dist(at, arp[i]);
                if (d < bd) { bd = d; best = i; }
            }
            return best;
        }

        /// <summary>
        /// The flow (0: towards the first designator, e.g. 01/17/09; 1: the reverse) for a movement: into the wind when it blows
        /// more than <see cref="WindPickMs"/> along the runway, else the airport's preference; Gardermoen in the quiet hours
        /// (22–05:30 local) lands 19R and takes off 01L when the wind allows (the airport's noise rules).
        /// </summary>
        public static int Flow(int ap, MoveKind kind, float windFromDeg, float windMs, double t)
        {
            Init();
            int rw = Airports[ap].Rwy0;
            float hdg = Mathf.Atan2((float)(thr2[rw].E - thr1[rw].E), (float)(thr2[rw].N - thr1[rw].N)) * Mathf.Rad2Deg;
            if (!float.IsNaN(windMs) && !float.IsNaN(windFromDeg))
            {
                float head = windMs * Mathf.Cos(Mathf.DeltaAngle(windFromDeg, hdg) * Mathf.Deg2Rad);
                if (Mathf.Abs(head) > WindPickMs) return head > 0 ? 0 : 1;
            }
            if (Airports[ap].Iata == "OSL")
            {
                var local = OsloTime.ToLocal(new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddSeconds(t));
                double h = local.Hour + local.Minute / 60.0;
                if (h >= 22 || h < 5.5) return kind == MoveKind.Arrival ? 1 : 0;
            }
            return Airports[ap].PrefFlow;
        }

        /// <summary>The runway a movement uses in a flow: Gardermoen lands on the right one (01R / 19R) and takes off from the left (01L / 19L).</summary>
        public static int RunwayFor(int ap, MoveKind kind, int flow)
        {
            var a = Airports[ap];
            if (a.Rwy0 == a.Rwy1) return a.Rwy0;
            // OSL: Rwy0 = 01L/19R, Rwy1 = 01R/19L. Land 01R (flow 0) or 19R (flow 1); take off 01L (flow 0) or 19L (flow 1).
            bool left = (kind == MoveKind.Departure) == (flow == 0);
            return left ? a.Rwy0 : a.Rwy1;
        }

        /// <summary>"19R" / "01L": the designator in use for a runway and flow.</summary>
        public static string Designator(int rw, int flow)
        {
            var parts = Runways[rw].Name.Split('/');
            return flow == 0 ? parts[0] : parts[1];
        }

        // ---- the path -------------------------------------------------------------------------------------------------

        struct Wp { public double E, N; public float Alt, V, HoldS; public bool Ground; }
        static readonly Wp[] wps = new Wp[6];

        /// <summary>
        /// Fills <see cref="wps"/> for a movement: returns the number of points and the index of the runway moment (touchdown or
        /// lift-off) in <paramref name="anchor"/>. Arrival: entry (60 km out towards the origin) → final approach fix → touchdown →
        /// end of the roll → taxi speed. Departure: threshold (lined up) → roll → lift-off → 10 km climb on the runway heading →
        /// 60 km out towards the destination.
        /// </summary>
        static int Build(in Movement m, int flow, out int anchor)
        {
            Init();
            int rw = RunwayFor(m.Airport, m.Kind, flow);
            var from = flow == 0 ? thr1[rw] : thr2[rw];
            var to = flow == 0 ? thr2[rw] : thr1[rw];
            float eFrom = flow == 0 ? elev1[rw] : elev2[rw], eTo = flow == 0 ? elev2[rw] : elev1[rw];
            double len = rwLen[rw];
            double ue = (to.E - from.E) / len, un = (to.N - from.N) / len;
            float b = m.BearingDeg * Mathf.Deg2Rad;
            var a = arp[m.Airport];
            double edgeE = a.E + Math.Sin(b) * EdgeM, edgeN = a.N + Math.Cos(b) * EdgeM;
            float ElevAt(double s) => eFrom + (eTo - eFrom) * (float)Math.Max(0, Math.Min(1, s / len));
            Wp P(double s, float alt, float v, bool ground) => new Wp { E = from.E + ue * s, N = from.N + un * s, Alt = alt, V = v, Ground = ground };
            if (m.Kind == MoveKind.Arrival)
            {
                double td = TouchdownM;
                double roll = Math.Min(RollM, len - td - 300), taxi = Math.Min(260, len - td - roll);
                float tdElev = ElevAt(td);
                wps[0] = new Wp { E = edgeE, N = edgeN, Alt = Mathf.Max(EdgeAltM, tdElev + FafM * GlideTan), V = 150f };
                wps[1] = P(td - FafM, tdElev + FafM * GlideTan, 80f, false);
                wps[2] = P(td, tdElev, TouchdownMs, true);
                wps[3] = P(td + roll, ElevAt(td + roll), 15f, true);
                wps[4] = P(td + roll + taxi, ElevAt(td + roll + taxi), 6f, true);
                anchor = 2;
                return 5;
            }
            double rl = Math.Min(RollM, len - 300);
            float e0 = ElevAt(0), eL = ElevAt(rl);
            wps[0] = P(0, e0, 0f, true);
            wps[1] = P(0, e0, 0f, true); wps[1].HoldS = LineUpS;
            wps[2] = P(rl, eL, LiftoffMs, true);
            wps[3] = P(rl + ClimbOutM, eL + ClimbOutM * ClimbGrad, 110f, false);
            wps[4] = new Wp { E = edgeE, N = edgeN, Alt = Mathf.Max(EdgeAltM, wps[3].Alt), V = 200f };
            anchor = 2;
            return 5;
        }

        static double SegLen(int i) { double de = wps[i + 1].E - wps[i].E, dn = wps[i + 1].N - wps[i].N; return Math.Sqrt(de * de + dn * dn); }
        /// <summary>Seconds from point i to i+1: a hold, or constant acceleration between the two speeds.</summary>
        static double SegTime(int i) { if (wps[i + 1].HoldS > 0) return wps[i + 1].HoldS; double l = SegLen(i); float v = wps[i].V + wps[i + 1].V; return v > 0 ? 2 * l / v : 0; }

        /// <summary>The runway moment of a movement (touchdown / lift-off) in a flow, from its edge time.</summary>
        public static double RunwayTime(in Movement m, int flow)
        {
            int n = Build(m, flow, out int anchor);
            double inner = 0;
            if (m.Kind == MoveKind.Arrival) { for (int i = 0; i < anchor; i++) inner += SegTime(i); return m.T + inner; }
            for (int i = anchor; i < n - 1; i++) inner += SegTime(i);
            return m.T - inner;
        }

        /// <summary>When a movement's path starts and ends (s since the epoch) in a flow.</summary>
        public static void Span(in Movement m, int flow, out double start, out double end)
        {
            double tr = RunwayTime(m, flow);
            int n = Build(m, flow, out int anchor);
            start = tr; end = tr;
            for (int i = 0; i < anchor; i++) start -= SegTime(i);
            for (int i = anchor; i < n - 1; i++) end += SegTime(i);
        }

        /// <summary>
        /// Where a movement is at <paramref name="t"/>: position, height (m above sea level; on the ground the runway's ground,
        /// the caller may put the plane on the drawn ground instead), direction of travel, pitch (nose up, degrees) and whether
        /// it is on the ground. False outside its path (before the entry / lining up, after the roll / past the edge).
        /// </summary>
        public static bool Pose(in Movement m, int flow, double t, out Utm33 pos, out float altM, out float dirE, out float dirN, out float pitchDeg, out bool onGround)
        {
            double tr = RunwayTime(m, flow);
            int n = Build(m, flow, out int anchor);
            double t0 = tr;
            for (int i = 0; i < anchor; i++) t0 -= SegTime(i);
            pos = new Utm33(wps[0].E, wps[0].N); altM = wps[0].Alt; dirE = 0; dirN = 1; pitchDeg = 0; onGround = wps[0].Ground;
            if (t < t0) return false;
            double tt = t0;
            for (int i = 0; i < n - 1; i++)
            {
                double dur = SegTime(i), l = SegLen(i);
                var p = wps[i]; var q = wps[i + 1];
                if (l > 1e-3) { dirE = (float)((q.E - p.E) / l); dirN = (float)((q.N - p.N) / l); }
                else if (i + 2 < n) { double l2 = SegLen(i + 1); dirE = (float)((wps[i + 2].E - q.E) / l2); dirN = (float)((wps[i + 2].N - q.N) / l2); }
                if (t < tt + dur || i == n - 2)
                {
                    double dt = Math.Min(t - tt, dur);
                    if (t - tt > dur) return false;   // past the end
                    double s = q.HoldS > 0 || dur <= 0 ? 0 : p.V * dt + 0.5 * (q.V - p.V) / dur * dt * dt;
                    double u = l > 1e-3 ? Math.Min(1, s / l) : 0;
                    pos = new Utm33(p.E + (q.E - p.E) * u, p.N + (q.N - p.N) * u);
                    altM = p.Alt + (q.Alt - p.Alt) * (float)u;
                    onGround = p.Ground && q.Ground;
                    pitchDeg = onGround ? 0f : Mathf.Clamp(Mathf.Atan2(q.Alt - p.Alt, (float)Math.Max(l, 1)) * Mathf.Rad2Deg + 5f, -2f, 14f);
                    return true;
                }
                tt += dur;
            }
            return false;
        }

        // ---- the movements in use --------------------------------------------------------------------------------------

        /// <summary>
        /// The movements of an airport under way at <paramref name="t"/>, nearest to
        /// <paramref name="eye"/> first, at most <paramref name="cap"/>, in the flows of <paramref name="flowArr"/> (landings) and
        /// <paramref name="flowDep"/> (take-offs). Returns how many it wrote.
        /// </summary>
        public static int Active(int ap, Movement[] source, int sourceCount, double t, Utm33 eye, int flowArr, int flowDep, Movement[] into, int cap)
        {
            int n = 0;
            cap = Math.Min(cap, into.Length);
            if (cap <= 0) return 0;
            for (int i = 0; i < sourceCount; i++)
            {
                var m = source[i];
                if (m.Airport != ap) continue;
                int flow = m.Kind == MoveKind.Arrival ? flowArr : flowDep;
                if (!Pose(m, flow, t, out var p, out _, out _, out _, out _, out _)) continue;
                m.DistM = (float)Dist(p, eye);
                if (n == cap && m.DistM >= into[cap - 1].DistM) continue;
                int k = n < cap ? n : cap - 1;
                while (k > 0 && into[k - 1].DistM > m.DistM) { into[k] = into[k - 1]; k--; }
                into[k] = m;
                if (n < cap) n++;
            }
            return n;
        }

        /// <summary>Near movements drawn on a quality step: 3, 2 once dense vegetation is off, 1 with shadows off.</summary>
        public static int MaxNear(int qualityStep)
            => !QualityLadder.IsOn(QualityFeature.Shadows, qualityStep) ? 1 : !QualityLadder.IsOn(QualityFeature.Vegetation, qualityStep) ? 2 : MaxMovements;

        static double Dist(Utm33 a, Utm33 b) { double de = a.E - b.E, dn = a.N - b.N; return Math.Sqrt(de * de + dn * dn); }

        /// <summary>The grid bearing from an airport to an <see cref="AirTraffic"/> place (generated flights).</summary>
        public static float BearingTo(int ap, Utm33 other)
        {
            Init();
            var a = arp[ap];
            return Mathf.Repeat(Mathf.Atan2((float)(other.E - a.E), (float)(other.N - a.N)) * Mathf.Rad2Deg, 360f);
        }

        /// <summary>The airport index of an AirTraffic place, -1 if none.</summary>
        public static int OfPlace(int place)
        {
            for (int i = 0; i < Airports.Length; i++) if (Airports[i].Place == place) return i;
            return -1;
        }
    }
}
