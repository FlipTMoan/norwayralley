using System;
using System.Collections.Generic;
using Rally.Core;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;

namespace Rally.World
{
    /// <summary>What the sea mammals read from the world (the game: GameController.SeaMammals.cs; a made-up coast in the tests).</summary>
    public interface ISeaMammalWorld
    {
        /// <summary>1 the sea, 0 land or a lake, −1 not known yet. The far heights: the same for every player.</summary>
        int Sea(Utm33 p);
        /// <summary>A ferry line, a harbour or a quay within <paramref name="clear"/> m.</summary>
        bool Lane(Utm33 p, float clear);
        /// <summary>Not here now: the loaded tiles show land or a bridge within a few metres, or a boat is near.</summary>
        bool Blocked(Utm33 p);
        /// <summary>The loaded tile's drawn ground (m a.s.l.; the sea bed 0); NaN not loaded.</summary>
        float Ground(Utm33 p);
        /// <summary>A house or a road within a radius of a skerry.</summary>
        bool Built(Utm33 p, float radius);
    }

    /// <summary>
    /// Whales, dolphins, porpoises and seals round the camera (tasks/plan_20261223_sea_mammals_and_names.md): the 5 × 5 km of cells round it
    /// are asked once per 10 min slot of the scene's clock (SeaMammalRules), a few a frame; a group is kept if its whole course
    /// lies in clear sea, off the ferry lines and harbours. Seals lie on skerries of the loaded tiles. Every frame the animals at the surface are posed on
    /// the clock and drawn instanced with the boats' material, with their blow and white water as flecks. Nothing is asked or drawn inland: no cell
    /// there has a group. Scenery only, no colliders, no sound.
    /// </summary>
    public sealed class SeaMammalLayer : IDisposable, IAnimalNames
    {
        public const float NearLodM = 260f, SplashM = 700f, HaulReachM = 350f;
        /// <summary>Animals drawn at most (half when <see cref="Low"/>); a group on the horizon is the first to go.</summary>
        public const int MaxDrawn = 48;
        const int Bodies = 0, Flukes = 40, Seals = 60, BlowKey = 70, SplashKey = 71, Keys = 72;

        struct Found { public SeaVisit V; public bool Blocked; public float2[] Lie; public float[] LieY; }
        struct Shown { public int I, Member; public float3 At; public float Radius; }

        readonly ISeaMammalWorld world;
        readonly Material material;
        readonly Mesh[] meshes = new Mesh[Keys];
        readonly List<Matrix4x4>[] batches = new List<Matrix4x4>[Keys];
        readonly List<Found> visits = new List<Found>(), hauled = new List<Found>();
        readonly HashSet<long> asked = new HashSet<long>(), askedHaul = new HashSet<long>();
        readonly List<Shown> shown = new List<Shown>();
        long slot = long.MinValue, day = long.MinValue, eyeCell = long.MinValue, eyeHaul = long.MinValue;
        bool cellsLeft, haulLeft;
        int nextBlocked;
        double now;
        float swellWind, month;
        readonly Func<long, long, bool> askCell, askSkerry;

        /// <summary><c>&amp;whales=N</c>: N times the rates.</summary>
        public float Density = 1f;
        /// <summary><c>&amp;whales=review</c>: one group of every kind near the eye instead of the planned ones (review pictures).</summary>
        public bool Review;
        /// <summary>The phone budget or QUALITY's half-birds step: two thirds of the reach, half the animals, the simple bodies, no white water.</summary>
        public bool Low;
        public int DrawnLast { get; private set; }
        public int BatchesLast { get; private set; }
        public int Groups => visits.Count;
        public int HauledGroups => hauled.Count;

        public SeaMammalLayer(ISeaMammalWorld world)
        {
            this.world = world;
            askCell = AskCell; askSkerry = AskSkerry;
            var m = Resources.Load<Material>("Boats/Boats");   // lit vertex colour, instancing on in the asset (InstancingMaterialTests)
            material = m != null && m.shader.isSupported ? new Material(m) { name = "SeaMammals" } : null;
        }

        static long Key(long x, long y) => (x << 32) ^ (y & 0xFFFFFFFFL);
        static long CellOf(double v, float size) => (long)Math.Floor(v / size);

        /// <summary>Asks the cells round the eye. <paramref name="local"/>: the scene's local date (months, the seals' day). <paramref name="all"/>: every cell now (tests, pictures).</summary>
        public void Update(Utm33 eye, double t, DateTime local, bool all = false)
        {
            now = t; month = local.Month + (local.Day - 1) / 31f;
            long s = (long)Math.Floor(t / SeaMammalRules.SlotS), d = local.Year * 400L + local.DayOfYear;
            if (s != slot) { slot = s; visits.Clear(); asked.Clear(); eyeCell = long.MinValue; }
            if (d != day) { day = d; hauled.Clear(); askedHaul.Clear(); eyeHaul = long.MinValue; }
            if (Review) { if (visits.Count == 0 || t > visits[0].V.From + 540) { visits.Clear(); PlaceReview(eye, t); } return; }
            long cx = CellOf(eye.E, SeaMammalRules.CellM), cy = CellOf(eye.N, SeaMammalRules.CellM);
            if (Key(cx, cy) != eyeCell) { eyeCell = Key(cx, cy); cellsLeft = true; Forget(visits, eye, 6000.0); }
            long hx = CellOf(eye.E, SeaMammalRules.HaulCellM), hy = CellOf(eye.N, SeaMammalRules.HaulCellM);
            if (Key(hx, hy) != eyeHaul) { eyeHaul = Key(hx, hy); haulLeft = true; Forget(hauled, eye, 3000.0); }
            if (cellsLeft) cellsLeft = Ask(cx, cy, 2, asked, all ? int.MaxValue : 2, askCell);
            if (haulLeft) haulLeft = Ask(hx, hy, 2, askedHaul, all ? int.MaxValue : 1, askSkerry);
            // One group a frame: a bridge or land in tiles that came later, a boat passing.
            if (visits.Count > 0)
            {
                int i = nextBlocked++ % visits.Count;
                var f = visits[i];
                f.Blocked = world.Blocked(Place(f.V, t));
                visits[i] = f;
            }
        }

        /// <summary>A group of every kind on the open water nearest the eye, 9 to 14 body lengths off and 30 m at least, about to come up.</summary>
        void PlaceReview(Utm33 eye, double t)
        {
            for (int k = 0; k < SeaMammalRules.Kinds; k++)
            {
                float length = SeaMammalRules.Spec((SeaMammal)k).Length;
                for (int i = 0; i < 200; i++)
                {
                    float a = 2.399f * (i + k * 7), r = math.max(30f, length * 9f) * (1f + i * 0.03f);
                    var p = new Utm33(eye.E + r * math.sin(a), eye.N + r * math.cos(a));
                    if (!(world.Ground(p) < 0.1f) || world.Blocked(p)) continue;
                    ulong seed = (ulong)(k * 7919 + i + 1) * 0x9E3779B97F4A7C15UL;
                    var v = new SeaVisit { Kind = (SeaMammal)k, Seed = seed, From = t - 240, Heading = a + 1.57f, Count = SeaMammalRules.Spec((SeaMammal)k).GroupMin };
                    var o = SeaMammalRules.Course(v, 260f, out _);
                    v.At = new Utm33(p.E - o.x, p.N - o.y);
                    visits.Add(new Found { V = v });
                    break;
                }
            }
        }

        /// <summary>The ferry lines have come in: the groups are placed again.</summary>
        public void Replan() => slot = day = long.MinValue;

        static void Forget(List<Found> l, Utm33 eye, double m)
        {
            for (int i = l.Count - 1; i >= 0; i--) { double dx = l[i].V.At.E - eye.E, dy = l[i].V.At.N - eye.N; if (dx * dx + dy * dy > m * m) l.RemoveAt(i); }
        }

        /// <summary>Up to <paramref name="budget"/> cells not asked yet, nearest rings first; true while some are left or could not answer.</summary>
        static bool Ask(long cx, long cy, int rings, HashSet<long> done, int budget, Func<long, long, bool> ask)
        {
            bool left = false;
            for (int r = 0; r <= rings; r++)
                for (long y = cy - r; y <= cy + r; y++)
                    for (long x = cx - r; x <= cx + r; x++)
                    {
                        if (math.max(math.abs(x - cx), math.abs(y - cy)) != r || done.Contains(Key(x, y))) continue;
                        if (budget-- <= 0) return true;
                        if (ask(x, y)) done.Add(Key(x, y)); else left = true;
                    }
            return left;
        }

        /// <summary>The groups of a cell; false while the sea there is not known.</summary>
        bool AskCell(long cx, long cy)
        {
            var mid = new Utm33((cx + 0.5) * SeaMammalRules.CellM, (cy + 0.5) * SeaMammalRules.CellM);
            int here = world.Sea(mid);
            if (here < 0) return false;
            var ll = Proj.ToLatLon(mid);
            for (int k = 0; k < SeaMammalRules.Kinds; k++)
            {
                if (!SeaMammalRules.Visit((SeaMammal)k, cx, cy, slot, ll.Lat, ll.Lon, month, Density, out var v)) continue;
                // Of the clear places the one nearest to land: that is where the roads are.
                var best = v; int near = int.MaxValue;
                for (int attempt = 0; attempt < 8 && near > 1; attempt++)
                {
                    if (attempt > 0) SeaMammalRules.Try(ref v, cx, cy, attempt);
                    if (!Clear(v)) continue;
                    int n = Shore(v);
                    if (n < near) { near = n; best = v; }
                }
                if (near < int.MaxValue) visits.Add(new Found { V = best });
            }
            return true;
        }

        /// <summary>Clear sea along the whole course, its distance to the shore kept, off the ferry lines, harbours and quays; the outer coast for those of the open sea.</summary>
        public bool Clear(in SeaVisit v)
        {
            var spec = SeaMammalRules.Spec(v.Kind);
            if (world.Sea(v.At) != 1) return false;
            int n = 1 + (int)math.ceil(SeaMammalRules.CourseM(v.Kind) / 100f);
            for (int i = 0; i <= n; i++)
            {
                var o = SeaMammalRules.Course(v, SeaMammalRules.SlotS * i / n, out _);
                var p = new Utm33(v.At.E + o.x, v.At.N + o.y);
                if (!Around(p, spec.ShoreM, 8, 1f) || !Around(p, spec.ShoreM * 0.5f, 8, 1f)) return false;
                if (world.Lane(p, SeaMammalRules.LaneClearM)) return false;
            }
            return !spec.Outer || Around(v.At, 4000f, 12, 0.5f);
        }

        /// <summary>How far land is from a group's place: 1 within twice the distance it keeps, 2 three times, 4 beyond five.</summary>
        int Shore(in SeaVisit v)
        {
            float keep = SeaMammalRules.Spec(v.Kind).ShoreM;
            for (int i = 2; i <= 5; i++) if (!Around(v.At, keep * i, 12, 1f)) return i - 1;
            return 5;
        }

        bool Around(Utm33 p, float r, int points, float share)
        {
            int sea = 0;
            for (int k = 0; k < points; k++)
            {
                math.sincos(2f * math.PI * k / points, out float s, out float c);
                if (world.Sea(new Utm33(p.E + r * s, p.N + r * c)) == 1) sea++; else if (share >= 1f) return false;
            }
            return sea >= share * points;
        }

        /// <summary>Seals on a skerry in a 500 m cell: low rock of the loaded tiles with the sea nearly all round, no house or road; false while not loaded.</summary>
        bool AskSkerry(long cx, long cy)
        {
            const float cell = SeaMammalRules.HaulCellM;
            var mid = new Utm33((cx + 0.5) * cell, (cy + 0.5) * cell);
            if (float.IsNaN(world.Ground(mid))) return false;
            double lat = Proj.ToLatLon(mid).Lat;
            for (int k = (int)SeaMammal.HarbourSeal; k <= (int)SeaMammal.GreySeal; k++)
            {
                if (!SeaMammalRules.Haul((SeaMammal)k, cx, cy, day, lat, Density, out var v)) continue;
                for (int a = 0; a < 60; a++)
                {
                    var p = new Utm33((cx + SeaMammalRules.Unit(v.Seed, 20 + a * 2)) * cell, (cy + SeaMammalRules.Unit(v.Seed, 21 + a * 2)) * cell);
                    if (!Skerry(p)) continue;
                    v.At = p;
                    var f = Lie(v);
                    if (f.Lie.Length == 0) continue;
                    hauled.Add(f);
                    break;
                }
            }
            return true;
        }

        bool Rock(Utm33 p, out float y) { y = world.Ground(p); return y > 0.55f && y < 2.6f; }

        /// <summary>Low rock with sea on at least 7 of 8 sides 70 m out and somewhere within 14 m.</summary>
        public bool Skerry(Utm33 p)
        {
            if (!Rock(p, out _)) return false;
            int sea = 0, edge = 0;
            for (int k = 0; k < 8; k++)
            {
                math.sincos(math.PI * k / 4f, out float s, out float c);
                if (world.Ground(new Utm33(p.E + 70 * s, p.N + 70 * c)) < 0.1f) sea++;
                if (world.Ground(new Utm33(p.E + 14 * s, p.N + 14 * c)) < 0.3f) edge++;
            }
            return sea >= 7 && edge >= 1 && !world.Built(p, 120f) && !world.Lane(p, 100f);
        }

        /// <summary>A place on the rock for each seal, 1.5 body lengths from the others.</summary>
        Found Lie(in SeaVisit v)
        {
            var at = new List<float2>(); var y = new List<float>();
            float gap = SeaMammalRules.Spec(v.Kind).Length * 1.5f;
            for (int i = 0; i < 40 && at.Count < v.Count; i++)
            {
                float a = 2.399f * i, r = gap * 0.75f * math.sqrt(i);
                var o = new float2(math.sin(a) * r, math.cos(a) * r);
                if (!Rock(new Utm33(v.At.E + o.x, v.At.N + o.y), out float h)) continue;
                bool free = true;
                foreach (var b in at) free &= math.distance(b, o) >= gap;
                if (free) { at.Add(o); y.Add(h); }
            }
            return new Found { V = v, Lie = at.ToArray(), LieY = y.ToArray() };
        }

        static Utm33 Place(in SeaVisit v, double t) { var o = SeaMammalRules.Pose(v, 0, t).Off; return new Utm33(v.At.E + o.x, v.At.N + o.y); }

        /// <summary>The heave of the sea's surface (m) at a world point: the vertex swell of the water shader (Water.shader, Sea.mat: 0.25 m, 38 m).</summary>
        public static float Swell(float2 xz, float time, float windMs)
        {
            const float k = 6.2831853f / 38f;
            return 0.25f * math.lerp(0.2f, 1.3f, math.saturate(windMs / 12f)) * (math.sin(xz.x * k + time * 0.6f) * 0.6f + math.sin((xz.x * 0.4f + xz.y * 0.9f) * k * 0.7f + time * 0.45f) * 0.4f);
        }

        /// <summary>
        /// Poses and draws them. <paramref name="activity"/>: SeaMammalRules.Activity (wind, dark); <paramref name="windMs"/> as the water shader has it;
        /// <paramref name="blowTo"/>: where the wind carries the blow (m/s, world xz). <paramref name="draw"/> false: pose only (tests).
        /// </summary>
        public void Draw(float3 eye, float activity, float windMs, float2 blowTo, Camera camera = null, bool draw = true)
        {
            shown.Clear();
            DrawnLast = 0; BatchesLast = 0;
            if (visits.Count == 0 && hauled.Count == 0) return;   // inland: nothing more
            foreach (var b in batches) b?.Clear();
            swellWind = windMs;
            int cap = Low ? MaxDrawn / 2 : MaxDrawn;
            float reachScale = Low ? 0.66f : 1f;
            for (int i = 0; i < visits.Count; i++)
            {
                var v = visits[i].V;
                if (visits[i].Blocked || SeaMammalRules.Unit(v.Seed, 5) >= activity) continue;
                var spec = SeaMammalRules.Spec(v.Kind);
                float reach = spec.ReachM * reachScale;
                var mid = FloatingOrigin.ToWorldXZ(v.At);
                float far = reach + SeaMammalRules.CourseM(v.Kind) * 0.5f + 60f;
                if (math.distancesq(mid, eye.xz) > far * far) continue;
                int members = Low ? (v.Count + 1) / 2 : v.Count;
                for (int m = 0; m < members && DrawnLast < cap; m++)
                {
                    var p = SeaMammalRules.Pose(v, m, now);
                    if (p.Act == SeaAct.Under && p.SinceBreath > 8f && p.SinceSplash > 6f) continue;
                    float2 xz = mid + p.Off;
                    float dist = math.distance(xz, eye.xz);
                    if (dist > reach) continue;
                    Add(v, i, m, p, xz, dist, spec, blowTo);
                }
            }
            for (int i = 0; i < hauled.Count; i++)
            {
                var f = hauled[i];
                float reach = HaulReachM * reachScale;
                float2 mid = FloatingOrigin.ToWorldXZ(f.V.At);
                if (math.distancesq(mid, eye.xz) > reach * reach || activity <= 0f && windMs < 8f) continue;
                for (int m = 0; m < f.Lie.Length && DrawnLast < cap; m++)
                {
                    var p = SeaMammalRules.Pose(f.V, m, now);
                    float size = SeaMammalRules.Spec(f.V.Kind).Length * SeaMammalRules.Scale(f.V, m);
                    size *= SeaMammalRules.Seen(size, math.distance(mid, eye.xz));
                    // It lifts its head now and then, and looks about.
                    float u = SeaMammalRules.Unit(f.V.Seed, 200 + m), turn = math.frac((float)(now % 3600.0) / 23f + u);
                    var at = FloatingOrigin.ToWorld(new Utm33(f.V.At.E + f.Lie[m].x, f.V.At.N + f.Lie[m].y), f.LieY[m] - 0.02f);
                    Put(Seals + ((int)f.V.Kind - (int)SeaMammal.HarbourSeal) * 3 + (turn < 0.3f ? 1 : 2), at, quaternion.RotateY(p.Heading), size);
                    shown.Add(new Shown { I = ~i, Member = m, At = at + new float3(0, 0.2f * size, 0), Radius = size * 0.4f });
                    DrawnLast++;
                }
            }
            if (!draw || material == null) return;
            var rp = new RenderParams(material)
            {
                shadowCastingMode = ShadowCastingMode.Off, receiveShadows = false, camera = camera, worldBounds = new Bounds(eye, Vector3.one * 4500f),
                lightProbeUsage = LightProbeUsage.Off, reflectionProbeUsage = ReflectionProbeUsage.Off,
            };
            for (int k = 0; k < Keys; k++)
            {
                if (batches[k] == null || batches[k].Count == 0) continue;
                Graphics.RenderMeshInstanced(rp, MeshOf(k), 0, batches[k]);
                BatchesLast++;
            }
        }

        void Add(in SeaVisit v, int i, int m, in SeaPose p, float2 xz, float dist, in SeaMammalSpec spec, float2 blowTo)
        {
            float length = spec.Length * SeaMammalRules.Scale(v, m), grown = SeaMammalRules.Seen(length, dist);
            length *= grown;
            float y = FloatingOrigin.ToWorld(v.At, Water.SeaLevel).y + Swell(xz, Time.time, swellWind);
            var surface = new float3(xz.x, y, xz.y);
            var turn = math.mul(quaternion.RotateY(p.Heading), math.mul(quaternion.RotateX(-p.Pitch), quaternion.RotateZ(p.Roll)));
            bool simple = Low || dist > NearLodM * math.max(1f, length / 6f);
            switch (p.Act)
            {
                case SeaAct.Roll:
                case SeaAct.Breach:
                    Put(Bodies + ((int)v.Kind * 2 + (simple ? 1 : 0)) * 2 + (SeaMammalRules.Bull(v, m) ? 1 : 0), surface + new float3(0, p.Y * grown, 0), turn, length);
                    break;
                case SeaAct.Fluke:
                {
                    // The stock swings up from lying behind the back, the flukes stand, then slide under.
                    float f = p.Phase, up = math.smoothstep(0f, 0.45f, f);
                    var back = math.mul(quaternion.RotateY(p.Heading), quaternion.RotateX(math.radians(math.lerp(-70f, 6f, up))));
                    float lift = math.lerp(-0.05f, 0.17f, up) - 0.32f * math.smoothstep(0.55f, 1f, f);
                    math.sincos(p.Heading, out float s, out float c);
                    Put(Flukes + (int)v.Kind, surface + new float3(s, 0, c) * (-0.22f * length) + new float3(0, lift * length, 0), back, length);
                    break;
                }
                case SeaAct.Head:
                    Put(Seals + ((int)v.Kind - (int)SeaMammal.HarbourSeal) * 3, surface + new float3(0, p.Y * grown, 0), turn, length);
                    break;
            }
            if (p.Act != SeaAct.Under) DrawnLast++;
            // The label stays with an animal that has just gone under.
            if (p.Act != SeaAct.Under || p.SinceBreath < 4f || p.SinceSplash < 4f) shown.Add(new Shown { I = i, Member = m, At = surface + new float3(0, 0.03f * length, 0), Radius = length * 0.35f });
            if (spec.BlowM > 0f && p.SinceBreath >= 0f && p.SinceBreath < 3.6f)
            {
                // Up in half a second, wide and thinner as it drifts off; the sperm whale's leans forward and to the left.
                float a = p.SinceBreath, h = grown * spec.BlowM * math.min(1f, a / 0.5f), w = grown * spec.BlowM * (0.8f + 0.45f * a) * math.saturate((3.6f - a) / 1.2f);
                math.sincos(p.Heading, out float s, out float c);
                var lean = v.Kind == SeaMammal.SpermWhale ? math.mul(quaternion.RotateY(p.Heading - 0.6f), quaternion.RotateX(math.radians(42f))) : quaternion.RotateY(p.Heading);
                var foot = surface + new float3(s, 0, c) * (length * (v.Kind == SeaMammal.SpermWhale ? 0.45f : 0.28f) - spec.SpeedMs * a) + new float3(blowTo.x, 0, blowTo.y) * (0.5f * a);
                foot.y += 0.25f * a * a * 0.3f;
                Put(BlowKey, foot, lean, new float3(w, h * math.saturate((3.6f - a) / 1.6f), w));
            }
            if (Low || dist > SplashM) return;
            if (p.SplashSize > 0f && p.SinceSplash < 5f)
            {
                float a = p.SinceSplash, r = grown * p.SplashSize * (1f + 0.8f * a), h = grown * p.SplashSize * 0.9f * math.max(0f, math.sin(math.PI * math.min(1f, a / 1.1f))) + 0.05f;
                Put(SplashKey, surface, quaternion.identity, new float3(r, h, r) * new float3(math.saturate((5f - a) / 2f), 1, math.saturate((5f - a) / 2f)));
            }
            else if (p.Act == SeaAct.Roll && !SeaMammalRules.Seal(v.Kind))
            {
                float k = math.sin(math.PI * p.Phase) * length;
                Put(SplashKey, surface, quaternion.RotateY(p.Heading), new float3(0.10f * k, 0.05f * k, 0.24f * k));   // the water along its sides
            }
        }

        void Put(int key, float3 at, quaternion turn, float3 size) => (batches[key] ??= new List<Matrix4x4>(16)).Add(float4x4.TRS(at, turn, size));

        Mesh MeshOf(int key)
        {
            if (meshes[key] != null) return meshes[key];
            if (key == BlowKey) return meshes[key] = SeaMammalMesh.Blow();
            if (key == SplashKey) return meshes[key] = SeaMammalMesh.Splash();
            if (key >= Seals) { int s = (key - Seals) % 3; return meshes[key] = SeaMammalMesh.Seal((SeaMammal)((int)SeaMammal.HarbourSeal + (key - Seals) / 3), s > 0, s == 1); }
            if (key >= Flukes) return meshes[key] = SeaMammalMesh.Fluke((SeaMammal)(key - Flukes));
            return meshes[key] = SeaMammalMesh.Body((SeaMammal)(key / 4), (key & 1) == 1, (key & 2) == 2);
        }

        /// <summary>A click on one at the surface, or just gone under (Core/AnimalPick).</summary>
        public void Offer(AnimalPick pick)
        {
            foreach (var s in shown)
            {
                if (!pick.Near(s.At, s.Radius, out float score)) continue;
                var kind = (s.I < 0 ? hauled[~s.I] : visits[s.I]).V.Kind;
                var (no, en) = SeaMammalRules.Names(kind);
                if (s.I < 0) { var o = FloatingOrigin.ToUtm(s.At); float y = s.At.y; pick.Take(score, no, en, s.At, () => FloatingOrigin.ToWorld(o, y)); continue; }
                var v = visits[s.I].V; int m = s.Member; float lift = s.At.y - FloatingOrigin.ToWorld(v.At, 0f).y;
                pick.Take(score, no, en, s.At, () =>
                {
                    if (now < v.From || now >= v.From + SeaMammalRules.SlotS) return null;
                    var o = SeaMammalRules.Pose(v, m, now).Off;
                    return FloatingOrigin.ToWorld(new Utm33(v.At.E + o.x, v.At.N + o.y), lift);
                });
            }
        }

        /// <summary>The animals at the surface now (review shots, the debug line): species, world place, distance to <paramref name="eye"/>.</summary>
        public bool Nearest(float3 eye, out SeaMammal kind, out float3 at)
        {
            float best = float.MaxValue; kind = default; at = default;
            foreach (var s in shown)
            {
                float d = math.distancesq(s.At, eye);
                if (d < best) { best = d; at = s.At; kind = (s.I < 0 ? hauled[~s.I] : visits[s.I]).V.Kind; }
            }
            return shown.Count > 0;
        }

        /// <summary>Every group planned now (tests, the log).</summary>
        public IEnumerable<SeaVisit> Planned() { foreach (var f in visits) yield return f.V; foreach (var f in hauled) yield return f.V; }

        public string Describe()
        {
            var n = new int[SeaMammalRules.Kinds];
            foreach (var v in Planned()) n[(int)v.Kind]++;
            var sb = new System.Text.StringBuilder();
            for (int k = 0; k < n.Length; k++) if (n[k] > 0) sb.Append(sb.Length > 0 ? ", " : "").Append(n[k]).Append(' ').Append(SeaMammalRules.Names((SeaMammal)k).en);
            return sb.Length > 0 ? sb.ToString() : "none";
        }

        public void Dispose()
        {
            for (int i = 0; i < Keys; i++) if (meshes[i] != null) { RallyObjects.Destroy(meshes[i]); meshes[i] = null; }
            if (material != null) RallyObjects.Destroy(material);
            visits.Clear(); hauled.Clear(); shown.Clear();
        }
    }
}
