using System;
using System.Collections.Generic;
using Rally.Core;
using Unity.Mathematics;

namespace Rally.World
{
    /// <summary>One run of a train along its tracks without turning round: the links in order and where it stops.</summary>
    public sealed class TrainLeg
    {
        /// <summary>The states (<see cref="RailLines"/>: link * 2 + direction) and the metres from the leg's start at which each begins (one more: the leg's length).</summary>
        public int[] State; public float[] At;
        /// <summary>The pattern's stops <see cref="First"/> .. <see cref="First"/> + StopS.Length - 1, metres along the leg; past the ends for a station abroad.</summary>
        public int First; public float[] StopS;
        public float Length => At[At.Length - 1];
    }

    /// <summary>Trains that call at the same stations with the same minutes between them.</summary>
    public sealed class TrainPattern
    {
        public int Index, Line;
        /// <summary>Stations in order (<see cref="TrainTable.Stations"/>) and the minutes after the start at which a train is there; the first and last may be abroad.</summary>
        public int[] Station; public float[] Arrive, Leave;
        public bool FromAbroad, ToAbroad;
        /// <summary>Start minutes after the local midnight and the days (1 weekdays, 2 Saturday, 4 Sunday).</summary>
        public int[] Start; public byte[] Days;
        /// <summary>Minutes each start is moved so that no two trains are in one place.</summary>
        public float[] Moved;
        /// <summary>Per start where it waits for a train that comes the other way, in order; null: nowhere.</summary>
        public TrainWait[][] Waits;
        /// <summary>Per start the minutes its first track is free before it leaves, and its last one after it came in.</summary>
        public (int before, int after)[] Free;
        /// <summary>None when the train never enters the country.</summary>
        public TrainLeg[] Legs = Array.Empty<TrainLeg>();
        /// <summary>As the timetable has it: all stations, minutes from the one before, minutes standing.</summary>
        public int[] RawStation, Run, Dwell;
        /// <summary>Per station of <see cref="Station"/> the platform track (station * 64 + its number there); 0 abroad.</summary>
        public long[] Place = Array.Empty<long>();
    }

    /// <summary>A wait for another train: at a stop (index into <see cref="TrainPattern.Station"/>), or <see cref="Metres"/> past it in a passing loop, and how many minutes.</summary>
    public struct TrainWait { public int Stop; public float Metres, Minutes; }

    /// <summary>Where a train is: on which leg, how far its middle is along it, how fast (m/s), and the stop it stands at or runs to.</summary>
    public struct TrainPose { public int Leg; public double S; public float V; public bool Stands; public int Stop; }

    /// <summary>
    /// The passenger trains of an ordinary week (bake/bake_trains.py: Entur, NLOD): 342 stations, 33 lines, 321 patterns, about 1,460 trains on a weekday. A train starts and
    /// brakes with <see cref="Accel"/> and runs evenly in between, so that it keeps the timetable's minutes; a stop is at least <see cref="MinDwell"/>. Everything
    /// follows from the clock: every client of a friends' room sees the same trains. Pure.
    /// </summary>
    public sealed class TrainTable
    {
        /// <summary>m/s²; m/s (210 km/h, 160 between stations under 9 km apart); minutes.</summary>
        public const float Accel = 0.9f, MaxSpeed = 58f, NearSpeed = 45f, MinDwell = 0.42f;
        public struct Station { public string Name; public double Lat, Lon; }
        public struct LineInfo { public string Code, Name, Operator; }

        public readonly Station[] Stations;
        public readonly LineInfo[] Lines;
        public readonly TrainPattern[] Patterns;

        public TrainTable(byte[] bytes)
        {
            var r = new RailLines.Reader(bytes, "GTTT");
            Stations = new Station[r.U()]; int la = 0, lo = 0;
            for (int i = 0; i < Stations.Length; i++) { var n = r.Text(); la += r.Z(); lo += r.Z(); Stations[i] = new Station { Name = n, Lat = la * 1e-4, Lon = lo * 1e-4 }; }
            Lines = new LineInfo[r.U()];
            for (int i = 0; i < Lines.Length; i++) Lines[i] = new LineInfo { Code = r.Text(), Name = r.Text(), Operator = r.Text() };
            Patterns = new TrainPattern[r.U()];
            for (int i = 0; i < Patterns.Length; i++)
            {
                var p = new TrainPattern { Index = i, Line = r.U() }; int n = r.U();
                p.RawStation = new int[n]; p.Run = new int[n]; p.Dwell = new int[n]; p.RawStation[0] = r.U();
                for (int k = 1; k < n; k++) { p.RawStation[k] = r.U(); p.Run[k] = r.U(); p.Dwell[k] = r.U(); }
                p.Start = new int[r.U()]; p.Days = new byte[p.Start.Length]; p.Moved = new float[p.Start.Length]; p.Waits = new TrainWait[p.Start.Length][]; p.Free = new (int, int)[p.Start.Length]; int t = 0;
                for (int k = 0; k < p.Start.Length; k++) { t += r.U(); p.Start[k] = t; p.Days[k] = (byte)r.U(); }
                Patterns[i] = p;
            }
            if (r.I != bytes.Length) throw new FormatException("GTTT length");
        }

        /// <summary>The patterns' ways over the tracks (the last part of the lines' file).</summary>
        internal void ReadWays(RailLines rail, RailLines.Reader r)
        {
            var w = new List<int>(); var first = new List<int>(); var back = new List<int>(); var stopS = new List<float>(); var legs = new List<TrainLeg>();
            void Walk(int links, List<int> to)
            {
                for (int k = 0; k < links; k++) { int s = to[to.Count - 1]; to.Add(rail.WayOn(s, rail.WaysOn(s) > 1 ? r.U() : 0)); }
            }
            float Len(int state) => rail.Links[state >> 1].Length;
            foreach (var p in Patterns)
            {
                int n = r.U(); if (n == 0) continue;
                int x0 = r.U(), tail0 = r.U(), out0 = r.U(), tail1 = r.U(), out1 = r.U();
                p.FromAbroad = out0 > 0; p.ToAbroad = out1 > 0;
                int s0 = x0 - (out0 > 0 ? 1 : 0), stops = n + (out0 > 0 ? 1 : 0) + (out1 > 0 ? 1 : 0);
                p.Station = new int[stops]; Array.Copy(p.RawStation, s0, p.Station, 0, stops);
                legs.Clear(); w.Clear(); stopS.Clear();
                // the first tail runs outwards from the first stop: turned round it is the way in
                int here = p.RawStation[x0], at = r.U();
                p.Place = new long[stops]; int nth = out0 > 0 ? 1 : 0; p.Place[nth] = Place(rail, here, at >> 1, out int link, out float pm);
                back.Clear(); back.Add(link * 2 + (1 - (at & 1))); Walk(tail0, back);
                for (int k = back.Count - 1; k >= 0; k--) w.Add(back[k] ^ 1);
                float before = 0; for (int k = 0; k + 1 < w.Count; k++) before += Len(w[k]);   // where the link of the stop begins
                float stop = before + ((at & 1) != 0 ? pm : Len(w[w.Count - 1]) - pm);
                int firstStop = 0;
                if (out0 > 0) stopS.Add(-(out0 - 1));
                stopS.Add(stop);
                void End()
                {
                    var leg = new TrainLeg { State = w.ToArray(), At = new float[w.Count + 1], First = firstStop, StopS = stopS.ToArray() };
                    for (int k = 0; k < w.Count; k++) leg.At[k + 1] = leg.At[k] + Len(w[k]);
                    legs.Add(leg);
                }
                for (int k = 1; k < n; k++)
                {
                    here = p.RawStation[x0 + k]; at = r.U(); int turn = r.U(), links = r.U(), from = w.Count;
                    Walk(links, w);
                    for (int j = from; j < w.Count; j++) before += Len(w[j - 1]);
                    p.Place[nth + k] = Place(rail, here, at >> 1, out link, out pm);
                    if (link != w[w.Count - 1] >> 1 || (at & 1) != (w[w.Count - 1] & 1)) throw new FormatException("train way " + p.Index);
                    stop = before + ((at & 1) != 0 ? pm : Len(w[w.Count - 1]) - pm);
                    stopS.Add(stop);
                    if (turn == 0) continue;
                    int t0 = r.U(); Walk(t0, w); End();
                    firstStop += stopS.Count - 1; stopS.Clear(); w.Clear();
                    int t1 = r.U(); back.Clear(); back.Add(link * 2 + (at & 1)); Walk(t1, back);
                    for (int j = back.Count - 1; j >= 0; j--) w.Add(back[j] ^ 1);
                    before = 0; for (int j = 0; j + 1 < w.Count; j++) before += Len(w[j]);
                    stopS.Add(before + ((at & 1) == 0 ? pm : Len(w[w.Count - 1]) - pm));
                }
                Walk(tail1, w);
                if (out1 > 0) { float all = 0; foreach (int s in w) all += Len(s); stopS.Add(all + out1 - 1); }
                End();
                p.Legs = legs.ToArray();
                Times(p, s0);
            }
            // the timetable's whole minutes put trains inside each other on a busy line: moved apart, or held at a station before a single track (bake_rail_lines.dispatch)
            foreach (var p in Patterns) if (p.Legs.Length > 0) for (int k = 0; k < p.Moved.Length; k++)
                    {
                        p.Moved[k] = r.Z() * 0.5f; int m = r.U(); if (m > 0) p.Waits[k] = new TrainWait[m];
                        for (int j = 0; j < m; j++) p.Waits[k][j] = new TrainWait { Stop = r.U() + (p.FromAbroad ? 1 : 0), Metres = r.U() * 10f, Minutes = r.U() * 0.5f };
                        p.Free[k] = (r.U(), r.U());
                    }
        }

        static long Place(RailLines rail, int station, int k, out int link, out float s) { (link, s) = rail.Places[station][k]; return station * 64L + k; }

        /// <summary>The seconds a start from standing, a run and a stop need over a distance (m).</summary>
        public static float MinSeconds(float metres) { float v = metres < 9000f ? NearSpeed : MaxSpeed; return metres >= v * v / Accel ? metres / v + v / Accel : 2f * math.sqrt(math.max(0f, metres) / Accel); }

        /// <summary>When the train is where: the timetable's whole minutes, a little later where nobody could run that fast or a stop has no time.</summary>
        void Times(TrainPattern p, int s0)
        {
            int n = p.Station.Length; p.Arrive = new float[n]; p.Leave = new float[n];
            float t = 0; for (int k = 1; k <= s0; k++) t += p.Run[k] + p.Dwell[k];
            p.Arrive[0] = p.Leave[0] = t;
            for (int k = 1; k < n; k++)
            {
                t += p.Run[s0 + k]; float arrive = t; t += p.Dwell[s0 + k]; float leave = t; bool last = k == n - 1;
                float can = p.Leave[k - 1] + MinSeconds(Metres(p, k)) / 60f;
                p.Arrive[k] = math.max(last ? arrive : math.min(arrive, leave - MinDwell), can);
                p.Leave[k] = last ? p.Arrive[k] : math.max(leave, p.Arrive[k] + MinDwell);
            }
        }

        /// <summary>The metres from stop k - 1 to stop k.</summary>
        public static float Metres(TrainPattern p, int k) { int l = LegOf(p, k); var leg = p.Legs[l]; return leg.StopS[k - leg.First] - leg.StopS[k - 1 - leg.First]; }

        /// <summary>The leg on which the train runs to stop k (at 0: the first).</summary>
        static int LegOf(TrainPattern p, int k) { int l = 0; while (l + 1 < p.Legs.Length && k > p.Legs[l + 1].First) l++; return l; }

        /// <summary>Where the middle of a train <paramref name="half"/> m long to each end is, <paramref name="t"/> minutes after its start (before: at its first station, after: at its last).</summary>
        public static TrainPose Pose(TrainPattern p, double t, float half) => Pose(p, p.Arrive, p.Leave, null, t, half);

        /// <summary>As <see cref="Pose(TrainPattern, double, float)"/> with a train's own times (<see cref="Work"/>).</summary>
        internal static TrainPose Pose(TrainPattern p, float[] arrive, float[] leave, LoopStop[] loops, double t, float half)
        {
            int n = p.Station.Length, k = 1;
            if (t <= leave[0]) return Standing(p, 0, 0, half);
            if (t >= arrive[n - 1]) return Standing(p, n - 1, p.Legs.Length - 1, half);
            int lo = 0, hi = n - 1; while (hi - lo > 1) { int m = (lo + hi) >> 1; if (leave[m] <= t) lo = m; else hi = m; }
            k = lo + 1;   // left stop lo, not yet left stop k
            int l = LegOf(p, k);
            if (t >= arrive[k]) return Standing(p, k, t > (arrive[k] + leave[k]) * 0.5f ? LegOf(p, math.min(n - 1, k + 1)) : l, half);
            var leg = p.Legs[l];
            float a = Fit(p, leg, k - 1, half), b = Fit(p, leg, k, half), D = b - a, T = (arrive[k] - leave[k - 1]) * 60f, x = (float)((t - leave[k - 1]) * 60);
            if (loops != null) foreach (var w in loops) if (w.From == lo) return Held(p, k, w, T / 60f, x / 60f, half);
            Run(D, T, x, out float s, out float v);
            return new TrainPose { Leg = l, S = (double)a + s, V = v, Stop = k };
        }

        /// <summary>The minutes to a stop <paramref name="x"/> metres into a run of D metres in T minutes, and from it on (bake_rail_lines.halves has the same).</summary>
        static (float one, float two) Halves(float D, float T, float x) => (math.max(MinSeconds(x) / 60f, T * x / D + 0.15f), math.max(MinSeconds(D - x) / 60f, T * (D - x) / D + 0.15f));

        /// <summary>A stop in a passing loop on the way from stop <see cref="From"/>: metres on from it, the minutes to it and from it to the next stop.</summary>
        internal struct LoopStop { public int From; public float Metres, One, Two; }

        /// <summary>A train's own times where it waits for others: later at each station it waits at, as fast as it can (8 % and 6 s under its best) until it is on time again
        /// (bake_rail_lines.timeline has the same).</summary>
        internal static (float[] arrive, float[] leave, LoopStop[] loops) Work(TrainPattern p, TrainWait[] waits)
        {
            int n = p.Station.Length; var arrive = new float[n]; var leave = new float[n]; var loops = new List<LoopStop>(); float ready = float.MinValue; arrive[0] = p.Arrive[0];
            for (int k = 0; k + 1 < n; k++)
            {
                float go = math.max(p.Leave[k], ready), T = p.Arrive[k + 1] - p.Leave[k], D = Metres(p, k + 1), metres = 0, extra = 0;
                foreach (var w in waits) if (w.Stop == k) { if (w.Metres == 0f) go += w.Minutes; else { metres = w.Metres; extra = w.Minutes; } }
                float late = go - p.Leave[k], run = late <= 0f ? T : math.max(math.min(T, MinSeconds(D) / 60f * 1.08f + 0.1f), T - late);
                if (metres > 0f) { var (one, two) = Halves(D, run, metres); loops.Add(new LoopStop { From = k, Metres = metres, One = one, Two = two }); run = math.max(run + extra, one + two); }
                leave[k] = go; arrive[k + 1] = go + run; ready = arrive[k + 1] + MinDwell;
            }
            leave[n - 1] = arrive[n - 1]; return (arrive, leave, loops.Count > 0 ? loops.ToArray() : null);
        }

        /// <summary>The run to stop k in <paramref name="T"/> minutes with a stop in a loop, <paramref name="x"/> minutes after it left the stop before.</summary>
        static TrainPose Held(TrainPattern p, int k, in LoopStop at, float T, float x, float half)
        {
            int l = LegOf(p, k); var leg = p.Legs[l]; float a = Fit(p, leg, k - 1, half), D = Fit(p, leg, k, half) - a, X = math.clamp(leg.StopS[k - 1 - leg.First] + at.Metres - a, 1f, D - 1f), s, v;
            if (x < at.One) Run(X, at.One * 60f, x * 60f, out s, out v); else if (x < T - at.Two) { s = X; v = 0f; } else { Run(D - X, at.Two * 60f, (x - T + at.Two) * 60f, out s, out v); s += X; }
            return new TrainPose { Leg = l, S = (double)a + s, V = v, Stop = k };
        }

        static TrainPose Standing(TrainPattern p, int k, int leg, float half) => new TrainPose { Leg = leg, S = Fit(p, p.Legs[leg], k, half), Stands = true, Stop = k };

        /// <summary>Where the train's middle stops: at the station, or nearer than that when the track ends too soon for its length.</summary>
        static float Fit(TrainPattern p, TrainLeg leg, int stop, float half)
        {
            float s = leg.StopS[stop - leg.First], a = half + 3f, b = leg.Length - half - 3f;
            if (stop == 0 && p.FromAbroad || stop == p.Station.Length - 1 && p.ToAbroad || a > b) return s;
            return math.clamp(s, a, b);
        }

        /// <summary>Metres and speed <paramref name="x"/> seconds into a run of D metres in T seconds from standing to standing.</summary>
        public static void Run(float D, float T, float x, out float s, out float v)
        {
            float q = Accel * T * Accel * T - 4f * Accel * D, top = (Accel * T - math.sqrt(math.max(0f, q))) * 0.5f, up = top / Accel;
            if (q < 0f) { float f = math.saturate(x / T); s = D * f * f * (3f - 2f * f); v = 6f * f * (1f - f) * D / T; return; }   // (a stop moved by a long train: a little faster than it can)
            if (x < up) { s = 0.5f * Accel * x * x; v = Accel * x; }
            else if (x > T - up) { float y = math.max(0f, T - x); s = D - 0.5f * Accel * y * y; v = Accel * y; }
            else { s = top * (x - up * 0.5f); v = top; }
        }

        /// <summary>1 weekday, 2 Saturday, 4 Sunday or public holiday.</summary>
        public static byte DayBit(DateTime local)
        {
            if (local.DayOfWeek == DayOfWeek.Sunday || Holiday(local.Date)) return 4;
            return local.DayOfWeek == DayOfWeek.Saturday ? (byte)2 : (byte)1;
        }

        /// <summary>The Norwegian public holidays, when trains run as on a Sunday.</summary>
        public static bool Holiday(DateTime d)
        {
            if (d.Month == 1 && d.Day == 1 || d.Month == 5 && (d.Day == 1 || d.Day == 17) || d.Month == 12 && (d.Day == 25 || d.Day == 26)) return true;
            int e = (int)(d - FlagDays.EasterSunday(d.Year)).TotalDays;
            return e == -3 || e == -2 || e == 0 || e == 1 || e == 39 || e == 49 || e == 50;
        }
    }
}
