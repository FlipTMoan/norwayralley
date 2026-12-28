using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Rally.World
{
    /// <summary>
    /// The realism knobs in one asset so "retro" and "realistic" are presets, not code paths: which
    /// splat set and materials, flat or smooth shading, fog, tree density and draw distance, the
    /// post-processing stack and the shadow budget. <see cref="Apply"/> pushes them into the world,
    /// the shader globals, the URP asset and a Volume profile. Assets are assigned in the editor
    /// (see unity/README-world.md).
    /// </summary>
    [CreateAssetMenu(menuName = "Rally/World Style", fileName = "WorldStyle")]
    public sealed class WorldStyleSO : ScriptableObject
    {
        public enum Preset { Retro, Realistic }
        public Preset Mode = Preset.Realistic;

        [Header("Terrain")]
        public Material TerrainMaterial;          // Rally/TerrainClipmap with the albedo/normal arrays
        public float TextureTiling = 6f;
        [Tooltip("Faceted low-poly look (retro)")] public bool FlatShading;
        public float SnowLineOffset = 0f, TreeLineOffset = 0f;
        public int ClipmapLevels = 7;

        [Header("Vegetation")]
        public VegetationSetSO Vegetation;
        public ComputeShader ScatterShader;
        [Range(0, 3)] public float TreeDensity = 1f;
        [Range(0.5f, 2f)] public float TreeScale = 1f;
        public float TreeDrawDistance = 900f;

        [Header("Water")]
        public Material LakeMaterial, RiverMaterial, SeaMaterial;   // Rally/Water (rivers: _Flow = 1, sea: _SwellAmp > 0)

        [Header("Buildings")]
        public Material BuildingMaterial;        // vertex-colour lit material

        [Header("Sky and fog")]
        public Material SkyMaterial;             // Rally/Sky
        public Color FogColor = new Color(0.72f, 0.78f, 0.85f);
        [Tooltip("URP exponential-squared fog density; 0 disables")] public float FogDensity = 0.00035f;
        public Color HeightFogColor = new Color(0.74f, 0.79f, 0.86f);
        [Tooltip("Valley fog density per metre of view distance near the base height")] public float HeightFogDensity = 0.0004f;
        public float HeightFogBase = 0f;

        [Header("Post-processing (written into PostProfile)")]
        public VolumeProfile PostProfile;        // the scene's global Volume uses this profile
        public bool Bloom = true; [Range(0, 2)] public float BloomIntensity = 0.35f;
        public bool AcesTonemapping = true;
        public bool Vignette = true; [Range(0, 1)] public float VignetteIntensity = 0.25f;
        public bool MotionBlur = true; [Range(0, 1)] public float MotionBlurIntensity = 0.3f;
        [Tooltip("SSAO is a URP Renderer Feature, enabled on the renderer asset in the editor; this only documents the intent")] public bool Ssao = true;
        [Tooltip("SMAA quality on the realistic preset (QUALITY falls back to FXAA, Core/QualityLadder; the retro look keeps its hard pixels)")]
        public AntialiasingQuality AntialiasingQuality = AntialiasingQuality.Medium;

        [Header("Shadows (URP asset)")]
        public int ShadowCascades = 4;
        public float ShadowDistance = 200f;

        static readonly int TilingId = Shader.PropertyToID("_Tiling"), RetroId = Shader.PropertyToID("_RetroFlat"),
            HeightFogId = Shader.PropertyToID("_HeightFog"), HeightFogBaseId = Shader.PropertyToID("_HeightFogBase"),
            GlobalHeightFogId = Shader.PropertyToID("_RallyHeightFog");

        public void Apply(TileWorld world)
        {
            if (TerrainMaterial != null)
            {
                TerrainMaterial.SetFloat(TilingId, TextureTiling);
                TerrainMaterial.SetFloat(RetroId, FlatShading ? 1 : 0);
                TerrainMaterial.SetColor(HeightFogId, new Color(HeightFogColor.r, HeightFogColor.g, HeightFogColor.b, HeightFogDensity));
                TerrainMaterial.SetFloat(HeightFogBaseId, HeightFogBase);
            }
            // The same height fog for the trees and verge plants (Foliage.hlsl RallyHeightFog): density, base height.
            Shader.SetGlobalVector(GlobalHeightFogId, new Vector4(HeightFogDensity, HeightFogBase, 0, 0));
            RenderSettings.fog = FogDensity > 0;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogDensity = FogDensity;
            RenderSettings.fogColor = FogColor;
            if (SkyMaterial != null) RenderSettings.skybox = SkyMaterial;
            if (world != null && world.Vegetation != null)
            {
                world.Vegetation.Density = TreeDensity;
                world.Vegetation.Scale = TreeScale;
                world.Vegetation.DrawDistance = TreeDrawDistance;
            }
            ApplyPostProcessing();
            ApplyShadows();
            ApplyAntialiasing(Camera.main);
        }

        /// <summary>
        /// The camera's post anti-aliasing on the realistic preset: SMAA, or FXAA once QUALITY turns SMAA off (Core/QualityLadder);
        /// none on the retro one. Also the camera's shadows, the last thing QUALITY turns off.
        /// </summary>
        public void ApplyAntialiasing(Camera cam)
        {
            if (cam == null) return;
            var data = cam.GetUniversalAdditionalCameraData();
            data.renderShadows = Rally.Core.QualityLadder.IsOn(Rally.Core.QualityFeature.Shadows);
            data.antialiasing = Mode == Preset.Realistic
                ? Rally.Core.QualityLadder.IsOn(Rally.Core.QualityFeature.Smaa) ? AntialiasingMode.SubpixelMorphologicalAntiAliasing : AntialiasingMode.FastApproximateAntialiasing
                : AntialiasingMode.None;
            data.antialiasingQuality = AntialiasingQuality;
        }

        /// <summary>Writes the stack into the Volume profile (bloom, ACES, vignette, motion blur). SSAO lives on the renderer asset.</summary>
        public void ApplyPostProcessing()
        {
            if (PostProfile == null) return;
            var bloom = GetOrAdd<Bloom>(PostProfile);
            bloom.active = Bloom; bloom.intensity.overrideState = true; bloom.intensity.value = BloomIntensity;
            var tone = GetOrAdd<Tonemapping>(PostProfile);
            tone.active = AcesTonemapping; tone.mode.overrideState = true; tone.mode.value = AcesTonemapping ? TonemappingMode.ACES : TonemappingMode.None;
            var vig = GetOrAdd<Vignette>(PostProfile);
            vig.active = Vignette; vig.intensity.overrideState = true; vig.intensity.value = VignetteIntensity;
            var mb = GetOrAdd<MotionBlur>(PostProfile);
            mb.active = MotionBlur; mb.intensity.overrideState = true; mb.intensity.value = MotionBlurIntensity;
        }

        static T GetOrAdd<T>(VolumeProfile profile) where T : VolumeComponent => profile.TryGet<T>(out var c) ? c : profile.Add<T>(true);

        static readonly int NoMirrorId = Shader.PropertyToID("_RallyNoMirror"), SnowLiteId = Shader.PropertyToID("_RallySnowLite");
        [System.NonSerialized] ScriptableRendererFeature ssao;
        [System.NonSerialized] bool ssaoLooked;

        /// <summary>
        /// QUALITY (Core/QualityLadder, GameController.Quality.cs) at its current step: the water reflection's land march
        /// (Water.shader <c>_RallyNoMirror</c>), the snow detail (SnowSeason.hlsl <c>_RallySnowLite</c>), SSAO (the renderer feature), SMAA / FXAA and the camera's shadows, the shadow
        /// distance and cascades and the URP render scale.
        /// </summary>
        public void ApplyQuality(Camera cam)
        {
            Shader.SetGlobalFloat(NoMirrorId, Rally.Core.QualityLadder.IsOn(Rally.Core.QualityFeature.WaterMirror) ? 0f : 1f);
            Shader.SetGlobalFloat(SnowLiteId, Rally.Core.QualityLadder.SnowLite(Rally.Core.QualityLadder.Current));
            Rally.Core.NatureLook.Apply();
            if (!ssaoLooked)
            {
                ssaoLooked = true;
                foreach (var f in Resources.FindObjectsOfTypeAll<ScreenSpaceAmbientOcclusion>()) ssao = f;
            }
            if (ssao != null) ssao.SetActive(Rally.Core.QualityLadder.IsOn(Rally.Core.QualityFeature.Ssao));
            ApplyAntialiasing(cam);
            ApplyShadows();
            var asset = UniversalRenderPipeline.asset;
            if (asset != null) asset.renderScale = Rally.Core.QualityLadder.RenderScale(Rally.Core.QualityLadder.Current);
        }

        public void ApplyShadows()
        {
            var asset = UniversalRenderPipeline.asset;
            if (asset == null) return;
            asset.shadowCascadeCount = Rally.Core.QualityLadder.ShadowCascades(ShadowCascades);   // shorter once QUALITY turns far shadows off
            asset.mainLightShadowmapResolution = Rally.Core.QualityLadder.ShadowSide(2048, asset.shadowCascadeCount);
            asset.shadowDistance = Rally.Core.QualityLadder.ShadowDistance(ShadowDistance);
        }
    }
}
