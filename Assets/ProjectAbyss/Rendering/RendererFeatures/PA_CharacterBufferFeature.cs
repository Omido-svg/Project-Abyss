using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

namespace ProjectAbyss.Rendering
{
    /// <summary>
    /// Shared URP 17 RenderGraph context holding the visible character ID/BangsFlag/Normal and EyeDepth buffers.
    /// Consumed by PA_ScreenStylizationFeature (#09, #16) and PA_EyeOverlayFeature (#12).
    /// </summary>
    public sealed class PA_CharacterBufferData : ContextItem
    {
        public TextureHandle IdNormalTex;
        public TextureHandle EyeDepthTex;
        public bool IsValid;

        public override void Reset()
        {
            IdNormalTex = TextureHandle.nullHandle;
            EyeDepthTex = TextureHandle.nullHandle;
            IsValid = false;
        }
    }

    /// <summary>
    /// Phase 7 — Generates Character Buffer MRT (RT0: ID/BangsFlag/OctNormal, RT1: LinearEyeDepth)
    /// testing ZTest LEqual against the real opaque scene depth so occluded surfaces never overwrite visible ones.
    /// </summary>
    public sealed class PA_CharacterBufferFeature : ScriptableRendererFeature
    {
        [System.Serializable]
        public sealed class Settings
        {
            public RenderPassEvent PassEvent = RenderPassEvent.AfterRenderingOpaques;
            public bool RenderInSceneView = true;
            public LayerMask LayerMask = ~0;
        }

        [SerializeField] private Settings settings = new Settings();
        private PA_CharacterBufferPass pass;

        public override void Create()
        {
            pass = new PA_CharacterBufferPass(settings);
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

        private sealed class PA_CharacterBufferPass : ScriptableRenderPass
        {
            private static readonly ShaderTagId CharBufferTag = new ShaderTagId("PA_CharacterBuffer");
            private readonly Settings settings;

            private sealed class PassData
            {
                public RendererListHandle RendererList;
            }

            public PA_CharacterBufferPass(Settings settings)
            {
                this.settings = settings;
                profilingSampler = new ProfilingSampler("PA_CharacterBuffer");
            }

            public override void RecordRenderGraph(RenderGraph renderGraph, ContextContainer frameData)
            {
                var resourceData  = frameData.Get<UniversalResourceData>();
                var renderingData = frameData.Get<UniversalRenderingData>();
                var cameraData    = frameData.Get<UniversalCameraData>();
                var lightData     = frameData.Get<UniversalLightData>();

                if (!resourceData.activeDepthTexture.IsValid())
                    return;

                var idDesc = cameraData.cameraTargetDescriptor;
                idDesc.msaaSamples = 1;
                idDesc.depthBufferBits = 0;
                idDesc.graphicsFormat = GraphicsFormat.R8G8B8A8_UNorm;

                var depthDesc = idDesc;
                depthDesc.graphicsFormat = GraphicsFormat.R32_SFloat;

                TextureHandle idNormalTex = UniversalRenderer.CreateRenderGraphTexture(
                    renderGraph, idDesc, "_PA_CharBufferTex", true, FilterMode.Point, TextureWrapMode.Clamp);
                TextureHandle eyeDepthTex = UniversalRenderer.CreateRenderGraphTexture(
                    renderGraph, depthDesc, "_PA_CharDepthTex", true, FilterMode.Point, TextureWrapMode.Clamp);

                var charData = frameData.GetOrCreate<PA_CharacterBufferData>();
                charData.IdNormalTex = idNormalTex;
                charData.EyeDepthTex = eyeDepthTex;
                charData.IsValid = true;

                using (var builder = renderGraph.AddRasterRenderPass<PassData>("PA_CharacterBufferPass", out var passData, profilingSampler))
                {
                    var drawingSettings = RenderingUtils.CreateDrawingSettings(
                        CharBufferTag, renderingData, cameraData, lightData, SortingCriteria.CommonOpaque);
                    var filteringSettings = new FilteringSettings(RenderQueueRange.opaque, settings.LayerMask);
                    var rlParams = new RendererListParams(renderingData.cullResults, drawingSettings, filteringSettings);

                    passData.RendererList = renderGraph.CreateRendererList(rlParams);
                    builder.UseRendererList(passData.RendererList);

                    builder.SetRenderAttachment(idNormalTex, 0, AccessFlags.Write);
                    builder.SetRenderAttachment(eyeDepthTex, 1, AccessFlags.Write);
                    builder.SetRenderAttachmentDepth(resourceData.activeDepthTexture, AccessFlags.Read);

                    builder.SetGlobalTextureAfterPass(idNormalTex, ShaderPropertyIDs.CharBufferTex);
                    builder.SetGlobalTextureAfterPass(eyeDepthTex, ShaderPropertyIDs.CharDepthTex);
                    builder.AllowPassCulling(false);

                    builder.SetRenderFunc((PassData data, RasterGraphContext ctx) =>
                    {
                        ctx.cmd.ClearRenderTarget(false, true, Color.clear);
                        ctx.cmd.DrawRendererList(data.RendererList);
                    });
                }
            }
        }
    }
}
