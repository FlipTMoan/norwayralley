using System;
using System.Collections.Generic;
using Rally.Core;
using Rally.Geo;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;

namespace Rally.World
{
    /// <summary>
    /// Christmas decorations on the houses (owner 2026-12-11: "In december, add some christmas lights in some windows, as well as
    /// light decorated spruce trees in a few gardens (close to houses)"; plan_20261211_christmas_lights). Both show only in the
    /// season (<see cref="ChristmasSeason"/>) and burn only after dark (shader global <c>_Xmas</c> = (season, darkness)).
    /// <list type="bullet">
    /// <item>Window candles: a home's walls carry a variant in Rally/House's face code (<see cref="WindowVariant"/>, + 2048 × v);
    /// the shader draws an adventsstake or an adventsstjerne in some of its windows (a per-window hash).</item>
    /// <item>Garden spruces: a few detached houses get a 2–4 m spruce in the garden (<see cref="PlaceSpruces"/>), covered in
    /// string lights (Rally/GardenSpruce: bulbs drawn in the fragment shader, an additive light pool on the ground). One mesh per
    /// tile, a child of the houses object; on the drawn ground through TerrainGround.hlsl, so carves and fine tiles need no
    /// rebuild. The objects are only active in the season (<see cref="Sync"/>). No colliders (they stand in gardens).</item>
    /// </list>
    /// Everything is a pure function of the OSM id, so a friend's room and the next visit see the same houses decorated.
    /// </summary>
    public static class ChristmasDecor
    {
        /// <summary>Share of houses (detached, terraced, farmhouses) with candles or a star in some windows. Apartment blocks always
        /// have some (each flat is a home; the shader decorates fewer of their windows).</summary>
        public const float HomeShare = 0.2f;
        /// <summary>Share of detached houses and farmhouses that want a lit spruce in the garden (some find no place for it).</summary>
        public const float SpruceShare = 0.08f;
        /// <summary>The spruce's trunk from the house's outline box (m).</summary>
        public const float SpruceMinM = 3f, SpruceMaxM = 10f;
        /// <summary>Clearance of the crown from any other house box and from a road's shoulder (m).</summary>
        public const float HouseClearM = 1f, RoadClearM = 1.5f;
        /// <summary>Steepest ground for a garden tree (rise per metre) and the band along the tile's edge left out (the houses of the
        /// next tile are not known here).</summary>
        public const float MaxSlope = 0.35f, EdgeBandM = 15f;
        public const float MinHeight = 2f, MaxHeight = 4f;
        /// <summary>The crown's radius at its foot per metre of height (a young Norway spruce, narrow).</summary>
        public const float CrownRatio = 0.34f;
        /// <summary>Share of spruces with coloured bulbs (the others warm white).</summary>
        public const float MulticolourShare = 0.25f;

        static float Hash(long id, ulong salt) => new RallyRandom((ulong)id * 0x9E3779B97F4A7C15UL ^ salt).NextFloat();

        public static bool IsHome(HouseKind k) => k == HouseKind.Detached || k == HouseKind.Terraced || k == HouseKind.Farmhouse;
        public static bool IsBlock(HouseKind k) => k == HouseKind.SmallApartments || k == HouseKind.LargeApartments;

        /// <summary>
        /// The face code's Christmas variant (House.shader): 0 none (offices, shops, barns, sheds, cabins, churches and 80 % of the
        /// houses), 1 … 3 a decorated house, 4 … 7 an apartment block. The shader seeds its window picks with it.
        /// </summary>
        public static int WindowVariant(long osmId, HouseKind kind)
        {
            if (IsBlock(kind)) return 4 + (int)(Hash(osmId, 0xA11CE5UL) * 4f) % 4;
            if (!IsHome(kind) || Hash(osmId, 0xC4A2D1E5UL) >= HomeShare) return 0;
            return 1 + (int)(Hash(osmId, 0xA11CE5UL) * 3f) % 3;
        }

        /// <summary>Whether a house wants a lit spruce in its garden (detached houses and farmhouses, <see cref="SpruceShare"/>).</summary>
        public static bool WantsSpruce(long osmId, HouseKind kind)
            => (kind == HouseKind.Detached || kind == HouseKind.Farmhouse) && Hash(osmId, 0x5B2C3E7UL) < SpruceShare;

        /// <summary>One garden spruce: trunk foot (tile-local E/N, ground height then), height, seed (0..1, also its order of
        /// going up through Advent and down after Epiphany) and coloured bulbs.</summary>
        public struct Spruce
        {
            /// <summary>The trunk's foot and the nearest road point within 30 m (the foot when none), tile-local E/N.</summary>
            public float2 Pos, Road;
            public float Ground, Height, Seed;
            public bool Multicolour;
        }

        /// <summary>
        /// Places the spruces of the houses that want one (<paramref name="houses"/>: index into <paramref name="boxes"/> and OSM id).
        /// A spot is tried towards the nearest road first (a front garden, seen from the car), then round the house: 3–10 m from its
        /// outline box, the crown clear of every other house box by <see cref="HouseClearM"/> and of any road's shoulder by
        /// <see cref="RoadClearM"/> (driveways are service roads), not on a steep slope, not in the fjord, and not in the
        /// <see cref="EdgeBandM"/> along the tile's edge. A house without such a spot gets none.
        /// </summary>
        public static void PlaceSpruces(List<(int index, long id)> houses, List<FootprintBox> boxes, TileKey key, IRoadQuery roads,
            Func<Utm33, float> ground, Func<Utm33, float> slope, List<Spruce> output)
        {
            if (houses.Count == 0) return;
            var origin = key.Origin;
            // Houses by 32 m cell for the clearance test.
            const float Cell = 32f;
            var grid = new Dictionary<int2, List<int>>();
            for (int i = 0; i < boxes.Count; i++)
            {
                var b = boxes[i];
                float r = math.max(b.HalfLength, b.HalfWidth);
                var lo = (int2)math.floor(((float2)(b.Centre - new double2(origin.E, origin.N)) - r) / Cell);
                var hi = (int2)math.floor(((float2)(b.Centre - new double2(origin.E, origin.N)) + r) / Cell);
                for (int y = lo.y; y <= hi.y; y++)
                    for (int x = lo.x; x <= hi.x; x++)
                    {
                        var k = new int2(x, y);
                        if (!grid.TryGetValue(k, out var l)) grid[k] = l = new List<int>(4);
                        l.Add(i);
                    }
            }
            foreach (var (index, id) in houses)
            {
                var box = boxes[index];
                float2 c = (float2)(box.Centre - new double2(origin.E, origin.N));
                float2 u = new float2(math.sin(box.Yaw), math.cos(box.Yaw)), v = new float2(-u.y, u.x);
                float height = MinHeight + (MaxHeight - MinHeight) * Hash(id, 0x7E1A1UL);
                float crown = height * CrownRatio;
                float gap = SpruceMinM + (SpruceMaxM - 2f - SpruceMinM) * Hash(id, 0x9A9UL);   // 3–8 m off the wall
                float2 first = new float2(math.cos(Hash(id, 0xD12UL) * 6.2832f), math.sin(Hash(id, 0xD12UL) * 6.2832f));
                if (roads != null && roads.Nearest(origin + (double2)c, 60, out var near))
                {
                    var toRoad = (float2)(near.Point - new double2(origin.E, origin.N)) - c;
                    if (math.lengthsq(toRoad) > 1e-4f) first = math.normalize(toRoad);
                }
                for (int attempt = 0; attempt < 8; attempt++)
                {
                    // towards the road, then ±40°, ±80°, ±120°, 180°
                    float turn = (attempt + 1) / 2 * 0.698f * (attempt % 2 == 0 ? 1 : -1);
                    float2 dir = new float2(first.x * math.cos(turn) - first.y * math.sin(turn), first.x * math.sin(turn) + first.y * math.cos(turn));
                    float support = math.abs(math.dot(dir, u)) * box.HalfLength + math.abs(math.dot(dir, v)) * box.HalfWidth;
                    float2 p = c + dir * (support + gap);
                    float own = BoxDistance(p, c, u, v, box.HalfLength, box.HalfWidth);
                    if (own < SpruceMinM || own > SpruceMaxM || own < crown + HouseClearM) continue;
                    if (p.x < EdgeBandM || p.y < EdgeBandM || p.x > key.SizeM - EdgeBandM || p.y > key.SizeM - EdgeBandM) continue;
                    if (!ClearOfHouses(p, crown + HouseClearM, index, boxes, grid, Cell, origin)) continue;
                    var pu = origin + (double2)p;
                    var road = p;
                    if (roads != null && roads.Nearest(pu, 30, out var hit))
                    {
                        if (hit.Distance < hit.Half + RoadConstants.ShoulderOf(hit.Half) + RoadClearM + crown) continue;
                        road = (float2)(hit.Point - new double2(origin.E, origin.N));
                    }
                    float g = ground(pu);
                    if (g < 0.8f || slope(pu) > MaxSlope) continue;
                    output.Add(new Spruce { Pos = p, Road = road, Ground = g, Height = height, Seed = Hash(id, 0x5EEDUL), Multicolour = Hash(id, 0xC0105UL) < MulticolourShare });
                    break;
                }
            }
        }

        /// <summary>Distance from a point to an oriented box (centre, unit axes, half sizes); 0 inside.</summary>
        public static float BoxDistance(float2 p, float2 c, float2 u, float2 v, float hu, float hv)
        {
            float2 d = p - c;
            float2 q = math.max(math.abs(new float2(math.dot(d, u), math.dot(d, v))) - new float2(hu, hv), 0f);
            return math.length(q);
        }

        static bool ClearOfHouses(float2 p, float clear, int own, List<FootprintBox> boxes, Dictionary<int2, List<int>> grid, float cell, Utm33 origin)
        {
            var k0 = (int2)math.floor((p - clear) / cell); var k1 = (int2)math.floor((p + clear) / cell);
            for (int y = k0.y; y <= k1.y; y++)
                for (int x = k0.x; x <= k1.x; x++)
                {
                    if (!grid.TryGetValue(new int2(x, y), out var list)) continue;
                    foreach (int i in list)
                    {
                        if (i == own) continue;
                        var b = boxes[i];
                        float2 c = (float2)(b.Centre - new double2(origin.E, origin.N));
                        float2 u = new float2(math.sin(b.Yaw), math.cos(b.Yaw)), v = new float2(-u.y, u.x);
                        if (BoxDistance(p, c, u, v, b.HalfLength, b.HalfWidth) < clear) return false;
                    }
                }
            return true;
        }

        /// <summary>The log line: how many, and where the first few stand (lat, lon; for test links).</summary>
        public static string Describe(List<Spruce> spruces, TileKey key)
        {
            var sb = new System.Text.StringBuilder();
            sb.Append(spruces.Count).Append(" garden spruces (Christmas season), first at (tree / nearest road)");
            for (int i = 0; i < spruces.Count && i < 6; i++)
            {
                var ll = Proj.ToLatLon(key.Origin + (double2)spruces[i].Pos);
                var rl = Proj.ToLatLon(key.Origin + (double2)spruces[i].Road);
                sb.Append(FormattableString.Invariant($" {ll.Lat:0.000000},{ll.Lon:0.000000}/{rl.Lat:0.000000},{rl.Lon:0.000000}"));
            }
            return sb.ToString();
        }

        // ---- mesh ----
        // Rally/GardenSpruce vertex layout: POSITION tile-local (y = the ground then + height over it, for the bounds),
        // UV0 = (arc metres round the crown, metres up the tree, part: 0 crown / 0.5 crown underside / 1 trunk / 2 light pool, height
        // over the ground; on the pool xy = the disc's coordinates −1 … 1), UV1 = (trunk foot x, z tile-local, seed, multicolour).
        const int Sides = 10, Tiers = 5, PoolRim = 16;
        public const float PoolRadiusPerHeight = 1.1f;
        /// <summary>The pool over the drawn ground at its vertices: the ground bulges between them (the first pool, 6 cm up, was mostly under the snow).</summary>
        const float PoolLift = 0.2f;

        public static Mesh BuildMesh(List<Spruce> spruces)
        {
            if (spruces.Count == 0) return null;
            var pos = new List<Vector3>(spruces.Count * 200); var nrm = new List<Vector3>(spruces.Count * 200);
            var uv0 = new List<Vector4>(spruces.Count * 200); var uv1 = new List<Vector4>(spruces.Count * 200);
            var idx = new List<int>(spruces.Count * 600); var poolIdx = new List<int>(spruces.Count * PoolRim * 3);
            foreach (var s in spruces) AddSpruce(s, pos, nrm, uv0, uv1, idx, poolIdx);
            var mesh = new Mesh { name = "Garden spruces", indexFormat = pos.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            mesh.SetVertices(pos); mesh.SetNormals(nrm); mesh.SetUVs(0, uv0); mesh.SetUVs(1, uv1);
            mesh.subMeshCount = 2;   // 0: the trees (Rally/GardenSpruce), 1: their light pools (Rally/GardenSprucePool, after the ground)
            mesh.SetTriangles(idx, 0, false);
            mesh.SetTriangles(poolIdx, 1, false);
            mesh.RecalculateBounds();
            var b = mesh.bounds; b.Expand(new Vector3(2f, 12f, 2f)); mesh.bounds = b;   // the ground under each may differ a little after carves
            return mesh;
        }

        static void AddSpruce(Spruce s, List<Vector3> pos, List<Vector3> nrm, List<Vector4> uv0, List<Vector4> uv1, List<int> idx, List<int> poolIdx)
        {
            var rnd = new RallyRandom((ulong)(s.Seed * 16777216f) + 1);
            var root = new Vector4(s.Pos.x, s.Pos.y, s.Seed, s.Multicolour ? 1 : 0);
            float H = s.Height, R = H * CrownRatio, yaw = rnd.NextFloat() * 6.2832f;
            void V(float3 p, float3 n, Vector4 a)
            {
                pos.Add(new Vector3(s.Pos.x + p.x, s.Ground + p.y, s.Pos.y + p.z)); nrm.Add(math.normalizesafe(n, new float3(0, 1, 0)));
                uv0.Add(new Vector4(a.x, a.y, a.z, p.y)); uv1.Add(root);
            }
            float2 Dir(int i) { float a = yaw + i * 6.2832f / Sides; return new float2(math.cos(a), math.sin(a)); }
            // Trunk: 8 cm, from under the ground to the lowest whorl.
            int t0 = pos.Count;
            for (int i = 0; i <= Sides; i++)
            {
                var d = Dir(i);
                V(new float3(d.x * 0.07f, -0.4f, d.y * 0.07f), new float3(d.x, 0, d.y), new Vector4(0, -0.4f, 1, 0));
                V(new float3(d.x * 0.05f, 0.6f, d.y * 0.05f), new float3(d.x, 0, d.y), new Vector4(0, 0.6f, 1, 0));
            }
            for (int i = 0; i < Sides; i++) { int a = t0 + 2 * i; Quad(idx, a, a + 2, a + 3, a + 1); }
            // Crown: overlapping whorl skirts, each a cone from near the stem down and out to a jagged, drooping rim, and a shallow
            // underside back to the stem. The skirts shrink to the top; the last ends in the leader.
            float bottom = 0.35f;
            for (int k = 0; k < Tiers; k++)
            {
                float f0 = (float)k / Tiers, f1 = (float)(k + 1) / Tiers;
                float yRim = bottom + (H - bottom) * f0 * 0.97f;
                float yTop = k == Tiers - 1 ? H : bottom + (H - bottom) * (f1 + 0.08f);
                float rRim = R * (1f - f0 * 0.82f) * (0.92f + 0.12f * rnd.NextFloat());
                float rTop = k == Tiers - 1 ? 0.01f : R * 0.12f * (1f - f1);
                float slant = math.atan2(rRim - rTop, yTop - yRim);
                int s0 = pos.Count;
                for (int i = 0; i <= Sides; i++)
                {
                    var d = Dir(i);
                    float jag = i % 2 == 0 ? 1f : 0.8f;
                    float rr = rRim * jag, droop = (i % 2 == 0 ? 0.06f : 0f) * H;
                    float arcRim = (float)i / Sides * 6.2832f * rRim, arcTop = (float)i / Sides * 6.2832f * math.max(rTop, 0.05f);
                    var n = new float3(d.x * math.cos(slant), math.sin(slant), d.y * math.cos(slant));
                    V(new float3(d.x * rr, yRim - droop, d.y * rr), n, new Vector4(arcRim, yRim - droop, 0, 0));
                    V(new float3(d.x * rTop, yTop, d.y * rTop), n, new Vector4(arcTop, yTop, 0, 0));
                    V(new float3(d.x * R * 0.08f, yRim + 0.12f * H / Tiers, d.y * R * 0.08f), new float3(0, -1, 0), new Vector4(0, 0, 0.5f, 0));
                    V(new float3(d.x * rr, yRim - droop, d.y * rr), new float3(d.x * 0.3f, -1, d.y * 0.3f), new Vector4(0, 0, 0.5f, 0));
                }
                for (int i = 0; i < Sides; i++)
                {
                    int a = s0 + 4 * i, b = a + 4;
                    Quad(idx, a, b, b + 1, a + 1);          // outer skirt, facing out and up
                    Quad(idx, a + 3, a + 2, b + 2, b + 3);  // underside, facing down and in
                }
            }
            // The light pool: a disc on the ground, its own ground height per vertex (UV0.z = 2, xy = disc coordinates).
            int p0 = pos.Count;
            float pr = H * PoolRadiusPerHeight;
            V(new float3(0, PoolLift, 0), new float3(0, 1, 0), new Vector4(0, 0, 2, 0));
            for (int i = 0; i < PoolRim; i++)
            {
                float a = i * 6.2832f / PoolRim;
                V(new float3(math.cos(a) * pr, PoolLift, math.sin(a) * pr), new float3(0, 1, 0), new Vector4(math.cos(a), math.sin(a), 2, 0));
            }
            for (int i = 0; i < PoolRim; i++) { poolIdx.Add(p0); poolIdx.Add(p0 + 1 + (i + 1) % PoolRim); poolIdx.Add(p0 + 1 + i); }
        }

        // a, b, c, d: a quad (bottom i, bottom i + 1, top i + 1, top i) of a ring wall faces out (Unity: cross(b − a, c − a) towards the viewer)
        static void Quad(List<int> idx, int a, int b, int c, int d) { idx.Add(a); idx.Add(c); idx.Add(b); idx.Add(a); idx.Add(d); idx.Add(c); }

        // ---- objects, shown in the season ----
        static readonly List<GameObject> objects = new List<GameObject>();
        static bool shown;
        static Material[] materials;

        /// <summary>The tile's spruces under its houses object (destroyed with it), active only in the season.</summary>
        public static GameObject CreateObject(Mesh mesh, Transform parent)
        {
            if (mesh == null || parent == null) return null;
            if (materials == null)
            {
                var tree = Resources.Load<Shader>("GardenSpruce/GardenSpruce"); var pool = Resources.Load<Shader>("GardenSpruce/GardenSprucePool");
                if (tree == null || !tree.isSupported || pool == null || !pool.isSupported) return null;
                materials = new[] { new Material(tree) { name = "Garden spruces" }, new Material(pool) { name = "Garden spruce light pools" } };
            }
            objects.RemoveAll(o => o == null);
            var go = new GameObject("Garden spruces");
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterials = materials; mr.shadowCastingMode = ShadowCastingMode.On; mr.receiveShadows = true;
            mesh.UploadMeshData(true);
            go.SetActive(shown);
            objects.Add(go);
            return go;
        }

        /// <summary>Every frame: the spruces are shown while the season is on (<see cref="ChristmasSeason.Amount"/> &gt; 0).</summary>
        public static void Sync(bool season)
        {
            if (season == shown) return;
            shown = season;
            objects.RemoveAll(o => o == null);
            foreach (var o in objects) o.SetActive(season);
        }
    }
}
