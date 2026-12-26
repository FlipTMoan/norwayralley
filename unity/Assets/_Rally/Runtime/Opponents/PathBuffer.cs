using System;
using Rally.Core;
using Rally.Track;
using Rally.Vehicle;
using Unity.Mathematics;

namespace Rally.Opponents
{
    /// <summary>
    /// An AI car's road ahead (tasks/plan_20261218_ai_opponents.md §3.1–3.3): the stage line resampled every <see cref="Step"/> m in a
    /// ring of <see cref="Capacity"/> samples (≈ 1.6 km) from a little behind the car to ~1 km ahead, with the racing line inside the
    /// drawn road (<see cref="RacingLine"/>) and the speed it may carry (<see cref="SpeedProfile"/>). It is built one sector
    /// (<see cref="SectorSamples"/>) per <see cref="Advance"/> call, so a long stage costs nothing up front and the endless stage just
    /// keeps going. Sample i is at S = i · Step on the stage line; positions are world xz (shift them on a FloatingOrigin rebase).
    /// </summary>
    public sealed class PathBuffer
    {
        public const float Step = 2.5f;
        public const int Capacity = 640;
        public const int SectorSamples = 200;
        /// <summary>The racing line is relaxed again this far back into the last sector, so sectors join without a kink.</summary>
        public const int Overlap = 40;
        /// <summary>Built ahead of the car (m); a sector is added once less than this is left.</summary>
        public const float Ahead = 900f;
        /// <summary>Kept behind the car (m).</summary>
        public const float Behind = 120f;

        StageRoute route;
        /// <summary>The carriageway's half width at a world xz (the drawn road, NVDB width); null or ≤ 0: the stage's <see cref="StageRoute.RoadWidth"/>.</summary>
        public Func<float2, float> HalfAt;
        /// <summary>The surface at a world xz (the drawn road); null, or not a road surface: the stage line's own.</summary>
        public Func<float2, Surface> SurfaceAt;
        /// <summary>Where a lane is closed ahead (roadworks): the road's middle moves <paramref name="shift"/> m to the right of the tangent, its
        /// <paramref name="half"/> width shrinks and <paramref name="speed"/> caps the profile (m/s); false where the road is open.</summary>
        public delegate bool Narrowing(float2 centre, float2 tangent, ref float half, out float shift, out float speed);
        public Narrowing Narrow;
        /// <summary>
        /// The height of the road the line runs on at a point, along a direction: the deck on a bridge, the floor in a tunnel, else the ground road; the one nearest
        /// <paramref name="near"/> (the height a moment before; NaN: not known). NaN: no road loaded there. The stage line's own height is the terrain's: over Fetsund bru the river's,
        /// so the AI cars that were not beside the player drove under the bridge (owner 2026-12-26), and over the mountain at a tunnel.
        /// </summary>
        public delegate float Level(float2 centre, float2 tangent, float near);
        public Level LevelAt;
        readonly bool[] levelled = new bool[Capacity];
        public CarSpec Spec;
        public Tyres Tyres;
        public WinterRoad Winter;
        /// <summary>The sand in the wheel tracks where the player is (Core/RoadGrit), as <see cref="Winter"/>.</summary>
        public float Grit;
        /// <summary>Share of the grip limit the profile asks for (plan §2.3: NORMAL 0.86–0.93).</summary>
        public float Skill = 0.9f;
        /// <summary>0: with something in hand. 1 (HARD): brakes later and takes crests faster (<see cref="SpeedProfile.BrakeUse"/>, <see cref="SpeedProfile.CrestUse"/>).</summary>
        public float Attack;
        /// <summary>Kept from the road's edge, beyond the car's half width (m; plan §3.2).</summary>
        public float Margin = 0.5f;

        readonly float2[] centre = new float2[Capacity], tangent = new float2[Capacity];
        readonly float[] roadY = new float[Capacity], half = new float[Capacity], offset = new float[Capacity], kappa = new float[Capacity];
        readonly float[] vLim = new float[Capacity], vMax = new float[Capacity], brake = new float[Capacity];
        readonly Surface[] surface = new Surface[Capacity];
        int lo, hi;      // valid global sample indices [lo, hi)
        int last = -1;   // the stage line's last sample index (its end), -1 = not known yet
        int cursor;      // the stage sample the last lookup found (lookups go forward)

        public StageRoute Route => route;
        /// <summary>The road the stage line was made from: the centre line follows it (null: the stage line itself).</summary>
        public RoadLine Road;
        int roadI = -1;      // the sample whose place on the road is known,
        double roadR;        // and that place (m along the road)
        public float Length => route != null ? route.Length : 0f;
        /// <summary>First and one-past-last built sample.</summary>
        public int Lo => lo;
        public int Hi => hi;
        /// <summary>Metres of line built (the end of the buffer).</summary>
        public float BuiltTo => (hi - 1) * Step;
        /// <summary>Sectors built since <see cref="Reset"/> (the profile's work, for the frame probe and the tests).</summary>
        public int Sectors { get; private set; }

        public PathBuffer(StageRoute route) { this.route = route; }

        /// <summary>Half the car's width as the corridor keeps it (m); the corridor is ±(half − CarHalf − <see cref="Margin"/>).</summary>
        public float CarHalf => Spec.Track > 0f ? math.max(Spec.Body.x * 0.5f, Spec.Track * 0.5f + 0.1f) : 0.9f;

        /// <summary>The endless stage grows into a new StageRoute with the same start: keep what is built, read the rest from it.</summary>
        public void SetRoute(StageRoute r, RoadLine road = null)
        {
            if (road != null) Road = road;
            if (r == route) return;
            route = r;
            last = -1;
            cursor = 0;
        }

        /// <summary>Start afresh at <paramref name="s"/> and build everything needed there (several sectors at once: a start, not a frame).</summary>
        public void Reset(float s)
        {
            lo = hi = math.max(0, (int)math.floor((s - Behind) / Step));
            last = -1; cursor = 0; Sectors = 0; roadI = -1;
            while (Advance(s)) { }
        }

        /// <summary>Drop what is behind <paramref name="s"/> and build one more sector if less than <see cref="Ahead"/> is left; true when it built one.</summary>
        public bool Advance(float s)
        {
            int keep = math.max(0, (int)math.floor((s - Behind) / Step));
            if (keep > lo) lo = math.min(keep, hi);
            if (route == null || route.Samples.Length < 2) return false;
            int end = LastIndex();
            if (hi > end || BuiltTo >= s + Ahead) return false;
            int room = Capacity - (hi - lo);
            int n = math.min(math.min(SectorSamples, room), end + 1 - hi);
            if (n <= 0) return false;
            Build(hi, n);
            return true;
        }

        int LastIndex()
        {
            if (last < 0) last = (int)math.floor(route.Length / Step);
            return last;
        }

        /// <summary>Move every position by −<paramref name="delta"/> (FloatingOrigin.Rebased).</summary>
        public void Shift(float2 delta)
        {
            for (int i = 0; i < Capacity; i++) centre[i] -= delta;
        }

        static int R(int i) => i % Capacity;

        void Build(int from, int n)
        {
            float carHalf = CarHalf;
            for (int i = from; i < from + n; i++)
            {
                int r = R(i);
                Sample(math.min(i * Step, route.Length), out centre[r], out tangent[r], out roadY[r], out surface[r]);
            }
            if (Road != null) FollowRoad(from, n);
            for (int i = from; i < from + n; i++)
            {
                int r = R(i);
                var lineSurface = surface[r];
                float h = HalfAt != null ? HalfAt(centre[r]) : 0f;
                half[r] = h > 0f ? h : route.RoadWidth;
                var sf = SurfaceAt != null ? SurfaceAt(centre[r]) : lineSurface;
                surface[r] = sf == Surface.Asphalt || sf == Surface.Gravel ? sf : lineSurface;
                offset[r] = 0f;
            }
            hi = from + n;
            for (int i = from; i < hi; i++) levelled[R(i)] = false;
            LevelRoad(from, hi);
            Sectors++;
            int a = math.max(lo, from - Overlap);
            RacingLine.Relax(this, a, hi, carHalf + Margin);
            SpeedProfile.Limits(this, math.max(lo, a - 4), hi);
            SpeedProfile.Envelope(this, lo, hi);
        }

        void LevelRoad(int from, int to)
        {
            if (LevelAt == null) return;
            for (int i = math.max(from, lo); i < math.min(to, hi); i++)
            {
                if (levelled[R(i)]) continue;
                float y = LevelAt(centre[R(i)], tangent[R(i)], i > lo && levelled[R(i - 1)] ? roadY[R(i - 1)] : float.NaN);
                if (float.IsNaN(y)) continue;
                roadY[R(i)] = y; levelled[R(i)] = true;
            }
        }

        /// <summary>The road's height from <paramref name="s"/> on for the next 25 m where the roads were not loaded yet when the sector was built (once a frame).</summary>
        public void LevelNear(float s)
        {
            int i = Clamp((int)math.floor(s / Step) - 1);
            LevelRoad(i, i + 11);
        }

        /// <summary>
        /// The centre points of samples [from, from + n) moved onto the road (<see cref="RoadLine"/>), rounded a little (two [1 2 1] passes: a
        /// polyline corner becomes about R 4 m, 1.4 m inside a right angle), and the tangents from them.
        /// </summary>
        void FollowRoad(int from, int n)
        {
            if (roadI < 0) { roadI = from; roadR = MeetAt(from, 0.0, Road.Length, Road.Length * from * Step / math.max(1f, route.Length), out double r0) ? r0 : from * Step; }
            int end = from + n - 1, stop = math.min(LastIndex(), end + 160), at = roadI; double r = roadR;
            for (int i = from; i <= stop; i++)
            {
                double ds = (i - at) * Step;
                if (i <= at || !MeetAt(i, r + 0.5 * ds, r + 2.5 * ds + 30.0, r + ds, out double m)) continue;
                Place(at, r, i, m, from, end, ref at, ref r);
                if (i >= end) break;
            }
            if (at < end) Place(at, r, end, math.min(Road.Length, r + (end - at) * Step), from, end, ref at, ref r);   // no meeting ahead: on at the stage's pace
            for (int pass = 0; pass < 2; pass++)
            {
                var prev = from > lo ? centre[R(from - 1)] : centre[R(from)];
                for (int i = from; i < end; i++) { var c = centre[R(i)]; centre[R(i)] = 0.25f * prev + 0.5f * c + 0.25f * centre[R(i + 1)]; prev = c; }
            }
            for (int i = from; i <= end; i++)
            {
                var d = centre[R(math.min(end, i + 1))] - centre[R(i > lo ? i - 1 : i)];
                tangent[R(i)] = math.normalizesafe(d, tangent[R(i)]);
            }
        }

        bool MeetAt(int i, double from, double to, double expect, out double r)
        {
            Sample(math.min(i * Step, route.Length), out var xz, out var dir, out _, out _);
            var u = FloatingOrigin.ToUtm(xz);
            return Road.Meet(new double2(u.E, u.N), dir, from, to, expect, out r);
        }

        /// <summary>Samples a..b lie on the road from ra to rb, evenly; those in [from, end] get their points, and the last of them is remembered.</summary>
        void Place(int a, double ra, int b, double rb, int from, int end, ref int at, ref double r)
        {
            for (int i = math.max(a, from); i <= math.min(b, end); i++)
            {
                double ri = math.lerp(ra, rb, b > a ? (double)(i - a) / (b - a) : 0.0);
                var q = Road.Point(ri);
                centre[R(i)] = FloatingOrigin.ToWorldXZ(new Utm33(q.x, q.y));
                roadI = i; roadR = ri;
            }
            at = b; r = rb;
        }

        /// <summary>The stage line at <paramref name="s"/>: world xz, direction, graded height and the line's surface (linear between samples).</summary>
        void Sample(float s, out float2 xz, out float2 dir, out float y, out Surface sf)
        {
            var smp = route.Samples;
            int k = math.clamp(cursor, 0, smp.Length - 2);
            if (smp[k].S > s) k = 0;
            while (k < smp.Length - 2 && smp[k + 1].S < s) k++;
            cursor = k;
            ref var a = ref smp[k]; ref var b = ref smp[k + 1];
            float t = math.saturate((s - a.S) / math.max(1e-4f, b.S - a.S));
            xz = FloatingOrigin.ToWorldXZ(new Utm33(a.E + (b.E - a.E) * t, a.N + (b.N - a.N) * t));
            var d = new float2((float)(b.E - a.E), (float)(b.N - a.N));
            float l = math.length(d);
            dir = l > 1e-4f ? d / l : new float2(0f, 1f);
            y = math.lerp(a.Carriageway, b.Carriageway, t);
            sf = t < 0.5f ? a.Surface : b.Surface;
        }

        // ---- the racing line and the profile read and write these (same assembly) ----

        internal float2 Centre(int i) => centre[R(i)];
        internal float2 Tangent(int i) => tangent[R(i)];
        internal float2 Right(int i) { var t = tangent[R(i)]; return new float2(t.y, -t.x); }
        internal float Half(int i) => half[R(i)];
        internal ref float Offset(int i) => ref offset[R(i)];
        internal ref float Kappa(int i) => ref kappa[R(i)];
        internal ref float VLim(int i) => ref vLim[R(i)];
        internal ref float VMax(int i) => ref vMax[R(i)];
        internal ref float BrakeAt(int i) => ref brake[R(i)];
        internal float RoadY(int i) => roadY[R(i)];
        internal Surface SurfaceOf(int i) => surface[R(i)];
        /// <summary>The racing line's point of sample i (world xz).</summary>
        public float2 LinePoint(int i) => centre[R(i)] + Right(i) * offset[R(i)];

        // ---- lookups ----

        int Clamp(int i) => math.clamp(i, lo, math.max(lo, hi - 1));

        /// <summary>A point of the path at <paramref name="s"/> m (clamped to what is built).</summary>
        public PathPoint At(float s)
        {
            float f = s / Step;
            int i = Clamp((int)math.floor(f)), j = Clamp(i + 1);
            float t = j > i ? math.saturate(f - i) : 0f;
            var ta = Tangent(i); var tb = Tangent(j);
            var tan = math.normalizesafe(math.lerp(ta, tb, t), ta);
            var at = new PathPoint
            {
                S = s,
                Line = math.lerp(LinePoint(i), LinePoint(j), t),
                Centre = math.lerp(Centre(i), Centre(j), t),
                Tangent = tan,
                RoadY = math.lerp(RoadY(i), RoadY(j), t),
                Half = math.lerp(Half(i), Half(j), t),
                Offset = math.lerp(offset[R(i)], offset[R(j)], t),
                Speed = math.lerp(vMax[R(i)], vMax[R(j)], t),
                Limit = math.lerp(vLim[R(i)], vLim[R(j)], t),
                Kappa = math.lerp(kappa[R(i)], kappa[R(j)], t),
                Surface = SurfaceOf(t < 0.5f ? i : j),
                Grade = j > i ? (RoadY(j) - RoadY(i)) / Step : 0f,
                Stretch = j > i ? math.max(0.2f, math.distance(LinePoint(i), LinePoint(j)) / Step) : 1f,
            };
            if (Narrow != null && Narrow(at.Centre, tan, ref at.Half, out float shift, out float speed))
            {
                var right = new float2(tan.y, -tan.x);
                float lim = math.max(0f, at.Half - CarHalf - Margin);
                at.Centre += right * shift;
                at.Offset = math.clamp(at.Offset - shift, -lim, lim);
                at.Line = at.Centre + right * at.Offset;
                at.Speed = math.min(at.Speed, speed);
            }
            return at;
        }

        /// <summary>The speed the profile allows at <paramref name="s"/> (m/s).</summary>
        public float SpeedAt(float s)
        {
            float f = s / Step;
            int i = Clamp((int)math.floor(f)), j = Clamp(i + 1);
            float v = math.lerp(vMax[R(i)], vMax[R(j)], j > i ? math.saturate(f - i) : 0f), half = 0f;
            return Narrow != null && Narrow(Centre(i), Tangent(i), ref half, out _, out float speed) ? math.min(v, speed) : v;
        }

        /// <summary>
        /// Follow a car (the player) along the line: its metre from its last one (<paramref name="s"/>; NaN: a new start, at the stage's
        /// start when it stands there, else at <paramref name="found"/>). A stage may pass its own start or cross itself (an endless one in a
        /// town does): the nearest point of the whole line then jumps to another lap, this does not.
        /// </summary>
        public float Follow(float2 xz, float s, float found)
        {
            if (float.IsNaN(s))
            {
                Reset(0f);
                float s0 = NearestS(xz, 0f, out float d);
                if (d < 15f) return s0;
                Reset(found);
                return NearestS(xz, found, out _);
            }
            Advance(s);
            return NearestS(xz, s, out _);
        }

        /// <summary>
        /// Metres along the stage line of the centre-line point nearest <paramref name="xz"/>, searched from <paramref name="guess"/>
        /// −20 / +40 m (a car moves forward; a hairpin's other leg a few metres away is never taken for this one).
        /// </summary>
        public float NearestS(float2 xz, float guess, out float distance)
        {
            int a = Clamp((int)math.floor((guess - 20f) / Step)), b = Clamp((int)math.ceil((guess + 40f) / Step));
            float best = float.MaxValue, bestS = guess;
            for (int i = a; i < b; i++)
            {
                var p = Centre(i); var q = Centre(i + 1);
                var d = q - p; float l2 = math.lengthsq(d);
                float t = l2 > 1e-6f ? math.saturate(math.dot(xz - p, d) / l2) : 0f;
                float dist = math.lengthsq(p + d * t - xz);
                if (dist < best) { best = dist; bestS = (i + t) * Step; }
            }
            distance = best < float.MaxValue ? math.sqrt(best) : float.PositiveInfinity;
            return bestS;
        }
    }

    /// <summary>One point of a <see cref="PathBuffer"/>.</summary>
    public struct PathPoint
    {
        public float S;
        /// <summary>The racing line (world xz) and the stage line's centre under it.</summary>
        public float2 Line, Centre;
        public float2 Tangent;
        public float RoadY, Half, Offset;
        /// <summary>The profile's speed (braking envelope included) and the bend's own limit (m/s).</summary>
        public float Speed, Limit;
        public float Kappa;
        public Surface Surface;
        /// <summary>The road's grade here (rise per metre) and the racing line's length per metre of stage line (&lt; 1 inside a bend).</summary>
        public float Grade, Stretch;
        public float Yaw => math.atan2(Tangent.x, Tangent.y);
    }
}
