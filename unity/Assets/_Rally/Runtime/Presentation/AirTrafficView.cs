using System;
using System.Text;
using Rally.Core;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;

namespace Rally.Presentation
{
    /// <summary>
    /// Planes in the sky (tasks/plan_20261214_planes.md): the nearest few generated flights (<see cref="AirTraffic"/>, at most
    /// <see cref="AirTraffic.MaxDrawn"/> within 90 km) as tiny low-poly airliners, their contrails (<see cref="ContrailRule"/>:
    /// cold air at cruise, an open sky, short or long by the moisture aloft, drifting with the wind) and their navigation
    /// lights at night; near one of the big airports (<see cref="AirportTraffic"/>, tasks/plan_20261221_airport_traffic.md) up
    /// to three take-offs and landings of the generated flights on the active runway, low ones drawn at their true depth with
    /// landing lights. Everything is one dynamic mesh with one material (Resources/Planes/Planes.shader), rebuilt in place each
    /// frame from the scene's clock (<see cref="SkyAndTime.Utc"/>): ≤ 6 × (70 body + 48 trail + 24 light) vertices, no
    /// allocation. The vertices hold true world positions (planes 2–12 km up, up to ~100 km away); the shader projects each to
    /// the far plane along its direction like the stars, so terrain and everything opaque hide them, and hides them behind the
    /// sky's clouds (SkyClouds.hlsl). <see cref="Mode"/> comes from the link's <c>&amp;planes=</c> (GameController).
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class AirTrafficView : MonoBehaviour
    {
        [Tooltip("Link &planes=0|1|live: none, generated, live (no usable live source: generated)")] public PlanesMode Mode = PlanesMode.Generated;
        /// <summary>The drawn ground (m above sea level) at a UTM point, NaN where unknown; <c>curved</c>: drawn lowered by the earth's
        /// curve (the far terrain) rather than flat (the near tiles).</summary>
        public delegate float GroundAt(Utm33 p, out bool curved);
        /// <summary>GameController: the near tiles, else the far terrain.</summary>
        public GroundAt Ground;

        const int Max = AirTraffic.MaxDrawn + AirportTraffic.MaxMovements, TrailPts = 24, TrailV = TrailPts * 2, Lights = 8, LightV = Lights * 4;
        /// <summary>A take-off or landing lower than this over the field and inside the far plane is drawn at its true depth (hills, houses hide it).</summary>
        const float NearAltM = 2000f;
        /// <summary>Wheels to the fuselage's centre line (m, a narrow-body; scaled with the plane).</summary>
        const float GearM = 3.2f;
        /// <summary>Trails never thinner on screen than this (px); thinner ones keep their light by a lower alpha.</summary>
        const float MinTrailPx = 1.2f;

        static Vector3[] tplPos, tplNrm;
        static Color[] tplCol;   // a = 1: the fuselage white, 0: the livery colour
        static int[] tplIdx;
        static readonly Vector3[] LightAt =
        {
            new Vector3(-16.8f, 0.3f, -7f), new Vector3(16.8f, 0.3f, -7f),     // port red, starboard green
            new Vector3(-16.8f, 0.3f, -7.3f), new Vector3(16.8f, 0.3f, -7.3f), // wing-tip strobes
            new Vector3(0f, 2.4f, 1f), new Vector3(0f, 1.6f, -18.6f),         // red beacon on top, white tail light
            new Vector3(-3.2f, -1.0f, 4.5f), new Vector3(3.2f, -1.0f, 4.5f),   // landing lights at the wing roots
        };
        static readonly Color[] Liveries =
        {
            new Color(0.08f, 0.14f, 0.40f), new Color(0.62f, 0.06f, 0.08f), new Color(0.05f, 0.38f, 0.40f), new Color(0.55f, 0.56f, 0.58f),
            new Color(0.10f, 0.32f, 0.12f), new Color(0.80f, 0.42f, 0.05f), new Color(0.30f, 0.10f, 0.35f), new Color(0.85f, 0.85f, 0.87f),
        };

        int bodyV, perPlane;
        SkyAndTime sky;
        Mesh mesh;
        Material mat;
        GameObject go;
        Vector3[] pos, nrm, uv1;
        Color[] col;
        Vector4[] uv0;
        readonly Flight[] flights = new Flight[AirTraffic.MaxDrawn];
        readonly Movement[] source = new Movement[96], moves = new Movement[AirportTraffic.MaxMovements];
        int moveCount, nearAp = -1, flowArr, flowDep;
        uint drawnAt;
        readonly Vector3[] trail = new Vector3[TrailPts];
        readonly float[] trailAlpha = new float[TrailPts], trailHalf = new float[TrailPts];
        int count;
        float nextSearch;
        bool failed;

        // The last frame, for the debug window.
        int drawn, trails, lowDrawn;
        PlanesMode shownMode;

        void OnDisable() => Teardown();

        void Teardown()
        {
            if (go != null) Destroy(go);
            if (mesh != null) Destroy(mesh);
            if (mat != null) Destroy(mat);
            go = null; mesh = null; mat = null; count = 0; moveCount = 0; nextSearch = 0f;
        }

        bool Ensure()
        {
            if (mesh != null) return true;
            if (failed) return false;
            var shader = Resources.Load<Shader>("Planes/Planes");
            if (shader == null || !shader.isSupported) { failed = true; RallyLog.Warn("planes: shader missing or unsupported; no planes"); return false; }
            BuildTemplate();
            bodyV = tplPos.Length;
            perPlane = bodyV + TrailV + LightV;
            int nv = perPlane * Max;
            pos = new Vector3[nv]; nrm = new Vector3[nv]; uv1 = new Vector3[nv]; col = new Color[nv]; uv0 = new Vector4[nv];
            for (int i = 0; i < nv; i++) col[i] = new Color(0, 0, 0, -1f);   // hidden until filled
            // Indices: every trail first (behind), then the bodies, then the lights (over both). Trails and lights have both
            // windings (seen from either side); the body is culled by its own faces.
            int trailI = (TrailPts - 1) * 12, lightI = Lights * 12;
            var idx = new int[Max * (trailI + tplIdx.Length + lightI)];
            int k = 0;
            for (int p = 0; p < Max; p++)
            {
                int b = p * perPlane + bodyV;
                for (int j = 0; j < TrailPts - 1; j++)
                {
                    int v = b + j * 2;
                    idx[k++] = v; idx[k++] = v + 2; idx[k++] = v + 1;
                    idx[k++] = v + 1; idx[k++] = v + 2; idx[k++] = v + 3;
                    idx[k++] = v; idx[k++] = v + 1; idx[k++] = v + 2;
                    idx[k++] = v + 1; idx[k++] = v + 3; idx[k++] = v + 2;
                }
            }
            for (int p = 0; p < Max; p++)
                foreach (int t in tplIdx) idx[k++] = p * perPlane + t;
            for (int p = 0; p < Max; p++)
            {
                int b = p * perPlane + bodyV + TrailV;
                for (int l = 0; l < Lights; l++)
                {
                    int v = b + l * 4;
                    idx[k++] = v; idx[k++] = v + 1; idx[k++] = v + 2; idx[k++] = v; idx[k++] = v + 2; idx[k++] = v + 3;
                    idx[k++] = v; idx[k++] = v + 2; idx[k++] = v + 1; idx[k++] = v; idx[k++] = v + 3; idx[k++] = v + 2;
                }
            }
            mesh = new Mesh { name = "Planes", indexFormat = IndexFormat.UInt16 };
            mesh.MarkDynamic();
            mesh.SetVertices(pos); mesh.SetNormals(nrm); mesh.SetColors(col); mesh.SetUVs(0, uv0); mesh.SetUVs(1, uv1);
            mesh.SetTriangles(idx, 0, false);
            mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 1e7f);   // drawn at the far plane wherever the camera is
            mat = new Material(shader) { name = "Planes" };
            var skyMat = RenderSettings.skybox;
            if (skyMat != null && skyMat.HasProperty("_CloudScale")) mat.SetFloat("_CloudScale", skyMat.GetFloat("_CloudScale"));
            go = new GameObject("Planes") { hideFlags = HideFlags.DontSave };
            go.transform.SetParent(transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            r.lightProbeUsage = LightProbeUsage.Off;
            r.reflectionProbeUsage = ReflectionProbeUsage.Off;
            return true;
        }

        void LateUpdate()
        {
            var cam = Camera.main;
            if (sky == null) sky = GetComponent<SkyAndTime>();
            if (Mode == PlanesMode.Off || sky == null || cam == null)
            {
                if (go != null) go.SetActive(false);
                drawn = 0; trails = 0; shownMode = Mode;
                return;
            }
            if (!Ensure()) return;
            if (!go.activeSelf) go.SetActive(true);
            shownMode = Mode;
            double t = AirTraffic.Seconds(sky.Utc);
            Vector3 eye = cam.transform.position;
            var eyeUtm = FloatingOrigin.ToUtm(new float3(eye.x, eye.y, eye.z));
            var w = sky.Weather;
            if (Time.unscaledTime >= nextSearch)
            {
                SearchAirport(t, eyeUtm, w);
                count = AirTraffic.Airborne(t, eyeUtm, AirTraffic.RadiusM, flights, drawnAt);
                nextSearch = Time.unscaledTime + 1f;
            }
            bool skyOk = ContrailRule.SkyAllows(w);
            float longChance = ContrailRule.LongChance(w);
            var wind = ContrailRule.WindAloft(w);
            float pxAngle = 2f * Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad) / Mathf.Max(cam.pixelHeight, 1);
            drawn = 0; trails = 0;
            float clock = (float)(t % 3600.0), nearReach = 0.9f * cam.farClipPlane;
            for (int p = 0; p < AirTraffic.MaxDrawn; p++)
            {
                int b = p * perPlane;
                if (p >= count || !AirTraffic.Pose(flights[p], t, out var at, out float alt, out float de, out float dn)) { Hide(b); continue; }
                drawn++;
                var c = World(at, alt, eyeUtm, eye);
                var fwd = new Vector3(de, 0f, dn);
                var right = new Vector3(dn, 0f, -de);
                FillBody(b, c, fwd, Vector3.up, right, flights[p].Seed, 1f, 0f);
                if (skyOk && FillTrail(b + bodyV, flights[p], t, eyeUtm, eye, wind, longChance, w.TempC, pxAngle)) trails++;
                else HideRange(b + bodyV, TrailV);
                FillLights(b + bodyV + TrailV, c, fwd, Vector3.up, right, flights[p].Seed, clock, eye, 0f, 0f);
            }
            lowDrawn = 0;
            for (int j = 0; j < AirportTraffic.MaxMovements; j++)
            {
                int b = (AirTraffic.MaxDrawn + j) * perPlane;
                var m = j < moveCount ? moves[j] : default;
                int flow = m.Kind == MoveKind.Arrival ? flowArr : flowDep;
                if (j >= moveCount || !AirportTraffic.Pose(m, flow, t, out var at, out float alt, out float de, out float dn, out float pitch, out bool ground)) { Hide(b); continue; }
                if (ground && Ground != null)
                {
                    float g = Ground(at, out bool curved);
                    if (!float.IsNaN(g))
                    {
                        alt = g;
                        double ge = at.E - eyeUtm.E, gn = at.N - eyeUtm.N;
                        if (!curved) alt += (float)((ge * ge + gn * gn) / (2 * AirTraffic.EarthR));   // World() lowers it again: flat near ground stays flat
                    }
                }
                alt += GearM * m.Scale;
                drawn++; lowDrawn++;
                var c = World(at, alt, eyeUtm, eye);
                float pr = pitch * Mathf.Deg2Rad;
                var flat = new Vector3(de, 0f, dn);
                var fwd = flat * Mathf.Cos(pr) + Vector3.up * Mathf.Sin(pr);
                var up = Vector3.up * Mathf.Cos(pr) - flat * Mathf.Sin(pr);
                var right = new Vector3(dn, 0f, -de);
                float near = alt - AirportTraffic.FieldElevM(m.Airport) < NearAltM && (c - eye).magnitude < nearReach ? 1f : 0f;
                FillBody(b, c, fwd, up, right, m.Seed, m.Scale, near);
                HideRange(b + bodyV, TrailV);   // low and warm: no contrail
                // Landing lights: on below ~3 km over the field, bright along the beam (towards the viewer), a point by day too.
                var toEye = (eye - c).normalized;
                float beam = Mathf.Pow(Mathf.Max(0f, Vector3.Dot(fwd, toEye)), 6f);
                float landing = alt - AirportTraffic.FieldElevM(m.Airport) < 3000f ? 0.6f + 30f * beam : 0f;
                FillLights(b + bodyV + TrailV, c, fwd, up, right, m.Seed, clock, eye, landing, near);
            }
            const MeshUpdateFlags keep = MeshUpdateFlags.DontRecalculateBounds | MeshUpdateFlags.DontValidateIndices;
            int n = pos.Length;
            mesh.SetVertices(pos, 0, n, keep);
            mesh.SetNormals(nrm, 0, n, keep);
            mesh.SetColors(col, 0, n, keep);
            mesh.SetUVs(0, uv0, 0, n, keep);
            mesh.SetUVs(1, uv1, 0, n, keep);
        }

        /// <summary>The planes heard at <paramref name="ear"/> (world), each from where it was when its sound left it (<see cref="AirSound"/>).</summary>
        public void Gather(float3 ear, System.Collections.Generic.List<OutsideVoice> into)
        {
            if (mesh == null || sky == null || go == null || !go.activeSelf) return;
            double t = AirTraffic.Seconds(sky.Utc);
            var eyeUtm = FloatingOrigin.ToUtm(ear); Vector3 eye = ear;
            for (int p = 0; p < count + moveCount; p++)
            {
                bool high = p < count; int j = p - count;
                bool At(double when, out float3 w)
                {
                    Utm33 at; float alt; w = default;
                    if (high) { if (!AirTraffic.Pose(flights[p], when, out at, out alt, out _, out _)) return false; }
                    else if (!AirportTraffic.Pose(moves[j], moves[j].Kind == MoveKind.Arrival ? flowArr : flowDep, when, out at, out alt, out _, out _, out _, out _)) return false;
                    w = World(at, alt, eyeUtm, eye); return true;
                }
                if (!At(t, out var now) || math.distance(now, ear) > AirSound.Reach + 4000f) continue;
                double left = t - AirSound.Delay(math.distance(now, ear));
                if (!At(left, out var w)) continue;
                left = t - AirSound.Delay(math.distance(w, ear));   // once more: the plane was nearer or farther then
                if (!At(left, out w) || !At(left - 0.5, out var before)) continue;
                float d = math.distance(w, ear);
                float level = AirSound.Level(d, high ? 0.6f : moves[j].Kind == MoveKind.Arrival ? 0.5f : 1f);
                if (level <= 0f) continue;
                into.Add(new OutsideVoice { Id = high ? flights[p].Seed : 1UL << 40 | moves[j].Seed, Kind = OutsideKind.Jet, At = w, Level = level, Bright = AirSound.Bright(d), Pitch = AirSound.Pitch((math.distance(before, ear) - d) / 0.5f) });
            }
        }

        /// <summary>A UTM point at a height as a world position, lowered by the earth's curve from the eye (d²/2R).</summary>
        static Vector3 World(Utm33 at, float alt, Utm33 eyeUtm, Vector3 eye)
        {
            double de = at.E - eyeUtm.E, dn = at.N - eyeUtm.N;
            double drop = (de * de + dn * dn) / (2 * AirTraffic.EarthR);
            return new Vector3(eye.x + (float)de, alt - (float)drop, eye.z + (float)dn);
        }

        /// <summary>The airliner at <paramref name="c"/> along its axes, <paramref name="scale"/> × a narrow-body; <paramref name="near"/> 1: drawn at its true depth.</summary>
        void FillBody(int b, Vector3 c, Vector3 fwd, Vector3 up, Vector3 right, uint seed, float scale, float near)
        {
            var livery = Liveries[(int)(AirTraffic.U(seed, 3) * Liveries.Length) % Liveries.Length];
            var white = Color.Lerp(new Color(0.93f, 0.93f, 0.94f), new Color(0.80f, 0.81f, 0.83f), AirTraffic.U(seed, 4));
            for (int i = 0; i < bodyV; i++)
            {
                var v = tplPos[i]; var nn = tplNrm[i];
                pos[b + i] = c + (right * v.x + up * v.y + fwd * v.z) * scale;
                nrm[b + i] = right * nn.x + up * nn.y + fwd * nn.z;
                var tc = tplCol[i];
                var cc = tc.a > 0.5f ? new Color(white.r * tc.r, white.g * tc.g, white.b * tc.b) : livery;
                cc.a = 1f;
                col[b + i] = cc;
                uv0[b + i] = new Vector4(0f, 0f, near, 0f);
                uv1[b + i] = c;
            }
        }

        bool FillTrail(int b, in Flight f, double t, Utm33 eyeUtm, Vector3 eye, Vector2 wind, float longChance, float surfaceC, float pxAngle)
        {
            float life = ContrailRule.LifeS(f.Seed, longChance, out bool longLived);
            bool any = false;
            for (int j = 0; j < TrailPts; j++)
            {
                float u = j / (float)(TrailPts - 1);
                float age = life * Mathf.Pow(u, 1.7f);
                bool flying = AirTraffic.Pose(f, t - age, out var at, out float alt, out _, out _);
                var p = World(at, alt, eyeUtm, eye);
                p.x += wind.x * age; p.z += wind.y * age;
                ContrailRule.Shape(age, life, longLived, out float half, out float a);
                if (!flying || !ContrailRule.Forms(alt, surfaceC)) a = 0f;
                trail[j] = p; trailHalf[j] = half; trailAlpha[j] = a;
                any |= a > 0.002f;
            }
            if (!any) { HideRange(b, TrailV); return false; }
            for (int j = 0; j < TrailPts; j++)
            {
                var p = trail[j];
                var tangent = trail[Mathf.Min(j + 1, TrailPts - 1)] - trail[Mathf.Max(j - 1, 0)];
                var view = p - eye;
                float dist = view.magnitude;
                var side = Vector3.Cross(tangent, view);
                float sl = side.magnitude;
                side = sl > 1e-3f ? side / sl : Vector3.up;
                // Never under ~a pixel wide: a wider band with the same light (alpha × the true width / the drawn one).
                float half = trailHalf[j], min = 0.5f * MinTrailPx * pxAngle * dist;
                float a = trailAlpha[j] * Mathf.Min(1f, half / Mathf.Max(min, 1e-3f));
                half = Mathf.Max(half, min);
                for (int s = 0; s < 2; s++)
                {
                    int v = b + j * 2 + s;
                    float sign = s == 0 ? -1f : 1f;
                    pos[v] = p + side * (half * sign);
                    nrm[v] = Vector3.up;
                    col[v] = new Color(1f, 1f, 1f, a);
                    uv0[v] = new Vector4(1f, sign, 0f, 0f);
                    uv1[v] = p;
                }
            }
            return true;
        }

        /// <summary>Navigation lights: red port, green starboard, white wing-tip strobes (a double flash every 1.2 s), a red
        /// beacon (1 Hz), a white tail light; brightness falls with the square of the distance. Two landing lights at
        /// <paramref name="landing"/> (0: off).</summary>
        void FillLights(int b, Vector3 c, Vector3 fwd, Vector3 up, Vector3 right, uint seed, float clock, Vector3 eye, float landing, float near)
        {
            float d = Vector3.Distance(c, eye);
            float k = Mathf.Clamp(12000f * 12000f / (d * d), 0.5f, 3f);   // never fainter than a bright star: the lights must read
            float phase = AirTraffic.U(seed, 5);
            float strobeT = Mathf.Repeat(clock / 1.2f + phase, 1f);
            float strobe = strobeT < 0.04f || (strobeT >= 0.13f && strobeT < 0.17f) ? 10f : 0f;
            float beacon = Mathf.Repeat(clock / 1.05f + phase * 3.7f, 1f) < 0.12f ? 3f : 0f;
            for (int l = 0; l < Lights; l++)
            {
                var lp = LightAt[l];
                var p = c + right * lp.x + up * lp.y + fwd * lp.z;
                Color lc = l switch
                {
                    0 => new Color(1f, 0.06f, 0.04f) * 1.6f,
                    1 => new Color(0.08f, 1f, 0.25f) * 1.6f,
                    2 or 3 => new Color(1f, 1f, 1f) * strobe,
                    4 => new Color(1f, 0.05f, 0.03f) * beacon,
                    5 => new Color(1f, 0.95f, 0.85f) * 0.8f,
                    _ => new Color(1f, 0.97f, 0.9f) * landing,
                };
                lc *= k;
                lc.a = lc.maxColorComponent > 1e-4f ? 1f : -1f;
                for (int q = 0; q < 4; q++)
                {
                    int v = b + l * 4 + q;
                    pos[v] = p;
                    nrm[v] = new Vector3(q == 0 || q == 3 ? -1f : 1f, q < 2 ? -1f : 1f, 0f);
                    col[v] = lc;
                    uv0[v] = new Vector4(2f, 0f, near, 0f);
                    uv1[v] = c;
                }
            }
        }

        /// <summary>
        /// Once a second: the big airport within <see cref="AirportTraffic.NearM"/> of the camera, its active runways (into the
        /// sky's wind), the generated flights' take-offs and landings under way there and the mask that keeps those flights'
        /// en-route parts from being drawn there twice.
        /// </summary>
        void SearchAirport(double t, Utm33 eye, in WeatherState w)
        {
            moveCount = 0; drawnAt = 0;
            nearAp = AirportTraffic.Nearest(eye, AirportTraffic.NearM);
            if (nearAp < 0) return;
            for (int rw = 0; rw < AirportTraffic.RunwayCount; rw++)
            {
                if (AirportTraffic.RunwayAirport(rw) != nearAp || Ground == null) continue;
                AirportTraffic.RunwayEnds(rw, out var r1, out var r2);
                AirportTraffic.SetGround(rw, Ground(r1, out _), Ground(r2, out _));
            }
            flowArr = AirportTraffic.Flow(nearAp, MoveKind.Arrival, w.WindFromDeg, w.WindMs, t);
            flowDep = AirportTraffic.Flow(nearAp, MoveKind.Departure, w.WindFromDeg, w.WindMs, t);
            int place = AirportTraffic.Place(nearAp);
            int n = AirTraffic.EdgeMovements(place, t, source, 0);
            if (place < 32) drawnAt = 1u << place;
            int cap = Mathf.Min(AirportTraffic.MaxNear(QualityLadder.Current), moves.Length);
            moveCount = AirportTraffic.Active(nearAp, source, n, t, eye, flowArr, flowDep, moves, cap);
        }

        void Hide(int b) => HideRange(b, perPlane);

        void HideRange(int b, int n)
        {
            for (int i = b; i < b + n; i++) col[i].a = -1f;
        }

        /// <summary>The debug window's line: "planes generated: 3 near, 2 drawn with trails · 24 km az 121° el 23° 10.7 km, …".</summary>
        public string Describe()
        {
            if (shownMode == PlanesMode.Off) return "planes off (&planes=0)\n";
            var sb = new StringBuilder();
            sb.Append(shownMode == PlanesMode.Live ? "planes live → generated (no live source usable from a browser)" : "planes generated");
            sb.Append(FormattableString.Invariant($": {drawn} drawn ({lowDrawn} taking off / landing), {trails} with trails"));
            if (nearAp >= 0)
            {
                double tt = sky != null ? AirTraffic.Seconds(sky.Utc) : 0;
                sb.Append(FormattableString.Invariant($" · {AirportTraffic.Iata(nearAp)}, landing {AirportTraffic.Designator(AirportTraffic.RunwayFor(nearAp, MoveKind.Arrival, flowArr), flowArr)}, take-off {AirportTraffic.Designator(AirportTraffic.RunwayFor(nearAp, MoveKind.Departure, flowDep), flowDep)}"));
                for (int i = 0; i < moveCount; i++)
                {
                    var m = moves[i];
                    double tr = AirportTraffic.RunwayTime(m, m.Kind == MoveKind.Arrival ? flowArr : flowDep);
                    sb.Append(FormattableString.Invariant($" · {(m.Kind == MoveKind.Arrival ? "lands" : "lifts off")} {(tr - tt) / 60.0:+0.0;-0.0} min, {m.DistM / 1000f:0.0} km"));
                }
            }
            var cam = Camera.main;
            if (sky != null && cam != null)
            {
                double t = AirTraffic.Seconds(sky.Utc);
                var e = cam.transform.position;
                var eu = FloatingOrigin.ToUtm(new float3(e.x, e.y, e.z));
                for (int i = 0; i < count; i++)
                {
                    if (!AirTraffic.Pose(flights[i], t, out var at, out float alt, out _, out _)) continue;
                    double de = at.E - eu.E, dn = at.N - eu.N;
                    float d = (float)Math.Sqrt(de * de + dn * dn);
                    float az = Mathf.Repeat(Mathf.Atan2((float)de, (float)dn) * Mathf.Rad2Deg, 360f);
                    ContrailRule.LifeS(flights[i].Seed, ContrailRule.LongChance(sky.Weather), out bool lng);
                    sb.Append(FormattableString.Invariant($" · {d / 1000f:0} km az {az:0}° el {AirTraffic.ElevationDeg(d, alt, e.y):0}° {alt / 1000f:0.0} km{(lng ? " long" : "")}"));
                }
            }
            return sb.Append('\n').ToString();
        }

        /// <summary>
        /// A low-poly airliner (~37 m long, 34 m span; metres, +z forward, +x starboard): a six-sided fuselage with nose and tail
        /// cones, swept wings and tailplane and a fin (both faces each), two engines. Colour a = 1: the white/grey fuselage and
        /// wings (rgb a shade), a = 0: the livery (fin, engines). No logos or names.
        /// </summary>
        static void BuildTemplate()
        {
            if (tplPos != null) return;
            var P = new System.Collections.Generic.List<Vector3>();
            var N = new System.Collections.Generic.List<Vector3>();
            var C = new System.Collections.Generic.List<Color>();
            var I = new System.Collections.Generic.List<int>();
            var shade = new Color(1f, 1f, 1f, 1f);
            var grey = new Color(0.82f, 0.83f, 0.85f, 1f);
            var livery = new Color(0f, 0f, 0f, 0f);

            // Wings, tailplane, fin: a quad with both faces (normal n and -n).
            void Plate(Vector3 a, Vector3 bq, Vector3 cq, Vector3 dq, Color colr)
            {
                var n = Vector3.Cross(bq - a, dq - a).normalized;
                for (int face = 0; face < 2; face++)
                {
                    int o = P.Count;
                    var nn = face == 0 ? n : -n;
                    P.Add(a); P.Add(bq); P.Add(cq); P.Add(dq);
                    for (int q = 0; q < 4; q++) { N.Add(nn); C.Add(colr); }
                    if (face == 0) { I.Add(o); I.Add(o + 1); I.Add(o + 2); I.Add(o); I.Add(o + 2); I.Add(o + 3); }
                    else { I.Add(o); I.Add(o + 2); I.Add(o + 1); I.Add(o); I.Add(o + 3); I.Add(o + 2); }
                }
            }
            // A tube of `sides` around the z axis from z0 to z1 (radius r, centre y), open ends; cones close it where asked.
            void Tube(float x, float y, float z0, float z1, float r, int sides, Color colr, float noseZ, float tailZ, float tailY)
            {
                int o = P.Count;
                for (int ring = 0; ring < 2; ring++)
                    for (int s = 0; s < sides; s++)
                    {
                        float a = (s + 0.5f) / sides * Mathf.PI * 2f;
                        var dir = new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0f);
                        P.Add(new Vector3(x, y, ring == 0 ? z0 : z1) + dir * r); N.Add(dir); C.Add(colr);
                    }
                for (int s = 0; s < sides; s++)
                {
                    int a0 = o + s, a1 = o + (s + 1) % sides, b0 = a0 + sides, b1 = a1 + sides;
                    I.Add(a0); I.Add(a1); I.Add(b0); I.Add(a1); I.Add(b1); I.Add(b0);
                }
                if (!float.IsNaN(noseZ))
                {
                    int tip = P.Count; P.Add(new Vector3(x, y - r * 0.2f, noseZ)); N.Add(Vector3.forward); C.Add(colr);
                    for (int s = 0; s < sides; s++) { I.Add(o + sides + s); I.Add(o + sides + (s + 1) % sides); I.Add(tip); }
                }
                if (!float.IsNaN(tailZ))
                {
                    int tip = P.Count; P.Add(new Vector3(x, tailY, tailZ)); N.Add(Vector3.back); C.Add(colr);
                    for (int s = 0; s < sides; s++) { I.Add(o + s); I.Add(tip); I.Add(o + (s + 1) % sides); }
                }
            }
            // Drawn in this order (no depth test among the parts, back faces culled): wings, tailplane, engines, fin, fuselage last.
            Plate(new Vector3(-1.8f, -0.8f, 3.5f), new Vector3(-17f, 0.6f, -5.5f), new Vector3(-17f, 0.6f, -7.5f), new Vector3(-1.8f, -0.8f, -3.5f), grey);
            Plate(new Vector3(1.8f, -0.8f, -3.5f), new Vector3(17f, 0.6f, -7.5f), new Vector3(17f, 0.6f, -5.5f), new Vector3(1.8f, -0.8f, 3.5f), grey);
            Plate(new Vector3(-0.8f, 0.6f, -14f), new Vector3(-6.2f, 1.0f, -17.5f), new Vector3(-6.2f, 1.0f, -18.5f), new Vector3(-0.8f, 0.6f, -17f), grey);
            Plate(new Vector3(0.8f, 0.6f, -17f), new Vector3(6.2f, 1.0f, -18.5f), new Vector3(6.2f, 1.0f, -17.5f), new Vector3(0.8f, 0.6f, -14f), grey);
            Tube(-5.6f, -1.7f, 1.5f, 5.5f, 1.0f, 4, livery, float.NaN, float.NaN, 0f);
            Tube(5.6f, -1.7f, 1.5f, 5.5f, 1.0f, 4, livery, float.NaN, float.NaN, 0f);
            Plate(new Vector3(0f, 1.5f, -12.5f), new Vector3(0f, 11.5f, -17.5f), new Vector3(0f, 11.5f, -19.8f), new Vector3(0f, 1.5f, -18.3f), livery);
            Tube(0f, 0f, -12f, 13f, 2.0f, 6, shade, 18.5f, -19f, 1.0f);
            tplPos = P.ToArray(); tplNrm = N.ToArray(); tplCol = C.ToArray(); tplIdx = I.ToArray();
        }
    }
}
