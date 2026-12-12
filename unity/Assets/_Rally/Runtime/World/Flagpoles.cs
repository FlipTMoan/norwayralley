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
    /// Flagpoles in the yards of some houses, and the Norwegian flag on them on flag days (owner 2026-12-12: "Some houses should have
    /// flagpoles (10%). And a Norwegian flag should be flown on Norwegian flag-days"; plan_20261212_flagpoles).
    /// <list type="bullet">
    /// <item>Who: <see cref="Share"/> of detached houses, farmhouses and cabins (never blocks, offices, shops, industry), by a salted
    /// hash of the OSM id, so a friend's room and the next visit see the same poles (<see cref="WantsPole"/>).</item>
    /// <item>Where (<see cref="Place"/>): in the yard, a few metres from the house (first towards the road's side, a front corner),
    /// clear of every other building and its own house by the flag's length, of a road's shoulder (driveways are service roads) by
    /// <see cref="RoadClearM"/>, of the Christmas garden spruces, not on steep ground, not in water and not in the tile's
    /// <see cref="EdgeBandM"/> (the houses of the next tile are not known here). A house without such a spot gets none.</item>
    /// <item>How: a white pole 6–8 m (farms 8–12 m) with a gilded knob; one mesh per tile under the houses object, drawn on the ground
    /// through TerrainGround.hlsl (Rally/Flagpole, as the garden spruces); a MeshCollider of thin prisms on layer Props.</item>
    /// <item>The flag (22:16, red with a white-edged blue cross) is drawn by the shader at the top while the global <c>_FlagUp</c> is 1
    /// (<see cref="Sync"/>, from <see cref="FlagDays.FlagUp"/>), waving in the gust field (Foliage.hlsl RallyGust); otherwise the poles
    /// are bare. Never at half-mast.</item>
    /// </list>
    /// The poles appear with their tile's houses (part of the same object, no reveal of their own, as the houses).
    /// </summary>
    public static class Flagpoles
    {
        public const float Share = 0.10f;
        /// <summary>Pole heights (m): gardens and cabins, farms.</summary>
        public const float MinHeight = 6f, MaxHeight = 8f, FarmMinHeight = 8f, FarmMaxHeight = 12f;
        /// <summary>The flag's length per metre of pole (an 8 m pole carries a ~2.4 m flag), and its 22:16 proportions.</summary>
        public const float FlagPerHeight = 0.3f, FlagAspect = 16f / 22f;
        /// <summary>Distance from the house's outline box (m): at least this, at most <see cref="MaxGapM"/> (<see cref="FarmMaxGapM"/>).</summary>
        public const float MinGapM = 3f, MaxGapM = 10f, FarmMaxGapM = 14f;
        /// <summary>The flag's clearance beyond its length from any building, the pole's from a road's shoulder and a spruce's crown (m).</summary>
        public const float FlagClearM = 0.5f, RoadClearM = 2f, SpruceClearM = 1f;
        public const float MaxSlope = 0.35f, EdgeBandM = 15f;
        /// <summary>The pole's radius at its foot and top, and the collider's half side (m).</summary>
        public const float FootRadius = 0.055f, TopRadius = 0.035f, ColliderHalf = 0.08f;

        static float Hash(long id, ulong salt) => new RallyRandom((ulong)id * 0x9E3779B97F4A7C15UL ^ salt).NextFloat();

        /// <summary>Whether a house has a flagpole: <see cref="Share"/> of detached houses, farmhouses and cabins.</summary>
        public static bool WantsPole(long osmId, HouseKind kind)
            => (kind == HouseKind.Detached || kind == HouseKind.Farmhouse || kind == HouseKind.Cabin) && Hash(osmId, 0xF1A6F1A6UL) < Share;

        /// <summary>The pole's height (m) for its house.</summary>
        public static float HeightFor(long osmId, HouseKind kind)
        {
            float h = Hash(osmId, 0x401E5UL);
            return kind == HouseKind.Farmhouse ? FarmMinHeight + (FarmMaxHeight - FarmMinHeight) * h : MinHeight + (MaxHeight - MinHeight) * h;
        }

        /// <summary>One pole: foot (tile-local E/N; ground height then), the nearest road point within 30 m (the foot when none),
        /// height, seed (0..1, the flag's phase).</summary>
        public struct Pole
        {
            public float2 Pos, Road;
            public float Ground, Height, Seed;
            public float FlagLength => Height * FlagPerHeight;
        }

        /// <summary>
        /// Places the poles of the houses that want one (<paramref name="houses"/>: index into <paramref name="boxes"/>, OSM id, kind)
        /// by the rules in the class summary; <paramref name="spruces"/> are the tile's garden spruces (may be empty).
        /// </summary>
        public static void Place(List<(int index, long id, HouseKind kind)> houses, List<FootprintBox> boxes, TileKey key, IRoadQuery roads,
            Func<Utm33, float> ground, Func<Utm33, float> slope, List<ChristmasDecor.Spruce> spruces, List<Pole> output)
        {
            if (houses.Count == 0) return;
            var origin = key.Origin;
            const float Cell = 32f;
            var grid = new Dictionary<int2, List<int>>();
            for (int i = 0; i < boxes.Count; i++)
            {
                var b = boxes[i];
                float r = math.max(b.HalfLength, b.HalfWidth);
                float2 c = (float2)(b.Centre - new double2(origin.E, origin.N));
                var lo = (int2)math.floor((c - r) / Cell); var hi = (int2)math.floor((c + r) / Cell);
                for (int y = lo.y; y <= hi.y; y++)
                    for (int x = lo.x; x <= hi.x; x++)
                    {
                        var k = new int2(x, y);
                        if (!grid.TryGetValue(k, out var l)) grid[k] = l = new List<int>(4);
                        l.Add(i);
                    }
            }
            foreach (var (index, id, kind) in houses)
            {
                var box = boxes[index];
                float2 c = (float2)(box.Centre - new double2(origin.E, origin.N));
                float2 u = new float2(math.sin(box.Yaw), math.cos(box.Yaw)), v = new float2(-u.y, u.x);
                bool farm = kind == HouseKind.Farmhouse;
                float height = HeightFor(id, kind), flag = height * FlagPerHeight;
                float minGap = math.max(MinGapM, flag + FlagClearM), maxGap = farm ? FarmMaxGapM : MaxGapM;
                float gap = minGap + (math.min(minGap + 4f, maxGap) - minGap) * Hash(id, 0x6A9UL);
                float a0 = Hash(id, 0xD1EUL) * 6.2832f;
                float2 first = new float2(math.cos(a0), math.sin(a0));
                if (roads != null && roads.Nearest(origin + (double2)c, 60, out var near))
                {
                    var toRoad = (float2)(near.Point - new double2(origin.E, origin.N)) - c;
                    if (math.lengthsq(toRoad) > 1e-4f) first = math.normalize(toRoad);
                }
                float side = Hash(id, 0x51DEUL) < 0.5f ? 1f : -1f;
                for (int attempt = 0; attempt < 12; attempt++)
                {
                    // a front corner (±35° off the road's side) first, then round the house in 30° steps
                    float turn = side * (0.61f + (attempt + 1) / 2 * 0.524f * (attempt % 2 == 0 ? 1 : -1));
                    float2 dir = new float2(first.x * math.cos(turn) - first.y * math.sin(turn), first.x * math.sin(turn) + first.y * math.cos(turn));
                    float support = math.abs(math.dot(dir, u)) * box.HalfLength + math.abs(math.dot(dir, v)) * box.HalfWidth;
                    float2 p = c + dir * (support + gap);
                    float own = ChristmasDecor.BoxDistance(p, c, u, v, box.HalfLength, box.HalfWidth);
                    if (own < minGap - 1e-3f || own > maxGap) continue;
                    if (p.x < EdgeBandM || p.y < EdgeBandM || p.x > key.SizeM - EdgeBandM || p.y > key.SizeM - EdgeBandM) continue;
                    if (!ClearOfBoxes(p, flag + FlagClearM, index, boxes, grid, Cell, origin)) continue;
                    bool clear = true;
                    foreach (var s in spruces)
                        if (math.distance(s.Pos, p) < s.Height * ChristmasDecor.CrownRatio + SpruceClearM) { clear = false; break; }
                    foreach (var q in output)
                        if (math.distance(q.Pos, p) < q.FlagLength + flag) { clear = false; break; }
                    if (!clear) continue;
                    var pu = origin + (double2)p;
                    var road = p;
                    if (roads != null && roads.Nearest(pu, 30, out var hit))
                    {
                        if (hit.Distance < hit.Half + RoadConstants.ShoulderOf(hit.Half) + RoadClearM) continue;
                        road = (float2)(hit.Point - new double2(origin.E, origin.N));
                    }
                    float g = ground(pu);
                    if (g < 0.8f || slope(pu) > MaxSlope) continue;
                    output.Add(new Pole { Pos = p, Road = road, Ground = g, Height = height, Seed = Hash(id, 0x5EEDF1AUL) });
                    break;
                }
            }
        }

        static bool ClearOfBoxes(float2 p, float clear, int own, List<FootprintBox> boxes, Dictionary<int2, List<int>> grid, float cell, Utm33 origin)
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
                        if (ChristmasDecor.BoxDistance(p, c, u, v, b.HalfLength, b.HalfWidth) < clear) return false;
                    }
                }
            return true;
        }

        /// <summary>The log line: how many of how many houses that want one, and where the first few stand (lat, lon; for test links).</summary>
        public static string Describe(List<Pole> poles, int wanted, TileKey key)
        {
            var sb = new System.Text.StringBuilder();
            sb.Append(poles.Count).Append(" flagpoles (").Append(wanted).Append(" houses want one), first at (pole / nearest road)");
            for (int i = 0; i < poles.Count && i < 6; i++)
            {
                var ll = Proj.ToLatLon(key.Origin + (double2)poles[i].Pos);
                var rl = Proj.ToLatLon(key.Origin + (double2)poles[i].Road);
                sb.Append(FormattableString.Invariant($" {ll.Lat:0.000000},{ll.Lon:0.000000}/{rl.Lat:0.000000},{rl.Lon:0.000000}"));
            }
            return sb.ToString();
        }

        // ---- meshes ----
        // Rally/Flagpole vertex layout: POSITION tile-local (y = the ground then + height over it; the flag's vertices at the pole's top,
        // the shader builds the cloth), UV0 = (u, v, part: 0 pole / 1 knob / 2 flag, height over the ground; on the flag u 0..1 from the
        // hoist to the fly and v 0..1 from the top), UV1 = (foot x, z tile-local, seed, flag length m).
        const int Sides = 6, FlagU = 12, FlagV = 4;

        /// <summary>The drawn mesh (null without poles).</summary>
        public static Mesh BuildMesh(List<Pole> poles)
        {
            if (poles.Count == 0) return null;
            int perPole = 2 * (Sides + 1) + 6 + (FlagU + 1) * (FlagV + 1);
            var pos = new List<Vector3>(poles.Count * perPole); var nrm = new List<Vector3>(poles.Count * perPole);
            var uv0 = new List<Vector4>(poles.Count * perPole); var uv1 = new List<Vector4>(poles.Count * perPole);
            var idx = new List<int>(poles.Count * (Sides * 6 + 24 + FlagU * FlagV * 6));
            foreach (var p in poles) AddPole(p, pos, nrm, uv0, uv1, idx);
            var mesh = new Mesh { name = "Flagpoles", indexFormat = pos.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            mesh.SetVertices(pos); mesh.SetNormals(nrm); mesh.SetUVs(0, uv0); mesh.SetUVs(1, uv1);
            mesh.SetTriangles(idx, 0, false);
            mesh.RecalculateBounds();
            var b = mesh.bounds; b.Expand(new Vector3(8f, 4f, 8f)); mesh.bounds = b;   // the flag flies out up to ~3.6 m; carves move the ground a little
            return mesh;
        }

        static void AddPole(Pole s, List<Vector3> pos, List<Vector3> nrm, List<Vector4> uv0, List<Vector4> uv1, List<int> idx)
        {
            var root = new Vector4(s.Pos.x, s.Pos.y, s.Seed, s.FlagLength);
            float H = s.Height;
            void V(float3 p, float3 n, float2 uv, float part)
            {
                pos.Add(new Vector3(s.Pos.x + p.x, s.Ground + p.y, s.Pos.y + p.z)); nrm.Add(n);
                uv0.Add(new Vector4(uv.x, uv.y, part, p.y)); uv1.Add(root);
            }
            // The pole: a tapered hexagonal shaft from under the ground to the top.
            int t0 = pos.Count;
            for (int i = 0; i <= Sides; i++)
            {
                float a = i * 6.2832f / Sides; var d = new float3(math.cos(a), 0, math.sin(a));
                V(d * FootRadius + new float3(0, -0.5f, 0), d, new float2((float)i / Sides, 0), 0);
                V(d * TopRadius + new float3(0, H, 0), d, new float2((float)i / Sides, 1), 0);
            }
            for (int i = 0; i < Sides; i++) { int a = t0 + 2 * i; Quad(idx, a, a + 2, a + 3, a + 1); }
            // The knob: a small octahedron on the top.
            int k0 = pos.Count; const float R = 0.075f;
            float3 top = new float3(0, H + R, 0);
            V(top + new float3(0, R, 0), new float3(0, 1, 0), 0, 1); V(top - new float3(0, R, 0), new float3(0, -1, 0), 0, 1);
            V(top + new float3(R, 0, 0), new float3(1, 0, 0), 0, 1); V(top + new float3(0, 0, R), new float3(0, 0, 1), 0, 1);
            V(top - new float3(R, 0, 0), new float3(-1, 0, 0), 0, 1); V(top - new float3(0, 0, R), new float3(0, 0, -1), 0, 1);
            for (int i = 0; i < 4; i++)
            {
                int a = k0 + 2 + i, b = k0 + 2 + (i + 1) % 4;
                idx.Add(k0); idx.Add(b); idx.Add(a);
                idx.Add(k0 + 1); idx.Add(a); idx.Add(b);
            }
            // The flag: a grid at the pole's top; the shader lays it out (Rally/Flagpole), both sides drawn.
            int f0 = pos.Count;
            for (int j = 0; j <= FlagV; j++)
                for (int i = 0; i <= FlagU; i++)
                    V(new float3(0, H - 0.12f, 0), new float3(1, 0, 0), new float2((float)i / FlagU, (float)j / FlagV), 2);
            for (int j = 0; j < FlagV; j++)
                for (int i = 0; i < FlagU; i++)
                {
                    int a = f0 + j * (FlagU + 1) + i;
                    Quad(idx, a, a + 1, a + 1 + FlagU + 1, a + FlagU + 1);
                }
        }

        static void Quad(List<int> idx, int a, int b, int c, int d) { idx.Add(a); idx.Add(c); idx.Add(b); idx.Add(a); idx.Add(d); idx.Add(c); }

        /// <summary>The poles' collider: a thin square prism per pole (ground − 1 m to the top), positions only.</summary>
        public static Mesh BuildCollider(List<Pole> poles)
        {
            if (poles.Count == 0) return null;
            var pos = new Vector3[poles.Count * 8]; var idx = new int[poles.Count * 24];
            int pv = 0, pi = 0;
            foreach (var p in poles)
            {
                for (int k = 0; k < 4; k++)
                {
                    float x = (k == 1 || k == 2) ? ColliderHalf : -ColliderHalf, z = k >= 2 ? ColliderHalf : -ColliderHalf;
                    pos[pv + 2 * k] = new Vector3(p.Pos.x + x, p.Ground - 1f, p.Pos.y + z);
                    pos[pv + 2 * k + 1] = new Vector3(p.Pos.x + x, p.Ground + p.Height, p.Pos.y + z);
                }
                for (int k = 0; k < 4; k++)
                {
                    int a = pv + 2 * k, b = pv + 2 * ((k + 1) % 4);
                    idx[pi++] = a; idx[pi++] = a + 1; idx[pi++] = b; idx[pi++] = b; idx[pi++] = a + 1; idx[pi++] = b + 1;
                }
                pv += 8;
            }
            var mesh = new Mesh { name = "FlagpolesCollider", indexFormat = pv > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            mesh.SetVertices(pos);
            mesh.SetTriangles(idx, 0);
            return mesh;
        }

        // ---- objects ----
        static Material material;
        static bool materialTried;
        static int shownUp = -1;

        /// <summary>The link's <c>&amp;poles=0</c>: no poles drawn or solid (the A/B for frame time and heap).</summary>
        public static bool Off;

        /// <summary>The tile's poles under its houses object (destroyed with it) and their collider on layer Props.</summary>
        public static GameObject CreateObject(Mesh mesh, Mesh collider, Transform parent)
        {
            if (mesh == null || parent == null || Off) return null;
            if (!materialTried)
            {
                materialTried = true;
                var shader = Resources.Load<Shader>("Flagpole/Flagpole");
                if (shader != null && shader.isSupported) material = new Material(shader) { name = "Flagpoles" };
            }
            if (material == null) return null;
            var go = new GameObject("Flagpoles") { layer = RallyLayers.Props, isStatic = true };
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = material; mr.shadowCastingMode = ShadowCastingMode.On; mr.receiveShadows = true;
            mesh.UploadMeshData(true);
            if (collider != null)
            {
                // On a child without a MeshFilter: a MeshCollider added beside one first bakes the drawn mesh, unreadable in a player.
                var solid = new GameObject("FlagpolesSolid") { layer = RallyLayers.Props, isStatic = true };
                solid.transform.SetParent(go.transform, false);
                solid.AddComponent<MeshCollider>().sharedMesh = collider;
            }
            return go;
        }

        /// <summary>Every frame: the flags fly (<c>_FlagUp</c> = 1) or the poles are bare.</summary>
        public static void Sync(bool up)
        {
            int v = up ? 1 : 0;
            if (v == shownUp) return;
            shownUp = v;
            Shader.SetGlobalFloat("_FlagUp", v);
        }
    }
}
