using Rally.Core;
using Unity.Mathematics;

namespace Rally.World
{
    /// <summary>
    /// A worked field: a strip of land measured along its rows (u) and across them (v) from <see cref="Origin"/>. Its two ends follow the real edges: at
    /// <see cref="Rows"/> even steps of v the field runs from <see cref="Ends"/>.x to .y (<see cref="FarmPlanner"/> grew them wholly inside the open land).
    /// </summary>
    public sealed class FarmField
    {
        public const int Rows = 48;
        public long Id;
        /// <summary>EPSG:25833 of u = v = 0.</summary>
        public double2 Origin;
        /// <summary>The rows' direction (E, N), and across them (its left).</summary>
        public float2 U, V;
        public float VMin, VStep;
        public readonly float2[] Ends = new float2[Rows];
        public Crop Crop;
        public float Height;
        public float VMax => VMin + VStep * (Rows - 1);

        public double2 At(float u, float v) => Origin + (double2)(U * u + V * v);
        public float2 Local(double2 p) { var d = (float2)(p - Origin); return new float2(math.dot(d, U), math.dot(d, V)); }

        /// <summary>The field's ends at a v (between two rows: linear).</summary>
        public float2 EndsAt(float v)
        {
            float f = math.clamp((v - VMin) / VStep, 0f, Rows - 1.001f); int i = (int)f;
            return math.lerp(Ends[i], Ends[i + 1], f - i);
        }

        /// <summary>Metres inside the field (negative: outside).</summary>
        public float Inside(double2 p)
        {
            var q = Local(p); var e = EndsAt(q.y);
            return math.min(math.min(q.x - e.x, e.y - q.x), math.min(q.y - VMin, VMax - q.y));
        }

        public float AreaM2 { get { float a = 0; for (int i = 0; i + 1 < Rows; i++) a += VStep * 0.5f * (Ends[i].y - Ends[i].x + Ends[i + 1].y - Ends[i + 1].x); return a; } }
        /// <summary>The radius of a circle round <see cref="Origin"/> that holds the field.</summary>
        public float Reach { get { float r = 0; for (int i = 0; i < Rows; i++) { float v = VMin + i * VStep; r = math.max(r, math.max(math.length(new float2(Ends[i].x, v)), math.length(new float2(Ends[i].y, v)))); } return r; } }
    }

    /// <summary>A machine's measures on a job: how wide it works, how fast it goes, how many times over the field, and where its tool is before the turning point of the machine (negative: behind it).</summary>
    public struct WorkGang
    {
        public float Width, Speed, Tool; public int Passes;

        public static WorkGang For(FarmJob job, float areaM2) => job switch
        {
            // Three furrows on a small field, four on a big one; harrowed three times, sown and rolled.
            FarmJob.Plough => new WorkGang { Width = areaM2 < 25000 ? 1.2f : 1.6f, Speed = 1.6f, Tool = -3.6f, Passes = 1 },
            FarmJob.Harrow => new WorkGang { Width = 4f, Speed = 2.2f, Tool = -3.4f, Passes = 5 },
            FarmJob.Combine => new WorkGang { Width = 3.6f, Speed = 0.95f, Tool = 2.7f, Passes = 1 },
            FarmJob.Mow => new WorkGang { Width = 2.8f, Speed = 2.2f, Tool = -2.6f, Passes = 1 },
            _ => new WorkGang { Width = 3.6f, Speed = 1.4f, Tool = -4.2f, Passes = 1 },
        };
    }

    /// <summary>Where a machine is on its field.</summary>
    public struct MachinePose
    {
        /// <summary>Field coordinates (u, v) of the turning point, and its heading (rad from +u towards +v).</summary>
        public float2 Pos; public float Heading;
        public int Row, Pass;
        /// <summary>+1 along u, −1 back.</summary>
        public float Dir;
        /// <summary>Turning on the headland, the tool lifted.</summary>
        public bool Turning;
        /// <summary>0..1 through the turn (the reversible plough rolls over in its middle).</summary>
        public float Turn;
        /// <summary>The work has come to here on the row (u at the tool).</summary>
        public float ToolU;
    }

    /// <summary>
    /// The way of a machine over a field: up one row, a loop on the headland, down the next (the reversible plough and the combine both work beside the last
    /// pass). <see cref="At"/> gives its place for the seconds of driving done, so the scene's clock alone decides it. The ends (<see cref="Headland"/>) and a
    /// strip along the outer rows (<see cref="Side"/>) are left for the turns; the loop stays inside the field.
    /// </summary>
    public sealed class FieldPath
    {
        /// <summary>The turning circle (m), the headland it needs with a machine's length in front, and the strip along the outer rows.</summary>
        public const float Radius = 5.5f, Headland = 22f, Side = 7f, TurnSpeed = 1.7f;

        public readonly WorkGang Gang;
        public readonly int Count;
        readonly float first;
        readonly float2[] work;     // each row's worked u from .. to
        readonly float2[] run;      // how far the machine drives before it turns at the low and the high end
        readonly double[] from;     // seconds at the start of each row, and the end
        readonly float turnLength, turnA, turnX;

        public FieldPath(FarmField f, FarmJob job)
        {
            Gang = WorkGang.For(job, f.AreaM2);
            float w = Gang.Width, v0 = f.VMin + Side, v1 = f.VMax - Side;
            Count = math.max(1, (int)math.floor((v1 - v0) / w));
            first = v0 + ((v1 - v0) - Count * w) * 0.5f + w * 0.5f;
            work = new float2[Count]; run = new float2[Count]; from = new double[Count + 1];
            for (int i = 0; i < Count; i++)
            {
                float v = first + i * w;
                float2 a = f.EndsAt(v - w * 0.5f), b = f.EndsAt(v + w * 0.5f);
                var e = new float2(math.max(a.x, b.x) + Headland, math.min(a.y, b.y) - Headland);
                if (e.y < e.x) e = (e.x + e.y) * 0.5f;
                work[i] = e;
            }
            float half = math.min(w * 0.5f + Radius, 1.999f * Radius);
            turnA = math.acos(half / (2f * Radius)); turnX = 2f * Radius * math.sin(turnA);
            turnLength = Radius * (math.PI + 4f * turnA);
            double t = 0;
            for (int i = 0; i < Count; i++)
            {
                // It drives on until the tool is out of the row, and to where the next row begins when that lies further out.
                float2 e = work[i], n = work[math.min(i + 1, Count - 1)], p = work[math.max(i - 1, 0)];
                bool up = i % 2 == 0;
                run[i] = up ? new float2(math.min(e.x, p.x), math.max(e.y, n.y)) : new float2(math.min(e.x, n.x), math.max(e.y, p.y));
                from[i] = t;
                t += (run[i].y - run[i].x) / Gang.Speed + turnLength / TurnSpeed;
            }
            from[Count] = t;
        }

        /// <summary>The driving the whole job takes (s).</summary>
        public double Seconds => from[Count] * Gang.Passes;
        public float RowV(int row) => first + row * Gang.Width;
        public float2 WorkOf(int row) => work[row];
        /// <summary>The seconds of driving when the machine passes u on a row of its first pass.</summary>
        public double When(int row, float u) => from[row] + (row % 2 == 0 ? u - run[row].x : run[row].y - u) / Gang.Speed;

        /// <summary>A pass from the other side works the rows the other way round, so the machine never drives back empty.</summary>
        public MachinePose At(double seconds)
        {
            double all = from[Count];
            int pass = (int)math.clamp(math.floor(seconds / all), 0, Gang.Passes - 1);
            double t = math.clamp(seconds - pass * all, 0.0, all - 0.001);
            bool back = pass % 2 == 1;
            if (back) t = all - 0.001 - t;
            int lo = 0, hi = Count - 1;
            while (lo < hi) { int mid = (lo + hi + 1) / 2; if (from[mid] <= t) lo = mid; else hi = mid - 1; }
            float dir = lo % 2 == 0 ? 1f : -1f, v = RowV(lo), len = run[lo].y - run[lo].x;
            float d = (float)(t - from[lo]) * Gang.Speed;
            var m = new MachinePose { Row = lo, Pass = pass, Dir = back ? -dir : dir };
            if (d <= len || lo == Count - 1)
            {
                d = math.min(d, len);
                float u = dir > 0f ? run[lo].x + d : run[lo].y - d;
                m.Pos = new float2(u, v); m.Heading = m.Dir > 0f ? 0f : math.PI;
                m.ToolU = math.clamp(u + m.Dir * Gang.Tool, work[lo].x, work[lo].y);
                return m;
            }
            float s = (float)((t - from[lo] - len / Gang.Speed) * TurnSpeed);
            Loop(s, out var q, out float h);
            float edge = dir > 0f ? run[lo].y : run[lo].x;
            m.Turning = true; m.Turn = back ? 1f - s / turnLength : s / turnLength;
            m.Pos = new float2(edge + dir * q.x, v + q.y);
            m.Heading = dir > 0f ? h : math.PI - h;
            if (back) m.Heading += math.PI;
            m.ToolU = dir > 0f ? work[lo].y : work[lo].x;
            return m;
        }

        /// <summary>The loop from (0, 0) heading +x to (0, width) heading −x: out to the side, round, and back in (three arcs of <see cref="Radius"/>).</summary>
        void Loop(float s, out float2 p, out float heading)
        {
            float a = turnA, R = Radius, w = Gang.Width, l1 = R * a, l2 = R * (math.PI + 2f * a);
            if (s < l1) { float t = s / R; p = new float2(math.sin(t), math.cos(t) - 1f) * R; heading = -t; return; }
            var c = new float2(turnX, w * 0.5f);
            if (s < l1 + l2)
            {
                float t = -a + (s - l1) / R;   // the heading, turning left
                p = c + R * new float2(math.sin(t), -math.cos(t)); heading = t; return;
            }
            float r = math.min((s - l1 - l2) / R, a), g = math.PI + a - r;
            p = new float2(0f, w + R) + R * new float2(-math.sin(g), math.cos(g)); heading = g;
        }
    }
}
