using System;
using System.Collections.Generic;
using Rally.Core;
using Rally.Geo;
using Rally.World;
using Unity.Mathematics;
using UnityEngine;

namespace Rally.Roads
{
    /// <summary>
    /// Level crossings of the trains' tracks (tasks/plan_20261226_trains.md): red flashing lamps beside the road on both sides and barriers across the lane, down before a train
    /// comes and up again behind it. What stands there is OSM's (<see cref="RailLines.SiteKind"/>), else by the road: barriers on public roads, nothing but signs on tracks and
    /// driveways. The lamps are a dark signal plant like NVDB's (World/Signals): everything that stops for red stops there, and a train's coming switches its flash on.
    /// When it closes follows from the timetable alone, so all in a friends' room see the same.
    /// </summary>
    public sealed class LevelCrossings : IDisposable
    {
        /// <summary>Seconds before the train's front is there: the lamps begin, the barriers start down, they are down. After its end: they start up, they are up, the lamps go out.</summary>
        public const float Warn = 38f, Lower = 31f, Down = 23f, Raise = 1.5f, Up = 7.5f;
        public const string Use = "Planovergang", NvdbUse = "Jernbane";
        /// <summary>The nearest rail's middle to the post (m, square to the track), from the carriageway's edge to the post.</summary>
        const double Back = 4.2, Beside = 0.95;

        public sealed class Crossing
        {
            public int Site; public byte Kind; public double2 At, Road; public float Half; public TrafficPlant Plant;
            /// <summary>The two posts (right of the traffic towards the track), the way across the road from each, how long the arms are.</summary>
            public readonly double2[] Post = new double2[2], Across = new double2[2]; public float Arm;
            /// <summary>0 up, 1 down; the lamps flash.</summary>
            public float Closed; public bool Flash;
            internal GameObject Go; internal Transform[] Arms; internal Mesh Mesh, ArmMesh; internal float Shown = -1;
        }

        readonly Dictionary<TileKey, List<Crossing>> tiles = new Dictionary<TileKey, List<Crossing>>();
        readonly Dictionary<int, Crossing> bySite = new Dictionary<int, Crossing>();
        readonly TrainClock clock; readonly Transform root; readonly Material material; readonly Func<Utm33, float> ground;

        public LevelCrossings(TrainClock clock, Transform parent, Material material, Func<Utm33, float> ground)
        {
            this.clock = clock; this.material = material; this.ground = ground;
            root = new GameObject("Level crossings").transform; root.SetParent(parent, false);
        }

        public IEnumerable<Crossing> All => bySite.Values;

        /// <summary>What stands at a crossing nobody has described, by the road's OSM class: half barriers on a public road, nothing on a track, a driveway or a path.</summary>
        public static byte KindOn(byte known, string highway) => known != 0 ? known : highway == null || highway == "service" || highway == "track" || highway == "path" || highway == "footway" || highway == "cycleway" || highway == "pedestrian" ? (byte)1 : (byte)3;

        /// <summary>
        /// The crossing at a place on a road; null where nothing stands. <paramref name="nodes"/>: where the road meets each track, <paramref name="track"/> the tracks' direction,
        /// <paramref name="road"/> the road's, <paramref name="half"/> half its carriageway. Pure.
        /// </summary>
        public static Crossing Plan(int site, byte kind, List<double2> nodes, double2 track, double2 on, double2 road, float half)
        {
            if (kind < 2) return null;
            double sin = math.abs(road.x * track.y - road.y * track.x); if (sin < 0.25) return null;   // a street along the line, not across it
            var c = new Crossing { Site = site, Kind = kind, At = on, Road = road, Half = half, Arm = kind == 4 ? half * 2 + 0.6f : half + 0.35f };
            double lo = 0, hi = 0; foreach (var n in nodes) { double d = math.dot(n - on, road); lo = math.min(lo, d); hi = math.max(hi, d); }
            double back = (Back + half * math.abs(math.dot(road, track))) / sin;
            c.Plant = new TrafficPlant { Id = -9_000_000_000L - site, Kind = PlantKind.Dark, Use = Use, Centre = on };
            for (int s = 0; s < 2; s++)
            {
                double2 dir = s == 0 ? road : -road, right = new double2(dir.y, -dir.x); double at = s == 0 ? lo - back : -hi - back;   // metres along dir where the traffic stops
                var line = on + dir * at; c.Post[s] = line + right * (half + Beside); c.Across[s] = -right;
                var pole = new SignalPole { Id = c.Plant.Id * 2 - s, Position = new Utm33(c.Post[s].x, c.Post[s].y), ToRoad = -right, Synthesized = true };
                pole.Heads.Add(new PlacedHead { Kind = SignalHeadKind.RedFlash, Lamps = 2, Facing = -dir });
                c.Plant.Poles.Add(pole); c.Plant.Lines.Add(new StopLine { Point = line - dir * 1.2, Dir = dir, Half = half + 0.5f });
            }
            return c;
        }

        /// <summary>A tile's roads and traffic lights are placed: its crossings, their lamps among <paramref name="plants"/>. NVDB's own there are left out.</summary>
        public void SetTile(TileKey key, RoadGraph roads, List<TrafficPlant> plants)
        {
            RemoveTile(key);
            var rail = clock.Rail; var b = key.Bounds; var l = new List<Crossing>(); tiles[key] = l; Dictionary<int, (List<double2> nodes, double2 track)> here = null;
            foreach (var k in rail.Crossings)
            {
                var at = rail.SiteAt[k.Site]; if (at.x < b.MinE || at.x >= b.MaxE || at.y < b.MinN || at.y >= b.MaxN) continue;
                here ??= new Dictionary<int, (List<double2>, double2)>(); var p = rail.At(k.Link, k.S, out var d);
                if (!here.TryGetValue(k.Site, out var e)) here[k.Site] = e = (new List<double2>(), d);
                e.nodes.Add(p);
            }
            if (here == null) return;
            foreach (var kv in here)
            {
                var at = rail.SiteAt[kv.Key];
                if (!roads.Nearest(new Utm33(at.x, at.y), 9, RoadLayer.Ground, out var hit) || hit.Bridge || hit.Tunnel) continue;
                var c = Plan(kv.Key, KindOn(rail.SiteKind[kv.Key], roads.KindOf(hit.Id)), kv.Value.nodes, kv.Value.track, hit.Point, hit.Tangent, hit.Half); if (c == null) continue;
                // NVDB's plant there (37 of the crossings) gives way: it comes without stop lines and its heads have no red lamp to flash (Hørsandvegen by Hamar: LEARNER drove through closed barriers).
                plants.RemoveAll(p => p.Kind == PlantKind.Dark && p.Use == NvdbUse && math.distance(p.Centre, at) < 45); plants.Add(c.Plant);
                l.Add(c); bySite[c.Site] = c;
            }
        }

        public void RemoveTile(TileKey key)
        {
            if (!tiles.TryGetValue(key, out var l)) return;
            foreach (var c in l) { Drop(c); if (bySite.TryGetValue(c.Site, out var now) && now == c) bySite.Remove(c.Site); }
            tiles.Remove(key);
        }

        /// <summary>How far down the barriers are and whether the lamps flash, <paramref name="seconds"/> before the train's front is there (negative: since its end left). Pure.</summary>
        public static (float closed, bool flash) At(float seconds)
        {
            if (seconds > Warn) return (0f, false);
            if (seconds >= 0f) return (math.saturate((Lower - seconds) / (Lower - Down)), true);
            float up = math.saturate((-seconds - Raise) / (Up - Raise)); return (1f - up, up < 1f);
        }

        /// <summary>LEARNER's brakes before a closed crossing for a car that is too fast for the easy stop (m/s²).</summary>
        public const float Brake = 5f;

        /// <summary>The most speed (m/s) from which an easy 2.2 m/s² stops a car, its middle at <paramref name="at"/>, before the stop line ahead of it (a faster one brakes with <see cref="Brake"/>);
        /// infinite with none ahead, or past it already. <paramref name="speed"/>: the lamps have only begun to flash, and a car that fast and that near drives on; 0: it must stop. Pure.</summary>
        public static float Cap(List<StopLine> lines, double2 at, double2 fwd, float speed = 0f)
        {
            float cap = float.PositiveInfinity;
            foreach (var l in lines)
            {
                double ahead = math.dot(l.Point - at, l.Dir) - 2.5, aside = math.abs((at.x - l.Point.x) * l.Dir.y - (at.y - l.Point.y) * l.Dir.x);
                if (math.dot(fwd, l.Dir) < 0.6 || ahead < -1.5 || aside > l.Half + math.max(0, ahead) * 0.35) continue;   // (the road may bend towards it)
                if (speed * speed > 2f * Brake * math.max(0, ahead) + 1f) continue;
                cap = math.min(cap, math.sqrt((float)math.max(0, ahead - 0.5) * 4.4f));
            }
            return cap;
        }

        /// <summary>Sets every crossing by the trains around, and draws the barriers within <paramref name="draw"/> m of the eye.</summary>
        public void Update(List<TrainNow> trains, float3 eye, float draw)
        {
            if (bySite.Count == 0) return;
            foreach (var c in bySite.Values) { c.Closed = 0; c.Flash = false; }
            foreach (var n in trains)
            {
                var list = clock.Crossings(n.Run.Pattern.Legs[n.Pose.Leg]); double half = n.Run.Consist.Length * 0.5, a = n.Pose.S - half - Up * 60, b = n.Pose.S + half + Warn * 60;
                int i = 0, hi = list.Length; while (i < hi) { int m = (i + hi) >> 1; if (list[m].s < a) i = m + 1; else hi = m; }
                for (; i < list.Length && list[i].s <= b; i++)
                {
                    if (!bySite.TryGetValue(list[i].site, out var c)) continue;
                    var (closed, flash) = At(TrainClock.SecondsTo(n, list[i].s, Warn)); c.Closed = math.max(c.Closed, closed); c.Flash |= flash;
                }
            }
            foreach (var c in bySite.Values)
            {
                c.Plant.Flashing = c.Flash; c.Plant.Warning = c.Flash && c.Closed <= 0f; if (c.Kind < 3) continue;
                var w = FloatingOrigin.ToWorldXZ(new Utm33(c.At.x, c.At.y)); float d = math.distance(w, eye.xz);
                if (d > draw * 1.15f) { Drop(c); continue; }
                if (d > draw && c.Go == null) continue;
                if (c.Go == null) Make(c);
                if (math.abs(c.Shown - c.Closed) < 1e-3f) continue;
                c.Shown = c.Closed; float turn = 84f * (1f - math.smoothstep(0f, 1f, c.Closed));
                foreach (var t in c.Arms) t.localRotation = Quaternion.Euler(-turn, 0, 0);
            }
        }

        /// <summary>The ground changed: the barriers stand on it again.</summary>
        public void GroundChanged(Bounds25833 b) { foreach (var c in bySite.Values) if (c.At.x > b.MinE - 20 && c.At.x < b.MaxE + 20 && c.At.y > b.MinN - 20 && c.At.y < b.MaxN + 20) Drop(c); }

        void Drop(Crossing c)
        {
            if (c.Go == null) return;
            UnityEngine.Object.Destroy(c.Go); UnityEngine.Object.Destroy(c.Mesh); UnityEngine.Object.Destroy(c.ArmMesh); c.Go = null; c.Shown = -1;
        }

        static readonly Color32 Red = new Color32(0xc0, 0x1c, 0x1c, 255), White = new Color32(0xe8, 0xe8, 0xe4, 255), Grey = new Color32(0x7a, 0x7e, 0x80, 255), DarkGrey = new Color32(0x3c, 0x3f, 0x41, 255);

        void Make(Crossing c)
        {
            // the arm along +z from its axle, red and white fields of about half a metre, red at both ends; its counterweight behind
            var b = new BridgeMesh.Buf(); int n = (int)math.round(c.Arm / 0.6f) | 1; float f = c.Arm / n;
            for (int i = 0; i < n; i++) b.Box(new float3(0, 0, 0.35f + (i + 0.5f) * f), new float2(0, 1), f * 0.5f, 0.03f, 0.06f, (i & 1) == 0 ? Red : White, (i & 1) == 0 ? Red : White);
            b.Box(new float3(0, 0, -0.1f), new float2(0, 1), 0.45f, 0.05f, 0.07f, Grey, Grey); b.Box(new float3(0, 0, -0.6f), new float2(0, 1), 0.16f, 0.11f, 0.17f, DarkGrey, DarkGrey);
            c.ArmMesh = BridgeMesh.ToMesh(b, null, "Barrier arm");
            var s = new BridgeMesh.Buf(); var up = new float2(0, 1); s.Box(new float3(0, 0.35f, 0), up, 0.17f, 0.17f, 0.75f, Grey, DarkGrey); s.Box(new float3(0, 1.05f, 0), up, 0.2f, 0.2f, 0.06f, DarkGrey, DarkGrey);
            c.Mesh = BridgeMesh.ToMesh(s, null, "Barrier post");
            c.Go = new GameObject("Level crossing " + c.Site); c.Go.transform.SetParent(root, false); c.Arms = new Transform[2];
            for (int i = 0; i < 2; i++)
            {
                // the barrier stands a little nearer the track than the lamps' pole
                double2 across = c.Across[i], near = math.normalizesafe(c.At - c.Post[i] - across * math.dot(c.At - c.Post[i], across)) * 0.55, p = c.Post[i] + near; var u = new Utm33(p.x, p.y);
                var foot = Part("Post", c.Mesh, c.Go.transform); foot.position = FloatingOrigin.ToWorld(u, ground(u)); foot.rotation = Quaternion.LookRotation(new Vector3((float)across.x, 0, (float)across.y));
                var arm = Part("Arm", c.ArmMesh, foot); arm.localPosition = new Vector3(0.24f, 0.98f, 0); c.Arms[i] = arm;
            }
        }

        Transform Part(string name, Mesh mesh, Transform parent)
        {
            var go = new GameObject(name); go.transform.SetParent(parent, false); go.AddComponent<MeshFilter>().sharedMesh = mesh; go.AddComponent<MeshRenderer>().sharedMaterial = material; return go.transform;
        }

        public void Dispose() { foreach (var c in bySite.Values) Drop(c); bySite.Clear(); tiles.Clear(); if (root != null) UnityEngine.Object.Destroy(root.gameObject); }
    }
}
