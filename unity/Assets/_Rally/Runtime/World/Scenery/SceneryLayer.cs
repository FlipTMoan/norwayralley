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
    /// <summary>
    /// The near scenery (tasks/plan_20261212_shores.md): shore patches, boulders, reeds and fences in <see cref="CellM"/> m cells
    /// within <see cref="Radius"/> of the camera (<see cref="SceneryBuilder"/>, nearest cell first, one a frame while the streaming
    /// budget lasts, dropped <see cref="Hysteresis"/> m further out), and the power lines of the coarse tiles within
    /// <see cref="PowerRadius"/> (<see cref="PowerLines"/>). A cell waits for its coarse tile's overlay (as the verges);
    /// <see cref="Invalidate"/> rebuilds the cells whose roads, houses or trees changed. Up to four renderers a cell (shore, props,
    /// wires, reeds), none solid: the car drives through reeds and over shore stones' tops (the boulders sit a third in the ground).
    /// </summary>
    public sealed class SceneryLayer : IDisposable
    {
        public const float CellM = 128f, Radius = 300f, Hysteresis = 40f, ShadowRadius = 140f;
        public const float PowerRadius = 2600f, PowerDrop = 3300f, PowerFade = 2400f;
        /// <summary>
        /// Scenery work a frame (ms): a cell or power tile is built in steps (SceneryBuilder.Steps, PowerLines.Steps, a mesh a step)
        /// and the layer stops once this is spent, so no frame carries a whole cell (one Mjøsa shore cell was 11.8 ms, 2026-12-12).
        /// </summary>
        public const double StepMs = 1.5;

        sealed class Cell
        {
            public int2 Key;
            public GameObject Go;
            public readonly Mesh[] Meshes = new Mesh[4];
            public readonly MeshRenderer[] Renderers = new MeshRenderer[4];
            public bool Built, Dirty;
            /// <summary>Cemetery headstones as instance matrices (world, at <see cref="StoneOrigin"/>), drawn by <see cref="DrawStones"/>.</summary>
            public Matrix4x4[] Stones;
            public int StoneCount;
            public Utm33 StoneOrigin;
        }

        sealed class PowerTile
        {
            public GameObject Go;
            public Mesh Props, Wires;
            public Features Features;
            /// <summary>A pole beyond the tile whose water was not known when this was built.</summary>
            public Utm33? Unknown;
        }

        readonly Transform parent;
        readonly ISceneryWorld source;
        readonly Material shore, props, wires, reeds, powerProps, powerWires, stones;
        Mesh stoneMesh;
        readonly List<(double d, Cell c)> stoneOrder = new List<(double, Cell)>();
        /// <summary>The phone budget (NEAR detail): fewer headstones, no shadows under them.</summary>
        public bool PhoneBudget;
        /// <summary>Headstones drawn last frame, and held by the cells (tests, the probe, the survey).</summary>
        public int StonesDrawn { get; private set; }
        public int StonesHeld { get { int n = 0; foreach (var c in cells.Values) n += c.StoneCount; return n; } }
        readonly Dictionary<int2, Cell> cells = new Dictionary<int2, Cell>();
        readonly Dictionary<TileKey, PowerTile> power = new Dictionary<TileKey, PowerTile>();
        readonly SceneryCellData data = new SceneryCellData();
        readonly SceneryBuilder.Scratch scratch = new SceneryBuilder.Scratch(CellM);
        readonly List<int2> drop = new List<int2>();
        readonly List<TileKey> dropTiles = new List<TileKey>();
        readonly List<PowerPole> poles = new List<PowerPole>();
        readonly List<WireSpan> spans = new List<WireSpan>();
        readonly List<CarveSegment> powerRoads = new List<CarveSegment>(), powerStrip = new List<CarveSegment>();
        /// <summary>The roads a power tile's poles keep off are read this far (m) beyond the tile (a span starting in it ends at a pole outside).</summary>
        const double PowerRoadMargin = 100;
        /// <summary>A power tile's spans can end this far (m) outside it: a fjord's width.</summary>
        const float PowerNear = 2048;
        public int Boulders { get; private set; }

        public SceneryLayer(Transform parent, ISceneryWorld source)
        {
            this.parent = parent; this.source = source;
            shore = Make("Scenery/Shore", "Shore");
            props = Make("Scenery/Props", "Props");
            wires = Make("Scenery/Wire", "Wires");
            powerProps = Make("Scenery/Props", "PowerPoles");
            powerWires = Make("Scenery/Wire", "PowerWires");
            var hs = Resources.Load<Material>("Scenery/Headstones");   // a material asset with instancing on: the web build strips the variants of any other (InstancingMaterialTests)
            stones = hs != null && hs.shader.isSupported ? new Material(hs) { name = "Headstones" } : null;
            if (stones != null) { stones.SetVector("_Fade", new Vector4(Radius * 0.7f, Radius, 0, 0)); }
            var fade = new Vector4(Radius * 0.7f, Radius, 0, 0);
            shore?.SetVector("_Fade", fade); props?.SetVector("_Fade", fade); wires?.SetVector("_Fade", fade);
            var far = new Vector4(PowerFade * 0.75f, PowerFade, 0, 0);
            powerProps?.SetVector("_Fade", far); powerWires?.SetVector("_Fade", far);
            // Reeds: the verge cards (Rally/Verge: straw when dormant, gone under snow) with a longer herb fade.
            var verge = Resources.Load<Shader>("Verge/Verge");
            var atlas = Resources.Load<Texture2D>("Verge/VergeAtlas");
            if (verge != null)
            {
                reeds = new Material(verge) { name = "Reeds" };
                if (atlas != null) reeds.SetTexture("_BaseMap", atlas);
                reeds.SetVector("_Fade", new Vector4(Radius * 0.5f, Radius * 0.85f, Radius, Radius));
            }
        }

        static Material Make(string path, string name)
        {
            var s = Resources.Load<Shader>(path);
            return s != null && s.isSupported ? new Material(s) { name = name } : null;
        }

        public int CellCount => cells.Count;
        public int PowerTiles => power.Count;

        static int2 KeyAt(Utm33 p) => new int2((int)math.floor(p.E / CellM), (int)math.floor(p.N / CellM));
        static Utm33 Origin(int2 k) => new Utm33(k.x * (double)CellM, k.y * (double)CellM);

        static double Distance(int2 k, Utm33 p)
        {
            double x0 = k.x * (double)CellM, y0 = k.y * (double)CellM;
            double dx = math.max(0, math.max(x0 - p.E, p.E - (x0 + CellM))), dy = math.max(0, math.max(y0 - p.N, p.N - (y0 + CellM)));
            return math.sqrt(dx * dx + dy * dy);
        }

        /// <summary>Boulders and the like, not the power lines: trees came or went (a block of the dense wood near the car, every second or so).</summary>
        public void InvalidateCells(Bounds25833 bounds)
        {
            foreach (var c in cells.Values)
            {
                double x0 = c.Key.x * (double)CellM, y0 = c.Key.y * (double)CellM;
                if (x0 >= bounds.MaxE || x0 + CellM <= bounds.MinE || y0 >= bounds.MaxN || y0 + CellM <= bounds.MinN) continue;
                c.Dirty |= c.Built || c == building;   // a change during its build: built again afterwards
            }
        }

        /// <summary>Rebuild the cells reaching into <paramref name="bounds"/> (their roads, houses or trees changed).</summary>
        public void Invalidate(Bounds25833 bounds)
        {
            InvalidateCells(bounds);
            // Power tiles too: their poles keep off the roads (PowerLines.OffRoads), so new roads place them again.
            foreach (var kv in power)
            {
                var o = kv.Key.Origin; double sz = kv.Key.SizeM;
                if (o.E >= bounds.MaxE || o.E + sz <= bounds.MinE || o.N >= bounds.MaxN || o.N + sz <= bounds.MinN) continue;
                kv.Value.Features = null;
            }
        }

        // The one build in progress: a cell (building) or a power tile (powerKey), as steps.
        Cell building;
        IEnumerator job;
        bool jobIsPower;
        TileKey powerKey;
        readonly System.Diagnostics.Stopwatch watch = new System.Diagnostics.Stopwatch();
        /// <summary>The longest single step seen (ms, tests and the probe).</summary>
        public double LongestStepMs { get; private set; }
        double recentStepMs, slowSaid;

        public void Update(Utm33 focus)
        {
            drop.Clear();
            foreach (var c in cells.Values)
            {
                double d = Distance(c.Key, focus);
                if (d > Radius + Hysteresis) drop.Add(c.Key);
                else if (c.Renderers[1] != null) c.Renderers[1].shadowCastingMode = d < ShadowRadius ? ShadowCastingMode.On : ShadowCastingMode.Off;
            }
            foreach (var k in drop)
            {
                if (cells[k] == building) { job = null; building = null; }   // left behind mid-build
                Destroy(cells[k]); cells.Remove(k);
            }
            DropFarPower(focus);
            long t0 = FrameProbe.Start();
            watch.Restart();
            // Stop before a step that would likely end past StepMs: steps cost up to ~0.5 ms, the estimate is the recent largest.
            while (WorkBudget.Left && watch.Elapsed.TotalMilliseconds + recentStepMs < StepMs)
                if (!Step(focus, true)) break;
            recentStepMs *= 0.9;
            FrameProbe.Stop(".scenery.build", t0);
            DrawStones(focus);
        }

        /// <summary>
        /// The cemetery headstones of the cells in range, nearest cell first, at most <see cref="Cemeteries.DrawBudget"/>: one tiny mesh
        /// instanced (RenderMeshInstanced, 1023 a call), shadows within <see cref="ShadowRadius"/>; Rally/Headstones puts each on the
        /// drawn ground and shrinks the far ones into it before the cell goes.
        /// </summary>
        void DrawStones(Utm33 focus)
        {
            StonesDrawn = 0;
            if (stones == null) return;
            stoneOrder.Clear();
            foreach (var c in cells.Values) if (c.StoneCount > 0) stoneOrder.Add((Distance(c.Key, focus), c));
            if (stoneOrder.Count == 0) return;
            stoneOrder.Sort((a, b) => a.d.CompareTo(b.d));
            if (stoneMesh == null) stoneMesh = HeadstoneMesh();
            var origin = FloatingOrigin.Origin;
            int left = Cemeteries.DrawBudget(PhoneBudget, QualityLadder.Current);
            bool shadows = !PhoneBudget && QualityLadder.IsOn(QualityFeature.LongShadows);
            foreach (var (d, c) in stoneOrder)
            {
                if (left <= 0 || d > Radius) break;
                if (c.StoneOrigin.E != origin.E || c.StoneOrigin.N != origin.N)   // the floating origin moved: shift the matrices once
                {
                    float dx = (float)(c.StoneOrigin.E - origin.E), dz = (float)(c.StoneOrigin.N - origin.N);
                    for (int i = 0; i < c.StoneCount; i++) { c.Stones[i].m03 += dx; c.Stones[i].m23 += dz; }
                    c.StoneOrigin = origin;
                }
                var o = FloatingOrigin.ToWorld(Origin(c.Key), 0);
                var rp = new RenderParams(stones)
                {
                    shadowCastingMode = shadows && d < ShadowRadius ? ShadowCastingMode.On : ShadowCastingMode.Off,
                    receiveShadows = true,
                    worldBounds = new Bounds(new Vector3(o.x + CellM / 2, 0, o.z + CellM / 2), new Vector3(CellM + 4, 20000, CellM + 4)),
                    lightProbeUsage = LightProbeUsage.Off,
                    reflectionProbeUsage = ReflectionProbeUsage.Off,
                };
                int n = math.min(c.StoneCount, left);
                for (int s = 0; s < n; s += 1023) Graphics.RenderMeshInstanced(rp, stoneMesh, 0, c.Stones, math.min(1023, n - s), s);
                left -= n; StonesDrawn += n;
            }
        }

        /// <summary>
        /// The headstone: a 1 m slab (x across, y up from 0.15 m below the ground, z 1 m thick) with rounded shoulders, scaled per stone to
        /// its width, height and thickness; vertex alpha 1: its top takes snow. 32 vertices, 18 triangles.
        /// </summary>
        public static Mesh HeadstoneMesh()
        {
            var outline = new[] { new Vector2(-0.5f, -0.15f), new Vector2(0.5f, -0.15f), new Vector2(0.5f, 0.86f), new Vector2(0.38f, 1f), new Vector2(-0.38f, 1f), new Vector2(-0.5f, 0.86f) };
            var v = new List<Vector3>(); var n = new List<Vector3>(); var t = new List<int>();
            for (int face = 0; face < 2; face++)   // front (z −0.5, facing −z) and back (z +0.5)
            {
                float z = face == 0 ? -0.5f : 0.5f; int b = v.Count;
                foreach (var q in outline) { v.Add(new Vector3(q.x, q.y, z)); n.Add(new Vector3(0, 0, face == 0 ? -1 : 1)); }
                for (int k = 1; k + 1 < outline.Length; k++)
                {
                    // Unity: clockwise seen from the side the face points to
                    if (face == 0) { t.Add(b); t.Add(b + k + 1); t.Add(b + k); } else { t.Add(b); t.Add(b + k); t.Add(b + k + 1); }
                }
            }
            for (int k = 1; k < outline.Length; k++)   // the rim from the right side over the top to the left side (no bottom)
            {
                var a = outline[k]; var c = outline[(k + 1) % outline.Length];
                var e = c - a; var nn = new Vector3(e.y, -e.x, 0).normalized;
                int b = v.Count;
                v.Add(new Vector3(a.x, a.y, -0.5f)); v.Add(new Vector3(c.x, c.y, -0.5f)); v.Add(new Vector3(c.x, c.y, 0.5f)); v.Add(new Vector3(a.x, a.y, 0.5f));
                for (int i = 0; i < 4; i++) n.Add(nn);
                t.Add(b); t.Add(b + 1); t.Add(b + 2); t.Add(b); t.Add(b + 2); t.Add(b + 3);
            }
            var col = new Color32[v.Count];
            for (int i = 0; i < col.Length; i++) col[i] = new Color32(255, 255, 255, 255);
            var m = new Mesh { name = "Headstone" };
            m.SetVertices(v); m.SetNormals(n); m.colors32 = col; m.SetTriangles(t, 0);
            m.bounds = new Bounds(new Vector3(0, 0.5f, 0), new Vector3(1.2f, 1.4f, 1.2f));
            return m;
        }

        /// <summary>Builds every cell and power tile in range now (tests, previews).</summary>
        public void BuildAll(Utm33 focus) { DropFarPower(focus); while (Step(focus, false)) { } }

        /// <summary>One step of the build in progress, or the start of the next one (cells first, then power tiles); false: nothing to do.</summary>
        bool Step(Utm33 focus, bool timed)
        {
            if (job == null && !StartCell(focus) && !StartPower(focus)) return false;
            double before = watch.Elapsed.TotalMilliseconds;
            bool more = job.MoveNext();
            if (timed)
            {
                double ms = watch.Elapsed.TotalMilliseconds - before;
                LongestStepMs = Math.Max(LongestStepMs, ms);
                recentStepMs = Math.Max(recentStepMs, ms);
                if (ms > 1.0 && Time.realtimeSinceStartup > slowSaid)
                {
                    slowSaid = Time.realtimeSinceStartup + 2f;
                    RallyLog.Info(FormattableString.Invariant($"scenery: a step took {ms:0.0} ms ({(jobIsPower ? "power lines" : SceneryBuilder.Phase)})"));
                }
            }
            if (!more)
            {
                if (!jobIsPower && building != null) building.Built = true;
                job = null; building = null;
            }
            return true;
        }

        bool StartCell(Utm33 focus)
        {
            var c0 = KeyAt(focus);
            int r = (int)math.ceil(Radius / CellM);
            int2 best = default; bool found = false; double bestD = double.PositiveInfinity;
            for (int dj = -r; dj <= r; dj++)
                for (int di = -r; di <= r; di++)
                {
                    var k = c0 + new int2(di, dj);
                    double d = Distance(k, focus);
                    if (d > Radius || d >= bestD) continue;
                    if (cells.TryGetValue(k, out var c) && c.Built && !c.Dirty) continue;
                    if (!source.Ready(new Utm33(Origin(k).E + CellM / 2, Origin(k).N + CellM / 2))) continue;
                    best = k; bestD = d; found = true;
                }
            if (!found) return false;
            if (!cells.TryGetValue(best, out var cell)) cells[best] = cell = new Cell { Key = best };
            cell.Dirty = false;
            building = cell; jobIsPower = false;
            job = CellSteps(cell);
            return true;
        }

        IEnumerator CellSteps(Cell cell)
        {
            var steps = SceneryBuilder.Steps(source, Origin(cell.Key), CellM, data, scratch);
            while (steps.MoveNext()) yield return null;
            yield return null;
            SceneryBuilder.Phase = "meshes";
            var a = Attach(cell);
            while (a.MoveNext()) yield return null;
        }

        /// <summary>The cell's meshes, one a step (a shore patch or a dense props mesh is a millisecond on its own); the old ones stay until the new ones are in.</summary>
        IEnumerator Attach(Cell c)
        {
            string n = $"Scenery {c.Key}";
            var made = new Mesh[4];
            made[0] = shore != null ? SceneryMesh.Shore(data.ShoreVerts, data.ShoreIdx, CellM, data.MinY, data.MaxY, n + " shore") : null;
            yield return null;
            made[1] = props != null ? SceneryMesh.Props(data.Boulders, data.Posts, null, CellM, data.MinY, data.MaxY, n + " props") : null;
            yield return null;
            made[2] = wires != null && data.Wires.Count > 0 ? SceneryMesh.Wires(data.Wires, CellM, data.MinY, data.MaxY, 2f, n + " wires") : null;
            yield return null;
            made[3] = reeds != null ? VergeMesh.Build(data.Reeds, CellM, data.MinY, data.MaxY, n + " reeds") : null;
            yield return null;
            for (int i = 0; i < 4; i++) { DestroyMesh(ref c.Meshes[i]); c.Meshes[i] = made[i]; }
            SetStones(c);
            var mats = new[] { shore, props, wires, reeds };
            bool any = false;
            for (int i = 0; i < 4; i++) any |= c.Meshes[i] != null;
            if (!any) { if (c.Go != null) RallyObjects.Destroy(c.Go); c.Go = null; Array.Clear(c.Renderers, 0, 4); yield break; }
            if (c.Go == null) { c.Go = new GameObject(n); c.Go.transform.SetParent(parent, false); }
            c.Go.transform.position = FloatingOrigin.ToWorld(Origin(c.Key), 0);
            for (int i = 0; i < 4; i++) c.Renderers[i] = Part(c.Go.transform, c.Renderers[i], c.Meshes[i], mats[i], i);
        }

        /// <summary>Every held headstone's foot (EPSG:25833), for the survey.</summary>
        public void StonesIn(List<double2> output)
        {
            foreach (var c in cells.Values)
                for (int i = 0; i < c.StoneCount; i++) output.Add(new double2(c.StoneOrigin.E + c.Stones[i].m03, c.StoneOrigin.N + c.Stones[i].m23));
        }

        /// <summary>The cell's headstones (the builder's data) as instance matrices at the current floating origin; none: the array goes.</summary>
        void SetStones(Cell c)
        {
            int n = data.Stones.Count;
            c.StoneCount = 0;
            if (n == 0 || stones == null) { c.Stones = null; return; }
            if (c.Stones == null || c.Stones.Length < n || c.Stones.Length > 2 * n) c.Stones = new Matrix4x4[n];
            c.StoneOrigin = FloatingOrigin.Origin;
            for (int i = 0; i < n; i++)
            {
                var st = data.Stones[i];
                var p = FloatingOrigin.ToWorld(new Utm33(st.Pos.x, st.Pos.y), 0);
                c.Stones[i] = Matrix4x4.TRS(p, Quaternion.Euler(0, math.degrees(st.Yaw), 0), new Vector3(st.Width, st.Height, st.Thick));
            }
            c.StoneCount = n;
        }

        static readonly string[] partNames = { "shore", "props", "wires", "reeds" };

        static MeshRenderer Part(Transform parent, MeshRenderer r, Mesh mesh, Material mat, int i)
        {
            if (mesh == null) { if (r != null) RallyObjects.Destroy(r.gameObject); return null; }
            if (r == null)
            {
                var go = new GameObject(partNames[i]);
                go.transform.SetParent(parent, false);
                go.AddComponent<MeshFilter>();
                r = go.AddComponent<MeshRenderer>();
                r.sharedMaterial = mat;
                r.shadowCastingMode = ShadowCastingMode.Off;
                r.receiveShadows = true;
                r.lightProbeUsage = LightProbeUsage.Off;
                r.reflectionProbeUsage = ReflectionProbeUsage.Off;
            }
            r.GetComponent<MeshFilter>().sharedMesh = mesh;
            return r;
        }

        void DropFarPower(Utm33 focus)
        {
            dropTiles.Clear();
            foreach (var kv in power)
                if (kv.Key.RectDistance(focus) > PowerDrop) dropTiles.Add(kv.Key);
            foreach (var k in dropTiles)
            {
                if (jobIsPower && job != null && powerKey.Equals(k)) job = null;
                DestroyPower(power[k]); power.Remove(k);
            }
        }

        /// <summary>Starts the power lines of the nearest coarse tile within <see cref="PowerRadius"/> whose features are in and not yet drawn (or changed); false: none.</summary>
        bool StartPower(Utm33 focus)
        {
            if (powerProps == null || powerWires == null) return false;
            var c = TileKey.At(TileKind.Coarse, focus);
            int r = (int)math.ceil(PowerRadius / TileScheduler.CoarseSize);
            for (int dj = -r; dj <= r; dj++)
                for (int di = -r; di <= r; di++)
                {
                    var k = new TileKey(TileKind.Coarse, c.I + di, c.J + dj);
                    if (k.RectDistance(focus) > PowerRadius) continue;
                    var f = source.FeaturesAt(k.Origin + new double2(k.SizeM / 2, k.SizeM / 2));
                    if (f == null) continue;
                    if (power.TryGetValue(k, out var t) && t.Features == f && (t.Unknown == null || source.FeaturesAt(t.Unknown.Value) == null)) continue;
                    jobIsPower = true; powerKey = k; building = null;
                    job = PowerSteps(k, f);
                    return true;
                }
            return false;
        }

        IEnumerator PowerSteps(TileKey k, Features f)
        {
            powerRoads.Clear();
            if (f.PowerLines != null && f.PowerLines.Count > 0)
            {
                var near = new PowerLines.Near(f, k.Origin, k.SizeM);
                const int Strips = 8;
                for (int i = 0; i < Strips; i++)
                {
                    double lo = i == 0 ? -PowerRoadMargin : k.SizeM * i / Strips, hi = i == Strips - 1 ? k.SizeM + PowerRoadMargin : k.SizeM * (i + 1) / Strips;
                    float from = i == 0 ? float.NegativeInfinity : (float)lo, to = i == Strips - 1 ? float.PositiveInfinity : (float)hi;   // by its middle: each segment once
                    powerStrip.Clear();
                    source.Segments(new Bounds25833(k.Origin.E - PowerRoadMargin, k.Origin.N + lo, k.Origin.E + k.SizeM + PowerRoadMargin, k.Origin.N + hi), k.Origin, powerStrip);
                    foreach (var s in powerStrip) { float mid = (s.A.y + s.B.y) * 0.5f; if (mid >= from && mid < to && near.Keeps(s)) powerRoads.Add(s); }
                    yield return null;
                }
            }
            yield return null;
            // Poles beyond this tile decide its spans too: where such a pole's tile is not in yet, the tile is built again when it is.
            Utm33? unknown = null;
            Utm33 At(float2 p) => k.Origin + new double2(p.x, p.y);
            bool Water(float2 p) { var u = At(p); if (unknown == null && source.FeaturesAt(u) == null && math.all(p > -PowerNear) && math.all(p < k.SizeM + PowerNear)) unknown = u; return source.InWater(u); }
            var steps = PowerLines.Steps(f, k.Origin, k.SizeM, poles, spans, powerRoads, Water, p => source.Ground(At(p)));
            while (steps.MoveNext()) yield return null;
            yield return null;
            var t = new PowerTile { Features = f, Unknown = unknown };
            if (poles.Count > 0)
            {
                float lo = float.PositiveInfinity, hi = float.NegativeInfinity;
                for (int i = 0; i < poles.Count; i++)
                {
                    float h = source.Ground(k.Origin + new double2(poles[i].Pos.x, poles[i].Pos.y)); lo = math.min(lo, h); hi = math.max(hi, h);
                    if ((i & 31) == 31) yield return null;
                }
                yield return null;
                t.Props = SceneryMesh.Props(null, null, poles, k.SizeM, lo, hi, $"Power {k}");
                yield return null;
                t.Wires = SceneryMesh.Wires(spans, k.SizeM, lo, hi, SceneryRules.LineHeight + 2, $"Power wires {k}");
                yield return null;
                t.Go = new GameObject($"Power {k}");
                t.Go.transform.SetParent(parent, false);
                t.Go.transform.position = FloatingOrigin.ToWorld(k.Origin, 0);
                var pr = Part(t.Go.transform, null, t.Props, powerProps, 1);
                if (pr != null) pr.shadowCastingMode = ShadowCastingMode.On;
                Part(t.Go.transform, null, t.Wires, powerWires, 2);
                RallyLog.Info($"scenery: {k} power lines: {poles.Count} poles, {spans.Count} wire spans{(PowerLines.SpansOverDecks > 0 ? $", {PowerLines.SpansOverDecks} left out over bridge decks" : "")}");
            }
            if (power.TryGetValue(k, out var old)) DestroyPower(old);
            power[k] = t;
        }

        static void DestroyMesh(ref Mesh m) { if (m != null) RallyObjects.Destroy(m); m = null; }

        static void DestroyPower(PowerTile t)
        {
            DestroyMesh(ref t.Props); DestroyMesh(ref t.Wires);
            if (t.Go != null) RallyObjects.Destroy(t.Go);
            t.Go = null;
        }

        void Destroy(Cell c)
        {
            c.Stones = null; c.StoneCount = 0;
            for (int i = 0; i < 4; i++) DestroyMesh(ref c.Meshes[i]);
            if (c.Go != null) RallyObjects.Destroy(c.Go);
            c.Go = null;
        }

        public void Dispose()
        {
            foreach (var c in cells.Values) Destroy(c);
            cells.Clear();
            foreach (var t in power.Values) DestroyPower(t);
            power.Clear();
            foreach (var m in new[] { shore, props, wires, reeds, powerProps, powerWires, stones }) if (m != null) RallyObjects.Destroy(m);
            if (stoneMesh != null) RallyObjects.Destroy(stoneMesh);
            stoneMesh = null;
            (source as IDisposable)?.Dispose();
        }
    }

    /// <summary><see cref="ISceneryWorld"/> over the game's world: the verges' view (<see cref="TileVergeWorld"/>) plus TileWorld's lakes and map features.</summary>
    public sealed class TileSceneryWorld : ISceneryWorld, IPathWorld, IFarmedLand, IDisposable
    {
        public bool Farmed(Utm33 p) => world.FarmedAt != null && world.FarmedAt(p);
        public List<RoadWay> PathsAt(Utm33 p) => world.PathsAt?.Invoke(p);
        readonly TileWorld world;
        readonly TileVergeWorld verge;

        public TileSceneryWorld(TileWorld world, SignLayer signs, LightLayer lights)
        {
            this.world = world;
            verge = new TileVergeWorld(world, signs, lights);
        }

        public bool Ready(Utm33 p) => verge.Ready(p);
        public void Segments(Bounds25833 bounds, Utm33 origin, List<CarveSegment> output) => verge.Segments(bounds, origin, output);
        public float Ground(Utm33 p) => verge.Ground(p);
        public Color32 Cover(Utm33 p) => verge.Cover(p);
        public float TreeLine(Utm33 p) => verge.TreeLine(p);
        public float SnowLine(Utm33 p) => verge.SnowLine(p);
        public void Obstacles(Bounds25833 bounds, List<double3> output) => verge.Obstacles(bounds, output);
        public void Houses(Bounds25833 bounds, List<FootprintBox> output) => verge.Houses(bounds, output);
        public Features FeaturesAt(Utm33 p) => world.FeaturesAt(p);
        public bool InWater(Utm33 p) => world.InMappedWater(p) || world.FeaturesAt(p) != null && world.BaseHeightAt(p) < 0.1f;   // the terrain model's sea is 0

        public void Shores(Bounds25833 b, Utm33 anchor, List<ShoreEdge> output)
        {
            var centre = new Utm33((b.MinE + b.MaxE) / 2, (b.MinN + b.MaxN) / 2);
            foreach (var bodies in world.WaterAround(centre))
            {
                var off = new float2((float)(bodies.Origin.E - anchor.E), (float)(bodies.Origin.N - anchor.N));
                float2 lo = new float2((float)(b.MinE - bodies.Origin.E), (float)(b.MinN - bodies.Origin.N)), hi = new float2((float)(b.MaxE - bodies.Origin.E), (float)(b.MaxN - bodies.Origin.N));
                foreach (var lake in bodies.Lakes)
                {
                    if (lake.Max.x < lo.x || lake.Min.x > hi.x || lake.Max.y < lo.y || lake.Min.y > hi.y) continue;
                    AddShores(lake, TileScheduler.CoarseSize, lo, hi, off, output);
                }
            }
        }

        /// <summary>The edges of a lake outline (its tile's local metres) inside a box, moved by <paramref name="off"/>; edges along the tile square (a wide lake's cut) are not shores.</summary>
        public static void AddShores(WaterBodies.Lake lake, float tileSize, float2 lo, float2 hi, float2 off, List<ShoreEdge> output)
        {
            var ring = lake.Ring;
            int n = ring.Count;
            bool calm = !lake.Flowing;
            for (int i = 0; i < n; i++)
            {
                var a = ring[i]; var c = ring[(i + 1) % n];
                if (math.max(a.x, c.x) < lo.x || math.min(a.x, c.x) > hi.x || math.max(a.y, c.y) < lo.y || math.min(a.y, c.y) > hi.y) continue;
                if (OnTileEdge(a.x, c.x, tileSize) || OnTileEdge(a.y, c.y, tileSize)) continue;
                output.Add(new ShoreEdge { A = a + off, B = c + off, Level = lake.LevelAt((a + c) * 0.5f), Calm = calm });
            }
        }

        static bool OnTileEdge(float a, float b, float size)
        {
            const float eps = 0.05f;
            return (math.abs(a) < eps && math.abs(b) < eps) || (math.abs(a - size) < eps && math.abs(b - size) < eps);
        }

        public void Dispose() => verge.Dispose();
    }
}
