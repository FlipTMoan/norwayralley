using UnityEngine;

namespace Rally.Presentation
{
    /// <summary>
    /// The Hillaire atmosphere's lookup tables (tasks/plan_20261212_sky.md; Resources/Atmosphere/AtmosphereLut.shader, maths in
    /// World/Shaders/AtmosphereCommon.hlsl after sebh/UnrealEngineSkyAtmosphere, MIT), owned by <see cref="SkyAndTime"/>:
    /// transmittance and multiple scattering when the haze changes, the sky view and the aerial-perspective atlas every frame,
    /// all by fragment blits into half-float textures (WebGPU and WebGL 2 alike). Writes the globals Rally/Sky and the
    /// aerial-perspective pass read: _AtmoTransmittance, _AtmoMultiScatter, _AtmoSkyView, _AtmoAerial, _AtmoParams, _AtmoParams2.
    /// About 0.05 ms of GPU a frame (20 k sky-view texels × 30 steps, 32 k aerial texels × 12 steps).
    /// </summary>
    public sealed class AtmosphereLuts
    {
        /// <summary>Reach of the aerial-perspective atlas (km): past the far terrain's 64 km clip.</summary>
        public const float AerialReachKm = 80f;
        /// <summary>
        /// The sky's brightness for the sun's illuminance of 1: matched in green to the old Rally/Sky single-scattering sky at a
        /// 45° sun (old / Hillaire ≈ 12–14 at the zenith and 30° up, 10–12 near the horizon; scratchpad prototype), so the
        /// exposure, the clouds and the HUD contrast stay where they were. The new sky is a deeper blue overhead and darker at a
        /// low sun (the old one kept its noon brightness down to 4°).
        /// </summary>
        public const float SkyGain = 12.0f;

        static readonly int TransId = Shader.PropertyToID("_AtmoTransmittance"), MsId = Shader.PropertyToID("_AtmoMultiScatter"),
            SkyId = Shader.PropertyToID("_AtmoSkyView"), ApId = Shader.PropertyToID("_AtmoAerial"),
            ParamsId = Shader.PropertyToID("_AtmoParams"), Params2Id = Shader.PropertyToID("_AtmoParams2");

        readonly Material mat;
        RenderTexture trans, ms, sky, ap;
        float builtHaze = -1f;

        /// <summary>True once the tables exist and were written this session (the shaders fall back to their old look before).</summary>
        public bool Ready { get; private set; }

        public static AtmosphereLuts Create()
        {
            var shader = Resources.Load<Shader>("Atmosphere/AtmosphereLut");
            if (shader == null || !shader.isSupported)
            {
                Rally.Core.RallyLog.Warn("atmosphere: LUT shader missing or unsupported; the old sky and fog stay");
                return null;
            }
            if (!SystemInfo.SupportsRenderTextureFormat(RenderTextureFormat.ARGBHalf))
            {
                Rally.Core.RallyLog.Warn("atmosphere: no half-float render targets; the old sky and fog stay");
                return null;
            }
            return new AtmosphereLuts(shader);
        }

        AtmosphereLuts(Shader shader)
        {
            mat = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
            trans = Make(256, 64, "AtmoTransmittance");
            ms = Make(32, 32, "AtmoMultiScatter");
            sky = Make(192, 108, "AtmoSkyView");
            ap = Make(32 * 32, 32, "AtmoAerial");
        }

        static RenderTexture Make(int w, int h, string name)
        {
            var rt = new RenderTexture(w, h, 0, RenderTextureFormat.ARGBHalf, RenderTextureReadWrite.Linear)
            {
                name = name, filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp, useMipMap = false, autoGenerateMips = false,
                hideFlags = HideFlags.HideAndDontSave,
            };
            rt.Create();
            return rt;
        }

        /// <summary>
        /// Writes the tables for the camera's height above sea level (m), the direction to the sun (world, unit), the haze
        /// (Core/AirLook.Haze) and the sun's illuminance (the sky's light before the gain); sets the globals.
        /// </summary>
        public void Render(float cameraHeightM, Vector3 toSun, float haze, float illuminance)
        {
            if (mat == null) return;
            if (trans == null || !trans.IsCreated()) { Ready = false; builtHaze = -1f; Recreate(); }
            float sunAz = Mathf.Atan2(toSun.x, toSun.z);
            Shader.SetGlobalVector(ParamsId, new Vector4(Mathf.Max(cameraHeightM, 5f) * 0.001f, haze, illuminance * SkyGain, Ready ? 1f : 0f));
            Shader.SetGlobalVector(Params2Id, new Vector4(AerialReachKm, sunAz, Mathf.Clamp(toSun.y, -1f, 1f), 0f));
            Shader.SetGlobalTexture(TransId, trans);
            Shader.SetGlobalTexture(MsId, ms);
            if (Mathf.Abs(haze - builtHaze) > 0.02f)
            {
                builtHaze = haze;
                Graphics.Blit(null, trans, mat, 0);
                Graphics.Blit(null, ms, mat, 1);
            }
            Graphics.Blit(null, sky, mat, 2);
            Graphics.Blit(null, ap, mat, 3);
            Shader.SetGlobalTexture(SkyId, sky);
            Shader.SetGlobalTexture(ApId, ap);
            if (!Ready)
            {
                Ready = true;
                Shader.SetGlobalVector(ParamsId, new Vector4(Mathf.Max(cameraHeightM, 5f) * 0.001f, haze, illuminance * SkyGain, 1f));
            }
        }

        /// <summary>The shaders draw their old look (the LUTs stay allocated).</summary>
        public static void SetOff() => Shader.SetGlobalVector(ParamsId, Vector4.zero);

        void Recreate()
        {
            Release();
            trans = Make(256, 64, "AtmoTransmittance");
            ms = Make(32, 32, "AtmoMultiScatter");
            sky = Make(192, 108, "AtmoSkyView");
            ap = Make(32 * 32, 32, "AtmoAerial");
        }

        void Release()
        {
            foreach (var rt in new[] { trans, ms, sky, ap }) if (rt != null) { rt.Release(); Object.DestroyImmediate(rt); }
            trans = ms = sky = ap = null;
        }

        public void Dispose()
        {
            Release();
            if (mat != null) Object.DestroyImmediate(mat);
            SetOff();
        }
    }
}
