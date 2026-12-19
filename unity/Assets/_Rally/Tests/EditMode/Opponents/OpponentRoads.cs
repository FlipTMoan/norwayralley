using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using Rally.Core;
using Rally.Opponents;
using Rally.Track;
using Rally.Vehicle;
using Unity.Mathematics;

namespace Rally.Tests.Edit.Opponents
{
    /// <summary>
    /// Roads for the AI driver's tests (plan §8.1): synthetic courses built from straights and arcs (R 100/50/25 m, a hairpin, an
    /// S-bend), a crest, and the three real stage lines of Fixtures/race_routes.txt (make_race_routes.py). Each is a StageRoute with
    /// its graded heights and surfaces, and a <see cref="LineGround"/>: the road's height and its lift across it, level beside it.
    /// </summary>
    public static class OpponentRoads
    {
        /// <summary>
        /// The ground of a stage line alone: the graded road height of the nearest point and the ribbon's lift (RoadConstants.SurfaceLift)
        /// across it, the road's surface out to its half width + 1 m, Offroad beyond. One road query per point (the last is kept: the car
        /// asks the height and the surface of the same wheel point).
        /// </summary>
        public sealed class LineGround : IGround
        {
            public StageRoute Route;
            float2 lastXz = new float2(float.NaN, float.NaN);
            RouteQuery last;

            RouteQuery Q(float2 xz)
            {
                if (!xz.Equals(lastXz)) { last = Route.Nearest(xz, 40f); lastXz = xz; }
                return last;
            }

            public float HeightAt(float2 xz) { var q = Q(xz); return q.RoadY + RoadConstants.SurfaceLift(q.Distance, Route.RoadWidth); }
            public Surface SurfaceAt(float2 xz) { var q = Q(xz); return q.Distance <= Route.RoadWidth + 1f ? q.Surface : Surface.Offroad; }
            public WaterSample WaterAt(float2 xz) => WaterSample.Dry;
            public bool IsLoaded(float2 xz) => true;
        }

        public sealed class Road
        {
            public string Name;
            public StageRoute Route;
            public LineGround Ground;
            public float Half;
        }

        /// <summary>A course: (length m, radius m; + right, − left, 0 straight) pieces from the origin heading north, points every 2 m.</summary>
        public static List<float2> Course(params (float length, float radius)[] pieces)
        {
            var pts = new List<float2> { float2.zero };
            var p = float2.zero; float yaw = 0f;
            foreach (var (length, radius) in pieces)
            {
                int n = math.max(1, (int)math.ceil(length / 2f));
                float ds = length / n;
                for (int k = 0; k < n; k++)
                {
                    if (radius != 0f) yaw += ds / radius;
                    p += CarSim.Forward(yaw) * ds;
                    pts.Add(p);
                }
            }
            return pts;
        }

        /// <summary>The bends course: R 100 right, R 50 left, R 25 right, a hairpin (R 12, 180°) left, an S-bend (R 40), with straights between.</summary>
        public static List<float2> Bends() => Course(
            (300f, 0f), (math.PI / 2f * 100f, 100f), (200f, 0f), (math.PI / 2f * 50f, -50f), (200f, 0f), (math.PI / 2f * 25f, 25f),
            (200f, 0f), (math.PI * 12f, -12f), (200f, 0f), (math.PI / 3f * 40f, 40f), (math.PI / 3f * 40f, -40f), (300f, 0f));

        public static Road Make(string name, IReadOnlyList<float2> pts, float half, Func<int, float> height = null, Func<int, Surface> surface = null)
        {
            var utm = new List<Utm33>(pts.Count);
            foreach (var p in pts) utm.Add(FloatingOrigin.ToUtm(p));
            var route = new StageRoute(utm, new FlatGround(), name, "test", half, -1f, Surface.Gravel);
            for (int i = 0; i < route.Samples.Length; i++)
            {
                ref var s = ref route.Samples[i];
                s.Y = s.RoadY = height != null ? height(i) : 100f;
                s.HasRoadY = true;
                if (surface != null) s.Surface = surface(i);
            }
            return new Road { Name = name, Route = route, Ground = new LineGround { Route = route }, Half = half };
        }

        public static Road Synthetic(string name, float half = 3f, Surface surface = Surface.Gravel)
            => Make(name, Bends(), half, null, _ => surface);

        /// <summary>A straight with a crest of vertical radius <paramref name="radius"/> m at 500 m: grades of ±<paramref name="grade"/> meet on a parabola.</summary>
        public static Road Crest(float radius = 40f, float grade = 0.15f)
        {
            var pts = Course((1000f, 0f));
            float l = grade * radius;   // half the parabola's length
            return Make("crest", pts, 3f, i =>
            {
                float s = math.abs(pts[i].y - 500f);
                return 150f - (s < l ? s * s / (2f * radius) : l * l / (2f * radius) + (s - l) * grade);
            }, _ => Surface.Asphalt);
        }

        static Dictionary<string, Road> real;

        /// <summary>A real stage line of Fixtures/race_routes.txt: "gravel", "fjord" or "pass".</summary>
        public static Road Real(string name)
        {
            if (real == null)
            {
                real = new Dictionary<string, Road>();
                string dir = Path.Combine(UnityEngine.Application.dataPath, "_Rally/Tests/EditMode/Opponents/Fixtures");
                LoadFixtures(Path.Combine(dir, "race_routes.txt"), real);
            }
            return real[name];
        }

        public static void LoadFixtures(string file, Dictionary<string, Road> into)
        {
            string cur = null; float half = 3f;
            var pts = new List<float2>(); var hs = new List<float>(); var sf = new List<Surface>();
            void Flush()
            {
                if (cur == null) return;
                var h = hs.ToArray(); var s = sf.ToArray();
                into[cur] = Make(cur, new List<float2>(pts), half, i => h[i], i => s[i]);
                pts.Clear(); hs.Clear(); sf.Clear();
            }
            var inv = CultureInfo.InvariantCulture;
            foreach (var line in File.ReadLines(file))
            {
                if (line.StartsWith("route ")) { Flush(); cur = line.Split(' ')[1]; }
                else if (line.StartsWith("half ")) half = float.Parse(line.Substring(5), inv);
                else if (line.StartsWith("p "))
                {
                    var f = line.Split(' ');
                    pts.Add(new float2(float.Parse(f[1], inv), float.Parse(f[2], inv)));
                    hs.Add(float.Parse(f[3], inv));
                    sf.Add(f[4] == "G" ? Surface.Gravel : Surface.Asphalt);
                }
            }
            Flush();
        }

        /// <summary>What a drive of one AI car (physics all the way) gives.</summary>
        public struct Run
        {
            public float Time, OffroadMetres, StuckSeconds, MaxLineError, MaxAir;
            public bool Finished, Wrecked;
        }

        /// <summary>Drive one AI car from S 0 to the end in physics at a fixed dt (tests are exactly repeatable).</summary>
        public static Run Drive(Road road, CarKind kind = CarKind.Volvo240, WinterRoad winter = WinterRoad.Bare, Tyres tyres = Tyres.Summer,
            float skill = 0.9f, float dt = 1f / 60f, float maxSeconds = 900f, Action<OpponentCar> each = null)
        {
            var car = Setup(road, kind, winter, tyres, skill);
            car.Place(0f, road.Ground, true);
            var r = new Run();
            for (float t = 0f; t < maxSeconds && !car.Finished; t += dt)
            {
                car.Step(dt, road.Ground, road.Route, true, false);
                var p = car.Path.At(car.S);
                r.MaxLineError = math.max(r.MaxLineError, math.distance(p.Line, car.State.Pos.xz));
                r.MaxAir = math.max(r.MaxAir, car.State.AirTime);
                each?.Invoke(car);
                r.Time = t + dt;
            }
            r.Finished = car.Finished;
            r.OffroadMetres = car.OffroadMetres;
            r.StuckSeconds = car.StuckSeconds;
            r.Wrecked = car.State.Damage.Wrecked;
            return r;
        }

        /// <summary>Run the kinematic model alone from S 0 to the end (its stage time).</summary>
        public static float DriveKinematic(Road road, CarKind kind = CarKind.Volvo240, WinterRoad winter = WinterRoad.Bare, Tyres tyres = Tyres.Summer,
            float skill = 0.9f, float k = OpponentCar.DefaultK, float dt = 1f / 60f)
        {
            var car = Setup(road, kind, winter, tyres, skill);
            car.K = k;
            car.Place(0f, road.Ground, false);
            float t = 0f;
            for (; t < 3600f && !car.Finished; t += dt) car.Step(dt, road.Ground, road.Route, false, false);
            return t;
        }

        public static OpponentCar Setup(Road road, CarKind kind, WinterRoad winter, Tyres tyres, float skill)
        {
            var car = new OpponentCar(kind, road.Route);
            car.Path.Winter = winter; car.Path.Tyres = tyres; car.Path.Skill = skill;
            return car;
        }
    }
}
