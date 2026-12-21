using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

namespace ProjectAbyss.Rendering
{
    /// <summary>
    /// TA #12 — Eyes Through Bangs overlay pass.
    /// Draws LightMode="PA_EyeOverlay" with ZTest Greater strictly checking Character Buffer
    /// (same Character ID + real Hair Bangs occluder + bounded Linear Eye Depth gap).
    /// </summary>
    public sealed class PA_EyeOverlayFeature : ScriptableRendererFeature
    {
        [System.Serializable]
        public sealed class Settings
        {
            public RenderPassEvent PassEvent = RenderPassEvent.AfterRenderingOpaques + 3;
            public bool RenderInSceneView = true;
            public LayerMask LayerMask = ~0;
        }

        [SerializeField] private Settings settings = new Settings();
        private PA_EyeOverlayPass pass;

        public override void Create()
        {
            pass = new PA_EyeOverlayPass(settings);
        }

        public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData renderingData)
        {
            if (pass == null) return;
            var camType = renderingData.cameraData.cameraType;
            if (camType == CameraType.Preview || camType == CameraType.Reflection) return;
            if (camType == CameraType.SceneView && !settings.RenderInSceneView) return;

            pass.renderPassEvent = settings.PassEvent;
            renderer.EnqueuePass(pass);
        }

        private sealed class PA_EyeOverlayPass : ScriptableRenderPass
        {
            private static readonly ShaderTagId EyeOverlayTag = new ShaderTagId("PA_EyeOverlay");
            private readonly Settings settings;

            private sealed class PassData
            {
                public RendererListHandle RendererList;
            }

            public PA_EyeOverlayPass(Settings settings)
            {
                this.settings = settings;
                profilingSampler = new ProfilingSampler("PA_EyeOverlayPass");
            }

            public override void RecordRenderGraph(RenderGraph renderGraph, ContextContainer frameData)
            {
                var resourceData  = frameData.Get<UniversalResourceData>();
                var renderingData = frameData.Get<UniversalRenderingData>();
                var cameraData    = frameData.Get<UniversalCameraData>();
                var lightData     = frameData.Get<UniversalLightData>();

                if (!resourceData.activeColorTexture.IsValid() || !resourceData.activeDepthTexture.IsValid())
                    return;

                if (!frameData.Contains<PA_CharacterBufferData>())
                    return;

                var charData = frameData.Get<PA_CharacterBufferData>();
                if (!charData.IsValid || !charData.IdNormalTex.IsValid() || !charData.EyeDepthTex.IsValid())
                    return;

                using (var builder = renderGraph.AddRasterRenderPass<PassData>("PA_EyeOverlayPass", out var passData, profilingSampler))
                {
                    var drawingSettings = RenderingUtils.CreateDrawingSettings(
                        EyeOverlayTag, renderingData, cameraData, lightData, SortingCriteria.CommonOpaque);
                    var filteringSettings = new FilteringSettings(RenderQueueRange.opaque, settings.LayerMask);
                    var rlParams = new RendererListParams(renderingData.cullResults, drawingSettings, filteringSettings);

                    passData.RendererList = renderGraph.CreateRendererList(rlParams);
                    builder.UseRendererList(passData.RendererList);

                    builder.UseTexture(charData.IdNormalTex, AccessFlags.Read);
                    builder.UseTexture(charData.EyeDepthTex, AccessFlags.Read);

                    builder.SetRenderAttachment(resourceData.activeColorTexture, 0, AccessFlags.Write);
                    builder.SetRenderAttachmentDepth(resourceData.activeDepthTexture, AccessFlags.Read);

                    builder.SetRenderFunc((PassData data, RasterGraphContext ctx) =>
                    {
                        ctx.cmd.DrawRendererList(data.RendererList);
                    });
                }
            }
        }
    }
}
