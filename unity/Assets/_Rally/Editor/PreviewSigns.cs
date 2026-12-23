using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using Rally.Core;
using Rally.Gameplay;
using Rally.World;
using Unity.Mathematics;
using UnityEngine;

namespace Rally.Editor
{
    /// <summary>
    /// <c>-previewSigns</c>: the road sign survey. Once the overlay queue is idle, every built sign post of the loaded tiles is
    /// compared with the ground it stands on now (<c>TileWorld.HeightAt</c> at each foot; a foot more than 5 cm off is
    /// <b>floating</b> or <b>sunk</b>), and listed with its plates top to bottom (DIR/sign_posts.tsv, DIR/sign_survey.txt). Shots:
    /// the 10 posts with the most plates from 7 m in front of their busiest face (20_post_*) and the 6 worst floating feet
    /// (21_float_*). The posts are not rebuilt first: the survey sees them as the game drew them.
    /// <c>-previewSignAt "LAT,LON;…"</c>: instead of those shots, the post nearest each point (within 40 m) from 7 m in front of
    /// each of its faces and from the side (22_at*).
    /// </summary>
    public static partial class PreviewShots
    {
        static bool signSurvey;

        static void SignReport()
        {
            var inv = CultureInfo.InvariantCulture;
            var layer = (SignLayer)typeof(GameController).GetField("signs", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(game);
            var tiles = (IDictionary)typeof(SignLayer).GetField("tiles", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(layer);
            var tsv = new StringBuilder("tile\tpost\te\tn\tplates\tfaces\tground\tfoot\tdelta\tnvdb_z\tstack\n");
            var posts = new List<(SignPost post, int faces, float topY)>();
            var feet = new List<(float2 xz, float foot, float ground)>();
            int built = 0, floating = 0, sunk = 0, footCount = 0, postsTotal = 0, platesTotal = 0;
            var perPost = new SortedDictionary<int, int>();
            foreach (var t in tiles.Values)
            {
                var key = (TileKey)Field(t, "Key");
                var list = (List<SignPost>)Field(t, "Posts");
                var tf = new List<(float3 foot, float height, float radius)>();
                bool drawn = layer.FeetOf(key, tf);
                postsTotal += list.Count;
                foreach (var p in list) { platesTotal += p.Plates.Count; perPost.TryGetValue(p.Plates.Count, out var c); perPost[p.Plates.Count] = c + 1; }
                if (!drawn) continue;
                built++;
                var origin = (float3)FloatingOrigin.ToWorld(key.Origin, 0);
                foreach (var (foot, height, _) in tf)
                {
                    var w = origin + foot;
                    float g = world.HeightAt(w.xz);
                    footCount++;
                    if (w.y - g > 0.05f) floating++;
                    else if (w.y - g < -0.05f) sunk++;
                    feet.Add((w.xz, w.y, g));
                }
                foreach (var p in list)
                {
                    var xz = FloatingOrigin.ToWorldXZ(p.Position);
                    float g = world.HeightAt(xz);
                    // the foot the mesh used: the nearest recorded foot
                    float foot = float.NaN, best = 1.5f;
                    foreach (var (f, _, _) in tf) { float d = math.distance((origin + f).xz, xz); if (d < best) { best = d; foot = origin.y + f.y; } }
                    var faces = new List<double2>();
                    var stack = new StringBuilder();
                    double nz = double.NaN;
                    foreach (var pp in p.Plates)
                    {
                        if (!double.IsNaN(pp.Plate.Height)) nz = pp.Plate.Height;
                        int fi = faces.FindIndex(f => math.dot(f, pp.Face) > 0.7);
                        if (fi < 0) { faces.Add(pp.Face); fi = faces.Count - 1; }
                        stack.Append($"{(stack.Length > 0 ? " " : "")}{pp.Plate.Code}[f{fi} o{pp.Plate.Order} {pp.Plate.Side}]");
                    }
                    tsv.Append($"{key}\t{p.Id}\t{p.Position.E.ToString("0.00", inv)}\t{p.Position.N.ToString("0.00", inv)}\t{p.Plates.Count}\t{faces.Count}\t{g.ToString("0.00", inv)}\t{foot.ToString("0.00", inv)}\t{(foot - g).ToString("0.00", inv)}\t{nz.ToString("0.00", inv)}\t{stack}\n");
                    posts.Add((p, faces.Count, foot));
                }
            }
            File.WriteAllText(Path.Combine(outDir, "sign_posts.tsv"), tsv.ToString());
            var sum = new StringBuilder();
            sum.Append($"tiles {tiles.Count}, built {built}; posts {postsTotal}, plates {platesTotal}\n");
            sum.Append("plates per post:"); foreach (var kv in perPost) sum.Append($" {kv.Key}:{kv.Value}"); sum.Append('\n');
            sum.Append($"feet {footCount}: floating (>5 cm over the ground now) {floating}, sunk (>5 cm under) {sunk}\n");
            feet.Sort((a, b) => math.abs(b.foot - b.ground).CompareTo(math.abs(a.foot - a.ground)));
            for (int i = 0; i < math.min(15, feet.Count); i++) sum.Append($"  worst foot {i}: {FloatingOrigin.ToUtm(feet[i].xz)} foot {feet[i].foot:0.00} ground {feet[i].ground:0.00} ({feet[i].foot - feet[i].ground:+0.00;-0.00})\n");
            TubeReport(posts, sum);
            File.WriteAllText(Path.Combine(outDir, "sign_survey.txt"), sum.ToString());
            Debug.Log("PreviewShots signs:\n" + sum);

            var argv = System.Environment.GetCommandLineArgs();
            int ai = System.Array.IndexOf(argv, "-previewSignAt");
            if (ai >= 0 && ai + 1 < argv.Length)
            {
                int k = 0;
                foreach (var spot in argv[ai + 1].Split(';'))
                {
                    var ll = spot.Split(',');
                    if (ll.Length != 2) continue;
                    var utm = Proj.ToUtm(new LatLon(double.Parse(ll[0], inv), double.Parse(ll[1], inv)));
                    SignPost best = null; double bd = 40;
                    foreach (var (p, _, _) in posts) { double d = math.distance(new double2(p.Position.E, p.Position.N), new double2(utm.E, utm.N)); if (d < bd) { bd = d; best = p; } }
                    if (best == null) { Debug.Log($"PreviewShots signs: no post within 40 m of {spot}"); continue; }
                    var stack = new StringBuilder();
                    foreach (var pp in best.Plates) stack.Append($" {pp.Plate.Code}[{pp.Plate.Size} o{pp.Plate.Order} face {pp.Face.x:0.00},{pp.Face.y:0.00} key {pp.Design.Key} {pp.Design.Shape} {pp.Design.WidthMm:0}x{pp.Design.HeightMm:0}]");
                    Debug.Log($"PreviewShots signs: post {best.Id} at {best.Position} ({bd:0.0} m from {spot}):{stack}");
                    float2 at = FloatingOrigin.ToWorldXZ(best.Position);
                    var dirs = new List<double2>();
                    foreach (var pp in best.Plates) if (!dirs.Exists(f => math.dot(f, pp.Face) > 0.7)) dirs.Add(pp.Face);
                    int j = 0, kk = k++;
                    foreach (var f in dirs)
                    {
                        var dir = (float2)math.normalizesafe(f);
                        int jj = j++;
                        shots.Enqueue(($"22_at{kk}_face{jj}", () => Look(at + dir * 7f, 1.6f, at, 2.0f)));
                        shots.Enqueue(($"22_at{kk}_face{jj}_side", () => Look(at + dir * 4f + new float2(dir.y, -dir.x) * 4f, 1.6f, at, 1.9f)));
                    }
                }
                return;
            }
            posts.Sort((a, b) => b.post.Plates.Count.CompareTo(a.post.Plates.Count));
            var car = FloatingOrigin.ToUtm(((float3)UnityEngine.Object.FindAnyObjectByType<Rally.Vehicle.CarController>().transform.position).xz);
            for (int i = 0; i < math.min(10, posts.Count); i++)
            {
                var p = posts[i].post;
                // the face direction most plates of the post look along
                double2 face = p.Plates[0].Face; int most = 0;
                foreach (var a in p.Plates) { int n = 0; foreach (var b in p.Plates) if (math.dot(a.Face, b.Face) > 0.7) n++; if (n > most) { most = n; face = a.Face; } }
                float2 at = FloatingOrigin.ToWorldXZ(p.Position), dir = (float2)math.normalizesafe(face);
                int k = i;
                shots.Enqueue(($"20_post_{k}_{p.Plates.Count}plates", () => Look(at + dir * 7f, 1.5f, at, 2.0f)));
                shots.Enqueue(($"20_post_{k}_side", () => Look(at + dir * 4f + new float2(dir.y, -dir.x) * 5f, 1.5f, at, 1.6f)));
            }
            for (int i = 0; i < math.min(6, feet.Count); i++)
            {
                if (math.abs(feet[i].foot - feet[i].ground) < 0.05f) break;
                var at = feet[i].xz; float y = feet[i].foot;
                shots.Enqueue(($"21_float_{i}", () => Look(at + new float2(4f, 3f), 1.2f, at, 0.8f, y)));
            }
        }

        /// <summary>
        /// The tube part of -previewSigns (owner 2026-12-20, Tåsentunnelen: "The tunnel is undrivable"): every sign post, street light and
        /// traffic-signal pole whose foot stands inside a road tube (TileWorld.TunnelAt at the foot) at its level: on a tube's flat band (in
        /// the car's way), or a street light or signal pole anywhere in the tube (the tubes' own lamps are drawn by the tube). Both
        /// counts must be 0 (DIR/tube_props.tsv lists each with its coordinates).
        /// </summary>
        /// <summary>Inside a road tube at height <paramref name="y"/> as the game decides it (TileWorld.TunnelAt with that reference).</summary>
        static bool InsideTube(Utm33 at, float y)
        {
            float was = world.ReferenceY;
            world.ReferenceY = y + 0.5f;
            try { return world.TunnelAt(FloatingOrigin.ToWorldXZ(at), out _); }
            finally { world.ReferenceY = was; }
        }

        /// <summary>
        /// <c>-previewTubeProbe "E,N"</c> (debugging a stuck car in a tube): the tube pieces within 60 m (DIR/tube_pieces.tsv: ends, heights,
        /// half width, portal ends) and every triangle of the tunnel colliders within 40 m (DIR/tube_solid.tsv, EPSG:25833 and height).
        /// </summary>
        static void TubeProbe(IRoadQuery roads)
        {
            var arg = Arg(System.Environment.GetCommandLineArgs(), "-previewTubeProbe");
            if (arg == null) return;
            var inv = CultureInfo.InvariantCulture;
            var en = arg.Split(',');
            var c = new Utm33(double.Parse(en[0], inv), double.Parse(en[1], inv));
            var pieces = new List<TunnelPiece>();
            roads.TunnelSegmentsNear(c, 60, pieces);
            var t = new StringBuilder("ae\tan\tbe\tbn\tya\tyb\thalf\tportal_a\tportal_b\n");
            foreach (var q in pieces) t.Append(string.Format(inv, "{0:0.00}\t{1:0.00}\t{2:0.00}\t{3:0.00}\t{4:0.00}\t{5:0.00}\t{6:0.00}\t{7}\t{8}\n", q.A.x, q.A.y, q.B.x, q.B.y, q.Ya, q.Yb, q.Half, q.PortalA, q.PortalB));
            File.WriteAllText(Path.Combine(outDir, "tube_pieces.tsv"), t.ToString());
            var tri = new StringBuilder("obj\tax\taz\tay\tbx\tbz\tby\tcx\tcz\tcy\n");
            var cw = FloatingOrigin.ToWorldXZ(c);
            foreach (var mc in UnityEngine.Object.FindObjectsByType<MeshCollider>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (!mc.name.StartsWith("Tunnels") || mc.sharedMesh == null) continue;
                var v = mc.sharedMesh.vertices; var ix = mc.sharedMesh.triangles; var tr = mc.transform;
                for (int i = 0; i + 2 < ix.Length; i += 3)
                {
                    Vector3 a = tr.TransformPoint(v[ix[i]]), b = tr.TransformPoint(v[ix[i + 1]]), d = tr.TransformPoint(v[ix[i + 2]]);
                    if (math.distance(new float2(a.x, a.z), cw) > 40f) continue;
                    Utm33 ua = FloatingOrigin.ToUtm(new float2(a.x, a.z)), ub = FloatingOrigin.ToUtm(new float2(b.x, b.z)), ud = FloatingOrigin.ToUtm(new float2(d.x, d.z));
                    tri.Append(string.Format(inv, "{0}\t{1:0.00}\t{2:0.00}\t{3:0.00}\t{4:0.00}\t{5:0.00}\t{6:0.00}\t{7:0.00}\t{8:0.00}\t{9:0.00}\n", mc.name, ua.E, ua.N, a.y, ub.E, ub.N, b.y, ud.E, ud.N, d.y));
                }
            }
            File.WriteAllText(Path.Combine(outDir, "tube_solid.tsv"), tri.ToString());
            // Along -previewTubeLine "E1,N1;E2,N2" every metre: what the tunnel queries answer for a car at the line's tube levels.
            var line = Arg(System.Environment.GetCommandLineArgs(), "-previewTubeLine");
            if (line != null)
            {
                var ends = line.Split(';');
                var a = ends[0].Split(','); var b = ends[1].Split(',');
                double2 A = new double2(double.Parse(a[0], inv), double.Parse(a[1], inv)), B = new double2(double.Parse(b[0], inv), double.Parse(b[1], inv));
                var sb = new StringBuilder("e\tn\ttube_id\ttube_half\ttube_dist\ttube_y\tground_id\tground_dist\tground_y\theight_nan\theight_at_tube\tcar_may_drive\tground_kind\n");
                int steps = (int)math.ceil(math.distance(A, B));
                for (int i = 0; i <= steps; i++)
                {
                    var q = math.lerp(A, B, i / (double)math.max(1, steps));
                    var u = new Utm33(q.x, q.y);
                    bool hasT = roads.Nearest(u, 16, RoadLayer.Tunnel, out var tt);
                    bool hasG = roads.Nearest(u, 16, RoadLayer.Ground, out var gg);
                    var xz = FloatingOrigin.ToWorldXZ(u);
                    float hn = world.HeightAt(xz), ht = hasT ? world.HeightAtLevel(xz, tt.RoadY) : float.NaN;
                    sb.Append(string.Format(inv, "{0:0.0}\t{1:0.0}\t{2}\t{3:0.00}\t{4:0.00}\t{5:0.00}\t{6}\t{7:0.00}\t{8:0.00}\t{9:0.00}\t{10:0.00}\t{11}\t{12}\n", q.x, q.y, hasT ? tt.Id : 0, tt.Half, tt.Distance, tt.RoadY, hasG ? gg.Id : 0, gg.Distance, gg.RoadY, hn, ht, world.CarMayDrive(xz) ? 1 : 0, hasG ? (roads as Rally.Roads.RoadGraph)?.KindOf(gg.Id) : "-"));
                }
                File.WriteAllText(Path.Combine(outDir, "tube_line.tsv"), sb.ToString());
            }
            Debug.Log($"PreviewShots tube probe at {c}: {pieces.Count} tube pieces within 60 m");
        }

        static void TubeReport(List<(SignPost post, int faces, float topY)> signPosts, StringBuilder sum)
        {
            var inv = CultureInfo.InvariantCulture;
            var roads = (IRoadQuery)typeof(GameController).GetField("roads", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(game);
            if (roads == null || roads.TunnelSegmentCount == 0) { sum.Append("tube props: no tubes loaded\n"); return; }
            var props = new List<(string kind, long id, Utm33 at, float y)>();
            foreach (var (p, _, topY) in signPosts) props.Add(("sign", p.Id, p.Position, float.IsNaN(topY) ? world.HeightAtLevel(FloatingOrigin.ToWorldXZ(p.Position), p.Level) : topY));
            var prop = typeof(GameController).GetMethod("PropHeight", BindingFlags.NonPublic | BindingFlags.Instance);
            float Ground(Utm33 u) => (float)prop.Invoke(game, new object[] { u });
            var lights = typeof(GameController).GetField("lights", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(game);
            if (lights != null)
                foreach (var t in ((IDictionary)typeof(LightLayer).GetField("tiles", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(lights)).Values)
                    foreach (var lp in (List<LightPost>)Field(t, "Posts")) props.Add(("light", lp.Id, lp.Position, Ground(lp.Position)));
            var signals = typeof(GameController).GetField("trafficSignals", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(game);
            if (signals != null)
                foreach (var t in ((IDictionary)typeof(SignalLayer).GetField("tiles", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(signals)).Values)
                    foreach (var plant in (List<TrafficPlant>)Field(t, "Plants"))
                        foreach (var pole in plant.Poles) props.Add(("signal", pole.Id, pole.Position, Ground(pole.Position)));
            var tsv = new StringBuilder("kind\tid\tlat\tlon\tcase\tfoot\ttube_y\ttube_dist\n");
            int onFloor = 0, underStreet = 0;
            var byKind = new SortedDictionary<string, int>();
            foreach (var (kind, id, at, y) in props)
            {
                if (!roads.Nearest(at, 16, RoadLayer.Tunnel, out var tube) || math.abs(y - tube.RoadY) > 3f) continue;   // not at a tube's level
                if (!InsideTube(at, y)) continue;   // a cut before a portal, not the tube (the game's own test, TileWorld.TunnelAt at the foot)
                string what = null;
                if (tube.Distance < RoadConstants.FlatHalf(tube.Half) + 0.3) { what = "on the tube floor"; onFloor++; }
                else if (kind != "sign") { what = "a street's prop in the tube"; underStreet++; }   // the tubes' own lamps are the tube mesh's; signs at the wall are the tube's
                if (what == null) continue;
                byKind.TryGetValue(kind, out var c); byKind[kind] = c + 1;
                var ll = Proj.ToLatLon(at);
                tsv.Append($"{kind}\t{id}\t{ll.Lat.ToString("0.00000", inv)}\t{ll.Lon.ToString("0.00000", inv)}\t{what}\t{y.ToString("0.00", inv)}\t{tube.RoadY.ToString("0.00", inv)}\t{tube.Distance.ToString("0.00", inv)}\n");
            }
            File.WriteAllText(Path.Combine(outDir, "tube_props.tsv"), tsv.ToString());
            TubeProbe(roads);
            sum.Append($"tube props ({props.Count} signs, lights and signal poles): {onFloor} on a tube's floor, {underStreet} street lights or signal poles inside a tube");
            foreach (var kv in byKind) sum.Append($" · {kv.Key} {kv.Value}");
            sum.Append('\n');
            LayerSurvey(roads, sum);
        }

        /// <summary>
        /// The layered-ground rule (TileWorld.TubeRules) over every tube loaded round the car (2.5 km), with the rule and without it: every 2 m along each
        /// tube piece and every metre across it, (a) a car on the piece's carriageway that reads another floor (more than 1 m off its own road: a tube
        /// at a split, a road over it) and (b) a car on a road on the ground whose band covers the point and runs a pass-over above the tube that reads
        /// the tube (its wheels drop into it). Points on a 1 m grid, each counted once. And the portals whose collar wall or face side was left off
        /// another road's carriageway (TunnelMesh.Portals, each portal once: DIR/portals.tsv).
        /// </summary>
        static void LayerSurvey(IRoadQuery roads, StringBuilder sum)
        {
            var car = Object.FindAnyObjectByType<Rally.Vehicle.CarController>();
            var centre = FloatingOrigin.ToUtm(car.State.Pos);
            var pieces = new List<TunnelPiece>();
            roads.TunnelSegmentsNear(centre, 2500, pieces);
            float lift = RoadConstants.RoadLift;
            (int a, int b) Count()
            {
                var seenA = new HashSet<long>(); var seenB = new HashSet<long>();
                foreach (var pc in pieces)
                {
                    double2 ab = pc.B - pc.A; double len = math.length(ab); if (len < 0.1) continue;
                    double2 t = ab / len, nrm = new double2(-t.y, t.x);
                    float reach = RoadConstants.TunnelHalf(pc.Half, pc.Tube) + RoadConstants.TunnelWallThick;
                    for (double s = 0; s <= len; s += 2)
                    {
                        float y = math.lerp(pc.Ya, pc.Yb, (float)(s / len));
                        for (float off = -reach; off <= reach; off += 1f)
                        {
                            var q = pc.A + t * s + nrm * off;
                            var u = new Utm33(q.x, q.y); var xz = FloatingOrigin.ToWorldXZ(u);
                            long key = ((long)math.floor(q.x) << 32) ^ (long)math.floor(q.y);
                            try
                            {
                                if (math.abs(off) <= pc.Half)
                                {
                                    world.ReferenceY = y + lift;
                                    if (!world.TunnelAt(xz, out var spot) || math.abs(spot.Floor - lift - y) > 1f)
                                        if (math.abs(world.HeightAt(xz) - lift - y) > 1f) seenA.Add(key);
                                }
                                if (roads.Nearest(u, 16, RoadLayer.Ground, out var g) && g.Distance <= RoadConstants.FlatHalf(g.Half) && g.RoadY - y > RoadConstants.PassOver)
                                {
                                    world.ReferenceY = g.RoadY + lift;
                                    if (world.TunnelAt(xz, out _)) seenB.Add(key);
                                }
                            }
                            finally { world.ReferenceY = float.NaN; }
                        }
                    }
                }
                return (seenA.Count, seenB.Count);
            }
            var on = Count();
            TileWorld.TubeRules = false;
            (int a, int b) off0;
            try { off0 = Count(); } finally { TileWorld.TubeRules = true; }
            // The portals built (each once: tile rebuilds give the same position), and those with a wall or face side cut for another road.
            var seen = new Dictionary<(long, long), (double e, double n, float y, long way, long cutBy)>();
            if (Rally.Roads.TunnelMesh.Portals != null)
                lock (Rally.Roads.TunnelMesh.Portals)
                    foreach (var pt in Rally.Roads.TunnelMesh.Portals)
                    {
                        var k = ((long)math.round(pt.e), (long)math.round(pt.n));
                        if (!seen.TryGetValue(k, out var had) || had.cutBy == 0) seen[k] = pt;
                    }
            var ptsv = new StringBuilder("lat\tlon\te\tn\ty\tway\tcut_by\n");
            int cutCount = 0;
            foreach (var pt in seen.Values)
            {
                if (pt.cutBy != 0) cutCount++;
                var ll = Proj.ToLatLon(new Utm33(pt.e, pt.n));
                ptsv.Append(string.Format(CultureInfo.InvariantCulture, "{0:0.000000}\t{1:0.000000}\t{2:0.0}\t{3:0.0}\t{4:0.00}\t{5}\t{6}\n", ll.Lat, ll.Lon, pt.e, pt.n, pt.y, pt.way, pt.cutBy));
            }
            File.WriteAllText(Path.Combine(outDir, "portals.tsv"), ptsv.ToString());
            sum.Append($"layered ground ({pieces.Count} tube pieces within 2.5 km): a car in a tube reading another floor {on.a} (without the rule {off0.a}), "
                + $"a car on a road over or beside a tube reading the tube {on.b} (without {off0.b}); portals built {seen.Count}, with a wall or face side left off another road {cutCount}\n");
        }
    }
}
