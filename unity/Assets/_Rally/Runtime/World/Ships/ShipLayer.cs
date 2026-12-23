using System;
using System.Collections.Generic;
using System.Text;
using Rally.Core;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;

namespace Rally.World
{
    /// <summary>
    /// Draws <see cref="ShipTraffic"/> round the camera (tasks/plan_20261221_ships.md): freighters, tankers, trawlers and the coastal
    /// express out to <see cref="ShipTraffic.ShipRadiusM"/>, sjarker and summer leisure boats to <see cref="ShipTraffic.SjarkRadiusM"/>. The search runs twice a second
    /// (at most the device's <see cref="ShipTraffic.Budget"/>: NEAR has half; the quality ladder's dense-vegetation step halves the
    /// far ships); each frame every found vessel is posed on the scene clock and drawn instanced: hulls with the boats' material asset
    /// (Rally/Boats), wakes and lights with Resources/Ships/VesselGlow.mat (Rally/VesselGlow). Shadows only within
    /// <see cref="ShadowM"/> while the ladder keeps far shadows. Far ships drop with the earth's curvature as the far terrain does, so the
    /// horizon hides their hulls. A vessel the loaded tiles show on land (the 164 m far grid is coarse at the shore) is not drawn.
    /// Scenery only: no colliders.
    /// </summary>
    public sealed class ShipLayer : IDisposable
    {
        public const float SearchS = 0.5f, ShadowM = 1500f;

        readonly ShipTraffic traffic;
        readonly Func<Utm33, bool> onLand;
        readonly Material hullMat, glowMat;
        readonly Dictionary<int, Mesh> hulls = new Dictionary<int, Mesh>(), glows = new Dictionary<int, Mesh>();
        readonly Dictionary<int, List<Matrix4x4>> near = new Dictionary<int, List<Matrix4x4>>(), far = new Dictionary<int, List<Matrix4x4>>(), glowBatches = new Dictionary<int, List<Matrix4x4>>();
        Vessel[] found = new Vessel[ShipTraffic.Budget(false)];
        bool[] hidden = new bool[ShipTraffic.Budget(false)];
        Matrix4x4[] scratch = new Matrix4x4[64];
        int count, hiddenCount;
        float nextSearch, nextTrim;
        WeatherState weather;
        Utm33 eye;

        public bool NearDetail;
        /// <summary><c>&amp;ships=review</c>: every kind side by side on the nearest open water instead of the traffic (review shots).</summary>
        public bool Review;
        public int Count => count;
        public int DrawnLast { get; private set; }
        public ShipTraffic Traffic => traffic;

        /// <param name="farHeight">Far terrain height at (E, N), NaN unknown (FarTerrain.HeightAt).</param>
        /// <param name="onLand">True where the loaded tiles show land at a point (false when not loaded).</param>
        public ShipLayer(Func<double, double, float> farHeight, Func<Utm33, bool> onLand)
        {
            traffic = new ShipTraffic(farHeight);
            this.onLand = onLand;
            // From material assets with instancing on (InstancingMaterialTests): a runtime new Material(shader) draws nothing instanced on the web.
            var h = Resources.Load<Material>("Boats/Boats");
            var g = Resources.Load<Material>("Ships/VesselGlow");
            hullMat = h != null && h.shader.isSupported ? new Material(h) { name = "Vessels" } : null;
            glowMat = g != null && g.shader.isSupported ? new Material(g) { name = "VesselGlow" } : null;
            if (hullMat == null || glowMat == null) RallyLog.Warn("ships: material missing or unsupported; no ships");
        }

        public void SetWeather(in WeatherState w) => weather = w;

        /// <summary>Finds the vessels near <paramref name="eye"/> twice a second (<paramref name="t"/>: scene seconds, UTC epoch).</summary>
        public void Update(Utm33 eye, double t, int month)
        {
            if (hullMat == null || Time.unscaledTime < nextSearch) return;
            nextSearch = Time.unscaledTime + SearchS;
            this.eye = eye;
            int cap = ShipTraffic.Budget(NearDetail);
            if (found.Length != cap) { found = new Vessel[cap]; hidden = new bool[cap]; }
            int was = count;
            if (Review) { if (count == 0) count = traffic.Review(t, eye, found); }
            else count = traffic.Near(t, eye, month, weather.WindMs, QualityLadder.Current, found);
            hiddenCount = 0;
            for (int i = 0; i < count; i++)
            {
                var v = found[i];
                hidden[i] = false;
                if (v.DistM > 7000f || onLand == null) continue;
                float half = v.LengthM * 0.45f;
                var bow = new Utm33(v.Pos.E + v.DirE * half, v.Pos.N + v.DirN * half);
                var stern = new Utm33(v.Pos.E - v.DirE * half, v.Pos.N - v.DirN * half);
                if (onLand(v.Pos) || onLand(bow) || onLand(stern)) { hidden[i] = true; hiddenCount++; }
            }
            if (count != was) RallyLog.Info(Describe(t).TrimEnd());
            if (Time.unscaledTime >= nextTrim) { nextTrim = Time.unscaledTime + 30f; traffic.Trim(eye, 70000); }
        }

        /// <summary>A vessel (where the last search had it) within <paramref name="r"/> m and its half length.</summary>
        public bool VesselNear(Utm33 p, float r)
        {
            for (int i = 0; i < count; i++)
            {
                double dx = found[i].Pos.E - p.E, dy = found[i].Pos.N - p.N, far = r + found[i].LengthM * 0.5;
                if (!hidden[i] && dx * dx + dy * dy < far * far) return true;
            }
            return false;
        }

        static void Add(Dictionary<int, List<Matrix4x4>> d, int key, in Matrix4x4 m)
        {
            if (!d.TryGetValue(key, out var l)) d[key] = l = new List<Matrix4x4>();
            l.Add(m);
        }

        /// <summary>Draws the found vessels posed at <paramref name="t"/>.</summary>
        public void Draw(float3 cameraWorld, double t, Camera camera = null)
        {
            DrawnLast = 0;
            if (hullMat == null || glowMat == null || count == 0) return;
            foreach (var l in near.Values) l.Clear();
            foreach (var l in far.Values) l.Clear();
            foreach (var l in glowBatches.Values) l.Clear();
            bool shadows = QualityLadder.IsOn(QualityFeature.LongShadows) && QualityLadder.IsOn(QualityFeature.Shadows);
            float wind = float.IsNaN(weather.WindMs) ? 0.3f : WindField.Strength(weather.WindMs);
            float tt = (float)(t % 100000.0);
            int n = 0;
            for (int i = 0; i < count; i++)
            {
                if (hidden[i]) continue;
                var v = found[i];
                if (!traffic.Pose(ref v, t) || v.Rise <= 0f) continue;
                var w = FloatingOrigin.ToWorld(v.Pos, Water.SeaLevel);
                float d = math.distance(w.xz, cameraWorld.xz);
                float tall = v.Kind == ShipKind.Sjark || v.Kind == ShipKind.Leisure ? 6f : v.Kind == ShipKind.Trawler ? 20f : 45f;
                w.y -= FarTerrain.CurvatureDrop(d) * math.smoothstep(4000f, 8000f, d) + (1f - v.Rise) * tall;
                float ph = (v.Seed & 0xFFF) / 4096f * 6.2831853f;
                float small = v.Kind == ShipKind.Leisure ? 1.3f : v.Kind == ShipKind.Sjark ? 1f : v.Kind == ShipKind.Trawler ? 0.4f : v.Kind == ShipKind.Express ? 0.18f : 0.12f;
                float roll = small * (1.5f + 5f * wind) * math.sin(0.8f * tt + ph);
                float pitch = small * (0.8f + 2.5f * wind) * math.sin(1.05f * tt + ph * 1.7f);
                w.y += small * 0.12f * math.sin(1.3f * tt + ph);
                float yaw = math.degrees(math.atan2(v.DirE, v.DirN));
                float scale = v.LengthM / ShipMesh.TemplateLength(v.Kind);
                var m = Matrix4x4.TRS(w, Quaternion.Euler(pitch, yaw, roll), Vector3.one * scale);
                int colour = (int)(v.Seed >> 8) % ShipMesh.Colours(v.Kind);
                int key = ((int)v.Kind << 4) | colour;
                if (!hulls.ContainsKey(key)) hulls[key] = ShipMesh.Hull(v.Kind, colour, (uint)key + 7u);
                Add(shadows && d < ShadowM ? near : far, key, m);
                if (v.Rise > 0.95f)
                {
                    bool wake = v.SpeedMs > 0.5f;
                    int gk = ((int)v.Kind << 1) | (wake ? 1 : 0);
                    if (!glows.ContainsKey(gk)) glows[gk] = ShipMesh.Glow(v.Kind, wake);
                    Add(glowBatches, gk, Matrix4x4.TRS(w, Quaternion.Euler(0f, yaw, 0f), Vector3.one * scale));
                }
                n++;
            }
            DrawnLast = n;
            var bounds = new Bounds(cameraWorld, Vector3.one * (ShipTraffic.ShipRadiusM * 2.2f));
            Draw(near, hulls, hullMat, ShadowCastingMode.On, bounds, camera);
            Draw(far, hulls, hullMat, ShadowCastingMode.Off, bounds, camera);
            Draw(glowBatches, glows, glowMat, ShadowCastingMode.Off, bounds, camera);
        }

        void Draw(Dictionary<int, List<Matrix4x4>> batches, Dictionary<int, Mesh> meshes, Material mat, ShadowCastingMode shadows, Bounds bounds, Camera camera)
        {
            var rp = new RenderParams(mat)
            {
                shadowCastingMode = shadows, receiveShadows = true, camera = camera, worldBounds = bounds,
                lightProbeUsage = LightProbeUsage.Off, reflectionProbeUsage = ReflectionProbeUsage.Off,
            };
            foreach (var kv in batches)
            {
                int c = kv.Value.Count;
                if (c == 0) continue;
                if (scratch.Length < c) scratch = new Matrix4x4[math.ceilpow2(c)];
                kv.Value.CopyTo(scratch);
                Graphics.RenderMeshInstanced(rp, meshes[kv.Key], 0, scratch, c);
            }
        }

        /// <summary>The debug line: "ships: 7 near, 9 tracks (1 over land hidden) · 2.4 km NE sjark 11 m 0.2 m/s · 11.8 km W cargo 152 m 6.4 m/s …".</summary>
        public string Describe(double t)
        {
            var sb = new StringBuilder("ships: ").Append(count).Append(" near, ").Append(traffic.TrackCount).Append(" tracks");
            if (hiddenCount > 0) sb.Append(" (").Append(hiddenCount).Append(" over land hidden)");
            for (int i = 0; i < count && i < 8; i++)
            {
                var v = found[i];
                sb.Append(FormattableString.Invariant($" · {v.DistM / 1000f:0.0} km {Compass(v.Pos)} {v.Kind.ToString().ToLowerInvariant()} {v.LengthM:0} m {v.SpeedMs:0.0} m/s"));
                if (v.Kind == ShipKind.Express) sb.Append(v.Back ? " southbound" : " northbound");
            }
            return sb.Append('\n').ToString();
        }

        static readonly string[] Points = { "N", "NE", "E", "SE", "S", "SW", "W", "NW" };
        /// <summary>The compass point of a position as seen from the last search's eye.</summary>
        string Compass(Utm33 p)
        {
            float deg = math.degrees(math.atan2((float)(p.E - eye.E), (float)(p.N - eye.N)));
            return Points[(int)math.round((deg + 360f) % 360f / 45f) % 8];
        }

        public void Dispose()
        {
            foreach (var m in hulls.Values) RallyObjects.Destroy(m);
            foreach (var m in glows.Values) RallyObjects.Destroy(m);
            hulls.Clear(); glows.Clear();
            if (hullMat != null) RallyObjects.Destroy(hullMat);
            if (glowMat != null) RallyObjects.Destroy(glowMat);
            count = 0;
        }
    }
}
