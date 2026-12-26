using System;
using System.Collections.Generic;
using Rally.Core;
using Rally.Geo;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;

namespace Rally.World
{
    /// <summary>
    /// The machines on the worked fields, their dust, the bales behind the baler and the gulls and crows behind the plough. Everything is placed from the seconds of driving
    /// done (<see cref="FieldPath"/>), drawn instanced with the boats' material (one draw a part, whatever the number of machines), nothing is an object.
    /// </summary>
    public sealed partial class FarmLayer
    {
        public const int MaxBales = 160, PhoneBales = 50;
        public const float ShadowM = 110f, BirdsM = 200f, DustM = 220f;
        /// <summary>m² of mown grass in a bale: some twelve a hectare in the last cut.</summary>
        public const float BaleM2 = 800f;

        /// <summary>A solid thing on a field near the car: centre, turn, size.</summary>
        public struct Solid { public float3 At; public quaternion Turn; public float3 Size; }

        sealed class Batch { public Mesh Mesh; public Matrix4x4[] M = new Matrix4x4[8]; public int N; public bool Far = true; }
        readonly Dictionary<int, Batch> batches = new Dictionary<int, Batch>();   // a FarmPart, or 100 + a bird's model
        readonly List<Solid> solids = new List<Solid>();
        Material machineMat, lampMat, dustMat;
        Mesh dustMesh;
        MaterialPropertyBlock dustBlock;
        float3 eyeAt;
        int builtFrame = -1;

        /// <summary>Machines, and the triangles of the machines, bales and birds, drawn last frame.</summary>
        public int MachinesDrawn { get; private set; }

        void BeginMachines() { foreach (var b in batches.Values) b.N = 0; solids.Clear(); MachinesDrawn = 0; }

        void Put(int key, in Matrix4x4 m)
        {
            if (!batches.TryGetValue(key, out var b))
            {
                if (builtFrame == Time.frameCount) return;   // one new model a frame: the machine is whole a few frames later
                builtFrame = Time.frameCount;
                batches[key] = b = new Batch { Mesh = key < 100 ? FarmMesh.Make((FarmPart)key) : BirdMesh.Build(key >= 150 ? BirdSpecies.HoodedCrow : BirdSpecies.CommonGull, (BirdPose)(key % 50)) };
            }
            if (b.N == b.M.Length) Array.Resize(ref b.M, b.N * 2);
            b.M[b.N++] = m;
        }
        void Put(FarmPart part, in Matrix4x4 m) => Put((int)part, m);

        /// <summary>A thing of a length standing on the ground at a place of the field: pitched and rolled with the slope under it.</summary>
        Matrix4x4 Stand(FarmField f, float2 q, float heading, float lengthFront, float lengthBack, out float3 at)
        {
            var dir = f.U * math.cos(heading) + f.V * math.sin(heading); var right = new float2(dir.y, -dir.x);
            var p = f.At(q.x, q.y);
            float H(float2 o) => world.Ground(p + (double2)o);
            float a = H(dir * lengthFront), b = H(-dir * lengthBack), l = H(-right * 0.9f), r = H(right * 0.9f);
            float mid = math.lerp(b, a, lengthBack / (lengthFront + lengthBack));
            var xz = FloatingOrigin.ToWorldXZ(new Utm33(p.x, p.y));
            at = new float3(xz.x, mid, xz.y);
            var fwd = new float3(dir.x * (lengthFront + lengthBack), a - b, dir.y * (lengthFront + lengthBack)); var side = new float3(right.x * 1.8f, r - l, right.y * 1.8f);
            return Matrix4x4.TRS(at, Quaternion.LookRotation(math.normalize(fwd), math.normalize(math.cross(fwd, side))), Vector3.one);
        }

        void Wheels(in Matrix4x4 body, float4[] wheels, float driven)
        {
            foreach (var w in wheels) Put(FarmPart.Wheel, body * Matrix4x4.TRS(new Vector3(w.x, w.z, w.y), Quaternion.Euler(math.degrees(driven / w.z) % 360f, 0f, 0f), new Vector3(w.w, w.z, w.z)));
        }

        static FarmPart Tractor(long id) { float u = FarmRules.Rand(id, 71); return u < 0.4f ? FarmPart.TractorRed : u < 0.7f ? FarmPart.TractorBlue : FarmPart.TractorGreen; }

        void AddMachines(Worked w, ref int left, float dt)
        {
            var s = w.State; var f = w.F;
            AddBales(w);
            bool stopped = s.Job != FarmJob.None && !s.Working && w.Held != DateTime.MinValue && s.Elapsed > 0;   // stands in the rain
            if (s.Job == FarmJob.None || !(s.Working || stopped) || left <= 0) return;
            left--; MachinesDrawn++;
            var path = w.Path(s.Job); var m = path.At(s.Elapsed);
            float driven = (float)(s.Elapsed % 3600.0) * path.Gang.Speed, d;
            float lift = m.Turning ? math.saturate(math.min(m.Turn, 1f - m.Turn) * 7f) : 0f;
            bool combine = s.Job == FarmJob.Combine;
            var body = Stand(f, m.Pos, m.Heading, combine ? 2f : 2.6f, combine ? 3.5f : 0.6f, out var at);
            d = math.distance(at, eyeAt);
            var turn = body.rotation; var fwd = (float3)(turn * Vector3.forward);
            if (combine)
            {
                Put(FarmPart.Combine, body); Wheels(body, FarmMesh.CombineWheels, driven);
                Put(FarmPart.Reel, body * Matrix4x4.TRS((Vector3)FarmMesh.ReelAxis, Quaternion.Euler((float)(s.Elapsed * 160.0 % 360.0), 0f, 0f), Vector3.one));
                solids.Add(new Solid { At = at + (float3)(turn * new Vector3(0f, 1.8f, -1.8f)), Turn = turn, Size = new float3(3f, 3.4f, 6.4f) }); solids.Add(new Solid { At = at + (float3)(turn * new Vector3(0f, 0.6f, 2.7f)), Turn = turn, Size = new float3(3.8f, 1f, 1.8f) });
                // A tractor waits with the trailer for the corn, on the strip the combine opened the field with.
                float v = f.VMax - 2.7f; var e = f.EndsAt(v);
                var park = Stand(f, new float2(e.x + 19f, v), 0f, 2.6f, 0.6f, out var pa);
                Put(Tractor(f.Id), park); Wheels(park, FarmMesh.TractorWheels, 0f); Put(FarmPart.Trailer, park); Wheels(park, FarmMesh.TrailerWheels, 0f);
                solids.Add(new Solid { At = pa + (float3)(park.rotation * new Vector3(0f, 1.4f, 1.3f)), Turn = park.rotation, Size = new float3(2.3f, 2.7f, 4.4f) }); solids.Add(new Solid { At = pa + (float3)(park.rotation * new Vector3(0f, 1.4f, -5.4f)), Turn = park.rotation, Size = new float3(2.4f, 2.4f, 5.2f) });
            }
            else
            {
                Put(Tractor(f.Id), body); Wheels(body, FarmMesh.TractorWheels, driven);
                solids.Add(new Solid { At = at + (float3)(turn * new Vector3(0f, 1.4f, 1.3f)), Turn = turn, Size = new float3(2.3f, 2.7f, 4.4f) });
                switch (s.Job)
                {
                    case FarmJob.Plough:
                    {
                        // Rows along u turn the soil to the ploughed side, on the right; on the way back the other bodies are down.
                        float side = m.Dir > 0f ? 0f : 180f;
                        if (m.Turning) side += (m.Pass % 2 == 0 ? 1f : -1f) * 180f * math.smoothstep(0.3f, 0.7f, m.Turn);
                        Put(FarmPart.Plough, body * Matrix4x4.TRS((Vector3)(FarmMesh.PloughAxis + new float3(0f, 0.42f * lift, 0f)), Quaternion.Euler(0f, 0f, side), Vector3.one));
                        solids.Add(new Solid { At = at + (float3)(turn * new Vector3(0f, 0.9f, -3.6f)), Turn = turn, Size = new float3(1.9f, 1.7f, 4f) });
                        break;
                    }
                    case FarmJob.Harrow: Put(FarmPart.Harrow, body * Matrix4x4.Translate(new Vector3(0f, 0.4f * lift, 0f))); solids.Add(new Solid { At = at + (float3)(turn * new Vector3(0f, 0.5f, -3f)), Turn = turn, Size = new float3(4.1f, 0.9f, 3.2f) }); break;
                    case FarmJob.Mow: Put(FarmPart.Mower, body * Matrix4x4.Translate(new Vector3(0f, 0.35f * lift, 0f))); solids.Add(new Solid { At = at + (float3)(turn * new Vector3(0f, 0.5f, -2.3f)), Turn = turn, Size = new float3(2.9f, 0.9f, 1.3f) }); break;
                    case FarmJob.Bale: Put(FarmPart.Baler, body); Wheels(body, FarmMesh.BalerWheels, driven); solids.Add(new Solid { At = at + (float3)(turn * new Vector3(0f, 1.2f, -4.5f)), Turn = turn, Size = new float3(2f, 2.2f, 3.8f) }); break;
                }
            }
            if (scene.Sun < 2f)
            {
                // Lamps shine forward and back: which are seen depends on the side the eye is on. The pool of light on the field: Farm/Field.hlsl.
                if (math.dot(fwd, eyeAt - at) > -2f) Put(combine ? FarmPart.CombineLamps : FarmPart.Lamps, body); else Put(FarmPart.TailLamps, body * Matrix4x4.Translate(new Vector3(0f, combine ? -0.2f : 0f, combine ? -5.1f : -0.95f)));
            }
            bool rich = !scene.Phone && scene.Share >= 1f;
            if (rich && s.Moving && !m.Turning && scene.PrecipMmH <= 0f && d < DustM) Dust(s.Job, at, fwd, path.Gang.Speed);
            if (s.Job == FarmJob.Plough && s.Working && d < BirdsM && scene.Sun > 0f) Followers(w, path, s.Elapsed, rich ? 14 : 6);
        }

        // ---- bales ----------------------------------------------------------------------------------------------------

        void AddBales(Worked w)
        {
            var s = w.State;
            if (s.Job != FarmJob.Bale && !s.Bales) return;
            var path = w.Path(FarmJob.Bale);
            if (w.Bales == null) (w.Bales, w.BaleT) = LayBales(w.F, path);
            double done = s.Job == FarmJob.Bale ? s.Elapsed : double.MaxValue;
            int cap = scene.Phone ? PhoneBales : MaxBales; var part = w.F.Crop == Crop.Grain ? FarmPart.StrawBale : FarmPart.Bale;
            for (int i = 0; i < w.Bales.Length && Count(part) < cap; i++)
            {
                if (w.BaleT[i] > done) break;
                var p = w.Bales[i]; float yaw = FarmRules.Rand(w.F.Id, 3000 + i) * 6.283f;
                var xz = FloatingOrigin.ToWorldXZ(new Utm33(p.x, p.y)); var at = new float3(xz.x, world.Ground(p), xz.y);
                Put(part, Matrix4x4.TRS(at, Quaternion.Euler(0f, math.degrees(yaw), 0f), Vector3.one));
                solids.Add(new Solid { At = at + new float3(0f, 0.6f, 0f), Turn = quaternion.RotateY(yaw), Size = new float3(1.2f, 1.2f, 1.1f) });
            }
        }

        int Count(FarmPart part) => batches.TryGetValue((int)part, out var b) ? b.N : 0;

        /// <summary>Where the baler drops its bales, and when: one each <see cref="BaleM2"/> worked, behind it.</summary>
        public static (double2[] at, double[] seconds) LayBales(FarmField f, FieldPath path)
        {
            var at = new List<double2>(); var t = new List<double>();
            float every = BaleM2 / path.Gang.Width, worked = every * 0.6f;   // metres of row in a bale
            for (int i = 0; i < path.Count; i++)
            {
                float2 e = path.WorkOf(i); float len = e.y - e.x; bool up = i % 2 == 0;
                for (float d = every - worked; d < len; d += every) { float u = up ? e.x + d : e.y - d; at.Add(f.At(up ? u - 5f : u + 5f, path.RowV(i))); t.Add(path.When(i, u) + 2.0); }
                worked = (worked + len) % every;
            }
            return (at.ToArray(), t.ToArray());
        }

        // ---- birds behind the plough -----------------------------------------------------------------------------------

        /// <summary>
        /// Gulls, and a few crows, on the fresh soil: each stands where the plough went some seconds ago, and as it draws away flies on in a low arc to the new
        /// furrow behind it. From the clock alone.
        /// </summary>
        void Followers(Worked w, FieldPath path, double t, int count)
        {
            for (int k = 0; k < count; k++)
            {
                bool crow = k % 4 == 3;
                double stay = 8.0 + 4.0 * FarmRules.Rand(w.F.Id, 400 + k), at = t + k * 3.7, slot = math.floor(at / stay); float into = (float)(at - slot * stay);
                double2 a = Furrow(w, path, (slot - 1) * stay - k * 3.7, k, (int)(slot - 1)), b = Furrow(w, path, slot * stay - k * 3.7, k, (int)slot);
                float len = (float)math.distance(a, b), fly = math.clamp(len / 6f, 1.2f, 5f), q = math.saturate(into / fly);
                var p = math.lerp(a, b, math.smoothstep(0f, 1f, q)); var go = (float2)(b - a);
                var xz = FloatingOrigin.ToWorldXZ(new Utm33(p.x, p.y)); float y = world.Ground(p);
                bool flies = q < 1f && len > 1.5f;
                if (flies) y += math.sin(math.PI * q) * math.min(5f, 1f + len * 0.12f);
                float yaw = flies ? math.atan2(go.x, go.y) : FarmRules.Rand(w.F.Id, 500 + k + (int)(slot % 97) * 16) * 6.283f + (into > fly + 5f ? 1.3f : 0f);
                float flap = math.frac((float)(at % 100.0) * (crow ? 4f : 3f));
                var pose = !flies ? BirdPose.Folded : flap < 0.25f ? BirdPose.Up : flap < 0.5f || flap >= 0.75f ? BirdPose.Glide : BirdPose.Down;
                Put((crow ? 150 : 100) + (int)pose, Matrix4x4.TRS(new Vector3(xz.x, y, xz.y), Quaternion.Euler(0f, math.degrees(yaw), 0f), Vector3.one));
            }
        }

        double2 Furrow(Worked w, FieldPath path, double t, int k, int slot)
        {
            var m = path.At(math.max(0.0, t - 1.0 - 6.0 * FarmRules.Rand(w.F.Id, 600 + k + (slot % 89 + 89) % 89 * 16)));
            float side = (FarmRules.Rand(w.F.Id, 700 + k + (slot % 83 + 83) % 83 * 16) - 0.85f) * 6f;   // mostly on the soil already turned
            float back = m.Turning ? 0f : 5f; var e = w.F.EndsAt(m.Pos.y);
            return w.F.At(math.clamp(m.Pos.x - m.Dir * back, e.x + 2f, e.y - 2f), math.clamp(m.Pos.y + side, w.F.VMin + 1f, w.F.VMax - 1f));
        }

        // ---- dust and drawing -----------------------------------------------------------------------------------------

        static readonly int DustAt = Shader.PropertyToID("_DustAt"), DustGo = Shader.PropertyToID("_DustGo"), DustColour = Shader.PropertyToID("_DustColour");

        void Dust(FarmJob job, float3 at, float3 fwd, float speed)
        {
            if (dustMat == null)
            {
                dustMat = Make("Farm/Dust", "FarmDust"); dustMesh = DustMesh(); dustBlock = new MaterialPropertyBlock();
                if (dustMat == null) return;
            }
            float strength = job == FarmJob.Harrow ? 0.34f : job == FarmJob.Combine ? 0.30f : job == FarmJob.Bale ? 0.16f : job == FarmJob.Plough ? 0.10f : 0.06f;
            var from = at - fwd * (job == FarmJob.Combine ? 4.6f : job == FarmJob.Harrow ? 4.2f : 3.4f) + new float3(0f, job == FarmJob.Combine ? 0.9f : 0.2f, 0f);
            dustBlock.SetVector(DustAt, new Vector4(from.x, from.y, from.z, job == FarmJob.Harrow || job == FarmJob.Combine ? 2.1f : 0.9f));
            dustBlock.SetVector(DustGo, new Vector4(fwd.x * speed, fwd.y * speed, fwd.z * speed, 0f));
            dustBlock.SetVector(DustColour, job == FarmJob.Combine || job == FarmJob.Bale ? new Vector4(0.52f, 0.44f, 0.27f, strength) : new Vector4(0.36f, 0.29f, 0.22f, strength));
            var rp = new RenderParams(dustMat) { matProps = dustBlock, worldBounds = new Bounds(from - fwd * 10f, new Vector3(50f, 20f, 50f)), shadowCastingMode = ShadowCastingMode.Off, receiveShadows = false, lightProbeUsage = LightProbeUsage.Off, reflectionProbeUsage = ReflectionProbeUsage.Off };
            Graphics.RenderMesh(rp, dustMesh, 0, Matrix4x4.identity);
        }

        /// <summary>Eighteen puffs: x and y the corner, z the puff's number 0..1; Farm/Dust.shader moves them.</summary>
        public static Mesh DustMesh()
        {
            const int N = 18; var p = new List<Vector3>(); var t = new List<int>();
            for (int k = 0; k < N; k++)
            {
                for (int c = 0; c < 4; c++) p.Add(new Vector3(c == 0 || c == 3 ? -1f : 1f, c < 2 ? -1f : 1f, (k + 0.5f) / N));
                t.Add(4 * k); t.Add(4 * k + 1); t.Add(4 * k + 2); t.Add(4 * k); t.Add(4 * k + 2); t.Add(4 * k + 3);
            }
            return Finish("Farm dust", p, null, t);
        }

        void DrawMachines(float3 eye)
        {
            eyeAt = eye;
            bool any = false; foreach (var b in batches.Values) any |= b.N > 0;
            if (!any) return;
            if (machineMat == null)
            {
                // Material assets with instancing on: the web build strips the instanced variants of any other (InstancingMaterialTests).
                var m = Resources.Load<Material>("Boats/Boats"); machineMat = m != null && m.shader.isSupported ? new Material(m) { name = "Farm machines" } : null;
                var l = Resources.Load<Material>("Ships/VesselGlow"); lampMat = l != null && l.shader.isSupported ? new Material(l) { name = "Farm lamps" } : null;
                lampMat?.SetFloat("_Radius", 0.12f);
            }
            var bounds = new Bounds(eye, Vector3.one * 1400f);
            bool shadows = scene.Share >= 1f && !scene.Phone;
            foreach (var kv in batches)
            {
                var b = kv.Value;
                if (b.N == 0) continue;
                bool lamp = kv.Key == (int)FarmPart.Lamps || kv.Key == (int)FarmPart.CombineLamps || kv.Key == (int)FarmPart.TailLamps;
                var mat = lamp ? lampMat : machineMat;
                if (mat == null) continue;
                var rp = new RenderParams(mat) { worldBounds = bounds, receiveShadows = !lamp, shadowCastingMode = !lamp && kv.Key < 100 && shadows ? ShadowCastingMode.On : ShadowCastingMode.Off, lightProbeUsage = LightProbeUsage.Off, reflectionProbeUsage = ReflectionProbeUsage.Off };
                Graphics.RenderMeshInstanced(rp, b.Mesh, 0, b.M, b.N);
            }
        }

        /// <summary>The names of the birds behind the plough, on a click.</summary>
        public void Offer(AnimalPick pick)
        {
            foreach (var kv in batches)
            {
                if (kv.Key < 100) continue;
                var (no, en) = BirdNames.Of(kv.Key >= 150 ? BirdSpecies.HoodedCrow : BirdSpecies.CommonGull);
                for (int i = 0; i < kv.Value.N; i++)
                {
                    var at = (float3)(Vector3)kv.Value.M[i].GetColumn(3) + new float3(0f, 0.15f, 0f);
                    if (pick.Near(at, 0.25f, out float score)) pick.Take(score, no, en, at, () => at);
                }
            }
        }

        /// <summary>The solid things on the fields within <paramref name="reach"/> m of a point, nearest or not, for the car's collisions.</summary>
        public void Near(float2 at, float reach, List<Solid> output) { foreach (var s in solids) if (math.distance(s.At.xz, at) < reach) output.Add(s); }

        void DisposeMachines()
        {
            foreach (var b in batches.Values) if (b.Mesh != null) RallyObjects.Destroy(b.Mesh);
            batches.Clear(); solids.Clear();
            foreach (var o in new UnityEngine.Object[] { machineMat, lampMat, dustMat, dustMesh }) if (o != null) RallyObjects.Destroy(o);
            machineMat = lampMat = dustMat = null; dustMesh = null;
        }
    }
}
