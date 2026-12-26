using System.Collections.Generic;
using Rally.Roads;
using Unity.Mathematics;

namespace Rally.Gameplay
{
    /// <summary>Where the car is drawn while it follows the GPS (<see cref="GpsFollower.Update"/>).</summary>
    public struct GpsPose
    {
        public bool Valid;
        /// <summary>Not a way driven but a leap (the first position, a ferry's far quay, a long gap): the picture fades, the place loads, the car is put there.</summary>
        public bool Jump;
        /// <summary>EPSG:25833 east, north; the car's yaw (CarSim's sense); m/s.</summary>
        public double2 P;
        public float Yaw, Speed;
        /// <summary>On a road of the map: its graded height, the way under the car, and whether that is a tunnel.</summary>
        public bool OnRoad, Tunnel;
        public float RoadY;
        public RoadLink Link;
    }

    /// <summary>
    /// The drawn car of the GPS tracking mode (tasks/plan_20261226_gps_tracking.md): <see cref="Take"/> gets the device's fixes, <see cref="Update"/> gives a pose for any
    /// frame. The car is drawn <see cref="Lag"/> behind the fixes, so it moves evenly between two of them, along the roads <see cref="GpsMatcher"/> goes, in the
    /// right-hand lane, its turns rounded. Without fixes it goes on along the road at the last speed: all the way through a tunnel, elsewhere for
    /// <see cref="HoldS"/> s and then slower until it stands. Back in reach it catches up at a pace a car could have; further off than <see cref="JumpM"/> it jumps. A road
    /// that turns out to be another one is slid over to. With no road near it follows the plain smoothed position. Pure, for tests.
    /// </summary>
    public sealed class GpsFollower
    {
        public const double Lag = 1.2, HoldS = 8, SlowS = 10, JumpM = 300;
        /// <summary>A gap longer than this (s) and the guesses start again from where the car was drawn.</summary>
        const double Gap = 4;
        /// <summary>The lane's line is evened out over this much either way (m): a junction's corner becomes a turn.</summary>
        const double Round = 5;

        public readonly GpsFilter Filter = new GpsFilter();
        public readonly GpsMatcher Matcher;
        readonly struct Knot
        {
            public readonly double T, D, V; public readonly double2 P, Way;
            public Knot(double t, double d, double v, double2 p, double2 way) { T = t; D = d; V = v; P = p; Way = way; }
        }

        readonly List<Knot> knots = new List<Knot>();     // on the road: distances along the path; off it: plain positions
        readonly List<GpsLink> path = new List<GpsLink>(); // the links the drawn car has come and goes, and where each begins
        readonly List<double> start = new List<double>();
        readonly List<GpsLink> steps = new List<GpsLink>(), way = new List<GpsLink>();
        bool road, placed, triedTunnel;
        double d, v, held, beyondD, beyondV, beyondT;
        double2 beyondP, freeP;
        double yaw;
        double2 off; double turnOff, offT, offFor;
        GpsPose last;

        public GpsFollower(RoadGraph roads) { Matcher = new GpsMatcher(roads); }

        /// <summary>The yaw of a car that stands off the roads and has not moved yet.</summary>
        public double Heading;

        /// <summary>Seconds since the last fix that could be used (infinite before the first).</summary>
        public double Silent(double now) => Filter.Has ? now - Filter.Last.Time : double.PositiveInfinity;

        /// <summary>One raw fix; false when it was no use.</summary>
        public bool Take(GpsFix f)
        {
            bool had = Filter.Has;
            double before = Filter.Last.Time;
            if (!Filter.Take(ref f)) return false;
            double dt = had ? f.Time - before : 0;
            if (Filter.Leapt) { Matcher.Reset(); dt = 0; }   // no road was driven to there
            else if (road && dt > Gap && placed)
            {
                int i = At(d);
                Matcher.GoOnFrom(new GpsStep { L = path[i] }, d - start[i], beyondV, 10 + 0.15 * beyondV * dt);
                dt = math.clamp(f.Time - beyondT, 0, Lag + 1);   // the drawn car stands for a moment that long ago
            }
            else if (dt > Gap) { Matcher.Reset(); dt = 0; }   // nothing drawn on a road to go on from
            Matcher.Take(f, dt);
            triedTunnel = false;
            Follow(f.Time);
            return true;
        }

        /// <summary>The matcher's answer into the path and the knots.</summary>
        void Follow(double t)
        {
            var g = Matcher.Shown;
            if (g == null)
            {
                if (road || !placed) { knots.Clear(); road = false; freeP = placed ? last.P : Filter.P; if (placed) { off = double2.zero; turnOff = 0; offFor = 0; } }
                double2 p = Filter.P, vel = Filter.V;
                if (math.lengthsq(vel) < 1) vel = double2.zero;
                if (knots.Count == 0) knots.Add(new Knot(t - 1, 0, 0, p - vel, vel));
                Add(new Knot(t, 0, math.length(vel), p, vel));
                return;
            }
            bool fresh = !road || path.Count == 0;
            road = true;
            double2 was = default;
            if (!fresh) Line(d, out was, out _);
            double now = fresh ? Lay(g) : Join(g);
            if (double.IsNaN(now)) { now = Lay(g); fresh = true; }
            if (fresh)
            {
                knots.Clear();
                knots.Add(new Knot(t - 2, now - 2 * g.V, g.V, default, default));
                d = now - g.V * Lag; v = g.V;
                if (d < start[0]) d = start[0];
                Slide();
            }
            else
            {
                // The road ahead of the car, or a fork just behind it, is another one now: no step in the line it is drawn on.
                Line(d, out var p, out _);
                if (math.distancesq(p, was) > 1e-4) Slide();
            }
            Add(new Knot(t, now, g.V, default, default));
        }

        void Add(in Knot k)
        {
            knots.Add(k);
            if (knots.Count > 20) knots.RemoveAt(0);
        }

        /// <summary>A path anew from the guess's own way; its distance along it.</summary>
        double Lay(GpsGuess g)
        {
            Steps(g);
            path.Clear(); start.Clear();
            for (int i = steps.Count - 1; i >= 0; i--) Append(steps[i]);
            if (steps.Count == 1)
            {
                // It begins here: the drawn car is a second behind, maybe on the link before.
                double need = g.V * Lag + 2 * Round - g.S;
                if (need > 0 && Matcher.Before(steps[0], g.V) is GpsLink b) { path.Insert(0, b); start.Insert(0, -b.Length); }
            }
            return start[start.Count - 1] + g.S;
        }

        void Append(GpsLink l) { start.Add(path.Count == 0 ? 0 : start[start.Count - 1] + path[path.Count - 1].Length); path.Add(l); }

        void Cut(int count) { path.RemoveRange(count, path.Count - count); start.RemoveRange(count, start.Count - count); }

        void Steps(GpsGuess g) { steps.Clear(); for (var s = g.Step; s != null; s = s.Prev) steps.Add(s.L); }

        /// <summary>The guess's way joined to the path the car is drawn on; its distance along it, NaN when nothing joins them.</summary>
        double Join(GpsGuess g)
        {
            Steps(g);
            int cur = At(d);
            for (int i = 0; i < steps.Count; i++)
                for (int j = path.Count - 1; j >= 0; j--)
                {
                    if (!GpsMatcher.Same(path[j].Link, steps[i].Link)) continue;
                    if (i == 0 && j < cur) return start[j] + g.S;   // the drawn car has run ahead: it waits
                    Cut(j + 1);
                    for (int k = i - 1; k >= 0; k--) Append(steps[k]);
                    return start[start.Count - 1] + g.S;
                }
            // Another road than it was drawn on: is there a way there (a tunnel's far end, a turn missed)?
            var to = steps[0];
            to.Pose(g.S, 0, out var p, out _);
            double crow = math.distance(p, last.P);
            if (!Matcher.WayTo(path[cur], d - start[cur], to.Link, 2 * crow + 100, way)) return double.NaN;
            Cut(cur + 1);
            foreach (var l in way) Append(l);
            double at = start[start.Count - 1] + g.S;
            return at - d > 2 * crow + 100 ? double.NaN : at;
        }

        /// <summary>The path has changed under the car: what lies between where it was drawn and where it would be now is slid over in a second or a few.</summary>
        void Slide()
        {
            if (!placed) return;
            Line(d, out var p, out var w);
            off = last.P - p; turnOff = Wrap(last.Yaw - math.atan2(w.x, w.y));
            offT = 0; offFor = math.clamp(math.length(off) / (0.25 * v + 1), 1, 4);
        }

        int At(double x) { int i = path.Count - 1; while (i > 0 && start[i] > x) i--; return i; }

        /// <summary>The lane's line at a distance, evened out; past the path's ends straight on.</summary>
        void Line(double x, out double2 p, out double2 dir)
        {
            const int n = 4;
            p = double2.zero;
            double2 a = default, b = default;
            for (int k = -n; k <= n; k++)
            {
                Raw(x + Round * k / n, out var q);
                p += q * (k == -n || k == n ? 0.5 : 1);
                if (k == -n) a = q;
                if (k == n) b = q;
            }
            p /= 2 * n;
            Raw(x, out _, out var t);
            dir = math.normalizesafe(b - a, t);
        }

        void Raw(double x, out double2 p) => Raw(x, out p, out _);
        void Raw(double x, out double2 p, out double2 t) { int i = At(x); path[i].Pose(x - start[i], path[i].Lane, out p, out t); }

        static double Wrap(double a) { while (a > math.PI_DBL) a -= 2 * math.PI_DBL; while (a < -math.PI_DBL) a += 2 * math.PI_DBL; return a; }

        /// <summary>The road goes on to at least <paramref name="x"/>; false where it does not (a dead end, or not loaded yet).</summary>
        bool Reach(double x)
        {
            for (int i = 0; i < 200; i++)
            {
                int n = path.Count - 1;
                if (start[n] + path[n].Length >= x) return true;
                var l = Matcher.StraightOn(path[n], v);
                if (l == null) return false;
                Append(l);
            }
            return false;
        }

        /// <summary>The road the car is expected on, every <paramref name="step"/> m up to <paramref name="ahead"/> m: what the game loads first.</summary>
        public void Ahead(double ahead, double step, List<double2> into)
        {
            into.Clear();
            if (!road || !placed) return;
            Reach(d + ahead);
            int n = path.Count - 1;
            double end = math.min(d + ahead, start[n] + path[n].Length);
            for (double x = d; x <= end; x += step) { Raw(x, out var p); into.Add(p); }
        }

        /// <summary>The pose at <paramref name="now"/> (s, the fixes' clock), <paramref name="dt"/> s after the last frame.</summary>
        public GpsPose Update(double now, double dt)
        {
            if (knots.Count == 0) return last;
            double t = now - Lag;
            // The fixes stop just before a tunnel: of two ways about as good, the one into the tunnel.
            if (road && !triedTunnel && now - knots[knots.Count - 1].T > 3) { triedTunnel = true; if (Matcher.PreferTunnel(math.max(100, 6 * v))) Follow(knots[knots.Count - 1].T + 1e-3); }
            if (!placed)
            {
                // Drawn for the first time, maybe seconds after its first fix (the place was loading): where it is now, not after itself from there.
                Target(t, 0);
                if (road) { d = goalD; v = goalV; } else freeP = Goal;
            }
            var pose = road ? OnRoad(t, dt) : Off(t, dt);
            pose.Valid = true;
            if (offFor > 0)
            {
                offT += dt;
                double x = math.saturate(offT / offFor), left = 1 - x * x * (3 - 2 * x);
                pose.P += off * left; pose.Yaw = (float)Wrap(pose.Yaw + turnOff * left);
                if (x >= 1) offFor = 0;
            }
            pose.Jump = !placed || math.distance(pose.P, last.P) > JumpM + 60 * dt;
            if (!pose.Jump && math.distance(Goal, pose.P) > JumpM)
            {
                // Too far behind or ahead to catch up with. To where the last fix has it: what lies between the last two is no way driven.
                pose.Jump = true;
                var z = knots[knots.Count - 1];
                knots.Clear();
                knots.Add(new Knot(z.T - 2, z.D - 2 * z.V, z.V, z.P - 2 * z.Way, z.Way)); knots.Add(z);
                Target(t, 0);
                if (road) { d = goalD; v = goalV; offFor = 0; var y = OnRoad(t, 0); pose.P = y.P; pose.Yaw = y.Yaw; pose.Speed = y.Speed; pose.RoadY = y.RoadY; pose.Link = y.Link; pose.Tunnel = y.Tunnel; }
                else { freeP = Goal; pose.P = Goal; }
            }
            if (pose.Jump) offFor = 0;
            placed = true;
            yaw = pose.Yaw;
            return last = pose;
        }

        double2 Goal; double goalD, goalV;

        GpsPose OnRoad(double t, double dt)
        {
            Target(t, dt);
            Reach(math.max(goalD, d) + 2 * Round);
            int n = path.Count - 1;
            double end = start[n] + path[n].Length;
            if (goalD > end) { goalD = end; goalV = 0; }
            // Towards the goal at a car's pace: a little faster or slower than the real one, never backwards.
            double e = goalD - d, want = goalV + math.clamp(0.5 * e, e < -60 ? -goalV : -0.6 * goalV - 1, 0.4 * goalV + 6);   // far ahead: it waits
            if (goalV < 0.3 && e < 0.5) want = 0;
            v += math.clamp(math.max(0, want) - v, -8 * dt, 8 * dt);
            if (v < 0.05) v = 0;
            d = math.min(d + v * dt, math.max(d, end));
            while (path.Count > 2 && start[1] < d - 100 && start[1] < goalD - 100) { path.RemoveAt(0); start.RemoveAt(0); }
            int i = At(d);
            Line(d, out var p, out var dir);
            Raw(goalD, out Goal);
            return new GpsPose { P = p, Yaw = (float)math.atan2(dir.x, dir.y), Speed = (float)v, OnRoad = true, Tunnel = path[i].Link.Tunnel, RoadY = path[i].Height(d - start[i]), Link = path[i].Link };
        }

        /// <summary>Where the real car was at <paramref name="t"/>: between two fixes, or on from the last one.</summary>
        void Target(double t, double dt)
        {
            int k = knots.Count - 1;
            var z = knots[k];
            if (t <= z.T)
            {
                while (k > 0 && knots[k - 1].T > t) k--;
                var b = knots[k]; var a = k > 0 ? knots[k - 1] : b;
                double x = b.T > a.T ? math.saturate((t - a.T) / (b.T - a.T)) : 1;
                goalD = math.lerp(a.D, b.D, x); goalV = math.lerp(a.V, b.V, x); Goal = math.lerp(a.P, b.P, x); beyondP = math.lerp(a.Way, b.Way, x);
                beyondT = double.NegativeInfinity;
                return;
            }
            if (beyondT < z.T) { beyondT = z.T; beyondD = z.D; beyondV = z.V; Goal = z.P; held = 0; }
            double step = t - beyondT;
            beyondT = t;
            bool tunnel = road && (last.Tunnel || path[At(math.max(beyondD, start[0]))].Link.Tunnel);
            if (tunnel) held = 0; else held += step;
            // (the first seconds are the ordinary wait for the next fix)
            beyondV = z.V < 1 ? 0 : z.V * (1 - math.saturate((held - HoldS) / SlowS));
            beyondD += beyondV * step;
            goalD = beyondD; goalV = beyondV;
            beyondP = z.Way * (z.V > 0 ? beyondV / z.V : 0);
            Goal += beyondP * step;
        }

        GpsPose Off(double t, double dt)
        {
            Target(t, dt);
            double2 e = Goal - freeP, vel = beyondP;
            double s = math.length(vel);
            if (s > 0.5 || math.length(e) > 4) vel += math.normalizesafe(e) * math.min(0.5 * math.length(e), 0.4 * s + 3); else vel = double2.zero;
            v += math.clamp(math.length(vel) - v, -8 * dt, 8 * dt);
            freeP += vel * dt;
            // Round to the way it goes no sharper than a car turns.
            double y = placed ? yaw : math.lengthsq(vel) > 0.25 ? math.atan2(vel.x, vel.y) : Heading;
            if (math.lengthsq(vel) > 1) y = Wrap(y + math.clamp(Wrap(math.atan2(vel.x, vel.y) - y) * math.min(1, 3 * dt), -v / 5 * dt, v / 5 * dt));
            return new GpsPose { P = freeP, Yaw = (float)y, Speed = (float)math.length(vel), RoadY = float.NaN };
        }
    }
}
