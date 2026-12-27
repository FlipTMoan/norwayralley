using System;
using System.Collections.Generic;
using Rally.Core;
using Rally.Geo;
using Rally.Roads;
using Rally.World;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;

namespace Rally.Traffic
{
    /// <summary>One car of a train as it stands in the world now (contacts, clicks, sound).</summary>
    public struct TrainBox { public float3 Middle; public float2 Forward; public float HalfLength, HalfWidth, Speed; public int Train; }

    /// <summary>
    /// The trains near the player on the tracks as they are drawn (tasks/plan_20261226_trains.md): <see cref="TrainClock"/> says where they are, every car stands on its two
    /// pivots on OSM's line at the drawn bed's height (<see cref="RailMesh.SurfaceY(RoadGraph, double2)"/>, a deck on a bridge, the table's height where nothing is drawn yet)
    /// and is not drawn inside a tunnel. One renderer per car, at most <see cref="MaxTrains"/> trains; near and far meshes made when first seen. Same trains for everybody:
    /// nothing here moves one.
    /// </summary>
    public sealed class TrainView : IDisposable
    {
        /// <summary>Trains drawn at most, how far (m), full cars to here, and whether the near ones cast shadows. Set by the game from the device and QUALITY.</summary>
        public int MaxTrains = 6; public float DrawM = 3000f, NearM = 260f, ShadowM = 160f; public bool Plain;
        /// <summary>The tracks of the tile at a place (null: not in), and the drawn roads.</summary>
        public Func<double2, List<RoadWay>> RailsAt; public RoadGraph Roads;

        public readonly TrainClock Clock;
        /// <summary>The trains drawn now, the nearest first, and the cars of theirs that can be seen.</summary>
        public readonly List<TrainNow> Now = new List<TrainNow>();
        public readonly List<TrainBox> Boxes = new List<TrainBox>();
        /// <summary>Every train within the search radius, drawn or not (level crossings).</summary>
        public readonly List<TrainNow> Around = new List<TrainNow>();
        public const double SearchM = 6500;

        sealed class CarSlot { public GameObject Go; public MeshFilter Filter; public MeshRenderer Renderer; public string Key; public float4 Ends = float.NaN; public bool Shadow; }
        sealed class Slot { public readonly List<CarSlot> Cars = new List<CarSlot>(); public TrainRun Run; }
        readonly List<Slot> slots = new List<Slot>();
        readonly Dictionary<string, Mesh> meshes = new Dictionary<string, Mesh>();
        readonly Dictionary<TrainConsist, string[]> keys = new Dictionary<TrainConsist, string[]>();
        readonly Transform root; readonly Material material; readonly MaterialPropertyBlock block = new MaterialPropertyBlock();
        static readonly int EndsId = Shader.PropertyToID("_Ends"), PlainId = Shader.PropertyToID("_Plain");
        int made; DateTime was; double2 searchedAt; float nextSearch; bool plainWas;

        public TrainView(TrainClock clock, Transform parent)
        {
            Clock = clock;
            root = new GameObject("Trains").transform; root.SetParent(parent, false);
            var shader = Resources.Load<Shader>("Trains/Train");
            if (shader != null) material = new Material(shader) { name = "Train" };
        }

        // ---- the track under a wheel --------------------------------------------------------------------------------------------------

        const float NodeStep = 4f;
        struct Node { public float2 Off; public float Y; public int Seen; }
        readonly Dictionary<int, Node[]> nodes = new Dictionary<int, Node[]>(); int seen = 1;

        /// <summary>OSM's line and the drawn height beside a point of the table's line, every 4 m, kept until roads are drawn again.</summary>
        Node NodeAt(int link, int k)
        {
            if (!nodes.TryGetValue(link, out var l)) nodes[link] = l = new Node[(int)(Clock.Rail.Links[link].Length / NodeStep) + 3];
            k = math.clamp(k, 0, l.Length - 1);
            if (l[k].Seen == seen) return l[k];
            float s = math.min(k * NodeStep, Clock.Rail.Links[link].Length); var p = Clock.Rail.At(link, s, out var d); var q = p;
            var rails = RailsAt?.Invoke(p); if (rails != null && RailTracks.Snap(rails, p, d, out var on)) q = on;
            float y = Clock.Rail.Height(link, s) + RailTracks.Top;
            if (rails != null && Roads != null && Clock.Rail.KindAt(link, s) == RailLines.Ground) { float drawn = RailMesh.SurfaceY(Roads, q); if (!float.IsNaN(drawn) && math.abs(drawn - y) < 4f) y = drawn; }
            return l[k] = new Node { Off = (float2)(q - p), Y = y + RailMesh.RailTop, Seen = seen };
        }

        /// <summary>The top of the rails' middle on a leg.</summary>
        public double2 Track(TrainLeg leg, double s, out float y, out double2 facing, out byte kind)
        {
            var p = Clock.At(leg, s, out int link, out float along, out facing); float k = math.clamp(along, 0f, Clock.Rail.Links[link].Length) / NodeStep; int i = (int)k; k -= i;
            var a = NodeAt(link, i); var b = NodeAt(link, i + 1); y = math.lerp(a.Y, b.Y, k); kind = Clock.Rail.KindAt(link, along);
            return p + math.lerp(a.Off, b.Off, k);
        }

        /// <summary>Roads or tracks were drawn again: the heights are read again.</summary>
        public void Changed() => seen++;

        // ---- every frame --------------------------------------------------------------------------------------------------------------

        /// <summary>Moves the trains to where they are at a local moment.</summary>
        public void Update(DateTime local, float3 eye)
        {
            Boxes.Clear(); made = 0;
            var u = FloatingOrigin.ToUtm(eye); var here = new double2(u.E, u.N);
            bool look = Time.unscaledTime >= nextSearch || math.abs((local - was).TotalSeconds) > 5 || math.distance(here, searchedAt) > 200;
            if (look) { Clock.Near(local, here, SearchM, Around); Trim(); searchedAt = here; nextSearch = Time.unscaledTime + 0.5f; }
            else
                for (int i = 0; i < Around.Count; i++)
                {
                    var n = Around[i]; n.T += (local - was).TotalMinutes; n.Pose = n.Run.Pose(n.T);
                    n.At = Clock.At(n.Run.Pattern.Legs[n.Pose.Leg], n.Pose.S, out _, out _, out _); n.Distance = (float)math.distance(n.At, here); Around[i] = n;
                }
            was = local;
            Now.Clear(); foreach (var n in Around) if (Now.Count < MaxTrains && n.Distance - n.Run.Consist.Length * 0.5f < DrawM) Now.Add(n);
            if (material == null) return;
            if (Plain != plainWas) { plainWas = Plain; material.SetFloat(PlainId, Plain ? 1f : 0f); }
            // a train keeps its slot while it is drawn
            foreach (var s in slots) { bool on = false; foreach (var n in Now) on |= s.Run == n.Run; if (!on && s.Run != null) { s.Run = null; foreach (var c in s.Cars) if (c.Go.activeSelf) c.Go.SetActive(false); } }
            for (int i = 0; i < Now.Count; i++)
            {
                Slot slot = null, free = null; foreach (var s in slots) { if (s.Run == Now[i].Run) slot = s; else if (s.Run == null) free ??= s; }
                if (slot == null) { slot = free; if (slot == null) slots.Add(slot = new Slot()); slot.Run = Now[i].Run; }
                Place(slot, Now[i], i, eye);
            }
        }

        const int KeptMeshes = 24;
        /// <summary>Memory: with no train drawn for a while no car's mesh and no track's heights are kept; on a busy line at most <see cref="KeptMeshes"/> meshes that no car wears.</summary>
        void Trim()
        {
            if (Now.Count > 0) idle = Time.unscaledTime;
            bool all = Time.unscaledTime - idle > 30f; if (all) nodes.Clear();
            if (meshes.Count == 0 || !all && meshes.Count <= KeptMeshes) return;
            worn.Clear();
            foreach (var s in slots) foreach (var c in s.Cars) { if (s.Run != null && c.Key != null) worn.Add(c.Key); else if (c.Key != null) { c.Key = null; c.Filter.sharedMesh = null; } }
            gone.Clear(); foreach (var k in meshes.Keys) if (!worn.Contains(k)) gone.Add(k);
            foreach (var k in gone) { UnityEngine.Object.Destroy(meshes[k]); meshes.Remove(k); }
            if (gone.Count > 0) RallyLog.Info($"trains: {gone.Count} car meshes let go, {meshes.Count} kept{(all ? " (no train drawn for 30 s)" : "")}");
        }
        readonly HashSet<string> worn = new HashSet<string>(); readonly List<string> gone = new List<string>(); float idle;

        void Place(Slot slot, in TrainNow n, int index, float3 eye)
        {
            var consist = n.Run.Consist; var leg = n.Run.Pattern.Legs[n.Pose.Leg]; double front = n.Pose.S + consist.Length * 0.5;
            while (slot.Cars.Count < consist.Cars.Length)
            {
                var go = new GameObject("Car"); go.transform.SetParent(root, false); go.SetActive(false);
                var r = go.AddComponent<MeshRenderer>(); r.sharedMaterial = material; r.shadowCastingMode = ShadowCastingMode.Off; r.lightProbeUsage = LightProbeUsage.Off; r.reflectionProbeUsage = ReflectionProbeUsage.Off;
                slot.Cars.Add(new CarSlot { Go = go, Filter = go.AddComponent<MeshFilter>(), Renderer = r });
            }
            for (int c = 0; c < slot.Cars.Count; c++)
            {
                var s = slot.Cars[c]; bool on = c < consist.Cars.Length;
                if (on)
                {
                    ref var car = ref consist.Cars[c]; double middle = front - FromFront(consist, c) - car.Length * 0.5;
                    var a = Track(leg, middle + car.Front, out float ya, out _, out byte ka); var b = Track(leg, middle - car.Rear, out float yb, out _, out byte kb);
                    // inside a tunnel, or past the end of the track (at the border): nothing to see
                    on = !(ka == RailLines.Tunnel && kb == RailLines.Tunnel && Deep(leg, middle, car.Length * 0.5f)) && middle - car.Length * 0.5 > -1 && middle + car.Length * 0.5 < leg.Length + 1;
                    if (on)
                    {
                        var wa = FloatingOrigin.ToWorld(new Utm33(a.x, a.y), ya); var wb = FloatingOrigin.ToWorld(new Utm33(b.x, b.y), yb); var d = math.normalize(wa - wb);
                        var at = wb + d * car.Rear; float far = math.distance(at, eye);
                        s.Go.transform.SetPositionAndRotation(at, Quaternion.LookRotation(d, Vector3.up));
                        bool ready = Dress(s, consist, c, far);
                        Boxes.Add(new TrainBox { Middle = at, Forward = math.normalizesafe(d.xz, new float2(0, 1)), HalfLength = car.Length * 0.5f, HalfWidth = 1.5f, Speed = n.Pose.V, Train = index });
                        on = ready;
                    }
                }
                if (s.Go.activeSelf != on) s.Go.SetActive(on);
            }
        }

        static float FromFront(TrainConsist c, int car) { float f = 0; for (int i = 0; i < car; i++) f += c.Cars[i].Length; return f; }

        /// <summary>Both ends of a car are in the tunnel, not only its pivots.</summary>
        bool Deep(TrainLeg leg, double middle, float half)
        {
            foreach (int e in new[] { -1, 1 }) { Clock.At(leg, middle + e * half, out int link, out float along, out _); if (Clock.Rail.KindAt(link, along) != RailLines.Tunnel) return false; }
            return true;
        }

        /// <summary>The car's mesh, shadow and lamps; false while its mesh waits (one is made a frame).</summary>
        bool Dress(CarSlot s, TrainConsist consist, int c, float far)
        {
            if (!keys.TryGetValue(consist, out var k)) { keys[consist] = k = new string[consist.Cars.Length * 2]; for (int i = 0; i < k.Length; i++) k[i] = TrainMesh.Key(consist.Cars[i / 2], i % 2); }
            // (a little hysteresis: no flicker at the limit)
            bool near = far < NearM * (s.Key == k[c * 2] ? 1.1f : 1f); var key = k[c * 2 + (near ? 0 : 1)];
            if (s.Key != key)
            {
                if (!meshes.TryGetValue(key, out var m) && made > 0) return s.Key == k[c * 2] || s.Key == k[c * 2 + 1];   // until then as it was, or not there
                if (m == null) { made++; m = TrainMesh.Build(consist.Cars[c], near ? TrainMesh.Near : TrainMesh.Far); if (!Application.isEditor) m.UploadMeshData(true); meshes[key] = m; }
                s.Filter.sharedMesh = m; s.Key = key;
            }
            bool shadow = far < ShadowM; if (s.Shadow != shadow) { s.Shadow = shadow; s.Renderer.shadowCastingMode = shadow ? ShadowCastingMode.On : ShadowCastingMode.Off; }
            // white lamps in front, red behind; none between two sets
            var ends = new float4(c == 0 ? 1 : 0, c == consist.Cars.Length - 1 ? -1 : 0, 1, 0.22f);
            if (math.any(ends != s.Ends)) { s.Ends = ends; block.SetVector(EndsId, ends); s.Renderer.SetPropertyBlock(block); }
            return true;
        }

        public void Dispose()
        {
            foreach (var m in meshes.Values) UnityEngine.Object.Destroy(m); meshes.Clear();
            if (material != null) UnityEngine.Object.Destroy(material);
            if (root != null) UnityEngine.Object.Destroy(root.gameObject);
        }
    }
}
