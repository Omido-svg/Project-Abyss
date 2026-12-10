using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

namespace ProjectAbyss.Rendering
{
    /// <summary>
    /// TA #05~#08 — Explicitly executes the LightMode="PA_Outline" inverted hull pass in URP 17 RenderGraph.
    /// </summary>
    public sealed class PA_OutlineFeature : ScriptableRendererFeature
    {
        [System.Serializable]
        public sealed class Settings
        {
            public RenderPassEvent PassEvent = RenderPassEvent.AfterRenderingOpaques + 1;
            public bool RenderInSceneView = true;
            public LayerMask LayerMask = ~0;
        }

        [SerializeField] private Settings settings = new Settings();
        private PA_OutlinePass pass;

        public override void Create()
        {
            pass = new PA_OutlinePass(settings);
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

        private sealed class PA_OutlinePass : ScriptableRenderPass
        {
            private static readonly ShaderTagId OutlineTag = new ShaderTagId("PA_Outline");
            private readonly Settings settings;

            private sealed class PassData
            {
                public RendererListHandle RendererList;
            }

            public PA_OutlinePass(Settings settings)
            {
                this.settings = settings;
                profilingSampler = new ProfilingSampler("PA_OutlinePass");
            }

            public override void RecordRenderGraph(RenderGraph renderGraph, ContextContainer frameData)
            {
                var resourceData  = frameData.Get<UniversalResourceData>();
                var renderingData = frameData.Get<UniversalRenderingData>();
                var cameraData    = frameData.Get<UniversalCameraData>();
                var lightData     = frameData.Get<UniversalLightData>();

                if (!resourceData.activeColorTexture.IsValid() || !resourceData.activeDepthTexture.IsValid())
                    return;

                using (var builder = renderGraph.AddRasterRenderPass<PassData>("PA_OutlinePass", out var passData, profilingSampler))
                {
                    var drawingSettings = RenderingUtils.CreateDrawingSettings(
                        OutlineTag, renderingData, cameraData, lightData, SortingCriteria.CommonOpaque);
                    var filteringSettings = new FilteringSettings(RenderQueueRange.opaque, settings.LayerMask);
                    var rlParams = new RendererListParams(renderingData.cullResults, drawingSettings, filteringSettings);

                    passData.RendererList = renderGraph.CreateRendererList(rlParams);
                    builder.UseRendererList(passData.RendererList);

                    builder.SetRenderAttachment(resourceData.activeColorTexture, 0, AccessFlags.Write);
                    builder.SetRenderAttachmentDepth(resourceData.activeDepthTexture, AccessFlags.ReadWrite);

                    builder.SetRenderFunc((PassData data, RasterGraphContext ctx) =>
                    {
                        ctx.cmd.DrawRendererList(data.RendererList);
                    });
                }
            }
        }
    }
}
