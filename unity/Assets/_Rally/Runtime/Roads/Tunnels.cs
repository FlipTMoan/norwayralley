using System;
using System.Collections;
using System.Collections.Generic;
using Rally.Geo;
using Rally.Core;
using Rally.World;
using Unity.Mathematics;

namespace Rally.Roads
{
    /// <summary>What an OSM <c>tunnel=*</c> tag makes of a road.</summary>
    public enum TunnelKind : byte
    {
        None,
        /// <summary><c>tunnel=yes</c> (and other values that mean a bored or cut-and-cover road tunnel): a tube through the ground.</summary>
        Tube,
        /// <summary><c>tunnel=avalanche_protector</c> (rasoverbygg): a roof over a road on the hillside, open on the valley side.</summary>
        Gallery,
    }

    /// <summary>
    /// Road tunnels from the map. A way tagged <c>tunnel=yes</c> is a tube end to end; tube ways that meet only each other are one
    /// tube (<see cref="NetworkProfiles"/>): graded as straight lines between its portals (the ground where the roads outside meet
    /// it) instead of following the mountain over it, dipping at most <see cref="SubseaGrade"/> to stay <see cref="SubseaDepth"/>
    /// under the sea where it runs under the fjord and <see cref="TubeCover"/> under the ground elsewhere.
    /// The mountain is not carved (RoadGraph.CollectCarveSegments: CarveSegment.TunnelOnly), the tube, the portals and the
    /// lamps are drawn by <see cref="TunnelMesh"/>, and the car drives on the tunnel floor (TileWorld.TunnelAt). An avalanche
    /// gallery is an ordinary graded and carved road with a roof drawn over it.
    /// <c>tunnel=building_passage</c> stays an open road: the house over it is already left out by the road clearance rule
    /// (World.Buildings), so a tube there would stand alone in the street; <c>covered</c> (a roof over a road in the open) likewise.
    /// <c>culvert</c> / <c>no</c> are no tunnels.
    /// </summary>
    public static class Tunnels
    {
        /// <summary>Under the sea (DTM 0 there, no depth) the tube's floor goes this far below sea level, reached at <see cref="SubseaGrade"/> from the portals.</summary>
        public const double SubseaDepth = 40, SubseaGrade = 0.08;

        /// <summary>Ground over a tube's crown under land (m), where the portals allow it at <see cref="SubseaGrade"/> (<see cref="NetworkProfiles"/>).</summary>
        public const double TubeCover = 5;

        /// <summary>
        /// A road crossing over a tube without sharing a node with it (an underpass under a road embankment): the tube's roof (its crown)
        /// stays at least this far under that road's ground there (m: a slab and the road's surface; <see cref="NetworkProfiles"/>
        /// <c>over</c>). Owner 2026-12-14 at Nygård (E18, Gjerstad): a 17 m underpass took its portals' ground, the DTM there is the
        /// embankment, and the tube stood 1.5 m under the E18 with its roof through the road.
        /// </summary>
        public const double UnderpassRoof = 0.6;

        /// <summary>
        /// A lone short tube under a railway or path is drawn open (RoadNetwork.OpenUnderpasses) when the ground over it stands less than
        /// this (m) over its lower portal: the DTM shows no embankment there, and a car's tube under the track would sink its portals 3–5 m
        /// and cut the roads meeting them into a trench (Ål 2026-12-15, a canyon along the road).
        /// </summary>
        public const double UnderpassBank = 1.5;

        /// <summary>The way as an open road: a copy without its tunnel and layer tags (same id and nodes).</summary>
        public static RoadWay Opened(RoadWay w)
        {
            var c = new RoadWay { Id = w.Id, Tags = new Dictionary<string, string>(w.Tags), Nodes = w.Nodes };
            c.Tags.Remove("tunnel"); c.Tags.Remove("layer"); c.Tags.Remove(TubeTags.ShapeTag);
            return c;
        }

        /// <summary>Daylight reaches this far into a tube from its nearest portal; beyond, only its lamps light it (Rally/Tunnel, Rally/Road).</summary>
        public const float DaylightReach = RoadConstants.TunnelDaylightReach;

        /// <summary>
        /// How far inside a tube a sample of a run is, for the shaders: 0 at a portal and outside, 0.9 from
        /// <see cref="DaylightReach"/> on (vertex alpha 1 is kept for the lamps). Counted along the tube network from the nearest
        /// portal (<see cref="RoadSample.Depth"/>, <see cref="NetworkProfiles"/>), so a joint between two tube ways is as dark as the
        /// tube around it (before 2026-12-09 it counted from each way's own ends: daylight and sun at every joint).
        /// </summary>
        public static float InsideWeight(in RoadSample s) => s.Tunnel ? 0.9f * (1f - RoadConstants.TunnelDaylight(s.Depth)) : 0f;

        public static TunnelKind KindOf(Dictionary<string, string> tags)
        {
            if (tags == null || !tags.TryGetValue("tunnel", out var t) || string.IsNullOrEmpty(t)) return TunnelKind.None;
            if (t == "avalanche_protector") return TunnelKind.Gallery;
            return TubeTags.IsTube(t) ? TunnelKind.Tube : TunnelKind.None;
        }

        /// <summary>A/B switch for previews and tests: false grades every tube way alone, its two ends portals (before 2026-12-09).</summary>
        public static bool NetworkTubes = true;
        /// <summary>The floor of every tube at its surveyed height (<see cref="BridgeHeights.Tube"/>). Without it undersea tunnels stop at −<see cref="SubseaDepth"/> m: <see cref="RoadStubs.Prune"/> drops the bundle's NVDB 67 runs, and those
        /// have a point only where the plan bends. Where a portal is stays decided as before.</summary>
        public static bool RegisterFloors = false;
        /// <summary>
        /// The first step of that, on its own: tunnels under the sea have their surveyed floor (Nordkapptunnelen goes down to −212 m, not to −40), all others stay as they are. A tube network counts when a way of it lies under
        /// −<see cref="DeepFrom"/> m in the register. The first <see cref="MouthKeep"/> m from every portal keep their floor, so nothing changes at the mouths; from there it goes to the register's at <see cref="SeaGrade"/> at most (the steepest such tunnels are built with 10 %).
        /// </summary>
        public static bool SeaFloors = true;
        public const double DeepFrom = 35, MouthKeep = 100, SeaGrade = 0.098;
        /// <summary>A portal keeps the height the ground gave it (the 20 m terrain has many 3-18 m too high), and the floor goes to the register's from there at this grade at most: taking the register's height at the mouth
        /// too cut the approaches metres deep into that terrain (Sædalstunnelen 2026-12-18). 0: the portal takes it where the two agree.</summary>
        public static double PortalEase = 0.09;
        public const double PortalStart = 0.03, PortalRun = 50;

        /// <summary>
        /// A tube climbs from portal to portal at most <see cref="MaxPortalGrade"/>: a portal higher than another portal of its network plus
        /// that grade over the distance along the tubes between them is lowered to it (a pinned portal holds; NetworkProfiles). Only portals
        /// where a road meets the tube count, both ways: a dead end (a tube way whose continuation lies outside the region's context, Akslatunnelen
        /// in Ålesund) neither moves nor pulls (lowered, it shifted the network and put Sjukehusgata 2.4 m down onto Ellingsøytunnelen's crown);
        /// nor do tube networks shorter than <see cref="UnderpassMax"/> (underpasses; a 6 m service tube in Teleplanlokket's mouth, Lysaker).
        /// Owner 2026-12-19 at Nibetunnelen (Rv 523, Rogaland; "a large hole in the ground in tunnel, also entry seems to be somewhat
        /// blocked"): the 20 m DTM at the east portal is the hillside over the mouth (71 m: the node and the ground 10–30 m out both on the
        /// slope down to the road), so the 105 m tube climbed 22 % from 48 m to 71 m and its crown came out of the hill near the east
        /// mouth, where its roof was clipped open. NVDB's tunnel lamps (87) put the road at 46.0 m and 50.1 m at the two portals.
        /// A/B switch for previews and tests: false keeps every portal at its ground (before).
        /// </summary>
        public static bool MaxGradeBetweenPortals = true;
        /// <summary>
        /// The steepest climb between two portals of a tube network (<see cref="MaxGradeBetweenPortals"/>). Norwegian road tunnels climb up to
        /// about 10 % (Spiralen, Drammen, 10 %; N500 allows 5–8 % in new ones). Over the bundle, 638 of 6205 modelled road portals are lowered by
        /// it; at the 73 with an NVDB tunnel lamp (87) or portal (69) height within 30 m the median error falls from 11.6 m to 7.1 m (61 closer,
        /// 1 farther by more than 0.5 m). At 8 % Spiralen's top portal would sink 32 m and the real 9–12 % tunnels move away from NVDB.
        /// </summary>
        public const double MaxPortalGrade = 0.10;
        /// <summary>A/B switch for previews, scans and tests: false lets a tube's dead end keep the height of the ground over it (before 2026-12-31).</summary>
        public static bool DeadEndsLow = true;

        /// <summary>
        /// The floor profiles of every tube in <paramref name="ways"/>, worked out over the tube network rather than way by way
        /// (Stavanger 2026-12-09: Hundvågtunnelen is a dozen ways meeting under Buøy; graded alone, each way came up to the ground
        /// at every joint and crossed the streets over it at their level). The tube graph's vertices are the tube ways' ends and
        /// the nodes two tube ways share. A vertex is a <b>portal</b> where a road that is not a tube meets it (<paramref name="open"/>),
        /// or at a tube's dead end; its height is the ground there, as before (the ground outside where the DTM runs up the rock
        /// face). Every other vertex is a <b>joint</b> inside the mountain: its height is the length-weighted mean of its neighbours
        /// (a Laplace solve, edge weights 1 / length), so a chain of ways is the one straight line between its two portals and an
        /// underground junction the weighted mean of the lines towards its portals. Then the floor goes down where that line is too
        /// high: under the sea to −<see cref="SubseaDepth"/>, under land to <see cref="TubeCover"/> of
        /// ground over the crown (a street crossing over the tube is not cut into it), as deep as a <see cref="SubseaGrade"/>
        /// descent from the portals reaches: h = min(line, min over samples j of (max(want_j, reach_j) + grade × d(j, x))),
        /// reach_j = max over portals p of (y_p − grade × d(p, j)), d the distance along the tubes (multi-source Dijkstra); a
        /// portal never moves. A component with no portal (a closed loop of tubes) takes the ground at its vertices. Returns way
        /// id → (raw station every 5 m and at its vertices, floor height); <paramref name="joints"/> gets the joint nodes (no
        /// portal is drawn there). <c>depth</c>: per station the distance along the tubes to the nearest portal (the daylight fade,
        /// <see cref="InsideWeight"/>). <paramref name="pin"/> (node key → height, NaN: none) fixes the portals a bridge deck runs into (RoadNetwork.StructureJoins).
        /// </summary>
        public static Dictionary<long, (double[] st, double[] h, double[] depth)> NetworkProfiles(IEnumerable<RoadWay> ways, Func<long, bool> open, Func<Utm33, float> ground, double minY, HashSet<long> joints,
            IReadOnlyDictionary<long, List<(double s, double ground, double reach)>> over = null, NvdbTubes nvdb = null, Func<long, double> pin = null)
        {
            Dictionary<long, (double[], double[], double[])> got = null;
            for (var steps = NetworkProfilesSteps(ways, open, ground, minY, joints, over, nvdb, pin, () => false, r => got = r); steps.MoveNext();) { }
            return got;
        }

        /// <summary><see cref="NetworkProfiles"/> in pieces: it yields where <paramref name="pause"/> says the frame has had enough (a city's tubes at once take tens of ms).</summary>
        public static IEnumerator NetworkProfilesSteps(IEnumerable<RoadWay> ways, Func<long, bool> open, Func<Utm33, float> ground, double minY, HashSet<long> joints,
            IReadOnlyDictionary<long, List<(double s, double ground, double reach)>> over, NvdbTubes nvdb, Func<long, double> pin, Func<bool> pause, Action<Dictionary<long, (double[] st, double[] h, double[] depth)>> done)
        {
            var result = new Dictionary<long, (double[], double[], double[])>(LongKeys.Comparer);
            var tubes = new List<RoadWay>(); var seen = new HashSet<long>(LongKeys.Comparer);
            var use = new Dictionary<long, int>(LongKeys.Comparer);
            foreach (var w in ways)
            {
                if (w?.Nodes == null || w.Nodes.Count < 2 || KindOf(w.Tags) != TunnelKind.Tube || ProfileGrader.LaneSpecFor(w.Tags) == null || !seen.Add(w.Id)) continue;
                tubes.Add(w);
                foreach (var p in w.Nodes) { long k = RoadGraph.NodeKey(p); use[k] = use.TryGetValue(k, out var c) ? c + 1 : 1; }
            }
            if (tubes.Count == 0) { done(result); yield break; }
            var underpass = TubeTags.ShortNetworks(tubes);
            // Samples: vertices first (one per node key), then each segment's inner samples.
            var vertexOf = new Dictionary<long, int>(LongKeys.Comparer);
            var pos = new List<double2>(); var isPortal = new List<bool>(); var isVertex = new List<bool>(); var portalY = new List<double>();
            var adj = new List<List<(int to, double len)>>();
            var crown = new List<double>();   // per sample: the tube's crown over its floor (the widest tube through a vertex)
            var pinned = new HashSet<int>();   // portals a bridge deck runs into (pin): their height holds
            var roadPortal = new HashSet<int>();   // portals where a road that is no tube meets the tube (not a dead end)
            int Vertex(long k, double2 p) { if (!vertexOf.TryGetValue(k, out var v)) { vertexOf[k] = v = pos.Count; pos.Add(p); isPortal.Add(false); isVertex.Add(true); portalY.Add(double.PositiveInfinity); adj.Add(new List<(int, double)>(2)); crown.Add(0); } return v; }
            int Sample(double2 p) { pos.Add(p); isPortal.Add(false); isVertex.Add(false); portalY.Add(double.PositiveInfinity); adj.Add(new List<(int, double)>(2)); crown.Add(0); return pos.Count - 1; }
            var segments = new List<(int a, int b, double len)>();
            var wayParts = new List<(RoadWay way, List<int> idx, List<double> st)>();
            for (int ti = 0; ti < tubes.Count; ti++)
            {
                var w = tubes[ti];
                int n = w.Nodes.Count;
                var raw = new List<double2>(n); foreach (var p in w.Nodes) raw.Add(new double2(p.E, p.N));
                var rawSt = new double[n];
                for (int i = 1; i < n; i++) rawSt[i] = rawSt[i - 1] + math.distance(raw[i], raw[i - 1]);
                var idx = new List<int>(); var st = new List<double>();
                var spec = ProfileGrader.LaneSpecFor(w.Tags).Value;
                // A long box (a lid, an immersed tube) runs as deep as the arch its road would have: its real floor lies deeper still, and with the 2-3 m less of
                // a flat roof the ramps of Bjørvika came up to other roads' levels (2026-12-23). An underpass takes no more depth than its box needs.
                double tubeCrown = RoadConstants.TunnelCrown(spec.Half, spec.Tube.Box && !underpass[ti] ? default : spec.Tube);
                int prev = 0;
                for (int i = 1; i < n; i++)
                {
                    long k = RoadGraph.NodeKey(w.Nodes[i]);
                    if (i < n - 1 && (use[k] < 2 || !NetworkTubes)) continue;
                    // Segment prev..i, resampled every 5 m of its raw arc.
                    var sub = raw.GetRange(prev, i - prev + 1);
                    var pts = ProfileGrader.ResampleEven(sub, ProfileGrader.SampleStep);
                    double len = rawSt[i] - rawSt[prev];
                    int va = Vertex(RoadGraph.NodeKey(w.Nodes[prev]), raw[prev]), vb = Vertex(k, raw[i]);
                    if (idx.Count == 0) { idx.Add(va); st.Add(rawSt[prev]); }
                    int last = va;
                    for (int j = 1; j < pts.Count; j++)
                    {
                        double s = j == pts.Count - 1 ? rawSt[i] : rawSt[prev] + math.min(j * ProfileGrader.SampleStep, len);
                        int v = j == pts.Count - 1 ? vb : Sample(pts[j]);
                        double d = s - st[st.Count - 1];
                        adj[last].Add((v, d)); adj[v].Add((last, d));
                        idx.Add(v); st.Add(s); last = v;
                        crown[v] = math.max(crown[v], tubeCrown);
                    }
                    crown[va] = math.max(crown[va], tubeCrown);
                    // Portal candidates: the ground outside, along this segment's end direction.
                    foreach (var (vi, start) in new[] { (va, true), (vb, false) })
                    {
                        long vk = RoadGraph.NodeKey(start ? w.Nodes[prev] : w.Nodes[i]);
                        bool wayEnd = start ? prev == 0 : i == n - 1;
                        if (!(open(vk) || wayEnd && use[vk] == 1 || !NetworkTubes)) continue;
                        // F2: no portal deep inside a surveyed tube (an underground junction, an adit's foot, a dead end in the rock).
                        if (NetworkTubes && nvdb != null && nvdb.Inside(pos[vi])) continue;
                        isPortal[vi] = true;
                        if (open(vk)) roadPortal.Add(vi);
                        double g = ground(new Utm33(pos[vi].x, pos[vi].y)), outside = RoadGraph.OutsideGround(pts, start, ground);
                        double y = g - outside > RoadConstants.TunnelWall * 2 ? g : math.min(g, outside);
                        // A portal a bridge deck runs into (RoadNetwork.StructureJoins): the joint's one height.
                        double pv = pin != null ? pin(vk) : double.NaN;
                        if (double.IsNaN(pv)) pv = MouthHeights.Mouth(w.Id, start);   // the surveyed road there; the road outside takes it too
                        if (!double.IsNaN(pv)) { y = pv; pinned.Add(vi); }
                        portalY[vi] = math.min(portalY[vi], math.max(minY, y));
                    }
                    segments.Add((va, vb, len));
                    prev = i;
                }
                wayParts.Add((w, idx, st));
                if (pause()) yield return null;
            }
            int total = pos.Count;
            var verts = new List<int>(vertexOf.Values);
            // Components (by segments) with no portal: every vertex is a portal at its ground.
            var comp = new int[total]; for (int v = 0; v < total; v++) comp[v] = v;
            int Find(int v) { while (comp[v] != v) v = comp[v] = comp[comp[v]]; return v; }
            foreach (var (a, b, _) in segments) { int ra = Find(a), rb = Find(b); if (ra != rb) comp[ra] = rb; }
            var hasPortal = new HashSet<int>();
            foreach (int v in verts) if (isPortal[v]) hasPortal.Add(Find(v));
            // No portal higher than another portal's height plus a MaxPortalGrade climb along the tubes (MaxGradeBetweenPortals).
            if (MaxGradeBetweenPortals && NetworkTubes)
            {
                var src = new double[total];
                // Tube networks shorter than UnderpassMax are underpasses: their portals follow their own rules (RoadNetwork.OpenUnderpasses, over).
                var netLen = new Dictionary<int, double>();
                foreach (var (a, _, len) in segments) { int r = Find(a); netLen[r] = (netLen.TryGetValue(r, out var l0) ? l0 : 0) + len; }
                roadPortal.RemoveWhere(v => !netLen.TryGetValue(Find(v), out var nl) || nl < UnderpassMax);
                for (int i = 0; i < total; i++) src[i] = roadPortal.Contains(i) ? portalY[i] : double.PositiveInfinity;
                var reach = Spread(adj, src, MaxPortalGrade);
                foreach (int v in roadPortal) if (!pinned.Contains(v)) portalY[v] = math.min(portalY[v], math.max(minY, reach[v]));
                // Nor a tube's dead end: no road goes on there, it took the mountain's height over it, and through the joint the whole tunnel climbed towards that (Lærdal, 60.86323, 7.30579: a side tunnel that ends under
                // 800 m drew the county road's floor 65 m up between mouths at 66 and 107 m; 31 December 2026).
                if (DeadEndsLow) foreach (int v in verts) if (isPortal[v] && !roadPortal.Contains(v) && !pinned.Contains(v) && !double.IsInfinity(reach[v]) && portalY[v] > math.max(minY, reach[v])) isPortal[v] = false;   // it lies as high as the tube that leads to it
            }
            var twins = TwinFloors && NetworkTubes ? TwinSamples(wayParts, pos, isPortal) : null;
            if (twins != null) LevelMouths(twins, isPortal, pinned, portalY);
            foreach (int v in verts)
                if (!hasPortal.Contains(Find(v))) { isPortal[v] = true; portalY[v] = math.max(minY, ground(new Utm33(pos[v].x, pos[v].y))); }
            // Joint heights: the harmonic (Laplace) solve over the segments, Gauss–Seidel with over-relaxation.
            var hv = new double[total]; var vadj = new Dictionary<int, List<(int to, double w)>>();
            foreach (int v in verts) vadj[v] = new List<(int, double)>(3);
            foreach (var (a, b, len) in segments) { if (a == b) continue; double wgt = 1 / math.max(len, 0.5); vadj[a].Add((b, wgt)); vadj[b].Add((a, wgt)); }
            double mean = 0; int np = 0;
            foreach (int v in verts) if (isPortal[v]) { hv[v] = portalY[v]; mean += hv[v]; np++; }
            mean /= math.max(1, np);
            var free = new List<int>();
            foreach (int v in verts) if (!isPortal[v]) { hv[v] = mean; if (vadj[v].Count > 0) free.Add(v); }
            for (int sweep = 0; sweep < 20000 && free.Count > 0; sweep++)
            {
                double change = 0;
                foreach (int v in free)
                {
                    double sw = 0, sh = 0;
                    foreach (var (to, wgt) in vadj[v]) { sw += wgt; sh += wgt * hv[to]; }
                    double next = hv[v] + 1.7 * (sh / sw - hv[v]);
                    change = math.max(change, math.abs(next - hv[v])); hv[v] = next;
                }
                if (change < 1e-9) break;
                if (pause()) yield return null;
            }
            foreach (var kv in vertexOf) if (!isPortal[kv.Value]) joints.Add(kv.Key);
            // The straight lines between vertex heights, sample by sample.
            var line = new double[total];
            foreach (int v in verts) line[v] = hv[v];
            foreach (var (way, idx, st) in wayParts)
                for (int a = 0; a + 1 < idx.Count;)
                {
                    int b = a + 1; while (!isVertex[idx[b]]) b++;
                    for (int i = a + 1; i < b; i++) line[idx[i]] = math.lerp(hv[idx[a]], hv[idx[b]], (st[i] - st[a]) / math.max(1e-9, st[b] - st[a]));
                    a = b;
                }
            // Down where the line runs too high: under the sea to SubseaDepth, under land to TubeCover over the crown (a
            // street over the tube keeps the ground over it), as deep as SubseaGrade from the portals reaches.
            var h = (double[])line.Clone();
            {
                var src = new double[total];
                for (int i = 0; i < total; i++) src[i] = isPortal[i] ? -portalY[i] : double.PositiveInfinity;
                var c = Spread(adj, src, SubseaGrade);                     // −reach
                if (pause()) yield return null;
                for (int i = 0; i < total; i++)
                {
                    if (isPortal[i]) { src[i] = double.PositiveInfinity; continue; }
                    double g = ground(new Utm33(pos[i].x, pos[i].y));
                    double want = g < 0.1f ? -SubseaDepth : NetworkTubes ? g - crown[i] - TubeCover : double.PositiveInfinity;
                    src[i] = math.max(want, -c[i]);
                }
                var e = Spread(adj, src, SubseaGrade);
                for (int i = 0; i < total; i++) if (!isPortal[i]) h[i] = math.min(h[i], e[i]);
            }
            if (pause()) yield return null;
            // F1 (owner 2026-12-14, "NVDB wins"): where NVDB 67 has the tube, its surveyed road height is the floor; between and beyond
            // the matched samples the model is shifted by the interpolated difference (portals held), so the floor joins it smoothly.
            if (NetworkTubes && (RegisterFloors || nvdb != null && nvdb.Runs.Count > 0)) ApplyNvdb(nvdb, wayParts, pos, isPortal, portalY, ground, h, adj, RegisterFloors ? PortalEase : 0);
            if (twins != null) MeetTwins(adj, isPortal, h, twins, null);
            double[] shallow = NetworkTubes && SeaFloors && !RegisterFloors ? (double[])h.Clone() : null; bool[] deep = shallow != null ? DeepFloors(wayParts, isPortal, h, adj) : null;
            // Under a road crossing over the tube (over: per tube way, Bridges.UnderPasses of the roads crossing it): the crown at least
            // UnderpassRoof under that road's ground over the road's width, reached at SubseaGrade from there; portals too (the ground at
            // an underpass's portals is the embankment it passes through, so they move down and the approaches follow in the fit).
            if (over != null && over.Count > 0)
            {
                var cap = new double[total];
                bool any = false;
                for (int i = 0; i < total; i++) cap[i] = double.PositiveInfinity;
                foreach (var (way, idx, st) in wayParts)
                {
                    if (!over.TryGetValue(way.Id, out var crossings)) continue;
                    foreach (var (sc, g, reach) in crossings)
                    {
                        // The samples within the road's reach, and at least the two either side of the crossing.
                        int lo = -1, hi = -1;
                        for (int i = 0; i < idx.Count; i++) { if (st[i] <= sc) lo = i; if (st[i] >= sc && hi < 0) hi = i; }
                        for (int i = 0; i < idx.Count; i++)
                            if (math.abs(st[i] - sc) <= reach || i == lo || i == hi)
                            {
                                cap[idx[i]] = math.min(cap[idx[i]], g - crown[idx[i]] - UnderpassRoof);
                                any = true;
                            }
                    }
                }
                if (any)
                {
                    var e = Spread(adj, cap, SubseaGrade);
                    for (int i = 0; i < total; i++) if (e[i] < h[i]) { h[i] = math.max(minY, e[i]); if (isPortal[i]) portalY[i] = h[i]; }
                }
            }
            void Tell(string at) { if (Trace != null) foreach (var (w, idx, st) in wayParts) Trace(at + " " + w.Id + " " + string.Join(" ", idx.ConvertAll(k => h[k].ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) + (isPortal[k] ? "P" : "")))); }
            Tell("line");
            if (NetworkTubes && LevelSplits) for (var steps = KeepApart(wayParts, pos, adj, isPortal, portalY, ground, h, pause); steps.MoveNext();) yield return null;
            // Round the kinks (VerticalCurves).
            var spare = new double[total];
            for (int sweep = 0; sweep < CurveSweeps; sweep++) { VerticalCurves(adj, isPortal, h, spare); (h, spare) = (spare, h); if (pause()) yield return null; }
            Tell("apart");
            if (NetworkTubes && LevelSplits) for (var steps = ShareFloors(wayParts, pos, adj, isPortal, h, pause); steps.MoveNext();) yield return null;
            // Under the sea once more: a split's common floor ended in a step of 2 m at the next joint, and the branches of a junction down there reach different depths from their mouths (Finnfast, 59.11583, 5.79471).
            if (deep != null)
                for (int sweep = 0; sweep < 3 * CurveSweeps; sweep++) { if (sweep % 10 == 0) { EvenGrade(adj, h, deep); if (pause()) yield return null; } VerticalCurves(adj, isPortal, h, spare); for (int i = 0; i < total; i++) if (deep[i]) h[i] = math.min(spare[i], math.max(h[i], shallow[i])); }
            if (deep != null)
            {
                LevelBranches(adj, h, deep, shallow);
                // That moved each arm on its own: side by side, before there is a wall between them, they are one floor still (Eiganestunnelen, 58.96114, 5.72735: 1.4 m apart).
                MeetTwins(adj, isPortal, h, TwinSamples(wayParts, pos, isPortal), deep);
            }
            Tell("share");
            // Distance along the tubes to the nearest portal (Dijkstra from every portal).
            var zero = new double[total];
            for (int i = 0; i < total; i++) zero[i] = isPortal[i] ? 0 : double.PositiveInfinity;
            var depth = Spread(adj, zero, 1);
            foreach (var (way, idx, st) in wayParts)
            {
                var hy = new double[idx.Count]; var dy = new double[idx.Count];
                for (int i = 0; i < idx.Count; i++) { hy[i] = h[idx[i]]; dy[i] = depth[idx[i]]; }
                result[way.Id] = (st.ToArray(), hy, dy);
            }
            done(result);
        }

        /// <summary>A tube sample takes an NVDB 67 run's height when the run passes within this distance (m) …</summary>
        public const double NvdbMatch = 8;
        /// <summary>… and its direction is within this angle (degrees) of the tube's.</summary>
        public const double NvdbAngle = 30;
        /// <summary>A vertex more than this far (m, along the runs) from a run's free end is inside the surveyed tube: no portal (F2).</summary>
        public const double NvdbInside = 15;
        /// <summary>A portal takes NVDB's height when it is within this of the ground model's portal height (m); else the run is another tube.</summary>
        public const double NvdbPortalTol = 5;

        /// <summary>
        /// A structure joint at a tube's portal (RoadNetwork.StructureJoins) takes the surveyed height of an NVDB 69 portal within this
        /// distance (m; <see cref="NvdbTubes.PortalHeight"/>), when that height is at most <see cref="NvdbPortalAbove"/> over and
        /// <see cref="NvdbPortalBelow"/> under the DTM there (owner 2026-12-18, Hardangerbrua: the 20 m DTM at a portal in a cliff stood
        /// 1.7–18.8 m off the road). Over the bundle NVDB 69 heights lie a median 6.5 m under the DTM at the portal point and agree with
        /// NVDB's sign heights nearby (median 0.00 m); the bundle's NVDB 67 runs carry no heights, so this is a tube's only surveyed height.
        /// Portals that no deck runs into keep their DTM rule: taking NVDB there too lowered them and cut their approaches deeper into the
        /// 20 m DTM (pit survey holes +8 / +3 at Hardanger / Granvin; tasks/test_spots.md), left for the owner to decide.
        /// </summary>
        public const double NvdbPortalReach = 25, NvdbPortalAbove = 5, NvdbPortalBelow = 40;
        /// <summary>A/B switch for previews and tests: false makes a structure joint ignore NVDB 69 heights (the lower ground instead).</summary>
        public static bool NvdbPortalHeights = true;

        /// <summary><see cref="SeaFloors"/>: <paramref name="h"/> of the networks that go deep under the sea, at the register's height as far as the grade from their mouths reaches it.</summary>
        static bool[] DeepFloors(List<(RoadWay way, List<int> idx, List<double> st)> wayParts, List<bool> isPortal, double[] h, List<List<(int to, double len)>> adj)
        {
            int total = h.Length; double[] z = null; var deep = new Queue<int>();
            foreach (var (way, idx, st) in wayParts)
            {
                if (!BridgeHeights.Tube(way.Id, out var known)) continue; if (z == null) { z = new double[total]; for (int i = 0; i < total; i++) z[i] = double.NaN; }
                for (int k = 0; k < idx.Count; k++) { double y = RoadNetwork.Interp(known.s, known.h, st[k]); z[idx[k]] = double.IsNaN(z[idx[k]]) ? y : math.min(z[idx[k]], y); if (y < -DeepFrom) deep.Enqueue(idx[k]); }
            }
            if (deep.Count == 0) return null;
            // The whole of each such network, as far as its tubes join.
            var sea = new bool[total]; while (deep.Count > 0) { int i = deep.Dequeue(); if (sea[i]) continue; sea[i] = true; foreach (var (to, _) in adj[i]) if (!sea[to]) deep.Enqueue(to); }
            var mouth = new double[total]; for (int i = 0; i < total; i++) mouth[i] = isPortal[i] ? 0 : double.PositiveInfinity; mouth = Spread(adj, mouth, 1);
            var held = new bool[total]; for (int i = 0; i < total; i++) held[i] = mouth[i] <= MouthKeep; var src = new double[total]; var val = new double[total]; double[] low = null, high = null;
            // What that grade reaches from what is held. Between two mouths it does not join (their heights are the terrain's, one of them wrong) the floor stays as it was, and is held too.
            for (int round = 0; round < 8; round++)
            {
                low = new double[total]; high = new double[total]; for (int i = 0; i < total; i++) { low[i] = held[i] ? -h[i] : double.PositiveInfinity; high[i] = held[i] ? h[i] : double.PositiveInfinity; }
                low = Spread(adj, low, SeaGrade); high = Spread(adj, high, SeaGrade); bool more = false; for (int i = 0; i < total; i++) if (!held[i] && !double.IsInfinity(high[i]) && -low[i] > high[i]) held[i] = more = true; if (!more) break;
            }
            // The grade grows from PortalStart where the floor begins to leave today's to its full over PortalRun metres: no kink there.
            var past = new double[total]; for (int i = 0; i < total; i++) past[i] = held[i] ? 0 : double.PositiveInfinity; past = Spread(adj, past, 1);
            for (int i = 0; i < total; i++) if (!held[i] && !double.IsInfinity(high[i])) { double d = math.min(past[i], PortalRun), less = (SeaGrade - PortalStart) * (d - d * d / (2 * PortalRun)); low[i] -= less; high[i] -= less; }
            // A gap in the register takes the difference of the nearest place it has.
            for (int i = 0; i < total; i++) { src[i] = held[i] || !double.IsNaN(z[i]) ? 0 : double.PositiveInfinity; val[i] = held[i] || double.IsNaN(z[i]) ? 0 : z[i] - h[i]; }
            var by = Nearest(adj, src, val); var to2 = (double[])h.Clone();
            for (int i = 0; i < total; i++) if (sea[i] && !held[i]) to2[i] = double.IsInfinity(high[i]) ? h[i] + by[i] : math.clamp(h[i] + by[i], -low[i], math.max(-low[i], high[i]));
            for (int i = 0; i < total; i++) { h[i] = math.min(h[i], to2[i]); sea[i] &= !held[i]; }   // (never higher than before: there the land over it was asked)
            EvenGrade(adj, h, sea); return sea;
        }

        /// <summary>Where three tubes meet under the sea no line through the point is straight for all of them (Finnøytunnelen, 59.11583, 5.79471: 13 % of change on one arm): within <see cref="BranchRun"/> m each sample goes to the mean of its neighbours', so the change is shared by the arms and spread along them.</summary>
        static void LevelBranches(List<List<(int to, double len)>> adj, double[] h, bool[] free, double[] most)
        {
            var from = new double[h.Length]; bool any = false; for (int i = 0; i < h.Length; i++) { bool b = free[i] && adj[i].Count > 2; from[i] = b ? 0 : double.PositiveInfinity; any |= b; }
            if (!any) return;
            from = Spread(adj, from, 1);
            for (int sweep = 0; sweep < 150; sweep++)
                for (int i = 0; i < h.Length; i++)
                {
                    if (!free[i] || !(from[i] < BranchRun)) continue; double sum = 0, weight = 0;
                    foreach (var (to, len) in adj[i]) { double w = 1 / math.max(len, 0.5); sum += w * h[to]; weight += w; }
                    if (weight > 0) h[i] = math.min(sum / weight, most[i]);
                }
        }
        const double BranchRun = 80;

        /// <summary>No steeper than <see cref="SeaGrade"/> between two samples, also where the register ends in the middle of a network: half way between the highest such line under it and the lowest over it. Only <paramref name="free"/> samples move.</summary>
        static void EvenGrade(List<List<(int to, double len)>> adj, double[] h, bool[] free)
        {
            var under = Spread(adj, h, SeaGrade); var up = new double[h.Length]; for (int i = 0; i < up.Length; i++) up[i] = -h[i]; var above = Spread(adj, up, SeaGrade);
            for (int i = 0; i < h.Length; i++) if (free[i]) h[i] = (under[i] - above[i]) / 2;
        }

        static void ApplyNvdb(NvdbTubes nvdb, List<(RoadWay way, List<int> idx, List<double> st)> wayParts, List<double2> pos, List<bool> isPortal, List<double> portalY,
            Func<Utm33, float> ground, double[] h, List<List<(int to, double len)>> adj, double ease = 0)
        {
            int total = h.Length;
            var z = new double[total]; double[] low = null, high = null, before = ease > 0 ? (double[])h.Clone() : null;
            if (ease > 0)
            {
                // What a road of that grade reaches from the portals: −low … high.
                low = new double[total]; high = new double[total];
                for (int i = 0; i < total; i++) { low[i] = isPortal[i] ? -portalY[i] : double.PositiveInfinity; high[i] = isPortal[i] ? portalY[i] : double.PositiveInfinity; }
                var way0 = new double[total]; for (int i = 0; i < total; i++) way0[i] = isPortal[i] ? 0 : double.PositiveInfinity;
                low = Spread(adj, low, ease); high = Spread(adj, high, ease); way0 = Spread(adj, way0, 1);
                // The grade grows from PortalStart at the mouth to its full over PortalRun metres: no kink where the approach meets the tube.
                for (int i = 0; i < total; i++) if (!isPortal[i] && !double.IsInfinity(way0[i])) { double d = math.min(way0[i], PortalRun), less = (ease - PortalStart) * (d - d * d / (2 * PortalRun)); low[i] -= less; high[i] -= less; }
            }
            for (int i = 0; i < total; i++) z[i] = double.NaN;
            foreach (var (way, idx, st) in wayParts)
            {
                double prev = double.NaN; (double[] s, double[] h) known = default;
                if (ease > 0 && !BridgeHeights.Tube(way.Id, out known)) continue;
                for (int k = 0; k < idx.Count; k++)
                {
                    int i = idx[k];
                    if (ease > 0) { double hk = RoadNetwork.Interp(known.s, known.h, st[k]); z[i] = double.IsNaN(z[i]) ? hk : math.min(z[i], hk); continue; }
                    var dir = pos[idx[math.min(k + 1, idx.Count - 1)]] - pos[idx[math.max(k - 1, 0)]];
                    double zi = nvdb.HeightAt(pos[i], dir, double.IsNaN(prev) ? h[i] : prev);
                    if (!double.IsNaN(zi)) { z[i] = double.IsNaN(z[i]) ? zi : math.min(z[i], zi); prev = zi; }
                }
                // A lone sample more than 2 m off both matched neighbours picked another tube (stacked tubes, a ramp): dropped.
                for (int k = 1; k + 1 < idx.Count; k++)
                {
                    double a = z[idx[k - 1]], b = z[idx[k]], c = z[idx[k + 1]];
                    if (!double.IsNaN(a) && !double.IsNaN(b) && !double.IsNaN(c) && math.abs(b - a) > 2 && math.abs(b - c) > 2) z[idx[k]] = double.NaN;
                }
            }
            // Portals: NVDB's height where it agrees with the ground model's portal height (the approach is graded to it in the fit).
            var src = new double[total]; var val = new double[total];
            for (int i = 0; i < total; i++) { src[i] = double.PositiveInfinity; val[i] = 0; }
            for (int i = 0; i < total; i++)
            {
                if (isPortal[i])
                {
                    if (ease <= 0 && !double.IsNaN(z[i]) && math.abs(z[i] - portalY[i]) < NvdbPortalTol) { portalY[i] = z[i]; h[i] = z[i]; }
                    src[i] = 0; val[i] = 0;
                }
                else if (!double.IsNaN(z[i])) { src[i] = 0; val[i] = z[i] - h[i]; }
            }
            // The difference along each way: linear between fixed samples, beyond them the nearest fixed sample's along the tubes.
            var near = Nearest(adj, src, val);
            var c2 = new double[total];
            for (int i = 0; i < total; i++) c2[i] = near[i];
            foreach (var (way, idx, st) in wayParts)
            {
                int last = -1;
                for (int k = 0; k < idx.Count; k++)
                {
                    if (src[idx[k]] != 0) continue;
                    if (last >= 0)
                        for (int j = last + 1; j < k; j++)
                            c2[idx[j]] = math.lerp(val[idx[last]], val[idx[k]], (st[j] - st[last]) / math.max(1e-9, st[k] - st[last]));
                    last = k;
                }
            }
            for (int i = 0; i < total; i++) if (!isPortal[i]) h[i] += src[i] == 0 ? val[i] : c2[i];
            // Between two mouths no such road joins (their heights are the terrain's, one of them wrong) the floor stays as it was.
            if (low != null) for (int i = 0; i < total; i++) if (!isPortal[i] && !double.IsInfinity(high[i])) h[i] = -low[i] <= high[i] ? math.clamp(h[i], -low[i], high[i]) : before[i];
        }

        /// <summary>A/B switch for previews and tests: false lets each tube at a split climb or dive from the shared node on and leaves tubes that cross where they are (before 2026-12-24).</summary>
        public static bool LevelSplits = true;
        /// <summary>Told what the floor rules decide, way by way (<c>-previewTubeBorders</c>, to compare two regions); null in the game.</summary>
        public static Action<string> Trace;
        /// <summary>The grade (m per metre) at which a tube comes back from a split's common floor to its own.</summary>
        public const double SplitGrade = 0.03;

        /// <summary>The carriageway's half width in a tube way: up to the registered walls, as it is drawn where NVDB's road is as wide; and the tube's walls and crown.</summary>
        static (double half, double wall, double crown) TubeOf(RoadWay w)
        {
            var spec = ProfileGrader.LaneSpecFor(w.Tags).Value; float paved = 2f * spec.Half; var tube = TubeTags.ShapeOf(w.Tags, ref paved);
            return (math.max(spec.Half, tube.Half - TubeShape.Edge), RoadConstants.TunnelHalf(spec.Half, tube), RoadConstants.TunnelCrown(spec.Half, tube));
        }

        /// <summary>
        /// Two tubes that cross without a junction (a ramp over the main tube) keep a roof and a road between them (<see cref="UnderpassRoof"/> and the roof's
        /// thickness): the lower one, by OSM's layer, else the one that lies lower now, goes down as deep as <see cref="SubseaGrade"/> from the portals reaches; what is
        /// still missing (a portal near by: Vålerenga's ramps, 59.90167, 10.78250) the upper one rises, as far as that grade and the ground over it allow. Before
        /// 2026-12-24 they kept what the straight lines between their portals gave (1–3 m at Vestbanen in Oslo) and ran through each other's rooms.
        /// </summary>
        static IEnumerator KeepApart(List<(RoadWay way, List<int> idx, List<double> st)> wayParts, List<double2> pos, List<List<(int to, double len)>> adj, List<bool> isPortal, List<double> portalY, Func<Utm33, float> ground, double[] h, Func<bool> pause)
        {
            const double cell = 40;
            var grid = new Dictionary<int2, List<int2>>(); int parts = wayParts.Count;
            for (int w = 0; w < parts; w++)
                for (int i = 0; i + 1 < wayParts[w].idx.Count; i++)
                {
                    var c = (int2)math.floor((pos[wayParts[w].idx[i]] + pos[wayParts[w].idx[i + 1]]) / 2 / cell);
                    if (!grid.TryGetValue(c, out var l)) grid[c] = l = new List<int2>(4);
                    l.Add(new int2(w, i));
                }
            var crossings = new List<(int low, int lowAt, int high, int highAt)>();
            int Layer(RoadWay w) => w.Tags.TryGetValue("layer", out var v) && int.TryParse(v, out var n) ? n : -1;
            foreach (var kv in grid)
            {
                if (pause()) yield return null;
                foreach (var a in kv.Value)
                    for (int dx = -1; dx <= 1; dx++)
                        for (int dy = -1; dy <= 1; dy++)
                        {
                            if (!grid.TryGetValue(kv.Key + new int2(dx, dy), out var near)) continue;
                            foreach (var b in near)
                            {
                                if (b.x <= a.x) continue;
                                var ia = wayParts[a.x].idx; var ib = wayParts[b.x].idx;
                                double2 p = pos[ia[a.y]], r = pos[ia[a.y + 1]] - p, q = pos[ib[b.y]], t = pos[ib[b.y + 1]] - q, d = q - p; double den = r.x * t.y - r.y * t.x;
                                if (math.abs(den) < 1e-9) continue;
                                double u = (d.x * t.y - d.y * t.x) / den, v = (d.x * r.y - d.y * r.x) / den;
                                if (u < 0 || u > 1 || v < 0 || v > 1) continue;
                                bool junction = false; double2 at = p + r * u;   // a vertex of both ways within 25 m
                                for (int k = math.max(0, a.y - 6); k < math.min(ia.Count, a.y + 7) && !junction; k++) junction = math.distance(pos[ia[k]], at) < 25 && ib.Contains(ia[k]);
                                if (junction) continue;
                                int la = Layer(wayParts[a.x].way), lb = Layer(wayParts[b.x].way);
                                bool aLow = la != lb ? la < lb : math.lerp(h[ia[a.y]], h[ia[a.y + 1]], u) <= math.lerp(h[ib[b.y]], h[ib[b.y + 1]], v);
                                crossings.Add(aLow ? (a.x, a.y, b.x, b.y) : (b.x, b.y, a.x, a.y));
                            }
                        }
            }
            if (Trace != null) foreach (var (low, lowAt, high, highAt) in crossings) Trace(FormattableString.Invariant($"cross low {wayParts[low].way.Id} {h[wayParts[low].idx[lowAt]]:0.00} high {wayParts[high].way.Id} {h[wayParts[high].idx[highAt]]:0.00} at {pos[wayParts[low].idx[lowAt]].x:0} {pos[wayParts[low].idx[lowAt]].y:0}"));
            if (crossings.Count == 0) yield break;
            crossings.Sort((x, y) => { var p = pos[wayParts[x.low].idx[x.lowAt]]; var q = pos[wayParts[y.low].idx[y.lowAt]]; int c = p.x.CompareTo(q.x); return c != 0 ? c : p.y.CompareTo(q.y); });
            var reach = new double[h.Length];
            for (int i = 0; i < reach.Length; i++) reach[i] = isPortal[i] ? -portalY[i] : double.PositiveInfinity;
            reach = Spread(adj, reach, SubseaGrade);   // −(as low as the descent from the portals gets)
            // The samples of one way beside the other one of a crossing, from it outwards, with the other's floor there.
            IEnumerable<(int k, double y)> Beside(int way, int at, int other, double reachM)
            {
                var il = wayParts[way].idx; var ih = wayParts[other].idx;
                for (int step = -1; step <= 1; step += 2)
                    for (int k = step < 0 ? at : at + 1; k >= 0 && k < il.Count; k += step)
                    {
                        double best = double.MaxValue, y = 0; double2 p = pos[il[k]];
                        for (int j = 0; j + 1 < ih.Count; j++)
                        {
                            double2 a = pos[ih[j]], ab = pos[ih[j + 1]] - a; double f = math.saturate(math.dot(p - a, ab) / math.max(1e-9, math.lengthsq(ab))), d = math.distance(p, a + ab * f);
                            if (d < best) { best = d; y = math.lerp(h[ih[j]], h[ih[j + 1]], f); }
                        }
                        if (best > reachM) break;
                        yield return (il[k], y);
                    }
            }
            var up = new double[h.Length];
            for (int i = 0; i < up.Length; i++) up[i] = isPortal[i] ? portalY[i] : double.PositiveInfinity;
            up = Spread(adj, up, SubseaGrade);         // as high as the climb from the portals gets
            for (int round = 0; round < 4; round++)    // one moved may cross a third; the upper ones only once the lower ones are as deep as they get
            {
                bool raise = round >= 2, any = false;
                var cap = new double[h.Length]; for (int i = 0; i < cap.Length; i++) cap[i] = double.PositiveInfinity;
                foreach (var (low, lowAt, high, highAt) in crossings)
                {
                    if (pause()) yield return null;
                    var tl = TubeOf(wayParts[low].way); var th = TubeOf(wayParts[high].way);
                    double room = tl.crown + RoadConstants.TunnelWallThick + UnderpassRoof, beside = tl.wall + th.wall + RoadConstants.TunnelWallThick;
                    foreach (var (k, y) in raise ? Beside(high, highAt, low, beside) : Beside(low, lowAt, high, beside))
                    {
                        double want = raise ? math.min(math.min(y + SagRound + room, up[k]), ground(new Utm33(pos[k].x, pos[k].y)) - th.crown - UnderpassRoof) : math.max(y - room, -reach[k]);
                        if (raise ? want <= h[k] + 0.05 : want >= h[k] - 0.05) continue;
                        cap[k] = math.min(cap[k], (raise ? -want : want) - SagRound); any = true;
                    }
                }
                if (!any) continue;
                var e = Spread(adj, cap, SubseaGrade);
                for (int i = 0; i < h.Length; i++) if (!isPortal[i]) h[i] = raise ? math.max(h[i], math.min(-e[i], up[i])) : math.min(h[i], math.max(e[i], -reach[i]));
            }
        }

        /// <summary><see cref="VerticalCurves"/> rounds the bottom of a dip up by about this much (m).</summary>
        const double SagRound = 1.4;

        /// <summary>A floor followed by <see cref="ShareFloors"/> climbs or falls at most this much (m per m) from one sample to the next: more is another road's.</summary>
        const double FloorGoesOn = 0.12;

        /// <summary>
        /// Two tubes that run side by side without a wall's width between their carriageways (<see cref="TubeWalls.FloorGap"/>) are one room and have one floor, at the mouths too: half way between the two. Each had its own
        /// from the terrain over its own mouth, 0.6 to 3.4 m apart, and a car at the edge of its lane stepped up or down (tunnel_steps_20261227: 27 of the 44 places with data). In the register both have one height wherever it knows
        /// them, below the game's.
        /// Off: with the surveyed mouths (<see cref="MouthHeights"/>) nearly all such tubes agree by themselves, and in a dozen other places a tube moved half way was too steep or left too little under a slip road (59.90941, 10.62743).
        /// </summary>
        public static bool TwinFloors = false;
        /// <summary>Two floors further apart than this (m) are on two levels.</summary>
        const double TwinMost = 4;
        /// <summary>Their floors come together at this part of <see cref="SplitGrade"/>: at the whole of it more tubes were too steep.</summary>
        const double TwinPart = 0.5;

        /// <summary>Per sample beside such a tube: the two samples of that tube it lies between, and where.</summary>
        static List<(int i, int a, int b, double t)> TwinSamples(List<(RoadWay way, List<int> idx, List<double> st)> wayParts, List<double2> pos, List<bool> isPortal)
        {
            const double cell = 25; var grid = new Dictionary<int2, List<(int a, int b, int w)>>(); var half = new double[wayParts.Count]; var list = new List<(int, int, int, double)>();
            for (int w = 0; w < wayParts.Count; w++) half[w] = TubeOf(wayParts[w].way).half;
            for (int w = 0; w < wayParts.Count; w++)
                for (int k = 0; k + 1 < wayParts[w].idx.Count; k++)
                {
                    int a = wayParts[w].idx[k], b = wayParts[w].idx[k + 1]; var c = (int2)math.floor((pos[a] + pos[b]) / 2 / cell);
                    if (!grid.TryGetValue(c, out var l)) grid[c] = l = new List<(int, int, int)>(); l.Add((a, b, w));
                }
            for (int w = 0; w < wayParts.Count; w++)
            {
                var idx = wayParts[w].idx;
                for (int k = 0; k < idx.Count; k++)
                {
                    double2 p = pos[idx[k]], dir = math.normalizesafe(pos[idx[math.min(k + 1, idx.Count - 1)]] - pos[idx[math.max(k - 1, 0)]]); var c = (int2)math.floor(p / cell);
                    double best = double.MaxValue; (int a, int b, double t) at = default;
                    for (int dx = -1; dx <= 1; dx++) for (int dy = -1; dy <= 1; dy++)
                        if (grid.TryGetValue(c + new int2(dx, dy), out var l))
                            foreach (var (a, b, other) in l)
                            {
                                if (other == w) continue; double2 q = pos[b] - pos[a]; double len = math.length(q); if (len < 1e-3 || math.abs(math.dot(q, dir)) < 0.9 * len) continue;
                                double t = math.dot(p - pos[a], q) / (len * len), past = math.max(-t, t - 1) * len; if (past > (isPortal[idx[k]] ? MouthsBeside : 0.5)) continue; t = math.saturate(t);
                                double d = math.abs(q.x * (p.y - pos[a].y) - q.y * (p.x - pos[a].x)) / len + math.max(0, past) * 0.01; if (d < best && d < half[w] + half[other]) { best = d; at = (a, b, t); }
                            }
                    if (best < double.MaxValue) list.Add((idx[k], at.a, at.b, at.t));
                }
            }
            return list;
        }
        /// <summary>Such tubes meet: each goes half the way to the other's floor, no more than <see cref="TwinPart"/> of <see cref="SplitGrade"/> per metre from its own mouth, and the change fades as gently beyond. <paramref name="only"/>: samples that may move (null: all).</summary>
        static void MeetTwins(List<List<(int to, double len)>> adj, List<bool> isPortal, double[] h, List<(int i, int a, int b, double t)> twins, bool[] only)
        {
            if (twins.Count == 0) return; int total = h.Length; double grade = SplitGrade * TwinPart;
            var may = new double[total]; for (int i = 0; i < total; i++) may[i] = isPortal[i] || only != null && !only[i] ? 0 : double.PositiveInfinity; may = Spread(adj, may, grade);
            for (int round = 0; round < 6; round++)
            {
                var up = new double[total]; var down = new double[total]; bool any = false; for (int i = 0; i < total; i++) up[i] = down[i] = double.PositiveInfinity;
                foreach (var (i, a, b, t) in twins)
                {
                    double off = (math.lerp(h[a], h[b], t) - h[i]) / 2; if (math.abs(off) < 0.02 || math.abs(off) > TwinMost / 2) continue; off = math.sign(off) * math.min(math.abs(off), may[i]); if (off == 0) continue; any = true;
                    if (off > 0) up[i] = math.min(up[i], -off); else down[i] = math.min(down[i], off);
                }
                if (!any) return; up = Spread(adj, up, grade); down = Spread(adj, down, grade);
                for (int i = 0; i < total; i++) if (may[i] > 0) h[i] += math.max(0, double.IsInfinity(up[i]) ? 0 : -up[i]) - math.max(0, double.IsInfinity(down[i]) ? 0 : -down[i]);
            }
        }
        /// <summary>A mouth this far (m) past the other tube's lies beside it too.</summary>
        const double MouthsBeside = 15;

        /// <summary>The mouths of such tubes: both half way, or at the one a bridge or the survey holds.</summary>
        static void LevelMouths(List<(int i, int a, int b, double t)> twins, List<bool> isPortal, HashSet<int> pinned, List<double> portalY)
        {
            for (int round = 0; round < 3; round++)
                foreach (var (i, a, b, _) in twins)
                {
                    int j = isPortal[a] ? a : b; if (!isPortal[i] || !isPortal[j]) continue; double apart = portalY[i] - portalY[j]; if (math.abs(apart) < 0.02 || !(math.abs(apart) < TwinMost)) continue;
                    bool hi = pinned.Contains(i), hj = pinned.Contains(j); if (hi && hj) continue; double y = hi ? portalY[i] : hj ? portalY[j] : (portalY[i] + portalY[j]) / 2; portalY[i] = portalY[j] = y;
                }
        }

        /// <summary>
        /// Where two tubes part (or meet) underground their carriageways lie side by side in one open room until there is a wall's width between them
        /// (<see cref="TubeWalls.NoseGap"/>): so far they have one floor, the more important road's (the class, then the longer way, then the lower id), and
        /// only then does the other climb or dive, at <see cref="SplitGrade"/> from it. Before 2026-12-24 a ramp left the main road's floor at the node: a
        /// metres-high ledge along the lanes (Operatunnelen's ramps at Vestbanen, 2.7 m apart with the lanes side by side). Way by way, the important first; the
        /// stretch side by side begins at a joint with the other road, over as many ways as it takes: tubes that only cross are left alone.
        /// </summary>
        static IEnumerator ShareFloors(List<(RoadWay way, List<int> idx, List<double> st)> wayParts, List<double2> pos, List<List<(int to, double len)>> adj, List<bool> isPortal, double[] h, Func<bool> pause)
        {
            const double cell = 25;
            var order = new List<int>(); for (int w = 0; w < wayParts.Count; w++) order.Add(w);
            double Length(int w) { var st = wayParts[w].st; return math.round(st[st.Count - 1] - st[0]); }
            int Rank(int w) => 2 * RoadGraph.ClassOf(wayParts[w].way.Kind) + (wayParts[w].way.Kind.EndsWith("_link") ? 1 : 0);
            order.Sort((a, b) =>
            {
                int c = Rank(a).CompareTo(Rank(b));
                if (c == 0) c = Length(b).CompareTo(Length(a));
                return c != 0 ? c : wayParts[a].way.Id.CompareTo(wayParts[b].way.Id);
            });
            var toPortal = new double[h.Length]; for (int i = 0; i < h.Length; i++) toPortal[i] = isPortal[i] ? 0 : double.PositiveInfinity;
            toPortal = Spread(adj, toPortal, 1);
            var done = new Dictionary<int2, List<(int a, int b, double half)>>();
            var state = new byte[h.Length];   // 1: a more important road's, 2: beside one, on its floor
            var off = new double[h.Length];
            while (order.Count > 0)
            {
                // Of the most important ones left first one that joins a road that is done: what it moves is passed on to the ways behind it, not stopped at them.
                int next = 0; for (int i = 0; i < order.Count && Rank(order[i]) == Rank(order[0]); i++) if (wayParts[order[i]].idx.Exists(k => state[k] != 0)) { next = i; break; }
                int w = order[next]; order.RemoveAt(next);
                Trace?.Invoke($"take {wayParts[w].way.Id}");
                var idx = wayParts[w].idx; double half = TubeOf(wayParts[w].way).half;
                double Beside(int k)   // the more important road's floor beside sample k, NaN where there is room for a wall
                {
                    double2 p = pos[idx[k]], dir = math.normalizesafe(pos[idx[math.min(k + 1, idx.Count - 1)]] - pos[idx[math.max(k - 1, 0)]]);
                    double best = double.MaxValue, y = double.NaN; var c = (int2)math.floor(p / cell);
                    for (int dx = -1; dx <= 1; dx++)
                        for (int dy = -1; dy <= 1; dy++)
                            if (done.TryGetValue(c + new int2(dx, dy), out var l))
                                foreach (var (a, b, other) in l)
                                {
                                    double2 q = pos[b] - pos[a]; double len = math.length(q);
                                    if (len < 1e-3 || math.abs(math.dot(q, dir)) < 0.7 * len) continue;
                                    double t = math.dot(p - pos[a], q) / (len * len); if (t < -0.02 || t > 1.02) continue;
                                    t = math.saturate(t); double d = math.distance(p, pos[a] + q * t);
                                    if (d < best && d < half + other + TubeWalls.FloorGap) { best = d; y = math.lerp(h[a], h[b], t); }
                                }
                    return y;
                }
                for (int i = 0; i < idx.Count; i++) off[idx[i]] = 0;
                var changed = new Queue<int>(); var st = wayParts[w].st; var fixedAt = new List<int>(); for (int i = 0; i < idx.Count; i++) if (state[idx[i]] != 0) fixedAt.Add(i);
                var began = new HashSet<int>();
                for (int e = 0; e < idx.Count; e++)
                {
                    if (state[idx[e]] == 0) continue;   // a joint with a road that is done
                    for (int step = -1; step <= 1; step += 2)
                    {
                        double floor = h[idx[e]];   // the floor it follows, from the joint on
                        for (int k = e + step; k >= 0 && k < idx.Count && state[idx[k]] == 0 && !isPortal[idx[k]]; k += step)
                        {
                            double y = Beside(k);
                            // The road beside it is another one all at once, on another floor (a tube between two others): not that one's too. Following it made a 4 m step in the middle of
                            // a tube (Operatunnelen, 59.90335, 10.75863; 2026-12-24).
                            if (double.IsNaN(y) || math.abs(y - floor) > FloorGoesOn * math.abs(st[k] - st[k - step]) + 0.1) break;
                            floor = y;
                            // A portal stays, and another joint that is done; no more than 6 % is added to the road from either.
                            double o = y - h[idx[k]], free = toPortal[idx[k]];
                            foreach (int f in fixedAt) if (f != e) free = math.min(free, math.abs(st[f] - st[k]));
                            o = math.sign(o) * math.min(math.abs(o), 2 * SplitGrade * free);
                            Trace?.Invoke(FormattableString.Invariant($"shift {wayParts[w].way.Id} {k} beside {y:0.00} by {o:0.00} free {free:0}"));
                            off[idx[k]] = o; h[idx[k]] += o; state[idx[k]] = 2; changed.Enqueue(idx[k]); began.Add(e);
                        }
                    }
                }
                // From there back to its own floor, over the ways that go on from it, and never at a portal.
                var add = new Dictionary<int, double>(); var holds = new Dictionary<int, double>();   // (on this way: as far as the next joint that is done allows)
                for (int k = 0; k < idx.Count; k++) foreach (int f in fixedAt) if (!began.Contains(f)) holds[idx[k]] = math.min(holds.TryGetValue(idx[k], out var had) ? had : double.PositiveInfinity, math.abs(st[f] - st[k]));
                while (changed.Count > 0)
                {
                    int i = changed.Dequeue(); double from = add.TryGetValue(i, out var got) ? got : off[i];
                    foreach (var (to, len) in adj[i])
                    {
                        if (state[to] != 0) continue;
                        double left = math.min(math.abs(from) - SplitGrade * len, 2 * SplitGrade * math.min(toPortal[to], holds.TryGetValue(to, out var room) ? room : double.PositiveInfinity));
                        if (left <= 0.01 || add.TryGetValue(to, out var was) && math.abs(was) >= left - 1e-6) continue;
                        add[to] = math.sign(from) * left; changed.Enqueue(to);
                    }
                }
                foreach (var kv in add) h[kv.Key] += kv.Value;
                for (int i = 0; i < idx.Count; i++) if (state[idx[i]] == 0) state[idx[i]] = 1;
                for (int i = 0; i + 1 < idx.Count; i++)
                {
                    var c = (int2)math.floor((pos[idx[i]] + pos[idx[i + 1]]) / 2 / cell);
                    if (!done.TryGetValue(c, out var l)) done[c] = l = new List<(int, int, double)>();
                    l.Add((idx[i], idx[i + 1], half));
                }
                if (pause()) yield return null;
            }
        }

        /// <summary>For every sample the value of the nearest source (src 0) along the graph (Dijkstra); 0 where none is reached.</summary>
        static double[] Nearest(List<List<(int to, double len)>> adj, double[] src, double[] val)
        {
            int n = src.Length;
            var d = new double[n]; var v = new double[n];
            var heap = new SortedSet<(double d, int i)>();
            for (int i = 0; i < n; i++) { d[i] = double.PositiveInfinity; if (src[i] == 0) { d[i] = 0; v[i] = val[i]; heap.Add((0, i)); } }
            while (heap.Count > 0)
            {
                var (dk, k) = heap.Min; heap.Remove(heap.Min);
                foreach (var (to, len) in adj[k])
                    if (dk + len < d[to]) { if (!double.IsPositiveInfinity(d[to])) heap.Remove((d[to], to)); d[to] = dk + len; v[to] = v[k]; heap.Add((d[to], to)); }
            }
            return v;
        }

        /// <summary>
        /// Owner 2026-12-14: mines and private service tunnel systems are not drawn. The ways of every tube network (tube ways joined by
        /// shared nodes) that holds only <c>service</c> / <c>track</c> ways, is at least <see cref="UnderpassMax"/> long (shorter ones are
        /// underpasses) and has no NVDB 67 run along it (a public road tunnel's own service tubes join its network and stay).
        /// </summary>
        public static HashSet<long> DroppedTubes(IEnumerable<RoadWay> ways, NvdbTubes nvdb)
        {
            var tubes = new List<RoadWay>();
            foreach (var w in ways) if (w?.Nodes != null && w.Nodes.Count >= 2 && KindOf(w.Tags) == TunnelKind.Tube && ProfileGrader.LaneSpecFor(w.Tags) != null) tubes.Add(w);
            var parent = new Dictionary<long, long>(LongKeys.Comparer);
            long Find(long x) { while (parent.TryGetValue(x, out var p) && p != x) { parent.TryGetValue(p, out var gp); parent[x] = gp; x = p; } return x; }
            foreach (var w in tubes)
            {
                long a = RoadGraph.NodeKey(w.Nodes[0]);
                if (!parent.ContainsKey(a)) parent[a] = a;
                foreach (var p in w.Nodes) { long k = RoadGraph.NodeKey(p); if (!parent.ContainsKey(k)) parent[k] = k; long ra = Find(a), rk = Find(k); if (ra != rk) parent[rk] = ra; }
            }
            var keep = new HashSet<long>(LongKeys.Comparer); var len = new Dictionary<long, double>(LongKeys.Comparer);
            foreach (var w in tubes)
            {
                long r = Find(RoadGraph.NodeKey(w.Nodes[0]));
                double l = 0; for (int i = 1; i < w.Nodes.Count; i++) l += math.distance(new double2(w.Nodes[i].E, w.Nodes[i].N), new double2(w.Nodes[i - 1].E, w.Nodes[i - 1].N));
                len[r] = (len.TryGetValue(r, out var x) ? x : 0) + l;
                string hw = w.Tag("highway");
                bool along = false;
                if (nvdb != null) foreach (var p in w.Nodes) if (nvdb.Near(new double2(p.E, p.N))) { along = true; break; }
                if (hw != "service" && hw != "track" || along) keep.Add(r);
            }
            var dropped = new HashSet<long>(LongKeys.Comparer);
            foreach (var w in tubes)
            {
                long r = Find(RoadGraph.NodeKey(w.Nodes[0]));
                if (!keep.Contains(r) && len[r] >= UnderpassMax) dropped.Add(w.Id);
            }
            return dropped;
        }

        /// <summary>A tube network shorter than this (m) is an underpass (tasks/plan_20261214_tunnels_audit.md RC1).</summary>
        public const double UnderpassMax = TubeTags.UnderpassMax;

        /// <summary>Lazy Jacobi sweeps of <see cref="VerticalCurves"/>: a kink is rounded over about ±5 m × √(sweeps / 2) ≈ ±25 m (a Gaussian σ), a corner of 8 % to an R ≈ 800 m vertical curve.</summary>
        public const int CurveSweeps = 50;

        /// <summary>
        /// Round the floor's kinks into vertical curves (2026-12-10, a portal survey: every portal had a V just inside it, Lærdalstunnelen
        /// 8 % down for 25 m and 8 % up again, Vallaviktunnelen 1 m deep 12 m in: the cover rule above wants <see cref="TubeCover"/> of rock
        /// over the crown, which a portal's thin rock never has, and the 8 % cones meet in kinks that throw a car at the speed limit).
        /// Weighted-mean sweeps (this is one, <see cref="CurveSweeps"/> of them) along the tube graph (weights 1 / length) with the portals held: a straight line between vertices and the
        /// harmonic joints are left as they are, only the kinks of the dives are rounded, so the floor leaves a portal on the line the
        /// road arrives on and dips under a fjord or a street in curves.
        /// </summary>
        static void VerticalCurves(List<List<(int to, double len)>> adj, List<bool> isPortal, double[] h, double[] next)
        {
            for (int i = 0; i < h.Length; i++)
            {
                if (isPortal[i] || adj[i].Count == 0) { next[i] = h[i]; continue; }
                double sw = 0, sh = 0;
                foreach (var (to, len) in adj[i]) { double w = 1 / math.max(len, 0.5); sw += w; sh += w * h[to]; }
                next[i] = 0.5 * h[i] + 0.5 * sh / sw;
            }
        }

        /// <summary>min over sources j of (src_j + grade × d(j, x)) for every sample x, d the distance along the graph (Dijkstra).</summary>
        static double[] Spread(List<List<(int to, double len)>> adj, double[] src, double grade)
        {
            int n = src.Length;
            var d = (double[])src.Clone();
            var heap = new List<(double k, int v)>();
            void Push(double k, int v)
            {
                heap.Add((k, v)); int i = heap.Count - 1;
                while (i > 0) { int p = (i - 1) >> 1; if (heap[p].k <= heap[i].k) break; (heap[p], heap[i]) = (heap[i], heap[p]); i = p; }
            }
            (double k, int v) Pop()
            {
                var top = heap[0]; heap[0] = heap[heap.Count - 1]; heap.RemoveAt(heap.Count - 1);
                for (int i = 0; ;)
                {
                    int l = 2 * i + 1, r = l + 1, m = i;
                    if (l < heap.Count && heap[l].k < heap[m].k) m = l;
                    if (r < heap.Count && heap[r].k < heap[m].k) m = r;
                    if (m == i) break;
                    (heap[m], heap[i]) = (heap[i], heap[m]); i = m;
                }
                return top;
            }
            for (int i = 0; i < n; i++) if (!double.IsPositiveInfinity(d[i])) Push(d[i], i);
            while (heap.Count > 0)
            {
                var (k, v) = Pop();
                if (k > d[v]) continue;
                foreach (var (to, len) in adj[v])
                {
                    double nk = k + grade * len;
                    if (nk < d[to]) { d[to] = nk; Push(nk, to); }
                }
            }
            return d;
        }
        /// <summary>At most this many other regions are read for the tubes a region's tubes go on into (Gameplay.NeighbourTubes).</summary>
        public const int ContextRegions = 8;

        /// <summary>A tube this near (m) another one can move its floor: they cross, or one runs beside the other's crossing.</summary>
        public const double ContextNear = 30;

        /// <summary>The distance between two segments in plan.</summary>
        public static double Apart(double2 a, double2 b, double2 p, double2 q)
        {
            double Cross(double2 u, double2 v) => u.x * v.y - u.y * v.x;
            if (Cross(b - a, p - a) * Cross(b - a, q - a) < 0 && Cross(q - p, a - p) * Cross(q - p, b - p) < 0) return 0;
            double To(double2 x, double2 s, double2 e) { var d = e - s; return math.distance(x, s + d * math.saturate(math.dot(x - s, d) / math.max(1e-9, math.lengthsq(d)))); }
            return math.min(math.min(To(a, p, q), To(b, p, q)), math.min(To(p, a, b), To(q, a, b)));
        }
    }
}

namespace Rally.Roads
{
    /// <summary>
    /// The NVDB 67 Tunnelløp runs (with heights) and 69 portals of a region, indexed for <see cref="Tunnels.NetworkProfiles"/>: the
    /// floor height along a tube (F1) and whether a vertex lies inside a surveyed tube, far from where a run meets daylight (F2).
    /// Heights of −999999 (NVDB: unknown) and runs without heights are left out.
    /// </summary>
    public sealed class NvdbTubes
    {
        public readonly List<NvdbTubeRun> Runs = new List<NvdbTubeRun>();
        readonly List<(double2 a, double2 b, double za, double zb, int run, double s0)> segs = new List<(double2, double2, double, double, int, double)>();
        readonly Dictionary<(int, int), List<int>> grid = new Dictionary<(int, int), List<int>>();
        readonly List<double2> freeEnds = new List<double2>();
        readonly List<double2> portals = new List<double2>();
        /// <summary>NVDB 69 portals with a surveyed height: the middle of the line across the mouth (x, y) and the road there (z).</summary>
        public readonly List<double3> PortalHeights = new List<double3>();
        const double Cell = 32;

        public NvdbTubes(IEnumerable<NvdbTubeRun> runs, IEnumerable<Utm33> portals69 = null, IEnumerable<double3> portalMids = null)
        {
            if (portals69 != null) foreach (var p in portals69) portals.Add(new double2(p.E, p.N));
            if (portalMids != null) foreach (var p in portalMids) if (!double.IsNaN(p.z)) PortalHeights.Add(p);
            if (runs == null) return;
            foreach (var r in runs)
            {
                if (r?.Points == null || r.Points.Count < 2) continue;
                bool ok = true;
                foreach (var p in r.Points) if (double.IsNaN(p.z) || p.z < -1000 || p.z > 3000) { ok = false; break; }
                if (!ok) continue;
                int ri = Runs.Count; Runs.Add(r);
                double s = 0;
                for (int i = 0; i + 1 < r.Points.Count; i++)
                {
                    var a = r.Points[i].xy; var b = r.Points[i + 1].xy;
                    int si = segs.Count; segs.Add((a, b, r.Points[i].z, r.Points[i + 1].z, ri, s));
                    s += math.distance(a, b);
                    for (int gx = (int)math.floor((math.min(a.x, b.x) - Tunnels.NvdbMatch) / Cell); gx <= (int)math.floor((math.max(a.x, b.x) + Tunnels.NvdbMatch) / Cell); gx++)
                        for (int gy = (int)math.floor((math.min(a.y, b.y) - Tunnels.NvdbMatch) / Cell); gy <= (int)math.floor((math.max(a.y, b.y) + Tunnels.NvdbMatch) / Cell); gy++)
                        {
                            if (!grid.TryGetValue((gx, gy), out var l)) grid[(gx, gy)] = l = new List<int>(2);
                            l.Add(si);
                        }
                }
            }
            // A run's end where no run goes on (10 m further out along the run's direction) and that is no branch's end on another run's
            // line is where the surveyed tube meets daylight (a run split mid-tube goes on in the next one; the run of the other direction
            // lying on it ends there too).
            for (int ri = 0; ri < Runs.Count; ri++)
            {
                var pts = Runs[ri].Points; int n = pts.Count;
                foreach (var (e, from) in new[] { (pts[0].xy, pts[1].xy), (pts[n - 1].xy, pts[n - 2].xy) })
                {
                    // A branch's end on another run's line (an underground junction): not free either.
                    bool branch = false;
                    foreach (var (si, d, t) in Segments(e, 3))
                    {
                        var other = Runs[segs[si].run].Points;
                        if (segs[si].run == ri || math.distance(e, other[0].xy) < 3 || math.distance(e, other[other.Count - 1].xy) < 3) continue;
                        branch = true; break;
                    }
                    if (!branch && !Near(e + 10 * math.normalizesafe(e - from), 3)) freeEnds.Add(e);
                }
            }
        }

        IEnumerable<(int seg, double dist, double t)> Segments(double2 p, double limit)
        {
            if (!grid.TryGetValue(((int)math.floor(p.x / Cell), (int)math.floor(p.y / Cell)), out var l)) yield break;
            foreach (int si in l)
            {
                var (a, b, _, _, _, _) = segs[si];
                var ab = b - a; double len2 = math.lengthsq(ab);
                double t = len2 > 1e-12 ? math.saturate(math.dot(p - a, ab) / len2) : 0;
                double d = math.distance(p, a + t * ab);
                if (d <= limit) yield return (si, d, t);
            }
        }

        /// <summary>
        /// The surveyed road height at the NVDB 69 portal nearest <paramref name="p"/> within <see cref="Tunnels.NvdbPortalReach"/> (NaN: none).
        /// OSM's portal node often lies 10–20 m inside NVDB's portal line (Vallaviktunnelen at Hardangerbrua: 21 m).
        /// </summary>
        public double PortalHeight(double2 p)
        {
            double best = Tunnels.NvdbPortalReach, z = double.NaN;
            foreach (var q in PortalHeights) { double d = math.distance(q.xy, p); if (d < best) { best = d; z = q.z; } }
            return z;
        }

        /// <summary>A run passes within <see cref="Tunnels.NvdbMatch"/>.</summary>
        public bool Near(double2 p, double limit = Tunnels.NvdbMatch) { foreach (var _ in Segments(p, limit)) return true; return false; }

        /// <summary>
        /// The surveyed road height at <paramref name="p"/> for a tube heading <paramref name="dir"/> (either way): of the runs within
        /// <see cref="Tunnels.NvdbMatch"/> and <see cref="Tunnels.NvdbAngle"/>, the one whose height is nearest <paramref name="hint"/>
        /// (the previous sample's: stacked tubes keep their own run); NaN when none.
        /// </summary>
        public double HeightAt(double2 p, double2 dir, double hint)
        {
            double best = double.NaN, bestScore = double.PositiveInfinity;
            double cos = math.cos(math.radians(Tunnels.NvdbAngle));
            var u = math.normalizesafe(dir);
            foreach (var (si, d, t) in Segments(p, Tunnels.NvdbMatch))
            {
                var sg = segs[si];
                var v = math.normalizesafe(sg.b - sg.a);
                if (math.lengthsq(u) > 0 && math.abs(math.dot(u, v)) < cos) continue;
                double z = math.lerp(sg.za, sg.zb, t);
                double score = double.IsNaN(hint) || double.IsInfinity(hint) ? d : math.abs(z - hint) + 0.1 * d;
                if (score < bestScore) { bestScore = score; best = z; }
            }
            return best;
        }

        /// <summary>Inside a surveyed tube: a run within <see cref="Tunnels.NvdbMatch"/>, no free run end within <see cref="Tunnels.NvdbInside"/> and no NVDB 69 portal within 30 m.</summary>
        public bool Inside(double2 p)
        {
            if (!Near(p)) return false;
            foreach (var e in freeEnds) if (math.distance(e, p) < Tunnels.NvdbInside) return false;
            foreach (var q in portals) if (math.distance(q, p) < 30) return false;
            return true;
        }
    }
}
