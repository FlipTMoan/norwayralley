using System;
using System.Collections;
using System.Collections.Generic;
using Rally.Core;
using Rally.Geo;
using Rally.World;
using Unity.Mathematics;
using UnityEngine;

namespace Rally.Traffic
{
    /// <summary>What the layer asks of the running game besides the planner's map.</summary>
    public interface IParkedWorld : IParkedMap
    {
        /// <summary>The ground as it is drawn at a point; <paramref name="level"/>: the road surface a street car stands by, else NaN.</summary>
        float Ground(double2 p, float level);
        /// <summary>A lane there is closed for roadworks.</summary>
        bool Closed(double2 p);
    }

    /// <summary>The moment the parked cars are taken from.</summary>
    public struct ParkedScene
    {
        public DateTime Local;
        /// <summary>A race: its road is closed, nobody parks along it.</summary>
        public bool Race;
        /// <summary>The snow cover by height (Core/SnowCover.ShaderParams).</summary>
        public float4 Snow;
        /// <summary>Every spot taken (&amp;parked=all).</summary>
        public bool Full;
        public float DrawM; public int Cap;
    }

    /// <summary>One standing car for <see cref="TrafficView"/>.</summary>
    public struct StillCar { public Vector3 At; public Quaternion Turn; public Vector4 Paint; public float Snow; public byte Type; }

    /// <summary>
    /// The parked cars near the camera (owner 2026-12-26; tasks/plan_20261226_parked_cars.md): the traffic's own models, standing by houses, on car parks and along small streets.
    /// Cells of <see cref="ParkedPlanner.CellM"/> m are planned once each past the drawn range (at most <see cref="StepMs"/> ms a frame) and hold their spots whether taken or not; which are taken
    /// is decided out of sight only, so no car comes or goes while it is seen (a jump of the clock takes them all anew). Each car stands on the drawn ground with its four wheels and is
    /// set again when that ground changes; one that cannot stand there is left out. Nothing here is a GameObject; <see cref="Still"/> is what TrafficView draws.
    /// </summary>
    public sealed class ParkedCars
    {
        /// <summary>Planned this far past the drawn range, and always before the verges' shrubs are planted (VergeLayer.ShrubRadius 260 m): they make room.</summary>
        public const float PlanAhead = 90f, PlanLeast = 280f, Drop = 70f;
        public const double StepMs = 1.0, LoadingMs = 6.0;
        public const int SeatsPerFrame = 8;
        /// <summary>The snow cover from which the snowbanks stand (RoadsideWinterLayer.MinBankCover): nobody parks in one.</summary>
        public const float BankCover = 0.25f;
        /// <summary>As far as a car's four wheels may miss the ground (m), and as steep as it may stand on the drawn ground.</summary>
        public const float MaxTwist = ParkedPlanner.MaxTwist, SeatPitch = 0.17f, SeatRoll = 0.12f, StreetRoll = 0.17f;   // half on the road, half beside it

        /// <summary>Why a car cannot stand on the drawn ground at its place.</summary>
        public enum SeatFault : byte { None, Unknown, Twist, Pitch, Roll, Level }

        public struct Car
        {
            public SeatFault Fault;
            public ParkedSpot Spot;
            public bool Out, Bad, Touching;
            /// <summary>It has been set on the ground; and that ground has changed since (it stands as it did until it is set again).</summary>
            public bool Seated, Stale;
            public float Y, HitUntil; public Quaternion Turn; public Vector4 Paint;
            public bool Stands => Out && Seated && !Bad;
        }

        sealed class Cell { public int2 Key; public Car[] Cars; public int Stamp, Next; public bool Dirty; }

        readonly IParkedWorld world;
        readonly ParkedPlanner planner = new ParkedPlanner();
        readonly Dictionary<int2, Cell> cells = new Dictionary<int2, Cell>();
        readonly List<Cell> dropped = new List<Cell>();
        readonly List<ParkedSpot> spots = new List<ParkedSpot>();
        readonly System.Diagnostics.Stopwatch watch = new System.Diagnostics.Stopwatch();
        readonly int[] bins = new int[64];
        IEnumerator job; int2 jobKey; bool jobStale;
        ParkedScene scene; DateTime was; float wasAt;
        float nextScan, nextFill; double2 filledAt = double.PositiveInfinity; Utm33 origin;
        bool told, settled;

        /// <summary>The cars standing in range, for TrafficView; how many; and how far they are drawn now (nearer than asked where there are more than the cap).</summary>
        public StillCar[] Still = new StillCar[0];
        public int Count { get; private set; }
        public float Reach { get; private set; }

        /// <summary>A cell with spots is planned: what grows there makes room.</summary>
        public Action<Bounds25833> Planned;

        public ParkedCars(IParkedWorld world) { this.world = world; }

        public int CellCount => cells.Count;
        public int[,] Refused => planner.Refused;
        public IEnumerable<Car> All { get { foreach (var c in cells.Values) foreach (var k in c.Cars) yield return k; } }

        /// <summary>The roads, houses, trees or posts in a box changed: its cells are planned again.</summary>
        public void Invalidate(Bounds25833 b)
        {
            foreach (var c in cells.Values) if (Meets(c.Key, b)) c.Dirty = true;
            if (job != null && Meets(jobKey, b)) jobStale = true;
        }

        /// <summary>The ground in a box changed: its cars are set on it again.</summary>
        public void GroundChanged(Bounds25833 b)
        {
            foreach (var c in cells.Values)
                if (Meets(c.Key, b)) { for (int i = 0; i < c.Cars.Length; i++) c.Cars[i].Stale = true; c.Next = 0; }
        }

        static bool Meets(int2 cell, Bounds25833 b)
        {
            var c = ParkedPlanner.BoundsOf(cell);
            return c.MinE < b.MaxE && c.MaxE > b.MinE && c.MinN < b.MaxN && c.MaxN > b.MinN;
        }

        static double RectDistance(int2 cell, double2 p)
        {
            var c = ParkedPlanner.BoundsOf(cell);
            return math.length(math.max(0, math.max(new double2(c.MinE, c.MinN) - p, p - new double2(c.MaxE, c.MaxN))));
        }

        /// <summary>Once a frame, whether the player drives yet or not.</summary>
        public void Update(double2 eye, in ParkedScene now, float time, bool loading)
        {
            // The clock moved by hand (TIME, another day): every car anew.
            bool jump = was != default && math.abs((now.Local - was).TotalSeconds - (time - wasAt)) > 300 || scene.Race != now.Race || scene.Full != now.Full;
            scene = now; was = now.Local; wasAt = time;
            if (jump) foreach (var c in cells.Values) c.Stamp = 0;
            watch.Restart();
            if (time >= nextScan || jump) { nextScan = time + 0.25f; Scan(eye, jump); }
            double most = loading ? LoadingMs : StepMs;
            while (job != null && WorkBudget.Left && watch.Elapsed.TotalMilliseconds < most) if (Step() && loading) Scan(eye, false);
            Seat(eye, loading ? SeatsPerFrame * 8 : SeatsPerFrame);
            Fill(eye, time);
        }

        /// <summary>Everything in range now (tests, surveys).</summary>
        public void BuildAll(double2 eye, in ParkedScene now)
        {
            scene = now; was = now.Local;
            for (Scan(eye, true); job != null; Scan(eye, false)) while (!Step()) { }
            Seat(eye, int.MaxValue); nextFill = 0; filledAt = double.PositiveInfinity; Fill(eye, 1f);
        }

        /// <summary>One step of the plan being made; true when it is done.</summary>
        bool Step()
        {
            if (job.MoveNext()) return false;
            job = null;
            if (!ParkedPlanner.Ready(world, jobKey)) return true;   // its tile went meanwhile
            var c = new Cell { Key = jobKey, Cars = new Car[spots.Count], Dirty = jobStale };
            for (int i = 0; i < spots.Count; i++)
            {
                var s = spots[i]; var p = VehicleSheet.Paint(s.Vehicle, s.Seed);
                c.Cars[i] = new Car { Spot = s, Paint = new Vector4(p.x, p.y, p.z, 0.15f + 0.6f * VehicleSheet.Draw(s.Seed, 9)) };
            }
            if (cells.TryGetValue(jobKey, out var old))   // planned again: whoever keeps his place stands on as he stood
                for (int i = 0; i < c.Cars.Length; i++)
                    foreach (var o in old.Cars)
                        if (o.Spot.Seed == c.Cars[i].Spot.Seed && math.distancesq(o.Spot.P, c.Cars[i].Spot.P) < 0.01) { c.Cars[i] = o; c.Cars[i].Spot = spots[i]; c.Cars[i].Stale = true; break; }
            cells[jobKey] = c;
            Take(c);
            if (old == null && c.Cars.Length > 0) Planned?.Invoke(ParkedPlanner.BoundsOf(jobKey));
            return true;
        }

        void Scan(double2 eye, bool all)
        {
            float plan = math.max(scene.DrawM + PlanAhead, PlanLeast);
            dropped.Clear();
            foreach (var c in cells.Values)
            {
                double d = RectDistance(c.Key, eye);
                if (d > plan + Drop) { dropped.Add(c); continue; }
                if ((all || d > scene.DrawM) && c.Stamp != StampOf(c)) Take(c);
            }
            foreach (var c in dropped) cells.Remove(c.Key);
            if (job != null) return;
            // The nearest cell without a plan, or with an old one.
            var at = ParkedPlanner.CellOf(eye); int r = (int)math.ceil(plan / ParkedPlanner.CellM); double best = plan; bool found = false; int2 key = default;
            for (int j = -r; j <= r; j++)
                for (int i = -r; i <= r; i++)
                {
                    var k = at + new int2(i, j); double d = RectDistance(k, eye);
                    if (d >= best || cells.TryGetValue(k, out var c) && !c.Dirty || !ParkedPlanner.Ready(world, k)) continue;
                    best = d; key = k; found = true;
                }
            settled = !found;
            if (!found) return;
            jobKey = key; jobStale = false; job = planner.Steps(world, key, spots);
        }

        bool Banks(Cell c) { foreach (var k in c.Cars) if (k.Spot.Kind == ParkedKind.Street) return SnowCover.CoverFromParams(scene.Snow, k.Spot.Level) >= BankCover; return false; }

        int StampOf(Cell c)
        {
            if (scene.Full) return -1;
            int day = (int)(ParkedRules.DateOf(scene.Local) - new DateTime(2000, 1, 1)).TotalDays;
            return 1 + ((day * 4 + (int)ParkedRules.PartOf(scene.Local)) * 2 + (scene.Race ? 1 : 0)) * 2 + (Banks(c) ? 1 : 0);
        }

        /// <summary>Who stands in a cell now.</summary>
        void Take(Cell c)
        {
            c.Stamp = StampOf(c); c.Next = 0;
            var date = ParkedRules.DateOf(scene.Local); var part = ParkedRules.PartOf(scene.Local); bool banks = Banks(c);
            for (int i = 0; i < c.Cars.Length; i++)
            {
                ref var k = ref c.Cars[i];
                bool road = k.Spot.Kind == ParkedKind.Street || k.Spot.Kind == ParkedKind.Gate;
                k.Out = (scene.Full || ParkedRules.Taken(k.Spot.Seed, k.Spot.Kind, date, part)) && !(road && (banks || scene.Race)) && !(road && world.Closed(k.Spot.P));
            }
            nextFill = 0;
        }

        /// <summary>Sets cars on the ground, the nearest cells first come first served; at most <paramref name="most"/>.</summary>
        void Seat(double2 eye, int most)
        {
            foreach (var c in cells.Values)
            {
                if (c.Next >= c.Cars.Length || RectDistance(c.Key, eye) > scene.DrawM + 40) continue;
                for (; c.Next < c.Cars.Length; c.Next++)
                {
                    ref var k = ref c.Cars[c.Next];
                    if (!k.Out || k.Seated && !k.Stale) continue;
                    if (most-- <= 0) return;
                    Seat(world, ref k);
                }
                nextFill = 0;
            }
        }

        /// <summary>A car on its four wheels on the drawn ground, or <see cref="Car.Bad"/>.</summary>
        public static void Seat(IParkedWorld world, ref Car k)
        {
            var s = k.Spot; var t = s.Vehicle; double2 f = s.Forward, r = new double2(f.y, -f.x); double axle = t.Wheelbase * 0.5, track = t.Width * 0.5 - 0.14;
            double2 mid = s.P + f * (t.FrontAxleZ + t.RearAxleZ) * 0.5;
            float fl = world.Ground(mid + f * axle - r * track, s.Level), fr = world.Ground(mid + f * axle + r * track, s.Level), bl = world.Ground(mid - f * axle - r * track, s.Level), br = world.Ground(mid - f * axle + r * track, s.Level);
            k.Seated = true; k.Stale = false;
            float along = ((fl + fr) - (bl + br)) * 0.5f, across = ((fr + br) - (fl + bl)) * 0.5f, twist = math.abs(fl + br - fr - bl) * 0.25f;
            k.Fault = float.IsNaN(along + across) ? SeatFault.Unknown : twist > MaxTwist ? SeatFault.Twist : math.abs(along) > SeatPitch * t.Wheelbase ? SeatFault.Pitch : math.abs(across) > (s.Kind == ParkedKind.Street ? StreetRoll : SeatRoll) * 2f * (float)track ? SeatFault.Roll
                : !float.IsNaN(s.Level) && math.abs((fl + fr + bl + br) * 0.25f - s.Level) > 0.35f ? SeatFault.Level : SeatFault.None;
            k.Bad = k.Fault != SeatFault.None;
            if (k.Bad) return;
            var fwd = math.normalize(new float3((float)f.x * t.Wheelbase, along, (float)f.y * t.Wheelbase)); var side = new float3((float)(r.x * 2 * track), across, (float)(r.y * 2 * track));
            k.Turn = quaternion.LookRotation(fwd, math.normalize(math.cross(fwd, side)));
            // Its middle on the plane through the wheels; as deep as the wheel that hangs, so none stands in the air.
            k.Y = (fl + fr + bl + br) * 0.25f - along * (t.FrontAxleZ + t.RearAxleZ) * 0.5f / t.Wheelbase - twist - 0.01f;
        }

        /// <summary>The list for the draw, four times a second or after 4 m.</summary>
        void Fill(double2 eye, float time)
        {
            bool moved = FloatingOrigin.Origin.E != origin.E || FloatingOrigin.Origin.N != origin.N;   // not Equals: it would box, every frame
            if (!moved && time < nextFill && math.distancesq(eye, filledAt) < 16) return;
            origin = FloatingOrigin.Origin; nextFill = time + 0.25f; filledAt = eye;
            float draw = scene.DrawM;
            // More in range than may be drawn: as far out as the cap goes.
            Array.Clear(bins, 0, bins.Length);
            foreach (var c in cells.Values)
                if (RectDistance(c.Key, eye) < draw)
                    foreach (var k in c.Cars) if (k.Stands) { double d = math.distance(k.Spot.P, eye); if (d < draw) bins[(int)(d / draw * bins.Length)]++; }
            int n = 0; float reach = draw;
            for (int b = 0; b < bins.Length; b++) { if (n + bins[b] > scene.Cap) { reach = draw * b / bins.Length; break; } n += bins[b]; }
            Reach = reach;
            if (Still.Length < scene.Cap) Still = new StillCar[scene.Cap];
            Count = 0; beside.Clear();
            foreach (var c in cells.Values)
            {
                if (RectDistance(c.Key, eye) >= math.max(reach, BesideM)) continue;
                foreach (var k in c.Cars)
                {
                    if (k.Stands && (k.Spot.Kind == ParkedKind.Street || k.Spot.Kind == ParkedKind.Gate) && math.distancesq(k.Spot.P, eye) < BesideM * BesideM) beside.Add(k.Spot);
                    if (!k.Stands || math.distancesq(k.Spot.P, eye) >= reach * reach || Count >= scene.Cap) continue;
                    // Snow stays on a car that has stood; some have been brushed off or driven today.
                    float snow = SnowCover.CoverFromParams(scene.Snow, k.Y) * math.saturate(0.2f + 1.2f * VehicleSheet.Draw(k.Spot.Seed, 10));
                    Still[Count++] = new StillCar { At = FloatingOrigin.ToWorld(new Utm33(k.Spot.P.x, k.Spot.P.y), k.Y), Turn = k.Turn, Paint = k.Paint, Snow = snow, Type = k.Spot.Type };
                }
            }
            if (!told && settled && Count > 0) { told = true; RallyLog.Info($"parked cars: {Numbers(eye, draw)}"); }
        }

        /// <summary>How many stand within a distance, by where, for the log and the survey.</summary>
        public string Numbers(double2 eye, float within)
        {
            var n = new int[Enum.GetValues(typeof(ParkedKind)).Length]; int sum = 0, free = 0, bad = 0;
            foreach (var k in All)
            {
                if (math.distance(k.Spot.P, eye) > within) continue;
                if (k.Stands) { n[(int)k.Spot.Kind]++; sum++; } else if (k.Bad && k.Out) bad++; else free++;
            }
            return FormattableString.Invariant($"{sum} stand within {within:0} m ({n[0] + n[1] + n[2]} by homes, {n[3]} on farms, {n[4]} at cabins, {n[5]} at shops and works, {n[6]} at churches, {n[7] + n[8] + n[9]} on car parks, {n[10]} in the street, {n[11]} at tracks), {free} spots free, {bad} on ground too rough");
        }

        // ---- what others ask -------------------------------------------------------------------------------------------

        /// <summary>A point is over a parked car, or within so many metres before or behind it and beside it (under 5).</summary>
        public bool StandsAt(double2 p, float along, float across)
        {
            int2 a = ParkedPlanner.CellOf(p - 8), b = ParkedPlanner.CellOf(p + 8);
            for (int y = a.y; y <= b.y; y++)
                for (int x = a.x; x <= b.x; x++)
                {
                    if (!cells.TryGetValue(new int2(x, y), out var c)) continue;
                    for (int i = 0; i < c.Cars.Length; i++)
                    {
                        ref var k = ref c.Cars[i];
                        if (k.Out && !k.Bad && Over(k.Spot, p, along, across)) return true;
                    }
                }
            return false;
        }

        static bool Over(in ParkedSpot s, double2 p, float along, float across)
        {
            var d = p - s.P; if (math.lengthsq(d) > 100) return false;
            var f = s.Forward; var t = s.Vehicle;
            return math.abs(math.dot(d, f)) < t.Length * 0.5f + along && math.abs(d.x * f.y - d.y * f.x) < t.Width * 0.5f + across;
        }

        /// <summary>The cars standing beside a road within <see cref="BesideM"/> m of the camera (renewed with the drawn list): the few LEARNER's look-ahead asks about, many times a frame.</summary>
        readonly List<ParkedSpot> beside = new List<ParkedSpot>();
        const double BesideM = 90;
        public int Beside => beside.Count;
        public bool BesideAt(double2 p, float along, float across)
        {
            foreach (var s in beside) if (Over(s, p, along, across)) return true;
            return false;
        }

        /// <summary>Circles over the cars of a box, for whatever grows there (the verges' plants, boulders). Every spot, taken or not: a plant does not come and go with a car.</summary>
        public void Circles(Bounds25833 b, List<double3> output)
        {
            int2 lo = ParkedPlanner.CellOf(new double2(b.MinE, b.MinN)), hi = ParkedPlanner.CellOf(new double2(b.MaxE, b.MaxN));
            for (int y = lo.y; y <= hi.y; y++)
                for (int x = lo.x; x <= hi.x; x++)
                {
                    if (!cells.TryGetValue(new int2(x, y), out var c)) continue;
                    foreach (var k in c.Cars)
                        for (int i = -1; i <= 1; i++)
                        {
                            var p = k.Spot.P + k.Spot.Forward * (i * 1.5);
                            if (b.Contains(new Utm33(p.x, p.y))) output.Add(new double3(p, 1.1));
                        }
                }
        }

        /// <summary>
        /// The player's box against the standing cars, as TrafficSim does against the moving ones: <paramref name="push"/> gets every overlap (the normal from the parked car to the player), and the first moment
        /// of a touch is a hit with the closing speed. A parked car stands: its handbrake is on.
        /// </summary>
        public void Contacts(in TrafficObstacle player, float y, float time, Action<double2, float> push, Action<double2, float, VehicleType> hit)
        {
            int2 a = ParkedPlanner.CellOf(player.Position - 9), b = ParkedPlanner.CellOf(player.Position + 9);
            for (int cy = a.y; cy <= b.y; cy++)
                for (int cx = a.x; cx <= b.x; cx++)
                {
                    if (!cells.TryGetValue(new int2(cx, cy), out var c)) continue;
                    for (int i = 0; i < c.Cars.Length; i++)
                    {
                        ref var k = ref c.Cars[i];
                        if (!k.Stands || math.distancesq(k.Spot.P, player.Position) > 81 || math.abs(k.Y - y) > 2.2f) { k.Touching = false; continue; }
                        var t = k.Spot.Vehicle;
                        bool on = Obb.Overlap(k.Spot.P, k.Spot.Forward, t.Length * 0.5f, t.Width * 0.5f, player.Position, player.Forward, player.HalfLength, player.HalfWidth, out var n, out double depth);
                        if (on && !k.Touching && time >= k.HitUntil) { k.HitUntil = time + 1f; hit(n, (float)math.max(0, -math.dot(player.Velocity, n)), t); }
                        k.Touching = on;
                        if (on) push(n, (float)depth);
                    }
                }
        }

        /// <summary>
        /// Independent of the plan's own checks: every standing car in range against the world as it is now. All counts but the first must be 0.
        /// </summary>
        public string Survey(Func<double2, bool> inHouse, List<string> where = null)
        {
            int n = 0, house = 0, lane = 0, thing = 0, wet = 0, air = 0, on = 0, spare = 0; var things = new List<double3>(); var all = new List<Car>();
            foreach (var k in All) if (k.Stands) all.Add(k);
            for (int i = 0; i < all.Count; i++)
            {
                var k = all[i]; var s = k.Spot; var t = s.Vehicle; double2 f = s.Forward, r = new double2(f.y, -f.x); n++;
                bool h = false, l = false, w = false, narrow = false; float gap = 0;
                for (int a = -2; a <= 2; a++)
                    for (int c = -1; c <= 1; c++)
                    {
                        var p = s.P + f * (a * t.Length * 0.25) + r * (c * t.Width * 0.5);
                        if (inHouse(p)) h = true;
                        if (!world.Dry(p)) w = true;
                        if (!world.Roads.Nearest(new Utm33(p.x, p.y), 20, RoadLayer.Ground, out var road)) continue;
                        double into = road.Half - road.Distance;
                        if (s.Kind != ParkedKind.Street ? into > 0 : into > 1.25) l = true;
                        if (s.Kind == ParkedKind.Street && into > 0 && 2 * road.Half - into < 3.0) narrow = true;
                    }
                foreach (int a in new[] { -1, 1 })
                    foreach (int c in new[] { -1, 1 })
                    {
                        var o = new Vector3(c * (t.Width * 0.5f - 0.14f), 0, a > 0 ? t.FrontAxleZ : t.RearAxleZ); var q = k.Turn * o;
                        gap = math.max(gap, math.abs(k.Y + q.y - world.Ground(s.P + new double2(q.x, q.z), s.Level)));
                    }
                things.Clear(); world.Obstacles(new Bounds25833(s.P.x - 5, s.P.y - 5, s.P.x + 5, s.P.y + 5), things);
                bool hit = false; foreach (var o in things) { var d = o.xy - s.P; if (math.abs(math.dot(d, f)) < t.Length * 0.5 + o.z && math.abs(math.dot(d, r)) < t.Width * 0.5 + o.z) hit = true; }
                bool two = false; for (int j = 0; j < i && !two; j++) two = math.distancesq(all[j].Spot.P, s.P) < 49 && Obb.Overlap(all[j].Spot.P, all[j].Spot.Forward, all[j].Spot.Vehicle.Length * 0.5f, all[j].Spot.Vehicle.Width * 0.5f, s.P, f, t.Length * 0.5f, t.Width * 0.5f, out _);
                if (h) house++; if (l) lane++; if (w) wet++; if (hit) thing++; if (gap > 2f * MaxTwist + 0.05f) air++; if (two) on++; if (narrow) spare++;
                if (where != null && (h || l || w || hit || two || narrow || gap > 2f * MaxTwist + 0.05f) && where.Count < 40)
                {
                    var ll = Proj.ToLatLon(new Utm33(s.P.x, s.P.y));
                    where.Add(FormattableString.Invariant($"{s.Kind} {ll.Lat:0.000000},{ll.Lon:0.000000}{(h ? " in a house" : "")}{(l ? " in the lane" : "")}{(w ? " in water" : "")}{(hit ? " in a tree or post" : "")}{(two ? " in another car" : "")}{(narrow ? " leaves under 3 m" : "")} wheels {gap:0.00} m off"));
                }
            }
            return FormattableString.Invariant($"parked survey: {n} cars; {house} in a house, {lane} in a lane, {spare} leave under 3 m, {thing} in a tree or post, {wet} in water, {on} in another car, {air} off the ground");
        }
    }
}
