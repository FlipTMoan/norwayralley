using System;
using System.Collections.Generic;
using Rally.Core;
using Rally.Geo;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;

namespace Rally.World
{
    /// <summary>What <see cref="ShopLayer"/> reads from the world.</summary>
    public interface IShopWorld
    {
        /// <summary>The map features of the coarse tile under a point (null until its overlay is in); <see cref="Features.Shops"/> from the bundle.</summary>
        Features FeaturesAt(Utm33 p);
        /// <summary>The houses of the coarse tile under a point (null until built): the shop signs' walls (<see cref="BuildingSet.ShopSigns"/>).</summary>
        BuildingSet BuildingsAt(Utm33 p);
        /// <summary>The drawn (carved) ground, m a.s.l.</summary>
        float Ground(Utm33 p);
        IRoadQuery Roads { get; }
        /// <summary>House outline boxes in <paramref name="bounds"/>.</summary>
        void Houses(Bounds25833 bounds, List<FootprintBox> output);
    }

    /// <summary>Counts of one tile's (or all tiles') shops and stations, for the log, the tests and the surveys.</summary>
    public sealed class ShopStats
    {
        public int HoursKnown, Closed, Forecourts, Kiosks, NoFace, Stations, MappedCanopies, MappedBands, GeneratedCanopies, NoRoom, NoRoad, Duplicates, Islands, Pylons, Chargers, Signs, SignsOverBudget, Vertices;
        /// <summary>Every solid's foot (EPSG:25833) and radius, for <see cref="SightStats"/>-style road surveys (must be 0 on roads).</summary>
        public readonly List<(Utm33 p, float r)> Placed = new List<(Utm33, float)>();
        /// <summary>Generated canopies' footprints in houses (must be 0).</summary>
        public int CanopiesInHouses;
        public readonly List<SightSolid> Solids = new List<SightSolid>();
        /// <summary>The first generated canopies' middles (EPSG:25833), for the log and review shots.</summary>
        public readonly List<Utm33> At = new List<Utm33>();
        public int CountOnRoads(IRoadQuery roads)
        {
            int n = 0;
            if (roads == null) return 0;
            foreach (var (p, r) in Placed)
                if (roads.Nearest(p, 60, out var hit) && hit.Distance - r < hit.Half + RoadConstants.ShoulderOf(hit.Half) && !hit.Tunnel) n++;
            return n;
        }
        public void Clear() { Placed.Clear(); Solids.Clear(); At.Clear(); HoursKnown = Closed = Forecourts = Kiosks = NoFace = Stations = MappedCanopies = MappedBands = GeneratedCanopies = NoRoom = NoRoad = Duplicates = Islands = Pylons = Chargers = Signs = SignsOverBudget = Vertices = CanopiesInHouses = 0; }
        public void Add(ShopStats o)
        {
            Stations += o.Stations; MappedCanopies += o.MappedCanopies; MappedBands += o.MappedBands; GeneratedCanopies += o.GeneratedCanopies; NoRoom += o.NoRoom; NoRoad += o.NoRoad;
            Duplicates += o.Duplicates; Islands += o.Islands; Pylons += o.Pylons; Chargers += o.Chargers; Signs += o.Signs; SignsOverBudget += o.SignsOverBudget;
            Vertices += o.Vertices; NoFace += o.NoFace; HoursKnown += o.HoursKnown; Closed += o.Closed; Forecourts += o.Forecourts; Kiosks += o.Kiosks; CanopiesInHouses += o.CanopiesInHouses; Placed.AddRange(o.Placed); Solids.AddRange(o.Solids);
        }
        public override string ToString() => FormattableString.Invariant(
            $"stations {Stations} (canopies mapped {MappedCanopies}, with the chain's edge {MappedBands}, generated {GeneratedCanopies}, no room {NoRoom}, no road {NoRoad}, duplicates {Duplicates}), islands {Islands}, pylons {Pylons}, chargers {Chargers}, forecourts {Forecourts}, kiosks {Kiosks}, shop signs {Signs} (over budget {SignsOverBudget}, no face {NoFace}, hours known {HoursKnown}, closed {Closed}), {Vertices} vertices{Where()}");

        string Where()
        {
            if (At.Count == 0) return "";
            var sb = new System.Text.StringBuilder("; generated at");
            foreach (var p in At) { var ll = Proj.ToLatLon(p); sb.Append(FormattableString.Invariant($" {ll.Lat:0.00000},{ll.Lon:0.00000}")); }
            return sb.ToString();
        }
    }

    /// <summary>
    /// One tile's mesh for Rally/Sign: structure in vertex colours (alpha 0) in submesh 0, faces from the sign atlas (alpha 1; 0.75: lit after
    /// dark, 0.85: dimly lit, a closed shop; Sign.shader) in one submesh per atlas page.
    /// </summary>
    public sealed class ShopMesh
    {
        public readonly List<Vector3> V = new List<Vector3>(); public readonly List<Vector3> N = new List<Vector3>();
        public readonly List<Color> C = new List<Color>(); public readonly List<Vector2> UV = new List<Vector2>();
        public readonly SortedDictionary<int, List<int>> Tris = new SortedDictionary<int, List<int>>();
        public int Vertices => V.Count;
        public void Clear() { V.Clear(); N.Clear(); C.Clear(); UV.Clear(); Tris.Clear(); }

        List<int> T(int page) { if (!Tris.TryGetValue(page, out var l)) Tris[page] = l = new List<int>(); return l; }

        /// <summary>A quad a b c d (counter-clockwise seen from <paramref name="n"/>'s side) into the page's submesh (−1: structure).</summary>
        public void Quad(int page, float3 a, float3 b, float3 c, float3 d, float3 n, Color col, Vector2 ua, Vector2 ub, Vector2 uc, Vector2 ud)
        {
            int i = V.Count;
            V.Add(a); V.Add(b); V.Add(c); V.Add(d);
            for (int k = 0; k < 4; k++) { N.Add(n); C.Add(col); }
            UV.Add(ua); UV.Add(ub); UV.Add(uc); UV.Add(ud);
            var t = T(page);
            // Unity's front face is where cross(v1 − v0, v2 − v0) points (Buildings.Builder.Face): wind along n.
            if (math.dot(math.cross(b - a, c - a), n) > 0) { t.Add(i); t.Add(i + 1); t.Add(i + 2); t.Add(i); t.Add(i + 2); t.Add(i + 3); }
            else { t.Add(i); t.Add(i + 2); t.Add(i + 1); t.Add(i); t.Add(i + 3); t.Add(i + 2); }
        }

        /// <summary>A box standing on <paramref name="foot"/> (or centred there with <paramref name="centred"/>): <paramref name="size"/> = width along
        /// <paramref name="ax"/>, height, depth along <paramref name="az"/> (unit, horizontal, perpendicular).</summary>
        public void Box(float3 foot, float3 size, float3 ax, float3 az, Color col, bool bottom = false)
        {
            var up = new float3(0, 1, 0);
            float3 x = ax * size.x / 2, y = up * size.y, z = az * size.z / 2;
            Vector2 u = Vector2.zero;
            void F(float3 o, float3 e1, float3 e2, float3 n) => Quad(-1, o - e1 - e2, o + e1 - e2, o + e1 + e2, o - e1 + e2, n, col, u, u, u, u);
            var mid = foot + y / 2;
            F(mid + x, z, y / 2, ax); F(mid - x, z, y / 2, -ax);
            F(mid + z, x, y / 2, az); F(mid - z, x, y / 2, -az);
            F(foot + y, x, z, up);
            if (bottom) F(foot, x, z, -up);
        }

        /// <summary>A bun: a dome of six sides on <paramref name="foot"/>, radius <paramref name="r"/>, height <paramref name="h"/>.</summary>
        public void Dome(float3 foot, float r, float h, Color col)
        {
            int i = V.Count; const int sides = 6;
            for (int ring = 0; ring < 2; ring++)
                for (int k = 0; k < sides; k++)
                {
                    float a = 2f * math.PI * k / sides; var d = new float3(math.cos(a), 0, math.sin(a));
                    V.Add(foot + d * r * (ring == 0 ? 1f : 0.72f) + new float3(0, ring * h * 0.72f, 0)); N.Add(math.normalize(d + new float3(0, ring == 0 ? 0.2f : 1.2f, 0)));
                }
            V.Add(foot + new float3(0, h, 0)); N.Add(Vector3.up);
            for (int k = i; k < V.Count; k++) { C.Add(col); UV.Add(Vector2.zero); }
            var t = T(-1);
            for (int k = 0; k < sides; k++)
            {
                int a = i + k, b = i + (k + 1) % sides, c = a + sides, d = b + sides;
                t.Add(a); t.Add(c); t.Add(b); t.Add(b); t.Add(c); t.Add(d); t.Add(c); t.Add(i + 2 * sides); t.Add(d);
            }
        }

        /// <summary>A sign face (the atlas cell of <paramref name="f"/>) on a plate centred at <paramref name="c"/>, <paramref name="w"/> × <paramref name="h"/> m,
        /// facing <paramref name="n"/> (horizontal), read upright from that side; <paramref name="lit"/>: glows after dark.</summary>
        public void Face(SignAtlas.Face f, float3 c, float3 n, float w, float h, bool lit, bool dim = false)
        {
            if (f == null) return;
            var right = new float3(-n.z, 0, n.x);   // the viewer's right, looking at the face against n
            var up = new float3(0, 1, 0);
            float3 hr = right * w / 2, hu = up * h / 2;
            var d = f.Design;
            Vector2 o = f.UvOrigin, sx = new Vector2(d.WidthMm * f.UvPerMm.x, 0), sy = new Vector2(0, d.HeightMm * f.UvPerMm.y);
            var col = new Color(1, 1, 1, !lit ? 1f : dim ? 0.85f : 0.75f);   // Sign.shader: 0.75 lit after dark, 0.85 dimly (closed)
            Quad(f.Page, c - hr + hu, c + hr + hu, c + hr - hu, c - hr - hu, n, col, o, o + sx, o + sx + sy, o + sy);
        }

        /// <summary>The mesh (submesh 0 the structure, then one per page in <paramref name="pages"/>); null when empty.</summary>
        public Mesh Finish(string name, List<int> pages)
        {
            pages.Clear();
            if (V.Count == 0) return null;
            var m = new Mesh { name = name, indexFormat = V.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            m.SetVertices(V); m.SetNormals(N); m.SetColors(C); m.SetUVs(0, UV);
            m.subMeshCount = Tris.Count;
            int s = 0;
            foreach (var kv in Tris) { m.SetTriangles(kv.Value, s++, false); pages.Add(kv.Key); }
            m.RecalculateBounds();
            if (!Application.isEditor) m.UploadMeshData(true);   // only drawn: no copy kept in the heap
            return m;
        }
    }

    /// <summary>
    /// Petrol stations, EV chargers and shop signs from OSM (tasks/plan_20261221_shops_fuel.md; bundle group <c>shop</c>, bake/bake_shops.py) on
    /// the coarse tiles within <see cref="ShopRules.NearRadius"/> × <see cref="RadiusScale"/> of the camera, one tile a frame while the
    /// streaming budget lasts. A station: its mapped canopy (Buildings.Canopy draws it) or a generated one beside the road, both with a lit band,
    /// pump islands under it, and a price pylon at the road with the station's name; chargers where mapped; and the name of every mapped shop
    /// on its building's shopfront (<see cref="BuildingSet.ShopSigns"/>). Names are the game's own lettering, a known chain's in its colours (<see cref="ShopBrands"/>; no logos),
    /// painted into the road signs' atlas (<see cref="SignAtlas"/>). Nothing solid on a road or its shoulder, nothing in a house, nothing twice;
    /// pumps, posts, pylons and chargers near the car get pooled colliders (layer Props).
    /// </summary>
    public sealed class ShopLayer : IDisposable
    {
        public const float ColliderRadius = 35f, Drop = 250f;
        /// <summary>1 on desktop; less on phones / NEAR and when the AUTO ladder has lightened the vegetation (GameController.Shops).</summary>
        public float RadiusScale = 1f;
        /// <summary>The game's local (Norwegian) time: signs of shops with mapped opening hours are lit while open, dimly while closed.</summary>
        public DateTime Local = new DateTime(2026, 7, 15, 13, 0, 0);

        sealed class Tile
        {
            public GameObject Go;
            public Mesh Mesh;
            public Features Features;
            public BuildingSet Set;
            public int Budget, RoadsVersion;
            /// <summary>Where the camera was when it was built: a tile with more signs than its budget is built again 300 m on.</summary>
            public Utm33 Focus;
            /// <summary>The quarter hour it was built for (signs by opening hours: built again in the next one).</summary>
            public long Quarter;
            public readonly List<SignAtlas.Face> Faces = new List<SignAtlas.Face>();
            public readonly List<int> Handles = new List<int>();
            public readonly ShopStats Stats = new ShopStats();
        }

        readonly Transform parent;
        readonly IShopWorld world;
        readonly SignAtlas atlas;
        readonly PropColliderPool colliders;
        readonly Material plain;
        readonly Dictionary<TileKey, Tile> tiles = new Dictionary<TileKey, Tile>();
        readonly List<TileKey> drop = new List<TileKey>();
        readonly ShopMesh mesh = new ShopMesh();
        readonly List<FootprintBox> houses = new List<FootprintBox>();
        readonly List<int> pages = new List<int>();
        readonly List<(float d2, Tile t, SightSolid s, float3 w)> nearSolids = new List<(float, Tile, SightSolid, float3)>();
        float nextColliderUpdate;
        bool warnedFull;
        int lastRoadsVersion;
        float roadsChangedAt;

        public ShopLayer(Transform parent, IShopWorld world, SignAtlas atlas, PropColliderPool colliders = null)
        {
            this.parent = parent; this.world = world; this.atlas = atlas; this.colliders = colliders;
            var s = Resources.Load<Shader>("Signs/Sign");
            plain = s != null && s.isSupported ? new Material(s) { name = "Shop structure" } : null;
        }

        public int TileCount => tiles.Count;

        public ShopStats Totals()
        {
            var t = new ShopStats();
            foreach (var x in tiles.Values) t.Add(x.Stats);
            return t;
        }

        float Radius => ShopRules.NearRadius * RadiusScale;

        public void Update(Utm33 focus)
        {
            if (plain == null) return;
            drop.Clear();
            foreach (var kv in tiles) if (kv.Key.RectDistance(focus) > Radius + Drop) drop.Add(kv.Key);
            foreach (var k in drop) { Release(tiles[k]); Destroy(tiles[k]); tiles.Remove(k); }
            long t0 = FrameProbe.Start();
            if (WorkBudget.Left) BuildNext(focus);
            FrameProbe.Stop(".shops.build", t0);
        }

        bool BuildNext(Utm33 focus)
        {
            var c = TileKey.At(TileKind.Coarse, focus);
            int r = (int)math.ceil(Radius / TileScheduler.CoarseSize) + 1;
            int budget = ShopRules.SignBudget(RadiusScale);
            int roadsVersion = world.Roads?.Version ?? 0;
            long quarter = Local.Ticks / TimeSpan.TicksPerMinute / 15;
            if (roadsVersion != lastRoadsVersion) { lastRoadsVersion = roadsVersion; roadsChangedAt = Time.realtimeSinceStartup; }
            bool roadsSettled = Time.realtimeSinceStartup - roadsChangedAt > 2f;
            TileKey best = default; double bestD = double.PositiveInfinity; Features bestF = null; BuildingSet bestS = null;
            for (int dj = -r; dj <= r; dj++)
                for (int di = -r; di <= r; di++)
                {
                    var k = new TileKey(TileKind.Coarse, c.I + di, c.J + dj);
                    double d = k.RectDistance(focus);
                    if (d > Radius || d >= bestD) continue;
                    var mid = k.Origin + new double2(k.SizeM / 2, k.SizeM / 2);
                    var f = world.FeaturesAt(mid);
                    if (f == null || f.Shops == null || f.Shops.Count == 0) continue;
                    var set = world.BuildingsAt(mid);
                    if (set == null) continue;   // the houses first: the canopies and walls come from them
                    // Again when its features, houses or budget changed, or the roads did once they have settled for 2 s (a road loaded later: nothing
                    // may stand on it; while the roads stream in, their version changes every few frames).
                    if (tiles.TryGetValue(k, out var t) && t.Features == f && t.Set == set && t.Budget == budget
                        && (t.RoadsVersion == roadsVersion || !roadsSettled)
                        && (t.Stats.SignsOverBudget == 0 || math.distance(new double2(t.Focus.E, t.Focus.N), new double2(focus.E, focus.N)) < 300)
                        && (t.Stats.HoursKnown == 0 || t.Quarter == quarter)) continue;
                    best = k; bestD = d; bestF = f; bestS = set;
                }
            if (bestF == null) return false;
            if (!tiles.TryGetValue(best, out var tile)) tiles[best] = tile = new Tile();
            Release(tile);
            foreach (var f in tile.Faces) atlas?.Release(f);
            tile.Faces.Clear();
            tile.Features = bestF; tile.Set = bestS; tile.Budget = budget; tile.RoadsVersion = roadsVersion; tile.Focus = focus; tile.Quarter = quarter;
            tile.Stats.Clear();
            houses.Clear();
            world.Houses(best.Bounds, houses);
            mesh.Clear();
            SignAtlas.Face Acquire(SignDesign d)
            {
                var f = atlas?.Acquire(d);
                if (f != null) tile.Faces.Add(f);
                return f;
            }
            Build(best, bestF, bestS, world, houses, Acquire, mesh, tile.Stats, budget, focus, Local);
            tile.Stats.Vertices = mesh.Vertices;
            if (tile.Mesh != null) RallyObjects.Destroy(tile.Mesh);
            tile.Mesh = mesh.Finish($"Shops {best}", pages);
            nextColliderUpdate = 0;
            if (tile.Mesh == null) { if (tile.Go != null) RallyObjects.Destroy(tile.Go); tile.Go = null; return true; }
            if (tile.Go == null)
            {
                tile.Go = new GameObject($"Shops {best}");
                tile.Go.transform.SetParent(parent, false);
                tile.Go.AddComponent<MeshFilter>();
                var mr = tile.Go.AddComponent<MeshRenderer>();
                mr.shadowCastingMode = ShadowCastingMode.On; mr.receiveShadows = true;
                mr.lightProbeUsage = LightProbeUsage.Off; mr.reflectionProbeUsage = ReflectionProbeUsage.Off;
            }
            tile.Go.transform.position = FloatingOrigin.ToWorld(best.Origin, 0);
            tile.Go.GetComponent<MeshFilter>().sharedMesh = tile.Mesh;
            var mats = new Material[pages.Count];
            for (int i = 0; i < pages.Count; i++) mats[i] = pages[i] < 0 ? plain : atlas?.MaterialOf(pages[i]) ?? plain;
            tile.Go.GetComponent<MeshRenderer>().sharedMaterials = mats;
            RallyLog.Info($"shops: {best}: {tile.Stats}");
            return true;
        }

        static readonly Color Steel = new Color(0.55f, 0.57f, 0.58f, 0f), Dark = new Color(0.16f, 0.17f, 0.18f, 0f), Under = new Color(0.86f, 0.86f, 0.84f, 0f),
            PumpBody = new Color(0.82f, 0.83f, 0.83f, 0f), Kerb = new Color(0.62f, 0.62f, 0.60f, 0f), ChargerBody = new Color(0.22f, 0.24f, 0.25f, 0f);

        /// <summary>
        /// One tile's stations, chargers and shop signs into <paramref name="m"/> (tile-local xz, absolute heights); faces from
        /// <paramref name="acquire"/> (null or a null answer: no face, the rest still built). Public for the tests: every decision is counted.
        /// </summary>
        public static void Build(TileKey key, Features f, BuildingSet set, IShopWorld world, List<FootprintBox> houses, Func<SignDesign, SignAtlas.Face> acquire, ShopMesh m, ShopStats st, int signBudget, Utm33 focus, DateTime local = default)
        {
            var origin = key.Origin;
            var bounds = key.Bounds;
            float3 Local(Utm33 p, float y) => new float3((float)(p.E - origin.E), y, (float)(p.N - origin.N));
            var roads = world.Roads;
            var up = new float3(0, 1, 0);
            SignAtlas.Face Face(SignDesign d) => acquire?.Invoke(d);

            // ---- petrol stations
            var stations = ShopRules.Stations(f.Shops);
            int fuelCount = 0;
            foreach (var s in f.Shops) if (s.Kind == ShopKind.Fuel) fuelCount++;
            st.Duplicates += fuelCount - stations.Count;
            var edged = new HashSet<long>();   // the roofs with an edge: two stations under one roof (3 in Norway) give it one
            foreach (var s in stations)
            {
                if (!bounds.Contains(s.Pos)) continue;
                if (roads == null || !roads.Nearest(s.Pos, ShopRules.StationRoadM, out _)) { st.NoRoad++; continue; }
                bool mapped = ShopRules.MappedCanopy(s, f.Buildings, out var canopy);
                if (!mapped && !ShopRules.GeneratedCanopy(s, roads, houses, out canopy)) { st.NoRoom++; canopy = default; }
                else if (mapped) st.MappedCanopies++;
                else { st.GeneratedCanopies++; if (st.At.Count < 4) st.At.Add(canopy.Centre); }
                st.Stations++;
                bool hasCanopy = canopy.HalfLength > 0;
                bool closed = Closed(s.Hours, local, st);
                var ax = new float3((float)canopy.Axis.x, 0, (float)canopy.Axis.y);
                var az = new float3(-ax.z, 0, ax.x);
                var islandAxis = canopy.Axis;
                var islands = hasCanopy ? ShopRules.Islands(canopy, roads, mapped ? ShopRules.Without(houses, canopy) : houses, out islandAxis) : new List<Utm33>();
                var iax = new float3((float)islandAxis.x, 0, (float)islandAxis.y);
                var iaz = new float3(-iax.z, 0, iax.x);
                float islandHalf = hasCanopy ? (math.abs(math.dot(islandAxis, canopy.Axis)) > 0.5 ? canopy.HalfLength : canopy.HalfDepth) : 0f;
                if (hasCanopy && !mapped)
                {
                    float baseY = float.MinValue;
                    foreach (var p in ShopRules.Footprint(canopy, 0)) baseY = math.max(baseY, world.Ground(p));
                    float y0 = baseY + ShopRules.CanopyClear;
                    var c = Local(canopy.Centre, y0);
                    var size = new float3(canopy.HalfLength * 2, ShopRules.CanopySlab, canopy.HalfDepth * 2);
                    m.Box(c, size, ax, az, Under, true);
                    var band = Face(ShopRules.CanopyBand(ShopBrands.Of(s.Brand, s.Name)));
                    if (band != null)
                    {
                        var mid = c + up * (ShopRules.CanopySlab / 2);
                        float e = 0.01f;
                        m.Face(band, mid + az * (canopy.HalfDepth + e), az, canopy.HalfLength * 2, ShopRules.CanopySlab, true, closed);
                        m.Face(band, mid - az * (canopy.HalfDepth + e), -az, canopy.HalfLength * 2, ShopRules.CanopySlab, true, closed);
                        m.Face(band, mid + ax * (canopy.HalfLength + e), ax, canopy.HalfDepth * 2, ShopRules.CanopySlab, true, closed);
                        m.Face(band, mid - ax * (canopy.HalfLength + e), -ax, canopy.HalfDepth * 2, ShopRules.CanopySlab, true, closed);
                    }
                    // posts: one in the middle of each island (none on a road: the islands are clear of them)
                    foreach (var isl in islands)
                    {
                        float g = world.Ground(isl);
                        m.Box(Local(isl, g), new float3(0.35f, y0 - g, 0.35f), iax, iaz, Steel);
                        st.Solids.Add(new SightSolid { Shape = PropShape.Box, Pos = Local(isl, g + (y0 - g) / 2), Size = new float3(0.35f, y0 - g, 0.35f), Yaw = Yaw(iax) });
                    }
                    foreach (var p in ShopRules.Footprint(canopy, ShopRules.HouseClear)) if (!SightRules.ClearOfHouses(houses, p, 0)) st.CanopiesInHouses++;
                    if (roads.Nearest(canopy.Centre, ShopRules.StationRoadM, out var rh)) Forecourt(s, canopy, rh, world, roads, houses, m, st, origin, Face, closed);
                }
                else if (mapped && ShopRules.OwnRoof(s, canopy.Roof) && edged.Add(canopy.Roof.Id))
                    MappedBand(canopy.Roof, world.BuildingsAt(canopy.Centre) ?? set, Face(s.Id == EspaBolleland.Station ? EspaBolleland.RoofEdge() : ShopRules.CanopyBand(ShopBrands.Of(s.Brand, s.Name))), closed || s.Id == EspaBolleland.Station, origin, m, st);
                if (s.Id == EspaBolleland.Station) EspaBolleland.Build(set, canopy, world, m, st, origin, Face);
                foreach (var isl in islands)
                {
                    float g = world.Ground(isl);
                    float len = math.min(ShopRules.IslandLength, islandHalf * 2 - 1f);
                    m.Box(Local(isl, g), new float3(len, ShopRules.IslandKerb, ShopRules.IslandWidth), iax, iaz, Kerb);
                    foreach (var sgn in new[] { -1f, 1f })
                    {
                        var pp = Local(isl, g) + iax * sgn * (len / 2 - 0.9f);
                        m.Box(pp + up * ShopRules.IslandKerb, ShopRules.PumpSize, iax, iaz, PumpBody);
                        m.Box(pp + up * (ShopRules.IslandKerb + ShopRules.PumpSize.y), new float3(ShopRules.PumpSize.x + 0.04f, 0.12f, ShopRules.PumpSize.z + 0.04f), iax, iaz, Dark);
                        if (s.Id == EspaBolleland.Station) EspaBolleland.PumpSkirt(m, pp + up * ShopRules.IslandKerb, iax, iaz);
                        var foot = new Utm33(origin.E + pp.x, origin.N + pp.z);
                        st.Solids.Add(new SightSolid { Shape = PropShape.Box, Pos = pp + up * (ShopRules.IslandKerb + ShopRules.PumpSize.y / 2), Size = new float3(ShopRules.PumpSize.x, ShopRules.PumpSize.y, ShopRules.PumpSize.z), Yaw = Yaw(iax) });
                        st.Placed.Add((foot, 0.55f));
                    }
                    st.Islands++;
                }
                if (s.Id == EspaBolleland.Station ? EspaBolleland.Pylon(out var pf, out var along) : ShopRules.Pylon(s, roads, houses, canopy, out pf, out along))
                {
                    float g = world.Ground(pf);
                    var pal = new float3((float)along.x, 0, (float)along.y);
                    var across = new float3(-pal.z, 0, pal.x);
                    var sz = ShopRules.PylonSize;
                    var foot = Local(pf, g);
                    m.Box(foot, new float3(sz.x, sz.z, sz.y), across, pal, Dark);
                    bool el = false;
                    foreach (var o in f.Shops)
                        if (o.Kind == ShopKind.Charging && math.distance(new double2(o.Pos.E, o.Pos.N), new double2(s.Pos.E, s.Pos.N)) < ShopRules.SameStationM) { el = true; break; }
                    var face = Face(ShopRules.PylonFace(s, el));
                    if (face != null)
                    {
                        var fc = foot + up * (0.6f + (sz.z - 0.6f) / 2 - 0.05f);
                        m.Face(face, fc + pal * (sz.y / 2 + 0.005f), pal, sz.x - 0.12f, sz.z - 0.7f, true, closed);
                        m.Face(face, fc - pal * (sz.y / 2 + 0.005f), -pal, sz.x - 0.12f, sz.z - 0.7f, true, closed);
                    }
                    st.Solids.Add(new SightSolid { Shape = PropShape.Box, Pos = foot + up * (sz.z / 2), Size = new float3(sz.x, sz.z, sz.y), Yaw = Yaw(across) });
                    st.Placed.Add((pf, sz.x / 2));
                    st.Pylons++;
                }
            }

            // ---- EV chargers
            foreach (var s in f.Shops)
            {
                if (s.Kind != ShopKind.Charging || !bounds.Contains(s.Pos)) continue;
                if (!ShopRules.ChargerFits(s.Pos, roads, houses)) continue;
                float g = world.Ground(s.Pos);
                float yaw = SightRules.Hash(s.Id) * 6.2832f;
                var cax = new float3(math.cos(yaw), 0, math.sin(yaw)); var caz = new float3(-cax.z, 0, cax.x);
                var foot = Local(s.Pos, g);
                m.Box(foot, new float3(0.45f, 1.6f, 0.3f), cax, caz, ChargerBody);
                m.Box(foot + new float3(0, 1.2f, 0) + caz * 0.16f, new float3(0.3f, 0.25f, 0.02f), cax, caz, new Color(0.25f, 0.75f, 0.45f, 0f));
                st.Solids.Add(new SightSolid { Shape = PropShape.Box, Pos = foot + up * 0.8f, Size = new float3(0.45f, 1.6f, 0.3f), Yaw = Yaw(cax) });
                st.Placed.Add((s.Pos, 0.3f));
                st.Chargers++;
            }

            // ---- shop signs on the shopfronts, nearest the camera first while the budget lasts
            if (set == null || set.ShopSigns.Count == 0) return;
            var order = new List<(double d, ShopFrontSign s)>(set.ShopSigns.Count);
            foreach (var sg in set.ShopSigns)
            {
                var mid = (sg.A + sg.B) / 2;
                var p = new Utm33(origin.E + mid.x, origin.N + mid.z);
                order.Add((math.distance(new double2(p.E, p.N), new double2(focus.E, focus.N)), sg));
            }
            order.Sort((a, b) => a.d.CompareTo(b.d));
            foreach (var (_, sg) in order)
            {
                var names = sg.Names.Split('\n');
                var hours = (sg.Hours ?? "").Split('\n');
                var brands = (sg.Brands ?? "").Split('\n');
                float wall = math.distance(sg.A.xz, sg.B.xz);
                float part = wall / names.Length;
                var dir = math.normalizesafe(sg.B - sg.A);
                var n = new float3(sg.Out.x, 0, sg.Out.y);
                for (int i = 0; i < names.Length; i++)
                {
                    if (st.Signs >= signBudget) { st.SignsOverBudget++; continue; }
                    string text = ShopRules.SignText(names[i], i < brands.Length ? brands[i] : null, part);
                    float len = ShopRules.SignLength(text, part);
                    if (len < 1f) continue;
                    var c = sg.A + dir * (part * (i + 0.5f)) + n * 0.06f;
                    m.Box(c - n * 0.06f - new float3(0, ShopRules.SignHeight / 2 + 0.02f, 0), new float3(len + 0.04f, ShopRules.SignHeight + 0.04f, 0.12f), dir, n, Dark);
                    var face = Face(ShopRules.ShopSign(text, len, ShopBrands.Of(i < brands.Length ? brands[i] : null, names[i])));
                    if (face == null && acquire != null) st.NoFace++;   // the atlas is full: the plate without its name
                    m.Face(face, c + n * 0.003f, n, len, ShopRules.SignHeight, true, Closed(i < hours.Length ? hours[i] : null, local, st));
                    st.Signs++;
                }
            }
        }

        /// <summary>
        /// The chain's lit edge round a mapped canopy (owner 2026-12-27; the grey slab is Buildings.AddCanopy's): the generated canopy's band (<see cref="ShopRules.CanopyBand"/>)
        /// on every side of the roof's outline from the slab's underside up, its back closed. Nothing where the houses did not draw the roof.
        /// </summary>
        static void MappedBand(Building roof, BuildingSet set, SignAtlas.Face band, bool closed, Utm33 origin, ShopMesh m, ShopStats st)
        {
            var drawn = set?.Landmarks.Find(p => p.Id == roof.Id);
            if (band == null || drawn == null) return;
            var ring = new List<float2>(roof.Polygon.Count);
            foreach (var p in roof.Polygon) ring.Add(new float2((float)(p.E - origin.E), (float)(p.N - origin.N)));
            float turn = Geometry2D.SignedArea2(ring) > 0 ? 1f : -1f, y = drawn.Top - Buildings.CanopySlab + ShopRules.CanopySlab / 2;
            for (int i = 0; i < ring.Count; i++)
            {
                float2 a = ring[i], b = ring[(i + 1) % ring.Count], e = b - a;
                float len = math.length(e);
                if (len < 0.3f) continue;
                var n = new float3(e.y, 0, -e.x) / len * turn;   // outward
                var c = new float3((a.x + b.x) / 2, y, (a.y + b.y) / 2);
                m.Face(band, c + n * 0.01f, n, len, ShopRules.CanopySlab, true, closed);
                float3 x = new float3(e.x, 0, e.y) / 2, h = new float3(0, ShopRules.CanopySlab / 2, 0);
                m.Quad(-1, c - x - h, c + x - h, c + x + h, c - x + h, -n, Under, Vector2.zero, Vector2.zero, Vector2.zero, Vector2.zero);
            }
            st.MappedBands++;
        }

        internal static float Yaw(float3 ax) => math.atan2(ax.z, ax.x) * -1f;

        /// <summary>Closed now by the mapped opening hours (counted); unknown hours: open (lit every night).</summary>
        static bool Closed(string hours, DateTime local, ShopStats st)
        {
            if (local == default) return false;
            var open = Rally.Geo.OpeningHours.Open(hours, local);
            if (open == null) return false;
            st.HoursKnown++;
            if (open.Value) return false;
            st.Closed++;
            return true;
        }

        static readonly Color Asphalt = new Color(0.21f, 0.21f, 0.22f, 0f), KioskWall = new Color(0.86f, 0.85f, 0.82f, 0f), Glass = new Color(0.12f, 0.16f, 0.2f, 0f);

        /// <summary>
        /// A generated canopy's forecourt (owner 2026-12-21): asphalt cells from the road's edge to <see cref="ShopRules.ApronMargin"/> m beyond the
        /// canopy (and the kiosk), each only where clear of every road and house (nothing over a road), following the ground; a kiosk behind the
        /// canopy where no house stands near.
        /// </summary>
        static void Forecourt(ShopPlace s, ShopRules.Canopy canopy, RoadHit hit, IShopWorld world, IRoadQuery roads, List<FootprintBox> houses, ShopMesh m, ShopStats st,
            Utm33 origin, Func<SignDesign, SignAtlas.Face> face, bool closed)
        {
            var t = math.normalizesafe(hit.Tangent);
            var away = new double2(-t.y, t.x);
            var c0 = new double2(canopy.Centre.E, canopy.Centre.N);
            if (math.dot(c0 - hit.Point, away) < 0) away = -away;
            bool kiosk = ShopRules.Kiosk(canopy, hit, roads, houses, out var k);
            double u0 = double.MaxValue, u1 = double.MinValue, v1 = double.MinValue;
            void Grow(ShopRules.Canopy b) { foreach (var p in ShopRules.Footprint(b, 0)) { var d = new double2(p.E, p.N) - hit.Point; double u = math.dot(d, t), v = math.dot(d, away); u0 = math.min(u0, u); u1 = math.max(u1, u); v1 = math.max(v1, v); } }
            Grow(canopy);
            if (kiosk) Grow(new ShopRules.Canopy { Centre = k.Centre, Axis = k.Axis, HalfLength = k.HalfLength, HalfDepth = 0.1f });
            u0 -= ShopRules.ApronMargin; u1 += ShopRules.ApronMargin; v1 += kiosk ? 0 : ShopRules.ApronMargin;
            double v0 = hit.Half + RoadConstants.ShoulderOf(hit.Half);   // from the shoulder's edge
            float cell = ShopRules.ApronCell;
            int nu = (int)math.ceil((u1 - u0) / cell), nv = (int)math.ceil((v1 - v0) / cell);
            if (nu <= 0 || nv <= 0 || nu * nv > 900) return;
            Utm33 P(double u, double v) { var q = hit.Point + t * u + away * v; return new Utm33(q.x, q.y); }
            float3 L(Utm33 p) => new float3((float)(p.E - origin.E), world.Ground(p) + 0.05f, (float)(p.N - origin.N));
            var up = new float3(0, 1, 0);
            Vector2 z = Vector2.zero;
            int cells = 0;
            for (int i = 0; i < nu; i++)
                for (int j = 0; j < nv; j++)
                {
                    double ua = u0 + i * cell, va = v0 + j * cell, ub = math.min(u1, ua + cell), vb = math.min(v1, va + cell);
                    var mid = P((ua + ub) / 2, (va + vb) / 2);
                    if (!SightRules.ClearOfRoads(roads, mid, 0.2f) && j > 0) continue;   // the first row joins the road's edge
                    if (!SightRules.ClearOfHouses(houses, mid, 0)) continue;
                    bool onRoad = false;
                    foreach (var q in new[] { P(ua, va), P(ub, va), P(ub, vb), P(ua, vb) })
                        if (roads.Nearest(q, 30, out var h2) && h2.Distance < h2.Half && h2.Id != hit.Id) onRoad = true;
                    if (onRoad) continue;
                    m.Quad(-1, L(P(ua, va)), L(P(ub, va)), L(P(ub, vb)), L(P(ua, vb)), up, Asphalt, z, z, z, z);
                    cells++;
                }
            if (cells == 0) return;
            st.Forecourts++;
            if (!kiosk) return;
            float g = float.MinValue;
            foreach (var p in ShopRules.Footprint(k, 0)) g = math.max(g, world.Ground(p));
            var kx = new float3((float)k.Axis.x, 0, (float)k.Axis.y);
            var kz = new float3((float)away.x, 0, (float)away.y);
            var sz = ShopRules.KioskSize;
            var foot = new float3((float)(k.Centre.E - origin.E), g - 0.3f, (float)(k.Centre.N - origin.N));
            m.Box(foot, new float3(sz.x, sz.y + 0.3f, sz.z), kx, kz, KioskWall);
            m.Box(foot + up * (sz.y + 0.3f), new float3(sz.x + 0.3f, 0.3f, sz.z + 0.3f), kx, kz, Asphalt);   // the flat roof's edge
            var front = foot - kz * (sz.z / 2 + 0.02f);
            m.Box(front + up * 0.3f, new float3(sz.x * 0.7f, 2.3f, 0.04f), kx, kz, Glass);   // the shop window toward the pumps
            var name = s.SignText;
            if (name != null)
            {
                var plate = face(ShopRules.ShopSign(name, ShopRules.SignLength(name, sz.x), ShopBrands.Of(s.Brand, s.Name)));
                m.Face(plate, front + up * (sz.y - 0.15f) - kz * 0.01f, -kz, ShopRules.SignLength(name, sz.x), ShopRules.SignHeight, true, closed);
            }
            st.Solids.Add(new SightSolid { Shape = PropShape.Box, Pos = foot + up * ((sz.y + 0.3f) / 2), Size = new float3(sz.x, sz.y + 0.3f, sz.z), Yaw = Yaw(kx) });
            st.Placed.Add((k.Centre, sz.z / 2));
            st.Kiosks++;
        }

        void Release(Tile t)
        {
            if (colliders != null) foreach (var h in t.Handles) colliders.Release(h);
            t.Handles.Clear();
        }

        void Destroy(Tile t)
        {
            if (t.Go != null) RallyObjects.Destroy(t.Go);
            if (t.Mesh != null) RallyObjects.Destroy(t.Mesh);
            foreach (var f in t.Faces) atlas?.Release(f);
            t.Faces.Clear();
            t.Go = null; t.Mesh = null;
        }

        /// <summary>Pooled colliders (layer Props) for the solids within <see cref="ColliderRadius"/> of the car, nearest first, five times a second.</summary>
        public void UpdateColliders(float3 carWorld)
        {
            if (colliders == null || Time.realtimeSinceStartup < nextColliderUpdate) return;
            nextColliderUpdate = Time.realtimeSinceStartup + 0.2f;
            nearSolids.Clear();
            foreach (var kv in tiles)
            {
                var t = kv.Value;
                Release(t);
                var o = (float3)FloatingOrigin.ToWorld(kv.Key.Origin, 0);
                foreach (var s in t.Stats.Solids)
                {
                    var w = o + s.Pos;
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
                    if (!warnedFull) { warnedFull = true; RallyLog.Warn($"shops: collider pool full, solids beyond {math.sqrt(d2):0} m have no collision (nearest first)"); }
                    break;
                }
                t.Handles.Add(h);
            }
        }

        public void Dispose()
        {
            foreach (var t in tiles.Values) { Release(t); Destroy(t); }
            tiles.Clear();
            if (plain != null) RallyObjects.Destroy(plain);
        }
    }

    /// <summary><see cref="IShopWorld"/> over the game's world.</summary>
    public sealed class TileShopWorld : IShopWorld, IDisposable
    {
        readonly TileWorld world;
        readonly TileVergeWorld verge;
        public TileShopWorld(TileWorld world, SignLayer signs, LightLayer lights) { this.world = world; verge = new TileVergeWorld(world, signs, lights); }
        public Features FeaturesAt(Utm33 p) => world.FeaturesAt(p);
        public BuildingSet BuildingsAt(Utm33 p) => world.BuildingsAt(p);
        public float Ground(Utm33 p) => verge.Ground(p);
        public IRoadQuery Roads => world.Roads;
        public void Houses(Bounds25833 bounds, List<FootprintBox> output) => verge.Houses(bounds, output);
        public void Dispose() => verge.Dispose();
    }
}
