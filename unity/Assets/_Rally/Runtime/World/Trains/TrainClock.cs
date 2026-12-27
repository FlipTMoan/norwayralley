using System;
using System.Collections.Generic;
using Rally.Core;
using Unity.Mathematics;

namespace Rally.World
{
    /// <summary>One train of the day.</summary>
    public sealed class TrainRun
    {
        public TrainPattern Pattern; public float Start; public TrainConsist Consist;
        /// <summary>Minutes it stands at its first station before it leaves and at its last after it came in (a train that goes back stays until then).</summary>
        public float Before = Lone, After = Left;
        /// <summary>Where it waits for another train (<see cref="TrainPattern.Waits"/>); its times follow.</summary>
        public TrainWait[] Waits { get => waits; set { waits = value; if (value != null) (arrive, leave, loops) = TrainTable.Work(Pattern, value); } }
        TrainWait[] waits; float[] arrive, leave; TrainTable.LoopStop[] loops;
        /// <summary>Minutes after its start: when it arrives at and leaves each station.</summary>
        public float[] Arrive => arrive ?? Pattern.Arrive;
        public float[] Leave => leave ?? Pattern.Leave;
        public double End => Arrive[Pattern.Arrive.Length - 1];
        /// <summary>Where its middle is <paramref name="t"/> minutes after its start.</summary>
        public TrainPose Pose(double t) => TrainTable.Pose(Pattern, Arrive, Leave, loops, t, Consist.Length * 0.5f);
        internal const float Lone = 10f, Left = 5f;
        internal TrainRun Next; internal float FreeAfter;
    }

    /// <summary>A train near the player now.</summary>
    public struct TrainNow { public TrainRun Run; public double T; public TrainPose Pose; public double2 At; public float Distance; }

    /// <summary>The trains of a day and where they are at a moment: from the clock and the tables alone. Pure.</summary>
    public sealed class TrainClock
    {
        public readonly RailLines Rail; public readonly TrainTable Table;
        readonly TrainRun[][] days = new TrainRun[3][];

        public TrainClock(RailLines rail) { Rail = rail; Table = rail.Table; }

        /// <summary>The trains of a day type (<see cref="TrainTable.DayBit"/>), those that come in and go out again joined into one train at the platform.</summary>
        public TrainRun[] Day(byte bit)
        {
            ref var day = ref days[bit >> 1];
            if (day != null) return day;
            var l = new List<TrainRun>(1500); var kinds = new List<int[]>(1500); var stands = new Dictionary<long, List<(float a, float b, int run)>>();
            foreach (var p in Table.Patterns)
            {
                if (p.Legs.Length == 0) continue;
                int n = p.Station.Length; var line = Table.Lines[p.Line]; bool far = p.Arrive[n - 1] > 300;
                for (int i = 0; i < p.Start.Length; i++)
                {
                    if ((p.Days[i] & bit) == 0) continue;
                    // (a night train: on its way at three in the morning, four hours or more)
                    float start = p.Start[i] + p.Moved[i]; var r = new TrainRun { Pattern = p, Start = start, Waits = p.Waits[i], Before = math.min(TrainRun.Lone, p.Free[i].before), After = math.min(TrainRun.Left, p.Free[i].after + 1f), FreeAfter = p.Free[i].after }; float end = start + (float)r.End; bool night = p.Arrive[n - 1] > 240 && (p.Start[i] < 180 && end > 180 || p.Start[i] < 1620 && end > 1620);
                    kinds.Add(TrainSets.For(line.Operator, line.Code, night, far));
                    l.Add(r);
                    void Stand(long place, float a, float b) { if (!stands.TryGetValue(place, out var s)) stands[place] = s = new List<(float, float, int)>(); s.Add((a, b, l.Count - 1)); }
                    // (b: when it is gone again; -1 it starts here, -2 it ends here)
                    for (int k = 1; k + 1 < n; k++) Stand(p.Place[k], start + r.Arrive[k], start + r.Leave[k]);
                    if (!p.FromAbroad) Stand(p.Place[0], start + r.Leave[0], -1f);
                    if (!p.ToAbroad) Stand(p.Place[n - 1], end, -2f);
                }
            }
            // In at a last station, out again from the same track with the same kind of train: one train waits there, unless another uses the track in between.
            foreach (var s in stands.Values)
            {
                s.Sort((x, y) => x.a != y.a ? x.a.CompareTo(y.a) : x.run.CompareTo(y.run));
                for (int i = 0; i < s.Count; i++)
                {
                    var (t, what, run) = s[i];
                    if (what >= 0f) continue;
                    if (what == -1f) { if (i > 0 && l[run].Before > 0f) l[run].Before = math.min(l[run].Before, math.clamp(t - (s[i - 1].b >= 0f ? s[i - 1].b : s[i - 1].a + TrainRun.Left) - 1f, 0.5f, TrainRun.Lone)); continue; }
                    if (i + 1 == s.Count) continue;
                    var (u, then, other) = s[i + 1];
                    if (then == -1f && u - t >= 1.5f && u - t <= l[run].FreeAfter + 3f && ReferenceEquals(kinds[run], kinds[other])) { l[run].After = u - t; l[run].Next = l[other]; l[other].Before = 0f; }
                    else l[run].After = math.min(l[run].After, math.clamp(u - t - 1f, 0.5f, TrainRun.Left));
                }
            }
            var known = new HashSet<TrainRun>(); foreach (var r in l) if (r.Next != null) known.Add(r.Next);
            for (int i = 0; i < l.Count; i++)
            {
                if (known.Contains(l[i])) continue;
                uint h = (uint)(l[i].Pattern.Index * 7919 + (int)(l[i].Start * 2) * 31) * 2654435761u; var consist = TrainSets.All[kinds[i][(h >> 16) % (uint)kinds[i].Length]];
                for (var r = l[i]; r != null; r = r.Next) r.Consist = consist;
            }
            l.Sort((a, b) => a.Start != b.Start ? a.Start.CompareTo(b.Start) : a.Pattern.Index.CompareTo(b.Pattern.Index));
            return day = l.ToArray();
        }

        /// <summary>Minutes since a train's start, where it stands at a station included; false: it does not run now.</summary>
        static bool On(TrainRun r, double minute, out double t)
        {
            t = minute - r.Start;
            return t >= r.Leave[0] - r.Before && t < r.End + r.After && !(r.Next != null && minute - r.Next.Start >= r.Next.Leave[0]);
        }

        /// <summary>All trains within <paramref name="radius"/> m of a place at a local moment, the nearest first; those on the parts of their way outside the country left out.</summary>
        public void Near(DateTime local, double2 place, double radius, List<TrainNow> into)
        {
            into.Clear();
            for (int back = 0; back < 2; back++)
            {
                var date = local.Date.AddDays(-back); double minute = (local - date).TotalMinutes;
                foreach (var r in Day(TrainTable.DayBit(date)))
                {
                    if (!On(r, minute, out double t)) continue;
                    var pose = r.Pose(t);
                    var leg = r.Pattern.Legs[pose.Leg];
                    if (pose.S < -r.Consist.Length || pose.S > leg.Length + r.Consist.Length) continue;
                    var at = At(leg, pose.S, out _, out _, out _); double d = math.distance(at, place);
                    if (d <= radius) into.Add(new TrainNow { Run = r, T = t, Pose = pose, At = at, Distance = (float)d });
                }
            }
            into.Sort((a, b) => a.Distance.CompareTo(b.Distance));
        }

        /// <summary>A place on a leg: the point, its link and metres along it, the way the train faces (unit). Straight on past the leg's ends.</summary>
        public double2 At(TrainLeg leg, double s, out int link, out float along, out double2 facing)
        {
            int lo = 0, hi = leg.State.Length;
            while (hi - lo > 1) { int m = (lo + hi) >> 1; if (leg.At[m] <= s) lo = m; else hi = m; }
            int state = leg.State[lo]; link = state >> 1; bool with = (state & 1) != 0;
            along = (float)(with ? s - leg.At[lo] : leg.At[lo + 1] - s);
            var p = Rail.At(link, along, out var d); facing = with ? d : -d; return p;
        }

        /// <summary>When the next train passes the timetable's track nearest to a place (within <paramref name="reach"/> m), of a <paramref name="line"/> if asked, against the table's points with <paramref name="back"/>: the test link, pictures.</summary>
        public bool NextPast(double2 place, double reach, DateTime now, out DateTime when, out string what, string line = null, bool back = false)
        {
            when = DateTime.MaxValue; what = null;
            if (!Rail.Nearest(place, default, reach, out int link, out float along, out _)) return false;
            for (int day = -1; day <= 1; day++)
            {
                var date = now.Date.AddDays(day);
                foreach (var r in Day(TrainTable.DayBit(date)))
                    if (line == null || Table.Lines[r.Pattern.Line].Code == line)
                    foreach (var leg in r.Pattern.Legs)
                        for (int i = 0; i < leg.State.Length; i++)
                        {
                            if (leg.State[i] >> 1 != link || back && (leg.State[i] & 1) != 0) continue;
                            double s = (leg.State[i] & 1) != 0 ? leg.At[i] + along : leg.At[i + 1] - along; int l = Array.IndexOf(r.Pattern.Legs, leg);
                            if (s <= leg.StopS[0] || s >= leg.StopS[leg.StopS.Length - 1]) continue;
                            double a = r.Leave[leg.First], b = r.End;
                            for (int k = 0; k < 24; k++) { double m = (a + b) * 0.5; var q = r.Pose(m); if (q.Leg > l || q.Leg == l && q.S >= s) b = m; else a = m; }
                            var t = date.AddMinutes(r.Start + b); if (t <= now.AddSeconds(20) || t >= when) continue;
                            when = t; what = Table.Lines[r.Pattern.Line].Code + " " + Name(r.Pattern.Station[0]) + " - " + Name(r.Pattern.Station[r.Pattern.Station.Length - 1]) + " (" + r.Consist.Name + ")";
                        }
            }
            return what != null;
        }

        readonly Dictionary<TrainLeg, (float s, int site)[]> crossed = new Dictionary<TrainLeg, (float, int)[]>();
        /// <summary>The level crossings on a leg: metres along it and the place (<see cref="RailLines.SiteAt"/>), in order.</summary>
        public (float s, int site)[] Crossings(TrainLeg leg)
        {
            if (crossed.TryGetValue(leg, out var c)) return c;
            var l = new List<(float s, int site)>();
            for (int i = 0; i < leg.State.Length; i++)
            {
                ref var k = ref Rail.Links[leg.State[i] >> 1];
                for (int j = k.Cross0; j < k.Cross0 + k.Crosses; j++) l.Add(((leg.State[i] & 1) != 0 ? leg.At[i] + Rail.Crossings[j].S : leg.At[i + 1] - Rail.Crossings[j].S, Rail.Crossings[j].Site));
            }
            l.Sort((a, b) => a.s.CompareTo(b.s)); return crossed[leg] = l.ToArray();
        }

        /// <summary>The seconds until the train's front reaches a place on its leg, at most <paramref name="most"/> (later: more than that); negative: it is past, since when its end is.</summary>
        public static float SecondsTo(TrainNow n, float place, float most)
        {
            float half = n.Run.Consist.Length * 0.5f;
            double Front(float sec) { var q = n.Run.Pose(n.T + sec / 60.0); return q.Leg > n.Pose.Leg ? 1e9 : q.Leg < n.Pose.Leg ? -1e9 : q.S; }
            if (n.Pose.S - half > place)
            {
                if (Front(-most) - half > place) return -most - 1f;
                float a = -most, b = 0; for (int i = 0; i < 8; i++) { float m = (a + b) * 0.5f; if (Front(m) - half > place) b = m; else a = m; }
                return a;
            }
            if (n.Pose.S + half >= place) return 0f;
            if (Front(most) + half < place || Front(most) > 1e8f) return most + 1f;
            float lo = 0, hi = most; for (int i = 0; i < 8; i++) { float m = (lo + hi) * 0.5f; if (Front(m) + half >= place) hi = m; else lo = m; }
            return hi;
        }

        /// <summary>"R14 Asker - Kongsvinger" (a plain hyphen: the web build's font has no dash) and the next stop.</summary>
        public string Describe(in TrainNow n)
        {
            var p = n.Run.Pattern; string from = Name(p.Station[0]), to = Name(p.Station[p.Station.Length - 1]);
            string s = Table.Lines[p.Line].Code + "  " + from + " - " + to;
            int next = n.Pose.Stands ? n.Pose.Stop + 1 : n.Pose.Stop;
            if (n.Pose.Stands) { s += "\n" + Name(p.Station[n.Pose.Stop]); if (next < p.Station.Length) s += " · next stop " + Name(p.Station[next]); }
            else s += "\nnext stop " + Name(p.Station[next]);
            return s;
        }
        string Name(int station) => Table.Stations[station].Name;
    }
}
