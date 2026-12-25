using System;
using System.Collections.Generic;
using System.IO;
using Rally.Core;
using Rally.Geo;
using Rally.World;
using Unity.Mathematics;
using UnityEngine;

namespace Rally.Editor
{
    /// <summary>
    /// <c>-previewFalls</c> (owner 2026-12-25, Rv13 by Låtefossen: "waterfalls ... rendered in the air", "glitches where rendered to higher detail in front of car"; editor only,
    /// measuring), DIR/falls.txt:
    /// <list type="bullet">
    /// <item>every drawn stream and every waterfall strip of the loaded tiles, sampled at its points and half way between them, against the ground as the clipmap draws it from
    /// the car's place (<see cref="Clipmap.DrawnAt"/>): how many stand more than 0.5 m over or under it, near (300 m) and far, as laid out on the tile's 8 m heights
    /// (before) and as Rally/Water lays them (after);</item>
    /// <item>the jumps of the drawn ground when the camera moves 1 km along the road by 1 m: points 40–700 m ahead that move more than 0.5 m in one step, with and without the rings' morph.</item>
    /// </list>
    /// </summary>
    public static partial class PreviewShots
    {
        static bool fallSurvey;
        /// <summary>
        /// <c>-previewRings "NAME|LAT,LON,YAWDEG[,UP];…"</c>: from each place (UP or 2.6 m over the ground, looking along the bearing) the same view 1 cm before and 1 cm after every ring to 32 m cells
        /// moves on (the camera's z crosses a multiple of 128 m), with the rings' morph (NAME_on_a / _b), with their edges only (NAME_rim_a / _b) and without (NAME_off_a / _b).
        /// </summary>
        static string ringSpec;

        static void RingShots(Rally.Presentation.CameraRig rig)
        {
            if (string.IsNullOrEmpty(ringSpec)) return;
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            foreach (var one in ringSpec.Split(';'))
            {
                var f = one.Split('|'); var v = f[1].Split(',');
                var xz = FloatingOrigin.ToWorldXZ(Proj.ToUtm(new LatLon(double.Parse(v[0], inv), double.Parse(v[1], inv))));
                float yaw = float.Parse(v[2], inv), up = v.Length > 3 ? float.Parse(v[3], inv) : 2.6f, z = math.round(xz.y / 128f) * 128f;
                foreach (var mode in new[] { Clipmap.MorphMode.Off, Clipmap.MorphMode.Rims, Clipmap.MorphMode.Full })
                    foreach (bool after in new[] { false, true })
                    {
                        var at = new float2(xz.x, z + (after ? 0.01f : -0.01f));
                        void Pose()
                        {
                            if (rig != null) rig.enabled = false;
                            Clipmap.Rings = mode;
                            cam.transform.SetPositionAndRotation(new Vector3(at.x, world.HeightAt(new float2(at.x, z)) + up, at.y), Quaternion.Euler(-4f, yaw, 0f));
                        }
                        string n = $"22_{f[0]}_{(mode == Clipmap.MorphMode.Off ? "off" : mode == Clipmap.MorphMode.Rims ? "rim" : "on")}_{(after ? "b" : "a")}";
                        shots.Enqueue((n, Pose)); shots.Enqueue((n, Pose));
                    }
            }
            shots.Enqueue(("22_end", () => Clipmap.Rings = Clipmap.MorphMode.Full));
        }

        /// <summary>
        /// The graphics card's own answers (GroundProbe.shader: DrawnGround and GroundHeight in a vertex shader) against the CPU twins, at points in all rings round the camera of the last
        /// frame: without this the survey only proves the twin (2026-12-25: it said 0 while the pictures showed water in the air).
        /// </summary>
        static void GpuCheck(System.Text.StringBuilder o, Func<float2, float> height)
        {
            const int N = 64;
            var view = Shader.GetGlobalVector("_ClipView"); var c = new float2(view.x, view.y);
            var rng = new Unity.Mathematics.Random(7);
            var at = new float2[N * N]; var v = new List<Vector3>(); var uv = new List<Vector4>(); var tri = new List<int>();
            for (int i = 0; i < at.Length; i++)
            {
                float r = 10f * math.pow(300f, rng.NextFloat()), a = rng.NextFloat(math.PI * 2);
                at[i] = c + r * new float2(math.cos(a), math.sin(a));
                float x = (i % N + 0.5f) / N * 2 - 1, y = (i / N + 0.5f) / N * 2 - 1, h = 0.9f / N;
                foreach (var p in new[] { new Vector3(x - h, y - h), new Vector3(x + h, y - h), new Vector3(x, y + h) }) { tri.Add(v.Count); v.Add(p); uv.Add(new Vector4(at[i].x, at[i].y, i, 0)); }
            }
            var mesh = new Mesh(); mesh.SetVertices(v); mesh.SetUVs(0, uv); mesh.SetTriangles(tri, 0);
            var shader = UnityEditor.AssetDatabase.LoadAssetAtPath<Shader>("Assets/_Rally/Editor/GroundProbe.shader");
            var mat = new Material(shader);
            var rt = new RenderTexture(N, N, 0, RenderTextureFormat.ARGBFloat); var old = RenderTexture.active;
            var cb = new UnityEngine.Rendering.CommandBuffer(); cb.SetRenderTarget(rt); cb.ClearRenderTarget(false, true, Color.clear); cb.DrawMesh(mesh, Matrix4x4.identity, mat, 0, 0);
            Graphics.ExecuteCommandBuffer(cb);
            RenderTexture.active = rt; var tex = new Texture2D(N, N, TextureFormat.RGBAFloat, false); tex.ReadPixels(new Rect(0, 0, N, N), 0, 0); tex.Apply(); RenderTexture.active = old;
            var px = tex.GetPixelData<Vector4>(0);
            var n = new int[8, 4]; var worst = new float[8, 2]; string example = "";
            foreach (var p in px)
            {
                int i = (int)math.round(p.w) - 1; if (i < 0 || p.z < 0.5f) continue;
                float cell = view.z; int ring = 0;
                while (ring < 7 && math.cmax(math.abs(at[i] - Clipmap.LevelOrigin(c, cell))) >= 32f * cell) { ring++; cell *= 2; }
                float want = Clipmap.DrawnAt(at[i], c, height), d = math.abs(p.x - want), g = math.abs(p.y - height(at[i]));
                n[ring, 0]++; if (d > 0.5f) n[ring, 1]++; if (g > 0.5f) n[ring, 2]++;
                worst[ring, 0] = math.max(worst[ring, 0], d); worst[ring, 1] = math.max(worst[ring, 1], g);
                if (d > 2f && example.Length < 900) example += FormattableString.Invariant($"  ring {ring} at {at[i] - c}: shader {p.x:0.0}, twin {want:0.0}, true ground shader {p.y:0.0}, CPU {height(at[i]):0.0}\n");
            }
            o.AppendLine(FormattableString.Invariant($"graphics card against the CPU twin ({SystemInfo.graphicsDeviceType}), _ClipView {view}:"));
            for (int r = 0; r < 8; r++) if (n[r, 0] > 0) o.AppendLine(FormattableString.Invariant($"  ring {r}: {n[r, 0]} points, drawn ground off by > 0.5 m {n[r, 1]} (worst {worst[r, 0]:0.00} m), true ground {n[r, 2]} (worst {worst[r, 1]:0.00} m)"));
            o.Append(example);
            foreach (var x in new UnityEngine.Object[] { mesh, mat, rt, tex }) UnityEngine.Object.DestroyImmediate(x);
        }

        static void FallAudit()
        {
            var state = UnityEngine.Object.FindAnyObjectByType<Rally.Vehicle.CarController>().State;
            float3 car = state.Pos;
            var o = new System.Text.StringBuilder();
            float2 cam = car.xz;
            float True(float2 xz) => world.CarvedHeightAt(FloatingOrigin.ToUtm(new float3(xz.x, 0, xz.y)));
            var memo = new Dictionary<int2, float>();
            float H(float2 xz) { var k = (int2)math.round(xz * 4f); if (!memo.TryGetValue(k, out float h)) memo[k] = h = True(xz); return h; }
            float Drawn(float2 xz) => Clipmap.DrawnAt(xz, cam, H);
            GpuCheck(o, True);
            var before = new int[2, 3]; var after = new int[2, 3]; float worstB = 0, worstA = 0; string at = "-";
            foreach (var kv in world.Tiles)
            {
                if (kv.Key.Kind != TileKind.Coarse || !kv.Value.HasHeights) continue;
                var tile = kv.Value;
                var bodies = world.WaterBodiesAt(kv.Key.Origin + new double2(kv.Key.SizeM / 2, kv.Key.SizeM / 2));
                if (bodies == null) continue;
                foreach (var r in bodies.Rivers)
                    for (int i = 0; i + 1 < r.Points.Count; i++)
                    {
                        float2 W(int k) => FloatingOrigin.ToWorldXZ(bodies.Origin + (double2)r.Points[k]);
                        float2 a = W(i), b = W(i + 1), side = math.normalizesafe(new float2(a.y - b.y, b.x - a.x)) * r.Half;
                        float d = math.distance(a, cam);
                        if (d > 3000f || (r.Cap != null && math.min(r.Cap[i], r.Cap[i + 1]) < 1e4f)) continue;
                        int far = d > 300f ? 1 : 0;
                        float Flat(float2 q) => tile.SampleBase(FloatingOrigin.ToUtm(new float3(q.x, 0, q.y))) + Water.SurfaceLift;
                        float yaB = Flat(a), ybB = Flat(b);
                        foreach (float x in new[] { -1f, 0f, 1f })
                        {
                            float Laid(float2 c) => math.min(Drawn(c), Drawn(c + side * x)) + Water.SurfaceLift;
                            float yaA = Laid(a), ybA = Laid(b);
                            foreach (float t in new[] { 0f, 0.5f })
                            {
                                float2 q = math.lerp(a, b, t) + side * x;
                                float g = Drawn(q);
                                Count(before, far, math.lerp(yaB, ybB, t) - g, ref worstB, q);
                                Count(after, far, math.lerp(yaA, ybA, t) - g, ref worstA, q);
                            }
                        }
                    }
            }
            void Count(int[,] n, int far, float over, ref float worst, float2 q)
            {
                n[far, 0]++;
                if (over > 0.5f) n[far, 1]++;
                if (over < -0.5f) n[far, 2]++;
                if (over > worst) { worst = over; if (n == before) { var l = Proj.ToLatLon(FloatingOrigin.ToUtm(new float3(q.x, 0, q.y))); at = FormattableString.Invariant($"{l.Lat:0.00000},{l.Lon:0.00000}"); } }
            }
            string Row(string name, int[,] n, int far) => FormattableString.Invariant($"streams {name} {(far == 1 ? "far (300-3000 m)" : "near (300 m)")}: {n[far, 0]} samples, over by > 0.5 m {100.0 * n[far, 1] / math.max(1, n[far, 0]):0.0} %, under {100.0 * n[far, 2] / math.max(1, n[far, 0]):0.0} %");
            foreach (int f in new[] { 0, 1 }) { o.AppendLine(Row("before", before, f)); o.AppendLine(Row("after ", after, f)); }
            o.AppendLine(FormattableString.Invariant($"worst over: before {worstB:0.0} m at {at}, after {worstA:0.0} m"));

            // The waterfalls of the map, on their streams.
            int mapped = 0, drawn = 0; var fb = new int[2]; int fo = 0;
            foreach (var kv in world.Tiles)
            {
                if (kv.Key.Kind != TileKind.Coarse || !kv.Value.HasHeights) continue;
                var f = world.FeaturesAt(kv.Key.Origin + new double2(kv.Key.SizeM / 2, kv.Key.SizeM / 2));
                if (f?.Sights == null) continue;
                foreach (var s in f.Sights)
                {
                    if (s.Kind != SightKind.Waterfall || !kv.Key.Bounds.Contains(s.Points[0])) continue;
                    mapped++;
                    var line = SightRules.FallLine(s, f.Waterways, u => world.CarvedHeightAt(u), out float width);
                    if (line == null) continue;
                    drawn++;
                    for (int i = 0; i + 1 < line.Count; i++)
                    {
                        float2 a = FloatingOrigin.ToWorldXZ(line[i]), b = FloatingOrigin.ToWorldXZ(line[i + 1]);
                        fo++;
                        float over = 0.5f * (Drawn(a) + Drawn(b)) + 0.25f - Drawn((a + b) / 2);
                        if (over > 0.75f) fb[0]++; if (over < -0.25f) fb[1]++;
                    }
                }
            }
            o.AppendLine($"waterfalls: {mapped} mapped, {drawn} with a real drop drawn; between their points {fo} samples, {fb[0]} more than 0.5 m over their lift, {fb[1]} under");

            // The rings: the camera 1 km along the road ahead of the car.
            float yaw = state.Yaw;
            var dir = new float2(math.sin(yaw), math.cos(yaw)); var left = new float2(-dir.y, dir.x);
            foreach (bool morph in new[] { false, true })
            {
                int steps = 0, jumpSteps = 0, moved = 0; float worst = 0, sum = 0;
                var spots = new List<float2>();
                for (float s = 40; s <= 700; s += s < 160 ? 4 : s < 320 ? 8 : 16) for (float l = -s * 0.8f; l <= s * 0.8f; l += s < 160 ? 4 : s < 320 ? 8 : 16) spots.Add(new float2(s, l));
                float[] last = null;
                for (int k = 0; k <= 500; k++)
                {
                    // The points stand still in the world: those ahead of the drive's middle.
                    var c = car.xz + dir * k;
                    var now = new float[spots.Count];
                    for (int i = 0; i < spots.Count; i++) { var q = car.xz + dir * (spots[i].x + 250f) + left * spots[i].y; now[i] = Clipmap.DrawnAt(q, c, H, morph: morph); }
                    if (last != null)
                    {
                        steps++; float most = 0; int n = 0;
                        for (int i = 0; i < spots.Count; i++)
                        {
                            if (spots[i].x + 250f - k < 40f) continue;   // passed
                            float m = math.abs(now[i] - last[i]); most = math.max(most, m); if (m > 0.5f) n++;
                        }
                        if (most > 0.5f) jumpSteps++;
                        worst = math.max(worst, most); moved += n; sum += most;
                    }
                    last = now;
                }
                o.AppendLine(FormattableString.Invariant($"rings {(morph ? "with morph   " : "without morph")}: {steps} m driven, in {jumpSteps} of them ground ahead jumped > 0.5 m ({2 * jumpSteps} per km, {2 * moved} points per km), biggest {worst:0.0} m"));
            }
            Directory.CreateDirectory(outDir);
            File.WriteAllText(Path.Combine(outDir, "falls.txt"), o.ToString());
            Debug.Log("PreviewFalls:\n" + o);
        }
    }
}
