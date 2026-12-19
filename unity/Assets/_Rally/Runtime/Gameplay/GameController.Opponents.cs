using System;
using System.Collections.Generic;
using System.Globalization;
using Rally.Core;
using Rally.Geo;
using Rally.Opponents;
using Rally.Track;
using Rally.Vehicle;
using Unity.Mathematics;
using UnityEngine;

namespace Rally.Gameplay
{
    /// <summary>
    /// AI opponents, phase P0 (tasks/plan_20261218_ai_opponents.md §9): one AI car follows the stage line ahead of the player and
    /// its cost is measured. Debug only, off unless the link says <c>&amp;opp=1</c>. The car is <see cref="OpponentCar"/> (Rally.Opponents):
    /// CarSim physics within 300 m of the player on loaded ground, the kinematic model beyond 400 m or where the ground is not loaded.
    /// Its view is a garage prefab of another kind than the player's, with its own paint and a start number on the doors and roof,
    /// drawn from the AI car's state by <see cref="CarController.Pose"/>; the prefab's CarController, audio, effects and damage visuals
    /// are removed (an editor tool looking for "the" CarController finds the player's) and its colliders are off (contact is P1).
    /// Updated after the player's car with the same frame step (≤ 50 ms, none while paused), before the friends' car contact, inside
    /// FrameProbe "opp" (".opp.sim", ".opp.view"); with <c>?probe</c> the average and p95 per frame are logged every 10 s ("opp:").
    /// </summary>
    public sealed partial class GameController
    {
        /// <summary>Most AI cars P0 allows (one, for the cost gate).</summary>
        public const int MaxOpponentsP0 = 1;
        /// <summary>The AI car starts this far ahead of the player on the stage line (m): two grid gaps, the player's start is unchanged.</summary>
        const float OpponentStartAhead = 2f * Rally.Net.StartGrid.Gap;
        /// <summary>Not drawn beyond this (m).</summary>
        const float OpponentDrawMetres = 600f;
        /// <summary>The first AI car's paint (one fixed colour per character comes with the roster in P1) and its start number.</summary>
        static readonly Color OpponentPaint = new Color(0.05f, 0.33f, 0.75f);
        const int OpponentNumber = 1;

        OpponentCar opp;
        GameObject oppView;
        Transform[] oppPivots, oppSpins;
        int oppPlacedResets = -1;
        readonly List<float> oppMs = new List<float>(1024);
        float oppNextLog;

        /// <summary>The link's <c>&amp;opp=N</c>: AI cars wanted, 0 without it, at most <see cref="MaxOpponentsP0"/>. Pure, for tests.</summary>
        public static int OpponentsFromQuery(string query)
        {
            foreach (var part in (query ?? "").TrimStart('?').Split('&'))
                if (part.StartsWith("opp=", StringComparison.Ordinal) && int.TryParse(part.Substring(4), NumberStyles.Integer, CultureInfo.InvariantCulture, out int n))
                    return math.clamp(n, 0, MaxOpponentsP0);
            return 0;
        }

        int OpponentsWanted()
        {
            string query = BrowserDom.UrlParams();
#if UNITY_EDITOR
            if (string.IsNullOrEmpty(query)) query = EditorQuery;   // editor / batch runs (PreviewShots -previewQuery), as Boot
#endif
            return OpponentsFromQuery(query);
        }

        /// <summary>The AI car (surveys, tests); null when off.</summary>
        public OpponentCar Opponent => opp;

        void UpdateOpponents(float dt)
        {
            if (stage == null || car == null || world == null) { DisposeOpponents(); return; }
            if (opp == null)
            {
                if (oppPlacedResets == -2 || OpponentsWanted() == 0) { oppPlacedResets = -2; return; }   // asked once per stage
                CreateOpponent();
                if (opp == null) return;
            }
            long t0 = FrameProbe.Start(), w0 = System.Diagnostics.Stopwatch.GetTimestamp();
            opp.Path.SetRoute(stage);   // the endless stage grows into a new StageRoute with the same start
            opp.Path.Tyres = tyres; opp.Path.Winter = winter;   // the player's tyres and the winter road where the player is (fair, same season)
            ref var me = ref car.State;
            bool racing = flow.Phase == Phase.Racing;
            if (oppPlacedResets == -1 || (!racing && oppPlacedResets != me.Resets))
            {
                // A new start (stage loaded, RESTART, a resumed drive): ahead of the player on the line.
                oppPlacedResets = me.Resets;
                float s0 = math.min(route.Nearest(me.Pos.xz, 120f).S + OpponentStartAhead, stage.Length);
                opp.Place(s0, world, true);
                RallyLog.Info(FormattableString.Invariant($"opp: placed at {s0:0} m of {stage.Length / 1000f:0.0} km ({(opp.Physics ? "physics" : "kinematic")})"));
            }
            float dist = math.distance(opp.State.Pos.xz, me.Pos.xz);
            bool loaded = world.IsLoaded(opp.State.Pos.xz);
            bool seen = false;
            if (MainCamera != null)
            {
                var v = MainCamera.WorldToViewportPoint((Vector3)opp.State.Pos);
                seen = v.z > 0f && v.z < OpponentDrawMetres && v.x > -0.1f && v.x < 1.1f && v.y > -0.1f && v.y < 1.1f;
            }
            if (Time.timeScale > 0f)   // the help screen pauses the game: no step (CarSim must not see dt 0)
                opp.Step(math.min(0.05f, math.max(1e-4f, dt)), world, stage, OpponentCar.WantPhysics(opp.Physics, dist, loaded, seen), !racing);   // the player's car's step (CarController)
            FrameProbe.Stop(".opp.sim", t0);
            long tv = FrameProbe.Start();
            bool show = dist < OpponentDrawMetres;
            if (oppView.activeSelf != show) oppView.SetActive(show);
            if (show) CarController.Pose(oppView.transform, oppPivots, oppSpins, opp.Spec, opp.State);
            FrameProbe.Stop(".opp.view", tv);
            FrameProbe.Stop("opp", t0);
            if (FrameProbe.Enabled) LogOpponentCost((float)((System.Diagnostics.Stopwatch.GetTimestamp() - w0) * 1000.0 / System.Diagnostics.Stopwatch.Frequency));
        }

        /// <summary>?probe: the AI car's cost per frame (sim + view), average and p95 over the last 10 s, with its model and counters.</summary>
        void LogOpponentCost(float ms)
        {
            oppMs.Add(ms);
            if (Time.unscaledTime < oppNextLog) return;
            oppNextLog = Time.unscaledTime + 10f;
            if (oppMs.Count == 0) return;
            oppMs.Sort();
            double sum = 0; foreach (var m in oppMs) sum += m;
            float p95 = oppMs[Math.Min(oppMs.Count - 1, (int)Math.Ceiling(0.95 * oppMs.Count) - 1)];
            RallyLog.Info(FormattableString.Invariant(
                $"opp: avg {sum / oppMs.Count:0.000} ms p95 {p95:0.000} ms max {oppMs[oppMs.Count - 1]:0.00} ms over {oppMs.Count} frames, {(opp.Physics ? "physics" : "kinematic")}, ")
                + FormattableString.Invariant($"{opp.S:0} m {opp.Speed * 3.6f:0} km/h, sectors {opp.Path.Sectors}, off-road {opp.OffroadMetres:0} m, stuck {opp.StuckSeconds:0} s, handovers {opp.Handovers}"));
            oppMs.Clear();
        }

        void CreateOpponent()
        {
            var kinds = ChooserKinds();
            int pick = (Math.Max(0, carIndex) + 1) % Chooser.Length;   // another car than the player's
            var prefab = Chooser[pick];
            if (prefab == null) return;
            opp = new OpponentCar(kinds[pick], stage, 0x0991u);
            // The corridor from the drawn road where the graph knows it (NVDB width), the surface from the drawn road; the stage's
            // own (2.25 m half, gravel: the safe side) where they are not loaded yet.
            opp.Path.HalfAt = xz => roads != null && roads.NearestCarRoad(FloatingOrigin.ToUtm(xz), 4, Rally.World.RoadLayer.Any, out var hit) ? hit.Half : 0f;
            opp.Path.SurfaceAt = world.SurfaceAt;
            oppView = OpponentView(prefab, OpponentPaint, OpponentNumber, out oppPivots, out oppSpins);
            oppPlacedResets = -1;
            FloatingOrigin.Rebased += OnOpponentRebased;
            RallyLog.Info($"opp: one AI car ({Garage.Info(kinds[pick]).Id}, number {OpponentNumber}) on the stage, &opp=1 (P0, debug)");
        }

        void OnOpponentRebased(double2 delta) => opp?.Shift((float2)delta);

        void DisposeOpponents()
        {
            oppPlacedResets = -1;   // the next stage reads the link again
            if (opp == null && oppView == null) return;
            FloatingOrigin.Rebased -= OnOpponentRebased;
            if (oppView != null)
            {
                foreach (var r in oppView.GetComponentsInChildren<MeshRenderer>(true))   // the start numbers' own mesh and materials
                    if (r.name.StartsWith("number ", StringComparison.Ordinal)) { foreach (var m in r.sharedMaterials) Destroy(m); Destroy(r.GetComponent<MeshFilter>().sharedMesh); }
                Destroy(oppView);
            }
            opp = null; oppView = null; oppMs.Clear();
        }

        /// <summary>
        /// A garage prefab as a drawn-only car: instantiated under an inactive holder so nothing wakes before it is stripped of its
        /// audio, effects, exhaust, mud, damage visuals and CarController (their Awake would build sounds, particles and a damage mask),
        /// its colliders off; the body painted (a property block on the untextured paint materials, or on all of the body's when every
        /// one is textured) and a start number on both doors and the roof. The wheel transforms come back for the pose.
        /// </summary>
        static GameObject OpponentView(GameObject prefab, Color paint, int number, out Transform[] pivots, out Transform[] spins)
        {
            var holder = new GameObject("opponent holder");
            holder.SetActive(false);
            var go = Instantiate(prefab, holder.transform);
            go.name = $"opponent {number}";
            Renderer body = go.TryGetComponent<CarDamageVisual>(out var dv) ? dv.Body : null;
            foreach (var c in go.GetComponentsInChildren<CarAudio>(true)) DestroyImmediate(c);
            foreach (var c in go.GetComponentsInChildren<CarEffects>(true)) DestroyImmediate(c);
            foreach (var c in go.GetComponentsInChildren<CarExhaust>(true)) DestroyImmediate(c);
            foreach (var c in go.GetComponentsInChildren<CarMud>(true)) DestroyImmediate(c);
            foreach (var c in go.GetComponentsInChildren<CarDamageVisual>(true)) DestroyImmediate(c);
            foreach (var c in go.GetComponentsInChildren<AudioSource>(true)) DestroyImmediate(c);
            foreach (var ps in go.GetComponentsInChildren<ParticleSystem>(true)) { var em = ps.emission; em.enabled = false; }
            foreach (var col in go.GetComponentsInChildren<Collider>(true)) col.enabled = false;
            var ctl = go.GetComponent<CarController>();
            pivots = ctl.WheelPivots; spins = ctl.WheelSpins;
            DestroyImmediate(ctl);   // draws only: no Update, no rebase hook (the opponent shifts its own state)
            if (body != null)
            {
                Paint(body, paint);
                StartNumbers(go.transform, body, number);
            }
            go.transform.SetParent(null, false);
            Destroy(holder);
            go.SetActive(true);
            return go;
        }

        static readonly int BaseColorId = Shader.PropertyToID("_BaseColor"), BaseMapId = Shader.PropertyToID("_BaseMap");

        static void Paint(Renderer body, Color paint)
        {
            var mats = body.sharedMaterials;
            bool anyPlain = false;
            foreach (var m in mats) anyPlain |= m != null && m.HasProperty(BaseColorId) && (!m.HasProperty(BaseMapId) || m.GetTexture(BaseMapId) == null);
            var mpb = new MaterialPropertyBlock();
            for (int i = 0; i < mats.Length; i++)
            {
                var m = mats[i];
                if (m == null || !m.HasProperty(BaseColorId) || m.name.ToLowerInvariant().Contains("glass")) continue;
                if (anyPlain && m.HasProperty(BaseMapId) && m.GetTexture(BaseMapId) != null) continue;
                mpb.Clear();
                mpb.SetColor(BaseColorId, paint);
                body.SetPropertyBlock(mpb, i);
            }
        }

        /// <summary>
        /// The start number: a white disc with black seven-segment digits, on each door (facing out, at the body's side where the doors
        /// are) and on the roof (facing up), placed on the body mesh's own surface (its outermost vertices there), 1 cm proud of it.
        /// </summary>
        static void StartNumbers(Transform car, Renderer body, int number)
        {
            if (!body.TryGetComponent<MeshFilter>(out var mf) || mf.sharedMesh == null || !mf.sharedMesh.isReadable) return;
            var verts = mf.sharedMesh.vertices;   // car space: the body mesh is baked in the root's frame (CarGarageBuilder.BakeBody)
            var b = mf.sharedMesh.bounds;
            float midZ = b.center.z, low = b.min.y + b.size.y * 0.35f, high = b.min.y + b.size.y * 0.6f;
            float sideR = float.MinValue, sideL = float.MaxValue, roof = float.MinValue;
            foreach (var v in verts)
            {
                if (math.abs(v.z - midZ) < 0.3f && v.y > low && v.y < high) { sideR = math.max(sideR, v.x); sideL = math.min(sideL, v.x); }
                if (math.abs(v.z - midZ) < 0.4f && math.abs(v.x) < 0.3f) roof = math.max(roof, v.y);
            }
            var src = body.sharedMaterials.Length > 0 ? body.sharedMaterials[0] : null;
            if (src == null) return;
            var white = new Material(src) { name = "start number white" };
            var black = new Material(src) { name = "start number black" };
            foreach (var m in new[] { white, black }) if (m.HasProperty(BaseMapId)) m.SetTexture(BaseMapId, null);
            white.SetColor(BaseColorId, new Color(0.95f, 0.95f, 0.95f));
            black.SetColor(BaseColorId, new Color(0.03f, 0.03f, 0.03f));
            var mesh = NumberMesh(number, 0.24f);
            float y = (low + high) * 0.5f;
            void Plate(string name, Vector3 pos, Quaternion rot)
            {
                var t = new GameObject(name).transform;
                t.SetParent(car, false);
                t.localPosition = pos; t.localRotation = rot;
                t.gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
                var r = t.gameObject.AddComponent<MeshRenderer>();
                r.sharedMaterials = new[] { white, black };
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            // The plate's face is its local −z (a quad seen from the front by a camera looking along +z).
            if (sideR > float.MinValue) Plate("number right", new Vector3(sideR + 0.01f, y, midZ), Quaternion.LookRotation(Vector3.left));
            if (sideL < float.MaxValue) Plate("number left", new Vector3(sideL - 0.01f, y, midZ), Quaternion.LookRotation(Vector3.right));
            if (roof > float.MinValue) Plate("number roof", new Vector3(0f, roof + 0.01f, midZ), Quaternion.LookRotation(Vector3.down, Vector3.forward));
        }

        /// <summary>A disc of <paramref name="radius"/> (sub-mesh 0) with the number in seven-segment digits (sub-mesh 1), facing −z.</summary>
        static Mesh NumberMesh(int number, float radius)
        {
            var v = new List<Vector3>(); var disc = new List<int>(); var digits = new List<int>();
            const int seg = 24;
            v.Add(Vector3.zero);
            for (int k = 0; k <= seg; k++) { float a = k * 2f * math.PI / seg; v.Add(new Vector3(math.cos(a) * radius, math.sin(a) * radius, 0f)); }
            for (int k = 1; k <= seg; k++) { disc.Add(0); disc.Add(k + 1); disc.Add(k); }   // clockwise seen from −z (Unity's front face)
            string text = math.clamp(number, 0, 99).ToString(CultureInfo.InvariantCulture);
            float h = radius * 1.1f, w = h * 0.5f, t = h * 0.14f, gap = w * 0.35f;
            float total = text.Length * w + (text.Length - 1) * gap, x0 = -total * 0.5f;
            // Segments a..g as (x, y, width, height) in a w × h box from its lower-left corner.
            var boxes = new (float x, float y, float sw, float sh)[]
            {
                (0, h - t, w, t), (w - t, h * 0.5f, t, h * 0.5f), (w - t, 0, t, h * 0.5f), (0, 0, w, t), (0, 0, t, h * 0.5f), (0, h * 0.5f, t, h * 0.5f), (0, (h - t) * 0.5f, w, t),
            };
            // Which segments light per digit (bits a..g).
            int[] lit = { 0x3F, 0x06, 0x5B, 0x4F, 0x66, 0x6D, 0x7D, 0x07, 0x7F, 0x6F };
            for (int d = 0; d < text.Length; d++)
            {
                int mask = lit[text[d] - '0'];
                float dx = x0 + d * (w + gap);
                for (int sgm = 0; sgm < 7; sgm++)
                {
                    if ((mask & (1 << sgm)) == 0) continue;
                    var bx = boxes[sgm];
                    int i0 = v.Count;
                    float ax = dx + bx.x, ay = bx.y - h * 0.5f, z = -0.002f;
                    v.Add(new Vector3(ax, ay, z)); v.Add(new Vector3(ax, ay + bx.sh, z)); v.Add(new Vector3(ax + bx.sw, ay + bx.sh, z)); v.Add(new Vector3(ax + bx.sw, ay, z));
                    digits.Add(i0); digits.Add(i0 + 1); digits.Add(i0 + 2); digits.Add(i0); digits.Add(i0 + 2); digits.Add(i0 + 3);
                }
            }
            var mesh = new Mesh { name = "start number" };
            mesh.SetVertices(v);
            mesh.subMeshCount = 2;
            mesh.SetTriangles(disc, 0);
            mesh.SetTriangles(digits, 1);
            var n = new Vector3[v.Count];
            for (int i = 0; i < n.Length; i++) n[i] = Vector3.back;
            mesh.normals = n;
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
