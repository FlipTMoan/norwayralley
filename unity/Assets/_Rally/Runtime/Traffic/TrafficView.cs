using Rally.Core;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;

namespace Rally.Traffic
{
    /// <summary>
    /// Draws the traffic of a <see cref="TrafficSim"/> (plan_20261212_traffic §1.4): one <c>Graphics.RenderMeshInstanced</c> per (type, LOD) present
    /// with the per-instance paint and lamps in a MaterialPropertyBlock, plus one draw for every wheel near the camera. LOD0 (the rounded
    /// body with pillars, wheel wells and mirrors, <see cref="VehicleMesh.Near"/>) to <see cref="Lod0M"/>, LOD1 (the plain body) to
    /// <see cref="NearM"/>, LOD2 (a box with lamps) to <see cref="FarM"/>, nothing beyond. Headlights (dipped)
    /// always on, brake lights under −0.5 m/s², indicators by the planned turn, hazards when crashed. The sim's EPSG:25833 poses become
    /// world positions through <see cref="FloatingOrigin"/> only here. No per-frame allocation.
    /// </summary>
    public sealed class TrafficView : System.IDisposable
    {
        public float Lod0M = 60f, NearM = 300f, FarM = 1000f;
        public bool Shadows = true;
        /// <summary>Draw calls issued last frame (FrameProbe / the probe log).</summary>
        public int Draws { get; private set; }
        public int Drawn { get; private set; }
        /// <summary>Metres from the camera to the nearest vehicle drawn last frame (the probe log).</summary>
        public float Nearest { get; private set; }

        readonly Material material;
        readonly Mesh[] nears, bodies, fars;
        readonly Mesh wheel;
        readonly Matrix4x4[][] mats;
        readonly Vector4[][] paints, lamps;
        readonly int[] counts;
        readonly Matrix4x4[] wheelMats = new Matrix4x4[TrafficSim.Capacity * 4];
        readonly Vector4[] wheelPaint = new Vector4[TrafficSim.Capacity * 4], wheelLamps = new Vector4[TrafficSim.Capacity * 4];
        readonly MaterialPropertyBlock[] mpbs;
        readonly Vector3[] centres = new Vector3[4];
        static readonly int PaintId = Shader.PropertyToID("_Paint"), LampsId = Shader.PropertyToID("_Lamps");

        /// <summary>The Resources path of the instancing material asset.</summary>
        public const string MaterialPath = "Traffic/TrafficBody";

        public TrafficView()
        {
            // From the material asset, not new Material(shader): a build keeps a shader's instancing variants only when a material asset
            // with instancing on uses it (GraphicsSettings instancing stripping "Strip Unused"); without them nothing showed on the web.
            material = new Material(Resources.Load<Material>(MaterialPath)) { name = "TrafficBody" };
            var types = VehicleSheet.All;
            nears = new Mesh[types.Length]; bodies = new Mesh[types.Length]; fars = new Mesh[types.Length];
            for (int i = 0; i < types.Length; i++) { nears[i] = VehicleMesh.Near(types[i]); bodies[i] = VehicleMesh.Body(types[i]); fars[i] = VehicleMesh.Far(types[i]); }
            wheel = VehicleMesh.Wheel();
            int batches = types.Length * 3;
            mats = new Matrix4x4[batches][]; paints = new Vector4[batches][]; lamps = new Vector4[batches][]; counts = new int[batches];
            mpbs = new MaterialPropertyBlock[batches + 1];
            for (int b = 0; b <= batches; b++) mpbs[b] = new MaterialPropertyBlock();   // one per draw: a queued draw keeps its own block
            for (int b = 0; b < batches; b++) { mats[b] = new Matrix4x4[TrafficSim.Capacity]; paints[b] = new Vector4[TrafficSim.Capacity]; lamps[b] = new Vector4[TrafficSim.Capacity]; }
            for (int i = 0; i < wheelPaint.Length; i++) { wheelPaint[i] = Vector4.one; wheelLamps[i] = Vector4.zero; }
        }

        /// <summary>The lamp state of a vehicle at time <paramref name="t"/> (s): (dipped + tail, brake, left, right); indicators blink at 1.5 Hz.</summary>
        public static Vector4 Lamps(in TrafficCar c, double t)
        {
            float blink = math.frac((float)(t * 1.5)) < 0.5f ? 1f : 0f;
            if (c.State == CarState.Crashed) return new Vector4(1, 0, blink, blink);
            if (c.State == CarState.Parked) return Vector4.zero;
            return new Vector4(1, c.A < -0.5f || c.V < 0.2f ? 1 : 0, c.Indicator < 0 ? blink : 0, c.Indicator > 0 ? blink : 0);
        }

        /// <summary>Queues this frame's instanced draws of the live vehicles within FarM of <paramref name="camera"/>.</summary>
        /// <param name="camera">Where to measure the distance from.</param>
        /// <param name="drawCamera">The camera to draw for; null draws for every camera (the boats' and birds' way).</param>
        public void Draw(TrafficSim sim, Camera camera, double time, Camera drawCamera)
        {
            Draws = 0; Drawn = 0; Nearest = float.PositiveInfinity;
            if (sim == null || sim.Net == null || camera == null) return;
            var types = VehicleSheet.All;
            System.Array.Clear(counts, 0, counts.Length);
            int wheels = 0;
            var cam = camera.transform.position;
            for (int i = 0; i < TrafficSim.Capacity; i++)
            {
                var c = sim.Cars[i];
                if (!c.Alive) continue;
                sim.Pose(i, out var p, out var t, out float y);
                var w = FloatingOrigin.ToWorld(new Utm33(p.x, p.y), y + RoadConstants.RoadLift);
                float d = math.distance((float3)cam, w);
                if (d > FarM) continue;
                Nearest = math.min(Nearest, d);
                var type = types[c.Type];
                var rot = Quaternion.LookRotation(new Vector3((float)t.x, 0, (float)t.y), Vector3.up);
                bool near = d < NearM;
                int b = c.Type * 3 + (d < Lod0M ? 0 : near ? 1 : 2);
                mats[b][counts[b]] = Matrix4x4.TRS(w, rot, Vector3.one);
                paints[b][counts[b]] = new Vector4(c.Paint.x, c.Paint.y, c.Paint.z, 1);
                lamps[b][counts[b]] = Lamps(c, time);
                counts[b]++;
                Drawn++;
                if (!near) continue;
                VehicleMesh.Wheels(type, centres, out var scale);
                var m = mats[b][counts[b] - 1];
                for (int k = 0; k < 4; k++) wheelMats[wheels++] = m * Matrix4x4.TRS(centres[k], Quaternion.identity, scale);
            }
            var rp = new RenderParams(material)
            {
                receiveShadows = true, camera = drawCamera,
                worldBounds = new Bounds(cam, Vector3.one * (FarM * 2 + 100)),
                lightProbeUsage = LightProbeUsage.Off, reflectionProbeUsage = ReflectionProbeUsage.Off,
            };
            for (int b = 0; b < counts.Length; b++)
            {
                if (counts[b] == 0) continue;
                int lod = b % 3;
                rp.shadowCastingMode = lod < 2 && Shadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
                mpbs[b].SetVectorArray(PaintId, paints[b]); mpbs[b].SetVectorArray(LampsId, lamps[b]); rp.matProps = mpbs[b];
                Graphics.RenderMeshInstanced(rp, (lod == 0 ? nears : lod == 1 ? bodies : fars)[b / 3], 0, mats[b], counts[b]);
                Draws++;
            }
            if (wheels > 0)
            {
                rp.shadowCastingMode = ShadowCastingMode.Off;
                var wp = mpbs[counts.Length]; wp.SetVectorArray(PaintId, wheelPaint); wp.SetVectorArray(LampsId, wheelLamps); rp.matProps = wp;
                Graphics.RenderMeshInstanced(rp, wheel, 0, wheelMats, wheels);
                Draws++;
            }
        }

        public void Dispose()
        {
            foreach (var m in nears) Object.Destroy(m);
            foreach (var m in bodies) Object.Destroy(m);
            foreach (var m in fars) Object.Destroy(m);
            Object.Destroy(wheel);
            Object.Destroy(material);
        }
    }
}
