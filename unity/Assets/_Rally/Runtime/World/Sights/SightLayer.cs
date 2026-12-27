using System;
using System.Collections.Generic;
using Rally.Core;
using Rally.Geo;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;

namespace Rally.World
{
    /// <summary>What <see cref="SightLayer"/> reads from the world.</summary>
    public interface ISightWorld
    {
        /// <summary>The map features of the coarse tile under a point (null until its overlay is in); <see cref="Features.Sights"/> from the bundle.</summary>
        Features FeaturesAt(Utm33 p);
        /// <summary>The drawn (carved) ground, m a.s.l.</summary>
        float Ground(Utm33 p);
        IRoadQuery Roads { get; }
        /// <summary>House outline boxes in <paramref name="bounds"/>.</summary>
        void Houses(Bounds25833 bounds, List<FootprintBox> output);
        /// <summary>The feet (E, N) of the placed NVDB sign posts in <paramref name="bounds"/> that carry a 512 "Holdeplass for buss" plate.</summary>
        void BusStopSigns(Bounds25833 bounds, List<double2> output);
    }

    /// <summary>Counts of one tile's (or all tiles') sights, for the log, the review shots and the tests.</summary>
    public sealed class SightStats
    {
        public readonly int[] Drawn = new int[16];
        public int HouseSkips, RoadSkips, Duplicates, Lights, SolidsOnRoad, Vertices, Signs, Shelters, Viewpoints;
        /// <summary>Bus stops: nodes folded into another node's stop (<see cref="SightRules.StopMergeM"/>), signs left to an NVDB 512 post.</summary>
        public int StopsMerged, ByNvdbSign;
        /// <summary>Every sign drawn (foot, EPSG:25833; bus: a bus-stop sign, else a brown sight sign), for the near-duplicate survey.</summary>
        public readonly List<(Utm33 p, bool bus)> SignSpots = new List<(Utm33, bool)>();
        /// <summary>The feet of everything solid placed (E, N, radius m), for <see cref="CountOnRoads"/>.</summary>
        public readonly List<(Utm33 p, float r)> Placed = new List<(Utm33, float)>();
        /// <summary>The collision shapes of the roadside solids within reach of the car (bus-stop and sight signs: capsules on their
        /// foot, tile-local; shelters: boxes, centre tile-local, yaw, size), for <see cref="SightLayer"/>'s pooled colliders.</summary>
        public readonly List<SightSolid> Solids = new List<SightSolid>();
        /// <summary>An independent check: placed solids whose footprint reaches a road's drawn carriageway or shoulder (must be 0).</summary>
        public int CountOnRoads(IRoadQuery roads)
        {
            int n = 0;
            if (roads == null) return 0;
            foreach (var (p, r) in Placed)
                if (roads.Nearest(p, 60, out var hit) && hit.Distance - r < hit.Half + RoadConstants.ShoulderOf(hit.Half) && !hit.Tunnel) n++;
            return n;
        }
        public void Clear() { Placed.Clear(); Solids.Clear(); SignSpots.Clear(); Array.Clear(Drawn, 0, Drawn.Length); HouseSkips = RoadSkips = Duplicates = Lights = SolidsOnRoad = Vertices = Signs = Shelters = Viewpoints = StopsMerged = ByNvdbSign = 0; }
        public void Add(SightStats o)
        {
            for (int i = 0; i < Drawn.Length; i++) Drawn[i] += o.Drawn[i];
            Placed.AddRange(o.Placed);
            Solids.AddRange(o.Solids);
            SignSpots.AddRange(o.SignSpots);
            StopsMerged += o.StopsMerged; ByNvdbSign += o.ByNvdbSign;
            HouseSkips += o.HouseSkips; RoadSkips += o.RoadSkips; Duplicates += o.Duplicates; Lights += o.Lights; SolidsOnRoad += o.SolidsOnRoad;
            Vertices += o.Vertices; Signs += o.Signs; Shelters += o.Shelters; Viewpoints += o.Viewpoints;
        }
        public override string ToString()
        {
            var sb = new System.Text.StringBuilder();
            foreach (SightKind k in Enum.GetValues(typeof(SightKind))) if (Drawn[(int)k] > 0) sb.Append(k).Append(' ').Append(Drawn[(int)k]).Append(", ");
            return sb.Append(FormattableString.Invariant($"signs {Signs}, shelters {Shelters}, bus stops merged {StopsMerged}, left to NVDB 512 {ByNvdbSign}, lights {Lights}, duplicates left out {Duplicates}, by houses {HouseSkips}, by roads {RoadSkips}, solids on roads {SolidsOnRoad}, {Vertices} vertices")).ToString();
        }
    }

    /// <summary>One collision shape of a sight (tile-local): a capsule standing on <see cref="Pos"/> (Size.x radius, Size.y height) or a box centred there.</summary>
    public struct SightSolid
    {
        public PropShape Shape;
        public float3 Pos, Size;
        public float Yaw;
    }

    /// <summary>
    /// The OSM sights (tasks/plan_20261214_osm_features.md; bundle group <c>poi</c>, bake/bake_poi.py) of the coarse tiles around the
    /// camera: wind turbines with turning blades, masts, towers and lighthouses to <see cref="TallRadius"/> (they read on the skyline; red
    /// aviation lights after dark), and within <see cref="NearRadius"/> also dams' crest walls, waterfalls (a strip of white water along the stream and mist), bus
    /// stops (a sign and, where OSM says <c>shelter=yes</c> and none is mapped, a leskur) and brown signs at the road to viewpoints and
    /// attractions. Two meshes a tile (Rally/Sights, Rally/Waterfall), built one tile a frame within the streaming budget. Nothing stands
    /// on a road or its shoulder (<see cref="SightRules.ClearOfRoads"/>), in a house, or twice. Red aviation lights also get a glow sprite
    /// (Rally/SightGlow, a third mesh) that reads at several km after dark. Signs and shelters within <see cref="ColliderRadius"/> of the
    /// car get pooled colliders (layer Props, as the other roadside solids: <see cref="PropColliderPool"/>).
    /// </summary>
    public sealed class SightLayer : IDisposable
    {
        public const float TallRadius = 7000f, NearRadius = 1500f, Drop = 600f, ColliderRadius = 35f;

        sealed class Tile
        {
            public GameObject Go;
            public Mesh Solid, Water, Glow;
            public readonly List<int> Handles = new List<int>();
            public Features Features;
            public bool Near;
            /// <summary>Build again: the NVDB sign posts around it landed (<see cref="Invalidate"/>).</summary>
            public bool Dirty;
            public readonly SightStats Stats = new SightStats();
        }

        readonly Transform parent;
        readonly ISightWorld world;
        readonly Material solid, water, glow;
        readonly PropColliderPool colliders;
        readonly List<(float d2, Tile t, SightSolid s, float3 w)> nearSolids = new List<(float, Tile, SightSolid, float3)>();
        float nextColliderUpdate;
        bool warnedFull;
        readonly Dictionary<TileKey, Tile> tiles = new Dictionary<TileKey, Tile>();
        readonly List<TileKey> drop = new List<TileKey>();
        readonly SightMesh mesh = new SightMesh();
        readonly WaterfallMesh falls = new WaterfallMesh();
        readonly List<FootprintBox> houses = new List<FootprintBox>();

        public SightLayer(Transform parent, ISightWorld world, PropColliderPool colliders = null)
        {
            this.parent = parent; this.world = world; this.colliders = colliders;
            solid = Make("Sights/Sights", "Sights");
            water = Make("Sights/Waterfall", "Waterfalls");
            glow = Make("Sights/SightGlow", "Sight glow");
        }

        static Material Make(string path, string name)
        {
            var s = Resources.Load<Shader>(path);
            return s != null && s.isSupported ? new Material(s) { name = name } : null;
        }

        public int TileCount => tiles.Count;

        /// <summary>The tall sights at <paramref name="p"/> are drawn here, on their tile (<see cref="WindParks"/> leaves them out).</summary>
        public bool Has(Utm33 p) => tiles.ContainsKey(TileKey.At(TileKind.Coarse, p));
        internal Material Solid => solid;
        internal Material Glow => glow;

        /// <summary>The sums over the tiles drawn now.</summary>
        public SightStats Totals()
        {
            var t = new SightStats();
            foreach (var x in tiles.Values) t.Add(x.Stats);
            return t;
        }

        /// <summary>The viewpoints of the loaded tiles within <paramref name="radius"/> m of <paramref name="p"/> (data for postcards and stamps later).</summary>
        public void ViewpointsNear(Utm33 p, double radius, List<Sight> output)
        {
            foreach (var t in tiles.Values)
            {
                if (t.Features?.Sights == null) continue;
                foreach (var s in t.Features.Sights)
                    if (s.Kind == SightKind.Viewpoint && math.distance(new double2(s.Points[0].E, s.Points[0].N), new double2(p.E, p.N)) <= radius) output.Add(s);
            }
        }

        /// <summary>
        /// The NVDB sign posts in <paramref name="b"/> changed (a tile's signs were placed): the near tiles touching it build again, so a bus stop
        /// whose NVDB 512 sign came after the sights drops its own sign (<see cref="SightRules.NvdbStopSignM"/>).
        /// </summary>
        public void Invalidate(Bounds25833 b)
        {
            double g = SightRules.NvdbStopSignM + SightRules.StopRoadM;
            foreach (var kv in tiles)
            {
                if (!kv.Value.Near) continue;
                var tb = kv.Key.Bounds;
                if (tb.MinE > b.MaxE + g || tb.MaxE < b.MinE - g || tb.MinN > b.MaxN + g || tb.MaxN < b.MinN - g) continue;
                kv.Value.Dirty = true;
            }
        }

        /// <summary>The ground changed inside <paramref name="b"/> (TileWorld.GroundChanged: 1 m ground came in or went): the near tiles with a waterfall there build again, as
        /// where a fall begins and ends, and whether there is one at all, is read from the ground.</summary>
        public void GroundChanged(Bounds25833 b)
        {
            foreach (var t in tiles.Values)
            {
                if (!t.Near || t.Dirty || t.Features?.Sights == null) continue;
                foreach (var s in t.Features.Sights)
                    if (s.Kind == SightKind.Waterfall && b.Contains(s.Points[0])) { t.Dirty = true; break; }
            }
        }

        public void Update(Utm33 focus) => Update(focus, true);

        /// <summary>Drops far tiles, then builds the nearest tile that changed (one a frame while the streaming budget lasts; all of them with <paramref name="timed"/> false).</summary>
        public void Update(Utm33 focus, bool timed)
        {
            if (solid == null) return;
            drop.Clear();
            foreach (var kv in tiles) if (kv.Key.RectDistance(focus) > TallRadius + Drop) drop.Add(kv.Key);
            foreach (var k in drop) { Release(tiles[k]); Destroy(tiles[k]); tiles.Remove(k); }
            long t0 = FrameProbe.Start();
            while (!timed || WorkBudget.Left)
            {
                if (!BuildNext(focus)) break;
                if (timed) break;
            }
            FrameProbe.Stop(".sights.build", t0);
        }

        bool BuildNext(Utm33 focus)
        {
            var c = TileKey.At(TileKind.Coarse, focus);
            int r = (int)math.ceil(TallRadius / TileScheduler.CoarseSize);
            TileKey best = default; double bestD = double.PositiveInfinity; Features bestF = null; bool bestNear = false;
            for (int dj = -r; dj <= r; dj++)
                for (int di = -r; di <= r; di++)
                {
                    var k = new TileKey(TileKind.Coarse, c.I + di, c.J + dj);
                    double d = k.RectDistance(focus);
                    if (d > TallRadius || d >= bestD) continue;
                    var f = world.FeaturesAt(k.Origin + new double2(k.SizeM / 2, k.SizeM / 2));
                    if (f == null || f.Sights == null) continue;
                    bool near = d <= NearRadius;
                    if (tiles.TryGetValue(k, out var t) && t.Features == f && (t.Near || !near) && !t.Dirty) continue;
                    best = k; bestD = d; bestF = f; bestNear = near;
                }
            if (bestF == null) return false;
            if (!tiles.TryGetValue(best, out var tile)) tiles[best] = tile = new Tile();
            tile.Features = bestF; tile.Near = bestNear; tile.Dirty = false;
            tile.Stats.Clear();
            houses.Clear();
            world.Houses(best.Bounds, houses);
            mesh.Clear(); falls.Clear();
            Build(best, bestF.Sights, world, bestNear, houses, mesh, falls, tile.Stats);
            tile.Stats.Vertices = mesh.Vertices + falls.Vertices;
            DestroyMeshes(tile);
            tile.Solid = mesh.Finish($"Sights {best}");
            tile.Water = water != null ? falls.Finish($"Waterfalls {best}") : null;
            tile.Glow = glow != null ? mesh.FinishGlow($"Sight glow {best}") : null;
            nextColliderUpdate = 0;   // the next UpdateColliders places this tile's
            if (tile.Solid == null && tile.Water == null) { if (tile.Go != null) RallyObjects.Destroy(tile.Go); tile.Go = null; return true; }
            if (tile.Go == null) { tile.Go = new GameObject($"Sights {best}"); tile.Go.transform.SetParent(parent, false); }
            foreach (Transform ch in tile.Go.transform) RallyObjects.Destroy(ch.gameObject);
            tile.Go.transform.position = FloatingOrigin.ToWorld(best.Origin, 0);
            Part(tile.Go.transform, "solid", tile.Solid, solid, true);
            Part(tile.Go.transform, "waterfalls", tile.Water, water, false);
            Part(tile.Go.transform, "glow", tile.Glow, glow, false);
            RallyLog.Info($"sights: {best}{(bestNear ? "" : " (tall only)")}: {tile.Stats}");
            return true;
        }

        internal static void Part(Transform parent, string name, Mesh mesh, Material mat, bool shadows)
        {
            if (mesh == null || mat == null) return;
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = shadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
            r.receiveShadows = shadows;
            r.lightProbeUsage = LightProbeUsage.Off;
            r.reflectionProbeUsage = ReflectionProbeUsage.Off;
        }

        /// <summary>Prevailing wind for the turbines' rotor planes (they face south-west, Norway's prevailing wind, in a farm all alike).</summary>
        public const float WindYaw = 225f * math.PI / 180f;

        /// <summary>
        /// One tile's sights into <paramref name="m"/> / <paramref name="w"/> (tile-local xz, absolute heights). Public for the tests and
        /// the review shots: everything it decides is counted in <paramref name="st"/>.
        /// </summary>
        public static void Build(TileKey key, List<Sight> sights, ISightWorld world, bool near, List<FootprintBox> houses, SightMesh m, WaterfallMesh w, SightStats st)
        {
            var origin = key.Origin;
            var bounds = key.Bounds;
            float3 Local(Utm33 p, float y) => new float3((float)(p.E - origin.E), y, (float)(p.N - origin.N));
            static double Dist(Utm33 a, Utm33 b) => math.distance(new double2(a.E, a.N), new double2(b.E, b.N));
            var roads = world.Roads;
            // Tall things: one of each near-duplicate group.
            var keep = SightRules.Deduplicate(sights);
            int tall = 0;
            foreach (var s in sights) if (SightRules.IsTall(s.Kind)) tall++;
            st.Duplicates += tall - keep.Count;
            foreach (int i in keep)
            {
                var s = sights[i];
                var p = s.Points[0];
                if (!bounds.Contains(p)) continue;
                if (Landmarks.For('w', s.Id) != null) { st.HouseSkips++; continue; }   // drawn as itself (Munks tårn stood with a mast through its roof, 2026-12-27)
                float h = SightRules.HeightOf(s);
                bool lit = SightRules.AviationLight(s.Kind, h);
                if (!SightRules.ClearOfHouses(houses, p, SightRules.HouseNearM, h * SightRules.HouseDrawsShare))
                {
                    st.HouseSkips++;   // the houses draw it (a mapped tower or lighthouse building)
                    if (lit) { m.Box(Local(p, world.Ground(p) + h), 0.3f, 0.3f, 0.6f, 0, SightMesh.AviationRed); st.Lights++; }
                    continue;
                }
                float r = s.Kind == SightKind.Turbine ? 3f : 2f;
                if (roads != null && !SightRules.ClearOfRoads(roads, p, r)) { st.RoadSkips++; continue; }
                float g = world.Ground(p);
                var foot = Local(p, g);
                switch (s.Kind)
                {
                    case SightKind.Turbine: m.Turbine(foot, h, SightRules.RotorOf(s, h), WindYaw, SightRules.Hash(s.Id) * 6.2832f); break;
                    case SightKind.Mast: m.Mast(foot, h, lit); break;
                    case SightKind.Tower: m.Tower(foot, h, s.TowerType == "communication" || s.TowerType == null && h >= 60f, lit); break;
                    case SightKind.Lighthouse: m.Lighthouse(foot, h); break;
                }
                if (lit) st.Lights++;
                st.Drawn[(int)s.Kind]++;
                st.Placed.Add((p, s.Kind == SightKind.Turbine ? 2.5f : 1.5f));
            }
            if (!near) return;
            var stops = new List<Sight>();
            foreach (var s in sights)
            {
                switch (s.Kind)
                {
                    case SightKind.Dam: Dam(s); break;
                    case SightKind.Waterfall: Waterfall(s); break;
                    case SightKind.BusStop: stops.Add(s); break;
                    case SightKind.Viewpoint: case SightKind.Attraction: SightSign(s); break;
                }
            }
            if (stops.Count > 0 && roads != null) BusStops(stops);

            void Dam(Sight s)
            {
                bool any = false;
                for (int i = 1; i < s.Points.Count; i++)
                {
                    Utm33 a = s.Points[i - 1], b = s.Points[i];
                    if (!SightRules.Segment(bounds, a, b)) continue;
                    var mid = new Utm33((a.E + b.E) / 2, (a.N + b.N) / 2);
                    // A road on the crest (common) or across: that piece stays open (no solids on roads).
                    if (roads != null && (!SightRules.ClearOfRoads(roads, a, 1.5f) || !SightRules.ClearOfRoads(roads, b, 1.5f) || !SightRules.ClearOfRoads(roads, mid, 1.5f))) { st.RoadSkips++; continue; }
                    m.DamWall(Local(a, world.Ground(a)), Local(b, world.Ground(b)), 2.5f, 1.4f, 3f);
                    st.Placed.Add((mid, 1.25f));
                    any = true;
                }
                if (any) st.Drawn[(int)SightKind.Dam]++;
            }

            void Waterfall(Sight s)
            {
                var p = s.Points[0];
                if (!bounds.Contains(p)) return;
                if (NatureSites.FallAt(p) != null) return;   // a named fall: World/Nature draws it
                var line = SightRules.FallLine(s, world.FeaturesAt(p)?.Waterways, q => world.Ground(q), out float width);
                if (line == null) return;   // no real drop here
                foreach (var u in line)
                    if (roads != null && !SightRules.ClearOfRoads(roads, u, 0.5f)) return;   // a cascade under a road: the bridge's business
                var pts = new List<float3>(line.Count);
                foreach (var u in line) pts.Add(Local(u, world.Ground(u)));
                float drop = pts[0].y - pts[pts.Count - 1].y;
                w.Strip(pts, width * 0.6f, width * 1.3f, SightRules.Hash(s.Id), q => world.Ground(new Utm33(origin.E + q.x, origin.N + q.y)));
                w.Mist(pts[pts.Count - 1], math.clamp(drop * 0.35f, 4f, 14f), SightRules.Hash(s.Id + 1));
                st.Drawn[(int)SightKind.Waterfall]++;
            }

            // Bus stops: one sign a stop side. Each node's road and side first (all nodes of the list, also those across the tile's border, so
            // both tiles group alike), then nodes on one side within StopMergeM are one stop, drawn by the tile holding its lead node.
            void BusStops(List<Sight> all)
            {
                var hits = new List<(Sight s, RoadHit hit, int side)>();
                foreach (var s in all)
                    if (roads.Nearest(s.Points[0], SightRules.StopRoadM, out var hit) && !hit.Bridge && !hit.Tunnel)
                        hits.Add((s, hit, SightRules.SideOf(s.Points[0], hit, s.Direction)));
                // An untagged stop on the road's line: the side opposite a stop mapped beside the road close by (one stop each direction).
                for (int i = 0; i < hits.Count; i++)
                {
                    if (hits[i].side != 0) continue;
                    int side = 0; double best = SightRules.StopPairM;
                    for (int j = 0; j < hits.Count; j++)
                    {
                        if (j == i || hits[j].side == 0 || hits[j].s.Direction != 0) continue;
                        double d = Dist(hits[i].s.Points[0], hits[j].s.Points[0]);
                        if (d >= best) continue;
                        // On the same road: j's side read against i's road.
                        double lat = SightRules.Lateral(new double2(hits[j].s.Points[0].E, hits[j].s.Points[0].N), hits[i].hit);
                        if (lat == 0) continue;
                        best = d; side = lat > 0 ? -1 : 1;
                    }
                    hits[i] = (hits[i].s, hits[i].hit, side != 0 ? side : SightRules.HashSide(hits[i].s.Id));
                }
                // Groups: same side (the signs face the same way), nodes closer than StopMergeM (single link).
                var group = new int[hits.Count];
                for (int i = 0; i < group.Length; i++) group[i] = i;
                int Root(int i) { while (group[i] != i) i = group[i] = group[group[i]]; return i; }
                var spots = new SightRules.Spot[hits.Count];
                for (int i = 0; i < hits.Count; i++) spots[i] = SightRules.At(hits[i].hit, SightRules.SignGapM, hits[i].side);
                for (int i = 0; i < hits.Count; i++)
                    for (int j = i + 1; j < hits.Count; j++)
                    {
                        if (Dist(hits[i].s.Points[0], hits[j].s.Points[0]) >= SightRules.StopMergeM) continue;
                        if (math.cos(spots[i].Yaw - spots[j].Yaw) <= 0) continue;   // facing each other: the two sides of the road
                        int a = Root(i), b = Root(j);
                        if (a != b) group[math.max(a, b)] = math.min(a, b);
                    }
                // The lead node of each group: one with shelter=yes (the shelter follows it), else the lowest id.
                var lead = new Dictionary<int, int>();
                for (int i = 0; i < hits.Count; i++)
                {
                    int r = Root(i);
                    if (!lead.TryGetValue(r, out int l)) { lead[r] = i; continue; }
                    var a = hits[i].s; var b = hits[l].s;
                    if ((a.Shelter && !b.Shelter) || (a.Shelter == b.Shelter && a.Id < b.Id)) lead[r] = i;
                }
                var nvdb = new List<double2>();
                double g = SightRules.NvdbStopSignM + 10;
                world.BusStopSigns(new Bounds25833(bounds.MinE - g, bounds.MinN - g, bounds.MaxE + g, bounds.MaxN + g), nvdb);
                foreach (var kv in lead)
                {
                    int li = kv.Value;
                    var (s, hit, side) = hits[li];
                    bool mapped = false;
                    for (int i = 0; i < hits.Count; i++)
                        if (Root(i) == kv.Key) { mapped |= hits[i].s.ShelterMapped; if (i != li && bounds.Contains(s.Points[0])) st.StopsMerged++; }
                    if (!bounds.Contains(s.Points[0])) continue;   // the neighbour tile draws it
                    BusStop(s, hit, side, spots[li], s.Shelter && !mapped, nvdb);
                }
            }

            void BusStop(Sight s, RoadHit hit, int side, SightRules.Spot sign, bool shelterToo, List<double2> nvdb)
            {
                // The stop's NVDB 512 sign within NvdbStopSignM on this side: that is its sign (the sign layer draws it).
                bool nvdbSign = false;
                var sp = new double2(sign.Pos.E, sign.Pos.N);
                foreach (var q in nvdb)
                    if (math.distance(q, sp) < SightRules.NvdbStopSignM && SightRules.Lateral(q, hit) * side > 0) { nvdbSign = true; break; }
                if (nvdbSign) st.ByNvdbSign++;
                else
                {
                    if (!SightRules.ClearOfRoads(roads, sign.Pos, SightRules.RoadClearM) || !SightRules.ClearOfHouses(houses, sign.Pos, 0.3f)) { st.RoadSkips++; return; }
                    var signFoot = Local(sign.Pos, world.Ground(sign.Pos));
                    m.Sign(signFoot, sign.Yaw, 2.1f, 0.45f, 0.45f, SightMesh.SignBlue);
                    st.Solids.Add(new SightSolid { Shape = PropShape.Capsule, Pos = signFoot - new float3(0, 0.2f, 0), Size = new float3(0.06f, 2.8f, 0) });
                    st.Signs++;
                    st.Placed.Add((sign.Pos, 0.05f));
                    st.SignSpots.Add((sign.Pos, true));
                }
                st.Drawn[(int)SightKind.BusStop]++;
                if (!shelterToo) return;
                var shelter = SightRules.At(hit, SightRules.ShelterGapM, side);
                // The shelter is 3.6 m long: its ends (and its back) clear of every road too, and of houses.
                var t = math.normalize(hit.Tangent);
                bool clear = true;
                foreach (var off in new[] { 0.0, 1.9, -1.9 })
                {
                    var q = new Utm33(shelter.Pos.E + t.x * off, shelter.Pos.N + t.y * off);
                    clear &= SightRules.ClearOfRoads(roads, q, SightRules.RoadClearM + 0.8f) && SightRules.ClearOfHouses(houses, q, 0.5f);
                }
                if (!clear) { st.RoadSkips++; return; }
                var along = new Utm33(shelter.Pos.E + t.x * 2.6, shelter.Pos.N + t.y * 2.6);   // beside the sign, not on it
                foreach (var off in new[] { 0.0, 1.9, -1.9 })   // all of it (its collider too) clear of the roads, else in the checked spot
                    if (!SightRules.ClearOfRoads(roads, new Utm33(along.E + t.x * off, along.N + t.y * off), SightRules.RoadClearM + 0.8f)) { along = shelter.Pos; break; }
                var foot = Local(along, world.Ground(along));
                m.Shelter(foot, shelter.Yaw);
                // The box: from the glass back (0.75 m behind the foot) to under the roof's front, 2.3 m high; the roof's lip stays open.
                var f = new float3(math.sin(shelter.Yaw), 0, math.cos(shelter.Yaw));
                st.Solids.Add(new SightSolid { Shape = PropShape.Box, Pos = foot - f * 0.2f + new float3(0, 1.1f, 0), Size = new float3(3.7f, 2.6f, 1.1f), Yaw = shelter.Yaw });
                st.Shelters++;
                st.Placed.Add((along, 0.8f));
                st.Placed.Add((new Utm33(along.E + t.x * 1.6, along.N + t.y * 1.6), 0.6f));
                st.Placed.Add((new Utm33(along.E - t.x * 1.6, along.N - t.y * 1.6), 0.6f));
            }

            void SightSign(Sight s)
            {
                var p = s.Points[0];
                if (!bounds.Contains(p)) return;
                if (s.Kind == SightKind.Viewpoint) st.Viewpoints++;
                if (roads == null || !roads.Nearest(p, SightRules.SightSignRoadM, out var hit) || hit.Bridge || hit.Tunnel) return;
                var spot = SightRules.Beside(p, hit, SightRules.SignGapM, 0, s.Id);   // on the sight's side of the road
                if (!SightRules.ClearOfRoads(roads, spot.Pos, SightRules.RoadClearM) || !SightRules.ClearOfHouses(houses, spot.Pos, 0.3f)) { st.RoadSkips++; return; }
                var spotFoot = Local(spot.Pos, world.Ground(spot.Pos));
                m.Sign(spotFoot, spot.Yaw, 1.6f, 0.9f, 0.6f, SightMesh.SightBrown);
                st.Solids.Add(new SightSolid { Shape = PropShape.Capsule, Pos = spotFoot - new float3(0, 0.2f, 0), Size = new float3(0.06f, 2.4f, 0) });
                st.Signs++;
                st.Drawn[(int)s.Kind]++;
                st.Placed.Add((spot.Pos, 0.05f));
                st.SignSpots.Add((spot.Pos, false));
            }
        }

        static void DestroyMeshes(Tile t)
        {
            if (t.Solid != null) RallyObjects.Destroy(t.Solid);
            if (t.Water != null) RallyObjects.Destroy(t.Water);
            if (t.Glow != null) RallyObjects.Destroy(t.Glow);
            t.Solid = t.Water = t.Glow = null;
        }

        static void Destroy(Tile t)
        {
            DestroyMeshes(t);
            if (t.Go != null) RallyObjects.Destroy(t.Go);
            t.Go = null;
        }

        void Release(Tile t)
        {
            if (colliders != null) foreach (var h in t.Handles) colliders.Release(h);
            t.Handles.Clear();
        }

        /// <summary>
        /// Signs and shelters within <see cref="ColliderRadius"/> of the car get pooled colliders, nearest first (every 0.2 s, as the
        /// sign layer's posts); when the pool runs out the far ones go without, and the log says so once.
        /// </summary>
        public void UpdateColliders(float3 carWorld)
        {
            if (colliders == null || Time.realtimeSinceStartup < nextColliderUpdate) return;
            nextColliderUpdate = Time.realtimeSinceStartup + 0.2f;
            nearSolids.Clear();
            foreach (var kv in tiles)
            {
                var t = kv.Value;
                Release(t);
                var origin = (float3)FloatingOrigin.ToWorld(kv.Key.Origin, 0);
                foreach (var s in t.Stats.Solids)
                {
                    var w = origin + s.Pos;
                    float d2 = math.distancesq(w.xz, carWorld.xz);
                    if (d2 <= ColliderRadius * ColliderRadius) nearSolids.Add((d2, t, s, w));
                }
            }
            nearSolids.Sort((a, b) => a.d2.CompareTo(b.d2));
            foreach (var (d2, t, s, w) in nearSolids)
            {
                int h = colliders.Acquire(s.Shape, w, quaternion.RotateY(s.Yaw), s.Size);
                if (h == 0)
                {
                    if (!warnedFull) { warnedFull = true; RallyLog.Warn($"sights: collider pool full, solids beyond {math.sqrt(d2):0} m have no collision (nearest first)"); }
                    break;
                }
                t.Handles.Add(h);
            }
        }

        public void Dispose()
        {
            foreach (var t in tiles.Values) { Release(t); Destroy(t); }
            tiles.Clear();
            if (solid != null) RallyObjects.Destroy(solid);
            if (water != null) RallyObjects.Destroy(water);
            if (glow != null) RallyObjects.Destroy(glow);
        }
    }

    /// <summary><see cref="ISightWorld"/> over the game's world.</summary>
    public sealed class TileSightWorld : ISightWorld, IDisposable
    {
        readonly TileWorld world;
        readonly TileVergeWorld verge;
        readonly SignLayer signs;
        public TileSightWorld(TileWorld world, SignLayer signs, LightLayer lights) { this.world = world; this.signs = signs; verge = new TileVergeWorld(world, signs, lights); }
        public void BusStopSigns(Bounds25833 bounds, List<double2> output) => signs?.PostsWithPlate(bounds, "512", output);
        public Features FeaturesAt(Utm33 p) => world.FeaturesAt(p);
        public float Ground(Utm33 p) => verge.Ground(p);
        public IRoadQuery Roads => world.Roads;
        public void Houses(Bounds25833 bounds, List<FootprintBox> output) => verge.Houses(bounds, output);
        public void Dispose() => verge.Dispose();
    }
}
