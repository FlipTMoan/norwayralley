using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

namespace Rally.Presentation
{
    /// <summary>
    /// The ground fog's one full-screen pass (tasks/ground_fog_20261211.md): Resources/GroundFog/GroundFog.shader blended over
    /// the frame before post-processing, reading only the depth texture and the fog field (globals set by
    /// GameController.GroundFog). Injected from script on each game camera (no renderer asset change), and only while
    /// <see cref="Active"/>: no fog, no pass, no cost.
    /// </summary>
    public static class GroundFogRender
    {
        /// <summary>Draw the pass this frame (the fog amount is over zero and the field is built).</summary>
        public static bool Active;

        static GroundFogPass pass;
        static Material material;
        static bool installed, failed;

        public static void Install()
        {
            if (installed || failed) return;
            var shader = Resources.Load<Shader>("GroundFog/GroundFog");
            if (shader == null || !shader.isSupported) { failed = true; Rally.Core.RallyLog.Warn("ground fog: shader missing or unsupported; no ground fog"); return; }
            material = CoreUtils.CreateEngineMaterial(shader);
            pass = new GroundFogPass(material);
            RenderPipelineManager.beginCameraRendering += OnBeginCamera;
            installed = true;
        }

        static void OnBeginCamera(ScriptableRenderContext context, Camera cam)
        {
            if (!Active || cam.cameraType != CameraType.Game) return;
            var data = cam.GetUniversalAdditionalCameraData();
            data?.scriptableRenderer?.EnqueuePass(pass);
        }

        sealed class GroundFogPass : ScriptableRenderPass
        {
            readonly Material mat;
            sealed class PassData { public Material Mat; }

            public GroundFogPass(Material m)
            {
                mat = m;
                renderPassEvent = RenderPassEvent.BeforeRenderingPostProcessing;
                // No ConfigureInput(Depth): the URP asset already makes the depth texture (copied after the transparents). Asking
                // for it here switched URP to a depth prepass with depth priming, and surfaces whose depth pass differs from their
                // colour pass (road ribbons, houses) went missing in the browser.
            }

            static readonly int InvViewProjId = Shader.PropertyToID("_GroundFogInvVP"), CameraPosId = Shader.PropertyToID("_GroundFogCamera");

            public override void RecordRenderGraph(RenderGraph renderGraph, ContextContainer frameData)
            {
                var res = frameData.Get<UniversalResourceData>();
                if (!res.cameraDepthTexture.IsValid()) return;
                // The camera's own matrices and position: URP's built-in ones are not reliably bound in a pass injected this late
                // (the first browser shots reconstructed the ground wrongly near the camera).
                var cam = frameData.Get<UniversalCameraData>();
                mat.SetMatrix(InvViewProjId, (GL.GetGPUProjectionMatrix(cam.GetProjectionMatrix(0), true) * cam.GetViewMatrix(0)).inverse);
                mat.SetVector(CameraPosId, cam.worldSpaceCameraPos);
                using var builder = renderGraph.AddRasterRenderPass<PassData>("Ground fog", out var data);
                data.Mat = mat;
                builder.SetRenderAttachment(res.activeColorTexture, 0, AccessFlags.ReadWrite);
                builder.UseTexture(res.cameraDepthTexture, AccessFlags.Read);
                builder.AllowGlobalStateModification(false);
                builder.SetRenderFunc((PassData d, RasterGraphContext ctx) => ctx.cmd.DrawProcedural(Matrix4x4.identity, d.Mat, 0, MeshTopology.Triangles, 3));
            }
        }
    }
}
