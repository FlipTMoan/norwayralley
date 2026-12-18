using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Rally.Core;
using Rally.Geo;
using Rally.World;
using Unity.Mathematics;
using UnityEngine;

namespace Rally.Editor
{
    /// <summary>
    /// <c>-previewEdge</c> (tasks/plan_20261216_phone_memory.md, DETAIL RANGE NEAR; editor only, measuring; run it with
    /// <c>&amp;detail=near</c> in -previewQuery): every border of a loaded coarse tile whose neighbour is not loaded (there the far
    /// terrain, FarTerrain, takes over), walked every metre 0.5 m inside the tile. Counts
    /// <list type="bullet">
    /// <item>road ends: a road (its drivable half) crossing such a border with its graded height more than <see cref="EdgeGap"/> m
    /// off the far terrain (as drawn: far height minus the curvature drop from the car), one per way and border;</item>
    /// <item>holes: border metres where the far terrain has no height (nothing drawn past the near ground);</item>
    /// <item>terrain steps (for reference): border metres where the near ground is more than <see cref="EdgeGap"/> m off the far terrain.</item>
    /// </list>
    /// Writes DIR/edge.txt.
    /// </summary>
    public static partial class PreviewShots
    {
        static bool edgeSurvey;
        /// <summary><c>-previewEdgeOff</c>: measure as if the shaders did not blend (the before of the blend).</summary>
        static bool edgeOff;

        /// <summary>CPU twin of TerrainGround.hlsl EdgeWeight: 0 inside, 1 at a side or corner of the loaded coarse tiles next to one not loaded.</summary>
        static float EdgeWeight(double2 q)
        {
            float b = FarTerrain.EdgeBand, s = TileScheduler.CoarseSize;
            int i = (int)math.floor(q.x / s), j = (int)math.floor(q.y / s);
            float lx = (float)(q.x - i * (double)s), ly = (float)(q.y - j * (double)s), hx = s - lx, hy = s - ly;
            if (math.min(math.min(lx, ly), math.min(hx, hy)) >= b) return 0;
            bool Loaded(int di, int dj) => world.Tiles.TryGetValue(new TileKey(TileKind.Coarse, i + di, j + dj), out var t) && t.HasHeights;
            int sx = lx < b ? -1 : (hx < b ? 1 : 0), sy = ly < b ? -1 : (hy < b ? 1 : 0);
            float dx = sx < 0 ? lx : hx, dy = sy < 0 ? ly : hy, w = 0;
            if (sx != 0 && !Loaded(sx, 0)) w = math.max(w, 1 - dx / b);
            if (sy != 0 && !Loaded(0, sy)) w = math.max(w, 1 - dy / b);
            if (sx != 0 && sy != 0 && !Loaded(sx, sy)) w = math.max(w, 1 - math.sqrt(dx * dx + dy * dy) / b);
            return math.smoothstep(0, 1, math.saturate(w));
        }
        const float EdgeGap = 0.3f;

        static void EdgeAudit()
        {
            var far = world.Far; var roads = world.Roads;
            var carT = UnityEngine.Object.FindAnyObjectByType<Rally.Vehicle.CarController>()?.transform;
            var car = carT != null ? FloatingOrigin.ToUtm(((float3)carT.position).xz) : default;
            int borders = 0, metres = 0, holes = 0, steps = 0; float worst = 0; string worstAt = "-";
            var ends = new HashSet<(TileKey, int, long)>(); var bad = new HashSet<(TileKey, int, long)>();
            var sb = new StringBuilder();
            var dirs = new[] { new int2(1, 0), new int2(-1, 0), new int2(0, 1), new int2(0, -1) };
            foreach (var kv in world.Tiles)
            {
                var key = kv.Key;
                if (key.Kind != TileKind.Coarse || !kv.Value.HasHeights) continue;
                for (int s = 0; s < 4; s++)
                {
                    var nk = new TileKey(TileKind.Coarse, key.I + dirs[s].x, key.J + dirs[s].y);
                    if (world.Tiles.TryGetValue(nk, out var nt) && nt.HasHeights) continue;
                    borders++;
                    double size = key.SizeM; var o = new double2(key.Origin.E, key.Origin.N);
                    for (int m = 0; m <= (int)size; m++)
                    {
                        double2 q = dirs[s].x != 0
                            ? new double2(o.x + (dirs[s].x > 0 ? size - 0.5 : 0.5), o.y + m)
                            : new double2(o.x + m, o.y + (dirs[s].y > 0 ? size - 0.5 : 0.5));
                        var p = new Utm33(q.x, q.y); metres++;
                        float f = far != null ? far.HeightAt(q.x, q.y) : float.NaN;
                        if (float.IsNaN(f)) { holes++; continue; }
                        f -= FarTerrain.CurvatureDrop((float)math.distance(q, new double2(car.E, car.N)));
                        float raw = world.CarvedHeightAt(p);
                        if (float.IsNaN(raw)) continue;
                        // As drawn: the ground blended into the far terrain at the edge (TerrainGround.hlsl EdgeBlend; edgeOff: without it).
                        float t = edgeOff ? 0f : EdgeWeight(q), near = math.lerp(raw, f, t), shift = near - raw;
                        if (math.abs(near - f) > EdgeGap) steps++;
                        if (roads == null || !roads.Nearest(p, 20, out var h) || h.Distance > h.Half || h.Bridge || h.Tunnel) continue;
                        var id = (key, s, h.Id); ends.Add(id);
                        float roadDrawn = math.lerp(h.RoadY + shift, near + math.clamp(h.RoadY - raw, 0f, 0.1f), t);   // Road.shader RallyEdgeRoad
                        float gap = math.abs(roadDrawn - f);
                        if (gap <= EdgeGap || !bad.Add(id)) continue;
                        var ll = Proj.ToLatLon(p);
                        string at = FormattableString.Invariant($"{ll.Lat:0.000000},{ll.Lon:0.000000}");
                        if (gap > worst) { worst = gap; worstAt = at; }
                        sb.Append(FormattableString.Invariant($"road-end {at} way {h.Id} road {roadDrawn:0.00} (built {h.RoadY:0.00}) far {f:0.00} near {near:0.00} gap {gap:0.00} m\n"));
                    }
                }
            }
            string head = FormattableString.Invariant($"# edge audit: borders to unloaded tiles {borders} ({metres} m), road ends {ends.Count}, road ends off the far terrain (> {EdgeGap} m) {bad.Count}, worst {worst:0.00} m at {worstAt}; holes (no far height) {holes} m; terrain steps (> {EdgeGap} m) {steps} m\n");
            Debug.Log("PreviewShots edge: " + head.Trim());
            File.WriteAllText(Path.Combine(outDir, "edge.txt"), head + sb);
        }
    }
}
