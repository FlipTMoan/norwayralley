using System.Collections.Generic;
using Rally.Roads;
using Rally.Traffic;
using Unity.Mathematics;

namespace Rally.Gameplay
{
    /// <summary>A directed road link with its distances and its right-hand lane, as the GPS tracking reads it.</summary>
    public sealed class GpsLink
    {
        public readonly RoadLink Link;
        public readonly float[] S;
        /// <summary>The rightmost lane's middle along the left normal (negative: right), as the traffic drives (<see cref="TrafficNet.LaneOffset"/>).</summary>
        public readonly float Lane;
        /// <summary>The middle of all lanes of this direction, and how far either side of it a car may be.</summary>
        public readonly float Middle, Spread;
        public readonly double Length;

        public GpsLink(RoadLink l)
        {
            Link = l;
            var p = l.Points;
            S = new float[p.Count];
            for (int i = 1; i < S.Length; i++) S[i] = S[i - 1] + (float)math.distance(p[i], p[i - 1]);
            Length = S[S.Length - 1];
            Lane = TrafficNet.LaneOffset(l, 0);
            float left = TrafficNet.LaneOffset(l, TrafficNet.LanesOf(l) - 1);
            Middle = (Lane + left) * 0.5f; Spread = (left - Lane) * 0.5f;
        }

        int At(double s)
        {
            int lo = 0, hi = S.Length - 1;
            while (hi - lo > 1) { int mid = (lo + hi) >> 1; if (S[mid] <= s) lo = mid; else hi = mid; }
            return lo;
        }

        /// <summary>The point <paramref name="off"/> m left of the centre line <paramref name="s"/> m along, and the way there; past an end straight on.</summary>
        public void Pose(double s, double off, out double2 p, out double2 t)
        {
            int i = At(s);
            var pts = Link.Points;
            double seg = S[i + 1] - S[i];
            t = math.normalizesafe(pts[i + 1] - pts[i], new double2(0, 1));
            p = pts[i] + t * (s - S[i]) * (seg > 1e-4 ? 1 : 0) + new double2(-t.y, t.x) * off;
        }

        /// <summary>The graded road height there.</summary>
        public float Height(double s)
        {
            var h = Link.Heights;
            if (h == null || h.Length != S.Length) return float.NaN;
            int i = At(s);
            float seg = S[i + 1] - S[i];
            return seg > 1e-4f ? math.lerp(h[i], h[i + 1], math.saturate((float)(s - S[i]) / seg)) : h[i];
        }

        /// <summary>The way (unit) from the link's one end over its first or last 8 m: what a turn at a junction is measured between.</summary>
        public double2 EndWay(bool atStart)
        {
            Pose(atStart ? 0 : Length, 0, out var a, out var t);
            Pose(atStart ? math.min(8, Length) : math.max(0, Length - 8), 0, out var b, out _);
            return math.normalizesafe(atStart ? b - a : a - b, t);
        }

        /// <summary>The distance along of the centre line's point nearest <paramref name="q"/>.</summary>
        public double Project(double2 q, out double distance)
        {
            var pts = Link.Points;
            double best = double.PositiveInfinity, at = 0;
            for (int i = 1; i < pts.Count; i++)
            {
                double2 a = pts[i - 1], ab = pts[i] - a;
                double t = math.saturate(math.dot(q - a, ab) / math.max(math.lengthsq(ab), 1e-9)), d = math.distancesq(a + ab * t, q);
                if (d < best) { best = d; at = S[i - 1] + t * (S[i] - S[i - 1]); }
            }
            distance = math.sqrt(best);
            return at;
        }
    }

    /// <summary>A link on the way a guess has come, and the one before it.</summary>
    public sealed class GpsStep
    {
        public GpsLink L;
        public GpsStep Prev;
    }

    /// <summary>One guess of where the car is: <see cref="S"/> m along the last link of <see cref="Step"/> at <see cref="V"/> m/s, and what it costs to believe it.</summary>
    public sealed class GpsGuess
    {
        public GpsStep Step;
        public double S, V, Pss, Psv, Pvv, Cost;
        /// <summary>It goes on from the guess that was shown.</summary>
        public bool FromShown;
        /// <summary>The guess it turned back from on the same road (<see cref="GpsMatcher.TurnBack"/>); null for any other.</summary>
        public GpsStep TurnedFrom;
        public GpsGuess Copy() => (GpsGuess)MemberwiseClone();
    }

    /// <summary>
    /// Which road the real car is on (GPS tracking mode): several guesses run along the roads' links at once, each with its own place and speed (a Kalman filter
    /// along the road). At a junction a guess goes on into every road it may take; every fix costs a guess what lies between them (sideways,
    /// lengthwise, in the course), and what it cost before fades. A guess only gets onto another road through a junction, or by starting afresh there at a
    /// price, so a parallel road, a slip road, a bridge or a tunnel over or under is not hopped to. No road fitting: <see cref="OnRoad"/> is
    /// false and the plain position counts (a car park, a ferry). Pure, for tests.
    /// </summary>
    public sealed class GpsMatcher
    {
        const int MaxGuesses = 40, MaxCrossings = 10;
        /// <summary>How much a fix weighs (its error is not new each second: it wanders over half a minute), the most one can cost, and how old costs fade per fix.</summary>
        const double Weight = 0.5, MostPosition = 6, MostCourse = 5, Fade = 0.96;
        /// <summary>What no road at all costs per fix, and at more than a ferry's or a car park's speed (20 km/h); the prices of starting afresh on a road while on another, and while on none.</summary>
        const double FreePerFix = 1.3, FreePerFixFast = 2, AfreshPrice = 12, AfreshFromFree = 2.5;

        readonly RoadGraph roads;
        readonly List<GpsGuess> guesses = new List<GpsGuess>(), next = new List<GpsGuess>();
        readonly List<RoadLink> near = new List<RoadLink>();
        readonly Dictionary<RoadLink, GpsLink> links = new Dictionary<RoadLink, GpsLink>();
        double freeCost;
        bool any;

        /// <summary>The guess the car is drawn by; null with no road.</summary>
        public GpsGuess Shown { get; private set; }
        public bool OnRoad => Shown != null;
        public IReadOnlyList<GpsGuess> Guesses => guesses;

        public GpsMatcher(RoadGraph roads) { this.roads = roads; }

        public GpsLink Of(RoadLink l)
        {
            if (links.TryGetValue(l, out var g)) return g;
            if (links.Count > 3000) links.Clear();   // the ones in use live on in their guesses
            return links[l] = new GpsLink(l);
        }

        /// <summary>The same road the same way: a link built again (its tile left and came back) is still that link.</summary>
        public static bool Same(RoadLink a, RoadLink b)
            => a == b || a.Id == b.Id && a.From == b.From && a.To == b.To && math.abs(a.Length - b.Length) < 1f;

        public static bool Back(RoadLink a, RoadLink b) => a.Id == b.Id && a.From == b.To && a.To == b.From && math.abs(a.Length - b.Length) < 1f;

        /// <summary>The price of going from one link into another at a speed: the sharper the turn and the lesser the road the dearer, most for a way no car may go.</summary>
        public static double TurnPrice(GpsLink a, GpsLink b, double v)
        {
            double turn = math.degrees(math.acos(math.clamp(math.dot(a.EndWay(false), b.EndWay(true)), -1, 1)));
            double c = math.min(turn / 45 * 0.3, 1.2) + (turn > 150 ? 3 : 0);
            if (turn > 45 && !b.Link.Roundabout) c += math.max(0, v - 14) * 0.3;
            if (b.Link.Oneway < 0) c += 4;
            c += b.Link.Access == RoadAccess.Closed ? 2 : b.Link.Access == RoadAccess.PsvOnly ? 1 : b.Link.Access == RoadAccess.Private ? 0.7 : 0;
            return c + 0.2 * math.clamp(b.Link.RoadClass - a.Link.RoadClass, 0, 2);
        }

        /// <summary>The link a car goes on into when nobody says where: the cheapest (<see cref="TurnPrice"/>); null at a dead end or where the roads are not loaded.</summary>
        public GpsLink StraightOn(GpsLink a, double v)
        {
            var outs = roads.LinksFrom(a.Link.To);
            if (outs == null) return null;
            GpsLink best = null; double least = double.PositiveInfinity;
            foreach (var l in outs)
            {
                if (Back(l, a.Link)) continue;
                var b = Of(l);
                double c = TurnPrice(a, b, v) + (l.Id == a.Link.Id ? -0.1 : 0);
                if (c < least) { least = c; best = b; }
            }
            return best;
        }

        /// <summary>The link a car most likely came from into <paramref name="b"/>; null when none is loaded.</summary>
        public GpsLink Before(GpsLink b, double v)
        {
            var outs = roads.LinksFrom(b.Link.From);
            if (outs == null) return null;
            GpsLink best = null; double least = double.PositiveInfinity;
            foreach (var o in outs)
            {
                if (Same(o, b.Link)) continue;
                var ins = roads.LinksFrom(o.To);   // the way into the junction: the other copy of a link that leaves it
                if (ins == null) continue;
                foreach (var i in ins)
                {
                    if (!Back(i, o) || Same(i, b.Link)) continue;
                    var a = Of(i);
                    double c = TurnPrice(a, b, v) + (i.Oneway < 0 ? 4 : 0);
                    if (c < least) { least = c; best = a; }
                }
            }
            return best;
        }

        /// <summary>As before the first fix.</summary>
        public void Reset() { guesses.Clear(); Shown = null; any = false; freeCost = 0; afresh = AfreshPrice; }

        /// <summary>After a gap in the fixes: the one guess left is where the car was drawn meanwhile, <paramref name="unsure"/> m either way.</summary>
        public void GoOnFrom(GpsStep step, double s, double v, double unsure)
        {
            guesses.Clear();
            Shown = new GpsGuess { Step = step, S = s, V = v, Pss = unsure * unsure, Pvv = 25 };
            guesses.Add(Shown);
            freeCost = 2; afresh = 1;
        }

        /// <summary>The fixes stopped by a tunnel's mouth: of guesses about as good, the one that goes into a tunnel within <paramref name="reach"/> m.</summary>
        public bool PreferTunnel(double reach)
        {
            if (Shown == null || IntoTunnel(Shown, reach)) return false;
            GpsGuess best = null;
            foreach (var g in guesses) if (g.Cost < Shown.Cost + 5 && (best == null || g.Cost < best.Cost) && IntoTunnel(g, reach)) best = g;
            if (best == null) return false;
            Shown = best;
            return true;
        }

        bool IntoTunnel(GpsGuess g, double reach)
        {
            var l = g.Step.L; double left = reach - (l.Length - g.S);
            for (int i = 0; i < 6; i++)
            {
                if (l.Link.Tunnel) return true;
                if (left < 0 || (l = StraightOn(l, g.V)) == null) return false;
                left -= l.Length;
            }
            return false;
        }

        double afresh = AfreshPrice;

        /// <summary>One fix (through <see cref="GpsFilter"/>), <paramref name="dt"/> s after the last.</summary>
        public void Take(in GpsFix f, double dt)
        {
            bool first = !any;
            any = true;
            double keep = f.Still ? 0.1 : 1;   // a standing car's fixes say the same error over and over
            // On along the roads.
            next.Clear();
            foreach (var g in guesses)
            {
                g.FromShown = g == Shown;
                if (f.Still && g.S + g.V * dt / 2 <= g.Step.L.Length) { g.S += g.V * dt / 2; g.V = 0; next.Add(g); continue; }   // it stopped, and stands
                const double q = 1.5 * 1.5;
                g.S += g.V * dt;
                g.Pss += 2 * dt * g.Psv + dt * dt * g.Pvv + q * dt * dt * dt * dt / 4; g.Psv += dt * g.Pvv + q * dt * dt * dt / 2; g.Pvv += q * dt * dt;
                Cross(g, 0);
            }
            guesses.Clear(); guesses.AddRange(next);
            foreach (var g in guesses) Score(g, f, keep);
            TurnBack(f);
            freeCost += (f.Speed > 5.5 ? FreePerFixFast : FreePerFix) * keep;
            Afresh(f, first);
            Thin();
            Choose(first, f.Still);
            foreach (var g in guesses) Forget(g.Step);
        }

        /// <summary>A guess past its link's end goes on into every link there (near the end it may be past it already).</summary>
        void Cross(GpsGuess g, int depth)
        {
            var l = g.Step.L;
            double over = g.S - l.Length;
            if (over < -math.min(10, math.sqrt(g.Pss))) { next.Add(g); return; }
            bool on = false;
            var outs = depth < MaxCrossings ? roads.LinksFrom(l.Link.To) : null;
            if (outs != null)
                foreach (var o in outs)
                {
                    if (Back(o, l.Link)) continue;
                    var c = g.Copy();
                    var b = Of(o);
                    c.Step = new GpsStep { L = b, Prev = g.Step };
                    c.S = math.max(0, over);
                    c.Cost += TurnPrice(l, b, g.V);
                    on = true;
                    if (over > 0) Cross(c, depth + 1); else next.Add(c);
                }
            if (over <= 0) next.Add(g);
            else if (!on) { g.S = l.Length; g.Cost += 1.5; next.Add(g); }   // a dead end, or the roads beyond are not loaded
        }

        /// <summary>A driver turns round on a road at no more than this (m/s), with a course at least this far (cosine) off the road's; what it costs to believe it.</summary>
        const double TurnSpeed = 8, TurnCourse = -0.35, TurnBackPrice = 0.5;

        /// <summary>
        /// The driver turned round on the road itself: the shown guess goes on the other way too, from where it is. No guess ever did (a link's other direction is never "on"), so for 5 to 7 s no road fitted,
        /// the car was drawn beside the roads and leapt back (31 Dec 2026). The way come does not go with it: the path would run to the link's end and back.
        /// </summary>
        void TurnBack(in GpsFix f)
        {
            if (Shown == null || f.Still || !(f.Speed < TurnSpeed) || math.lengthsq(f.Course) == 0) return;
            GpsGuess on = null; foreach (var g in guesses) if (g.FromShown && (on == null || g.Cost < on.Cost)) on = g;
            if (on == null) return;
            var l = on.Step.L; l.Pose(on.S, l.Middle, out _, out var way);
            double c = math.dot(way, f.Course), away = math.acos(math.clamp(c, -1, 1));
            if (c > TurnCourse || away * away / (2 * f.CourseSigma * f.CourseSigma) < MostCourse) return;   // (a slow car's course is a guess itself)
            var outs = roads.LinksFrom(l.Link.To);
            if (outs == null) return;
            foreach (var o in outs)
            {
                if (!Back(o, l.Link) || o.Oneway < 0) continue;
                var b = Of(o); double s = math.clamp(l.Length - on.S, 0, b.Length);
                foreach (var g in guesses) if (Same(g.Step.L.Link, o) && math.abs(g.S - s) < 30) return;
                guesses.Add(new GpsGuess { Step = new GpsStep { L = b }, S = s, V = f.Speed, Pss = on.Pss + 9, Pvv = 1, Cost = on.Cost + TurnBackPrice, TurnedFrom = on.Step });
                return;
            }
        }

        static void Score(GpsGuess g, in GpsFix f, double keep)
        {
            double r = f.Sigma * f.Sigma + 4;
            var l = g.Step.L;
            double cost = 0;
            if (f.Still) { g.V = 0; g.Psv = 0; g.Pvv = 0.25; }
            else
            {
                l.Pose(g.S, l.Middle, out var c, out var t);
                double along = math.dot(f.P - c, t), var = g.Pss + r;
                cost += math.min(along * along / (2 * var), MostPosition);
                double ks = g.Pss / var, kv = g.Psv / var;
                g.S += ks * along; g.V += kv * along;
                g.Pvv -= kv * g.Psv; g.Psv -= ks * g.Psv; g.Pss -= ks * g.Pss;
                if (!double.IsNaN(f.Speed))
                {
                    double rv = math.lengthsq(f.Course) > 0 && f.CourseSigma < 0.5 ? 0.36 : 9, vv = g.Pvv + rv;
                    double e = f.Speed - g.V;
                    ks = g.Psv / vv; kv = g.Pvv / vv;
                    g.S += ks * e; g.V += kv * e;
                    g.Pss -= ks * g.Psv; g.Psv -= kv * g.Psv; g.Pvv -= kv * g.Pvv;
                }
                g.S = math.clamp(g.S, -15, l.Length + 40);
                g.V = math.max(0, g.V);
            }
            l.Pose(g.S, l.Middle, out var at, out var way);
            var d = f.P - at;
            double side = math.max(0, math.abs(d.x * -way.y + d.y * way.x) - l.Spread - 1);
            cost += math.min(side * side / (2 * r), MostPosition);
            if (math.lengthsq(f.Course) > 0)
            {
                double off = math.acos(math.clamp(math.dot(way, f.Course), -1, 1));
                cost += math.min(off * off / (2 * f.CourseSigma * f.CourseSigma), MostCourse);
            }
            cost *= Weight;
            if (l.Link.Oneway < 0) cost += 0.5;
            // Good fixes do not come deep in a tunnel.
            if (l.Link.Tunnel && f.Accuracy < 20 && math.min(g.S, l.Length - g.S) > 80) cost += 0.7;
            g.Cost += cost * keep;
        }

        /// <summary>New guesses on the roads near the fix that have none.</summary>
        void Afresh(in GpsFix f, bool first)
        {
            double best = freeCost;
            foreach (var g in guesses) best = math.min(best, g.Cost);
            double price = first ? 0 : (Shown == null ? math.min(afresh, AfreshFromFree) : afresh);
            afresh = AfreshPrice;
            roads.LinksNear(f.P, math.clamp(2.5 * f.Sigma, 20, 60) + 5, near);
            int had = guesses.Count;
            foreach (var l in near)
            {
                Start(l, f, best + price, had, first);
                var outs = roads.LinksFrom(l.To);
                if (outs != null) foreach (var o in outs) if (Back(o, l)) { Start(o, f, best + price, had, first); break; }
            }
        }

        void Start(RoadLink l, in GpsFix f, double cost, int had, bool first)
        {
            var g = Of(l);
            double s = g.Project(f.P, out _), r = f.Sigma * f.Sigma + 4;
            for (int i = 0; i < had; i++) if (Same(guesses[i].Step.L.Link, l) && math.abs(guesses[i].S - s) < 30) return;
            var n = new GpsGuess { Step = new GpsStep { L = g }, S = s, V = double.IsNaN(f.Speed) ? 0 : f.Speed, Pss = r, Pvv = double.IsNaN(f.Speed) ? 100 : 1, Cost = cost };
            if (l.Access == RoadAccess.Closed) n.Cost += 2;
            if (l.RoadClass == 5) n.Cost += 0.5;
            if (l.Tunnel && math.min(s, g.Length - s) > 60) n.Cost += 4;   // the road over it, not the tunnel under it
            if (f.Still && math.lengthsq(f.Facing) > 0) { g.Pose(s, 0, out _, out var way); n.Cost += 1 - math.dot(way, f.Facing); }
            var one = f; one.Still = false; if (f.Still) one.Speed = 0;
            Score(n, one, 1);
            guesses.Add(n);
        }

        /// <summary>Of two guesses at one place the cheaper; the rest by cost, at most <see cref="MaxGuesses"/>.</summary>
        void Thin()
        {
            guesses.Sort((a, b) => a.Cost.CompareTo(b.Cost));
            next.Clear();
            foreach (var g in guesses)
            {
                if (next.Count >= MaxGuesses || next.Count > 0 && g.Cost > next[0].Cost + 14 && !g.FromShown) continue;
                bool twin = false;
                foreach (var o in next)
                    if (Same(o.Step.L.Link, g.Step.L.Link) && math.abs(o.S - g.S) < 12) { o.FromShown |= g.FromShown; twin = true; break; }
                if (!twin) next.Add(g);
            }
            guesses.Clear(); guesses.AddRange(next);
        }

        void Choose(bool first, bool still)
        {
            GpsGuess best = null, on = null;
            foreach (var g in guesses)
            {
                if (best == null || g.Cost < best.Cost) best = g;
                if (g.FromShown && (on == null || g.Cost < on.Cost)) on = g;
            }
            if (Shown != null && on != null)
            {
                // Another road only once it is clearly better: a way at a fork just passed sooner than a road out of nowhere.
                if (best != on && (best.Cost < on.Cost - (Kin(best, on) || best.TurnedFrom == on.Step ? 1.5 : 4) || freeCost < on.Cost - 4)) on = best;
                Shown = freeCost < on.Cost - 4 ? null : on;
            }
            else Shown = best != null && best.Cost < freeCost - (first ? still ? -1.5 : -0.5 : 1.5) ? best : null;   // a car that stands at the start stands on a road more often than 10 m beside one
            // Costs from the best, and fading: what was sure a minute ago is not for ever.
            double least = math.min(freeCost, best?.Cost ?? freeCost);
            foreach (var g in guesses) g.Cost = (g.Cost - least) * Fade;
            freeCost = math.min((freeCost - least) * Fade, 8);
        }

        /// <summary>Two guesses that have come the same way until lately.</summary>
        static bool Kin(GpsGuess a, GpsGuess b)
        {
            int i = 0;
            for (var x = a.Step; x != null && i < 5; x = x.Prev, i++)
            {
                int j = 0;
                for (var y = b.Step; y != null && j < 5; y = y.Prev, j++) if (x == y) return true;
            }
            return false;
        }

        /// <summary>The way come is kept for 30 links.</summary>
        static void Forget(GpsStep s)
        {
            for (int i = 0; s != null; s = s.Prev, i++) if (i >= 30) { s.Prev = null; return; }
        }

        /// <summary>
        /// The shortest way along the roads from <paramref name="s"/> m into <paramref name="from"/> to <paramref name="to"/>, at most
        /// <paramref name="limit"/> m; the links after <paramref name="from"/> up to and with <paramref name="to"/>. False: none.
        /// </summary>
        public bool WayTo(GpsLink from, double s, RoadLink to, double limit, List<GpsLink> way)
        {
            way.Clear();
            var cost = new Dictionary<RoadLink, double>();
            var prev = new Dictionary<RoadLink, RoadLink>();
            var open = new SortedSet<(double d, int n, RoadLink l)>(Comparer<(double d, int n, RoadLink l)>.Create((x, y) => x.d != y.d ? x.d.CompareTo(y.d) : x.n.CompareTo(y.n)));
            int count = 0;
            open.Add((from.Length - s, count++, from.Link)); cost[from.Link] = from.Length - s;
            while (open.Count > 0 && count < 6000)
            {
                var (d, n, l) = open.Min;
                open.Remove((d, n, l));
                if (d > cost[l]) continue;
                var outs = roads.LinksFrom(l.To);
                if (outs == null) continue;
                foreach (var o in outs)
                {
                    if (o.Oneway < 0 || Back(o, l)) continue;
                    if (Same(o, to))
                    {
                        way.Add(Of(o));
                        for (var x = l; x != from.Link; x = prev[x]) way.Add(Of(x));
                        way.Reverse();
                        return true;
                    }
                    double nd = d + o.Length;
                    if (nd > limit || cost.TryGetValue(o, out double had) && had <= nd) continue;
                    cost[o] = nd; prev[o] = l;
                    open.Add((nd, count++, o));
                }
            }
            return false;
        }
    }
}
