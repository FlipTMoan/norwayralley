using System; using Rally; using System.Collections; using System.Collections.Generic; using System.Globalization; using System.IO; using System.Linq; using System.Reflection; using System.Runtime.Serialization; using System.Threading; using System.Threading.Tasks;
using Rally.Core; using Rally.Geo; using Rally.Gameplay; using Rally.Opponents; using Rally.Roads; using Rally.Track; using Rally.Vehicle; using Rally.World; using Unity.Mathematics;
public class TestAttribute : Attribute { }
/// The drivability survey (README.md): scripted drivers over the game's own roads, ground and car, outside Unity.
public class Drive
{
    sealed class NoTerrain : IDemSource { public Task<HeightGrid> Fetch(Bounds25833 b, float cell, CancellationToken ct, ProgressCallback progress = null) => Task.FromResult<HeightGrid>(null); }
    static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    static string V(string n, string or = null) => Environment.GetEnvironmentVariable(n) ?? or;

    /// The roads round a place, loaded tile by tile as the game does (GameController.OverlaySteps, BuildRibbon).
    sealed class Place
    {
        public readonly RoadGraph Roads = new RoadGraph { KeepIdle = 1000 }; public readonly TileWorld World; public readonly LearnerRules Rules;
        readonly RoadRegions regions; readonly RoadGround ground; readonly NeighbourTubes tubes = new NeighbourTubes(); readonly NvdbSource nvdb; readonly HashSet<TileKey> tiles = new HashSet<TileKey>(); readonly object wait = new object();
        readonly List<TileKey> held = new List<TileKey>();
        public Place(BundleSource bundle)
        {
            var osm = new OverpassSource(null, null) { Bundle = bundle }; var dem = new BundleDem(bundle, new NoTerrain()); nvdb = new NvdbSource(null) { Bundle = bundle };
            regions = new RoadRegions((b, c) => osm.FetchRoads(b, c)); ground = new RoadGround((b, cell, c) => dem.Fetch(b, cell, c));
            World = (TileWorld)FormatterServices.GetUninitializedObject(typeof(TileWorld)); World.Roads = Roads; World.ReferenceY = float.NaN; World.SetLakeIce(float.PositiveInfinity, default);
            Rules = new LearnerRules { world = World, roads = Roads };
        }
        void Need(TileKey k) { if (!held.Contains(k)) { held.Add(k); var l = new List<TileKey> { k }; while (!ground.Ready(l, CancellationToken.None)) Thread.Sleep(1); ground.Hold(l); } }
        public float Bare(Utm33 p) { float y = ground.HeightOrNaN(p); if (!float.IsNaN(y)) return y; Need(TileKey.At(TileKind.Coarse, p)); return ground.HeightAt(p); }
        void Drive(IEnumerator e) { int idle = 0; while (e.MoveNext()) if (e.Current == wait) { if (++idle > 20000) throw new Exception("waiting for data"); Thread.Sleep(1); } }
        /// Every tile within 450 m of the point.
        public void Ensure(Utm33 p) { for (int j = -1; j <= 1; j += 2) for (int i = -1; i <= 1; i += 2) Load(TileKey.At(TileKind.Coarse, new Utm33(p.E + i * 450, p.N + j * 450))); }
        public List<RoadPolyline> Lines(TileKey key) { quick = true; Load(key); return last; }
        /// The same with the junctions' surfaces, paths and railway beds, whose lines carve too.
        public List<RoadPolyline> Whole(TileKey key) { quick = false; Load(key); return last; }
        bool quick; List<RoadPolyline> last;
        void Load(TileKey key)
        {
            last = null; if (!tiles.Add(key)) return; var ct = CancellationToken.None; var b = key.Bounds;
            foreach (var r in RoadGraph.RegionsFor(key))
            {
                if (Roads.HasNetwork(r)) continue; var data = regions.Region(new RoadRegions.Key(r.I, r.J), ct).Result; if (data == null) continue;
                List<RoadWay> context = null; SharedTubes shared = null; Drive(tubes.Steps(r, data, regions, ground, wait, (c, x) => { context = c; shared = x; }));
                var under = RoadGraph.GroundTilesFor(r, data, context); while (!ground.Ready(under, ct)) Thread.Sleep(1); ground.Hold(under);
                try { Drive(Roads.EnsureNetworkSteps(r, () => data, ground.HeightAt, new WaterProbe(null, ground.HeightAt).Wet, context, shared)); } finally { ground.Release(under); }
            }
            var roads = regions.ForBounds(b, ct).Result; if (roads == null) return; var surfaces = quick ? null : nvdb.FetchSurfaces(RoadGraph.SurfaceQueryBounds(key), ct).Result; var signs = quick ? null : nvdb.FetchSigns(b, ct).Result;
            var lines = new List<RoadPolyline>(); var tileGround = RoadGround.TilesFor(key, roads); while (!ground.Ready(tileGround, ct)) Thread.Sleep(1); ground.Hold(tileGround);
            Drive(Roads.SetTileSteps(lines, key, roads, ground.HeightAt, surfaces)); ground.Release(tileGround); Roads.HoldRegions(key);
            last = lines; if (quick) return;
            var aisles = new HashSet<long>(roads.Ways.Where(w => w.Kind == "service" || w.Kind == "track").Select(w => w.Id));
            var areas = RibbonMesh.BudgetAreas(roads.Areas, b, a => a.Outer.Any(p => Roads.Nearest(p, 15, RoadLayer.Ground, out var h) && h.Distance <= h.Half + 2 && !aisles.Contains(h.Id)), out _);
            var lineAreas = RibbonMesh.LineAreasOf(roads); if (lineAreas != null && RibbonMesh.LineMetresIn(lineAreas, b) > RibbonMesh.MaxLineMetresPerTile) { lineAreas.RemoveAll(l => !l.Trains); if (lineAreas.Count == 0) lineAreas = null; }
            var limits = signs?.SpeedLimits; Drive(RibbonMesh.BuildSteps(lines, key.Origin, b, limits != null ? p => SignPlacement.KmhAt(limits, new Utm33(p.x, p.y)) : (Func<double2, int>)null, m => { }, areas, ground.HeightOrNaN, lineAreas));
            Roads.SetJunctionSurfaces(key, RibbonMesh.LastJunctionSurfaces);
        }
        /// A drive of so many metres from the point: on along the road, straightest at each junction, but every `turn` m into a side road (0: never).
        public List<Utm33> Walk(Utm33 from, double metres, double turn, int cls, float heading)
        {
            // From the nearest roads in turn, both ways, until one leads far enough (a pin in a town lies by dead ends and streets closed to cars).
            Ensure(from); List<Utm33> best = null; double most = 0;
            foreach (var (link, i) in Near(from, cls))
                foreach (bool other in new[] { false, true })
                {
                    if (link.Oneway != 0 && other) continue; bool back = link.Oneway < 0 || other;
                    if (!float.IsNaN(heading) && link.Oneway == 0) { var d = link.Points[math.min(i + 1, link.Points.Count - 1)] - link.Points[math.max(0, i - 1)]; back = d.x * Math.Sin(heading) + d.y * Math.Cos(heading) < 0; }
                    var pts = From(link, i, back, metres, turn, out double got); if (got > most) { most = got; best = pts; } if (most > 0.6 * metres) return best;
                }
            return best;
        }
        List<Utm33> From(RoadLink link, int i, bool back, double metres, double turn, out double length)
        {
            var pts = new List<Utm33>(); length = 0; double since = 0; double far = 0; long node = back ? link.From : link.To; var last = link;
            void Add(IEnumerable<double2> q) { foreach (var x in q) { var u = new Utm33(x.x, x.y); if (pts.Count > 0) { double d = math.length(u.Minus(pts[pts.Count - 1])); if (d < 0.01) continue; far += d; since += d; } pts.Add(u); Ensure(u); } }
            Add(back ? link.Points.Take(i + 1).Reverse() : link.Points.Skip(i)); var seen = new HashSet<long> { link.Id };
            while (far < metres)
            {
                var outs = Roads.LinksFrom(node); if (outs == null || pts.Count < 2) break; var dir = math.normalize(pts[pts.Count - 1].Minus(pts[Math.Max(0, pts.Count - 4)])); var choice = new List<(double dot, RoadLink l)>();
                foreach (var l in outs)
                {
                    if (l.Points.Count < 2 || l.Oneway < 0 || l.Id == last.Id && l.To == (last.To == node ? last.From : last.To) && Math.Abs(l.Length - last.Length) < 0.5 || l.Access != RoadAccess.Public && l.Access != RoadAccess.Motorway || l.RoadClass > 4 && last.RoadClass < 5) continue;
                    double dot = math.dot(dir, math.normalize(l.Points[Math.Min(3, l.Points.Count - 1)] - l.Points[0])); if (dot > -0.5) choice.Add((dot - 0.12 * Math.Max(0, l.RoadClass - last.RoadClass) - (l.Length < 25 && l.RoadClass > 3 ? 0.2 : 0), l));
                }
                if (choice.Count == 0) break; choice.Sort((a, c) => c.dot.CompareTo(a.dot)); int pick = turn > 0 && since > turn && choice.Count > 1 && choice[1].dot > -0.4 ? 1 : 0; if (pick == 1) since = 0;
                last = choice[pick].l; node = last.To; if (last.Length < 0.01) break; Add(last.Points);
                if (pts.Count > 20000) break;
            }
            length = far; return pts;
        }
        List<(RoadLink, int)> Near(Utm33 p, int cls)
        {
            var l = new List<RoadLink>(); Roads.LinksNear(new double2(p.E, p.N), 1800, l); var all = new List<(double d, RoadLink l, int i)>();
            foreach (var x in l) { if (cls >= 0 ? x.RoadClass != cls : x.RoadClass > 4) continue; if (x.Access != RoadAccess.Public && x.Access != RoadAccess.Motorway || x.Points.Count < 3) continue; double bd = 9e9; int at = 0; for (int i = 0; i < x.Points.Count; i++) { double d = math.distance(x.Points[i], new double2(p.E, p.N)); if (d < bd) { bd = d; at = i; } } if (bd < 1800) all.Add((bd, x, at)); }
            all.Sort((a, c) => a.d != c.d ? a.d.CompareTo(c.d) : a.l.Id.CompareTo(c.l.Id)); return all.Take(8).Select(x => (x.l, x.i)).ToList();
        }
    }

    /// What a drive counts. Sampled 20 times a second whatever the frame rate, so 20 and 60 frames a second are measured alike.
    sealed class Meter
    {
        public double Km, OffM, Seconds, Stuck; public readonly Dictionary<string, int> N = new Dictionary<string, int>(); public readonly List<(string kind, float v, string at, string note)> Events = new List<(string, float, string, string)>();
        public float Top; readonly Dictionary<string, double> until = new Dictionary<string, double>(); readonly Queue<(double t, float v)> speeds = new Queue<(double, float)>();
        float3 p1, p2; float yaw1, rate1; int n; double acc;
        public string Where(float2 xz) { var l = Proj.ToLatLon(FloatingOrigin.ToUtm(xz)); return FormattableString.Invariant($"{l.Lat:0.00000},{l.Lon:0.00000}"); }
        public void Event(string kind, float value, in CarState s, string note)
        {
            bool again = until.TryGetValue(kind, out double u) && Seconds < u; until[kind] = Seconds + 1.0; if (again) { var e = Events.FindLastIndex(x => x.kind == kind); if (Events[e].v < value) Events[e] = (kind, value, Where(s.Pos.xz), note); return; }
            N.TryGetValue(kind, out int c); N[kind] = c + 1; Events.Add((kind, value, Where(s.Pos.xz), note));
        }
        /// Bends driven (the road turns more than 6 degrees in 12 m), how many LEARNER slowed for (5 km/h or more) and by how much, and the seconds it held the car.
        public int Bends, Slowed; public double Drop, Held, Wrong, Two, Verge, Narrow, NarrowVerge; bool inBend; float from, least = 999f; double since = -9;
        public void Bend(float[] heading, int n, in CarState s, float cap, float dt)
        {
            if (s.Speed > cap - 0.3f) { Held += dt; if (Seconds - since > 0.5) { from = s.SpeedKmh; least = 999f; } since = Seconds; }
            if (Seconds - since < 2.5) least = math.min(least, s.SpeedKmh);
            if (n < 3) return; float turn = math.degrees(math.abs(CarSim.WrapAngle(heading[2] - heading[0]))); if (inBend) { inBend = turn > 3f; return; } if (turn < 6f) return;
            inBend = true; Bends++; if (Seconds - since < 2.5 && from - least >= 5f) { Slowed++; Drop += from - least; since = -9; }
        }
        public void Placed() { n = 0; speeds.Clear(); acc = 0; }
        public void Frame(in CarState s, in CarInput input, float dt, bool off, bool goesOn, string how)
        {
            Seconds += dt; Km += s.Speed * dt / 1000; if (off) OffM += s.Speed * dt; Top = math.max(Top, s.SpeedKmh); acc += dt; if (acc < 0.0499) return; float h = (float)acc; acc = 0;
            var y = s.VisualPos; if (n > 0 && p1.y - y.y > 1.5f) Event("fall", p1.y - y.y, s, how); /* in 1/20 s */ bool road = !off; float rate = n > 0 ? CarSim.WrapAngle(s.Yaw - yaw1) / h : 0; string note = FormattableString.Invariant($"{s.SpeedKmh:0} km/h {how}");
            if (n >= 2)
            {
                float a = (y.y - 2 * p1.y + p2.y) / (h * h); if (road && s.Grounded && math.abs(a) > 25f) Event("jolt", math.abs(a), s, note);
                float jump = math.distance(y.xz, p1.xz) - s.Speed * h; if (jump > 0.35f) Event("shift", jump, s, note);
                if (s.Speed > 6f && math.abs(rate - rate1) > 1.2f) Event("yaw", math.abs(rate - rate1), s, note);
            }
            if (s.Speed > 6f && math.abs(math.atan2(s.VR, math.abs(s.VF))) > 0.45f) Event("slide", math.degrees(math.abs(math.atan2(s.VR, math.abs(s.VF)))), s, note);
            if (!s.Grounded && s.AirTime > 0.35f) Event("air", s.AirTime, s, note);
            speeds.Enqueue((Seconds, s.Speed)); while (speeds.Peek().t < Seconds - 0.5) speeds.Dequeue();
            if (speeds.Peek().v > 8f && s.Speed < 0.6f * speeds.Peek().v && input.Brake < 0.3f) Event(off ? "offslow" : goesOn ? "speedlost" : "roadend", speeds.Peek().v * 3.6f, s, note);
            p2 = p1; p1 = y; yaw1 = s.Yaw; rate1 = rate; n++;
        }
    }

    [Test] public void Run()
    {
        if (V("OVER_CHECK") != null || V("TUBES_LIST") != null || V("SPOT") != null || V("LIFT") != null) return; CultureInfo.CurrentCulture = CultureInfo.DefaultThreadCurrentCulture = Inv; if (V("DRIVE_LOG") != null) RallyLog.Written += Console.WriteLine;
        var bundle = BundleSource.InDirectory(V("DRIVE_DATA")); double metres = double.Parse(V("DRIVE_M", "3000"), Inv); float limit = float.Parse(V("DRIVE_S", "50"), Inv); var drivers = V("DRIVE_WHO", "gas,touch,race").Split(','); var rates = V("DRIVE_FPS", "60,20").Split(',').Select(int.Parse).ToArray(); var only = V("DRIVE_ONLY");
        using var o = new StreamWriter(V("DRIVE_OUT")) { AutoFlush = true }; var shard = V("DRIVE_SHARD", "0/1").Split('/').Select(int.Parse).ToArray(); int index = 0;
        foreach (var line in File.ReadAllLines(V("DRIVE_LIST")))
        {
            if (line.Length == 0 || line[0] == '#') continue; var f = line.Split((char[])null, StringSplitOptions.RemoveEmptyEntries); if (only != null && !only.Split(',').Contains(f[0])) continue; if (index++ % shard[1] != shard[0]) continue;
            string name = f[0]; var pin = Proj.ToUtm(new LatLon(double.Parse(f[1], Inv), double.Parse(f[2], Inv))); var opt = f.Skip(3).Select(x => x.Split('=')).ToDictionary(x => x[0], x => x[1]); string O(string k, string d) => opt.TryGetValue(k, out var v) ? v : d;
            var winter = (WinterRoad)Enum.Parse(typeof(WinterRoad), O("winter", "Bare")); var tyres = winter == WinterRoad.Bare ? Tyres.Summer : Tyres.Winter;
            try
            {
                var sw = System.Diagnostics.Stopwatch.StartNew(); FloatingOrigin.Set(pin); var place = new Place(bundle); TileWorld.Bare = place.Bare;
                var pts = place.Walk(pin, metres, double.Parse(O("turn", "0"), Inv), int.Parse(O("class", "-1")), float.Parse(O("to", "NaN"), Inv) * math.TORADIANS); if (pts == null || pts.Count < 10) { o.WriteLine($"PLACE {name} no road"); continue; }
                var stage = StageRoute.Make(pts, place.World, name: name, source: "survey", roadWidth: StageRoute.DefaultHalf, surface: Surface.Gravel); var road = new RoadLine(pts);
                o.WriteLine(FormattableString.Invariant($"PLACE {name} route {stage.Length:0} m built in {sw.Elapsed.TotalSeconds:0} s"));
                if (V("DRIVE_MAP") is string at) Map(place, at);
                if (V("DRIVE_STEPS") != null) { Steps(place, stage, name, o); Console.WriteLine($"{name}: {sw.Elapsed.TotalSeconds:0} s"); continue; }
                if (V("DRIVE_SLOTS") != null) { Slots(place, stage, name, o); Console.WriteLine($"{name}: {sw.Elapsed.TotalSeconds:0} s"); continue; }
                int starts = int.Parse(V("DRIVE_STARTS", "4"));
                foreach (var who in drivers) foreach (int fps in rates) for (int k = 0; k < starts; k++)
                {
                    float from = stage.Length * k / starts; if (k > 0 && stage.Length - from < 250f) continue;
                    var m = One(place, stage, road, who, 1f / fps, limit, winter, tyres, from); string counts = string.Join(" ", m.N.OrderBy(x => x.Key).Select(x => $"{x.Key}={x.Value}"));
                    o.WriteLine(FormattableString.Invariant($"RUN {name}/{k} {who} {fps} km={m.Km:0.000} s={m.Seconds:0} top={m.Top:0} offm={m.OffM:0} stucks={m.Stuck:0} bends={m.Bends} slowed={m.Slowed} drop={m.Drop:0} held={m.Held:0.0} wrong={m.Wrong:0.0} two={m.Two:0.0} verge={m.Verge:0.0} narrow={m.Narrow:0.0} nverge={m.NarrowVerge:0.0} {counts}"));
                    foreach (var e in m.Events) o.WriteLine(FormattableString.Invariant($"EV {name}/{k} {who} {fps} {e.kind} {e.v:0.0} {e.at} {e.note}"));
                }
                Console.WriteLine($"{name}: {sw.Elapsed.TotalSeconds:0} s");
            }
            catch (Exception e) { o.WriteLine($"PLACE {name} FAILED {(e is AggregateException a ? a.InnerException : e).ToString().Replace('\n', '|')}"); }
        }
    }

    /// OVER_CHECK=file (name lat lon way): for each junction on a bridge that Over.cs found over another road, the metres of that road (its carriageway, both lanes) under a junction surface over 2.5 m above it.
    [Test] public void Check()
    {
        CultureInfo.CurrentCulture = CultureInfo.DefaultThreadCurrentCulture = Inv; var file = V("OVER_CHECK"); if (file == null) return; var bundle = BundleSource.InDirectory(V("DRIVE_DATA")); int hit = 0, all = 0; using var o = new StreamWriter(V("DRIVE_OUT")) { AutoFlush = true };
        foreach (var line in File.ReadAllLines(file))
        {
            var f = line.Split(' '); var u = Proj.ToUtm(new LatLon(double.Parse(f[1], Inv), double.Parse(f[2], Inv))); all++;
            try
            {
                FloatingOrigin.Set(u); var place = new Place(bundle); TileWorld.Bare = place.Bare; place.Ensure(u); var w = place.World; int cells = 0; float up = 0, step = 0; string way = "";
                for (float x = -40; x <= 40; x += 0.5f) for (float z = -40; z <= 40; z += 0.5f)
                {
                    var c = new float2(x, z); var p = FloatingOrigin.ToUtm(c); if (!place.Roads.Nearest(p, 16, RoadLayer.Ground, out var h) || h.Distance > h.Half || !place.Roads.CarWay(h.Id) || !place.Roads.JunctionSurfaceAt(p, out float jy, out _) || jy - h.RoadY < 2f) continue;
                    w.ReferenceY = h.RoadY + 0.3f; float lift = w.HeightAt(c) - h.RoadY; cells++; up = math.max(up, jy - h.RoadY); step = math.max(step, lift); way = h.Id.ToString();
                }
                if (cells > 0) hit++; o.WriteLine(FormattableString.Invariant($"CHECK {f[0]} {f[1]},{f[2]} {cells * 0.25f:0.0} m2 of road {way} under it, {up:0.0} m up, the car is lifted {step:0.0} m"));
            }
            catch (Exception e) { o.WriteLine($"CHECK {f[0]} FAILED {(e.InnerException ?? e).ToString().Replace('\n', '|')}"); }
        }
        o.WriteLine($"CHECKED {all}, {hit} with road under a junction surface"); Console.WriteLine($"checked {all}, {hit}");
    }

    /// SPOT=lat,lon[;lat,lon...]: the roads of each layer at a point and the ground over the nearest tunnel's road for a car at its height, 8 m round, north up (t: in a tube).
    [Test] public void Spot()
    {
        CultureInfo.CurrentCulture = CultureInfo.DefaultThreadCurrentCulture = Inv; if (V("SPOT") == null) return; var bundle = BundleSource.InDirectory(V("DRIVE_DATA"));
        foreach (var at in V("SPOT").Split(';'))
        {
            var f = at.Split(',').Select(x => double.Parse(x, Inv)).ToArray(); var u = Proj.ToUtm(new LatLon(f[0], f[1])); FloatingOrigin.Set(u); var place = new Place(bundle); TileWorld.Bare = place.Bare; place.Lines(TileKey.At(TileKind.Coarse, u)); var w = place.World; Console.WriteLine("SPOT " + at);
            foreach (var layer in new[] { RoadLayer.Ground, RoadLayer.Deck, RoadLayer.Tunnel }) for (long not = 0; place.Roads.Nearest(u, 16, layer, not, out var h); not = h.Id) { Console.WriteLine(FormattableString.Invariant($"  {layer} {h.Id} {place.Roads.KindOf(h.Id)} d {h.Distance:0.00} half {h.Half:0.0} tube {h.TubeHalf:0.0} y {h.RoadY:0.0} dir {math.degrees(math.atan2(h.Tangent.x, h.Tangent.y)):0} along {math.dot(new double2(u.E, u.N) - h.Point, h.Tangent):0.00}")); if (not != 0) break; }
            if (!place.Roads.Nearest(u, 16, RoadLayer.Tunnel, out var t)) continue; w.ReferenceY = t.RoadY + 0.3f;
            for (float z = 8; z >= -8; z -= 1) { var l = ""; for (float x = -8; x <= 8; x += 1) { var c = new float2(x, z); l += FormattableString.Invariant($"{(w.TunnelAt(c, out _) ? 't' : ' ')}{w.HeightAt(c) - t.RoadY,5:0.0}"); } Console.WriteLine("  " + l); }
        }
    }

    /// LIFT=lat,lon;...: round a junction on a bridge, the points of a road's carriageway where the ground is over 1 m above the road for a car on it: that height, and how steep the ground is there (rise in 1 m).
    [Test] public void Lift()
    {
        CultureInfo.CurrentCulture = CultureInfo.DefaultThreadCurrentCulture = Inv; if (V("LIFT") == null) return; var bundle = BundleSource.InDirectory(V("DRIVE_DATA"));
        foreach (var at in V("LIFT").Split(';'))
        {
            var f = at.Split(',').Select(x => double.Parse(x, Inv)).ToArray(); var u = Proj.ToUtm(new LatLon(f[0], f[1])); FloatingOrigin.Set(u); var place = new Place(bundle); TileWorld.Bare = place.Bare; place.Ensure(u); var w = place.World; int n = 0; Console.WriteLine("LIFT " + at);
            for (float x = -40; x <= 40; x += 0.5f) for (float z = -40; z <= 40; z += 0.5f)
            {
                var c = new float2(x, z); var p = FloatingOrigin.ToUtm(c); if (!place.Roads.Nearest(p, 16, RoadLayer.Ground, out var h) || h.Distance > h.Half || !place.Roads.CarWay(h.Id)) continue; w.ReferenceY = h.RoadY + 0.3f; float y = w.HeightAt(c); if (y - h.RoadY < 1f) continue; n++; if (n > 10) continue;
                float G(float2 q) => w.HeightAt(q); bool on = place.Roads.JunctionSurfaceAt(p, w.ReferenceY + 1.2f, out float jy, out _, out _, out _); var steep = new float2(G(c + new float2(0.5f, 0)) - G(c - new float2(0.5f, 0)), G(c + new float2(0, 0.5f)) - G(c - new float2(0, 0.5f)));
                Console.WriteLine(FormattableString.Invariant($"  {x},{z} way {h.Id} {place.Roads.KindOf(h.Id)} road y {h.RoadY:0.0} ground {y - h.RoadY:0.0} over it, junction {(on ? (jy - h.RoadY).ToString("0.0", Inv) : "none")}, slope {math.length(steep):0.00}, from the way's middle {h.Distance:0.0} of {h.Half:0.0}"));
            }
            Console.WriteLine($"  {n} points (0.25 m2 each)");
        }
    }

    [Test] public void TubeList()
    {
        CultureInfo.CurrentCulture = Inv; if (V("TUBELIST") == null) return; var osm = new OverpassSource(null, null) { Bundle = BundleSource.InDirectory(V("DRIVE_DATA")) }; var regions = new RoadRegions((b, c) => osm.FetchRoads(b, c));
        foreach (var at in V("TUBELIST").Split(';'))
        {
            var ll = at.Split(',').Select(x => double.Parse(x, Inv)).ToArray(); var u = Proj.ToUtm(new LatLon(ll[0], ll[1])); double r = ll[2]; var seen = new HashSet<long>(); Console.WriteLine("AREA " + at);
            foreach (var w in osm.FetchRoads(new Bounds25833(u.E - r, u.N - r, u.E + r, u.N + r), CancellationToken.None).Result.Ways)
            {
                if (!seen.Add(w.Id) || (!w.Tags.TryGetValue("tunnel", out var t) || t == "no") && V("TUBEALL") == null || w.Kind == "footway" || w.Kind == "cycleway" || w.Kind == "path" || w.Kind == "steps" || w.Kind == "service") continue;
                double len = 0; for (int i = 1; i < w.Nodes.Count; i++) len += math.distance(new double2(w.Nodes[i].E, w.Nodes[i].N), new double2(w.Nodes[i - 1].E, w.Nodes[i - 1].N)); if (len < (V("TUBEALL") == null ? 40 : 3)) continue;
                var a = Proj.ToLatLon(w.Nodes[0]); var b = Proj.ToLatLon(w.Nodes[w.Nodes.Count - 1]); w.Tags.TryGetValue("oneway", out var o); w.Tags.TryGetValue("name", out var n); w.Tags.TryGetValue("tunnel:name", out var tn); w.Tags.TryGetValue("ref", out var rf); w.Tags.TryGetValue("layer", out var ly);
                Console.WriteLine($"TUBE {w.Id} {w.Kind} {len:0} m oneway={o} ref={rf} layer={ly} {tn ?? n} : {a.Lat:0.00000},{a.Lon:0.00000} -> {b.Lat:0.00000},{b.Lon:0.00000}");
            }
        }
    }

    /// RAILS=lat,lon: a map of 30 m round the point, north up, 0.5 m a letter: # a railing, digits the deck's height over the lowest, . a ground road, blank none.
    [Test] public void Rails()
    {
        CultureInfo.CurrentCulture = Inv; if (V("RAILS") == null) return; var ll = V("RAILS").Split(',').Select(x => double.Parse(x, Inv)).ToArray(); var u = Proj.ToUtm(new LatLon(ll[0], ll[1])); var key = TileKey.At(TileKind.Coarse, u); FloatingOrigin.Set(key.Origin); var place = new Place(BundleSource.InDirectory(V("DRIVE_DATA"))); TileWorld.Bare = place.Bare; var lines = place.Lines(key);
        var pieces = new List<DeckRails.Piece>(); BridgeMesh.Fill(lines, key.Origin, p => place.Bare(p), new BridgeMesh.Buf(), new BridgeMesh.Buf(), null, null, pieces); pieces.RemoveAll(x => !x.Drawn); double2 O = new double2(key.Origin.E, key.Origin.N); Console.WriteLine($"RAILS {pieces.Count}"); var near = pieces.Where(x => math.distance(O + (double2)((x.A + x.B) / 2), new double2(u.E, u.N)) < 40).ToList();
        double Near(double2 q) { double m = 9; foreach (var x in near) { double2 a = O + (double2)x.A, b = O + (double2)x.B; var ab = b - a; double t = math.saturate(math.dot(q - a, ab) / math.max(1e-6, math.lengthsq(ab))); m = math.min(m, math.distance(q, a + ab * t)); } return m; }
        for (double y = 15; y >= -15; y -= 0.5) { var l = new System.Text.StringBuilder(); for (double x = -20; x <= 20; x += 0.5) { var q = new Utm33(u.E + x, u.N + y); bool d = place.Roads.Nearest(q, 16, RoadLayer.Deck, out var h) && h.Distance <= h.Half; l.Append(math.abs(x) < 0.3 && math.abs(y) < 0.3 ? '@' : Near(new double2(q.E, q.N)) < 0.3 ? '#' : d ? (char)('a' + (int)(h.Id % 26)) : h.Id != 0 && h.Distance <= RoadConstants.DeckHalf(h.Half) ? '.' : ' '); } Console.WriteLine("MAP " + l); }
    }

    /// SKY=lat,lon,heading[,reach]: the drawn faces of bridges and tubes seen from 2.5 m over the road there, over the horizon and within 32 degrees: whose they are, where, how high over the road and the ground (1 Jan 2027).
    [Test] public void Sky()
    {
        CultureInfo.CurrentCulture = Inv; if (V("SKY") == null) return; var ll = V("SKY").Split(',').Select(x => double.Parse(x, Inv)).ToArray(); var u = Proj.ToUtm(new LatLon(ll[0], ll[1])); var key = TileKey.At(TileKind.Coarse, u); FloatingOrigin.Set(key.Origin); var place = new Place(BundleSource.InDirectory(V("DRIVE_DATA"))); TileWorld.Bare = place.Bare; if (V("SKY_WHOLE") != null) place.Ensure(u); var lines = place.Lines(key) ?? new List<RoadPolyline>();   // (whole: the junctions' surfaces too, whose own edge lines carve; then no lines)
        double2 O = new double2(key.Origin.E, key.Origin.N); place.Roads.Nearest(u, 20, RoadLayer.Ground, out var road); var eye = new float3((float)(u.E - O.x), road.RoadY + 2.5f, (float)(u.N - O.y)); float h = (float)math.radians(ll[2]); float reach = ll.Length > 3 ? (float)ll[3] : 90f; var dir = new float2(math.sin(h), math.cos(h));
        if (V("SKY_ROADS") != null) foreach (var l in lines)
            if (l.Samples != null) foreach (var q in l.Samples) { var r = q.P - O - new double2(eye.x, eye.z); if (math.length(r) < reach) Console.WriteLine($"LINE {l.Id} bearing {math.degrees(math.atan2(r.x, r.y)):0} {math.length(r):0} m y {q.RoadY:0.0} ground {place.Bare(new Utm33(q.P.x, q.P.y)):0.0} half {l.Lanes.Half:0.0}{(q.Bridge ? " bridge" : "")}{(q.Tunnel ? " tunnel" : "")}{(q.Portal ? " portal" : "")}"); }
        if (V("SKY_LINES") != null) { var sg = new List<CarveSegment>(); place.Roads.CollectCarveSegments(new Bounds25833(u.E - 30, u.N - 30, u.E + 30, u.N + 30), u, sg); foreach (var c in sg) { float2 ab = c.B - c.A; float t = math.saturate(math.dot(-c.A, ab) / math.max(1e-6f, math.lengthsq(ab))); var f = c.A + ab * t; if (math.length(f) < 24) Console.WriteLine($"SEG {math.length(f):0.0} m at {f.x:0.0},{f.y:0.0} h {math.lerp(c.Ha, c.Hb, t):0.0} flat {c.HalfWidth:0.0} flags {c.Flags} len {math.length(ab):0.0} along {math.dot(-c.A, ab) / math.max(1e-3f, math.length(ab)):0.0}"); } }
        if (V("SKY_GROUND") is string cells)   // the carved ground round the point, metres over the eye's road: a letter a cell, north up
        {
            float cell = float.Parse(cells, Inv); int n = (int)(2 * reach / cell) + 1; var from = new Utm33(Math.Floor((u.E - reach) / cell) * cell, Math.Floor((u.N - reach) / cell) * cell); var segs = new List<CarveSegment>(); place.Roads.CollectCarveSegments(new Bounds25833(from.E - 40, from.N - 40, from.E + 2 * reach + 40, from.N + 2 * reach + 40), from, segs);
            if (cell > 4f) for (int i = 0; i < segs.Count; i++) { var c = segs[i]; if ((c.Flags & CarveSegment.Layer) != 0) continue; c.HalfWidth += cell * 1.5f; if (V("SKY_OLD") == null) c.Flags |= Widened; c.Ha -= RoadConstants.CarveMargin; c.Hb -= RoadConstants.CarveMargin; segs[i] = c; }   // (as TileWorld.CollectSegments)
            var job = new CarveCells { N = n, CellM = cell, Base = new float[n * n], Segments = segs.ToArray(), SegmentCount = segs.Count, Heights = new float[n * n], Mask = new byte[n * n] };
            for (int j = 0; j < n; j++) for (int i = 0; i < n; i++) job.Base[j * n + i] = place.Bare(new Utm33(from.E + i * cell, from.N + j * cell)); for (int j = 0; j < n; j++) job.Execute(j);
            for (int j = n - 1; j >= 0; j--) Console.WriteLine("GROUND " + string.Concat(Enumerable.Range(0, n).Select(i => $"{job.Heights[j * n + i] - (V("SKY_CUT") != null ? job.Base[j * n + i] : road.RoadY),4:0}{(job.Mask[j * n + i] == 255 ? '#' : job.Mask[j * n + i] == 128 ? '+' : ' ')}")));   // (SKY_CUT: against the natural ground)
        }
        void Look(string name, BridgeMesh.Buf b, Func<int, string> whose)
        {
            var seen = new SortedDictionary<string, (int n, float3 lo, float3 hi, float under)>();
            for (int i = 0; i + 2 < b.I.Count; i += 3)
            {
                float3 a = b.V[b.I[i]].Pos, c = b.V[b.I[i + 1]].Pos, d = b.V[b.I[i + 2]].Pos, m = (a + c + d) / 3, r = m - eye; float far = math.length(r.xz);
                if (far > reach || math.dot(r.xz / far, dir) < 0.85f || r.y < 0.03f * far || math.dot(math.cross(c - a, d - a), r) > 0) continue;
                var ground = place.Bare(new Utm33(O.x + m.x, O.y + m.z)); var k = whose(b.I[i]); float3 lo = math.min(a, math.min(c, d)), hi = math.max(a, math.max(c, d));
                seen[k] = seen.TryGetValue(k, out var s) ? (s.n + 1, math.min(s.lo, lo), math.max(s.hi, hi), math.max(s.under, lo.y - ground)) : (1, lo, hi, lo.y - ground);
            }
            foreach (var s in seen) { var p = Proj.ToLatLon(new Utm33(O.x + (s.Value.lo.x + s.Value.hi.x) / 2, O.y + (s.Value.lo.z + s.Value.hi.z) / 2)); Console.WriteLine($"SKY {name} {s.Key}: {s.Value.n} faces round {p.Lat:0.00000},{p.Lon:0.00000}, {s.Value.hi.x - s.Value.lo.x:0} x {s.Value.hi.z - s.Value.lo.z:0} m, y {s.Value.lo.y:0.0} to {s.Value.hi.y:0.0} (eye {eye.y:0.0}), most over the bare ground {s.Value.under:0.0}"); }
        }
        var draw = new BridgeMesh.Buf(); var parts = new List<(int v0, string kind, long way)>(); BridgeMesh.Fill(lines, key.Origin, p => place.Bare(p), draw, new BridgeMesh.Buf(), null, parts);
        if (V("SKY_NEAR") is string low)   // the parts of bridges within so many metres of the point that reach down to 2.5 m over its road: whose they are and the corners there
        {
            float within = float.Parse(low, Inv); var found = new SortedDictionary<int, (float3 lo, float3 hi, int n)>();
            for (int i = 0; i < draw.V.Count; i++) { var q = draw.V[i].Pos; if (math.distance(q.xz, eye.xz) > within || q.y > road.RoadY + 2.5f || q.y < road.RoadY - 3f) continue; int j = parts.Count - 1; while (j > 0 && parts[j].v0 > i) j--; found[j] = found.TryGetValue(j, out var f) ? (math.min(f.lo, q), math.max(f.hi, q), f.n + 1) : (q, q, 1); }
            foreach (var f in found) { var m = Proj.ToLatLon(new Utm33(O.x + (f.Value.lo.x + f.Value.hi.x) / 2, O.y + (f.Value.lo.z + f.Value.hi.z) / 2)); Console.WriteLine($"PART {parts[f.Key].way} {parts[f.Key].kind}: {f.Value.n} corners, {f.Value.hi.x - f.Value.lo.x:0.0} x {f.Value.hi.z - f.Value.lo.z:0.0} m round {m.Lat:0.000000},{m.Lon:0.000000}, {f.Value.lo.y - road.RoadY:0.0} to {f.Value.hi.y - road.RoadY:0.0} over the road, {math.distance((f.Value.lo.xz + f.Value.hi.xz) / 2, eye.xz):0.0} m off"); }
        }
        Look("bridge", draw, v => { int j = parts.Count - 1; while (j > 0 && parts[j].v0 > v) j--; return parts.Count == 0 ? "?" : parts[j].way + " " + parts[j].kind; });
        for (var e = TunnelMesh.BuildSteps(lines, key.Origin, p => place.Bare(p), null, (a, c) => { }); e.MoveNext();) { }
        if (Survey.Tubes != null) Look("tube", Survey.Tubes, v => { var q = Survey.Tubes.V[v].Pos; long best = 0; double near = 1e9; foreach (var l in lines) if (l.Samples != null) foreach (var s in l.Samples) { if (!s.Tunnel) continue; double d = math.distance(s.P - O, new double2(q.x, q.z)); if (d < near) { near = d; best = l.Id; } } return best + (Survey.Tubes.V[v].Color.a == 0 ? " outside" : " inside"); });
    }

    /// OVERHANG=lat,lon;...: metres of a road's drawn carriageway edge that lie over the lanes of a lower open road running beside it (1 Jan 2027), with the registered widths. OVERHANG_LIST=1: where. HEIGHTS=folder as BARRIERS.
    [Test] public void Overhang()
    {
        CultureInfo.CurrentCulture = Inv; if (V("OVERHANG") == null) return; var place = new Place(BundleSource.InDirectory(V("DRIVE_DATA"))); TileWorld.Bare = place.Bare; var sum = new double[3]; int places = 0; double narrow = 0, km = 0;
        if (V("HEIGHTS") != null && typeof(RoadGraph).Assembly.GetType("Rally.Roads.RoadHeights") is Type rh) { if (rh.GetField("Folder") == null) throw new Exception("this build takes its road heights from the map data: no HEIGHTS folder"); rh.GetField("Folder").SetValue(null, V("HEIGHTS")); rh.GetField("On").SetValue(null, true); }
        foreach (var at in V("OVERHANG").Split(';'))
        {
            var ll = at.Split(',').Select(x => double.Parse(x, Inv)).ToArray(); var key = TileKey.At(TileKind.Coarse, Proj.ToUtm(new LatLon(ll[0], ll[1]))); FloatingOrigin.Set(key.Origin); var lines = place.Whole(key); if (lines == null) continue;
            var segs = new Dictionary<(int, int), List<(long id, double2 a, double2 b, float ya, float yb, double half)>>();
            foreach (var l in lines) for (int i = 0; l.Samples != null && i + 1 < l.Samples.Count; i++) { var p = l.Samples[i]; var q = l.Samples[i + 1]; if (p.Tunnel || q.Tunnel || p.Bridge || q.Bridge || l.Kind == "track") continue; var c = ((int)math.floor((p.P.x + q.P.x) / 64), (int)math.floor((p.P.y + q.P.y) / 64)); if (!segs.TryGetValue(c, out var g)) segs[c] = g = new List<(long, double2, double2, float, float, double)>(); g.Add((l.Id, p.P, q.P, p.RoadY, q.RoadY, l.Lanes.Half)); }
            var found = new Dictionary<(int, int), (double m, double dy, double into, double2 p, long hi, long lo)>(); var bad = new double[3];
            foreach (var kv in segs) foreach (var s in kv.Value)
            {
                double2 d = s.b - s.a; double len = math.length(d); if (len < 0.5 || !RibbonMesh.Owns(key.Bounds, (s.a + s.b) / 2)) continue; d /= len; var n = new double2(-d.y, d.x); km += len / 1000; narrow += len * s.half * 2;
                for (double t = 0.5; t < len; t += 1) foreach (int side in new[] { -1, 1 })
                {
                    var p = s.a + d * t + n * (side * s.half); double y = math.lerp(s.ya, s.yb, t / len), into = 0, by = 0; long low = 0;
                    for (int x = -1; x <= 1; x++) for (int z = -1; z <= 1; z++) if (segs.TryGetValue((kv.Key.Item1 + x, kv.Key.Item2 + z), out var g)) foreach (var o in g)
                    {
                        if (o.id == s.id) continue; double2 ab = o.b - o.a; double l2 = math.max(1e-9, math.lengthsq(ab)), u = math.dot(p - o.a, ab) / l2; if (u < 0 || u > 1 || math.abs(math.dot(ab / math.sqrt(l2), d)) < 0.82) continue; double off = math.distance(p, o.a + ab * u), dy = y - math.lerp(o.ya, o.yb, u); if (off < o.half && dy > 1 && o.half - off > into) { into = o.half - off; by = dy; low = o.id; }
                    }
                    if (low == 0) continue; bad[by < 2.5 ? 0 : by < 4.5 ? 1 : 2]++; var c = ((int)math.floor(p.x / 60), (int)math.floor(p.y / 60)); found.TryGetValue(c, out var f); found[c] = (f.m + 1, math.max(f.dy, by), math.max(f.into, into), p, s.id, low);
                }
            }
            if (V("OVERHANG_WAYS") is string ow) foreach (var id in ow.Split(',').Select(long.Parse)) foreach (var l in lines.Where(l => l.Id == id && l.Samples != null)) Console.WriteLine($"WIDTH {l.Id} half {l.Lanes.Half:0.00} len {l.Length:0} from {l.Samples[0].P.x:0.0},{l.Samples[0].P.y:0.0} y {l.Samples[0].RoadY:0.0} to {l.Samples[l.Samples.Count - 1].P.x:0.0},{l.Samples[l.Samples.Count - 1].P.y:0.0} y {l.Samples[l.Samples.Count - 1].RoadY:0.0}");
            places += found.Count; for (int k = 0; k < 3; k++) sum[k] += bad[k]; Console.WriteLine($"OVERHANG {at}: 1-2.5 m {bad[0]:0} m, 2.5-4.5 m {bad[1]:0} m, over 4.5 m {bad[2]:0} m, {found.Count} places");
            if (V("OVERHANG_LIST") != null) foreach (var f in found.Values.OrderByDescending(x => x.m)) { var w = Proj.ToLatLon(new Utm33(f.p.x, f.p.y)); Console.WriteLine($"  OVER {f.m:0} m, {f.dy:0.0} m up, {f.into:0.0} m in, {w.Lat:0.00000},{w.Lon:0.00000} way {f.hi} over {f.lo}{(V("OVERHANG_LIST") == "2" ? " " + string.Join(" ", lines.Where(l => (l.Id == f.hi || l.Id == f.lo) && l.Samples != null).OrderBy(l => l.Id).Select(l => $"{l.Id}:{l.Lanes.Half:0.0}x{l.Length:0}")) : "")}"); }
        }
        Console.WriteLine($"OVERHANG all: 1-2.5 m {sum[0]:0} m, 2.5-4.5 m {sum[1]:0} m, over 4.5 m {sum[2]:0} m, {places} places; {km:0.0} km of road, {narrow / 1000 / km:0.000} m wide");
    }

    /// BARRIERS=lat,lon;...[ | near lat,lon]: the central barriers of each coarse tile as drawn: metres standing in a roundabout (on its ring or inside it), in the lanes of another road at its height, and in the lanes of the carriageways it parts (1 Jan 2027).
    [Test] public void Barriers()
    {
        CultureInfo.CurrentCulture = Inv; if (V("BARRIERS") == null) return; var place = new Place(BundleSource.InDirectory(V("DRIVE_DATA"))); TileWorld.Bare = place.Bare; double all = 0; var sum = new double[3]; double2? spot = null; if (V("NEAR") is string nr) { var x = nr.Split(',').Select(z => double.Parse(z, Inv)).ToArray(); var w = Proj.ToUtm(new LatLon(x[0], x[1])); spot = new double2(w.E, w.N); }
        if (V("HEIGHTS") != null && typeof(RoadGraph).Assembly.GetType("Rally.Roads.RoadHeights") is Type rh) { if (rh.GetField("Folder") == null) throw new Exception("this build takes its road heights from the map data: no HEIGHTS folder"); rh.GetField("Folder").SetValue(null, V("HEIGHTS")); rh.GetField("On").SetValue(null, true); Console.WriteLine("BARRIERS with the heights of " + V("HEIGHTS")); }
        double hangAll = 0;   // no road's surface within 0.6 m of its foot, shoulders and 4 m beside them counted (in a wider strip: the natural ground over 1 m under it): it hangs in the air or stands in the ground
        foreach (var at in V("BARRIERS").Split(';'))
        {
            var ll = at.Split(',').Select(x => double.Parse(x, Inv)).ToArray(); var key = TileKey.At(TileKind.Coarse, Proj.ToUtm(new LatLon(ll[0], ll[1]))); FloatingOrigin.Set(key.Origin); var lines = place.Whole(key); if (lines == null) { Console.WriteLine("BARRIERS no roads " + at); continue; }
            var given = place.Roads.SurfacesFor(key); Console.WriteLine($"BARRIERS data: {(given == null ? "none" : given.Count(x => x.Rail > 0) + (given.Any(x => x.Rail == RoadSurfaceLine.RailsKnown) ? " barriers, the register known, of " : " barriers, the register not known, of ") + given.Count)}, {lines.Count} lines"); List<int> kinds = null; var chains = given != null && given.Any(x => x.Rail == RoadSurfaceLine.RailsKnown) ? MedianBarrier.FromData(lines, given, out kinds) : MedianBarrier.Lines(lines); kinds ??= chains.Select(x => 0).ToList();   // (as MedianBarrier.Build: the register's, else the default between motorway carriageways)
            double here = 0, hang = 0; var bad = new double[3]; var places = new List<string>();
            double On(RoadPolyline l, double2 p, out float y, out double into) { double best = 1e9; y = 0; into = 0; for (int i = 0; i + 1 < l.Samples.Count; i++) { var a = l.Samples[i].P; var ab = l.Samples[i + 1].P - a; double t = math.saturate(math.dot(p - a, ab) / math.max(1e-9, math.lengthsq(ab))), d = math.distance(p, a + ab * t); if (d < best) { best = d; y = math.lerp(l.Samples[i].RoadY, l.Samples[i + 1].RoadY, (float)t); } } into = l.Lanes.Half - best; return best; }
            var rings = lines.Where(l => l.Roundabout && l.Samples != null && l.Samples.Count > 2).GroupBy(l => l.Id).Select(g => { var pts = g.SelectMany(l => l.Samples.Select(q => q.P)).ToList(); var lo = pts.Aggregate((a, b) => math.min(a, b)); var hi = pts.Aggregate((a, b) => math.max(a, b)); return (id: g.Key, c: (lo + hi) / 2, r: math.cmax(hi - lo) / 2, half: (double)g.Max(l => l.Lanes.Half), y: g.First().Samples[0].RoadY); }).ToList();
            for (int ci = 0; ci < chains.Count; ci++)
                for (int i = 0; i + 1 < chains[ci].Count; i++)
                {
                    var (a, ya) = chains[ci][i]; var (b, yb) = chains[ci][i + 1]; if (!RibbonMesh.Owns(key.Bounds, (a + b) / 2)) continue; double len = math.distance(a, b); here += len; int n = math.max(1, (int)(len / 0.5));
                    for (int k = 0; k <= n; k++)
                    {
                        double t = (double)k / n; var p = math.lerp(a, b, t); float y = math.lerp(ya, yb, (float)t); double w = len / (n + 1); int what = -1; string why = ""; { double near = 1e9; foreach (var l in lines) { if (l.Samples == null || l.Samples.Count < 2) continue; double d = On(l, p, out float ly, out _); if (d < l.Lanes.Half + RoadConstants.ShoulderOf(l.Lanes.Half) + 4 && math.abs(ly - y) < math.abs(near)) near = y - ly; } if (near == 1e9) near = y - place.Bare(new Utm33(p.x, p.y)) > 1 ? y - place.Bare(new Utm33(p.x, p.y)) : 0; if (math.abs(near) > 0.6) { hang += w; if (k == n / 2) { var q = Proj.ToLatLon(new Utm33(p.x, p.y)); places.Add($"HANGS {q.Lat:0.00000},{q.Lon:0.00000} y {y:0.0}, {near:0.0} m off the nearest road's height"); } } }
                        foreach (var r in rings) if (math.distance(p, r.c) < r.r + r.half + 0.3 && math.abs(r.y - y) < 2.5f) { what = 0; why = $"ring {r.id} r {r.r:0.0} half {r.half:0.0}, {math.distance(p, r.c):0.0} m from its middle"; }
                        if (what < 0) foreach (var l in lines) { if (l.Samples == null || l.Samples.Count < 2 || l.Roundabout) continue; var d = On(l, p, out float ly, out double into); if (into < 0.3 || math.abs(ly - y) > 2.5f || l.Oneway == 0 && d < 0.3) continue; var o = l.Oneway == 0 ? 1 : 2; if (what < 0 || into > 0) { what = o; why = $"way {l.Id} {into:0.0} m inside its edge, {d:0.0} m from its line"; } }
                        if (what >= 0) { bad[what] += w; if (k == n / 2) { var q = Proj.ToLatLon(new Utm33(p.x, p.y)); places.Add($"{new[] { "RING", "OTHER", "OWN" }[what]} {q.Lat:0.00000},{q.Lon:0.00000} kind {kinds[ci]} y {y:0.0} {why}"); } }
                        if (spot is double2 sp && k == n / 2 && math.distance(sp, p) < 45) { var q = Proj.ToLatLon(new Utm33(p.x, p.y)); Console.WriteLine($"NEAR {math.distance(sp, p):0} m {q.Lat:0.00000},{q.Lon:0.00000} kind {kinds[ci]} y {y:0.0} len {len:0.0} {(what < 0 ? "free" : why)}"); }
                    }
                }
            all += here; for (int q = 0; q < 3; q++) sum[q] += bad[q]; Console.WriteLine($"BARRIERS {at}: {here / 1000:0.0} km; in a roundabout {bad[0]:0} m, in another road's lanes {bad[1]:0} m, in its own carriageway's {bad[2]:0} m, hanging {hang:0} m"); hangAll += hang; if (V("BARRIERS_LIST") != null) foreach (var x in places) Console.WriteLine("  " + x);
        }
        Console.WriteLine($"BARRIERS all: {all / 1000:0.0} km; in a roundabout {sum[0]:0} m, in another road's lanes {sum[1]:0} m, in its own carriageway's {sum[2]:0} m, hanging {hangAll:0} m");
    }

    /// The coarse tiles' mark for a band widened (CarveSegment.Widened, since 1 Jan 2027); 0 in a build without it.
    static readonly uint Widened = typeof(CarveSegment).GetField("Widened") is FieldInfo f ? (uint)f.GetValue(null) : 0u;

    /// BEDS=lat,lon;...: in the coarse tile (8 m cells) of each point, along every road on the ground: metres of lane with drawn ground over it, and of road edge with the drawn ground over a metre lower than its own carve puts it (the edge hangs in the air). The coarse tiles' band taken for what a road keeps down, and told apart: 1 Jan 2027.
    [Test] public void Beds()
    {
        CultureInfo.CurrentCulture = Inv; if (V("BEDS") == null) return; var place = new Place(BundleSource.InDirectory(V("DRIVE_DATA"))); TileWorld.Bare = place.Bare; var wide = typeof(CarveSegment).GetField("Widened"); var flag = wide != null ? (uint)wide.GetValue(null) : 0u; var rules = new[] { (name: "the band widened", flag: 0u), (name: "told apart", flag) }; var sum = new double[4, 4]; double metres = 0; var holes = new int[4];
        foreach (var at in V("BEDS").Split(';'))
        {
            var ll = at.Split(',').Select(x => double.Parse(x, Inv)).ToArray(); var key = TileKey.At(TileKind.Coarse, Proj.ToUtm(new LatLon(ll[0], ll[1]))); FloatingOrigin.Set(key.Origin); var lines = V("BEDS_WHOLE") != null ? place.Whole(key) : place.Lines(key); if (lines == null) { Console.WriteLine("BEDS no roads " + at); continue; } var b = key.Bounds; const int N = 257;
            var segs = new List<CarveSegment>(); place.Roads.CollectCarveSegments(new Bounds25833(b.MinE - 12, b.MinN - 12, b.MaxE + 12, b.MaxN + 12), key.Origin, segs); var own = segs.ToArray(); segs = segs.OrderBy(c => (c.Flags & CarveSegment.Layer) != 0).ToList();
            for (int i = 0; i < segs.Count; i++) { var c = segs[i]; if ((c.Flags & CarveSegment.Layer) != 0) continue; c.HalfWidth += 12f; c.Ha -= RoadConstants.CarveMargin; c.Hb -= RoadConstants.CarveMargin; segs[i] = c; }
            var bare = new float[N * N]; for (int j = 0; j < N; j++) for (int i = 0; i < N; i++) bare[j * N + i] = place.Bare(new Utm33(b.MinE + i * 8, b.MinN + j * 8));
            const int Bin = 8; var start = new int[N / Bin + 2]; var items = new List<int>(); for (int c = 0; c <= N / Bin; c++) { start[c] = items.Count; float x0 = c * Bin * 8f, x1 = x0 + (Bin - 1) * 8f; for (int k = 0; k < segs.Count; k++) { float r = segs[k].Reach; if (math.max(segs[k].A.x, segs[k].B.x) + r >= x0 && math.min(segs[k].A.x, segs[k].B.x) - r <= x1) items.Add(k); } } start[N / Bin + 1] = items.Count;
            var g = new float[rules.Length][]; for (int q = 0; q < rules.Length; q++) { var job = new CarveCells { N = N, CellM = 8f, Base = bare, Segments = segs.Select(c => { if ((c.Flags & CarveSegment.Layer) == 0) c.Flags |= rules[q].flag; return c; }).ToArray(), SegmentCount = segs.Count, Heights = new float[N * N], Mask = new byte[N * N], BinStart = start, BinItems = items.ToArray(), BinCols = Bin }; for (int j = 0; j < N; j++) job.Execute(j); g[q] = job.Heights; }
            float Drawn(float[] h, double2 p) { double x = (p.x - b.MinE) / 8, y = (p.y - b.MinN) / 8; int i = (int)x, j = (int)y; float u = (float)(x - i), v = (float)(y - j); return math.lerp(math.lerp(h[j * N + i], h[j * N + i + 1], u), math.lerp(h[(j + 1) * N + i], h[(j + 1) * N + i + 1], u), v); }
            // Holes as the pit audit has them (Editor/PreviewPits): over 3 m under the natural ground with ground over 3 m higher 24 m away in 6 of 8 directions; not in a road's own cutting.
            for (int q = 0; q < rules.Length; q++)
                for (int j = 3; j < N - 3; j++) for (int i = 3; i < N - 3; i++)
                {
                    float h0 = g[q][j * N + i], dug = bare[j * N + i] - h0; if (dug < 3f) continue; int round = 0; for (int y = -3; y <= 3; y += 3) for (int x = -3; x <= 3; x += 3) if ((x != 0 || y != 0) && g[q][(j + y) * N + i + x] > h0 + 3f) round++; if (round < 6) continue;
                    var at2 = new Utm33(b.MinE + i * 8, b.MinN + j * 8); if (place.Roads.Nearest(at2, 30, RoadLayer.Ground, out var rd) && rd.Distance < rd.Flat + RoadConstants.CutRun * dug || place.Roads.Nearest(at2, 16, RoadLayer.Tunnel, out _) || place.Roads.Nearest(at2, 12, RoadLayer.Deck, out _)) continue;
                    holes[q]++; if (q == 1 && V("BEDS_HOLES") != null) { var ll3 = Proj.ToLatLon(at2); Console.WriteLine($"HOLE {ll3.Lat:0.00000},{ll3.Lon:0.00000} {dug:0.0} m"); }
                }
            var near = new Dictionary<int2, List<CarveSegment>>(); foreach (var c in own) { var lo = (int2)math.floor((math.min(c.A, c.B) - c.Reach) / 64); var hi = (int2)math.floor((math.max(c.A, c.B) + c.Reach) / 64); for (int y = lo.y; y <= hi.y; y++) for (int x = lo.x; x <= hi.x; x++) { var k = new int2(x, y); if (!near.TryGetValue(k, out var l)) near[k] = l = new List<CarveSegment>(); l.Add(c); } }
            float Own(double2 p) { var q = (float2)(p - new double2(b.MinE, b.MinN)); if (!near.TryGetValue((int2)math.floor(q / 64), out var l)) return place.Bare(new Utm33(p.x, p.y)); var s = l.Select(c => { c.A -= q; c.B -= q; return c; }).OrderBy(c => (c.Flags & CarveSegment.Layer) != 0).ToArray(); var job = new CarveCells { N = 1, CellM = 1f, Base = new[] { place.Bare(new Utm33(p.x, p.y)) }, Segments = s, SegmentCount = s.Length, Heights = new float[1], Mask = new byte[1] }; job.Execute(0); return job.Heights[0]; }
            var here = new double[4, 4]; double len = 0; var worst = new (float v, double2 p)[4, 2];
            foreach (var l in lines)
                for (int i = 0; l.Samples != null && i + 1 < l.Samples.Count; i++)
                {
                    var s = l.Samples[i]; var e = l.Samples[i + 1]; if (s.Bridge || s.Tunnel || s.Gallery || e.Bridge || e.Tunnel) continue; var m = (s.P + e.P) / 2; if (m.x < b.MinE + 20 || m.y < b.MinN + 20 || m.x > b.MaxE - 20 || m.y > b.MaxN - 20) continue; double d = math.distance(s.P, e.P); if (d < 0.01) continue; len += d; var t = (e.P - s.P) / d; var n = new double2(t.y, -t.x); float y = (s.RoadY + e.RoadY) / 2, half = l.Lanes.Half;
                    for (int side = -1; side <= 1; side += 2)
                    {
                        var lane = m + n * side * (half - 0.3); var edge = m + n * side * RoadConstants.FlatHalf(half); float own0 = Own(edge); var at0 = Own(lane);
                        for (int q = 0; q < rules.Length; q++)
                        {
                            float over = Drawn(g[q], lane) - (y + RoadConstants.RoadLift + RoadConstants.RoadRibbonLift), hang = own0 - Drawn(g[q], edge); if (at0 < y - 1f) continue;   // (the road itself lies over another here)
                            if (q == 1 && over > 0f && Drawn(g[0], lane) - (y + RoadConstants.RoadLift + RoadConstants.RoadRibbonLift) <= 0f && V("BEDS_LIST") != null) { var ll2 = Proj.ToLatLon(new Utm33(lane.x, lane.y)); var near4 = string.Join(" ", lines.Where(o => o.Samples != null && o.Id != l.Id).Select(o => (o.Id, k: o.Samples.OrderBy(z => math.distancesq(z.P, lane)).First())).Where(o => math.distance(o.k.P, lane) < 22).OrderBy(o => math.distance(o.k.P, lane)).Take(3).Select(o => $"{math.distance(o.k.P, lane):0.0}m/{o.k.RoadY - y:+0.0;-0.0}{(o.k.Bridge ? "b" : o.k.Tunnel ? "t" : "")}")); Console.WriteLine($"OVER {over:0.00} way {l.Id} half {half:0.0} {ll2.Lat:0.00000},{ll2.Lon:0.00000} near {near4}"); }
                            if (over > 0f) { here[q, 0] += d; if (over > 0.5f) here[q, 1] += d; if (over > worst[q, 0].v) worst[q, 0] = (over, lane); } if (hang > 1f) { here[q, 2] += d; if (hang > 2.5f) here[q, 3] += d; if (hang > worst[q, 1].v) worst[q, 1] = (hang, edge); }
                        }
                    }
                }
            metres += len; string At(double2 p) { var x = Proj.ToLatLon(new Utm33(p.x, p.y)); return $"{x.Lat:0.00000},{x.Lon:0.00000}"; }
            for (int q = 0; q < rules.Length; q++) { Console.WriteLine($"BEDS {at} {len / 1000:0.0} km, {rules[q].name,-16}: ground on the lane {here[q, 0]:0} m (over half a metre {here[q, 1]:0}, worst {worst[q, 0].v:0.0} at {At(worst[q, 0].p)}), edge in the air {here[q, 2]:0} m (over 2.5 m {here[q, 3]:0}, worst {worst[q, 1].v:0.0} at {At(worst[q, 1].p)})"); for (int k = 0; k < 4; k++) sum[q, k] += here[q, k]; }
        }
        for (int q = 0; q < rules.Length; q++) Console.WriteLine($"BEDS all {metres / 1000:0.0} km, {rules[q].name,-16}: ground on the lane {sum[q, 0]:0} m (over half a metre {sum[q, 1]:0}), edge in the air {sum[q, 2]:0} m (over 2.5 m {sum[q, 3]:0}), holes {holes[q]}");
    }

    /// TUBES_LIST=regions file, TUBES_SHARD=i/n (tubes.sh): in every road tunnel of the country, along it and across its lanes, and 2.5 m past its ends: the spots where a car at the road's height would not stand on the road (27 Dec 2026).
    [Test] public void Tubes()
    {
        CultureInfo.CurrentCulture = CultureInfo.DefaultThreadCurrentCulture = Inv; var file = V("TUBES_LIST"); if (file == null) return; bool decks = V("TUBES_KIND") == "bridge"; string what = decks ? "bridge" : "tunnel"; var old = typeof(TileWorld).GetField("OldRule"); /* a build with both rules: the spots before, too */ var sh = V("TUBES_SHARD").Split('/').Select(int.Parse).ToArray(); var bundle = BundleSource.InDirectory(V("DRIVE_DATA"));
        var osm = new OverpassSource(null, null) { Bundle = bundle }; var regions = new RoadRegions((b, c) => osm.FetchRoads(b, c)); var seen = new HashSet<TileKey>(); using var o = new StreamWriter(V("DRIVE_OUT")) { AutoFlush = true }; int tiles = 0, ends = 0, mouth = 0, inside = 0, mouth0 = 0, inside0 = 0; double metres = 0; var list = File.ReadAllLines(file); var sw = System.Diagnostics.Stopwatch.StartNew();
        for (int n = 0; n < list.Length; n++)
        {
            if (n / 30 % sh[1] != sh[0]) continue; var ij = list[n].Split(' '); RoadGraphData data = null; try { data = regions.Region(new RoadRegions.Key(int.Parse(ij[0]), int.Parse(ij[1])), CancellationToken.None).Result; } catch (Exception e) { o.WriteLine($"REGION {list[n]} FAILED {(e.InnerException ?? e).Message}"); }
            if (data == null) continue; var keys = new HashSet<TileKey>(); foreach (var w in data.Ways) if (w.Tags.TryGetValue(what, out var tag) && tag != "no" && w.Kind != "footway" && w.Kind != "path" && w.Kind != "cycleway") foreach (var p in w.Nodes) keys.Add(TileKey.At(TileKind.Coarse, p));
            Place place = null;   // (one for the region: its tiles share the networks)
            foreach (var key in keys)
            {
                if (!seen.Add(key)) continue;
                try
                {
                    var b = key.Bounds; if (place == null) { FloatingOrigin.Set(key.Origin); place = new Place(bundle); TileWorld.Bare = place.Bare; } var lines = place.Lines(key); if (lines == null) continue; tiles++; var world = place.World;
                    foreach (var l in lines)
                    {
                        var q = l.Samples; if (q.Count < 2 || !(decks ? q[0].Bridge : q[0].Tunnel) && !(decks ? q[q.Count - 1].Bridge : q[q.Count - 1].Tunnel) || !place.Roads.CarWay(l.Id)) continue; foreach (bool was in old != null ? new[] { false, true } : new[] { false })
                        {
                        old?.SetValue(null, was); var bad = new List<(string what, double2 at, float up)>();
                        void At(double2 p, double2 t, float y, float half, bool end)
                        {
                            if (p.x < b.MinE || p.x >= b.MaxE || p.y < b.MinN || p.y >= b.MaxN) return;
                            for (int x = -2; x <= 2; x++)
                            {
                                var u = p + new double2(t.y, -t.x) * (0.35 * half * x); world.ReferenceY = y + 0.3f; float up = world.HeightAt(FloatingOrigin.ToWorldXZ(new Utm33(u.x, u.y))) - y;
                                if (math.abs(up) > 1f) { int near = bad.FindIndex(v => math.distance(v.at, u) < 15); if (near < 0) bad.Add((end ? "MOUTH" : "INSIDE", u, up)); else if (math.abs(up) > math.abs(bad[near].up)) bad[near] = (bad[near].what, bad[near].at, up); }
                            }
                        }
                        for (int i = 0; i + 1 < q.Count; i++)
                        {
                            if (!(decks ? q[i].Bridge : q[i].Tunnel) || !(decks ? q[i + 1].Bridge : q[i + 1].Tunnel)) continue; var ab = q[i + 1].P - q[i].P; double len = math.length(ab); if (len < 0.01) continue; var t = ab / len; if (!was && q[i].P.x >= b.MinE && q[i].P.x < b.MaxE && q[i].P.y >= b.MinN && q[i].P.y < b.MaxN) metres += len;
                            for (double d = 0; d < len; d += 1) At(q[i].P + t * d, t, (float)math.lerp(q[i].RoadY, q[i + 1].RoadY, d / len), l.Lanes.Half, false);
                            foreach (bool first in new[] { true, false })
                            {
                                if (first ? i > 0 && (decks ? q[i - 1].Bridge : q[i - 1].Tunnel) : i + 2 < q.Count && (decks ? q[i + 2].Bridge : q[i + 2].Tunnel)) continue; var e = first ? q[i] : q[i + 1]; var way = first ? -t : t; var u = new Utm33(e.P.x + way.x, e.P.y + way.y);
                                if (!place.Roads.Nearest(u, 6, RoadLayer.Ground, out var g) || g.Distance > 1.5 || math.abs(g.RoadY - e.RoadY) > 1f || !place.Roads.CarWay(g.Id)) continue; if (!was) ends++;   // a mouth: a road for cars goes on
                                for (double d = -2.5; d <= 2.5; d += 0.1) At(e.P + way * d, t, e.RoadY, math.min(l.Lanes.Half, g.Half), true);
                            }
                        }
                        foreach (var v in bad) { if (was) { if (v.what == "MOUTH") mouth0++; else inside0++; } else if (v.what == "MOUTH") mouth++; else inside++; var ll = Proj.ToLatLon(new Utm33(v.at.x, v.at.y)); o.WriteLine($"{(was ? "BEFORE " : "")}{v.what} {ll.Lat:0.00000},{ll.Lon:0.00000} way {l.Id} the ground {v.up:0.0} m off the road"); }
                        }
                    }
                }
                catch (Exception e) { o.WriteLine($"TILE {key} FAILED {(e.InnerException ?? e).Message}"); }
                if (tiles % 20 == 0) Console.WriteLine($"{V("TUBES_SHARD")}: {n}/{list.Length} tiles {tiles} {sw.Elapsed.TotalSeconds:0} s");
            }
        }
        o.WriteLine($"DONE tiles {tiles}, {metres / 1000:0} km of {what}, {ends} mouths; faults at mouths {mouth}, inside {inside}; before {mouth0} and {inside0}"); Console.WriteLine("done");
    }

    static Meter One(Place place, StageRoute stage, RoadLine road, string who, float dt, float limit, WinterRoad winter, Tyres tyres, float from)
    {
        var m = new Meter(); var spec = CarSpec.For(CarKind.Porsche); var world = place.World; bool learner = who != "race" && who != "free"; bool trace = V("DRIVE_TRACE") != null;
        Func<float2, LearnerGround> probe = place.Rules.LearnerProbe; var guide = new LearnerGuide { Road = place.Rules.LearnerRoad, MayLeave = place.Rules.LearnerMayLeave };
#if BENDS
        guide.Ahead = place.Rules.roadAhead; place.Rules.roadAhead.Clear(); place.Rules.stage = who == "gasfree" ? null : stage; place.Rules.bendCap = float.PositiveInfinity; place.Rules.nextBendLook = 0;
#endif
        void Level(float y) => world.ReferenceY = y;
        OpponentCar ai = null; var s = CarState.Create(spec, 1);
        float LevelOf(float2 xz) => StartSnap.Level(place.Roads, FloatingOrigin.ToUtm(xz));
        void Put(float2 xz, float yaw) { guide.Disarm(); Level(float.NaN); CarSim.Reset(ref s, spec, world, xz, yaw, LevelOf(xz)); m.Placed(); }
        if (who == "race") { ai = new OpponentCar(CarKind.Porsche, stage); ai.Path.SetRoute(stage, road); ai.Path.Winter = winter; ai.Path.Tyres = tyres; ai.Path.SurfaceAt = world.SurfaceAt; ai.Path.HalfAt = xz => place.Roads.NearestCarRoad(FloatingOrigin.ToUtm(xz), 4, RoadLayer.Any, out var h) ? h.Half : 0f; ai.Path.LevelAt = place.Rules.RoadLevel; ai.Place(from, world, true); }
        else { var p = stage.SampleAtDistance(from + 1f); var at = p.XZ; var u = FloatingOrigin.ToUtm(at); float yaw = p.Yaw; if (StartSnap.InLane(place.Roads, u, (double2)CarSim.Forward(yaw), out var lane, out float y)) { at = FloatingOrigin.ToWorldXZ(new Utm33(lane.x, lane.y)); yaw = y; } if (V("DRIVE_FROM") is string pose) { var q = pose.Split(','); at = FloatingOrigin.ToWorldXZ(Proj.ToUtm(new LatLon(double.Parse(q[0], Inv), double.Parse(q[1], Inv)))); yaw = float.Parse(q[2], Inv) * math.TORADIANS; } Put(at, yaw); }
        CarInput given = default; float keys = 0, key = 0, still = 0, away = 0, lastEnsure = 0, hold = 0; bool wasOff = false; float2 roadDir = CarSim.Forward(s.Yaw); var rnd = new System.Random(5); float decide = 0, patience = float.Parse(V("DRIVE_STUCK", "3"), Inv);
        // DRIVE_TRAFFIC=1: the game's traffic (NORMAL) round the car, its contacts by GameController.Traffic's rules (no flight, no roll).
        Rally.Traffic.TrafficNet net = null; Rally.Traffic.TrafficSim sim = null; var others = new List<Rally.Traffic.TrafficObstacle>(); float netAt = -9f; place.Rules.trafficSim = null;
        LearnerBends.OwnLane = V("DRIVE_OWNLANE") != null; if (V("DRIVE_TRAFFIC") != null && ai == null) { net = new Rally.Traffic.TrafficNet(); sim = new Rally.Traffic.TrafficSim(net) { Cap = 32, Reach = 700f }; if (V("DRIVE_BLIND") == null) place.Rules.trafficSim = sim; }
        for (float t = 0; t < limit; t += dt)
        {
            if (sim != null)
            {
                if (net.Stale(place.Roads) && t - netAt > 3f) { netAt = t; var e = net.BuildSteps(place.Roads, () => true); while (e.MoveNext()) { } sim.Remap(); }
                var me = FloatingOrigin.ToUtm(s.Pos); var f = CarSim.Forward(s.Yaw); var mine = new double2(me.E, me.N) + (double2)(f * spec.BodyZ); others.Clear();
                others.Add(new Rally.Traffic.TrafficObstacle { Position = mine, Velocity = s.Vel, Forward = f, HalfLength = spec.BodySize.z * 0.5f, HalfWidth = spec.BodySize.x * 0.5f, Mass = spec.Mass }); sim.Step(dt, new double2(me.E, me.N), f, others);
                foreach (var hit in sim.Hits) { m.Event("hit", hit.ClosingSpeed * 3.6f, s, FormattableString.Invariant($"{s.SpeedKmh:0} km/h into {hit.ClosingSpeed * 3.6f:0}")); var n = (float2)hit.Normal; CarController.CarHit(ref s, n * (1.15f * hit.ClosingSpeed * hit.Mass / (spec.Mass + hit.Mass)), new float3(n.x, 0, n.y), hit.ClosingSpeed, hit.Mass, true); }
                foreach (var push in sim.Pushes) { var n = (float2)push.Normal; s.Pos.xz += n * push.Depth; s.VisualPos.xz += n * push.Depth; float into = math.dot(s.Vel, n); if (into < 0f) CarController.CarHit(ref s, -n * into, new float3(n.x, 0, n.y), 0f, 0f, true); }
            }
            if (t - lastEnsure > 0.5f) { lastEnsure = t; Level(float.NaN); var c = ai != null ? ai.State : s; place.Ensure(FloatingOrigin.ToUtm(c.Pos.xz)); place.Ensure(FloatingOrigin.ToUtm(c.Pos.xz + c.Vel * 2f)); }
            if (ai != null)
            {
                if (ai.Finished) break; ai.Step(dt, world, stage, true, false); s = ai.State; Level(s.Pos.y); bool offRoad = !OnRoad(world, s); m.Frame(s, ai.LastInput, dt, offRoad, true, "");
                if (offRoad && !wasOff) m.Event("left", s.SpeedKmh, s, FormattableString.Invariant($"{s.SpeedKmh:0} km/h")); wasOff = offRoad;
                if (ai.StuckFor > 4f) { m.Event("stuck", 0, s, ""); m.Stuck += ai.StuckFor; ai.Place(ai.S + 15f, world, true); m.Placed(); }
                continue;
            }
            var q = stage.Nearest(s.Pos.xz, 200f); if (q.Hit && q.S > stage.Length - 30f) break;
            var input = new CarInput { Throttle = 1f, Tyres = tyres, Winter = winter, GripMode = SlideMode.Minimal };
            if (!who.StartsWith("gas") && q.Hit)
            {
                // A player with the touch buttons: aims at the line ahead and presses a button or none ten times a second, so that the wound-on lock comes near what the
                // bend needs. "touch" never lifts (LEARNER is there for that); "free" (no LEARNER) keeps to 90 km/h and slows for the bends at 0.5 g.
                float look = 6f + 0.7f * s.Speed; var aim = stage.SampleAtDistance(q.S + look); var to = aim.XZ + CarSim.Right(aim.Yaw) * 1.2f - s.Pos.xz; decide -= dt;
                if (decide <= 0)
                {
                    decide = 0.1f; float x = math.dot(to, CarSim.Right(s.Yaw)), z = math.dot(to, CarSim.Forward(s.Yaw)); if (z < 0) x = math.sign(x) * look; float kappa = 2f * x / math.max(1f, x * x + z * z), full = math.tan(CarSim.SteerAngle(spec, s.Speed, 1f)) / spec.Wheelbase;
                    float want = math.clamp(kappa / full, -1f, 1f); key = math.abs(want) > 0.08f && math.abs(want) > math.abs(keys) - 0.05f || want * keys < 0 && math.abs(want) > 0.08f ? math.sign(want) : 0;
                    float v = 25f; for (float d = 5f; d < 90f; d += 10f) { float bend = math.abs(CarSim.WrapAngle(stage.SampleAtDistance(q.S + d + 6f).Yaw - stage.SampleAtDistance(q.S + d - 6f).Yaw)) / 12f; v = math.min(v, math.sqrt((winter == WinterRoad.Bare ? 5f : 1.5f) / math.max(bend, 1e-3f) + 2f * (winter == WinterRoad.Bare ? 4f : 1.2f) * d)); }
                    hold = s.Speed > v + 1.5f ? -1 : s.Speed > v ? 0 : 1;
                }
                keys = CarController.RampKeySteer(keys, key, s.Speed, dt); input.Steer = keys; if (who == "free") { input.Throttle = hold > 0 ? 1 : 0; input.Brake = hold < 0 ? 0.6f : 0; }
            }
            Level(s.Pos.y); place.Rules.car.State = s; LearnerCar before = default; bool on = place.Rules.LearnerRoad(s.Pos.xz, math.lengthsq(s.Vel) > 1 ? s.Vel : CarSim.Forward(s.Yaw), out _, out _);
#if BENDS
            if (learner && V("DRIVE_NOBENDS") == null) { var c = place.Rules.car; c.Spec = spec; c.Winter = winter; c.Tyres = tyres; c.Guide = guide; c.LastInput = given; float cap = place.Rules.BendCap(ref s, dt); s.Governor = cap < spec.TopSpeed / 3.6f ? math.max(cap, 0.01f) : 0f;   /* as UpdateGovernor: 0 is no cap */ s.GovernorPull = place.Rules.bendPull; if (place.Rules.roadAhead.TwoWay && Aside(place, s) < -0.3f) m.Wrong += dt; if (place.Rules.roadAhead.Count > 0 && s.Speed > 2f && math.abs(Aside(place, s)) < 20f) { float half = place.Rules.roadAhead.Half[0]; bool over = math.abs(Aside(place, s)) + spec.Track * 0.5f > half; if (place.Rules.roadAhead.TwoWay) m.Two += dt; if (over) m.Verge += dt; if (half < 2.3f) { m.Narrow += dt; if (over) m.NarrowVerge += dt; } } m.Bend(place.Rules.roadAhead.Heading, place.Rules.roadAhead.Count, s, cap, dt); Level(s.Pos.y); }
#endif
            if (learner) input = CarController.LearnerInput(guide, ref s, spec, input, probe, dt, out before);
            CarSim.Step(ref s, spec, input, world, stage, ReadOnlySpan<WallBox>.Empty, dt); given = input;
            float drove = math.length(s.Vel); if (learner) CarController.LearnerKerb(guide, ref s, spec, before, probe, dt);
            Rail(place, guide, learner, before, ref s, spec, drove, dt, m);
            bool off = !OnRoad(world, s); m.Frame(s, input, dt, off, on, FormattableString.Invariant($"{(off ? "OFF " : "")}{(on ? "" : "road ends ")}{(guide.Out ? "out " : guide.Armed || !learner ? "" : "disarmed ")}steer {input.Steer:0.00}"));
            if (off && !wasOff) m.Event("left", s.SpeedKmh, s, FormattableString.Invariant($"{s.SpeedKmh:0} km/h {(on ? "" : "road ends")}")); wasOff = off;
            if (trace) { var u = FloatingOrigin.ToUtm(s.Pos); { var g = Proj.ToLatLon(u); Console.WriteLine(FormattableString.Invariant($"{t:0.000} {g.Lat:0.00000},{g.Lon:0.00000} E {u.E:0.00} N {u.N:0.00} y {s.VisualPos.y:0.00} v {s.SpeedKmh:0.0} vr {s.VR:0.0} yaw {math.degrees(s.Yaw):0.0} yv {s.YawVel:0.00} steer {input.Steer:0.00} brk {input.Brake:0.0} bias {guide.Bias:0.00} free {guide.Free:0.0} holds {guide.Holds} cap {s.Governor * 3.6f:0} side {Aside(place, s):0.0} {(guide.Armed ? "A" : "-")}{(guide.Out ? "O" : "-")}{(on ? "R" : "-")}{(off ? "X" : "-")}{(s.Grounded ? "" : " AIR")} {s.SurfaceKind}") + Heads(place) + Others(sim, s)); } }
            if (!off && s.Speed > 2f) roadDir = CarSim.Forward(s.Yaw); still = s.Speed < 1.5f ? still + dt : 0; if (still > 1f) m.Stuck += dt; away = off ? away + dt : 0;
            if (still > patience || away > 6f)
            {
                // TO ROAD, as the player would press it, then 15 m further on along the route: the survey goes on.
                m.Event(still > patience ? on ? "stuck" : "stuckend" : "lost", 0, s, on ? "" : "road ends"); still = away = 0; var near = stage.Nearest(s.Pos.xz, 400f); var p = stage.SampleAtDistance((near.Hit ? near.S : 0) + 15f); Put(p.XZ, p.Yaw);
            }
        }
        Level(float.NaN); return m;
    }
    /// DRIVE_MAP=E,N,headingdeg: where LEARNER may drive round a point, heading up (0.5 m a letter): # not, . a road's band, , a junction or car park. With DRIVE_LEVEL=y: the ground over that height for a car there (t: in a tube).
    static void Map(Place place, string at)
    {
        var v = at.Split(',').Select(x => double.Parse(x, Inv)).ToArray(); var u = new Utm33(v[0], v[1]); place.Ensure(u); var c = FloatingOrigin.ToWorldXZ(u); float yaw = (float)(v[2] * Math.PI / 180); var f = CarSim.Forward(yaw); var r = CarSim.Right(yaw); float half = v.Length > 3 ? (float)v[3] : 14f;
        place.World.ReferenceY = float.NaN; place.World.ReferenceY = V("DRIVE_Y") is string ry ? float.Parse(ry, Inv) : place.World.HeightAt(c); place.Rules.car.State.Pos = new float3(c.x, place.World.ReferenceY, c.y);
        if (V("DRIVE_AT") != null) foreach (var layer in new[] { RoadLayer.Ground, RoadLayer.Deck, RoadLayer.Tunnel }) for (float z = 1f; z >= -1f; z -= 0.25f) if (place.Roads.Nearest(FloatingOrigin.ToUtm(c + f * z), 16, layer, out var q)) Console.WriteLine(FormattableString.Invariant($"{z} {layer} way {q.Id} distance {q.Distance:0.00} half {q.Half:0.00} flat {q.Flat:0.00} y {q.RoadY:0.00} car {place.Roads.CarWay(q.Id)} surface {place.World.SurfaceAt(c + f * z)} may {place.World.CarMayDrive(c + f * z)}"));
        if (V("DRIVE_LEVEL") is string lv) { place.World.ReferenceY = float.Parse(lv, Inv); for (float z = 12f; z >= -12f; z -= 1f) { var l = new System.Text.StringBuilder(); for (float x = -half; x <= half; x += 1f) { var p = c + f * z + r * x; l.Append(FormattableString.Invariant($"{(place.World.TunnelWayAt(p, out _) ? 't' : ' ')}{place.World.HeightAt(p) - place.World.ReferenceY,4:0.0}")); } Console.WriteLine($"{z,4} {l}"); } return; }
        for (float z = 40f; z >= -10f; z -= 1f) { var l = new System.Text.StringBuilder(); for (float x = -half; x <= half; x += 0.5f) { var p = c + f * z + r * x; bool ok = place.Rules.LearnerProbe(p) != LearnerGround.Blocked; bool road = place.Rules.CarRoadUnder(p, 8, out var h) && h.Distance <= h.Half; l.Append(math.abs(x) < 0.3f && math.abs(z) < 0.6f ? 'C' : !ok ? '#' : road ? h.Distance < 0.5 ? '|' : '.' : ','); } var w = place.Rules.CarRoadUnder(c + f * z, 8, out var g) ? FormattableString.Invariant($"  way {g.Id} off {g.Distance:0.0} half {g.Half:0.0} dir {math.degrees(math.atan2(g.Tangent.x, g.Tangent.y)):0} y {g.RoadY:0.0}") : ""; Console.WriteLine($"{z,4} {l}{w}"); }
    }
    /// DRIVE_STEPS=1: along the route as a car drives it (its own height carried on), where the ground under it steps by over 0.4 m in 0.5 m, and what each layer says there.
    static void Steps(Place place, StageRoute stage, string name, StreamWriter o)
    {
        var w = place.World; int steps = 0;
        foreach (float x in new[] { 0f, 1.5f })
        {
            float y = float.NaN, last = -99f; w.ReferenceY = float.NaN; { var p = stage.SampleAtDistance(5f); var l = StartSnap.Level(place.Roads, FloatingOrigin.ToUtm(p.XZ)); w.ReferenceY = l + 0.5f; }
            for (float s = 5f; s < stage.Length - 5f; s += 0.5f)
            {
                var p = stage.SampleAtDistance(s); var c = p.XZ + CarSim.Right(p.Yaw) * x; float now = w.HeightAt(c);
                if (!float.IsNaN(y) && math.abs(now - y) > 0.4f && s - last > 10f)
                {
                    last = s; steps++; var g = Proj.ToLatLon(FloatingOrigin.ToUtm(c)); string say(float2 q) { var b = ""; foreach (var layer in new[] { RoadLayer.Ground, RoadLayer.Deck, RoadLayer.Tunnel }) if (place.Roads.Nearest(FloatingOrigin.ToUtm(q), 16, layer, out var h)) b += FormattableString.Invariant($" {layer} {h.Id} d {h.Distance:0.0} flat {h.Flat:0.0} y {h.RoadY:0.0}{(layer == RoadLayer.Tunnel ? FormattableString.Invariant($" tube {h.TubeHalf:0.0}") : "")};"); if (place.Roads.JunctionSurfaceAt(FloatingOrigin.ToUtm(q), out float jy, out _, out bool area)) b += FormattableString.Invariant($" {(area ? "area" : "junction")} y {jy:0.0};"); return b; }
                    o.WriteLine(FormattableString.Invariant($"STEP {name} {g.Lat:0.00000},{g.Lon:0.00000} side {x} {y:0.0} -> {now:0.0} | before:{say(c - CarSim.Forward(p.Yaw) * 0.5f)} | after:{say(c)} natural {place.Bare(FloatingOrigin.ToUtm(c)):0.0}"));
                }
                y = now; w.ReferenceY = now;
            }
        }
        o.WriteLine($"STEPS {name} {steps}");
    }
    /// DRIVE_SLOTS=1: along the route, 2.5 m to each side, the spots that are no road between two that are, a metre before and after (what the car meets as a slot across its lane), and how deep they are.
    static void Slots(Place place, StageRoute stage, string name, StreamWriter o)
    {
        var w = place.World; int slots = 0; float last = -99f, deep = 0f; string at = ""; double jolts = 0;
        void Flush() { if (at != "") { slots++; o.WriteLine(FormattableString.Invariant($"SLOT {name} {at} deep {deep:0.00}")); if (deep > 0.1f) jolts++; } at = ""; deep = 0f; }
        for (float s = 5f; s < stage.Length - 5f; s += 0.1f)
        {
            var p = stage.SampleAtDistance(s); var q = place.Rules.CarRoadUnder(p.XZ, 6, out var h); w.ReferenceY = float.NaN; if (!q) continue; w.ReferenceY = h.RoadY + 0.3f; var f = CarSim.Forward(p.Yaw); var r = CarSim.Right(p.Yaw);
            for (float x = -2.5f; x <= 2.5f; x += 0.5f)
            {
                var c = p.XZ + r * x; if (w.CarMayDrive(c) || !w.CarMayDrive(c + f) || !w.CarMayDrive(c - f)) continue;
                if (s - last > 3f) Flush(); last = s; deep = math.max(deep, math.abs(w.HeightAt(c) - 0.5f * (w.HeightAt(c + f) + w.HeightAt(c - f)))); if (at == "") { var l = Proj.ToLatLon(FloatingOrigin.ToUtm(c)); at = FormattableString.Invariant($"{l.Lat:0.00000},{l.Lon:0.00000} side {x:0.0} {(h.Bridge ? "deck" : h.Tunnel ? "tube" : "ground")}"); }
            }
        }
        Flush(); o.WriteLine(FormattableString.Invariant($"SLOTS {name} {stage.Length / 1000:0.0} km {slots} slots, {jolts:0} over 10 cm deep"));
    }
    /// The cars within 90 m: metres ahead and to the right of ours, their speed along our way (km/h).
    static string Others(Rally.Traffic.TrafficSim sim, in CarState s)
    {
        if (sim == null) return ""; var b = new System.Text.StringBuilder(" ||"); for (int i = 0; i < sim.Cars.Length; i++) { if (!sim.Cars[i].Alive) continue; sim.Pose(i, out var p, out var t, out float y); var d = FloatingOrigin.ToWorldXZ(new Utm33(p.x, p.y)) - s.Pos.xz; if (math.length(d) > 90f) continue; b.Append(FormattableString.Invariant($" [{math.dot(d, CarSim.Forward(s.Yaw)):0} {math.dot(d, CarSim.Right(s.Yaw)):0.0} {3.6f * sim.Cars[i].V * math.dot((float2)t, CarSim.Forward(s.Yaw)):0} dodge {sim.Cars[i].Dodge:0.0}]")); }
        return b.ToString();
    }
    static float Aside(Place place, in CarState s)
    {
#if BENDS
        var a = place.Rules.roadAhead; if (a.Count > 0) return math.dot(s.Pos.xz - a.Line[0], CarSim.Right(a.Heading[0]));
#endif
        return 0f;
    }
    static string Heads(Place place)
    {
#if BENDS
        var a = place.Rules.roadAhead; return " | end " + (a.TwoWay ? "2way " : "") + (a.Meets ? "MEETS " : "") + (a.End * 3.6f).ToString("0") + " " + string.Join(" ", Enumerable.Range(0, a.Count).Select(i => math.degrees(a.Heading[i]).ToString("0")));
#else
        return "";
#endif
    }
    /// The solid sides of a bridge or a tunnel (no PhysX here): the car's middle no nearer to them than half its width, by CarController's rules (ApplyWallHit, LearnerWall).
    static void Rail(Place place, LearnerGuide guide, bool learner, in LearnerCar was, ref CarState s, in CarSpec spec, float drove, float dt, Meter m)
    {
        var u = FloatingOrigin.ToUtm(s.Pos.xz); if (!place.World.RoadUnder(s.Pos.xz, 1, out var h) || !h.Bridge && !h.Tunnel) return;
        float edge = h.Tunnel ? h.TubeHalf : RoadConstants.DeckHalf(h.Half) - 0.24f, over = (float)h.Distance + spec.Body.x * 0.5f - edge; if (over <= 0 || h.Distance < 0.1) return;
        var n = (float2)math.normalize(h.Point - new double2(u.E, u.N)); if (place.Rules.MayDrive(s.Pos.xz - n * (spec.Body.x * 0.5f + 1.2f))) return;   // another deck or road beside it: open there
        float into = CarSim.ApplyWallHit(ref s, n, over); CarSim.SyncBodyVelocity(ref s); s.VisualPos.xz = s.Pos.xz; if (into > 1f) m.Event("rail", into * 3.6f, s, FormattableString.Invariant($"{s.SpeedKmh:0} km/h"));
        if (!learner || !guide.GoesOn(was.Pos, was.Vel, CarSim.Forward(was.Yaw), drove, dt, out var onward, out var aside)) return;
        s.Vel = onward; s.Pos.xz += aside; s.VisualPos.xz += aside; float turn = math.clamp(CarSim.WrapAngle(math.atan2(onward.x, onward.y) - s.Yaw), -3f * dt, 3f * dt); s.Yaw = CarSim.WrapAngle(s.Yaw + turn); s.VisualRotation = math.mul(quaternion.RotateY(turn), s.VisualRotation); s.YawVel = 0f; CarSim.SyncBodyVelocity(ref s);
    }
    static bool OnRoad(TileWorld w, in CarState s) { var a = w.SurfaceAt(s.Pos.xz); return a == Surface.Asphalt || a == Surface.Gravel; }
}
