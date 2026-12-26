using Rally.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace Rally.Presentation
{
    /// <summary>
    /// Falling rain, sleet and snow around the camera (tasks/plan_20261215_precipitation.md) from the weather shown
    /// (<see cref="SkyAndTime.Weather"/>: the forecast's mm/h and symbol, the RAIN / SNOW choices, the link's <c>&amp;precip=</c>),
    /// through <see cref="Precipitation.Look"/>. One static mesh of <see cref="MaxDrops"/> quads drawn in one call with
    /// Resources/Precip/Precip.shader, which wraps every drop into a box around the camera; per frame only a few globals change
    /// (no allocation, no per-drop CPU). Rain: streaks along the drop's speed relative to the camera, slanted by the forecast's
    /// wind; snow: drifting flakes; sleet: both. Phones and slow machines (QUALITY has dropped full resolution) draw 40 % of the
    /// drops. Nothing falls in a tunnel (<see cref="SkyAndTime.Sheltered"/>). The fog and the wet road follow the same weather
    /// elsewhere (SceneLook.FogDensityScale, GameController.RoadsideWinter).
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class PrecipitationView : MonoBehaviour
    {
        public const int MaxDrops = 12000;
        /// <summary>The share of the drops drawn on the low tier (QUALITY without full resolution).</summary>
        public const float LowTierShare = 0.4f;

        static readonly int BoxId = Shader.PropertyToID("_PrecipBox"), MoveId = Shader.PropertyToID("_PrecipMove"), StreakId = Shader.PropertyToID("_PrecipStreak"),
            LookId = Shader.PropertyToID("_PrecipLook"), ColorId = Shader.PropertyToID("_PrecipColor"), FadeId = Shader.PropertyToID("_PrecipFade");

        SkyAndTime sky;
        GameObject go;
        Mesh mesh;
        Material mat;
        bool failed;
        Vector3 move, lastCam, camVel;
        bool haveCam;

        /// <summary>A waterfall's spray at the car, 0 … 1 (GameController.Nature): drops as a shower's while the sky stays as it is.</summary>
        public static float Spray;

        /// <summary>What falls now (the debug window, the log).</summary>
        public PrecipLook Shown { get; private set; }

        void OnDisable()
        {
            if (go != null) Destroy(go);
            if (mesh != null) Destroy(mesh);
            if (mat != null) Destroy(mat);
            go = null; mesh = null; mat = null;
        }

        bool Ensure()
        {
            if (mesh != null) return true;
            if (failed) return false;
            var shader = Resources.Load<Shader>("Precip/Precip");
            if (shader == null || !shader.isSupported) { failed = true; RallyLog.Warn("precipitation: shader missing or unsupported; no rain or snow drawn"); return false; }
            var rng = new System.Random(1215);
            var pos = new Vector3[MaxDrops * 4];
            var uv = new Vector4[MaxDrops * 4];
            var idx = new int[MaxDrops * 6];
            for (int i = 0; i < MaxDrops; i++)
            {
                var seed = new Vector3((float)rng.NextDouble(), (float)rng.NextDouble(), (float)rng.NextDouble());
                float r = (float)rng.NextDouble(), f = (i + 0.5f) / MaxDrops;
                for (int c = 0; c < 4; c++)
                {
                    pos[i * 4 + c] = seed;
                    uv[i * 4 + c] = new Vector4(c == 0 || c == 3 ? -1f : 1f, c < 2 ? 0f : 1f, r, f);
                }
                int v = i * 4, k = i * 6;
                idx[k] = v; idx[k + 1] = v + 1; idx[k + 2] = v + 2; idx[k + 3] = v; idx[k + 4] = v + 2; idx[k + 5] = v + 3;
            }
            mesh = new Mesh { name = "Precipitation", indexFormat = IndexFormat.UInt16 };
            mesh.SetVertices(pos); mesh.SetUVs(0, uv); mesh.SetTriangles(idx, 0, false);
            mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 1e7f);   // placed around the camera in the shader
            mat = new Material(shader) { name = "Precipitation" };
            go = new GameObject("Precipitation") { hideFlags = HideFlags.DontSave };
            go.transform.SetParent(transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r0 = go.AddComponent<MeshRenderer>();
            r0.sharedMaterial = mat;
            r0.shadowCastingMode = ShadowCastingMode.Off;
            r0.receiveShadows = false;
            r0.lightProbeUsage = LightProbeUsage.Off;
            r0.reflectionProbeUsage = ReflectionProbeUsage.Off;
            return true;
        }

        void LateUpdate()
        {
            if (sky == null) sky = GetComponent<SkyAndTime>();
            var cam = Camera.main;
            var look = sky != null ? Precipitation.Look(Precipitation.WithSpray(sky.Weather, Spray)) : default;
            Shown = look;
            bool show = look.Kind != PrecipKind.None && look.Intensity > 0.005f && cam != null && !sky.Sheltered;
            if (!show || !Ensure()) { if (go != null) go.SetActive(false); haveCam = false; return; }
            go.SetActive(true);
            float dt = Mathf.Min(Time.deltaTime, 0.1f);
            // The camera's velocity (smoothed, teleports ignored): rain streaks along the drop's speed relative to the camera.
            var cp = cam.transform.position;
            if (haveCam && dt > 0f)
            {
                var v = (cp - lastCam) / dt;
                camVel = v.sqrMagnitude > 90f * 90f ? camVel : Vector3.Lerp(camVel, v, 1f - Mathf.Exp(-dt / 0.15f));
            }
            lastCam = cp; haveCam = true;
            bool snow = look.Kind == PrecipKind.Snow;
            var box = snow ? new Vector3(22f, 12f, 22f) : new Vector3(26f, 16f, 26f);
            var vel = new Vector3(look.Drift.x, -look.FallMs, look.Drift.y);   // world x east, z north (UTM)
            move += vel * dt;
            move = new Vector3(Mathf.Repeat(move.x, box.x), Mathf.Repeat(move.y, box.y), Mathf.Repeat(move.z, box.z));
            float tier = QualityLadder.IsOn(QualityFeature.FullResolution) ? 1f : LowTierShare;
            float share = Mathf.Pow(look.Intensity, 0.8f) * tier;
            float snowShare = snow ? 1f : look.Kind == PrecipKind.Sleet ? 0.5f : 0f;
            float alpha = snow ? 0.9f : Mathf.Lerp(0.35f, 0.6f, look.Intensity);
            // Lit by the sky: the ambient's average and a little of the sun (rain greyer, snow brighter).
            var amb = (RenderSettings.ambientSkyColor.linear + RenderSettings.ambientEquatorColor.linear) * 0.5f;
            var sun = sky.Sun != null && sky.Sun.enabled ? sky.Sun.color.linear * sky.Sun.intensity * 0.25f : Color.black;
            var col = (amb * (snow ? 1.5f : 1.1f) + sun) * (snow ? 1f : 0.85f);
            Shader.SetGlobalVector(BoxId, box);
            Shader.SetGlobalVector(MoveId, new Vector4(move.x, move.y, move.z, share));
            Shader.SetGlobalVector(StreakId, new Vector4(vel.x - camVel.x, vel.y - camVel.y, vel.z - camVel.z, 0.05f));
            Shader.SetGlobalVector(LookId, new Vector4(snowShare, alpha, Time.time, 0.028f));
            Shader.SetGlobalVector(ColorId, new Vector4(col.r, col.g, col.b, 1f));
            Shader.SetGlobalVector(FadeId, new Vector4(0.9f, 2.2f, box.x * 0.3f, box.x * 0.5f));
        }

        /// <summary>The debug window's line.</summary>
        public string Describe() => Shown.Kind == PrecipKind.None ? "precipitation: none"
            : System.FormattableString.Invariant($"precipitation: {Shown.Kind} intensity {Shown.Intensity:0.00}, fall {Shown.FallMs:0.0} m/s, drift ({Shown.Drift.x:0.0},{Shown.Drift.y:0.0}) m/s{(sky != null && sky.Sheltered ? ", sheltered" : "")}");
    }
}
