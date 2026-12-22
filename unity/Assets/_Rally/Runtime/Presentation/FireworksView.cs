using System;
using System.Runtime.InteropServices;
using Rally.Core;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;

namespace Rally.Presentation
{
    /// <summary>
    /// New Year fireworks (tasks/plan_20261221_fireworks.md, rules in Core/Fireworks): each second of the scene clock the 128 m
    /// cells with houses round the camera and the city shows plan their launches; a launch writes its particles once into a ring
    /// of one dynamic mesh (Resources/Fireworks/Fireworks.shader moves them in closed form), so a burst costs a range upload and no
    /// GameObject. Rockets with sparkling tails burst as peony, chrysanthemum, willow or crackle; cakes fire rows of small shots
    /// from the ground; each burst leaves a smoke puff on the wind and a flash, the nearest big one lights the scene faintly
    /// (one point light, at night). Bangs and crackles reach the ear at the speed of sound (<see cref="Sound"/>, played by the
    /// game's CarAudio), a rumble under the climax (<see cref="Rumble"/>). The ring's size follows the device and the QUALITY step
    /// (<see cref="Near"/>, <see cref="QualityStep"/>). Off season the object is inactive.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class FireworksView : MonoBehaviour
    {
        /// <summary>The houses and ground (set by GameController); null: only the city shows.</summary>
        public IFireworkGround Ground;
        /// <summary>The link's <c>&amp;fireworks=</c>: 0 none, N times the rates.</summary>
        public float Density = 1f;
        /// <summary>NEAR detail range / the phone budget: a smaller ring and radius.</summary>
        public bool Near;
        public int QualityStep;
        /// <summary>A bang, crackle or thump to play now at a level (0..1); set by GameController (CarAudio).</summary>
        public Action<FireworkSound, float> Sound;
        /// <summary>The climax rumble's level 0..1 (bangs heard over the last seconds).</summary>
        public float Rumble { get; private set; }

        [StructLayout(LayoutKind.Sequential)]
        struct Vtx
        {
            public Vector3 Start, Vel;
            public Vector4 Uv0, Uv1, Uv2, Uv3;
        }

        struct Pending { public double T; public FireworkSound Kind; public float Gain; }
        struct Flash { public double T; public Vector3 Pos; public Color Col; public float Power; }

        const int MaxLaunchesPerSlot = 512, MaxPending = 96, MaxFlashes = 12;
        static readonly int TimeId = Shader.PropertyToID("_FwTime"), OriginId = Shader.PropertyToID("_FwOrigin"),
            WindId = Shader.PropertyToID("_FwWind"), SmokeId = Shader.PropertyToID("_FwSmoke");

        static readonly Color[] Palette =
        {
            new Color(3.2f, 0.25f, 0.18f), new Color(0.3f, 3.0f, 0.5f), new Color(0.35f, 0.7f, 3.4f), new Color(3.2f, 2.0f, 0.5f),
            new Color(2.6f, 2.6f, 2.9f), new Color(2.2f, 0.45f, 3.0f), new Color(3.2f, 1.1f, 0.2f), new Color(0.4f, 2.6f, 2.8f),
        };
        static readonly Color Gold = new Color(3.0f, 1.7f, 0.45f), Orange = new Color(3.0f, 1.3f, 0.35f), White = new Color(3f, 3f, 3f);

        SkyAndTime sky;
        Mesh mesh;
        Material mat;
        GameObject go;
        Light flashLight;
        Ring sparks, smoke, far;
        Vtx[] vtx;
        float[] dieAt;
        int capacity, usable, dirtyMin = int.MaxValue, dirtyMax = -1;
        double epoch = double.NaN, lastT = double.NaN;
        long lastSlot;
        Utm33 anchor;
        bool failed;
        readonly FireworkLaunch[] launches = new FireworkLaunch[MaxLaunchesPerSlot];
        readonly Pending[] pending = new Pending[MaxPending];
        int pendingN;
        readonly Flash[] flashes = new Flash[MaxFlashes];
        int flashI;
        long[] cellX, cellY; int[] cellH; float[] cellK, cellD; int[] townIdx; int cellN, houses, townN;
        float nextCells, thin = 1f, thinFar = 1f, farShare = 1f, sparkScale = 1f, rumbleAcc;
        Utm33[] showUtm;

        // The debug window.
        int dropped;
        float launchesPerMin; double minuteStart; int minuteCount;

        void OnDisable() => Teardown();

        void Teardown()
        {
            if (go != null) Destroy(go);
            if (mesh != null) Destroy(mesh);
            if (mat != null) Destroy(mat);
            go = null; mesh = null; mat = null; flashLight = null; vtx = null; dieAt = null; capacity = 0;
            epoch = double.NaN; lastT = double.NaN; pendingN = 0; Rumble = 0f; rumbleAcc = 0f;
        }

        bool Ensure(int cap)
        {
            if (mesh != null && capacity == cap) return true;
            if (failed) return false;
            Teardown();
            var shader = Resources.Load<Shader>("Fireworks/Fireworks");
            if (shader == null || !shader.isSupported) { failed = true; RallyLog.Warn("fireworks: shader missing or unsupported; no fireworks"); return false; }
            capacity = cap;
            // Stars and heads 75 %, smoke 10 %, distant burst sprites 15 %.
            sparks = new Ring { Base = 0, Size = cap * 3 / 4 };
            smoke = new Ring { Base = sparks.Size, Size = cap / 10 };
            far = new Ring { Base = sparks.Size + smoke.Size, Size = cap - sparks.Size - smoke.Size };
            vtx = new Vtx[cap * 4];
            dieAt = new float[cap];
            for (int i = 0; i < vtx.Length; i++)
            {
                int c = i & 3;
                vtx[i].Uv0 = new Vector4(c == 0 || c == 3 ? -1f : 1f, c < 2 ? 0f : 1f, -1e9f, 0f);
            }
            var idx = new ushort[cap * 6];
            for (int p = 0; p < cap; p++)
            {
                int v = p * 4, k = p * 6;
                idx[k] = (ushort)v; idx[k + 1] = (ushort)(v + 1); idx[k + 2] = (ushort)(v + 2);
                idx[k + 3] = (ushort)v; idx[k + 4] = (ushort)(v + 2); idx[k + 5] = (ushort)(v + 3);
            }
            mesh = new Mesh { name = "Fireworks" };
            mesh.MarkDynamic();
            mesh.SetVertexBufferParams(vtx.Length,
                new VertexAttributeDescriptor(VertexAttribute.Position, VertexAttributeFormat.Float32, 3),
                new VertexAttributeDescriptor(VertexAttribute.Normal, VertexAttributeFormat.Float32, 3),
                new VertexAttributeDescriptor(VertexAttribute.TexCoord0, VertexAttributeFormat.Float32, 4),
                new VertexAttributeDescriptor(VertexAttribute.TexCoord1, VertexAttributeFormat.Float32, 4),
                new VertexAttributeDescriptor(VertexAttribute.TexCoord2, VertexAttributeFormat.Float32, 4),
                new VertexAttributeDescriptor(VertexAttribute.TexCoord3, VertexAttributeFormat.Float32, 4));
            const MeshUpdateFlags keep = MeshUpdateFlags.DontRecalculateBounds | MeshUpdateFlags.DontValidateIndices | MeshUpdateFlags.DontNotifyMeshUsers;
            mesh.SetVertexBufferData(vtx, 0, 0, vtx.Length, 0, keep);
            mesh.SetIndexBufferParams(idx.Length, IndexFormat.UInt16);
            mesh.SetIndexBufferData(idx, 0, 0, idx.Length, keep);
            mesh.subMeshCount = 1;
            mesh.SetSubMesh(0, new SubMeshDescriptor(0, idx.Length), keep);
            mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 1e6f);   // the shader places everything; never culled
            mat = new Material(shader) { name = "Fireworks" };
            go = new GameObject("Fireworks") { hideFlags = HideFlags.DontSave };
            go.transform.SetParent(transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            r.lightProbeUsage = LightProbeUsage.Off;
            r.reflectionProbeUsage = ReflectionProbeUsage.Off;
            var lgo = new GameObject("FireworksFlash") { hideFlags = HideFlags.DontSave };
            lgo.transform.SetParent(go.transform, false);
            flashLight = lgo.AddComponent<Light>();
            flashLight.type = LightType.Point;
            flashLight.shadows = LightShadows.None;
            flashLight.range = 350f;
            flashLight.enabled = false;
            return true;
        }

        void LateUpdate()
        {
            var cam = Camera.main;
            if (sky == null) sky = GetComponent<SkyAndTime>();
            if (Density <= 0f || sky == null || cam == null) { Hide(); return; }
            var utc = sky.Utc;
            var local = OsloTime.ToLocal(utc);
            float rate = Fireworks.BaseRate * Fireworks.Shape(local) * Density;
            float showRate = Fireworks.ShowRate(local);
            double t = AirTraffic.Seconds(utc);
            bool live = !double.IsNaN(epoch) && t - epoch < liveUntil;
            if (rate <= 0f && showRate <= 0f && !live) { Hide(); return; }
            int cap = Fireworks.Particles(Near, 0);
            if (!Ensure(cap)) return;
            if (!go.activeSelf) go.SetActive(true);
            usable = Mathf.Min(capacity, Fireworks.Particles(Near, QualityStep));
            sparks.Use = Mathf.Min(sparks.Size, usable * 3 / 4);
            smoke.Use = Mathf.Min(smoke.Size, usable / 10);
            far.Use = Mathf.Min(far.Size, usable - sparks.Use - smoke.Use);
            sparkScale = Fireworks.SparkScale(Near, QualityStep);

            Vector3 eye = cam.transform.position;
            var eyeUtm = FloatingOrigin.ToUtm(new float3(eye.x, eye.y, eye.z));
            // A new start: the epoch (float times in the shader), the anchor (float positions), the replay of the last seconds.
            double dE = eyeUtm.E - anchor.E, dN = eyeUtm.N - anchor.N;
            if (double.IsNaN(epoch) || t < lastT - 0.5 || t > lastT + 30 || t - epoch > 4000 || dE * dE + dN * dN > 8000.0 * 8000.0)
            {
                Clear();
                epoch = Math.Floor(t) - Fireworks.ReplayS - 1;
                anchor = eyeUtm;
                lastSlot = (long)Math.Floor(t) - Fireworks.ReplayS - 1;
                nextCells = 0f;
            }
            lastT = t;
            eyeGroundY = Ground != null ? Ground.Ground(eyeUtm) : float.NaN;
            if (float.IsNaN(eyeGroundY)) eyeGroundY = eye.y - 2f;
            if (Time.unscaledTime >= nextCells) { FindCells(eyeUtm, rate, cam.transform.forward, Fireworks.Shape(local)); nextCells = Time.unscaledTime + 2f; }

            var w = sky.Weather;
            // The wind at the bursts' height (~100 m): the surface wind's direction, a third stronger (3 m/s when unknown).
            float windMs = float.IsNaN(w.WindMs) ? 3f : Mathf.Min(w.WindMs * 1.3f, 25f), windTo = (w.WindFromDeg + 180f) * Mathf.Deg2Rad;
            var windV = new Vector3(Mathf.Sin(windTo) * windMs, 0f, Mathf.Cos(windTo) * windMs);
            long slotNow = (long)Math.Floor(t);
            int planned = 0;
            for (long s = lastSlot + 1; s <= slotNow; s++)
            {
                int n = 0;
                double slotUtcT = s + 0.5;
                var slotLocal = OsloTime.ToLocal(new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddSeconds(slotUtcT));
                float r = Fireworks.BaseRate * Fireworks.Shape(slotLocal) * Density;
                if (r > 0f)
                    for (int c = 0; c < cellN && n < launches.Length; c++)
                        n = Fireworks.PlanCell(cellX[c], cellY[c], s, cellH[c], r * cellK[c], cellD[c] <= Fireworks.NearKeepM ? thin : cellD[c] <= Fireworks.FullM ? thinFar : farShare, launches, n);
                if (r > 0f)
                    for (int i = 0; i < townN && n < launches.Length; i++)
                        n = Fireworks.PlanTown(townIdx[i], s, r, farShare, launches, n);
                float sr = Fireworks.ShowRate(slotLocal);
                if (sr > 0f)
                    for (int i = 0; i < Fireworks.Shows.Length; i++)
                    {
                        var su = ShowUtm(i);
                        double se = su.E - eyeUtm.E, sn = su.N - eyeUtm.N;
                        if (se * se + sn * sn < (double)Fireworks.ShowRadiusM * Fireworks.ShowRadiusM)
                            n = Fireworks.PlanShow(i, s, sr * Mathf.Min(Density, 3f), thin, launches, n);
                    }
                for (int i = 0; i < n; i++) if (Launch(launches[i], t, eyeUtm, windV)) planned++;
            }
            lastSlot = slotNow;
            FireCakes(t, windV);
            minuteCount += planned;
            if (t - minuteStart >= 60) { launchesPerMin = minuteCount * 60f / (float)Math.Max(t - minuteStart, 1); minuteCount = 0; minuteStart = t; }
            if (minuteStart > t) minuteStart = t;

            Upload();

            float dark = WindowLights.Darkness(SceneState.Current.ExposureEv);
            float glow = 0.1f + 0.9f * dark;
            float vis = Fireworks.VisibilityM(w);
            float cloudY = eyeGroundY + Fireworks.CloudBaseM(w);
            var origin = FloatingOrigin.ToWorld(anchor, 0f);
            Shader.SetGlobalVector(TimeId, new Vector4((float)(t - epoch), glow, vis, cloudY));
            Shader.SetGlobalVector(OriginId, new Vector4(origin.x, 0f, origin.z, 0f));
            Shader.SetGlobalVector(WindId, new Vector4(windV.x, 0f, windV.z, 0f));
            var amb = (RenderSettings.ambientSkyColor.linear + RenderSettings.ambientEquatorColor.linear) * 0.5f;
            Shader.SetGlobalVector(SmokeId, new Vector4(0.35f + amb.r * 1.2f, 0.35f + amb.g * 1.2f, 0.36f + amb.b * 1.2f, 0f) * (0.03f + 0.97f * (1f - dark)));   // grey by day, barely there against the night sky (it was glowing blobs)

            if (Time.unscaledTime >= nextLog) { nextLog = Time.unscaledTime + 30f; RallyLog.Info(Describe().TrimEnd()); }   // the season's state in the log
            PlaySounds(t);
            UpdateFlash(t, eye, origin, glow, dark);
        }

        float liveUntil = 0f, nextLog;

        void Hide()
        {
            if (go != null && go.activeSelf) { go.SetActive(false); Clear(); epoch = double.NaN; }
            Rumble = 0f; rumbleAcc = 0f; pendingN = 0;
        }

        void Clear()
        {
            if (vtx == null) return;
            for (int i = 0; i < vtx.Length; i++) vtx[i].Uv0.z = -1e9f;
            for (int i = 0; i < dieAt.Length; i++) dieAt[i] = 0f;
            sparks.Head = 0; smoke.Head = 0; far.Head = 0; cakeN = 0; dirtyMin = 0; dirtyMax = capacity - 1; pendingN = 0; liveUntil = 0f;
            for (int i = 0; i < flashes.Length; i++) flashes[i] = default;
        }

        Utm33[] townUtm;
        float eyeGroundY;

        Utm33 TownUtm(int i)
        {
            if (townUtm == null)
            {
                townUtm = new Utm33[Fireworks.Towns.Length];
                for (int k = 0; k < townUtm.Length; k++) townUtm[k] = Proj.ToUtm(new LatLon(Fireworks.Towns[k].Lat, Fireworks.Towns[k].Lon));
            }
            return townUtm[i];
        }

        Utm33 ShowUtm(int i)
        {
            if (showUtm == null)
            {
                showUtm = new Utm33[Fireworks.Shows.Length];
                for (int k = 0; k < showUtm.Length; k++) showUtm[k] = Proj.ToUtm(new LatLon(Fireworks.Shows[k].Lat, Fireworks.Shows[k].Lon));
            }
            return showUtm[i];
        }

        /// <summary>
        /// The 128 m cells with houses within the radius, each with its rate factor (Fireworks.CellBoost: near on New Year's night,
        /// in front of the camera) and class — near (≤ 500 m), full (≤ 1.5 km), far sprite — and the shares the rings can take:
        /// near first, then the rest of the full launches (Fireworks.ThinSplitCost), the distant sprites on their own ring.
        /// </summary>
        void FindCells(Utm33 eye, float rate, Vector3 forward, float shape)
        {
            float radius = Near ? Fireworks.NearRadiusM : Fireworks.RadiusM;
            int n = (int)Mathf.Ceil(radius / Fireworks.Cell) + 1;
            int max = (2 * n + 1) * (2 * n + 1);
            if (cellX == null || cellX.Length < max) { cellX = new long[max]; cellY = new long[max]; cellH = new int[max]; cellK = new float[max]; cellD = new float[max]; }
            cellN = 0; houses = 0;
            var fwd = new Vector2(forward.x, forward.z);
            fwd = fwd.sqrMagnitude > 1e-6f ? fwd.normalized : Vector2.up;
            float r = Mathf.Max(rate, Fireworks.BaseRate * Density) / 3600f;
            float nearCost = 0f, fullCost = 0f, farPerS = 0f;
            if (Ground != null)
            {
                long cx0 = (long)Math.Floor(eye.E / Fireworks.Cell), cy0 = (long)Math.Floor(eye.N / Fireworks.Cell);
                float r2 = (radius / Fireworks.Cell) * (radius / Fireworks.Cell);
                for (int j = -n; j <= n; j++)
                    for (int i = -n; i <= n; i++)
                    {
                        if (i * i + j * j > r2) continue;
                        if (!Ground.Houses(cx0 + i, cy0 + j, out int h) || h <= 0) continue;
                        var to = new Vector2((float)((cx0 + i + 0.5) * Fireworks.Cell - eye.E), (float)((cy0 + j + 0.5) * Fireworks.Cell - eye.N));
                        float d = to.magnitude;
                        float k = Fireworks.CellBoost(d, d > 1f ? Vector2.Dot(to / d, fwd) : 1f, shape);
                        cellX[cellN] = cx0 + i; cellY[cellN] = cy0 + j; cellH[cellN] = h; cellK[cellN] = k; cellD[cellN] = d; cellN++;
                        houses += h;
                        float perS = h * k * r;
                        if (d <= Fireworks.NearKeepM) nearCost += perS * Fireworks.LaunchCost(d, sparkScale);
                        else if (d <= Fireworks.FullM) fullCost += perS * Fireworks.LaunchCost(d, sparkScale);
                        else farPerS += perS;
                    }
            }
            Fireworks.ThinSplitCost(nearCost, fullCost, sparks.Use > 0 ? sparks.Use : Fireworks.Particles(Near, QualityStep) * 3 / 4, out thin, out thinFar);
            // The distant sprites (one particle, ~2.5 s each): the far cells and the towns out to the horizon share the far ring.
            float farRadius = Near ? Fireworks.NearFarRadiusM : Fireworks.FarRadiusM;
            townN = 0;
            for (int t = 0; t < Fireworks.Towns.Length; t++)
            {
                var tu = TownUtm(t);
                double de = tu.E - eye.E, dn = tu.N - eye.N;
                float d = (float)Math.Sqrt(de * de + dn * dn), tr = Fireworks.Towns[t].RadiusM;
                if (d - tr > farRadius || d + tr < radius) continue;   // out of reach, or all inside the cells' radius
                if (townIdx == null) townIdx = new int[Fireworks.Towns.Length];
                townIdx[townN++] = t;
                farPerS += Fireworks.Towns[t].Homes * r * Mathf.Clamp01((d + tr - radius) / (2f * tr));
            }
            int farUse = far.Use > 0 ? far.Use : 64;
            farShare = farPerS * 2.5f <= 0.8f * farUse ? 1f : 0.8f * farUse / (farPerS * 2.5f);
        }

        /// <summary>One launch: its site, then the rocket and burst (or the cake's shots) into the ring; false when it found no room.</summary>
        bool Launch(in FireworkLaunch l, double now, Utm33 eyeUtm, Vector3 wind)
        {
            Utm33 site; float groundY; float size = 1f;
            if (l.Show <= -2)
            {
                int ti = -2 - l.Show;
                var tu = TownUtm(ti);
                float ang = l.U * Mathf.PI * 2f, rr = Fireworks.Towns[ti].RadiusM * Mathf.Sqrt(l.V);
                site = new Utm33(tu.E + Mathf.Cos(ang) * rr, tu.N + Mathf.Sin(ang) * rr);
                double te = site.E - eyeUtm.E, tn = site.N - eyeUtm.N;
                float td = (float)Math.Sqrt(te * te + tn * tn);
                if (td < (Near ? Fireworks.NearRadiusM : Fireworks.RadiusM)) return false;   // the cells there fire their own
                groundY = Ground != null ? Ground.Ground(site) : float.NaN;
                if (float.IsNaN(groundY)) groundY = eyeGroundY;
                return FarBurst(l, new Vector3((float)(site.E - anchor.E), groundY, (float)(site.N - anchor.N)), td);
            }
            if (l.Show >= 0)
            {
                var sh = Fireworks.Shows[l.Show];
                var su = ShowUtm(l.Show);
                site = new Utm33(su.E + (l.U - 0.5f) * 60f, su.N + (l.V - 0.5f) * 60f);
                groundY = sh.GroundM;
                size = sh.Size * 2f;
            }
            else
            {
                if (!Fireworks.Site(l, Ground, out site, out groundY)) return false;
            }
            var start = new Vector3((float)(site.E - anchor.E), groundY + 0.3f, (float)(site.N - anchor.N));
            double de = site.E - eyeUtm.E, dn = site.N - eyeUtm.N;
            float dist = (float)Math.Sqrt(de * de + dn * dn);
            if (l.Show == -1 && dist > Fireworks.FullM) return FarBurst(l, start, dist);
            return l.Kind == FireworkKind.Cake ? Cake(l, start, dist) : Rocket(l, start, dist, size, wind);
        }

        /// <summary>A rocket: the rising head with its tail of sparks, then the burst (flash, stars, smoke) where the head is at the burst time.</summary>
        bool Rocket(in FireworkLaunch l, Vector3 start, float dist, float size, Vector3 wind)
        {
            uint s = l.Seed;
            var kind = Fireworks.Burst(s);
            bool show = size > 1.5f;
            float ds = show ? 1f : Fireworks.StarScale(dist);
            int stars = (int)((kind == BurstKind.Crackle ? 40 : kind == BurstKind.Willow ? 70 : 90) * sparkScale * ds * (show ? 1.4f : 1f));
            int pops = kind == BurstKind.Crackle ? (int)(110 * sparkScale * ds) : 0;
            int tailSparks = (int)(8 * sparkScale);
            int total = 1 + tailSparks + 1 + stars + pops;
            float ascent = show ? 2.4f + 1.0f * Fireworks.U(s, 30) : 1.3f + 1.1f * Fireworks.U(s, 30);
            float vy = show ? 85f + 20f * Fireworks.U(s, 31) : 56f + 20f * Fireworks.U(s, 31);
            float tiltA = Fireworks.U(s, 32) * Mathf.PI * 2f, tilt = 2f + 5f * Fireworks.U(s, 33);
            var v0 = new Vector3(Mathf.Cos(tiltA) * tilt, vy, Mathf.Sin(tiltA) * tilt);
            const float rk = 0.25f, rg = 9.8f;
            float life = kind == BurstKind.Willow ? 4.6f : kind == BurstKind.Crackle ? 2.4f : 2.4f;
            float smokeLife = 25f + 15f * Fireworks.U(s, 34);
            float tL = (float)(l.T - epoch);
            float tB = tL + ascent;
            if (!Alloc(ref sparks, total, tB + life * 1.1f + 0.5f, out int p)) { dropped++; return false; }
            var burst = start + Fireworks.Ballistic(v0, rk, rg, wind, ascent);
            // Head and tail.
            Put(p++, start, v0, tL, ascent, rk, rg, 0.18f, 0.12f, Orange, Orange * 0.5f, 1f, s);
            for (int i = 0; i < tailSparks; i++)
            {
                float at = ascent * (i + 0.5f) / tailSparks;
                var sp = start + Fireworks.Ballistic(v0, rk, rg, wind, at);
                Put(p++, sp, Sphere(s, 40 + i) * 3f, tL + at, 0.5f, 1.5f, 6f, 0.06f, 0.08f, Orange * 0.6f, Orange * 0.2f, 0f, s + (uint)i);
            }
            // The burst: colours, a flash and smoke.
            var c1 = Palette[(int)(Fireworks.U(s, 35) * Palette.Length) % Palette.Length];
            var c2 = Fireworks.U(s, 36) < 0.3f ? Palette[(int)(Fireworks.U(s, 37) * Palette.Length) % Palette.Length] : c1;
            if (kind == BurstKind.Willow) { c1 = Gold; c2 = Gold * 0.6f; }
            if (kind == BurstKind.Crackle) { c1 = Fireworks.U(s, 38) < 0.5f ? Gold : White; c2 = c1 * 0.5f; }
            if (kind == BurstKind.Chrysanthemum) { c2 = c1; c1 = Gold; }
            Put(p++, burst, Vector3.zero, tB, 0.35f, 1f, 0f, 9f * size, 0f, Color.Lerp(c1, White, 0.5f) * 1.5f, c1, 4f, s);
            if (Alloc(ref smoke, 2, tB + 0.3f + smokeLife, out int q))
                for (int i = 0; i < 2; i++)
                    Put(q++, burst + Sphere(s, 50 + i) * 4f, Sphere(s, 52 + i) * 1.5f, tB + 0.3f, smokeLife, 0.4f, -0.15f, (3f + 2f * Fireworks.U(s, 54 + i)) * size, 0f, Color.white, Color.white, 2f, s + 7u * (uint)i);
            float radius = (kind == BurstKind.Willow ? 26f : kind == BurstKind.Crackle ? 18f : 30f) * size * (0.8f + 0.4f * Fireworks.U(s, 39));
            float k = kind == BurstKind.Willow ? 2.4f : 1.9f, g = kind == BurstKind.Willow ? 7f : 5f;
            float trail = kind == BurstKind.Willow ? 0.55f : kind == BurstKind.Chrysanthemum ? 0.3f : 0.12f;
            for (int i = 0; i < stars; i++)
            {
                var dir = Sphere(s, 100 + i);
                float sp = radius * k * (0.85f + 0.15f * Fireworks.U(s, 600 + i));
                float lf = life * (0.75f + 0.35f * Fireworks.U(s, 1100 + i));
                Put(p++, burst, dir * sp, tB, lf, k, g, 0.22f * Mathf.Sqrt(size), trail, c1, c2, 0f, s + (uint)i * 31u);
            }
            for (int i = 0; i < pops; i++)
            {
                var at = burst + Sphere(s, 2000 + i) * radius * (0.4f + 0.7f * Fireworks.U(s, 2600 + i));
                Put(p++, at, Vector3.down * 2f, tB + 0.45f + 0.9f * Fireworks.U(s, 3200 + i), 0.18f, 1f, 0f, 0.35f, 0f, White * 1.4f, White, 3f, s + (uint)i * 17u);
            }
            Queue(l.T + ascent, burst, dist, size, kind == BurstKind.Crackle);
            AddFlash(tB, burst, c1, size * (kind == BurstKind.Crackle ? 0.7f : 1f));
            liveUntil = Mathf.Max(liveUntil, tL + ascent + smokeLife);
            return true;
        }

        /// <summary>A cake burning: its seed, where it stands, how far from the ear, when it was lit and the next shot to fire.</summary>
        struct CakeState { public uint Seed; public Vector3 Start; public float Dist, TL; public double T; public int Next, Shots; public float Span; }
        readonly CakeState[] cakes = new CakeState[64];
        int cakeN;

        /// <summary>A cake: a row of small shots fanned from the ground over 10–30 s, each a short comet and a small burst; smoke now
        /// and then. Its shots are written a second before they fire (<see cref="FireCakes"/>), so a cake holds ring space only for
        /// the shots in the air.</summary>
        bool Cake(in FireworkLaunch l, Vector3 start, float dist)
        {
            if (cakeN >= cakes.Length) { dropped++; return false; }
            uint s = l.Seed;
            var c = new CakeState
            {
                Seed = s, Start = start, Dist = dist, TL = (float)(l.T - epoch), T = l.T,
                Shots = 15 + (int)(25 * Fireworks.U(s, 40)), Span = 10f + 20f * Fireworks.U(s, 41),
            };
            if (Alloc(ref smoke, 1, c.TL + c.Span + 20f, out int q)) Put(q, start + Vector3.up * 2f, Vector3.up, c.TL, c.Span + 20f, 0.4f, -0.1f, 3f, 0f, Color.white, Color.white, 2f, s);
            cakes[cakeN++] = c;
            liveUntil = Mathf.Max(liveUntil, c.TL + c.Span + 30f);
            return true;
        }

        /// <summary>The cakes' shots due within the next second, written into the ring; a burnt-out cake leaves the list.</summary>
        void FireCakes(double now, Vector3 wind)
        {
            for (int k = 0; k < cakeN;)
            {
                ref var ck = ref cakes[k];
                uint s = ck.Seed;
                int per = Mathf.Max(4, (int)(16 * sparkScale));
                var c = Palette[(int)(Fireworks.U(s, 42) * Palette.Length) % Palette.Length];
                var c2 = Palette[(int)(Fireworks.U(s, 43) * Palette.Length) % Palette.Length];
                const float rk = 0.4f, rg = 9.8f;
                float fanA = Fireworks.U(s, 44) * Mathf.PI;
                for (; ck.Next < ck.Shots && ck.T + ck.Span * ck.Next / ck.Shots <= now + 1.0; ck.Next++)
                {
                    int j = ck.Next;
                    float at = ck.TL + ck.Span * j / ck.Shots;
                    if (epoch + at < now - 0.5) continue;   // a shot missed (a stall): skip it
                    float fan = (j % 5 - 2) * 0.12f;
                    var v0 = new Vector3(Mathf.Cos(fanA) * fan * 35f, 34f + 6f * Fireworks.U(s, 50 + j), Mathf.Sin(fanA) * fan * 35f);
                    float up = 1.0f + 0.3f * Fireworks.U(s, 90 + j);
                    var b = ck.Start + Fireworks.Ballistic(v0, rk, rg, wind, up);
                    var cc = (j & 1) == 0 ? c : c2;
                    if (!Alloc(ref sparks, 2 + per, at + up + 1.5f, out int p)) { dropped++; continue; }
                    Put(p++, ck.Start, v0, at, up, rk, rg, 0.12f, 0.1f, Orange, Orange, 1f, s + (uint)j);
                    Put(p++, b, Vector3.zero, at + up, 0.25f, 1f, 0f, 3.5f, 0f, cc, cc, 4f, s + (uint)j);
                    for (int i = 0; i < per; i++)
                    {
                        var dir = Sphere(s + (uint)j * 7919u, i);
                        Put(p++, b, dir * (12f + 4f * Fireworks.U(s, 300 + j * 31 + i)) * 2f, at + up, 1.0f + 0.4f * Fireworks.U(s, 700 + j * 31 + i), 2f, 5f, 0.16f, 0.12f, cc, cc * 0.6f, 0f, s + (uint)(j * 64 + i));
                    }
                    if (j % 5 == 0 && Alloc(ref smoke, 1, at + up + 25f, out int sq))
                        Put(sq, b, Vector3.up, at + up, 25f, 0.4f, -0.15f, 3f, 0f, Color.white, Color.white, 2f, s + (uint)j);
                    if (j < 4 || j % 3 == 0) QueueAt(epoch + at, ck.Dist, FireworkSound.Thump, Fireworks.SoundGain(ck.Dist, 0.5f));
                    if (j % 2 == 0) AddFlash(at + up, b, cc, 0.35f);
                }
                if (ck.Next >= ck.Shots) cakes[k] = cakes[--cakeN]; else k++;
            }
        }

        /// <summary>A distant burst: one sprite (Fireworks.shader kind 5: a ring of stars opening, rays and a halo on the sky), 60–110 m
        /// over the ground, and a faint pop at the speed of sound.</summary>
        bool FarBurst(in FireworkLaunch l, Vector3 ground, float dist)
        {
            uint s = l.Seed;
            float tB = (float)(l.T - epoch) + 1.5f;
            if (!Alloc(ref far, 1, tB + 2.6f, out int p)) { dropped++; return false; }
            var c = Fireworks.U(s, 36) < 0.25f ? Gold : Palette[(int)(Fireworks.U(s, 35) * Palette.Length) % Palette.Length];
            var at = ground + Vector3.up * (60f + 50f * Fireworks.U(s, 31));
            Put(p, at, Vector3.zero, tB, 2.2f + 0.6f * Fireworks.U(s, 32), 1f, 1.5f, 28f + 20f * Fireworks.U(s, 33), 0f, c, c * 0.5f, 5f, s);
            QueueAt(l.T + 1.5, dist, Fireworks.U(s, 5) < 0.2f ? FireworkSound.Crackle : FireworkSound.Bang, Fireworks.SoundGain(dist, 0.7f));
            liveUntil = Mathf.Max(liveUntil, tB + 3f);
            return true;
        }

        static Vector3 Sphere(uint seed, int i)
        {
            float z = Fireworks.U(seed, 5000 + i) * 2f - 1f, a = Fireworks.U(seed, 9000 + i) * Mathf.PI * 2f;
            float r = Mathf.Sqrt(Mathf.Max(0f, 1f - z * z));
            return new Vector3(r * Mathf.Cos(a), z, r * Mathf.Sin(a));
        }

        /// <summary>A part of the particle buffer used as a ring: stars and heads (short lives) or smoke (long ones).</summary>
        struct Ring { public int Base, Size, Use, Head; }

        /// <summary>n particles in a row of the ring, free (dead) now, kept until <paramref name="until"/>: the first free run from
        /// the head on, stepping past live ones (a cake's later shots live long); false when the whole ring has no such run.</summary>
        bool Alloc(ref Ring r, int n, float until, out int start)
        {
            start = -1;
            if (n > r.Use) return false;
            float now = lastT - epoch > 0 ? (float)(lastT - epoch) : 0f;
            int at = r.Head, scanned = 0;
            while (true)
            {
                if (scanned > r.Use) return false;
                if (at + n > r.Use) { scanned += r.Use - at; at = 0; continue; }
                int blocked = -1;
                for (int i = at + n - 1; i >= at; i--) if (dieAt[r.Base + i] > now) { blocked = i; break; }
                if (blocked < 0) break;
                scanned += blocked + 1 - at; at = blocked + 1;
            }
            start = r.Base + at;
            for (int i = start; i < start + n; i++) dieAt[i] = until;
            r.Head = at + n;
            dirtyMin = Mathf.Min(dirtyMin, start);
            dirtyMax = Mathf.Max(dirtyMax, start + n - 1);
            return true;
        }

        void Put(int p, Vector3 start, Vector3 vel, float birth, float life, float drag, float gravity, float half, float trail, Color c, Color late, float kind, uint seed)
        {
            float sd = (seed & 0xFFFF) / 65536f;
            for (int q = 0; q < 4; q++)
            {
                ref var v = ref vtx[p * 4 + q];
                v.Start = start; v.Vel = vel;
                v.Uv0.z = birth; v.Uv0.w = life;
                v.Uv1 = new Vector4(drag, gravity, half, trail);
                v.Uv2 = new Vector4(c.r, c.g, c.b, kind);
                v.Uv3 = new Vector4(late.r, late.g, late.b, sd);
            }
        }

        void Upload()
        {
            if (dirtyMax < dirtyMin) return;
            const MeshUpdateFlags keep = MeshUpdateFlags.DontRecalculateBounds | MeshUpdateFlags.DontValidateIndices | MeshUpdateFlags.DontNotifyMeshUsers;
            int a = dirtyMin * 4, n = (dirtyMax - dirtyMin + 1) * 4;
            mesh.SetVertexBufferData(vtx, a, a, n, 0, keep);
            dirtyMin = int.MaxValue; dirtyMax = -1;
        }

        void Queue(double burstT, Vector3 at, float distGround, float size, bool crackle)
        {
            float d = distGround;
            float gain = Fireworks.SoundGain(d, Mathf.Min(size, 2f));
            QueueAt(burstT, d, FireworkSound.Bang, gain);
            if (crackle) QueueAt(burstT + 0.5, d, FireworkSound.Crackle, gain * 0.8f);
        }

        void QueueAt(double t, float dist, FireworkSound kind, float gain)
        {
            if (gain < 0.015f) return;
            if (pendingN >= MaxPending)
            {
                int quiet = 0;
                for (int i = 1; i < pendingN; i++) if (pending[i].Gain < pending[quiet].Gain) quiet = i;
                if (pending[quiet].Gain >= gain) return;
                pending[quiet] = pending[--pendingN];
            }
            pending[pendingN++] = new Pending { T = t + Fireworks.SoundDelayS(dist), Kind = kind, Gain = gain };
        }

        void PlaySounds(double now)
        {
            int played = 0;
            for (int i = 0; i < pendingN;)
            {
                if (pending[i].T > now) { i++; continue; }
                var e = pending[i];
                pending[i] = pending[--pendingN];
                if (now - e.T > 0.5 || played >= 4) continue;   // a stale one (a stall, a jump) or too many at once
                played++;
                if (e.Kind == FireworkSound.Bang) rumbleAcc += e.Gain;
                Sound?.Invoke(e.Kind, e.Gain);
            }
            rumbleAcc *= Mathf.Exp(-Time.deltaTime / 2.5f);
            Rumble = Mathf.Clamp01(rumbleAcc * 0.12f);
        }

        void AddFlash(float t, Vector3 pos, Color c, float power)
        {
            flashes[flashI] = new Flash { T = epoch + t, Pos = pos, Col = c, Power = power };
            flashI = (flashI + 1) % MaxFlashes;
        }

        /// <summary>The point light at the burst that lights the camera's surroundings most right now (night only, faint).</summary>
        void UpdateFlash(double now, Vector3 eye, Vector3 origin, float glow, float dark)
        {
            float best = 0f; int bi = -1;
            for (int i = 0; i < MaxFlashes; i++)
            {
                var f = flashes[i];
                if (f.Power <= 0f) continue;
                float age = (float)(now - f.T);
                if (age < 0f || age > 0.8f) continue;
                float d = Vector3.Distance(f.Pos + origin, eye);
                float e = f.Power * Mathf.Exp(-age / 0.15f) / (1f + d * d / (200f * 200f));
                if (e > best) { best = e; bi = i; }
            }
            float intensity = best * 6f * dark;
            if (bi < 0 || intensity < 0.05f) { if (flashLight.enabled) flashLight.enabled = false; return; }
            var fl = flashes[bi];
            flashLight.transform.position = fl.Pos + origin;
            var col = fl.Col; float m = Mathf.Max(col.maxColorComponent, 1e-3f);
            flashLight.color = new Color(col.r / m, col.g / m, col.b / m);
            flashLight.intensity = intensity;
            flashLight.range = 250f + 250f * fl.Power;
            if (!flashLight.enabled) flashLight.enabled = true;
        }

        /// <summary>The debug window's line.</summary>
        public string Describe()
        {
            if (Density <= 0f) return "fireworks off (&fireworks=0)\n";
            if (sky == null) return "";
            var local = OsloTime.ToLocal(sky.Utc);
            float shape = Fireworks.Shape(local);
            if (shape <= 0f && Fireworks.ShowRate(local) <= 0f) return "fireworks: not the season (29 Dec – 2 Jan)\n";
            return FormattableString.Invariant(
                $"fireworks: ×{shape:0.##}{(Fireworks.IsClimax(local) ? " CLIMAX" : "")}{(Density != 1f ? $" (link ×{Density:0.#})" : "")}, {cellN} cells / {houses} houses, {launchesPerMin:0}/min, ring {usable}/{capacity}{(Near ? " NEAR" : "")}, thin {thin:0.00}/{thinFar:0.00}/{farShare:0.00} (≤0.5/≤1.5 km/sprites), {townN} towns, dropped {dropped}, rumble {Rumble:0.00}\n");
        }
    }
}
