using Rally.Core;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;

namespace Rally.Traffic
{
    /// <summary>
    /// Draws the traffic of a <see cref="TrafficSim"/> (plan_20261212_traffic §1.4): one <c>Graphics.RenderMeshInstanced</c> per (type, level)
    /// present with the per-instance paint and lamps in a MaterialPropertyBlock, plus a draw for the wheels. Levels (<see cref="VehicleMesh"/>):
    /// <see cref="Detailed"/> Near to <see cref="Lod0M"/>, Body to <see cref="NearM"/>, Far to <see cref="FarM"/>; on a phone's budget or once
    /// QUALITY turns full traffic off, one step coarser: Body, Mid, Far. Meshes and skins (<see cref="VehicleSkin"/>) are made when a type is
    /// first drawn at that level, a skin over a few frames (the type is its Far body until then). Headlights always on (dipped; high on a dark, empty road: TrafficSim.Beams), brake lights
    /// under −0.5 m/s², indicators by the planned turn, hazards when crashed; wheels roll with the speed and the front ones steer into the
    /// bend. The sim's EPSG:25833 poses become world positions through <see cref="FloatingOrigin"/> only here. The parked
    /// cars (<see cref="ParkedCars"/>) go into the same batches. No per-frame allocation.
    /// </summary>
    public sealed class TrafficView : System.IDisposable
    {
        public float Lod0M = 60f, NearM = 300f, FarM = 1000f;
        public bool Shadows = true;
        /// <summary>How dark it is, 0..1 (WindowLights.Darkness): the dipped lamps are <see cref="DippedAt"/> of a high beam's then.</summary>
        public float Dark;
        /// <summary>The full bodies, wheels and skins; off on a phone's budget and once QUALITY turns full traffic off.</summary>
        public bool Detailed = true;
        /// <summary>Draw calls issued last frame (FrameProbe / the probe log).</summary>
        public int Draws { get; private set; }
        public int Drawn { get; private set; }
        /// <summary>Metres from the camera to the nearest vehicle drawn last frame (the probe log).</summary>
        public float Nearest { get; private set; }

        readonly Material material;
        readonly Mesh[] bodies;            // by type × 4 levels (VehicleMesh.Near, Body, Mid, Far), made when first drawn
        readonly Mesh[] wheels = new Mesh[2];
        readonly Texture2D[] skins;
        Texture2D wheelSkin;
        Color32[] pixels;                  // of the skin in the making
        System.Collections.Generic.IEnumerator<bool> painting;
        int paintingType = -1, paintingSize;
        readonly float[] roll = new float[TrafficSim.Capacity], steer = new float[TrafficSim.Capacity], yawWas = new float[TrafficSim.Capacity];
        readonly int[] idWas = new int[TrafficSim.Capacity];
        double timeWas = double.NaN;
        readonly Matrix4x4[][] mats;
        readonly Vector4[][] paints, lamps;
        readonly int[] counts;
        readonly Matrix4x4[] wheelMats = new Matrix4x4[WheelsMost];
        readonly Vector4[] wheelPaint = new Vector4[WheelsMost], wheelLamps = new Vector4[WheelsMost];
        /// <summary>Wheels drawn at most: every vehicle of the sim's and 64 parked ones.</summary>
        const int WheelsMost = (TrafficSim.Capacity + 64) * 4;
        readonly MaterialPropertyBlock[] mpbs;
        readonly Vector3[] centres = new Vector3[4];
        static readonly int PaintId = Shader.PropertyToID("_Paint"), LampsId = Shader.PropertyToID("_Lamps"), SkinId = Shader.PropertyToID("_Skin"),
            DirtId = Shader.PropertyToID("_Dirt"), PlainId = Shader.PropertyToID("_Plain"), RoadWinterId = Shader.PropertyToID("_RoadWinter"), HeadDipId = Shader.PropertyToID("_HeadDip");
        const int Levels = 4, FarLevel = 3;
        const float WheelsTurnM = 100f;

        /// <summary>The Resources path of the instancing material asset.</summary>
        public const string MaterialPath = "Traffic/TrafficBody";

        public TrafficView()
        {
            // From the material asset, not new Material(shader): a build keeps a shader's instancing variants only when a material asset
            // with instancing on uses it (GraphicsSettings instancing stripping "Strip Unused"); without them nothing showed on the web.
            material = new Material(Resources.Load<Material>(MaterialPath)) { name = "TrafficBody" };
            var types = VehicleSheet.All;
            bodies = new Mesh[types.Length * Levels]; skins = new Texture2D[types.Length];
            int batches = types.Length * Levels;
            mats = new Matrix4x4[batches][]; paints = new Vector4[batches][]; lamps = new Vector4[batches][]; counts = new int[batches];
            mpbs = new MaterialPropertyBlock[batches + 1];
            for (int b = 0; b <= batches; b++) mpbs[b] = new MaterialPropertyBlock();   // one per draw: a queued draw keeps its own block
            for (int b = 0; b < batches; b++) { mats[b] = new Matrix4x4[TrafficSim.Capacity]; paints[b] = new Vector4[TrafficSim.Capacity]; lamps[b] = new Vector4[TrafficSim.Capacity]; }
            for (int i = 0; i < wheelPaint.Length; i++) { wheelPaint[i] = new Vector4(1, 1, 1, 0.6f); wheelLamps[i] = Vector4.zero; }
        }

        /// <summary>A dipped lamp seen from in front, of the high beam's brightness: by day the glass is as bright as the light about it, at night a driver must see the road beside a meeting car (owner 2026-12-27). Pure, for tests.</summary>
        public static float DippedAt(float dark) => math.lerp(1f, 0.2f, math.saturate(dark));

        /// <summary>The level drawn at <paramref name="d"/> metres: 0 Near, 1 Body, 2 Mid, 3 Far. Pure, for tests.</summary>
        public static int Level(float d, float lod0M, float nearM, bool detailed) => d >= nearM ? FarLevel : (d < lod0M ? 0 : 1) + (detailed ? 0 : 1);

        /// <summary>The drawn road surface of a graded road height, where the player's tyres stand too (TileWorld.HeightAt on a carriageway). Until
        /// 2026-12-22 the ribbon's own lift was left out: every car stood 22 cm deep in the asphalt, its wheels half gone.</summary>
        public static float RoadTop(float roadY) => roadY + RoadConstants.RoadLift + RoadConstants.SurfaceLift(0f, RoadConstants.MinHalf);

        /// <summary>The road's dirt on the cars (rgb, amount): a little dust, and grey salt and slush where the road has its winter
        /// (<c>_RoadWinter</c>, GameController.RoadsideWinter: the road's snow window by height). Pure, for tests.</summary>
        public static Vector4 Dirt(Vector4 roadWinter, float height)
        {
            float w = math.smoothstep(0f, 0.6f, math.min(roadWinter.x + roadWinter.y * math.max(height, 0f), roadWinter.z));
            return Vector4.Lerp(new Vector4(0.13f, 0.115f, 0.09f, 0.25f), new Vector4(0.36f, 0.36f, 0.35f, 0.65f), w);
        }

        Mesh BodyMesh(int type, int level)
        {
            ref var m = ref bodies[type * Levels + level];
            if (m == null) { var t = VehicleSheet.All[type]; m = level == 0 ? VehicleMesh.Near(t) : level == 1 ? VehicleMesh.Body(t) : level == 2 ? VehicleMesh.Mid(t) : VehicleMesh.Far(t); }
            return m;
        }

        /// <summary>Paints the skin of <paramref name="want"/> (−1: none asked for), one step a frame.</summary>
        void Paint(int want)
        {
            if (painting == null)
            {
                if (want < 0) return;
                paintingType = want; paintingSize = Detailed ? VehicleSkin.Layout : VehicleSkin.Layout / 2;
                if (pixels == null || pixels.Length != paintingSize * paintingSize) pixels = new Color32[paintingSize * paintingSize];
                painting = VehicleSkin.Steps(VehicleSheet.All[want], pixels, paintingSize).GetEnumerator();
            }
            if (painting.MoveNext()) return;
            painting = null;
            skins[paintingType] = VehicleSkin.Texture(pixels, paintingSize, 5);
            if (System.Array.TrueForAll(skins, x => x != null)) pixels = null;
        }

        /// <summary>The lamp state of a vehicle at time <paramref name="t"/> (s): (dipped + tail: 2 with the high beam, brake, left, right); indicators blink at 1.5 Hz.</summary>
        public static Vector4 Lamps(in TrafficCar c, double t)
        {
            float blink = math.frac((float)(t * 1.5)) < 0.5f ? 1f : 0f;
            if (c.State == CarState.Crashed) return new Vector4(1, 0, blink, blink);
            if (c.State == CarState.Parked) return Vector4.zero;
            return new Vector4(c.High ? 2 : 1, c.A < -0.5f || c.V < 0.2f ? 1 : 0, c.Indicator < 0 ? blink : 0, c.Indicator > 0 ? blink : 0);
        }

        /// <summary>Queues this frame's instanced draws of the live vehicles within FarM of <paramref name="camera"/>.</summary>
        /// <param name="camera">Where to measure the distance from.</param>
        /// <param name="drawCamera">The camera to draw for; null draws for every camera (the boats' and birds' way).</param>
        /// <param name="still">The parked cars (ParkedCars.Still), the first <paramref name="stillCount"/> of them, drawn to <paramref name="stillM"/> m; <paramref name="sim"/> may be null then.</param>
        public void Draw(TrafficSim sim, Camera camera, double time, Camera drawCamera, StillCar[] still = null, int stillCount = 0, float stillM = 0f)
        {
            Draws = 0; Drawn = 0; Nearest = float.PositiveInfinity;
            bool moving = sim != null && sim.Net != null;
            if (!moving && stillCount == 0 || camera == null) return;
            var types = VehicleSheet.All;
            System.Array.Clear(counts, 0, counts.Length);
            int wheelCount = 0, wantSkin = -1;
            float dt = double.IsNaN(timeWas) ? 0f : math.clamp((float)(time - timeWas), 0f, 0.1f);
            timeWas = time;
            var cam = camera.transform.position;
            for (int i = 0; moving && i < TrafficSim.Capacity; i++)
            {
                var c = sim.Cars[i];
                if (!c.Alive) continue;
                sim.Pose(i, out var p, out var t, out float y);
                var w = FloatingOrigin.ToWorld(new Utm33(p.x, p.y), RoadTop(y));
                float d = math.distance((float3)cam, w);
                if (d > FarM) continue;
                Nearest = math.min(Nearest, d);
                var type = types[c.Type];
                var rot = Quaternion.LookRotation(new Vector3((float)t.x, 0, (float)t.y), Vector3.up);
                int level = Level(d, Lod0M, NearM, Detailed);
                bool wheeled = level != FarLevel;
                if (wheeled && skins[c.Type] == null) { if (wantSkin < 0) wantSkin = c.Type; level = FarLevel; }
                int b = c.Type * Levels + level;
                mats[b][counts[b]] = Matrix4x4.TRS(w, rot, Vector3.one);
                paints[b][counts[b]] = new Vector4(c.Paint.x, c.Paint.y, c.Paint.z, 0.3f + 0.7f * ((c.Seed >> 7 & 255) / 255f));   // w: how dirty
                lamps[b][counts[b]] = Lamps(c, time);
                counts[b]++;
                Drawn++;
                if (!wheeled) continue;
                // The wheels: rolled on by the speed; the front pair turned by the bend driven (the heading's change over the metres). Too far
                // away to see it (WheelsTurnM): as they stand.
                Quaternion spin = Quaternion.identity, front = spin;
                if (d < WheelsTurnM)
                {
                    float yaw = math.atan2((float)t.x, (float)t.y), run = c.V * dt;
                    if (idWas[i] != c.Id) { idWas[i] = c.Id; steer[i] = 0f; }
                    else if (run > 0.01f)
                    {
                        float turn = math.atan(Mathf.DeltaAngle(math.degrees(yawWas[i]), math.degrees(yaw)) * Mathf.Deg2Rad / run * type.Wheelbase);
                        steer[i] = math.lerp(steer[i], math.clamp(turn, -0.6f, 0.6f), math.saturate(dt * 6f));
                    }
                    yawWas[i] = yaw;
                    roll[i] = math.fmod(roll[i] + run / type.WheelRadius, 2f * math.PI);
                    spin = Quaternion.AngleAxis(roll[i] * Mathf.Rad2Deg, Vector3.right);
                    front = Quaternion.AngleAxis(steer[i] * Mathf.Rad2Deg, Vector3.up) * spin;
                }
                else idWas[i] = 0;
                VehicleMesh.Wheels(type, centres, out var scale);
                var m = mats[b][counts[b] - 1];
                for (int k = 0; k < 4; k++) wheelMats[wheelCount++] = m * Matrix4x4.TRS(centres[k], k < 2 ? front : spin, scale);
            }
            if (stillCount > 0) AddStill(still, stillCount, stillM, camera, ref wheelCount, ref wantSkin);
            Paint(wantSkin);
            material.SetFloat(PlainId, Detailed ? 0f : 1f);
            material.SetFloat(HeadDipId, DippedAt(Dark));
            material.SetVector(DirtId, Dirt(Shader.GetGlobalVector(RoadWinterId), cam.y));
            var rp = new RenderParams(material)
            {
                receiveShadows = true, camera = drawCamera,
                worldBounds = new Bounds(cam, Vector3.one * (FarM * 2 + 100)),
                lightProbeUsage = LightProbeUsage.Off, reflectionProbeUsage = ReflectionProbeUsage.Off,
            };
            for (int b = 0; b < counts.Length; b++)
            {
                if (counts[b] == 0) continue;
                int type = b / Levels, level = b % Levels;
                rp.shadowCastingMode = level != FarLevel && Shadows && !(Detailed && level == 2) ? ShadowCastingMode.On : ShadowCastingMode.Off;   // Mid beside full bodies: a parked car past 80 m
                mpbs[b].SetVectorArray(PaintId, paints[b]); mpbs[b].SetVectorArray(LampsId, lamps[b]); if (level != FarLevel) mpbs[b].SetTexture(SkinId, skins[type]); rp.matProps = mpbs[b];
                Graphics.RenderMeshInstanced(rp, BodyMesh(type, level), 0, mats[b], counts[b]);
                Draws++;
            }
            if (wheelCount > 0)
            {
                if (wheelSkin == null) { int n = Detailed ? 128 : 64; wheelSkin = VehicleSkin.Texture(VehicleSkin.Wheel(n), n, 5); }
                ref var wheel = ref wheels[Detailed ? 0 : 1];
                if (wheel == null) wheel = VehicleMesh.Wheel(Detailed);
                rp.shadowCastingMode = ShadowCastingMode.Off;
                var wp = mpbs[counts.Length]; wp.SetVectorArray(PaintId, wheelPaint); wp.SetVectorArray(LampsId, wheelLamps); wp.SetTexture(SkinId, wheelSkin); rp.matProps = wp;
                Graphics.RenderMeshInstanced(rp, wheel, 0, wheelMats, wheelCount);
                Draws++;
            }
        }

        /// <summary>The level a parked car is drawn at: a step coarser sooner than one that drives, for there are more of them. Pure, for tests.</summary>
        public static int StillLevel(float d, bool detailed) => detailed ? d < 30f ? 0 : d < 80f ? 1 : d < 200f ? 2 : FarLevel : d < 20f ? 1 : d < 80f ? 2 : FarLevel;

        /// <summary>Parked cars drawn last frame.</summary>
        public int StillDrawn { get; private set; }

        /// <summary>
        /// The parked cars into this frame's batches: lamps off, wheels straight, their snow in the lamp value (−1 … 0: Rally/TrafficBody). What is behind the camera is left out past the reach of
        /// its shadow; a car grows out of the ground over the last tenth of the range, where it is a few pixels high.
        /// </summary>
        void AddStill(StillCar[] still, int count, float range, Camera camera, ref int wheelCount, ref int wantSkin)
        {
            var types = VehicleSheet.All; Vector3 eye = camera.transform.position, look = camera.transform.forward;
            float tan = math.tan(math.radians(camera.fieldOfView) * 0.5f), edge = 1f / math.sqrt(1f + tan * tan * (1f + camera.aspect * camera.aspect)) - 0.08f;   // the cosine to the picture's corner
            StillDrawn = 0;
            for (int i = 0; i < count; i++)
            {
                ref var s = ref still[i];
                var to = s.At - eye; float d = to.magnitude;
                if (d > range || d > 45f && Vector3.Dot(to, look) < edge * d) continue;
                int level = StillLevel(d, Detailed); bool wheeled = level != FarLevel;
                if (wheeled && skins[s.Type] == null) { if (wantSkin < 0) wantSkin = s.Type; level = FarLevel; }
                int b = s.Type * Levels + level;
                if (counts[b] == TrafficSim.Capacity) continue;
                float grow = math.saturate((range - d) / (0.1f * range));
                var m = Matrix4x4.TRS(s.At, s.Turn, new Vector3(1f, grow, 1f));
                mats[b][counts[b]] = m; paints[b][counts[b]] = s.Paint; lamps[b][counts[b]] = new Vector4(-s.Snow, 0, 0, 0);
                counts[b]++; StillDrawn++;
                if (!wheeled || wheelCount + 4 > WheelsMost) continue;
                VehicleMesh.Wheels(types[s.Type], centres, out var scale);
                for (int k = 0; k < 4; k++) wheelMats[wheelCount++] = m * Matrix4x4.TRS(centres[k], Quaternion.identity, scale);
            }
        }

        public void Dispose()
        {
            foreach (var m in bodies) Object.Destroy(m);
            foreach (var m in wheels) Object.Destroy(m);
            foreach (var x in skins) Object.Destroy(x);
            Object.Destroy(wheelSkin);
            Object.Destroy(material);
        }
    }
}
