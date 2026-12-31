using System.Collections.Generic;
using Rally.Core;
using Rally.Geo;
using Rally.World;
using Unity.Mathematics;

namespace Rally.Roads
{
    /// <summary>What stands on a site as a solid box (metres in the site's frame).</summary>
    public enum WorksSolid : byte { Panel, Truck, Heap, Excavator, Roller, BarrierIn, BarrierOut, LightA, LightB }

    public struct WorksBox { public WorksSolid Kind; public float S, Lat, HalfLength, HalfWidth, Height; }

    /// <summary>A loose thing that flies off when it is hit: a cone (940) or a marker board (906) on a foot.</summary>
    public struct WorksLoose { public bool Board; public float S, Lat; }

    /// <summary>
    /// One roadworks site with shuttle lights (N301 appendix 3, plan 2.03 "Fast arbeid med bruk av trafikklyssignaler"), in its own frame: an axis
    /// along the road's centre line in the direction the closed lane is driven, <c>S</c> metres along it (0 where the closed lane is shut to its full
    /// width, <see cref="Length"/> where the works end) and <c>Lat</c> metres to the right of it. Direction A drives with the axis and has its lane
    /// closed: it goes over into the free lane and back; direction B drives against the axis in the free lane. The free lane is
    /// <see cref="FreeWidth"/> m from the left road edge. Pure: planner, traffic, learner, arrow, AI and the drawn site all ask this one object.
    /// </summary>
    public sealed class RoadworksSite
    {
        /// <summary>N301 plan 2.03: one lane at least 3.5 m wide; 2.6.4: on a 6 m road at most 3.5 m for one lane.</summary>
        public const float FreeWidth = 3.5f;
        /// <summary>The narrowing's length before and after the works, and where the lights and their stop lines stand (plan 2.03: 25 m before, 50 m after).</summary>
        public const float TaperIn = 20f, TaperOut = 18f, LightBefore = 25f, LightAfter = 50f, StopShort = 3f;
        /// <summary>Signs before the works (m): 110 with 132 at 200, the limit at 125 (A) and 150 (B).</summary>
        public const float WarnAt = 200f, LimitAtA = 125f, LimitAtB = 150f;
        public const float Step = 5f;
        /// <summary>The lights' <see cref="TrafficPlant.Use"/> (the word is NVDB's for real ones: a junction, a crossing).</summary>
        public const string Use = "Vegarbeid";

        public long Id;
        public ulong Seed;
        /// <summary>The axis every <see cref="Step"/> m from <see cref="From"/>: centre line (E, N) and road height.</summary>
        public double2[] P; public float[] Y;
        public float From;
        public float To => From + (P.Length - 1) * Step;
        public float Length, Half;
        /// <summary>The road's widest half between the lights (<see cref="Half"/> is its narrowest): what stands beside the road goes by this one.</summary>
        public float WidestHalf;
        /// <summary>The site's limit and the road's own (km/h).</summary>
        public int Kmh, PostedKmh;
        public SignalTiming Timing;
        public TrafficPlant LightA, LightB;
        public double2 Mid;
        /// <summary>Everything of the site, its signs too, is within this distance of <see cref="Mid"/>.</summary>
        public float Reach;

        public float Shoulder => RoadConstants.ShoulderOf(Half);
        public float LineA => -LightBefore - StopShort;
        public float LineB => Length + LightAfter + StopShort;
        /// <summary>Between the stop lines: here one direction drives at a time.</summary>
        public float Between => LineB - LineA;
        /// <summary>The free lane's edge towards the works, and its middle.</summary>
        public float FreeEdge => FreeWidth - Half;
        public float FreeMid => FreeWidth * 0.5f - Half;

        public double2 Tangent(float s)
        {
            int i = math.clamp((int)math.floor((s - From) / Step), 0, P.Length - 2);
            return math.normalizesafe(P[i + 1] - P[i], new double2(0, 1));
        }

        /// <summary>The point <paramref name="lat"/> m right of the axis at <paramref name="s"/> (E, N).</summary>
        public double2 At(float s, float lat)
        {
            float f = math.clamp((s - From) / Step, 0f, P.Length - 1);
            int i = math.min((int)f, P.Length - 2);
            var t = math.normalizesafe(P[i + 1] - P[i], new double2(0, 1));
            // the tangent turns evenly from node to node, so boards along a bend stand evenly too
            var ta = i > 0 ? math.normalizesafe(P[i + 1] - P[i - 1], t) : t;
            var tb = i + 2 < P.Length ? math.normalizesafe(P[i + 2] - P[i], t) : t;
            var n = math.normalizesafe(math.lerp(ta, tb, f - i), t);
            return math.lerp(P[i], P[i + 1], f - i) + new double2(n.y, -n.x) * lat;
        }

        public float RoadY(float s)
        {
            float f = math.clamp((s - From) / Step, 0f, P.Length - 1);
            int i = math.min((int)f, P.Length - 2);
            return math.lerp(Y[i], Y[i + 1], f - i);
        }

        /// <summary>A point's place in the site's frame; false when it is not beside the axis within <paramref name="side"/> m.</summary>
        public bool Project(double2 p, out float s, out float lat, float side = 12f)
        {
            s = 0; lat = 0;
            if (math.distancesq(p, Mid) > (double)(Reach + side) * (Reach + side)) return false;
            double best = (double)side * side;
            bool hit = false;
            for (int i = 0; i + 1 < P.Length; i++)
            {
                var a = P[i]; var ab = P[i + 1] - a; var ap = p - a;
                double t = math.dot(ap, ab) / math.max(1e-9, math.lengthsq(ab));
                if (t < 0 && i > 0 || t > 1 && i + 2 < P.Length) t = math.saturate(t);
                else if (t < 0 || t > 1) continue;   // past the axis' ends
                var d = ap - ab * t;
                double d2 = math.lengthsq(d);
                if (d2 >= best) continue;
                best = d2; hit = true;
                s = From + (float)(i + t) * Step;
                lat = (float)math.sqrt(d2) * (ab.y * d.x - ab.x * d.y >= 0 ? 1f : -1f);
            }
            return hit;
        }

        /// <summary>How far a driver has gone over into the free lane at <paramref name="s"/>: 0 in the own lane, 1 beside the works. The same line both ways.</summary>
        public float Over(float s)
        {
            const float a = LightBefore + 1f, b = 2f, c = 2f, d = LightAfter * 0.5f + 3f;
            if (s <= -a || s >= Length + d) return 0f;
            return s < -b ? math.smoothstep(-a, -b, s) : s > Length + c ? 1f - math.smoothstep(Length + c, Length + d, s) : 1f;
        }

        /// <summary>Where a driver who keeps <paramref name="lat"/> on the open road drives at <paramref name="s"/>.</summary>
        public float Line(float s, float lat) => math.lerp(lat, FreeMid, Over(s));

        /// <summary>A point on the road led round the closed lane (unchanged away from the works).</summary>
        public double2 Round(double2 p)
        {
            if (math.distancesq(p, Mid) > (double)Reach * Reach || !Project(p, out float s, out float lat, Half + 2f)) return p;
            float w = Over(s);
            if (w <= 0f) return p;
            var t = Tangent(s);
            return p + new double2(t.y, -t.x) * ((FreeMid - lat) * w);
        }

        /// <summary>The closed area's edge towards the free lane at <paramref name="s"/> (m right of the axis); +∞ outside the works.</summary>
        public float ClosedEdge(float s)
        {
            float outer = OuterEdge;
            if (s < -TaperIn || s > Length + TaperOut) return float.PositiveInfinity;
            return s < 0 ? math.lerp(outer, FreeEdge, 1f + s / TaperIn) : s > Length ? math.lerp(FreeEdge, outer, (s - Length) / TaperOut) : FreeEdge;
        }

        /// <summary>Is a point inside the closed lane (its shoulder too)?</summary>
        public bool Closed(double2 p)
            => Project(p, out float s, out float lat, OuterEdge + 0.5f) && lat > ClosedEdge(s);

        /// <summary>The site's limit for a driver at <paramref name="p"/> going <paramref name="heading"/> (from its limit sign to the sign that ends it); 0 outside.</summary>
        public int LimitAt(double2 p, double2 heading)
        {
            if (!Project(p, out float s, out _, Half + 3f)) return 0;
            bool a = math.dot(heading, Tangent(s)) >= 0;
            return a ? (s >= -LimitAtA && s <= EndA ? Kmh : 0) : (s <= Length + LimitAtB && s >= EndB ? Kmh : 0);
        }
        /// <summary>Where the limit ends for each way: past the other way's stop line.</summary>
        public float EndA => LineB + 12f;
        public float EndB => LineA - 12f;

        /// <summary>What a car may do towards the works at <paramref name="p"/>: <paramref name="vz"/> m/s from the line to the way back in its lane, and
        /// what it can still brake down to it at <paramref name="decel"/> before that; ∞ away from it.</summary>
        public float SpeedCap(float s, bool withAxis, float vz, float decel)
        {
            float to = withAxis ? LineA - s : s - LineB, past = withAxis ? s - (Length + LightAfter * 0.5f + 5f) : LineA - s;
            if (past > 0) return float.PositiveInfinity;
            return math.sqrt(vz * vz + 2f * decel * math.max(0f, to - 5f));
        }

        /// <summary>
        /// What a car <paramref name="v"/> m/s fast may do towards the stop line at <paramref name="s"/> while its light is red: easily down to a stop before it, and in <paramref name="pull"/> how hard it
        /// must brake for that (m/s²). ∞ when even <paramref name="most"/> does not stop it: it drives on, and past the line. LEARNER came at 122 to 150 km/h, needed 5 to 6 m/s² and was
        /// asked whether 5 would do: it slowed for the limit and ran the red light (Fetsund, 31 Dec 2026).
        /// </summary>
        public float RedCap(float s, bool withAxis, float v, float most, out float pull)
        {
            float ahead = (withAxis ? LineA - s : s - LineB) - 2.5f;   // the car's nose before the stop line
            pull = v * v / (2f * math.max(0.5f, ahead));
            if (ahead <= -1.5f || v * v > 2f * most * math.max(0f, ahead) + 1f) { pull = 0f; return float.PositiveInfinity; }
            pull = math.min(pull * 1.1f, most);
            return math.sqrt(math.max(0f, ahead - 0.5f) * 4.4f);
        }

        /// <summary>Speed race cars keep past the works (m/s) and what they brake down to it with (m/s²).</summary>
        public const float RaceSpeed = 17f, RaceBrake = 4f;

        /// <summary>The road as a race car sees it at a point of its middle line (<paramref name="tangent"/>: the way it drives): the middle's shift to
        /// the right into the free lane, the half width left there, and the speed for it; false away from the works.</summary>
        public bool Narrow(double2 p, double2 tangent, ref float half, out float shift, out float speed)
        {
            shift = 0f; speed = float.PositiveInfinity;
            if (!Project(p, out float s, out float lat)) return false;
            bool with = math.dot(tangent, Tangent(s)) >= 0;
            float over = Over(s);
            speed = SpeedCap(s, with, RaceSpeed, RaceBrake);
            shift = (FreeMid - lat) * over * (with ? 1f : -1f);
            half = math.lerp(half, FreeWidth * 0.5f, over);
            return over > 0f || !float.IsPositiveInfinity(speed);
        }

        /// <summary>The place a car is put down at instead of a spot between the lights: before the stop line of its own way, in its own lane.</summary>
        public bool PutBack(double2 p, double2 heading, out double2 pos, out double2 dir)
        {
            pos = p; dir = heading;
            if (!Project(p, out float s, out _, Half + 3f) || s < LineA - 1f || s > LineB + 1f) return false;
            bool a = math.dot(heading, Tangent(s)) >= 0;
            float at = a ? LineA - 8f : LineB + 8f;
            pos = At(at, a ? Half * 0.5f : -Half * 0.5f);
            dir = Tangent(at) * (a ? 1 : -1);
            return true;
        }

        // ---- what stands there ----

        /// <summary>The closed lane's usable width between the marker boards and the shoulder's edge.</summary>
        public float Room => 2f * Half + Shoulder - FreeWidth - BoardsIn;
        /// <summary>The loose row's middle and the machines' nearest side, from the free lane's edge.</summary>
        public const float LooseIn = 0.2f, BoardsIn = 0.45f;

        /// <summary>The solids: nothing nearer the free lane than the row of boards and cones, the lights beyond the shoulders.</summary>
        public List<WorksBox> Solids()
        {
            var l = new List<WorksBox>(10);
            float inner = FreeEdge + BoardsIn, mid = inner + Room * 0.5f;
            void Add(WorksSolid k, float s, float halfLength, float width, float height)
            {
                float w = math.min(width, Room);
                l.Add(new WorksBox { Kind = k, S = s, Lat = k == WorksSolid.BarrierIn || k == WorksSolid.BarrierOut || k == WorksSolid.Panel ? mid : math.max(inner + w * 0.5f, mid), HalfLength = halfLength, HalfWidth = w * 0.5f, Height = height });
            }
            Add(WorksSolid.Panel, 3.5f, 1.4f, 2.2f, 3f);
            Add(WorksSolid.BarrierIn, 7f, 0.15f, 9f, 1.1f);
            Add(WorksSolid.Truck, 14.5f, 4f, 2.4f, 2.9f);
            // on a short site the roller stays away
            if (Length >= 60f) Add(WorksSolid.Roller, Length - 12f, 1.3f, 1.3f, 2.4f);
            Add(WorksSolid.Heap, 23f, 2f, 2.6f, 1.2f);
            Add(WorksSolid.Excavator, 29f, 1.7f, 2f, 2.7f);
            Add(WorksSolid.BarrierOut, Length - 1.5f, 0.15f, 9f, 1.1f);
            l.Add(new WorksBox { Kind = WorksSolid.LightA, S = -LightBefore, Lat = VergeLat, HalfLength = 0.5f, HalfWidth = 0.4f, Height = 0.7f });
            l.Add(new WorksBox { Kind = WorksSolid.LightB, S = Length + LightAfter, Lat = -VergeLat, HalfLength = 0.5f, HalfWidth = 0.4f, Height = 0.7f });
            return l;
        }

        /// <summary>The middle of the lights' stands beside the road.</summary>
        public float VergeLat => OuterEdge + 0.7f;
        /// <summary>Where the widest shoulder ends.</summary>
        public float OuterEdge => WidestHalf + RoadConstants.ShoulderOf(WidestHalf);

        /// <summary>The dug-up stretch (m along the axis; between the excavator's arm and the far barrier) and its sides (m right of the axis).</summary>
        public float PatchFrom => 31.5f;
        public float PatchTo => Length >= 60f ? Length - 16f : Length - 4f;
        public float PatchIn => FreeEdge + BoardsIn + 0.15f;
        public float PatchOut => math.min(Half - 0.1f, PatchIn + 1.7f);

        /// <summary>
        /// Boards and cones: 906 boards over both narrowings (N301: at least three, their stripes falling towards the side to pass on), and beside the
        /// works a row at most 6 m apart (50 km/h and less, fig. 3.2.8), cones with a board at every third place.
        /// </summary>
        public List<WorksLoose> Loose()
        {
            var l = new List<WorksLoose>(40);
            for (int k = 0; k < 5; k++) { float s = -TaperIn + 1f + k * (TaperIn - 1f) / 5f; l.Add(new WorksLoose { Board = true, S = s, Lat = ClosedEdge(s) + LooseIn }); }
            int n = (int)math.ceil(Length / 5f);
            for (int k = 0; k <= n; k++) l.Add(new WorksLoose { Board = k % 3 == 0, S = Length * k / n, Lat = FreeEdge + LooseIn });
            for (int k = 1; k <= 3; k++) { float s = Length + k * 5f; l.Add(new WorksLoose { Board = true, S = s, Lat = ClosedEdge(s) + LooseIn }); }
            return l;
        }

        /// <summary>The two lights as plants of the game's own signals, one at each end: group 0 lets A through, group 1 B, half a cycle apart.</summary>
        public void MakeLights()
        {
            Timing = SignalTiming.Shuttle(RoadworksRules.Green, RoadworksRules.Clearing(Between, Kmh));
            float offset = SignalCycle.Offset(Id) / SignalCycle.Cycle * Timing.Cycle;
            TrafficPlant Make(long id, int group, float light, float line, int way)
            {
                double2 at = At(light, way * VergeLat), dir = Tangent(line) * way, right = new double2(dir.y, -dir.x);
                var p = new TrafficPlant { Id = id, Kind = PlantKind.Cycle, Use = Use, Centre = at, Offset = offset, Timing = Timing };
                var pole = new SignalPole { Id = id, Position = new Utm33(at.x, at.y), ToRoad = -right };
                pole.Heads.Add(new PlacedHead { Kind = SignalHeadKind.Main, Lamps = 3, Group = group, Facing = -dir });
                p.Poles.Add(pole);
                p.Lines.Add(new StopLine { Point = At(line, 0f), Dir = dir, Half = OuterEdge, Group = group });
                return p;
            }
            LightA = Make(Id, 0, -LightBefore, LineA, 1);
            LightB = Make(Id + 1, 1, Length + LightAfter, LineB, -1);
        }
    }
}
