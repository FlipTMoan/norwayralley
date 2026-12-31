using System;
using System.IO;
using System.Text;
using Rally.Core;
using Rally.Geo;
using Rally.Presentation;
using Rally.World;
using Unity.Collections;
using Unity.Mathematics;
using UnityEngine;
using TreeInstance = Rally.World.TreeInstance;

namespace Rally.Editor
{
    /// <summary>
    /// <c>-previewForest</c> (tasks/plan_20261223_scenery_refresh.md; editor only, measuring; run with <c>-previewNoCompute</c>, the CPU
    /// scatter): once the world has settled, the coarse tiles within one of the car's are scattered again with ScatterJob as the game
    /// does, and written to DIR/forest_I_J.bin for bake/forest_survey.py, which compares the drawn crowns with the forest map and with
    /// Kartverket's surface model. Little endian: int32 I, J, N, Res, Count; float32 CellM, TreeLine, SnowLine, 0, 0, 1,
    /// BeltScale, Density, Scale; uint32 Seed; heights N×N float32; mask N×N byte; cover Res×Res RGBA; Count TreeInstances
    /// (32 bytes); buildings and streams per cell, Res×Res byte each. DIR/forest.txt: a line per tile, and each prototype's crown area seen from above, width and triangles per LOD.
    /// </summary>
    public static partial class PreviewShots
    {
        static bool forestSurvey;
        static double forestSince;

        /// <summary>The nine coarse tiles round the car have their map features, houses and trees (or 240 s have passed).</summary>
        static bool ForestReady(double now)
        {
            if (forestSince == 0) forestSince = now;
            var car = UnityEngine.Object.FindAnyObjectByType<Rally.Vehicle.CarController>();
            var k0 = TileKey.At(TileKind.Coarse, FloatingOrigin.ToUtm(car != null ? (float3)car.transform.position : float3.zero));
            int ready = 0;
            foreach (var t in world.Tiles.Values)
                if (t.Key.Kind == TileKind.Coarse && math.abs(t.Key.I - k0.I) <= 1 && math.abs(t.Key.J - k0.J) <= 1 && t.HasHeights && t.Cover.IsCreated
                    && world.FeaturesIn(t.Key.Origin + new double2(t.Key.SizeM / 2, t.Key.SizeM / 2))) ready++;
            if (ready < 9 && now - forestSince < 240) { forestDone = 0; return false; }
            if (forestDone == 0) { forestDone = now; Debug.Log($"PreviewShots forest: {ready} of 9 tiles ready after {now - forestSince:0} s"); }
            return now - forestDone > 12;   // the last tiles' carves and scatters
        }
        static double forestDone;

        static void ForestAudit()
        {
            var sb = new StringBuilder();
            var veg = world.Vegetation;
            var set = (VegetationSetSO)typeof(VegetationRenderer).GetField("set", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).GetValue(veg);
            for (int s = 0; s < set.Prototypes.Length; s++)
            {
                var p = set.Prototypes[s];
                for (int l = 0; l < p.Lods.Length; l++) sb.AppendLine(FormattableString.Invariant($"proto {p.Name} lod {l}: {CrownFromAbove(p.Lods[l], out float width):0.0} m² from above, {width:0.0} m wide, {p.Lods[l].bounds.max.y:0.0} m tall, {p.Lods[l].GetIndexCount(0) / 3} triangles"));
                sb.AppendLine(FormattableString.Invariant($"proto {p.Name} far picture: {p.Far.x:0.0} × {p.Far.y:0.0} m"));
            }
            var car = UnityEngine.Object.FindAnyObjectByType<Rally.Vehicle.CarController>();
            var focus = FloatingOrigin.ToUtm(car != null ? (float3)car.transform.position : float3.zero);
            var k0 = TileKey.At(TileKind.Coarse, focus);
            foreach (var t in world.Tiles.Values)
            {
                var k = t.Key;
                if (k.Kind != TileKind.Coarse || math.abs(k.I - k0.I) > 1 || math.abs(k.J - k0.J) > 1) continue;
                if (!t.HasHeights || !t.Cover.IsCreated || !world.FeaturesIn(k.Origin + new double2(k.SizeM / 2, k.SizeM / 2))) { sb.AppendLine($"tile {k}: not ready"); continue; }
                int res = t.Atlas.SplatRes, cap = veg.Capacity;
                uint seed = ScatterJob.Hash3(new uint3((uint)k.I, (uint)k.J, 7u));
                var o = new NativeArray<TreeInstance>(cap, Allocator.TempJob); var c = new NativeArray<int>(1, Allocator.TempJob); var extra = new NativeArray<float4>(1, Allocator.TempJob);
                var kinds = new NativeArray<float>(t.Kinds, Allocator.TempJob);
                var sw = System.Diagnostics.Stopwatch.StartNew();
                new ScatterJob
                {
                    Res = res, N = t.Atlas.N, Capacity = cap, CellM = k.CellM, CoverCell = k.SizeM / res, Density = veg.Density, TreeLine = t.PlantLine, SnowLine = t.SnowLine,
                    Scale = veg.Scale, Seed = seed, Kinds = kinds, Belt = ShrubBelt.Share(VegetationQuality.Current) * t.BeltScale,
                    Cover = t.Cover, Heights = t.Grid.Heights, Mask = t.Mask, Out = o, Count = c, Extra = extra, ExtraCount = 0,
                }.Execute();
                sb.AppendLine(FormattableString.Invariant($"tile {k}: {c[0]} trees ({VegetationRenderer.SpeciesCounts(o, c[0])}), tree line {t.PlantLine:0}, belt {t.BeltScale:0.00}, {sw.Elapsed.TotalMilliseconds:0.0} ms"));
                using (var w = new BinaryWriter(File.Create(Path.Combine(outDir, $"forest_{k.I}_{k.J}.bin"))))
                {
                    w.Write(k.I); w.Write(k.J); w.Write(t.Atlas.N); w.Write(res); w.Write(c[0]);
                    w.Write(k.CellM); w.Write(t.PlantLine); w.Write(t.SnowLine); w.Write(0f); w.Write(0f); w.Write(1f); w.Write(t.BeltScale); w.Write(veg.Density); w.Write(veg.Scale);
                    w.Write(seed);
                    w.Write(t.Grid.Heights.Reinterpret<byte>(4).ToArray()); w.Write(t.Mask.ToArray()); w.Write(t.Cover.Reinterpret<byte>(4).ToArray());
                    w.Write(o.GetSubArray(0, c[0]).Reinterpret<byte>(TreeInstance.Stride).ToArray());
                    // Buildings per cell and whether a stream or river passes: what else could tell where trees stand outside the mapped forest.
                    var houses = new byte[res * res]; var streams = new byte[res * res];
                    void Mark(byte[] m, double x, double y) { int ci = (int)math.floor(x * res / k.SizeM), cj = (int)math.floor(y * res / k.SizeM); if (ci >= 0 && cj >= 0 && ci < res && cj < res && m[cj * res + ci] < 255) m[cj * res + ci]++; }
                    var fe = world.FeaturesAt(k.Origin + new double2(k.SizeM / 2, k.SizeM / 2));
                    if (fe != null)
                    {
                        foreach (var b in fe.Buildings) if (b.Polygon.Count > 0) Mark(houses, b.Polygon[0].E - k.Origin.E, b.Polygon[0].N - k.Origin.N);
                        foreach (var ww in fe.Waterways)
                            for (int q = 0; q + 1 < ww.Points.Count; q++)
                            {
                                var d = ww.Points[q + 1].Minus(ww.Points[q]);
                                int steps = 1 + (int)(math.length(d) / 8);
                                for (int e = 0; e < steps; e++) Mark(streams, ww.Points[q].E + d.x * e / steps - k.Origin.E, ww.Points[q].N + d.y * e / steps - k.Origin.N);
                            }
                    }
                    w.Write(houses); w.Write(streams);
                }
                o.Dispose(); c.Dispose(); extra.Dispose(); kinds.Dispose();
            }
            // The dense wood round the car, which no tile holds: double E, N of the origin, int count, then the trees as above.
            var near = new System.Collections.Generic.List<TreeInstance>(); var o0 = veg.NearTrees(near);
            using (var w = new BinaryWriter(File.Create(Path.Combine(outDir, "near.bin"))))
            {
                w.Write(o0.E); w.Write(o0.N); w.Write(near.Count);
                foreach (var t in near) { w.Write(t.Pos.x); w.Write(t.Pos.y); w.Write(t.Pos.z); w.Write(t.Scale); w.Write(t.Yaw); w.Write(t.Species); }
            }
            sb.AppendLine(veg.NearStats());
            File.WriteAllText(Path.Combine(outDir, "forest.txt"), sb.ToString());
            Debug.Log("PreviewShots forest:\n" + sb);
        }

        /// <summary>
        /// <c>-previewScenery "SUMMER;WINTER"</c> (times as the TIME menu takes them): the same views of the start in each season: along the
        /// road both ways from the driver's height, across at the higher hillside, over the wood from 45 m, and the ground beside the road.
        /// </summary>
        static string scenerySpec;

        static void SceneryShots(CameraRig rig, float3 c, float2 fwd, float2 hill)
        {
            float2 side = new float2(fwd.y, -fwd.x);
            foreach (var spec in scenerySpec.Split(';'))
            {
                var t = TimeChoice.Parse(spec);
                if (t == null) { Debug.Log($"PreviewShots scenery: cannot read '{spec}'"); continue; }
                string n = spec.Substring(0, math.min(7, spec.Length));
                shots.Enqueue(("skip_time", () => { game.Sky.Choose(t.Value); if (rig != null) rig.enabled = false; }));
                for (int k = 0; k < 20; k++) shots.Enqueue(("skip_settle", () => Look(c.xz - fwd * 9f, 2.4f, c.xz + fwd * 120f, 2f)));   // the season eases in
                shots.Enqueue(($"30_{n}_ahead", () => Look(c.xz - fwd * 9f, 2.4f, c.xz + fwd * 120f, 2f)));
                shots.Enqueue(($"30_{n}_behind", () => Look(c.xz + fwd * 9f, 2.4f, c.xz - fwd * 120f, 2f)));
                shots.Enqueue(($"30_{n}_hill", () => Look(c.xz, 3f, c.xz + hill * 600f, 5f)));
                shots.Enqueue(($"30_{n}_high", () => Look(c.xz - hill * 60f, 45f, c.xz + hill * 350f, 0f)));
                shots.Enqueue(($"30_{n}_ground", () => Look(c.xz, 1.7f, c.xz + math.normalize(side + fwd) * 30f, 0.3f)));
            }
        }

        /// <summary>The ground a mesh covers seen from above (its triangles on a 0.1 m grid, cut-out texels counted as leaf) and its mean width.</summary>
        static float CrownFromAbove(Mesh m, out float width)
        {
            const int G = 400; const float C = 0.1f;
            var hit = new bool[G * G];
            var v = m.vertices; var ix = m.triangles;
            for (int t = 0; t < ix.Length; t += 3)
            {
                float2 a = ((float3)v[ix[t]]).xz / C + G / 2, b = ((float3)v[ix[t + 1]]).xz / C + G / 2, c = ((float3)v[ix[t + 2]]).xz / C + G / 2;
                int2 lo = math.clamp((int2)math.floor(math.min(a, math.min(b, c))), 0, G - 1), hi = math.clamp((int2)math.floor(math.max(a, math.max(b, c))), 0, G - 1);
                float d = (b.x - a.x) * (c.y - a.y) - (b.y - a.y) * (c.x - a.x);
                if (math.abs(d) < 1e-4f) continue;
                for (int y = lo.y; y <= hi.y; y++)
                    for (int x = lo.x; x <= hi.x; x++)
                    {
                        float2 p = new float2(x + 0.5f, y + 0.5f) - a;
                        float u = (p.x * (c.y - a.y) - p.y * (c.x - a.x)) / d, w = ((b.x - a.x) * p.y - (b.y - a.y) * p.x) / d;
                        if (u >= 0 && w >= 0 && u + w <= 1) hit[y * G + x] = true;
                    }
            }
            int n = 0; foreach (var h in hit) if (h) n++;
            width = (m.bounds.size.x + m.bounds.size.z) / 2;
            return n * C * C;
        }
    }
}
