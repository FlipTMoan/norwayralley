using System;
using System.Collections;
using System.Collections.Generic;
using Rally.Core;
using Rally.Geo;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;

namespace Rally.World
{
    /// <summary>What the farm layer needs of the world.</summary>
    public interface IFarmWorld
    {
        IFarmMap MapOf(TileKey tile);
        /// <summary>Changes when the tile's map does (its features came again).</summary>
        object StampOf(TileKey tile);
        IRoadQuery Roads { get; }
        /// <summary>The carved ground (m a.s.l.).</summary>
        float Ground(double2 p);
    }

    /// <summary>The game's world for the farms.</summary>
    public sealed class TileFarmWorld : IFarmWorld
    {
        readonly TileWorld world;
        public TileFarmWorld(TileWorld world) { this.world = world; }
        public IFarmMap MapOf(TileKey tile) => world.FarmMapOf(tile);
        public object StampOf(TileKey tile) => world.FeaturesAt(tile.Origin + new double2(tile.SizeM / 2, tile.SizeM / 2));
        public IRoadQuery Roads => world.Roads;
        public float Ground(double2 p) => world.CarvedHeightAt(new Utm33(p.x, p.y));
    }

    /// <summary>
    /// The farms near the camera (tasks/plan_20261225_farm_life.md). The coarse tiles within <see cref="PlanM"/> are planned once each
    /// (<see cref="FarmPlanner"/>, in steps of at most <see cref="StepMs"/> a frame); a pasture within <see cref="FenceM"/> gets its fence and gate
    /// (one mesh of posts and rails, one of wires, the scenery's shaders: they follow the drawn ground) and is told to the game, which puts the animals on it.
    /// The worked fields are in FarmLayer.Fields.cs. What stands on a real road's band after all is left out (<see cref="ClearOfRoads"/>).
    /// </summary>
    public sealed partial class FarmLayer : IAnimalNames, IDisposable
    {
        public const float PlanM = 700f, FenceM = 330f, DropM = 60f;
        public const double StepMs = 1.0;

        sealed class Plan { public FarmTile Tile; public object Stamp; public bool Done; }
        sealed class Fenced { public Paddock P; public GameObject Go; public Mesh Bars, Wires; public bool OnRoad; public int RoadVersion; }

        readonly Transform parent;
        readonly IFarmWorld world;
        readonly Material props, wires;
        readonly Dictionary<TileKey, Plan> plans = new Dictionary<TileKey, Plan>();
        readonly Dictionary<long, Fenced> fenced = new Dictionary<long, Fenced>();
        readonly List<TileKey> dropTiles = new List<TileKey>();
        readonly List<long> dropPads = new List<long>();
        readonly FarmPlanner.Work work = new FarmPlanner.Work();
        readonly System.Diagnostics.Stopwatch watch = new System.Diagnostics.Stopwatch();
        IEnumerator job; TileKey jobKey; Plan jobPlan;
        float nextScan;

        /// <summary>A pasture came near and is fenced, or went out of reach.</summary>
        public Action<Paddock> PastureShown;
        public Action<long> PastureGone;
        /// <summary>A tile's farms are known: what else stands there may have to go (boulders).</summary>
        public Action<Bounds25833> Planned;

        public FarmLayer(Transform parent, IFarmWorld world)
        {
            this.parent = parent; this.world = world;
            props = Make("Scenery/Props", "FarmFences"); wires = Make("Scenery/Wire", "FarmWires");
            var fade = new Vector4(FenceM * 0.75f, FenceM, 0, 0);
            props?.SetVector("_Fade", fade); wires?.SetVector("_Fade", fade);
        }

        static Material Make(string path, string name) { var s = Resources.Load<Shader>(path); return s != null && s.isSupported ? new Material(s) { name = name } : null; }

        public IEnumerable<FarmTile> Tiles { get { foreach (var p in plans.Values) if (p.Done) yield return p.Tile; } }
        public int Fences => fenced.Count;

        /// <summary>In a pasture or a worked field near the camera.</summary>
        public bool Farmed(Utm33 at)
        {
            if (!plans.TryGetValue(TileKey.At(TileKind.Coarse, at), out var plan) || !plan.Done) return false;
            var p = new double2(at.E, at.N);
            foreach (var pd in plan.Tile.Paddocks) if (math.distancesq(pd.Centre, p) < 4900.0 && pd.Inside(p) > -1f) return true;
            foreach (var f in plan.Tile.Fields) if (math.distancesq(f.Origin, p) < 40000.0 && f.Inside(p) > -1f) return true;
            return false;
        }

        /// <summary>Whether a point keeps <paramref name="gap"/> m from the edge of every drawn road's shoulder.</summary>
        public static bool ClearOfRoads(IRoadQuery roads, double2 p, float gap)
            => roads == null || !roads.Nearest(new Utm33(p.x, p.y), 30, RoadLayer.Ground, out var hit) || hit.Tunnel || hit.Distance > hit.Half + RoadConstants.ShoulderOf(hit.Half) + gap;

        /// <summary>Once a frame.</summary>
        public void Update(float3 eye) => UpdatePastures(Utm(eye), false);
        /// <summary>Plans and builds everything in reach now (tests, previews).</summary>
        public void BuildAll(float3 eye) { UpdatePastures(Utm(eye), true); }
        static double2 Utm(float3 w) { var u = FloatingOrigin.ToUtm(w); return new double2(u.E, u.N); }

        void UpdatePastures(double2 eye, bool all)
        {
            var at = new Utm33(eye.x, eye.y);
            if (Time.unscaledTime >= nextScan || all)
            {
                nextScan = Time.unscaledTime + 0.5f;
                dropTiles.Clear();
                foreach (var kv in plans) if (kv.Key.RectDistance(at) > PlanM + 300 || kv.Value.Done && !ReferenceEquals(kv.Value.Stamp, world.StampOf(kv.Key))) dropTiles.Add(kv.Key);
                foreach (var k in dropTiles) DropTile(k);
                if (job == null) StartPlan(at);
                Fence(eye);
            }
            long t0 = FrameProbe.Start();
            watch.Restart();
            while (job != null && (all || WorkBudget.Left && watch.Elapsed.TotalMilliseconds < StepMs))
            {
                if (job.MoveNext()) continue;
                jobPlan.Done = true; job = null;
                RallyLog.Info($"farms: {jobKey}: {jobPlan.Tile.Barns} farm buildings, {jobPlan.Tile.Paddocks.Count} pastures, {jobPlan.Tile.Fields.Count} fields");
                Planned?.Invoke(jobKey.Bounds);
                nextScan = 0f;
                if (all) StartPlan(at);
            }
            FrameProbe.Stop(".farms.plan", t0);
            if (all) while (Fence(eye)) { }
        }

        void DropTile(TileKey k)
        {
            if (job != null && jobKey.Equals(k)) job = null;
            foreach (var p in plans[k].Tile.Paddocks) DropFence(p.Id);
            DropFields(plans[k].Tile);
            plans.Remove(k);
        }

        void StartPlan(Utm33 at)
        {
            var c = TileKey.At(TileKind.Coarse, at); double best = PlanM; TileKey key = default; IFarmMap map = null;
            for (int dj = -1; dj <= 1; dj++)
                for (int di = -1; di <= 1; di++)
                {
                    var k = new TileKey(TileKind.Coarse, c.I + di, c.J + dj);
                    double d = k.RectDistance(at);
                    if (d > best || plans.ContainsKey(k)) continue;
                    var m = world.MapOf(k);
                    if (m != null) { best = d; key = k; map = m; }
                }
            if (map == null) return;
            jobKey = key; plans[key] = jobPlan = new Plan { Tile = new FarmTile(), Stamp = world.StampOf(key) };
            job = FarmPlanner.Steps(map, new double2(key.Origin.E, key.Origin.N), work, jobPlan.Tile);
        }

        // ---- fences ---------------------------------------------------------------------------------------------------

        /// <summary>The next pasture in reach without its fence; false: none.</summary>
        bool Fence(double2 eye)
        {
            dropPads.Clear();
            foreach (var kv in fenced) if (math.distance(kv.Value.P.Centre, eye) > FenceM + DropM) dropPads.Add(kv.Key);
            foreach (var id in dropPads) DropFence(id);
            int version = world.Roads != null ? world.Roads.Version : 0;
            foreach (var plan in plans.Values)
            {
                if (!plan.Done) continue;
                foreach (var p in plan.Tile.Paddocks)
                {
                    if (math.distance(p.Centre, eye) > FenceM) continue;
                    if (fenced.TryGetValue(p.Id, out var f))
                    {
                        if (f.RoadVersion == version) continue;
                        // Roads came in or were drawn again: a fence that now stands on one goes, one that was in the way of none comes.
                        f.RoadVersion = version;
                        bool on = !Clear(p);
                        if (on == f.OnRoad) continue;
                        DropFence(p.Id);
                    }
                    fenced[p.Id] = Build(p, version);
                    return true;   // one a scan
                }
            }
            return false;
        }

        bool Clear(Paddock p)
        {
            for (int k = 0; k < 4; k++)
                for (int s = 0; s < 10; s++) if (!ClearOfRoads(world.Roads, math.lerp(p.Corners[k], p.Corners[(k + 1) & 3], s * 0.1), 1.5f)) return false;
            return true;
        }

        void DropFence(long id)
        {
            if (!fenced.TryGetValue(id, out var f)) return;
            fenced.Remove(id);
            if (f.Go != null) { RallyObjects.Destroy(f.Go); PastureGone?.Invoke(id); }
            if (f.Bars != null) RallyObjects.Destroy(f.Bars);
            if (f.Wires != null) RallyObjects.Destroy(f.Wires);
        }

        static readonly List<SceneryMesh.Bar> bars = new List<SceneryMesh.Bar>();
        static readonly List<WireSpan> spans = new List<WireSpan>();

        Fenced Build(Paddock p, int version)
        {
            var f = new Fenced { P = p, RoadVersion = version, OnRoad = !Clear(p) };
            if (f.OnRoad) return f;
            double2 lo = math.min(math.min(p.Corners[0], p.Corners[1]), math.min(p.Corners[2], p.Corners[3])), hi = math.max(math.max(p.Corners[0], p.Corners[1]), math.max(p.Corners[2], p.Corners[3]));
            bars.Clear(); spans.Clear();
            FarmFence.Build(p, lo, bars, spans);
            float minY = float.MaxValue, maxY = float.MinValue;
            for (int k = 0; k < 4; k++) { float g = world.Ground(p.Corners[k]); minY = math.min(minY, g); maxY = math.max(maxY, g); }
            float size = (float)math.cmax(hi - lo);
            f.Bars = SceneryMesh.Props(null, null, null, size, minY - 4f, maxY + 4f, "Pasture fence", false, bars);
            f.Wires = SceneryMesh.Wires(spans, size, minY - 4f, maxY + 4f, 2f, "Pasture wires");
            f.Go = new GameObject($"Pasture {p.Kind}");
            f.Go.transform.SetParent(parent, false);
            f.Go.transform.position = FloatingOrigin.ToWorld(new Utm33(lo.x, lo.y), 0);
            Part(f.Go.transform, "fence", f.Bars, props, true); Part(f.Go.transform, "wires", f.Wires, wires, false);
            PastureShown?.Invoke(p);
            return f;
        }

        static void Part(Transform parent, string name, Mesh mesh, Material mat, bool shadows)
        {
            if (mesh == null || mat == null) return;
            var go = new GameObject(name); go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = mat; r.shadowCastingMode = shadows ? ShadowCastingMode.On : ShadowCastingMode.Off; r.receiveShadows = true;
            r.lightProbeUsage = LightProbeUsage.Off; r.reflectionProbeUsage = ReflectionProbeUsage.Off;
        }

        /// <summary>The fenced pastures shown now (survey, tests).</summary>
        public IEnumerable<Paddock> Shown { get { foreach (var f in fenced.Values) if (!f.OnRoad) yield return f.P; } }

        public void Dispose()
        {
            foreach (var k in new List<TileKey>(plans.Keys)) DropTile(k);
            DisposeFields();
            if (props != null) RallyObjects.Destroy(props);
            if (wires != null) RallyObjects.Destroy(wires);
        }
    }

    /// <summary>
    /// The fence of a pasture and its gate: round wooden posts with two electric wires or a sheep-netting's four for cattle; white tape on slim posts, or two
    /// or three wooden rails (brown or white) for horses. A tubular steel gate in the side towards the barn. Not solid, as the game's other field fences.
    /// </summary>
    public static class FarmFence
    {
        public const float PostStep = 4f, GateM = 3.6f;

        public static void Build(Paddock p, double2 origin, List<SceneryMesh.Bar> bars, List<WireSpan> wires)
        {
            float style = FarmRules.Rand(p.Id, 45);
            bool horses = p.Kind == FarmAnimal.Horses, rails = horses && style < 0.5f, tape = horses && !rails, netting = !horses && style < 0.35f;
            bool white = rails && style < 0.22f;
            float height = horses ? 1.4f : 1.2f, w = rails ? 0.12f : tape ? 0.09f : 0.1f;
            var wood = white ? new Color32(205, 205, 200, 160) : rails ? new Color32(88, 68, 50, 150) : new Color32(92, 78, 62, 150);
            float2 L(double2 q) => (float2)(q - origin);
            void Post(float2 q, float h, float width, Color32 c) => bars.Add(new SceneryMesh.Bar { A = q, B = q, Ha = -0.4f, Hb = h, W = width, C = c });
            void Run(float2 a, float2 b, bool last)
            {
                float len = math.distance(a, b); int n = math.max(1, (int)math.round(len / PostStep));
                for (int k = 0; k < n + (last ? 1 : 0); k++) Post(math.lerp(a, b, k / (float)n), height * (0.96f + 0.06f * FarmRules.Rand(p.Id, 900 + k)), w, wood);
                for (int k = 0; k < n; k++)
                {
                    float2 q = math.lerp(a, b, k / (float)n), r = math.lerp(a, b, (k + 1) / (float)n);
                    if (rails) for (int i = 0; i < 3; i++) bars.Add(new SceneryMesh.Bar { A = q, B = r, Ha = 0.45f + 0.4f * i, Hb = 0.45f + 0.4f * i, W = 0.09f, C = wood });
                    else
                    {
                        int m = netting ? 5 : 2;
                        for (int i = 0; i < m; i++)
                        {
                            float h = netting ? 0.2f + 0.23f * i : tape ? 0.75f + 0.5f * i : 0.6f + 0.45f * i;
                            wires.Add(new WireSpan { A = q, B = r, RootA = q, RootB = r, Ha = h, Hb = h, Sag = tape ? 0.05f : 0.03f, Radius = tape ? 0.02f : 0.003f, Segments = 1, Colour = tape ? new Color32(214, 214, 210, 255) : new Color32(96, 96, 94, 255) });
                        }
                    }
                }
            }
            for (int k = 0; k < 4; k++)
            {
                float2 a = L(p.Corners[k]), b = L(p.Corners[(k + 1) & 3]);
                if (k != p.GateSide) { Run(a, b, false); continue; }
                float len = math.distance(a, b); var u = (b - a) / len;
                float2 g0 = a + u * (len * p.GateAt - GateM * 0.5f), g1 = g0 + u * GateM;
                Run(a, g0, false); Run(g1, b, false);
                // The gate: two stout posts, a frame of steel tubes with three more across.
                var steel = new Color32(142, 148, 150, 60);
                Post(g0, 1.5f, 0.18f, wood); Post(g1, 1.5f, 0.18f, wood);
                float2 i0 = g0 + u * 0.15f, i1 = g1 - u * 0.15f;
                for (int i = 0; i < 5; i++) bars.Add(new SceneryMesh.Bar { A = i0, B = i1, Ha = 0.25f + 0.24f * i, Hb = 0.25f + 0.24f * i, W = 0.045f, C = steel });
                bars.Add(new SceneryMesh.Bar { A = i0, B = i0, Ha = 0.25f, Hb = 1.21f, W = 0.05f, C = steel }); bars.Add(new SceneryMesh.Bar { A = i1, B = i1, Ha = 0.25f, Hb = 1.21f, W = 0.05f, C = steel });
            }
        }
    }
}
