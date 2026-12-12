using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

namespace Rally.Presentation
{
    /// <summary>
    /// The air in front of the land (tasks/plan_20261212_sky.md): Resources/Atmosphere/Atmosphere.shader blended over the frame
    /// just before the ground fog and post-processing: aerial perspective from the Hillaire atlas (<see cref="AtmosphereLuts"/>),
    /// cloud shadows and slope mist. Reads only the depth texture and globals <see cref="SkyAndTime"/> sets. Injected from
    /// script on each game camera like Presentation/GroundFogRender (no renderer asset change), only while <see cref="Active"/>.
    /// </summary>
    public static class AtmosphereRender
    {
        /// <summary>Draw the pass this frame (SkyAndTime: the tables are ready and the link did not say &amp;atmo=0).</summary>
        public static bool Active;

        static AtmospherePass pass;
        static bool installed, failed;

        public static void Install()
        {
            if (installed || failed) return;
            var shader = Resources.Load<Shader>("Atmosphere/Atmosphere");
            if (shader == null || !shader.isSupported) { failed = true; Rally.Core.RallyLog.Warn("atmosphere: pass shader missing or unsupported; no aerial perspective"); return; }
            pass = new AtmospherePass(CoreUtils.CreateEngineMaterial(shader));
            RenderPipelineManager.beginCameraRendering += OnBeginCamera;
            installed = true;
        }

        static void OnBeginCamera(ScriptableRenderContext context, Camera cam)
        {
            if (!Active || cam.cameraType != CameraType.Game) return;
            var data = cam.GetUniversalAdditionalCameraData();
            data?.scriptableRenderer?.EnqueuePass(pass);
        }

        sealed class AtmospherePass : ScriptableRenderPass
        {
            readonly Material mat;
            sealed class PassData { public Material Mat; }

            public AtmospherePass(Material m)
            {
                mat = m;
                // Just before the ground fog (BeforeRenderingPostProcessing): the weather's ground fog lies in front of the air.
                renderPassEvent = RenderPassEvent.BeforeRenderingPostProcessing - 1;
                // No ConfigureInput(Depth): the asset makes the depth texture already (lessons 2026-12-11, ground fog).
            }

            static readonly int InvViewProjId = Shader.PropertyToID("_AtmoInvVP"), CameraPosId = Shader.PropertyToID("_AtmoCamera");

            public override void RecordRenderGraph(RenderGraph renderGraph, ContextContainer frameData)
            {
                var res = frameData.Get<UniversalResourceData>();
                if (!res.cameraDepthTexture.IsValid()) return;
                var cam = frameData.Get<UniversalCameraData>();
                mat.SetMatrix(InvViewProjId, (GL.GetGPUProjectionMatrix(cam.GetProjectionMatrix(0), true) * cam.GetViewMatrix(0)).inverse);
                mat.SetVector(CameraPosId, cam.worldSpaceCameraPos);
                using var builder = renderGraph.AddRasterRenderPass<PassData>("Atmosphere", out var data);
                data.Mat = mat;
                builder.SetRenderAttachment(res.activeColorTexture, 0, AccessFlags.ReadWrite);
                builder.UseTexture(res.cameraDepthTexture, AccessFlags.Read);
                builder.AllowGlobalStateModification(false);
                builder.SetRenderFunc((PassData d, RasterGraphContext ctx) => ctx.cmd.DrawProcedural(Matrix4x4.identity, d.Mat, 0, MeshTopology.Triangles, 3));
            }
        }
    }
}
