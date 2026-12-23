using System;
using System.Collections.Generic;
using Rally.Core;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;

namespace Rally.World
{
    /// <summary>
    /// The boats around the camera (tasks/plan_20261216_boats.md): the harbour table's marinas, harbours and slipways within
    /// <see cref="BuildRadius"/> get their boats for the scene's date (summer: at the piers and on moorings; winter: covered, most on
    /// land on cradles), one harbour a frame within the streaming budget; in nice weather sailboats on the sea and, when calm, rowing
    /// boats and canoes on large lakes (<see cref="BoatPlacement.Sailing"/>, <see cref="BoatPlacement.Rowing"/>). Everything is
    /// drawn instanced per model (Rally/Boats) within <see cref="DrawRadius"/> (<see cref="LowDrawRadius"/> and no shadows once the
    /// quality ladder has turned long shadows off), at most <see cref="MaxDrawn"/>. Afloat boats bob, roll and swing with the wind;
    /// sailboats heel to leeward. Scenery only: no colliders. Positions follow from the harbour, the date and the scene clock alone,
    /// so a friends room sees the same boats.
    /// </summary>
    public sealed class BoatLayer : IDisposable
    {
        public const float BuildRadius = 1500f, DrawRadius = 900f, LowDrawRadius = 600f, Drop = 700f, CourseRadius = 3000f;
        public const int MaxDrawn = 600;

        sealed class Built { public Harbour H; public float[] PierY; public readonly List<Boat> Boats = new List<Boat>(); public readonly BoatStats Stats = new BoatStats(); }

        readonly HarbourTable table;
        readonly IBoatWorld world;
        readonly Material material;
        readonly Dictionary<long, Built> built = new Dictionary<long, Built>();
        readonly List<Harbour> near = new List<Harbour>();
        readonly List<Boat> neighbours = new List<Boat>();
        readonly List<long> drop = new List<long>();
        readonly List<BoatCourse> courses = new List<BoatCourse>();
        readonly List<double2[]> lanes = new List<double2[]>();
        readonly List<double4> laneBoxes = new List<double4>();
        readonly Dictionary<int, Mesh> meshes = new Dictionary<int, Mesh>();
        readonly Dictionary<int, List<Matrix4x4>> batches = new Dictionary<int, List<Matrix4x4>>();
        Matrix4x4[] scratch = new Matrix4x4[64];
        Mesh cradle, pierMesh;
        DateTime date; double lat; bool coastal, summer, sceneSet;
        WeatherState weather;
        int hour;
        Utm33 coursesAt; DateTime coursesDate; bool coursesSail, coursesRow; float nextCourses, nextWaitLog, nextForcedBuild;
        long lastSceneKey = -1;
        readonly Func<Utm33, float, bool> nearFerry;

        public BoatLayer(HarbourTable table, IBoatWorld world)
        {
            this.table = table; this.world = world;
            // From the material asset (instancing on), never new Material(shader): a build keeps a shader's instancing variants only when
            // a material asset with instancing on uses it (GraphicsSettings "Strip Unused"); without them RenderMeshInstanced drew nothing on the web.
            var m = Resources.Load<Material>("Boats/Boats");
            material = m != null && m.shader.isSupported ? new Material(m) { name = "Boats" } : null;
            nearFerry = NearFerry;
        }

        public int HarbourCount => built.Count;
        public int DrawnLast { get; private set; }
        public bool Summer => summer;
        public IReadOnlyList<BoatCourse> Courses => courses;

        /// <summary>All boats at rest of the harbours built now (survey, tests).</summary>
        public void AllBoats(List<Boat> output) { foreach (var b in built.Values) output.AddRange(b.Boats); }
        /// <summary>The harbours built now with their boats and stats (survey).</summary>
        public void Harbours(List<(Harbour h, int boats, BoatStats st)> output) { foreach (var b in built.Values) output.Add((b.H, b.Boats.Count, b.Stats)); }
        public BoatStats Totals() { var t = new BoatStats(); foreach (var b in built.Values) t.Add(b.Stats); return t; }

        /// <summary>A ferry line to keep boats off (EPSG:25833 points): NVDB 770 car ferries; the international lanes can add theirs.</summary>
        public void AddFerryLane(IReadOnlyList<Utm33> line)
        {
            if (line == null || line.Count < 2) return;
            var pts = new double2[line.Count];
            double4 box = new double4(double.MaxValue, double.MaxValue, double.MinValue, double.MinValue);
            for (int i = 0; i < line.Count; i++) { pts[i] = new double2(line[i].E, line[i].N); box = new double4(math.min(box.xy, pts[i]), math.max(box.zw, pts[i])); }
            lanes.Add(pts); laneBoxes.Add(box);
            lastSceneKey = -1;   // the harbours are placed again with the lane
        }
        public int FerryLaneCount => lanes.Count;

        public bool NearFerry(Utm33 p, float clear)
        {
            var q = new double2(p.E, p.N);
            for (int k = 0; k < lanes.Count; k++)
            {
                var bx = laneBoxes[k];
                if (q.x < bx.x - clear || q.y < bx.y - clear || q.x > bx.z + clear || q.y > bx.w + clear) continue;
                var l = lanes[k];
                for (int i = 0; i + 1 < l.Length; i++)
                {
                    var ab = l[i + 1] - l[i];
                    double l2 = math.lengthsq(ab), t = l2 > 0 ? math.saturate(math.dot(q - l[i], ab) / l2) : 0;
                    if (math.distancesq(q, l[i] + ab * t) < (double)clear * clear) return true;
                }
            }
            return false;
        }

        /// <summary>The scene: local date, latitude and coast (the season), the weather (wind, rain) and the local hour.</summary>
        public void SetScene(DateTime localDate, double latitude, bool coast, in WeatherState w, int localHour)
        {
            date = localDate.Date; lat = latitude; coastal = coast; weather = w; hour = localHour; sceneSet = true;
            summer = BoatRules.Summer(date, lat, coastal);
        }

        public void Update(Utm33 focus, double sceneSeconds, bool timed = true)
        {
            if (material == null || !sceneSet) return;
            long key = date.Ticks ^ (summer ? 1L : 0L);   // no string a frame
            if (key != lastSceneKey) { built.Clear(); lastSceneKey = key; RallyLog.Info($"boats: {(summer ? "summer" : "winter")} {date:yyyy-MM-dd}, {lanes.Count} ferry lines kept clear"); }
            drop.Clear();
            foreach (var kv in built)
            {
                double dx = kv.Value.H.Centre.E - focus.E, dy = kv.Value.H.Centre.N - focus.N;
                if (dx * dx + dy * dy > (BuildRadius + Drop) * (BuildRadius + Drop)) drop.Add(kv.Key);
            }
            foreach (var k in drop) built.Remove(k);
            long t0 = FrameProbe.Start();
            // one harbour a frame while the streaming budget lasts, and at least one every half second when it never does
            if (!timed || WorkBudget.Left || Time.unscaledTime >= nextForcedBuild)
            {
                nextForcedBuild = Time.unscaledTime + 0.5f;
                while (BuildNext(focus) && !timed) { }
            }
            UpdateCourses(focus, timed);
            FrameProbe.Stop(".boats.build", t0);
        }

        bool BuildNext(Utm33 focus)
        {
            near.Clear();
            table.Near(focus, BuildRadius, near);
            Harbour best = null; double bestD = double.MaxValue;
            foreach (var h in near)
            {
                if (built.ContainsKey(h.Id) || !world.Ready(h.Centre)) continue;
                double d = math.distancesq(new double2(h.Centre.E, h.Centre.N), new double2(focus.E, focus.N));
                if (d < bestD) { bestD = d; best = h; }
            }
            if (best == null)
            {
                if (near.Count > built.Count && Time.unscaledTime > nextWaitLog) { nextWaitLog = Time.unscaledTime + 10f; RallyLog.Info($"boats: {near.Count} harbours within {BuildRadius:0} m, {built.Count} built, the rest wait for their tile's map data"); }
                return false;
            }
            var b = new Built { H = best };
            neighbours.Clear();
            foreach (var o in built.Values) neighbours.AddRange(o.Boats);
            BoatPlacement.Harbour(best, date, summer, weather.WindFromDeg, world, nearFerry, b.Boats, b.Stats, neighbours);
            b.PierY = new float[best.Piers.Count];
            for (int i = 0; i < best.Piers.Count; i++)   // the deck over the water's surface where the pier starts over water, else over the ground
            {
                var p0 = best.Centre + (double2)best.Piers[i].Points[best.Piers[i].Points.Count - 1];
                b.PierY[i] = world.Water(p0, out float sf, out _) > 0f ? sf + 0.35f : world.Ground(p0) + 0.35f;
            }
            built[best.Id] = b;
            RallyLog.Info($"boats: {best.Kind} {best.Id}{(best.Capacity > 0 ? $" (capacity {best.Capacity})" : "")}: {b.Boats.Count} boats; {b.Stats}");
            return true;
        }

        void UpdateCourses(Utm33 focus, bool timed)
        {
            bool sail = BoatRules.SailingWeather(summer, weather, hour), row = BoatRules.RowingWeather(summer, weather, hour);
            bool moved = math.distancesq(new double2(focus.E, focus.N), new double2(coursesAt.E, coursesAt.N)) > 400.0 * 400.0;
            if (sail == coursesSail && row == coursesRow && date == coursesDate && !moved) return;
            if (timed && Time.unscaledTime < nextCourses) return;
            nextCourses = Time.unscaledTime + 3f;
            if (!world.Ready(focus)) return;
            courses.Clear();
            if (sail) BoatPlacement.Sailing(focus, CourseRadius, date, weather.WindFromDeg, weather.WindMs, world, nearFerry, courses);
            if (row) BoatPlacement.Rowing(focus, CourseRadius * 0.6, date, world, courses);
            coursesAt = focus; coursesSail = sail; coursesRow = row; coursesDate = date;
            RallyLog.Info($"boats under way: {courses.Count} (sailing weather {sail}, rowing weather {row}, wind {weather.WindMs:0.0} m/s from {weather.WindFromDeg:0})");
        }

        static int ModelKey(BoatKind k, BoatState s, int colour, int side) => ((int)k << 8) | ((int)s << 4) | (colour << 1) | (side > 0 ? 1 : 0);
        const int CradleKey = -1, PierKey = -2;

        Mesh Model(int key, BoatKind k, BoatState s, int colour, int side)
        {
            if (!meshes.TryGetValue(key, out var m)) meshes[key] = m = BoatMesh.Build(k, s, colour, side);
            return m;
        }

        void Add(int key, Matrix4x4 m)
        {
            if (!batches.TryGetValue(key, out var l)) batches[key] = l = new List<Matrix4x4>();
            l.Add(m);
        }

        /// <summary>Draws the boats within reach of the camera for this frame (<paramref name="sceneSeconds"/>: the scene clock, so boats under way agree in a room).</summary>
        public void Draw(float3 cameraWorld, double sceneSeconds, Camera camera = null)
        {
            if (material == null) return;
            foreach (var l in batches.Values) l.Clear();
            bool hi = QualityLadder.IsOn(QualityFeature.LongShadows);
            float reach = hi ? DrawRadius : LowDrawRadius, reach2 = reach * reach;
            float t = (float)(sceneSeconds % 100000.0);
            float wind = WindField.Strength(weather.WindMs);
            float windTo = math.radians(weather.WindFromDeg + 180f);
            var windDir = new float2(math.sin(windTo), math.cos(windTo));
            int n = 0;
            foreach (var b in built.Values)
            {
                var hc = FloatingOrigin.ToWorld(b.H.Centre, 0);
                if (math.lengthsq(hc.xz - cameraWorld.xz) > (reach + b.H.Radius + 300) * (reach + b.H.Radius + 300)) continue;
                for (int pi = 0; pi < b.H.Piers.Count; pi++)   // the jetties the boats tie to: floating wooden decks along the mapped pier lines
                {
                    var pier = b.H.Piers[pi];
                    if (pier.Area || n >= MaxDrawn) continue;
                    for (int i = 0; i + 1 < pier.Points.Count; i++)
                    {
                        var a = b.H.Centre + (double2)pier.Points[i];
                        var d = pier.Points[i + 1] - pier.Points[i];
                        float len = math.length(d);
                        if (len < 0.5f) continue;
                        var pa = FloatingOrigin.ToWorld(a, b.PierY[pi]);
                        if (math.lengthsq(pa.xz - cameraWorld.xz) > reach2) continue;
                        Add(PierKey, Matrix4x4.TRS(pa, Quaternion.Euler(0, math.degrees(math.atan2(d.x, d.y)), 0), new Vector3(BoatPlacement.PierHalf * 2f, 1f, len)));
                    }
                }
                foreach (var boat in b.Boats)
                {
                    if (n >= MaxDrawn) break;
                    var p = FloatingOrigin.ToWorld(boat.Pos, boat.Y);
                    if (math.lengthsq(p.xz - cameraWorld.xz) > reach2) continue;
                    n++;
                    var colour = boat.State == BoatState.Moored ? boat.Hull : boat.Tarp;
                    int key = ModelKey(boat.Kind, boat.State, colour, 1);
                    Model(key, boat.Kind, boat.State, colour, 1);
                    if (boat.Afloat)
                    {
                        float ph = boat.Phase;
                        float bob = 0.05f * (0.1f + 1.4f * wind) * math.sin(1.3f * t + ph);
                        float roll = (0.25f + 5f * wind) * math.sin(0.9f * t + ph * 1.7f);
                        float pitch = (0.12f + 2f * wind) * math.sin(1.1f * t + ph * 2.3f);
                        float swing = (0.3f + 3.7f * wind) * math.sin(0.15f * t + ph * 3.1f);
                        if (boat.State != BoatState.OnLand && boat.Kind != BoatKind.FishingBoat) swing *= 1.5f;
                        p.y += bob;
                        Add(key, Matrix4x4.TRS(p, Quaternion.Euler(pitch, math.degrees(boat.Yaw) + swing, roll), Vector3.one));
                    }
                    else
                    {
                        Add(key, Matrix4x4.TRS(p, Quaternion.Euler(0, math.degrees(boat.Yaw), 0), Vector3.one));
                        float keel = boat.Y - BoatRules.Draft(boat.Kind);
                        var foot = FloatingOrigin.ToWorld(boat.Pos, boat.Foot - 0.3f);
                        Add(CradleKey, Matrix4x4.TRS(foot, Quaternion.Euler(0, math.degrees(boat.Yaw), 0), new Vector3(1, math.max(0.3f, keel - boat.Foot + 0.3f), 1)));
                    }
                }
            }
            foreach (var c in courses)
            {
                if (n >= MaxDrawn) break;
                BoatPlacement.Pose(c, sceneSeconds, out var pos, out float yaw);
                var p = FloatingOrigin.ToWorld(pos, c.Y);
                if (math.lengthsq(p.xz - cameraWorld.xz) > (c.State == BoatState.Sailing ? 4f : 1f) * reach2) continue;   // sails read from afar
                n++;
                float ph = c.Phase * 6.2831853f;
                var right = new float2(math.cos(yaw), -math.sin(yaw));
                int side = math.dot(windDir, right) >= 0 ? 1 : -1;   // leeward
                float roll = c.State == BoatState.Sailing ? -side * BoatRules.Heel(weather.WindMs) + 1.5f * math.sin(0.8f * t + ph) : 1.5f * math.sin(0.9f * t + ph);
                float pitch = (c.State == BoatState.Sailing ? 2f : 1f) * math.sin(1.2f * t + ph * 1.3f);
                p.y += 0.04f * math.sin(1.4f * t + ph);
                int key = ModelKey(c.Kind, c.State, c.Hull, side);
                Model(key, c.Kind, c.State, c.Hull, side);
                Add(key, Matrix4x4.TRS(p, Quaternion.Euler(pitch, math.degrees(yaw), roll), Vector3.one));
            }
            DrawnLast = n;
            if (n == 0) return;
            if (cradle == null) cradle = BoatMesh.BuildCradle();
            if (pierMesh == null) pierMesh = BoatMesh.BuildPier();
            var rp = new RenderParams(material)
            {
                shadowCastingMode = hi ? ShadowCastingMode.On : ShadowCastingMode.Off,
                receiveShadows = true,
                camera = camera,
                worldBounds = new Bounds(cameraWorld, Vector3.one * (reach * 4 + 100)),
                lightProbeUsage = LightProbeUsage.Off,
                reflectionProbeUsage = ReflectionProbeUsage.Off,
            };
            foreach (var kv in batches)
            {
                int count = kv.Value.Count;
                if (count == 0) continue;
                var mesh = kv.Key == CradleKey ? cradle : kv.Key == PierKey ? pierMesh : meshes[kv.Key];
                if (scratch.Length < count) scratch = new Matrix4x4[math.ceilpow2(count)];
                kv.Value.CopyTo(scratch);
                for (int s = 0; s < count; s += 1023) Graphics.RenderMeshInstanced(rp, mesh, 0, scratch, math.min(1023, count - s), s);
            }
        }

        public void Dispose()
        {
            foreach (var m in meshes.Values) RallyObjects.Destroy(m);
            meshes.Clear();
            if (cradle != null) RallyObjects.Destroy(cradle);
            if (pierMesh != null) RallyObjects.Destroy(pierMesh);
            if (material != null) RallyObjects.Destroy(material);
            built.Clear(); courses.Clear();
        }
    }

    /// <summary>The game's world for the boats: the natural DTM and the tiles' lakes and rivers, the drawn ground, roads and houses.</summary>
    public sealed class TileBoatWorld : IBoatWorld
    {
        readonly TileWorld world;
        readonly ISightWorld sights;
        readonly HashSet<WaterBodies> seen = new HashSet<WaterBodies>();
        public TileBoatWorld(TileWorld world, ISightWorld sights) { this.world = world; this.sights = sights; }
        public bool Ready(Utm33 p) => world.FeaturesAt(p) != null && world.WaterBodiesAt(p) != null;
        public float Water(Utm33 p, out float surface, out bool sea)
        {
            float g = world.BaseHeightAt(p);
            sea = false; surface = 0f;
            if (float.IsNaN(g)) return 0f;
            var bodies = world.WaterAround(p);
            var ws = Rally.World.Water.WaterAt(bodies, p, g);
            surface = ws.SurfaceY;
            sea = g < 0.1f && !Rally.World.Water.InLakeOrRiver(bodies, p);
            return ws.Depth;
        }
        public float Ground(Utm33 p) => world.CarvedHeightAt(p);
        public IRoadQuery Roads => world.Roads;
        public void Houses(Bounds25833 bounds, List<FootprintBox> output) => sights.Houses(bounds, output);
        public void LakesNear(Utm33 p, double radius, List<(Utm33 origin, WaterBodies.Lake lake)> output)
        {
            seen.Clear();
            int r = (int)math.ceil(radius / TileScheduler.CoarseSize);
            for (int j = -r; j <= r; j++)
                for (int i = -r; i <= r; i++)
                {
                    var b = world.WaterBodiesAt(p + new double2(i * TileScheduler.CoarseSize, j * TileScheduler.CoarseSize));
                    if (b == null || !seen.Add(b)) continue;
                    foreach (var l in b.Lakes) output.Add((b.Origin, l));
                }
        }
    }
}
