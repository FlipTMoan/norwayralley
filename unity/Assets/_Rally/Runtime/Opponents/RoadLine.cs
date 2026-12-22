using System.Collections.Generic;
using Rally.Core;
using Unity.Mathematics;

namespace Rally.Opponents
{
    /// <summary>
    /// The road under a stage: the points the stage line was made from, as they are. A stage line is simplified and its corners are cut
    /// (StageRoute.Make: Douglas–Peucker 2.5 m, Chaikin), which is fine for metres and pace notes but leaves the drawn road by up to 10 m
    /// at a hairpin (browser 2026-12-22, Flekkefjord: the AI cars drove into the house inside it). An AI car drives this line; its metres
    /// stay the stage's. The two lines meet on every straight (<see cref="Meet"/>); between two such places the road's metres are spread
    /// evenly over the stage's. Immutable, shared by the cars of a race.
    /// </summary>
    public sealed class RoadLine
    {
        /// <summary>The stage line is on the road where it runs this close to it (m) and in its direction (cosine).</summary>
        public const double MeetMetres = 1.2, MeetCos = 0.9;

        readonly double2[] p;
        readonly double[] at;   // metres along the road at each point

        public double Length => at[at.Length - 1];

        public RoadLine(IReadOnlyList<Utm33> points)
        {
            var q = new List<double2>(points.Count);
            foreach (var u in points)
            {
                var v = new double2(u.E, u.N);
                if (q.Count == 0 || math.distance(q[q.Count - 1], v) > 0.05) q.Add(v);
            }
            if (q.Count == 1) q.Add(q[0] + new double2(0, 1));
            p = q.ToArray();
            at = new double[p.Length];
            for (int i = 1; i < p.Length; i++) at[i] = at[i - 1] + math.distance(p[i - 1], p[i]);
        }

        int Segment(double r)
        {
            int a = 0, b = p.Length - 2;
            while (a < b) { int m = (a + b + 1) >> 1; if (at[m] <= r) a = m; else b = m - 1; }
            return a;
        }

        /// <summary>The road's point <paramref name="r"/> m along it.</summary>
        public double2 Point(double r)
        {
            r = math.clamp(r, 0.0, Length);
            int i = Segment(r);
            return math.lerp(p[i], p[i + 1], (r - at[i]) / (at[i + 1] - at[i]));
        }

        /// <summary>A change of direction within <see cref="TurnSpan"/> m either side of a point sharper than this is no bend but a turn back
        /// (an endless stage out of a dead end) or into a road behind: a car cannot drive it in one go. A hairpin of R 4 m stays under it.</summary>
        public const double TurnBackDegrees = 100, TurnSpan = 4;

        /// <summary>Metres along the road to the first turn back; its length without one.</summary>
        public double FirstTurnBack()
        {
            double cos = math.cos(math.radians(TurnBackDegrees));
            for (int i = 1; i < p.Length - 1; i++)
            {
                if (at[i] < TurnSpan || at[i] > Length - TurnSpan) continue;
                var a = Point(at[i] - 0.5) - Point(at[i] - TurnSpan); var b = Point(at[i] + TurnSpan) - Point(at[i] + 0.5);
                if (math.dot(math.normalizesafe(a), math.normalizesafe(b)) < cos) return at[i];
            }
            return Length;
        }

        /// <summary>Where the stage line at <paramref name="q"/>, heading <paramref name="dir"/>, runs on the road between <paramref name="from"/> and
        /// <paramref name="to"/> m along it; the place nearest to <paramref name="expect"/> of those equally close. False: it cuts a corner here.</summary>
        public bool Meet(double2 q, double2 dir, double from, double to, double expect, out double r)
        {
            r = 0;
            double best = double.PositiveInfinity;
            for (int i = Segment(math.max(0.0, from)); i < p.Length - 1 && at[i] <= to; i++)
            {
                double len = at[i + 1] - at[i];
                var d = (p[i + 1] - p[i]) / len;
                if (math.dot(d, dir) < MeetCos) continue;
                double t = math.clamp(math.dot(q - p[i], d), 0.0, len), s = at[i] + t;
                if (s < from || s > to) continue;
                double off = math.distance(q, p[i] + d * t);
                double score = off + 0.01 * math.abs(s - expect);
                if (off <= MeetMetres && score < best) { best = score; r = s; }
            }
            return best < double.PositiveInfinity;
        }
    }
}
