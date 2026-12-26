using System;
using System.Collections.Generic;
using Rally.Core;
using Unity.Mathematics;
using UnityEngine;

namespace Rally.Actors
{
    /// <summary>A herd on its pasture: its corners (EPSG:25833), and what it is of.</summary>
    public sealed class Herd
    {
        public readonly long Id;
        public readonly HerdMotion Motion;
        public readonly LivestockLook[] Looks;
        public readonly float[] Sizes;
        readonly double2[] corners;
        readonly float2 size;
        public readonly bool Horses;
        public double2 Centre => (corners[0] + corners[1] + corners[2] + corners[3]) * 0.25;

        public Herd(long id, double2[] corners, bool horses, int count)
        {
            Id = id; this.corners = corners; Horses = horses;
            size = new float2((float)(math.distance(corners[0], corners[1]) + math.distance(corners[3], corners[2])) * 0.5f, (float)(math.distance(corners[1], corners[2]) + math.distance(corners[0], corners[3])) * 0.5f);
            uint seed = math.hash(new uint2((uint)id, (uint)(id >> 32))) | 1u;
            Motion = new HerdMotion(seed, count, size, horses);
            var r = new RallyRandom(seed);
            Looks = new LivestockLook[Motion.Count]; Sizes = new float[Motion.Count];
            // Most herds are Norwegian Red with a few of the others among them, one in five black and white, one in five beef cattle with calves.
            float kind = r.NextFloat();
            for (int i = 0; i < Looks.Length; i++)
            {
                float u = r.NextFloat();
                if (horses) { Looks[i] = u < 0.32f ? LivestockLook.Fjord : u < 0.58f ? LivestockLook.Dole : u < 0.82f ? LivestockLook.Bay : LivestockLook.Chestnut; Sizes[i] = Looks[i] == LivestockLook.Fjord ? 0.93f : Looks[i] == LivestockLook.Dole ? 1f : 1.07f; }
                else if (kind < 0.62f) { Looks[i] = u < 0.62f ? LivestockLook.RedCow : u < 0.9f ? LivestockLook.RedPiedCow : LivestockLook.BlackPiedCow; Sizes[i] = 1f; }
                else if (kind < 0.8f) { Looks[i] = u < 0.75f ? LivestockLook.BlackPiedCow : LivestockLook.RedPiedCow; Sizes[i] = 1.03f; }
                else { Looks[i] = LivestockLook.BeefCow; Sizes[i] = u < 0.35f ? 0.62f : 1.04f; }
                Sizes[i] *= 0.97f + 0.06f * r.NextFloat();
            }
        }

        /// <summary>An animal's place (EPSG:25833) and pose; the pasture's square laid over its four corners.</summary>
        public double2 At(int animal, double t, out HerdPose pose)
        {
            pose = Motion.At(animal, t);
            double2 q = pose.At / size;
            var p = On(q);
            if (math.lengthsq(pose.Velocity) > 0f) pose.Velocity = (float2)((On(q + (double2)(pose.Velocity / size) * 0.1) - p) * 10.0);
            return p;
        }

        double2 On(double2 q) => math.lerp(math.lerp(corners[0], corners[1], q.x), math.lerp(corners[3], corners[2], q.x), q.y);
    }

    /// <summary>
    /// The cattle and horses on the pastures near the camera (tasks/plan_20261225_farm_life.md; owner 2026-12-25: "Cows, horses should be in enclosed areas near
    /// farms"). Where the pastures are is the world's business (World/Farm); this draws the animals nearest to the camera: at most <see cref="Cap"/> within
    /// <see cref="DrawM"/>, fewer and nearer on a phone and once QUALITY halves the birds. Their places follow from the clock (<see cref="HerdMotion"/>).
    /// </summary>
    public sealed class LivestockLayer : IAnimalNames, IDisposable
    {
        public const int Cap = 18, PhoneCap = 8;
        public const float DrawM = 260f, PhoneDrawM = 170f, ShadowM = 70f, LiteShadowM = 30f, LookM = 65f;

        readonly Transform parent;
        readonly int layer;
        readonly Func<float2, float> ground;
        readonly Dictionary<long, Herd> herds = new Dictionary<long, Herd>();
        sealed class Slot { public LivestockView View; public Herd Herd; public int Animal; public bool Keep, Fresh; public double2 At; public HerdPose Pose; public float D; }
        readonly List<Slot> slots = new List<Slot>();
        struct Want : IComparable<Want> { public float D; public Herd Herd; public int Animal; public double2 At; public HerdPose Pose; public int CompareTo(Want o) => D.CompareTo(o.D); }
        readonly List<Want> wants = new List<Want>();
        int cap;

        public LivestockLayer(Transform parent, int layer, Func<float2, float> ground) { this.parent = parent; this.layer = layer; this.ground = ground; }

        public int Herds => herds.Count;
        public int Drawn { get; private set; }

        public void Add(Herd h) => herds[h.Id] = h;
        public void Remove(long id)
        {
            herds.Remove(id);
            foreach (var s in slots) if (s.Herd != null && s.Herd.Id == id) { s.Herd = null; s.View.Drop(); }
        }

        /// <summary>The most animals drawn, and how far off. Pure, for tests.</summary>
        public static (int cap, float reach) Limits(bool phone, float share) => (math.max(4, (int)((phone ? PhoneCap : Cap) * share)), (phone ? PhoneDrawM : DrawM) * (share < 1f ? 0.8f : 1f));

        /// <param name="seconds">the scene's clock</param>
        /// <param name="share">QualityLadder.AnimalShare</param>
        /// <param name="snow">the season's snow (SnowCover.ShaderParams): on white ground they stand, there is nothing to graze</param>
        public void Update(float3 eye, double seconds, float dt, float2 car, float carSpeed, bool phone, float share, bool winter, float4 snow)
        {
            float reach; (cap, reach) = Limits(phone, share);
            bool lite = phone || share < 1f;
            wants.Clear();
            var at = FloatingOrigin.ToUtm(eye); var e = new double2(at.E, at.N);
            foreach (var h in herds.Values)
            {
                if (math.distance(h.Centre, e) > reach + 60f) continue;
                for (int i = 0; i < h.Looks.Length; i++)
                {
                    var p = h.At(i, seconds, out var pose);
                    float d = (float)math.distance(p, e);
                    if (d < reach) wants.Add(new Want { D = d, Herd = h, Animal = i, At = p, Pose = pose });
                }
            }
            if (wants.Count > cap) wants.Sort();
            int n = math.min(wants.Count, cap);
            foreach (var s in slots) s.Keep = false;
            for (int k = 0; k < n; k++)
            {
                var w = wants[k];
                foreach (var s in slots) if (s.Herd == w.Herd && s.Animal == w.Animal) { s.Keep = true; s.At = w.At; s.Pose = w.Pose; s.D = w.D; w.Herd = null; wants[k] = w; break; }
            }
            int made = 0;   // a herd comes into view over some frames
            for (int k = 0; k < n; k++)
            {
                var w = wants[k];
                if (w.Herd == null || !LivestockView.CanTake(w.Herd.Looks[w.Animal], winter)) continue;
                Slot free = null;
                foreach (var s in slots) if (!s.Keep) { free = s; break; }
                if (free == null && made++ >= 2) break;
                if (free == null) slots.Add(free = new Slot { View = new LivestockView(parent, layer) });
                free.Herd = w.Herd; free.Animal = w.Animal; free.Keep = free.Fresh = true; free.At = w.At; free.Pose = w.Pose; free.D = w.D;
                uint seed = math.hash(new uint2((uint)w.Herd.Id, (uint)w.Animal * 7919u + 1u));
                free.View.Take(w.Herd.Looks[w.Animal], winter, w.Herd.Sizes[w.Animal], (seed & 1023) * (2f * math.PI / 1024f), seed);
            }
            Drawn = 0;
            bool passes = carSpeed > 3f;
            foreach (var s in slots)
            {
                if (!s.Keep) { if (s.Herd != null) { s.Herd = null; s.View.Drop(); } continue; }
                var p = FloatingOrigin.ToWorldXZ(new Utm33(s.At.x, s.At.y));
                float y = ground(p);
                if (float.IsNaN(y)) { s.View.Go.SetActive(false); continue; }
                if (!s.View.Shown) s.View.Go.SetActive(true);
                if (s.Pose.Grazing && SnowCover.CoverFromParams(snow, y) > 0.5f) s.Pose.Grazing = false;
                s.View.Step(dt, new float3(p.x, y, p.y), s.Pose, ground, car, passes && math.distance(p, car) < LookM, s.D, lite, s.D < (lite ? LiteShadowM : ShadowM), s.Fresh);
                s.Fresh = false; Drawn++;
            }
        }

        /// <summary>The animals near a point, for the car's collisions: place, heading, half length and half width (m).</summary>
        public void Near(float2 at, float reach, List<(float3 pos, float yaw, bool horse, float size)> output)
        {
            foreach (var s in slots)
                if (s.Herd != null && s.View.Shown && math.distance(((float3)s.View.Go.transform.position).xz, at) < reach)
                    output.Add((s.View.Go.transform.position, s.View.Yaw, s.Herd.Horses, s.Herd.Sizes[s.Animal]));
        }

        /// <summary>Every animal shown now, for the survey: its place (EPSG:25833) and its herd.</summary>
        public IEnumerable<(double2 at, Herd herd)> Shown() { foreach (var s in slots) if (s.Herd != null && s.View.Shown) yield return (s.At, s.Herd); }

        public static (string no, string en) NameOf(LivestockLook look) => look switch
        {
            LivestockLook.BeefCow => ("kjøttfe", "beef cattle"), LivestockLook.Fjord => ("fjordhest", "Norwegian Fjord horse"), LivestockLook.Dole => ("dølahest", "Dole horse"),
            LivestockLook.Bay or LivestockLook.Chestnut => ("varmblodshest", "warmblood horse"), LivestockLook.BlackPiedCow => ("ku", "cow"), _ => ("ku, norsk rødt fe", "cow, Norwegian Red"),
        };

        public void Offer(AnimalPick pick)
        {
            foreach (var s in slots)
            {
                if (s.Herd == null || !s.View.Shown) continue;
                var at = s.View.Middle;
                if (!pick.Near(at, 0.9f, out float score)) continue;
                var (no, en) = NameOf(s.Herd.Looks[s.Animal]);
                var slot = s; var herd = s.Herd; int animal = s.Animal;
                pick.Take(score, no, en, at, () => slot.Herd == herd && slot.Animal == animal && slot.View.Shown ? slot.View.Middle : (float3?)null);
            }
        }

        public void Dispose() { foreach (var s in slots) s.View.Destroy(); slots.Clear(); herds.Clear(); }
    }
}
