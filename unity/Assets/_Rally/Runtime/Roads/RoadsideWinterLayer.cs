using System;
using System.Collections.Generic;
using Rally.Core;
using Rally.Geo;
using Rally.World;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;

namespace Rally.Roads
{
    /// <summary>
    /// The snow poles and plowed snowbanks of the loaded tiles (<see cref="RoadsideWinter"/>, tasks/plan_20261212_roadlook.md). Each
    /// tile keeps its pole feet and bank stations from its ribbon's build (a few kB); the meshes are made only near the car — poles
    /// within <see cref="PoleRadius"/> in their season, banks within <see cref="BankRadius"/> where the season's ground cover at the
    /// tile's highest road reaches <see cref="MinBankCover"/> — a few poles or one bank run at a time while the frame's
    /// <see cref="WorkBudget"/> lasts, and are children of the tile's ribbon object (shown, hidden and destroyed with it). One draw
    /// each (Rally/Roadside, no textures, no shadows cast). Nothing here is solid: the poles are flexible plastic and the bank is soft
    /// snow the car drives through, so it can never trap the car (check-road-surface-norms / site-norwegian-structures).
    /// The bank's height is applied in the vertex shader from the snow cover at its height (<c>_SnowSeason</c>) and fresh snow
    /// (<c>_RoadWeather</c>.y), so a TIME change or a snowfall raises and lowers it without a rebuild.
    /// </summary>
    public sealed class RoadsideWinterLayer : IDisposable
    {
        public const double PoleRadius = 900, PoleDrop = 1100, BankRadius = 700, BankDrop = 900;
        /// <summary>Banks are built where the season's ground cover at the tile's highest road reaches this (dropped under 0.8 of it).</summary>
        public const float MinBankCover = 0.25f;
        /// <summary>No pole within this many metres of a street light on a street or a road under 60 km/h (<see cref="SnowPole.LitCheck"/>).</summary>
        public const double LitClear = 25;
        /// <summary>The bank's cross section: offsets (m) from the flat band's edge (carriageway + shoulder), and the share of its height there.</summary>
        // The plough's edge is at the poles: the bank lies beyond them. It rises only outside the road and its shoulder (the flat band; 2026-12-15:
        // it began 0.3 m inside, so the car on the shoulder's edge sat in drawn snow).
        static readonly float[] BankOff = { 0.15f, 0.45f, 0.8f, 1.2f, 1.65f, 2.15f };   // (0.15 m clear: a chord between stations on a bend cuts inward)
        static readonly float[] BankW = { 0f, 0.3f, 0.85f, 1f, 0.6f, 0f };
        /// <summary>The ground beside the road is trusted when it lies within this of the road's height (else a tile is still loading).</summary>
        const float GroundTrust = 1.5f;
        const float PoleWidth = 0.03f, PoleSink = 0.25f, BankSink = 0.06f;

        sealed class Part
        {
            public GameObject Go;
            public Mesh Mesh, Glow;
            public Builder B;
            public bool Built => Go != null;
        }

        sealed class Tile
        {
            public TileKey Key;
            public Transform Parent;
            public List<SnowPole> Poles;
            public List<BankPoint> Banks;
            public float MaxY = float.NegativeInfinity;
            public readonly Part PoleP = new Part(), BankP = new Part();
        }

        sealed class Builder
        {
            public readonly List<Vector3> V = new List<Vector3>(), N = new List<Vector3>();
            public readonly List<Vector2> UV = new List<Vector2>(), UV1 = new List<Vector2>();
            public readonly List<Vector3> Reflectors = new List<Vector3>();   // tile-local centres of the poles' reflective bands
            public readonly List<Color32> C = new List<Color32>();
            public readonly List<int> T = new List<int>();
            public int Next, LitDropped, RoadDropped, BankFlat;
            public Dictionary<long, List<double2>> Lit;
        }

        readonly Func<Utm33, float> ground;
        readonly Func<double2, bool> onOtherRoad;
        readonly Func<double2, long, int> onDrivable;
        readonly Func<double2, long, float> ownFlat;
        /// <summary>Why bank station sides were left flat, counted over every bank built (index: the drivable check's answer, 1 another road,
        /// 2 its own road again (a hairpin), 3 a junction's surface or a car park, 4 a deck), and all station sides built: the survey's continuity.</summary>
        public static readonly int[] FlatWhy = new int[5];
        public static int SideStations, FlatSides;
        /// <summary>Set by the survey (PreviewSnow): every point that left a station flat, with its reason.</summary>
        public static List<(double2 p, int why)> FlatLog;
        /// <summary>Set by the survey: every station side's foot and state (0 raised, 1 flat: a run's end or beside a flagged one, 2 flagged).</summary>
        public static List<(double2 p, int state)> StationLog;
        readonly Action<Bounds25833, List<double2>> lightsIn;
        readonly Material material, glowMaterial;
        readonly Dictionary<TileKey, Tile> tiles = new Dictionary<TileKey, Tile>();
        readonly List<double2> scratch = new List<double2>();
        bool poleSeason;
        Utm33 lastCar;
        float4 snow;

        /// <param name="ground">The car's ground (the pole's foot, the bank's outer foot).</param>
        /// <param name="onOtherRoad">A foot on another road's flat band or a bridge deck: no pole there.</param>
        /// <param name="lightsIn">Street-light feet in a box: no pole near them (a lit street).</param>
        /// <param name="onDrivable">A point on any drivable surface (a road's flat band with a margin, a junction's surface or a car park, a deck):
        /// no bank rises there, nor at the stations either side (rule 2026-12-15: drawn snow never on what the car drives on).</param>
        public RoadsideWinterLayer(Func<Utm33, float> ground, Func<double2, bool> onOtherRoad, Action<Bounds25833, List<double2>> lightsIn,
            Func<double2, long, int> onDrivable = null, Func<double2, long, float> ownFlat = null)
        {
            this.ground = ground; this.onOtherRoad = onOtherRoad; this.lightsIn = lightsIn; this.onDrivable = onDrivable; this.ownFlat = ownFlat;
            var shader = Resources.Load<Shader>("Roadside/Roadside");
            if (shader != null) material = new Material(shader) { name = "Roadside winter" };
            var glow = Resources.Load<Shader>("Roadside/PoleGlow");
            if (glow != null) glowMaterial = new Material(glow) { name = "Snow pole reflectors" };
        }

        public int TileCount => tiles.Count;
        public int PoleCount { get { int n = 0; foreach (var t in tiles.Values) n += t.Poles.Count; return n; } }
        public int BuiltPoleTiles { get { int n = 0; foreach (var t in tiles.Values) if (t.PoleP.Built) n++; return n; } }
        public int BuiltBankTiles { get { int n = 0; foreach (var t in tiles.Values) if (t.BankP.Built) n++; return n; } }
        public int VertexCount { get { int n = 0; foreach (var t in tiles.Values) n += (t.PoleP.Mesh != null ? t.PoleP.Mesh.vertexCount : 0) + (t.BankP.Mesh != null ? t.BankP.Mesh.vertexCount : 0); return n; } }

        /// <summary>The scene's season (once a second): poles up or in, and the ground's snow window (Core/SnowCover.ShaderParams).</summary>
        public void SetSeason(bool poles, float4 snowParams) { poleSeason = poles; snow = snowParams; }

        /// <summary>
        /// Bank stations are kept for a tile only while the season can have snow on the ground somewhere (the cover at <see cref="KeepBanksHeight"/> m
        /// is above 0): in summer a town tile's ~20 000 stations (~0.8 MB) are not held. A TIME change into winter gives the tiles loaded
        /// before it their banks when they are built again (a regrade, a reload).
        /// </summary>
        public bool KeepBanks => CoverAt(KeepBanksHeight) > 0f;
        public const float KeepBanksHeight = 1500f;

        /// <summary>A tile's ribbon was built from <paramref name="lines"/> (under <paramref name="parent"/>): its poles and bank stations, nothing drawn yet.</summary>
        /// <summary>
        /// Another tile's roads and junction surfaces came in (its ribbon was built): the built banks and poles of the other tiles within
        /// <paramref name="margin"/> m of it are dropped and built again, so their drivable-surface checks see its junctions and car parks
        /// (2026-12-15: banks built before a neighbour's junction patch rose on it).
        /// </summary>
        public void Invalidate(TileKey changed, double margin = 30)
        {
            var c = changed.Bounds;
            foreach (var t in tiles.Values)
            {
                if (t.Key.Equals(changed)) continue;
                var b = t.Key.Bounds;
                if (b.MinE > c.MaxE + margin || b.MaxE < c.MinE - margin || b.MinN > c.MaxN + margin || b.MaxN < c.MinN - margin) continue;
                Drop(t.PoleP); Drop(t.BankP);
            }
        }

        public void SetTile(TileKey key, Transform parent, List<RoadPolyline> lines, Func<double2, int> zoneKmh, float treeLine)
        {
            RemoveTile(key);
            var t = new Tile { Key = key, Parent = parent, Poles = new List<SnowPole>(), Banks = new List<BankPoint>() };
            RoadsideWinter.Poles(lines, key.Bounds, zoneKmh, treeLine, t.Poles, out var ps);
            if (ps.Lines > 0)
                RallyLog.Info(FormattableString.Invariant($"roadside: {key} poles: {t.Poles.Count} on {ps.Lines} runs ({ps.Metres / 1000:0.0} km, tree line {treeLine:0} m); lattice {ps.Lattice}: {ps.OnStructure} on bridges / in tunnels / on another road, {ps.AtNode} at junctions, {ps.Thinned} thinned on straights, {ps.OutsideTile} feet in another tile"));
            if (KeepBanks) RoadsideWinter.Banks(lines, key.Bounds, key.Origin, t.Banks);
            foreach (var b in t.Banks) t.MaxY = math.max(t.MaxY, b.Y);
            t.Poles.TrimExcess(); t.Banks.TrimExcess();
            tiles[key] = t;
        }

        /// <summary>The tile's ribbon is gone (its children with it): forget the tile.</summary>
        public void RemoveTile(TileKey key)
        {
            if (!tiles.TryGetValue(key, out var t)) return;
            Drop(t.PoleP); Drop(t.BankP);
            tiles.Remove(key);
        }

        /// <summary>The tile's street lights came in: its poles are placed again (none in lit streets).</summary>
        public void LightsChanged(TileKey key) { if (tiles.TryGetValue(key, out var t)) Drop(t.PoleP); }

        static void Drop(Part p)
        {
            if (p.Mesh != null) RallyObjects.Destroy(p.Mesh);
            if (p.Glow != null) RallyObjects.Destroy(p.Glow);
            if (p.Go != null) RallyObjects.Destroy(p.Go);
            p.Mesh = null; p.Glow = null; p.Go = null; p.B = null;
        }

        /// <summary>The banks' share of their full height at a height over the sea (0 no snow).</summary>
        public float CoverAt(float y) { float t = math.min(snow.x + snow.y * math.max(y, 0f), snow.z); t = math.saturate(t); return t * t * (3f - 2f * t); }

        /// <summary>Once per frame: drop what is out of range or season, continue the nearest wanted mesh while the budget lasts.</summary>
        public void Update(Utm33 car)
        {
            lastCar = car;
            Tile best = null; bool bestPoles = false; double bestD = double.PositiveInfinity;
            foreach (var t in tiles.Values)
            {
                double d = t.Key.RectDistance(car);
                if ((t.PoleP.Built || t.PoleP.B != null) && (!poleSeason || d > PoleDrop)) Drop(t.PoleP);
                float cover = CoverAt(t.MaxY);
                if ((t.BankP.Built || t.BankP.B != null) && (cover < MinBankCover * 0.8f || d > BankDrop)) Drop(t.BankP);
                if (t.Parent == null) continue;
                if (poleSeason && !t.PoleP.Built && t.Poles.Count > 0 && d <= PoleRadius && d < bestD) { best = t; bestPoles = true; bestD = d; }
                if (cover >= MinBankCover && !t.BankP.Built && t.Banks.Count > 1 && d <= BankRadius && d < bestD) { best = t; bestPoles = false; bestD = d; }
            }
            if (best != null) Build(best, bestPoles, false);
        }

        readonly PoleBend bend = new PoleBend();
        readonly Vector4[] bends = new Vector4[PoleBend.Max];
        static readonly int BendId = Shader.PropertyToID("_PoleBend"), BendCountId = Shader.PropertyToID("_PoleBends");
        int bendsSent = -1;

        /// <summary>Once a frame: the poles under the cars go down, those they have left swing back (<see cref="PoleBend"/>).</summary>
        public void Bend(PoleBend.Body body, float dt)
        {
            if (poleSeason)
            {
                var at = new Utm33(body.At.x, body.At.y); double reach = body.HalfLength + body.HalfWidth;
                foreach (var t in tiles.Values)
                {
                    if (!t.PoleP.Built || t.Key.RectDistance(at) > reach) continue;
                    foreach (var p in t.Poles) if (math.abs(p.P.x - at.E) < reach && math.abs(p.P.y - at.N) < reach) bend.Touch(body, p.P);
                }
            }
            bend.Step(dt);
            int n = bend.Poles.Count;
            if (n == 0 && bendsSent == 0) return;
            for (int i = 0; i < n; i++) { var p = bend.Poles[i]; var w = FloatingOrigin.ToWorldXZ(new Utm33(p.Foot.x, p.Foot.y)); bends[i] = new Vector4(w.x, w.y, p.Angle, p.Dir); }
            Shader.SetGlobalVectorArray(BendId, bends); Shader.SetGlobalInt(BendCountId, n);
            bendsSent = n;
        }

        /// <summary>Whether a tile within <paramref name="radius"/> m of <paramref name="at"/> still lacks poles or banks it should have.</summary>
        public bool Lacks(Utm33 at, double radius)
        {
            foreach (var t in tiles.Values)
                if (t.Parent != null && t.Key.RectDistance(at) <= radius && ((poleSeason && !t.PoleP.Built && t.Poles.Count > 0)
                    || (!t.BankP.Built && t.Banks.Count > 1 && CoverAt(t.MaxY) >= MinBankCover))) return true;
            return false;
        }

        /// <summary>Builds everything wanted in range now (tests, the preview tool).</summary>
        public void BuildAll(Utm33 car)
        {
            foreach (var t in tiles.Values)
            {
                double d = t.Key.RectDistance(car);
                if (poleSeason && !t.PoleP.Built && t.Poles.Count > 0 && d <= PoleRadius) Build(t, true, true);
                if (CoverAt(t.MaxY) >= MinBankCover && !t.BankP.Built && t.Banks.Count > 1 && d <= BankRadius) Build(t, false, true);
            }
        }

        void Build(Tile t, bool poles, bool all)
        {
            long t0 = FrameProbe.Start();
            var part = poles ? t.PoleP : t.BankP;
            var b = part.B ??= new Builder();
            bool done;
            if (poles)
            {
                if (b.Lit == null) b.Lit = LitBuckets(t.Key.Bounds);
                for (int n = 0; b.Next < t.Poles.Count && (all || n < 16 || WorkBudget.Left); n++) AddPole(b, t, t.Poles[b.Next++]);
                done = b.Next >= t.Poles.Count;
            }
            else
            {
                for (int n = 0; b.Next < t.Banks.Count && (all || n < 1 || WorkBudget.Left); n++) b.Next = AddBankRun(b, t, b.Next);
                done = b.Next >= t.Banks.Count;
            }
            FrameProbe.Stop(poles ? ".roadside.poles" : ".roadside.banks", t0);
            if (!done) return;
            part.B = null;
            var go = new GameObject(poles ? "Snow poles" : "Snowbanks");
            go.transform.SetParent(t.Parent, false);
            part.Go = go;
            if (b.V.Count == 0) return;
            var mesh = new Mesh { name = go.name + " " + t.Key, indexFormat = b.V.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            mesh.SetVertices(b.V); mesh.SetNormals(b.N); mesh.SetUVs(0, b.UV); mesh.SetColors(b.C);
            if (!poles) mesh.SetUVs(1, b.UV1);
            mesh.SetTriangles(b.T, 0, false);
            mesh.RecalculateBounds();
            var bounds = mesh.bounds; bounds.Expand(new Vector3(0, 3f, 0)); mesh.bounds = bounds;   // the bank rises in the vertex shader
            mesh.UploadMeshData(true);
            part.Mesh = mesh;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = material;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.lightProbeUsage = LightProbeUsage.Off;
            r.reflectionProbeUsage = ReflectionProbeUsage.Off;
            if (poles && glowMaterial != null && b.Reflectors.Count > 0) part.Glow = AddGlow(go, b.Reflectors, t.Key);
            string nearest = "";
            if (poles)
            {
                // The pole nearest the car (where it stands, how high its foot is): the log's check that the near poles are where they should be.
                int best = -1; double bd = double.MaxValue;
                for (int k = 0; k < t.Poles.Count; k++) { double d = math.distance(t.Poles[k].P, new double2(lastCar.E, lastCar.N)); if (d < bd) { bd = d; best = k; } }
                if (best >= 0) nearest = FormattableString.Invariant($"; {b.LitDropped} left out by a street light, {b.RoadDropped} on another road's surface or a junction; nearest the car {bd:0} m away, foot at {ground(new Utm33(t.Poles[best].P.x, t.Poles[best].P.y)):0.0} m");
            }
            else nearest = $" ({b.BankFlat} station sides flat: a drivable surface beside the road)";
            RallyLog.Info($"roadside: {t.Key} {(poles ? t.Poles.Count + " snow poles" : t.Banks.Count + " snowbank stations")}, {mesh.vertexCount} vertices{nearest}");
        }

        static long Bucket(double2 p) => ((long)math.floor(p.x / 32) << 32) ^ (uint)(long)math.floor(p.y / 32);

        Dictionary<long, List<double2>> LitBuckets(Bounds25833 b)
        {
            var map = new Dictionary<long, List<double2>>();
            if (lightsIn == null) return map;
            scratch.Clear();
            lightsIn(new Bounds25833(b.MinE - LitClear, b.MinN - LitClear, b.MaxE + LitClear, b.MaxN + LitClear), scratch);
            foreach (var p in scratch)
            {
                long k = Bucket(p);
                if (!map.TryGetValue(k, out var l)) map[k] = l = new List<double2>();
                l.Add(p);
            }
            return map;
        }

        static bool NearLight(Dictionary<long, List<double2>> lit, double2 p)
        {
            if (lit.Count == 0) return false;
            for (int dy = -1; dy <= 1; dy++)
                for (int dx = -1; dx <= 1; dx++)
                    if (lit.TryGetValue(Bucket(p + new double2(dx * 32, dy * 32)), out var l))
                        foreach (var q in l) if (math.distancesq(p, q) < LitClear * LitClear) return true;
            return false;
        }

        static void Tri(Builder b, int a, int c, int d, Vector3 facing)
        {
            var n = Vector3.Cross(b.V[c] - b.V[a], b.V[d] - b.V[a]);
            if (Vector3.Dot(n, facing) >= 0) { b.T.Add(a); b.T.Add(c); b.T.Add(d); } else { b.T.Add(a); b.T.Add(d); b.T.Add(c); }
        }

        /// <summary>A square post <see cref="PoleWidth"/> wide (R610 §5.3: plastic, 25 mm), leaning, sunk <see cref="PoleSink"/> m; UV0 = (metres above the ground, −1: a pole).</summary>
        void AddPole(Builder b, Tile t, in SnowPole p)
        {
            if (p.LitCheck && NearLight(b.Lit, p.P)) { b.LitDropped++; return; }
            if (onOtherRoad != null && onOtherRoad(p.P)) { b.RoadDropped++; return; }
            // The ground at the foot, unless it is not ready (a 1 m tile still loading answers far off the road): then the road's own height.
            float g = ground(new Utm33(p.P.x, p.P.y));
            float y = (float.IsNaN(g) || math.abs(g - p.RoadY) > GroundTrust ? p.RoadY + RoadConstants.RoadLift : g) - PoleSink;
            var foot = new Vector3((float)(p.P.x - t.Key.Origin.E), y, (float)(p.P.y - t.Key.Origin.N));
            float len = p.Height + PoleSink;
            var axis = new Vector3(math.sin(p.Lean) * math.cos(p.LeanDir), math.cos(p.Lean), math.sin(p.Lean) * math.sin(p.LeanDir)) * len;
            float h = PoleWidth * 0.5f;
            var corners = new[] { new Vector3(-h, 0, -h), new Vector3(h, 0, -h), new Vector3(h, 0, h), new Vector3(-h, 0, h) };
            var col = new Color32(255, 255, 255, 0);
            for (int s = 0; s < 4; s++)
            {
                var c0 = corners[s]; var c1 = corners[(s + 1) & 3];
                var out_ = ((c0 + c1) * 0.5f).normalized;
                int i0 = b.V.Count;
                b.V.Add(foot + c0); b.V.Add(foot + c1); b.V.Add(foot + c1 + axis); b.V.Add(foot + c0 + axis);
                for (int k = 0; k < 4; k++) { b.N.Add(out_); b.C.Add(col); }
                b.UV.Add(new Vector2(-PoleSink, -1)); b.UV.Add(new Vector2(-PoleSink, -1)); b.UV.Add(new Vector2(p.Height, -1)); b.UV.Add(new Vector2(p.Height, -1));
                Tri(b, i0, i0 + 1, i0 + 2, out_); Tri(b, i0, i0 + 2, i0 + 3, out_);
            }
            int top = b.V.Count;
            for (int k = 0; k < 4; k++) { b.V.Add(foot + corners[k] + axis); b.N.Add(Vector3.up); b.C.Add(col); b.UV.Add(new Vector2(p.Height, -1)); }
            Tri(b, top, top + 1, top + 2, Vector3.up); Tri(b, top, top + 2, top + 3, Vector3.up);
            b.Reflectors.Add(foot + axis * ((PoleSink + ReflectorUp) / len));
        }

        /// <summary>The reflective band's centre above the ground (m): R610 §5.3, a 10 cm band from 1 m up.</summary>
        public const float ReflectorUp = 1.05f;

        /// <summary>
        /// The reflectors' glow (owner 2026-12-15: "up to 400 m away they should light up brightly in clear weather"): four vertices at each
        /// band's centre, opened on screen by Rally/PoleGlow to a sprite of at least a couple of pixels, lit only inside the headlight beam
        /// (globals from GameController.RoadsideWinter). One draw for the tile; by day or with the lights off the quads collapse.
        /// </summary>
        Mesh AddGlow(GameObject parent, List<Vector3> centres, TileKey key)
        {
            var go = new GameObject("Snow pole reflectors");
            go.transform.SetParent(parent.transform, false);
            var p = new List<Vector3>(centres.Count * 4); var n = new List<Vector3>(centres.Count * 4); var tri = new List<int>(centres.Count * 6);
            foreach (var c in centres)
            {
                int i = p.Count;
                p.Add(c); p.Add(c); p.Add(c); p.Add(c);
                n.Add(new Vector3(-1, -1, 0)); n.Add(new Vector3(-1, 1, 0)); n.Add(new Vector3(1, 1, 0)); n.Add(new Vector3(1, -1, 0));
                tri.Add(i); tri.Add(i + 1); tri.Add(i + 2); tri.Add(i); tri.Add(i + 2); tri.Add(i + 3);
            }
            var m = new Mesh { name = "Snow pole reflectors " + key, indexFormat = p.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            m.SetVertices(p); m.SetNormals(n); m.SetTriangles(tri, 0, false);
            m.RecalculateBounds();
            var bounds = m.bounds; bounds.Expand(4f); m.bounds = bounds;   // the sprites open in the vertex shader
            m.UploadMeshData(true);
            go.AddComponent<MeshFilter>().sharedMesh = m;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = glowMaterial;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.lightProbeUsage = LightProbeUsage.Off;
            r.reflectionProbeUsage = ReflectionProbeUsage.Off;
            return m;
        }

        /// <summary>
        /// One bank run from station <paramref name="i"/> (a <see cref="BankPoint.Start"/>) to the next start, both sides: six vertices
        /// across (<see cref="BankOff"/>) on the road's shoulder and the ground beyond, each with its share of the height (UV0 = share, full
        /// height) and the full-height cross slope (UV1, the shader scales it with the height it raises). Colour: R the road face, G a main
        /// road, B a per-station hash. Returns the index after the run.
        /// </summary>
        int AddBankRun(Builder b, Tile t, int i)
        {
            int end = i + 1;
            while (end < t.Banks.Count && !t.Banks[end].Start) end++;
            if (end - i < 2) return end;
            int cols = BankOff.Length;
            var onRoad = new bool[end - i];
            // The flat band's half width at each station: the run's own, or the road network's where that is wider (2026-12-16: the bank
            // stood on the network's band, the car's ground, and was left flat there in pieces; now it moves out and runs on).
            var flats = new float[end - i];
            for (int j = i; j < end; j++)
            {
                var s = t.Banks[j];
                float own = ownFlat != null ? ownFlat(new double2(t.Key.Origin.E + s.P.x, t.Key.Origin.N + s.P.y), s.Way) : 0f;
                flats[j - i] = math.max(RoadConstants.FlatHalf(s.Half), float.IsNaN(own) ? 0f : own);
            }
            for (int side = -1; side <= 1; side += 2)
            {
                int first = b.V.Count;
                // A station whose raised part lies on a drivable surface (another road, a junction, a car park, a deck, its own road on the
                // inside of a tight bend) has no bank, nor its neighbours (the triangles between stations would carry it onto the surface).
                // Each raised vertex and the points a third and two thirds of the way to the next station's (a driveway or a car park's
                // mouth can pass between two stations 5 m apart): a hit flags both stations.
                for (int j = i; j < end; j++) onRoad[j - i] = false;
                if (onDrivable != null)
                    for (int j = i; j < end; j++)
                    {
                        var s = t.Banks[j];
                        var s1 = t.Banks[math.min(j + 1, end - 1)];
                        for (int h = 0; h < 2 * cols - 1; h++)   // vertices and the midpoints between them across, from the inner foot (a junction's fillet reaching it)
                        {
                            float off = (h & 1) == 0 ? BankOff[h / 2] : (BankOff[h / 2] + BankOff[h / 2 + 1]) * 0.5f;
                            float2 a0 = s.P + s.Left * side * (flats[j - i] + off);
                            float2 a1 = s1.P + s1.Left * side * (flats[math.min(j + 1, end - 1) - i] + off);
                            for (int q = 0; q < (j + 1 < end ? 3 : 1); q++)
                            {
                                var xz = math.lerp(a0, a1, q / 3f);
                                int why = onDrivable(new double2(t.Key.Origin.E + xz.x, t.Key.Origin.N + xz.y), s.Way);
                                if (why == 0) continue;
                                if (!onRoad[j - i]) { FlatWhy[math.clamp(why, 1, 4)]++; FlatLog?.Add((new double2(t.Key.Origin.E + xz.x, t.Key.Origin.N + xz.y), why)); }
                                onRoad[j - i] = true;
                                if (q > 0) onRoad[j + 1 - i] = true;
                            }
                        }
                    }
                for (int j = i; j < end; j++)
                {
                    var s = t.Banks[j];
                    if ((j == i || j == end - 1) && !s.Joined) s.Base = 0;   // the run's ends slope down to the ground (a gap, not a cut-off wall), unless the road goes on
                    if (onRoad[j - i] || (j > i && onRoad[j - i - 1]) || (j + 1 < end && onRoad[j - i + 1])) { s.Base = 0; b.BankFlat++; FlatSides++; }
                    SideStations++;
                    StationLog?.Add((new double2(t.Key.Origin.E + s.P.x, t.Key.Origin.N + s.P.y) + (double2)(s.Left * side * flats[j - i]), onRoad[j - i] ? 2 : s.Base > 0 ? 0 : 1));
                    float flat = flats[j - i];
                    var outDir = s.Left * side;
                    float yEdge = s.Y + RoadConstants.SurfaceLift(flat, s.Half) + RoadConstants.BankHeight(s.Bank, side * flat, flat);
                    var outer = s.P + outDir * (flat + BankOff[cols - 1]);
                    float yOut = ground(new Utm33(t.Key.Origin.E + outer.x, t.Key.Origin.N + outer.y));
                    if (float.IsNaN(yOut) || math.abs(yOut - yEdge) > 2f * GroundTrust) yOut = yEdge;   // ground not ready: level
                    float hash = RoadsideWinter.Rand(t.Key.I * 7919L + t.Key.J, j, 51);
                    for (int m = 0; m < cols; m++)
                    {
                        float d = flat + BankOff[m];
                        float y = BankOff[m] <= 0
                            ? s.Y + RoadConstants.SurfaceLift(d, s.Half) + RoadConstants.BankHeight(s.Bank, side * d, flat)
                            : math.lerp(yEdge, yOut, BankOff[m] / BankOff[cols - 1]);
                        var xz = s.P + outDir * d;
                        b.V.Add(new Vector3(xz.x, y - BankSink, xz.y));
                        b.N.Add(Vector3.up);
                        // Full-height slope of the profile across (rise per metre outward), as a horizontal normal component.
                        int m0 = math.max(0, m - 1), m1 = math.min(cols - 1, m + 1);
                        float slope = (BankW[m1] - BankW[m0]) * s.Base / (BankOff[m1] - BankOff[m0]);
                        var g = -outDir * slope;
                        b.UV.Add(new Vector2(BankW[m], s.Base));
                        b.UV1.Add(new Vector2(g.x, g.y));
                        b.C.Add(new Color32((byte)(m <= 2 ? 255 - m * 60 : 0), (byte)(s.Main ? 255 : 0), (byte)(hash * 255), 255));
                    }
                }
                for (int j = 0; j + 1 < end - i; j++)
                    for (int m = 0; m + 1 < cols; m++)
                    {
                        // No skin at all between stations where one lies on a drivable surface: even unraised, the bank's foot follows the
                        // natural ground out to 2 m and would lie over a junction's or a car park's lower surface.
                        if (onRoad[j] || onRoad[j + 1]) continue;
                        int v00 = first + j * cols + m, v01 = v00 + 1, v10 = v00 + cols, v11 = v10 + 1;
                        Tri(b, v00, v10, v01, Vector3.up); Tri(b, v01, v10, v11, Vector3.up);
                    }
            }
            return end;
        }

        public void Dispose()
        {
            foreach (var t in tiles.Values) { Drop(t.PoleP); Drop(t.BankP); }
            tiles.Clear();
            if (material != null) RallyObjects.Destroy(material);
            if (glowMaterial != null) RallyObjects.Destroy(glowMaterial);
        }
    }
}
