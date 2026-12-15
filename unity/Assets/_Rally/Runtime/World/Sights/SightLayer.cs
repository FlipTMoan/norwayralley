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
    }

    /// <summary>Counts of one tile's (or all tiles') sights, for the log, the review shots and the tests.</summary>
    public sealed class SightStats
    {
        public readonly int[] Drawn = new int[16];
        public int HouseSkips, RoadSkips, Duplicates, Lights, SolidsOnRoad, Vertices, Signs, Shelters, Viewpoints;
        /// <summary>The feet of everything solid placed (E, N, radius m), for <see cref="CountOnRoads"/>.</summary>
        public readonly List<(Utm33 p, float r)> Placed = new List<(Utm33, float)>();
        /// <summary>An independent check: placed solids whose footprint reaches a road's drawn carriageway or shoulder (must be 0).</summary>
        public int CountOnRoads(IRoadQuery roads)
        {
            int n = 0;
            if (roads == null) return 0;
            foreach (var (p, r) in Placed)
                if (roads.Nearest(p, 60, out var hit) && hit.Distance - r < hit.Half + RoadConstants.ShoulderOf(hit.Half) && !hit.Tunnel) n++;
            return n;
        }
        public void Clear() { Placed.Clear(); Array.Clear(Drawn, 0, Drawn.Length); HouseSkips = RoadSkips = Duplicates = Lights = SolidsOnRoad = Vertices = Signs = Shelters = Viewpoints = 0; }
        public void Add(SightStats o)
        {
            for (int i = 0; i < Drawn.Length; i++) Drawn[i] += o.Drawn[i];
            Placed.AddRange(o.Placed);
            HouseSkips += o.HouseSkips; RoadSkips += o.RoadSkips; Duplicates += o.Duplicates; Lights += o.Lights; SolidsOnRoad += o.SolidsOnRoad;
            Vertices += o.Vertices; Signs += o.Signs; Shelters += o.Shelters; Viewpoints += o.Viewpoints;
        }
        public override string ToString()
        {
            var sb = new System.Text.StringBuilder();
            foreach (SightKind k in Enum.GetValues(typeof(SightKind))) if (Drawn[(int)k] > 0) sb.Append(k).Append(' ').Append(Drawn[(int)k]).Append(", ");
            return sb.Append(FormattableString.Invariant($"signs {Signs}, shelters {Shelters}, lights {Lights}, duplicates left out {Duplicates}, by houses {HouseSkips}, by roads {RoadSkips}, solids on roads {SolidsOnRoad}, {Vertices} vertices")).ToString();
        }
    }

    /// <summary>
    /// The OSM sights (tasks/plan_20261214_osm_features.md; bundle group <c>poi</c>, bake/bake_poi.py) of the coarse tiles around the
    /// camera: wind turbines with turning blades, masts, towers and lighthouses to <see cref="TallRadius"/> (they read on the skyline; red
    /// aviation lights after dark), and within <see cref="NearRadius"/> also dams' crest walls, waterfalls (a falling strip and mist), bus
    /// stops (a sign and, where OSM says <c>shelter=yes</c> and none is mapped, a leskur) and brown signs at the road to viewpoints and
    /// attractions. Two meshes a tile (Rally/Sights, Rally/Waterfall), built one tile a frame within the streaming budget. Nothing stands
    /// on a road or its shoulder (<see cref="SightRules.ClearOfRoads"/>), in a house, or twice. No colliders (v1).
    /// </summary>
    public sealed class SightLayer : IDisposable
    {
        public const float TallRadius = 7000f, NearRadius = 1500f, Drop = 600f;

        sealed class Tile
        {
            public GameObject Go;
            public Mesh Solid, Water;
            public Features Features;
            public bool Near;
            public readonly SightStats Stats = new SightStats();
        }

        readonly Transform parent;
        readonly ISightWorld world;
        readonly Material solid, water;
        readonly Dictionary<TileKey, Tile> tiles = new Dictionary<TileKey, Tile>();
        readonly List<TileKey> drop = new List<TileKey>();
        readonly SightMesh mesh = new SightMesh();
        readonly WaterfallMesh falls = new WaterfallMesh();
        readonly List<FootprintBox> houses = new List<FootprintBox>();

        public SightLayer(Transform parent, ISightWorld world)
        {
            this.parent = parent; this.world = world;
            solid = Make("Sights/Sights", "Sights");
            water = Make("Sights/Waterfall", "Waterfalls");
        }

        static Material Make(string path, string name)
        {
            var s = Resources.Load<Shader>(path);
            return s != null && s.isSupported ? new Material(s) { name = name } : null;
        }

        public int TileCount => tiles.Count;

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

        public void Update(Utm33 focus) => Update(focus, true);

        /// <summary>Drops far tiles, then builds the nearest tile that changed (one a frame while the streaming budget lasts; all of them with <paramref name="timed"/> false).</summary>
        public void Update(Utm33 focus, bool timed)
        {
            if (solid == null) return;
            drop.Clear();
            foreach (var kv in tiles) if (kv.Key.RectDistance(focus) > TallRadius + Drop) drop.Add(kv.Key);
            foreach (var k in drop) { Destroy(tiles[k]); tiles.Remove(k); }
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
                    if (tiles.TryGetValue(k, out var t) && t.Features == f && (t.Near || !near)) continue;
                    best = k; bestD = d; bestF = f; bestNear = near;
                }
            if (bestF == null) return false;
            if (!tiles.TryGetValue(best, out var tile)) tiles[best] = tile = new Tile();
            tile.Features = bestF; tile.Near = bestNear;
            tile.Stats.Clear();
            houses.Clear();
            world.Houses(best.Bounds, houses);
            mesh.Clear(); falls.Clear();
            Build(best, bestF.Sights, world, bestNear, houses, mesh, falls, tile.Stats);
            tile.Stats.Vertices = mesh.Vertices + falls.Vertices;
            DestroyMeshes(tile);
            tile.Solid = mesh.Finish($"Sights {best}");
            tile.Water = water != null ? falls.Finish($"Waterfalls {best}") : null;
            if (tile.Solid == null && tile.Water == null) { if (tile.Go != null) RallyObjects.Destroy(tile.Go); tile.Go = null; return true; }
            if (tile.Go == null) { tile.Go = new GameObject($"Sights {best}"); tile.Go.transform.SetParent(parent, false); }
            foreach (Transform ch in tile.Go.transform) RallyObjects.Destroy(ch.gameObject);
            tile.Go.transform.position = FloatingOrigin.ToWorld(best.Origin, 0);
            Part(tile.Go.transform, "solid", tile.Solid, solid, true);
            Part(tile.Go.transform, "waterfalls", tile.Water, water, false);
            RallyLog.Info($"sights: {best}{(bestNear ? "" : " (tall only)")}: {tile.Stats}");
            return true;
        }

        static void Part(Transform parent, string name, Mesh mesh, Material mat, bool shadows)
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
                float h = SightRules.HeightOf(s);
                bool lit = SightRules.AviationLight(s.Kind, h);
                if (!SightRules.ClearOfHouses(houses, p, SightRules.HouseNearM))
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
            foreach (var s in sights)
            {
                switch (s.Kind)
                {
                    case SightKind.Dam: Dam(s); break;
                    case SightKind.Waterfall: Waterfall(s); break;
                    case SightKind.BusStop: BusStop(s); break;
                    case SightKind.Viewpoint: case SightKind.Attraction: SightSign(s); break;
                }
            }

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
                float2 dir;
                if (s.IsLine) { var e = s.Points[s.Points.Count - 1]; dir = math.normalizesafe(new float2((float)(e.E - p.E), (float)(e.N - p.N))); }
                else if (!float.IsNaN(s.Dir)) { float a = math.radians(s.Dir); dir = new float2(math.sin(a), math.cos(a)); }
                else return;
                // The ground along the flow, every 2 m from 6 m above the mapped point to where it stops falling (or 80 m).
                var line = new List<float3>();
                float top = float.NaN, lowest = float.PositiveInfinity;
                int lowAt = 0;
                for (int k = -3; k <= 40; k++)
                {
                    var q = new Utm33(p.E + dir.x * k * 2, p.N + dir.y * k * 2);
                    float g = world.Ground(q);
                    if (k == -3) top = g;
                    line.Add(Local(q, g + 0.35f));
                    if (g < lowest - 0.3f) { lowest = g; lowAt = line.Count - 1; }
                    else if (k > 4 && g > lowest + 1f) break;   // climbing again: the pool is behind
                }
                float drop = top - lowest;
                if (drop < SightRules.MinDrop || lowAt < 3) return;
                line.RemoveRange(lowAt + 1, line.Count - lowAt - 1);
                foreach (var v in line)
                {
                    var u = new Utm33(origin.E + v.x, origin.N + v.z);
                    if (roads != null && !SightRules.ClearOfRoads(roads, u, 0.5f)) return;   // a cascade under a road: the bridge's business
                }
                float3 across = new float3(dir.y, 0, -dir.x);
                w.Strip(line, across, s.IsLine ? 8f : 5f, SightRules.Hash(s.Id));
                w.Mist(line[line.Count - 1], math.clamp(drop * 0.35f, 5f, 16f), SightRules.Hash(s.Id + 1));
                st.Drawn[(int)SightKind.Waterfall]++;
            }

            void BusStop(Sight s)
            {
                var p = s.Points[0];
                if (!bounds.Contains(p) || roads == null || !roads.Nearest(p, SightRules.StopRoadM, out var hit) || hit.Bridge || hit.Tunnel) return;
                var sign = SightRules.Beside(p, hit, SightRules.SignGapM, s.Direction, s.Id);
                if (!SightRules.ClearOfRoads(roads, sign.Pos, SightRules.RoadClearM) || !SightRules.ClearOfHouses(houses, sign.Pos, 0.3f)) { st.RoadSkips++; return; }
                m.Sign(Local(sign.Pos, world.Ground(sign.Pos)), sign.Yaw, 2.1f, 0.45f, 0.45f, SightMesh.SignBlue);
                st.Signs++;
                st.Drawn[(int)SightKind.BusStop]++;
                st.Placed.Add((sign.Pos, 0.05f));
                if (!s.Shelter || s.ShelterMapped) return;
                var shelter = SightRules.Beside(p, hit, SightRules.ShelterGapM, s.Direction, s.Id);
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
                if (!SightRules.ClearOfRoads(roads, along, SightRules.RoadClearM + 0.8f)) along = shelter.Pos;
                m.Shelter(Local(along, world.Ground(along)), shelter.Yaw);
                st.Shelters++;
                st.Placed.Add((along, 0.8f));
            }

            void SightSign(Sight s)
            {
                var p = s.Points[0];
                if (!bounds.Contains(p)) return;
                if (s.Kind == SightKind.Viewpoint) st.Viewpoints++;
                if (roads == null || !roads.Nearest(p, SightRules.SightSignRoadM, out var hit) || hit.Bridge || hit.Tunnel) return;
                var spot = SightRules.Beside(p, hit, SightRules.SignGapM, 0, s.Id);   // on the sight's side of the road
                if (!SightRules.ClearOfRoads(roads, spot.Pos, SightRules.RoadClearM) || !SightRules.ClearOfHouses(houses, spot.Pos, 0.3f)) { st.RoadSkips++; return; }
                m.Sign(Local(spot.Pos, world.Ground(spot.Pos)), spot.Yaw, 1.6f, 0.9f, 0.6f, SightMesh.SightBrown);
                st.Signs++;
                st.Drawn[(int)s.Kind]++;
                st.Placed.Add((spot.Pos, 0.05f));
            }
        }

        static void DestroyMeshes(Tile t)
        {
            if (t.Solid != null) RallyObjects.Destroy(t.Solid);
            if (t.Water != null) RallyObjects.Destroy(t.Water);
            t.Solid = t.Water = null;
        }

        static void Destroy(Tile t)
        {
            DestroyMeshes(t);
            if (t.Go != null) RallyObjects.Destroy(t.Go);
            t.Go = null;
        }

        public void Dispose()
        {
            foreach (var t in tiles.Values) Destroy(t);
            tiles.Clear();
            if (solid != null) RallyObjects.Destroy(solid);
            if (water != null) RallyObjects.Destroy(water);
        }
    }

    /// <summary><see cref="ISightWorld"/> over the game's world.</summary>
    public sealed class TileSightWorld : ISightWorld, IDisposable
    {
        readonly TileWorld world;
        readonly TileVergeWorld verge;
        public TileSightWorld(TileWorld world, SignLayer signs, LightLayer lights) { this.world = world; verge = new TileVergeWorld(world, signs, lights); }
        public Features FeaturesAt(Utm33 p) => world.FeaturesAt(p);
        public float Ground(Utm33 p) => verge.Ground(p);
        public IRoadQuery Roads => world.Roads;
        public void Houses(Bounds25833 bounds, List<FootprintBox> output) => verge.Houses(bounds, output);
        public void Dispose() => verge.Dispose();
    }
}
