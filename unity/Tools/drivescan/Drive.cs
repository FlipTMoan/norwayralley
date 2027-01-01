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
        place.World.ReferenceY = float.NaN; place.World.ReferenceY = place.World.HeightAt(c); place.Rules.car.State.Pos = new float3(c.x, place.World.ReferenceY, c.y);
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
